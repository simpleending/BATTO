using System;
using System.IO;
using System.Linq;
using Batto;

// Compiled as a separate console entry point. No microphone, browser, provider, or real app activation.
static class ModelVoiceVerification {
    static int checks;
    static void Check(bool okay, string name) {
        if (!okay) throw new InvalidOperationException(name);
        checks++;
    }

    static void ModelFixtures(string root, string linkedFolder) {
        Check(LocalModels.Discover("").Rows.Length == 0,"blank root not scanned");
        Check(LocalModels.Discover("..").Rows.Length == 0,"relative root not scanned");
        Check(LocalModels.Discover(@"\\example.invalid\outside").Rows.Length == 0,"UNC rejected before any access");
        Check(LocalModels.Discover(@"\\?\C:\unaddressed").Rows.Length == 0,"device path rejected");
        Check(LocalModels.Discover("https://example.invalid/model").Rows.Length == 0,"address not accepted as a folder");
        Check(LocalModels.Discover(linkedFolder).Rows.Length == 0,"linked root not followed");
        Check(LocalModels.Discover(Path.Combine(linkedFolder,"nested")).Rows.Length == 0,"linked ancestor not followed");
        Check(LocalModels.Discover(Path.Combine(root,"absent")).Rows.Length == 0,"absent directory stays untouched");
        Check(!Directory.Exists(Path.Combine(root,"absent")),"scan creates no directories");
        var headers = new byte[24];
        headers[0] = (byte)'G'; headers[1] = (byte)'G'; headers[2] = (byte)'U'; headers[3] = (byte)'F'; headers[4] = 3;
        File.WriteAllBytes(Path.Combine(root,"gamma.GGUF"),headers);
        headers[4] = 2;
        File.WriteAllBytes(Path.Combine(root,"Alpha.gguf"),headers);
        File.WriteAllBytes(Path.Combine(root,"Ternary-Bonsai-2-2B-Q2_0.gguf"),headers);
        File.WriteAllBytes(Path.Combine(root,"wrong-type.gguf"),new byte[] { 1,2,3,4 });
        File.WriteAllBytes(Path.Combine(root,"gamma.gguf.bak"),headers);
        headers[4] = 99;
        File.WriteAllBytes(Path.Combine(root,"unsupported.gguf"),headers);
        var child = Directory.CreateDirectory(Path.Combine(root,"nested"));
        File.WriteAllBytes(Path.Combine(child.FullName,"deep.gguf"),headers);
        var found = LocalModels.Discover(root);
        Check(found.Rows.Select(x => x.Name).SequenceEqual(new[] {
            "Alpha.gguf","gamma.GGUF","Ternary-Bonsai-2-2B-Q2_0.gguf","unsupported.gguf","wrong-type.gguf"
        }),"stable filename order, no extension near miss or recursive scan");
        Check(found.Rows[0].Status.Contains("compatibility not verified"),"v2 a header, not runtime compatibility");
        Check(found.Rows[1].Status.Contains("compatibility not verified"),"v3 a header, not runtime compatibility");
        Check(found.Rows[2].Status.Contains("size does not match"),"name does not pin a model");
        Check(found.Rows[3].Status.Contains("unsupported"),"future version not prematurely admitted");
        Check(found.Rows[4].Status.Contains("unsupported"),"truncated file not admitted");
        Check(found.Rows.All(x => !x.CanVerify),"none of synthetic fixtures is an admitted pin");
        Check(!LocalModels.VerifyPinned(found.Rows[2]).IntegrityVerified,"fake vendor-labelled file does not verify");
        Check(!LocalModels.VerifyPinned(null).IntegrityVerified,"missing selection not verified");
        Check(found.Message.Contains("No model was started"),"discovery truthfully labelled");
        var crowded = Directory.CreateDirectory(Path.Combine(root,"crowded"));
        for (int i = 0; i < 130; i++)
            File.WriteAllBytes(Path.Combine(crowded.FullName,i.ToString("000")+".gguf"),headers);
        var limited = LocalModels.Discover(crowded.FullName);
        Check(limited.Rows.Length == 128 && limited.Message.Contains("Stopped after 128"),"bounded admission with honest truncation");
    }

