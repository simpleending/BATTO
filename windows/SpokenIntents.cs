using System;
using System.Text.RegularExpressions;

namespace Batto {
    enum SpokenDecision : byte { NoSpeech, NoMatch, Preview, Candidate, Cancelled, ConfirmationWord }

    sealed class SpokenIntent {
        internal readonly SpokenDecision Decision;
        internal readonly Item Item;
        internal readonly string Query;
        internal readonly bool AllowAuto, Corrected;

        internal SpokenIntent(SpokenDecision decision, Item item = null, string query = "", bool allowAuto = false, bool corrected = false) {
            Decision = decision;
            Item = item;
            Query = query;
            AllowAuto = allowAuto;
            Corrected = corrected;
        }
    }

    // The speech result proposes at most one already-known item; this code cannot launch it.
    // Voice owns the target, expiry and named pending confirmation. A yes alone names nothing.
    static class SpokenIntents {
        static readonly Regex Correction = new Regex(@"(?:\s*,\s*|\s+)(?:actually|i mean)\s+",RegexOptions.CultureInvariant);
        // Keep the spoken preview gate and the final routing gate consistent.
        internal static readonly Regex Refusal = new Regex(@"\b(?:no|not|never|stop|cancel|pay|password|send|submit|delete|buy|remove|execute)\b",RegexOptions.CultureInvariant);

        internal static SpokenIntent Resolve(Catalog catalog, Transcript transcript) {
            if (transcript == null || String.IsNullOrWhiteSpace(transcript.Text))
                return new SpokenIntent(SpokenDecision.NoSpeech);
            if (transcript.Text.Length > 160) return new SpokenIntent(SpokenDecision.NoMatch);
            string phrase = Catalog.Clean(transcript.Text);
            if (phrase == "no" || phrase=="no thanks" || phrase == "cancel" || phrase == "stop")
                return new SpokenIntent(SpokenDecision.Cancelled);
            if (Speech.Affirms(phrase))
                return new SpokenIntent(transcript.Clear ? SpokenDecision.ConfirmationWord : SpokenDecision.NoMatch);
            if (Refusal.IsMatch(phrase)) return new SpokenIntent(SpokenDecision.NoMatch);
            var parts = Correction.Split(phrase);
            if (parts.Length > 1) {
                if (parts.Length != 2) return new SpokenIntent(SpokenDecision.NoMatch);
                var prior = catalog.Exact(parts[0]);
                if (prior == null) return new SpokenIntent(SpokenDecision.NoMatch);
                var latest = catalog.Exact(parts[1]);
                if (latest == null && prior.Launchable)
                    latest = catalog.Exact("open " + parts[1]); // restating the app name keeps the already-spoken verb
                return latest == null ? new SpokenIntent(SpokenDecision.NoMatch) :
                    new SpokenIntent(SpokenDecision.Candidate,latest,corrected:true);
            }
            var item = catalog.Exact(phrase);
            if (item != null) {
                bool lowRisk = (item.Launchable && item.Kind!=Kind.Address) || item.MovesWindow || item.Kind == Kind.Scroll || item.Kind == Kind.Focus || item.Kind == Kind.SearchField;
                return new SpokenIntent(SpokenDecision.Candidate,item,allowAuto:transcript.Clear && lowRisk);
            }
            if (EnglishRequest.CompetingDirections(phrase)) return new SpokenIntent(SpokenDecision.NoMatch);
            return catalog.CanShow(phrase) && catalog.Search(phrase).Count != 0 ?
                new SpokenIntent(SpokenDecision.Preview,query:phrase) :
                new SpokenIntent(SpokenDecision.NoMatch);
        }
    }
}
