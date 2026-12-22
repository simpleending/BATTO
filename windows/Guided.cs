using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Batto {
    // A target description contains no executable text. Keep "show" distinct from activation.
    sealed class Guided {
        internal static readonly string[] Words=Read();
        static string[] Read() {
            using(var r=new StreamReader(typeof(Guided).Assembly.GetManifestResourceStream("Guided")))
                return r.ReadToEnd().Split('\n');
        }
        static readonly string[] Numbers={"one","two","three","four","five","six","seven","eight","nine"};
        static readonly string[] Positions={"first","second","third","fourth","fifth","sixth","seventh","eighth","ninth"};
        internal static int Number(string s) {
            if(s.Length==1 && s[0]>='1' && s[0]<='9')return s[0]-'0';
            return Math.Max(Array.IndexOf(Numbers,s),Array.IndexOf(Positions,s))+1;
        }
        internal string Verb="",Label="",Scope="",Text="",Browser="";
        internal int Index,Role;
        internal bool Reference,ExactLocal;
        internal bool Preview {get{return Verb=="show" || Verb=="grid" || Verb=="help" || Verb=="find" || Verb=="practice" || Verb=="timing";}}
        internal static Guided Parse(string value) {
            if(String.IsNullOrWhiteSpace(value) || value.Length>180)return null;
            string q=Catalog.Clean(value).TrimEnd('?','!','.');
            if(Catalog.WebRequest(q) && Catalog.Address(value)!=null)return null;
            if(q.StartsWith("show me ")) q="show "+q.Substring(8);
            else q=Catalog.CommandText(q);
            var a=new Guided{Text=q};
            switch(q) {
                case "what can i say":case "what can i say here":case "help here":a.Verb="help";return a;
                case "practice commands":a.Verb="practice";return a;
                case "show timings":a.Verb="timing";return a;
                case "show numbers":case "show all numbers":a.Verb="show";return a;
                case "clear numbers":case "hide numbers":case "hide grid":a.Verb="clear";return a;
                case "what does this do":case "what is that":a.Verb="describe";a.Reference=true;return a;
                case "circle it":case "mark that":a.Verb="mark";a.Reference=true;return a;
                case "more numbers":a.Verb="more";return a;
                case "show grid":a.Verb="grid";return a;
                case "read this area":a.Verb="read";return a;
                case "point there":a.Verb="point";return a;
                case "next heading":a.Verb="find";a.Role=50020;return a;
                case "next match":case "previous match":a.Verb="match";return a;
                case "next tab":case "previous tab":a.Verb="switch";a.Role=50019;return a;
                case "go back":case "go forward":case "zoom in":case "zoom out":case "reset zoom":a.Verb="browser";return a;
                case "again":case "repeat that":a.Verb="again";return a;
                case "only this app":case "all apps again":a.Verb="lock";return a;
                case "voice preferences":a.Verb="preferences";return a;
                case "find on page":a.Verb="help";return a;
            }
            if(Regex.IsMatch(q,@"\Ascroll (?:to (?:the )?(?:top|bottom)|back|(?:up|down) half (?:a |the )?page|(?:(?:up|down) (?:in )?)?(?:the )?[a-z ]{2,34} (?:up|down)|(?:up|down) in (?:the )?[a-z ]{2,34})\z") &&
                !Regex.IsMatch(q,@"\b(and|then|or|not|don't|except|little|bit|more)\b")) {
                a.Verb="pane";return a;
            }
            if(q.EndsWith(" in a new tab"))q=q.Substring(0,q.Length-" in a new tab".Length);
            var unscoped=q;
            if(Regex.IsMatch(q,@"\btab\b")) {
                q=Catalog.TabScope(q,out a.Browser);
                q=Regex.Replace(q,@"\A(?:take me to|switch over to|jump over to) ","switch to ");
                q=Regex.Replace(q,@"\A(?:go|move|switch) (?:a |one )?tab (?:to the )?(left|right)\z","$1 tab");
                q=Regex.Replace(q,@"\Ago back (?:a|one) tab\z","previous tab");
                q=Regex.Replace(q,@"\Ago forward (?:a|one) tab\z","next tab");
            }
            var m=Regex.Match(q,@"\A(?:(?:go|switch|move|jump) to |select |open )?(?:(?:the|my) )?(?:tab (?:number )?(?<n>\w+)|(?<n>\w+) tab)\z");
            if(m.Success) {
                string n=m.Groups["n"].Value;
                a.Index=Number(n);
                if(n=="next" || n=="right")a.Text="next tab";
                else if(n=="previous" || n=="left" || n=="prior")a.Text="previous tab";
                else if(n=="last")a.Text="last tab";
                else if(a.Index==0 && !Regex.IsMatch(n,@"^[1-9]\d?$"))a.Text="";
                else if(a.Index==0)a.Index=Int32.Parse(n);
                if(a.Text!=""){a.Verb="switch";a.Role=50019;return a;}
                a.Text=q;
            }
            m=Regex.Match(q,@"\A(?:switch to |go to |jump to |select |open )(?:(?:the|my) )?(.+?) tab\z|\A(?:switch to tab|go to tab|find tab) (.+)\z");
            if(m.Success) {
                a.Label=m.Groups[1].Value+m.Groups[2].Value;
                if(Regex.IsMatch(a.Label,@"\b(and|or|then|not|never|don't|close|new)\b") || !Hit.Safe(a.Label))return null;
                a.Verb="switch";a.Role=50019;return a;
            }
            q=unscoped;
            a.Browser="";
            m=Regex.Match(q,@"\Afind (.+?) on (?:this |the )?page\z|\Afind on page (.+)\z");
            if(m.Success) {a.Verb="find";a.Label=m.Groups[1].Value+m.Groups[2].Value;return a;}
            q=Regex.Replace(q,@"^(?:no|actually)[, ]+","");
            m=Regex.Match(q,@"^(?:(show|where is|where are|find|focus|highlight|open|number|grid|monitor|go to) )?(?:the )?(.+?)(?: (?:under|inside|in|by|within) (?:the )?(.+?))?(?: in a new tab)?$");
            if(!m.Success)return null;
            string verb=m.Groups[1].Value, noun=m.Groups[2].Value;
            a.Scope=m.Groups[3].Value;
            if(a.Scope=="a new tab") a.Scope="";
            a.Verb=verb=="focus" || verb=="open" || verb=="grid" || verb=="monitor" ? verb : "show";
            var parts=noun.Split(new[]{' '},2);
            a.Index=Number(parts[0]);
            bool ordinal=Positions.Contains(parts[0]);
            if(a.Index>0)noun=parts.Length>1 ? parts[1] : "";
            if(verb=="open" && a.Index==0 && noun!="it" && noun!="that one" && !noun.StartsWith("link ") &&
                !noun.StartsWith("issue ") && !noun.EndsWith(" link"))return null;
            if(verb=="" && a.Index==0 && noun!="one" && noun!="that one" && noun!="it")return null;
            if((verb=="monitor" || verb=="grid" || verb=="number") && (a.Index==0 || noun!=""))return null;
            if(noun=="" || noun=="it" || noun=="one" || noun=="that one") { a.Reference=true;return a; }
            if(!ordinal && a.Index>0)return null;
            if(Regex.IsMatch(noun,@"\b(and|or|then|not|never|don't)\b"))return null;
            switch(noun) {
                case "fields":case "input":case "inputs":case "field":a.Role=50004;break;
                case "tabs":case "tab":a.Role=50019;break;
                case "links":case "link":case "results":case "result":a.Role=50005;break;
                case "buttons":case "button":a.Role=50000;break;
                case "heading":case "headings":a.Role=50020;break;
                case "reply":case "reply field":case "reply box":case "reply boxes":case "composer":a.Role=50004;a.Label="reply";break;
                case "search":case "search box":a.Role=50004;a.Label="search";break;
                default:
                    a.Label=Regex.Replace(noun,@"^link | (?:link|button|field)$","");
                    if(noun.StartsWith("link ") || noun.EndsWith(" link"))a.Role=50005;
                    if(noun.EndsWith(" button"))a.Role=50000;
                    if(noun.EndsWith(" field"))a.Role=50004;
                    if(noun=="issue" || noun=="pull request") {a.Role=50005;a.Label="";if(a.Scope=="")a.Scope=noun;}
                    break;
            }
            return a;
        }
    }
}
