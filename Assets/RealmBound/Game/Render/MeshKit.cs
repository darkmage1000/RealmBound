using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealmBound.Game.Render
{
    /// <summary>Builds vertex-coloured meshes for the stylised look. Everything shares one lit material.</summary>
    public class MeshBuilder
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Color> C = new List<Color>();
        public readonly List<int> T = new List<int>();
        Matrix4x4 _m = Matrix4x4.identity;
        public Matrix4x4 M { get => _m; set { _m = value; Parts?.Add((T.Count, value)); } }
        /// <summary>When set: where each placement (each change of <see cref="M"/>) starts in <see cref="T"/>, so the layout can tell the props in one merged mesh apart.</summary>
        public List<(int firstIndex, Matrix4x4 at)> Parts;

        public int Count => V.Count;

        int Vert(Vector3 p, Vector3 n, Color c)
        {
            V.Add(M.MultiplyPoint3x4(p));
            N.Add(M.MultiplyVector(n).normalized);
            C.Add(c);
            return V.Count - 1;
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            int i0 = Vert(a, n, col), i1 = Vert(b, n, col), i2 = Vert(c, n, col), i3 = Vert(d, n, col);
            T.Add(i0); T.Add(i1); T.Add(i2); T.Add(i0); T.Add(i2); T.Add(i3);
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            int i0 = Vert(a, n, col), i1 = Vert(b, n, col), i2 = Vert(c, n, col);
            T.Add(i0); T.Add(i1); T.Add(i2);
        }

        public void Box(Vector3 center, Vector3 size, Color col, Color? top = null)
        {
            var h = size * 0.5f; var c = center;
            Vector3 p(float x, float y, float z) => c + new Vector3(x * h.x, y * h.y, z * h.z);
            var t = top ?? col;
            Quad(p(-1, 1, -1), p(-1, 1, 1), p(1, 1, 1), p(1, 1, -1), t);       // top
            Quad(p(-1, -1, 1), p(-1, -1, -1), p(1, -1, -1), p(1, -1, 1), col * 0.8f);  // bottom
            Quad(p(-1, -1, -1), p(-1, 1, -1), p(1, 1, -1), p(1, -1, -1), col); // -z
            Quad(p(1, -1, 1), p(1, 1, 1), p(-1, 1, 1), p(-1, -1, 1), col);     // +z
            Quad(p(-1, -1, 1), p(-1, 1, 1), p(-1, 1, -1), p(-1, -1, -1), col); // -x
            Quad(p(1, -1, -1), p(1, 1, -1), p(1, 1, 1), p(1, -1, 1), col);     // +x
        }

        /// <summary>Gabled roof: ridge along X.</summary>
        public void Roof(Vector3 baseCenter, float width, float depth, float height, float overhang, Color col)
        {
            float w = width / 2 + overhang, d = depth / 2 + overhang;
            var c = baseCenter;
            Vector3 a = c + new Vector3(-w, 0, -d), b = c + new Vector3(w, 0, -d), e = c + new Vector3(w, 0, d), f = c + new Vector3(-w, 0, d);
            Vector3 r0 = c + new Vector3(-w, height, 0), r1 = c + new Vector3(w, height, 0);
            Quad(a, r0, r1, b, col);
            Quad(e, r1, r0, f, col * 0.85f);
            var gable = col * 0.7f;
            Tri(f, r0, a, gable);
            Tri(b, r1, e, gable);
        }

        public void Cylinder(Vector3 bottom, float r0, float r1, float height, int seg, Color col, bool caps = true, Color? capCol = null)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * Mathf.PI * 2 / seg, a1 = (i + 1) * Mathf.PI * 2 / seg;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                var p0 = bottom + d0 * r0; var p1 = bottom + d1 * r0;
                var q0 = bottom + Vector3.up * height + d0 * r1; var q1 = bottom + Vector3.up * height + d1 * r1;
                // smooth-ish side normals
                int s = V.Count;
                Vert(p0, d0, col); Vert(q0, d0, col); Vert(q1, d1, col); Vert(p1, d1, col);
                T.Add(s); T.Add(s + 1); T.Add(s + 2); T.Add(s); T.Add(s + 2); T.Add(s + 3);
                if (caps)
                {
                    var cc = capCol ?? col;
                    if (r1 > 0.001f) Tri(bottom + Vector3.up * height, q1, q0, cc);
                    if (r0 > 0.001f) Tri(bottom, p0, p1, cc * 0.8f);
                }
            }
        }

        public void Sphere(Vector3 center, Vector3 radius, int lat, int lon, Color col, System.Func<Vector3, Color> colorFn = null, float jitter = 0, int seed = 0)
        {
            var rnd = new System.Random(seed);
            int start = V.Count;
            for (int y = 0; y <= lat; y++)
            {
                float v = y / (float)lat;
                float phi = v * Mathf.PI;
                for (int x = 0; x <= lon; x++)
                {
                    float u = x / (float)lon;
                    float th = u * Mathf.PI * 2;
                    var d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    float j = 1f;
                    if (jitter > 0 && y > 0 && y < lat && x < lon) j += (float)(rnd.NextDouble() * 2 - 1) * jitter;
                    var p = center + Vector3.Scale(d * j, radius);
                    Vert(p, d, colorFn != null ? colorFn(d) : col);
                }
            }
            // weld the seam jitter
            for (int y = 1; y < lat; y++) { int a = start + y * (lon + 1); V[a + lon] = V[a]; }
            for (int y = 0; y < lat; y++)
                for (int x = 0; x < lon; x++)
                {
                    int a = start + y * (lon + 1) + x, b = a + lon + 1;
                    T.Add(a); T.Add(a + 1); T.Add(b);
                    T.Add(a + 1); T.Add(b + 1); T.Add(b);
                }
        }

        public void Cone(Vector3 bottom, float r, float h, int seg, Color col) => Cylinder(bottom, r, 0.0001f, h, seg, col, true);

        /// <summary>Appends a whole mesh (vertices, normals, colours, triangles) at the current matrix.</summary>
        public void Append(Vector3[] v, Vector3[] n, Color[] c, int[] t)
        {
            int start = V.Count;
            // a mirroring matrix turns the faces inside out; wind them the other way to keep them facing out
            bool flip = M.determinant < 0;
            // normals go through the inverse transpose, so a model stretched to fit (a roof, a wall) still lights right
            var nm = M.inverse.transpose;
            for (int i = 0; i < v.Length; i++) { V.Add(M.MultiplyPoint3x4(v[i])); N.Add(nm.MultiplyVector(n[i]).normalized); C.Add(c[i]); }
            for (int i = 0; i < t.Length; i += 3)
            {
                T.Add(start + t[i]);
                if (flip) { T.Add(start + t[i + 2]); T.Add(start + t[i + 1]); }
                else { T.Add(start + t[i + 1]); T.Add(start + t[i + 2]); }
            }
        }

        public Mesh Build(string name = "rb_mesh", bool recalcNormals = false)
        {
            var m = new Mesh { name = name };
            if (V.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetTriangles(T, 0);
            if (recalcNormals) m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    public static class MeshKit
    {
        static Material _lit, _water, _glow;
        static readonly Dictionary<string, Mesh> _cache = new Dictionary<string, Mesh>();

        public static Material Lit
        {
            get
            {
                if (_lit == null)
                {
                    _lit = Resources.Load<Material>("Materials/RB_Lit");
                    if (_lit == null) _lit = new Material(Shader.Find("RealmBound/VertexLit") ?? Shader.Find("Universal Render Pipeline/Lit"));
                    _lit.enableInstancing = true;
                }
                return _lit;
            }
        }

        public static Material Water
        {
            get
            {
                if (_water == null)
                {
                    _water = Resources.Load<Material>("Materials/RB_Water");
                    if (_water == null) _water = new Material(Shader.Find("RealmBound/Water"));
                }
                return _water;
            }
        }

        static Material _glass;
        /// <summary>See-through glass (bank partitions, windows). Falls back to a pale opaque pane if the shader is missing.</summary>
        public static Material GlassPane
        {
            get
            {
                if (_glass == null)
                {
                    _glass = Resources.Load<Material>("Materials/RB_Glass");
                    if (_glass == null) { var sh = Shader.Find("RealmBound/Glass"); _glass = sh != null ? new Material(sh) : new Material(Lit); }
                }
                return _glass;
            }
        }

        /// <summary>Emissive variant for fires, furnaces, magic.</summary>
        static readonly Dictionary<Color, Material> _glows = new Dictionary<Color, Material>();
        public static Material Glow(Color c)
        {
            if (_glows.TryGetValue(c, out var m) && m != null) return m;
            m = new Material(Lit);
            m.SetColor("_Emission", c);
            _glows[c] = m;
            return m;
        }

        public static Mesh Cached(string key, System.Func<Mesh> make)
        {
            if (!_cache.TryGetValue(key, out var m) || m == null) _cache[key] = m = make();
            return m;
        }

        public static Mesh Box(Color c) => Cached("box" + c, () => { var b = new MeshBuilder(); b.Box(Vector3.zero, Vector3.one, c); return b.Build("box"); });
        public static Mesh Ball(Color c, int lat = 8, int lon = 12) => Cached($"ball{c}{lat}", () => { var b = new MeshBuilder(); b.Sphere(Vector3.zero, Vector3.one * 0.5f, lat, lon, c); return b.Build("ball"); });
        public static Mesh Capsule(Color c) => Cached("cap" + c, () =>
        {
            var b = new MeshBuilder();
            b.Cylinder(new Vector3(0, -0.25f, 0), 0.5f, 0.5f, 0.5f, 10, c, false);
            b.Sphere(new Vector3(0, 0.25f, 0), Vector3.one * 0.5f, 6, 10, c);
            b.Sphere(new Vector3(0, -0.25f, 0), Vector3.one * 0.5f, 6, 10, c);
            return b.Build("capsule");
        });
        public static Mesh Tube(Color c, float taper = 1f) => Cached($"tube{c}{taper}", () => { var b = new MeshBuilder(); b.Cylinder(new Vector3(0, -0.5f, 0), 0.5f, 0.5f * taper, 1f, 10, c); return b.Build("tube"); });

        public static GameObject Part(string name, Transform parent, Mesh mesh, Vector3 localPos, Vector3 localScale, Quaternion? rot = null, Material mat = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat ?? Lit;
            return go;
        }

        public static GameObject Spawn(string name, Mesh mesh, Transform parent, Vector3 worldPos, Material mat = null, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat ?? Lit;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        public static Color Hex(string hex, Color fallback = default)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c)) return c;
            return fallback == default ? Color.gray : fallback;
        }

        public static Color Vary(Color c, System.Random r, float amt = 0.08f) =>
            new Color(Mathf.Clamp01(c.r + (float)(r.NextDouble() - 0.5) * amt), Mathf.Clamp01(c.g + (float)(r.NextDouble() - 0.5) * amt), Mathf.Clamp01(c.b + (float)(r.NextDouble() - 0.5) * amt), 1);
    }
}
