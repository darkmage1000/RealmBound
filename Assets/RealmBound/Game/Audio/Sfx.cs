using System.Collections.Generic;
using UnityEngine;

namespace RealmBound.Game.Audio
{
    /// <summary>All sound is synthesised at startup: no audio files. Includes a gentle original ambient score.</summary>
    public class Sfx : MonoBehaviour
    {
        static Sfx _i;
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        AudioSource _ui, _music, _ambient;
        public static float SfxVolume = 0.7f, MusicVolume = 0.35f;
        const int Rate = 22050;

        public static void Ensure()
        {
            if (_i != null) return;
            var go = new GameObject("Audio");
            DontDestroyOnLoad(go);
            _i = go.AddComponent<Sfx>();
            _i.Build();
        }

        public static void Play(string id, float vol = 1f, float pitch = 1f)
        {
            if (_i == null || !_i._clips.TryGetValue(id, out var c)) return;
            _i._ui.pitch = pitch * Random.Range(0.95f, 1.05f);
            _i._ui.PlayOneShot(c, vol * SfxVolume);
        }

        public static void PlayAt(string id, Vector3 pos, float vol = 1f)
        {
            if (_i == null || !_i._clips.TryGetValue(id, out var c)) return;
            AudioSource.PlayClipAtPoint(c, pos, vol * SfxVolume);
        }

        public static void SetMusic(bool on) { if (_i && _i._music) { if (on && !_i._music.isPlaying) _i._music.Play(); if (!on) _i._music.Stop(); } }

        void Update()
        {
            if (_music) _music.volume = MusicVolume;
            if (_ambient) _ambient.volume = SfxVolume * 0.15f;
        }

        void Build()
        {
            _ui = gameObject.AddComponent<AudioSource>();
            _clips["click"] = Tone(0.05f, 880, 0, 0.3f, 0, 0.02f);
            _clips["mine"] = Clink(1800, 0.18f);
            _clips["chop"] = Thud(0.16f, 180);
            _clips["splash"] = Noise(0.35f, 0.4f, 0.2f);
            _clips["hit"] = Thud(0.12f, 120, 0.6f);
            _clips["miss"] = Noise(0.12f, 0.25f, 0.6f);
            _clips["eat"] = Noise(0.2f, 0.25f, 0.9f);
            _clips["coins"] = Clink(2600, 0.25f);
            _clips["smith"] = Clink(1200, 0.3f);
            _clips["fire"] = Noise(0.4f, 0.2f, 0.3f);
            _clips["levelup"] = Arp(new[] { 523f, 659f, 784f, 1046f }, 0.12f);
            _clips["quest"] = Arp(new[] { 392f, 523f, 659f, 784f, 1046f, 1318f }, 0.16f);
            _clips["death"] = Arp(new[] { 392f, 330f, 262f, 196f }, 0.22f);
            _clips["pm"] = Arp(new[] { 784f, 1046f }, 0.08f);
            _music = gameObject.AddComponent<AudioSource>();
            _music.clip = Score(); _music.loop = true; _music.volume = MusicVolume; _music.Play();
            _ambient = gameObject.AddComponent<AudioSource>();
            _ambient.clip = Birds(); _ambient.loop = true; _ambient.Play();
        }

        static AudioClip Make(string name, float[] d) { var c = AudioClip.Create(name, d.Length, 1, Rate, false); c.SetData(d, 0); return c; }

        static AudioClip Tone(float len, float f0, float f1, float vol, float noise, float attack)
        {
            int n = (int)(len * Rate); var d = new float[n]; float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n, f = Mathf.Lerp(f0, f1 > 0 ? f1 : f0, t);
                ph += f / Rate;
                float env = Mathf.Min(1, (i / (float)Rate) / Mathf.Max(0.001f, attack)) * (1 - t);
                d[i] = (Mathf.Sin(ph * 2 * Mathf.PI) + (Random.value - 0.5f) * noise) * env * vol;
            }
            return Make("tone", d);
        }

