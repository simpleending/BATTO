using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Batto {
    sealed partial class Launcher {
        readonly DispatcherTimer micCheckPulse = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(15) };
        MicrophoneCheck micCheck;
        int setupVersion;
        bool checkingModel;
        CancellationTokenSource modelTest;
        Task<bool> potionStartup;
        const string InspectHint="Optional file inspection. GGUF files cannot run in BATTO.";

        int speechSetupGeneration; bool speechSetupClosed;
        // The launcher constructor executes before Application.Run installs a WPF
        // SynchronizationContext. Always marshal completion to this window's own dispatcher.
        // Verifying or warming the packaged model never opens a microphone.
        void SpeechSetupResult<T>(Task<T> job,int generation,Action<T> complete){
            var ui=view.Dispatcher;
            job.ContinueWith(t=>{
                if(t.IsFaulted){var observed=t.Exception;}
                T value=t.Status==TaskStatus.RanToCompletion ? t.Result : default(T);
                if(ui.HasShutdownStarted || ui.HasShutdownFinished)return;
                try{ui.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{
                    if(!speechSetupClosed && generation==speechSetupGeneration)complete(value);
                }));}catch(InvalidOperationException){}
            },CancellationToken.None,TaskContinuationOptions.None,TaskScheduler.Default);
        }
        void ApplyBundledSpeech(){
            int generation=++speechSetupGeneration;
            var helper=voice.Offline;
            if(!Prefs.Voice || !Prefs.UseLocalSpeech || Prefs.ReadOnly || speechSetupClosed){
                helper.Disable();Text("OfflineVoiceStatus",Prefs.Voice ? "Offline fallback is off." :
                    "Voice is off. The local speech model is not loaded.");return;
            }
            if(helper.Enabled){WarmBundledSpeech(generation);return;}
            Text("OfflineVoiceStatus","Checking the local English model included with BATTO.");
            long ticket=helper.BeginConfigure();
            SpeechSetupResult(Task.Run(()=>helper.ConfigurePackage(OfflineSpeech.PackagedModel,ticket)),generation,result=>{
                if(result==PackageStatus.Ready){WarmBundledSpeech(generation);return;}
                Text("OfflineVoiceStatus",result==PackageStatus.UnsupportedLocation ?
                    "For offline speech, move BATTO to a normal folder on this PC's internal drive, not a linked folder. Windows Speech can still be used if installed." :
                    "For offline speech, extract the complete BATTO package including its original Speech folder. Windows Speech can still be used if installed.");
            });
        }

        void WarmBundledSpeech(int generation){
            if(!voice.Offline.Ready)Text("OfflineVoiceStatus","Preparing local speech on this PC. The microphone stays off until you start talking.");
            SpeechSetupResult(voice.Offline.Prepare(),generation,good=>
                Text("OfflineVoiceStatus",good?"Ready to talk offline. No microphone was opened by model setup.":
                    "Local speech could not start. Windows Speech can still be used if installed."));
        }

        void ConnectVoiceSetup() {
            var potion=Get<CheckBox>("UsePotion");
            var needle=Get<CheckBox>("UseNeedle");
            potion.Content=Intent.Available ? "Potion   ·   Match controls and apps" : "Potion   ·   Missing from this installation";
            needle.Content=Needle.Available ? "Needle   ·   Browser navigation" : "Needle   ·   Missing from this installation";
            view.ContentRendered+=PreparePotion;
            Click("GoToModels",()=>{
                Get<Button>("TestModels").Focus();
                Get<ScrollViewer>("VoicePanel").ScrollToEnd();
            });
            Click("TestModels",TestSelectedModels);
            foreach(var option in new[]{potion,needle})
                option.Click+=(s,e)=>Text("ModelTestStatus","Save settings to apply your selection.");
            Get<CheckBox>("UseOfflineVoice").Click+=(s,e)=>Text("OfflineVoiceStatus","Save settings to apply. No microphone is opened by this option.");
            ApplyBundledSpeech();
            var troubleshoot=Get<CheckBox>("ShowVoiceDiagnostics");
            troubleshoot.Click+=(s,e)=>{voice.Diagnostics.Enable(troubleshoot.IsChecked==true);RefreshVoiceSetup();};
            Click("ToggleCommandTrace",()=>{
                if(voice.Trace.Enabled)voice.Trace.Stop();else voice.Trace.Start();
                Text("TraceExportStatus","");
                RefreshCommandTrace();
            });
            Click("ClearCommandTrace",()=>{
                voice.Trace.Clear();
                Text("TraceExportStatus","In-memory rows cleared. Any previous exported file is unchanged.");
                RefreshCommandTrace();
            });
            Click("ExportCommandTrace",()=>{
                try {Text("TraceExportStatus","Saved locally: "+CommandTraceExport.Save(voice.Trace));}
                catch(Exception){Text("TraceExportStatus","Could not save on D:. Check that the local drive is available and writable.");}
                RefreshCommandTrace();
            });
            micCheck=new MicrophoneCheck(((IVoiceHost)this).Recorder);
            Click("TestMicrophone",()=>{
                if(micCheck.Running) { CancelMicCheck(); return; }
                voice.Stop();
                RetireModelRead();
                MicStep(micCheck.Start);
                if(micCheck.Running) micCheckPulse.Start();
            });
            Click("FindLocalModels",ChooseModelFolder);
            Click("CheckModelFile",VerifySelectedModelFile);
            Get<ListBox>("LocalModelsFound").SelectionChanged+=(s,e)=>RefreshVoiceSetup();
            micCheckPulse.Tick+=(s,e)=>MicStep(micCheck.Tick);
            RefreshVoiceSetup();
        }

        async void PreparePotion(object sender,EventArgs args) {
            view.ContentRendered-=PreparePotion;
            if(!Prefs.CanMatch) return;
            Intent.KeepReady(true);
            var option=Get<CheckBox>("UsePotion");
            option.Content="Potion   ·   Checking bundled model…";
            potionStartup=Task.Run(()=>Intent.Probe(CancellationToken.None));
            option.Content=await potionStartup ? "Potion   ·   Ready to match controls and apps" :
                "Potion   ·   Check failed. Extract the full ZIP and retry.";
        }

        bool VoiceSettingsVisible {
            get { return active=="Settings" && Get<FrameworkElement>("VoicePanel").Visibility==Visibility.Visible; }
        }

        bool CanCheckModels {
            get { return VoiceSettingsVisible && micCheck!=null && !micCheck.Running; }
        }

        void MicStep(Action change) {
            try { change(); }
            catch (IOException) {
                // If the driver could not release a buffer, retire this process rather than keep its device open.
                micCheckPulse.Stop();
                Application.Current.Shutdown(1);
                return;
            }
            if(!micCheck.Running) micCheckPulse.Stop();
            RefreshVoiceSetup();
        }

        bool CancelMicCheck() {
            if(micCheck==null || !micCheck.Running) return false;
            MicStep(micCheck.Cancel);
            return true;
        }

        void RetireModelRead() {
            setupVersion++;
            if(modelTest!=null) modelTest.Cancel();
            if(micCheck!=null) {
                Get<ListBox>("LocalModelsFound").ItemsSource=null;
                Visible("LocalModelsFound",false);
                Text("LocalModelStatus",InspectHint);
                Text("ModelTestStatus",Intent.Available || Needle.Available ?
                    "Test a sample without using the microphone." : "Extract the full Windows ZIP, including the Intent and Needle folders.");
                RefreshVoiceSetup();
            }
        }

        void ResetVoiceSetup() {
            CancelMicCheck();
            RetireModelRead();
        }

        void RefreshCommandTrace(){
            var capture=voice.Trace;
            Get<Button>("ToggleCommandTrace").Content=capture.Enabled?"Stop trace":"Start trace";
            Get<Button>("ClearCommandTrace").IsEnabled=capture.HasEvidence;
            Get<Button>("ExportCommandTrace").IsEnabled=capture.HasEvidence;
            Text("CommandTraceStatus",capture.Enabled ?
                "Trace on. Next commands will add stage receipts. Stop tracing before exporting if you want a completed batch." :
                "Trace off. Nothing new will be collected. Existing rows stay in memory until Clear or Quit.");
            Text("CommandTraceRows",capture.HasEvidence ? capture.Snapshot(8)+(capture.HasRows?"":"No onset reached a command yet.") : "No recent command receipts.");
        }

        void RefreshVoiceSetup() {
            if(micCheck==null) return;
            RefreshCommandTrace();
            string status;
            switch(micCheck.Result) {
                case MicrophoneCheck.State.Measuring: status="Mic on. Speak normally. This stops in 3 seconds."; break;
                case MicrophoneCheck.State.Signal: status="Input detected. Microphone off."; break;
                case MicrophoneCheck.State.NoFrames: status="The device opened, but no audio frames arrived. Check the selected Windows input. Mic off."; break;
                case MicrophoneCheck.State.Quiet: status="Input arrived, but too little was above the test level. Check input volume or mic distance. Mic off."; break;
                case MicrophoneCheck.State.Unavailable: status="Microphone unavailable. Check Windows microphone access."; break;
                case MicrophoneCheck.State.Interrupted: status="Input interrupted. Microphone off. Try again."; break;
                case MicrophoneCheck.State.Cancelled: status="Test stopped. Microphone off."; break;
                default: status="A three-second level check. No recording is saved."; break;
            }
            Visible("VoiceDiagnosticsStatus",voice.Diagnostics.Enabled);
            Text("VoiceDiagnosticsStatus",voice.Diagnostics.Enabled ?
                "Local voice troubleshooting. "+voice.Diagnostics.Describe()+
                " Nothing is saved. Turn troubleshooting off to clear." : "");
            Text("MicCheckStatus",status);
            Get<Button>("TestMicrophone").Content=micCheck.Running ? "Stop test" : "Test microphone";
            Get<ProgressBar>("MicLevel").Value=micCheck.Running ? micCheck.Level : 0;
            Visible("MicLevel",micCheck.Running);
            Get<Button>("FindLocalModels").IsEnabled=CanCheckModels && !checkingModel;
            Get<Button>("TestModels").IsEnabled=CanCheckModels && !checkingModel && (Intent.Available || Needle.Available);
            Get<CheckBox>("UsePotion").IsEnabled=!checkingModel && Intent.Available;
            Get<CheckBox>("UseNeedle").IsEnabled=!checkingModel && Needle.Available;
            var selected=Get<ListBox>("LocalModelsFound").SelectedItem as LocalModelRow;
            Visible("CheckModelFile",CanCheckModels && selected!=null && selected.CanVerify);
            Get<Button>("CheckModelFile").IsEnabled=CanCheckModels && !checkingModel;
        }

        async void TestSelectedModels() {
            if(!CanCheckModels || checkingModel) return;
            bool potion=Get<CheckBox>("UsePotion").IsChecked==true;
            bool needle=Get<CheckBox>("UseNeedle").IsChecked==true;
            if(!potion && !needle) {
                Text("ModelTestStatus","Select a model to test. Exact commands work with both off.");
                return;
            }
            using(var cancel=new CancellationTokenSource()) {
                modelTest=cancel;
                try {
                    await ReadModel(()=>{
                        var results=new System.Collections.Generic.List<string>();
                        if(potion) {
                            results.Add(Intent.Probe(cancel.Token) ? "Potion found Calculator" : "Potion failed the sample");
                        }
                        if(needle && !cancel.IsCancellationRequested) {
                            var sample=Needle.Suggest("put the cursor in the reply field",cancel.Token);
                            results.Add(sample=="focus composer" ? "Needle found the reply field" : "Needle failed the sample");
                        }
                        return String.Join("  ·  ",results);
                    },result=>Text("ModelTestStatus",result),"Loading and testing locally…","ModelTestStatus");
                } finally { modelTest=null; }
            }
        }

        sealed class FolderOwner : Forms.IWin32Window {
            public IntPtr Handle { get; private set; }
            internal FolderOwner(IntPtr owner) { Handle=owner; }
        }

        async void ChooseModelFolder() {
            if(!CanCheckModels || checkingModel) return;
            string path;
            using(var picker=new Forms.FolderBrowserDialog {
                Description="Choose one local folder of GGUF files. BATTO will not load or download a model.",
                ShowNewFolderButton=false
            }) {
                if(picker.ShowDialog(new FolderOwner(new WindowInteropHelper(view).Handle))!=Forms.DialogResult.OK) return;
                path=picker.SelectedPath;
            }
            await ReadModel(()=>LocalModels.Discover(path),found=>{
                Get<ListBox>("LocalModelsFound").ItemsSource=found.Rows;
                Visible("LocalModelsFound",found.Rows.Length!=0);
                Text("LocalModelStatus",found.Message);
                Get<ScrollViewer>("VoicePanel").ScrollToEnd();
            },"Reading supported file headers in this folder.");
        }

        async void VerifySelectedModelFile() {
            var row=Get<ListBox>("LocalModelsFound").SelectedItem as LocalModelRow;
            if(!CanCheckModels || checkingModel || row==null || !row.CanVerify) return;
            await ReadModel(()=>LocalModels.VerifyPinned(row),result=>{
                if(ReferenceEquals(row,Get<ListBox>("LocalModelsFound").SelectedItem))
                    Text("LocalModelStatus",result.Message);
                else
                    Text("LocalModelStatus","Select a model file to see its available checks.");
            },"Checking the selected file. No model will be started.");
        }

        async Task ReadModel<T>(Func<T> read,Action<T> publish,string status,string feedback="LocalModelStatus") {
            if(!CanCheckModels || checkingModel) return;
            int token=++setupVersion;
            checkingModel=true;
            RefreshVoiceSetup();
            Text(feedback,status);
            try {
                var result=await Task.Run(read);
                if(token==setupVersion && CanCheckModels) publish(result);
            } catch(System.Security.SecurityException) {
                if(token==setupVersion && CanCheckModels) Text(feedback,"Windows did not allow that local file read.");
            } finally {
                checkingModel=false;
                RefreshVoiceSetup();
            }
        }
    }
}
