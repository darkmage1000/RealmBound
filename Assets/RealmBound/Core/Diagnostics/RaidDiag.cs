using System.Collections.Generic;
using System.Linq;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>Developer counters for why raid parties fail to gather (HeadlessSim --raid-diag). Off by default.</summary>
    public static class RaidDiag
    {
        public static bool Enabled;
        static readonly Dictionary<string, int> _n = new Dictionary<string, int>();
        static readonly List<string> _samples = new List<string>();
        public static void Note(string key) { if (!Enabled) return; _n.TryGetValue(key, out var c); _n[key] = c + 1; }
        public static void Sample(string s) { if (Enabled && _samples.Count < 12) _samples.Add(s); }
        public static string Report() => string.Join(System.Environment.NewLine + System.Environment.NewLine, _samples) + System.Environment.NewLine
            + string.Join(System.Environment.NewLine, _n.OrderByDescending(kv => kv.Value).Select(kv => $"  {kv.Value,6}  {kv.Key}"));
    }
}
