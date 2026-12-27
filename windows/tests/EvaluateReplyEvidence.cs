using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void ReplyEvidence() {
        // A pending proposal distinguishes ending the listening session from
        // dismissing a single proposal. The local reply must never grant consent.
        var scopes=new[]{RecoveryScope.ReplyChrome,RecoveryScope.ReplyNotepad,RecoveryScope.ReplyNewTab,
            RecoveryScope.ReplyCloseTab,RecoveryScope.ReplyLocalApp,RecoveryScope.ReplyBoundCloseTab};
        foreach(var scope in scopes)
        foreach(string before in new string[]{null,"","noise","hold","heard something","co","answer","check","hello","wait"})
        foreach(string heard in new[]{"stop","Stop."," STOP! ","sToP","stop!!","cancel","No.","no thanks","hold on","not now"})
            Check("OfflineGrammar.Pick",Key("reply",scope,before,heard),
                heard.Trim().TrimEnd('.','!').Equals("stop",StringComparison.OrdinalIgnoreCase)?"stop":"no",()=>{
                    var native=before==null?null:new Transcript(before,false);
                    var result=OfflineGrammar.Pick(native,heard,scope);
                    return result==null || result.Clear || !result.Offline?"":result.Text;
                });
        // Cross the actual reply grammar identity with both confidence states and
        // competing text. The second opinion cannot turn a refusal into an approval.
        var plain=new[]{"yes","yea","yeah","yep","yup","yes please","confirm","go ahead"};
        var cancel=new[]{"no","no thanks","nah","nope","cancel"};
        var inferred=new[]{"not","not now","hold on","never mind"};
        var guarded=new[]{"confirm close tab","confirm open link","confirm focus close button","confirm close app","yes close this tab"};
        var extra=new[]{"confirm launch","yes open the app"};
        var noise=new[]{"never confirm","don't confirm","he said confirm","confirm no","confirmed","confirm later",
            "not confirm","don't stop","next stop","knock","no or yes","yes and stop","no wait yes","stopwatch","yes?","yes please don't","stop and go"};
        var answers=plain.Concat(cancel).Concat(inferred).Concat(guarded).Concat(extra).Concat(new[]{"close it","stop"}).ToArray();
        var primary=answers.Concat(noise).ToArray();
        var guesses=primary.Concat(new string[]{null,""," "," CONFIRM. ","Yes, please!","Stop.","\tyes","yes\n","yes\u200b","yes\u0000","yes"+new string(' ',94)});
        var grammars=new[]{Voice.ApprovalWords,Voice.AppApprovalWords,Voice.GuardedWords,Voice.CloseApprovalWords,
            Voice.ApprovalWords.ToArray(),new[]{"scroll down","scroll up"}};
        for(int g=0;g<grammars.Length;g++) {
            var words=grammars[g];
            Func<string,bool> inSet=w=>g<2 ? plain.Contains(w) || (g==1 && extra.Contains(w)) :
                guarded.Contains(w) || (g==3 && (new[]{"yes","yea","yeah","yep","yup","close it"}).Contains(w));
            foreach(string heard in primary)
            foreach(bool clear in Bits)
            foreach(bool web in Bits) {
                var original=new Transcript(heard,clear,website:web);
                bool refusal=heard=="stop" || inferred.Contains(heard);
                bool needed=g<4 && (refusal || (clear && inSet(heard)));
                Check("OfflineGrammar.NeedsReplyCheck",Key(g,heard,clear,web),needed,
                    ()=>OfflineGrammar.NeedsReplyCheck(words,original));
                if(!needed || web)continue;
                foreach(string other in guesses) {
                    var normalized=other==" CONFIRM. "?"confirm":other=="Yes, please!"?"yes please":other=="Stop."?"stop":other;
                    bool unavailable=String.IsNullOrWhiteSpace(other) || other.Length>96 || other.Any(c=>c<32 || c>126);
                    bool matches=refusal ? unavailable || (heard=="stop"?normalized=="stop":
                        cancel.Contains(normalized) || inferred.Contains(normalized) || normalized=="stop") :
                        !unavailable && (heard==normalized || (plain.Contains(heard) && plain.Contains(normalized) && inSet(normalized)));
                    Check("OfflineGrammar.CheckReply",Key(g,heard,clear,other),matches,()=>{
                        var result=OfflineGrammar.CheckReply(words,original,other);
                        if(result!=null && !Object.ReferenceEquals(result,original))throw new Exception("Replaced primary");
                        return result!=null;
                    });
                }
            }
        }
    }
}
