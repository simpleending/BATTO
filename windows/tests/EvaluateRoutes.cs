using Batto;
using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

internal static partial class FunctionEvaluations {
    static string ResolveDestination(NavigationLexicon catalog,string text) {
        var r=catalog.Parse(text);
        return r==null?"":Key(r.Id,r.Site,r.Browser,r.NewTab);
    }
    static void Navigation() {
        foreach(string color in new[]{"Amber","Copper","Golden","Silver","Grey","Blue","Emerald","Scarlet","Purple","Violet","Green","Coral"})
        foreach(string noun in new[]{"Lake","Meadow","Finch","Cloud","Journal","Tree","River","Notes","Desk","Harbor","Studio","Grove"}) {
            string label=color+" "+noun;
            string app="app:"+label,site="site:"+label;
            foreach(bool installed in Bits) {
                var catalog=new NavigationLexicon();
                if(installed)catalog.Add(app,label,false);
                catalog.Add(site,label,true);
                catalog.Browser("sail","Sail");
                string local=Key(app,false,"",false),web=Key(site,true,"",false);
                Action<string,string> route=(words,want)=>Check("NavigationLexicon.Parse",Key(installed,words),want,()=>ResolveDestination(catalog,words));
                route("open "+label,installed?local:web);
                route("Open "+label.ToUpperInvariant()+" again",installed?local:web);
                route("open "+label+" app",installed?local:"");
                route("visit "+label,web);
                route("open "+label+" website",web);
                route("open "+label+" in Sail",Key(site,true,"sail",false));
                route("please open "+label+" in a new tab",Key(site,true,"",true));
                route("open "+label+" app in Sail","");
                route("open "+label+" or another","");
                route("open "+label+" in an unknown browser","");
                route("open "+label+"?","");
                route("do not open "+label,"");
                route("open "+label+" and close this tab","");
                catalog.AddAlias("other",label,true);
                route("visit "+label+" website","");
            }
            foreach(string browser in new[]{"","sail"})
            foreach(bool tab in Bits) {
                var target=new NavigationLexicon.Result(site,true,tab,browser);
                foreach(int change in new[]{0,1,2,3,4}) {
                    var another=new NavigationLexicon.Result(change==1?app:site,change!=2,change==3?!tab:tab,change==4?"other":browser);
                    Check("NavigationLexicon.Result.SameDestination",Key(site,tab,browser,another.Id,another.Site,another.NewTab,another.Browser),
                        change==0,()=>target.SameDestination(another));
                }
            }
            foreach(int sign in Directions)
            foreach(bool verbFirst in Bits)
            foreach(bool compound in Bits) {
                string d=sign<0?"up":"down", pane=label.ToLowerInvariant();
                string words=(verbFirst?"scroll "+d+" in the "+pane:"scroll the "+pane+" "+d)+(compound?" then stop":"");
                Check("PaneRequest.Parse",Key(words),compound?"":Key(pane,sign,false,false),()=>{
                    var p=PaneRequest.Parse(words);
                    return p==null?"":Key(p.Name,p.Direction,p.Back,p.Endpoint);
                });
            }
            string host=color.ToLowerInvariant()+".example.org", path="/"+noun+"/Part%20Two?a=AbC#Top";
            foreach(bool speech in Bits)
            foreach(string pre in new[]{"","open ","visit "})
            foreach(string scheme in new[]{"https://","http://",""}) {
                string request=pre+scheme+host+path;
                Check("Catalog.Address",Key(request,speech),scheme=="http://" || (speech && pre=="")?"":"https://"+host+path,()=>{
                    Item i=Catalog.Address(request,speech);
                    return i==null?"":i.Path;
                });
            }
        }
    }
    static void UpdatePolicy() {
        foreach(string host in new[]{"github.com","api.github.com","release-assets.githubusercontent.com"})
        foreach(string scheme in new[]{"https://","http://"})
        foreach(string prefix in new[]{"","copy.","fixture@"})
        foreach(string port in new[]{"",":9876"})
        foreach(string suffix in new[]{"",".example.org"})
        foreach(string file in new[]{"latest","api/manifest","file.zip","index","download","archive","notes","channels/stable","updates","v1","v2","file.bin","news","sample.zip"}) {
            string address=scheme+prefix+host+suffix+port+"/"+file;
            Check("StartupUpdates.Allowed",Key(address),scheme=="https://" && prefix+port+suffix=="",()=>StartupUpdates.Allowed(new Uri(address)));
        }
        var json=new JavaScriptSerializer();
        var running=new Version(0,3,8,11);
        foreach(int release in new[]{1,8,10,11,12,13,20,32,64,127,255,1024,4096,16384,65535})
        foreach(bool draft in Bits)
        foreach(bool pre in Bits)
        foreach(string defect in new[]{"ok","no archive","no manifest","bad digest","empty","wrong origin","duplicate","null entry","oversize","wrong tag"})
        foreach(bool cancelled in Bits) {
            string tag="v0.3.8."+release;
            string url="https://github.com/simpleending/BATTO/releases/download/"+tag+"/";
            string proof="BATTO-Windows-x64.manifest.json",zip="BATTO-Windows-x64.zip";
            string digest="sha256:"+new string('d',64);
            object a=new{name=zip,size=defect=="empty"?0:defect=="oversize"?402653185:12345,
                digest=defect=="bad digest"?"":digest,browser_download_url=(defect=="wrong origin"?"https://example.org/":url)+zip};
            object b=new{name=proof,size=500,digest=digest,browser_download_url=(defect=="wrong tag"?url+"v0/":url)+proof};
            object[] assets=defect=="no archive"?new[]{b}:defect=="no manifest"?new[]{a}:
                defect=="duplicate"?new[]{a,b,b}:defect=="null entry"?new[]{a,null,b}:new[]{a,b};
            string metadata=json.Serialize(new{tag_name=tag,draft=draft,prerelease=pre,assets=assets});
            string expected=cancelled?"cancelled":draft || pre?"reject":release<=11?"current":defect=="ok"?tag:"reject";
            Check("StartupUpdates.Check",Key(metadata,cancelled),expected,()=>{
                int calls=0;
                var client=new StartupUpdates(Path.GetTempPath(),running,(endpoint,token)=>{
                    if(++calls>1 || endpoint!=StartupUpdates.Latest || cancelled)throw new Exception("Unexpected fetch");
                    return new MemoryStream(Encoding.UTF8.GetBytes(metadata));
                });
                try {
                    var package=client.Check(new CancellationToken(cancelled));
                    return package==null?"current":"v"+package.Version;
                } catch(InvalidDataException) {return "reject";}
                  catch(OperationCanceledException) {return "cancelled";}
            });
        }
    }
}
