using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Batto {
    enum Kind { App, Website, Focus, SearchField, Scroll, Settings, Clips, Snippets, NewSnippet, Draft, Left, Right, Restore, Answer, ReviewClose, Control, Launcher, Sites, Address, Practice, Profile, NewTab, CloseTab, CloseNamedWindow }

    sealed class Item {
        internal readonly Kind Kind;
        internal readonly string Name, Icon, Path;
        internal string Hint;
        internal string Browser {get;private set;}
        internal Item Site {get;private set;}
        internal bool RequiresNewTab {get;private set;}
        internal Item InNewTab() {
            if((Kind!=Kind.Website&&Kind!=Kind.Address) || RequiresNewTab)return this;
            var route=(Item)MemberwiseClone();route.Site=Site??this;route.RequiresNewTab=true;return route;
        }
        internal Item InBrowser(string browser) {
            if(String.IsNullOrEmpty(browser))return this;
            var route=(Item)MemberwiseClone();
            route.Site=Site??this;
            route.Browser=browser;
            route.Hint=Catalog.BrowserLabel(browser)+" · "+Hint;
            return route;
        }
        internal int Step;
        internal bool RepeatAmount,ExplicitPage;
        internal NativeUI.IUIAutomationElement Control;
        internal bool DirectFocus;
        internal Guided Guide;
        internal Func<bool> Guard;
        internal Item NamedAppForClose;
        internal Target ScrollSource;
        internal bool Launchable { get { return Kind == Kind.App || Kind == Kind.Website || Kind == Kind.Address || Kind == Kind.NewTab; } }
        internal bool OpensPanel { get { return Kind==Kind.Launcher || Kind==Kind.Sites; } }
        internal bool MovesWindow { get { return Kind==Kind.Left || Kind==Kind.Right || Kind==Kind.Restore; } }
        public ImageSource Picture { get; private set; }
        internal string Alias { get; set; }
        public string Title { get { return Name; } }
        public string Description { get { return Hint; } }
        public string Mark { get { return Icon; } }
        public string Shortcut { get { return Alias; } }

        internal Item(Kind type, string title, string hint, string icon, string path = null) {
            Kind = type; Name = title; Hint = hint; Icon = icon; Path = path; Alias = "";
            if (type == Kind.Website) {
                using (var file = typeof(Item).Assembly.GetManifestResourceStream(hint)) {
                    var frames = BitmapDecoder.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
                    Picture = frames.OrderByDescending(f => f.PixelWidth).First();
                }
            }
            if (type == Kind.App) {
                try {
                    using (var image = System.Drawing.Icon.ExtractAssociatedIcon(path)) {
                        if (image != null) Picture = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(image.Handle,
                            System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    }
                } catch (Exception) { /* Fall back to the built-in glyph. */ }
            }
            if (Picture != null) Picture.Freeze();
        }
    }

    // Captured before resolution. A still-open catalog item does not establish
    // that a spoken alias still identifies it when the user approves the turn.
    internal struct CatalogStamp {
        readonly Catalog catalog;
        readonly int revision;
        internal CatalogStamp(Catalog current) {
            catalog=current;revision=current.AliasRevision;
        }
        internal bool Matches(Catalog current) {
            return current!=null && Object.ReferenceEquals(catalog,current) && current.AliasRevision==revision;
        }
    }

    sealed partial class Catalog {
        internal readonly List<Item> Items = new List<Item>();
        internal readonly Dictionary<string,Item> Commands = new Dictionary<string,Item>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> Gestures = new Dictionary<string, int>(StringComparer.Ordinal);
        internal void ShowKeys(Shortcuts keys) {
            foreach (var item in Items) {
                if (item.Kind == Kind.Focus) item.Hint = keys[4].ToString();
                if (item.Kind == Kind.SearchField) item.Hint = keys[5].ToString();
                if (item.Kind == Kind.Scroll && Math.Abs(item.Step) == 2) item.Hint = keys[item.Step < 0 ? 6 : 7].ToString();
                if (item.Kind == Kind.Draft) item.Hint = "Edit a draft   ·   " + keys[3];
            }
        }
        internal Catalog() {
            using (var file = new StreamReader(typeof(Item).Assembly.GetManifestResourceStream("Navigation"))) {
                string line;
                while ((line = file.ReadLine()) != null) {
                    var parts = line.Split('|');
                    foreach (var phrase in parts.Skip(1)) Gestures.Add(phrase, int.Parse(parts[0], CultureInfo.InvariantCulture));
                }
            }
            Items.Add(new Item(Kind.Focus, "Focus composer", "", "\uE70F"));
            App("Notepad", Environment.SystemDirectory, "notepad.exe", "\uE70B");
            Items.Add(new Item(Kind.Website, "GitHub", "github.com", "\uE774", "https://github.com/"));
            Items.Add(new Item(Kind.Website, "YouTube", "www.youtube.com", "\uE774", "https://www.youtube.com/"));
            Items.Add(new Item(Kind.SearchField, "Focus search", "", "\uE721"));
            Items.Add(new Item(Kind.Scroll, "Scroll down", "", "\uE74B") { Step = 2 });
            Items.Add(new Item(Kind.Scroll, "Scroll up", "", "\uE74A") { Step = -2 });
            Items.Add(new Item(Kind.Scroll, "Scroll down a little", "Small step", "\uE74B") { Step = 1 });
            Items.Add(new Item(Kind.Scroll, "Scroll up a little", "Small step", "\uE74A") { Step = -1 });
            Items.Add(new Item(Kind.Website, "Wikipedia", "www.wikipedia.org", "\uE774", "https://www.wikipedia.org/"));
            Items.Add(new Item(Kind.Website, "Reddit", "www.reddit.com", "\uE774", "https://www.reddit.com/"));
            Items.Add(new Item(Kind.Website, "Pull requests", "github.com", "\uE774", "https://github.com/pulls"));
            Items.Add(new Item(Kind.Website, "Codex Reddit", "www.reddit.com", "\uE774", "https://www.reddit.com/r/codex/"));
            Items.Add(new Item(Kind.ReviewClose, "Review close pull request", "Focus the button on GitHub", "\uE774"));
            App("Calculator", Environment.SystemDirectory, "calc.exe", "\uE8EF");
            App("File Explorer", Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe", "\uE8B7");
            Items.Add(new Item(Kind.Draft, "Dictation preview", "", "\uE720"));
            Items.Add(new Item(Kind.Snippets, "Snippets", "Find saved text", "\uE8A5"));
            Items.Add(new Item(Kind.Clips, "Clipboard history", "Copies made here", "\uE77F"));
            Items.Add(new Item(Kind.NewSnippet, "New snippet", "Save text on this PC", "\uE710"));
            Items.Add(new Item(Kind.Left, "Left half", "Move window", "\uE89B"));
            Items.Add(new Item(Kind.Right, "Right half", "Move window", "\uE89C"));
            Items.Add(new Item(Kind.Restore, "Restore window", "Undo last move", "\uE7A7"));
            Items.Add(new Item(Kind.Settings, "Settings", "Voice, privacy and aliases   ·   Ctrl + ,", "\uE713"));
            using (var file = new StreamReader(typeof(Item).Assembly.GetManifestResourceStream("Commands"))) {
                string line;
                while ((line=file.ReadLine())!=null) {
                    var pair=line.Split('|');
                    Commands.Add(pair[1],Items.Single(x=>x.Name==pair[0]));
                }
            }
            ShowKeys(new Shortcuts());
            App("Paint", Environment.SystemDirectory, "mspaint.exe", "\uE790");
            App("Character Map", Environment.SystemDirectory, "charmap.exe", "\uE8D2");
            App("Snipping Tool", Environment.SystemDirectory, "SnippingTool.exe", "\uE8C8");
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if(!String.IsNullOrEmpty(local)) EditorApps(Path.Combine(local,"Programs"));
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }) {
                var root = Environment.GetFolderPath(folder);
                if (String.IsNullOrEmpty(root)) continue;
                EditorApps(root);
                App("Chrome", root, @"Google\Chrome\Application\chrome.exe", "\uE774");
                App("Edge", root, @"Microsoft\Edge\Application\msedge.exe", "\uE774");
                App("Firefox", root, @"Mozilla Firefox\firefox.exe", "\uE774");
                App("Brave", root, @"BraveSoftware\Brave-Browser\Application\brave.exe", "\uE774");
                App("OBS Studio", root, @"obs-studio\bin\64bit\obs64.exe", "\uE714");
                App("Steam", root, @"Steam\steam.exe", "\uE7FC");
                App("Audacity", root, @"Audacity\Audacity.exe", "\uE720");
                App("VLC", root, @"VideoLAN\VLC\vlc.exe", "\uE768");
                App("Word", root, @"Microsoft Office\root\Office16\WINWORD.EXE", "\uE8A5");
                App("Excel", root, @"Microsoft Office\root\Office16\EXCEL.EXE", "\uE80A");
                App("PowerPoint", root, @"Microsoft Office\root\Office16\POWERPNT.EXE", "\uE7F4");
                var blender = Path.Combine(root, "Blender Foundation");
                if (Directory.Exists(blender)) {
                    try {
                        foreach (string dir in Directory.GetDirectories(blender, "Blender *").OrderByDescending(d => d))
                            if (Regex.IsMatch(Path.GetFileName(dir), @"^Blender \d+\.\d+$"))
                                App("Blender", dir, "blender.exe", "\uE7B8");
                    } catch (IOException) { }
                      catch (UnauthorizedAccessException) { }
                }
            }
            App("Chrome",local,@"Google\Chrome\Application\chrome.exe","\uE774");
            App("Edge",local,@"Microsoft\Edge\Application\msedge.exe","\uE774");
            App("Brave",local,@"BraveSoftware\Brave-Browser\Application\brave.exe","\uE774");
            App("Firefox",local,@"Mozilla Firefox\firefox.exe","\uE774");
            var home=new Item(Kind.Launcher,"Open launcher","BATTO","\uE721");
            var sites=new Item(Kind.Sites,"Open a website","Browse websites","\uE774");
            foreach(string verb in new[]{"open","show","launch"}) {
                foreach(string name in new[]{"launcher","the launcher","batto","batto launcher"})
                    Commands[verb+" "+name]=home;
                foreach(string name in new[]{"a website","website","websites","a web site"})
                    Commands[verb+" "+name]=sites;
            }
            foreach(var item in Items.Where(i=>i.Kind==Kind.Website && new Uri(i.Path).AbsolutePath=="/")) {
                string host=new Uri(item.Path).Host.Replace("www.","");
                string label=Clean(item.Name);
                string spoken=label=="github" ? "git hub" : label=="youtube" ? "you tube" : label;
                foreach(var verb in new[]{"open","launch","go to","take me to"}) {
                    foreach(string name in new[]{label,spoken,host.Replace("."," dot "),spoken+" dot "+host.Split('.')[1]})
                        Commands[verb+" "+name]=item;
                    Commands[verb+" "+host]=item;
                }
            }
            foreach(var item in Items.Where(i=>i.Kind==Kind.App && i.Name.StartsWith("Antigravity",StringComparison.Ordinal))) {
                string suffix=item.Name=="Antigravity" ? "" : " ide";
                foreach(var verb in new[]{"open","launch","start"})
                    foreach(var name in new[]{"anti gravity","google anti gravity","google antigravity"})
                        Commands[verb+" "+name+suffix]=item;
            }
            AddTab("");
            foreach(string browser in new[]{"Chrome","Edge","Brave","Firefox"})
                if(Items.Any(x=>x.Kind==Kind.App && x.Name==browser)) AddTab(browser);
            IndexNamedTabs();
            foreach(var phrase in new[]{"close tab","close this tab","close the tab","close the current tab","close current tab","close the active tab"})
                Commands[phrase]=new Item(Kind.CloseTab,"Close this tab","Ask before closing","\uE711");
        }

        void EditorApps(string root) {
            App("Visual Studio Code",root,@"Microsoft VS Code\Code.exe","\uE943");
            App("Antigravity",root,@"Antigravity\Antigravity.exe","\uE943");
            App("Antigravity IDE",root,@"Antigravity IDE\Antigravity IDE.exe","\uE943");
        }
        void AddTab(string browser) {
            string name=browser=="" ? "New tab" : "New "+browser+" tab";
            var tab=new Item(Kind.NewTab,name,"Browser","\uE710",browser=="Edge" ? "msedge" : Clean(browser));
            Items.Add(tab);
            foreach(var prefix in new[]{"","open ","open a ","create a ","start a "}) {
                Commands[prefix+Clean(name)]=tab;
                if(browser!="") foreach(var preposition in new[]{" in "," on "})
                    Commands[prefix+"new tab"+preposition+Clean(browser)]=tab;
            }
            if(browser!="") {
                foreach(var prefix in new[]{"open a tab in ","a new tab in ","give me a new tab in ","can i get a new tab in "})
                    Commands[prefix+Clean(browser)]=tab;
                var full=browser=="Chrome" ? "google chrome" : browser=="Edge" ? "microsoft edge" :
                    browser=="Firefox" ? "mozilla firefox" : "brave browser";
                foreach(var verb in new[]{"open","launch","start"})Commands[verb+" "+full]=Items.Single(x=>x.Kind==Kind.App && x.Name==browser);
                Commands["new tab in "+full]=Commands["open a new tab in "+full]=tab;
                Commands["in "+Clean(browser)+" open a new tab"]=tab;
            }
        }

        void App(string name, string root, string file, string icon) {
            if (String.IsNullOrEmpty(root) || Items.Any(x => x.Kind==Kind.App && x.Name == name)) return;
            var path = Path.Combine(root, file);
            if (File.Exists(path)) Items.Add(new Item(Kind.App, name, "Application", icon, path));
        }

        internal static string Clean(string value) {
            return Regex.Replace(value.Trim().ToLowerInvariant(), @"\s+", " ");
        }

        internal static readonly string[] Courtesy={"please","can you","could you","would you","can you please","could you please"};
        internal static readonly string[] OpenVerbs={"open up","bring up","pull up","show me"};
        internal static string CommandText(string input) {
            string q=Clean(input);
            // Only strip whole request boundaries. Keep negations and alternatives intact.
            for(int i=Courtesy.Length-1;i>=0;i--) {
                var prefix=Courtesy[i]+" ";
                if(q.StartsWith(prefix,StringComparison.Ordinal)) { q=q.Substring(prefix.Length); break; }
            }
            if(q.EndsWith(" please",StringComparison.Ordinal)) q=q.Substring(0,q.Length-7);
            foreach(var verb in OpenVerbs)
                if(q.StartsWith(verb+" ",StringComparison.Ordinal)) return "open "+q.Substring(verb.Length+1);
            return q;
        }

        internal static bool AliasShape(string value) {
            return value!=null && System.Text.RegularExpressions.Regex.IsMatch(value,@"\A[a-z][a-z0-9]{0,17}\z");
        }
        internal int AliasRevision {get;private set;}
        internal bool SetAlias(Item item, string value) {
            string alias = Clean(value);
            if (alias.Length != 0 && (!AliasShape(alias) ||
                Regex.IsMatch(alias, "^(no|not|or|and|stop|cancel|never|send|submit|pay|buy|password|delete|remove|open|launch|start|search|find|focus|write|dictate|reply|run|undo|launcher|batto|website|websites)$") ||
                Gestures.ContainsKey(alias) || Commands.ContainsKey(alias) || Items.Any(x => Clean(x.Name) == alias || (x != item && x.Alias == alias)))) return false;
            if(item.Alias!=alias) { item.Alias=alias; AliasRevision++; }
            return true;
        }

        static int Rank(Item x, string q) {
            var name = Clean(x.Name);
            if (q == x.Alias || q == name) return 0;
            if (x.Alias.StartsWith(q, StringComparison.Ordinal) || name.StartsWith(q, StringComparison.Ordinal)) return 1;
            if (name.Contains(q)) return 2;
            int i = 0;
            foreach (char ch in name) if (ch == q[i] && ++i == q.Length) return 3;
            return 4;
        }

        internal List<Item> Search(string input) {
            if(input.Length>4096)return new List<Item>();
            string query = CommandText(input);
            if (query == "") return new List<Item>(Items);
            int step;
            if (Gestures.TryGetValue(query, out step) && step != 0 && step != 3) {
                // Keep an explicit viewport amount through the palette's Enter route.
                var gesture=Gesture(query,step);
                if(gesture.Guide!=null)return new List<Item>{gesture};
                return Items.Where(x => x.Kind == Kind.Scroll && x.Step == step).ToList();
            }
            string answer = Arithmetic.Evaluate(query.Replace('×', '*').Replace('÷', '/'));
            if (answer != null)
                return new List<Item> { new Item(Kind.Answer, answer, "Copy result", "\uE8EF") };
            var route=Exact(input);
            if (route!=null) return new List<Item> { route };
            var address=Address(input);
            if(address!=null)return new List<Item> { address };
            if(input.Length>128 || (WebRequest(query) && (query.Contains("://") || query.Contains(" dot ") || query.Contains("/"))))
                return new List<Item>();
            var terms = Regex.Replace(query, @"^(open|launch|start|find|search for|search) ", "")
                .Split(new[] { " or " }, StringSplitOptions.RemoveEmptyEntries);
            return Items.Select(x => new { Row = x, Score = terms.Min(q => Rank(x, q)) })
                .Where(r => r.Score < 4).OrderBy(r => r.Score).Select(r => r.Row).ToList();
        }

        internal Item Scroll(string q) {
            int step;
            if(!Gestures.TryGetValue(q,out step))return null;
            return Gesture(q,step);
        }
        internal static Item Gesture(string q,int step) {
            if(Math.Abs(step)==2 && Regex.IsMatch(q,@"\b(?:one|a) page\b|\Apage (up|down)\z"))
                return MeasuredPage(step,false);
            bool page=step==3 && (q=="one more page" || q=="another page");
            return new Item(Kind.Scroll,q,"Scroll","\uE8CB") {
                Step=step, RepeatAmount=step==3 && !page, ExplicitPage=page
            };
        }

        internal static Item MeasuredPage(int step,bool half) {
            string text="scroll "+(step<0?"up":"down")+(half?" half a page":" one page");
            return new Item(Kind.Scroll,text,"Scroll","\uE8CB") {
                Step=step, Guide=new Guided{Verb="pane",Text=text}
            };
        }

        // Only a complete final turn may propose an automatic action. Search never activates a row.
        internal Item Exact(string phrase) {
            string command=CommandText(phrase);
            string q=command.TrimEnd('?','!','.');
            var scroll=Scroll(q);
            if(scroll!=null) return EnglishRequest.BareQuestion(phrase)?null:scroll;
            if(q.Length>180)return null;
            var navigation=SemanticNavigation(phrase);if(navigation!=null)return navigation;
            if(EnglishRequest.BareQuestion(phrase))return null;
            // Preserve the original question after the semantic parser declines it.
            // A polite request already validated above retains its normal route.
            bool question=command.TrimEnd('.','!').EndsWith("?",StringComparison.Ordinal);
            var item=Known(q) ?? BrowserRequest(q);
            return question && item!=null && item.Launchable ? null : item;
        }

        // The first search result can have a different name and purpose from
        // the raw input. Do not give it the authority of an explicit selection.
        internal bool NeedsClarification(string input,Item first=null) {
            if(String.IsNullOrWhiteSpace(input))return false;
            string q=CommandText(input);
            bool question=EnglishRequest.BareQuestion(input);
            bool alternatives=q.Contains(" or ");
            bool launch=Regex.IsMatch(q,@"\A(?:open|launch|start|visit|restore|go to|take me to) ");
            bool collision=first!=null && q.Length<=128 && NavigationVocabulary().Ambiguous(q);
            bool spokenAddress=q.Contains(" dot ") || q.Contains(" slash ");
            bool review=question || alternatives || launch || collision;
            bool canReviewAddress=first==null || first.Kind==Kind.Address;
            if(spokenAddress || (review && canReviewAddress)) {
                bool unclear;
                var address=ResolveAddress(input,false,out unclear);
                if(unclear)return true;
                if(address!=null && canReviewAddress)return false;
            }
            if(!review)return false;
            if((first==null || first.Kind==Kind.Control && first.Name==input) &&
                (LiteralDraft.IsRequest(input) || Regex.IsMatch(Clean(input),@"\A(?:draft |search using )") ||
                 Guided.Parse(input)!=null))return false;
            // A typed launch can display fuzzy hits, but Enter must not silently
            // pick one. With no row, an unambiguous request can still get a review.
            if(alternatives || collision)return true;
            var exact=Exact(input);
            if(exact==null)return question || first!=null || AmbiguousLaunch(input);
            return first!=null && (first.Kind!=exact.Kind || first.Name!=exact.Name ||
                   first.Path!=exact.Path || first.Browser!=exact.Browser || first.RequiresNewTab!=exact.RequiresNewTab);
        }

        internal bool AmbiguousLaunch(string text) {
            string q=CommandText(text).TrimEnd('?','!','.');
            var match=Regex.Match(q,@"^(?:open|launch|start|go to|take me to) (?:the )?([a-z0-9 ]+)$");
            return match.Success && (text.IndexOf('?')>=0 || NavigationVocabulary().Ambiguous(match.Groups[1].Value));
        }
        Item Known(string q) {
            Item route;
            if(AmbiguousLaunch(q))return null;
            var match = Regex.Match(q, @"^(open|launch|start) ([a-z0-9 ]+)$");
            if (Commands.TryGetValue(q,out route)) return route;
            if (!match.Success) return null;
            string name = match.Groups[2].Value;
            var choices=Items.Where(x=>x.Launchable && (Clean(x.Name)==name || x.Alias==name)).Take(2).ToArray();
            return choices.Length==1 ? choices[0] : null;
        }

        internal static int FollowUp(int request, int direction, bool samePage, long ageMs) {
            if ((request != 0 && request != 3) || (direction != 1 && direction != -1) ||
                !samePage || ageMs < 0 || ageMs > 10000) return 0;
            return direction * (request == 0 ? 1 : 2);
        }

        internal bool CanShow(string phrase) {
            var q = Clean(phrase);
            if (q.Length == 0 || q.Length > 128 || SpokenIntents.Refusal.IsMatch(q)) return false;
            return q.StartsWith("search ") || q.StartsWith("find ") || Search(q).Count > 0;
        }
    }

    // A small arithmetic grammar. No expression evaluator, scripting or shell interpretation.
    sealed class Arithmetic {
        readonly string source;
        int pos;
        Arithmetic(string text) { source = text; }
        bool Take(char c) {
            while (pos < source.Length && source[pos] == ' ') pos++;
            if (pos == source.Length || source[pos] != c) return false;
            pos++;
            return true;
        }
        decimal Factor() {
            if (Take('-')) return -Factor();
            decimal value;
            if (Take('(')) {
                value = Sum();
                if (!Take(')')) throw new FormatException();
            } else {
                int start = pos;
                while (pos < source.Length && "0123456789.".IndexOf(source[pos]) >= 0) pos++;
                value = decimal.Parse(source.Substring(start, pos - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            }
            return Take('%') ? value / 100m : value;
        }
        decimal Product() {
            decimal n = Factor();
            while (true) {
                if (Take('*')) n *= Factor();
                else if (Take('/')) n /= Factor();
                else return n;
            }
        }
        decimal Sum() {
            decimal n = Product();
            while (true) {
                if (Take('+')) n += Product();
                else if (Take('-')) n -= Product();
                else return n;
            }
        }
        internal static string Evaluate(string input) {
            if (input.Length > 128 || !Regex.IsMatch(input, @"^[0-9. ()%+\-*/]+$")) return null;
            try {
                var calc = new Arithmetic(input);
                decimal answer = calc.Sum();
                return calc.pos == input.Length ? answer.ToString("G29", CultureInfo.InvariantCulture) : null;
            } catch (FormatException) { return null; }
              catch (ArithmeticException) { return null; }
        }
    }
}
