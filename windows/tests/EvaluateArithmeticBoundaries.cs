using Batto;
using System;
using System.Globalization;
using System.Reflection;

internal static partial class FunctionEvaluations {
    // Check the unconsumed suffix as well as the numeric value. A correct
    // subtotal is insufficient if the parser silently eats the next operator.
    static void ArithmeticBoundaries() {
        var ctor=typeof(Arithmetic).GetConstructor(BindingFlags.NonPublic|BindingFlags.Instance,
            null,new[]{typeof(string)},null);
        var cursor=typeof(Arithmetic).GetField("pos",BindingFlags.NonPublic|BindingFlags.Instance);
        Func<string,Arithmetic> create=text=>(Arithmetic)ctor.Invoke(new object[]{text});
        var take=BindDecision<Func<Arithmetic,char,bool>>(typeof(Arithmetic),"Take");
        var factor=BindDecision<Func<Arithmetic,decimal>>(typeof(Arithmetic),"Factor");
        var product=BindDecision<Func<Arithmetic,decimal>>(typeof(Arithmetic),"Product");
        var sum=BindDecision<Func<Arithmetic,decimal>>(typeof(Arithmetic),"Sum");
        Action<string,Func<Arithmetic,decimal>,string,decimal,string> prefix=(name,parse,text,answer,tail)=>{
            Check("Arithmetic."+name,Key(text+tail),Key(answer.ToString("G29",CultureInfo.InvariantCulture),text.Length),()=>{
                var instance=create(text+tail);
                return Key(parse(instance).ToString("G29",CultureInfo.InvariantCulture),cursor.GetValue(instance));
            });
        };
        for(int n=0;n<256;n++){
            string x=n.ToString(CultureInfo.InvariantCulture),pad=new string(' ',n%5);
            int b=1+n%7;
            string brace="("+x+" + "+b+")";
            char symbol="+-*/%()0123456789."[n%18];
            foreach(string arg in new[]{pad+symbol+x,pad+"X"+x,pad+"\t"+x,new string(' ',n),pad+" "+symbol+x,pad+"    #"+x}) {
                int spaces=arg.Length-arg.TrimStart(' ').Length;
                bool match=spaces<arg.Length && arg[spaces]==symbol;
                Check("Arithmetic.Take",Key(arg,symbol),Key(match,spaces+(match?1:0)),()=>{
                    var instance=create(arg);
                    return Key(take(instance,symbol),cursor.GetValue(instance));
                });
            }
            const string op="*5 + 3)",plus="+ 4)",end=") - 7";
            prefix("Factor",factor,pad+x+" ",n,op);
            prefix("Factor",factor,"-  "+x+".25  ",-n-.25m,op);
            prefix("Factor",factor,pad+brace+"%",(n+b)/100m,op);
            prefix("Factor",factor," -("+x+" - "+b+" * 2) ",2*b-n,op);
            prefix("Factor",factor,"-- "+x+".125%",(n+.125m)/100m,op);
            prefix("Factor",factor,"("+x+"% / 4)%",n/40000m,op);
            prefix("Product",product,x+" * "+b+" * -3 ",-3*n*b,plus);
            prefix("Product",product,pad+x+" / 2 / 5 ",n/10m,plus);
            prefix("Product",product,"- "+x+" / 4 * "+b,-n*b/4m,plus);
            prefix("Product",product,brace+" * 50% ",(n+b)/2m,plus);
            prefix("Product",product,"("+x+" - "+b+")/-2 ",(b-n)/2m,plus);
            prefix("Product",product,x+".125 * 4 / .5 ",(n+.125m)*8,plus);
            prefix("Sum",sum,x+" - "+b+" - 1 ",n-b-1,end);
            prefix("Sum",sum,pad+x+" + "+b+"*3 ",n+3*b,end);
            prefix("Sum",sum,"-("+x+" + 1)/2 + "+b,b-(n+1)/2m,end);
            prefix("Sum",sum,x+".25 + "+b+"% * 3 - .25",n+b*.03m,end);
            prefix("Sum",sum,x+" - -"+b+" + 1",n+b+1,end);
            prefix("Sum",sum,brace+" * 2 - ("+x+" - 1) ",n+2*b+1,end);
        }
    }
}
