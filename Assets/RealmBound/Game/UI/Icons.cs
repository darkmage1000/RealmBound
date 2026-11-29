using System.Collections.Generic;
using RealmBound.Core.Content;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.UI
{
    /// <summary>Procedurally painted item icons (shape from the item's model, colour from its definition).</summary>
    public static class Icons
    {
        static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
        const int S = 48;

        public static Sprite For(ItemDef d)
        {
            if (d == null) return null;
            if (_cache.TryGetValue(d.Id, out var sp)) return sp;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[S * S];
            var c = MeshKit.Hex(d.Color);
            var wood = MeshKit.Hex("#7a5232");
            void Dot(float x, float y, float r, Color col)
            {
                for (int j = Mathf.Max(0, (int)(y - r - 1)); j < Mathf.Min(S, (int)(y + r + 2)); j++)
                    for (int i = Mathf.Max(0, (int)(x - r - 1)); i < Mathf.Min(S, (int)(x + r + 2)); i++)
                    {
                        float dd = Mathf.Sqrt((i - x) * (i - x) + (j - y) * (j - y));
                        float a = Mathf.Clamp01(r - dd + 0.5f);
                        if (a <= 0) continue;
                        var shade = col * (0.8f + 0.35f * Mathf.Clamp01((j - y + r) / (2 * r)));
                        shade.a = 1;
                        px[j * S + i] = Color.Lerp(px[j * S + i], shade, a);
                    }
            }
            void Line(float x0, float y0, float x1, float y1, float w, Color col)
            {
                int n = (int)(Vector2.Distance(new Vector2(x0, y0), new Vector2(x1, y1)) * 1.5f) + 1;
                for (int k = 0; k <= n; k++) { float f = k / (float)n; Dot(Mathf.Lerp(x0, x1, f), Mathf.Lerp(y0, y1, f), w, col); }
            }
            switch (d.Model)
            {
                case "ore": Dot(20, 20, 11, MeshKit.Hex("#7a7670")); Dot(30, 24, 10, MeshKit.Hex("#6a6660")); Dot(18, 23, 4, c); Dot(29, 27, 4, c); Dot(25, 15, 3, c); break;
                case "bar": for (int k = 0; k < 6; k++) Line(10 + k, 16 + k, 36 + k, 24 + k, 2.5f, c); Line(12, 22, 38, 30, 1.2f, c * 1.3f); break;
                case "log": Line(8, 18, 38, 30, 7, wood); Dot(38, 30, 7, MeshKit.Hex("#d9b07a")); Dot(38, 30, 3, MeshKit.Hex("#a07a4a")); px[0] = px[0]; Line(8, 18, 38, 30, 2, c); break;
                case "fish": Dot(22, 24, 9, c); Dot(30, 24, 7, c); Line(36, 24, 43, 30, 3, c); Line(36, 24, 43, 18, 3, c); Dot(16, 26, 1.5f, Color.black); break;
                case "meat": Dot(24, 24, 11, c); Dot(24, 24, 5, c * 1.3f); Line(32, 30, 40, 38, 2.5f, MeshKit.Hex("#f0e8d8")); break;
                case "bread": Dot(24, 22, 12, c); Line(16, 26, 20, 20, 1, c * 0.7f); Line(24, 28, 28, 22, 1, c * 0.7f); break;
                case "coins": Dot(18, 18, 7, c); Dot(28, 20, 7, c * 0.9f); Dot(23, 28, 7, c * 1.05f); break;
                case "rune": Dot(24, 24, 12, MeshKit.Hex("#8a8478")); Line(19, 18, 29, 30, 1.5f, c); Line(29, 18, 19, 30, 1.5f, c); Dot(24, 24, 3, c); break;
                case "dagger": Line(14, 34, 20, 28, 2.5f, wood); Line(17, 25, 23, 31, 1.5f, MeshKit.Hex("#d9b44a")); Line(21, 28, 34, 15, 2.5f, c); break;
                case "sword": Line(10, 38, 16, 32, 2.5f, wood); Line(12, 28, 20, 36, 1.5f, MeshKit.Hex("#d9b44a")); Line(17, 31, 39, 9, 3, c); break;
                case "battleaxe": Line(12, 40, 34, 12, 2, wood); Dot(32, 14, 8, c); Dot(26, 20, 4, c); break;
                case "pickaxe": Line(14, 40, 30, 14, 2, wood); Line(20, 8, 40, 22, 2.5f, c); break;
                case "axe": Line(14, 40, 30, 14, 2, wood); Dot(31, 15, 6, c); break;
                case "hammer": Line(14, 40, 28, 18, 2, wood); Line(22, 12, 34, 22, 4.5f, c); break;
                case "helm": Dot(24, 22, 12, c); for (int i = 12; i < 37; i++) px[14 * S + i] = Color.clear; Line(24, 22, 24, 12, 1.5f, c * 0.7f); break;
                case "shield": Dot(24, 26, 13, c); Dot(24, 26, 4, MeshKit.Hex("#d9b44a")); break;
                case "platebody": case "body": case "robe": Dot(24, 26, 11, c); Dot(14, 32, 5, c); Dot(34, 32, 5, c); Line(24, 18, 24, 36, 1, c * 0.7f); break;
                case "platelegs": case "legs": Line(19, 34, 19, 12, 5, c); Line(29, 34, 29, 12, 5, c); Line(17, 34, 31, 34, 3, c * 0.9f); break;
                case "gloves": Dot(20, 22, 6, c); Dot(28, 26, 6, c); break;
                case "boots": Line(16, 34, 16, 20, 4, c); Line(16, 18, 26, 18, 4, c); Line(30, 34, 30, 22, 4, c); break;
                case "cowl": case "cap": case "wizardhat": Dot(24, 20, 11, c); Line(24, 26, 24, 40, 2, c); break;
                case "circlet": for (int k = 0; k < 24; k++) { float a = k / 24f * Mathf.PI * 2; Dot(24 + Mathf.Cos(a) * 11, 24 + Mathf.Sin(a) * 6, 2, c); } break;
                case "cape": Line(16, 38, 32, 38, 3, c); Line(16, 38, 18, 10, 3, c); Line(32, 38, 30, 10, 3, c); Line(18, 24, 30, 24, 6, c); break;
                case "amulet": for (int k = 0; k < 16; k++) { float a = k / 16f * Mathf.PI; Dot(24 + Mathf.Cos(a) * 12, 34 - Mathf.Sin(a) * 4, 1, MeshKit.Hex("#d9b44a")); } Dot(24, 18, 6, c); break;
                case "bow": for (int k = 0; k <= 20; k++) { float a = (k / 20f - 0.5f) * 2.4f; Dot(20 + Mathf.Cos(a) * 14, 24 + Mathf.Sin(a) * 16, 1.8f, c); } Line(32, 10, 32, 38, 0.6f, MeshKit.Hex("#f0e6d0")); break;
                case "staff": Line(12, 40, 34, 10, 2, wood); Dot(35, 9, 5, c); break;
                case "arrows": case "arrowheads": for (int k = 0; k < 3; k++) { Line(10 + k * 6, 38, 30 + k * 6, 10, 1, wood); Dot(31 + k * 6, 10, 2.5f, c); } break;
                case "hide": Dot(24, 24, 13, c); Dot(14, 14, 4, c); Dot(34, 14, 4, c); Dot(14, 34, 4, c); Dot(34, 34, 4, c); break;
                case "feather": Line(14, 38, 34, 10, 1, MeshKit.Hex("#bbbbbb")); for (int k = 0; k < 8; k++) Line(18 + k * 2, 32 - k * 3, 24 + k * 2, 34 - k * 3, 1.5f, c); break;
                case "net": for (int k = 0; k < 5; k++) { Line(10 + k * 7, 12, 10 + k * 7, 36, 0.7f, c); Line(10, 12 + k * 6, 38, 12 + k * 6, 0.7f, c); } break;
                case "rod": Line(10, 40, 38, 8, 1.2f, wood); break;
                case "pot": Dot(24, 26, 12, c); for (int k = 0; k < 4; k++) Line(14 + k * 6, 16, 14 + k * 6, 36, 0.8f, c * 0.6f); break;
                case "spear": Line(10, 40, 34, 12, 1.5f, wood); Dot(36, 10, 4, c); break;
                case "bones": Line(14, 34, 34, 14, 2.5f, c); Dot(13, 35, 3.5f, c); Dot(35, 13, 3.5f, c); break;
                case "thread": Dot(24, 24, 9, c); Line(18, 20, 30, 28, 1, c * 0.7f); break;
                case "needle": Line(14, 36, 36, 12, 1, c); break;
                case "banner": Line(16, 40, 16, 8, 1.5f, wood); Line(18, 12, 36, 18, 5, c); break;
                case "fragment": Dot(24, 24, 9, c); Line(18, 18, 30, 30, 1, Color.black); break;
                default: Dot(24, 24, 11, c); break;
            }
            // dark outline
            var outp = (Color[])px.Clone();
            for (int j = 1; j < S - 1; j++)
                for (int i = 1; i < S - 1; i++)
                {
                    if (px[j * S + i].a > 0.4f) continue;
                    float n = Mathf.Max(Mathf.Max(px[j * S + i - 1].a, px[j * S + i + 1].a), Mathf.Max(px[(j - 1) * S + i].a, px[(j + 1) * S + i].a));
                    if (n > 0.4f) outp[j * S + i] = new Color(0.05f, 0.04f, 0.03f, 0.9f);
                }
            t.SetPixels(outp);
            t.Apply();
            sp = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
            _cache[d.Id] = sp;
            return sp;
        }
    }
}
