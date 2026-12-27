using Batto;
using System;
using System.Linq;
using Code=Batto.CommandTrace.Code;
using Attempt=Batto.CommandTrace.Attempt;
using Source=Batto.CommandTrace.Input;
using Operation=Batto.CommandTrace.Operation;

internal static partial class FunctionEvaluations {
    // The trace has a single active slot. Clear reuses numeric IDs, so a result
    // from before the clear must be inert even when all displayed IDs coincide.
    static void TraceOwnership() {
        var type=typeof(CommandTrace);
        var current=BindDecision<Func<CommandTrace,Attempt,bool>>(type,"Current");
        var live=BindDecision<Func<CommandTrace,Attempt,bool>>(type,"Live");
        var add=BindDecision<Action<CommandTrace,Attempt,Code,int>>(type,"Add");
        var identify=BindDecision<Action<CommandTrace,Attempt,Operation>>(type,"Identify");
        var dispatch=BindDecision<Action<CommandTrace,Attempt>>(type,"Dispatch");
        var close=BindDecision<Action<CommandTrace,Code>>(type,"Close");
        var clamp=BindDecision<Func<long,int>>(type,"Clamp");
        var times=Enumerable.Range(-320,641).SelectMany(delta=>new[]{(long)delta,60000L+delta})
            .Concat(new[]{long.MinValue,(long)int.MinValue,(long)int.MaxValue,long.MaxValue});
        foreach(long t in times)
            Check("CommandTrace.Clamp",Key(t),t<0?0:t>60000?60000:(int)t,()=>clamp(t));
        foreach(Source source in Enum.GetValues(typeof(Source)))
        foreach(Operation op in Enum.GetValues(typeof(Operation))) {
            foreach(int ms in new[]{0,1,20,150,650,2000,59999,60000})
            foreach(string phase in new[]{"current","ended","replaced","reused","stopped","foreign"}) {
                var trace=new CommandTrace();trace.Start();
                var item=trace.Begin(source);item.Identify(op);item.Capture(Code.GateOnset,ms);
                switch(phase) {
                    case "ended":trace.End(item,Code.Cancelled);break;
                    case "replaced":trace.Begin(source);break;
                    case "reused":trace.Clear();trace.Begin(source);break;
                    case "stopped":trace.Stop();break;
                    case "foreign":trace=new CommandTrace();trace.Start();trace.Begin(source);break;
                }
                string key=Key(source,op,ms,phase);
                bool authorized=phase=="current";
                string before=trace.Snapshot(), original=item.Render();
                Check("CommandTrace.Current",key,authorized,()=>current(trace,item));
                Check("CommandTrace.Live",key,authorized,()=>live(trace,item));
                Check("CommandTrace.Add",key,true,()=>{
                    add(trace,item,Code.Sealed,ms);
                    return authorized?item.Render().EndsWith(" Sealed("+ms+"ms)",StringComparison.Ordinal):
                        original==item.Render() && trace.Snapshot()==before;
                });
                Operation replacement=op==Operation.Scroll?Operation.Other:Operation.Scroll;
                Check("CommandTrace.Identify",key,true,()=>{
                    identify(trace,item,replacement);
                    return authorized?item.Category==replacement:
                        original==item.Render() && trace.Snapshot()==before;
                });
                Check("CommandTrace.Dispatch",key,true,()=>{
                    dispatch(trace,item);
                    return authorized?item.Dispatches==1 && item.Render().EndsWith(" Dispatch",StringComparison.Ordinal):
                        item.Dispatches==0 && original==item.Render() && trace.Snapshot()==before;
                });
            }
            foreach(var code in new[]{Code.Cancelled,Code.Finished,Code.AttemptRetired,Code.Interrupted,Code.TraceStopped})
            foreach(int requests in new[]{0,1,2,45,46,47,98,99,100}) {
                var trace=new CommandTrace();trace.Start();
                var item=trace.Begin(source);item.Identify(op);
                for(int i=0;i<requests;i++)item.Dispatch();
                Check("CommandTrace.Close",Key(source,op,code,requests),true,()=>{
                    close(trace,code);
                    string row=item.Render();
                    close(trace,Code.TraceReplaced);
                    bool completed=code==Code.Finished && requests==0;
                    return !item.Live && item.Closed && item.Render()==row &&
                        row.EndsWith(" "+code,StringComparison.Ordinal) &&
                        row.Contains(completed?" | finished":" | retired/incomplete") &&
                        item.Dispatches==Math.Min(99,requests) && item.Truncated==(requests>46);
                });
            }
        }
    }
}
