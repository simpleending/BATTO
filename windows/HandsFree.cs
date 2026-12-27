using System;
using System.Threading.Tasks;
using System.Windows;

namespace Batto {
    // All state transitions happen on the launcher dispatcher. The recognizer and
    // window lookup receive only this segment's stream and cancellation token.
    sealed partial class Voice {
        readonly SoundGate gate = new SoundGate();
        bool handsFree, armed, afterWake, badBlock;
        readonly System.Diagnostics.Stopwatch recovered = new System.Diagnostics.Stopwatch();
        internal bool ListeningNow { get { return handsFree; } }
        internal bool Busy { get { return turn!=null; } }
        internal Action ListeningChanged;

        // Retire the old target on a palette transition without reopening the microphone.
        internal void PaletteChanged() {
            if(!handsFree) { Stop(); return; }
            ClearMark();
            Forget();
            End("");
        }
        string[] localCommands, wakeCommands, launcherCommands, launcherWake;
        Task<bool> wakeBinding;
        string Wake { get { return app.Prefs.Mode == ListenMode.Wake ? app.Prefs.Wake : ""; } }

        internal void Listen() {
            if (Active || !app.Prefs.Voice || app.Prefs.Mode == ListenMode.Hold) return;
            if (!app.SessionEvents) { Stop("Can’t detect screen lock. Use push to talk."); return; }
            Stop();
            StartLocalPreparation();
            dictation=false;
            localCommands = Speech.Commands(app.Prefs.Catalog);
            wakeCommands = Listening.Grammar(localCommands, Wake);
            launcherCommands=Speech.Commands(app.Prefs.Catalog,false,true);
            launcherWake=Listening.Grammar(launcherCommands,Wake);
            recovered.Reset();
            handsFree = true;
            Ready("");
            if (!hud.Visible) { Stop(); return; }
            if(!StartAmbientInput())return;
            tick.Start();
            if(ListeningChanged!=null) ListeningChanged();
        }

        bool StartAmbientInput() {
            badBlock=false;
            gate.Reset();
            interruption.Reset();
            var hum=new RoomTone();
            mic = app.Recorder((block, size) => {
                Trace.InputObserved();Diagnostics.Input(block,size);
                if (size != 640) { badBlock = true; return; }
                hum.Filter(block);
                if(interruptible && turn!=null && pending==null) {
                    // New speech interrupts uncommitted work without queuing a second action.
                    interruption.UseRoom(gate);
                    interruption.Feed(block,()=>{Mark(CommandTrace.Code.Interrupted);turn.Interrupt();return null;},null);
                    return;
                }
                if (!checkingApproval && (turn==null || gate.Speaking || armed || pending!=null))
                    gate.Feed(block, BeginSegment, speech == null ? null : speech.Audio);
            });
            if(mic.Start())return true;
            TraceBegin(CommandTrace.Input.Ambient);Mark(CommandTrace.Code.CaptureUnavailable);
            Stop("Check microphone access in Windows.");
            return false;
        }

        void RecoverAmbientInput() {
            Mark(CommandTrace.Code.CaptureUnavailable);
            if(!handsFree || !hud.Visible || !app.SessionEvents || !app.Prefs.Voice ||
                app.Prefs.Mode==ListenMode.Hold || (recovered.IsRunning && recovered.ElapsedMilliseconds<10000)) {
                Stop("Microphone interrupted. Start listening again.");return;
            }
            recovered.Restart();
            End("Reconnecting microphone…");
            var prior=mic;
            mic=null;
            try { prior.Dispose(); }
            catch(System.IO.IOException) { Stop(); Application.Current.Shutdown(1);return; }
            if(StartAmbientInput())Ready("Microphone reconnected. Repeat your command.");
        }

        void Ready(string note) {
            Speech.Warm(wakeCommands,Wake);
            hud.Show(Wake == "" ? "Always listening" : "Say “" + Wake + "”",
                "Mic on   ·   " + (note == "" ? (Wake=="hey batto" ? "Or say: start voice" : app.Prefs.Auto ? "Auto on" : "Ask before acting") : note),notice:note!="");
            elapsed.Restart();
            limit = note == "" ? Int32.MaxValue : 1800;
        }

        LiveSpeech BeginSegment() {
            ++PresentationGeneration;
            if (pending!=null) return BeginApprovalAudio(pending);
            TraceBegin(CommandTrace.Input.Ambient);
            if (turn == null) {
                var owner = app.Foreground();
                if(owner!=null && !Allowed(owner,null)){Mark(CommandTrace.Code.OwnerRestricted);TraceEnd(CommandTrace.Code.Finished);return null;}
                if (owner == null || (owner.Self && (panel==null || !panel.IsVisible ||
                    owner.Hwnd!=new System.Windows.Interop.WindowInteropHelper(panel).Handle))){Mark(CommandTrace.Code.OwnerMissing);TraceEnd(CommandTrace.Code.Finished);return null;}
                pointer=System.Windows.Forms.Cursor.Position;
                turn = new Target(owner);
                // Keep this binding through wake follow-up and approval capture.
                turnCatalog=new CatalogStamp(app.Prefs.Catalog);
            }
            if (!turn.Valid || (armed && elapsed.ElapsedMilliseconds > limit)){Mark(CommandTrace.Code.BindingDenied);TraceEnd(CommandTrace.Code.Finished);return null;}
            var current = turn;
            TraceTarget(current);
            var grammar=current.IsLauncher ? (armed ? launcherCommands : launcherWake) :
                (armed ? localCommands : wakeCommands);
            speech = NewVoiceTurn(grammar,current,armed ? wakeBinding : null,armed ? "" : Wake,armed || Wake=="" ? RecoveryScope.Command : RecoveryScope.Wake);
            speech.Audio.Diagnostics=Diagnostics.Begin(traceAttempt);
            afterWake = armed;
            armed = false;
            Phase(9300);
            hud.Show(afterWake || Wake == "" ? "Listening for a command" : "Listening for “" + Wake + "”", "Mic on   ·   Local recognition");
            return speech.Audio;
        }

