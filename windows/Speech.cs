using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Threading;

namespace Batto {
    // A bounded WinMM queue. Only completed headers enter the recognizer.
    sealed class HoldRecorder : ICapture {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format {
            public ushort tag, channels;
            public uint rate, bytes;
            public ushort align, bits, extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header {
            public IntPtr data;
            public uint length, recorded;
            public IntPtr user;
            public uint flags, loops;
            public IntPtr next, reserved;
        }
        [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr device, uint id, ref Format format, IntPtr cb, IntPtr state, uint flags);
        [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr device);
        [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr device);
        [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr device);
        readonly int size = Marshal.SizeOf(typeof(Header));
        const int chunk = 640, slots = 20; // 20 ms per header, 400 ms of scheduling headroom
        static readonly int flagOffset = Marshal.OffsetOf(typeof(Header), "flags").ToInt32();
        static readonly int countOffset = Marshal.OffsetOf(typeof(Header), "recorded").ToInt32();
        readonly byte[] block = new byte[chunk];
        readonly Action<byte[], int> consume;
        readonly System.Diagnostics.Stopwatch lastFrame = new System.Diagnostics.Stopwatch();
        internal long FirstFrameMs {get;private set;}
        IntPtr device, headers, buffer;
        int prepared, next;
        internal HoldRecorder(Action<byte[], int> receive) { consume = receive; }
        IntPtr At(int slot) { return IntPtr.Add(headers, slot * size); }
        bool Ready(int slot) { return (Marshal.ReadInt32(At(slot), flagOffset) & 1) != 0; }

