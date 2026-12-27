using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using NativeUI;

namespace Batto {
    sealed class Hit {
        internal IUIAutomationElement Node;
        internal int Role;
        internal string Label;
        internal Rectangle Box;
        internal bool Same(Hit other) {
            return other!=null && other.Role==Role && Label==other.Label && Box==other.Box &&
                Page.Client.CompareElements(Node,other.Node)!=0;
        }
        // A numbered follow-up reuses the original query, including a "show" query.
        internal static bool ComposerQuery(Guided a) {
            return a!=null && a.Role==Page.EditType && a.Label=="reply";
        }
        internal static bool ReplyLabel(string name) {
            return LiteralDraft.Composer(name,false) && (Matches(name,"reply") || Catalog.Clean(name)=="composer");
        }
        internal static bool WritableComposer(string name,object readOnly,bool focusable) {
            return focusable && false.Equals(readOnly) && ReplyLabel(name);
        }
        internal static bool Matches(string name,string label) {
            if(label=="")return true;
            var words=Catalog.Clean(name);
            if(label=="reply" && new[]{"message composer","message","write a message","type a message"}.Contains(words))return true;
            return Regex.IsMatch(words,@"(?<![\p{L}\d])"+Regex.Escape(label)+@"(?![\p{L}\d])");
        }
        internal static bool Safe(string label) {
            return label.Length<=160 && !label.Any(Char.IsControl) &&
                !Regex.IsMatch(label,@"(?i)\b(pass(word|code)|otp|one.time|security code|pin|card number|credit card|cvv|secret|payment|login|sign in|token|credential|account number|send|submit|purchase|delete|checkout|pay|confirm)\b");
        }
    }

    sealed partial class Page {
        static bool InScope(IUIAutomationElement node,IUIAutomationElement root,string scope) {
            if(scope=="")return true;
            for(int depth=0;depth<18;depth++) {
                node=Client.RawViewWalker.GetParentElement(node);
                if(node==null)return false;
                if(Client.CompareElements(node,root)!=0)return false;
                int type=node.CurrentControlType;
                if(type==DocumentType || node.CurrentIsPassword!=0)return false;
                if(type==EditType)continue;
                if(Hit.Matches(node.CurrentName??"",scope))return true;
                // Do not borrow a label from another row or from a whole document.
                if(type==50007 || type==50029 || type==50026 || type==50028) {
                    var labels=node.FindAll(TreeScope.TreeScope_Children,Is(Type,50020));
                    for(int i=0;i<Math.Min(12,labels.Length);i++)
                        if(Hit.Matches(labels.GetElement(i).CurrentName??"",scope))return true;
                }
            }
            return false;
        }

