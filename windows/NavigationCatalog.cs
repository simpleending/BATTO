using System;
using System.Collections.Generic;

namespace Batto {
    sealed partial class Catalog {
        NavigationLexicon navigation;
        int navigationRevision=-1;

        internal NavigationLexicon NavigationVocabulary() {
            if(navigation!=null && AliasRevision==navigationRevision)return navigation;
            var next=new NavigationLexicon();
            foreach(var item in Items) {
                if((item.Kind!=Kind.Website && item.Kind!=Kind.App)||!CanOpen(item))continue;
                bool site=item.Kind==Kind.Website;
                string id=(site?"s:":"a:")+Clean(item.Name);
                next.Add(id,item.Name,site);
                next.AddAlias(id,item.Alias,site);
                if(site) {
                    Uri root;
                    if(Uri.TryCreate(item.Path,UriKind.Absolute,out root) && root.Scheme==Uri.UriSchemeHttps &&
                       root.AbsolutePath=="/" && root.Query=="" && root.Fragment=="" && root.UserInfo=="") {
                        // A site label comes only from this catalog row, never a suffix
                        // guess. A nested path sharing the same domain cannot claim it.
                        string host=root.IdnHost;
                        if(host.StartsWith("www.",StringComparison.Ordinal))host=host.Substring(4);
                        next.AddAlias(id,host.Replace("."," dot "),true);
                    }
                }
                if(!site) {
                    string browser=BrowserId(item.Name);
                    if(browser=="")continue;
                    next.Browser(browser,item.Name);
                    string full=browser=="chrome"?"Google Chrome":browser=="msedge"?"Microsoft Edge":
                        browser=="firefox"?"Mozilla Firefox":"Brave Browser";
                    next.Browser(browser,full);
                    next.AddAlias(id,full,false);
                }
            }
            navigationRevision=AliasRevision;
            return navigation=next;
        }
        internal static string BrowserFromName(string name){return BrowserId(name);}
        internal static string NavigationKey(NavigationLexicon.Result r) {
            if(r==null)return "";
            string scope=r.Browser==""?"":" in "+Clean(BrowserLabel(r.Browser));
            if(r.Id=="")return "open a new tab"+scope;
            string qualifier=r.QualifySite && !r.NewTab && scope=="" ? " website" : "";
            return (r.NewTab?"open a new ":"open ")+r.Id.Substring(2)+qualifier+(r.NewTab?" tab":"")+scope;
        }
        Item SemanticNavigation(string phrase) {
            var r=NavigationVocabulary().Parse(phrase);if(r==null)return null;
            if(r.Id=="") {
                foreach(var i in Items)if(i.Kind==Kind.NewTab&&i.Path==r.Browser)return i;
                return null;
            }
            Item selected=null;
            foreach(var i in Items) {
                if(i.Kind!=(r.Site?Kind.Website:Kind.App)||Clean(i.Name)!=r.Id.Substring(2))continue;
                if(selected!=null)return null;
                selected=i;
            }
            if(selected==null)return null;
            var item=r.Browser==""?selected:selected.InBrowser(r.Browser);
            if(r.Site&&r.NewTab)item=item.InNewTab();
            return CanOpen(item)?item:null;
        }
    }
}
