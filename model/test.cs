using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;

class Check {
    [STAThread] static int Main(string[] args) {
        var model=Assembly.LoadFrom(args[0]).GetType("Batto.Needle",true);
        var suggest=model.GetMethod("Suggest",BindingFlags.NonPublic|BindingFlags.Static);
        var examples=new[] {
            new[]{"put the cursor in the reply field","focus composer"},
            new[]{"jump to the search field","focus search"},
            new[]{"take the page down for me","scroll down"},
            new[]{"go back up the page please","scroll up"},
            new[]{"can we scroll a bit higher","scroll up a little"},
            new[]{"scroll up or down",null}, new[]{"open password manager",null},
            new[]{"please do not scroll down",null}, new[]{"scroll down and send",null},
            new[]{"please send my message",null}, new[]{"what is the weather",null}
        };
        int misses=0;
        foreach(var test in examples) {
            var timer=Stopwatch.StartNew();
            var result=(string)suggest.Invoke(null,new object[]{test[0],CancellationToken.None});
            Console.WriteLine("{0} -> {1} ({2} ms)",test[0],result??"no suggestion",timer.ElapsedMilliseconds);
            if(result!=test[1]) misses++;
        }
        Console.WriteLine("{0}/{1} package checks passed",examples.Length-misses,examples.Length);
        var types=model.Assembly;
        var catalog=Activator.CreateInstance(types.GetType("Batto.Catalog",true),true);
        var rank=types.GetType("Batto.Intent",true).GetMethod("Suggest",BindingFlags.NonPublic|BindingFlags.Static);
        foreach(var test in new[] {
            new[]{"i need to do some math","Calculator"},
            new[]{"who won the world series",null},
            new[]{"do not open calculator",null}
        }) {
            var chosen=rank.Invoke(null,new object[]{test[0],catalog,null,CancellationToken.None});
            string title=chosen==null ? null : (string)chosen.GetType().GetProperty("Title").GetValue(chosen,null);
            Console.WriteLine("{0} -> {1}",test[0],title??"no suggestion");
            if(title!=test[1]) misses++;
        }
        Console.WriteLine("{0} total package misses",misses);
        return misses;
    }
}
