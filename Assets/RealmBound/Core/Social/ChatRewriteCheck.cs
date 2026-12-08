using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RealmBound.Core.Content;

namespace RealmBound.Core.Social
{
    /// <summary>
    /// The guard for the optional on-device chat model. The model only rewords a line the simulation already wrote; this
    /// decides whether its wording may be shown. A rewrite must keep every number and every named thing (item, place,
    /// monster, person, quest, skill) of the original and add none, so the model can't invent loot, prices, deeds or news.
    /// Anything that fails shows the original line instead.
    /// </summary>
    public class ChatRewriteCheck
    {
        readonly List<string> _names;
        static readonly Regex Number = new Regex(@"\d[\d,\.]*", RegexOptions.Compiled);
        static readonly Regex Think = new Regex(@"<think>.*?(</think>|$)", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        // everyday places and activities: "heading to the bank" must not become "going home"
        static readonly string[] Places = { "bank", "shop", "house", "home", "mine", "guild", "altar", "furnace", "anvil", "dungeon", "raid", "clan", "duel", "boss", "market", "Tradehall", "camp", "city", "town" };
        // meanings that must survive a rewording: a question stays a question, selling stays selling
        static readonly string[][] Senses =
        {
            new[] { "sell", "selling", "sold", "wts", "sale" },
            new[] { "buy", "buying", "bought", "wtb" },
        };
        static readonly HashSet<string> Small = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "that", "this", "with", "have", "just", "your", "from", "they", "them", "what", "when", "where", "there", "here", "some",
            "anyone", "about", "been", "were", "will", "would", "could", "should", "really", "very", "much", "more", "then", "than",
            "also", "into", "onto", "like", "know", "still", "going", "it's", "i'm", "you're", "don't", "can't", "thanks", "thank",
        };
        static readonly Regex Word = new Regex(@"[A-Za-z][A-Za-z']+", RegexOptions.Compiled);
        static readonly string[] Banned = { "language model", " as an ai", "assistant", "i cannot", "i can't help", "http", "www.", "<", ">" };

