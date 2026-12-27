using Batto;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

internal static partial class FunctionEvaluations {
    delegate bool ReplaySourceCheck(int bytes,string expected,HashSet<string> vocabulary,string heard,out bool scroll);

    static void ReplaySources() {
        var source=BindDecision<ReplaySourceCheck>(typeof(Speech),"ReplaySource");
        Catalog catalog;
        using(var resource=typeof(Catalog).Assembly.GetManifestResourceStream("Navigation"))
        using(var reader=new StreamReader(resource))catalog=new Catalog(reader);
        var forms=new Dictionary<string,string[]>();
        foreach(string label in new[]{"atlas mail","forest papers","copper desk","alpine journals"}) {
            var app=new Item(Kind.App,label,"","");
            catalog.Items.Add(app);
            string[] phrases={"open "+label,"launch "+label,"start "+label};
            foreach(string phrase in phrases)catalog.Commands[phrase]=app;
            forms.Add(phrases[0],phrases);
        }
        foreach(string name in new[]{"amber atlas","maple reports"}) {
            catalog.Items.Add(new Item(Kind.Website,name,"github.com","","https://"+name.Split(' ')[0]+".example.org/"));
            forms.Add("open a new "+name+" tab",new[]{"open a new "+name+" tab","open new "+name+" tab"});
        }
        BindDecision<Action<Catalog>>(typeof(Catalog),"IndexNamedTabs")(catalog);
        foreach(string direction in new[]{"up","down"})
        foreach(string amount in new[]{""," a little"," a bit"}) {
            if(amount=="") {
                string page="scroll the page "+direction;
                forms.Add(page,new[]{page,"Scroll. The page, "+direction+"."});
            }
            string phrase="scroll "+direction+amount;
            forms.Add(phrase,new[]{phrase,"Scroll. "+direction+amount+"."});
        }
        var vocabulary=OfflineGrammar.RoutineVocabulary(catalog);
        var recordings=new[]{11998,11999,12000,12001,12002,31999,32000,255998,255999,256000,256001,256002}
            .ToDictionary(n=>n,n=>new byte[n]);
        foreach(var pair in forms) {
            string expected=pair.Key;
            var matches=pair.Value.Concat(new[]{expected.ToUpperInvariant()+"."}).ToArray();
            var other=forms.Keys.Where(name=>name!=expected);
            var refused=other.Concat(new string[]{null,"","  ","not "+expected,"do not "+expected,"never "+expected,
                expected+" instead",expected+" and stop",expected+" or cancel",expected+" later",
                "type "+expected,expected+"?","scroll","scroll down in notes","open absent","sprawl don't","Spilled the"});
            foreach(var recording in recordings)
            foreach(string recognized in matches.Concat(refused)) {
                int bytes=recording.Key;
                string input=Key(expected,recognized,bytes);
                bool whole=bytes>=12000 && bytes<=256000 && bytes%2==0;
                bool allowed=whole && matches.Contains(recognized);
                bool scroll;
                bool actual=source(bytes,expected,vocabulary,recognized,out scroll);
                Check("Speech.ReplaySource",input,allowed?"ok/"+expected.StartsWith("scroll ",StringComparison.Ordinal):"refuse",
                    ()=>actual?"ok/"+scroll:"refuse");
                // Never start a native recognizer in the direct suite. Exercise
                // the outer call only when its own precondition refused, plus
                // canceled matching turns. Positive audio lives in a separate run.
                if(!allowed && !actual)
                    Check("Speech.ConfirmsRoutine",Key(input,false),false,
                        ()=>Speech.ConfirmsRoutine(recording.Value,expected,vocabulary,CancellationToken.None,recognized));
                if(allowed)
                    Check("Speech.ConfirmsRoutine",Key(input,true),false,
                        ()=>Speech.ConfirmsRoutine(recording.Value,expected,vocabulary,new CancellationToken(true),recognized));
            }
        }
    }
}
