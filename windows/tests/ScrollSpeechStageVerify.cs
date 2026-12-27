using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Batto;

// Raw, hash-bound synthetic command turns. No capture, action dispatcher,
// window, profile or web access. This is a recognition diagnostic only.
// The standalone Windows and Whisper observations are independent runs.
// Do not assume they are the exact internal events of the third, hybrid run.
internal static class ScrollSpeechStageVerify {
    static string Clean(string text) {return (text??"").Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');}
    static Transcript Feed(byte[] bytes,string[] grammar,HashSet<string> words,OfflineSpeech local,
                           out int review,out VoiceDiagnostics.FallbackStage fallback) {
        var turn=new LiveSpeech(grammar,CancellationToken.None,offline:local,scope:RecoveryScope.Command,routines:words);
        try {
            for(int i=0;i<bytes.Length;i+=640)turn.Write(bytes,i,Math.Min(640,bytes.Length-i));
            var ready=turn.Finish();
            if(!ready.Wait(32000) || turn.Failed)throw new TimeoutException("Recognition turn failed.");
            review=turn.ReviewScrollStep;fallback=turn.FallbackObservation;
            return ready.Result;
        } finally {turn.Abort();turn.Dispose();}
    }
    static string Stage(Transcript t) {
        return t==null?"none":t.Clear?"clear":t.Guided?"guided":t.Fragmented?"fragmented":t.Website?"web":"weak";
    }
    [STAThread]static int Main(string[] args) {
        if(args.Length!=4)return 2;
        string[] expected={"P37","P38","P39","P40","P41","P42","N34","N43"};
        string[][] panes=File.ReadAllLines(Path.Combine(args[0],"scroll-pane-speech.tsv")).Select(r=>r.Split('\t')).ToArray();
        string[][] basics=File.ReadAllLines(Path.Combine(args[0],"scroll-speech.tsv")).Select(r=>r.Split('\t')).ToArray();
        if(!expected.SequenceEqual(panes.Select(c=>c[0])) || panes[0][2]!=panes[6][2] || panes[4][2]!=panes[7][2] ||
           basics.Length!=24 || basics.Count(c=>c[1]=="none")!=16)throw new InvalidDataException();
        var data=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        foreach(var row in panes.Concat(basics)) {
            if(row.Length!=3 || !System.Text.RegularExpressions.Regex.IsMatch(row[0],@"\A[a-zA-Z0-9_-]+\z"))
                throw new InvalidDataException();
            var f=new FileInfo(Path.Combine(args[1],row[0]+".pcm"));
            if(!f.Exists || f.Length<4800 || (f.Length&1)!=0 || f.Length>OfflineSpeech.WindowBytes ||
               (f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(row[0]);
            var bytes=File.ReadAllBytes(f.FullName);
            if(StartupUpdates.Hash(new MemoryStream(bytes))!=row[2])throw new InvalidDataException(row[0]);
            data.Add(row[0],bytes);
        }
        Catalog catalog;
        using(var f=typeof(Catalog).Assembly.GetManifestResourceStream("Navigation"))
        using(var reader=new StreamReader(f))catalog=new Catalog(reader);
        var grammar=Speech.Commands(catalog,true,false);
        var words=OfflineGrammar.RoutineVocabulary(catalog);
        int wrong=0,miss=0,observed=0;
        using(var local=new OfflineSpeech())
        using(var log=new StreamWriter(new FileStream(args[3],FileMode.CreateNew))) {
            if(!local.Configure(Path.Combine(args[2],"ggml-base.en.bin")) || !local.Prepare().Result)
                throw new InvalidDataException("Pinned local package unavailable.");
            log.WriteLine("id\tbytes\twindows\tprimary\tlocal\thybrid\tresult\tfallback\treview_step\toutcome");
            foreach(var row in panes.Concat(basics)) {
                string id=row[0];var pcm=data[id];int review;VoiceDiagnostics.FallbackStage fallback;
                var native=Feed(pcm,grammar,words,null,out review,out fallback);
                var raw=local.Decode(pcm,pcm.Length,CancellationToken.None);
                if(raw==null)throw new InvalidDataException("Local decode incomplete for "+id);
                var hybrid=Feed(pcm,grammar,words,local,out review,out fallback);
                string text=hybrid==null?"":hybrid.Text;
                var guide=Guided.Parse(text);
                var pane=guide!=null && guide.Verb=="pane"?PaneRequest.Parse(guide.Text):null;
                var intent=hybrid!=null && hybrid.Clear?catalog.Scroll(Catalog.CommandText(text)):null;
                int step=intent==null?review:intent.Step;
                bool other=hybrid!=null && (hybrid.Clear || hybrid.ReviewApp || hybrid.ReviewTab || hybrid.Guided);
                string outcome;
                if(id=="N34" || id=="N43")outcome="context-required";
                else if(row[1]=="none")outcome=step!=0 || other || pane!=null?"investigate-control":"stationary-candidate";
                else if(id.StartsWith("P",StringComparison.Ordinal)) {
                    var target=PaneRequest.Parse(row[1]);
                    outcome=pane==null?(step==0?"miss":"wrong-target"):
                        pane.Direction!=target.Direction || pane.Name!=target.Name?"wrong-target":"pane-candidate";
                } else {
                    int want=row[1]=="scroll down"?2:-2;
                    outcome=pane!=null?"wrong-target":step==0?"miss":step!=want?"wrong-direction":"direction-candidate";
                }
                if(outcome=="miss")miss++;
                if(outcome.StartsWith("wrong-",StringComparison.Ordinal) || outcome=="investigate-control")wrong++;
                log.WriteLine(String.Join("\t",id,pcm.Length,Clean(native==null?"":native.Text),Stage(native),
                    Clean(raw),Clean(text),Stage(hybrid),fallback,review,outcome));
                log.Flush();observed++;
                Console.WriteLine("{0} {1}",id,outcome);
            }
        }
        Console.WriteLine("{0} recognition rows, {1} misses, {2} target or control discrepancies. No action attempted.",observed,miss,wrong);
        return wrong==0 && miss==0?0:1;
    }
}
