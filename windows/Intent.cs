using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using NativeUI;

namespace Batto {
    // Only the original window can supply candidates. No screenshots, field values or browser history.
    sealed partial class Target {
        internal List<Item> Controls() {
            if (page==null || !Valid) return new List<Item>();
            return page.Controls(owner.Browser ? page.Document : Page.Client.ElementFromHandle(owner.Hwnd));
        }

        internal bool FocusControl(Item item) {
            return FocusElement(item.Control,item);
        }
    }

    sealed partial class Page {
        internal List<Item> Controls(IUIAutomationElement root) {
            var list=new List<Item>();
            // Buttons, combo boxes, edits, links and menu items. Focus never invokes a control.
            var types=Is(Type,EditType);
            foreach(int id in new[]{50000,50003,50005,50011})
                types=Client.CreateOrCondition(types,Is(Type,id));
            foreach(var test in new[]{Is(Enabled,true),Is(Password,false),Is(Offscreen,false),Is(Focusable,true)})
                types=Client.CreateAndCondition(types,test);
            var hits=root.FindAllBuildCache(Descendants,types,queries.Value.Fields);
            if(hits.Length>256) return list;
            for(int i=0;i<hits.Length;i++) {
                var node=hits.GetElement(i);
                string label=(node.CachedName??"").Trim();
                if(!Intent.SafeLabel(label)) continue;
                list.Add(new Item(Kind.Control,"Focus "+label,label,"") {Control=node});
            }
            // Keep duplicate candidates so the scorer can abstain instead of choosing a near match.
            return list.Count<=80 ? list : new List<Item>();
        }
    }

    static class Intent {
        static readonly string Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Intent");
        static readonly string Runner=Path.Combine(Folder,"Batto.Intent.exe");
        static readonly string Pin=Needle.ReadPin("IntentPin");
        internal static bool Available {get{return Pin.Length==64 && File.Exists(Runner);}}
        static readonly Regex Protected=new Regex(@"\b(password|passcode|login|pin|otp|secret|account number|credit card|payment|pay|checkout|buy|purchase|order|send|submit|publish|delete|remove|erase|transfer|execute|install|uninstall|shutdown|confirm|close)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static bool SafeLabel(string s) {
            return Regex.IsMatch(s,@"\A[A-Za-z][A-Za-z0-9 '&_.()-]{1,39}\z") && !Protected.IsMatch(s);
        }
        internal static bool Eligible(string text) {
            return text!=null && Regex.IsMatch(text,@"\A[a-z][a-z0-9 ]{3,126}\z") &&
                !Protected.IsMatch(text) && !Regex.IsMatch(text,@"\b(no|yes|not|never|dont|don|cannot|without|stop|cancel|or|and|then|instead|actually|undo|type|paste|write on screen|i mean)\b");
        }

        static string Describe(Item item) {
            if(item.Kind==Kind.Control) return item.Hint;
            switch(item.Name) {
                case "Calculator": return "calculator arithmetic math";
                case "Notepad": return "notepad take notes";
                case "YouTube": return "youtube videos";
                case "Pull requests": return "pull requests code reviews";
                case "File Explorer": return "file explorer folders";
                default: return item.Name;
            }
        }

        // Startup exercises the same pinned helper with two fixed labels and no live window.
        internal static bool Probe(CancellationToken token) {
            var math=new Item(Kind.Control,"Calculator","calculator arithmetic math","");
            var notes=new Item(Kind.Control,"Notepad","notepad take notes","");
            return Available && Score("i need to do some math",new List<Item>{math,notes},token)==math;
        }

        internal static Item Suggest(string request,Catalog catalog,Target target,CancellationToken token) {
            if (!Eligible(request) || !Available || token.IsCancellationRequested) return null;
            try {
                var choices=target==null ? new List<Item>() : target.Controls();
                choices.AddRange(catalog.Items.Where(x=>x.Launchable));
                return Score(request,choices,token);
            } catch(Exception) {return null;}
        }
        static Item Score(string request,List<Item> choices,CancellationToken token) {
            try {
                if(choices.Count==0 || choices.Count>100 || token.IsCancellationRequested) return null;
                if(!LocalModels.AvailableAttributes(File.GetAttributes(Folder)) ||
                   !LocalModels.AvailableAttributes(File.GetAttributes(Runner))) return null;
                using(var exe=File.OpenRead(Runner))
                using(var process=new Process()) {
                    if(exe.Length>35000000 || !Needle.Verified(exe,Pin) || token.IsCancellationRequested)return null;
                    process.StartInfo=new ProcessStartInfo(Runner) {
                        WorkingDirectory=Folder,UseShellExecute=false,CreateNoWindow=true,
                        RedirectStandardInput=true,RedirectStandardOutput=true
                    };
                    if(!process.Start()) return null;
                    try {
                        process.StandardInput.WriteLine(request);
                        foreach(var item in choices) process.StandardInput.WriteLine(Describe(item));
                        process.StandardInput.Close();
                        for(int n=0;!process.WaitForExit(20);n++)
                            if(token.IsCancellationRequested || n>=75) return null;
                        if(process.ExitCode!=0 || token.IsCancellationRequested) return null;
                        var match=Regex.Match(process.StandardOutput.ReadToEnd().Trim(),@"\A(\d{1,2}) (\d{3,4})\z");
                        if(!match.Success)return null;
                        int id=int.Parse(match.Groups[1].Value);
                        if(id>=choices.Count)return null;
                        var chosen=choices[id];
                        // A high similarity alone cannot authorize a launch or click.
                        if(chosen.Kind==Kind.Control && int.Parse(match.Groups[2].Value)>=800 &&
                           (" "+request+" ").Contains(" "+Catalog.Clean(chosen.Hint)+" ")) chosen.DirectFocus=true;
                        return chosen;
                    } finally {if(!process.HasExited)process.Kill();}
                }
            } catch(Exception) {return null;}
        }
    }
}
