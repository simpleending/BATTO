using System;
using System.Globalization;

namespace Batto {
    // Session-only aggregate observations. Neither the checker nor a sample can open a microphone,
    // read a transcript, change recognition thresholds, or authorize an action.
    sealed class VoiceDiagnostics {
        internal enum Outcome { NoWords, UnmatchedWords, Unclear, Matched, ReviewApp, ReviewTab, ReviewReply, Noise, Overlong, Target }
        internal sealed class Sample {
            readonly VoiceDiagnostics owner;
            internal readonly int Generation;
            internal int Bytes, Peak, Score=-1, Rejected, Free;
            internal volatile bool Ended, NativeWasLate, LocalWasLate;
            // Stage observations only. Never accept transcripts, PCM or device identity here.
            internal void EndpointReached(){if(owner.Current(this)) Ended=true;}
            internal void NativeWait(int result,bool callerCancelled){if(result==System.Threading.WaitHandle.WaitTimeout && !callerCancelled && owner.Current(this)) NativeWasLate=true;}
            internal void LocalDeadline(bool callerCancelled){if(!callerCancelled && owner.Current(this)) LocalWasLate=true;}
            internal Sample(VoiceDiagnostics d,int generation) {owner=d;Generation=generation;}
            internal void Feed(byte[] buffer,int offset,int count) {
                if(!owner.Current(this) || buffer==null || count<2 || offset<0 || count>buffer.Length-offset)return;
                Bytes=Math.Min(32000*60,Bytes+count);
                Peak=Math.Max(Peak,Amplitude(buffer,offset,count));
            }
            internal void Engine(float confidence,bool dictation,bool rejected) {
                if(!owner.Current(this))return;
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
        bool Current(Sample s){return enabled && s!=null && s.Generation==generation && Object.ReferenceEquals(active,s);}
        internal void Enable(bool yes) {
            if(enabled==yes)return;
            enabled=false;unchecked{generation++;}active=null;inputs=lastPeak=strongestPeak=attempts=lastCompletedFrame=0;last=routing=null;enabled=yes;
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
        internal Sample Begin() {
            if(!enabled)return null;
            if(attempts<1000000000)attempts++;routing=null;active=new Sample(this,generation);return active;
        }
        // UI-thread turn retirement is terminal. Ignore a late decoder from the retired generation.
        internal void TurnBudgetEnded(){Retire(true);}
        internal void TurnEnded(){Retire(false);}
        void Retire(bool budget){
            var s=active;if(!Current(s))return;
            string reason=budget ? (s.Ended ? "The application wait expired after the phrase ended." : "The input window expired before a phrase end was observed.") :
                (s.Ended ? "The turn ended without a final result." : "Capture ended before a phrase end was observed.");
            Finish(s,reason,false);
        }
        internal void Report(Sample s,Outcome o,bool secondary=false) {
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
            Finish(s,reason,secondary);
        }
        void Finish(Sample s,string reason,bool secondary){
            if(!Current(s))return;
            last="Attempt "+attempts+": "+reason+(s.NativeWasLate?" Windows recognition timed out.":"")+
                (s.LocalWasLate?" The local decoder timed out.":"")+(secondary?" Optional local fallback contributed.":"")+" Audio window "+(s.Bytes/32)+" ms, peak "+Level(s.Peak)+
                (s.Score<0 ? ", no engine score" : ", best first-pass score "+s.Score+"/100")+
                (s.Rejected==0 ? "." : ", "+s.Rejected+" rejected.");
            lastCompletedFrame=inputs;active=null;
        }
        internal string Describe() {
            if(!enabled)return "";
            var s=active;
            if(Current(s))return "Attempt "+attempts+": "+(s.Ended?"Phrase ended. Waiting for a final recognition result.":"Collecting input; the phrase has not ended.");
            if(last!=null)return last+(routing==null?"":" "+routing)+(inputs>lastCompletedFrame ? " More input frames arrived; latest "+Level(lastPeak)+". No newer phrase has completed." : "");
            return inputs==0 ? "No audio frames since enabling. Start listening normally, say one command, then come back here." :
                "Audio arrived: strongest frame "+Level(strongestPeak)+", latest frame "+Level(lastPeak)+". No completed command yet.";
        }
    }
}
