using Batto;
using NativeUI;
using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;

internal static partial class FunctionEvaluations {
    // A closed, in-memory UIA contract. Unlisted operations throw, including
    // any request to move a pane, focus a field, read text or contact the OS.
    sealed class Provider : RealProxy {
        readonly Func<IMethodCallMessage,object> respond;
        Provider(Type type,Func<IMethodCallMessage,object> response):base(type){respond=response;}
        internal static T Stub<T>(Func<IMethodCallMessage,object> response) where T:class {
            return (T)new Provider(typeof(T),response).GetTransparentProxy();
        }
        public override IMessage Invoke(IMessage msg) {
            var call=(IMethodCallMessage)msg;
            try {return new ReturnMessage(respond(call),null,0,call.LogicalCallContext,call);}
            catch(Exception e){return new ReturnMessage(e,call);}
        }
    }

    delegate bool ReadDirection(IUIAutomationElement node,int direction,out bool can);
    static IUIAutomationElement PositionNode(bool hidden,bool password,bool enabled,string state,double position) {
        var scroll=Provider.Stub<IUIAutomationScrollPattern>(call=>{
            switch(call.MethodName) {
            case "get_CurrentVerticallyScrollable":return state=="horizontal"?0:1;
            case "get_CurrentVerticalScrollPercent":
                if(state=="stale")throw new COMException("Fixture disconnected");
                if(state!="vertical")throw new InvalidOperationException("Unexpected position read");
                return position;
            default:throw new InvalidOperationException(call.MethodName);
            }
        });
        return Provider.Stub<IUIAutomationElement>(call=>{
            switch(call.MethodName) {
            case "get_CurrentIsOffscreen":return hidden?1:0;
            case "get_CurrentIsPassword":return password?1:0;
            case "get_CurrentIsEnabled":return enabled?1:0;
            case "GetCurrentPattern":
                if(hidden || password || !enabled || (int)call.Args[0]!=10004)
                    throw new InvalidOperationException("Unexpected pattern read");
                if(state=="gone")throw new COMException("Fixture gone");
                return state=="absent"?null:scroll;
            default:throw new InvalidOperationException(call.MethodName);
            }
        });
    }

    static void ProviderBounds() {
        foreach(int x in new[]{-2048,-1,0,11,1427})
        foreach(int y in new[]{-889,-8,0,65,904})
        foreach(int w in new[]{0,1,19,832})
        foreach(int h in new[]{1,17,689,701}) {
            var box=new tagRECT{left=x,top=y,right=x+w,bottom=y+h};
            var node=Provider.Stub<IUIAutomationElement>(call=>{
                if(call.MethodName!="get_CurrentBoundingRectangle")throw new InvalidOperationException(call.MethodName);
                return box;
            });
            foreach(int dx in System.Linq.Enumerable.Distinct(new[]{-1,0,w/2,w-1,w}))
            foreach(int dy in System.Linq.Enumerable.Distinct(new[]{-1,0,h/2,h-1,h})) {
                var pt=new Point(x+dx,y+dy);
                Check("Page.ElementContains",Key(x,y,w,h,pt.X,pt.Y),new Rectangle(x,y,w,h).Contains(pt),
                    ()=>Page.ElementContains(node,pt));
            }
        }
    }

    static void ProviderPositions() {
        var vertical=BindDecision<ReadDirection>(typeof(Page),"Vertical");
        var owns=BindDecision<Func<IUIAutomationElement,bool>>(typeof(ScrollGeometry),"OwnsScroll");
        foreach(string s in new[]{"absent","horizontal","vertical"}) {
            var node=PositionNode(false,false,true,s,25);
            Check("ScrollGeometry.OwnsScroll",s,s=="vertical",()=>owns(node));
        }
        foreach(bool hidden in Bits)
        foreach(bool password in Bits)
        foreach(bool enabled in Bits)
        foreach(string s in new[]{"absent","horizontal","vertical","gone","stale"}) {
            // Only vary the numeric sample when this provider actually supplies one.
            bool available=!hidden && !password && enabled && s=="vertical";
            int samples=available?1025:1;
            for(int i=0;i<samples;i++) {
                double position=i*100.0/1024;
                var node=PositionNode(hidden,password,enabled,s,position);
                var description=Key(hidden,password,enabled,s,position);
                Check("Page.CurrentScrollPosition",description,true,()=>{
                    IUIAutomationScrollPattern pattern;
                    double observed;
                    bool ok=Page.CurrentScrollPosition(node,out pattern,out observed);
                    return ok==available && (ok ? pattern!=null && observed==position : observed==-1);
                });
                foreach(int dir in new[]{-1,0,1}) {
                    bool expected=available && (dir==-1 ? i>0 : dir==1 && i<1024);
                    Check("Page.Vertical",Key(description,dir),true,()=>{
                        bool can;
                        return vertical(node,dir,out can)==available && can==expected;
                    });
                }
            }
        }
    }

    static IUIAutomationElement RuntimePeer(int role,int id) {
        if(id<0)return null;
        return Provider.Stub<IUIAutomationElement>(call=>{
            if(call.MethodName!="GetRuntimeId")throw new InvalidOperationException(call.MethodName);
            return new[]{42,role,id};
        });
    }
    static void ProviderDocuments() {
        var node=typeof(IUIAutomationElement);
        var ctor=typeof(Page).GetConstructor(BindingFlags.Instance|BindingFlags.NonPublic,null,
            new[]{node,node,node,node},null);
        if(ctor==null)throw new MissingMethodException("Page");
        Func<int,int,int,int,Page> make=(d,t,f,s)=>(Page)ctor.Invoke(new object[]{
            RuntimePeer(1,d),RuntimePeer(2,t),RuntimePeer(3,f),RuntimePeer(4,s)});
        for(int n=1;n<=64;n++) {
            int doc=n*7,tab=n*11,field=n%2==0?-1:n,search=n%3==0?-1:n;
            var first=make(doc,tab,field,search);
            foreach(bool sameDoc in Bits)
            foreach(bool sameTab in Bits)
            foreach(bool sameField in Bits)
            foreach(bool sameSearch in Bits) {
                var second=make(sameDoc?doc:doc+1,sameTab?tab:tab+1,sameField?field:field+1,sameSearch?search:search+1);
                var key=Key(doc,tab,field,search,sameDoc,sameTab,sameField,sameSearch);
                Check("Page.SameDocument",key,sameDoc && sameTab,()=>first.SameDocument(second));
                Check("Page.Same",key,sameDoc && sameTab && sameField && sameSearch,()=>first.Same(second));
            }
        }
    }
}
