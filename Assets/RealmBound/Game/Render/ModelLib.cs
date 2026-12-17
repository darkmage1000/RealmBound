using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace RealmBound.Game.Render
{
    /// <summary>
    /// Parts modelled in Blender (scripts in Tools/Blender) and stored as Resources/Models/&lt;folder&gt;/&lt;name&gt;.bytes.
    /// A part is split into colour zones ("skin", "cloth", "metal"...); a zone named "cloth*0.8" is the cloth colour
    /// darkened. <see cref="Get"/> recolours a part by zone and caches the mesh per colour, so one model serves every
    /// skin tone, shirt and metal. Vertex colours and one shared material, like everything else in the game.
    /// </summary>
    public static class ModelLib
    {
        class Model
        {
            public string[] Zone, Base; public float[] Mult; public Color[] Default;
            public Vector3[] V, N; public byte[] Z; public float[] Shade; public int[] T;
        }

        static readonly Dictionary<string, Model> _models = new Dictionary<string, Model>();
        static readonly HashSet<string> _missing = new HashSet<string>();
        /// <summary>Off: every caller falls back to its procedural mesh (for comparing, or if a model is broken).</summary>
        public static bool Enabled = true;

        static Model Load(string path)
        {
            if (_models.TryGetValue(path, out var m)) return m;
            if (_missing.Contains(path)) return null;
            var ta = Resources.Load<TextAsset>("Models/" + path);
            if (ta == null) { _missing.Add(path); return null; }
            try
            {
                using (var r = new BinaryReader(new MemoryStream(ta.bytes)))
                {
                    if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "RBM1") throw new InvalidDataException("not a RealmBound model");
                    int zc = r.ReadUInt16();
                    m = new Model { Zone = new string[zc], Base = new string[zc], Mult = new float[zc], Default = new Color[zc] };
                    for (int i = 0; i < zc; i++)
                    {
                        var name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                        m.Zone[i] = name;
                        int star = name.IndexOf('*');
                        m.Base[i] = star < 0 ? name : name.Substring(0, star);
                        m.Mult[i] = star < 0 ? 1f : float.Parse(name.Substring(star + 1), System.Globalization.CultureInfo.InvariantCulture);
                        m.Default[i] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), 255);
                    }
                    int vc = (int)r.ReadUInt32();
                    m.V = new Vector3[vc]; m.N = new Vector3[vc]; m.Z = new byte[vc]; m.Shade = new float[vc];
                    for (int i = 0; i < vc; i++)
                    {
                        m.V[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        m.N[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        m.Z[i] = r.ReadByte(); m.Shade[i] = r.ReadByte() / 128f;
                    }
                    int ic = (int)r.ReadUInt32();
                    m.T = new int[ic];
                    for (int i = 0; i < ic; i++) m.T[i] = r.ReadUInt16();
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[ModelLib] {path}: {e.Message}");
                _missing.Add(path); return null;
            }
            _models[path] = m;
            return m;
        }

        public static bool Has(string path) => Enabled && Load(path) != null;

        /// <summary>
        /// Appends the part into a merged mesh at the builder's current matrix, coloured by zone (zone colours as in
        /// <see cref="Get"/>; a null colour keeps the model's own), and optionally per vertex: perVertex(local position,
        /// colour) for veins in a rock. Nothing is cached per colour, so every tree in a forest can have its own green.
        /// False (and nothing added) if there is no such model.
        /// </summary>
        public static bool Append(MeshBuilder b, string path, System.Func<string, Color?> zone = null, System.Func<Vector3, Color, Color> perVertex = null)
        {
            if (!Enabled) return false;
            var m = Load(path);
            if (m == null) return false;
            var col = new Color[m.Zone.Length];
            for (int i = 0; i < col.Length; i++)
            {
                var exact = zone?.Invoke(m.Zone[i]);
                if (exact.HasValue) { col[i] = exact.Value; continue; }
                var baseCol = m.Base[i] != m.Zone[i] ? zone?.Invoke(m.Base[i]) : null;
                if (baseCol.HasValue) { var c = baseCol.Value * m.Mult[i]; col[i] = new Color(Mathf.Min(c.r, 1f), Mathf.Min(c.g, 1f), Mathf.Min(c.b, 1f), 1f); }
                else col[i] = m.Default[i];
            }
            var colors = new Color[m.V.Length];
            for (int i = 0; i < colors.Length; i++) colors[i] = col[m.Z[i] < col.Length ? m.Z[i] : 0];
            if (perVertex != null)   // coloured by each face's middle, so a faceted rock's veins follow its facets
                for (int t = 0; t < m.T.Length; t += 3)
                {
                    int a = m.T[t], b2 = m.T[t + 1], c3 = m.T[t + 2];
                    var c = perVertex((m.V[a] + m.V[b2] + m.V[c3]) / 3f, colors[a]);
                    colors[a] = colors[b2] = colors[c3] = c;
                }
            for (int i = 0; i < colors.Length; i++) { var c = colors[i] * m.Shade[i]; c.a = 1; colors[i] = c; }
            b.Append(m.V, m.N, colors, m.T);
            return true;
        }

        /// <summary>The part coloured by zone: each (zone, colour) pair sets a zone; "zone*k" zones follow their base
        /// zone's colour times k unless set themselves; any zone not mentioned keeps the model's own colour.</summary>
        public static Mesh Get(string path, params (string zone, Color c)[] zones)
        {
            if (!Enabled) return null;
            var m = Load(path);
            if (m == null) return null;
            var key = new StringBuilder("model:").Append(path);
            foreach (var z in zones) key.Append('|').Append(z.zone).Append(z.c);
            return MeshKit.Cached(key.ToString(), () => Build(m, path, zones));
        }

        static Mesh Build(Model m, string path, (string zone, Color c)[] zones)
        {
            var col = new Color[m.Zone.Length];
            for (int i = 0; i < col.Length; i++)
            {
                col[i] = m.Default[i];
                bool exact = false;
                foreach (var z in zones) if (z.zone == m.Zone[i]) { col[i] = z.c; exact = true; }
                if (exact) continue;
                foreach (var z in zones)
                    if (z.zone == m.Base[i]) { var c = z.c * m.Mult[i]; col[i] = new Color(Mathf.Min(c.r, 1f), Mathf.Min(c.g, 1f), Mathf.Min(c.b, 1f), 1f); }
            }
            var colors = new Color[m.V.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                var c = col[m.Z[i] < col.Length ? m.Z[i] : 0] * m.Shade[i];
                c.a = 1; colors[i] = c;
            }
            var mesh = new Mesh { name = path };
            mesh.vertices = m.V; mesh.normals = m.N; mesh.colors = colors; mesh.triangles = m.T;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
