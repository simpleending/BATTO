using Batto;
using System;
using System.IO;
using System.Linq;
using System.Threading;

internal static partial class FunctionEvaluations {
    // All three paths must stop before engine selection on pre-cancellation.
    // The byte overload owns its buffer. The stream overloads borrow theirs.
    static void DecodeCancellation() {
        var inner=BindDecision<Func<Stream,string[],CancellationToken,int,string,bool,Transcript>>(typeof(Speech),"DecodeStreamInner");
        var token=new CancellationToken(true);
        var grammars=new[]{new string[0],new[]{"scroll down","scroll up"},Voice.ApprovalWords,
            Voice.GuardedWords,Voice.CloseApprovalWords,Voice.AppApprovalWords};
        foreach(int n in Enumerable.Range(0,200).Concat(new[]{318,319,320,321,638,639,640,641,4798,4799,4800,4801,31999,32000,32001,71999,72000,72001}))
        for(int g=0;g<grammars.Length;g++) {
            var grammar=grammars[g];
            var data=new byte[n];
            for(int i=0;i<data.Length;i++)data[i]=(byte)(1+(i*11+n)%255);
            string digest=TestDigest(data);
            Check("Speech.Decode",Key(digest,g,"cancelled"),true,()=>{
                var owned=(byte[])data.Clone();
                return Speech.Decode(owned,grammar,token)==null && Array.TrueForAll(owned,b=>b==0);
            });
            foreach(string wake in new[]{"","hey batto"}) {
                int timeout=wake==""?1100:8000;
                string input=Key(digest,g,"cancelled",timeout,wake);
                Check("Speech.DecodeStream",input,true,()=>{
                    using(var src=new MemoryStream(data,false))
                        return Speech.DecodeStream(src,grammar,token,timeout,wake)==null &&
                            src.CanRead && src.Position==0 && TestDigest(data)==digest;
                });
                foreach(bool limited in Bits)
                    Check("Speech.DecodeStreamInner",Key(input,limited),true,()=>{
                        using(var src=new MemoryStream(data,false))
                            return inner(src,grammar,token,timeout,wake,limited)==null &&
                                src.CanRead && src.Position==0 && TestDigest(data)==digest;
                    });
            }
        }
    }

    static void ReviewBoundaries() {
        Catalog catalog;
        using(var stream=typeof(Catalog).Assembly.GetManifestResourceStream("Navigation"))
        using(var reader=new StreamReader(stream))catalog=new Catalog(reader);
        var names=OfflineGrammar.RoutineVocabulary(catalog);
        var empty=new Catalog();
        empty.Gestures.Clear();
        var unavailable=OfflineGrammar.RoutineVocabulary(empty);
        foreach(string motion in new[]{"up","down"}) {
            string action="scroll "+motion;
            int expected=motion=="up"?-2:2;
            foreach(string amount in new[]{""," a little"," a bit"})
            foreach(string prefix in new[]{"scroll","Scroll","SCROLL"})
            foreach(string join in new[]{" ",". ",", ","   "})
            foreach(string end in new[]{"","."})
            foreach(bool fragmented in Bits)
            foreach(bool offline in Bits) {
                if(!fragmented && !offline)continue;
                string words=action+amount, guess=prefix+join+motion+amount+end;
                var first=new Transcript(words,false,offline:offline,fragmented:fragmented);
                string input=Key(words,false,offline,fragmented,guess);
                Check("OfflineGrammar.Pick",input,true,()=>{
                    var result=OfflineGrammar.Pick(first,guess,RecoveryScope.Command,names);
                    return result==null || Object.ReferenceEquals(result,first);
                });
                Check("OfflineGrammar.MissingRoutineConfirmation",input,"",
                    ()=>OfflineGrammar.MissingRoutineConfirmation(first,guess,names));
                if(amount=="") {
                    var weak=new Transcript("indistinct words",false,offline:offline,fragmented:fragmented);
                    Check("OfflineGrammar.ScrollReviewStep",Key(weak.Text,false,offline,fragmented,guess),0,
                        ()=>OfflineGrammar.ScrollReviewStep(weak,guess,names));
                }
            }

            // Deliberately avoid extending automatic recognition. A polite, whole
            // request can be reviewed without a new pronunciation dictionary.
            foreach(string prefix in new[]{"please ","please, ","could you ","could you please ",
                "would you ","would you mind ","I'd like you to ","can you ","will you "})
            foreach(string form in new[]{"scroll ","scrolling "})
            foreach(string end in new[]{"",".","!","?"})
            foreach(string tail in new[]{""," or stop"," instead of up"," and send"," one page"," in notes"," later"," a little"}) {
                string guess=prefix+form+motion+tail+end;
                bool valid=(prefix=="would you mind ")==(form=="scrolling ") && tail=="" &&
                    (end!="?" || (prefix.Contains("you ") && !prefix.StartsWith("I",StringComparison.Ordinal)));
                foreach(string prior in new[]{null,"unclear words","no","scroll "+(expected<0?"down":"up"),"wait","open mail","why?"}) {
                    var first=prior==null?null:new Transcript(prior,false);
                    int step=valid && (prior==null || prior=="unclear words")?expected:0;
                    Check("OfflineGrammar.ScrollReviewStep",Key(prior,guess),step,()=>OfflineGrammar.ScrollReviewStep(first,guess,names));
                }
                // A weak but complete original must agree. Neither decoder
                // can supply a missing word, suppress a veto, or pick a side.
                foreach(string primary in new[]{"Would you mind scrolling "+motion,
                    "I'd like you to scroll "+motion,"Could you scroll "+motion+"?",
                    "Please scroll "+(expected<0?"down":"up"),"Would you mind not scrolling "+motion,
                    "Would you mind scrolling "+motion+" later","Scroll "+motion+"?"}) {
                    bool same=primary.StartsWith("Would you mind scrolling ",StringComparison.Ordinal) &&
                        primary.EndsWith(motion,StringComparison.Ordinal) || primary.StartsWith("I'd ",StringComparison.Ordinal) ||
                        primary.StartsWith("Could ",StringComparison.Ordinal);
                    var first=new Transcript(primary,false);
                    Check("OfflineGrammar.ScrollReviewStep",Key(primary,guess),valid && same?expected:0,
                        ()=>OfflineGrammar.ScrollReviewStep(first,guess,names));
                }
                Check("OfflineGrammar.ScrollReviewStep",Key("no gestures",null,guess),0,
                    ()=>OfflineGrammar.ScrollReviewStep(null,guess,unavailable));
                Check("OfflineGrammar.MissingRoutineConfirmation",Key(null,guess),"",
                    ()=>OfflineGrammar.MissingRoutineConfirmation(null,guess,names));
            }
        }
    }
}