    static void IntentFixtures() {
        var c = new Catalog();
        // Synthetic app rows exercise the real catalog matcher without relying on installed apps or executing paths.
        c.Items.RemoveAll(x => x.Kind == Kind.App);
        c.Items.Add(new Item(Kind.App,"Notepad","",""));
        c.Items.Add(new Item(Kind.App,"Calculator","",""));
        Func<string,bool,SpokenIntent> spoken = (phrase,clear) => SpokenIntents.Resolve(c,new Transcript(phrase,clear));
        Check(c.Exact("open notepad, actually calculator") == null,"legacy whole-command parser cannot recognize this ordinary correction");
        var normal = spoken("open notepad",true);
        Check(normal.Decision == SpokenDecision.Candidate && normal.Item.Name == "Notepad" && !normal.AllowAuto,"known app earns a named proposal only");
        var correction = spoken("Open Notepad, actually Calculator",false);
        Check(correction.Decision == SpokenDecision.Candidate && correction.Item.Name == "Calculator" && correction.Corrected && !correction.AllowAuto,"bare app correction changes only the named proposal");
        var explicitCorrection = spoken("open notepad I mean open calculator",true);
        Check(explicitCorrection.Decision == SpokenDecision.Candidate && explicitCorrection.Item.Name == "Calculator" &&
            !explicitCorrection.AllowAuto,"explicit correction never inherits automatic authority");
        var scroll = spoken("scroll down",true);
        Check(scroll.Decision == SpokenDecision.Candidate && scroll.Item.Kind == Kind.Scroll && scroll.AllowAuto,"ordinary clear non-app gesture unchanged");
        Check(!spoken("scroll down",false).AllowAuto,"low-confidence gesture never authorizes auto");
        Check(!spoken("scroll down, actually scroll up",true).AllowAuto,"corrected gesture needs deliberate confirmation");
        Check(spoken("open notepad actually app that does not exist",true).Decision == SpokenDecision.NoMatch,"unknown correction does not fall back to the previous target");
        Check(spoken("open notepad actually open calculator actually open notepad",true).Decision == SpokenDecision.NoMatch,"multiple corrections do not silently pick");
        Check(spoken("do not open notepad",true).Decision == SpokenDecision.NoMatch,"negation yields no proposal");
        var alternative = spoken("open notepad or calculator",true);
        Check(alternative.Decision == SpokenDecision.Preview && alternative.Item == null && !alternative.AllowAuto,"alternatives stay a list");
        Check(spoken("search qqznoentry",true).Decision == SpokenDecision.NoMatch,"no result is not an action or a phantom preview");
        Check(spoken(new string('x',161),true).Decision == SpokenDecision.NoMatch,"long unknown input remains bounded");
        Check(spoken(" ",true).Decision == SpokenDecision.NoSpeech && SpokenIntents.Resolve(c,null).Decision == SpokenDecision.NoSpeech,"silent and missing audio are not commands");
        foreach (string word in new[] {"yes","confirm"}) {
            var answer = spoken(word,true);
            Check(answer.Decision == SpokenDecision.ConfirmationWord && answer.Item == null && !answer.AllowAuto,"clear word still has no target: "+word);
            Check(spoken(word,false).Decision == SpokenDecision.NoMatch,"unclear word cannot be a confirmation: "+word);
        }
        Check(spoken("yes calculator",true).Decision == SpokenDecision.NoMatch,"affirmation with a different target is not a confirmation");
        foreach (string word in new[] {"no","cancel","stop"})
            Check(spoken(word,true).Decision == SpokenDecision.Cancelled && spoken(word,true).Item == null,"negative word not an action: "+word);
        Check(Listening.Match(new Transcript("hey batto",true),"hey batto") == "","model-independent local wake still arms as before");
        Check(Listening.Match(new Transcript("hey batto scroll down",true),"hey batto") == "scroll down","model-independent exact wake command");
        Check(Listening.Match(new Transcript("hey batto",false),"hey batto") == null,"unclear wake does not arm");
    }

    [STAThread]
    static int Main(string[] args) {
        if ((args.Length!=2 && args.Length!=3) || !args.All(Path.IsPathRooted) ||
            !Directory.Exists(args[0]) || Directory.EnumerateFileSystemEntries(args[0]).Any()) return 2;
        try {
            ModelFixtures(args[0],args[1]);
            IntentFixtures();
            if(args.Length==3) {
                var result = LocalModels.Discover(args[2]);
                var pinned = result.Rows.SingleOrDefault(x => x.CanVerify);
                Check(pinned != null && pinned.Length == 546689504,"real recorded trial candidate detected without loading it");
                var admission = LocalModels.VerifyPinned(pinned);
                Check(admission.IntegrityVerified && admission.Message.Contains("Not enabled"),"real held artifact fingerprint, without inference");
                Console.WriteLine("{0} assertions including explicitly selected local Bonsai integrity; no inference or provider.",checks);
            } else Console.WriteLine("{0} assertions with synthetic local files only; no inference or provider.",checks);
            return 0;
        } catch (Exception e) {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}
