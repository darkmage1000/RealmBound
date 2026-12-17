using UnityEngine;
using RealmBound.Game.Render;

namespace RealmBound.Game.World
{
    /// <summary>Procedural, stylised prop geometry. All functions append into a MeshBuilder at its current matrix.</summary>
    public static class Props
    {
        static Color C(string h) => MeshKit.Hex(h);
        public static readonly Color Bark = C("#6b4a2f"), DarkBark = C("#4a3322"), Leaf = C("#4f8f3a"), OakLeaf = C("#3f7a2e"),
            WillowLeaf = C("#8fb04f"), MapleLeaf = C("#c8572e"), MapleLeaf2 = C("#e0913a"), Stone = C("#8d8a84"), DarkStone = C("#6b6863"),
            Plaster = C("#e8dcc2"), Timber = C("#5a3d26"), RoofRed = C("#9c4a32"), RoofBlue = C("#3d5a80"), RoofSlate = C("#55606b"),
            Thatch = C("#c9a45c"), Glass = C("#2f4a63"), Gold = C("#d9b44a"), Cloth = C("#b03a2e");

        /// <summary>Adds a model from Tools/Blender/nature.py at the builder's matrix times (yaw, size); false if it's missing.</summary>
        static bool Model(MeshBuilder b, string name, Vector3 at, float yaw, Vector3 size, System.Func<string, Color?> zone, System.Func<Vector3, Color, Color> perVertex = null)
        {
            var old = b.M;
            b.M = old * Matrix4x4.TRS(at, Quaternion.Euler(0, yaw, 0), size);
            bool ok = ModelLib.Append(b, "Nature/" + name, zone, perVertex);
            b.M = old;
            return ok;
        }

        /// <summary>Appends a crop, stall, chest or trap part modelled in Blender (Tools/Blender/farm.py) at a spot.</summary>
        public static bool Farm(MeshBuilder b, string name, Vector3 at, float yaw, float size = 1f, System.Func<string, Color?> zone = null, System.Func<Vector3, Color, Color> perVertex = null)
        {
            var old = b.M;
            b.M = old * Matrix4x4.TRS(at, Quaternion.Euler(0, yaw, 0), Vector3.one * size);
            bool ok = ModelLib.Append(b, "Farm/" + name, zone, perVertex);
            b.M = old;
            return ok;
        }

        /// <summary>Appends a wisp, dig site, course or delve part modelled in Blender (Tools/Blender/sites.py).</summary>
        public static bool Site(MeshBuilder b, string name, Vector3 at, float yaw, float size = 1f, System.Func<string, Color?> zone = null)
        {
            var old = b.M;
            b.M = old * Matrix4x4.TRS(at, Quaternion.Euler(0, yaw, 0), Vector3.one * size);
            bool ok = ModelLib.Append(b, "Sites/" + name, zone);
            b.M = old;
            return ok;
        }

        /// <summary>A tree modelled in Blender: two shapes of each kind, each tree its own size, turn and shade of green.</summary>
        static bool TreeModel(MeshBuilder b, string kind, int seed, float s, System.Random r)
        {
            Color bark = Bark, leaf, leaf2 = MapleLeaf2; Color? band = null;
            switch (kind)
            {
                case "oak": leaf = MeshKit.Vary(OakLeaf, r, 0.08f); break;
                case "willow": leaf = MeshKit.Vary(WillowLeaf, r); break;
                case "maple": bark = DarkBark; leaf = MeshKit.Vary(MapleLeaf, r); leaf2 = MeshKit.Vary(MapleLeaf2, r); break;
                case "elder": bark = DarkBark; leaf = MeshKit.Vary(C("#2f5a4a"), r, 0.08f); break;
                case "spiritbark": bark = C("#d8dce8"); band = C("#3a3a48"); leaf = MeshKit.Vary(C("#8a9ae8"), r, 0.06f); leaf2 = MeshKit.Vary(C("#b8a0f0"), r, 0.06f); break;
                case "pine": leaf = MeshKit.Vary(C("#2f6b3a"), r); break;
                case "dead": bark = C("#5b5148"); leaf = bark; break;
                case "normal": leaf = MeshKit.Vary(Leaf, r); break;
                default: return false;
            }
            int v = (seed >> 3) & 1;
            return Model(b, "tree_" + kind + "_" + v, Vector3.zero, (seed & 0xff) * 1.41f, Vector3.one * s,
                z => z == "bark" ? bark : z == "leaf" ? leaf : z == "leaf2" ? leaf2 : z == "bark*0.75" ? band : (Color?)null);
        }

        public static void Tree(MeshBuilder b, string kind, int seed, float scale = 1f)
        {
            var r = new System.Random(seed);
            float s = scale * (0.85f + (float)r.NextDouble() * 0.35f);
            if (TreeModel(b, kind, seed, s, r)) return;
            switch (kind)
            {
                case "oak":   // short, thick trunk with heavy limbs and a broad, dark, spreading crown
                    b.Cylinder(Vector3.zero, 0.55f * s, 0.4f * s, 2.6f * s, 8, Bark);
                    for (int i = 0; i < 3; i++)
                    {
                        float a = i * 2.1f + (float)r.NextDouble() * 0.5f;
                        var old = b.M; b.M = old * Matrix4x4.TRS(new Vector3(0, 2.3f, 0) * s, Quaternion.Euler(0, -a * Mathf.Rad2Deg, -50), Vector3.one * s);
                        b.Cylinder(Vector3.zero, 0.22f, 0.14f, 1.8f, 6, Bark); b.M = old;
                    }
                    b.Sphere(new Vector3(0, 3.9f, 0) * s, new Vector3(2.4f, 1.1f, 2.4f) * s, 5, 9, MeshKit.Vary(OakLeaf, r, 0.08f), null, 0.12f, seed);
                    for (int i = 0; i < 5; i++)
                    {
                        float a = i * 1.257f + (float)r.NextDouble() * 0.4f;
                        var o = new Vector3(Mathf.Cos(a) * 2.2f, 3.5f + (float)r.NextDouble() * 0.5f, Mathf.Sin(a) * 2.2f) * s;
                        b.Sphere(o, new Vector3(1.5f, 1.0f, 1.5f) * s, 5, 8, MeshKit.Vary(OakLeaf * 0.92f, r, 0.1f), null, 0.12f, seed + i);
                    }
                    break;
                case "willow":
                    b.Cylinder(Vector3.zero, 0.38f * s, 0.25f * s, 3.4f * s, 7, Bark);
                    b.Sphere(new Vector3(0, 4.2f, 0) * s, new Vector3(2.6f, 1.6f, 2.6f) * s, 5, 9, MeshKit.Vary(WillowLeaf, r), null, 0.1f, seed);
                    for (int i = 0; i < 10; i++)
                    {
                        float a = i * 0.628f + (float)r.NextDouble() * 0.3f;
                        var p = new Vector3(Mathf.Cos(a) * 2.2f, 2.6f, Mathf.Sin(a) * 2.2f) * s;
                        b.Box(p, new Vector3(0.35f, 2.6f, 0.35f) * s, MeshKit.Vary(WillowLeaf * 0.92f, r));
                    }
                    break;
                case "maple":
                    b.Cylinder(Vector3.zero, 0.35f * s, 0.22f * s, 3.4f * s, 7, DarkBark);
                    for (int i = 0; i < 3; i++)
                    {
                        var o = new Vector3((float)(r.NextDouble() - 0.5) * 1.6f, 3.8f + i * 0.9f, (float)(r.NextDouble() - 0.5) * 1.6f) * s;
                        b.Sphere(o, new Vector3(1.9f - i * 0.35f, 1.3f, 1.9f - i * 0.35f) * s, 5, 8, MeshKit.Vary(i % 2 == 0 ? MapleLeaf : MapleLeaf2, r), null, 0.12f, seed + i);
                    }
                    break;
                case "elder":   // tall, dark and layered
                    b.Cylinder(Vector3.zero, 0.55f * s, 0.32f * s, 4.4f * s, 8, DarkBark);
                    for (int i = 0; i < 4; i++)
                    {
                        var o = new Vector3((float)(r.NextDouble() - 0.5) * 2.2f, 4.2f + i * 1.1f, (float)(r.NextDouble() - 0.5) * 2.2f) * s;
                        b.Sphere(o, new Vector3(2.5f - i * 0.4f, 1.2f, 2.5f - i * 0.4f) * s, 5, 9, MeshKit.Vary(C("#2f5a4a"), r, 0.08f), null, 0.12f, seed + i);
                    }
                    break;
                case "spiritbark":   // pale silver trunk, blue-violet crown
                    b.Cylinder(Vector3.zero, 0.42f * s, 0.24f * s, 4.8f * s, 8, C("#d8dce8"));
                    for (int i = 0; i < 3; i++)
                    {
                        var o = new Vector3((float)(r.NextDouble() - 0.5) * 1.8f, 4.8f + i * 1.0f, (float)(r.NextDouble() - 0.5) * 1.8f) * s;
                        b.Sphere(o, new Vector3(2.1f - i * 0.4f, 1.3f, 2.1f - i * 0.4f) * s, 5, 9, MeshKit.Vary(i % 2 == 0 ? C("#8a9ae8") : C("#b8a0f0"), r, 0.06f), null, 0.1f, seed + i);
                    }
                    break;
                case "pine":
                    b.Cylinder(Vector3.zero, 0.25f * s, 0.2f * s, 1.6f * s, 6, Bark);
                    for (int i = 0; i < 3; i++) b.Cone(new Vector3(0, (1.2f + i * 1.3f) * s, 0), (2.0f - i * 0.5f) * s, 2.2f * s, 8, MeshKit.Vary(C("#2f6b3a"), r));
                    break;
                case "dead":
                    b.Cylinder(Vector3.zero, 0.3f * s, 0.12f * s, 3.5f * s, 6, C("#5b5148"));
                    b.Box(new Vector3(0.6f, 2.6f, 0) * s, new Vector3(1.4f, 0.15f, 0.15f) * s, C("#5b5148"));
                    break;
                default:
                    b.Cylinder(Vector3.zero, 0.3f * s, 0.22f * s, 2.6f * s, 7, Bark);
                    b.Sphere(new Vector3(0, 3.4f, 0) * s, new Vector3(1.8f, 1.7f, 1.8f) * s, 5, 8, MeshKit.Vary(Leaf, r), null, 0.14f, seed);
                    b.Sphere(new Vector3(0.6f, 4.3f, 0.2f) * s, new Vector3(1.2f, 1.1f, 1.2f) * s, 4, 7, MeshKit.Vary(Leaf * 1.08f, r), null, 0.1f, seed + 1);
                    break;
            }
        }

