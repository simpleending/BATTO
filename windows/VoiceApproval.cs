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
        internal static readonly string[] ApprovalWords = { "yes", "yes please", "confirm", "go ahead", "no", "no thanks", "cancel", "stop" };

        bool CurrentApproval(Approval expected) {
            return expected!=null && pending==expected && turn==expected.Target &&
                expected.Age.ElapsedMilliseconds<ApprovalMs && expected.Target.Valid;
        }

        void ClearApproval() {
            var expired=pending;
            pending=null; approvalCapture=checkingApproval=false; gate.AwaitingReply=false;
            hud.Approve=null;
            if(expired!=null && expired.Registered) app.Unregister(expired.Hotkey);
        }

        void OfferApproval(Target current, Item item) {
            interruptible=false;interruption.Clear(false);
            current.ReleaseGuard();
            ClearApproval();
            if(current!=turn || !current.Valid ||
                (item.Launchable && !app.Prefs.Catalog.CanOpen(item))) {
                End("Choose a known app and try again."); return;
            }
            if(item.Kind==Kind.CloseTab && (!current.HasTab ||
                (item.Path!=null && item.Path!=current.AppName))) { End("Choose the tab in the requested browser first.");return; }
            if(item.Kind==Kind.ReviewClose && !current.IsBrowser) { End("Open a pull request on GitHub first."); return; }
            if(item.Guide==null && !item.Launchable && !item.MovesWindow && item.Kind!=Kind.CloseTab && !current.HasPage) { End("No matching controls in this window."); return; }
            approvalKey = approvalKey==LastApprovalKey ? FirstApprovalKey : approvalKey+1;
            var offered=new Approval(current,item,approvalKey,app.Register(approvalKey,0x4001,'Y'));
            pending=offered; gate.AwaitingReply=true;
            hud.Approve=()=>AcceptApproval(offered);
            Phase(ApprovalMs);
            ShowApproval(offered);
        }

        void ShowApproval(Approval offered, bool repeat=false) {
            var item=offered.Item;
            string answer=(handsFree ? "Mic on · Say yes or no" : "Hold " + app.Prefs.Keys[2] + " · Say yes or no");
            if(repeat) answer="Try saying confirm or cancel. "+answer;
            if (!item.Launchable) answer=offered.Target.BrowserName+" · "+answer;
            if (item.Browser!=null) answer=Catalog.BrowserLabel(item.Browser)+" · "+answer;
            if (offered.Registered) answer+=" · Alt + Y";
            hud.Show(item.Kind==Kind.Address ? (item.Name.Contains("/") ? item.Name : item.Name+"?") : item.Launchable ? "Open " + item.Name + "?" :
                item.Kind==Kind.ReviewClose ? "Focus the Close pull request button?" :
                item.Kind==Kind.Scroll ? ("Scroll " + (item.Step>0 ? "down" : "up") +
                (Math.Abs(item.Step)==1 ? " a little?" : "?")) : item.Name + "?",answer,true,address:item.Kind==Kind.Address);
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
            if(!CurrentApproval(offered) || checkingApproval) return null;
            speech=new SpeechTurn(ApprovalWords,offered.Target.Cancellation,offered.Target.Pin,System.Threading.Tasks.Task.FromResult(true));
            speech.Audio.Diagnostics=Diagnostics.Begin();
            approvalCapture=true;
            return speech.Audio;
        }

        void HoldApproval(int heldKey) {
            if(!app.Prefs.Voice || mic!=null || checkingApproval) return;
            trigger=heldKey==1 ? new BindingKey(1) : app.Prefs.Keys[2];
            if(!Held()) return;
            var audio=BeginApprovalAudio(pending);
            if(audio==null) return;
            mic=app.Recorder((block,size)=>{Diagnostics.Input(block,size);audio.Write(block,0,size);});
            if(!mic.Start()) { Stop("Check microphone access in Windows."); return; }
            hud.Show(pending.Item.Name + "?", "Mic on · Say yes or no, then release.",prompt:true);
        }

        void ApprovalResult(Approval offered, Transcript result) {
            if(!CurrentApproval(offered)) { if(pending==offered) End("Confirmation expired or the target changed."); return; }
            checkingApproval=false;
            string words=result==null ? "" : Catalog.Clean(result.Text);
            if(words=="stop") { Stop("Listening stopped."); return; }
            if(result!=null && result.Clear && Speech.Affirms(words)) { AcceptApproval(offered); return; }
            if(words=="no" || words=="no thanks" || words=="cancel") { End("Canceled."); return; }
            const string reddit="https://www.reddit.com/r/";
            if(offered.Item.Kind==Kind.Address && offered.Item.Path.StartsWith(reddit,StringComparison.Ordinal) &&
                System.Text.RegularExpressions.Regex.IsMatch(words,@"^(no|actually)[, ]+[a-z0-9_ ]{2,24}[.!]?$")) {
                var name=System.Text.RegularExpressions.Regex.Replace(words,@"^(no|actually)[, ]+","").TrimEnd('.','!').Replace(" ","");
                var corrected=Catalog.Address("https://www.reddit.com/r/"+name+"/");
                if(corrected!=null && corrected.Path!=offered.Item.Path && name!="cancel" && name!="stop") {
                    OfferApproval(offered.Target,corrected);return;
                }
            }
            // Noise or unrelated words cannot approve or silently dismiss the action.
            // The original deadline and target never change.
            ShowApproval(offered,true);
        }
    }
}
