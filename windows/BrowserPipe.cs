using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace Batto {
    // Optional child of browser/browse.cjs. The launcher initiates every request.
    // No listening socket, script input, URL or utterance crosses these pipes.
    sealed class BrowserPipe {
        static readonly object sync = new object();
        static Process browser;
        static StreamReader replies;
        static StreamWriter requests;
        static bool broken;
        internal static bool Connected {
            get {
                try { return browser != null && !browser.HasExited; }
                catch (InvalidOperationException) { return false; }
            }
        }
        static int serial;
        readonly int id = Interlocked.Increment(ref serial);
        string document;
        internal bool Editor { get; private set; }
        internal bool Search { get; private set; }

        internal static bool Configure(string[] args) {
            if (args.Length == 0) return true;
            int pid;
            if (args.Length != 2 || args[0] != "--workspace" || !int.TryParse(args[1], out pid) || pid<=0) return false;
            try {
                browser = Process.GetProcessById(pid);
                if ((browser.ProcessName != "chrome" && browser.ProcessName != "chrome-headless-shell") || browser.HasExited) return false;
                replies = new StreamReader(Console.OpenStandardInput());
                requests = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
                return true;
            } catch (Exception) { return false; }
        }
        internal static BrowserPipe For(int pid) {
            if (browser == null || browser.Id != pid) return null;
            return new BrowserPipe();
        }
        string Exchange(string verb, Func<bool> available,CommandTrace.Attempt trace=null) {
            lock (sync) {
                try {
                    if (broken || browser.HasExited || !available()) return "";
                    long deadline = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+650;
                    if(trace!=null)trace.Dispatch();
                    requests.WriteLine("{0} {1} {2}", id, verb, deadline);
                    var response = replies.ReadLineAsync();
                    if (response.Wait(850) && response.Result != null && response.Result.Length<=80)
                        return response.Result;
                } catch (Exception) { }
                broken = true;
                return "";
            }
        }
        internal bool Pin(Func<bool> available) {
            var match = Regex.Match(Exchange("pin",available), @"^(\d+\.\d+) ([01])([01])$");
            if (!match.Success) return false;
            document = match.Groups[1].Value;
            Editor = match.Groups[2].Value == "1";
            Search = match.Groups[3].Value == "1";
            return true;
        }
        internal bool Run(string verb, Func<bool> available,CommandTrace.Attempt trace=null) {
            return document != null && Exchange(verb, available,trace) == "ok";
        }
        internal bool Same(BrowserPipe other) {
            return other != null && document != null && document == other.document;
        }
    }
}
