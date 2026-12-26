using System;
using System.Globalization;

namespace Batto {
    // Session-only aggregate observations. Neither the checker nor a sample can open a microphone,
    // read a transcript, change recognition thresholds, or authorize an action.
    sealed class VoiceDiagnostics {
        internal enum Outcome { NoWords, UnmatchedWords, Unclear, Matched, ReviewApp, ReviewTab, ReviewReply, Noise, Overlong, Target }
        // Finite observations, not recognized words, app names, paths or new permissions.
        internal enum NativeStage { NotObserved, Missing, Weak, Clear, Review, Guided }
        internal enum FallbackStage { None, NotAvailable, NotNeeded, Withheld, OutsideWindow, NoFinal, NoWords, OtherWords, KnownRoutine }
        internal enum ReplayStage { None, NotEligible, Rejected, Confirmed }
        internal sealed class Sample {
            readonly VoiceDiagnostics owner;
            internal readonly int Generation;
            internal readonly CommandTrace.Attempt Trace;
            internal int Bytes, Peak, Score=-1, Rejected, Free;
            internal volatile bool Ended, NativeWasLate, LocalWasLate;
            // Stage observations only. Never accept transcripts, PCM or device identity here.
            internal void EndpointReached(){if(owner.Current(this)){ Ended=true;if(Trace!=null)Trace.Capture(CommandTrace.Code.Sealed,Bytes/32);}}
            internal void NativeWait(int result,bool callerCancelled){if(result==System.Threading.WaitHandle.WaitTimeout && !callerCancelled && owner.Current(this)){ NativeWasLate=true;if(Trace!=null)Trace.Mark(CommandTrace.Code.NativeTimeout);}}
            internal void LocalDeadline(bool callerCancelled){if(!callerCancelled && owner.Current(this)){ LocalWasLate=true;if(Trace!=null)Trace.Mark(CommandTrace.Code.LocalTimeout);}}
            internal Sample(VoiceDiagnostics d,int generation,CommandTrace.Attempt trace=null) {owner=d;Generation=generation;Trace=trace;}
            internal void Feed(byte[] buffer,int offset,int count) {
                if(!owner.Current(this) || buffer==null || count<2 || offset<0 || count>buffer.Length-offset)return;
                Bytes=Math.Min(32000*60,Bytes+count);
                if(owner.AggregateCurrent(this))Peak=Math.Max(Peak,Amplitude(buffer,offset,count));
            }
            internal void Engine(float confidence,bool dictation,bool rejected) {
                if(!owner.AggregateCurrent(this))return;
                if(confidence>=0 && confidence<=1) Score=Math.Max(Score,(int)Math.Round(confidence*100));
                if(rejected) Rejected=Math.Min(99,Rejected+1);
                if(dictation) Free=Math.Min(99,Free+1);
            }
        }

