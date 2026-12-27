using Batto;
using System;
using System.IO;

internal static partial class FunctionEvaluations {
    const string ExplicitHost="BrowserLaunchPlan.Host(Catalog,String)";
    const string WithDefault="BrowserLaunchPlan.Host(Catalog,String,Func`1)";
    static void BrowserHosts() {
        string[] names={"Chrome","Edge","Firefox","Brave"};
        string[] ids={"chrome","msedge","firefox","brave"};
        string[] places={"","Portable","Managed","Personal"};
        // Each browser is absent or in one of three distinct synthetic paths.
        // Never call the operating system's association lookup or dispatch.
        for(int layout=0;layout<256;layout++) {
            var catalog=new Catalog(new StringReader("2|scroll down\n-2|scroll up"));
            var apps=new Item[4];
            for(int i=0;i<4;i++) {
                int place=(layout>>(2*i))&3;
                if(place==0)continue;
                string path=@"X:\Fixture\"+places[place]+@"\"+ids[i]+".exe";
                apps[i]=new Item(Kind.App,names[i],"","",path);
                catalog.Items.Add(apps[i]);
            }
            foreach(string id in ids) {
                var expected=apps[Array.IndexOf(ids,id)];
                if(Catalog.BrowserLabel(id)=="")throw new Exception("No explicit fixture browser");
                Check(ExplicitHost,Key(layout,id),expected,()=>BrowserLaunchPlan.Host(catalog,id));
                Check(WithDefault,Key(layout,id,"no lookup"),expected,
                    ()=>BrowserLaunchPlan.Host(catalog,id,()=>{throw new InvalidOperationException("Explicit browser replaced");}));
            }
            foreach(string origin in new[]{"","editor"}) {
                foreach(string path in new string[]{null,"","  ",@"X:\Fixture\Unknown\chrome.exe"}) {
                    Check(WithDefault,Key(layout,origin,path),true,()=>{
                        int calls=0;
                        var app=BrowserLaunchPlan.Host(catalog,origin,()=>{calls++;return path;});
                        return app==null && calls==1;
                    });
                }
                foreach(var app in apps)if(app!=null) {
                    foreach(string path in new[]{app.Path,app.Path.ToUpperInvariant()}) {
                        Check(WithDefault,Key(layout,origin,path),true,()=>{
                            int calls=0;
                            var picked=BrowserLaunchPlan.Host(catalog,origin,()=>{calls++;return path;});
                            return Object.ReferenceEquals(picked,app) && calls==1;
                        });
                    }
                }
            }
        }
    }
}
