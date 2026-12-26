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
        // Frozen open-request forms, rebinding the labels to inert fixture identities.
        foreach(bool appFirst in new[]{true,false}){
            var choices=new NavigationLexicon();
            if(appFirst)choices.Add("a:cedar","Cedar",false);
            choices.Add("s:cedar","CEDAR",true);
            if(!appFirst)choices.Add("a:cedar","Cedar",false);
            choices.Browser("fixture","Sail");
            foreach(string words in new[]{"open Cedar","launch cedar","open Cedar app"}){
                var local=choices.Parse(words);
                Count(local!=null && local.Id=="a:cedar" && !local.Site,words);
            }
            foreach(string words in new[]{"open Cedar website","take me to cedar","open Cedar in Sail","please open Cedar in a new tab"}){
                var site=choices.Parse(words);
                Count(site!=null && site.Id=="s:cedar" && site.Site &&
                      site.NewTab==words.EndsWith("tab") && site.Browser==(words.EndsWith("Sail")?"fixture":""),words);
            }
            Count(choices.Parse("open Cedar app in Sail")==null,"conflicting targets");
        }
        var single=new NavigationLexicon();
        single.Add("s:bluecedar","BlueCedar",true);
        var once=single.Parse("open blue cedar again");
        Count(once!=null && once.Id=="s:bluecedar" && !once.NewTab,"named retry preserves website");
        Count(single.Parse("open blue cedar app")==null && single.Parse("open blue cedar or mercury")==null &&
              single.Parse("open blue cedar no cancel")==null && single.Parse("open blue cedar in Sail")==null,
              "missing app or browser, alternatives and withdrawal cannot retarget");
        single.AddAlias("a:one","luna",false);single.AddAlias("a:two","luna",false);
        Count(single.Parse("open Luna")==null && single.Ambiguous("luna"),"two aliases cannot nominate one app");
        single.AddAlias("a:other","bluecedar",false);
        Count(single.Parse("open BlueCedar")==null,"unrelated alias cannot impersonate a service");
        // A catalog name can end with a role word. Rephrasing an alias must never
        // silently switch to a shorter, unrelated target.
        foreach(bool longerFirst in new[]{false,true}) {
            var collision=new NavigationLexicon();
            if(longerFirst)collision.Add("a:cedar app","Cedar App",false);
            collision.Add("a:cedar","Cedar",false);
            if(!longerFirst)collision.Add("a:cedar app","Cedar App",false);
            collision.AddAlias("a:cedar app","Tide",false);
            var requested=collision.Parse("open Tide");
            Count(requested!=null && requested.Id=="a:cedar app","unambiguous alias");
            Count(collision.Parse("open Cedar App")==null && collision.Ambiguous("cedar app"),
                  "literal name versus role qualifier conflict");
            Count(!requested.SameDestination(collision.Parse("open cedar")) &&
                  !requested.SameDestination(collision.Parse("open cedar app")),
                  "canonical text cannot substitute another target");
            collision.Add("s:cedar","Cedar",true);
            collision.Add("s:cedar website","Cedar Website",true);
            Count(collision.Parse("open cedar website")==null &&
                  collision.Parse("open cedar website again")==null &&
                  collision.Ambiguous("cedar website again") &&
                  collision.Parse("go to cedar website")==null &&
                  collision.Parse("take me to cedar website")==null,"no retry through qualifier conflict");
        }
        var sole=new NavigationLexicon();
        sole.Add("a:solo app","Solo App",false);
        sole.Add("s:bay again","Bay Again",true);
        Count(!sole.Ambiguous("bay again") && sole.Parse("open Bay Again").Id=="s:bay again",
            "an entire registered name wins over retry syntax");
        var longName=sole.Parse("open Solo App");
        Count(longName!=null && longName.Id=="a:solo app","literal app name without a shorter candidate");
        sole.Add("s:bay","Bay",true);sole.Browser("sail","Sail");
        Count(sole.Parse("open Bay?!")==null && sole.Parse("open Bay? please")==null,
              "preserve declined questions through punctuation and courtesy");
        var plain=sole.Parse("open Bay");
        Count(plain!=null && plain.SameDestination(sole.Parse("take me to Bay")) &&
              !plain.SameDestination(sole.Parse("open Bay in Sail")) &&
              !plain.SameDestination(sole.Parse("open Bay in a new tab")),"preserve browser and tab identity");
        Console.WriteLine(count+" compositional navigation checks passed");return 0;
    }
}
