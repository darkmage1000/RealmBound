using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Sim;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealmBound.Game.World
{
    /// <summary>Builds the 3D region from content data: terrain, water, roads, town, camps, scenery, interactive objects.</summary>
    public partial class WorldBuilder
    {
        readonly Simulation _sim;
        readonly WorldLayout _L;
        readonly Transform _root;
        readonly ContentDb _db;
        public readonly List<NodeView> NodeViews = new List<NodeView>();
        public readonly List<Light> NightLights = new List<Light>();
        public FieldGate FarmGate { get; private set; }
        public readonly List<(Vector3 pos, string label, Color color)> MapMarkers = new List<(Vector3, string, Color)>();
        int _seed = 1;

        public WorldBuilder(Simulation sim, WorldLayout layout, Transform root)
        {
            _sim = sim; _L = layout; _root = root; _db = sim.Db;
        }

        public void Build()
        {
            _L.ClearScenery();
            BuildTerrain();
            BuildWater();
            BuildTownBuildings();
            foreach (var pz in _L.Plazas) BuildTownQuarter(pz);
            foreach (var l in _db.LocationList) BuildLocation(l);
            BuildBridges();
            BuildFerries();
            BuildScatter();
            _L.Settle();   // now that the scenery is up: everyone and everything that stands somewhere moves clear of it
            BuildNodes();
            BuildStationsAndNpcs();
        }

        Transform Group(string name) { var g = new GameObject(name).transform; g.SetParent(_root, false); return g; }

        // ===================== terrain =====================
        static readonly Dictionary<string, Color> GroundCol = new Dictionary<string, Color>
        {
            { "grass", MeshKit.Hex("#5c9a3c") }, { "forest", MeshKit.Hex("#4f8a38") }, { "dirt", MeshKit.Hex("#7d6244") }, { "cobble", MeshKit.Hex("#8a8378") },
            { "rock", MeshKit.Hex("#8c8478") }, { "sand", MeshKit.Hex("#d9c792") }, { "riverbank", MeshKit.Hex("#7aa34c") }, { "autumn", MeshKit.Hex("#a3893f") },
            { "dead", MeshKit.Hex("#6f6c56") }, { "cave", MeshKit.Hex("#55504a") }, { "snow", MeshKit.Hex("#e6ecf0") }, { "ash", MeshKit.Hex("#4a4440") },
            { "field", MeshKit.Hex("#a39a4e") }, { "swamp", MeshKit.Hex("#4e5a36") }, { "desert", MeshKit.Hex("#dcb478") }, { "glass", MeshKit.Hex("#e8b060") }
        };

        float RoadDist(float x, float z) => _L.RoadDist(x, z);

        Color GroundColor(float x, float z, float h, Vector3 n)
        {
            bool waste = WorldLayout.GlasswasteAt(x, z) < 1.05f;   // the Glasswaste: sand wherever nothing else is
            Color bare = waste ? GroundCol["desert"] : GroundCol["grass"], c = bare;
            float bestW = 0; string locGround = null;
            foreach (var l in _db.LocationList)
            {
                float d = Vector2.Distance(new Vector2(x, z), new Vector2(l.X, l.Z));
                float r = l.Radius * (l.Ground == "forest" || l.Ground == "autumn" || l.Ground == "swamp" ? 2.6f : l.Ground == "field" ? 1.9f : 1.5f);
                if (d > r) continue;
                float w = 1 - d / r;
                if (w > bestW && GroundCol.TryGetValue(l.Ground, out var gc)) { c = Color.Lerp(bare, gc, Mathf.SmoothStep(0, 1, w * 1.6f)); bestW = w; locGround = l.Ground; }
            }
            float snowfield = WorldLayout.Snowfield(x, z);   // the Rimefell is white even down in Glimmer Tarn's bowl
            if (snowfield > 0) c = Color.Lerp(c, GroundCol["snow"], snowfield * (locGround == "cave" || locGround == "rock" || locGround == "dirt" ? 0.55f : 0.92f));
            float town = 0;
            foreach (var pz in _L.Plazas)
            {
                bool market = _L.IsMarketTown(pz);
                float inner = pz.City ? _L.TownReach(pz) - 10f : market ? 22f : 14f;
                town = Mathf.Max(town, Mathf.Clamp01(1 - (Vector2.Distance(new Vector2(x, z), new Vector2(pz.X, pz.Z)) - inner) / (market ? 10f : 8f)) * (pz.City ? 0.85f : market ? 1f : 0.7f));
            }
            if (town > 0) c = Color.Lerp(c, waste ? MeshKit.Hex("#d0b48c") : GroundCol["cobble"], town);
            if (Vector2.Distance(new Vector2(x, z), WorldLayout.Fen) < WorldLayout.FenR) c = Color.Lerp(c, GroundCol["swamp"], Mathf.Clamp01((WorldLayout.FenR - Vector2.Distance(new Vector2(x, z), WorldLayout.Fen)) / 40f) * 0.8f);
            float rd = RoadDist(x, z);
            if (rd < 3.2f) c = Color.Lerp(waste ? MeshKit.Hex("#c09a68") : GroundCol["dirt"], c, Mathf.SmoothStep(0, 1, (rd - 1.6f) / 1.6f));
            if (h < 0.9f) c = Color.Lerp(GroundCol["sand"], c, Mathf.Clamp01((h - 0.1f) / 0.8f));
            if (h < -0.2f) c = Color.Lerp(MeshKit.Hex("#8a7a5a"), MeshKit.Hex("#6a6048"), Mathf.Clamp01(-h / 3));
            float slope = 1 - n.y;
            if (slope > 0.25f) c = Color.Lerp(c, GroundCol["rock"], Mathf.Clamp01((slope - 0.25f) * 3));
            if (h > 13f && !waste) c = Color.Lerp(c, GroundCol["rock"], Mathf.Clamp01((h - 13f) / 6f));
            if (h > 20f && locGround != "ash") c = Color.Lerp(c, GroundCol["snow"], Mathf.Clamp01((h - 20f) / 4f));   // snowy Emberreach peaks
            if (x > 300f && z < 10f && !waste && locGround != "sand") c = Color.Lerp(c, GroundCol["ash"], Mathf.Clamp01((x - 300f) / 30f) * Mathf.Clamp01((10f - z) / 30f) * 0.8f);   // volcanic slopes
            float noise = Mathf.PerlinNoise(x * 0.15f, z * 0.15f) * 0.12f - 0.06f;
            return new Color(Mathf.Clamp01(c.r + noise), Mathf.Clamp01(c.g + noise * 1.2f), Mathf.Clamp01(c.b + noise * 0.6f), 1);
        }

        void BuildTerrain()
        {
            var g = Group("Terrain");
            const float step = 3f; const int chunk = 20;
            var b = _L.Bounds;
            int nx = Mathf.CeilToInt(b.width / step), nz = Mathf.CeilToInt(b.height / step);
            for (int cx = 0; cx < nx; cx += chunk)
                for (int cz = 0; cz < nz; cz += chunk)
                {
                    var mb = new MeshBuilder();
                    int w = Mathf.Min(chunk, nx - cx), d = Mathf.Min(chunk, nz - cz);
                    var verts = new Vector3[(w + 1) * (d + 1)];
                    for (int i = 0; i <= w; i++)
                        for (int j = 0; j <= d; j++)
                        {
                            float x = b.xMin + (cx + i) * step, z = b.yMin + (cz + j) * step;
                            verts[i * (d + 1) + j] = new Vector3(x, _L.Sample(x, z), z);
                        }
                    for (int i = 0; i < w; i++)
                        for (int j = 0; j < d; j++)
                        {
                            var p00 = verts[i * (d + 1) + j]; var p10 = verts[(i + 1) * (d + 1) + j];
                            var p01 = verts[i * (d + 1) + j + 1]; var p11 = verts[(i + 1) * (d + 1) + j + 1];
                            var n = Vector3.Cross(p01 - p00, p10 - p00).normalized;
                            var mid = (p00 + p11) * 0.5f;
                            var col = GroundColor(mid.x, mid.z, mid.y, n);
                            // low-poly faceted look: one colour per quad, slight variation per triangle
                            mb.Tri(p00, p01, p11, col);
                            mb.Tri(p00, p11, p10, col * 0.97f + new Color(0, 0, 0, 0.03f));
                        }
                    var mesh = mb.Build("terrain");
                    var go = MeshKit.Spawn("chunk", mesh, g, Vector3.zero);
                    go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
                    go.AddComponent<Interactable>().Kind = InteractKind.Ground;
                }
        }

        void BuildWater()
        {
            var g = Group("Water");
            const float step = 4f;
            var b = _L.Bounds;
            var mb = new MeshBuilder();
            for (float x = b.xMin; x < b.xMax; x += step)
                for (float z = b.yMin; z < b.yMax; z += step)
                {
                    float h = Mathf.Min(Mathf.Min(_L.Sample(x, z), _L.Sample(x + step, z)), Mathf.Min(_L.Sample(x, z + step), _L.Sample(x + step, z + step)));
                    if (h > WorldLayout.WaterLevel + 0.15f) continue;
                    Color D(float px, float pz) => new Color(Mathf.Clamp01(-_L.Sample(px, pz) / 3f), 0, 0, 1);
                    int s = mb.V.Count;
                    mb.V.Add(new Vector3(x, 0, z)); mb.V.Add(new Vector3(x, 0, z + step)); mb.V.Add(new Vector3(x + step, 0, z + step)); mb.V.Add(new Vector3(x + step, 0, z));
                    for (int i = 0; i < 4; i++) mb.N.Add(Vector3.up);
                    mb.C.Add(D(x, z)); mb.C.Add(D(x, z + step)); mb.C.Add(D(x + step, z + step)); mb.C.Add(D(x + step, z));
                    mb.T.Add(s); mb.T.Add(s + 1); mb.T.Add(s + 2); mb.T.Add(s); mb.T.Add(s + 2); mb.T.Add(s + 3);
                }
            var go = MeshKit.Spawn("water", mb.Build("water"), g, new Vector3(0, WorldLayout.WaterLevel, 0), MeshKit.Water, false);
        }

        // ===================== town buildings (every town's bank, shops, halls and inns) =====================
        void BuildTownBuildings()
        {
            var g = Group("Town buildings");
            foreach (var kv in _L.Buildings)
            {
                var l = _db.Locations[kv.Key];
                var (pos, yaw, size) = kv.Value;
                if (_L.Interiors.TryGetValue(kv.Key, out var interior))
                {
                    BuildInterior(interior, l, g);
                    Label(l.Name, pos + Vector3.up * (l.Kind == LocationKind.Exchange ? 8.5f : 7.5f), 0.9f, g);
                    MapMarkers.Add((pos, l.Name, l.Kind == LocationKind.Bank ? MeshKit.Hex("#f2d04a") : l.Kind == LocationKind.Exchange ? MeshKit.Hex("#4ad0f2") : MeshKit.Hex("#e8e0c8")));
                    continue;
                }
                var bb = new MeshBuilder();
                int seed = kv.Key.GetHashCode();
                switch (l.Kind)
                {
                    case LocationKind.Bank: Props.Bank(bb, size.x, size.y); break;
                    case LocationKind.Exchange: Props.Hall(bb, size.x, size.y); break;
                    case LocationKind.Station when kv.Key == "highcrown_cathedral":
                        RealmProps.Cathedral(bb, size.x, size.y);
                        break;
                    case LocationKind.Station:
                        if (l.Stations.Contains("furnace") || l.Stations.Contains("anvil") || l.Stations.Contains("tannery")) Props.Shed(bb, size.x, size.y);
                        else Props.House(bb, size.x, size.y, 3.2f, kv.Key == "thieves_guild" ? MeshKit.Hex("#8a7a6a") : Props.Plaster, kv.Key == "thieves_guild" ? Props.RoofSlate : Props.RoofRed, seed);
                        break;
                    default:
                        var roof = kv.Key == "arcanist" ? MeshKit.Hex("#5b3d8a") : kv.Key == "tailor" ? MeshKit.Hex("#8a3d6b") : kv.Key == "archery" ? MeshKit.Hex("#3d6b45") : kv.Key == "tipsy_trout" ? Props.Thatch
                                 : kv.Key == "gilded_goose" ? MeshKit.Hex("#c9a45c") : kv.Key == "highcrown_armoury" ? Props.RoofSlate : Props.RoofRed;
                        Props.House(bb, size.x, size.y, kv.Key == "tipsy_trout" || l.Kind == LocationKind.Social ? 4.2f : 3.2f, Props.Plaster, roof, seed);
                        break;
                }
                var bgo = MeshKit.Spawn(l.Name, bb.Build(l.Id), g, pos);
                bgo.transform.rotation = Quaternion.Euler(0, yaw, 0);
                AddCollider(bgo.transform, pos + Vector3.up * 2.5f, new Vector3(size.x, 5, size.y), yaw);
                Label(l.Name, pos + Vector3.up * (l.Kind == LocationKind.Exchange ? 10.5f : kv.Key == "highcrown_cathedral" ? 23f : 7.5f), 0.9f, g);
                MapMarkers.Add((pos, l.Name, l.Kind == LocationKind.Bank ? MeshKit.Hex("#f2d04a") : l.Kind == LocationKind.Exchange ? MeshKit.Hex("#4ad0f2") : MeshKit.Hex("#e8e0c8")));
            }
        }

        void AddCollider(Transform parent, Vector3 worldCenter, Vector3 size, float yaw = 0)
        {
            var go = new GameObject("col");
            go.transform.SetParent(parent, true);
            go.transform.position = worldCenter;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var bc = go.AddComponent<BoxCollider>(); bc.size = size;
            go.layer = 0;
            _L.AddSolid(worldCenter, new Vector2(size.x, size.z), yaw);
        }

        /// <summary>A fountain's basin: eight sides, so you can walk right up to its edge but not through it.</summary>
        void AddFountainCollider(Transform parent, Vector3 centre)
        {
            float across = WorldLayout.FountainR * 2, wide = across * 0.4142f;   // two crossed pairs of boxes make an octagon
            for (int i = 0; i < 4; i++) AddCollider(parent, centre + Vector3.up, new Vector3(across, 2.4f, wide), i * 45f);
        }

        public static TextMesh Label(string text, Vector3 pos, float scale, Transform parent, Color? color = null)
        {
            var go = new GameObject("label:" + text);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.fontSize = 48; tm.characterSize = 0.06f * scale; tm.color = color ?? new Color(1f, 0.92f, 0.6f);
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            go.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
            go.AddComponent<Billboard>();
            return tm;
        }

        // ===================== per-location dressing =====================
        void BuildLocation(LocationDef l)
        {
            bool member = _L.Buildings.ContainsKey(l.Id) || !string.IsNullOrEmpty(l.Inside);   // a building in another town (or a tower floor): labelled with its building
            var g = Group(l.Name);
            var c = _L.Center(l.Id);
            var mb = new MeshBuilder { Parts = new List<(int, Matrix4x4)>() };
            var r = new System.Random(l.Id.GetHashCode());
            Vector3 Around(float minR, float maxR)
            {
                for (int i = 0; i < 20; i++)
                {
                    float a = (float)r.NextDouble() * Mathf.PI * 2, d = minR + (float)r.NextDouble() * (maxR - minR);
                    var p = new Vector3(l.X + Mathf.Cos(a) * d, 0, l.Z + Mathf.Sin(a) * d);
                    if (!_L.IsWater(p.x, p.z) && RoadDist(p.x, p.z) > 3 && !NearStation(p)) return _L.Ground(p.x, p.z);
                }
                return c;
            }
            void At(Vector3 p, float yaw = 0) => mb.M = Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one);
            int dressed = mb.V.Count, kids = g.childCount;

            switch (l.Id)
            {
                case "haverley_fields":
                    BuildPaddock(l, g, mb);
                    At(c + new Vector3(l.Radius + 9, _L.Sample(l.X + l.Radius + 9, l.Z) - c.y, 4), -90); Props.House(mb, 9, 7, 3.4f, MeshKit.Hex("#b8483a"), Props.Thatch, 11);
                    for (int i = 0; i < 6; i++) { At(Around(l.Radius * 0.4f, l.Radius)); mb.Cylinder(Vector3.zero, 0.7f, 0.7f, 1f, 8, Props.Thatch); }
                    break;
                case "mudtooth_camp":
                    for (int i = 0; i < 5; i++) { At(Around(4, l.Radius)); Props.Tent(mb, MeshKit.Vary(MeshKit.Hex("#7a6a40"), r, 0.2f)); }
                    At(c); Props.Campfire(mb); AddFire(g, c);
                    break;
                case "ravens_rest":
                    At(Around(5, l.Radius), 30); Props.Ruin(mb, 3); At(Around(5, l.Radius), 100); Props.Ruin(mb, 4);
                    At(c); Props.Campfire(mb); AddFire(g, c);
                    for (int i = 0; i < 2; i++) { At(Around(4, l.Radius)); Props.Tent(mb, MeshKit.Hex("#4a3a30")); }
                    break;
                case "old_barrow":
                    for (int i = 0; i < 3; i++) { At(Around(6, l.Radius + 4), r.Next(360)); Props.Mound(mb, 4 + (float)r.NextDouble() * 2); }
                    for (int i = 0; i < 10; i++) { At(Around(2, l.Radius), r.Next(360)); Props.Grave(mb, i); }
                    for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3; At(_L.Ground(l.X + Mathf.Cos(a) * (l.Radius + 3), l.Z + Mathf.Sin(a) * (l.Radius + 3))); Props.StandingStone(mb, i); }
                    for (int i = 0; i < 3; i++) { At(Around(l.Radius, l.Radius + 8)); Props.Tree(mb, "dead", i); }
                    break;
                case "gloomhollow_mine":
                    At(c + new Vector3(0, 0, l.Radius), 180); Props.CaveMouth(mb);
                    break;
                case "gloomhollow_depths":
                    for (int i = 0; i < 9; i++) { At(Around(3, l.Radius + 3)); Props.Crystal(mb, i); }
                    At(c + new Vector3(-l.Radius, 0, 0), 90); Props.CaveMouth(mb);
                    var glow = new GameObject("verdite glow"); glow.transform.SetParent(g, false); glow.transform.position = c + Vector3.up * 4;
                    var gl = glow.AddComponent<Light>(); gl.type = LightType.Point; gl.color = MeshKit.Hex("#45d08a"); gl.range = 22; gl.intensity = 1.6f;
                    break;
                case "mossback_ridge":
                    for (int i = 0; i < 8; i++) { At(Around(4, l.Radius + 6)); Props.Rock(mb, Props.Stone, i, true, 2.2f + (float)r.NextDouble() * 1.5f); }
                    { var m = Around(l.Radius + 1, l.Radius + 4); var f = c - m; At(m, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg); Props.CaveMouth(mb); }   // the ogres' cave
                    for (int i = 0; i < 4; i++) { At(Around(l.Radius * 0.6f, l.Radius + 2), r.Next(360)); BonePile(mb, r, 1.3f); }
                    break;
                case "thornwatch":
                    At(c, 180); Props.Tower(mb);
                    break;
                case "saltmarsh_coast":
                    At(c + new Vector3(10, 0, 4), 180); Props.House(mb, 6, 5, 2.8f, MeshKit.Hex("#9ab0b8"), Props.RoofSlate, 5);
                    var dockStart = _L.Ground(l.X - 6, l.Z - 8);
                    mb.M = Matrix4x4.identity;
                    for (int i = 0; i < 9; i++) mb.Box(new Vector3(dockStart.x, 0.45f, dockStart.z - i * 1.6f), new Vector3(2.6f, 0.2f, 1.5f), MeshKit.Hex("#8a6a48"));
                    break;
                case "willowbend":
                    for (int i = 0; i < 12; i++) { At(Around(l.Radius * 0.5f, l.Radius + 6)); mb.Box(new Vector3(0, 0.6f, 0), new Vector3(0.12f, 1.2f, 0.12f), MeshKit.Hex("#7a8a3a")); }
                    break;
                case "moonwell_circle":
                    for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4; At(_L.Ground(l.X + Mathf.Cos(a) * (l.Radius + 2), l.Z + Mathf.Sin(a) * (l.Radius + 2))); Props.StandingStone(mb, 200 + i); }
                    break;
                case "builders_yard":
                    for (int i = 0; i < 3; i++) { At(Around(l.Radius * 0.6f, l.Radius + 4), r.Next(360)); for (int j = 0; j < 4; j++) mb.Box(new Vector3(0, 0.15f + j * 0.3f, 0), new Vector3(2.6f, 0.28f, 0.9f), MeshKit.Hex(j % 2 == 0 ? "#b08a5a" : "#9a7a4a")); }
                    At(Around(l.Radius * 0.7f, l.Radius + 3), 30); Props.House(mb, 6, 5, 2.8f, MeshKit.Hex("#9a7a5a"), Props.Thatch, 51);
                    break;
                case "cragmoor_outpost":
                {
                    var face = (Vector3.zero - c); face.y = 0; face.Normalize();
                    var sideV = Vector3.Cross(Vector3.up, face);
                    float yaw = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
                    At(_L.Ground(c.x - face.x * 10 + sideV.x * 6, c.z - face.z * 10 + sideV.z * 6), yaw); Props.House(mb, 8, 6, 3.2f, MeshKit.Hex("#8a7a64"), Props.RoofSlate, 21);
                    At(_L.Ground(c.x - face.x * 10 - sideV.x * 6, c.z - face.z * 10 - sideV.z * 6), yaw); Props.House(mb, 7, 6, 3f, MeshKit.Hex("#7a6a58"), Props.RoofSlate, 22);
                    for (int i = 0; i < 4; i++) { At(Around(l.Radius * 0.8f, l.Radius + 4)); Props.Tent(mb, MeshKit.Vary(MeshKit.Hex("#6a5a48"), r, 0.15f)); }
                    var fire = _L.Ground(c.x + sideV.x * 7f, c.z + sideV.z * 7f); At(fire); Props.Campfire(mb); AddFire(g, fire);
                    break;
                }
                case "velmora_estate":
                {
                    At(_L.Ground(l.X, l.Z + l.Radius + 7), 180); Props.House(mb, 16, 10, 5.2f, Props.Plaster, Props.RoofBlue, 31);
                    At(c); Props.Fountain(mb); AddFountainCollider(g, c);
                    mb.M = Matrix4x4.identity;
                    for (int i = 0; i < 16; i++)   // hedge ring with a gap toward the manor
                    {
                        float a = i * Mathf.PI / 8;
                        if (Mathf.Sin(a) > 0.85f) continue;
                        var hp = _L.Ground(l.X + Mathf.Cos(a) * (l.Radius + 2), l.Z + Mathf.Sin(a) * (l.Radius + 2));
                        mb.Box(hp + new Vector3(0, 0.6f, 0), new Vector3(2.6f, 1.2f, 1.2f), MeshKit.Hex("#3a6a2a"));
                    }
                    break;
                }
                case "elderwood":
                    for (int i = 0; i < 6; i++) { At(Around(l.Radius + 2, l.Radius + 10), r.Next(360)); Props.Tree(mb, i % 3 == 0 ? "spiritbark" : "elder", 400 + i, 1.2f); }
                    break;
                case "frostfang_ridge":
                    for (int i = 0; i < 8; i++) { At(Around(4, l.Radius + 6)); Props.Rock(mb, MeshKit.Hex("#c8d8e0"), 70 + i, true, 2f + (float)r.NextDouble() * 1.6f); }
                    At(c + new Vector3(0, 0, l.Radius), 180); Props.CaveMouth(mb);
                    break;
                case "stormcrest_spire":
                {
                    At(_L.Ground(l.X + 6, l.Z + 6), 200); Props.Tower(mb);
                    for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3; At(_L.Ground(l.X + Mathf.Cos(a) * (l.Radius + 2), l.Z + Mathf.Sin(a) * (l.Radius + 2))); Props.StandingStone(mb, 90 + i); }
                    var storm = new GameObject("storm glow"); storm.transform.SetParent(g, false); storm.transform.position = c + Vector3.up * 6;
                    var sl = storm.AddComponent<Light>(); sl.type = LightType.Point; sl.color = MeshKit.Hex("#7ad0ff"); sl.range = 18; sl.intensity = 1.4f;
                    break;
                }
                case "vault_of_echoes":
                {
                    for (int i = 0; i < 8; i++) { At(Around(3, l.Radius + 3)); Props.Crystal(mb, 120 + i, MeshKit.Hex("#8a5ae0")); }
                    for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4; At(_L.Ground(l.X + Mathf.Cos(a) * (l.Radius + 3), l.Z + Mathf.Sin(a) * (l.Radius + 3))); Props.StandingStone(mb, 130 + i); }
                    At(c + new Vector3(l.Radius, 0, 0), -90); Props.CaveMouth(mb);
                    var vg = new GameObject("void glow"); vg.transform.SetParent(g, false); vg.transform.position = c + Vector3.up * 4;
                    var vl = vg.AddComponent<Light>(); vl.type = LightType.Point; vl.color = MeshKit.Hex("#8a5ae0"); vl.range = 24; vl.intensity = 1.6f;
                    break;
                }
                case "cinderpeak_mine":
                {
                    At(c + new Vector3(l.Radius, 0, 0), -90); Props.CaveMouth(mb);
                    for (int i = 0; i < 6; i++) { At(Around(l.Radius * 0.7f, l.Radius + 5)); Props.Rock(mb, MeshKit.Hex("#3a3430"), 140 + i, true, 1.8f); }
                    var mg = new GameObject("ember glow"); mg.transform.SetParent(g, false); mg.transform.position = c + Vector3.up * 3;
                    var ml = mg.AddComponent<Light>(); ml.type = LightType.Point; ml.color = MeshKit.Hex("#ff7a30"); ml.range = 16; ml.intensity = 1.2f;
                    break;
                }
                case "cinderpeak_caldera":
                    for (int i = 0; i < 5; i++)
                    {
                        var lp = Around(3, l.Radius + 2); At(lp);
                        float rad = 1.6f + (float)r.NextDouble() * 1.4f;
                        mb.Cylinder(new Vector3(0, 0.02f, 0), rad, rad, 0.12f, 12, MeshKit.Hex("#ff6a20"), true, MeshKit.Hex("#ffb040"));
                        if (i < 3)
                        {
                            var lg = new GameObject("lava light"); lg.transform.SetParent(g, false); lg.transform.position = lp + Vector3.up * 1.5f;
                            var ll = lg.AddComponent<Light>(); ll.type = LightType.Point; ll.color = MeshKit.Hex("#ff6a20"); ll.range = 8; ll.intensity = 1.5f; lg.AddComponent<Flicker>();
                        }
                    }
                    for (int i = 0; i < 8; i++) { At(Around(l.Radius * 0.6f, l.Radius + 6)); Props.Rock(mb, MeshKit.Hex("#2a2420"), 150 + i, true, 1.5f + (float)r.NextDouble()); }
                    break;
                case "stormbreak_cove":
                {
                    At(c + new Vector3(-10, 0, 6), 90); Props.House(mb, 6, 5, 2.8f, MeshKit.Hex("#8aa0a8"), Props.RoofSlate, 41);
                    var dock = _L.Ground(l.X + 4, l.Z - 8);
                    mb.M = Matrix4x4.identity;
                    for (int i = 0; i < 9; i++) mb.Box(new Vector3(dock.x, 0.45f, dock.z - i * 1.6f), new Vector3(2.6f, 0.2f, 1.5f), MeshKit.Hex("#7a5a40"));
                    break;
                }
                case "redstone_quarry":
                    for (int i = 0; i < 5; i++) { At(Around(l.Radius * 0.7f, l.Radius + 5)); Props.Rock(mb, Props.Stone, 50 + i, true, 1.6f); }
                    At(Around(3, 6), 40); mb.Box(new Vector3(0, 0.6f, 0), new Vector3(1.4f, 0.8f, 2.2f), Props.Timber);
                    break;
            }
            if (l.Underground) BuildUndercroft(l, g, mb, c);
            DressRealm(l, g, mb, r, c);
            // monster grounds nobody dressed by hand get a look that fits what lives there
            if (mb.V.Count == dressed && g.childCount == kids && l.Monsters.Count > 0 && !l.Underground && string.IsNullOrEmpty(l.Inside) && !l.Pvp) DressLair(l, g, mb, r, c);
            if (!member) Label(l.Name, c + Vector3.up * (l.City ? 9f : 6f), l.City ? 1.6f : 1.1f, g, new Color(0.95f, 0.95f, 0.85f));
            _L.AddScenery(mb);
            if (mb.V.Count > 0) MeshKit.Spawn(l.Id + "_props", mb.Build(l.Id), g, Vector3.zero);
            if (!member) MapMarkers.Add((c, l.Name, l.DangerLevel > 0 ? MeshKit.Hex("#e06050") : MeshKit.Hex("#e8e0c8")));
        }

        void BuildPaddock(LocationDef location, Transform parent, MeshBuilder mesh)
        {
            float half = location.Radius + 2f;
            var center = _L.Center(location.Id);
            var sw = _L.Ground(center.x - half, center.z - half);
            var se = _L.Ground(center.x + half, center.z - half);
            var ne = _L.Ground(center.x + half, center.z + half);
            var nw = _L.Ground(center.x - half, center.z + half);
            float entranceZ = center.z + half * 0.55f;
            var hinge = _L.Ground(sw.x, entranceZ - FieldGate.Width / 2);
            var latch = _L.Ground(sw.x, entranceZ + FieldGate.Width / 2);

            var fence = new GameObject("Field fence").transform;
            fence.SetParent(parent, false);
            void Run(Vector3 from, Vector3 to)
            {
                int panels = Mathf.CeilToInt(Vector3.Distance(from, to) / 2.5f);
                var a = from;
                for (int i = 1; i <= panels; i++)
                {
                    var p = Vector3.Lerp(from, to, i / (float)panels);
                    var b = _L.Ground(p.x, p.z);
                    Props.FencePanel(mesh, a, b);
                    var d = b - a;
                    var size = new Vector3(0.28f, 1.5f + Mathf.Abs(d.y), new Vector2(d.x, d.z).magnitude + 0.1f);
                    AddCollider(fence, (a + b) * 0.5f + Vector3.up * 0.6f, size, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                    a = b;
                }
            }
            Run(sw, se);
            Run(se, ne);
            Run(ne, nw);
            Run(nw, latch);
            Run(hinge, sw);
            // a tall gateway with a crossbeam, so the way in is easy to spot from the road
            float top = Mathf.Max(hinge.y, latch.y) + 2.5f;
            foreach (var post in new[] { hinge, latch })
                mesh.Box(new Vector3(post.x, (post.y + top) / 2f - 0.2f, post.z), new Vector3(0.26f, top - post.y + 0.4f, 0.26f), Props.Timber);
            mesh.Box(new Vector3(hinge.x, top, (hinge.z + latch.z) / 2f), new Vector3(0.3f, 0.24f, FieldGate.Width + 0.9f), Props.Timber);
            FarmGate = FieldGate.Build(fence, hinge, latch, location.Id, center, half, _sim.Player);
        }

        void AddFire(Transform g, Vector3 p)
        {
            var go = new GameObject("fire light"); go.transform.SetParent(g, false); go.transform.position = p + Vector3.up * 1.2f;
            var li = go.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex("#ff9a40"); li.range = 9; li.intensity = 1.4f;
            go.AddComponent<Flicker>();
        }

        // ===================== scatter (merged per chunk) =====================
        void BuildScatter()
        {
            var g = Group("Scenery");
            var b = _L.Bounds;
            const float chunk = 60f, cell = 5.5f, Mainland = -345f;   // the mainland is laid out first, on its own dice, so new land further south never moves a tree
            var rnd = new System.Random(99);
            var chunks = new List<(float, float)>();
            for (float cx = b.xMin; cx < b.xMax; cx += chunk) for (float cz = Mainland; cz < b.yMax; cz += chunk) chunks.Add((cx, cz));
            int mainland = chunks.Count;
            for (float cx = b.xMin; cx < b.xMax; cx += chunk) for (float cz = b.yMin; cz < Mainland - 1f; cz += chunk) chunks.Add((cx, cz));
            for (int at = 0; at < chunks.Count; at++)
                {
                    var (cx, cz) = chunks[at];
                    if (at == mainland) rnd = new System.Random(57);
                    var mb = new MeshBuilder();
                    var colliders = new List<Vector3>();
                    for (float x = cx; x < cx + chunk; x += cell)
                        for (float z = cz; z < cz + chunk; z += cell)
                        {
                            float px = x + (float)rnd.NextDouble() * cell, pz = z + (float)rnd.NextDouble() * cell;
                            float h = _L.Sample(px, pz);
                            if (h < 0.6f || InTown(px, pz)) continue;
                            if (RoadDist(px, pz) < 4f) continue;
                            string ground = "grass"; bool inLoc = false;
                            foreach (var l in _db.LocationList)
                            {
                                float d = Vector2.Distance(new Vector2(px, pz), new Vector2(l.X, l.Z));
                                if (d < l.Radius + 3) inLoc = true;
                                if (d < l.Radius * 2.6f && (l.Ground == "forest" || l.Ground == "autumn" || l.Ground == "dead" || l.Ground == "snow" || l.Ground == "ash" || l.Ground == "swamp")) ground = l.Ground;
                                if (d < l.Radius * 2.2f && l.Ground == "field") ground = "field";
                            }
                            if (inLoc) continue;
                            if (ground == "grass" && Vector2.Distance(new Vector2(px, pz), WorldLayout.Fen) < WorldLayout.FenR) ground = "swamp";
                            if (WorldLayout.GlasswasteAt(px, pz) < 1.05f) { DesertScatter(mb, new Vector3(px, h, pz), colliders, rnd); continue; }
                            double roll = rnd.NextDouble();
                            float density = ground == "forest" ? 0.5f : ground == "autumn" ? 0.45f : ground == "field" ? 0f : ground == "swamp" ? 0.14f : h > 22 ? 0.03f : h > 12 ? 0.1f : 0.08f;
                            var pos = new Vector3(px, h, pz);
                            mb.M = Matrix4x4.TRS(pos, Quaternion.Euler(0, (float)rnd.NextDouble() * 360, 0), Vector3.one);
                            if (roll < density)
                            {
                                string kind = ground == "autumn" ? (rnd.NextDouble() < 0.6 ? "maple" : "oak") : ground == "dead" || ground == "ash" || (ground == "swamp" && rnd.NextDouble() < 0.6) ? "dead" : ground == "swamp" ? "willow" : ground == "snow" || h > 11 || WorldLayout.Snowfield(px, pz) > 0.5f ? "pine" : rnd.NextDouble() < 0.3 ? "oak" : rnd.NextDouble() < 0.25 ? "pine" : "normal";
                                Props.Tree(mb, kind, rnd.Next(), 1.1f);
                                colliders.Add(pos); _L.AddScenery(pos, 0.5f);
                            }
                            else if (roll < density + 0.1) Props.Bush(mb, rnd.Next());
                            else if (roll < density + 0.18 && ground == "grass" && WorldLayout.Snowfield(px, pz) < 0.5f) Props.Flowers(mb, rnd.Next());
                            else if (roll < density + 0.3 && ground == "swamp") RealmProps.Reeds(mb, rnd.Next());
                            else if (roll < density + 0.21) { int rs = rnd.Next(); float size = 0.6f + (float)rnd.NextDouble(); Props.Rock(mb, Props.Stone, rs, true, size); _L.AddScenery(pos, size * 0.8f); }
                        }
                    if (mb.V.Count == 0) continue;
                    var go = MeshKit.Spawn("scatter", mb.Build("scatter"), g, Vector3.zero);
                    foreach (var p in colliders)
                    {
                        var cgo = new GameObject("trunk"); cgo.transform.SetParent(go.transform, false); cgo.transform.position = p + Vector3.up * 1.5f;
                        var cc = cgo.AddComponent<CapsuleCollider>(); cc.radius = 0.45f; cc.height = 3f;
                    }
                }
        }

        // ===================== interactive resources =====================
        void BuildNodes()
        {
            var g = Group("Resources");
            foreach (var l in _db.LocationList)
                foreach (var np in l.Nodes)
                {
                    var nd = _db.Nodes[np.Node];
                    if (Characters.PopulationPresenter.PickpocketMonster(_db, l.Id, nd.Id) != null) continue;   // guards on patrol: robbed where they walk, not at a post
                    for (int i = 0; i < np.Count; i++)
                    {
                        var pos = _L.NodePos(l.Id, nd.Id, i);
                        var go = new GameObject($"{nd.Name} {i}");
                        go.transform.SetParent(g, false);
                        go.transform.position = pos;
                        go.transform.rotation = Quaternion.Euler(0, (l.Id.GetHashCode() + i * 47) % 360, 0);
                        var view = go.AddComponent<NodeView>();
                        view.Init(_sim, l.Id, nd, i);
                        NodeViews.Add(view);
                        var it = go.AddComponent<Interactable>();
                        it.Kind = InteractKind.Node; it.Location = l.Id; it.Id = nd.Id; it.Index = i; it.Label = nd.Name;
                        it.Reach = nd.Model == "fishspot" ? 3.2f : nd.Model == "rock" ? 1.9f : 2.2f;
                        if (nd.Skill == "woodcutting" || nd.Skill == "mining") it.WorkDist = Characters.ActivityAnim.WorkDistance(nd);
                        if (nd.Model == "fishspot") { var sc = go.AddComponent<SphereCollider>(); sc.radius = 1.6f; sc.isTrigger = false; }
                        else if (nd.Model == "rock")
                        {
                            float height = nd.Products.Contains("rune_essence") ? 2.25f : 1.2f;
                            var bc = go.AddComponent<BoxCollider>();
                            bc.center = new Vector3(0, height * 0.5f - 0.1f, 0);
                            bc.size = new Vector3(2.2f, height, 2f);
                        }
                        else { var cc = go.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 2f, 0); cc.radius = 0.8f; cc.height = 5f; }
                    }
                }
        }

        void BuildStationsAndNpcs()
        {
            var g = Group("Stations & NPCs");
            foreach (var (loc, station, pos) in _L.Stations())
            {
                var mb = new MeshBuilder();
                switch (station)
                {
                    case "furnace": Props.Furnace(mb); break;
                    case "anvil": Props.Anvil(mb); break;
                    case "range": Props.Range(mb); break;
                    case "tannery": Props.TanningRack(mb); break;
                    case "mill": Props.Mill(mb); break;
                    case "spinning_wheel": Props.SpinningWheel(mb); break;
                    case "altar": Props.Altar(mb, MeshKit.Hex("#fff0b0")); break;
                    case "air_altar": Props.Altar(mb, MeshKit.Hex("#e0f4ff")); break;
                    case "mind_altar": Props.Altar(mb, MeshKit.Hex("#ffb74d")); break;
                    case "water_altar": Props.Altar(mb, MeshKit.Hex("#42a5f5")); break;
                    case "earth_altar": Props.Altar(mb, MeshKit.Hex("#8d6e63")); break;
                    case "fire_altar": Props.Altar(mb, MeshKit.Hex("#ff7043")); break;
                    case "chaos_altar": Props.Altar(mb, MeshKit.Hex("#d4e157")); break;
                    case "storm_altar": Props.Altar(mb, MeshKit.Hex("#7ad0ff")); break;
                    case "void_altar": Props.Altar(mb, MeshKit.Hex("#7a4ad0")); break;
                    case "waystone": Props.Waystone(mb); break;
                    case "task_board": Props.TaskBoard(mb); break;
                    case "sawmill": Props.Sawmill(mb); break;
                    case "build_site": Props.BuildSite(mb); break;
                    case "workbench": Props.Workbench(mb, MeshKit.Hex("#8a6a48")); break;
                    case "restoration_bench": Props.Workbench(mb, MeshKit.Hex("#e8dcc2")); break;
                    case "museum_display": Props.MuseumDisplay(mb); break;
                    case "obelisk": Props.Obelisk(mb); break;
                    case "ritual_circle": Props.RitualCircle(mb); break;
                    case "gilded_altar": Props.GildedAltar(mb); break;
                    case "forsaken_altar": Props.ForsakenAltar(mb); break;
                    case "bloomery": Props.Bloomery(mb); break;
                    case "cenotaph": Props.Cenotaph(mb); break;
                    case "ossuary_well": Props.OssuaryWell(mb); break;
                    case "funeral_pyre": Props.FuneralPyre(mb); break;
                    default: Props.Workbench(mb, MeshKit.Hex("#8a6a48")); break;   // never invisible: unknown stations get a bench
                }
                var c = _L.Center(loc);
                var dir = _L.StationFacing(loc, station) ?? (c - pos); dir.y = 0;
                var go = MeshKit.Spawn(station, mb.Build(station), g, pos);
                // task boards show their notices on their -z side
                go.transform.rotation = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(station == GameRules.TaskBoard && _L.StationFacing(loc, station).HasValue ? -dir : dir) : Quaternion.identity;
                var it = go.AddComponent<Interactable>();
                it.Kind = InteractKind.Station; it.Location = loc; it.Id = station; it.Label = Characters.ActivityAnim.Pretty(station); it.Reach = 2.4f;
                if (station == "anvil") it.WorkDist = Characters.ActivityAnim.StationDistance(station);
                if (_L.StationFacing(loc, station).HasValue) MarkIndoor(it, pos, dir);
                var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.8f, 0); bc.size = new Vector3(2f, 1.6f, 1.8f);
                if (station == "obelisk" || station == "ritual_circle")
                {
                    var gl2 = new GameObject(station + " glow"); gl2.transform.SetParent(go.transform, false); gl2.transform.localPosition = new Vector3(0, 2f, 0);
                    var gli = gl2.AddComponent<Light>(); gli.type = LightType.Point; gli.color = MeshKit.Hex(station == "obelisk" ? "#60e0d0" : "#a060ff"); gli.range = 6; gli.intensity = 1.2f; gli.shadows = LightShadows.None;
                }
                if (station == "waystone")
                {
                    var wl = new GameObject("waystone glow"); wl.transform.SetParent(go.transform, false); wl.transform.localPosition = new Vector3(0, 2.6f, 0);
                    var wli = wl.AddComponent<Light>(); wli.type = LightType.Point; wli.color = MeshKit.Hex("#60e0ff"); wli.range = 7; wli.intensity = 1.3f; wli.shadows = LightShadows.None;
                }
                if (station == "furnace" || station == "range" || station == "bloomery")
                {
                    var lgo = new GameObject("glow"); lgo.transform.SetParent(go.transform, false); lgo.transform.localPosition = new Vector3(0, 1, 1.2f);
                    var li = lgo.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex("#ff8a30"); li.range = 5; li.intensity = 1.2f; li.shadows = LightShadows.None;
                    lgo.AddComponent<Flicker>();
                }
            }
            // bank booths and Tradehall counters
            foreach (var l in _db.LocationList.Where(x => (x.Bank || x.Exchange) && !_L.Interiors.ContainsKey(x.Id) && !x.Underground))
            {
                var facing = _L.CounterFacing(l);
                var p = _L.BoothPos(l.Id);
                var mb = new MeshBuilder(); Props.Counter(mb, l.Exchange ? 5f : 3.5f, l.Exchange ? MeshKit.Hex("#c9a45c") : MeshKit.Hex("#7d1f1f"));
                var go = MeshKit.Spawn(l.Exchange ? "Tradehall counter" : "Bank booth", mb.Build("counter"), g, _L.Ground(p.x, p.z));
                go.transform.rotation = Quaternion.LookRotation(facing);
                var it = go.AddComponent<Interactable>();
                it.Kind = l.Exchange ? InteractKind.Exchange : InteractKind.Bank; it.Location = l.Id; it.Label = l.Exchange ? "Tradehall clerk" : "Bank booth"; it.Reach = 2.6f;
                var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.5f, 0); bc.size = new Vector3(l.Exchange ? 5f : 3.5f, 1f, 0.8f);
                var clerk = CharacterRig.Build(g, new RealmBound.Core.Model.Appearance { BodyType = 1, SkinTone = 2, HairStyle = 3, HairColor = 2, ShirtColor = l.Exchange ? 4 : 1, PantsColor = 0 }, null);
                clerk.transform.position = _L.Ground(p.x, p.z) - facing * 0.9f;
                clerk.transform.rotation = Quaternion.LookRotation(facing);
            }
            // quest-givers and shopkeepers
            foreach (var l in _db.LocationList)
                foreach (var npc in l.Npcs)
                {
                    var p = _L.NpcPos(npc.Id);
                    var look = new RealmBound.Core.Model.Appearance { BodyType = npc.Id.Length % 3, SkinTone = npc.Id.Length % 6, HairStyle = npc.Name.Length % 7, HairColor = npc.Role.Length % 9, ShirtColor = npc.Id.GetHashCode() & 7, PantsColor = 3 };
                    var rig = CharacterRig.Build(g, look, null);
                    if (npc.Look == "goblin") rig.SetGoblin(true, MeshKit.Hex("#5a7a30"));
                    else rig.DressFor(npc.Role + " " + npc.Name, npc.Id.GetHashCode());
                    rig.transform.position = p;
                    var c = _L.Center(l.Id); var d = c - p; d.y = 0;
                    rig.transform.rotation = d.sqrMagnitude > 0.1f ? Quaternion.LookRotation(d) : Quaternion.identity;
                    if (npc.Id == "smith_hilda") rig.SetWeapon("hammer", MeshKit.Hex("#7f8c8d"));
                    if (npc.Id == "captain_aldric") { rig.SetWeapon("sword", MeshKit.Hex("#c9d1d8")); rig.SetArmour(MeshKit.Hex("#8a8d91"), true); }
                    var it = rig.gameObject.AddComponent<Interactable>();
                    it.Kind = InteractKind.Npc; it.Location = l.Id; it.Id = npc.Id; it.Label = npc.Name; it.Reach = 2.4f;
                    var cc = rig.gameObject.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 1f, 0); cc.height = 2f; cc.radius = 0.45f;
                    if (_L.Interiors.ContainsKey(l.Id)) MarkIndoor(it, p, rig.transform.forward);
                    var tag = Label(npc.Name, p + Vector3.up * 2.4f, 0.55f, rig.transform, new Color(1f, 1f, 0.4f));
                    if (_db.QuestList.Any(q => q.StartNpc == npc.Id || q.Steps.Any(st => st.Npc == npc.Id))) QuestMarker.Attach(rig.transform, npc.Id, p + Vector3.up * 2.4f);
                }
            // shops without a named npc get a keeper anyway (interact = trade)
            foreach (var shop in _db.Shops.Values)
            {
                if (_L.Interiors.ContainsKey(shop.Location)) continue;
                var l = _db.Locations[shop.Location];
                var facing = _L.CounterFacing(l);
                var p = _L.ShopPos(shop);
                var mb = new MeshBuilder(); Props.Counter(mb, 2.4f, MeshKit.Hex("#a07a4a"));
                var counter = MeshKit.Spawn(shop.Name + " counter", mb.Build("counter"), g, p);
                counter.transform.rotation = Quaternion.LookRotation(facing);
                var it = counter.AddComponent<Interactable>();
                it.Kind = InteractKind.Shop; it.Location = l.Id; it.Id = shop.Id; it.Label = shop.Name; it.Reach = 2.4f;
                var bc = counter.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.5f, 0); bc.size = new Vector3(2.4f, 1, 0.8f);
                var keeper = CharacterRig.Build(g, new RealmBound.Core.Model.Appearance { BodyType = shop.Id.Length % 2, SkinTone = shop.Id.Length % 6, HairStyle = 2, HairColor = shop.Keeper.Length % 9, ShirtColor = (shop.Id.Length + 3) % 12, PantsColor = 1 }, null);
                keeper.transform.position = p - facing * 0.9f;
                keeper.transform.rotation = Quaternion.LookRotation(facing);
            }
        }
    }

    public class Billboard : MonoBehaviour
    {
        static Camera _cam;
        void LateUpdate()
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return;
            transform.rotation = Quaternion.LookRotation(transform.position - _cam.transform.position);
        }
    }

    public class Flicker : MonoBehaviour
    {
        Light _l; float _base, _seed;
        void Start() { _l = GetComponent<Light>(); _base = _l.intensity; _seed = Random.value * 10; }
        void Update() { if (_l) _l.intensity = _base * (0.8f + Mathf.PerlinNoise(Time.time * 6 + _seed, 0) * 0.4f); }
    }
}
