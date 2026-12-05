using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealmBound.Core.Sim;
using UnityEngine;
using UnityEngine.Profiling;

namespace RealmBound.Game.App
{
    /// <summary>
    /// Developer performance benchmark for phones (and PC). It runs only when a file named <c>rbbench.txt</c> exists in
    /// <see cref="Application.persistentDataPath"/> at launch (push it with adb). The file is deleted at once so the
    /// benchmark runs a single time. It opens the last realm, enters the world, visits a fixed list of busy places and
    /// measures frame time, simulation time and memory at each, writes <c>rbbench_result.txt</c> next to it, logs every
    /// line with the tag [RBBENCH], and quits. It never saves: the realm on disk is exactly as it was before.
    /// Optional lines in the trigger file: <c>spots=a,b,c</c>, <c>seconds=10</c>, <c>world=2</c>.
    /// </summary>
    public class PhoneBench : MonoBehaviour
    {
        public static bool Active { get; private set; }
        static readonly string[] DefaultSpots = { "brackenford_square", "haverley_fields", "redstone_quarry", "highcrown_plaza", "tradehall", "hammerdeep", "cragmoor_outpost", "corvane_plaza", "gnarlwick" };

        GameApp _app; string[] _spots = DefaultSpots; float _seconds = 10f; int _world;
        readonly StringBuilder _out = new StringBuilder();
        readonly List<float> _frames = new List<float>(4096);

        public static void TryStart(GameApp app)
        {
            var trigger = Path.Combine(Application.persistentDataPath, "rbbench.txt");
            if (!File.Exists(trigger)) return;
            string[] lines;
            try { lines = File.ReadAllLines(trigger); File.Delete(trigger); } catch { return; }
            Active = true;
            app.NoSave = true;
            var b = app.gameObject.AddComponent<PhoneBench>();
            b._app = app;
            foreach (var raw in lines)
            {
                var l = raw.Trim(); int eq = l.IndexOf('='); if (eq <= 0) continue;
                var k = l.Substring(0, eq).Trim().ToLowerInvariant(); var v = l.Substring(eq + 1).Trim();
                if (k == "spots") b._spots = v.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
                else if (k == "seconds" && float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s)) b._seconds = Mathf.Clamp(s, 2, 60);
                else if (k == "world" && int.TryParse(v, out var w)) b._world = w;
                else if (k == "profile" && System.Enum.TryParse<PerfProfile>(v, true, out var prof)) { GameSettings.Override = prof; app.ApplyProfile(); }
            }
        }

        void Line(string s)
        {
            _out.AppendLine(s);
            Debug.Log("[RBBENCH] " + s);
        }

        void Flush()
        {
            try { File.WriteAllText(Path.Combine(Application.persistentDataPath, "rbbench_result.txt"), _out.ToString()); } catch { }
        }

        static string Mb(long bytes) => (bytes / 1048576.0).ToString("0") + " MB";

