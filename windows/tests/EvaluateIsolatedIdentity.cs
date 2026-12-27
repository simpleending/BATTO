using Batto;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal static partial class FunctionEvaluations {
    // Lexical and metadata checks only. Never open a model, window or editor.
    static void IdentityBoundaries() {
        var drive=BindDecision<Func<string,bool>>(typeof(LocalModels),"DrivePath");
        var named=BindDecision<Func<string,bool>>(typeof(LocalModels),"NamedTrial");
        var same=BindDecision<Func<string,string,bool>>(typeof(NamedWindowPresentation),"SameFile");
        var digest=BindDecision<Func<string,string>>(typeof(ReviewField),"Digest");
        int[] ordinary={1,2,4,16,32,128,256};
        int[] withheld={1024,4096,262144,4194304};
        for(int n=0;n<128;n++)
        for(int blocked=0;blocked<16;blocked++){
            int mask=0;
            for(int i=0;i<ordinary.Length;i++)if((n&(1<<i))!=0)mask|=ordinary[i];
            for(int i=0;i<withheld.Length;i++)if((blocked&(1<<i))!=0)mask|=withheld[i];
            Check("LocalModels.AvailableAttributes",Key(mask),blocked==0,()=>LocalModels.AvailableAttributes((FileAttributes)mask));
        }
        foreach(char letter in "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz")
        foreach(string sep in new[]{"/","\\"})
        for(int n=1;n<=3;n++){
            string item=letter+"sample"+n,root=letter+":"+sep;
            foreach(string path in new[]{root+item,root+item+sep+"item.gguf"})
                Check("LocalModels.DrivePath",Key(path),true,()=>drive(path));
            foreach(string path in new[]{letter+":"+item+sep+"sub",root+item+":alternate","0:"+sep+item,
                letter+sep+item," "+root+item,sep+sep+item})
                Check("LocalModels.DrivePath",Key(path),false,()=>drive(path));
        }
        const string file="Ternary-Bonsai-2-2B-Q2_0.gguf";
        for(int n=1;n<=160;n++){
            string root=@"R:\Synthetic"+n+@"\",leaf="Model-"+n+".exe",path=root+leaf;
            foreach(string candidate in new[]{file,file.ToUpperInvariant(),file.ToLowerInvariant()})
                Check("LocalModels.NamedTrial",Key(root+candidate),true,()=>named(root+candidate));
            foreach(string candidate in new[]{file+".bak",file+@"\other.gguf",file.Replace("Q2","Q3"),"Copy-"+file,file+" "})
                Check("LocalModels.NamedTrial",Key(root+candidate),false,()=>named(root+candidate));
            foreach(string other in new[]{path,path.ToUpperInvariant(),root+@".\"+leaf,root+@"Child\..\"+leaf})
                Check("NamedWindowPresentation.SameFile",Key(path,other),true,()=>same(path,other));
            foreach(string other in new[]{root+@"Child\"+leaf,leaf,path+".bak",path.Replace("R:","S:")})
                Check("NamedWindowPresentation.SameFile",Key(path,other),false,()=>same(path,other));
        }
        using(var provider=SHA256.Create())
        foreach(string sample in new[]{"plain"," leading","line\r\ntwo","a\0b","e\u0301","\u00e9","\U0001F9ED","a\u200db"})
        for(int n=0;n<192;n++){
            var text=sample+new string('x',n);
            var expected=Convert.ToBase64String(provider.ComputeHash(Encoding.Unicode.GetBytes(text)));
            Check("ReviewField.Digest",Key(Convert.ToBase64String(Encoding.Unicode.GetBytes(text))),expected,()=>digest(text));
        }
    }
}
