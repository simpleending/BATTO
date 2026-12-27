using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void FormLabels() {
        string[] roles={"reply","message","composer","search","filter","password","account","body","post","recipient","address","phone","subject","topic","email","comment","title","copy","note","button"};
        foreach(var label in roles)
        foreach(var verb in new[]{"focus","show","find","open","click","read","switch","mark","copy"})
        foreach(int role in new[]{0,50000,50004,50005,50019,50020,50026,50030})
            Check("Hit.ComposerQuery",Key(label,verb,role),role==50004 && label=="reply",()=>{
                return Hit.ComposerQuery(new Guided{Role=role,Label=label,Verb=verb});
            });
        foreach(string label in roles.Concat(new[]{"a+b","a.b","(test)","[link]","a|b","a?b"}))
        foreach(string left in new[]{"","A","0","é","中","left ",":","_","x-","("})
        foreach(string right in new[]{"","S","8","ü","東",":"," section",")","_","-key"}) {
            var name=left+label+right;
            bool gap=(left=="" || !Char.IsLetterOrDigit(left.Last())) && (right=="" || !Char.IsLetterOrDigit(right.First()));
            Check("Hit.Matches",Key(name,label),gap,()=>Hit.Matches(name,label));
        }
        string[] words={"one","two","three","four","five","six","seven","eight","nine"};
        string[] position={"first","second","third","fourth","fifth","sixth","seventh","eighth","ninth"};
        for(int i=0;i<9;i++) {
            foreach(string phrase in new[]{words[i],position[i],(i+1).ToString()}) {
                Check("Guided.Number",Key(phrase),i+1,()=>Guided.Number(phrase));
                foreach(string stem in new[]{"click ","choose ","not ","number ","about ","0","-","+","option ","the "})
                foreach(string tail in new[]{""," or two","?"," only"," instead"})
                    Check("Guided.Number",Key(stem+phrase+tail),0,()=>Guided.Number(stem+phrase+tail));
            }
        }

        foreach(string word in new[]{"zoom in","zoom out","reset zoom"})
        foreach(string prefix in new[]{"","no ","stop ","type ","copy ","never ","might ","could ","please ","please don't ","do not ","don't ","can you ","start "})
        foreach(string tail in new[]{"","?"," and go"," now"," my text"," to 2"," no"," later"," next"," stop"," a little"," again"," twice"," and close"," only"," too",
            " before"," for me"," this"," here"," there"," please"," and do nothing"," instead"," button"," by ten"}) {
            string input=prefix+word+tail;
            Check("Voice.SafeZoom",Key(input),prefix=="" && tail=="",()=>Voice.SafeZoom(input));
        }
    }
    static void BrowserChoice() {
        var names=new[]{"Chrome","Edge","Firefox","Brave"};
        var ids=new[]{"chrome","msedge","firefox","brave"};
        var full=new[]{"Google Chrome","Microsoft Edge","Mozilla Firefox","Brave Browser"};
        for(int i=0;i<4;i++) {
            Check("Catalog.BrowserLabel",ids[i],names[i],()=>Catalog.BrowserLabel(ids[i]));
            foreach(string canonical in new[]{names[i],full[i]})
            foreach(bool caps in Bits)
            foreach(string before in new[]{"","  ","left ","choose ","no ","google? ","with ","chrome or "})
            foreach(string after in new[]{""," ","?"," app"," browser tab"," or Edge"," please"," instead"," and something else"}) {
                var raw=before+(caps?canonical.ToUpperInvariant():canonical)+after;
                Check("Catalog.BrowserFromName",Key(raw),before.Trim()=="" && after.Trim()==""?ids[i]:"",
                    ()=>Catalog.BrowserFromName(raw));
            }
        }
        for(int map=0;map<16;map++) {
            var catalog=GestureCatalog();
            var hosts=names.Select(x=>new Item(Kind.App,x,"","")).ToArray();
            for(int h=0;h<4;h++)if((map&(1<<h))!=0)catalog.Items.Add(hosts[h]);
            foreach(string id in ids.Concat(Enumerable.Range(0,64).Select(n=>"browser"+n))) {
                int h=Array.IndexOf(ids,id);
                Item expected=h>=0 && (map&(1<<h))!=0?hosts[h]:null;
                Check("Catalog.BrowserApp",Key(map,id),expected,()=>catalog.BrowserApp(id));
            }
            // Built exclusively from supplied in-memory app rows. Every call
            // has an explicit known browser id, so no system association query
            // or process launch is needed. The callback is an in-memory sink.
            for(int h=0;h<4;h++)
            foreach(bool fresh in Bits)
            for(int group=0;group<16;group++) {
                string id=ids[h];
                string url="https://atlas.example.org/Unit/"+group+"?View=North";
                string label="atlas.example.org/Unit/"+group+"?View=North";
                var target=new Item(Kind.Address,label,"Review website","",url);
                var requested=target.InBrowser(id);
                if(fresh)requested=requested.InNewTab();
                string input=Key(map,id,fresh,url);
                bool present=(map&(1<<h))!=0;
                Check("Catalog.CanOpen",input,present,()=>catalog.CanOpen(requested));
                Check("BrowserLaunchPlan.Resolve",input,true,()=>{
                    var plan=BrowserLaunchPlan.Resolve(catalog,requested,ids[(h+1)%4]);
                    if(!present)return plan==null;
                    return plan!=null && plan.NewTab==fresh && plan.Url==url && plan.Browser==id &&
                        !plan.StartInfo.UseShellExecute && plan.StartInfo.Arguments==((fresh && id=="firefox"?"-new-tab ":"")+url);
                });
            }
        }
        for(int n=0;n<1024;n++) {
            string unknown="browser-"+n;
            Check("Catalog.BrowserLabel",unknown,"",()=>Catalog.BrowserLabel(unknown));
            string label="example.org/Report/"+n;
            string url="https://"+label;
            var item=new Item(Kind.Address,label,"Review website","",url);
            string id=ids[n%ids.Length];
            Check("Item.InBrowser",Key(label,id),true,()=>{
                var bound=item.InBrowser(id);
                return item.Browser==null && bound.Browser==id && bound.Site==item && bound.Name==label && bound.Path==url && !bound.RequiresNewTab;
            });
            var selected=item.InBrowser(id);
            Check("Item.InNewTab",Key(label,id),true,()=>{
                var tab=selected.InNewTab();
                return tab.Browser==id && tab.Site==item && tab.Path==url && tab.RequiresNewTab &&
                    !selected.RequiresNewTab && !item.RequiresNewTab && tab.InNewTab()==tab;
            });
            var catalog=GestureCatalog();
            catalog.Items.Add(item);
            // No launch: the default handler can never be consulted here.
            catalog.Items.Add(new Item(Kind.App,names[n%4],"",""));
            var plan=BrowserLaunchPlan.Resolve(catalog,selected,id);
            Check("BrowserLaunchPlan.Dispatch",Key(label,id),true,()=>{
                if(plan==null)return false;
                int calls=0;BrowserLaunchPlan observed=null;
                plan.Dispatch(p=>{calls++;observed=p;});
                return calls==1 && observed==plan && observed.Url==url && observed.Browser==id;
            });
        }
    }
    static void ApprovalTargets() {
        foreach(Kind kind in Enum.GetValues(typeof(Kind))) {
            string expected=kind==Kind.CloseNamedWindow?"confirm close app":kind==Kind.CloseTab?"confirm close tab":
                kind==Kind.Address?"confirm open link":kind==Kind.ReviewClose?"confirm focus close button":"";
            Check("Voice.ConfirmPhrase",Key(kind),expected,()=>Voice.ConfirmPhrase(kind));
            foreach(string name in new[]{"Chrome","Google Chrome","Notepad","Edge","Notepad Plus","Chrome Reader","Chrome Canary","Brave","Reader","Firefox",
                "Local Browser","Notepad Beta","Cloud Editor","Safe Notes","Research","Calculator","Winter Garden","Blue River","Terminal","Music","Mail","Paint",
                "Drafts","North","South","East","West","Message","Project","Workspace","Overview","Map","Calendar","Journal","Charts","Files","Summary","Notebook",
                "Tides","Sheet","Studio","Archive","News","Pages","Photo","Tools","Monitor","Camera","Reference","Composer"}) {
                var item=new Item(kind,name,kind==Kind.Website?"github.com":"","");
                var scope=kind==Kind.NewTab?RecoveryScope.ReplyNewTab:kind==Kind.CloseTab?RecoveryScope.ReplyCloseTab:
                    kind!=Kind.App?RecoveryScope.None:name=="Chrome" || name=="Google Chrome"?RecoveryScope.ReplyChrome:
                    name=="Notepad"?RecoveryScope.ReplyNotepad:RecoveryScope.ReplyLocalApp;
                Check("OfflineGrammar.ForProposal",Key(kind,name),scope,()=>OfflineGrammar.ForProposal(item));
            }
        }
        var known=new[]{Voice.ApprovalWords,Voice.AppApprovalWords,Voice.GuardedWords,Voice.CloseApprovalWords};
        foreach(var words in known) {
            Check("Voice.ReplyGrammar",Key("registered",String.Join("/",words)),true,()=>Voice.ReplyGrammar(words));
            var copy=words.ToArray();
            Check("Voice.ReplyGrammar",Key("copy",String.Join("/",copy)),false,()=>Voice.ReplyGrammar(copy));
        }
        for(int i=0;i<1024;i++) {
            string[] grammar={"yes","no","open sample "+i};
            Check("Voice.ReplyGrammar",Key(String.Join("/",grammar)),false,()=>Voice.ReplyGrammar(grammar));
            string label="atlas"+i;
            var shelf=GestureCatalog();
            var row=new Item(Kind.Address,"sample"+i,"","");
            shelf.Items.Add(row);
            var before=new CatalogStamp(shelf);
            Check("Catalog.SetAlias",Key(row.Name,label),true,()=>shelf.SetAlias(row,label) && row.Alias==label);
            Check("CatalogStamp.Matches",Key(row.Name,label,"old"),false,()=>before.Matches(shelf));
            var bound=new CatalogStamp(shelf);
            Check("Catalog.SetAlias",Key(row.Name,label,"unchanged"),true,()=>shelf.SetAlias(row,label));
            Check("CatalogStamp.Matches",Key(row.Name,label,"same"),true,()=>bound.Matches(shelf));
            Check("CatalogStamp.Matches",Key(row.Name,label,"other"),false,()=>bound.Matches(GestureCatalog()));
        }
    }
}
