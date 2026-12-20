using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Batto {
    sealed partial class Launcher {
        readonly Button[] keyButtons = new Button[9];
        readonly KeyRegistry shortcuts;
        Shortcuts draftKeys = new Shortcuts();
        Button recorder;
        int recording;
        int Activation { get { return SelectedMode == ListenMode.Hold ? 2 : 8; } }

        void ConnectShortcuts() {
            foreach (int id in Shortcuts.Order) {
                var row = new DockPanel { Height = 32, Margin = new Thickness(5,0,5,0) };
                var button = keyButtons[id] = new Button {
                    MinWidth = 122, Padding = new Thickness(12,4,12,4),
                    FontWeight = FontWeights.Medium, ToolTip = "Change " + Shortcuts.Names[id]
                };
                AutomationProperties.SetAutomationId(button, "Key" + id);
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
                row.Children.Add(new TextBlock { Text = Shortcuts.Names[id], VerticalAlignment = VerticalAlignment.Center });
                Get<StackPanel>("KeyRows").Children.Add(row);
                button.Click += (s,e) => RecordKey(button,id);
            }
            Click("ActivationKey", () => RecordKey(Get<Button>("ActivationKey"),Activation));
            Click("ResetKeys", () => {
                CancelRecording();
                draftKeys = new Shortcuts();
                VoiceOptions();
                Status("Defaults selected. Save settings to apply.");
            });
            view.Deactivated += (s,e) => CancelRecording();
        }

        void UpdateKeyButtons() {
            Text("ActivationLabel", Activation == 2 ? "Hold to talk" : "Start or stop listening");
            foreach (int id in Shortcuts.Order) UpdateKey(keyButtons[id],id);
            UpdateKey(Get<Button>("ActivationKey"), Activation);
        }
        void UpdateKey(Button button, int id) {
            bool waiting = recorder == button;
            string label = waiting ? "Press keys…" : draftKeys[id].ToString();
            button.Content = label;
            button.Background = waiting ? (Brush)view.FindResource("Seal") : (Brush)view.FindResource("Inset");
            button.Foreground = waiting ? Brushes.White : (Brush)view.FindResource("Ink");
            button.BorderBrush = (Brush)view.FindResource("Line");
            AutomationProperties.SetName(button, Shortcuts.Names[id] + "   " + label);
        }

        void RecordKey(Button button, int id) {
            if (recorder == button) { CancelRecording(); return; }
            voice.Stop();
            recording = id;
            recorder = button;
            button.Focus();
            UpdateKeyButtons();
            Status("Press one key, or Ctrl, Alt or Shift plus a key. Esc cancels.");
        }
        void CancelRecording() {
            if (recording == 0) return;
            recorder = null;
            recording = 0;
            UpdateKeyButtons();
            Status(ShortcutStatus());
        }

        void Choose(BindingKey key) {
            string error;
            if (!draftKeys.Set(recording,key,out error)) { Status(error); return; }
            CancelRecording();
            VoiceOptions();
            Status(key.Mod == 0 ? key + " will be global and replace its usual action. Save to apply."
                                : key + " selected. Save settings to apply.");
        }

        // Only the focused WPF settings window records a shortcut. Windows sends
        // chords already registered by BATTO via WM_HOTKEY instead of PreviewKeyDown.
        void RecordPress(KeyEventArgs e) {
            e.Handled = true;
            if (e.IsRepeat) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { CancelRecording(); return; }
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift) return;
            Choose(new BindingKey(KeyInterop.VirtualKeyFromKey(key), (int)Keyboard.Modifiers));
        }

        void UpdateHints() {
            Prefs.Catalog.ShowKeys(Prefs.Keys);
            bool live=voice.ListeningNow;
            tray.Text = live ? "BATTO · Mic on" : shortcuts.Has(1) ? "BATTO · " + Prefs.Keys[1] : "BATTO";
            tray.ContextMenu.MenuItems[2].Visible=!live;
            tray.ContextMenu.MenuItems[3].Text=live ? "Stop listening" : "Stop";
            Text("Mode", live ? "Mic on" : Prefs.Auto ? "Auto on" : Prefs.Voice ? "Mic idle" : "Mic off");
            string label=!Prefs.Voice ? "Set up voice" : live ? "Stop listening" :
                Prefs.Mode==ListenMode.Hold ? "Hold to talk" : "Start listening";
            Text("TalkLabel",label);
            Get<Button>("Talk").ToolTip=label;
            AutomationProperties.SetName(Get<Button>("Talk"),label);
            Text("VoiceHint", live ? "Esc   ·   Stop listening" :
                Prefs.Voice && Prefs.Mode!=ListenMode.Hold && !shortcuts.Has(8) ? "Click Start listening" :
                shortcuts.Has(8) ? Prefs.Keys[8] + "   ·   Listen" :
                shortcuts.Has(2) ? "Hold  " + Prefs.Keys[2] : Prefs.Voice ? "Hold the mic button" : "Local speech  ·  Off");
        }

        string ShortcutStatus() {
            if (Prefs.ReadOnly) return "Settings unreadable. Voice is off. Your file is untouched.";
            foreach (int id in Shortcuts.Order) {
                if (!Prefs.Voice && (id == 2 || id == 3 || id == 8)) continue;
                if (id == 8 && Prefs.Mode == ListenMode.Hold) continue;
                if (!shortcuts.Has(id)) return Prefs.Keys[id] + " unavailable. Change " + Shortcuts.Names[id] + " in Shortcuts.";
            }
            return Prefs.Keys[1] + "    Open launcher";
        }
    }
}