        internal static List<Hit> Locate(IUIAutomationElement root,Guided a,CancellationToken stop) {
            bool text=a.Verb=="find" && a.Role==0, tabs=a.Role==TabType;
            var types=Is(Type,a.Role!=0 ? a.Role : EditType);
            if(a.Role==0)foreach(var type in text ? new[]{50000,50005,50020,50007,50011} : new[]{50000,50003,50005,50011})
                types=Client.CreateOrCondition(types,Is(Type,type));
            foreach(var condition in new[]{Is(Enabled,true),Is(Password,false),Is(Offscreen,false)})
                types=Client.CreateAndCondition(types,condition);
            var cache=Client.CreateCacheRequest();
            bool composer=Hit.ComposerQuery(a);
            // Check existence only. Never request a name or value from a protected edit.
            if(composer && root.FindFirst(Descendants,queries.Value.UnavailableEdit)!=null)return null;
            if(composer)cache.AddProperty(ReadOnly);
            foreach(int property in new[]{Name,Type,30001,Focusable,30173})cache.AddProperty(property);
            // Browser tab commands enumerate the native strip once, in provider order.
            var entries=root.FindAllBuildCache(tabs ? TreeScope.TreeScope_Children : Descendants,types,cache);
            if(entries.Length>4096)return null;
            var hits=new List<Hit>();
            for(int i=0;i<entries.Length;i++) {
                stop.ThrowIfCancellationRequested();
                var node=entries.GetElement(i);
                int role=node.CachedControlType;
                string name=node.CachedName??"";
                if(!composer)name=name.Trim();
                if(!Hit.Safe(name)) {
                    if(composer && InScope(node,root,a.Scope))return null;
                    continue;
                }
                if(composer) {
                    name=name.Trim();
                    if(!Hit.Matches(name,a.Label) && !LiteralDraft.UnclearComposer(name) && !LiteralDraft.Composer(name,false))continue;
                    if(!InScope(node,root,a.Scope))continue;
                    // Never drop an in-scope peer and move a later field into its position.
                    if(!Hit.WritableComposer(name,node.GetCachedPropertyValueEx(ReadOnly, 1),
                        node.CachedIsKeyboardFocusable!=0))return null;
                } else if(!Hit.Matches(name,a.Label))continue;
                if(a.Role==50020 && Convert.ToInt32(node.GetCachedPropertyValue(30173))<=80050)continue;
                if(!text && a.Role!=50020 && !tabs && role!=50005 && node.CachedIsKeyboardFocusable==0)continue;
                var r=node.CachedBoundingRectangle;
                if(r.right<=r.left || r.bottom<=r.top) {
                    if(composer)return null;
                    continue;
                }
                if(!tabs && !composer && !InScope(node,root,a.Scope))continue;
                hits.Add(new Hit{Node=node,Role=role,Label=name,Box=Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom)});
            }
            if(tabs) {
                // Never renumber a filtered list for a positional command.
                if(a.Verb=="switch" && a.Label=="" &&
                    root.FindAll(TreeScope.TreeScope_Children,Is(Type,TabType)).Length!=hits.Count)return null;
                return hits;
            }
            return hits.OrderBy(h=>h.Box.Top).ThenBy(h=>h.Box.Left).ToList();
        }
        internal static IUIAutomationElement ScrollPane(IUIAutomationElement root,string name) {
            if(name=="")return root;
            return UniqueScrollPane(root.FindAll(Descendants,queries.Value.Scrollable),name);
        }
        internal static IUIAutomationElement UniqueScrollPane(IUIAutomationElementArray panes,string name) {
            if(panes==null || String.IsNullOrWhiteSpace(name))return null;
            // Composer aliases and partial words can select a different pane
            // or obscure a unique full label when two panes share a word.
            string wanted=Catalog.Clean(name);
            IUIAutomationElement found=null;
            for(int i=0;i<panes.Length;i++) {
                var n=panes.GetElement(i);
                if(n==null)return null;
                if(n.CurrentIsPassword!=0 || Catalog.Clean(n.CurrentName??"")!=wanted)continue;
                if(found!=null)return null;
                found=n;
            }
            return found;
        }
    }

    sealed partial class Target {
        internal List<Hit> Locate(Guided a) {
            try {
                if(!Valid || (a.Role==50019 ? !HasTab : page==null))return null;
                var root=a.Role==50019 ? TabContainer() : IsBrowser ? page.Document : Page.Client.ElementFromHandle(owner.Hwnd);
                if(root==null)return null;
                var hits=Page.Locate(root,a,Cancellation);
                return Recheck() ? hits : null;
            } catch(Exception){return null;}
        }
        internal bool FocusHit(Hit hit) {
            return hit.Role!=50019 && hit.Role!=50020 && FocusElement(hit.Node);
        }
        internal Item Link(Hit hit) {
            if(!IsBrowser || hit.Role!=50005 || !Recheck())return null;
            var legacy=hit.Node.GetCurrentPattern(10018) as IUIAutomationLegacyIAccessiblePattern;
            string url=legacy==null ? "" : legacy.CurrentValue??"";
            return url.StartsWith("https://",StringComparison.OrdinalIgnoreCase) ? Catalog.Address(url) : null;
        }
        internal bool SwitchTab(Hit hit) {
            if(!IsBrowser || hit.Role!=50019 || !Recheck())return false;
            var tab=hit.Node.GetCurrentPattern(10010) as IUIAutomationSelectionItemPattern;
            if(tab==null || tab.CurrentIsSelected!=0 || !Claim())return false;
            TraceDispatch();tab.Select();
            // A deliberate tab change retires our old watcher. Only read the expected tab.
            for(int i=0;i<15 && owner.Active;i++) {
                if(tab.CurrentIsSelected!=0){TraceMark(CommandTrace.Code.EffectVerified);return true;}
                Thread.Sleep(20);
            }
            TraceMark(CommandTrace.Code.EffectUnverified);return false;
        }
        internal string BrowserMove(string action) {
            if(!IsBrowser || page==null || !Recheck())return "Choose an active browser tab.";
            if(action.Contains("zoom")) {
                var z=page.Document.GetCurrentPattern(10028) as IUIAutomationTransformPattern2;
                if(z==null || z.CurrentCanZoom==0)return "Page zoom unavailable. Use Ctrl +, − or 0.";
                double before=z.CurrentZoomLevel;
                double level=action=="reset zoom" ? 100 : before+(action=="zoom in" ? 10 : -10);
                if(!Claim())return "Tab changed.";
                TraceDispatch();z.Zoom(Math.Max(z.CurrentZoomMinimum,Math.Min(z.CurrentZoomMaximum,level)));
                bool changed=TraceResult(Recheck() && z.CurrentZoomLevel!=before,CommandTrace.Code.EffectVerified,CommandTrace.Code.EffectUnverified);
                return changed ? "Zoom "+z.CurrentZoomLevel+"%" : "Zoom unchanged.";
            }
            // WM_APPCOMMAND targets this HWND only. Never invoke a webpage button called Back.
            IntPtr result;
            int command=action=="go back" ? 1 : 2;
            if(!Claim())return "History unavailable.";
            TraceDispatch();
            if(SendMessageTimeout(owner.Hwnd,0x319,owner.Hwnd,new IntPtr(command<<16),2,300,out result)==IntPtr.Zero){
                TraceMark(CommandTrace.Code.EffectUnverified);return "History unavailable.";
            }
            for(int i=0;i<15 && owner.Active;i++) {
                var after=Page.Read(owner,false);
                if(after!=null && !page.SameDocument(after)){TraceMark(CommandTrace.Code.EffectVerified);return "Page changed.";}
                Thread.Sleep(25);
            }
            TraceMark(CommandTrace.Code.EffectUnverified);return "History change unverified.";
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr w,IntPtr l,int flags,int wait,out IntPtr result);

        IUIAutomationElement movedPane;
        double beforeMove,afterMove;
        internal bool MovePane(string text,Target last) {
            TraceMark(CommandTrace.Code.FocusRoute);
            var request=PaneRequest.Parse(text);
            return request!=null && MovePaneCore(request,last,
                ()=>Page.OwnerScrollAnchor(owner,page==null?null:page.Document,request.Direction,TraceAttempt));
        }
        internal bool MovePaneAtPointer(string text,Target last,Point point) {
            var request=PaneRequest.Parse(text);
            return request!=null && MovePaneCore(request,last,()=>PointerScrollAnchor(point,request.Direction));
        }
        // Unnamed half-page/top/bottom requests must resolve the very same
        // focused scroll owner as ordinary scrolling, not a non-scrollable window root.
        bool MoveFocusedPane(PaneRequest request,Func<IUIAutomationElement> focused) {
            if(focused==null || page==null || !Valid){TraceMark(CommandTrace.Code.ScopeFailed);return false;}
            int direction=request.Direction;
            var pane=Page.ActiveScrollPane(page.Document,direction,focused(),TraceAttempt,()=>{
                if(request.Endpoint && Valid)
                    ScrollFailure=direction<0?"Already at the top.":"Already at the bottom.";
            });
            if(pane==null)return false;
            TraceMark(CommandTrace.Code.PaneSelected);
            var fresh=Page.Read(owner,false);
            if(!Valid || !page.SameDocument(fresh)){TraceMark(CommandTrace.Code.TargetChanged);return false;}
            var focusAnchor=focused();
            var check=Page.ActiveScrollPane(fresh.Document,direction,focusAnchor,TraceAttempt);
            if(check==null || Page.Client.CompareElements(check,pane)==0 ||
                !Page.WithinDocument(check,fresh.Document,false)){TraceMark(CommandTrace.Code.PaneChanged);return false;}
            IUIAutomationScrollPattern p;double before;
            if(!Page.CurrentScrollPosition(check,out p,out before) || !ScrollMeasurement.CanMove(before,direction))return false;
            var geometry=new ScrollGeometry(check,p,IsBrowser);
            if(!geometry.Matches(check,p))return false;
            double view=geometry.View;
            double goal=request.Goal(before,view);
            if(!ScrollMeasurement.Progressed(before,goal,direction))return false;
            uint inputStamp;bool observe=CaptureScrollInput(out inputStamp);
            if(!ClaimScroll(check,geometry,before,null,out p))return false;
            ScrollFailure="The scroll was requested but the page did not confirm movement. Check before repeating.";
            TraceDispatch();p.SetScrollPercent(-1,goal);
            int step=request.Endpoint?0:direction*(request.WholePage?2:HalfStep);
            return CompleteScroll(check,geometry,before,direction,step,
                focusAnchor,focused,observe,inputStamp,goal);
        }
        internal bool MovePaneWithFocus(string text,Target last,Func<IUIAutomationElement> focused) {
            var request=PaneRequest.Parse(text);
            return request!=null && MovePaneCore(request,last,focused);
        }
        bool MovePaneCore(PaneRequest request,Target last,Func<IUIAutomationElement> focused) {
            try { return MovePaneBound(request,last,focused); }
            catch(System.Runtime.InteropServices.COMException) {
                TraceMark(CommandTrace.Code.ProviderFault);
                ScrollFailure="The pane could not confirm movement. Check before repeating.";
                return false;
            }
        }
        bool MovePaneBound(PaneRequest request,Target last,Func<IUIAutomationElement> focused) {
            if(page==null || !Recheck())return false;
            bool back=request.Back;
            string name=request.Name;
            if(!back && name=="")return MoveFocusedPane(request,focused);
            double prior=-1;
            if(back && (last==null || !SameDocument(last) || last.movedPane==null || !PreviousScrollOffset(last,out prior)))return false;
            var root=owner.Browser || back ? page.Document : Page.Client.ElementFromHandle(owner.Hwnd);
            var node=back ? last.movedPane : Page.ScrollPane(root,name);
            IUIAutomationScrollPattern p;double before;
            if(!Page.CurrentScrollPosition(node,out p,out before) || !ScrollMeasurement.Usable(before) ||
                !Page.WithinDocument(node,page.Document,false))return false;
            var geometry=new ScrollGeometry(node,p,IsBrowser);
            if(!geometry.Matches(node,p) || (back && (!ScrollMeasurement.SamePosition(prior,before) || !last.verifiedGeometry.Matches(node,p))))return false;
            double view=geometry.View;
            double goal=back ? last.beforeMove : request.Goal(before,view);
            int direction=back ? Math.Sign(goal-before) : request.Direction;
            if(!ScrollMeasurement.Progressed(before,goal,direction) || !Recheck())return false;
            var same=back ? last.movedPane : Page.ScrollPane(root,name);
            if(same==null || Page.Client.CompareElements(node,same)==0 || !Page.WithinDocument(same,page.Document,false) ||
                (back && !last.Valid))return false;
            uint stamp;bool observe=CaptureScrollInput(out stamp);
            if(!ClaimScroll(same,geometry,before,back ? last : null,out p))return false;
            TraceDispatch();p.SetScrollPercent(-1,goal);
            return CompleteScroll(same,geometry,before,direction,back ? 0 : 2*direction,
                null,null,observe,stamp,goal);
        }
    }
}