        /// <summary>What's left of a felled tree: its own bark, size and wood colour, with a few fallen leaves of its kind.</summary>
        public static void Stump(MeshBuilder b, int seed, string kind = "normal")
        {
            var r = new System.Random(seed);
            Color bark = Bark, wood = C("#c9a473"), leaf = Leaf; float rad = 0.42f, h = 0.5f;
            switch (kind)
            {
                case "oak": rad = 0.6f; h = 0.6f; wood = C("#b8925a"); leaf = OakLeaf; break;
                case "willow": rad = 0.45f; h = 0.45f; wood = C("#d8c098"); leaf = WillowLeaf; break;
                case "maple": rad = 0.4f; bark = DarkBark; wood = C("#d8a878"); leaf = MapleLeaf; break;
                case "elder": rad = 0.7f; h = 0.75f; bark = DarkBark; wood = C("#8a5a4a"); leaf = C("#2f5a4a"); break;
                case "spiritbark": rad = 0.5f; h = 0.6f; bark = C("#d8dce8"); wood = C("#e8e4f8"); leaf = C("#8a9ae8"); break;
            }
            if (Model(b, "stump", Vector3.zero, (seed & 0xff) * 1.41f, new Vector3(rad, h, rad), z => z == "bark" ? bark : z == "wood" ? wood : (Color?)null))
            {
                for (int i = 0; i < 6; i++)
                    b.Sphere(new Vector3((float)(r.NextDouble() - 0.5) * 2.2f, 0.02f, (float)(r.NextDouble() - 0.5) * 2.2f), new Vector3(0.12f, 0.02f, 0.09f), 2, 5, MeshKit.Vary(leaf, r, 0.1f));
                return;
            }
            b.Cylinder(Vector3.zero, rad, rad * 0.9f, h, 8, bark, true, wood);
            b.Cylinder(new Vector3(0, h, 0), rad * 0.45f, rad * 0.45f, 0.005f, 8, Color.Lerp(wood, Color.black, 0.2f), true, Color.Lerp(wood, Color.black, 0.2f));   // growth rings
            for (int i = 0; i < 3; i++)
            {
                float a = i * 2.1f + (float)r.NextDouble();
                var old = b.M; b.M = old * Matrix4x4.TRS(new Vector3(Mathf.Cos(a) * rad, 0.08f, Mathf.Sin(a) * rad), Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0), Vector3.one);
                b.Box(new Vector3(0.2f, 0, 0), new Vector3(0.4f, 0.14f, 0.16f), bark); b.M = old;   // roots
            }
            if (kind == "spiritbark") for (int i = 0; i < 4; i++) b.Box(new Vector3(0, 0.1f + i * 0.12f, rad * 0.95f), new Vector3(0.14f, 0.03f, 0.02f), C("#3a3a48"));   // dark bands on pale bark
            for (int i = 0; i < 6; i++)
                b.Sphere(new Vector3((float)(r.NextDouble() - 0.5) * 2.2f, 0.02f, (float)(r.NextDouble() - 0.5) * 2.2f), new Vector3(0.12f, 0.02f, 0.09f), 2, 5, MeshKit.Vary(leaf, r, 0.1f));
        }

        public static void Rock(MeshBuilder b, Color ore, int seed, bool depleted, float scale = 1f)
        {
            var r = new System.Random(seed);
            var stone = MeshKit.Vary(Stone, r, 0.06f);
            float s = scale * (depleted ? 0.7f : 1f);
            Lump(b, new Vector3(0, 0.45f * s, 0), new Vector3(1.3f, 0.95f, 1.15f) * s, seed, stone,
                d => (!depleted && Mathf.PerlinNoise(d.x * 3 + seed % 97, d.z * 3 + d.y * 2) > 0.58f) ? ore : stone * (0.9f + d.y * 0.15f), 0.18f);
        }

        /// <summary>A boulder: one of the faceted rocks from Blender stretched to size (scenery boulders are plainer than ore rocks), coloured per vertex by colorFn
        /// (given the direction from the centre, as on a sphere); a jittered sphere if the models are missing.</summary>
        static void Lump(MeshBuilder b, Vector3 centre, Vector3 rad, int seed, Color col, System.Func<Vector3, Color> colorFn, float jitter, string model = "boulder")
        {
            if (Model(b, model + "_" + ((seed & 0x7fffffff) % 3), centre, (seed & 0xff) * 1.41f, rad, null, (p, c) => colorFn(p.normalized))) return;
            b.Sphere(centre, rad, 5, 8, col, colorFn, jitter, seed);
        }

        /// <summary>
        /// A mining rock that looks like what it gives, not just a grey boulder with coloured patches: copper's orange veins and green
        /// patina, tin's silver nuggets, a wet mound of clay, rust-red iron, a black heap of coal, layered limestone, crystal-topped
        /// quartz, yellow brimstone crust, gold nuggets, green verdite spikes, coloured gem points, glowing emberite cracks, starmetal
        /// glints. Mined out, the same shape is left bare.
        /// </summary>
        public static void OreRock(MeshBuilder b, string product, Color ore, int seed, bool depleted, float keep = 1f)
        {
            var r = new System.Random(seed);
            float s = depleted ? 0.75f : 1f;
            int Left(int n) => Mathf.CeilToInt(n * keep);   // a half-mined rock has lost some of its ore
            var centre = new Vector3(0, 0.45f * s, 0);
            var rad = new Vector3(1.3f, 0.95f, 1.15f) * s;
            // a point on the boulder's skin, for nuggets, crystals and spikes
            Vector3 Skin(float yawDeg, float up) { var d = Quaternion.Euler(-up, yawDeg, 0) * Vector3.forward; return centre + Vector3.Scale(d, rad) * 0.8f; }
            void Spike(Vector3 at, Vector3 dir, float w, float h, Color c)
            {
                var old = b.M; var rot = Quaternion.FromToRotation(Vector3.up, dir.normalized);
                b.M = old * Matrix4x4.TRS(at, rot, new Vector3(w, h, w));   // the Blender crystal is radius 1, height 1
                if (!ModelLib.Append(b, "Nature/crystal", z => z == "gem" ? c : (Color?)null)) { b.M = old * Matrix4x4.TRS(at, rot, Vector3.one); b.Cone(Vector3.zero, w, h, 5, c); }
                b.M = old;
            }
            void Nugget(Vector3 at, float size, Color c) => b.Sphere(at, Vector3.one * size, 3, 5, c, null, 0.25f, seed);
            Color Dark(Color c, float k) => Color.Lerp(c, Color.black, k);
            Color Boulder(Color baseCol, Color vein, float veinCut, float scale = 3f)
            {
                Lump(b, centre, rad, seed, baseCol, d => (!depleted && Mathf.PerlinNoise(d.x * scale + seed % 97, d.z * scale + d.y * 2) > veinCut + (1 - keep) * 0.2f) ? vein : baseCol * (0.9f + d.y * 0.15f), 0.18f, "ore_boulder");
                return baseCol;
            }
            switch (product)
            {
                case "copper_ore":   // warm brown stone, bold orange veins, green patina
                    Boulder(C("#7a6a5a"), C("#e07a2a"), 0.48f, 4f);
                    if (!depleted) for (int i = 0; i < Left(5); i++) Nugget(Skin(i * 72 + r.Next(30), 15 + r.Next(40)), 0.12f, i % 2 == 0 ? C("#3fae8c") : C("#e08a3a"));
                    break;
                case "tin_ore":      // pale grey stone studded with bright silver nuggets
                    Boulder(C("#9a9c9e"), C("#b8bcc0"), 0.6f);
                    if (!depleted) for (int i = 0; i < Left(7); i++) Nugget(Skin(i * 51 + r.Next(20), 10 + r.Next(55)), 0.13f + (float)r.NextDouble() * 0.06f, C("#eef2f6"));
                    break;
                case "clay":         // not a rock: a low, smooth, wet mound of red-brown clay with a puddle at its foot
                    b.Sphere(new Vector3(0, 0.1f, 0), new Vector3(1.5f, 0.45f, 1.3f) * s, 5, 10, C("#a0603a"), d => d.y > 0.55f ? C("#b8744a") : d.y < 0.1f ? C("#7a4428") : C("#9a5a36"), 0.06f, seed);
                    if (!depleted)
                    {
                        b.Sphere(new Vector3(-0.35f, 0.42f, 0.1f), new Vector3(0.5f, 0.25f, 0.45f), 4, 8, C("#c07a50"), null, 0.04f, seed + 1);
                        b.Cylinder(new Vector3(1.15f, 0.02f, 0.55f), 0.55f, 0.55f, 0.03f, 10, C("#6a7a84"), true, C("#7a8e9a"));   // puddle
                        b.Box(new Vector3(0.5f, 0.38f, -0.4f), new Vector3(0.3f, 0.06f, 0.06f), C("#7a4428"));   // a scoop mark
                    }
                    break;
                case "iron_ore":     // dark, rust-streaked rock with heavy grey metal lumps
                    Boulder(C("#463a36"), C("#7a2e1c"), 0.56f, 4.5f);
                    if (!depleted) for (int i = 0; i < Left(5); i++) b.Box(Skin(i * 72 + r.Next(30), 20 + r.Next(40)), Vector3.one * (0.26f + (float)r.NextDouble() * 0.1f), C("#3c3e46"), C("#6a6e78"));
                    break;
                case "coal":         // a black, blocky heap
                    for (int i = 0; i < (depleted ? 3 : Left(7)); i++)
                    {
                        var old = b.M;
                        b.M = old * Matrix4x4.TRS(new Vector3((float)(r.NextDouble() - 0.5) * 1.6f, 0.25f + (float)r.NextDouble() * 0.35f + (i == 0 ? 0.4f : 0), (float)(r.NextDouble() - 0.5) * 1.4f) * s,
                                                  Quaternion.Euler(r.Next(40) - 20, r.Next(360), r.Next(40) - 20), Vector3.one * s);
                        float k = 0.55f + (float)r.NextDouble() * 0.4f;
                        b.Box(Vector3.zero, new Vector3(k, k * 0.75f, k * 0.9f), depleted ? C("#4a4846") : i % 3 == 0 ? C("#1e1e1e") : C("#0c0c0c"), depleted ? C("#555350") : C("#202022"));
                        b.M = old;
                    }
                    break;
                case "limestone":    // stacked pale slabs
                    for (int i = 0; i < (depleted ? 2 : Left(4)); i++)
                    {
                        var old = b.M;
                        b.M = old * Matrix4x4.TRS(new Vector3((float)(r.NextDouble() - 0.5) * 0.3f, 0.18f + i * 0.34f, (float)(r.NextDouble() - 0.5) * 0.3f), Quaternion.Euler(0, r.Next(30) - 15, 0), Vector3.one);
                        b.Box(Vector3.zero, new Vector3(2.2f - i * 0.35f, 0.34f, 1.7f - i * 0.25f), i % 2 == 0 ? C("#e0d8c0") : C("#cfc5a8"), C("#ece6d4"));
                        b.M = old;
                    }
                    break;
                case "spirit_quartz": // grey rock crowned with clear pale-blue crystals
                    Boulder(C("#86888c"), C("#b8d8ec"), 0.7f);
                    if (!depleted) for (int i = 0; i < Left(6); i++) { var at = Skin(i * 60 + r.Next(25), 35 + r.Next(40)); Spike(at, at - centre + Vector3.up, 0.13f, 0.6f + (float)r.NextDouble() * 0.4f, i % 2 == 0 ? C("#d8eefa") : C("#a8d0ee")); }
                    break;
                case "brimstone":    // dark rock under a crust of yellow sulphur
                    Boulder(C("#5a5048"), C("#e8c820"), 0.45f, 3.5f);
                    if (!depleted) for (int i = 0; i < Left(6); i++) Nugget(Skin(i * 60 + r.Next(30), 30 + r.Next(45)), 0.18f, C("#f0d830"));
                    break;
                case "gold_ore":     // pale rock with gleaming gold nuggets
                    Boulder(C("#a89c88"), C("#e8c040"), 0.62f, 4f);
                    if (!depleted) for (int i = 0; i < Left(6); i++) Nugget(Skin(i * 60 + r.Next(30), 15 + r.Next(50)), 0.15f, i % 2 == 0 ? C("#ffd84a") : C("#e8b030"));
                    break;
                case "verdite_ore":  // dark rock bristling with green spikes
                    Boulder(C("#3e4440"), C("#2e8b57"), 0.6f);
                    if (!depleted) for (int i = 0; i < Left(7); i++) { var at = Skin(i * 51 + r.Next(25), 10 + r.Next(60)); Spike(at, at - centre, 0.12f, 0.45f + (float)r.NextDouble() * 0.3f, i % 2 == 0 ? C("#3ad07a") : C("#2e9a5e")); }
                    break;
                case "sapphire": case "ruby": case "diamond":   // gem rocks: coloured points poking out
                    bool deep = product != "sapphire";
                    Boulder(deep ? C("#3a3640") : C("#7a7480"), deep ? C("#5a5068") : C("#9a3ad0"), 0.62f);
                    var gems = deep ? new[] { C("#f4faff"), C("#e0304a"), C("#d8f0ff") } : new[] { C("#3a6aff"), C("#2ec46a"), C("#e0304a") };
                    if (!depleted) for (int i = 0; i < Left(8); i++) { var at = Skin(i * 45 + r.Next(20), 10 + r.Next(60)); Spike(at, at - centre, 0.16f, 0.46f, gems[i % 3]); }
                    break;
                case "emberite_ore": // black basalt split by glowing orange cracks
                    Boulder(C("#2a2422"), C("#ff6a1a"), 0.6f, 6f);
                    if (!depleted) for (int i = 0; i < Left(4); i++) Nugget(Skin(i * 90 + r.Next(40), 20 + r.Next(40)), 0.12f, C("#ffb04a"));
                    break;
                case "starmetal_ore": // deep blue-black rock with pale blue glints
                    Boulder(C("#262a3e"), C("#3a4468"), 0.55f);
                    if (!depleted) for (int i = 0; i < Left(9); i++) { var at = Skin(i * 40 + r.Next(20), 5 + r.Next(70)); Spike(at, at - centre, 0.1f, 0.32f, C("#c8dcff")); }
                    break;
                default:
                    Rock(b, ore, seed, depleted);
                    break;
            }
        }

