using System.Collections.Generic;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Characters;
using RealmBound.Game.Player;
using RealmBound.Game.Render;
using UnityEngine;
using UnityEngine.AI;

namespace RealmBound.Game.World
{
    /// <summary>
    /// The inside of a Delving dungeon. Built from the run's seed far from the overworld: a chain of stone rooms joined by
    /// corridors, a portcullis on each exit that lifts when the room is cleared, the run's monsters standing in their rooms,
    /// a rope back up at the start and a portal that appears when the boss falls. All rules (who you may fight, XP, loot)
    /// stay in the simulation; this only shows them.
    /// </summary>
    public class DungeonView : MonoBehaviour
    {
        public static DungeonView I { get; private set; }
        public static readonly Vector3 Origin = new Vector3(900, 0, 0);
        const float Corridor = 7f, WallH = 2.4f, WallT = 0.6f, DoorW = 3.2f;

        Simulation _sim; WorldLayout _L; PlayerController _player; PopulationPresenter _pres;
        DelveRun _built; int _deathsAtBuild;
        Transform _root;
        NavMeshDataInstance _nav;
        readonly List<MonsterView> _foes = new List<MonsterView>();
        readonly List<GameObject> _gates = new List<GameObject>();
        GameObject _exitPortal;
        readonly List<NavMeshBuildSource> _sources = new List<NavMeshBuildSource>();
        Bounds _bounds;

        public static void Create(Simulation sim, WorldLayout layout, Transform root, PlayerController player, PopulationPresenter pres)
        {
            var v = new GameObject("Dungeon").AddComponent<DungeonView>();
            v.transform.SetParent(root);
            v._sim = sim; v._L = layout; v._player = player; v._pres = pres;
            I = v;
        }

        public MonsterView Foe(int idx) => idx >= 0 && idx < _foes.Count ? _foes[idx] : null;
        public bool Inside => _built != null;

        void OnDestroy()
        {
            if (_nav.valid) _nav.Remove();
            if (I == this) I = null;
        }

        void Update()
        {
            var h = _sim?.Human;
            if (h == null) return;
            if (h.Delve != _built)
            {
                if (_built != null) Teardown(h.Delve == null && h.Deaths == _deathsAtBuild);
                if (h.Delve != null) Build(h.Delve);
            }
            if (_built == null) return;
            for (int d = 0; d < _gates.Count; d++)
            {
                bool open = _built.Room > d;
                if (_gates[d].activeSelf == open) _gates[d].SetActive(!open);
            }
            if (_exitPortal && _exitPortal.activeSelf != _built.Complete) _exitPortal.SetActive(_built.Complete);
        }

        // ---------------- layout ----------------
        struct Room { public Vector3 C; public float Half; public Vector3 In, Out; }

        List<Room> Plan(DelveRun run)
        {
            var rnd = new System.Random(run.Seed);
            var rooms = new List<Room>();
            var c = Origin; Vector3 dirIn = Vector3.zero;
            for (int i = 0; i < run.Rooms; i++)
            {
                bool boss = i == run.Rooms - 1;
                float half = boss ? 10f : 6.5f + (float)rnd.NextDouble() * 1.5f;
                if (i > 0)
                {
                    var prev = rooms[i - 1];
                    c = prev.C + prev.Out * (prev.Half + Corridor + half);
                }
                var dirOut = rnd.NextDouble() < 0.5 ? Vector3.right : Vector3.forward;   // winds east and north, never doubles back
                rooms.Add(new Room { C = c, Half = half, In = -dirIn, Out = dirOut });
                dirIn = dirOut;
            }
            return rooms;
        }

