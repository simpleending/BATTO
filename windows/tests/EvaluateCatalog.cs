using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void RegisteredNames() {
        foreach(string shade in new[]{"blue","silver","green","navy","gold","peach","lime","aqua","pink","ruby","cream","grey"})
        foreach(string thing in new[]{"lake","finch","oak","forest","book","tree","field","park","cloud","bay","hill","leaf"}) {
            string label=shade+" "+thing;
            foreach(string browser in new[]{"","chrome","msedge","brave","firefox"})
            foreach(bool fresh in Bits) {
                string suffix=browser==""?"":" in "+(browser=="msedge"?"edge":browser);
                var route=new NavigationLexicon.Result("s:"+label,true,fresh,browser);
                string stem=fresh?"open a new "+label+" tab":"open "+label;
                Check("Catalog.NavigationKey",Key(label,browser,fresh),stem+suffix,()=>Catalog.NavigationKey(route));
                Check("Catalog.TabScope",Key(stem+suffix),Key(stem,browser),()=>{
                    string id;
                    string peeled=Catalog.TabScope(stem+suffix,out id);return Key(peeled,id);
                });
            }
            foreach(string prefix in new[]{"visit ","open ","search the web for ","search google for ","type ","focus ","find ","search for "}) {
                string request=prefix+label;
                Check("Catalog.WebRequest",Key(request),prefix=="search the web for " || prefix=="search google for ",()=>Catalog.WebRequest(request));
                string url=request+".example.org";
                Check("Catalog.WebRequest",Key(url),true,()=>Catalog.WebRequest(url));
            }
            foreach(bool both in Bits) {
                var catalog=GestureCatalog();
                var app=new Item(Kind.App,label,"","");
                // This is an embedded icon name. The destination is inert.
                var web=new Item(Kind.Website,label,"github.com","","https://"+shade+thing+".example.org/");
                if(both)catalog.Items.Add(app);
                catalog.Items.Add(web);
                var vocab=OfflineGrammar.RoutineVocabulary(catalog);
                var expected=both?app:web;
                string canonical="open "+label;
                foreach(string words in new[]{canonical,"visit "+label,"open "+label+" website","open "+label+" again",
                    "open "+label+"?","don't open "+label,"open "+label+" or another"}) {
                    bool valid=words==canonical || words.StartsWith("visit ") || words.EndsWith("website") || words.EndsWith("again");
                    bool explicitSite=words.StartsWith("visit ") || words.EndsWith("website");
                    string key=valid?canonical+(both && explicitSite?" website":""):"";
                    Check("OfflineGrammar.RoutineName",Key(both,words),key,()=>OfflineGrammar.RoutineName(vocab,words));
                    Check("OfflineGrammar.DiagnosticKnownRoutine",Key(both,words),valid,()=>OfflineGrammar.DiagnosticKnownRoutine(vocab,words));
                }
                foreach(string words in new[]{canonical,"launch "+label,"open "+label+"?","open "+label+" or another"}) {
                    bool question=words.EndsWith("?");
                    Check("Catalog.AmbiguousLaunch",Key(both,words),question,()=>catalog.AmbiguousLaunch(words));
                    Check("Catalog.NeedsClarification",Key(both,words,expected.Kind),question || words.EndsWith("another"),
                        ()=>catalog.NeedsClarification(words,expected));
                }
            }
            foreach(bool firstSite in Bits)
            foreach(bool collision in Bits)
            foreach(bool retry in Bits) {
                var aliases=new NavigationLexicon();
                aliases.AddAlias("item",label,firstSite);
                if(collision)aliases.AddAlias("other",label,!firstSite);
                string words=label+(retry?" again":"");
                Check("NavigationLexicon.Ambiguous",Key(firstSite,collision,words),collision,()=>aliases.Ambiguous(words));
            }
        }
    }
}
