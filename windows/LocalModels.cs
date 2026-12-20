using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Batto {
    sealed class LocalModelRow {
        internal readonly string FilePath;
        internal readonly bool HasPinnedShape;
        public string Name { get; private set; }
        public long Length { get; private set; }
        public string Status { get; private set; }
        public bool CanVerify { get { return HasPinnedShape; } }

        internal LocalModelRow(string file, long bytes, string status, bool canVerify) {
            FilePath = file;
            var name = Path.GetFileName(file);
            Name = new string(name.Where(c => !Char.IsControl(c) && Char.GetUnicodeCategory(c) != UnicodeCategory.Format)
                .Take(100).ToArray());
            Length = bytes;
            Status = status;
            HasPinnedShape = canVerify;
        }
    }

    sealed class LocalModelScan {
        internal readonly LocalModelRow[] Rows;
        internal readonly string Message;
        internal LocalModelScan(List<LocalModelRow> rows, string message) {
            rows.Sort((a,b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name));
            Rows = rows.ToArray();
            Message = message;
        }
    }

    sealed class ModelPinCheck {
        internal readonly bool IntegrityVerified;
        internal readonly string Message;
        internal ModelPinCheck(bool verified, string message) {
            IntegrityVerified = verified;
            Message = message;
        }
    }

    // Inventory and integrity are not inference, runtime compatibility, or action authority.
    static class LocalModels {
        // Win32 recall-on-open and recall-on-data-access also represent cloud placeholders.
        const FileAttributes Deferred=FileAttributes.Offline | (FileAttributes)0x00040000 | (FileAttributes)0x00400000;
        const int MaxRows = 128;
        internal static bool AvailableAttributes(FileAttributes attrs) {
            return (attrs & (FileAttributes.ReparsePoint | Deferred))==0;
        }
        const string TrialName = "Ternary-Bonsai-2-2B-Q2_0.gguf";
        const long TrialBytes = 546689504;
        const string TrialHash = "c2893fa6f951daee8b7263d5f49b455e57989ef56417a22125b03566dc560650";
        static bool NamedTrial(string path) {
            return String.Equals(Path.GetFileName(path),TrialName,StringComparison.OrdinalIgnoreCase);
        }

        internal static string DefaultDirectory {
            get {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return String.IsNullOrEmpty(local) ? "" : Path.Combine(local,"BATTO","models");
            }
        }

        static bool DrivePath(string path) {
            return !String.IsNullOrEmpty(path) && path.Length >= 3 &&
                ((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z')) &&
                path[1] == ':' && (path[2] == '\\' || path[2] == '/') &&
                path.IndexOf(':',2) < 0;
        }

        static DirectoryInfo LocalDirectory(string path) {
            if (!DrivePath(path)) return null;
            var full = Path.GetFullPath(path);
            if (!DrivePath(full)) return null;
            var drive = new DriveInfo(Path.GetPathRoot(full)).DriveType;
            if (drive != DriveType.Fixed && drive != DriveType.Removable) return null;
            // Reject an unsafe ancestor before asking Windows about any descendant.
            var root=Path.GetPathRoot(full);
            var dir=new DirectoryInfo(root);
            var attrs=File.GetAttributes(dir.FullName);
            if ((attrs & FileAttributes.Directory)==0 || !AvailableAttributes(attrs)) return null;
            foreach (var part in full.Substring(root.Length).Split(new[]{'\\','/'},StringSplitOptions.RemoveEmptyEntries)) {
                dir=new DirectoryInfo(Path.Combine(dir.FullName,part));
                attrs=File.GetAttributes(dir.FullName);
                if ((attrs & FileAttributes.Directory)==0 || !AvailableAttributes(attrs)) return null;
            }
            return dir;
        }

        static bool Regular(FileInfo info) {
            // Retain enumeration-only recall hints before refreshing the handle metadata.
            if (!AvailableAttributes(info.Attributes)) return false;
            info.Refresh();
            return info.Exists && (info.Attributes & FileAttributes.Directory)==0 && AvailableAttributes(info.Attributes);
        }

        static int Header(FileStream file) {
            if (file.Length < 24) return 0;
            var header = new byte[8];
            for (int i = 0; i < header.Length;) {
                int n = file.Read(header,i,header.Length-i);
                if (n == 0) return 0;
                i += n;
            }
            if (header[0] != 'G' || header[1] != 'G' || header[2] != 'U' || header[3] != 'F') return 0;
            int version = header[4] | header[5] << 8 | header[6] << 16 | header[7] << 24;
            return version == 2 || version == 3 ? version : 0;
        }

        // Deliberately explicit and one level deep: no registry, on-demand installs,
        // environment scans, linked folders, provider connections or starting a process.
        internal static LocalModelScan Discover(string directory) {
            var rows = new List<LocalModelRow>();
            if (!DrivePath(directory)) return new LocalModelScan(rows,"Choose a folder on a local drive.");
            try {
                var root = LocalDirectory(directory);
                if (root == null) return new LocalModelScan(rows,"That local folder is missing or linked.");
                int inspected = 0;
                foreach (var file in root.EnumerateFiles("*.gguf",SearchOption.TopDirectoryOnly)) {
                    if (!String.Equals(file.Extension,".gguf",StringComparison.OrdinalIgnoreCase)) continue;
                    if (inspected++ == MaxRows)
                        return new LocalModelScan(rows,"Stopped after 128 GGUF files. Choose a smaller folder to see the rest.");
                    if (!Regular(file)) continue;
                    try {
                        using (var stream = new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                            long size = stream.Length;
                            int version = Header(stream);
                            bool known = version != 0 && NamedTrial(file.FullName) && size == TrialBytes;
                            string status = version == 0 ? "Invalid or unsupported GGUF header." :
                                known ? "Known Bonsai trial file; integrity not checked and routing off." :
                                NamedTrial(file.FullName) ? "Bonsai name, but the file size does not match the recorded trial." :
                                "GGUF detected; runtime compatibility not verified.";
                            rows.Add(new LocalModelRow(file.FullName,size,status,known));
                        }
                    } catch (IOException) {
                        rows.Add(new LocalModelRow(file.FullName,0,"File unavailable.",false));
                    } catch (UnauthorizedAccessException) {
                        rows.Add(new LocalModelRow(file.FullName,0,"File unavailable.",false));
                    }
                }
                return new LocalModelScan(rows,rows.Count == 0 ? "No GGUF models found. Voice works without a model." :
                    "Local files only. No model was started.");
            } catch (IOException) { return new LocalModelScan(rows,"Could not finish reading the local folder."); }
              catch (UnauthorizedAccessException) { return new LocalModelScan(rows,"Could not access that local folder."); }
              catch (ArgumentException) { return new LocalModelScan(rows,"Choose a valid local folder."); }
              catch (NotSupportedException) { return new LocalModelScan(rows,"Choose a valid local folder."); }
        }

        // Only a separate explicit verification of one known file reads past its header.
        // This says nothing about suggestion quality and never enables routing.
        internal static ModelPinCheck VerifyPinned(LocalModelRow row) {
            const string unavailable = "File no longer matches the known Bonsai trial.";
            if (row == null || !row.HasPinnedShape || !NamedTrial(row.FilePath))
                return new ModelPinCheck(false,"This file has no recorded integrity check.");
            try {
                var parent = LocalDirectory(Path.GetDirectoryName(row.FilePath));
                var info = new FileInfo(row.FilePath);
                if (parent == null || !Regular(info)) return new ModelPinCheck(false,unavailable);
                using (var file = new FileStream(info.FullName,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan))
                using (var digest = SHA256.Create()) {
                    if (file.Length != TrialBytes || Header(file) == 0) return new ModelPinCheck(false,unavailable);
                    file.Position = 0;
                    string hash = BitConverter.ToString(digest.ComputeHash(file)).Replace("-","");
                    if (!String.Equals(hash,TrialHash,StringComparison.OrdinalIgnoreCase))
                        return new ModelPinCheck(false,unavailable);
                }
                return new ModelPinCheck(true,"Bonsai trial file verified. Not enabled for voice routing.");
            } catch (IOException) { return new ModelPinCheck(false,unavailable); }
              catch (UnauthorizedAccessException) { return new ModelPinCheck(false,unavailable); }
              catch (ArgumentException) { return new ModelPinCheck(false,unavailable); }
              catch (NotSupportedException) { return new ModelPinCheck(false,unavailable); }
        }
    }
}
