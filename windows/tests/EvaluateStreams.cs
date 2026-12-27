using Batto;
using System;
using System.IO;
using System.Linq;
using System.Threading;

// Exercise the exact native-provider boundary with incomplete transport frames.
// The supplied provider reads only this in-memory signal. It deliberately returns
// a usable transcript even on cancellation so any leaked authority is observable.
internal static partial class FunctionEvaluations {
    static void Streams() {
        for(int i=0;i<1024;i++) {
            int bytes=i<512?4800+i*2:72000+(i-768)*2;
            int chunk=new[]{2,62,318,640,642,1024,2048,4096}[i%8];
            var signal=new byte[bytes];
            for(int j=0;j<bytes;j++)signal[j]=(byte)(17*j+(j>>8));
            bool readOk=false,replayOk=false,seekOk=false;
            var scripted=new Transcript("scroll up",true);
            // Read unaligned chunks across the source write boundaries. Re-seek
            // only after EOF, inside the worker lifetime of this completed turn.
            var live=new LiveSpeech(new string[0],CancellationToken.None,native:s=>{
                var b=new byte[chunk+6];int count,total=0;bool same=true;
                while((count=s.Read(b,3,chunk))>0) {
                    if(count>bytes-total)throw new InvalidDataException();
                    for(int k=0;k<count;k++)if(b[k+3]!=signal[total+k])same=false;
                    total+=count;
                }
                readOk=total==bytes && same && s.Position==bytes;
                using(var copy=s.ReplyReplay())replayOk=bytes>72000?copy==null:
                    copy!=null && !copy.CanWrite && copy.ToArray().SequenceEqual(signal);
                long pos=s.Seek(-chunk,SeekOrigin.End);
                seekOk=pos==bytes-chunk && s.Read(b,0,chunk)==chunk && b.Take(chunk).SequenceEqual(signal.Skip(bytes-chunk));
                return scripted;
            });
            string key=Key(bytes,chunk);
            try {
                for(int start=0;start<bytes;start+=640)live.Write(signal,start,Math.Min(640,bytes-start));
                var result=live.Finish();
                if(!result.Wait(5000))throw new TimeoutException("Stream teardown");
                Check("LiveSpeech.Write",key,true,()=>live.Length==bytes && !live.Failed);
                Check("LiveSpeech.Read",key,true,()=>readOk);
                Check("LiveSpeech.Seek",key,true,()=>seekOk);
                Check("LiveSpeech.ReplyReplay",key,true,()=>replayOk);
                Check("LiveSpeech.Finish",key,true,()=>Object.ReferenceEquals(scripted,result.Result));
            } finally {live.Abort();}
            var cancelled=new LiveSpeech(new string[0],CancellationToken.None,native:s=>{
                var b=new byte[chunk];while(s.Read(b,0,chunk)>0){}
                return scripted;
            });
            try {
                cancelled.Write(signal,0,bytes);
                cancelled.Abort();
                cancelled.Write(signal,0,2);
                Check("LiveSpeech.Abort",key,true,()=>cancelled.Completed.Wait(5000) && cancelled.Completed.Result==null &&
                    cancelled.Failed && cancelled.Finish().Result==null && cancelled.ReplyReplay()==null);
            } finally {cancelled.Abort();}
        }
    }
}
