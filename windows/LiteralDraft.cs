using System;
using System.Text.RegularExpressions;
using System.Linq;

namespace Batto {
    // Prefix recognition only. The finalized transcript suffix is opaque text, never a command.
    internal static class LiteralDraft {
        // An empty instruction is not a reply. Only consume complete command
        // words. Keep the user's suffix intact for the existing draft review.
        internal static string ReplyBody(string raw) {
            if(String.IsNullOrWhiteSpace(raw))return null;
            var m=Regex.Match(raw,@"\Adraft +(?:(?<reply>a +reply)(?= |[.!?]*\z) *)?(?:(?<saying>saying)(?= |[.!?]*\z) *)?",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            if(!m.Success)return null;
            string body=raw.Substring(m.Length);
            if(!Valid(body) || body.Trim(' ','.','!','?').Length==0)return null;
            if(m.Groups["reply"].Success && !m.Groups["saying"].Success &&
                Regex.IsMatch(body,@"\A(?:to\b|for +me\b)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return null;
            return body;
        }
        static readonly Regex prefix=new Regex(@"\A(?:please )?(?:type|dictate)(?=\s|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static bool IsRequest(string input){return input!=null && prefix.IsMatch(input);}
        internal static string Payload(string input) {
            if(!IsRequest(input))return null;
            int start=prefix.Match(input).Length;
            if(start>=input.Length)return null;
            // Consume the one command delimiter; preserve every remaining character.
            string text=input.Substring(start+1);
            return Valid(text)?text:null;
        }
        internal static bool Valid(string text) {
            return !String.IsNullOrWhiteSpace(text) && text.Length<=4096 &&
                !text.Any(c=>Char.IsControl(c) && c!='\r' && c!='\n' && c!='\t') && WellFormed(text);
        }
        static bool WellFormed(string text) {
            for(int i=0;i<text.Length;i++) {
                if(Char.IsHighSurrogate(text[i])) {
                    if(++i>=text.Length || !Char.IsLowSurrogate(text[i]))return false;
                }else if(Char.IsLowSurrogate(text[i]))return false;
            }
            return true;
        }
        internal static bool Fits(string text,bool multiline) {
            if(!Valid(text))return false;
            if(!multiline)return text.IndexOfAny(new[]{'\r','\n','\t'})<0;
            // Win32 EDIT uses CRLF. Reject unsupported line endings rather than rewriting.
            return !Regex.IsMatch(text,@"(?<!\r)\n|\r(?!\n)");
        }
        // A previously plausible peer must not disappear from the uniqueness check
        // just because its label is insufficient to select it on its own.
        internal static bool UnclearComposer(string name) {
            return !String.IsNullOrWhiteSpace(name) && Hit.Safe(name) && !Composer(name,false) &&
                Regex.IsMatch(name,@"(?i)\b(message|reply|compose|composer|draft|comment)\b",RegexOptions.CultureInvariant) &&
                !Regex.IsMatch(name,@"(?i)\b(search|find|address|url|filter)\b",RegexOptions.CultureInvariant);
        }
        internal static bool Composer(string name,bool multiline) {
            if(String.IsNullOrWhiteSpace(name) || !Hit.Safe(name))return false;
            // Only discovery requires a positive field label. A substring in a title or history is insufficient.
            return Regex.IsMatch(name,@"(?i)\A(?:(?:message|reply|comment|draft)(?: (?:box|field|composer))?|compose|composer|(?:write|type) a message)\z",
                RegexOptions.CultureInvariant);
        }
    }
}
