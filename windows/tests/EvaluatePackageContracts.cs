using Batto;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Asset=Batto.StartupUpdates.Asset;
using Entry=Batto.StartupUpdates.Entry;
using Manifest=Batto.StartupUpdates.Manifest;

internal static partial class FunctionEvaluations {
    // In-memory fixtures only. No settings, HTTP requests, ZIP extraction or installation.
    static string TestDigest(byte[] data) {
        using(var provider=SHA256.Create())
            return String.Concat(provider.ComputeHash(data).Select(b=>b.ToString("x2")));
    }

    static void TransferLimits() {
        var copy=BindDecision<Func<Stream,Stream,long,CancellationToken,long>>(typeof(StartupUpdates),"Copy");
        var bytes=BindDecision<Func<Stream,int,CancellationToken,byte[]>>(typeof(StartupUpdates),"Bytes");
        foreach(int n in Enumerable.Range(0,1025).Concat(new[]{81919,81920,81921,163839,163840,163841})) {
            var data=new byte[n];
            for(int b=0;b<n;b+=127)data[b]=(byte)((b+n+1)%251);
            if(n!=0)data[n-1]=(byte)(n%253+1);
            string fingerprint=TestDigest(data);
            Check("StartupUpdates.Hash",Key(fingerprint),true,()=>{
                using(var stream=new MemoryStream(data,false))
                    return StartupUpdates.Hash(stream)==fingerprint && stream.CanRead && stream.Position==n;
            });
            foreach(int delta in new[]{-1,0,1,2}) {
                if(n==0 && delta==-1)continue;
                bool cancel=delta==2;
                int limit=n+(cancel?0:delta);
                string input=Key(fingerprint,limit,cancel);
                var token=new CancellationToken(cancel);
                Check("StartupUpdates.Copy",input,true,()=>{
                    using(var src=new MemoryStream(data,false))
                    using(var dst=new MemoryStream()) {
                        try {
                            long written=copy(src,dst,limit,token);
                            return !cancel && n<=limit && written==n && src.CanRead && dst.CanWrite && dst.ToArray().SequenceEqual(data);
                        } catch(OperationCanceledException) {
                            return cancel && src.Position==0 && dst.Length==0;
                        } catch(InvalidDataException) {
                            return !cancel && limit<n && dst.Length<=limit && src.CanRead && dst.CanWrite;
                        }
                    }
                });
                Check("StartupUpdates.Bytes",input,true,()=>{
                    using(var src=new MemoryStream(data,false)){
                        try {
                            var value=bytes(src,limit,token);
                            return !cancel && limit>=n && !src.CanRead && value.SequenceEqual(data);
                        } catch(OperationCanceledException) {return cancel && !src.CanRead;}
                          catch(InvalidDataException) {return !cancel && limit<n && !src.CanRead;}
                    }
                });
            }
        }
    }

    const string TestArchive="BATTO-Windows-x64.zip";
    static void AssetContracts() {
        var parse=BindDecision<Func<string,Version>>(typeof(StartupUpdates),"Parse");
        var digest=BindDecision<Func<string,bool>>(typeof(StartupUpdates),"Digest");
        var asset=BindDecision<Action<Asset,string,string,long>>(typeof(StartupUpdates),"CheckAsset");
        for(int n=0;n<256;n++){
            var value=new Version(n%7,n%5,n,65535-n);
            string v=value.ToString(),tag="v"+v;
            Check("StartupUpdates.Parse",Key(v),value,()=>parse(v));
            foreach(string bad in new[]{tag," "+v,v+"-alpha","0"+v,n+".1."+(65536+n)+".1",n+".1.2",v+".0"})
                Check("StartupUpdates.Parse",Key(bad),true,()=>{
                    try{parse(bad);return false;}catch(InvalidDataException){return true;}
                });
            string sha=TestDigest(Encoding.UTF8.GetBytes("BATTO release "+v));
            foreach(string hash in new[]{sha,sha.Substring(1),sha+"0",sha+" ",sha.ToUpperInvariant(),"x"+sha.Substring(1)})
                Check("StartupUpdates.Digest",Key(hash),hash==sha,()=>digest(hash));
            foreach(string name in new[]{TestArchive,"BATTO-Windows-x64.manifest.json"}) {
                long cap=name==TestArchive?402653184L:65536L;
                string url="https://github.com/simpleending/BATTO/releases/download/"+tag+"/"+name;
                foreach(string change in new[]{"normal","one","full","zero","overflow","name","version","host","short","missing"}) {
                    var file=new Asset{name=name,browser_download_url=url,size=n+2,digest="sha256:"+sha};
                    switch(change){
                        case "one":file.size=1;break;
                        case "full":file.size=cap;break;
                        case "zero":file.size=0;break;
                        case "overflow":file.size=cap+1;break;
                        case "name":file.name="other.zip";break;
                        case "version":file.browser_download_url=url.Replace(tag,"v1.0.0.1");break;
                        case "host":file.browser_download_url=url.Replace("github.com","example.invalid");break;
                        case "short":file.digest="sha256:"+sha.Substring(1);break;
                        case "missing":file.digest="";break;
                    }
                    string input=Key(file.name,file.size,file.digest,file.browser_download_url,tag,name,cap);
                    Check("StartupUpdates.CheckAsset",input,change=="normal" || change=="one" || change=="full",()=>{
                        try{asset(file,tag,name,cap);return true;}catch(InvalidDataException){return false;}
                    });
                }
            }
        }
    }