        public static void Bush(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            var leaf = MeshKit.Vary(C("#4a8a38"), r, 0.12f);
            if (Model(b, "bush_" + ((seed >> 2) & 1), Vector3.zero, (seed & 0xff) * 1.41f, Vector3.one, z => z == "leaf" ? leaf : z == "leaf2" ? C("#c0304a") : (Color?)null)) return;
            b.Sphere(new Vector3(0, 0.45f, 0), new Vector3(0.9f, 0.6f, 0.9f), 4, 7, leaf, null, 0.15f, seed);
        }

        public static void Flowers(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            var cols = new[] { C("#e8d44d"), C("#e05a7a"), C("#f2f2f2"), C("#9b6ad6") };
            for (int i = 0; i < 5; i++)
            {
                var p = new Vector3((float)(r.NextDouble() - 0.5) * 1.5f, 0.15f, (float)(r.NextDouble() - 0.5) * 1.5f);
                b.Box(p, new Vector3(0.14f, 0.3f, 0.14f), cols[r.Next(cols.Length)]);
            }
        }

        /// <summary>Appends a building part modelled in Blender (Tools/Blender/buildings.py), stretched by scale.</summary>
        public static bool Building(MeshBuilder b, string name, Vector3 at, float yaw, Vector3 scale, System.Func<string, Color?> zone = null)
        {
            var old = b.M;
            b.M = old * Matrix4x4.TRS(at, Quaternion.Euler(0, yaw, 0), scale);
            bool ok = ModelLib.Append(b, "Buildings/" + name, zone);
            b.M = old;
            return ok;
        }

        static readonly Color[] DoorColours = { C("#6a4a2a"), C("#3d5a3a"), C("#7a2e26"), C("#2e4a6a"), C("#5a3d26"), C("#4a4a50") };
        static readonly Color[] ShutterColours = { C("#3d6a4a"), C("#2e4a6a"), C("#7a2e26"), C("#6a6a62"), C("#8a6a3a"), C("#5a3d26") };

        /// <summary>The roof part and colour zones for a roof colour: thatch, slate, or clay tiles in that colour.</summary>
        public static string RoofPart(Color roof) => roof == Thatch ? "roof_thatch" : roof == RoofSlate ? "roof_slate" : "roof_tile";

        /// <summary>A pitched roof modelled in Blender over a w x d box whose walls end at height top (ridge along x).
        /// Fills the gable ends with the wall colour (with timbers if timber), under the roof.</summary>
        public static bool PitchedRoof(MeshBuilder b, float top, float w, float d, float rh, float oh, Color roof, Color wall, bool timber)
        {
            string part = RoofPart(roof);
            if (!Building(b, part, new Vector3(0, top, 0), 0, new Vector3(w + 2 * oh, rh, d + 2 * oh), z => z == "timber" ? Timber : z == "roof" ? roof : (Color?)null)) return false;
            // the gable walls: up to the roof's underside, which runs from the eave to just under the ridge
            float thick = part == "roof_thatch" ? 0.12f : part == "roof_slate" ? 0.06f : 0.07f, eave = part == "roof_thatch" ? 0.07f : 0.035f;
            float half = d / 2 + oh, under = (1 - thick) * rh, atWall = Mathf.Max(0, -eave * rh + oh / half * (under + eave * rh));
            foreach (var sx in new[] { -1f, 1f })
            {
                float x = sx * w / 2;
                var p0 = new Vector3(x, top - 0.01f, -d / 2); var p1 = new Vector3(x, top - 0.01f, d / 2);
                var p2 = new Vector3(x, top + atWall, d / 2); var p3 = new Vector3(x, top + under, 0); var p4 = new Vector3(x, top + atWall, -d / 2);
                var g = wall * 0.94f; g.a = 1;
                if (sx > 0) { b.Tri(p0, p3, p1, g); b.Tri(p1, p3, p2, g); b.Tri(p0, p4, p3, g); }
                else { b.Tri(p0, p1, p3, g); b.Tri(p1, p2, p3, g); b.Tri(p0, p3, p4, g); }
                if (timber)
                {
                    b.Box(new Vector3(x + sx * 0.04f, top + under / 2, 0), new Vector3(0.12f, under, 0.22f), Timber);   // king post
                    var old = b.M;
                    foreach (var sz in new[] { -1f, 1f })   // two struts from the tie beam to the king post
                    {
                        var a = new Vector3(x + sx * 0.04f, top + 0.1f, sz * d * 0.32f); var c = new Vector3(x + sx * 0.04f, top + under * 0.62f, 0);
                        var mid = (a + c) / 2; var dir = c - a;
                        b.M = old * Matrix4x4.TRS(mid, Quaternion.LookRotation(dir.normalized, Vector3.right), Vector3.one);
                        b.Box(Vector3.zero, new Vector3(0.12f, 0.18f, dir.magnitude), Timber);
                    }
                    b.M = old;
                }
            }
            return true;
        }

