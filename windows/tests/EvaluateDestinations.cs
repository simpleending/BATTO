using Batto;
using System;
using System.Linq;
using System.Reflection;

internal static partial class FunctionEvaluations {
    static void DestinationDecisions() {
        var type=typeof(NavigationLexicon);
        var key=BindDecision<Func<string,string>>(type,"Key");
        var span=BindDecision<Func<string[],int,int,string>>(type,"Of");
        var one=BindDecision<Func<string,string[],bool>>(type,"One");
        var connector=BindDecision<Func<string,bool>>(type,"Connector");
        var article=BindDecision<Func<string,bool>>(type,"Article");
        var fresh=BindDecision<Func<string,bool>>(type,"Fresh");
        var trim=BindDecision<Func<string,string>>(type,"TrimFrame");
        var label=BindDecision<Func<NavigationLexicon,string,bool>>(type,"HasLabel");
        var ending=BindDecision<Func<NavigationLexicon,string,bool>>(type,"RegisteredEnding");
        var named=BindDecision<Func<NavigationLexicon,string[],int,int,bool>>(type,"RegisteredSpan");
        var register=BindDecision<Action<NavigationLexicon,string,string,bool,bool>>(type,"Register");
        var browser=BindDecision<Func<NavigationLexicon,string[],int,int,string>>(type,"BrowserAt");
        var bare=BindDecision<Func<NavigationLexicon,string,object>>(type,"Unqualified");
        var qualified=BindDecision<Func<NavigationLexicon,string[],int,int,bool,object>>(type,"EntityAt");
        var parse=BindDecision<Func<NavigationLexicon,string,bool,NavigationLexicon.Result>>(type,"ParseCore");
        var id=type.GetNestedType("Entity",BindingFlags.NonPublic).GetField("Id",BindingFlags.Instance|BindingFlags.NonPublic);
        Func<object,string> identify=e=>e==null?null:(string)id.GetValue(e);
        string[] connectors={"in","on","using","with"}, articles={"a","an","the"}, modes={"new","fresh","another"};
        // A near miss must not take the role of an actual preposition, article
        // or tab modifier and silently change the rest of the destination.
        string[] tokens=connectors.Concat(articles).Concat(modes).ToArray();
        foreach(string token in tokens)
        foreach(string change in new[]{token,token.ToUpperInvariant()}.Concat(
            Enumerable.Range('a',26).SelectMany(c=>new[]{token+(char)c,(char)c+token,token+" "+(char)c,(char)c+" "+token})).Distinct()) {
            Check("NavigationLexicon.One",Key(change,token),change==token,()=>one(change,new[]{token}));
        }
        var probes=tokens.Concat(Enumerable.Range('a',26).SelectMany(c=>tokens.SelectMany(t=>
            new[]{t+(char)c,(char)c+t,t+" "+(char)c,(char)c+" "+t,t+"-"+(char)c,(char)c+"-"+t}))).Distinct();
        foreach(string value in probes) {
            Check("NavigationLexicon.Connector",Key(value),connectors.Contains(value),()=>connector(value));
            Check("NavigationLexicon.Article",Key(value),articles.Contains(value),()=>article(value));
            Check("NavigationLexicon.Fresh",Key(value),modes.Contains(value),()=>fresh(value));
        }
        foreach(string name in new[]{"amber","harbor","atlas","violet"})
        for(char a='a';a<='p';a++)
        for(char b='a';b<='p';b++){
            string tag="field"+a+b, canonical=name+" "+tag, compact=name+tag, nickname="lake"+tag;
            string localId="a:"+canonical, websiteId="s:"+canonical, browserId="window-"+tag+"-"+name;
            string viewer="browse "+compact;
            var lex=new NavigationLexicon();
            lex.Add(websiteId,canonical,true);
            Check("NavigationLexicon.Add",Key(websiteId,canonical,true),websiteId,()=>identify(bare(lex,compact)));
            lex.AddAlias(websiteId,nickname,true);
            Check("NavigationLexicon.AddAlias",Key(websiteId,nickname,true),websiteId,()=>identify(bare(lex,nickname)));
            lex.Browser(browserId,viewer);
            string[] route=("please open "+canonical+" in "+viewer).Split(' ');
            Check("NavigationLexicon.Browser",Key(browserId,viewer),browserId,()=>browser(lex,route,5,7));
            var literal="   "+name.ToUpperInvariant()+"  "+tag+" ";
            Check("NavigationLexicon.Key",Key(literal),compact,()=>key(literal));
            var pad=",,  "+canonical+", please ,";
            Check("NavigationLexicon.TrimFrame",Key(pad),canonical+", please",()=>trim(pad));
            Check("NavigationLexicon.Of",Key(String.Join(" ",route),2,4),compact,()=>span(route,2,4));
            Check("NavigationLexicon.BrowserAt",Key(viewer,"complete"),browserId,()=>browser(lex,route,5,7));
            Check("NavigationLexicon.BrowserAt",Key(viewer,"partial"),null,()=>browser(lex,route,6,7));
            // The installed-app and website entries have the same canonical
            // label. An alias shared between the two has no such preference.
            foreach(string state in new[]{"site","twins","ambiguous"}) {
                if(state=="twins"){
                    register(lex,localId,canonical,false,true);
                    Check("NavigationLexicon.Register",Key(localId,canonical,false,true),localId,()=>identify(bare(lex,compact)));
                    lex.AddAlias(localId,nickname,false);
                }
                if(state=="ambiguous")lex.Add("a:another "+compact,compact,false);
                string expected=state=="site"?websiteId:state=="twins"?localId:null;
                Check("NavigationLexicon.Unqualified",Key(state,canonical,"canonical"),expected,()=>identify(bare(lex,compact)));
                Check("NavigationLexicon.Unqualified",Key(state,canonical,"alias"),state=="site"?websiteId:null,()=>identify(bare(lex,nickname)));
                foreach(string suffix in new[]{""," again"," website"," app"," unknown"}) {
                    string q="open "+canonical+suffix;
                    string[] parts=q.Split(' ');
                    Check("NavigationLexicon.RegisteredEnding",Key(state,q),suffix=="",()=>ending(lex,q));
                    Check("NavigationLexicon.RegisteredSpan",Key(state,q),suffix!=" unknown",()=>named(lex,parts,1,parts.Length));
                    foreach(bool webOnly in Bits) {
                        string exact=suffix==" website"?websiteId:suffix==" app"?(!webOnly && state=="twins"?localId:null):
                            suffix==""?(webOnly?websiteId:expected):null;
                        Check("NavigationLexicon.EntityAt",Key(state,q,webOnly),exact,
                            ()=>identify(qualified(lex,parts,1,parts.Length,webOnly)));
                        string requested=suffix==" again"?(webOnly?websiteId:expected):exact;
                        Check("NavigationLexicon.ParseCore",Key(state,q,webOnly),requested,()=>{
                            var result=parse(lex,q,webOnly);
                            if(result==null)return null;
                            if(result.NewTab || result.Browser!="" || result.Site!=(result.Id==websiteId))return "wrong scope";
                            return result.Id;
                        });
                    }
                }
                Check("NavigationLexicon.HasLabel",Key(state,compact),true,()=>label(lex,compact));
                Check("NavigationLexicon.HasLabel",Key(state,compact+"missing"),false,()=>label(lex,compact+"missing"));
                string open="open "+canonical+" in "+viewer;
                Check("NavigationLexicon.Parse",Key("named browser",state,open),true,()=>{
                    var r=lex.Parse(open);
                    return r!=null && r.Id==websiteId && r.Site && !r.NewTab && r.Browser==browserId;
                });
            }
            lex.Browser("conflicting-"+browserId,viewer);
            Check("NavigationLexicon.BrowserAt",Key(viewer,"ambiguous"),null,()=>browser(lex,route,5,7));
        }
    }
}
