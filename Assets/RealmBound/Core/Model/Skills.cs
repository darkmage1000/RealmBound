using System;
using System.Collections.Generic;

namespace RealmBound.Core.Model
{
    /// <summary>
    /// RealmBound's experience curve: each level needs ~10% more than the last, scaled so level 99 takes
    /// 13,034,431 xp — the same total effort as RuneScape (92 is roughly half-way to 99, as players expect).
    /// </summary>
    public static class XpTable
    {
        public const int MaxLevel = 99;
        /// <summary>Ratio between this curve and the 0.1.x curve (used to migrate old saves).</summary>
        public const double LegacyCurveRatio = 114.45824079336158 / 75.0;
        static readonly long[] _xp = Build();

        static long[] Build()
        {
            var t = new long[MaxLevel + 2];
            const double Base = 114.45824079336158;   // => XpForLevel(99) == 13,034,431
            for (int l = 1; l <= MaxLevel + 1; l++) t[l] = (long)Math.Round(Base * (Math.Pow(1.1, l - 1) - 1) / 0.1);
            return t;
        }

        /// <summary>Converts xp earned on the 0.1.x curve to this curve, keeping the level and the progress into it.</summary>
        public static long FromLegacy(long xp)
        {
            long Old(int l) => (long)Math.Round(75.0 * (Math.Pow(1.1, Math.Max(1, Math.Min(MaxLevel, l)) - 1) - 1) / 0.1);
            int lvl = 1;
            while (lvl < MaxLevel && Old(lvl + 1) <= xp) lvl++;
            if (lvl >= MaxLevel) return Math.Min(200_000_000, (long)Math.Ceiling(xp * LegacyCurveRatio));
            double frac = (xp - Old(lvl)) / (double)Math.Max(1, Old(lvl + 1) - Old(lvl));
            return Math.Min(XpForLevel(lvl + 1) - 1, XpForLevel(lvl) + (long)(frac * (XpForLevel(lvl + 1) - XpForLevel(lvl))));
        }

        public static long XpForLevel(int level) => _xp[Math.Max(1, Math.Min(MaxLevel, level))];

        public static int LevelForXp(long xp)
        {
            int lo = 1, hi = MaxLevel;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (_xp[mid] <= xp) lo = mid; else hi = mid - 1; }
            return lo;
        }

        public static float ProgressToNext(long xp)
        {
            int l = LevelForXp(xp);
            if (l >= MaxLevel) return 1f;
            long a = _xp[l], b = _xp[l + 1];
            return (float)(xp - a) / Math.Max(1, b - a);
        }
    }

    public static class SkillIds
    {
        public const string Attack = "attack", Strength = "strength", Defense = "defense", Constitution = "constitution",
            Ranged = "ranged", Magic = "magic", Mining = "mining", Woodcutting = "woodcutting", Fishing = "fishing",
            Smithing = "smithing", Cooking = "cooking", Crafting = "crafting", Fletching = "fletching";

        public static readonly string[] Combat = { Attack, Strength, Defense, Constitution, Ranged, Magic };
    }

    public class SkillSet
    {
        public Dictionary<string, long> Xp = new Dictionary<string, long>();

        public long GetXp(string s) => Xp.TryGetValue(s, out var v) ? v : 0;
        public int Level(string s) => XpTable.LevelForXp(GetXp(s));

        /// <summary>Returns the number of levels gained.</summary>
        public int AddXp(string s, long amount)
        {
            int before = Level(s);
            long v = GetXp(s) + amount;
            Xp[s] = Math.Min(v, 200_000_000);
            return Level(s) - before;
        }

        public int Total(IEnumerable<string> skills)
        {
            int t = 0; foreach (var s in skills) t += Level(s); return t;
        }

        public long TotalXp() { long t = 0; foreach (var v in Xp.Values) t += v; return t; }

        public int CombatLevel()
        {
            double b = 0.25 * (Level(SkillIds.Defense) + Level(SkillIds.Constitution));
            double melee = 0.325 * (Level(SkillIds.Attack) + Level(SkillIds.Strength));
            double rng = 0.325 * Math.Floor(Level(SkillIds.Ranged) * 1.5);
            double mag = 0.325 * Math.Floor(Level(SkillIds.Magic) * 1.5);
            return (int)(b + Math.Max(melee, Math.Max(rng, mag)));
        }
    }
}
