using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace Batto {
    // Navigation fallback for deliberate requests.
    static class Needle {
        const string Weights = "c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38";
        static readonly string DirectoryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Needle");
        static readonly string Runner = Path.Combine(DirectoryPath, "Batto.Needle.exe");
        static readonly string Model = Path.Combine(DirectoryPath, "needle3.cact");
        static readonly string Pin = ReadPin("EnginePin");
        internal static string ReadPin(string name) {
            using (var file = typeof(Needle).Assembly.GetManifestResourceStream(name)) {
                if (file == null || file.Length != 64) return "";
                using (var reader = new StreamReader(file)) return reader.ReadToEnd();
            }
        }
        internal static bool Available { get { return Pin.Length == 64 && File.Exists(Runner) && File.Exists(Model); } }

        internal static bool Eligible(string text) {
            return text.Length >= 6 && text.Length <= 128 && Regex.IsMatch(text,@"\A[a-z ]+\z") &&
                Regex.IsMatch(text,@"\b(scroll|page|cursor|search|composer|chat|reply|message|field|bar|box)\b") &&
                !Regex.IsMatch(text,@"\b(no|not|never|dont|don|cannot|without|stop|cancel|or|and|then|instead|actually|mean|yes|confirm|pay|password|send|submit|delete|buy|remove|execute|open|start|launch|type|enter|paste|click|run)\b");
        }

        internal static string Match(string text, string name) {
            if (!Eligible(text)) return null;
            bool up=Regex.IsMatch(text,@"\b(up|higher|upward|upwards)\b");
            bool down=Regex.IsMatch(text,@"\b(down|lower|downward|downwards)\b");
            bool reply=Regex.IsMatch(text,@"\b(message|composer|chat|reply)\b");
            bool search=Regex.IsMatch(text,@"\b(search|find)\b");
            if ((up?1:0)+(down?1:0)+(reply?1:0)+(search?1:0)!=1) return null;
            if (reply && name=="reply_box") return "focus composer";
            if (search && name=="search_field") return "focus search";
            if ((up && name=="scroll_up") || (down && name=="scroll_down")) {
                bool small=Regex.IsMatch(text,@"\b(a bit|little|slightly|tiny|small|tad)\b");
                return (up ? "scroll up" : "scroll down") + (small ? " a little" : "");
            }
            return null;
        }

        internal static bool Verified(FileStream file,string expected) {
            using (var sha=new SHA256Cng())
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").Equals(expected,StringComparison.OrdinalIgnoreCase);
        }

        internal static string Suggest(string text, CancellationToken cancel) {
            if (!Available || !Eligible(text) || cancel.IsCancellationRequested) return null;
            try {
                foreach(var path in new[]{DirectoryPath,Runner,Model})
                    if(!LocalModels.AvailableAttributes(File.GetAttributes(path))) return null;
                using(var exe=File.OpenRead(Runner))
                using(var model=File.OpenRead(Model))
                using(var child=new Process()) {
                    if (model.Length!=35335380 || exe.Length>8000000 || !Verified(exe,Pin) ||
                        !Verified(model,Weights) || cancel.IsCancellationRequested) return null;
                    child.StartInfo=new ProcessStartInfo(Runner) {
                        WorkingDirectory=DirectoryPath, UseShellExecute=false, CreateNoWindow=true,
                        RedirectStandardInput=true, RedirectStandardOutput=true
                    };
                    if(!child.Start()) return null;
                    try {
                        child.StandardInput.WriteLine(text);
                        child.StandardInput.Close();
                        var output=child.StandardOutput.ReadToEndAsync();
                        var timer=Stopwatch.StartNew();
                        while(!child.WaitForExit(25)) if(cancel.IsCancellationRequested || timer.ElapsedMilliseconds>2500) return null;
                        if(child.ExitCode!=0 || cancel.IsCancellationRequested || !output.Wait(250)) return null;
                        string json=output.Result;
                        if(json.Length>4096 || !json.StartsWith("{\"type\":\"call\",\"success\":true,") ||
                           !json.Contains("\"negation\":false") || !json.Contains("\"suppressed_calls\":[]")) return null;
                        var call=Regex.Match(json,"\"function_calls\":\\[\\{\"name\":\"([a-z_]+)\",\"arguments\":\\{\\}\\}\\]");
                        return call.Success ? Match(text,call.Groups[1].Value) : null;
                    } finally { if(!child.HasExited) child.Kill(); }
                }
            } catch(Exception) { return null; }
        }
    }
}
