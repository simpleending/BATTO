using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void MovementAgreement() {
        var names=OfflineGrammar.RoutineVocabulary(GestureCatalog());
        // Both complete decoders must agree on the same endpoint or repeat.
        // These are not extra replay phrases, single-provider guesses, or approvals.
        foreach(string command in new[]{"scroll to top","scroll to the top","scroll to bottom","scroll to the bottom","repeat that"}) {
            foreach(string primary in new[]{command,"no "+command,"stop","not now","send this","confirm","scroll","scroll down in support",
                "wrong direction","actually "+command,"cancel","up","go back","scroll down","scroll up","delete","don't "+command,
                command+"?","should I "+command,"scroll to the other end","repeat it","never mind","that","wait","it may "+command})
            foreach(string tail in new[]{"",".","?"," then stop"," no"," again"," actually cancel"," or scroll up"," but only later"," in mail"})
            foreach(bool upper in Bits) {
                var other=(upper?command.ToUpperInvariant():command)+tail;
                bool agreed=primary==command && (tail=="" || tail==".");
                Check("OfflineGrammar.Pick",Key(primary,other),agreed?command:"",()=>{
                    var a=OfflineGrammar.Pick(new Transcript(primary,false),other,RecoveryScope.Command,names);
                    return a!=null && a.Clear?a.Text:"";
                });
            }
            foreach(string prior in new[]{"","review","guided","web","tab","fragmented","offline"}) {
                var native=prior==""?null:new Transcript(command,false,website:prior=="web",guided:prior=="guided",
                    reviewApp:prior=="review",reviewTab:prior=="tab",fragmented:prior=="fragmented",offline:prior=="offline");
                Check("OfflineGrammar.Pick",Key(prior,command,"reserved"),false,()=>{
                    var a=OfflineGrammar.Pick(native,command,RecoveryScope.Command,names);
                    return a!=null && (a.Clear || (a.Offline && !Object.ReferenceEquals(a,native)));
                });
            }
            foreach(string other in new[]{"scroll to the bottom","scroll to the top","repeat that","scroll up a little","scroll down half a page"}) {
                if(command==other)continue;
                Check("OfflineGrammar.Pick",Key(command,other),false,()=>{
                    var a=OfflineGrammar.Pick(new Transcript(command,false),other,RecoveryScope.Command,names);
                    return a!=null && a.Clear;
                });
            }
        }
        foreach(string unsafeText in new[]{"scroll down in support","scroll up in reports","scroll back","repeat that then stop",
            "again now please","scroll to top?!","should I scroll to the top","don't scroll to the bottom","repeat that and click send",
            "scroll to top and then down","the phrase repeat that","scroll to top. cancel","repeat that or cancel"}) {
            Check("OfflineGrammar.Pick",Key(unsafeText,unsafeText),false,()=>{
                var result=OfflineGrammar.Pick(new Transcript(unsafeText,false),unsafeText,RecoveryScope.Command,names);
                return result!=null && result.Clear;
            });
        }
    }

    static void AnchoredPage() {
        for(int seed=1;seed<=80;seed++)
        foreach(bool sameDoc in Bits)
        foreach(bool sameTab in Bits)
        foreach(bool sameEditor in Bits)
        foreach(bool sameSearch in Bits) {
            int d=seed*17,t=seed*31,e=seed*47,s=seed*71;
            int[] editor=(seed%2)==0?null:new[]{13,e};
            int[] search=(seed%3)==0?null:new[]{23,s};
            var bound=new PageKey(new[]{7,d},new[]{11,t},editor,search);
            var fresh=new PageKey(new[]{7,sameDoc?d:d+1},new[]{11,sameTab?t:t+1},
                sameEditor?(editor==null?null:editor.ToArray()):new[]{13,e+1},
                sameSearch?(search==null?null:search.ToArray()):new[]{23,s+1});
            string input=Key(seed,sameDoc,sameTab,sameEditor,sameSearch);
            Check("PageKey.SameDocument",input,sameDoc && sameTab,()=>bound.SameDocument(fresh));
            Check("PageKey.Same",input,sameDoc && sameTab && sameEditor && sameSearch,()=>bound.Same(fresh));
        }
        foreach(string phrase in new[]{"scroll up one page","scroll down one page","scroll up half a page","scroll down half a page",
            "scroll to the top","scroll to the bottom","scroll up in support","scroll down in reports"}) {
            var request=PaneRequest.Parse(phrase);
            foreach(int viewport in new[]{121,157,311,421,619,709,953,1031})
            foreach(int content in new[]{1500,3080,5072,8300,10400,23132})
            foreach(int pages in new[]{0,1,2,5,10,17,20}) {
                int range=content-viewport;
                double offset=range*pages/20.0;
                int sign=phrase.Contains("up") || phrase.Contains("top")?-1:1;
                double physical=phrase.Contains("to the")?(sign<0?0:range):Math.Max(0,Math.Min(range,offset+sign*viewport*(phrase.Contains("half")?.5:1)));
                double before=offset*100/range,view=viewport*100.0/content;
                Check("PaneRequest.Goal",Key(phrase,before,view),true,()=>Math.Abs(request.Goal(before,view)*range/100-physical)<1e-7);
            }
        }
    }
}
