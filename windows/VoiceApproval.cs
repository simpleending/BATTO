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
            internal string LastCue;
            internal Hints ReadGrid;
            internal readonly Stopwatch Age = Stopwatch.StartNew();
            internal Approval(Target target, Item item, int hotkey, bool registered) {
                Target=target; Item=item; Hotkey=hotkey; Registered=registered;
            }
        }
        const int FirstApprovalKey=64, LastApprovalKey=1023, ApprovalMs=10000;
        int approvalKey=FirstApprovalKey-1;
        Approval pending;
        bool approvalCapture, checkingApproval;
        internal static readonly string[] YesWords={"yes","yea","yeah","yep","yup"};
        internal static readonly string[] NoWords={"no","no thanks","nah","nope","cancel","stop"};
        internal static readonly string[] ApprovalWords=CombineReplies(false),GuardedWords=CombineReplies(true);
        internal static readonly string[] AppApprovalWords=AppReplies(), CloseApprovalWords=CloseReplies();
        static string[] CloseReplies(){
            var words=new System.Collections.Generic.List<string>(GuardedWords);
            words.AddRange(YesWords);words.Add("close it");return words.ToArray();
        }
        internal static bool BoundCloseWord(string text) {
            var w=NormalizeReply(text);
            return w=="close it" || Array.IndexOf(YesWords,w)>=0;
        }
        static string[] AppReplies(){
            var list=new System.Collections.Generic.List<string>(ApprovalWords);
            list.Add("confirm launch");list.Add("yes open the app");return list.ToArray();
        }
        static string[] CombineReplies(bool guarded){
            var list=new System.Collections.Generic.List<string>(NoWords);
            if(guarded){
                foreach(var k in new[]{Kind.CloseTab,Kind.Address,Kind.ReviewClose,Kind.CloseNamedWindow}){
                    list.Add(ConfirmPhrase(k));
                    foreach(var y in YesWords)list.Add(y+" "+EchoPhrase(k));
                }
            }else{
                list.AddRange(YesWords);list.AddRange(new[]{"yes please","confirm","go ahead"});
            }
            return list.ToArray();
        }
        internal static string NormalizeReply(string s){
            if(String.IsNullOrEmpty(s)||s.Length>96)return "";
            var w=Catalog.Clean(s).TrimEnd('.','!');
            foreach(var y in YesWords)if(w.StartsWith(y+", ",StringComparison.Ordinal))return y+" "+w.Substring(y.Length+2);
            return w;
        }
        internal static bool Negative(string w){
            var s=NormalizeReply(w);
            // These can only cancel a displayed request; never treat a near miss as consent.
            return Array.IndexOf(NoWords,s)>=0 || s=="not" || s=="not now" || s=="hold on" || s=="never mind";
        }
        static string EchoPhrase(Kind kind){return kind==Kind.CloseNamedWindow?"close this app":kind==Kind.CloseTab?"close this tab":kind==Kind.Address?"open this link":kind==Kind.ReviewClose?"focus close button":"";}
        internal static string ConfirmPhrase(Kind kind){
            return kind==Kind.CloseNamedWindow?"confirm close app":kind==Kind.CloseTab?"confirm close tab":kind==Kind.Address?"confirm open link":kind==Kind.ReviewClose?"confirm focus close button":"";
        }
        internal static bool GuardedAffirm(Kind kind,string words){
            var basePhrase=ConfirmPhrase(kind);if(basePhrase=="")return false;
            if(words==basePhrase)return true;var echo=EchoPhrase(kind);
            foreach(string y in YesWords)if(words==y+" "+echo)return true;return false;
        }
        internal static bool ApprovesSpeech(Kind kind, Transcript result){
            if(result==null || !result.Clear)return false;
            var words=NormalizeReply(result.Text);
            if(kind==Kind.App && (words=="confirm launch" || words=="yes open the app"))return true;
            return ConfirmPhrase(kind)!="" ? GuardedAffirm(kind,words) : AutoCanRun(kind,true) && Speech.Affirms(words);
        }
        internal static bool ReplyGrammar(string[] words){return Object.ReferenceEquals(words,ApprovalWords)||Object.ReferenceEquals(words,AppApprovalWords)||Object.ReferenceEquals(words,CloseApprovalWords)||Object.ReferenceEquals(words,GuardedWords);}

        bool CurrentApproval(Approval expected) {
            return expected!=null && pending==expected && turn==expected.Target &&
                expected.Age.ElapsedMilliseconds<ApprovalMs && expected.Target.Valid &&
                (!expected.Item.Launchable || turnCatalog.Matches(app.Prefs.Catalog));
        }

        bool BoundClose(Approval offered) {
            return CurrentApproval(offered) && hud.Visible && offered.Item.Kind==Kind.CloseTab &&
                offered.Target.HasTab && (offered.Item.Path==null || offered.Item.Path==offered.Target.AppName);
        }
        void ClearApproval() {
            var expired=pending;
            pending=null; approvalCapture=checkingApproval=false; gate.AwaitingReply=false;
            hud.Approve=null;
            if(expired!=null && expired.Registered) app.Unregister(expired.Hotkey);
        }

        void OfferApproval(Target current, Item item) {
            TraceOperation(item);
            interruptible=false;interruption.Clear(false);
            current.ReleaseGuard();
            ClearApproval();
            if(current!=turn || !current.Valid ||
                (item.Launchable && (!turnCatalog.Matches(app.Prefs.Catalog) || !app.Prefs.Catalog.CanOpen(item)))) {
                End("Choose a known app and try again."); return;
            }
            if(item.Kind==Kind.CloseTab && (!current.HasTab ||
                (item.Path!=null && item.Path!=current.AppName))) { End("Choose the tab in the requested browser first.");return; }
            if(item.Kind==Kind.CloseNamedWindow && (app.Prefs.ReadOnly || !app.Prefs.Catalog.Items.Contains(item.NamedAppForClose) ||
                !app.Prefs.Catalog.CanOpen(item.NamedAppForClose) || !current.MatchesNamedWindow(item.NamedAppForClose))) {
                End("The requested app is not the current window. Nothing was closed.");return;
            }
            if(item.Kind==Kind.ReviewClose && !current.IsBrowser) { End("Open a pull request on GitHub first."); return; }
            if(item.Guide==null && !item.Launchable && !item.MovesWindow && item.Kind!=Kind.CloseTab && item.Kind!=Kind.CloseNamedWindow && !current.HasPage) { End("No matching controls in this window."); return; }
            approvalKey = approvalKey==LastApprovalKey ? FirstApprovalKey : approvalKey+1;
            var offered=new Approval(current,item,approvalKey,app.Register(approvalKey,0x4001,'Y'));
            if(item.Guide!=null && item.Guide.Verb=="read") {
                if(hints==null || hints.Grid.IsEmpty || hints.Age.ElapsedMilliseconds>=10000 || !current.SameDocument(hints.Source)){
                    if(offered.Registered)app.Unregister(offered.Hotkey);
                    End("Show a fresh grid on this page first.");return;
                }
                offered.ReadGrid=hints;
            }
            pending=offered; gate.AwaitingReply=true;Mark(CommandTrace.Code.AwaitingApproval);
            hud.Approve=()=>AcceptApproval(offered);
            Phase(ApprovalMs);
            ShowApproval(offered);
        }

        static string voiceEcho(RecoveryScope s) {
            return (s==RecoveryScope.ReplyChrome || s==RecoveryScope.ReplyNotepad || s==RecoveryScope.ReplyLocalApp)?"confirm launch":s==RecoveryScope.ReplyNewTab?"yes, open a new tab":"";
        }
        // Rendering only: the pending action and its permitted answers still come from
        // the normal target/grammar checks. A more specific answer cannot erase mic state.
        internal static string ApprovalCue(Item item, bool voiceEnabled, bool handsFree, bool holding,
                                          BindingKey talkKey, bool offline, bool auto, bool repeat) {
            if(!voiceEnabled)return "Mic off · Use Confirm or cancel.";
            string mic=handsFree ? "Mic on" : holding ? "Mic on, then release" : "Hold "+talkKey;
            var needed=ConfirmPhrase(item.Kind);
            var echo=offline ? voiceEcho(OfflineGrammar.ForProposal(item)) : "";
            string answer=item.Kind==Kind.CloseTab ? "Say yes or 'close it'; 'confirm close tab' also works. Say cancel to stop." : needed!="" ? "Say “"+needed+"” or cancel."
                : echo!="" ? "Say “"+echo+"” or cancel."
                : auto || repeat ? "Say confirm or cancel." : "Say yes or no.";
            if(item.Kind==Kind.CloseNamedWindow)answer+=" Save your work first. BATTO will not answer the app’s save prompt.";
            return mic+" · "+answer;
        }
        void ShowApproval(Approval offered, bool repeat=false) {
            var item=offered.Item;
            string answer=ApprovalCue(item,app.Prefs.Voice,handsFree,approvalCapture && mic!=null,
                app.Prefs.Keys[2],Offline.Enabled,app.Prefs.Auto,repeat);
            if (!item.Launchable) answer+=" · "+offered.Target.BrowserName;
            if (item.Browser!=null) answer+=" · "+Catalog.BrowserLabel(item.Browser);
            if (offered.Registered) answer+=" · Alt + Y";
            if(offered.LastCue==answer && hud.Visible)return;
            offered.LastCue=answer;
            hud.Show(item.Kind==Kind.Address ? (item.Name.Contains("/") ? item.Name : item.Name+"?") : item.Launchable ? "Open " + item.Name + "?" :
                item.Kind==Kind.ReviewClose ? "Focus the Close pull request button?" :
                item.Kind==Kind.Scroll ? ScrollPrompt(item) : item.Name + "?",answer,true,address:item.Kind==Kind.Address,autoReview:app.Prefs.Auto);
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
            if(expected.ReadGrid!=null && (expected.ReadGrid!=hints || !expected.Target.SameDocument(hints.Source))){
                End("The selected area changed. Show the grid again.");return;
            }
            if(!handsFree && mic!=null) {
                try { mic.Dispose(); }
                catch(System.IO.IOException) { mic=null; Stop(); System.Windows.Application.Current.Shutdown(1); return; }
                mic=null;
            }
            if(approvalCapture && speech!=null) { speech.Audio.Abort(); speech=null; }
            gate.Clear(false);
            ClearApproval();
            Mark(CommandTrace.Code.Approved);
            Execute(expected.Target,expected.Item,true);
        }

        LiveSpeech BeginApprovalAudio(Approval offered) {
            if(!CurrentApproval(offered) || checkingApproval) return null;
            bool close=BoundClose(offered);
            var words=close ? CloseApprovalWords : offered.Item.Kind==Kind.App ? AppApprovalWords : ConfirmPhrase(offered.Item.Kind)=="" ? ApprovalWords : GuardedWords;
            speech=NewVoiceTurn(words,offered.Target, System.Threading.Tasks.Task.FromResult(true),"",close ? RecoveryScope.ReplyBoundCloseTab : OfflineGrammar.ForProposal(offered.Item));
            // Set before the first audio write. All existing checks on the exact
            // pending ticket, its deadline and the original target still apply.
            speech.Audio.PendingScrollReply=offered.Item.Kind==Kind.Scroll;
            Mark(CommandTrace.Code.ReplyCapture);speech.Audio.Diagnostics=Diagnostics.Begin(traceAttempt);
            approvalCapture=true;
            return speech.Audio;
        }

        void HoldApproval(int heldKey) {
            if(!app.Prefs.Voice || mic!=null || checkingApproval) return;
            trigger=heldKey==1 ? new BindingKey(1) : app.Prefs.Keys[2];
            if(!Held()) return;
            var audio=BeginApprovalAudio(pending);
            if(audio==null) return;
            mic=app.Recorder((block,size)=>{Trace.InputObserved();Diagnostics.Input(block,size);audio.Write(block,0,size);});
            if(!mic.Start()) { Stop("Check microphone access in Windows."); return; }
            ShowApproval(pending);
        }

        void ApprovalResult(Approval offered, Transcript result) {
            if(!CurrentApproval(offered)) { if(pending==offered) End("Confirmation expired or the target changed."); return; }
            checkingApproval=false;
            string words=result==null ? "" : Catalog.Clean(result.Text);
            if(words=="stop") { Stop("Listening stopped."); return; }
            if(Negative(words)) { Mark(CommandTrace.Code.Cancelled);End("Canceled."); return; }
            if(ApprovesSpeech(offered.Item.Kind,result) ||
                (result!=null && result.Clear && BoundClose(offered) && BoundCloseWord(words))) {
                AcceptApproval(offered); return;
            }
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
