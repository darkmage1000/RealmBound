using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>Props for the wider realm: farm, city, wizards' tower, goblin town, docks and bridges.</summary>
    public static class RealmProps
    {
        static Color C(string h) => MeshKit.Hex(h);
        public static readonly Color Wood = C("#7a5a3a"), DarkWood = C("#4a3322"), Plank = C("#9a7650"), CityStone = C("#c9c2b2"), WallStone = C("#9a958a"),
            Hay = C("#d8b860"), Mud = C("#6a5236"), GoblinGreen = C("#5a7a30"), SpireBlue = C("#4a6aa8"), SpireStone = C("#d8dce8");

        public static void Reeds(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            for (int i = 0; i < 6; i++)
            {
                float a = (float)r.NextDouble() * Mathf.PI * 2, d = (float)r.NextDouble() * 0.6f, h = 0.8f + (float)r.NextDouble() * 0.9f;
                b.Box(new Vector3(Mathf.Cos(a) * d, h / 2, Mathf.Sin(a) * d), new Vector3(0.06f, h, 0.06f), MeshKit.Vary(C("#7a8a3a"), r, 0.1f));
                if (i % 2 == 0) b.Box(new Vector3(Mathf.Cos(a) * d, h + 0.12f, Mathf.Sin(a) * d), new Vector3(0.12f, 0.28f, 0.12f), C("#5a4026"));
            }
        }

        public static void Windmill(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 3.0f, 2.2f, 9f, 10, C("#e0d4b8"), false);
            b.Cone(new Vector3(0, 9f, 0), 2.6f, 2.6f, 10, C("#8a4a32"));
            for (int i = 0; i < 4; i++)
            {
                var old = b.M;
                b.M = old * Matrix4x4.TRS(new Vector3(0, 7.6f, 2.8f), Quaternion.Euler(0, 0, i * 90 + 15), Vector3.one);
                b.Box(new Vector3(0, 2.8f, 0), new Vector3(1.1f, 5.6f, 0.08f), C("#ece2cc"));
                b.Box(new Vector3(0, 2.8f, -0.06f), new Vector3(0.14f, 5.8f, 0.12f), Wood);
                b.M = old;
            }
            b.Box(new Vector3(0, 1.1f, 2.6f), new Vector3(1.2f, 2.2f, 0.2f), C("#4a2f1c"));
        }

        public static void Barn(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.2f, 0), new Vector3(12.4f, 0.4f, 8.4f), Props.Stone);
            b.Box(new Vector3(0, 2.6f, 0), new Vector3(12f, 4.8f, 8f), C("#9a3a2a"));
            b.Roof(new Vector3(0, 5f, 0), 12f, 8f, 3.4f, 0.5f, C("#5a5048"));
            b.Box(new Vector3(0, 1.8f, 4.05f), new Vector3(3.6f, 3.4f, 0.12f), C("#e8dcc2"));
            b.Box(new Vector3(0, 1.8f, 4.1f), new Vector3(3.2f, 0.2f, 0.1f), C("#9a3a2a"));
            b.Box(new Vector3(0, 4.3f, 4.08f), new Vector3(1.4f, 1.0f, 0.1f), C("#2a2018"));
        }

        public static void Haystack(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            float s = 0.9f + (float)r.NextDouble() * 0.4f;
            b.Cylinder(Vector3.zero, 1.2f * s, 1.0f * s, 1.0f * s, 9, Hay);
            b.Cone(new Vector3(0, 1.0f * s, 0), 1.0f * s, 0.9f * s, 9, C("#e0c470"));
        }

        public static void Scarecrow(MeshBuilder b)
        {
            b.Box(new Vector3(0, 1.1f, 0), new Vector3(0.12f, 2.2f, 0.12f), Wood);
            b.Box(new Vector3(0, 1.6f, 0), new Vector3(1.6f, 0.1f, 0.1f), Wood);
            b.Box(new Vector3(0, 1.45f, 0), new Vector3(0.6f, 0.7f, 0.3f), C("#5a6a8a"));
            b.Sphere(new Vector3(0, 2.05f, 0), new Vector3(0.22f, 0.24f, 0.22f), 5, 7, Hay);
            b.Cylinder(new Vector3(0, 2.2f, 0), 0.4f, 0.2f, 0.25f, 8, C("#6a5030"));
        }

        /// <summary>A rectangular crop field with rows (w along x, d along z).</summary>
        public static void Field(MeshBuilder b, float w, float d, Color crop, int seed)
        {
            var r = new System.Random(seed);
            b.Box(new Vector3(0, 0.03f, 0), new Vector3(w, 0.06f, d), Mud);
            for (float x = -w / 2 + 0.6f; x < w / 2; x += 1.2f)
                b.Box(new Vector3(x, 0.2f, 0), new Vector3(0.55f, 0.32f + (float)r.NextDouble() * 0.12f, d - 0.6f), MeshKit.Vary(crop, r, 0.06f));
        }

        public static void Boat(MeshBuilder b, Color hull, bool mast)
        {
            b.Box(new Vector3(0, 0.25f, 0), new Vector3(2.4f, 0.7f, 6f), hull);
            b.Box(new Vector3(0, 0.25f, 3.3f), new Vector3(1.4f, 0.6f, 1.0f), hull);
            b.Box(new Vector3(0, 0.62f, 0), new Vector3(2.0f, 0.08f, 5.4f), Plank);
            for (int i = -1; i <= 1; i += 2) b.Box(new Vector3(i * 1.15f, 0.72f, 0), new Vector3(0.12f, 0.3f, 5.8f), DarkWood);
            if (!mast) return;
            b.Box(new Vector3(0, 3.0f, 0.4f), new Vector3(0.16f, 5f, 0.16f), DarkWood);
            b.Box(new Vector3(0, 3.2f, 0.25f), new Vector3(2.4f, 2.8f, 0.05f), C("#e8e0c8"));
            b.Box(new Vector3(0, 0.9f, -1.8f), new Vector3(1.6f, 0.9f, 1.4f), C("#8a6a48"));
        }

        public static void Dock(MeshBuilder b, int planks)
        {
            for (int i = 0; i < planks; i++)
            {
                b.Box(new Vector3(0, 0.45f, i * 1.6f), new Vector3(2.6f, 0.2f, 1.5f), C("#8a6a48"));
                if (i % 2 == 0) foreach (var x in new[] { -1.2f, 1.2f }) b.Box(new Vector3(x, -0.4f, i * 1.6f), new Vector3(0.22f, 2f, 0.22f), DarkWood);
            }
        }

        public static void WizardTower(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 4.6f, 4.0f, 2f, 14, Props.Stone);
            b.Cylinder(new Vector3(0, 2f, 0), 3.8f, 3.2f, 20f, 14, SpireStone, false);
            for (int k = 0; k < 4; k++) b.Cylinder(new Vector3(0, 5f + k * 4.5f, 0), 3.7f - k * 0.15f, 3.65f - k * 0.15f, 0.4f, 14, SpireBlue);
            b.Cylinder(new Vector3(0, 22f, 0), 4.4f, 4.4f, 0.6f, 14, SpireBlue);
            b.Cone(new Vector3(0, 22.6f, 0), 4.0f, 8.5f, 14, C("#2a3a7a"));
            b.Sphere(new Vector3(0, 31.6f, 0), new Vector3(0.6f, 0.6f, 0.6f), 6, 8, C("#9ad0ff"));
            for (int k = 0; k < 4; k++)
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI / 2 + k * 0.6f, rr = 3.55f - k * 0.15f;
                    b.Box(new Vector3(Mathf.Cos(a) * rr, 7f + k * 4.5f, Mathf.Sin(a) * rr), new Vector3(0.7f, 1.3f, 0.7f), C("#ffe9a0"));
                }
            b.Box(new Vector3(0, 1.6f, 3.6f), new Vector3(1.6f, 3f, 0.6f), C("#2a2238"));
        }

        public static void Keep(MeshBuilder b)
        {
            if (Props.Building(b, "keep", Vector3.zero, 0, Vector3.one, z => z == "stone" ? CityStone : z == "base" ? WallStone : z == "roof" ? Props.RoofBlue : z == "flag" ? C("#3a5aa0") : z == "gold" ? Props.Gold : z == "door" ? C("#3a2a1a") : (Color?)null)) return;
            b.Box(new Vector3(0, 0.5f, 0), new Vector3(20f, 1f, 16f), WallStone);
            b.Box(new Vector3(0, 7f, 0), new Vector3(16f, 12f, 12f), CityStone);
            for (int i = 0; i < 10; i++) b.Box(new Vector3(-7.2f + i * 1.6f, 13.5f, 6f), new Vector3(0.9f, 1.1f, 0.8f), CityStone);
            for (int i = 0; i < 10; i++) b.Box(new Vector3(-7.2f + i * 1.6f, 13.5f, -6f), new Vector3(0.9f, 1.1f, 0.8f), CityStone);
            foreach (var x in new[] { -8.5f, 8.5f }) foreach (var z in new[] { -6.5f, 6.5f })
                {
                    b.Cylinder(new Vector3(x, 1f, z), 2.4f, 2.2f, 15f, 12, CityStone, false);
                    b.Cone(new Vector3(x, 16f, z), 2.8f, 4.2f, 12, Props.RoofBlue);
                }
            b.Box(new Vector3(0, 3f, 6.1f), new Vector3(3.6f, 5f, 0.4f), C("#3a2a1a"));
            b.Box(new Vector3(0, 10f, 6.1f), new Vector3(2.6f, 3.4f, 0.2f), C("#3a5aa0"));   // banner
            b.Box(new Vector3(0, 9.4f, 6.15f), new Vector3(1.0f, 1.0f, 0.2f), Props.Gold);
        }

        public static void Cathedral(MeshBuilder b, float w, float d)
        {
            if (Props.Building(b, "cathedral", Vector3.zero, 0, new Vector3(w / 12f, 1, d / 14f), z => z == "stone" ? CityStone : z == "base" ? WallStone : z == "roof" ? Props.RoofSlate : z == "door" ? C("#4a2f1c") : z == "gold" ? Props.Gold : (Color?)null)) return;
            b.Box(new Vector3(0, 0.3f, 0), new Vector3(w + 1, 0.6f, d + 1), WallStone);
            b.Box(new Vector3(0, 4.6f, 0), new Vector3(w, 8f, d), CityStone);
            b.Roof(new Vector3(0, 8.6f, 0), w, d, 4.2f, 0.3f, Props.RoofSlate);
            b.Box(new Vector3(0, 7.5f, d / 2 - 1.5f), new Vector3(3.6f, 14f, 3.6f), CityStone);
            b.Cone(new Vector3(0, 14.5f, d / 2 - 1.5f), 2.6f, 7f, 8, Props.RoofSlate);
            b.Sphere(new Vector3(0, 5.6f, d / 2 + 0.05f), new Vector3(1.4f, 1.4f, 0.1f), 6, 10, C("#8ab0e0"));
            b.Box(new Vector3(0, 2.0f, d / 2 + 0.05f), new Vector3(2.2f, 3.4f, 0.15f), C("#4a2f1c"));
        }

        /// <summary>A stretch of city wall len long (along z) and h high, the outside at +x: a plain block below a
        /// modelled top (walkway, string course on corbels, merlons with arrow slits).</summary>
        public static void WallSegment(MeshBuilder b, float len, float h)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(len / 2f), 2, 8);
            if (ModelLib.Has("Buildings/wall_run_" + n) && h > 2f)
            {
                b.Box(new Vector3(0, (h - 1.4f) / 2, 0), new Vector3(1.8f, h - 1.38f, len + 0.3f), WallStone);
                var foot = WallStone * 0.9f; foot.a = 1;
                b.Box(new Vector3(0.12f, 0.55f, 0), new Vector3(2.04f, 1.1f, len + 0.3f), foot);   // a sloped-out foot
                Props.Building(b, "wall_run_" + n, new Vector3(0, h, 0), 0, new Vector3(1, 1, (len + 0.3f) / (n * 2f)), z => z == "stone" ? WallStone : (Color?)null);
                return;
            }
            b.Box(new Vector3(0, h / 2, 0), new Vector3(1.8f, h, len + 0.3f), WallStone);
            for (float z = -len / 2 + 0.6f; z < len / 2; z += 1.4f) b.Box(new Vector3(0.5f, h + 0.45f, z), new Vector3(0.6f, 0.9f, 0.8f), WallStone);
        }

        public static void WallTower(MeshBuilder b, float h)
        {
            if (Props.Building(b, "wall_tower", Vector3.zero, 0, new Vector3(1, h / 8.5f, 1), z => z == "stone" ? CityStone : z == "roof" ? Props.RoofBlue : z == "flag" ? C("#3a5aa0") : (Color?)null)) return;
            b.Cylinder(Vector3.zero, 2.6f, 2.4f, h, 10, CityStone, false);
            b.Cylinder(new Vector3(0, h, 0), 2.9f, 2.9f, 0.5f, 10, WallStone);
            b.Cone(new Vector3(0, h + 0.5f, 0), 2.9f, 3.4f, 10, Props.RoofBlue);
        }

        public static void PalisadePost(MeshBuilder b, float h, int seed)
        {
            var r = new System.Random(seed);
            var log = MeshKit.Vary(C("#6a4a2a"), r, 0.08f);
            if (Props.Building(b, "stake", Vector3.zero, (seed * 47) % 360, new Vector3(1, h + 0.7f, 1), z => z == "log" ? log : (Color?)null)) return;
            b.Cylinder(Vector3.zero, 0.32f, 0.3f, h, 6, MeshKit.Vary(C("#6a4a2a"), r, 0.08f), false);
            b.Cone(new Vector3(0, h, 0), 0.3f, 0.7f, 6, C("#8a6a40"));
        }

        public static void Hut(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            float s = 0.9f + (float)r.NextDouble() * 0.5f;
            var mud = MeshKit.Vary(Mud, r, 0.1f); var thatch = MeshKit.Vary(C("#8a7a40"), r, 0.1f);
            if (Props.Building(b, "hut", Vector3.zero, 0, Vector3.one * s, z => z == "mud" ? mud : z == "thatch" ? thatch : (Color?)null)) return;
            r = new System.Random(seed); r.NextDouble();
            b.Cylinder(Vector3.zero, 2.2f * s, 2.0f * s, 2.0f * s, 9, MeshKit.Vary(Mud, r, 0.1f), false);
            b.Cone(new Vector3(0, 2.0f * s, 0), 2.7f * s, 2.4f * s, 9, MeshKit.Vary(C("#8a7a40"), r, 0.1f));
            b.Box(new Vector3(0, 0.75f, 2.0f * s), new Vector3(1.0f, 1.5f, 0.3f), C("#2a2018"));
        }

        public static void Totem(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            b.Box(new Vector3(0, 1.8f, 0), new Vector3(0.6f, 3.6f, 0.6f), DarkWood);
            for (int i = 0; i < 3; i++) b.Box(new Vector3(0, 0.8f + i * 1.1f, 0.32f), new Vector3(0.7f, 0.5f, 0.1f), i % 2 == 0 ? C("#c04030") : GoblinGreen);
            b.Sphere(new Vector3(0, 3.9f, 0), new Vector3(0.35f, 0.4f, 0.35f), 5, 7, C("#e8e2d0"));   // skull
            b.Box(new Vector3(0, 3.0f, 0), new Vector3(1.8f, 0.14f, 0.14f), DarkWood);
            b.Box(new Vector3(0.8f, 2.5f, 0), new Vector3(0.5f, 0.8f, 0.04f), r.NextDouble() < 0.5 ? C("#c04030") : C("#3a3a3a"));
        }

        public static void Cart(MeshBuilder b, bool broken)
        {
            b.Box(new Vector3(0, 0.9f, 0), new Vector3(1.8f, 0.2f, 3.2f), Plank);
            foreach (var x in new[] { -0.9f, 0.9f }) b.Box(new Vector3(x, 1.25f, 0), new Vector3(0.1f, 0.6f, 3.2f), Wood);
            b.Cylinder(new Vector3(-1.0f, 0f, 0.8f), 0.6f, 0.6f, 0.1f, 10, DarkWood);
            if (!broken) b.Cylinder(new Vector3(1.0f, 0f, 0.8f), 0.6f, 0.6f, 0.1f, 10, DarkWood);
            b.Box(new Vector3(0, 0.75f, 2.4f), new Vector3(0.12f, 0.12f, 1.8f), Wood);
        }

        public static void Dummy(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.9f, 0), new Vector3(0.14f, 1.8f, 0.14f), Wood);
            b.Box(new Vector3(0, 1.35f, 0), new Vector3(0.6f, 0.8f, 0.35f), Hay);
            b.Box(new Vector3(0, 1.4f, 0), new Vector3(1.2f, 0.12f, 0.12f), Wood);
            b.Sphere(new Vector3(0, 2.0f, 0), new Vector3(0.24f, 0.26f, 0.24f), 5, 7, Hay);
        }

        public static void Target(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.7f, 0.2f), new Vector3(0.1f, 1.4f, 0.1f), Wood);
            b.Cylinder(new Vector3(0, 1.3f, 0), 0.6f, 0.6f, 0.12f, 12, C("#e8e0c8"), true, C("#c03028"));
        }

        public static void Cairn(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            for (int i = 0; i < 5; i++) b.Box(new Vector3(0, 0.25f + i * 0.4f, 0), new Vector3(1.2f - i * 0.18f, 0.4f, 1.1f - i * 0.16f), MeshKit.Vary(Props.Stone, r, 0.08f));
        }

        public static void Well(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 1.0f, 1.0f, 0.9f, 10, Props.Stone);
            foreach (var x in new[] { -0.9f, 0.9f }) b.Box(new Vector3(x, 1.3f, 0), new Vector3(0.14f, 1.8f, 0.14f), Wood);
            b.Roof(new Vector3(0, 2.2f, 0), 2.2f, 1.6f, 0.7f, 0.15f, Props.Thatch);
        }

        public static void MineCart(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.6f, 0), new Vector3(1.0f, 0.7f, 1.5f), C("#5a5048"));
            b.Box(new Vector3(0, 0.98f, 0), new Vector3(0.8f, 0.12f, 1.3f), C("#3a3430"));
            foreach (var x in new[] { -0.55f, 0.55f }) foreach (var z in new[] { -0.5f, 0.5f }) b.Cylinder(new Vector3(x, 0f, z), 0.22f, 0.22f, 0.08f, 8, DarkWood);
        }
    }
}
