using System;
using System.Diagnostics;
using System.IO;
using NativeUI;

namespace Batto {
    internal static class CloseWindowPolicy {
        internal static bool CanPropose(bool known,bool foreground,bool samePath,bool topLevel,bool shellOrBrowser,bool readOnly) {
            return known&&foreground&&samePath&&topLevel&&!shellOrBrowser&&!readOnly;
        }
    }
    sealed partial class Target {
        // Only the existing, pinned foreground top-level window can be asked to
        // close. Use its normal window pattern; never terminate a process, send
        // input, dismiss a browser tab group, or answer a save dialog.
        internal bool MatchesNamedWindow(Item named) {
            if(named==null||named.Kind!=Kind.App||String.IsNullOrEmpty(named.Path)||owner==null||
               Window==null||!Valid||owner.Self||owner.Browser)return false;
            try{
                bool shell=String.Equals(Path.GetFileName(named.Path),"explorer.exe",StringComparison.OrdinalIgnoreCase);
                if(shell||!Window.Alive||Win.GetForegroundWindow()!=owner.Hwnd)return false;
                int pid; if(Win.GetWindowThreadProcessId(owner.Hwnd,out pid)==0||pid!=owner.Pid || !WindowPrincipal.SameStandardUser(pid))return false;
                using(var process=Process.GetProcessById(pid)){
                    bool exact=String.Equals(Path.GetFullPath(process.MainModule.FileName),Path.GetFullPath(named.Path),StringComparison.OrdinalIgnoreCase);
                    return CloseWindowPolicy.CanPropose(true,owner.Active,exact,process.MainWindowHandle==owner.Hwnd && Win.GetAncestor(owner.Hwnd,2)==owner.Hwnd,shell,false);
                }
            }catch(Exception){return false;}
        }
        internal bool RequestWindowClose(Item named) {
            if(!MatchesNamedWindow(named))return false;
            try{
                var node=Page.Client.ElementFromHandle(owner.Hwnd);
                if(node==null||node.CurrentProcessId!=owner.Pid||node.CurrentNativeWindowHandle!=owner.Hwnd||node.CurrentIsEnabled==0||node.CurrentIsOffscreen!=0)return false;
                var pattern=node.GetCurrentPattern(10009) as IUIAutomationWindowPattern;
                if(pattern==null || pattern.CurrentIsModal!=0 || !Recheck() || !MatchesNamedWindow(named) || !Claim())return false;
                TraceDispatch();pattern.Close();TraceMark(CommandTrace.Code.RequestedNotVerified);return true;
            }catch(Exception){TraceMark(CommandTrace.Code.ProviderFault);return false;}
        }
    }
}
