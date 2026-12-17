using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>The wider realm: town quarters and the city walls, bridges, ferries, and dressing for the new places.</summary>
    public partial class WorldBuilder
    {
        bool InTown(float x, float z)
        {
            foreach (var pz in _L.Plazas)
                if (Vector2.Distance(new Vector2(x, z), new Vector2(pz.X, pz.Z)) < _L.TownReach(pz) + (pz.City ? 4f : 2f)) return true;
            return false;
        }

        bool NearAnyLocation(Vector3 p, float pad) => _db.LocationList.Any(l => Vector2.Distance(new Vector2(l.X, l.Z), new Vector2(p.x, p.z)) < l.Radius + pad);

        // ===================== towns: squares, lamps, houses and the city walls =====================
        void BuildTownQuarter(LocationDef pz)
        {
            var g = Group(pz.Name + " (town)");
            var centre = _L.Center(pz.Id);
            float reach = _L.TownReach(pz);
            bool market = _L.IsMarketTown(pz);   // a market town (Brackenford): fountain and stalls, but no walls
            var mb = new MeshBuilder { Parts = new List<(int, Matrix4x4)>() };
            void At(Vector3 p, float yaw = 0) => mb.M = Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one);
            void StallCollider() => AddCollider(g, mb.M.GetColumn(3) + (Vector4)Vector3.up, new Vector3(2.7f, 2.2f, 1.4f), mb.M.rotation.eulerAngles.y);

            if (pz.City)
            {
                At(centre); Props.Fountain(mb);
                var cloth = new[] { "#b03a2e", "#2c5a8c", "#3f7d3a", "#c98a2e", "#7a3a8a", "#2c7a7a" };
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.PI / 3 + 0.3f;
                    var p = new Vector3(pz.X + Mathf.Cos(a) * 11.5f, 0, pz.Z + Mathf.Sin(a) * 11.5f);
                    mb.M = Matrix4x4.TRS(_L.Ground(p.x, p.z), Quaternion.LookRotation(new Vector3(pz.X, 0, pz.Z) - p), Vector3.one);
                    Props.Stall(mb, MeshKit.Hex(cloth[i]), i + 10); StallCollider();
                }
                AddFountainCollider(g, centre);
                BuildCityWalls(pz, g);
                MapMarkers.Add((centre, pz.Name.Replace(" Plaza", ""), MeshKit.Hex("#f0d080")));
            }
            else if (market)
            {
                At(centre); Props.Fountain(mb);
                var cloth = new[] { "#b03a2e", "#2c5a8c", "#3f7d3a", "#c98a2e" };
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI / 2 + Mathf.PI / 4;
                    var p = new Vector3(pz.X + Mathf.Cos(a) * 10.5f, 0, pz.Z + Mathf.Sin(a) * 10.5f);
                    mb.M = Matrix4x4.TRS(_L.Ground(p.x, p.z), Quaternion.LookRotation(new Vector3(pz.X, 0, pz.Z) - p), Vector3.one);
                    Props.Stall(mb, MeshKit.Hex(cloth[i]), i); StallCollider();
                }
                AddFountainCollider(g, centre);
            }
            else
            {
                var side = new Vector3(1, 0, 0);
                var well = _L.ClearSpot(_L.Ground(pz.X + side.x * 7f, pz.Z + 7f), 1.4f, 10f, 2.5f);
                At(well); RealmProps.Well(mb);
                AddCollider(g, well + Vector3.up, new Vector3(2f, 2f, 2f));
            }

            // lamp posts round the square
            int lamps = pz.City ? 10 : market ? 8 : 5;
            for (int i = 0; i < lamps; i++)
            {
                float a = i * Mathf.PI * 2 / lamps + 0.2f, rr = pz.City ? 17f : market ? 15f : pz.Radius + 3f;
                var p = _L.Ground(pz.X + Mathf.Cos(a) * rr, pz.Z + Mathf.Sin(a) * rr);
                if (_L.IsWater(p.x, p.z) || NearStation(p)) continue;
                var lb = new MeshBuilder(); Props.LampPost(lb);
                var lamp = MeshKit.Spawn("lamp", lb.Build("lamp"), g, p);
                var lgo = new GameObject("light"); lgo.transform.SetParent(lamp.transform, false); lgo.transform.localPosition = new Vector3(0, 3.3f, 0);
                var li = lgo.AddComponent<Light>(); li.type = LightType.Point; li.range = 11; li.intensity = 0; li.color = MeshKit.Hex("#ffcf80"); li.shadows = LightShadows.None;
                NightLights.Add(li);
            }
            _L.AddScenery(mb);
            if (mb.V.Count > 0) MeshKit.Spawn(pz.Id + "_square", mb.Build(pz.Id), g, Vector3.zero);

            // houses: palette from the region (stone and slate in the mountains, timber and thatch in the farmland...)
            var rnd = new System.Random(pz.Id.GetHashCode());
            Color[] walls, roofs;
            switch (pz.Region)
            {
                case "northreach": walls = new[] { MeshKit.Hex("#a8a49a"), MeshKit.Hex("#948f84"), MeshKit.Hex("#b8b2a4") }; roofs = new[] { Props.RoofSlate, MeshKit.Hex("#4a4f58") }; break;
                case "highcrown": walls = new[] { Props.Plaster, MeshKit.Hex("#e8e0d0"), MeshKit.Hex("#d8c8a8"), RealmProps.CityStone }; roofs = new[] { Props.RoofBlue, Props.RoofSlate, Props.RoofRed }; break;
                case "zarath": walls = new[] { DesertProps.White }; roofs = new[] { DesertProps.DomeGold }; break;   // flat-roofed houses of their own (below)
                case "dawnmere": walls = new[] { MeshKit.Hex("#b89a70"), MeshKit.Hex("#a88a60") }; roofs = new[] { Props.Thatch }; break;
                default:
                    walls = pz.Id == "gullhaven" ? new[] { MeshKit.Hex("#9ab0b8"), MeshKit.Hex("#c8d0d0"), Props.Plaster } : new[] { Props.Plaster, MeshKit.Hex("#d8c8a0"), MeshKit.Hex("#c9b8a0") };
                    roofs = pz.Id == "gullhaven" ? new[] { Props.RoofSlate, Props.RoofBlue } : market ? new[] { Props.RoofRed, Props.Thatch, Props.RoofSlate, Props.RoofBlue } : new[] { Props.Thatch, Props.RoofRed };
                    break;
            }
            int want = pz.City ? 40 : market ? 14 : pz.Region == "dawnmere" ? 5 : 11;
            float rMin = pz.City ? 24f : market ? 40f : pz.Radius + 6f, rMax = pz.City ? reach - 8f : reach;
            var ring = pz.City ? CityWallRing(pz) : ((Vector2, float)?)null;
            int placed = 0;
            for (int i = 0; i < want * 8 && placed < want; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2, rr = rMin + (float)rnd.NextDouble() * (rMax - rMin);
                var p = new Vector3(pz.X + Mathf.Cos(a) * rr, 0, pz.Z + Mathf.Sin(a) * rr);
                float w = 6 + (float)rnd.NextDouble() * 3, d = 5 + (float)rnd.NextDouble() * 2;
                if (RoadDist(p.x, p.z) < 6.5f || _L.IsWater(p.x, p.z) || _L.Sample(p.x, p.z) < 0.6f || NearAnyLocation(p, 6f) || _L.OnBridge(p.x, p.z, out _)) continue;
                if (_houses.Any(h => (h - p).sqrMagnitude < 100f) || NearTownBuilding(p, Mathf.Sqrt(w * w + d * d) / 2 + 1.2f)) continue;
                // inside the city walls, clear of them
                if (ring.HasValue && Vector2.Distance(ring.Value.Item1, new Vector2(p.x, p.z)) + Mathf.Sqrt(w * w + d * d) / 2 + 3f > ring.Value.Item2) continue;
                float yaw = Mathf.Atan2(pz.X - p.x, pz.Z - p.z) * Mathf.Rad2Deg;
                // sit on the highest corner, so no wall is buried in the hillside; the plinth reaches down on the low side
                var pos = _L.Ground(p.x, p.z);
                float low = pos.y;
                var rot = Quaternion.Euler(0, yaw, 0);
                foreach (var cx in new[] { -w / 2, w / 2 })
                    foreach (var cz in new[] { -d / 2, d / 2 })
                    {
                        var cp = p + rot * new Vector3(cx, 0, cz);
                        float gy = _L.Ground(cp.x, cp.z).y;
                        pos.y = Mathf.Max(pos.y, gy); low = Mathf.Min(low, gy);
                    }
                if (pos.y - low > 2.2f) continue;   // too steep to build on
                var hb = new MeshBuilder();
                if (pz.Region == "zarath") DesertProps.House(hb, w, d, pz.City && rnd.NextDouble() < 0.4 ? 4.2f : 3f, i + 300, pz.City);
                else Props.House(hb, w, d, pz.City && rnd.NextDouble() < 0.4 ? 4.4f : 3f, walls[rnd.Next(walls.Length)], roofs[rnd.Next(roofs.Length)], i + 300, pz.Region != "northreach");
                var h = MeshKit.Spawn("house", hb.Build("house"), g, pos);
                h.transform.rotation = Quaternion.Euler(0, yaw, 0);
                AddCollider(h.transform, pos + Vector3.up * 2, new Vector3(w, 4, d), yaw);
                _houses.Add(p);
                placed++;
            }
        }

        readonly List<Vector3> _houses = new List<Vector3>();

        /// <summary>Would a house here overlap a bank, shop, hall or inn (some are walk-in rooms now, and bigger)?</summary>
        bool NearTownBuilding(Vector3 p, float pad)
        {
            foreach (var b in _L.Buildings.Values)
            {
                var q = Quaternion.Inverse(Quaternion.Euler(0, b.Item2, 0)) * (p - b.Item1);
                if (Mathf.Abs(q.x) < b.Item3.x / 2 + pad && Mathf.Abs(q.z) < b.Item3.y / 2 + pad) return true;
            }
            return false;
        }

        bool NearStation(Vector3 p) => _L.Stations().Any(s => (s.pos - p).sqrMagnitude < 9f);

        /// <summary>Where a city's ring wall runs: round all its places, and clear of every building's far corners.</summary>
        (Vector2, float) CityWallRing(LocationDef pz)
        {
            var members = _db.LocationList.Where(l => l.Town == pz.Id).ToList();
            var centre = new Vector2(members.Average(l => l.X), members.Average(l => l.Z));
            float radius = members.Max(l => Vector2.Distance(centre, new Vector2(l.X, l.Z)) + l.Radius) + 9f;
            foreach (var l in members)
                if (_L.Buildings.TryGetValue(l.Id, out var b))
                {
                    var rot = Quaternion.Euler(0, b.yaw, 0);
                    foreach (var cx in new[] { -b.size.x / 2, b.size.x / 2 })
                        foreach (var cz in new[] { -b.size.y / 2, b.size.y / 2 })
                        {
                            var c = b.pos + rot * new Vector3(cx, 0, cz);
                            radius = Mathf.Max(radius, Vector2.Distance(centre, new Vector2(c.x, c.z)) + 4f);
                        }
                }
            return (centre, radius);
        }

        /// <summary>A ring wall round a city, with towers, and gates wherever a road passes through.</summary>
        void BuildCityWalls(LocationDef pz, Transform parent)
        {
            var (centre, radius) = CityWallRing(pz);
            var g = new GameObject(pz.Name + " walls").transform; g.SetParent(parent, false);
            var mb = new MeshBuilder();
            const int N = 60; const float H = 5.5f;
            var pts = new Vector3[N + 1];
            for (int i = 0; i <= N; i++) { float a = i * Mathf.PI * 2 / N; pts[i] = _L.Ground(centre.x + Mathf.Cos(a) * radius, centre.y + Mathf.Sin(a) * radius); }
            bool[] gate = new bool[N];
            for (int i = 0; i < N; i++) { var m = (pts[i] + pts[i + 1]) * 0.5f; gate[i] = RoadDist(m.x, m.z) < 5.5f || _L.IsWater(m.x, m.z); }
            for (int i = 0; i < N; i++)
            {
                bool edge = !gate[i] && (gate[(i + N - 1) % N] || gate[(i + 1) % N]);
                if (gate[i]) continue;
                var a = pts[i]; var b = pts[i + 1];
                var mid = (a + b) * 0.5f; var along = b - a; along.y = 0;
                float yaw = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
                mb.M = Matrix4x4.TRS(new Vector3(mid.x, Mathf.Min(a.y, b.y) - 0.6f, mid.z), Quaternion.Euler(0, yaw, 0), Vector3.one);
                RealmProps.WallSegment(mb, along.magnitude, H + Mathf.Abs(a.y - b.y) + 0.6f);
                AddCollider(g, new Vector3(mid.x, mid.y + H / 2, mid.z), new Vector3(1.8f, H + 2f, along.magnitude + 0.3f), yaw);
                if (i % 6 == 0 || edge)
                {
                    var tp = gate[(i + 1) % N] ? b : a;
                    mb.M = Matrix4x4.TRS(tp - Vector3.up * 0.4f, Quaternion.identity, Vector3.one);
                    RealmProps.WallTower(mb, H + 3f);
                    AddCollider(g, tp + Vector3.up * 3f, new Vector3(4.6f, 6f, 4.6f));
                }
            }
            // an arch over each road through the wall, from tower to tower (not over rivers)
            for (int i = 0; i < N; i++)
            {
                if (!gate[i] || gate[(i + N - 1) % N]) continue;
                int j = i; bool wet = false;
                while (gate[(j + 1) % N] && j - i < N) j++;
                for (int k = i; k <= j; k++) { var m = (pts[k % N] + pts[k % N + 1]) * 0.5f; wet |= _L.IsWater(m.x, m.z); }
                var a = pts[i]; var b = pts[(j % N) + 1];
                var along = b - a; along.y = 0; float span = along.magnitude;
                if (wet || span < 6f || span > 24f) continue;
                float baseY = Mathf.Min(a.y, b.y);
                var mid = (a + b) * 0.5f;
                if (_L.Ground(mid.x, mid.z).y > baseY + 1.2f) continue;   // the road rises too much under it
                mb.M = Matrix4x4.TRS(new Vector3(mid.x, baseY, mid.z), Quaternion.Euler(0, Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg, 0), Vector3.one);
                Props.Building(mb, "gate_arch", Vector3.zero, 0, new Vector3(1, 1, span / 10f), z => z == "stone" ? RealmProps.WallStone : z == "flag" ? MeshKit.Hex("#3a5aa0") : (Color?)null);
            }
            mb.M = Matrix4x4.identity;
            MeshKit.Spawn("walls", mb.Build("walls"), g, Vector3.zero);
        }

        // ===================== bridges and ferries =====================
        void BuildBridges()
        {
            if (_L.Bridges.Count == 0) return;
            var g = Group("Bridges");
            var mb = new MeshBuilder();
            foreach (var br in _L.Bridges)
            {
                var along = br.B - br.A; float len = new Vector2(along.x, along.z).magnitude;
                var rot = Quaternion.LookRotation(along);
                mb.M = Matrix4x4.TRS((br.A + br.B) * 0.5f, rot, Vector3.one);
                bool causeway = len > 30f;
                var deck = causeway ? RealmProps.WallStone : RealmProps.Plank;
                mb.Box(new Vector3(0, -0.1f, 0), new Vector3(br.Width, 0.3f, along.magnitude + 0.4f), deck);
                foreach (var x in new[] { -br.Width / 2, br.Width / 2 })
                {
                    mb.Box(new Vector3(x, 0.55f, 0), new Vector3(0.18f, 0.18f, along.magnitude), causeway ? RealmProps.CityStone : RealmProps.Wood);
                    for (float z = -along.magnitude / 2; z <= along.magnitude / 2 + 0.01f; z += 2.5f)
                    {
                        mb.Box(new Vector3(x, 0.25f, z), new Vector3(0.22f, 0.8f, 0.22f), causeway ? RealmProps.CityStone : RealmProps.DarkWood);
                        mb.Box(new Vector3(x, -1.4f, z), new Vector3(0.3f, 2.6f, 0.3f), causeway ? RealmProps.WallStone : RealmProps.DarkWood);   // piles
                    }
                }
                var col = new GameObject("bridge deck"); col.transform.SetParent(g, false);
                col.transform.SetPositionAndRotation((br.A + br.B) * 0.5f - Vector3.up * 0.1f, rot);
                var bc = col.AddComponent<BoxCollider>(); bc.size = new Vector3(br.Width, 0.3f, along.magnitude + 0.4f);
                col.AddComponent<Interactable>().Kind = InteractKind.Ground;
            }
            MeshKit.Spawn("bridges", mb.Build("bridges"), g, Vector3.zero);
        }

        void BuildFerries()
        {
            if (_L.Ferries.Count == 0) return;
            var g = Group("Ferries");
            foreach (var kv in _L.Ferries)
            {
                var l = _db.Locations[kv.Key];
                var (dock, boat, yaw) = kv.Value;
                var mb = new MeshBuilder();
                var start = dock; start.y = 0;
                var dir = boat - start; dir.y = 0;
                mb.M = Matrix4x4.TRS(start, Quaternion.LookRotation(dir), Vector3.one);
                RealmProps.Dock(mb, Mathf.Max(3, Mathf.RoundToInt(dir.magnitude / 1.6f)));
                MeshKit.Spawn("ferry dock", mb.Build("dock"), g, Vector3.zero);
                var bb = new MeshBuilder(); RealmProps.Boat(bb, MeshKit.Hex("#6a4a30"), true);
                var bgo = MeshKit.Spawn("ferry to " + _db.LocName(l.Ferry), bb.Build("ferry"), g, boat + Vector3.right * 2.2f);
                bgo.transform.rotation = Quaternion.Euler(0, yaw, 0);
                var it = bgo.AddComponent<Interactable>();
                it.Kind = InteractKind.Ferry; it.Location = l.Id; it.Id = l.Ferry; it.Label = "Ferry to " + _db.LocName(l.Ferry); it.Reach = 4.5f;
                var bc = bgo.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.2f, 0); bc.size = new Vector3(2.6f, 3f, 6.4f);
                Label("Ferry to " + _db.LocName(l.Ferry), boat + Vector3.up * 6.5f, 0.8f, g, new Color(0.6f, 0.9f, 1f));
            }
        }

        // ===================== dressing for the new places =====================
        void DressRealm(LocationDef l, Transform g, MeshBuilder mb, System.Random r, Vector3 c)
        {
            Vector3 Around(float minR, float maxR)
            {
                for (int i = 0; i < 24; i++)
                {
                    float a = (float)r.NextDouble() * Mathf.PI * 2, d = minR + (float)r.NextDouble() * (maxR - minR);
                    var p = new Vector3(l.X + Mathf.Cos(a) * d, 0, l.Z + Mathf.Sin(a) * d);
                    if (!_L.IsWater(p.x, p.z) && RoadDist(p.x, p.z) > 3 && !NearStation(p)) return _L.Ground(p.x, p.z);
                }
                return c;
            }
            void At(Vector3 p, float yaw = 0) => mb.M = Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one);
            Vector3 Edge(float angle, float rr) => _L.Ground(l.X + Mathf.Cos(angle) * rr, l.Z + Mathf.Sin(angle) * rr);
            void Light(Vector3 p, string col, float range, float intensity, bool flicker = false)
            {
                var go = new GameObject("light"); go.transform.SetParent(g, false); go.transform.position = p;
                var li = go.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex(col); li.range = range; li.intensity = intensity; li.shadows = LightShadows.None;
                if (flicker) go.AddComponent<Flicker>();
            }

            if (l.Region == "zarath") { DressWaste(l, g, mb, r, c); return; }
            if (DressWilds(l, g, mb, r, c)) return;
            switch (l.Id)
            {
                // ---- Dawnmere Isle ----
                case "dawnmere_quarry":
                case "hammerdeep_mine":
                    for (int i = 0; i < 6; i++) { At(Around(l.Radius * 0.7f, l.Radius + 5)); Props.Rock(mb, Props.Stone, 60 + i, true, 1.5f); }
                    if (l.Id == "hammerdeep_mine")
                    {
                        At(c + new Vector3(0, 0, l.Radius), 180); Props.CaveMouth(mb);
                        for (int i = 0; i < 2; i++) { At(Around(3, l.Radius), r.Next(360)); RealmProps.MineCart(mb); }
                        Light(c + Vector3.up * 3, "#ffb060", 12, 1.0f, true);
                    }
                    break;
                case "dawnmere_yard":
                    for (int i = 0; i < 16; i++) { float a = i * Mathf.PI / 8; At(Edge(a, l.Radius + 2), -a * Mathf.Rad2Deg); Props.FencePost(mb, Vector3.zero); }
                    for (int i = 0; i < 3; i++) { At(Around(3, l.Radius * 0.6f), r.Next(360)); RealmProps.Dummy(mb); }
                    for (int i = 0; i < 2; i++) { At(Around(l.Radius * 0.5f, l.Radius), r.Next(360)); RealmProps.Target(mb); }
                    break;
                case "dawnmere_shore":
                case "mirrowmere_shore":
                    for (int i = 0; i < 10; i++) { At(Around(l.Radius * 0.4f, l.Radius + 6)); RealmProps.Reeds(mb, r.Next()); }
                    break;

                // ---- the Westmarch ----
                case "crossroads_inn":
                {
                    var face = (Vector3.zero - c); face.y = 0; face.Normalize();
                    At(_L.Ground(c.x - face.x * 11, c.z - face.z * 11), Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg);
                    Props.House(mb, 12, 8, 4.2f, Props.Plaster, Props.Thatch, 71);
                    AddCollider(g, _L.Ground(c.x - face.x * 11, c.z - face.z * 11) + Vector3.up * 2.5f, new Vector3(12, 5, 8), Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg);
                    Label("The Crossroads Inn", _L.Ground(c.x - face.x * 11, c.z - face.z * 11) + Vector3.up * 9f, 0.9f, g);
                    At(Around(4, 7), r.Next(360)); RealmProps.Well(mb);
                    for (int i = 0; i < 3; i++) { At(Around(l.Radius * 0.5f, l.Radius), i * 120); Props.Signpost(mb); }
                    break;
                }
                case "kings_road":
                    At(Around(3, l.Radius), r.Next(360)); RealmProps.Cart(mb, true);
                    At(c + new Vector3(6, 0, 4)); Props.Campfire(mb); AddFire(g, c + new Vector3(6, 0, 4));
                    for (int i = 0; i < 3; i++) { At(Around(5, l.Radius + 2)); Props.Tent(mb, MeshKit.Hex("#3e3a5a")); }
                    break;
                case "huntsmans_camp":
                case "stonebrook_camp":
                {
                    bool hunters = l.Id == "huntsmans_camp";
                    var fire = _L.Ground(c.x + 4, c.z + 4);
                    At(fire); Props.Campfire(mb); AddFire(g, fire);
                    for (int i = 0; i < 4; i++) { At(Around(6, l.Radius + 3), r.Next(360)); Props.Tent(mb, MeshKit.Vary(MeshKit.Hex(hunters ? "#6a7a4a" : "#8a7a5a"), r, 0.15f)); }
                    if (hunters)
                    {
                        for (int i = 0; i < 2; i++) { At(Around(4, l.Radius), r.Next(360)); Props.TanningRack(mb); }
                        for (int i = 0; i < 2; i++) { At(Around(l.Radius * 0.6f, l.Radius + 2), r.Next(360)); RealmProps.Target(mb); }
                    }
                    else
                    {
                        for (int i = 0; i < 2; i++) { At(Around(4, l.Radius), r.Next(360)); RealmProps.MineCart(mb); }
                        for (int i = 0; i < 5; i++) { At(Around(l.Radius * 0.7f, l.Radius + 6)); Props.Rock(mb, Props.Stone, 120 + i, true, 1.4f + (float)r.NextDouble()); }
                    }
                    break;
                }
                // ---- enemy camps ----
                case "poachers_camp": BuildEnemyCamp(l, g, mb, r, c, "#5a6a3a", false); break;
                case "smugglers_cove": BuildEnemyCamp(l, g, mb, r, c, "#4a5a6a", false); break;
                case "brigand_fort": BuildEnemyCamp(l, g, mb, r, c, "#6a3a2a", true); break;
                case "umbral_encampment": BuildEnemyCamp(l, g, mb, r, c, "#2a2040", false); break;
                case "raiders_hold": BuildEnemyCamp(l, g, mb, r, c, "#7a6a50", true); break;
                case "marauder_camp": BuildEnemyCamp(l, g, mb, r, c, "#6a3020", true); break;
                case "goldfurrow_farm":
                    BuildFarm(l, g, mb, r, c);
                    break;
                case "gullhaven":
                    for (int k = 0; k < 2; k++)
                    {
                        var start = _L.Ground(l.X - 8 + k * 16, l.Z - 10);
                        mb.M = Matrix4x4.TRS(new Vector3(start.x, 0, start.z), Quaternion.Euler(0, 180, 0), Vector3.one);
                        RealmProps.Dock(mb, 9);
                        mb.M = Matrix4x4.TRS(new Vector3(start.x + 3, 0, start.z - 9), Quaternion.Euler(0, 180 + k * 20, 0), Vector3.one);
                        RealmProps.Boat(mb, MeshKit.Hex(k == 0 ? "#3a5a7a" : "#7a3a2a"), k == 0);
                    }
                    break;
                case "blackfen":
                    for (int i = 0; i < 10; i++) { At(Around(3, l.Radius + 10), r.Next(360)); Props.Tree(mb, "dead", 500 + i, 1.1f); }
                    for (int i = 0; i < 14; i++) { At(Around(2, l.Radius + 6)); RealmProps.Reeds(mb, r.Next()); }
                    Light(c + Vector3.up * 2, "#9ad06a", 22, 0.7f);
                    break;
                case "sunken_chapel":
                {
                    At(c, 20); mb.Box(new Vector3(0, 0.4f, 0), new Vector3(12, 0.8f, 18), RealmProps.WallStone);
                    for (int i = 0; i < 2; i++) { At(c + Quaternion.Euler(0, 20, 0) * new Vector3(i == 0 ? -5.5f : 5.5f, 0, 0), 110); Props.Ruin(mb, 40 + i); }
                    At(c + Quaternion.Euler(0, 20, 0) * new Vector3(0, 0, -8), 20); mb.Box(new Vector3(0, 3.5f, 0), new Vector3(3, 7, 3), RealmProps.WallStone);
                    for (int i = 0; i < 8; i++) { At(Around(4, l.Radius + 2), r.Next(360)); Props.Grave(mb, 70 + i); }
                    for (int i = 0; i < 6; i++) { At(Around(l.Radius, l.Radius + 8), r.Next(360)); Props.Tree(mb, "dead", 520 + i, 1.2f); }
                    Light(c + Vector3.up * 4, "#80e0c0", 20, 1.2f);
                    break;
                }

                // ---- Highcrown ----
                case "crown_keep":
                {
                    var face = new Vector3(l.X - -440f, 0, l.Z - 175f).normalized * -1f;   // the keep looks down over the plaza
                    float yaw = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
                    var kp = _L.Ground(c.x - face.x * 5, c.z - face.z * 5);
                    At(kp, yaw); RealmProps.Keep(mb);
                    AddCollider(g, kp + Vector3.up * 6, new Vector3(20, 12, 16), yaw);
                    break;
                }

                // ---- the Northreach ----
                case "azure_spire":
                {
                    if (_L.Tower != null && _L.Tower.Loc == l.Id) { BuildSpireTower(g); break; }
                    var face = (Vector3.zero - c); face.y = 0; face.Normalize();
                    var tp = _L.Ground(c.x - face.x * 8.5f, c.z - face.z * 8.5f);
                    At(tp, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg); RealmProps.WizardTower(mb);
                    var col = new GameObject("tower"); col.transform.SetParent(g, false); col.transform.position = tp + Vector3.up * 11;
                    var cc = col.AddComponent<CapsuleCollider>(); cc.radius = 4f; cc.height = 22f;
                    Light(tp + Vector3.up * 32, "#9ad0ff", 30, 2.0f);
                    Label("The Azure Spire", tp + Vector3.up * 35, 1.6f, g, new Color(0.7f, 0.85f, 1f));
                    break;
                }
                case "thornback_pass":
                    for (int i = 0; i < 8; i++) { At(Around(5, l.Radius + 6)); Props.Rock(mb, Props.Stone, 80 + i, true, 1.8f + (float)r.NextDouble()); }
                    At(Around(2, 5)); RealmProps.Cairn(mb, 3);
                    for (int i = 0; i < 2; i++) { At(Around(3, l.Radius * 0.6f), i * 140); Props.Signpost(mb); }
                    break;
                case "crag_heights":
                    for (int i = 0; i < 10; i++) { At(Around(4, l.Radius + 8)); Props.Rock(mb, MeshKit.Hex("#7a7468"), 90 + i, true, 2.2f + (float)r.NextDouble() * 1.8f); }
                    break;

                // ---- the Gnarl Hills ----
                case "gnarl_pass":
                    for (int i = 0; i < 4; i++) { At(Around(4, l.Radius)); Props.Tent(mb, MeshKit.Vary(MeshKit.Hex("#6a6a30"), r, 0.2f)); }
                    At(Around(2, 5)); RealmProps.Totem(mb, 1);
                    At(c); Props.Campfire(mb); AddFire(g, c);
                    break;
                case "gnarlwick":
                    BuildGoblinTown(l, g, mb, r, c);
                    break;
            }
        }

        void BuildFarm(LocationDef l, Transform g, MeshBuilder mb, System.Random r, Vector3 c)
        {
            // fields laid out in a grid west of the yard, the barn and windmill on the far side
            var crops = new[] { "#d8c050", "#6aa040", "#a0c860", "#c8a040", "#8ab050", "#d0b850" };
            int f = 0;
            for (int fx = 0; fx < 3; fx++)
                for (int fz = 0; fz < 2; fz++)
                {
                    float x = l.X - l.Radius - 20 - fx * 15, z = l.Z - 12 + fz * 18;
                    if (_L.IsWater(x, z) || RoadDist(x, z) < 8) continue;
                    mb.M = Matrix4x4.TRS(_L.Ground(x, z), Quaternion.identity, Vector3.one);
                    RealmProps.Field(mb, 12, 15, MeshKit.Hex(crops[f++ % crops.Length]), 900 + f);
                    mb.M = Matrix4x4.TRS(_L.Ground(x + 6.5f, z + 7f), Quaternion.identity, Vector3.one);
                    if (f % 2 == 0) RealmProps.Scarecrow(mb);
                }
            var barnP = _L.Ground(l.X + 6, l.Z + l.Radius + 8);
            mb.M = Matrix4x4.TRS(barnP, Quaternion.Euler(0, 180, 0), Vector3.one); RealmProps.Barn(mb);
            AddCollider(g, barnP + Vector3.up * 3, new Vector3(12.4f, 6, 8.4f), 180);
            var millP = _L.Ground(l.X - 14, l.Z + l.Radius + 10);
            mb.M = Matrix4x4.TRS(millP, Quaternion.Euler(0, 160, 0), Vector3.one); RealmProps.Windmill(mb);
            var mc = new GameObject("windmill"); mc.transform.SetParent(g, false); mc.transform.position = millP + Vector3.up * 4.5f;
            var cc = mc.AddComponent<CapsuleCollider>(); cc.radius = 2.8f; cc.height = 9f;
            var houseP = _L.Ground(l.X + 22, l.Z + l.Radius + 4);
            mb.M = Matrix4x4.TRS(houseP, Quaternion.Euler(0, 200, 0), Vector3.one); Props.House(mb, 9, 7, 3.4f, Props.Plaster, Props.Thatch, 77);
            AddCollider(g, houseP + Vector3.up * 2, new Vector3(9, 4, 7), 200);
            for (int i = 0; i < 6; i++)
            {
                var hp = _L.Ground(l.X + 14 + (i % 3) * 3.2f, l.Z + l.Radius + 16 + (i / 3) * 3.2f);
                mb.M = Matrix4x4.TRS(hp, Quaternion.identity, Vector3.one); RealmProps.Haystack(mb, i);
            }
            // a low fence round the animals' yard
            for (int i = 0; i < 28; i++)
            {
                float a = i * Mathf.PI * 2 / 28, b = (i + 1) * Mathf.PI * 2 / 28;
                var pa = _L.Ground(l.X + Mathf.Cos(a) * (l.Radius + 3), l.Z + Mathf.Sin(a) * (l.Radius + 3));
                var pb = _L.Ground(l.X + Mathf.Cos(b) * (l.Radius + 3), l.Z + Mathf.Sin(b) * (l.Radius + 3));
                if (RoadDist((pa.x + pb.x) / 2, (pa.z + pb.z) / 2) < 4 || _L.IsWater(pa.x, pa.z)) continue;
                mb.M = Matrix4x4.identity; Props.FencePanel(mb, pa, pb);
            }
            Label("Goldfurrow Farmstead", barnP + Vector3.up * 11f, 0.9f, g);
        }

        /// <summary>An enemy camp: tents in the camp's colours round a fire, crates of loot, and for the forts a stockade
        /// with a gap where the road comes in.</summary>
        void BuildEnemyCamp(LocationDef l, Transform g, MeshBuilder mb, System.Random r, Vector3 c, string colour, bool stockade)
        {
            var col = MeshKit.Hex(colour);
            mb.M = Matrix4x4.TRS(c, Quaternion.identity, Vector3.one * 1.4f); Props.Campfire(mb); AddFire(g, c);
            var glow = new GameObject("campfire light"); glow.transform.SetParent(g, false); glow.transform.position = c + Vector3.up * 2f;
            var li = glow.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex(l.Id == "umbral_encampment" ? "#a070ff" : "#ff8a30"); li.range = 18; li.intensity = 1.2f; li.shadows = LightShadows.None; glow.AddComponent<Flicker>();
            int tents = 4 + (int)(l.Radius / 8);
            for (int i = 0; i < tents; i++)
            {
                float a = i * Mathf.PI * 2 / tents + 0.4f, rr = l.Radius * (0.65f + (float)r.NextDouble() * 0.25f);
                var p = _L.Ground(l.X + Mathf.Cos(a) * rr, l.Z + Mathf.Sin(a) * rr);
                if (RoadDist(p.x, p.z) < 4f || _L.IsWater(p.x, p.z)) continue;
                mb.M = Matrix4x4.TRS(p, Quaternion.Euler(0, -a * Mathf.Rad2Deg - 90, 0), Vector3.one); Props.Tent(mb, MeshKit.Vary(col, r, 0.15f));
            }
            for (int i = 0; i < 3; i++)
            {
                var p = _L.Ground(l.X + (float)(r.NextDouble() * 2 - 1) * l.Radius * 0.5f, l.Z + (float)(r.NextDouble() * 2 - 1) * l.Radius * 0.5f);
                if (RoadDist(p.x, p.z) < 3f || (p - c).sqrMagnitude < 9f) continue;
                mb.M = Matrix4x4.TRS(p, Quaternion.Euler(0, r.Next(360), 0), Vector3.one);
                mb.Box(new Vector3(0, 0.45f, 0), new Vector3(0.9f, 0.9f, 0.9f), RealmProps.Plank);
                mb.Box(new Vector3(0.7f, 0.3f, 0.2f), new Vector3(0.6f, 0.6f, 0.6f), RealmProps.DarkWood);
            }
            if (l.Id == "umbral_encampment") { mb.M = Matrix4x4.TRS(_L.Ground(l.X + 5, l.Z - 4), Quaternion.identity, Vector3.one); Props.RitualCircle(mb); }
            if (l.Id == "smugglers_cove") { mb.M = Matrix4x4.TRS(_L.Ground(l.X - 4, l.Z + 5), Quaternion.Euler(0, 30, 0), Vector3.one); RealmProps.Cart(mb, false); }
            if (!stockade) return;
            float pr = l.Radius + 5f;
            int posts = Mathf.RoundToInt(2 * Mathf.PI * pr / 0.75f);
            for (int i = 0; i < posts; i++)
            {
                float a = i * Mathf.PI * 2 / posts;
                var p = _L.Ground(l.X + Mathf.Cos(a) * pr, l.Z + Mathf.Sin(a) * pr);
                if (RoadDist(p.x, p.z) < 4.5f || _L.IsWater(p.x, p.z)) continue;
                mb.M = Matrix4x4.TRS(p - Vector3.up * 0.3f, Quaternion.identity, Vector3.one);
                RealmProps.PalisadePost(mb, 3.2f + (float)r.NextDouble() * 0.8f, i);
                if (i % 4 == 0) AddCollider(g, p + Vector3.up * 1.6f, new Vector3(3.2f, 3.2f, 1.2f), -a * Mathf.Rad2Deg + 90);
            }
        }

        void BuildGoblinTown(LocationDef l, Transform g, MeshBuilder mb, System.Random r, Vector3 c)
        {
            // palisade with a gate facing the road in from Gnarl Pass
            float pr = l.Radius + 6f;
            int posts = Mathf.RoundToInt(2 * Mathf.PI * pr / 0.75f);
            for (int i = 0; i < posts; i++)
            {
                float a = i * Mathf.PI * 2 / posts;
                var p = _L.Ground(l.X + Mathf.Cos(a) * pr, l.Z + Mathf.Sin(a) * pr);
                if (RoadDist(p.x, p.z) < 4.5f) continue;
                mb.M = Matrix4x4.TRS(p - Vector3.up * 0.3f, Quaternion.identity, Vector3.one);
                RealmProps.PalisadePost(mb, 3.6f + (float)r.NextDouble() * 0.8f, i);
                if (i % 4 == 0) AddCollider(g, p + Vector3.up * 1.8f, new Vector3(3.2f, 3.6f, 1.2f), -a * Mathf.Rad2Deg + 90);
            }
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2 / 9 + 0.3f, rr = l.Radius * (0.55f + (float)r.NextDouble() * 0.3f);
                var p = _L.Ground(l.X + Mathf.Cos(a) * rr, l.Z + Mathf.Sin(a) * rr);
                if (RoadDist(p.x, p.z) < 4f) continue;
                mb.M = Matrix4x4.TRS(p, Quaternion.Euler(0, -a * Mathf.Rad2Deg - 90, 0), Vector3.one); RealmProps.Hut(mb, i);
                AddCollider(g, p + Vector3.up * 1.2f, new Vector3(3.6f, 2.4f, 3.6f));
            }
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * 2 / 5;
                var p = _L.Ground(l.X + Mathf.Cos(a) * 6f, l.Z + Mathf.Sin(a) * 6f);
                mb.M = Matrix4x4.TRS(p, Quaternion.Euler(0, -a * Mathf.Rad2Deg + 90, 0), Vector3.one); RealmProps.Totem(mb, i);
            }
            mb.M = Matrix4x4.TRS(c, Quaternion.identity, Vector3.one * 1.8f); Props.Campfire(mb); AddFire(g, c);
            var big = new GameObject("bonfire"); big.transform.SetParent(g, false); big.transform.position = c + Vector3.up * 2.5f;
            var li = big.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex("#ff8a30"); li.range = 26; li.intensity = 1.6f; li.shadows = LightShadows.None; big.AddComponent<Flicker>();
        }
    }
}