        public ChatRewriteCheck(ContentDb db, IEnumerable<string> people = null)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string n) { if (!string.IsNullOrWhiteSpace(n) && n.Trim().Length >= 3) names.Add(n.Trim()); }
            foreach (var i in db.Items.Values) Add(i.Name);
            foreach (var l in db.LocationList) Add(l.Name);
            foreach (var m in db.Monsters.Values) Add(m.Name);
            foreach (var q in db.QuestList) Add(q.Name);
            foreach (var s in db.SkillList) Add(s.Name);
            foreach (var n in db.Npcs.Values) Add(n.Name);
            if (people != null) foreach (var p in people) Add(p);
            foreach (var w in Places) Add(w);
            // longest first, so "Iron ore" is matched before "Iron"
            _names = names.OrderByDescending(n => n.Length).ToList();
        }

        /// <summary>The model's raw reply, trimmed to one chat line: no thinking, no speaker prefix, no quotes.</summary>
        public static string Clean(string raw, string speaker = null)
        {
            if (raw == null) return "";
            var s = Think.Replace(raw, "").Trim();
            int nl = s.IndexOf('\n');
            if (nl >= 0) s = s.Substring(0, nl).Trim();
            if (!string.IsNullOrEmpty(speaker) && s.StartsWith(speaker + ":", StringComparison.OrdinalIgnoreCase)) s = s.Substring(speaker.Length + 1).Trim();
            int bar = s.IndexOf(" | ", StringComparison.Ordinal);
            if (bar >= 0) s = s.Substring(0, bar).Trim();
            foreach (var label in new[] { "Line:", "New:" })
                if (s.StartsWith(label, StringComparison.OrdinalIgnoreCase)) s = s.Substring(label.Length).Trim();
            // emoji and other pictographs: the game's font has none of them (they'd show as boxes)
            s = new string(s.Where(ch => !char.IsSurrogate(ch) && ch != '️' && ch != '‍' && !(ch >= '☀' && ch <= '➿')).ToArray());
            s = Regex.Replace(s, @"\s{2,}", " ");
            s = s.Trim('"', '\'', '“', '”', ' ');
            return s;
        }

        /// <summary>Every named thing in a line (case-insensitive, whole words), longest names first.</summary>
        public HashSet<string> NamesIn(string text)
        {
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rest = " " + text.ToLowerInvariant() + " ";
            foreach (var n in _names)
            {
                var key = n.ToLowerInvariant();
                int i = rest.IndexOf(key, StringComparison.Ordinal);
                while (i >= 0)
                {
                    bool startOk = !char.IsLetterOrDigit(rest[i - 1]);
                    int end = i + key.Length;
                    // "Goblin" also covers "goblins"
                    bool endOk = end >= rest.Length || !char.IsLetterOrDigit(rest[end]) || rest[end] == 's' && (end + 1 >= rest.Length || !char.IsLetterOrDigit(rest[end + 1]));
                    if (startOk && endOk)
                    {
                        found.Add(n);
                        rest = rest.Substring(0, i) + new string(' ', key.Length) + rest.Substring(end);   // a longer name hides the shorter ones in it
                    }
                    i = rest.IndexOf(key, i + 1, StringComparison.Ordinal);
                }
            }
            return found;
        }

        static IEnumerable<string> Words(string text) => Word.Matches(text).Cast<Match>().Select(m => m.Value.ToLowerInvariant());
        static string Stem(string w) => w.Length > 4 ? w.Substring(0, 4) : w;
        static bool Has(string text, string[] words) { var ws = new HashSet<string>(Words(text)); return words.Any(ws.Contains); }

        static HashSet<string> NumbersIn(string text) =>
            new HashSet<string>(Number.Matches(text).Cast<Match>().Select(m => m.Value.TrimEnd('.', ',').Replace(",", "")));

        // promises: "on my way", "I'll do it". Only a line where the simulation agreed to something may make one
        static readonly string[] Commits = { "i'll ", "ill ", "i will", "omw", "on my way", "coming", "be there", "i'm in", "im in", "deal", "will do", "count me in", "heading to", "here you go", "take these" };

        static bool Commits_(string text) { var low = " " + text.ToLowerInvariant().Replace("’", "'") + " "; return Commits.Any(c => low.Contains(" " + c)); }

        /// <summary>
        /// Whether a line the model wrote in the speaker's own voice may be shown instead of what the simulation decided they
        /// say. It must keep what was decided (every name and number of the decided line, a question stays a question, buying
        /// stays buying) and may add only names and numbers from the brief (true facts and the conversation so far). It may
        /// not promise anything the decided line doesn't, and may not repeat something they just said.
        /// </summary>
        public bool AcceptVoiced(string decided, string reply, VoiceBrief brief, out string why)
        {
            why = null;
            if (string.IsNullOrWhiteSpace(reply)) { why = "empty"; return false; }
            if (reply.Length > Math.Max(170, decided.Length * 2 + 40)) { why = "too long"; return false; }
            var low = " " + reply.ToLowerInvariant();
            foreach (var b in Banned) if (low.Contains(b)) { why = "out of character: " + b.Trim(); return false; }
            if (brief != null && brief.Name != null && low.Contains(" as " + brief.Name.ToLowerInvariant())) { why = "out of character"; return false; }
            string grounds = (brief?.Grounds ?? "") + "\n" + decided;
            var n0 = NumbersIn(decided); var n1 = NumbersIn(reply); var nOk = NumbersIn(grounds);
            var lostN = n0.Where(x => !n1.Contains(x)).ToList();
            if (lostN.Count > 0) { why = "dropped " + string.Join(", ", lostN); return false; }
            var newN = n1.Where(x => !nOk.Contains(x)).ToList();
            if (newN.Count > 0) { why = "made up " + string.Join(", ", newN); return false; }
            var a = NamesIn(decided); var b2 = NamesIn(reply); var ok = NamesIn(grounds);
            var lost = a.Where(x => !b2.Contains(x)).ToList();
            if (lost.Count > 0) { why = "dropped " + string.Join(", ", lost); return false; }
            var added = b2.Where(x => !ok.Contains(x)).ToList();
            if (added.Count > 0) { why = "made up " + string.Join(", ", added); return false; }
            if (decided.Contains("?") && !reply.Contains("?")) { why = "no longer a question"; return false; }
            foreach (var sense in Senses)
                if (Has(decided, sense) != Has(reply, sense)) { why = "changed " + sense[0]; return false; }
            if (!Commits_(decided) && Commits_(reply)) { why = "promised something"; return false; }
            string Norm(string t) => string.Join(" ", Words(t));
            if (brief != null && brief.RecentOwn.Any(o => Norm(o) == Norm(reply))) { why = "repeated itself"; return false; }
            return true;
        }

        /// <summary>Whether a rewrite may be shown in place of the original.</summary>
        public bool Accept(string original, string rewrite, out string why)
        {
            why = null;
            if (string.IsNullOrWhiteSpace(rewrite)) { why = "empty"; return false; }
            // a few words of flavour, never a whole new sentence ("sure, omw" must not grow into a promise)
            if (rewrite.Length > original.Length * 8 / 5 + 25) { why = "too long"; return false; }
            var low = " " + rewrite.ToLowerInvariant();
            foreach (var b in Banned) if (low.Contains(b)) { why = "out of character: " + b.Trim(); return false; }
            var n0 = NumbersIn(original); var n1 = NumbersIn(rewrite);
            if (!n1.SetEquals(n0)) { why = "numbers changed"; return false; }
            var a = NamesIn(original); var b2 = NamesIn(rewrite);
            var added = b2.Where(x => !a.Contains(x)).ToList();
            if (added.Count > 0) { why = "added " + string.Join(", ", added); return false; }
            var lost = a.Where(x => !b2.Contains(x)).ToList();
            if (lost.Count > 0) { why = "dropped " + string.Join(", ", lost); return false; }
            if (original.Contains("?") != rewrite.Contains("?")) { why = original.Contains("?") ? "no longer a question" : "became a question"; return false; }
            foreach (var sense in Senses)
                if (Has(original, sense) != Has(rewrite, sense)) { why = "changed " + sense[0]; return false; }
            // most of what the line was about must still be there, and little new may be said
            var key = Words(original).Where(w => w.Length >= 4 && !Small.Contains(w)).ToList();
            var had = new HashSet<string>(Words(original).Select(Stem));
            int fresh = Words(rewrite).Where(w => w.Length >= 4 && !Small.Contains(w)).Select(Stem).Distinct().Count(w => !had.Contains(w));
            if (fresh > Math.Max(2, key.Count)) { why = "says something new"; return false; }
            if (key.Count >= 2)
            {
                var stems = new HashSet<string>(Words(rewrite).Select(Stem));
                int kept = key.Count(w => stems.Contains(Stem(w)));
                if (kept * 2 < key.Count) { why = "meaning drifted"; return false; }
            }
            return true;
        }
    }
}
