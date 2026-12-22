using System;
using System.Linq;
using System.Threading.Tasks;

namespace Batto {
    sealed partial class Voice {
        // A fully finalized, wake-qualified utterance can ask for a review. The
        // model never gets a command line, window handle, transcript history or
        // page content. An unclear/partial utterance never enters this bridge.
        async Task<bool> TryNamedVoiceIntent(Target current,string words) {
            if(current==null || current!=turn || !current.Valid || pending!=null || dictation ||
               String.IsNullOrWhiteSpace(words) || words.Length>150)return false;
            var catalog=app.Prefs.Catalog;
            if(catalog.Exact(words)!=null)return false; // preserve established verified fast path
            var rows=catalog.Items.Where(i=>(i.Kind==Kind.App||i.Kind==Kind.Website)&&catalog.CanOpen(i)).Take(101).ToArray();
            if(rows.Length==0 || rows.Length>100)return false;
            int revision=catalog.AliasRevision;
            var names=rows.Select((item,id)=>new NamedChoice(id.ToString(System.Globalization.CultureInfo.InvariantCulture),item.Kind==Kind.App?NamedRole.App:NamedRole.Site,item.Name,item.Alias,Intent.Describe(item))).ToArray();
            var token=current.Cancellation;
            LocalIntentResolver.Rank rank=app.Prefs.CanMatch ? (LocalIntentResolver.Rank)Intent.RankLabels : null;
            var frame=await Task.Run(()=>LocalIntentResolver.Resolve(words,names,rank,token));
            if(current!=turn)return true;
            if(!current.Valid || token.IsCancellationRequested || revision!=catalog.AliasRevision){End("The target changed. Nothing was opened.");return true;}
            if(frame.Advice==IntentAdvice.None)return false;
            if(frame.Advice==IntentAdvice.Clarify) {
                End(frame.Operation==LocalOperation.Scroll ? "Which direction: up or down?" : "Which app or site did you mean? Choose it in the launcher.");return true;
            }
            if(frame.Operation==LocalOperation.Scroll) {
                if(!current.HasPage || current.IsLauncher){End("Choose the page you want to scroll.");return true;}
                OfferApproval(current,new Item(Kind.Scroll,frame.ScrollStep<0?"Scroll up":"Scroll down","Verified page",""){Step=frame.ScrollStep});return true;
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
