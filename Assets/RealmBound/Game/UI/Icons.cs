using System.Collections.Generic;
using RealmBound.Core.Content;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.UI
{
    /// <summary>Procedurally painted item icons: the shape comes from what the item is (its id, category and model), the colour from its definition.</summary>
    public static class Icons
    {
        static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
        public const int S = 64;

        public static Sprite For(ItemDef d)
        {
            if (d == null) return null;
            if (_cache.TryGetValue(d.Id, out var sp)) return sp;
            var t = Paint(d);
            sp = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
            _cache[d.Id] = sp;
            return sp;
        }

        /// <summary>The icon as a texture (also used to preview every icon at once).</summary>
        public static Texture2D Paint(ItemDef d)
        {
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var kind = Kind(d);
            var p = new Painter { Flip = Upright.Contains(kind) };
            Draw(p, kind, d, MeshKit.Hex(d.Color));
            t.SetPixels(p.Outlined());
            t.Apply();
            return t;
        }

        /// <summary>What to draw: the item's model, narrowed down by what the item actually is.</summary>
        public static string Kind(ItemDef d)
        {
            string id = d.Id ?? "", cat = d.Category ?? "", m = d.Model ?? "";
            bool Has(params string[] w) { foreach (var x in w) if (id.Contains(x)) return true; return false; }
            if (id == "coins") return "coins";
            if (Has("quiver")) return "quiver";
            if (Has("plank")) return "plank";
            if (Has("rowboat", "sloop", "galleon")) return "boat";
            if (Has("_parts")) return "parts";
            if (Has("brick", "_block")) return "brick";
            if (id == "snare") return "snare";
            switch (m)
            {
                case "pot":
                    if (id == "vial_of_water") return "vial";
                    if (cat == "potion" || Has("potion", "draught", "tonic", "brew", "elixir")) return "flask";
                    if (cat == "ink") return "inkpot";
                    if (cat == "pouch" || Has("satchel")) return "pouch";
                    if (Has("urn")) return "urn";
                    if (Has("candle")) return "candle";
                    if (Has("flour")) return "sack";
                    if (Has("stew", "broth")) return "bowl";
                    if (Has("tinderbox")) return "tinderbox";
                    if (Has("box_trap")) return "boxtrap";
                    if (Has("lobster_pot")) return "cagepot";
                    return "flask";
                case "fragment":
                    if (cat == "gem" || Has("quartz", "glimmer")) return "gem";
                    if (cat == "nails") return "nails";
                    if (Has("rivets")) return "rivets";
                    if (Has("chain")) return "chain";
                    if (cat == "charm" || Has("trinket")) return "charm";
                    if (Has("bonemeal")) return "powder";
                    if (Has("idol")) return "idol";
                    if (Has("glyph_stone")) return "tablet";
                    if (Has("horn", "tusk", "fang")) return "horn";
                    if (Has("heart")) return "heart";
                    if (Has("core", "focus")) return "orb";
                    if (Has("sigil")) return "medal";
                    if (Has("eye_of")) return "eye";
                    return "shard";
                case "hide":
                    if (Has("pelt", "cowhide")) return "pelt";
                    if (Has("scale", "salamander")) return "scales";
                    if (id == "leather") return "leather";
                    if (Has("ledger")) return "book";
                    if (Has("letter", "orders", "writ", "warrant", "plans", "manifest")) return "scroll";
                    if (Has("lantern")) return "lantern";
                    if (Has("horn", "tusk")) return "horn";
                    if (Has("idol")) return "idol";
                    if (Has("plume")) return "feather";
                    if (Has("bell", "clapper")) return "bell";
                    if (Has("rag")) return "cloth";
                    if (Has("sack")) return "sack";
                    return "pelt";
                case "amulet": return Has("token", "seal", "medallion") ? "medal" : "amulet";
                case "rune": return cat == "energy" ? "energy" : cat == "memory" ? "memory" : cat == "summoning" ? "crystal" : "rune";
                case "bread": return Has("baked_potato") ? "bakedpotato" : Has("potato") ? "potato" : Has("pie") ? "pie" : Has("cake") ? "cake" : "loaf";
                case "meat": return Has("beef") ? "steak" : "drumstick";
                case "shield": return Has("tome") ? "book" : "shield";
                case "coins": return Has("bell") ? "bell" : Has("snare") ? "snare" : Has("sigil") ? "medal" : Has("tithe") ? "coinpouch" : "coins";
                case "feather": return cat == "seed" ? "seeds" : Has("wheat") ? "wheat" : Has("flax") ? "flax" : cat == "herb" ? "herb" : "feather";
                case "banner": return Has("scroll") ? "scroll" : Has("crest") ? "shield" : "banner";
                case "bones": return Has("fang", "tusk") ? "horn" : "bones";
                case "goblin": return "mask";
                case "": return Has("key") ? "key" : "shard";
            }
            return m;
        }

        /// <summary>Weapons and tools are drawn head-down in the design grid; these get turned so the business end points up.</summary>
        static readonly HashSet<string> Upright = new HashSet<string> { "sword", "dagger", "battleaxe", "axe", "pickaxe", "hammer", "trowel", "spear", "staff", "rod", "arrows", "needle" };

        static Color C(string h) => MeshKit.Hex(h);
        static Color L(Color c, float toWhite) => Color.Lerp(c, Color.white, toWhite);
        static Color D(Color c, float f) { var r = c * f; r.a = 1; return r; }

        static void Draw(Painter p, string kind, ItemDef d, Color c)
        {
            var wood = C("#7a5232"); var gold = C("#d9b44a"); var steel = C("#b4b8be"); var paper = C("#e8dcb8");
            var dark = C("#2a2420"); var bone = C("#ece4d0"); var cork = C("#a07a4a"); var glass = C("#cfe6ee");
            switch (kind)
            {
                // ---------------- vessels ----------------
                case "flask":
                    p.Poly(glass, 20, 26, 28, 26, 28, 33, 20, 33);
                    p.Ell(24, 16, 12, 12, glass);
                    p.ClipTop = 21; p.Ell(24, 16, 10.6f, 10.6f, c); p.ClipTop = 99;
                    p.Ell(24, 21, 10.2f, 1.6f, L(c, 0.35f));
                    p.Ell(24, 33, 5.5f, 1.5f, L(glass, 0.3f));
                    p.Poly(cork, 20, 33, 28, 33, 27.5f, 39, 20.5f, 39);
                    p.Hi(19, 18, 2, 4);
                    break;
                case "vial":
                    p.Ell(24, 10, 4.6f, 3.5f, glass); p.Poly(glass, 19.4f, 10, 28.6f, 10, 28.6f, 34, 19.4f, 34);
                    p.ClipTop = 25; p.Ell(24, 10, 3.8f, 2.8f, c); p.Poly(c, 20.4f, 10, 27.6f, 10, 27.6f, 25, 20.4f, 25); p.ClipTop = 99;
                    p.Poly(cork, 20, 34, 28, 34, 27.5f, 39, 20.5f, 39);
                    p.Hi(21.6f, 22, 0.9f, 7);
                    break;
                case "inkpot":
                    var jar = D(c, 0.55f);
                    p.Poly(jar, 12, 7, 34, 7, 33, 23, 29, 27, 19, 27, 13, 23);
                    p.Poly(jar, 19, 27, 29, 27, 29, 31, 19, 31);
                    p.Poly(paper, 15, 11, 31, 11, 31, 19, 15, 19); p.Line(17, 15, 29, 15, 0.9f, c);
                    p.Line(26, 30, 38, 44, 1.1f, bone);
                    for (int k = 0; k < 6; k++) p.Line(29 + k * 1.6f, 34 + k * 1.8f, 33 + k * 1.6f, 33 + k * 1.8f, 1.1f, L(c, 0.6f));
                    p.Hi(16, 22, 1.2f, 2.5f);
                    break;
                case "pouch":
                case "coinpouch":
                    p.Ell(24, 16, 13, 11, c);
                    p.Poly(D(c, 0.9f), 17, 25, 31, 25, 34, 33, 14, 33);
                    p.Ell(24, 33, 10, 2.4f, L(c, 0.15f));
                    p.Line(17, 26, 31, 26, 1.3f, C("#5a3a22"));
                    if (kind == "coinpouch") { p.Ell(17, 36, 3.5f, 1.4f, gold); p.Ell(28, 37, 3.5f, 1.4f, gold); }
                    else { p.Ring(24, 15, 4.5f, 4.5f, 0.8f, L(c, 0.5f)); p.Line(24, 11, 24, 19, 0.7f, L(c, 0.5f)); }
                    p.Hi(17, 19, 2.5f, 3.5f);
                    break;
                case "urn":
                    p.Poly(D(c, 0.8f), 18, 5, 30, 5, 28, 9, 20, 9);
                    p.Ell(24, 19, 11, 12, c);
                    p.Poly(c, 19, 29, 29, 29, 27, 36, 21, 36);
                    p.Ell(24, 37, 6, 1.8f, L(c, 0.2f));
                    p.Line(14, 21, 34, 21, 0.8f, D(c, 0.6f)); p.Line(15, 17, 33, 17, 0.5f, D(c, 0.6f));
                    p.Hi(18, 23, 2, 4);
                    break;
                case "candle":
                    p.Ell(24, 7, 11, 2.6f, gold);
                    p.Poly(c, 19, 8, 29, 8, 29, 30, 19, 30);
                    p.Ell(27.5f, 26, 1.4f, 3.5f, L(c, 0.2f));
                    p.Line(24, 30, 24, 33, 0.5f, dark);
                    p.Ell(24, 36, 2.7f, 5, C("#ff9a2a")); p.Ell(24, 35, 1.3f, 2.8f, C("#fff0a0"));
                    break;
                case "sack":
                    p.Poly(c, 11, 5, 37, 5, 35, 27, 13, 27);
                    p.Poly(D(c, 0.95f), 16, 27, 32, 27, 29, 33, 19, 33);
                    p.Poly(c, 19, 33, 29, 33, 33, 40, 15, 40);
                    p.Line(17, 30, 31, 30, 1.3f, C("#5a3a22"));
                    p.Line(17, 16, 31, 16, 0.6f, D(c, 0.65f)); p.Line(19, 12, 29, 12, 0.6f, D(c, 0.65f));
                    break;
                case "bowl":
                    var dish = C("#8a6a48");
                    p.Poly(dish, 8, 24, 40, 24, 36, 15, 29, 10, 19, 10, 12, 15);
                    p.Ell(24, 24, 14, 3.6f, c);
                    p.Ring(24, 24, 16, 4.2f, 0.9f, L(dish, 0.2f), 0, 180, 360);
                    p.Line(20, 30, 18, 37, 0.6f, Color.white); p.Line(28, 30, 30, 38, 0.6f, Color.white);
                    break;
                case "tinderbox":
                    p.Poly(c, 9, 11, 39, 11, 39, 27, 9, 27);
                    p.Poly(L(c, 0.2f), 8, 27, 40, 27, 40, 31, 8, 31);
                    p.Poly(gold, 22, 23, 26, 23, 26, 29, 22, 29);
                    p.Poly(C("#6a6660"), 28, 31, 36, 31, 35, 35, 29, 35);
                    break;
                case "boxtrap":
                    p.Poly(wood, 7, 9, 33, 9, 33, 26, 7, 26);
                    p.Poly(L(wood, 0.2f), 7, 26, 33, 26, 40, 32, 14, 32);
                    p.Poly(D(wood, 0.75f), 33, 9, 40, 15, 40, 32, 33, 26);
                    for (int k = 0; k < 6; k++) p.Line(10 + k * 4, 11, 10 + k * 4, 24, 0.5f, dark);
                    break;
                case "cagepot":
                    p.Ring(24, 10, 15, 4, 1.3f, wood);
                    p.Ring(24, 10, 15, 22, 1, c, 0, 0, 180); p.Ring(24, 10, 7.5f, 22, 1, c, 0, 0, 180); p.Line(24, 10, 24, 32, 1, c);
                    p.Ring(24, 20, 13, 3.4f, 0.8f, c); p.Ring(24, 27, 9.5f, 2.5f, 0.8f, c);
                    p.Ring(24, 32, 3, 1.2f, 1, D(c, 0.7f));
                    break;

                // ---------------- stones, gems, bits ----------------
                case "gem":
                    p.Poly(D(c, 0.85f), 9, 26, 39, 26, 24, 7);
                    p.Poly(L(c, 0.15f), 9, 26, 16, 33, 32, 33, 39, 26);
                    p.Poly(L(c, 0.45f), 19, 33, 29, 33, 27, 29, 21, 29);
                    p.Line(16, 26, 24, 7, 0.4f, L(c, 0.4f)); p.Line(32, 26, 24, 7, 0.4f, D(c, 0.6f)); p.Line(24, 26, 24, 7, 0.4f, L(c, 0.25f));
                    p.Line(36, 37, 36, 43, 0.5f, Color.white); p.Line(33, 40, 39, 40, 0.5f, Color.white);
                    break;
                case "shard":
                    p.Poly(c, 15, 9, 11, 24, 18, 37, 27, 41, 37, 28, 31, 11);
                    p.Poly(L(c, 0.25f), 18, 37, 27, 41, 26, 29, 15, 24);
                    p.Line(20, 14, 26, 26, 0.5f, D(c, 0.5f)); p.Line(26, 26, 32, 31, 0.5f, D(c, 0.5f));
                    p.Hi(22, 33, 1.5f, 3);
                    break;
                case "crystal":
                    p.Poly(c, 24, 43, 31, 35, 31, 12, 24, 5, 17, 12, 17, 35);
                    p.Poly(D(c, 0.75f), 24, 43, 24, 5, 17, 12, 17, 35);
                    p.Line(24, 43, 24, 5, 0.5f, L(c, 0.5f));
                    p.Hi(27.5f, 28, 1, 7);
                    break;
                case "nails":
                    for (int k = 0; k < 3; k++)
                    {
                        float x = 13 + k * 9;
                        p.Line(x, 8, x + 4, 33, 1.1f, c); p.Ell(x + 4.2f, 34.5f, 3.4f, 1.3f, L(c, 0.2f), 10);
                    }
                    break;
                case "rivets":
                    p.Poly(C("#5e5b57"), 5, 15, 43, 15, 43, 29, 5, 29);
                    for (int k = 0; k < 4; k++) { float x = 10 + k * 9.3f; p.Dot(x, 22, 3.2f, c); p.Hi(x - 1, 23.2f, 1, 0.8f); }
                    break;
                case "chain":
                    for (int k = 0; k < 4; k++)
                    {
                        float x = 11 + k * 8.5f, y = 12 + k * 7.5f;
                        if (k % 2 == 0) p.Ring(x, y, 6, 3.6f, 1.4f, c, 42); else p.Ell(x, y, 6.2f, 1.6f, D(c, 0.8f), 42);
                    }
                    break;
                case "charm":
                    p.Ring(24, 30, 9, 10, 0.6f, C("#6b4a2f"), 0, 0, 180);
                    p.Poly(c, 24, 25, 31, 17, 29, 9, 24, 5, 19, 9, 17, 17);
                    p.Line(24, 21, 24, 10, 0.7f, L(c, 0.5f)); p.Line(20.5f, 14, 27.5f, 14, 0.7f, L(c, 0.5f));
                    p.Dot(24, 26, 2, gold);
                    break;
                case "powder":
                    var stone = C("#8a8478");
                    p.Poly(stone, 9, 6, 39, 6, 41, 20, 7, 20);
                    p.Ell(24, 20, 17, 3.5f, D(stone, 0.7f));
                    p.Poly(c, 12, 20, 36, 20, 31, 27, 24, 29, 17, 27);
                    p.Dot(30, 24, 0.9f, L(c, 0.4f)); p.Dot(19, 23, 0.9f, D(c, 0.7f)); p.Dot(25, 26, 0.8f, L(c, 0.5f));
                    p.Line(30, 25, 40, 38, 2, bone);
                    break;
                case "idol":
                    p.Poly(D(c, 0.75f), 13, 5, 35, 5, 33, 10, 15, 10);
                    p.Poly(c, 17, 10, 31, 10, 29, 28, 19, 28);
                    p.Line(19, 25, 14, 17, 1.6f, c); p.Line(29, 25, 34, 17, 1.6f, c);
                    p.Ell(24, 33, 6.5f, 6.5f, c);
                    p.Dot(21.8f, 34, 1, dark); p.Dot(26.2f, 34, 1, dark); p.Line(22, 30.5f, 26, 30.5f, 0.5f, dark);
                    break;
                case "tablet":
                    p.Poly(C("#8a8478"), 11, 7, 37, 7, 37, 34, 33, 40, 15, 40, 11, 34);
                    p.Line(18, 31, 30, 31, 1, c); p.Line(24, 35, 24, 13, 1, c); p.Line(17, 18, 31, 25, 1, c); p.Ring(24, 24, 4, 4, 0.7f, c);
                    break;
                case "horn":
                    for (int k = 0; k <= 40; k++)
                    {
                        float f = k / 40f;
                        var q = Vector2.Lerp(Vector2.Lerp(new Vector2(11, 12), new Vector2(13, 38), f), Vector2.Lerp(new Vector2(13, 38), new Vector2(39, 38), f), f);
                        p.Dot(q.x, q.y, Mathf.Lerp(6.5f, 1.2f, f), Color.Lerp(c, L(c, 0.35f), f));
                    }
                    p.Ell(11, 12, 6.5f, 2.6f, D(c, 0.55f), -10);
                    p.Line(8, 17, 16, 18, 0.6f, D(c, 0.7f)); p.Line(9, 25, 17, 25, 0.6f, D(c, 0.7f));
                    break;
                case "heart":
                    p.Dot(18.5f, 25, 7.5f, c); p.Dot(29.5f, 25, 7.5f, c);
                    p.Poly(c, 11.5f, 23, 36.5f, 23, 24, 7);
                    p.Line(22, 31, 20, 39, 1.3f, D(c, 0.8f)); p.Line(27, 31, 30, 39, 1.3f, D(c, 0.8f));
                    p.Hi(16, 27, 2, 2.5f);
                    break;
                case "orb":
                    p.Poly(gold, 16, 5, 32, 5, 29, 11, 19, 11);
                    p.Ring(24, 24, 15, 15, 0.7f, L(c, 0.3f));
                    p.Dot(24, 23, 11, c); p.Dot(24, 23, 5.5f, L(c, 0.5f));
                    p.Hi(20, 27, 2.5f, 2);
                    break;
                case "medal":
                    p.Poly(D(c, 0.7f), 16, 41, 22, 41, 26, 26, 20, 26);
                    p.Poly(D(c, 0.55f), 26, 41, 32, 41, 28, 26, 22, 26);
                    p.Dot(24, 18, 10, gold); p.Ring(24, 18, 7.5f, 7.5f, 0.6f, D(gold, 0.7f));
                    for (int k = 0; k < 5; k++) { float a = k * Mathf.PI * 0.4f + Mathf.PI / 2; p.Line(24, 18, 24 + Mathf.Cos(a) * 5.5f, 18 + Mathf.Sin(a) * 5.5f, 0.9f, c); }
                    break;
                case "eye":
                    p.Ell(24, 24, 14, 8, C("#f0ece0"));
                    p.Dot(24, 24, 6, c); p.Dot(24, 24, 2.8f, C("#101010"));
                    p.Hi(21.5f, 26.5f, 1.2f, 1.2f);
                    break;

                // ---------------- hides, cloth, paper ----------------
                case "pelt":
                    p.Poly(c, 14, 10, 9, 5, 12, 15, 10, 26, 5, 34, 14, 32, 18, 39, 24, 36, 30, 39, 34, 32, 43, 34, 38, 26, 36, 15, 39, 5, 34, 10, 24, 8);
                    for (int k = 0; k < 5; k++) p.Line(16 + k * 4, 13, 15 + k * 4.5f, 30, 0.5f, D(c, 0.75f));
                    break;
                case "scales":
                    for (int row = 0; row < 4; row++)
                        for (int col = 0; col < 4 - row % 2; col++)
                        {
                            float x = 12 + col * 8 + (row % 2) * 4, y = 34 - row * 7;
                            p.Ell(x, y, 4.8f, 5, Color.Lerp(c, L(c, 0.3f), row / 3f));
                            p.Ring(x, y, 4.8f, 5, 0.5f, D(c, 0.6f), 0, 180, 360);
                        }
                    break;
                case "leather":
                    p.Poly(c, 8, 11, 37, 8, 40, 30, 12, 34);
                    p.Poly(L(c, 0.15f), 12, 34, 40, 30, 37, 37, 15, 40);
                    for (int k = 0; k < 8; k++) p.Line(11 + k * 3.4f, 13 - k * 0.35f, 12.5f + k * 3.4f, 12.8f - k * 0.35f, 0.4f, D(c, 0.5f));
                    break;
                case "cloth":
                    p.Poly(c, 10, 30, 16, 37, 24, 33, 32, 38, 38, 30, 35, 22, 39, 12, 30, 14, 26, 7, 20, 13, 11, 9, 14, 20);
                    p.Line(15, 25, 22, 19, 0.5f, D(c, 0.6f)); p.Line(27, 27, 33, 20, 0.5f, D(c, 0.6f));
                    break;
                case "scroll":
                    p.Poly(paper, 13, 10, 35, 10, 35, 36, 13, 36);
                    p.Poly(D(paper, 0.85f), 10, 35, 38, 35, 38, 40, 10, 40); p.Ell(10, 37.5f, 1.4f, 2.5f, D(paper, 0.7f)); p.Ell(38, 37.5f, 1.4f, 2.5f, D(paper, 0.7f));
                    p.Poly(D(paper, 0.85f), 10, 6, 38, 6, 38, 11, 10, 11); p.Ell(10, 8.5f, 1.4f, 2.5f, D(paper, 0.7f)); p.Ell(38, 8.5f, 1.4f, 2.5f, D(paper, 0.7f));
                    for (int k = 0; k < 4; k++) p.Line(17, 31 - k * 4, k == 3 ? 25 : 31, 31 - k * 4, 0.45f, C("#6a5440"));
                    p.Dot(29, 15, 3.5f, c);
                    break;
                case "book":
                    p.Poly(paper, 35, 8, 38, 9, 38, 38, 35, 39);
                    p.Poly(c, 11, 6, 36, 6, 36, 40, 11, 40);
                    p.Poly(D(c, 0.7f), 11, 6, 15, 6, 15, 40, 11, 40);
                    p.Ring(26, 23, 5.5f, 5.5f, 0.8f, gold); p.Dot(26, 23, 1.8f, gold);
                    p.Line(18, 36, 33, 36, 0.5f, gold); p.Line(18, 10, 33, 10, 0.5f, gold);
                    break;
                case "lantern":
                    p.Poly(dark, 16, 6, 32, 6, 31, 10, 17, 10);
                    p.Poly(C("#ffd27a"), 18, 10, 30, 10, 30, 32, 18, 32);
                    p.Ell(24, 18, 2.6f, 5, C("#ff9a2a")); p.Ell(24, 17, 1.2f, 2.6f, C("#fff0a0"));
                    foreach (var x in new[] { 18f, 24f, 30f }) p.Line(x, 10, x, 32, 0.6f, dark);
                    p.Poly(dark, 16, 32, 32, 32, 24, 38); p.Ring(24, 40, 2.6f, 2, 0.7f, dark);
                    break;
                case "bell":
                    p.Ring(24, 37, 2.8f, 2.8f, 0.9f, D(c, 0.8f));
                    p.Poly(c, 15, 12, 33, 12, 30, 24, 28, 32, 24, 34, 20, 32, 18, 24);
                    p.Ell(24, 12, 10.5f, 2.6f, L(c, 0.2f));
                    p.Dot(24, 8.5f, 2.6f, D(c, 0.7f));
                    p.Hi(20, 25, 1.4f, 5);
                    break;
                case "snare":
                    p.Poly(wood, 22, 3, 26, 3, 25, 11, 23, 11);
                    p.Line(24, 11, 24, 17, 0.9f, c);
                    p.Ring(24, 27, 10, 10, 1, c); p.Dot(24, 17, 1.8f, D(c, 0.7f));
                    break;

                // ---------------- plants ----------------
                case "seeds":
                    p.Ell(16, 18, 2.6f, 4.2f, c, 30); p.Ell(24, 13, 2.6f, 4.2f, c, -20); p.Ell(32, 20, 2.6f, 4.2f, c, 60);
                    p.Ell(20, 28, 2.6f, 4.2f, c, -50); p.Ell(29, 30, 2.6f, 4.2f, c, 15);
                    p.Hi(15, 19, 0.8f, 1.5f); p.Hi(28.5f, 31, 0.8f, 1.5f);
                    break;
                case "herb":
                    p.Line(15, 6, 30, 38, 0.8f, C("#3e6a2a"));
                    for (int k = 0; k < 4; k++)
                    {
                        float f = 0.2f + k * 0.2f; float x = Mathf.Lerp(15, 30, f), y = Mathf.Lerp(6, 38, f);
                        p.Ell(x - 4.5f, y + 1.5f, 2.6f, 5.5f, c, 60); p.Ell(x + 4.5f, y - 1.5f, 2.6f, 5.5f, D(c, 0.85f), -30);
                    }
                    p.Ell(31, 40, 2.4f, 4.5f, L(c, 0.15f), -25);
                    break;
                case "wheat":
                    foreach (var (bx, tx) in new[] { (18f, 14f), (24f, 24f), (30f, 34f) })
                    {
                        p.Line(bx, 4, tx, 26, 0.6f, D(c, 0.75f));
                        for (int k = 0; k < 5; k++)
                        {
                            float y = 25 + k * 3, x = tx + (tx - bx) * k * 0.12f;
                            p.Ell(x - 1.6f, y, 1.5f, 2.6f, c, 30); p.Ell(x + 1.6f, y, 1.5f, 2.6f, c, -30);
                        }
                    }
                    p.Line(15, 12, 33, 12, 1.2f, C("#8a6a3a"));
                    break;
                case "flax":
                    foreach (var (bx, tx) in new[] { (20f, 13f), (24f, 24f), (28f, 35f) }) p.Line(bx, 4, tx, 32, 0.6f, C("#5a7a3a"));
                    foreach (var (x, y) in new[] { (13f, 33f), (24f, 34f), (35f, 33f), (18f, 27f), (30f, 27f) })
                    {
                        for (int k = 0; k < 5; k++) { float a = k * Mathf.PI * 0.4f; p.Dot(x + Mathf.Cos(a) * 1.8f, y + Mathf.Sin(a) * 1.8f, 1.4f, C("#7a9ae0")); }
                        p.Dot(x, y, 0.8f, C("#f0e080"));
                    }
                    p.Line(17, 12, 31, 12, 1.2f, c);
                    break;

                // ---------------- food ----------------
                case "fish":
                    p.Poly(D(c, 0.85f), 15, 29, 27, 29, 21, 36);
                    p.Poly(D(c, 0.9f), 33, 24, 43, 32, 40, 24, 43, 16);
                    p.Ell(22, 24, 13, 7.5f, c);
                    p.ClipTop = 23; p.Ell(22, 23.5f, 12, 6, L(c, 0.3f)); p.ClipTop = 99;
                    p.Ring(13, 24, 3.5f, 6, 0.5f, D(c, 0.6f), 0, -60, 60);
                    p.Dot(12, 26, 1.7f, Color.white); p.Dot(11.8f, 26, 0.8f, C("#101010"));
                    break;
                case "drumstick":
                    p.Line(26, 28, 36, 38, 2, bone); p.Dot(37, 41, 2.3f, bone); p.Dot(40, 37.5f, 2.3f, bone);
                    p.Ell(19, 21, 10, 12.5f, c, -38);
                    p.Hi(15, 25, 2, 3.5f);
                    break;
                case "steak":
                    p.Poly(c, 9, 20, 13, 32, 26, 37, 39, 30, 39, 18, 29, 9, 16, 10);
                    p.Line(16, 10, 29, 9, 1.2f, C("#f0e0d0")); p.Line(29, 9, 39, 18, 1.2f, C("#f0e0d0"));
                    p.Line(18, 14, 25, 30, 1, bone);
                    p.Line(28, 26, 34, 22, 0.4f, L(c, 0.4f)); p.Line(14, 22, 18, 28, 0.4f, L(c, 0.4f));
                    break;
                case "loaf":
                    p.Poly(D(c, 0.85f), 9, 14, 39, 14, 39, 19, 9, 19);
                    p.Ell(24, 20, 15, 9, c);
                    for (int k = 0; k < 3; k++) p.Line(15 + k * 7, 18, 19 + k * 7, 27, 0.8f, D(c, 0.65f));
                    p.Hi(16, 25, 2.5f, 1.5f);
                    break;
                case "potato":
                case "bakedpotato":
                    p.Ell(25, 22, 13, 9.5f, c, -15); p.Ell(16, 19, 6, 5, c);
                    p.Dot(20, 24, 0.8f, D(c, 0.6f)); p.Dot(30, 20, 0.8f, D(c, 0.6f)); p.Dot(26, 27, 0.8f, D(c, 0.6f));
                    if (kind == "bakedpotato") { p.Ell(25, 23, 8, 3, C("#f4e4a8"), -15); p.Poly(C("#f5d040"), 22, 24, 28, 24, 27, 27, 23, 27); }
                    break;
                case "pie":
                    p.Poly(C("#9a9a9a"), 7, 17, 41, 17, 37, 9, 11, 9);
                    p.Ell(24, 18, 17, 6.5f, c);
                    for (int k = -2; k <= 2; k++) { p.Line(16 + k * 5, 13, 26 + k * 5, 23, 0.6f, D(c, 0.7f)); p.Line(32 + k * 5, 13, 22 + k * 5, 23, 0.6f, D(c, 0.7f)); }
                    break;
                case "cake":
                    p.Poly(c, 9, 9, 33, 9, 33, 24, 9, 24);
                    p.Poly(D(c, 0.8f), 33, 9, 40, 15, 40, 30, 33, 24);
                    p.Poly(C("#f6efe4"), 9, 24, 33, 24, 40, 30, 16, 30);
                    p.Line(9, 16.5f, 33, 16.5f, 1, C("#f6efe4"));
                    p.Dot(28, 32, 2.6f, C("#c02030"));
                    break;
                case "coins":
                    for (int k = 0; k < 4; k++) p.Ell(17, 9 + k * 3.2f, 9.5f, 3, k % 2 == 0 ? c : D(c, 0.88f));
                    p.Ell(17, 19, 9.5f, 3, L(c, 0.2f));
                    p.Dot(32, 22, 8.5f, c); p.Ring(32, 22, 5.8f, 5.8f, 0.7f, D(c, 0.7f)); p.Hi(29, 25, 1.6f, 1.6f);
                    break;

                // ---------------- energies and runes ----------------
                case "rune":
                    // the whole stone in the rune's colour, its element carved large in a contrasting tone
                    p.Poly(D(c, 0.62f), 11, 6, 37, 6, 42, 11, 42, 37, 37, 42, 11, 42, 6, 37, 6, 11);
                    p.Poly(c, 12, 9, 36, 9, 39, 12, 39, 36, 36, 39, 12, 39, 9, 36, 9, 12);
                    p.Element(d.Id, c.grayscale > 0.62f ? D(c, 0.32f) : L(c, 0.78f), c);
                    break;
                case "energy":
                    p.Poly(c, 24, 6, 32, 13, 34, 22, 29, 31, 31, 41, 22, 33, 15, 24, 16, 13);
                    p.Poly(L(c, 0.5f), 24, 10, 28, 16, 28, 23, 24, 28, 20, 22, 20, 15);
                    p.Dot(36, 34, 0.9f, L(c, 0.5f)); p.Dot(12, 30, 0.9f, L(c, 0.5f));
                    break;
                case "memory":
                    p.Dot(24, 24, 12, c);
                    p.Ring(24, 24, 7.5f, 7.5f, 0.9f, L(c, 0.5f), 0, 20, 290); p.Ring(24, 24, 3.5f, 3.5f, 0.8f, L(c, 0.6f), 0, 200, 470);
                    p.Hi(19, 29, 2.2f, 1.6f);
                    break;

                // ---------------- weapons and tools ----------------
                case "dagger":
                    p.Line(12, 36, 18, 30, 2.2f, wood); p.Dot(11, 37, 2, gold);
                    p.Line(15, 27, 22, 34, 1.4f, gold);
                    p.Poly(c, 18, 29, 20, 32, 36, 16, 37, 13, 34, 14);
                    break;
                case "sword":
                    p.Line(9, 38, 14, 33, 2, wood); p.Dot(8, 39, 2.1f, gold);
                    p.Line(11, 29, 19, 37, 1.6f, gold);
                    p.Poly(c, 15, 30, 18, 33, 40, 11, 41, 7, 37, 8);
                    p.Line(17, 31, 38, 10, 0.4f, L(c, 0.4f));
                    break;
                case "battleaxe":
                    p.Line(11, 41, 33, 11, 1.8f, wood);
                    p.Poly(c, 27, 18, 33, 10, 40, 11, 43, 20, 39, 29, 34, 23);
                    p.Poly(D(c, 0.8f), 30, 16, 25, 11, 20, 15, 26, 20);
                    break;
                case "axe":
                    p.Line(14, 40, 30, 14, 1.8f, wood);
                    p.Poly(c, 27, 18, 31, 11, 38, 11, 40, 19, 36, 24);
                    break;
                case "pickaxe":
                    p.Line(14, 40, 30, 14, 1.8f, wood);
                    p.Poly(c, 17, 7, 30, 14, 42, 21, 41, 24, 30, 18, 16, 9);
                    break;
                case "trowel":   // a short fat grip, a metal neck and a flat pointed blade: nothing like the axe's long haft and side head
                    p.Line(9, 42, 17, 34, 3.2f, wood);
                    p.Line(17, 34, 21, 30, 1.2f, D(c, 0.7f));
                    p.Poly(c, 19, 29, 31, 27, 41, 7, 21, 17);
                    p.Line(20, 28, 39, 9, 0.6f, L(c, 0.45f));
                    break;
                case "hammer":
                    p.Line(14, 40, 28, 18, 1.8f, wood);
                    p.Poly(c, 19, 15, 30, 25, 36, 19, 25, 9);
                    break;
                case "spear":
                    p.Line(9, 41, 32, 13, 1.3f, wood);
                    p.Poly(c, 30, 16, 36, 14, 42, 4, 32, 10);
                    p.Line(28, 15, 32, 19, 0.8f, gold);
                    break;
                case "staff":
                    p.Line(12, 41, 33, 11, 1.8f, wood);
                    p.Ring(35, 9, 7, 7, 0.6f, L(c, 0.4f)); p.Dot(35, 9, 4.5f, c); p.Hi(33.5f, 10.5f, 1.2f, 1.2f);
                    p.Line(31, 13, 37, 5, 0.7f, gold);
                    break;
                case "bow":
                    for (int k = 0; k <= 30; k++)
                    {
                        float a = (k / 30f - 0.5f) * 2.4f;
                        p.Dot(20 + Mathf.Cos(a) * 14, 24 + Mathf.Sin(a) * 16, Mathf.Lerp(2.2f, 1.1f, Mathf.Abs(k / 30f - 0.5f) * 2), c);
                    }
                    p.Line(33.5f, 9, 33.5f, 39, 0.5f, C("#f0e6d0"));
                    p.Line(34, 21, 34, 27, 2.3f, C("#5a3a22"));
                    break;
                case "arrowheads":
                    for (int k = 0; k < 3; k++)
                    {
                        float x = 9 + k * 10, y = 10 + k * 8;
                        p.Line(x, y, x - 3, y - 4, 0.9f, D(c, 0.6f));
                        p.Poly(c, x - 2, y + 2, x + 2, y - 2, x + 12, y + 10);
                        p.Line(x, y, x + 11, y + 9.5f, 0.35f, L(c, 0.4f));
                    }
                    break;
                case "quiver":
                    for (int k = 0; k < 3; k++) { float x = 19 + k * 5; p.Line(x, 30, x + 3, 42, 0.7f, wood); p.Poly(C("#e0d8c8"), x + 1, 38, x + 5, 41, x + 3, 44); }
                    p.Poly(c, 14, 6, 26, 4, 34, 30, 20, 33);
                    p.Line(15, 10, 27, 8, 1, D(c, 0.6f)); p.Line(19, 28, 32, 26, 1, D(c, 0.6f));
                    p.Line(12, 30, 30, 4, 0.7f, C("#5a3a22"));
                    break;
                case "plank":
                    p.Poly(c, 6, 14, 36, 26, 42, 22, 12, 10);
                    p.Poly(D(c, 0.75f), 6, 14, 36, 26, 36, 22, 6, 10);
                    p.Line(11, 13, 36, 23.5f, 0.35f, D(c, 0.6f)); p.Line(14, 11.5f, 38, 21.5f, 0.35f, D(c, 0.6f));
                    break;
                case "boat":
                    p.Poly(c, 5, 22, 43, 22, 37, 11, 12, 11);
                    p.Line(6, 21.5f, 42, 21.5f, 1, L(c, 0.25f)); p.Line(10, 16, 39, 16, 0.4f, D(c, 0.6f));
                    if (d.Id != "rowboat")
                    {
                        p.Line(24, 22, 24, 43, 0.8f, wood);
                        p.Poly(C("#ece4d0"), 25, 42, 25, 25, 37, 26);
                        if (d.Id == "galleon") p.Poly(C("#ece4d0"), 23, 40, 23, 26, 12, 27);
                    }
                    else { p.Line(14, 25, 30, 14, 0.7f, wood); }
                    break;
                case "parts":
                    for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4; p.Poly(c, 20 + Mathf.Cos(a - 0.2f) * 9, 26 + Mathf.Sin(a - 0.2f) * 9, 20 + Mathf.Cos(a + 0.2f) * 9, 26 + Mathf.Sin(a + 0.2f) * 9, 20 + Mathf.Cos(a + 0.2f) * 13, 26 + Mathf.Sin(a + 0.2f) * 13, 20 + Mathf.Cos(a - 0.2f) * 13, 26 + Mathf.Sin(a - 0.2f) * 13); }
                    p.Dot(20, 26, 10, c); p.Dot(20, 26, 3.5f, C("#2a2420"));
                    p.Ring(34, 13, 5, 5, 1.6f, D(c, 0.8f)); p.Line(28, 31, 38, 38, 1.2f, D(c, 0.7f));
                    break;
                case "brick":
                    p.Poly(c, 7, 12, 32, 12, 32, 22, 7, 22);
                    p.Poly(L(c, 0.25f), 7, 22, 32, 22, 40, 28, 15, 28);
                    p.Poly(D(c, 0.7f), 32, 12, 40, 18, 40, 28, 32, 22);
                    break;
                case "arrows":
                    for (int k = 0; k < 3; k++)
                    {
                        float o = k * 6;
                        if (kind == "arrows") { p.Line(8 + o, 37, 28 + o, 13, 0.9f, wood); p.Poly(C("#d8d0c0"), 8 + o, 37, 6 + o, 33, 10 + o, 35); p.Poly(C("#d8d0c0"), 8 + o, 37, 12 + o, 39, 10 + o, 35); }
                        p.Poly(c, 26 + o, 12, 34 + o, 7, 30 + o, 16);
                    }
                    break;
                case "rod":
                    p.Line(9, 40, 38, 8, 1.1f, wood); p.Line(38, 8, 41, 2, 0.4f, C("#e0e0e0"));
                    p.Ring(15, 30, 2.8f, 2.8f, 0.8f, steel);
                    break;
                case "net":
                    for (int k = 0; k < 5; k++) { p.Line(10 + k * 7, 12, 10 + k * 7, 36, 0.7f, c); p.Line(10, 12 + k * 6, 38, 12 + k * 6, 0.7f, c); }
                    p.Ring(24, 36, 14, 2, 1, wood, 0, 0, 180);
                    break;
                case "needle":
                    p.Line(14, 36, 36, 12, 0.9f, c); p.Ring(34.5f, 13.5f, 1.4f, 2.4f, 0.4f, D(c, 0.6f), -45);
                    p.Line(34, 14, 40, 24, 0.4f, C("#e0d0b0")); p.Line(40, 24, 34, 32, 0.4f, C("#e0d0b0"));
                    break;
                case "thread":
                    p.Poly(wood, 15, 7, 33, 7, 33, 11, 15, 11);
                    p.Poly(c, 18, 11, 30, 11, 30, 33, 18, 33);
                    for (int k = 0; k < 6; k++) p.Line(18, 13 + k * 3.6f, 30, 15 + k * 3.6f, 0.4f, D(c, 0.75f));
                    p.Poly(wood, 15, 33, 33, 33, 33, 37, 15, 37);
                    p.Line(30, 20, 39, 14, 0.4f, c);
                    break;
                case "key":
                    p.Ring(14, 30, 6.5f, 6.5f, 1.7f, c);
                    p.Line(19, 26, 39, 10, 1.5f, c);
                    p.Line(33, 14, 37, 19, 1.2f, c); p.Line(37, 11, 40, 15, 1.2f, c);
                    break;
                case "mask":
                    p.Poly(c, 13, 32, 35, 32, 34, 18, 24, 8, 14, 18);
                    p.Poly(c, 13, 30, 4, 36, 14, 24); p.Poly(c, 35, 30, 44, 36, 34, 24);
                    p.Ell(19.5f, 24, 2.6f, 1.8f, dark, -15); p.Ell(28.5f, 24, 2.6f, 1.8f, dark, 15);
                    p.Line(20, 15, 28, 15, 0.6f, dark);
                    break;

                // ---------------- armour ----------------
                case "shield":
                    p.Poly(steel, 9, 39, 39, 39, 39, 24, 34, 12, 24, 4, 14, 12, 9, 24);
                    p.Poly(c, 11, 37, 37, 37, 37, 24, 32.5f, 13, 24, 6.5f, 15.5f, 13, 11, 24);
                    p.Line(24, 35, 24, 9, 1, L(c, 0.45f)); p.Line(13, 27, 35, 27, 1, L(c, 0.45f));
                    p.Dot(24, 27, 2.6f, gold);
                    break;
                case "helm":
                    p.ClipBottom = 19; p.Ell(24, 22, 12.5f, 15, c); p.ClipBottom = -99;
                    p.Poly(D(c, 0.9f), 11.5f, 23, 17, 23, 17, 9, 13, 11);
                    p.Poly(D(c, 0.9f), 31, 23, 36.5f, 23, 35, 11, 31, 9);
                    p.Poly(C("#1a1816"), 17, 22, 31, 22, 31, 10, 17, 10);
                    p.Poly(L(c, 0.15f), 22.6f, 24, 25.4f, 24, 25, 12, 23, 12);
                    p.Line(12, 24, 36, 24, 1.2f, L(c, 0.25f));
                    p.Hi(18, 32, 2, 3);
                    break;
                case "platebody":
                case "body":
                case "robe":
                    if (kind == "robe") p.Poly(c, 15, 38, 33, 38, 40, 31, 36, 29, 39, 4, 9, 4, 12, 29, 8, 31);
                    else p.Poly(c, 15, 38, 33, 38, 42, 32, 40, 24, 34, 27, 33, 7, 15, 7, 14, 27, 8, 24, 6, 32);
                    p.Ell(24, 38, 5, 2.4f, C("#1a1816"));
                    if (kind == "platebody") { foreach (var y in new[] { 22f, 16f, 11f }) p.Line(16, y, 32, y, 0.5f, D(c, 0.65f)); p.Line(24, 36, 24, 8, 0.5f, L(c, 0.3f)); p.Hi(19, 30, 2.5f, 3); }
                    else if (kind == "robe") { p.Line(14, 22, 34, 22, 1.2f, gold); p.Line(24, 36, 24, 5, 0.5f, D(c, 0.7f)); }
                    else { p.Line(15, 12, 33, 12, 1, D(c, 0.65f)); for (int k = 0; k < 5; k++) p.Line(24, 34 - k * 4, 24, 32 - k * 4, 0.4f, D(c, 0.5f)); }
                    break;
                case "platelegs":
                case "legs":
                    p.Poly(c, 13, 38, 35, 38, 36, 5, 27, 5, 24, 26, 21, 5, 12, 5);
                    p.Line(13, 36.5f, 35, 36.5f, 1.2f, D(c, 0.65f));
                    if (kind == "platelegs") { p.Ell(17, 18, 3.2f, 2.2f, L(c, 0.25f)); p.Ell(31, 18, 3.2f, 2.2f, L(c, 0.25f)); }
                    break;
                case "gloves":
                    p.Poly(D(c, 0.8f), 13, 5, 29, 5, 29, 12, 13, 12);
                    p.Poly(c, 14, 12, 30, 12, 31, 25, 13, 25);
                    p.Line(15, 24, 15, 33, 1.9f, c); p.Line(19.5f, 24, 19.5f, 36, 1.9f, c); p.Line(24, 24, 24, 36, 1.9f, c); p.Line(28.5f, 24, 28.5f, 33, 1.9f, c);
                    p.Line(30, 15, 37, 23, 2.1f, c);
                    break;
                case "boots":
                    p.Poly(c, 13, 37, 27, 37, 27, 15, 36, 12, 39, 8, 39, 5, 11, 5, 12, 9);
                    p.Poly(L(c, 0.2f), 12, 33, 28, 33, 28, 39, 12, 39);
                    p.Line(11, 5.5f, 39, 5.5f, 1, C("#1a1816"));
                    break;
                case "cowl":
                    p.Poly(c, 9, 6, 39, 6, 37, 24, 31, 36, 24, 40, 17, 36, 11, 24);
                    p.Ell(24, 20, 7, 9, C("#1a1816"));
                    break;
                case "cap":
                    p.ClipBottom = 15; p.Ell(24, 16, 12, 13, c); p.ClipBottom = -99;
                    p.Line(12, 16, 36, 16, 1.7f, D(c, 0.8f)); p.Dot(24, 30, 2.6f, L(c, 0.3f));
                    break;
                case "wizardhat":
                    p.Ell(24, 10, 17, 4.2f, D(c, 0.85f));
                    p.Poly(c, 13, 11, 35, 11, 27, 30, 35, 41, 22, 31);
                    p.Line(14, 13, 34, 13, 1.3f, gold); p.Dot(24, 21, 1.5f, gold);
                    break;
                case "circlet":
                    p.Ring(24, 22, 12.5f, 5.5f, 1.4f, c);
                    p.Poly(c, 20, 17, 28, 17, 24, 27); p.Poly(C("#6ab0ff"), 22, 19, 26, 19, 24, 24);
                    break;
                case "cape":
                case "patchwork":
                case "starcape":
                    {
                        var trim = string.IsNullOrEmpty(d.Trim) ? gold : C(d.Trim);
                        p.Poly(c, 15, 38, 33, 38, 39, 7, 31, 5, 24, 7, 17, 5, 9, 7);
                        if (kind == "patchwork")
                        {
                            p.Poly(trim, 15, 30, 22, 30, 22, 23, 15, 23); p.Poly(D(c, 0.7f), 26, 26, 33, 26, 33, 18, 26, 18);
                            p.Poly(L(c, 0.25f), 18, 17, 25, 17, 25, 10, 18, 10); p.Poly(trim, 29, 13, 35, 13, 36, 7, 29, 7);
                        }
                        else if (kind == "starcape")
                            foreach (var (x, y, r) in new[] { (19f, 30f, 1.6f), (28f, 33f, 1.2f), (24f, 24f, 2f), (16f, 16f, 1.3f), (31f, 19f, 1.7f), (22f, 11f, 1.2f), (34f, 10f, 1.3f) })
                            { p.Dot(x, y, r, trim); p.Line(x - r * 1.8f, y, x + r * 1.8f, y, 0.35f, trim); p.Line(x, y - r * 1.8f, x, y + r * 1.8f, 0.35f, trim); }
                        else { p.Line(19, 34, 16, 9, 0.5f, D(c, 0.75f)); p.Line(29, 34, 32, 9, 0.5f, D(c, 0.75f)); p.Line(24, 34, 24, 8, 0.5f, D(c, 0.75f)); }
                        if (!string.IsNullOrEmpty(d.Trim)) p.Poly(trim, 9, 7, 17, 5, 24, 7, 31, 5, 39, 7, 38.5f, 10, 31, 8.2f, 24, 10, 17, 8.2f, 9.5f, 10);   // the hem
                        p.Ell(24, 38, 9, 2, L(c, 0.2f)); p.Dot(24, 37.5f, 2, trim);
                    }
                    break;
                case "wings":
                case "phoenix":
                    {
                        var trim = string.IsNullOrEmpty(d.Trim) ? gold : C(d.Trim);
                        if (kind == "phoenix")
                            foreach (var sx in new[] { -1f, 1f })
                                for (int f = 0; f < 5; f++)
                                {
                                    float ang = (25 + f * 22) * Mathf.Deg2Rad;
                                    p.Line(24 + sx * 2, 34, 24 + sx * (2 + Mathf.Sin(ang) * 21), 34 - Mathf.Cos(ang) * 21 + 8, 3.2f, f % 2 == 0 ? c : trim);
                                }
                        foreach (var sx in new[] { -1f, 1f })
                        {
                            float X(float x) => 24 + sx * x;
                            p.Poly(c, X(1), 36, X(9), 40, X(19), 38, X(21), 26, X(18), 14, X(14), 6, X(10), 12, X(6), 8, X(4), 18, X(1), 14);
                            for (int f = 0; f < 4; f++) p.Line(X(3 + f * 1.5f), 33 - f, X(8 + f * 3.5f), 13 - f * 1.2f, 0.7f, trim);
                            p.Poly(trim, X(9), 40, X(19), 38, X(17), 35, X(9), 37);
                        }
                        p.Dot(24, 37, 2.2f, trim);
                    }
                    break;
                case "sunhat":
                    {
                        var band = string.IsNullOrEmpty(d.Trim) ? D(c, 0.6f) : C(d.Trim);
                        p.Ell(24, 15, 21, 6, D(c, 0.85f));
                        p.ClipBottom = 15; p.Ell(24, 16, 10.5f, 13, c); p.ClipBottom = -99;
                        p.Line(13.6f, 19, 34.4f, 19, 2.6f, band);
                        for (int i = 0; i < 5; i++) p.Line(8 + i * 8, 13, 10 + i * 8, 17, 0.4f, D(c, 0.7f));
                    }
                    break;
                case "jester":
                    {
                        var other = string.IsNullOrEmpty(d.Trim) ? gold : C(d.Trim);
                        p.Poly(c, 13, 14, 24, 14, 24, 26, 15, 34, 6, 38, 10, 30);
                        p.Poly(L(c, 0.35f), 24, 14, 35, 14, 38, 30, 42, 38, 33, 34, 24, 26);
                        p.Ell(24, 12, 12, 3.6f, D(c, 0.6f));
                        p.Dot(6, 38, 3, other); p.Dot(42, 38, 3, other); p.Hi(5, 39.5f, 0.8f, 0.8f); p.Hi(41, 39.5f, 0.8f, 0.8f);
                    }
                    break;
                case "garland":
                    {
                        var leaf = C("#3f8a3a"); var other = string.IsNullOrEmpty(d.Trim) ? C("#ffffff") : C(d.Trim);
                        p.Ring(24, 22, 14, 7, 2.2f, leaf);
                        for (int i = 0; i < 10; i++)
                        {
                            float a = i * Mathf.PI / 5; float x = 24 + Mathf.Cos(a) * 14, y = 22 + Mathf.Sin(a) * 7;
                            p.Dot(x, y, 2.8f, i % 2 == 0 ? c : other); p.Dot(x, y, 1, C("#f5c542"));
                        }
                    }
                    break;
                case "antlers":
                    {
                        var horn = string.IsNullOrEmpty(d.Trim) ? bone : C(d.Trim);
                        p.Poly(c, 11, 6, 37, 6, 35, 22, 30, 31, 24, 33, 18, 31, 13, 22);
                        p.Ell(24, 18, 6, 8, C("#1a1816"));
                        foreach (var sx in new[] { -1f, 1f })
                        {
                            float X(float x) => 24 + sx * x;
                            p.Line(X(7), 30, X(13), 40, 1.6f, horn); p.Line(X(13), 40, X(19), 42, 1.3f, horn);
                            p.Line(X(10), 35, X(5), 42, 1.1f, horn); p.Line(X(13), 40, X(14), 43, 1.1f, horn); p.Line(X(16), 41, X(21), 38, 1, horn);
                        }
                    }
                    break;
                case "spikecrown":
                    p.Poly(c, 10, 10, 38, 10, 38, 17, 10, 17);
                    for (int i = 0; i < 5; i++) { float x = 11 + i * 6.5f; p.Poly(i % 2 == 0 ? L(c, 0.3f) : c, x - 3, 16, x + 3, 16, x, i % 2 == 0 ? 36 : 28); }
                    p.Line(10, 13.5f, 38, 13.5f, 1, L(c, 0.5f)); p.Dot(24, 13.5f, 2, C("#6ab0ff"));
                    break;
                case "halo":
                    p.Ring(24, 24, 16, 7, 3.2f, L(c, 0.1f));
                    p.Ring(24, 24, 16, 7, 1.2f, Color.white);
                    p.Ring(24, 24, 19, 9.5f, 0.6f, new Color(c.r, c.g, c.b, 0.45f));
                    break;
                case "amulet":
                    p.Ring(24, 30, 11, 12, 0.6f, gold, 0, 0, 180);
                    p.Dot(24, 15, 6.5f, gold);
                    p.Poly(c, 24, 21, 29, 15, 24, 9, 19, 15);
                    p.Hi(22.5f, 16.5f, 1, 1.4f);
                    break;
                case "bones":
                    p.Line(14, 34, 34, 14, 2.5f, c); p.Dot(13, 37, 3.2f, c); p.Dot(11, 33, 3.2f, c); p.Dot(37, 15, 3.2f, c); p.Dot(35, 11, 3.2f, c);
                    break;
                case "feather":
                    p.Line(14, 38, 34, 10, 0.8f, C("#dddddd"));
                    p.Poly(c, 30, 11, 35, 9, 31, 22, 22, 32, 18, 32, 20, 26);
                    p.Line(16, 35, 33, 11, 0.4f, L(c, 0.5f));
                    break;
                case "banner":
                    p.Line(16, 40, 16, 6, 1.4f, wood); p.Dot(16, 41, 1.6f, gold);
                    p.Poly(c, 17, 38, 36, 38, 36, 18, 31, 22, 26, 18, 17, 18);
                    p.Line(22, 34, 31, 26, 0.9f, L(c, 0.45f)); p.Line(22, 26, 31, 34, 0.9f, L(c, 0.45f));
                    break;
                case "ore":
                    p.Poly(C("#6e6a64"), 8, 12, 11, 28, 21, 36, 34, 33, 41, 21, 34, 9, 18, 6);
                    p.Poly(C("#827d76"), 11, 28, 21, 36, 34, 33, 25, 25);
                    foreach (var (x, y) in new[] { (16f, 15f), (27f, 15f), (32f, 25f), (19f, 26f), (24f, 30f) })
                        p.Poly(c, x, y, x + 3.4f, y + 1.4f, x + 1.4f, y + 3.8f, x - 2, y + 2.2f);
                    break;
                case "bar":
                    p.Poly(c, 7, 12, 32, 12, 29, 20, 10, 20);
                    p.Poly(L(c, 0.3f), 10, 20, 29, 20, 35, 26, 16, 26);
                    p.Poly(D(c, 0.7f), 32, 12, 38, 18, 35, 26, 29, 20);
                    p.Line(14, 23, 28, 23, 0.4f, L(c, 0.6f));
                    break;
                case "log":
                    p.Line(8, 18, 36, 31, 7, D(c, 0.8f));
                    for (int k = 0; k < 4; k++) p.Line(10 + k * 6, 14 + k * 2.8f, 15 + k * 6, 16 + k * 2.8f, 0.5f, D(c, 0.5f));
                    p.Ell(37, 31, 6.2f, 7, Color.Lerp(c, C("#e0c090"), 0.6f), 25);
                    p.Ring(37, 31, 3.5f, 4, 0.4f, D(c, 0.7f), 25); p.Dot(37, 31, 0.8f, D(c, 0.6f));
                    break;
                default:
                    p.Poly(c, 15, 9, 11, 24, 18, 37, 27, 41, 37, 28, 31, 11);
                    p.Hi(22, 30, 1.5f, 3);
                    break;
            }
        }

        /// <summary>A tiny raster painter in a 48x48 design grid (y up), scaled to the icon size, with soft edges.</summary>
        sealed class Painter
        {
            const float K = S / 48f;
            readonly Color[] _px = new Color[S * S];
            public float ClipTop = 99, ClipBottom = -99;   // in design units: nothing drawn above / below
            public bool Flip;                               // mirror top to bottom (weapons drawn head-down)
            float Fy(float y) => Flip ? 48 - y : y;

            void Blend(int i, int j, Color col, float a)
            {
                if (a <= 0 || i < 0 || j < 0 || i >= S || j >= S) return;
                float fy = Fy((j + 0.5f) / K);
                if (fy > ClipTop || fy < ClipBottom) return;
                a = Mathf.Clamp01(a);
                var o = _px[j * S + i];
                if (o.a <= 0) { _px[j * S + i] = new Color(col.r, col.g, col.b, a); return; }
                _px[j * S + i] = new Color(Mathf.Lerp(o.r, col.r, a), Mathf.Lerp(o.g, col.g, a), Mathf.Lerp(o.b, col.b, a), o.a + a * (1 - o.a));
            }

            static Color Shade(Color c, float t) { var s = c * (0.8f + 0.38f * Mathf.Clamp01(t)); s.a = 1; return s; }

            public void Dot(float x, float y, float r, Color col) => Ell(x, y, r, r, col);

            public void Ell(float x, float y, float rx, float ry, Color col, float rotDeg = 0)
            {
                if (Flip) { y = 48 - y; rotDeg = -rotDeg; }
                float X = x * K, Y = y * K, RX = rx * K, RY = ry * K, ext = Mathf.Max(RX, RY) + 1.5f;
                float cs = Mathf.Cos(-rotDeg * Mathf.Deg2Rad), sn = Mathf.Sin(-rotDeg * Mathf.Deg2Rad);
                for (int j = (int)(Y - ext); j <= (int)(Y + ext); j++)
                    for (int i = (int)(X - ext); i <= (int)(X + ext); i++)
                    {
                        float dx = i + 0.5f - X, dy = j + 0.5f - Y;
                        float u = dx * cs - dy * sn, v = dx * sn + dy * cs;
                        float q = Mathf.Sqrt(u * u / (RX * RX) + v * v / (RY * RY));
                        float a = (1 - q) * Mathf.Min(RX, RY) + 0.5f;
                        if (a > 0) Blend(i, j, Shade(col, (dy + ext) / (2 * ext)), a);
                    }
            }

            public void Line(float x0, float y0, float x1, float y1, float w, Color col)
            {
                if (Flip) { y0 = 48 - y0; y1 = 48 - y1; Flip = false; LineRaw(x0, y0, x1, y1, w, col); Flip = true; return; }
                LineRaw(x0, y0, x1, y1, w, col);
            }

            void LineRaw(float x0, float y0, float x1, float y1, float w, Color col)
            {
                int n = (int)(Vector2.Distance(new Vector2(x0, y0), new Vector2(x1, y1)) * K * 1.2f) + 1;
                for (int k = 0; k <= n; k++) { float f = k / (float)n; Dot(Mathf.Lerp(x0, x1, f), Mathf.Lerp(y0, y1, f), w, col); }
            }

            /// <summary>An ellipse outline (or an arc of it, degrees from a0 to a1), optionally turned.</summary>
            public void Ring(float x, float y, float rx, float ry, float w, Color col, float rotDeg = 0, float a0 = 0, float a1 = 360)
            {
                if (Flip) { y = 48 - y; rotDeg = -rotDeg; float t = a0; a0 = -a1; a1 = -t; Flip = false; Ring(x, y, rx, ry, w, col, rotDeg, a0, a1); Flip = true; return; }
                float cs = Mathf.Cos(rotDeg * Mathf.Deg2Rad), sn = Mathf.Sin(rotDeg * Mathf.Deg2Rad);
                int n = (int)((Mathf.Max(rx, ry) * K) * Mathf.Abs(a1 - a0) * Mathf.Deg2Rad * 1.3f) + 2;
                for (int k = 0; k <= n; k++)
                {
                    float a = Mathf.Lerp(a0, a1, k / (float)n) * Mathf.Deg2Rad;
                    float u = Mathf.Cos(a) * rx, v = Mathf.Sin(a) * ry;
                    Dot(x + u * cs - v * sn, y + u * sn + v * cs, w, col);
                }
            }

            /// <summary>A filled polygon (x,y pairs), lit from above, with 4x supersampled edges.</summary>
            public void Poly(Color col, params float[] xy)
            {
                if (Flip) { xy = (float[])xy.Clone(); for (int k = 1; k < xy.Length; k += 2) xy[k] = 48 - xy[k]; Flip = false; Poly(col, xy); Flip = true; return; }
                int n = xy.Length / 2;
                float minX = 99, maxX = -99, minY = 99, maxY = -99;
                for (int k = 0; k < n; k++) { minX = Mathf.Min(minX, xy[2 * k]); maxX = Mathf.Max(maxX, xy[2 * k]); minY = Mathf.Min(minY, xy[2 * k + 1]); maxY = Mathf.Max(maxY, xy[2 * k + 1]); }
                for (int j = (int)(minY * K) - 1; j <= (int)(maxY * K) + 1; j++)
                    for (int i = (int)(minX * K) - 1; i <= (int)(maxX * K) + 1; i++)
                    {
                        int hits = 0;
                        for (int s = 0; s < 4; s++)
                        {
                            float px = (i + 0.25f + 0.5f * (s & 1)) / K, py = (j + 0.25f + 0.5f * (s >> 1)) / K;
                            if (Inside(xy, n, px, py)) hits++;
                        }
                        if (hits > 0) Blend(i, j, Shade(col, ((j + 0.5f) / K - minY) / Mathf.Max(1, maxY - minY)), hits / 4f);
                    }
            }

            static bool Inside(float[] xy, int n, float x, float y)
            {
                bool inside = false;
                for (int a = 0, b = n - 1; a < n; b = a++)
                {
                    float xa = xy[2 * a], ya = xy[2 * a + 1], xb = xy[2 * b], yb = xy[2 * b + 1];
                    if ((ya > y) != (yb > y) && x < (xb - xa) * (y - ya) / (yb - ya) + xa) inside = !inside;
                }
                return inside;
            }

            /// <summary>A soft white gleam, only over paint already there.</summary>
            public void Hi(float x, float y, float rx, float ry)
            {
                if (Flip) y = 48 - y;
                float X = x * K, Y = y * K, RX = rx * K, RY = ry * K;
                for (int j = (int)(Y - RY - 1); j <= (int)(Y + RY + 1); j++)
                    for (int i = (int)(X - RX - 1); i <= (int)(X + RX + 1); i++)
                    {
                        if (i < 0 || j < 0 || i >= S || j >= S || _px[j * S + i].a < 0.5f) continue;
                        float dx = (i + 0.5f - X) / RX, dy = (j + 0.5f - Y) / RY;
                        float a = 1 - Mathf.Sqrt(dx * dx + dy * dy);
                        if (a > 0) Blend(i, j, Color.white, a * 0.6f);
                    }
            }

            /// <summary>A rune's element, carved big enough to read at a glance.</summary>
            public void Element(string id, Color g, Color stone)
            {
                if (id.StartsWith("air")) { Line(11, 30, 26, 30, 1.3f, g); Ring(26, 33, 3, 3, 1.3f, g, 0, -90, 180); Line(13, 23, 33, 23, 1.3f, g); Ring(33, 20, 3, 3, 1.3f, g, 0, -180, 90); Line(15, 16, 27, 16, 1.3f, g); }
                else if (id.StartsWith("water")) { Poly(g, 24, 36, 30.5f, 24, 31, 18, 27.5f, 13, 20.5f, 13, 17, 18, 17.5f, 24); Ell(21.5f, 19, 1.3f, 2.4f, stone); }
                else if (id.StartsWith("earth")) { Poly(g, 11, 14, 37, 14, 28, 33, 23.5f, 26, 19.5f, 30); Poly(stone, 25.5f, 29, 28, 33, 30.5f, 28.5f, 28, 27); }
                else if (id.StartsWith("fire")) { Poly(g, 24, 37, 30, 28, 32, 20, 28, 13, 20, 13, 16, 20, 18, 27, 21, 24, 22, 30); Poly(stone, 24, 25, 26.5f, 20, 25, 15.5f, 23, 15.5f, 21.5f, 19); }
                else if (id.StartsWith("mind")) { Ell(24, 24, 12, 6.5f, g); Dot(24, 24, 3.8f, stone); Dot(24, 24, 1.6f, g); }
                else if (id.StartsWith("chaos")) { for (int k = 0; k <= 80; k++) { float a = k * 0.2f, r = 1.2f + k * 0.13f; Dot(24 + Mathf.Cos(a) * r, 24 + Mathf.Sin(a) * r, 1.25f, g); } }
                else if (id.StartsWith("storm")) Poly(g, 28, 37, 17, 23, 23, 23, 19, 11, 31, 27, 25, 27, 32, 37);
                else if (id.StartsWith("void")) { Ring(24, 24, 9, 9, 1.8f, g); Dot(24, 24, 4.5f, C("#120a1c")); }
                else { Line(18, 31, 30, 17, 1.4f, g); Line(30, 31, 18, 17, 1.4f, g); }
            }

            /// <summary>The painting with a dark outline round it.</summary>
            public Color[] Outlined()
            {
                var outp = (Color[])_px.Clone();
                for (int j = 1; j < S - 1; j++)
                    for (int i = 1; i < S - 1; i++)
                    {
                        if (_px[j * S + i].a > 0.4f) continue;
                        float n = Mathf.Max(Mathf.Max(_px[j * S + i - 1].a, _px[j * S + i + 1].a), Mathf.Max(_px[(j - 1) * S + i].a, _px[(j + 1) * S + i].a));
                        if (n > 0.4f) outp[j * S + i] = new Color(0.05f, 0.04f, 0.03f, 0.9f);
                    }
                return outp;
            }
        }
    }
}
