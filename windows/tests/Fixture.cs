// Opt-in harness, compiled separately. The launcher does not expose this protocol.
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Batto;

class Fixture {
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [STAThread] static int Main(string[] args) {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (s, e) => {
            try { await Check(int.Parse(args[0])); app.Shutdown(0); }
            catch (Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(1); }
        };
        return app.Run();
    }
    static async Task Check(int browserPid) {
        var hud = new Overlay();
        var catalog = new Catalog();
        var commands = Speech.Commands(catalog);
        using (var process = Process.GetProcessById(browserPid)) {
            if (process.ProcessName != "chrome" || !process.MainWindowTitle.StartsWith("BATTO sandbox | selected thread"))
                throw new Exception("Fixture title mismatch.");
            if (Win.GetForegroundWindow() != process.MainWindowHandle) {
                if (!SetForegroundWindow(process.MainWindowHandle)) throw new Exception("Fixture did not get foreground from Windows.");
                await Task.Delay(200);
            }
        }
        var owner = Owner.Current();
        if (owner == null || owner.Pid != browserPid || !owner.Browser) throw new Exception("Fixture must be foreground.");
        while (true) {
            string mode = await Task.Run(() => Console.ReadLine());
            if (mode == null || mode == "exit") break;
            if (!owner.Active) throw new Exception("Lost fixture.");
            byte[] audio = Verify.Spoken("focus composer");
            using (var t = new Target(owner)) {
                hud.Cancel = t.Dispose;
                hud.Show("Local speech test", "Synthesized audio  ·  Microphone off");
                var watch = Stopwatch.StartNew();
                bool pinned = await Task.Run(() => t.Pin());
                Console.WriteLine("pin {0} {1} {2} {3}", pinned, t.HasEditor, t.Valid, watch.ElapsedMilliseconds);
                if (await Task.Run(() => Console.ReadLine()) != "go") break;
                if (mode == "stop") t.Dispose();
                watch.Restart();
                var text = await Task.Run(() => Speech.Decode(audio, commands, t.Cancellation));
                var speech = watch.ElapsedMilliseconds;
                var item = text == null ? null : catalog.Exact(text.Text);
                var exact = item != null && text.Clear && item.Kind == Kind.Focus;
                bool focused = exact && pinned && await Task.Run(() => t.Focus());
                var elapsed = watch.ElapsedMilliseconds;
                Console.WriteLine("focus {0} {1} {2} {3} {4} {5}", focused, t.Valid, exact, speech, elapsed, owner.Active);
                if (await Task.Run(() => Console.ReadLine()) != "next") break;
            }
            hud.Hide();
        }
        hud.View.Close();
    }
}
