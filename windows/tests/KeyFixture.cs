// Built only in the explicit private-desktop diagnostic. No live key events,
// microphone, foreground activation, saved user settings or browser are needed.
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace Batto {
    sealed partial class Launcher {
        static void Require(bool ok, string label) {
            if (!ok) throw new Exception(label);
            Console.WriteLine("PASS "+label);
        }
        void Press(Key key) {
            var e=new KeyEventArgs(Keyboard.PrimaryDevice,HwndSource.FromHwnd(handle),Environment.TickCount,key);
            e.RoutedEvent=Keyboard.PreviewKeyDownEvent;
            view.RaiseEvent(e);
            if(!e.Handled)throw new Exception("Recorder did not handle "+key);
        }
        void Tap(string id) { Get<Button>(id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        internal static async Task CheckShortcuts(string path) {
            if(File.Exists(path)||Win.GetForegroundWindow()!=IntPtr.Zero)throw new Exception("Private desktop required");
            var app=new Launcher(new Preferences(path));
            try {
                app.view.Show();
                await Task.Delay(250);
                app.Settings();
                app.Get<CheckBox>("EnableVoice").IsChecked=true;
                app.Tap("ActivationKey");
                app.Press(Key.F8);
                Require(app.draftKeys[2].Code==0x77 && app.Prefs.Keys[2].Code=='B',"single key staged");
                app.Tap("ActivationKey");
                app.Press(Key.Escape);
                Require(app.recording==0 && app.draftKeys[2].Code==0x77,"Esc keeps prior choice");
                app.Tap("ActivationKey");
                app.Choose(new BindingKey('G',3));
                Require(app.recording==2 && app.draftKeys[2].Code==0x77,"three-key combination rejected");
                app.Choose(app.Prefs.Keys[1]);
                Require(app.recording==2,"duplicate rejected");
                app.Press(Key.Escape);
                app.Get<RadioButton>("WakeMode").IsChecked=true;
                app.Tap("ActivationKey");
                app.Choose(new BindingKey('G',2));
                Require(app.draftKeys[8].ToString()=="Ctrl + G","wake toggle staged");
                app.Tap("ShortcutsTab");
                app.keyButtons[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                app.Choose(new BindingKey(0x78,4));
                app.Tap("Save");
                var disk=Preferences.Load(path);
                Require(!disk.ReadOnly && disk.Keys[2].Code==0x77 && disk.Keys[8].Mod==2 && disk.Keys[3].Mod==4 &&
                    app.shortcuts.Has(2) && app.shortcuts.Has(3) && app.shortcuts.Has(8) && !app.voice.Active,
                    "registered on private desktop, persisted and microphone off");
                app.Settings();
                app.Tap("ShortcutsTab");
                app.keyButtons[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool handled=false;
                app.Hotkey(app.handle,0x312,new IntPtr(disk.Keys[2].Id),new IntPtr(0x77<<16),ref handled);
                Require(handled && !app.voice.Active && app.recording==0,"recording existing chord cannot launch voice");
                // Reserve F7 independently to reproduce a Windows registration conflict.
                Require(Win.RegisterHotKey(app.handle,6500,0x4000,0x76),"fixture reservation");
                try {
                    app.keyButtons[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    app.Press(Key.F7);
                    app.Tap("Save");
                    Require(app.active=="Settings" && app.Prefs.Keys[2].Code==0x77 &&
                        Preferences.Load(path).Keys[2].Code==0x77 && app.shortcuts.Has(2) &&
                        app.Get<TextBlock>("Status").Text.Contains("unavailable"),"Windows conflict retained F8");
                } finally {Win.UnregisterHotKey(app.handle,6500);}
                app.Tap("ResetKeys");
                app.Tap("Save");
                Require(!Preferences.Load(path).Keys.Custom && !app.voice.Active,"restore defaults");
                app.Library(Kind.Practice);
                foreach(var q in new[]{"scroll down","show the second one","no, the one under Alex","stop"})app.ReviewCommand(q);
                Require(app.practiceStep==4 && app.body.IsReadOnly,"offline practice is interactive and read-only");
                app.Library(Kind.Draft,"I really agree.");
                app.ReviewCommand("make it shorter");
                Require(app.body.Text=="I agree.","draft shortened in preview");
                app.ReviewCommand("undo that change");
                Require(app.body.Text=="I really agree." && !app.dirty,"draft undo restores text");
                app.Library(Kind.Profile);
                app.body.Text="chrome | word | russ | Rust";
                app.SaveText();
                Require(app.Prefs.Profile==app.body.Text && !app.dirty,"scoped word saved in private profile");
                app.Library(Kind.Draft,"Keep this.");
                Require(app.Get<Button>("InsertDraft").Visibility==Visibility.Collapsed,"unbound draft never inserts");
            } finally {
                app.dirty=false;app.view.Close();
                if(File.Exists(path))File.Delete(path);
            }
        }
    }
}
