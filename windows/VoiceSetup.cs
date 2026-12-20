using System;
using System.IO;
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

        void ConnectVoiceSetup() {
            Text("NeedleStatus", Intent.Available ?
                "Windows Speech + Potion  ·  Recommended for local voice and control matching." :
                "Windows Speech  ·  Local commands work without the optional Potion model.");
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

        bool VoiceSettingsVisible {
            get { return active=="Settings" && Get<FrameworkElement>("VoicePanel").Visibility==Visibility.Visible; }
        }

        bool CanCheckModels {
            get { return VoiceSettingsVisible && micCheck!=null && micCheck.Result==MicrophoneCheck.State.Signal; }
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
            if(micCheck!=null) {
                Get<ListBox>("LocalModelsFound").ItemsSource=null;
                Visible("LocalModelsFound",false);
                Text("LocalModelStatus","Optional file check only. Test your mic first. No GGUF file is run.");
                RefreshVoiceSetup();
            }
        }

        void ResetVoiceSetup() {
            CancelMicCheck();
            RetireModelRead();
        }

        void RefreshVoiceSetup() {
            if(micCheck==null) return;
            string status;
            switch(micCheck.Result) {
                case MicrophoneCheck.State.Measuring: status="Mic on. Speak normally. This stops in 3 seconds."; break;
                case MicrophoneCheck.State.Signal: status="Input detected. Microphone off."; break;
                case MicrophoneCheck.State.Quiet: status="No clear input. Check your device and try again. Mic off."; break;
                case MicrophoneCheck.State.Unavailable: status="Microphone unavailable. Check Windows microphone access."; break;
                case MicrophoneCheck.State.Interrupted: status="Input interrupted. Microphone off. Try again."; break;
                case MicrophoneCheck.State.Cancelled: status="Test stopped. Microphone off."; break;
                default: status="A three-second level check. No recording is saved."; break;
            }
            Text("MicCheckStatus",status);
            Get<Button>("TestMicrophone").Content=micCheck.Running ? "Stop test" : "Test microphone";
            Get<ProgressBar>("MicLevel").Value=micCheck.Running ? micCheck.Level : 0;
            Visible("MicLevel",micCheck.Running);
            Get<Button>("FindLocalModels").IsEnabled=CanCheckModels && !checkingModel;
            var selected=Get<ListBox>("LocalModelsFound").SelectedItem as LocalModelRow;
            Visible("CheckModelFile",CanCheckModels && selected!=null && selected.CanVerify);
            Get<Button>("CheckModelFile").IsEnabled=CanCheckModels && !checkingModel;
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

        async Task ReadModel<T>(Func<T> read,Action<T> publish,string status) {
            if(!CanCheckModels || checkingModel) return;
            int token=++setupVersion;
            checkingModel=true;
            RefreshVoiceSetup();
            Text("LocalModelStatus",status);
            try {
                var result=await Task.Run(read);
                if(token==setupVersion && CanCheckModels) publish(result);
            } catch(System.Security.SecurityException) {
                if(token==setupVersion && CanCheckModels) Text("LocalModelStatus","Windows did not allow that local file read.");
            } finally {
                checkingModel=false;
                RefreshVoiceSetup();
            }
        }
    }
}
