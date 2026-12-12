using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Sim;
using RealmBound.Game.World;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Builds the whole 3D world (no play mode, no saves) and lists what stands inside something else: resources in buildings,
    /// waystones or scenery, and spots where people stand, work or walk that are inside something solid.</summary>
    public static class WorldAudit
    {
        public class Hit { public string Kind, Item, Loc, Into; public Vector3 Pos; public override string ToString() => $"{Kind} {Item} @ {Loc} in {Into} ({Pos.x:0},{Pos.z:0})"; }
        class Thing { public string Kind, Id, Loc; public Vector3 Pos; public float R; public Transform Own; }

        public static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        public static List<Hit> Run(out GameObject root, out WorldLayout layout)
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 7, 20, 0);
            WorldFactory.CreateHuman(sim, "Auditor", new RealmBound.Core.Model.Appearance());   // the world needs a player to build (gates ask who may open them)
            var L = layout = new WorldLayout(db);
            root = new GameObject("WorldAudit") { hideFlags = HideFlags.DontSave };
            var builder = new WorldBuilder(sim, L, root.transform);
            builder.Build();

            var things = new List<Thing>();
            foreach (var v in builder.NodeViews)
            {
                if (v.Def.Model == "fishspot") continue;
                float r = v.Def.Model == "rock" ? 1.1f : v.Def.Model == "tree" ? 0.7f : 0.8f;
                things.Add(new Thing { Kind = "node", Id = v.Def.Id, Loc = v.Location, Pos = v.transform.position, R = r, Own = v.transform });
            }
            foreach (var l in db.LocationList)
            {
                foreach (var n in l.Npcs) things.Add(new Thing { Kind = "npc", Id = n.Id, Loc = l.Id, Pos = L.NpcPos(n.Id), R = 0.3f });
                foreach (var m in l.Monsters) for (int i = 0; i < m.Count; i++) things.Add(new Thing { Kind = "monster", Id = m.Monster, Loc = l.Id, Pos = L.MonsterHome(l.Id, m.Monster, i), R = 0.4f });
                for (int a = 1; a <= 40; a++) things.Add(new Thing { Kind = "idle", Id = "person", Loc = l.Id, Pos = L.IdleSpot(l.Id, a * 37), R = 0.25f });
                foreach (var np in l.Nodes)
                {
                    var nd = db.Nodes[np.Node]; if (nd.Model == "fishspot") continue;
                    for (int i = 0; i < np.Count; i++)
                    {
                        var own = builder.NodeViews.FirstOrDefault(v => v.Location == l.Id && v.Def.Id == np.Node && v.Index == i);   // standing up against your own rock is fine
                        if (own == null) continue;
                        for (int a = 0; a < 7; a++) things.Add(new Thing { Kind = "worker", Id = np.Node, Loc = l.Id, Pos = L.WorkSpot(L.NodePos(l.Id, np.Node, i), L.Center(l.Id), a, 1.5f), R = 0.15f, Own = own.transform });
                    }
                }
                foreach (var to in l.Links)
                    for (int k = 0; k <= 40; k++)
                        things.Add(new Thing { Kind = "walker", Id = "to " + to, Loc = l.Id, Pos = L.AlongRoute(new List<string> { l.Id, to }, k / 40f, 2), R = 0.2f });
            }

            foreach (var (loc, station, pos) in L.Stations())
                things.Add(new Thing { Kind = "station", Id = station, Loc = loc, Pos = pos, R = 0.8f, Own = Stations(root, pos) });

            var hits = new List<Hit>(); var seen = new HashSet<string>();
            void Add(Thing t, string into)
            {
                if (seen.Add(t.Kind + t.Id + t.Loc + t.Pos + into)) hits.Add(new Hit { Kind = t.Kind, Item = t.Id, Loc = t.Loc, Into = into, Pos = t.Pos });
            }

            // against the solid boxes (buildings, fountains, stations, counters, rocks)
            Physics.SyncTransforms();
            foreach (var c in root.GetComponentsInChildren<BoxCollider>())
            {
                var it = c.GetComponent<Interactable>();
                if (it != null && (it.Kind == InteractKind.Ground || it.Kind == InteractKind.Gate || it.Kind == InteractKind.Door)) continue;
                var centre = c.transform.TransformPoint(c.center); var half = Vector3.Scale(c.size, c.transform.lossyScale) / 2; var inv = Quaternion.Inverse(c.transform.rotation);
                string name = Name(c.transform);
                foreach (var t in things)
                {
                    if (Mathf.Abs(t.Pos.x - centre.x) > 30 || Mathf.Abs(t.Pos.z - centre.z) > 30 || t.Own != null && (c.transform == t.Own || c.transform.IsChildOf(t.Own))) continue;
                    var q = inv * (t.Pos + Vector3.up - centre);
                    if (Mathf.Abs(q.y) > half.y + 1f) continue;
                    float dx = Mathf.Max(0, Mathf.Abs(q.x) - half.x), dz = Mathf.Max(0, Mathf.Abs(q.z) - half.z);
                    if (dx * dx + dz * dz < t.R * t.R) Add(t, "solid " + name);
                }
            }

            // against the look of everything else, at body height (scenery without a collider)
            const float cell = 2f;
            var grid = new Dictionary<long, List<Thing>>();
            long Key(float x, float z) => ((long)Mathf.FloorToInt(x / cell) << 32) ^ (uint)Mathf.FloorToInt(z / cell);
            foreach (var t in things)
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
                {
                    long k = Key(t.Pos.x + i * cell, t.Pos.z + j * cell);
                    if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<Thing>();
                    list.Add(t);
                }
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || mf.name == "chunk" || mf.name == "water" || mf.name == "ripple" || mf.name == "bubbles") continue;
                if (mf.GetComponentInParent<RealmBound.Game.Characters.CharacterRig>() != null) continue;
                var vs = mf.sharedMesh.vertices; var ts = mf.sharedMesh.triangles; var m = mf.transform.localToWorldMatrix;
                string name = Name(mf.transform);
                for (int i = 0; i < ts.Length; i += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(vs[ts[i]]), b = m.MultiplyPoint3x4(vs[ts[i + 1]]), c = m.MultiplyPoint3x4(vs[ts[i + 2]]);
                    float len = Mathf.Max((a - b).magnitude, (b - c).magnitude, (c - a).magnitude);
                    int n = Mathf.Clamp(Mathf.CeilToInt(len / 0.6f), 1, 40);
                    for (int u = 0; u <= n; u++) for (int v = 0; v <= n - u; v++)
                    {
                        var p = a + (b - a) * (u / (float)n) + (c - a) * (v / (float)n);
                        if (!grid.TryGetValue(Key(p.x, p.z), out var near)) continue;
                        foreach (var t in near)
                        {
                            float dy = p.y - t.Pos.y, dx = p.x - t.Pos.x, dz = p.z - t.Pos.z;
                            if (dy < 0.4f || dy > 1.9f || dx * dx + dz * dz > t.R * t.R || t.Own != null && mf.transform.IsChildOf(t.Own)) continue;
                            Add(t, "look " + name);
                        }
                    }
                }
            }
            return hits;
        }

        static Transform Stations(GameObject root, Vector3 pos) => root.GetComponentsInChildren<Interactable>().Where(i => i.Kind == InteractKind.Station).OrderBy(i => (i.transform.position - pos).sqrMagnitude).First().transform;

        /// <summary>Pictures of places from above and to the side, each with a crowd of people where they would idle (blue) and the quest-givers.</summary>
        public static string Shots(string dir, params string[] places)
        {
            Run(out var root, out var L);
            System.IO.Directory.CreateDirectory(dir);
            var sun = new GameObject("sun") { hideFlags = HideFlags.DontSave }; sun.transform.rotation = Quaternion.Euler(50, -30, 0);
            var li = sun.AddComponent<Light>(); li.type = LightType.Directional; li.intensity = 1.2f; li.shadows = LightShadows.Soft;
            var cgo = new GameObject("cam") { hideFlags = HideFlags.DontSave }; var cam = cgo.AddComponent<Camera>(); cam.farClipPlane = 400; cam.fieldOfView = 50;
            var rt = new RenderTexture(1100, 700, 24); cam.targetTexture = rt;
            try
            {
                foreach (var spec in places)
                {
                    var bits = spec.Split(':'); var id = bits[0]; float dist = bits.Length > 1 ? float.Parse(bits[1]) : 22f;
                    for (int a = 1; a <= 14; a++)
                    {
                        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule); body.transform.SetParent(root.transform, false);
                        body.transform.localScale = new Vector3(0.5f, 0.85f, 0.5f); body.transform.position = L.IdleSpot(id, a * 37) + Vector3.up * 0.85f;
                        var mpb = new MaterialPropertyBlock(); mpb.SetColor("_BaseColor", new Color(0.2f, 0.4f, 1f)); body.GetComponent<Renderer>().SetPropertyBlock(mpb);
                    }
                    var c = L.Center(id);
                    cgo.transform.position = c + new Vector3(0.35f, 0.95f, -0.9f).normalized * dist; cgo.transform.LookAt(c + Vector3.up);
                    cam.Render();
                    RenderTexture.active = rt; var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = null;
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, id + ".png"), tex.EncodeToPNG()); Object.DestroyImmediate(tex);
                }
            }
            finally { cam.targetTexture = null; rt.Release(); Object.DestroyImmediate(cgo); Object.DestroyImmediate(sun); Object.DestroyImmediate(root); }
            return string.Join(", ", places);
        }

        /// <summary>Bakes the walkable mesh around each place and checks that nobody can walk through its fountain and every resource can be walked to.</summary>
        public static string Walkable(out int throughFountain, out int unreachable)
        {
            throughFountain = unreachable = 0;
            Run(out var root, out var L);
            var sb = new System.Text.StringBuilder();
            try
            {
                foreach (var l in L.Db.LocationList)
                {
                    if (l.Underground || !string.IsNullOrEmpty(l.Inside) || l.Nodes.Count == 0 && !L.Fountains.Contains(l.Id)) continue;
                    var nav = RealmBound.Game.Player.NavBaker.BakePatch(L, root.transform, L.Center(l.Id));
                    try
                    {
                        if (L.Fountains.Contains(l.Id))
                        {
                            var c = L.Center(l.Id);
                            for (int a = 0; a < 16; a++) for (float r = 0; r <= 2.8f; r += 0.7f)
                                if (UnityEngine.AI.NavMesh.SamplePosition(c + new Vector3(Mathf.Cos(a * 0.3927f) * r, 0.3f, Mathf.Sin(a * 0.3927f) * r), out _, 0.3f, UnityEngine.AI.NavMesh.AllAreas)) { throughFountain++; sb.AppendLine($"walkable inside {l.Id}'s fountain, {r:0.0} from its centre"); a = 99; break; }
                        }
                        // start from where a traveller arrives
                        var start = L.IdleSpot(l.Id, 5);
                        if (!UnityEngine.AI.NavMesh.SamplePosition(start, out var from, 8f, UnityEngine.AI.NavMesh.AllAreas)) { sb.AppendLine($"nowhere to stand at {l.Id}"); unreachable++; continue; }
                        foreach (var np in l.Nodes)
                        {
                            if (L.Db.Nodes[np.Node].Model == "fishspot") continue;
                            for (int i = 0; i < np.Count; i++)
                            {
                                var node = L.NodePos(l.Id, np.Node, i); var path = new UnityEngine.AI.NavMeshPath(); bool ok = false;
                                for (int a = 0; a < 7 && !ok; a++)
                                    ok = UnityEngine.AI.NavMesh.SamplePosition(L.WorkSpot(node, L.Center(l.Id), a, 1.7f), out var to, 1.2f, UnityEngine.AI.NavMesh.AllAreas)
                                         && UnityEngine.AI.NavMesh.CalculatePath(from.position, to.position, UnityEngine.AI.NavMesh.AllAreas, path) && path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
                                if (!ok) { unreachable++; sb.AppendLine($"can't walk to {np.Node} {i} at {l.Id} ({node.x:0},{node.z:0}); from ({from.position.x:0},{from.position.z:0}) {path.status}, ground {node.y:0.0}, steepest near {Steep(L, node):0} deg"); }
                                float far = Vector2.Distance(new Vector2(node.x, node.z), new Vector2(l.X, l.Z));
                                if (far > l.Radius * 1.6f + 4) sb.AppendLine($"note: {np.Node} {i} is {far:0} m from the middle of {l.Id} (radius {l.Radius:0})");
                            }
                        }
                    }
                    finally { UnityEngine.AI.NavMesh.RemoveNavMeshData(nav); }
                }
            }
            finally { Object.DestroyImmediate(root); }
            return sb.ToString();
        }

        static float Steep(WorldLayout L, Vector3 p)
        {
            float s = 0; for (int a = 0; a < 8; a++) s = Mathf.Max(s, Mathf.Abs(L.Sample(p.x + Mathf.Cos(a * 0.785f) * 2f, p.z + Mathf.Sin(a * 0.785f) * 2f) - p.y) / 2f);
            return Mathf.Atan(s) * Mathf.Rad2Deg;
        }

        static string Name(Transform t)
        {
            while (t.parent != null && (t.name == "col" || t.name == "part" || t.name.Length < 3)) t = t.parent;
            string s = t.name; var cut = System.Text.RegularExpressions.Regex.Replace(s, " \\d+$", "");
            return t.parent != null ? cut + "/" + t.parent.name : cut;
        }

        public static string Report(int examples = 4)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var hits = Run(out var root, out _);
            Object.DestroyImmediate(root);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"{hits.Count} overlaps in {sw.Elapsed.TotalSeconds:0}s");
            foreach (var g in hits.GroupBy(h => h.Kind).OrderBy(g => g.Key))
            {
                sb.AppendLine($"== {g.Key}: {g.Count()}");
                foreach (var h in g.GroupBy(x => x.Loc + " <- " + x.Into).OrderByDescending(x => x.Count()).Take(45)) sb.AppendLine($"   {h.Count(),3}  {h.Key}  [{string.Join(", ", h.Select(x => x.Item).Distinct().Take(examples))}]");
            }
            return sb.ToString();
        }
    }
}
