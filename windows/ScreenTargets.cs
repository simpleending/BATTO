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
            foreach(int property in new[]{Name,Type,30001,Focusable,30173})cache.AddProperty(property);
            // Browser tab commands enumerate the native strip once, in provider order.
            var entries=root.FindAllBuildCache(tabs ? TreeScope.TreeScope_Children : Descendants,types,cache);
            if(entries.Length>4096)return null;
            var hits=new List<Hit>();
            for(int i=0;i<entries.Length;i++) {
                stop.ThrowIfCancellationRequested();
                var node=entries.GetElement(i);
                int role=node.CachedControlType;
                string name=(node.CachedName??"").Trim();
                if(!Hit.Safe(name) || !Hit.Matches(name,a.Label))continue;
                if(a.Role==50020 && Convert.ToInt32(node.GetCachedPropertyValue(30173))<=80050)continue;
                if(!text && a.Role!=50020 && !tabs && role!=50005 && node.CachedIsKeyboardFocusable==0)continue;
                var r=node.CachedBoundingRectangle;
                if(r.right<=r.left || r.bottom<=r.top || (!tabs && !InScope(node,root,a.Scope)))continue;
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
            var panes=root.FindAll(Descendants,queries.Value.Scrollable);
            IUIAutomationElement found=null;
            for(int i=0;i<panes.Length;i++) {
                var n=panes.GetElement(i);
                if(n.CurrentIsPassword!=0 || !Hit.Matches(n.CurrentName??"",name))continue;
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
            tab.Select();
            // A deliberate tab change retires our old watcher. Only read the expected tab.
            for(int i=0;i<15 && owner.Active;i++) {
                if(tab.CurrentIsSelected!=0)return true;
                Thread.Sleep(20);
            }
            return false;
        }
        internal string BrowserMove(string action) {
            if(!IsBrowser || page==null || !Recheck())return "Choose an active Chrome or Edge tab.";
            if(action.Contains("zoom")) {
                var z=page.Document.GetCurrentPattern(10028) as IUIAutomationTransformPattern2;
                if(z==null || z.CurrentCanZoom==0)return "Page zoom unavailable. Use Ctrl +, − or 0.";
                double before=z.CurrentZoomLevel;
                double level=action=="reset zoom" ? 100 : before+(action=="zoom in" ? 10 : -10);
                if(!Claim())return "Tab changed.";
                z.Zoom(Math.Max(z.CurrentZoomMinimum,Math.Min(z.CurrentZoomMaximum,level)));
                return Recheck() && z.CurrentZoomLevel!=before ? "Zoom "+z.CurrentZoomLevel+"%" : "Zoom unchanged.";
            }
            // WM_APPCOMMAND targets this HWND only. Never invoke a webpage button called Back.
            IntPtr result;
            int command=action=="go back" ? 1 : 2;
            if(!Claim() || SendMessageTimeout(owner.Hwnd,0x319,owner.Hwnd,new IntPtr(command<<16),2,300,out result)==IntPtr.Zero)
                return "History unavailable.";
            for(int i=0;i<15 && owner.Active;i++) {
                var after=Page.Read(owner,false);
                if(after!=null && !page.SameDocument(after))return "Page changed.";
                Thread.Sleep(25);
            }
            return "History change unverified.";
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr w,IntPtr l,int flags,int wait,out IntPtr result);

        IUIAutomationElement movedPane;
        double beforeMove,afterMove;
        internal bool MovePane(string text,Target last) {
            if(page==null || !Recheck())return false;
            bool back=text=="scroll back";
            string name=Regex.Replace(text,@"\b(scroll|to|the|in|up|down|top|bottom|half|a|page|back)\b","").Trim();
            var root=owner.Browser || name=="" ? page.Document : Page.Client.ElementFromHandle(owner.Hwnd);
            if(back && (!SameDocument(last) || last.movedPane==null))return false;
            var node=back ? last.movedPane : Page.ScrollPane(root,name);
            if(node==null)return false;
            var p=node.GetCurrentPattern(10004) as IUIAutomationScrollPattern;
            if(p==null || p.CurrentVerticallyScrollable==0)return false;
            double before=p.CurrentVerticalScrollPercent,view=p.CurrentVerticalViewSize;
            if(before<0 || view>=100 || (back && Math.Abs(last.afterMove-before)>.1))return false;
            double delta=(text.Contains("half") ? .5 : 1)*100*view/(100-view);
            double goal=back ? last.beforeMove : text.EndsWith("top") ? 0 : text.EndsWith("bottom") ? 100 :
                Math.Max(0,Math.Min(100,before+(text.Contains("up") ? -delta : delta)));
            if(goal==before || !Recheck() || !Claim())return false;
            p.SetScrollPercent(-1,goal);
            for(int i=0;i<15 && Valid;i++) {
                double now=p.CurrentVerticalScrollPercent;
                if((now-before)*(goal-before)>0 && (!back || Math.Abs(now-goal)<.2)) {
                    movedPane=node;beforeMove=before;afterMove=now;return Recheck();
                }
                Thread.Sleep(15);
            }
            return false;
        }
    }
}
