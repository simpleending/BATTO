using System;
using System.Runtime.InteropServices;
using System.Text;
using NativeUI;

namespace Batto {
    // Deliberately narrow. UIA ValuePattern cannot promise undo, and paste could reach a different field.
    sealed class ReviewField {
        [StructLayout(LayoutKind.Sequential)]
        struct Gui {internal int Size,Flags;internal IntPtr Active,Focus,Capture,Menu,Move,Caret;internal Win.Rect Rect;}
        [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint thread,ref Gui info);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder name,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr hwnd,int message,IntPtr w,IntPtr l,int flags,int wait,out IntPtr result);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageTimeoutW")]static extern IntPtr ReplaceText(IntPtr hwnd,int message,IntPtr w,string text,int flags,int wait,out IntPtr result);
        internal Target Target;
        internal string Selection;
        IntPtr field;
        int length,range;
        IUIAutomationElement node;
        static bool Read(IntPtr h,int msg,out int value) {
            IntPtr result;
            bool ok=SendMessageTimeout(h,msg,IntPtr.Zero,IntPtr.Zero,2,150,out result)!=IntPtr.Zero;
            value=unchecked((int)result.ToInt64());return ok;
        }
        internal static ReviewField Bind(Target current) {
            try {
                if(current.IsBrowser || current.IsLauncher || !current.Valid)return null;
                int pid;
                var tid=Win.GetWindowThreadProcessId(current.Handle,out pid);
                var info=new Gui{Size=Marshal.SizeOf(typeof(Gui))};
                if(tid==0 || pid!=current.ProcessId || !GetGUIThreadInfo(tid,ref info) || info.Active!=current.Handle)return null;
                var h=info.Focus;
                var type=new StringBuilder(80);
                if(h==IntPtr.Zero || Win.GetWindowThreadProcessId(h,out pid)!=tid || pid!=current.ProcessId ||
                   Win.GetAncestor(h,2)!=current.Handle || GetClassName(h,type,80)==0 || type.ToString()!="Edit" ||
                   (Win.GetWindowLong(h,-16)&0x08000820)!=0)return null;
                var el=Page.Client.ElementFromHandle(h);
                if(el.CurrentNativeWindowHandle!=h || el.CurrentIsPassword!=0 || el.CurrentIsEnabled==0 ||
                    el.CurrentIsOffscreen!=0 || !Hit.Safe(el.CurrentName??""))return null;
                int size,sel,mask;
                if(!Read(h,0xD2,out mask) || mask!=0 || !Read(h,14,out size) || size>60000 ||
                    !Read(h,0xB0,out sel) || sel==-1)return null;
                int count=(int)((uint)sel>>16)-(sel&65535);
                if(count<0 || count>4096)return null;
                string selected="";
                if(count>0) {
                    var pattern=el.GetCurrentPattern(10014) as IUIAutomationTextPattern;
                    if(pattern==null)return null;
                    var ranges=pattern.GetSelection();
                    if(ranges.Length!=1)return null;
                    selected=ranges.GetElement(0).GetText(4097);
                    if(selected.Length!=count)return null;
                }
                // Use the owning GUI thread for classic Edit focus. UIA's global keyboard
                // focus can lag that thread and can be absent on a non-input desktop.
                if(!GetGUIThreadInfo(tid,ref info) || info.Active!=current.Handle || info.Focus!=h || !current.Valid)return null;
                return new ReviewField{Target=current,field=h,node=el,length=size,range=sel,Selection=selected};
            } catch(Exception){return null;}
        }
        internal bool Replace(string text) {
            try {
                if(String.IsNullOrEmpty(text) || text.Length>4096 || text.IndexOf('\0')>=0)return false;
                var other=Bind(Target);
                int limit;
                if(other==null || other.field!=field || other.range!=range || other.length!=length ||
                   other.Selection!=Selection || Page.Client.CompareElements(node,other.node)==0 ||
                   !Read(field,0xD5,out limit) || length+text.Length-Selection.Length>limit)return false;
                var info=new Gui{Size=Marshal.SizeOf(typeof(Gui))};
                int pid,now;
                var tid=Win.GetWindowThreadProcessId(field,out pid);
                if(tid==0 || pid!=Target.ProcessId || !Read(field,0xB0,out now) || now!=range ||
                   !GetGUIThreadInfo(tid,ref info) || info.Active!=Target.Handle || info.Focus!=field || !Target.Claim())return false;
                IntPtr result;
                int undo,after;
                return ReplaceText(field,0xC2,new IntPtr(1),text,2,250,out result)!=IntPtr.Zero &&
                    Read(field,0xC6,out undo) && undo!=0 && Read(field,14,out after) &&
                    after==length-Selection.Length+text.Length && Target.Valid;
            }catch(Exception){return false;}
        }
    }
}
