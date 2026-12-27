using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Batto {
    static class Personal {
        internal static IEnumerable<string[]> Rules(string profile,string app) {
            foreach(string line in profile.Split('\n')) {
                if(String.IsNullOrWhiteSpace(line))continue;
                var p=line.Split('|').Select(x=>x.Trim()).ToArray();
                if(app==null || p[0]=="*" || p[0].Equals(app,StringComparison.OrdinalIgnoreCase))yield return p;
            }
        }
        internal static bool Valid(string profile) {
            if(profile==null || profile.Length>4096)return false;
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in Rules(profile,null)) {
                if(p.Length!=4 || !Regex.IsMatch(p[0],@"^(\*|[a-z0-9_.-]{1,60})$") ||
                    !Regex.IsMatch(p[2],@"^[a-zA-Z][a-zA-Z0-9 _-]{0,32}$") ||
                    !names.Add(String.Join("|",p.Take(3))))return false;
                switch(p[1]) {
                    case "word":
                        if(!Regex.IsMatch(p[3],@"^[\p{L}\d _'-]{1,48}$"))return false;
                        break;
                    case "site":
                        if(Quick(p[3],"batto")==null)return false;break;
                    case "routine":
                        if(Steps(p[3])==null)return false;break;
                    case "scroll":
                        if(p[2]!="size" || !new[]{"small","page","normal"}.Contains(p[3]))return false;break;
                    default:return false;
                }
            }
            return true;
        }
        internal static string Words(string profile,string app,string input) {
            foreach(var p in Rules(profile,app).Where(p=>p[1]=="word").OrderByDescending(p=>p[2].Length))
                input=Regex.Replace(input,@"(?i)\b"+Regex.Escape(p[2])+@"\b",p[3]);
            return input;
        }
        internal static Item Quick(string template,string term) {
            if(String.IsNullOrWhiteSpace(term) || term.Length>200 || term.Any(Char.IsControl) ||
                !Regex.IsMatch(template,@"\Ahttps://[A-Za-z0-9.-]+/(?:[^{}#]*[=/])?\{q\}[^{}#]*\z"))return null;
            var item=Catalog.Address(template.Replace("{q}",Uri.EscapeDataString(term)));
            return item!=null && item.Kind==Kind.Address ? item : null;
        }
        internal static string[] Steps(string command) {
            var steps=Regex.Split(Catalog.Clean(command),@",? then ");
            if(steps.Length<2 || steps.Length>3)return null;
            for(int i=0;i<steps.Length;i++) {
                if(steps[i]=="scroll down" || steps[i]=="scroll up")continue;
                var a=Guided.Parse(steps[i]);
                if(a==null || (a.Verb!="show" && a.Verb!="focus" && a.Verb!="find") ||
                    a.Reference || i!=steps.Length-1)return null;
            }
            return steps;
        }
        internal static string Draft(string input) {
            // "Actually" is usually prose. Only replace a like-for-like, explicit
            // day or number correction; never consume an arbitrary surrounding word.
            const string days="Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday";
            const string numbers=@"\d+|zero|one|two|three|four|five|six|seven|eight|nine|ten";
            string s=input;
            foreach(string set in new[]{days,numbers})
                s=Regex.Replace(s,@"(?i)\b(?:"+set+@"),? actually ("+set+@")\b","$1");
            foreach(var pair in new[]{"comma|,","question mark|?","exclamation mark|!","full stop|.","period|.","new line|\r\n"}) {
                var p=pair.Split('|');
                s=Regex.Replace(s,@"(?i) *\b"+p[0]+@"\b",p[1]);
            }
            return s.Trim();
        }
        internal static string Revise(string text,string phrase) {
            string q=Catalog.Clean(phrase);
            if(q=="make it shorter" || q=="make that shorter") {
                var shorter=Regex.Replace(text,@"(?i)\b(just|really|very|basically|actually|in order to|i wanted to say that|i just wanted to say that)\b\s*","").Trim();
                return shorter!="" ? shorter : text;
            }
            if(q.StartsWith("make that ")) {
                // The normalized command may be shorter than the original. Strip
                // the actual prefix while preserving the replacement's spelling.
                var prefix=Regex.Match(phrase,@"\A\s*make\s+that\s+",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
                if(!prefix.Success)return text;
                string replacement=phrase.Substring(prefix.Length).TrimEnd();
                return Regex.Replace(text,@"(?i)(?:this (?:morning|afternoon|evening)|tomorrow morning|[\p{L}\d'-]+)(?=[.!?]?$)",m=>replacement);
            }
            if(q.StartsWith("spell it ") && Regex.IsMatch(q.Substring(9),@"^[a-z](?: [a-z]){1,30}$"))
                return Regex.Replace(text,@"[\p{L}]+(?=[.!?]?$)",q.Substring(9).Replace(" ",""));
            return text;
        }
    }
}
