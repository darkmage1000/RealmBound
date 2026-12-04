using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace RealmBound.EditorTools
{
    /// <summary>
    /// Draws the RealmBound app icon procedurally (no external art): a gold realm ring around dusk
    /// mountains with an upright sword. Writes PNGs to Assets/RealmBound/Art/Icon and assigns them to the
    /// Android adaptive / round / legacy slots and the default icon. Also turns the Unity splash off.
    /// Menu: RealmBound > Bake App Icon.
    /// </summary>
    public static class AppIconBaker
    {
        const int Size = 1024;
        const string Dir = "Assets/RealmBound/Art/Icon";

        [MenuItem("RealmBound/Bake App Icon")]
        public static void Bake()
        {
            Directory.CreateDirectory(Dir);
            // Adaptive layers: Android masks the 108dp canvas to a shape; keep the emblem in the central 66%.
            var bg = Write("icon_background", (u, v) => Background(u, v));
            var fg = Write("icon_foreground", (u, v) => Emblem(u, v, 1f));
            // Legacy / round: one flattened picture, emblem a bit bigger since no launcher crops it.
            var legacy = Write("icon_legacy", (u, v) => Mask(Over(Background(u, v), Emblem(u, v, 1.38f)), RoundedSquare(u, v, 0.5f, 0.11f)));
            var round = Write("icon_round", (u, v) => Mask(Over(Background(u, v), Emblem(u, v, 1.38f)), Circle(u, v, 0.5f)));

            var nt = NamedBuildTarget.Android;
            Assign(nt, AndroidPlatformIconKind.Adaptive, bg, fg);
            Assign(nt, AndroidPlatformIconKind.Round, round);
            Assign(nt, AndroidPlatformIconKind.Legacy, legacy);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { legacy }, IconKind.Any);

            // Private app: no "Made with Unity" splash (allowed on every plan since Unity 6).
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            AssetDatabase.SaveAssets();
            Debug.Log("RealmBound app icon baked and assigned; splash screen off.");
        }

        delegate Color Shader(float u, float v);

        static Texture2D Write(string name, Shader shade)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var px = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    // 2x2 supersampling on top of the analytic edges
                    // (averaged premultiplied so transparent samples don't darken edges)
                    Color c = Color.clear;
                    for (int sy = 0; sy < 2; sy++)
                        for (int sx = 0; sx < 2; sx++)
                        {
                            Color s = shade((x + 0.25f + sx * 0.5f) / Size - 0.5f, (y + 0.25f + sy * 0.5f) / Size - 0.5f);
                            c += new Color(s.r * s.a, s.g * s.a, s.b * s.a, s.a);
                        }
                    if (c.a > 0) { c.r /= c.a; c.g /= c.a; c.b /= c.a; }
                    c.a /= 4f;
                    px[y * Size + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            string path = $"{Dir}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.maxTextureSize = Size;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void Assign(NamedBuildTarget nt, PlatformIconKind kind, params Texture2D[] layers)
        {
            var icons = PlayerSettings.GetPlatformIcons(nt, kind);
            foreach (var ic in icons) ic.SetTextures(layers);
            PlayerSettings.SetPlatformIcons(nt, kind, icons);
        }

        // ---------- drawing helpers (u, v in [-0.5, 0.5], v up) ----------

        const float Px = 1f / Size;
        static float Fill(float d) => Mathf.Clamp01(0.5f - d / Px);          // signed distance -> coverage
        static Color Over(Color under, Color over)
        {
            float a = over.a + under.a * (1 - over.a);
            if (a <= 0) return Color.clear;
            Color c = (over * over.a + under * under.a * (1 - over.a)) / a;
            c.a = a;
            return c;
        }
        static Color Paint(Color under, Color col, float coverage) { col.a *= coverage; return Over(under, col); }
        static Color Mask(Color c, float coverage) { c.a *= coverage; return c; }
        static float Circle(float u, float v, float r) => Fill(Mathf.Sqrt(u * u + v * v) - r);
        static float RoundedSquare(float u, float v, float half, float r)
        {
            float qx = Mathf.Abs(u) - half + r, qy = Mathf.Abs(v) - half + r;
            float outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude;
            return Fill(outside + Mathf.Min(Mathf.Max(qx, qy), 0) - r);
        }
        static float BoxD(float u, float v, float cx, float cy, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(u - cx) - hx + r, qy = Mathf.Abs(v - cy) - hy + r;
            return new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
        }
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
        static float Hash(int x, int y) { uint n = (uint)(x * 374761393 + y * 668265263); n = (n ^ (n >> 13)) * 1274126177u; return (n ^ (n >> 16)) / 4294967295f; }

        // ---------- the picture ----------

        static Color Background(float u, float v)
        {
            float d = new Vector2(u, v - 0.08f).magnitude;
            Color c = Color.Lerp(Hex("#2c5872"), Hex("#11142e"), Smooth(0, 0.72f, d));
            // a few faint stars in the corners
            int gx = Mathf.FloorToInt((u + 0.5f) * 28), gy = Mathf.FloorToInt((v + 0.5f) * 28);
            if (Hash(gx, gy) > 0.86f)
            {
                float sx = (gx + 0.2f + 0.6f * Hash(gy, gx)) / 28f - 0.5f, sy = (gy + 0.2f + 0.6f * Hash(gx + 7, gy)) / 28f - 0.5f;
                float s = Fill(new Vector2(u - sx, v - sy).magnitude - 0.0035f) * Mathf.Clamp01((d - 0.3f) * 4f);
                c = Color.Lerp(c, Hex("#dfe8ff"), s * 0.8f);
            }
            return c;
        }

        static Color Emblem(float u, float v, float scale)
        {
            u /= scale; v /= scale;
            Color c = Color.clear;
            float r = Mathf.Sqrt(u * u + v * v);
            const float ringR = 0.285f, ringT = 0.03f, inner = ringR - ringT * 0.5f;

            // dusk sky inside the ring
            Color sky = Color.Lerp(Hex("#f2a25a"), Hex("#283a6e"), Smooth(-0.12f, 0.24f, v));
            sky = Color.Lerp(sky, Hex("#ffd08a"), Mathf.Clamp01(1 - new Vector2(u + 0.03f, v + 0.02f).magnitude / 0.13f) * 0.6f); // low sun glow
            c = Paint(c, sky, Fill(r - inner));

            // mountains: two peaks, lit from the left, snow caps, dark foothills
            float hA = 0.115f - Mathf.Abs(u + 0.055f) * 1.25f;   // big peak
            float hB = 0.035f - Mathf.Abs(u - 0.135f) * 1.05f;   // small peak
            float h = Mathf.Max(hA, hB);
            bool onA = hA >= hB;
            float slope = onA ? 1.25f : 1.05f;
            float dm = (v - h) / Mathf.Sqrt(1 + slope * slope);
            float lit = onA ? (u < -0.055f ? 1 : 0) : (u < 0.135f ? 1 : 0);
            Color rock = Color.Lerp(Hex("#6f7f98"), Hex("#b8c6d8"), lit);
            float peak = onA ? 0.115f : 0.035f;
            float snowLine = peak - 0.06f + 0.012f * Mathf.Sin(u * 90f);
            if (v > snowLine) rock = Color.Lerp(Hex("#c9d4e6"), Hex("#ffffff"), lit);
            float inDisk = Fill(r - inner);
            c = Paint(c, rock, Fill(dm) * inDisk);
            float hill = -0.075f + 0.018f * Mathf.Sin(u * 38f + 1.3f) + 0.01f * Mathf.Sin(u * 91f);
            c = Paint(c, Color.Lerp(Hex("#1f3b3e"), Hex("#2f5650"), Mathf.Clamp01((v + 0.3f) * 3)), Fill(v - hill) * inDisk);

            // gold ring
            Color gold = Color.Lerp(Hex("#a8691c"), Hex("#ffd772"), Mathf.Clamp01(0.5f + v * 1.6f - u * 0.6f));
            c = Paint(c, Hex("#2a1a0a"), Fill(Mathf.Abs(r - ringR) - ringT * 0.5f - 0.007f) * 0.85f);
            c = Paint(c, gold, Fill(Mathf.Abs(r - ringR) - ringT * 0.5f));

            // sword: outline first, then pieces
            float blade = Blade(u, v), guard = BoxD(u, v, 0, -0.125f, 0.105f, 0.019f, 0.012f);
            float grip = BoxD(u, v, 0, -0.195f, 0.017f, 0.055f, 0.006f);
            float pommel = new Vector2(u, v + 0.272f).magnitude - 0.03f;
            float all = Mathf.Min(Mathf.Min(blade, guard), Mathf.Min(grip, pommel));
            c = Paint(c, Hex("#140c06"), Fill(all - 0.011f));
            Color steel = u < 0 ? Color.Lerp(Hex("#dfe7f2"), Hex("#ffffff"), Mathf.Clamp01(v * 3)) : Hex("#93a2b8");
            c = Paint(c, steel, Fill(blade));
            c = Paint(c, Hex("#6d7d94"), Fill(Mathf.Max(Mathf.Abs(u) - 0.005f, Mathf.Max(v - 0.17f, -0.105f - v))) * 0.8f); // fuller
            c = Paint(c, Hex("#4a2c17"), Fill(grip));
            for (int i = 0; i < 4; i++) c = Paint(c, Hex("#2d190c"), Fill(Mathf.Max(Mathf.Abs(v + 0.16f + i * 0.024f) - 0.004f, Mathf.Abs(u) - 0.017f)) * Fill(grip)); // wraps
            c = Paint(c, gold, Fill(guard));
            c = Paint(c, gold, Fill(pommel));
            c = Paint(c, Hex("#7fe3ff"), Fill(new Vector2(u, v + 0.125f).magnitude - 0.011f)); // gem in the guard
            return c;
        }

        static float Blade(float u, float v)
        {
            const float top = 0.27f, taperStart = 0.16f, half = 0.029f, bottom = -0.11f;
            // width goes negative past the tip so the outline closes to a point instead of a square cap
            float w = v < taperStart ? half : half * (top - v) / (top - taperStart);
            const float k = half / (top - taperStart);
            float side = v < taperStart ? Mathf.Abs(u) - w : (Mathf.Abs(u) - w) / Mathf.Sqrt(1 + k * k);
            return Mathf.Max(side, bottom - v);
        }
    }
}
