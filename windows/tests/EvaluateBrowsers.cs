using System;
using System.IO;
using System.Linq;
using Batto;

internal static partial class FunctionEvaluations {
    delegate string ReadSite(string text,out string id,out bool fresh);
    delegate Item ReadAddress(string text,bool speech,out bool unclear);
    static readonly string[] SpokenBrowsers={"Chrome","Google Chrome","Edge","Microsoft Edge","Firefox","Mozilla Firefox","Brave","Brave Browser"};
    static readonly string[] SpokenIds={"chrome","chrome","msedge","msedge","firefox","firefox","brave","brave"};
    static string DestinationShape(Item item) {
        return item==null?"":Key(item.Kind,item.Path,item.Browser??"",item.RequiresNewTab);
    }

    // Compare the destination and its browser/tab binding as a single choice.
    // These items are data only. None are ever opened.
    static void ClarifyWebTarget() {
        var c=GestureCatalog();
        for(int n=0;n<65;n++) {
            string domain="item"+n+" dot example dot org";
            string path=domain+" slash one";
            foreach(string browser in SpokenBrowsers) {
                string valid="open "+path+" using "+browser;
                foreach(string raw in new[]{valid,valid+" in Edge","in Chrome, "+valid,
                    "open "+domain+" slash part in Cloudfox","open "+domain+" slash log in slash home in "+browser,
                    "open "+domain+" slash with slash us in "+browser}) {
                    if(raw.EndsWith(" Cloudfox")&&browser!="Chrome")continue;
                    bool conflict=raw==valid+" in Edge" || raw.StartsWith("in Chrome, ") || raw.EndsWith(" Cloudfox");
                    Check("Catalog.NeedsClarification",Key(raw,"no first result"),conflict,()=>c.NeedsClarification(raw));
                    foreach(bool speech in Bits) {
                        Check("Catalog.ResolveAddress",Key(raw,speech),Key(conflict,!conflict),()=>{
                            bool unclear;
                            var result=Catalog.ResolveAddress(raw,speech,out unclear);
                            return Key(unclear,result!=null);
                        });
                    }
                    if(conflict)Check("Catalog.Search",Key(raw,"empty result required"),0,()=>c.Search(raw).Count);
                }
            }
        }
    }
    static void BrowserTargets() {
        var identify=BindDecision<Func<string,string>>(typeof(Catalog),"BrowserId");
        var choose=BindDecision<Func<Catalog,string,Item>>(typeof(Catalog),"BrowserRequest");
        var catalog=GestureCatalog();
        string[] apps={"Chrome","Edge","Firefox","Brave"};
        string[] installed={"chrome","msedge","firefox","brave"};
        foreach(string id in installed)catalog.Items.Add(new Item(Kind.NewTab,"New tab","","",id));
        for(int h=0;h<SpokenBrowsers.Length;h++) {
            string name=SpokenBrowsers[h],id=SpokenIds[h];
            foreach(string left in new[]{"","  ","choose ","try ","no ","or ","using ","before "})
            foreach(string right in new[]{""," ","?"," alone"," tab"," now"," only"," or another"," instead"})
            foreach(bool caps in Bits) {
                string candidate=left+(caps?name.ToUpperInvariant():name)+right;
                Check("Catalog.BrowserId",Key(candidate),left.Trim()==""&&right.Trim()==""?id:"",()=>identify(candidate));
            }
            foreach(string verb in new[]{"create a new","open a","open a fresh","start another","give me a new","can i get a","new","a new"})
            foreach(string scope in new[]{"in","on","using","with"})
            foreach(string pattern in new[]{"B, V tab","V tab B","V tab B for me","V tab B or stop","V tab B B","do not V tab B"}) {
                string q=pattern.Replace("B",scope+" "+name.ToLowerInvariant()).Replace("V",verb);
                string expected=pattern=="B, V tab"||pattern=="V tab B"||pattern=="V tab B for me"?Key(Kind.NewTab,id,"",false):"";
                Check("Catalog.BrowserRequest",Key(q),expected,()=>DestinationShape(choose(catalog,q)));
            }
            foreach(string active in installed.Concat(new[]{"","unlisted"}))
            foreach(string stem in new[]{"close this tab","close the active tab","close out my selected tab","close the current tab","close tab","close the tab i am on"})
            foreach(string prefix in new[]{"","please ","don't ","should i "})
            foreach(string end in new[]{""," please","?"," in "+apps[(h/2+1)%4]," and start another"}) {
                string raw=prefix+stem+" in "+name+end;
                bool allowed=active==id && (prefix==""||prefix=="please ") && (end==""||end==" please");
                Check("Catalog.SelectedTabToClose",Key(raw,active),allowed?Key(Kind.CloseTab,id,"",false):"",
                    ()=>DestinationShape(catalog.SelectedTabToClose(raw,active)));
            }
        }
        foreach(bool known in Bits)foreach(bool front in Bits)foreach(bool same in Bits)
        foreach(bool top in Bits)foreach(bool excluded in Bits)foreach(bool locked in Bits)
            Check("CloseWindowPolicy.CanPropose",Key(known,front,same,top,excluded,locked),known&&front&&same&&top&&!excluded&&!locked,
                ()=>CloseWindowPolicy.CanPropose(known,front,same,top,excluded,locked));
    }
    static void DisplayBindings() {
        // Each pair of keys changes the actual map supplied to ShowKeys.
        // Never register shortcuts or read user preferences.
        int[] codes=Enumerable.Range('A',26).Concat(Enumerable.Range('0',10)).ToArray();
        foreach(int up in codes)foreach(int down in codes) {
            if(up==down)continue;
            var keys=new Shortcuts();
            string error;
            if(!keys.Set(6,new BindingKey(up,4),out error) || !keys.Set(7,new BindingKey(down,4),out error))
                throw new Exception(error);
            var c=GestureCatalog();
            var focus=new Item(Kind.Focus,"Focus","","");
            var find=new Item(Kind.SearchField,"Find","","");
            c.Items.Add(focus);c.Items.Add(find);
            string expected=Key("Alt + J","Alt + K","Shift + "+(char)up,"Shift + "+(char)down,"Scroll","Scroll");
            Check("Catalog.ShowKeys",Key(up,down),expected,()=>{
                c.ShowKeys(keys);
                Func<int,string> hint=step=>c.Items.Single(i=>i.Kind==Kind.Scroll && i.Step==step).Hint;
                return Key(focus.Hint,find.Hint,hint(-2),hint(2),hint(-1),hint(1));
            });
        }
    }
    static void NamedDestinations() {
        var known=BindDecision<Func<Catalog,string,Item>>(typeof(Catalog),"Known");
        var route=BindDecision<Func<Catalog,string,Item>>(typeof(Catalog),"SemanticNavigation");
        var rank=BindDecision<Func<Item,string,int>>(typeof(Catalog),"Rank");
        var formed=BindDecision<Func<string,bool>>(typeof(LiteralDraft),"WellFormed");
        for(int n=0;n<256;n++) {
            string name="lark"+n, alias="bird"+n;
            var app=new Item(Kind.App,name,"",""){Alias=alias};
            string[] terms={name,alias,"lark","bird","ark","lrk","rlk","aside"};
            int[] ranks={0,0,1,1,2,3,4,4};
            for(int i=0;i<terms.Length;i++)Check("Catalog.Rank",Key(name,alias,terms[i]),ranks[i],()=>rank(app,terms[i]));
            string high=((char)(0xd800+n)).ToString(), low=((char)(0xdc00+n)).ToString();
            foreach(string part in new[]{high+low,low+high,high,low,high+"."+low}) {
                string raw="ok"+part+"end";
                Check("LiteralDraft.WellFormed",String.Join(",",raw.Select(c=>((int)c).ToString("X4"))),part==high+low,()=>formed(raw));
            }
            var site=new Item(Kind.Website,name,"github.com","","https://"+name+".example.org/");
            foreach(bool hasApp in Bits)foreach(bool hasSite in Bits) {
                var catalog=new Catalog(new StringReader(""));
                if(hasSite)catalog.Items.Add(site);
                if(hasApp)catalog.Items.Add(app);
                string state=Key(name,hasApp,hasSite);
                var preferred=hasApp?app:hasSite?site:null;
                Check("Catalog.NavigationVocabulary",state,true,()=>{
                    var vocab=catalog.NavigationVocabulary();
                    var r=vocab.Parse("open "+name);
                    return (preferred==null?r==null:r!=null && r.Id==(hasApp?"a:":"s:")+name)
                        && Object.ReferenceEquals(vocab,catalog.NavigationVocabulary());
                });
                foreach(string q in new[]{"open "+name,"open "+alias,"open "+name+" website","open "+name+" app","never open "+name,"open "+name+" or stop"}) {
                    Item exact=q=="open "+name && hasApp!=hasSite?preferred:q=="open "+alias && hasApp?app:null;
                    Check("Catalog.Known",Key(state,q),exact,()=>known(catalog,q));
                    Item expected=q=="open "+name?preferred:q=="open "+name+" website" && hasSite?site:
                        (q=="open "+name+" app" || q=="open "+alias) && hasApp?app:null;
                    Check("Catalog.SemanticNavigation",Key(state,q),expected,()=>route(catalog,q));
                }
            }
        }
    }
    static void SpokenAddresses() {
        var split=BindDecision<ReadSite>(typeof(Catalog),"SiteRequest");
        var parse=BindDecision<ReadAddress>(typeof(Catalog),"ParseAddress");
        var page=BindDecision<Func<string,Item>>(typeof(Catalog),"PageAddress");
        var join=BindDecision<Func<string,string>>(typeof(Catalog),"JoinSpoken");
        string[] digits={"zero","one","two","three","four","five","six","seven","eight","nine","ten","eleven","twelve","thirteen","fourteen","fifteen","sixteen","seventeen","eighteen","nineteen","twenty"};
        string[] words={"dash","hyphen","underscore","slash","forward slash","hash","question mark","space","plus","equals","ampersand","dot"};
        string[] symbols={"-","-","_","/","/","#","?","%20","+","=","&","."};
        for(int w=0;w<words.Length;w++)
        for(int d=0;d<digits.Length;d++)
        foreach(string stem in new[]{"part","clip","note","section","path"}) {
            string spoken=stem+" "+words[w]+" "+digits[d];
            Check("Catalog.JoinSpoken",Key(spoken),stem+symbols[w]+d,()=>join(spoken));
        }
        for(int n=0;n<96;n++) {
            string stem="sample"+n, host=stem+".example.org", spoken=stem+" dot example dot org";
            string compound="fastforward"+n+" dot example dot org slash fastforward slash question marker";
            Check("Catalog.JoinSpoken",Key(compound),"fastforward"+n+".example.org/fastforward/questionmarker",()=>join(compound));
            foreach(string safe in new[]{"slash in slash notes","slash on slash music","slash using slash tool","slash with slash options"}) {
                string raw="open "+spoken+" "+safe;
                string target="https://"+host+safe.Replace("slash ","/").Replace(" ","");
                Check("Catalog.Address",Key(raw,true),Key(Kind.Address,target,"",false),()=>DestinationShape(Catalog.Address(raw,true)));
            }
            string body=spoken+" slash part "+digits[n%digits.Length];
            string path="/Part"+n+"?Lang=En#Here", address="https://"+host+path;
            foreach(string tail in new[]{"","/","/Case","/a%20b","?test=b","#Part",path,"/a/../b","/%2e/","/%0D","/%xy","/a b","/a\\b","/a?password=no"}) {
                string input=host+tail;
                bool good=tail==""||tail=="/"||tail=="/Case"||tail=="/a%20b"||tail=="?test=b"||tail=="#Part"||tail==path;
                string expected=good?"https://"+host+(tail.StartsWith("/")?tail:"/"+tail):"";
                Check("Catalog.PageAddress",Key(input),expected,()=>{var i=page(input);return i==null?"":i.Path;});
            }
            foreach(bool speech in Bits)
            foreach(string phrase in new[]{address,"open "+address,"go to "+address,"open "+body,"open "+spoken,"open "+stem,"open "+stem+".invalid","open "+body+" or stop"}) {
                string expected=phrase==address && speech?"":phrase.EndsWith(address)?address:phrase=="open "+body?"https://"+host+"/part"+(n%digits.Length):
                    phrase=="open "+spoken?"https://"+host+"/":"";
                Check("Catalog.ParseAddress",Key(phrase,speech),Key(false,expected),()=>{
                    bool unclear;
                    var i=parse(phrase,speech,out unclear);return Key(unclear,i==null?"":i.Path);
                });
            }
            for(int h=0;h<SpokenBrowsers.Length;h++) {
                string browser=SpokenBrowsers[h], id=SpokenIds[h], second=SpokenBrowsers[(h+2)%SpokenBrowsers.Length];
                string[] forms={"open "+address+" in "+browser,"using "+browser+", visit "+address,"open a new "+browser+" tab for "+address,
                    "open "+browser+" to "+address,"open "+address+" in a new tab using "+browser};
                for(int k=0;k<forms.Length;k++) {
                    string raw=forms[k];
                    bool fresh=k==2||k==4;
                    Check("Catalog.SiteRequest",Key(raw),Key((k==1?"visit ":"open ")+address,id,fresh),()=>{
                        string b;bool newTab;string site=split(raw,out b,out newTab);return Key(site,b,newTab);
                    });
                    Check("Catalog.Address",Key(raw,true),Key(Kind.Address,address,id,fresh),()=>DestinationShape(Catalog.Address(raw,true)));
                }
                foreach(string tail in new[]{"in","on","with","using","turn in","sign in","forward slash in slash home","in question mark page equals two"}) {
                    string phrase="open "+spoken+" slash "+tail+" in "+browser;
                    string segment=tail=="forward slash in slash home"?"/in/home":tail=="in question mark page equals two"?"in?page=2":tail.Replace(" ","");
                    Check("Catalog.Address",Key(phrase,true),Key(Kind.Address,"https://"+host+"/"+segment,id,false),()=>DestinationShape(Catalog.Address(phrase,true)));
                }
                string requested="open "+body+" in "+browser;
                string spelled="https://"+host+"/part"+(n%digits.Length);
                Check("Catalog.Address",Key(requested,true),Key(Kind.Address,spelled,id,false),()=>DestinationShape(Catalog.Address(requested,true)));
                foreach(string raw in new[]{requested+" in "+second,requested+" in "+browser,"in "+second+", "+requested,
                    "open a new "+second+" tab for "+body+" using "+browser,requested+" in a new tab with "+second,
                    "open "+body+" using Cloudfox in "+browser}) {
                    Check("Catalog.Address",Key(raw,true),"",()=>DestinationShape(Catalog.Address(raw,true)));
                }
            }
        }
    }
}