        volatile int generation;
        volatile bool enabled;
        volatile Sample active;
        int inputs,lastPeak,strongestPeak,attempts,lastCompletedFrame;
        string last;
        string routing;
        internal enum Routing { NoMatch, AwaitingApproval, AutoVerified, Started, TargetChanged, Unclear }
        internal void Route(Routing state) {
            if(!enabled)return;
            switch(state){
                case Routing.NoMatch:routing="Words reached routing; no catalog action matched.";break;
                case Routing.AwaitingApproval:routing="Action matched; review mode or the action's policy requires confirmation.";break;
                case Routing.AutoVerified:routing="Action matched and passed the Auto policy; checking the target.";break;
                case Routing.Started:routing="The catalog action was sent to the launcher; app or page load is not verified.";break;
                case Routing.TargetChanged:routing="Action matched but its target could not be claimed.";break;
                default:routing="Speech was not corroborated; no action was dispatched.";break;
            }
        }
        internal bool Enabled {get{return enabled;}}
        bool AggregateCurrent(Sample s){return enabled && s!=null && s.Generation==generation && Object.ReferenceEquals(active,s);}
        bool Current(Sample s){return s!=null && Object.ReferenceEquals(active,s) && (AggregateCurrent(s) || (s.Trace!=null && s.Trace.Live));}
        internal void Enable(bool yes) {
            if(enabled==yes)return;
            // The optional aggregate checkbox has its own generation. Preserve
            // only an already opted-in trace's sample across that toggle; stale
            // aggregate scores/peaks cannot be adopted by the new generation.
            var prior=active;
            enabled=false;unchecked{generation++;}
            if(prior==null || prior.Trace==null || !prior.Trace.Live)active=null;
            inputs=lastPeak=strongestPeak=attempts=lastCompletedFrame=0;last=routing=null;enabled=yes;
        }
        static int Amplitude(byte[] d,int offset,int n) {
            int p=0;for(int i=offset;i+1<offset+n;i+=2)p=Math.Max(p,Math.Abs((int)(short)(d[i]|(d[i+1]<<8))));
            return p;
        }
        static string Level(int peak) {return peak==0 ? "silence" :
            ((int)Math.Round(20*Math.Log10(peak/32768d))).ToString(CultureInfo.InvariantCulture)+" dBFS";}
        internal void Input(byte[] d,int n) {
            if(!enabled || d==null || n<2 || n>d.Length)return;
            if(inputs<1000000000)inputs++;lastPeak=Amplitude(d,0,n); strongestPeak=Math.Max(strongestPeak,lastPeak);
        }
        internal Sample Begin(CommandTrace.Attempt trace=null) {
            if(!enabled && (trace==null || !trace.Live))return null;
            if(attempts<1000000000)attempts++;routing=null;active=new Sample(this,generation,trace);return active;
        }
        // UI-thread turn retirement is terminal. Ignore a late decoder from the retired generation.
        internal void TurnBudgetEnded(){Retire(true);}
        internal void TurnEnded(){Retire(false);}
        void Retire(bool budget){
            var s=active;if(!Current(s))return;
            string reason=budget ? (s.Ended ? "The application wait expired after the phrase ended." : "The input window expired before a phrase end was observed.") :
                (s.Ended ? "The turn ended without a final result." : "Capture ended before a phrase end was observed.");
            if(s.Trace!=null)s.Trace.Mark(budget?CommandTrace.Code.BudgetExpired:CommandTrace.Code.Unclear);
            Finish(s,reason,false);
        }
        internal void Report(Sample s,Outcome o,bool secondary=false,NativeStage native=NativeStage.NotObserved,
            FallbackStage fallback=FallbackStage.None,ReplayStage replay=ReplayStage.None) {
            if(!Current(s))return;
            string reason;
            switch(o) {
                case Outcome.Matched:reason="Recognized a clear phrase.";break;
                case Outcome.ReviewApp:reason="Possible app name; not confident enough to open without confirmation.";break;
                case Outcome.ReviewTab:reason="Possible tab command; needs confirmation.";break;
                case Outcome.ReviewReply:reason="Reply not clear enough to approve.";break;
                case Outcome.Noise:reason="Only noise or a very short sound reached the speech gate.";break;
                case Outcome.Overlong:reason="Phrase exceeded the listening window.";break;
                case Outcome.Target:reason="The active window could not be verified.";break;
                case Outcome.UnmatchedWords:reason="The local recognizer returned words, but no command was verified.";break;
                case Outcome.NoWords:reason=s.NativeWasLate || s.LocalWasLate ? "No final words were available for this turn." : s.Bytes==0 ? "No audio samples were attached to this turn; no words were accepted." : "Audio reached the recognizer; no words were accepted.";break;
                default:reason=s.Free!=0 ? "Windows returned free dictation, not a clear command." :
                    "Windows did not return a clear command.";break;
            }
            if(s.Trace!=null)TraceStages(s.Trace,o,native,fallback,replay);
            Finish(s,reason+DescribeStages(native,fallback,replay),secondary);
        }
        static void TraceStages(CommandTrace.Attempt a,Outcome outcome,NativeStage native,FallbackStage fallback,ReplayStage replay){
            switch(native){
                case NativeStage.Missing:a.Mark(CommandTrace.Code.NativeMissing);break;
                case NativeStage.Weak:a.Mark(CommandTrace.Code.NativeWeak);break;
                case NativeStage.Clear:a.Mark(CommandTrace.Code.NativeClear);break;
                case NativeStage.Review:a.Mark(CommandTrace.Code.NativeReview);break;
                case NativeStage.Guided:a.Mark(CommandTrace.Code.NativeGuided);break;
            }
            switch(fallback){
                case FallbackStage.NotAvailable:a.Mark(CommandTrace.Code.LocalNotAvailable);break;
                case FallbackStage.NotNeeded:a.Mark(CommandTrace.Code.LocalNotNeeded);break;
                case FallbackStage.Withheld:a.Mark(CommandTrace.Code.LocalWithheld);break;
                case FallbackStage.OutsideWindow:a.Mark(CommandTrace.Code.LocalOutsideWindow);break;
                case FallbackStage.NoFinal:a.Mark(CommandTrace.Code.LocalNoFinal);break;
                case FallbackStage.NoWords:a.Mark(CommandTrace.Code.LocalNoWords);break;
                case FallbackStage.OtherWords:a.Mark(CommandTrace.Code.LocalOtherWords);break;
                case FallbackStage.KnownRoutine:a.Mark(CommandTrace.Code.LocalKnownRoutine);break;
            }
            switch(replay){
                case ReplayStage.NotEligible:a.Mark(CommandTrace.Code.ReplayNotEligible);break;
                case ReplayStage.Rejected:a.Mark(CommandTrace.Code.ReplayRejected);break;
                case ReplayStage.Confirmed:a.Mark(CommandTrace.Code.ReplayConfirmed);break;
            }
            switch(outcome){
                case Outcome.Matched:a.Mark(CommandTrace.Code.Recognized);break;
                case Outcome.NoWords:a.Mark(CommandTrace.Code.NoWords);break;
                case Outcome.UnmatchedWords:a.Mark(CommandTrace.Code.UnmatchedWords);break;
                case Outcome.ReviewApp:a.Mark(CommandTrace.Code.ReviewApp);break;
                case Outcome.ReviewTab:a.Mark(CommandTrace.Code.ReviewTab);break;
                case Outcome.ReviewReply:a.Mark(CommandTrace.Code.ReviewReply);break;
                case Outcome.Noise:a.Mark(CommandTrace.Code.Noise);break;
                case Outcome.Overlong:a.Mark(CommandTrace.Code.Overlong);break;
                case Outcome.Target:a.Mark(CommandTrace.Code.RecognitionTarget);break;
                default:a.Mark(CommandTrace.Code.Unclear);break;
            }
        }
        static string DescribeStages(NativeStage native,FallbackStage fallback,ReplayStage replay) {
            string a="", b="", c="";
            switch(native) {
                case NativeStage.Missing:a=" Windows: no final.";break;
                case NativeStage.Weak:a=" Windows: weak final.";break;
                case NativeStage.Clear:a=" Windows: clear final.";break;
                case NativeStage.Review:a=" Windows: review candidate.";break;
                case NativeStage.Guided:a=" Windows: guided candidate.";break;
            }
            switch(fallback) {
                case FallbackStage.NotAvailable:b=" Local: not available for this turn.";break;
                case FallbackStage.NotNeeded:b=" Local: not needed.";break;
                case FallbackStage.Withheld:b=" Local: fallback not eligible.";break;
                case FallbackStage.OutsideWindow:b=" Local: no bounded audio window.";break;
                case FallbackStage.NoFinal:b=" Local: no final.";break;
                case FallbackStage.NoWords:b=" Local: no words.";break;
                case FallbackStage.OtherWords:b=" Local: other words.";break;
                case FallbackStage.KnownRoutine:b=" Local: known routine words.";break;
            }
            switch(replay) {
                case ReplayStage.NotEligible:c=" Named replay: not eligible.";break;
                case ReplayStage.Rejected:c=" Named replay: not corroborated.";break;
                case ReplayStage.Confirmed:c=" Named replay: corroborated.";break;
            }
            return a+b+c;
        }
        void Finish(Sample s,string reason,bool secondary){
            if(!Current(s))return;
            if(AggregateCurrent(s))last="Attempt "+attempts+": "+reason+(s.NativeWasLate?" Windows recognition timed out.":"")+
                (s.LocalWasLate?" The local decoder timed out.":"")+(secondary?" Optional local fallback contributed.":"")+" Audio window "+(s.Bytes/32)+" ms, peak "+Level(s.Peak)+
                (s.Score<0 ? ", no engine score" : ", best first-pass score "+s.Score+"/100")+
                (s.Rejected==0 ? "." : ", "+s.Rejected+" rejected.");
            if(AggregateCurrent(s))lastCompletedFrame=inputs;active=null;
        }
        internal string Describe() {
            if(!enabled)return "";
            var s=active;
            if(AggregateCurrent(s))return "Attempt "+attempts+": "+(s.Ended?"Phrase ended. Waiting for a final recognition result.":"Collecting input; the phrase has not ended.");
            if(last!=null)return last+(routing==null?"":" "+routing)+(inputs>lastCompletedFrame ? " More input frames arrived; latest "+Level(lastPeak)+". No newer phrase has completed." : "");
            return inputs==0 ? "No audio frames since enabling. Start listening normally, say one command, then come back here." :
                "Audio arrived: strongest frame "+Level(strongestPeak)+", latest frame "+Level(lastPeak)+". No completed command yet.";
        }
    }
}
