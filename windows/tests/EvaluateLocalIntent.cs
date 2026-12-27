using System;
using System.Linq;
using System.Threading;
using Batto;

internal static partial class FunctionEvaluations {
    static void TaskTopics() {
        var topic=BindDecision<Func<string,string[],int>>(typeof(LocalIntentResolver),"TopicIndex");
        for(int n=0;n<144;n++)foreach(bool reverse in Bits) {
            string primary="edit photos library"+n;
            foreach(string rival in new[]{"play audio","browse photos","crop images"}) {
                var labels=reverse?new[]{rival,primary}:new[]{primary,rival};
                foreach(string q in new[]{"crop photos","edit photos","sort my photos","crop a photo","view photographs","crop","photos"}) {
                    int id=(q=="sort my photos" && rival!="browse photos" || q=="crop photos" && rival=="play audio")?(reverse?1:0):-1;
                    Check("LocalIntentResolver.TopicIndex",Key(q,labels[0],labels[1]),id,()=>topic(q,labels));
                }
            }
            var editor=new NamedChoice("edit",NamedRole.App,"Lotus "+n,"","edit photos");
            var sound=new NamedChoice("listen",NamedRole.App,"Lime "+n,"","play audio");
            var rows=reverse?new[]{sound,editor}:new[]{editor,sound};
            foreach(string q in new[]{"sort photos","stream audio"})foreach(string scenario in new[]{"agree","rival","abstain","cancelled"}) {
                bool image=q=="sort photos";
                int intended=reverse==image?1:0;
                string phrase="open an application to "+q;
                Check("LocalIntentResolver.Resolve",Key(phrase,n,reverse,scenario),true,()=>{
                    using(var stop=new CancellationTokenSource()) {
                        int hits=0;bool intact=true;
                        var plan=LocalIntentResolver.Resolve(phrase,rows,(query,labels,cancel)=>{
                            hits++;
                            intact=query==q && labels.Length==2 && labels[intended]==(image?"photos":"audio")
                                && labels[1-intended]==(image?"Lime "+n+" play audio":"Lotus "+n+" edit photos");
                            if(scenario=="cancelled")stop.Cancel();
                            return scenario=="rival"?1-intended:scenario=="abstain"?-1:intended;
                        },stop.Token);
                        return hits==1 && intact && plan.Id==(scenario=="agree"?rows[intended].Id:"") &&
                            plan.Advice==(scenario=="agree"?IntentAdvice.Review:IntentAdvice.Clarify) &&
                            plan.FromRanker==(scenario=="agree");
                    }
                });
            }
        }
    }
    static void DescriptorLabels() {
        var names=BindDecision<Func<NamedChoice[],string[]>>(typeof(LocalIntentResolver),"ModelLabels");
        for(int n=0;n<160;n++)
        foreach(string app in new[]{"north","east"})foreach(bool alias in Bits)
        foreach(string detail in new[]{""," ","name","distinct"}) {
            string title=app+n,word=alias?"lake"+n:"";
            string description=detail=="name"?title:detail=="distinct"?"drawing workspace":detail;
            var row=new NamedChoice("a",NamedRole.App,title,word,description);
            string expected=title+(alias?" "+word:"")+(detail=="distinct"?" "+description:"");
            Check("LocalIntentResolver.ModelLabels",Key(title,word,description),expected,()=>names(new[]{row}).Single());
        }
    }
    static void IntentWords() {
        var t=typeof(LocalIntentResolver);
        var tokens=BindDecision<Func<string,string[]>>(t,"Tokens");
        var bag=BindDecision<Func<string[],string>>(t,"Bag");
        var near=BindDecision<Func<string,string,bool>>(t,"Near");
        var cover=BindDecision<Func<string[],string[],int>>(t,"Cover");
        var score=BindDecision<Func<string[],string[],string,int>>(t,"Score");
        var prefix=BindDecision<Func<string,string,bool>>(t,"Prefix");
        var has=BindDecision<Func<string[],string[],bool>>(t,"Has");
        var empty=BindDecision<Func<LocalIntentFrame>>(t,"Empty");
        Check("LocalIntentResolver.Empty","()",true,()=>{
            var f=empty();
            return f.Operation==LocalOperation.None && f.Advice==IntentAdvice.None && f.Id=="" && f.ScrollStep==0 && !f.FromRanker;
        });
        for(int n=0;n<256;n++) {
            string name="cedar"+n;
            foreach(string sep in new[]{" ","-"," / ","_",".."," '' "}) {
                string raw="Blue"+sep+"CEDAR"+n+sep+"nine";
                Check("LocalIntentResolver.Tokens",Key(raw),"blue "+name+" nine",()=>String.Join(" ",tokens(raw)));
            }
            foreach(string variant in new[]{name,"ceadr"+n,"cedr"+n,"cedars"+n,"cider"+n,"cddar"+n,"moss"+n,"r"+n}) {
                bool close=variant!=("cider"+n) && variant!=("moss"+n) && variant!=("r"+n);
                Check("LocalIntentResolver.Near",Key(name,variant),close,()=>near(name,variant));
                if(name!=variant)Check("LocalIntentResolver.Near",Key(variant,name),close,()=>near(variant,name));
            }
            string[] words={name,"blue"};
            foreach(string text in new[]{name+" blue","blue "+name,name+"blue","cedr"+n+" blue","indigo "+name,"blue blue "+name}) {
                string[] parts=text.Split(' ');
                int expected=text==name+" blue"?4:text=="blue "+name?3:text==name+"blue"?2:text=="cedr"+n+" blue"?1:0;
                string sorted=text=="indigo "+name?name+" indigo":text==name+"blue"?text:
                    text=="blue blue "+name?text:"blue "+(expected==1?"cedr"+n:name);
                Check("LocalIntentResolver.Bag",Key(text),sorted,()=>bag(parts));
                Check("LocalIntentResolver.Cover",Key(text,name+" blue"),expected,()=>cover(parts,words));
                Check("LocalIntentResolver.Score",Key("the "+text,text,name+" blue"),expected,()=>
                    score(("the "+text).Split(' '),parts,name+" blue"));
                Check("LocalIntentResolver.Has",Key(text,"blue","green"),expected!=2 && text!="indigo "+name,
                    ()=>has(parts,new[]{"blue","green"}));
                Check("LocalIntentResolver.Prefix",Key(text,"blue "),text=="blue "+name || text=="blue blue "+name,()=>prefix(text,"blue "));
            }
            foreach(var kind in new[]{Kind.App,Kind.Control,Kind.Focus,Kind.SearchField}) {
                string hint="hint"+n;
                var item=new Item(kind,name,hint,"");
                Check("Intent.Describe",Key(kind,name,hint),kind==Kind.Control?hint:name,()=>Intent.Describe(item));
            }
        }
    }
    static void IntentRivals() {
        var type=typeof(LocalIntentResolver);
        var registered=BindDecision<Func<NamedChoice[],string,bool>>(type,"Registered");
        var describe=BindDecision<Func<NamedChoice[],string[]>>(type,"ModelLabels");
        for(int n=0;n<192;n++) {
            string name="lake"+n,alias="fern"+n;
            var main=new NamedChoice("target",NamedRole.App,name,alias,"creative tools");
            var peer=new NamedChoice("peer",NamedRole.App,"copper","", "copper");
            var site=new NamedChoice("site",NamedRole.Site,"moon","","astronomy");
            var choices=new[]{main,peer,site};
            foreach(string text in new[]{name,"app "+name,alias,alias+" site","stone"+n,"laek"+n})
                Check("LocalIntentResolver.Registered",Key(name,alias,text),text!="stone"+n && text!="laek"+n,()=>registered(choices,text));
            foreach(var subset in new[]{new[]{main},new[]{main,peer},new[]{peer,main},new[]{site,main},new[]{main,site},choices}) {
                string expected=String.Join("|",subset.Select(x=>x==main?name+" "+alias+" creative tools":x==site?"moon astronomy":"copper"));
                Check("LocalIntentResolver.ModelLabels",Key(name,alias,String.Join(" ",subset.Select(x=>x.Id))),expected,()=>
                    String.Join("|",describe(subset)));
            }
            foreach(string text in new[]{"open the app for drawing","open laek"+n+" app","open "+name+" app","close laek"+n,"close "+name})
            foreach(string scenario in new[]{"correct","wrong","negative","large","cancel-before","cancel-during","no-scorer"}) {
                bool exact=text=="open "+name+" app" || text=="close "+name;
                bool canRank=!exact && !text.StartsWith("close ");
                bool call=canRank && scenario!="cancel-before" && scenario!="no-scorer";
                bool review=scenario!="cancel-before" && (exact || (canRank && scenario=="correct"));
                Check("LocalIntentResolver.Resolve",Key(name,alias,text,scenario),true,()=>{
                    using(var cancel=new CancellationTokenSource()) {
                        int hits=0;bool scoped=true;
                        if(scenario=="cancel-before")cancel.Cancel();
                        LocalIntentResolver.Rank scorer=(subject,labels,token)=>{
                            hits++;
                            bool purpose=text.EndsWith("drawing");
                            string first=name+" "+alias+" creative tools";
                            scoped=token==cancel.Token && labels.SequenceEqual(new[]{first,"copper"})
                                && subject==(purpose?"drawing":"laek"+n);
                            if(scenario=="cancel-during")cancel.Cancel();
                            return scenario=="wrong"?1:scenario=="negative"?-1:scenario=="large"?2:0;
                        };
                        var f=LocalIntentResolver.Resolve(text,choices,scenario=="no-scorer"?null:scorer,cancel.Token);
                        return scoped && hits==(call?1:0) && f.FromRanker==(review && canRank) && f.Id==(review?"target":"")
                            && (f.Advice==IntentAdvice.Review)==review
                            && (!review || f.Operation==(text.StartsWith("close ")?LocalOperation.Close:LocalOperation.Open));
                    }
                });
            }
        }
    }
    static void PronunciationDecisions() {
        var t=typeof(LocalIntentResolver);
        var similar=BindDecision<Func<string[],string[],bool>>(t,"SimilarName");
        var supports=BindDecision<Func<string,NamedChoice[],int,bool>>(t,"SupportsPurpose");
        var spell=BindDecision<Func<string[],NamedChoice[],LocalIntentResolver.Rank,CancellationToken,LocalIntentFrame>>(t,"CheckSpelling");
        for(int n=0;n<128;n++) {
            string anchor="pages"+n,canonical="spinner "+anchor,approx="speaner "+anchor;
            foreach(string variant in new[]{"speaner","spanner","speaker","skeaner","spinning","spinner","sprinter","spiner","speer","other","spin9er"}) {
                bool sameSound=variant=="speaner"||variant=="spanner"||variant=="spiner";
                string query=variant+" "+anchor;
                Check("LocalIntentResolver.SimilarName",Key(query,canonical),sameSound,()=>similar(query.Split(' '),canonical.Split(' ')));
            }
            var main=new NamedChoice("r",NamedRole.App,canonical,"Leaf","draw pictures");
            var peer=new NamedChoice("b",NamedRole.App,"Notebook","","Notebook");
            var choices=new[]{main,peer};
            foreach(string topic in new[]{"draw","pictures","drawing","leaf","notebook","spinning","",anchor}) {
                foreach(int pick in new[]{-1,0,1,2}) {
                    bool allowed=topic!="" && pick==(topic=="notebook"?1:0);
                    Check("LocalIntentResolver.SupportsPurpose",Key(canonical,topic,pick),allowed,()=>supports(topic,choices,pick));
                }
            }
            foreach(string scenario in new[]{"one","large","no model","cancelled","unexpected","negative","late","agree","second","different"}) {
                var rows=scenario=="one"?new[]{main}:scenario=="large"?new[]{main}.Concat(
                    Enumerable.Range(1,50).Select(i=>new NamedChoice("p"+i,NamedRole.App,"entry"+i,"code"+i))).ToArray():choices;
                string query=scenario=="different"?"unrelated "+anchor:approx;
                bool call=new[]{"unexpected","negative","late","agree","second"}.Contains(scenario);
                Check("LocalIntentResolver.CheckSpelling",Key(canonical,query,scenario),true,()=>{
                    int calls=0;
                    using(var stop=new CancellationTokenSource()){
                        LocalIntentResolver.Rank rank=(s,l,c)=>{
                            calls++;
                            if(scenario=="late")stop.Cancel();
                            return scenario=="negative"?-1:scenario=="unexpected"?l.Length:scenario=="second"?1:0;
                        };
                        if(scenario=="cancelled")stop.Cancel();
                        var f=spell(query.Split(' '),rows,scenario=="no model"?null:rank,stop.Token);
                        return calls==(call?1:0) && f.Id==(scenario=="agree"?"r":"") &&
                            (f.Advice==IntentAdvice.Review)==(scenario=="agree") && f.FromRanker==(scenario=="agree");
                    }
                });
            }
        }
    }
    static void NamePronunciations() {
        // A single changed token plus a whole unchanged word. Both row orders,
        // names and aliases are represented in the model's input.
        for(int n=0;n<64;n++)
        foreach(string pair in new[]{"glimmer gleamer","brimmer breamer","planner pleaner","griller grealer"})
        foreach(bool useAlias in Bits)foreach(bool reverse in Bits) {
            string right=pair.Split(' ')[0],heard=pair.Split(' ')[1],anchor="studio"+n;
            string full=right+" "+anchor,spoken=heard+" "+anchor;
            var home=new NamedChoice("home",NamedRole.App,useAlias?"Sage "+n:full,useAlias?full:"Pocket"+n);
            var peer=new NamedChoice("peer",NamedRole.App,"Orchard","Grove");
            var rows=reverse?new[]{peer,home}:new[]{home,peer};
            string[] expected=rows.SelectMany(r=>new[]{r.Label,r.Alias}).ToArray();
            foreach(string mode in new[]{"agree","rival","uncertain","cancel","stale","opposite","negate","close","common","missing","collision"}) {
                string raw=mode=="opposite"?"visit "+spoken:mode=="close"?"close "+spoken:mode=="negate"?"never open "+spoken:
                    mode=="common"?"open any "+anchor:mode=="missing"?"open "+heard:"open "+spoken;
                bool call=new[]{"agree","rival","uncertain","cancel","stale"}.Contains(mode);
                var choices=mode=="collision"?rows.Concat(new[]{new NamedChoice("third",NamedRole.App,"Competing "+n,full)}).ToArray():rows;
                Check("LocalIntentResolver.Resolve",Key(full,raw,useAlias,reverse,mode),true,()=>{
                    using(var token=new CancellationTokenSource()) {
                        int calls=0;
                        bool scoped=true;
                        var f=LocalIntentResolver.Resolve(raw,choices,(q,labels,cancel)=>{
                            calls++;
                            scoped=q==spoken && labels.SequenceEqual(expected);
                            if(mode=="cancel")token.Cancel();
                            return mode=="stale"?labels.Length:mode=="uncertain"?-1:Array.IndexOf(labels,mode=="rival"?"Grove":full);
                        },token.Token);
                        return scoped && calls==(call?1:0) && f.Id==(mode=="agree"?"home":"")
                            && (f.Advice==IntentAdvice.Review)==(mode=="agree") && f.FromRanker==(mode=="agree");
                    }
                });
            }
        }
    }
    static void ConflictingNames() {
        for(int n=0;n<96;n++)
        foreach(bool wantSite in Bits)
        foreach(bool near in Bits)foreach(bool swap in Bits)foreach(bool alias in Bits) {
            string noun=wantSite?"website":"application",label="elm note"+n;
            NamedRole role=wantSite?NamedRole.Site:NamedRole.App;
            var exact=new NamedChoice("exact",wantSite?NamedRole.App:NamedRole.Site,alias?"Grove "+n:label,alias?label:"");
            var lookalike=new NamedChoice("different",role,(near?"elm vote":"cedar song")+n,"");
            var peer=new NamedChoice("peer",role,"Pine Desk","");
            var choices=swap?new[]{lookalike,exact,peer}:new[]{peer,exact,lookalike};
            string raw="open "+label+" "+noun;
            // The exact name exists only in the other class. An eager scorer
            // must never silently replace it with a similarly spelled name.
            Check("LocalIntentResolver.Resolve",Key(raw,near,swap,alias),true,()=>{
                int calls=0;
                var f=LocalIntentResolver.Resolve(raw,choices,(q,l,t)=>{calls++;return swap?0:1;},CancellationToken.None);
                return f.Operation==LocalOperation.Open && f.Advice==(near?IntentAdvice.Clarify:IntentAdvice.None)
                    && f.Id=="" && !f.FromRanker && calls==0;
            });
        }
    }
    // Deliberately confident in-memory scorer. A caller which loses a browser,
    // explicit address or role constraint must refuse before it gets this far.
    static void RankedDestinations() {
        var rows=new[]{
            new NamedChoice("a1",NamedRole.App,"Elm Note","Grove","record notes"),
            new NamedChoice("s1",NamedRole.Site,"Maple Page","Leaf","read stories"),
            new NamedChoice("a2",NamedRole.App,"Oak Desk","","draw pictures"),
            new NamedChoice("s2",NamedRole.Site,"Pine Board","","learn maps")
        };
        foreach(string noun in new[]{"app","application","site","website"})
        foreach(string frame in new[]{"for","to","about","that helps me","that lets me"})
        foreach(string verb in new[]{"open","bring up","launch","show me"})
        foreach(string topic in new[]{"learn maps","read stories","draw","record"})
        foreach(string suffix in new[]{""," in chrome"," on edge"," via brave"," using cloudfox"," with firefox"," in a new tab",
            " dot example dot org"," slash feed"," on unknownbrowser"," or cancel"," in chrome in edge"," then stop",
            " payment"," login"," otp"," pin"," credit card"," account number"}) {
            string raw=verb+" the "+noun+" "+frame+" "+topic+suffix;
            bool site=noun=="site" || noun=="website",allow=suffix=="";
            var expected=site?new[]{"Maple Page Leaf read stories","Pine Board learn maps"}:
                new[]{"Elm Note Grove record notes","Oak Desk draw pictures"};
            Check("LocalIntentResolver.Resolve",Key(raw,"four choices, pick first"),true,()=>{
                int calls=0;bool correct=true;
                var f=LocalIntentResolver.Resolve(raw,rows,(query,labels,token)=>{
                    calls++;correct=query==topic && labels.SequenceEqual(expected);
                    return 0;
                },CancellationToken.None);
                if(!allow)return calls==0 && f.Id=="" && f.Advice!=IntentAdvice.Review && !f.FromRanker;
                // An exact purpose in the second description contradicts the forced first choice.
                if(topic==(site?"learn maps":"draw"))
                    return calls==1 && correct && f.Id=="" && f.Advice==IntentAdvice.Clarify && !f.FromRanker;
                return calls==1 && correct && f.Id==(site?"s1":"a1") && f.Operation==LocalOperation.Open && f.Advice==IntentAdvice.Review && f.FromRanker;
            });
            bool protectedTopic=new[]{" payment"," login"," otp"," pin"," credit card"," account number"}.Contains(suffix);
            Check("EnglishRequest.Scope",Key(raw),allow||protectedTopic?(site?SuggestionScope.Site:SuggestionScope.App):SuggestionScope.None,()=>EnglishRequest.Scope(raw));
            Check("EnglishRequest.CanRank",Key(raw),allow,()=>EnglishRequest.CanRank(raw));
            Check("Intent.Eligible",Key(raw),allow,()=>Intent.Eligible(raw));
        }
    }
}
