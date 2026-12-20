using System;
using System.Diagnostics;

namespace Batto {
    sealed partial class Voice {
        // Only this dispatcher owns proposals. Recognition may identify words; it never
        // receives the bound application, the one-shot ticket, or a launch callback.
        sealed class Approval {
            internal readonly Target Target;
            internal readonly Item Item;
            internal readonly int Hotkey;
            internal readonly bool Registered;
            internal readonly Stopwatch Age = Stopwatch.StartNew();
            internal Approval(Target target, Item item, int hotkey, bool registered) {
                Target=target; Item=item; Hotkey=hotkey; Registered=registered;
            }
        }
        const int FirstApprovalKey=64, LastApprovalKey=1023, ApprovalMs=10000;
        int approvalKey=FirstApprovalKey-1;
        Approval pending;
        bool approvalCapture, checkingApproval;
        static readonly string[] ApprovalWords = { "yes", "confirm", "no", "cancel", "stop" };

        bool CurrentApproval(Approval expected) {
            return expected!=null && pending==expected && turn==expected.Target &&
                expected.Age.ElapsedMilliseconds<ApprovalMs && expected.Target.Valid;
        }

        void ClearApproval() {
            var expired=pending;
            pending=null; approvalCapture=checkingApproval=false;
            hud.Approve=null;
            if(expired!=null && expired.Registered) app.Unregister(expired.Hotkey);
        }

        void OfferApproval(Target current, Item item) {
            ClearApproval();
            if(current!=turn || !current.Valid ||
                (item.Launchable && !app.Prefs.Catalog.Items.Contains(item))) {
                End("Choose a known app and try again."); return;
            }
            if(!item.Launchable && !current.IsBrowser) { End("Use the shortcut in Chrome or Edge."); return; }
            approvalKey = approvalKey==LastApprovalKey ? FirstApprovalKey : approvalKey+1;
            var offered=new Approval(current,item,approvalKey,app.Register(approvalKey,0x4001,'Y'));
            pending=offered;
            hud.Approve=()=>AcceptApproval(offered);
            Phase(ApprovalMs);
            ShowApproval(offered);
        }

        void ShowApproval(Approval offered) {
            var item=offered.Item;
            var answer=offered.Registered ? "Alt + Y" : "Thumbs up";
            if(item.Launchable)
                answer=(handsFree ? "Mic on · Say Yes or Confirm · " : "Hold " + app.Prefs.Keys[2] + " to say Yes · ") + answer;
            else
                answer=(handsFree ? "Mic on · " : "") + offered.Target.BrowserName + " · " + answer;
            hud.Show(item.Launchable ? "Open " + item.Name + "?" :
                item.Kind==Kind.Scroll ? ("Scroll " + (item.Step>0 ? "down" : "up") +
                (Math.Abs(item.Step)==1 ? " a little?" : "?")) : item.Name + "?",answer,true);
        }

        internal bool ConfirmHotkey(int id,long chord) {
            if(id<FirstApprovalKey || id>LastApprovalKey) return false;
            var offered=pending;
            if(offered!=null && offered.Registered && id==offered.Hotkey &&
                ((chord>>16)&65535)=='Y' && (chord&0xbfff)==1) AcceptApproval(offered);
            return true;
        }

        internal void Confirm() { AcceptApproval(pending); }

        void AcceptApproval(Approval expected) {
            if(!CurrentApproval(expected)) return;
            if(!handsFree && mic!=null) {
                try { mic.Dispose(); }
                catch(System.IO.IOException) { mic=null; Stop(); System.Windows.Application.Current.Shutdown(1); return; }
                mic=null;
            }
            if(approvalCapture && speech!=null) { speech.Audio.Abort(); speech=null; }
            gate.Clear(false);
            ClearApproval();
            Execute(expected.Target,expected.Item,true);
        }

        LiveSpeech BeginApprovalAudio(Approval offered) {
            if(!CurrentApproval(offered) || !offered.Item.Launchable || checkingApproval) return null;
            speech=new SpeechTurn(ApprovalWords,offered.Target.Cancellation,offered.Target.Pin,System.Threading.Tasks.Task.FromResult(true));
            approvalCapture=true;
            return speech.Audio;
        }

        void HoldApproval(int heldKey) {
            if(!app.Prefs.Voice || mic!=null || checkingApproval) return;
            trigger=heldKey==1 ? new BindingKey(1) : app.Prefs.Keys[2];
            if(!Held()) return;
            var audio=BeginApprovalAudio(pending);
            if(audio==null) return;
            mic=app.Recorder((block,size)=>audio.Write(block,0,size));
            if(!mic.Start()) { Stop("Check microphone access in Windows."); return; }
            hud.Show("Confirm " + pending.Item.Name,"Say Yes or Confirm. Release to finish.");
        }

        void ApprovalResult(Approval offered, Transcript result) {
            if(!CurrentApproval(offered)) { if(pending==offered) End("Confirmation expired or the target changed."); return; }
            checkingApproval=false;
            string words=result==null ? "" : Catalog.Clean(result.Text);
            if(words=="stop") { Stop("Listening stopped."); return; }
            if(words=="no" || words=="cancel") { End("Open canceled."); return; }
            if(result!=null && result.Clear && (words=="yes" || words=="confirm")) { AcceptApproval(offered); return; }
            End("No clear confirmation. Name the app again.");
        }
    }
}
