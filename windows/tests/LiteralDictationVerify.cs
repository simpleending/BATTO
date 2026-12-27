using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Batto;
using NativeUI;

sealed class LiteralDictationVerify : IWindowScope {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateDesktop(string name,IntPtr d,IntPtr m,int flags,int access,IntPtr sa);
    [DllImport("user32.dll")]static extern IntPtr GetThreadDesktop(uint tid);
    [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(IntPtr obj,int n,StringBuilder buf,int len,out int needed);
    [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr h);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Start {
        public int size; public string reserved,desktop,title;
        public int x,y,w,h,cx,cy,fill,flags; public short show,cb;
        public IntPtr res,stdin,stdout,stderr;
    }
    [StructLayout(LayoutKind.Sequential)] struct Info {public IntPtr process,thread; public int pid,tid;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string app,StringBuilder args,IntPtr a,IntPtr b,bool inherit,uint flag,IntPtr env,string cwd,ref Start s,out Info p);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
    static string Desk() {
        var b=new StringBuilder(256);int bytes;
        return GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()),2,b,512,out bytes)?b.ToString():"";
    }
    [DllImport("user32.dll")]static extern IntPtr SetFocus(IntPtr h);
    [DllImport("user32.dll")]static extern IntPtr SetActiveWindow(IntPtr h);
    [DllImport("user32.dll")]static extern IntPtr GetFocus();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(int ex,string cls,string txt,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr module,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessage(IntPtr h,int msg,int w,int l);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")]static extern IntPtr SetText(IntPtr h,int msg,IntPtr w,string text);
    [DllImport("user32.dll",CharSet=CharSet.Ansi,EntryPoint="CreateWindowExA")]static extern IntPtr CreateAnsi(int ex,string cls,string txt,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr module,IntPtr data);
    [DllImport("user32.dll")]static extern bool IsWindowUnicode(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
    public bool Browser {get{return false;}}
    public bool Self {get{return false;}}
    public int Pid {get{return Process.GetCurrentProcess().Id;}}
    public IntPtr Hwnd {get;private set;}
    public bool Active {get{return Win.GetForegroundWindow()==IntPtr.Zero && Win.IsWindowVisible(Hwnd);}}
    public string App {get{return "literal-fixture";}}
    public bool Focused(IUIAutomationElement a,IUIAutomationElement b){return false;}
    sealed class LimitOnFocus:NativeWindow {
        internal LimitOnFocus(IntPtr h){AssignHandle(h);}
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if(m.Msg==7)SendMessage(Handle,0xc5,6,0);
        }
    }
    static int checks;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
    static string Text(IntPtr h){var b=new StringBuilder(600);GetWindowText(h,b,600);return b.ToString();}
    static void Parser() {
        Check(LiteralDraft.Payload("type Send it now, please.")=="Send it now, please.","imperative words remain text");
        Check(LiteralDraft.Payload("DICTATE We actually said Monday actually Tuesday.")=="We actually said Monday actually Tuesday.","no correction");
        Check(LiteralDraft.Payload("type  comma question mark  ")==" comma question mark  ","exact spacing and spoken punctuation words");
        Check(LiteralDraft.Payload("type First\r\nSecond")=="First\r\nSecond","CRLF retained");
        Check(LiteralDraft.Payload("don't type this")==null && LiteralDraft.Payload("typewriter")==null,"not a literal request");
        Check(LiteralDraft.IsRequest("type") && LiteralDraft.Payload("type")==null,"empty body rejected");
        Check(LiteralDraft.Payload("Please type Capitalized.")=="Capitalized.","polite command suffix preserved");
        Check(LiteralDraft.Payload("type x\ud800")==null && LiteralDraft.Payload("type Hello \ud83d\ude00")=="Hello \ud83d\ude00","well-formed Unicode only");
        Check(LiteralDraft.Payload("type x\0y")==null && LiteralDraft.Payload("type x\u001by")==null,"unsafe controls");
        Check(!LiteralDraft.Fits("x\r\ny",false) && LiteralDraft.Fits("x\r\ny",true) && !LiteralDraft.Fits("x\ny",true),"multiline policy exact");
        Check(LiteralDraft.Composer("Write a message",false)&&!LiteralDraft.Composer("",true)&&!LiteralDraft.Composer("Search",true)&&!LiteralDraft.Composer("Password",true),"composer scope");
        Check(LiteralDraft.Composer("Reply composer",true) && LiteralDraft.Composer("Reply box",false),
            "positive field identities only");
        foreach(string fieldName in new[]{"Message history","Reply settings","Draft title","Comment filter",
            "Address message","Search reply","Reply URL","Message password","Reply and search"})
            Check(!LiteralDraft.Composer(fieldName,true),"decoy field "+fieldName);
        Check(LiteralDraft.UnclearComposer("Reply to another thread") &&
              !LiteralDraft.UnclearComposer("Search") && !LiteralDraft.UnclearComposer("Reply composer"),
              "a competing unclassified composer prevents implicit selection");
        Check(LiteralDraft.Payload("type blue cedar")=="blue cedar" &&
            LiteralDraft.Payload("type copper river")=="copper river","typed data remains opaque");
    }
    IntPtr Make(string cls,string s,int style,int y) {
        var h=CreateWindowEx(0,cls,s,0x50000000|style,10,y,350,58,Hwnd,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(h==IntPtr.Zero)throw new Exception("Cannot create inert child");
        return h;
    }
    // This control exists only on the fixture's non-input desktop. A change
    // to the parent label must invalidate a previously safe discovery.
    sealed class RelabelOnFocus:NativeWindow {
        readonly Form form;
        readonly string label;
        internal int Reads,Replaces;
        internal bool Changed;
        internal RelabelOnFocus(IntPtr h,Form parent,string name){form=parent;label=name;AssignHandle(h);}
        protected override void WndProc(ref Message m){
            if(Changed && m.Msg==13 && m.WParam.ToInt64()==6)Reads++;
            if(Changed && m.Msg==0xc2)Replaces++;
            base.WndProc(ref m);
            if(m.Msg==7 && !Changed){form.Text=label;Changed=true;}
        }
    }

    async Task CheckMetadata(Form f,IntPtr edit,IntPtr button) {
        int errors=0;
        string original=f.Text;
        string[] blocked={"pin_entry","verify_OTP_code","cardCVVInput","security  code","oneTimeCode","payment_confirm"};
        string[] safe={"pinned_entry","spinningWheel","draft_editor","activityFeed","helpCard","myNotebook"};
        foreach(bool deny in new[]{false,true})
        foreach(string label in deny?blocked:safe) {
            f.Text=label;
            SetActiveWindow(Hwnd);SetFocus(edit);SendMessage(edit,0xb1,5,5);
            if(!Active || await Task.Run(()=>Page.Client.ElementFromHandle(Hwnd).CurrentName)!=label)
                throw new Exception("Unobserved fixture label");
            using(var t=new Target(this)) {
                bool bound=await Task.Run(()=>ReviewField.Bind(t,true))!=null;
                bool correct=bound!=deny && GetFocus()==edit && Text(edit)=="other";
                Console.WriteLine("Metadata {0} bound={1} correct={2}",label,bound,correct);
                if(!correct)errors++;
            }
        }
        foreach(string label in new[]{"Password","verify_OTP_code"}) {
            f.Text=original;
            SetActiveWindow(Hwnd);SetFocus(button);SendMessage(edit,0xb1,5,5);
            using(var t=new Target(this)) {
                var before=await Task.Run(()=>ReviewField.Bind(t,true));
                if(before==null || before.Label!="Message composer")throw new Exception("Expected original composer");
                var monitor=new RelabelOnFocus(edit,f,label);
                try {
                    bool replaced=await Task.Run(()=>before.Replace(" example"));
                    bool unchanged=Text(edit)=="other";
                    bool correct=monitor.Changed && !replaced && unchanged && monitor.Reads==0 && monitor.Replaces==0;
                    Console.WriteLine("Relabel {0} changed={1} reads={2} writes={3} unchanged={4} correct={5}",
                        label,monitor.Changed,monitor.Reads,monitor.Replaces,unchanged,correct);
                    if(!correct)errors++;
                }finally{monitor.ReleaseHandle();}
            }
        }
        f.Text=original;
        Check(errors==0,"protected parent labels and focus changes, failures "+errors);
    }
    async Task Native(Form f) {
        Hwnd=f.Handle;
        Check(Active,"non-input private desktop");
        Make("STATIC","Message composer",0,5);
        var edit=Make("EDIT","hello",4|0x10000,30);
        var button=Make("BUTTON","Neutral",0,105);
        var pw=Make("EDIT","",0x20,160);
        SetActiveWindow(Hwnd);SetFocus(button);SendMessage(edit,0xb1,5,5);
        using(var t=new Target(this)) {
            var before=await Task.Run(()=>ReviewField.Bind(t,true));
            Check(before!=null && before.Label=="Message composer","discover positively labeled native composer without prior focus");
            Check(Text(edit)=="hello"&&GetFocus()==button,"discovery does not modify or focus");
            Check(await Task.Run(()=>before.Replace(" world\r\nNext")),"literal insertion exact and undoable");
            Check(Text(edit)=="hello world\r\nNext","whole value exactly matches");
            Check(!await Task.Run(()=>before.Replace("again")),"one-shot claim");
            SendMessage(edit,0x304,0,0); Check(Text(edit)=="hello","native undo");
        }
        SetActiveWindow(Hwnd);SetFocus(edit);SendMessage(edit,0xb1,5,5);
        using(var t=new Target(this)) {
            var before=await Task.Run(()=>ReviewField.Bind(t,true));
            Check(before!=null && await Task.Run(()=>before.Replace(" café \ud83d\ude00")) &&
                Text(edit)=="hello café \ud83d\ude00","actual Unicode edit preserves code units");
            SendMessage(edit,0x304,0,0);
        }
        SetActiveWindow(Hwnd);SetFocus(button);SendMessage(edit,0xb1,5,5);
        var limitGuard=new LimitOnFocus(edit);
        try {
            using(var t=new Target(this)) {
                var before=await Task.Run(()=>ReviewField.Bind(t,true));
                Check(before!=null,"before focus-triggered limit reduction");
                Check(!await Task.Run(()=>before.Replace(" longer")) && Text(edit)=="hello","reduced limit after focus causes no mutation");
            }
        }finally{limitGuard.ReleaseHandle();SendMessage(edit,0xc5,60000,0);}
        var ansi=CreateAnsi(0,"EDIT","unchanged",0x50000000,10,290,350,25,Hwnd,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        Check(ansi!=IntPtr.Zero && !IsWindowUnicode(ansi),"real ANSI edit fixture");
        SetFocus(ansi);
        using(var t=new Target(this))
            Check(await Task.Run(()=>ReviewField.Bind(t,true))==null && Text(ansi)=="unchanged","ANSI edit refused before mutation");
        SetFocus(pw);
        using(var t=new Target(this))
            Check(await Task.Run(()=>ReviewField.Bind(t,true))==null,"focused protected control is refusal");
        SetActiveWindow(Hwnd);SetFocus(edit);SendMessage(edit,0xb1,5,5);
        using(var t=new Target(this)){
            var before=await Task.Run(()=>ReviewField.Bind(t,true));
            Check(before!=null,"focused ordinary editor");
            SetText(edit,12,IntPtr.Zero,"other");SendMessage(edit,0xb1,5,5);
            Check(!await Task.Run(()=>before.Replace(" changed"))&&Text(edit)=="other","same-length content mutation rejected");
        }
        SetFocus(edit);SendMessage(edit,0xb1,0,2);
        using(var t=new Target(this)){
            var selected=await Task.Run(()=>ReviewField.Bind(t,true));
            Check(selected!=null && selected.Selection=="ot","selection matches exact pre-edit snapshot");
            int undoBefore=(int)SendMessage(edit,0xc6,0,0);
            Check(!await Task.Run(()=>selected.Replace("ot")) && Text(edit)=="other" && (int)SendMessage(edit,0xc6,0,0)==undoBefore,"no-op leaves value and undo unchanged");
            SendMessage(edit,0xb1,1,3);
            Check(!await Task.Run(()=>selected.Replace("XX")) && Text(edit)=="other","same-length shifted selection not edited");
        }
        SetActiveWindow(Hwnd);SetFocus(button);SendMessage(edit,0xb1,5,5);
        using(var t=new Target(this)){
            SetFocus(edit);
            Check(await Task.Run(()=>ReviewField.Bind(t,true))==null,"focus changed during capture");
        }
        SetActiveWindow(Hwnd);SetFocus(edit);SendMessage(edit,0xb1,5,5);
        using(var t=new Target(this)){
            var before=await Task.Run(()=>ReviewField.Bind(t,true));
            Check(before!=null,"before cancellation");
            t.Interrupt();
            Check(!await Task.Run(()=>before.Replace("again"))&&Text(edit)=="other","cancel cannot edit");
        }
        await CheckMetadata(f,edit,button);
        Make("STATIC","Reply composer",0,205);Make("EDIT","other composer",4|0x10000,230);
        SetFocus(button);
        using(var t=new Target(this))
            Check(await Task.Run(()=>ReviewField.Bind(t,true))==null,"multiple composers require clarification");
    }
    [STAThread] static int Main(string[] args) {
        try {
            Parser();
            if(args.Length==1 && args[0]=="--parse-only")return 0;
            if(args.Length==0) {
                string name="BattoLiteralFixture-"+Guid.NewGuid().ToString("N");
                var d=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0xc7,IntPtr.Zero);
                if(d==IntPtr.Zero)throw new Exception("Private desktop creation failed");
                string root=AppDomain.CurrentDomain.BaseDirectory;
                string exe=typeof(LiteralDictationVerify).Assembly.Location;
                var start=new Start{size=Marshal.SizeOf(typeof(Start)),desktop=name};
                Info info;
                try{
                    if(!CreateProcess(exe,new StringBuilder("\""+exe+"\" "+name),IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,root,ref start,out info))
                        throw new System.ComponentModel.Win32Exception();
                    using(var child=Process.GetProcessById(info.pid)){
                        CloseHandle(info.process);CloseHandle(info.thread);
                        if(!child.WaitForExit(30000)){child.Kill();throw new TimeoutException("Isolated fixture only");}
                        Console.WriteLine(File.ReadAllText(Path.Combine(root,name+".log")));return File.ReadAllText(Path.Combine(root,name+".log")).Contains("END FIXTURE")?0:1;
                    }
                }finally{CloseDesktop(d);}
            }
            if(args.Length!=1 || !System.Text.RegularExpressions.Regex.IsMatch(args[0],@"\ABattoLiteralFixture-[a-f0-9]{32}\z") ||
                args[0]!=Desk() || Win.GetForegroundWindow()!=IntPtr.Zero)throw new Exception("Cannot isolate desktop");
            var log=new StreamWriter(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,args[0]+".log")){AutoFlush=true};
            Console.SetOut(log);Console.SetError(log);
            int exit=1;
            using(var f=new Form{Text="BATTO inert literal fixture",Width=410,Height=350}) {
                f.Shown+=async (s,e)=>{
                    try {await new LiteralDictationVerify().Native(f);exit=0;}
                    catch(Exception ex){Console.Error.WriteLine(ex);}
                    finally {f.Close();}
                };
                Application.Run(f);
            }
            Console.WriteLine("Checks completed: "+checks);if(exit==0)Console.WriteLine("END FIXTURE");return exit;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
