using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Batto {
    // Session-local observation only. No words, audio, confidence, targets, IDs,
    // coordinates, URLs, paths, wall-clock times or arbitrary strings enter rows.
    sealed class CommandTrace {
        internal const int Capacity=40, EventCapacity=48, DurationLimit=60000;
        internal enum Input { Ambient, Hold, Typed }
        internal enum Operation { None, Scroll, ScrollPosition, ComposerFocus, SearchFocus, ControlFocus, BrowserNavigation, AppOpen, SiteOpen, WindowMove, WindowClose, TabOpen, TabClose, Review, LocalUi, ExplicitRoutine, Other }
        internal enum Code {
            Began, HoldCapture, GateOnset, Sealed, ReplyCapture, NativeTimeout, LocalTimeout,
            Recognized, NoWords, UnmatchedWords, Unclear, ReviewApp, ReviewTab, ReviewReply, Noise, Overlong, RecognitionTarget,
            NativeMissing, NativeWeak, NativeClear, NativeReview, NativeGuided,
            LocalNotAvailable, LocalNotNeeded, LocalWithheld, LocalOutsideWindow, LocalNoFinal, LocalNoWords, LocalOtherWords, LocalKnownRoutine,
            ReplayNotEligible, ReplayRejected, ReplayConfirmed, NativeSettled, LocalStarted, LocalSettled, ReplayStarted, ReplaySettled,
            OwnerMissing, OwnerRestricted, OwnerCaptured, CaptureUnavailable, ActivationBusy, Interrupted, ScopePending, ScopeNative, ScopeBrowser, ScopeChromeOnly, ScopeManaged, ScopeNoPage, ScopeFailed,
            BindingAccepted, BindingDenied, TargetChanged, BudgetExpired, WakeArmed, NoMatch, AwaitingApproval, Approved, AutoAccepted, ReviewRequired,
            FocusRoute, PointerRoute, PointerChanged, PointOutsideDocument, ProtectedOrForeignFocus, FocusMissing, FieldMissingOrAmbiguous, AmbiguousPane, PaneSelected, PaneChanged, NoScrollablePane, Boundary, PreviousScrollMismatch, PreviousScrollRevoked,
            ClaimAccepted, ClaimDenied, Dispatch, EffectVerified, NoEffectWithinBudget, EffectUnverified, OppositeEffect, ProviderFault, RequestedNotVerified,
            Cancelled, Finished, AttemptRetired, TraceStopped, TraceReplaced, TraceTruncated
        }
        sealed class Entry {
            internal Code Code;
            internal int Ms, Duration=-1;
        }
        internal sealed class Attempt {
            readonly CommandTrace owner;
            internal readonly long Number;
            internal readonly Input Source;
            internal readonly Stopwatch Clock=Stopwatch.StartNew();
            readonly List<Entry> entries=new List<Entry>();
            internal Operation Category;
            internal bool Closed, Truncated;
            bool incomplete, awaitingEffect;
            internal int Dispatches;
            internal Attempt(CommandTrace parent,long number,Input source){owner=parent;Number=number;Source=source;}
            internal bool Live {get{return owner.Live(this);}}
            internal void Mark(Code c){owner.Add(this,c,-1);}
            // Only capture lengths / silence padding, never audio or arbitrary numeric identifiers.
            internal void Capture(Code c,int milliseconds){
                if(c==Code.GateOnset || c==Code.Sealed)owner.Add(this,c,Clamp(milliseconds));
            }
            internal void Identify(Operation op){owner.Identify(this,op);}
            internal void Dispatch(){owner.Dispatch(this);}
            internal void Append(Code c,int duration){
                if(c==Code.Dispatch)awaitingEffect=true;
                else if(c==Code.EffectVerified || c==Code.NoEffectWithinBudget || c==Code.EffectUnverified ||
                    c==Code.OppositeEffect || c==Code.ProviderFault || c==Code.RequestedNotVerified)awaitingEffect=false;
                if(c==Code.Cancelled || c==Code.Interrupted || c==Code.TargetChanged || c==Code.BudgetExpired)incomplete=true;
                if(entries.Count>=EventCapacity-1){Truncated=true;return;}
                entries.Add(new Entry{Code=c,Ms=Clamp(Clock.ElapsedMilliseconds),Duration=duration});
            }
            internal void Finish(Code c){
                incomplete |= c!=Code.Finished || awaitingEffect;
                entries.Add(new Entry{Code=c,Ms=Clamp(Clock.ElapsedMilliseconds)});Closed=true;Clock.Stop();
            }
            internal string Render(){
                var output=new StringBuilder();
                output.Append('#').Append(Number.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Source).Append(' ').Append(Category)
                    .Append(" | dispatch=").Append(Dispatches.ToString(CultureInfo.InvariantCulture)).Append(" observed | ")
                    .Append(Closed ? (incomplete?"retired/incomplete":"finished") : "active");
                if(Truncated)output.Append(" | intermediate stages truncated");
                foreach(var e in entries){
                    output.Append(" / +").Append(e.Ms.ToString(CultureInfo.InvariantCulture)).Append("ms ").Append(e.Code);
                    if(e.Duration>=0)output.Append('(').Append(e.Duration.ToString(CultureInfo.InvariantCulture)).Append("ms)");
                }
                return output.ToString();
            }
        }
        readonly object sync=new object();
        readonly Queue<Attempt> rows=new Queue<Attempt>();
        Attempt active;
        long next;
        int callbacks;
        bool startedSinceClear;
        volatile bool enabled;
        internal bool Enabled {get{return enabled;}}
        internal bool HasRows {get{lock(sync)return rows.Count!=0;}}
        internal bool HasEvidence {get{lock(sync)return startedSinceClear;}}
        static int Clamp(long value){return (int)Math.Min(DurationLimit,Math.Max(0,value));}
        internal void Start(){lock(sync){enabled=true;startedSinceClear=true;}}
        internal void Stop(){lock(sync){enabled=false;Close(Code.TraceStopped);}}
        internal void Clear(){lock(sync){Close(Code.TraceReplaced);rows.Clear();next=0;callbacks=0;startedSinceClear=enabled;}}
        // Input activity is only a count of recorder callbacks while explicitly on;
        // does not infer speech, record amplitude or retain the actual samples.
        internal void InputObserved(){if(enabled)lock(sync)if(enabled && callbacks<1000000000)callbacks++;}
        internal Attempt Begin(Input source){
            if(!enabled)return null;
            lock(sync){
                if(!enabled)return null;
                Close(Code.TraceReplaced);
                if(rows.Count>=Capacity)rows.Dequeue();
                active=new Attempt(this,++next,source);
                rows.Enqueue(active);active.Append(Code.Began,-1);
                return active;
            }
        }
        bool Current(Attempt a){return enabled && a!=null && !a.Closed && Object.ReferenceEquals(active,a);}
        bool Live(Attempt a){lock(sync)return Current(a);}
        void Close(Code code){if(active!=null){active.Finish(code);active=null;}}
        internal void End(Attempt a,Code code){if(a==null)return;lock(sync)if(Current(a))Close(code);}
        void Add(Attempt a,Code c,int duration){lock(sync)if(Current(a))a.Append(c,duration);}
        void Identify(Attempt a,Operation op){lock(sync)if(Current(a))a.Category=op;}
        void Dispatch(Attempt a){
            lock(sync)if(Current(a)){
                // Count actual request boundaries, never make a policy decision.
                // Values >1 are conspicuous violations, not hidden by clamping to one.
                a.Dispatches=Math.Min(99,a.Dispatches+1);a.Append(Code.Dispatch,-1);
            }
        }
        internal string Snapshot(int recent=Capacity){
            lock(sync){
                var text=new StringBuilder("BATTO command trace v1; chronological relative times; no content or target identity.\r\n");
                text.AppendLine("Dispatch counts are observed request boundaries before receipt retirement, not proof of no later action. Only EffectVerified confirms the recorded effect.");
                text.Append("Trace: ").AppendLine(enabled?"on":"off");
                text.Append("Recorder callbacks while trace on, since Clear: ").AppendLine(callbacks.ToString(CultureInfo.InvariantCulture));
                var all=rows.ToArray();
                for(int i=Math.Max(0,all.Length-Math.Max(0,recent));i<all.Length;i++)text.AppendLine(all[i].Render());
                return text.ToString();
            }
        }
    }
}
