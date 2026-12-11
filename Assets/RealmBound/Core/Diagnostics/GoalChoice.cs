using System.Collections.Generic;
using System.Linq;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>
    /// Developer counters for how AI pick goals (HeadlessSim --time-use). Off by default. Per goal kind: how often it was offered,
    /// its share of the pick weight, and how often it was chosen; plus the reasons quest goals were chosen.
    /// </summary>
    public static class GoalChoice
    {
        public static bool Enabled;
        class K { public long Offered, Chosen; public double Weight, BestScore; }
        static readonly Dictionary<string, K> _k = new Dictionary<string, K>();
        static readonly Dictionary<string, long> _why = new Dictionary<string, long>();
        static long _choices;

        public static void Note(IList<(string kind, float score, float weight, string why)> cands, int pick)
        {
            if (!Enabled) return;
            _choices++;
            double total = cands.Sum(c => (double)c.weight);
            if (total <= 0) return;
            var bestByKind = new Dictionary<string, float>();
            foreach (var c in cands)
            {
                if (!_k.TryGetValue(c.kind, out var k)) _k[c.kind] = k = new K();
                k.Offered++;
                k.Weight += c.weight / total;
                if (!bestByKind.TryGetValue(c.kind, out var b) || c.score > b) bestByKind[c.kind] = c.score;
            }
            foreach (var kv in bestByKind) _k[kv.Key].BestScore += kv.Value;
            var ch = cands[pick];
            _k[ch.kind].Chosen++;
            string w = ch.kind + ": " + System.Text.RegularExpressions.Regex.Replace(ch.why ?? "", @"\d[\d,]*", "#");
            if (w.Length > 70) w = w.Substring(0, 70);
            _why.TryGetValue(w, out var n); _why[w] = n + 1;
        }

        public static IEnumerable<string> Report()
        {
            yield return $"Goal choices: {_choices:N0}. Per kind: offered per choice, share of the pick weight, chosen share";
            foreach (var kv in _k.OrderByDescending(kv => kv.Value.Chosen))
            {
                var k = kv.Value;
                int seen = (int)System.Math.Max(1, k.Offered);
                yield return $"  {kv.Key,-14} offered {k.Offered / (double)System.Math.Max(1, _choices),6:0.0}  weight {100 * k.Weight / System.Math.Max(1, _choices),5:0.0}%  chosen {100.0 * k.Chosen / System.Math.Max(1, _choices),5:0.0}%";
            }
            yield return "  top reasons chosen: " + string.Join(" | ", _why.OrderByDescending(kv => kv.Value).Take(14).Select(kv => $"{kv.Value} {kv.Key}"));
        }

        // ---- trips: every walk an AI starts, by goal kind and what for ----
        class T { public long Trips, Ticks; }
        static readonly Dictionary<string, T> _trips = new Dictionary<string, T>();
        static readonly Dictionary<string, T> _tripWhy = new Dictionary<string, T>();
        public static void Trip(string goalKind, string reason, long ticks)
        {
            if (!Enabled) return;
            Add(_trips, goalKind ?? "none", ticks);
            string r = System.Text.RegularExpressions.Regex.Replace(reason ?? "", @"\d[\d,]*", "#");
            if (r.StartsWith("banking: ")) r = "banking: " + (r.Length > 40 ? r.Substring(9, 31) : r.Substring(9));
            else if (r.Length > 40) r = r.Substring(0, 40);
            Add(_tripWhy, (goalKind ?? "none") + " / " + r, ticks);
        }
        static void Add(Dictionary<string, T> d, string key, long ticks) { if (!d.TryGetValue(key, out var t)) d[key] = t = new T(); t.Trips++; t.Ticks += ticks; }

        public static IEnumerable<string> TripReport(double ticksPerMinute)
        {
            long all = System.Math.Max(1, _trips.Values.Sum(t => t.Ticks));
            yield return $"Trips started: {_trips.Values.Sum(t => t.Trips):N0}, {all / ticksPerMinute / 60:N0} walking hours. By goal kind (share of walking time, trips, avg minutes):";
            foreach (var kv in _trips.OrderByDescending(kv => kv.Value.Ticks))
                yield return $"  {kv.Key,-14} {100.0 * kv.Value.Ticks / all,5:0.0}%  {kv.Value.Trips,8:N0} trips  avg {kv.Value.Ticks / ticksPerMinute / System.Math.Max(1, kv.Value.Trips),5:0.0} min";
            yield return "  top trip reasons (share of walking time, trips, avg min):";
            foreach (var kv in _tripWhy.OrderByDescending(kv => kv.Value.Ticks).Take(30))
                yield return $"    {100.0 * kv.Value.Ticks / all,5:0.0}%  {kv.Value.Trips,7:N0}  {kv.Value.Ticks / ticksPerMinute / System.Math.Max(1, kv.Value.Trips),5:0.0}  {kv.Key}";
        }

        /// <summary>Goal choices noted, and how many options of a kind they offered in all.</summary>
        public static long Choices => _choices;
        public static long Offered(string kind) => _k.TryGetValue(kind, out var k) ? k.Offered : 0;
        /// <summary>Trips started whose reason (after "goal kind / ") passes the test.</summary>
        public static long TripsWhere(System.Func<string, bool> reason) => _tripWhy.Where(kv => reason(kv.Key.Substring(kv.Key.IndexOf(" / ") + 3))).Sum(kv => kv.Value.Trips);

        public static void Reset() { _k.Clear(); _why.Clear(); _choices = 0; _trips.Clear(); _tripWhy.Clear(); }
    }
}
