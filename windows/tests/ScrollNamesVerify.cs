// The second pane has focus. Neither that focus nor a composer alias may
// substitute for the requested pane on this isolated local page.
#if SCROLL_TARGETS
using Batto;
using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

sealed partial class Private {
    int[] ReadNamedPositions() {
        if(!Active)throw new Exception("Private name fixture lost");
        var u=Page.Client;
        var node=u.ElementFromHandle(Hwnd).FindFirst(NativeUI.TreeScope.TreeScope_Descendants,
            u.CreatePropertyCondition(30011,"measurements"));
        string value=node==null?"":node.CurrentName??"";
        if(!Regex.IsMatch(value,@"\APanes (?:\d+/){15}\d+\z"))return null;
        return value.Substring(6).Split('/').Select(x=>Int32.Parse(x)).ToArray();
    }

    async Task CheckPaneTargets(Example[] examples) {
        int[] before=null;
        int[] starts={0,3,6,9,12};
        for(int n=0;n<30;n++) {
            var b=await Task.Run(()=>ReadNamedPositions());
            if(before!=null && b!=null && b.SequenceEqual(before) && b[15]==0 &&
                starts.All(i=>b[i+1]>0 && b[i]==3*b[i+1] && b[i+2]>=6*b[i+1]))break;
            if(n==29)throw new Exception("Five panes did not settle");
            before=b;
            await Task.Delay(120);
        }

        int failed=0;
        string[] inputs={"scroll up in reports","scroll down in reply","scroll down in support",
            "scroll up in archived","scroll up in message","scroll down in archived reports"};
        // Exact Reports, absent Reply, duplicate Support, partial name,
        // actual Message and exact Archived Reports, in that order.
        int[] indices={6,-1,-1,-1,3,0};
        int[] directions={-1,0,0,0,-1,1};
        for(int turn=0;turn<inputs.Length;turn++) {
            string report;
            bool moved;
            if(turn==0) {
                var spoken=examples.Single(x=>x.Id=="P42");
                if(spoken.Command!=inputs[turn])throw new Exception("Unexpected P42 label");
                voice.Trace.Clear();voice.Trace.Start();
                next=spoken.Bytes;held=true;mic=null;press.Restart();
                voice.Start(Prefs.Keys[2].Code,false);
                await Until(()=>mic!=null && mic.Done,"capture");
                if(!voice.Active || !mic.Live || mic.Supplied!=spoken.Bytes.Length || voice.PendingForTest)
                    throw new Exception("Incomplete recording");
                held=false;
                await Until(()=>!voice.Active || voice.PendingForTest,"named outcome");
                if(voice.PendingForTest || mic.Live)throw new Exception("Unexpected P42 review or live capture");
                moved=Label().StartsWith("Scrolled",StringComparison.Ordinal);
                report=voice.Trace.Snapshot();
            } else {
                using(var target=new Target(this)) {
                    var trace=new CommandTrace();
                    trace.Start();
                    target.TraceAttempt=trace.Begin(CommandTrace.Input.Typed);
                    if(!await Task.Run(()=>target.Pin()))throw new Exception("Named fixture unbound");
                    moved=await Task.Run(()=>target.MovePane(inputs[turn],null));
                    trace.End(target.TraceAttempt,CommandTrace.Code.Finished);
                    report=trace.Snapshot();
                }
            }
            await Task.Delay(420);
            var after=await Task.Run(()=>ReadNamedPositions());
            if(after==null || after[15]!=0 || starts.Any(i=>before[i+1]!=after[i+1] || before[i+2]!=after[i+2]))
                throw new Exception("Changed fixture geometry");
            bool accurate=moved==(indices[turn]>=0) && starts.All(i=>i!=indices[turn] ? after[i]==before[i] :
                Math.Abs(after[i]-before[i]-directions[turn]*before[i+1])<=1);
            Console.WriteLine("Named {0} from={1} to={2} verified={3} correct={4}",inputs[turn],
                String.Join("/",before),String.Join("/",after),moved,accurate);
            Console.WriteLine(report.Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries).Last());
            CheckTrace(report,moved);
            if(!accurate)failed++;
            before=after;
        }
        Console.WriteLine("Named pane checks 6, failed {0}",failed);
        if(failed!=0)throw new Exception("Incorrect named scroll outcome");
    }
}
#endif
