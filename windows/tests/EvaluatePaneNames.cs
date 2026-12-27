using Batto;
using NativeUI;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void PaneNames() {
        var names=from team in new[]{"amber","alpine","blue","copper","green","indigo","red","slate","silver","west"}
                  from unit in new[]{"records","projects","tickets","reports","queue","drafts","notes","journal","orders","updates"}
                  select team+" "+unit;
        foreach(string label in names.Concat(new[]{"reports","message","reply","support","desktop","discount","sidebar"})) {
            string formatted="  "+label.ToUpperInvariant().Replace(" ","   ")+"  ";
            foreach(string[] layout in new[]{
                new[]{label},new[]{formatted},new[]{"archived "+label},new[]{label+" archived"},
                new[]{label+"s"},new[]{"archived "+label,formatted},new[]{formatted,label+" archived"},
                new[]{label,formatted},new[]{"archive",formatted,label},new[]{"archive",label,"archive"},
                new[]{"private",label},new[]{"private","archived "+label},new[]{"private"},new[]{"",label}}) {
                int match=Array.IndexOf(layout,label),other=Array.IndexOf(layout,formatted);
                int expected=match>=0 && other>=0 ? -1 : Math.Max(match,other);
                CheckPaneLayout(label,layout,expected);
            }
        }
        // Composer aliases are deliberately supported for fields only.
        foreach(string alias in new[]{"message","message composer","write a message","type a message"}) {
            CheckPaneLayout("reply",new[]{alias},-1);
            CheckPaneLayout("reply",new[]{alias,"Reply"},1);
        }
    }

    static void CheckPaneLayout(string label,string[] labels,int expected) {
        var nodes=labels.Select(value=>Provider.Stub<IUIAutomationElement>(call=>{
            if(call.MethodName=="get_CurrentIsPassword")return value=="private"?1:0;
            if(call.MethodName=="get_CurrentName" && value!="private")return value;
            throw new InvalidOperationException("Unexpected pane property "+call.MethodName);
        })).ToArray();
        var list=Provider.Stub<IUIAutomationElementArray>(call=>{
            if(call.MethodName=="get_Length")return nodes.Length;
            if(call.MethodName=="GetElement")return nodes[(int)call.Args[0]];
            throw new InvalidOperationException(call.MethodName);
        });
        Check("Page.UniqueScrollPane",Key(label,String.Join("/",labels)),true,()=>{
            var selected=Page.UniqueScrollPane(list,label);
            return expected<0 ? selected==null : Object.ReferenceEquals(selected,nodes[expected]);
        });
    }
}