        void Build(DelveRun run)
        {
            _built = run; _deathsAtBuild = _sim.Human.Deaths;
            _root = new GameObject("dungeon floor").transform; _root.SetParent(transform);
            _sources.Clear(); _foes.Clear(); _gates.Clear(); _exitPortal = null;
            var node = _sim.Db.Nodes[run.Node];
            var tint = MeshKit.Hex(node.Color, new Color(0.35f, 0.33f, 0.3f));
            var stone = Color.Lerp(new Color(0.32f, 0.31f, 0.3f), tint, 0.35f);
            var floor = Color.Lerp(new Color(0.24f, 0.22f, 0.2f), tint, 0.25f);
            var rooms = Plan(run);
            var rnd = new System.Random(run.Seed ^ 0x5bd1);
            _bounds = new Bounds(Origin, Vector3.one);
            for (int i = 0; i < rooms.Count; i++)
            {
                var r = rooms[i];
                bool boss = i == rooms.Count - 1;
                Floor(r.C, new Vector3(r.Half * 2, 0.4f, r.Half * 2), boss ? Color.Lerp(floor, new Color(0.35f, 0.1f, 0.1f), 0.35f) : floor);
                // four walls, with a doorway toward the corridor in and out
                foreach (var side in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                {
                    bool door = (i > 0 && side == r.In) || (i < rooms.Count - 1 && side == r.Out);
                    Wall(r.C + side * r.Half, side, r.Half * 2 + WallT, door, stone);
                }
                // corridor to the next room and its portcullis
                if (i < rooms.Count - 1)
                {
                    var next = rooms[i + 1];
                    var a = r.C + r.Out * r.Half; var b = next.C - r.Out * next.Half;
                    var mid = (a + b) * 0.5f; float len = Vector3.Distance(a, b);
                    var along = r.Out == Vector3.right ? new Vector3(len + 0.2f, 0.4f, DoorW + 0.4f) : new Vector3(DoorW + 0.4f, 0.4f, len + 0.2f);
                    Floor(mid, along, floor * 0.9f);
                    var side = Vector3.Cross(Vector3.up, r.Out);
                    var wsize = r.Out == Vector3.right ? new Vector3(len, WallH, WallT) : new Vector3(WallT, WallH, len);
                    Solid(mid + side * (DoorW * 0.5f + WallT * 0.5f) + Vector3.up * WallH * 0.5f, wsize, stone, "corridor wall");
                    Solid(mid - side * (DoorW * 0.5f + WallT * 0.5f) + Vector3.up * WallH * 0.5f, wsize, stone, "corridor wall");
                    _gates.Add(Gate(a + r.Out * 0.6f, r.Out));
                }
                Decorate(r, boss, rnd, stone);
            }
            // the monsters, standing in their rooms
            for (int f = 0; f < run.Foes.Count; f++)
            {
                var foe = run.Foes[f];
                var r = rooms[Mathf.Clamp(foe.Room, 0, rooms.Count - 1)];
                Vector3 pos;
                if (foe.Boss) pos = r.C + r.Out * (r.Half * 0.4f);
                else
                {
                    float spread = r.Half - 2.5f;
                    pos = r.C + new Vector3(((float)rnd.NextDouble() * 2 - 1) * spread, 0, ((float)rnd.NextDouble() * 0.5f + 0.2f) * spread * (rnd.NextDouble() < 0.5 ? 1 : -1));
                }
                _foes.Add(null);
                _pendingFoes.Add((f, foe, pos));
            }
            // a rope back up in the first room, a portal at the end once the boss is down
            var start = rooms[0];
            var ropePos = start.C - start.Out * (start.Half - 1.6f);
            Portal(ropePos, "Rope back to the surface", new Color(0.75f, 0.6f, 0.35f), false);
            var last = rooms[rooms.Count - 1];
            _exitPortal = Portal(last.C - last.Out * (last.Half * 0.45f), "Portal to the surface", new Color(0.4f, 0.8f, 1f), true);
            _exitPortal.SetActive(run.Complete);
            // walkable floor for the player and the monsters
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.35f; settings.agentHeight = 1.8f; settings.agentClimb = 0.5f; settings.agentSlope = 30f;
            _bounds.Expand(new Vector3(4, 12, 4));
            var data = NavMeshBuilder.BuildNavMeshData(settings, _sources, _bounds, Vector3.zero, Quaternion.identity);
            if (_nav.valid) _nav.Remove();
            _nav = NavMesh.AddNavMeshData(data);
            foreach (var (idx, foe, pos) in _pendingFoes)
            {
                var md = _sim.Db.Monsters[foe.Monster];
                var mv = new GameObject("dungeon monster").AddComponent<MonsterView>();
                mv.transform.SetParent(_root, false);
                mv.BindDelve(_sim, _L, _pres, run.Location, md, idx, pos, foe.Boss);
                _foes[idx] = mv;
            }
            _pendingFoes.Clear();
            _player.WarpTo(ropePos + start.Out * 2.2f);
        }

        readonly List<(int idx, DelveFoe foe, Vector3 pos)> _pendingFoes = new List<(int, DelveFoe, Vector3)>();

        void Teardown(bool walkOut)
        {
            var run = _built;
            _built = null;
            _foes.Clear(); _gates.Clear(); _exitPortal = null;
            if (_root) Destroy(_root.gameObject);
            if (_nav.valid) _nav.Remove();
            if (!walkOut || run == null) return;
            // back out beside the delve entrance
            var p = _L.NodePos(run.Location, run.Node, 0);
            _player.WarpTo(_L.Ground(p.x + 1.5f, p.z + 1.5f));
        }

        // ---------------- pieces ----------------
        void Floor(Vector3 center, Vector3 size, Color col)
        {
            var go = MeshKit.Spawn("floor", MeshKit.Box(col), _root, center + Vector3.down * size.y * 0.5f, null, false);
            go.transform.localScale = size;
            go.AddComponent<BoxCollider>();
            go.AddComponent<Interactable>().Kind = InteractKind.Ground;
            _sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(center + Vector3.down * size.y * 0.5f, Quaternion.identity, Vector3.one), size = size, area = 0 });
            _bounds.Encapsulate(new Bounds(center, size));
        }

