using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

namespace Batto {
    sealed partial class Overlay {
        internal readonly Window View = Load("Overlay");
        internal bool Visible { get { return View.IsVisible && View.WindowState != WindowState.Minimized; } }
        internal Action Cancel { get; set; }
        internal Action Approve { get; set; }
        readonly Button confirm, stop;
        readonly TextBlock state, detail;
        static readonly BitmapFrame Crest = LoadCrest();
        static BitmapFrame LoadCrest() {
            // The default ICO frame is only 16px. Use the largest for scaled headers.
            using (var icon = Assembly.GetExecutingAssembly().GetManifestResourceStream("BattoIcon"))
                return new IconBitmapDecoder(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                    .Frames.OrderByDescending(frame => frame.PixelWidth).First();
        }
        internal static Window Load(string name) {
            using (var xml = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) {
                var window = (Window)XamlReader.Load(xml);
                window.Icon = Crest;
                ((Image)window.FindName("Crest")).Source = Crest;
                return window;
            }
        }
        internal Overlay() {
            state = (TextBlock)View.FindName("State");
            detail = (TextBlock)View.FindName("Detail");
            confirm = (Button)View.FindName("Confirm");
            confirm.Click += (s, e) => { if (Approve != null) Approve(); };
            stop = (Button)View.FindName("Stop");
            Theme(0);
            stop.Click += (s, e) => { if (Cancel != null) Cancel(); };
            Backdrop.Attach(View,9,32);
            var h = new WindowInteropHelper(View).EnsureHandle();
            Win.SetWindowLong(h, -20, Win.GetWindowLong(h, -20) | 0x08000000 | 0x80); // NOACTIVATE | TOOLWINDOW
            HwndSource.FromHwnd(h).AddHook(NoActivate);
            // Build the text and button templates once without showing the HUD.
            state.Text = "Listening for a command";
            detail.Text = "Release to finish";
            View.Measure(new Size(View.Width, View.Height));
            View.Arrange(new Rect(0, 0, View.Width, View.Height));
            View.UpdateLayout();
        }
        static IntPtr NoActivate(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) {
            if (msg == 0x21) { handled = true; return new IntPtr(3); } // WM_MOUSEACTIVATE: MA_NOACTIVATE
            return IntPtr.Zero;
        }
        internal void Show(string headline, string hint, bool prompt = false, bool receipt = false) {
            state.Text = headline;
            detail.Text = hint;
            string label = receipt ? "Dismiss" : prompt ? "Decline and stop" : "Stop listening";
            stop.ToolTip = label + " (Esc)";
            System.Windows.Automation.AutomationProperties.SetName(stop, label);
            ((UIElement)View.FindName("Dismiss")).Visibility = receipt ? Visibility.Visible : Visibility.Collapsed;
            ((UIElement)View.FindName("Reject")).Visibility = receipt ? Visibility.Collapsed : Visibility.Visible;
            confirm.Visibility = prompt ? Visibility.Visible : Visibility.Collapsed;
            if (View.IsVisible) return;
            var area = SystemParameters.WorkArea;
            View.Left = area.Left + (area.Width - View.Width) / 2;
            View.Top = area.Bottom - View.Height - 26;
            View.Show();
        }
        internal void Receipt(string message) {
            Show(message, "Microphone off", receipt: true);
        }
        internal void Hide() { View.Hide(); state.Text = detail.Text = ""; }
    }
}
