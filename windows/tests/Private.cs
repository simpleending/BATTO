// Explicit integration test only. No activation, keyboard injection, remote debugging or personal profile.
// A private desktop has no OS foreground. Only the test process's own browser window may stand in for that gate.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using NativeUI;
using Batto;

sealed partial class Private : IWindowScope {
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateDesktop(string n,IntPtr p,IntPtr q,uint flags,uint rights,IntPtr attr);
    [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr d);
    [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint tid);
    [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(IntPtr obj,int n,StringBuilder buf,int len,out int needed);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder text,int n);
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int message,int w,int l);
    delegate bool Callback(IntPtr h,IntPtr data);
    [DllImport("user32.dll")]static extern bool EnumDesktopWindows(IntPtr d,Callback cb,IntPtr data);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Start {
        public int size; public string reserved,desktop,title;
        public int x,y,w,h,cx,cy,fill,flags; public short show,cb;
        public IntPtr res,stdin,stdout,stderr;
    }
    [StructLayout(LayoutKind.Sequential)] struct Info { public IntPtr process,thread; public int pid,tid; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string app,StringBuilder args,IntPtr a, IntPtr b,bool inherit,uint flag,IntPtr env,string cwd,ref Start s,out Info p);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    internal static string Desk(uint tid) {
        var buf=new StringBuilder(256); int bytes;
        if (!GetUserObjectInformation(GetThreadDesktop(tid),2,buf,512,out bytes))return "";
        return buf.ToString();
    }
    internal static Process StartPrivate(string exe,string tail,string name) {
        var start=new Start{size=Marshal.SizeOf(typeof(Start)),desktop=name};
        Info info;
        if(!CreateProcess(exe,new StringBuilder("\""+exe+"\" "+tail),IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,Root,ref start,out info))
            throw new System.ComponentModel.Win32Exception();
        try {return Process.GetProcessById(info.pid);}
        finally {CloseHandle(info.process);CloseHandle(info.thread);}
    }
    public IntPtr Hwnd {get; private set;}
    public int Pid {get; private set;}
    public bool Browser {get{return true;}}
    public string App {get{return browser=="edge"?"msedge":browser=="chromium"?"chrome":browser;}}
    string desktop;
    volatile bool verifiedNewTab;
    static string browser, mode;
    public bool Active {get{
        int pid;
        uint tid=Win.GetWindowThreadProcessId(Hwnd,out pid);
        if(tid==0||pid!=Pid||Desk(tid)!=desktop||Win.GetForegroundWindow()!=IntPtr.Zero)return false;
        var title=new StringBuilder(200);
        GetWindowText(Hwnd,title,200);
        return title.ToString().StartsWith("BATTO isolated navigation",StringComparison.Ordinal) ||
            (verifiedNewTab && mode=="tabs" && (title.ToString().StartsWith("New tab",StringComparison.OrdinalIgnoreCase) ||
                (browser=="firefox" && title.ToString()=="Mozilla Firefox")));
    }}
    public bool Focused(IUIAutomationElement document, IUIAutomationElement editor) {
        if(!Active || editor.CurrentHasKeyboardFocus==0)return false;
        var u=Page.Client;
        var matches=document.FindAll(TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30008,true));
        return matches.Length==1 && u.CompareElements(editor,matches.GetElement(0))!=0;
    }
    string Proof() {
        if (!Active)throw new Exception("Scope lost");
        var u=Page.Client;
        var labels=u.ElementFromHandle(Hwnd).FindAll(TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30003,50020));
        for(int i=0;i<labels.Length;i++) {
            var label=labels.GetElement(i).CurrentName;
            if(label!=null && label.StartsWith("proof-"))return label;
        }
        return "unavailable";
    }
    async Task Test() {
        await Task.Run((Action)Page.Prepare);
        if(Intent.Available) {
            Intent.KeepReady(true);
            if(!await Task.Run(()=>Intent.Probe(CancellationToken.None)))throw new Exception("Potion startup failed");
        }
        var catalog=new Catalog();
        var commands=Speech.Commands(catalog);
        var hud=new Overlay();
        hud.Show("Local benchmark", "Synthetic speech   ·   Microphone off");
        await Task.Delay(250);
        for(int n=0;n<15;n++){ if(await Task.Run(()=>Proof())!="unavailable")break; await Task.Delay(120); }
        Console.WriteLine("Initial "+await Task.Run(()=>Proof()));
        int acknowledgements=0;
        const int trials=24;
        for(int trial=0;trial<trials;trial++) {
            int i=trial%4;
            using(var t=new Target(this)) {
                var audio=Verify.Spoken(Speed.Phrases[i]);
                int endSample=audio.Length;
                while(endSample>2 && Math.Abs((int)BitConverter.ToInt16(audio,endSample-2))<400)endSample-=2;
                Array.Resize(ref audio,Math.Min(audio.Length,endSample+2560));
                var time=Stopwatch.StartNew();
                var bound=await Task.Run(()=>t.Pin());
                Console.WriteLine("Bound {0} composer={1} search={2} valid={3} ms={4}",bound,t.HasEditor,t.HasSearch,t.Valid,time.ElapsedMilliseconds);
                if (!bound)throw new Exception("Missing initial document");
                var speech=new LiveSpeech(commands,t.Cancellation);
                time.Restart();
                for(int p=0;p<audio.Length;p+=640) {
                    int n=Math.Min(640,audio.Length-p);
                    int delay=(p+n)/32-(int)time.ElapsedMilliseconds;
                    if(delay>0)await Task.Delay(delay);
                    speech.Write(audio,p,n);
                }
                time.Restart();
                long stamp=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var result=await speech.Finish();
                var row=result!=null&&result.Clear?catalog.Exact(result.Text):null;
                long recognized=time.ElapsedMilliseconds;
                if(row==null||row.Name!=catalog.Exact(Speed.Phrases[i]).Name)throw new Exception("Unexpected transcript");
                bool verified=await Task.Run(()=>row.Kind==Kind.Scroll?t.Scroll(row.Step):t.Focus(row.Kind==Kind.SearchField));
                long end=time.ElapsedMilliseconds;
                var proof=await Task.Run(()=>Proof());
                // Browser accessibility updates can lag the DOM event by a frame.
                int expectedFocus=(trial+1)/2, expectedScroll=trial/2+1;
                for(int retry=0;retry<8;retry++) {
                    var counters=proof.Split('-');
                    if (counters.Length==8 && int.Parse(counters[3])==expectedFocus && int.Parse(counters[4])==expectedScroll)break;
                    if(retry==7)throw new Exception("Missing or extra events "+proof);
                    await Task.Delay(25);
                    proof=await Task.Run(()=>Proof());
                }
                Console.WriteLine("DOM elapsed {0} ms, valid={1}",long.Parse(proof.Split('-')[5])-stamp,t.Valid);
                Console.WriteLine("Trial {0} speech={1} verified={2} total={3} proofMs={4} {5}",i,recognized,verified,end,time.ElapsedMilliseconds,proof);
                if(!proof.EndsWith("-0-0"))throw new Exception("Edit or send detected");
                if(verified)acknowledgements++;
                var parts=proof.Split('-');
                if((i==0 && (int.Parse(parts[2])<=0 || parts[1]!=(trial==0?"blank":"search"))) || (i==1 && parts[1]!="composer") ||
                   (i==2 && (parts[2]!="0" || parts[1]!="composer")) || (i==3 && parts[1]!="search"))
                    throw new Exception("DOM result mismatch");
            }
        }
        await Guards();
        if(Intent.Available) {
            using(var t=new Target(this)) {
                if(!await Task.Run(()=>t.Pin()))throw new Exception("Semantic pin");
                var lookup=Stopwatch.StartNew();
                var chosen=await Task.Run(()=>Intent.Suggest("get me the weekly report",catalog,t,t.Cancellation));
                long ranked=lookup.ElapsedMilliseconds;
                if(chosen==null || chosen.Hint!="Weekly reports" || chosen.DirectFocus)throw new Exception("Semantic candidate");
                if(!await Task.Run(()=>t.FocusControl(chosen)))throw new Exception("Semantic focus");
                long focused=lookup.ElapsedMilliseconds;
                await Task.Delay(120);
                var proof=await Task.Run(()=>Proof());
                if(!proof.StartsWith("proof-reports-") || !proof.EndsWith("-0-0"))throw new Exception("Unexpected action "+proof);
                Console.WriteLine("PASS semantic lookup {0} ms, through focus {1} ms, {2}",ranked,focused,proof);
            }
        }
        hud.View.Close();
        if(acknowledgements!=trials)throw new Exception("UI Automation did not verify every action in isolation.");
    }
    async Task Guards() {
        using(var cancelled=new Target(this)) {
            if(!await Task.Run(()=>cancelled.Pin()))throw new Exception("No cancel target");
            cancelled.Dispose();
            if(await Task.Run(()=>cancelled.Focus() || cancelled.Scroll(2)))throw new Exception("Stop ignored");
        }
        using(var stale=new Target(this))
        using(var step=new Target(this)) {
            if(!await Task.Run(()=>stale.Pin() && stale.HasSearch && step.Pin() && step.Scroll(1)))
                throw new Exception("Missing small scroll");
            await Task.Delay(200);
            if(await Task.Run(()=>step.Scroll(1) || stale.Recheck() || stale.Focus(true)))
                throw new Exception("Replayed step or replaced field accepted");
            var after=(await Task.Run(()=>Proof())).Split('-');
            if(after[1]!="blank" || int.Parse(after[2])<=0 || int.Parse(after[2])>=120)
                throw new Exception("Expected fresh unselected field after small step");
        }
        using(var reverse=new Target(this)) {
            if(!await Task.Run(()=>reverse.Pin() && reverse.HasSearch && reverse.Scroll(-1)))
                throw new Exception("Small step back failed");
        }
        await Task.Delay(180);
        using(var ambiguous=new Target(this))
        using(var move=new Target(this)) {
            if(!await Task.Run(()=>ambiguous.Pin() && !ambiguous.HasEditor && !ambiguous.HasSearch &&
                !ambiguous.Focus() && !ambiguous.Focus(true)))throw new Exception("Ineligible fields or missing snapshot, editor="+ambiguous.HasEditor+" search="+ambiguous.HasSearch);
            if(!await Task.Run(()=>move.Pin() && move.Scroll(1)))throw new Exception("Missing movement");
            await Task.Delay(500);
            if(ambiguous.Valid || await Task.Run(()=>ambiguous.Scroll(2)))throw new Exception("Title departure ignored");
        }
        var proof=await Task.Run(()=>Proof());
        if(!proof.EndsWith("-0-0") || proof.Split('-')[1]!="blank")throw new Exception("Unexpected page action");
        Console.WriteLine("PASS cancel, small steps, replay, replacement, duplicate, disabled, readonly, hidden, password, title change "+proof);
    }
    // Select only the other owned test tab, even when both titles and fields match.
    void SwitchFixtureTab() {
        if(!Active)throw new Exception("Scope lost");
        var u=Page.Client;
        var tabs=u.ElementFromHandle(Hwnd).FindAll(TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30003,50019));
        if(tabs.Length!=2)throw new Exception("Two owned tabs required");
        IUIAutomationSelectionItemPattern other=null;
        for(int i=0;i<2;i++) {
            var tab=tabs.GetElement(i);
            if(!tab.CurrentName.StartsWith("BATTO isolated navigation"))throw new Exception("Unexpected fixture tab");
            var selection=(IUIAutomationSelectionItemPattern)tab.GetCurrentPattern(10010);
            if(selection.CurrentIsSelected==0) {
                if(other!=null)throw new Exception("No selected tab");
                other=selection;
            }
        }
        if(other==null||!Active)throw new Exception("No other owned tab");
        other.Select();
        if(other.CurrentIsSelected==0)throw new Exception("Fixture tab not selected");
    }
    async Task Tabs() {
        await Task.Run((Action)Page.Prepare);
        for(int n=0;n<15;n++){ if(await Task.Run(()=>Proof())!="unavailable")break; await Task.Delay(120); }
        using(var t=new Target(this)) {
            if(!await Task.Run(()=>t.Pin() && t.HasSearch && t.HasEditor))throw new Exception("Cannot pin original tab");
            var initial=await Task.Run(()=>Proof());
            await Task.Run((Action)SwitchFixtureTab);
            await Task.Delay(500);
            if(await Task.Run(()=>t.Focus(true) || t.Scroll(2) || t.OpenTab()))throw new Exception("Retargeted");
            var peer=await Task.Run(()=>Proof());
            if(!peer.StartsWith("proof-blank-0-0-0-") || !peer.EndsWith("-0-0"))throw new Exception("Peer changed");
            await Task.Run((Action)SwitchFixtureTab);
            await Task.Delay(500);
            if(t.Valid || await Task.Run(()=>t.Focus() || t.Scroll(2)) || initial!=await Task.Run(()=>Proof()))
                throw new Exception("Returned tab reactivated a stale turn");
            Console.WriteLine("PASS tab departure and return, original "+initial+" peer "+peer);
        }
        using(var tab=new Target(this)) {
            if(!await Task.Run(()=>tab.Pin()))throw new Exception("Missing tab binding");
            var tabs=await Task.Run(()=>tab.Locate(Guided.Parse("show tabs")));
            if(tabs==null || tabs.Count!=2)throw new Exception("Browser tabs were not identified");
            if(await Task.Run(()=>tab.CloseTab(App=="chrome" ? "msedge" : "chrome")))
                throw new Exception("Wrong browser accepted close");
            var other=await Task.Run(()=>tabs.Single(x=>((IUIAutomationSelectionItemPattern)x.Node.GetCurrentPattern(10010)).CurrentIsSelected==0));
            var label=other.Label.Contains("Reports") ? "reports" : "projects";
            var named=await Task.Run(()=>tab.Locate(Guided.Parse("switch over to the "+label+" tab")));
            if(named==null || named.Count!=1 || !await Task.Run(()=>other.Same(named[0]) && tab.SwitchTab(named[0])))
                throw new Exception("Named tab selection failed");
            Console.WriteLine("PASS named tab resolved and selected "+label);
            await Task.Delay(300);
            if(tab.Valid || await Task.Run(()=>tab.Focus(true)))throw new Exception("Old target survived deliberate selection");
            await Task.Run((Action)SwitchFixtureTab);
            await Task.Delay(400);
            Console.WriteLine("PASS explicit selection ends old binding");
        }
    }
    async Task GuideCommand(string phrase) {
        var timer=Stopwatch.StartNew();
        voice.Start(0,false,phrase);
        await Until(()=>!voice.Busy,phrase);
        Console.WriteLine(phrase+" in "+timer.ElapsedMilliseconds+"ms · "+Label()+" · "+await Task.Run(()=>Proof()));
    }
    async Task Guides() {
        await Task.Run((Action)Page.Prepare);
        for(int n=0;n<15;n++){if(await Task.Run(()=>Proof())!="unavailable")break;await Task.Delay(120);}
        Prefs=new Preferences("unused"){Voice=true,Auto=true};
        voice=new Voice(this);
        try {
            using(var t=new Target(this)) {
                if(!await Task.Run(()=>t.Pin()) || t.HasEditor)throw new Exception("Busy document binding");
                foreach(string q in new[]{"show inputs","show reply boxes","show reply under alex","show links","show numbers","show headings"}) {
                    var hits=await Task.Run(()=>t.Locate(Guided.Parse(q)));
                    Console.WriteLine(q+" matches "+(hits==null?-1:hits.Count));
                    if(hits==null || hits.Any(h=>h.Label=="Send" || h.Label=="Password") ||
                      (q=="show reply boxes" && hits.Count!=2) || (q=="show inputs" && hits.Count<257) ||
                      (q=="show reply under alex" && hits.Count!=1) || (q=="show links" && hits.Count!=2))
                        throw new Exception("Bad guided candidates "+q);
                }
            }
            await GuideCommand("show reply boxes");
            if(!(await Task.Run(()=>Proof())).StartsWith("proof-blank-"))throw new Exception("Focus stolen");
            await GuideCommand("show the second one");
            await GuideCommand("focus it");
            if(!(await Task.Run(()=>Proof())).StartsWith("proof-robin-0-0"))throw new Exception("Wrong ordinal");
            await GuideCommand("show reply boxes");
            await GuideCommand("no, the one under Alex");
            await GuideCommand("focus it");
            if(!(await Task.Run(()=>Proof())).StartsWith("proof-alex-0-0"))throw new Exception("Wrong scope");
            await GuideCommand("scroll sidebar down");
            await Task.Delay(200);
            var proof=await Task.Run(()=>Proof());
            if(!proof.StartsWith("proof-alex-0-0-") || proof.Split('-')[4]=="0" || !proof.EndsWith("-0"))throw new Exception("Wrong pane "+proof);
            await GuideCommand("scroll back");
            await Task.Delay(200);
            if(await Task.Run(()=>Proof())!="proof-alex-0-0-0-0")throw new Exception("Scroll not restored");
            await GuideCommand("show grid");
            await GuideCommand("grid two");
            voice.Stop();
            await GuideCommand("find Issue on this page");
            await GuideCommand("next match");
            if(!Label().Contains("Highlighted"))throw new Exception("Match unavailable");
            await GuideCommand("show links");
            await GuideCommand("show two");
            voice.Start(0,false,"open it");
            await Until(()=>Label().Contains("example.org/two"),"verified URL approval");
            voice.Stop();
            if(await Task.Run(()=>Proof())!="proof-alex-0-0-0-0")throw new Exception("Link preview acted");
            await GuideCommand("scroll down then show links");
            if(!Label().Contains("Say") && !Label().Contains("No visible"))throw new Exception("Routine outcome "+Label());
            await GuideCommand("scroll to top");
            await Task.Delay(180);
            if(!(await Task.Run(()=>Proof())).EndsWith("-0-0"))throw new Exception("Return to top failed");
            voice.Stop();
            Prefs.Mode=ListenMode.Always;
            voice.Listen();
            await Say("show reply boxes");
            await Until(()=>Application.Current.Windows.Cast<Window>().Any(w=>w.Title=="BATTO · Targets" && !w.IsActive),"nonactivating numbers");
            await Say("focus two");
            await Until(()=>!voice.Busy,"spoken resolution");
            var spokenProof=await Task.Run(()=>Proof());
            if(!spokenProof.StartsWith("proof-robin-0-0"))throw new Exception("Spoken hint mismatch "+spokenProof+" "+Label());
            Console.WriteLine("PASS generated speech and hint action "+spokenProof);
            await Say("show reply boxes");
            await Until(()=>Application.Current.Windows.Cast<Window>().Any(w=>w.Title=="BATTO · Targets" && !w.IsActive),"keyboard choices");
            if(!voice.HintKey(21,((long)'1'<<16)|1))throw new Exception("Keyboard choice missing");
            await Until(()=>!voice.Busy,"keyboard resolution");
            var keyProof=await Task.Run(()=>Proof());
            if(!voice.ListeningNow || !keyProof.StartsWith("proof-alex-0-0"))throw new Exception("Keyboard choice mismatch "+keyProof);
            Console.WriteLine("PASS keyboard parity while listening "+keyProof);
        }finally{voice.Stop();}
    }
    async Task NativeTabs(bool dirty) {
        await Task.Run((Action)Page.Prepare);
        var u=Page.Client;
        Func<int> count=()=>{
            if(!Active)throw new Exception("Fixture changed");
            var tabs=u.ElementFromHandle(Hwnd).FindAll(TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30003,50019));
            int n=0; for(int i=0;i<tabs.Length;i++)if(tabs.GetElement(i).CurrentClassName=="Tab" && tabs.GetElement(i).CurrentProcessId==Pid)n++;
            return n;
        };
        // A new private browser can expose its HWND before its native strip and page
        // have appeared to UI Automation. Never weaken either ownership check.
        var begun=System.Diagnostics.Stopwatch.StartNew();int owned=0;string proof="";
        do{
            owned=await Task.Run(count);proof=await Task.Run(()=>Proof());
            if(owned==2 && proof=="proof-clean")break;await Task.Delay(150);
        }while(begun.ElapsedMilliseconds<8000);
        if(owned!=2 || proof!="proof-clean")throw new Exception("Two owned native tabs required; count="+owned+", synthetic status="+proof);

        if(dirty) {
            await Task.Run(()=>{
                if(!Active)throw new Exception("Fixture changed");
                var b=u.ElementFromHandle(Hwnd).FindFirst(TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30005,"Make fixture edit"));
                ((IUIAutomationInvokePattern)b.GetCurrentPattern(10000)).Invoke();
            });
            await Task.Delay(250);
            if(await Task.Run(()=>Proof())!="proof-dirty-true")throw new Exception("No trusted edit; cannot verify browser protection");
        }
        Prefs=new Preferences(Path.Combine(Root,desktop+".settings")){Voice=true,Auto=!dirty,Mode=ListenMode.Always};
        voice=new Voice(this);
        try {
            voice.Listen();
            await Until(()=>voice.ListeningNow && mic!=null && mic.Live,"private synthetic capture");
            if(dirty) {
                // A refusal cannot close a tab, and its old confirmation callback is spent.
                await voice.TestFinishRecognition(new Transcript("close this tab",true),false);
                await Until(()=>voice.hud.Approve!=null && Label().Contains("?"),"bound close proposal for cancellation");
                var stale=voice.hud.Approve;
                await voice.TestFinishRecognition(new Transcript("nah",true),true);
                stale();
                if(voice.Busy || await Task.Run(count)!=2)throw new Exception("late confirmation after cancel");
                await voice.TestFinishRecognition(new Transcript("close this tab",true),false);
                await Until(()=>voice.hud.Approve!=null && Label().Contains("?"),"new bound close proposal");
                stale();
                if(!voice.Busy || await Task.Run(count)!=2)throw new Exception("previous reply approved a newer ticket");
                await voice.TestFinishRecognition(new Transcript("close it",true),true);
            }else {
                await voice.TestFinishRecognition(new Transcript("close this tab",true),false);
                if(voice.hud.Approve!=null)throw new Exception("Clear auto request unnecessarily asked for approval");
            }
            await Until(()=>!voice.Busy,"one native close request finished");
        } finally {voice.Stop();voice.Offline.Dispose();voice.hud.View.Close();}
        await Task.Delay(600);
        if(!dirty){
            if(await Task.Run(count)!=1 || await Task.Run(()=>Proof())!="proof-clean")throw new Exception("Native close changed the wrong control");
            using(var last=new Target(this)) if(!await Task.Run(()=>last.Pin() && !last.CloseTab("chrome")))throw new Exception("Last tab guard failed");
            Console.WriteLine("PASS selected native tab closed, other tab and in-page tab controls untouched; last tab retained");
        }else{
            if(await Task.Run(count)!=2)throw new Exception("Browser bypassed its unsaved-edit warning");
            var buttons=u.ElementFromHandle(Hwnd).FindAll(TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30003,50000));
            bool leave=false,cancel=false;
            for(int i=0;i<buttons.Length;i++){var b=buttons.GetElement(i);if(b.CurrentIsOffscreen!=0)continue;leave|=b.CurrentName=="Leave";cancel|=b.CurrentName=="Cancel";}
            if(!leave || !cancel)throw new Exception("Cannot verify native unsaved-edit warning");
            Console.WriteLine("PASS normal browser Leave/Cancel warning preserved both tabs; neither dialog option was selected");
        }
    }
    // The fixed local page reports real scrollY through its test status. This is
    // independent of UIA's percentage, anchor geometry and BATTO's verdict.
    int[] Layout(bool loading=false) {
        if(!Active)throw new Exception("Lost private document");
        var u=Page.Client;
        var status=u.ElementFromHandle(Hwnd).FindFirst(TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30011,"measurements"));
        var m=System.Text.RegularExpressions.Regex.Match(status==null?"":status.CurrentName??"",@"^Fixture (\d+)/(\d+)/(\d+)$");
        if(!m.Success && loading)return null;
        if(!m.Success)throw new Exception("Missing private page measurement");
        return new[]{int.Parse(m.Groups[1].Value),int.Parse(m.Groups[2].Value),int.Parse(m.Groups[3].Value)};
    }
    async Task<int[]> StableLayout(int initialPages,int minimumPages) {
        // A matching window title can precede the accessibility tree. Wait for
        // the fixture's independent layout before constructing the first turn.
        // Never retry Pin, dispatch or verification.
        int[] first=null,observed=null;
        for(int i=0;i<30;i++) {
            if(!Active)throw new Exception("Lost private fixture before readiness");
            int[] layout=null;
            try {layout=await Task.Run(()=>Layout(true));}
            catch(System.Runtime.InteropServices.COMException) {}
            if(layout!=null)observed=layout;
            if(layout!=null && layout[0]==initialPages*layout[1] && layout[1]>0 && layout[2]>=layout[1]*minimumPages) {
                if(first!=null && first.SequenceEqual(layout))return layout;
                first=layout;
            }else first=null;
            await Task.Delay(120);
        }
        throw new Exception("Private fixture layout did not settle "+(observed==null?"no readings":String.Join("/",observed)));
    }
