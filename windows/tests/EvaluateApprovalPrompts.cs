using Batto;
using System;
using System.Collections.Generic;
using System.Linq;

internal static partial class FunctionEvaluations {
    static readonly Dictionary<Kind,string[]> GuardedPhrases=new Dictionary<Kind,string[]> {
        {Kind.Address,new[]{"confirm open link","open this link"}},
        {Kind.ReviewClose,new[]{"confirm focus close button","focus close button"}},
        {Kind.CloseTab,new[]{"confirm close tab","close this tab"}},
        {Kind.CloseNamedWindow,new[]{"confirm close app","close this app"}}
    };
    static void ConfirmationWords() {
        var close=BindDecision<Func<string[]>>(typeof(Voice),"CloseReplies");
        var app=BindDecision<Func<string[]>>(typeof(Voice),"AppReplies");
        var combine=BindDecision<Func<bool,string[]>>(typeof(Voice),"CombineReplies");
        var echo=BindDecision<Func<Kind,string>>(typeof(Voice),"EchoPhrase");
        var offline=BindDecision<Func<RecoveryScope,string>>(typeof(Voice),"voiceEcho");
        string[] yes={"yes","yea","yeah","yep","yup"}, no={"no","no thanks","nah","nope","cancel","stop"};
        var ordinary=no.Concat(yes).Concat(new[]{"yes please","confirm","go ahead"}).ToArray();
        var guarded=no.Concat(GuardedPhrases.Values.SelectMany(r=>new[]{r[0]}.Concat(yes.Select(y=>y+" "+r[1])))).ToArray();
        Func<string[],IEnumerable<string>,bool> exact=(actual,want)=>actual.Length==want.Count() &&
            actual.Distinct().Count()==actual.Length && new HashSet<string>(actual).SetEquals(want);
        foreach(bool protect in Bits)
            Check("Voice.CombineReplies",Key(protect),true,()=>exact(combine(protect),protect?guarded:ordinary));
        Check("Voice.CloseReplies","bound tab",true,()=>exact(close(),guarded.Concat(yes).Concat(new[]{"close it"})));
        Check("Voice.AppReplies","app launch",true,()=>exact(app(),ordinary.Concat(new[]{"confirm launch","yes open the app"})));
        foreach(Kind kind in Enum.GetValues(typeof(Kind)))
            Check("Voice.EchoPhrase",Key(kind),GuardedPhrases.ContainsKey(kind)?GuardedPhrases[kind][1]:"",()=>echo(kind));
        foreach(RecoveryScope scope in Enum.GetValues(typeof(RecoveryScope))) {
            bool launch=scope==RecoveryScope.ReplyChrome || scope==RecoveryScope.ReplyNotepad || scope==RecoveryScope.ReplyLocalApp;
            Check("Voice.voiceEcho",Key(scope),launch?"confirm launch":scope==RecoveryScope.ReplyNewTab?"yes, open a new tab":"",()=>offline(scope));
        }
    }

    static void ApprovalPrompts() {
        var keys=new Dictionary<string,BindingKey>{{"F8",new BindingKey(119)},{"Alt + B",new BindingKey(66,1)},
            {"Ctrl + 3",new BindingKey(51,2)},{"Shift + F2",new BindingKey(113,4)}};
        var proposals=new[]{Kind.Scroll,Kind.App,Kind.NewTab,Kind.CloseTab,Kind.Address,Kind.CloseNamedWindow,Kind.ReviewClose,
            Kind.Focus,Kind.SearchField,Kind.Left,Kind.Control,Kind.Restore};
        foreach(Kind kind in proposals)
        foreach(bool voice in Bits)
        foreach(bool handsFree in Bits)
        foreach(bool holding in Bits)
        foreach(bool local in Bits)
        foreach(bool automatic in Bits)
        foreach(bool retry in Bits)
        foreach(var key in keys) {
            var item=new Item(kind,kind==Kind.App?"Copper Grove":"Fixture","","");
            Check("Voice.ApprovalCue",Key(kind,voice,handsFree,holding,local,automatic,retry,key.Key),true,()=>{
                string cue=Voice.ApprovalCue(item,voice,handsFree,holding,key.Value,local,automatic,retry);
                if(!voice)return cue.StartsWith("Mic off",StringComparison.Ordinal) && cue.Contains("Confirm or cancel") &&
                    !cue.Contains("Say ") && !cue.Contains("Mic on");
                string start=handsFree?"Mic on":holding?"Mic on, then release":"Hold "+key.Key;
                if(!cue.StartsWith(start,StringComparison.Ordinal) || cue.Contains("release")!=(holding && !handsFree) ||
                    cue.Contains("Save your work")!=(kind==Kind.CloseNamedWindow))return false;
                if(GuardedPhrases.ContainsKey(kind))
                    return cue.Contains(GuardedPhrases[kind][0]) && cue.Contains("cancel") &&
                        cue.Contains("close it")==(kind==Kind.CloseTab);
                if(local && kind==Kind.App)return cue.Contains("confirm launch") && cue.Contains("cancel");
                if(local && kind==Kind.NewTab)return cue.Contains("yes, open a new tab") && cue.Contains("cancel");
                return cue.Contains(automatic || retry?"Say confirm or cancel.":"Say yes or no.");
            });
        }
    }
}
