using Batto;
using System;
using System.Linq;
using System.Threading;
using Code=Batto.CommandTrace.Code;
using Operation=Batto.CommandTrace.Operation;

internal static partial class FunctionEvaluations {
    // Each row starts with a different actual capture or sealed history.
    // No transcript, audio value, target name or app identifier is logged.
    static void TraceLifetimes() {
        foreach(CommandTrace.Input source in Enum.GetValues(typeof(CommandTrace.Input)))
        foreach(var op in new[]{Operation.Scroll,Operation.ScrollPosition,Operation.SearchFocus,Operation.ComposerFocus})
        for(int ms=20;ms<=1800;ms+=20) {
            string key=Key(source,op,ms);
            var trace=new CommandTrace();
            trace.Start();
            var turn=trace.Begin(source);
            turn.Identify(op);
            Check("CommandTrace.Attempt.Capture",key,true,()=>{
                turn.Capture(Code.Sealed,ms);
                return turn.Render().Contains("Sealed("+ms+"ms)");
            });
            Check("CommandTrace.Attempt.Mark",key,true,()=>{
                turn.Mark(Code.BindingAccepted);
                return turn.Render().EndsWith(" BindingAccepted",StringComparison.Ordinal);
            });
            Check("CommandTrace.InputObserved",key,true,()=>{
                trace.InputObserved();return trace.Snapshot().Contains("Clear: 1\r\n");
            });
            Check("CommandTrace.Attempt.Dispatch",key,true,()=>{
                turn.Dispatch();return turn.Dispatches==1 && turn.Render().EndsWith(" Dispatch",StringComparison.Ordinal);
            });
            bool acknowledged=ms%40==0;
            if(acknowledged)turn.Mark(Code.EffectVerified);
            string expected=acknowledged?"finished":"retired/incomplete";
            Check("CommandTrace.End",key,true,()=>{
                trace.End(turn,Code.Finished);
                return turn.Closed && !turn.Live && turn.Render().Contains("observed | "+expected);
            });
            var sealedRow=turn.Render();
            Check("CommandTrace.Attempt.Render",key,true,()=>{
                turn.Dispatch();turn.Mark(Code.RequestedNotVerified);turn.Identify(Operation.Other);
                var text=turn.Render();
                return text==sealedRow && text.StartsWith("#1 "+source+" "+op+" | dispatch=1 observed") &&
                    text.EndsWith(" Finished",StringComparison.Ordinal) && text.Contains(" EffectVerified")==acknowledged;
            });
            Check("CommandTrace.Begin",key,true,()=>{
                turn=trace.Begin(source);
                return turn.Number==2 && turn.Live && turn.Dispatches==0 && turn.Category==Operation.None;
            });
            Check("CommandTrace.Attempt.Identify",key,true,()=>{
                turn.Identify(op);
                return turn.Category==op && turn.Render().StartsWith("#2 "+source+" "+op+" |");
            });
            Check("CommandTrace.Stop",key,true,()=>{
                trace.Stop();return !turn.Live && !trace.Enabled && turn.Closed && turn.Render().Contains("TraceStopped");
            });
            Check("CommandTrace.Snapshot",key,true,()=>{
                string last=trace.Snapshot(1);
                return !last.Contains("#1 ") && last.Contains("#2 ") && trace.Snapshot(2).Contains(sealedRow) &&
                    trace.Snapshot(0).IndexOf('#')<0;
            });
            Check("CommandTrace.Start",key,true,()=>{
                trace.Start();return trace.Enabled && !turn.Live && trace.Snapshot().Contains(sealedRow);
            });
            Check("CommandTrace.Clear",key,true,()=>{
                trace.Clear();return trace.Enabled && !trace.HasRows && trace.Snapshot().Contains("Clear: 0\r\n");
            });
            // These mutators are owner-only. Test their serialization on a
            // detached record, leaving the trace's own active slot untouched.
            var detached=new CommandTrace.Attempt(trace,1,source);
            detached.Category=op;
            Check("CommandTrace.Attempt.Append",key,true,()=>{
                detached.Append(Code.GateOnset,ms);return detached.Render().EndsWith(" GateOnset("+ms+"ms)");
            });
            Check("CommandTrace.Attempt.Finish",key,true,()=>{
                detached.Finish(Code.Cancelled);
                return detached.Closed && detached.Render().Contains("retired/incomplete") && detached.Render().EndsWith(" Cancelled");
            });
        }
    }
    static void ObservationLifetimes() {
        string[] descriptions={"no catalog action matched","requires confirmation","checking the target","load is not verified","could not be claimed","no action was dispatched"};
        for(int i=0;i<1024;i++) {
            int count=32+2*i;
            var input=new byte[count+4];
            short peak=(short)(i%2==0?-(1024+13*i):(4096+11*i));
            input[0]=input[count+2]=0;input[1]=input[count+3]=128;
            input[count]=(byte)peak;input[count+1]=(byte)(peak>>8);
            var d=new VoiceDiagnostics();d.Enable(true);
            var window=input.Skip(2).Take(count).ToArray();
            string key=Key(count,peak);
            Check("VoiceDiagnostics.Input",key,true,()=>{
                d.Input(window,window.Length);
                var db=(int)Math.Round(20*Math.Log10(Math.Abs((double)peak)/32768));
                return d.Describe().Contains("strongest frame "+db+" dBFS, latest frame "+db+" dBFS");
            });
            VoiceDiagnostics.Sample s=null;
            Check("VoiceDiagnostics.Begin",key,true,()=>{
                s=d.Begin();
                return s!=null && !s.Ended && s.Score==-1 && s.Bytes==0 && d.Describe().Contains("Collecting input");
            });
            if(s==null)throw new Exception("Missing active diagnostics");
            Check("VoiceDiagnostics.Sample.Feed",key,true,()=>{
                s.Feed(input,2,count);
                return s.Bytes==count && s.Peak==Math.Abs((int)peak);
            });
            bool free=i%3==0,rejected=i%5==0,cancelled=i%7==0;
            int expected=i%101;
            Check("VoiceDiagnostics.Sample.Engine",key,true,()=>{
                s.Engine(expected/100f,free,rejected);
                s.Engine(float.NaN,false,false);
                return s.Score==expected && s.Free==(free?1:0) && s.Rejected==(rejected?1:0);
            });
            Check("VoiceDiagnostics.Sample.EndpointReached",key,true,()=>{
                s.EndpointReached();return s.Ended && d.Describe().Contains("Waiting for a final");
            });
            int result=i%2==0?WaitHandle.WaitTimeout:0;
            Check("VoiceDiagnostics.Sample.NativeWait",key,true,()=>{
                s.NativeWait(result,cancelled);
                return s.NativeWasLate==(result==WaitHandle.WaitTimeout && !cancelled);
            });
            Check("VoiceDiagnostics.Sample.LocalDeadline",key,true,()=>{
                s.LocalDeadline(cancelled);
                return s.LocalWasLate!=cancelled;
            });
            Check("VoiceDiagnostics.Report",key,true,()=>{
                d.Report(s,VoiceDiagnostics.Outcome.Unclear);
                var text=d.Describe();
                return text.Contains("Audio window "+count/32+" ms") && text.Contains("score "+expected+"/100") &&
                    text.Contains("Windows recognition timed out")==s.NativeWasLate && text.Contains("local decoder timed out")==!cancelled;
            });
            Check("VoiceDiagnostics.Route",key,true,()=>{
                d.Route((VoiceDiagnostics.Routing)(i%6));return d.Describe().Contains(descriptions[i%6]);
            });
            Check("VoiceDiagnostics.Describe",key,true,()=>{
                string prior=d.Describe();
                s.Feed(input,0,input.Length);s.Engine(1,true,true);d.Report(s,VoiceDiagnostics.Outcome.Matched);
                return d.Describe()==prior && s.Bytes==count;
            });
            foreach(bool budget in Bits) {
                var next=d.Begin();next.Feed(input,2,count);
                if(free)next.EndpointReached();
                Check(budget?"VoiceDiagnostics.TurnBudgetEnded":"VoiceDiagnostics.TurnEnded",key,true,()=>{
                    if(budget)d.TurnBudgetEnded();else d.TurnEnded();
                    string message=d.Describe();
                    next.Feed(input,0,input.Length);d.Report(next,VoiceDiagnostics.Outcome.Matched);
                    return message.Contains(budget?"expired":free?"without a final":"Capture ended") && d.Describe()==message && next.Bytes==count;
                });
            }
            Check("VoiceDiagnostics.Enable",key,true,()=>{
                d.Enable(false);bool off=d.Describe()=="" && d.Begin()==null;
                d.Enable(true);return off && d.Describe().Contains("No audio frames");
            });
        }
    }
}
