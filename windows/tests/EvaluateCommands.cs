using Batto;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

internal static partial class FunctionEvaluations {
    static Catalog GestureCatalog() {
        using(var stream=typeof(Catalog).Assembly.GetManifestResourceStream("Navigation"))
        using(var reader=new StreamReader(stream)) {
            var catalog=new Catalog(reader);
            foreach(int step in new[]{-2,-1,1,2}) {
                string name="scroll "+(step<0?"up":"down")+(Math.Abs(step)==1?" a little":"");
                catalog.Items.Add(new Item(Kind.Scroll,name,"Scroll",""){Step=step});
            }
            return catalog;
        }
    }
    static void FinalRequests() {
        var catalog=GestureCatalog();
        foreach(int sign in Directions)
        foreach(string pattern in new[]{"scroll D","scroll the page D","go D","move D","page D","one page D","scroll D a page","scroll D more",
            "scroll D again","D a bit","D a little","slightly D","scroll D a little","scroll D a bit","scroll D a little bit","scroll D slightly",
            "scroll the page D a bit","scroll the page D a little","go D a little","just a little D","scroll a little D","scroll a bit D"})
        foreach(string prefix in new[]{"","please ","could you ","can you please ","could you please ","would you "})
        foreach(string ending in new[]{"","!","?","."})
        foreach(bool caps in Bits) {
            string body=pattern.Replace("D",sign<0?"up":"down");
            int step=sign*(body.Contains("bit") || body.Contains("little") || body.Contains("slightly")?1:2);
            string clean=prefix+body+ending;
            string raw=caps?"  "+clean.ToUpperInvariant().Replace(" ","  ")+" ":clean;
            bool bare=ending=="?" && !prefix.Contains("you");
            bool page=pattern=="page D" || pattern=="one page D" || pattern=="scroll D a page";
            string goal=page?"scroll "+(sign<0?"up":"down")+" one page":"";
            string expected=bare?"none":Key(Kind.Scroll,step,goal);
            Check("Catalog.Clean",Key(raw),clean,()=>Catalog.Clean(raw));
            Check("Catalog.CommandText",Key(raw),body+ending,()=>Catalog.CommandText(raw));
            Check("EnglishRequest.BareQuestion",Key(raw),bare,()=>EnglishRequest.BareQuestion(raw));
            Check("Catalog.Exact",Key(raw),expected,()=>Output(catalog.Exact(raw)));
            Check("Listening.ResolveFinal",Key(raw),expected,()=>Output(Listening.ResolveFinal(catalog,raw)));
            Check("Catalog.Search",Key(raw),expected,()=>{
                var rows=catalog.Search(raw);
                return rows.Count==0?"none":rows.Count==1?Output(rows[0]):"ambiguous";
            });
            foreach(bool clear in Bits) {
                Check("SpokenIntents.Resolve",Key(raw,clear),Key(expected,clear && !bare),()=>{
                    var hint=SpokenIntents.Resolve(catalog,new Transcript(raw,clear));
                    return Key(Output(hint.Item),hint.AllowAuto);
                });
            }
        }
    }
    static void CompetingScrollDirections() {
        var catalog=GestureCatalog();
        foreach(string prefix in new[]{"","please ","could you ","would you please "})
        foreach(string verb in new[]{"scroll","scroll the page","move","go","page","nudge"})
        foreach(string first in new[]{"up","down","upward","downward"})
        foreach(string join in new[]{" or "," and "," then "," instead of "})
        foreach(string second in new[]{"up","down","higher","lower"})
        foreach(string end in new[]{"","."}) {
            string text=prefix+verb+" "+first+join+second+end;
            Check("EnglishRequest.CompetingDirections",Key(text),true,()=>EnglishRequest.CompetingDirections(text));
            foreach(string context in new[]{"find ","type ","go to ","open "})
                Check("EnglishRequest.CompetingDirections",Key(context+text),false,
                    ()=>EnglishRequest.CompetingDirections(context+text));
            foreach(bool clear in Bits)
                Check("SpokenIntents.Resolve",Key(text,clear),SpokenDecision.NoMatch,()=>
                    SpokenIntents.Resolve(catalog,new Transcript(text,clear)).Decision);
        }
        foreach(string verb in new[]{"scroll","scroll the page","move","go","page","nudge"})
        foreach(string direction in new[]{"up","down","higher","lower"})
        foreach(string suffix in new[]{""," a bit"," a page"," further"," in messages"}) {
            string phrase=verb+" "+direction+suffix;
            Check("EnglishRequest.CompetingDirections",Key(phrase),false,()=>EnglishRequest.CompetingDirections(phrase));
        }
        foreach(string phrase in new[]{"search scroll down or up","find scroll up or down",
                "search for scroll up or scroll down","search scroll down or scroll up"})
        foreach(bool clear in Bits)
            Check("SpokenIntents.Resolve",Key(phrase,clear),SpokenDecision.Preview,()=>
                SpokenIntents.Resolve(catalog,new Transcript(phrase,clear)).Decision);
    }
    static void WakeAndLabels() {
        var catalog=GestureCatalog();
        string[] commands={"scroll up","scroll down","focus search","focus reply"};
        foreach(string color in new[]{"amber","bronze","violet","grey","navy","coral","ivory","blue","white","pink","silver","green","yellow"})
        foreach(string noun in new[]{"lake","cloud","harbor","finch","fox","tree","maple","plum","sky","garden","river","moon"}) {
            string name=color+" "+noun;
            foreach(string word in new[]{"","hello ","hey ","okay ","oh ","hi ","dear "}) {
                string wake=word+name;
                Check("Listening.ValidWake",Key(wake),true,()=>Listening.ValidWake(wake,catalog));
                var expected=new[]{wake+" scroll up",wake+" scroll down",wake+" focus search",wake+" focus reply",wake,"stop","cancel"};
                Check("Listening.Grammar",Key(wake),true,()=>Listening.Grammar(commands,wake).SequenceEqual(expected));
            }
            foreach(string word in new[]{"stop ","cancel ","send ","delete ","scroll ","focus ","launch ","password "}) {
                string wake=word+name;
                Check("Listening.ValidWake",Key(wake),false,()=>Listening.ValidWake(wake,catalog));
            }
            foreach(string extra in new[]{"","1","42","_","!","-"," ","\n","1234567890123456789"}) {
                string alias=color+noun+extra;
                Check("Catalog.AliasShape",Key(alias),extra=="" || extra=="1" || extra=="42",()=>Catalog.AliasShape(alias));
            }
            foreach(string s in new[]{""," apps"," desktop"," close"," password"," pin"," buy"," send"," payment"," delete"," token:"}) {
                string label=name+s;
                Check("Intent.SafeLabel",Key(label),s=="" || s==" apps" || s==" desktop",()=>Intent.SafeLabel(label));
            }
            foreach(RecoveryScope scope in Enum.GetValues(typeof(RecoveryScope)))
            foreach(bool matched in Bits)
                Check("LiveSpeech.HasUnmatchedWords",Key(scope,matched,name),!matched && scope==RecoveryScope.Command,
                    ()=>LiveSpeech.HasUnmatchedWords(scope,matched?new Transcript("focus search",true):null,name));
        }
    }

