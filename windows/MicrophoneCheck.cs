using System;
using System.Diagnostics;

namespace Batto {
    // A user-started level check only. No recognizer, profile, file, upload, or retained PCM.
    sealed class MicrophoneCheck {
        internal enum State { Idle, Measuring, Signal, Quiet, Unavailable, Interrupted, Cancelled, NoFrames }
        const int DurationMs=3000, FrameBytes=640, SignalPeak=512;
        readonly Func<Action<byte[],int>,ICapture> open;
        readonly Func<long> now;
        readonly Stopwatch clock=Stopwatch.StartNew();
        ICapture capture;
        long began;
        int voicedFrames;
        bool malformed, sawFrame;
        internal State Result { get; private set; }
        internal int Level { get; private set; }
        internal bool Running { get { return Result==State.Measuring; } }

        internal MicrophoneCheck(Func<Action<byte[],int>,ICapture> recorder, Func<long> time=null) {
            open=recorder; now=time ?? (()=>clock.ElapsedMilliseconds);
        }

        internal void Start() {
            if(Running) return;
            voicedFrames=0; malformed=sawFrame=false; Level=0;
            began=now();
            capture=open(Measure);
            if(capture==null || !capture.Start()) { Finish(State.Unavailable); return; }
            Result=State.Measuring;
        }

        void Measure(byte[] frame,int size) {
            if(size!=FrameBytes || frame==null || frame.Length<size) { malformed=true; return; }
            sawFrame=true;
            int peak=0;
            for(int i=0;i<size;i+=2) {
                int amplitude=Math.Abs((int)(short)(frame[i] | frame[i+1]<<8));
                if(amplitude>peak) peak=amplitude;
            }
            if(peak>=SignalPeak) voicedFrames=Math.Min(3,voicedFrames+1);
            Level=Math.Min(100,peak*100/8192);
        }

        internal void Tick() {
            if(!Running) return;
            if(now()-began>=DurationMs) { Finish(!sawFrame ? State.NoFrames : voicedFrames>=3 ? State.Signal : State.Quiet); return; }
            if(!capture.Pump() || malformed) Finish(State.Interrupted);
        }

        internal void Cancel() {
            if(Running) Finish(State.Cancelled);
        }

        void Finish(State final) {
            var current=capture; capture=null;
            Result=final;
            if(current!=null) current.Dispose();
        }
    }
}
