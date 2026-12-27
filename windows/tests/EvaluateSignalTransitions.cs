using Batto;
using System;
using System.Linq;
using System.Threading;

internal static partial class FunctionEvaluations {
    static void SignalTransitions() {
        // A sinusoidal background can be modelled only after consecutive
        // matching blocks. A cleared room must leave the next block untouched.
        for(int freq=83;freq<419;freq+=7)
        for(int amp=1400;amp<13400;amp+=500) {
            var first=Tone(freq,0,amp);
            var second=Tone(freq,1,amp);
            var third=Tone(freq,2,amp);
            string pair=Key(freq,amp);
            Check("RoomTone.Filter",pair,true,()=>{
                var room=new RoomTone();
                byte[] onset=(byte[])first.Clone(),next=(byte[])second.Clone();
                room.Filter(onset);room.Filter(next);
                long error=0;
                for(int j=0;j<next.Length;j+=2){int sample=BitConverter.ToInt16(next,j);error+=(long)sample*sample;}
                return onset.SequenceEqual(first) && error < 320L*amp*amp/500;
            });
            Check("RoomTone.Clear",pair,true,()=>{
                var room=new RoomTone();
                room.Filter((byte[])first.Clone());room.Filter((byte[])second.Clone());room.Clear();
                var next=(byte[])third.Clone();room.Filter(next);return next.SequenceEqual(third);
            });
        }

        // Identical PCM can be an onset in a fresh room but still sit below
        // the established command threshold in a calibrated noisy room.
        Func<int,byte[]> block=amplitude=>{
            byte[] result=new byte[640];
            for(int j=0;j<320;j++){
                int sample=(j%2==0?1:-1)*amplitude;
                result[j*2]=(byte)sample;result[j*2+1]=(byte)(sample>>8);
            }
            return result;
        };
        var probe=block(145);
        Func<SoundGate,bool> opens=gate=>{
            int count=0;
            for(int j=0;j<2;j++)gate.Feed(probe,()=>{count++;return null;},null);
            return count==1;
        };
        for(int level=70;level<100;level++)
        for(int duration=20;duration<58;duration++) {
            var ambient=block(level);
            Func<SoundGate> trained=()=>{
                var g=new SoundGate();
                for(int i=0;i<duration;i++)g.Feed(ambient,()=>{throw new Exception("Noise opened a turn");},null);
                return g;
            };
            string input=Key(level,duration);
            Check("SoundGate.UseRoom",input,true,()=>{
                var source=trained();var fresh=new SoundGate();fresh.UseRoom(source);
                return fresh.SilenceMs==0 && !opens(fresh) && opens(new SoundGate());
            });
            Check("SoundGate.Reset",input,true,()=>{
                var g=trained();g.Reset();return g.SilenceMs==0 && !g.Speaking && !g.Finished && opens(g);
            });
            foreach(bool wait in Bits)Check("SoundGate.Clear",Key(level,duration,wait),true,()=>{
                var g=trained();g.Clear(wait);
                return g.SilenceMs==0 && !g.NoiseOnly && !g.Speaking && !opens(g);
            });
        }

        var sampleStream=new LiveSpeech(new string[0],CancellationToken.None,native:s=>null);
        try {
            foreach(string wake in new[]{"","hey batto","hello north","computer","page reader","hey browser"})
            foreach(string command in new[]{"stop","cancel","scroll up","scroll down","stop now","don't stop","cancel later","pause","again",
                "scroll","up","down","stop?","cancel that","stop and scroll","type stop","show words","repeat that","yes","no","open mail","please stop"})
            foreach(string prefix in new[]{"","hey batto ","hello north ","computer ","page reader ","hey browser ","I said "})
            foreach(bool local in Bits) {
                string partial=prefix+command;
                bool shortEscape=local && (command=="stop" || command=="cancel") && prefix==(wake==""?"":wake+" ");
                Check("LiveSpeech.Hypothesis",Key(partial,wake,local),true,()=>{
                    sampleStream.Hypothesis(partial,wake,local);
                    return sampleStream.Partial==partial && sampleStream.ShortCommand==shortEscape;
                });
            }
        } finally {sampleStream.Abort();sampleStream.Completed.Wait();}
    }
}
