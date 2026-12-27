using System;
using System.Linq;
using System.Threading.Tasks;

namespace Batto {
    sealed partial class Voice {
        // A completed command hold only. New phrasings get a review even in
        // Auto. A continuation stays unbound until Route verifies the prior
        // document, direction, distance and age.
        internal static Item HeldScroll(Catalog catalog,Transcript speech,out bool auto) {
            auto=false;
            if(speech==null || !speech.Clear || speech.Fragmented || speech.Guided ||
                speech.ReviewApp || speech.ReviewTab || speech.Website)return null;
            string body=EnglishRequest.Body(speech.Text);
            if(body==null)return null;
            if(body=="scroll up" || body=="scroll down" || body=="scroll the page up" || body=="scroll the page down") {
                auto=Catalog.CommandText(speech.Text)==body;
                return catalog.Scroll(body);
            }
            if(body=="repeat that scroll")return catalog.Scroll("again");
            if(!body.StartsWith("scroll ",StringComparison.Ordinal))return null;
            var follow=catalog.Scroll(body.Substring(7));
            if(follow==null || (follow.Step!=0 && follow.Step!=3))return null;
            // A registered shortcut such as "scroll more" keeps its own policy.
            return catalog.Scroll(body)==null ? follow : null;
        }
        internal static Item FieldReview(FieldRole role,bool editor,bool search) {
            if(role==FieldRole.Search && search)return new Item(Kind.SearchField,"Focus search","","");
            if(role==FieldRole.Composer && editor)return new Item(Kind.Focus,"Focus composer","","");
            return null;
        }
        internal static Item MovementItem(LocalIntentFrame frame) {
            if(frame==null || frame.Operation!=LocalOperation.Scroll || frame.Advice!=IntentAdvice.Review ||
               frame.FromRanker || frame.Id!="" || frame.ScrollStep==0)return null;
            int step=frame.ScrollStep;
            if(frame.Span!=ScrollSpan.Default && frame.Span!=ScrollSpan.Small &&
               frame.Span!=ScrollSpan.Half && frame.Span!=ScrollSpan.Page)return null;
            int size=frame.Span==ScrollSpan.Small?1:2;
            if(step!=size && step!=-size)return null;
            if(frame.Span==ScrollSpan.Half || frame.Span==ScrollSpan.Page)
                return Catalog.MeasuredPage(step,frame.Span==ScrollSpan.Half);
            string label=(step<0?"Scroll up":"Scroll down")+(frame.Span==ScrollSpan.Small?" a little":"");
            return new Item(Kind.Scroll,label,"Scroll",""){Step=step};
        }
        internal static string ScrollPrompt(Item item) {
            bool half=Math.Abs(item.Step)==Target.HalfStep ||
                (item.Guide!=null && item.Guide.Text.EndsWith(" half a page",StringComparison.Ordinal));
            bool page=item.ExplicitPage || (item.Guide!=null && item.Guide.Text.EndsWith(" one page",StringComparison.Ordinal));
            return "Scroll "+(item.Step>0?"down":"up")+
                (half?" half a page?":page?" one page?":Math.Abs(item.Step)==1?" a little?":"?");
        }
        void ReviewMovement(Target current,LocalIntentFrame frame) {
            var item=MovementItem(frame);
            if(item==null){End("Which way? Say up or down.");return;}
            if(!current.HasPage || current.IsLauncher){End("Choose the page you want to scroll.");return;}
            if(frame.Span==ScrollSpan.Default)item=ScrollSize(item,Catalog.Clean(item.Name),current.AppName);
            OfferApproval(current,item);
        }

        // A fully finalized, wake-qualified utterance can ask for a review. The
        // model never gets a command line, window handle, transcript history or
        // page content. An unclear/partial utterance never enters this bridge.
        async Task<bool> TryNamedVoiceIntent(Target current,string words) {
            if(current==null || current!=turn || !current.Valid || pending!=null || dictation ||
               String.IsNullOrWhiteSpace(words) || words.Length>150)return false;
            var catalog=app.Prefs.Catalog;
            if(catalog.Exact(words)!=null)return false; // preserve established verified fast path
            if(catalog.AmbiguousLaunch(words)) {
                End("Which app or site did you mean? Choose it in the launcher.");return true;
            }
            var rows=catalog.Items.Where(i=>(i.Kind==Kind.App||i.Kind==Kind.Website)&&catalog.CanOpen(i)).Take(101).ToArray();
            if(rows.Length==0 || rows.Length>100)return false;
            int revision=catalog.AliasRevision;
            var names=rows.Select((item,id)=>new NamedChoice(id.ToString(System.Globalization.CultureInfo.InvariantCulture),item.Kind==Kind.App?NamedRole.App:NamedRole.Site,item.Name,item.Alias,Intent.Describe(item))).ToArray();
            var token=current.Cancellation;
            LocalIntentResolver.Rank rank=app.Prefs.CanMatch ? (LocalIntentResolver.Rank)Intent.RankLabels : null;
            long responsePhase=phaseVersion; int responseLimit=limit;
            var frame=await Task.Run(()=>LocalIntentResolver.Resolve(words,names,rank,token));
            if(current!=turn || responsePhase!=phaseVersion)return true;
            if(!current.Valid || token.IsCancellationRequested || !Object.ReferenceEquals(catalog,app.Prefs.Catalog) ||
               revision!=catalog.AliasRevision){End("The target changed. Nothing was opened.");return true;}
            if(!RecognitionBudget.Within(elapsed.ElapsedMilliseconds,responseLimit)){Mark(CommandTrace.Code.BudgetExpired);Diagnostics.TurnBudgetEnded();End("Voice target expired or changed. Try again.");return true;}
            if(frame.Advice==IntentAdvice.None) {
                // A known name in the wrong class has no valid proposal.
                // Consume that refusal before the generic suggestion route.
                if(frame.Operation!=LocalOperation.Open)return false;
                End("That name doesn't match the requested app or website.");return true;
            }
            if(frame.Advice==IntentAdvice.Clarify) {
                End(frame.Operation==LocalOperation.Scroll ? "Which direction: up or down?" : "Which app or site did you mean? Choose it in the launcher.");return true;
            }
            if(frame.Operation==LocalOperation.Scroll) {
                ReviewMovement(current,frame);return true;
            }
            int index;
            if(!Int32.TryParse(frame.Id,out index)||index<0||index>=rows.Length ||
                !catalog.Items.Contains(rows[index]) ||
                !catalog.CanOpen(rows[index])){End("That choice is no longer available.");return true;}
            if(frame.Operation==LocalOperation.Close) {
                if(app.Prefs.ReadOnly || frame.FromRanker || !current.MatchesNamedWindow(rows[index])){
                    End("Choose that app's main window first. Nothing was closed.");return true;
                }
                var prompt=new Item(Kind.CloseNamedWindow,"Close the current "+rows[index].Name+" window","Review unsaved work",""){
                    NamedAppForClose=rows[index]
                };
                OfferApproval(current,prompt);return true;
            }
            OfferApproval(current,rows[index]);
            return true;
        }
    }
}
