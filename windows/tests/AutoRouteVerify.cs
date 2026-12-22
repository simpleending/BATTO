using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using Batto;
class AutoRouteVerify {
 static int bad,good;
 static void Check(bool b,string s){Console.WriteLine((b?"PASS ":"FAIL ")+s); if(b)good++;else bad++;}
 [STAThread] static int Main(){
 var catalog=new Catalog();var entries=OfflineGrammar.RoutineVocabulary(catalog);
 foreach(var pair in new[]{new[]{"open calculator","Open Calculator."},new[]{"open chrome","Open Google Chrome."},new[]{"open notepad","Open Notepad please."},new[]{"open notepad","Please open Notepad."},new[]{"launch notepad","Open Notepad."}}){
  var c=OfflineGrammar.Pick(new Transcript(pair[0],false,website:true),pair[1],RecoveryScope.Command,entries);Check(c!=null&&c.Clear&&catalog.Exact(c.Text)==catalog.Exact(pair[0]),"corroborated installed app through both engines: "+string.Join("/",pair));}
 foreach(var spoken in new[]{"do not open notepad","open calculator","open notepad and open chrome","open a new tab","open notepad?","notepad","open notepad instead","open notepad.exe"}){
 var a=OfflineGrammar.Pick(new Transcript("open notepad",false,website:true),spoken,RecoveryScope.Command,entries);Check(a==null||!a.Clear,"never upgrades dissimilar/unsafe: "+spoken);}
 foreach(var k in new[]{Kind.Address,Kind.CloseTab,Kind.ReviewClose}){
 Check(!Voice.ApprovesSpeech(k,new Transcript("yes",true))&&!Voice.ApprovesSpeech(k,new Transcript("confirm launch",true)),"guarded action stays guarded: "+k);}
 var item=catalog.Exact("open calculator");Check(item!=null&&OfflineGrammar.ForProposal(item)!=RecoveryScope.None,"offline model handles pending installed Calculator");
 if(item!=null){var sc=OfflineGrammar.ForProposal(item);foreach(var word in new[]{"yes","yeah","yep"}){var n=OfflineGrammar.Pick(new Transcript(word,false),word,sc);Check(n!=null&&Voice.ApprovesSpeech(Kind.App,n),"two agreeing decoders approve the bound app: "+word);}
 foreach(var word in new[]{"no","nah"}){var n=OfflineGrammar.Pick(null,word,sc);Check(n!=null&&Voice.Negative(n.Text),"offline refusal: "+word);}
 Check(Voice.ApprovesSpeech(Kind.App,new Transcript("confirm launch",true)),"clear native action echo on pending known app");}
 Check(!Voice.ApprovesSpeech(Kind.Address,new Transcript("confirm launch",true)),"app echo never approves arbitrary links");
 Check(Personal.Draft("we actually need more time")=="we actually need more time"&&Personal.Draft("it's actually fine")=="it's actually fine","ordinary dictation preserved");
 Check(Personal.Draft("Thursday actually Friday comma thanks full stop")=="Friday, thanks.","explicit same-kind correction preserved");
 var f=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-profile-"+Guid.NewGuid().ToString("N")+".dat");
 try{using(var ms=new MemoryStream()){using(var w=new BinaryWriter(ms,Encoding.UTF8,true)){w.Write("batto.windows.1");w.Write(true);w.Write(true);w.Write(false);w.Write(3);w.Write("Temporarily Missing Fixture App");w.Write("sounddesk");w.Write("Notepad");w.Write("calculator");w.Write("Settings");w.Write("myprefs");w.Write(1);w.Write("message");w.Write("fixture data");}File.WriteAllBytes(f,ProtectedData.Protect(ms.ToArray(),null,DataProtectionScope.CurrentUser));}
 var p=Preferences.Load(f);Check(p.Voice&&p.Auto&&!p.ReadOnly&&p.Snippets.ContainsKey("message")&&p.Catalog.Exact("open notepad").Alias==""&&p.Catalog.Items.Any(i=>i.Alias=="myprefs")&&p.Save(),"nickname collision cannot invalidate the whole fixture profile or disable Auto");}
 finally{if(File.Exists(f)){
 try{var round=Preferences.Load(f);var bytes=ProtectedData.Unprotect(File.ReadAllBytes(f),null,DataProtectionScope.CurrentUser);
 Check(round.Auto && !round.ReadOnly && round.Catalog.Exact("open sounddesk")==null && Encoding.UTF8.GetString(bytes).Contains("sounddesk"),"uninstalled-app nickname persists without becoming a routable command");
 }finally{File.Delete(f);}}}
 foreach(var pair in new[]{new[]{"open new YouTube tab",""},new[]{"open a new you tube tab",""},new[]{"open a new YouTube tab in Chrome","chrome"},new[]{"open YouTube in a new Chrome tab","chrome"}}){
 var i=catalog.Exact(pair[0]);var host=i==null?null:Launcher.Destination(catalog,i,"chrome");
 Check(i!=null&&i.Kind==Kind.Website&&i.Path=="https://www.youtube.com/"&&(i.Browser??"")==pair[1]&&catalog.CanOpen(i)&&host!=null&&Path.GetFileName(host.FileName).Equals("chrome.exe",StringComparison.OrdinalIgnoreCase)&&host.Arguments.Contains("https://www.youtube.com/"),"known YouTube site and native Chrome destination: "+pair[0]);}
 var commands=Speech.Commands(catalog);
 foreach(var phrase in new[]{"open new youtube tab","open a new youtube tab","open a new youtube tab in chrome"})Check(commands.Contains(phrase),"exact native utterance included: "+phrase);
 foreach(var alt in new[]{"open a new YouTube tab","Open new you tube tab please."}){var s=OfflineGrammar.Pick(new Transcript("open a new youtube tab",false,website:true),alt,RecoveryScope.Command,entries);Check(s!=null&&s.Clear&&catalog.Exact(s.Text).Kind==Kind.Website,"dual exact site: "+alt);}
 foreach(var alt in new[]{"open new github tab","do not open a new youtube tab","open a new youtube tab in Firefox","open a new youtube tab and open calculator"}){var s=OfflineGrammar.Pick(new Transcript("open a new youtube tab",false,website:true),alt,RecoveryScope.Command,entries);Check(s==null||!s.Clear,"site conflict never executes: "+alt);}
 foreach(var q in new[]{"open a new bogus tab","open a new youtube.com/odd tab","open a new file.exe tab"})Check(catalog.Exact(q)==null,"not a curated tab: "+q);
 foreach(var q in new[]{"yes","yeah","yep","close it"}) {var y=OfflineGrammar.Pick(new Transcript(q,false),q,RecoveryScope.ReplyBoundCloseTab);var single=OfflineGrammar.Pick(null,q,RecoveryScope.ReplyBoundCloseTab);
 Check(y!=null&&y.Clear&&Voice.BoundCloseWord(y.Text)&&(single==null||!single.Clear)&&!Voice.ApprovesSpeech(Kind.CloseTab,y),"accepted only on separately bound close: "+q);}
 foreach(var q in new[]{"no","nah","do not close it","close it and open settings","yes or no"}){var s=OfflineGrammar.Pick(new Transcript(q,false),"yes",RecoveryScope.ReplyBoundCloseTab);Check((s==null||!s.Clear)&&!Voice.BoundCloseWord(q),"denied for bound close: "+q);}
 foreach(var asr in new[]{"not now","not","never mind","hold on"})Check(Voice.Negative(asr)&&!Voice.ApprovesSpeech(Kind.App,new Transcript(asr,true)),"refusal never becomes permission: "+asr);
 foreach(var first in new[]{"open chrome","delete mail","please click a button","send email","close this tab","do not do it","run app","scroll down","not now","visit google","pay invoice","write more","switch desktop","open calculator or chrome"})
   Check(OfflineGrammar.MissingRoutineConfirmation(new Transcript(first,false),"open notepad",entries)=="","no acoustic recovery over a conflicting request: "+first);
 foreach(var other in new[]{"do not open chrome","close this tab","open a new made-up tab","open a link","delete mail","launch command prompt","notepad","yes"})
   Check(OfflineGrammar.MissingRoutineConfirmation(null,other,entries)=="","no second opinion for unrestricted or guarded phrase: "+other);
 Check(OfflineGrammar.MissingRoutineConfirmation(new Transcript("Other need to tap",false),"Open a new YouTube tab.",entries)!="","whole named destination may be independently checked, never acted on from one transcript");
 Check(OfflineGrammar.Pick(new Transcript("yes",false,website:true),"Yes.",RecoveryScope.ReplyLocalApp).Clear,"two agreeing engines for a pending benign app despite a broad eligibility marker");
 Check(!OfflineGrammar.Pick(new Transcript("yes",false,website:true),"Yes.",RecoveryScope.ReplyCloseTab).Clear,"unbound broad-marker yes cannot authorize a close");
 Console.WriteLine(good+" passed; "+bad+" failed");return bad==0?0:1;}
}