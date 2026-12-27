using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void Measurements() {
        for(int i=-50;i<=1050;i++) {
            double p=i/10.0;
            bool inRange=i>=0 && i<=1000;
            Check("ScrollMeasurement.Usable",Key(p),inRange,()=>ScrollMeasurement.Usable(p));
            foreach(double after in new[]{p,p+.00001,p+1}) {
                Check("ScrollMeasurement.SamePosition",Key(p,after),inRange && p==after,()=>ScrollMeasurement.SamePosition(p,after));
                Check("ScrollMeasurement.SameView",Key(p,after),p>0 && p<100 && p==after,()=>ScrollMeasurement.SameView(p,after));
            }
            foreach(int direction in Directions) {
                Check("ScrollMeasurement.CanMove",Key(p,direction),inRange && (direction>0?i<1000:i>0),()=>ScrollMeasurement.CanMove(p,direction));
                Check("ScrollMeasurement.Progressed",Key(50,p,direction),inRange && (direction>0?p>50:p<50),
                    ()=>ScrollMeasurement.Progressed(50,p,direction));
                double goal=direction>0?75:25;
                Check("ScrollMeasurement.Reached",Key(50,p,direction,goal),Math.Abs(i-(int)goal*10)<=2,()=>ScrollMeasurement.Reached(50,p,direction,goal));
            }
        }
        // A rounded inclusive boundary is valid. Its adjacent representable
        // value outside the interval must still fail.
        foreach(int dir in Directions)
        foreach(double distance in new[]{.000001,.001,.1,.5,1,3,4,12,30})
        foreach(int side in Directions) {
            double target=50+dir*distance;
            double bound=target+side*Math.Min(.2,Math.Abs(target-50)/20);
            double outside=BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(bound)+side);
            Check("ScrollMeasurement.Reached",Key(50,bound,dir,target),true,()=>ScrollMeasurement.Reached(50,bound,dir,target));
            Check("ScrollMeasurement.Reached",Key(50,outside,dir,target),false,()=>ScrollMeasurement.Reached(50,outside,dir,target));
        }
        foreach(int budget in new[]{Page.NativeScrollProofMs,Page.BrowserScrollProofMs}) {
            int delay=budget==Page.NativeScrollProofMs?16:40;
            for(long elapsed=-2;elapsed<=budget+2;elapsed++)
                Check("ScrollMeasurement.SettleDelay",Key(elapsed,budget),elapsed>=0 && budget-elapsed>=delay?delay:-1,
                    ()=>ScrollMeasurement.SettleDelay(elapsed,budget));
        }
        foreach(double bad in new[]{Double.NaN,Double.NegativeInfinity,Double.PositiveInfinity}) {
            Check("ScrollMeasurement.Usable",Key(bad),false,()=>ScrollMeasurement.Usable(bad));
            Check("ScrollMeasurement.SameView",Key(bad,bad),false,()=>ScrollMeasurement.SameView(bad,bad));
            Check("ScrollMeasurement.SamePosition",Key(bad,bad),false,()=>ScrollMeasurement.SamePosition(bad,bad));
            foreach(int direction in Directions) {
                Check("ScrollMeasurement.CanMove",Key(bad,direction),false,()=>ScrollMeasurement.CanMove(bad,direction));
                Check("ScrollMeasurement.Progressed",Key(50,bad,direction),false,()=>ScrollMeasurement.Progressed(50,bad,direction));
                Check("ScrollMeasurement.Reached",Key(50,bad,direction,80),false,()=>ScrollMeasurement.Reached(50,bad,direction,80));
            }
        }
    }

    static void Tracks() {
        // Vary the location in desktop coordinates including negative monitor
        // origins. A partially overlapping track must not resize the viewport.
        foreach(int left in new[]{-1280,-1,0,11,950})
        foreach(int top in new[]{-900,-3,0,17})
        foreach(int width in new[]{128,301,719})
        foreach(int height in new[]{127,255,602})
        foreach(int orientation in new[]{0,1,2})
        foreach(int dx in new[]{-1,0,1}) {
            int right=left+width,bottom=top+height;
            var h=new ScrollTrack(left+dx,bottom-13,right,bottom,orientation);
            var v=new ScrollTrack(right-13,top+dx,right,bottom,orientation);
            string args=Key(left,top,right,bottom,orientation,dx);
            Check("ScrollTrack.AcrossInside",args,orientation!=2 && dx>=0,()=>h.AcrossInside(left,top,right,bottom));
            Check("ScrollTrack.VerticalInside",args,orientation!=1 && dx>=0,()=>v.VerticalInside(left,top,right,bottom));
            Check("ScrollTrack.ClipBottom",args,orientation!=2 && dx==0?bottom-13:Int32.MinValue,
                ()=>{int end;return h.ClipBottom(left,top,right,bottom,out end)?end:Int32.MinValue;});
            var original=new ScrollTrack(left,bottom-13,right,bottom,orientation);
            Check("ScrollTrack.Same",Key(h.Left,h.Top,h.Right,h.Bottom,orientation,left),dx==0,()=>h.Same(original));
        }
    }

    static void ContentPeers() {
        foreach(int role in new[]{50000,50005,50020,50026})
        foreach(int origin in new[]{-600,0,301})
        foreach(int height in new[]{128,300,701,1100})
        for(int fraction=-4;fraction<=24;fraction++) {
            int y=origin+height*fraction/20;
            int rank=(role!=50020 && role!=50005) || y+14<=origin || y>=origin+height ? 0 :
                (y+14<=origin+height*.25 || y>=origin+height*.75) ? 1 : role==50020?3:2;
            Check("ScrollMeasurement.BodyRank",Key(role,y,y+14,origin,origin+height),rank,
                ()=>ScrollMeasurement.BodyRank(role,y,y+14,origin,origin+height));
        }
        int[] decor={50004,50014,50017,50021,50026,50030,50034,50035};
        int[] excluded={50009,50010,50011,50022,50027,50032,50037,50038};
        int[] containers={50008,50023,50028,50036,50018,50025,50033};
        for(int role=50000;role<=50038;role++)
        foreach(bool hidden in Bits)
        foreach(int start in new[]{-100,-51,-21,-20,-19,-1,0,1,36,75,99,100,101,125}) {
            bool intersects=start>-20 && start<100 && !hidden && !decor.Contains(role);
            Check("ScrollMeasurement.ContentRow",Key(role,hidden,start,start+20,0,100),intersects,
                ()=>ScrollMeasurement.ContentRow(role,hidden,start,start+20,0,100));
            foreach(bool scrolls in Bits) {
                int rank=!intersects || excluded.Contains(role) || scrolls?0:containers.Contains(role)?1:2;
                Check("ScrollMeasurement.AnchorRank",Key(role,hidden,scrolls,start,start+20,0,100),rank,
                    ()=>ScrollMeasurement.AnchorRank(role,hidden,scrolls,start,start+20,0,100));
            }
        }
        foreach(int rank in new[]{0,1,2})
        foreach(bool content in Bits)
        foreach(bool belongs in Bits)
        foreach(int row in new[]{-2,-1,0,1,3,7,11,80,100,301,9000})
        foreach(int column in new[]{-2,-1,0,1,4,8,16,24,32,64}) {
            bool accepts=rank==2 || (rank==1 && content && belongs && row>=0 && column>=0);
            Check("ScrollMeasurement.Eligible",Key(rank,content,belongs,row,column),accepts,
                ()=>ScrollMeasurement.Eligible(rank,content,belongs,row,column));
        }
    }
}