        void PumpHandsFree() {
            if (!hud.Visible || mic == null) { Stop(); return; }
            if (!mic.Pump() || badBlock) { RecoverAmbientInput(); return; }
            if (turn == null) {
                if (elapsed.ElapsedMilliseconds > limit) Ready("");
                return;
            }
            bool valid=turn.Valid;
            if (!valid || elapsed.ElapsedMilliseconds > limit) { Mark(valid ? CommandTrace.Code.BudgetExpired : CommandTrace.Code.TargetChanged);if(valid)Diagnostics.TurnBudgetEnded(); End(completionClock.IsRunning ? "Voice target expired or changed. Try again." : ""); return; }
            if (speech == null) return;
            if (speech.Binding.IsCompleted && !speech.Binding.Result) { Mark(CommandTrace.Code.BindingDenied);End("Can’t verify this window. Try another."); return; }
            if (gate.NoiseOnly || gate.TooLong) {
                Diagnostics.Report(speech.Audio.Diagnostics,gate.NoiseOnly ? VoiceDiagnostics.Outcome.Noise : VoiceDiagnostics.Outcome.Overlong);
                if(approvalCapture && pending!=null && CurrentApproval(pending)) {
                    speech.Audio.Abort(); speech=null; approvalCapture=false;
                    gate.Clear(gate.TooLong); ShowApproval(pending,true);
                } else End("");
                return;
            }
            if (speech.Audio.Failed) { Mark(CommandTrace.Code.CaptureUnavailable);Stop("Speech unavailable. Try again."); return; }
            if (gate.Finished) FinishSegment();
        }

        async void FinishSegment() {
            var current = turn;
            endpoint=gate.EndpointMs;
            completionClock.Restart();
            if (approvalCapture) {
                gate.Clear(false);
                // Keep the existing, clickable proposal on screen while decoding.
                await Recognize(current);
                return;
            }
            wakeBinding = speech.Binding;
            gate.Clear(false);
            Phase(Offline.CommandWait(3500));
            hud.Show("Checking locally…", "Mic on");
            await Recognize(current);
        }

        void AmbientResult(Target current, Transcript result, bool localWordsUnmatched) {
            string phrase = Listening.Match(result, afterWake ? "" : Wake);
            if (phrase == null) {
                Mark(CommandTrace.Code.Unclear);Diagnostics.Route(VoiceDiagnostics.Routing.Unclear);
                End(afterWake || Wake=="" ? (result==null ? (localWordsUnmatched ? "Recognized words, but couldn't verify a command. Try again." : "No clear words. Settings: Test microphone.") :
                    "No clear command. Try “open Chrome”.") : "");
                return;
            }
            if (phrase == "stop" || phrase == "cancel") { Stop("Listening stopped."); return; }
            if (!afterWake && Wake != "" && phrase == "") {
                armed = true;
                Mark(CommandTrace.Code.WakeArmed);TraceEnd(CommandTrace.Code.Finished);
                Phase(6000);
                hud.Show("Ready for one command", "Mic on   ·   Same window   ·   6 seconds");
                return;
            }
            string complete=phrase;
            phrase=Catalog.CommandText(phrase);
            if (!current.IsLauncher && ScreenCommand(current,phrase)) return;
            var item = Listening.ResolveFinal(app.Prefs.Catalog,complete);
            if(item!=null && item.Kind==Kind.Scroll)item=ScrollSize(item,complete,current.AppName);
            if(current.IsLauncher) {
                if(item==null) item=app.Prefs.Catalog.Exact("open "+phrase);
                if(item!=null && !item.Launchable && !item.OpensPanel) item=null;
            }
            if (item == null) { Mark(CommandTrace.Code.NoMatch);Diagnostics.Route(VoiceDiagnostics.Routing.NoMatch); End("No match. Try “open launcher”."); return; }
            Route(current, item, Listening.MayAuto(item, phrase, Wake == ""));
        }

        void End(string message, bool keepDirection = false) {
            Diagnostics.TurnEnded();
            RetireScrollAttempt();
            TraceEnd(CommandTrace.Code.Finished);
            interruptible=false;interruption.Clear(false);
            if(completionClock.IsRunning) {
                var capture=mic as HoldRecorder;
                long total=completionClock.ElapsedMilliseconds;
                timing=(capture!=null ? "First frame "+capture.FirstFrameMs+" · " : "")+
                    (endpoint==0 ? "Release" : "End "+endpoint)+" · Decode/bind "+decodedMs+" · Route "+Math.Max(0,total-decodedMs)+" ms";
                completionClock.Stop();
            }
            if (!handsFree) { Stop(message, keepDirection); return; }
            if (speech != null) speech.Audio.Abort();
            speech = null;
            if (turn != null) turn.Dispose();
            turn = null;
            armed = false;
            wakeBinding = null;
            ClearApproval();
            gate.Clear(gate.Speaking && !gate.NoiseOnly);
            Ready(message);
        }
    }
}
