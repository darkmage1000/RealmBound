using System;

namespace RealmBound.Game.Audio
{
    /// <summary>
    /// Background sound beds, made in code: a long loop per kind of place (breeze and birds, a town's murmur, a forest,
    /// water, a mine, mountain wind, night crickets, a cave, a camp's fire). Each is sparse on purpose: a few events a
    /// minute over a quiet bed, never constant noise. Pure maths and System.Random, so it can run on a worker thread.
    /// </summary>
    public static class AmbientSynth
    {
        const int Rate = MusicSynth.Rate;
        const float Tau = 6.2831853f;

        public static readonly string[] Beds = { "birds", "town", "forest", "water", "coast", "mine", "wind", "night", "cave", "camp", "ember" };

        public static float[] Render(string bed)
        {
            var rnd = new Random(MusicSynth.StableHash(bed));
            int n = Rate * 45;
            var d = new float[n];
            switch (bed)
            {
                case "town":
                    Breeze(d, rnd, 0.12f);
                    Murmur(d, rnd, 0.22f);
                    Events(d, rnd, 7, (a, r) => Clink(d, a, 1100 + (float)r.NextDouble() * 500, 0.10f));    // a smith's hammer, far off
                    Events(d, rnd, 3, (a, r) => Chirps(d, a, r, 0.05f));
                    break;
                case "forest":
                    Breeze(d, rnd, 0.22f, 0.05f);   // leaves
                    Events(d, rnd, 6, (a, r) => Chirps(d, a, r, 0.07f));
                    Events(d, rnd, 2, (a, r) => Knocks(d, a, r));                                   // a woodpecker
                    break;
                case "water":
                    Stream(d, rnd, 0.28f);
                    Events(d, rnd, 3, (a, r) => Chirps(d, a, r, 0.05f));
                    break;
                case "coast":
                    Waves(d, rnd, 0.35f);
                    Events(d, rnd, 3, (a, r) => Gull(d, a, r));
                    break;
                case "mine":
                    Rumble(d, rnd, 0.14f);
                    Breeze(d, rnd, 0.10f, 0.01f);
                    Events(d, rnd, 9, (a, r) => Clink(d, a, 1600 + (float)r.NextDouble() * 600, 0.03f));   // picks echoing
                    Events(d, rnd, 3, (a, r) => Drip(d, a, r));
                    break;
                case "wind":
                    Gusts(d, rnd, 0.32f);
                    break;
                case "night":
                    Breeze(d, rnd, 0.08f);
                    Crickets(d, rnd);
                    Events(d, rnd, 2, (a, r) => Owl(d, a));
                    break;
                case "cave":
                    Rumble(d, rnd, 0.20f);
                    Events(d, rnd, 10, (a, r) => Drip(d, a, r));
                    break;
                case "camp":
                    Breeze(d, rnd, 0.10f);
                    Crackle(d, rnd, 0.6f);
                    Events(d, rnd, 5, (a, r) => Clink(d, a, 900 + (float)r.NextDouble() * 400, 0.06f));    // armour and blades
                    break;
                case "ember":
                    Rumble(d, rnd, 0.25f);
                    Crackle(d, rnd, 0.4f);
                    break;
                default:   // birds: the original breeze with a few calls a minute
                    Breeze(d, rnd, 0.3f);
                    Events(d, rnd, 5, (a, r) => Chirps(d, a, r, 0.08f));
                    break;
            }
            Level(d, 0.05f, 0.6f);
            MusicSynth.Finish(d, MaxAbs(d));   // keep the level, just soften the loop seam
            return d;
        }

        /// <summary>Bring a bed to a common average loudness (so a quiet mine and a rushing stream sit at the same volume), without peaks over <paramref name="maxPeak"/>.</summary>
        static void Level(float[] d, float rms, float maxPeak)
        {
            double sum = 0; foreach (var v in d) sum += v * v;
            float now = (float)Math.Sqrt(sum / d.Length), peak = MaxAbs(d);
            if (now <= 0) return;
            float g = Math.Min(rms / now, maxPeak / Math.Max(peak, 1e-6f));
            for (int i = 0; i < d.Length; i++) d[i] *= g;
        }

