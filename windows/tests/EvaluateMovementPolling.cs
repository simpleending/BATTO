using Batto;
using NativeUI;
using System;
using System.Diagnostics;

internal static partial class FunctionEvaluations {
    // Native UIA constructs the two condition objects used by ScrollGeometry.
    // Every element, rectangle, position and FindAll result belongs to this
    // in-memory provider. No HWND, focused element or global tree is queried.
    sealed class PollPane {
        internal readonly IUIAutomationElement Element;
        internal readonly IUIAutomationScrollPattern Pattern;
        internal readonly ScrollGeometry Geometry;
        internal tagRECT Box;
        internal double View;
        internal int Reads;
        internal double[] Samples;
        internal bool Hidden,Locked,Disabled;
        internal PollPane(tagRECT box,double view) {
            Box=box;View=view;
            var empty=Provider.Stub<IUIAutomationElementArray>(call=>{
                if(call.MethodName=="get_Length")return 0;
                throw new InvalidOperationException(call.MethodName);
            });
            Pattern=Provider.Stub<IUIAutomationScrollPattern>(call=>{
                switch(call.MethodName) {
                case "get_CurrentVerticalViewSize":return View;
                case "get_CurrentVerticallyScrollable":return 1;
                case "get_CurrentVerticalScrollPercent":
                    if(Samples==null || Reads>=Samples.Length)throw new InvalidOperationException("Unplanned sample");
                    return Samples[Reads++];
                default:throw new InvalidOperationException(call.MethodName);
                }
            });
            Element=Provider.Stub<IUIAutomationElement>(call=>{
                switch(call.MethodName) {
                case "get_CurrentBoundingRectangle":return Box;
                case "get_CurrentControlType":return 50033;
                case "get_CurrentIsOffscreen":return Hidden?1:0;
                case "get_CurrentIsPassword":return Locked?1:0;
                case "get_CurrentIsEnabled":return Disabled?0:1;
                case "GetCurrentPattern":
                    if((int)call.Args[0]!=10004)throw new InvalidOperationException("Unexpected pattern");
                    return Pattern;
                case "FindAll":
                    if((TreeScope)call.Args[0]!=TreeScope.TreeScope_Children)throw new InvalidOperationException("Unbounded search");
                    return empty;
                default:throw new InvalidOperationException(call.MethodName);
                }
            });
            Geometry=new ScrollGeometry(Element,Pattern,false);
            if(Geometry.HasAnchor)throw new Exception("Empty provider cannot supply row proof");
        }
    }
    static void PaneRectangleChecks() {
        var bounds=BindDecision<Func<ScrollGeometry,IUIAutomationElement,tagRECT>>(typeof(ScrollGeometry),"Bounds");
        foreach(int x in new[]{-3840,-1512,-49,-1,0,27,661,1920})
        foreach(int y in new[]{-1024,-27,0,58,1017})
        foreach(int width in new[]{1,37,319,440,1279,1920})
        foreach(int height in new[]{1,127,144,689,701}) {
            var b=new tagRECT{left=x,top=y,right=x+width,bottom=y+height};
            var p=new PollPane(b,20);
            Check("ScrollGeometry.Bounds",Key(x,y,width,height),true,()=>{
                var result=bounds(p.Geometry,p.Element);
                return result.left==x && result.top==y && result.right==x+width && result.bottom==y+height;
            });
            // Distinct viewport changes while the initial clip stays pinned.
            foreach(string change in new[]{"none","left","right","top","bottom","view","missing"}) {
                p.Box=b;p.View=20;
                if(change=="left")p.Box.left--;
                if(change=="right")p.Box.right++;
                if(change=="top")p.Box.top--;
                if(change=="bottom")p.Box.bottom++;
                if(change=="view")p.View+=.000002;
                if(change=="missing")p.View=Double.NaN;
                string key=Key(x,y,width,height,change);
                Check("ScrollGeometry.SameViewport",key,change=="none",()=>p.Geometry.SameViewport(p.Element,p.Pattern));
                Check("ScrollGeometry.Matches",key,change=="none",()=>p.Geometry.Matches(p.Element));
            }
        }
    }

    static void PollMovement() {
        var p=new PollPane(new tagRECT{left=5,top=-3,right=605,bottom=686},20);
        foreach(int sign in Directions)
        foreach(int span in new[]{3,10})
        for(int start=23;start<=73;start++) {
            double goal=start+sign*span;
            foreach(string scenario in new[]{"goal","opposite","invalid","hidden","password","disabled","changed","canceled","late"})
                PollCase(p,start,sign,goal,scenario,scenario=="goal",new[]{scenario=="opposite"?start-sign:scenario=="invalid"?Double.NaN:goal});
            if(start%10!=0)continue;
            double part=start+sign*span*.5;
            PollCase(p,start,sign,goal,"monotone",true,new[]{part,goal});
            PollCase(p,start,sign,goal,"still then move",true,new[]{(double)start,goal});
            PollCase(p,start,sign,goal,"past then back",false,new[]{goal+sign,goal});
            PollCase(p,start,sign,goal,"partial reversal",false,new[]{part,part-sign*.25,goal});
            PollCase(p,start,sign,goal,"returned to start",false,new[]{part,(double)start,goal});
        }
    }
    static void PollCase(PollPane p,double before,int direction,double goal,string scenario,bool expected,double[] samples) {
        foreach(int budget in new[]{Page.NativeScrollProofMs,Page.BrowserScrollProofMs})
            CheckPoll(p,before,direction,goal,scenario,expected,samples,budget);
    }
    static void CheckPoll(PollPane p,double before,int direction,double goal,string scenario,bool expected,double[] samples,int budget) {
        p.Reads=0;p.Samples=samples;p.View=scenario=="changed"?23:20;
        p.Hidden=scenario=="hidden";p.Locked=scenario=="password";p.Disabled=scenario=="disabled";
        int reads=expected?samples.Length:samples.Length>1?2:(p.Hidden || p.Locked || p.Disabled || scenario=="canceled")?0:1;
        string verdict=Key(expected,expected?goal:before,reads);
        Check("Page.WaitForScrollMovement",Key(before,direction,goal,budget,scenario),verdict,()=>{
            double after;
            bool accepted=Page.WaitForScrollMovement(p.Element,before,direction,Stopwatch.StartNew(),
                budget,()=>scenario!="canceled" && (scenario!="late" || p.Reads==0),
                p.Geometry,goal,out after);
            return Key(accepted,after,p.Reads);
        });
    }
}
