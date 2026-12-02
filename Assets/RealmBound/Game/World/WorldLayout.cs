using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// Deterministic placement of everything the simulation talks about: the same node index or monster index
    /// always maps to the same spot, so AI adventurers materialise exactly where their abstract action says.
    /// </summary>
    public class WorldLayout
    {
        public readonly ContentDb Db;
        public const float WaterLevel = 0f;
        public const float DistanceAttackReach = 13f;
        public readonly Rect Bounds = new Rect(-175, -150, 555, 370);   // east of x = 205 is the Emberreach
        public readonly List<Vector2> River = new List<Vector2> { new Vector2(-175, 120), new Vector2(-140, 95), new Vector2(-104, 52), new Vector2(-92, 10), new Vector2(-90, -30), new Vector2(-82, -62), new Vector2(-66, -96), new Vector2(-60, -140) };
        public const float CoastZ = -112f;

        readonly Dictionary<string, Vector3> _nodePos = new Dictionary<string, Vector3>();
        readonly Dictionary<string, Vector3> _monsterPos = new Dictionary<string, Vector3>();
        readonly Dictionary<string, Vector3> _npcPos = new Dictionary<string, Vector3>();
        readonly Dictionary<string, Vector3> _stationPos = new Dictionary<string, Vector3>();
        public readonly Dictionary<string, (Vector3 pos, float yaw, Vector2 size)> Buildings = new Dictionary<string, (Vector3, float, Vector2)>();

        float[,] _grid;
        const float Cell = 1f;

        public WorldLayout(ContentDb db)
        {
            Db = db;
            BuildGrid();
            foreach (var l in db.LocationList) Place(l);
        }

        void BuildGrid()
        {
            int w = (int)(Bounds.width / Cell) + 2, h = (int)(Bounds.height / Cell) + 2;
            _grid = new float[w, h];
            for (int i = 0; i < w; i++)
                for (int j = 0; j < h; j++)
                    _grid[i, j] = Height(Bounds.xMin + i * Cell, Bounds.yMin + j * Cell);
        }

        /// <summary>Fast bilinear height lookup (precomputed).</summary>
        public float Sample(float x, float z)
        {
            float fx = (x - Bounds.xMin) / Cell, fz = (z - Bounds.yMin) / Cell;
            int w = _grid.GetLength(0), h = _grid.GetLength(1);
            fx = Mathf.Clamp(fx, 0, w - 1.001f); fz = Mathf.Clamp(fz, 0, h - 1.001f);
            int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz;
            float a = Mathf.Lerp(_grid[ix, iz], _grid[ix + 1, iz], tx), b = Mathf.Lerp(_grid[ix, iz + 1], _grid[ix + 1, iz + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        public Vector3 Center(string loc)
        {
            var l = Db.Locations[loc];
            return Ground(l.X, l.Z);
        }

        public Vector3 Ground(float x, float z) => new Vector3(x, _grid != null ? Mathf.Max(Sample(x, z), WaterLevel - 0.3f) : Height(x, z), z);

        // ---------------- terrain ----------------
        public float DistToRiver(float x, float z)
        {
            float best = float.MaxValue;
            var p = new Vector2(x, z);
            for (int i = 0; i < River.Count - 1; i++) best = Mathf.Min(best, DistSeg(p, River[i], River[i + 1]));
            return best;
        }

        static float DistSeg(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        public float RawHeight(float x, float z)
        {
            float h = Mathf.PerlinNoise(x * 0.012f + 31.7f, z * 0.012f + 11.3f) * 9f
                    + Mathf.PerlinNoise(x * 0.04f + 7.1f, z * 0.04f + 3.9f) * 2.2f
                    + Mathf.PerlinNoise(x * 0.11f, z * 0.11f) * 0.5f;
            h += Mathf.Clamp01((z - 120f) / 60f) * 14f * Mathf.PerlinNoise(x * 0.03f + 5, z * 0.03f + 9);  // northern highlands
            h += Mathf.Clamp01((x - 120f) / 50f) * 8f;                                                         // eastern hills
            h += Mathf.Clamp01((x - 250f) / 70f) * 12f * Mathf.Clamp01((z - (CoastZ + 25f)) / 40f);              // Emberreach mountains, falling to the sea
            return h + 1.2f;
        }

        public float Height(float x, float z)
        {
            float h = RawHeight(x, z);
            // flatten around every location (towns, quarries, camps)
            float wSum = 0, hFlat = 0;
            foreach (var l in Db.LocationList)
            {
                float d = Vector2.Distance(new Vector2(x, z), new Vector2(l.X, l.Z));
                float r = l.Radius * (l.Kind == LocationKind.Town || l.Region == "town" ? 2.2f : 1.6f) + 6f;
                if (d > r) continue;
                float w = 1 - Mathf.SmoothStep(0, 1, d / r);
                wSum += w; hFlat += w * Mathf.Max(1.4f, RawHeight(l.X, l.Z) * 0.6f + 0.8f);
            }
            // Brackenford sits on a broad plateau
            float town = Mathf.Clamp01(1 - (new Vector2(x, z).magnitude - 40f) / 30f);
            if (town > 0) { wSum += town * 2; hFlat += town * 2 * 2.0f; }
            if (wSum > 0) h = Mathf.Lerp(h, hFlat / wSum, Mathf.Clamp01(wSum));
            // river and coast carve below the water line
            float dr = DistToRiver(x, z);
            if (dr < 14f) h = Mathf.Lerp(-2.2f, h, Mathf.SmoothStep(0, 1, (dr - 5f) / 9f));
            float coast = CoastZ + Mathf.Sin(x * 0.05f) * 5f;
            if (z < coast + 14f) h = Mathf.Lerp(-3.5f, h, Mathf.SmoothStep(0, 1, (z - coast) / 14f));
            return h;
        }

        public bool IsWater(float x, float z) => Height(x, z) < WaterLevel - 0.2f;

        /// <summary>Nearest point that is in water, used to put fishing spots on the river/coast.</summary>
        public Vector3 NearestWater(Vector3 from, int seed)
        {
            var best = from; float bd = float.MaxValue;
            var rnd = new System.Random(seed);
            for (int i = 0; i < 120; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2, r = 4 + (float)rnd.NextDouble() * 40;
                float x = from.x + Mathf.Cos(a) * r, z = from.z + Mathf.Sin(a) * r;
                float h = Height(x, z);
                if (h > -0.6f || h < -2.8f) continue;
                float d = (x - from.x) * (x - from.x) + (z - from.z) * (z - from.z);
                if (d < bd) { bd = d; best = new Vector3(x, WaterLevel, z); }
            }
            return best;
        }

        // ---------------- placement ----------------
        void Place(LocationDef l)
        {
            var c = new Vector3(l.X, 0, l.Z);
            int k = 0;
            int seed = l.Id.GetHashCode();
            float baseAngle = (seed & 0xffff) / 65535f * Mathf.PI * 2;
            var used = new List<Vector3>();
            Vector3 Spiral(float minR)
            {
                for (int tries = 0; tries < 40; tries++)
                {
                    float r = minR + 2.6f * Mathf.Sqrt(k + 1);
                    float ang = baseAngle + k * 2.39996f;
                    k++;
                    var p = c + new Vector3(Mathf.Cos(ang) * r, 0, Mathf.Sin(ang) * r);
                    if (used.All(u => (u - p).sqrMagnitude > 9f) && Height(p.x, p.z) > 0.3f) { used.Add(p); return Ground(p.x, p.z); }
                }
                return Ground(c.x, c.z);
            }
            foreach (var np in l.Nodes)
            {
                var nd = Db.Nodes[np.Node];
                for (int i = 0; i < np.Count; i++)
                {
                    Vector3 p;
                    if (nd.Model == "fishspot")
                    {
                        var w = NearestWater(c + new Vector3(i * 3.1f - np.Count * 1.5f, 0, (i % 2) * 3f), seed + i * 17 + np.Node.GetHashCode());
                        p = new Vector3(w.x, WaterLevel, w.z);
                    }
                    else p = Spiral(3f);
                    _nodePos[Key(l.Id, np.Node, i)] = p;
                }
            }
            foreach (var mp in l.Monsters)
                for (int i = 0; i < mp.Count; i++) _monsterPos[Key(l.Id, mp.Monster, i)] = Spiral(4f);
            // stations & npcs sit near the centre, buildings behind them (facing the square)
            var toSquare = (Vector3.zero - c); toSquare.y = 0;
            var facing = toSquare.sqrMagnitude < 1 ? Vector3.back : toSquare.normalized;
            int si = 0;
            foreach (var st in l.Stations)
            {
                var side = Vector3.Cross(Vector3.up, facing);
                var p = c - facing * 2.5f + side * (si - (l.Stations.Count - 1) / 2f) * 3.2f;
                _stationPos[l.Id + "|" + st] = Ground(p.x, p.z);
                si++;
            }
            int ni = 0;
            foreach (var npc in l.Npcs)
            {
                var side = Vector3.Cross(Vector3.up, facing);
                var p = c + side * (2.5f + ni * 2f) - facing * 1f;
                _npcPos[npc.Id] = Ground(p.x, p.z);
                ni++;
            }
            bool building = l.Kind == LocationKind.Bank || l.Kind == LocationKind.Exchange || l.Kind == LocationKind.Shop || (l.Kind == LocationKind.Station && l.Region == "thornvale" && new Vector2(l.X, l.Z).magnitude < 45) || l.Id == "tipsy_trout";
            if (building && new Vector2(l.X, l.Z).magnitude < 45)
            {
                var bp = c - facing * 7.5f;
                float yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
                var size = l.Kind == LocationKind.Exchange ? new Vector2(14, 10) : l.Kind == LocationKind.Bank ? new Vector2(11, 8) : new Vector2(8, 7);
                Buildings[l.Id] = (Ground(bp.x, bp.z), yaw, size);
            }
        }

        static string Key(string loc, string id, int i) => loc + "|" + id + "|" + i;

        public Vector3 NodePos(string loc, string node, int idx) => _nodePos.TryGetValue(Key(loc, node, idx), out var p) ? p : Center(loc);
        public Vector3 MonsterHome(string loc, string mon, int idx) => _monsterPos.TryGetValue(Key(loc, mon, idx), out var p) ? p : Center(loc);
        public Vector3 NpcPos(string npc) => _npcPos.TryGetValue(npc, out var p) ? p : Vector3.zero;
        public Vector3 StationPos(string loc, string station) => _stationPos.TryGetValue(loc + "|" + station, out var p) ? p : Center(loc);
        public IEnumerable<(string loc, string station, Vector3 pos)> Stations() => _stationPos.Select(kv => (kv.Key.Split('|')[0], kv.Key.Split('|')[1], kv.Value));

        /// <summary>Where a working adventurer stands relative to the thing they work on.</summary>
        public Vector3 WorkSpot(Vector3 target, Vector3 locCenter, int salt, float dist = 1.4f)
        {
            var dir = locCenter - target; dir.y = 0;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir = Quaternion.Euler(0, (salt % 7 - 3) * 25f, 0) * dir.normalized;
            var p = target + dir * dist;
            if (Height(p.x, p.z) < 0.1f) { p = target + dir * (dist + 3.5f); }
            return Ground(p.x, p.z);
        }

        /// <summary>Stable idle spot inside a location for a given adventurer.</summary>
        public Vector3 IdleSpot(string loc, int adventurerId)
        {
            var l = Db.Locations[loc];
            var r = new System.Random(adventurerId * 7919 + loc.GetHashCode());
            float a = (float)r.NextDouble() * Mathf.PI * 2, d = (float)(0.3 + r.NextDouble() * 0.7) * l.Radius * 0.8f;
            var p = new Vector3(l.X + Mathf.Cos(a) * d, 0, l.Z + Mathf.Sin(a) * d);
            if (Height(p.x, p.z) < 0.2f) p = new Vector3(l.X, 0, l.Z);
            return Ground(p.x, p.z);
        }

        /// <summary>Position along a travel route at fraction t (0..1) of total distance.</summary>
        public Vector3 AlongRoute(List<string> route, float t, int salt)
        {
            if (route == null || route.Count == 0) return Vector3.zero;
            if (route.Count == 1) return Center(route[0]);
            var pts = route.Select(Center).ToList();
            float total = 0; for (int i = 0; i < pts.Count - 1; i++) total += Vector3.Distance(pts[i], pts[i + 1]);
            float target = Mathf.Clamp01(t) * total, acc = 0;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                float seg = Vector3.Distance(pts[i], pts[i + 1]);
                if (acc + seg >= target)
                {
                    var p = Vector3.Lerp(pts[i], pts[i + 1], (target - acc) / Mathf.Max(0.01f, seg));
                    var side = Vector3.Cross(Vector3.up, (pts[i + 1] - pts[i]).normalized) * ((salt % 5) - 2) * 0.6f;
                    p += side;
                    return Ground(p.x, p.z);
                }
                acc += seg;
            }
            return pts[pts.Count - 1];
        }

        public string NearestLocation(Vector3 p, float slack = 1.6f)
        {
            string best = null; float bd = float.MaxValue;
            foreach (var l in Db.LocationList)
            {
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(l.X, l.Z));
                if (d < l.Radius * slack + 4 && d < bd) { bd = d; best = l.Id; }
            }
            return best;
        }
    }
}
