using Batto;
using NativeUI;
using System;
using System.Reflection;

// The actual Target constructor installs hooks and captures focus. Only this
// evaluation binary supplies an inert scope and a page of in-memory providers.
// Field initializers, validity checks and the production callbacks stay intact.
namespace Batto {
    sealed partial class Target {
        internal Target(IWindowScope scope,Page snapshot,int verified) {
            owner=scope;
            page=snapshot;
            VerifiedScrollStep=verified;
        }
    }
}

internal static partial class FunctionEvaluations {
    sealed class MemoryWindow : IWindowScope {
        public IntPtr Hwnd {get;private set;}
        public bool Active {get;set;}
        internal MemoryWindow(int window,bool active) {Hwnd=new IntPtr(window);Active=active;}
        public int Pid {get{throw new InvalidOperationException();}}
        public string App {get{throw new InvalidOperationException();}}
        public bool Self {get{throw new InvalidOperationException();}}
        public bool Browser {get{throw new InvalidOperationException();}}
        public bool Focused(IUIAutomationElement document,IUIAutomationElement editor) {throw new InvalidOperationException();}
    }

    static void RepeatTargets() {
        var element=typeof(IUIAutomationElement);
        var ctor=typeof(Page).GetConstructor(BindingFlags.Instance|BindingFlags.NonPublic,null,
            new[]{element,element,element,element},null);
        if(ctor==null)throw new MissingMethodException("Page");
        var pages=new Page[9];
        // Page 0 is absent. Each pair shares a document/tab but changes
        // focused editor. A different pair changes the tab or document.
        for(int i=0;i<8;i++)
            pages[i+1]=(Page)ctor.Invoke(new object[]{RuntimePeer(1,i/4),RuntimePeer(2,i/2%2),RuntimePeer(3,i%2),null});
        for(int prior=0;prior<pages.Length;prior++)
        for(int next=0;next<pages.Length;next++)
        foreach(bool sameWindow in Bits)
        foreach(bool active in Bits)
        foreach(bool stayed in Bits)
        foreach(bool interrupted in Bits)
        foreach(bool retired in Bits)
        using(var previous=new Target(new MemoryWindow(1,stayed),pages[prior],2))
        using(var current=new Target(new MemoryWindow(sameWindow?1:2,active),pages[next],0)) {
            if(retired)previous.Interrupt();
            if(interrupted)current.Interrupt();
            bool same=sameWindow && stayed && active && !interrupted && !retired &&
                prior!=0 && next!=0 && (prior-1)/2==(next-1)/2;
            Check("Target.SameDocument",Key(prior,next,sameWindow,active,stayed,interrupted,retired),same,
                ()=>current.SameDocument(previous));
        }

        foreach(string context in new[]{"same","editor","tab","document","inactive","old inactive","other window",
                "cancel","old cancel","no page","old no page","no prior","no current"})
        foreach(int step in context=="no prior"?new[]{0}:new[]{-4,-2,-1,0,1,2,4})
        using(var previous=context=="no prior"?null:new Target(new MemoryWindow(1,context!="old inactive"),
                    pages[context=="old no page"?0:1],step))
        using(var current=context=="no current"?null:new Target(new MemoryWindow(context=="other window"?2:1,context!="inactive"),
                    pages[context=="no page"?0:context=="editor"?2:context=="tab"?3:context=="document"?5:1],0)) {
            if(context=="old cancel")previous.Interrupt();
            if(context=="cancel")current.Interrupt();
            foreach(int direction in new[]{-2,-1,0,1,2})
            foreach(long age in new[]{Int64.MinValue,-1,0,1,500,9999,10000,10001,Int32.MaxValue,Int64.MaxValue}) {
                bool eligible=(context=="same" || context=="editor") && age>=0 && age<=10000 &&
                    (direction==1 && step>0 || direction==-1 && step<0);
                Check("Voice.RepeatScroll",Key(context,step,direction,age),true,()=>{
                    var result=Voice.RepeatScroll(current,previous,direction,age);
                    return eligible ? result!=null && result.Kind==Kind.Scroll && result.Step==step &&
                        Object.ReferenceEquals(result.ScrollSource,previous) : result==null;
                });
            }
        }
    }

    static void TargetEvents() {
        var changed=typeof(Target).GetMethod("Changed",BindingFlags.Instance|BindingFlags.NonPublic);
        if(changed==null)throw new MissingMethodException("Target.Changed");
        // A browser selection, top-level title change or departure retires
        // the turn. Transient departures cannot be erased by returning focus.
        foreach(bool active in Bits)
        foreach(bool interrupted in Bits)
        foreach(string palette in new[]{"none","allowed"})
        foreach(uint kind in new uint[]{3,0x8006,0x800C})
        foreach(int handle in new[]{0,1,2,3})
        foreach(int obj in new[]{0,-4,-8,1})
        foreach(int child in new[]{0,1,2})
        using(var current=new Target(new MemoryWindow(1,active),null,0)) {
            if(interrupted)current.Interrupt();
            if(palette!="none")current.AllowPalette(new IntPtr(2));
            bool foreground=kind==3 && handle!=1 && !(handle==2 && palette=="allowed");
            bool title=kind==0x800C && handle==1 && obj==0;
            bool retired=interrupted || foreground || title || kind==0x8006;
            Check("Target.Changed",Key(active,interrupted,palette,kind,handle,obj,child),true,()=>{
                changed.Invoke(current,new object[]{IntPtr.Zero,kind,new IntPtr(handle),obj,child,0U,0U});
                changed.Invoke(current,new object[]{IntPtr.Zero,3U,new IntPtr(1),0,0,0U,0U});
                return current.Cancellation.IsCancellationRequested==retired && current.Valid==(active && !retired);
            });
        }
    }
}
