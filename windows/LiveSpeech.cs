using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Batto {
    // The speech worker reads only the samples supplied by this one hold.
    // Reads block until enough audio arrives or Release closes the input.
    sealed class LiveSpeech : Stream {
        readonly byte[] buffer = new byte[20 * 32000];
        readonly Task<Transcript> result;
        int written, read;
        bool sealedInput, aborted;
        internal bool Failed { get { lock (buffer) return aborted; } }
        internal Task<Transcript> Completed { get { return result; } }
        internal volatile string Partial = "";
        internal volatile bool ShortCommand;
        internal bool CommandCapture; // capture mode, independent of optional decoder availability
        // Per-turn non-routing evidence only. Never store, display or log the words.
        internal bool LocalWordsUnmatched { get; private set; }
        internal static bool HasUnmatchedWords(RecoveryScope scope,Transcript accepted,string decoded) {
            if(scope!=RecoveryScope.Command || accepted!=null || String.IsNullOrEmpty(decoded))return false;
            foreach(char c in decoded)if((c>='a' && c<='z') || (c>='A' && c<='Z'))return true;
            return false;
        }
        internal volatile VoiceDiagnostics.Sample Diagnostics;
        internal readonly OfflineSpeech Offline;
        internal readonly RecoveryScope OfflineScope;
        internal readonly System.Collections.Generic.HashSet<string> OfflineRoutines;
        byte[] BoundedReplay() {
            lock(buffer){
                // Wake recovery only accepts a standalone phrase: allow 2.5s of speech
                // plus the existing capture ring and normal endpoint. Do not truncate,
                // discard the native result, or apply a second energy/silence gate.
                int max=OfflineScope==RecoveryScope.Wake ? 80000+SoundGate.MaxCapturePaddingBytes : OfflineSpeech.WindowBytes;
                if(aborted || !sealedInput || written<4800 || written>max)return null;
                var snapshot=new byte[written];Buffer.BlockCopy(buffer,0,snapshot,0,written);return snapshot;
            }
        }
        internal void Hypothesis(string text,string wake,bool local) {
            var words=Catalog.Clean(text);
            if(wake!="") words=words.StartsWith(wake+" ",StringComparison.Ordinal) ? words.Substring(wake.Length+1) : "";
            Partial=text;
            ShortCommand=local && SoundGate.FastEscape(words);
        }
        internal LiveSpeech(string[] grammar, CancellationToken cancel,string wake="",OfflineSpeech offline=null,RecoveryScope scope=RecoveryScope.None,
            System.Collections.Generic.HashSet<string> routines=null, Func<LiveSpeech,Transcript> native=null) {
            Offline=offline;OfflineScope=scope;OfflineRoutines=routines;CommandCapture=scope==RecoveryScope.Command;
            result = Task.Run(() => {
                using (cancel.Register(Abort)) {
                    try {
                        var transcript = native==null ? Speech.DecodeStream(this, grammar, cancel, 29000,wake) : native(this);
                        var local=Offline;
                        // An absent OS recognizer can return before the first block. The bundled
                        // decoder must see this one normally ended input, not the next microphone turn.
                        if(local!=null && local.Enabled && scope!=RecoveryScope.None){
                            var wait=System.Diagnostics.Stopwatch.StartNew();
                            lock(buffer)while(!sealedInput && !aborted && !cancel.IsCancellationRequested && wait.ElapsedMilliseconds<20000)
                                Monitor.Wait(buffer,Math.Max(1,20000-(int)wait.ElapsedMilliseconds));
                        }
                        if(local!=null && local.Enabled && !cancel.IsCancellationRequested && OfflineGrammar.CanTry(transcript,scope,OfflineRoutines)){
                            var pcm=BoundedReplay();
                            if(pcm!=null)try{
                                string text=local.Decode(pcm,pcm.Length,cancel,Diagnostics);
                                if(text!=null && !cancel.IsCancellationRequested) {
                                    var first=transcript;
                                    transcript=OfflineGrammar.Pick(first,text,scope,OfflineRoutines,wake);
                                    // An injected native engine is a complete provider replacement, including
                                    // genuinely absent Windows speech. Do not silently invoke the OS behind it.
                                    if(native==null && scope==RecoveryScope.Command && (transcript==null || !transcript.Clear)) {
                                        string exact=OfflineGrammar.MissingRoutineConfirmation(first,text,OfflineRoutines);
                                        if(exact!="" && Speech.ConfirmsRoutine(pcm,exact,OfflineRoutines,cancel,text))
                                            transcript=new Transcript(exact,true,offline:true);
                                    }
                                    LocalWordsUnmatched=HasUnmatchedWords(scope,transcript,text);
                                }
                            }finally{Array.Clear(pcm,0,pcm.Length);}
                        }
                        lock (buffer) return !aborted && sealedInput && !cancel.IsCancellationRequested ? transcript : null;
                    }
                    finally { lock (buffer) {
                        if (!sealedInput) aborted = true;
                        Array.Clear(buffer, 0, buffer.Length);
                        Monitor.PulseAll(buffer);
                    } }
                }
            });
        }

        // Borrow only this completed short reply, until this worker clears its existing buffer.
        internal MemoryStream ReplyReplay() {
            lock(buffer) return !aborted && sealedInput && written<=72000 ?
                new MemoryStream(buffer,0,written,false,false) : null;
        }
        internal Task<Transcript> Finish() {
            lock (buffer) {
                if (sealedInput || aborted || written < 4800) {
                    Abort();
                    return Task.FromResult<Transcript>(null);
                }
                sealedInput = true;
                Monitor.PulseAll(buffer);
                return result;
            }
        }

        internal void Abort() {
            lock (buffer) {
                aborted = true;
                Monitor.PulseAll(buffer);
            }
        }
        public override void Write(byte[] data, int offset, int count) {
            lock (buffer) {
                if (sealedInput || aborted) return;
                if (count > buffer.Length - written || (count & 1) != 0) { Abort(); return; }
                var metrics=Diagnostics;if(metrics!=null)metrics.Feed(data,offset,count);
                Buffer.BlockCopy(data, offset, buffer, written, count);
                written += count;
                Monitor.PulseAll(buffer);
            }
        }
        public override int Read(byte[] output, int offset, int count) {
            lock (buffer) {
                while (!sealedInput && !aborted && written - read < count) Monitor.Wait(buffer);
                if (aborted) return 0;
                int n = Math.Min(count, written - read);
                if (n <= 0) return 0;
                Buffer.BlockCopy(buffer, read, output, offset, n);
                read += n;
                return n;
            }
        }
        public override long Seek(long offset, SeekOrigin origin) {
            lock (buffer) {
                long pos = (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? read : Length) + offset;
                if (pos < 0 || pos > Length) throw new IOException();
                return read = (int)pos;
            }
        }
        public override long Length { get { lock (buffer) return sealedInput ? written : buffer.Length; } }
        public override long Position { get { lock(buffer) return read; } set { Seek(value, SeekOrigin.Begin); } }
        public override bool CanRead { get { return true; } }
        public override bool CanWrite { get { return true; } }
        public override bool CanSeek { get { return true; } }
        public override void Flush() {}
        public override void SetLength(long length) { throw new NotSupportedException(); }
    }
}
