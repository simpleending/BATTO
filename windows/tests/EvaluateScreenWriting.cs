using Batto;
using System;
using System.ComponentModel;
using System.IO;

internal static partial class FunctionEvaluations {
    static void ScreenWritingCases() {
        foreach(WritingState state in Enum.GetValues(typeof(WritingState)))
        foreach(bool selected in Bits)
        foreach(bool readOnly in Bits) {
            bool eligible=selected && !readOnly &&
                (state==WritingState.Missing || state==WritingState.Cancelled || state==WritingState.Failed);
            Check("ScreenWritingSetup.CanDownload",Key(state,selected,readOnly),eligible,
                ()=>ScreenWritingSetup.CanDownload(state,selected,readOnly));
            foreach(bool approved in Bits)
            foreach(int code in new[]{0,3010,1223,5,-1,87,1602,1,2,50,100,1260,740})
            foreach(bool ready in Bits) {
                bool start=eligible && approved;
                var expected=!start?state:code==3010?WritingState.Restart:code==1223?WritingState.Cancelled:
                    code!=0?WritingState.Failed:ready?WritingState.Ready:WritingState.Recheck;
                Check("ScreenWritingSetup.Install",Key(state,selected,readOnly,approved,code,ready),
                    Key(expected,start?1:0,start && code==0?1:0,true),()=>{
                    int launches=0,checks=0;
                    bool fixedRequest=true;
                    var result=ScreenWritingSetup.Install(state,selected,readOnly,approved,request=>{
                        launches++;
                        fixedRequest=request.FileName==Path.Combine(Environment.SystemDirectory,"dism.exe") &&
                            request.WorkingDirectory==Environment.SystemDirectory && request.UseShellExecute &&
                            request.Verb=="runas" &&
                            request.Arguments=="/Online /Add-Capability /CapabilityName:Language.Speech~~~en-US~0.0.1.0 /Quiet /NoRestart";
                        if(code==1223 || code==5)throw new Win32Exception(code);
                        return code;
                    },()=>{checks++;return ready?WritingState.Ready:WritingState.Missing;});
                    return Key(result,launches,checks,fixedRequest);
                });
            }
        }
    }
}
