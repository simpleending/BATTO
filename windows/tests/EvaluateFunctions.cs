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
        Expect("ScreenWritingSetup.CanDownload",36);
        Expect("ScreenWritingSetup.Install");
        Expect("Voice.HeldScroll LiteralDraft.ReplyBody");
        Expect("CommandTrace.Begin CommandTrace.Clear CommandTrace.End CommandTrace.InputObserved CommandTrace.Start CommandTrace.Stop CommandTrace.Snapshot");
        Expect("CommandTrace.Attempt.Append CommandTrace.Attempt.Capture CommandTrace.Attempt.Dispatch CommandTrace.Attempt.Finish");
        Expect("CommandTrace.Attempt.Identify CommandTrace.Attempt.Mark CommandTrace.Attempt.Render");
        Expect("VoiceDiagnostics.Begin VoiceDiagnostics.Describe VoiceDiagnostics.Enable VoiceDiagnostics.Input VoiceDiagnostics.Report");
        Expect("VoiceDiagnostics.Route VoiceDiagnostics.TurnBudgetEnded VoiceDiagnostics.TurnEnded");
        Expect("VoiceDiagnostics.Sample.Feed VoiceDiagnostics.Sample.Engine VoiceDiagnostics.Sample.EndpointReached VoiceDiagnostics.Sample.NativeWait VoiceDiagnostics.Sample.LocalDeadline");
        Expect("BindingKey.Held Shortcuts.Copy Shortcuts.Read Shortcuts.Set Shortcuts.Write");
        Expect("LiveSpeech.Hypothesis RoomTone.Clear RoomTone.Filter SoundGate.Clear SoundGate.Reset SoundGate.UseRoom");
        Expect("Catalog.Address Catalog.AliasShape Catalog.AmbiguousLaunch Catalog.Clean");
        Expect("Catalog.JoinSpoken Catalog.PageAddress Catalog.ParseAddress Catalog.ResolveAddress Catalog.SiteRequest");
        Expect("Catalog.BrowserId Catalog.BrowserRequest Catalog.SelectedTabToClose Catalog.Known Catalog.SemanticNavigation");
        Expect("Catalog.NavigationVocabulary Catalog.Rank Catalog.ShowKeys LiteralDraft.WellFormed");
        Expect("CloseWindowPolicy.CanPropose",64);
        Expect("Catalog.Scroll Voice.BindScrollFollowUp Personal.Rules Personal.Steps Voice.PersonalRequest Catalog.CanShow");
        Expect("Catalog.Gesture",118);
        Expect("Catalog.MeasuredPage",4);
        Expect("Catalog.CommandText Catalog.Exact Catalog.FollowUp Catalog.NavigationKey");
        Expect("Catalog.NeedsClarification Catalog.Search Catalog.TabScope Catalog.WebRequest");
        Expect("EnglishRequest.BareQuestion EnglishRequest.Body EnglishRequest.Field EnglishRequest.NavigationCandidate");
        Expect("EnglishRequest.Scope EnglishRequest.Scroll EnglishRequest.CompetingDirections");
        Expect("Guided.Parse Guided.Number");
        Expect("Hit.Matches Hit.ComposerQuery Voice.SafeZoom");
        Expect("BrowserLaunchPlan.Dispatch BrowserLaunchPlan.Resolve");
        Expect("Catalog.BrowserApp Catalog.BrowserFromName Catalog.BrowserLabel Catalog.CanOpen");
        Expect("Catalog.SetAlias CatalogStamp.Matches Item.InBrowser Item.InNewTab");
        Expect("OfflineGrammar.ForProposal Voice.ReplyGrammar");
        Expect("Catalog.IndexNamedTabs OfflineGrammar.Clean OfflineGrammar.Command OfflineGrammar.Affirm OfflineGrammar.Neg");
        Expect("OfflineGrammar.Blocks OfflineGrammar.CompatibleScrollPrefix OfflineGrammar.CommandHead");
        Expect("OfflineGrammar.LocalApp OfflineGrammar.NamedSite OfflineGrammar.PausedControl OfflineGrammar.RoutineVocabulary");
        Expect("OfflineGrammar.VerificationWords OfflineGrammar.ScrollVerificationWords");
        Expect("Voice.ConfirmPhrase",24);
        Expect("Hit.ReplyLabel Hit.Safe Hit.WritableComposer");
        Expect("ReviewField.Sensitive ReviewField.SafeContext");
        Expect(ExplicitHost+" "+WithDefault);
        Expect("Intent.Eligible Intent.SafeLabel");
        Expect("Listening.Grammar Listening.Match Listening.MayAuto Listening.ResolveFinal");
        Expect("Listening.ValidWake");
        Expect("LiteralDraft.Composer LiteralDraft.Fits LiteralDraft.IsRequest LiteralDraft.Payload");
        Expect("LiteralDraft.UnclearComposer LiteralDraft.Valid");
        Expect("LiveSpeech.HasUnmatchedWords");
        Expect("LiveSpeech.MarkCapturedWakePrefix LiveSpeech.BoundedReplay LiveSpeech.Flush LiveSpeech.SetLength");
        Expect("OfflineSpeech.CommandWait OfflineSpeech.ReadFully OfflineSpeech.ReadFrame");
        Expect(PlainDecode+" "+ObservedDecode);
        Expect("LiveSpeech.Write LiveSpeech.Read LiveSpeech.Seek LiveSpeech.ReplyReplay LiveSpeech.Finish LiveSpeech.Abort");
        Expect("EnglishRequest.CanRank LocalIntentResolver.Resolve");
        Expect("LocalIntentResolver.Tokens LocalIntentResolver.Bag LocalIntentResolver.Near LocalIntentResolver.Cover");
        Expect("LocalIntentResolver.Score LocalIntentResolver.Prefix LocalIntentResolver.Has LocalIntentResolver.Registered");
        Expect("LocalIntentResolver.ModelLabels Intent.Describe");
        Expect("LocalIntentResolver.Empty",1);
        Expect("LocalIntentResolver.TopicIndex");
        Expect("LocalIntentResolver.SimilarName LocalIntentResolver.CheckSpelling LocalIntentResolver.SupportsPurpose");
        Expect("Motion.AdvanceFrame Motion.Ease Motion.FrameStep");
        Expect("NamedWindowPresentation.Choose");
        Expect("NavigationLexicon.Ambiguous NavigationLexicon.Parse NavigationLexicon.Result.SameDestination");
        Expect("NavigationLexicon.Key NavigationLexicon.Of NavigationLexicon.One NavigationLexicon.Connector");
        Expect("NavigationLexicon.Article NavigationLexicon.Fresh NavigationLexicon.TrimFrame NavigationLexicon.HasLabel");
        Expect("NavigationLexicon.RegisteredEnding NavigationLexicon.RegisteredSpan NavigationLexicon.Register NavigationLexicon.BrowserAt");
        Expect("NavigationLexicon.Unqualified NavigationLexicon.EntityAt NavigationLexicon.ParseCore NavigationLexicon.Add");
        Expect("NavigationLexicon.AddAlias NavigationLexicon.Browser");
        Expect("Needle.Eligible Needle.Match");
        Expect("OfflineGrammar.CanTry OfflineGrammar.DiagnosticKnownRoutine OfflineGrammar.MissingRoutineConfirmation OfflineGrammar.Pick");
        Expect("OfflineGrammar.NeedsReplyCheck OfflineGrammar.CheckReply");
        Expect("OfflineGrammar.ScrollReplyWord Speech.ConfirmScrollReply");
        Expect("Arithmetic.Factor Arithmetic.Product Arithmetic.Sum Arithmetic.Take");
        Expect("LocalModels.DrivePath LocalModels.AvailableAttributes LocalModels.NamedTrial");
        Expect("ReviewField.Digest NamedWindowPresentation.SameFile");
        Expect("OfflineGrammar.RoutineName OfflineGrammar.ScrollReplayName OfflineGrammar.ScrollReviewStep");
        Expect("PaneRequest.PageGoal PaneRequest.Parse PaneRequest.Goal");
        Expect("PageKey.Same PageKey.SameDocument");
        Expect("Personal.Draft Personal.Quick Personal.Revise Personal.Valid");
        Expect("Personal.Words");
        Expect("RecognitionBudget.MayDeliver RecognitionBudget.Within");
        Expect("ScrollChoice.Select ScrollMeasurement.RetainNativePosition");
        Expect("ScrollMeasurement.AnchorMoved ScrollMeasurement.AnchorRank ScrollMeasurement.BodyRank ScrollMeasurement.CanMove");
        Expect("ScrollMeasurement.Confirmed ScrollMeasurement.ContentRow ScrollMeasurement.Eligible ScrollMeasurement.Fresh");
        Expect("ScrollMeasurement.Progressed ScrollMeasurement.Reached ScrollMeasurement.RowMoved ScrollMeasurement.SamePosition");
        Expect("ScrollMeasurement.SameView ScrollMeasurement.SettleDelay ScrollMeasurement.Usable");
        Expect("ScrollTrack.AcrossInside ScrollTrack.ClipBottom ScrollTrack.Same ScrollTrack.VerticalInside");
        Expect("SoundGate.FastEscape SoundGate.FastFinal SoundGate.Feed");
        Expect("Speech.Affirms Speech.ReviewableApp");
        Expect("Speech.ReplaySource Speech.ConfirmsRoutine");
        Expect("Speech.Decode Speech.DecodeStream Speech.DecodeStreamInner");
        Expect("SpeechTurn.Finish");
        Expect("Catalog.AddTab Speech.Commands Voice.ApprovalCue");
        Expect("Voice.CloseReplies Voice.AppReplies Voice.SizePhrases Guided.Read",1);
        Expect("Voice.CombineReplies",2);
        Expect("Voice.EchoPhrase",24);
        Expect("Voice.voiceEcho",9);
        Expect("BindingKey.ToString",416);
        Expect("Voice.Cell");
        Expect("Voice.GuideConfidence");
        Expect("ScrollMeasurement.ListPath");
        Expect("Page.UniqueScrollPane");
        Expect("Page.ElementContains Page.CurrentScrollPosition Page.Vertical Page.SameDocument Page.Same");
        Expect("Target.SameDocument Target.Changed Voice.RepeatScroll");
        Expect("Target.TraceMark Target.TraceDispatch Target.TraceResult Target.Claim Target.Dispose Target.Interrupt");
        Expect("ScrollGeometry.OwnsScroll",3);
        Expect("ScrollGeometry.Bounds ScrollGeometry.SameViewport ScrollGeometry.Matches Page.WaitForScrollMovement");
        Expect("CommandTrace.Current CommandTrace.Live CommandTrace.Add CommandTrace.Identify CommandTrace.Dispatch CommandTrace.Close CommandTrace.Clamp");
        Expect("VoiceDiagnostics.Amplitude VoiceDiagnostics.Level VoiceDiagnostics.Current VoiceDiagnostics.AggregateCurrent");
        Expect("VoiceDiagnostics.Retire VoiceDiagnostics.Finish VoiceDiagnostics.TraceStages");
        Expect("VoiceDiagnostics.DescribeStages",216);
        Expect("SpokenIntents.Resolve");
        Expect("StartupUpdates.Allowed StartupUpdates.Check");
        Expect("StartupUpdates.Hash StartupUpdates.Bytes StartupUpdates.Copy StartupUpdates.Parse");
        Expect("StartupUpdates.Digest StartupUpdates.CheckAsset StartupUpdates.Decode StartupUpdates.FileList");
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
        LastNativePosition();
        Tracks();
        ContentPeers();
        Timing();
        SpeechDecisions();
        DecodeCancellation();
        ReviewBoundaries();
        MovementAgreement();
        PaneAgreement();
        PaneAutoEvidence();
        ReadingLists();
        PaneNames();
        ProviderBounds();
        ProviderPositions();
        PaneRectangleChecks();
        PollMovement();
        ProviderDocuments();
        RepeatTargets();
        TargetEvents();
        TargetTraces();
        RetireTargets();
        AnchoredPage();
        SignalTransitions();
        KeyBindings();
        FormLabels();
        BrowserChoice();
        BrowserHosts();
        ApprovalTargets();
        TraceLifetimes();
        ObservationLifetimes();
        GestureEffects();
        PersonalCommands();
        CaptureTiming();
        Streams();
        TurnPublication();
        CommandCatalogs();
        FixedGrammars();
        ConfirmationWords();
        ApprovalPrompts();
        ReplyEvidence();
        ScrollReplyReplay();
        HoldAndDraftCases();
        ScreenWritingCases();
        ArithmeticBoundaries();
        IdentityBoundaries();
        ShortcutDisplay();
        GridExtent();
        TraceOwnership();
        DiagnosticLevels();
        DiagnosticOutcomes();
        DiagnosticOwnership();
        GrammarDecisions();
        FrameBoundaries();
        ReplaySources();
        CompetingScrollDirections();
        DecoderBoundaries();
        ReplayLimits();
        Fields();
        Dictation();
        ComposerTargets();
        FieldMetadata();
        Navigation();
        DestinationDecisions();
        SpokenAddresses();
        ClarifyWebTarget();
        BrowserTargets();
        NamedDestinations();
        RankedDestinations();
        IntentWords();
        TaskTopics();
        DescriptorLabels();
        IntentRivals();
        NamePronunciations();
        PronunciationDecisions();
        ConflictingNames();
        DisplayBindings();
        UpdatePolicy();
        TransferLimits();
        AssetContracts();
        ManifestContracts();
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
