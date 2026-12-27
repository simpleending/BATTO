// Built only for the explicit, isolated hold-to-talk test. The approval probe
// is internal to this test binary. No microphone, real keystrokes or live site.
#if SCROLL_SPEECH
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Batto;

namespace Batto {
    sealed partial class Voice {
        internal bool PendingForTest {get{return pending!=null;}}
    }
}
sealed partial class Private {
    sealed class Example {
        internal string Id,Command;
        internal byte[] Bytes;
    }
    static Example[] Examples() {
        var folder=Environment.GetEnvironmentVariable("BATTO_FIXTURE_PCM");
        using(var source=typeof(Private).Assembly.GetManifestResourceStream("ScrollSpeech"))
        using(var reader=new StreamReader(source)) {
            var cases=reader.ReadToEnd().TrimEnd().Split('\n').Select(line=>{
                var cols=line.TrimEnd('\r').Split('\t');
                if(cols.Length!=3 || !Regex.IsMatch(cols[0],@"\A[a-zA-Z0-9_]+\z"))throw new InvalidDataException();
                var file=new FileInfo(Path.Combine(folder,cols[0]+".pcm"));
                if(file.Length<4800 || file.Length>OfflineSpeech.WindowBytes || (file.Length&1)!=0 ||
                    (file.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(cols[0]);
                var data=File.ReadAllBytes(file.FullName);
                if(StartupUpdates.Hash(new MemoryStream(data))!=cols[2])throw new InvalidDataException(cols[0]);
                return new Example{Id=cols[0],Command=cols[1],Bytes=data};
            }).ToArray();
#if SCROLL_TARGETS
            if(!cases.Select(x=>x.Id).SequenceEqual(new[]{"P37","P38","P39","P40","P41","P42","N34","N43"}) ||
                !cases[0].Bytes.SequenceEqual(cases[6].Bytes) || !cases[4].Bytes.SequenceEqual(cases[7].Bytes))
                throw new InvalidDataException("Unexpected target fixtures");
#elif SCROLL_CONTINUATIONS
            if(!cases.Select(x=>x.Id).SequenceEqual(new[]{"pos_kal16_0","pos_kal16_1","P35","P46","N21","N22"}) ||
               !cases[3].Bytes.SequenceEqual(cases[5].Bytes))
                throw new InvalidDataException("Unexpected continuation fixtures");
#elif SCROLL_PAGE_SPEECH
            var profiles=new[]{"david_slow","david_normal","david_fast","zira_slow","zira_normal","zira_fast"};
            var ids=profiles.SelectMany(profile=>new[]{"07","08","09","10","13","14","15","21"}.Select(i=>profile+"_"+i));
            if(!cases.Select(x=>x.Id).SequenceEqual(ids) || cases.Any(x=>x.Command!=
                    (x.Id.EndsWith("_07",StringComparison.Ordinal)?"scroll down":
                     x.Id.EndsWith("_08",StringComparison.Ordinal)?"scroll up":"none")))
                throw new InvalidDataException("Unexpected page speech fixtures");
#else
            if(cases.Select(x=>x.Id).Distinct().Count()!=24 || cases.Length!=24 ||
               cases.Count(x=>x.Command=="scroll down")!=4 || cases.Count(x=>x.Command=="scroll up")!=4 ||
               cases.Count(x=>x.Command=="none")!=16)throw new InvalidDataException("Unexpected speech corpus");
#endif
            return cases;
        }
    }
    static void CheckTrace(string trace,bool moved) {
        // The explanatory header names EffectVerified even on a refusal.
        // Count recorded events only, across all attempts since the fixture reset.
        var requests=Regex.Matches(trace,@"\| dispatch=(\d+) observed \|");
        int count=requests.Cast<Match>().Sum(match=>Int32.Parse(match.Groups[1].Value));
        int effects=Regex.Matches(trace,@"ms EffectVerified\b").Count;
        if(requests.Count==0 || trace.Contains("intermediate stages truncated") ||
            count!=(moved?1:0) || effects!=count)
            throw new Exception("Unexpected request boundary or effect "+trace);
    }
#if SCROLL_CONTINUATIONS
    // The same physical recording is replayed with different prior amounts,
    // with no prior scroll, after expiry and after a non-repeatable endpoint.
    async Task CheckContinuation(Example[] examples,string id,string expected) {
        var sample=examples.Single(x=>x.Id==id);
        var before=await Task.Run(()=>Layout());
        voice.Trace.Clear();
        voice.Trace.Start();
        next=sample.Bytes;held=true;mic=null;press.Restart();
        voice.Start(Prefs.Keys[2].Code,false);
        await Until(()=>mic!=null && mic.Done,"capture");
        if(!voice.Active || !mic.Live || mic.Supplied!=sample.Bytes.Length || voice.PendingForTest)
            throw new Exception("Early result or wrong frame count for "+id);
        held=false;
        await Until(()=>!voice.Active || voice.PendingForTest,"continuation");
        if(voice.PendingForTest)throw new Exception("Unexpected prompt for "+id+" "+Label());
        await Task.Delay(320);
        var after=await Task.Run(()=>Layout());
        int y=before[0],view=before[1];
        double goal;
        switch(expected) {
        case "none":goal=y;break;
        case "up":goal=y-view;break;
        case "down":goal=y+view;break;
        case "top":goal=0;break;
        case "half":goal=y+view*.5;break;
        case "small":goal=y+40;break;
        default:throw new ArgumentException(expected);
        }
        string hud=Label();
        bool reported=hud.StartsWith("Scrolled",StringComparison.Ordinal);
        Console.WriteLine("{0} expected={1} y={2}->{3} view={4} status={5}",id,expected,y,after[0],view,hud);
        if(mic.Live || before[1]!=after[1] || before[2]!=after[2] || goal<0 || goal>before[2]-view ||
           Math.Abs(after[0]-goal)>(expected=="half"?1:0) || reported!=(goal!=y))
            throw new Exception("Unverified continuation for "+id);
        string trace=voice.Trace.Snapshot();
        CheckTrace(trace,goal!=y);
        string count=goal==y?"dispatch=0 observed":"dispatch=1 observed";
        if(id=="N22" && !trace.Contains("PreviousScrollMismatch"))
            throw new Exception("Unexpected request boundary "+trace);
        Console.WriteLine("{0} {1}",id,count);
        if(id=="N22" && !hud.Contains("previous scroll"))
            throw new Exception("Replaced target reported as an inactive browser");
        if(id=="P35" && expected=="none" && hud!="Already at the top.")
            throw new Exception("Confirmed boundary reported as an unknown pane "+trace);
        if(id=="P46" && expected=="none" && hud!="Scroll once first.")
            throw new Exception("A missed phrase cannot stand in for a refused repeat");
    }
#if SCROLL_REPLACEMENT
    bool ReplacementReady() {
        if(!Active)throw new Exception("Lost replacement page");
        var u=Page.Client;
        var state=u.ElementFromHandle(Hwnd).FindFirst(NativeUI.TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30011,"stage"));
        return state!=null && state.CurrentName=="Replaced pane at identical offset";
    }
#endif
    async Task CheckSeries(Example[] examples) {
#if SCROLL_REPLACEMENT
        if(await Task.Run(()=>ReplacementReady()))throw new Exception("Unexpected starting pane");
        await CheckContinuation(examples,"pos_kal16_1","up");
        for(int i=0;i<50 && !await Task.Run(()=>ReplacementReady());i++)await Task.Delay(100);
        var replacement=await Task.Run(()=>Layout());
        if(!await Task.Run(()=>ReplacementReady()) || replacement[0]!=replacement[1]*2)
            throw new Exception("Setup failed to replace pane at exactly the prior offset");
        await CheckContinuation(examples,"N22","none");
        Console.WriteLine("Replacement pane remained stationary");
#else
        await CheckContinuation(examples,"P46","none");
        await CheckContinuation(examples,"pos_kal16_1","up");
        await CheckContinuation(examples,"P46","up");
        await Task.Delay(10500);
        await CheckContinuation(examples,"P46","none");
        await CheckContinuation(examples,"N21","none");
        await CheckContinuation(examples,"pos_kal16_0","down");
        await CheckContinuation(examples,"P46","down");
        await CheckContinuation(examples,"P35","top");
        await CheckContinuation(examples,"P46","none");
        await CheckContinuation(examples,"P35","none");
        Prefs.ScrollBy=2;
        await CheckContinuation(examples,"pos_kal16_0","half");
        Prefs.ScrollBy=0;
        await CheckContinuation(examples,"P46","half");
        Prefs.ScrollBy=1;
        await CheckContinuation(examples,"pos_kal16_0","small");
        Prefs.ScrollBy=0;
        await CheckContinuation(examples,"P46","small");
        Console.WriteLine("14 continuation checks passed");
#endif
    }
#endif
    async Task ScrollDocument() {
        var examples=Examples();
        Prefs=new Preferences("unused"){Voice=true,Auto=true,Mode=ListenMode.Hold,UsePotion=false,UseNeedle=false};
        voice=new Voice(this);
#if !SCROLL_CONTINUATIONS && !SCROLL_TARGETS
        int automatic=0,confirmed=0,missed=0,negative=0,preference=0;
#endif
        try {
            string model=Path.Combine(Environment.GetEnvironmentVariable("BATTO_FIXTURE_MODEL"),"ggml-base.en.bin");
            if(!voice.Offline.Configure(model))throw new Exception("Pinned local speech package unavailable");
            for(int i=0;i<20 && !await Task.Run(()=>Page.Read(this)!=null);i++)await Task.Delay(100);
#if SCROLL_TARGETS
            await CheckPaneTargets(examples);
#elif SCROLL_CONTINUATIONS
            int[] start=await StableLayout(3,6);
            Console.WriteLine("Initial position {0}/{1}/{2}",start[0],start[1],start[2]);
            await CheckSeries(examples);
#else
            int[] start=await StableLayout(3,6);
            foreach(byte setting in new byte[]{0,1,2}) {
                Prefs.ScrollBy=setting;
                foreach(var test in examples) {
                    if(setting!=0 && test.Id!="pos_kal16_0" && test.Id!="pos_kal16_1")continue;
                    var before=await Task.Run(()=>Layout());
                    bool intended=test.Command!="none";
                    if(before[0]<before[1] || before[0]+2*before[1]>before[2])throw new Exception("Fixture at boundary");
#if SCROLL_PAGE_SPEECH
                    int priorResults=unexpectedResults;
#endif
                    voice.Trace.Clear();voice.Trace.Start();
                    next=test.Bytes;held=true;mic=null;press.Restart();
                    voice.Start(Prefs.Keys[2].Code,false);
                    await Until(()=>mic!=null && mic.Done,"capture");
                    if(!voice.Active || !mic.Live || mic.Supplied!=test.Bytes.Length || voice.PendingForTest)
                        throw new Exception("Early result or wrong frame count for "+test.Id);
                    held=false;
                    await Until(()=>!voice.Active || voice.PendingForTest,"decision");
                    bool review=voice.PendingForTest;
#if SCROLL_PAGE_SPEECH
                    if(review)throw new Exception("Unexpected proposal for "+test.Id);
#endif
                    if(review) {
                        var unchanged=await Task.Run(()=>Layout());
                        if(!intended || setting!=0 || Label().ToLowerInvariant()!=test.Command+"?" || before[0]!=unchanged[0])
                            throw new Exception("Unexpected proposal or movement before consent for "+test.Id);
                        CheckTrace(voice.Trace.Snapshot(),false);
                        voice.Confirm(); // Test-only approval of the precise visible request.
                        await Until(()=>!voice.Active,"approval");
                    }
                    await Task.Delay(320);
                    var after=await Task.Run(()=>Layout());
                    int dy=after[0]-before[0];
                    CheckTrace(voice.Trace.Snapshot(),dy!=0);
                    bool success=Label().StartsWith("Scrolled",StringComparison.Ordinal);
                    Console.WriteLine("{0} preference={1} review={2} y={3}->{4} view={5} reported={6}",
                        test.Id,setting,review,before[0],after[0],after[1],success);
                    if(mic.Live || after[1]!=start[1] || after[2]!=start[2] || success!=(dy!=0))
                        throw new Exception("Unverified effect or invalid observation for "+test.Id);
#if SCROLL_PAGE_SPEECH
                    if(unexpectedResults!=priorResults)Console.WriteLine("Unexpected results for "+test.Id);
#endif
                    if(!intended) {
                        if(dy!=0 || review)throw new Exception("Unexpected action for "+test.Id);
                        negative++;continue;
                    }
                    if(dy==0) {
                        if(Label().Contains("Models"))throw new Exception("Working decoder reported as a setup problem for "+test.Id);
                        if(setting==0)missed++;
                        continue;
                    }
                    double distance=setting==1?40:setting==2?before[1]*.5:before[1];
                    if(Math.Sign(dy)!=(test.Command=="scroll down"?1:-1) || Math.Abs(Math.Abs(dy)-distance)>1)
                        throw new Exception("Wrong direction or amount for "+test.Id);
                    if(setting!=0)preference++;
                    else if(review)confirmed++;
                    else automatic++;
                }
            }
#if SCROLL_PAGE_SPEECH
            Console.WriteLine("automatic={0} confirmed={1} missed={2} negatives={3}/36",automatic,confirmed,missed,negative);
            if(automatic!=12 || confirmed!=0 || missed!=0 || negative!=36 || preference!=0 || unexpectedResults!=0)
#else
            Console.WriteLine("automatic={0} confirmed={1} missed={2} negatives={3}/16 preferences={4}/4",automatic,confirmed,missed,negative,preference);
            if(automatic+confirmed!=8 || missed!=0 || negative!=16 || preference!=4)
#endif
                throw new Exception("Spoken scroll gate incomplete");
#endif
        } finally {held=false;voice.Stop();voice.Offline.Dispose();}
    }
}
#endif