        /// <summary>A house built from the Blender parts: plinth, walls (timber-framed, or stone with quoins), a tiled,
        /// slated or thatched roof, a planked door, shuttered windows (a storey of them more when it's tall), a chimney.</summary>
        static bool HouseModel(MeshBuilder b, float w, float d, float h, Color wall, Color roof, int seed, bool timber)
        {
            if (!ModelLib.Has("Buildings/" + RoofPart(roof))) return false;
            var r = new System.Random(seed);
            float top = 0.6f + h, oh = 0.45f, rh = h * 0.65f;
            b.Box(new Vector3(0, -0.9f, 0), new Vector3(w + 0.4f, 3f, d + 0.4f), Stone);
            b.Box(new Vector3(0, 0.6f + h / 2, 0), new Vector3(w, h, d), wall);
            if (timber)
            {
                foreach (var x in new[] { -w / 2, w / 2 }) foreach (var z in new[] { -d / 2, d / 2 })
                        b.Box(new Vector3(x, 0.6f + h / 2, z), new Vector3(0.3f, h, 0.3f), Timber);
                b.Box(new Vector3(0, 0.7f, 0), new Vector3(w + 0.1f, 0.2f, d + 0.1f), Timber);              // sill beam
                b.Box(new Vector3(0, top - 0.1f, 0), new Vector3(w + 0.1f, 0.2f, d + 0.1f), Timber);        // wall plate
                if (h >= 4f) b.Box(new Vector3(0, 0.6f + h * 0.52f, 0), new Vector3(w + 0.08f, 0.2f, d + 0.08f), Timber);   // floor beam
                var old = b.M;
                foreach (var z in new[] { d / 2 + 0.03f, -d / 2 - 0.03f })   // corner braces on the front and back
                    foreach (var sx in new[] { -1f, 1f })
                    {
                        float hb = h >= 4f ? h * 0.52f - 0.1f : h - 0.3f;
                        var a = new Vector3(sx * (w / 2 - 0.15f), 0.8f, z); var c = new Vector3(sx * (w / 2 - 0.15f - Mathf.Min(1.1f, w * 0.12f)), 0.6f + hb, z);
                        var dir = c - a;
                        b.M = old * Matrix4x4.TRS((a + c) / 2, Quaternion.LookRotation(dir.normalized, Vector3.forward), Vector3.one);
                        b.Box(Vector3.zero, new Vector3(0.16f, 0.08f, dir.magnitude), Timber);
                    }
                b.M = old;
            }
            else   // stone: paler quoins up the corners
            {
                var q = wall * 1.12f; q.a = 1;
                foreach (var x in new[] { -w / 2, w / 2 }) foreach (var z in new[] { -d / 2, d / 2 })
                        for (float y = 0.85f; y < top - 0.3f; y += 0.9f)
                            b.Box(new Vector3(x, y, z), (((int)(y / 0.9f)) % 2 == 0) ? new Vector3(0.62f, 0.4f, 0.36f) : new Vector3(0.36f, 0.4f, 0.62f), q);
            }
            PitchedRoof(b, top, w, d, rh, oh, roof, wall, timber);
            // the door and windows face +z (the builder turns houses to face the square)
            var doorC = DoorColours[r.Next(DoorColours.Length)]; var shutC = ShutterColours[r.Next(ShutterColours.Length)];
            System.Func<string, Color?> fit = z => z == "door" ? doorC : z == "shutter" ? shutC : z == "timber" ? Timber : z == "roof" ? roof : (Color?)null;
            Building(b, w >= 7.5f && r.NextDouble() < 0.6 ? "door_hood" : "door_plain", new Vector3(0, 0.6f, d / 2), 0, Vector3.one, fit);
            bool tall = h >= 4f, boxes = r.NextDouble() < 0.45;
            float yLow = tall ? 0.6f + 1.55f : 0.6f + Mathf.Min(1.65f, h * 0.55f), yHigh = top - 1.05f;
            float room = w / 2 - 1.3f;                                   // from beside the door to the corner
            bool shutters = room >= 2.0f;
            int k = Mathf.Max(1, Mathf.FloorToInt(room / (shutters ? 2.4f : 1.6f)));
            for (int i = 0; i < k; i++)
                foreach (var sx in new[] { -1f, 1f })
                {
                    float x = sx * Mathf.Min(1.3f + (i + 0.5f) * room / k, w / 2 - (shutters ? 1.3f : 0.75f));
                    Building(b, shutters ? (boxes ? "window_box" : "window") : "window_plain", new Vector3(x, yLow, d / 2), 0, Vector3.one, fit);
                    if (tall) Building(b, shutters ? "window" : "window_plain", new Vector3(x, yHigh, d / 2), 0, Vector3.one, fit);
                }
            if (tall) Building(b, "window_plain", new Vector3(0, yHigh, d / 2), 0, Vector3.one, fit);
            foreach (var sx in new[] { -1f, 1f })
            {
                Building(b, "window_plain", new Vector3(sx * w / 2, yLow, 0), sx * 90, Vector3.one, fit);
                if (tall) Building(b, "window_plain", new Vector3(sx * w / 2, yHigh, 0), sx * 90, Vector3.one, fit);
            }
            Building(b, "window_plain", new Vector3(-w * 0.2f, yLow, -d / 2), 180, Vector3.one, fit);
            if (r.NextDouble() < 0.7)
            {
                float cz = -d * 0.15f, surf = top + rh * (1 - Mathf.Abs(cz) / (d / 2 + oh));
                Building(b, "chimney", new Vector3(w * 0.28f, surf - 0.5f, cz), 0, Vector3.one, z => z == "chimney" ? DarkStone : (Color?)null);
            }
            return true;
        }

        public static void House(MeshBuilder b, float w, float d, float h, Color wall, Color roof, int seed, bool timber = true)
        {
            if (HouseModel(b, w, d, h, wall, roof, seed, timber)) return;
            var r = new System.Random(seed);
            b.Box(new Vector3(0, -0.9f, 0), new Vector3(w + 0.4f, 3f, d + 0.4f), Stone);     // foundation, deep enough to meet the ground on a slope
            b.Box(new Vector3(0, 0.6f + h / 2, 0), new Vector3(w, h, d), wall);
            if (timber)
            {
                foreach (var x in new[] { -w / 2, w / 2 }) foreach (var z in new[] { -d / 2, d / 2 })
                        b.Box(new Vector3(x, 0.6f + h / 2, z), new Vector3(0.3f, h, 0.3f), Timber);
                b.Box(new Vector3(0, 0.6f + h * 0.55f, d / 2 + 0.02f), new Vector3(w, 0.22f, 0.12f), Timber);
                b.Box(new Vector3(0, 0.6f + h * 0.55f, -d / 2 - 0.02f), new Vector3(w, 0.22f, 0.12f), Timber);
            }
            // door faces +z (the builder rotates houses to face the square)
            b.Box(new Vector3(0, 0.6f + 1.05f, d / 2 + 0.05f), new Vector3(1.3f, 2.1f, 0.15f), C("#4a2f1c"));
            b.Box(new Vector3(0, 0.6f + 2.2f, d / 2 + 0.08f), new Vector3(1.6f, 0.15f, 0.2f), Timber);
            for (int i = -1; i <= 1; i += 2)
            {
                b.Box(new Vector3(i * w * 0.3f, 0.6f + h * 0.6f, d / 2 + 0.05f), new Vector3(0.9f, 0.8f, 0.1f), Glass);
                b.Box(new Vector3(i * w * 0.3f, 0.6f + h * 0.6f - 0.45f, d / 2 + 0.1f), new Vector3(1.1f, 0.12f, 0.2f), Timber);
                b.Box(new Vector3(w / 2 + 0.05f, 0.6f + h * 0.6f, i * d * 0.25f), new Vector3(0.1f, 0.8f, 0.8f), Glass);
            }
            b.Roof(new Vector3(0, 0.6f + h, 0), w, d, h * 0.65f, 0.45f, roof);
            if (r.NextDouble() < 0.7) b.Box(new Vector3(w * 0.28f, 0.6f + h + h * 0.55f, -d * 0.15f), new Vector3(0.6f, 1.6f, 0.6f), DarkStone);
        }

        public static void Bank(MeshBuilder b, float w, float d)
        {
            var stone = C("#cfc8b8");
            b.Box(new Vector3(0, -0.8f, 0), new Vector3(w + 1, 3.2f, d + 1.4f), Stone);
            b.Box(new Vector3(0, 0.8f + 2.6f, -0.5f), new Vector3(w, 5.2f, d - 1f), stone);
            for (int i = 0; i < 4; i++)
                b.Cylinder(new Vector3(-w / 2 + 1 + i * (w - 2) / 3f, 0.8f, d / 2), 0.38f, 0.34f, 4.6f, 10, C("#ece6d8"));
            b.Box(new Vector3(0, 5.6f, 0), new Vector3(w + 0.8f, 0.6f, d + 0.6f), stone);
            b.Roof(new Vector3(0, 5.9f, 0), w, d, 1.4f, 0.2f, RoofSlate);
            b.Box(new Vector3(0, 2.0f, d / 2 - 1.2f), new Vector3(1.8f, 2.4f, 0.2f), C("#3a2a1a"));
            b.Box(new Vector3(0, 4.9f, d / 2 + 0.05f), new Vector3(3.6f, 0.7f, 0.1f), Gold);
        }

        public static void Hall(MeshBuilder b, float w, float d)
        {
            b.Box(new Vector3(0, -0.9f, 0), new Vector3(w + 0.6f, 3f, d + 0.6f), Stone);
            b.Box(new Vector3(0, 0.6f + 2.8f, 0), new Vector3(w, 5.6f, d), C("#d8c9a6"));
            foreach (var x in new[] { -w / 2, -w / 6, w / 6, w / 2 }) b.Box(new Vector3(x, 3.4f, d / 2), new Vector3(0.5f, 5.6f, 0.5f), Timber);
            b.Roof(new Vector3(0, 6.2f, 0), w, d, 3.2f, 0.6f, RoofBlue);
            for (int i = 0; i < 4; i++)
            {
                var col = i % 2 == 0 ? Cloth : C("#2c5a8c");
                b.Box(new Vector3(-w / 2 + 1.6f + i * (w - 3.2f) / 3f, 4.3f, d / 2 + 0.1f), new Vector3(1.1f, 2.6f, 0.08f), col);
            }
            b.Box(new Vector3(0, 1.8f, d / 2 + 0.05f), new Vector3(3f, 2.4f, 0.12f), C("#3a2a1a"));
            b.Box(new Vector3(0, 3.5f, d / 2 + 1.4f), new Vector3(w * 0.7f, 0.12f, 2.8f), C("#c9a45c"));   // awning
        }

        public static void Shed(MeshBuilder b, float w, float d)
        {
            foreach (var x in new[] { -w / 2, w / 2 }) foreach (var z in new[] { -d / 2, d / 2 })
                    b.Box(new Vector3(x, 1.9f, z), new Vector3(0.35f, 3.8f, 0.35f), Timber);
            b.Box(new Vector3(0, 1.9f, -d / 2), new Vector3(w, 3.8f, 0.3f), C("#7d6a55"));
            b.Roof(new Vector3(0, 3.8f, 0), w, d, 1.8f, 0.5f, Thatch);
        }

        public static void Furnace(MeshBuilder b)
        {
            if (Model(b, "furnace", Vector3.zero, 0, Vector3.one, null)) return;
            b.Box(new Vector3(0, 1.1f, 0), new Vector3(2.0f, 2.2f, 1.8f), DarkStone);
            b.Cylinder(new Vector3(0, 2.2f, -0.2f), 0.6f, 0.45f, 1.6f, 8, DarkStone);
            b.Box(new Vector3(0, 0.9f, 0.91f), new Vector3(0.9f, 0.7f, 0.05f), C("#ff7a1f"));
        }

        public static void Anvil(MeshBuilder b)
        {
            if (Model(b, "anvil", Vector3.zero, 0, Vector3.one, null)) return;
            b.Box(new Vector3(0, 0.35f, 0), new Vector3(0.7f, 0.7f, 0.7f), C("#5b4636"));
            b.Box(new Vector3(0, 0.85f, 0), new Vector3(1.2f, 0.3f, 0.45f), C("#3d3f44"));
            b.Box(new Vector3(0.65f, 0.9f, 0), new Vector3(0.4f, 0.18f, 0.25f), C("#3d3f44"));
        }

