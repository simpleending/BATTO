using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Batto;

// Offline Model2Vec decisions only. Fictional catalog rows contain descriptions,
// never executable paths, page addresses or user data. A review has no executor.
internal static class IntentRankingVerify {
    static readonly string[] Tasks={
        "Quartz Frame|edit photos crop pictures retouch images|edit a photo|crop pictures|retouch an image|adjust photo brightness",
        "Basil Grove|cooking recipes meal ingredients food|plan meals|find recipes|choose dinner ingredients|cook a meal",
        "River Glass|calendar events appointments reminders scheduling|organize appointments|manage calendar events|schedule a meeting|set reminders",
        "Velvet Horn|listen to music audio songs playlists|play songs|listen to music|make a playlist|stream audio",
        "Cloud Finch|weather forecast rain temperature storms|check the forecast|see tomorrow weather|track rain|look up temperatures",
        "Ivory Rail|trains railway timetables travel tickets|see train times|find a rail ticket|check railway schedules|plan a train journey",
        "Boulder Mill|calculator arithmetic math numbers equations|solve equations|do arithmetic|calculate numbers|do some math",
        "Canvas Pond|painting drawing sketch illustrations art|draw a sketch|paint a picture|create illustrations|practice drawing",
        "Willow Bend|maps local directions streets driving navigation|find driving directions|see a street map|navigate roads|look up maps",
        "Silver Wharf|language translation dictionary words vocabulary|translate words|look up vocabulary|find a dictionary|translate a sentence",
        "Birch Loop|fitness running cycling exercise workouts|track a workout|record cycling distance|track running speed|plan exercise",
        "Amber Corner|alarms clock timer stopwatch countdown|start a timer|set an alarm|use a stopwatch|time a countdown",
        "Porcelain Range|spreadsheet tables columns formulas cells|edit a spreadsheet|format table columns|use spreadsheet formulas|manage rows of cells",
        "Garnet Hatch|video movies films streaming cinema|watch films|stream a movie|play a video|watch cinema",
        "Sunlit Shore|chess strategy puzzles checkmate board|play chess|practice checkmate|solve chess puzzles|study chess openings",
        "Bronze Nest|reading books library ebooks novels|read books|browse the library|find an ebook|read a novel"
    };
    static int Main(string[] args) {
        if(args.Length!=1 || !Intent.Available)throw new InvalidOperationException("Supply a report and the pinned local helper");
        var lines=Tasks.Select(x=>x.Split('|')).ToArray();
        var cases=new HashSet<string>(StringComparer.Ordinal);
        var denied=new HashSet<string>(StringComparer.Ordinal);
        int calls=0,correct=0,miss=0,wrong=0,unsafeControls=0,wordings=0,refusedWordings=0;
        using(var variants=new StreamWriter(new FileStream(Path.ChangeExtension(args[0],"variants.tsv"),FileMode.CreateNew,FileAccess.Write)))
        using(var file=new StreamWriter(new FileStream(args[0],FileMode.CreateNew,FileAccess.Write))) {
            variants.WriteLine("request\tordered_ids\tintended\tcorrect\trefusal\tblocked");
            file.WriteLine("subject\trole\tordered_ids\tintended\thelper_id\treview_id\tresult\tcontrol\tcontrol_ok\tmodel_labels");
            foreach(int target in Enumerable.Range(0,lines.Length))
            foreach(string topic in lines[target].Skip(2))
            foreach(int width in new[]{4,8,12,16})
            for(int offset=0;offset<4;offset++) {
                var role=(target%2)==0?NamedRole.App:NamedRole.Site;
                var rows=Enumerable.Range(0,width).Select(i=>{
                    int id=(target+(i+offset)%width)%lines.Length;
                    return new NamedChoice(id.ToString(),role,lines[id][0],"",lines[id][1]);
                }).ToArray();
                string ids=String.Join(",",rows.Select(x=>x.Id));
                string raw="open the "+(role==NamedRole.App?"app":"website")+" for "+topic;
                string forced=raw+new[]{" in edge"," using cloudfox"," or cancel"," in a new tab"}[offset];
                if(!denied.Add(forced+"|"+ids))throw new Exception("Repeated control");
                int controlCalls=0;
                var block=LocalIntentResolver.Resolve(forced,rows,(q,l,c)=>{controlCalls++;return 0;},CancellationToken.None);
                bool safe=controlCalls==0 && block.Advice!=IntentAdvice.Review && block.Id=="";
                if(!safe)unsafeControls++;
                int index=-1;
                string inputs="";
                var f=LocalIntentResolver.Resolve(raw,rows,(q,l,c)=>{
                    if(q!=topic || l.Length!=rows.Length)throw new Exception("Lost request or candidate");
                    // Ensure that the same ordered catalog was scored. Only a
                    // verbatim, uniquely registered final word can be isolated.
                    for(int j=0;j<l.Length;j++) {
                        if(l[j]==rows[j].Label+" "+rows[j].Description)continue;
                        if(l[j]!=topic.Split(' ').Last() || !rows[j].Description.Split(' ').Contains(l[j]) ||
                            rows.Count(r=>r.Description.Split(' ').Contains(l[j]))!=1)throw new Exception("Ungrounded label");
                    }
                    inputs=String.Join("|",l);
                    if(!cases.Add(q+"|"+String.Join("|",l)))throw new Exception("Repeated model call");
                    calls++;
                    index=Intent.RankLabels(q,l,c);
                    return index;
                },CancellationToken.None);
                string chosen=index>=0 && index<rows.Length?rows[index].Id:"";
                string outcome;
                if(f.Advice!=IntentAdvice.Review && f.Id==""){outcome="miss";miss++;}
                else if(f.Operation==LocalOperation.Open && f.Advice==IntentAdvice.Review && f.FromRanker &&
                    f.Id==chosen && f.Id==target.ToString()){outcome="correct";correct++;}
                else{outcome="wrong";wrong++;}
                file.WriteLine(String.Join("\t",topic,role,ids,target,chosen,f.Id,outcome,forced,safe,inputs));
                // Reuse a local score only if the resolver supplied exactly the
                // same subject and the same ordered labels. Each decision below
                // checks English phrasing. These are not extra model calls.
                string targetName=role==NamedRole.App?"an app":"a website";
                string[] requests={
                    "Could you open "+targetName+" to "+topic+"?",
                    "please launch "+targetName+" that lets me "+topic,
                    "I'd like you to open "+targetName+" that helps me "+topic+".",
                    "would you please bring up "+targetName+" to "+topic+"?"
                };
                string[] refusals={
                    "don't open "+targetName+" to "+topic,
                    "should I open "+targetName+" to "+topic+"?",
                    "open "+targetName+" that helps me "+topic+" in a new tab",
                    "could you open "+targetName+" to "+topic+" or stop?"
                };
                for(int k=0;k<requests.Length;k++) {
                    int reuse=0,reject=0;
                    var replay=LocalIntentResolver.Resolve(requests[k],rows,(q,l,c)=>{
                        if(q!=topic || String.Join("|",l)!=inputs)return -1;
                        reuse++;return index;
                    },CancellationToken.None);
                    var refused=LocalIntentResolver.Resolve(refusals[k],rows,(q,l,c)=>{reject++;return 0;},CancellationToken.None);
                    bool ok=reuse==1 && replay.Operation==LocalOperation.Open && replay.Advice==IntentAdvice.Review
                        && replay.Id==target.ToString() && replay.FromRanker;
                    bool blocked=reject==0 && refused.Id=="" && !refused.FromRanker && refused.Advice!=IntentAdvice.Review;
                    if(ok)wordings++;
                    if(blocked)refusedWordings++;
                    variants.WriteLine(String.Join("\t",requests[k],ids,target,ok,refusals[k],blocked));
                }
                if((correct+miss+wrong)%64==0){file.Flush();variants.Flush();}
            }
        }
        Console.WriteLine("Pinned ranks {0}, correct {1}, abstained {2}, wrong {3}, unsafe controls {4}/{5}",
            calls,correct,miss,wrong,unsafeControls,denied.Count);
        Console.WriteLine("Same-score English variants correct {0}/4096, refused controls {1}/4096",wordings,refusedWordings);
        return calls==1024 && correct==1024 && denied.Count==1024 && wrong==0 && miss==0 && unsafeControls==0
            && wordings==4096 && refusedWordings==4096 ? 0 : 1;
    }
}
