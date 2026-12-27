using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading;
using Batto;

namespace Batto {
    sealed partial class Catalog {
        // Exercise launch planning on machines without every browser. Nothing is started.
        internal static Catalog BrowserFixture() {
            var fixture=new Catalog();
            foreach(string id in new[]{"firefox","brave"})
                fixture.AddTestBrowser(id,Path.Combine(Path.GetTempPath(),"BATTO fixture",id+".exe"));
            return fixture;
        }
        internal void AddTestBrowser(string id,string path) {
            if(BrowserApp(id)!=null)return;
            string name=BrowserLabel(id);
            Items.Add(new Item(Kind.App,name,"Test","",path));
            AddTab(name);
        }
    }
}

class Verify {
    static int total;
    static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        total++;
    }
    internal static byte[] Spoken(string phrase) {
        using (var synthesizer = new SpeechSynthesizer())
        using (var memory = new MemoryStream()) {
            synthesizer.SetOutputToAudioStream(memory, Speech.Pcm);
            synthesizer.Speak(phrase);
            return memory.ToArray();
        }
    }
    static string ListenSample(string phrase, string wake, Catalog catalog) {
        var block=new byte[640];
        var data=Spoken(phrase);
        var gate=new SoundGate();
        LiveSpeech live=null;
        for(int offset=0;offset<data.Length+19200&&!gate.Finished;offset+=640) {
            Array.Clear(block,0,640);
            if(offset<data.Length) Buffer.BlockCopy(data,offset,block,0,Math.Min(640,data.Length-offset));
            gate.Feed(block,()=>live=new LiveSpeech(Listening.Grammar(Speech.Commands(catalog),wake),CancellationToken.None),live);
        }
        Check(gate.Finished && live!=null,"voice boundary "+phrase);
        var result=live.Finish().Result;
        var matched=Listening.Match(result,wake);
        Console.WriteLine("Generated [{0}] with wake [{1}] -> {2}, command [{3}]",phrase,wake,result==null?"no match":result.Text+" clear="+result.Clear,matched??"ignored");
        return matched;
    }

    static void Run(bool speech) {
        var names=new[]{"chrome","notepad"};
        Check(Speech.ReviewableApp("open Notepad",.56f,names),"whole moderate-confidence installed app may be offered");
        foreach(var invalidLaunch in new[]{"notepad","do not open notepad","open notepad then send","open notepad.exe",
            "open example.com","open notepad /A","open clipboard","open","delete notepad"})
            Check(!Speech.ReviewableApp(invalidLaunch,.99f,names),"no inferred or unlisted app: "+invalidLaunch);
        Check(!Speech.ReviewableApp("open Notepad",.49f,names) &&
            !Speech.ReviewableApp("open Notepad",.9f,null),"no weak evidence or missing app catalog");
        var suggestion=new Transcript("open notepad",false,false,false,true);
        Check(Listening.Match(suggestion,"")==null && Listening.Match(suggestion,"hey batto")==null &&
            !suggestion.Website && !suggestion.Guided,"weak app suggestion is never a direct command");
        var guideCommands = Speech.Commands(new Catalog());
        foreach(var command in new[]{"show numbers","show grid","focus two","what can i say here","go back","next match","scroll to top","practice commands"})
            Check(guideCommands.Contains(command),"missing command: "+command);
        var second=Guided.Parse("focus the second reply under Alex");
        Check(second.Role==50004 && second.Verb=="focus" && second.Scope=="alex" && second.Index==2,"scope plus ordinal");
        Check(Guided.Parse("open the Python subreddit")==null && Guided.Parse("open chrome")==null,"preserve destination routes");
        Check(Guided.Parse("go to example dot com in Edge")==null,"site request takes priority over finding a control");
        Check(Guided.Parse("no, the one under Alex").Scope=="alex","spoken correction");
        Check(Guided.Parse("show the second one").Reference && Guided.Parse("show the second one").Index==2,"ordinal hint");
        Check(Guided.Parse("switch to the GitHub tab").Label=="github","tab name");
        foreach(var q in new[]{"go back a tab","move one tab to the left","could you switch over to the previous tab please"})
            Check(Guided.Parse(q)!=null && Guided.Parse(q).Text=="previous tab","relative tab "+q);
        Check(Guided.Parse("take me to my second tab").Index==2 && Guided.Parse("jump to the last tab in Firefox").Browser=="firefox","position and browser");
        Check(Guided.Parse("switch over to the GitHub tab in Brave").Label=="github","named tab in Brave");
        Check(Guided.Parse("switch to the next tab in Brave").Browser=="brave","switch stays in requested browser");
        Check(Guided.Parse("find on page tablet in firefox").Label=="tablet in firefox","preserve non-tab search");
        Check(Guided.Parse("don't switch tabs")==null && Guided.Parse("move two tabs to the right")==null,"no wrong distance or negation");
        Check(Guided.Parse("find installation on this page").Label=="installation","find phrase");
        Check(Guided.Parse("open three in a new tab").Index==3,"open numbered link");
        Check(Guided.Parse("focus the reply or send")==null && Guided.Parse("don't focus reply")==null,"refuse disjunction and negation");
        Check(Guided.Parse("scroll sidebar down").Verb=="pane" && Guided.Parse("scroll down a little")==null,"preserve fast route");
        Check(!Hit.Safe("Password") && !Hit.Safe("Enter PIN") && !Hit.Safe("Send") && Hit.Safe("Reply"),"sensitive exclusion");
        Check(Hit.ComposerQuery(Guided.Parse("focus reply")) &&
            Hit.ComposerQuery(Guided.Parse("show reply boxes")) &&
            !Hit.ComposerQuery(Guided.Parse("focus the search box")),
            "numbered reply hints retain the same field protections as direct focus");
        Check(!Hit.WritableComposer("Reply",true,true) && !Hit.WritableComposer("Reply",null,true) &&
            !Hit.WritableComposer("Reply",false,false) && !Hit.WritableComposer("Reply settings",false,true) &&
            Hit.WritableComposer("Reply box",false,true) && Hit.ReplyLabel("Composer") &&
            !Hit.ReplyLabel("Reply settings") && !Hit.ReplyLabel("Reply password") &&
            !Hit.ReplyLabel("Draft title"),"do not renumber around a rejected composer");
        Check(Hit.Matches("Reply box","reply") && !Hit.Matches("Replying","reply"),"whole words");
        Check(Personal.Steps("scroll down then focus reply").Length==2,"local routine");
        foreach(var badStep in new[]{"scroll down then send","open github then focus two","scroll up then scroll up then scroll down then show links","scroll up then open one","scroll down then focus it"})
            Check(Personal.Steps(badStep)==null,"unsafe workflow "+badStep);
        const string profile="chrome | word | russ | Rust\n* | site | docs | https://docs.rs/releases/search?query={q}\n* | routine | browse | scroll down then show links";
        Check(Personal.Valid(profile) && Personal.Valid("chrome | scroll | size | small"),"profile options");
        Check(Personal.Words(profile,"chrome","find russ")=="find Rust" && Personal.Words(profile,"notepad","russ")=="russ","app isolation");
        foreach(var bad in new[]{"https://{q}.org/test","http://example.org/q={q}","https://example.org/?a={q}&b={q}","file://a/{q}","https://example.org@elsewhere.net/x={q}"})
            Check(Personal.Quick(bad,"one")==null,"template host rejected "+bad);
        Check(Personal.Quick("https://example.org/?q={q}","one & two").Path=="https://example.org/?q=one%20%26%20two","fixed host and URL encoding");
        Check(Personal.Revise("I just wanted to say that I really agree.","make it shorter")=="I agree.","shorter preview");
        Check(Personal.Draft("Thursday actually Friday comma thanks full stop")=="Friday, thanks.","spoken corrections");
        Check(Personal.Revise("I will review this afternoon.","make that tomorrow morning")=="I will review tomorrow morning.","contextual correction");
        Check(Personal.Revise("Use Russ","spell it r u s t")=="Use rust","spell without executing");
        Check(!SoundGate.FastEscape("scroll") && !SoundGate.FastEscape("scroll down") && SoundGate.FastEscape("stop"),"only standalone escapes request early endpoints");
        Check(!SoundGate.FastFinal(new Transcript("scroll down",true),"") && !SoundGate.FastFinal(new Transcript("stop",false),"") &&
            SoundGate.FastFinal(new Transcript("cancel",true),""),"early final may only be a verified escape");
        foreach (string name in new[] { "Launcher", "Overlay" }) {
            var window = Overlay.Load(name);
            var crest = window.FindName("Crest") as System.Windows.Controls.Image;
            Check(window.Icon != null && crest != null && crest.Source == window.Icon, name + " shows the app crest");
            Check(window.Icon.Width >= 64, name + " has a sharp crest at 200% scale");
            if (name == "Overlay") {
                foreach (var action in new[] { "Confirm", "Stop" }) {
                    var button = (System.Windows.Controls.Button)window.FindName(action);
                    Check(!button.Focusable && button.Content is System.Windows.FrameworkElement &&
                        System.Windows.Automation.AutomationProperties.GetName(button).Contains(action) &&
                        button.ToolTip != null, "Accessible thumb for " + action);
                }
            }
            window.Close();
        }
        var c = new Catalog();
        Check(Needle.Match("put the cursor in the reply field","reply_box")=="focus composer","grounded model suggestion");
        Check(Needle.Match("can you move the page down a bit","scroll_down")=="scroll down a little","retain small step");
        Check(Needle.Match("go down the page","scroll_up")==null && Needle.Match("focus the message box","search_field")==null,"reject wrong target or direction");
        Check(Needle.Match("scroll up or down","scroll_up")==null && Needle.Match("scroll down and send","scroll_down")==null,"reject ambiguous and compound");
        Check(Needle.Match("please do not scroll up","scroll_up")==null && Needle.Match("focus the search box","open_app")==null,"negation or unsupported tool");
        Check(Needle.Suggest("put the cursor in the reply field",new CancellationToken(true))==null,"retired suggestion");
        var pad = c.Items.Single(x => x.Name == "Notepad");
        var settings = c.Items.Single(x => x.Kind == Kind.Settings);
        var originalCatalog=new CatalogStamp(c);
        Check(originalCatalog.Matches(c) && !originalCatalog.Matches(null),"live catalog binding");
        Check(c.SetAlias(pad, "NP"), "app alias");
        Check(!originalCatalog.Matches(c),"renamed alias invalidates the previous catalog binding");
        Check(c.SetAlias(settings, "prefs"), "command alias");
        Check(c.Search("  PREFS ").First() == settings, "match command");
        Check(!c.SetAlias(pad, "prefs") && !c.SetAlias(pad, "calculator"), "alias collision");
        Check(c.Exact("open np?")==null && c.Exact("open np? please")==null &&
            c.Exact("open np?!")==null && c.Exact("could you open np?")==pad,
            "a declined question cannot regain launch authority from legacy shortcuts");
        Check(!c.SetAlias(pad, "send") && !c.SetAlias(pad, "new line"), "reserved alias");
        Check(c.Search("ntpd").First() == pad, "subsequence");
        Check(c.Search("notepad or calculator").Count == 2, "ambiguous preview");
        Check(c.Exact("open np") == pad && c.Exact("Open Notepad") == pad, "exact open");
        Check(c.Exact("open launcher").Kind==Kind.Launcher && c.Exact("show the launcher").Kind==Kind.Launcher,"open the launcher by voice");
        Check(c.Search("open example.com").Single().Kind==Kind.Address,"typed website requires review");
        Check(c.Exact("open a website").Kind==Kind.Sites && c.Exact("show websites").Kind==Kind.Sites,"website chooser");
        Check(c.Exact("open git hub dot com")==c.Exact("open github") && c.Exact("go to you tube").Name=="YouTube","spoken host names");
        foreach(var query in new[]{"open example dot com","go to example.com","open website example dot com"})
            Check(Catalog.Address(query).Path=="https://example.com/","confirmed domain "+query);
        foreach(var pair in new[] {
            "open the rust subreddit|www.reddit.com/r/rust/",
            "open reddit machine learning|www.reddit.com/r/machinelearning/",
            "go to r slash ask science|www.reddit.com/r/askscience/",
            "take me to the windows eleven subreddit|www.reddit.com/r/windows11/",
            "open the build a pc subreddit|www.reddit.com/r/buildapc/",
            "open games underscore today on reddit|www.reddit.com/r/games_today/",
            "open r/Python|www.reddit.com/r/python/",
            "r/learn_python|www.reddit.com/r/learn_python/",
            "visit docs dot python dot org slash three slash library|docs.python.org/3/library",
            "open news dot y combinator dot com|news.ycombinator.com/",
            "go to example dot co dot uk slash about dash us|example.co.uk/about-us",
            "open example dot technology|example.technology/",
            "HTTPS://Docs.Example.COM/Foo-Bar?q=Test%20One&lang=en#PartA|docs.example.com/Foo-Bar?q=Test%20One&lang=en#PartA",
            "open example.com/next|example.com/next",
            "open https://example.com|example.com/",
            "open example.com?query|example.com/?query",
            "example.com/a/b?x=UPPER&ref=123#Results|example.com/a/b?x=UPPER&ref=123#Results",
            "open example dot com slash news question mark page equals two|example.com/news?page=2",
            "search the web for how to learn rust|www.google.com/search?q=how%20to%20learn%20rust"
        }) {
            var input=pair.Split('|');
            var target=Catalog.Address(input[0]);
            Check(target!=null && target.Path=="https://"+input[1] && c.CanOpen(target),"web route "+pair+" actual "+(target==null?"none":target.Path));
            Check(c.Search(input[0]).Single().Path==target.Path,"keyboard parity "+input[0]);
        }
        using(var reader=new StreamReader(typeof(Catalog).Assembly.GetManifestResourceStream("PublicRoots"))) {
            string root;
            while((root=reader.ReadLine())!=null) {
                if(root.StartsWith("#"))continue;
                string host="docs.batto-test."+root.ToLowerInvariant();
                string link="https://"+host+"/Read/Me?File=One%20Two#Section";
                var page=Catalog.Address(link);
                Check(page!=null && page.Path==link && c.CanOpen(page),"public root round trip "+host);
            }
        }
        string limit="https://example.com/".PadRight(4096,'a');
        Check(c.Search(limit).Single().Path==limit && c.Search(limit+"b").Count==0,"never open a truncated link");
        foreach(var bad in new[]{"open r/","r/rust?delete","open reddit rust or python","open r/too_long_for_community_name",
            "open subreddit test and send","open r/-test","open javascript:alert(1)","file:///C:/sample","open ftp://example.com",
            "open https://x:y@example.com/a","https://example.com@other.org","https://example.com\\@other.org",
            "open not a url","open test.invalid","open a.local","open example.com/../private","https://a.com/%2e%2e/x",
            "example.com/%0Aheader","example.com/hello\" --new-window","example.com?q=foo bar","example.com#go\nnow",
            "open example.com and open reddit","open reddit actually python","open localhost.com","https://host..com","open my bank or github"})
            Check(Catalog.Address(bad)==null,"invalid destination "+bad);
        foreach(var invalidLink in new[]{"https://www.example.com/\r\n","HTTP://example.com/","open example.com/%FF%0d","example.com/\u202Ehtml","open 127.1",
            "open https://site.invalid/","example.com?access_token=synthetic","open example.com port 80","https://example.com:4444/path"}) {
            Check(Catalog.Address(invalidLink)==null,"unusable address "+invalidLink);
        }
        Check(Catalog.Address("https://bücher.de/Lesen").Path=="https://xn--bcher-kva.de/Lesen","show a normalized international host");
        Check(Catalog.Address("docs.example.com/Mixed%20Case?k=Hello%2BWorld").Path=="https://docs.example.com/Mixed%20Case?k=Hello%2BWorld","preserve escaped URL");
        Check(Catalog.Address("https://example.com/"+new string('x',4096))==null,"reject long input without truncation");
        var longPage="docs.example.com/"+new string('a',230)+"?Case=Sensitive";
        Check(c.Search(longPage).Single().Path=="https://"+longPage,"long path preserved");
        foreach(var query in new[]{"open example.com:443","open a@b.com",
            "open -bad.com","open 127.0.0.1","open example.com and send","open example.com or reddit","open localhost","open example.exe",
            "never open example.com","open example dot com actually reddit","open example.com --new-window","open example.com --flag"})
            Check(Catalog.Address(query)==null && c.Exact(query)==null,"no ambiguous domain "+query);
        var browser=c.Exact("open chrome");
        var browsers=Catalog.BrowserFixture();
        foreach(var q in new[]{"could you open another tab for me","give me a fresh tab","open up a new browser tab"})
            Check(browsers.Exact(q)!=null && browsers.Exact(q).Kind==Kind.NewTab,"natural blank tab "+q);
        foreach(var q in new[]{"close the tab I'm on","close out this tab","close this one tab please","close my current tab in Brave"})
            Check(browsers.Exact(q)!=null && browsers.Exact(q).Kind==Kind.CloseTab,"natural close "+q);
        foreach(var q in new[]{"close every tab","close out all tabs","do not close my current tab","close the tab and open reddit","close the tab in brave or firefox"})
            Check(browsers.Exact(q)==null,"ambiguous close "+q);
        foreach(string id in new[]{"firefox","brave"}) {
            var program=browsers.BrowserApp(id);
            var name=Catalog.BrowserLabel(id);
            foreach(string phrase in new[]{"open a new tab in "+name,"new "+name+" tab","in "+name+" open a new tab"}) {
                var start=Launcher.Destination(browsers,browsers.Exact(phrase),"chrome");
                Check(start.FileName==program.Path && start.Arguments==(id=="firefox"?"-new-tab about:blank":"about:blank") && !start.UseShellExecute,"blank tab plan "+phrase);
            }
            var known=Launcher.Destination(browsers,browsers.Exact("open GitHub in "+name),"msedge");
            var address=Launcher.Destination(browsers,Catalog.Address("open the Python subreddit in "+name),"chrome");
            Check(known.FileName==program.Path && known.Arguments=="https://github.com/" && !known.UseShellExecute,"known site plan "+id);
            Check(address.FileName==program.Path && address.Arguments=="https://www.reddit.com/r/python/" && !address.UseShellExecute,"reviewed site plan "+id);
        }
        if(browser!=null) {
            var routed=c.Exact("please open GitHub in a new Chrome tab");
            Check(routed!=null && Launcher.Destination(c,routed,"msedge").FileName==browser.Path,"explicit browser overrides preferred browser");
            Check(c.Exact("can you open another tab in Google Chrome please")!=null,"another tab with browser name");
            Check(Guided.Parse("go to the second tab").Index==2,"ordinal tab switching");
            foreach(var phrase in new[]{"open a new tab in chrome","new tab in chrome","open a tab in chrome",
                "open a new chrome tab","can you open a new tab in google chrome","give me a new tab in chrome"}) {
                var tab=c.Exact(phrase);
                var start=Launcher.Destination(c,tab,"msedge");
                Check(tab.Kind==Kind.NewTab && start.FileName==browser.Path && start.Arguments=="about:blank" &&
                    !start.UseShellExecute,"new Chrome tab from another app "+phrase);
            }
            foreach(var phrase in new[]{"don't open a new tab","close all tabs","close this tab and open reddit","never close this tab","open a new tab in chrome or edge",
                "new tab in chrome --flag","please do not open chrome","open a new tab and send"})
                Check(c.Exact(phrase)==null,"ambiguous or negative tab command "+phrase);
            Check(Launcher.Destination(c,new Item(Kind.NewTab,"New tab","","","chrome"),"chrome")==null,"reject unlisted tab action");
            foreach(var phrase in new[]{"close this tab","close the current tab","close tab in chrome","please close the active tab"}) {
                var close=SpokenIntents.Resolve(c,new Transcript(phrase,true));
                Check(close.Item!=null && close.Item.Kind==Kind.CloseTab && !close.AllowAuto &&
                    !Listening.MayAuto(close.Item,phrase,true) && !c.CanOpen(close.Item),"close requires local review "+phrase);
            }
            foreach(var suffix in new[]{" in Google Chrome"," in a new Chrome tab"," in a new tab in chrome"," using Chrome"}) {
                var site=c.Search("open GitHub"+suffix).Single();
                var start=Launcher.Destination(c,site,"msedge");
                Check(start.FileName==browser.Path && start.Arguments=="https://github.com/" && !start.UseShellExecute,"website via "+suffix);
                var url=Catalog.Address("open example.com/SomePath?Case=Sensitive"+suffix);
                Check(url!=null && url.Browser=="chrome" && url.Path=="https://example.com/SomePath?Case=Sensitive","literal via "+suffix);
            }
            foreach(string phrase in new[]{"go to the second tab","switch to tab two","select tab number 2","open the second tab"})
                Check(Guided.Parse(phrase).Index==2 && Guided.Parse(phrase).Verb=="switch","tab position "+phrase);
            Check(c.Exact("open GitHub").Browser==null && c.Exact("open github in chrome or edge")==null,
                "browser choice remains local to one request");
            foreach(var phrase in new[]{"Chrome, open GitHub","open Chrome and go to GitHub","open a new Chrome tab for GitHub","open Chrome to GitHub"}) {
                var start=Launcher.Destination(c,c.Exact(phrase),"msedge");
                Check(start!=null && start.FileName==browser.Path && start.Arguments=="https://github.com/","single browser-first destination "+phrase);
            }
            Check(Guided.Parse("switch to tab 12").Index==12 && Guided.Parse("switch to the GitHub or Reddit tab")==null,
                "higher positions and ambiguous tabs");
            Check(Catalog.Address("open reddit in Chrome in Edge")==null && c.Exact("a tab")==null,
                "partial and conflicting browser intents stay inactive");
            var address=Catalog.Address("please open example.com/MixedCase in Chrome please");
            Check(address!=null && address.Path=="https://example.com/MixedCase" && address.Browser=="chrome","polite qualified address");
            foreach(string id in new[]{"firefox","brave","msedge","chrome"}) {
                string name=Catalog.BrowserLabel(id);
                var site=c.Exact("open GitHub in "+name);
                var start=Launcher.Destination(c,site,"chrome");
                var host=c.BrowserApp(id);
                Check(site!=null && site.Browser==id && (host==null ? start==null : start.FileName==host.Path),
                    "explicit browser never falls back "+name);
                if(host==null)continue;
                var blank=Launcher.Destination(c,c.Exact("open a new tab in "+name),"chrome");
                Check(blank.FileName==host.Path && blank.Arguments==(id=="firefox"?"-new-tab about:blank":"about:blank"),"installed browser for blank tab "+name);
            }
            foreach(var request in new[]{"launch chrome","open google chrome","open chrome"}) {
                var launch=Launcher.Destination(c,c.Exact(request),"");
                Check(launch.FileName==browser.Path && launch.Arguments=="" && !launch.UseShellExecute,"launch installed Chrome "+request);
            }
            var known=Launcher.Destination(c,c.Exact("open github"),"chrome");
            var custom=Launcher.Destination(c,Catalog.Address("open example dot com"),"chrome");
            Check(known.FileName==browser.Path && known.Arguments=="https://github.com/" && !known.UseShellExecute,"exact known website");
            Check(custom.FileName==browser.Path && custom.Arguments=="https://example.com/" && !custom.UseShellExecute,"exact reviewed address");
            Check(Launcher.Destination(c,new Item(Kind.Address,"example.com","","","https://example.com/ --flag"),"chrome")==null,"altered destination rejected");
        }
        Check(c.Exact("write this").Kind == Kind.Focus, "focus only");
        Check(c.Exact("scroll down") != null, "scroll down is a first-class command");
        Check(c.Exact("a little more up") != null, "up a little");
        foreach (var pair in c.Commands) {
            Check(c.Exact(pair.Key)==pair.Value && c.Search(pair.Key).Single()==pair.Value,"route parity "+pair.Key);
            Check(c.Exact("do not "+pair.Key)==null && c.Exact(pair.Key+" and send")==null,"exclusive route "+pair.Key);
        }
        Check(c.Exact("put the cursor in the reply field").Kind==Kind.Focus &&
            c.Exact("jump to the search field").Kind==Kind.SearchField, "direct spoken destinations");
        Check(c.Exact("can you scroll up a bit please").Step==-1 &&
            c.Exact("scroll down a little bit").Step==1,"compositional scroll");
        Check(c.Exact("would you focus the search box").Kind==Kind.SearchField &&
            c.Exact("could you pull up my pull requests")==c.Exact("open pull requests") &&
            c.Exact("please bring up notepad")==pad && c.Search("could you bring up notepad please").First()==pad,"natural requests");
        Check(c.Exact("please do not scroll up")==null && c.Exact("can you scroll up or down")==null &&
              c.Exact("please open github and send")==null,"qualifiers never erase negation or a second intent");
        foreach (var pair in c.Gestures) {
            var move = c.Exact("  " + pair.Key.ToUpperInvariant() + " ");
            Check(move.Kind == Kind.Scroll && move.Step == pair.Value, "spoken " + pair.Key);
            if (Math.Abs(pair.Value) == 1 || Math.Abs(pair.Value) == 2) {
                var typed = c.Search(pair.Key).FirstOrDefault();
                Check(typed != null && typed.Kind == Kind.Scroll && typed.Step == pair.Value, "typed " + pair.Key);
            }
        }
        Check(c.Exact("scroll up and send") == null, "multi-action refusal");
        foreach(string paneName in new[]{"support","updates","group","backup","desktop","halfway","reports"}) {
            foreach(string command in new[]{"scroll down in "+paneName,"scroll "+paneName+" down"}) {
                var paneRequest=PaneRequest.Parse(command);
                Check(Guided.Parse(command).Verb=="pane" && paneRequest!=null && paneRequest.Name==paneName &&
                    paneRequest.Direction==1 && paneRequest.Goal(50,20)==75,"literal pane name, full page down: "+command);
            }
        }
        foreach(string blockedPane in new[]{"scroll up down","scroll up in reports down","scroll support up or down",
            "scroll down in reports then up","scroll up in half a page","scroll down in top"})
            Check(PaneRequest.Parse(blockedPane)==null,"reject ambiguous pane request "+blockedPane);
        Check(PaneRequest.Parse("scroll up half a page").Goal(50,20)==37.5,"half page up");
        Check(PaneRequest.Parse("scroll to the bottom").Goal(50,20)==100,"endpoint independent of label");
        Check(!ScrollMeasurement.Reached(50,51,1,75) && ScrollMeasurement.Reached(50,75,1,75),"partial page cannot verify");
        Check(!ScrollMeasurement.Reached(50,50.001,1,50.15),"tiny correct sign is not a completed goal");
        Check(!ScrollMeasurement.SamePosition(99.9999995,100) &&
            !ScrollMeasurement.SamePosition(50,50.0000005),"pre-dispatch movement cannot become endpoint or sign credit");
        Check(!ScrollMeasurement.SamePosition(40,40.0999),"999 px drift on a million pixel range is stale");
        Check(!ScrollMeasurement.AnchorMoved(300,300,37.5,62.5,200,20) &&
            !ScrollMeasurement.AnchorMoved(300,300,37.5,50,200,20),"equal view ratio cannot prove layout-only movement");
        Check(ScrollMeasurement.AnchorMoved(300,100,37.5,62.5,200,20) &&
            ScrollMeasurement.AnchorMoved(300,400,50,37.5,200,20) &&
            !ScrollMeasurement.AnchorMoved(300,260,37.5,62.5,200,20),"anchor displacement must corroborate reported movement");
        Check(ScrollMeasurement.Fresh(10000) && !ScrollMeasurement.Fresh(10001) &&
            !ScrollMeasurement.Fresh(-1),"check age at final claim");
        Check(!ScrollMeasurement.Confirmed(50,75,50,1,75) &&
            !ScrollMeasurement.Confirmed(50,60,55,1,null) &&
            ScrollMeasurement.Confirmed(50,60,62,1,null),"invalidate rebound during final identity read");
        Check(!ScrollMeasurement.SamePosition(50,double.NaN) && !ScrollMeasurement.SamePosition(50,51) &&
            ScrollMeasurement.SamePosition(50,50),"reject invalid or moving pre-dispatch positions");
        Check(!ScrollMeasurement.SameView(20,25) && !ScrollMeasurement.SameView(20,double.NaN) &&
            ScrollMeasurement.SameView(20,20),"geometry guard");
        // The outer strip [0,6) is visible in the pane but outside
        // the measured track [8,131). It must not hide the actual row.
        foreach(bool stripFirst in new[]{false,true}){
            int chosenTop=-1,bestRank=0;
            foreach(int y in stripFirst ? new[]{0,20} : new[]{20,0}){
                int rank=ScrollMeasurement.AnchorRank(50020,false,false,y,y==0?6:40,8,131);
                if(rank>bestRank){chosenTop=y;bestRank=rank;}
            }
            Check(chosenTop==20,"row selection is independent of strip order");
        }
        foreach(int roleId in new[]{50009,50010,50011,50022,50027,50032,50037,50038})
            Check(ScrollMeasurement.AnchorRank(roleId,false,false,20,40,8,131)==0,"no structural chrome as a row");
        foreach(int containerRole in new[]{50018,50025,50033}){
            int fallbackRank=ScrollMeasurement.AnchorRank(containerRole,false,false,20,40,8,131);
            Check(fallbackRank>0 && fallbackRank<ScrollMeasurement.AnchorRank(50007,false,false,20,40,8,131) &&
                ScrollMeasurement.AnchorRank(containerRole,false,true,20,40,8,131)==0,
                "prefer an actual row and exclude nested scroll owners");
        }
        foreach(int uncertainRole in new[]{50018,50025,50033,50008,50023,50028,50036}){
            int candidateRank=ScrollMeasurement.AnchorRank(uncertainRole,false,false,20,40,8,131);
            Check(candidateRank==1 && candidateRank<ScrollMeasurement.AnchorRank(50020,false,false,20,40,8,131),
                "container must not take precedence over a text row in either order");
            Check(!ScrollMeasurement.Eligible(candidateRank,false,true,1,0) &&
                !ScrollMeasurement.Eligible(candidateRank,true,false,1,0) &&
                !ScrollMeasurement.Eligible(candidateRank,true,true,-1,0) &&
                ScrollMeasurement.Eligible(candidateRank,true,true,1,0),
                "ambiguous sole container requires content and grid membership before any request");
        }
        foreach(int spanHeight in new[]{127,136,138}){
            var horizontalTrack=new ScrollTrack(0,spanHeight,178,144,1);
            int usableEnd;
            Check(horizontalTrack.ClipBottom(0,0,178,144,out usableEnd) && usableEnd==spanHeight,
                "a flush horizontal track clips the visible content");
            foreach(int sign in new[]{-1,1})foreach(double fraction in new[]{.5,1.0})
                Check(ScrollMeasurement.AnchorMoved(300,300-sign*(int)Math.Round(usableEnd*fraction),
                    50,50+sign*25*fraction,usableEnd,20),"clipped half and full displacement in either direction");
        }
        int ignoredClip;
        Check(!new ScrollTrack(4,131,174,140,1).ClipBottom(0,0,178,144,out ignoredClip) &&
            !new ScrollTrack(0,131,178,144,2).ClipBottom(0,0,178,144,out ignoredClip) &&
            !new ScrollTrack(0,131,178,144,1).Same(new ScrollTrack(0,130,178,144,1)),
            "inset, contradictory or changing horizontal topology is not a known clip");
        var stableTrack=new ScrollTrack(164,8,175,131,2);
        Check(stableTrack.VerticalInside(0,0,178,144) &&
            stableTrack.Same(new ScrollTrack(164,8,175,131,2)) &&
            !stableTrack.Same(new ScrollTrack(163,8,174,131,2)) &&
            !stableTrack.Same(new ScrollTrack(164,8,175,131,0)) &&
            !new ScrollTrack(8,8,166,131,2).VerticalInside(0,0,178,144) &&
            !new ScrollTrack(164,8,175,131,1).VerticalInside(0,0,178,144) &&
            !new ScrollTrack(230,8,241,131,2).VerticalInside(0,0,178,144),
            "track dimensions, orientation and both horizontal edges are bound");
        Check(c.Scroll("one more page").ExplicitPage && c.Scroll("another page").ExplicitPage &&
            !c.Scroll("again").ExplicitPage && !c.Scroll("a little more").ExplicitPage,"explicit page overrides a prior small or half step");
        Check(ScrollMeasurement.ContentRow(50000,false,90,110,100,244) &&
            !ScrollMeasurement.ContentRow(50000,true,110,130,100,244) &&
            !ScrollMeasurement.ContentRow(50000,false,244,270,100,244) &&
            !ScrollMeasurement.ContentRow(50000,false,70,100,100,244),"only intersecting visible content");
        foreach(int chromeType in new[]{50004,50014,50017,50021,50026,50030,50034,50035})
            Check(!ScrollMeasurement.ContentRow(chromeType,false,120,140,100,244),"reject chrome or protected anchor");
        Check(!ScrollMeasurement.AnchorMoved(250,114,37.5,62.5,144,20) &&
            ScrollMeasurement.AnchorMoved(250,114,37.5,62.5,136,20) &&
            ScrollMeasurement.AnchorMoved(250,123,37.5,62.5,127,20),"scrollbar span versus bordered outer height");
        Check(ScrollMeasurement.RowMoved(100,27,164,190,50,37.5,127,20) &&
            ScrollMeasurement.RowMoved(164,26,100,127,37.5,50,127,20) &&
            ScrollMeasurement.RowMoved(357,27,230,256,12.5,37.5,127,20) &&
            !ScrollMeasurement.RowMoved(357,27,230,256,0,25,127,20) &&
            !ScrollMeasurement.RowMoved(100,27,163,189,50,37.5,127,20) &&
            !ScrollMeasurement.RowMoved(100,27,163,188,50,37.5,127,20) &&
            !ScrollMeasurement.RowMoved(100,27,163,189,50,37.5,126,20) &&
            !ScrollMeasurement.RowMoved(100,27,100,126,50,37.5,127,20),
            "only rounding that brackets the same fractional motion on both edges is proof");
        Check(ScrollMeasurement.SettleDelay(635,650)==-1 && ScrollMeasurement.SettleDelay(1961,2000)==-1 &&
            ScrollMeasurement.SettleDelay(600,650)==16 && ScrollMeasurement.SettleDelay(1900,2000)==40,
            "no silent success when insufficient time remains to confirm movement");
        Check(c.Scroll("again").RepeatAmount && c.Scroll("once more").RepeatAmount &&
            !c.Scroll("one more page").RepeatAmount && !c.Scroll("a little more").RepeatAmount,"repeat versus explicit amount");
        Check(Catalog.FollowUp(0, -1, true, 10000) == -1, "small up same document");
        Check(Catalog.FollowUp(3, 1, true, 0) == 2, "full page down again");
        Check(Catalog.FollowUp(3, -1, false, 30) == 0, "different tab");
        Check(Catalog.FollowUp(0, 1, true, 10001) == 0, "expired direction");
        Check(Catalog.FollowUp(0, 0, true, 1) == 0, "missing direction");
        Check(Catalog.FollowUp(3, 2, true, 0) == 0, "invalid direction");
        Check(Catalog.FollowUp(3, 1, true, -1) == 0, "invalid timestamp");
        var key = new PageKey(new[] { 11, 1 }, new[] { 2 }, new[] { 103 }, new[] { 200 });
        Check(key.Same(new PageKey(new[] { 11, 1 }, new[] { 2 }, new[] { 103 }, new[] { 200 })), "matching UIA IDs");
        Check(!key.SameDocument(new PageKey(new[] { 11, 1 }, new[] { 3 }, new[] { 103 }, new[] { 200 })), "another selected tab");
        Check(!key.SameDocument(new PageKey(new[] { 11, 2 }, new[] { 2 }, new[] { 103 }, new[] { 200 })), "navigation in same tab");
        Check(!key.Same(new PageKey(new[] { 11, 1 }, new[] { 2 }, new[] { 104 }, new[] { 200 })), "editor replacement");
        Check(!key.Same(new PageKey(new[] { 11, 1 }, new[] { 2 }, new[] { 103 }, null)), "search field disappeared");
        Check(!key.Same(null), "window lost");
        Check(c.Search("github").Any(x => x.Name == "GitHub"), "website shortcuts");
        Check(c.Exact("open github").Kind == Kind.Website && c.Exact("open unknown.example") == null, "only known sites are exact commands");
        Check(!c.CanShow("send") && !c.CanShow("Senate") && c.CanShow("search for notes"), "unknown stays passive");
        Check(c.Items.Count(x => x.Kind == Kind.Website && x.Picture != null) == 6, "bundled site icons");
        foreach (string phrase in new[]{"open pull requests","open my pull requests","show github pull requests"})
            Check(c.Exact(phrase).Path=="https://github.com/pulls","GitHub dashboard "+phrase);
        foreach (string phrase in new[]{"open reddit codex","open the codex reddit","go to the codex subreddit"})
            Check(c.Exact(phrase).Path=="https://www.reddit.com/r/codex/","community "+phrase);
        Check(c.Exact("open git hub")==c.Exact("open github"),"spoken GitHub");
        Check(c.Exact("move this window left").Kind==Kind.Left && c.Exact("snap window right").Kind==Kind.Right &&
            c.Exact("restore window").Kind==Kind.Restore,"window motion");
        Check(SpokenIntents.Resolve(c,new Transcript("move this window left",true)).AllowAuto &&
            Listening.MayAuto(c.Exact("restore window"),"restore window",true) &&
                !Listening.MayAuto(c.Exact("restore window"),"restore",true),"explicit window motion skips approval; ambient shorthand does not");
        Check(c.Exact("close this pull request").Kind==Kind.ReviewClose && c.Exact("close this")==null &&
            c.Exact("open pull requests or reddit")==null && c.Exact("open github.example")==null,"no guessing");
        Check(Page.PullRequest("https://github.com/example/project/pull/42#discussion") &&
            !Page.PullRequest("https://github.com.example/example/project/pull/42") &&
            !Page.PullRequest("https://github.com/example/project/pull/42/files") &&
            !Page.PullRequest("https://github.com/example/project/issues/42"),"only the actual PR conversation");
        foreach (var app in c.Items.Where(x => x.Kind == Kind.App)) {
            Check(Path.IsPathRooted(app.Path) && File.Exists(app.Path) &&
                Path.GetExtension(app.Path).Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
                c.Exact("open " + app.Name) == app, "known app " + app.Name);
        }
        foreach(var installed in c.Items.Where(x=>x.Kind==Kind.App && (x.Name=="Edge" || x.Name=="Chrome")))
            Check(Launcher.BrowserHost(c,installed.Name=="Edge" ? "msedge" : "chrome")==installed,"stay in active "+installed.Name);
        Console.WriteLine("Known applications found: {0}", c.Items.Count(x => x.Kind == Kind.App));
        foreach (var q in new[] { "open note", "notepad", "send", "write this and send", "notepad or calculator", "no open notepad", "open notepad.exe", "open prefs", "run calc", "delete", "password", "pay", "open chrome https://example.org", "open np & start", "undo", "" })
            Check(c.Exact(q) == null, q);
        Check(Arithmetic.Evaluate(" 2+3*(5-1)") == "14", "precedence");
        Check(Arithmetic.Evaluate("24 * 25%") == "6", "percent");
        Check(Arithmetic.Evaluate("-5 / 2") == "-2.5", "decimal");
        foreach (var q in new[] { "1/0", "(2+3", "2+", "NaN", "1 2", "", new string('9', 200) })
            Check(Arithmetic.Evaluate(q) == null, "bad math " + q);
        var clips = new MemoryClips();
        var now = DateTime.UtcNow;
        clips.Remember("example", now, false);
        Check(clips.Read(now).Count == 0, "off by default");
        for (int i = 0; i < 12; i++) clips.Remember(i.ToString(), now, true);
        clips.Remember("3", now, true);
        Check(clips.Read(now).Count == 10 && clips.Read(now)[0] == "3", "bounded recent copies");
        Check(clips.Read(now.AddMinutes(15)).Count == 0, "expiry");
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "owned-" + Guid.NewGuid() + ".dat");
        try {
            var p = Preferences.Load(path);
            Check(!p.Voice && !p.Auto && !p.History && p.Theme==0, "defaults");
            Check(p.Mode==ListenMode.Hold,"legacy default");
            p.Voice=true;
            Check(p.Auto,"new opt-in to voice uses Auto for clear routine commands");
            p.Auto=false; Check(p.Save() && !Preferences.Load(path).Auto,"explicit Ask persists");
            p.Voice=false;

            foreach(var word in new[]{"","x","a b","hey1","scroll down","a very long phrase","hey stop","a little more","open notepad"})
                Check(!Listening.ValidWake(word,c),"reject wake "+word);
            Check(Listening.ValidWake("hello atlas",c),"wake ok");
            Check(Listening.Match(new Transcript("hello atlas scroll down",true),"hello atlas")=="scroll down","wake prefix");
            Check(Listening.Match(new Transcript("hello atlas",true),"hello atlas")=="","arm");
            Check(Listening.Match(new Transcript("hello atlases up",true),"hello atlas")==null,"partial prefix");
            Check(Listening.Match(new Transcript("scroll down",true),"hello atlas")==null,"asleep");
            Check(Listening.Match(new Transcript("hello atlas focus search",false),"hello atlas")==null,"uncertain wake");
            Check(Listening.MayAuto(c.Exact("open notepad"),"open notepad",true),"clear named request eligible for Auto");
            Check(Listening.MayAuto(c.Exact("open a new tab"),"open a new tab",true),"clear blank-tab request needs no extra thumbs-up");
            Check(!Listening.MayAuto(Catalog.Address("https://example.com/"),"visit example.com",true),"new URL never inherits Auto");
            foreach(var reply in new[]{"yes","yes please","confirm","go ahead"}) {
                var stray=SpokenIntents.Resolve(c,new Transcript(reply,true));
                Check(stray.Item==null && !stray.AllowAuto && stray.Decision==SpokenDecision.ConfirmationWord,"scoped affirmative only "+reply);
            }
            Check(!Listening.MayAuto(c.Exact("down"),"down",true),"ambient single word asks");
            Check(Listening.MayAuto(c.Exact("scroll down"),"scroll down",true),"ambient exact command");
            var silent=new SoundGate();
            var zeros=new byte[640];
            for(int i=0;i<5000;i++)silent.Feed(zeros,()=>{throw new Exception("silence triggered");},null);
            Check(!silent.Speaking,"idle silence");
            p.Snippets.Add("test", "harmless text");
            p.Auto = true;
            Check(p.Save() && !Preferences.Load(path).Auto, "voice off gates auto");
            p.Profile=profile;
            Check(p.Save() && Preferences.Load(path).Profile==profile,"encrypted profile round trip");
            p.Profile="";
            Check(p.Save() && Preferences.Load(path).Profile=="","explicit profile deletion");
            p.ScrollBy=2;p.PreferredBrowser=1;p.PreviewTargets=true;
            Check(p.Save() && Preferences.Load(path).ScrollBy==2 && Preferences.Load(path).PreferredBrowser==1 &&
                Preferences.Load(path).PreviewTargets,"guidance preferences round trip");
            foreach(byte b in new byte[]{3,4}) {
                p.PreferredBrowser=b;
                Check(p.Save() && Preferences.Load(path).PreferredBrowser==b,"Firefox and Brave preferences round trip");
            }
            p.ScrollBy=p.PreferredBrowser=0;p.PreviewTargets=false;
            Check(Preferences.Load(path).UsePotion && Preferences.Load(path).UseNeedle,"old profiles retain both model defaults");
            foreach(bool potion in new[]{true,false}) foreach(bool needle in new[]{false,true}) {
                p.UsePotion=potion;p.UseNeedle=needle;
                Check(p.Save(),"save selected models");
                var choices=Preferences.Load(path);
                Check(!choices.ReadOnly && choices.UsePotion==potion && choices.UseNeedle==needle &&
                    (potion || !choices.CanMatch) && (needle || !choices.CanNavigate),"independent local model preferences");
            }
            p.UsePotion=p.UseNeedle=true;
            p.Voice = true;
            p.Catalog.SetAlias(p.Catalog.Items.First(x => x.Name == "Notepad"), "np");
            Check(p.Save(), "save");
            var backup = Preferences.Load(path);
            Check(backup.Auto && backup.Snippets["test"] == "harmless text" && backup.Catalog.Exact("open np") != null, "load");
            Check(backup.Mode==ListenMode.Hold,"existing settings remain manual");
            p.Theme=2;
            Check(p.Save() && Preferences.Load(path).Theme==2 && Preferences.Load(path).Auto, "dark voice bar with Auto");
            p.Mode=ListenMode.Wake;
            p.Wake="hello atlas";
            Check(p.Save() && Preferences.Load(path).Mode==ListenMode.Wake && Preferences.Load(path).Wake==p.Wake,"wake preference");
            p.Mode=ListenMode.Always;
            Check(p.Save() && Preferences.Load(path).Mode==ListenMode.Always,"always preference");
            Check(!Preferences.Load(path).Keys.Custom,"previous format gets defaults");
            string problem;
            foreach (int id in Shortcuts.Order) Check(p.Keys[id].Valid,"default "+id);
            foreach(int mask in new[]{3,5,6,7,8,9,15,16})
                Check(!new BindingKey('B',mask).Valid,"forbidden modifier set "+mask);
            foreach(int code in new[]{0,1,16,17,18,27,123,0x5b,0x5c,0xa1,256})
                Check(!new BindingKey(code).Valid,"reserved key "+code);
            Check(!p.Keys.Set(2,p.Keys[3],out problem) && problem.Contains("Dictate"),"internal duplicate");
            Check(!p.Keys.Set(2,new BindingKey('Y',1),out problem),"confirm reserved");
            var f8=new BindingKey(0x77);
            Check(f8.Held(x=>x==0x77) && !f8.Held(x=>false),"one key hold");
            foreach(int mod in new[]{1,2,4}) {
                int modifier=mod==1?18:mod==2?17:16;
                var pair=new BindingKey('G',mod);
                Check(pair.Valid && pair.Held(x=>x=='G'||x==modifier) && !pair.Held(x=>x=='G') &&
                    !pair.Held(x=>x==modifier),"both keys required "+mod);
            }
            Check(p.Keys.Set(2,f8,out problem) && p.Keys.Set(8,new BindingKey('G',2),out problem),"two new shortcuts");
            Check(p.Save(),"save custom keys");
            var saved=Preferences.Load(path);
            Check(saved.Keys[2].ToString()=="F8" && saved.Keys[8].ToString()=="Ctrl + G" &&
                saved.Wake==p.Wake && saved.Snippets["test"]=="harmless text","preserve voice and library");
            var busy=new System.Collections.Generic.HashSet<int>();
            var registry=new KeyRegistry(k=>busy.Add(k.Id), id=>busy.Remove(id));
            Check(registry.Apply(saved,false,out problem) && busy.Count==8,"registration");
            Check(registry.Resolve(f8.Id,0x77L<<16)==2 && registry.Resolve(f8.Id,0x78L<<16)==0,"stale message");
            var occupied=new BindingKey('G',4);
            busy.Add(occupied.Id);
            saved.Keys.Set(1,new BindingKey(0x79),out problem);
            saved.Keys.Set(2,occupied,out problem);
            Check(!registry.Apply(saved,true,out problem) && busy.Count==9 && !busy.Contains(saved.Keys[1].Id) &&
                registry.Has(2) && Preferences.Load(path).Keys[2].Id==f8.Id,"conflict preserves settings and bindings");
            busy.Remove(occupied.Id);
            saved.ReadOnly=true;
            Check(!registry.Apply(saved,true,out problem) && busy.Count==8 && busy.Contains(f8.Id),"write failure rollback");
            saved.ReadOnly=false;
            Check(registry.Apply(saved,true,out problem) && busy.Count==8 && !busy.Contains(f8.Id),"old registration retired");
            registry.Close();
            Check(busy.Count==0,"clean close");
            p.Voice=false;
            Check(p.Save() && Preferences.Load(path).Mode==ListenMode.Hold,"off disables mode");
            File.WriteAllText(path, "invalid");
            backup = Preferences.Load(path);
            Check(backup.ReadOnly && !backup.Auto && !backup.Save(), "damaged file preserved");
        } finally { File.Delete(path); }
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < 1000; ++i) c.Search("not");
        Console.WriteLine("{0} assertions passed. 1,000 local searches {1} ms", total, timer.ElapsedMilliseconds);
        timer.Restart();
        for (int i = 0; i < 10000; ++i) {
            var move = c.Exact("a little more up");
            if (move == null || move.Step != -1) throw new Exception("Expected small upward step");
        }
        Console.WriteLine("{0} offline scroll phrases, 10,000 matches in {1:F2} ms", c.Gestures.Count, timer.Elapsed.TotalMilliseconds);
        if (!speech) return;
        foreach(var sample in new[]{
            "open the python subreddit|www.reddit.com/r/python/",
            "open reddit programming|www.reddit.com/r/programming/",
            "open r slash linux|www.reddit.com/r/linux/",
            "open the machine learning subreddit|www.reddit.com/r/machinelearning/",
            "open the windows eleven subreddit|www.reddit.com/r/windows11/",
            "open subreddit spelled r u s t|www.reddit.com/r/rust/",
            "open the photography subreddit|www.reddit.com/r/photography/",
            "open subreddit space|www.reddit.com/r/space/",
            "visit example dot technology|example.technology/",
            "open docs dot python dot org|docs.python.org/",
            "open example dot com slash about|example.com/about",
            "go to example dot co dot uk|example.co.uk/",
            "open example dot org slash tutorials|example.org/tutorials",
            "open website spelled t e s t dot org|test.org/",
            "search the web for red pandas|www.google.com/search?q=red%20pandas"
        }) {
            var pair=sample.Split('|');
            var recognized=Speech.Decode(Spoken(pair[0]),Speech.Commands(c),CancellationToken.None);
            var web=recognized==null || !recognized.Website ? null : Catalog.Address(recognized.Text,true);
            Check(web!=null && web.Path=="https://"+pair[1] && c.CanOpen(web),"spoken web route "+sample+" recognized "+(recognized==null?"nothing":recognized.Text+" web="+recognized.Website));
        }
        foreach(var phrase in new[]{"open example dot com in edge","open the python subreddit in chrome"}) {
            var text=Speech.Decode(Spoken(phrase),Speech.Commands(c),CancellationToken.None);
            var site=text!=null && text.Website ? Catalog.Address(text.Text,true) : null;
            Check(site!=null && (phrase.EndsWith("edge") ? site.Browser=="msedge" && site.Path=="https://example.com/" :
                site.Browser=="chrome" && site.Path=="https://www.reddit.com/r/python/"),"spoken site plus browser "+phrase+" got "+(text==null?"none":text.Text));
        }
        foreach(var phrase in new[]{"open launcher","open the launcher","open a website","open git hub","go to youtube"})
            Check(ListenSample(phrase,"",c)==phrase,"spoken destination "+phrase);
        foreach(var phrase in new[]{"go back a tab","move one tab to the right","open another tab","close out this tab"})
            Check(ListenSample(phrase,"",c)==phrase,"natural tab speech "+phrase);
        if(c.Exact("open chrome")!=null)
            foreach(var phrase in new[]{"launch chrome","open chrome","open google chrome","open a new tab in chrome","new tab in chrome","open a new chrome tab",
                "open github in chrome","open another tab in chrome","close this tab","go to the second tab"})
                Check(ListenSample(phrase,"",c)==phrase,"installed browser "+phrase);
        if(c.Exact("open edge")!=null) {
            Check(ListenSample("open a new tab in edge","",c)=="open a new tab in edge","Edge tab in Always mode");
            Check(ListenSample("hello atlas bring up a new tablet","hello atlas",c)==null,"tablet is not a tab request");
        }
        foreach(var phrase in new[]{"no new tab","do not open a new tab in chrome","i have a new tab in chrome"})
            Check(ListenSample(phrase,"",c)==null,"ambient conversation stays inactive "+phrase);
        Check(ListenSample("hello atlas new tab","hello atlas",c)=="new tab","combined wake and tab request");
        var failed = false;
        foreach (var q in new[] { "focus composer", "write this", "open notepad", "scroll down", "a little more up", "up", "a little more", "send it", "open notepad and send", "a quiet morning" }) {
            byte[] audio = Spoken(q);
            timer.Restart();
            var text = Speech.Decode(audio, q == "a quiet morning" ? new string[0] : Speech.Commands(c), CancellationToken.None);
            Console.WriteLine("Synthesized {0} -> {1} in {2} ms", q, text == null ? "unavailable" : text.Text + " exact=" + text.Clear, timer.ElapsedMilliseconds);
            if (q.Contains("send")) Check(text == null || !text.Clear || c.Exact(text.Text) == null, "unsafe transcription");
            else if (q == "a quiet morning") Check(text != null && !text.Clear, "dictation must stay a preview");
            else if (text == null || !text.Clear || c.Exact(text.Text) == null || c.Exact(text.Text).Name != c.Exact(q).Name) failed = true;
        }
        Check(!failed, "recognized known commands");
        var commands = Speech.Commands(c);
        var fan=Enumerable.Repeat((byte)2,640).ToArray();
        var loud=Enumerable.Repeat((byte)16,640).ToArray();
        var room=new SoundGate();
        var roomStream=new LiveSpeech(commands,CancellationToken.None);
        for(int i=0;i<12;i++)room.Feed(loud,()=>roomStream,roomStream);
        for(int i=0;i<48;i++)room.Feed(fan,()=>roomStream,roomStream);
        Check(room.Finished && !room.TooLong,"steady noise must end a spoken turn");
        room.Clear(false);
        for(int i=0;i<100;i++)room.Feed(fan,()=>{throw new Exception("fan retriggered");},null);
        for(int i=0;i<12;i++)room.Feed(loud,()=>roomStream,roomStream);
        Check(room.Speaking,"second command over fan");
        for(int i=0;i<23;i++)room.Feed(new byte[640],()=>roomStream,roomStream);
        Check(!room.Finished,"460 ms hesitation before a quiet suffix");
        room.Feed(loud,()=>roomStream,roomStream);
        Check(room.SilenceMs==0,"suffix cancels endpoint");
        room.Reset();
        for(int i=0;i<400;i++)room.Feed(i%2==0 ? loud : fan,()=>roomStream,roomStream);
        Check(room.TooLong,"long varying input hits cutoff");
        room.Clear(true);
        for(int i=0;i<48;i++)room.Feed(fan,()=>{throw new Exception("timeout replay");},null);
        for(int i=0;i<4;i++)room.Feed(loud,()=>roomStream,roomStream);
        Check(room.Speaking,"fresh onset after timeout in a noisy room");
        room.Reset();
        for(int i=0;i<48;i++)room.Feed(fan,()=>roomStream,roomStream);
        Check(room.NoiseOnly && !room.Finished,"stationary noise alone must never finalize");
        room.Reset();
        for(int i=0;i<2;i++)room.Feed(loud,()=>roomStream,roomStream);
        for(int i=0;i<25;i++)room.Feed(new byte[640],()=>roomStream,roomStream);
        Check(room.NoiseOnly && !room.Finished,"a 40 ms click cannot finalize");
        roomStream.Finish().Wait();
        foreach (bool withdrawn in new[]{false,true}) {
            var gate = new SoundGate();
            var stream = new LiveSpeech(commands,CancellationToken.None);
            var tone = Enumerable.Repeat((byte)12,640).ToArray();
            var silence = new byte[640];
            for(int i=0;i<6;i++) gate.Feed(tone,()=>stream,stream);
            stream.CommandCapture=true;
            stream.Hypothesis("stop","",true);
            for(int i=0;i<11;i++) gate.Feed(silence,()=>stream,stream);
            Check(!gate.Finished,"keep brief hesitation inside one turn");
            if(withdrawn) stream.Hypothesis("scroll down in","",true);
            gate.Feed(silence,()=>stream,stream);
            Check(gate.Finished!=withdrawn,"240 ms requires a current short command hypothesis");
            while(!gate.Finished && gate.SilenceMs<600) gate.Feed(silence,()=>stream,stream);
            Check(gate.Finished && gate.SilenceMs==(withdrawn?600:240),"short and normal speech boundaries");
            stream.Abort();
            Check(stream.Completed.Wait(3000) && stream.Completed.Result==null,"hypothesis cannot act");
        }
        using (var cancelled = new CancellationTokenSource()) {
            var live = new LiveSpeech(commands, cancelled.Token);
            var sample = Spoken("scroll down");
            live.Write(sample,0,sample.Length);
            Thread.Sleep(220);
            Check(!live.Completed.IsCompleted, "never act during hold");
            cancelled.Cancel();
            Check(live.Completed.Wait(3000) && live.Completed.Result == null, "Esc cancels pending decode");
        }
        var tiny = new LiveSpeech(commands,CancellationToken.None);
        tiny.Write(new byte[200],0,200);
        Check(tiny.Finish().Result==null && tiny.Completed.Wait(3000), "short capture rejected");
        foreach (string phrase in new[] {"scroll down","focus composer","a little more up","a quiet morning","open notepad and send","send it"}) {
            var sample = Spoken(phrase);
            bool draft = phrase == "a quiet morning";
            var live = new LiveSpeech(draft ? new string[0] : commands,CancellationToken.None);
            for(int j=0;j<sample.Length;j+=640) live.Write(sample,j,Math.Min(640,sample.Length-j));
            var transcript = live.Finish().Result;
            if (draft) Check(transcript!=null && !transcript.Clear, "streamed preview only");
            else if (phrase.Contains("send")) Check(transcript==null || !transcript.Clear || c.Exact(transcript.Text)==null, "unsafe streamed turn");
            else Check(transcript!=null && transcript.Clear && Catalog.Clean(transcript.Text)==phrase, "streamed " + phrase);
            Check(live.Finish().Result==null, "no repeated release");
        }
        var audioNow=Spoken("scroll down");
        using(var release=new ManualResetEvent(false)) {
            var watch=Stopwatch.StartNew();
            var turn=new SpeechTurn(commands,CancellationToken.None,()=>release.WaitOne(2500));
            turn.Audio.Write(audioNow,0,audioNow.Length);
            var first=watch.Elapsed.TotalMilliseconds;
            var task=turn.Finish();
            Thread.Sleep(350);
            bool held=!task.IsCompleted;
            release.Set();
            Check(held && task.Result!=null && task.Result.Clear,"early speech retained until target verified");
            Console.WriteLine("Capture stream accepted speech at {0:F2}ms while target blocked 350ms",first);
        }
        var invalid=new SpeechTurn(commands,CancellationToken.None,()=>false);
        invalid.Audio.Write(audioNow,0,audioNow.Length);
        Check(invalid.Finish().Result==null,"failed binding discards captured result");
        Check(ListenSample("scroll down","",c)=="scroll down","always command");
        Check(ListenSample("focus search","",c)=="focus search","always focus");
        Check(ListenSample("hello atlas","hello atlas",c)=="","wake-only");
        Check(ListenSample("hello atlas scroll down","hello atlas",c)=="scroll down","joined wake command");
        Check(ListenSample("scroll down","hello atlas",c)==null,"no wake");
        Check(ListenSample("send it","",c)==null,"no sends");
        Check(ListenSample("hey batto focus search","hey batto",c)=="focus search","default wake");
        Console.WriteLine("{0} assertions passed including synthesized speech", total);
    }
    // Fast, unpaced PCM replay. Count completed boundaries independently of recognition.
    static int ReplayNoise() {
        var commands=Speech.Commands(Catalog.BrowserFixture());
        int pairs=0, exact=0, clear=0;
        foreach(string phrase in new[]{"open a new tab in firefox","scroll down","go back a tab","open the launcher"}) {
            var pcm=Spoken(phrase);
            int length=pcm.Length;
            while(length>0 && Math.Abs((int)BitConverter.ToInt16(pcm,length-2))<20)length-=2;
            foreach(int rms in new[]{0,80,120,180,240,360,540,720}) {
                var gate=new SoundGate();
                var block=new byte[640];
                var tone=Enumerable.Range(0,320).Select(i=>(int)Math.Round(Math.Sqrt(2)*rms*Math.Sin(Math.PI*i/40))).ToArray();
                int ends=0, matches=0, confident=0;
                var hum=new RoomTone();
                LiveSpeech live=null;
                for(int i=0;i<30;i++)gate.Feed(block,()=>null,null);
                for(int pass=0;pass<2;pass++) {
                    if(pass==1) { Speech.Warm(commands,""); Thread.Sleep(400); }
                    var decode= new Stopwatch();
                    for(int offset=0;offset<length+450*640;offset+=640) {
                        for(int j=0;j<640;j+=2) {
                            int v=tone[j/2]+(offset+j<length ? BitConverter.ToInt16(pcm,offset+j) : 0);
                            v=Math.Max(-32768,Math.Min(32767,v));
                            block[j]=(byte)v;block[j+1]=(byte)(v>>8);
                        }
                        hum.Filter(block);
                        gate.Feed(block,()=>{decode.Restart();return live=new LiveSpeech(commands,CancellationToken.None);},live);
                        if(gate.NoiseOnly || gate.TooLong) {
                            live.Abort();live.Completed.Wait();live=null;gate.Clear(gate.TooLong);continue;
                        }
                        if(!gate.Finished)continue;
                        var result=live.Finish().Result;
                        Console.WriteLine("Replay {0} {1} ms",pass==0?"cold":"prepared",decode.ElapsedMilliseconds);
                        ends++;
                        if(result!=null && Catalog.Clean(result.Text)==phrase) {
                            matches++;
                            if(result.Clear)confident++;
                        } else Console.WriteLine("Mismatch "+phrase+" "+rms+" -> "+(result==null?"none":result.Text));
                        live=null;gate.Clear(false);
                    }
                }
                if(live!=null) { live.Abort();live.Completed.Wait(); }
                if(ends==2)pairs++;
                if(matches==2 && ends==2)exact++;
                if(confident==2 && ends==2)clear++;
                Console.WriteLine("{0} RMS {1} ends={2} matched={3} clear={4}",phrase,rms,ends,matches,confident);
            }
        }
        Console.WriteLine("Pairs out of 32: two ends {0}, exact {1}, clear {2}",pairs,exact,clear);
        return pairs==32 && exact==32 && clear==32 ? 0 : 1;
    }
    // Real offline Windows speech, synthetic PCM only; no microphone or process launches.
    static int AppSpeech() {
        var catalog=new Catalog();catalog.AddTestBrowser("chrome",Path.Combine(Path.GetTempPath(),"BATTO fixture","chrome.exe"));
        var commands=Speech.Commands(catalog);
        int voices=0,cases=0;
        using(var synth=new SpeechSynthesizer()) foreach(var v in synth.GetInstalledVoices()) {
            if(!v.Enabled || v.VoiceInfo.Culture.Name!="en-US" ||
                !(v.VoiceInfo.Name.Contains("David") || v.VoiceInfo.Name.Contains("Zira")))continue;
            voices++;synth.SelectVoice(v.VoiceInfo.Name);
            foreach(string phrase in new[]{"open Chrome","open Notepad","do not open Chrome","my notebook is here","Chrome","send it"}) {
                byte[] pcm;
                using(var mem=new MemoryStream()) {
                    synth.SetOutputToAudioStream(mem,Speech.Pcm);synth.Speak(phrase);pcm=mem.ToArray();
                }
                foreach(double gain in new[]{1.0,.17}) {
                    var gate=new SoundGate();var hum=new RoomTone();var rng=new Random(13);
                    var block=new byte[640];LiveSpeech live=null;
                    for(int f=-10;f*640<pcm.Length+48000 && !gate.Finished && !gate.NoiseOnly && !gate.TooLong;f++) {
                        for(int j=0;j<block.Length;j+=2) {
                            int i=f*640+j;int sample=i>=0 && i+1<pcm.Length ? BitConverter.ToInt16(pcm,i) : 0;
                            short x=(short)Math.Max(-32768,Math.Min(32767,(int)(sample*gain)+rng.Next(-65,66)));
                            block[j]=(byte)x;block[j+1]=(byte)(x>>8);
                        }
                        hum.Filter(block);gate.Feed(block,()=>live=new LiveSpeech(commands,CancellationToken.None),live);
                    }
                    Transcript tr=null;
                    if(live!=null) {
                        if(gate.Finished) tr=live.Finish().Result;else {live.Abort();live.Completed.Wait();}
                    }
                    var target=tr==null ? null : catalog.Exact(tr.Text);
                    bool offered=target!=null && target.Kind==Kind.App && catalog.CanOpen(target) &&
                        (tr.ReviewApp || tr.Website || Listening.Match(tr,"")!=null);
                    bool positive=phrase=="open Chrome" || phrase=="open Notepad";
                    Check(positive ? offered && target.Name.Equals(phrase.Substring(5),StringComparison.OrdinalIgnoreCase) :
                        !offered,"app voice: "+v.VoiceInfo.Name+"/"+gain+"/"+phrase);
                    cases++;
                }
            }
        }
        Check(voices>0,"Install an en-US desktop test voice for the offline speech suite");
        Console.WriteLine("Passed {0} synthetic app voice cases ({1} voices).",cases,voices);
        return 0;
    }
    static Transcript ConfirmSample(SpeechSynthesizer synth,string phrase,double gain) {
        byte[] pcm;
        using(var m=new MemoryStream()){
            synth.SetOutputToAudioStream(m,Speech.Pcm); if(phrase!="silence" && phrase!="noise")synth.Speak(phrase); pcm=m.ToArray();
        }
        var gate=new SoundGate{AwaitingReply=true};var hum=new RoomTone();
        var random=new Random(13); LiveSpeech live=null;
        try {
            for(int f=-10;f*640<pcm.Length+48000;f++){
                var b=new byte[640];
                for(int j=0;j<640;j+=2) {
                    int off=f*640+j;int signal=off>=0 && off+1<pcm.Length ? BitConverter.ToInt16(pcm,off):0;
                    int noise=phrase=="silence" ? 0 : phrase=="noise" ? random.Next(-900,901) : random.Next(-65,66);
                    short v=(short)Math.Max(-32768,Math.Min(32767,signal*gain+noise));
                    b[j]=(byte)v;b[j+1]=(byte)(v>>8);
                }
                hum.Filter(b);gate.Feed(b,()=>live=new LiveSpeech(Voice.ApprovalWords,CancellationToken.None),live);
                if(gate.Finished || gate.NoiseOnly || gate.TooLong)break;
            }
            return live!=null && gate.Finished ? live.Finish().Result : null;
        } finally { if(live!=null) {live.Abort();live.Completed.Wait();} Array.Clear(pcm,0,pcm.Length); }
    }
    static void ApprovalSpeech(){
        using(var synth=new SpeechSynthesizer())foreach(var v in synth.GetInstalledVoices().Where(v=>v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName=="en")){
            synth.SelectVoice(v.VoiceInfo.Name);
            foreach(double gain in new[]{1.0,.17}){
                var yes=ConfirmSample(synth,"yes",gain);
                Check(yes!=null && yes.Clear && yes.Text=="yes","clear synthetic yes "+v.VoiceInfo.Name+" "+gain);
                foreach(string other in new[]{"no","guess","yesterday","I guess","yes no","do not confirm","Jess","silence","noise"}){
                    var t=ConfirmSample(synth,other,gain);
                    Check(t==null || !t.Clear || !Speech.Affirms(Catalog.Clean(t.Text)),"no false confirmation "+other);
                }
            }
        }
        Console.WriteLine("Passed "+total+" local confirmation checks");
    }
    static void CheckVoiceDiagnostics() {
        var d=new VoiceDiagnostics();var block=new byte[640];for(int i=0;i<640;i+=2)block[i+1]=0x40;
        Check(!d.Enabled && d.Begin()==null,"voice observation must be off by default");
        d.Input(block,640);Check(d.Describe()=="","no signal collected before opt-in");
        d.Enable(true);Check(d.Describe().Contains("No audio frames"),"differentiate no capture from weak recognition");
        d.Input(block,640);Check(d.Describe().Contains("Audio arrived"),"numeric indication of live input without a segment");
        d.Input(new byte[640],640);
        Check(d.Describe().Contains("strongest frame -6 dBFS") && d.Describe().Contains("latest frame silence"),"a later silent frame does not hide transient input");
        var view=Overlay.Load("Launcher");
        var opt=view.FindName("ShowVoiceDiagnostics") as System.Windows.Controls.CheckBox;
        var pane=view.FindName("VoiceDiagnosticsStatus") as System.Windows.Controls.TextBlock;
        Check(opt!=null && opt.IsChecked!=true && System.Windows.Automation.AutomationProperties.GetName(opt)!="","opt-in is off, accessible and loads from real launcher");
        Check(pane!=null && pane.Visibility==System.Windows.Visibility.Collapsed && pane.TextWrapping==System.Windows.TextWrapping.Wrap,"no visible extra panel by default");
        view.Close();
        var sample=d.Begin();sample.Feed(block,0,640);sample.Engine(.57f,true,false);sample.Engine(.46f,false,true);
        d.Report(sample,VoiceDiagnostics.Outcome.Unclear);
        var desc=d.Describe();
        Check(desc.Contains("20 ms") && desc.Contains("-6 dBFS") && desc.Contains("57/100"),"actual PCM duration, measured peak and raw engine score");
        Check(desc.Contains("free dictation") && desc.Contains("1 rejected"),"distinguish unmatched dictation from an empty microphone");
        var prior=sample;
        d.Enable(false);prior.Feed(block,0,640);prior.Engine(1f,false,false);d.Report(prior,VoiceDiagnostics.Outcome.Matched);
        Check(d.Describe()=="" && d.Begin()==null,"disable discards last attempt and ignores pending callbacks");
        d.Enable(true);d.Report(prior,VoiceDiagnostics.Outcome.Matched);
        Check(d.Describe().Contains("No audio frames") && !d.Describe().Contains("57/100"),"old session cannot report into next session");
        sample=d.Begin();sample.Feed(new byte[640],0,640);d.Report(sample,VoiceDiagnostics.Outcome.NoWords);
        Check(d.Describe().Contains("silence") && d.Describe().Contains("no words"),"handle true silence without fabricated score");
        var later=d.Begin();d.Report(sample,VoiceDiagnostics.Outcome.Matched);later.Engine(.78f,false,false);
        d.Report(later,VoiceDiagnostics.Outcome.ReviewApp);
        Check(d.Describe().Contains("confirmation") && !d.Describe().Contains("Matched a clear command"),"keep only current reason; valid but uncertain app is not authorization");
        Console.WriteLine("Passed "+total+" no-content diagnostics checks");
    }

    [STAThread] static int Main(string[] args) {
        if(args.SequenceEqual(new[]{"voice-diagnostics"})){CheckVoiceDiagnostics();return 0;}
        if(args.SequenceEqual(new[]{"confirmation-speech"})){
            try{ApprovalSpeech();return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }

        if(args.SequenceEqual(new[]{"app-speech"}))return AppSpeech();
        if(args.SequenceEqual(new[]{"vad"}))return ReplayNoise();
        if(args.SequenceEqual(new[]{"samples"})) {
            string samples=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"generated");
            Directory.CreateDirectory(samples);
            var requests=new[]{"scroll down","scroll up","show numbers","show grid","focus two","focus search",
                "what can I say here","scroll down a little","open the python subreddit","open example dot com",
                "hey batto","hey batto scroll down","hey batto open launcher","hey batto focus search",
                "hello atlas","hello atlas scroll down","hello atlas focus search","hello atlas open launcher",
                "I will review this afternoon","Please check the second figure","Thursday actually Friday",
                "this is an ordinary conversation","send it","scroll down no scroll up","stop","focus the second reply under Alex"};
            File.WriteAllLines(Path.Combine(samples,"samples.txt"),requests);
            var catalog=new Catalog();
            foreach(var phrase in requests) {
                byte[] pcm=Spoken(phrase);
                File.WriteAllBytes(Path.Combine(samples,Array.IndexOf(requests,phrase)+".pcm"),pcm);
                string wake=phrase.StartsWith("hey batto") ? "hey batto" : phrase.StartsWith("hello atlas") ? "hello atlas" : "";
                var grammar=Listening.Grammar(Speech.Commands(catalog),wake);
                var result=Speech.DecodeStream(new MemoryStream(pcm),grammar,CancellationToken.None,8000,wake);
                Console.WriteLine("Synthesized "+phrase+" -> "+(result==null ? "no match" : result.Text+" clear="+result.Clear+" guided="+result.Guided));
                if(Array.IndexOf(requests,phrase)<10 || phrase=="stop" || phrase.Contains("no scroll")) {
                    var stage=new Stopwatch();
                    var gate=new SoundGate();
                    var block=new byte[640];
                    LiveSpeech live=null;
                    string partial="";
                    stage.Start();
                    for(int offset=0;offset<pcm.Length+25600 && !gate.Finished;offset+=640) {
                        int wait=offset/32-(int)stage.ElapsedMilliseconds;
                        if(wait>0)Thread.Sleep(wait);
                        Array.Clear(block,0,block.Length);
                        if(offset<pcm.Length)Buffer.BlockCopy(pcm,offset,block,0,Math.Min(block.Length,pcm.Length-offset));
                        gate.Feed(block,()=>live=new LiveSpeech(grammar,CancellationToken.None,scope:RecoveryScope.Command),live);
                        if(live!=null && gate.SilenceMs==240)partial=live.Partial;
                    }
                    Check(live!=null && gate.Finished,"endpoint");
                    stage.Restart();
                    var final=live.Finish().Result;
                    Console.WriteLine("End "+phrase+" silence="+gate.SilenceMs+" final="+stage.ElapsedMilliseconds+"ms "+(final==null?"ignored":final.Text)+" partial="+partial);
                    if(phrase=="scroll down no scroll up")Check(final==null || !final.Clear,"reversal abstains");
                    if(phrase=="scroll down" || phrase=="scroll up" || phrase=="focus two" || phrase=="show numbers")
                        Check(Listening.Match(final,"")==phrase,"clear short command after silence: "+phrase);
                    if(phrase.StartsWith("open ") || phrase.Contains("no scroll"))
                        Check(gate.SilenceMs==600,"full window for longer requests");
                }
            }
            return 0;
        }
        try { Run(args.SequenceEqual(new[] { "speech" })); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
