using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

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
    // Never search titles, recent tabs or user data. Look only at an already-approved
    // catalog executable in this session, with the same full path and start time.
    internal static class NamedWindowPresentation {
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
        internal static NamedWindowState Inspect(string knownPath,out NamedWindow match) {
            match=null;
            try {
                if(String.IsNullOrWhiteSpace(knownPath)||!Path.IsPathRooted(knownPath))return NamedWindowState.Unknown;
                string name=Path.GetFileNameWithoutExtension(knownPath);
                if(String.IsNullOrWhiteSpace(name)||name.Length>96)return NamedWindowState.Unknown;
                int session;using(var self=Process.GetCurrentProcess())session=self.SessionId;
                var matching=Process.GetProcessesByName(name);
                try {
                    if(matching.Length>128)return NamedWindowState.Unknown;
                    var rows=new List<NamedWindow>();bool incomplete=false;
                    foreach(var p in matching)try{
                        if(p.SessionId!=session)continue;
                        IntPtr h=p.MainWindowHandle;
                        if(h==IntPtr.Zero || !Win.IsWindowVisible(h))continue;
                        if(!SameFile(p.MainModule.FileName,knownPath))continue;
                        if(!WindowPrincipal.SameStandardUser(p.Id)){incomplete=true;continue;}
                        int bound;if(Win.GetWindowThreadProcessId(h,out bound)==0||bound!=p.Id){incomplete=true;continue;}
                        rows.Add(new NamedWindow(h,p.Id,p.StartTime.ToUniversalTime(),Win.IsIconic(h)));
                    } catch(InvalidOperationException) {incomplete=true;} catch(System.ComponentModel.Win32Exception) {incomplete=true;}
                    return Choose(rows,Win.GetForegroundWindow(),incomplete,out match);
                } finally { foreach(var p in matching)p.Dispose(); }
            } catch(Exception){return NamedWindowState.Unknown;}
        }
        internal static bool Current(NamedWindow w,string knownPath) {
            if(w==null || w.Handle==IntPtr.Zero || !WindowPrincipal.SameStandardUser(w.Pid))return false;
            try {int bound;if(Win.GetWindowThreadProcessId(w.Handle,out bound)==0 || bound!=w.Pid || !Win.IsWindowVisible(w.Handle))return false;
                using(var p=Process.GetProcessById(w.Pid))return !p.HasExited && p.MainWindowHandle==w.Handle &&
                    p.StartTime.ToUniversalTime()==w.StartedUtc && SameFile(p.MainModule.FileName,knownPath);
            }catch(Exception){return false;}
        }
        internal static bool Present(NamedWindow w,string knownPath) {
            if(!Current(w,knownPath))return false;
            if(Win.IsIconic(w.Handle)) {
                // SW_RESTORE makes a user-selected minimized window visible. No synthesized
                // keys or input-thread attachment to bypass Windows foreground policy.
                return ShowWindowAsync(w.Handle,9);
            }
            return Win.GetForegroundWindow()==w.Handle || SetForegroundWindow(w.Handle);
        }
    }
}
