using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// Walk-in town buildings: a shell whose roof and upper walls lift away while you're inside,
    /// furnished by trade (bank counter behind glass, shop shelves, an inn's bar, a smithy's forge row).
    /// </summary>
    public partial class WorldBuilder
    {
        const float CutHeight = 1.15f;   // walls stay this tall while you're indoors

        static Color C(string hex) => MeshKit.Hex(hex);

        void BuildInterior(Interior i, LocationDef l, Transform parent)
        {
            var root = new GameObject(l.Name).transform;
            root.SetParent(parent, false);
            root.position = i.Center; root.rotation = i.Rot;

            float w = i.Size.x, d = i.Size.y, H = i.WallHeight, t = Interior.Wall, D = Interior.DoorWidth;
            Color wall, roof, floor, trim = Props.Timber;
            switch (i.Kind)
            {
                case InteriorKind.Bank: wall = C("#cfc8b8"); roof = Props.RoofSlate; floor = C("#d8d2c4"); trim = C("#9a8f7a"); break;
                case InteriorKind.Tradehall: wall = C("#d8c9a6"); roof = Props.RoofBlue; floor = C("#a07a4a"); break;
                case InteriorKind.Guild: wall = C("#7a6e62"); roof = Props.RoofSlate; floor = C("#4a4038"); break;
                case InteriorKind.Workshop: wall = C("#a89f92"); roof = Props.Thatch; floor = C("#6f6b65"); break;
                case InteriorKind.Inn: wall = Props.Plaster; roof = l.Id == "gilded_goose" ? C("#c9a45c") : Props.Thatch; floor = C("#7a5a38"); break;
                default:
                    wall = Props.Plaster; floor = C("#8a6a48");
                    roof = l.Id == "arcanist" ? C("#5b3d8a") : l.Id == "tailor" ? C("#8a3d6b") : l.Id == "archery" ? C("#3d6b45") : l.Id == "highcrown_armoury" ? Props.RoofSlate : Props.RoofRed;
                    break;
            }

            bool waste = l.Region == "zarath";   // Zarathel: white walls, tiled floors, flat roofs and domes
            if (waste) { wall = DesertProps.White; floor = C(i.Kind == InteriorKind.Workshop ? "#a89878" : "#c8a878"); trim = DesertProps.DarkSandstone; roof = i.Kind == InteriorKind.Tradehall || i.Kind == InteriorKind.Bank ? DesertProps.DomeGold : DesertProps.DomeBlue; }

            // ---- the part that always shows: floor, low walls, furniture ----
            var lo = new MeshBuilder();
            const float y0 = -0.5f;   // sink the walls so sloping ground never shows a gap
            lo.Box(new Vector3(0, 0.02f, 0), new Vector3(w - 2 * t + 0.02f, 0.06f, d - 2 * t + 0.02f), floor);
            Walls(lo, w, d, t, D, y0, CutHeight, wall);
            foreach (var (c, s) in WallSegments(w, d, t, D))   // a rail along the cut edge
                lo.Box(new Vector3(c.x, CutHeight + 0.03f, c.y), new Vector3(s.x + 0.04f, 0.06f, s.y + 0.04f), trim);
            lo.Box(new Vector3(0, 0.03f, d / 2 - t / 2), new Vector3(D, 0.07f, t + 0.1f), Props.Stone);   // threshold
            // an open door leaf, swung back against the inside of the front wall
            lo.Box(new Vector3(-D / 2 - 0.55f, 1.25f, d / 2 - t - 0.06f), new Vector3(1.1f, 2.5f, 0.08f), C("#4a2f1c"));
            Furnish(lo, i, l);
            var loGo = MeshKit.Spawn(l.Name + " (inside)", lo.Build(l.Id + "_in"), root, i.Center);
            loGo.transform.rotation = i.Rot;

            // ---- upper walls and roof: lifted away while the player is inside ----
            var up = new MeshBuilder();
            Walls(up, w, d, t, D, CutHeight, H, wall);
            up.Box(new Vector3(0, (Interior.DoorHeight + H) / 2, d / 2 - t / 2), new Vector3(D, H - Interior.DoorHeight, t), wall);   // over the door
            up.Box(new Vector3(0, Interior.DoorHeight + 0.08f, d / 2 + 0.02f), new Vector3(D + 0.4f, 0.16f, 0.12f), trim);
            foreach (var sx in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 })
                    up.Box(new Vector3(sx * (w / 2 - 0.12f), H / 2, sz * (d / 2 - 0.12f)), new Vector3(0.34f, H + 0.02f, 0.34f), trim);
            // windows: through the wall so they read from both sides
            foreach (var sx in new[] { -1, 1 })
            {
                float wx = sx * Mathf.Max(D / 2 + 1.0f, w * 0.3f);
                if (Mathf.Abs(wx) < w / 2 - 0.8f)
                {
                    up.Box(new Vector3(wx, 1.95f, d / 2 - t / 2), new Vector3(1.0f, 0.9f, t + 0.06f), Props.Glass);
                    up.Box(new Vector3(wx, 1.45f, d / 2 + 0.05f), new Vector3(1.2f, 0.1f, 0.2f), trim);
                }
                up.Box(new Vector3(sx * (w / 2 - t / 2), 1.95f, -d * 0.2f), new Vector3(t + 0.06f, 0.9f, 1.0f), Props.Glass);
            }
            if (waste) { DesertProps.FlatRoof(up, H, w, d, wall); DesertProps.Dome(up, new Vector3(0, H + 0.1f, 0), Mathf.Min(w, d) * (i.Kind == InteriorKind.Tradehall ? 0.4f : 0.3f), roof); }
            else if (!Props.PitchedRoof(up, H, w, d, i.Kind == InteriorKind.Bank ? 1.4f : H * 0.62f, 0.45f, roof, wall, false))
                up.Roof(new Vector3(0, H, 0), w, d, i.Kind == InteriorKind.Bank ? 1.4f : H * 0.62f, 0.45f, roof);
            Exterior(up, i, l, w, d, H, trim);
            var upGo = MeshKit.Spawn(l.Name + " (roof)", up.Build(l.Id + "_up"), root, i.Center);
            upGo.transform.rotation = i.Rot;

            // ---- walls block walking (low colliders, so clicks inside still land on the floor) ----
            foreach (var (c, s) in WallSegments(w, d, t, D))
            {
                var cgo = new GameObject("wall");
                cgo.transform.SetParent(root, false);
                cgo.transform.localPosition = new Vector3(c.x, 0.6f, c.y);
                cgo.AddComponent<BoxCollider>().size = new Vector3(s.x, 1.2f, s.y);
            }

            var zone = root.gameObject.AddComponent<InteriorZone>();
            zone.Plan = i; zone.Upper = upGo;

            Counters(i, l, root);
        }

        /// <summary>The wall pieces (centre, size in x/z) in local space: back, left, right and the two front pieces beside the door.</summary>
        static (Vector2 c, Vector2 s)[] WallSegments(float w, float d, float t, float door)
        {
            float fw = (w - door) / 2;
            return new[]
            {
                (new Vector2(0, -d / 2 + t / 2), new Vector2(w, t)),
                (new Vector2(-w / 2 + t / 2, 0), new Vector2(t, d)),
                (new Vector2(w / 2 - t / 2, 0), new Vector2(t, d)),
                (new Vector2(-(door / 2 + fw / 2), d / 2 - t / 2), new Vector2(fw, t)),
                (new Vector2(door / 2 + fw / 2, d / 2 - t / 2), new Vector2(fw, t)),
            };
        }

        static void Walls(MeshBuilder b, float w, float d, float t, float door, float yA, float yB, Color col)
        {
            foreach (var (c, s) in WallSegments(w, d, t, door))
                b.Box(new Vector3(c.x, (yA + yB) / 2, c.y), new Vector3(s.x, yB - yA, s.y), col);
        }

        // ===================== outside dressing (hidden with the roof) =====================
        void Exterior(MeshBuilder b, Interior i, LocationDef l, float w, float d, float H, Color trim)
        {
            switch (i.Kind)
            {
                case InteriorKind.Bank:
                    for (int k = 0; k < 4; k++)
                    {
                        float x = -w / 2 + 1 + k * (w - 2) / 3f;
                        if (Mathf.Abs(x) < Interior.DoorWidth / 2 + 0.3f) x += Mathf.Sign(x == 0 ? 1 : x) * 0.8f;
                        b.Cylinder(new Vector3(x, 0, d / 2 + 0.7f), 0.36f, 0.32f, H, 10, C("#ece6d8"));
                    }
                    b.Box(new Vector3(0, H + 0.1f, d / 2 + 0.4f), new Vector3(w + 0.4f, 0.5f, 1.4f), C("#cfc8b8"));
                    b.Box(new Vector3(0, H - 0.5f, d / 2 + 1.12f), new Vector3(3.6f, 0.6f, 0.1f), Props.Gold);
                    b.Box(new Vector3(0, 0.05f, d / 2 + 0.7f), new Vector3(w + 0.6f, 0.2f, 1.6f), Props.Stone);
                    break;
                case InteriorKind.Tradehall:
                    for (int k = 0; k < 4; k++)
                    {
                        float x = -w / 2 + 1.6f + k * (w - 3.2f) / 3f;
                        if (Mathf.Abs(x) < Interior.DoorWidth / 2 + 0.6f) continue;
                        b.Box(new Vector3(x, H * 0.7f, d / 2 + 0.06f), new Vector3(1.1f, 2.2f, 0.08f), k % 2 == 0 ? Props.Cloth : C("#2c5a8c"));
                    }
                    b.Box(new Vector3(0, Interior.DoorHeight + 0.5f, d / 2 + 1.2f), new Vector3(w * 0.6f, 0.12f, 2.4f), C("#c9a45c"));   // awning
                    break;
                case InteriorKind.Workshop:
                    // a chimney over every fire
                    var row = l.Stations.Where(s => s != "task_board").ToList();
                    for (int k = 0; k < row.Count; k++)
                        if (row[k] == "furnace" || row[k] == "range" || row[k] == "bloomery")
                        {
                            var lp = i.ToLocal(_L.StationPos(l.Id, row[k]));
                            if (!Props.Building(b, "chimney", new Vector3(lp.x, H - 0.6f, -d / 2 + 0.7f), 0, new Vector3(1.25f, 1.05f, 1.25f), z => z == "chimney" ? Props.DarkStone : (Color?)null))
                                b.Box(new Vector3(lp.x, H + 0.6f, -d / 2 + 0.7f), new Vector3(0.9f, 2.6f, 0.9f), Props.DarkStone);
                        }
                    break;
                default:
                    // a hanging sign by the door
                    var seed = l.Id.GetHashCode();
                    b.Box(new Vector3(Interior.DoorWidth / 2 + 0.9f, Interior.DoorHeight + 0.4f, d / 2 + 0.5f), new Vector3(0.08f, 0.08f, 1.0f), trim);
                    b.Box(new Vector3(Interior.DoorWidth / 2 + 0.9f, Interior.DoorHeight - 0.05f, d / 2 + 0.85f), new Vector3(0.06f, 0.7f, 0.6f), Color.HSVToRGB(((seed & 0xff) / 255f), 0.5f, 0.6f));
                    if (i.Kind == InteriorKind.Inn && !Props.Building(b, "chimney", new Vector3(w * 0.25f, H + H * 0.5f - 0.9f, -d * 0.1f), 0, Vector3.one, z => z == "chimney" ? Props.DarkStone : (Color?)null))
                        b.Box(new Vector3(w * 0.25f, H + H * 0.5f, -d * 0.1f), new Vector3(0.7f, 1.8f, 0.7f), Props.DarkStone);
                    break;
            }
        }

        // ===================== furniture =====================
        void Furnish(MeshBuilder b, Interior i, LocationDef l)
        {
            float hw = i.HalfW - Interior.Wall, hd = i.HalfD - Interior.Wall;
            var rnd = new System.Random(l.Id.GetHashCode());
            Color Goods() => Color.HSVToRGB((float)rnd.NextDouble(), 0.35f + 0.4f * (float)rnd.NextDouble(), 0.45f + 0.4f * (float)rnd.NextDouble());
            var wood = C("#6b4a2f"); var dark = C("#4a3322");
            switch (i.Kind)
            {
                case InteriorKind.Bank:
                {
                    // the vault door on the back wall
                    b.Box(new Vector3(0, 1.4f, -hd + 0.08f), new Vector3(2.2f, 2.2f, 0.12f), C("#5a6068"));
                    b.Box(new Vector3(0, 1.4f, -hd + 0.18f), new Vector3(1.7f, 1.7f, 0.12f), C("#7a828c"));
                    for (int k = 0; k < 4; k++) b.Box(new Vector3(0, 1.4f, -hd + 0.27f), k % 2 == 0 ? new Vector3(1.0f, 0.08f, 0.06f) : new Vector3(0.08f, 1.0f, 0.06f), Props.Gold);
                    // desks and ledgers behind the counter
                    foreach (var s in i.Staff) { b.Box(new Vector3(s.x + 0.9f, 0.4f, s.y - 0.4f), new Vector3(0.8f, 0.8f, 0.5f), wood); b.Box(new Vector3(s.x + 0.9f, 0.83f, s.y - 0.4f), new Vector3(0.4f, 0.06f, 0.3f), C("#e8dcc2")); }
                    // glass partition frame on the counter
                    float cz = i.CounterAt.y, half = i.CounterWidth / 2;
                    for (float x = -half; x <= half + 0.01f; x += i.CounterWidth / 6f) b.Box(new Vector3(x, 1.9f, cz), new Vector3(0.08f, 1.6f, 0.1f), Props.Gold);
                    b.Box(new Vector3(0, 2.72f, cz), new Vector3(i.CounterWidth, 0.1f, 0.14f), Props.Gold);
                    b.Box(new Vector3(0, 2.95f, cz), new Vector3(i.CounterWidth, 0.4f, 0.12f), C("#7d1f1f"));
                    // waiting benches and a long rug
                    foreach (var sx in new[] { -1, 1 }) Bench(b, new Vector3(sx * (hw - 0.45f), 0, hd - 2.4f), true, wood);
                    b.Box(new Vector3(0, 0.06f, (cz + hd) / 2 + 0.3f), new Vector3(2.4f, 0.03f, hd - cz - 1.2f), C("#8a2424"));
                    foreach (var sx in new[] { -1, 1 }) Plant(b, new Vector3(sx * (hw - 0.5f), 0, i.CounterAt.y + 1.0f));
                    break;
                }
                case InteriorKind.Tradehall:
                {
                    // price boards on the back wall
                    for (int k = -2; k <= 2; k++)
                    {
                        b.Box(new Vector3(k * 2.4f, 2.2f, -hd + 0.06f), new Vector3(2.0f, 1.4f, 0.08f), C("#2a2a26"));
                        for (int r = 0; r < 4; r++) b.Box(new Vector3(k * 2.4f - 0.3f, 2.65f - r * 0.3f, -hd + 0.11f), new Vector3(1.1f, 0.08f, 0.02f), C("#e8e0b0"));
                    }
                    foreach (var s in i.Staff) b.Box(new Vector3(s.x, 0.4f, s.y - 0.6f), new Vector3(1.2f, 0.8f, 0.5f), wood);
                    // crates of goods along the sides, a rug for the traders
                    foreach (var sx in new[] { -1, 1 })
                        for (int k = 0; k < 3; k++) Crate(b, new Vector3(sx * (hw - 0.6f), 0, -hd + 3.2f + k * 1.3f), 0.8f, k % 2 == 0 ? wood : C("#8a6a48"));
                    b.Box(new Vector3(0, 0.06f, 1.8f), new Vector3(5f, 0.03f, 3f), C("#2c5a8c"));
                    break;
                }
                case InteriorKind.Shop:
                case InteriorKind.Guild:
                {
                    // shelves on the back wall behind the keeper and along both sides
                    Shelves(b, new Vector3(0, 0, -hd + 0.3f), 2 * hw - 1.2f, 0, Goods, wood);
                    foreach (var sx in new[] { -1, 1 }) Shelves(b, new Vector3(sx * (hw - 0.3f), 0, -0.6f), 2.6f, sx * -90f, Goods, wood);
                    foreach (var sx in new[] { -1, 1 }) Barrel(b, new Vector3(sx * (hw - 0.6f), 0, hd - 1.2f), i.Kind == InteriorKind.Guild ? dark : wood);
                    Crate(b, new Vector3(-hw + 1.6f, 0, hd - 1.0f), 0.7f, C("#8a6a48"));
                    b.Box(new Vector3(0, 0.06f, 0.8f), new Vector3(2.6f, 0.03f, 2.4f), i.Kind == InteriorKind.Guild ? C("#3a2030") : C("#7a3030"));
                    if (i.Kind == InteriorKind.Guild) { Table(b, new Vector3(-1.6f, 0, 1.0f), wood); Candle(b, new Vector3(-1.6f, 0.82f, 1.0f)); }
                    break;
                }
                case InteriorKind.Inn:
                {
                    // bottles behind the bar, tables with stools, a hearth if the kitchen isn't at the back
                    Shelves(b, new Vector3(hw - 0.3f, 0, i.CounterAt.y), i.CounterWidth, -90f, Goods, wood);
                    for (int k = 0; k < 3; k++)
                    {
                        var tp = new Vector3(-hw + 2.4f + (k % 2) * 2.6f, 0, -hd + 3.2f + k * 1.9f);
                        if (tp.z > hd - 1.8f) continue;
                        Table(b, tp, wood);
                        foreach (var o in new[] { new Vector3(0.75f, 0, 0), new Vector3(-0.75f, 0, 0), new Vector3(0, 0, 0.75f) }) Stool(b, tp + o, wood);
                        Candle(b, tp + new Vector3(0, 0.82f, 0));
                    }
                    if (!l.Stations.Contains("range")) Hearth(b, new Vector3(-1.2f, 0, -hd + 0.45f));
                    Barrel(b, new Vector3(hw - 0.7f, 0, hd - 1.1f), wood);
                    Barrel(b, new Vector3(hw - 1.5f, 0, hd - 1.0f), wood);
                    break;
                }
                case InteriorKind.Workshop:
                {
                    // tool racks and benches along the sides, a coal heap and a water trough near the fires
                    Workbench(b, new Vector3(-hw + 0.6f, 0, 0.2f), wood);
                    b.Box(new Vector3(-hw + 0.06f, 1.7f, 1.6f), new Vector3(0.06f, 0.9f, 1.6f), dark);
                    for (int k = 0; k < 4; k++) b.Box(new Vector3(-hw + 0.14f, 1.7f, 1.0f + k * 0.4f), new Vector3(0.08f, 0.7f, 0.06f), C("#9aa0a8"));
                    bool fire = l.Stations.Any(s => s == "furnace" || s == "bloomery" || s == "range");
                    if (fire)
                    {
                        b.Sphere(new Vector3(hw - 0.9f, 0.15f, -hd + 0.9f), new Vector3(0.7f, 0.35f, 0.6f), 3, 6, C("#24221f"));
                        b.Box(new Vector3(hw - 0.5f, 0.35f, -hd + 2.6f), new Vector3(0.6f, 0.7f, 1.4f), wood);
                        b.Box(new Vector3(hw - 0.5f, 0.66f, -hd + 2.6f), new Vector3(0.46f, 0.04f, 1.26f), C("#3a5a7a"));
                    }
                    Crate(b, new Vector3(-hw + 0.7f, 0, hd - 1.1f), 0.8f, C("#8a6a48"));
                    break;
                }
            }
        }

        static void Shelves(MeshBuilder b, Vector3 at, float width, float yaw, System.Func<Color> goods, Color wood)
        {
            var r = Quaternion.Euler(0, yaw, 0);
            Vector3 P(float x, float y, float z) => at + r * new Vector3(x, y, z);
            Vector3 S(float x, float y, float z) { var v = r * new Vector3(x, y, z); return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)); }
            b.Box(P(0, 1.1f, 0), S(width, 2.2f, 0.06f), wood);
            for (int s = 0; s < 4; s++)
            {
                b.Box(P(0, 0.3f + s * 0.55f, 0.18f), S(width, 0.05f, 0.36f), wood);
                for (float x = -width / 2 + 0.2f; x < width / 2 - 0.15f; x += 0.32f)
                    if (((int)(x * 10) + s) % 5 != 0) b.Box(P(x, 0.45f + s * 0.55f, 0.18f), S(0.22f, 0.26f, 0.24f), goods());
            }
        }

        static void Bench(MeshBuilder b, Vector3 at, bool alongZ, Color wood)
        {
            var size = alongZ ? new Vector3(0.45f, 0.08f, 1.8f) : new Vector3(1.8f, 0.08f, 0.45f);
            b.Box(at + new Vector3(0, 0.45f, 0), size, wood);
            foreach (var s in new[] { -0.7f, 0.7f }) b.Box(at + (alongZ ? new Vector3(0, 0.22f, s) : new Vector3(s, 0.22f, 0)), new Vector3(0.4f, 0.44f, 0.4f), wood * 0.85f);
        }
        static void Table(MeshBuilder b, Vector3 at, Color wood)
        {
            b.Box(at + new Vector3(0, 0.76f, 0), new Vector3(1.1f, 0.07f, 1.1f), wood);
            b.Box(at + new Vector3(0, 0.38f, 0), new Vector3(0.16f, 0.76f, 0.16f), wood * 0.8f);
            b.Box(at + new Vector3(0, 0.03f, 0), new Vector3(0.6f, 0.06f, 0.6f), wood * 0.8f);
        }
        static void Stool(MeshBuilder b, Vector3 at, Color wood) => b.Cylinder(at, 0.2f, 0.2f, 0.48f, 6, wood * 0.9f);
        static void Barrel(MeshBuilder b, Vector3 at, Color wood)
        {
            b.Cylinder(at, 0.36f, 0.4f, 0.5f, 10, wood); b.Cylinder(at + Vector3.up * 0.5f, 0.4f, 0.36f, 0.5f, 10, wood);
            b.Cylinder(at + Vector3.up * 0.48f, 0.41f, 0.41f, 0.06f, 10, C("#4a4a48"), false);
        }
        static void Crate(MeshBuilder b, Vector3 at, float s, Color c) { b.Box(at + Vector3.up * s / 2, Vector3.one * s, c); b.Box(at + Vector3.up * s / 2, new Vector3(s + 0.02f, 0.08f, s + 0.02f), c * 0.7f); }
        static void Plant(MeshBuilder b, Vector3 at) { b.Cylinder(at, 0.25f, 0.3f, 0.45f, 8, C("#8a5a3a")); b.Sphere(at + Vector3.up * 0.85f, new Vector3(0.4f, 0.45f, 0.4f), 4, 7, C("#4f8f3a")); }
        static void Candle(MeshBuilder b, Vector3 at) { b.Cylinder(at, 0.05f, 0.05f, 0.18f, 6, C("#f0e8d0")); b.Box(at + Vector3.up * 0.22f, new Vector3(0.04f, 0.07f, 0.04f), C("#ffb040")); }
        static void Workbench(MeshBuilder b, Vector3 at, Color wood)
        {
            b.Box(at + new Vector3(0, 0.8f, 0), new Vector3(0.9f, 0.1f, 2.0f), wood);
            foreach (var z in new[] { -0.85f, 0.85f }) b.Box(at + new Vector3(0, 0.4f, z), new Vector3(0.7f, 0.8f, 0.1f), wood * 0.8f);
            b.Box(at + new Vector3(0.1f, 0.9f, -0.4f), new Vector3(0.3f, 0.1f, 0.5f), C("#9aa0a8"));
        }
        static void Hearth(MeshBuilder b, Vector3 at)
        {
            b.Box(at + new Vector3(0, 0.8f, 0), new Vector3(1.8f, 1.6f, 0.6f), Props.Stone);
            b.Box(at + new Vector3(0, 0.45f, 0.2f), new Vector3(1.0f, 0.7f, 0.3f), C("#2a1a10"));
            b.Box(at + new Vector3(0, 0.3f, 0.3f), new Vector3(0.6f, 0.2f, 0.2f), C("#ff7a20"));
        }

        // ===================== counters and the people behind them =====================
        void Counters(Interior i, LocationDef l, Transform root)
        {
            var shops = _db.Shops.Values.Where(s => s.Location == l.Id).ToList();
            bool along = i.CounterFacing.x != 0;   // a counter against a side wall runs along z
            if (i.CounterWidth <= 0) return;
            var face = i.Dir(i.CounterFacing);
            var parts = i.Kind == InteriorKind.Bank || i.Kind == InteriorKind.Tradehall ? 1 : Mathf.Max(1, shops.Count);
            for (int p = 0; p < parts; p++)
            {
                float seg = i.CounterWidth / parts, off = -i.CounterWidth / 2 + seg * (p + 0.5f);
                var local = i.CounterAt + (along ? new Vector2(0, off) : new Vector2(off, 0));
                var mb = new MeshBuilder();
                var top = i.Kind == InteriorKind.Bank ? C("#e8e0d0") : i.Kind == InteriorKind.Tradehall ? C("#c9a45c") : C("#a07a4a");
                mb.Box(new Vector3(0, 0.55f, 0), new Vector3(seg, 1.1f, 0.7f), i.Kind == InteriorKind.Bank ? C("#5a3a26") : Props.Timber, top);
                if (i.Kind == InteriorKind.Tradehall) for (int k = 0; k < 3; k++) mb.Box(new Vector3(-seg / 3 + k * seg / 3, 1.13f, 0), new Vector3(0.5f, 0.05f, 0.35f), C("#e8dcc2"));
                var pos = i.Local(local);
                var go = MeshKit.Spawn(l.Name + " counter", mb.Build("counter" + l.Id + p), root, pos);
                go.transform.rotation = Quaternion.LookRotation(face);
                var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.55f, 0); bc.size = new Vector3(seg, 1.1f, 0.7f);
                Interactable it = null;
                if (i.Kind == InteriorKind.Bank || l.Bank && i.Kind != InteriorKind.Tradehall)
                { it = go.AddComponent<Interactable>(); it.Kind = InteractKind.Bank; it.Label = "Bank teller"; }
                else if (i.Kind == InteriorKind.Tradehall || l.Exchange)
                { it = go.AddComponent<Interactable>(); it.Kind = InteractKind.Exchange; it.Label = "Tradehall clerk"; }
                else if (p < shops.Count)
                { it = go.AddComponent<Interactable>(); it.Kind = InteractKind.Shop; it.Id = shops[p].Id; it.Label = shops[p].Name; }
                if (it != null)
                {
                    it.Location = l.Id; it.Reach = 2.6f;
                    it.Interior = l.Id; it.ApproachPoint = pos + face * 1.1f;
                }
            }
            if (i.Kind == InteriorKind.Bank)
            {
                // the glass between customers and tellers
                var gb = new MeshBuilder();
                gb.Box(new Vector3(0, 1.9f, 0), new Vector3(i.CounterWidth - 0.1f, 1.6f, 0.04f), new Color(1, 1, 1, 1));
                var glass = MeshKit.Spawn("teller glass", gb.Build("tellerglass" + l.Id), root, i.Local(i.CounterAt), MeshKit.GlassPane, false);
                glass.transform.rotation = i.Rot;
            }
            // staff
            int n = 0;
            foreach (var s in i.Staff)
            {
                var look = new RealmBound.Core.Model.Appearance { BodyType = (l.Id.Length + n) % 2, SkinTone = (l.Id.Length + n * 3) % 6, HairStyle = (n * 2 + l.Id.Length) % 7, HairColor = (n + 2) % 9,
                                                                   ShirtColor = i.Kind == InteriorKind.Bank ? 1 : i.Kind == InteriorKind.Tradehall ? 4 : (l.Id.Length + n + 3) % 12, PantsColor = i.Kind == InteriorKind.Bank ? 0 : 1 };
                var rig = CharacterRig.Build(root, look, null);
                rig.transform.position = _L.Ground(i.Local(s).x, i.Local(s).z);
                rig.transform.rotation = Quaternion.LookRotation(face);
                rig.DressFor(i.Kind == InteriorKind.Workshop ? "smith" : i.Kind == InteriorKind.Inn ? "innkeeper" : i.Kind == InteriorKind.Shop ? "shopkeeper" : i.Kind == InteriorKind.Bank ? "banker" : "", n);
                n++;
            }
        }

        /// <summary>Things you use indoors: you walk in through the door to reach them.</summary>
        void MarkIndoor(Interactable it, Vector3 pos, Vector3 face)
        {
            var i = _L.InteriorAt(pos, 0.1f);
            if (i == null) return;
            it.Interior = i.Loc;
            var p = pos + face.normalized * 1.3f;
            if (!i.Contains(p, 0.5f)) p = i.DoorInside;
            it.ApproachPoint = p;
        }
    }

    /// <summary>Lifts a building's roof and upper walls away while the player stands inside it.</summary>
    public class InteriorZone : MonoBehaviour
    {
        public Interior Plan;
        public GameObject Upper;
        static Transform _player;
        static float _nextLook;

        void LateUpdate()
        {
            if (_player == null)
            {
                if (Time.unscaledTime < _nextLook) return;
                _nextLook = Time.unscaledTime + 0.5f;
                var pc = FindObjectOfType<RealmBound.Game.Player.PlayerController>();
                if (pc == null) { if (!Upper.activeSelf) Upper.SetActive(true); return; }
                _player = pc.transform;
            }
            bool inside = Plan.Contains(_player.position, -0.15f);
            if (Upper.activeSelf == inside) Upper.SetActive(!inside);
        }
    }
}
