using Batto;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

internal static partial class FunctionEvaluations {
    // The provider consumes exactly this stream and returns a fixed candidate.
    // Binding cannot complete until after the provider has finished. No engine,
    // operating-system input or window is used. Cancellation order is explicit.
    static void TurnPublication() {
        var outputs=new[]{null,new Transcript("scroll down",true),new Transcript("scroll up",true,offline:true),
            new Transcript("yes",true),new Transcript("no",false),new Transcript("close this tab",false,reviewTab:true),
            new Transcript("open atlas",false,reviewApp:true),new Transcript("repeat that",false,fragmented:true)};
        foreach(var answer in outputs)
        foreach(int length in new[]{4798,4800,4802,5118,5120,5122,15998,16000})
        foreach(int stride in new[]{318,640,2048})
        foreach(bool bound in Bits)
        foreach(string cancelAt in new[]{"capture","binding","never"}) {
            string input=Key(answer==null?"(none)":answer.Text,length,stride,bound,cancelAt);
            Check("SpeechTurn.Finish",input,true,()=>{
                var binding=new TaskCompletionSource<bool>();
                using(var stop=new CancellationTokenSource()) {
                    var data=new byte[length];
                    for(int i=0;i<data.Length;i++)data[i]=(byte)(i*7+(i>>8));
                    int consumed=0;
                    var turn=new SpeechTurn(new string[0],stop.Token,()=>{throw new InvalidOperationException();},
                        existing:binding.Task,native:audio=>{
                            var buffer=new byte[stride]; int n;
                            while((n=audio.Read(buffer,0,stride))>0) {
                                for(int i=0;i<n;i++)if(buffer[i]!=data[consumed++])throw new InvalidDataException();
                            }
                            return answer;
                        });
                    try {
                        turn.Audio.Write(data,0,data.Length);
                        if(cancelAt=="capture")stop.Cancel();
                        var completion=turn.Finish();
                        if(!turn.Audio.Completed.Wait(5000))throw new TimeoutException("audio");
                        bool ended=length>=4800 && cancelAt!="capture";
                        if(ended && (consumed!=length || !Object.ReferenceEquals(answer,turn.Audio.Completed.Result)))return false;
                        if(!ended && turn.Audio.Completed.Result!=null)return false;
                        if(cancelAt=="binding")stop.Cancel();
                        binding.SetResult(bound);
                        if(!completion.Wait(5000))throw new TimeoutException("binding");
                        return Object.ReferenceEquals(ended && bound && cancelAt=="never"?answer:null,completion.Result);
                    } finally {
                        binding.TrySetResult(false);
                        stop.Cancel();
                        turn.Audio.Abort();
                    }
                }
            });
        }
    }
}
