#include <windows.h>
#include <intrin.h>
#include <fcntl.h>
#include <io.h>
#include <stdio.h>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>
#include "whisper.h"
// Local bounded stdio only. The model is opened beneath the verified working directory,
// not from a URL or from user-controlled arguments. Keep immutable model weights hot;
// allocate/free inference state for each request, never condition on earlier speech.
static void mute_log(enum ggml_log_level, const char *, void *) {}
static bool take(void *dst,size_t n) {auto p=static_cast<unsigned char *>(dst);while(n){auto got=fread(p,1,n,stdin);if(!got)return false;p+=got;n-=got;}return true;}
static bool allowed(char c) {return(c>='A'&&c<='Z')||(c>='a'&&c<='z')||c==' '||c=='.'||c=='!'||c==','||c=='?'||c=='\'';}
int main(int argc,char **argv) {
    if(argc==2 && std::string(argv[1])=="--batto-check-avx2"){
        // Only the BASELINE build is invoked in this mode. No model or audio is opened.
        int cpu[4]={};__cpuid(cpu,0);if(cpu[0]<7)return 22;
        __cpuidex(cpu,1,0);const uint32_t ecx=static_cast<uint32_t>(cpu[2]);
        const uint32_t mask=(1u<<12)|(1u<<20)|(1u<<27)|(1u<<28)|(1u<<29); // FMA,SSE4.2,OSXSAVE,AVX,F16C
        if((ecx&mask)!=mask || (_xgetbv(0)&6)!=6)return 22;
        __cpuidex(cpu,7,0);return (cpu[1]&(1<<5))?23:22;
    }
    if(argc!=2 || std::string(argv[1])!="--batto-local-asr-v1")return 2;
    _setmode(_fileno(stdin),_O_BINARY);_setmode(_fileno(stdout),_O_BINARY);
    whisper_log_set(mute_log,nullptr);
    auto cp=whisper_context_default_params();cp.use_gpu=false;
    std::unique_ptr<whisper_context,decltype(&whisper_free)> ctx(whisper_init_from_file_with_params_no_state("ggml-base.en.bin",cp),whisper_free);
    if(!ctx)return 3;
    if(fwrite("BATTORT1",1,8,stdout)!=8 || fflush(stdout))return 7;
    const uint32_t max=256000;
    uint32_t len; uint64_t expected=0, seq=0;
    while(take(&len,sizeof(len))){
        if(!take(&seq,sizeof(seq)) || seq!=expected++)return 4;
        if(len<4800 || len>max || (len&1))return 4;
        std::vector<int16_t> input(len/2);
        if(!take(input.data(),len))return 4;
        std::vector<float> samples(input.size()>65536?input.size():65536,0);
        for(size_t i=0;i<input.size();i++)samples[i]=static_cast<float>(input[i])/32768.0f;
        SecureZeroMemory(input.data(),len);
        std::unique_ptr<whisper_state,decltype(&whisper_free_state)> state(whisper_init_state(ctx.get()),whisper_free_state);
        if(!state)return 5;
        auto p=whisper_full_default_params(WHISPER_SAMPLING_GREEDY);
        p.vad=false; // This package does not ship the optional separate VAD model. Input is already one bounded turn.
        p.language="en";p.no_context=true;p.translate=false;p.n_threads=4;
        p.print_progress=false;p.print_realtime=false;p.print_special=false;p.print_timestamps=false;
        int err=whisper_full_with_state(ctx.get(),state.get(),p,samples.data(),static_cast<int>(samples.size()));
        SecureZeroMemory(samples.data(),samples.size()*sizeof(float));
        if(err)return 6;
        std::string text;
        if(whisper_full_n_segments_from_state(state.get())==1){
            const char *v=whisper_full_get_segment_text_from_state(state.get(),0);
            if(v){while(*v==' ')v++;for(;*v;v++){
                if(text.size()>=96 || !allowed(*v)){if(!text.empty())SecureZeroMemory(&text[0],text.size());text.clear();break;}text.push_back(*v);
            }}
        }
        state.reset();
        // Empty is a proper response (not a timeout). One framed write per request.
        const uint32_t result=static_cast<uint32_t>(text.size());
        if(fwrite(&seq,1,8,stdout)!=8 || fwrite(&result,1,4,stdout)!=4 || (result && fwrite(text.data(),1,result,stdout)!=result)||fflush(stdout))return 7;
        if(!text.empty())SecureZeroMemory(&text[0],text.size());
    }
    return 0;
}
