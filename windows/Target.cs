using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NativeUI;

namespace Batto {
    // Construct and dispose on the UI thread. Only worker threads call the provider.
    sealed partial class Target : IDisposable {
        readonly IWindowScope owner;
        internal CommandTrace.Attempt TraceAttempt {get;set;}
        internal void TraceMark(CommandTrace.Code code){var a=TraceAttempt;if(a!=null)a.Mark(code);}
        internal void TraceDispatch(){var a=TraceAttempt;if(a!=null)a.Dispatch();}
        internal bool TraceResult(bool result,CommandTrace.Code success,CommandTrace.Code failure){
            TraceMark(result?success:failure);return result;
        }
        readonly BrowserPipe direct;
        readonly Stopwatch age = Stopwatch.StartNew();
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly Win.WindowEvent listener;
        IntPtr foreground, selection, title;
        IntPtr palette;
        IntPtr literalFocus;
        int used;
        volatile bool focusing;
        Page page;
        IUIAutomationElement chromeTab;
        IUIAutomationElement SelectedTab {get{return page==null ? chromeTab : page.SelectedTab;}}
        internal bool HasTab {get{return IsBrowser && SelectedTab!=null;}}
        internal CancellationToken Cancellation { get { return stop.Token; } }
        internal bool Valid { get { return !stop.IsCancellationRequested && age.ElapsedMilliseconds < 35000 && owner.Active && !TakenOver; } }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref InputInfo input);
        struct InputInfo {internal uint Size,Time;}
        uint inputTime;
        volatile bool guarding;
        internal void GuardInput() {
            // GetLastInputInfo is session-wide. A synthetic private desktop does not own that input.
            if(guarding || Window==null)return;
            var input=new InputInfo{Size=8};
            if(!GetLastInputInfo(ref input)){stop.Cancel();return;}
            inputTime=input.Time;guarding=true;
        }
        internal bool TakenOver {get{
            var input=new InputInfo{Size=8};
            return guarding && (!GetLastInputInfo(ref input) || inputTime!=input.Time);
        }}
        internal void ReleaseGuard() {guarding=false;}
        internal void Interrupt() {stop.Cancel();}
        internal bool HasEditor { get { return direct != null ? direct.Editor : page != null && page.Editor != null; } }
        internal string BrowserName { get { return owner.Browser ? Catalog.BrowserLabel(owner.App) : "this window"; } }
        internal string AppName { get { return owner.App; } }
        internal Owner Window { get { return owner as Owner; } }
        internal bool HasPage { get { return page!=null || direct!=null; } }
        internal bool IsLauncher { get { return owner.Self; } }
        internal bool IsBrowser { get { return owner.Browser; } }
        internal IntPtr Handle {get{return owner.Hwnd;}}
        internal IWindowScope Scope {get{return owner;}}
        internal readonly IntPtr InitialEditFocus;
        internal int ProcessId {get{return owner.Pid;}}
        internal void AllowPalette(IntPtr hwnd) { palette = hwnd; }
        internal void Resume() { palette = IntPtr.Zero; }
        internal bool HasSearch { get { return direct != null ? direct.Search : page != null && page.Search != null; } }
        internal bool SameDocument(Target other) {
            return other != null && other.Valid && Valid && other.owner.Hwnd == owner.Hwnd &&
                (direct != null ? direct.Same(other.direct) : page != null && page.SameDocument(other.page));
        }

        internal Target(IWindowScope original, bool fromPalette = false) {
            owner = original;
            if(!owner.Browser && !owner.Self)InitialEditFocus=ReviewField.CaptureFocus(this);
            direct = fromPalette ? null : BrowserPipe.For(owner.Pid);
            listener = Changed;
            foreground = Win.SetWinEventHook(3, 3, IntPtr.Zero, listener, 0, 0, 0); // EVENT_SYSTEM_FOREGROUND
            if (owner.Browser) {
                selection = Win.SetWinEventHook(0x8006, 0x8009, IntPtr.Zero, listener, owner.Pid, 0, 0);
                title = Win.SetWinEventHook(0x800C, 0x800C, IntPtr.Zero, listener, owner.Pid, 0, 0);
                if (selection == IntPtr.Zero || title == IntPtr.Zero) stop.Cancel();
            }
            if (foreground == IntPtr.Zero || !owner.Active) stop.Cancel();
        }

        void Changed(IntPtr hook, uint kind, IntPtr h, int obj, int child, uint thread, uint time) {
            // Even a transient observed departure permanently retires this turn.
            if (kind == 3) {
                if (h == owner.Hwnd) return;
                if (palette != IntPtr.Zero && h == palette) return;
                int literalPid;
                if(literalFocus!=IntPtr.Zero && h==literalFocus && Win.GetAncestor(h,2)==owner.Hwnd &&
                   Win.GetWindowThreadProcessId(h,out literalPid)!=0 && literalPid==owner.Pid)return;
                // Chromium briefly activates the child rendering HWND during a focus change.
                int pid;
                if (focusing && Win.GetAncestor(h, 2) == owner.Hwnd &&
                    Win.GetWindowThreadProcessId(h, out pid) != 0 && pid == owner.Pid) return;
            } else if (kind == 0x800C && (h != owner.Hwnd || obj != 0)) return;
            stop.Cancel();
        }

        internal bool Pin() {
            var observed=TraceAttempt;
            if(observed!=null)observed.Mark(CommandTrace.Code.ScopePending);
            bool result=PinCore();
            if(observed!=null)observed.Mark(!result ? CommandTrace.Code.ScopeFailed :
                direct!=null ? CommandTrace.Code.ScopeManaged : page!=null ?
                (owner.Browser?CommandTrace.Code.ScopeBrowser:CommandTrace.Code.ScopeNative) :
                chromeTab!=null ? CommandTrace.Code.ScopeChromeOnly : CommandTrace.Code.ScopeNoPage);
            return result;
        }
        bool PinCore() {
            if (!Valid) return false;
            if (!owner.Browser) {
                if (!owner.Self && owner.Hwnd!=IntPtr.Zero) page=Page.Read(owner);
                return Valid;
            }
            if (direct != null) return direct.Pin(() => Valid) && Valid;
            page = Page.ReadForPin(owner,Cancellation);
            if(page!=null)return Valid;
            // A page can contain its own selected ARIA tab, multiple documents, or no
            // document at all. Bind only browser chrome in that case; never grant page access.
            try {
                chromeTab=ReadChromeTab();
                return chromeTab!=null && Valid;
            } catch(Exception){return false;}
        }

