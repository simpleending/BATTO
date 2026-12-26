using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
namespace Batto {
static class RecognitionStageVerify {
 static int n;
 static void Check(bool b,string name){if(!b)throw new Exception(name);n++;Console.WriteLine("PASS "+name);}
 static string Describe(VoiceDiagnostics d,VoiceDiagnostics.NativeStage native,VoiceDiagnostics.FallbackStage local,VoiceDiagnostics.ReplayStage replay,VoiceDiagnostics.Outcome o=VoiceDiagnostics.Outcome.Unclear){
  d.Enable(false);d.Enable(true);var s=d.Begin();d.Report(s,o,false,native,local,replay);return d.Describe();
 }
 static void TraceActual(Transcript native,VoiceDiagnostics.NativeStage expected, bool enabled) {
  var diag=new VoiceDiagnostics();diag.Enable(enabled);
  var sample=diag.Begin();
  // This fake provider reads every byte and returns a supplied transcript; no
  // OS speech engine, mic, actual action or user profile is accessed.
  var stream=new LiveSpeech(new string[0],CancellationToken.None,scope:RecoveryScope.Command,native:s=>{
      var buf=new byte[640];while(s.Read(buf,0,buf.Length)!=0){}return native;
  });
  stream.Diagnostics=sample;
  stream.Write(new byte[6400],0,6400);var result=stream.Finish().Result;
  Check(Object.ReferenceEquals(result,native),"diagnostics preserves supplied final transcript identity");
  Check(stream.NativeObservation==expected && stream.FallbackObservation==VoiceDiagnostics.FallbackStage.NotAvailable &&
      stream.ReplayObservation==VoiceDiagnostics.ReplayStage.None,"actual fallback-free stream stage state");
  stream.Dispose();
 }
 static int Main(){
  var d=new VoiceDiagnostics();
  string x=Describe(d,VoiceDiagnostics.NativeStage.Weak,VoiceDiagnostics.FallbackStage.KnownRoutine,VoiceDiagnostics.ReplayStage.Rejected);
  Check(x.Contains("Windows: weak final.")&&x.Contains("Local: known routine words.")&&x.Contains("Named replay: not corroborated."),"weak Windows, known local, replay rejected");
  x=Describe(d,VoiceDiagnostics.NativeStage.Missing,VoiceDiagnostics.FallbackStage.OutsideWindow,VoiceDiagnostics.ReplayStage.None);
  Check(x.Contains("Windows: no final.")&&x.Contains("Local: no bounded audio window.")&&!x.Contains("Named replay:"),"missing native, bounded input failed");
  x=Describe(d,VoiceDiagnostics.NativeStage.Weak,VoiceDiagnostics.FallbackStage.Withheld,VoiceDiagnostics.ReplayStage.None);
  Check(x.Contains("Local: fallback not eligible."),"weak veto visible without inferring specific cause");
  x=Describe(d,VoiceDiagnostics.NativeStage.Clear,VoiceDiagnostics.FallbackStage.NotNeeded,VoiceDiagnostics.ReplayStage.None,VoiceDiagnostics.Outcome.Matched);
  Check(x.Contains("Recognized a clear phrase.")&&x.Contains("Windows: clear final.")&&x.Contains("Local: not needed."),"fast path matched without replay");
  x=Describe(d,VoiceDiagnostics.NativeStage.Missing,VoiceDiagnostics.FallbackStage.KnownRoutine,VoiceDiagnostics.ReplayStage.Confirmed,VoiceDiagnostics.Outcome.Matched);
  Check(x.Contains("Named replay: corroborated."),"corroboration visible");
  x=Describe(d,VoiceDiagnostics.NativeStage.Guided,VoiceDiagnostics.FallbackStage.Withheld,VoiceDiagnostics.ReplayStage.None);
  Check(x.Contains("Windows: guided candidate."),"guided distinction");
  x=Describe(d,VoiceDiagnostics.NativeStage.Review,VoiceDiagnostics.FallbackStage.OtherWords,VoiceDiagnostics.ReplayStage.NotEligible);
  Check(x.Contains("Windows: review candidate.")&&x.Contains("Local: other words.")&&x.Contains("Named replay: not eligible."),"weak review and non-exact words");
  x=Describe(d,VoiceDiagnostics.NativeStage.NotObserved,VoiceDiagnostics.FallbackStage.NotAvailable,VoiceDiagnostics.ReplayStage.None);
  Check(!x.Contains("Windows: no final.")&&x.Contains("Local: not available for this turn."),"unobserved stage not mislabeled missing");
  x=Describe(d,VoiceDiagnostics.NativeStage.Missing,VoiceDiagnostics.FallbackStage.NoFinal,VoiceDiagnostics.ReplayStage.None);
  Check(x.Contains("Local: no final."),"worker no response");
  x=Describe(d,VoiceDiagnostics.NativeStage.Missing,VoiceDiagnostics.FallbackStage.NoWords,VoiceDiagnostics.ReplayStage.None);
  Check(x.Contains("Local: no words."),"worker completed empty");
  d.Enable(false);Check(d.Describe()=="","disabled diagnostics empty");
  d.Enable(true);var old=d.Begin();var fresh=d.Begin();d.Report(old,VoiceDiagnostics.Outcome.Matched,false,VoiceDiagnostics.NativeStage.Clear,VoiceDiagnostics.FallbackStage.NotNeeded,VoiceDiagnostics.ReplayStage.Confirmed);
  Check(!d.Describe().Contains("corroborated"),"stale result inert");
  d.TurnBudgetEnded();Check(!d.Describe().Contains("corroborated"),"budget retirement reports no stale stages");
  d.Report(fresh,VoiceDiagnostics.Outcome.Matched,false,VoiceDiagnostics.NativeStage.Clear,VoiceDiagnostics.FallbackStage.NotNeeded,VoiceDiagnostics.ReplayStage.Confirmed);
  Check(!d.Describe().Contains("corroborated"),"late result after retirement inert");
  string noWords=d.Describe();d.Enable(false);d.Enable(true);Check(d.Describe()!=noWords,"enable cycle clears prior");
  var c=new Catalog();var v=OfflineGrammar.RoutineVocabulary(c);
  foreach(var q in new[]{"Open YouTube.","open Reddit","scroll down","focus search"})Check(OfflineGrammar.DiagnosticKnownRoutine(v,q),"known literal category");
  foreach(var q in new[]{"open YouTube?","do not open YouTube","scroll down no scroll up","other words","scroll done","the button says scroll down","\nscroll down"})Check(!OfflineGrammar.DiagnosticKnownRoutine(v,q),"unknown/ambiguous not known");
  // Enum labels are static; no transcript/target/device field in report or its parameters.
  Check(!Describe(d,VoiceDiagnostics.NativeStage.Missing,VoiceDiagnostics.FallbackStage.KnownRoutine,VoiceDiagnostics.ReplayStage.Rejected).ToLowerInvariant().Contains("youtube"),"no synthetic target name exposed");
  foreach(bool enabled in new[]{false,true}){
   TraceActual(null,VoiceDiagnostics.NativeStage.Missing,enabled);
   TraceActual(new Transcript("scroll down",true),VoiceDiagnostics.NativeStage.Clear,enabled);
   TraceActual(new Transcript("other words",false),VoiceDiagnostics.NativeStage.Weak,enabled);
   TraceActual(new Transcript("open notepad",false,reviewApp:true),VoiceDiagnostics.NativeStage.Review,enabled);
   TraceActual(new Transcript("guided words",false,guided:true),VoiceDiagnostics.NativeStage.Guided,enabled);
  }
  Console.WriteLine("Recognition stage diagnostic checks: "+n);return 0;
 }
}}
