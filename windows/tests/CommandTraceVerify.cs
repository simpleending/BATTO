using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Batto {
    static class CommandTraceVerify {
        static int tests;
        static void Check(bool condition,string label){
            if(!condition)throw new Exception("FAIL "+label);
            tests++;Console.WriteLine("PASS "+label);
        }
        static bool InOrder(string row,params string[] terms){
            int prev=0;
            foreach(var term in terms){int i=row.IndexOf(term,prev,StringComparison.Ordinal);if(i<0)return false;prev=i+term.Length;}
            return true;
        }
        static int Count(string text,string word){return Regex.Matches(text,Regex.Escape(word)).Count;}
        public static void Main(){
            var trace=new CommandTrace();
            Check(!trace.Enabled && !trace.HasRows && !trace.HasEvidence && trace.Begin(CommandTrace.Input.Typed)==null,"default off, no row");
            trace.InputObserved();
            Check(trace.Snapshot().Contains("Clear: 0"),"off input activity not recorded");
            trace.Start();
            Check(trace.HasEvidence && !trace.HasRows,"export can preserve a trace with no onset or callbacks");
            trace.InputObserved();trace.InputObserved();
            Check(trace.Snapshot().Contains("Clear: 2"),"on callback count only, no samples");
            var first=trace.Begin(CommandTrace.Input.Typed);
            first.Identify(CommandTrace.Operation.Scroll);
            first.Mark(CommandTrace.Code.ScopeBrowser);
            first.Mark(CommandTrace.Code.PaneSelected);
            first.Dispatch();first.Mark(CommandTrace.Code.EffectVerified);
            trace.End(first,CommandTrace.Code.Finished);
            string row=trace.Snapshot();
            Check(row.Contains("#1 Typed Scroll | dispatch=1") && InOrder(row,"Began","ScopeBrowser","PaneSelected"," Dispatch"," EffectVerified"," Finished"),"ordered exact typed stages and one request");
            Check(!first.Live,"closed row is immutable");
            string before=row;first.Dispatch();first.Mark(CommandTrace.Code.NoEffectWithinBudget);
            Check(trace.Snapshot()==before,"late worker cannot alter a finished row");
            var second=trace.Begin(CommandTrace.Input.Ambient);
            second.Mark(CommandTrace.Code.GateOnset);
            trace.Stop();
            Check(!trace.Enabled && trace.Snapshot().Contains("TraceStopped") && trace.Snapshot().Contains("retired/incomplete"),"stop retires active but keeps rows as incomplete");
            before=trace.Snapshot();second.Mark(CommandTrace.Code.Recognized);
            Check(trace.Begin(CommandTrace.Input.Hold)==null && trace.Snapshot()==before,"no capture after stop; no late result");
            trace.Start();
            var third=trace.Begin(CommandTrace.Input.Hold);
            trace.Clear();
            Check(!trace.HasRows && trace.Enabled && !third.Live && trace.Snapshot().Contains("Clear: 0"),"clear retires active, resets callback count, keeps recording state");
            var newRow=trace.Begin(CommandTrace.Input.Hold);
            before=trace.Snapshot();third.Dispatch();second.Mark(CommandTrace.Code.Recognized);
            Check(trace.Snapshot()==before && newRow.Live,"clear cannot alias old attempt IDs");
            var next=trace.Begin(CommandTrace.Input.Typed);
            Check(!newRow.Live && trace.Snapshot().Contains("TraceReplaced"),"new attempt retires previous");
            next.Dispatch();next.Dispatch();
            Check(trace.Snapshot().Contains("dispatch=2"),"multiple adapter attempts are conspicuous not hidden");
            trace.End(next,CommandTrace.Code.Finished);
            Check(trace.Snapshot(1).Contains("retired/incomplete"),"a request with no observed effect result cannot masquerade as complete");
            trace.Clear();
            for(int i=0;i<CommandTrace.Capacity+6;i++){
                var attempt=trace.Begin(CommandTrace.Input.Typed);trace.End(attempt,CommandTrace.Code.Finished);
            }
            string full=trace.Snapshot();
            Check(Regex.Matches(full,@"(?m)^#").Count==CommandTrace.Capacity && !full.Contains("#1 Typed") && full.Contains("#46 Typed"),"40 row rolling bound, oldest discarded");
            Check(Regex.Matches(trace.Snapshot(8),@"(?m)^#").Count==8,"recent view bounded");
            var longRow=trace.Begin(CommandTrace.Input.Ambient);
            for(int i=0;i<300;i++)longRow.Mark(CommandTrace.Code.FocusRoute);
            trace.End(longRow,CommandTrace.Code.Finished);
            row=trace.Snapshot(1);
            Check(row.Contains("truncated") && Count(row," / +")==CommandTrace.EventCapacity && row.Contains("Finished"),"bounded events preserve terminal stage");
            var timeRow=trace.Begin(CommandTrace.Input.Hold);
            timeRow.Capture(CommandTrace.Code.GateOnset,Int32.MinValue);
            timeRow.Capture(CommandTrace.Code.Sealed,Int32.MaxValue);
            timeRow.Capture(CommandTrace.Code.PaneSelected,123456);
            trace.End(timeRow,CommandTrace.Code.Finished);
            row=trace.Snapshot(1);
            Check(row.Contains("GateOnset(0ms)") && row.Contains("Sealed(60000ms)") && !row.Contains("123456") && !row.Contains("PaneSelected"),"only duration code, finite bounds, no arbitrary numeric receipt");
            var stamps=Regex.Matches(row,@"\+(\d+)ms").Cast<Match>().Select(m=>Int32.Parse(m.Groups[1].Value)).ToArray();
            Check(stamps.SequenceEqual(stamps.OrderBy(x=>x)),"monotonic relative stamps");
            // Fake PCM only: never open a recorder or invoke a real recognizer.
            var diagnostics=new VoiceDiagnostics();
            var acoustic=trace.Begin(CommandTrace.Input.Ambient);
            acoustic.Capture(CommandTrace.Code.GateOnset,440);
            var sample=diagnostics.Begin(acoustic);
            byte[] synthetic=new byte[32000];for(int i=0;i<synthetic.Length;i++)synthetic[i]=(byte)(i%256);
            sample.Feed(synthetic,0,synthetic.Length);
            sample.Engine(.93f,true,false);
            sample.EndpointReached();sample.NativeWait(WaitHandle.WaitTimeout,false);sample.LocalDeadline(false);
            diagnostics.Report(sample,VoiceDiagnostics.Outcome.Matched,true,VoiceDiagnostics.NativeStage.Weak,VoiceDiagnostics.FallbackStage.KnownRoutine,VoiceDiagnostics.ReplayStage.Confirmed);
            acoustic.Identify(CommandTrace.Operation.Scroll);
            acoustic.Mark(CommandTrace.Code.BindingAccepted);acoustic.Mark(CommandTrace.Code.NoScrollablePane);
            trace.End(acoustic,CommandTrace.Code.Finished);
            row=trace.Snapshot(1);
            Check(InOrder(row,"GateOnset(440ms)","Sealed(1000ms)","NativeTimeout","LocalTimeout","NativeWeak","LocalKnownRoutine","ReplayConfirmed","Recognized","BindingAccepted","NoScrollablePane"),"fake capture/recovery stages chronological");
            Check(row.Contains("dispatch=0") && !row.Contains("0.93") && !row.Contains("dBFS") && sample.Peak==0 && sample.Score==-1 && diagnostics.Describe()=="","trace-only does not retain score or amplitude");
            before=trace.Snapshot();sample.LocalDeadline(false);diagnostics.Report(sample,VoiceDiagnostics.Outcome.Matched);
            Check(trace.Snapshot()==before,"late old acoustic sample cannot attach");
            // Optional old troubleshooting toggle must not retire a distinct trace generation.
            var toggle=trace.Begin(CommandTrace.Input.Hold);
            var toggleSample=diagnostics.Begin(toggle);
            diagnostics.Enable(true);
            toggleSample.Feed(synthetic,0,3200);toggleSample.Engine(.99f,false,false);
            Check(toggleSample.Peak==0 && toggleSample.Score==-1 && !diagnostics.Describe().Contains("Attempt 0"),"new aggregate generation cannot adopt a trace-only sample");
            diagnostics.Enable(false);
            toggleSample.Feed(synthetic,0,3200);toggleSample.EndpointReached();
            diagnostics.Report(toggleSample,VoiceDiagnostics.Outcome.Matched,false,VoiceDiagnostics.NativeStage.Clear);
            trace.End(toggle,CommandTrace.Code.Finished);
            Check(InOrder(trace.Snapshot(1),"Sealed(200ms)","NativeClear","Recognized","Finished"),"trace sample survives aggregate toggle on/off independently");
            var last=trace.Begin(CommandTrace.Input.Ambient);
            var pending=diagnostics.Begin(last);
            pending.Feed(new byte[640],0,640);
            diagnostics.TurnBudgetEnded();trace.End(last,CommandTrace.Code.Finished);
            Check(InOrder(trace.Snapshot(1),"BudgetExpired","Finished"),"actual retirement before final explicitly recorded");
            // Cross-thread observation cannot revive stopped/cleared records.
            var concurrent=trace.Begin(CommandTrace.Input.Typed);
            Parallel.Invoke(()=>{for(int i=0;i<200;i++)concurrent.Mark(CommandTrace.Code.FocusRoute);},
                ()=>{for(int i=0;i<200;i++)trace.Snapshot(8);},()=>trace.Stop());
            before=trace.Snapshot();
            concurrent.Dispatch();Check(before==trace.Snapshot() && !concurrent.Live,"thread-safe stopped receipt");
            Check(!trace.Enabled,"trace remains off until explicit start");
            Console.WriteLine("Command trace checks: "+tests);
        }
    }
}