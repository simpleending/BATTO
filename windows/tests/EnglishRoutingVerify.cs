using System;
using System.IO;
using System.Globalization;
using Batto;

// Build this test as its own entry point with Navigation and PublicRoots.
// This constructor exists only in the test. Never read the installed app catalog.
namespace Batto {
    sealed partial class Catalog {
        internal Catalog(TextReader gestures) {
            string line;
            while((line=gestures.ReadLine())!=null) {
                var p=line.Split('|');
                for(int i=1;i<p.Length;i++)Gestures.Add(p[i],int.Parse(p[0],CultureInfo.InvariantCulture));
            }
            Commands["focus reply"]=new Item(Kind.Focus,"Focus reply","","");
            Commands["close this tab"]=new Item(Kind.CloseTab,"Close this tab","","");
            Items.Add(new Item(Kind.NewTab,"New tab","","",""));
        }
    }
}

// Only in-memory descriptions and arithmetic. No inventory, controls or dispatcher.
internal static class EnglishRoutingVerify {
    static int tests,errors;
    static void Check(bool ok,string name) {
        tests++;
        if(!ok) {errors++;Console.WriteLine("FAIL "+name);}
    }
    static void Panes() {
        foreach(int sign in new[]{-1,1}) {
            string word=sign<0?"up":"down";
            var page=PaneRequest.Parse("scroll "+word+" one page");
            var half=PaneRequest.Parse("scroll "+word+" half a page");
            Check(page!=null && page.Direction==sign && page.Name=="" && page.Goal(50,20)==50+sign*25,"whole page "+word);
            Check(half!=null && half.Direction==sign && half.Goal(50,20)==50+sign*12.5,"half page "+word);
            var named=PaneRequest.Parse("scroll "+word+" in reports");
            Check(named!=null && named.Name=="reports" && named.Goal(50,20)==50+sign*25,"preserve pane "+word);
            Check(PaneRequest.Parse("scroll "+word+" two pages")==null,"unsupported count "+word);
            Check(PaneRequest.Parse("scroll "+word+" one page then close")==null,"compound "+word);
        }
    }
    static void ScrollPlans() {
        foreach(int sign in new[]{-1,1}) {
            string d=sign<0?"up":"down";
            foreach(string amount in new[]{"one full page","half a page","a tiny bit","slightly","a little bit"}) {
                string request="Could you scroll "+amount+" "+d+"?";
                var frame=EnglishRequest.Scroll(EnglishRequest.Body(request));
                var item=Voice.MovementItem(frame);
                bool whole=amount=="one full page",half=amount=="half a page";
                Check(item!=null && item.Kind==Kind.Scroll && item.Step==sign*(half||whole?2:1),request);
                if(item==null)continue;
                string suffix=whole?" one page":half?" half a page":" a little";
                Check(Voice.ScrollPrompt(item)=="Scroll "+d+suffix+"?","display "+request);
                if(!whole&&!half)Check(item.Guide==null,"small step "+d);
                else {
                    var pane=item.Guide==null?null:PaneRequest.Parse(item.Guide.Text);
                    Check(pane!=null && pane.Direction==sign && pane.Name=="" &&
                        pane.Goal(50,20)==50+sign*(half?12.5:25),"committed amount "+request);
                }
            }
            foreach(string phrase in new[]{"one page "+d,"page "+d,"scroll "+d+" a page",d+" one page"}) {
                var old=Catalog.Gesture(phrase,sign*2);
                Check(old.Guide!=null && PaneRequest.Parse(old.Guide.Text).Goal(50,20)==50+sign*25,"full page "+phrase);
            }
            Check(Catalog.Gesture("scroll the page "+d,sign*2).Guide==null,"target noun alone is not a distance");
        }
        Check(Voice.MovementItem(EnglishRequest.Scroll("scroll a bit"))==null,"never bind a missing direction");
        Check(Catalog.Gesture("again",3).RepeatAmount && Catalog.Gesture("one more page",3).ExplicitPage,
              "repeat and page follow-ups remain bound");
    }
    static void Mood(Catalog catalog) {
        foreach(string q in new[]{"scroll up?","scroll down? please","again?!","focus reply?",
                "close this tab?","close this tab?!","scroll a little down?","open a new tab?"}) {
            Check(catalog.Exact(q)==null,"bare exact "+q);
            Check(Listening.ResolveFinal(catalog,q)==null,"bare final "+q);
            Check(SpokenIntents.Resolve(catalog,new Transcript(q,true)).Item==null,"bare spoken "+q);
        }
        foreach(string q in new[]{"again?","repeat that?","next tab?!","only this app?","scroll to bottom?",
                "scroll down half a page?","go back?","show grid?","focus reply?","switch to tab two?"})
            Check(Guided.Parse(q)==null,"bare guide "+q);
        foreach(string q in new[]{"close this tab?!","close this tab?.","close this tab?"})
            Check(catalog.SelectedTabToClose(q,"chrome")==null,"bare tab "+q);
        Check(catalog.SelectedTabToClose("Could you close this tab?","chrome")!=null,"requested tab");
        foreach(string q in new[]{"Could you scroll down?","Can you please scroll up?","please scroll up",
                "focus reply!","Could you focus reply?","again","scroll down."})
            Check(catalog.Exact(q)!=null,"direct "+q);
        foreach(string q in new[]{"Could you go back?","Would you show grid?","what can I say here?",
                "what does this do?","what is that?","repeat that","scroll to bottom"})
            Check(Guided.Parse(q)!=null,"requested guide "+q);
        Check(LiteralDraft.Payload("type Could you go back?")=="Could you go back?","literal question");
        var requested=catalog.Search("Could you scroll down?");
        Check(requested.Count==1 && requested[0].Kind==Kind.Scroll && requested[0].Step==2,"typed polite scroll");
        Check(catalog.Search("scroll down?").Count==0,"no typed gesture on bare question");
        foreach(string phrase in new[]{"could you scroll up?","what can I say?","type Can you hear me?",
                "draft a reply saying Shall we meet?","search the web for Why do rainbows form?",
                "https://example.org/Find?q=ABC?","next tab","help here?"})
            Check(!catalog.NeedsClarification(phrase),"preserve typed "+phrase);
        var unrelated=new Item(Kind.Focus,"Other","","");
        foreach(string phrase in new[]{"type Shall we meet?","scroll down?","again?","close this tab?!",
                "show me an app?","focus reply?","https://example.org/Find?q=ABC?"})
            Check(catalog.NeedsClarification(phrase,unrelated),"no unrelated default "+phrase);
        foreach(string phrase in new[]{"scroll down?","again?","close this tab?!","show me an app?","focus reply?"})
            Check(catalog.NeedsClarification(phrase),"clarify typed "+phrase);
    }
    static void ModelBoundary() {
        foreach(string q in new[]{"should i scroll down","i heard scroll down","the button says scroll up",
                "we should scroll up","how do i focus the reply box","if i scroll up","when i scroll down",
                "could you explain how to scroll up","i was told to scroll down","can i scroll down",
                "why did the page scroll down","do you know how to focus the reply box",
                "scroll down two pages","scroll up and down","scroll down half a page a little",
                "scroll the page down 200 pixels","scroll the page up or down","scroll up down"}) {
            Check(!Intent.Eligible(q),"no general suggestion "+q);
            Check(!Needle.Eligible(q),"no navigation suggestion "+q);
        }
        Check(Needle.Match("can you move the page down a bit","scroll_down")=="scroll down a little","retain small step");
        Check(Needle.Match("put the cursor in the reply field","reply_box")=="focus composer","retain requested field");
        foreach(string q in new[]{"put the cursor in the reply field","could you focus the search box",
                "take me to my calendar","find the settings button","open my drawing tool"})
            Check(Intent.Eligible(q),"retain general suggestion "+q);
    }
    static void TargetNames() {
        foreach(bool backwards in new[]{false,true}) {
            var lex=new NavigationLexicon();
            var names=new[]{"Look","Look Up","North","Up North","Bay","The Bay","Lane","Lane Now"};
            if(backwards)Array.Reverse(names);
            foreach(string name in names)lex.Add(name,name,false);
            foreach(string name in names)
                foreach(string form in new[]{"open {0}","could you open {0}?","start {0} please","launch {0}"}) {
                    string phrase=String.Format(form,name);
                    var result=lex.Parse(phrase);
                    Check(result!=null && result.Id==name,"retain full name "+phrase);
                }
            lex.AddAlias("different","Look Up",false);
            Check(lex.Parse("open look up")==null,"no shorter name after alias collision");
            lex.Add("s:bay","The Bay",true);
            var scoped=lex.Parse("visit The Bay");
            Check(scoped!=null && scoped.Id=="s:bay","retain article under site scope");
            var shortOnly=new NavigationLexicon();
            shortOnly.Add("orchard","Orchard",false);
            foreach(string q in new[]{"bring Orchard up","open up Orchard","open the Orchard","open Orchard now"}) {
                var requested=shortOnly.Parse(q);
                Check(requested!=null && requested.Id=="orchard","retain structural phrasing "+q);
            }
        }
        foreach(string q in new[]{"visit the chat website","go to the reply site","bring up the search app",
                "restore the composer application","take me to the search website","open my chat site"})
            Check(!Needle.Eligible(q),"no navigation substitution "+q);
    }
    static void Scope(string q,bool app,bool website,bool control) {
        var scope=EnglishRequest.Scope(q);
        Check(Intent.Accepts(scope,Kind.App)==app,"app candidate "+q);
        Check(Intent.Accepts(scope,Kind.Website)==website,"site candidate "+q);
        Check(Intent.Accepts(scope,Kind.Control)==control,"field candidate "+q);
        Check(!Intent.Accepts(scope,Kind.Address) && !Intent.Accepts(scope,Kind.NewTab) &&
              !Intent.Accepts(scope,Kind.CloseTab),"never model a URL, tab or close "+q);
    }
    static void Scopes() {
        foreach(string q in new[]{"visit lake view","go to the chat site","take me to my calendar",
                                  "could you open the website for learning","navigate to cedar"})
            Scope(q,false,true,false);
        foreach(string q in new[]{"restore the composer","launch the code application","open the search app",
                                  "would you start the program for drawing"})
            Scope(q,true,false,false);
        foreach(string q in new[]{"open my drawing tool","bring up the field guide","pull up the weather"})
            Scope(q,true,true,false);
        foreach(string q in new[]{"put the cursor in the reply field","focus the address bar","find the settings button"})
            Scope(q,false,false,true);
        foreach(string q in new[]{"scroll down","visit my chat app","open a new tab in orbit","scroll down 2 pages",
                "open my chat website in unmatched","open the site and program","restore the forum website",
                "where is the chat app","visit the app for drawing","scroll down a little","open the chat app or website"})
            Scope(q,false,false,false);
    }
    static void Palette(Catalog catalog) {
        var alpha=new Item(Kind.Focus,"Cedar","","");
        var beta=new Item(Kind.SearchField,"Meadow","","");
        catalog.Items.Add(alpha);catalog.Items.Add(beta);
        var lex=catalog.NavigationVocabulary();
        lex.AddAlias("a:alpha","Dawn",false);lex.AddAlias("s:beta","Dawn",true);
        foreach(string q in new[]{"open Dawn","launch Dawn","open Dawn again","Dawn"})
            Check(catalog.NeedsClarification(q,alpha),"ambiguous name "+q);
        foreach(string q in new[]{"open Cedar or Meadow","Cedar or Meadow","open Cedar or Absent",
                                  "open Med","open Cdr","start Mea","launch Ceda"}) {
            var hits=catalog.Search(q);
            Check(hits.Count!=0,"keep explicit choices "+q);
            Check(hits.Count!=0 && catalog.NeedsClarification(q,hits[0]),"no implicit substitution "+q);
        }
        foreach(string q in new[]{"type Tuesday or Thursday","draft a reply saying Yes or no",
                "search the web for paper or plastic","find up or down on page"})
            Check(!catalog.NeedsClarification(q),"payload preserved "+q);
        foreach(string q in new[]{"Ceda","Mea","Cdr","Cedar",""})
            Check(!catalog.NeedsClarification(q,alpha),"ordinary search "+q);
        Check(!catalog.NeedsClarification("focus reply",catalog.Exact("focus reply")),"exact typed action");
        Check(!catalog.NeedsClarification("open a new tab",catalog.Exact("open a new tab")),"exact tab");
        Check(!catalog.NeedsClarification("open my drawing tool"),"no default, keep reviewed suggestion");
        Check(catalog.NeedsClarification("open Dawn"),"no ambiguity sent to the scorer");
    }
    static void FieldRoles() {
        foreach(string role in new[]{"reply","chat","message","search"})
            foreach(string head in new[]{"could you place my caret in","would you move the text cursor into","can you focus on"}) {
                string q=head+" the "+role+" field?";
                var field=EnglishRequest.Field(q);
                var item=Voice.FieldReview(field,true,true);
                bool search=role=="search";
                Check(item!=null && item.Kind==(search?Kind.SearchField:Kind.Focus) && !item.DirectFocus &&
                      item.Name==(search?"Focus search":"Focus composer"),"review the named field "+q);
                Check(Voice.FieldReview(field,search,!search)==null,"no other field as fallback "+q);
            }
        foreach(string q in new[]{"move my cursor into the address bar","change the message","search for tea",
                "put my cursor into the search box?","focus the reply or search field","type focus the reply box",
                "I said focus the message field","put my cursor in a chat box in another tab","focus reply history",
                "focus the new message button","place my caret in the reply box then submit","focus on my password field"})
            Check(Voice.FieldReview(EnglishRequest.Field(q),true,true)==null,"no field offer "+q);
        foreach(string q in new[]{"scroll a wee bit down","scroll down a little further","scroll a tad down"})
            Check(Needle.Match(q,"scroll_down")=="scroll down a little","keep movement amount "+q);
        foreach(string q in new[]{"focus the reply button","move my cursor into the message history",
                "put the cursor in the reply field in the other window","move into the chat transcript",
                "the chat box is empty","focus the chat tab","can i type a reply","focus the message list",
                "position my cursor in the chat box and send","please do not move my cursor into the reply box"})
            Check(Needle.Match(q,"reply_box")==null,"not a composer "+q);
        foreach(string q in new[]{"focus the search button","search the address bar","focus the search results",
                "put the caret in the search field in another window","i heard focus search",
                "the search bar is broken","the page has a search field","search for a blue car"})
            Check(Needle.Match(q,"search_field")==null,"not a search field "+q);
        foreach(string role in new[]{"reply","message","chat","search"})
            foreach(string noun in new[]{"box","field"})
                foreach(string verb in new[]{"put the cursor in","move my caret into","place the insertion point in","focus on"}) {
                    bool search=role=="search";
                    string q=verb+" the "+role+" "+noun;
                    Check(Needle.Match(q,search?"search_field":"reply_box")==(search?"focus search":"focus composer"),
                          "grounded field "+q);
                    Check(Needle.Match(q,search?"reply_box":"search_field")==null,"mismatched field "+q);
                }
    }
    static int Main() {
        Panes();ScrollPlans();
        using(var r=new StreamReader(typeof(Catalog).Assembly.GetManifestResourceStream("Navigation")))
        {
            var catalog=new Catalog(r);
            Mood(catalog);Palette(catalog);
        }
        ModelBoundary();TargetNames();Scopes();FieldRoles();
        Console.WriteLine("English routing checks {0}, failed {1}",tests,errors);
        return errors==0?0:1;
    }
}
