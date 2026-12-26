using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Batto {
    sealed partial class Catalog {
        const string BrowserWord=@"(?<browser>(?:google )?chrome|(?:microsoft )?edge|(?:mozilla )?firefox|brave(?: browser)?)";
        const string InBrowser=@"(?:in|on|using|with) "+BrowserWord;
        static string BrowserId(string name) {
            switch(Clean(name)) {
                case "google chrome": case "chrome": return "chrome";
                case "microsoft edge": case "edge": return "msedge";
                case "mozilla firefox": case "firefox": return "firefox";
                case "brave browser": case "brave": return "brave";
                default:return "";
            }
        }
        internal static string BrowserLabel(string id) {
            return id=="msedge" ? "Edge" : id=="chrome" ? "Chrome" : id=="brave" ? "Brave" : id=="firefox" ? "Firefox" : "";
        }
        internal Item BrowserApp(string id) {
            string name=BrowserLabel(id);
            return Items.SingleOrDefault(x=>x.Kind==Kind.App && x.Name==name);
        }

        // Strip one browser qualifier, preserving the spelling of a literal URL and its path.
        static string SiteRequest(string text,out string id,out bool newTab) {
            id="";newTab=false;
            if(!text.Contains(" "))return text;
            const RegexOptions options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
            var m=Regex.Match(text,@"\A(?:in |on |using )?"+BrowserWord+@",? (?<site>(?:open|launch|visit|go to|take me to) .+)\z",options);
            if(!m.Success)m=Regex.Match(text,@"\A(?:open|launch|start) "+BrowserWord+@" (?:to|at|and go to) (?<subject>.+)\z",options);
            if(!m.Success)m=Regex.Match(text,@"\A(?:open|create) (?:a )?(?<newtab>new) (?:"+BrowserWord+@" )?tab(?: "+InBrowser+@")? (?:for|to|with) (?<subject>.+)\z",options);
            if(!m.Success)m=Regex.Match(text,@"\A(?<site>.+?) (?:(?:in|on) (?:a )?(?<newtab>new) (?:"+BrowserWord+@" )?tab(?: "+InBrowser+@")?|"+InBrowser+@")\z",options);
            if(!m.Success || m.Groups["browser"].Captures.Count>1)return text;
            id=BrowserId(m.Groups["browser"].Value);newTab=m.Groups["newtab"].Success;
            return m.Groups["subject"].Success ? "open "+m.Groups["subject"].Value : m.Groups["site"].Value;
        }

        internal static string TabScope(string q,out string browser) {
            var m=Regex.Match(q,@" "+InBrowser+@"\z");
            browser=BrowserId(m.Groups["browser"].Value);
            return m.Success ? q.Substring(0,m.Index) : q;
        }
        readonly System.Collections.Generic.Dictionary<string,Item> namedTabs =
            new System.Collections.Generic.Dictionary<string,Item>(StringComparer.Ordinal);
        internal System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string,Item>> NamedTabs {get{return namedTabs;}}
        void IndexNamedTabs() {
            var browsers=Items.Where(x=>x.Kind==Kind.NewTab && x.Path!="").ToArray();
            foreach(var site in Items.Where(x=>x.Kind==Kind.Website)){
                string name=Clean(site.Name);
                string[] names=name=="youtube" ? new[]{"youtube","you tube"} : new[]{name};
                foreach(var spoken in names){
                    foreach(var prefix in new[]{"open new ","open a new "}){
                        var phrase=prefix+spoken+" tab";
                        namedTabs[phrase]=site.InNewTab();
                        foreach(var tab in browsers)
                            namedTabs[phrase+" in "+Clean(BrowserLabel(tab.Path))]=site.InBrowser(tab.Path).InNewTab();
                    }
                }
            }
        }
        // Only an explicit request for this one browser's selected tab. The
        // live caller additionally requires a clear native final, matching scope,
        // active foreground and a pinned tab. The browser's own dirty-page
        // dialog and the last-tab guard remain in control.
        internal Item SelectedTabToClose(string raw,string activeBrowser) {
            if(String.IsNullOrWhiteSpace(raw)||raw.Length>160||BrowserLabel(activeBrowser)=="")return null;
            string q=Clean(raw);
            bool ask=q.StartsWith("could you ",StringComparison.Ordinal)||q.StartsWith("would you ",StringComparison.Ordinal)||q.StartsWith("can you ",StringComparison.Ordinal);
            if(q.IndexOf('?')>=0 && (!ask || EnglishRequest.BareQuestion(raw)))return null;
            if(ask)q=q.Substring(q.IndexOf("you ",StringComparison.Ordinal)+4);
            q=q.TrimEnd('.','!','?');
            var m=Regex.Match(q,@"\A(?:please )?close (?:out )?(?:(?:(?:my|the|this) )?(?:(?:active|selected|current) )?(?:"+BrowserWord+@" )?tab|the tab i(?:'m| am) on)(?: "+InBrowser+@")?(?: please)?\z");
            if(!m.Success||m.Groups["browser"].Captures.Count>1)return null;
            string requested=BrowserId(m.Groups["browser"].Value);
            return requested!=""&&requested!=activeBrowser?null:new Item(Kind.CloseTab,"Close this tab","Close the selected browser tab","\uE711",activeBrowser);
        }
        Item BrowserRequest(string q) {
            Item named;if(namedTabs.TryGetValue(q,out named))return named;
            if(q.Contains("tab")) {
                var m=Regex.Match(q,@"\A(?:"+InBrowser+@",? )?(?:(?:open|create|start|give me|can i get) (?:(?:a )?(?:new|fresh)|another|a)|(?:a )?new) (?:"+BrowserWord+@" |browser )?tab(?: "+InBrowser+@")?(?: for me)?\z");
                if(m.Success && m.Groups["browser"].Captures.Count<=1) {
                    var id=BrowserId(m.Groups["browser"].Value);
                    return Items.FirstOrDefault(x=>x.Kind==Kind.NewTab && x.Path==id);
                }
                m=Regex.Match(q,@"\Aclose (?:out )?(?:this one tab|the tab i(?:'m| am) on|(?:the |this |my )?(?:(?:current|active) )?(?:"+BrowserWord+@" )?tab)(?: "+InBrowser+@")?\z");
                if(m.Success && m.Groups["browser"].Captures.Count<=1)
                    return m.Groups["browser"].Success ? new Item(Kind.CloseTab,"Close this tab","Ask before closing","\uE711",BrowserId(m.Groups["browser"].Value)) : Commands["close this tab"];
            }
            string browser;
            bool newTab;var subject=SiteRequest(q,out browser,out newTab);
            if(subject==q)return null;
            var site=Known(subject);
            if(site==null && !subject.StartsWith("open ",StringComparison.Ordinal))site=Known("open "+subject);
            if(site==null || site.Kind!=Kind.Website)return null;
            var resolved=site.InBrowser(browser);return newTab?resolved.InNewTab():resolved;
        }
    }
}
