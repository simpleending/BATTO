using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void Replies() {
        var yes=new[]{"yes","yea","yeah","yep","yup"};
        var no=new[]{"no","no thanks","nope","nah","never mind","cancel","stop","not","not now","hold on"};
        var accept=yes.Concat(new[]{"yes please","confirm","go ahead"}).ToArray();
        string[] heads=accept.Concat(no).Concat(new[]{"close it","confirm close tab","confirm open link","confirm launch","confirm close app"}).ToArray();
        foreach(string head in heads)
        foreach(string tail in new[]{""," but stop"," after all"," never mind"," then wait"," and send"," next week"," this time"," or no"," actually cancel"," or wait"," if ready"," but don't"," and delete"," after lunch"," then open mail"," and visit a site"," not now"," again"," go back"," call me"," if possible"," do it"," tomorrow"," yesterday"," really"," or maybe"," then close it"," which one"," instead"," never"," when ready"," I think"," if I ask"," a second"," before work"," right away"," right now"," please wait"," first"," another day"," for a moment"," then search"," and retry"," please stop"," never again"," twice"," three times"," immediately"," but pause"," wrong direction"," no way"," just kidding"," and exit"," soon"}) {
            string words=(head+tail).ToLowerInvariant();
            string raw=" "+words.ToUpperInvariant().Replace(" ","  ")+"! ";
            Check("Voice.NormalizeReply",Key(raw),words,()=>Voice.NormalizeReply(raw));
            Check("Voice.Negative",Key(raw),no.Contains(words),()=>Voice.Negative(raw));
            Check("Voice.BoundCloseWord",Key(raw),yes.Contains(words) || words=="close it",()=>Voice.BoundCloseWord(raw));
            Check("Voice.GuardedAffirm",Key(Kind.CloseTab,words),words=="confirm close tab",()=>Voice.GuardedAffirm(Kind.CloseTab,words));
            Check("Speech.Affirms",Key(words),accept.Contains(words),()=>Speech.Affirms(words));
            Check("SoundGate.FastEscape",Key(words),words=="cancel" || words=="stop",()=>SoundGate.FastEscape(words));
        }
        string[] names={"Amber Station","Red Maple","Plum Lake","West Wind","Gold Leaf","Cloud","Jade","Green Finch","Rose","Paper Kite","Harbor","Garden"};
        foreach(string name in names)
        foreach(string command in new[]{"open ","launch ","start ","close ","visit ","open another ","open the "})
        foreach(string tail in new[]{""," and delete"," or something"," please wait"})
        foreach(float confidence in new[]{float.NaN,-1,.49f,.5f,.55f,.85f,1,1.001f}) {
            string text=command+name+tail;
            bool review=tail=="" && (command=="open " || command=="launch " || command=="start ") && confidence>=.5f && confidence<=1;
            Check("Speech.ReviewableApp",Key(text,confidence),review,()=>Speech.ReviewableApp(text,confidence,names));
        }
        var vocab=OfflineGrammar.RoutineVocabulary(GestureCatalog());
        foreach(string name in names)
        foreach(string verb in new[]{"open","launch","start"})
        foreach(string prefix in new[]{"","do not ","never ","no ","cancel ","stop ","don't ","nope "})
        foreach(bool clear in Bits)
        foreach(bool guided in Bits) {
            string text=prefix+verb+" "+name;
            var result=new Transcript(text,clear,guided:guided);
            Check("OfflineGrammar.CanTry",Key(text,clear,guided),!clear && !guided && prefix=="",
                ()=>OfflineGrammar.CanTry(result,RecoveryScope.Command,vocab));
        }
    }

    static void WindowChoice() {
        foreach(bool app in Bits)
        foreach(NamedWindowState state in Enum.GetValues(typeof(NamedWindowState))) {
            PresentationAction expected=PresentationAction.Refuse;
            if(state==NamedWindowState.Absent)expected=PresentationAction.OpenOnce;
            if(state==NamedWindowState.Visible)expected=app?PresentationAction.BringForwardOnly:PresentationAction.OpenOnce;
            if(state==NamedWindowState.Minimized)expected=app?PresentationAction.BringForwardOnly:PresentationAction.RestoreAndOpenOnce;
            Check("NamedWindowPresentation.Decide",Key(state,app),expected,()=>NamedWindowPresentation.Decide(state,app));
        }
        for(int count=0;count<=34;count++)
        foreach(bool missing in Bits)
        foreach(bool minimized in Bits) {
            if(count==0 && minimized)continue;
            var windows=Enumerable.Range(1,count).Select(n=>new NamedWindow(new IntPtr(n),100+n,new DateTime(2001,1,n%27+1),minimized==(n%2==0))).ToList();
            foreach(int id in Enumerable.Range(0,count+2)) {
                string identity=Key(count,minimized,id,missing);
                int chosen=id>=1 && id<=count?id:count==1?1:0;
                string state=missing || count>32?"Unknown":count==0?"Absent":chosen==0?"Ambiguous":
                    minimized==(chosen%2==0)?"Minimized":"Visible";
                string expected=Key(state,state=="Minimized" || state=="Visible"?chosen:0);
                Check("NamedWindowPresentation.Choose",identity,expected,()=>{
                    NamedWindow row;
                    var action=NamedWindowPresentation.Choose(windows,new IntPtr(id),missing,out row);
                    return Key(action,row==null?0:row.Handle.ToInt32());
                });
            }
        }
    }

    static void Rendering() {
        for(int n=0;n<=1024;n++) {
            double t=n/1024.0;
            Check("Motion.Ease",Key(t),true,()=>{
                double y=Motion.Ease(t);
                return y>=0 && y<=1 && (n==0?y==0:y>Motion.Ease((n-1)/1024.0)) &&
                    Math.Abs(y+Motion.Ease(1-t)-1)<1e-12;
            });
        }
        foreach(int hz in new[]{24,30,40,50,60,75,90,100,120,144,165,240})
        for(int tenth=1;tenth<=110;tenth++) {
            double prior=1000.0/hz, gap=tenth;
            bool ordinary=gap<=1000.0/60 || gap<=prior*1.5;
            Check("Motion.FrameStep",Key(gap,prior),true,()=>{
                double step=Motion.FrameStep(gap,prior);
                return step>0 && step<=gap && (ordinary?step==gap:step==Math.Max(prior,1000.0/120));
            });
            foreach(double held in new[]{0,19,24.5,25}) {
                Check("Motion.AdvanceFrame",Key(gap,prior,100,held),true,()=>{
                    double carry=held;
                    double advanced=Motion.AdvanceFrame(gap,prior,100,ref carry);
                    return advanced>0 && advanced<=gap && carry>=held && carry<=25 &&
                        Math.Abs(advanced+carry-(gap+held))<1e-9 && (!ordinary || gap==advanced);
                });
            }
        }
    }
}
