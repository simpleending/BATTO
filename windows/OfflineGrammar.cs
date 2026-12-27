using System;
using System.Collections.Generic;

namespace Batto {
    enum RecoveryScope { None, Wake, Command, ReplyChrome, ReplyNotepad, ReplyNewTab, ReplyCloseTab, ReplyLocalApp, ReplyBoundCloseTab }
    // The decoder only suggests words. This narrow vocabulary is deliberately not the general
    // control resolver. No dictation, shell, URL, send, payments, filenames or arbitrary apps.
    static class OfflineGrammar {
        internal static string Clean(string value) {
            if(String.IsNullOrEmpty(value) || value.Length>96)return "";
            foreach(char c in value)if(c<32 || c>126)return "";
            var s=value.Trim().ToLowerInvariant().TrimEnd('.','!');
            s=Voice.NormalizeReply(s);
            return s.Trim();
        }
        static string Command(string s) {
            switch(s) {
            case "open chrome": case "open google chrome":return "open chrome";
            case "open notepad":return s;
            case "open new tab":case "open a new tab":return "open a new tab";
            case "close this tab":case "close the tab":return "close this tab";
            default:return "";
            }
        }
        static bool Affirm(string s){return Speech.Affirms(s);}
        static bool Neg(string s){return Voice.Negative(s);}
        // Registered reply grammars alone can request corroboration. Keep an
        // explicit "no" or "cancel" immediate even if the other engine is busy.
        internal static bool NeedsReplyCheck(string[] grammar,Transcript native) {
            if(native==null || !Voice.ReplyGrammar(grammar))return false;
            string word=Voice.NormalizeReply(native.Text);
            if(Neg(word))return word=="stop" || Array.IndexOf(Voice.NoWords,word)<0;
            return native.Clear && Array.IndexOf(grammar,word)>=0;
        }

