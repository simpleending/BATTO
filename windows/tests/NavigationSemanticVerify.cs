using System;
using Batto;
class NavigationSemanticVerify {
    static int count;
    static void Count(bool ok,string name){if(!ok)throw new InvalidOperationException(name);count++;}
    static int Main(){return Run();}
    internal static int Run(){
        var lex=new NavigationLexicon();
        lex.Add("youtube","YouTube",true);lex.Add("wiki","Wikipedia",true);lex.Add("git","GitHub",true);lex.Add("calc","Calculator",false);
        lex.Add("code","Visual Studio Code",false);lex.Add("web","Case Study",true);lex.Browser("chrome","Chrome");lex.Browser("chrome","Google Chrome");
        lex.Browser("msedge","Microsoft Edge");lex.Browser("brave","Brave");
        Action<string,string,string,bool> expect=(words,id,br,nt)=>{
            var hit=lex.Parse(words);Count(hit!=null&&hit.Id==id&&hit.Browser==br&&hit.NewTab==nt,words);
        };
        expect("new tab YouTube","youtube","",true);expect("new YouTube tab","youtube","",true);
        expect("go to YouTube","youtube","",false);expect("Could you take me to Wikipedia?","wiki","",false);
        expect("Open Git Hub in a fresh tab please","git","",true);
        expect("In Chrome, could you visit Wikipedia?","wiki","chrome",false);
        expect("new Google Chrome tab for Case Study","web","chrome",true);
        expect("please give me a fresh tab for YouTube in Brave","youtube","brave",true);
        expect("pull up visual studio code","code","",false);expect("start calculator","calc","",false);
        expect("You Tube in a new tab","youtube","",true);expect("Load GitHub in Microsoft Edge","git","msedge",false);
        expect("open a new tab","", "",true);expect("head to GitHub","git","",false);
        foreach(string bad in new[]{"you","Go to you","open you tub","I went to YouTube","YouTube","do not open YouTube",
            "don't open YouTube","never go to GitHub","open YouTube or GitHub","open YouTube then leave","new tab YouTube and open calculator",
            "no, new tab YouTube","cancel","stop","yes","open a tab for","take me to","new GitHub",
            "I heard him say open YouTube","she asked could you visit YouTube","open YouTube?","show me the password",
            "open http://example.com","open YouTube dot evil","open YouTube in Safari","open YouTube in Chrome in Brave",
            "go to Calculator","open calculator in Brave","put YouTube in my message","close that tab","open YouTube\ncancel",
            "can you explain Go to YouTube","open unknown tab","open Git Hub and YouTube","another person visited YouTube",
            "create Calculator","please open a tab for a new tab","open YouTube while closing my document","go to YouTube; stop",
            "start powershell","sudo open YouTube","a tab","what if I open YouTube","open YоuTube","YouTube politics",
            "new tab for GoobTube","can you tell me what GitHub is","open my passwords","open YouTube if the stream is on"}){
            Count(lex.Parse(bad)==null,"unexpected accepted: "+bad);
        }
        // None of these fictitious catalog labels appeared in any phrase table.
        foreach(string name in new[]{"Copper Finch","River Glass","Cobalt Book","Nimbus Tree","Maple Lake"}){
            lex.Add(name,name,true);
            expect("Go to "+name,name,"",false);expect("new tab "+name,name,"",true);
            expect("open another "+name+" tab in Brave",name,"brave",true);
            expect(name+" in a fresh tab",name,"",true);expect("visit "+name+" in Google Chrome",name,"chrome",false);
        }
        lex.Add("col1","Sky Lab",true);lex.Add("col2","Skylab",false);
        Count(lex.Parse("open sky lab")==null,"ambiguous catalog alias");
        Console.WriteLine(count+" compositional navigation checks passed");return 0;
    }
}
