using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void PaneAutoEvidence() {
        var targets=from color in new[]{"amber","alpine","blue","copper","emerald","garden","silver","river"}
                    from label in new[]{"orders","reports","queue","history","charts","notes","changes","messages"}
                    select color+" "+label;
        foreach(string name in targets.Concat(new[]{"desktop","discount","support","updates"}))
        foreach(string dir in new[]{"up","down"})
        foreach(bool clear in Bits)
        foreach(bool final in Bits)
        foreach(bool matched in Bits) {
            string request="scroll "+dir+" in "+name;
            var action=Guided.Parse(request);
            if(action==null || action.Verb!="pane" || action.Text!=request)throw new InvalidOperationException(request);
            // A corroboration flag cannot promote a weak result on its own.
            Check("Voice.GuideConfidence",Key(request,clear,final,matched),clear && (matched || final),
                ()=>Voice.GuideConfidence(action,clear,final,matched));
        }
        foreach(string command in new[]{"show grid","show numbers","scroll to top","scroll back","repeat that","next match"}) {
            var action=Guided.Parse(command);
            if(action==null)throw new InvalidOperationException(command);
            bool pane=command=="scroll to top" || command=="scroll back";
            foreach(bool strong in Bits)foreach(bool final in Bits)
                Check("Voice.GuideConfidence",Key(command,strong,final,false),strong && (!pane || final),
                    ()=>Voice.GuideConfidence(action,strong,final,false));
        }
    }

    static void PaneAgreement() {
        var vocabulary=OfflineGrammar.RoutineVocabulary(GestureCatalog());
        var names=new[]{"desktop","discount","reports","support","updates","sidebar"}.Concat(
            from a in new[]{"amber","river","pine","openly","copper","red","blue","project","silver","morning"}
            from n in new[]{"documents","drafts","orders","members","journal","desk","plans","notes","projects","help"}
            select a+" "+n);
        foreach(string label in names)
        foreach(string direction in new[]{"down","up"}) {
            string primary="scroll "+direction+" in "+label;
            var result=new Transcript(primary,false,guided:true);
            foreach(RecoveryScope scope in Enum.GetValues(typeof(RecoveryScope)))
                Check("OfflineGrammar.CanTry",Key(primary,"guided",scope),scope==RecoveryScope.Command,
                    ()=>OfflineGrammar.CanTry(result,scope,vocabulary));
            foreach(string invalid in new[]{"offline","web","tab","app","fragmented","clear"}) {
                var excluded=new Transcript(primary,invalid=="clear",website:invalid=="web",guided:true,
                    reviewApp:invalid=="app",reviewTab:invalid=="tab",offline:invalid=="offline",fragmented:invalid=="fragmented");
                Check("OfflineGrammar.CanTry",Key(primary,"guided",invalid),false,
                    ()=>OfflineGrammar.CanTry(excluded,RecoveryScope.Command,vocabulary));
            }
            string opposite=direction=="down"?"up":"down";
            string rival=label=="desktop"?"discount":"desktop";
            foreach(string agreed in new[]{primary,primary.ToUpperInvariant()+".","scroll "+direction+" in the "+label,
                                         "scroll "+label+" "+direction+"."})
                Check("OfflineGrammar.Pick",Key(primary,"guided",agreed),true,()=>{
                    var final=OfflineGrammar.Pick(result,agreed,RecoveryScope.Command,vocabulary);
                    return final!=null && !final.Clear && final.Guided && final.Offline && final.Text==primary &&
                        !final.Website && !final.ReviewTab && !final.ReviewApp;
                });
            foreach(string conflict in new[]{"scroll "+direction+" in "+rival,"scroll "+opposite+" in "+label,
                "scroll "+direction,"scroll "+opposite,"scroll down in desktop instead of discount",
                primary+"?","do not "+primary,"please don't "+primary,"no "+primary,primary+" then stop",primary+" actually cancel",
                "should I "+primary,"open "+label,"focus "+label,primary+" and send","yes","cancel",""}) {
                Check("OfflineGrammar.Pick",Key(primary,"guided",conflict),true,()=>
                    OfflineGrammar.Pick(result,conflict,RecoveryScope.Command,vocabulary)==null);
            }
        }
        // Never widen recovery to free dictation, arbitrary controls or wake phrases.
        foreach(string outside in new[]{"type hello","focus the composer","find the file","draft a reply saying scroll down",
            "hey batto scroll down in reports","show the grid","scroll","close this tab","switch to notes"}) {
            var result=new Transcript(outside,false,guided:true);
            Check("OfflineGrammar.CanTry",Key(outside,"outside pane"),false,
                ()=>OfflineGrammar.CanTry(result,RecoveryScope.Command,vocabulary));
        }
    }
}