        static AudioClip Clink(float f, float len)
        {
            int n = (int)(len * Rate); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, e = Mathf.Exp(-t * 28);
                d[i] = (Mathf.Sin(t * f * 6.283f) * 0.5f + Mathf.Sin(t * f * 2.76f * 6.283f) * 0.3f + Mathf.Sin(t * f * 5.4f * 6.283f) * 0.15f) * e * 0.5f;
            }
            return Make("clink", d);
        }

        static AudioClip Thud(float len, float f, float noise = 0.4f)
        {
            int n = (int)(len * Rate); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, e = Mathf.Exp(-t * 25);
                d[i] = (Mathf.Sin(t * f * 6.283f * (1 - t * 2)) + (Random.value - 0.5f) * noise) * e * 0.7f;
            }
            return Make("thud", d);
        }

        static AudioClip Noise(float len, float vol, float bright)
        {
            int n = (int)(len * Rate); var d = new float[n]; float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                lp = Mathf.Lerp(lp, Random.value - 0.5f, bright);
                d[i] = lp * vol * Mathf.Sin(t * Mathf.PI) * 2;
            }
            return Make("noise", d);
        }

        static AudioClip Arp(float[] notes, float step)
        {
            int per = (int)(step * Rate), n = per * notes.Length + Rate / 2; var d = new float[n];
            for (int k = 0; k < notes.Length; k++)
                for (int i = 0; i < Rate * 0.6f && k * per + i < n; i++)
                {
                    float t = i / (float)Rate, e = Mathf.Exp(-t * 6);
                    d[k * per + i] += (Mathf.Sin(t * notes[k] * 6.283f) * 0.6f + Mathf.Sin(t * notes[k] * 2 * 6.283f) * 0.2f) * e * 0.35f;
                }
            return Make("arp", d);
        }

        /// <summary>A slow, original pastoral loop: I–vi–IV–V in D with a wandering pentatonic melody.</summary>
        static AudioClip Score()
        {
            float bpm = 72, beat = 60f / bpm;
            int bars = 16; float len = bars * 4 * beat;
            int n = (int)(len * Rate); var d = new float[n];
            float[][] chords = { new[] { 146.8f, 185f, 220f }, new[] { 123.5f, 146.8f, 185f }, new[] { 98f, 123.5f, 146.8f }, new[] { 110f, 138.6f, 164.8f } };
            float[] scale = { 293.7f, 329.6f, 370f, 440f, 493.9f, 587.3f, 659.3f };
            var rnd = new System.Random(42);
            for (int bar = 0; bar < bars; bar++)
            {
                var ch = chords[bar % 4];
                int s0 = (int)(bar * 4 * beat * Rate), s1 = (int)((bar + 1) * 4 * beat * Rate);
                for (int i = s0; i < s1 && i < n; i++)
                {
                    float t = (i - s0) / (float)Rate, e = Mathf.Min(1, t * 2) * Mathf.Exp(-t * 0.35f);
                    float v = 0; foreach (var f in ch) v += Mathf.Sin(i / (float)Rate * f * 6.283f) * 0.06f + Mathf.Sin(i / (float)Rate * f * 2.001f * 6.283f) * 0.015f;
                    d[i] += v * e;
                }
                int deg = rnd.Next(0, 5);
                for (int b = 0; b < 4; b++)
                {
                    if (rnd.NextDouble() < 0.3) continue;
                    deg = Mathf.Clamp(deg + rnd.Next(-2, 3), 0, scale.Length - 1);
                    float f = scale[deg];
                    int ns = (int)((bar * 4 + b) * beat * Rate), dur = (int)(beat * (rnd.NextDouble() < 0.3 ? 2 : 1) * Rate);
                    for (int i = 0; i < dur && ns + i < n; i++)
                    {
                        float t = i / (float)Rate, e = Mathf.Min(1, t * 30) * Mathf.Exp(-t * 2.2f);
                        d[ns + i] += (Mathf.Sin(t * f * 6.283f) * 0.08f + Mathf.Sin(t * f * 3 * 6.283f) * 0.012f) * e;
                    }
                }
            }
            for (int i = 0; i < 2000; i++) { d[i] *= i / 2000f; d[n - 1 - i] *= i / 2000f; }
            return Make("score", d);
        }

        static AudioClip Birds()
        {
            // a long, sparse loop: an occasional call over the breeze (a few a minute), not constant chirping
            int n = Rate * 45; var d = new float[n]; var rnd = new System.Random(7); float lp = 0;
            for (int i = 0; i < n; i++) { lp = Mathf.Lerp(lp, (float)rnd.NextDouble() - 0.5f, 0.02f); d[i] = lp * 0.3f; }  // breeze
            const int calls = 5;
            for (int k = 0; k < calls; k++)
            {
                // spread through the loop with some jitter, so calls never bunch up
                int slot = n / calls, s = k * slot + rnd.Next(0, slot - Rate); float f = 2500 + (float)rnd.NextDouble() * 2000;
                int chirps = 2 + rnd.Next(0, 2);
                for (int c = 0; c < chirps; c++)
                    for (int i = 0; i < Rate / 10; i++)
                    {
                        float t = i / (float)Rate; int idx = s + c * Rate / 7 + i; if (idx >= n) break;
                        d[idx] += Mathf.Sin(t * (f + Mathf.Sin(t * 60) * 400) * 6.283f) * Mathf.Sin(t / 0.1f * Mathf.PI) * 0.08f;
                    }
            }
            return Make("birds", d);
        }
    }
}
