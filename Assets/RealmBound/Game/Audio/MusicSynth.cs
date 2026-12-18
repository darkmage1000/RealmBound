using System;
using System.Collections.Generic;

namespace RealmBound.Game.Audio
{
    /// <summary>
    /// Composes the game's original music in code (no audio files). A <see cref="Theme"/> sets the key, scale, chord
    /// progression, tempo, lead instrument and drums; <see cref="Render"/> turns it into samples. Pure maths and
    /// System.Random only, so it is safe to run on a worker thread.
    /// </summary>
    public static class MusicSynth
    {
        public const int Rate = 22050;

        public enum Voice { Sine, Bell, Pluck, Reed, Brass, Harp }
        public enum Drums { None, Soft, March, War, Heartbeat }

        public class Theme
        {
            public string Id;
            public float Root = 146.8f;            // the key's tonic (Hz), around D3
            public int[] Scale = Major;            // semitones above the root
            public int[] Chords = { 0, 5, 3, 4 };  // scale degrees, one per bar (the loop repeats them)
            public float Bpm = 72;
            public int Beats = 4;                  // beats per bar
            public int Bars = 16;
            public Voice Lead = Voice.Sine, Pad = Voice.Sine;
            public Drums Rhythm = Drums.None;
            public float Density = 0.7f;           // chance a beat has a melody note
            public float LeadOctave = 2f;          // melody pitch relative to the root
            public bool Bass = true;
            public bool Drone;                     // a held low root under everything (dungeons)
            public int Seed = 42;
            public float PadGain = 1f, LeadGain = 1f;
        }

        public static readonly int[] Major = { 0, 2, 4, 5, 7, 9, 11 };
        public static readonly int[] Minor = { 0, 2, 3, 5, 7, 8, 10 };
        public static readonly int[] Dorian = { 0, 2, 3, 5, 7, 9, 10 };
        public static readonly int[] Mixolydian = { 0, 2, 4, 5, 7, 9, 10 };
        public static readonly int[] Lydian = { 0, 2, 4, 6, 7, 9, 11 };
        public static readonly int[] Phrygian = { 0, 1, 3, 5, 7, 8, 10 };
        public static readonly int[] Hijaz = { 0, 1, 4, 5, 7, 8, 10 };
        public static readonly int[] HarmonicMinor = { 0, 2, 3, 5, 7, 8, 11 };

        // ---------------- the themes ----------------
        /// <summary>The open world: the original slow pastoral loop (I–vi–IV–V in D).</summary>
        public static readonly Theme Wilds = new Theme { Id = "wilds", Root = 146.8f, Scale = Major, Chords = new[] { 0, 5, 3, 4 }, Bpm = 72, Lead = Voice.Sine, Density = 0.7f, Seed = 42 };

        /// <summary>Highcrown, the royal capital: stately and bright, brass over a slow march.</summary>
        public static readonly Theme Highcrown = new Theme { Id = "highcrown", Root = 130.8f, Scale = Major, Chords = new[] { 0, 3, 4, 0, 5, 3, 1, 4 }, Bpm = 84, Lead = Voice.Brass, Pad = Voice.Reed, Rhythm = Drums.March, Density = 0.75f, Seed = 11, PadGain = 0.8f };

        /// <summary>Rimehold, in the frozen north: slow Dorian bells, cold and spacious.</summary>
        public static readonly Theme Rimehold = new Theme { Id = "rimehold", Root = 138.6f, Scale = Dorian, Chords = new[] { 0, 0, 6, 3, 0, 4, 6, 3 }, Bpm = 60, Lead = Voice.Bell, Pad = Voice.Sine, Rhythm = Drums.None, Density = 0.45f, LeadOctave = 4f, Seed = 23 };

        /// <summary>Corvane, the Sunfall port: a lively Mixolydian lute tune in three.</summary>
        public static readonly Theme Corvane = new Theme { Id = "corvane", Root = 164.8f, Scale = Mixolydian, Chords = new[] { 0, 6, 3, 0, 0, 6, 4, 0 }, Bpm = 104, Beats = 3, Bars = 24, Lead = Voice.Pluck, Pad = Voice.Reed, Rhythm = Drums.Soft, Density = 0.85f, Seed = 37, PadGain = 0.7f };

