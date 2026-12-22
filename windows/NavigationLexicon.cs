using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Batto {
    // Parse a whole, final turn into a single catalog ID. Inputs and outputs are text;
    // there are no OS handles, URLs, providers, action execution or permission decisions here.
    sealed class NavigationLexicon {
        internal sealed class Result {
            internal readonly string Id, Browser;
            internal readonly bool NewTab, Site;
            internal Result(string id, bool site, bool tab, string browser) {
                Id=id; Site=site; NewTab=tab; Browser=browser;
            }
        }
        sealed class Entity {
            internal readonly string Id;
            internal readonly bool Site;
            internal Entity(string id,bool site){Id=id;Site=site;}
        }
        readonly Dictionary<string,Entity> targets=new Dictionary<string,Entity>(StringComparer.Ordinal);
        readonly Dictionary<string,string> browsers=new Dictionary<string,string>(StringComparer.Ordinal);
        static readonly Regex speech=new Regex(@"\A[a-z0-9]+(?:[ ,]+[a-z0-9]+)*[.!?]?\z",RegexOptions.CultureInvariant);
        static readonly Regex label=new Regex(@"\A[a-z0-9]+(?: [a-z0-9]+)*\z",RegexOptions.CultureInvariant);
        // Register labels, NOT command sentences. Compaction handles e.g. GitHub / git hub
        // and multiword application names. Collisions are explicitly ambiguous.
        static string Key(string name){return name.ToLowerInvariant().Trim().Replace(" ","");}
        internal void Add(string id,string name,bool site){
            if(String.IsNullOrWhiteSpace(id)||String.IsNullOrWhiteSpace(name)||!label.IsMatch(name.Trim().ToLowerInvariant()))return;
            var key=Key(name);Entity old;
            if(!targets.TryGetValue(key,out old))targets.Add(key,new Entity(id,site));
            else if(old!=null && (old.Id!=id||old.Site!=site))targets[key]=null;
        }
        internal void Browser(string id,string name) {
            if(String.IsNullOrWhiteSpace(id)||String.IsNullOrWhiteSpace(name))return;
            string key=Key(name),old;
            if(!browsers.TryGetValue(key,out old))browsers.Add(key,id);
            else if(old!=id)browsers[key]=null;
        }
        static bool One(string t,params string[] choices){return Array.IndexOf(choices,t)>=0;}
        static string Of(string[] t,int a,int b){return a>=b?"":String.Join("",t,a,b-a);}
        string BrowserAt(string[] t,int a,int b){
            string id;return a<b && browsers.TryGetValue(Of(t,a,b),out id)?id:null;
        }
        Entity EntityAt(string[] t,int a,int b){
            Entity e;
            if(a>=b)return null;
            if(targets.TryGetValue(Of(t,a,b),out e))return e;
            bool app=One(t[b-1],"app","application","program"),site=One(t[b-1],"site","website");
            if((app||site)&&a<b-1 && targets.TryGetValue(Of(t,a,b-1),out e)&&e!=null&&e.Site==site)return e;
            return null;
        }
        static bool Connector(string s){return One(s,"in","on","using","with");}
        static bool Article(string s){return One(s,"a","an","the");}
        static bool Fresh(string s){return One(s,"new","fresh","another");}

        // Normalize linguistic structure before binding slots. Only anchored discourse,
        // address and request frames are stripped; unknown words inside a clause remain.
        // A pronoun may bind only to a unique entity explicitly named in this utterance.
        static readonly Regex surface=new Regex(@"\A[a-z0-9 ,.!?'’]+\z",RegexOptions.CultureInvariant);
        static readonly Regex topics=new Regex(@"\A(?<topic>[a-z0-9]+(?: [a-z0-9]+){0,4}),\s*(?<rest>.+)\z",RegexOptions.CultureInvariant);
        static readonly Regex lead=new Regex(@"\A(?:(?:hey(?: batto)?|batto|okay|ok|alright|um|uh|well|so|please|just)\b[ ,]+){1,4}",RegexOptions.CultureInvariant);
        static readonly Regex end=new Regex(@"(?:[, ]+(?:please|thanks|now|for me|right now|real quick|thank you)){1,2}\z",RegexOptions.CultureInvariant);
        static readonly Regex request=new Regex(@"\A(?:(?:can|could|would|will) you(?: (?:please|just|kindly)){0,2}|(?:i(?:'d| would) like|i want) you to)\b[ ,]*",RegexOptions.CultureInvariant);
        static readonly Regex useBrowser=new Regex(@"\A(?:use|using) (?:the )?(?<name>[a-z0-9]+(?: [a-z0-9]+){0,2}?) (?:to )?(?<rest>(?:open|visit|navigate|go|load|bring|pull|take|create|start)\b.+)\z",RegexOptions.CultureInvariant);
        static readonly Regex onlyIt=new Regex(@"\b(?:it|that one)\b",RegexOptions.CultureInvariant);
        static readonly Regex tabFirst=new Regex(@"\A(?:in|on|using) (?:a |an )?(?:new|fresh|separate|another) tab[, ]+(?<rest>.+)\z",RegexOptions.CultureInvariant);
        static readonly Regex danger=new Regex(@"\b(?:not|never|no|cancel|stop|don't|cannot|without|then|instead|and|or|except|if|unless|while)\b",RegexOptions.CultureInvariant);
        static string TrimFrame(string s) {return s.Trim(' ', ',');}
        internal Result Parse(string text) {
            if(String.IsNullOrWhiteSpace(text)||text.Length>160||text.Any(Char.IsControl))return null;
            var q=text.Trim().ToLowerInvariant().Replace('’','\'');
            if(!surface.IsMatch(q)||danger.IsMatch(q))return null;
            bool question=q.EndsWith("?",StringComparison.Ordinal);q=q.TrimEnd('.','!','?').Trim();
            // Any remaining sentence terminator is an ambiguous/multiple utterance.
            if(q.IndexOfAny(new[]{'.','!','?'})>=0)return null;
            q=TrimFrame(end.Replace(q,""));q=TrimFrame(lead.Replace(q,""));
            bool polite=request.IsMatch(q);if(polite)q=TrimFrame(request.Replace(q,"",1));
            string scope="",topic=null;bool forceTab=false;
            var intro=topics.Match(q);
            if(intro.Success) {
                string initial=intro.Groups["topic"].Value;
                string bare=Regex.Replace(initial,@"\A(?:in|on|using|with) (?:the )?","");
                string id;
                if(browsers.TryGetValue(Key(bare),out id)&&id!=null){scope=id;q=TrimFrame(intro.Groups["rest"].Value);}
                else if(targets.ContainsKey(Key(initial)) && targets[Key(initial)]!=null){topic=initial;q=TrimFrame(intro.Groups["rest"].Value);}
            }
            var explicitBrowser=useBrowser.Match(q);
            if(explicitBrowser.Success){
                if(scope!=""||!browsers.TryGetValue(Key(explicitBrowser.Groups["name"].Value),out scope)||scope==null)return null;
                q=explicitBrowser.Groups["rest"].Value;
            }
            var leadTab=tabFirst.Match(q);
            if(leadTab.Success){forceTab=true;q=TrimFrame(leadTab.Groups["rest"].Value);}
            q=TrimFrame(lead.Replace(q,""));
            if(request.IsMatch(q)){if(polite)return null;polite=true;q=TrimFrame(request.Replace(q,"",1));}
            if(question&&!polite)return null;
            // Gerunds are direct requests only after a polite 'mind' construction;
            // reported speech or narrative gerunds are not executable.
            if(polite && q.StartsWith("mind ",StringComparison.Ordinal)){
                var m=Regex.Match(q,@"\Amind (opening|launching|visiting|loading|starting|creating|bringing|pulling|taking|going|navigating) (.+)\z");
                if(!m.Success)return null;
                var stem=m.Groups[1].Value;stem=stem.Substring(0,stem.Length-3);
                if(stem=="creat"||stem=="tak"||stem=="navigat")stem+="e";
                q=stem+" "+m.Groups[2].Value;
            }
            if(topic!=null){
                var pronouns=onlyIt.Matches(q);
                if(pronouns.Count==1)q=onlyIt.Replace(q,topic,1);
                else if(pronouns.Count==0){var blank=ParseCore(q);if(blank==null||blank.Id!=""||!blank.NewTab)return null;q=q+" for "+topic;}
                else return null;
            }
            q=Regex.Replace(q,@"\A(go|head|navigate) (?:over|straight|directly) to ","$1 to ");
            q=Regex.Replace(q,@"\Atake me (?:over|straight|directly) to ","take me to ");
            q=Regex.Replace(q,@"\A(?:bring|pull|fire|call|start|open) (.+) up\z","open $1");
            q=Regex.Replace(q,@"\Aget (.+) open\z","open $1");
            q=Regex.Replace(q,@"\Aput (.+) (in|on|into) (.+)\z","open $1 in $3");
            // 'own' modifies a tab; it does not become part of the destination.
            q=Regex.Replace(q,@"\b(?:its own|a separate|its own new) tab\b","a new tab");
            var answer=ParseCore(q);
            if(answer==null || (scope!=""&&(answer.Browser!=""||!answer.Site&&!answer.NewTab)) ||
               (forceTab&&(!answer.Site||answer.NewTab)))return null;
            return new Result(answer.Id,answer.Site,answer.NewTab||forceTab,scope==""?answer.Browser:scope);
        }

        // Request frame + independently parsed target, browser and tab slots.
        // A destination must match the entire remaining span; never nearest-neighbour
        // match, supply a partial target, drop arbitrary "filler", or manufacture a URL.
        Result ParseCore(string text) {
            if(String.IsNullOrWhiteSpace(text)||text.Length>160||text.Any(Char.IsControl))return null;
            var q=text.Trim().ToLowerInvariant();
            if(!speech.IsMatch(q))return null;
            bool question=q.EndsWith("?",StringComparison.Ordinal);
            string[] t=q.TrimEnd('.','!','?').Split(new[]{' ',','},StringSplitOptions.RemoveEmptyEntries);
            int a=0,b=t.Length;
            if(b<2||b>25)return null;
            if(t[a]=="please")a++;
            bool asked=a+1<b && One(t[a],"can","could","would","will") && t[a+1]=="you";
            if(asked)a+=2;
            if(a<b && t[a]=="please")a++;
            if(a<b && t[b-1]=="please")b--;
            if(a+1<b && t[b-2]=="for" && t[b-1]=="me")b-=2;
            if(a>=b)return null;
            string browser="";
            if(Connector(t[a])) {
                string best=null;int stop=0;
                for(int i=a+2;i<b && i<=a+4;i++){string v=BrowserAt(t,a+1,i);if(v!=null){best=v;stop=i;}}
                if(best==null)return null;
                browser=best;a=stop;
                if(!asked && a+1<b && One(t[a],"can","could","would","will") && t[a+1]=="you"){asked=true;a+=2;}
                if(a<b&&t[a]=="please")a++;
            }
            for(int i=Math.Max(a+1,b-4);i<b-1;i++){
                if(!Connector(t[i]))continue;
                string id=BrowserAt(t,i+1,b);
                if(id!=null){if(browser!="")return null;browser=id;b=i;break;}
            }
            if(a>=b || (question&&!asked))return null;
            bool verb=true, sitesOnly=false, create=false;
            switch(t[a]){
            case "open":case "launch":case "start":case "load":a++;if(a<b&&t[a]=="up")a++;break;
            case "visit":case "browse":sitesOnly=true;a++;if(a<b&&t[a]=="to")a++;break;
            case "go":case "navigate":case "head":
                sitesOnly=true;if(++a>=b || t[a++]!="to")return null;break;
            case "take": sitesOnly=true;
                if(a+2>=b||t[a+1]!="me"||t[a+2]!="to")return null;a+=3;break;
            case "bring":case "pull":case "fire":
                if(++a>=b||t[a++]!="up")return null;break;
            case "show": if(++a>=b||t[a++]!="me")return null;break;
            case "create":case "make":create=true;a++;break;
            case "get":case "give":create=true;if(++a>=b||t[a++]!="me")return null;break;
            default:verb=false;break;
            }
            if(a>=b)return null;
            // An optional article is meaningful only before a resource; it does not
            // license skipping arbitrary unknown words in negative/compound utterances.
            if(Article(t[a]))a++;
            if(a>=b)return null;
            int tab=-1;
            for(int i=a;i<b;i++)if(t[i]=="tab"){if(tab>=0)return null;tab=i;}
            if(tab<0){
                if(!verb||create)return null;
                Entity e=EntityAt(t,a,b);
                if(e==null||(!e.Site&&(browser!=""||sitesOnly)))return null;
                return new Result(e.Id,e.Site,false,browser);
            }
            // A scoped browser immediately before "tab" is a qualifier, not the URL.
            if(tab>a){
                for(int i=Math.Max(a,tab-3);i<tab;i++){
                    string id=BrowserAt(t,i,tab);
                    if(id==null)continue;
                    if(browser!="")return null;
                    browser=id;
                    var s=new List<string>(t);s.RemoveRange(i,tab-i);b-=tab-i;tab=i;t=s.ToArray();break;
                }
            }
            bool fresh=false;
            if(a<b&&Fresh(t[a])){fresh=true;a++;}
            if(tab==a) {
                int target=tab+1;
                if(target<b && One(t[target],"for","to","with","at"))target++;
                if(target==b){
                    if(tab!=b-1||(!fresh&&!verb))return null;
                    return new Result("",false,true,browser);
                }
                Entity e=EntityAt(t,target,b);
                if(e==null||!e.Site||(!verb&&!fresh))return null;
                return new Result(e.Id,true,true,browser);
            }
            if(tab!=b-1 || tab<=a)return null;
            int end=tab;
            if(end>a && Fresh(t[end-1])) {
                fresh=true;end--;
                if(end>a&&Article(t[end-1]))end--;
                if(end==a||!One(t[end-1],"in","on","as"))return null;
                end--;
            }
            Entity site=EntityAt(t,a,end);
            if(site==null||!site.Site||(!verb&&!fresh))return null;
            return new Result(site.Id,true,true,browser);
        }
    }
}
