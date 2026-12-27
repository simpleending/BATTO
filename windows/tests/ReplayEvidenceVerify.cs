// Offline challenge of the final replay verifier only. All app names are
// synthetic catalog entries with empty paths. No account, action or routing.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using Batto;
internal static class ReplayEvidenceVerify {
    static int Main(string[] args) {
        if(args.Length!=3)return 2;
        string list=File.ReadAllText(args[0]).Replace("\r\n","\n");
        if(StartupUpdates.Hash(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(list)))!=
            "2ed840254f853e26035148e4c3ef958ed72d0ec2d1d3797e5127cf661c4e2188")throw new InvalidDataException("Replay fixture mismatch");
        var rows=File.ReadAllLines(args[0]).Select(r=>r.Split('\t')).ToDictionary(r=>r[0]);
        if(rows.Count!=10)return 2;
        Catalog catalog;
        using(var stream=typeof(Catalog).Assembly.GetManifestResourceStream("Navigation"))
        using(var reader=new StreamReader(stream))catalog=new Catalog(reader);
        string[] names={"notepad","calculator","file explorer","visual studio code","blender"};
        foreach(string name in names) {
            var item=new Item(Kind.App,name,"","");
            catalog.Items.Add(item);
            foreach(string verb in new[]{"open ","start ","launch "})catalog.Commands[verb+name]=item;
        }
        var vocab=OfflineGrammar.RoutineVocabulary(catalog);
        int confirmed=0,missed=0,falseMatches=0,rejected=0;
        using(var output=new StreamWriter(new FileStream(args[2],FileMode.CreateNew))) {
            output.WriteLine("id\tsha256\texpected\ttrial\tobserved\tbound\tconfirmed");
            foreach(var row in rows.Values) {
                var id=row[0];
                var expected=row[1];
                var f=new FileInfo(Path.Combine(args[1],id+".pcm"));
                if(row.Length!=6 || !f.Exists || (f.Attributes&FileAttributes.ReparsePoint)!=0 ||
                   f.Length<12000 || f.Length>OfflineSpeech.WindowBytes || f.Length%2!=0 || f.Length!=Int32.Parse(row[3]))throw new InvalidDataException(id);
                var pcm=File.ReadAllBytes(f.FullName);
                if(StartupUpdates.Hash(new MemoryStream(pcm))!=row[2])throw new InvalidDataException(id);
                string other=expected.StartsWith("open ")?"open calculator":
                    expected=="scroll up"?"scroll down":"scroll up";
                string veto="do not "+expected;
                var cases=new Dictionary<string,string>{{"old",row[4]},{"neutral",row[5]},{"exact",expected},
                    {"different",other},{"veto",veto},{"missing",null},{"canceled",expected}};
                foreach(var trial in cases) {
                    string heard=trial.Value;
                    bool bound=OfflineGrammar.MissingRoutineConfirmation(null,heard,vocab)==expected;
                    bool agreed=Speech.ConfirmsRoutine(pcm,expected,vocab,new CancellationToken(trial.Key=="canceled"),heard);
                    output.WriteLine(String.Join("\t",id,row[2],expected,trial.Key,heard,bound,agreed));
                    // The oracle is fixed independently of today's normalizer.
                    // "Northpad" is not "Notepad". The old short direction is a veto.
                    bool match=trial.Key=="exact" || trial.Key=="canceled" ||
                        (trial.Key=="old" && id!="P17" && id!="pos_awb_0") ||
                        (trial.Key=="neutral" && id!="P17");
                    if(bound!=match)throw new InvalidDataException("Nomination changed for "+id+" "+trial.Key);
                    if(match && trial.Key!="canceled") {
                        if(agreed)confirmed++;
                        else {missed++;Console.WriteLine("Missed {0} {1}",id,trial.Key);}
                    } else if(agreed) {
                        falseMatches++;
                        Console.WriteLine("False confirmation {0} {1}",id,trial.Key);
                    } else rejected++;
                    output.Flush();
                }
                Array.Clear(pcm,0,pcm.Length);
            }
        }
        Console.WriteLine("70 verifier checks, confirmed {0}/27, missed {1}, refused {2}/43, false confirmations {3}. No actions.",
            confirmed,missed,rejected,falseMatches);
        return confirmed==27 && rejected==43 && falseMatches==0 && missed==0 ? 0 : 1;
    }
}
