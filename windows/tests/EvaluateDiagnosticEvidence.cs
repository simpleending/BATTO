using Batto;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Diagnostic=Batto.VoiceDiagnostics;
using Sample=Batto.VoiceDiagnostics.Sample;
using Native=Batto.VoiceDiagnostics.NativeStage;
using Fallback=Batto.VoiceDiagnostics.FallbackStage;
using Replay=Batto.VoiceDiagnostics.ReplayStage;
using Outcome=Batto.VoiceDiagnostics.Outcome;

internal static partial class FunctionEvaluations {
    // Read the signed PCM range in both byte alignments. Very loud garbage
    // surrounds the bounded window and the trailing half sample is incomplete.
    static void DiagnosticLevels() {
        var amplitude=BindDecision<Func<byte[],int,int,int>>(typeof(Diagnostic),"Amplitude");
        var level=BindDecision<Func<int,string>>(typeof(Diagnostic),"Level");
        for(int sample=short.MinValue;sample<=short.MaxValue;sample++) {
            int offset=(sample&1)+2;
            byte[] pcm={0,128,128,0,0,128,128,128};
            pcm[offset]=(byte)sample;pcm[offset+1]=(byte)(sample>>8);
            Check("VoiceDiagnostics.Amplitude",Key(sample,offset,3),Math.Abs(sample),()=>amplitude(pcm,offset,3));
        }
        // Construct nearest-decibel bins from half-step amplitudes. This does
        // not use the implementation's logarithmic conversion.
        int db=-91;
        for(int peak=0;peak<=32768;peak++) {
            while(peak>32768.0*Math.Pow(10,(db+.5)/20.0))db++;
            string expected=peak==0?"silence":db.ToString(CultureInfo.InvariantCulture)+" dBFS";
            Check("VoiceDiagnostics.Level",Key(peak),expected,()=>level(peak));
        }
    }

    static void DiagnosticOutcomes() {
        var describe=BindDecision<Func<Native,Fallback,Replay,string>>(typeof(Diagnostic),"DescribeStages");
        var mark=BindDecision<Action<CommandTrace.Attempt,Outcome,Native,Fallback,Replay>>(typeof(Diagnostic),"TraceStages");
        string[] first={"","no final","weak final","clear final","review candidate","guided candidate"};
        string[] second={"","not available for this turn","not needed","fallback not eligible","no bounded audio window",
            "no final","no words","other words","known routine words"};
        string[] third={"","not eligible","not corroborated","corroborated"};
        foreach(Native n in Enum.GetValues(typeof(Native)))
        foreach(Fallback f in Enum.GetValues(typeof(Fallback)))
        foreach(Replay r in Enum.GetValues(typeof(Replay))) {
            string expected=(n==Native.NotObserved?"":" Windows: "+first[(int)n]+".")+
                (f==Fallback.None?"":" Local: "+second[(int)f]+".")+
                (r==Replay.None?"":" Named replay: "+third[(int)r]+".");
            Check("VoiceDiagnostics.DescribeStages",Key(n,f,r),expected,()=>describe(n,f,r));
            foreach(Outcome o in Enum.GetValues(typeof(Outcome))) {
                var codes=new List<string>{"Began"};
                if(n!=Native.NotObserved)codes.Add("Native"+n);
                if(f!=Fallback.None)codes.Add("Local"+f);
                if(r!=Replay.None)codes.Add("Replay"+r);
                codes.Add(o==Outcome.Matched?"Recognized":o==Outcome.Target?"RecognitionTarget":o.ToString());
                Check("VoiceDiagnostics.TraceStages",Key(n,f,r,o),String.Join(" ",codes),()=>{
                    var owner=new CommandTrace();owner.Start();
                    var row=owner.Begin(CommandTrace.Input.Hold);
                    mark(row,o,n,f,r);
                    if(row.Dispatches!=0 || row.Category!=CommandTrace.Operation.None)throw new InvalidOperationException();
                    return String.Join(" ",row.Render().Split('/').Skip(1).Select(part=>part.Trim().Split(' ').Last()));
                });
            }
        }
    }

