using System;
using System.Threading;
using Batto;
using Code=Batto.CommandTrace.Code;
using Source=Batto.CommandTrace.Input;
using Operation=Batto.CommandTrace.Operation;

internal static partial class FunctionEvaluations {
    // A provider can return after another turn has reached the same document.
    // Stale delivery must not affect either trace, even if a number was reused.
    static void TargetTraces() {
        foreach(Source source in Enum.GetValues(typeof(Source)))
        foreach(Operation operation in Enum.GetValues(typeof(Operation)))
        foreach(int ms in new[]{0,1,59999,60000})
        foreach(string state in new[]{"current","ended","replaced","cleared","reused","stopped"}) {
            var trace=new CommandTrace();
            trace.Start();
            var entry=trace.Begin(source);
            entry.Identify(operation);
            entry.Capture(Code.GateOnset,ms);
            switch(state) {
            case "ended":trace.End(entry,Code.Finished);break;
            case "replaced":trace.Begin(source);break;
            case "cleared":trace.Clear();break;
            case "reused":trace.Clear();trace.Begin(source);break;
            case "stopped":trace.Stop();break;
            }
            bool live=state=="current";
            string key=Key(source,operation,ms,state);
            string prior=entry.Render(),snapshot=trace.Snapshot();
            Func<bool> unchanged=()=>entry.Render()==prior && trace.Snapshot()==snapshot;
            Func<Code,bool> appended=code=>live ? entry.Render().EndsWith("ms "+code,StringComparison.Ordinal) : unchanged();
            using(var t=new Target(new MemoryWindow(1,true),null,0){TraceAttempt=entry}) {
                Check("Target.TraceMark",Key(key,Code.PaneSelected),true,()=>{
                    t.TraceMark(Code.PaneSelected);
                    return appended(Code.PaneSelected);
                });
                Check("Target.TraceDispatch",key,true,()=>{
                    t.TraceDispatch();
                    return entry.Dispatches==(live?1:0) && appended(Code.Dispatch);
                });
                foreach(bool ok in Bits) {
                    Code observed=ok?Code.EffectVerified:Code.EffectUnverified;
                    Check("Target.TraceResult",Key(key,ok,Code.EffectVerified,Code.EffectUnverified),true,()=>
                        t.TraceResult(ok,Code.EffectVerified,Code.EffectUnverified)==ok && appended(observed));
                }
            }
            foreach(bool active in Bits)
            foreach(bool interrupted in Bits)
            foreach(bool alreadyUsed in Bits) {
                var owner=new MemoryWindow(1,active);
                using(var t=new Target(owner,null,0){TraceAttempt=entry}) {
                    if(interrupted)t.Interrupt();
                    if(alreadyUsed)t.Claim();
                    bool eligible=active && !interrupted && !alreadyUsed;
                    Check("Target.Claim",Key(key,active,interrupted,alreadyUsed),true,()=>{
                        bool accepted=t.Claim();
                        bool observed=appended(eligible?Code.ClaimAccepted:Code.ClaimDenied);
                        owner.Active=true;
                        return accepted==eligible && observed && !t.Claim() && appended(Code.ClaimDenied);
                    });
                }
            }
        }
    }

    static void RetireTargets() {
        // Synthetic receivers have no hooks. Exercise both retirement paths
        // with pending subscribers, including listeners removed before cancel.
        foreach(bool dispose in Bits)
        foreach(bool active in Bits)
        foreach(bool claimed in Bits)
        foreach(bool interrupted in Bits)
        for(int mask=0;mask<(interrupted?1:512);mask++) {
            using(var t=new Target(new MemoryWindow(1,active),null,0)) {
                if(claimed)t.Claim();
                if(interrupted)t.Interrupt();
                var token=t.Cancellation;
                var subscribers=new CancellationTokenRegistration[9];
                int seen=0,repeated=0;
                for(int i=0;i<subscribers.Length;i++) {
                    int bit=1<<i;
                    subscribers[i]=token.Register(()=>{
                        if((seen&bit)!=0)repeated|=bit;
                        seen|=bit;
                    });
                    if((mask&bit)==0)subscribers[i].Dispose();
                }
                Check(dispose?"Target.Dispose":"Target.Interrupt",Key(active,claimed,interrupted,mask),true,()=>{
                    if(dispose)t.Dispose();else t.Interrupt();
                    token.Register(()=>seen|=512).Dispose();
                    if(dispose)t.Dispose();else t.Interrupt();
                    return token.IsCancellationRequested && !t.Valid && !t.Claim() &&
                        seen==((interrupted?511:mask)|512) && repeated==0;
                });
                foreach(var s in subscribers)s.Dispose();
            }
        }
    }
}
