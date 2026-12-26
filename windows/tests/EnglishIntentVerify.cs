using System;
using System.Threading;
using Batto;

// No installed applications, web lookups, local model, microphone or dispatch.
internal static class EnglishIntentVerify {
    static int total,failed;
    static readonly NamedChoice[] choices={
        new NamedChoice("local",NamedRole.App,"Blue Orchard","Sky Lamp"),
        new NamedChoice("web",NamedRole.Site,"Cedar Bay","Sea Glass"),
        new NamedChoice("twin-app",NamedRole.App,"Harbor",""),
        new NamedChoice("twin-site",NamedRole.Site,"Harbor",""),
        new NamedChoice("paper",NamedRole.App,"Paper Kite",""),
        new NamedChoice("kite",NamedRole.App,"Kite Paper","")
    };
    static LocalIntentFrame Resolve(string phrase) {
        return LocalIntentResolver.Resolve(phrase,choices,null,CancellationToken.None);
    }
    static void Check(bool ok,string message) {
        total++;if(!ok){failed++;Console.WriteLine("FAIL "+message);}
    }
    static void Target(string phrase,string id) {
        var a=Resolve(phrase);
        Check(a.Advice==IntentAdvice.Review && a.Operation==LocalOperation.Open && a.Id==id && !a.FromRanker,
            phrase+" => "+a.Advice+" "+a.Id+" expected "+id);
    }
    static void Refuse(string phrase) {
        var a=Resolve(phrase);
        Check(a.Advice!=IntentAdvice.Review && a.ScrollStep==0 && a.Id=="",
            phrase+" => "+a.Operation+" "+a.Id+" "+a.ScrollStep);
    }
    static void Names() {
        Target("open Blue Orchard","local");
        Target("Could you open Sky Lamp?","local");
        Target("would you please visit cedar bay?","web");
        Target("please, take me to sea glass","web");
        Target("visit Harbor","twin-site");
        Target("go to Harbor","twin-site");
        Target("bring up Harbor app","twin-app");
        Target("restore Harbor","twin-app");
        Target("open paper kite","paper");
        Target("launch kite paper","kite");
        Target("would you bring Sky Lamp up","local");
        Target("open orchard blue","local");
        Target("show me Cedar Bay, please.","web");
        Target("I’d like you to open Blue Orchard.","local");
        Check(Resolve("open Harbor").Advice==IntentAdvice.Clarify,"ambiguous twin");
        foreach(var s in new[]{"go to Blue Orchard","visit Sky Lamp","take me to orchard blue",
            "visit Blue Orchard app","restore Cedar Bay","restore Harbor website","open Cedar Bay?",
            "open Sky Lamp?!","close Sky Lamp?","close Orchard Blue","close blueorchard",
            "would you mind not opening Blue Orchard?","I heard open Cedar Bay","open Blue Orchard or Harbor",
            "open Cedar Bay, then close Harbor","do not open Blue Orchard","please don't open Cedar Bay",
            "if possible don't open Sky Lamp","type open Blue Orchard","open Cedar Bay in Unknown",
            "open Blue Orchard dot example","launch Blue Orchard. Stop.","open Sky Lamp actually close it",
            "open Harbor app website","open Blue Orchard\n","open Blue Orchard!?"})Refuse(s);
        var close=Resolve("close Blue Orchard");
        Check(close.Operation==LocalOperation.Close && close.Advice==IntentAdvice.Review && close.Id=="local","explicit guarded close");
        // Internal words and particles are part of a name. Command structure
        // may be stripped only at an actual request boundary.
        foreach(string bad in new[]{"open Blue my Orchard","open Blue up Orchard","open the app Blue app Orchard",
            "open to Blue Orchard","visit Sea the Glass","open Blue Orchard at","open Paper Kite app website"})
            Refuse(bad);
        var named=new[]{new NamedChoice("look",NamedRole.App,"Look",""),
                       new NamedChoice("lookup",NamedRole.App,"Look Up","")};
        Check(LocalIntentResolver.Resolve("open Look Up",named,null,CancellationToken.None).Id=="lookup",
              "preserve a name ending in Up");
        var shelf=new[]{
            new NamedChoice("north",NamedRole.App,"North",""),
            new NamedChoice("up",NamedRole.App,"Up North",""),
            new NamedChoice("bay",NamedRole.App,"Bay",""),
            new NamedChoice("the",NamedRole.App,"The Bay",""),
            new NamedChoice("light",NamedRole.Site,"Light","")};
        foreach(string prefix in new[]{"open ","could you open ","please open "}) {
            Check(LocalIntentResolver.Resolve(prefix+"Up North",shelf,null,CancellationToken.None).Id=="up",
                  "prefix belongs to full title "+prefix);
            Check(LocalIntentResolver.Resolve(prefix+"The Bay",shelf,null,CancellationToken.None).Id=="the",
                  "article belongs to full title "+prefix);
            Check(LocalIntentResolver.Resolve(prefix+"up Light",shelf,null,CancellationToken.None).Id=="light",
                  "structural up with no longer title "+prefix);
        }
        int calls=0;
        LocalIntentResolver.Rank rank=(s,labels,token)=>{calls++;return 0;};
        foreach(var phrase in new[]{"visit Blue Orchrd app","open the app for reading?","do not open the app for notes",
                                    "close Blew Orchard","open the app for notes or games"})
            Check(LocalIntentResolver.Resolve(phrase,choices,rank,CancellationToken.None).Advice!=IntentAdvice.Review,
                "unsafe ranker input "+phrase);
        Check(calls==0,"no ranking on negative or conflicting requests");
        Check(LocalIntentResolver.Resolve("open Blue Orchard",choices,rank,new CancellationToken(true)).Advice==IntentAdvice.None,
            "cancelled turn");
    }
    static void Motion(string words,int step) {
        var intent=Resolve(words);
        Check(intent.Advice==IntentAdvice.Review && intent.Operation==LocalOperation.Scroll &&
            intent.Id=="" && intent.ScrollStep==step && !intent.FromRanker,
            words+" => "+intent.Advice+" "+intent.ScrollStep+", expected "+step);
    }
    static void Movement() {
        foreach(int sign in new[]{-1,1}) {
            string d=sign<0?"up":"down";
            foreach(var q in new[]{"scroll "+d+" a tiny bit","scroll a little bit further "+d,
                "could you please scroll the page "+d+" slightly?","nudge this page "+d,
                "move the page a bit "+d,"scroll just a tad "+d,
                "would you mind scrolling "+d+" a little?","scroll "+d+" a wee bit, please"})
                Motion(q,sign);
            foreach(var q in new[]{"scroll "+d+"wards","scroll further "+d,"scroll "+d+" a full page",
                "scroll one page "+d,"scroll "+d+" by half a page","page "+d,
                "could you go half a page "+d+"?","move this page "+d,"scroll "+d+" half a page",
                "scroll half a page "+d,"please, scroll "+d+" a page"})
                Motion(q,2*sign);
            foreach(var q in new[]{"scroll "+d+" "+d, "scroll the "+d+" this", "scroll slightly "+d+" a page",
                 "scroll "+d+" a bit a page","scroll "+d+" little little", "scroll "+d+"?",
                 "scroll "+d+" a page or two","scroll "+d+" and open Harbor","scroll "+d+" three pages",
                 "someone said scroll "+d,"why did you scroll "+d+"?","scroll "+d+" not now",
                 "scroll "+d+" in reports","move this window "+d,"scroll "+d+" half a page more",
                 "send scroll "+d,"scroll "+d+" if possible","scroll "+d+" in the other tab"})Refuse(q);
        }
        Motion("please scroll a bit higher",-1);
        Motion("could you scroll a little lower?",1);
        foreach(string q in new[]{"scroll a little","scroll","scroll a bit","scroll this page"})
            Check(Resolve(q).Advice==IntentAdvice.Clarify,"missing direction "+q);
        foreach(string q in new[]{"scroll down up","scroll up or down","do not scroll up",
            "scroll up instead of down","scroll horizontally","scroll halfway","scroll to the right",
            "the button says scroll down","what happens if I scroll down?","don't scroll down",
            "scroll a page a bit down","scroll up a little down","turn the page down","go lower prices",
            "type scroll up","scroll to the next page","scroll two lines down"})Refuse(q);
    }
    static int Main() {
        Names();Movement();
        Console.WriteLine("English intent checks {0}, failed {1}",total,failed);
        return failed==0?0:1;
    }
}
