using Batto;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal static partial class FunctionEvaluations {
    // Catalog(TextReader) is the synthetic constructor. It has no installed
    // apps and never reads the user's app list, browser or preferences.
    static void CommandCatalogs() {
        var tab=BindDecision<Action<Catalog,string>>(typeof(Catalog),"AddTab");
        string[] browsers={"Chrome","Edge","Firefox","Brave"};
        string[] full={"google chrome","microsoft edge","mozilla firefox","brave browser"};
        string[] ids={"chrome","msedge","firefox","brave"};
        string[] adjectives={"Amber","Blue","Clear","Dawn","Elm","Fern","Gold","High","Indigo","Jade","Kiwi","Lake","Maple","North","Olive","Pine"};
        string[] nouns={"Atlas","Brook","Cedar","Desk","East","Field","Garden","Hill","Island","Journal","Keep","Leaf","Mill","Note","Oak","Port"};
        foreach(string prefix in adjectives)
        foreach(string noun in nouns)
        for(int b=0;b<browsers.Length;b++) {
            var catalog=new Catalog(new StringReader("2|scroll down\n-2|scroll up\n1|scroll down a little\n-1|scroll up a little"));
            string name=prefix+" "+noun, browser=browsers[b], lower=browser.ToLowerInvariant();
            string alias=(prefix.Substring(0,2)+noun).ToLowerInvariant();
            string site=noun+" "+prefix+" Journal";
            var app=new Item(Kind.App,name,"",""){Alias=alias};
            var installed=new Item(Kind.App,browser,"","");
            catalog.Items.Add(app);
            catalog.Items.Add(installed);
            catalog.Items.Add(new Item(Kind.Website,site,"github.com","","https://journal.example.org/"));
            catalog.Commands["open "+name.ToLowerInvariant()]=app;
            catalog.Commands["open journal.example.org"]=app;
            int original=catalog.Items.Count;
            Check("Catalog.AddTab",Key(name,alias,site,browser),true,()=>{
                tab(catalog,browser);
                var added=catalog.Items.Last();
                if(catalog.Items.Count!=original+1 || added.Kind!=Kind.NewTab || added.Path!=ids[b])return false;
                foreach(string request in new[]{"new "+lower+" tab","open a new tab in "+lower,
                    "new tab in "+full[b],"give me a new tab in "+lower,"in "+lower+" open a new tab"})
                    if(!Object.ReferenceEquals(catalog.Commands[request],added))return false;
                return new[]{"open ","launch ","start "}.All(v=>Object.ReferenceEquals(catalog.Commands[v+full[b]],installed))
                    && browsers.Where(x=>x!=browser).All(x=>!catalog.Commands.ContainsKey("new tab in "+x.ToLowerInvariant()));
            });
            foreach(bool notes in Bits)
            foreach(bool launcher in Bits) {
                Check("Speech.Commands",Key(name,alias,site,browser,notes,launcher),true,()=>{
                    var generated=Speech.Commands(catalog,notes,launcher);
                    var words=new HashSet<string>(generated,StringComparer.OrdinalIgnoreCase);
                    string[] required={"stop","cancel","scroll up","scroll down","scroll up a little","scroll down a little",
                        "scroll down half a page","scroll up half a page","open "+name,"launch "+name,"start "+name,
                        "open "+alias,"open "+site+" in "+lower,"open "+site+" in a new "+lower+" tab",
                        "open a new tab in "+full[b],"close this tab in "+lower,"switch to the next tab in "+lower};
                    if(generated.Length!=words.Count || generated.Any(q=>String.IsNullOrWhiteSpace(q) || q!=q.Trim()) ||
                        !required.All(words.Contains) || words.Contains("open journal.example.org") ||
                        words.Contains("write on screen")!=notes || words.Contains(name)!=launcher ||
                        words.Contains(alias)!=launcher || words.Contains(site)!=launcher ||
                        words.Contains("yes") || words.Contains("confirm close tab"))return false;
                    return browsers.Where(x=>x!=browser).All(x=>!words.Contains("open "+site+" in "+x));
                });
            }
        }
    }

    static void FixedGrammars() {
        var guided=BindDecision<Func<string[]>>(typeof(Guided),"Read");
        Check("Guided.Read","embedded grammar",true,()=>{
            var actual=guided();
            string[] required={"show grid","scroll to top","scroll to bottom","scroll down half a page","scroll up half a page","scroll back"};
            return actual.Length==150 && actual.Distinct(StringComparer.OrdinalIgnoreCase).Count()==actual.Length &&
                actual.All(x=>x.Length>0 && x.Trim()==x && !x.Any(Char.IsControl)) &&
                required.All(actual.Contains) && !actual.Any(Speech.Affirms);
        });
        var sizes=BindDecision<Func<Dictionary<string,int>>>(typeof(Voice),"SizePhrases");
        Check("Voice.SizePhrases","built-in size grammar",true,()=>{
            var actual=sizes();
            if(actual.Count!=25)return false;
            foreach(string label in new[]{"voice bar","pill","launcher","ui","interface"}) {
                int target=label=="voice bar" || label=="pill"?1:2;
                if(actual["reset "+label+" size"]!=10*target)return false;
                foreach(string request in new[]{"make ","make the "})
                    if(actual[request+label+" bigger"]!=target || actual[request+label+" smaller"]!=-target)return false;
            }
            return true;
        });
    }
}
