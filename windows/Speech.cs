using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Threading;

namespace Batto {
    // A bounded WinMM queue. Only completed headers enter the recognizer.
    sealed class HoldRecorder : ICapture {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format {
            public ushort tag, channels;
            public uint rate, bytes;
            public ushort align, bits, extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header {
            public IntPtr data;
            public uint length, recorded;
            public IntPtr user;
            public uint flags, loops;
            public IntPtr next, reserved;
        }
        [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr device, uint id, ref Format format, IntPtr cb, IntPtr state, uint flags);
        [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr device);
        [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr device);
        [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr device);
        readonly int size = Marshal.SizeOf(typeof(Header));
        const int chunk = 640, slots = 20; // 20 ms per header, 400 ms of scheduling headroom
        static readonly int flagOffset = Marshal.OffsetOf(typeof(Header), "flags").ToInt32();
        static readonly int countOffset = Marshal.OffsetOf(typeof(Header), "recorded").ToInt32();
        readonly byte[] block = new byte[chunk];
        readonly Action<byte[], int> consume;
        IntPtr device, headers, buffer;
        int prepared, next;
        internal HoldRecorder(Action<byte[], int> receive) { consume = receive; }
        IntPtr At(int slot) { return IntPtr.Add(headers, slot * size); }
        bool Ready(int slot) { return (Marshal.ReadInt32(At(slot), flagOffset) & 1) != 0; }

