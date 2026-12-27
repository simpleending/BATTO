using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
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
        [DllImport("user32.dll")]static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")]static extern bool IsWindowUnicode(IntPtr h);
        [DllImport("imm32.dll")]static extern bool ImmIsIME(IntPtr layout);
        [DllImport("imm32.dll")]static extern IntPtr ImmGetContext(IntPtr hwnd);
        [DllImport("imm32.dll")]static extern bool ImmReleaseContext(IntPtr hwnd,IntPtr context);
        [DllImport("imm32.dll",EntryPoint="ImmGetCompositionStringW")]static extern int ImmGetCompositionString(IntPtr context,int index,IntPtr output,int bytes);
        delegate bool Child(IntPtr h,IntPtr data);
        [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr h,Child callback,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageTimeoutW")]static extern IntPtr ReadText(IntPtr hwnd,int message,IntPtr w,StringBuilder text,int flags,int wait,out IntPtr result);
        internal Target Target;
        internal bool Literal;
        string beforeDigest;
        bool multiline;
        bool discovered;
        internal string Selection;
        internal string Label;
        IntPtr field;
        int length,range;
        IUIAutomationElement node;
        static bool Read(IntPtr h,int msg,out int value) {
            IntPtr result;
            bool ok=SendMessageTimeout(h,msg,IntPtr.Zero,IntPtr.Zero,2,150,out result)!=IntPtr.Zero;
            value=unchecked((int)result.ToInt64());return ok;
        }
        internal static IntPtr CaptureFocus(Target current) {
            try {
                int pid;
                uint tid=Win.GetWindowThreadProcessId(current.Handle,out pid);
                var info=new Gui{Size=Marshal.SizeOf(typeof(Gui))};
                return tid!=0 && pid==current.ProcessId && GetGUIThreadInfo(tid,ref info) && info.Active==current.Handle ? info.Focus : IntPtr.Zero;
            }catch(Exception){return IntPtr.Zero;}
        }
        internal static bool LiteralFocus(Target target,IntPtr field) {
            int pid;uint tid=Win.GetWindowThreadProcessId(field,out pid);
            var info=new Gui{Size=Marshal.SizeOf(typeof(Gui))};
            return target.Valid && tid!=0 && pid==target.ProcessId && Win.GetAncestor(field,2)==target.Handle &&
                GetGUIThreadInfo(tid,ref info) && (info.Active==target.Handle || info.Active==field) && info.Focus==field;
        }
        static bool Plain(IntPtr h,Target t,uint tid,bool literal,out bool multiple) {
            multiple=false;
            int pid;
            var type=new StringBuilder(80);
            if(h==IntPtr.Zero || Win.GetWindowThreadProcessId(h,out pid)!=tid || pid!=t.ProcessId ||
               Win.GetAncestor(h,2)!=t.Handle || GetClassName(h,type,80)==0 || type.ToString()!="Edit")return false;
            int style=Win.GetWindowLong(h,-16);
            multiple=(style&4)!=0;
            if((style&0x08000820)!=0)return false;
            // Refuse controls which can transform text, as well as active IME keyboard layouts.
            if(literal) {
                var layout=GetKeyboardLayout(tid);
                int language=(int)(layout.ToInt64()&0x3ff);
                if((style&0x2418)!=0 || layout==IntPtr.Zero || !IsWindowUnicode(h))return false;
                var context=ImmGetContext(h);
                if(context==IntPtr.Zero) {
                    if(ImmIsIME(layout)||language==4||language==0x11||language==0x12)return false;
                }else try {
                    int composing=ImmGetCompositionString(context,8,IntPtr.Zero,0);
                    if(composing!=0 && composing!=-1)return false;
                }finally{ImmReleaseContext(h,context);}
            }
            return true;
        }
        static bool Sensitive(string label) {
            const string special=@"password|passcode|security.?code|credit.?card|one.?time.?code|access.?token|account.?number";
            if(!Hit.Safe(label) || Regex.IsMatch(label,special,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return true;
            // Automation IDs often join the same words with underscores,
            // digits or case changes. Match whole words so "pinned" stays safe.
            var words=Regex.Replace(label,@"[\W_]+|(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])|(?<=[A-Za-z])(?=[0-9])|(?<=[0-9])(?=[A-Za-z])"," ").ToLowerInvariant();
            return !Hit.Safe(words) || Regex.IsMatch(words,special+@"|pass (?:word|code)");
        }
        static bool SafeContext(IUIAutomationElement node,IntPtr owner) {
            // Inspect metadata only, within this owning window. A sensitive parent is a veto.
            for(int depth=0;depth<16 && node!=null;depth++) {
                if(node.CurrentIsPassword!=0 || Sensitive(node.CurrentName??"") ||
                   Sensitive(node.CurrentAutomationId??"") || Sensitive(node.CurrentHelpText??""))return false;
                if(node.CurrentNativeWindowHandle==owner)return true;
                node=Page.Client.RawViewWalker.GetParentElement(node);
            }
            return false;
        }
        static IUIAutomationElement SafeNode(IntPtr h,Target t,bool literal) {
            var el=Page.Client.ElementFromHandle(h);
            return el.CurrentNativeWindowHandle==h && el.CurrentIsPassword==0 && el.CurrentIsEnabled!=0 &&
                   el.CurrentIsOffscreen==0 && Hit.Safe(el.CurrentName??"") && (!literal || SafeContext(el,t.Handle)) ? el : null;
        }
        static string Value(IntPtr h,int length) {
            if(length<0 || length>60000)return null;
            var b=new StringBuilder(length+1);
            IntPtr count;
            return ReadText(h,13,new IntPtr(length+1),b,2,150,out count)!=IntPtr.Zero &&
                count.ToInt64()==length && b.Length==length ? b.ToString() : null;
        }
        static string Digest(string text) {
            var raw=new byte[text.Length*2];
            Buffer.BlockCopy(text.ToCharArray(),0,raw,0,raw.Length);
            using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(raw));
        }
        internal static ReviewField Bind(Target current,bool literal=false) {
            try {
                if(current.IsBrowser || current.IsLauncher || !current.Valid)return null;
                int pid;
                var tid=Win.GetWindowThreadProcessId(current.Handle,out pid);
                var info=new Gui{Size=Marshal.SizeOf(typeof(Gui))};
                if(tid==0 || pid!=current.ProcessId || !GetGUIThreadInfo(tid,ref info) || info.Active!=current.Handle)return null;
                var initial=info.Focus;
                var h=initial;
                if(literal && (current.InitialEditFocus==IntPtr.Zero || h!=current.InitialEditFocus))return null;
                bool multiple;
                bool choose=false;
                if(!Plain(h,current,tid,literal,out multiple)) {
                    // A focused unsafe Edit is a refusal, not permission to select a different editor.
                    var type=new StringBuilder(80);
                    if(!literal || GetClassName(h,type,80)==0 || type.ToString()=="Edit" || !SafeContext(Page.Client.ElementFromHandle(h),current.Handle))return null;
                    var found=new List<IntPtr>();int visits=0;
                    EnumChildWindows(current.Handle,(candidate,data)=>{
                        if(++visits>128)return false;
                        bool many;
                        if(Win.IsWindowVisible(candidate) && Plain(candidate,current,tid,true,out many))found.Add(candidate);
                        return true;
                    },IntPtr.Zero);
                    if(visits>128)return null;
                    // No model or guessed names can grant focus: exactly one eligible visible composer.
                    var options=new List<IntPtr>();
                    foreach(var candidate in found) {
                        bool many;
                        if(!Plain(candidate,current,tid,true,out many))continue;
                        var n=SafeNode(candidate,current,true);
                        if(n==null || n.CurrentIsKeyboardFocusable==0)continue;
                        string name=n.CurrentName??"";
                        if(LiteralDraft.UnclearComposer(name))return null;
                        if(LiteralDraft.Composer(name,many))options.Add(candidate);
                    }
                    if(options.Count!=1)return null;
                    h=options[0];choose=true;
                    if(!Plain(h,current,tid,true,out multiple))return null;
                }
                var el=SafeNode(h,current,literal);
                if(el==null)return null;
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
                string snapshot=literal?Value(h,size):null;
                if(literal) {
                    int start=sel&65535, end=(int)((uint)sel>>16), now, currentLength;
                    if(snapshot==null || start>end || end>snapshot.Length ||
                        snapshot.Substring(start,end-start)!=selected ||
                        !Read(h,0xB0,out now) || now!=sel || !Read(h,14,out currentLength) || currentLength!=size)return null;
                }
                if(!GetGUIThreadInfo(tid,ref info) || info.Active!=current.Handle || info.Focus!=initial || !current.Valid)return null;
                return new ReviewField{Target=current,field=h,node=el,length=size,range=sel,Selection=selected,
                    Literal=literal,Label=el.CurrentName??"",multiline=multiple,discovered=choose,beforeDigest=literal?Digest(snapshot):null};
            } catch(Exception){return null;}
        }
        internal bool Replace(string text) {
            try {
                if(String.IsNullOrEmpty(text) || text.Length>4096 || text.IndexOf('\0')>=0)return false;
                if(Literal && !LiteralDraft.Fits(text,multiline))return false;
                if(Literal)Target.GuardInput();
                var other=Bind(Target,Literal);
                int limit;
                if(other==null || other.field!=field || other.range!=range || other.length!=length ||
                   other.Selection!=Selection || Page.Client.CompareElements(node,other.node)==0 ||
                   !Read(field,0xD5,out limit) || length+text.Length-Selection.Length>limit)return false;
                string expected=null;
                if(Literal) {
                    if(other.beforeDigest!=beforeDigest || other.Label!=Label || other.multiline!=multiline || other.discovered!=discovered)return false;
                    string old=Value(field,length);
                    if(old==null || Digest(old)!=beforeDigest)return false;
                    int start=range&65535;
                    if(start>old.Length || Selection.Length>old.Length-start)return false;
                    expected=old.Substring(0,start)+text+old.Substring(start+Selection.Length);
                    if(expected==old)return false;
                    if(discovered) {
                        if(!Target.Valid || !Target.Recheck() || CaptureFocus(Target)!=Target.InitialEditFocus)return false;
                        if(!Target.FocusLiteralEditor(field,other.node))return false;
                    }
                }
                var info=new Gui{Size=Marshal.SizeOf(typeof(Gui))};
                int pid,now;bool multiple;
                var tid=Win.GetWindowThreadProcessId(field,out pid);
                if(tid==0 || pid!=Target.ProcessId || (Literal && !Plain(field,Target,tid,true,out multiple)) || !Read(field,0xB0,out now) || now!=range ||
                   !GetGUIThreadInfo(tid,ref info) || (info.Active!=Target.Handle && !(Literal && discovered && info.Active==field)) || info.Focus!=field)return false;
                if(Literal) {
                    var safe=SafeNode(field,Target,true);
                    if(safe==null || (safe.CurrentName??"")!=Label || Page.Client.CompareElements(node,safe)==0)return false;
                    var current=Value(field,length);
                    if(current==null || Digest(current)!=beforeDigest ||
                        !Read(field,0xB0,out now) || now!=range || !LiteralFocus(Target,field) ||
                        !Read(field,0xD5,out limit) || expected.Length>limit)return false;
                }
                if(!Target.Claim())return false;
                IntPtr result;
                int undo,after;
                return ReplaceText(field,0xC2,new IntPtr(1),text,2,250,out result)!=IntPtr.Zero &&
                    Read(field,0xC6,out undo) && undo!=0 && Read(field,14,out after) &&
                    after==length-Selection.Length+text.Length && Target.Valid &&
                    (!Literal || Value(field,after)==expected);
            }catch(Exception){return false;}
        }
    }
}