#if !SCROLL_SPEECH && !SCROLL_LIST_GUARD
    async Task ScrollDocument() {
        var first=await StableLayout(0,3);
        foreach(int step in new[]{2,-2,1,-1,-2}){
            using(var target=new Target(this)){
                var trace=new CommandTrace();
                trace.Start();
                target.TraceAttempt=trace.Begin(CommandTrace.Input.Typed);
                if(!await Task.Run(()=>target.Pin()))throw new Exception("Unbound private browser");
                var before=await Task.Run(()=>Layout());
                if((step==2 && before[0]!=0) || before[1]!=first[1] || before[2]!=first[2])
                    throw new Exception("Fixture layout changed before scroll");
                bool moved=await Task.Run(()=>{
                    if(Math.Abs(step)==2)return target.Scroll(step);
                    var page=Page.Read(this,false);
                    if(page==null)throw new Exception("Missing document for synthetic pointer");
                    var doc=page.Document;
                    var r=doc.CurrentBoundingRectangle;
                    var pt=new System.Drawing.Point(r.left+32,r.top+20);
                    return target.ScrollWithFocus(step,null,()=>Page.PointerScrollPane(this,doc,doc,pt,Math.Sign(step)));
                });
                await Task.Delay(450);
                var after=await Task.Run(()=>Layout());
                int dy=after[0]-before[0];
                bool boundary=step<0 && before[0]==0;
                trace.End(target.TraceAttempt,CommandTrace.Code.Finished);
                var report=trace.Snapshot();
                Console.WriteLine("turn {0} {1}",step,report.Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries).Last());
                Console.WriteLine("step {0}, verified {1}, scrollY {2} -> {3}, viewport {4}, extent {5}",
                    step,moved,before[0],after[0],after[1],after[2]);
                if(!report.Contains(boundary?"dispatch=0 observed":"dispatch=1 observed") ||
                    report.Contains("ms EffectVerified")!=moved || report.Contains("intermediate stages truncated") ||
                    moved==boundary || (boundary ? dy!=0 : Math.Sign(dy)!=Math.Sign(step)) ||
                    after[1]!=first[1] || after[2]!=first[2] || (step<0 && after[0]!=0) ||
                    (step==2 && Math.Abs(dy-first[1])>1) || (step==1 && dy>=first[1]))
                    throw new Exception("Scroll disagreed with independent layout. "+target.ScrollFailure);
            }
        }
    }
