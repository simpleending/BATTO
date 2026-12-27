using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Batto {
    internal enum WritingState { Checking, Missing, Ready, Installing, Cancelled, Failed, Restart, Recheck, Unknown }

    internal static class ScreenWritingSetup {
        internal static WritingState Check() {
            try { return Speech.EnglishRecognizer()==null ? WritingState.Missing : WritingState.Ready; }
            catch(Exception) { return WritingState.Unknown; }
        }
        internal static bool CanDownload(WritingState state,bool selected,bool readOnly) {
            return selected && !readOnly && (state==WritingState.Missing ||
                state==WritingState.Cancelled || state==WritingState.Failed);
        }

        // Only the Settings button may request this fixed Windows feature.
        // Windows resolves its dependencies and source under local update policy.
        internal static WritingState Install(WritingState state,bool selected,bool readOnly,bool approved,
            Func<ProcessStartInfo,int> run,Func<WritingState> check) {
            if(!approved || !CanDownload(state,selected,readOnly))return state;
            try {
                int code=run(new ProcessStartInfo {
                    FileName=Path.Combine(Environment.SystemDirectory,"dism.exe"),
                    WorkingDirectory=Environment.SystemDirectory,
                    Arguments="/Online /Add-Capability /CapabilityName:Language.Speech~~~en-US~0.0.1.0 /Quiet /NoRestart",
                    UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden
                });
                if(code==3010)return WritingState.Restart;
                if(code==1223)return WritingState.Cancelled;
                if(code!=0)return WritingState.Failed;
                return check()==WritingState.Ready ? WritingState.Ready : WritingState.Recheck;
            }catch(Win32Exception error) {
                return error.NativeErrorCode==1223 ? WritingState.Cancelled : WritingState.Failed;
            }catch(Exception) { return WritingState.Failed; }
        }
    }

    sealed partial class Launcher {
        WritingState writingState;
        int writingCheck;
        async void CheckWriting() {
            if(speechSetupClosed)return;
            if(writingState==WritingState.Installing || writingState==WritingState.Restart) {
                ShowWritingStatus();return;
            }
            int ticket=++writingCheck;
            writingState=WritingState.Checking;
            ShowWritingStatus();
            var state=await Task.Run(()=>ScreenWritingSetup.Check());
            if(speechSetupClosed || ticket!=writingCheck)return;
            writingState=state;
            ShowWritingStatus();
        }
        void ShowWritingStatus() {
            bool selected=Get<CheckBox>("ScreenWriting").IsChecked==true;
            Get<CheckBox>("ScreenWriting").IsEnabled=!Prefs.ReadOnly && writingState!=WritingState.Installing;
            bool download=ScreenWritingSetup.CanDownload(writingState,selected,Prefs.ReadOnly);
            Visible("DownloadWritingSpeech",download);
            Visible("CheckWritingSpeech",selected && (writingState==WritingState.Unknown || writingState==WritingState.Recheck));
            string status;
            switch(writingState) {
            case WritingState.Installing:status="Windows is installing English speech recognition. This can take a few minutes.";break;
            case WritingState.Restart:status="Windows needs a restart to finish speech setup. Restart when convenient.";break;
            case WritingState.Checking:status="Checking for Windows English speech recognition…";break;
            case WritingState.Ready:status=Get<CheckBox>("EnableVoice").IsChecked==true ?
                "English speech is ready. Hold your talk shortcut and say “write on screen hello”. Esc clears the note." :
                "English speech is ready. Enable voice and save to dictate a note.";break;
            case WritingState.Missing:status="To write temporary notes by voice, download Windows English (US) speech recognition.";break;
            case WritingState.Cancelled:status="Download cancelled. You can try again whenever you’re ready.";break;
            case WritingState.Failed:status="Windows couldn’t install the speech pack. Check Windows Update or ask your administrator.";break;
            case WritingState.Recheck:status="Windows finished setup, but BATTO can’t detect English speech yet. Restart BATTO or check again.";break;
            default:status="Couldn’t check Windows speech. Check again or review Windows language settings.";break;
            }
            if(writingState!=WritingState.Installing && writingState!=WritingState.Restart) {
                if(Prefs.ReadOnly)status="Settings are read-only. Speech setup is unavailable.";
                else if(!selected)status="Screen writing is off. You can still use circles and arrows.";
                if(!Prefs.ReadOnly && selected!=Prefs.ScreenWriting)status+=" Save to apply.";
            }
            Text("ScreenWritingStatus",status);
        }
        async void DownloadWritingSpeech() {
            var state=writingState;
            if(speechSetupClosed || !ScreenWritingSetup.CanDownload(state,Get<CheckBox>("ScreenWriting").IsChecked==true,Prefs.ReadOnly))return;
            bool approved=Ask("Download English speech?",
                "Windows will download and install English (US) speech recognition and required language components on this PC. Administrator approval and a connection may be required. Windows won’t restart automatically.",
                "Download and install");
            bool selected=Get<CheckBox>("ScreenWriting").IsChecked==true;
            bool readOnly=Prefs.ReadOnly;
            if(!approved || speechSetupClosed || writingState!=state ||
                !ScreenWritingSetup.CanDownload(state,selected,readOnly))return;
            ++writingCheck;
            writingState=WritingState.Installing;
            ShowWritingStatus();
            var outcome=await Task.Run(()=>{
                var now=ScreenWritingSetup.Check();
                if(now!=WritingState.Missing)return now;
                return ScreenWritingSetup.Install(state,selected,readOnly,approved,request=>{
                    using(var process=Process.Start(request)) {
                        if(process==null)return -1;
                        process.WaitForExit();
                        return process.ExitCode;
                    }
                },ScreenWritingSetup.Check);
            });
            if(speechSetupClosed)return;
            writingState=outcome;
            ShowWritingStatus();
        }
    }
}
