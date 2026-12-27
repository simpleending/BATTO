using System;
using System.Text.RegularExpressions;

namespace Batto {
    internal enum FieldRole { None, Composer, Search }
    internal enum SuggestionScope { None, General, Named, App, Site, Control, Scroll }

    // Parse one bounded command envelope. Keep clauses, negations and target words
    // intact. Never apply this to dictated text, URL contents or approval replies.
    internal static class EnglishRequest {
        static readonly Regex surface=new Regex(@"\A[a-z][a-z0-9 ',.-]*[?!]?\z",RegexOptions.CultureInvariant);
        static readonly Regex polite=new Regex(@"\A(?:can|could|would|will) you(?:,? (?:please|just|kindly))? +",RegexOptions.CultureInvariant);
        static readonly Regex preference=new Regex(@"\Ai(?:'d| would) like you to ",RegexOptions.CultureInvariant);
        static readonly Regex courtesy=new Regex(@"\Aplease,? |,? please\z",RegexOptions.CultureInvariant);

        internal static string Body(string text) {
            if(String.IsNullOrWhiteSpace(text)||text.Length>150)return null;
            foreach(char c in text)if(Char.IsControl(c))return null;
            string q=Regex.Replace(text.Trim().ToLowerInvariant().Replace('\u2019','\''),@" +"," ");
            if(!surface.IsMatch(q))return null;
            bool question=q.EndsWith("?",StringComparison.Ordinal);
            if(question || q.EndsWith("!",StringComparison.Ordinal) || q.EndsWith(".",StringComparison.Ordinal))
                q=q.Substring(0,q.Length-1).TrimEnd();
            if(q.IndexOf('.')>=0)return null;
            q=courtesy.Replace(q,"");
            bool asked=polite.IsMatch(q);
            if(question&&!asked)return null;
            q=asked?polite.Replace(q,"",1):preference.Replace(q,"",1);
            if(asked && q.StartsWith("mind scrolling ",StringComparison.Ordinal))
                q="scroll "+q.Substring("mind scrolling ".Length);
            if(q.Length==0 || q.IndexOf(',')>=0)return null;
            return q;
        }

        // Test the original utterance, before a caller trims courtesy or punctuation.
        // Address parsing and literal drafts have separate payload rules.
        internal static bool BareQuestion(string input) {
            return input!=null && input.IndexOf('?')>=0 && Body(input)==null;
        }

        // Never infer an editable field from a word in a button, a conversation
        // or a search query. A role is only a request to check the current target.
        static readonly Regex field=new Regex(
            @"\A(?:focus(?: on)?|(?:put|place|move|set) (?:my |the )?(?:text cursor|cursor|caret|insertion point) (?:in|into)|(?:go|jump) to) "+
            @"(?:the |my )?(?:(?<search>search)(?: box| field| input| bar)?|composer|(?:message|chat|reply) (?:box|field|input))\z",
            RegexOptions.CultureInvariant);
        internal static FieldRole Field(string request) {
            var text=Body(request);
            if(text==null)return FieldRole.None;
            var m=field.Match(text);
            return !m.Success?FieldRole.None:m.Groups["search"].Success?FieldRole.Search:FieldRole.Composer;
        }

        // A model can suggest a candidate only for a request. Do not turn a
        // discussion, condition or unsupported distance into a simpler command.
        static readonly Regex discussion=new Regex(@"\b(?:if|unless|when|whether|should|would i|could i|can i|how|why|what|who|where|explain|heard|said|says|told|know)\b",RegexOptions.CultureInvariant);
        // Keep the two local ranking paths on the same input policy. Neither
        // can express a browser choice, a new tab, or an arbitrary URL.
        internal static readonly Regex Protected=new Regex(@"\b(password|passcode|login|pin|otp|secret|account number|credit card|payment|pay|checkout|buy|purchase|order|send|submit|publish|delete|remove|erase|transfer|execute|install|uninstall|shutdown|confirm|close)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static bool CanRank(string text) {
            return text!=null && Regex.IsMatch(text,@"\A[a-z][a-z0-9 ]{3,126}\z") &&
                Scope(text)!=SuggestionScope.None && !Protected.IsMatch(text) && !Regex.IsMatch(text,@"\b(no|yes|not|never|dont|don|cannot|without|stop|cancel|or|and|then|instead|actually|undo|type|paste|write on screen|i mean)\b");
        }
        // Preserve the requested class of target when an exact route declines.
        // A general scorer cannot select a URL, a browser, a tab or a distance.
        internal static SuggestionScope Scope(string request) {
            string body=Body(request);
            if(body==null || discussion.IsMatch(body) || Regex.IsMatch(body,@"\b(?:or|and|then|tab|browser)\b"))
                return SuggestionScope.None;
            if(Field(request)!=FieldRole.None)return SuggestionScope.Control;
            if(Regex.IsMatch(body,@"\b(?:cursor|caret|insertion point)\b"))return SuggestionScope.None;
            bool site=Regex.IsMatch(body,@"\A(?:visit|browse|(?:go|head|navigate|take me) to) |\b(?:website|site)\b");
            bool app=body.StartsWith("restore ",StringComparison.Ordinal) || Regex.IsMatch(body,@"\b(?:app|application|program)\b");
            bool named=Regex.IsMatch(body,@"\A(?:open|launch|start|load|bring up|pull up|switch to) ");
            if(named || site || app) {
                if((site && app) || Regex.IsMatch(body,@"\b(?:in|on|using|with|via|dot|slash) "))return SuggestionScope.None;
                if(site)return SuggestionScope.Site;
                if(app)return SuggestionScope.App;
                return SuggestionScope.Named;
            }
            if(Regex.IsMatch(body,@"\b(?:scroll|scrolling|nudge)\b") || direction.IsMatch(body)) {
                var move=Scroll(body);
                return move!=null && move.Advice==IntentAdvice.Review &&
                    (move.Span==ScrollSpan.Default || move.Span==ScrollSpan.Small) ? SuggestionScope.Scroll : SuggestionScope.None;
            }
            if(Regex.IsMatch(body,@"\Afocus |\b(?:cursor|field|box|button|bar|composer)\b"))return SuggestionScope.Control;
            return SuggestionScope.General;
        }
        internal static bool NavigationCandidate(string request) {
            var scope=Scope(request);
            return scope==SuggestionScope.Scroll || (scope==SuggestionScope.Control && Field(request)!=FieldRole.None);
        }

