using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Batto {
    // One owner for the capture lease, pending confirmation and asynchronous continuations.
    sealed partial class Voice {
        readonly IVoiceHost app;
        internal readonly VoiceDiagnostics Diagnostics=new VoiceDiagnostics();
        internal readonly CommandTrace Trace=new CommandTrace();
        CommandTrace.Attempt traceAttempt;
        void TraceBegin(CommandTrace.Input input){
            traceAttempt=Trace.Begin(input);
        }
        void Mark(CommandTrace.Code code){if(traceAttempt!=null)traceAttempt.Mark(code);}
        void TraceEnd(CommandTrace.Code reason){
            Trace.End(traceAttempt,reason);traceAttempt=null;
        }
        void TraceTarget(Target current){
            if(current!=null)current.TraceAttempt=traceAttempt;
            Mark(CommandTrace.Code.OwnerCaptured);
        }
        void TraceOperation(Item item){
            if(traceAttempt==null || item==null)return;
            CommandTrace.Operation category;
            if(item.Guide!=null)category=item.Guide.Verb=="pane" ? CommandTrace.Operation.ScrollPosition :
                item.Guide.Verb=="browser" || item.Guide.Verb=="switch" ? CommandTrace.Operation.BrowserNavigation :
                item.Guide.Verb=="focus" ? CommandTrace.Operation.ControlFocus :
                item.Guide.Verb=="routine" ? CommandTrace.Operation.ExplicitRoutine : CommandTrace.Operation.Review;
            else switch(item.Kind){
                case Kind.Scroll:category=CommandTrace.Operation.Scroll;break;
                case Kind.Focus:category=CommandTrace.Operation.ComposerFocus;break;
                case Kind.SearchField:category=CommandTrace.Operation.SearchFocus;break;
                case Kind.Control:case Kind.ReviewClose:category=CommandTrace.Operation.ControlFocus;break;
                case Kind.App:category=CommandTrace.Operation.AppOpen;break;
                case Kind.Website:case Kind.Address:category=CommandTrace.Operation.SiteOpen;break;
                case Kind.NewTab:category=CommandTrace.Operation.TabOpen;break;
                case Kind.CloseTab:category=CommandTrace.Operation.TabClose;break;
                case Kind.CloseNamedWindow:category=CommandTrace.Operation.WindowClose;break;
                case Kind.Left:case Kind.Right:case Kind.Restore:category=CommandTrace.Operation.WindowMove;break;
                case Kind.Launcher:case Kind.Sites:category=CommandTrace.Operation.LocalUi;break;
                default:category=CommandTrace.Operation.Other;break;
            }
            traceAttempt.Identify(category);
        }
        internal readonly OfflineSpeech Offline=new OfflineSpeech();
        Catalog recoveryCatalog;
        int recoveryRevision=-1;
        System.Collections.Generic.HashSet<string> recoveryRoutines;
        internal readonly Overlay hud = new Overlay();
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(12) };
        readonly Stopwatch elapsed = new Stopwatch();
        Target turn;
        CatalogStamp turnCatalog;
        Target lastScroll;
        // A new scroll owns the pending receipt until its result is verified.
        // Any cancellation, timeout, or failed result retires the older ticket.
        // A completed old worker cannot recreate a ticket for a newer turn.
        Target scrollAttempt;
        void RetireScrollAttempt(){
            if(scrollAttempt==null)return;
            scrollAttempt=null;if(lastScroll!=null)Mark(CommandTrace.Code.PreviousScrollRevoked);Forget();
        }
        readonly Stopwatch sinceScroll = new Stopwatch();
        int direction;
        ICapture mic;
        SpeechTurn speech;
        int limit;
        long phaseVersion; // A restarted phase must not grant time to an older completion.
        BindingKey trigger;
        bool dictation;
        long decodedMs;
        internal int PresentationGeneration { get; private set; }
        internal bool Active { get { return turn != null || handsFree; } }

        readonly Window panel;
        readonly WindowMoves moves;
        internal Voice(IVoiceHost parent, Window launcher=null, WindowMoves sharedMoves=null) {
            moves=sharedMoves ?? new WindowMoves();
            panel=launcher;
            pillSize=hud.SizeControl;
            if (launcher!=null) launcherSize=new WindowScale(launcher,false);
            app = parent;
            RefreshTheme();
            hud.Cancel = () => { if(pending!=null) End("Canceled."); else Stop(); };
            tick.Tick += (s, e) => Tick();
        }

        internal void RefreshTheme() {
            hud.Theme(app.Prefs.Theme);
            if (panel!=null) hud.PanelTheme(panel);
        }

        void Forget() {
            if (lastScroll != null) lastScroll.Dispose();
            lastScroll = null;
            direction = 0;
        }

        internal void Stop(string message = "", bool keepDirection = false) {
            ++PresentationGeneration;
            Diagnostics.TurnEnded();
            RetireScrollAttempt();
            TraceEnd(CommandTrace.Code.AttemptRetired);
            interruptible=false;interruption.Clear(false);
            if(!keepDirection) ClearHints();
            ClearMark();
            bool listening=handsFree;
            if(listening)Speech.ReleaseWarm();
            handsFree = armed = afterWake = false;
            wakeBinding = null;
            gate.Clear(false);
            if (!keepDirection) Forget();
            var prior = turn;
            turn = null;
            if (speech != null) { speech.Audio.Abort(); speech = null; }
            if (prior != null) prior.Dispose();
            ClearApproval();
            tick.Stop();
            app.Unregister(10);
            if (mic != null) {
                try { mic.Dispose(); }
                catch (System.IO.IOException) { Application.Current.Shutdown(1); return; }
                mic = null;
            }
            hud.Hide();
            if(listening && ListeningChanged!=null) ListeningChanged();
            if (message != "") {
                app.Status(message);
                hud.Receipt(message);
                Phase(2400);
            }
        }

        void Phase(int milliseconds) {
            phaseVersion++; limit = milliseconds; elapsed.Restart(); tick.Start();
        }

        bool Held() {
            return trigger.Held(app.Down);
        }

        void Tick() {
            CheckHints();
            if (annotated!=null && (!annotated.Valid || app.Down(27))) ClearMark();
            if (lastScroll != null && (sinceScroll.ElapsedMilliseconds > 10000 || !lastScroll.Valid)) Forget();
            if (!Active) {
                if (elapsed.ElapsedMilliseconds > limit) {
                    hud.Hide();
                    if (lastScroll == null && annotated==null && hints==null) tick.Stop();
                }
                return;
            }
            if (app.Down(27)) { Mark(CommandTrace.Code.Cancelled);Stop(); return; }
            if (turn!=null && turn.TakenOver) { Mark(CommandTrace.Code.TargetChanged);End("Input changed. Paused."); return; }
            if (pending!=null && !CurrentApproval(pending)) {
                Mark(CommandTrace.Code.BindingDenied);End("Confirmation expired or the target changed."); return;
            }
            if (handsFree) { PumpHandsFree(); return; }
            if (turn.Cancellation.IsCancellationRequested || (mic != null && (!turn.Valid || !hud.Visible))) {
                Mark(CommandTrace.Code.TargetChanged);Stop("The target changed. Try again."); return;
            }
            if (elapsed.ElapsedMilliseconds > limit) { Mark(CommandTrace.Code.BudgetExpired);Diagnostics.TurnBudgetEnded(); Stop("Time’s up. Hold to try again."); return; }
            if (mic == null) return;
            if (speech.Binding.IsCompleted && !speech.Binding.Result) { Mark(CommandTrace.Code.BindingDenied);Stop("Can’t verify this window. Try again."); return; }
            if (speech.Audio.Failed) { Mark(CommandTrace.Code.CaptureUnavailable);Stop("Local speech unavailable. Try again or type."); return; }
            if (!Held()) { Release(); return; }
            if (!mic.Pump()) { Mark(CommandTrace.Code.CaptureUnavailable);Stop("Audio interrupted. Hold to try again."); return; }
            if (!approvalCapture) hud.Show(dictation ? (speech.Audio.Partial=="" ? "Listening for a draft" : speech.Audio.Partial) : "Listening for a command",
                String.Format("Release to finish   ·   {0}s left", 20 - elapsed.ElapsedMilliseconds / 1000));
        }

        internal async void Start(int heldKey, bool draft, string keyboardAction = null) {
            ++PresentationGeneration;
            if(keyboardAction!=null && app.Prefs.Catalog.NeedsClarification(keyboardAction)) {
                app.Status("Rephrase as a command.");return;
            }
            var capturedCatalog=new CatalogStamp(app.Prefs.Catalog);
            var address=keyboardAction==null ? null : Catalog.Address(keyboardAction);
            var action=keyboardAction==null || keyboardAction.Length>128 ? null : app.Prefs.Catalog.Exact(keyboardAction);
            bool keepListening=handsFree && keyboardAction!=null && (address!=null || Guided.Parse(keyboardAction)!=null ||
                EnglishRequest.Field(keyboardAction)!=FieldRole.None || EnglishRequest.Scroll(EnglishRequest.Body(keyboardAction))!=null ||
                (action!=null && (action.Kind==Kind.NewTab || action.Kind==Kind.CloseTab || action.Kind==Kind.Scroll)));
            if (keepListening && Busy){Mark(CommandTrace.Code.ActivationBusy);return;}
            if (pending!=null) {
                // A second activation never retires the proposal or the ambient capture.
                if (!handsFree && !draft && keyboardAction==null) HoldApproval(heldKey);
                return;
            }
            if (handsFree && !keepListening) Stop("",true);
            if (Active && !keepListening){Mark(CommandTrace.Code.ActivationBusy);return;}
            bool keyboardOnly = keyboardAction != null;
            if(!keepListening)Stop("", true);
            if (!keyboardOnly && !app.Prefs.Voice) { app.Settings(); return; }
            trigger = heldKey == 1 || keyboardOnly ? new BindingKey(heldKey) : app.Prefs.Keys[draft ? 3 : 2];
            dictation = draft;
            if (!keyboardOnly && !Held()) return;
            if(!draft)TraceBegin(keyboardOnly?CommandTrace.Input.Typed:CommandTrace.Input.Hold);
            if(keyboardOnly)TraceOperation(action??address);
            var owner = app.Foreground();
            if (owner == null) { Mark(CommandTrace.Code.OwnerMissing);Stop("Choose an app and try again."); return; }
            var saved = owner.Self && !draft ? app.TakeBrowser() : null;
            if((saved==null && !Allowed(owner,keyboardAction)) ||
                (saved!=null && !Allowed(saved.Scope,keyboardAction))) {
                if(saved!=null)saved.Dispose();
                Mark(CommandTrace.Code.OwnerRestricted);
                Stop("Restricted to "+lockedApp+".");return;
            }
            if (!keepListening && !app.Register(10, 0x4000, 27)) {
                if (saved != null) saved.Dispose();
                Stop("Esc unavailable. Check your shortcuts."); return;
            }
            pointer=System.Windows.Forms.Cursor.Position;
            var current = turn = saved ?? new Target(owner);
            turnCatalog=capturedCatalog;
            TraceTarget(current);
            if(saved!=null)Mark(saved.ManagedScroll?CommandTrace.Code.ScopeManaged:saved.HasPage?
                CommandTrace.Code.ScopeBrowser:CommandTrace.Code.ScopeChromeOnly);
            if (keyboardOnly) {
                Phase(3200);
                hud.Show("Checking the active window…", keepListening ? "Mic on" : "Microphone off");
                bool bound = saved != null || await Task.Run(() => current.Pin());
                if (current != turn) return;
                Mark(bound&&current.Valid?CommandTrace.Code.BindingAccepted:CommandTrace.Code.BindingDenied);
                if (!bound || !current.Valid) { Stop("Can’t verify this window. Try again."); return; }
                if(TryGuide(current,keyboardAction,true,true))return;
                if(action!=null && action.Kind==Kind.CloseTab) OfferApproval(current,action);
                else if(address!=null) OfferApproval(current,address);
                else if(action==null) await Suggest(current,keyboardAction);
                else {
                    var selected=action.Kind==Kind.Scroll ? ScrollSize(action,Catalog.Clean(keyboardAction),current.AppName) : action;
                    if(!BindScrollFollowUp(selected,current,lastScroll,direction,sinceScroll.ElapsedMilliseconds)){
                        Mark(CommandTrace.Code.PreviousScrollMismatch);Forget();End("Which way? Say up or down.");return;
                    }
                    Execute(current,selected,action.Kind==Kind.NewTab);
                }
                return;
            }
            hud.Show(draft ? "Listening for a draft" : "Listening for a command", "Release to finish");
            if (!Held() || !current.Valid || !hud.Visible) { Stop("Hold to speak."); return; }
            if(!draft && Offline.Enabled) StartLocalPreparation();
            speech = NewVoiceTurn(draft ? new string[0] : Speech.Commands(app.Prefs.Catalog,true,current.IsLauncher),current,
                saved == null ? null : Task.FromResult(true),"",draft?RecoveryScope.None:RecoveryScope.Command);
            if(!draft){speech.Audio.Diagnostics=Diagnostics.Begin(traceAttempt);Mark(CommandTrace.Code.HoldCapture);}
            mic = app.Recorder((block, size) => {if(!draft){Trace.InputObserved();Diagnostics.Input(block,size);}speech.Audio.Write(block,0,size);});
            if (!mic.Start()) { Mark(CommandTrace.Code.CaptureUnavailable);Stop("Check microphone access in Windows."); return; }
            Phase(19800);
            Tick();
        }

        async void Release() {
            endpoint=0;
            completionClock.Restart();
            var current = turn;
            bool captured;
            try { captured = mic.Finish(true); }
            catch (System.IO.IOException) { Stop(); Application.Current.Shutdown(1); return; }
            mic = null;
            if (!captured) { Mark(CommandTrace.Code.CaptureUnavailable);Stop("Try holding a little longer."); return; }
            if (!approvalCapture) Phase(Offline.CommandWait(9500));
            // Do not remove then re-create a pending prompt while checking the same reply.
            if(!approvalCapture)hud.Show(Offline.Enabled && !Offline.Ready ? "Preparing local speech." : "Recognizing locally.", "Microphone off");
            else if(pending!=null)ShowApproval(pending);
            await Recognize(current);
        }

        void StartLocalPreparation(){if(Offline.Enabled)Offline.Prepare();}
        SpeechTurn NewVoiceTurn(string[] grammar,Target current,Task<bool> binding,string wake,RecoveryScope scope) {
            var editor=app as Launcher;
            bool control=!dictation && (editor==null || !editor.Reviewing);
            bool commandCapture=control && scope==RecoveryScope.Command;
            bool local=control && Offline.Enabled;
            if(!local)scope=RecoveryScope.None;
            if(scope==RecoveryScope.Command && (recoveryCatalog!=app.Prefs.Catalog || recoveryRevision!=app.Prefs.Catalog.AliasRevision)) {
                recoveryCatalog=app.Prefs.Catalog;recoveryRevision=recoveryCatalog.AliasRevision;recoveryRoutines=OfflineGrammar.RoutineVocabulary(recoveryCatalog);
            }
            // A pending scroll has no recovery scope. It may still check an
            // existing reply against the same audio without granting recovery.
            bool useLocal=local && (scope!=RecoveryScope.None || Voice.ReplyGrammar(grammar));
            var captured=new SpeechTurn(grammar,current.Cancellation,current.Pin,binding,wake,useLocal?Offline:null,scope,
                scope==RecoveryScope.Command?recoveryRoutines:null);
            captured.Audio.CommandCapture=commandCapture;
            return captured;
        }

        async Task Recognize(Target current) {
            var offered=approvalCapture ? pending : null;
            if (offered!=null) { approvalCapture=false; checkingApproval=true; }
            var capturedTurn=speech;
            var observed=capturedTurn.Audio.Diagnostics;
            if(observed!=null)observed.EndpointReached();
            var completion = capturedTurn.Finish();
            speech = null;
            var result = await completion;
            if (current != turn) return;
            var sample=capturedTurn.Audio.Diagnostics;
            if(sample!=null){
                var reason=!current.Valid || (capturedTurn.Binding.IsCompleted && !capturedTurn.Binding.Result) ? VoiceDiagnostics.Outcome.Target :
                    result==null ? (capturedTurn.Audio.LocalWordsUnmatched ? VoiceDiagnostics.Outcome.UnmatchedWords : VoiceDiagnostics.Outcome.NoWords) :
                    result.ReviewApp ? VoiceDiagnostics.Outcome.ReviewApp :
                    result.ReviewTab ? VoiceDiagnostics.Outcome.ReviewTab :
                    result.Clear ? VoiceDiagnostics.Outcome.Matched :
                    offered!=null ? VoiceDiagnostics.Outcome.ReviewReply : VoiceDiagnostics.Outcome.Unclear;
                Diagnostics.Report(sample,reason,result!=null && result.Offline,
                    capturedTurn.Audio.NativeObservation,capturedTurn.Audio.FallbackObservation,capturedTurn.Audio.ReplayObservation);
            }
            decodedMs=completionClock.ElapsedMilliseconds;
            if (offered!=null) {
                if (pending==offered) ApprovalResult(offered,result);
                return;
            }
            if (!current.Valid) { Mark(CommandTrace.Code.TargetChanged);End("The target changed. Try again."); return; }
            if(!dictation && result!=null) {
                var isolated=Catalog.Clean(result.Text);
                if(Speech.Affirms(isolated) || isolated=="no thanks") {End("Nothing is waiting for confirmation.");return;}
            }
            bool bound=await capturedTurn.Binding;
            if(!RecognitionBudget.MayDeliver(current==turn,current.Valid,bound,current.Cancellation.IsCancellationRequested,elapsed.ElapsedMilliseconds,limit)) {
                if(current==turn) { Mark(CommandTrace.Code.BindingDenied);End(bound ? "Voice target expired or changed. Try again." : "Couldn't verify this window. Try BATTO's launcher."); }
                return;
            }
            Mark(CommandTrace.Code.BindingAccepted);
            if(handsFree && endpoint>0 && endpoint<SoundGate.FullSilenceMs && result!=null) {
                if(!SoundGate.FastFinal(result,afterWake ? "" : Wake)){End("Try the full command again.");return;}
            }
            var editor=app as Launcher;
            if(!dictation && (editor==null || !editor.Reviewing) && app.Prefs.Auto && result!=null && result.Clear && !result.Offline &&
                current.IsBrowser && current.HasTab && TryExplicitClose(current,result)) return;
            if(current.IsLauncher && editor!=null && editor.Reviewing && !dictation) {
                End("");
                if(result!=null)editor.ReviewCommand(result.Text);
                return;
            }
            if(!dictation && !handsFree && !approvalCapture && pending==null && current.HasPage &&
                !current.IsLauncher && (editor==null || !editor.Reviewing)) {
                bool allowAuto;
                var move=HeldScroll(app.Prefs.Catalog,result,out allowAuto);
                if(move!=null) {
                    Route(current,ScrollSize(move,move.Name,current.AppName),allowAuto);return;
                }
            }
            // Only a deliberate command hold can show this proposal. It
            // uses the existing target-bound confirmation even in Auto.
            int reviewStep=capturedTurn.Audio.ReviewScrollStep;
            if(!dictation && !handsFree && !approvalCapture && pending==null && current.IsBrowser &&
                current.HasPage && (result==null || !result.Clear) && (reviewStep==2 || reviewStep==-2)){
                string request=reviewStep==2 ? "scroll down" : "scroll up";
                var review=app.Prefs.Catalog.Scroll(request);
                if(review!=null && review.Step==reviewStep){
                    OfferApproval(current,ScrollSize(review,request,current.AppName));return;
                }
            }
            if(capturedTurn.Audio.UnresolvedScroll && !dictation && !handsFree && !approvalCapture &&
                pending==null && current.IsBrowser && current.HasPage && !current.IsLauncher &&
                (editor==null || !editor.Reviewing) && (result==null || (!result.Clear && !result.Website &&
                !result.Guided && !result.ReviewApp && !result.ReviewTab && !Negative(result.Text)))) {
                Mark(CommandTrace.Code.NoMatch);
                End("No scroll. Say 'scroll the page up' or 'scroll the page down'.");return;
            }
            if(result!=null && result.ReviewTab) {
                var tab=app.Prefs.Catalog.Exact(result.Text);
                if(!dictation && (!handsFree || afterWake || Wake=="") && current.IsBrowser &&
                    tab!=null && (tab.Kind==Kind.CloseTab || tab.Kind==Kind.NewTab)) {
                    if(app.Prefs.Auto) End("No tab changed. Say the full tab command again.");
                    else OfferApproval(current,tab);
                }
                else End("Choose the browser tab and repeat the command.");
                return;
            }
            if(result!=null && result.ReviewApp) {
                var candidate=app.Prefs.Catalog.Exact(result.Text);
                // This is a suggestion from an uncertain acoustic match, not authority to execute.
                // Never offer this across a wake gate, during dictation, or for a URL/shell action.
                if(!dictation && (!handsFree || afterWake || Wake=="") &&
                    candidate!=null && candidate.Kind==Kind.App && app.Prefs.Catalog.CanOpen(candidate))
                    UncertainLaunch(current,candidate);
                else End("Couldn't verify that app. Try the launcher.");
                return;
            }
            if(!dictation && result!=null && (result.Clear || !handsFree || afterWake || result.Guided)) {
                string spoken=result.Text;
                if(handsFree && !afterWake && Wake!="") {
                    if(!spoken.StartsWith(Wake+" ",StringComparison.OrdinalIgnoreCase))spoken="";
                    else spoken=spoken.Substring(Wake.Length+1);
                }
                if(TryGuide(current,spoken,false,result.Clear || result.Guided,result.Clear,
                    result.Guided && result.Offline))return;
            }
            if(!dictation && !approvalCapture && pending==null && result!=null && result.Clear) {
                string utterance=Listening.Match(result,handsFree && !afterWake ? Wake : "");
                if(!String.IsNullOrWhiteSpace(utterance) && await TryNamedVoiceIntent(current,utterance))return;
            }
            if (!dictation && result!=null && !String.IsNullOrWhiteSpace(result.Text)) {
                var words=Catalog.Clean(result.Text);
                if(handsFree && !afterWake && Wake!="") {
                    if(!words.StartsWith(Wake+" ",StringComparison.Ordinal))words="";
                    else words=words.Substring(Wake.Length+1);
                }
                if(!result.Clear && result.Website && words!="") {
                    var candidate=app.Prefs.Catalog.Exact(words);
                    if(candidate!=null && candidate.Launchable) { UncertainLaunch(current,candidate); return; }
                }
                if(Catalog.WebRequest(words) && !words.StartsWith("write on screen ",StringComparison.Ordinal)) {
                    var known=app.Prefs.Catalog.Exact(words);
                    if(known==null) {
                        bool unclear;
                        var site=Catalog.ResolveAddress(words,true,out unclear);
                        if(unclear){End("Name one browser or paste the exact address.");return;}
                        if(site!=null && result.Website)OfferApproval(current,site);
                        else if(site!=null && result.Clear && !approvalCapture && pending==null &&
                            site.Kind==Kind.Address && site.Path!=null && site.Path.StartsWith("https://www.reddit.com/r/",StringComparison.Ordinal) &&
                            current==turn && current.Valid && current.Claim()) {
                            // A clear community request without the dedicated address
                            // recognition signal can open only BATTO's local preview.
                            // Keep every letter. Never browse, guess a correction or send
                            // the query. The user can edit/choose the disclosed destination.
                            End("");app.ShowResults(site.Path,true,true);
                        } else End("Name the community or paste its exact address.");
                        return;
                    }
                }
            }
            if (handsFree) {
                // A verified standalone wake grants one free-form request. Unclear ambient speech is ignored.
                if (afterWake && result!=null && !result.Clear && (app.Prefs.CanMatch || app.Prefs.CanNavigate)) await Suggest(current,result.Text);
                else AmbientResult(current,result,capturedTurn.Audio.LocalWordsUnmatched);
                return;
            }
            if (result == null || String.IsNullOrWhiteSpace(result.Text)) {
                Stop(capturedTurn.Audio.LocalWordsUnmatched ? "Recognized words, but couldn't verify a command. Try again or type it." : "Try again or type a command."); return;
            }
            var phrase=result.Text.Trim();
            // Common movement never enters general intent resolution or model suggestions.
            if (!dictation && result.Clear) {
                var scroll=app.Prefs.Catalog.Scroll(Catalog.CommandText(phrase));
                if(scroll!=null) { Route(current,ScrollSize(scroll,Catalog.CommandText(phrase),current.AppName),true); return; }
            }
            if (!dictation && ScreenCommand(current,result.Clear ? Catalog.Clean(phrase) : "",phrase)) return;
            if (!dictation && result.Clear && current.IsLauncher && app.Prefs.Catalog.Exact(phrase)==null) {
                var named=app.Prefs.Catalog.Exact("open "+phrase);
                if(named!=null && named.Launchable) { Route(current,named,true); return; }
            }
            var intent=dictation ? null : SpokenIntents.Resolve(app.Prefs.Catalog,result);
            if(intent!=null && intent.Item!=null && intent.Item.OpensPanel) {
                if(result.Clear && !intent.Corrected) Route(current,intent.Item,true);
                else End("Say “open launcher” to show BATTO.");
                return;
            }
            if (!dictation && intent.Decision==SpokenDecision.Cancelled) { Stop("Listening stopped."); return; }
            if (!dictation && intent.Decision==SpokenDecision.ConfirmationWord) { Stop("Nothing is waiting for confirmation."); return; }
            if (!dictation && intent.Decision==SpokenDecision.Candidate &&
                (!intent.Item.Launchable || result.Clear || intent.Corrected)) {
                var item=intent.Item.Kind==Kind.Scroll ? ScrollSize(intent.Item,phrase,current.AppName) : intent.Item;
                Route(current,item,intent.AllowAuto); return;
            }
            if (!dictation && intent.Decision!=SpokenDecision.Preview &&
                (intent.Decision!=SpokenDecision.Candidate || !intent.Item.Launchable)) {
                await Suggest(current,phrase,!result.Clear);
                return;
            }
            bool same=await Task.Run(()=>current.Recheck());
            if (current!=turn) return;
            if (!same || !current.Valid) { Mark(CommandTrace.Code.TargetChanged);Stop("The target changed. Try again."); return; }
            if (dictation) {
                if(!LiteralDraft.Valid(result.Text)){End("Keep the dictated text to 1-4096 characters.");return;}
                await Review(current,result.Text,false,true,true);return;
            }
            Stop();
            app.ShowResults(intent.Decision==SpokenDecision.Preview ? intent.Query : intent.Item.Name,true);
        }

        async Task Suggest(Target current,string phrase,bool uncertainSpeech=false) {
            interruptible=handsFree;
            current.GuardInput();
            string request=Catalog.Clean(phrase).TrimEnd('.', '?','!');
            if(!current.Valid || EnglishRequest.BareQuestion(phrase) || !Intent.Eligible(request)) { Mark(CommandTrace.Code.NoMatch);End("Try one action at a time."); return; }
            if(!app.Prefs.CanMatch && !(current.IsBrowser && app.Prefs.CanNavigate && Needle.Eligible(request))) {
                Mark(CommandTrace.Code.NoMatch);
                End(uncertainSpeech ? "I couldn't verify that command. Repeat it or type it." : "No match. Check Voice → Models.");
                return;
            }
            hud.Show("Finding a match…",handsFree ? "Local model · Mic on" : "Local model · Mic off");
            Phase(4500);
            long responsePhase=phaseVersion; int responseLimit=limit;
            var item=await Task.Run(()=>{
                if(!current.Recheck()) return null;
                var match=app.Prefs.CanMatch ? Intent.Suggest(request,app.Prefs.Catalog,current,current.Cancellation) : null;
                if(match!=null || !current.IsBrowser || !app.Prefs.CanNavigate) return match;
                var action=Needle.Suggest(request,current.Cancellation);
                return action==null ? null : app.Prefs.Catalog.Exact(action);
            });
            if(current!=turn || responsePhase!=phaseVersion) return;
            if(item==null || !current.Valid) { Mark(item==null?CommandTrace.Code.NoMatch:CommandTrace.Code.TargetChanged);End("No clear match. Name the app or control."); return; }
            if(!RecognitionBudget.Within(elapsed.ElapsedMilliseconds,responseLimit)) { Mark(CommandTrace.Code.BudgetExpired);Diagnostics.TurnBudgetEnded();End("Voice target expired or changed. Try again."); return; }
            Route(current,item,item.DirectFocus);
        }

        internal static bool AutoCanRun(Kind kind,bool clear) {
            if(!clear)return false;
            switch(kind){
            // Known installed apps, catalog websites and native local controls have additional
            // existing target/allowlist checks in Execute. New kinds default to review.
            case Kind.App:case Kind.Website:case Kind.Focus:case Kind.SearchField:case Kind.Scroll:
            case Kind.Left:case Kind.Right:case Kind.Restore:case Kind.Control:case Kind.NewTab:
            case Kind.Launcher:case Kind.Sites:return true;
            default:return false;
            }
        }
        bool TryExplicitClose(Target current,Transcript result) {
            string words=Listening.Match(result,handsFree && !afterWake ? Wake : "");
            var tab=app.Prefs.Catalog.SelectedTabToClose(words,current.AppName);
            if(tab==null)return false;
            // CloseTab posts only the verified native close request; unsaved-data prompts belong to the browser.
            Execute(current,tab,true);return true;
        }
        void UncertainLaunch(Target current,Item item) {
            // Auto must not turn single-engine guesses into clicks or yes/no loops.
            // Leave listening armed for a fresh, complete request; don't queue an app.
            if(app.Prefs.Auto && (item.Kind==Kind.App || item.Kind==Kind.Website || item.Kind==Kind.NewTab)){
                Diagnostics.Route(VoiceDiagnostics.Routing.Unclear);
                Mark(CommandTrace.Code.Unclear);
                string label=item.Kind==Kind.App ? "app" : "tab";
                End("No "+label+" opened. Say 'open "+item.Name+"'.");return;
            }
            OfferApproval(current,item);
        }
        // Both typed and final spoken routes use the same previous verified
        // document/time predicate. Target still checks exact pane, settled
        // offset, focus and one-shot claim before any request.
        internal static bool BindScrollFollowUp(Item item,Target current,Target previous,int priorDirection,long ageMs){
            if(item==null || item.Kind!=Kind.Scroll || (item.Step!=0 && item.Step!=3))return true;
            int step=Catalog.FollowUp(item.Step,priorDirection,current!=null && current.SameDocument(previous),ageMs);
            if(step==0 || previous==null)return false;
            if(item.RepeatAmount) {
                step=previous.VerifiedScrollStep;
                if(Math.Sign(step)!=priorDirection)return false;
            }
            item.Step=step;item.ScrollSource=previous;return true;
        }
        void Route(Target current, Item item, bool clear) {
            TraceOperation(item);
            if(item.OpensPanel) {
                if(current!=turn || !current.Claim()) { End(""); return; }
                End("");
                app.ShowResults("",true,item.Kind==Kind.Sites);
                return;
            }
            if(!BindScrollFollowUp(item,current,lastScroll,direction,sinceScroll.ElapsedMilliseconds)){
                Mark(CommandTrace.Code.PreviousScrollMismatch);Forget();End("Which way? Say “up” or “down”.");return;
            }
            if (app.Prefs.Auto && AutoCanRun(item.Kind,clear)) { Mark(CommandTrace.Code.AutoAccepted);Diagnostics.Route(VoiceDiagnostics.Routing.AutoVerified); Execute(current,item,true); return; }
            Mark(CommandTrace.Code.ReviewRequired);Diagnostics.Route(VoiceDiagnostics.Routing.AwaitingApproval);
            current.ReleaseGuard();
            OfferApproval(current,item);
        }

        async void Execute(Target current,Item item,bool approved=false) {
            TraceOperation(item);
            current.GuardInput();
            if(item!=null && item.Guide!=null) { await Navigate(current,item.Guide);return; }
            if (item==null || (item.Launchable && (!approved || !turnCatalog.Matches(app.Prefs.Catalog) ||
                !app.Prefs.Catalog.CanOpen(item)))) {
                End("Choose a known action first."); return;
            }
            Phase(3000);
            hud.Show("Checking " + item.Name + "…", handsFree ? "Microphone on" : "Microphone off");
            if(item.Kind==Kind.CloseNamedWindow) {
                bool eligible=approved && !app.Prefs.ReadOnly && item.NamedAppForClose!=null &&
                    app.Prefs.Catalog.Items.Contains(item.NamedAppForClose) && app.Prefs.Catalog.CanOpen(item.NamedAppForClose) &&
                    (lockedApp=="" || String.Equals(lockedApp,current.AppName,StringComparison.OrdinalIgnoreCase));
                bool requested=eligible && await Task.Run(()=>current.RequestWindowClose(item.NamedAppForClose));
                if(current==turn)End(requested ? "Close requested. Review any save prompt." : "The window changed or refused the request.");
                return;
            }
            if(item.Kind==Kind.CloseTab) {
                bool closed=approved && await Task.Run(()=>current.CloseTab(item.Path));
                if(current==turn)End(closed ? "Close requested." : "Keep another tab open and check the active tab.");
                return;
            }
            if(item.Kind==Kind.NewTab && current.IsBrowser && (item.Path=="" || item.Path==current.AppName)) {
                bool opened=await Task.Run(()=>current.OpenTab());
                if(current==turn)End(opened ? "Opened a new tab." : "Couldn’t verify the tab bar.");
                return;
            }
            if (item.Kind==Kind.Control) {
                bool focused=await Task.Run(()=>current.FocusControl(item));
                if(current==turn) End(focused ? "Focused "+item.Hint+"." : "Control changed or unavailable.");
                return;
            }
            if (item.Kind==Kind.ReviewClose) {
                bool focused=await Task.Run(()=>current.ReviewClose());
                if (current==turn) End(focused ? "Review the focused button on GitHub to close." :
                    "On GitHub, choose Close pull request yourself.");
                return;
            }
            if (item.Kind == Kind.Scroll) {
                scrollAttempt=current;
                if(current.IsBrowser && !current.ManagedScroll)Phase(4500);
                if(current.ManagedScroll && item.ScrollSource!=null) {
                    Mark(CommandTrace.Code.PreviousScrollMismatch);End("Say scroll up or scroll down for another step.");return;
                }
                var scrollPoint=System.Windows.Forms.Cursor.Position;
                bool moved = await Task.Run(() => current.ScrollAtPointer(item.Step,item.ScrollSource,scrollPoint,item.ExplicitPage));
                if (current != turn) return;
                if (!moved) { End(current.ScrollFailure ?? "Scroll unverified. Check the page."); return; }
                scrollAttempt=null;Forget(); current.ReleaseGuard(); lastScroll = current; turn = null;
                direction = Math.Sign(item.Step); sinceScroll.Restart();
                End(current.ManagedScroll ? "Scrolled. Say scroll up or scroll down for another step." :
                    "Scrolled. Try “a little more”.", true);
                return;
            }
            if (item.Kind == Kind.Focus || item.Kind == Kind.SearchField) {
                bool search = item.Kind == Kind.SearchField;
                if (!(search ? current.HasSearch : current.HasEditor)) {
                    Mark(CommandTrace.Code.FieldMissingOrAmbiguous);End(search ? "Use a window with one search box." : "Use a window with one message composer."); return;
                }
                bool verified = await Task.Run(() => current.Focus(search));
                if (current == turn) End(verified ? (search ? "Search focused." : "Composer focused.") : "Focus unverified. Check the window.");
                return;
            }
            bool same = await Task.Run(() => current.Recheck() && (item.Guard==null || item.Guard()));
            if (current != turn) return;
            if ((!item.MovesWindow && !item.Launchable) || !same ||
                (item.Launchable && (!turnCatalog.Matches(app.Prefs.Catalog) || !app.Prefs.Catalog.CanOpen(item))) ||
                !current.Claim()) { Mark(CommandTrace.Code.TargetChanged);Diagnostics.Route(VoiceDiagnostics.Routing.TargetChanged); End("Target changed. Try again."); return; }
            if (item.MovesWindow) {
                current.TraceDispatch();
                var result=moves.Apply(current.Window,item.Kind);
                Mark(CommandTrace.Code.RequestedNotVerified);End(result);return; }
            if(lockedApp!="") {
                var launcher=app as Launcher;
                var start=Launcher.Destination(app.Prefs.Catalog,item,launcher==null ? current.AppName : launcher.Preferred(current.AppName));
                if(start==null || !String.Equals(System.IO.Path.GetFileNameWithoutExtension(start.FileName),lockedApp,StringComparison.OrdinalIgnoreCase)) {
                    End("Restricted to "+lockedApp+".");return;
                }
            }
            current.TraceDispatch();Mark(CommandTrace.Code.RequestedNotVerified);
            End("");
            Diagnostics.Route(VoiceDiagnostics.Routing.Started);
            app.OpenApp(item,current.AppName);
        }
    }
}
