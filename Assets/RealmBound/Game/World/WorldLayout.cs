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
    public partial class WorldLayout
    {
        public readonly ContentDb Db;
        public const float WaterLevel = 0f;
        public const float DistanceAttackReach = 13f;
        // The realm: southern sea (with Dawnmere Isle), western highlands, northern peaks, the Emberreach to the east (x > 205)
        // and beyond it the Sunfall Coast (x > 400): low coastal country round Corvane, with the Kettle Hills to the north.
        // North of the Kettle Hills, past the Rimegate, the snowy Rimefell rises to Rimehold on its hill (z > 290).
        // North of Highcrown, through Brindlegate, the Carnel Vale holds Goldhallow among the north-western peaks.
        // Across the southern sea from Stormbreak Cove lies the Glasswaste, a desert island with Zarathel in the middle (z < -230).
        public readonly Rect Bounds = new Rect(-760, -585, 1520, 1155);
        // the Brackwater flows from Lake Mirrowmere, past Brackenford's west side, into the sea
        public readonly List<Vector2> River = new List<Vector2> { new Vector2(-236, 287), new Vector2(-224, 250), new Vector2(-206, 205), new Vector2(-190, 160), new Vector2(-175, 120), new Vector2(-148, 90), new Vector2(-128, 52), new Vector2(-130, 14), new Vector2(-108, -30), new Vector2(-84, -62), new Vector2(-66, -96), new Vector2(-60, -140) };
        // the Sunwater rises in the Kettle Hills and reaches the sea between Orrin's Ford and Corvane
        public readonly List<Vector2> River2 = new List<Vector2> { new Vector2(628, 142), new Vector2(582, 110), new Vector2(530, 86), new Vector2(498, 52), new Vector2(482, 16), new Vector2(468, -36), new Vector2(460, -80), new Vector2(456, -130) };
        public const float CoastZ = -112f;
        public static readonly Vector2 Lake = new Vector2(-250, 340); public const float LakeR = 56f, IsletR = 16f;   // Lake Mirrowmere and the Azure Spire's islet
        public static readonly Vector2 Isle = new Vector2(-20, -250); public const float IsleR = 78f;                 // Dawnmere Isle (tutorial)
        public static readonly Vector2 Fen = new Vector2(-590, 10); public const float FenR = 120f;                   // Blackfen lowland
        public static readonly Vector2 Tarn = new Vector2(705, 455); public const float TarnR = 40f;                  // Glimmer Tarn, high in the Rimefell
        public static readonly Vector2 Vale = new Vector2(-540, 410); public const float ValeR = 170f;               // the Carnel Vale: a green upland bowl among the north-western peaks

        public static readonly Vector2 Glasswaste = new Vector2(357, -395), GlasswasteR = new Vector2(262, 165);      // the desert island round Zarathel
        /// <summary>How far out from the middle of the Glasswaste a point is: 0 at its heart, 1 out in the surf, more beyond.</summary>
        public static float GlasswasteAt(float x, float z)
        {
            float dx = Mathf.Abs(x - Glasswaste.x) / GlasswasteR.x, dz = Mathf.Abs(z - Glasswaste.y) / GlasswasteR.y;
            if (dx > 1.2f || dz > 1.2f) return 2f;
            return Mathf.Pow(dx * dx * dx + dz * dz * dz, 1f / 3f) + (Mathf.PerlinNoise(x * 0.022f + 3f, z * 0.022f + 7f) - 0.5f) * 0.12f;   // a ragged shore
        }

        /// <summary>Roads between linked places, and the bridges (or causeways) that carry them over water.</summary>
        public readonly List<(Vector2 a, Vector2 b)> Roads = new List<(Vector2, Vector2)>();
        public readonly List<Bridge> Bridges = new List<Bridge>();
        public struct Bridge { public Vector3 A, B; public float Width; }
        /// <summary>Town plazas (a location whose Town names itself): where streets, houses and walls go.</summary>
        public readonly List<LocationDef> Plazas = new List<LocationDef>();

        readonly Dictionary<string, Vector3> _nodePos = new Dictionary<string, Vector3>();
        readonly Dictionary<string, Vector3> _monsterPos = new Dictionary<string, Vector3>();
        readonly Dictionary<string, Vector3> _npcPos = new Dictionary<string, Vector3>();
        readonly Dictionary<string, Vector3> _stationPos = new Dictionary<string, Vector3>();
        public readonly Dictionary<string, (Vector3 pos, float yaw, Vector2 size)> Buildings = new Dictionary<string, (Vector3, float, Vector2)>();
        /// <summary>Ferry landings: where you stand on the jetty, where the boat floats, and which way it points.</summary>
        public readonly Dictionary<string, (Vector3 dock, Vector3 boat, float yaw)> Ferries = new Dictionary<string, (Vector3, Vector3, float)>();

        float[,] _grid;
        const float Cell = 2f;
        // locations bucketed on a coarse grid so the per-sample flattening only looks at nearby places
        const float Bucket = 64f;
        readonly Dictionary<long, List<LocationDef>> _buckets = new Dictionary<long, List<LocationDef>>();

        public WorldLayout(ContentDb db)
        {
            Db = db;
            foreach (var l in db.LocationList)
            {
                if (l.Town == l.Id) Plazas.Add(l);
                if (l.Town != null) _townSize[l.Town] = (_townSize.TryGetValue(l.Town, out var n) ? n : 0) + 1;
                if (IsUpperFloor(l)) continue;   // tower floors stand on their landmark's ground
                float reach = l.Radius * 2.2f + 8f;
                for (int bx = Mathf.FloorToInt((l.X - reach) / Bucket); bx <= Mathf.FloorToInt((l.X + reach) / Bucket); bx++)
                    for (int bz = Mathf.FloorToInt((l.Z - reach) / Bucket); bz <= Mathf.FloorToInt((l.Z + reach) / Bucket); bz++)
                    {
                        long k = ((long)bx << 32) ^ (uint)bz;
                        if (!_buckets.TryGetValue(k, out var list)) _buckets[k] = list = new List<LocationDef>();
                        list.Add(l);
                    }
            }
            PlanBelow();
            BuildGrid();
            BuildRoads();
            foreach (var l in db.LocationList) Place(l);
            FlattenPads();
            PlanTower();
            PlanSolids();
        }

        static readonly List<LocationDef> NoLocs = new List<LocationDef>();
        List<LocationDef> Near(float x, float z) => _buckets.TryGetValue(((long)Mathf.FloorToInt(x / Bucket) << 32) ^ (uint)Mathf.FloorToInt(z / Bucket), out var l) ? l : NoLocs;

        public LocationDef PlazaOf(LocationDef l) => l.Town != null && Db.Locations.TryGetValue(l.Town, out var p) ? p : null;
        readonly Dictionary<string, int> _townSize = new Dictionary<string, int>();
        /// <summary>How far a town's streets and houses reach from its plaza: a city is walled and wide, a market town
        /// (many buildings round its square, like Brackenford) is broad, a village is small.</summary>
        public float TownReach(LocationDef plaza) => plaza.City ? 82f : IsMarketTown(plaza) ? 56f : 36f;
        public bool IsMarketTown(LocationDef plaza) => !plaza.City && _townSize.TryGetValue(plaza.Id, out var n) && n >= 6;

        // ---------------- roads and bridges ----------------
        public static Vector2 RoadPoint(Vector2 a, Vector2 b, float t)
        {
            var ab = b - a;
            return a + ab * t + new Vector2(-ab.y, ab.x).normalized * Mathf.Sin(t * Mathf.PI) * 3f;   // gentle curve
        }

        public float RoadDist(float x, float z)
        {
            var p = new Vector2(x, z); float best = float.MaxValue;
            foreach (var (a, b) in Roads)
            {
                var ab = b - a;
                // cheap reject: outside the segment's padded box
                if (p.x < Mathf.Min(a.x, b.x) - 12 || p.x > Mathf.Max(a.x, b.x) + 12 || p.y < Mathf.Min(a.y, b.y) - 12 || p.y > Mathf.Max(a.y, b.y) + 12) continue;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, RoadPoint(a, b, t)));
            }
            return best;
        }

        void BuildRoads()
        {
            foreach (var l in Db.LocationList)
                foreach (var t in l.Links)
                {
                    if (string.CompareOrdinal(l.Id, t) >= 0 || !Db.Locations.TryGetValue(t, out var o)) continue;
                    if (l.Ferry == o.Id || o.Ferry == l.Id) continue;   // crossed by ferry, not on foot
                    if (IsUpperFloor(l) || IsUpperFloor(o)) continue;     // up the stairs, not along a road
                    var a = new Vector2(l.X, l.Z); var b = new Vector2(o.X, o.Z);
                    Roads.Add((a, b));
                    // walk the road and bridge every stretch of water it crosses
                    float len = Vector2.Distance(a, b); int steps = Mathf.CeilToInt(len);
                    int wetFrom = -1;
                    for (int i = 0; i <= steps; i++)
                    {
                        var q = RoadPoint(a, b, i / (float)steps);
                        bool wet = Sample(q.x, q.y) < WaterLevel + 0.15f;
                        if (wet && wetFrom < 0) wetFrom = i;
                        if ((!wet || i == steps) && wetFrom >= 0)
                        {
                            int i0 = Mathf.Max(0, wetFrom - 6), i1 = Mathf.Min(steps, i + 5);   // land well clear of the banks
                            if (i1 - i0 <= 75)
                            {
                                var p0 = RoadPoint(a, b, i0 / (float)steps); var p1 = RoadPoint(a, b, i1 / (float)steps);
                                Bridges.Add(new Bridge
                                {
                                    A = new Vector3(p0.x, Mathf.Max(Sample(p0.x, p0.y), WaterLevel + 0.3f) + 0.2f, p0.y),
                                    B = new Vector3(p1.x, Mathf.Max(Sample(p1.x, p1.y), WaterLevel + 0.3f) + 0.2f, p1.y),
                                    Width = 3.4f
                                });
                            }
                            wetFrom = -1;
                        }
                    }
                }
        }

        /// <summary>
        /// The point a fraction <paramref name="u"/> of the way along the road from one place to the next, as the road
        /// (and its bridges) was laid: false where there's no road on foot (a ferry, tower stairs).
        /// </summary>
        public bool RoadBetween(string from, string to, float u, out Vector2 p)
        {
            p = default;
            if (!Db.Locations.TryGetValue(from, out var l) || !Db.Locations.TryGetValue(to, out var o)) return false;
            if (l.Ferry == o.Id || o.Ferry == l.Id || IsUpperFloor(l) || IsUpperFloor(o)) return false;
            bool fwd = string.CompareOrdinal(l.Id, o.Id) < 0;   // roads are laid from the place with the smaller id
            var a = fwd ? l : o; var b = fwd ? o : l;
            if (!a.Links.Contains(b.Id)) return false;
            p = RoadPoint(new Vector2(a.X, a.Z), new Vector2(b.X, b.Z), fwd ? u : 1f - u);
            return true;
        }

        /// <summary>A road walker near a bridge span: moved onto the deck's centre line (and facing along it).</summary>
        bool OntoBridge(ref Vector3 p, ref Vector3 dir)
        {
            var q = new Vector2(p.x, p.z);
            foreach (var br in Bridges)
            {
                var a = new Vector2(br.A.x, br.A.z); var b = new Vector2(br.B.x, br.B.z); var ab = b - a;
                float t = Vector2.Dot(q - a, ab) / ab.sqrMagnitude;
                if (t < 0 || t > 1) continue;
                var c = a + ab * t;
                if (Vector2.Distance(q, c) > br.Width * 0.5f + 3f) continue;
                p.x = c.x; p.z = c.y;
                var d = new Vector3(ab.x, 0, ab.y);
                dir = Vector3.Dot(d, dir) < 0 ? -d : d;
                return true;
            }
            return false;
        }

        /// <summary>Height of a bridge deck at this point, if there is one.</summary>
        public bool OnBridge(float x, float z, out float y)
        {
            var p = new Vector2(x, z);
            foreach (var br in Bridges)
            {
                var a = new Vector2(br.A.x, br.A.z); var b = new Vector2(br.B.x, br.B.z); var ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                if (Vector2.Distance(p, a + ab * t) > br.Width * 0.5f + 0.2f) continue;
                y = Mathf.Lerp(br.A.y, br.B.y, t) + 0.12f;
                return true;
            }
            y = 0; return false;
        }

        void BuildGrid()
        {
            int w = (int)(Bounds.width / Cell) + 2, h = (int)(Bounds.height / Cell) + 2;
            _grid = new float[w, h];
            for (int i = 0; i < w; i++)
                for (int j = 0; j < h; j++)
                    _grid[i, j] = Height(Bounds.xMin + i * Cell, Bounds.yMin + j * Cell);
        }

        /// <summary>
        /// Level the ground under every town building (bank, shops, halls, inns) to its floor, easing out over a few metres,
        /// so none is half sunk into a slope or perched over a drop. Whatever stood on the old ground nearby is re-seated.
        /// </summary>
        void FlattenPads()
        {
            var seated = new[] { _nodePos, _monsterPos, _npcPos, _stationPos };
            var old = seated.Select(d => d.ToDictionary(kv => kv.Key, kv => Ground(kv.Value.x, kv.Value.z).y)).ToArray();
            const float Margin = 1.2f, Blend = 3.5f;
            int gw = _grid.GetLength(0), gh = _grid.GetLength(1);
            foreach (var (pos, yaw, size) in Buildings.Values)
            {
                var inv = Quaternion.Inverse(Quaternion.Euler(0, yaw, 0));
                float hx = size.x / 2 + Margin, hz = size.y / 2 + Margin;
                float reach = Mathf.Sqrt((hx + Blend) * (hx + Blend) + (hz + Blend) * (hz + Blend));
                int i0 = Mathf.Max(0, Mathf.FloorToInt((pos.x - reach - Bounds.xMin) / Cell)), i1 = Mathf.Min(gw - 1, Mathf.CeilToInt((pos.x + reach - Bounds.xMin) / Cell));
                int j0 = Mathf.Max(0, Mathf.FloorToInt((pos.z - reach - Bounds.yMin) / Cell)), j1 = Mathf.Min(gh - 1, Mathf.CeilToInt((pos.z + reach - Bounds.yMin) / Cell));
                for (int i = i0; i <= i1; i++)
                    for (int j = j0; j <= j1; j++)
                    {
                        var q = inv * new Vector3(Bounds.xMin + i * Cell - pos.x, 0, Bounds.yMin + j * Cell - pos.z);
                        float dx = Mathf.Max(0, Mathf.Abs(q.x) - hx), dz = Mathf.Max(0, Mathf.Abs(q.z) - hz);
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        if (d >= Blend) continue;
                        _grid[i, j] = Mathf.Lerp(_grid[i, j], pos.y, Mathf.SmoothStep(0, 1, 1 - d / Blend));
                    }
            }
            for (int s = 0; s < seated.Length; s++)
                foreach (var k in seated[s].Keys.ToList())
                {
                    var p = seated[s][k];
                    if (Mathf.Abs(p.y - old[s][k]) < 0.05f) seated[s][k] = Ground(p.x, p.z);   // stood on the ground: still does
                }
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
            var tc = TowerCenter(loc);
            if (tc.HasValue) return tc.Value;
            var l = Db.Locations[loc];
            return Ground(l.X, l.Z);
        }

        public Vector3 Ground(float x, float z)
        {
            if (x > 1000f && BelowAt(x, z) != null) return new Vector3(x, 0, z);   // a hall floor below ground
            float h = _grid != null ? Mathf.Max(Sample(x, z), WaterLevel - 0.3f) : Height(x, z);
            if (Bridges.Count > 0 && h < WaterLevel + 1.2f && OnBridge(x, z, out var deck) && deck > h) h = deck;
            return new Vector3(x, h, z);
        }

        /// <summary>How deep into the Rimefell's snowfield a point is (0 outside, 1 well inside): snow lies there whatever the height.</summary>
        public static float Snowfield(float x, float z) => Mathf.Clamp01((z - 320f) / 50f) * Mathf.Clamp01((x - 330f) / 40f);

        static float Bump(float x, float z, Vector2 c, float r) { float d = Vector2.Distance(new Vector2(x, z), c); return d >= r ? 0 : Mathf.SmoothStep(0, 1, 1 - d / r); }

        // ---------------- terrain ----------------
        public float DistToRiver(float x, float z)
        {
            float best = float.MaxValue;
            var p = new Vector2(x, z);
            for (int i = 0; i < River.Count - 1; i++) best = Mathf.Min(best, DistSeg(p, River[i], River[i + 1]));
            if (x > 380) for (int i = 0; i < River2.Count - 1; i++) best = Mathf.Min(best, DistSeg(p, River2[i], River2[i + 1]));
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
            float sunfall = Mathf.Clamp01((x - 430f) / 80f);                                                      // the Sunfall Coast: lowland by the sea
            float lowCoast = 1f - sunfall * 0.85f * Mathf.Clamp01((90f - z) / 120f);
            h += Mathf.Clamp01((x - 120f) / 50f) * 8f * lowCoast;                                              // eastern hills
            h += Mathf.Clamp01((x - 250f) / 70f) * 12f * Mathf.Clamp01((z - (CoastZ + 25f)) / 40f) * (1f - sunfall * 0.9f);   // Emberreach mountains, falling to the sea
            h += Bump(x, z, new Vector2(655, 225), 150f) * 12f * (0.5f + 0.5f * Mathf.PerlinNoise(x * 0.04f + 6f, z * 0.04f + 1f));   // the Kettle Hills
            h += Mathf.Clamp01((z - 380f) / 140f) * 34f * (0.55f + 0.45f * Mathf.PerlinNoise(x * 0.02f + 3f, z * 0.02f + 8f));   // the northern peaks
            h += Mathf.Clamp01((-650f - x) / 90f) * 22f * (0.5f + 0.5f * Mathf.PerlinNoise(x * 0.025f, z * 0.025f + 4f));      // western highlands
            h += Bump(x, z, new Vector2(170, 340), 140f) * 9f * (0.4f + 0.6f * Mathf.PerlinNoise(x * 0.05f + 1f, z * 0.05f + 2f)); // the Gnarl Hills
            h += Bump(x, z, new Vector2(-445, 190), 115f) * 5f;                                                    // Highcrown's hill
            float fen = Bump(x, z, Fen, FenR);
            if (fen > 0) h = Mathf.Lerp(h, 0.8f + Mathf.PerlinNoise(x * 0.06f, z * 0.06f) * 1.4f, Mathf.Clamp01(fen * 1.6f));   // Blackfen lowland
            float dt = Vector2.Distance(new Vector2(x, z), Tarn);
            if (dt < TarnR + 90f) h = Mathf.Lerp(h, Mathf.Min(h, 4f), Mathf.SmoothStep(0, 1, (TarnR + 90f - dt) / 90f));   // Glimmer Tarn's wide cold bowl
            float dv = Vector2.Distance(new Vector2(x, z), Vale);
            if (dv < ValeR) h = Mathf.Lerp(h, Mathf.Min(h, 5f + 4f * Mathf.PerlinNoise(x * 0.03f + 2f, z * 0.03f + 5f)), Mathf.SmoothStep(0, 1, (ValeR - dv) / 70f));   // the Carnel Vale's floor
            if (GlasswasteAt(x, z) < 1.1f)
            {
                // dunes: long crests running across the wind, a steep face on one side
                float warp = Mathf.PerlinNoise(x * 0.016f + 4f, z * 0.016f + 2f) * 5f;
                float crest = Mathf.Repeat(z * 0.032f + x * 0.011f + warp, 1f);
                float dune = crest < 0.72f ? crest / 0.72f : (1f - crest) / 0.28f;
                h = 1.6f + Mathf.SmoothStep(0, 1, dune) * 4.2f * Mathf.PerlinNoise(x * 0.02f + 9f, z * 0.02f + 5f) + Mathf.PerlinNoise(x * 0.012f + 1f, z * 0.012f + 8f) * 4f;
            }
            return h + 1.2f;
        }

        public float Height(float x, float z)
        {
            if (x > 1000f && BelowAt(x, z) != null) return 1f;
            float h = RawHeight(x, z);
            // flatten around every location (towns, quarries, camps)
            float wSum = 0, hFlat = 0;
            foreach (var l in Near(x, z))
            {
                float d = Vector2.Distance(new Vector2(x, z), new Vector2(l.X, l.Z));
                float r = l.Radius * (l.Kind == LocationKind.Town || l.Region == "town" ? 2.2f : 1.6f) + 6f;
                if (d > r) continue;
                float w = 1 - Mathf.SmoothStep(0, 1, d / r);
                wSum += w; hFlat += w * Mathf.Max(1.4f, RawHeight(l.X, l.Z) * 0.6f + 0.8f);
            }
            // every town sits on a broad plateau (the city a little higher, on its hill)
            foreach (var pz in Plazas)
            {
                float reach = TownReach(pz), d = Vector2.Distance(new Vector2(x, z), new Vector2(pz.X, pz.Z));
                if (d > reach + 30f) continue;
                float tw = Mathf.Clamp01(1 - (d - reach) / 30f);
                // a city stands on its hill, unless it's a harbour city: that one sits low by its quays
                float level = pz.City && pz.Z > CoastZ + 120f ? RawHeight(pz.X, pz.Z) : Mathf.Max(1.4f, RawHeight(pz.X, pz.Z) * (pz.City ? 0.4f : 0.6f) + 0.8f);
                wSum += tw * 2; hFlat += tw * 2 * level;
            }
            if (wSum > 0) h = Mathf.Lerp(h, hFlat / wSum, Mathf.Clamp01(wSum));
            // Blackfen's pools (kept clear of the places people stand)
            float fen = Bump(x, z, Fen, FenR * 0.85f);
            if (fen > 0.15f && wSum < 0.3f && Mathf.PerlinNoise(x * 0.07f + 13f, z * 0.07f + 7f) < 0.36f) h = Mathf.Min(h, -0.8f);
            // river and coast carve below the water line
            float dr = DistToRiver(x, z);
            if (dr < 14f) h = Mathf.Lerp(-2.2f, h, Mathf.SmoothStep(0, 1, (dr - 5f) / 9f));
            // Lake Mirrowmere, with the Azure Spire's islet in the middle
            float dl = Vector2.Distance(new Vector2(x, z), Lake);
            if (dl < LakeR + 45f) h = Mathf.Lerp(h, Mathf.Min(h, 3.4f), Mathf.SmoothStep(0, 1, (LakeR + 45f - dl) / 45f));   // the lake sits in a gentle basin
            if (dl < LakeR + 10f)
            {
                float water = (1 - Mathf.SmoothStep(0, 1, (dl - (LakeR - 8f)) / 16f)) * Mathf.SmoothStep(0, 1, (dl - IsletR) / 6f);
                if (dl < IsletR + 6f) h = Mathf.Clamp(h, 2.2f, 3.4f);   // a low, flat islet so the bridge lands gently
                h = Mathf.Lerp(h, -2.4f, water);
            }
            // Glimmer Tarn fills the bottom of its bowl
            float dtn = Vector2.Distance(new Vector2(x, z), Tarn);
            if (dtn < TarnR + 10f) h = Mathf.Lerp(h, -2.4f, 1 - Mathf.SmoothStep(0, 1, (dtn - (TarnR - 8f)) / 16f));
            float land = h;
            float coast = CoastZ + Mathf.Sin(x * 0.05f) * 5f;
            if (z < coast + 14f) h = Mathf.Lerp(-3.5f, h, Mathf.SmoothStep(0, 1, (z - coast) / 14f));
            // Dawnmere Isle rises out of the southern sea
            float di = Vector2.Distance(new Vector2(x, z), Isle);
            if (di < IsleR) h = Mathf.Lerp(h, 1.3f + Mathf.Max(0, land - 1.3f) * 0.35f, Mathf.SmoothStep(0, 1, (IsleR - di) / 18f));
            // and the Glasswaste, further out
            float dg = GlasswasteAt(x, z);
            if (dg < 1f) h = Mathf.Lerp(-3.5f, Mathf.Max(land, 1.2f), Mathf.SmoothStep(0, 1, (1f - dg) / 0.11f));
            return h;
        }

        public bool IsWater(float x, float z) => Height(x, z) < WaterLevel - 0.2f;
        /// <summary>Open water here (the fast, precomputed version of <see cref="IsWater"/>).</summary>
        /// <summary>Does walking straight from a to b go through water (not over a bridge)?</summary>
        public bool CrossesWater(Vector3 a, Vector3 b)
        {
            float d = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            int n = Mathf.CeilToInt(d / 1.2f);
            for (int i = 1; i < n; i++) { var p = Vector3.Lerp(a, b, i / (float)n); if (WaterAt(p.x, p.z)) return true; }
            return false;
        }

        public bool WaterAt(float x, float z) => Sample(x, z) < WaterLevel - 0.2f && !OnBridge(x, z, out _);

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
            if (l.Underground) { PlaceBelow(l); return; }   // the stairwell up top is just the location's spot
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
            if (l.Ferry != null && Db.Locations.TryGetValue(l.Ferry, out var across))
            {
                var dir = new Vector3(across.X - l.X, 0, across.Z - l.Z).normalized;
                var dock = c;
                for (float d = 0; d < 90; d += 1f) { var q = c + dir * d; if (Height(q.x, q.z) < 0.5f) break; dock = q; }
                var boat = dock + dir * 6f;
                Ferries[l.Id] = (Ground(dock.x, dock.z), new Vector3(boat.x, WaterLevel, boat.z), Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
                used.Add(dock);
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
            // stations & npcs sit near the centre, buildings behind them (facing their town's plaza; elsewhere, facing Brackenford)
            var plaza = PlazaOf(l);
            var toSquare = (plaza != null ? new Vector3(plaza.X, 0, plaza.Z) : Vector3.zero) - c; toSquare.y = 0;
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
            bool building = plaza != null && plaza != l && l.Kind != LocationKind.Landmark;
            if (building)
            {
                float yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
                var ik = InteriorKindOf(l, Db);
                var size = ik.HasValue ? InteriorSize(ik.Value, l)
                         : l.Kind == LocationKind.Exchange ? new Vector2(14, 10) : l.Kind == LocationKind.Bank ? new Vector2(11, 8)
                         : l.Id == "highcrown_cathedral" ? new Vector2(12, 14) : l.Kind == LocationKind.Social ? new Vector2(10, 8) : new Vector2(8, 7);
                var bp = c - facing * (4.5f + size.y / 2);
                Buildings[l.Id] = (Ground(bp.x, bp.z), yaw, size);
                if (ik.HasValue) PlanInterior(l, ik.Value, Ground(bp.x, bp.z), yaw, size);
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
            if (Tower != null && Tower.InFootprint(p, 0.5f)) return new Vector3(p.x, StandHeight(p, target.y), p.z);
            // something else in the way on that side (the next rock, a tent): come at it from the nearest free side
            var own = new Vector2(target.x, target.z);
            if (Occupied(p.x, p.z, 0.2f, own) && InteriorAt(target) == null)
                for (int k = 1; k <= 12; k++)
                {
                    var q = target + Quaternion.Euler(0, (k % 2 == 0 ? -1 : 1) * ((k + 1) / 2) * 30f, 0) * dir * dist;
                    if (Occupied(q.x, q.z, 0.2f, own) || BelowAt(q) == null && Height(q.x, q.z) < 0.1f) continue;
                    p = q; break;
                }
            return Ground(p.x, p.z);
        }

        /// <summary>Stable idle spot inside a location for a given adventurer.</summary>
        public Vector3 IdleSpot(string loc, int adventurerId)
        {
            if (_idle.TryGetValue((loc, adventurerId), out var known)) return known;   // asked for every frame
            if (_idle.Count > 20000) _idle.Clear();
            return _idle[(loc, adventurerId)] = FindIdleSpot(loc, adventurerId);
        }

        Vector3 FindIdleSpot(string loc, int adventurerId)
        {
            var indoor = IndoorIdle(loc, adventurerId);
            if (indoor.HasValue) return indoor.Value;
            var l = Db.Locations[loc];
            var r = new System.Random(adventurerId * 7919 + loc.GetHashCode());
            if (l.Underground && Below.ContainsKey(loc)) return ClearSpot(BelowIdle(loc, r), 0.4f);
            int floor = TowerFloorOf(loc);
            if (floor >= 1 || floor == 0 && r.NextDouble() < 0.35) return Tower.SpotOn(floor, r);   // some browse the altar hall
            float a = (float)r.NextDouble() * Mathf.PI * 2, d = (float)(0.3 + r.NextDouble() * 0.7) * l.Radius * 0.8f;
            var p = new Vector3(l.X + Mathf.Cos(a) * d, 0, l.Z + Mathf.Sin(a) * d);
            if (Height(p.x, p.z) < 0.2f) p = new Vector3(l.X, 0, l.Z);
            if (floor == 0 && Tower.InFootprint(p, 1f)) return Tower.SpotOn(0, r);
            return ClearSpot(Ground(p.x, p.z), 0.4f, level: true);
        }

        /// <summary>Position along a travel route at fraction t (0..1) of total distance.</summary>
        public Vector3 AlongRoute(List<string> route, float t, int salt) => AlongRoute(route, t, salt, out _);

        /// <summary>Where a traveller is along their route; <paramref name="ferry"/> is true on a ferry crossing (in the boat, not on foot).</summary>
        public Vector3 AlongRoute(List<string> route, float t, int salt, out bool ferry)
        {
            ferry = false;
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
                    float u = (target - acc) / Mathf.Max(0.01f, seg);
                    ferry = Db.Locations.TryGetValue(route[i], out var fa) && Db.Locations.TryGetValue(route[i + 1], out var fb) && (fa.Ferry == fb.Id || fb.Ferry == fa.Id);
                    var p = Vector3.Lerp(pts[i], pts[i + 1], u);
                    // keep to the road itself (it bows to one side), so walkers cross water on its bridges, not beside them
                    if (RoadBetween(route[i], route[i + 1], u, out var onRoad)) { p.x = onRoad.x; p.z = onRoad.y; }
                    if (RoundFountain(route, pts, i, u, seg, ref p)) return Ground(p.x, p.z);
                    var along = pts[i + 1] - pts[i];
                    if (OntoBridge(ref p, ref along)) along = along.normalized;   // the road bows; the deck runs straight: keep to the deck's middle
                    var side = Vector3.Cross(Vector3.up, along.normalized) * ((Mathf.Abs(salt) % 5) - 2) * 0.4f;   // a little apart, still on the deck
                    p += side;
                    return ferry ? Ground(p.x, p.z) : ClearSpot(Ground(p.x, p.z), 0.3f, 10f);   // round a tent, a counter or a building in the way
                }
                acc += seg;
            }
            return pts[pts.Count - 1];
        }

        public string NearestLocation(Vector3 p, float slack = 1.6f)
        {
            if (Tower != null && Tower.InFootprint(p, 0.3f)) return Tower.FloorLocs[Tower.FloorAt(p)];
            var below = BelowAt(p);
            if (below != null) return below;
            string best = null; float bd = float.MaxValue;
            foreach (var l in Db.LocationList)
            {
                if (IsUpperFloor(l)) continue;
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(l.X, l.Z));
                if (d < l.Radius * slack + 4 && d < bd) { bd = d; best = l.Id; }
            }
            return best;
        }
    }
}