        IUIAutomationElement ReadChromeTab() {
            if(!Valid || !owner.Browser)return null;
            var u=Page.Client;
            var tabs=u.ElementFromHandle(owner.Hwnd).FindAll(TreeScope.TreeScope_Descendants,
                u.CreateAndCondition(u.CreatePropertyCondition(30003,50019),u.CreatePropertyCondition(30079,true)));
            IUIAutomationElement selected=null;
            if(tabs.Length>64)return null;
            for(int i=0;i<tabs.Length;i++) {
                var tab=tabs.GetElement(i);
                if(owner.App!="chrome" && (tabs.Length!=1 || !System.Text.RegularExpressions.Regex.IsMatch(tab.CurrentName??"",
                    @"(?i)\ANew tab(?: - Memory usage - [\d.,]+ [KMG]B)?\z")))continue;
                if(tab.CurrentProcessId!=owner.Pid || tab.CurrentIsOffscreen!=0 || TabContainer(tab)==null)continue;
                if(selected!=null)return null;
                selected=tab;
            }
            return selected;
        }

        internal bool Recheck() {
            if (!Valid) return false;
            if (!owner.Browser) return page==null || (page.Same(Page.Read(owner)) && Valid);
            if (direct != null) return direct.Run("check", () => Valid) && Valid;
            if(chromeTab!=null) {
                try {
                    var now=ReadChromeTab();
                    return now!=null && Page.Client.CompareElements(now,chromeTab)!=0 && Valid;
                } catch(Exception){return false;}
            }
            return page != null && page.Same(Page.Read(owner)) && Valid;
        }

        internal bool FocusLiteralEditor(IntPtr h,IUIAutomationElement node) {
            int pid;
            if(!Valid || IsBrowser || IsLauncher || h==IntPtr.Zero || Win.GetAncestor(h,2)!=Handle ||
               Win.GetWindowThreadProcessId(h,out pid)==0 || pid!=ProcessId || TakenOver)return false;
            // The single verified child can generate a delayed foreground event during focus.
            // No other child or window is exempted.
            literalFocus=h;
            node.SetFocus();
            return ReviewField.LiteralFocus(this,h);
        }

        internal bool Claim() {
            return TraceResult(Interlocked.CompareExchange(ref used, 1, 0) == 0 && Valid,
                CommandTrace.Code.ClaimAccepted,CommandTrace.Code.ClaimDenied);
        }

        // A web page can expose tab roles and "Close" buttons too. Only use the native
        // tab strip that owns the selected tab pinned at the beginning of this utterance.
        IUIAutomationElement TabContainer() {
            return HasTab ? TabContainer(SelectedTab) : null;
        }

        internal bool NativeSiblingTab(Hit hit) {
            if(hit==null || hit.Role!=50019 || !Valid)return false;
            try {var pinned=TabContainer();var candidate=TabContainer(hit.Node,false);
                return pinned!=null && candidate!=null && Page.Client.CompareElements(pinned,candidate)!=0;
            }catch(Exception){return false;}
        }
        IUIAutomationElement TabContainer(IUIAutomationElement node,bool requireSelected=true) {
            if(node==null || !Valid || !owner.Browser)return null;
            var u=Page.Client;
            var selection=node.GetCurrentPattern(10010) as IUIAutomationSelectionItemPattern;
            if(selection==null || (requireSelected && selection.CurrentIsSelected==0))return null;
            if(owner.App=="firefox") {
                if(node.CurrentClassName!="tabbrowser-tab" || node.CurrentProcessId!=owner.Pid)return null;
                var strip=u.RawViewWalker.GetParentElement(node);
                if(strip==null || strip.CurrentControlType!=50018 || strip.CurrentAutomationId!="tabbrowser-tabs" ||
                    strip.CurrentProcessId!=owner.Pid)return null;
                var toolbar=u.RawViewWalker.GetParentElement(strip);
                if(toolbar==null || toolbar.CurrentAutomationId!="TabsToolbar" || toolbar.CurrentProcessId!=owner.Pid)return null;
                var window=u.RawViewWalker.GetParentElement(toolbar);
                return window!=null && window.CurrentClassName=="MozillaWindowClass" &&
                    u.CompareElements(window,u.ElementFromHandle(owner.Hwnd))!=0 ? strip : null;
            }
            var prefix=owner.App=="msedge" ? "Edge" : owner.App=="brave" ? "Brave" : "";
            IUIAutomationElement container=null;
            foreach(string cls in new[]{prefix+"Tab",prefix=="Edge" ? "EdgeTabContainerImpl" : prefix+"TabContainer",
                prefix+"TabStrip","TabStripRegionView",prefix=="Brave" ? "BraveBrowserView" : "BrowserView"}) {
                if(node==null || node.CurrentProcessId!=owner.Pid)return null;
                if(cls=="TabStripRegionView") {
                    if(!(node.CurrentClassName??"").Contains(cls))return null;
                } else if(node.CurrentClassName!=cls)return null;
                if(node.CurrentControlType==50018 && container==null)container=node;
                node=u.RawViewWalker.GetParentElement(node);
            }
            if(owner.App=="chrome") {
                // Web content can look like a tab strip. Require the native frame chain
                // to end at the exact HWND captured for this turn, not merely its process.
                foreach(string cls in new[]{"BrowserFrameViewWin","NonClientView","BrowserRootView"}) {
                    if(node==null || node.CurrentClassName!=cls || node.CurrentProcessId!=owner.Pid)return null;
                    node=u.RawViewWalker.GetParentElement(node);
                }
                if(node==null || u.CompareElements(node,u.ElementFromHandle(owner.Hwnd))==0)return null;
            }
            return container;
        }

