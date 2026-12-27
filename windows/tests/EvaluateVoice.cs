using Batto;
using System;
using System.IO;
using System.Linq;
using System.Threading;

internal static partial class FunctionEvaluations {
    static void SpeechDecisions() {
        Catalog catalog;
        using(var stream=typeof(Catalog).Assembly.GetManifestResourceStream("Navigation"))
        using(var reader=new StreamReader(stream))catalog=new Catalog(reader);
        var vocabulary=OfflineGrammar.RoutineVocabulary(catalog);
        foreach(int sign in Directions)
        foreach(string form in new[]{"scroll {0}","scroll {0} a bit","scroll {0} a little","scroll the page {0}"}) {
            string command=String.Format(form,sign>0?"down":"up");
            string other=String.Format(form,sign>0?"up":"down");
            foreach(string firstWord in new[]{"scroll","Scroll","SCROLL"})
            foreach(string delimiter in new[]{" ",", ",". ","  "})
            foreach(string ending in new[]{"",".","?"})
            foreach(string tail in new[]{""," and stop"," or wait"," then open mail"," instead"," now please"," and "+other}) {
                string guess=firstWord+delimiter+command.Substring(7)+tail+ending;
                bool valid=tail=="" && ending!="?";
                string expected=valid?command:"";
                Check("OfflineGrammar.ScrollReplayName",Key(guess),expected,
                    ()=>OfflineGrammar.ScrollReplayName(vocabulary,guess));
                Check("OfflineGrammar.MissingRoutineConfirmation",Key("scroll",guess),expected,
                    ()=>OfflineGrammar.MissingRoutineConfirmation(new Transcript("scroll",false),guess,vocabulary));
                Check("OfflineGrammar.ScrollReviewStep",Key(null,guess),valid && form=="scroll {0}"?2*sign:0,
                    ()=>OfflineGrammar.ScrollReviewStep(null,guess,vocabulary));
                foreach(string primary in new[]{command,other,"no "+command}) {
                    Check("OfflineGrammar.Pick",Key(primary,guess),valid && primary==command?command:"",
                        ()=>{var t=OfflineGrammar.Pick(new Transcript(primary,false),guess,RecoveryScope.Command,vocabulary);
                            return t!=null && t.Clear?t.Text:"";});
                }
            }
            if(form=="scroll the page {0}") {
                // A missing Windows result only permits a second acoustic check.
                // Neither the wording nor the primary may be shortened or retargeted.
                Check("OfflineGrammar.MissingRoutineConfirmation",Key(null,command),command,
                    ()=>OfflineGrammar.MissingRoutineConfirmation(null,command,vocabulary));
                foreach(string prior in new[]{other,"do not "+command,command+" in messages",command+" or stop",
                    command+" a bit","type "+command,"scroll up","scroll down","scroll","scroll the","scroll that",command})
                foreach(bool clear in Bits) {
                    bool compatible=prior=="scroll" || prior=="scroll the" || prior=="scroll that" || prior==command;
                    Check("OfflineGrammar.MissingRoutineConfirmation",Key(prior,clear,command),!clear && compatible?command:"",
                        ()=>OfflineGrammar.MissingRoutineConfirmation(new Transcript(prior,clear),command,vocabulary));
                }
                var missing=new Catalog(new StringReader(""));
                var noGestures=OfflineGrammar.RoutineVocabulary(missing);
                Check("OfflineGrammar.ScrollReplayName",Key("empty catalog",command),"",
                    ()=>OfflineGrammar.ScrollReplayName(noGestures,command));
            }
            foreach(string prior in new[]{"stop","no","cancel","not now","open mail","delete it","scroll","pause","wait","don't",other,"go back",
                "please pause","hold on","wait a second","never mind","wrong direction","actually wait","no thanks","not that","do not","undo","abort"})
            foreach(bool clear in Bits) {
                var first=new Transcript(prior,clear);
                Check("OfflineGrammar.ScrollReviewStep",Key(prior,clear,command),0,
                    ()=>OfflineGrammar.ScrollReviewStep(first,command,vocabulary));
            }
        }
        foreach(string wake in new[]{"hey batto","hello nova","okay robin","computer"})
        foreach(string body in new[]{"scroll up","scroll down","cancel","stop","scroll down a little","scroll back","focus search","open notes","close this tab","scroll the page up","stop now","cancel that","go to search","confirm","scroll down half a page","focus reply","show tabs","page down","zoom in","next tab","open a new tab","search for scroll","please scroll down","scroll up and down","scroll down?","type scroll up","start voice"})
        foreach(bool clear in Bits)
        foreach(string prefix in new[]{wake+" ","I said "+wake+" ","hey "+wake+" ","almost "+wake+" ",wake+"s ",wake+", "}) {
            string phrase=prefix+body;
            var result=new Transcript(phrase,clear);
            string expected=clear && prefix==wake+" "?body:null;
            Check("Listening.Match",Key(phrase,clear,wake),expected,()=>Listening.Match(result,wake));
            Check("SoundGate.FastFinal",Key(phrase,clear,wake),expected=="stop" || expected=="cancel",()=>SoundGate.FastFinal(result,wake));
        }
        foreach(Kind kind in Enum.GetValues(typeof(Kind)))
        foreach(string yes in new[]{"yes","confirm","go ahead","yes please","confirm close tab","confirm open link","confirm close app","confirm launch"})
        foreach(string tail in new[]{" please wait"," but no"," or cancel","?"," and then delete"," not now"," never mind"," actually stop"})
        foreach(bool clear in Bits) {
            string words=yes+tail;
            Check("Voice.ApprovesSpeech",Key(kind,words,clear),false,()=>Voice.ApprovesSpeech(kind,new Transcript(words,clear)));
        }
        foreach(var kind in new[]{Kind.CloseTab,Kind.Address,Kind.CloseNamedWindow,Kind.App})
        foreach(bool clear in Bits) {
            string exact=kind==Kind.App?"confirm launch":kind==Kind.CloseTab?"confirm close tab":kind==Kind.Address?"confirm open link":"confirm close app";
            Check("Voice.ApprovesSpeech",Key(kind,exact,clear),clear,()=>Voice.ApprovesSpeech(kind,new Transcript(exact,clear)));
        }
    }

