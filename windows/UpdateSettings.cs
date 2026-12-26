using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Batto {
    sealed partial class Launcher {
        StartupUpdates updater;
        CancellationTokenSource updateJob;
        bool closingUpdates;

        static bool ForwardToUpdate(StartupUpdates updates) {
            try {
                string exe=updates.LaunchPath();
                if(exe==null)return false;
                using(var child=Process.Start(new ProcessStartInfo(exe){
                    WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=true
                }))return child!=null;
            }catch(Exception){return false;}
        }
        void WireUpdates(StartupUpdates updates,bool onLaunch) {
            updater=updates;
            Text("UpdateVersion","BATTO for Windows  ·  "+StartupUpdates.Current);
            var automatic=Get<CheckBox>("AutomaticUpdates");
            automatic.IsChecked=updates.Automatic;
            Text("UpdateStatus",automatic.IsChecked==true ? "Automatic updates are on." : "Automatic updates are off.");
            Click("CheckUpdates",()=>CheckForUpdates(false));
            Click("ResetUpdates",()=>{
                if(!Ask("Use your original copy?","This turns off automatic updates. Open your original BATTO shortcut next time. Your settings stay on this PC.","Use original"))return;
                if(updateJob!=null)updateJob.Cancel();
                try{
                    updater.Reset();automatic.IsChecked=false;
                    Text("UpdateStatus","Open your original BATTO shortcut after quitting.");
                }catch(Exception){Text("UpdateStatus","Couldn’t reset updates. Start the original with --no-update.");}
            });
            automatic.Click+=(s,e)=>{
                bool enabled=automatic.IsChecked==true;
                if(enabled && !Ask("Get automatic updates?","BATTO will contact GitHub on launch. Stable releases are unsigned and can be over 190 MB. After verification the new app will run on your next launch.","Turn on")){
                    automatic.IsChecked=false;return;
                }
                try{
                    if(!enabled && updateJob!=null)updateJob.Cancel();
                    updater.SetAutomatic(enabled);
                    Text("UpdateStatus",enabled ? "Automatic updates are on." : "Automatic updates are off.");
                    if(enabled)CheckForUpdates(true);
                }catch(Exception){automatic.IsChecked=updater.Automatic;Text("UpdateStatus","Couldn’t save the update setting.");}
            };
            view.Closed+=(s,e)=>{closingUpdates=true;if(updateJob!=null)updateJob.Cancel();};
            bool first=true;
            view.ContentRendered+=(s,e)=>{
                if(!first)return;
                first=false;
                if(onLaunch && automatic.IsChecked==true)CheckForUpdates(true);
            };
        }
        async void CheckForUpdates(bool automatic) {
            if(updateJob!=null || closingUpdates)return;
            var button=Get<Button>("CheckUpdates");
            using(var job=updateJob=new CancellationTokenSource(TimeSpan.FromMinutes(10))){
                button.IsEnabled=false;
                try{
                    Text("UpdateStatus","Checking GitHub…");
                    var package=await Task.Run(()=>updater.Check(job.Token));
                    if(job.IsCancellationRequested || closingUpdates)return;
                    if(package==null){Text("UpdateStatus","You’re up to date.");return;}
                    string label="BATTO "+package.Version;
                    if(!automatic && !Ask("Get "+label+"?",String.Format("Download {0:0} MB from GitHub? This unsigned release will run the next time you start BATTO.",package.Zip.size/1048576.0),"Download")){
                        Text("UpdateStatus",label+" is available.");return;
                    }
                    Text("UpdateStatus","Downloading and verifying "+label+"…");
                    await Task.Run(()=>updater.Stage(package,job.Token));
                    if(!closingUpdates && !job.IsCancellationRequested)Text("UpdateStatus",label+" is ready. Quit and reopen BATTO.");
                }catch(Exception){
                    if(!closingUpdates && !job.IsCancellationRequested)Text("UpdateStatus","Couldn’t check or verify the update. Your current copy is unchanged.");
                }finally{
                    updateJob=null;
                    if(!closingUpdates)button.IsEnabled=true;
                }
            }
        }
    }
}