        public static void Range(MeshBuilder b)
        {
            if (Model(b, "range", Vector3.zero, 0, Vector3.one, null)) return;
            b.Box(new Vector3(0, 0.6f, 0), new Vector3(1.8f, 1.2f, 1.1f), C("#5d5a55"));
            b.Box(new Vector3(0, 0.55f, 0.56f), new Vector3(0.8f, 0.45f, 0.04f), C("#ff8a2a"));
            b.Cylinder(new Vector3(0.5f, 1.2f, -0.2f), 0.22f, 0.22f, 1.8f, 6, DarkStone);
            b.Cylinder(new Vector3(-0.3f, 1.2f, 0.1f), 0.3f, 0.28f, 0.35f, 8, C("#2e2e2e"));
        }

        public static void TanningRack(MeshBuilder b)
        {
            b.Box(new Vector3(-0.9f, 1, 0), new Vector3(0.15f, 2, 0.15f), Timber);
            b.Box(new Vector3(0.9f, 1, 0), new Vector3(0.15f, 2, 0.15f), Timber);
            b.Box(new Vector3(0, 1.9f, 0), new Vector3(2f, 0.12f, 0.12f), Timber);
            b.Box(new Vector3(0, 1.2f, 0), new Vector3(1.5f, 1.2f, 0.05f), C("#c9a27c"));
            b.Cylinder(new Vector3(0, 0, 1.2f), 0.55f, 0.6f, 0.9f, 10, C("#6b4a2f"), true, C("#6b5a3a"));
        }

        public static void Counter(MeshBuilder b, float w, Color top)
        {
            b.Box(new Vector3(0, 0.5f, 0), new Vector3(w, 1f, 0.8f), Timber, top);
        }

        public static void Stall(MeshBuilder b, Color cloth, int seed)
        {
            var r = new System.Random(seed);
            b.Box(new Vector3(0, 0.5f, 0), new Vector3(2.6f, 1, 1.1f), Timber);
            foreach (var x in new[] { -1.25f, 1.25f }) b.Box(new Vector3(x, 1.4f, -0.45f), new Vector3(0.12f, 2.8f, 0.12f), Timber);
            b.Box(new Vector3(0, 2.8f, 0), new Vector3(2.9f, 0.1f, 1.6f), cloth);
            for (int i = 0; i < 5; i++) b.Box(new Vector3(-1f + i * 0.5f, 1.1f, 0.1f), Vector3.one * 0.25f, MeshKit.Vary(C("#c8a050"), r, 0.4f));
        }

        /// <summary>
        /// A thieving stall that shows what it sells: loaves and cakes on a baker's stall, bolts and drapes of cloth on a silk stall,
        /// gems on stands on a jeweller's velvet. A sign above the counter says the same. Emptied (just robbed), the counter is bare.
        /// </summary>
        public static void ThiefStall(MeshBuilder b, System.Collections.Generic.IList<string> goods, Color cloth, int seed, bool stocked)
        {
            var r = new System.Random(seed);
            string kind = goods.Contains("bread") || goods.Contains("cake") ? "bakery" : goods.Contains("silk") ? "silk"
                        : goods.Contains("sapphire") || goods.Contains("ruby") || goods.Contains("emerald") ? "gems" : "other";
            var cream = C("#efe6d0");
            Color top = kind == "gems" ? C("#3a1f4a") : kind == "silk" ? C("#d8d0e0") : C("#a07a4a");
            if (goods.Contains("coins"))
            {
                // a treasure chest, lid flung open: gold heaped inside until it's robbed. A city strongbox is iron-clad with brass.
                bool strong = goods.Contains("diamond");
                System.Func<string, Color?> cz = z => z == "wood" ? (strong ? C("#4a4c52") : cloth) : z == "band" ? (strong ? C("#b08a3a") : (Color?)null) : null;
                if (Farm(b, "chest", Vector3.zero, 0, strong ? 1.1f : 1f, cz)) { if (stocked) Farm(b, "chest_loot", Vector3.zero, 0, strong ? 1.1f : 1f); return; }
            }
            else if (Farm(b, "stall", Vector3.zero, 0, 1f, z => z == "cloth" ? cloth : z == "top" ? top : z == "trim" && kind == "gems" ? Gold : (Color?)null))
            {
                SignPicture(b, kind, new Vector3(0, 2.18f, 0.65f));
                if (stocked) Farm(b, "goods_" + (kind == "other" ? "spice" : kind), Vector3.zero, 0);
                return;
            }
            b.Box(new Vector3(0, 0.5f, 0), new Vector3(2.6f, 1, 1.1f), Timber, top);                       // counter
            b.Box(new Vector3(0, 0.98f, 0.56f), new Vector3(2.62f, 0.06f, 0.02f), kind == "gems" ? Gold : Timber);   // front trim
            foreach (var x in new[] { -1.25f, 1.25f })
            {
                b.Box(new Vector3(x, 1.4f, -0.45f), new Vector3(0.12f, 2.8f, 0.12f), Timber);
                b.Box(new Vector3(x, 1.25f, 0.5f), new Vector3(0.1f, 2.5f, 0.1f), Timber);
            }
            // striped awning, sloping down to the front
            var old = b.M;
            b.M = old * Matrix4x4.TRS(new Vector3(0, 2.68f, 0.05f), Quaternion.Euler(-14, 0, 0), Vector3.one);
            for (int i = 0; i < 6; i++) b.Box(new Vector3(-1.21f + i * 0.484f, 0, 0), new Vector3(0.484f, 0.08f, 1.7f), i % 2 == 0 ? cloth : cream);
            for (int i = 0; i < 6; i++) b.Box(new Vector3(-1.21f + i * 0.484f, -0.12f, 0.83f), new Vector3(0.44f, 0.22f, 0.03f), i % 2 == 0 ? cloth : cream);   // valance
            b.M = old;
            // hanging sign with a picture of the goods
            b.Box(new Vector3(0, 2.18f, 0.6f), new Vector3(0.95f, 0.5f, 0.06f), C("#5a3d22"));
            b.Box(new Vector3(-0.3f, 2.5f, 0.6f), new Vector3(0.03f, 0.2f, 0.03f), C("#2e2e30"));
            b.Box(new Vector3(0.3f, 2.5f, 0.6f), new Vector3(0.03f, 0.2f, 0.03f), C("#2e2e30"));
            SignPicture(b, kind, new Vector3(0, 2.18f, 0.65f));
            if (!stocked) return;
            switch (kind)
            {
                case "bakery":
                    for (int i = 0; i < 5; i++)   // loaves along the front
                    {
                        var lp = new Vector3(-0.95f + i * 0.47f, 1.1f, 0.22f);
                        b.Sphere(lp, new Vector3(0.2f, 0.11f, 0.12f), 4, 8, MeshKit.Vary(C("#b8782e"), r, 0.15f));
                        b.Box(lp + new Vector3(0, 0.09f, 0), new Vector3(0.02f, 0.03f, 0.16f), C("#e8c890"));
                    }
                    for (int i = 0; i < 3; i++)   // cakes at the back, iced, a cherry on top
                    {
                        var cp = new Vector3(-0.7f + i * 0.7f, 1.0f, -0.25f);
                        b.Cylinder(cp, 0.2f, 0.2f, 0.18f, 10, C("#f2e6c8"), true, i == 1 ? C("#7a4a2a") : C("#f0a0b8"));
                        b.Sphere(cp + new Vector3(0, 0.22f, 0), Vector3.one * 0.045f, 3, 5, C("#c0202a"));
                    }
                    b.Cylinder(new Vector3(1.05f, 1.0f, -0.25f), 0.18f, 0.22f, 0.2f, 8, C("#8a6a3a"));   // basket of rolls
                    for (int i = 0; i < 3; i++) b.Sphere(new Vector3(1.0f + i * 0.05f, 1.22f, -0.3f + i * 0.06f), Vector3.one * 0.08f, 3, 6, C("#c88a3e"));
                    break;
                case "silk":
                    var bolt = new[] { "#b85ac8", "#3aa8a8", "#e07a9a", "#e8c050", "#6a7ad8" };
                    var ob = b.M;
                    for (int i = 0; i < 5; i++)   // bolts of cloth lying on the counter
                    {
                        b.M = ob * Matrix4x4.TRS(new Vector3(-1.0f + i * 0.5f, 1.12f, 0.1f), Quaternion.Euler(90, 0, 0), Vector3.one);
                        b.Cylinder(new Vector3(0, -0.4f, 0), 0.12f, 0.12f, 0.8f, 8, C(bolt[i]), true, C("#f0ecf4"));
                        b.M = ob;
                    }
                    b.Box(new Vector3(0, 2.2f, -0.45f), new Vector3(2.5f, 0.05f, 0.05f), Timber);   // rail with drapes behind
                    for (int i = 0; i < 6; i++)
                    {
                        float x = -1.05f + i * 0.42f;
                        b.Box(new Vector3(x, 1.65f, -0.42f + (i % 2) * 0.04f), new Vector3(0.36f, 1.1f, 0.03f), C(bolt[(i + 2) % bolt.Length]));
                    }
                    break;
                case "gems":
                    var gem = new[] { "#3a6aff", "#2ec46a", "#e0304a" };
                    for (int i = 0; i < 6; i++)   // gems on little gold stands
                    {
                        var sp = new Vector3(-1.0f + i * 0.4f, 1.0f, 0.15f - (i % 2) * 0.3f);
                        b.Cylinder(sp, 0.08f, 0.05f, 0.14f, 6, Gold);
                        var gg = b.M;
                        b.M = gg * Matrix4x4.TRS(sp + new Vector3(0, 0.3f, 0), Quaternion.identity, Vector3.one);
                        b.Cone(Vector3.zero, 0.15f, 0.17f, 6, C(gem[i % 3]));
                        b.M = gg * Matrix4x4.TRS(sp + new Vector3(0, 0.3f, 0), Quaternion.Euler(180, 0, 0), Vector3.one);
                        b.Cone(Vector3.zero, 0.15f, 0.15f, 6, Color.Lerp(C(gem[i % 3]), Color.black, 0.25f));
                        b.M = gg;
                    }
                    b.Box(new Vector3(1.05f, 1.12f, -0.3f), new Vector3(0.4f, 0.24f, 0.28f), C("#6a4422"));   // strongbox
                    b.Box(new Vector3(1.05f, 1.25f, -0.3f), new Vector3(0.42f, 0.04f, 0.3f), Gold);
                    b.Box(new Vector3(1.05f, 1.12f, -0.155f), new Vector3(0.06f, 0.08f, 0.02f), Gold);
                    break;
                default:
                    for (int i = 0; i < 5; i++) b.Box(new Vector3(-1f + i * 0.5f, 1.1f, 0.1f), Vector3.one * 0.25f, MeshKit.Vary(C("#c8a050"), r, 0.4f));
                    break;
            }
        }

