using Batto;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

// No app startup, input, active windows, profiles, model inference or network.
// Inputs are the actual arguments, not a run number. A conflicting oracle,
// duplicate input, missing group or incomplete finite domain fails the run.
internal static partial class FunctionEvaluations {
    static readonly bool[] Bits={false,true};
    static readonly int[] Directions={-1,1};
    static readonly Dictionary<string,int> Required=new Dictionary<string,int>(StringComparer.Ordinal);
    static readonly Dictionary<string,HashSet<string>> Seen=new Dictionary<string,HashSet<string>>();
    static readonly Dictionary<string,int> Failed=new Dictionary<string,int>();
    static readonly List<string> Failures=new List<string>();
    static void Expect(string names,int exact=0) {
        foreach(string name in names.Split(' ')) {
            Required.Add(name,exact);
            Seen.Add(name,new HashSet<string>(StringComparer.Ordinal));
            Failed.Add(name,0);
        }
    }
    static string Value(object x) {
        if(x==null)return "<null>";
        if(x is double)return ((double)x).ToString("R",CultureInfo.InvariantCulture);
        return x.ToString().Replace("\\","\\\\").Replace("\r","\\r").Replace("\n","\\n").Replace("\t","\\t").Replace("|","\\|");
    }
    static string Key(params object[] parts) {return String.Join("|",parts.Select(Value));}
    static void Check<T>(string name,string input,T expected,Func<T> run) {
        if(!Seen[name].Add(input))throw new Exception("Duplicate input for "+name+" "+input);
        string actual;
        try {
            T result=run();
            if(EqualityComparer<T>.Default.Equals(expected,result))return;
            actual=Value(result);
        } catch(Exception ex) {actual=ex.GetType().Name;}
        string row=name+"\t"+input+"\t"+Value(expected)+"\t"+actual;
        Failures.Add(row);
        if(++Failed[name]<=3)Console.Error.WriteLine(row);
    }
    // Register separately from generation so removing a scenario cannot silently
    // remove its coverage requirement.
    static void Register() {
        Expect("Arithmetic.Evaluate");
        Expect("Catalog.Address Catalog.AliasShape Catalog.AmbiguousLaunch Catalog.Clean");
        Expect("Catalog.CommandText Catalog.Exact Catalog.FollowUp Catalog.NavigationKey");
        Expect("Catalog.NeedsClarification Catalog.Search Catalog.TabScope Catalog.WebRequest");
        Expect("EnglishRequest.BareQuestion EnglishRequest.Body EnglishRequest.Field EnglishRequest.NavigationCandidate");
        Expect("EnglishRequest.Scope EnglishRequest.Scroll");
        Expect("Guided.Parse");
        Expect("Hit.ReplyLabel Hit.Safe Hit.WritableComposer");
        Expect("Intent.Eligible Intent.SafeLabel");
        Expect("Listening.Grammar Listening.Match Listening.MayAuto Listening.ResolveFinal");
        Expect("Listening.ValidWake");
        Expect("LiteralDraft.Composer LiteralDraft.Fits LiteralDraft.IsRequest LiteralDraft.Payload");
        Expect("LiteralDraft.UnclearComposer LiteralDraft.Valid");
        Expect("LiveSpeech.HasUnmatchedWords");
        Expect("LiveSpeech.Write LiveSpeech.Read LiveSpeech.Seek LiveSpeech.ReplyReplay LiveSpeech.Finish LiveSpeech.Abort");
        Expect("LocalIntentResolver.Resolve");
        Expect("Motion.AdvanceFrame Motion.Ease Motion.FrameStep");
        Expect("NamedWindowPresentation.Choose");
        Expect("NavigationLexicon.Ambiguous NavigationLexicon.Parse NavigationLexicon.Result.SameDestination");
        Expect("Needle.Eligible Needle.Match");
        Expect("OfflineGrammar.CanTry OfflineGrammar.DiagnosticKnownRoutine OfflineGrammar.MissingRoutineConfirmation OfflineGrammar.Pick");
        Expect("OfflineGrammar.RoutineName OfflineGrammar.ScrollReplayName OfflineGrammar.ScrollReviewStep");
        Expect("PaneRequest.PageGoal PaneRequest.Parse");
        Expect("Personal.Draft Personal.Quick Personal.Revise Personal.Valid");
        Expect("Personal.Words");
        Expect("RecognitionBudget.MayDeliver RecognitionBudget.Within");
        Expect("ScrollChoice.Select");
        Expect("ScrollMeasurement.AnchorMoved ScrollMeasurement.AnchorRank ScrollMeasurement.BodyRank ScrollMeasurement.CanMove");
        Expect("ScrollMeasurement.Confirmed ScrollMeasurement.ContentRow ScrollMeasurement.Eligible ScrollMeasurement.Fresh");
        Expect("ScrollMeasurement.Progressed ScrollMeasurement.Reached ScrollMeasurement.RowMoved ScrollMeasurement.SamePosition");
        Expect("ScrollMeasurement.SameView ScrollMeasurement.SettleDelay ScrollMeasurement.Usable");
        Expect("ScrollTrack.AcrossInside ScrollTrack.ClipBottom ScrollTrack.Same ScrollTrack.VerticalInside");
        Expect("SoundGate.FastEscape SoundGate.FastFinal SoundGate.Feed");
        Expect("Speech.Affirms Speech.ReviewableApp");
        Expect("SpokenIntents.Resolve");
        Expect("StartupUpdates.Allowed StartupUpdates.Check");
        Expect("Voice.ApplyScrollSize Voice.ApprovesSpeech Voice.BoundCloseWord Voice.GuardedAffirm");
        Expect("Voice.MovementItem Voice.Negative Voice.NormalizeReply");
        Expect("Intent.Accepts",168);
        Expect("NamedWindowPresentation.Decide",10);
        Expect("RecognitionBudget.Command",4);
        Expect("Voice.AutoCanRun",48);
        Expect("Voice.FieldReview",12);
    }
    static int Main(string[] args) {
        try {return Run(args);}
        catch(Exception e) {Console.Error.WriteLine(e);return 2;}
    }
    static int Run(string[] args) {
        Register();
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        if(args.Length>1)throw new ArgumentException("Optional output directory only");
        ScrollLanguage();
        Geometry();
        Measurements();
        Tracks();
        ContentPeers();
        Timing();
        SpeechDecisions();
        CaptureTiming();
        Streams();
        Fields();
        Dictation();
        ComposerTargets();
        Navigation();
        UpdatePolicy();
        Consent();
        FinalRequests();
        WakeAndLabels();
        GuidedPanes();
        Preferences();
        Replies();
        WindowChoice();
        Rendering();
        RegisteredNames();
        var rows=new List<string>{"function\tdistinct\tfailed\tcoverage"};
        bool ok=true;
        foreach(string name in Required.Keys.OrderBy(x=>x,StringComparer.Ordinal)) {
            int n=Seen[name].Count, exact=Required[name];
            bool covered=exact>0?n==exact:n>=1000;
            string status=covered?(exact>0?"exhaustive":"1000+"):"INCOMPLETE";
            string row=name+"\t"+n+"\t"+Failed[name]+"\t"+status;
            Console.WriteLine(row);rows.Add(row);
            ok&=covered && Failed[name]==0;
        }
        if(args.Length>0) {
            Directory.CreateDirectory(args[0]);
            File.WriteAllLines(Path.Combine(args[0],"counts.tsv"),rows);
            File.WriteAllLines(Path.Combine(args[0],"failures.tsv"),new[]{"function\tinput\texpected\tactual"}.Concat(Failures));
        }
        Inventory(args.Length==0?null:args[0]);
        Console.WriteLine("{0} groups, {1} distinct cases, {2} failures",Required.Count,Seen.Values.Sum(x=>x.Count),Failures.Count);
        return ok?0:1;
    }
}
