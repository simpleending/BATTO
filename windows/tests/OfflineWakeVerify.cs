using System;
using System.IO;
using System.Threading;
using Batto;

// Production capture/decoder with a silent OS recognizer and synthetic PCM only.
class OfflineWakeVerify {
    static int checks;
    static void Check(bool ok,string what){if(!ok)throw new Exception(what);checks++;}
    static byte[] Pad(byte[] samples,int length){
        var b=new byte[length];Buffer.BlockCopy(samples,0,b,0,samples.Length);return b;
    }
    static Transcript Turn(OfflineSpeech helper,byte[] bytes,RecoveryScope scope,Transcript native=null){
        var stream=new LiveSpeech(new string[0],CancellationToken.None,scope==RecoveryScope.Wake?"hey batto":"",helper,scope,null,ignored=>native);
        stream.Write(bytes,0,bytes.Length);
        return stream.Finish().GetAwaiter().GetResult();
    }
    [STAThread] static int Main(string[] args){
        try{return Run(args);}catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
    static int Run(string[] args){
        if(args.Length!=1)return 2;
        using(var helper=new OfflineSpeech()){
            Check(helper.Configure(args[0]),"real packaged speech model must pass integrity checks");
            const int max=104960; // 2.5 s speech + at most 280 ms ring + 500 ms endpoint, 16kHz mono PCM16
            byte[] wake=Verify.Spoken("start voice");
            Check(wake.Length<=max,"synthetic standalone wake must fit the production limit");
            // A complete wake phrase contained inside long ambient speech must not be replayed,
            // even if Windows was unavailable. Check no worker started, not just empty text.
            var many=Pad(wake,max+640);
            Check(Turn(helper,many,RecoveryScope.Wake)==null && !helper.Running,"long ambient segment started the offline decoder");
            var windows=new Transcript("hey batto open chrome",true);
            Check(Object.ReferenceEquals(windows,Turn(helper,many,RecoveryScope.Wake,windows)) && !helper.Running,"Windows recognition should remain untouched");
            var boundary=Turn(helper,Pad(wake,max),RecoveryScope.Wake);
            Check(boundary!=null && boundary.Offline && Listening.Match(boundary,"hey batto")=="","full wake at inclusive boundary should arm only");
            var next=Turn(helper,Pad(Verify.Spoken("open Chrome"),max+640),RecoveryScope.Command);
            Check(next!=null && next.Offline && next.ReviewApp && !next.Clear,"post-wake command keeps its ordinary replay budget and requires review");
            var unrelated=Turn(helper,Verify.Spoken("open Chrome"),RecoveryScope.Wake);
            Check(unrelated==null,"a short ordinary utterance cannot be treated as a wake");
            var gate=new SoundGate();gate.Reset();LiveSpeech live=null;var data=new byte[wake.Length+32000];
            Buffer.BlockCopy(wake,0,data,16000,wake.Length);
            for(int i=0;i<data.Length&&!gate.Finished;i+=640){
                var frame=new byte[640];Buffer.BlockCopy(data,i,frame,0,Math.Min(640,data.Length-i));
                gate.Feed(frame,()=>live=new LiveSpeech(new string[0],CancellationToken.None,"hey batto",helper,RecoveryScope.Wake,null,s=>null),live);
            }
            Check(gate.Finished&&live!=null,"real ambient segmentation should capture the synthetic wake");
            var armed=live.Finish().GetAwaiter().GetResult();
            Check(armed!=null && armed.Offline && Listening.Match(armed,"hey batto")=="","a normally gated wake should still arm but never execute");
        }
        Console.WriteLine(checks+" wake and routing checks passed; no microphone or foreground actions");return 0;
    }
}
