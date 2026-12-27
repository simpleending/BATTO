using Batto;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

internal static partial class FunctionEvaluations {
    // Report the uncovered surface too. Enumerate declarations without invoking
    // live code, reading private state, or counting constructors and accessors.
    static void Inventory(string directory) {
        var methods=new List<string>();
        var tested=new HashSet<string>();
        var flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic;
        foreach(var type in typeof(Voice).Assembly.GetTypes()) {
            if(type.Namespace!="Batto" || type.IsInterface || type.FullName.Contains("<") ||
                type.IsDefined(typeof(CompilerGeneratedAttribute),false) || typeof(Delegate).IsAssignableFrom(type))continue;
            foreach(var m in type.GetMethods(flags)) {
                if(m.IsSpecialName || m.IsAbstract || m.Name.Contains("<") ||
                   m.IsDefined(typeof(CompilerGeneratedAttribute),false) || m.IsDefined(typeof(DllImportAttribute),false))continue;
                string name=type.FullName.Substring(6).Replace('+','.')+"."+m.Name;
                // Preserve the original keys for single declarations. A test
                // for an overload must name its ordered parameter types.
                string signature=name+"("+String.Join(",",m.GetParameters().Select(p=>p.ParameterType.Name))+")";
                if(Required.ContainsKey(signature)) {
                    if(Required.ContainsKey(name))throw new Exception("Mixed evaluation keys for "+name);
                    name=signature;
                }
                bool registered=Required.ContainsKey(name);
                if(registered && !tested.Add(name))throw new Exception("Disambiguate overloads for "+name);
                string disposition=registered?"registered":"outside suite";
                methods.Add(String.Join("\t",name,disposition,m.IsPrivate?"private":"visible",m.ToString()));
            }
        }
        if(tested.Count!=Required.Count)throw new Exception("Unknown evaluation target "+String.Join(", ",Required.Keys.Except(tested)));
        methods.Sort(StringComparer.Ordinal);
        Console.WriteLine("{0} of {1} Windows method declarations have direct evaluations in this suite.",tested.Count,methods.Count);
        if(directory!=null)File.WriteAllLines(Path.Combine(directory,"inventory.tsv"),
            new[]{"method\tcoverage\tvisibility\tsignature"}.Concat(methods));
    }

    static void Consent() {
        var allowed=new[]{Kind.App,Kind.Website,Kind.Focus,Kind.SearchField,Kind.Scroll,Kind.Left,Kind.Right,Kind.Restore,Kind.Control,Kind.NewTab,Kind.Launcher,Kind.Sites};
        foreach(Kind kind in Enum.GetValues(typeof(Kind))) {
            foreach(bool clear in Bits)
                Check("Voice.AutoCanRun",Key(kind,clear),clear && allowed.Contains(kind),()=>Voice.AutoCanRun(kind,clear));
            foreach(SuggestionScope scope in Enum.GetValues(typeof(SuggestionScope))) {
                bool accept=(scope==SuggestionScope.General && new[]{Kind.App,Kind.Website,Kind.Control}.Contains(kind)) ||
                    (scope==SuggestionScope.Named && (kind==Kind.App || kind==Kind.Website)) ||
                    (scope==SuggestionScope.App && kind==Kind.App) ||
                    (scope==SuggestionScope.Site && kind==Kind.Website) ||
                    (scope==SuggestionScope.Control && kind==Kind.Control);
                Check("Intent.Accepts",Key(scope,kind),accept,()=>Intent.Accepts(scope,kind));
            }
            // The website constructor loads the named icon embedded in the assembly.
            var item=new Item(kind,"Fixture",kind==Kind.Website?"github.com":"","");
            foreach(string phrase in new[]{"left","right","down","up","more","again","move left","move right","restore","move the window left",
                "snap window right","restore this window","move window right","window","scroll down","scroll up","scroll back","open notes",
                "focus search","focus composer","type hello","search","confirm","reply","open a new tab"})
            foreach(bool always in Bits) {
                bool window=kind==Kind.Left || kind==Kind.Right || kind==Kind.Restore;
                bool simple=kind==Kind.Scroll || kind==Kind.Focus || kind==Kind.SearchField;
                bool full=phrase=="move the window left" || phrase=="snap window right" || phrase=="restore this window" || phrase=="move window right";
                bool result=kind==Kind.App || kind==Kind.Website || kind==Kind.NewTab ||
                    (window && (!always || full)) || (simple && (!always || phrase.Contains(" ")));
                Check("Listening.MayAuto",Key(kind,phrase,always),result,()=>Listening.MayAuto(item,phrase,always));
            }
        }
    }
}
