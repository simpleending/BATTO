using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;

class Check {
    static int Main(string[] args) {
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
        return misses;
    }
}
