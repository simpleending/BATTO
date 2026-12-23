using System;
using System.IO;
using System.Threading;
using Batto;

// No microphone, profile or action dispatcher. Generated tones exercise capture timing;
// separate natural-language decoder tests are required for recognition accuracy.
class EndpointVerify {
    static int checks;
    static void Check(bool ok,string cue) { if(!ok)throw new Exception(cue);checks++; }
    static byte[] Frame(int i,bool loud) {
        var block=new byte[640];
        if(loud)for(int n=0;n<320;n++){
            short sample=(short)((600+(i%3)*600)*Math.Sin(2*Math.PI*180*(i*320+n)/16000));
            block[2*n]=(byte)sample;block[2*n+1]=(byte)(sample>>8);
        }
        return block;
    }
    static int[] Run(RecoveryScope scope,bool command,bool reply,string partial,int pause) {
        var g=new SoundGate();g.AwaitingReply=reply;LiveSpeech live=null;
        for(int i=0;i<160;i++) {
            if(i==30 && live!=null)live.Hypothesis(partial,"",true);
            bool loud=(i>=15 && i<30)||(i>=30+pause && i<45+pause);
            g.Feed(Frame(i,loud),()=>{
                live=new LiveSpeech(new[]{"focus search"},CancellationToken.None,scope:scope,native:ls=>{
                    var b=new byte[2048];while(ls.Read(b,0,b.Length)>0){}return null;
                });
                live.CommandCapture=command;return live;
            },live);
            if(g.NoiseOnly||g.TooLong)throw new Exception("unexpected ambient gate");
            if(g.Finished){if(live==null || !live.Finish().Wait(2500))throw new Exception("unsealed");return new[]{i+1,g.SilenceMs};}
        }
        throw new Exception("no endpoint");
    }
    static int Main() {
        foreach(var word in new[]{"scroll","scroll down","focus search","show numbers","open youtube"}) {
            var r=Run(RecoveryScope.Command,true,false,word,16);
            Check(r[0]>=61 && r[1]==600,"preserve paused continuation: "+word);
        }
        Check(Run(RecoveryScope.None,true,false,"scroll",16)[1]==600,"native-only gets normal command window");
        Check(Run(RecoveryScope.Command,true,false,"scroll",42)[0]<72,"distinct turns not joined");
        Check(Run(RecoveryScope.Command,true,false,"stop",16)[1]==240,"stop fast");
        Check(Run(RecoveryScope.Command,true,false,"cancel",16)[1]==240,"cancel fast");
        Check(Run(RecoveryScope.Wake,false,false,"stop",16)[1]==500,"wake cannot shorten");
        Check(Run(RecoveryScope.ReplyChrome,false,true,"cancel",16)[1]==500,"no shortened pending approval");
        Check(Run(RecoveryScope.Command,true,true,"stop",16)[1]==500,"pending reply wins even if stream claims command");
        Check(!SoundGate.FastFinal(new Transcript("scroll down",true),""),"stale stop hypothesis cannot authorize scroll");
        Check(!SoundGate.FastFinal(new Transcript("stop",false),"")&&!SoundGate.FastFinal(null,""),"no weak final");
        Check(SoundGate.FastFinal(new Transcript("cancel",true),""),"verified escape");
        Check(!LiveSpeech.HasUnmatchedWords(RecoveryScope.Command,null,"?!"),"punctuation is not words");
        Check(LiveSpeech.HasUnmatchedWords(RecoveryScope.Command,null,"fictional words"),"diagnose unmatched, not silence");
        Check(!LiveSpeech.HasUnmatchedWords(RecoveryScope.Command,new Transcript("stop",true),"stop"),"matched");
        Check(!LiveSpeech.HasUnmatchedWords(RecoveryScope.ReplyChrome,null,"yes"),"reply is not command");
        var vocab=OfflineGrammar.RoutineVocabulary(new Catalog());
        Func<string,string,bool> agreed=(native,local)=>{
            var r=OfflineGrammar.Pick(native==null?null:new Transcript(native,false),local,RecoveryScope.Command,vocab);
            return r!=null && r.Clear;
        };
        Check(agreed("focus search","Focus. Search."),"two engines agree on focus words despite pause punctuation");
        Check(agreed("scroll down a little","Scroll down, a little."),"two engines agree on exact amount");
        Check(agreed("Scroll. Up.","scroll up"),"symmetric punctuation");
        foreach(var pair in new[]{
            new[]{(string)null,"Scroll. Down."},new[]{"scroll up","Scroll. Down."},
            new[]{"scroll down","Scroll. Down a little."},new[]{"scroll down","Scroll down. No scroll up."},
            new[]{"don't scroll down","Don't scroll. Down."},new[]{"scroll down","Scroll. Down?"},
            new[]{"scroll down","\nScroll. Down."},new[]{"scroll down","\u00A0Scroll. Down."},new[]{"scroll down","Scroll.Down."},new[]{"scroll down","Scroll... Down."},
            new[]{"open notepad","Open. Notepad."},new[]{"close the tab","Close. The tab."},
            new[]{"send email","Send. Email."},new[]{"again","Again, please."}
        })Check(!agreed(pair[0],pair[1]),"no authority from incompatible or nonscoped words: "+pair[1]);
        Console.WriteLine(checks+" synthetic capture/dispatch guards passed.");return 0;
    }
}