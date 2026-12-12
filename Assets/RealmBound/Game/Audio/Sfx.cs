using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace RealmBound.Game.Audio
{
    /// <summary>All sound is synthesised in code: no audio files. Effects are made at startup; music themes (<see cref="MusicSynth"/>)
    /// and background beds (<see cref="AmbientSynth"/>) are made on a worker thread the first time they're needed, then kept.
    /// <see cref="SetScene"/> picks what plays (see <see cref="Soundscape"/>); changes crossfade over a few seconds.</summary>
    public class Sfx : MonoBehaviour
    {
        static Sfx _i;
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        AudioSource _ui;
        readonly AudioSource[] _music = new AudioSource[2], _ambient = new AudioSource[2];
        int _musicCur, _ambientCur;
        float _musicFade = 1, _ambientFade = 1;               // 0→1 as the newer source takes over
        string _musicWant = MusicSynth.Wilds.Id, _ambientWant = "birds", _musicHave, _ambientHave;
        bool _musicOn = true;
        readonly Dictionary<string, AudioClip> _loops = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, Task<float[]>> _building = new Dictionary<string, Task<float[]>>();
        const float FadeSeconds = 3f;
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

        public static void SetMusic(bool on)
        {
            if (!_i) return;
            _i._musicOn = on;
            foreach (var m in _i._music) if (m) { if (!on) m.Stop(); else if (m.clip && !m.isPlaying) m.Play(); }
        }

        /// <summary>What should play now: a music theme id and a background bed (see <see cref="Soundscape.Pick"/>).
        /// Cheap to call every frame; a change crossfades once the new loop is ready.</summary>
        public static void SetScene(string music, string bed)
        {
            if (!_i) return;
            if (!string.IsNullOrEmpty(music)) _i._musicWant = music;
            if (!string.IsNullOrEmpty(bed)) _i._ambientWant = bed;
        }

        /// <summary>The theme and bed playing now (for the dashboard and tests).</summary>
        public static (string music, string bed) Now => _i ? (_i._musicHave, _i._ambientHave) : (null, null);

        void Update()
        {
            // loops built on the worker thread become clips here (clips must be made on the main thread)
            if (_building.Count > 0)
                foreach (var key in new List<string>(_building.Keys))
                {
                    var task = _building[key];
                    if (!task.IsCompleted) continue;
                    _building.Remove(key);
                    if (task.Status == TaskStatus.RanToCompletion) _loops[key] = Make(key, task.Result);
                    else Debug.LogWarning($"[Sfx] could not make {key}: {task.Exception?.GetBaseException().Message}");
                }

            // only when something changes, so a frame with nothing to do allocates nothing
            if (_musicHave != _musicWant && _musicFade >= 1)
            {
                string id = _musicWant;   // copied: the worker must make what was asked for, even if it changes meanwhile
                Switch(_music, ref _musicCur, ref _musicFade, ref _musicHave, "m:", id, () => MusicSynth.Render(MusicSynth.Get(id)), _musicOn);
            }
            if (_ambientHave != _ambientWant && _ambientFade >= 1)
            {
                string id = _ambientWant;
                Switch(_ambient, ref _ambientCur, ref _ambientFade, ref _ambientHave, "a:", id, () => AmbientSynth.Render(id), true);
            }

            _musicFade = Mathf.MoveTowards(_musicFade, 1, Time.unscaledDeltaTime / FadeSeconds);
            _ambientFade = Mathf.MoveTowards(_ambientFade, 1, Time.unscaledDeltaTime / FadeSeconds);
            Mix(_music, _musicCur, _musicFade, MusicVolume);
            Mix(_ambient, _ambientCur, _ambientFade, SfxVolume * 0.15f);
        }

        /// <summary>Start the wanted loop on the idle source once it's ready (asking for it to be made if needed).</summary>
        void Switch(AudioSource[] src, ref int cur, ref float fade, ref string have, string prefix, string id, System.Func<float[]> make, bool play)
        {
            string key = prefix + id;
            if (!_loops.TryGetValue(key, out var clip))
            {
                if (!_building.ContainsKey(key)) _building[key] = Task.Run(make);
                return;                             // keep the current loop until the new one is ready
            }
            int next = have == null ? cur : 1 - cur;
            src[next].clip = clip; src[next].time = 0;
            if (play) src[next].Play();
            if (have != null) { cur = next; fade = 0; } else src[next].volume = 0;
            have = id;
        }

        static void Mix(AudioSource[] src, int cur, float fade, float vol)
        {
            if (src[cur]) src[cur].volume = vol * fade;
            var old = src[1 - cur];
            if (old) { old.volume = vol * (1 - fade); if (fade >= 1 && old.isPlaying) old.Stop(); }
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
            for (int k = 0; k < 2; k++)
            {
                _music[k] = gameObject.AddComponent<AudioSource>(); _music[k].loop = true; _music[k].volume = 0;
                _ambient[k] = gameObject.AddComponent<AudioSource>(); _ambient[k].loop = true; _ambient[k].volume = 0;
            }
            // the open-world music and birdsong are made now, so the game starts with sound; the rest on first need
            _loops["m:" + MusicSynth.Wilds.Id] = Make("m:wilds", MusicSynth.Render(MusicSynth.Wilds));
            _loops["a:birds"] = Make("a:birds", AmbientSynth.Render("birds"));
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
    }
}
