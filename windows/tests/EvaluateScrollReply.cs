using Batto;
using System;
using System.Linq;
using System.Threading;

internal static partial class FunctionEvaluations {
    static void ScrollReplyReplay() {
        var yes=new[]{"yes","yeah","yea","yep","yup","yes please","confirm","go ahead"};
        var other=new[]{"no","no thanks","never","stop","cancel","don't confirm","he said confirm",
            "confirm no","confirm later","confirmed","not confirm","yes no","confirm close tab","yes open the app",
            "close it","click confirm","yes?","ye\ts","confirm\u0000","stop instead","go ahead and stop",""};
        var grammars=new[]{Voice.ApprovalWords,Voice.AppApprovalWords,Voice.GuardedWords,
            Voice.CloseApprovalWords,Voice.ApprovalWords.ToArray()};
        foreach(var scope in (RecoveryScope[])Enum.GetValues(typeof(RecoveryScope)))
        for(int g=0;g<grammars.Length;g++)
        foreach(string phrase in yes.Concat(other))
        foreach(int flags in new[]{0,1,2,4,8,16,32,64,66}) {
            var candidate=new Transcript(phrase,(flags&1)!=0,(flags&2)!=0,(flags&4)!=0,
                (flags&8)!=0,(flags&16)!=0,(flags&32)!=0,(flags&64)!=0);
            string expected=g==0 && scope==RecoveryScope.None && (flags==0 || flags==2) && yes.Contains(phrase)?phrase:"";
            Check("OfflineGrammar.ScrollReplyWord",Key(scope,g,phrase,flags),expected,
                ()=>OfflineGrammar.ScrollReplyWord(grammars[g],scope,candidate));
        }
        // Any mismatched, truncated, out-of-window or canceled attempt must
        // return before reaching the recognizer. Exact valid PCM runs separately.
        foreach(int length in new[]{0,4798,4799,4800,4801,6400,32000,71999,72000,72001,72002})
        foreach(bool stopped in Bits)
        foreach(string primary in yes)
        foreach(string alternate in other.Concat(yes)) {
            bool whole=length>=4800 && length<=72000 && length%2==0;
            if(!stopped && whole && alternate==primary)continue;
            Check("Speech.ConfirmScrollReply",Key(length,stopped,primary,alternate),true,()=>
                Speech.ConfirmScrollReply(new byte[length],primary,alternate,new CancellationToken(stopped))==null);
        }
    }
}