        bool HasAnotherTab() {
            var strip=TabContainer();
            if(strip==null)return false;
            var u=Page.Client;
            var other=u.CreateAndCondition(u.CreatePropertyCondition(30003,50019),u.CreatePropertyCondition(30079,false));
            var sibling=strip.FindFirst(TreeScope.TreeScope_Children,other);
            return sibling!=null && sibling.CurrentProcessId==owner.Pid && sibling.CurrentClassName==SelectedTab.CurrentClassName;
        }

        internal bool CloseTab(string requested) {
            if(requested!=null && requested!=owner.App)return false;
            try {
                if(!HasAnotherTab())return false;
                var u=Page.Client;
                var buttons=SelectedTab.FindAll(TreeScope.TreeScope_Descendants,u.CreateAndCondition(
                    u.CreatePropertyCondition(30003,50000),u.CreatePropertyCondition(30012,
                        owner.App=="firefox" ? "tab-close-button close-icon" :
                        owner.App=="msedge" ? "EdgeTabCloseButton" : "TabCloseButton")));
                if(buttons.Length!=1)return false;
                var button=buttons.GetElement(0);
                var invoke=button.GetCurrentPattern(10000) as IUIAutomationInvokePattern;
                if(invoke==null || button.CurrentProcessId!=owner.Pid || button.CurrentIsOffscreen!=0 ||
                    button.CurrentIsEnabled==0 || !Recheck())return false;
                if(!HasAnotherTab() || !Claim())return false;
                TraceDispatch();invoke.Invoke();
                TraceMark(CommandTrace.Code.RequestedNotVerified);
                return true;
            } catch(Exception) {return false;}
        }

        [System.Runtime.InteropServices.DllImport("oleacc.dll")]
        static extern int AccessibleObjectFromWindow(IntPtr hwnd,uint id,ref Guid iid,out Accessibility.IAccessible result);

        // Firefox exposes its new-tab menu button without the UIA Invoke pattern.
        bool FirefoxNewTab(IUIAutomationElement add) {
            var r=add.CurrentBoundingRectangle;
            var iid=typeof(Accessibility.IAccessible).GUID;
            Accessibility.IAccessible node;
            if(AccessibleObjectFromWindow(owner.Hwnd,0xfffffffc,ref iid,out node)!=0)return false;
            for(int i=0;i<10 && node!=null;i++) {
                var hit=node.accHitTest((r.left+r.right)/2,(r.top+r.bottom)/2);
                if(hit is int && (int)hit==0) {
                    if((int)node.get_accRole(0)!=43 || node.get_accName(0)!=add.CurrentName || !Recheck() || !Claim())return false;
                    TraceDispatch();node.accDoDefaultAction(0);
                    TraceMark(CommandTrace.Code.RequestedNotVerified);return true;
                }
                node=hit as Accessibility.IAccessible;
            }
            return false;
        }

        // Only the browser's own tab strip qualifies. Never invoke page content named "New Tab".
        internal bool OpenTab() {
            if(!HasTab || !Valid)return false;
            try {
                var u=Page.Client;
                var root=u.ElementFromHandle(owner.Hwnd);
                if(owner.App=="firefox") {
                    var tabs=TabContainer();
                    if(tabs==null)return false;
                    var matches=tabs.FindAll(TreeScope.TreeScope_Children,u.CreateAndCondition(
                        u.CreatePropertyCondition(30003,50000),u.CreatePropertyCondition(30011,"tabs-newtab-button")));
                    if(matches.Length!=1)return false;
                    var add=matches.GetElement(0);
                    if(add.CurrentProcessId!=owner.Pid || add.CurrentIsOffscreen!=0 || add.CurrentIsEnabled==0)return false;
                    return FirefoxNewTab(add);
                }
                var condition=u.CreateAndCondition(u.CreatePropertyCondition(30003,50000),
                    u.CreatePropertyCondition(30012,owner.App=="brave" ? "BraveNewTabButton" : owner.App=="chrome" ? "TabStripControlButton" : "EdgeNewTabButton"));
                var buttons=root.FindAll(TreeScope.TreeScope_Descendants,condition);
                IUIAutomationElement button=null;
                for(int i=0;i<buttons.Length;i++) {
                    var candidate=buttons.GetElement(i);
                    if(candidate.CurrentProcessId!=owner.Pid || candidate.CurrentIsEnabled==0 ||
                        candidate.CurrentIsOffscreen!=0 || !String.Equals(candidate.CurrentName,"New tab",StringComparison.OrdinalIgnoreCase))continue;
                    var strip=u.RawViewWalker.GetParentElement(candidate);
                    if(strip==null || strip.CurrentProcessId!=owner.Pid ||
                        !(strip.CurrentClassName??"").Contains("TabStripRegionView"))continue;
                    var browser=u.RawViewWalker.GetParentElement(strip);
                    if(browser==null || browser.CurrentClassName!=(owner.App=="brave" ? "BraveBrowserView" : "BrowserView") || browser.CurrentProcessId!=owner.Pid || button!=null)return false;
                    button=candidate;
                }
                if(button==null)return false;
                var invoke=button.GetCurrentPattern(10000) as IUIAutomationInvokePattern;
                if(invoke==null || !Recheck() || !Claim())return false;
                TraceDispatch();invoke.Invoke();
                TraceMark(CommandTrace.Code.RequestedNotVerified);
                return true;
            } catch(Exception) {return false;}
        }

        internal bool ReviewClose() {
            try {
                if (!owner.Browser || page==null || !Valid) return false;
                var button=page.CloseButton();
                if (button==null || !Recheck()) return false;
                var again=page.CloseButton();
                if (again==null || Page.Client.CompareElements(button,again)==0 || !Claim()) return false;
                // Focus only. No Invoke, key injection, or GitHub API mutation.
                TraceDispatch();button.SetFocus();
                return TraceResult(Valid && owner.Focused(page.Document,button) && Recheck(),
                    CommandTrace.Code.EffectVerified,CommandTrace.Code.EffectUnverified);
            } catch (Exception) { return false; }
        }