#endif
    async Task Run(string name) {
        desktop=name;
        var path=Path.Combine(Root,mode=="scroll"?"scroll.html":mode=="guide"?"guide.html":mode=="tabchrome" || mode=="dirtytab"?"tabchrome.html":"page.html");
        var chrome=App=="msedge" ? @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" : @"C:\Program Files\Google\Chrome\Application\chrome.exe";
        if(browser=="chromium") {
            chrome=Environment.GetEnvironmentVariable("BATTO_TEST_CHROMIUM");
            if(Path.GetFileName(chrome)!="chrome.exe" || !chrome.Contains("ms-playwright\\chromium-"))
                throw new Exception("Playwright Chromium required");
        }
        var profile=Path.Combine(Root,name);
        if(browser=="brave" || browser=="firefox") {
            chrome=Environment.GetEnvironmentVariable("BATTO_TEST_BROWSER");
            if(!Path.IsPathRooted(chrome) || Path.GetFileName(chrome)!=browser+".exe" || !File.Exists(chrome))throw new Exception("Set BATTO_TEST_BROWSER to the test executable");
        }
        Console.WriteLine(App+" "+FileVersionInfo.GetVersionInfo(chrome).ProductVersion);
        if(Directory.Exists(profile))throw new Exception("Duplicate test profile");
        if(Desk(GetCurrentThreadId())!=name || Win.GetForegroundWindow()!=IntPtr.Zero)throw new Exception("Noninteractive desktop required");
        string flags="--user-data-dir=\""+profile+"\" --no-first-run --no-default-browser-check --disable-extensions --disable-background-networking --disable-sync --disable-component-update --disable-default-apps --disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-timer-throttling --disable-breakpad --disable-features=msEdgeFirstRunExperience,msEdgeShowFirstRunExperience --noerrdialogs --window-size=1060,840 --host-resolver-rules=\"MAP * ~NOTFOUND\" ";
        if(mode=="scroll")flags+="--disable-background-mode "+(browser=="edge"?"--inprivate ":"--incognito ");
        var url=new Uri(path).AbsoluteUri;
        if(browser=="firefox") {
            Directory.CreateDirectory(profile);
            File.WriteAllLines(Path.Combine(profile,"user.js"),new[]{
                "user_pref(\"browser.shell.checkDefaultBrowser\",false);",
                "user_pref(\"browser.aboutwelcome.enabled\",false);",
                "user_pref(\"browser.startup.firstrunSkipsHomepage\",true);",
                "user_pref(\"browser.tabs.warnOnClose\",false);",
                "user_pref(\"datareporting.policy.dataSubmissionEnabled\",false);",
                "user_pref(\"browser.startup.homepage_override.mstone\",\"ignore\");"
            });
            flags="-no-remote -new-instance -profile \""+profile+"\" ";
        }
        using(var process=StartPrivate(chrome,flags+url+((mode=="tabs" || mode=="tabchrome" || mode=="dirtytab")?" "+url+"?peer":""),name)) {
            Pid=process.Id;
            // Retain the original process handle for an accurate exit code.
            var handle=process.Handle;
            System.Runtime.ExceptionServices.ExceptionDispatchInfo failed=null;
            try {
                for(int i=0;i<220&&!process.HasExited;i++) {
                    await Task.Delay(150);
                    EnumDesktopWindows(GetThreadDesktop(GetCurrentThreadId()),(h,p)=>{
                        int id;
                        if (Win.GetWindowThreadProcessId(h,out id)!=0 && id==Pid && Win.IsWindowVisible(h)) {
                            Hwnd=h;
                            if(Active)return false;
                        }
                        return true;
                    },IntPtr.Zero);
                    if(Hwnd!=IntPtr.Zero&&Active)break;
                }
                // Edge can relaunch itself on a fresh profile. Never adopt by title alone.
                if(!Active && (browser=="edge" || browser=="firefox" || browser=="brave") && process.HasExited && process.ExitCode==0) {
                    for(int i=0;i<160 && !Active;i++) {
                        await Task.Delay(150);
                        EnumDesktopWindows(GetThreadDesktop(GetCurrentThreadId()),(h,p)=>{
                            int id;
                            if(!Win.IsWindowVisible(h) || Win.GetWindowThreadProcessId(h,out id)==0) return true;
                            var title=new StringBuilder(120);
                            GetWindowText(h,title,title.Capacity);
                            if(!title.ToString().StartsWith("BATTO isolated navigation",StringComparison.Ordinal))return true;
                            using(var query=new System.Management.ManagementObjectSearcher(
                                "SELECT ExecutablePath,CommandLine FROM Win32_Process WHERE ProcessId="+id))
                            using(var results=query.Get()) foreach(System.Management.ManagementObject row in results) {
                                string line=(string)row["CommandLine"];
                                if(!String.Equals((string)row["ExecutablePath"],chrome,StringComparison.OrdinalIgnoreCase) ||
                                    line==null || !line.Replace("\"","").Contains((browser=="firefox"?"-profile ":"--user-data-dir=")+profile+" ")) continue;
                                Hwnd=h; Pid=id;
                                return !Active;
                            }
                            return true;
                        },IntPtr.Zero);
                    }
                }
                if(!Active && Hwnd!=IntPtr.Zero) {
                    int pid;uint tid=Win.GetWindowThreadProcessId(Hwnd,out pid);
                    if(pid==Pid && Desk(tid)==name) {
                        var title=new StringBuilder(180);GetWindowText(Hwnd,title,title.Capacity);
                        Console.WriteLine("Private fixture owner: "+(Win.GetForegroundWindow()==IntPtr.Zero)+", title: "+title);
                    }
                }
                if(!Active)throw new Exception("Missing verified private test window, first process "+
                    (process.HasExited ? "exited "+process.ExitCode : "running"));
                await Task.Delay(600);
                if(mode=="scroll")await ScrollDocument();else if(mode=="tabchrome" || mode=="dirtytab")await NativeTabs(mode=="dirtytab");else if(mode=="guide")await Guides();else if(mode=="tabs"){await Tabs();await SwitchDuringSpeech();}else if(mode=="voice")await VoiceTest();else await Test();
            } catch(Exception e) {
                if(mode!="scroll")throw;
                failed=System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e);
            } finally {
                Intent.KeepReady(false);
                int pid;
                if(Hwnd!=IntPtr.Zero && Win.GetWindowThreadProcessId(Hwnd,out pid)!=0 && pid==Pid &&
                    (!process.HasExited || (pid!=process.Id && Desk(Win.GetWindowThreadProcessId(Hwnd,out pid))==desktop)))
                    PostMessage(Hwnd,16,0,0);
                if(mode!="scroll" && !process.WaitForExit(4000)) {process.Kill();process.WaitForExit(2000);}
            }
            // Keep the fixture's UI thread responsive during browser teardown.
            // A slow close must never hide a failed assertion or become a pass.
            if(mode=="scroll") {
                // Only cleanup waits for the private browser's profile flush.
                // All movement evidence is already fixed before WM_CLOSE.
                var shutdown=Stopwatch.StartNew();
                bool exited=await Task.Run(()=>process.WaitForExit(45000));
                Console.WriteLine("Private browser cleanup {0}ms, exited={1}",shutdown.ElapsedMilliseconds,exited);
                if(!exited) {
                    var timeout=new TimeoutException("Private browser did not exit");
                    if(failed!=null)throw new AggregateException(failed.SourceException,timeout);
                    throw timeout;
                }
            }
            if(failed!=null)failed.Throw();
        }
    }

    [STAThread] static int Main(string[] args) {
        if(args.Length<2 || args.Length>3 || !new[]{"scroll","speed","tabs","voice","keys","guide","tabchrome","dirtytab"}.Contains(args[1]) || !new[]{"chrome","edge","chromium","firefox","brave"}.Contains(args[0]))return 2;
        if(args[1]=="scroll" && args[0]!="chrome" && args[0]!="edge" && args[0]!="chromium")return 2;
        browser=args[0];
        mode=args[1];
        if(args.Length==2) {
            var name="BATTO-Private-"+Guid.NewGuid().ToString("N");
            var desk=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0xc7,IntPtr.Zero);
            if(desk==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
            try {
                using(var child=StartPrivate(typeof(Private).Assembly.Location,browser+" "+mode+" "+name,name)) {
                    if(!child.WaitForExit(210000))throw new TimeoutException();
                    Console.WriteLine(File.ReadAllText(Path.Combine(Root,name+".log")));
                    return File.ReadAllText(Path.Combine(Root,name+".log")).Contains("END PRIVATE")?0:1;
                }
            } finally {CloseDesktop(desk);}
        }
        if(!System.Text.RegularExpressions.Regex.IsMatch(args[2],"^BATTO-Private-[a-f0-9]{32}$")||args[2]!=Desk(GetCurrentThreadId()))return 2;
        Console.SetOut(new StreamWriter(Path.Combine(Root,args[2]+".log")){AutoFlush=true});
        var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.Startup+=async (s,e)=>{
            try{
                if(mode=="keys") {
                    await Launcher.CheckShortcuts(Path.Combine(Root,args[2]+".dat"));
#if FIELD_FIXTURE
                    await FieldFixture.Run();
#endif
                }else await new Private().Run(args[2]);
                Console.WriteLine("END PRIVATE");app.Shutdown(0);
            }
            catch(Exception ex){Console.WriteLine(ex);app.Shutdown(1);}
        };
        return app.Run();
    }
}
