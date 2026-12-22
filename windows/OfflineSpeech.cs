using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Batto {
    enum PackageStatus { Unavailable, UnsupportedLocation, Ready }

    // Pinned, standalone local CPU-only helper; no network, shell, microphone or model downloads.
    sealed class OfflineSpeech:IDisposable {
        internal const string ModelSha="a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002",
            RuntimeSha="328b25a0b0b81235a6bfbed83f66a618224335d26fb8c4b29660c63ff996fd4c",
            FastRuntimeSha="ef00f01a5ae1e4d416c3e50e1e58fde98a809f024390a0ce9806d27e191e15a9";
        const long RuntimeBytes=1839104,FastRuntimeBytes=1877504;
        internal const int WindowBytes=256000; // Up to 8s; reject the whole overlong command, never act on a clipped prefix.
        const int FastBudget=RecognitionBudget.Fast,BasicBudget=RecognitionBudget.Basic,ColdBudget=RecognitionBudget.Cold,IdleMs=60000;
        readonly object gate=new object();
        readonly Timer idle;
        Process worker; Task<bool> ready; FileStream modelLock,binLock;
        string model,bin;bool accelerated;
        internal bool Accelerated {get{lock(gate)return accelerated;}}
        long eventId,frame,settings;
        int busy;
        internal bool Enabled {get{lock(gate)return modelLock!=null;}}
        internal int CommandWait(int nativeOnlyMs) {
            lock(gate){
                if(modelLock==null)return nativeOnlyMs;
                bool warm=worker!=null && ready!=null && ready.Status==TaskStatus.RanToCompletion && ready.Result;
                return RecognitionBudget.Command(warm,accelerated);
            }
        }
        internal bool Ready {get{lock(gate)return worker!=null && ready!=null && ready.Status==TaskStatus.RanToCompletion && ready.Result;}}
        internal bool Running {get{lock(gate)return worker!=null;}}
        internal OfflineSpeech(){idle=new Timer(_=>Idle(),null,Timeout.Infinite,Timeout.Infinite);}
        void Idle(){lock(gate){if(busy==0)DropLocked();}}
        internal static string PackagedModel {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Speech","ggml-base.en.bin");}}
        // Location refusal is separate from a missing or damaged package. Never
        // relax the trusted-path or content checks in order to supply the diagnostic.
        sealed class UnsupportedLocation : IOException {}
        static FileStream Verified(string path,long bytes,string hash){
            if(String.IsNullOrEmpty(path)||!Path.IsPathRooted(path))return null;
            path=Path.GetFullPath(path);
            if(path.StartsWith(@"\\",StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)throw new UnsupportedLocation();
            for(string x=path;x!=null;x=Path.GetDirectoryName(x))
                if((File.GetAttributes(x)&FileAttributes.ReparsePoint)!=0)throw new UnsupportedLocation();
            var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            try{if(f.Length!=bytes)return null;
                using(var sha=SHA256.Create()) if(!String.Equals(BitConverter.ToString(sha.ComputeHash(f)).Replace("-",""),hash,StringComparison.OrdinalIgnoreCase))return null;
                var keep=f;f=null;return keep;
            }finally{if(f!=null)f.Dispose();}
        }
        static void IsolateEnvironment(ProcessStartInfo si) {
            si.EnvironmentVariables.Clear();
            si.EnvironmentVariables["SystemRoot"]=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            si.EnvironmentVariables["WINDIR"]=si.EnvironmentVariables["SystemRoot"];
            si.EnvironmentVariables["PATH"]=Path.Combine(si.EnvironmentVariables["SystemRoot"],"System32");
        }
        static bool HasFastKernel(string basic) {
            var si=new ProcessStartInfo(basic,"--batto-check-avx2"){UseShellExecute=false,CreateNoWindow=true,
                WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Path.GetDirectoryName(basic)};
            IsolateEnvironment(si);
            try{using(var child=Process.Start(si)){
                if(child.WaitForExit(3500))return child.ExitCode==23;
                try{child.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }}catch(IOException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            return false;
        }
        internal long BeginConfigure(){lock(gate){DisableLocked();return settings;}}
        internal bool Configure(string path){return Configure(path,BeginConfigure());}
        internal bool Configure(string path,long ticket){return ConfigurePackage(path,ticket)==PackageStatus.Ready;}
        internal PackageStatus ConfigurePackage(string path,long ticket) {
            lock(gate)if(ticket!=settings)return PackageStatus.Unavailable;
            FileStream m=null,b=null;
            try{
                if(String.IsNullOrEmpty(path) || !String.Equals(Path.GetFileName(path),"ggml-base.en.bin",StringComparison.OrdinalIgnoreCase))return PackageStatus.Unavailable;
                string full=Path.GetFullPath(path);string runtime=Path.Combine(Path.GetDirectoryName(full),"batto-stt-worker.exe");
                m=Verified(full,147964211,ModelSha);if(m==null)return PackageStatus.Unavailable;
                b=Verified(runtime,RuntimeBytes,RuntimeSha);if(b==null)return PackageStatus.Unavailable;
                bool fast=false;
                if(HasFastKernel(runtime)){
                    string candidate=Path.Combine(Path.GetDirectoryName(full),"batto-stt-worker-avx2.exe");
                    FileStream accel=null;
                    try{accel=Verified(candidate,FastRuntimeBytes,FastRuntimeSha);}catch(IOException){}catch(UnauthorizedAccessException){}
                    if(accel!=null){b.Dispose();b=accel;runtime=candidate;fast=true;}
                }
                lock(gate){if(ticket!=settings)return PackageStatus.Unavailable;model=full;bin=runtime;accelerated=fast;modelLock=m;binLock=b;m=b=null;return PackageStatus.Ready;}
            } catch(UnsupportedLocation){return PackageStatus.UnsupportedLocation;}
            catch(IOException){return PackageStatus.Unavailable;}catch(UnauthorizedAccessException){return PackageStatus.Unavailable;}catch(ArgumentException){return PackageStatus.Unavailable;}catch(NotSupportedException){return PackageStatus.Unavailable;}catch(System.Security.SecurityException){return PackageStatus.Unavailable;}
            finally{if(b!=null)b.Dispose();if(m!=null)m.Dispose();}
        }
        void DropLocked(){
            var p=worker;worker=null;ready=null;frame=0;
            if(p!=null)try{try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}
                catch(System.ComponentModel.Win32Exception){} finally{p.Dispose();}} catch(InvalidOperationException){}
        }
        void Drop(Process p){lock(gate){if(Object.ReferenceEquals(p,worker))DropLocked();}}
        void DisableLocked(){unchecked{settings++;}DropLocked();if(modelLock!=null)modelLock.Dispose();if(binLock!=null)binLock.Dispose();modelLock=binLock=null;model=bin=null;accelerated=false;}
        internal void Disable(){lock(gate)DisableLocked();}
        public void Dispose(){Disable();idle.Dispose();}
        Process StartLocked(){
            if(worker!=null)return worker;
            var si=new ProcessStartInfo(bin,"--batto-local-asr-v1"){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                WorkingDirectory=Path.GetDirectoryName(model),RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
            // A static host with a fixed model basename and anonymous pipes: no shell,
            // mic, URLs, inherited loader paths, user-supplied scripts or network protocol.
            IsolateEnvironment(si);
            worker=Process.Start(si);frame=0;var exact=worker;
            // Model load is distinct from inference. Give a slow local disk one bounded
            // initialization window; do not cut off the first command at the warm deadline.
            ready=Task.Run(()=>{
                using(var timeout=new Timer(_=>Drop(exact),null,ColdBudget,Timeout.Infinite)){
                    try{var header=new byte[8];ReadFully(exact.StandardOutput.BaseStream,header,8);
                        if(!String.Equals(Encoding.ASCII.GetString(header),"BATTORT1",StringComparison.Ordinal)){Drop(exact);return false;}
                        return true;
                    }catch(IOException){}catch(InvalidOperationException){}
                    Drop(exact);return false;
                }
            });
            return worker;
        }
        internal Task<bool> Prepare() {
            lock(gate){
                if(modelLock==null)return Task.FromResult(false);
                try{StartLocked();if(busy==0)idle.Change(IdleMs,Timeout.Infinite);return ready;}
                catch(IOException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                DropLocked();return Task.FromResult(false);
            }
        }
        static void ReadFully(Stream s, byte[] target,int n){int at=0;while(at<n){int k=s.Read(target,at,n-at);if(k==0)throw new EndOfStreamException();at+=k;}}
        static string ReadFrame(Stream s,long expected) {
            var h=new byte[12]; ReadFully(s,h,h.Length);
            int size=BitConverter.ToInt32(h,8);
            if(BitConverter.ToInt64(h,0)!=expected || size<0 || size>96)throw new InvalidDataException("Invalid local response.");
            var words=new byte[size]; try{ReadFully(s,words,size);foreach(byte b in words)if(b<32 || b>126)throw new InvalidDataException("Invalid local text.");
                return Encoding.ASCII.GetString(words);}finally{Array.Clear(words,0,words.Length);}
        }
        internal string Decode(byte[] pcm,int count,CancellationToken stop) {return Decode(pcm,count,stop,null);}
        internal string Decode(byte[] pcm,int count,CancellationToken stop,VoiceDiagnostics.Sample observation) {
            if(stop.IsCancellationRequested || pcm==null || count<4800 || count>WindowBytes || count>pcm.Length || (count&1)!=0)return null;
            // No queue and no unbounded copies/processes. An overlapping/faulted call fails closed.
            if(Interlocked.CompareExchange(ref busy,1,0)!=0)return null;
            byte[] packet=null;Process p=null;long n,run;int budget;Task<bool> startup;
            try {
                lock(gate){if(modelLock==null||stop.IsCancellationRequested)return null;
                    idle.Change(Timeout.Infinite,Timeout.Infinite);p=StartLocked();startup=ready;budget=accelerated?FastBudget:BasicBudget;n=frame++;run=++eventId;}
                using(var limit=CancellationTokenSource.CreateLinkedTokenSource(stop)){
                    limit.CancelAfter(ColdBudget+budget);
                    using(limit.Token.Register(()=>{
                        if(observation!=null)observation.LocalDeadline(stop.IsCancellationRequested);
                        lock(gate){if(run==eventId && Object.ReferenceEquals(p,worker))DropLocked();}
                    })){
                        bool started=startup.Wait(ColdBudget,limit.Token);
                        if(!started || !startup.Result){
                            if(!started && observation!=null)observation.LocalDeadline(stop.IsCancellationRequested);
                            Drop(p);return null;
                        }
                        limit.Token.ThrowIfCancellationRequested();limit.CancelAfter(budget);
                        packet=new byte[count+12];Buffer.BlockCopy(BitConverter.GetBytes(count),0,packet,0,4);Buffer.BlockCopy(BitConverter.GetBytes(n),0,packet,4,8);Buffer.BlockCopy(pcm,0,packet,12,count);
                        var input=p.StandardInput.BaseStream;input.Write(packet,0,packet.Length);input.Flush();
                        Array.Clear(packet,0,packet.Length);packet=null;
                        string result=ReadFrame(p.StandardOutput.BaseStream,n);
                        lock(gate){if(limit.IsCancellationRequested||!Object.ReferenceEquals(worker,p))return null;}
                        return result;
                    }
                }
            }catch(OperationCanceledException){Drop(p);return null;}catch(IOException){Drop(p);return null;}catch(InvalidOperationException){Drop(p);return null;}
             catch(System.ComponentModel.Win32Exception){Drop(p);return null;}
            finally{if(packet!=null)Array.Clear(packet,0,packet.Length);lock(gate){
                Interlocked.Exchange(ref busy,0);if(worker!=null && Object.ReferenceEquals(p,worker))idle.Change(IdleMs,Timeout.Infinite);}}
        }
    }
}
