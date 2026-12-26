// Offline only. Pass an already downloaded BATTO release ZIP and its manifest.
// Never launch its programs, query a live endpoint, or touch real preferences.
using System;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using Batto;

class UpdatesVerify {
    static int checks;
    static void Check(bool yes,string label){if(!yes)throw new Exception(label);checks++;}
    static void Reject(Action test,string label){
        try{test();}catch(InvalidDataException){checks++;return;}
        throw new Exception("accepted "+label);
    }
    [STAThread] static int Main(string[] args) {
        try{Run(args);Console.WriteLine(checks+" offline update checks passed");return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    static void Run(string[] args){
        var root=Path.Combine(Path.GetTempPath(),"Batto-Update-Test-"+Guid.NewGuid().ToString("N"));
        var version=new Version(0,0,0,1);
        var none=CancellationToken.None;
        int calls=0;
        var empty=new StartupUpdates(root,version,(url,c)=>{calls++;throw new Exception("network forbidden");});
        Check(!empty.Automatic && empty.LaunchPath()==null && calls==0 && !Directory.Exists(root),"offline default");
        Check(StartupUpdates.Allowed(new Uri("https://release-assets.githubusercontent.com/file")),"release CDN");
        foreach(var bad in new[]{"http://github.com/file","https://github.com.example.org","https://bad@github.com/a","https://github.com:9443","file:///C:/","https://api.github.com.evil.test/"})
            Check(!StartupUpdates.Allowed(new Uri(bad)),bad);
        var window=Overlay.Load("Launcher");
        foreach(string id in new[]{"UpdatesTab","UpdatesPanel","AutomaticUpdates","CheckUpdates","ResetUpdates","UpdateStatus","UpdateVersion"})
            Check(window.FindName(id)!=null,"missing "+id);
        var panel=(System.Windows.FrameworkElement)window.FindName("UpdatesPanel");
        panel.Visibility=System.Windows.Visibility.Visible;
        panel.Measure(new System.Windows.Size(448,Double.PositiveInfinity));
        Check(panel.DesiredSize.Width<=448 && panel.DesiredSize.Height>0,"update controls fit the settings column");
        window.Close();
        if(args.Length==0)return;
        if(args.Length!=2)throw new Exception("Expected an offline archive and manifest");
        var json=new JavaScriptSerializer();
        var zip=new FileInfo(args[0]);byte[] manifest=File.ReadAllBytes(args[1]);
        var m=json.Deserialize<StartupUpdates.Manifest>(File.ReadAllText(args[1]));
        var v=new Version(m.version);
        string stem="https://github.com/simpleending/BATTO/releases/download/"+m.tag+"/";
        string name="BATTO-Windows-x64.zip",proof="BATTO-Windows-x64.manifest.json";
        Func<string,long,string,object> metadata=(n,len,hash)=>new{name=n,size=len,digest="sha256:"+hash,browser_download_url=stem+n};
        var info=metadata(proof,manifest.Length,StartupUpdates.Hash(new MemoryStream(manifest)));
        var asset=metadata(name,zip.Length,m.archive.sha256);
        string latest=json.Serialize(new{tag_name=m.tag,draft=false,prerelease=false,assets=new[]{asset,info}});
        string response=latest;bool corrupt=false;
        Func<string,CancellationToken,Stream> open=(url,c)=>{
            calls++;c.ThrowIfCancellationRequested();
            if(url==StartupUpdates.Latest)return new MemoryStream(System.Text.Encoding.UTF8.GetBytes(response));
            if(url==stem+proof)return new MemoryStream(manifest,false);
            if(url==stem+name)return corrupt ? (Stream)new MemoryStream(new byte[55]) : File.OpenRead(zip.FullName);
            throw new Exception("unexpected request");
        };
        var u=new StartupUpdates(root,version,open);
        foreach(var bad in new[]{latest.Replace("https://github.com/","https://example.org/"),latest.Replace("sha256:","sha1:"),
            latest.Replace("\"draft\":false","\"draft\":true"),latest.Replace("\"prerelease\":false","\"prerelease\":true"),
            latest.Replace(m.tag,m.tag+"-rc"),latest.Replace(proof,name)}){
            response=bad;Reject(()=>u.Check(none),"bad metadata");
        }
        response=latest;
        Check(new StartupUpdates(root,v,open).Check(none)==null,"no same-version download");
        Check(new StartupUpdates(root,new Version(65535,0,0,0),open).Check(none)==null,"no downgrade");
        var package=u.Check(none);
        Check(package!=null && package.Version==v,"select release");
        try{u.Stage(package,new CancellationToken(true));throw new Exception("ignored cancellation");}
        catch(OperationCanceledException){checks++;}
        manifest[0]^=1;Reject(()=>u.Stage(package,none),"manifest corruption");manifest[0]^=1;
        corrupt=true;Reject(()=>u.Stage(package,none),"truncated archive");corrupt=false;
        Check(u.LaunchPath()==null,"bad update cannot be forwarded");
        u.SetAutomatic(true);
        u.Stage(package,none);
        var reopened=new StartupUpdates(root,version,open);
        var exe=reopened.LaunchPath();
        Check(reopened.Automatic && exe!=null && File.Exists(exe),"verified side-by-side update on restart");
        Check(new StartupUpdates(root,v,open).LaunchPath()==null,"no recursion");
        reopened.SetAutomatic(false);
        Check(!reopened.Automatic && reopened.LaunchPath()==exe,"stop future network requests independently");
        string extra=Path.Combine(Path.GetDirectoryName(exe),"unexpected.txt");
        File.WriteAllText(extra,"unlisted");
        Check(reopened.LaunchPath()==null,"an unexpected dependency cannot ride along");
        File.Delete(extra);
        Check(reopened.LaunchPath()==exe,"original layout restored");
        File.AppendAllText(Path.Combine(Path.GetDirectoryName(exe),"LICENSE"),"changed");
        Check(reopened.LaunchPath()==null,"tampering falls back to original");
        reopened.Reset();
        Check(!reopened.Automatic && reopened.LaunchPath()==null,"reset");
        Console.WriteLine("Isolated fixture "+root);
    }
}
