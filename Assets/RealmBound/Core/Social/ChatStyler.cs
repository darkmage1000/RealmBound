using System.Collections.Generic;
using System.Text;
using RealmBound.Core.Model;
using RealmBound.Core.Util;

namespace RealmBound.Core.Social
{
    /// <summary>Turns a neutral sentence into the adventurer's own voice: casing, slang, typos, emotes.</summary>
    public static class ChatStyler
    {
        static readonly (string from, string to)[] Abbrev =
        {
            ("you", "u"), ("are", "r"), ("please", "pls"), ("thanks", "ty"), ("thank you", "ty"), ("level", "lvl"),
            ("congratulations", "gz"), ("congrats", "gz"), ("anyone", "any1"), ("because", "cuz"), ("going to", "gonna"),
            ("want to", "wanna"), ("I don't know", "idk"), ("to be honest", "tbh"), ("experience", "xp"), ("right now", "rn"),
            ("on my way", "omw"), ("by the way", "btw"), ("people", "ppl"), ("probably", "prob"), ("though", "tho")
        };

        static readonly string[] Emotes = { " :)", " :D", " lol", " xD", " haha", " ^^", " :P", " o/" };

        public static string Apply(string text, ChatStyle st, Rng rng, bool keepDetails = false)
        {
            var s = text;
            if (st.Abbreviations)
                foreach (var (from, to) in Abbrev)
                    s = ReplaceWord(s, from, to);
            if (!keepDetails && st.ShortMessages && s.Length > 60)
            {
                int cut = s.IndexOfAny(new[] { '.', ',', '!', '?' }, 25);
                if (cut > 0) s = s.Substring(0, cut);
            }
            if (st.NoPunctuation) s = s.TrimEnd('.', '!').Replace(", ", " ").Replace("'", "");
            if (st.Lowercase) s = s.ToLowerInvariant();
            else if (st.Formal && s.Length > 0 && !s.EndsWith(".") && !s.EndsWith("!") && !s.EndsWith("?")) s += ".";
            if (!keepDetails && st.TypoRate > 0 && rng.Chance(st.TypoRate)) s = Typo(s, rng);
            if (st.Emotes && rng.Chance(0.3)) s += Emotes[rng.Range(0, Emotes.Length)];
            return s;
        }

        // roleplaying worlds: game slang becomes speech, and the speaker stays in character
        static readonly (string from, string to)[] Speech =
        {
            ("lf", "seeking"), ("lfg", "seeking companions for"), ("lvl", "level"), ("xp", "experience"), ("gz", "well done"), ("ty", "my thanks"),
            ("pls", "please"), ("u", "you"), ("r", "are"), ("any1", "anyone"), ("rn", "now"), ("omw", "I am on my way"), ("idk", "I know not"),
            ("tbh", "truly"), ("cuz", "because"), ("gonna", "going to"), ("wanna", "wish to"), ("ppl", "folk"), ("prob", "likely"), ("tho", "though"),
            ("wts", "I am selling"), ("wtb", "I am buying"), ("gp", "coins"), ("noob", "greenhorn"), ("lol", ""), ("im", "I am"), ("ok", "very well"),
            ("hi", "well met"), ("hey", "well met"), ("yo", "hail"), ("thx", "my thanks"), ("np", "it was nothing"), ("brb", "I shall return shortly")
        };
        static readonly string[] Flourish = { "Hail, friends. ", "By the old roads, ", "Hear me! ", "", "", "", "" };

        /// <summary>The same message, spoken in character (roleplaying worlds): no slang or emotes, proper sentences.</summary>
        public static string InCharacter(string text, Rng rng)
        {
            var s = (text ?? "").Replace(" :)", "").Replace(" :D", "").Replace(" xD", "").Replace(" ^^", "").Replace(" :P", "").Replace("o/", "").Trim();
            foreach (var (from, to) in Speech) s = ReplaceWord(s, from, to);
            s = s.Replace("  ", " ").Trim();
            if (s.Length == 0) return "Well met.";
            s = char.ToUpperInvariant(s[0]) + s.Substring(1);
            if (!s.EndsWith(".") && !s.EndsWith("!") && !s.EndsWith("?")) s += ".";
            var f = Flourish[rng.Range(0, Flourish.Length)];
            if (f.Length > 0 && s.Length < 60) s = f + (f.EndsWith(", ") && !s.StartsWith("I ") ? char.ToLowerInvariant(s[0]) + s.Substring(1) : s);
            return s;
        }

        static string ReplaceWord(string s, string from, string to)
        {
            int idx = 0;
            var sb = new StringBuilder();
            while (true)
            {
                int i = s.IndexOf(from, idx, System.StringComparison.OrdinalIgnoreCase);
                if (i < 0) { sb.Append(s, idx, s.Length - idx); break; }
                bool startOk = i == 0 || !char.IsLetter(s[i - 1]);
                bool endOk = i + from.Length >= s.Length || !char.IsLetter(s[i + from.Length]);
                sb.Append(s, idx, i - idx);
                sb.Append(startOk && endOk ? to : s.Substring(i, from.Length));
                idx = i + from.Length;
            }
            return sb.ToString();
        }

        static string Typo(string s, Rng rng)
        {
            if (s.Length < 6) return s;
            var chars = s.ToCharArray();
            int i = rng.Range(1, chars.Length - 2);
            if (!char.IsLetter(chars[i]) || !char.IsLetter(chars[i + 1])) return s;
            int kind = rng.Range(0, 3);
            if (kind == 0) { var t = chars[i]; chars[i] = chars[i + 1]; chars[i + 1] = t; return new string(chars); }
            if (kind == 1) return s.Remove(i, 1);
            return s.Insert(i, chars[i].ToString());
        }

        public static string Pick(Rng rng, IList<string> options) => options[rng.Range(0, options.Count)];
    }
}
