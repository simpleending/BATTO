using System;
using Batto;
using System.Linq;
// All OS resources are inert. Exercise the ACTUAL shipping catalog, recovery,
// exact target validation, and spoken-intent implementation, not a JS replica.
class CatalogIntegration {
 static int k;
 static void Check(bool ok,string test){if(!ok)throw new Exception(test);k++;}
 static int Main(){
  #if !BASELINE
  NavigationSemanticVerify.Run();
#endif
  var c=new Catalog();
  if(!c.Items.Any(i=>i.Kind==Kind.App&&i.Name=="Calculator"))c.Items.Add(new Item(Kind.App,"Calculator","Application","", "/unused/calculator"));
  if(c.BrowserApp("chrome")==null)c.Items.Add(new Item(Kind.App,"Chrome","Application","", "/unused/chrome"));
  if(!c.Items.Any(i=>i.Kind==Kind.NewTab&&i.Path=="chrome"))c.Items.Add(new Item(Kind.NewTab,"New Chrome tab","Browser","","chrome"));
  if(c.BrowserApp("firefox")==null)c.Items.Add(new Item(Kind.App,"Firefox","Application","", "/unused/firefox"));
  var v=OfflineGrammar.RoutineVocabulary(c);
  int yes=0;foreach(var s in new[]{"new tab YouTube","new YouTube tab","go to YouTube","could you take me to You Tube","create a fresh YouTube tab in Chrome"}){
   var row=c.Exact(s);bool valid=row!=null&&row.Kind==Kind.Website&&row.Path=="https://www.youtube.com/"&&c.CanOpen(row);if(valid)yes++;Console.WriteLine((valid?"matched: ":"abstained: ")+s);
  }
  Console.WriteLine(yes+"/5 selected the exact YouTube destination (catalog only, no launches)");
#if BASELINE
  return 0;
#else
  Check(yes==5,"all spoken variations reach HTTPS catalog");
  foreach(var utterance in new[]{"new tab YouTube","new YouTube tab","open a new YouTube tab","Would you mind opening YouTube in a new tab?","in Chrome, open a new YouTube tab"}) {
   var phrase=Listening.Match(new Transcript(utterance,true),"");
   var actual=Listening.ResolveFinal(c,phrase);
   Check(actual!=null&&actual.RequiresNewTab&&actual.Path=="https://www.youtube.com/","ambient exact tab: "+utterance);
   var plan=BrowserLaunchPlan.Resolve(c,actual,"chrome"); int count=0;
   plan.Dispatch(cmd=>{Check(cmd.NewTab && cmd.Url=="https://www.youtube.com/" && cmd.Browser=="chrome" &&
     !cmd.StartInfo.UseShellExecute && cmd.StartInfo.Arguments=="https://www.youtube.com/","actual Chrome launch plan: "+utterance);count++;});
   Check(count==1,"exactly one handoff");
  }
  var ordinary=Listening.ResolveFinal(c,Listening.Match(new Transcript("Would you mind opening YouTube?",true),""));
  Check(ordinary!=null&&!ordinary.RequiresNewTab,"polite modality survives ambient route");
  var fire=BrowserLaunchPlan.Resolve(c,c.Exact("new YouTube tab in Firefox"),"chrome");
  Check(fire!=null&&fire.NewTab&&fire.Browser=="firefox"&&fire.StartInfo.Arguments=="-new-tab https://www.youtube.com/","Firefox explicit tab; original Chrome not substituted");
  foreach(string phrase in new[]{"open youtube dot com in a new Firefox tab","go to youtube dot com in a new Firefox tab","open reddit dot com in a new Firefox tab"}){
    var d=BrowserLaunchPlan.Resolve(c,c.Exact(phrase),"chrome");
    Check(d!=null&&d.NewTab&&d.Browser=="firefox"&&d.StartInfo.Arguments.StartsWith("-new-tab https://",StringComparison.Ordinal),"curated spoken host retains Firefox disposition");
  }
  foreach(string s in new[]{"open https://example.org/manual in a new Firefox tab","open example dot org in a new Firefox tab"}){
    var address=Catalog.Address(s,true);
    Check(address!=null&&address.Kind==Kind.Address && address.RequiresNewTab&&address.Browser=="firefox"&&!Listening.MayAuto(address,s,true),"unlisted destination keeps review and tab metadata");
    var reviewed=BrowserLaunchPlan.Resolve(c,address,"chrome");Check(reviewed!=null&&reviewed.NewTab&&reviewed.Browser=="firefox"&&reviewed.StartInfo.Arguments.StartsWith("-new-tab https://example.org/",StringComparison.Ordinal),"reviewed HTTPS tab uses explicit Firefox method");
  }
  var same=BrowserLaunchPlan.Resolve(c,c.Exact("go to YouTube"),"chrome");
  Check(!same.NewTab&&same.Browser=="chrome","unspecified tab disposition retained");
  foreach(var s in new[]{"close tab","close this tab","close the current tab","close the active Chrome tab","please close my current tab in Chrome","could you close this tab?"})
   Check(c.SelectedTabToClose(s,"chrome")!=null,"bound selected-tab request: "+s);
  foreach(var s in new[]{"close all tabs","close the window","don't close this tab","should I close this tab?","close this tab in Firefox","close tab and open Chrome","close tab in Chrome in Firefox","close it"})
   Check(c.SelectedTabToClose(s,"chrome")==null,"excluded ambiguous/destructive close: "+s);
  Check(c.SelectedTabToClose("close tab","notepad")==null,"never close outside vetted browser");
  var preferredFire=c.BrowserApp("firefox");
  Check(BrowserLaunchPlan.Host(c,"",()=>preferredFire.Path)==preferredFire,"verified default instead of fixed browser order");
  Check(BrowserLaunchPlan.Host(c,"notepad",()=>preferredFire.Path)==preferredFire,"non-browser origin uses default");
  Check(BrowserLaunchPlan.Host(c,"chrome",()=>{throw new Exception("unexpected lookup");})==c.BrowserApp("chrome"),"explicit host wins");
  Check(BrowserLaunchPlan.Host(c,"",()=>null)==null &&
        BrowserLaunchPlan.Host(c,"",()=>@"X:\inert\unregistered\firefox.exe")==null,"absent or mismatched handler refuses");
  Check(RecognitionBudget.Within(4500,4500) && !RecognitionBudget.Within(4501,4500) &&
        !RecognitionBudget.Within(-1,4500),"late local advice cannot restart expired phase");
  int warm=RecognitionBudget.Command(true,false);
  Check(RecognitionBudget.MayDeliver(true,true,true,false,18000,warm),"slow warm CPU result stays eligible only with fresh target binding");
  Check(!RecognitionBudget.MayDeliver(false,true,true,false,1,warm),"prior turn completion dropped");
  Check(!RecognitionBudget.MayDeliver(true,false,true,false,1,warm),"expired target dropped");
  Check(!RecognitionBudget.MayDeliver(true,true,false,false,1,warm),"failed binding never authorizes");
  Check(!RecognitionBudget.MayDeliver(true,true,true,true,1,warm),"cancelled work cannot deliver");
  Check(!RecognitionBudget.MayDeliver(true,true,true,false,warm+1,warm),"out-of-budget result dropped");
  Check(!RecognitionBudget.MayDeliver(true,false,true,false,40000,RecognitionBudget.Command(false,false)),"cold wait is not a fresh target lease");
  foreach(var danger in new[]{"run a Windows command","open PowerShell and type a command","open YouTube in FictionalBrowser","open ftp://attacker.test","don't open Reddit","open tab or GitHub","close all windows"}){
   var a=c.Exact(danger);
   Check(a==null||BrowserLaunchPlan.Resolve(c,a,"chrome")==null,"not a validated browser plan");
  }
  Check(BrowserLaunchPlan.Resolve(c,new Item(Kind.Website,"Fake","www.youtube.com","","https://example.test/").InNewTab(),"chrome")==null,"forged site rejected before any start");
  Check(Listening.Match(new Transcript("open YouTube",false),"")==null,"uncorroborated dictation never auto-navigates");
  Check(Listening.Match(new Transcript("open YouTube",true),"hey batto")==null,"wake not bypassed");
  Check(RecognitionBudget.Command(true,false)>26000&&RecognitionBudget.Command(true,true)>8500 &&
    RecognitionBudget.Command(false,false)>RecognitionBudget.Cold+RecognitionBudget.Basic,"warm/cold timeouts cover chosen decoder");

  var hit=c.Exact("new GitHub tab in Chrome");Check(hit!=null && hit.Browser=="chrome" && hit.Path=="https://github.com/" && c.CanOpen(hit),"scoped GitHub site");
  if(c.BrowserApp("brave")==null)Check(c.Exact("new GitHub tab in Brave")==null,"absent browser never substituted");
  Check(c.Exact("open calculator in Chrome")==null,"wrong operation and target type");
  Check(c.Exact("new tab YouTube and visit GitHub")==null,"joined");
  Check(OfflineGrammar.CanTry(new Transcript("random noisy words",false,website:true),RecoveryScope.Command,v),"free-decoder not gated by address phrase lookup");
  var first=new Transcript("new tab youtube",false);
  var result=OfflineGrammar.Pick(first,"Could you open You Tube in a fresh tab?",RecoveryScope.Command,v);
  Check(result!=null && result.Clear && result.Offline && result.Text=="open a new youtube tab","cross recognizer semantic agreement");
  var action=SpokenIntents.Resolve(c,result);
  Check(action.Item!=null && action.Item.Path=="https://www.youtube.com/" && action.AllowAuto,"actual catalog + actual spoken intent for known routine");
  first=new Transcript("go to youtube",false,website:true);
  Check(OfflineGrammar.CanTry(first,RecoveryScope.Command,v),"address-tagged native can recover");
  result=OfflineGrammar.Pick(first,"take me to You Tube.",RecoveryScope.Command,v);
  Check(result!=null && result.Clear && result.Text=="open youtube","site without a specific tab");
  var ambient=Listening.ResolveFinal(c,Listening.Match(result,""));Check(ambient!=null&&ambient.Path=="https://www.youtube.com/" &&
  Listening.MayAuto(ambient,result.Text,true),"weak native final plus agreeing free words pass real ambient admission");
  Check(Listening.ResolveFinal(c,Listening.Match(new Transcript("go to YouTube",false,true),""))==null,"uncertain native address alone not executable");
  Check(OfflineGrammar.Pick(first,"take me to reddit",RecoveryScope.Command,v)==null,"contradictory final targets");
  Check(OfflineGrammar.Pick(first,"Don't go to Youtube.",RecoveryScope.Command,v)==null,"second engine negation veto");
  Check(OfflineGrammar.Pick(first,"new tab youtube",RecoveryScope.Command,v)==null,"do not collapse new and unspecified tab");
  first=new Transcript("new tab",false,reviewTab:true);
  result=OfflineGrammar.Pick(first,"new YouTube tab",RecoveryScope.Command,v);
  Check(result==null||!result.Clear,"incomplete OS phrase cannot authorize");
  Check(OfflineGrammar.MissingRoutineConfirmation(first,"new YouTube tab",v)=="open a new youtube tab","weak generic tab needs independent full replay");
  Check(OfflineGrammar.MissingRoutineConfirmation(new Transcript("open reddit",false),"go to YouTube",v)=="","no repair across conflicting targets");
  Check(OfflineGrammar.MissingRoutineConfirmation(null,"go to youtube",v)=="open youtube","no native -> independent replay needed");
  Check(OfflineGrammar.Pick(null,"go to youtube",RecoveryScope.Command,v)==null,"single recognizer still cannot auto run site");
  Check(OfflineGrammar.Pick(null,"go to youtube",RecoveryScope.ReplyCloseTab,v)==null,"new phrases cannot approve a close");
  Check(!OfflineGrammar.CanTry(new Transcript("don't open youtube",false),RecoveryScope.Command,v),"primary negation stops recovery");
  Check(c.SetAlias(c.Exact("open calculator"),"abacus"),"set fixture alias");
  Check(c.Exact("bring up abacus")!=null,"current alias accepted");
  Check(c.SetAlias(c.Exact("open calculator"),"sumtool"),"change alias");
  Check(c.Exact("bring up abacus")==null && c.Exact("bring up sumtool")!=null,"removed alias not kept in routing index");
  Console.WriteLine(k+" catalog/recovery/intent integration checks passed.");return 0;
#endif
 }
}
