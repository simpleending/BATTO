using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Batto;

// Pure fabricated PCM and a silent injected recognizer: no mic, foreground or actions.
internal static class CapturePreRollVerify {
    static int total;
    static void Check(bool ok,string what){if(!ok)throw new InvalidOperationException(what);total++;Console.WriteLine("PASS "+what);}
    static byte[] Block(int amplitude) {
        var b=new byte[640];
        for(int i=0;i<320;i++) {short s=(short)(i%2==0?amplitude:-amplitude);b[i*2]=(byte)s;b[i*2+1]=(byte)(s>>8);}
        return b;
    }
    static int PrefixBytes(LiveSpeech stream) {
        return (int)typeof(LiveSpeech).GetField("capturedWakePrefix",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(stream);
    }
    static bool Replay(int count,int marker,bool late,RecoveryScope scope) {
        using(var hold=new ManualResetEventSlim(false)){
            var stream=new LiveSpeech(new string[0],CancellationToken.None,scope:scope,native:s=>{hold.Wait(4000);return null;});
            try{
                if(!late && marker>=0)stream.MarkCapturedWakePrefix(marker);
                if(marker==-2){stream.MarkCapturedWakePrefix(0);stream.MarkCapturedWakePrefix(6400);}
                stream.Write(new byte[count],0,count);
                if(late && marker>=0)stream.MarkCapturedWakePrefix(marker);
                var work=stream.Finish();
                var result=(byte[])typeof(LiveSpeech).GetMethod("BoundedReplay",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(stream,null);
                if(result!=null)Array.Clear(result,0,result.Length);
                hold.Set();if(!work.Wait(5000))throw new Exception("fixture worker did not finish");
                return result!=null;
            }finally{hold.Set();stream.Abort();stream.Dispose();}
        }
    }
    static byte[] Capture(SoundGate gate,RecoveryScope scope,int lead,int weak,out int marked) {
        LiveSpeech live=null;
        using(var captured=new MemoryStream()){
            Func<LiveSpeech> begin=()=>live=new LiveSpeech(new string[0],CancellationToken.None,scope:scope,native:s=>{
                byte[] bytes=new byte[1024];int n;while((n=s.Read(bytes,0,bytes.Length))>0)captured.Write(bytes,0,n);
                return null;
            });
            try {
                for(int i=0;i<lead;i++)gate.Feed(Block(weak),begin,live);
                Check(live==null,"weak pre-context alone does not start a turn");
                for(int i=0;i<4;i++)gate.Feed(Block(i%2==0?850:1550),begin,live);
                Check(live!=null&&gate.Speaking,"two loud blocks still start; no onset threshold change");
                for(int i=0;i<40&&!gate.Finished&&!gate.NoiseOnly;i++)gate.Feed(Block(0),begin,live);
                Check(gate.Finished&&!gate.NoiseOnly,"normal silence seals the captured turn");
                marked=PrefixBytes(live);
                Check(live.Finish().Wait(5000),"injected reader finishes normally");
                return captured.ToArray();
            }finally{if(live!=null){live.Abort();live.Dispose();}}
        }
    }
    static void PushWeak(SoundGate gate,int frames,int amplitude) {
        for(int i=0;i<frames;i++)gate.Feed(Block(amplitude),()=>{throw new Exception("weak history opened turn");},null);
    }
    static int LateEscape(int voiced) {
        var gate=new SoundGate();LiveSpeech live=null;
        Func<LiveSpeech> begin=()=>live=new LiveSpeech(new string[0],CancellationToken.None,scope:RecoveryScope.Command,native:s=>{
            var b=new byte[1024];while(s.Read(b,0,b.Length)>0){}return null;
        });
        try {
            PushWeak(gate,24,31);
            for(int i=0;i<voiced;i++)gate.Feed(Block(i%2==0?850:1550),begin,live);
            if(live==null)throw new InvalidOperationException("synthetic late escape did not start");
            live.Hypothesis("stop","",true);
            for(int i=0;i<35&&!gate.Finished&&!gate.NoiseOnly;i++)gate.Feed(Block(0),begin,live);
            if(!gate.Finished||!live.Finish().Wait(5000))throw new InvalidOperationException("late escape did not seal");
            return gate.SilenceMs;
        }finally{if(live!=null){live.Abort();live.Dispose();}}
    }
    static void Main() {
        const int old=104960;
        Check(80000+SoundGate.MaxCapturePaddingBytes==old,"ungated wake length limit is unchanged");
        Check(SoundGate.MaxExtraCapturePrefixBytes==6400,"only 200 ms added onset is possible");
        Check(Replay(old,-1,false,RecoveryScope.Wake),"old direct wake boundary inclusive");
        Check(!Replay(old+640,-1,false,RecoveryScope.Wake),"direct oversized wake still refused");
        Check(Replay(old+6400,6400,false,RecoveryScope.Wake),"exact known extra ambient context permitted");
        Check(!Replay(old+6400+640,6400,false,RecoveryScope.Wake),"no oversized wake beyond known context");
        Check(!Replay(old+640,641,false,RecoveryScope.Wake),"invalid partial-frame mark cannot increase bound");
        Check(!Replay(old+640,7040,false,RecoveryScope.Wake),"overlimit metadata cannot increase bound");
        Check(!Replay(old+1280,640,false,RecoveryScope.Wake),"known context cannot admit an arbitrary additional suffix");
        Check(!Replay(old+640,640,true,RecoveryScope.Wake),"late metadata cannot change wake allowance");
        Check(!Replay(old+640,-2,false,RecoveryScope.Wake),"capture allowance can be recorded only once");
        var wake=OfflineGrammar.Pick(null,"hey batto",RecoveryScope.Wake,null,"hey batto");
        Check(wake!=null && wake.Clear && Listening.Match(wake,"hey batto")=="","exact isolated local wake only arms");
        Check(OfflineGrammar.Pick(null,"hello hey batto",RecoveryScope.Wake,null,"hey batto")==null,"unrelated preceding word cannot arm wake");
        Check(OfflineGrammar.Pick(null,"hey batto scroll down",RecoveryScope.Wake,null,"hey batto")==null,"compound wake cannot arm from lone fallback");
        var yes=OfflineGrammar.Pick(null,"yes",RecoveryScope.ReplyChrome,null,"");
        Check(yes==null || !yes.Clear,"bare local yes never approves");
        int marked;
        var gate=new SoundGate();
        byte[] bytes=Capture(gate,RecoveryScope.Wake,22,31,out marked);
        Check(marked==6400,"gate records actual extended captured wake prefix");
        Check(bytes.Length==(22+4+25)*640,"all weak onset frames and normal wake endpoint retained");
        Check(bytes.Take(22*640).SequenceEqual(Enumerable.Range(0,22).SelectMany(i=>Block(31))),"wake pre-roll byte exact");
        var reply=new SoundGate{AwaitingReply=true};
        bytes=Capture(reply,RecoveryScope.ReplyChrome,22,31,out marked);
        Check(marked==0&&bytes.Length==(12+4+25)*640,"pending reply keeps old ring and endpoint budgets");
        var cleared=new SoundGate();PushWeak(cleared,24,19);cleared.Clear(false);
        bytes=Capture(cleared,RecoveryScope.Command,7,33,out marked);
        Check(bytes.Length==(7+4+30)*640&&bytes.Take(7*640).SequenceEqual(Enumerable.Range(0,7).SelectMany(i=>Block(33))),
            "turn clear discards previous weak history");
        var transition=new SoundGate();PushWeak(transition,24,19);transition.AwaitingReply=true;
        bytes=Capture(transition,RecoveryScope.ReplyChrome,7,33,out marked);
        Check(bytes.Length==(7+4+25)*640&&bytes.Take(7*640).SequenceEqual(Enumerable.Range(0,7).SelectMany(i=>Block(33))),
            "approval mode change clears previous ambient history even before explicit clear");
        var muted=new SoundGate();muted.Clear(true);
        for(int i=0;i<7;i++)muted.Feed(Block(900),()=>{throw new Exception("muted onset replayed");},null);
        for(int i=0;i<25;i++)muted.Feed(Block(0),()=>{throw new Exception("muted onset replayed");},null);
        bytes=Capture(muted,RecoveryScope.Command,7,33,out marked);
        Check(bytes.Take(7*640).SequenceEqual(Enumerable.Range(0,7).SelectMany(i=>Block(33))),"interrupted turn waits for silence and never queues old frames");
        foreach(int voiced in new[]{55,60,64,68,72})
            Check(LateEscape(voiced)==240,"same legacy fast-stop boundary despite added onset: "+voiced);
        foreach(int voiced in new[]{80,85,90})
            Check(LateEscape(voiced)==600,"no broadened fast-stop boundary after legacy clock: "+voiced);
        Console.WriteLine(total+" capture prefix, wake bound and no-authority assertions passed.");
    }
}
