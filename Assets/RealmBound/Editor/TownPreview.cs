using System.Collections.Generic;
using System.IO;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Render;
using RealmBound.Game.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealmBound.EditorTools
{
    /// <summary>
    /// Builds the whole world in edit mode (nothing is saved) and photographs places in it, for judging buildings and
    /// walls as they stand in town. From MCP execute_code:
    /// <c>TownPreview.Shots(path, "brackenford_square:60:30:22", "@-384,210:30:250:15")</c>: each shot is
    /// place id (or @x,z) : distance : compass yaw : pitch (degrees), looking at that spot. Returns the world's triangle
    /// count per top-level group as well, so a change's cost shows next to its pictures.
    /// </summary>
    public static class TownPreview
    {
        public static string Shots(string path, params string[] shots) => ShotsSized(path, 640, 400, 3, shots);

        public static string ShotsSized(string path, int w, int h, int cols, params string[] shots)
        {
            var db = ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));
            var sim = WorldFactory.Create(db, 12, 1, 0);
            WorldFactory.CreateHuman(sim, "Preview", new Appearance());
            var layout = new WorldLayout(db);
            var root = new GameObject("townPreviewWorld");
            var made = new List<GameObject> { root };
            var others = new List<Light>();
            foreach (var o in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (o.enabled) { o.enabled = false; others.Add(o); }
            var amb = RenderSettings.ambientLight; var ambMode = RenderSettings.ambientMode; bool fog = RenderSettings.fog;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.45f, 0.48f, 0.53f); RenderSettings.fog = false;
            int rows = Mathf.Max(1, (shots.Length + cols - 1) / cols);
            var sheet = new Texture2D(w * cols, h * rows, TextureFormat.RGB24, false);
            try
            {
                new WorldBuilder(sim, layout, root.transform).Build();
                foreach (var l in root.GetComponentsInChildren<Light>(true)) l.enabled = false;
                var sun = new GameObject("townSun"); made.Add(sun);
                var sl = sun.AddComponent<Light>(); sl.type = LightType.Directional; sl.intensity = 1.1f; sl.shadows = LightShadows.None;
                sun.transform.rotation = Quaternion.Euler(40, -150, 0);
                var camGo = new GameObject("townCam"); made.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.66f, 0.76f);
                cam.fieldOfView = 40f; cam.nearClipPlane = 0.3f; cam.farClipPlane = 900f;
                var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                for (int i = 0; i < shots.Length; i++)
                {
                    var p = shots[i].Split(':');
                    // a place id, or @x,z for any spot on the map
                    float lx, lz;
                    if (p[0].StartsWith("@")) { var xz = p[0].Substring(1).Split(','); lx = float.Parse(xz[0]); lz = float.Parse(xz[1]); }
                    else { var loc = db.Locations[p[0]]; lx = loc.X; lz = loc.Z; }
                    float dist = p.Length > 1 ? float.Parse(p[1]) : 60f, yaw = p.Length > 2 ? float.Parse(p[2]) : 30f, pitch = p.Length > 3 ? float.Parse(p[3]) : 25f;
                    var at = layout.Ground(lx, lz) + Vector3.up * 3f;
                    float pr = pitch * Mathf.Deg2Rad, yr = yaw * Mathf.Deg2Rad;
                    camGo.transform.position = at + new Vector3(Mathf.Sin(yr) * Mathf.Cos(pr), Mathf.Sin(pr), Mathf.Cos(yr) * Mathf.Cos(pr)) * dist;
                    camGo.transform.LookAt(at);
                    cam.Render();
                    RenderTexture.active = rt;
                    sheet.ReadPixels(new Rect(0, 0, w, h), (i % cols) * w, (rows - 1 - i / cols) * h);
                    RenderTexture.active = null;
                }
                sheet.Apply();
                cam.targetTexture = null; Object.DestroyImmediate(rt);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                var tris = new List<string>();
                foreach (Transform grp in root.transform)
                {
                    long t = 0;
                    foreach (var mf in grp.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh) t += mf.sharedMesh.triangles.Length / 3;
                    if (t >= 20000) tris.Add(grp.name + " " + t / 1000 + "k");
                }
                long houses = 0, walls = 0;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh) continue;
                    if (mf.name == "house") houses += mf.sharedMesh.triangles.Length / 3;
                    else if (mf.name == "walls") walls += mf.sharedMesh.triangles.Length / 3;
                }
                long all = 0; foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh) all += mf.sharedMesh.triangles.Length / 3;
                return "world " + all / 1000 + "k: " + string.Join(", ", tris) + "; town houses " + houses / 1000 + "k, city walls " + walls / 1000 + "k";
            }
            finally
            {
                Object.DestroyImmediate(sheet);
                foreach (var g in made) if (g) Object.DestroyImmediate(g);
                foreach (var o in others) if (o) o.enabled = true;
                RenderSettings.ambientLight = amb; RenderSettings.ambientMode = ambMode; RenderSettings.fog = fog;
            }
        }
    }
}
