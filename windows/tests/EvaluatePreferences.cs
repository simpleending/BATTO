using Batto;
using System;
using System.Linq;

internal static partial class FunctionEvaluations {
    static void Preferences() {
        var catalog=GestureCatalog();
        foreach(int sign in Directions)
        foreach(string style in new[]{"scroll D","scroll D.","Please scroll D!","Can you scroll D?","Could you please scroll D?","scroll D a little","scroll D a page","page D"})
        foreach(string app in new[]{"cedar","harbor","birch","prism","garden","maple","fjord","wave"})
        foreach(byte option in new byte[]{0,1,2})
        foreach(string profile in new[]{"","*|scroll|size|small","*|scroll|size|normal","cedar|scroll|size|small","*|scroll|size|small\nharbor|scroll|size|page"}) {
            string direction=sign==1?"down":"up",phrase=style.Replace("D",direction);
            bool small=phrase.Contains("little"),page=phrase.Contains("page");
            int request=profile=="" || (profile.StartsWith("cedar") && app!="cedar") ? option :
                (profile.EndsWith("normal") || (profile.EndsWith("page") && app=="harbor")) ? 0 : 1;
            bool half=!page && !small && request==2;
            string guide=half || page?"scroll "+direction+(half?" half a page":" one page"):"";
            int size=small || (!page && request==1)?1:2;
            var item=catalog.Exact(phrase);
            Check("Voice.ApplyScrollSize",Key(phrase,app,option,profile),Key(Kind.Scroll,sign*size,guide),
                ()=>Output(Voice.ApplyScrollSize(item,phrase,app,profile,option)));
        }
        foreach(string adjective in new[]{"Amber","Blue","Rose","Silver","Indigo","Bronze","Red","Peach","Cream","Grey","White","Pink","Green","Lime","Black","Yellow"})
        foreach(string noun in new[]{"Hill","Lake","Forest","Desk","River","Studio","Harbor","Gate","Cloud","Oak","Meadow","Place","Park","Lane","Journal","Fox"}) {
            string label=adjective+" "+noun;
            string profile="cedar|word|Orchid|"+label;
            foreach(string defect in new[]{"","\n"+profile,"|extra","\tX","\nother|scroll|size|several"})
                Check("Personal.Valid",Key(profile+defect),defect=="",()=>Personal.Valid(profile+defect));
            foreach(string app in new[]{"cedar","other"})
            foreach(string text in new[]{"Orchid","My orchid!","Orchidarium","orchids","Hello, ORCHID."}) {
                string want=app!="cedar"?text:text=="Orchid"?label:text=="My orchid!"?"My "+label+"!":text=="Hello, ORCHID."?"Hello, "+label+".":text;
                Check("Personal.Words",Key(profile,app,text),want,()=>Personal.Words(profile,app,text));
            }
            foreach(string pre in new[]{"make that ","make   that ","Make  that  ","MAKE THAT ","make\tthat "}) {
                string correction=pre+label;
                Check("Personal.Revise",Key("Meet near home.",correction),"Meet near "+label+".",()=>Personal.Revise("Meet near home.",correction));
            }
            foreach(string tail in new[]{" comma"," period"," question mark"," exclamation mark"," Monday actually Friday"}) {
                string suffix=tail==" comma"?",":tail==" period"?".":tail==" question mark"?"?":tail==" exclamation mark"?"!":" Friday";
                Check("Personal.Draft",Key(label+tail),label+suffix,()=>Personal.Draft(label+tail));
            }
            foreach(string template in new[]{"https://example.org/?q={q}","https://example.org/path/{q}","http://example.org/?q={q}","https://{q}.example.org/","https://example.org/no-query"}) {
                bool valid=template.EndsWith("{q}") && template.StartsWith("https://example.org/");
                Check("Personal.Quick",Key(template,label),valid?template.Replace("{q}",adjective+"%20"+noun):"",()=>{
                    var action=Personal.Quick(template,label);return action==null?"":action.Path;
                });
            }
        }
        for(int a=0;a<=32;a++)
        for(int b=1;b<=17;b++) {
            string before=a+" + "+b+" * 3",grouped="("+a+" + "+b+") * 3",bad=before+" / 0";
            Check("Arithmetic.Evaluate",Key(before),(a+b*3).ToString(),()=>Arithmetic.Evaluate(before));
            Check("Arithmetic.Evaluate",Key(grouped),((a+b)*3).ToString(),()=>Arithmetic.Evaluate(grouped));
            Check("Arithmetic.Evaluate",Key(bad),(string)null,()=>Arithmetic.Evaluate(bad));
        }
    }
}
