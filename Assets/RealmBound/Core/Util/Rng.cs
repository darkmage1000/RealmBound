using System;
using System.Collections.Generic;

namespace RealmBound.Core.Util
{
    /// <summary>Deterministic, serializable RNG (xorshift64*). Same seed = same world on PC and Android.</summary>
    public class Rng
    {
        public ulong State;

        public Rng(ulong seed) { State = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }

        public ulong NextU64()
        {
            ulong x = State;
            x ^= x >> 12; x ^= x << 25; x ^= x >> 27;
            State = x;
            return x * 2685821657736338717UL;
        }

        public double NextDouble() => (NextU64() >> 11) * (1.0 / 9007199254740992.0);
        public float Value() => (float)NextDouble();
        public bool Chance(double p) => NextDouble() < p;

        /// <summary>[min, max) like System.Random.</summary>
        public int Range(int min, int max) => max <= min ? min : min + (int)(NextU64() % (ulong)(max - min));
        public float Range(float min, float max) => min + (float)NextDouble() * (max - min);

        public T Pick<T>(IList<T> list) => list[Range(0, list.Count)];

        public double Gaussian(double mean = 0, double sd = 1)
        {
            double u1 = 1.0 - NextDouble(), u2 = NextDouble();
            return mean + sd * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        }

        /// <summary>Number of Bernoulli(p) attempts until the first success (geometric distribution).</summary>
        public int AttemptsUntilSuccess(double p)
        {
            if (p >= 0.999) return 1;
            if (p <= 0.0001) return 10000;
            double u = 1.0 - NextDouble();
            return Math.Max(1, (int)Math.Ceiling(Math.Log(u) / Math.Log(1 - p)));
        }

        public int WeightedIndex(IList<float> weights)
        {
            float total = 0; foreach (var w in weights) total += Math.Max(0, w);
            if (total <= 0) return Range(0, weights.Count);
            float r = Value() * total;
            for (int i = 0; i < weights.Count; i++) { r -= Math.Max(0, weights[i]); if (r <= 0) return i; }
            return weights.Count - 1;
        }

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--) { int j = Range(0, i + 1); var t = list[i]; list[i] = list[j]; list[j] = t; }
        }
    }

    /// <summary>Min-heap of (tick, id) with lazy deletion — the event scheduler.</summary>
    public class TickHeap
    {
        readonly List<long> _t = new List<long>();
        readonly List<int> _id = new List<int>();
        public int Count => _t.Count;

        public void Push(long tick, int id)
        {
            _t.Add(tick); _id.Add(id);
            int i = _t.Count - 1;
            while (i > 0) { int p = (i - 1) / 2; if (_t[p] <= _t[i]) break; Swap(i, p); i = p; }
        }

        public long PeekTick => _t[0];

        public int Pop(out long tick)
        {
            tick = _t[0]; int id = _id[0];
            int last = _t.Count - 1;
            _t[0] = _t[last]; _id[0] = _id[last]; _t.RemoveAt(last); _id.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, m = i;
                if (l < _t.Count && _t[l] < _t[m]) m = l;
                if (r < _t.Count && _t[r] < _t[m]) m = r;
                if (m == i) break;
                Swap(i, m); i = m;
            }
            return id;
        }

        void Swap(int a, int b)
        {
            var t = _t[a]; _t[a] = _t[b]; _t[b] = t;
            var d = _id[a]; _id[a] = _id[b]; _id[b] = d;
        }

        public void Clear() { _t.Clear(); _id.Clear(); }
    }
}
