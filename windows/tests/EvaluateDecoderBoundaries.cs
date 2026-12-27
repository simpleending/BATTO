using Batto;
using System;
using System.Linq;
using System.Threading;

internal static partial class FunctionEvaluations {
    const string PlainDecode="OfflineSpeech.Decode(Byte[],Int32,CancellationToken)";
    const string ObservedDecode="OfflineSpeech.Decode(Byte[],Int32,CancellationToken,Sample)";

    static void DecoderBoundaries() {
        // A disabled local model cannot start a worker or publish old words.
        // Cross actual buffer capacities with independently declared byte counts.
        // Single-byte overhangs also exercise PCM16 alignment at the limits.
        int[] sizes={0,1,2,4798,4799,4800,4801,4802,5119,5120,5121,11999,12000,
            12001,31999,32000,32001,255998,255999,256000,256001,256002};
        var diagnostics=new VoiceDiagnostics();
        diagnostics.Enable(true);
        using(var decoder=new OfflineSpeech())
        foreach(int capacity in sizes.Concat(new[]{-1})) {
            var original=capacity<0?null:new byte[capacity];
            for(int i=0;i<capacity;i++)original[i]=(byte)(i*29+101);
            foreach(int count in sizes.Concat(new[]{-1,Int32.MinValue,Int32.MaxValue}))
            foreach(bool canceled in Bits)
            foreach(bool observed in Bits) {
                string key=Key(capacity<0?"null":capacity.ToString(),count,canceled);
                Check(observed?ObservedDecode:PlainDecode,key,true,()=>{
                    var input=original==null?null:(byte[])original.Clone();
                    var token=new CancellationToken(canceled);
                    var sample=observed?diagnostics.Begin():null;
                    string text=observed?decoder.Decode(input,count,token,sample):decoder.Decode(input,count,token);
                    bool clean=sample==null || (!sample.LocalWasLate && !sample.Ended && sample.Bytes==0 && sample.Score==-1);
                    diagnostics.TurnEnded();
                    return text==null && !decoder.Enabled && !decoder.Ready && !decoder.Running && !decoder.Accelerated &&
                        clean && (input==null || input.SequenceEqual(original));
                });
            }
        }
    }
}
