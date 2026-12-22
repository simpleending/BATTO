using System;
using System.Globalization;

namespace Batto {
    // Session-only aggregate observations. Neither the checker nor a sample can open a microphone,
    // read a transcript, change recognition thresholds, or authorize an action.
    sealed class VoiceDiagnostics {
        internal enum Outcome { NoWords, Unclear, Matched, ReviewApp, ReviewTab, ReviewReply, Noise, Overlong, Target }
        internal sealed class Sample {
            readonly VoiceDiagnostics owner;
            internal readonly int Generation;
            internal int Bytes, Peak, Score=-1, Rejected, Free;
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
        int inputs,lastPeak,strongestPeak,attempts;
        string last;
        internal bool Enabled {get{return enabled;}}
        bool Current(Sample s){return enabled && s!=null && s.Generation==generation && Object.ReferenceEquals(active,s);}
        internal void Enable(bool yes) {
            if(enabled==yes)return;
            enabled=false;unchecked{generation++;}active=null;inputs=lastPeak=strongestPeak=attempts=0;last=null;enabled=yes;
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
            if(attempts<1000000000)attempts++;active=new Sample(this,generation);return active;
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
                case Outcome.NoWords:reason="Audio reached the recognizer; no words were accepted.";break;
                default:reason=s.Free!=0 ? "Windows returned free dictation, not a clear command." :
                    "Windows did not return a clear command.";break;
            }
            last="Attempt "+attempts+": "+reason+(secondary?" Optional local fallback contributed.":"")+" Audio window "+(s.Bytes/32)+" ms, peak "+Level(s.Peak)+
                (s.Score<0 ? ", no engine score" : ", best first-pass score "+s.Score+"/100")+
                (s.Rejected==0 ? "." : ", "+s.Rejected+" rejected.");
            active=null;
        }
        internal string Describe() {
            if(!enabled)return "";
            return last ?? (inputs==0 ? "No audio frames since enabling. Start listening normally, say one command, then come back here." :
                "Audio arrived: strongest frame "+Level(strongestPeak)+", latest frame "+Level(lastPeak)+". No completed command yet.");
        }
    }
}
