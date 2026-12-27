// These controls are confined to a local page in a disposable browser.
// Its independent measurements include both the outer page and the list.
#if SCROLL_LIST_GUARD
using Batto;
using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NativeUI;

sealed partial class Private {
    string InnerList() {
        if(!Active)throw new Exception("Lost the private list");
        var u=Page.Client;
        var status=u.ElementFromHandle(Hwnd).FindFirst(TreeScope.TreeScope_Descendants,
            u.CreatePropertyCondition(30011,"guard"));
        string value=status==null?"":status.CurrentName??"";
        if(!Regex.IsMatch(value,@"\A(?:nested 0/232/5616|(?:links|focusable) 0/5616/5616)\z"))
            throw new Exception("Unexpected inner list geometry");
        return value;
    }

    async Task ScrollDocument() {
        int[] first=await StableLayout(0,3);
        var initial=await Task.Run(()=>InnerList());
        using(var target=new Target(this)) {
            var trace=new CommandTrace();
            trace.Start();
            target.TraceAttempt=trace.Begin(CommandTrace.Input.Typed);
            bool moved=await Task.Run(()=>{
                if(!target.Pin())throw new Exception("Could not pin the private list");
                var page=Page.Read(this,false);
                if(page==null)throw new Exception("Missing fixture document");
                return target.ScrollWithFocus(2,null,()=>page.Document);
            });
            trace.End(target.TraceAttempt,CommandTrace.Code.Finished);
            string report=trace.Snapshot();
            await Task.Delay(450);
            var after=await Task.Run(()=>Layout());
            var inner=await Task.Run(()=>InnerList());
            Console.WriteLine("Guard {0} -> {1} outer {2} -> {3} verified={4}",initial,inner,
                String.Join("/",first),String.Join("/",after),moved);
            Console.WriteLine(report.Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries).Last());
            if(moved || !first.SequenceEqual(after) || initial!=inner ||
                !report.Contains("dispatch=0 observed") || report.Contains("ms EffectVerified") ||
                !report.Contains("ms PaneSelected") || !report.Contains("ms NoScrollablePane") ||
                report.Contains("intermediate stages truncated"))
                throw new Exception("List guard did not reject an unverified document anchor");
        }
    }
}
#endif