        static float MaxAbs(float[] d) { float m = 0; foreach (var v in d) m = Math.Max(m, Math.Abs(v)); return m; }

        // ---------------- beds ----------------
        static void Breeze(float[] d, Random r, float vol, float bright = 0.02f)
        {
            float lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                lp += (((float)r.NextDouble() - 0.5f) - lp) * bright;
                float swell = 0.7f + 0.3f * (float)Math.Sin(i / (float)Rate * 0.25f);
                d[i] += lp * vol * swell;
            }
        }

        static void Gusts(float[] d, Random r, float vol)
        {
            float lp = 0, lp2 = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, g = 0.4f + 0.6f * (float)Math.Pow(Math.Max(0, Math.Sin(t * 0.35f) * Math.Sin(t * 0.13f + 1)), 2);
                lp += (((float)r.NextDouble() - 0.5f) - lp) * (0.01f + 0.04f * g);
                lp2 += (lp - lp2) * 0.3f;
                d[i] += lp2 * vol * (0.5f + g);
            }
        }

        static void Murmur(float[] d, Random r, float vol)
        {
            // many voices too far away to make out: band-limited noise with a slow syllable-like flutter
            float lp = 0, hp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                lp += (((float)r.NextDouble() - 0.5f) - lp) * 0.08f;
                hp += (lp - hp) * 0.01f;
                float flutter = 0.6f + 0.4f * (float)(Math.Sin(t * 5.3f) * Math.Sin(t * 3.1f + 2) * Math.Sin(t * 0.21f));
                d[i] += (lp - hp) * vol * flutter;
            }
        }

        static void Stream(float[] d, Random r, float vol)
        {
            float lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                lp += (((float)r.NextDouble() - 0.5f) - lp) * 0.25f;
                float bubble = 0.8f + 0.2f * (float)Math.Sin(i / (float)Rate * 7.0 + Math.Sin(i / (float)Rate * 1.3) * 3);
                d[i] += lp * vol * bubble;
            }
        }

        static void Waves(float[] d, Random r, float vol)
        {
            float lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, wave = (float)Math.Pow(0.5 + 0.5 * Math.Sin(t * Tau / 7.5), 3);   // a wave every 7.5 s
                lp += (((float)r.NextDouble() - 0.5f) - lp) * (0.03f + 0.15f * wave);
                d[i] += lp * vol * (0.25f + wave);
            }
        }

        static void Rumble(float[] d, Random r, float vol)
        {
            float lp = 0;
            for (int i = 0; i < d.Length; i++)
            {
                lp += (((float)r.NextDouble() - 0.5f) - lp) * 0.004f;
                d[i] += lp * vol * 6 + (float)Math.Sin(i / (float)Rate * Tau * 41) * 0.01f;
            }
        }

        static void Crackle(float[] d, Random r, float density)
        {
            Breeze(d, r, 0.08f, 0.15f);   // the fire's hiss
            int pops = (int)(45 * 12 * density);
            for (int k = 0; k < pops; k++)
            {
                int at = r.Next(0, d.Length - Rate / 20); float vol = 0.04f + (float)r.NextDouble() * 0.08f;
                for (int i = 0; i < Rate / 60; i++) d[at + i] += ((float)r.NextDouble() - 0.5f) * vol * (1 - i / (Rate / 60f));
            }
        }

        static void Crickets(float[] d, Random r)
        {
            // two crickets answering each other: short trills of a high tone, pulsed
            for (int c = 0; c < 2; c++)
            {
                float f = 4200 + c * 600 + (float)r.NextDouble() * 300, period = 0.9f + c * 0.35f;
                for (float s = (float)r.NextDouble(); s < d.Length / (float)Rate - 0.3f; s += period + (float)r.NextDouble() * 0.2f)
                {
                    int at = (int)(s * Rate);
                    for (int i = 0; i < Rate * 0.18f && at + i < d.Length; i++)
                    {
                        float t = i / (float)Rate, pulse = Math.Max(0, (float)Math.Sin(t * Tau * 30));
                        d[at + i] += (float)Math.Sin(t * Tau * f) * pulse * 0.025f;
                    }
                }
            }
        }

        // ---------------- events ----------------
        /// <summary>Spread <paramref name="count"/> events through the loop, one per slot with some jitter, so they never bunch up.</summary>
        static void Events(float[] d, Random r, int count, Action<int, Random> make)
        {
            int slot = d.Length / count;
            for (int k = 0; k < count; k++) make(k * slot + r.Next(0, Math.Max(1, slot - Rate * 2)), r);
        }

        static void Chirps(float[] d, int at, Random r, float vol)
        {
            float f = 2500 + (float)r.NextDouble() * 2000; int chirps = 2 + r.Next(0, 2);
            for (int c = 0; c < chirps; c++)
                for (int i = 0; i < Rate / 10; i++)
                {
                    float t = i / (float)Rate; int idx = at + c * Rate / 7 + i; if (idx >= d.Length) return;
                    d[idx] += (float)(Math.Sin(t * (f + Math.Sin(t * 60) * 400) * Tau) * Math.Sin(t / 0.1f * Math.PI)) * vol;
                }
        }

        static void Clink(float[] d, int at, float f, float vol)
        {
            for (int i = 0; i < Rate / 3 && at + i < d.Length; i++)
            {
                float t = i / (float)Rate, e = (float)Math.Exp(-t * 22);
                d[at + i] += (float)(Math.Sin(t * f * Tau) * 0.5 + Math.Sin(t * f * 2.76 * Tau) * 0.3) * e * vol;
            }
        }

        static void Knocks(float[] d, int at, Random r)
        {
            int knocks = 6 + r.Next(0, 6);
            for (int k = 0; k < knocks; k++)
            {
                int s = at + k * Rate / 16;
                for (int i = 0; i < Rate / 40 && s + i < d.Length; i++) { float t = i / (float)Rate; d[s + i] += (float)(Math.Sin(t * Tau * 700) * Math.Exp(-t * 90)) * 0.08f; }
            }
        }

        static void Drip(float[] d, int at, Random r)
        {
            float f = 900 + (float)r.NextDouble() * 900;
            for (int i = 0; i < Rate / 5 && at + i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[at + i] += (float)(Math.Sin(Tau * f * t * (1 + t * 4)) * Math.Exp(-t * 30)) * 0.12f;
            }
        }

        static void Gull(float[] d, int at, Random r)
        {
            int calls = 2 + r.Next(0, 3);
            for (int c = 0; c < calls; c++)
            {
                int s = at + c * Rate * 3 / 10;
                for (int i = 0; i < Rate / 4 && s + i < d.Length; i++)
                {
                    float t = i / (float)Rate, f = 1400 - t * 1800, e = (float)Math.Sin(t / 0.25f * Math.PI);
                    d[s + i] += (float)(Math.Sin(Tau * f * t) + 0.3 * Math.Sin(Tau * f * 2 * t)) * e * 0.05f;
                }
            }
        }

        static void Owl(float[] d, int at)
        {
            foreach (var (off, len) in new[] { (0f, 0.25f), (0.45f, 0.5f) })
            {
                int s = at + (int)(off * Rate);
                for (int i = 0; i < len * Rate && s + i < d.Length; i++)
                {
                    float t = i / (float)Rate, e = (float)Math.Sin(t / len * Math.PI);
                    d[s + i] += (float)Math.Sin(Tau * (380 - t * 40) * t) * e * 0.07f;
                }
            }
        }
    }
}