        Task<double?> scrollContinuation;
        ScrollGeometry verifiedGeometry;
        readonly Stopwatch scrollAge=new Stopwatch();
        int followClaimed;
        bool exactPage;
        bool ClaimScroll(IUIAutomationElement pane,ScrollGeometry geometry,double before,Target follow,
            out IUIAutomationScrollPattern pattern) {
            pattern=null;
            double position;
            if(!geometry.HasAnchor) {
                ScrollFailure="I can't verify movement in this pane. No scroll was requested.";
                TraceMark(CommandTrace.Code.NoScrollablePane);return false;
            }
            if(!Valid || !geometry.Corroborates(pane,before,before) ||
                !Page.CurrentScrollPosition(pane,out pattern,out position) || !geometry.Matches(pane,pattern) ||
                !ScrollMeasurement.SamePosition(before,position) ||
                !ScrollMeasurement.SamePosition(before,pattern.CurrentVerticalScrollPercent) ||
                !geometry.Corroborates(pane,before,before))return false;
            // A known stale or already used continuation cannot claim this
            // turn. Recheck after claiming, before consuming the prior ticket.
            if(follow!=null && (!follow.Valid || !follow.scrollAge.IsRunning ||
                !ScrollMeasurement.Fresh(follow.scrollAge.ElapsedMilliseconds) || Volatile.Read(ref follow.followClaimed)!=0)) {
                TraceMark(CommandTrace.Code.PreviousScrollMismatch);return false;
            }
            if(!Claim())return false;
            if(follow==null)return true;
            if(!follow.Valid || !Valid || !ScrollMeasurement.Fresh(follow.scrollAge.ElapsedMilliseconds) ||
                Interlocked.CompareExchange(ref follow.followClaimed,1,0)!=0) {
                TraceMark(CommandTrace.Code.PreviousScrollMismatch);return false;
            }
            return Valid;
        }
        internal const int HalfStep=4; // 0 and 3 are unbound follow-up requests.
        internal int VerifiedScrollStep {get;private set;}
        internal bool ManagedScroll {get{return direct!=null;}}
        internal int VerifiedScrollDirection {
            get { return ScrollMeasurement.Progressed(beforeMove,afterMove,1) ? 1 :
                ScrollMeasurement.Progressed(beforeMove,afterMove,-1) ? -1 : 0; }
        }
        bool CaptureScrollInput(out uint stamp) {
            stamp=0;
            if(Window==null)return true; // private, noninteractive fixture only
            var input=new InputInfo{Size=8};
            if(!GetLastInputInfo(ref input))return false;
            stamp=input.Time;
            return !guarding || stamp==inputTime;
        }
        bool SameScrollInput(uint stamp) {
            if(Window==null)return true;
            var input=new InputInfo{Size=8};
            return GetLastInputInfo(ref input) && input.Time==stamp;
        }
        bool PreviousScrollOffset(Target previous,out double percent) {
            percent=-1;
            if(previous==null || !previous.Valid || !Valid || !previous.scrollAge.IsRunning ||
                !ScrollMeasurement.Fresh(previous.scrollAge.ElapsedMilliseconds) ||
                Volatile.Read(ref previous.followClaimed)!=0)return false;
            if(previous.scrollContinuation==null)percent=previous.afterMove;
            else {
                // Do not make the first scroll await animation settling. A following
                // turn waits only for the previous bounded observation; no new action.
                if(!previous.scrollContinuation.Wait((previous.IsBrowser ? Page.BrowserScrollProofMs : Page.NativeScrollProofMs)+100,Cancellation))return false;
                var final=previous.scrollContinuation.Result;
                if(!final.HasValue)return false;
                percent=final.Value;
            }
            return ScrollMeasurement.Usable(percent) && previous.verifiedGeometry!=null &&
                previous.verifiedGeometry.Matches(previous.movedPane) &&
                previous.verifiedGeometry.Corroborates(previous.movedPane,previous.beforeMove,percent) && previous.Valid && Valid;
        }
        bool CompleteScroll(IUIAutomationElement pane,ScrollGeometry geometry,double before,int direction,int step,
            IUIAutomationElement focusAnchor,Func<IUIAutomationElement> focused,bool observe,uint inputStamp,double? goal=null) {
            var clock=Stopwatch.StartNew();
            int budget=IsBrowser ? Page.BrowserScrollProofMs : Page.NativeScrollProofMs;
            double after;
            if(!Page.WaitForScrollMovement(pane,before,direction,clock,budget,()=>Valid,geometry,goal,out after,TraceAttempt))return false;
            // One more poll interval inside the same deadline catches an
            // immediate rebound without blocking on the entire animation.
            int settle=ScrollMeasurement.SettleDelay(clock.ElapsedMilliseconds,budget);
            if(settle<0){TraceMark(CommandTrace.Code.EffectUnverified);return false;}
            Thread.Sleep(settle);
            if(!Valid || clock.ElapsedMilliseconds>budget){TraceMark(CommandTrace.Code.EffectUnverified);return false;}
            bool named=focused==null && focusAnchor==null;
            // A named native pane requires an extra scan of the window's edit
            // fields. First prove movement within the original deadline. Allow
            // that scan to finish only if the already-proven offset stays fixed.
            bool checkFields=named && !IsBrowser;
            if(checkFields && (!geometry.Corroborates(pane,before,after) ||
                !Valid || clock.ElapsedMilliseconds>budget)){
                TraceMark(CommandTrace.Code.EffectUnverified);return false;
            }
            // Named moves need the fields as well as document identity. Compare
            // both against one coherent snapshot inside the same proof deadline.
            var finalPage=Page.Read(owner,named);
            if(!Valid || !page.SameDocument(finalPage) || !Page.WithinDocument(pane,finalPage.Document,false)){TraceMark(CommandTrace.Code.PaneChanged);return false;}
            if(named && !page.Same(finalPage)){TraceMark(CommandTrace.Code.EffectUnverified);return false;}
            // Read again after the identity checks. Rebounding or layout-only
            // movement must not yield a success or a reusable continuation.
            IUIAutomationScrollPattern sampled;double final;
            if(!Valid || (observe && !SameScrollInput(inputStamp)) ||
                !Page.CurrentScrollPosition(pane,out sampled,out final) || !geometry.Matches(pane,sampled) ||
                !ScrollMeasurement.Confirmed(before,after,final,direction,goal) ||
                !geometry.Corroborates(pane,before,final) ||
                !ScrollMeasurement.SamePosition(final,sampled.CurrentVerticalScrollPercent) ||
                (checkFields && !ScrollMeasurement.SamePosition(after,final)) ||
                !Valid || clock.ElapsedMilliseconds>budget+(checkFields?350:0)){TraceMark(CommandTrace.Code.EffectUnverified);return false;}
            after=final;
            movedPane=pane;beforeMove=before;afterMove=after;
            verifiedGeometry=geometry;VerifiedScrollStep=step;
            exactPage=goal.HasValue && Math.Abs(step)==2;
            scrollAge.Restart();
            if(!observe || (!named && (focusAnchor==null || focused==null)))scrollContinuation=Task.FromResult<double?>(null);
            else scrollContinuation=Task.Run<double?>(()=>{
                try {
                    Func<bool> stillBound=()=>{
                        if(!Valid || !SameScrollInput(inputStamp))return false;
                        if(named)return true;
                        var now=focused();
                        return now!=null && Page.Client.CompareElements(now,focusAnchor)!=0;
                    };
                    var offset=Page.ObserveScrollContinuation(pane,geometry,before,after,direction,clock,budget,stillBound,goal);
                    if(!offset.HasValue || !Valid || !SameScrollInput(inputStamp))return null;
                    var document=Page.Read(owner,false);
                    return page.SameDocument(document) && Page.WithinDocument(pane,document.Document,false) && geometry.Matches(pane) &&
                        geometry.Corroborates(pane,before,offset.Value) && stillBound() ? offset : null;
                }catch(Exception){return null;}
            });
            return TraceResult(Valid,CommandTrace.Code.EffectVerified,CommandTrace.Code.EffectUnverified);
        }
        internal string ScrollFailure {get;private set;}
        internal bool Scroll(int step) {return Scroll(step,null);}
        internal bool Scroll(int step,Target follow) {
            TraceMark(CommandTrace.Code.FocusRoute);
            return ScrollWithFocus(step,follow,()=>Page.OwnerScrollAnchor(owner,page==null?null:page.Document,Math.Sign(step),TraceAttempt));
        }
        internal bool ScrollAtPointer(int step,Target follow,System.Drawing.Point point,bool explicitPage=false) {
            return ScrollWithFocus(step,follow,()=>PointerScrollAnchor(point,Math.Sign(step)),explicitPage);
        }
        IUIAutomationElement PointerScrollAnchor(System.Drawing.Point point,int direction) {
            var document=page==null?null:page.Document;
            if(document==null || !Valid){TraceMark(CommandTrace.Code.ScopeFailed);return null;}
            // Native app scope / pointer outside the page: keep the existing
            // verified current-focus behavior. Never inspect a foreign HWND.
            if(Window==null || !IsBrowser || !Page.ElementContains(document,point)){
                TraceMark(CommandTrace.Code.FocusRoute);
                return Page.OwnerScrollAnchor(owner,document,direction,TraceAttempt);
            }
            TraceMark(CommandTrace.Code.PointerRoute);
            if(System.Windows.Forms.Cursor.Position!=point ||
               Win.GetAncestor(WindowFromPoint(point),2)!=owner.Hwnd || !Valid){TraceMark(CommandTrace.Code.PointerChanged);return null;}
            var hit=Page.Client.ElementFromPoint(new tagPOINT{x=point.X,y=point.Y});
            if(!Valid || Win.GetAncestor(WindowFromPoint(point),2)!=owner.Hwnd){TraceMark(CommandTrace.Code.PointerChanged);return null;}
            return Page.PointerScrollPane(owner,document,hit,point,direction,TraceAttempt);
        }
        // The explicit focus seam is used by isolated WPF fixtures; production always
        // samples the actual focused element twice. It never changes focus to choose a pane.
        internal bool ScrollWithFocus(int step,Target follow,Func<IUIAutomationElement> focused,bool explicitPage=false) {
            ScrollFailure="The active window or page changed. Repeat the scroll command.";
            try {
                if(explicitPage && (follow==null || (step!=2 && step!=-2)))return false;
                if(follow!=null && !SameDocument(follow)){TraceMark(CommandTrace.Code.PreviousScrollMismatch);return false;}
                bool half=(step==HalfStep || step==-HalfStep) && follow!=null && follow.VerifiedScrollStep==step;
                if ((!half && (step < -2 || step==0 || step>2)) || !Valid){TraceMark(CommandTrace.Code.TargetChanged);return false;}
                // The optional managed Chromium pipe pins the region for one turn,
                // but its cross-turn token proves only the document, not the old
                // region and offset. Require a new explicit scroll request there.
                if (direct != null) {
                    ScrollFailure="The browser did not confirm a scroll.";
                    TraceMark(CommandTrace.Code.ScopeManaged);
                    if(follow!=null){TraceMark(CommandTrace.Code.PreviousScrollMismatch);return false;}
                    if(!Claim())return false;
                    return TraceResult(direct.Run("scroll" + step, () => Valid,TraceAttempt) && Valid,
                        CommandTrace.Code.EffectVerified,CommandTrace.Code.EffectUnverified);
                }
                ScrollFailure="No active page was verified. Switch to the page you want to scroll.";
                if (page == null || focused==null){TraceMark(CommandTrace.Code.ScopeNoPage);return false;}
                double previous=-1;
                if(follow!=null && !PreviousScrollOffset(follow,out previous)){
                    ScrollFailure="The previous scroll no longer matches. Say scroll up or scroll down.";
                    TraceMark(CommandTrace.Code.PreviousScrollMismatch);return false;
                }
                int direction=Math.Sign(step);
                ScrollFailure="Point inside the pane you want to scroll, away from text fields.";
                var pane=Page.ActiveScrollPane(page.Document,direction,focused(),TraceAttempt);
                if(pane==null)return false;
                if(follow!=null && (follow.movedPane==null || Page.Client.CompareElements(pane,follow.movedPane)==0)){
                    ScrollFailure="The previous scroll no longer matches. Say scroll up or scroll down.";
                    TraceMark(CommandTrace.Code.PreviousScrollMismatch);return false;
                }
                TraceMark(CommandTrace.Code.PaneSelected);
                ScrollFailure="The page or scroll target changed. Repeat the command.";
                var currentPage=Page.Read(owner,false);
                if(!Valid || !page.SameDocument(currentPage)){TraceMark(CommandTrace.Code.TargetChanged);return false;}
                var focusAnchor=focused();
                var check=Page.ActiveScrollPane(currentPage.Document,direction,focusAnchor,TraceAttempt);
                if(check==null || Page.Client.CompareElements(pane,check)==0 ||
                    !Page.WithinDocument(check,currentPage.Document,false)){TraceMark(CommandTrace.Code.PaneChanged);return false;}
                ScrollFailure="This pane cannot scroll farther in that direction.";
                IUIAutomationScrollPattern scroll;double before;
                if(!Page.CurrentScrollPosition(check,out scroll,out before) || !ScrollMeasurement.CanMove(before,direction)){TraceMark(CommandTrace.Code.Boundary);return false;}
                if(follow!=null && (!follow.Valid || !ScrollMeasurement.SamePosition(previous,before))){TraceMark(CommandTrace.Code.PreviousScrollMismatch);return false;}
                var geometry=new ScrollGeometry(check,scroll,IsBrowser);
                if(!geometry.Matches(check,scroll) ||
                    (follow!=null && !follow.verifiedGeometry.Matches(check,scroll)))return false;
                bool viewport=explicitPage || (follow!=null && follow.exactPage && step==follow.VerifiedScrollStep);
                double? goal=half || viewport ? (double?)PaneRequest.PageGoal(before,geometry.View,direction,half) : null;
                if(goal.HasValue && !ScrollMeasurement.Progressed(before,goal.Value,direction))return false;
                var amount = step == -2 ? ScrollAmount.ScrollAmount_LargeDecrement : step == -1 ? ScrollAmount.ScrollAmount_SmallDecrement :
                    step == 1 ? ScrollAmount.ScrollAmount_SmallIncrement : ScrollAmount.ScrollAmount_LargeIncrement;
                uint inputStamp;bool observe=CaptureScrollInput(out inputStamp);
                ScrollFailure="The active window or input changed. Scroll canceled.";
                if(!ClaimScroll(check,geometry,before,follow,out scroll))return false;
                ScrollFailure="The scroll was requested but the page did not confirm movement. Check before repeating.";
                TraceDispatch();
                if(goal.HasValue)scroll.SetScrollPercent(-1,goal.Value);
                else scroll.Scroll(ScrollAmount.ScrollAmount_NoAmount,amount);
                return CompleteScroll(check,geometry,before,direction,step,focusAnchor,focused,observe,inputStamp,goal);
            } catch (Exception) {TraceMark(CommandTrace.Code.ProviderFault);}
            return false;
        }

