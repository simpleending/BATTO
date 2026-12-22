using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Batto {
    internal enum NamedWindowState { Absent, Visible, Minimized, Ambiguous, Unknown }
    internal enum PresentationAction { Refuse, BringForwardOnly, OpenOnce, RestoreAndOpenOnce }
    internal sealed class NamedWindow {
        internal readonly IntPtr Handle;
        internal readonly int Pid;
        internal readonly DateTime StartedUtc;
        internal readonly bool Minimized;
        internal NamedWindow(IntPtr h,int pid,DateTime started,bool minimized){Handle=h;Pid=pid;StartedUtc=started;Minimized=minimized;}
    }
    // Handle/PID inventory on this desktop only. Never enumerate tab titles, content
    // or another desktop. Examine window state only for this approved same-user app.
    internal static class NamedWindowPresentation {
        delegate bool EachWindow(IntPtr handle,IntPtr unused);
        [DllImport("user32.dll",SetLastError=true)] static extern bool EnumDesktopWindows(IntPtr desktop,EachWindow callback,IntPtr arg);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint relation);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder text,int max);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int result,int bytes);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int command);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        internal static NamedWindowState Choose(IList<NamedWindow> rows,IntPtr foreground,bool incomplete,out NamedWindow match) {
            match=null;if(incomplete||rows==null||rows.Count>32)return NamedWindowState.Unknown;
            if(rows.Count==0)return NamedWindowState.Absent;
            var current=rows.Where(x=>x!=null&&x.Handle==foreground).Take(2).ToArray();
            if(current.Length==1)match=current[0];else if(rows.Count==1)match=rows[0];
            if(match==null)return NamedWindowState.Ambiguous;
            return match.Minimized?NamedWindowState.Minimized:NamedWindowState.Visible;
        }
        internal static PresentationAction Decide(NamedWindowState state,bool namedApp) {
            switch(state){
                case NamedWindowState.Absent: return PresentationAction.OpenOnce;
                case NamedWindowState.Minimized: return namedApp?PresentationAction.BringForwardOnly:PresentationAction.RestoreAndOpenOnce;
                case NamedWindowState.Visible: return namedApp?PresentationAction.BringForwardOnly:PresentationAction.OpenOnce;
                default:return PresentationAction.Refuse;
            }
        }
        static bool SameFile(string a,string b) {
            if(String.IsNullOrWhiteSpace(a)||String.IsNullOrWhiteSpace(b)||!Path.IsPathRooted(a)||!Path.IsPathRooted(b))return false;
            return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);
        }
        // Only call for an authenticated process and a window already on this desktop.
        // Disabled/modal or cloaked top-level windows are blockers, not a license to
        // relaunch the app. Owned/tool/popup-only surfaces are not launcher candidates.
        static bool Ordinary(IntPtr h,out bool blocker) {
            blocker=false;
            if(h==IntPtr.Zero||!Win.IsWindowVisible(h)||Win.GetAncestor(h,2)!=h||GetWindow(h,4)!=IntPtr.Zero)return false;
            if((Win.GetWindowLong(h,-20)&(0x80|0x08000000))!=0)return false;
            int cloaked;var kind=new StringBuilder(96);
            if(!IsWindowEnabled(h)||DwmGetWindowAttribute(h,14,out cloaked,4)!=0||cloaked!=0||
               GetClassName(h,kind,kind.Capacity)==0||kind.ToString()=="#32770"){blocker=true;return false;}
            return true;
        }
        internal static NamedWindowState Inspect(string knownPath,out NamedWindow match) {
            return Inspect(knownPath,false,out match);
        }
        internal static NamedWindowState Inspect(string knownPath,bool allowActiveApp,out NamedWindow match) {
            match=null;
            try {
                if(String.IsNullOrWhiteSpace(knownPath)||!Path.IsPathRooted(knownPath))return NamedWindowState.Unknown;
                string name=Path.GetFileNameWithoutExtension(knownPath);
                if(String.IsNullOrWhiteSpace(name)||name.Length>96)return NamedWindowState.Unknown;
                int session;using(var self=Process.GetCurrentProcess())session=self.SessionId;
                var matching=Process.GetProcessesByName(name);
                try {
                    if(matching.Length>128)return NamedWindowState.Unknown;
                    var candidates=matching.Where(p=>p.SessionId==session).ToDictionary(p=>p.Id);
                    if(candidates.Count==0)return NamedWindowState.Absent;
                    var rows=new List<NamedWindow>();bool incomplete=false,sawNonordinary=false;int seen=0;
                    bool enumerated=EnumDesktopWindows(IntPtr.Zero,delegate(IntPtr h,IntPtr arg){
                        // A global enumeration cap makes a pathological desktop unknown,
                        // never "absent." Do not even query class/title of other processes.
                        if(++seen>8192){incomplete=true;return false;}
                        int pid;Process proc;
                        if(Win.GetWindowThreadProcessId(h,out pid)==0||!candidates.TryGetValue(pid,out proc))return true;
                        try{
                            if(!Win.IsWindowVisible(h))return true;
                            if(!WindowPrincipal.SameStandardUser(pid)){incomplete=true;return false;}
                            if(!SameFile(proc.MainModule.FileName,knownPath))return true;
                            bool blocked;
                            if(!Ordinary(h,out blocked)){sawNonordinary=true;if(blocked)incomplete=true;return !incomplete;}
                            int bound;if(Win.GetWindowThreadProcessId(h,out bound)==0||bound!=pid){incomplete=true;return false;}
                            rows.Add(new NamedWindow(h,pid,proc.StartTime.ToUniversalTime(),Win.IsIconic(h)));
                            if(rows.Count>32){incomplete=true;return false;}
                            return true;
                        }catch(Exception){incomplete=true;return false;}
                    },IntPtr.Zero);
                    // Browser URL handoff is not addressable to a particular HWND:
                    // multiple browser windows always require owner selection instead.
                    return Choose(rows,allowActiveApp?Win.GetForegroundWindow():IntPtr.Zero,
                        !enumerated||incomplete||(sawNonordinary&&rows.Count==0),out match);
                } finally { foreach(var p in matching)p.Dispose(); }
            } catch(Exception){return NamedWindowState.Unknown;}
        }
        internal static bool Current(NamedWindow w,string knownPath) {
            if(w==null || w.Handle==IntPtr.Zero || !WindowPrincipal.SameStandardUser(w.Pid))return false;
            try {int bound;bool ignored;if(Win.GetWindowThreadProcessId(w.Handle,out bound)==0 || bound!=w.Pid || !Ordinary(w.Handle,out ignored))return false;
                using(var p=Process.GetProcessById(w.Pid))using(var self=Process.GetCurrentProcess())return !p.HasExited && p.SessionId==self.SessionId &&
                    p.StartTime.ToUniversalTime()==w.StartedUtc && SameFile(p.MainModule.FileName,knownPath);
            }catch(Exception){return false;}
        }
        internal static bool StillChosen(NamedWindow w,string path,bool allowActiveApp) {
            NamedWindow now;var state=Inspect(path,allowActiveApp,out now);
            return (state==NamedWindowState.Minimized||state==NamedWindowState.Visible)&&w!=null&&now!=null&&
                now.Handle==w.Handle&&now.Pid==w.Pid&&now.StartedUtc==w.StartedUtc;
        }
        // The return from ShowWindowAsync only acknowledges a queued request.
        // A bounded observation never means "restored" unless the exact window did.
        internal static async Task<bool> ObserveAsync(Func<bool> pending,Func<bool> observed,int attempts=12) {
            if(pending==null||observed==null||attempts<1||attempts>12)return false;
            for(int i=0;i<attempts;i++){
                if(!pending())return false;
                if(observed())return true;
                if(i+1<attempts)await Task.Delay(20);
            }
            return false;
        }
        internal static async Task<bool> RestoreObservedAsync(NamedWindow w,string path,bool allowActiveApp,Func<bool> pending) {
            if(pending==null||!pending()||!Current(w,path)||!StillChosen(w,path,allowActiveApp))return false;
            if(Win.IsIconic(w.Handle)&&!ShowWindowAsync(w.Handle,9))return false;
            bool restored=await ObserveAsync(pending,()=>!Win.IsIconic(w.Handle));
            return restored&&pending()&&Current(w,path)&&!Win.IsIconic(w.Handle)&&StillChosen(w,path,allowActiveApp);
        }
        internal static async Task<bool> PresentAsync(NamedWindow w,string path,bool allowActiveApp,Func<bool> pending) {
            IntPtr before=Win.GetForegroundWindow();
            if(before==IntPtr.Zero||w==null||pending==null)return false;
            Func<bool> owned=()=>{var fg=Win.GetForegroundWindow();return pending()&&(fg==before||fg==w.Handle);};
            if(!await RestoreObservedAsync(w,path,allowActiveApp,owned)||!owned())return false;
            if(Win.GetForegroundWindow()!=w.Handle&&!SetForegroundWindow(w.Handle))return false;
            bool foreground=await ObserveAsync(owned,()=>Win.GetForegroundWindow()==w.Handle&&!Win.IsIconic(w.Handle));
            return foreground&&owned()&&Current(w,path)&&StillChosen(w,path,allowActiveApp)&&
                Win.GetForegroundWindow()==w.Handle&&!Win.IsIconic(w.Handle);
        }
    }
}