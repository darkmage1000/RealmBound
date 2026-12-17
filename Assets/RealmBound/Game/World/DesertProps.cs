using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>Scenery of the Glasswaste: palms, cacti, fused-sand spires, sandstone ruins, and Zarathel's flat roofs and domes.</summary>
    public static class DesertProps
    {
        static Color C(string hex) => MeshKit.Hex(hex);
        public static readonly Color Sandstone = C("#d8b888"), PaleStone = C("#e8d4ac"), DarkSandstone = C("#b08a5c"),
            White = C("#f0e8d8"), DomeGold = C("#e0b048"), DomeBlue = C("#3a8a98"), Glassy = C("#ffd890");

        public static void Palm(MeshBuilder b, int seed, float scale = 1f)
        {
            var r = new System.Random(seed);
            float s = scale * (0.85f + (float)r.NextDouble() * 0.4f);
            var old = b.M;
            var lean = Quaternion.Euler(5 + (float)r.NextDouble() * 7, r.Next(360), 0);
            b.M = old * Matrix4x4.Rotate(lean);
            for (int i = 0; i < 6; i++) b.Cylinder(new Vector3(0, i * 0.72f * s, 0), (0.25f - i * 0.018f) * s, (0.21f - i * 0.018f) * s, 0.76f * s, 7, C(i % 2 == 0 ? "#8a6a48" : "#7a5c3e"));
            var top = new Vector3(0, 4.3f * s, 0);
            for (int i = 0; i < 8; i++)
            {
                var q = Quaternion.Euler(0, i * 45 + (float)r.NextDouble() * 14, 0);
                var col = MeshKit.Vary(C("#5a8a3a"), r, 0.12f);
                // each frond in two lengths: out, then drooping
                var mid = top + q * new Vector3(0, 0.36f, 1.15f) * s; var tip = top + q * new Vector3(0, -0.5f, 2.2f) * s; var side = q * new Vector3(0.3f * s, 0, 0);
                b.Tri(top, mid - side, mid + side, col); b.Tri(top, mid + side, mid - side, col);
                b.Tri(mid - side, tip, mid + side, col * 0.92f); b.Tri(mid + side, tip, mid - side, col * 0.92f);
            }
            for (int i = 0; i < 3; i++) b.Sphere(top + Quaternion.Euler(0, i * 120, 0) * new Vector3(0, -0.14f, 0.22f) * s, Vector3.one * 0.13f * s, 3, 6, C("#7a4a28"));
            b.M = old;
        }

        public static void Cactus(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            float h = 1.4f + (float)r.NextDouble() * 1.4f;
            var col = MeshKit.Vary(C("#5f8a4e"), r, 0.1f);
            b.Cylinder(Vector3.zero, 0.24f, 0.22f, h, 8, col); b.Sphere(new Vector3(0, h, 0), Vector3.one * 0.22f, 4, 8, col);
            for (int i = 0; i < 1 + r.Next(2); i++)
            {
                float s = i == 0 ? 1 : -1, y = h * (0.35f + (float)r.NextDouble() * 0.2f);
                b.Box(new Vector3(s * 0.32f, y, 0), new Vector3(0.4f, 0.22f, 0.22f), col);
                b.Cylinder(new Vector3(s * 0.5f, y - 0.1f, 0), 0.14f, 0.12f, h * 0.36f, 7, col); b.Sphere(new Vector3(s * 0.5f, y - 0.1f + h * 0.36f, 0), Vector3.one * 0.12f, 3, 7, col);
            }
            if (r.NextDouble() < 0.5) b.Sphere(new Vector3(0, h + 0.2f, 0), Vector3.one * 0.1f, 3, 6, C("#e0508a"));
        }

        public static void Scrub(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            for (int i = 0; i < 7; i++)
            {
                var old = b.M;
                b.M = old * Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(24 + (float)r.NextDouble() * 30, i * 51, 0), Vector3.one);
                b.Cylinder(Vector3.zero, 0.035f, 0.01f, 0.5f + (float)r.NextDouble() * 0.35f, 4, MeshKit.Vary(C("#a8985a"), r, 0.15f), false);
                b.M = old;
            }
        }

        /// <summary>Sand fused to amber glass: a cluster of leaning shards.</summary>
        public static void GlassShards(MeshBuilder b, int seed, float size = 1f)
        {
            var r = new System.Random(seed);
            int n = 3 + r.Next(3);
            for (int i = 0; i < n; i++)
            {
                var old = b.M;
                float h = (i == 0 ? 2.2f : 0.8f + (float)r.NextDouble()) * size, w = h * 0.2f;
                b.M = old * Matrix4x4.TRS(new Vector3((float)(r.NextDouble() - 0.5) * size, -0.15f, (float)(r.NextDouble() - 0.5) * size), Quaternion.Euler((float)(r.NextDouble() - 0.5) * 44, r.Next(360), (float)(r.NextDouble() - 0.5) * 30), Vector3.one);
                var col = Color.Lerp(Glassy, C(i % 2 == 0 ? "#e8a050" : "#fff0c8"), (float)r.NextDouble() * 0.6f);
                b.Cylinder(Vector3.zero, w, w * 0.85f, h * 0.7f, 5, col); b.Cone(new Vector3(0, h * 0.7f, 0), w * 0.85f, h * 0.3f, 5, Color.Lerp(col, Color.white, 0.25f));
                b.M = old;
            }
        }

        /// <summary>A spire of fused sand, taller than a mast, with a flat top.</summary>
        public static void GlassSpire(MeshBuilder b, int seed, float h)
        {
            var r = new System.Random(seed);
            float w = 1.7f + (float)r.NextDouble() * 0.7f, y = -0.5f;
            for (int i = 0; i < 5; i++)
            {
                float part = (h + 0.5f) / 5f, w2 = w * (0.8f + (float)r.NextDouble() * 0.12f);
                b.Cylinder(new Vector3(0, y, 0), w, w2, part, 7, Color.Lerp(C("#d89850"), Glassy, i / 4f));
                y += part; w = w2;
            }
            b.Cylinder(new Vector3(0, y, 0), w * 1.25f, w * 1.15f, 0.25f, 7, C("#fff0c8"));
        }

        public static void Obelisk(MeshBuilder b, float h, bool broken)
        {
            b.Box(new Vector3(0, 0.2f, 0), new Vector3(1.9f, 0.8f, 1.9f), DarkSandstone);
            float top = broken ? h * 0.55f : h;
            b.Cylinder(new Vector3(0, 0.6f, 0), 0.78f, broken ? 0.68f : 0.5f, top, 4, Sandstone);
            for (int i = 1; i < 4; i++) if (i * h * 0.22f < top) b.Cylinder(new Vector3(0, 0.6f + i * h * 0.22f, 0), 0.78f, 0.78f, 0.08f, 4, DomeGold);
            if (!broken) b.Cone(new Vector3(0, 0.6f + top, 0), 0.5f, 0.8f, 4, DomeGold);
        }

        /// <summary>A small stepped tomb with a dark doorway (facing +z).</summary>
        public static void Tomb(MeshBuilder b, int seed, float size)
        {
            for (int i = 0; i < 4; i++)
            {
                float w = size * (1f - i * 0.2f);
                b.Box(new Vector3(0, size * (0.05f + i * 0.17f), 0), new Vector3(w, size * 0.22f, w), i % 2 == 0 ? Sandstone : PaleStone);
            }
            b.Box(new Vector3(0, size * 0.2f, size * 0.47f), new Vector3(size * 0.34f, size * 0.46f, size * 0.12f), DarkSandstone);
            b.Box(new Vector3(0, size * 0.17f, size * 0.535f), new Vector3(size * 0.2f, size * 0.36f, 0.04f), C("#1a1410"));
            b.Box(new Vector3(0, size * 0.46f, size * 0.5f), new Vector3(size * 0.44f, size * 0.07f, size * 0.18f), DomeGold);
        }

        public static void Pillar(MeshBuilder b, float h, bool broken)
        {
            b.Cylinder(new Vector3(0, -0.2f, 0), 0.75f, 0.7f, 0.5f, 10, DarkSandstone);
            b.Cylinder(new Vector3(0, 0.3f, 0), 0.5f, 0.44f, h, 10, PaleStone);
            if (!broken) { b.Cylinder(new Vector3(0, 0.3f + h, 0), 0.5f, 0.75f, 0.35f, 10, DomeGold); b.Box(new Vector3(0, 0.75f + h, 0), new Vector3(1.6f, 0.25f, 1.6f), Sandstone); }
        }

        /// <summary>A seated king with no face left, about 5 m tall (facing +z).</summary>
        public static void SeatedKing(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.5f, -0.3f), new Vector3(2.8f, 1.6f, 3.2f), DarkSandstone);
            b.Box(new Vector3(0, 2.2f, -1.4f), new Vector3(2.8f, 2.4f, 0.7f), DarkSandstone);
            foreach (var x in new[] { -0.6f, 0.6f }) { b.Box(new Vector3(x, 1.55f, 0.3f), new Vector3(0.7f, 0.6f, 2.2f), Sandstone); b.Box(new Vector3(x, 0.7f, 1.35f), new Vector3(0.6f, 1.6f, 0.5f), Sandstone); b.Box(new Vector3(x * 1.6f, 2.5f, -0.4f), new Vector3(0.45f, 1.5f, 0.6f), Sandstone); }
            b.Box(new Vector3(0, 2.8f, -0.6f), new Vector3(1.6f, 2f, 0.9f), Sandstone);
            b.Box(new Vector3(0, 4.3f, -0.5f), new Vector3(0.85f, 1f, 0.8f), PaleStone);
            b.Box(new Vector3(0, 4.85f, -0.6f), new Vector3(1.3f, 0.5f, 1f), DomeGold);
        }

        public static void RibCage(MeshBuilder b, int seed)
        {
            var bone = C("#e8dcc0"); var old = b.M;
            for (int i = 0; i < 6; i++)
                foreach (var s in new[] { -1f, 1f })
                {
                    float h = 2.2f - Mathf.Abs(i - 2.2f) * 0.3f;
                    b.M = old * Matrix4x4.TRS(new Vector3(s * 1.1f, -0.2f, i * 0.9f - 2.2f), Quaternion.Euler(0, 0, s * 18), Vector3.one);
                    b.Cylinder(Vector3.zero, 0.14f, 0.1f, h * 0.7f, 5, bone);
                    b.M = b.M * Matrix4x4.TRS(new Vector3(0, h * 0.68f, 0), Quaternion.Euler(0, 0, s * 42), Vector3.one);
                    b.Cylinder(Vector3.zero, 0.1f, 0.03f, h * 0.55f, 5, bone);
                }
            b.M = old;
        }

        /// <summary>A desert house: thick pale walls, a flat roof with a parapet, sometimes a dome (door faces +z).</summary>
        public static void House(MeshBuilder b, float w, float d, float h, int seed, bool city)
        {
            var r = new System.Random(seed);
            var wall = MeshKit.Vary(city ? White : C("#d8bc90"), r, 0.06f); var trim = city ? DomeBlue : C("#a8744a");
            b.Box(new Vector3(0, -0.9f, 0), new Vector3(w + 0.4f, 3f, d + 0.4f), DarkSandstone);
            b.Box(new Vector3(0, 0.6f + h / 2, 0), new Vector3(w, h, d), wall);
            FlatRoof(b, 0.6f + h, w, d, wall);
            bool modelled = ModelLib.Has("Buildings/d_door");
            System.Func<string, Color?> fit = z => z == "trim" ? trim : z == "door" ? C("#5a3a24") : z == "wall" ? wall : (Color?)null;
            if (modelled)
            {
                Props.Building(b, "d_door", new Vector3(0, 0.6f, d / 2), 0, Vector3.one, fit);
                for (int i = -1; i <= 1; i += 2)
                {
                    Props.Building(b, "d_window", new Vector3(i * w * 0.32f, 0.6f + h * 0.62f, d / 2), 0, Vector3.one, fit);
                    Props.Building(b, "d_window", new Vector3(w / 2, 0.6f + h * 0.62f, i * d * 0.25f), 90, Vector3.one, fit);
                    if (i < 0) Props.Building(b, "d_window", new Vector3(-w / 2, 0.6f + h * 0.62f, 0), -90, Vector3.one, fit);
                    b.Box(new Vector3(i * w * 0.34f, 0.6f + h - 0.25f, d / 2 + 0.1f), new Vector3(0.14f, 0.14f, 0.5f), C("#7a5a3a"));   // beam ends
                }
            }
            else
            {
                b.Box(new Vector3(0, 0.6f + 1.05f, d / 2 + 0.04f), new Vector3(1.3f, 2.1f, 0.12f), C("#5a3a24"));
                b.Box(new Vector3(0, 0.6f + 2.25f, d / 2 + 0.06f), new Vector3(1.7f, 0.2f, 0.18f), trim);
                for (int i = -1; i <= 1; i += 2)
                {
                    b.Box(new Vector3(i * w * 0.32f, 0.6f + h * 0.62f, d / 2 + 0.03f), new Vector3(0.55f, 0.95f, 0.1f), C("#2a3a44"));
                    b.Box(new Vector3(w / 2 + 0.03f, 0.6f + h * 0.62f, i * d * 0.25f), new Vector3(0.1f, 0.95f, 0.55f), C("#2a3a44"));
                    b.Box(new Vector3(i * w * 0.34f, 0.6f + h - 0.25f, d / 2 + 0.1f), new Vector3(0.14f, 0.14f, 0.5f), C("#7a5a3a"));   // beam ends
                }
            }
            if (r.NextDouble() < (city ? 0.55 : 0.15)) Dome(b, new Vector3((float)(r.NextDouble() - 0.5) * w * 0.25f, 0.6f + h, -d * 0.1f), Mathf.Min(w, d) * 0.3f, r.NextDouble() < 0.5 ? DomeGold : DomeBlue);
            else if (r.NextDouble() < 0.5)
            {
                var cloth = C(new[] { "#c8502a", "#3a8a98", "#e0b048" }[r.Next(3)]);
                if (Props.Building(b, "awning", new Vector3(0, 0.6f + h, 0), 0, Vector3.one, z => z == "cloth" ? cloth : (Color?)null)) return;
                // an awning on the roof
                foreach (var x in new[] { -1f, 1f }) foreach (var z in new[] { -0.8f, 0.8f }) b.Box(new Vector3(x, 0.6f + h + 0.9f, z), new Vector3(0.08f, 1.8f, 0.08f), C("#7a5a3a"));
                b.Box(new Vector3(0, 0.6f + h + 1.8f, 0), new Vector3(2.4f, 0.06f, 2f), cloth);
            }
        }

        public static void FlatRoof(MeshBuilder b, float y, float w, float d, Color wall)
        {
            b.Box(new Vector3(0, y + 0.06f, 0), new Vector3(w, 0.14f, d), DarkSandstone);
            foreach (var z in new[] { -1f, 1f }) b.Box(new Vector3(0, y + 0.3f, z * (d / 2 - 0.1f)), new Vector3(w + 0.12f, 0.6f, 0.26f), wall);
            foreach (var x in new[] { -1f, 1f }) b.Box(new Vector3(x * (w / 2 - 0.1f), y + 0.3f, 0), new Vector3(0.26f, 0.6f, d), wall);
        }

        public static void Dome(MeshBuilder b, Vector3 at, float r, Color col)
        {
            if (Props.Building(b, "dome", at, 0, Vector3.one * r, z => z == "dome" ? col : z == "wall" ? White : z == "gold" ? DomeGold : (Color?)null)) return;
            b.Cylinder(at, r * 1.06f, r * 1.02f, r * 0.45f, 14, White);
            b.Sphere(at + new Vector3(0, r * 0.45f, 0), new Vector3(r, r * 1.1f, r), 8, 14, col);
            b.Cylinder(at + new Vector3(0, r * 1.5f, 0), r * 0.07f, r * 0.02f, r * 0.55f, 5, DomeGold);
        }

        public static void Camel(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed); var col = MeshKit.Vary(C("#c09a68"), r, 0.1f);
            b.Sphere(new Vector3(0, 1.35f, 0), new Vector3(0.42f, 0.45f, 0.9f), 5, 9, col); b.Sphere(new Vector3(0, 1.8f, -0.05f), new Vector3(0.3f, 0.4f, 0.38f), 4, 8, col * 0.94f);
            foreach (var x in new[] { -0.24f, 0.24f }) foreach (var z in new[] { -0.6f, 0.6f }) b.Cylinder(new Vector3(x, 0, z), 0.08f, 0.11f, 1.2f, 6, col * 0.9f);
            b.Cylinder(new Vector3(0, 1.3f, 0.85f), 0.17f, 0.13f, 0.9f, 7, col); b.Sphere(new Vector3(0, 2.25f, 1.05f), new Vector3(0.16f, 0.17f, 0.34f), 4, 8, col);
            b.Box(new Vector3(0, 1.82f, -0.05f), new Vector3(0.66f, 0.08f, 0.7f), C(new[] { "#b03a2e", "#3a8a98", "#c98a2e" }[r.Next(3)]));
        }
    }
}