        /// <summary>Goldhallow, the jewellers' city: shimmering Lydian harp arpeggios.</summary>
        public static readonly Theme Goldhallow = new Theme { Id = "goldhallow", Root = 155.6f, Scale = Lydian, Chords = new[] { 0, 1, 4, 0, 5, 1, 3, 4 }, Bpm = 76, Lead = Voice.Harp, Pad = Voice.Sine, Rhythm = Drums.Soft, Density = 0.9f, LeadOctave = 4f, Seed = 53 };

        /// <summary>Zarathel, the Glass City: a winding reed melody over plucked strings, swaying and warm.</summary>
        public static readonly Theme Zarathel = new Theme { Id = "zarathel", Root = 146.8f, Scale = Hijaz, Chords = new[] { 0, 0, 1, 0, 3, 1, 6, 0 }, Bpm = 88, Beats = 4, Lead = Voice.Reed, Pad = Voice.Pluck, Rhythm = Drums.Soft, Density = 0.8f, Seed = 67, PadGain = 0.7f, LeadGain = 0.8f };

        /// <summary>Dungeons, barrows and underground halls: a low drone, Phrygian, slow and sparse.</summary>
        public static readonly Theme Dungeon = new Theme { Id = "dungeon", Root = 110f, Scale = Phrygian, Chords = new[] { 0, 1, 0, 6, 0, 1, 5, 6 }, Bpm = 52, Lead = Voice.Bell, Pad = Voice.Reed, Rhythm = Drums.Heartbeat, Density = 0.35f, LeadOctave = 2f, Drone = true, Bass = false, Seed = 71, PadGain = 0.7f, LeadGain = 0.8f };

        /// <summary>Bandit and raider camps: tense harmonic minor over war drums.</summary>
        public static readonly Theme Camp = new Theme { Id = "camp", Root = 123.5f, Scale = HarmonicMinor, Chords = new[] { 0, 0, 5, 4, 0, 0, 3, 4 }, Bpm = 96, Lead = Voice.Reed, Pad = Voice.Sine, Rhythm = Drums.War, Density = 0.6f, Seed = 89, PadGain = 0.8f };

        static readonly Dictionary<string, Theme> Named = new Dictionary<string, Theme>
        {
            { Wilds.Id, Wilds }, { Highcrown.Id, Highcrown }, { Rimehold.Id, Rimehold }, { Corvane.Id, Corvane },
            { Goldhallow.Id, Goldhallow }, { Zarathel.Id, Zarathel }, { Dungeon.Id, Dungeon }, { Camp.Id, Camp },
        };

        /// <summary>A theme by id. A city with no theme of its own ("city:&lt;plaza id&gt;") gets one made from its name,
        /// so a new city has a tune of its own without anyone writing one.</summary>
        public static Theme Get(string id)
        {
            if (Named.TryGetValue(id, out var t)) return t;
            if (id == Soundscape.Boss || id == Soundscape.DelveBoss) return Camp;
            if (id == Soundscape.Title) return Highcrown;   // the launcher has a recorded theme; without it, the capital's   // boss fights have a recorded theme; without it, the camp's war drums
            int h = StableHash(id);
            var r = new Random(h);
            int[][] modes = { Major, Dorian, Mixolydian, Lydian, Minor };
            Voice[] leads = { Voice.Bell, Voice.Pluck, Voice.Reed, Voice.Brass, Voice.Harp };
            int[][] progs = { new[] { 0, 3, 4, 0 }, new[] { 0, 5, 3, 4 }, new[] { 0, 6, 3, 0 }, new[] { 0, 4, 5, 3 } };
            return new Theme
            {
                Id = id, Root = 130.8f * (float)Math.Pow(2, r.Next(0, 7) / 12.0), Scale = modes[r.Next(modes.Length)], Chords = progs[r.Next(progs.Length)],
                Bpm = 64 + r.Next(0, 36), Beats = r.NextDouble() < 0.3 ? 3 : 4, Lead = leads[r.Next(leads.Length)], Rhythm = r.NextDouble() < 0.5 ? Drums.Soft : Drums.None,
                Density = 0.6f + (float)r.NextDouble() * 0.3f, Seed = h,
            };
        }

