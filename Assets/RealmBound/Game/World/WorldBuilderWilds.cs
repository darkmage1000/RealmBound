using RealmBound.Core.Content;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>How each lair out in the wilds looks: silk in Cobweb Hollow, stolen lamps on the Drowned Road, walls getting up at the Broken Terrace.</summary>
    public partial class WorldBuilder
    {
        /// <returns>True when the place is one of these lairs and has been dressed.</returns>
        bool DressWilds(LocationDef l, Transform g, MeshBuilder mb, System.Random r, Vector3 c)
        {
            Vector3 Around(float minR, float maxR)
            {
                for (int i = 0; i < 24; i++)
                {
                    float a = (float)r.NextDouble() * Mathf.PI * 2, d = minR + (float)r.NextDouble() * (maxR - minR);
                    var p = new Vector3(l.X + Mathf.Cos(a) * d, 0, l.Z + Mathf.Sin(a) * d);
                    if (!_L.IsWater(p.x, p.z) && RoadDist(p.x, p.z) > 4f && !NearStation(p)) return _L.Ground(p.x, p.z);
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
            bool Clear(Vector3 p, float road = 4f) => RoadDist(p.x, p.z) > road && !_L.IsWater(p.x, p.z);
            void Light(Vector3 p, string col, float range, float intensity, bool flicker = false)
            {
                var go = new GameObject("light"); go.transform.SetParent(g, false); go.transform.position = p;
                var li = go.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex(col); li.range = range; li.intensity = intensity; li.shadows = LightShadows.None;
                if (flicker) go.AddComponent<Flicker>();
            }
            void Solid(Vector3 p, float yaw, Vector3 size) => AddCollider(g, p + Vector3.up * size.y / 2, size, yaw);
            // a thin strand from one point to another, in the space of mb.M
            void Strand(Vector3 a, Vector3 b, float w, Color col)
            {
                var old = mb.M; var d = b - a; if (d.sqrMagnitude < 0.001f) return;
                mb.M = old * Matrix4x4.TRS((a + b) / 2, Quaternion.LookRotation(d), Vector3.one); mb.Box(Vector3.zero, new Vector3(w, w, d.magnitude), col); mb.M = old;
            }

            switch (l.Id)
            {
                case "adderbank":
                    for (int i = 0; i < 9; i++) if (At(Around(l.Radius * 0.75f, l.Radius + 6), r.Next(360))) { mb.Cylinder(Vector3.zero, 0.9f + (float)r.NextDouble() * 0.7f, 0.7f, 0.22f, 7, MeshKit.Hex("#cfc3a4")); }   // flat stones to bask on
                    for (int i = 0; i < 10; i++) if (At(Around(l.Radius * 0.8f, l.Radius + 7), r.Next(360))) { if (i % 2 == 0) Props.Bush(mb, r.Next()); else Props.Flowers(mb, r.Next()); }
                    return true;

                case "threshing_floor":
                    for (int i = 0; i < 6; i++) if (At(Around(l.Radius * 0.8f, l.Radius + 6), r.Next(360)))   // hay ricks
                        { mb.Cylinder(Vector3.zero, 1.2f, 1.35f, 1.1f, 10, MeshKit.Hex("#d8b850")); mb.Cone(Vector3.up * 1.1f, 1.45f, 1.3f, 10, MeshKit.Hex("#c8a440")); }
                    for (int i = 0; i < 5; i++)   // empty scarecrow poles
                    {
                        var p = Around(l.Radius * 0.7f, l.Radius + 2); if (!At(p, Facing(p) + r.Next(-30, 30))) continue;
                        mb.Box(new Vector3(0, 1f, 0), new Vector3(0.12f, 2f, 0.12f), Props.DarkBark); mb.Box(new Vector3(0, 1.5f, 0), new Vector3(1.5f, 0.1f, 0.1f), Props.DarkBark);
                        if (i % 2 == 0) mb.Box(new Vector3(0.35f, 1.35f, 0), new Vector3(0.5f, 0.35f, 0.14f), MeshKit.Hex("#8a5a3a"));
                    }
                    if (At(Around(l.Radius * 0.8f, l.Radius + 3), r.Next(360))) RealmProps.Cart(mb, true);
                    return true;

                case "cobweb_hollow":
                {
                    var silk = MeshKit.Hex("#eceaf4");
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i * Mathf.PI * 2 / 9 + 0.15f; var p = Edge(a, l.Radius + 2f); var q = Edge(a + Mathf.PI * 2 / 9 * 0.8f, l.Radius + 2f);
                        if (!Clear(p)) continue;
                        At(p, r.Next(360)); Props.Tree(mb, "dead", 1200 + i, 1.5f); Solid(p, 0, new Vector3(0.8f, 3f, 0.8f));
                        if (!Clear(q) || !Clear((p + q) / 2)) continue;
                        mb.M = Matrix4x4.identity;   // an orb web strung to the next tree
                        var mid = (p + q) / 2 + Vector3.up * 2.4f; var side = (q - p).normalized;
                        Vector3 Rim(float t) => mid + side * Mathf.Cos(t) * 2.2f + Vector3.up * Mathf.Sin(t) * 1.7f;
                        for (int k = 0; k < 8; k++)
                        {
                            float t0 = k * Mathf.PI / 4, t1 = (k + 1) * Mathf.PI / 4; Strand(mid, Rim(t0), 0.035f, silk);
                            for (int ring = 1; ring <= 3; ring++) Strand(Vector3.Lerp(mid, Rim(t0), ring / 3f), Vector3.Lerp(mid, Rim(t1), ring / 3f), 0.03f, silk);
                        }
                    }
                    for (int i = 0; i < 7; i++) if (At(Around(l.Radius * 0.7f, l.Radius + 3), r.Next(360)))   // things wrapped up for later
                        { float s = 0.6f + (float)r.NextDouble() * 0.5f; mb.Sphere(new Vector3(0, s * 0.8f, 0), new Vector3(s * 0.6f, s, s * 0.6f), 6, 8, silk); }
                    Light(c + Vector3.up * 3, "#b0a8e0", 24, 0.7f);
                    return true;
                }

                case "reedback_shingle":
                    for (int i = 0; i < 16; i++) if (At(Around(l.Radius * 0.7f, l.Radius + 6), r.Next(360))) mb.Sphere(new Vector3(0, 0.1f, 0), new Vector3(0.5f + (float)r.NextDouble() * 0.7f, 0.35f, 0.5f + (float)r.NextDouble() * 0.5f), 5, 8, MeshKit.Hex(i % 2 == 0 ? "#9a9a8c" : "#7c8478"));
                    for (int i = 0; i < 12; i++) if (At(Around(l.Radius * 0.8f, l.Radius + 6))) RealmProps.Reeds(mb, r.Next());
                    { var p = Around(l.Radius + 1, l.Radius + 4); if (At(p, r.Next(360))) RealmProps.Boat(mb, MeshKit.Hex("#6a5a4a"), false); }   // nobody came back for it
                    return true;

                case "broken_terrace":
                    for (int row = 0; row < 2; row++)
                        for (int i = 0; i < 11; i++)   // two curved rows of wall, with gaps where a piece has walked off
                        {
                            float a = i * 0.26f + 0.4f + row * 0.1f, rr = l.Radius + 1.5f + row * 4f; var p = Edge(a, rr); if (!Clear(p, 4.5f) || (i + row * 2) % 4 == 3) continue;
                            float yaw = Facing(p), h = 0.9f + (float)r.NextDouble() * 0.5f; At(p, yaw);
                            for (int k = 0; k < 3; k++) mb.Box(new Vector3(k * 1.1f - 1.1f, h * 0.5f, 0), new Vector3(1.06f, h + (k % 2) * 0.14f, 0.8f), MeshKit.Hex(k % 2 == 0 ? "#a8a692" : "#96947f"));
                            Solid(p, yaw, new Vector3(3.3f, h, 0.9f));
                        }
                    for (int i = 0; i < 8; i++) if (At(Around(l.Radius, l.Radius + 7), r.Next(360))) { mb.Box(new Vector3(0, 0.55f, 0), new Vector3(0.08f, 1.1f, 0.08f), Props.DarkBark); mb.Sphere(new Vector3(0, 0.95f, 0), new Vector3(0.45f, 0.35f, 0.45f), 4, 6, MeshKit.Hex("#6f8a3a")); }   // old vines
                    return true;

                case "screecher_crag":
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i * Mathf.PI * 2 / 7 + 0.3f; var p = Edge(a, l.Radius + 2.5f); if (!Clear(p, 5f)) continue;
                        float h = 3.5f + (float)r.NextDouble() * 3f; At(p, r.Next(360));
                        mb.Cylinder(new Vector3(0, -0.5f, 0), 1.5f, 0.7f, h, 6, MeshKit.Hex("#77777f")); Solid(p, 0, new Vector3(2.4f, h, 2.4f));
                        if (i % 2 != 0) continue;
                        for (int k = 0; k < 9; k++) { float t = k * Mathf.PI * 2 / 9; Strand(new Vector3(Mathf.Cos(t) * 0.9f, h - 0.4f, Mathf.Sin(t) * 0.9f), new Vector3(Mathf.Cos(t + 1.1f) * 0.9f, h - 0.15f, Mathf.Sin(t + 1.1f) * 0.9f), 0.12f, Props.DarkBark); }   // a nest
                    }
                    for (int i = 0; i < 5; i++) if (At(Around(l.Radius * 0.6f, l.Radius + 2), r.Next(360))) BonePile(mb, r, 1f);
                    return true;

                case "drowned_road":
                {
                    for (int i = 0; i < 10; i++) if (At(Around(l.Radius * 0.9f, l.Radius + 9), r.Next(360))) Props.Tree(mb, "dead", 1300 + i, 1.2f);
                    for (int i = 0; i < 14; i++) if (At(Around(l.Radius * 0.6f, l.Radius + 7))) RealmProps.Reeds(mb, r.Next());
                    var from = _L.Center("sunken_chapel"); var way = new Vector3(l.X - from.x, 0, l.Z - from.z).normalized; var across = new Vector3(-way.z, 0, way.x);
                    float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
                    for (int i = -3; i <= 4; i++)   // the old causeway, sinking, with a stolen lamp at every other stone
                    {
                        var mid = new Vector3(l.X, 0, l.Z) + way * i * 4f;
                        if (i > 0) { At(_L.Ground(mid.x, mid.z), yaw + r.Next(-8, 8)); mb.Box(new Vector3(0, 0.02f, 0), new Vector3(3.2f, 0.16f, 3.4f), RealmProps.WallStone); }
                        if (i % 2 != 0) continue;
                        var p = mid + across * (i % 4 == 0 ? 4.6f : -4.6f); p = _L.Ground(p.x, p.z); if (!Clear(p, 2.5f)) continue;
                        At(p, yaw); mb.Box(new Vector3(0, 1.1f, 0), new Vector3(0.14f, 2.4f, 0.14f), Props.DarkBark); mb.Box(new Vector3(0, 2.45f, 0), new Vector3(0.38f, 0.5f, 0.38f), MeshKit.Hex("#b8ffc0"));
                    }
                    Light(c + Vector3.up * 2.5f, "#90f0a0", 26, 1.2f, true);
                    return true;
                }

                case "singing_ice":
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.PI / 6 + 0.1f; var p = Edge(a, l.Radius + 1.5f + (i % 3)); if (!Clear(p)) continue;
                        At(p, r.Next(360)); Props.Crystal(mb, 1400 + i, MeshKit.Hex(i % 2 == 0 ? "#a8e0f4" : "#d8f4ff"));
                        mb.Cone(new Vector3(0, -0.3f, 0), 0.8f, 3f + (float)r.NextDouble() * 3f, 5, MeshKit.Hex("#bfe8f8")); Solid(p, 0, new Vector3(1.3f, 3f, 1.3f));
                    }
                    Light(c + Vector3.up * 4, "#80ffd8", 26, 1.1f);
                    return true;

                case "the_smoulder":
                {
                    Color crust = MeshKit.Hex("#2e2824"), ember = MeshKit.Hex("#ff7a28");
                    for (int i = 0; i < 12; i++) if (At(Around(l.Radius * 0.65f, l.Radius + 5), r.Next(360)))   // cracks with fire in them
                        {
                            float len = 1.6f + (float)r.NextDouble() * 1.6f;
                            mb.Box(new Vector3(0, 0.03f, 0), new Vector3(0.7f, 0.1f, len), crust); mb.Box(new Vector3(0, 0.07f, 0), new Vector3(0.26f, 0.06f, len * 0.86f), ember);
                        }
                    for (int i = 0; i < 8; i++) if (At(Around(l.Radius, l.Radius + 8), r.Next(360))) Props.Tree(mb, "dead", 1500 + i, 1.1f);
                    for (int i = 0; i < 4; i++)   // chimneys of slag
                    {
                        float a = i * Mathf.PI / 2 + 0.6f; var p = Edge(a, l.Radius + 2.5f); if (!Clear(p, 5f)) continue;
                        At(p); mb.Cylinder(new Vector3(0, -0.3f, 0), 1.5f, 0.75f, 2.6f, 7, crust, true, ember); Solid(p, 0, new Vector3(2.4f, 2.4f, 2.4f)); Light(p + Vector3.up * 3f, "#ff8030", 11, 1.1f, true);
                    }
                    Light(c + Vector3.up * 2, "#ff7030", 24, 0.9f, true);
                    return true;
                }
            }
            return false;
        }
    }
}
