// A disposable page owns all measurements. Even the decoy has a usable
// scroll range and initial focus. No other browser or profile is inspected.
#if SCROLL_TARGETS
using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Batto;

sealed partial class Private {
    int[] PaneOffsets() {
        if(!Active)throw new Exception("Private target changed");
        var u=Page.Client;
        var node=u.ElementFromHandle(Hwnd).FindFirst(NativeUI.TreeScope.TreeScope_Descendants,
            u.CreatePropertyCondition(30011,"measurements"));
        string value=node==null?"":node.CurrentName??"";
        if(!Regex.IsMatch(value,@"\APanes (?:\d+/){9}\d+\z"))return null;
        return value.Substring(6).Split('/').Select(x=>Int32.Parse(x)).ToArray();
    }
    async Task CheckPaneTargets(Example[] examples) {
        int[] before=null;
        for(int attempt=0;attempt<30;attempt++) {
            var fresh=await Task.Run(()=>PaneOffsets());
            if(fresh!=null && before!=null && fresh.SequenceEqual(before) && fresh[9]==0 &&
               new[]{0,3,6}.All(i=>fresh[i+1]>0 && fresh[i]==3*fresh[i+1] && fresh[i+2]>=6*fresh[i+1]))break;
            before=fresh;
            if(attempt==29)throw new Exception("Three private panes did not settle");
            await Task.Delay(120);
        }
        int misses=0,wrong=0;
        foreach(string id in new[]{"P42","P39"}) {
            var example=examples.Single(e=>e.Id==id);
            int index=id=="P42"?6:0;
            int sign=id=="P42"?-1:1;
            if(example.Command!=(id=="P42"?"scroll up in reports":"scroll down in desktop"))
                throw new Exception("Unexpected spoken target");
            voice.Trace.Clear();voice.Trace.Start();
            next=example.Bytes;held=true;mic=null;press.Restart();
            voice.Start(Prefs.Keys[2].Code,false);
            await Until(()=>mic!=null && mic.Done,"capture");
            if(!voice.Active || !mic.Live || mic.Supplied!=example.Bytes.Length || voice.PendingForTest)
                throw new Exception("Early decision or incomplete capture");
            held=false;
            await Until(()=>!voice.Active || voice.PendingForTest,"named outcome");
            bool review=voice.PendingForTest;
            if(review) {
                string proposal=Label();
                var unaltered=await Task.Run(()=>PaneOffsets());
                Console.WriteLine("{0} proposal={1}",id,proposal);
                if(!String.Equals(proposal,example.Command+"?",StringComparison.OrdinalIgnoreCase) ||
                   unaltered==null || !unaltered.SequenceEqual(before))throw new Exception("Wrong proposal or movement before consent");
                CheckTrace(voice.Trace.Snapshot(),false);
                voice.Confirm();
                await Until(()=>!voice.Active,"target approval");
            }
            await Task.Delay(420);
            var after=await Task.Run(()=>PaneOffsets());
            string trace=voice.Trace.Snapshot();
            string message=Label();
            if(after==null || after[9]!=0 || mic.Live ||
                new[]{1,2,4,5,7,8}.Any(i=>before[i]!=after[i]))throw new Exception("Fixture geometry changed");
            bool moved=!before.SequenceEqual(after);
            bool accurate=new[]{0,3,6}.All(i=>Math.Abs(after[i]-before[i]-(i==index?sign*before[i+1]:0))<=(i==index?1:0));
            Console.WriteLine("{0} from={1} to={2} review={3} accurate={4} status={5}",id,
                String.Join("/",before),String.Join("/",after),review,accurate,message);
            Console.WriteLine("{0} {1}",id,trace.Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries).Last());
            if(moved && !accurate)wrong++;
            if(!moved)misses++;
            if(message.StartsWith("Scrolled",StringComparison.Ordinal)!=moved)throw new Exception("Different movement and status");
            CheckTrace(trace,moved);
            before=after;
        }
        Console.WriteLine("Named controls misses={0} wrong={1}",misses,wrong);
        if(wrong!=0 || misses!=0)throw new Exception("Named scroll outcomes incomplete");
    }
}
#endif
