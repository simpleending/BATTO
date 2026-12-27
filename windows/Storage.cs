using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace Batto {
    sealed class Preferences {
        internal readonly Catalog Catalog = new Catalog();
        internal readonly SortedDictionary<string, string> Snippets = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal bool Voice, History, ReadOnly;
        bool autoPreference=true;
        internal bool WantsAuto { get { return autoPreference; } }
        internal bool Auto { get { return Voice && !ReadOnly && autoPreference; } set { autoPreference=value; } }
        internal byte Theme;
        internal ListenMode Mode;
        internal Shortcuts Keys = new Shortcuts();
        internal string Wake = "hey batto";
        internal string Profile="";
        internal byte PreferredBrowser,ScrollBy;
        internal bool PreviewTargets;
        internal bool UsePotion=true, UseNeedle=true, UseLocalSpeech=true, ScreenWriting=true;
        internal bool CanMatch { get { return UsePotion && Intent.Available; } }
        internal bool CanNavigate { get { return UseNeedle && Needle.Available; } }
        // Names from a temporarily uninstalled app survive a save; dormant entries
        // are data only and never enter the active command or speech vocabulary.
        readonly SortedDictionary<string,string> dormantAliases=new SortedDictionary<string,string>(StringComparer.Ordinal);
        readonly string path;
        const string Format = "batto.windows.1";

        internal Preferences(string file) { path = file; }

        // A damaged or newer file must neither grant Auto nor be silently overwritten.
        internal static Preferences Load(string file) {
            var data = new Preferences(file);
            if (!File.Exists(file)) return data;
            try {
                if (new FileInfo(file).Length > 1024 * 1024) throw new InvalidDataException();
                var raw = ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser);
                using (var reader = new BinaryReader(new MemoryStream(raw), Encoding.UTF8)) {
                    if (reader.ReadString() != Format) throw new InvalidDataException();
                    data.Voice = reader.ReadBoolean();
                    data.Auto = reader.ReadBoolean();
                    data.History = reader.ReadBoolean();
                    int count = reader.ReadInt32();
                    if(count<0 || count>4096)throw new InvalidDataException();
                    var savedNames=new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < count; ++i) {
                        string name = reader.ReadString(), alias = reader.ReadString();
                        if(name.Length==0 || name.Length>128 || !savedNames.Add(name) || !Catalog.AliasShape(alias))throw new InvalidDataException();
                        var row = data.Catalog.Items.FirstOrDefault(x => x.Name == name);
                        // Catalog entries can change between saves. A new command or app
                        // wins a collision; the rejected nickname must not retire all settings.
                        if (row != null) data.Catalog.SetAlias(row, alias);
                        else data.dormantAliases[name]=alias;
                    }
                    count = reader.ReadInt32();
                    if(count<0 || count>65536)throw new InvalidDataException();
                    for (int i = 0; i < count; ++i) data.Snippets.Add(reader.ReadString(), reader.ReadString());
                    // Existing profiles end after snippets. A saved preference is never a live session.
                    if (reader.BaseStream.Position < raw.Length) {
                        data.Mode = (ListenMode)reader.ReadByte();
                        data.Wake = reader.ReadString();
                        if (data.Mode > ListenMode.Always || !Listening.ValidWake(data.Wake, data.Catalog))
                            throw new InvalidDataException();
                        if (!data.Voice) data.Mode = ListenMode.Hold;
                    }
                    if (reader.BaseStream.Position < raw.Length) {
                        if (reader.ReadString() != "keys.1") throw new InvalidDataException();
                        data.Keys = Shortcuts.Read(reader);
                    }
                    if (reader.BaseStream.Position < raw.Length) {
                        if (reader.ReadString() != "options.1") throw new InvalidDataException();
                        data.Theme = reader.ReadByte();
                        if (data.Theme > 2) throw new InvalidDataException();
                        reader.ReadBoolean(); // Retired options.1 launch flag. Auto now covers clear named destinations.
                    }
                    if (reader.BaseStream.Position < raw.Length) {
                        if(reader.ReadString()!="profile.1")throw new InvalidDataException();
                        data.Profile=reader.ReadString();
                        if(!Personal.Valid(data.Profile))throw new InvalidDataException();
                    }
                    if (reader.BaseStream.Position < raw.Length) {
                        if(reader.ReadString()!="guide.1")throw new InvalidDataException();
                        data.PreferredBrowser=reader.ReadByte();data.ScrollBy=reader.ReadByte();data.PreviewTargets=reader.ReadBoolean();
                        if(data.PreferredBrowser>4 || data.ScrollBy>2)throw new InvalidDataException();
                    }
                    if(reader.BaseStream.Position < raw.Length) {
                        if(reader.ReadString()!="models.1")throw new InvalidDataException();
                        data.UsePotion=reader.ReadBoolean();
                        data.UseNeedle=reader.ReadBoolean();
                    }
                    if(reader.BaseStream.Position < raw.Length){
                        if(reader.ReadString()!="localspeech.1")throw new InvalidDataException();
                        data.UseLocalSpeech=reader.ReadBoolean();
                    }
                    if(reader.BaseStream.Position < raw.Length){
                        if(reader.ReadString()!="screenwriting.1")throw new InvalidDataException();
                        data.ScreenWriting=reader.ReadBoolean();
                    }
                    if (reader.BaseStream.Position != raw.Length) throw new InvalidDataException();
                }
                return data;
            } catch (Exception) { return new Preferences(file) { Auto=false, ReadOnly = true }; }
        }

        internal bool Save() {
            if (ReadOnly) return false;
            string pending = path + "." + Guid.NewGuid().ToString("N");
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var buffer = new MemoryStream())
                using (var writer = new BinaryWriter(buffer, Encoding.UTF8)) {
                    writer.Write(Format);
                    writer.Write(Voice); writer.Write(autoPreference); writer.Write(History);
                    var rows = Catalog.Items.Where(x => x.Alias != "").ToList();
                    writer.Write(rows.Count+dormantAliases.Count);
                    foreach (var item in rows) { writer.Write(item.Name); writer.Write(item.Alias); }
                    foreach(var pair in dormantAliases){writer.Write(pair.Key);writer.Write(pair.Value);}
                    writer.Write(Snippets.Count);
                    foreach (var pair in Snippets) { writer.Write(pair.Key); writer.Write(pair.Value); }
                    bool models=!UsePotion || !UseNeedle || !UseLocalSpeech || !ScreenWriting;
                    bool guidance=PreferredBrowser!=0 || ScrollBy!=0 || PreviewTargets || models;
                    bool options = Theme != 0 || Profile!="" || guidance;
                    if (Mode != ListenMode.Hold || Wake != "hey batto" || Keys.Custom || options) {
                        if (Mode > ListenMode.Always || !Listening.ValidWake(Wake, Catalog)) return false;
                        writer.Write((byte)(Voice ? Mode : ListenMode.Hold));
                        writer.Write(Wake);
                    }
                    if (Keys.Custom || options) { writer.Write("keys.1"); Keys.Write(writer); }
                    if (options) { writer.Write("options.1"); writer.Write(Theme); writer.Write(false); }
                    if(Profile!="" || guidance) { if(!Personal.Valid(Profile))return false; writer.Write("profile.1"); writer.Write(Profile); }
                    if(guidance) {
                        if(PreferredBrowser>4 || ScrollBy>2)return false;
                        writer.Write("guide.1");writer.Write(PreferredBrowser);writer.Write(ScrollBy);writer.Write(PreviewTargets);
                    }
                    if(models) { writer.Write("models.1");writer.Write(UsePotion);writer.Write(UseNeedle); }
                    if(!UseLocalSpeech || !ScreenWriting){writer.Write("localspeech.1");writer.Write(UseLocalSpeech);}
                    if(!ScreenWriting){writer.Write("screenwriting.1");writer.Write(false);}
                    writer.Flush();
                    var bytes = ProtectedData.Protect(buffer.ToArray(), null, DataProtectionScope.CurrentUser);
                    if (bytes.Length > 1024 * 1024) return false;
                    File.WriteAllBytes(pending, bytes);
                }
                if (File.Exists(path)) File.Replace(pending, path, null);
                else File.Move(pending, path);
                return true;
            } catch (Exception) { return false; }
            finally {
                try { if (File.Exists(pending)) File.Delete(pending); } catch (IOException) { }
            }
        }
    }

    sealed class MemoryClips {
        readonly List<KeyValuePair<DateTime, string>> entries = new List<KeyValuePair<DateTime, string>>();
        internal void Clear() { entries.Clear(); }
        internal List<string> Read(DateTime now) {
            entries.RemoveAll(e => now - e.Key >= TimeSpan.FromMinutes(15) || e.Key > now);
            return entries.Select(e => e.Value).ToList();
        }
        internal void Remember(string value, DateTime now, bool enabled) {
            if (!enabled) { Clear(); return; }
            entries.RemoveAll(x => x.Value == value);
            entries.Insert(0, new KeyValuePair<DateTime, string>(now, value));
            if (entries.Count > 10) entries.RemoveAt(10);
        }

        // Write only. Never subscribe to clipboard updates or read another app's data.
        internal bool Copy(string text, bool keep) {
            if (String.IsNullOrWhiteSpace(text) || text.Length > 4096) return false;
            try {
                var payload = new DataObject();
                payload.SetText(text, TextDataFormat.UnicodeText);
                payload.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
                Clipboard.SetDataObject(payload, true);
                Remember(text, DateTime.UtcNow, keep);
                return true;
            } catch (System.Runtime.InteropServices.ExternalException) { return false; }
        }
    }
}
