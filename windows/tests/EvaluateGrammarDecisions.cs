using Batto;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

internal static partial class FunctionEvaluations {
    static void GrammarDecisions() {
        var type=typeof(OfflineGrammar);
        var clean=BindDecision<Func<string,string>>(type,"Clean");
        var command=BindDecision<Func<string,string>>(type,"Command");
        var positive=BindDecision<Func<string,bool>>(type,"Affirm");
        var negative=BindDecision<Func<string,bool>>(type,"Neg");
        var blocks=BindDecision<Func<string,bool>>(type,"Blocks");
        var compatible=BindDecision<Func<string,string,bool>>(type,"CompatibleScrollPrefix");
        var commandHead=BindDecision<Func<string,bool>>(type,"CommandHead");
        var app=BindDecision<Func<HashSet<string>,string,string>>(type,"LocalApp");
        var site=BindDecision<Func<HashSet<string>,string,string>>(type,"NamedSite");
        var pause=type.GetMethod("PausedControl",BindingFlags.Static|BindingFlags.NonPublic);
        var index=BindDecision<Action<Catalog>>(typeof(Catalog),"IndexNamedTabs");
        // Literal positive and negative replies stay separate from a quotation,
        // an arbitrary noun and an incompletely recognized second instruction.
        string[] accepts={"yes","yea","yeah","yep","yup","yes please","confirm","go ahead"};
        string[] refuses={"no","no thanks","nah","nope","cancel","stop","not","not now","hold on","never mind"};
        string[] heads=("open launch start close run send delete pay post submit install remove switch read "+
            "type write press click visit search show scroll move copy paste lock unlock go pause abort undo wrong confirm yes yeah yep").Split(' ');
        var commands=new Dictionary<string,string>{
            {"open chrome","open chrome"},{"open google chrome","open chrome"},{"open notepad","open notepad"},
            {"open new tab","open a new tab"},{"open a new tab","open a new tab"},
            {"close this tab","close this tab"},{"close the tab","close this tab"}};
        var phrases=new HashSet<string>(accepts.Concat(refuses).Concat(heads).Concat(commands.Keys));
        foreach(string noun in new[]{"file","window","button","internet","box","draft","page","control","panel","mail",
            "tab","editor","summary","document","manager","desk","calendar","message","story","archive","browser","note",
            "picture","photo","choice","option","field","audio","tool","map","song","spot","word","chat","site"})
        foreach(string lead in heads.Concat(accepts).Concat(refuses)) {
            phrases.Add(lead+" "+noun);
            if(heads.Contains(lead))phrases.Add(lead+noun);
        }
        foreach(string text in phrases) {
            string expected;commands.TryGetValue(text,out expected);
            Check("OfflineGrammar.Affirm",Key(text),accepts.Contains(text),()=>positive(text));
            Check("OfflineGrammar.Neg",Key(text),refuses.Contains(text),()=>negative(text));
            Check("OfflineGrammar.Command",Key(text),expected??"",()=>command(text));
            if(!text.Contains(" "))Check("OfflineGrammar.CommandHead",Key(text),heads.Contains(text),()=>commandHead(text));
            foreach(string raw in new[]{"  "+text.ToUpperInvariant().Replace(" ","  ")+"!  ",text+".",text+"\u0001",text+"\u00a0",text+new string(' ',97)}) {
                bool printable=raw.Length<=96 && raw.All(c=>c>=32 && c<=126);
                Check("OfflineGrammar.Clean",Key(raw),printable?text:"",()=>clean(raw));
            }
        }
        var controls=OfflineGrammar.RoutineVocabulary(GestureCatalog());
        foreach(string veto in new[]{"not","don't","dont","never","no","nah","nope","cancel","stop","and","or","instead"})
        foreach(string other in new[]{"scroll down","scroll up","type a message","open a new tab","repeat that","visit a site","show the grid","read a note"})
        foreach(string seam in new[]{" ",". ",", ",".","(",",","-","_","x",""}) {
            // With no separator the letters form a single token. The
            // independent action check must still reject that malformed phrase.
            bool word=seam==" " || seam.Trim()=="." || seam.Trim()==",";
            foreach(string text in new[]{veto+seam+other,other+seam+veto}) {
                Check("OfflineGrammar.Blocks",Key(text),word,()=>blocks(text));
                Check("OfflineGrammar.Pick",Key("boundary",text,text),false,()=>{
                    var result=OfflineGrammar.Pick(new Transcript(text,false),text,RecoveryScope.Command,controls);
                    return result!=null && (result.Clear || result.ReviewApp || result.ReviewTab);
                });
            }
        }
        string[] requests={"scroll up","scroll down","scroll up a little","scroll down a little","scroll up a bit","scroll down a bit"};
        foreach(string goal in requests) {
            foreach(string stem in new[]{"","scroll"}.Concat(requests).Concat(phrases.Where(p=>!p.Contains(" ") && p!="scroll").OrderBy(p=>p,StringComparer.Ordinal).Take(100))) {
                foreach(string tail in new[]{""," the"," that"," instead"," and"," a little more","?"," not now"}) {
                    string text=stem+tail;
                    bool ok=text=="" || ((stem==goal || stem=="scroll") && (tail=="" || tail==" the" || tail==" that"));
                    Check("OfflineGrammar.CompatibleScrollPrefix",Key(text,goal),ok,()=>compatible(text,goal));
                }
            }
        }
        // Each catalog has its own two-letter suffix, synthetic local app,
        // reserved example.org destination, movement words and focus field.
        // A foreign app, an absent website or a veto must never carry over.
        foreach(string family in new[]{"lunar","coral"})
        for(char x='a';x<='z';x++)
        for(char y='a';y<='t';y++){
            string suffix=family+x+y;
            string local="atlas "+suffix, web="journal "+suffix, focus="focus "+suffix;
            var catalog=new Catalog(new StringReader("2|scroll down\n-2|scroll up\n0|scroll more"));
            var item=new Item(Kind.App,local,"","");
            catalog.Items.Add(item);
            catalog.Items.Add(new Item(Kind.Website,web,"github.com","","https://"+suffix+".example.org/"));
            catalog.Commands[focus]=new Item(Kind.Focus,focus,"","");
            foreach(string verb in new[]{"open ","start ","launch "})catalog.Commands[verb+local]=item;
            index(catalog);
            var vocab=OfflineGrammar.RoutineVocabulary(catalog);
            string[] wanted={"open "+local,"start "+local,"launch "+local,"open new "+web+" tab","open a new "+web+" tab"};
            string[] movement={"focus reply",focus,"scroll down","scroll up"};
            Check("Catalog.IndexNamedTabs",suffix,true,()=>catalog.NamedTabs.Count()==2 &&
                catalog.NamedTabs.All(kv=>wanted.Skip(3).Contains(kv.Key) && kv.Value.Path=="https://"+suffix+".example.org/"));
            Check("OfflineGrammar.RoutineVocabulary",suffix,true,()=>wanted.Take(3).All(vocab.Contains) &&
                movement.All(vocab.Contains) && vocab.Contains("scroll more") &&
                !vocab.Contains("close this tab") && !vocab.Contains("open "+web));
            Check("OfflineGrammar.VerificationWords",suffix,true,()=>{
                var current=OfflineGrammar.VerificationWords(vocab);
                return current.Length==wanted.Length && new HashSet<string>(current).SetEquals(wanted);
            });
            Check("OfflineGrammar.ScrollVerificationWords",suffix,true,()=>{
                var current=OfflineGrammar.ScrollVerificationWords(vocab);
                return current.Length==movement.Length && new HashSet<string>(current).SetEquals(movement);
            });
            foreach(string phrase in wanted.Concat(new[]{"open "+web,"start "+web,"never open "+local,"open new "+local+" tab","open new "+web+" tab instead"})){
                Check("OfflineGrammar.LocalApp",Key(suffix,phrase),wanted.Take(3).Contains(phrase)?wanted[0]:"",()=>app(vocab,phrase));
                Check("OfflineGrammar.NamedSite",Key(suffix,phrase),wanted.Skip(3).Contains(phrase)?wanted[4]:"",()=>site(vocab,phrase));
            }
            foreach(string phrase in new[]{"Focus, "+suffix+".","focus "+suffix+"?","Focus. "+suffix,"scroll down,","scroll more",
                "scroll. UP.","never "+focus,"scroll up then "+focus,"open "+local,"focus "+suffix+" later"}) {
                string expected=phrase=="scroll. UP."?"scroll up":phrase.StartsWith("Focus")?focus:"";
                Check("OfflineGrammar.PausedControl",Key(suffix,phrase),expected,()=>(string)pause.Invoke(null,new object[]{vocab,phrase}));
            }
        }
    }
}
