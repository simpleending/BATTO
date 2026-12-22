using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Batto;

internal static class SyntheticNamedWindowVerify {
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint id);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr h,int type,StringBuilder text,int len,out int needed);
    static int checks;
    static void Check(bool passed,string label){Console.WriteLine((passed?"PASS ":"FAIL ")+label);if(!passed)throw new InvalidOperationException(label);checks++;}
    static bool PrivateDesktop() {
        var name=new StringBuilder(256);int len;
        return GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()),2,name,512,out len)
            && name.ToString().StartsWith("BATTO-Window-Identity-Fixture-",StringComparison.Ordinal)
            && Win.GetForegroundWindow()==IntPtr.Zero;
    }
    static Window Ordinary(string title){return new Window{Title=title,Content=new TextBlock{Text="Local fictional fixture"},Width=240,Height=100,ShowInTaskbar=true,ShowActivated=false};}
    [STAThread] static int Main(string[] args) {
        if(args.Length!=0||!PrivateDesktop()){Console.Error.WriteLine("Refusing outside an empty private fixture desktop.");return 4;}
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};Window a=null,b=null;
        app.Startup+=async (s,e)=>{
            try {
                // Only enumerate this fixed synthetic executable, not any user's browser or app.
                string known;int pid;using(var proc=Process.GetCurrentProcess()){known=proc.MainModule.FileName;pid=proc.Id;}
                Check(WindowPrincipal.SameStandardUser(pid),"fixture is an ordinary same-user non-elevated process");
                a=Ordinary("Fictional blue window");b=Ordinary("Fictional green window");a.Show();b.Show();
                await Task.Delay(80);
                IntPtr ah=new WindowInteropHelper(a).Handle,bh=new WindowInteropHelper(b).Handle;int p1,p2;
                Check(ah!=IntPtr.Zero&&bh!=IntPtr.Zero&&ah!=bh&&Win.GetWindowThreadProcessId(ah,out p1)!=0&&Win.GetWindowThreadProcessId(bh,out p2)!=0&&p1==pid&&p2==pid,"two distinct real top-level HWNDs share the fixture PID");
                NamedWindow match;
                var two=NamedWindowPresentation.Inspect(known,out match);
                Console.WriteLine("Two same-PID surfaces reported: "+two);
                Check(two==NamedWindowState.Ambiguous&&match==null,"two same-PID windows are not a uniquely authorized target");
                b.Close();await Task.Delay(50);
                var one=NamedWindowPresentation.Inspect(known,out match);
                Check(one==NamedWindowState.Visible&&match!=null&&match.Handle==ah,"one remaining genuine window resolves by exact HWND");
                a.WindowState=WindowState.Minimized;await Task.Delay(60);
                NamedWindow bound=null;
                Check(Win.IsIconic(ah)&&NamedWindowPresentation.Inspect(known,out bound)==NamedWindowState.Minimized&&bound!=null&&bound.Handle==ah,"actual minimized HWND resolves and reads back as iconic");
                bool canceled=await NamedWindowPresentation.RestoreObservedAsync(bound,known,false,()=>false);
                Check(!canceled&&Win.IsIconic(ah),"canceled request does not restore anything");
                var newer=Ordinary("Fictional sibling arriving late");newer.Show();await Task.Delay(30);
                bool ambiguous=await NamedWindowPresentation.RestoreObservedAsync(bound,known,false,()=>true);
                Check(!ambiguous&&Win.IsIconic(ah),"second same-PID window appearing before action prevents restore");
                newer.Close();await Task.Delay(30);
                var stale=new NamedWindow(ah,bound.Pid,bound.StartedUtc.AddSeconds(-1),true);
                Check(!await NamedWindowPresentation.RestoreObservedAsync(stale,known,false,()=>true)&&Win.IsIconic(ah),"replaced identity cannot restore the old handle");
                bool restored=await NamedWindowPresentation.RestoreObservedAsync(bound,known,false,()=>true);
                Check(restored&&Win.IsWindowVisible(ah)&&!Win.IsIconic(ah)&&NamedWindowPresentation.StillChosen(bound,known,false),"ordinary restore returns true only after actual bound iconic-to-visible change");
                bool foreground=await NamedWindowPresentation.PresentAsync(bound,known,false,()=>true);
                Check(!foreground&&Win.GetForegroundWindow()==IntPtr.Zero,"non-input private desktop cannot be advertised as foreground");
                Check(!await NamedWindowPresentation.ObserveAsync(()=>true,()=>false,2),"queued request without observed state times out as unverified");
                Check(!await NamedWindowPresentation.ObserveAsync(()=>false,()=>true,2),"canceled observation cannot become successful");
                a.WindowState=WindowState.Minimized;await Task.Delay(40);
                // Hold only this owned WPF message loop. Do not suspend any process,
                // alter OS policy, or target the user's interactive desktop.
                var held=Task.Run(async()=>await NamedWindowPresentation.RestoreObservedAsync(bound,known,false,()=>true));
                bool finished=held.Wait(1600);
                Check(finished,"unresponsive synthetic target has bounded receipt time");
                bool stillIconic=Win.IsIconic(ah);
                Console.WriteLine("Held fixture loop: observed="+held.Result+" iconic="+stillIconic);
                Check(held.Result==!stillIconic,"queue acceptance alone never outruns actual window-state readback");
                await Task.Delay(60);
                a.Close();await Task.Delay(20);
                Check(NamedWindowPresentation.Inspect(known,out match)==NamedWindowState.Absent&&match==null,"closed fixture does not retain a stale window");
                Console.WriteLine(checks+" private HWND checks passed");app.Shutdown(0);
            } catch(Exception error) {Console.Error.WriteLine(error);app.Shutdown(1);}
        };return app.Run();
    }
}