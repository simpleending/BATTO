using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Batto {
    // Speech resolves only to a catalog Item. No verbal text becomes a command line.
    internal sealed class BrowserLaunchPlan {
        internal readonly bool NewTab;
        internal readonly string Browser,Url;
        readonly ProcessStartInfo info;
        BrowserLaunchPlan(ProcessStartInfo start,bool newTab,string browser,string url) {
            info=start;NewTab=newTab;Browser=browser;Url=url;
        }
        internal ProcessStartInfo StartInfo {get{return info;}}
        internal void Dispatch(Action<BrowserLaunchPlan> launch){if(launch==null)throw new ArgumentNullException("launch");launch(this);}
        [DllImport("shlwapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int AssocQueryStringW(uint flags,uint kind,string association,string verb,
            StringBuilder result,ref uint length);
        static string HttpsHandler() {
            const uint IsProtocol=0x1000, Executable=2;
            var path=new StringBuilder(32768);
            uint length=(uint)path.Capacity;
            try {
                return AssocQueryStringW(IsProtocol,Executable,"https","open",path,ref length)==0 ? path.ToString() : null;
            } catch(DllNotFoundException){return null;}
              catch(EntryPointNotFoundException){return null;}
        }
        internal static Item Host(Catalog c,string app) {
            return Host(c,app,HttpsHandler);
        }
        // The association can only select an existing catalog entry. Never
        // execute the registry command, its arguments or an unknown handler.
        internal static Item Host(Catalog c,string app,Func<string> defaultHandler) {
            if(Catalog.BrowserLabel(app)!="")return c.BrowserApp(app);
            string path=defaultHandler();
            if(String.IsNullOrWhiteSpace(path))return null;
            Item match=null;
            foreach(var item in c.Items) {
                if(item.Kind!=Kind.App || Catalog.BrowserFromName(item.Name)=="" ||
                   !String.Equals(item.Path,path,StringComparison.OrdinalIgnoreCase))continue;
                if(match!=null)return null;
                match=item;
            }
            return match;
        }
        internal static BrowserLaunchPlan Resolve(Catalog c,Item item,string originalApp) {
            if(c==null||!c.CanOpen(item))return null;
            string requested=item.Kind==Kind.NewTab && item.Path!="" ? item.Path : item.Browser;
            var host=item.Kind==Kind.App?item:Host(c,requested??originalApp);
            if(host==null)return null;
            bool newTab=item.Kind==Kind.NewTab || item.RequiresNewTab;
            string url=host==item?"":item.Kind==Kind.NewTab?"about:blank":item.Path;
            string browser=host==item?"":Catalog.BrowserFromName(host.Name);
            if(host!=item && browser=="")return null;
            if(item.RequiresNewTab) {
                Uri u;
                if((item.Kind!=Kind.Website&&item.Kind!=Kind.Address) || !Uri.TryCreate(url,UriKind.Absolute,out u) || u.Scheme!=Uri.UriSchemeHttps ||
                   u.UserInfo!="" || url.IndexOfAny(new[]{' ','"','\r','\n','\t'})>=0)return null;
            }
            // Chromium appends positional URLs by default when already running. It
            // does not provide a --new-tab switch. Never supply --same-tab etc.
            // Firefox exposes an explicit -new-tab <URI>. Only validated URLs enter here.
            string args=browser=="firefox"&&newTab?"-new-tab "+url:url;
            var start=new ProcessStartInfo(host.Path,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(host.Path)};
            return new BrowserLaunchPlan(start,newTab,browser,url);
        }
    }
}
