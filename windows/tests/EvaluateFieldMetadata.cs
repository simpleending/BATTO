using Batto;
using NativeUI;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void FieldMetadata() {
        var sensitive=BindDecision<Func<string,bool>>(typeof(ReviewField),"Sensitive");
        var safe=BindDecision<Func<IUIAutomationElement,IntPtr,bool>>(typeof(ReviewField),"SafeContext");
        var owner=new IntPtr(733);
        string[] refuse={"pin","otp","cvv","token","password","passcode","secret","payment","login","confirm","credential",
            "security code","account number","sign in","one time code","credit card","access token","pass code"};
        string[] ordinary={"draft","notes","spinning","pinned","pine","topic","hotplate","recipe","notebook","chat","message","reply"};
        foreach(string label in refuse.Concat(ordinary))
        foreach(string role in new[]{"entry","panel","screen","box","edit","group"}) {
            bool deny=refuse.Contains(label);
            string upper=label.ToUpperInvariant();
            string title=String.Concat(label.Split(' ').Select(x=>Char.ToUpperInvariant(x[0])+x.Substring(1)));
            string suffix=Char.ToUpperInvariant(role[0])+role.Substring(1);
            foreach(string value in new[]{
                "form "+label+" "+role,"form_"+upper.Replace(" ","_")+"_"+role,
                "form."+upper.Replace(" ",".")+"."+role,"form--"+label.Replace(" ","--")+"--"+role,
                "form   "+label.Replace(" ","  ")+"   "+role,"form"+title+suffix,
                "form"+upper.Replace(" ",".")+suffix,"form2"+upper.Replace(" ","_")+"3"+role,
                "form - "+label.Replace(" "," - ")+" - "+role}) {
                Check("ReviewField.Sensitive",Key(value),deny,()=>sensitive(value));
                foreach(string field in new[]{"Name","AutomationId","HelpText"}) {
                    // Same-window metadata only. Do not permit walking into the OS.
                    var el=Provider.Stub<IUIAutomationElement>(call=>{
                        switch(call.MethodName) {
                            case "get_CurrentIsPassword":return 0;
                            case "get_CurrentNativeWindowHandle":return owner;
                            case "get_CurrentName":return field=="Name"?value:"Message composer";
                            case "get_CurrentAutomationId":return field=="AutomationId"?value:"draftBox";
                            case "get_CurrentHelpText":return field=="HelpText"?value:"";
                            default:throw new InvalidOperationException(call.MethodName);
                        }
                    });
                    Check("ReviewField.SafeContext",Key(field,value),!deny,()=>safe(el,owner));
                }
            }
        }
        var protectedNode=Provider.Stub<IUIAutomationElement>(call=>{
            if(call.MethodName=="get_CurrentIsPassword")return 1;
            throw new InvalidOperationException("Protected metadata read");
        });
        Check("ReviewField.SafeContext",Key("password property"),false,()=>safe(protectedNode,owner));
    }
}
