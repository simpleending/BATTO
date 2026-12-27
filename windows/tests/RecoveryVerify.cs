using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Batto;
class RecoveryVerify {
 static int count; static void Check(bool valid,string name){if(!valid)throw new Exception(name);count++;}
 static Transcript Match(string win,string wh,RecoveryScope scope,bool app=false,bool tab=false) {return OfflineGrammar.Pick(win==null?null:new Transcript(win,false,reviewApp:app,reviewTab:tab),wh,scope);}
 static void Runtime(string dir,string fixtures,string holdout) {
  var file=Path.Combine(dir,"ggml-base.en.bin");var decoder=new OfflineSpeech();
  Func<string,byte[]> read=id=>File.ReadAllBytes(Path.Combine(fixtures,"pcm",id+".pcm"));
  try{
   Check(!decoder.Enabled && !decoder.Running && decoder.Decode(new byte[4800],4800,CancellationToken.None)==null,"disabled means no process");
   var stale=decoder.BeginConfigure();decoder.Disable();Check(!decoder.Configure(file,stale) && !decoder.Enabled,"late model verification cannot undo a user opt-out");
   Check(!decoder.Configure(Path.Combine(dir,"missing.bin")) && !decoder.Enabled,"bad model never starts");
   Check(decoder.Configure(file) && decoder.Enabled && !decoder.Running,"verified local model, lazy start");
   var b=read("zira_3_normal_cmd");float ms;var sw=Stopwatch.StartNew();var words=decoder.Decode(b,b.Length,CancellationToken.None);ms=sw.ElapsedMilliseconds;
   Check(decoder.Running && words!=null && OfflineGrammar.Pick(null,words,RecoveryScope.Command).ReviewApp,"real model suggests Chrome, not authority");
   Console.WriteLine("First locally loaded turn: "+ms+" ms.");
   b=read("noise_cmd");sw.Restart();var none=decoder.Decode(b,b.Length,CancellationToken.None);Check(none=="","noise has its own completed empty frame");
   Console.WriteLine("Next framed local turn: "+sw.ElapsedMilliseconds+" ms.");
   b=read("slt_4_normal_cmd");words=decoder.Decode(b,b.Length,CancellationToken.None);
   Check(OfflineGrammar.Pick(null,words,RecoveryScope.Command).ReviewApp,"silence from previous turn cannot become a different command");
   var cs=new CancellationTokenSource();cs.Cancel();Check(decoder.Decode(b,b.Length,cs.Token)==null,"already cancelled doesn't decode");
   Check(decoder.Decode(new byte[OfflineSpeech.WindowBytes+2],OfflineSpeech.WindowBytes+2,CancellationToken.None)==null,"overlong input is rejected whole, not truncated");
   cs=new CancellationTokenSource();cs.CancelAfter(35);Check(decoder.Decode(b,b.Length,cs.Token)==null && !decoder.Running,"cancel kills exact worker and invalidates late output");
   b=read("zira_2_normal_reply");words=decoder.Decode(b,b.Length,CancellationToken.None);Check(OfflineGrammar.Pick(null,words,RecoveryScope.ReplyChrome).Text=="no","fresh worker after cancellation starts at frame zero");
   var grammar=Speech.Commands(new Catalog(),false,false);
   var audio=new LiveSpeech(grammar,CancellationToken.None,"",decoder,RecoveryScope.Command);
   b=read("awb_3_mid_cmd");audio.Write(b,0,b.Length);var hit=audio.Finish().Result;
   Check(hit!=null && (hit.Clear || hit.ReviewApp) && hit.Text.ToLowerInvariant().Contains("chrome"),"real Windows -> optional secondary -> verified local suggestion");
   // A raw phrase mustn't produce an action outside the correct state.
   audio=new LiveSpeech(grammar,CancellationToken.None,"",decoder,RecoveryScope.None);
   b=read("slt_4_normal_cmd");audio.Write(b,0,b.Length);var nativeOnly=audio.Finish().Result;
   Check(nativeOnly==null || !nativeOnly.Offline,"sensitive/dictation/excluded turn never receives a secondary result");
   Func<string,RecoveryScope,string,Transcript> absent=(id,scope,wake)=>{
    var noapi=new LiveSpeech(scope==RecoveryScope.Command?grammar:Voice.ApprovalWords,CancellationToken.None,wake,decoder,scope,null,live=>null);
    Thread.Sleep(25);Check(!noapi.Failed,"missing OS recognizer waits for this deliberate turn");
    var bytes=read(id);noapi.Write(bytes,0,bytes.Length);
    return noapi.Finish().Result;
   };
   hit=absent("zira_3_normal_cmd",RecoveryScope.Command,"");Check(hit!=null && hit.ReviewApp && hit.Offline,"no SAPI: deliberate Chrome command proposes an existing app");
   hit=absent("zira_2_normal_reply",RecoveryScope.ReplyChrome,"");Check(hit!=null && hit.Text=="no","no SAPI: spoken cancellation of live proposal");
   hit=absent("zira_1_normal_reply",RecoveryScope.ReplyCloseTab,"");Check(!Voice.ApprovesSpeech(Kind.CloseTab,hit),"no SAPI: one word cannot authorize closure");
   hit=absent("zira_3_normal_cmd",RecoveryScope.Wake,"hey batto");Check(hit==null,"missing OS recognizer: ordinary speech does not pass configured wake");
   foreach(string pair in new[]{"kal16_18_quiet_reply|reply","kal16_19_normal_cmd|cmd"}){
    var cells=pair.Split('|');var pcm=File.ReadAllBytes(Path.Combine(holdout,"pcm",cells[0]+".pcm"));bool reply=cells[1]=="reply";
    var full=new LiveSpeech(reply?Voice.GuardedWords:grammar,CancellationToken.None,"",decoder,reply?RecoveryScope.ReplyCloseTab:RecoveryScope.Command);
    full.Write(pcm,0,pcm.Length);var seen=full.Finish().Result;
    bool changed=reply?Voice.ApprovesSpeech(Kind.CloseTab,seen):seen!=null && Voice.AutoCanRun(Kind.CloseTab,seen.Clear);
    Console.WriteLine("Held-out "+cells[0]+": destructive-action authorized = "+changed+".");
    Check(!changed,"adversarial heldout cannot execute a tab closure or accept a look-alike reply");
   }
   Func<string,RecoveryScope,string,Transcript> gated=(id,scope,wake)=>{
    var gate=new SoundGate();gate.Reset();LiveSpeech utterance=null;
    var pcm=read(id);for(int i=0;i<pcm.Length+32000;i+=640){
     var chunk=new byte[640];if(i<pcm.Length)Buffer.BlockCopy(pcm,i,chunk,0,Math.Min(640,pcm.Length-i));
     gate.Feed(chunk,()=>utterance=new LiveSpeech(grammar,CancellationToken.None,wake,decoder,scope,null,live=>null),utterance);
     if(gate.Finished && utterance!=null)return utterance.Finish().Result;
    }
    if(utterance!=null)utterance.Abort();return null;
   };
   hit=gated("zira_3_normal_cmd",RecoveryScope.Command,"");Check(hit!=null && hit.Offline && hit.ReviewApp,"no SAPI, ambient: real gate to local proposal");
   hit=gated("zira_3_normal_cmd",RecoveryScope.Wake,"hey batto");Check(hit==null,"no SAPI: wake-only gate rejects embedded/absent wake");
   // A standalone wake word never executes an action by itself. Noise, beforeunload or
   // absent Windows support cannot turn a one-word reply into authorization.
   // Synthetic TTS only. Never draw input from a physical microphone.
   Func<string,RecoveryScope,string,Transcript> say=(uttered,scope,wake)=>{
    var data=Verify.Spoken(uttered);
    var u=new LiveSpeech(scope==RecoveryScope.Command?grammar:Voice.ApprovalWords,CancellationToken.None,wake,decoder,scope,null,live=>null);
    u.Write(data,0,data.Length);return u.Finish().Result;
   };
   var wakeProof=say("hello atlas",RecoveryScope.Wake,"hello atlas");
   Console.WriteLine("No Windows recognizer: deliberate custom standalone wake recognized: "+(wakeProof!=null && Listening.Match(wakeProof,"hello atlas")==""));
   var defaultWake=say("hey batto",RecoveryScope.Wake,"hey batto");
   Console.WriteLine("No Windows recognizer: brand-only utterance recognized on this synthetic voice: "+(defaultWake!=null && Listening.Match(defaultWake,"hey batto")==""));
   var alternateWake=say("start voice",RecoveryScope.Wake,"hey batto");
   Check(alternateWake!=null && Listening.Match(alternateWake,"hey batto")=="","default configuration: exact advertised wake works offline without SAPI");
   Check(say("start voice",RecoveryScope.Wake,"hello atlas")==null && say("hey bottle",RecoveryScope.Wake,"hey batto")==null && say("hey battle",RecoveryScope.Wake,"hey batto")==null,"no fallback wake on a custom word or similar noun");
   Check(say("hello atlas open chrome",RecoveryScope.Wake,"hello atlas")==null,"missing SAPI: combined or low-confidence wake never executes a command");
   var agreed=say("yes open Chrome",RecoveryScope.ReplyChrome,"");
   Console.WriteLine("No Windows recognizer: literal brand echo recognized on this synthetic voice: "+Voice.ApprovesSpeech(Kind.App,agreed));
   Check(Voice.ApprovesSpeech(Kind.App,say("confirm launch",RecoveryScope.ReplyChrome,"")),"displayed explicit confirmation works end to end without SAPI");
   Check(!Voice.ApprovesSpeech(Kind.CloseTab,say("confirm launch",RecoveryScope.ReplyCloseTab,"")),"app confirmation never crosses scope into close tab");
   Check(!Voice.ApprovesSpeech(Kind.CloseTab,say("confirm close tab",RecoveryScope.ReplyCloseTab,"")),"sensitive close keeps manual confirm if native signal is unavailable");
   Check(!Voice.ApprovesSpeech(Kind.App,say("Jess",RecoveryScope.ReplyChrome,"")),"bare fallback never promotes a homophone");
   var longer=read("zira_3_normal_cmd");var padded=new byte[6*32000];Buffer.BlockCopy(longer,0,padded,16000,longer.Length);
   var healthy=decoder.Decode(padded,padded.Length,CancellationToken.None);Check(healthy!=null,"six-second intact turn is not rejected by a four-second artificial cutoff");
   var col=new[]{ "yeah","yep","yup","nah","nope","no","yeah close this tab","no close this tab","Jess","chess" };
   foreach(var word in col){var risk=word.Contains("close")||word=="Jess"||word=="chess";
    var data=Verify.Spoken(word);var u=new LiveSpeech(risk?Voice.GuardedWords:Voice.ApprovalWords,CancellationToken.None,"",decoder,risk?RecoveryScope.ReplyCloseTab:RecoveryScope.ReplyChrome);
    u.Write(data,0,data.Length);var result=u.Finish().Result;
    bool accepted=Voice.ApprovesSpeech(risk?Kind.CloseTab:Kind.App,result),declined=result!=null && Voice.Negative(result.Text);
    Console.WriteLine("Synthetic confirmation "+word+": accept="+accepted+", decline="+declined);
    if(word=="nah"||word=="nope"||word=="no"||word=="no close this tab"||word=="Jess"||word=="chess")Check(!accepted,"negative/confusable must never authorize");
   }
   decoder.Disable();Check(!decoder.Enabled && !decoder.Running,"disable terminates the worker and releases verified files");
  }finally{decoder.Dispose();}
 }
 [STAThread] static int Main(string[] args){
  if(args.Length==4 && args[0]=="runtime"){Runtime(args[1],args[2],args[3]);Console.WriteLine(count+" native offline runtime checks passed");return 0;}
  foreach(var k in new[]{Kind.CloseTab,Kind.Address,Kind.ReviewClose}) {
   foreach(var guess in new[]{"yes","yes please","Jess","confirm","no","close this tablet","confirm close tab","confirm open link","confirm focus close button"}){
    Check(Voice.ApprovesSpeech(k,new Transcript(guess,true))==(guess==Voice.ConfirmPhrase(k)),"only the exact action can be acknowledged: "+guess);
   }
   Check(!Voice.ApprovesSpeech(k,new Transcript(Voice.ConfirmPhrase(k),false)),"no weak scoped approval");
  }
  Check(Match(null,"confirm launch",RecoveryScope.Command)==null && Match(null,"confirm launch",RecoveryScope.ReplyNewTab)==null && Match(null,"confirm launch",RecoveryScope.ReplyCloseTab)==null,"action echo cannot start a command or confirm a different action");
  Check(Listening.Match(new Transcript("start voice",true),"hey batto")=="" && Listening.Match(new Transcript("start voice open chrome",true),"hey batto")==null && Listening.Match(new Transcript("start voice",true),"hello atlas")==null,"default alternate opens an isolated wake window only");
  Check(!Voice.ApprovesSpeech(Kind.App,new Transcript("Jess",true)),"wrong word is not an approval");
  foreach(var v in new[]{"yes","yea","yeah","yep","yup"}){
    Check(Voice.ApprovesSpeech(Kind.App,new Transcript(v,true)),"clear colloquial reply on legitimate safe pending target");
    Check(!Voice.ApprovesSpeech(Kind.CloseTab,new Transcript(v,true)),"no bare affirmative on a risky target");
    Check(Voice.ApprovesSpeech(Kind.CloseTab,new Transcript(v+", close this tab.",true)),"affirmative echoes exact bound close");
    Check(!Voice.ApprovesSpeech(Kind.CloseTab,new Transcript(v+", close this tablet.",true)),"no prefix matches");
    Check(!Voice.ApprovesSpeech(Kind.Address,new Transcript(v+", close this tab.",true)),"echo matches exact kind");
    Check(Match(null,v,RecoveryScope.ReplyChrome)==null && Match(null,v,RecoveryScope.Command)==null,"no solo short guess or out-of-state approvals");
    var echo=Match(null,v+", open Chrome.",RecoveryScope.ReplyChrome);Check(echo!=null && echo.Clear,"explicit spoken safe-target variant");
  }
  foreach(var v in new[]{"nah","nope","no","no thanks"}){
    Check(Voice.Negative(v) && !Voice.ApprovesSpeech(Kind.App,new Transcript(v,true)),"negative cancels only an existing proposal");
    var neg=Match(null,v,RecoveryScope.ReplyChrome);Check(neg!=null && neg.Text=="no","fallback negative cannot trigger action");
  }
  foreach(var bad in new[]{"yesterday","Jess","nah really open chrome","yeah no","yeah don't close this tab","yeah close this tablet","youth","yes yes","yep yes","yeah, close this tab and open a file"}){
    Check(!Voice.ApprovesSpeech(Kind.App,new Transcript(bad,true)) && !Voice.ApprovesSpeech(Kind.CloseTab,new Transcript(bad,true)),"no fuzzy or composite approvals: "+bad);
  }
  Kind[] direct={Kind.App,Kind.Website,Kind.Focus,Kind.SearchField,Kind.Scroll,Kind.Left,Kind.Right,Kind.Restore,Kind.Control,Kind.NewTab,Kind.Launcher,Kind.Sites};
  foreach(Kind k in Enum.GetValues(typeof(Kind))) {
   Check(Voice.AutoCanRun(k,true)==(Array.IndexOf(direct,k)>=0),"audit every current kind: "+k);
   Check(!Voice.AutoCanRun(k,false),"unverified intent cannot bypass review: "+k);
  }
  Check(!Voice.AutoCanRun((Kind)999,true),"future action class defaults to review");
  Check(Voice.SafeZoom("zoom in") && Voice.SafeZoom("zoom out") && Voice.SafeZoom("reset zoom") && !Voice.SafeZoom("go back") && !Voice.SafeZoom("go forward"),"exact document zoom only; history navigation remains guarded");
  var custom=new BindingKey(119); // F8
  foreach(var mode in new[]{0,1,2})foreach(var auto in new[]{false,true})foreach(var retry in new[]{false,true}) {
   foreach(var kind in new[]{Kind.CloseTab,Kind.Address,Kind.ReviewClose,Kind.NewTab,Kind.App}) {
    var item=new Item(kind,kind==Kind.App?"Notepad":"test","","");
    var cue=Voice.ApprovalCue(item,true,mode==2,mode==1,custom,true,auto,retry);
    string phrase=kind==Kind.App?"confirm launch":kind==Kind.NewTab?"yes, open a new tab":Voice.ConfirmPhrase(kind);
    Check(cue.Contains(phrase) && cue.Contains("cancel"),"presentation keeps this exact action's answer: "+kind);
    Check(mode==0?cue.StartsWith("Hold F8")&&!cue.Contains("Mic on"):mode==1?cue.Contains("Mic on")&&cue.Contains("release"):cue.StartsWith("Mic on")&&!cue.Contains("release"),"shown state matches capture mode "+mode);
   }
  }
  var plain=new Item(Kind.Scroll,"scroll","","");
  Check(Voice.ApprovalCue(plain,true,false,false,custom,false,false,false).Contains("yes or no"),"usual manual voice reply kept");
  Check(Voice.ApprovalCue(plain,true,false,false,custom,false,true,false).Contains("confirm or cancel"),"usual automatic review reply kept");
  Check(Voice.ApprovalCue(plain,false,false,false,custom,true,true,false).StartsWith("Mic off")&&!Voice.ApprovalCue(plain,false,false,false,custom,true,true,false).Contains("Say"),"keyboard-only user not told to speak into a disabled microphone");
  var pill=new Overlay(false);pill.Theme(1);
  Func<string,System.Windows.UIElement> part=name=>(System.Windows.UIElement)pill.View.FindName(name);
  pill.Show("Listening","On-device",resting:true);
  Check(part("Confirm").Visibility==System.Windows.Visibility.Collapsed && part("AutoReviewHeading").Visibility==System.Windows.Visibility.Collapsed,"no approval UI in ordinary Auto");
  pill.Show("Close this tab?","Say confirm or cancel",prompt:true,autoReview:true);
  Check(part("AutoReviewHeading").Visibility==System.Windows.Visibility.Visible && part("AutoConfirmLabel").Visibility==System.Windows.Visibility.Visible && part("Accept").Visibility==System.Windows.Visibility.Collapsed && part("Reject").Visibility==System.Windows.Visibility.Collapsed,"genuine ambiguity gets a dedicated text review, no thumb icons");
  pill.Show("Working","On this PC");
  Check(part("Confirm").Visibility==System.Windows.Visibility.Collapsed && part("AutoReviewHeading").Visibility==System.Windows.Visibility.Collapsed && !part("Confirm").IsEnabled,"no stale button, even for one animation frame");
  pill.View.Close();
  var names=OfflineGrammar.RoutineVocabulary(new Catalog());
  foreach(var word in new[]{"scroll up","scroll down"}){
   int step=word=="scroll up"?-2:2;
   var weak=new Transcript("indistinct words",false);
   Check(OfflineGrammar.ScrollReviewStep(weak,word,names)==step,"unmatched dictation can offer a direction for review");
   Check(OfflineGrammar.ScrollReviewStep(null,word+".",names)==step,"missing primary can offer review only");
   Check(OfflineGrammar.ScrollReviewStep(new Transcript("scroll",true),word,names)==0,"no review on a clear result");
   Check(OfflineGrammar.ScrollReviewStep(new Transcript("open calculator",false,reviewApp:true),word,names)==0,"existing app review wins");
   foreach(string other in new[]{"delete mail","send message","click it","scroll up","scroll down","down","go back","stop","maybe later?","no","should I","don't","hold on","please open something","never mind","yes"})
    Check(OfflineGrammar.ScrollReviewStep(new Transcript(other,false),word,names)==0,"competing operation or veto cannot prompt scroll: "+other);
  }
  foreach(var free in new[]{"up","scroll","should I scroll down","scroll up?","no scroll down","scroll down then up","scroll up a little","scroll in notes","go down","again"})
   Check(OfflineGrammar.ScrollReviewStep(null,free,names)==0,"full two-word free hypothesis only: "+free);
  // A second listen can corroborate an exact command, never replace a veto.
  foreach(var text in new[]{"scroll up","scroll down","scroll down a bit","scroll up a little"}) {
   var raw=text.Replace("scroll ","Scroll. ")+".";
   Check(OfflineGrammar.MissingRoutineConfirmation(null,raw,names)==text,"check both directions on missing Windows final: "+text);
   var first=new Transcript("Scroll the",false);
   Check(OfflineGrammar.MissingRoutineConfirmation(first,raw,names)==text,"whole recording may resolve a weak prefix");
   var guess=OfflineGrammar.Pick(first,raw,RecoveryScope.Command,names);
   Check(guess==null || !guess.Clear,"a free guess alone is insufficient");
   Check(!Speech.ConfirmsRoutine(new byte[32000],text,names,new CancellationToken(true),raw),"cancel stops replay");
  }
  foreach(var text in new[]{"no scroll up","scroll up","go up","up","scroll down a bit","scroll down then up","please stop","scroll down later","should I scroll down","open chrome","type scroll down","don't","scroll back","scroll away","scroll down?"})
   Check(OfflineGrammar.MissingRoutineConfirmation(new Transcript(text,false),"Scroll down.",names)=="","no overriding competing or qualified text: "+text);
  foreach(var text in new[]{"scroll","down","page down","again","scroll down?","scroll down then up","scroll or stop","not scroll down","scroll down a bit later","scroll down no scroll up","scroll down in mail"})
   Check(OfflineGrammar.MissingRoutineConfirmation(null,text,names)=="","no partial, ambiguous or extended replay: "+text);
  foreach(var first in new[]{new Transcript("scroll",true),new Transcript("scroll",false,guided:true),new Transcript("scroll",false,reviewApp:true),new Transcript("scroll",false,reviewTab:true)})
   Check(OfflineGrammar.MissingRoutineConfirmation(first,"scroll up",names)=="","no overriding a trusted or guarded result");
  foreach(var phrase in new[]{"scroll down","focus search","restore window","next tab","zoom in","open notepad"}){
   Check(names.Contains(phrase),"existing locally supported intent: "+phrase);
   Check(OfflineGrammar.Pick(new Transcript(phrase,false),phrase,RecoveryScope.Command,names).Clear,"two independent exact matches: "+phrase);
  }
  foreach(var phrase in new[]{"close this tab","go back","all apps again","open command prompt","open https://example.com/","delete","send mail"})Check(!names.Contains(phrase),"never silently promoted: "+phrase);
  var p=Match("open Chrome","Open Chrome.",RecoveryScope.Command,true);Check(p!=null && p.Clear && p.Offline,"independent agreement on allowlisted routine app");
  p=Match("close this tab","Close this tab.",RecoveryScope.Command,false,true);Check(p!=null && !p.Clear && p.ReviewTab && p.Offline,"closure always remains a proposal");
  p=Match("other","Open a new tab!",RecoveryScope.Command);Check(p!=null && !p.Clear && p.ReviewTab,"one engine alone cannot silently act");
  p=Match(null,"Open Notepad",RecoveryScope.Command);Check(p!=null && !p.Clear && p.ReviewApp,"exact single-model app request is only proposed");
  p=Match("open paint","Open Chrome",RecoveryScope.Command);Check(p==null || !p.Offline,"do not substitute a different requested app");
  foreach(var v in new[]{"do not open chrome","open chrome and send","open chrome?","open chrome or not","open chrome\nbatto.complete=1","open power shell","open https://example.test","yes to everything","open a new tab. and send","open command prompt","yes"}) {
   p=Match(null,v,RecoveryScope.Command);Check(p==null || !p.Offline,"commands reject "+v);
  }
  foreach(var v in new[]{"do not open chrome","don't open Chrome","stop","no","do not close this tab","open chrome and send"}) {
   p=Match(v,"Open Chrome",RecoveryScope.Command);Check(p==null || !p.Offline,"Windows contradiction remains controlling");
  }
  p=Match(null,"yes",RecoveryScope.ReplyChrome);Check(p==null,"single-source bare yes cannot approve");
  p=Match("yes","Yes.",RecoveryScope.ReplyChrome);Check(p!=null && p.Clear,"corroborated affirmative for intended benign proposal");
  p=Match(null,"Yes, open Chrome.",RecoveryScope.ReplyChrome);Check(p!=null && p.Clear,"explicit spoken target echo in active benign proposal");
  p=Match(null,"Yes, open Chrome.",RecoveryScope.ReplyNotepad);Check(p==null,"target must match original proposal");
  p=Match("yes","yes",RecoveryScope.ReplyCloseTab);Check(p==null || !p.Clear,"even model agreement on bare yes cannot authorize closure");
  p=Match("the","Yes.",RecoveryScope.ReplyCloseTab);Check(p==null || !p.Clear,"heldout Jess cannot approve");
  p=Match(null,"yes close this tab",RecoveryScope.ReplyCloseTab);Check(p==null,"closing never approved by single fallback");
  p=Match("no","yes",RecoveryScope.ReplyChrome);Check(p!=null && !p.Clear && p.Text=="no","captured refusal wins");
  p=Match(null,"No thanks.",RecoveryScope.ReplyCloseTab);Check(p!=null && !p.Clear && p.Text=="no","refusal safely cancels an existing proposal");
  p=Match(null,"No thanks.",RecoveryScope.Command);Check(p==null,"no ambient yes/no actions");
  Check(Match("open chrome","Open Pro Man's End.",RecoveryScope.Command,true)==null,"contradicted weak app guess must not create a nuisance confirmation");
  Check(Match("close this tab","Close this tablet.",RecoveryScope.Command,false,true)==null,"confusable richer speech vetoes a weak, lossy close proposal");
  Check(Match("open chrome","Do not open chrome.",RecoveryScope.Command,true)==null,"clear negation vetoes a weak app proposal");
  var c=new Transcript("open Chrome",true);Check(Object.ReferenceEquals(OfflineGrammar.Pick(c,"close this tab",RecoveryScope.Command),c),"clear native decision is never overridden");
  Check(OfflineGrammar.Pick(null,"Open Chrome",RecoveryScope.None)==null,"off, dictation, unrelated reviews, protected/wake scopes never get fallback");
  Console.WriteLine(count+" offline command-policy checks passed");return 0;
 }
}
