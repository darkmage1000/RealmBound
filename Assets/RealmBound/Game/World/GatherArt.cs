using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>How the moving part of a gathering spot moves.</summary>
    public enum NodeMotion { None, Leap, Circle, Surface, Orbit }

    /// <summary>The meshes for one gathering spot: as it stands, once used up, any part that moves, and the growth stages of a crop.</summary>
    public sealed class NodeArt
    {
        public readonly MeshBuilder Full = new MeshBuilder(), Empty = new MeshBuilder();
        public MeshBuilder Moving;              // a leaping fish, a circling fin, orbiting motes
        public NodeMotion Motion;
        public Vector3 MovingAt;                // where the moving part turns about, from the spot
        public MeshBuilder Sprout, Young;       // a harvested patch growing back
        public Color? Glow;                     // the standing spot glows (wisps)
        public bool HasEmpty = true;
    }

    /// <summary>
    /// Gathering spots that look like what they give, so you can tell them apart at a glance: the fish at each fishing spot,
    /// each crop in its patch and how far it has grown back, the animal at each den or snare, a different shape for each kind
    /// of wisp, and a different ruin at each dig site with its finds lying in the trench.
    /// </summary>
    public static class GatherArt
    {
        static Color C(string h) => MeshKit.Hex(h);
        static readonly Color Soil = C("#5a3d26"), SoilDark = C("#3e2a1a"), Stalk = C("#4f8f3a"), Timber = C("#7a5a3a"), Stone = C("#8a8a86"), Black = C("#141414");

        static void At(MeshBuilder b, Vector3 pos, Vector3 euler, float scale, System.Action draw)
        {
            var old = b.M; b.M = old * Matrix4x4.TRS(pos, Quaternion.Euler(euler), Vector3.one * scale); draw(); b.M = old;
        }

        static void Flat(MeshBuilder b, Vector3 c, float rx, float rz, Color col, int seg = 14)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2 / seg, a1 = (i + 1) * Mathf.PI * 2 / seg;
                b.Tri(c, c + new Vector3(Mathf.Cos(a1) * rx, 0, Mathf.Sin(a1) * rz), c + new Vector3(Mathf.Cos(a0) * rx, 0, Mathf.Sin(a0) * rz), col);
            }
        }

        static void Fin(MeshBuilder b, Vector3 a, Vector3 p, Vector3 q, Color col) { b.Tri(a, p, q, col); b.Tri(a, q, p, col); }

        // ===================== fishing =====================

        /// <summary>A fish lying along +z, nose forward.</summary>
        public static void Fish(MeshBuilder b, float len, Color body, Color belly, Color fin, bool bill = false, bool eel = false, bool spots = false)
        {
            var dark = Color.Lerp(body, Color.black, 0.35f);
            var at = b.M; b.M = at * Matrix4x4.Scale(Vector3.one * len);   // modelled in Blender (Tools/Blender/nature.py), length 1
            bool made = ModelLib.Append(b, eel ? "Nature/eel" : "Nature/fish", z => z == "body" ? body : z == "belly" ? belly : z == "fin" ? fin : z == "spot" ? (spots ? dark : body) : (Color?)null);
            b.M = at;
            if (made) { if (bill) b.Box(new Vector3(0, len * 0.02f, len * 0.72f), new Vector3(len * 0.025f, len * 0.025f, len * 0.5f), dark); return; }
            if (eel)
            {
                for (int i = 0; i < 6; i++)
                {
                    float z = len * (0.45f - i * 0.17f), x = Mathf.Sin(i * 1.1f) * len * 0.06f, r = len * (0.07f - i * 0.006f);
                    b.Sphere(new Vector3(x, 0, z), new Vector3(r, r, len * 0.11f), 3, 6, body, d => d.y < -0.3f ? belly : body);
                }
                Fin(b, new Vector3(0, len * 0.06f, len * 0.3f), new Vector3(0, len * 0.11f, -len * 0.3f), new Vector3(0, len * 0.05f, -len * 0.5f), fin);
                foreach (var x in new[] { -1f, 1f }) b.Sphere(new Vector3(x * len * 0.05f, len * 0.03f, len * 0.5f), Vector3.one * len * 0.018f, 2, 4, C("#e0e060"));
                return;
            }
            b.Sphere(Vector3.zero, new Vector3(len * 0.13f, len * 0.19f, len * 0.5f), 4, 9, body,
                d => d.y < -0.25f ? belly : spots && Mathf.PerlinNoise(d.x * 9 + 3, d.z * 9 + d.y * 5) > 0.66f ? dark : body);
            Fin(b, new Vector3(0, 0, -len * 0.4f), new Vector3(0, len * 0.24f, -len * 0.68f), new Vector3(0, -len * 0.24f, -len * 0.68f), fin);   // tail
            Fin(b, new Vector3(0, len * 0.16f, len * 0.14f), new Vector3(0, len * 0.33f, -len * 0.06f), new Vector3(0, len * 0.15f, -len * 0.24f), fin);   // back fin
            foreach (var x in new[] { -1f, 1f })
            {
                b.Sphere(new Vector3(x * len * 0.1f, len * 0.05f, len * 0.33f), Vector3.one * len * 0.03f, 2, 4, Black);
                Fin(b, new Vector3(x * len * 0.11f, -len * 0.06f, len * 0.16f), new Vector3(x * len * 0.24f, -len * 0.14f, len * 0.02f), new Vector3(x * len * 0.11f, -len * 0.08f, 0), fin);
            }
            if (bill) b.Box(new Vector3(0, len * 0.02f, len * 0.72f), new Vector3(len * 0.025f, len * 0.025f, len * 0.5f), dark);
        }

        static void FishFor(MeshBuilder b, string product)
        {
            switch (product)
            {
                case "raw_silverfin": Fish(b, 0.42f, C("#c8d4dc"), C("#f0f4f8"), C("#9aa8b4")); break;
                case "raw_sandeel": Fish(b, 0.5f, C("#c8b888"), C("#e8e0c8"), C("#a89868"), eel: true); break;
                case "raw_trout": Fish(b, 0.6f, C("#7a8a50"), C("#e8d8b0"), C("#6a7040"), spots: true); break;
                case "raw_salmon": Fish(b, 0.7f, C("#b8c0c8"), C("#f0a890"), C("#8a8890"), spots: true); break;
                case "raw_swordfish": Fish(b, 1.5f, C("#2a4a6a"), C("#c8d0d8"), C("#1a2a3a"), bill: true); break;
                case "raw_gloomeel": Fish(b, 1.1f, C("#2a2a3a"), C("#4a4a5a"), C("#1a1a2a"), eel: true); break;
                default: Fish(b, 0.6f, C("#5a7a8a"), C("#d0d8e0"), C("#3a5a6a")); break;
            }
        }

        /// <summary>A fishing spot: what's floating there says how you fish it, and the fish you'd catch leaps, circles or surfaces.</summary>
        public static NodeArt FishSpot(string id, string product, int seed)
        {
            var a = new NodeArt { HasEmpty = false, Moving = new MeshBuilder() };
            var b = a.Full;
            switch (id)
            {
                case "net_spot":   // a ring of cork floats and a shoal of little silver fish flashing at the top
                    for (int i = 0; i < 8; i++) { float t = i * Mathf.PI / 4; b.Cylinder(new Vector3(Mathf.Cos(t) * 1.0f, -0.04f, Mathf.Sin(t) * 1.0f), 0.08f, 0.08f, 0.12f, 6, C("#c8a060")); }
                    for (int i = 0; i < 8; i++) { float t = i * Mathf.PI / 4, u = t + Mathf.PI / 4; b.Box(new Vector3((Mathf.Cos(t) + Mathf.Cos(u)) * 0.5f, 0.02f, (Mathf.Sin(t) + Mathf.Sin(u)) * 0.5f), new Vector3(0.02f, 0.02f, 0.78f), C("#d8c8a0")); }
                    for (int i = 0; i < 6; i++) { float t = i * 1.05f + 0.4f; At(b, new Vector3(Mathf.Cos(t) * 0.45f, 0.01f, Mathf.Sin(t) * 0.45f), new Vector3(0, t * Mathf.Rad2Deg, 0), 0.7f, () => Fish(b, 0.4f, C("#c8d4dc"), C("#f0f4f8"), C("#9aa8b4"))); }
                    FishFor(a.Moving, product); a.Motion = NodeMotion.Leap;
                    break;
                case "fly_spot":   // midges dancing over the water, and a trout or salmon leaping for them
                    for (int i = 0; i < 9; i++) b.Sphere(new Vector3(Mathf.Cos(i * 2.4f) * 0.6f, 0.7f + (i % 3) * 0.25f, Mathf.Sin(i * 2.4f) * 0.6f), Vector3.one * 0.03f, 2, 4, C("#2a2a2a"));
                    b.Box(new Vector3(-1.2f, 0.25f, 0.3f), new Vector3(0.18f, 0.5f, 0.18f), C("#6a6a66"));   // a stone breaking the stream
                    FishFor(a.Moving, product); a.Motion = NodeMotion.Leap;
                    break;
                case "cage_spot":   // a striped buoy marks the pot; a lobster's claw pokes over the top of it
                    b.Sphere(new Vector3(0, 0.12f, 0), new Vector3(0.26f, 0.22f, 0.26f), 4, 8, C("#d03a2a"), d => Mathf.Abs(d.y) < 0.3f ? C("#f0f0f0") : C("#d03a2a"));
                    b.Box(new Vector3(0, 0.6f, 0), new Vector3(0.04f, 0.8f, 0.04f), Timber);
                    b.Box(new Vector3(0.13f, 0.88f, 0), new Vector3(0.24f, 0.16f, 0.01f), C("#e8c040"));
                    b.Cylinder(new Vector3(0.8f, -0.25f, 0.4f), 0.5f, 0.42f, 0.33f, 8, C("#8a6a40"), false);   // the pot under the water
                    for (int i = 0; i < 4; i++) b.Box(new Vector3(0.8f, 0.09f, 0.4f), new Vector3(i % 2 == 0 ? 0.86f : 0.04f, 0.03f, i % 2 == 0 ? 0.04f : 0.86f), C("#6a4a2a"));
                    At(b, new Vector3(0.9f, 0.12f, 0.5f), new Vector3(-30, 40, 0), 1f, () =>
                    {
                        b.Box(new Vector3(0, 0.1f, 0), new Vector3(0.06f, 0.22f, 0.06f), C("#a8282a"));
                        b.Sphere(new Vector3(0, 0.26f, 0), new Vector3(0.08f, 0.12f, 0.05f), 3, 6, C("#c8302a"));
                        b.Box(new Vector3(0.05f, 0.36f, 0), new Vector3(0.03f, 0.1f, 0.04f), C("#c8302a"));
                    });
                    b.Box(new Vector3(0.4f, -0.04f, 0.2f), new Vector3(0.02f, 0.3f, 0.02f), C("#d8c8a0"));
                    break;
                case "harpoon_spot":   // a swordfish's tall fin cutting circles through the swell
                    a.Moving.Sphere(new Vector3(0, -0.05f, 0), new Vector3(0.22f, 0.14f, 0.9f), 4, 8, C("#2a4a6a"));
                    Fin(a.Moving, new Vector3(0, 0, 0.35f), new Vector3(0, 1.0f, -0.15f), new Vector3(0, 0, -0.45f), C("#1f3a54"));
                    Fin(a.Moving, new Vector3(0, 0, -0.9f), new Vector3(0, 0.4f, -1.15f), new Vector3(0, 0, -1.05f), C("#1f3a54"));
                    a.Moving.Box(new Vector3(0, 0.03f, 1.0f), new Vector3(0.03f, 0.03f, 0.7f), C("#1a2a3a"));
                    a.Motion = NodeMotion.Circle; a.MovingAt = Vector3.zero;
                    break;
                case "brineback_spot":   // a broad barnacled back that rises and sinks
                    a.Moving.Sphere(Vector3.zero, new Vector3(0.7f, 0.35f, 1.4f), 5, 10, C("#3a5a4a"), d => Mathf.PerlinNoise(d.x * 7 + 1, d.z * 7) > 0.65f ? C("#c8c0a8") : C("#3a5a4a"));
                    Fin(a.Moving, new Vector3(0, 0.3f, -0.2f), new Vector3(0, 0.62f, -0.55f), new Vector3(0, 0.28f, -0.7f), C("#2a4a3a"));
                    a.Motion = NodeMotion.Surface;
                    break;
                case "deepwater_spot":   // a dark swirl, a ray's wing tips circling and an eel leaping
                    for (int i = 0; i < 3; i++)
                        for (int k = 0; k < 10; k++)
                        {
                            float t = k * 0.55f + i * 2.1f, r = 0.4f + k * 0.08f;
                            b.Box(new Vector3(Mathf.Cos(t) * r, 0.04f, Mathf.Sin(t) * r), new Vector3(0.12f, 0.02f, 0.04f), C("#cfe0f0"));
                        }
                    FishFor(a.Moving, product == "raw_stormray" ? "raw_gloomeel" : product); a.Motion = NodeMotion.Leap;
                    Fin(b, new Vector3(-1.4f, 0, 0.2f), new Vector3(-1.55f, 0.35f, 0), new Vector3(-1.4f, 0, -0.2f), C("#2a3a5a"));
                    Fin(b, new Vector3(1.4f, 0, -0.2f), new Vector3(1.55f, 0.35f, 0), new Vector3(1.4f, 0, 0.2f), C("#2a3a5a"));
                    break;
                default:
                    FishFor(a.Moving, product); a.Motion = NodeMotion.Leap;
                    break;
            }
            return a;
        }

        // ===================== farming =====================

        /// <summary>A crop patch at every stage: bare, sprouting, growing and ready to pick, each crop with its own plants.</summary>
        public static NodeArt Patch(string product, int seed)
        {
            var a = new NodeArt { Sprout = new MeshBuilder(), Young = new MeshBuilder() };
            Crop(a.Empty, product, 0, seed); Crop(a.Sprout, product, 1, seed); Crop(a.Young, product, 2, seed); Crop(a.Full, product, 3, seed);
            return a;
        }

        public static void Crop(MeshBuilder b, string product, int stage, int seed)
        {
            var r = new System.Random(seed);
            bool frost = product == "frostcap", marsh = product == "marshwort", ember = product == "emberroot";
            var top = frost ? C("#b8c8d0") : marsh ? C("#3a3022") : ember ? C("#4a2a1a") : Soil;
            if (CropModel(b, product, stage, top, r, marsh)) return;
            b.Box(new Vector3(0, 0.08f, 0), new Vector3(2.4f, 0.16f, 2.4f), SoilDark, top);
            foreach (var x in new[] { -1.25f, 1.25f }) b.Box(new Vector3(x, 0.15f, 0), new Vector3(0.12f, 0.3f, 2.6f), Timber);
            foreach (var x in new[] { -0.75f, 0f, 0.75f }) b.Box(new Vector3(x, 0.19f, 0), new Vector3(0.42f, 0.06f, 2.2f), SoilDark * 1.1f, top * 1.12f);   // rows
            if (marsh) b.Box(new Vector3(0, 0.23f, 0), new Vector3(2.3f, 0.02f, 2.3f), C("#3a5a5a"));   // standing water
            if (stage == 0) return;
            float g = stage == 1 ? 0.2f : stage == 2 ? 0.6f : 1f; bool ripe = stage == 3;
            for (int i = 0; i < 9; i++)
            {
                var p = new Vector3(-0.75f + (i % 3) * 0.75f, 0.22f, -0.75f + (i / 3) * 0.75f) + new Vector3((float)(r.NextDouble() - 0.5) * 0.12f, 0, (float)(r.NextDouble() - 0.5) * 0.12f);
                float yaw = (float)r.NextDouble() * 360;
                if (stage == 1)
                {
                    var leaf = Color.Lerp(Stalk, C("#9ad050"), 0.3f);
                    At(b, p, new Vector3(0, yaw, 0), 1f, () =>
                    {
                        b.Box(new Vector3(0, 0.05f, 0), new Vector3(0.02f, 0.1f, 0.02f), leaf);
                        foreach (var s in new[] { -1f, 1f }) b.Sphere(new Vector3(s * 0.05f, 0.1f, 0), new Vector3(0.05f, 0.015f, 0.03f), 2, 5, leaf);
                    });
                    continue;
                }
                At(b, p, new Vector3(0, yaw, 0), 1.55f, () => Plant(b, product, g, ripe, r));
            }
        }

        static readonly System.Collections.Generic.HashSet<string> Modelled = new System.Collections.Generic.HashSet<string>
            { "potato", "wheat", "flax", "brightleaf", "marshwort", "emberroot", "frostcap", "starbloom", "voidmoss" };

        /// <summary>The bed and its plants modelled in Blender (Tools/Blender/farm.py): seedlings, then the young plant,
        /// then the crop ready to pick, each plant its own turn, size and shade.</summary>
        static bool CropModel(MeshBuilder b, string product, int stage, Color soil, System.Random r, bool marsh)
        {
            if (!Modelled.Contains(product) || !Props.Farm(b, "bed", Vector3.zero, 0, 1f, z => z == "soil" ? soil : (Color?)null)) return false;
            if (marsh) b.Box(new Vector3(0, 0.23f, 0), new Vector3(2.3f, 0.02f, 2.3f), C("#3a5a5a"));   // standing water
            if (stage == 0) return true;
            string part = stage == 1 ? "sprout" : product + (stage == 3 ? "_ripe" : "_young");
            for (int i = 0; i < 9; i++)
            {
                var p = new Vector3(-0.75f + (i % 3) * 0.75f, 0.21f, -0.75f + (i / 3) * 0.75f) + new Vector3((float)(r.NextDouble() - 0.5) * 0.12f, 0, (float)(r.NextDouble() - 0.5) * 0.12f);
                float yaw = (float)r.NextDouble() * 360, size = 0.88f + (float)r.NextDouble() * 0.24f, shade = 0.9f + (float)r.NextDouble() * 0.18f;
                Props.Farm(b, part, p, yaw, size, null, (pos, c) => c * shade);
            }
            return true;
        }

        static void Plant(MeshBuilder b, string product, float g, bool ripe, System.Random r)
        {
            switch (product)
            {
                case "potato":   // a low leafy bush, white flowers when ready and potatoes showing in the soil
                    for (int k = 0; k < 5; k++) { float t = k * 1.26f; b.Sphere(new Vector3(Mathf.Cos(t) * 0.12f, 0.12f, Mathf.Sin(t) * 0.12f) * g, new Vector3(0.14f, 0.08f, 0.14f) * g, 3, 6, MeshKit.Vary(C("#3f7a2e"), r)); }
                    b.Sphere(new Vector3(0, 0.2f * g, 0), new Vector3(0.12f, 0.1f, 0.12f) * g, 3, 6, C("#4a8a36"));
                    if (ripe)
                    {
                        for (int k = 0; k < 3; k++) b.Sphere(new Vector3(Mathf.Cos(k * 2.1f) * 0.08f, 0.3f, Mathf.Sin(k * 2.1f) * 0.08f), Vector3.one * 0.035f, 2, 5, C("#f4f0ff"));
                        foreach (var s in new[] { -1f, 1f }) b.Sphere(new Vector3(s * 0.2f, 0.01f, 0.1f * s), new Vector3(0.08f, 0.06f, 0.07f), 3, 5, C("#c8a060"));
                    }
                    break;
                case "wheat":   // a tuft of tall stalks, gold with heavy heads when ready
                    for (int k = 0; k < 7; k++)
                    {
                        float t = k * 0.9f, rr = 0.05f + (k % 3) * 0.05f, h = (0.85f + (float)r.NextDouble() * 0.2f) * g;
                        var col = ripe ? C("#d8b850") : C("#7aa040");
                        var at = new Vector3(Mathf.Cos(t) * rr, 0, Mathf.Sin(t) * rr);
                        b.Box(at + new Vector3(0, h / 2, 0), new Vector3(0.025f, h, 0.025f), col);
                        if (ripe) At(b, at + new Vector3(0, h, 0), new Vector3(12, t * 60, 0), 1f, () => b.Box(new Vector3(0, 0.09f, 0), new Vector3(0.06f, 0.18f, 0.06f), C("#e8c860")));
                    }
                    break;
                case "flax":   // slender stems with small blue flowers
                    for (int k = 0; k < 5; k++)
                    {
                        float t = k * 1.26f, h = 0.75f * g;
                        var at = new Vector3(Mathf.Cos(t) * 0.08f, 0, Mathf.Sin(t) * 0.08f);
                        b.Box(at + new Vector3(0, h / 2, 0), new Vector3(0.018f, h, 0.018f), C("#5a9a46"));
                        if (ripe) for (int q = 0; q < 5; q++) { float u = q * 1.26f; b.Sphere(at + new Vector3(Mathf.Cos(u) * 0.04f, h, Mathf.Sin(u) * 0.04f), new Vector3(0.035f, 0.012f, 0.035f), 2, 5, C("#6a8ae0")); }
                    }
                    break;
                case "brightleaf":   // a rosette of broad shiny leaves
                    for (int k = 0; k < 6; k++)
                        At(b, Vector3.zero, new Vector3(0, k * 60, 0), g, () => At(b, new Vector3(0, 0.08f, 0.17f), new Vector3(-28, 0, 0), 1f,
                            () => b.Sphere(Vector3.zero, new Vector3(0.09f, 0.02f, 0.2f), 3, 6, ripe ? C("#a8e050") : C("#6a9a40"))));
                    if (ripe) b.Sphere(new Vector3(0, 0.12f, 0), new Vector3(0.07f, 0.06f, 0.07f), 3, 5, C("#d8f070"));
                    break;
                case "marshwort":   // reeds in wet ground, brown cattail heads when ready
                    for (int k = 0; k < 4; k++)
                    {
                        float t = k * 1.57f + 0.3f, h = 1.1f * g;
                        var at = new Vector3(Mathf.Cos(t) * 0.09f, 0, Mathf.Sin(t) * 0.09f);
                        b.Box(at + new Vector3(0, h / 2, 0), new Vector3(0.03f, h, 0.05f), C("#3a7a5a"));
                        if (ripe) b.Cylinder(at + new Vector3(0, h * 0.7f, 0), 0.04f, 0.04f, 0.2f, 6, C("#6a4a2a"));
                    }
                    break;
                case "emberroot":   // red feathery tops over a glowing orange root
                    for (int k = 0; k < 4; k++) At(b, new Vector3(0, 0.05f, 0), new Vector3(20, k * 90 + 20, 0), g, () => b.Box(new Vector3(0, 0.2f, 0), new Vector3(0.05f, 0.4f, 0.01f), C("#8a3a2a")));
                    if (ripe) { b.Cylinder(new Vector3(0, -0.02f, 0), 0.08f, 0.1f, 0.12f, 7, C("#f06a2a"), true, C("#ffb040")); }
                    break;
                case "frostcap":   // pale stems under icy blue caps with white flecks
                    for (int k = 0; k < 3; k++)
                    {
                        float t = k * 2.1f; var at = new Vector3(Mathf.Cos(t) * 0.1f, 0, Mathf.Sin(t) * 0.1f); float h = (0.22f + k * 0.06f) * g;
                        b.Cylinder(at, 0.03f * g + 0.01f, 0.025f * g + 0.01f, h, 6, C("#e8eef0"));
                        b.Sphere(at + new Vector3(0, h, 0), new Vector3(0.14f, 0.07f, 0.14f) * g, 3, 8, ripe ? C("#a8e0f0") : C("#c8dce0"),
                            d => ripe && d.y > 0.5f && Mathf.PerlinNoise(d.x * 8 + k, d.z * 8) > 0.62f ? Color.white : (ripe ? C("#a8e0f0") : C("#c8dce0")));
                    }
                    break;
                case "starbloom":   // a star of pale petals round a gold heart, a closed bud before then
                    b.Box(new Vector3(0, 0.25f * g, 0), new Vector3(0.025f, 0.5f * g, 0.025f), Stalk);
                    if (ripe)
                    {
                        for (int k = 0; k < 5; k++) At(b, new Vector3(0, 0.5f, 0), new Vector3(0, k * 72, 0), 1f, () => b.Sphere(new Vector3(0, 0, 0.1f), new Vector3(0.05f, 0.015f, 0.1f), 2, 6, C("#f8e8a8")));
                        b.Sphere(new Vector3(0, 0.51f, 0), Vector3.one * 0.045f, 3, 5, C("#f0b040"));
                    }
                    else b.Sphere(new Vector3(0, 0.5f * g, 0), new Vector3(0.05f, 0.08f, 0.05f), 3, 5, C("#c8c870"));
                    break;
                case "voidmoss":   // humps of purple moss, tipped with light when ready
                    for (int k = 0; k < 3; k++)
                    {
                        float t = k * 2.1f; var at = new Vector3(Mathf.Cos(t) * 0.1f, 0.06f, Mathf.Sin(t) * 0.1f);
                        b.Sphere(at, new Vector3(0.15f, 0.1f, 0.15f) * g, 3, 7, ripe ? C("#7a5aa8") : C("#5a5a70"), null, 0.2f, k);
                        if (ripe) b.Sphere(at + new Vector3(0, 0.1f, 0), Vector3.one * 0.03f, 2, 4, C("#d8b8ff"));
                    }
                    break;
                default:
                    b.Box(new Vector3(0, 0.25f * g, 0), new Vector3(0.08f, 0.5f * g, 0.08f), Stalk);
                    b.Sphere(new Vector3(0, 0.55f * g, 0), new Vector3(0.28f, 0.22f, 0.28f) * g, 3, 6, C("#c8a060"));
                    break;
            }
        }

        // ===================== hunter =====================

        static void Ear(MeshBuilder b, Vector3 at, float h, Color col, float tilt, bool tuft = false)
        {
            At(b, at, new Vector3(tilt, 0, 0), 1f, () =>
            {
                Fin(b, new Vector3(-h * 0.35f, 0, 0), new Vector3(h * 0.35f, 0, 0), new Vector3(0, h, 0), col);
                if (tuft) b.Box(new Vector3(0, h + 0.03f, 0), new Vector3(0.012f, 0.07f, 0.012f), Black);
            });
        }

        /// <summary>A four-legged animal standing along +z: fox, lynx.</summary>
        static void Beast(MeshBuilder b, float s, Color body, Color belly, Color legs, float tail, Color tailTip, bool tufts, bool spotted)
        {
            var spot = Color.Lerp(body, Color.black, 0.45f);
            System.Func<Vector3, Color> skin = d => d.y < -0.3f ? belly : spotted && Mathf.PerlinNoise(d.x * 9 + 2, d.z * 9 + d.y * 6) > 0.56f ? spot : body;
            b.Sphere(new Vector3(0, 0.33f, 0) * s, new Vector3(0.17f, 0.15f, 0.34f) * s, 4, 8, body, skin);
            foreach (var x in new[] { -0.09f, 0.09f }) foreach (var z in new[] { -0.22f, 0.22f }) b.Box(new Vector3(x, 0.12f, z) * s, new Vector3(0.07f, 0.24f, 0.07f) * s, legs);
            b.Sphere(new Vector3(0, 0.47f, 0.36f) * s, new Vector3(0.13f, 0.12f, 0.13f) * s, 4, 7, body, d => d.y < -0.2f || d.z > 0.7f ? belly : body);
            b.Box(new Vector3(0, 0.43f, 0.5f) * s, new Vector3(0.07f, 0.06f, 0.12f) * s, belly);
            b.Sphere(new Vector3(0, 0.44f, 0.56f) * s, Vector3.one * 0.022f * s, 2, 4, Black);
            foreach (var x in new[] { -1f, 1f })
            {
                b.Sphere(new Vector3(x * 0.06f, 0.51f, 0.47f) * s, Vector3.one * 0.018f * s, 2, 4, Black);
                Ear(b, new Vector3(x * 0.07f, 0.56f, 0.34f) * s, 0.11f * s, body, -10, tufts);
            }
            At(b, new Vector3(0, 0.37f, -0.32f) * s, new Vector3(tail > 0.3f ? -22 : 15, 0, 0), s, () =>
            {
                b.Sphere(new Vector3(0, 0, -tail * 0.5f), new Vector3(0.06f, 0.06f, tail * 0.5f), 3, 6, body);
                b.Sphere(new Vector3(0, 0, -tail * 0.95f), new Vector3(0.05f, 0.05f, 0.07f), 3, 5, tailTip);
            });
        }

        static void Rabbit(MeshBuilder b)
        {
            var fur = C("#9a8a78");
            b.Sphere(new Vector3(0, 0.15f, 0), new Vector3(0.15f, 0.14f, 0.2f), 4, 7, fur);
            b.Sphere(new Vector3(0, 0.27f, 0.15f), new Vector3(0.09f, 0.09f, 0.1f), 3, 6, fur);
            foreach (var x in new[] { -1f, 1f })
            {
                At(b, new Vector3(x * 0.04f, 0.34f, 0.12f), new Vector3(-25, 0, x * 8), 1f, () => b.Box(new Vector3(0, 0.1f, 0), new Vector3(0.035f, 0.2f, 0.06f), fur, C("#e0b8b0")));
                b.Sphere(new Vector3(x * 0.06f, 0.29f, 0.21f), Vector3.one * 0.015f, 2, 4, Black);
            }
            b.Sphere(new Vector3(0, 0.16f, -0.2f), Vector3.one * 0.06f, 3, 5, C("#f4f0ea"));
        }

        static void Bird(MeshBuilder b)
        {
            b.Sphere(new Vector3(0, 0.1f, 0), new Vector3(0.07f, 0.07f, 0.1f), 3, 6, C("#8a5a3a"), d => d.z > 0.3f && d.y < 0.2f ? C("#d0602a") : C("#8a5a3a"));
            b.Sphere(new Vector3(0, 0.18f, 0.08f), Vector3.one * 0.05f, 3, 5, C("#6a4a2a"));
            At(b, new Vector3(0, 0.18f, 0.13f), new Vector3(90, 0, 0), 1f, () => b.Cone(Vector3.zero, 0.015f, 0.05f, 4, C("#e0b040")));
            b.Box(new Vector3(0, 0.12f, -0.12f), new Vector3(0.05f, 0.015f, 0.1f), C("#5a3a2a"));
            foreach (var x in new[] { -1f, 1f }) b.Box(new Vector3(x * 0.02f, 0.02f, 0), new Vector3(0.01f, 0.05f, 0.01f), C("#c09060"));
        }

        static void Salamander(MeshBuilder b)
        {
            var red = C("#d04a2a");
            System.Func<Vector3, Color> skin = d => Mathf.PerlinNoise(d.x * 5 + 7, d.z * 5) > 0.62f ? C("#f0c030") : red;
            for (int i = 0; i < 5; i++) { float r = 0.08f - i * 0.012f; b.Sphere(new Vector3(Mathf.Sin(i * 0.9f) * 0.04f, 0.07f, 0.24f - i * 0.13f), new Vector3(r, r * 0.8f, 0.09f), 3, 6, red, skin); }
            b.Sphere(new Vector3(0, 0.08f, 0.36f), new Vector3(0.07f, 0.05f, 0.08f), 3, 6, red);
            foreach (var x in new[] { -1f, 1f })
            {
                b.Sphere(new Vector3(x * 0.05f, 0.11f, 0.39f), Vector3.one * 0.015f, 2, 4, Black);
                foreach (var z in new[] { 0.2f, -0.05f }) b.Box(new Vector3(x * 0.11f, 0.03f, z), new Vector3(0.1f, 0.025f, 0.03f), red);
            }
        }

        /// <summary>A snare, burrow or den, with its animal there until it's caught.</summary>
        public static NodeArt Hunt(string id, int seed)
        {
            var a = new NodeArt();
            for (int k = 0; k < 2; k++)
            {
                var b = k == 0 ? a.Full : a.Empty; bool there = k == 0;
                if (HuntModel(b, id, there)) continue;
                switch (id)
                {
                    case "bird_snare_spot":   // a bent sapling holding a noose over a stone scattered with seed
                        b.Box(new Vector3(-0.5f, 0.05f, 0), new Vector3(0.08f, 0.1f, 0.08f), Timber);
                        if (there)
                        {
                            for (int i = 0; i < 5; i++)
                            {
                                float t0 = i / 5f * 2.2f, t1 = (i + 1) / 5f * 2.2f;
                                var p0 = new Vector3(-0.5f + Mathf.Sin(t0 * 0.5f) * 0.6f, Mathf.Sin(t0) * 0.9f, 0);
                                var p1 = new Vector3(-0.5f + Mathf.Sin(t1 * 0.5f) * 0.6f, Mathf.Sin(t1) * 0.9f, 0);
                                At(b, (p0 + p1) / 2, new Vector3(0, 0, Mathf.Atan2(p1.x - p0.x, p1.y - p0.y) * -Mathf.Rad2Deg), 1f, () => b.Box(Vector3.zero, new Vector3(0.04f, (p1 - p0).magnitude + 0.02f, 0.04f), C("#6a5a3a")));
                            }
                            b.Box(new Vector3(0.25f, 0.38f, 0), new Vector3(0.01f, 0.36f, 0.01f), C("#d8c8a0"));
                            b.Cylinder(new Vector3(0.25f, 0.18f, 0), 0.1f, 0.1f, 0.015f, 10, C("#d8c8a0"), false);
                            At(b, new Vector3(0.45f, 0.1f, 0.15f), new Vector3(0, -110, 0), 2.2f, () => Bird(b));
                        }
                        else
                        {
                            b.Box(new Vector3(-0.5f, 0.6f, 0), new Vector3(0.04f, 1.2f, 0.04f), C("#6a5a3a"));
                            b.Box(new Vector3(-0.48f, 1.0f, 0), new Vector3(0.01f, 0.36f, 0.01f), C("#d8c8a0"));
                            for (int i = 0; i < 3; i++) b.Box(new Vector3(0.1f + i * 0.12f, 0.12f, 0.1f * i), new Vector3(0.02f, 0.005f, 0.09f), C("#a07a50"));   // feathers
                        }
                        b.Sphere(new Vector3(0.25f, 0.04f, 0), new Vector3(0.3f, 0.08f, 0.25f), 3, 7, Stone);
                        for (int i = 0; i < 6; i++) b.Sphere(new Vector3(0.25f + Mathf.Cos(i) * 0.12f, 0.11f, Mathf.Sin(i) * 0.1f), Vector3.one * 0.02f, 2, 3, C("#d8b860"));
                        break;
                    case "rabbit_burrow":   // a grassy mound with two holes and a rabbit sitting up beside it
                        b.Sphere(new Vector3(0, 0, 0), new Vector3(1.0f, 0.38f, 0.8f), 4, 9, C("#5a8a3a"), d => d.y < 0.35f ? C("#7a5a3a") : C("#5a8a3a"));
                        foreach (var t in new[] { 0.4f, 1.9f }) b.Sphere(new Vector3(Mathf.Cos(t) * 0.75f, 0.12f, Mathf.Sin(t) * 0.6f), new Vector3(0.18f, 0.14f, 0.18f), 3, 6, Black);
                        if (there) At(b, new Vector3(0.7f, 0, 0.75f), new Vector3(0, 40, 0), 1.7f, () => Rabbit(b));
                        else b.Box(new Vector3(0.6f, 0.15f, 0.7f), new Vector3(0.4f, 0.3f, 0.5f), C("#8a6a40"));   // a sprung box trap
                        break;
                    case "fox_den":   // a hole dug under roots in an earth bank, the fox in front
                        b.Sphere(new Vector3(0, 0, -0.4f), new Vector3(1.4f, 0.8f, 1.0f), 4, 9, C("#6a4a2e"), d => d.y > 0.55f ? C("#5a7a36") : C("#6a4a2e"), 0.12f, seed);
                        b.Sphere(new Vector3(0, 0.22f, 0.45f), new Vector3(0.36f, 0.3f, 0.16f), 3, 7, Black);
                        for (int i = 0; i < 4; i++) At(b, new Vector3(-0.5f + i * 0.33f, 0.55f, 0.4f), new Vector3(0, 0, 30 - i * 20), 1f, () => b.Box(Vector3.zero, new Vector3(0.05f, 0.5f, 0.05f), C("#4a3020")));
                        if (there) At(b, new Vector3(0.4f, 0, 1.0f), new Vector3(0, 70, 0), 1.3f, () => Beast(b, 1f, C("#d0702a"), C("#f0e8dc"), C("#2a1a10"), 0.45f, C("#f4f0ea"), false, false));
                        else for (int i = 0; i < 3; i++) b.Box(new Vector3(0.3f + i * 0.2f, 0.03f, 0.9f + (i % 2) * 0.1f), new Vector3(0.03f, 0.03f, 0.18f), C("#e8e0c8"));   // gnawed bones
                        break;
                    case "lynx_den":   // a snow-dusted rock shelter, the lynx crouched on top
                        foreach (var p in new[] { new Vector3(-0.6f, 0, -0.2f), new Vector3(0.5f, 0, -0.3f), new Vector3(0, 0.3f, -0.5f) })
                            b.Sphere(p, new Vector3(0.75f, 0.7f, 0.65f), 4, 8, Stone, d => d.y > 0.45f ? C("#f0f4f8") : Stone, 0.15f, seed + (int)(p.x * 10));
                        b.Sphere(new Vector3(0, 0.25f, 0.2f), new Vector3(0.3f, 0.28f, 0.1f), 3, 6, Black);
                        if (there) At(b, new Vector3(0, 0.82f, -0.35f), new Vector3(0, 160, 0), 1.5f, () => Beast(b, 1f, C("#b08a5a"), C("#efe4d0"), C("#8a6a48"), 0.18f, Black, true, true));
                        else for (int i = 0; i < 5; i++) Flat(b, new Vector3(0.2f + i * 0.22f, 0.02f, 0.6f + (i % 2) * 0.14f), 0.06f, 0.07f, C("#6a7078"), 7);   // tracks
                        break;
                    case "salamander_pool":   // a hot orange pool ringed with black rock, a salamander basking on the edge
                        for (int i = 0; i < 9; i++) { float t = i * 0.7f; b.Sphere(new Vector3(Mathf.Cos(t) * 0.95f, 0.05f, Mathf.Sin(t) * 0.8f), new Vector3(0.3f, 0.22f, 0.26f), 3, 6, C("#2a2420"), null, 0.15f, seed + i); }
                        Flat(b, new Vector3(0, 0.06f, 0), 0.85f, 0.7f, there ? C("#ff7a2a") : C("#a04a20"));
                        Flat(b, new Vector3(0, 0.07f, 0), 0.45f, 0.35f, there ? C("#ffd060") : C("#c06a30"));
                        if (there) At(b, new Vector3(0.95f, 0.22f, 0.2f), new Vector3(0, -60, 0), 1.6f, () => Salamander(b));
                        break;
                    default:
                        b.Box(new Vector3(0, 0.2f, 0), new Vector3(0.7f, 0.4f, 0.5f), C("#8a6a40"));
                        break;
                }
            }
            return a;
        }

        static void Feathers(MeshBuilder b) { for (int i = 0; i < 3; i++) b.Box(new Vector3(0.1f + i * 0.12f, 0.12f, 0.1f * i), new Vector3(0.02f, 0.005f, 0.09f), C("#a07a50")); }

        /// <summary>A trap modelled in Blender (Tools/Blender/farm.py): the snare, burrow, den or pool, with its animal
        /// there until it's caught and what's left once it has been.</summary>
        static bool HuntModel(MeshBuilder b, string id, bool there)
        {
            switch (id)
            {
                case "bird_snare_spot":
                    if (!Props.Farm(b, there ? "snare_bent" : "snare_up", Vector3.zero, 0)) return false;
                    if (there) Props.Farm(b, "songbird", new Vector3(0.5f, 0, 0.22f), -110); else Feathers(b);
                    return true;
                case "grouse_run":
                    if (!Props.Farm(b, "grouse_run", Vector3.zero, 0)) return false;
                    if (there) Props.Farm(b, "grouse", new Vector3(0.15f, 0, 0.02f), 75, 1.35f); else Feathers(b);
                    return true;
                case "rabbit_burrow":
                    if (!Props.Farm(b, "burrow", Vector3.zero, 0)) return false;
                    if (there) Props.Farm(b, "rabbit", new Vector3(0.72f, 0, 0.82f), 40); else Props.Farm(b, "box_trap", new Vector3(0.65f, 0, 0.75f), 35);
                    return true;
                case "fox_den":
                    if (!Props.Farm(b, "den", Vector3.zero, 0)) return false;
                    if (there) Props.Farm(b, "fox", new Vector3(0.45f, 0, 1.05f), 70);
                    else for (int i = 0; i < 3; i++) b.Box(new Vector3(0.3f + i * 0.2f, 0.03f, 1.0f + (i % 2) * 0.1f), new Vector3(0.03f, 0.03f, 0.18f), C("#e8e0c8"));   // gnawed bones
                    return true;
                case "lynx_den":
                    if (!Props.Farm(b, "rock_shelter", Vector3.zero, 0)) return false;
                    if (there) Props.Farm(b, "lynx", new Vector3(0, 0.98f, -0.45f), 160);
                    else for (int i = 0; i < 5; i++) Flat(b, new Vector3(0.2f + i * 0.22f, 0.02f, 0.6f + (i % 2) * 0.14f), 0.06f, 0.07f, C("#6a7078"), 7);   // tracks
                    return true;
                case "salamander_pool":
                    if (!Props.Farm(b, "lava_ring", Vector3.zero, 0)) return false;
                    Flat(b, new Vector3(0, 0.06f, 0), 0.85f, 0.7f, there ? C("#ff7a2a") : C("#a04a20"));
                    Flat(b, new Vector3(0, 0.07f, 0), 0.45f, 0.35f, there ? C("#ffd060") : C("#c06a30"));
                    if (there) Props.Farm(b, "salamander", new Vector3(0.95f, 0.24f, 0.2f), -60);
                    return true;
            }
            return false;
        }

        // ===================== divination =====================

        /// <summary>A wisp of memory: each kind has its own shape, glows, bobs and has motes circling it; a drained one is a dim husk.</summary>
        public static NodeArt Wisp(string id, Color col, int seed)
        {
            var a = new NodeArt { Moving = new MeshBuilder(), Motion = NodeMotion.Orbit, MovingAt = new Vector3(0, 1.4f, 0), Glow = col * 0.55f };
            var b = a.Full; var core = Color.Lerp(col, Color.white, 0.45f); var c = new Vector3(0, 1.4f, 0);
            bool modelled = Props.Site(b, id, Vector3.zero, 0, 1f, z => z == "core" ? core : z == "wisp" ? col : (Color?)null);
            if (!modelled)
            switch (id)
            {
                case "pale_wisp":   // a soft round puff
                    b.Sphere(c, Vector3.one * 0.38f, 5, 8, core);
                    b.Sphere(c + new Vector3(0.18f, 0.15f, 0), Vector3.one * 0.24f, 4, 7, col);
                    b.Sphere(c + new Vector3(-0.16f, -0.12f, 0.08f), Vector3.one * 0.22f, 4, 7, col);
                    break;
                case "flickering_wisp":   // a flame-like teardrop with tongues licking off it
                    b.Sphere(c, new Vector3(0.3f, 0.36f, 0.3f), 5, 8, core);
                    b.Cone(c + new Vector3(0, 0.2f, 0), 0.26f, 0.75f, 8, col);
                    for (int i = 0; i < 5; i++) At(b, c, new Vector3(35 + i * 9, i * 72, 0), 1f, () => b.Cone(new Vector3(0, 0.2f, 0), 0.07f, 0.35f, 5, col));
                    break;
                case "glowing_wisp":   // a bright orb inside a ring, like a little planet
                    b.Sphere(c, Vector3.one * 0.34f, 5, 9, core);
                    At(b, c, new Vector3(18, 0, 12), 1f, () => b.Cylinder(new Vector3(0, -0.02f, 0), 0.62f, 0.62f, 0.04f, 18, col, true, col));
                    At(b, c, new Vector3(18, 0, 12), 1f, () => b.Cylinder(new Vector3(0, -0.03f, 0), 0.46f, 0.46f, 0.06f, 18, col * 0.4f, true, col * 0.4f));
                    break;
                case "radiant_wisp":   // a little sun with rays all round
                    b.Sphere(c, Vector3.one * 0.36f, 5, 9, core);
                    for (int i = 0; i < 10; i++) At(b, c, new Vector3(90, i * 36, 0), 1f, () => b.Cone(new Vector3(0, 0.3f, 0), 0.08f, 0.45f, 4, col));
                    for (int i = 0; i < 4; i++) At(b, c, new Vector3(i % 2 == 0 ? 40 : -40, i * 90 + 45, 0), 1f, () => b.Cone(new Vector3(0, 0.3f, 0), 0.06f, 0.3f, 4, col));
                    break;
                case "starlit_wisp":   // a four-pointed star with a smaller one crossed through it
                    b.Sphere(c, Vector3.one * 0.2f, 4, 7, core);
                    foreach (var e in new[] { new Vector3(0, 0, 0), new Vector3(180, 0, 0), new Vector3(90, 0, 0), new Vector3(-90, 0, 0), new Vector3(0, 0, 90), new Vector3(0, 0, -90) })
                        At(b, c, e, 1f, () => b.Cone(new Vector3(0, 0.1f, 0), 0.12f, e.z != 0 ? 0.42f : 0.65f, 4, e.x == 0 && e.z == 0 || e.x == 180 ? core : col));
                    break;
                default:
                    b.Sphere(c, Vector3.one * 0.55f, 5, 8, col);
                    break;
            }
            // motes circling it
            int motes = id == "starlit_wisp" ? 7 : id == "glowing_wisp" ? 6 : 4;
            for (int i = 0; i < motes; i++)
            {
                float t = i * Mathf.PI * 2 / motes;
                var p = new Vector3(Mathf.Cos(t) * 0.8f, Mathf.Sin(t * 2) * 0.25f, Mathf.Sin(t) * 0.8f);
                if (id == "starlit_wisp") { At(a.Moving, p, new Vector3(45, 0, 45), 1f, () => a.Moving.Box(Vector3.zero, Vector3.one * 0.07f, Color.white)); }
                else a.Moving.Sphere(p, Vector3.one * 0.07f, 2, 5, core);
            }
            var husk = Color.Lerp(col, Color.gray, 0.65f);
            if (Props.Site(a.Empty, "wisp_husk", Vector3.zero, 0, 1f, z => z == "husk" ? husk : (Color?)null)) return a;
            a.Empty.Sphere(c, Vector3.one * 0.22f, 4, 7, husk);
            a.Empty.Sphere(c, Vector3.one * 0.32f, 4, 7, husk * 0.8f, null, 0.2f, seed);
            return a;
        }

        // ===================== archaeology =====================

        /// <summary>A dig modelled in Blender (Tools/Blender/sites.py): the pegged trench with its spoil heap, spade, bucket
        /// and sieve; the ruin it is cut into; and the finds lying in it until they are dug out.</summary>
        static bool DigModel(MeshBuilder b, string id, Color col, bool finds)
        {
            string site = id == "barrow_spoil" ? "barrow" : id == "bandit_dig" ? "bandit" : id == "stones_dig" ? "stones" : id == "delver_dig" ? "delver"
                        : id == "sunking_dig" ? "sunking" : id == "warden_dig" ? "warden" : null;
            if (site == null || !Props.Site(b, "dig_trench", Vector3.zero, 0)) return false;
            Props.Site(b, "ruin_" + site, Vector3.zero, 0);
            if (finds) Props.Site(b, "find_" + site, Vector3.zero, 0, 1f, z => z == "find" ? col : (Color?)null);
            return true;
        }

        /// <summary>A dig: a pegged trench with a spoil heap and a spade, the ruin it's cut into, and its finds lying in the trench until dug out.</summary>
        public static NodeArt Dig(string id, Color col, int seed)
        {
            var a = new NodeArt();
            for (int k = 0; k < 2; k++)
            {
                var b = k == 0 ? a.Full : a.Empty; bool finds = k == 0;
                var r = new System.Random(seed);
                if (DigModel(b, id, col, finds)) continue;
                // trench, pegs and string, spoil heap, spade
                b.Box(new Vector3(0, 0.02f, 0.3f), new Vector3(2.0f, 0.04f, 1.5f), C("#3e2e1e"));
                foreach (var x in new[] { -1.05f, 1.05f }) b.Box(new Vector3(x, 0.1f, 0.3f), new Vector3(0.12f, 0.2f, 1.6f), C("#6a4a2e"));
                foreach (var x in new[] { -1f, 1f }) foreach (var z in new[] { -0.45f, 1.05f }) b.Box(new Vector3(x, 0.25f, z), new Vector3(0.05f, 0.5f, 0.05f), Timber);
                foreach (var z in new[] { -0.45f, 1.05f }) b.Box(new Vector3(0, 0.45f, z), new Vector3(2f, 0.012f, 0.012f), C("#e8dcc0"));
                foreach (var x in new[] { -1f, 1f }) b.Box(new Vector3(x, 0.45f, 0.3f), new Vector3(0.012f, 0.012f, 1.5f), C("#e8dcc0"));
                b.Sphere(new Vector3(1.7f, 0, 0.9f), new Vector3(0.6f, 0.45f, 0.55f), 4, 7, C("#7d6244"), null, 0.15f, seed);
                At(b, new Vector3(1.6f, 0.35f, 0.9f), new Vector3(0, 0, -20), 1f, () =>
                {
                    b.Box(new Vector3(0, 0.45f, 0), new Vector3(0.04f, 0.9f, 0.04f), Timber);
                    b.Box(new Vector3(0, -0.05f, 0), new Vector3(0.2f, 0.25f, 0.03f), C("#9aa0a8"));
                });
                switch (id)
                {
                    case "barrow_spoil":   // an old grassy barrow with a stone doorway; pots and bones in the trench
                        b.Sphere(new Vector3(0, 0, -1.6f), new Vector3(2.2f, 1.1f, 1.3f), 5, 10, C("#5a8a3a"), null, 0.08f, seed);
                        foreach (var x in new[] { -0.4f, 0.4f }) b.Box(new Vector3(x, 0.45f, -0.4f), new Vector3(0.22f, 0.9f, 0.22f), Stone);
                        b.Box(new Vector3(0, 0.95f, -0.4f), new Vector3(1.1f, 0.2f, 0.3f), Stone);
                        b.Box(new Vector3(0, 0.4f, -0.5f), new Vector3(0.58f, 0.8f, 0.05f), Black);
                        if (finds)
                        {
                            for (int i = 0; i < 3; i++) At(b, new Vector3(-0.6f + i * 0.5f, 0.08f, 0.2f + (i % 2) * 0.4f), new Vector3(0, i * 50, 70), 1f, () => b.Cylinder(Vector3.zero, 0.11f, 0.08f, 0.14f, 7, C("#a0603a"), false));
                            for (int i = 0; i < 2; i++) At(b, new Vector3(0.3f - i * 0.6f, 0.06f, 0.8f), new Vector3(0, 30 + i * 60, 90), 1f, () => b.Cylinder(new Vector3(0, -0.15f, 0), 0.03f, 0.03f, 0.3f, 5, C("#e8e0c8")));
                        }
                        break;
                    case "bandit_dig":   // a bandits' cache: a smashed chest and sacks; coins and trinkets spilling out
                        b.Box(new Vector3(-0.5f, 0.2f, 0.4f), new Vector3(0.6f, 0.36f, 0.4f), C("#6a4a2a"), C("#3a2a1a"));
                        At(b, new Vector3(-0.5f, 0.42f, 0.2f), new Vector3(-55, 0, 0), 1f, () => b.Box(new Vector3(0, 0, 0.2f), new Vector3(0.62f, 0.06f, 0.42f), C("#7a5a32")));
                        foreach (var p in new[] { new Vector3(-1.5f, 0, -0.3f), new Vector3(-1.4f, 0, 0.3f) }) b.Sphere(p + new Vector3(0, 0.3f, 0), new Vector3(0.28f, 0.32f, 0.26f), 4, 7, C("#a08a60"));
                        if (finds)
                        {
                            for (int i = 0; i < 12; i++) b.Cylinder(new Vector3(-0.2f + (float)r.NextDouble() * 0.8f, 0.05f + i * 0.004f, 0.2f + (float)r.NextDouble() * 0.6f), 0.06f, 0.06f, 0.02f, 8, C("#e8c040"));
                            b.Box(new Vector3(0.5f, 0.08f, 0.7f), new Vector3(0.2f, 0.08f, 0.14f), col);
                            b.Sphere(new Vector3(0.2f, 0.08f, 0.9f), new Vector3(0.1f, 0.06f, 0.1f), 3, 6, C("#c84848"));
                        }
                        break;
                    case "stones_dig":   // two standing stones cut with glyphs; glowing glyph shards in the trench
                        foreach (var x in new[] { -0.7f, 0.7f })
                            At(b, new Vector3(x, 0, -0.9f), new Vector3(0, 0, x * -6), 1f, () =>
                            {
                                b.Box(new Vector3(0, 0.95f, 0), new Vector3(0.55f, 1.9f, 0.32f), C("#8a8aa0"));
                                for (int i = 0; i < 4; i++) b.Box(new Vector3((i % 2 - 0.5f) * 0.18f, 0.6f + i * 0.3f, 0.165f), new Vector3(0.12f, 0.06f, 0.01f), C("#b0c8ff"));
                            });
                        b.Box(new Vector3(0, 0.12f, -0.9f), new Vector3(1.0f, 0.24f, 0.4f), C("#7a7a90"));
                        if (finds) for (int i = 0; i < 4; i++) At(b, new Vector3(-0.5f + i * 0.33f, 0.07f, 0.3f + (i % 2) * 0.35f), new Vector3(0, i * 40, 0), 1f, () => b.Box(Vector3.zero, new Vector3(0.22f, 0.05f, 0.14f), C("#b0c8ff")));
                        break;
                    case "delver_dig":   // a stone arch over a stair going down into the dark; a stone idol's head half dug out
                        foreach (var x in new[] { -0.75f, 0.75f }) b.Box(new Vector3(x, 0.75f, -1.1f), new Vector3(0.35f, 1.5f, 0.6f), C("#37474f"));
                        b.Box(new Vector3(0, 1.62f, -1.1f), new Vector3(1.9f, 0.3f, 0.66f), C("#2a3438"));
                        b.Box(new Vector3(0, 0.66f, -1.25f), new Vector3(1.16f, 1.32f, 0.3f), Black);   // the way down
                        for (int i = 0; i < 3; i++) b.Box(new Vector3(0, 0.27f - i * 0.09f, -0.4f - i * 0.22f), new Vector3(1.1f, 0.06f, 0.22f), C("#4a5a62"));
                        foreach (var x in new[] { -0.15f, 0.15f }) b.Box(new Vector3(x, 1.66f, -0.76f), new Vector3(0.12f, 0.06f, 0.02f), C("#e0b040"));   // carved eyes over the arch
                        if (finds)
                        {
                            b.Box(new Vector3(0.2f, 0.2f, 0.5f), new Vector3(0.5f, 0.45f, 0.4f), C("#4a5a62"));
                            b.Box(new Vector3(0.2f, 0.45f, 0.5f), new Vector3(0.56f, 0.08f, 0.44f), C("#2a3438"));
                            foreach (var x in new[] { -0.1f, 0.1f }) b.Box(new Vector3(0.2f + x, 0.28f, 0.71f), new Vector3(0.08f, 0.05f, 0.02f), C("#e0b040"));
                            b.Box(new Vector3(0.2f, 0.12f, 0.71f), new Vector3(0.2f, 0.04f, 0.02f), C("#1a2024"));
                        }
                        break;
                    case "sunking_dig":   // a stepped stair of sandstone going down, gold at the bottom
                        for (int i = 0; i < 3; i++) b.Box(new Vector3(0, 0.12f + i * 0.2f, -1.0f - i * 0.16f), new Vector3(2.0f - i * 0.4f, 0.22f, 0.7f - i * 0.1f), C(i % 2 == 0 ? "#d8b888" : "#e8d4ac"));
                        b.Box(new Vector3(0, 0.34f, -0.72f), new Vector3(0.7f, 0.56f, 0.12f), Black);
                        b.Box(new Vector3(0, 0.67f, -0.72f), new Vector3(0.96f, 0.12f, 0.2f), C("#e0b040"));
                        if (finds)
                        {
                            b.Sphere(new Vector3(-0.25f, 0.1f, 0.45f), new Vector3(0.2f, 0.12f, 0.26f), 5, 8, C("#e0b040"));   // half a golden face
                            foreach (var x in new[] { -0.33f, -0.17f }) b.Box(new Vector3(x, 0.2f, 0.5f), new Vector3(0.06f, 0.03f, 0.04f), C("#1a3a5a"));
                            b.Box(new Vector3(0.45f, 0.06f, 0.25f), new Vector3(0.2f, 0.06f, 0.14f), C("#f0c850"));
                        }
                        break;
                    case "warden_dig":   // broken pillars of an old keep; a warden's shield and sword hilt in the trench
                        b.Cylinder(new Vector3(-0.8f, 0, -1.0f), 0.32f, 0.3f, 1.5f, 10, C("#c8bca8"), true, C("#a89c88"));
                        b.Cylinder(new Vector3(0.7f, 0, -1.1f), 0.32f, 0.3f, 0.7f, 10, C("#c8bca8"), true, C("#a89c88"));
                        At(b, new Vector3(1.3f, 0.3f, -0.2f), new Vector3(0, 30, 90), 1f, () => b.Cylinder(new Vector3(0, -0.6f, 0), 0.28f, 0.28f, 1.2f, 10, C("#bfb39e")));
                        if (finds)
                        {
                            At(b, new Vector3(-0.3f, 0.07f, 0.4f), Vector3.zero, 1f, () =>
                            {
                                b.Cylinder(Vector3.zero, 0.3f, 0.3f, 0.05f, 12, col, true, col * 1.2f);
                                b.Cylinder(new Vector3(0, 0.03f, 0), 0.08f, 0.06f, 0.05f, 8, C("#c8a040"));
                            });
                            b.Box(new Vector3(0.45f, 0.06f, 0.6f), new Vector3(0.06f, 0.05f, 0.4f), C("#9aa0a8"));
                            b.Box(new Vector3(0.45f, 0.06f, 0.4f), new Vector3(0.22f, 0.05f, 0.05f), C("#c8a040"));
                        }
                        break;
                    default:
                        if (finds) for (int i = 0; i < 3; i++) b.Box(new Vector3((float)(r.NextDouble() - 0.5), 0.08f, 0.3f + (float)(r.NextDouble() - 0.5)), new Vector3(0.25f, 0.12f, 0.18f), col);
                        break;
                }
            }
            return a;
        }
    }
}