        public static int StableHash(string s) { unchecked { int h = 23; foreach (char c in s) h = h * 31 + c; return h & 0x7fffffff; } }

        // ---------------- rendering ----------------
        static float Hz(Theme th, int degree, float octave)
        {
            int n = th.Scale.Length, oct = (int)Math.Floor(degree / (double)n), d = ((degree % n) + n) % n;
            return th.Root * octave * (float)Math.Pow(2, oct + th.Scale[d] / 12.0);
        }

        static float Tone(Voice v, float f, float t)
        {
            const float Tau = 6.2831853f;
            switch (v)
            {
                case Voice.Bell:
                    return (float)(Math.Sin(Tau * f * t + 2.2 * Math.Exp(-3 * t) * Math.Sin(Tau * f * 3.5f * t)) * Math.Exp(-2.2 * t));
                case Voice.Pluck:
                {
                    double s = 0; for (int k = 1; k <= 5; k++) s += Math.Sin(Tau * f * k * t) / k * Math.Exp(-t * (2.5 + k * 2.0));
                    return (float)s;
                }
                case Voice.Harp:
                {
                    double s = 0; for (int k = 1; k <= 4; k++) s += Math.Sin(Tau * f * k * t) / (k * k) * Math.Exp(-t * (1.2 + k * 0.8));
                    return (float)s;
                }
                case Voice.Reed:
                    return (float)((Math.Sin(Tau * f * t) + 0.33 * Math.Sin(Tau * f * 3 * t) + 0.18 * Math.Sin(Tau * f * 5 * t)) * 0.75);
                case Voice.Brass:
                {
                    double s = 0; for (int k = 1; k <= 6; k++) s += Math.Sin(Tau * f * k * t) / k;
                    return (float)(s * 0.55);
                }
                default:
                    return (float)Math.Sin(Tau * f * t);
            }
        }

        /// <summary>The whole theme as one seamless loop, peak-normalised so every theme plays at the same loudness.</summary>
        public static float[] Render(Theme th)
        {
            float beat = 60f / th.Bpm;
            int barLen = (int)(th.Beats * beat * Rate), n = barLen * th.Bars;
            var d = new float[n];
            var rnd = new Random(th.Seed);
            bool sustained(Voice v) => v == Voice.Sine || v == Voice.Reed || v == Voice.Brass;

            // drone: the root and its fifth, held, slowly breathing
            if (th.Drone)
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, sw = 0.6f + 0.4f * (float)Math.Sin(t * 0.4);
                    d[i] += (Tone(Voice.Sine, th.Root * 0.5f, t) * 0.07f + Tone(Voice.Sine, th.Root * 0.75f, t) * 0.04f) * sw;
                }