        IEnumerator Start()
        {
            var settings = GameSettings.Values(GameSettings.Profile);
            Line($"device {SystemInfo.deviceModel} · {SystemInfo.processorType} x{SystemInfo.processorCount} · {SystemInfo.systemMemorySize} MB RAM · GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType})");
            Line($"screen {Screen.width}x{Screen.height} @ {Screen.currentResolution.refreshRateRatio.value:0} Hz · profile {GameSettings.Profile} (target {(settings.Fps < 0 ? "vsync" : settings.Fps + " fps")}, render {settings.MaxAdventurers} adventurers within {settings.RenderRadius:0} m, shadows {settings.Shadows}) · auto-perf {GameSettings.AutoPerf}");
            float t0 = Time.realtimeSinceStartup;
            while (_app.Busy || _app.Sim == null)
            {
                if (!_app.Busy && _app.Sim == null && Time.realtimeSinceStartup - t0 > 5f) { Line("no realm to open; benchmark stopped"); Finish(); yield break; }
                yield return null;
            }
            Line($"realm '{_app.RealmName}' opened in {Time.realtimeSinceStartup - t0:0.0} s since launch (load + offline catch-up) · {_app.Sim.State.Adventurers.Count} adventurers · {_app.Db.Locations.Count} locations");
            if (_app.Sim.Human == null) { Line("the realm has no character; benchmark stopped"); Finish(); yield break; }
            int world = _world > 0 ? _world : GameSettings.LastServer;
            if (!WorldRules.CanEnter(_app.Sim, world, _app.Sim.Human)) world = 1;
            yield return null;
            Line($"memory before entering: {Mb(Profiler.GetTotalAllocatedMemoryLong())} allocated, {Mb(Profiler.GetTotalReservedMemoryLong())} reserved, managed {Mb(System.GC.GetTotalMemory(false))}");
            _app.EnterWorld(world);
            if (!_app.InWorld) { Line("could not enter world " + world + ": " + _app.LastError); Finish(); yield break; }
            Line($"entered World {world} in {_app.LastEnterMs:0} ms (layout {_app.LastLayoutMs:0}, build {_app.LastBuildMs:0}, navmesh {_app.LastNavMs:0})");
            for (int i = 0; i < 30; i++) yield return null;
            Line($"memory in world: {Mb(Profiler.GetTotalAllocatedMemoryLong())} allocated, {Mb(Profiler.GetTotalReservedMemoryLong())} reserved, managed {Mb(System.GC.GetTotalMemory(false))}");
            float navWait = Time.realtimeSinceStartup;
            while (!RealmBound.Game.Player.NavBaker.Ready && Time.realtimeSinceStartup - navWait < 60f) yield return null;
            Line($"rest of the realm walkable after {RealmBound.Game.Player.NavBaker.BackgroundMs:0} ms in the background (ready {RealmBound.Game.Player.NavBaker.Ready})");

            var all = new List<float>();
            foreach (var spot in _spots)
            {
                if (!_app.Db.Locations.ContainsKey(spot)) continue;
                var pc = _app.PlayerCtl; if (pc == null) break;
                pc.WarpTo(_app.Layout.Center(spot));
                float settle = Time.realtimeSinceStartup + 4f;
                while (Time.realtimeSinceStartup < settle) yield return null;
                _frames.Clear(); _app.ResetSimMs();
                float end = Time.realtimeSinceStartup + _seconds;
                while (Time.realtimeSinceStartup < end) { yield return null; _frames.Add(Time.unscaledDeltaTime * 1000f); }
                if (_frames.Count == 0) continue;
                all.AddRange(_frames);
                var sorted = _frames.OrderBy(f => f).ToList();
                float avg = _frames.Average(), p95 = sorted[(int)(sorted.Count * 0.95f)], worst = sorted[sorted.Count - 1];
                var pr = _app.Presenter;
                Line($"{spot,-20} {1000f / avg,5:0} fps avg · {avg,5:0.0} ms avg · p95 {p95,5:0.0} ms · worst {worst,6:0.0} ms · sim {_app.SimMsAvg:0.00} ms/frame (peak {_app.SimMsPeak:0.0}) · showing {pr?.RenderedCount ?? 0} adventurers (cap {pr?.MaxAdventurers ?? 0}) · {Mb(Profiler.GetTotalAllocatedMemoryLong())}");
                Flush();
            }
            if (all.Count > 0)
            {
                var s = all.OrderBy(f => f).ToList();
                Line($"overall {1000f / all.Average():0} fps avg · p95 {s[(int)(s.Count * 0.95f)]:0.0} ms · frames over 50 ms: {s.Count(f => f > 50f)} of {s.Count}");
            }
            Line($"peak memory: {Mb(Profiler.GetTotalReservedMemoryLong())} reserved · battery {SystemInfo.batteryLevel * 100:0}% ({SystemInfo.batteryStatus})");
            Finish();
        }

        void Finish()
        {
            Line("done (nothing was saved)");
            Flush();
            if (_app.InWorld) _app.LeaveWorld();
            if (!Application.isEditor) Application.Quit();
            Active = false;
        }
    }
}
