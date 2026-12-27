using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Batto {
    sealed partial class Voice {
        internal static bool PersonalRequest(string text) {
            return LiteralDraft.IsRequest(text) || Regex.IsMatch(Catalog.Clean(text),@"^(?:draft (?:a reply )?(?:saying )?|use snippet |search using |run routine |rewrite this$|review my pull requests$)") ||
                Personal.Steps(text)!=null;
        }
        Item ScrollSize(Item item,string phrase,string owner) {
            return ApplyScrollSize(item,phrase,owner,app.Prefs.Profile,app.Prefs.ScrollBy);
        }
        internal static Item ApplyScrollSize(Item item,string phrase,string owner,string profile,byte scrollBy) {
            // Resolve preferences only after the action and direction are bound.
            // Never override a requested distance, pane, repeat or correction.
            phrase=EnglishRequest.Body(phrase);
            if(item.Kind!=Kind.Scroll || item.Guide!=null || item.ExplicitPage || item.RepeatAmount ||
               !((phrase=="scroll up" && item.Step==-2) || (phrase=="scroll down" && item.Step==2)))return item;
            var rule=Personal.Rules(profile,owner).LastOrDefault(p=>p[1]=="scroll");
            if(rule==null && scrollBy==2) {
                string q=phrase+" half a page";
                return new Item(Kind.Scroll,item.Name,item.Hint,item.Icon){Step=item.Step,Guide=Guided.Parse(q)};
            }
            if(rule==null && scrollBy==1)return new Item(Kind.Scroll,item.Name,item.Hint,item.Icon){Step=Math.Sign(item.Step)};
            if(rule==null || rule[3]=="normal")return item;
            return new Item(Kind.Scroll,item.Name,item.Hint,item.Icon){Step=Math.Sign(item.Step)*(rule[3]=="small"?1:2)};
        }
        bool PersonalAction(Target current,string raw,bool keyboard,bool clear) {
            if(LiteralDraft.IsRequest(raw)) {
                if(traceAttempt!=null)traceAttempt.Identify(CommandTrace.Operation.Review);
                var exact=LiteralDraft.Payload(raw);
                if(exact==null){End("Say type followed by your draft (1-4096 characters).");return true;}
                ReviewFromCommand(current,exact,false,true,true);return true;
            }
            var q=Catalog.Clean(raw);
            if(!PersonalRequest(q))return false;
            var prefs=app.Prefs;
            if(q.StartsWith("draft ") || q=="rewrite this" || q.StartsWith("use snippet ")) {
                if(traceAttempt!=null)traceAttempt.Identify(CommandTrace.Operation.Review);
                var body=q.StartsWith("draft ") ? LiteralDraft.ReplyBody(raw) : raw;
                if(body==null){End("What should the reply say? Try 'draft a reply saying' followed by your words.");return true;}
                bool literal=q.StartsWith("use snippet ");
                if(literal && !prefs.Snippets.TryGetValue(q.Substring(12).Trim(),out body)){End("Choose a saved snippet name.");return true;}
                ReviewFromCommand(current,body,q=="rewrite this",literal);return true;
            }
            if(q=="review my pull requests") {
                OfferApproval(current,Catalog.Address("https://github.com/pulls?q=is%3Apr%20is%3Aopen%20review-requested%3A%40me"));return true;
            }
            var rules=Personal.Rules(prefs.Profile,current.AppName);
            if(q.StartsWith("search using ")) {
                var rule=rules.Where(p=>p[1]=="site" && q.StartsWith("search using "+Catalog.Clean(p[2])+" ")).OrderByDescending(p=>p[2].Length).FirstOrDefault();
                var site=rule==null ? null : Personal.Quick(rule[3],q.Substring(14+rule[2].Length));
                if(site==null)End("Add a site in Words & shortcuts.");
                else OfferApproval(current,site);
                return true;
            }
            if(q.StartsWith("run routine ")) {
                var rule=rules.LastOrDefault(p=>p[1]=="routine" && Catalog.Clean(p[2])==q.Substring(12));
                if(rule==null){End("Choose a saved routine.");return true;}
                q=rule[3];
            }
            if(Personal.Steps(q)==null) {End("Try a scroll followed by a focus or preview.");return true;}
            var item=new Item(Kind.Control,q,"Local routine",""){Guide=new Guided{Verb="routine",Text=q}};
            if(keyboard)Execute(current,item,true);else Route(current,item,clear);
            return true;
        }
        async Task Routine(Target current,string text) {
            var steps=Personal.Steps(text);
            if(steps==null){End("Routine unavailable.");return;}
            for(int i=0;i<steps.Length;i++) {
                if(current!=turn)return;
                if(!current.Valid){End("Stopped. The target changed.");return;}
                var step=steps[i];
                hud.Show(step,"Step "+(i+1)+" of "+steps.Length+" · Esc to stop"+(handsFree?" · Mic on":""));
                if(!step.StartsWith("scroll ")) {await Navigate(current,Guided.Parse(step));return;}
                scrollAttempt=current;
                if(!await Task.Run(()=>current.Scroll(step=="scroll up"?-2:2))) {
                    if(current==turn)End("Stopped. No scroll movement.");return;
                }
                if(turn!=current)return;
                if(i==steps.Length-1){End("Routine complete.");return;}
                if(!current.Valid){End("Stopped. The target changed.");return;}
                var next=new Target(current.Scope);
                // One explicit multi-step routine may dispatch more than once;
                // retain the same receipt, do not disguise it as a single request.
                next.TraceAttempt=current.TraceAttempt;
                next.GuardInput();
                bool same=await Task.Run(()=>next.Pin() && next.SameDocument(current) && current.Recheck());
                if(turn!=current || !same || !current.Valid) {
                    next.Dispose();if(turn==current)End("Stopped. The page changed.");return;
                }
                turn=next;current.Dispose();current=next;
            }
        }
        async void ReviewFromCommand(Target current,string phrase,bool rewrite,bool literal,bool literalEntry=false) {
            await Review(current,phrase,rewrite,literal,literalEntry);
        }
        async Task Review(Target current,string phrase,bool rewrite,bool literal=false,bool literalEntry=false) {
            current.GuardInput();
            var field=await Task.Run(()=>literalEntry && app.Prefs.ReadOnly ? null : ReviewField.Bind(current,literalEntry));
            if(current!=turn)return;
            if(!current.Valid){End("Target changed.");return;}
            if(rewrite && (field==null || field.Selection=="")) {End("Select text in a supported plain text field first.");return;}
            var draft=rewrite ? Personal.Revise(field.Selection,"make it shorter") : literal ? phrase :
                Personal.Words(app.Prefs.Profile,current.AppName,Personal.Draft(phrase));
            if(String.IsNullOrWhiteSpace(draft) || draft.Length>4096){End("Use a draft of 1–4096 characters.");return;}
            var launcher=app as Launcher;
            if(field!=null && launcher!=null) {
                current.ReleaseGuard();turn=null;End("");
                launcher.Preview(field,draft);
            }else {
                End("");app.Library(Kind.Draft,draft);
                if(literalEntry && launcher!=null)launcher.LiteralPreviewOnly();
            }
        }
    }

    sealed partial class Launcher {
        const string PracticeText="BATTO practice\n\nScroll to see two example replies.\n\nNothing here can be sent.\n"+
            "\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n1   Alex   ·   Reply\n\n2   Robin   ·   Reply";
        int practiceStep;
        ReviewField source;
        string spelling;
        readonly System.Collections.Generic.Stack<string> revisions=new System.Collections.Generic.Stack<string>();
        string lastRevision;
        internal bool Reviewing {get{return active=="Library" && (page==Kind.Practice || page==Kind.Draft);}}
        void RetireDraft() {
            if(source!=null)source.Target.Dispose();
            source=null;spelling=lastRevision=null;revisions.Clear();
        }
        internal void Preview(ReviewField origin,string draft) {
            origin.Target.AllowPalette(handle);
            Library(Kind.Draft,draft);
            if(!Reviewing || page!=Kind.Draft || body.Text!=draft) {origin.Target.Dispose();return;}
            source=origin;
            Visible("InsertDraft",true);
            Text("LibraryHelp",origin.Literal ? "Review before inserting into "+
                (String.IsNullOrWhiteSpace(origin.Label)?"the unnamed focused editor":origin.Label)+" in "+origin.Target.AppName+
                ". BATTO checks the original field and selection before inserting, then verifies the edit." :
                "Review before inserting into "+origin.Target.AppName+". If the selection changes, copy manually.");
            if(origin.Selection!="") {Text("Before","Original · "+origin.Selection);Visible("Before",true);}
        }
        internal void LiteralPreviewOnly() {
            if(Reviewing && page==Kind.Draft)
                Text("LibraryHelp","No unique supported composer was verified. Draft only; select an ordinary text field and retry. Nothing was entered.");
        }
        void InsertDraft() {
            if(source==null || page!=Kind.Draft || !view.IsActive)return;
            if(source.Literal && Prefs.ReadOnly){Status("Read-only mode. Draft kept.");return;}
            var field=source;
            var text=body.Text;
            if(text.Length==0 || text.Length>4096)return;
            view.Hide();
            field.Target.Resume();
            if(field.Replace(text)) {
                dirty=false;ClearEditor();voice.Stop("Inserted · Ctrl + Z to undo.");
            }else {
                RetireDraft();Visible("InsertDraft",false);Present();Status("Couldn’t verify the edit. Check the original field. Draft kept.");
            }
        }
        internal void ReviewCommand(string input) {
            if(!Reviewing)return;
            var q=Catalog.Clean(input).TrimEnd('.','!','?');
            if(page==Kind.Practice) {
                var a=Guided.Parse(q);
                if(practiceStep==0 && q=="scroll down"){body.ScrollToEnd();practiceStep++;}
                else if(practiceStep==1 && a!=null && a.Index==2) {body.Select(body.Text.LastIndexOf("2   Robin"),body.Text.Length-body.Text.LastIndexOf("2   Robin"));practiceStep++;}
                else if(practiceStep==2 && (q.Contains("alex") || q=="focus one")) {body.Select(body.Text.IndexOf("1   Alex"),18);practiceStep++;}
                else if(practiceStep==3 && (q=="stop" || q=="cancel")){body.Select(0,0);practiceStep++;}
                else {Status("Try the example above. Nothing leaves this page.");return;}
                Text("LibraryTitle",practiceStep==4 ? "Practice complete" : "Practice · "+(practiceStep+1)+" of 4");
                Text("LibraryHelp",new[]{"","Say “show the second one”.","Correct it with “No, the one under Alex”.","Say “Stop” to cancel.","Try “show numbers” in a real window. Esc clears the hints."}[practiceStep]);
                return;
            }
            if(q=="undo that change") {
                if(revisions.Count>0 && body.Text==lastRevision) {
                    lastRevision=revisions.Pop();
                    body.Text=lastRevision;body.CaretIndex=body.Text.Length;
                    Status("Draft restored.");
                } else if(body.CanUndo)body.Undo();
                spelling=null;return;
            }
            if(q=="spell it"){Status("Say “spell it r u s t” to replace the last word.");return;}
            if(q=="remember that spelling" && spelling!=null) {
                string before=Prefs.Profile;
                string updated=(before+"\n"+spelling).Trim();
                if(!Personal.Valid(updated)){Status("Edit the spelling in Words & shortcuts.");return;}
                if(!Ask("Remember this spelling?",spelling,"Remember"))return;
                Prefs.Profile=updated;
                if(!Prefs.Save()){Prefs.Profile=before;Status("Couldn’t save.");return;}
                spelling=null;Status("Saved in Words & shortcuts.");return;
            }
            string revised=Personal.Revise(body.Text,input.Trim());
            if(revised==body.Text || revised.Length>4096){Status("Try “make that tomorrow” or “spell it r u s t”.");return;}
            spelling=null;
            if(q.StartsWith("spell it ")) {
                var word=Regex.Match(body.Text,@"[a-zA-Z]+(?=[.!?]?$)");
                if(word.Success)spelling=(source==null ? "*" : source.Target.AppName)+" | word | "+word.Value+" | "+q.Substring(9).Replace(" ","");
            }
            if(body.Text!=lastRevision || revisions.Count>=20)revisions.Clear();
            revisions.Push(body.Text);lastRevision=revised;
            body.SelectAll();body.SelectedText=revised;body.CaretIndex=body.Text.Length;
            Status("Draft changed. Say “undo that change” to go back.");
        }
    }
}
