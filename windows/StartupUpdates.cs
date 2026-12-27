using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Batto {
    // GitHub is the trust source for these unsigned portable releases. Require
    // both GitHub asset digests and a complete, independently hashed file list.
    internal sealed class StartupUpdates {
        internal const string Latest="https://api.github.com/repos/simpleending/BATTO/releases/latest";
        const string Download="https://github.com/simpleending/BATTO/releases/download/";
        const string Archive="BATTO-Windows-x64.zip",Proof="BATTO-Windows-x64.manifest.json";
        const long MaxZip=384L*1024*1024,MaxFiles=512L*1024*1024;
        const int MaxMetadata=1024*1024,MaxProof=65536;
        static readonly string[] Layout={
            "Batto.Windows.exe","LICENSE","THIRD_PARTY.md","Intent/Batto.Intent.exe","Intent/Intent-LICENSE.txt",
            "Needle/Batto.Needle.exe","Needle/LICENSE","Needle/libcxx.txt","Needle/libcxxabi.txt","Needle/libunwind.txt",
            "Needle/mingw.txt","Needle/needle3.cact","Needle/zig.txt","Speech/NOTICE.txt","Speech/batto-stt-worker-avx2.exe",
            "Speech/batto-stt-worker.exe","Speech/ggml-base.en.bin","Speech/licenses/OpenAI-Whisper-MIT.txt",
            "Speech/licenses/YaRN-MIT.txt","Speech/licenses/whisper.cpp-and-ggml-MIT.txt"
        };
        internal sealed class Asset {
            public string name{get;set;} public long size{get;set;}
            public string digest{get;set;} public string browser_download_url{get;set;}
        }
        sealed class Release {
            public string tag_name{get;set;} public bool? draft{get;set;} public bool? prerelease{get;set;}
            public Asset[] assets{get;set;}
        }
        internal sealed class Entry {
            public string name{get;set;} public string path{get;set;}
            public string sha256{get;set;} public long size{get;set;}
        }
        internal sealed class Manifest {
            public string product{get;set;} public string version{get;set;} public string tag{get;set;}
            public string platform{get;set;} public bool portable{get;set;}
            public string executable_file_version{get;set;}
            public Entry archive{get;set;} public Entry[] files{get;set;}
        }
        internal sealed class Package {
            internal readonly Version Version;
            internal readonly Asset Zip,Metadata;
            internal Package(Version v,Asset archive,Asset proof){Version=v;Zip=archive;Metadata=proof;}
        }
        sealed class State {
            public bool Auto{get;set;} public string Folder{get;set;}
            public string Version{get;set;} public string Hash{get;set;}
        }
        internal static readonly Version Current=typeof(StartupUpdates).Assembly.GetName().Version;
        internal static StartupUpdates Local(){
            return new StartupUpdates(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BATTO","WindowsUpdates"),Current,Fetch);
        }
        readonly string home,settings;
        readonly Version running;
        readonly Func<string,CancellationToken,Stream> read;
        readonly object sync=new object();
        internal StartupUpdates(string root,Version version,Func<string,CancellationToken,Stream> source){
            home=Path.GetFullPath(root);settings=Path.Combine(home,"preferences.dat");running=version;read=source;
        }
        static void Require(bool valid){if(!valid)throw new InvalidDataException("Invalid BATTO release");}
        static bool Digest(string hash){return hash!=null && Regex.IsMatch(hash,@"\A[a-f0-9]{64}\z");}
        static Version Parse(string value){
            Version v;
            if(value==null || !Version.TryParse(value,out v) || v.Revision<0 || v.ToString()!=value ||
                v.Major>65535 || v.Minor>65535 || v.Build>65535 || v.Revision>65535)throw new InvalidDataException();
            return v;
        }
        static T Decode<T>(byte[] data){
            return new JavaScriptSerializer{MaxJsonLength=MaxMetadata,RecursionLimit=12}.Deserialize<T>(Encoding.UTF8.GetString(data));
        }
        internal static bool Allowed(Uri uri){
            return uri!=null && uri.IsAbsoluteUri && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
                (uri.Host=="api.github.com" || uri.Host=="github.com" || uri.Host=="release-assets.githubusercontent.com");
        }
        static Stream Fetch(string address,CancellationToken cancel){
            var uri=new Uri(address);
            for(int n=0;n<4;n++){
                cancel.ThrowIfCancellationRequested();Require(Allowed(uri));
                var request=(HttpWebRequest)WebRequest.Create(uri);
                request.UserAgent="BATTO-Windows/"+Current;
                request.AllowAutoRedirect=false;request.UseDefaultCredentials=false;
                request.Timeout=15000;request.ReadWriteTimeout=20000;
                HttpWebResponse response;
                using(cancel.Register(request.Abort))response=(HttpWebResponse)request.GetResponse();
                if(response.StatusCode==HttpStatusCode.OK)return response.GetResponseStream();
                using(response){
                    int status=(int)response.StatusCode;
                    Require(status==301 || status==302 || status==303 || status==307 || status==308);
                    uri=new Uri(uri,response.Headers["Location"]);
                }
            }
            throw new InvalidDataException();
        }
        static long Copy(Stream source,Stream target,long max,CancellationToken cancel){
            var buffer=new byte[81920];long count=0;
            for(;;){
                cancel.ThrowIfCancellationRequested();
                int n=source.Read(buffer,0,buffer.Length);
                if(n==0)return count;
                count+=n;Require(count<=max);target.Write(buffer,0,n);
            }
        }
        static byte[] Bytes(Stream source,int limit,CancellationToken cancel){
            using(source)using(var buffer=new MemoryStream()){
                Copy(source,buffer,limit,cancel);return buffer.ToArray();
            }
        }
        internal static string Hash(Stream input){
            using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(input)).Replace("-","").ToLowerInvariant();
        }
        static void CheckAsset(Asset file,string tag,string name,long max){
            Require(file!=null && file.name==name && file.size>0 && file.size<=max &&
                file.browser_download_url==Download+tag+"/"+name && file.digest!=null &&
                file.digest.StartsWith("sha256:",StringComparison.Ordinal) && Digest(file.digest.Substring(7)));
        }
        internal Package Check(CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            var r=Decode<Release>(Bytes(read(Latest,cancel),MaxMetadata,cancel));
            Require(r!=null && r.draft==false && r.prerelease==false && r.tag_name!=null &&
                r.tag_name.StartsWith("v",StringComparison.Ordinal));
            var v=Parse(r.tag_name.Substring(1));
            if(v<=running)return null;
            Asset zip=null,proof=null;
            Require(r.assets!=null);
            foreach(var a in r.assets){
                Require(a!=null);
                if(a.name==Archive){Require(zip==null);zip=a;}
                if(a.name==Proof){Require(proof==null);proof=a;}
            }
            CheckAsset(zip,r.tag_name,Archive,MaxZip);
            CheckAsset(proof,r.tag_name,Proof,MaxProof);
            return new Package(v,zip,proof);
        }
        static void Regular(string path){
            Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0);
        }
        static Dictionary<string,Entry> FileList(byte[] raw,string digest,string version,Asset archive){
            Require(Digest(digest) && Hash(new MemoryStream(raw,false))==digest);
            var m=Decode<Manifest>(raw);
            Require(m.product=="BATTO" && m.version==version && m.tag=="v"+version && m.portable &&
                m.platform=="windows-x64" && m.executable_file_version==version && m.files.Length==Layout.Length);
            if(archive!=null)Require(m.archive.name==Archive && m.archive.size==archive.size && "sha256:"+m.archive.sha256==archive.digest);
            var files=new Dictionary<string,Entry>(StringComparer.Ordinal);
            long total=0;
            foreach(var f in m.files){
                Require(Array.IndexOf(Layout,f.path)>=0 && !files.ContainsKey(f.path) && Digest(f.sha256) &&
                    f.size>0 && f.size<=MaxFiles && (total+=f.size)<=MaxFiles);
                files.Add(f.path,f);
            }
            return files;
        }
        // Check the entire directory, including DLLs and .config files that
        // Windows could load even though they were not listed in the ZIP.
        static void CheckLayout(string directory,string prefix,Dictionary<string,Entry> files){
            Regular(directory);
            foreach(string path in Directory.EnumerateFileSystemEntries(directory)){
                Regular(path);
                string name=prefix+Path.GetFileName(path);
                if(Directory.Exists(path)){
                    Require(Array.Exists(Layout,item=>item.StartsWith(name+"/",StringComparison.Ordinal)));
                    CheckLayout(path,name+"/",files);
                }else Require(name==Proof || files.ContainsKey(name));
            }
        }
        static string Verify(string folder,Dictionary<string,Entry> files,Version version,CancellationToken cancel){
            CheckLayout(folder,"",files);
            foreach(var path in Layout){
                cancel.ThrowIfCancellationRequested();
                var file=Path.Combine(folder,path);
                Regular(file);
                using(var stream=File.OpenRead(file))Require(stream.Length==files[path].size && Hash(stream)==files[path].sha256);
            }
            string exe=Path.Combine(folder,Layout[0]);
            Require(AssemblyName.GetAssemblyName(exe).Version==version);
            return exe;
        }
        State Load(){
            if(!File.Exists(settings))return new State();
            Regular(home);Regular(settings);
            var data=Bytes(File.OpenRead(settings),8192,CancellationToken.None);
            return Decode<State>(ProtectedData.Unprotect(data,null,DataProtectionScope.CurrentUser));
        }
        void Save(State state) {
            Directory.CreateDirectory(home);Regular(home);
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(state));
            var temp=Path.Combine(home,Guid.NewGuid().ToString("N")+".tmp");
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var sealedState=ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);
                file.Write(sealedState,0,sealedState.Length);file.Flush(true);
            }
            if(File.Exists(settings)){Regular(settings);File.Replace(temp,settings,null);}
            else File.Move(temp,settings);
        }
        internal bool Automatic {
            get{lock(sync)try{return Load().Auto;}catch(Exception){return false;}}
        }
        internal void SetAutomatic(bool enabled){lock(sync){var state=Load();state.Auto=enabled;Save(state);}}
        internal void Reset(){lock(sync)Save(new State());}
        internal string LaunchPath(){
            try{
                State s;lock(sync)s=Load();
                if(String.IsNullOrEmpty(s.Folder) || !Regex.IsMatch(s.Folder,@"\A[0-9a-f]{32}\z"))return null;
                var version=Parse(s.Version);if(version<=running)return null;
                var folder=Path.Combine(home,s.Folder);
                var path=Path.Combine(folder,Proof);
                Regular(folder);Regular(path);
                var files=FileList(Bytes(File.OpenRead(path),MaxProof,CancellationToken.None),s.Hash,s.Version,null);
                return Verify(folder,files,version,CancellationToken.None);
            }catch(Exception){return null;}
        }
        internal void Stage(Package package,CancellationToken cancel){
            cancel.ThrowIfCancellationRequested();
            var version=package.Version;Require(version>running);
            var proof=package.Metadata;var zip=package.Zip;
            CheckAsset(proof,"v"+version,Proof,MaxProof);CheckAsset(zip,"v"+version,Archive,MaxZip);
            var raw=Bytes(read(proof.browser_download_url,cancel),MaxProof,cancel);
            Require(raw.Length==proof.size);
            string hash=proof.digest.Substring(7);
            var files=FileList(raw,hash,version.ToString(),zip);
            Directory.CreateDirectory(home);Regular(home);
            var id=Guid.NewGuid().ToString("N");
            var folder=Path.Combine(home,id);
            // No executable is eligible until every byte has been checked. The
            // state file is the only pointer, switched last with an atomic rename.
            using(var temp=new FileStream(folder+".part",FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,81920,FileOptions.DeleteOnClose)){
                using(var source=read(zip.browser_download_url,cancel))Require(Copy(source,temp,zip.size,cancel)==zip.size);
                temp.Position=0;Require("sha256:"+Hash(temp)==zip.digest);temp.Position=0;
                using(var archive=new ZipArchive(temp,ZipArchiveMode.Read)){
                    Require(archive.Entries.Count==files.Count && !Directory.Exists(folder));
                    Directory.CreateDirectory(folder);Regular(folder);
                    var seen=new HashSet<string>(StringComparer.Ordinal);
                    foreach(var entry in archive.Entries){
                        cancel.ThrowIfCancellationRequested();
                        string name=entry.FullName;
                        Require(files.ContainsKey(name) && seen.Add(name) && entry.Length==files[name].size);
                        var path=Path.Combine(folder,name);
                        var parent=Path.GetDirectoryName(path);
                        Directory.CreateDirectory(parent);Regular(parent);
                        using(var input=entry.Open())
                        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                            Require(Copy(input,output,entry.Length,cancel)==entry.Length);
                    }
                }
            }
            Verify(folder,files,version,cancel);
            using(var file=new FileStream(Path.Combine(folder,Proof),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                file.Write(raw,0,raw.Length);
            lock(sync){
                cancel.ThrowIfCancellationRequested();
                var s=Load();
                Require(String.IsNullOrEmpty(s.Version) || Parse(s.Version)<=version);
                s.Folder=id;s.Version=version.ToString();s.Hash=hash;
                Save(s);
            }
        }
    }
}
