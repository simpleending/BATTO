using System;

namespace Batto {
    interface ICapture : IDisposable {
        bool Start();
        bool Pump(bool closing = false);
        bool Finish(bool keep);
    }

    // The diagnostic implements this boundary with generated audio, no global
    // shortcuts and a private-desktop window. Only Launcher ships in the app.
    interface IVoiceHost {
        Preferences Prefs { get; }
        bool SessionEvents { get; }
        ICapture Recorder(Action<byte[],int> audio);
        IWindowScope Foreground();
        bool Down(int key);
        bool Register(int id, uint modifiers, uint key);
        void Unregister(int id);
        void Status(string text);
        void Settings(Item selected = null);
        void ShowResults(string input, bool spoken = false, bool sites = false);
        void Library(Kind kind, string draft = "");
        void OpenApp(Item item,string originalApp);
        Target TakeBrowser();
    }

    sealed partial class Launcher : IVoiceHost {
        public bool SessionEvents { get; private set; }
        Preferences IVoiceHost.Prefs { get { return Prefs; } }
        ICapture IVoiceHost.Recorder(Action<byte[],int> audio) { return new HoldRecorder(audio); }
        IWindowScope IVoiceHost.Foreground() { return Owner.Current(); }
        bool IVoiceHost.Down(int key) { return Win.GetAsyncKeyState(key) < 0; }
        bool IVoiceHost.Register(int id, uint modifiers, uint key) { return Win.RegisterHotKey(handle,id,modifiers,key); }
        void IVoiceHost.Unregister(int id) { Win.UnregisterHotKey(handle,id); }
    }
}