            int deg = rnd.Next(0, 5);
            for (int bar = 0; bar < th.Bars; bar++)
            {
                int chord = th.Chords[bar % th.Chords.Length], s0 = bar * barLen;
                // pad: the chord's triad across the bar
                int[] triad = { chord, chord + 2, chord + 4 };
                for (int i = 0; i < barLen; i++)
                {
                    float t = i / (float)Rate, env = Math.Min(1, t * 2) * (float)Math.Exp(-t * (sustained(th.Pad) ? 0.35 : 1.2));
                    float tt = sustained(th.Pad) ? (s0 + i) / (float)Rate : t;   // held voices keep their phase across bars
                    float v = 0; foreach (var dg in triad) v += Tone(th.Pad, Hz(th, dg, 1f), tt) * 0.05f;
                    d[s0 + i] += v * env * th.PadGain;
                }
                // bass: the root on the first beat (and the middle of a four-beat bar)
                if (th.Bass)
                    for (int b = 0; b < th.Beats; b += th.Beats == 4 ? 2 : 3)
                    {
                        int ns = s0 + (int)(b * beat * Rate), dur = (int)(beat * 1.8f * Rate); float f = Hz(th, chord, 0.5f);
                        for (int i = 0; i < dur && ns + i < n; i++) { float t = i / (float)Rate; d[ns + i] += Tone(Voice.Sine, f, t) * 0.09f * Math.Min(1, t * 40) * (float)Math.Exp(-t * 2.5); }
                    }
                // melody: a walk on the scale that leans toward the chord's notes
                for (int b = 0; b < th.Beats; b++)
                {
                    if (rnd.NextDouble() > th.Density) continue;
                    deg = Math.Max(-2, Math.Min(th.Scale.Length + 2, deg + rnd.Next(-2, 3)));
                    if (b == 0 && rnd.NextDouble() < 0.6) deg = chord + 2 * rnd.Next(0, 3) - (chord > 4 ? th.Scale.Length : 0);
                    bool half = th.Lead == Voice.Harp || th.Lead == Voice.Pluck;   // plucked voices also play off-beats
                    int notes = half && rnd.NextDouble() < 0.5 ? 2 : 1;
                    for (int k = 0; k < notes; k++)
                    {
                        float f = Hz(th, deg + k * 2, th.LeadOctave);
                        int ns = s0 + (int)((b + k * 0.5f) * beat * Rate), dur = (int)(beat * (rnd.NextDouble() < 0.3 ? 2 : 1) * Rate);
                        for (int i = 0; i < dur && ns + i < n; i++)
                        {
                            float t = i / (float)Rate, env = Math.Min(1, t * 30) * (float)Math.Exp(-t * (sustained(th.Lead) ? 2.2 : 0.6));
                            d[ns + i] += Tone(th.Lead, f, t) * 0.08f * env * th.LeadGain;
                        }
                    }
                }
                // drums
                for (int b = 0; b < th.Beats; b++)
                {
                    int ns = s0 + (int)(b * beat * Rate);
                    switch (th.Rhythm)
                    {
                        case Drums.Soft: if (b == 0) Kick(d, ns, 0.10f, 90); else Tick(d, ns, 0.025f, rnd); break;
                        case Drums.March: Kick(d, ns, b % 2 == 0 ? 0.14f : 0.07f, 80); if (b == th.Beats - 1) Kick(d, ns + (int)(beat * 0.5f * Rate), 0.06f, 80); break;
                        case Drums.War: Kick(d, ns, 0.16f, 60); if (b % 2 == 1) Kick(d, ns + (int)(beat * 0.5f * Rate), 0.10f, 70); Tick(d, ns + (int)(beat * 0.5f * Rate), 0.02f, rnd); break;
                        case Drums.Heartbeat: if (b == 0) { Kick(d, ns, 0.12f, 50); Kick(d, ns + (int)(0.28f * Rate), 0.08f, 50); } break;
                    }
                }
            }
            Finish(d, 0.42f);
            return d;
        }

        static void Kick(float[] d, int at, float vol, float f)
        {
            int len = (int)(0.25f * Rate);
            for (int i = 0; i < len && at + i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[at + i] += (float)(Math.Sin(6.2831853 * f * t * (1 - t * 1.5)) * Math.Exp(-t * 18)) * vol;
            }
        }

        static void Tick(float[] d, int at, float vol, Random rnd)
        {
            int len = (int)(0.04f * Rate);
            for (int i = 0; i < len && at + i < d.Length; i++) d[at + i] += ((float)rnd.NextDouble() - 0.5f) * vol * (1 - i / (float)len);
        }

        /// <summary>Scale to a common peak and soften the loop seam.</summary>
        public static void Finish(float[] d, float peak)
        {
            float max = 0.0001f; foreach (var v in d) max = Math.Max(max, Math.Abs(v));
            float g = peak / max; for (int i = 0; i < d.Length; i++) d[i] *= g;
            int fade = Math.Min(2000, d.Length / 4);
            for (int i = 0; i < fade; i++) { d[i] *= i / (float)fade; d[d.Length - 1 - i] *= i / (float)fade; }
        }
    }
}