    static void GuidedPanes() {
        // Two actual Windows hypotheses from synthetic correction controls.
        // "instead" and a trailing incomplete noun phrase cannot name a pane.
        foreach(string dir in Directions.Select(n=>n==1?"down":"up"))
        foreach(string name in new[]{"instead of dying","state of the","reports instead","rather than messages","instead of the list",
            "messages but wait","actually reports","reports unless","menu of a","reports of an","rather than","messages if"})
        foreach(bool suffix in Bits) {
            string rejected=suffix?"scroll "+dir+" in "+name:"scroll the "+name+" "+dir;
            Check("PaneRequest.Parse",Key(rejected),true,()=>PaneRequest.Parse(rejected)==null);
            Check("Guided.Parse",Key(rejected),true,()=>Guided.Parse(rejected)==null);
        }
        foreach(string pane in new[]{"state of the union","report of the day","board of directors","account overview","recent messages","forecast","theater","platform"})
        foreach(string dir in new[]{"up","down"}) {
            string request="scroll "+dir+" in the "+pane;
            Check("PaneRequest.Parse",Key(request),pane,()=>PaneRequest.Parse(request).Name);
            Check("Guided.Parse",Key(request),"pane",()=>Guided.Parse(request).Verb);
        }
        foreach(string group in new[]{"amber","bronze","violet","grey","navy","coral","ivory","blue","white","pink","silver","green","yellow"})
        foreach(string noun in new[]{"reports","activity","files","notes","directory","calendar","list","sidebar","results","panel","messages","records"})
        foreach(string direction in new[]{"up","down"})
        foreach(bool last in Bits) {
            string label=group+" "+noun;
            string command=last?"scroll the "+label+" "+direction:"scroll "+direction+" in the "+label;
            foreach(string tail in new[]{"","?"," then cancel"," or stop"}) {
                string raw=command+tail;
                Check("Guided.Parse",Key(raw),tail==""?Key("pane",command):"",()=>{
                    var guide=Guided.Parse(raw);
                    return guide==null?"":Key(guide.Verb,guide.Text);
                });
            }
        }
    }
}
