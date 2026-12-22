// Explicit private-desktop integration test. Only generated PCM and a fake app sink.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Batto;
using NativeUI;

sealed class FrameSample {
    readonly List<double> times=new List<double>();
    readonly Stopwatch clock=new Stopwatch();
    Func<double> read;
    double last;
    void Sample(object sender,EventArgs args) {
        double now=read();
        if(now!=last)times.Add(clock.Elapsed.TotalMilliseconds);
        last=now;
    }
    internal void Start(Func<double> value) {
        read=value;
        last=read();
        times.Clear();
        clock.Restart();
        System.Windows.Media.CompositionTarget.Rendering+=Sample;
    }
    internal void Report(string name) {
        System.Windows.Media.CompositionTarget.Rendering-=Sample;
        if(Motion.Enabled && times.Count<2)throw new Exception("No intermediate frames for "+name);
        if(times.Count>1) {
            var gaps=times.Skip(1).Zip(times,(b,a)=>b-a).OrderBy(g=>g).ToArray();
            int p95=(int)Math.Ceiling(.95*gaps.Length)-1;
            Console.WriteLine("{0} {1} moving samples, {2:F1}/s, worst gap {3:F1} ms; p95 {4:F1} ms, {5}/{6} gaps >16.7 ms",
                name,times.Count,1000*gaps.Length/(times.Last()-times.First()),gaps.Last(),gaps[p95],
                gaps.Count(g=>g>1000.0/60),gaps.Length);
        }
    }
}

