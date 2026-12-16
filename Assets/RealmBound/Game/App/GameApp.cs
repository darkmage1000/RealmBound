using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using RealmBound.Game.Audio;
using RealmBound.Game.Characters;
using RealmBound.Game.Player;
using RealmBound.Game.UI;
using RealmBound.Game.World;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace RealmBound.Game.App
{
    /// <summary>
    /// Application lifecycle: content, realm files, the live simulation loop, entering/leaving the world,
    /// autosave, Android suspend/resume, offline catch-up and performance profiles.
    /// </summary>
    public class GameApp : MonoBehaviour
    {
        public static GameApp I;
        public const string Version = "0.1.0";
        public ContentDb Db { get; private set; }
        public Simulation Sim { get; private set; }
        public WorldLayout Layout { get; private set; }
        public string SavePath { get; private set; }
        public string RealmName = "Thornvale";
        public bool InWorld { get; private set; }
        public bool Busy { get; private set; }
        [System.NonSerialized] public string BusyText = ""; [System.NonSerialized] public float BusyProgress;
        [System.NonSerialized] public string LastError;
        /// <summary>Set by the developer benchmark: nothing is written to disk while it runs.</summary>
        [System.NonSerialized] public bool NoSave;
        /// <summary>How long the last EnterWorld took, and its main parts (milliseconds).</summary>
        [System.NonSerialized] public float LastEnterMs, LastLayoutMs, LastBuildMs, LastNavMs;
        /// <summary>Simulation time per frame (smoothed) and its peak since the last reset.</summary>
        [System.NonSerialized] public float SimMsAvg, SimMsPeak;
        public void ResetSimMs() { SimMsPeak = 0; }
        public PlayerController PlayerCtl => _player;
        public PopulationPresenter Presenter => _presenter;

        public Transform UiRoot { get; private set; }
        Canvas _canvas; CanvasScaler _scaler;
        LauncherUI _launcher; Hud _hud;
        Transform _worldRoot; PlayerController _player; PopulationPresenter _presenter; DayNight _dayNight; Light _sun;
        NavMeshDataInstance _nav;
        float _accum, _nextSave, _fpsAvg = 60; float _perfCheck;

        public static string SavesDir => Path.Combine(Application.persistentDataPath, "Realms");
        public static string ExportDir => Application.isMobilePlatform ? Path.Combine(Application.persistentDataPath, "Exports") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "RealmBound", "Exports");
        public static string Platform => Application.isMobilePlatform ? "Android" : "Windows";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I == null && FindFirstObjectByType<GameApp>() == null) new GameObject("RealmBound").AddComponent<GameApp>();
        }

        void Awake()
        {
            ChatVoice.Ensure();   // optional on-device chat model (off unless switched on in Settings)
            if (I != null) { Destroy(gameObject); return; }
            I = this;
            DontDestroyOnLoad(gameObject);
            Screen.sleepTimeout = SleepTimeout.SystemSetting;
            if (Application.isMobilePlatform) Screen.orientation = ScreenOrientation.LandscapeLeft;
            if (!string.IsNullOrEmpty(Application.buildGUID)) SaveSystem.AppBuild = Application.version + " " + Application.buildGUID;   // a new one for every build
            var packs = Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text).ToList();
            Db = ContentDb.Load(packs);
            foreach (var w in Db.Warnings) Debug.LogWarning("[Content] " + w);
            Sfx.Ensure(); Sfx.MusicVolume = GameSettings.Music; Sfx.SfxVolume = GameSettings.Sound;
            BuildUiRoot();
            ApplyProfile();
            EnsureCamera();
            gameObject.AddComponent<RealmBound.Game.UI.FpsCounter>();
            _launcher = gameObject.AddComponent<LauncherUI>();
            _launcher.Init(UiRoot);
            PhoneBench.TryStart(this);
            AutoLoad();
        }

        void EnsureCamera()
        {
            var cam = Camera.main;
            if (cam == null) { var go = new GameObject("Main Camera") { tag = "MainCamera" }; cam = go.AddComponent<Camera>(); go.AddComponent<AudioListener>(); }
            cam.farClipPlane = 450; cam.nearClipPlane = 0.2f; cam.fieldOfView = 50;
            cam.clearFlags = CameraClearFlags.Skybox;
            var data = cam.GetComponent<UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = !Application.isMobilePlatform;
        }

        void BuildUiRoot()
        {
            var go = new GameObject("UI", typeof(RectTransform));
            DontDestroyOnLoad(go);
            _canvas = go.AddComponent<Canvas>(); _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 10;
            _scaler = go.AddComponent<CanvasScaler>(); _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; _scaler.referenceResolution = new Vector2(1920, 1080); _scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            UiRoot = go.transform;
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem"); DontDestroyOnLoad(es);
                es.AddComponent<EventSystem>(); es.AddComponent<InputSystemUIInputModule>();
            }
            Tooltip.Init(UiRoot);
            ApplyUiScale();
        }

        public void ApplyUiScale()
        {
            if (_scaler) _scaler.referenceResolution = new Vector2(1920, 1080) / Mathf.Clamp(GameSettings.UiScale, 0.6f, 2f);
        }

        public void ApplyProfile()
        {
            var v = GameSettings.Values(GameSettings.Profile);
            Application.targetFrameRate = v.Fps;
            QualitySettings.vSyncCount = v.Fps < 0 ? 1 : 0;
            QualitySettings.shadows = v.Shadows ? UnityEngine.ShadowQuality.All : UnityEngine.ShadowQuality.Disable;
            QualitySettings.shadowDistance = v.ShadowDistance;
            QualitySettings.lodBias = v.LodBias;
            // the URP asset is shared project data: in the editor, changing it would rewrite the file
            if (!Application.isEditor && UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = Mathf.Max(1, v.ShadowDistance);
                urp.renderScale = GameSettings.Profile == PerfProfile.BatterySaver ? 0.75f : 1f;
            }
            if (_presenter != null) { _presenter.Radius = v.RenderRadius; _presenter.MaxAdventurers = v.MaxAdventurers; _presenter.MaxMonsters = v.MaxMonsters; }
            if (_sun != null) _sun.shadows = v.Shadows ? LightShadows.Soft : LightShadows.None;
        }

        public string PerfSummary()
        {
            var v = GameSettings.Values(GameSettings.Profile);
            return $"Running at about {_fpsAvg:0} frames a second (aiming for {(v.Fps < 0 ? "as many as the screen shows" : v.Fps.ToString())}). Draws up to {v.MaxAdventurers} adventurers within {v.RenderRadius:0} metres of you; all {(Sim != null ? Sim.State.Adventurers.Count : 0):N0} adventurers keep living their lives either way.";
        }

        // ===================== realm files =====================
        public List<SaveInfo> ListRealms()
        {
            Directory.CreateDirectory(SavesDir);
            if (!Busy) foreach (var r in SaveSystem.RecoverInterrupted(SavesDir)) Debug.LogWarning("Brought back " + r + " after an interrupted save");
            return Directory.GetFiles(SavesDir, "*" + SaveSystem.Extension).Select(SaveSystem.Inspect).OrderByDescending(s => s.SavedUtc).ToList();
        }

        void AutoLoad()
        {
            var realms = ListRealms();
            var last = realms.FirstOrDefault(r => r.Path == GameSettings.LastWorldFile && r.Valid) ?? realms.FirstOrDefault(r => r.Valid);
            if (last != null) LoadRealm(last.Path);
        }

        public async void CreateRealm(string name, int population, double historyDays, long seed)
        {
            if (Busy) return;
            Busy = true; BusyText = "Founding the realm..."; BusyProgress = 0; LastError = null;
            try
            {
                var db = Db;
                var sim = await Task.Run(() => WorldFactory.Create(db, seed, population, historyDays, (t, p) => { BusyText = t; BusyProgress = p; }));
                Sim = sim; RealmName = name;
                SavePath = Path.Combine(SavesDir, Sanitize(name) + SaveSystem.Extension);
                int n = 1; while (File.Exists(SavePath)) SavePath = Path.Combine(SavesDir, Sanitize(name) + "_" + n++ + SaveSystem.Extension);
                SaveWorld();
                GameSettings.LastWorldFile = SavePath;
                Layout = null;
            }
            catch (Exception e) { LastError = e.Message; Debug.LogException(e); }
            Busy = false;
        }

        static string Sanitize(string s) => new string(s.Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_').ToArray()).Trim().Replace(' ', '_');

        public async void LoadRealm(string path)
        {
            if (Busy) return;
            Busy = true; BusyText = "Opening the realm..."; BusyProgress = 0; LastError = null;
            try
            {
                var db = Db;
                string recovered = null;
                var state = await Task.Run(() => SaveSystem.Load(path, out recovered));
                if (recovered != null) Debug.LogWarning("Realm restored from backup " + recovered);
                var sim = new Simulation(db, state);
                if (sim.Human != null) sim.Human.Online = false;
                // the realm kept living while the game was closed
                var elapsed = DateTime.UtcNow - state.LastSavedUtc;
                if (elapsed.TotalMinutes > 1 && state.Settings.OfflineProgression)
                {
                    BusyText = $"The realm lived on for {FormatSpan(elapsed)} while you were away...";
                    await Task.Run(() => sim.CatchUp(elapsed, p => BusyProgress = p));
                }
                Sim = sim; SavePath = path; RealmName = Path.GetFileNameWithoutExtension(path).Replace('_', ' ');
                GameSettings.LastWorldFile = path;
                Layout = null;
                if (recovered != null) LastError = "The realm file was damaged; restored from the most recent backup.";
            }
            catch (Exception e) { LastError = "Could not open realm: " + e.Message; Debug.LogException(e); }
            Busy = false;
        }

        /// <summary>Deletes a realm from the launcher. If it was the loaded one, the realm played before it is opened instead.</summary>
        public bool DeleteRealm(string path, out string why)
        {
            why = null;
            if (InWorld) { why = "Log out first."; return false; }
            if (Busy) { why = "Wait until the realm has finished loading."; return false; }
            bool loaded = path == SavePath;
            if (loaded) { Sim = null; SavePath = null; RealmName = ""; Layout = null; }   // nothing may save it again
            try { SaveSystem.DeleteRealm(path); }
            catch (Exception e) { why = "Couldn't delete it: " + e.Message; }
            if (GameSettings.LastWorldFile == path) GameSettings.LastWorldFile = "";
            if (loaded) AutoLoad();
            return why == null;
        }

        static string FormatSpan(TimeSpan t) => t.TotalDays >= 1 ? $"{t.TotalDays:0.#} days" : t.TotalHours >= 1 ? $"{t.TotalHours:0.#} hours" : $"{t.TotalMinutes:0} minutes";

        public void SaveWorld()
        {
            if (Sim == null || SavePath == null || NoSave) return;
            try { SaveSystem.Write(SavePath, Sim.State, Platform, RealmName); if (Sim.Human != null) PhoneFiles.KeepCopy(SavePath); }
            catch (Exception e) { LastError = "Save failed: " + e.Message; Debug.LogException(e); }
            _nextSave = Time.unscaledTime + 120f;
        }

        /// <summary>Answers from the phone's file helper (RealmFiles.java).</summary>
        public void OnPhoneFile(string message) { if (PhoneFiles.Answer(message)) _launcher.ShowSaves(); }

        public void CreateCharacter(string name, Appearance look, bool ironman)
        {
            WorldFactory.CreateHuman(Sim, name, look, ironman);
            SaveWorld();
        }

        /// <summary>Play as another of this realm's characters (only from the launcher, while logged out).</summary>
        public bool SelectCharacter(int id, out string why)
        {
            why = null;
            if (Sim == null || InWorld) { why = "Log out first."; return false; }
            if (!Sim.SelectCharacter(id, out why)) return false;
            SaveWorld();
            return true;
        }

        // ===================== entering the world =====================
        public void EnterWorld(int world)
        {
            if (Sim?.Human == null || InWorld) return;
            var h = Sim.Human;
            if (!WorldRules.CanEnter(Sim, WorldRules.Def(Db, world), h, out var why)) { LastError = why; return; }
            LastError = null;
            h.World = world; GameSettings.LastServer = world;
            h.Online = true; h.OnlineSinceTick = Sim.Tick;
            if (h.Location == null) h.Location = Db.SpawnLocation;
            h.Hitpoints = Mathf.Max(h.Hitpoints, 1);
            var swEnter = System.Diagnostics.Stopwatch.StartNew();
            Layout = Layout ?? new WorldLayout(Db);
            LastLayoutMs = (float)swEnter.Elapsed.TotalMilliseconds;
            _worldRoot = new GameObject("World").transform;
            var builder = new WorldBuilder(Sim, Layout, _worldRoot);
            builder.Build();
            RealmBound.Game.World.HearthfieldView.Create(Sim, Layout, _worldRoot);
            RealmBound.Game.World.BannerHallsView.Create(Sim, Layout, _worldRoot);
            LastBuildMs = (float)swEnter.Elapsed.TotalMilliseconds - LastLayoutMs;
            _nav = NavBaker.Bake(Layout, _worldRoot, Layout.Center(h.Location));
            LastNavMs = (float)swEnter.Elapsed.TotalMilliseconds - LastLayoutMs - LastBuildMs;
            // sun & sky
            var sunGo = new GameObject("Sun"); sunGo.transform.SetParent(_worldRoot);
            _sun = sunGo.AddComponent<Light>(); _sun.type = LightType.Directional; _sun.shadows = LightShadows.Soft; _sun.shadowStrength = 0.75f;
            _dayNight = _worldRoot.gameObject.AddComponent<DayNight>();
            _dayNight.Sun = _sun; _dayNight.NightLights = builder.NightLights;
            _dayNight.DayFraction = () => ((Sim.Tick + _accum / Simulation.TickSeconds) % 6000) / 6000f;
            // player, camera, population, hud
            var pgo = new GameObject("Player"); pgo.transform.SetParent(_worldRoot);
            _player = pgo.AddComponent<PlayerController>();
            var hudGo = new GameObject("HUD", typeof(RectTransform)); hudGo.transform.SetParent(UiRoot, false); ((RectTransform)hudGo.transform).Fill();
            _hud = hudGo.AddComponent<Hud>();
            _player.Init(Sim, Layout, _hud);
            var cam = Camera.main;
            var rig = cam.GetComponent<CameraRig>() ?? cam.gameObject.AddComponent<CameraRig>();
            rig.Target = pgo.transform; rig.Layout = Layout; rig.enabled = true;
            var popGo = new GameObject("Population"); popGo.transform.SetParent(_worldRoot);
            _presenter = popGo.AddComponent<PopulationPresenter>();
            _presenter.Init(Sim, Layout, pgo.transform, builder.FarmGate);
            _presenter.SimTime = () => Sim.Tick + _accum / Simulation.TickSeconds;
            _hud.Init(Sim, hudGo.transform, _player);
            RealmBound.Game.World.DungeonView.Create(Sim, Layout, _worldRoot, _player, _presenter);
            RealmBound.Game.World.SailingView.Create(Sim, Layout, _worldRoot, _player, _hud);
            RealmBound.Game.World.ClashFieldView.Create(Sim, Layout, _worldRoot, _player);
            _hud.OnLogout = LeaveWorld;
            _hud.PerfInfo = PerfSummary;
            ApplyProfile();
            _launcher.Hide();
            InWorld = true;
            Sim.Chat.System($"{h.Name} has logged in.", h.World);
            LastEnterMs = (float)swEnter.Elapsed.TotalMilliseconds;
        }

        public void LeaveWorld()
        {
            if (!InWorld) return;
            Sim.Player.Stop();
            Sim.Human.Online = false;
            Sim.Human.LastLogoutTick = Sim.Tick;
            foreach (var id in Sim.Materialized.ToList()) Sim.Materialized.Remove(id);
            if (_hud) Destroy(_hud.gameObject);
            if (_worldRoot) Destroy(_worldRoot.gameObject);
            NavMesh.RemoveNavMeshData(_nav); NavBaker.Forget();
            var rig = Camera.main?.GetComponent<CameraRig>(); if (rig) rig.enabled = false;
            _player = null; _presenter = null; _hud = null;
            InWorld = false;
            SaveWorld();
            _launcher.Show();
        }

        // ===================== main loop =====================
        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            _fpsAvg = Mathf.Lerp(_fpsAvg, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
            if (Sim != null && !Busy)
            {
                _accum += dt;
                int steps = 0;
                var budget = GameSettings.Values(GameSettings.Profile).SimBudgetMs;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (_accum >= Simulation.TickSeconds && steps < 8)
                {
                    Sim.StepTick();
                    _accum -= Simulation.TickSeconds; steps++;
                    if (sw.Elapsed.TotalMilliseconds > budget * 4) break;
                }
                if (_accum > Simulation.TickSeconds * 10) _accum = Simulation.TickSeconds * 10; // never spiral
                float simMs = (float)sw.Elapsed.TotalMilliseconds;
                SimMsAvg = Mathf.Lerp(SimMsAvg, simMs, 0.05f); SimMsPeak = Mathf.Max(SimMsPeak, simMs);
                if (Time.unscaledTime > _nextSave && SavePath != null) SaveWorld();
            }
            AutoPerf();
            DevFlags();
        }

        // Developer launch flags for automated smoke tests of standalone builds:
        //   -rbautoplay        enter the last world as soon as the realm is loaded
        //   -rbshot <file>     save a screenshot ~12 s after entering the world (or after 20 s in the launcher)
        bool _devChecked, _autoPlay, _shotTaken; string _shotPath; float _enteredAt = -1;
        void DevFlags()
        {
            if (!_devChecked)
            {
                _devChecked = true;
                var args = Environment.GetCommandLineArgs();
                _autoPlay = args.Contains("-rbautoplay");
                int i = Array.IndexOf(args, "-rbshot");
                if (i >= 0 && i + 1 < args.Length) _shotPath = args[i + 1];
            }
            if (_autoPlay && !InWorld && !Busy && Sim?.Human != null) { EnterWorld(GameSettings.LastServer); _enteredAt = Time.unscaledTime; }
            if (_shotPath != null && !_shotTaken && ((_enteredAt >= 0 && Time.unscaledTime - _enteredAt > 12f) || (!_autoPlay && Time.unscaledTime > 20f)))
            {
                _shotTaken = true;
                ScreenCapture.CaptureScreenshot(_shotPath);
            }
        }

        /// <summary>Gently lowers rendered population when the frame rate stays below target.</summary>
        void AutoPerf()
        {
            if (!GameSettings.AutoPerf || _presenter == null || Time.unscaledTime < _perfCheck) return;
            _perfCheck = Time.unscaledTime + 5f;
            var v = GameSettings.Values(GameSettings.Profile);
            float target = v.Fps < 0 ? 55 : v.Fps;
            if (_fpsAvg < target * 0.8f && _presenter.MaxAdventurers > 10) _presenter.MaxAdventurers = (int)(_presenter.MaxAdventurers * 0.85f);
            else if (_fpsAvg > target * 0.97f && _presenter.MaxAdventurers < v.MaxAdventurers) _presenter.MaxAdventurers = Mathf.Min(v.MaxAdventurers, _presenter.MaxAdventurers + 5);
        }

        DateTime _pausedAt;
        void OnApplicationPause(bool paused)
        {
            // Android: the app can be killed while suspended; save the living world now.
            if (paused) { SaveWorld(); _pausedAt = DateTime.UtcNow; return; }
            // resumed: catch up the time we were suspended (bounded so resume stays snappy)
            if (Sim != null && _pausedAt != default)
            {
                var gap = DateTime.UtcNow - _pausedAt;
                if (gap.TotalSeconds > 20) Sim.CatchUp(TimeSpan.FromHours(Math.Min(gap.TotalHours, 2)));
                _pausedAt = default;
            }
        }

        void OnApplicationQuit()
        {
            if (Sim?.Human != null) Sim.Human.Online = false;
            SaveWorld();
        }
    }
}
