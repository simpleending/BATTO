// Exercises production WPF constructor before the message pump, using synthetic preferences.
// No recording, foreground action or profile inspection. Run beside the extracted BATTO binary.
using System;using System.Reflection;using System.Threading;using System.Diagnostics;using System.IO;using System.Windows;using System.Windows.Controls;using System.Windows.Threading;using System.Runtime.InteropServices;
class StartupProbe {
 [DllImport("kernel32.dll")]static extern uint SetErrorMode(uint mode);
 const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 [STAThread] static int Main(string[] arg){
  if(arg.Length!=2 || (arg[1]!="off" && arg[1]!="hold"))return 2;
  SetErrorMode(3);var root=AppDomain.CurrentDomain.BaseDirectory;var path=Path.GetFullPath(arg[0]);if(Path.GetDirectoryName(path)!=root.TrimEnd('\\'))return 3;
  var asm=Assembly.LoadFrom(path);var pt=asm.GetType("Batto.Preferences",true);var lt=asm.GetType("Batto.Launcher",true);
  var profile=Path.Combine(root,"synthetic-unused-"+Guid.NewGuid().ToString("N")+".dat");
  var pref=Activator.CreateInstance(pt,F,null,new object[]{profile},null);
  pt.GetField("Voice",F).SetValue(pref,arg[1]=="hold");foreach(var n in new[]{"UsePotion","UseNeedle","History"})pt.GetField(n,F).SetValue(pref,false);
  var app=new Application(){ShutdownMode=ShutdownMode.OnExplicitShutdown};
  SynchronizationContext.SetSynchronizationContext(null);
  var l=Activator.CreateInstance(lt,F,null,new[]{pref},null);var w=(Window)lt.GetField("view",F).GetValue(l);app.MainWindow=w;
  w.ShowActivated=false;w.ShowInTaskbar=false;w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-32000;w.Top=-32000;
  var status=(TextBlock)w.FindName("OfflineVoiceStatus");var clock=Stopwatch.StartNew();var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(150)};
  t.Tick+=(s,e)=>{if(clock.ElapsedMilliseconds<1000)return;bool done=status.Text.StartsWith(arg[1]=="hold"?"Ready to talk offline.":"Ready. Uses local CPU",StringComparison.Ordinal);
   if(!done && clock.ElapsedMilliseconds<45000)return;t.Stop();Console.WriteLine(done?"Production launcher survived asynchronous verification on its UI thread: "+arg[1]:"Startup failed to reach expected readiness.");w.Close();app.Shutdown(done?0:5);};
  t.Start();return app.Run(w);
 }
}