sealed class DesktopFlowVerify : IVoiceHost, IWindowScope {
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint rights,IntPtr attrs);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    public Preferences Prefs { get; private set; }
    public bool SessionEvents { get { return true; } }
    public IntPtr Hwnd { get; private set; }
    public int Pid { get { return 0; } }
    public string App { get { return "batto-fixture"; } }
    public bool Active { get; private set; }
    public bool Self { get; internal set; }
    public bool Browser { get { return false; } }
    public bool Focused(IUIAutomationElement document,IUIAutomationElement editor) { return Active && editor.CurrentHasKeyboardFocus!=0; }
    public IWindowScope Foreground() { return this; }
    public bool Down(int key) { return key!=27 && held; }
    int approvalKey;
    public bool Register(int id,uint modifiers,uint key) { if(key=='Y') approvalKey=id; return true; }
    public void Unregister(int id) { }
    public void Status(string text) { }
    public void Settings(Item item) { throw new Exception("Unexpected settings"); }
    public void Library(Kind kind,string draft) { throw new Exception("Unexpected draft"); }
    internal Launcher Palette;
    public void ShowResults(string message,bool spoken,bool sites) {
        if (!spoken) throw new Exception("Unexpected palette");
        if (Palette!=null) {
            Palette.ShowResults(message,spoken,sites);
            Self=true;
        }
    }
    public Target TakeBrowser() { return null; }
    public void OpenApp(Item item,string originalApp) {
        if (originalApp!=App) throw new Exception("Launch lost the original window");
        launches.Add(item.Name);
    }

    readonly List<string> launches = new List<string>();
    bool held;
    byte[] nextAudio;
    Synthetic recording;
    Voice voice;
    int checks;

    public ICapture Recorder(Action<byte[],int> write) {
        if (recording!=null && recording.Live) throw new Exception("Overlapping simulated capture");
        recording=new Synthetic(write);
        if (nextAudio!=null) { recording.Feed(nextAudio); nextAudio=null; }
        return recording;
    }

    sealed class Synthetic : ICapture {
        readonly Action<byte[],int> write;
        readonly byte[] frame=new byte[640];
        readonly Stopwatch timer=new Stopwatch();
        byte[] pcm;
        int offset;
        internal bool Done,Live;
        internal bool Stalled,Hum;
        internal Synthetic(Action<byte[],int> sink) { write=sink; }
        internal void Feed(byte[] audio) { pcm=audio; offset=0; Done=false; timer.Restart(); }
        public bool Start() { Live=true; return true; }
        public bool Pump(bool closing=false) {
            if (!Live || Stalled) return false;
            if (pcm==null) return true;
            while(!Done && offset/640*20<=timer.ElapsedMilliseconds) {
                Array.Clear(frame,0,frame.Length);
                if(offset<pcm.Length) Buffer.BlockCopy(pcm,offset,frame,0,Math.Min(frame.Length,pcm.Length-offset));
                if(Hum)for(int i=0;i<frame.Length;i+=2) {
                    int x=BitConverter.ToInt16(frame,i)+(int)Math.Round(360*Math.Sqrt(2)*Math.Sin(Math.PI*i/80));
                    x=Math.Max(-32768,Math.Min(32767,x));
                    frame[i]=(byte)x; frame[i+1]=(byte)(x>>8);
                }
                write(frame,frame.Length);
                offset+=frame.Length;
                Done=offset>=pcm.Length+23040;
            }
            return true;
        }
        public bool Finish(bool keep) { Live=false; return keep; }
        public void Dispose() { Live=false; }
    }

    string Label() {
        var w=Application.Current.Windows.OfType<Window>().FirstOrDefault(x=>x.IsVisible && x.FindName("State")!=null);
        return w==null ? "" : ((TextBlock)w.FindName("State")).Text;
    }
    void ClickPrompt(string action) {
        var view=Application.Current.Windows.OfType<Window>().Single(x=>x.IsVisible && x.FindName("State")!=null);
        var button=(Button)view.FindName(action);
        Check(button.IsVisible && !view.IsActive && !view.ShowActivated,"inactive popup shows "+action);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    async Task Until(Func<bool> done,string description) {
        var watch=Stopwatch.StartNew();
        while(!done()) {
            if (watch.ElapsedMilliseconds>8500) throw new Exception(description+" not reached: "+Label());
            await Task.Delay(30);
        }
    }
    void Check(bool pass,string description) {
        if(!pass) throw new Exception(description);
        checks++; Console.WriteLine("PASS "+description);
    }
    async Task Hold(string phrase) {
        var last=recording;
        nextAudio=Verify.Spoken(phrase);
        held=true;
        voice.Start(Prefs.Keys[2].Code,false);
        await Until(()=>recording!=null && recording!=last && recording.Done,"captured "+phrase);
        held=false;
        await Until(()=>!recording.Live,"released microphone");
    }
    async Task Say(string phrase) {
        recording.Feed(Verify.Spoken(phrase));
        await Until(()=>recording.Done,"ambient "+phrase);
    }

    internal static void Drag(Window window,double delta) {
        var grip=(System.Windows.Controls.Primitives.Thumb)window.FindName("ScaleGrip");
        grip.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(delta,0) {
            RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent
        });
    }
    Window Mark() { return Application.Current.Windows.Cast<Window>().SingleOrDefault(w=>w.Title=="BATTO · Annotation" && w.IsVisible); }
    async Task NativeControls() {
        if(Win.GetForegroundWindow()!=IntPtr.Zero) throw new Exception("Private desktop required");
        var stack=new StackPanel();
        var box=new TextBox();
        System.Windows.Automation.AutomationProperties.SetName(box,"Search");
        var secret=new PasswordBox();
        System.Windows.Automation.AutomationProperties.SetName(secret,"Message");
        var scroll=new ScrollViewer {Height=100,Content=new Border {Height=1200}};
        stack.Children.Add(box); stack.Children.Add(secret); stack.Children.Add(scroll);
        var peer=new Window {Width=400,Height=280,Content=stack};
        try {
            peer.Show();
            Hwnd=new System.Windows.Interop.WindowInteropHelper(peer).Handle;
            await Task.Delay(180);
            var tabs=new TabControl {Items={new TabItem {Header="Unbound tab"}},SelectedIndex=0};
            stack.Children.Insert(0,tabs);
            peer.UpdateLayout();
            using(var target=new Target(this)) {
                Check(await Task.Run(()=>target.Pin()) && !target.HasPage,"selected tab blocks unbound native focus");
            }
            stack.Children.Remove(tabs);
            peer.UpdateLayout();
            using(var target=new Target(this)) {
                Check(await Task.Run(()=>target.Pin()) && target.HasSearch && !target.HasEditor,"unique native search, password excluded");
                Check(await Task.Run(()=>target.Scroll(2)) && scroll.VerticalOffset>0,"verified native window scroll");
            }
            using(var target=new Target(this)) {
                Check(await Task.Run(()=>target.Pin()) && target.HasSearch,"native search pinned");
                var second=new TextBox();
                System.Windows.Automation.AutomationProperties.SetName(second,"Search");
                stack.Children.Add(second);
                peer.UpdateLayout();
                Check(!await Task.Run(()=>target.Focus(true)),"new ambiguous field cannot steal focus");
                stack.Children.Remove(second);
            }
            secret.Focus();
            using(var target=new Target(this)) {
                Check(await Task.Run(()=>target.Pin() && target.Focus(true)) && box.IsKeyboardFocused,"native search receives focus");
            }
            if(Intent.Available) {
                bool clicked=false;
                var reports=new Button { Content="Weekly reports" };
                reports.Click+=(s,e)=>clicked=true;
                stack.Children.Insert(0,reports);
                peer.UpdateLayout();
                await Task.Delay(80);
                Intent.KeepReady(true);
                Check(await Task.Run(()=>Intent.Probe(System.Threading.CancellationToken.None)),"verified helper startup for native focus");
                using(var target=new Target(this)) {
                    Check(await Task.Run(()=>target.Pin()),"semantic window pinned");
                    var timer=Stopwatch.StartNew();
                    long received=-1;
                    reports.GotKeyboardFocus+=(sender,args)=>{if(received<0)received=timer.ElapsedMilliseconds;};
                    var chosen=await Task.Run(()=>Intent.Suggest("get me the weekly report",Prefs.Catalog,target,target.Cancellation));
                    Check(chosen!=null && chosen.Kind==Kind.Control && chosen.Hint=="Weekly reports" && !chosen.DirectFocus,"semantic match from live labels requires approval");
                    Console.WriteLine("First lookup: "+timer.ElapsedMilliseconds+" ms");
                    var focusTime=Stopwatch.StartNew();
                    Check(await Task.Run(()=>target.FocusControl(chosen)) && reports.IsKeyboardFocused && !clicked,"named button focused without invocation");
                    Check(received>=0,"button received actual keyboard focus");
                    Console.WriteLine("First semantic lookup to focus event: "+received+" ms");
                    Console.WriteLine("Verified native focus: "+focusTime.ElapsedMilliseconds+" ms");
                    Check(focusTime.ElapsedMilliseconds<1500,"WPF focus avoids the two-second foreground wait");
                    Console.WriteLine("First semantic lookup and focus: "+timer.ElapsedMilliseconds+" ms");
                }
                box.Focus();
                voice.Start(0,false,"get me the weekly report");
                await Until(()=>Label()=="Focus Weekly reports?" || !voice.Active,"typed model approval");
                Check(voice.Active && !clicked && !reports.IsKeyboardFocused,"typed fallback offers the chosen control");
                voice.Confirm();
                await Until(()=>!voice.Active,"typed model focus");
                Check(reports.IsKeyboardFocused && !clicked,"typed confirmation only focuses");
                box.Focus();
                await Hold("get me the weekly report");
                await Until(()=>Label()=="Focus Weekly reports?" || !voice.Active,"spoken model approval");
                Check(voice.Active && !clicked && !reports.IsKeyboardFocused,"spoken fallback offers the chosen control");
                voice.Confirm();
                await Until(()=>!voice.Active,"spoken model focus");
                Check(reports.IsKeyboardFocused && !clicked,"spoken confirmation only focuses");
                box.Focus();
                using(var target=new Target(this)) {
                    Check(await Task.Run(()=>target.Pin()),"second semantic window pinned");
                    var warm=Stopwatch.StartNew();
                    var chosen=await Task.Run(()=>Intent.Suggest("weekly reports",Prefs.Catalog,target,target.Cancellation));
                    Console.WriteLine("Second semantic lookup: "+warm.ElapsedMilliseconds+" ms");
                    Check(chosen!=null && chosen.DirectFocus,"explicit label eligible for Auto");
                    stack.Children.Insert(0,new Button { Content="Weekly reports" });
                    peer.UpdateLayout();
                    Check(!await Task.Run(()=>target.FocusControl(chosen)) && !clicked,"late duplicate cancels focus");
                    Check(await Task.Run(()=>Intent.Suggest("weekly reports",Prefs.Catalog,target,target.Cancellation))==null,"duplicate controls have no winner");
                    var math=await Task.Run(()=>Intent.Suggest("i need to do some math",Prefs.Catalog,null,target.Cancellation));
                    Check(math!=null && math.Name=="Calculator" && !math.DirectFocus,"app inference requires approval");
                    var cancelled=new System.Threading.CancellationToken(true);
                    Check(!await Task.Run(()=>Intent.Probe(cancelled)) && await Task.Run(()=>Intent.Probe(target.Cancellation)),
                        "cancelled request leaves a fresh verified helper usable");
                    Check(!Intent.Eligible("do not open reports") && !Intent.Eligible("send weekly reports"),"negated and consequential requests excluded");
                }
            }
        } finally { Intent.KeepReady(false); Hwnd=IntPtr.Zero; peer.Close(); }
    }
    internal async Task VerifyLauncher(Launcher palette,IntPtr handle,Voice session) {
        Palette=palette;
        await Say("open launcher");
        await Until(()=>Self && Label()=="Always listening","spoken launcher");
        Hwnd=handle;
        var count=launches.Count;
        foreach(var phrase in new[]{"open chrome","launch chrome","open google chrome","chrome","open a website","git hub","open git hub","open pull requests","go to you tube"}) {
            if(phrase.Contains("chrome") && Prefs.Catalog.Exact("open chrome")==null)continue;
            await Say(phrase);
            var item=Prefs.Catalog.Exact(phrase) ?? Prefs.Catalog.Exact("open "+phrase);
            if(item.Kind==Kind.Sites) {
                await Until(()=>Label()=="Always listening","websites view");
                continue;
            }
            await Until(()=>launches.Count==count+1 && Label()=="Always listening",phrase+" in launcher");
            Check(launches.Last()==item.Name,"launcher exact selection for "+phrase);
            count++;
        }
        await Say("open example dot com");
        await Until(()=>Label()=="example.com?","domain review");
        Check(launches.Count==count,"Auto never visits a new host without approval");
        await Say("no");
        await Until(()=>Label()=="Always listening","declined domain");
        Check(launches.Count==count,"no cancels a new address");
        await Say("open example dot com");
        await Until(()=>Label()=="example.com?","new address ticket");
        await Say("confirm open link");
        await Until(()=>launches.Count==count+1 && Label()=="Always listening","confirmed domain");
        Check(launches.Last()=="example.com","confirmed host once");
        count=launches.Count;
        foreach(var words in new[]{"open the python subreddit","open example dot com slash about","open docs dot python dot org","search the web for red pandas"}) {
            var site=Catalog.Address(words);
            await Say(words);
            await Until(()=>Label()==(site.Name.Contains("/") ? site.Name : site.Name+"?"),"web review "+words);
            var bar=Application.Current.Windows.OfType<Window>().Single(w=>w.IsVisible && w.FindName("State")!=null);
            bar.UpdateLayout();
            var state=(TextBlock)bar.FindName("State");
            Check(!bar.IsActive && state.TextWrapping==TextWrapping.Wrap && state.TextTrimming==TextTrimming.None && launches.Count==count,"whole address in nonactivating review "+words);
            if(words.Contains("python subreddit")) {
                await Say("confirm open link");
                await Until(()=>launches.Count==count+1 && Label()=="Always listening","subreddit opened");
                Check(launches.Last()==site.Name,"approved subreddit once");
                count++;
            } else {
                await Say("no");
                await Until(()=>Label()=="Always listening","address dismissed");
                Check(launches.Count==count,"no leaves address unopened");
            }
        }
        string typed="example.com/Docs/Start?Part=Two#Read";
        session.Start(0,false,typed);
        await Until(()=>Label()==typed,"typed review during listening");
        Check(recording.Live && session.ListeningNow,"entering a URL keeps Always listening active");
        await Say("no");
        await Until(()=>Label()=="Always listening","typing and voice share review");
        Check(launches.Count==count,"typed page declined by voice");
        Self=false;
        Hwnd=IntPtr.Zero;
        Palette=null;
    }
    async Task VerifyCommand(string state) {
        var count=launches.Count;
        await Say("open calculator");
        await Until(()=>launches.Count>count && Label()=="Always listening",state);
        Check(launches.Count==count+1 && launches.Last()=="Calculator" && recording.Live,
              "Auto accepted synthetic command once while "+state);
    }
    // Exercise the real keyboard -> pending approval -> held/released HUD route. Only
    // the isolated test desktop, mock key state, mock app sink and synthetic PCM are used.
    async Task ConfirmationHints() {
        if (Win.GetForegroundWindow()!=IntPtr.Zero) throw new Exception("Private desktop required");
        Prefs=new Preferences("unused-hud-fixture"){Voice=true, Auto=true};
        Active=true; string error;
        Check(Prefs.Keys.Set(2,new BindingKey(119),out error),"custom F8 hold shortcut accepted");
        voice=new Voice(this);
        var detail=(TextBlock)voice.hud.View.FindName("Detail");
        const string url="https://www.example.org/Draft/LongArticle?scope=review#fixture";
        try {
            foreach(bool auto in new[]{true,false}) {
                Prefs.Auto=auto;
                voice.Start(0,false,url);
                await Until(()=>Label().Contains("LongArticle"),"real pending link approval");
                Check(recording==null || !recording.Live,"pending push-to-talk keeps microphone off");
                Check(detail.Text.Contains("Hold F8") && detail.Text.Contains("confirm open link"),"real link prompt names remapped hold key and exact action: "+detail.Text);
                Check(detail.Text.Contains("Alt + Y"),"registered manual confirmation remains visible");
                voice.hud.View.UpdateLayout();
                var text=new TextBlock {Text=detail.Text,FontFamily=detail.FontFamily,FontSize=detail.FontSize,TextWrapping=TextWrapping.Wrap};
                text.Measure(new Size(detail.ActualWidth,Double.PositiveInfinity));
                Check(detail.TextTrimming==TextTrimming.None && detail.ActualHeight+1>=text.DesiredSize.Height,"full approved link hint fits the real HUD, without ellipsis");
                held=true;
                voice.Start(119,false);
                await Until(()=>recording!=null && recording.Live,"synthetic reply capture");
                Check(detail.Text.Contains("Mic on") && detail.Text.Contains("release") && detail.Text.Contains("confirm open link"),"held confirmation shows mic, release and exact phrase: "+detail.Text);
                Check(!detail.Text.Contains("Hold F8"),"live mic is not described as closed");
                held=false;
                await Until(()=>!recording.Live,"release closes synthetic confirmation microphone");
                await Until(()=>Label().Contains("LongArticle") || !voice.Active,"retry after silent synthetic input");
                if(voice.Active)Check(detail.Text.Contains("Hold F8") && detail.Text.Contains("confirm open link"),"retry restores hold cue on original approval");
                voice.Stop();
            }
            Prefs.Mode=ListenMode.Always;voice.Listen();
            await Until(()=>voice.ListeningNow && recording!=null && recording.Live,"synthetic hands-free starts");
            voice.Start(0,false,url);
            await Until(()=>Label().Contains("LongArticle"),"hands-free link prompt");
            Check(detail.Text.Contains("Mic on") && detail.Text.Contains("confirm open link") && !detail.Text.Contains("Hold F8") && !detail.Text.Contains("release"),"continuous mic uses no push-to-talk instruction: "+detail.Text);
            Check(launches.Count==0,"nothing was authorized, navigated or launched");
        } finally {held=false;voice.Stop();voice.hud.View.Close();}
        Console.WriteLine(checks+" actual WPF confirmation HUD checks passed");
    }

    async Task AutoLoops() {
        if(Win.GetForegroundWindow()!=IntPtr.Zero)throw new Exception("Private desktop required");
        var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"auto-fixture-"+Guid.NewGuid().ToString("N")+".dat");
        var saved=new Preferences(path){Voice=true,Auto=true,Mode=ListenMode.Always};
        if(!saved.Save())throw new Exception("Cannot save throwaway settings");
        Prefs=Preferences.Load(path);Active=true;voice=new Voice(this);
        var trace=new List<string>();
        var state=(TextBlock)voice.hud.View.FindName("State");
        var descriptor=DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock));
        EventHandler changed=(s,e)=>trace.Add(state.Text);
        descriptor.AddValueChanged(state,changed);
        try {
            voice.Listen();
            await Until(()=>voice.ListeningNow && recording!=null && recording.Live,"throwaway always-listening state");
            var model=Environment.GetEnvironmentVariable("BATTO_FIXTURE_MODEL");
            if(!String.IsNullOrEmpty(model)){
                Check(voice.Offline.Configure(model) && await voice.Offline.Prepare(),"packaged CPU helper enabled for synthetic PCM only");
            }
            var record=recording;
            await Say("open notepad");
            await Until(()=>launches.Count==1 && !voice.Busy,"real synthesized app command across installed native grammars");
            Check(launches.SequenceEqual(new[]{"Notepad"}) && !trace.Any(s=>s.StartsWith("Open Notepad?")),"real Auto recognition opens the fixture sink exactly once, no approval");
            trace.Clear();
            await voice.TestFinishRecognition(new Transcript("open calculator",false,reviewApp:true),false);
            await Until(()=>!voice.Busy || Label()=="Open Calculator?","actual weak app decision");
            Check(!voice.Busy && Label()!="Open Calculator?" && launches.Count==1,"uncertain solo decoder does not arm approval or launch in Auto");
            foreach(var reply in new[]{"yes","yeah","yep","no","nah"}){
                await voice.TestFinishRecognition(new Transcript(reply,true),false);
                Check(launches.Count==1 && !voice.Busy,"no latent ticket after uncertain Auto recognition: "+reply);
            }
            var vocab=OfflineGrammar.RoutineVocabulary(Prefs.Catalog);
            var exact=OfflineGrammar.Pick(new Transcript("open notepad",false,website:true),"Open Notepad please.",RecoveryScope.Command,vocab);
            await voice.TestFinishRecognition(exact,false);
            await Until(()=>!voice.Busy,"corroborated app action completes");
            Check(launches.Count==2 && launches.Last()=="Notepad" && !trace.Any(s=>s.StartsWith("Open Notepad?")),"same local app across aliases closes the loop without confirmation");
            foreach(var text in new[]{"open new YouTube tab","open a new YouTube tab","open a new YouTube tab in Chrome"}){
                int before=launches.Count;
                await voice.TestFinishRecognition(new Transcript(text,true),false);
                await Until(()=>!voice.Busy,"single new-tab route");
                Check(launches.Count==before+1 && launches.Last()=="YouTube" && voice.hud.Approve==null,
                    "fresh named site opens once without confirmation: "+text);
            }
            Prefs.Auto=false;
            foreach(var reply in new[]{"yes","yeah","yep","no","nah","confirm launch"}){
                int start=launches.Count;
                await voice.TestFinishRecognition(new Transcript("open calculator",true),false);
                await Until(()=>Label()=="Open Calculator?","Ask mode: one bound proposal");
                var prior=voice.hud.Approve;
                trace.Clear();
                await voice.TestFinishRecognition(new Transcript("Jess",false),true);
                Check(voice.Busy && Label()=="Open Calculator?" && !trace.Contains("Checking confirmation."),"a failed reply keeps the same HUD, without flashing");
                await voice.TestFinishRecognition(new Transcript(reply,true),true);
                await Until(()=>!voice.Busy,"reply completes once");
                prior();voice.Confirm();
                int expected=start+(reply=="no" || reply=="nah"?0:1);
                Check(launches.Count==expected,"duplicate callback/reply cannot act twice; "+reply);
            }
            Prefs.Auto=true;
            voice.Start(0,false,"https://www.example.org/test");
            await Until(()=>Label().Contains("example.org"),"guarded link");
            int count=launches.Count;
            await voice.TestFinishRecognition(new Transcript("yes",true),true);
            Check(voice.Busy && launches.Count==count,"generic yes cannot approve unrelated link");
            await voice.TestFinishRecognition(new Transcript("nah",true),true);
            Check(!voice.Busy && record==recording && recording.Live && launches.Count==count,"no microphone churn or accidental action");
        } finally { descriptor.RemoveValueChanged(state,changed);voice.Stop();voice.Offline.Dispose();voice.hud.View.Close();if(File.Exists(path))File.Delete(path); }
        Console.WriteLine(checks+" dedicated auto-loop WPF checks passed");
    }
    async Task Run() {
        Check(Motion.FrameStep(6,6)==6 && Motion.FrameStep(48,6)<=1000.0/60 &&
              Motion.FrameStep(33,33)==33 && Motion.FrameStep(6,48)==6 &&
              Motion.FrameStep(48,6)<=1000.0/120 && Motion.FrameStep(12,6)==12 &&
              Motion.FrameStep(50,50)==50 && Motion.FrameStep(48,0)<=1000.0/60,
              "a late frame cannot skip a chunk of the morph or throttle subsequent frames");
        double oneStall=0;
        Check(Math.Abs(Motion.AdvanceFrame(48,1000.0/120,300,ref oneStall)-1000.0/120)<.0001 &&
              oneStall>39 && oneStall<40 &&
              Motion.AdvanceFrame(1000.0/120,48,300,ref oneStall)==1000.0/120,
              "the new deadline still softens one isolated missed callback");
        // A busy render loop can alternate good frames and hitches without a single pause lasting the entire transition.
        foreach(int duration in new[]{210,265,300}) {
            double advance=0,wall=0,previous=0,held=0;
            for(int frame=0;advance<duration && frame<200;frame++) {
                double gap=(frame%2==0) ? 1000.0/120 : 48;
                advance+=Motion.AdvanceFrame(gap,previous,duration,ref held);
                wall+=gap;
                previous=gap;
            }
            Check(advance>=duration && wall<=duration*1.25+48,"repeated hitches cannot keep the launcher noninteractive past its motion budget: "+duration);
        }
        // A retained cancel handle can outlive its animation (e.g. rapid dismiss/reopen).
        int firstSettles=0, secondSettles=0;
        var cancelFirst=Motion.Run(250,t=>{},()=>firstSettles++);
        cancelFirst();
        var cancelSecond=Motion.Run(250,t=>{},()=>secondSettles++);
        cancelFirst();
        cancelSecond();
        Check(firstSettles==1 && secondSettles==1,"a stale cancel cannot settle the old surface a second time");
        var pill=new Overlay();
        var frames=new FrameSample();
        Func<string,bool> shown=name=>((UIElement)pill.View.FindName(name)).IsVisible;
        foreach(int theme in new[]{1,2}) {
            pill.Theme(theme);
            pill.Show("Always listening","Mic on");
            await Task.Delay(220);
            pill.View.UpdateLayout();
            var glass=(Border)pill.View.FindName("Glass");
            var emblem=(Border)pill.View.FindName("Emblem");
            var offset=emblem.TranslatePoint(new Point(),glass);
            Check(offset.X==offset.Y && offset.X+emblem.CornerRadius.TopLeft==glass.CornerRadius.TopLeft,
                  "pill crest shares the glass corner center");
            var square=(System.Windows.Shapes.Rectangle)pill.View.FindName("StopMark");
            Check(!shown("Reject") && !shown("Confirm") && shown("StopMark") && square.Fill!=null,"no thumbs during listening");
            var yes=(Button)pill.View.FindName("Confirm");
            var no=(UIElement)pill.View.FindName("Reject");
            frames.Start(()=>yes.Opacity);
            pill.Show("Open Notepad?","Say yes or no",prompt:true);
            pill.View.UpdateLayout();
            if(SystemParameters.ClientAreaAnimation && SystemParameters.UIEffects) {
                await Task.Delay(70);
                Check(yes.Opacity>0 && yes.Opacity<1 && yes.Opacity==no.Opacity,"both thumbs fade in");
                await Task.Delay(240);
            }
            frames.Report("Fade in");
            Check(yes.Opacity==1 && no.Opacity==1 && yes.IsEnabled,"approval settles");
            Check(shown("Reject") && shown("Accept") && !shown("Dismiss") && !shown("StopMark"),"paired thumbs for approval");
            frames.Start(()=>yes.Opacity);
            pill.Show("Checking confirmation.","Mic on");
            Check(!yes.IsEnabled,"outgoing approval disabled immediately");
            if(SystemParameters.ClientAreaAnimation && SystemParameters.UIEffects) {
                await Task.Delay(70);
                Check(yes.Opacity>0 && yes.Opacity<1 && yes.Opacity==no.Opacity,"both thumbs fade out");
                await Task.Delay(240);
            }
            Check(!shown("Reject") && !shown("Confirm") && shown("StopMark"),"approval icons clear during processing");
            frames.Report("Fade out");
            pill.Show("Open Notepad?","Say yes or no",prompt:true);
            await Task.Delay(80);
            pill.Show("Processing","Mic on");
            await Task.Delay(35);
            pill.Show("Open Notepad?","Say yes or no",prompt:true);
            await Task.Delay(235);
            Check(yes.IsVisible && no.IsVisible && yes.Opacity==1 && no.Opacity==1,"interrupted fade keeps latest prompt");
            pill.Receipt("Done");
            await Task.Delay(220);
            Check(shown("Dismiss") && !shown("Reject") && !shown("Confirm") && !shown("StopMark"),"receipt uses dismiss");
            pill.Show("Mic off","",resting:true);
            Check(shown("Dismiss") && !shown("Reject") && !shown("Confirm") && !shown("StopMark"),"resting pill uses dismiss");
        }
        pill.View.Close();
        var background=new DesktopFlowVerify {
            Prefs=new Preferences(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"background-"+Guid.NewGuid().ToString("N")+".dat")){Voice=true,Mode=ListenMode.Always,Auto=true},
            Active=true
        };
        await Launcher.CheckBackground(background,background.VerifyCommand);
        Prefs=new Preferences("unused-fixture-profile"){Voice=true,Auto=false};
        Active=true;
        var panel=Overlay.Load("Launcher");
        new System.Windows.Interop.WindowInteropHelper(panel).EnsureHandle();
        voice=new Voice(this,panel);
        try {
            Check(!voice.Active && recording==null,"native startup leaves microphone closed");
            voice.Confirm();
            Check(launches.Count==0,"confirmation with no pending app is inert");
            await NativeControls();
            string longPage="https://www.example.org/Docs/"+new string('a',210)+"?page=Two#More";
            voice.Start(0,false,longPage);
            await Until(()=>Label()==longPage.Substring(8),"case-sensitive URL from keyboard");
            var preview=Application.Current.Windows.OfType<Window>().Single(w=>w.IsVisible && w.FindName("State")!=null);
            preview.UpdateLayout();
            Check(preview.Height>74 && !preview.IsActive && ((ScrollViewer)preview.FindName("Destination")).ActualHeight>20,
                "long destination has a readable expanded preview");
            Active=false;
            voice.Confirm();
            await Until(()=>!voice.Active,"address target loss");
            Active=true;
            Check(launches.Count==0,"no navigation after a target change");
            await Hold("open notepad");
            await Until(()=>launches.Count>0 || Label()=="Open Notepad?","exact app decision");
            Check(launches.Count==0,"manual mode waits for local approval");
            ClickPrompt("Confirm");
            await Until(()=>launches.Count==1,"explicit app confirmation");
            voice.Confirm();
            await Task.Delay(170);
            Check(launches.SequenceEqual(new[]{"Notepad"}),"only the exact displayed app launches once");
            int stale=approvalKey;
            await Hold("yes");
            await Until(()=>!voice.Active,"unbound spoken yes");
            Check(launches.Count==1,"spoken yes outside a pending turn never launches");

            await Hold("open calculator");
            await Until(()=>Label()=="Open Calculator?","second named confirmation");
            Check(approvalKey!=stale,"each pending confirmation owns a fresh shortcut ID");
            voice.ConfirmHotkey(stale,('Y'<<16)|1);
            voice.ConfirmHotkey(approvalKey,('N'<<16)|1);
            Check(launches.Count==1 && Label()=="Open Calculator?","stale shortcut and wrong chord cannot reply");
            await Hold("confirm");
            await Until(()=>launches.Count==2 && !voice.Active,"second held confirmation");
            Check(launches.Last()=="Calculator","fresh spoken confirm launches its own named app");

            await Hold("open notepad");
            await Until(()=>Label()=="Open Notepad?","third named confirmation");
            Active=false;
            voice.Confirm();
            await Until(()=>!voice.Active,"target loss retires named ticket");
            Active=true;
            voice.Confirm();
            Check(launches.Count==2,"a lost target and duplicate confirmation cannot launch");
            await Hold("open notepad");
            await Until(()=>Label()=="Open Notepad?","app proposal before unrecognized approval");
            await Hold("actually calculator");
            await Until(()=>!voice.Active,"unmatched approval retires the old name");
            voice.Confirm();
            Check(launches.Count==2,"unmatched or corrective speech cannot leave the previous name pending");

            var corrected=SpokenIntents.Resolve(Prefs.Catalog,new Transcript("Open Notepad, actually Calculator",false));
            Check(corrected.Corrected && !corrected.AllowAuto && corrected.Item.Name=="Calculator",
                "determinate full-string correction proposes only the new name without Auto");
            await Hold("open notepad actually calculator");
            await Until(()=>Label()=="Open Calculator?","synthesized correction offers the new name");
            Check(launches.Count==2,"synthesized exact correction is not an approval");
            ClickPrompt("Stop");
            voice.Confirm();
            Check(!voice.Active && launches.Count==2,"thumbs down cancels the exact pending action");
            Prefs.Mode=ListenMode.Wake;
            Prefs.Wake="hey batto";
            voice.Listen();
            await Until(()=>Label().StartsWith("Say"),"model-free wake waiting");
            await Say("open calculator");
            await Until(()=>Label().StartsWith("Say"),"unprefixed request safely ignored");
            Check(launches.Count==2,"wake mode does not act until its wake phrase");
            await Say("open the python subreddit");
            await Until(()=>Label().StartsWith("Say"),"unprefixed site ignored");
            await Say("hey batto open the python subreddit");
            await Until(()=>Label()=="www.reddit.com/r/python/","combined wake plus subreddit");
            await Say("no");
            await Until(()=>Label().StartsWith("Say"),"dismiss wake address");
            Check(launches.Count==2,"wake address requires deliberate approval");
            await Say("hey batto");
            await Until(()=>Label()=="Ready for one command","wake recognized without a model");
            await Say("open notepad");
            await Until(()=>Label()=="Open Notepad?","wake proposal shows explicit app");
            await Say("no");
            await Until(()=>Label().StartsWith("Say"),"negative voice approval");
            Check(launches.Count==2,"No dismisses the named wake proposal");
            await Say("hey batto open calculator");
            await Until(()=>Label()=="Open Calculator?","wake plus exact app proposal");
            await Say("yes");
            await Until(()=>launches.Count==3 && Label().StartsWith("Say"),"voice approval");
            Check(launches.SequenceEqual(new[]{"Notepad","Calculator","Calculator"}),"wake Yes commits exactly one pending app");
            Check(recording.Live && voice.Active,"explicit ambient session stays on until Stop");
            voice.Stop();
            Prefs.Auto=true;
            await Hold("open notepad");
            await Until(()=>launches.Count==4 && !voice.Active,"open by name without a second prompt");
            Check(launches.Last()=="Notepad","explicit Auto open targets only the named app");
            await Hold("open notepad actually calculator");
            await Until(()=>Label()=="Open Calculator?","Auto correction preview");
            Check(launches.Count==4,"Auto open still reviews corrections");
            ClickPrompt("Stop");
            foreach(var query in new[]{"open git hub","open pull requests","open reddit codex","open the codex reddit","could you pull up my pull requests","please bring up calculator"}) {
                int before=launches.Count;
                await Hold(query);
                await Until(()=>!voice.Active,"spoken site "+query);
                Check(launches.Count==before+1 && launches.Last()==Prefs.Catalog.Exact(query).Name,
                    "exact destination once for "+query);
            }
            int afterSites=launches.Count;
            Prefs.Mode=ListenMode.Always;
            voice.Listen();
            await Until(()=>Label()=="Always listening","ambient start");
            var disconnected=recording;
            disconnected.Feed(Verify.Spoken("open calculator"));
            await Until(()=>voice.Busy,"capture before disconnect");
            disconnected.Stalled=true;
            await Until(()=>recording!=disconnected,"restart interrupted capture");
            Check(!disconnected.Live && recording.Live && !voice.Busy && launches.Count==afterSites,"stalled input replaced without a stale turn");
            recording.Stalled=true;
            await Until(()=>!voice.Active,"stop on repeated capture failure");
            Check(!recording.Live,"bounded recovery releases microphone");
            voice.Listen();
            await Until(()=>Label()=="Always listening","explicit restart after stall");
            recording.Hum=true;
            await Say("open notepad");
            await Until(()=>launches.Count==afterSites+1 && Label()=="Always listening","ambient Auto open");
            Check(launches.Last()=="Notepad","Auto opens a clearly named app once in continuous mode");
            await Say("open calculator");
            await Until(()=>launches.Count==afterSites+2 && Label()=="Always listening","second ambient command with hum");
            Check(launches.Last()=="Calculator","two commands over hum after a mid-turn stall");
            recording.Hum=false;
            afterSites++;
            var editor=Prefs.Catalog.Exact("open antigravity");
            if(editor!=null) {
                var start=Launcher.Destination(Prefs.Catalog,editor,"");
                Check(!start.UseShellExecute && start.Arguments=="" && File.Exists(start.FileName) &&
                    Path.GetFileName(start.FileName)=="Antigravity.exe","installed editor resolves without shell arguments");
                await Say("open antigravity");
                await Until(()=>launches.Count==afterSites+2 && Label()=="Always listening","ambient editor launch");
                Check(launches.Last()=="Antigravity","Auto resolves the spoken editor once");
            }
            int previous=launches.Count;
            await Say("new tab");
            await Until(()=>!voice.Busy && Label()=="Always listening","tab Recognition completed");
            if(launches.Count==previous) {
                Check(voice.hud.Approve==null,"unclear short new-tab request leaves no proposal in Auto");
                await Say("open a new tab");
                await Until(()=>!voice.Busy && launches.Count==previous+1,"complete new-tab command");
            }
            Check(launches.Count==previous+1 && launches.Last()=="New tab" && recording.Live,"one new tab, listening continues");
            previous=launches.Count;
            await Say("do not open chrome");
            Check(launches.Count==previous && recording.Live,"negative wording cannot launch an app");
            var bar=Application.Current.Windows.Cast<Window>().Single(w=>w.Title=="BATTO · Voice" && w.IsVisible);
            double width=bar.Width;
            await Say("make the pill bigger");
            await Until(()=>bar.Width>width,"voice resize");
            Check(!bar.IsActive && bar.Width>width,"larger bar stays inactive");
            await Say("reset pill size");
            await Until(()=>bar.Width==width,"restore size");
            Drag(bar,35);
            Check(bar.Width>width && !bar.IsActive,"pill grip enlarges without activation");
            Drag(bar,-25);
            Check(bar.Width<width*1.14,"pill grip shrinks");
            double initial=panel.Width;
            await Say("make the launcher smaller");
            await Until(()=>panel.Width<initial,"voice launcher resize");
            Check(!panel.IsVisible,"voice scale does not summon a hidden launcher");
            await Say("reset launcher size");
            await Until(()=>panel.Width==initial,"launcher default size");
            await Say("circle here");
            await Until(()=>Mark()!=null,"voice circle");
            Check(!Mark().ShowActivated && !Mark().IsActive,"annotation never takes focus");
            await Say("clear annotations");
            await Until(()=>Mark()==null,"clear annotation");
            voice.Stop();
            await Hold("write on screen hello world");
            await Until(()=>Mark()!=null,"voice note");
            var card=(Border)Mark().Content;
            Check(card.BorderThickness==new Thickness(1),"note has an even hairline on every edge");
            var note=(TextBlock)card.Child;
            Check(!recording.Live && !Mark().IsActive,"visible note after releasing the microphone");
            Check(note.Text.TrimEnd('.').Equals("hello world",StringComparison.OrdinalIgnoreCase),"only dictated words appear on the screen");
            int style=Win.GetWindowLong(new System.Windows.Interop.WindowInteropHelper(Mark()).Handle,-20);
            Check((style & 0x08000020)==0x08000020,"nonactivating click-through window styles");
            Active=false;
            await Until(()=>Mark()==null,"annotation cleared on target loss");
            Active=true;
        } finally { voice.Stop(); }
        Check(!recording.Live && !voice.Active,"Stop retires the ambient microphone and ticket");
        Check(!LocalModels.AvailableAttributes(FileAttributes.Offline) &&
            !LocalModels.AvailableAttributes((FileAttributes)0x00040000) &&
            !LocalModels.AvailableAttributes((FileAttributes)0x00400000) &&
            !LocalModels.AvailableAttributes(FileAttributes.ReparsePoint) &&
            LocalModels.AvailableAttributes(FileAttributes.Archive),"deferred or linked model attributes stay out of the reader");
        await Launcher.CheckVoiceSetup(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"only-fixture-"+Guid.NewGuid().ToString("N")+".dat"));
        Console.WriteLine("{0} isolated native orchestration assertions passed",checks);
    }

    [STAThread] static int Main(string[] args) {
        var root=AppDomain.CurrentDomain.BaseDirectory;
        if(args.Length==0 || (args.Length==1 && (args[0]=="--approval-hints" || args[0]=="--auto-loop"))) {
            var name=(args.Length==0?"BATTO-Flow-":args[0]=="--auto-loop"?"BATTO-Auto-":"BATTO-Hints-")+Guid.NewGuid().ToString("N");
            var desk=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0xc7,IntPtr.Zero);
            if(desk==IntPtr.Zero) throw new Win32Exception();
            try {
                using(var child=Private.StartPrivate(typeof(DesktopFlowVerify).Assembly.Location,name,name)) {
                    string log=Path.Combine(root,name+".log");
                    // Synthetic speech can run slowly on busy Windows hosts. Keep each
                    // actual action's deadline, plus an outer stall guard and an absolute cap.
                    var watchdog=System.Diagnostics.Stopwatch.StartNew();long seen=0,lastProgress=0;
                    while(!child.WaitForExit(1000)) {
                        try {
                            using(var trace=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                                long size=trace.Length;if(size>seen){seen=size;lastProgress=watchdog.ElapsedMilliseconds;}
                            }
                        } catch(IOException) { /* no evidence of progress */ }
                        if(watchdog.ElapsedMilliseconds>420000 || watchdog.ElapsedMilliseconds-lastProgress>60000) {
                            child.Kill();child.WaitForExit(3000);
                            throw new TimeoutException("Owned fixture stopped progressing or exceeded its absolute test deadline");
                        }
                    }
                    if(File.Exists(log)) Console.WriteLine(File.ReadAllText(log));
                    string status=Path.Combine(root,name+".status");
                    int exit;
                    return File.Exists(status) && Int32.TryParse(File.ReadAllText(status),out exit) &&
                        (exit==0 || exit==1) ? exit : 1;
                }
            } finally { CloseDesktop(desk); }
        }
        if(args.Length!=1 || !Regex.IsMatch(args[0],@"\ABATTO-(?:Flow|Hints|Auto)-[a-f0-9]{32}\z") ||
           args[0]!=Private.Desk(GetCurrentThreadId())) return 2;
        using(var log=new StreamWriter(Path.Combine(root,args[0]+".log")){AutoFlush=true}) {
            Console.SetOut(log); Console.SetError(log);
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Dispatcher.BeginInvoke(new Action(async () => {
                try { var suite=new DesktopFlowVerify(); if(args[0].StartsWith("BATTO-Auto-",StringComparison.Ordinal)) await suite.AutoLoops(); else if(args[0].StartsWith("BATTO-Hints-",StringComparison.Ordinal)) await suite.ConfirmationHints(); else {await suite.ConfirmationHints();await new DesktopFlowVerify().Run();} app.Shutdown(0); }
                catch(Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(1); }
            }));
            int result=app.Run();
            File.WriteAllText(Path.Combine(root,args[0]+".status"),result.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return result;
        }
    }
}