    // Deterministic 16 kHz mono PCM. Compare the bytes at the recognizer's read
    // boundary, not just the gate's reported onset or a guessed duration.
    static byte[] Tone(int hz,int frame,int amplitude) {
        byte[] block=new byte[640];
        for(int i=0;i<320;i++) {
            short sample=(short)(amplitude*Math.Sin(2*Math.PI*hz*(320*frame+i)/16000));
            block[i*2]=(byte)sample;block[i*2+1]=(byte)(sample>>8);
        }
        return block;
    }
    static bool Capture(int hz,int lead,int gap,int length) {
        var gate=new SoundGate();
        LiveSpeech live=null;
        byte[] silence=new byte[640];
        int opens=0, last=lead+length+gap+8+30;
        using(var input=new MemoryStream())
        using(var received=new MemoryStream())try {
            for(int i=0;i<last;i++) {
                int pos=i-lead;
                bool sound=pos>=0 && (pos<length || (pos>=length+gap && pos<length+gap+8));
                byte[] block=sound?Tone(hz,i,600*(1+i%3)):silence;
                // A long run of preceding digital zero retains the legacy 12
                // leading frames plus the 2 triggering frames.
                if(pos>=-12)input.Write(block,0,block.Length);
                if(pos==length)live.Hypothesis("scroll down","",true);
                gate.Feed(block,()=>{
                    opens++;
                    live=new LiveSpeech(new string[0],CancellationToken.None,scope:RecoveryScope.Command,native:s=>{
                        byte[] b=new byte[2048];int n;
                        while((n=s.Read(b,0,b.Length))>0)received.Write(b,0,n);
                        return null;
                    });return live;
                },live);
                if(gate.TooLong || gate.NoiseOnly || gate.Finished!=(i==last-1))return false;
            }
            if(opens!=1 || gate.SilenceMs!=600 || !live.Finish().Wait(5000))return false;
            return input.ToArray().SequenceEqual(received.ToArray());
        } finally {if(live!=null)live.Abort();}
    }
    static void CaptureTiming() {
        foreach(int frequency in new[]{120,173,222,279,350})
        foreach(int lead in new[]{0,1,5,12,24,31,53})
        foreach(int gap in new[]{0,1,5,11,12,15,21,24,25,28,29})
        foreach(int length in new[]{5,11,19})
            Check("SoundGate.Feed",Key("command",frequency,lead,gap,length),true,()=>Capture(frequency,lead,gap,length));
        foreach(int amplitude in new[]{15,35,70,110,139})
        for(int hz=95;hz<295;hz+=5) {
            Check("SoundGate.Feed",Key("ambient",hz,amplitude),true,()=>{
                var gate=new SoundGate();
                for(int i=0;i<31;i++)gate.Feed(Tone(hz,i,amplitude),()=>{throw new Exception("False onset");},null);
                return !gate.Speaking && !gate.Finished;
            });
        }
    }
}