        public bool Start() {
            var format = new Format { tag = 1, channels = 1, rate = 16000, bytes = 32000, align = 2, bits = 16 };
            if (device != IntPtr.Zero || waveInOpen(out device, uint.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                return false;
            buffer = Marshal.AllocHGlobal(slots * chunk);
            headers = Marshal.AllocHGlobal(slots * size);
            for (int i = 0; i < slots; i++) {
                var h = At(i);
                Marshal.StructureToPtr(new Header { data = IntPtr.Add(buffer, chunk * i), length = chunk }, h, false);
                if (waveInPrepareHeader(device, h, size) != 0) return false;
                prepared++;
                if (waveInAddBuffer(device, h, size) != 0) return false;
            }
            return waveInStart(device) == 0;
        }

        public bool Pump(bool closing = false) {
            for (int i = 0; i < slots && Ready(next); i++) {
                // The last outstanding header has returned. There may have been a gap.
                if (!closing && Ready((next + slots - 1) % slots)) return false;
                var h = At(next);
                var part = (Header)Marshal.PtrToStructure(h, typeof(Header));
                if (part.recorded > chunk || (!closing && part.recorded != chunk) || (part.recorded & 1) != 0)
                    return false;
                if (part.recorded > 0) {
                    Marshal.Copy(part.data, block, 0, (int)part.recorded);
                    consume(block, (int)part.recorded);
                }
                if (!closing) {
                    Marshal.WriteInt32(h, countOffset, 0);
                    if (waveInAddBuffer(device, h, size) != 0) return false;
                }
                next = (next + 1) % slots;
            }
            return true;
        }

        public bool Finish(bool keep) {
            if (device == IntPtr.Zero) return false;
            bool continuous = keep && prepared == slots && !Ready((next + slots - 1) % slots);
            bool reset = waveInReset(device) == 0;
            bool success = continuous && reset && Pump(true);
            for (int i = 0; i < prepared; i++)
                if (waveInUnprepareHeader(device, At(i), size) != 0)
                    throw new IOException("The microphone did not release its buffer.");
            if (waveInClose(device) != 0) throw new IOException("The microphone did not close.");
            Array.Clear(block, 0, chunk);
            Marshal.Copy(new byte[slots * chunk], 0, buffer, slots * chunk);
            Marshal.FreeHGlobal(headers);
            Marshal.FreeHGlobal(buffer);
            device = IntPtr.Zero;
            return success;
        }
        public void Dispose() { Finish(false); }
    }

    sealed class Transcript {
        internal readonly string Text;
        internal readonly bool Clear, Website;
        internal Transcript(string text, bool clear, bool website=false) { Text = text; Clear = clear; Website=website; }
    }

    static class Speech {
        internal static readonly SpeechAudioFormatInfo Pcm = new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
        static readonly object gate = new object();
        // Only the installed, in-process Windows desktop recognizer. No default audio input.
        internal static Transcript Decode(byte[] audio, string[] commands, CancellationToken cancel) {
            try {
                using (var stream = new MemoryStream(audio))
                    return DecodeStream(stream, commands, cancel, 8000);
            } finally { Array.Clear(audio, 0, audio.Length); }
        }

        internal static Transcript DecodeStream(Stream stream, string[] commands, CancellationToken cancel, int timeout) {
            if (!Monitor.TryEnter(gate)) return null;
            try {
                var info = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(
                    r => r.Id.Equals("MS-1033-80-DESK", StringComparison.OrdinalIgnoreCase));
                if (info == null || cancel.IsCancellationRequested) return null;
                using (var done = new ManualResetEvent(false))
                using (var engine = new SpeechRecognitionEngine(info)) {
                    engine.SetInputToAudioStream(stream, Pcm);
                    engine.LoadGrammar(new DictationGrammar());
                    if (commands.Length > 0) {
                        var grammar = new GrammarBuilder { Culture = info.Culture };
                        // Compose polite wording around requests, never around approval words.
                        bool requests=commands.Contains("scroll down");
                        if(requests) grammar.Append(new Choices(Catalog.Courtesy),0,1);
                        grammar.Append(new Choices(commands));
                        if(requests) grammar.Append("please",0,1);
                        engine.LoadGrammar(new Grammar(grammar) { Name = "local" });
                        if(requests) {
                            var address = new GrammarBuilder { Culture = info.Culture };
                            address.Append(new Choices("open","go to","visit"));
                            address.AppendDictation();
                            address.Append("dot");
                            address.Append(new Choices(Catalog.Endings));
                            engine.LoadGrammar(new Grammar(address) { Name = "address" });
                        }
                        if (commands.Contains("write on screen")) {
                            // Give corrections a complete parse beside free-form domain dictation.
                            // This grammar only proposes a new name and can never produce a clear action.
                            var names=commands.Where(x=>x.StartsWith("open ",StringComparison.Ordinal))
                                .Select(x=>x.Substring(5)).ToArray();
                            var correction=new GrammarBuilder { Culture=info.Culture };
                            correction.Append(new Choices("open","launch","start"));
                            correction.Append(new Choices(names));
                            correction.Append(new Choices("actually","i mean"));
                            correction.Append(new Choices(names));
                            engine.LoadGrammar(new Grammar(correction) { Name="correction" });
                            var note = new GrammarBuilder { Culture = info.Culture };
                            note.Append("write on screen");
                            note.AppendDictation();
                            engine.LoadGrammar(new Grammar(note) { Name = "note" });
                        }
                    }
                    var parts = new List<string>();
                    bool clear = true, website = true, error = false;
                    engine.SpeechRecognized += (s, e) => {
                        parts.Add(e.Result.Text);
                        var q = Catalog.Clean(e.Result.Text);
                        // Calibrate only explicit multiword navigation from the local grammar.
                        // Bare names, focus and approval words still require the higher confidence.
                        float threshold = q == "scroll down" || q == "scroll up" ? .70f :
                            (q.StartsWith("launch ",StringComparison.Ordinal) || q.StartsWith("go to ",StringComparison.Ordinal)) ? .77f : .80f;
                        website &= e.Result.Confidence>=.65f && (e.Result.Grammar.Name=="address" || e.Result.Grammar.Name=="local");
                        clear &= e.Result.Confidence >= threshold && e.Result.Grammar.Name == "local";
                    };
                    engine.SpeechRecognitionRejected += (s, e) => clear = website = false;
                    engine.RecognizeCompleted += (s, e) => {
                        error = e.Error != null || e.Cancelled || !e.InputStreamEnded;
                        done.Set();
                    };
                    engine.RecognizeAsync(RecognizeMode.Multiple);
                    if (WaitHandle.WaitAny(new[] { done, cancel.WaitHandle }, timeout) != 0) {
                        engine.RecognizeAsyncCancel();
                        done.WaitOne(500);
                        return null;
                    }
                    if (error || cancel.IsCancellationRequested || parts.Count == 0) return null;
                    return new Transcript(string.Join(" ", parts), clear && parts.Count == 1, website && parts.Count == 1);
                }
            } catch (Exception) { return null; }
            finally { Monitor.Exit(gate); }
        }

        internal static string[] Commands(Catalog catalog, bool allowNotes=false, bool launcher=false) {
            var list = new List<string>(catalog.Commands.Keys.Where(q=>!q.Contains("."))) { "cancel", "stop" };
            list.AddRange(catalog.Gestures.Keys);
            list.AddRange(Voice.Sizes.Keys);
            list.AddRange(Voice.Marks);
            if (allowNotes) list.Add("write on screen");
            foreach (var x in catalog.Items.Where(i => i.Launchable)) {
                list.Add("open " + x.Name);
                list.Add("launch " + x.Name);
                list.Add("start " + x.Name);
                if (x.Alias != "") list.Add("open " + x.Alias);
                if (launcher) {
                    list.Add(x.Name);
                    if(x.Kind==Kind.Website && x.Name=="YouTube")list.Add("you tube");
                    if(x.Alias!="") list.Add(x.Alias);
                }
            }
            foreach(string request in list.Where(q=>q.StartsWith("open ",StringComparison.Ordinal)).ToArray())
                foreach(string verb in Catalog.OpenVerbs) list.Add(verb+request.Substring(4));
            return list.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }
}
