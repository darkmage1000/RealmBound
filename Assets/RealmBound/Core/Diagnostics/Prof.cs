using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>Tiny section profiler for the simulation (enabled by the headless runner and the dashboard).</summary>
    public static class Prof
    {
        public static bool Enabled;
        static readonly Dictionary<string, long> _ticks = new Dictionary<string, long>();
        static readonly Dictionary<string, long> _calls = new Dictionary<string, long>();

        public static long Begin() => Enabled ? Stopwatch.GetTimestamp() : 0;

        public static void End(string key, long start)
        {
            if (!Enabled) return;
            long d = Stopwatch.GetTimestamp() - start;
            _ticks[key] = (_ticks.TryGetValue(key, out var t) ? t : 0) + d;
            _calls[key] = (_calls.TryGetValue(key, out var c) ? c : 0) + 1;
        }

        public static string Report()
        {
            return string.Join("\n", _ticks.OrderByDescending(kv => kv.Value).Select(kv =>
                $"  {kv.Key,-22} {kv.Value * 1000.0 / Stopwatch.Frequency,9:0} ms  {_calls[kv.Key],10:N0} calls  {kv.Value * 1000000.0 / Stopwatch.Frequency / _calls[kv.Key],8:0.0} us/call"));
        }

        static readonly Dictionary<string, int> _tally = new Dictionary<string, int>();
        public static void Tally(string key) { if (Enabled) _tally[key] = (_tally.TryGetValue(key, out var c) ? c : 0) + 1; }
        public static string TallyReport(int top = 12) => string.Join("\n", _tally.OrderByDescending(kv => kv.Value).Take(top).Select(kv => $"  {kv.Value,8:N0}  {kv.Key}"));

        public static void Reset() { _ticks.Clear(); _calls.Clear(); _tally.Clear(); }
    }
}
