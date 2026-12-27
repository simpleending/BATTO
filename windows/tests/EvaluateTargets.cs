using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void Fields() {
        foreach(FieldRole role in Enum.GetValues(typeof(FieldRole)))
        foreach(bool composer in Bits)
        foreach(bool search in Bits) {
            string expected=role==FieldRole.Composer && composer?"Focus":role==FieldRole.Search && search?"SearchField":"";
            Check("Voice.FieldReview",Key(role,composer,search),expected,()=>{
                Item i=Voice.FieldReview(role,composer,search);
                return i==null?"":i.Kind.ToString();
            });
        }
        foreach(string verb in new[]{"put","place","move","set"})
        foreach(string owner in new[]{"my ","the ",""})
        foreach(string tool in new[]{"cursor","text cursor","caret","insertion point"})
        foreach(string where in new[]{"in","into"})
        foreach(string target in new[]{"search box","search field","search bar","search input","composer","message box","message field","reply input","chat box","reply field","chat input"})
        foreach(bool negated in Bits) {
            string words=(negated?"do not ":"")+verb+" "+owner+tool+" "+where+" the "+target;
            bool search=target.StartsWith("search");
            FieldRole role=negated?FieldRole.None:search?FieldRole.Search:FieldRole.Composer;
            Check("EnglishRequest.Field",Key(words),role,()=>EnglishRequest.Field(words));
            Check("EnglishRequest.Scope",Key(words),negated?SuggestionScope.None:SuggestionScope.Control,()=>EnglishRequest.Scope(words));
            Check("EnglishRequest.NavigationCandidate",Key(words),!negated,()=>EnglishRequest.NavigationCandidate(words));
            Check("Needle.Eligible",Key(words),!negated,()=>Needle.Eligible(words));
            Check("Intent.Eligible",Key(words),!negated,()=>Intent.Eligible(words));
            foreach(string model in new[]{"reply_box","search_field","scroll_down"}) {
                string expected=role==FieldRole.Composer && model=="reply_box"?"focus composer":
                    role==FieldRole.Search && model=="search_field"?"focus search":null;
                Check("Needle.Match",Key(words,model),expected,()=>Needle.Match(words,model));
            }
        }
    }
    static void Dictation() {
        foreach(int length in new[]{0,1,2,5,8,31,32,33,63,64,95,96,127,128,129,149,150,151,179,180,254,255,256,257,511,512,513,1023,1024,1025,2048,4000,4093,4094,4095,4096,4097})
        foreach(string insert in new[]{" ","\t","\r","\n","\r\n","\0","\u0001","\u001b","\u007f","\ud800","\udc00","\udfff\ud800","🟢","Z","ß","中文","á","e\u0301","'Hi!'",", please","  two spaces  ","send this","cancel","close this tab","scroll down","type again","open example.org"," and ","?","%20","a\nb","a\rb","a\r\nb","a\tb"}) {
            string text=new String('x',length)+insert;
            bool invalid=insert=="\0" || insert=="\u0001" || insert=="\u001b" || insert=="\u007f" ||
                insert=="\ud800" || insert=="\udc00" || insert=="\udfff\ud800";
            bool valid=!invalid && text.Length<=4096 && !(length==0 && String.IsNullOrWhiteSpace(insert));
            Check("LiteralDraft.Valid",Key(text),valid,()=>LiteralDraft.Valid(text));
            foreach(bool multi in Bits) {
                bool breaks=insert.Contains("\r") || insert.Contains("\n");
                bool fits=valid && (!breaks || (multi && insert.Contains("\r\n"))) && (multi || !insert.Contains("\t"));
                Check("LiteralDraft.Fits",Key(text,multi),fits,()=>LiteralDraft.Fits(text,multi));
            }
            foreach(string prefix in new[]{"type ","Please dictate ","DICTATE ","please type ","do not type ","I said type ","typed "}) {
                bool literal=prefix=="type " || prefix=="Please dictate " || prefix=="DICTATE " || prefix=="please type ";
                string request=prefix+text;
                Check("LiteralDraft.IsRequest",Key(request),literal,()=>LiteralDraft.IsRequest(request));
                Check("LiteralDraft.Payload",Key(request),literal && valid?text:null,()=>LiteralDraft.Payload(request));
            }
        }
    }
    static void ComposerTargets() {
        foreach(string label in new[]{"reply","reply composer","reply box","reply field","composer","message","message composer","write a message","type a message","draft","comment","message box","message field"})
        foreach(string suffix in new[]{""," search"," filter"," address"," URL"," history"," preview"," list"," title"," suggestions"," toolbar"," information"," password"," send"," submit"," security code"," sign in"," credit card"," confirm"," payment"," delete"," pin"," checkout"," token"," account number"," login","\t"})
        foreach(int format in new[]{0,1,2}) {
            var raw=label+suffix;
            string name=format==0?raw:format==1?raw.ToUpperInvariant():Char.ToUpperInvariant(raw[0])+raw.Substring(1);
            bool safe=new[]{""," search"," filter"," address"," URL"," history"," preview"," list"," title"," suggestions"," toolbar"," information"}.Contains(suffix);
            bool exact=suffix=="";
            bool reply=exact && label!="draft" && label!="comment" && label!="message box" && label!="message field";
            bool unclear=safe && !exact && !new[]{" search"," filter"," address"," URL"}.Contains(suffix);
            Check("Hit.Safe",Key(name),safe,()=>Hit.Safe(name));
            Check("Hit.ReplyLabel",Key(name),reply,()=>Hit.ReplyLabel(name));
            Check("LiteralDraft.UnclearComposer",Key(name),unclear,()=>LiteralDraft.UnclearComposer(name));
            foreach(bool flag in Bits) {
                Check("LiteralDraft.Composer",Key(name,flag),exact,()=>LiteralDraft.Composer(name,flag));
                foreach(object readOnly in new object[]{false,true,null,"unknown"})
                    Check("Hit.WritableComposer",Key(name,readOnly,flag),reply && flag && false.Equals(readOnly),()=>Hit.WritableComposer(name,readOnly,flag));
            }
        }
    }
}
