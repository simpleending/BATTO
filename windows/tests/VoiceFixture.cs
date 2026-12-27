// Compiled only for an explicit private-desktop test. No microphone, system
// hotkeys, sent key events, profile settings or application launches.
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Batto;

sealed partial class Private : IVoiceHost {
    public bool Self { get { return false; } }
    public Preferences Prefs { get; private set; }
    public bool SessionEvents { get { return true; } }
    public IWindowScope Foreground() { return this; }
    public bool Register(int id,uint modifiers,uint key) { return true; }
    public void Unregister(int id) {}
    public void Status(string text) { Console.WriteLine("Status "+text); }
    public void Settings(Item item) { throw new Exception("Unexpected settings"); }
    public void Library(Kind kind,string draft) { throw new Exception("Unexpected draft"); }
#if SCROLL_PAGE_SPEECH
    // A callback may run on a detached dispatcher continuation. Record and
    // fail in the awaited fixture so the private browser is closed first.
    int unexpectedResults;
    public void ShowResults(string message,bool spoken,bool sites) { unexpectedResults++; }
#else
    public void ShowResults(string message,bool spoken,bool sites) { throw new Exception("Unexpected results"); }
#endif
    string expectedUrl;
    public void OpenApp(Item item,string originalApp) {
        if(expectedUrl==null || originalApp!=App || item.Kind!=Kind.Address)throw new Exception("Unexpected launch");
        var target=Launcher.Destination(Prefs.Catalog,item,originalApp);
        if(target==null || target.UseShellExecute || target.Arguments!=expectedUrl ||
            !target.FileName.EndsWith("\\"+App+".exe",StringComparison.OrdinalIgnoreCase))
            throw new Exception("Destination or original browser changed");
        Console.WriteLine("PASS intercepted "+App+" navigation "+target.Arguments);
        expectedUrl=null;
    }
    public Target TakeBrowser() { throw new Exception("Unexpected palette"); }
    public bool Down(int key) {
#if SCROLL_SPEECH
        const int modifier=18; // Synthetic default Alt+B, no global input.
#else
        const int modifier=17;
#endif
        return key==27 ? escape : held && (key==Prefs.Keys[2].Code || key==modifier);
    }
    bool held,escape;
    Voice voice;
    Synthetic mic;
    byte[] next;
    Stopwatch press=new Stopwatch();
    public ICapture Recorder(Action<byte[],int> audio) {
        if(mic!=null && mic.Live)throw new Exception("Double capture");
        return mic=new Synthetic(this,audio);
    }
    sealed class Synthetic : ICapture {
        readonly Private test;
        readonly Action<byte[],int> send;
        readonly byte[] block=new byte[640];
        readonly Stopwatch pace=new Stopwatch();
        byte[] data;
        int index;
        internal bool Live,Done;
#if SCROLL_SPEECH
        internal int Supplied;
#endif
        internal Synthetic(Private owner,Action<byte[],int> write){test=owner;send=write;}
        public bool Start(){
            Live=true;
            if(test.next!=null) {
                Feed(test.next);
                Console.WriteLine("Simulated press to first accepted frame {0:F2} ms",test.press.Elapsed.TotalMilliseconds);
                test.next=null;
            }
            return true;
        }
        internal void Feed(byte[] pcm){
            if(!Live)throw new Exception("Inactive");
            data=pcm;index=0;Done=false;pace.Restart();Pump();
        }
        public bool Pump(bool closing=false){
            if(!Live)throw new Exception("Closed input");
            if(data==null)return true;
            while(index*20<=pace.ElapsedMilliseconds && !Done) {
                int offset=index++*640;
                Array.Clear(block,0,640);
                if(offset<data.Length)Buffer.BlockCopy(data,offset,block,0,Math.Min(640,data.Length-offset));
#if SCROLL_SPEECH
                int valid=Math.Min(640,data.Length-offset);
                send(block,valid);Supplied+=valid;
                Done=Supplied==data.Length;
#else
                send(block,640);
                Done=index*640>=data.Length+19200;
#endif
            }
            return true;
        }
        public bool Finish(bool keep) { Live=false; return keep; }
        public void Dispose(){Live=false;}
    }
    string Label() {
        var view=Application.Current.Windows.Cast<Window>().FirstOrDefault(w=>w.Title=="BATTO · Voice"&&w.IsVisible);
        return view==null?"":((TextBlock)view.FindName("State")).Text;
    }
    async Task Until(Func<bool> check,string name) {
        for(int i=0;i<400;i++){ if(check())return;await Task.Delay(20); }
        throw new Exception(name+" timeout, status "+Label());
    }
    async Task CheckPage(string focus,int scroll) {
        if(Label().Contains("unverified"))throw new Exception("No provider acknowledgement");
        var p=await Task.Run(()=>Proof());
        Console.WriteLine("Page "+p+" HUD "+Label());
        if(!p.EndsWith("-0-0")||p.Split('-')[1]!=focus||Math.Sign(int.Parse(p.Split('-')[2]))!=scroll)
            throw new Exception("Unexpected page");
    }
    async Task Say(string phrase) {
        Console.WriteLine("Spoken "+phrase);
        mic.Feed(Verify.Spoken(phrase));
        await Until(()=>mic.Done,"audio");
        await Task.Delay(240);
        if(!mic.Live||!voice.Active||Label()=="")throw new Exception("Missing visible session");
    }
    async Task SwitchDuringSpeech() {
        Prefs=new Preferences("unused"){Voice=true,Auto=true,Mode=ListenMode.Always};
        if(App=="firefox" || App=="brave")Prefs.Catalog.AddTestBrowser(App,Environment.GetEnvironmentVariable("BATTO_TEST_BROWSER"));
        voice=new Voice(this);
        try {
            var initial=await Task.Run(()=>Proof());
            voice.Listen();
            await Say("circle here");
            Func<bool> visible=()=>Application.Current.Windows.Cast<Window>().Any(w=>w.Title=="BATTO · Annotation" && w.IsVisible);
            await Until(visible,"screen circle");
            await Task.Run((Action)SwitchFixtureTab);
            await Until(()=>!visible(),"annotation removed on tab change");
            await Task.Run((Action)SwitchFixtureTab);
            await Task.Delay(500);
            if(initial!=await Task.Run(()=>Proof()))throw new Exception("Mark edited original page");
            Console.WriteLine("PASS mark removed on tab change without editing");
            mic.Feed(Verify.Spoken("scroll down"));
            await Until(()=>Label()=="Listening for a command","onset");
            await Task.Run((Action)SwitchFixtureTab);
            await Task.Delay(350);
            await Until(()=>mic.Done,"end of speech");
            await Task.Delay(300);
            await CheckPage("blank",0);
            await Task.Run((Action)SwitchFixtureTab);
            await Task.Delay(500);
            if(!mic.Live||initial!=await Task.Run(()=>Proof()))throw new Exception("Speech followed tab");
            Console.WriteLine("PASS tab switch during speech, neither page changed");
            await Say("open the python subreddit");
            await Until(()=>Label()=="www.reddit.com/r/python/","bound address review");
            await Task.Run((Action)SwitchFixtureTab);
            await Until(()=>Label()=="Always listening","changed tab retires address");
            await Say("yes");
            await CheckPage("blank",0);
            await Task.Run((Action)SwitchFixtureTab);
            await Task.Delay(400);
            if(initial!=await Task.Run(()=>Proof()))throw new Exception("Address crossed tabs");
            Console.WriteLine("PASS pending URL dropped on tab change, stale yes inert");
            {
                var original=await Task.Run(()=>{
                    var u=Batto.Page.Client;
                    return (NativeUI.IUIAutomationSelectionItemPattern)u.ElementFromHandle(Hwnd).FindFirst(
                        NativeUI.TreeScope.TreeScope_Descendants,u.CreateAndCondition(u.CreatePropertyCondition(30003,50019),
                            u.CreatePropertyCondition(30079,true))).GetCurrentPattern(10010);
                });
                await Say("move one tab to the right");
                await Task.Delay(500);
                if(await Task.Run(()=>original.CurrentIsSelected!=0))throw new Exception("Next tab did not switch, status "+Label());
                await Say("go back a tab");
                await Task.Delay(500);
                if(await Task.Run(()=>original.CurrentIsSelected==0) || initial!=await Task.Run(()=>Proof()))throw new Exception("Previous tab did not restore original, status "+Label());
                Console.WriteLine("PASS explicit next and previous tab without Auto prompts");
                await Say("close this tab");
                await Until(()=>Label()=="Close this tab?","close review in Auto");
                await Task.Run((Action)SwitchFixtureTab);
                await Until(()=>Label()=="Always listening","changed tab retires close");
                await Say("yes");
                await Task.Run((Action)SwitchFixtureTab);
                await Task.Delay(400);
                if(initial!=await Task.Run(()=>Proof()))throw new Exception("Stale close reached another tab");
                Console.WriteLine("PASS stale yes cannot close a different tab");
                await Say(App=="chrome" ? "new tab in chrome" : "open a new tab in "+browser);
                await Task.Delay(600);
                await Task.Run(()=>{
                    var u=Batto.Page.Client;
                    var tabs=u.ElementFromHandle(Hwnd).FindAll(NativeUI.TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30003,50019));
                    int old=0,selected=0;
                    for(int i=0;i<tabs.Length;i++) {
                        var tab=tabs.GetElement(i);
                        if(tab.CurrentName.StartsWith("BATTO isolated navigation"))old++;
                        else if(((NativeUI.IUIAutomationSelectionItemPattern)tab.GetCurrentPattern(10010)).CurrentIsSelected!=0)selected++;
                    }
                    if(tabs.Length!=3 || old!=2 || selected!=1)throw new Exception("New tab count "+tabs.Length+" existing "+old+" newly selected "+selected);
                    var docs=u.ElementFromHandle(Hwnd).FindAll(NativeUI.TreeScope.TreeScope_Descendants,u.CreateAndCondition(u.CreatePropertyCondition(30003,50030),u.CreatePropertyCondition(30022,false)));
                    for(int i=0;i<tabs.Length;i++) {
                        var tab=tabs.GetElement(i);
                        if(((NativeUI.IUIAutomationSelectionItemPattern)tab.GetCurrentPattern(10010)).CurrentIsSelected!=0)
                            Console.WriteLine("Owned blank tab "+tab.CurrentName+", visible documents "+docs.Length);
                    }
                });
                Console.WriteLine("PASS Always + Auto opened one new tab and preserved both original fixture tabs");
                verifiedNewTab=true;
                using(var target=new Target(this)) {
                    if(!Active || !await Task.Run(()=>target.Pin()))throw new Exception("Cannot bind owned new tab, active="+Active);
                }
                voice.Diagnostics.Enable(true);
                await Say("close out this tab");
                await Until(()=>Label()=="Close this tab?","new tab review");
                await Say("no");
                await Until(()=>Label()=="Always listening","close declined");
                if(!Active)throw new Exception("Declining close moved the browser");
                await Say("close this tab");
                await Until(()=>Label()=="Close this tab?","retry close");
                await Say("yesterday");
                await Until(()=>Label()=="Close this tab?","unclear reply preserves proposal");
                if(!Active)throw new Exception("Unclear reply acted");
                var privateReport=voice.Diagnostics.Describe();
                if(!privateReport.Contains("Audio window") || privateReport.IndexOf("yesterday",StringComparison.OrdinalIgnoreCase)>=0)
                    throw new Exception("Fixture report must show timing and never include dictated text");
                voice.Diagnostics.Enable(false);
                if(voice.Diagnostics.Describe()!="")throw new Exception("Disabling troubleshooting did not clear its data");
                Console.WriteLine("PASS isolated spoken reply reported numeric diagnostics only; disabling cleared all data");
                await Say("confirm close tab");
                await Task.Delay(600);
                verifiedNewTab=false;
                await Task.Run((Action)SwitchFixtureTab);
                await Task.Run((Action)SwitchFixtureTab);
                Console.WriteLine("PASS approved close left both original tabs intact");
                await Task.Delay(350);
                await Say("close this tab");
                await Until(()=>Label()=="Close this tab?","close one of two");
                await Say("yes");
                await Until(()=>Label()=="Close this tab?","generic yes cannot close a tab");
                await Say("confirm close tab");
                await Task.Delay(500);
                using(var last=new Target(this)) {
                    if(!await Task.Run(()=>last.Pin() && last.Locate(Guided.Parse("show tabs")).Count==1 && !last.CloseTab(null)))
                        throw new Exception("Last-tab guard failed");
                }
                Console.WriteLine("PASS final tab cannot be closed");
            }
        } finally {voice.Stop();}
    }
    async Task VoiceTest() {
        await Task.Run((Action)Batto.Page.Prepare);
        Prefs=new Preferences("unused"){Voice=true,Auto=true,Wake="hello atlas"};
        voice=new Voice(this);
        // The window title can precede the accessibility tree on a fresh browser profile.
        for(int n=0;;n++){
            if(await Task.Run(()=>Proof()!="unavailable" && Batto.Page.Read(this)!=null))break;
            if(n>=40)throw new Exception("Fixture document not ready for voice");
            await Task.Delay(150);
        }
        try {
            foreach(string phrase in new[]{"scroll down","focus composer","scroll up","focus search"}) {
                string error;
                bool single=phrase.StartsWith("scroll");
                if(!Prefs.Keys.Set(2,single?new BindingKey(0x77):new BindingKey('G',2),out error))throw new Exception(error);
                Console.WriteLine("Activation "+Prefs.Keys[2]);
                held=true;
                next=Verify.Spoken(phrase);
                press.Restart();
                voice.Start(Prefs.Keys[2].Code,false);
                await Until(()=>mic!=null&&mic.Done,"early capture");
                if(!voice.Active||!mic.Live||!Label().StartsWith("Listening"))throw new Exception("Early commit");
                held=false;
                await Until(()=>!voice.Active,"release");
                if(mic.Live)throw new Exception("Release left microphone open");
                await Task.Delay(80);
                await CheckPage(phrase=="scroll down"?"blank":phrase=="focus search"?"search":"composer",
                    phrase=="scroll down"||phrase=="focus composer"?1:0);
            }
            Prefs.Auto=false;
            foreach (var reply in new[]{"no","yes"}) {
                foreach (var text in new[]{"focus composer",reply}) {
                    held=true; next=Verify.Spoken(text);
                    var prior=mic;
                    press.Restart();
                    voice.Start(Prefs.Keys[2].Code,false);
                    await Until(()=>mic!=prior && mic.Done,"held "+text);
                    held=false;
                    await Until(()=>!mic.Live,"released "+text);
                    if (text=="focus composer") await Until(()=>Label()=="Focus composer?","focus preview");
                }
                await Until(()=>!voice.Active,"answered "+reply);
                if(reply=="no" && Label()!="Canceled.")throw new Exception("Unexpected negative reply status: "+Label());
                await CheckPage(reply=="yes"?"composer":"search",0);
            }
            Prefs.Auto=true;
            Prefs.Mode=ListenMode.Wake;
            voice.Listen();
            await Say("scroll down");
            await CheckPage("composer",0);
            await Say("hello atlas scroll down");
            await CheckPage("composer",1);
            await Say("hello atlas");
            if(!Label().StartsWith("Ready for one"))throw new Exception("Missing wake");
            await Say("focus search");
            await CheckPage("search",1);
            await Say("hello atlas focus composer");
            await CheckPage("composer",1);
            await Say("scroll up");
            await CheckPage("composer",1);
            await Say("hello atlas");
            await Until(()=>Label().StartsWith("Say"),"wake expiry");
            await Say("scroll up");
            await CheckPage("composer",1);
            voice.Stop();
            if(mic.Live||voice.Active)throw new Exception("Stop failed");
            Prefs.Mode=ListenMode.Always;
            voice.Listen();
            var before=int.Parse((await Task.Run(()=>Proof())).Split('-')[2]);
            await Say("a little more up");
            await CheckPage("composer",1);
            int delta=before-int.Parse((await Task.Run(()=>Proof())).Split('-')[2]);
            if(delta<=0||delta>120)throw new Exception("Small step mismatch");
            await Say("scroll up");
            await CheckPage("composer",0);
            await Say("jump to the search field");
            await CheckPage("search",0);
            await Say("put the cursor in the reply field");
            await CheckPage("composer",0);
            await Say("send it");
            await CheckPage("composer",0);
            Prefs.Auto=false;
            await Say("focus search");
            await CheckPage("composer",0);
            await Say("no");
            await Until(()=>Label()=="Always listening","spoken no drops the preview");
            await CheckPage("composer",0);
            await Say("focus search");
            await Until(()=>Label()=="Focus search?","new preview");
            await Say("yes");
            await Until(()=>Label()=="Always listening","spoken yes accepts preview");
            await Task.Delay(250);
            await CheckPage("search",0);
            Prefs.Auto=true;
            await Say("focus composer");
            await CheckPage("composer",0);
            await Say("scroll down");
            await CheckPage("composer",1);
            var first=int.Parse((await Task.Run(()=>Proof())).Split('-')[2]);
            await Say("a little more");
            await CheckPage("composer",1);
            var extra=int.Parse((await Task.Run(()=>Proof())).Split('-')[2])-first;
            if(extra<=0 || extra>120)throw new Exception("Follow-up must nudge the same page");
            await Say("focus search");
            await CheckPage("search",1);
            Console.WriteLine("PASS hands-free film sequence, first "+first+" px then "+extra+" px and focus");
            foreach(var pair in new[]{"open the python subreddit|www.reddit.com/r/python/","open example dot com slash about|example.com/about"}) {
                var parts=pair.Split('|');
                await Say(parts[0]);
                await Until(()=>Label()==parts[1],"display exact address");
                expectedUrl="https://"+parts[1];
                await Say("confirm open link");
                await Until(()=>expectedUrl==null && Label()=="Always listening","only reviewed URL");
                await CheckPage("search",1);
            }
            escape=true;
            await Until(()=>!voice.Active,"Escape");
            if(mic.Live||Label()!="")throw new Exception("Esc left capture active");
            Console.WriteLine("PASS immediate capture, wake only, combined, no wake, one command, continuous, preview, confirm, Stop and Esc");
        } finally {voice.Stop();}
    }
}

namespace Batto {
    // Fixture-only adapter: production owns the target, recognizer continuation, expiry,
    // dispatcher/UI, one-shot action and fake host's captured execution. No resource is shared.
    sealed partial class Voice {
        internal async Task TestFinishRecognition(Transcript final,bool reply){
            if(!handsFree || !hud.Visible || !app.SessionEvents)throw new InvalidOperationException();
            if(reply!=(pending!=null))throw new InvalidOperationException("fixture reply state");
            if(turn==null)turn=new Target(app.Foreground());
            var current=turn;approvalCapture=reply;endpoint=SoundGate.FullSilenceMs;
            speech=new SpeechTurn(new string[0],current.Cancellation,current.Pin,reply ? Task.FromResult(true) : null,"",null,RecoveryScope.None,null,input=>{var b=new byte[4096];while(input.Read(b,0,b.Length)>0){}return final;});
            var synthetic=new byte[6400];speech.Audio.Write(synthetic,0,synthetic.Length);
            await Recognize(current);
        }
    }
}
