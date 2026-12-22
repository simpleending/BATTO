// Isolated production WPF construction, before its message pump. Synthetic preferences;
// no microphone, real user profile or foreground actions. Run beside the test app.
using System;using System.Reflection;using System.Threading;using System.Diagnostics;using System.IO;using System.Windows;using System.Windows.Controls;using System.Windows.Threading;using System.Runtime.InteropServices;
class StartupProbe {
 [DllImport("kernel32.dll")]static extern uint SetErrorMode(uint mode);
 const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 [STAThread] static int Main(string[] arg){
  if(arg.Length!=2 || Array.IndexOf(new[]{"off","hold","toggle","location","missing"},arg[1])<0)return 2;
  SetErrorMode(3);var root=AppDomain.CurrentDomain.BaseDirectory;var path=Path.GetFullPath(arg[0]);if(Path.GetDirectoryName(path)!=root.TrimEnd('\\'))return 3;
  string mode=arg[1];bool initiallyOn=mode!="off" && mode!="toggle";
  var asm=Assembly.LoadFrom(path);var pt=asm.GetType("Batto.Preferences",true);var lt=asm.GetType("Batto.Launcher",true);
  var profile=Path.Combine(root,"synthetic-unused-"+Guid.NewGuid().ToString("N")+".dat");
  var pref=Activator.CreateInstance(pt,F,null,new object[]{profile},null);
  var voiceFlag=pt.GetField("Voice",F);voiceFlag.SetValue(pref,initiallyOn);
  foreach(var n in new[]{"UsePotion","UseNeedle","History"})pt.GetField(n,F).SetValue(pref,false);
  var app=new Application(){ShutdownMode=ShutdownMode.OnExplicitShutdown};
  SynchronizationContext.SetSynchronizationContext(null);
  var l=Activator.CreateInstance(lt,F,null,new[]{pref},null);var w=(Window)lt.GetField("view",F).GetValue(l);app.MainWindow=w;
  w.ShowActivated=false;w.ShowInTaskbar=false;w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-32000;w.Top=-32000;
  var status=(TextBlock)w.FindName("OfflineVoiceStatus");var v=lt.GetField("voice",F).GetValue(l);
  var decoder=v.GetType().GetField("Offline",F).GetValue(v);Func<string,bool> state=key=>(bool)decoder.GetType().GetProperty(key,F).GetValue(decoder,null);
  Action<bool> apply=on=>{voiceFlag.SetValue(pref,on);lt.GetMethod("ApplyBundledSpeech",F).Invoke(l,null);};
  var clock=Stopwatch.StartNew();var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};int stage=0;
  t.Tick+=(s,e)=>{
   bool off=status.Text.StartsWith("Voice is off.",StringComparison.Ordinal)&&!state("Enabled")&&!state("Running");
   bool ready=status.Text.StartsWith("Ready to talk offline.",StringComparison.Ordinal)&&state("Ready");
   bool done=false;
   if(mode=="off")done=off;
   else if(mode=="hold")done=ready;
   else if(mode=="location")done=status.Text.Contains("internal drive")&&!state("Enabled")&&!state("Running");
   else if(mode=="missing")done=status.Text.Contains("extract the complete BATTO package")&&!state("Enabled")&&!state("Running");
   else if(mode=="toggle"){
    if(stage==0 && off){apply(true);apply(false);stage=1;return;}
    if(stage==1 && off && clock.ElapsedMilliseconds>700){apply(true);stage=2;return;}
    if(stage==2 && ready){apply(false);stage=3;return;}
    done=stage==3&&off;
   }
   if(!done && clock.ElapsedMilliseconds<45000)return;
   t.Stop();Console.WriteLine(mode+": "+status.Text+" | Enabled="+state("Enabled")+" Running="+state("Running")+" stage="+stage);
   w.Close();app.Shutdown(done?0:5);
  };t.Start();return app.Run(w);
 }
}
