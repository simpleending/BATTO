using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using NativeUI;

namespace Batto {
    // Construct and dispose on the UI thread. Only worker threads call the provider.
    sealed partial class Target : IDisposable {
        readonly IWindowScope owner;
        readonly BrowserPipe direct;
        readonly Stopwatch age = Stopwatch.StartNew();
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly Win.WindowEvent listener;
        IntPtr foreground, selection, title;
        IntPtr palette;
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
                // Chromium briefly activates the child rendering HWND during a focus change.
                int pid;
                if (focusing && Win.GetAncestor(h, 2) == owner.Hwnd &&
                    Win.GetWindowThreadProcessId(h, out pid) != 0 && pid == owner.Pid) return;
            } else if (kind == 0x800C && (h != owner.Hwnd || obj != 0)) return;
            stop.Cancel();
        }

        internal bool Pin() {
            if (!Valid) return false;
            if (!owner.Browser) {
                if (!owner.Self && owner.Hwnd!=IntPtr.Zero) page=Page.Read(owner);
                return Valid;
            }
            if (direct != null) return direct.Pin(() => Valid) && Valid;
            page = Page.Read(owner);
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

        internal bool Claim() {
            return Interlocked.CompareExchange(ref used, 1, 0) == 0 && Valid;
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
                invoke.Invoke();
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
                    node.accDoDefaultAction(0);
                    return true;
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
                invoke.Invoke();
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
                button.SetFocus();
                return Valid && owner.Focused(page.Document,button) && Recheck();
            } catch (Exception) { return false; }
        }

        internal bool Scroll(int step) {return Scroll(step,null);}
        internal bool Scroll(int step,Target follow) {
            try {
                if(follow!=null && !SameDocument(follow))return false;
                if (step == 0 || Math.Abs(step) > 2 || !Valid) return false;
                if (direct != null) return Claim() && direct.Run("scroll" + step, () => Valid) && Valid;
                if (page == null) return false;
                const int ScrollPattern = 10004;
                var pane=Page.ActiveScrollPane(page.Document,Math.Sign(step));
                if(pane==null || (follow!=null && (follow.movedPane==null || Page.Client.CompareElements(pane,follow.movedPane)==0)))return false;
                var scroll=pane.GetCurrentPattern(ScrollPattern) as IUIAutomationScrollPattern;
                if (scroll == null || scroll.CurrentVerticallyScrollable == 0) return false;
                double before = scroll.CurrentVerticalScrollPercent;
                if(follow!=null && Math.Abs(follow.afterMove-before)>0.1)return false;
                var amount = step == -2 ? ScrollAmount.ScrollAmount_LargeDecrement : step == -1 ? ScrollAmount.ScrollAmount_SmallDecrement :
                    step == 1 ? ScrollAmount.ScrollAmount_SmallIncrement : ScrollAmount.ScrollAmount_LargeIncrement;
                if(!page.SameDocument(Page.Read(owner,false)))return false;
                var check=Page.ActiveScrollPane(page.Document,Math.Sign(step));
                if(check==null || Page.Client.CompareElements(pane,check)==0 || !Claim())return false;
                scroll.Scroll(ScrollAmount.ScrollAmount_NoAmount, amount);
                for (int i = 0; i < 12 && Valid; i++) {
                    if (i > 0) Thread.Sleep(i < 5 ? 3 : 16);
                    if ((scroll.CurrentVerticalScrollPercent - before) * step > 0) {
                        movedPane=pane;beforeMove=before;afterMove=scroll.CurrentVerticalScrollPercent;
                        return page.SameDocument(Page.Read(owner, false)) && Valid;
                    }
                }
            } catch (Exception) { }
            return false;
        }

        internal bool Focus(bool search = false) {
            if (!(search ? HasSearch : HasEditor)) return false;
            if (direct != null) return Claim() && direct.Run(search ? "search" : "composer", () => Valid) && Valid;
            return FocusElement(search ? page.Search : page.Editor);
        }

        // SELFLAG_TAKEFOCUS avoids a foreground wait in both Chromium and WPF.
        bool FocusElement(IUIAutomationElement editor, Item named=null) {
            try {
                if (editor==null || !Valid) return false;
                const int LegacyAccessible = 10018;
                IUIAutomationLegacyIAccessiblePattern focus=null;
                try { focus=editor.GetCurrentPattern(LegacyAccessible) as IUIAutomationLegacyIAccessiblePattern; }
                catch(System.Runtime.InteropServices.COMException error) {
                    if(error.ErrorCode!=unchecked((int)0x80040204)) throw; // UIA_E_NOTSUPPORTED
                }
                if ((owner.Browser && focus==null) || !Recheck()) return false;
                if (named!=null) {
                    var same=Controls().SingleOrDefault(x=>Catalog.Clean(x.Name)==Catalog.Clean(named.Name));
                    if(same==null || Page.Client.CompareElements(same.Control,editor)==0) return false;
                }
                if(!Claim()) return false;
                focusing = true;
                if (focus==null) editor.SetFocus();
                else focus.Select(1); // SELFLAG_TAKEFOCUS
                for (int i = 0; i < 12 && Valid; i++) {
                    if (i > 0) Thread.Sleep(i < 5 ? 3 : 16);
                    if (Valid && owner.Focused(page.Document, editor)) {
                        return Recheck() && owner.Focused(page.Document, editor) && Valid;
                    }
                }
            } catch (Exception) { /* The provider may go away between any two calls. */ }
            finally { focusing = false; }
            return false;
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
        const int EditType = 50004, TabType = 50019, DocumentType = 50030;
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
            internal readonly IUIAutomationCondition Chrome, Eligible, Scrollable, Native, Named;
            internal readonly IUIAutomationCacheRequest Fields, NativeInfo;
            internal Queries() {
                var u = Client;
                var tab = u.CreateAndCondition(Is(Type, TabType), Is(Selected, true));
                var visible = Is(Offscreen, false);
                Chrome = u.CreateAndCondition(visible, u.CreateOrCondition(tab, Is(Type, DocumentType)));
                const int VerticalScroll=30058;
                Scrollable=u.CreateAndCondition(visible,u.CreateAndCondition(Is(Enabled,true),Is(VerticalScroll,true)));
                Eligible = u.CreateAndCondition(visible, Is(Type, EditType));
                foreach (var rule in new[] { Is(Password, false), Is(Enabled, true), Is(Focusable, true) })
                    Eligible = u.CreateAndCondition(Eligible, rule);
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

        internal static Page Read(IWindowScope owner, bool fields = true) {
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
                    // Multiple panes block scroll verification, but named controls can still be unique.
                    if (!fields && panes.Length>1) return null;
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
                    else if (type != TabType || selected != null) return null;
                    else selected = node;
                }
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
            for (int i = 0; i < edits.Length; i++) {
                var field = edits.GetElement(i);
                if (!false.Equals(field.GetCachedPropertyValueEx(ReadOnly, 1))) continue;
                switch (Catalog.Clean(field.CachedName)) {
                    case "reply": case "reply field": case "message composer": case "message": case "write a message": case "type a message":
                        editor = field; composers++; break;
                    case "search field": case "search bar": case "search": case "search box": case "search this site":
                        search = field; searches++; break;
                }
            }
            return new Page(doc, selected, composers == 1 ? editor : null, searches == 1 ? search : null);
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