namespace Batto {
    sealed partial class Launcher {
        sealed class Probe : ICapture {
            readonly Action<byte[],int> receive;
            readonly byte[] frame=new byte[640];
            internal bool Live,Muted;
            internal Probe(Action<byte[],int> callback) { receive=callback; }
            public bool Start() { Live=true; return true; }
            public bool Pump(bool closing=false) {
                if(!Live) return false;
                if(!Muted) for(int i=0;i<frame.Length;i+=2) { frame[i]=10; frame[i+1]=15; }
                receive(frame,frame.Length);
                return true;
            }
            public bool Finish(bool keep) { Live=false; return false; }
            public void Dispose() { Live=false; }
        }
        // A transparent WPF bitmap alone misses a rectangular system backdrop underneath it.
        static void CheckCorners(Window view) {
            view.UpdateLayout();
            var hwnd=new System.Windows.Interop.WindowInteropHelper(view).Handle;
            Require(view.AllowsTransparency && (Win.GetWindowLong(hwnd,-20)&0x80000)!=0,
                    view.Title+" uses per-pixel transparency on its native window");
            int w=(int)Math.Ceiling(view.ActualWidth*1.5), h=(int)Math.Ceiling(view.ActualHeight*1.5);
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(w,h,144,144,System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(view);
            var pixels=new byte[w*h*4];
            bitmap.CopyPixels(pixels,w*4,0);
            Require(pixels[((h/2)*w+w/2)*4+3]>0 &&
                    new[]{0,w-1,w*(h-1),w*h-1}.All(i=>pixels[4*i+3]==0),
                    view.Title+" has four clear corners at 150% with a visible center");
        }
        internal static async Task CheckBackground(DesktopFlowVerify host, Func<string,Task> command) {
            if(Win.GetForegroundWindow()!=IntPtr.Zero) throw new Exception("Private desktop required");
            var launcher=new Launcher(host.Prefs,host);
            try {
                launcher.view.Show();
                await Task.Delay(100);
                CheckCorners(launcher.view);
                var talk=launcher.Get<Button>("Talk");
                var box=(Border)((DockPanel)talk.Parent).Parent;
                var face=(Border)talk.Template.FindName("Face",talk);
                var inset=face.TranslatePoint(new Point(face.ActualWidth,0),box);
                Require(Math.Abs(box.ActualWidth-inset.X-inset.Y)<.6 &&
                        Math.Abs(box.CornerRadius.TopRight-inset.Y-face.CornerRadius.TopRight)<.6,
                        "talk button and search field have concentric corners");
                Require(launcher.tray.Icon!=null && launcher.view.Icon==launcher.Get<Image>("Crest").Source,
                        "tray has an icon and the taskbar uses the panel crest");
                Require(launcher.Get<TextBlock>("Mode").Text=="Mic off" && launcher.Get<TextBlock>("TalkLabel").Text=="Start listening",
                    "a saved Auto preference never looks like a live microphone");
                launcher.ToggleListening();
                Require(!launcher.view.IsVisible && launcher.voice.Active,"explicit start hides launcher and keeps listening");
                await command("hidden");
                var bar=Application.Current.Windows.OfType<Window>().Single(w=>w.IsVisible && w.FindName("State")!=null);
                CheckCorners(bar);
                var move=(Thumb)bar.FindName("MovePill");
                double left=bar.Left,top=bar.Top;
                move.RaiseEvent(new DragStartedEventArgs(34,37){RoutedEvent=Thumb.DragStartedEvent});
                move.RaiseEvent(new DragDeltaEventArgs(-48,-52){RoutedEvent=Thumb.DragDeltaEvent});
                move.RaiseEvent(new DragCompletedEventArgs(-48,-52,false){RoutedEvent=Thumb.DragCompletedEvent});
                Require(bar.Left<left && bar.Top<top && bar.Width>400 && !bar.IsActive,"dragging from crest moves pill without click or activation");
                var frames=new FrameSample();
                for(int n=0;n<2;n++) {
                    bar.UpdateLayout();
                    var glass=(Border)bar.FindName("Glass");
                    frames.Start(()=>glass.RenderTransform.Value.M11);
                    move.RaiseEvent(new DragStartedEventArgs(34,37){RoutedEvent=Thumb.DragStartedEvent});
                    move.RaiseEvent(new DragCompletedEventArgs(0,0,false){RoutedEvent=Thumb.DragCompletedEvent});
                    await Task.Delay(300);
                    frames.Report(n==0 ? "Shrink" : "Expand");
                    Require(n==0 ? bar.Width==bar.Height && bar.Width<60 : bar.Width>400,"crest toggles compact size");
                    Require(glass.CornerRadius.TopLeft==glass.ActualHeight/2,"compact and normal glass use half-height caps");
                    Require(launcher.voice.ListeningNow && !bar.IsActive,"changing pill size preserves capture");
                }
                host.Palette=launcher;
                bar.Left=SystemParameters.WorkArea.Left+12;
                bar.Top=SystemParameters.WorkArea.Top+12;
                double savedLeft=bar.Left,savedTop=bar.Top,savedWidth=bar.Width;
                double savedPanelWidth=launcher.view.Width;
                var transition=launcher.Get<Border>("Transition");
                var sheet=launcher.Get<Border>("PanelSurface");
                var body=launcher.Get<DockPanel>("LauncherBody");
                bool ghost=false;
                EventHandler checkLayers=(s,e)=>{
                    if(transition.IsVisible && body.Opacity>0 &&
                        (transition.Background!=null || !sheet.RenderTransform.Value.IsIdentity))ghost=true;
                };
                System.Windows.Media.CompositionTarget.Rendering+=checkLayers;
                var cap=(Border)bar.FindName("Glass");
                move.RaiseEvent(new DragStartedEventArgs(34,37){RoutedEvent=Thumb.DragStartedEvent});
                move.RaiseEvent(new DragCompletedEventArgs(0,0,false){RoutedEvent=Thumb.DragCompletedEvent});
                await Task.Delay(95);
                double openingWidth=bar.Width*cap.RenderTransform.Value.M11;
                frames.Start(()=>sheet.RenderTransform.Value.M11);
                move.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=Control.MouseDoubleClickEvent});
                if(launcher.cancelMorph!=null) {
                    Require(Math.Abs(savedPanelWidth*sheet.RenderTransform.Value.M11-openingWidth)<.1,
                        "double click continues from the visible pill width");
                    Require(!bar.IsVisible && launcher.Get<Border>("Transition").IsVisible &&
                        launcher.Get<FrameworkElement>("TransitionLive").IsVisible,"motion uses a single marked surface");
                    var origin=sheet.RenderTransform.Value;
                    await Task.Delay(105);
                    Require(launcher.cancelMorph==null || sheet.RenderTransform.Value!=origin,"transition advances toward the launcher");
                }
                await Task.Delay(420);
                frames.Report("Panel opening");
                Require(!ghost,"no second launcher behind the moving glass");
                Require(launcher.view.IsVisible && !bar.IsVisible && launcher.voice.ListeningNow,"double click leaves a single live launcher");
                Require(launcher.Get<TextBlock>("Mode").Text=="Mic on · Auto","live Auto state shown in the panel");
                Require(launcher.Get<Button>("CollapsePill").IsVisible,"return to pill is available while listening");
                frames.Start(()=>sheet.RenderTransform.Value.M11);
                launcher.Tap("CollapsePill");
                await Task.Delay(420);
                frames.Report("Panel closing");
                System.Windows.Media.CompositionTarget.Rendering-=checkLayers;
                Require(!ghost,"no ghost while collapsing to a distant pill");
                Require(!launcher.view.IsVisible && bar.IsVisible && !bar.IsActive && launcher.voice.ListeningNow,
                    "collapse returns to one nonactivating live pill");
                Require(Math.Abs(savedLeft-bar.Left)<1 && Math.Abs(savedTop-bar.Top)<1 && savedWidth==bar.Width,"collapse preserves pill placement");
                host.Self=false;
                await command("collapsed");
                move.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=Control.MouseDoubleClickEvent});
                await Task.Delay(420);
                launcher.view.WindowState=WindowState.Minimized;
                await Task.Delay(120);
                Require(!launcher.view.IsVisible && launcher.voice.ListeningNow,"minimize hides the panel and keeps listening");
                host.Self=false;
                await command("minimized");
                launcher.ShowResults("");
                Require(launcher.view.WindowState==WindowState.Normal,"tray restores a minimized launcher");
                launcher.Tap("Hide");
                Require(!launcher.view.IsVisible && launcher.voice.Active,"manual tray hide preserves listening");
                await command("hidden again");
                await host.VerifyLauncher(launcher,launcher.handle,launcher.voice);
                Require(launcher.view.IsVisible && launcher.category=="Websites" && launcher.rows.SelectedIndex==-1,
                        "voice opens the website chooser without picking a row");
                Require(launcher.tray.Text.Contains("Mic on") && launcher.Get<TextBlock>("TalkLabel").Text=="Stop listening","live state in tray and launcher");
                Require(!launcher.tray.ContextMenu.MenuItems[2].Visible,"only one Stop choice while listening");
                launcher.tray.ContextMenu.MenuItems[3].PerformClick();
                Require(!launcher.voice.Active && launcher.tray.ContextMenu.MenuItems[2].Visible,"tray Stop ends background listening");
                launcher.ShowResults(""); launcher.Tap("Hide");
                Require(!launcher.voice.Active && !launcher.tray.Text.Contains("Mic on"),"hide cannot restart stopped microphone");
                launcher.ShowResults("");
                launcher.Tap("CollapsePill");
                await Task.Delay(420);
                Require(!launcher.view.IsVisible && bar.IsVisible && !launcher.voice.Active &&
                    ((TextBlock)bar.FindName("State")).Text=="Mic off","idle collapse never starts capture");
                move.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=Control.MouseDoubleClickEvent});
                await Task.Delay(420);
                Require(launcher.view.IsVisible && !bar.IsVisible && !launcher.voice.Active &&
                        launcher.cancelMorph==null && ((Grid)launcher.view.Content).IsHitTestVisible && launcher.view.Opacity==1,
                        "idle pill expands to one interactive launcher");
                launcher.Tap("CollapsePill");
                launcher.ShowResults("");
                await Task.Delay(350);
                Require(launcher.view.IsVisible && !bar.IsVisible && launcher.cancelMorph==null &&
                    sheet.Opacity==1 && body.Opacity==1 && sheet.Clip==null && sheet.RenderTransform.Value.IsIdentity &&
                    !transition.IsVisible,"reopen interrupts collapse without a late hide");
                host.Self=false;
                launcher.ShowResults("");
                launcher.Tap("Talk");
                Require(launcher.voice.Active && !launcher.view.IsVisible,"mic button starts saved hands-free mode");
                launcher.ShowResults("");
                launcher.Press(System.Windows.Input.Key.Escape);
                Require(!launcher.voice.Active,"Esc ends reopened session");
                launcher.ToggleListening();
                bool handled=false;
                launcher.Hotkey(launcher.handle,0x02B1,IntPtr.Zero,IntPtr.Zero,ref handled);
                Require(!launcher.voice.Active,"session change retires capture");
            } finally {launcher.view.Close();}
        }
        internal static async Task CheckVoiceSetup(string path) {
            if(File.Exists(path) || Win.GetForegroundWindow()!=IntPtr.Zero) throw new Exception("Private desktop required");
            var launcher=new Launcher(new Preferences(path));
            try {
                launcher.view.Show();
                await Task.Delay(180);
                var sheet=launcher.Get<Border>("PanelSurface");
                if (!SystemParameters.HighContrast) {
                    launcher.Prefs.Theme=1;
                    launcher.voice.RefreshTheme();
                    var day=sheet.Background;
                    launcher.Prefs.Theme=2;
                    launcher.voice.RefreshTheme();
                    Require(day is System.Windows.Media.ImageBrush && sheet.Background is System.Windows.Media.ImageBrush &&
                        day!=sheet.Background,"launcher switches between two refracted surfaces");
                    launcher.Prefs.Theme=0;
                    launcher.voice.RefreshTheme();
                }
                var initialWidth=launcher.view.Width;
                DesktopFlowVerify.Drag(launcher.view,-85);
                CheckCorners(launcher.view);
                Require(launcher.view.Width<initialWidth,"launcher grip scales the real panel");
                launcher.voice.ZoomLauncher(0);
                Require(launcher.view.Width==initialWidth,"launcher zoom resets");
                launcher.Settings();
                launcher.view.UpdateLayout();
                var mode=launcher.Get<RadioButton>("HoldMode");
                var group=(Border)((FrameworkElement)mode.Parent).Parent;
                var choice=(Border)mode.Template.FindName("Pill",mode);
                Require(choice.CornerRadius.TopLeft==group.CornerRadius.TopLeft-choice.TranslatePoint(new Point(),group).Y,
                        "settings selection follows measured inset");
                long clock=0;
                Probe probe=null;
                int starts=0;
                launcher.micCheck=new MicrophoneCheck(onFrame=>{
                    starts++;
                    return probe=new Probe(onFrame);
                },()=>clock);
                launcher.RefreshVoiceSetup();
                Require(launcher.Get<Button>("FindLocalModels").IsEnabled && starts==0,"browse models before the first mic test");
                var scroll=launcher.Get<ScrollViewer>("VoicePanel");
                launcher.Tap("GoToModels");
                launcher.view.UpdateLayout();
                Require(scroll.VerticalOffset>0 && starts==0,"Models shortcut opens setup without recording");
                var potion=launcher.Get<CheckBox>("UsePotion");
                var needle=launcher.Get<CheckBox>("UseNeedle");
                if(Intent.Available)
                    Require(launcher.potionStartup!=null && await launcher.potionStartup && starts==0 && !launcher.voice.Active,
                        "bundled Potion ready on first launch without setup or microphone");
                else Require(launcher.potionStartup==null,"source build without Potion starts offline");
                Require(potion.IsChecked==Intent.Available && needle.IsChecked==Needle.Available,"show bundled models before microphone setup");
                if(Intent.Available || Needle.Available) {
                    launcher.Tap("TestModels");
                    for(int i=0;i<160 && launcher.checkingModel;i++) await Task.Delay(40);
                    string result=launcher.Get<TextBlock>("ModelTestStatus").Text;
                    Require(!launcher.checkingModel && starts==0 && (!Intent.Available || result.Contains("Potion found Calculator"))
                        && (!Needle.Available || result.Contains("Needle found the reply field")),"real local samples use no microphone");
                    potion.IsChecked=needle.IsChecked=false;
                    launcher.Tap("TestModels");
                    Require(launcher.Get<TextBlock>("ModelTestStatus").Text.Contains("Select a model"),"both models can be disabled");
                    potion.IsChecked=Intent.Available;
                    needle.IsChecked=Needle.Available;
                }
                launcher.view.UpdateLayout();
                Require(scroll.ViewportHeight>0 && scroll.ScrollableHeight>=0,"real WPF voice setup uses a bounded scroll pane");
                launcher.Tap("TestMicrophone");
                Require(probe.Live && launcher.micCheck.Running && !launcher.voice.Active &&
                    !launcher.Get<Button>("FindLocalModels").IsEnabled,"test is explicit and not a command capture");
                for(int i=0;i<3;i++) launcher.MicStep(launcher.micCheck.Tick);
                clock=3100;
                launcher.MicStep(launcher.micCheck.Tick);
                Require(!probe.Live && launcher.Get<Button>("FindLocalModels").IsEnabled &&
                    launcher.Get<TextBlock>("MicCheckStatus").Text.Contains("Microphone off"),"positive mic check closes input before optional model selection");
                Require(!File.Exists(path),"mic check did not save or enable new settings");
                scroll.ScrollToEnd();
                launcher.view.UpdateLayout();
                var content=(System.Windows.Media.Visual)launcher.view.Content;
                int width=(int)Math.Ceiling(((FrameworkElement)content).ActualWidth);
                int height=(int)Math.Ceiling(((FrameworkElement)content).ActualHeight);
                if(width>0 && height>0) {
                    var preview=new System.Windows.Media.Imaging.RenderTargetBitmap(width,height,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                    preview.Render(content);
                    var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
                    png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(preview));
                    using(var stream=new FileStream(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"BATTO-Voice-Setup-Preview.png"),FileMode.Create))
                        png.Save(stream);
                }
                bool published=false, duplicateRead=false;
                using(var release=new System.Threading.ManualResetEventSlim(false)) {
                    var work=launcher.ReadModel(()=>{ if(!release.Wait(2000)) throw new TimeoutException(); return 1; },
                        ignored=>published=true,"Fixture model read.");
                    try {
                        launcher.Tap("PrivacyTab");
                        launcher.Tap("VoiceTab");
                        Require(!launcher.Get<Button>("FindLocalModels").IsEnabled,
                            "returning to Voice cannot start another model read while one is in flight");
                        await launcher.ReadModel(()=>{duplicateRead=true; return 2;},ignored=>published=true,"Fixture duplicate.");
                    } finally { release.Set(); }
                    await work;
                }
                Require(!published && !duplicateRead && launcher.Get<Button>("FindLocalModels").IsEnabled,
                    "retired model results do not reappear; a fresh explicit check is available");
                launcher.Tap("TestMicrophone");
                launcher.Press(System.Windows.Input.Key.Escape);
                Require(!probe.Live && launcher.Get<Button>("FindLocalModels").IsEnabled,"Esc closes input without blocking model setup");
                launcher.Tap("TestMicrophone");
                probe.Muted=true;
                clock+=3100;
                launcher.MicStep(launcher.micCheck.Tick);
                Require(!probe.Live && launcher.Get<Button>("FindLocalModels").IsEnabled &&
                    launcher.Get<TextBlock>("MicCheckStatus").Text.Contains("No clear input"),"no signal still permits model setup");
                launcher.Tap("TestMicrophone");
                launcher.Tap("PrivacyTab");
                Require(!probe.Live && !launcher.voice.Active,"leaving Voice settings shuts the input off");
            } finally { launcher.view.Close(); }
        }
    }
}
