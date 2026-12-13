using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>The Glasswaste: what grows (or stands) between places on the desert island, and how each place there looks.</summary>
    public partial class WorldBuilder
    {
        /// <summary>One spot of open desert: mostly bare sand, with palms near water, cacti and scrub inland, and glass where the fire fell.</summary>
        void DesertScatter(MeshBuilder mb, Vector3 pos, List<Vector3> colliders, System.Random rnd)
        {
            double roll = rnd.NextDouble(); int seed = rnd.Next();
            mb.M = Matrix4x4.TRS(pos, Quaternion.Euler(0, (float)rnd.NextDouble() * 360, 0), Vector3.one);
            float Away(string id) => _db.Locations.TryGetValue(id, out var l) ? Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(l.X, l.Z)) : 999f;
            bool glass = Away("glassfields") < 62f, shore = WorldLayout.GlasswasteAt(pos.x, pos.z) > 0.86f, oasis = Away("palmwell") < 58f, stone = Away("petrified_grove") < 46f;
            if (glass)
            {
                if (roll < 0.12) { DesertProps.GlassShards(mb, seed, 0.8f + (float)rnd.NextDouble() * 0.8f); _L.AddScenery(pos, 1f); colliders.Add(pos); }
                return;
            }
            if (stone && roll < 0.22) { Props.Tree(mb, "dead", seed, 1.3f); _L.AddScenery(pos, 0.5f); colliders.Add(pos); return; }
            if (roll < (oasis ? 0.2 : shore ? 0.09 : 0.012)) { DesertProps.Palm(mb, seed); _L.AddScenery(pos, 0.5f); colliders.Add(pos); }
            else if (roll < 0.24 && roll > 0.2) { DesertProps.Cactus(mb, seed); _L.AddScenery(pos, 0.5f); colliders.Add(pos); }
            else if (roll < 0.36 && roll > 0.24) DesertProps.Scrub(mb, seed);
            else if (roll > 0.96) { float size = 0.7f + (float)rnd.NextDouble() * 1.3f; Props.Rock(mb, DesertProps.Sandstone, seed, true, size); _L.AddScenery(pos, size * 0.8f); }
        }

        void DressWaste(LocationDef l, Transform g, MeshBuilder mb, System.Random r, Vector3 c)
        {
            Vector3 Around(float minR, float maxR)
            {
                for (int i = 0; i < 24; i++)
                {
                    float a = (float)r.NextDouble() * Mathf.PI * 2, d = minR + (float)r.NextDouble() * (maxR - minR);
                    var p = new Vector3(l.X + Mathf.Cos(a) * d, 0, l.Z + Mathf.Sin(a) * d);
                    if (!_L.IsWater(p.x, p.z) && RoadDist(p.x, p.z) > 4.5f && !NearStation(p)) return _L.Ground(p.x, p.z);
                }
                return Vector3.positiveInfinity;
            }
            bool At(Vector3 p, float yaw = 0)
            {
                if (float.IsInfinity(p.x)) return false;
                mb.M = Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one); return true;
            }
            float Facing(Vector3 p) { var d = c - p; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }
            Vector3 Edge(float angle, float rr) => _L.Ground(l.X + Mathf.Cos(angle) * rr, l.Z + Mathf.Sin(angle) * rr);
            void Light(Vector3 p, string col, float range, float intensity)
            {
                var go = new GameObject("light"); go.transform.SetParent(g, false); go.transform.position = p;
                var li = go.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex(col); li.range = range; li.intensity = intensity; li.shadows = LightShadows.None;
            }
            // a solid prop: drawn, and not walked through
            void Solid(Vector3 p, float yaw, Vector3 size) => AddCollider(g, p + Vector3.up * size.y / 2, size, yaw);

            switch (l.Id)
            {
                case "zarathel_plaza":
                    for (int i = 0; i < 8; i++)   // palms round the square, clear of the stalls
                    {
                        float a = i * Mathf.PI / 4 + 0.5f; var p = Edge(a, l.Radius + 5.5f);
                        if (RoadDist(p.x, p.z) < 4f || NearTownBuilding(p, 1.5f)) continue;
                        At(p); DesertProps.Palm(mb, 800 + i, 1.1f);
                    }
                    break;
                case "spice_row":
                    for (int i = 0; i < 5; i++) if (At(Around(l.Radius * 0.6f, l.Radius + 1), r.Next(360)))
                            for (int k = 0; k < 3; k++)
                            {
                                var at = new Vector3(k * 0.7f - 0.7f, 0, (k % 2) * 0.4f);
                                mb.Cylinder(at, 0.34f, 0.38f, 0.5f, 8, MeshKit.Hex("#b89a68")); mb.Cone(at + Vector3.up * 0.5f, 0.32f, 0.3f, 8, MeshKit.Hex(new[] { "#c8402a", "#e0a030", "#7a8a3a" }[k]));
                            }
                    break;
                case "sandhaven":
                    for (int i = 0; i < 5; i++) if (At(Around(l.Radius + 4, l.Radius + 16))) DesertProps.Palm(mb, 820 + i);
                    for (int i = 0; i < 3; i++) if (At(Around(l.Radius * 0.6f, l.Radius + 3), r.Next(360))) { mb.Box(new Vector3(0, 0.45f, 0), new Vector3(0.9f, 0.9f, 0.9f), RealmProps.Plank); mb.Box(new Vector3(0.9f, 0.3f, 0.2f), new Vector3(0.6f, 0.6f, 0.6f), RealmProps.DarkWood); }
                    break;
                case "palmwell":
                    for (int i = 0; i < 12; i++) if (At(Around(l.Radius + 2, l.Radius + 18))) DesertProps.Palm(mb, 840 + i, 1.1f);
                    for (int i = 0; i < 6; i++) if (At(Around(l.Radius, l.Radius + 8))) RealmProps.Reeds(mb, r.Next());
                    break;
                case "caravans_rest":
                    for (int i = 0; i < 4; i++) if (At(Around(l.Radius * 0.7f, l.Radius + 6), r.Next(360))) DesertProps.Camel(mb, 860 + i);
                    for (int i = 0; i < 3; i++) { var p = Around(l.Radius * 0.8f, l.Radius + 6); if (At(p, Facing(p))) Props.Tent(mb, MeshKit.Hex(i % 2 == 0 ? "#c8502a" : "#3a8a98")); }
                    if (At(Around(l.Radius * 0.6f, l.Radius + 3), r.Next(360))) RealmProps.Cart(mb, false);
                    break;
                case "long_dunes":
                    for (int i = 0; i < 2; i++) { var p = Around(l.Radius * 0.8f, l.Radius + 6); if (At(p, r.Next(360))) { DesertProps.RibCage(mb, i); Solid(p, mb.M.rotation.eulerAngles.y, new Vector3(3.4f, 2f, 5.6f)); } }
                    for (int i = 0; i < 4; i++) if (At(Around(l.Radius * 0.5f, l.Radius + 4), r.Next(360))) BonePile(mb, r, 1f);
                    for (int i = 0; i < 4; i++) if (At(Around(l.Radius, l.Radius + 7))) DesertProps.Cactus(mb, 880 + i);
                    break;
                case "petrified_grove":
                    for (int i = 0; i < 9; i++) { var p = Around(l.Radius * 0.8f, l.Radius + 8); if (!At(p, r.Next(360))) continue; DesertProps.Pillar(mb, 1.2f + (float)r.NextDouble() * 2.4f, true); }
                    break;
                case "scorpion_flats":
                    for (int i = 0; i < 8; i++) if (At(Around(l.Radius * 0.8f, l.Radius + 7), r.Next(360))) Props.Rock(mb, DesertProps.DarkSandstone, 900 + i, true, 1.5f + (float)r.NextDouble() * 1.3f);
                    { var p = Around(l.Radius + 2, l.Radius + 4); if (At(p, Facing(p))) Props.CaveMouth(mb); }   // the queen's hole
                    break;
                case "skyglass_spires":
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i * Mathf.PI * 2 / 7 + 0.2f; var p = Edge(a, l.Radius + 2.5f + (i % 2) * 3f);
                        if (RoadDist(p.x, p.z) < 5f || _L.IsWater(p.x, p.z)) continue;
                        At(p, r.Next(360)); DesertProps.GlassSpire(mb, 920 + i, 8f + (float)r.NextDouble() * 7f); Solid(p, 0, new Vector3(3.2f, 4f, 3.2f));
                    }
                    Light(c + Vector3.up * 6, "#ffd080", 26, 0.9f);
                    break;
                case "glassfields":
                    for (int i = 0; i < 12; i++) { var p = Around(l.Radius * 0.85f, l.Radius + 9); if (At(p, r.Next(360))) DesertProps.GlassShards(mb, 940 + i, 1.3f + (float)r.NextDouble()); }
                    Light(c + Vector3.up * 4, "#ffb050", 28, 1.2f);
                    break;
                case "shardfall_mine":
                    for (int i = 0; i < 8; i++) if (At(Around(l.Radius * 0.8f, l.Radius + 7), r.Next(360))) Props.Rock(mb, MeshKit.Hex("#3e3834"), 960 + i, true, 1.6f + (float)r.NextDouble() * 1.2f);
                    for (int i = 0; i < 3; i++) if (At(Around(l.Radius * 0.8f, l.Radius + 5), r.Next(360))) DesertProps.GlassShards(mb, 970 + i);
                    for (int i = 0; i < 2; i++) if (At(Around(l.Radius * 0.6f, l.Radius + 2), r.Next(360))) RealmProps.MineCart(mb);
                    break;
                case "mirage_flats":
                    for (int i = 0; i < 6; i++)   // a gate to nowhere, and the stumps of others
                    {
                        float a = i * Mathf.PI / 3 + 0.4f; var p = Edge(a, l.Radius + 3f);
                        if (RoadDist(p.x, p.z) < 4f || _L.IsWater(p.x, p.z)) continue;
                        At(p, Facing(p));
                        foreach (var x in new[] { -1.4f, 1.4f }) mb.Box(new Vector3(x, i % 2 == 0 ? 1.9f : 0.8f, 0), new Vector3(0.6f, i % 2 == 0 ? 4f : 1.8f, 0.6f), DesertProps.PaleStone);
                        if (i % 2 == 0) mb.Box(new Vector3(0, 4.1f, 0), new Vector3(3.8f, 0.5f, 0.8f), DesertProps.PaleStone);
                    }
                    Light(c + Vector3.up * 3, "#b090ff", 26, 1.1f);
                    break;
                case "sunken_necropolis":
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i * Mathf.PI * 2 / 7 + 0.3f; var p = Edge(a, l.Radius + 6f);
                        if (RoadDist(p.x, p.z) < 8f || _L.IsWater(p.x, p.z)) continue;
                        float size = 5f + (float)r.NextDouble() * 2f, yaw = Facing(p);
                        At(p, yaw); DesertProps.Tomb(mb, i, size); Solid(p, yaw, new Vector3(size, 3f, size));
                    }
                    for (int i = 0; i < 4; i++) { float a = i * Mathf.PI / 2 + 0.9f; var p = Edge(a, l.Radius * 0.75f); if (RoadDist(p.x, p.z) < 4.5f) continue; At(p); DesertProps.Obelisk(mb, 5f, i % 2 == 1); }
                    Light(c + Vector3.up * 3, "#ffb060", 24, 0.9f);
                    break;
                case "hall_of_the_first_sun":
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.PI / 6; var p = Edge(a, l.Radius + 1.5f);
                        if (RoadDist(p.x, p.z) < 4f) continue;
                        At(p); DesertProps.Pillar(mb, i % 4 == 3 ? 1.8f : 5f, i % 4 == 3); Solid(p, 0, new Vector3(1.2f, 4f, 1.2f));
                    }
                    {
                        var from = _L.Center("caravans_rest"); var road = new Vector3(from.x - l.X, 0, from.z - l.Z).normalized;   // the throne faces the way in
                        var p = _L.Ground(l.X - road.x * (l.Radius + 5f), l.Z - road.z * (l.Radius + 5f)); float yaw = Facing(p);
                        At(p, yaw); DesertProps.SeatedKing(mb); Solid(p, yaw, new Vector3(3f, 5f, 3.6f));
                    }
                    Light(c + Vector3.up * 7, "#ffe0a0", 30, 1.8f);
                    break;
                case "dunestalker_camp": BuildEnemyCamp(l, g, mb, r, c, "#a8583a", true); break;
                case "sunscale_basin":
                    for (int i = 0; i < 3; i++) { var p = Around(l.Radius * 0.9f, l.Radius + 7); if (At(p, r.Next(360))) { DesertProps.RibCage(mb, 10 + i); Solid(p, mb.M.rotation.eulerAngles.y, new Vector3(3.4f, 2f, 5.6f)); } }
                    for (int i = 0; i < 7; i++) if (At(Around(l.Radius * 0.9f, l.Radius + 8), r.Next(360))) Props.Rock(mb, DesertProps.Sandstone, 990 + i, true, 1.8f + (float)r.NextDouble() * 1.4f);
                    for (int i = 0; i < 5; i++) if (At(Around(l.Radius * 0.5f, l.Radius + 3), r.Next(360))) BonePile(mb, r, 1.2f);
                    break;
            }
        }
    }
}
