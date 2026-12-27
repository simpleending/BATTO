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
                if(cols.Length!=3 || !Regex.IsMatch(cols[0],@"\A[a-z0-9_]+\z"))throw new InvalidDataException();
                var file=new FileInfo(Path.Combine(folder,cols[0]+".pcm"));
                if(file.Length<4800 || file.Length>OfflineSpeech.WindowBytes || (file.Length&1)!=0 ||
                    (file.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(cols[0]);
                var data=File.ReadAllBytes(file.FullName);
                if(StartupUpdates.Hash(new MemoryStream(data))!=cols[2])throw new InvalidDataException(cols[0]);
                return new Example{Id=cols[0],Command=cols[1],Bytes=data};
            }).ToArray();
            if(cases.Select(x=>x.Id).Distinct().Count()!=24 || cases.Length!=24 ||
               cases.Count(x=>x.Command=="scroll down")!=4 || cases.Count(x=>x.Command=="scroll up")!=4 ||
               cases.Count(x=>x.Command=="none")!=16)throw new InvalidDataException("Unexpected speech corpus");
            return cases;
        }
    }
    async Task ScrollDocument() {
        var examples=Examples();
        Prefs=new Preferences("unused"){Voice=true,Auto=true,Mode=ListenMode.Hold,UsePotion=false,UseNeedle=false};
        voice=new Voice(this);
        int automatic=0,confirmed=0,missed=0,negative=0,preference=0;
        try {
            string model=Path.Combine(Environment.GetEnvironmentVariable("BATTO_FIXTURE_MODEL"),"ggml-base.en.bin");
            if(!voice.Offline.Configure(model))throw new Exception("Pinned local speech package unavailable");
            for(int i=0;i<20 && !await Task.Run(()=>Page.Read(this)!=null);i++)await Task.Delay(100);
            int[] start=await Task.Run(()=>Layout());
            if(start[1]<=0 || start[0]!=3*start[1] || start[2]<start[1]*6)
                throw new Exception("Expected a scrollable document with room in both directions");
            foreach(byte setting in new byte[]{0,1,2}) {
                Prefs.ScrollBy=setting;
                foreach(var test in examples) {
                    if(setting!=0 && test.Id!="pos_kal16_0" && test.Id!="pos_kal16_1")continue;
                    var before=await Task.Run(()=>Layout());
                    bool intended=test.Command!="none";
                    if(before[0]<before[1] || before[0]+2*before[1]>before[2])throw new Exception("Fixture at boundary");
                    next=test.Bytes;held=true;mic=null;press.Restart();
                    voice.Start(Prefs.Keys[2].Code,false);
                    await Until(()=>mic!=null && mic.Done,"capture");
                    if(!voice.Active || !mic.Live || mic.Supplied!=test.Bytes.Length || voice.PendingForTest)
                        throw new Exception("Early result or wrong frame count for "+test.Id);
                    held=false;
                    await Until(()=>!voice.Active || voice.PendingForTest,"decision");
                    bool review=voice.PendingForTest;
                    if(review) {
                        var unchanged=await Task.Run(()=>Layout());
                        if(!intended || setting!=0 || Label().ToLowerInvariant()!=test.Command+"?" || before[0]!=unchanged[0])
                            throw new Exception("Unexpected proposal or movement before consent for "+test.Id);
                        voice.Confirm(); // Test-only approval of the precise visible request.
                        await Until(()=>!voice.Active,"approval");
                    }
                    await Task.Delay(320);
                    var after=await Task.Run(()=>Layout());
                    int dy=after[0]-before[0];
                    bool success=Label().StartsWith("Scrolled",StringComparison.Ordinal);
                    Console.WriteLine("{0} preference={1} review={2} y={3}->{4} view={5} reported={6}",
                        test.Id,setting,review,before[0],after[0],after[1],success);
                    if(mic.Live || after[1]!=start[1] || after[2]!=start[2] || success!=(dy!=0))
                        throw new Exception("Unverified effect or invalid observation for "+test.Id);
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
            Console.WriteLine("automatic={0} confirmed={1} missed={2} negatives={3}/16 preferences={4}/4",automatic,confirmed,missed,negative,preference);
            if(automatic+confirmed!=8 || missed!=0 || negative!=16 || preference!=4)
                throw new Exception("Spoken scroll gate incomplete");
        } finally {held=false;voice.Stop();voice.Offline.Dispose();}
    }
}
#endif
