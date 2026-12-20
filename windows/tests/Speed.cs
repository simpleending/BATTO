// Opt-in. Local synthesized PCM, no capture, speaker, browser or desktop access.
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Batto;
class Speed {
    public static readonly string[] Phrases = {"scroll down","focus composer","scroll up","focus search","a little more up","a little more","send it","open notepad and send"};
    [STAThread] static int Main(string[] args) {
        try {
            var catalog=new Catalog();
            var commands=Speech.Commands(catalog);
            var audio=Phrases.Select(p=>Verify.Spoken(p)).ToArray();
            if (Environment.GetEnvironmentVariable("BATTO_TEST_TRIM")=="1") {
                foreach (int j in Enumerable.Range(0,audio.Length)) {
                    int end=audio[j].Length;
                    while(end>2 && Math.Abs((int)BitConverter.ToInt16(audio[j],end-2))<400)end-=2;
                    int size=Math.Min(audio[j].Length,end+2560);
                    Console.Error.WriteLine("Clip {0} total {1}ms, including up to 80ms after the last loud sample", j,size/32);
                    Array.Resize(ref audio[j],size);
                }
            }
            bool workspace=args.Length==2 && args[0]=="--workspace";
            if(workspace && !BrowserPipe.Configure(args))throw new Exception("Unexpected test browser");
            if(args.Contains("pipe"))Console.WriteLine("READY");
            for(int trial=0;trial<100;trial++) {
                int i=trial%(workspace?4:Phrases.Length);
                var pipe=workspace? BrowserPipe.For(int.Parse(args[1])) : null;
                if(args.Contains("pipe")) {
                    if(!int.TryParse(Console.ReadLine(),out i))break;
                } else if(trial>=(workspace?24:16))break;
                if (workspace && (pipe==null || !pipe.Pin(()=>true)))throw new Exception("Original page unavailable");
                var pcm=(byte[])audio[i].Clone();
                var watch=Stopwatch.StartNew();
#if STREAM
                var speech=new LiveSpeech(commands,CancellationToken.None);
                for(int p=0;p<pcm.Length;p+=640) {
                    int n=Math.Min(pcm.Length-p,640);
                    int delay=(p+n)/32-(int)watch.ElapsedMilliseconds;
                    if(delay>0)Thread.Sleep(delay);
                    speech.Write(pcm,p,n);
                }
                watch.Restart();
                if(args.Contains("pipe"))Console.WriteLine("RELEASE");
                var result=speech.Finish().GetAwaiter().GetResult();
#else
                if(args.Contains("pipe"))Console.WriteLine("RELEASE");
                var result=Speech.Decode(pcm,commands,CancellationToken.None);
#endif
                var row=result==null?null:catalog.Exact(result.Text);
                string action="none";
                if(row!=null && result.Clear) {
                    if(row.Kind==Kind.Scroll)action="scroll"+row.Step;
                    if(row.Kind==Kind.Focus)action="composer";
                    if(row.Kind==Kind.SearchField)action="search";
                    if(row.Kind==Kind.App)action="unexpected-app";
                }
                var decode=watch.Elapsed.TotalMilliseconds;
                if(workspace) {
                    var expected=new[]{"scroll2","composer","scroll-2","search"}[i];
                    if(action!=expected||!pipe.Run(action,()=>true))throw new Exception("Unverified direct action "+i+" "+action);
                    Console.Error.WriteLine("TIME {0} {1:F2} {2:F2}",action,decode,watch.Elapsed.TotalMilliseconds);
                }else Console.WriteLine("{0} {1} {2:F2} {3}",i,action,decode,pcm.Length/32);
                if(i>=6 && action!="none")throw new Exception("Unsupported action accepted");
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