        GameObject Solid(Vector3 center, Vector3 size, Color col, string name)
        {
            var go = MeshKit.Spawn(name, MeshKit.Box(col), _root, center);
            go.transform.localScale = size;
            go.AddComponent<BoxCollider>();
            _sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one), size = size + new Vector3(0.3f, 2f, 0.3f), area = 1 });
            return go;
        }

        void Wall(Vector3 mid, Vector3 side, float length, bool door, Color col)
        {
            var along = Vector3.Cross(Vector3.up, side);
            Vector3 Size(float len) => Mathf.Abs(along.x) > 0.5f ? new Vector3(len, WallH, WallT) : new Vector3(WallT, WallH, len);
            var up = Vector3.up * WallH * 0.5f;
            if (!door) { Solid(mid + up, Size(length), col, "wall"); return; }
            float seg = (length - DoorW) * 0.5f;
            Solid(mid + along * (DoorW * 0.5f + seg * 0.5f) + up, Size(seg), col, "wall");
            Solid(mid - along * (DoorW * 0.5f + seg * 0.5f) + up, Size(seg), col, "wall");
        }

        GameObject Gate(Vector3 pos, Vector3 dir)
        {
            var mb = new MeshBuilder();
            var iron = new Color(0.22f, 0.22f, 0.24f);
            for (int k = -3; k <= 3; k++) mb.Box(new Vector3(k * 0.45f, WallH * 0.5f, 0), new Vector3(0.1f, WallH, 0.1f), iron);
            mb.Box(new Vector3(0, WallH * 0.75f, 0), new Vector3(DoorW, 0.12f, 0.12f), iron);
            mb.Box(new Vector3(0, WallH * 0.3f, 0), new Vector3(DoorW, 0.12f, 0.12f), iron);
            var go = MeshKit.Spawn("portcullis", mb.Build("portcullis"), _root, pos);
            go.transform.rotation = Quaternion.LookRotation(dir);
            var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, WallH * 0.5f, 0); bc.size = new Vector3(DoorW, WallH, 0.3f);
            var ob = go.AddComponent<NavMeshObstacle>(); ob.shape = NavMeshObstacleShape.Box; ob.center = bc.center; ob.size = new Vector3(DoorW + 0.4f, WallH, 0.6f); ob.carving = true;
            return go;
        }

        GameObject Portal(Vector3 pos, string label, Color col, bool exit)
        {
            var mb = new MeshBuilder();
            if (exit)
            {
                mb.Cylinder(Vector3.zero, 1.3f, 1.3f, 0.2f, 16, new Color(0.3f, 0.3f, 0.34f));
                mb.Box(new Vector3(-1f, 1.3f, 0), new Vector3(0.3f, 2.6f, 0.3f), new Color(0.3f, 0.3f, 0.34f));
                mb.Box(new Vector3(1f, 1.3f, 0), new Vector3(0.3f, 2.6f, 0.3f), new Color(0.3f, 0.3f, 0.34f));
            }
            else
            {
                mb.Box(new Vector3(0, 1.8f, 0), new Vector3(0.1f, 3.6f, 0.1f), col);
                mb.Cylinder(Vector3.zero, 0.5f, 0.5f, 0.25f, 10, new Color(0.4f, 0.35f, 0.3f));
            }
            var go = MeshKit.Spawn(exit ? "exit portal" : "rope", mb.Build("portal"), _root, pos);
            if (exit)
            {
                var glow = MeshKit.Part("glow", go.transform, MeshKit.Box(col), new Vector3(0, 1.3f, 0), new Vector3(1.7f, 2.4f, 0.08f), null, MeshKit.Glow(col));
                glow.AddComponent<Spin>();
            }
            var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.2f, 0); bc.size = new Vector3(exit ? 2.4f : 1.0f, 2.4f, 1.0f);
            var it = go.AddComponent<Interactable>();
            it.Kind = InteractKind.Portal; it.Label = label; it.Reach = 2.2f; it.Id = exit ? "exit" : "rope";
            return go;
        }

        void Decorate(Room r, bool boss, System.Random rnd, Color stone)
        {
            // corner pillars and wall torches
            for (int k = 0; k < 4; k++)
            {
                var corner = r.C + new Vector3((k & 1) == 0 ? -1 : 1, 0, (k & 2) == 0 ? -1 : 1) * (r.Half - 1.0f);
                Solid(corner + Vector3.up * 1.6f, new Vector3(1f, 3.2f, 1f), stone * 0.85f, "pillar");
                var torch = corner + Vector3.up * 2.3f + (r.C - corner).normalized * 0.7f;
                MeshKit.Spawn("torch", MeshKit.Ball(new Color(1f, 0.65f, 0.2f), 4, 6), _root, torch, MeshKit.Glow(new Color(1f, 0.55f, 0.15f)), false).transform.localScale = Vector3.one * 0.35f;
            }
            // bones and rubble, a dais for the boss
            int junk = rnd.Next(2, 5);
            for (int j = 0; j < junk; j++)
            {
                var p = r.C + new Vector3(((float)rnd.NextDouble() * 2 - 1) * (r.Half - 2), 0.12f, ((float)rnd.NextDouble() * 2 - 1) * (r.Half - 2));
                var bone = MeshKit.Spawn("bones", MeshKit.Box(new Color(0.85f, 0.82f, 0.72f)), _root, p, null, false);
                bone.transform.localScale = new Vector3(0.6f, 0.12f, 0.15f);
                bone.transform.rotation = Quaternion.Euler(0, (float)rnd.NextDouble() * 180, 0);
            }
            if (boss)
            {
                var dais = MeshKit.Spawn("dais", MeshKit.Box(new Color(0.4f, 0.15f, 0.15f)), _root, r.C + r.Out * (r.Half * 0.4f) + Vector3.up * 0.02f, null, false);
                dais.transform.localScale = new Vector3(5f, 0.05f, 5f);
            }
        }
    }

    /// <summary>Slow spin for portal glows.</summary>
    public class Spin : MonoBehaviour
    {
        void Update() => transform.Rotate(0, 60 * Time.deltaTime, 0, Space.Self);
    }
}
