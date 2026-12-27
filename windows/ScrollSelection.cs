using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using NativeUI;

namespace Batto {
    internal static class ScrollChoice {
        // Negative values mean abstain, not "pick the first one".
        internal static int Select(int focus,int root,int[] eligible,bool inside,bool focusBlocked) {
            if(!inside || focusBlocked || eligible==null || eligible.Length>32)return -1;
            if(focus>=0 && Array.IndexOf(eligible,focus)>=0)return focus;
            if(root>=0 && Array.IndexOf(eligible,root)>=0)return root;
            return eligible.Length==1 ? eligible[0] : -1;
        }
    }
    internal static class ScrollMeasurement {
        internal static bool Usable(double percent) { return percent>=0 && percent<=100; }
        internal static bool CanMove(double percent,int direction) {
            return Usable(percent) && (direction==-1 ? percent>0 : direction==1 && percent<100);
        }
        internal static bool SamePosition(double before,double now) {
            return Usable(before) && Usable(now) && before==now;
        }
        internal static int SettleDelay(long elapsed,int budget) {
            int delay=budget==Page.BrowserScrollProofMs ? 40 : 16;
            return elapsed>=0 && elapsed<=budget-delay ? delay : -1;
        }
        internal static bool ContentRow(int type,bool offscreen,int childTop,int childBottom,int paneTop,int paneBottom) {
            if(offscreen || childBottom<=childTop || paneBottom<=paneTop)return false;
            switch(type) {
                case 50004:case 50014:case 50017:case 50021: // edit, scrollbar, status, toolbar
                case 50026:case 50030:case 50034:case 50035: // group, document, headers
                    return false;
            }
            return childBottom>paneTop && childTop<paneBottom;
        }
        internal static int AnchorRank(int type,bool offscreen,bool ownsScroll,int y,int end,int clipTop,int clipBottom) {
            if(ownsScroll || !ContentRow(type,offscreen,y,end,clipTop,clipBottom))return 0;
            switch(type) {
                case 50009:case 50010:case 50011:case 50022: // menu, menu bar/item, tooltip
                case 50027:case 50032:case 50037:case 50038: // thumb, window, title bar, separator
                    return 0;
                case 50008:case 50023:case 50028:case 50036: // list, tree, data grid, table
                case 50018:case 50025:case 50033: // tab, custom, pane
                    return 1;
                default:return 2;
            }
        }
        // Prefer text away from sticky header/footer strips. Ranking is only
        // for choosing the original witness. It never counts as movement.
        internal static int BodyRank(int type,int top,int bottom,int start,int end,bool listLeaf=false) {
            if((type!=50020 && type!=50005 && !(listLeaf && type==50007)) ||
                !ContentRow(type,false,top,bottom,start,end))return 0;
            double inset=((double)end-start)/4;
            if(bottom<=start+inset || top>=end-inset)return 1;
            return type==50005?2:3;
        }
        // A browser can expose an ordinary article list as List -> ListItem.
        // Only follow a passive path to the individual content row. Never
        // promote a selectable list box, layout container or native widget.
        internal static bool ListPath(int role,int parent,bool browser,bool control,bool enabled,bool focusable) {
            if(!browser || !control || !enabled || focusable)return false;
            if(role==50007)return parent==50008;
            return role==50008 && (parent==50030 || parent==50026);
        }
        // A layout container alone cannot establish membership of a moving row.
        internal static bool Eligible(int rank,bool content,bool belongs,int row,int column) {
            return rank==2 || (rank==1 && content && belongs && row>=0 && column>=0);
        }
        internal static bool Fresh(long ageMs) { return ageMs>=0 && ageMs<=10000; }
        // Only the native position measured within the original movement
        // budget is eligible. A subsequent observation may veto it, never
        // promote a new offset, a rebound, or a partial named movement.
        internal static bool RetainNativePosition(double before,double prior,double sample,double recheck,
            int direction,double? goal,long observedMs) {
            return observedMs>=0 && observedMs<=Page.NativeScrollProofMs && SamePosition(sample,recheck)
                && Confirmed(before,prior,sample,direction,goal);
        }
        internal static bool Confirmed(double before,double first,double final,int direction,double? goal) {
            return Progressed(before,first,direction) && Progressed(before,final,direction) &&
                !Progressed(first,final,-direction) && (!goal.HasValue || Reached(before,final,direction,goal.Value));
        }
        // Independent of the provider's position percentage. Only a content
        // peer translating in the expected direction can corroborate motion.
        internal static bool AnchorMoved(int oldTop,int newTop,double before,double now,int height,double view) {
            if(height<=0 || !SameView(view,view) || !Usable(before) || !Usable(now))return false;
            double pixels=(now-before)*height*(100-view)/(100*view);
            double displacement=(double)oldTop-newTop;
            // UIA bounds can include border pixels. A stationary anchor never counts.
            return displacement*pixels>0 && Math.Abs(pixels-displacement)<=Math.Max(1,Math.Abs(pixels)*.05);
        }
        // UIA rounds rectangle edges independently at a fractional offset. Require
        // both edges to witness the same translation and bracket the predicted shift.
        internal static bool RowMoved(int top,int height,int newTop,int newBottom,double before,double now,int span,double view) {
            if(!AnchorMoved(top,newTop,before,now,span,view) || newBottom<=newTop)return false;
            if(newBottom-newTop==height)return true;
            if(Math.Abs((long)newBottom-newTop-height)!=1 || !AnchorMoved(top+height,newBottom,before,now,span,view))return false;
            double scale=span*(100-view)/(100*view);
            double pixels=(now-before)*scale;
            // An odd viewport after a half-page move can start AND land
            // on a half-pixel, even when the requested travel is integral.
            bool fractional=Math.Abs(before*scale-Math.Round(before*scale))>.000001 ||
                Math.Abs(now*scale-Math.Round(now*scale))>.000001;
            return fractional && (top-newTop-pixels)*(top+height-newBottom-pixels)<=.000001;
        }
        internal static bool SameView(double before,double now) {
            return before>0 && before<100 && now>0 && now<100 && Math.Abs(before-now)<.000001;
        }
        internal static bool Reached(double before,double now,int direction,double goal) {
            // Compare inclusive endpoints at the provider's precision. Subtracting
            // two nearby percentages can reject the boundary itself (75.2 - 75).
            double tolerance=Math.Min(.2,Math.Abs(goal-before)/20);
            return Progressed(before,goal,direction) && Progressed(before,now,direction) &&
                now>=goal-tolerance && now<=goal+tolerance;
        }
        internal static bool Progressed(double before,double after,int direction) {
            return Usable(before) && Usable(after) && (direction==-1 || direction==1) && (after-before)*direction>0;
        }
    }
    internal struct ScrollTrack {
        internal readonly int Left,Top,Right,Bottom,Orientation;
        internal ScrollTrack(int left,int top,int right,int bottom,int orientation) {
            Left=left;Top=top;Right=right;Bottom=bottom;Orientation=orientation;
        }
        // UIA orientation can be unspecified (0). Reject a reported axis
        // which contradicts the bounds rather than silently changing axes.
        internal bool Horizontal {
            get { return (Orientation==0 || Orientation==1) && Bottom>Top && Right-Left>Bottom-Top; }
        }
        internal bool AcrossInside(int left,int top,int right,int bottom) {
            return Horizontal && Left>=left && Right<=right && Top>=top && Bottom<=bottom;
        }
        internal bool ClipBottom(int left,int top,int right,int bottom,out int end) {
            end=Top;
            // Without a vertical span, an inset or floating bar gives no reliable upper edge.
            return Horizontal && Left==left && Right==right && Bottom==bottom && Top>top;
        }
        internal bool VerticalInside(int left,int top,int right,int bottom) {
            return (Orientation==0 || Orientation==2) && Left>=left && Right<=right && Top>=top && Bottom<=bottom &&
                Right>Left && Bottom-Top>Right-Left;
        }
        internal bool Same(ScrollTrack other) {
            return Left==other.Left && Top==other.Top && Right==other.Right &&
                Bottom==other.Bottom && Orientation==other.Orientation;
        }
    }
    // A changing view ratio or pane rectangle invalidates normalized proof.
    // Stable values alone do not establish physical offset on arbitrary providers.
    internal sealed class ScrollGeometry {
        [System.Runtime.InteropServices.DllImport("user32.dll",ExactSpelling=true)]
        static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        // Chromium can virtualize an offscreen row at another monitor's
        // scale. Pin its physical coordinate space for each synchronous read.
        // A native WPF peer already reports consistent bounds in the caller's
        // context. Overriding that context can instead scale the row twice.
        readonly bool browser;
        tagRECT Bounds(IUIAutomationElement node) {
            if(!browser)return node.CurrentBoundingRectangle;
            IntPtr prior;
            try {prior=SetThreadDpiAwarenessContext(new IntPtr(-3));} // PER_MONITOR_AWARE
            catch(EntryPointNotFoundException){return node.CurrentBoundingRectangle;}
            if(prior==IntPtr.Zero)return default(tagRECT);
            try {return node.CurrentBoundingRectangle;}
            finally {
                if(SetThreadDpiAwarenessContext(prior)==IntPtr.Zero)
                    throw new InvalidOperationException("Could not restore the scroll observer's display context.");
            }
        }
        internal readonly double View;
        readonly int left,top,right,bottom;
        readonly IUIAutomationElement anchor,track,horizontal;
        struct LayoutPeer {
            internal readonly IUIAutomationElement Node;
            internal readonly int Role;
            internal LayoutPeer(IUIAutomationElement node,int role){Node=node;Role=role;}
        }
        readonly List<LayoutPeer> groups=new List<LayoutPeer>();
        readonly ScrollTrack shape,horizontalShape;
        readonly int anchorType,anchorRow,anchorColumn,clipTop,clipBottom;
        readonly bool textPeer;
        internal bool HasAnchor { get { return anchor!=null; } }
        int ViewportHeight { get { return clipBottom-clipTop; } }
        readonly int anchorTop,anchorHeight,anchorLeft,anchorRight;
        internal ScrollGeometry(IUIAutomationElement pane,IUIAutomationScrollPattern pattern,bool browser) {
            this.browser=browser;
            View=pattern.CurrentVerticalViewSize;
            var box=Bounds(pane);
            left=box.left;top=box.top;right=box.right;bottom=box.bottom;
            // Inspect only this pane's visible controls and bounded layout groups.
            // No global hit testing, accessible text, editable or password values.
            // Filter on the provider side. Scrolled-out rows must not exhaust
            // the search before the first visible row or the vertical scrollbar.
            var u=Page.Client;
            var visible=u.CreateAndCondition(u.CreatePropertyCondition(30016,true),u.CreatePropertyCondition(30022,false));
            var children=pane.FindAll(TreeScope.TreeScope_Children,visible);
            if(children==null || children.Length>96)return;
            // Determine the clip first. A strip in the outer border must
            // never displace a later row intersecting the actual viewport.
            IUIAutomationElement selected,across;ScrollTrack measured,acrossShape;
            if(!ReadTrack(pane,out selected,out measured,out across,out acrossShape))return;
            track=selected;shape=measured;horizontal=across;horizontalShape=acrossShape;
            clipTop=track==null ? top : shape.Top;
            clipBottom=track==null ? bottom : shape.Bottom;
            if(track==null && horizontal!=null) {
                int end;
                if(!horizontalShape.ClipBottom(left,top,right,bottom,out end))return;
                clipBottom=end;
            }
            int best=0;
            for(int i=0;i<children.Length;i++) {
                var child=children.GetElement(i);
                if(child==null || child.CurrentIsPassword!=0)continue;
                int type=child.CurrentControlType;
                var bounds=Bounds(child);
                if(bounds.right<=bounds.left || bounds.right<=left || bounds.left>=right)continue;
                if(type==50004 || type==50014 || !DirectChild(pane,child))continue;
                int rank=ScrollMeasurement.AnchorRank(type,child.CurrentIsOffscreen!=0,OwnsScroll(child),
                    bounds.top,bounds.bottom,clipTop,clipBottom);
                if(rank<=best)continue;
                int row=-1,column=-1;
                if(rank==1 && !GridRow(pane,child,out row,out column))continue;
                best=rank;anchor=child;anchorType=type;
                anchorRow=row;anchorColumn=column;
                anchorTop=bounds.top;anchorHeight=bounds.bottom-bounds.top;
                anchorLeft=bounds.left;anchorRight=bounds.right;
                if(best==2)break;
            }
            // A document's first control may be fixed navigation. Prefer a text
            // peer in the body before dispatch. Keep the same peer for all proof
            // reads, including when the page has no stronger candidate.
            bool document=pane.CurrentControlType==50030;
            if(best==0 || document) {
                var pick=new TextPeer();
                VisibleText(pane,children,visible,pick,document);
                if(pick.Node==null)return;
                groups.AddRange(pick.Path);
                var bounds=Bounds(pick.Node);
                textPeer=true;anchor=pick.Node;anchorType=pick.Role;anchorRow=anchorColumn=-1;
                anchorTop=bounds.top;anchorHeight=bounds.bottom-bounds.top;
                anchorLeft=bounds.left;anchorRight=bounds.right;
            }
        }
        // Chromium often exposes a single Group per document, with paragraphs
        // underneath it. Neither a wrapper nor a nested scroller proves movement.
        sealed class TextPeer {
            internal int Remaining=96,Branches=12,Rank,Role;
            internal IUIAutomationElement Node;
            internal LayoutPeer[] Path;
        }
        void VisibleText(IUIAutomationElement parent,IUIAutomationElementArray children,
            IUIAutomationCondition visible,TextPeer pick,bool document,int depth=0) {
            if(children==null || children.Length>96 || depth>6)return;
            for(int i=0;i<children.Length && pick.Remaining>0;i++){
                pick.Remaining--;
                var node=children.GetElement(i);
                if(node==null)continue;
                int role=node.CurrentControlType;
                if(groups.Count!=0 && groups[groups.Count-1].Role==50008 && role!=50007)continue;
                bool list=browser && (role==50008 || role==50007);
                if(role!=50026 && role!=50020 && role!=50005 && !list)continue;
                if(node.CurrentIsPassword!=0 || node.CurrentIsOffscreen!=0 || OwnsScroll(node))continue;
                int keep=groups.Count;
                if(!AppendLayoutPath(parent,node)){
                    groups.RemoveRange(keep,groups.Count-keep);continue;
                }
                // Chromium exposes a plain list item as a leaf with no text
                // child. Never use a list box, a nested scroller or a row
                // containing another control to vouch for document movement.
                bool row=role==50007;
                if(list && (!ScrollMeasurement.ListPath(role,groups.Count==0 ? parent.CurrentControlType : groups[groups.Count-1].Role,
                    browser,node.CurrentIsControlElement!=0,node.CurrentIsEnabled!=0,node.CurrentIsKeyboardFocusable!=0) ||
                    // Chromium may keep decorative text in the raw view.
                    // A child in Control View makes this an ineligible row.
                    (row && Page.Client.ControlViewWalker.GetFirstChildElement(node)!=null))) {
                    groups.RemoveRange(keep,groups.Count-keep);continue;
                }
                if(role==50026 || role==50008) {
                    if(pick.Branches>0 && groups.Count<10) {
                        pick.Branches--;
                        groups.Add(new LayoutPeer(node,role));
                        VisibleText(node,node.FindAll(TreeScope.TreeScope_Children,visible),visible,pick,document,depth+1);
                    }
                } else {
                    var b=Bounds(node);
                    int rank=ScrollMeasurement.BodyRank(role,b.top,b.bottom,clipTop,clipBottom,row);
                    if(rank>pick.Rank && b.right>b.left && b.right>left && b.left<right && node.CurrentIsContentElement!=0) {
                        pick.Rank=rank;pick.Role=role;pick.Node=node;pick.Path=groups.ToArray();
                    }
                }
                groups.RemoveRange(keep,groups.Count-keep);
                if(pick.Rank==3 || (!document && pick.Node!=null))return;
            }
        }
        // A provider can flatten non-control paragraphs in FindAll. Retain
        // every actual raw parent so a replacement wrapper invalidates proof.
        bool AppendLayoutPath(IUIAutomationElement parent,IUIAutomationElement child) {
            int start=groups.Count;
            var u=Page.Client;
            var walker=u.RawViewWalker;
            for(var p=walker.GetParentElement(child);p!=null;p=walker.GetParentElement(p)){
                if(u.CompareElements(p,parent)!=0)return true;
                if(groups.Count>=10 || p.CurrentControlType!=50026 || p.CurrentIsPassword!=0 ||
                    p.CurrentIsControlElement!=0 || p.CurrentIsOffscreen!=0 || OwnsScroll(p))return false;
                groups.Insert(start,new LayoutPeer(p,50026));
            }
            return false;
        }
        bool SameParent(IUIAutomationElement pane) {
            if(groups.Count==0)return DirectChild(pane,anchor) && (!textPeer || anchor.CurrentIsContentElement!=0);
            if(anchor.CurrentIsContentElement==0 || anchor.CurrentIsControlElement==0 || anchor.CurrentIsPassword!=0)return false;
            var u=Page.Client;
            var walker=u.RawViewWalker;
            if(anchorType==50007 && (!ScrollMeasurement.ListPath(anchorType,groups[groups.Count-1].Role,browser,true,
                anchor.CurrentIsEnabled!=0,anchor.CurrentIsKeyboardFocusable!=0) || u.ControlViewWalker.GetFirstChildElement(anchor)!=null))return false;
            var node=anchor;
            for(int i=groups.Count-1;i>=0;i--){
                node=walker.GetParentElement(node);
                var peer=groups[i];
                if(node==null || u.CompareElements(node,peer.Node)==0 || node.CurrentControlType!=peer.Role ||
                    node.CurrentIsPassword!=0 || OwnsScroll(node))return false;
                if(peer.Role!=50026 && !ScrollMeasurement.ListPath(peer.Role,i==0 ? pane.CurrentControlType : groups[i-1].Role,
                    browser,node.CurrentIsControlElement!=0,node.CurrentIsEnabled!=0,node.CurrentIsKeyboardFocusable!=0))return false;
            }
            var parent=walker.GetParentElement(node);
            return parent!=null && u.CompareElements(parent,pane)!=0;
        }
        static bool DirectChild(IUIAutomationElement pane,IUIAutomationElement child) {
            if(child.CurrentIsControlElement==0 || child.CurrentIsPassword!=0)return false;
            var parent=Page.Client.RawViewWalker.GetParentElement(child);
            return parent!=null && Page.Client.CompareElements(pane,parent)!=0;
        }
        static bool OwnsScroll(IUIAutomationElement child) {
            var nested=child.GetCurrentPattern(10004) as IUIAutomationScrollPattern;
            return nested!=null && nested.CurrentVerticallyScrollable!=0;
        }
        static bool GridRow(IUIAutomationElement pane,IUIAutomationElement child,out int row,out int column) {
            row=column=-1;
            var item=child.GetCurrentPattern(10007) as IUIAutomationGridItemPattern;
            if(item==null)return false;
            var owner=item.CurrentContainingGrid;
            bool belongs=owner!=null && Page.Client.CompareElements(pane,owner)!=0;
            row=item.CurrentRow;column=item.CurrentColumn;
            return ScrollMeasurement.Eligible(1,child.CurrentIsContentElement!=0,belongs,row,column);
        }
        bool ReadTrack(IUIAutomationElement pane,out IUIAutomationElement selected,out ScrollTrack measured,
                       out IUIAutomationElement across,out ScrollTrack acrossShape) {
            selected=across=null;measured=acrossShape=new ScrollTrack();
            var u=Page.Client;
            var bars=pane.FindAll(TreeScope.TreeScope_Children,u.CreatePropertyCondition(30003,50014));
            if(bars==null || bars.Length>96)return false;
            for(int i=0;i<bars.Length;i++) {
                var bar=bars.GetElement(i);
                if(bar==null || bar.CurrentControlType!=50014)return false;
                if(bar.CurrentIsOffscreen!=0 || bar.CurrentIsControlElement==0)continue;
                if(!DirectChild(pane,bar))return false;
                var box=Bounds(bar);
                var span=new ScrollTrack(box.left,box.top,box.right,box.bottom,(int)bar.CurrentOrientation);
                if(span.Horizontal) {
                    if(across!=null || !span.AcrossInside(left,top,right,bottom))return false;
                    across=bar;acrossShape=span;continue;
                }
                if(selected!=null || !span.VerticalInside(left,top,right,bottom))return false;
                selected=bar;measured=span;
            }
            if(selected!=null && across!=null && measured.Bottom>acrossShape.Top)return false;
            return true;
        }
        bool SameTrack(IUIAutomationElement pane) {
            IUIAutomationElement current,across;ScrollTrack measured,acrossShape;
            if(!ReadTrack(pane,out current,out measured,out across,out acrossShape))return false;
            if((horizontal==null)!=(across==null))return false;
            if(horizontal!=null && (Page.Client.CompareElements(horizontal,across)==0 ||
                !horizontalShape.Same(acrossShape) || !Page.WithinDocument(across,pane,false)))return false;
            if(current==null || track==null)return current==null && track==null;
            return Page.Client.CompareElements(track,current)!=0 && shape.Same(measured) &&
                Page.WithinDocument(current,pane,false);
        }
        internal bool Corroborates(IUIAutomationElement pane,double before,double now) {
            if(anchor==null || anchor.CurrentControlType!=anchorType || !SameParent(pane) ||
                OwnsScroll(anchor) || !Page.WithinDocument(anchor,pane,false))return false;
            int row,column;
            if(anchorRow>=0 && (!GridRow(pane,anchor,out row,out column) ||
                row!=anchorRow || column!=anchorColumn))return false;
            var bounds=Bounds(anchor);
            if(bounds.left!=anchorLeft || bounds.right!=anchorRight)return false;
            return before==now ? bounds.top==anchorTop && bounds.bottom-bounds.top==anchorHeight && anchor.CurrentIsOffscreen==0 :
                ScrollMeasurement.RowMoved(anchorTop,anchorHeight,bounds.top,bounds.bottom,before,now,ViewportHeight,View);
        }
        internal bool Matches(IUIAutomationElement pane,IUIAutomationScrollPattern pattern=null) {
            if(pane==null || right<=left || bottom<=top || !SameTrack(pane))return false;
            return SameViewport(pane,pattern);
        }
        internal bool SameViewport(IUIAutomationElement pane,IUIAutomationScrollPattern pattern) {
            if(pattern==null)pattern=pane.GetCurrentPattern(10004) as IUIAutomationScrollPattern;
            if(pattern==null || !ScrollMeasurement.SameView(View,pattern.CurrentVerticalViewSize))return false;
            var box=Bounds(pane);
            return box.left==left && box.top==top && box.right==right && box.bottom==bottom;
        }
    }
    sealed partial class Page {
        static IUIAutomationElement RefuseTrace(CommandTrace.Attempt trace,CommandTrace.Code why){
            if(trace!=null)trace.Mark(why);return null;
        }
        static bool Vertical(IUIAutomationElement node,int direction,out bool movable) {
            movable=false;
            IUIAutomationScrollPattern p; double pos;
            if(!CurrentScrollPosition(node,out p,out pos))return false;
            movable=ScrollMeasurement.CanMove(pos,direction);
            return true;
        }
        internal static bool CurrentScrollPosition(IUIAutomationElement node,out IUIAutomationScrollPattern pattern,out double position) {
            pattern=null;position=-1;
            if(node==null)return false;
            try {
                if(node.CurrentIsOffscreen!=0 || node.CurrentIsPassword!=0 || node.CurrentIsEnabled==0)return false;
                pattern=node.GetCurrentPattern(10004) as IUIAutomationScrollPattern;
                if(pattern==null || pattern.CurrentVerticallyScrollable==0)return false;
                position=pattern.CurrentVerticalScrollPercent;
                return true;
            }catch(System.Runtime.InteropServices.COMException){return false;}
        }
        // Providers may commit a requested movement after the initial UIA call returns.
        // Poll ONLY the same pinned peer, never retry, switch panes or inject keyboard/wheel input.
        internal const int NativeScrollProofMs=650, BrowserScrollProofMs=2000;
        internal static bool WaitForScrollMovement(IUIAutomationElement pane,double before,int direction,Stopwatch clock,int budget,Func<bool> valid,ScrollGeometry geometry,double? goal,out double after,CommandTrace.Attempt trace=null) {
            after=before;
            if(!ScrollMeasurement.CanMove(before,direction)){if(trace!=null)trace.Mark(CommandTrace.Code.Boundary);return false;}
            bool stillValid=true,progressed=false;
            double previous=before;
            while((stillValid=valid()) && clock.ElapsedMilliseconds<=budget) {
                IUIAutomationScrollPattern pattern; double now;
                if(!CurrentScrollPosition(pane,out pattern,out now) || !ScrollMeasurement.Usable(now) || !geometry.Matches(pane,pattern) ||
                    clock.ElapsedMilliseconds>budget || !valid()){if(trace!=null)trace.Mark(CommandTrace.Code.EffectUnverified);return false;}
                // For a native provider, the first frame can arrive during the
                // layout traversal itself. Only resample a stationary proposal.
                // Final document and independent row proof are still mandatory.
                if(budget==NativeScrollProofMs && !progressed && now==before) {
                    now=pattern.CurrentVerticalScrollPercent;
                    if(!ScrollMeasurement.Usable(now) || clock.ElapsedMilliseconds>budget || !valid()){
                        if(trace!=null)trace.Mark(CommandTrace.Code.EffectUnverified);return false;
                    }
                }
                // A reversal during a measured move invalidates this attempt
                // even if the pane later settles at the requested position.
                if(ScrollMeasurement.Progressed(previous,now,-direction)){
                    if(trace!=null)trace.Mark(CommandTrace.Code.OppositeEffect);
                    return false;
                }
                previous=now;
                bool forward=ScrollMeasurement.Progressed(before,now,direction);
                progressed|=forward;
                if(forward && (!goal.HasValue || ScrollMeasurement.Reached(before,now,direction,goal.Value))){
                    after=now;bool okay=valid();if(!okay && trace!=null)trace.Mark(CommandTrace.Code.EffectUnverified);return okay;
                }
                Thread.Sleep(budget==BrowserScrollProofMs ? 40 : 16);
            }
            if(trace!=null)trace.Mark(stillValid&&!progressed?CommandTrace.Code.NoEffectWithinBudget:CommandTrace.Code.EffectUnverified);
            return false;
        }
        // Continue READ-ONLY sampling after the first corroborated movement
        // until the same original proof deadline for a possible follow-up. A focus,
        // input, document or direction change invalidates this continuation ticket.
        internal static double? ObserveScrollContinuation(IUIAutomationElement pane,ScrollGeometry geometry,double before,double initial,int direction,Stopwatch clock,int budget,Func<bool> valid,double? goal) {
            if(!ScrollMeasurement.Usable(initial))return null;
            double last=initial;
            while(clock.ElapsedMilliseconds<budget) {
                if(!valid())return null;
                int remaining=(int)(budget-clock.ElapsedMilliseconds);
                if(remaining<=0)break;
                Thread.Sleep(Math.Min(budget==BrowserScrollProofMs ? 40 : 16,remaining));
                if(clock.ElapsedMilliseconds>=budget)break;
                if(!valid())return null;
                IUIAutomationScrollPattern pattern; double now;
                if(!CurrentScrollPosition(pane,out pattern,out now) || !ScrollMeasurement.Usable(now))return null;
                long observed=clock.ElapsedMilliseconds;
                // An unchanged native sample is not a new movement. Expensive
                // track enumeration here can hide the next frame completely.
                // Recheck the viewport while waiting. Every changed position
                // and the final ticket still require full track and row proof.
                if(budget==NativeScrollProofMs && now==last) {
                    if(!geometry.SameViewport(pane,pattern))return null;
                    continue;
                }
                if(!geometry.Matches(pane,pattern))return null;
                if(clock.ElapsedMilliseconds>budget) {
                    if(budget!=NativeScrollProofMs)break;
                    // The track traversal can straddle the deadline. The
                    // continuation still needs independent row, document,
                    // focus and input checks before a repeat can be claimed.
                    if(!valid() || !ScrollMeasurement.RetainNativePosition(before,last,now,
                        pattern.CurrentVerticalScrollPercent,direction,goal,observed))return null;
                    last=now;break;
                }
                if(ScrollMeasurement.Progressed(last,now,-direction) || (goal.HasValue && !ScrollMeasurement.Reached(before,now,direction,goal.Value)))return null;
                last=now;
                // A native layout traversal can span the provider's next
                // frame. Read the same pattern once more while still in
                // budget. Never use a late sample or a rebound as a ticket.
                if(budget==NativeScrollProofMs && clock.ElapsedMilliseconds<budget) {
                    if(!valid())return null;
                    double latest=pattern.CurrentVerticalScrollPercent;
                    if(clock.ElapsedMilliseconds>budget)break;
                    if(!ScrollMeasurement.Confirmed(before,last,latest,direction,goal))return null;
                    last=latest;
                }
            }
            return valid() ? (double?)last : null;
        }
        internal static bool WithinDocument(IUIAutomationElement n,IUIAutomationElement root,bool allowEdit=true) {
            for(int i=0;i<48&&n!=null;i++) {
                if(n.CurrentIsPassword!=0 || (!allowEdit && n.CurrentControlType==EditType))return false;
                if(Client.CompareElements(n,root)!=0)return true;
                if(n.CurrentControlType==DocumentType)return false;
                n=Client.RawViewWalker.GetParentElement(n);
            }return false;
        }
        // A desktop-global UIA focus can be stale for the verified active owner.
        // Focus inside that document remains the normal semantic anchor. Chrome's
        // separate native toolbar can also expose a focused renderer Group; it is
        // never a page pane, and only ONE visible page scroll owner may substitute.
        static bool InOwnerWindow(IUIAutomationElement node,IUIAutomationElement window,out bool resolved) {
            resolved=false;
            for(int i=0;i<64&&node!=null;i++) {
                if(Client.CompareElements(node,window)!=0){resolved=true;return true;}
                node=Client.RawViewWalker.GetParentElement(node);
            }
            resolved=node==null;return false;
        }
        static bool ToolbarFocus(IUIAutomationElement node,IUIAutomationElement window) {
            bool toolbar=false;
            for(int i=0;i<64&&node!=null;i++) {
                int kind=node.CurrentControlType;
                // No password/editing controls, alternate page documents or
                // unresolved widget ancestry are treated as browser chrome.
                if(node.CurrentIsPassword!=0 || kind==EditType || kind==DocumentType)return false;
                if(kind==50021)toolbar=true; // UIA ToolBar control, not page/site names
                if(Client.CompareElements(node,window)!=0)return toolbar;
                node=Client.RawViewWalker.GetParentElement(node);
            }
            return false;
        }
        static IUIAutomationElement UniqueDocumentPane(IUIAutomationElement document,int direction,CommandTrace.Attempt trace) {
            int count=0;IUIAutomationElement chosen=null;bool can;
            bool rootPattern=Vertical(document,direction,out can);
            if(rootPattern || true.Equals(document.GetCurrentPropertyValue(30058))){
                count++;
                if(rootPattern && can && WithinDocument(document,document,false))chosen=document;
            }
            var found=document.FindAll(Descendants,queries.Value.Scrollable);
            if(found.Length>32)return RefuseTrace(trace,CommandTrace.Code.AmbiguousPane);
            for(int i=0;i<found.Length;i++){
                var node=found.GetElement(i);bool resolved;
                if(Client.CompareElements(node,document)!=0)continue;
                if(!InOwnerWindow(node,document,out resolved))return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
                // Even an unsupported, nested-document, protected or edge pane
                // contributes to ambiguity; never silently discard it and choose another.
                if(++count>1)return RefuseTrace(trace,CommandTrace.Code.AmbiguousPane);
                if(WithinDocument(node,document,false) && Vertical(node,direction,out can) && can)chosen=node;
            }
            return count==1 && chosen!=null ? chosen : RefuseTrace(trace,CommandTrace.Code.NoScrollablePane);
        }
        internal static bool ElementContains(IUIAutomationElement element,System.Drawing.Point point) {
            var r=element.CurrentBoundingRectangle;
            return point.X>=r.left && point.X<r.right && point.Y>=r.top && point.Y<r.bottom;
        }
        // The already-pinned page may expose several independent scroll regions.
        // A real pointer hit resolves just its nearest visible scroll ancestor,
        // rather than requiring an unrelated keyboard focus or page-wide uniqueness.
        // A hit in an edit, embedded document, or at the selected pane's boundary
        // never spills into another pane.
        internal static IUIAutomationElement PointerScrollPane(IWindowScope owner,IUIAutomationElement document,
            IUIAutomationElement hit,System.Drawing.Point point,int direction,CommandTrace.Attempt trace=null) {
            if(owner==null || !owner.Active || document==null || hit==null ||
               (direction!=1&&direction!=-1) || !WithinDocument(hit,document,false) ||
               hit.CurrentIsOffscreen!=0 || hit.CurrentIsEnabled==0 || !ElementContains(hit,point))return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
            // Preserve the protected page-edit guard even if the pointer is elsewhere.
            var focused=document.FindAll(TreeScope.TreeScope_Subtree,Is(30008,true));
            if(focused.Length>16)return RefuseTrace(trace,CommandTrace.Code.AmbiguousPane);
            for(int i=0;i<focused.Length;i++){
                var node=focused.GetElement(i);
                if(node.CurrentHasKeyboardFocus==0 || !WithinDocument(node,document,false))return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
            }
            bool can;
            var n=hit;
            for(int depth=0;n!=null && depth<48;depth++){
                if(Vertical(n,direction,out can)) {
                    if(!can || !ElementContains(n,point) || !owner.Active)return RefuseTrace(trace,!can?CommandTrace.Code.Boundary:CommandTrace.Code.PointerChanged);
                    // An imprecise provider may report the whole pane as its hit.
                    // Never choose that outer pane if a more specific visible
                    // scrollable child also covers the point but was not hit.
                    if(Client.CompareElements(n,hit)!=0){
                        var children=n.FindAll(Descendants,queries.Value.Scrollable);
                        if(children.Length>64)return RefuseTrace(trace,CommandTrace.Code.AmbiguousPane);
                        for(int i=0;i<children.Length;i++)
                            if(ElementContains(children.GetElement(i),point))return RefuseTrace(trace,CommandTrace.Code.AmbiguousPane);
                    }
                    return n;
                }
                if(Client.CompareElements(n,document)!=0)break;
                n=Client.RawViewWalker.GetParentElement(n);
            }
            return RefuseTrace(trace,CommandTrace.Code.NoScrollablePane);
        }
        internal static IUIAutomationElement OwnerScrollAnchor(IWindowScope owner,IUIAutomationElement document,int direction,CommandTrace.Attempt trace=null) {
            try {
                if(owner==null || document==null || !owner.Active || (direction!=1&&direction!=-1))return RefuseTrace(trace,CommandTrace.Code.ScopeFailed);
                var u=Client;var window=u.ElementFromHandle(owner.Hwnd);
                bool resolved,chromeFocus=false;
                if(window==null || !InOwnerWindow(document,window,out resolved))return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
                IUIAutomationElement global;
                try { global=u.GetFocusedElement(); }
                catch(System.Runtime.InteropServices.COMException){global=null;}
                if(global!=null) {
                    if(WithinDocument(global,document)){
                        return global.CurrentHasKeyboardFocus!=0 && owner.Active ? global : RefuseTrace(trace,CommandTrace.Code.FocusMissing);
                    }
                    if(InOwnerWindow(global,window,out resolved)){
                        if(u.CompareElements(global,window)==0){
                            if(!owner.Browser || !ToolbarFocus(global,window))return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
                            chromeFocus=true;
                        }
                    }else if(!resolved)return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
                }
                var candidates=window.FindAll(TreeScope.TreeScope_Subtree,Is(30008,true));
                if(candidates.Length==0 || candidates.Length>16 || !owner.Active)return RefuseTrace(trace,candidates.Length>16?CommandTrace.Code.AmbiguousPane:CommandTrace.Code.FocusMissing);
                IUIAutomationElement own=null;
                for(int i=0;i<candidates.Length;i++){
                    var candidate=candidates.GetElement(i);
                    if(candidate.CurrentHasKeyboardFocus==0)return RefuseTrace(trace,CommandTrace.Code.FocusMissing);
                    if(u.CompareElements(candidate,window)!=0)continue; // exact window-root focus proxy
                    if(!WithinDocument(candidate,document)){
                        if(!owner.Browser || !ToolbarFocus(candidate,window))return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
                        chromeFocus=true;continue;
                    }
                    if(!WithinDocument(candidate,document,false) || candidate.CurrentIsOffscreen!=0 ||
                        candidate.CurrentIsEnabled==0)return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
                    if(own==null){own=candidate;continue;}
                    // Multiple page focus claims are legal only as one ancestor chain.
                    if(InOwnerWindow(candidate,own,out resolved)){own=candidate;continue;}
                    if(!resolved || !InOwnerWindow(own,candidate,out resolved))return RefuseTrace(trace,CommandTrace.Code.AmbiguousPane);
                }
                if(!owner.Active)return RefuseTrace(trace,CommandTrace.Code.TargetChanged);
                // The request is an explicit scroll of the pinned browser page,
                // not a toolbar action. A separate toolbar focus cannot choose
                // among nested page panes. Refuse unless document scrolling is unique.
                return chromeFocus ? UniqueDocumentPane(document,direction,trace) : own ?? RefuseTrace(trace,CommandTrace.Code.FocusMissing);
            }catch(Exception){return RefuseTrace(trace,CommandTrace.Code.ProviderFault);}
        }
        internal static IUIAutomationElement ActiveScrollPane(IUIAutomationElement root,int direction) {
            return ActiveScrollPane(root,direction,Client.GetFocusedElement());
        }
        // The explicit focus overload lets private WPF fixtures exercise their
        // own synthetic pane without ever asking for the user's focused element.
        internal static IUIAutomationElement ActiveScrollPane(IUIAutomationElement root,int direction,IUIAutomationElement focus,CommandTrace.Attempt trace=null,Action boundary=null) {
            if(root==null || (direction!=-1&&direction!=1))return RefuseTrace(trace,CommandTrace.Code.ScopeFailed);
            if(focus==null)return RefuseTrace(trace,CommandTrace.Code.FocusMissing);
            if(!WithinDocument(focus,root))return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
            var ordered=new List<IUIAutomationElement>();var n=focus;
            for(int i=0;i<48&&n!=null;i++){
                if(n.CurrentIsPassword!=0 || n.CurrentControlType==EditType)return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
                ordered.Add(n);if(Client.CompareElements(n,root)!=0)break;
                n=Client.RawViewWalker.GetParentElement(n);
            }
            if(ordered.Count==0||Client.CompareElements(ordered[ordered.Count-1],root)==0)return RefuseTrace(trace,CommandTrace.Code.ProtectedOrForeignFocus);
            bool can;
            foreach(var node in ordered) {
                IUIAutomationScrollPattern pattern;double position;
                if(!CurrentScrollPosition(node,out pattern,out position))continue;
                if(ScrollMeasurement.CanMove(position,direction))return node;
                // Only the focused pane can attest its own boundary. This is
                // status information, never a successful or repeatable move.
                if(boundary!=null && position==(direction<0?0:100))boundary();
                return RefuseTrace(trace,CommandTrace.Code.Boundary);
            }
            // Without a focused scrollable ancestor, only a single visible pane on
            // this exact document is unambiguous. An embedded document is not this one.
            var hits=root.FindAll(Descendants,queries.Value.Scrollable);
            if(hits.Length>32)return RefuseTrace(trace,CommandTrace.Code.AmbiguousPane);
            var rows=new List<IUIAutomationElement>();var indices=new List<int>();int total=0;
            for(int i=0;i<hits.Length;i++){
                var node=hits.GetElement(i);if(!WithinDocument(node,root)||!Vertical(node,direction,out can))continue;
                total++;
                // A protected editable scroll surface still contributes to ambiguity.
                // Never hide it from the count and thereby select a different pane.
                if(can && WithinDocument(node,root,false)){indices.Add(rows.Count);rows.Add(node);}
            }
            // Do not silently pick the other pane when the intended one is at its edge.
            if(total!=1)return RefuseTrace(trace,total>1?CommandTrace.Code.AmbiguousPane:CommandTrace.Code.NoScrollablePane);
            int selected=ScrollChoice.Select(-1,-1,indices.ToArray(),true,false);
            return selected<0?RefuseTrace(trace,CommandTrace.Code.Boundary):rows[selected];
        }
    }
}
