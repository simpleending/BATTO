using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using NativeUI;
using Page = Batto.Page;
using Batto;

internal static class SyntheticScrollScopeVerify {
    static int total;
    static void Assert(bool condition,string label) {
        if(!condition) throw new InvalidOperationException(label);
        total++; Console.WriteLine("PASS " + label);
    }
    sealed class Scope : IWindowScope {
        public IntPtr Hwnd { get; set; }
        public int Pid {get {return 0;}} // never route through a real browser pipe
        public string App {get {return "synthetic-scroll-fixture";}}
        public bool Active {get;set;}
        public bool Browser {get {return false;}}
        public bool Self {get {return false;}}
        public bool Focused(IUIAutomationElement root,IUIAutomationElement node) {return false;}
    }
    sealed class DelayedViewer : ScrollViewer {
        internal int Requests, SetRequests;
        internal volatile bool ReflowOnly,DelaySet;
        internal volatile int SecondDelay=320;
        internal double LayoutPercent=-1;
#if SCROLL_REVERSAL
        internal bool CrossGoal;
        internal double Pending=-1,Witness=-1;
#endif
        internal int CompletedPages;
        // Times relative to entry into the synthetic provider. No input or
        // target contents are collected, only the two scheduled frame times.
        internal volatile int FirstTickMs=-1,SecondTickMs=-1;
        protected override AutomationPeer OnCreateAutomationPeer() { return new DelayedPeer(this); }
        sealed class DelayedPeer : ScrollViewerAutomationPeer, IScrollProvider {
            readonly DelayedViewer viewer;
            internal DelayedPeer(DelayedViewer v):base(v) { viewer=v; }
            public override object GetPattern(PatternInterface p) {
                return p==PatternInterface.Scroll ? this : base.GetPattern(p);
            }
            bool IScrollProvider.HorizontallyScrollable {get{return false;}}
            bool IScrollProvider.VerticallyScrollable {get{return viewer.ScrollableHeight>0;}}
            double IScrollProvider.HorizontalScrollPercent {get{return -1;}}
            double IScrollProvider.HorizontalViewSize {get{return 100;}}
            double IScrollProvider.VerticalScrollPercent {get{
#if SCROLL_REVERSAL
                if(viewer.Pending>=0){
                    viewer.Witness=viewer.VerticalOffset;
                    return 100*viewer.Witness/viewer.ScrollableHeight;
                }
#endif
                return viewer.LayoutPercent>=0 ? viewer.LayoutPercent : viewer.ScrollableHeight==0?-1:100*viewer.VerticalOffset/viewer.ScrollableHeight;
            }}
            double IScrollProvider.VerticalViewSize {get{return viewer.ExtentHeight==0?100:100*viewer.ViewportHeight/viewer.ExtentHeight;}}
            void IScrollProvider.Scroll(System.Windows.Automation.ScrollAmount h,System.Windows.Automation.ScrollAmount v) {
                System.Threading.Interlocked.Increment(ref viewer.Requests);
                if(viewer.ReflowOnly){
                    var stack=(StackPanel)viewer.Content;
                    stack.Children.RemoveAt(stack.Children.Count-1);
                    viewer.UpdateLayout();
                    return;
                }
                var invoked=Stopwatch.StartNew();
                var timer=new DispatcherTimer(DispatcherPriority.Normal,viewer.Dispatcher);
                timer.Interval=TimeSpan.FromMilliseconds(260);
                timer.Tick+=(s,e)=>{
                    timer.Stop();
                    viewer.FirstTickMs=(int)invoked.ElapsedMilliseconds;
                    if(v==System.Windows.Automation.ScrollAmount.LargeIncrement ||
                        v==System.Windows.Automation.ScrollAmount.LargeDecrement) {
                        // A real provider may expose a partial offset before delayed
                        // animation settles. One request deliberately produces two stages.
                        if(v==System.Windows.Automation.ScrollAmount.LargeIncrement)viewer.LineDown();else viewer.LineUp();
                        var stage=new DispatcherTimer(DispatcherPriority.Normal,viewer.Dispatcher);
                        stage.Interval=TimeSpan.FromMilliseconds(viewer.SecondDelay);
                        stage.Tick+=(a,b)=>{stage.Stop();viewer.SecondTickMs=(int)invoked.ElapsedMilliseconds;
                        if(v==System.Windows.Automation.ScrollAmount.LargeIncrement)viewer.PageDown();else viewer.PageUp();
                        viewer.UpdateLayout();System.Threading.Interlocked.Increment(ref viewer.CompletedPages);};
                        stage.Start();
                    }
                    else if(v==System.Windows.Automation.ScrollAmount.SmallIncrement)viewer.LineDown();
                    else if(v==System.Windows.Automation.ScrollAmount.SmallDecrement)viewer.LineUp();
                };
                timer.Start();
            }
            void IScrollProvider.SetScrollPercent(double h,double v) {
                System.Threading.Interlocked.Increment(ref viewer.SetRequests);
#if SCROLL_REVERSAL
                if(viewer.CrossGoal) {
                    viewer.Pending=viewer.ScrollableHeight*v/100;
                    // WPF reads its own percentage during layout. Keep the
                    // intermediate position visible to actual UIA observers.
                    viewer.ScrollToVerticalOffset(viewer.Pending+Math.Sign(viewer.Pending-viewer.VerticalOffset)*24);
                    viewer.UpdateLayout();
                    var settle=new DispatcherTimer(DispatcherPriority.Normal,viewer.Dispatcher);
                    settle.Interval=TimeSpan.FromMilliseconds(200);
                    settle.Tick+=(s,e)=>{
                        settle.Stop();
                        double end=viewer.Pending;viewer.Pending=-1;
                        viewer.ScrollToVerticalOffset(end);viewer.UpdateLayout();
                    };
                    settle.Start();
                    return;
                }
#endif
                if(viewer.LayoutPercent>=0){viewer.LayoutPercent=v;return;}
                if(viewer.DelaySet){
                    var delay=new DispatcherTimer(DispatcherPriority.Normal,viewer.Dispatcher);
                    delay.Interval=TimeSpan.FromMilliseconds(260);
                    delay.Tick+=(s,e)=>{delay.Stop();viewer.ScrollToVerticalOffset(viewer.ScrollableHeight*v/100);};
                    delay.Start();return;
                }
                // Adversarial endpoint: partial 60% progress must not verify a bottom request.
                viewer.ScrollToVerticalOffset(viewer.ScrollableHeight*(v>=99.8?.6:v/100));
            }
        }
    }
    static ScrollViewer Pane(string id,bool delayed) {
        var content=new StackPanel();
        for(int i=0;i<75;i++){
            var b=new Button{Content="Fictional row "+i,Height=26};
            AutomationProperties.SetAutomationId(b,id+"Row"+i);content.Children.Add(b);
        }
        ScrollViewer pane=delayed ? (ScrollViewer)new DelayedViewer() : new ScrollViewer();
        pane.Height=144;pane.Width=178;pane.Content=content;
        if(!delayed){
            pane.BorderThickness=new Thickness(4);
            pane.HorizontalScrollBarVisibility=ScrollBarVisibility.Visible;
        }
        pane.VerticalScrollBarVisibility=ScrollBarVisibility.Visible;
        AutomationProperties.SetAutomationId(pane,id);return pane;
    }
    // A replacement peer or a second topology mutation is inconclusive for an X-only probe.
    static IUIAutomationElement SoleVertical(IUIAutomationElement pane) {
        var bars=pane.FindAll(NativeUI.TreeScope.TreeScope_Children,Page.Client.CreatePropertyCondition(30003,50014));
        IUIAutomationElement found=null;
        for(int i=0;i<bars.Length;i++){
            var bar=bars.GetElement(i);
            if(bar.CurrentIsOffscreen!=0 || bar.CurrentIsControlElement==0)continue;
            var bounds=bar.CurrentBoundingRectangle;
            Assert(found==null && bounds.bottom-bounds.top>bounds.right-bounds.left,
                "X-only probe needs exactly one visible vertical bar and no horizontal bar");
            found=bar;
        }
        Assert(found!=null,"visible vertical bar before and after flip");
        return found;
    }
    static bool SameRuntime(int[] before,int[] after) {
        if(before==null || after==null || before.Length==0 || before.Length!=after.Length)return false;
        for(int i=0;i<before.Length;i++)if(before[i]!=after[i])return false;
        return true;
    }
    static IUIAutomationElement Find(IUIAutomationElement root,string id) {
        return root.FindFirst(NativeUI.TreeScope.TreeScope_Descendants,Page.Client.CreatePropertyCondition(30011,id));
    }
    static double Pos(IUIAutomationElement pane) {
        return ((IUIAutomationScrollPattern)pane.GetCurrentPattern(10004)).CurrentVerticalScrollPercent;
    }
    static readonly bool TimingOnly=
#if SCROLL_TIMING
        true;
#else
        false;
#endif
    // Same provider and input, but only the first animation settles in time.
    // The second moves after the observer deadline and cannot authorize reuse.
    static void FollowTiming(Scope scope,ScrollViewer left,DelayedViewer right,IUIAutomationElement focus) {
        Func<ScrollViewer,double> y=v=>v.Dispatcher.Invoke(new Func<double>(()=>v.VerticalOffset));
        double peer=y(left);
        foreach(int secondDelay in new[]{320,650}) {
            bool inTime=secondDelay==320;
            int completed=right.CompletedPages,requests=right.Requests;
            right.SecondDelay=secondDelay;
            double start=y(right);
            using(var first=new Target(scope))using(var follow=new Target(scope)){
                Assert(first.Pin(),"timing target pinned");
                var original=new CommandTrace();original.Start();first.TraceAttempt=original.Begin(CommandTrace.Input.Typed);
                var watch=Stopwatch.StartNew();
                bool verified=first.ScrollWithFocus(2,null,()=>focus);
                long returned=watch.ElapsedMilliseconds;
                // Sample before writing the trace or querying the other pane.
                double firstPos=y(right);
                Console.WriteLine("first return={0}ms read={1}ms position={2}",returned,watch.ElapsedMilliseconds,firstPos);
                string firstReport=original.Snapshot(1);
                Console.WriteLine(firstReport);
                Assert(verified && firstReport.Contains("dispatch=1 observed") && firstReport.Contains("ms EffectVerified"),
                    "first movement verified on the delayed pane");
                Assert(firstPos>start && y(left)==peer && right.Requests==requests+1,"one request on the intended pane");
                Assert(System.Threading.SpinWait.SpinUntil(()=>right.CompletedPages==completed+1,2000),
                    "provider finished animation");
                double settled=y(right);
                Console.WriteLine("delay={0}ms first={1}ms final={2}ms y={3}->{4}->{5}",
                    secondDelay,right.FirstTickMs,right.SecondTickMs,start,firstPos,settled);
                Assert(settled>firstPos && (inTime?right.SecondTickMs<=650:right.SecondTickMs>800),
                    "independent second movement on the intended side of the deadline");
                Assert(follow.Pin(),"same pane pinned for timed repeat");
                var trace=new CommandTrace();trace.Start();follow.TraceAttempt=trace.Begin(CommandTrace.Input.Typed);
                bool result=follow.ScrollWithFocus(2,first,()=>focus);
                string repeatReport=trace.Snapshot(1);
                Console.WriteLine(repeatReport);
                Assert(result==inTime && repeatReport.Contains(inTime?"dispatch=1 observed":"dispatch=0 observed") &&
                    repeatReport.Contains("ms EffectVerified")==inTime && right.Requests==requests+(inTime?2:1) && y(left)==peer,
                    "only an in-budget movement allows another request");
                if(inTime) {
                    Assert(System.Threading.SpinWait.SpinUntil(()=>right.CompletedPages==completed+2,2000)
                        && y(right)>settled,"repeat moved the same pane again");
                } else {
                    Assert(y(right)==settled && repeatReport.Contains("ms PreviousScrollMismatch"),
                        "late animation gave no repeat and no dispatch");
                }
            }
        }
    }
    static readonly bool EndpointsOnly=
#if SCROLL_ENDPOINTS
        true;
#else
        false;
#endif
    // A peer far outside the visible area can be measured in a different
    // coordinate space on mixed-DPI desktops. Read actual WPF layout separately.
    static void Endpoints(Scope scope,ScrollViewer left,ScrollViewer right,IUIAutomationElement focus) {
        Func<ScrollViewer,double[]> layout=v=>v.Dispatcher.Invoke(new Func<double[]>(
            ()=>new[]{v.VerticalOffset,v.ViewportHeight,v.ScrollableHeight}));
        var initial=layout(left);
        Assert(initial[0]==0 && initial[2]>initial[1]*10,"long native pane starts at top");
        foreach(bool bottom in new[]{true,true,false,false,true,false}) {
            using(var target=new Target(scope)){
                var trace=new CommandTrace();trace.Start();
                target.TraceAttempt=trace.Begin(CommandTrace.Input.Typed);
                var prior=layout(left);var other=layout(right);
                double goal=bottom?prior[2]:0;
                bool move=prior[0]!=goal;
                string command=bottom?"scroll to bottom":"scroll to top";
                Assert(target.Pin(),"native endpoint target pinned");
                bool result=target.MovePaneWithFocus(command,null,()=>focus);
                var current=layout(left);string report=trace.Snapshot(1);
                Console.WriteLine("{0} y={1}->{2} span={3} verified={4}",command,prior[0],current[0],current[2],result);
                Assert(current[0]==goal && current[1]==prior[1] && current[2]==prior[2] &&
                    layout(right)[0]==other[0],"actual endpoint and peer layout");
                Assert(result==move && target.VerifiedScrollDirection==(move?(bottom?1:-1):0) &&
                    report.Contains(move?"dispatch=1 observed":"dispatch=0 observed") &&
                    report.Contains("ms EffectVerified")==move && !report.Contains("intermediate stages truncated"),
                    "one verified request or a stationary refusal");
            }
        }
    }
#if SCROLL_REVERSAL
    static void Reversals(Scope scope,ScrollViewer left,DelayedViewer right,IUIAutomationElement pane) {
        Func<ScrollViewer,double> offset=v=>v.Dispatcher.Invoke(new Func<double>(()=>v.VerticalOffset));
        int failed=0;
        foreach(bool reverse in new[]{false,true})
        foreach(int sign in new[]{1,-1}) {
            right.Dispatcher.Invoke(new Action(()=>{
                right.ScrollToVerticalOffset(260);
                right.UpdateLayout();
                right.CrossGoal=reverse;right.Witness=-1;
            }));
            double before=offset(right),other=offset(left);
            double span=right.Dispatcher.Invoke(new Func<double>(()=>right.ViewportHeight));
            int count=right.SetRequests;
            using(var t=new Target(scope)){
                var trace=new CommandTrace();trace.Start();
                t.TraceAttempt=trace.Begin(CommandTrace.Input.Typed);
                Assert(before==260 && t.Pin(),"stationary pane pinned");
                bool ok=t.MovePaneWithFocus(sign>0?"scroll down half a page":"scroll up half a page",null,()=>pane);
                if(!System.Threading.SpinWait.SpinUntil(()=>right.Dispatcher.Invoke(new Func<bool>(()=>right.Pending<0)),1500))
                    throw new TimeoutException("Reversal did not settle");
                double after=offset(right),goal=before+sign*span/2;
                string log=trace.Snapshot(1);
                int sent=right.SetRequests-count;
                bool verified=log.Contains("ms EffectVerified");
                bool opposite=log.Contains("ms OppositeEffect");
                Console.WriteLine("Direction={0} reverse={1} start={2} intermediate={3} end={4} goal={5} sent={6} result={7} marker={8} opposite={9}",
                    sign,reverse,before,right.Witness,after,goal,sent,ok,verified,opposite);
                Assert(sent==1 && right.Requests==0 && offset(left)==other && Math.Abs(after-goal)<=1 &&
                    (!reverse || (right.Witness-goal)*sign>=12),"one real request, same peer and measured final position");
                if(ok==reverse || ok!=verified || opposite!=reverse || t.VerifiedScrollDirection!=(reverse?0:sign))failed++;
            }
        }
        Assert(failed==0,"reversed trajectories cannot verify, failures "+failed);
    }
#endif
    [STAThread] static int Main() {
        if(Win.GetForegroundWindow()!=IntPtr.Zero){Console.Error.WriteLine("An empty private fixture desktop is required.");return 4;}
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var content=new StackPanel();
        var host=new StackPanel{Orientation=Orientation.Horizontal};
        var left=Pane("ScrollLeft",false);var right=Pane("ScrollRight",true);
        AutomationProperties.SetName(left,"support");AutomationProperties.SetName(right,"updates");
        host.Children.Add(left);host.Children.Add(right);content.Children.Add(host);
        var outside=new Button{Content="Outside both panes",Height=32};
        AutomationProperties.SetAutomationId(outside,"FixtureOutside");content.Children.Add(outside);
        var password=new PasswordBox{Height=22};
        AutomationProperties.SetAutomationId(password,"FixtureSecret");content.Children.Add(password);
        var window=new Window{Title="Fictional private scroll witness",Width=445,Height=295,Content=content,ShowInTaskbar=false};
        app.Dispatcher.BeginInvoke(new Action(async ()=>{
            try{
                window.Show(); Console.WriteLine("Private fixture shown."); var scope=new Scope{Hwnd=new WindowInteropHelper(window).Handle,Active=true};
                await Task.Delay(130);
                await Task.Run(()=>{
                    var u=Page.Client;var root=u.ElementFromHandle(scope.Hwnd);
                    var l=Find(root,"ScrollLeft");var r=Find(root,"ScrollRight");
                    var lf=Find(root,"ScrollLeftRow0");var rf=Find(root,"ScrollRightRow0");
                    var of=Find(root,"FixtureOutside");var pf=Find(root,"FixtureSecret");
                    Assert(l!=null&&r!=null&&lf!=null&&rf!=null&&of!=null&&pf!=null,"real WPF UIA peers for both panes, outside focus and password");
                    var pinned=Page.Read(scope);
                    Assert(pinned!=null&&u.CompareElements(pinned.Document,root)!=0,"multi-pane native window pins exact root");
                    Assert(u.CompareElements(Page.ActiveScrollPane(pinned.Document,1,lf),l)!=0,"focused left identifies exact pane");
                    Assert(u.CompareElements(Page.ActiveScrollPane(pinned.Document,1,rf),r)!=0,"focused right identifies exact pane");
                    Assert(Page.ActiveScrollPane(pinned.Document,1,of)==null,"outside focus cannot guess among peers");
                    Assert(Page.ActiveScrollPane(pinned.Document,1,pf)==null,"password focus is protected");
                    Assert(Page.ActiveScrollPane(pinned.Document,-1,lf)==null,"top boundary cannot spill into peer");
                    Assert(pinned.SameDocument(Page.Read(scope,false)),"cheap scroll recheck retains exact multi-pane root");
#if SCROLL_REVERSAL
                    if(r!=null){Reversals(scope,left,(DelayedViewer)right,r);return;}
#endif
                    if(EndpointsOnly){Endpoints(scope,left,right,lf);return;}
                    if(TimingOnly){FollowTiming(scope,left,(DelayedViewer)right,rf);return;}
                    // A browser-style group is layout, never the motion witness itself.
                    // The independent oracle is WPF's actual content offset.
                    var original=left.Dispatcher.Invoke(new Func<object>(()=>left.Content));
                    Func<double> offset=()=>left.Dispatcher.Invoke(new Func<double>(()=>left.VerticalOffset));
                    left.Dispatcher.Invoke(new Action(()=>{
                        var rows=new StackPanel();
                        for(int i=0;i<30;i++)rows.Children.Add(new TextBlock{Text="Fictional text "+i,Height=24+(i%4)*7});
                        left.Content=new GroupBox{Content=new GroupBox{Content=rows}};
                        left.UpdateLayout();
                    }));
                    foreach(int direction in new[]{2,-2}){
                        using(var nested=new Target(scope)){
                            double prior=offset(),otherPos=Pos(r);
                            Assert(nested.Pin() && nested.ScrollWithFocus(direction,null,()=>l),"nested text scroll "+direction);
                            Assert((offset()-prior)*direction>0 && Pos(r)==otherPos,"nested content moved once in its own pane");
                        }
                    }
                    left.Dispatcher.Invoke(new Action(()=>{
                        left.Content=new GroupBox{Content=new TextBox{Height=920}};left.UpdateLayout();
                    }));
                    using(var locked=new Target(scope)){
                        double prior=offset();
                        Assert(locked.Pin() && !locked.ScrollWithFocus(2,null,()=>l) && offset()==prior,
                            "a group containing only an editor provides no evidence");
                    }
                    left.Dispatcher.Invoke(new Action(()=>{
                        left.Content=original;left.ScrollToTop();left.UpdateLayout();
                    }));
                    lf=Find(root,"ScrollLeftRow0");
                    double l0=Pos(l),r0=Pos(r);
                    using(var t=new Target(scope)){
                        Assert(t.Pin(),"native target pinned");
                        var immediateTrace=new CommandTrace();immediateTrace.Start();
                        t.TraceAttempt=immediateTrace.Begin(CommandTrace.Input.Typed);
                        bool immediate=t.ScrollWithFocus(2,null,()=>lf);
                        if(!immediate)Console.WriteLine(immediateTrace.Snapshot(1));
                        Assert(immediate,"production scrolling proves focused left");
                        Assert(Pos(l)>l0&&Pos(r)==r0,"only left pane moved");
                    }
                    double l1=Pos(l);
                    using(var last=new Target(scope)){
                        Assert(last.Pin(),"delayed pane turn pinned");
                        var trace=new CommandTrace();trace.Start();
                        last.TraceAttempt=trace.Begin(CommandTrace.Input.Typed);
                        var providerTiming=(DelayedViewer)right;
                        var watch=Stopwatch.StartNew();
                        bool verified=last.ScrollWithFocus(2,null,()=>rf);
                        long returned=watch.ElapsedMilliseconds;
                        // Observe the position on return, before logging or
                        // sampling another pane can consume the inter-stage gap.
                        double initialProof=Pos(r);
                        Console.WriteLine("Delayed first observation: return={0}ms read={1}ms firstTick={2}ms secondTick={3}ms position={4}",
                            returned,watch.ElapsedMilliseconds,providerTiming.FirstTickMs,providerTiming.SecondTickMs,initialProof);
                        Console.WriteLine(trace.Snapshot(1));
                        Assert(verified,"production scrolling verifies delayed provider movement");
                        Assert(returned>=200 && initialProof>r0&&Pos(l)==l1,"late movement on pinned right only");
                        Assert(providerTiming.Requests==1&&providerTiming.SetRequests==0,"one UIA request only; no retry");
                        System.Threading.Thread.Sleep(395);
                        double settledProof=Pos(r);
                        Console.WriteLine("Delayed next observation: read={0}ms secondTick={1}ms position={2}",
                            watch.ElapsedMilliseconds,providerTiming.SecondTickMs,settledProof);
                        Assert(settledProof>initialProof&&Pos(l)==l1&&providerTiming.Requests==1,
                            "first action returned before second stage; same provider later settled with no second request");
                        using(var follow=new Target(scope)){
                            Assert(follow.Pin(),"follow-on turn pinned");
                            var little=new Item(Kind.Scroll,"a little more","",""){Step=0};
                            var more=new Item(Kind.Scroll,"more","",""){Step=3};
                            var noPrior=new Item(Kind.Scroll,"a little more","",""){Step=0};
                            Assert(!Voice.BindScrollFollowUp(noPrior,follow,null,1,100) && noPrior.Step==0 && noPrior.ScrollSource==null,"no prior typed/spoken continuation refuses");
                            Assert(!Voice.BindScrollFollowUp(noPrior,follow,last,1,10001) && noPrior.ScrollSource==null,"expired typed/spoken continuation refuses");
                            Assert(Voice.BindScrollFollowUp(little,follow,last,1,100) && little.Step==1 && little.ScrollSource==last,"typed/spoken small follow-up binds exact verified prior");
                            Assert(Voice.BindScrollFollowUp(more,follow,last,1,100) && more.Step==2 && more.ScrollSource==last,"typed/spoken large follow-up binds exact verified prior");
                            var explicitStep=new Item(Kind.Scroll,"scroll down","",""){Step=2};
                            Assert(Voice.BindScrollFollowUp(explicitStep,follow,null,0,100) && explicitStep.Step==2 && explicitStep.ScrollSource==null,"independent explicit scroll remains unbound");
                            double before=Pos(r);
                            Assert(Guided.Parse("repeat that").Verb=="again","repeat-that reaches Guided repeat path");
                            Assert(Voice.RepeatScroll(follow,last,1,10001)==null,"expired repeat refuses");
                            var repeat=Voice.RepeatScroll(follow,last,1,100);
                            Assert(repeat!=null&&repeat.ScrollSource==last&&repeat.Step==2,"repeat-that retains previous owner and large amount");
                            Assert(!follow.ScrollWithFocus(repeat.Step,repeat.ScrollSource,()=>lf),"follow-on refuses different pane");
                            Assert(Pos(r)==before&&Pos(l)==l1,"different pane caused no movement");
                            Assert(follow.ScrollWithFocus(repeat.Step,repeat.ScrollSource,()=>rf),"same-pane follow-on succeeds");
                            Assert(Pos(r)>before&&Pos(l)==l1&&((DelayedViewer)right).Requests==2,"one request and correct pane for verified follow-on");
                        }
                    }
                    // The repeat must preserve the second stage, not just its first line.
                    Assert(System.Threading.SpinWait.SpinUntil(
                        ()=>System.Threading.Volatile.Read(ref ((DelayedViewer)right).CompletedPages)==2,1000),
                        "both large requests completed their second stage");
                    double ra=Pos(r), priorLeft=Pos(l);
                    var lp=l.GetCurrentPattern(10004) as IUIAutomationScrollPattern;
                    double view=lp.CurrentVerticalViewSize;
                    double half=Math.Min(100,priorLeft+50*view/(100-view));
                    using(var t=new Target(scope)){
                        Assert(t.Pin(),"half-page target pinned native root");
                        Assert(t.MovePaneWithFocus("scroll down half a page",null,()=>lf),"half-page selects focused child");
                        Assert(Math.Abs(Pos(l)-half)<=.2&&Pos(r)==ra&&t.VerifiedScrollDirection==1,
                            "half-page down measured half viewport in exact left pane");
                    }
                    using(var t=new Target(scope)){
                        Assert(t.Pin(),"reverse half-page target pinned");
                        Assert(t.MovePaneWithFocus("scroll up half a page",null,()=>lf),"reverse half-page selects same child");
                        Assert(Math.Abs(Pos(l)-priorLeft)<=.25&&Pos(r)==ra&&t.VerifiedScrollDirection==-1,
                            "half-page up returns measured prior offset and reversed direction");
                    }
                    using(var t=new Target(scope)){
                        Assert(t.Pin()&&t.MovePaneWithFocus("scroll to bottom",null,()=>lf),"bottom requires actual endpoint");
                        Assert(Pos(l)>=99.8&&Pos(r)==ra&&t.VerifiedScrollDirection==1,"bottom real proof and direction");
                    }
                    using(var t=new Target(scope)){
                        Assert(t.Pin()&&t.MovePaneWithFocus("scroll to top",null,()=>lf),"top requires actual endpoint");
                        Assert(Pos(l)<=.2&&Pos(r)==ra&&t.VerifiedScrollDirection==-1,"top real proof and direction");
                    }
                    // Independent WPF offsets. The provider percent is deliberately not the oracle.
                    Func<ScrollViewer,double[]> geometry=v=>v.Dispatcher.Invoke(new Func<double[]>(
                        ()=>new[]{v.VerticalOffset,v.ViewportHeight,v.ExtentHeight}));
                    var startLayout=geometry(left);var peerLayout=geometry(right);
                    Assert(startLayout[1]<144*.95,"border and horizontal scrollbar reduce the usable viewport");
                    using(var named=new Target(scope)){
                        Assert(named.Pin()&&named.MovePaneWithFocus("scroll down in support",null,()=>lf),"down in support");
                        var observedLayout=geometry(left);
                        Assert(Math.Abs(observedLayout[0]-startLayout[0]-startLayout[1])<=1 &&
                            observedLayout[2]==startLayout[2] && geometry(right)[0]==peerLayout[0],"actual named pane viewport and untouched peer");
                    }
                    using(var small=new Target(scope))using(var next=new Target(scope)){
                        Assert(small.Pin()&&small.ScrollWithFocus(1,null,()=>lf)&&next.Pin(),"small verified before repeat");
                        var again=Voice.RepeatScroll(next,small,1,100);
                        double here=geometry(left)[0];
                        Assert(again!=null && again.Step==1 && again.ScrollSource==small &&
                            next.ScrollWithFocus(again.Step,again.ScrollSource,()=>lf),"repeat small stays small");
                        double moved=geometry(left)[0]-here;
                        Assert(moved>0 && moved<startLayout[1]*.5 && geometry(right)[0]==peerLayout[0],"actual repeated small movement");
                    }
                    using(var halfFirst=new Target(scope))using(var halfNext=new Target(scope)){
                        Assert(halfFirst.Pin()&&halfFirst.MovePaneWithFocus("scroll down half a page",null,()=>lf)&&halfNext.Pin(),"half verified before repeat");
                        var again=new Item(Kind.Scroll,"again","",""){Step=3,RepeatAmount=true};
                        double here=geometry(left)[0];
                        Assert(Voice.BindScrollFollowUp(again,halfNext,halfFirst,1,100) &&
                            halfNext.ScrollWithFocus(again.Step,again.ScrollSource,()=>lf) &&
                            Math.Abs(geometry(left)[0]-here-startLayout[1]*.5)<=1,"half-page repeat actually moves half viewport");
                    }
                    using(var priorHalf=new Target(scope))using(var fullPage=new Target(scope)){
                        Assert(priorHalf.Pin()&&priorHalf.MovePaneWithFocus("scroll down half a page",null,()=>lf)&&fullPage.Pin(),"half before explicit page");
                        var onePage=new Item(Kind.Scroll,"one more page","",""){Step=3,ExplicitPage=true};
                        double startPage=geometry(left)[0];
                        Assert(Voice.BindScrollFollowUp(onePage,fullPage,priorHalf,1,100) &&
                            fullPage.ScrollWithFocus(onePage.Step,onePage.ScrollSource,()=>lf,onePage.ExplicitPage) &&
                            Math.Abs(geometry(left)[0]-startPage-startLayout[1])<=1,"one more page overrides half by a measured viewport");
                    }
                    double la=Pos(l),rightBeforeClamp=Pos(r);
                    using(var t=new Target(scope)){
                        Assert(t.Pin(),"truncated endpoint target pinned");
                        Assert(!t.MovePaneWithFocus("scroll to bottom",null,()=>rf),"partial progress does not verify requested bottom");
                        Assert(Pos(r)>rightBeforeClamp&&Pos(r)<99.8&&Pos(l)==la&&((DelayedViewer)right).SetRequests==1,
                            "unverified partial endpoint did not retry or affect peer");
                    }
                    ra=Pos(r);
                    using(var t=new Target(scope)){
                        Assert(t.Pin(),"new stale focus test target bound");
                        int visits=0;
                        Assert(!t.ScrollWithFocus(2,null,()=>++visits==1?lf:rf),"focus change between selection and dispatch refuses");
                        Assert(Pos(l)==la&&Pos(r)==ra,"changed focus no movement");
                    }
                    using(var t=new Target(scope)){
                        Assert(t.Pin(),"new canceled test target bound");
                        t.Interrupt();
                        Assert(!t.ScrollWithFocus(2,null,()=>lf),"cancellation prevents movement");
                        Assert(Pos(l)==la&&Pos(r)==ra,"cancel leaves both panes alone");
                    }
                    using(var t=new Target(scope)){
                        Assert(t.Pin(),"new target identity test bound");
                        scope.Active=false;
                        Assert(!t.ScrollWithFocus(2,null,()=>lf),"invalid scope prevents action");
                        Assert(Pos(l)==la&&Pos(r)==ra,"inactive scope leaves both panes alone");
                        scope.Active=true;
                    }
                    var delayed=(DelayedViewer)right;
                    delayed.DelaySet=true;
                    int previousSets=delayed.SetRequests,previousLines=delayed.Requests;
                    double baseOffset=geometry(right)[0],pageSize=geometry(right)[1],other=geometry(left)[0];
                    using(var firstNamed=new Target(scope))using(var againNamed=new Target(scope))using(var backNamed=new Target(scope)){
                        Assert(firstNamed.Pin()&&firstNamed.MovePaneWithFocus("scroll down in updates",null,()=>lf),
                            "delayed named SetScrollPercent observed at 260ms");
                        // Explicit naming does not transfer focus. A generic repeat
                        // with the active pane still elsewhere must not retarget.
                        using(var peerFocus=new Target(scope)){
                            Assert(peerFocus.Pin(),"peer focus pinned");
                            var peerRepeat=Voice.RepeatScroll(peerFocus,firstNamed,1,100);
                            double priorRight=geometry(right)[0];
                            Assert(peerRepeat!=null&&!peerFocus.ScrollWithFocus(peerRepeat.Step,peerRepeat.ScrollSource,()=>lf) &&
                                geometry(right)[0]==priorRight && geometry(left)[0]==other && delayed.SetRequests==previousSets+1 &&
                                delayed.Requests==previousLines,"unresolved peer focus refuses without a request or ticket consumption");
                        }
                        Assert(againNamed.Pin(),"repeat target pinned");
                        var repeatNamed=Voice.RepeatScroll(againNamed,firstNamed,1,100);
                        Assert(repeatNamed!=null&&againNamed.ScrollWithFocus(repeatNamed.Step,repeatNamed.ScrollSource,()=>rf),
                            "repeat exact named step on same pane");
                        Assert(Math.Abs(geometry(right)[0]-baseOffset-2*pageSize)<=1 && geometry(left)[0]==other &&
                            delayed.SetRequests==previousSets+2 && delayed.Requests==previousLines,"two exact viewport effects, no provider large increment");
                        using(var stale=new Target(scope)){
                            Assert(stale.Pin()&&!stale.ScrollWithFocus(repeatNamed.Step,firstNamed,()=>rf) &&
                                delayed.SetRequests==previousSets+2,"prior continuation cannot dispatch a second time");
                        }
                        Assert(backNamed.Pin()&&backNamed.MovePaneWithFocus("scroll back",againNamed,()=>rf) &&
                            Math.Abs(geometry(right)[0]-baseOffset-pageSize)<=1 && delayed.SetRequests==previousSets+3,
                            "delayed back restores prior offset once");
                    }
                    delayed.DelaySet=false;
                    var held=geometry(right);
                    right.Dispatcher.Invoke(new Action(()=>delayed.LayoutPercent=100*held[0]/(held[2]-held[1])));
                    using(var alias=new Target(scope)){
                        Assert(alias.Pin()&&!alias.MovePaneWithFocus("scroll down in updates",null,()=>rf) &&
                            geometry(right)[0]==held[0] && delayed.SetRequests==previousSets+4,
                            "reported goal, unchanged actual content anchor and unchanged view fraction cannot verify");
                    }
                    right.Dispatcher.Invoke(new Action(()=>delayed.LayoutPercent=-1));
                    // Shrink only below the viewport during a downward request. No physical motion.
                    using(var reflow=new Target(scope)){
                        ((DelayedViewer)right).ReflowOnly=true;
                        var beforeLayout=geometry(right);var leftBefore=geometry(left);
                        int oldRequests=((DelayedViewer)right).Requests;
                        Assert(reflow.Pin()&&!reflow.ScrollWithFocus(2,null,()=>rf),"ratio-only reflow cannot verify");
                        var afterLayout=geometry(right);
                        Assert(afterLayout[0]==beforeLayout[0] && afterLayout[2]<beforeLayout[2] &&
                            afterLayout[1]==beforeLayout[1] && geometry(left)[0]==leftBefore[0] &&
                            ((DelayedViewer)right).Requests==oldRequests+1,"extent changed with no offset change or retry");
                    }
                    // Change the track side only. The outer bounds and the
                    // vertical span need not change. No provider request here.
                    Func<double> renderedBarX=()=>right.Dispatcher.Invoke(new Func<double>(()=>{
                        var bar=right.Template.FindName("PART_VerticalScrollBar",right) as FrameworkElement;
                        if(bar==null || !bar.IsVisible || bar.ActualWidth<=0)
                            throw new InvalidOperationException("fixture vertical track unavailable");
                        return bar.TranslatePoint(new System.Windows.Point(bar.ActualWidth/2,0),window).X;
                    }));
                    double initialBarX=renderedBarX();
                    var patternBeforeFlip=r.GetCurrentPattern(10004) as IUIAutomationScrollPattern;
                    var geometryBeforeFlip=new ScrollGeometry(r,patternBeforeFlip,scope.Browser);
                    Assert(geometryBeforeFlip.HasAnchor && geometryBeforeFlip.Matches(r),
                        "stable visible row and track before changing layout");
                    int beforeFlipRequests=delayed.Requests+delayed.SetRequests;
                    var paneId=r.GetRuntimeId();
                    var paneBox=r.CurrentBoundingRectangle;
                    var barBefore=SoleVertical(r);
                    var barId=barBefore.GetRuntimeId();
                    var barBox=barBefore.CurrentBoundingRectangle;
                    var orientationBefore=barBefore.CurrentOrientation;
                    var layoutBefore=geometry(right);
                    var beforeFlipOffset=geometry(right)[0];
                    right.Dispatcher.Invoke(new Action(()=>{
                        right.FlowDirection=FlowDirection.RightToLeft;right.UpdateLayout();
                    }));
                    Assert(Math.Abs(renderedBarX()-initialBarX)>1,"fixture independently observed the rendered track move");
                    var currentPane=Find(root,"ScrollRight");
                    Assert(currentPane!=null && u.CompareElements(currentPane,r)!=0 &&
                        SameRuntime(paneId,currentPane.GetRuntimeId()),"X-only probe needs the same pane");
                    var currentBox=currentPane.CurrentBoundingRectangle;
                    var currentBar=SoleVertical(currentPane);
                    var movedBar=currentBar.CurrentBoundingRectangle;
                    var currentPattern=currentPane.GetCurrentPattern(10004) as IUIAutomationScrollPattern;
                    var layoutAfter=geometry(right);
                    Assert(currentPattern!=null && currentPattern.CurrentVerticalViewSize==geometryBeforeFlip.View &&
                        currentBox.left==paneBox.left && currentBox.right==paneBox.right &&
                        currentBox.top==paneBox.top && currentBox.bottom==paneBox.bottom &&
                        layoutBefore[1]==layoutAfter[1] && layoutBefore[2]==layoutAfter[2] &&
                        u.CompareElements(barBefore,currentBar)!=0 && SameRuntime(barId,currentBar.GetRuntimeId()) &&
                        orientationBefore==currentBar.CurrentOrientation && movedBar.top==barBox.top &&
                        movedBar.bottom==barBox.bottom && movedBar.left!=barBox.left &&
                        movedBar.right-barBox.right==movedBar.left-barBox.left,
                        "inconclusive X-only probe if pane, view, extent, bar identity or span changed");
                    Assert(!geometryBeforeFlip.Matches(r) && beforeFlipRequests==delayed.Requests+delayed.SetRequests &&
                        beforeFlipOffset==geometry(right)[0],"horizontal track relocation invalidates geometry without dispatch");
                    right.Dispatcher.Invoke(new Action(()=>{
                        right.FlowDirection=FlowDirection.LeftToRight;right.UpdateLayout();
                    }));
                    // A scrolling surface with no exposed content controls
                    // must report the observation gap before touching the provider.
                    right.Dispatcher.Invoke(new Action(()=>{
                        delayed.ReflowOnly=false;
                        delayed.Content=new Border{Height=1950};
                        delayed.ScrollToTop();
                        delayed.UpdateLayout();
                    }));
                    int noRowSets=delayed.SetRequests,noRowLines=delayed.Requests;
                    using(var childless=new Target(scope)){
                        double unchanged=geometry(right)[0];
                        Assert(childless.Pin()&&!childless.MovePaneWithFocus("scroll down in updates",null,()=>lf) &&
                            !String.IsNullOrEmpty(childless.ScrollFailure) && geometry(right)[0]==unchanged &&
                            delayed.SetRequests==noRowSets && delayed.Requests==noRowLines,"childless pane explicitly unverified, no dispatch");
                    }
                    Assert(!ScrollMeasurement.Progressed(30,-1,-1)&&!ScrollMeasurement.Progressed(30,double.NaN,1)&&
                        !ScrollMeasurement.Progressed(30,101,1),"unavailable and invalid readback percentages are not proof");
                    Assert(ScrollMeasurement.Progressed(50,49,-1)&&ScrollMeasurement.Progressed(49,50,1)&&
                        !ScrollMeasurement.Progressed(50,49,1),"proof requires requested direction");
                });
                Console.WriteLine(total+(EndpointsOnly?" private endpoint assertions passed":
                    TimingOnly?" private timing assertions passed":" private native/UIA scroll assertions passed"));
                window.Close();app.Shutdown(0);
            }catch(Exception ex){Console.Error.WriteLine(ex);window.Close();app.Shutdown(1);}
        }));
        return app.Run();
    }
}