        // The local opinion is a veto, never a replacement for the bound reply.
        // Only ordinary affirmatives in this grammar can substitute for each
        // other. A protected target echo must agree in full.
        internal static Transcript CheckReply(string[] grammar,Transcript native,string alternate) {
            if(!NeedsReplyCheck(grammar,native))return native;
            string before=Clean(native.Text), heard=Clean(alternate);
            if(Neg(before)) {
                if(heard=="")return native;
                return (before=="stop"?heard=="stop":Neg(heard))?native:null;
            }
            if(before=="" || heard=="" || native.Fragmented || native.Guided || native.ReviewApp || native.ReviewTab)return null;
            return before==heard || (Affirm(before) && Affirm(heard) && Array.IndexOf(grammar,heard)>=0)?native:null;
        }
        // An ordinary weak answer can nominate a replay only on the registered
        // grammar. A generic dictation or another pending action cannot opt in.
        internal static string ScrollReplyWord(string[] grammar,RecoveryScope scope,Transcript native) {
            if(scope!=RecoveryScope.None || !Object.ReferenceEquals(grammar,Voice.ApprovalWords) ||
               native==null || native.Clear || native.Guided || native.ReviewApp || native.ReviewTab ||
               native.Fragmented || native.Offline)return "";
            string word=Clean(native.Text);
            return Affirm(word)?word:"";
        }
        static bool Blocks(string s){
            foreach(var w in s.Replace("'","").Replace(","," ").Replace("."," ").Split(' '))
                if(w=="not"||w=="dont"||w=="never"||w=="no"||w=="nah"||w=="nope"||w=="cancel"||w=="stop"||w=="and"||w=="or"||w=="instead")return true;
            return false;
        }
        internal static RecoveryScope ForProposal(Item item) {
            if(item==null)return RecoveryScope.None;
            if(item.Kind==Kind.NewTab)return RecoveryScope.ReplyNewTab;
            if(item.Kind==Kind.CloseTab)return RecoveryScope.ReplyCloseTab;
            if(item.Kind!=Kind.App)return RecoveryScope.None;
            var n=Clean(item.Name);
            return n=="google chrome" || n=="chrome" ? RecoveryScope.ReplyChrome :
                 n=="notepad" ? RecoveryScope.ReplyNotepad : RecoveryScope.ReplyLocalApp;
        }
        // Command words are not interchangeable: only explicit verbs for the same
        // installed catalog row can corroborate one another between recognizers.
        sealed class RoutineSet : HashSet<string> {
            internal readonly Dictionary<string,string> Apps=new Dictionary<string,string>(StringComparer.Ordinal);
            internal readonly Dictionary<string,string> Sites=new Dictionary<string,string>(StringComparer.Ordinal);
            internal readonly HashSet<string> PauseControls=new HashSet<string>(StringComparer.Ordinal);
            internal NavigationLexicon Navigation;
            internal RoutineSet():base(StringComparer.Ordinal){}
        }
        static string LocalApp(HashSet<string> vocabulary,string text) {
            var set=vocabulary as RoutineSet;
            if(set==null || text=="" || Blocks(text))return "";
            string name, key=Catalog.CommandText(text);
            return set.Apps.TryGetValue(key,out name)?name:"";
        }
        internal static HashSet<string> RoutineVocabulary(Catalog catalog) {
            var words=new RoutineSet { Navigation=catalog.NavigationVocabulary() };
            foreach(var pair in catalog.Commands){
                var k=pair.Value.Kind;var s=pair.Key;
                if(!s.Contains(" ") || Blocks(s))continue;
                if(k==Kind.Focus || k==Kind.SearchField)words.PauseControls.Add(s);
                if(k==Kind.App && (s.StartsWith("open ",StringComparison.Ordinal) || s.StartsWith("launch ",StringComparison.Ordinal) || s.StartsWith("start ",StringComparison.Ordinal)) ||
                    k==Kind.Focus || k==Kind.SearchField || k==Kind.Left || k==Kind.Right || k==Kind.Restore || k==Kind.NewTab || k==Kind.Launcher || k==Kind.Sites)words.Add(s);
            }
            foreach(var i in catalog.Items){if(i.Kind!=Kind.App)continue;foreach(string verb in new[]{"open ","start ","launch "}){words.Add(verb+Catalog.Clean(i.Name));if(i.Alias!="")words.Add(verb+i.Alias);}}
            foreach(string phrase in words){
                if(!(phrase.StartsWith("open ",StringComparison.Ordinal)||phrase.StartsWith("start ",StringComparison.Ordinal)||phrase.StartsWith("launch ",StringComparison.Ordinal)))continue;
                var item=catalog.Exact(phrase);
                if(item==null || item.Kind!=Kind.App || !catalog.CanOpen(item))continue;
                string canonical="open "+Catalog.Clean(item.Name);
                if(Object.ReferenceEquals(catalog.Exact(canonical),item))words.Apps[phrase]=canonical;
            }
            foreach(var pair in catalog.Gestures)if(pair.Key.StartsWith("scroll ",StringComparison.Ordinal)){
                words.Add(pair.Key);
                if(pair.Value==-2 || pair.Value==-1 || pair.Value==1 || pair.Value==2)words.PauseControls.Add(pair.Key);
            }
            // Existing non-mutating navigation commands; the ordinary router still verifies the
            // target and honours the user's existing preview preference. No arbitrary UI clicks.
            foreach(var s in new[]{"zoom in","zoom out","reset zoom","next tab","previous tab","show numbers","show grid","show links","show tabs","next match","previous match"})words.Add(s);
            foreach(var kv in catalog.NamedTabs) {
                if(!catalog.CanOpen(kv.Value))continue;
                words.Sites[kv.Key]="open a new "+Catalog.Clean(kv.Value.Name)+" tab"+
                    (kv.Value.Browser==null ? "" : " in "+Catalog.Clean(Catalog.BrowserLabel(kv.Value.Browser)));
            }
            return words;
        }
        // Punctuation inserted at a pause is not a new word. This normalization is only
        // for two final decoders agreeing on a complete, catalogued focus/directional-scroll
        // phrase. It never interprets apps, addresses, approvals, lone directions or chains.
        static string PausedControl(RoutineSet set,string raw) {
            if(set==null || String.IsNullOrEmpty(raw) || raw.Length>96)return "";
            foreach(char c in raw)if(c<32 || c>126)return "";
            string[] tokens=raw.Trim().ToLowerInvariant().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            if(tokens.Length<2)return "";
            for(int i=0;i<tokens.Length;i++){
                string word=tokens[i];
                if(word.EndsWith(".",StringComparison.Ordinal) || (i+1<tokens.Length && word.EndsWith(",",StringComparison.Ordinal)))
                    word=word.Substring(0,word.Length-1);
                if(word.Length==0)return "";
                foreach(char c in word)if(c<'a'||c>'z')return "";
                tokens[i]=word;
            }
            string complete=String.Join(" ",tokens);
            return !Blocks(complete) && set.PauseControls.Contains(complete) ? complete : "";
        }
        static string NamedSite(HashSet<string> vocab,string text) {
            var set=vocab as RoutineSet;string canonical;
            return set!=null && !Blocks(text) && set.Sites.TryGetValue(Catalog.CommandText(text),out canonical)?canonical:"";
        }
        internal static string RoutineName(HashSet<string> vocabulary,string phrase){
            string text=Clean(phrase);
            var app=LocalApp(vocabulary,text);
            if(app!="")return app;
            var set=vocabulary as RoutineSet;
            if(set!=null && !Blocks(text)) {
                var intent=set.Navigation.Parse(text);
                if(intent!=null) {
                    string key=Catalog.NavigationKey(intent);
                    return intent.SameDestination(set.Navigation.Parse(key)) ? key : "";
                }
            }
            return NamedSite(vocabulary,text);
        }
        // Observation only, used for the opt-in session diagnostics. It never promotes
        // Transcript.Clear, supplies a target or changes an execution decision.
        internal static bool DiagnosticKnownRoutine(HashSet<string> vocabulary,string raw) {
            string words=Clean(raw);
            return vocabulary!=null && words!="" && !Blocks(words) &&
                (vocabulary.Contains(words) || RoutineName(vocabulary,words)!="");
        }
        internal static string[] VerificationWords(HashSet<string> vocabulary){
            var set=vocabulary as RoutineSet;
            if(set==null)return new string[0];
            var words=new List<string>(set.Apps.Keys);words.AddRange(set.Sites.Keys);return words.ToArray();
        }
        // Only a complete directional request from the installed gesture catalog can
        // nominate a scroll for acoustic replay. No inference from a bare direction.
        internal static string ScrollReplayName(HashSet<string> vocabulary,string raw) {
            var set=vocabulary as RoutineSet;
            string q=PausedControl(set,raw);
            string[] words=q.Split(' ');
            if(words[0]!="scroll" || (words.Length!=2 && words.Length!=4))return "";
            // Preserve the explicit page noun. Acoustic confirmation must match
            // the whole catalog entry, including the direction and any amount.
            if(words.Length==4 && words[1]=="the" && words[2]=="page")
                return words[3]=="up" || words[3]=="down" ? q : "";
            if(words[1]!="up" && words[1]!="down")return "";
            return words.Length==2 || (words[2]=="a" && (words[3]=="bit" || words[3]=="little")) ? q : "";
        }
        internal static string[] ScrollVerificationWords(HashSet<string> vocabulary) {
            var set=vocabulary as RoutineSet;
            return set==null ? new string[0] : new List<string>(set.PauseControls).ToArray();
        }
        static bool CompatibleScrollPrefix(string text,string expected) {
            if(text=="")return true;
            if(text.EndsWith(" the",StringComparison.Ordinal) || text.EndsWith(" that",StringComparison.Ordinal))
                text=text.Substring(0,text.LastIndexOf(' '));
            return text=="scroll" || text==expected;
        }
        static bool CommandHead(string head) {
            switch(head){
            case "open":case "launch":case "start":case "close":case "run":case "send":case "delete":
            case "pay":case "post":case "submit":case "install":case "remove":case "switch":case "read":
            case "type":case "write":case "press":case "click":case "visit":case "search":case "show":
            case "scroll":case "move":case "copy":case "paste":case "lock":case "unlock":case "go":
            case "pause":case "abort":case "undo":case "wrong":
            case "confirm":case "yes":case "yeah":case "yep":return true;
            }
            return false;
        }
        // A push-to-talk review is never a Transcript or an Auto decision. Keep
        // only a direction, and refuse competing operations, qualifiers and vetoes.
        internal static int ScrollReviewStep(Transcript first,string guess,HashSet<string> vocabulary) {
            if(first!=null && (first.Fragmented || first.Offline))return 0;
            var words=ScrollReplayName(vocabulary,guess);
            // Reuse the English envelope only for an explicit review. Do not
            // change the exact acoustic replay vocabulary or infer a missing
            // direction, amount, target or follow-up from a partial utterance.
            if(words=="" && guess!=null && guess.Length<=96) {
                var body=EnglishRequest.Body(guess);
                if(body=="scroll up" || body=="scroll down")words=ScrollReplayName(vocabulary,body);
            }
            int step=words=="scroll up" ? -2 : words=="scroll down" ? 2 : 0;
            if(step==0 || first==null)return step;
            if(first.Clear || first.Guided || first.Website || first.ReviewTab || first.ReviewApp)return 0;
            string q=Clean(first.Text);
            // A fully understood request such as "would you mind scrolling up"
            // has a direction of its own. It must agree with the other decoder.
            // Preserve the separate verification path for bare catalog commands.
            if(q!="" && q!=words && !Blocks(q) && EnglishRequest.Body(first.Text)==words)return step;
            if(q=="" || first.Text.Contains("?") || Blocks(q) || Voice.Negative(q) || Speech.Affirms(q) ||
                vocabulary.Contains(q) || RoutineName(vocabulary,q)!="")return 0;
            string[] tokens=Catalog.CommandText(q).Split(' ');
            if(tokens.Length>4)return 0;
            foreach(string token in tokens)
                if(CommandHead(token) || token=="up" || token=="down" || token=="should" ||
                    token=="would" || token=="could" || token=="hold" || token=="wait" ||
                    token.EndsWith("n't",StringComparison.Ordinal))return 0;
            return step;
        }
        internal static string MissingRoutineConfirmation(Transcript first,string guess,HashSet<string> vocabulary) {
            if(first!=null && (first.Fragmented || first.Offline))return "";
            var scroll=ScrollReplayName(vocabulary,guess);
            if(scroll!="") {
                if(first==null)return scroll;
                if(first.Clear || first.Guided || first.ReviewTab || first.ReviewApp || first.Website)return "";
                string primary=Clean(first.Text);
                if(primary=="" && !String.IsNullOrWhiteSpace(first.Text))return "";
                return CompatibleScrollPrefix(primary,scroll) ? scroll : "";
            }
            var name=RoutineName(vocabulary,guess);
            if(name=="")return "";
            if(first==null)return name;
            var text=Clean(first.Text);
            if(first.Text!=null && first.Text.Trim()!="" && text=="")return "";
            if(!first.Clear && !first.Guided && !Blocks(text)) {
                var set=vocabulary as RoutineSet;
                var prefix=set==null?null:set.Navigation.Parse(text);
                var full=set==null?null:set.Navigation.Parse(guess);
                // A lossy "new tab" does not corroborate a destination. It only
                // licenses replay of the whole recording against the actual wording,
                // other targets and open dictation, never a silent launch on its own.
                if(prefix!=null && prefix.Id=="" && prefix.NewTab && full!=null && full.Id!="" &&
                   full.NewTab && (prefix.Browser=="" || prefix.Browser==full.Browser))return name;
            }
            // A second pass cannot override an explicit different action, negative or competing app.
            if(first.Clear || first.Guided || first.ReviewTab || first.Website || Blocks(text) ||
                RoutineName(vocabulary,text)!="")return "";
            // Do not reinterpret an intelligible but incompatible intent as an app launch.
            return CommandHead(Catalog.CommandText(text).Split(' ')[0]) ? "" : name;
        }
        internal static bool CanTry(Transcript native,RecoveryScope scope,HashSet<string> routines=null) {
            if(scope==RecoveryScope.None)return false;
            if(native==null)return true;
            string word=Clean(native.Text);
            if(native.Clear || Blocks(word))return false;
            // Windows assigns the direction to a fixed rule but dictates the
            // pane name. Only these two slots may seek independent evidence.
            if(native.Guided)return scope==RecoveryScope.Command && !native.Fragmented &&
                !native.Website && !native.ReviewApp && !native.ReviewTab && !native.Offline &&
                (word.StartsWith("scroll down in ",StringComparison.Ordinal) ||
                 word.StartsWith("scroll up in ",StringComparison.Ordinal));
            // Windows can label a perfectly ordinary weak local phrase as eligible
            // for its web grammar. Only a catalogued installed app may cross here.
            if(native.Website && scope!=RecoveryScope.Command) {
                // SAPI also marks literal words from its local grammar as web-eligible.
                // No URLs, generic browser commands or unrelated words enter the reply path.
                if(scope==RecoveryScope.ReplyBoundCloseTab)return Voice.BoundCloseWord(word);
                return (scope==RecoveryScope.ReplyChrome || scope==RecoveryScope.ReplyNotepad || scope==RecoveryScope.ReplyLocalApp ||
                    scope==RecoveryScope.ReplyNewTab) && (Affirm(word) || word=="confirm launch");
            }
            // In ordinary command mode the configured free decoder gets a completed
            // turn even when the OS address grammar guessed unfamiliar words. Its
            // output must still pass semantic agreement or an independent replay.
            if(scope==RecoveryScope.Command && routines is RoutineSet)return true;
            return !native.Website || (scope==RecoveryScope.Command && RoutineName(routines,word)!="");
        }
        internal static Transcript Pick(Transcript native,string alternate,RecoveryScope scope,HashSet<string> routines=null,string wake="") {
            // Multiple Windows segments or a rejected span can leave only
            // part of a command. A second decoder cannot restore authority to
            // that fragment or corroborate a prior result from itself.
            if(scope==RecoveryScope.Command && native!=null) {
                if(native.Fragmented && !Neg(native.Text))return null;
                if(native.Offline)return native;
            }
            if(!CanTry(native,scope,routines))return native;
            string before=native==null?"":Clean(native.Text), heard=Clean(alternate);
            if(native!=null && native.Guided) {
                // CanTry admits only a completed named scroll here. Keep
                // the original name and never substitute the other guess.
                var pane=PaneRequest.Parse(before);
                var other=PaneRequest.Parse(heard);
                if(pane==null || other==null || pane.Name=="" || pane.Name!=other.Name ||
                    pane.Direction!=other.Direction || Blocks(heard))return null;
                return new Transcript(native.Text,false,guided:true,offline:true);
            }
            // A complete, literal fallback for the brand name; never accept approximate people/nouns
            // (e.g. "Beto", "battle", "bottle") or a wake-plus-command from free transcription.
            if(scope==RecoveryScope.Wake)return wake!="" && (heard==wake || wake=="hey batto" && heard=="start voice") &&
                (before=="" || before==wake || before==heard) ?
                new Transcript(wake,true,offline:true):native;
            if(scope!=RecoveryScope.Command){
                // Stopping listening and dismissing one proposal are distinct effects.
                if(Neg(heard))return new Transcript(heard=="stop"?"stop":"no",false,offline:true);
                // A bare guess cannot approve, even if the decoder printed "yes". A target echo
                // may confirm a uniquely bound benign action; it cannot authorize closing a tab.
                if(scope==RecoveryScope.ReplyBoundCloseTab) {
                    // A single short alternate never authorizes a tab operation.
                    bool natural=Voice.BoundCloseWord(heard) && Voice.BoundCloseWord(before);
                    return natural || (Voice.GuardedAffirm(Kind.CloseTab,heard) && heard==before) ?
                        new Transcript(heard,true,offline:true):native;
                }
                if(scope==RecoveryScope.ReplyCloseTab)return Voice.GuardedAffirm(Kind.CloseTab,heard) && before==heard ?
                    new Transcript(heard,true,offline:true):native;
                bool same=Affirm(heard) && Affirm(before);
                string echo=scope==RecoveryScope.ReplyChrome?"yes open chrome":
                    scope==RecoveryScope.ReplyNotepad?"yes open notepad":
                    scope==RecoveryScope.ReplyNewTab?"yes open a new tab":"";
                // The full product name can be hard to hear. "Confirm launch" names the already
                // displayed app action; it is never valid for a tab, URL, or outside a pending ticket.
                bool matchedEcho=(scope==RecoveryScope.ReplyChrome || scope==RecoveryScope.ReplyNotepad || scope==RecoveryScope.ReplyLocalApp) &&
                    (heard=="confirm launch" || heard=="yes open the app");
                foreach(var y in Voice.YesWords)if(echo!="" && heard==y+echo.Substring(3))matchedEcho=true;
                return same || (matchedEcho && (before=="" || before==heard || Affirm(before))) ?
                    new Transcript("yes",true,offline:true):native;
            }
            // The independent recognizers need not agree on spelling, word order or
            // politeness. They MUST agree on one complete operation, target, tab
            // disposition and browser. Silence, incompatible text and a partial
            // hypothesis are not extra evidence. A single decoder cannot authorize.
            var lex=routines as RoutineSet;
            if(lex!=null && before!="") {
                var primary=lex.Navigation.Parse(before);
                if(primary!=null && heard!="") {
                    string expected=Catalog.NavigationKey(primary);
                    if(!primary.SameDestination(lex.Navigation.Parse(expected)))return null;
                    var other=lex.Navigation.Parse(heard);
                    if(other==null || other.Id!=primary.Id || other.Site!=primary.Site ||
                       other.Browser!=primary.Browser || other.NewTab!=primary.NewTab ||
                       Catalog.NavigationKey(other)!=expected)return null;
                    return new Transcript(expected,true,offline:true);
                }
            }
            string site=NamedSite(routines,before);
            if(site!="") {
                if(site==NamedSite(routines,heard))return new Transcript(site,true,offline:true);
                if(heard!="")return null;
            }
            string app=LocalApp(routines,before);
            if(app!=""){
                if(app==LocalApp(routines,heard))return new Transcript(app,true,offline:true);
                // A complete, incompatible free transcription cannot confirm a
                // lossy constrained app word, including a negation or joined command.
                if(heard!="")return null;
            }
            if(routines!=null && before!="" && before==heard && routines.Contains(heard))return new Transcript(heard,true,offline:true);
            if(lex!=null && native!=null && !native.ReviewApp && !native.ReviewTab) {
                string control=PausedControl(lex,native.Text);
                if(control!="" && control==PausedControl(lex,alternate))return new Transcript(control,true,offline:true);
                // A weak Windows result may contain several joined segments or omit
                // rejected speech. Only one whole, independent match can corroborate
                // an endpoint or the existing document-bound repeat operation.
                if(!native.Fragmented && !native.Website && !native.Offline && before==heard && heard.Contains(" ")) {
                    var pane=PaneRequest.Parse(heard);
                    var action=Guided.Parse(heard);
                    if(action!=null && action.Text==heard &&
                       (action.Verb=="again" || (action.Verb=="pane" && pane!=null && pane.Endpoint && pane.Name=="")))
                        return new Transcript(heard,true,offline:true);
                }
            }
            var c=Command(heard);
            // A weak constrained grammar may hear only a prefix of unrelated or negated
            // speech. When the free decoder actually heard incompatible words, drop the
            // proposal instead of interrupting the user or asking them to approve it.
            if(heard!="" && c=="" && native!=null && (native.ReviewApp || native.ReviewTab))return null;
            if(c=="")return native;
            var n=Command(before);
            if(n!="" && n!=c)return native;
            if((before.StartsWith("open ")||before.StartsWith("close ")) && n!=c)return native;
            bool tab=c=="open a new tab" || c=="close this tab";
            if(n==c && c!="close this tab")return new Transcript(c,true,offline:true);
            return new Transcript(c,false,reviewApp:!tab,reviewTab:tab,offline:true);
        }
    }
}