        /// <summary>The picture on a stall's hanging sign: a loaf, a bolt of cloth, a cut gem or a heap of spice.</summary>
        static void SignPicture(MeshBuilder b, string kind, Vector3 face)
        {
            switch (kind)
            {
                case "bakery":
                    b.Sphere(face, new Vector3(0.3f, 0.13f, 0.05f), 4, 8, C("#c88a3e"));
                    for (int i = -1; i <= 1; i++) b.Box(face + new Vector3(i * 0.12f, 0.06f, 0.04f), new Vector3(0.03f, 0.1f, 0.02f), C("#f0d8a0"));
                    break;
                case "silk":
                    b.Box(face + new Vector3(0, 0, 0.02f), new Vector3(0.14f, 0.36f, 0.04f), C("#b85ac8"));
                    b.Box(face + new Vector3(0, 0.17f, 0.03f), new Vector3(0.3f, 0.05f, 0.05f), C("#8a6a4a"));
                    b.Box(face + new Vector3(0, -0.17f, 0.03f), new Vector3(0.3f, 0.05f, 0.05f), C("#8a6a4a"));
                    break;
                case "other":   // a heap of red and gold spice
                    b.Sphere(face + new Vector3(0, -0.04f, 0.03f), new Vector3(0.26f, 0.14f, 0.05f), 4, 8, C("#c8402a"));
                    b.Sphere(face + new Vector3(0.12f, 0.08f, 0.04f), new Vector3(0.1f, 0.06f, 0.04f), 3, 6, C("#e0a830"));
                    break;
                case "gems":
                    var gb = b.M;
                    b.M = gb * Matrix4x4.TRS(face + new Vector3(0, 0, 0.03f), Quaternion.Euler(90, 0, 0), new Vector3(1, 1, 0.3f));
                    b.Cone(Vector3.zero, 0.2f, 0.18f, 6, C("#4a8aff"));
                    b.M = gb * Matrix4x4.TRS(face + new Vector3(0, 0, 0.03f), Quaternion.Euler(-90, 0, 0), new Vector3(1, 1, 0.3f));
                    b.Cone(Vector3.zero, 0.2f, 0.12f, 6, C("#7ab0ff"));
                    b.M = gb;
                    break;
            }
        }

