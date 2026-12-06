using System.Collections.Generic;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Audio;
using RealmBound.Game.Player;
using RealmBound.Game.Render;
using RealmBound.Game.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RealmBound.Game.World
{
    /// <summary>
    /// Steered Sailing. When the player pushes off, their boat appears on the water with a ring of buoys; they steer with
    /// WASD / the joystick, or tap the water to head there. Reaching the next buoy is reported to the simulation, which
    /// checks the order and pays XP per lap at the lap course's rate. Docking (HUD button) puts them back on the shore.
    /// The wind (from the simulation, shifting slowly) sets the boat's speed by heading: a flag on the mast shows it,
    /// and pointing into it stalls the boat, so upwind buoys are reached by tacking. Rocks sit on the course; running
    /// onto one is reported to the rules (splinters, no clean-lap bonus) and bounces the boat off.
    /// </summary>
    public class SailingView : MonoBehaviour
    {
        public static SailingView I { get; private set; }
        const float BuoyRadius = 3.6f;
        const float RockRadius = 1.9f;

        Simulation _sim; WorldLayout _L; PlayerController _player; Hud _hud;
        VoyageRun _built;
        readonly List<Vector3> _buoys = new List<Vector3>();
        readonly List<GameObject> _buoyGo = new List<GameObject>();
        readonly List<Vector3> _rocks = new List<Vector3>();
        readonly List<GameObject> _rockGo = new List<GameObject>();
        GameObject _boat, _marker, _flag, _flotsam;
        readonly List<(Transform t, float along)> _streaks = new List<(Transform, float)>();
        Vector3 _curDir, _curMid; float _curSpeed, _curLen, _curHalfW = 4f;
        float _flotsamAt;   // when the next piece drifts into view
        Vector2 _centre; float _radius;
        float _windTo, _windStr, _windFactor = 1f;
        Vector3 _pos, _shore; float _yaw, _speed;
        Vector3? _steerTo;
        float _pressStart; Vector2 _pressPos; bool _pressing;

        public static void Create(Simulation sim, WorldLayout layout, Transform root, PlayerController player, Hud hud)
        {
            var v = new GameObject("Sailing").AddComponent<SailingView>();
            v.transform.SetParent(root);
            v._sim = sim; v._L = layout; v._player = player; v._hud = hud;
            I = v;
        }

        void OnDestroy() { if (I == this) I = null; }

        void Update()
        {
            var h = _sim?.Human;
            if (h == null) return;
            if (h.Voyage != _built)
            {
                if (_built != null) Teardown();
                if (h.Voyage != null) Build(h.Voyage);
            }
            if (_built == null) return;
            Steer();
            CheckBuoy();
            CheckFlotsam();
            Present();
            MinimapMarks();
        }

        // ---------------- course ----------------
        void Build(VoyageRun v)
        {
            _built = v;
            _shore = _player.transform.position;
            var node = _L.NodePos(v.Location, v.Node, 0);
            // the open water near the voyage: the spot with the most room around it, not too far away
            var water = new List<Vector2>(); var land = new List<Vector2>();
            for (float x = -70; x <= 70; x += 3)
                for (float z = -70; z <= 70; z += 3)
                {
                    var p = new Vector2(node.x + x, node.z + z);
                    if (!_L.Bounds.Contains(p)) { land.Add(p); continue; }
                    (_L.Height(p.x, p.y) < WorldLayout.WaterLevel - 0.6f ? water : land).Add(p);
                }
            Vector2 centre = new Vector2(node.x, node.z); float room = 6f, best = float.MinValue;
            foreach (var w in water)
            {
                float clear = 80f;
                foreach (var l in land) { float d = (l - w).sqrMagnitude; if (d < clear * clear) clear = Mathf.Sqrt(d); }
                float score = clear - Vector2.Distance(w, new Vector2(node.x, node.z)) * 0.12f;
                if (score > best) { best = score; centre = w; room = clear; }
            }
            float radius = Mathf.Clamp(room - 4f, 6f, 28f);
            var rnd = new System.Random(v.Seed);
            _buoys.Clear();
            float start = (float)rnd.NextDouble() * Mathf.PI * 2;
            for (int i = 0; i < v.Buoys; i++)
            {
                float a = start + i * Mathf.PI * 2 / v.Buoys + ((float)rnd.NextDouble() - 0.5f) * 0.5f;
                float r = radius * (0.75f + (float)rnd.NextDouble() * 0.25f);
                Vector3 p = default;
                for (int tries = 0; tries < 6; tries++, r *= 0.75f)
                {
                    p = new Vector3(centre.x + Mathf.Cos(a) * r, WorldLayout.WaterLevel, centre.y + Mathf.Sin(a) * r);
                    if (_L.IsWater(p.x, p.z)) break;
                }
                _buoys.Add(p);
            }
            foreach (var b in _buoyGo) if (b) Destroy(b);
            _buoyGo.Clear();
            for (int i = 0; i < _buoys.Count; i++) _buoyGo.Add(Buoy(_buoys[i], i));
            // put the boat in the water nearest to where the player stood
            _pos = NearestWater(_shore, centre);
            PlaceRocks(rnd, centre, radius, Sailing.RocksFor(_sim.Db, _sim.Db.Nodes[v.Node]));
            _centre = centre; _radius = radius;
            BuildCurrent(v);
            _flotsamAt = Time.time + 8f;
            _marker = MeshKit.Spawn("next buoy", MeshKit.Ball(new Color(1f, 0.85f, 0.2f), 4, 6), transform, _buoys[0] + Vector3.up * 3f, MeshKit.Glow(new Color(1f, 0.8f, 0.2f)), false);
            _marker.transform.localScale = Vector3.one * 0.6f;
            var toCentre = new Vector3(centre.x, 0, centre.y) - _pos; toCentre.y = 0;
            _yaw = Mathf.Atan2(toCentre.x, toCentre.z) * Mathf.Rad2Deg;
            _speed = 0; _steerTo = null;
            _boat = BuildBoat();
            _flag = BuildFlag();
            if (_player.Agent.enabled) { _player.Agent.ResetPath(); _player.Agent.enabled = false; }
            Present();
        }

        Vector3 NearestWater(Vector3 from, Vector2 centre)
        {
            var c = new Vector3(centre.x, WorldLayout.WaterLevel, centre.y);
            var dir = c - from; dir.y = 0;
            int steps = Mathf.CeilToInt(dir.magnitude);
            for (int i = 0; i <= steps; i++)
            {
                var p = from + dir * (i / (float)Mathf.Max(1, steps));
                if (_L.IsWater(p.x, p.z) && _L.IsWater(p.x + dir.normalized.x * 2, p.z + dir.normalized.z * 2)) return new Vector3(p.x, WorldLayout.WaterLevel, p.z);
            }
            return c;
        }

        void Teardown()
        {
            _built = null;
            foreach (var b in _buoyGo) if (b) Destroy(b);
            _buoyGo.Clear(); _buoys.Clear();
            foreach (var r in _rockGo) if (r) Destroy(r);
            _rockGo.Clear(); _rocks.Clear();
            if (_boat) Destroy(_boat);
            if (_flag) Destroy(_flag);
            if (_marker) Destroy(_marker);
            if (_flotsam) Destroy(_flotsam);
            foreach (var (t, _) in _streaks) if (t) Destroy(t.gameObject);
            _streaks.Clear();
            _hud.MiniMarks.Clear();
            _player.transform.position = _shore;
            _player.Agent.enabled = true;
            _player.WarpTo(_shore);
        }

        GameObject Buoy(Vector3 p, int i)
        {
            var mb = new MeshBuilder();
            var col = i == 0 ? new Color(0.2f, 0.8f, 0.3f) : new Color(0.9f, 0.3f, 0.2f);
            mb.Cylinder(new Vector3(0, -0.4f, 0), 0.6f, 0.35f, 1.4f, 10, col);
            mb.Box(new Vector3(0, 1.3f, 0), new Vector3(0.08f, 0.8f, 0.08f), new Color(0.9f, 0.9f, 0.9f));
            var go = MeshKit.Spawn($"buoy {i + 1}", mb.Build("buoy"), transform, p);
            WorldBuilder.Label((i + 1).ToString(), p + Vector3.up * 2.2f, 0.6f, go.transform, Color.white);
            go.AddComponent<Bob>();
            return go;
        }

        /// <summary>Rocks on open water in and around the course, never on top of a buoy or the boat.</summary>
        void PlaceRocks(System.Random rnd, Vector2 centre, float radius, int count)
        {
            foreach (var r in _rockGo) if (r) Destroy(r);
            _rockGo.Clear(); _rocks.Clear();
            for (int i = 0, tries = 0; i < count && tries < count * 30; tries++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2, r = radius * (0.3f + (float)rnd.NextDouble() * 0.85f);
                var p = new Vector3(centre.x + Mathf.Cos(a) * r, WorldLayout.WaterLevel, centre.y + Mathf.Sin(a) * r);
                if (!_L.IsWater(p.x, p.z) || !_L.IsWater(p.x + 2, p.z) || !_L.IsWater(p.x - 2, p.z) || !_L.IsWater(p.x, p.z + 2) || !_L.IsWater(p.x, p.z - 2)) continue;
                bool clear = Vector3.Distance(p, _pos) > 9f;
                foreach (var b in _buoys) if (Vector3.Distance(p, b) < 6.5f) clear = false;
                foreach (var o in _rocks) if (Vector3.Distance(p, o) < 5f) clear = false;
                if (!clear) continue;
                _rocks.Add(p);
                _rockGo.Add(Rock(p, rnd));
                i++;
            }
        }

        GameObject Rock(Vector3 p, System.Random rnd)
        {
            var mb = new MeshBuilder();
            var stone = new Color(0.42f, 0.41f, 0.4f);
            mb.Cylinder(new Vector3(0, -1.2f, 0), 1.35f, 0.55f, 2.0f, 6, stone, true, stone * 1.15f);
            mb.Cylinder(new Vector3(0.6f, -1.0f, 0.4f), 0.8f, 0.25f, 1.5f, 5, stone * 0.85f);
            mb.Cylinder(new Vector3(-0.5f, -1.0f, -0.5f), 0.7f, 0.2f, 1.2f, 5, stone * 1.05f);
            mb.Cylinder(new Vector3(0, -0.02f, 0), 1.9f, 1.9f, 0.06f, 14, new Color(0.92f, 0.95f, 0.97f));   // foam ring
            var go = MeshKit.Spawn("rock", mb.Build("rock"), transform, p);
            go.transform.rotation = Quaternion.Euler(0, (float)rnd.NextDouble() * 360f, 0);
            return go;
        }

        GameObject BuildFlag()
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0, 0, 0.45f), new Vector3(0.04f, 0.32f, 0.9f), new Color(0.85f, 0.2f, 0.18f));
            return MeshKit.Spawn("wind flag", mb.Build("flag"), transform, _pos);
        }

        GameObject BuildBoat()
        {
            var mb = new MeshBuilder();
            var wood = new Color(0.45f, 0.3f, 0.18f);
            mb.Box(new Vector3(0, 0.15f, 0), new Vector3(1.5f, 0.5f, 3.6f), wood);
            mb.Box(new Vector3(0, 0.15f, 2.0f), new Vector3(0.9f, 0.45f, 0.6f), wood * 0.9f);
            mb.Box(new Vector3(0, 1.6f, 0.4f), new Vector3(0.1f, 2.6f, 0.1f), new Color(0.35f, 0.25f, 0.15f));
            mb.Box(new Vector3(0, 1.8f, 0.0f), new Vector3(0.05f, 1.8f, 1.3f), new Color(0.93f, 0.9f, 0.8f));
            return MeshKit.Spawn("boat", mb.Build("boat"), transform, _pos);
        }

        // ---------------- steering ----------------
        void Steer()
        {
            var node = _sim.Db.Nodes[_built.Node];
            Sailing.Wind(_built, _sim.Tick, out _windTo, out _windStr);
            _windFactor = Sailing.WindFactor(_yaw, _windTo, _windStr);
            float top = Sailing.BoatSpeed(_sim.Db, _sim.Human, node) * _windFactor;
            Vector2 move = _player.JoystickInput;
            var kb = Keyboard.current;
            if (kb != null && UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject?.GetComponent<UnityEngine.UI.InputField>() == null)
            {
                if (kb.wKey.isPressed) move.y += 1; if (kb.sKey.isPressed) move.y -= 1;
                if (kb.aKey.isPressed) move.x -= 1; if (kb.dKey.isPressed) move.x += 1;
            }
            // tap / click on the water: head there
            var pointer = Pointer.current;
            if (pointer != null)
            {
                var sp = pointer.position.ReadValue();
                if (pointer.press.wasPressedThisFrame && !CameraRig.PointerOverUi) { _pressing = true; _pressStart = Time.unscaledTime; _pressPos = sp; }
                if (pointer.press.wasReleasedThisFrame && _pressing)
                {
                    _pressing = false;
                    if (!CameraRig.PointerOverUi && Vector2.Distance(sp, _pressPos) < 25 && Time.unscaledTime - _pressStart < 0.6f)
                    {
                        var ray = Camera.main.ScreenPointToRay(sp);
                        if (new Plane(Vector3.up, Vector3.up * WorldLayout.WaterLevel).Raycast(ray, out float d)) _steerTo = ray.GetPoint(d);
                    }
                }
            }
            Vector3 want = Vector3.zero;
            if (move.sqrMagnitude > 0.01f)
            {
                _steerTo = null;
                var yaw = Camera.main.transform.eulerAngles.y;
                want = Vector3.ClampMagnitude(Quaternion.Euler(0, yaw, 0) * new Vector3(move.x, 0, move.y), 1);
            }
            else if (_steerTo.HasValue)
            {
                var d = _steerTo.Value - _pos; d.y = 0;
                if (d.magnitude < 1.5f) _steerTo = null; else want = d.normalized;
            }
            if (want.sqrMagnitude > 0.01f)
            {
                float target = Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg;
                _yaw = Mathf.MoveTowardsAngle(_yaw, target, 110f * Time.deltaTime);
                float facing = Mathf.Clamp01(1f - Mathf.Abs(Mathf.DeltaAngle(_yaw, target)) / 120f);
                _speed = Mathf.MoveTowards(_speed, top * want.magnitude * (0.35f + 0.65f * facing), 4f * Time.deltaTime);
            }
            else _speed = Mathf.MoveTowards(_speed, 0, 3f * Time.deltaTime);
            var fwd = Quaternion.Euler(0, _yaw, 0) * Vector3.forward;
            var drift = Quaternion.Euler(0, _windTo, 0) * Vector3.forward * (0.35f * _windStr);   // leeway: the wind pushes the hull a little
            drift += CurrentAt(_pos);   // and the current carries it
            var next = _pos + (fwd * _speed + drift) * Time.deltaTime;
            bool Free(Vector3 p) => _L.IsWater(p.x + fwd.x * 1.6f, p.z + fwd.z * 1.6f) && _L.IsWater(p.x, p.z);
            if (Free(next)) _pos = next;
            else
            {
                // scrape along the shore rather than stopping dead
                var sx = new Vector3(next.x, _pos.y, _pos.z); var sz = new Vector3(_pos.x, _pos.y, next.z);
                if (_L.IsWater(sx.x, sx.z)) _pos = sx; else if (_L.IsWater(sz.x, sz.z)) _pos = sz;
                _speed *= 0.5f;
            }
            HitRocks(fwd);
        }

        void HitRocks(Vector3 fwd)
        {
            foreach (var r in _rocks)
            {
                var d = _pos - r; d.y = 0;
                if (d.magnitude >= RockRadius) continue;
                var away = d.sqrMagnitude > 0.001f ? d.normalized : -fwd;
                var pushed = r + away * (RockRadius + 0.6f);   // clear of the rock so the wind doesn't grind it straight back on
                if (_L.IsWater(pushed.x, pushed.z)) _pos = new Vector3(pushed.x, _pos.y, pushed.z);
                _speed = -1.5f;   // bounce off
                if (_sim.Player.HitRock())
                {
                    _hud.Game(_sim.Player.Message);
                    Sfx.Play("hit", 0.9f);
                    Sfx.Play("splash", 0.6f);
                }
                break;
            }
        }

        void CheckBuoy()
        {
            int next = _built.Next;
            if (next < 0 || next >= _buoys.Count) return;
            var d = _buoys[next] - _pos; d.y = 0;
            if (d.magnitude > BuoyRadius) return;
            int laps = _built.Laps;
            if (_sim.Player.PassBuoy(next))
            {
                _hud.Game(_sim.Player.Message);
                Sfx.Play(_built.Laps != laps ? "quest" : "click", _built.Laps != laps ? 0.7f : 0.5f);
            }
        }

        void Present()
        {
            float bob = Mathf.Sin(Time.time * 1.7f) * 0.06f;
            var rot = Quaternion.Euler(Mathf.Sin(Time.time * 1.3f) * 2f, _yaw, Mathf.Sin(Time.time * 1.1f) * 3f);
            _boat.transform.SetPositionAndRotation(new Vector3(_pos.x, WorldLayout.WaterLevel - 0.05f + bob, _pos.z), rot);
            _player.transform.SetPositionAndRotation(_boat.transform.position + rot * new Vector3(0, 0.4f, -0.9f), Quaternion.Euler(0, _yaw, 0));
            if (_flag) _flag.transform.SetPositionAndRotation(_boat.transform.position + rot * new Vector3(0, 2.95f, 0.4f),
                Quaternion.Euler(0, _windTo, Mathf.Sin(Time.time * (6f + 6f * _windStr)) * 8f));
            int next = Mathf.Clamp(_built.Next, 0, _buoys.Count - 1);
            if (_marker) _marker.transform.position = _buoys[next] + Vector3.up * (3f + Mathf.Sin(Time.time * 3f) * 0.3f);
            for (int i = 0; i < _buoyGo.Count; i++)
                if (_buoyGo[i]) _buoyGo[i].transform.localScale = Vector3.one * (i == next ? 1.25f : 0.9f);
        }

        // ---------------- the current ----------------
        /// <summary>A band of moving water across the course: foam streaks drift along it, and it carries the boat.</summary>
        void BuildCurrent(VoyageRun v)
        {
            Sailing.Current(_sim.Db, v, out float toward, out _curSpeed, out float offset);
            _curDir = Quaternion.Euler(0, toward, 0) * Vector3.forward;
            var across = Vector3.Cross(Vector3.up, _curDir);
            _curMid = new Vector3(_centre.x, WorldLayout.WaterLevel + 0.03f, _centre.y) + across * (offset * _radius);
            _curLen = _radius * 2.6f;
            var rnd = new System.Random(v.Seed ^ 0x2c1);
            var foam = new Color(0.85f, 0.93f, 0.97f);
            for (int i = 0; i < 40; i++)
            {
                var go = MeshKit.Spawn("current streak", MeshKit.Box(foam), transform, _curMid, null, false);
                go.transform.localScale = new Vector3(0.22f, 0.03f, 1.8f + (float)rnd.NextDouble() * 2.2f);
                go.transform.rotation = Quaternion.LookRotation(_curDir);
                float side = ((float)rnd.NextDouble() * 2 - 1) * (_curHalfW - 0.5f);
                go.transform.position = _curMid + across * side;
                _streaks.Add((go.transform, (float)rnd.NextDouble()));
            }
        }

        Vector3 CurrentAt(Vector3 p)
        {
            if (_curSpeed <= 0) return Vector3.zero;
            var d = p - _curMid; d.y = 0;
            float across = Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, _curDir)));
            float along = Mathf.Abs(Vector3.Dot(d, _curDir));
            if (across > _curHalfW + 1.5f || along > _curLen * 0.5f) return Vector3.zero;
            float edge = Mathf.Clamp01((_curHalfW + 1.5f - across) / 1.5f);   // eases in at the edges
            return _curDir * _curSpeed * edge;
        }

        void AnimateCurrent()
        {
            var across = Vector3.Cross(Vector3.up, _curDir);
            for (int i = 0; i < _streaks.Count; i++)
            {
                var (t, along) = _streaks[i];
                if (!t) continue;
                along = (along + Time.deltaTime * _curSpeed / _curLen) % 1f;
                _streaks[i] = (t, along);
                float side = Vector3.Dot(t.position - _curMid, across);
                var p = _curMid + _curDir * ((along - 0.5f) * _curLen) + across * side;
                bool wet = _L.IsWater(p.x, p.z);
                if (t.gameObject.activeSelf != wet) t.gameObject.SetActive(wet);
                t.position = p;
            }
        }

        // ---------------- flotsam ----------------
        void CheckFlotsam()
        {
            AnimateCurrent();
            if (_flotsam == null)
            {
                if (Time.time < _flotsamAt) return;
                // somewhere on open water in the course, not right under the bow
                var rnd = new System.Random((int)(Time.time * 1000) ^ _built.Seed);
                for (int tries = 0; tries < 20; tries++)
                {
                    float a = (float)rnd.NextDouble() * Mathf.PI * 2, r = _radius * (0.2f + (float)rnd.NextDouble() * 0.9f);
                    var p = new Vector3(_centre.x + Mathf.Cos(a) * r, WorldLayout.WaterLevel, _centre.y + Mathf.Sin(a) * r);
                    if (!_L.IsWater(p.x, p.z) || Vector3.Distance(p, _pos) < 10f) continue;
                    bool clear = true;
                    foreach (var o in _rocks) if (Vector3.Distance(p, o) < 4f) clear = false;
                    if (!clear) continue;
                    _flotsam = BuildFlotsam(p);
                    break;
                }
                return;
            }
            // it drifts with the current
            var drift = CurrentAt(_flotsam.transform.position) * 0.35f;
            var np = _flotsam.transform.position + drift * Time.deltaTime;
            if (_L.IsWater(np.x, np.z)) _flotsam.transform.position = np;
            var d = _flotsam.transform.position - _pos; d.y = 0;
            if (d.magnitude > 2.6f) return;
            if (_sim.Player.Salvage())
            {
                _hud.Game(_sim.Player.Message);
                Sfx.Play("coins", 0.6f); Sfx.Play("splash", 0.4f);
                Destroy(_flotsam); _flotsam = null;
                _flotsamAt = Time.time + Sailing.FindCooldownTicks * Simulation.TickSeconds;
            }
            else if (!string.IsNullOrEmpty(_sim.Player.Message) && Time.time > _flotsamAt)
            {
                _hud.Game(_sim.Player.Message);   // a full pack
                _flotsamAt = Time.time + 6f;
            }
        }

        GameObject BuildFlotsam(Vector3 p)
        {
            var mb = new MeshBuilder();
            var wood = new Color(0.5f, 0.36f, 0.2f);
            mb.Box(new Vector3(0, 0.15f, 0), new Vector3(0.9f, 0.6f, 0.9f), wood);                       // a crate
            mb.Box(new Vector3(0, 0.46f, 0), new Vector3(0.95f, 0.06f, 0.95f), wood * 0.8f);
            mb.Box(new Vector3(0.9f, 0.02f, 0.3f), new Vector3(1.4f, 0.14f, 0.3f), wood * 0.9f);           // a plank alongside
            mb.Cylinder(new Vector3(0, -0.02f, 0), 1.3f, 1.3f, 0.05f, 12, new Color(0.9f, 0.95f, 0.97f));  // foam
            var go = MeshKit.Spawn("flotsam", mb.Build("flotsam"), transform, p);
            go.transform.rotation = Quaternion.Euler(0, Random.value * 360f, 0);
            go.AddComponent<Bob>();
            return go;
        }

        // ---------------- minimap ----------------
        void MinimapMarks()
        {
            var m = _hud.MiniMarks;
            m.Clear();
            for (int i = 0; i < _buoys.Count; i++)
                m.Add((_buoys[i], i == _built.Next ? new Color(1f, 0.85f, 0.2f) : i == 0 ? new Color(0.3f, 0.85f, 0.35f) : new Color(0.95f, 0.35f, 0.25f), i == _built.Next ? 11f : 7f));
            foreach (var r in _rocks) m.Add((r, new Color(0.25f, 0.25f, 0.25f), 8f));
            if (_flotsam) m.Add((_flotsam.transform.position, new Color(0.75f, 0.5f, 0.25f), 8f));
        }

        public string Status()
        {
            if (_built == null) return null;
            string wind = $"wind {(_windStr > 0.8f ? "strong" : _windStr > 0.55f ? "fresh" : "light")} toward the {Sailing.Compass(_windTo)}";
            string sail = _windFactor < 0.3f ? " · <color=#ff8060>in irons — turn across the wind!</color>" : _windFactor > 1.1f ? " · flying" : "";
            string clean = _built.LapHits == 0 ? "" : " · <color=#ffb060>hull scraped</color>";
            if (CurrentAt(_pos).sqrMagnitude > 0.5f) clean += $" · <color=#a0e0ff>in the current (toward the {Sailing.Compass(Mathf.Atan2(_curDir.x, _curDir.z) * Mathf.Rad2Deg)})</color>";
            return $"<color=#60c0ff>Sailing: buoy {_built.Next + 1}/{_built.Buoys} · lap {_built.Laps + 1} · {_built.XpEarned:N0} XP · {wind}{sail}{clean}</color>";
        }
    }

    /// <summary>Gentle bob on the water.</summary>
    public class Bob : MonoBehaviour
    {
        Vector3 _base; float _phase;
        void Start() { _base = transform.position; _phase = Random.value * 6f; }
        void Update() => transform.position = _base + Vector3.up * Mathf.Sin(Time.time * 1.6f + _phase) * 0.12f;
    }
}
