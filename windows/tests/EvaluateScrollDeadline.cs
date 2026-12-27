using System;
using Batto;

internal static partial class FunctionEvaluations {
    static void LastNativePosition() {
        // Only the position read before the deadline can be retained when
        // validating its geometry finishes late. The later read is veto-only.
        foreach(int direction in Directions)
        foreach(long observed in new long[]{-1,0,459,522,590,629,648,649,650,651,652,653,700,910,Int64.MaxValue})
        foreach(double displacement in new[]{-2.0,0,1,2,10,16,32,52,Double.NaN,Double.PositiveInfinity})
        foreach(double drift in new[]{-3.0,-.0000001,0,.0000001,3,Double.NaN})
        foreach(bool targeted in Bits) {
            // Changing the drift on a nonfinite sample often produces the same arguments.
            if(Double.IsNaN(displacement) && drift!=0)continue;
            if(Double.IsInfinity(displacement) && !Double.IsNaN(drift) && drift!=0)continue;
            double initial=50,prior=initial+direction*2;
            double sample=initial+direction*displacement;
            double recheck=sample+drift;
            double? goal=targeted?(double?)(initial+direction*10):null;
            bool valid=observed>=0 && observed<=650 && drift==0 && displacement>=2 && displacement<=50 &&
                (!targeted || displacement==10);
            Check("ScrollMeasurement.RetainNativePosition",Key(initial,prior,sample,recheck,direction,goal,observed),valid,
                ()=>ScrollMeasurement.RetainNativePosition(initial,prior,sample,recheck,direction,goal,observed));
        }
    }
}
