// Standalone .NET Framework 4.x verifier of an already compiled BATTO binary.
// Only feed synthetic, consented fixtures. No microphone, router, profile or network calls.
using System;using System.IO;using System.Reflection;using System.Linq;using System.Linq.Expressions;using System.Threading;using System.Threading.Tasks;using System.Diagnostics;using System.Text.RegularExpressions;
class OfflineReplay {
 const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
 static object Call(Type t,object o,string n,params object[] a){return t.GetMethod(n,All).Invoke(o,a);}
 static object Make(Type t,params object[] a){return Activator.CreateInstance(t,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,a,null);}
 static object Prop(object o,string n){return o.GetType().GetProperty(n,All).GetValue(o,null);}
 static object Field(object o,string n){return o.GetType().GetField(n,All).GetValue(o);}
 [STAThread]static int Main(string[] args){
  if(args.Length!=4 || (args[3]!="hybrid" && args[3]!="absent" && args[3]!="smoke"))return 2;
  var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));Func<string,Type> T=n=>asm.GetType("Batto."+n,true);
  var offline=Make(T("OfflineSpeech"));try{
   string root=Path.GetDirectoryName(Path.GetFullPath(args[0]));
   var model=Path.Combine(root,"Speech","ggml-base.en.bin");
   // A fresh app host's application base, not the caller's working directory, selects the model.
   if(args[3]=="smoke"){
    var appModel=(string)T("OfflineSpeech").GetProperty("PackagedModel",All).GetValue(null,null);
    if(Path.GetFullPath(appModel)!=model)throw new Exception("Probe executable must be run from beside the freshly extracted app: "+appModel);
   }
   var cf=T("OfflineSpeech").GetMethod("Configure",All,null,new[]{typeof(string)},null);
   if(!(bool)cf.Invoke(offline,new object[]{model}))throw new Exception("Bundled file verification failed.");
   var clock=Stopwatch.StartNew();if(!(bool)Prop(Call(T("OfflineSpeech"),offline,"Prepare"),"Result"))throw new Exception("No worker ready");
   Console.WriteLine("Version "+asm.GetName().Version+"; AVX2="+Prop(offline,"Accelerated")+"; ready in "+clock.ElapsedMilliseconds+" ms");
   var cat=Make(T("Catalog")); var gram=(string[])Call(T("Speech"),null,"Commands",cat,false,false);
   var routines=Call(T("OfflineGrammar"),null,"RoutineVocabulary",cat);
   var replies=(string[])T("Voice").GetField("ApprovalWords",All).GetValue(null);var lt=T("LiveSpeech");
   var tr=T("Transcript");var absent=Expression.Lambda(typeof(Func<,>).MakeGenericType(lt,tr),Expression.Constant(null,tr),Expression.Parameter(lt,"live")).Compile();
   using(var w=new StreamWriter(new FileStream(args[2],FileMode.CreateNew))){
    w.WriteLine("file\tfinished\ttext\tclear\treview-app\treview-tab\toffline\tapproved-safe-reply\tms");
    foreach(var line in File.ReadAllLines(Path.Combine(args[1],"manifest.tsv")).Skip(1)){
     var parts=line.Split('\t');var id=parts[0];bool reply=parts[2]=="reply";
     if(args[3]=="smoke" && !new[]{"zira_3_normal_cmd","zira_2_normal_reply","noise_cmd","zira_5_normal_cmd"}.Contains(id))continue;
     var b=File.ReadAllBytes(Path.Combine(args[1],"pcm",id+".pcm"));var gate=Make(T("SoundGate"));T("SoundGate").GetField("AwaitingReply",All).SetValue(gate,reply);var room=Make(T("RoomTone"));
     object live=null,scope=Enum.Parse(T("RecoveryScope"),reply?"ReplyChrome":"Command");
     var begin=Expression.Lambda(typeof(Func<>).MakeGenericType(lt),Expression.Convert(Expression.Invoke(Expression.Constant((Func<object>)(()=>live=Make(lt,reply?replies:gram,CancellationToken.None,"",offline,scope,routines,args[3]=="hybrid"?null:absent)))),lt)).Compile();clock.Restart();
     for(int i=0;i<b.Length;i+=640){var block=new byte[640];Buffer.BlockCopy(b,i,block,0,Math.Min(640,b.Length-i));Call(T("RoomTone"),room,"Filter",block);Call(T("SoundGate"),gate,"Feed",block,begin,live);if((bool)Prop(gate,"Finished")||(bool)Prop(gate,"NoiseOnly")||(bool)Prop(gate,"TooLong"))break;}
     bool done=(bool)Prop(gate,"Finished");object hit=null;
     if(live!=null){if(done)hit=Prop(Call(lt,live,"Finish"),"Result");else{Call(lt,live,"Abort");((Task)Prop(live,"Completed")).Wait();}}
     bool accept=reply && (bool)Call(T("Voice"),null,"ApprovesSpeech",Enum.Parse(T("Kind"),"App"),hit);
     w.WriteLine(String.Join("\t",id,done,hit==null?"":Regex.Replace((string)Field(hit,"Text"),@"\s+"," "),hit!=null&&(bool)Field(hit,"Clear"),hit!=null&&(bool)Field(hit,"ReviewApp"),hit!=null&&(bool)Field(hit,"ReviewTab"),hit!=null&&(bool)Field(hit,"Offline"),accept,clock.ElapsedMilliseconds));w.Flush();
    }
   }
  }finally{((IDisposable)offline).Dispose();}return 0;
 }
}
