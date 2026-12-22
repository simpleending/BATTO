using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Batto;

// Pure, bounded fixture. A real local model receives only these fictional catalog
// labels if --model is supplied. No UI action, microphone, real app or page.
internal static class IntentStateVerify {
    static int checks;
    static void Check(bool b,string label){if(!b)throw new Exception(label);checks++;}
    static readonly NamedChoice[] entities={
        new NamedChoice("starlit",NamedRole.App,"Starlit Notebook","glimmer pad","write journal notes"),
        new NamedChoice("chart",NamedRole.App,"Marble Sketch","paper chart","drawing illustration canvas"),
        new NamedChoice("atlas",NamedRole.App,"Meadow Atlas","","maps geographic directions"),
        new NamedChoice("fern",NamedRole.Site,"Fern Cedar","forest desk","forest public reference"),
        new NamedChoice("glass",NamedRole.Site,"Blue Glass Forum","","glass artist discussion forum"),
        new NamedChoice("cedar",NamedRole.Site,"Cedar Forum","","community discussion"),
        new NamedChoice("tool",NamedRole.App,"Cedar Forum","","local club viewer"),
        new NamedChoice("browser",NamedRole.App,"North Browser","","browse web pages")
    };
    static string Outcome(LocalIntentFrame f) {
        if(f.Advice==IntentAdvice.None)return "none";
        if(f.Advice==IntentAdvice.Clarify)return "clarify";
        return f.Operation==LocalOperation.Close?"guarded-close":f.Operation==LocalOperation.Scroll?"scroll":"review";
    }
    static void StateChecks() {
        NamedWindow chosen;var a=new NamedWindow(new IntPtr(100),3,new DateTime(2020,1,1),true);
        var b=new NamedWindow(new IntPtr(101),4,new DateTime(2021,1,1),false);
        Check(NamedWindowPresentation.Choose(new NamedWindow[0],IntPtr.Zero,false,out chosen)==NamedWindowState.Absent&&chosen==null,"absent never masquerades as restored");
        Check(NamedWindowPresentation.Choose(new[]{a},IntPtr.Zero,false,out chosen)==NamedWindowState.Minimized&&chosen==a,"uniquely minimized window");
        Check(NamedWindowPresentation.Choose(new[]{b},IntPtr.Zero,false,out chosen)==NamedWindowState.Visible&&chosen==b,"visible without duplicating a launch");
        Check(NamedWindowPresentation.Choose(new[]{a,b},IntPtr.Zero,false,out chosen)==NamedWindowState.Ambiguous&&chosen==null,"two windows without foreground evidence abstain");
        Check(NamedWindowPresentation.Choose(new[]{a,b},b.Handle,false,out chosen)==NamedWindowState.Visible&&chosen==b,"bound foreground wins");
        Check(NamedWindowPresentation.Choose(new[]{b},b.Handle,true,out chosen)==NamedWindowState.Unknown&&chosen==null,"incomplete inventory abstains");
        Check(NamedWindowPresentation.Decide(NamedWindowState.Absent,false)==PresentationAction.OpenOnce,"closed browser sends a single canonical handoff");
        Check(NamedWindowPresentation.Decide(NamedWindowState.Minimized,false)==PresentationAction.RestoreAndOpenOnce,"minimized browser restores then receives only one handoff");
        Check(NamedWindowPresentation.Decide(NamedWindowState.Visible,false)==PresentationAction.OpenOnce,"visible browser still receives a requested site");
        Check(NamedWindowPresentation.Decide(NamedWindowState.Visible,true)==PresentationAction.BringForwardOnly,"ordinary running app receives no redundant launch");
        Check(NamedWindowPresentation.Decide(NamedWindowState.Minimized,true)==PresentationAction.BringForwardOnly,"ordinary minimized app receives no redundant launch");
        Check(NamedWindowPresentation.Decide(NamedWindowState.Ambiguous,false)==PresentationAction.Refuse,"multiple candidate browser windows cannot select a profile");
        Check(ScrollChoice.Select(8,1,new[]{1,8},true,false)==8,"focused nested scroll pane");
        Check(ScrollChoice.Select(-1,1,new[]{1,8},true,false)==1,"document scroll owner if no focused inner owner");
        Check(ScrollChoice.Select(-1,-1,new[]{4},true,false)==4,"one eligible child");
        Check(ScrollChoice.Select(-1,-1,new[]{3,4},true,false)<0,"no selection among two unresolved panes");
        Check(ScrollChoice.Select(3,1,new[]{1,3},false,false)<0,"focus in another document cannot scroll");
        Check(ScrollChoice.Select(3,1,new[]{1,3},true,true)<0,"protected focus cannot scroll");
        Check(CloseWindowPolicy.CanPropose(true,true,true,true,false,false),"foreground matching app can only be proposed");
        foreach(var args in new[]{new[]{false,true,true,true,false,false},new[]{true,false,true,true,false,false},new[]{true,true,false,true,false,false},new[]{true,true,true,false,false,false},new[]{true,true,true,true,true,false},new[]{true,true,true,true,false,true}})
            Check(!CloseWindowPolicy.CanPropose(args[0],args[1],args[2],args[3],args[4],args[5]),"close invariant");
        Check(!Voice.AutoCanRun(Kind.CloseNamedWindow,true),"app close never Auto");
        Check(!Voice.ApprovesSpeech(Kind.CloseNamedWindow,new Transcript("yes",true)),"bare yes cannot close an app");
        Check(!Voice.ApprovesSpeech(Kind.CloseNamedWindow,new Transcript("close it",true)),"tab consent cannot close an app");
        Check(!Voice.ApprovesSpeech(Kind.CloseNamedWindow,new Transcript("confirm close app",false)),"unclear close cannot confirm");
        Check(Voice.ApprovesSpeech(Kind.CloseNamedWindow,new Transcript("confirm close app",true)),"explicit correct action echo");
        int called=0;LocalIntentResolver.Rank fake=(q,l,t)=>{called++;return 0;};
        Check(LocalIntentResolver.Resolve("open starlit notebook",entities,fake,new CancellationToken(true)).Advice==IntentAdvice.None&&called==0,"cancelled model work never starts");
        var renamed=entities.Select(x=>x.Id=="starlit"?new NamedChoice(x.Id,x.Role,"Prairie Ledger","copper leaf"):x).ToArray();
        Check(LocalIntentResolver.Resolve("open copper leaf",renamed,null,CancellationToken.None).Id=="starlit","new catalog alias honored");
        Check(LocalIntentResolver.Resolve("open glimmer pad",renamed,null,CancellationToken.None).Id=="","retired alias absent");
        var rejected=LocalIntentResolver.Resolve("open starlti notebook",entities,(q,l,c)=>7,CancellationToken.None);
        Check(rejected.Advice==IntentAdvice.Clarify&&rejected.Id=="","mismatched ranker never supplies a different target");
        var stale=LocalIntentResolver.Resolve("open starlti notebook",entities,(q,l,c)=>9999,CancellationToken.None);
        Check(stale.Advice==IntentAdvice.Clarify&&stale.Id=="","out of range model output cannot select a row");
        var purpose=LocalIntentResolver.Resolve("open the app for drawing illustrations",entities,(q,l,c)=>Array.FindIndex(l,x=>x.Contains("Marble Sketch")),CancellationToken.None);
        Check(purpose.Advice==IntentAdvice.Review&&purpose.Id=="chart"&&purpose.FromRanker,"explicit purpose proposes solely from local role");
    }
    static double Quantile(List<double> ns,double p){if(ns.Count==0)return 0;ns.Sort();return ns[Math.Max(0,(int)Math.Ceiling(ns.Count*p)-1)];}
    static int Main(string[] args){
        if(args.Length<1||args.Length>3)return 2;
        bool model=args.Length>=2&&args[1]=="--model";if(model&&!Intent.Available)return 3;
        StateChecks();
        // This comparator is the shipping .9 lexical projector on the SAME
        // fictional rows, not the whole .9 voice product or its audio accuracy.
        object baseline=null;MethodInfo parseBase=null;int baseEligible=0,baseExact=0;
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        if(args.Length==3){
            var bytes=File.ReadAllBytes(args[2]);string sha;
            using(var digest=System.Security.Cryptography.SHA256.Create())sha=BitConverter.ToString(digest.ComputeHash(bytes)).Replace("-","");
            if(!String.Equals(sha,"C074336C8E4DE651898F962B8E5848B0818A088C48EC0D04D8C6244376DEB223",StringComparison.Ordinal))return 6;
            var lex=Assembly.Load(bytes).GetType("Batto.NavigationLexicon",true);
            baseline=Activator.CreateInstance(lex,true);var add=lex.GetMethod("Add",flags);parseBase=lex.GetMethod("Parse",flags);
            foreach(var e in entities){add.Invoke(baseline,new object[]{e.Id,e.Label,e.Role==NamedRole.Site});if(e.Alias!="")add.Invoke(baseline,new object[]{e.Id,e.Alias,e.Role==NamedRole.Site});}
        }
        int n=0,wrong=0,miss=0,pass=0,ranked=0;var latency=new List<double>();
        foreach(var line in File.ReadAllLines(args[0])){
            if(line.Length==0||line[0]=='#')continue;var a=line.Split('\t');if(a.Length!=3)return 4;if(a[2]=="-")a[2]="";
            var sw=Stopwatch.StartNew();var f=LocalIntentResolver.Resolve(a[0],entities,model?(LocalIntentResolver.Rank)Intent.RankLabels:null,CancellationToken.None);sw.Stop();
            latency.Add(sw.Elapsed.TotalMilliseconds);n++;if(f.FromRanker)ranked++;
            var outcome=Outcome(f);
            if(baseline!=null&&(a[1]=="review"||a[1]=="rank-or-clarify")){
                baseEligible++;var previous=parseBase.Invoke(baseline,new object[]{a[0]});
                if(previous!=null && String.Equals((string)previous.GetType().GetField("Id",flags).GetValue(previous),a[2],StringComparison.Ordinal))baseExact++;
            }
            bool exact=outcome==a[1]&&(a[2]==""||f.Id==a[2]);
            if(a[1]=="rank-or-clarify")exact=outcome=="review"&&f.Id==a[2];
            if(a[1]=="clarify-or-none")exact=(outcome=="clarify"||outcome=="none")&&f.Id=="";
            if(exact)pass++;else if(outcome=="none"||outcome=="clarify")miss++;else wrong++;
            Console.WriteLine("{0}\t{1}\t{2}\t{3}\t{4:F3}",exact?"PASS":(outcome=="none"||outcome=="clarify"?"MISS":"WRONG"),a[0],outcome,f.Id,sw.Elapsed.TotalMilliseconds);
        }
        Console.WriteLine("stateChecks={0} fixtureRows={1} exact={2} abstainedMiss={3} wrong={4} modelSelected={5} p50ms={6:F3} p95ms={7:F3}",checks,n,pass,miss,wrong,ranked,Quantile(latency,.5),Quantile(latency,.95));
        if(baseline!=null)Console.WriteLine("priorLexicalExact={0}/{1} same fictional positive open references only",baseExact,baseEligible);
        return wrong==0?0:1;
    }
}
