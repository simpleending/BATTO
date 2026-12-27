using Batto;
using System;
using System.Threading;

internal static partial class FunctionEvaluations {
    static string DescribeMotion(LocalIntentFrame f) {
        if(f==null || f.Advice==IntentAdvice.None)return "none";
        return Key(f.Operation,f.Advice,f.ScrollStep,f.Span,f.FromRanker,f.Id);
    }
    static string Output(Item item) {
        return item==null?"none":Key(item.Kind,item.Step,item.Guide==null?"":item.Guide.Text);
    }
    static void ScrollLanguage() {
        var none=new NamedChoice[0];
        foreach(int sign in Directions)
        foreach(string dir in sign<0?new[]{"up","upward","upwards","higher"}:new[]{"down","downward","downwards","lower"})
        foreach(string verb in new[]{"scroll","scroll this page","scroll the page","move this page","move the page"})
        foreach(string quantity in new[]{"","a bit","a little","a tiny bit","slightly","a wee bit","a tad","a little bit","just a bit","a bit further","a little farther","half a page","half the page","a page","one full page","a whole page"})
        foreach(bool leading in Bits) {
            if(leading && quantity=="")continue;
            string body=verb+" "+(leading?quantity+" "+dir:dir+(quantity==""?"":" "+quantity));
            ScrollSpan size=quantity==""?ScrollSpan.Default:quantity.StartsWith("half")?ScrollSpan.Half:
                quantity.EndsWith("page")?ScrollSpan.Page:ScrollSpan.Small;
            string expected=Key("Scroll","Review",sign*(size==ScrollSpan.Small?1:2),size,false,"");
            string ask="Could you please "+body+"?";
            Check("EnglishRequest.Body",Key(ask),body,()=>EnglishRequest.Body(ask));
            Check("EnglishRequest.Scroll",Key(body),expected,()=>DescribeMotion(EnglishRequest.Scroll(body)));
            Check("LocalIntentResolver.Resolve",Key(ask),expected,()=>DescribeMotion(LocalIntentResolver.Resolve(ask,none,null,CancellationToken.None)));
            string conflict=body+" and "+(sign>0?"up":"down");
            Check("EnglishRequest.Scroll",Key(conflict),"none",()=>DescribeMotion(EnglishRequest.Scroll(conflict)));
            string question=body+"?";
            Check("EnglishRequest.Body",Key(question),(string)null,()=>EnglishRequest.Body(question));
            Check("LocalIntentResolver.Resolve",Key(question),"none",()=>DescribeMotion(LocalIntentResolver.Resolve(question,none,null,CancellationToken.None)));
        }
        foreach(LocalOperation op in Enum.GetValues(typeof(LocalOperation)))
        foreach(IntentAdvice advice in Enum.GetValues(typeof(IntentAdvice)))
        foreach(string id in new[]{"","pane"})
        foreach(bool ranked in Bits)
        foreach(int span in new[]{-1,0,1,2,3,4,Int32.MaxValue})
        foreach(int step in new[]{Int32.MinValue,-3,-2,-1,0,1,2,3,Int32.MaxValue}) {
            var frame=new LocalIntentFrame(op,advice,id,step,ranked,(ScrollSpan)span);
            bool allowed=op==LocalOperation.Scroll && advice==IntentAdvice.Review && id=="" && !ranked &&
                (span==1?(step==1 || step==-1):(span==0 || span==2 || span==3) && (step==2 || step==-2));
            string guide=span<2?"":"scroll "+(step>0?"down":"up")+(span==2?" half a page":" one page");
            Check("Voice.MovementItem",Key(op,advice,id,step,ranked,span),allowed?Key(Kind.Scroll,step,guide):"none",()=>Output(Voice.MovementItem(frame)));
        }
    }