        public bool Start() {
            lastFrame.Restart();
            var format = new Format { tag = 1, channels = 1, rate = 16000, bytes = 32000, align = 2, bits = 16 };
            if (device != IntPtr.Zero || waveInOpen(out device, uint.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                return false;
            buffer = Marshal.AllocHGlobal(slots * chunk);
            headers = Marshal.AllocHGlobal(slots * size);
            for (int i = 0; i < slots; i++) {
                var h = At(i);
                Marshal.StructureToPtr(new Header { data = IntPtr.Add(buffer, chunk * i), length = chunk }, h, false);
                if (waveInPrepareHeader(device, h, size) != 0) return false;
                prepared++;
                if (waveInAddBuffer(device, h, size) != 0) return false;
            }
            if(waveInStart(device)!=0)return false;
            return true;
        }

        public bool Pump(bool closing = false) {
            for (int i = 0; i < slots && Ready(next); i++) {
                // The last outstanding header has returned. There may have been a gap.
                if (!closing && Ready((next + slots - 1) % slots)) return false;
                var h = At(next);
                var part = (Header)Marshal.PtrToStructure(h, typeof(Header));
                if (part.recorded > chunk || (!closing && part.recorded != chunk) || (part.recorded & 1) != 0)
                    return false;
                if (part.recorded > 0) {
                    if(FirstFrameMs==0)FirstFrameMs=lastFrame.ElapsedMilliseconds;
                    lastFrame.Restart();
                    Marshal.Copy(part.data, block, 0, (int)part.recorded);
                    consume(block, (int)part.recorded);
                }
                if (!closing) {
                    Marshal.WriteInt32(h, countOffset, 0);
                    if (waveInAddBuffer(device, h, size) != 0) return false;
                }
                next = (next + 1) % slots;
            }
            // Zero-filled PCM is a healthy quiet microphone. Missing buffers are not.
            return closing || lastFrame.ElapsedMilliseconds < 1500;
        }

        public bool Finish(bool keep) {
            if (device == IntPtr.Zero) return false;
            bool continuous = keep && prepared == slots && !Ready((next + slots - 1) % slots);
            bool reset = waveInReset(device) == 0;
            bool success = continuous && reset && Pump(true);
            for (int i = 0; i < prepared; i++)
                if (waveInUnprepareHeader(device, At(i), size) != 0)
                    throw new IOException("The microphone did not release its buffer.");
            if (waveInClose(device) != 0) throw new IOException("The microphone did not close.");
            Array.Clear(block, 0, chunk);
            Marshal.Copy(new byte[slots * chunk], 0, buffer, slots * chunk);
            Marshal.FreeHGlobal(headers);
            Marshal.FreeHGlobal(buffer);
            device = IntPtr.Zero;
            return success;
        }
        public void Dispose() { Finish(false); }
    }

    sealed class Transcript {
        internal readonly string Text;
        internal readonly bool Clear, Website, Guided, ReviewApp, ReviewTab, Offline, Fragmented;
        internal Transcript(string text,bool clear,bool website=false,bool guided=false,bool reviewApp=false,bool reviewTab=false,bool offline=false,bool fragmented=false) {
            Text=text;Clear=clear;Website=website;Guided=guided;ReviewApp=reviewApp;ReviewTab=reviewTab;Offline=offline;
            Fragmented=fragmented;
        }
    }

    static class Speech {
        internal static readonly SpeechAudioFormatInfo Pcm = new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
        static readonly object gate = new object();
        // The actual installed app names used to build this catalog; wake/approval/dictation
        // grammars do not inherit these. Weak keys expire with their owning command grammar.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<string[],string[]> appNames =
            new System.Runtime.CompilerServices.ConditionalWeakTable<string[],string[]>();
        internal static bool ReviewableApp(string text,float confidence,string[] names) {
            if(names==null || !(confidence>=.50f && confidence<=1f) || String.IsNullOrEmpty(text))return false;
            string cmd=Catalog.Clean(text);
            return new[]{"open ","start ","launch "}.Any(verb =>
                cmd.StartsWith(verb,StringComparison.Ordinal) &&
                names.Contains(cmd.Substring(verb.Length),StringComparer.OrdinalIgnoreCase));
        }
        // Only the installed, in-process Windows desktop recognizer. No default audio input.
        internal static Transcript Decode(byte[] audio, string[] commands, CancellationToken cancel) {
            try {
                using (var stream = new MemoryStream(audio))
                    return DecodeStream(stream, commands, cancel, 8000);
            } finally { Array.Clear(audio, 0, audio.Length); }
        }

        static void LoadWebGrammar(SpeechRecognitionEngine engine, System.Globalization.CultureInfo culture, string wake) {
            // Free speech is never a clear command. It can only fill in a reviewed destination.
            var verbs=new Choices("open","launch","show","go to","visit","take me to");
            Action<GrammarBuilder> add=body=>{
                var rule=new GrammarBuilder { Culture=culture };
                if(wake!="")rule.Append(wake);
                rule.Append(body);
                rule.Append(new Choices("in chrome","in edge","in firefox","in brave"),0,1);
                engine.LoadGrammar(new Grammar(rule) { Name="address" });
            };
            var community=new GrammarBuilder { Culture=culture };
            community.Append(verbs);
            community.Append("the",0,1);
            community.AppendDictation();
            // An optional article plus free dictation consumed “open Reddit” as “open a Reddit”.
            community.Append(new Choices("subreddit","on reddit"));
            add(community);
            var suffix=new GrammarBuilder {Culture=culture};
            suffix.Append(verbs);
            suffix.Append("the");
            suffix.AppendDictation();
            suffix.Append("reddit");
            add(suffix);
            var named=new GrammarBuilder { Culture=culture };
            named.Append(verbs);
            named.Append(new Choices("r slash","reddit","subreddit"));
            named.AppendDictation();
            add(named);
            var search=new GrammarBuilder { Culture=culture };
            search.Append(new Choices("search the web for","search google for"));
            search.AppendDictation();
            add(search);
            var domain=new GrammarBuilder { Culture=culture };
            domain.Append(verbs);
            domain.AppendDictation();
            domain.Append("dot");
            var common=new GrammarBuilder { Culture=culture };
            common.Append(domain);
            common.Append(new Choices(Catalog.Endings));
            add(common);
            var path=new GrammarBuilder { Culture=culture };
            path.Append(common);
            path.Append("slash");
            path.AppendDictation();
            add(path);
            // Keep separator words out of free dictation for multi-label sites and spelling.
            var prefixes=new GrammarBuilder {Culture=culture};
            prefixes.Append(verbs);
            prefixes.Append(new Choices("www","docs","developer","developers","support","news","blog","mail","help","shop","learn","forum","api","en"));
            prefixes.Append("dot");
            prefixes.AppendDictation();
            prefixes.Append("dot");
            prefixes.Append(new Choices(Catalog.Endings));
            add(prefixes);
            var secondLevel=new GrammarBuilder {Culture=culture};
            secondLevel.Append(domain);
            secondLevel.Append(new Choices("co","com","org","net","ac","gov"));
            secondLevel.Append("dot");
            secondLevel.AppendDictation();
            add(secondLevel);
            var spelling=new GrammarBuilder {Culture=culture};
            spelling.Append(verbs);
            spelling.Append(new Choices("subreddit spelled","website spelled","r slash spelled"));
            spelling.Append(new Choices("a b c d e f g h i j k l m n o p q r s t u v w x y z zero one two three four five six seven eight nine dot slash dash underscore".Split(' ')),2,64);
            add(spelling);
            var spelledSite=new GrammarBuilder {Culture=culture};
            spelledSite.Append(verbs);
            spelledSite.Append("website spelled");
            spelledSite.Append(new Choices("a b c d e f g h i j k l m n o p q r s t u v w x y z zero one two three four five six seven eight nine dash".Split(' ')),1,32);
            spelledSite.Append("dot");
            spelledSite.Append(new Choices(Catalog.Endings));
            add(spelledSite);
            var section=new GrammarBuilder {Culture=culture};
            section.Append(common);
            section.Append("slash");
            section.Append(new Choices("about","about us","contact","help","blog","pricing","support","news","docs","settings","search","products","careers","privacy","login","jobs","shop"));
            add(section);
            domain.AppendDictation();
            add(domain);
        }

        // Build only one unused recognizer. No input, event handlers or prior transcript.
        static System.Threading.Tasks.Task<SpeechRecognitionEngine> prepared;
        static string[] preparedFor;
        static readonly object preparation = new object();

        internal static void Warm(string[] commands,string wake) {
            lock(preparation) {
                if(prepared!=null)return;
                preparedFor=commands;
                prepared=System.Threading.Tasks.Task.Run(()=>CreateEngine(commands,wake));
            }
        }

        internal static void ReleaseWarm() {
            lock(preparation) {
                if(prepared!=null)prepared.ContinueWith(t=>{if(t.Result!=null)t.Result.Dispose();});
                prepared=null; preparedFor=null;
            }
        }

        static SpeechRecognitionEngine TakeEngine(string[] commands,string wake) {
            System.Threading.Tasks.Task<SpeechRecognitionEngine> next=null;
            lock(preparation) {
                if(commands==preparedFor) {
                    next=prepared;
                    prepared=null; preparedFor=null;
                }
            }
            return next==null ? CreateEngine(commands,wake) : next.Result;
        }

        internal static bool Affirms(string words) { return Array.IndexOf(Voice.YesWords,words)>=0 || words=="yes please" || words=="confirm" || words=="go ahead"; }
        // Keep the known desktop recognizer first. Alternate installed English
        // recognizers are only used with their own culture and the same admission gates.
        internal static RecognizerInfo EnglishRecognizer() {
            var installed=SpeechRecognitionEngine.InstalledRecognizers();
            return installed.FirstOrDefault(r=>String.Equals(r.Id,"MS-1033-80-DESK",StringComparison.OrdinalIgnoreCase)) ??
                installed.FirstOrDefault(r=>String.Equals(r.Culture.Name,System.Globalization.CultureInfo.CurrentUICulture.Name,
                    StringComparison.OrdinalIgnoreCase)&&r.Culture.TwoLetterISOLanguageName=="en") ??
                installed.FirstOrDefault(r=>r.Culture.TwoLetterISOLanguageName=="en");
        }
        static SpeechRecognitionEngine CreateEngine(string[] commands,string wake,bool limitedReply=false) {
            SpeechRecognitionEngine engine=null;
            try {
                var info = EnglishRecognizer();
                if(info==null)return null;
                engine=new SpeechRecognitionEngine(info);
                bool reply=Voice.ReplyGrammar(commands) && wake=="";
                if(!limitedReply)engine.LoadGrammar(new DictationGrammar());
                if(reply) {
                    // Common acoustic neighbours compete as non-actionable words in both
                    // passes. General dictation is the primary rejection path.
                    engine.MaxAlternates=5;
                    var other=new GrammarBuilder {Culture=info.Culture};
                    other.Append(new Choices("yesterday","guess","best","chess","less","mess","west","test","dress","yet","maybe","next","now","note","notice","Jess","yes no","no yes","do not confirm","not now","a mess","I guess","did you say yes","yeast","yell","yawn","chefs","chip","yap","Ned","noodle","yeah no","yup no","yeah do not close this tab","close this tablet","close this tap"));
                    engine.LoadGrammar(new Grammar(other){Name="other"});
                }
                if (commands.Length > 0) {
                    string[] apps;
                    if(wake=="" && appNames.TryGetValue(commands,out apps) && apps.Length!=0) {
                        var explicitApp=new GrammarBuilder {Culture=info.Culture};
                        explicitApp.Append(new Choices("open","launch","start"));
                        explicitApp.Append(new Choices(apps));
                        engine.LoadGrammar(new Grammar(explicitApp){ Name="appLaunch", Priority=1 });
                    }
                    var grammar = new GrammarBuilder { Culture = info.Culture };
                    // Compose polite wording around requests, never around approval words.
                    bool requests=commands.Contains("scroll down");
                    if(requests) grammar.Append(new Choices(Catalog.Courtesy),0,1);
                    grammar.Append(new Choices(commands));
                    if(requests) grammar.Append("please",0,1);
                    engine.LoadGrammar(new Grammar(grammar) { Name = "local", Priority=reply ? 1 : 0 });
                    if(requests && wake=="") {
                        // Match entire multiword requests, not text embedded in conversation.
                        var tabs=commands.Where(q=>q=="close this tab" || q=="close the tab" ||
                            q=="close the current tab" || q=="close my current tab" ||
                            q.StartsWith("close this tab in ",StringComparison.Ordinal)).ToArray();
                        if(tabs.Length!=0) {
                            var tab=new GrammarBuilder {Culture=info.Culture};
                            tab.Append(new Choices(tabs)); engine.LoadGrammar(new Grammar(tab){Name="tabRequest",Priority=1});
                        }
                    }
                    if(requests || wake!="") {
                        LoadWebGrammar(engine,info.Culture,wake);
                        var slot=new GrammarBuilder{Culture=info.Culture};
                        if(wake!="")slot.Append(wake);
                        slot.Append(new Choices("where is","show the","focus the","find the","switch to","switch over to","find on page",
                            "the one under","actually the one","open the first","open the second","draft a reply saying",
                            "use snippet","make that","search using","spell it","scroll down in","scroll up in","type","dictate","please type","please dictate"));
                        slot.AppendDictation();
                        engine.LoadGrammar(new Grammar(slot){Name="guided"});
                    }
                    if (requests) {
                        // Give corrections a complete parse beside free-form domain dictation.
                        // This grammar only proposes a new name and can never produce a clear action.
                        var names=commands.Where(x=>x.StartsWith("open ",StringComparison.Ordinal))
                            .Select(x=>x.Substring(5)).ToArray();
                        var correction=new GrammarBuilder { Culture=info.Culture };
                        correction.Append(new Choices("open","launch","start"));
                        correction.Append(new Choices(names));
                        correction.Append(new Choices("actually","i mean"));
                        correction.Append(new Choices(names));
                        engine.LoadGrammar(new Grammar(correction) { Name="correction" });
                    }
                    if (commands.Contains("write on screen")) {
                        var note = new GrammarBuilder { Culture = info.Culture };
                        note.Append("write on screen");
                        note.AppendDictation();
                        engine.LoadGrammar(new Grammar(note) { Name = "note" });
                    }
                }
                return engine;
            } catch(Exception) {
                if(engine!=null)engine.Dispose();
                return null;
            }
        }

        internal static Transcript DecodeStream(Stream stream, string[] commands, CancellationToken cancel, int timeout, string wake="") {
            return DecodeStreamInner(stream,commands,cancel,timeout,wake,false);
        }

        static Transcript DecodeStreamInner(Stream stream,string[] commands,CancellationToken cancel,int timeout,string wake,bool limitedReply) {
            bool reply=Voice.ReplyGrammar(commands);
            if (!Monitor.TryEnter(gate)) return null;
            try {
                if(cancel.IsCancellationRequested)return null;
                using (var done = new ManualResetEvent(false))
                using (var engine = limitedReply ? CreateEngine(commands,wake,true) : TakeEngine(commands,wake)) {
                    if(engine==null || cancel.IsCancellationRequested)return null;
                    engine.SetInputToAudioStream(stream, Pcm);
                    var live=stream as LiveSpeech;
                    if(live!=null) {
                        engine.SpeechHypothesized+=(s,e)=>live.Hypothesis(e.Result.Text,wake,commands.Length>0);
                    }
                    var parts = new List<string>();
                    int rejected=0;
                    bool reviewNewTab=false, weakShortDictation=false;
                    string[] apps;appNames.TryGetValue(commands,out apps);
                    string reviewApp=null, reviewTab=null;
                    bool clear = true, website = true, error = false;
                    bool guided=true;
                    engine.SpeechRecognized += (s, e) => {
                        if(live!=null && live.Diagnostics!=null)live.Diagnostics.Engine(e.Result.Confidence,e.Result.Grammar is DictationGrammar,false);
                        if(live!=null)live.Hypothesis(e.Result.Text,wake,e.Result.Grammar.Name=="local");
                        guided &= e.Result.Grammar.Name=="guided" && e.Result.Confidence>=.82f;
                        parts.Add(e.Result.Text);
                        var q = Catalog.Clean(e.Result.Text);
                        if(reply && !limitedReply)weakShortDictation=e.Result.Grammar is DictationGrammar &&
                            e.Result.Confidence<.68f && q.Length<=28 && q.Split(' ').Length<=2 &&
                            !q.Split(' ').Any(w=>w=="no" || w=="not" || w=="never" || w=="cancel" || w=="stop");
                        bool appEcho=Object.ReferenceEquals(commands,Voice.AppApprovalWords) && (q=="confirm launch" || q=="yes open the app");
                        bool isolatedYes=!reply || (!Affirms(q) && !appEcho && !((Object.ReferenceEquals(commands,Voice.GuardedWords) || Object.ReferenceEquals(commands,Voice.CloseApprovalWords)) && !Voice.Negative(q))) || (e.Result.Confidence>=(limitedReply ? .89f : .86f) &&
                            !e.Result.Alternates.Any(z=>z.Grammar!=null && z.Grammar.Name=="other" &&
                                z.Confidence>=e.Result.Confidence-.045f));
                        if(e.Result.Grammar.Name=="tabRequest" && e.Result.Confidence>=.58f)reviewTab=q;
                        if((e.Result.Grammar.Name=="local" || e.Result.Grammar.Name=="appLaunch") &&
                            ReviewableApp(q,e.Result.Confidence,apps))reviewApp=q;
                        // Calibrate only explicit multiword navigation from the local grammar.
                        // Bare names, focus and approval words still require the higher confidence.
                        float threshold = q == "scroll down" || q == "scroll up" ? .70f :
                            q.StartsWith("new tab in ",StringComparison.Ordinal) ? .65f :
                            q=="open a new tab" || q=="open new tab" || q=="new chrome tab" || q=="new edge tab" ||
                            q.StartsWith("launch ",StringComparison.Ordinal) ? .73f :
                            q.StartsWith("go to ",StringComparison.Ordinal) ? .77f : .80f;
                        website &= e.Result.Confidence>=.65f && (e.Result.Grammar.Name=="address" || e.Result.Grammar.Name=="local");
                        clear &= isolatedYes && e.Result.Confidence >= threshold && (e.Result.Grammar.Name == "local" || e.Result.Grammar.Name=="tabRequest" ||
                            (e.Result.Grammar.Name=="appLaunch" && ReviewableApp(q,e.Result.Confidence,apps)));
                    };
                    engine.SpeechRecognitionRejected += (s,e)=>{
                        clear=website=guided=false;
                        rejected++;
                        var r=e.Result;
                        if(r!=null && live!=null && live.Diagnostics!=null)live.Diagnostics.Engine(r.Confidence,r.Grammar is DictationGrammar,true);
                        if(r!=null && r.Grammar!=null && r.Grammar.Name=="tabRequest" && r.Confidence>=.58f)reviewTab=Catalog.Clean(r.Text);
                        if(r!=null && r.Grammar!=null && (r.Grammar.Name=="local" || r.Grammar.Name=="appLaunch") &&
                            ReviewableApp(r.Text,r.Confidence,apps))reviewApp=r.Text;
                        // A lone weak “new tab” can ask for confirmation, never authorize Auto.
                        reviewNewTab=r!=null && r.Grammar!=null && r.Grammar.Name=="local" &&
                            r.Confidence>=.55f && Catalog.Clean(r.Text)=="new tab";
                    };
                    engine.RecognizeCompleted += (s, e) => {
                        error = e.Error != null || e.Cancelled || !e.InputStreamEnded;
                        done.Set();
                    };
                    engine.RecognizeAsync(RecognizeMode.Multiple);
                    int waitResult=WaitHandle.WaitAny(new[] { done, cancel.WaitHandle }, timeout);
                    if (waitResult != 0) {
                        if(live!=null && live.Diagnostics!=null)live.Diagnostics.NativeWait(waitResult,cancel.IsCancellationRequested);
                        engine.RecognizeAsyncCancel();
                        done.WaitOne(500);
                        return null;
                    }
                    if (error || cancel.IsCancellationRequested) return null;
                    if(limitedReply) return clear && parts.Count==1 && rejected==0 && Affirms(Catalog.Clean(parts[0])) ?
                        new Transcript(parts[0],true) : null;
                    if(reply && !clear && weakShortDictation && parts.Count==1 && rejected==0 && live!=null) {
                        using(var replay=live.ReplyReplay()) {
                            if(replay!=null) {
                                live.ReplyReplayTried=true;
                                // A single weak free-dictation guess is not an instruction. Require a
                                // separate high-confidence exact reply, plus complete-input and ambiguity checks.
                                var checkedReply=DecodeStreamInner(replay,commands,cancel,1100,"",true);
                                if(checkedReply!=null && !cancel.IsCancellationRequested)return checkedReply;
                            }
                        }
                    }
                    if(!reply && reviewTab!=null && parts.Count+rejected==1 && (!clear || rejected!=0))
                        return new Transcript(reviewTab,false,reviewTab:true);
                    if(reviewApp!=null && parts.Count+rejected==1 && (!clear || rejected!=0))
                        return new Transcript(reviewApp,false,false,false,true);
                    if (parts.Count==0) return rejected==1 && reviewNewTab ? new Transcript("new tab",false,true) : null;
                    return new Transcript(string.Join(" ", parts), clear && parts.Count == 1, website && parts.Count == 1,guided && parts.Count==1,
                        fragmented:parts.Count!=1 || rejected!=0);
                }
            } catch (Exception) { return null; }
            finally { Monitor.Exit(gate); }
        }

        // Keep the ordinary short-reply cap, competing grammar and confidence
        // rules. No affirmative can originate from the secondary decoder.
        internal static Transcript ConfirmScrollReply(byte[] pcm,string expected,string observed,CancellationToken cancel) {
            if(cancel.IsCancellationRequested || pcm==null || pcm.Length<4800 || pcm.Length>LiveSpeech.ReplyLimit ||
               (pcm.Length&1)!=0 || !Affirms(expected) || OfflineGrammar.Clean(observed)!=expected)return null;
            using(var stream=new MemoryStream(pcm,false)){
                var answer=DecodeStreamInner(stream,Voice.ApprovalWords,cancel,1100,"",true);
                return !cancel.IsCancellationRequested && answer!=null && answer.Clear &&
                    OfflineGrammar.Clean(answer.Text)==expected?answer:null;
            }
        }

        static bool ReplaySource(int bytes,string expected,HashSet<string> vocabulary,string observed,out bool scroll) {
            scroll=false;
            // A partial PCM16 sample or a different local transcript cannot
            // authorize an acoustic replay of the proposed command.
            if(bytes<12000 || bytes>OfflineSpeech.WindowBytes || (bytes&1)!=0 ||
               String.IsNullOrEmpty(expected) || String.IsNullOrWhiteSpace(observed))return false;
            scroll=OfflineGrammar.ScrollReplayName(vocabulary,expected)==expected;
            if(scroll)return OfflineGrammar.ScrollReplayName(vocabulary,observed)==expected;
            return OfflineGrammar.RoutineName(vocabulary,expected)==expected &&
                OfflineGrammar.RoutineName(vocabulary,observed)==expected;
        }

        // Only called when the unrestricted offline recognizer has already identified a
        // complete installed app, curated new-site tab or directional scroll. Independently
        // corroborate that SAME request against a competing Windows grammar.
        // Do not substitute this for wake detection, vague commands or any gated operation.
        internal static bool ConfirmsRoutine(byte[] pcm,string expected,HashSet<string> vocabulary,CancellationToken cancel,string observed){
            bool scroll;
            if(cancel.IsCancellationRequested || pcm==null || !ReplaySource(pcm.Length,expected,vocabulary,observed,out scroll))return false;
            Func<string,string> canonical=q=>scroll ? OfflineGrammar.ScrollReplayName(vocabulary,q) : OfflineGrammar.RoutineName(vocabulary,q);
            var words=scroll ? OfflineGrammar.ScrollVerificationWords(vocabulary) : OfflineGrammar.VerificationWords(vocabulary);
            if(words.Length==0)return false;
            // One replay-only candidate for this turn, never added to the permanent
            // vocabulary. No verifier if the independent decoder did not name a
            // registered navigation action exactly. SAPI keeps all competing choices.
            bool dynamic=false;
            if(!scroll) {
                string surface=observed.Trim().TrimEnd('.', '!', '?').Replace(',', ' ').ToLowerInvariant();
                if(System.Text.RegularExpressions.Regex.IsMatch(surface,@"\A[a-z0-9]+(?: +[a-z0-9]+)*\z") &&
                   !Array.Exists(words,w=>w==surface)) {
                    words=words.Concat(new[]{surface}).ToArray();dynamic=true;
                }
            }
            try {
                var info=EnglishRecognizer();
                if(info==null)return false;
                // Dispose the engine before the wait handle: cancellation may raise its final event.
                using(var done=new ManualResetEvent(false))
                using(var stream=new MemoryStream(pcm,false))
                using(var e=new SpeechRecognitionEngine(info)){
                    e.MaxAlternates=12;
                    var names=new GrammarBuilder{Culture=info.Culture};names.Append(new Choices(words));
                    e.LoadGrammar(new Grammar(names){Name="named"});
                    // The first pass already competed with open dictation. For scroll
                    // replay keep both directions, all amounts and all rejection rules.
                    if(dynamic)e.LoadGrammar(new DictationGrammar());
                    var reject=new GrammarBuilder{Culture=info.Culture};
                    reject.Append(new Choices("do not","don't","never","please don't","not now","cancel","stop","no","instead","don't do that","do nothing","wait","close this tab","close it","notepad","a new tablet","I guess","yes","chess","Jess","open it","do not open chrome","do not open notepad","don't open calculator","do not open youtube"));
                    e.LoadGrammar(new Grammar(reject){Name="other"});
                    var deny=new GrammarBuilder{Culture=info.Culture};deny.Append(new Choices("do not","don't","never","not","do not ever"));deny.Append(new Choices(words));
                    e.LoadGrammar(new Grammar(deny){Name="negated"});
                    bool matched=false,complete=false;int heard=0;
                    e.SpeechRecognized+=(o,ev)=>{
                        heard++;var r=ev.Result;
                        // This score alone never grants permission: the other decoder must
                        // independently have named this complete catalog destination too.
                        matched=r.Grammar.Name=="named" && r.Confidence>=.60f &&
                            canonical(r.Text)==expected &&
                            !r.Alternates.Any(a=>a.Grammar!=null && a.Confidence>=r.Confidence-.035f &&
                                (a.Grammar.Name!="named" || canonical(a.Text)!=expected));
                    };
                    e.SpeechRecognitionRejected+=(o,ev)=>{heard++;matched=false;};
                    e.RecognizeCompleted+=(o,ev)=>{complete=ev.Error==null&&!ev.Cancelled&&ev.InputStreamEnded;done.Set();};
                    e.SetInputToAudioStream(stream,Pcm);e.RecognizeAsync(RecognizeMode.Multiple);
                    if(WaitHandle.WaitAny(new[]{done,cancel.WaitHandle},1800)!=0){e.RecognizeAsyncCancel();done.WaitOne(500);return false;}
                    return !cancel.IsCancellationRequested && complete && heard==1 && matched;
                }
            }catch(InvalidOperationException){return false;}catch(ArgumentException){return false;}catch(System.Runtime.InteropServices.COMException){return false;}
        }
        internal static string[] Commands(Catalog catalog, bool allowNotes=false, bool launcher=false) {
            var list = new List<string>(catalog.Commands.Keys.Where(q=>!q.Contains("."))) { "cancel", "stop" };
            list.AddRange(catalog.Gestures.Keys);
            list.AddRange(Voice.Sizes.Keys);
            list.AddRange(Voice.Marks);
            list.AddRange(Guided.Words);
            list.AddRange(new[]{"go back a tab","go forward a tab","move one tab to the left","move one tab to the right",
                "switch over to the previous tab","switch over to the next tab","open another tab","give me a fresh tab",
                "close out this tab","close the tab I'm on","close my current tab"});
            if (allowNotes) list.Add("write on screen");
            foreach (var x in catalog.Items.Where(i => i.Launchable)) {
                list.Add("open " + x.Name);
                list.Add("launch " + x.Name);
                list.Add("start " + x.Name);
                if (x.Alias != "") list.Add("open " + x.Alias);
                if (launcher) {
                    list.Add(x.Name);
                    if(x.Kind==Kind.Website && x.Name=="YouTube")list.Add("you tube");
                    if(x.Alias!="") list.Add(x.Alias);
                }
            }
            // “Bring up a new tablet” otherwise competes with “…a new tab on Edge”.
            foreach(string request in list.Where(q=>q.StartsWith("open ",StringComparison.Ordinal) && !q.Contains(" tab on ")).ToArray())
                foreach(string verb in Catalog.OpenVerbs) list.Add(verb+request.Substring(4));
            // Keep destination and browser slots separate in the parser. Only installed
            // browsers and the local catalog supply high-confidence speech examples.
            var sites=catalog.Items.Where(x=>x.Kind==Kind.Website).Select(x=>Catalog.Clean(x.Name)).ToArray();
            foreach(var site in sites)list.Add("open "+site+" in a new tab");
            foreach(var tab in catalog.Items.Where(x=>x.Kind==Kind.NewTab && x.Path!="")) {
                string browser=Catalog.Clean(Catalog.BrowserLabel(tab.Path));
                list.Add("open another tab in "+browser);
                list.Add("close this tab in "+browser);
                foreach(string direction in new[]{"next","previous","last"})
                    list.Add("switch to the "+direction+" tab in "+browser);
                foreach(var site in sites) {
                    list.Add("open "+site+" in "+browser);
                    list.Add("open "+site+" in a new "+browser+" tab");
                }
            }
            list.AddRange(catalog.NamedTabs.Select(kv=>kv.Key));
            var commands=list.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(!allowNotes)appNames.Add(commands,catalog.Items.Where(x=>x.Kind==Kind.App)
                .Select(x=>Catalog.Clean(x.Name)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            return commands;
        }
    }
}