        // Bind exactly one direction and one distance. A named pane, destination,
        // correction or unsupported unit must never be shortened to an ordinary step.
        static readonly Regex movement=new Regex(@"\A(?<verb>scroll|nudge|move|go|page)(?: (?<object>this page|the page))?(?: (?<body>.+))?\z",RegexOptions.CultureInvariant);
        static readonly Regex direction=new Regex(@"\b(up(?:wards?)?|higher|down(?:wards?)?|lower)\b",RegexOptions.CultureInvariant);
        static readonly Regex small=new Regex(@"\A(?:just )?(?:slightly|(?:a )?(?:bit|little(?: bit)?|tad|(?:tiny|wee) bit)(?: (?:more|further|farther))?)\z",RegexOptions.CultureInvariant);
        static readonly Regex page=new Regex(@"\A(?:a|one)(?: (?:full|whole))? page\z",RegexOptions.CultureInvariant);
        static readonly Regex half=new Regex(@"\Ahalf (?:a |the |one )?page\z",RegexOptions.CultureInvariant);

        // An unresolved movement with multiple directions is a request for
        // clarification. Do not split it into unrelated launcher search terms.
        internal static bool CompetingDirections(string phrase) {
            var m=movement.Match(Body(phrase) ?? Catalog.CommandText(phrase));
            if(!m.Success)return false;
            string tail=m.Groups["body"].Value;
            return !tail.StartsWith("to ",StringComparison.Ordinal) && direction.Matches(tail).Count>1;
        }

        internal static LocalIntentFrame Scroll(string body) {
            if(body==null)return null;
            var m=movement.Match(body);if(!m.Success)return null;
            string verb=m.Groups["verb"].Value;
            string tail=m.Groups["body"].Value;
            bool namedPage=m.Groups["object"].Success;
            var dirs=direction.Matches(tail);
            if(dirs.Count>1)return null;
            string quantity=tail;
            int sign=0;
            if(dirs.Count==1) {
                var d=dirs[0];
                string before=tail.Substring(0,d.Index).TrimEnd();
                string after=tail.Substring(d.Index+d.Length).TrimStart();
                if(before!="" && after!="")return null;
                quantity=before==""?after:before;
                sign=d.Value[0]=='u'||d.Value=="higher"?-1:1;
            }
            if(quantity.StartsWith("by ",StringComparison.Ordinal))quantity=quantity.Substring(3);
            ScrollSpan span;
            if(verb=="page") {
                if(namedPage || quantity!="")return null;
                span=ScrollSpan.Page;
            } else if(small.IsMatch(quantity))span=ScrollSpan.Small;
            else if(half.IsMatch(quantity))span=ScrollSpan.Half;
            else if(page.IsMatch(quantity))span=ScrollSpan.Page;
            else if(quantity=="" || quantity=="more" || quantity=="further" || quantity=="farther" || quantity=="some")
                span=verb=="nudge"?ScrollSpan.Small:ScrollSpan.Default;
            else return null;
            // A general movement verb without a page could refer to a window,
            // cursor, selection or another object.
            if(verb!="scroll" && verb!="page" && !namedPage && span!=ScrollSpan.Page && span!=ScrollSpan.Half)return null;
            if(verb=="nudge" && span!=ScrollSpan.Small)return null;
            if(sign==0)return new LocalIntentFrame(LocalOperation.Scroll,IntentAdvice.Clarify);
            return new LocalIntentFrame(LocalOperation.Scroll,IntentAdvice.Review,"",
                sign*(span==ScrollSpan.Small?1:2),span:span);
        }
    }
}
