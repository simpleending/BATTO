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
        internal VoiceDiagnostics.Sample Diagnostics;
        internal void Hypothesis(string text,string wake,bool local) {
            var words=Catalog.Clean(text);
            if(wake!="") words=words.StartsWith(wake+" ",StringComparison.Ordinal) ? words.Substring(wake.Length+1) : "";
            Partial=text;
            ShortCommand=local && SoundGate.ShortStem(words);
        }
        internal LiveSpeech(string[] grammar, CancellationToken cancel,string wake="") {
            result = Task.Run(() => {
                using (cancel.Register(Abort)) {
                    try {
                        var transcript = Speech.DecodeStream(this, grammar, cancel, 29000,wake);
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