        internal bool Focus(bool search = false) {
            if (!(search ? HasSearch : HasEditor)){TraceMark(CommandTrace.Code.FieldMissingOrAmbiguous);return false;}
            if (direct != null) {
                if(!Claim())return false;
                return TraceResult(direct.Run(search ? "search" : "composer", () => Valid,TraceAttempt) && Valid,
                    CommandTrace.Code.EffectVerified,CommandTrace.Code.EffectUnverified);
            }
            return FocusElement(search ? page.Search : page.Editor);
        }

        // SELFLAG_TAKEFOCUS avoids a foreground wait in both Chromium and WPF.
        bool FocusElement(IUIAutomationElement editor, Item named=null) {
            try {
                if (editor==null || !Valid){TraceMark(CommandTrace.Code.FocusMissing);return false;}
                const int LegacyAccessible = 10018;
                IUIAutomationLegacyIAccessiblePattern focus=null;
                try { focus=editor.GetCurrentPattern(LegacyAccessible) as IUIAutomationLegacyIAccessiblePattern; }
                catch(System.Runtime.InteropServices.COMException error) {
                    if(error.ErrorCode!=unchecked((int)0x80040204)) throw; // UIA_E_NOTSUPPORTED
                }
                if ((owner.Browser && focus==null) || !Recheck()){TraceMark(CommandTrace.Code.FocusMissing);return false;}
                if (named!=null) {
                    var same=Controls().SingleOrDefault(x=>Catalog.Clean(x.Name)==Catalog.Clean(named.Name));
                    if(same==null || Page.Client.CompareElements(same.Control,editor)==0) return false;
                }
                if(!Claim()) return false;
                focusing = true;
                TraceDispatch();
                if (focus==null) editor.SetFocus();
                else focus.Select(1); // SELFLAG_TAKEFOCUS
                for (int i = 0; i < 12 && Valid; i++) {
                    if (i > 0) Thread.Sleep(i < 5 ? 3 : 16);
                    if (Valid && owner.Focused(page.Document, editor)) {
                        return TraceResult(Recheck() && owner.Focused(page.Document, editor) && Valid,
                            CommandTrace.Code.EffectVerified,CommandTrace.Code.EffectUnverified);
                    }
                }
            } catch (Exception) { TraceMark(CommandTrace.Code.ProviderFault); /* The provider may go away between any two calls. */ }
            finally { focusing = false; }
            TraceMark(CommandTrace.Code.EffectUnverified);return false;
        }

