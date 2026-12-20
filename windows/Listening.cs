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
            return commands.Select(c => wake + " " + c).Concat(new[]{wake,"stop","cancel"}).ToArray();
        }

        // A wake-only utterance grants one short, same-target window. A prefix is never
        // stripped from arbitrary dictation, a partial result or the middle of a sentence.
        internal static string Match(Transcript result, string wake) {
            if (result == null || !result.Clear) return null;
            string phrase = Catalog.Clean(result.Text);
            if (phrase == "stop" || phrase == "cancel" || wake.Length == 0) return phrase;
            if (phrase == wake) return "";
            return phrase.StartsWith(wake + " ", StringComparison.Ordinal) ? phrase.Substring(wake.Length + 1) : null;
        }

        internal static bool MayAuto(Item item, string phrase, bool always) {
            if (item.Launchable) return true;
            if (item.MovesWindow) return !always;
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
        internal SpeechTurn(string[] commands, CancellationToken stop, Func<bool> pin, Task<bool> existing = null, string wake="") {
            var elapsed = Stopwatch.StartNew();
            Binding = existing ?? Task.Run(() => {
                try { return !stop.IsCancellationRequested && pin() && elapsed.ElapsedMilliseconds < 3200; }
                catch (Exception) { return false; }
            });
            Audio = new LiveSpeech(commands, stop,wake);
        }
        internal async Task<Transcript> Finish() {
            var transcript = await Audio.Finish();
            return await Binding ? transcript : null;
        }
    }

    // 16 kHz mono, 20 ms blocks. At rest only a 160 ms circular prefix stays in RAM.
    // A long or interrupted utterance must reach silence before a new one can start.
    sealed class SoundGate {
        const int Block = 640, Prefix = 8, Quiet = 21, ShortQuiet = 12, Maximum = 400;
        internal const int FullSilenceMs = Quiet * 20;
        readonly byte[] ring = new byte[Block * Prefix];
        int index, count, frames, quiet, voiced;
        double floor = 35;
        bool muted;
        internal bool Speaking { get { return frames != 0; } }
        bool shortCommand;
        internal static bool Short(string words) {
            return words=="stop" || words=="cancel" || words=="show numbers" || words=="show grid" ||
                words=="focus composer" || words=="focus search" || (words.StartsWith("focus ") && Guided.Number(words.Substring(6))>0) ||
                Regex.IsMatch(words,@"\Ascroll (up|down)( a little)?\z");
        }
        // SAPI often holds back the final word. A stem can shorten the wait, never authorize an action.
        internal static bool ShortStem(string words) {
            return Short(words) || words=="scroll" || words=="show number" || words=="focus";
        }
        // A hypothesis can shorten silence only. Only a completed utterance can authorize anything.
        internal bool Finished { get { return Speaking && quiet >= (shortCommand ? ShortQuiet : Quiet); } }
        internal int SilenceMs { get { return quiet*20; } }
        internal bool TooLong { get { return frames >= Maximum; } }
        internal void Clear(bool waitForSilence) {
            Array.Clear(ring, 0, ring.Length);
            index = count = frames = quiet = voiced = 0;
            shortCommand = false;
            muted = waitForSilence;
        }

        internal void Feed(byte[] data, Func<LiveSpeech> begin, LiveSpeech stream) {
            if (data.Length != Block) throw new ArgumentException();
            if (Finished || TooLong) return;
            double power = 0;
            for (int i = 0; i < Block; i += 2) {
                double x = BitConverter.ToInt16(data, i);
                power += x * x;
            }
            double level = Math.Sqrt(power / (Block / 2));
            bool loud = level > Math.Max(115, floor * 3);
            quiet = loud ? 0 : Math.Min(Quiet, quiet + 1);
            shortCommand = !loud && stream!=null && stream.ShortCommand && frames<97;
            if (!loud && !Speaking) floor = floor * .96 + Math.Min(300, level) * .04;
            if (muted) {
                if (quiet >= Quiet) Clear(false);
                return;
            }
            if (!Speaking) {
                Buffer.BlockCopy(data, 0, ring, index * Block, Block);
                index = (index + 1) % Prefix;
                count = Math.Min(count + 1, Prefix);
                voiced = loud ? voiced + 1 : 0;
                if (voiced < 2) return;
                stream = begin();
                if (stream == null) { Clear(true); return; }
                for (int i = count; i > 0; --i)
                    stream.Write(ring, ((index - i + Prefix) % Prefix) * Block, Block);
                Array.Clear(ring, 0, ring.Length);
                frames = count;
            } else {
                stream.Write(data, 0, Block);
                frames++;
            }
        }
    }
}
