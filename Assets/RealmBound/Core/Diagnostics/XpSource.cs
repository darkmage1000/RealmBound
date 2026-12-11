using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Model;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>Validation only (HeadlessSim --xp-why): which goal each skill's XP was earned under (a smithing goal, a quest, earning coins...).</summary>
    public static class XpSource
    {
        public static bool Enabled;
        static readonly Dictionary<string, Dictionary<string, double>> _xp = new Dictionary<string, Dictionary<string, double>>();

        public static void Note(Adventurer a, string skill, double xp)
        {
            if (!Enabled || a.IsHuman) return;
            var g = a.Current;
            string why = g == null ? "no goal" : g.Kind == GoalKind.ReachLevel && (g.Reason ?? "").StartsWith("has ") ? (g.Skill == skill ? "haul goal" : g.Skill + " haul") : g.Kind == GoalKind.ReachLevel ? (g.Skill == skill ? "own skill goal" : g.Skill + " goal") : g.Kind.ToString();
            if (!_xp.TryGetValue(skill, out var d)) _xp[skill] = d = new Dictionary<string, double>();
            d.TryGetValue(why, out var v); d[why] = v + xp;
        }

        public static IEnumerable<string> Report() =>
            _xp.OrderByDescending(kv => kv.Value.Values.Sum()).Select(kv =>
            {
                double tot = kv.Value.Values.Sum();
                return $"  {kv.Key} {tot / 1000:N0}k: " + string.Join(", ", kv.Value.OrderByDescending(x => x.Value).Take(6).Select(x => $"{x.Key} {100 * x.Value / tot:0}%"));
            });
    }
}