        public void Dispose() {
            stop.Cancel();
            foreach (var hook in new[] { foreground, selection, title })
                if (hook != IntPtr.Zero) Win.UnhookWinEvent(hook);
            foreground = selection = title = IntPtr.Zero;
        }
    }

    sealed class PageKey {
        readonly int[] document, tab, editor, search;
        internal PageKey(int[] doc, int[] selected, int[] field, int[] box) {
            document = doc; tab = selected;
            editor = field ?? new int[0]; search = box ?? new int[0];
            if (document.Length == 0 || tab.Length == 0 || (field != null && editor.Length == 0) || (box != null && search.Length == 0))
                throw new InvalidOperationException();
        }
        internal bool Same(PageKey other) {
            return SameDocument(other) && editor.SequenceEqual(other.editor) && search.SequenceEqual(other.search);
        }
        internal bool SameDocument(PageKey other) {
            return other != null && document.SequenceEqual(other.document) && tab.SequenceEqual(other.tab);
        }
    }

    sealed partial class Page {
        // Windows SDK UIAutomationClient.h. One MTA client owns discovery, actions and readback.
        const TreeScope Descendants = TreeScope.TreeScope_Descendants;
        const int Type = 30003, Name = 30005, Focusable = 30009,
            Enabled = 30010, Password = 30019, Offscreen = 30022, ReadOnly = 30046, Selected = 30079;
        internal const int EditType = 50004;
        const int TabType = 50019, DocumentType = 50030;
        static readonly Lazy<IUIAutomation2> client = new Lazy<IUIAutomation2>(() => {
            var u = (IUIAutomation2)new CUIAutomation8();
            u.AutoSetFocus = 0;
            return u;
        });
        internal static IUIAutomation2 Client { get { return client.Value; } }
        readonly PageKey key;
        internal readonly IUIAutomationElement Document, Editor, Search, SelectedTab;

        Page(IUIAutomationElement doc, IUIAutomationElement selected, IUIAutomationElement field, IUIAutomationElement box) {
            Document = doc; Search = box; Editor = field; SelectedTab=selected;
            key = new PageKey(doc.GetRuntimeId(), selected.GetRuntimeId(),
                field == null ? null : field.GetRuntimeId(), box == null ? null : box.GetRuntimeId());
        }
        internal bool Same(Page other) { return other != null && key.Same(other.key); }
        internal bool SameDocument(Page other) { return other != null && key.SameDocument(other.key); }

        static IUIAutomationCondition Is(int property, object value) {
            return Client.CreatePropertyCondition(property, value);
        }

        internal static bool PullRequest(string url) {
            return url!=null && System.Text.RegularExpressions.Regex.IsMatch(url,
                @"\Ahttps://github\.com/[a-zA-Z0-9-]+/[a-zA-Z0-9_.-]+/pull/[1-9][0-9]*/?(?:[?#].*)?\z");
        }

        internal IUIAutomationElement CloseButton() {
            const int Value=30045, ButtonType=50000;
            if (!PullRequest(Document.GetCurrentPropertyValue(Value) as string)) return null;
            var match=Client.CreateAndCondition(Is(Type,ButtonType),Is(Name,"Close pull request"));
            var buttons=Document.FindAll(Descendants,match);
            if (buttons.Length!=1) return null;
            var button=buttons.GetElement(0);
            return button.CurrentIsEnabled!=0 && button.CurrentIsKeyboardFocusable!=0 ? button : null;
        }

        // Reuse only immutable query definitions. Every result and property snapshot is new.
        sealed class Queries {
            internal readonly IUIAutomationCondition Chrome, Eligible, UnavailableEdit, Scrollable, Native, Named;
            internal readonly IUIAutomationCacheRequest Fields, NativeInfo;
            internal Queries() {
                var u = Client;
                var tab = u.CreateAndCondition(Is(Type, TabType), Is(Selected, true));
                var visible = Is(Offscreen, false);
                // A bounds/visibility query can force layout on a virtualized provider.
                // Filter out unrelated rows before asking for their geometry.
                Chrome = u.CreateAndCondition(u.CreateOrCondition(tab, Is(Type, DocumentType)), visible);
                const int VerticalScroll=30058;
                Scrollable=u.CreateAndCondition(Is(VerticalScroll,true),u.CreateAndCondition(Is(Enabled,true),visible));
                var visibleEdits = u.CreateAndCondition(Is(Type, EditType),visible);
                Eligible = visibleEdits;
                foreach (var rule in new[] { Is(Password, false), Is(Enabled, true), Is(Focusable, true) })
                    Eligible = u.CreateAndCondition(Eligible, rule);
                // A visible but ineligible edit could change ordinal or unique field selection.
                UnavailableEdit = u.CreateAndCondition(visibleEdits,u.CreateNotCondition(Eligible));
                Named=Is(Type,EditType);
                foreach(int id in new[]{50000,50003,50005,50011})
                    Named=u.CreateOrCondition(Named,Is(Type,id));
                foreach(var rule in new[]{visible,Is(Enabled,true),Is(Password,false),Is(Focusable,true)})
                    Named=u.CreateAndCondition(Named,rule);
                Fields = u.CreateCacheRequest();
                Fields.AddProperty(Name);
                Fields.AddProperty(ReadOnly);
                Native=u.CreateOrCondition(Chrome,Scrollable);
                NativeInfo=u.CreateCacheRequest();
                NativeInfo.AddProperty(Type);
                NativeInfo.AddProperty(Selected);
            }
        }
        static readonly Lazy<Queries> queries = new Lazy<Queries>(() => new Queries());
        internal static void Prepare() {
            try { GC.KeepAlive(queries.Value); }
            catch (Exception) { /* Unavailable automation must not block the launcher. */ }
        }

        // A web page's ARIA tabs use the same UIA role as the browser's tab strip.
        // Ignore only proven document descendants; a selected native tab still
        // needs a Tab control ancestor and a complete path to the exact owner.
        static bool TabAncestry(IUIAutomationElement tab,IUIAutomationElement root,int pid,out bool content) {
            content=false;
            bool strip=false;
            var n=tab;
            for(int depth=0;n!=null && depth<64;depth++){
                if(Client.CompareElements(n,root)!=0)
                    return content || (strip && tab.CurrentProcessId==pid);
                int role=n.CurrentControlType;
                if(role==DocumentType)content=true;
                if(role==50018)strip=true;
                n=Client.RawViewWalker.GetParentElement(n);
            }
            return false;
        }

        // Chromium enables its accessibility tree lazily. The selected tab can
        // be visible before its document. Only wait while the same unique tab
        // still has no document. Never retry an action or an ambiguous result.
        internal static Page ReadForPin(IWindowScope owner,CancellationToken cancel) {
            IUIAutomationElement tab;
            var page=ReadSnapshot(owner,true,out tab);
            if(page!=null || tab==null)return page;
            try {
                for(int i=0;i<3;i++) {
                    if(cancel.WaitHandle.WaitOne(120) || !owner.Active)return null;
                    IUIAutomationElement pending;
                    page=ReadSnapshot(owner,true,out pending);
                    var current=page==null ? pending : page.SelectedTab;
                    if(current==null || Client.CompareElements(tab,current)==0 || cancel.IsCancellationRequested || !owner.Active)return null;
                    if(page!=null)return page;
                }
            }catch(System.Runtime.InteropServices.COMException){return null;}
            return null;
        }
        internal static Page Read(IWindowScope owner, bool fields = true) {
            IUIAutomationElement unused;
            return ReadSnapshot(owner,fields,out unused);
        }
        static Page ReadSnapshot(IWindowScope owner,bool fields,out IUIAutomationElement waiting) {
            waiting=null;
            if (!owner.Active || owner.Self) return null;
            try {
                var q = queries.Value;
                var root = Client.ElementFromHandle(owner.Hwnd);
                if (!owner.Browser) {
                    if (owner.App=="firefox" || owner.App=="brave") return null;
                    // Check for embedded browser content and count panes in one fresh traversal.
                    var panes=root.FindAllBuildCache(TreeScope.TreeScope_Subtree,q.Native,q.NativeInfo);
                    for(int i=0;i<panes.Length;i++) {
                        var node=panes.GetElement(i);
                        if(node.CachedControlType==DocumentType || (node.CachedControlType==TabType &&
                            !false.Equals(node.GetCachedPropertyValueEx(Selected,1)))) return null;
                    }
                    // Both the initial binding and lightweight recheck must identify
                    // the same native root when multiple panes exist. Scroll execution
                    // separately proves the uniquely focused pane twice, then its movement.
                    var pane=panes.Length==1 ? panes.GetElement(0) : root;
                    return ReadFields(root,pane,root,fields);
                }
                var found = root.FindAll(Descendants, q.Chrome);
                IUIAutomationElement selected = null;
                var docs = new System.Collections.Generic.List<IUIAutomationElement>();
                for (int i = 0; i < found.Length; i++) {
                    var node = found.GetElement(i);
                    var type = node.CurrentControlType;
                    if (type == DocumentType) docs.Add(node);
                    else {
                        bool web;
                        if(type!=TabType || !TabAncestry(node,root,owner.Pid,out web))return null;
                        if(web)continue;
                        if(selected!=null)return null;
                        selected=node;
                    }
                }
                if(selected!=null && docs.Count==0)waiting=selected;
                if (selected == null || docs.Count == 0) return null;
                var doc = docs.Count == 1 ? docs[0] : FocusedDocument(docs, owner);
                if (doc == null) return null;
                return ReadFields(doc,doc,selected,fields);
            } catch (Exception) { return null; }
        }

        static Page ReadFields(IUIAutomationElement root,IUIAutomationElement doc,IUIAutomationElement selected,bool fields) {
            var q=queries.Value;
            if (!fields) return new Page(doc, selected, null, null);
            var edits = root.FindAllBuildCache(Descendants, q.Eligible, q.Fields);
            // A busy page can still be bound. Never infer a unique field from a partial list.
            if (edits.Length > 64) return new Page(doc,selected,null,null);
            IUIAutomationElement editor = null, search = null;
            int composers = 0, searches = 0;
            bool uncertainEditor=false;
            for (int i = 0; i < edits.Length; i++) {
                var field = edits.GetElement(i);
                string name=field.CachedName??"";
                if(!Hit.Safe(name)){uncertainEditor=true;continue;}
                string label=Catalog.Clean(name);
                if (!false.Equals(field.GetCachedPropertyValueEx(ReadOnly, 1))) {
                    if(Hit.Matches(label,"reply") || LiteralDraft.UnclearComposer(label) ||
                       LiteralDraft.Composer(label,false))uncertainEditor=true;
                    continue;
                }
                if(Hit.ReplyLabel(label)){editor=field;composers++;continue;}
                switch (label) {
                    case "search field": case "search bar": case "search": case "search box": case "search this site":
                        search = field; searches++; break;
                    default:
                        // An alternate or unclear label must not make its peer appear unique.
                        if(Hit.Matches(label,"reply") || LiteralDraft.UnclearComposer(label) ||
                           LiteralDraft.Composer(label,false))uncertainEditor=true;
                        break;
                }
            }
            bool unique=!uncertainEditor && composers == 1 && root.FindFirst(Descendants,q.UnavailableEdit)==null;
            return new Page(doc, selected, unique ? editor : null, searches == 1 ? search : null);
        }

        static IUIAutomationElement FocusedDocument(System.Collections.Generic.List<IUIAutomationElement> docs, IWindowScope owner) {
            if (!owner.Active) return null;
            var node = Client.GetFocusedElement();
            for (int depth = 0; node != null && depth < 32; depth++) {
                if (docs.Any(d => Client.CompareElements(d, node) != 0)) return node;
                if (node.CurrentNativeWindowHandle == owner.Hwnd) break;
                node = Client.RawViewWalker.GetParentElement(node);
            }
            return null;
        }
    }
}
