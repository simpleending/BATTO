using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void GestureEffects() {
        var set=GestureCatalog();
        // Each row in the installed navigation vocabulary and exactly its
        // permitted amount. No unregistered transcript may infer that amount.
        foreach(var pair in set.Gestures) {
            string text=pair.Key;
            int step=pair.Value;
            bool up=step<0;
            string verb=up?"up":"down";
            bool measured=text=="page "+verb || text=="one page "+verb ||
                text==verb+" one page" || text=="scroll "+verb+" a page";
            bool explicitPage=text=="one more page" || text=="another page";
            string shape=Key(Kind.Scroll,step,measured?"scroll "+verb+" one page":"",explicitPage,step==3 && !explicitPage);
            Func<Item,string> inspect=x=>x==null?"":Key(x.Kind,x.Step,x.Guide==null?"":x.Guide.Text,x.ExplicitPage,x.RepeatAmount);
            Check("Catalog.Gesture",Key(text,step),shape,()=>inspect(Catalog.Gesture(text,step)));
            Check("Catalog.Scroll",Key(text),shape,()=>inspect(set.Scroll(text)));
            foreach(string tail in new[]{"?"," and up"," or down"," tomorrow"," maybe"," in a book"," no wait"," stop"," but first"," instead"," and submit"})
                Check("Catalog.Scroll",Key(text+tail),"",()=>inspect(set.Scroll(text+tail)));
            if(step==0 || step==3) {
                foreach(int sign in new[]{-1,0,1})
                foreach(long age in new[]{-1,0,1,500,1200,5000,8000,9999,10000,10001,10002,12000,14000,18000,24000,60000,Int32.MaxValue,Int64.MaxValue})
                    Check("Voice.BindScrollFollowUp",Key(text,step,sign,age),true,()=>{
                        var candidate=set.Scroll(text);
                        // A direction and a recent time cannot grant a missing document.
                        return !Voice.BindScrollFollowUp(candidate,null,null,sign,age) &&
                            candidate.Step==step && candidate.ScrollSource==null;
                    });
            }
        }
        foreach(int sign in Directions)
        foreach(bool half in Bits) {
            string phrase="scroll "+(sign<0?"up":"down")+(half?" half a page":" one page");
            Check("Catalog.MeasuredPage",Key(sign*2,half),true,()=>{
                var action=Catalog.MeasuredPage(sign*2,half);
                return action.Name==phrase && action.Guide.Text==phrase && action.Step==sign*2 && action.Guide.Verb=="pane";
            });
        }
    }

    static void PersonalCommands() {
        foreach(string first in new[]{"scroll up","scroll down","open mail","help","stop","never scroll up","pay","run calculator"})
        foreach(string separator in new[]{" then ",", then "})
        foreach(string middle in new[]{"","scroll up then ","scroll down then ","stop then ","scroll up then scroll down then "})
        foreach(string last in new[]{"scroll up","scroll down","type a message","press enter","close this tab","open browser","pay",
            "submit","click next","cancel","zoom in","open mail","new tab","stop","buy","send"}) {
            string full=first+separator+middle+last;
            bool valid=first.StartsWith("scroll ") && last.StartsWith("scroll ") &&
                (middle=="" || middle=="scroll down then " || middle=="scroll up then ");
            string result=first+"|"+(middle==""?"":middle.Replace(" then ","|"))+last;
            Check("Personal.Steps",Key(full),valid?result:"",()=>String.Join("|",Personal.Steps(full)??new string[0]));
            Check("Voice.PersonalRequest",Key(full),valid,()=>Voice.PersonalRequest(full));
        }
        for(int n=0;n<256;n++) {
            string app="pilot"+n;
            string global="*|word|River|Valley";
            string local=app+"|word|Blue|Ink"+n;
            string hidden="other|scroll|size|small";
            string profile=global+"\n"+local+"\n"+hidden;
            foreach(string target in new[]{null,app,app.ToUpperInvariant(),"other","untitled"}) {
                string want=target==null?profile:global+(target=="other"?"\n"+hidden:
                    String.Equals(target,app,StringComparison.OrdinalIgnoreCase)?"\n"+local:"");
                Check("Personal.Rules",Key(profile,target),want,
                    ()=>String.Join("\n",Personal.Rules(profile,target).Select(r=>String.Join("|",r))));
            }
            string label="winter"+n;
            foreach(string intent in new[]{"search ","find "})
            foreach(string prefix in new[]{"","stop ","no ","never ","cancel "}) {
                string text=prefix==""?intent+label:intent+prefix+label;
                var set=GestureCatalog();
                Check("Catalog.CanShow",Key(text),prefix=="",()=>set.CanShow(text));
                // This policy gate protects only the spoken fallback.
                // An imperative veto must never grant authority to dispatch.
                if(prefix!="")foreach(bool clear in Bits)
                    Check("SpokenIntents.Resolve",Key(text,clear),SpokenDecision.NoMatch,
                        ()=>SpokenIntents.Resolve(set,new Transcript(text,clear)).Decision);
            }
        }
    }
}
