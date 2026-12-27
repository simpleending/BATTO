using System;
using System.Linq;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Batto {
    enum ListenMode : byte { Hold, Wake, Always }

    static class Listening {
        internal static bool ValidWake(string word, Catalog catalog) {
            if (word == null || word.Length > 32 || word.Length < 3 ||
                word.Count(Char.IsLetter) < 3 || !Regex.IsMatch(word, @"\A[a-z]+(?: [a-z]+){0,2}\z")) return false;
            return !Regex.IsMatch(word, @"\b(stop|cancel|send|pay|delete|password|submit|open|launch|start|focus|scroll)\b")
                && catalog.Exact(word) == null;
        }

        internal static string[] Grammar(string[] commands, string wake) {
            if (wake.Length == 0) return commands;
            var standalones=wake=="hey batto" ? new[]{wake,"start voice","stop","cancel"} : new[]{wake,"stop","cancel"};
            return commands.Select(c => wake + " " + c).Concat(standalones).ToArray();
        }

        // A wake-only utterance grants one short, same-target window. A prefix is never
        // stripped from arbitrary dictation, a partial result or the middle of a sentence.
        internal static string Match(Transcript result, string wake) {
            if (result == null || !result.Clear) return null;
            string phrase = Catalog.Clean(result.Text);
            if (phrase == "stop" || phrase == "cancel" || wake.Length == 0) return phrase;
            if (phrase == wake || (wake=="hey batto" && phrase=="start voice")) return "";
            return phrase.StartsWith(wake + " ", StringComparison.Ordinal) ? phrase.Substring(wake.Length + 1) : null;
        }

        internal static Item ResolveFinal(Catalog catalog,string complete) {
            // Keep complete request mood for the semantic parser: legacy CommandText
            // may remove "would you" and leave a question mark on the imperative.
            return complete==null?null:catalog.Exact(complete);
        }
        internal static bool MayAuto(Item item, string phrase, bool always) {
            if (item.Kind==Kind.Address) return false; // Arbitrary URLs always need their own review.
            if (item.Launchable) return true;
            if (item.MovesWindow) return !always || (phrase.Contains("window") &&
                (phrase.StartsWith("move ",StringComparison.Ordinal) || phrase.StartsWith("snap ",StringComparison.Ordinal) || phrase.StartsWith("restore ",StringComparison.Ordinal)));
            // Always mode needs an explicit window request, not ambient "left" or "right".
            if (item.Kind != Kind.Focus && item.Kind != Kind.SearchField && item.Kind != Kind.Scroll) return false;
            // Ambient single words such as "down" or "more" need explicit confirmation.
            return !always || phrase.Contains(" ");
        }
    }

    // Start both jobs without waiting on the accessibility provider. Neither a fast
    // transcript nor a late binding is sufficient to authorize an action on its own.
    sealed class SpeechTurn {
        internal readonly LiveSpeech Audio;
        internal readonly Task<bool> Binding;
        readonly CancellationToken cancellation;
        internal SpeechTurn(string[] commands, CancellationToken stop, Func<bool> pin, Task<bool> existing = null, string wake="", OfflineSpeech offline=null, RecoveryScope scope=RecoveryScope.None,
            System.Collections.Generic.HashSet<string> routines=null,Func<LiveSpeech,Transcript> native=null) {
            cancellation=stop;
            var elapsed = Stopwatch.StartNew();
            Binding = existing ?? Task.Run(() => {
                try { return !stop.IsCancellationRequested && pin() && elapsed.ElapsedMilliseconds < 3200; }
                catch (Exception) { return false; }
            });
            Audio = new LiveSpeech(commands,stop,wake,offline,scope,routines,native);
        }
        internal async Task<Transcript> Finish() {
            var transcript = await Audio.Finish();
            // The audio worker can finish before the target check. A cancelled
            // turn cannot supply words to a command or a pending approval.
            bool bound = await Binding;
            return bound && !cancellation.IsCancellationRequested ? transcript : null;
        }
    }

    // Remove a stationary hum only after two near-pure, phase-consistent frames.
    // Keep oscillator parameters, never a recording of the room.
    sealed class RoomTone {
        double omega, phase, amplitude;
        int stable, predicted;
        internal void Clear() { stable=predicted=0; }

        internal void Filter(byte[] block) {
            const int n=320, lag=8;
            double power=0, cross=0;
            for(int i=lag;i<n-lag;i++) {
                double x=BitConverter.ToInt16(block,2*i);
                power+=x*x;
                cross+=x*(BitConverter.ToInt16(block,2*(i-lag))+BitConverter.ToInt16(block,2*(i+lag)));
            }
            if(power<32*32*(n-2*lag)) { Clear();return; }
            // For a sinusoid x[i-k]+x[i+k] = 2 cos(k*w) x[i].
            double w=Math.Acos(cross/(2*power))/lag;
            bool pure=false;
            if(w>=.015 && w<=.35) {
                double cc=0,ss=0,sc=0,xc=0,xs=0,total=0;
                for(int i=0;i<n;i++) {
                    double x=BitConverter.ToInt16(block,2*i), c=Math.Cos(w*i), s=Math.Sin(w*i);
                    cc+=c*c; ss+=s*s; sc+=s*c; xc+=x*c; xs+=x*s; total+=x*x;
                }
                double det=cc*ss-sc*sc, a=(xc*ss-xs*sc)/det, b=(xs*cc-xc*sc)/det;
                if(total-a*xc-b*xs<total*.0004) {
                    double angle=Math.Atan2(-b,a), amp=Math.Sqrt(a*a+b*b);
                    double error=Math.IEEERemainder(angle-phase,2*Math.PI);
                    bool same=stable>0 && Math.Abs(error)<.12 && Math.Abs(amp-amplitude)<amp*.05 && Math.Abs(w-omega)<.0005;
                    stable=same ? 2 : 1;
                    omega=same ? omega+error/n : w;
                    amplitude=amp; phase=angle; predicted=0; pure=true;
                }
            }
            if(stable==0)return;
            if(!pure && (stable<2 || ++predicted>100 || power<amplitude*amplitude*n*.2)) { Clear();return; }
            if(stable>=2) {
                for(int i=0;i<n;i++) {
                    int v=BitConverter.ToInt16(block,2*i)-(int)Math.Round(amplitude*Math.Cos(phase+i*omega));
                    v=Math.Max(-32768,Math.Min(32767,v));
                    block[2*i]=(byte)v; block[2*i+1]=(byte)(v>>8);
                }
            }
            phase=Math.IEEERemainder(phase+n*omega,2*Math.PI);
        }
    }

    // 16 kHz mono, 20 ms blocks. Preserve a short onset in RAM so quieter initial
    // consonants and the recognizer's noise reference are not cut off at activation.
    // A long or interrupted utterance must reach silence before a new one can start.
    sealed class SoundGate {
        const int Block = 640, LegacyPrefix = 14, Prefix = 24, Quiet = 25, CommandQuiet = 30, ShortQuiet = 12, Maximum = 400;
        internal const int FullSilenceMs = Quiet * 20;
        // Keep the original ungated wake allowance. Only explicitly captured
        // additional onset bytes may add context to a gated wake stream.
        internal const int MaxCapturePaddingBytes = (LegacyPrefix + Quiet) * Block;
        internal const int MaxExtraCapturePrefixBytes = (Prefix-LegacyPrefix)*Block;
        readonly byte[] ring = new byte[Block * Prefix];
        readonly bool[] digitalSilence = new bool[Prefix];
        int ringLimit=Prefix;
        int index, count, frames, quiet, voiced, extraPrefixFrames;
        double floor = 35, peak, low, high;
        int steady, loudBlocks;
        bool hiss;
        internal bool NoiseOnly { get; private set; }
        internal bool AwaitingReply;
        internal void Reset() { Clear(false); floor=35; }
        internal void UseRoom(SoundGate source) { floor=source.floor; }
        bool muted;
        internal bool Speaking { get { return frames != 0; } }
        bool shortCommand, commandTurn;
        int NormalQuiet { get { return commandTurn ? CommandQuiet : Quiet; } }
        // A partial direction or target is not an endpoint. Even "scroll down" can be
        // followed by "a little" or by a correction. Only standalone stop/cancel keep
        // the fast local escape; other hands-free commands get the full pause window.
        internal static bool FastEscape(string words) { return words=="stop" || words=="cancel"; }
        internal static bool FastFinal(Transcript result,string wake) {
            return FastEscape(Listening.Match(result,wake));
        }
        // A hypothesis can shorten silence only. Only a completed utterance can authorize anything.
        internal bool Finished { get { return Speaking && quiet >= (shortCommand ? ShortQuiet : NormalQuiet); } }
        internal int SilenceMs { get { return quiet*20; } }
        internal int EndpointMs { get { return steady>=38 ? steady*20 : SilenceMs; } }
        internal bool TooLong { get { return frames >= Maximum; } }
        internal void Clear(bool waitForSilence) {
            Array.Clear(ring, 0, ring.Length);
            Array.Clear(digitalSilence,0,digitalSilence.Length);
            ringLimit=AwaitingReply ? LegacyPrefix : Prefix;
            index = count = frames = quiet = voiced = extraPrefixFrames = 0;
            steady=loudBlocks=0;
            peak=0;
            NoiseOnly=false;
            shortCommand = commandTurn = false;
            muted = waitForSilence;
        }

        internal void Feed(byte[] data, Func<LiveSpeech> begin, LiveSpeech stream) {
            if (data.Length != Block) throw new ArgumentException();
            if (Finished || TooLong || NoiseOnly) return;
            // A pending reply keeps its previous 280 ms capture policy. A mode
            // boundary must not reuse a buffered word or a partial onset count.
            if(!Speaking && ringLimit!=(AwaitingReply ? LegacyPrefix : Prefix))Clear(muted);
            double power = 0;
            int crossings=0;
            for (int i = 0; i < Block; i += 2) {
                double x = BitConverter.ToInt16(data, i);
                power += x * x;
                if(i>0 && ((data[i+1]^data[i-1])&128)!=0)crossings++;
            }
            double level = Math.Sqrt(power / (Block / 2));
            // Only an existing, time-limited proposal uses the quieter short-reply gate.
            // The ambient command and wake thresholds are unchanged.
            bool loud = level > (AwaitingReply ? Math.Max(70, floor * 2.1) : Math.Max(115, floor * 3));
            commandTurn=stream!=null && stream.CommandCapture && !AwaitingReply;
            quiet = loud ? 0 : Math.Min(NormalQuiet, quiet + 1);
            // The legacy fast-escape clock must not run out sooner merely
            // because the same onset contains more retained context. The hard
            // total captured-frame limit still counts every byte.
            shortCommand = !loud && commandTurn && stream.ShortCommand && frames-extraPrefixFrames<97;
            if (!loud && !Speaking) floor = floor * .96 + level * .04;
            // Track a continuous, narrow range. A changing syllable resets the run.
            if(!loud) {
                steady=0;
                if(Speaking && quiet>=ShortQuiet && loudBlocks<=2)NoiseOnly=true;
            }
            else {
                // Broadband hiss can vary in amplitude. Allow a wider range only
                // while every block crosses zero at a noise-like rate.
                bool broadband=crossings>=115 && crossings<=205;
                double range=hiss && broadband ? 2.6 : 1.5;
                if(steady==0 || level>low*range || level*range<high) {
                    steady=0; low=high=level; hiss=broadband;
                }
                hiss &= broadband;
                low=Math.Min(low,level); high=Math.Max(high,level);
                peak=Math.Max(peak,level);
                steady++; loudBlocks++;
                if(steady>=38 && (muted || high*3.2<=peak || steady==loudBlocks)) {
                    floor=high;
                    if(muted) { Clear(false); return; }
                    if(steady==loudBlocks) { NoiseOnly=true; return; }
                    quiet=NormalQuiet;
                    shortCommand=false;
                }
            }
            if (muted) {
                if (quiet >= Quiet) Clear(false);
                return;
            }
            if (!Speaking) {
                Buffer.BlockCopy(data, 0, ring, index * Block, Block);
                // Mark only digital zero, NOT the live energy threshold.
                // This is used to avoid extra history across a definite pause,
                // never to decide whether the microphone starts or stops.
                digitalSilence[index]=power==0;
                index = (index + 1) % ringLimit;
                count = Math.Min(count + 1, ringLimit);
                voiced = loud ? voiced + 1 : 0;
                if(!loud) { peak=0; loudBlocks=0; }
                if (voiced < 2) return;
                stream = begin();
                if (stream == null) { Clear(true); return; }
                int retained=count;
                if(count>LegacyPrefix){
                    // Keep at least the old context, but do not extend past a
                    // definite 100 ms quiet break into an earlier nearby sound.
                    int run=0,lastBreak=-1;
                    for(int i=0;i<count;i++){
                        if(digitalSilence[(index-count+i+ringLimit)%ringLimit]){
                            if(++run>=5)lastBreak=i;
                        }else run=0;
                    }
                    if(lastBreak>=0)retained=Math.Max(LegacyPrefix,count-lastBreak-1);
                }
                extraPrefixFrames=Math.Max(0,retained-LegacyPrefix);
                stream.MarkCapturedWakePrefix(extraPrefixFrames*Block);
                var sample=stream.Diagnostics;
                if(sample!=null && sample.Trace!=null)sample.Trace.Capture(CommandTrace.Code.GateOnset,retained*20);
                for (int i = retained; i > 0; --i)
                    stream.Write(ring, ((index - i + ringLimit) % ringLimit) * Block, Block);
                Array.Clear(ring, 0, ring.Length);
                Array.Clear(digitalSilence,0,digitalSilence.Length);
                frames = retained;
            } else {
                stream.Write(data, 0, Block);
                frames++;
            }
        }
    }
}
