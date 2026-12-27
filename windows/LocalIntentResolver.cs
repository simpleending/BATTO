using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace Batto {
    // These values describe choices. They do not contain executable paths, URLs,
    // window handles, or a callback. Only the existing owners may dispatch.
    internal enum LocalOperation { None, Open, Scroll, Close }
    internal enum IntentAdvice { None, Clarify, Review }
    internal enum NamedRole { App, Site }
    internal enum ScrollSpan { Default, Small, Half, Page }
    internal sealed class NamedChoice {
        internal readonly string Id, Label, Alias, Description;
        internal readonly NamedRole Role;
        internal NamedChoice(string id, NamedRole role, string label, string alias,string description="") {
            Id=id;Role=role;Label=label;Alias=alias??"";Description=description??"";
        }
    }
    internal sealed class LocalIntentFrame {
        internal readonly LocalOperation Operation;
        internal readonly IntentAdvice Advice;
        internal readonly string Id;
        internal readonly int ScrollStep;
        internal readonly ScrollSpan Span;
        internal readonly bool FromRanker;
        internal LocalIntentFrame(LocalOperation op,IntentAdvice advice,string id="",int step=0,bool ranked=false,ScrollSpan span=ScrollSpan.Default) {
            Operation=op;Advice=advice;Id=id;ScrollStep=step;FromRanker=ranked;Span=span;
        }
    }

    internal static class LocalIntentResolver {
        internal delegate int Rank(string query,string[] labels,CancellationToken cancel);
        static readonly Regex veto=new Regex(@"\b(no|not|never|without|dont|don't|cannot|instead|actually|if|when|unless|before|after|until|and|or|then|plus|except|cancel|stop|undo|all|anything|everything|nothing|other|wrong|delete|erase|force|kill|send|submit|confirm|pay|buy|install|run|restart|paste|type|write|credential|password)\b",RegexOptions.CultureInvariant);
        static readonly Regex words=new Regex(@"[a-z0-9]+",RegexOptions.CultureInvariant);
        static readonly string[] opening={"bring up ","pull up ","take me to ","switch to ","go to ","show me ","open ","launch ","start ","visit ","restore ","bring ","show "};
        static LocalIntentFrame Empty(){return new LocalIntentFrame(LocalOperation.None,IntentAdvice.None);}
        static string[] Tokens(string s){return words.Matches((s??"").ToLowerInvariant()).Cast<Match>().Select(x=>x.Value).ToArray();}
        static string Bag(string[] terms){return String.Join(" ",terms.OrderBy(x=>x,StringComparer.Ordinal));}
        // A single transposition/insertion/substitution is admission to review, not an identity claim.
        static bool Near(string a,string b) {
            if(a==b)return true;
            if(Math.Min(a.Length,b.Length)<4 || Math.Abs(a.Length-b.Length)>1)return false;
            if(a.Length>b.Length){string t=a;a=b;b=t;}
            int i=0;while(i<a.Length&&a[i]==b[i])i++;
            if(i==a.Length)return b.Length==a.Length+1;
            if(a.Length!=b.Length)return a.Substring(i)==b.Substring(i+1);
            if(a.Substring(i+1)==b.Substring(i+1))return true;
            return i+1<a.Length&&a[i]==b[i+1]&&a[i+1]==b[i]&&a.Substring(i+2)==b.Substring(i+2);
        }
        static int Cover(string[] a,string[] b) {
            if(a.Length==0||b.Length==0)return 0;
            if(a.SequenceEqual(b))return 4;
            if(Bag(a)==Bag(b))return 3;
            if(a.Length+b.Length<=7&&String.Concat(a)==String.Concat(b))return 2;
            if(a.Length!=b.Length||a.Length>6)return 0;
            bool[] used=new bool[b.Length];int fuzzy=0;
            foreach(string t in a) {
                int j=-1;
                for(int k=0;k<b.Length;k++)if(!used[k]&&t==b[k]){j=k;break;}
                if(j<0){for(int k=0;k<b.Length;k++)if(!used[k]&&Near(t,b[k])){if(j>=0)return 0;j=k;}if(j<0||++fuzzy>1)return 0;}
                used[j]=true;
            }
            return fuzzy==1?1:0;
        }
        // A qualifier may frame a target, but deleting words inside a name
        // changes its identity. A complete registered name is always a rival.
        static readonly Regex article=new Regex(@"\A(?:an?|the|my) ",RegexOptions.CultureInvariant);
        static readonly Regex qualifier=new Regex(@"\A(?:app|application|website|site) | (?:app|application|website|site)\z",RegexOptions.CultureInvariant);
        static bool Registered(NamedChoice[] rows,string span) {
            var key=String.Concat(Tokens(qualifier.Replace(span,"")));
            return key.Length!=0 && rows.Any(x=>String.Concat(Tokens(x.Label))==key || String.Concat(Tokens(x.Alias))==key);
        }
        static int Score(string[] raw,string[] terms,string label) {
            var name=Tokens(label);
            if(name.Length==0)return 0;
            return raw.SequenceEqual(name)?4:Cover(terms,name);
        }
        static bool Prefix(string value,string p){return value.StartsWith(p,StringComparison.Ordinal);}
        static bool Has(string[] a,params string[] needles){return needles.Any(a.Contains);}
        static readonly Regex purpose=new Regex(@"\A(?:the |an? )?(?:app|application|site|website) (?:for |to |about |that helps me |that lets me )(?<meaning>[a-z0-9 ]{3,75})\z",RegexOptions.CultureInvariant);
        static string[] ModelLabels(NamedChoice[] candidates) {
            return candidates.Select(x=>String.Join(" ",new[]{x.Label,x.Alias,x.Description}.Where(s=>!String.IsNullOrWhiteSpace(s)).Distinct())).ToArray();
        }
        // A short purpose may end in a capability named by just one row.
        // Keep the user's complete query. A second matching row, conflicting
        // terms, or an already exact phrase leaves all descriptions untouched.
        static int TopicIndex(string meaning,string[] labels) {
            var words=Tokens(meaning);
            if(words.Length<2 || words.Length>4)return -1;
            string last=words.Last();
            if(!Regex.IsMatch(last,@"\A[a-z]{4,}\z"))return -1;
            int match=-1;
            for(int i=0;i<labels.Length;i++) {
                var parts=Tokens(labels[i]);
                if(parts.Contains(last)) {
                    if(match>=0 || (" "+String.Join(" ",parts)+" ").Contains(" "+meaning+" "))return -1;
                    match=i;
                } else if(words.Any(w=>w.Length>=4 && parts.Contains(w)))return -1;
            }
            return match;
        }
        // Require an unchanged companion word and just one internal spelling
        // change. This admits a candidate for review only, never a close.
        static bool SimilarName(string[] terms,string[] name) {
            if(terms.Length!=name.Length || terms.Length<2 || terms.Length>6)return false;
            bool anchor=false,different=false;
            for(int i=0;i<terms.Length;i++) {
                string a=terms[i],b=name[i];
                if(a==b){anchor|=a.Length>=3 && Regex.IsMatch(a,@"[a-z]{3}");continue;}
                if(different || Math.Min(a.Length,b.Length)<6 || Math.Abs(a.Length-b.Length)>2 ||
                    !Regex.IsMatch(a,@"\A[a-z]+\z") || !Regex.IsMatch(b,@"\A[a-z]+\z") ||
                    a.Substring(0,2)!=b.Substring(0,2) || a.Substring(a.Length-2)!=b.Substring(b.Length-2))return false;
                string first=Regex.Replace(Regex.Replace(a,@"[aeiou]+","*"),@"([a-z])\1+","$1");
                string second=Regex.Replace(Regex.Replace(b,@"[aeiou]+","*"),@"([a-z])\1+","$1");
                if(first!=second || first.Count(c=>c!='*')<3)return false;
                different=true;
            }
            return anchor && different;
        }
        static LocalIntentFrame CheckSpelling(string[] terms,NamedChoice[] rows,Rank rank,CancellationToken cancel) {
            if(terms.Length<2 || rows.Length<2 || rank==null || cancel.IsCancellationRequested)return Empty();
            var labels=new List<string>();
            int expected=-1;
            string id="";
            // Score complete names and aliases separately against every rival.
            // Descriptive text can drown out the sound of an explicitly named target.
            foreach(var row in rows) {
                foreach(var label in new[]{row.Label,row.Alias}.Distinct(StringComparer.OrdinalIgnoreCase)) {
                    if(String.IsNullOrWhiteSpace(label))continue;
                    if(SimilarName(terms,Tokens(label))) {
                        if(expected>=0)return new LocalIntentFrame(LocalOperation.Open,IntentAdvice.Clarify);
                        expected=labels.Count;id=row.Id;
                    }
                    labels.Add(label);
                }
            }
            if(expected<0)return Empty();
            if(labels.Count>100 || cancel.IsCancellationRequested ||
                rank(String.Join(" ",terms),labels.ToArray(),cancel)!=expected || cancel.IsCancellationRequested)
                return new LocalIntentFrame(LocalOperation.Open,IntentAdvice.Clarify);
            return new LocalIntentFrame(LocalOperation.Open,IntentAdvice.Review,id,0,true);
        }
        // A purpose has no explicit name to check. Do not override an exact
        // description with a different row, or infer a purpose from a bare
        // label without any matching words or other catalog evidence.
        static bool SupportsPurpose(string meaning,NamedChoice[] rows,int pick) {
            if(pick<0 || pick>=rows.Length)return false;
            string topic=" "+String.Join(" ",Tokens(meaning))+" ";
            if(topic=="  ")return false;
            int exact=-1;
            for(int i=0;i<rows.Length;i++) {
                var r=rows[i];
                if(!new[]{r.Label,r.Alias,r.Description}.Any(s=>(" "+String.Join(" ",Tokens(s))+" ").Contains(topic)))continue;
                if(exact>=0)return false;
                exact=i;
            }
            if(exact>=0)return pick==exact;
            var chosen=rows[pick];
            var words=Tokens(chosen.Label).Concat(Tokens(chosen.Alias)).ToArray();
            return words.Intersect(Tokens(meaning)).Any() || Tokens(chosen.Description).Except(words).Any();
        }
        // Return no plan for mixed or ungrounded language. Names/aliases are supplied
        // by a frozen catalog snapshot. Never learn an alias or URL from the utterance.
        internal static LocalIntentFrame Resolve(string phrase,IEnumerable<NamedChoice> snapshot,Rank rank,CancellationToken cancel) {
            if(cancel.IsCancellationRequested || snapshot==null)return Empty();
            var q=EnglishRequest.Body(phrase);
            if(q==null || veto.IsMatch(q))return Empty();
            LocalOperation op=LocalOperation.Open;string tail="";
            var motion=EnglishRequest.Scroll(q);
            if(motion!=null)return motion;
            if(Prefix(q,"close ")){op=LocalOperation.Close;tail=q.Substring(6);}
            else {foreach(string pre in opening)if(Prefix(q,pre)){tail=q.Substring(pre.Length);break;}}
            if(tail.Length==0)return Empty();
            // A web-directed verb is a constraint even if the words are reordered
            // or only an app has a similar label. A restore request needs a local app.
            var all=Tokens(tail);
            bool app=Has(all,"app","application") || Prefix(q,"restore ") || op==LocalOperation.Close;
            bool site=Has(all,"website","site") || Prefix(q,"go to ") || Prefix(q,"take me to ") || Prefix(q,"visit ");
            if(site&&app)return Empty();
            var lookup=snapshot.Where(x=>x!=null && !String.IsNullOrEmpty(x.Id)).Take(101).ToArray();
            if(lookup.Length==0||lookup.Length>100||lookup.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()!=lookup.Length)return Empty();
            string span=tail;
            if(Prefix(q,"open up ") && !Registered(lookup,span))span=span.Substring(3);
            if(article.IsMatch(span) && !Registered(lookup,span))span=article.Replace(span,"");
            if(Prefix(q,"bring ") && span.EndsWith(" up",StringComparison.Ordinal) && !Registered(lookup,span))
                span=span.Substring(0,span.Length-3);
            var terms=Tokens(qualifier.Replace(span,""));
            if(terms.Length==0||terms.Length>8)return Empty();
            var eligible=lookup.Where(x=>!app&&!site || x.Role==(app?NamedRole.App:NamedRole.Site)).ToArray();
            var list=eligible.Select(x=>new {Row=x,Score=Math.Max(Score(all,terms,x.Label),Score(all,terms,x.Alias))})
                .Where(x=>x.Score>0).ToArray();
            // An exact name in the other class is a conflict. Do not discard
            // it and invite a model to select a different, near-spelled target.
            if(op==LocalOperation.Open && (app||site) && !list.Any(x=>x.Score>=2) && Registered(lookup,span))
                return new LocalIntentFrame(op,list.Length==0?IntentAdvice.None:IntentAdvice.Clarify);
            if(list.Length==0) {
                // With an explicitly requested role and stated purpose, semantic
                // retrieval need not share words with the registered target.
                // It can only populate a review, never Auto, never a close.
                var m=purpose.Match(tail);
                if(op!=LocalOperation.Open)return Empty();
                if(!m.Success)return EnglishRequest.CanRank(q)?CheckSpelling(terms,eligible,rank,cancel):Empty();
                var legal=eligible;
                if(rank==null||legal.Length<2||!EnglishRequest.CanRank(q))return new LocalIntentFrame(op,IntentAdvice.Clarify);
                string meaning=m.Groups["meaning"].Value;
                string[] descriptions=ModelLabels(legal);
                int topic=TopicIndex(meaning,descriptions);
                if(topic>=0)descriptions[topic]=meaning.Split(' ').Last();
                int hit=rank(meaning,descriptions,cancel);
                if(cancel.IsCancellationRequested || (topic>=0 && hit!=topic) || !SupportsPurpose(meaning,legal,hit))
                    return new LocalIntentFrame(op,IntentAdvice.Clarify);
                return new LocalIntentFrame(op,IntentAdvice.Review,legal[hit].Id,0,true);
            }
            var best=list.Max(x=>x.Score);var matches=list.Where(x=>x.Score==best).ToArray();
            if(matches.Length!=1)return new LocalIntentFrame(op,IntentAdvice.Clarify);
            var choice=matches[0].Row;
            if(op==LocalOperation.Close) {
                string name=Regex.Replace(tail,@"\A(?:the|my) | (?:app|application)\z","");
                if(!String.Equals(name,choice.Label,StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(name,choice.Alias,StringComparison.OrdinalIgnoreCase))
                    return new LocalIntentFrame(op,IntentAdvice.Clarify);
            }
            if(best>=2)return new LocalIntentFrame(op,IntentAdvice.Review,choice.Id);
            if(op==LocalOperation.Close||rank==null||!EnglishRequest.CanRank(q))return new LocalIntentFrame(op,IntentAdvice.Clarify);
            // A fuzzy correction needs actual independent semantic agreement across
            // ALL eligible rival rows; a one-row model contest cannot corroborate it.
            var alternatives=eligible;
            if(alternatives.Length<2)return new LocalIntentFrame(op,IntentAdvice.Clarify);
            string[] labels=ModelLabels(alternatives);
            int pick=rank(String.Join(" ",terms),labels,cancel);
            if(cancel.IsCancellationRequested || pick<0 || pick>=alternatives.Length || !Object.ReferenceEquals(alternatives[pick],choice))return new LocalIntentFrame(op,IntentAdvice.Clarify);
            return new LocalIntentFrame(op,IntentAdvice.Review,choice.Id,0,true);
        }
    }
}