        public static void Fountain(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 3.2f, 3.2f, 0.6f, 16, C("#b8b2a6"), true, C("#4f8fb0"));
            b.Cylinder(new Vector3(0, 0.6f, 0), 0.5f, 0.4f, 1.6f, 10, C("#cfc8b8"));
            b.Cylinder(new Vector3(0, 2.2f, 0), 1.2f, 1.3f, 0.25f, 12, C("#cfc8b8"), true, C("#4f8fb0"));
            b.Sphere(new Vector3(0, 2.8f, 0), new Vector3(0.5f, 0.5f, 0.5f), 5, 8, Gold);
        }

        public static void LampPost(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 0.12f, 0.08f, 3.2f, 6, C("#2e2e30"));
            b.Box(new Vector3(0, 3.35f, 0), new Vector3(0.45f, 0.5f, 0.45f), C("#ffd58a"));
        }

        public static void FencePost(MeshBuilder b, Vector3 foot) =>
            b.Box(foot + Vector3.up * 0.6f, new Vector3(0.18f, 1.2f, 0.18f), Timber);

        public static void FencePanel(MeshBuilder b, Vector3 a, Vector3 c)
        {
            float len = Vector3.Distance(a, c);
            FencePost(b, a);
            var mid = (a + c) / 2; var dir = (c - a).normalized;
            var rot = Quaternion.LookRotation(dir);
            var old = b.M;
            b.M = old * Matrix4x4.TRS(mid, rot, Vector3.one);
            b.Box(new Vector3(0, 0.8f, 0), new Vector3(0.08f, 0.12f, len), C("#7a5a3a"));
            b.Box(new Vector3(0, 0.45f, 0), new Vector3(0.08f, 0.12f, len), C("#7a5a3a"));
            b.M = old;
        }

        public static void Tent(MeshBuilder b, Color col)
        {
            b.Cone(Vector3.zero, 2.2f, 2.8f, 6, col);
            b.Box(new Vector3(0, 2.9f, 0), new Vector3(0.1f, 0.6f, 0.1f), Timber);
        }

        public static void Campfire(MeshBuilder b)
        {
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3;
                b.Box(new Vector3(Mathf.Cos(a) * 0.7f, 0.12f, Mathf.Sin(a) * 0.7f), new Vector3(0.35f, 0.25f, 0.35f), DarkStone);
            }
            b.Cone(new Vector3(0, 0.05f, 0), 0.4f, 0.9f, 6, C("#ff9a2a"));
        }

        public static void Grave(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            b.Box(new Vector3(0, 0.55f, 0), new Vector3(0.8f, 1.1f, 0.2f), MeshKit.Vary(C("#7d7a72"), r));
            b.Box(new Vector3(0, 0.05f, 0.7f), new Vector3(0.9f, 0.1f, 1.4f), C("#5d5a40"));
        }

        public static void Mound(MeshBuilder b, float r)
        {
            b.Sphere(Vector3.zero, new Vector3(r, r * 0.45f, r), 5, 10, C("#5f6b45"), null, 0.06f, (int)(r * 100));
            b.Box(new Vector3(0, 0.8f, r * 0.95f), new Vector3(1.4f, 1.6f, 0.6f), DarkStone);
        }

        public static void StandingStone(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            b.Box(new Vector3(0, 1.5f, 0), new Vector3(0.9f, 3f + (float)r.NextDouble(), 0.6f), MeshKit.Vary(DarkStone, r));
        }

        public static void CaveMouth(MeshBuilder b)
        {
            b.Sphere(new Vector3(0, 1.5f, 0), new Vector3(6f, 4.5f, 4f), 5, 10, DarkStone, null, 0.2f, 3);
            b.Box(new Vector3(0, 1.4f, 3.6f), new Vector3(3.2f, 2.8f, 0.4f), C("#141414"));
            b.Box(new Vector3(-1.7f, 1.4f, 3.7f), new Vector3(0.3f, 3f, 0.3f), Timber);
            b.Box(new Vector3(1.7f, 1.4f, 3.7f), new Vector3(0.3f, 3f, 0.3f), Timber);
            b.Box(new Vector3(0, 2.9f, 3.7f), new Vector3(3.8f, 0.3f, 0.3f), Timber);
        }

        // ---------------- props for the 30-skill roster ----------------
        public static void Wisp(MeshBuilder b, Color col, bool full, int seed)
        {
            var r = new System.Random(seed);
            float s = full ? 1f : 0.45f;
            var c = full ? col : Color.Lerp(col, Color.gray, 0.6f);
            b.Sphere(new Vector3(0, 1.4f, 0), Vector3.one * 0.55f * s, 5, 8, c);
            b.Sphere(new Vector3(0, 1.4f, 0), Vector3.one * 0.85f * s, 5, 8, new Color(c.r, c.g, c.b) * 0.6f + Color.white * 0.4f, null, 0.2f, seed);
            if (!full) return;
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.257f + (float)r.NextDouble();
                b.Sphere(new Vector3(Mathf.Cos(a) * 0.9f, 1.1f + (float)r.NextDouble() * 0.8f, Mathf.Sin(a) * 0.9f), Vector3.one * 0.14f, 3, 5, Color.Lerp(col, Color.white, 0.5f));
            }
        }

        public static void DigSite(MeshBuilder b, Color col, bool full, int seed)
        {
            var r = new System.Random(seed);
            b.Sphere(new Vector3(0, 0.05f, 0), new Vector3(1.6f, full ? 0.55f : 0.25f, 1.4f), 4, 8, C("#7d6244"), null, 0.1f, seed);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI / 2 + 0.4f;
                b.Box(new Vector3(Mathf.Cos(a) * 1.7f, 0.45f, Mathf.Sin(a) * 1.7f), new Vector3(0.08f, 0.9f, 0.08f), Timber);
            }
            if (full) for (int i = 0; i < 3; i++) b.Box(new Vector3((float)(r.NextDouble() - 0.5), 0.55f, (float)(r.NextDouble() - 0.5)), new Vector3(0.25f, 0.12f, 0.18f), col);
        }

        public static void TaskBoard(MeshBuilder b)
        {
            b.Box(new Vector3(-0.9f, 1.1f, 0), new Vector3(0.14f, 2.2f, 0.14f), Timber);
            b.Box(new Vector3(0.9f, 1.1f, 0), new Vector3(0.14f, 2.2f, 0.14f), Timber);
            b.Box(new Vector3(0, 1.5f, 0), new Vector3(2f, 1.2f, 0.1f), C("#8a6a48"));
            for (int i = 0; i < 4; i++) b.Box(new Vector3(-0.6f + i * 0.4f, 1.5f + (i % 2) * 0.2f, -0.07f), new Vector3(0.3f, 0.38f, 0.02f), C("#e8dcc2"));
            b.Box(new Vector3(0, 2.25f, 0), new Vector3(2.3f, 0.14f, 0.4f), RoofRed);
        }

        public static void Workbench(MeshBuilder b, Color top)
        {
            b.Box(new Vector3(0, 0.85f, 0), new Vector3(2f, 0.12f, 0.9f), top);
            foreach (var x in new[] { -0.9f, 0.9f }) foreach (var z in new[] { -0.38f, 0.38f }) b.Box(new Vector3(x, 0.4f, z), new Vector3(0.1f, 0.8f, 0.1f), Timber);
            b.Box(new Vector3(-0.6f, 1.02f, 0), new Vector3(0.3f, 0.22f, 0.25f), C("#5c6470"));
            b.Cylinder(new Vector3(0.5f, 0.92f, 0), 0.18f, 0.18f, 0.12f, 8, C("#d0a040"));
        }

        public static void Sawmill(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.8f, 0), new Vector3(2.6f, 0.15f, 1f), Timber);
            foreach (var x in new[] { -1.1f, 1.1f }) b.Box(new Vector3(x, 0.4f, 0), new Vector3(0.15f, 0.8f, 0.9f), Timber);
            var old = b.M; b.M = old * Matrix4x4.TRS(new Vector3(0, 1.1f, 0), Quaternion.Euler(0, 0, 90), Vector3.one);
            b.Cylinder(Vector3.zero, 0.45f, 0.45f, 0.04f, 14, C("#c9d1d8"));
            b.M = old;
            b.Box(new Vector3(0.9f, 1.05f, 0), new Vector3(0.8f, 0.3f, 0.3f), C("#9a7040"));
        }

        public static void BuildSite(MeshBuilder b)
        {
            foreach (var x in new[] { -1.2f, 1.2f }) foreach (var z in new[] { -1f, 1f }) b.Box(new Vector3(x, 1.2f, z), new Vector3(0.16f, 2.4f, 0.16f), Timber);
            b.Box(new Vector3(0, 2.4f, -1f), new Vector3(2.6f, 0.14f, 0.14f), Timber);
            b.Box(new Vector3(0, 2.4f, 1f), new Vector3(2.6f, 0.14f, 0.14f), Timber);
            for (int i = 0; i < 4; i++) b.Box(new Vector3(-0.6f + i * 0.4f, 0.1f + i * 0.12f, 1.6f), new Vector3(2f, 0.12f, 0.3f), C("#b08a5a"));
        }

        public static void Obelisk(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 1f, 1.1f, 0.3f, 8, DarkStone);
            b.Box(new Vector3(0, 1.8f, 0), new Vector3(0.7f, 3.2f, 0.7f), C("#3a4a4a"));
            b.Cone(new Vector3(0, 3.4f, 0), 0.5f, 0.8f, 4, C("#60e0d0"));
            b.Box(new Vector3(0, 2.2f, -0.36f), new Vector3(0.3f, 0.6f, 0.02f), C("#60e0d0"));
        }

        public static void RitualCircle(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 1.6f, 1.6f, 0.03f, 18, C("#2a2030"));
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3;
                b.Box(new Vector3(Mathf.Cos(a) * 1.7f, 0.35f, Mathf.Sin(a) * 1.7f), new Vector3(0.25f, 0.7f, 0.25f), C("#e0dccc"));
                b.Cylinder(new Vector3(Mathf.Cos(a) * 1.7f, 0.7f, Mathf.Sin(a) * 1.7f), 0.06f, 0.04f, 0.25f, 5, C("#b080ff"));
            }
            b.Sphere(new Vector3(0, 0.25f, 0), new Vector3(0.35f, 0.3f, 0.35f), 4, 6, C("#e0dccc"));
        }

        public static void MuseumDisplay(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.5f, 0), new Vector3(0.9f, 1f, 0.9f), Plaster);
            b.Box(new Vector3(0, 1.3f, 0), new Vector3(0.8f, 0.6f, 0.8f), new Color(0.75f, 0.9f, 1f, 1f) * 0.85f);
            b.Sphere(new Vector3(0, 1.25f, 0), Vector3.one * 0.22f, 4, 6, Gold);
        }

        /// <summary>A carved standing stone with a glowing rune band: the waystone network.</summary>
        public static void Waystone(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 1.1f, 1.2f, 0.35f, 8, DarkStone);
            b.Box(new Vector3(0, 1.75f, 0), new Vector3(0.8f, 3f, 0.55f), C("#7d7a86"));
            b.Box(new Vector3(0, 2.4f, 0), new Vector3(0.86f, 0.22f, 0.6f), C("#60e0ff"));
            b.Box(new Vector3(0, 1.6f, 0), new Vector3(0.86f, 0.12f, 0.6f), C("#60e0ff"));
            b.Cone(new Vector3(0, 3.25f, 0), 0.45f, 0.6f, 4, C("#7d7a86"));
        }

        public static void Crystal(MeshBuilder b, int seed, Color? col = null)
        {
            var r = new System.Random(seed);
            for (int i = 0; i < 4; i++)
            {
                var old = b.M;
                b.M = old * Matrix4x4.TRS(new Vector3((float)(r.NextDouble() - 0.5), 0, (float)(r.NextDouble() - 0.5)), Quaternion.Euler((float)(r.NextDouble() - 0.5) * 40, 0, (float)(r.NextDouble() - 0.5) * 40), Vector3.one);
                float h = 1.4f + (float)r.NextDouble();
                var c = col ?? C("#45d08a");
                var at = b.M; b.M = at * Matrix4x4.Scale(new Vector3(0.25f, h, 0.25f));
                bool made = ModelLib.Append(b, "Nature/crystal", z => z == "gem" ? c : (Color?)null);
                b.M = at;
                if (!made) b.Cone(Vector3.zero, 0.25f, h, 5, c);
                b.M = old;
            }
        }

        public static void Tower(MeshBuilder b)
        {
            if (Building(b, "watchtower", Vector3.zero, 0, Vector3.one, z => z == "door" ? C("#3a2a1a") : (Color?)null)) return;
            b.Cylinder(Vector3.zero, 3.6f, 3.2f, 12f, 12, C("#8a8478"), false);
            for (int i = 0; i < 8; i++)
            {
                if (i % 3 == 0) continue;
                float a = i * Mathf.PI / 4;
                b.Box(new Vector3(Mathf.Cos(a) * 3.1f, 12.6f, Mathf.Sin(a) * 3.1f), new Vector3(1.1f, 1.2f, 1.1f), C("#8a8478"));
            }
            b.Box(new Vector3(0, 1.4f, 3.4f), new Vector3(1.4f, 2.8f, 0.5f), C("#1e1e1e"));
        }

        public static void Ruin(MeshBuilder b, int seed)
        {
            var r = new System.Random(seed);
            for (int i = 0; i < 4; i++)
                b.Box(new Vector3(i * 2.2f - 3.3f, (1 + (float)r.NextDouble() * 1.6f) / 2, 0), new Vector3(2.1f, 1 + (float)r.NextDouble() * 1.6f, 0.7f), MeshKit.Vary(Stone, r));
        }

        // ---------------- expansion props ----------------
        public static void Patch(MeshBuilder b, Color crop, bool grown, int seed)
        {
            var r = new System.Random(seed);
            b.Box(new Vector3(0, 0.08f, 0), new Vector3(2.4f, 0.16f, 2.4f), C("#5a3d26"), C("#4a3220"));
            foreach (var x in new[] { -1.25f, 1.25f }) b.Box(new Vector3(x, 0.15f, 0), new Vector3(0.12f, 0.3f, 2.6f), Timber);
            if (!grown) return;
            for (int i = 0; i < 9; i++)
            {
                var p = new Vector3(-0.8f + (i % 3) * 0.8f, 0.16f, -0.8f + (i / 3) * 0.8f);
                b.Box(p + new Vector3(0, 0.25f, 0), new Vector3(0.08f, 0.5f, 0.08f), C("#4f8f3a"));
                b.Sphere(p + new Vector3(0, 0.55f, 0), new Vector3(0.28f, 0.22f, 0.28f), 3, 6, MeshKit.Vary(crop, r, 0.1f));
            }
        }

        public static void Trap(MeshBuilder b, Color col, bool set)
        {
            b.Box(new Vector3(0, 0.2f, 0), new Vector3(0.7f, 0.4f, 0.5f), col * 0.8f);
            if (set) { b.Box(new Vector3(0, 0.45f, 0), new Vector3(0.06f, 0.5f, 0.06f), Timber); b.Box(new Vector3(0, 0.7f, 0.2f), new Vector3(0.5f, 0.04f, 0.04f), C("#d8c8a0")); }
            b.Sphere(new Vector3(0.7f, 0.25f, 0.2f), new Vector3(0.6f, 0.4f, 0.5f), 3, 6, C("#4a8a38"));
        }

        /// <summary>A delve's way in (a doorway into a hillside, or a gatehouse for the gauntlets), or an agility course:
        /// timber obstacles in the village, crags and a rope bridge on the ridges and cliffs, decks in the canopy.</summary>
        public static void Course(MeshBuilder b, Core.Content.ResourceNodeDef def, Color col)
        {
            string id = def.Id;
            bool delve = def.Skill == "delving";
            string part = delve ? (id.Contains("gate") ? "delve_gate" : "delve_mouth")
                        : id.Contains("village") ? "course_village" : id.Contains("canopy") ? "course_canopy" : "course_cliff";
            var flag = Color.Lerp(col, C("#c0392b"), 0.35f);
            System.Func<string, Color?> zone = z => z == "rock" || (delve && z == "stone") ? col : z == "flag" ? flag : (Color?)null;
            if (!Site(b, part, Vector3.zero, 0, 1f, zone)) Course(b);
        }

        public static void Course(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.7f, 0), new Vector3(0.3f, 0.3f, 5f), C("#8a6a4a"));                  // balance log
            foreach (var z in new[] { -2.4f, 2.4f }) b.Box(new Vector3(0, 0.35f, z), new Vector3(0.6f, 0.7f, 0.3f), Timber);
            b.Box(new Vector3(2.2f, 1.2f, 0), new Vector3(0.4f, 2.4f, 2.2f), Stone);                       // climbing wall
            foreach (var z in new[] { -1.1f, -0.4f, 0.3f, 1f }) b.Box(new Vector3(2.0f, 0.6f + (z + 1.1f) * 0.6f, z), new Vector3(0.12f, 0.12f, 0.3f), Timber);
            b.Box(new Vector3(-2.2f, 2f, 0), new Vector3(0.18f, 4f, 0.18f), Timber);                      // rope post
            b.Box(new Vector3(-2.2f, 3.9f, 1.2f), new Vector3(0.12f, 0.12f, 2.4f), Timber);
            b.Box(new Vector3(-2.2f, 2.6f, 2.3f), new Vector3(0.05f, 2.6f, 0.05f), C("#c9b18a"));
        }

        public static void Person(MeshBuilder b, Color shirt)
        {
            b.Box(new Vector3(0, 0.45f, 0), new Vector3(0.4f, 0.9f, 0.25f), C("#4a3a28"));
            b.Box(new Vector3(0, 1.2f, 0), new Vector3(0.5f, 0.65f, 0.3f), shirt);
            b.Sphere(new Vector3(0, 1.72f, 0), Vector3.one * 0.26f, 4, 8, C("#e0ac84"));
            b.Cone(new Vector3(0, 1.86f, 0), 0.32f, 0.3f, 8, C("#c9a45c"));
        }

        /// <summary>A city guard standing watch: mail shirt under a tabard in the city's colour, an open helm, a spear and a round shield.</summary>
        public static void Guard(MeshBuilder b, Color tabard)
        {
            var mail = C("#8a8d91"); var steel = C("#b4b8be"); var dark = C("#3a3a3e");
            foreach (var x in new[] { -0.11f, 0.11f }) b.Box(new Vector3(x, 0.45f, 0), new Vector3(0.17f, 0.9f, 0.22f), C("#3c3a40"));   // legs
            foreach (var x in new[] { -0.11f, 0.11f }) b.Box(new Vector3(x, 0.08f, 0.04f), new Vector3(0.19f, 0.16f, 0.3f), C("#2a2018"));   // boots
            b.Box(new Vector3(0, 1.2f, 0), new Vector3(0.5f, 0.66f, 0.28f), mail);                                                      // mail shirt
            b.Box(new Vector3(0, 1.12f, 0.16f), new Vector3(0.34f, 0.78f, 0.03f), tabard);                                              // tabard front
            b.Box(new Vector3(0, 1.12f, -0.16f), new Vector3(0.34f, 0.78f, 0.03f), tabard);                                             // and back
            b.Box(new Vector3(0, 1.18f, 0.18f), new Vector3(0.1f, 0.1f, 0.01f), Gold);                                                  // badge
            b.Box(new Vector3(0, 0.88f, 0), new Vector3(0.54f, 0.07f, 0.32f), C("#4a3220"));                                            // belt
            foreach (var x in new[] { -0.35f, 0.35f })
            {
                b.Box(new Vector3(x, 1.3f, 0), new Vector3(0.13f, 0.36f, 0.15f), C("#5a5e66"));                                       // sleeves
                b.Box(new Vector3(x, 0.98f, 0), new Vector3(0.11f, 0.3f, 0.13f), C("#4a3220"));                                        // gloves
                b.Box(new Vector3(x * 0.98f, 1.5f, 0), new Vector3(0.17f, 0.08f, 0.2f), steel);                                        // pauldrons
            }
            b.Sphere(new Vector3(0, 1.74f, 0.01f), new Vector3(0.14f, 0.16f, 0.15f), 5, 8, C("#e0ac84"));                               // head
            b.Sphere(new Vector3(0, 1.8f, -0.005f), new Vector3(0.165f, 0.12f, 0.17f), 5, 10, steel);                                    // helm
            b.Cylinder(new Vector3(0, 1.74f, -0.005f), 0.172f, 0.17f, 0.035f, 12, dark, false);                                          // helm rim
            b.Box(new Vector3(0, 1.74f, 0.165f), new Vector3(0.03f, 0.1f, 0.02f), steel);                                                // nose guard
            b.Box(new Vector3(0.36f, 1.2f, 0.1f), new Vector3(0.05f, 2.4f, 0.05f), C("#6b4a2f"));                                      // spear shaft
            b.Cone(new Vector3(0.36f, 2.4f, 0.1f), 0.07f, 0.28f, 4, steel);                                                             // spear head
            var old = b.M;
            b.M = old * Matrix4x4.TRS(new Vector3(-0.36f, 1.12f, 0.12f), Quaternion.Euler(90, 0, 0), Vector3.one);
            b.Cylinder(new Vector3(0, -0.03f, 0), 0.26f, 0.26f, 0.06f, 12, tabard, true, tabard);                                         // shield
            b.Cylinder(new Vector3(0, 0.03f, 0), 0.07f, 0.05f, 0.05f, 8, steel);                                                         // boss
            b.M = old;
        }

        public static void Altar(MeshBuilder b, Color glow)
        {
            b.Box(new Vector3(0, 0.15f, 0), new Vector3(2.4f, 0.3f, 1.6f), Stone);
            b.Box(new Vector3(0, 0.75f, 0), new Vector3(1.8f, 0.9f, 1.0f), C("#cfc8b8"), C("#e8e0d0"));
            b.Box(new Vector3(0, 1.25f, 0), new Vector3(2.0f, 0.1f, 1.2f), C("#b8b0a0"));
            b.Sphere(new Vector3(0, 1.6f, 0), Vector3.one * 0.35f, 4, 8, glow);
            foreach (var x in new[] { -0.8f, 0.8f }) b.Cylinder(new Vector3(x, 1.3f, 0.4f), 0.06f, 0.05f, 0.35f, 6, C("#f0e8d0"));
        }

        /// <summary>A gold-trimmed altar (better bone offerings).</summary>
        public static void GildedAltar(MeshBuilder b)
        {
            Altar(b, C("#ffe080"));
            b.Box(new Vector3(0, 1.32f, 0), new Vector3(2.1f, 0.05f, 1.3f), Gold);
            foreach (var x in new[] { -1.05f, 1.05f }) b.Box(new Vector3(x, 0.75f, 0), new Vector3(0.1f, 0.9f, 1.05f), Gold);
        }

        /// <summary>A black, mossy altar out in the wilds (best offerings, dangerous to reach).</summary>
        public static void ForsakenAltar(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.15f, 0), new Vector3(2.4f, 0.3f, 1.6f), C("#3a3a34"));
            b.Box(new Vector3(0, 0.75f, 0), new Vector3(1.8f, 0.9f, 1.0f), C("#2e2c2a"), C("#4a5a3a"));
            b.Box(new Vector3(0, 1.25f, 0), new Vector3(2.0f, 0.1f, 1.2f), C("#24221f"));
            b.Sphere(new Vector3(0, 1.6f, 0), Vector3.one * 0.32f, 4, 8, C("#8a3ad0"));
            foreach (var x in new[] { -0.9f, 0.9f }) b.Cone(new Vector3(x, 1.3f, -0.4f), 0.12f, 0.6f, 5, C("#d8d0c0"));
        }

        /// <summary>A squat clay-and-stone bulk smelter with a bellows.</summary>
        public static void Bloomery(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 1.2f, 0.8f, 2.4f, 10, C("#8a5a3a"));
            b.Cylinder(new Vector3(0, 2.4f, 0), 0.5f, 0.4f, 0.6f, 8, DarkStone);
            b.Box(new Vector3(0, 0.45f, 1.0f), new Vector3(0.6f, 0.5f, 0.3f), C("#ff8a30"));
            b.Box(new Vector3(1.4f, 0.5f, 0), new Vector3(0.9f, 0.4f, 0.6f), C("#6b4a2f"), C("#4a3322"));
        }

        /// <summary>A smiths' memorial: a plinth where remembrance armour is laid to rest.</summary>
        public static void Cenotaph(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.2f, 0), new Vector3(2.2f, 0.4f, 1.4f), Stone);
            b.Box(new Vector3(0, 1.4f, -0.3f), new Vector3(1.4f, 2.0f, 0.4f), DarkStone, Stone);
            b.Box(new Vector3(0, 0.6f, 0.3f), new Vector3(1.0f, 0.4f, 0.6f), C("#9aa0a8"));
            b.Box(new Vector3(0, 2.0f, -0.08f), new Vector3(0.7f, 0.12f, 0.05f), Gold);
        }

        /// <summary>A stone well heaped round with bones (bonemeal is poured in).</summary>
        public static void OssuaryWell(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 1.1f, 1.1f, 0.9f, 10, Stone);
            b.Cylinder(new Vector3(0, 0.88f, 0), 0.85f, 0.85f, 0.04f, 10, C("#1a2a3a"));
            foreach (var x in new[] { -1.0f, 1.0f }) b.Box(new Vector3(x, 1.4f, 0), new Vector3(0.15f, 1.2f, 0.15f), Timber);
            b.Box(new Vector3(0, 2.05f, 0), new Vector3(2.3f, 0.15f, 0.2f), Timber);
            for (int i = 0; i < 6; i++) { float a = i * 1.05f; b.Box(new Vector3(Mathf.Cos(a) * 1.3f, 0.08f, Mathf.Sin(a) * 1.3f), new Vector3(0.5f, 0.1f, 0.12f), C("#e8e0c8")); }
        }

        /// <summary>A stacked-log pyre on a stone bed.</summary>
        public static void FuneralPyre(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.1f, 0), new Vector3(2.2f, 0.2f, 1.6f), DarkStone);
            for (int l = 0; l < 4; l++)
                for (int i = 0; i < 4; i++)
                    b.Box(l % 2 == 0 ? new Vector3(-0.6f + i * 0.4f, 0.3f + l * 0.2f, 0) : new Vector3(0, 0.3f + l * 0.2f, -0.5f + i * 0.33f),
                          l % 2 == 0 ? new Vector3(0.18f, 0.18f, 1.3f) : new Vector3(1.6f, 0.18f, 0.18f), l % 2 == 0 ? Bark : DarkBark);
            b.Box(new Vector3(0, 1.15f, 0), new Vector3(1.2f, 0.12f, 0.5f), C("#e8e0c8"));
        }

        public static void Mill(MeshBuilder b)
        {
            b.Cylinder(Vector3.zero, 2.2f, 1.6f, 6f, 10, C("#d8c8a0"), false);
            b.Cone(new Vector3(0, 6f, 0), 2.0f, 1.8f, 10, RoofRed);
            for (int i = 0; i < 4; i++)
            {
                var old = b.M;
                b.M = old * Matrix4x4.TRS(new Vector3(0, 4.8f, 2.1f), Quaternion.Euler(0, 0, i * 90 + 20), Vector3.one);
                b.Box(new Vector3(0, 1.8f, 0), new Vector3(0.6f, 3.4f, 0.06f), C("#e8dcc2"));
                b.M = old;
            }
            b.Box(new Vector3(0, 1f, 2.1f), new Vector3(1.0f, 2f, 0.1f), C("#4a2f1c"));
        }

        public static void SpinningWheel(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.35f, 0), new Vector3(1.2f, 0.1f, 0.4f), Timber);
            foreach (var x in new[] { -0.5f, 0.5f }) b.Box(new Vector3(x, 0.15f, 0), new Vector3(0.08f, 0.3f, 0.35f), Timber);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6;
                b.Box(new Vector3(0.3f, 0.95f + Mathf.Sin(a) * 0.45f, Mathf.Cos(a) * 0.45f), new Vector3(0.05f, 0.14f, 0.14f), C("#8a6a4a"));
            }
            b.Box(new Vector3(0.3f, 0.95f, 0), new Vector3(0.06f, 0.06f, 0.06f), C("#3a2a1a"));
            b.Box(new Vector3(-0.4f, 0.75f, 0), new Vector3(0.06f, 0.8f, 0.06f), Timber);
        }

        public static void Signpost(MeshBuilder b)
        {
            b.Box(new Vector3(0, 1.1f, 0), new Vector3(0.15f, 2.2f, 0.15f), Timber);
            b.Box(new Vector3(0.45f, 1.9f, 0), new Vector3(1.0f, 0.3f, 0.06f), C("#a07a4a"));
        }
    }
}
