using Batto;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

internal static partial class FunctionEvaluations {
    // Only pure decisions and in-memory protocol helpers are invoked this way.
    // Fail on a changed signature instead of skipping the corresponding group.
    static T BindDecision<T>(Type type,string name) where T:class {
        var fn=type.GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Instance);
        if(fn==null)throw new MissingMethodException(type.Name,name);
        return (T)(object)Delegate.CreateDelegate(typeof(T),fn);
    }

    sealed class Chunks:MemoryStream {
        readonly int size;
        internal Chunks(byte[] data,int stride):base(data,false){size=stride;}
        public override int Read(byte[] data,int offset,int count){
            return base.Read(data,offset,Math.Min(count,size));
        }
    }
    static void FrameBoundaries() {
        var full=BindDecision<Action<Stream,byte[],int>>(typeof(OfflineSpeech),"ReadFully");
        var frame=BindDecision<Func<Stream,long,string>>(typeof(OfflineSpeech),"ReadFrame");
        using(var inactive=new OfflineSpeech()) {
            for(int ms=0;ms<=30000;ms+=25)
                Check("OfflineSpeech.CommandWait",Key(ms,"unconfigured"),ms,()=>inactive.CommandWait(ms));
        }
        foreach(int split in new[]{1,2,3,5,11,12,13,32,128})
        for(int n=0;n<=104;n++) {
            var data=Enumerable.Range(0,n+1).Select(i=>(byte)(32+i%95)).ToArray();
            foreach(bool missing in Bits) {
                if(missing && n==0)continue;
                byte[] sent=missing?data.Take(n-1).ToArray():data;
                Check("OfflineSpeech.ReadFully",Key(n,split,sent.Length),true,()=>{
                    var result=Enumerable.Repeat((byte)255,n+1).ToArray();
                    using(var stream=new Chunks(sent,split)) {
                        try {
                            full(stream,result,n);
                            return !missing && stream.Position==n && result[n]==255 && result.Take(n).SequenceEqual(sent.Take(n));
                        }catch(EndOfStreamException){
                            return missing && stream.Position==n-1 && result.Take(n-1).SequenceEqual(sent)
                                && result[n-1]==255 && result[n]==255;
                        }
                    }
                });
            }
            long expected=0x100000000L+n;
            foreach(string fault in new[]{"ok","id","cut","nonascii","control","header"}) {
                if(n==0 && (fault=="nonascii" || fault=="control" || fault=="cut"))continue;
                var words=data.Take(n).ToArray();
                if(fault=="nonascii")words[n/2]=128;
                if(fault=="control")words[n/2]=10;
                byte[] packet=BitConverter.GetBytes(expected+(fault=="id"?1:0)).Concat(BitConverter.GetBytes(n)).Concat(words).ToArray();
                if(fault=="cut")packet=packet.Take(packet.Length-1).ToArray();
                if(fault=="header")packet=packet.Take(11).ToArray();
                string want=fault=="header"?"short":n>96 || fault=="id"?"invalid":
                    fault=="cut"?"short":fault=="ok"?"ok/"+Encoding.ASCII.GetString(words):"invalid";
                Check("OfflineSpeech.ReadFrame",Key(split,n,fault),want,()=>{
                    using(var input=new Chunks(packet,split)) {
                        try {string decoded=frame(input,expected);return input.Position==packet.Length?"ok/"+decoded:"unread";}
                        catch(EndOfStreamException){return "short";}
                        catch(InvalidDataException){return "invalid";}
                    }
                });
            }
        }
    }

    static void ReplayLimits() {
        var replay=BindDecision<Func<LiveSpeech,byte[]>>(typeof(LiveSpeech),"BoundedReplay");
        var marked=typeof(LiveSpeech).GetField("capturePrefixMarked",BindingFlags.Instance|BindingFlags.NonPublic);
        var prefix=typeof(LiveSpeech).GetField("capturedWakePrefix",BindingFlags.Instance|BindingFlags.NonPublic);
        if(marked==null || prefix==null)throw new Exception("Missing wake observation");
        // The original ring allowance is (14 + 25) frames. Up to ten more
        // onset frames may belong to the same wake, at most once before writing.
        const int wakeCap=80000+(14+25)*640;
        var bytes=new byte[256002];
        for(int i=0;i<bytes.Length;i++)bytes[i]=(byte)(31*i+5);
        foreach(var scope in new[]{RecoveryScope.Wake,RecoveryScope.Command})
        foreach(int extra in new[]{-640,-1,0,1,2,639,640,641,1280,1920,2560,3200,3840,4480,5120,5760,6399,6400,6401,7040})
        foreach(string timing in new[]{"first","late","twice","sealed","canceled"})
        {
            bool valid=scope==RecoveryScope.Wake && extra>=0 && extra<=6400 && extra%640==0;
            var counts=new[]{4798,4800,4802,wakeCap-2,wakeCap,wakeCap+2,wakeCap+640,wakeCap+642,
                wakeCap+6398,wakeCap+6400,wakeCap+6402,255998,256000,256002}.AsEnumerable();
            if(timing=="first" && valid)
                counts=counts.Concat(Enumerable.Range(-56,113).Select(i=>wakeCap+extra+2*i)).Distinct();
            foreach(int n in counts) {
                if(timing=="twice" && n!=4800 || timing=="first" && !valid && extra!=0 && n!=4800 ||
                    timing=="canceled" && n<4800)continue;
                using(var signal=new ManualResetEventSlim(false)) {
                    var live=new LiveSpeech(new string[0],CancellationToken.None,scope:scope,native:stream=>{
                        signal.Wait();return null;
                    });
                    try {
                        bool early=timing=="first" || timing=="twice";
                        bool expectedMark=valid && early || scope==RecoveryScope.Wake && timing=="twice";
                        int expectedPrefix=valid && early ? extra : expectedMark ? 640 : 0;
                        if(early)live.MarkCapturedWakePrefix(extra);
                        if(timing=="twice")live.MarkCapturedWakePrefix(640);
                        live.Write(bytes,0,n);
                        if(timing=="late")live.MarkCapturedWakePrefix(extra);
                        if(timing=="canceled")live.Abort();
                        else live.Finish();
                        if(timing=="sealed" || timing=="canceled")live.MarkCapturedWakePrefix(extra);
                        // The input length distinguishes late and sealed attempts,
                        // but it isn't part of the input for a pre-write marker.
                        if(!early || n==4800)
                            Check("LiveSpeech.MarkCapturedWakePrefix",Key(scope,extra,timing,early?0:n),
                                Key(expectedMark,expectedPrefix),()=>Key(marked.GetValue(live),prefix.GetValue(live)));
                        // Count each distinct buffer/scope/prefix/state only once.
                        string state=timing=="canceled" || n<4800?"aborted":"sealed";
                        if(timing=="first" && scope==RecoveryScope.Wake && valid ||
                            extra==0 && (timing=="first" && scope==RecoveryScope.Command || timing=="canceled" && n>=4800)) {
                            int cap=scope==RecoveryScope.Wake?wakeCap+expectedPrefix:256000;
                            bool accepted=state=="sealed" && n<=cap;
                            string replayKey=Key(scope,n,expectedPrefix,state);
                            Check("LiveSpeech.SetLength",Key(replayKey,n+2),true,()=>{
                                long original=live.Length;
                                try { live.SetLength(n+2);return false; }
                                catch(NotSupportedException){return live.Length==original;}
                            });
                            Check("LiveSpeech.Flush",replayKey,true,()=>{
                                long position=live.Position,length=live.Length;bool failed=live.Failed;
                                live.Flush();
                                return live.Position==position && live.Length==length && live.Failed==failed;
                            });
                            Check("LiveSpeech.BoundedReplay",replayKey,true,()=>{
                                var copy=replay(live);
                                return accepted ? copy!=null && copy.Length==n && copy.SequenceEqual(bytes.Take(n)) : copy==null;
                            });
                        }
                    } finally {
                        signal.Set();
                        if(!live.Completed.Wait(5000))throw new Exception("Synthetic replay worker did not finish");
                    }
                }
            }
        }
    }
}