    // JSON object property order is immaterial. The file array order and every
    // decoded field (including optional nulls) must round-trip without a change.
    static bool SameEntry(Entry expected,Entry actual) {
        if(expected==null || actual==null)return expected==actual;
        return expected.name==actual.name && expected.path==actual.path &&
            expected.sha256==actual.sha256 && expected.size==actual.size;
    }

    static bool SameManifest(Manifest expected,Manifest actual) {
        return actual!=null && expected.product==actual.product && expected.version==actual.version &&
            expected.tag==actual.tag && expected.platform==actual.platform && expected.portable==actual.portable &&
            expected.executable_file_version==actual.executable_file_version && SameEntry(expected.archive,actual.archive) &&
            actual.files!=null && expected.files.Length==actual.files.Length &&
            expected.files.Zip(actual.files,SameEntry).All(equal=>equal);
    }

    static void ManifestContracts(){
        var flags=BindingFlags.NonPublic|BindingFlags.Static;
        var type=typeof(StartupUpdates);
        var decode=(Func<byte[],Manifest>)Delegate.CreateDelegate(typeof(Func<byte[],Manifest>),
            type.GetMethod("Decode",flags).MakeGenericMethod(typeof(Manifest)));
        var files=BindDecision<Func<byte[],string,string,Asset,Dictionary<string,Entry>>>(type,"FileList");
        var names=(string[])type.GetField("Layout",flags).GetValue(null);
        if(names.Length!=20)throw new Exception("Unexpected layout");
        var json=new JavaScriptSerializer();
        for(int n=0;n<112;n++){
            string v="0.3."+n+"."+(65535-n);
            string hash=TestDigest(Encoding.UTF8.GetBytes(v));
            var archive=new Asset{name=TestArchive,size=12345+n,digest="sha256:"+hash};
            foreach(string change in new[]{"valid","product","platform","tag","portable","version","length","duplicate","size","total","archive"}){
                var m=new Manifest{product="BATTO",version=v,tag="v"+v,platform="windows-x64",portable=true,
                    executable_file_version=v,archive=new Entry{name=archive.name,size=archive.size,sha256=hash},
                    files=names.Select(path=>new Entry{path=path,size=100+n,sha256=TestDigest(Encoding.UTF8.GetBytes(v+path))}).ToArray()};
                switch(change) {
                    case "product":m.product="Other";break;
                    case "platform":m.platform="windows-arm64";break;
                    case "tag":m.tag=v;break;
                    case "portable":m.portable=false;break;
                    case "version":m.executable_file_version="0.0.1.0";break;
                    case "length":m.files=m.files.Take(19).ToArray();break;
                    case "duplicate":m.files[19]=m.files[5];break;
                    case "size":m.files[10].size=0;break;
                    case "total":m.files[12].size=536870912;break;
                    case "archive":m.archive.size++;break;
                }
                var raw=Encoding.UTF8.GetBytes(json.Serialize(m));
                string fingerprint=TestDigest(raw);
                Check("StartupUpdates.Decode",Key(fingerprint),true,()=>SameManifest(m,decode(raw)));
                var reversed=Encoding.UTF8.GetBytes("\n"+json.Serialize(new {
                    m.files,m.archive,m.executable_file_version,m.portable,m.platform,m.tag,m.version,m.product
                }));
                Check("StartupUpdates.Decode",Key(TestDigest(reversed)),true,()=>SameManifest(m,decode(reversed)));
                Check("StartupUpdates.FileList",Key(fingerprint,v,archive.name,archive.size,archive.digest),change=="valid",()=>{
                    Dictionary<string,Entry> list;
                    try{list=files(raw,fingerprint,v,archive);}catch(InvalidDataException){return false;}
                    if(list.Count!=20 || !m.files.All(f=>list[f.path].size==f.size && list[f.path].sha256==f.sha256))
                        throw new Exception("Unexpected manifest");
                    return true;
                });
            }
        }
    }
}
