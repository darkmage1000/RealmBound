using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace RealmBound.Game.Audio
{
    /// <summary>The game's sound. Effects, background beds and music themes are recorded files made offline with local AI
    /// models (Tools/Audio: MOSS-SoundEffect for effects and beds, ACE-Step for music) in Resources/Audio; anything without a
    /// file falls back to sound made in code: effects at startup, music themes (<see cref="MusicSynth"/>) and beds
    /// (<see cref="AmbientSynth"/>) on a worker thread the first time they're needed. An effect has several takes and a
    /// different one plays each time. <see cref="World"/> plays the sounds of adventurers working and fighting near the
    /// player. <see cref="SetScene"/> picks what plays (see <see cref="Soundscape"/>); changes crossfade over a few seconds.</summary>
    public class Sfx : MonoBehaviour
    {
        static Sfx _i;
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, AudioClip[]> _takes = new Dictionary<string, AudioClip[]>();
        readonly Dictionary<string, int> _lastTake = new Dictionary<string, int>();
        readonly List<AudioSource> _near = new List<AudioSource>();
        float _nearBudget = WorldPerSecond;
        /// <summary>Where the player hears from (the player's character); world sounds fade with distance from here.</summary>
        public static Transform Ear;
        /// <summary>World sounds: heard up to this far, at most this many a second, through this many voices at once.</summary>
        public const float WorldRange = 30f, WorldPerSecond = 6f; const int WorldVoices = 10;
        AudioSource _ui;
        readonly AudioSource[] _music = new AudioSource[2], _ambient = new AudioSource[2];
        int _musicCur, _ambientCur;
        float _musicFade = 1, _ambientFade = 1;               // 0→1 as the newer source takes over
        string _musicWant = Soundscape.Title, _ambientWant = Soundscape.Quiet, _musicHave, _ambientHave;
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

        /// <summary>An effect for the player (interface, their own work and fights), at full presence.</summary>
        public static void Play(string id, float vol = 1f, float pitch = 1f)
        {
            if (_i == null || string.IsNullOrEmpty(id)) return;   // null: an action with no sound
            var c = _i.Clip(id, out bool recorded);
            if (c == null) return;
            _i._ui.pitch = pitch * (recorded ? Random.Range(0.97f, 1.03f) : Random.Range(0.95f, 1.05f));
            _i._ui.PlayOneShot(c, vol * SfxVolume);
        }

        /// <summary>A sound from the world around the player: someone else mining, smithing or fighting nearby. Quieter with
        /// distance and silent past <see cref="WorldRange"/>; a crowd is thinned so it never turns into a din.</summary>
        public static void World(string id, Vector3 pos, float vol = 1f)
        {
            if (_i == null || Ear == null || id == null || _i._nearBudget < 1f || SfxVolume <= 0) return;
            float d = Vector3.Distance(Ear.position, pos);
            if (d > WorldRange) return;
            var c = _i.Clip(id, out _);
            if (c == null) return;
            AudioSource src = null;
            foreach (var s in _i._near) if (!s.isPlaying) { src = s; break; }
            if (src == null) return;                     // every voice busy: this one goes unheard
            _i._nearBudget -= 1f;
            float near = Mathf.Clamp01(1f - Mathf.Max(0, d - 4f) / (WorldRange - 4f));
            src.transform.position = pos;
            src.clip = c;
            src.pitch = Random.Range(0.94f, 1.06f);
            src.volume = vol * SfxVolume * 0.55f * near * near;
            src.Play();
        }

        /// <summary>A take of the effect: a recorded one (never the same one twice running), else the code-made one.</summary>
        AudioClip Clip(string id, out bool recorded)
        {
            recorded = false;
            if (_takes.TryGetValue(id, out var set))
            {
                _lastTake.TryGetValue(id, out int last);
                int k = set.Length == 1 ? 0 : (last + 1 + Random.Range(0, set.Length - 1)) % set.Length;
                _lastTake[id] = k; recorded = true;
                return set[k];
            }
            return _clips.TryGetValue(id, out var c) ? c : null;
        }

        /// <summary>The recorded takes of an effect (id_1, id_2...), or none.</summary>
        public static int Takes(string id) => _i != null && _i._takes.TryGetValue(id, out var set) ? set.Length : 0;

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
            _nearBudget = Mathf.Min(WorldPerSecond, _nearBudget + Time.unscaledDeltaTime * WorldPerSecond);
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
            if (!_loops.TryGetValue(key, out var clip) && Recorded(prefix, id) is AudioClip rec) _loops[key] = clip = rec;
            if (clip == null)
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

        /// <summary>A recorded music theme or bed, if there is one (Resources/Audio/Music or Beds).</summary>
        static AudioClip Recorded(string prefix, string id) => Resources.Load<AudioClip>((prefix == "m:" ? "Audio/Music/" : "Audio/Beds/") + id);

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
            _clips["coins"] = Clink(2600, 0.25f);
            _clips["smith"] = Clink(1200, 0.3f);
            _clips["fire"] = Noise(0.4f, 0.2f, 0.3f);
            _clips["levelup"] = Arp(new[] { 523f, 659f, 784f, 1046f }, 0.12f);
            _clips["quest"] = Arp(new[] { 392f, 523f, 659f, 784f, 1046f, 1318f }, 0.16f);
            _clips["death"] = Arp(new[] { 392f, 330f, 262f, 196f }, 0.22f);
            _clips["pm"] = Arp(new[] { 784f, 1046f }, 0.08f);
            // the recorded takes: Resources/Audio/Sfx/<id>_<n>
            var byId = new Dictionary<string, List<AudioClip>>();
            foreach (var c in Resources.LoadAll<AudioClip>("Audio/Sfx"))
            {
                int us = c.name.LastIndexOf('_');
                if (us <= 0) continue;
                string id = c.name.Substring(0, us);
                if (!byId.TryGetValue(id, out var l)) byId[id] = l = new List<AudioClip>();
                l.Add(c);
            }
            foreach (var kv in byId) { kv.Value.Sort((a, b) => string.CompareOrdinal(a.name, b.name)); _takes[kv.Key] = kv.Value.ToArray(); }
            for (int k = 0; k < WorldVoices; k++)
            {
                var go = new GameObject("near" + k); go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false; s.spatialBlend = 0.6f;            // heard from its side, but the fade with distance is ours
                s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 500; s.maxDistance = 501; s.dopplerLevel = 0;
                _near.Add(s);
            }
            for (int k = 0; k < 2; k++)
            {
                _music[k] = gameObject.AddComponent<AudioSource>(); _music[k].loop = true; _music[k].volume = 0;
                _ambient[k] = gameObject.AddComponent<AudioSource>(); _ambient[k].loop = true; _ambient[k].volume = 0;
            }
            // the launcher theme and the quiet bed are ready now, so the game starts with sound; the rest on first need
            _loops["m:" + Soundscape.Title] = Recorded("m:", Soundscape.Title) ?? Make("m:title", MusicSynth.Render(MusicSynth.Get(Soundscape.Title)));   // the launcher comes first
            _loops["a:" + Soundscape.Quiet] = Make("a:quiet", new float[Rate]);   // no bed: a second of silence, so changing to it fades out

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
