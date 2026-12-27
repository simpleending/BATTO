using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Batto {
    sealed partial class Catalog {
        // This is a pronunciation aid, not the set of allowed domains.
        internal static readonly string[] Endings={"com","org","net","io","dev","app","ai","edu","gov","co"};
        static readonly HashSet<string> Roots=ReadRoots();
        static HashSet<string> ReadRoots() {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using(var reader=new StreamReader(typeof(Catalog).Assembly.GetManifestResourceStream("PublicRoots"))) {
                string line;
                while((line=reader.ReadLine())!=null)
                    if(!line.StartsWith("#",StringComparison.Ordinal)) names.Add(line.Trim());
            }
            return names;
        }

        static readonly string[] Digits={"zero","one","two","three","four","five","six","seven","eight","nine","ten","eleven","twelve","thirteen","fourteen","fifteen","sixteen","seventeen","eighteen","nineteen","twenty"};
        static readonly Dictionary<string,string> Symbols=new Dictionary<string,string> {
            {"dot","."},{"slash","/"},{"dash","-"},{"hyphen","-"},{"underscore","_"},
            {"hash","#"},{"equals","="},{"ampersand","&"},{"plus","+"},{"space","%20"}
        };
        static string JoinSpoken(string text) {
            var value=new System.Text.StringBuilder();
            // Expand pairs at word boundaries. "fastforward slash" contains
            // a literal segment followed by a slash, not the pair "forward slash".
            var words=text.Split(' ');
            for(int i=0;i<words.Length;i++) {
                string word=words[i];
                if(i+1<words.Length) {
                    if(word=="forward" && words[i+1]=="slash"){word="slash";i++;}
                    else if(word=="question" && words[i+1]=="mark"){word="?";i++;}
                }
                string symbol;
                var digit=Array.IndexOf(Digits,word);
                if(digit>=0)value.Append(digit.ToString(CultureInfo.InvariantCulture));
                else if(Symbols.TryGetValue(word,out symbol))value.Append(symbol);
                else value.Append(word);
            }
            return value.ToString();
        }

        internal static bool WebRequest(string text) {
            return text.Contains(".") || text.Contains(" dot ") || text.Contains("reddit") ||
                text.StartsWith("r/",StringComparison.Ordinal) || text.Contains(" r/") ||
                text.Contains("r slash ") || text.StartsWith("search the web for ",StringComparison.Ordinal) ||
                text.StartsWith("search google for ",StringComparison.Ordinal);
        }

        internal static Item Address(string input, bool speech=false) {
            bool unclear;
            return ResolveAddress(input,speech,out unclear);
        }
        internal static Item ResolveAddress(string input,bool speech,out bool unclear) {
            unclear=false;
            if(String.IsNullOrWhiteSpace(input) || input.Length>4096 || input.Any(Char.IsControl))return null;
            string text=input.Trim();
            if(text.EndsWith(" please",StringComparison.OrdinalIgnoreCase))text=text.Substring(0,text.Length-7);
            string browser;
            bool newTab;string destination=SiteRequest(text,out browser,out newTab);
            var site=ParseAddress(destination,speech,out unclear);
            if(site==null)return null;
            var result=site.InBrowser(browser);return newTab?result.InNewTab():result;
        }
        static Item ParseAddress(string text,bool speech,out bool unclear) {
            unclear=false;
            string q=CommandText(text);
            if(!WebRequest(q))return null;

            // Only a dedicated search request may turn words into an external query.
            var search=Regex.Match(q,@"^search (?:the web|google) for (.+)$");
            if(search.Success) {
                var terms=search.Groups[1].Value;
                if(terms.Length>256 || Regex.IsMatch(terms,@"\b(password|passcode|token|secret|api key|credit card)\b"))return null;
                return PageAddress("www.google.com/search?q="+Uri.EscapeDataString(terms));
            }

            var request=Regex.Match(q,@"^(?:open|go to|visit|launch|show|take me to) (?:website )?(.+)$");
            if(speech && !request.Success)return null;
            var body=request.Success ? request.Groups[1].Value : q;
            if(!request.Success && q.Contains(" "))return null;
            if(body.StartsWith("spelled ",StringComparison.Ordinal)) body=body.Substring(8);
            if(body.Contains(" ") && Regex.IsMatch(body,@"\b(and|or|then|instead|actually|cancel|stop|i mean|not|don't|never|send|delete|pay|submit)\b"))return null;

            // Community names stay under a fixed origin and a single /r/ path segment.
            var community=Regex.Match(body,@"^(?:(?:r/|r slash |reddit (?!dot )|subreddit (?:for )?)(?<name>.+)|(?:the )?(?<name>.+?) (?:subreddit|on reddit|reddit))$");
            if(community.Success && !body.Contains(" dot ") && !body.Contains(".")) {
                string name=community.Groups["name"].Value;
                if(Regex.IsMatch(name,@"\b(?:in|on|using|with) (?:a new tab|"+BrowserWord+@")\b"))return null;
                if(name.StartsWith("spelled ",StringComparison.Ordinal))name=name.Substring(8);
                if(speech && name.EndsWith("'s",StringComparison.Ordinal))name=name.Substring(0,name.Length-2);
                if(name.Contains(" "))name=JoinSpoken(name);
                if(!Regex.IsMatch(name,@"^[a-z0-9][a-z0-9_]{1,20}$"))return null;
                return PageAddress("www.reddit.com/r/"+name+"/");
            }

            if(body.Contains(" dot ") || body.Contains(" slash ")) {
                if(!body.Contains(" dot ") && !body.Contains("."))return null;
                // SiteRequest consumed at most one scope. Another connector may
                // be a second browser choice or an unsupported name. Joining it
                // into a URL would change the destination. A delimiter immediately
                // after the word still permits literal segments such as /in/help.
                if(Regex.IsMatch(body,@" (?:in|on|using|with) (?!(?:dot|slash|forward slash|question mark|hash|dash|hyphen|underscore|equals|ampersand|plus|space)(?: |$))")) {
                    unclear=true;return null;
                }
                return PageAddress(JoinSpoken(body));
            }
            // Keep literal paths, query strings and fragments byte-for-byte case sensitive.
            if(request.Success) {
                int start=text.IndexOf(body,StringComparison.OrdinalIgnoreCase);
                if(start<0)return null;
                text=text.Substring(start,body.Length);
            }
            if(text.StartsWith("https://",StringComparison.OrdinalIgnoreCase)) text=text.Substring(8);
            return PageAddress(text);
        }

        static Item PageAddress(string text) {
            if(text.Length>4096 || Regex.IsMatch(text,@"[\s\p{C}""<>\\]|%(?![a-fA-F0-9]{2})|%(?:0.|1.|7f)",RegexOptions.IgnoreCase))return null;
            int cut=text.IndexOfAny(new[]{'/','?','#'});
            string host=cut<0 ? text : text.Substring(0,cut);
            string tail=cut<0 ? "" : text.Substring(cut);
            if(host.Length==0 || host.Length>253 || host.IndexOfAny(new[]{'@',':','%','[',']'})>=0)return null;
            try {
                host=new IdnMapping { UseStd3AsciiRules=true }.GetAscii(host).ToLowerInvariant();
            } catch(ArgumentException) { return null; }
            var labels=host.Split('.');
            if(labels.Length<2 || host.Length>253 || labels[0]=="localhost" || !Roots.Contains(labels.Last()))return null;
            foreach(var name in labels)
                if(!Regex.IsMatch(name,@"^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$"))return null;
            // Reject authority changes and path rewrites, including encoded dot segments.
            var path=tail.Split('?','#')[0];
            if(Regex.IsMatch(path,@"(?:^|/)(?:\.|%2[eE]){1,2}(?:/|$)") ||
                Regex.IsMatch(tail,@"(?:[?&#])(?:access_token|id_token|api_key|password|secret|token)=",RegexOptions.IgnoreCase))return null;
            Uri uri;
            if(!Uri.TryCreate("https://"+host+tail,UriKind.Absolute,out uri) || uri.Scheme!="https" ||
                uri.Host!=host || uri.HostNameType!=UriHostNameType.Dns || uri.UserInfo!="" || !uri.IsDefaultPort)return null;
            var address=uri.AbsoluteUri;
            if(address.Length>4096 || address.Any(c=>c<'!' || c>'~' || c=='"' || c=='\\'))return null;
            string title=address.Substring(8);
            if(title==host+"/")title=host;
            return new Item(Kind.Address,title,"Review website","\uE774",address);
        }

        internal bool CanOpen(Item item) {
            if(item==null || !item.Launchable)return false;
            if(item.Browser!=null && BrowserApp(item.Browser)==null)return false;
            if(item.Kind!=Kind.Address)return Items.Contains(item) ||
                (item.Kind==Kind.Website && Items.Contains(item.Site) && item.Path==item.Site.Path);
            var site=PageAddress(item.Name);
            return site!=null && site.Path==item.Path && site.Name==item.Name;
        }
    }
}
