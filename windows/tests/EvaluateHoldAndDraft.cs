using Batto;
using System;

internal static partial class FunctionEvaluations {
    static void HoldAndDraftCases() {
        var catalog=GestureCatalog();
        var words=new[]{"scroll down","scroll up","scroll the page down","scroll the page up",
            "scroll again","repeat that scroll","scroll a little more","scroll a bit further","scroll one more page"};
        foreach(var q in words)
        foreach(var prefix in new[]{"","please ","could you ","would you please ","I'd like you to ","do not ","they said ","type ","if possible later "})
        foreach(var suffix in new[]{"",".","?","!"," or scroll up"," then stop"," in the sidebar"," later"," no","?!"})
        foreach(int flags in new[]{0,1,3,5,9,17,33,65}) {
            string input=prefix+q+suffix;
            bool accepted=(flags==1 || flags==33) &&
                (prefix=="" || prefix=="please " || prefix=="could you " || prefix=="would you please " || prefix=="I'd like you to ") &&
                (suffix=="" || suffix=="." || suffix=="!" || (suffix=="?" && (prefix=="could you " || prefix=="would you please ")));
            bool direct=(prefix=="" || prefix=="please " || prefix=="could you ") && suffix=="";
            string want=q.EndsWith("down") || q.EndsWith("up") ? Key(q.EndsWith("down")?2:-2,false,false,direct) :
                q.EndsWith("again") || q.EndsWith("scroll") ? Key(3,true,false,false) :
                q.EndsWith("page") ? Key(3,false,true,false) : Key(0,false,false,false);
            var speech=new Transcript(input,(flags&1)!=0,(flags&2)!=0,(flags&4)!=0,(flags&8)!=0,
                (flags&16)!=0,(flags&32)!=0,(flags&64)!=0);
            Check("Voice.HeldScroll",Key(input,flags),accepted?want:"-",()=>{
                bool auto;
                var item=Voice.HeldScroll(catalog,speech,out auto);
                return item==null?"-":Key(item.Step,item.RepeatAmount,item.ExplicitPage,auto);
            });
        }
        foreach(string raw in new[]{"draft a reply","draft a reply.","draft a reply?","draft a reply saying",
            "Draft a reply saying...","draft a reply to this","draft a reply to this message","draft a reply for me",
            "draft a reply  ","draft saying","draft a reply saying \u0000","draft a reply saying "+new String('x',4097)})
            Check<string>("LiteralDraft.ReplyBody",raw,null,()=>LiteralDraft.ReplyBody(raw));
        foreach(string prefix in new[]{"draft ","Draft a reply ","DRAFT A REPLY SAYING ","draft saying "})
        for(int i=0;i<300;i++) {
            string text=(i%2==0?"Please don't send this.":"Scroll down, then stop.")+" Ref "+i+"!";
            string raw=prefix+text;
            Check("LiteralDraft.ReplyBody",raw,text,()=>LiteralDraft.ReplyBody(raw));
        }
    }
}