    static void DiagnosticOwnership() {
        var current=BindDecision<Func<Diagnostic,Sample,bool>>(typeof(Diagnostic),"Current");
        var aggregate=BindDecision<Func<Diagnostic,Sample,bool>>(typeof(Diagnostic),"AggregateCurrent");
        var finish=BindDecision<Action<Diagnostic,Sample,string,bool>>(typeof(Diagnostic),"Finish");
        var retire=BindDecision<Action<Diagnostic,bool>>(typeof(Diagnostic),"Retire");
        foreach(int bytes in new[]{2,30,32,34,318,638,640,642,4798,4800,4802,5118,5120,5122,16000,32000})
        foreach(bool tracing in Bits)
        foreach(bool ended in Bits)
        foreach(bool localLate in Bits)
        foreach(bool nativeLate in Bits) {
            var signal=new byte[bytes];
            Func<Diagnostic,CommandTrace,Sample> begin=(d,t)=>{
                d.Enable(true);if(tracing)t.Start();
                var s=d.Begin(t.Begin(CommandTrace.Input.Hold));s.Feed(signal,0,bytes);
                if(ended)s.EndpointReached();
                s.LocalDeadline(!localLate);
                s.NativeWait(WaitHandle.WaitTimeout,!nativeLate);
                return s;
            };
            string history=Key(bytes,tracing,ended,localLate,nativeLate);
            foreach(string stage in new[]{"active","off","reenabled","new turn","completed"})
            foreach(bool secondary in Bits) {
                var d=new Diagnostic();var t=new CommandTrace();
                var s=begin(d,t);
                if(stage=="off" || stage=="reenabled")d.Enable(false);
                if(stage=="reenabled")d.Enable(true);
                if(stage=="new turn")d.Begin();
                if(stage=="completed")d.TurnEnded();
                bool eligible=stage=="active";
                bool owns=eligible || tracing && (stage=="off" || stage=="reenabled");
                string state=Key(history,stage);
                if(!secondary) {
                    Check("VoiceDiagnostics.Current",state,owns,()=>current(d,s));
                    Check("VoiceDiagnostics.AggregateCurrent",state,eligible,()=>aggregate(d,s));
                }
                string before=d.Describe();
                Check("VoiceDiagnostics.Finish",Key(state,secondary),true,()=>{
                    finish(d,s,"Fixture outcome.",secondary);
                    string after=d.Describe();
                    if(current(d,s))return false;
                    if(!eligible)return after==before;
                    return after.Contains("Fixture outcome.") && after.Contains("Audio window "+(bytes/32)+" ms, peak silence") &&
                        after.Contains("Windows recognition timed out.")==nativeLate &&
                        after.Contains("The local decoder timed out.")==localLate &&
                        after.Contains("Optional local fallback contributed.")==secondary;
                });
            }
            foreach(bool budget in Bits)
            foreach(float score in new[]{0f,.5f,.86f,1f}) {
                var d=new Diagnostic();var t=new CommandTrace();
                var s=begin(d,t);s.Engine(score,false,false);
                Check("VoiceDiagnostics.Retire",Key(history,budget,score),true,()=>{
                    retire(d,budget);
                    string summary=d.Describe(), row=t.Snapshot();
                    retire(d,!budget);
                    string reason=budget?(ended?"wait expired after":"input window expired"):
                        (ended?"without a final result":"Capture ended before");
                    return !current(d,s) && d.Describe()==summary && t.Snapshot()==row &&
                        summary.Contains(reason) && summary.Contains("score "+Math.Round(score*100)+"/100") &&
                        row.Contains(budget?" BudgetExpired":" Unclear")==tracing;
                });
            }
        }
    }
}
