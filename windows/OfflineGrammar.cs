using System;
using System.Collections.Generic;

namespace Batto {
    enum RecoveryScope { None, Wake, Command, ReplyChrome, ReplyNotepad, ReplyNewTab, ReplyCloseTab }
    // The decoder only suggests words. This narrow vocabulary is deliberately not the general
    // control resolver. No dictation, shell, URL, send, payments, filenames or arbitrary apps.
    static class OfflineGrammar {
        static string Clean(string value) {
            if(String.IsNullOrEmpty(value) || value.Length>96)return "";
            foreach(char c in value)if(c<32 || c>126)return "";
            var s=value.Trim().ToLowerInvariant().TrimEnd('.','!');
            s=Voice.NormalizeReply(s);
            return s.Trim();
        }
        static string Command(string s) {
            switch(s) {
            case "open chrome": case "open google chrome":return "open chrome";
            case "open notepad":return s;
            case "open new tab":case "open a new tab":return "open a new tab";
            case "close this tab":case "close the tab":return "close this tab";
            default:return "";
            }
        }
        static bool Affirm(string s){return Speech.Affirms(s);}
        static bool Neg(string s){return Voice.Negative(s);}
        static bool Blocks(string s){
            foreach(var w in s.Replace("'","").Replace(","," ").Replace("."," ").Split(' '))
                if(w=="not"||w=="dont"||w=="never"||w=="no"||w=="nah"||w=="nope"||w=="cancel"||w=="stop"||w=="and"||w=="or"||w=="instead")return true;
            return false;
        }
        internal static RecoveryScope ForProposal(Item item) {
            if(item==null)return RecoveryScope.None;
            if(item.Kind==Kind.NewTab)return RecoveryScope.ReplyNewTab;
            if(item.Kind==Kind.CloseTab)return RecoveryScope.ReplyCloseTab;
            if(item.Kind!=Kind.App)return RecoveryScope.None;
            var n=Clean(item.Name);
            return n=="google chrome" || n=="chrome" ? RecoveryScope.ReplyChrome :
                 n=="notepad" ? RecoveryScope.ReplyNotepad : RecoveryScope.None;
        }
        internal static HashSet<string> RoutineVocabulary(Catalog catalog) {
            var words=new HashSet<string>(StringComparer.Ordinal);
            foreach(var pair in catalog.Commands){
                var k=pair.Value.Kind;var s=pair.Key;
                if(!s.Contains(" ") || Blocks(s))continue;
                if(k==Kind.App && (s.StartsWith("open ",StringComparison.Ordinal) || s.StartsWith("launch ",StringComparison.Ordinal) || s.StartsWith("start ",StringComparison.Ordinal)) ||
                    k==Kind.Focus || k==Kind.SearchField || k==Kind.Left || k==Kind.Right || k==Kind.Restore || k==Kind.NewTab || k==Kind.Launcher || k==Kind.Sites)words.Add(s);
            }
            foreach(var i in catalog.Items){if(i.Kind!=Kind.App)continue;foreach(string verb in new[]{"open ","start ","launch "})words.Add(verb+Catalog.Clean(i.Name));}
            foreach(var q in catalog.Gestures.Keys)if(q.StartsWith("scroll ",StringComparison.Ordinal))words.Add(q);
            // Existing non-mutating navigation commands; the ordinary router still verifies the
            // target and honours the user's existing preview preference. No arbitrary UI clicks.
            foreach(var s in new[]{"zoom in","zoom out","reset zoom","next tab","previous tab","show numbers","show grid","show links","show tabs","next match","previous match"})words.Add(s);
            return words;
        }
        internal static bool CanTry(Transcript native,RecoveryScope scope) {
            if(scope==RecoveryScope.None)return false;
            if(native==null)return true;
            return !native.Clear && !native.Website && !native.Guided && !Blocks(Clean(native.Text));
        }
        internal static Transcript Pick(Transcript native,string alternate,RecoveryScope scope,HashSet<string> routines=null,string wake="") {
            if(!CanTry(native,scope))return native;
            string before=native==null?"":Clean(native.Text), heard=Clean(alternate);
            // A complete, literal fallback for the brand name; never accept approximate people/nouns
            // (e.g. "Beto", "battle", "bottle") or a wake-plus-command from free transcription.
            if(scope==RecoveryScope.Wake)return wake!="" && (heard==wake || wake=="hey batto" && heard=="start voice") &&
                (before=="" || before==wake || before==heard) ?
                new Transcript(wake,true,offline:true):native;
            if(scope!=RecoveryScope.Command){
                if(Neg(heard))return new Transcript("no",false,offline:true);
                // A bare guess cannot approve, even if the decoder printed "yes". A target echo
                // may confirm a uniquely bound benign action; it cannot authorize closing a tab.
                if(scope==RecoveryScope.ReplyCloseTab)return Voice.GuardedAffirm(Kind.CloseTab,heard) && before==heard ?
                    new Transcript(heard,true,offline:true):native;
                bool same=Affirm(heard) && Affirm(before);
                string echo=scope==RecoveryScope.ReplyChrome?"yes open chrome":
                    scope==RecoveryScope.ReplyNotepad?"yes open notepad":
                    scope==RecoveryScope.ReplyNewTab?"yes open a new tab":"";
                // The full product name can be hard to hear. "Confirm launch" names the already
                // displayed app action; it is never valid for a tab, URL, or outside a pending ticket.
                bool matchedEcho=(scope==RecoveryScope.ReplyChrome || scope==RecoveryScope.ReplyNotepad) &&
                    (heard=="confirm launch" || heard=="yes open the app");
                foreach(var y in Voice.YesWords)if(echo!="" && heard==y+echo.Substring(3))matchedEcho=true;
                return same || (matchedEcho && (before=="" || (!Neg(before) && !Blocks(before) && Command(before)==""))) ?
                    new Transcript("yes",true,offline:true):native;
            }
            if(routines!=null && before!="" && before==heard && routines.Contains(heard))return new Transcript(heard,true,offline:true);
            var c=Command(heard);
            // A weak constrained grammar may hear only a prefix of unrelated or negated
            // speech. When the free decoder actually heard incompatible words, drop the
            // proposal instead of interrupting the user or asking them to approve it.
            if(heard!="" && c=="" && native!=null && (native.ReviewApp || native.ReviewTab))return null;
            if(c=="")return native;
            var n=Command(before);
            if(n!="" && n!=c)return native;
            if((before.StartsWith("open ")||before.StartsWith("close ")) && n!=c)return native;
            bool tab=c=="open a new tab" || c=="close this tab";
            if(n==c && c!="close this tab")return new Transcript(c,true,offline:true);
            return new Transcript(c,false,reviewApp:!tab,reviewTab:tab,offline:true);
        }
    }
}