    static void Geometry() {
        // Calculate physical distances from independently constructed layout sizes.
        // Provider percentages alone cannot prove that the document moved.
        for(int viewport=93;viewport<=930;viewport+=31)
        foreach(int range in new[]{45,201,379,1024,4339,1000000})
        foreach(int start in new[]{0,1,range/3,range-1,range})
        foreach(int sign in Directions)
        foreach(bool half in Bits) {
            double before=start*100.0/range, view=viewport*100.0/(viewport+range);
            double end=Math.Max(0,Math.Min(range,start+sign*viewport*(half?.5:1)));
            double expected=100*end/range;
            Check("PaneRequest.PageGoal",Key(before,view,sign,half),true,
                ()=>Math.Abs(PaneRequest.PageGoal(before,view,sign,half)-expected)<1e-8);
        }
        for(int n=1;n<=256;n++)
        foreach(int sign in Directions) {
            int viewport=107+n, range=1024+3*n, shift=sign*(10+n);
            double view=viewport*100.0/(viewport+range), end=50+shift*100.0/range;
            foreach(int actual in new[]{shift,0,-shift,shift*2}) {
                int top=151, bottom=173;
                Check("ScrollMeasurement.AnchorMoved",Key(top,top-actual,50,end,viewport,view),actual==shift,
                    ()=>ScrollMeasurement.AnchorMoved(top,top-actual,50,end,viewport,view));
                foreach(int stretch in new[]{0,4}) {
                    int afterBottom=bottom-actual+stretch;
                    Check("ScrollMeasurement.RowMoved",Key(top,22,top-actual,afterBottom,50,end,viewport,view),actual==shift && stretch==0,
                        ()=>ScrollMeasurement.RowMoved(top,22,top-actual,afterBottom,50,end,viewport,view));
                }
            }
            foreach(double final in new[]{end,50,100-end,(50+end)/2}) {
                Check("ScrollMeasurement.Confirmed",Key(50,end,final,sign,end),final==end,
                    ()=>ScrollMeasurement.Confirmed(50,end,final,sign,end));
            }
        }
        foreach(int focus in new[]{-1,0,1,2,7})
        foreach(int root in new[]{-1,0,1,2,7})
        foreach(bool inside in Bits)
        foreach(bool blocked in Bits)
        for(int mask=0;mask<16;mask++) {
            var ids=new System.Collections.Generic.List<int>();
            for(int i=0;i<4;i++)if((mask&(1<<i))!=0)ids.Add(i);
            int expected=-1;
            if(inside && !blocked) {
                if(ids.Count==1)expected=ids[0];
                if(ids.Contains(root))expected=root;
                if(ids.Contains(focus))expected=focus;
            }
            Check("ScrollChoice.Select",Key(focus,root,String.Join(",",ids),inside,blocked),expected,
                ()=>ScrollChoice.Select(focus,root,ids.ToArray(),inside,blocked));
        }
    }
    static void Timing() {
        foreach(bool warm in Bits)
        foreach(bool fast in Bits)
            Check("RecognitionBudget.Command",Key(warm,fast),(warm?0:30000)+(fast?12500:30000),()=>RecognitionBudget.Command(warm,fast));
        for(int age=-3;age<=10003;age+=9)
            Check("ScrollMeasurement.Fresh",Key(age),age>=0 && age<=10000,()=>ScrollMeasurement.Fresh(age));
        foreach(long age in new long[]{Int64.MinValue,-1,0,1,16,200,5000,9999,10000,10001,10100,30000,Int64.MaxValue})
        foreach(int request in new[]{-1,0,1,2,3,4,Int32.MaxValue})
        foreach(int sign in new[]{-2,-1,0,1,2,Int32.MinValue})
        foreach(bool same in Bits) {
            int step=same && age>=0 && age<=10000 && (sign==-1 || sign==1)?
                (request==0?sign:request==3?2*sign:0):0;
            Check("Catalog.FollowUp",Key(request,sign,same,age),step,()=>Catalog.FollowUp(request,sign,same,age));
        }
        foreach(int limit in new[]{8500,26000,30000,12500,42500,60000,10000,4000,500})
        for(long delay=limit-60;delay<=limit+60;delay++) {
            Check("RecognitionBudget.Within",Key(delay,limit),delay<=limit,()=>RecognitionBudget.Within(delay,limit));
            if(Math.Abs(delay-limit)>5)continue;
            foreach(bool turn in Bits)
            foreach(bool target in Bits)
            foreach(bool bound in Bits)
            foreach(bool cancelled in Bits)
                Check("RecognitionBudget.MayDeliver",Key(turn,target,bound,cancelled,delay,limit),
                    turn && target && bound && !cancelled && delay<=limit,
                    ()=>RecognitionBudget.MayDeliver(turn,target,bound,cancelled,delay,limit));
        }
    }
}
