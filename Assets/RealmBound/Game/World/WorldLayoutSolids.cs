using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Sim;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// What takes up room on the ground: buildings, fountains, stations, counters, and (added while the world is built) the tents,
    /// boulders, huts and trees that dress it. Everything that stands somewhere asks here first, so a rock never grows out of a
    /// waystone, nobody stands in a fountain, and a new place gets the same without any extra work.
    /// </summary>
    public partial class WorldLayout
    {
        /// <summary>A footprint: a turned box, rounded off at <see cref="R"/> from its centre (a circle is a box with R = half its side).</summary>
        public struct Solid
        {
            public Vector2 C, Half; public float Cos, Sin, R;
            /// <summary>The walkable mesh has a hole here too, so walkers can be sent round it.</summary>
            public bool Nav;
            public bool Covers(float x, float z, float pad)
            {
                float dx = x - C.x, dz = z - C.y, r = R + pad;
                if (dx * dx + dz * dz >= r * r) return false;
                float lx = Mathf.Max(0, Mathf.Abs(dx * Cos - dz * Sin) - Half.x), lz = Mathf.Max(0, Mathf.Abs(dx * Sin + dz * Cos) - Half.y);
                return lx * lx + lz * lz < pad * pad || lx <= 0 && lz <= 0;
            }
        }

        const float SolidCell = 8f, MaxPad = 2f;
        public const float FountainR = 3.2f;
        /// <summary>Places with a fountain at their centre, so routes can walk round it.</summary>
        public readonly HashSet<string> Fountains = new HashSet<string>();
        readonly Dictionary<long, List<Solid>> _solids = new Dictionary<long, List<Solid>>(), _scenery = new Dictionary<long, List<Solid>>(), _things = new Dictionary<long, List<Solid>>();
        readonly Dictionary<string, Vector3> _boothPos = new Dictionary<string, Vector3>(), _shopPos = new Dictionary<string, Vector3>();
        Dictionary<string, Vector3> _nodeHome, _monsterHome, _npcHome;
        readonly Dictionary<(string, int), Vector3> _idle = new Dictionary<(string, int), Vector3>();

        static long SolidKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        static void Put(Dictionary<long, List<Solid>> grid, Solid s)
        {
            float r = s.R + MaxPad;
            for (int cx = Mathf.FloorToInt((s.C.x - r) / SolidCell); cx <= Mathf.FloorToInt((s.C.x + r) / SolidCell); cx++)
                for (int cz = Mathf.FloorToInt((s.C.y - r) / SolidCell); cz <= Mathf.FloorToInt((s.C.y + r) / SolidCell); cz++)
                {
                    long k = SolidKey(cx, cz);
                    if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<Solid>(4);
                    list.Add(s);
                }
        }

        static Solid Circle(Vector3 p, float r, bool nav = false) => new Solid { C = new Vector2(p.x, p.z), Half = new Vector2(r, r), Cos = 1, Sin = 0, R = r, Nav = nav };
        static Solid Boxed(Vector3 p, Vector2 size, float yaw, bool nav = false) =>
            new Solid { C = new Vector2(p.x, p.z), Half = size / 2, Cos = Mathf.Cos(yaw * Mathf.Deg2Rad), Sin = Mathf.Sin(yaw * Mathf.Deg2Rad), R = size.magnitude / 2, Nav = nav };

        static bool Hit(Dictionary<long, List<Solid>> grid, float x, float z, float pad, Vector2? ignoreAt, bool navOnly = false)
        {
            if (!grid.TryGetValue(SolidKey(Mathf.FloorToInt(x / SolidCell), Mathf.FloorToInt(z / SolidCell)), out var list)) return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (navOnly && !list[i].Nav) continue;
                if (ignoreAt.HasValue && (list[i].C - ignoreAt.Value).sqrMagnitude < 0.5f) continue;
                if (list[i].Covers(x, z, pad)) return true;
            }
            return false;
        }

        /// <summary>Is something standing here already (within <paramref name="pad"/>, at most 2)? <paramref name="ignoreAt"/>: skip whatever is centred there.</summary>
        public bool Occupied(float x, float z, float pad, Vector2? ignoreAt = null) =>
            Hit(_solids, x, z, pad, ignoreAt) || Hit(_scenery, x, z, pad, ignoreAt) || Hit(_things, x, z, pad, ignoreAt);

        /// <summary>The nearest free ground to a spot (the spot itself if it's free, or if there's nowhere better close by).</summary>
        public Vector3 ClearSpot(Vector3 p, float pad, float maxMove = 14f, float offRoad = 0f, bool level = false, Vector3? from = null)
        {
            var hall = BelowAt(p);
            level = level && hall == null;
            if (!Occupied(p.x, p.z, pad) && !(level && (TooSteep(p.x, p.z) || from.HasValue && !Climbable(from.Value, p.x, p.z)))) return p;
            float road = offRoad > 0 && hall == null ? Mathf.Min(offRoad, RoadDist(p.x, p.z)) : 0;   // don't push something into the road to free it
            for (float r = 0.4f; r <= maxMove; r += 0.4f)
            {
                int n = Mathf.Clamp(Mathf.CeilToInt(r * Mathf.PI * 2 / 0.7f), 8, 48);
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2 / n, x = p.x + Mathf.Cos(a) * r, z = p.z + Mathf.Sin(a) * r;
                    if (Occupied(x, z, pad)) continue;
                    if (hall != null)
                    {
                        var o = Below[hall];
                        if (Mathf.Abs(x - o.x) > HallHalf - 1.2f || Mathf.Abs(z - o.z) > HallHalf - 1.2f) continue;
                        return new Vector3(x, p.y, z);
                    }
                    if (Height(x, z) < 0.3f || road > 0 && RoadDist(x, z) < road || level && (TooSteep(x, z) || from.HasValue && !Climbable(from.Value, x, z))) continue;
                    return Ground(x, z);
                }
            }
            return level ? ClearSpot(p, pad, maxMove, offRoad) : p;   // nothing level near: free ground will do
        }

        /// <summary>Whether someone could walk straight up (or down) to a spot from the middle of its place.</summary>
        bool Climbable(Vector3 from, float x, float z)
        {
            const float Step = 1.5f, Most = 0.8f;
            float dx = x - from.x, dz = z - from.z, len = Mathf.Sqrt(dx * dx + dz * dz), h = Sample(from.x, from.z);
            int n = Mathf.CeilToInt(len / Step);
            for (int k = 1; k <= n; k++)
            {
                float h2 = Sample(from.x + dx * k / n, from.z + dz * k / n);
                if (Mathf.Abs(h2 - h) > Most * len / n) return false;
                h = h2;
            }
            return true;
        }

        /// <summary>Too steep to walk on (the walkable mesh stops at 42 degrees).</summary>
        bool TooSteep(float x, float z)
        {
            const float D = 1.5f, Most = 0.75f;
            float h = Sample(x, z);
            return Mathf.Abs(Sample(x + D, z) - h) > Most * D || Mathf.Abs(Sample(x - D, z) - h) > Most * D || Mathf.Abs(Sample(x, z + D) - h) > Most * D || Mathf.Abs(Sample(x, z - D) - h) > Most * D;
        }

        /// <summary>Does a straight walk cut through something the walkable mesh goes round (a fountain, a building, a stall)?</summary>
        public bool CrossesSolid(Vector3 a, Vector3 b)
        {
            float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            int n = Mathf.CeilToInt(len / 0.7f);
            for (int i = 1; i < n; i++)
            {
                float t = i / (float)n;
                float x = Mathf.Lerp(a.x, b.x, t), z = Mathf.Lerp(a.z, b.z, t);
                if (Hit(_solids, x, z, 0.1f, null, true) || Hit(_scenery, x, z, 0.1f, null, true)) return true;
            }
            return false;
        }

        bool Roofed(Vector3 p) => InteriorAt(p) != null || Tower != null && Tower.InFootprint(p, 0.3f);

        /// <summary>The fixed things: buildings and fountains, then stations and counters moved clear of them.</summary>
        void PlanSolids()
        {
            foreach (var pz in Plazas) if (pz.City || IsMarketTown(pz)) Fountains.Add(pz.Id);
            if (Db.Locations.ContainsKey("velmora_estate")) Fountains.Add("velmora_estate");
            foreach (var id in Fountains) Put(_solids, Circle(Center(id), FountainR, true));
            foreach (var kv in Buildings)
            {
                bool walkIn = Interiors.ContainsKey(kv.Key);   // walk-in rooms have their own door checks; the rest stand on a plinth
                Put(_solids, Boxed(kv.Value.pos, kv.Value.size + (walkIn ? Vector2.zero : Vector2.one * 1.2f), kv.Value.yaw, !walkIn));
            }
            if (Db.Locations.TryGetValue("sunken_chapel", out var chapel)) Put(_solids, Boxed(Center(chapel.Id), new Vector2(12.5f, 18.5f), 20));   // its raised floor
            if (Tower != null)
            {
                Put(_solids, Circle(Tower.Base, SpireTower.Apothem + 0.6f));
                Put(_solids, Boxed(Tower.W(0, 0, SpireTower.Apothem + 1.4f), new Vector2(3.4f, 4f), Tower.Yaw));   // its front steps
            }
            foreach (var l in Db.LocationList)
            {
                foreach (var st in l.Stations)
                {
                    var key = l.Id + "|" + st;
                    if (!_stationPos.TryGetValue(key, out var p) || _stationFace.ContainsKey(key) || Roofed(p)) continue;
                    p = _stationPos[key] = ClearSpot(OffRing(l, p, 2.4f), 1.2f);
                    Put(_solids, Circle(p, 1.15f, true));
                }
                if (Interiors.ContainsKey(l.Id)) continue;
                var c = Center(l.Id);
                var facing = CounterFacing(l); var side = Vector3.Cross(Vector3.up, facing);
                float yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
                if ((l.Bank || l.Exchange) && !l.Underground)
                {
                    var p = l.Stations.Count > 0 ? c + facing * 4f : c - facing * 2.8f;   // outposts: booth in front of the forge row
                    p = _boothPos[l.Id] = ClearSpot(Ground(p.x, p.z), 1.6f);
                    Put(_solids, Boxed(p - facing * 0.4f, new Vector2(l.Exchange ? 5f : 3.5f, 1.8f), yaw, true));   // the booth and its clerk
                }
                foreach (var shop in Db.Shops.Values)
                {
                    if (shop.Location != l.Id) continue;
                    var off = l.Stations.Count > 0 ? side * -5.5f + facing * 1.5f : side * -2.6f - facing * 1.5f;   // keep clear of station rows
                    var p = _shopPos[shop.Id] = ClearSpot(Ground(c.x + off.x, c.z + off.z), 1.3f);
                    Put(_solids, Boxed(p - facing * 0.4f, new Vector2(2.4f, 1.8f), yaw, true));
                }
            }
            foreach (var l in Db.LocationList)
                foreach (var npc in l.Npcs)
                    if (_npcPos.TryGetValue(npc.Id, out var p)) _npcPos[npc.Id] = OffRing(l, p, 1.2f);
            _nodeHome = new Dictionary<string, Vector3>(_nodePos); _monsterHome = new Dictionary<string, Vector3>(_monsterPos); _npcHome = new Dictionary<string, Vector3>(_npcPos);
            Settle();
        }

        /// <summary>Where routes walk round a fountain.</summary>
        const float FountainWalk = FountainR + 1.0f;

        /// <summary>In a place with a fountain: move a spot out past the path round it, so the way round stays free.</summary>
        Vector3 OffRing(LocationDef l, Vector3 p, float clear)
        {
            if (!Fountains.Contains(l.Id)) return p;
            var c = Center(l.Id); var d = p - c; d.y = 0;
            if (d.magnitude >= FountainWalk + clear) return p;
            d = (d.sqrMagnitude < 0.01f ? Vector3.back : d.normalized) * (FountainWalk + clear);
            return Ground(c.x + d.x, c.z + d.z);
        }

        /// <summary>Which way a place's open-air counters face: towards Brackenford.</summary>
        public Vector3 CounterFacing(LocationDef l)
        {
            var d = Vector3.zero - Center(l.Id); d.y = 0;
            return d.sqrMagnitude < 1 ? Vector3.back : d.normalized;
        }
        public Vector3 BoothPos(string loc) => _boothPos.TryGetValue(loc, out var p) ? p : Center(loc);
        public Vector3 ShopPos(ShopDef shop) => _shopPos.TryGetValue(shop.Id, out var p) ? p : Center(shop.Location);

        // ---------------- scenery, added by the world builder ----------------
        public void ClearScenery() { _scenery.Clear(); }
        public void AddScenery(Vector3 p, float radius) => Put(_scenery, Circle(p, radius));
        /// <summary>A solid box (a collider): the walkable mesh goes round it too.</summary>
        public void AddSolid(Vector3 centre, Vector2 size, float yaw) => Put(_scenery, Boxed(centre, size, yaw, true));

        /// <summary>Register the footprint of every prop in a mesh (one per placement, see <see cref="MeshBuilder.Parts"/>): the part of it
        /// between shin and head height. Flat things (a mud wallow, a pool of lava) take up no room.</summary>
        public void AddScenery(MeshBuilder mb)
        {
            if (mb.Parts == null) return;
            for (int k = 0; k < mb.Parts.Count; k++)
            {
                var (t0, m) = mb.Parts[k];
                int t1 = k + 1 < mb.Parts.Count ? mb.Parts[k + 1].firstIndex : mb.T.Count;
                if (t1 <= t0 || m.isIdentity) continue;
                var o = new Vector3(m.m03, 0, m.m23);
                float baseY = Ground(o.x, o.z).y, lo = baseY + 0.25f, hi = baseY + 2.1f;
                var fwd = new Vector2(m.m02, m.m22);   // the prop's own forward: measure along its sides
                float yaw = fwd.sqrMagnitude > 0.01f ? Mathf.Atan2(fwd.x, fwd.y) : 0, cos = Mathf.Cos(yaw), sin = Mathf.Sin(yaw);
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                void Take(Vector3 p)
                {
                    float dx = p.x - o.x, dz = p.z - o.z, lx = dx * cos - dz * sin, lz = dx * sin + dz * cos;
                    x0 = Mathf.Min(x0, lx); x1 = Mathf.Max(x1, lx); z0 = Mathf.Min(z0, lz); z1 = Mathf.Max(z1, lz);
                }
                void Edge(Vector3 a, Vector3 b)
                {
                    if (a.y > b.y) { var s = a; a = b; b = s; }
                    if (b.y < lo || a.y > hi) return;
                    float h = b.y - a.y;
                    Take(h < 1e-4f || a.y >= lo ? a : Vector3.Lerp(a, b, (lo - a.y) / h));
                    Take(h < 1e-4f || b.y <= hi ? b : Vector3.Lerp(a, b, (hi - a.y) / h));
                }
                for (int i = t0; i < t1; i += 3) { Vector3 a = mb.V[mb.T[i]], b = mb.V[mb.T[i + 1]], c = mb.V[mb.T[i + 2]]; Edge(a, b); Edge(b, c); Edge(c, a); }
                if (x1 < x0) continue;
                var half = new Vector2((x1 - x0) / 2, (z1 - z0) / 2);
                if (half.x > 14 || half.y > 14) continue;
                float mx = (x0 + x1) / 2, mz = (z0 + z1) / 2;
                var foot = new Solid { C = new Vector2(o.x + mx * cos + mz * sin, o.z - mx * sin + mz * cos), Half = half, Cos = cos, Sin = sin };
                // square props keep their corners; round ones (a tent, a boulder) are measured across, not corner to corner
                float far = 0;
                for (int i = t0; i < t1; i++) { var p = mb.V[mb.T[i]]; if (p.y >= lo - 0.5f && p.y <= hi) far = Mathf.Max(far, (new Vector2(p.x, p.z) - foot.C).sqrMagnitude); }
                foot.R = far > 0 ? Mathf.Min(Mathf.Sqrt(far), half.magnitude) : half.magnitude;
                Put(_scenery, foot);
            }
        }

        /// <summary>How much room a resource takes.</summary>
        public static float NodeRoom(ResourceNodeDef nd)
        {
            switch (nd.Model)
            {
                case "rock": return 1.35f;
                case "stall": case "digsite": case "course": return 1.5f;
                case "willow": return 1.2f;      // its branches hang low
                default: return 0.9f;
            }
        }

        /// <summary>Move people, resources and monsters off whatever is in their way: each to the nearest free ground. Always starts from
        /// where they were first placed, so entering the world again gives the same spots.</summary>
        public void Settle()
        {
            _things.Clear(); _idle.Clear();
            foreach (var l in Db.LocationList)
                foreach (var npc in l.Npcs)
                {
                    if (!_npcHome.TryGetValue(npc.Id, out var p) || Roofed(p)) continue;
                    p = _npcPos[npc.Id] = ClearSpot(p, 0.5f);
                    Put(_things, Circle(p, 0.45f));
                }
            foreach (var l in Db.LocationList)
                foreach (var np in l.Nodes)
                {
                    var nd = Db.Nodes[np.Node];
                    if (nd.Model == "fishspot") continue;
                    float room = NodeRoom(nd);
                    for (int i = 0; i < np.Count; i++)
                    {
                        var key = Key(l.Id, np.Node, i);
                        if (!_nodeHome.TryGetValue(key, out var p) || Tower != null && Tower.InFootprint(p, 0.3f)) continue;
                        p = _nodePos[key] = ClearSpot(p, room, 20f, room + 1.5f, true, Center(l.Id));
                        Put(_things, Circle(p, room));
                    }
                }
            foreach (var l in Db.LocationList)
                foreach (var mp in l.Monsters)
                {
                    float room = Db.Monsters.TryGetValue(mp.Monster, out var md) ? Mathf.Clamp(0.5f * md.Scale, 0.5f, 1.2f) : 0.5f;
                    for (int i = 0; i < mp.Count; i++)
                    {
                        var key = Key(l.Id, mp.Monster, i);
                        if (!_monsterHome.TryGetValue(key, out var p) || Tower != null && Tower.InFootprint(p, 0.3f)) continue;
                        _monsterPos[key] = ClearSpot(p, room);
                    }
                }
        }

        // ---------------- walking round a fountain ----------------
        /// <summary>A route that runs through a place with a fountain goes round it: the stretch inside the ring becomes an arc from where
        /// the road comes in to where the next one leaves (or stops at the edge, if the journey ends there).</summary>
        bool RoundFountain(List<string> route, List<Vector3> pts, int i, float u, float seg, ref Vector3 p)
        {
            const float Ring = FountainWalk;
            for (int end = 0; end < 2; end++)
            {
                int at = i + end;
                if (!Fountains.Contains(route[at])) continue;
                float d = (end == 0 ? u : 1 - u) * seg;   // how far along the road from the fountain's centre
                if (d >= Ring) continue;
                float? into = at > 0 ? RingAngle(route, pts, at, at - 1, Ring) : (float?)null, outOf = at + 1 < pts.Count ? RingAngle(route, pts, at, at + 1, Ring) : (float?)null;
                float from = into ?? outOf ?? 0, to = outOf ?? from;
                float t = end == 1 ? 0.5f * (1 - d / Ring) : 0.5f + 0.5f * d / Ring;   // half the arc on the way in, half on the way out
                float a = Mathf.LerpAngle(from * Mathf.Rad2Deg, to * Mathf.Rad2Deg, t) * Mathf.Deg2Rad;
                p = new Vector3(pts[at].x + Mathf.Cos(a) * Ring, p.y, pts[at].z + Mathf.Sin(a) * Ring);
                return true;
            }
            return false;
        }

        /// <summary>The direction from a place's centre to where its road to a neighbour crosses a ring round it.</summary>
        float RingAngle(List<string> route, List<Vector3> pts, int at, int other, float ring)
        {
            float u = Mathf.Clamp01(ring / Mathf.Max(0.01f, Vector3.Distance(pts[at], pts[other])));
            var q = RoadBetween(route[at], route[other], u, out var on) ? on : new Vector2(Mathf.Lerp(pts[at].x, pts[other].x, u), Mathf.Lerp(pts[at].z, pts[other].z, u));
            return Mathf.Atan2(q.y - pts[at].z, q.x - pts[at].x);
        }
    }
}
