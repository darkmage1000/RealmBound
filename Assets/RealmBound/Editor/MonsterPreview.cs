using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using RealmBound.Core.Content;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.EditorTools
{
    /// <summary>
    /// Renders monsters as the game builds them, one per cell, each framed to fill its cell and seen from the front
    /// left (a monster faces +Z). Edit mode only; nothing is saved. From MCP execute_code:
    /// <c>MonsterPreview.Sheet(path)</c> for one of each body and look, <c>MonsterPreview.Sheet(path, "wolf,cow")</c>
    /// for monsters whose id contains any of the words, or <c>"*"</c> for every monster. Returns the ids in grid order
    /// (left to right, top to bottom).
    /// </summary>
    public static class MonsterPreview
    {
        public static string Sheet(string path, string filter = null, int cell = 300, int cols = 6, float yaw = 35f)
        {
            var db = ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));
            var all = db.Monsters.Values.OrderBy(m => m.Model).ThenBy(m => m.Id).ToList();
            List<MonsterDef> pick;
            if (filter == "*") pick = all;
            else if (!string.IsNullOrEmpty(filter))
            {
                var words = filter.Split(',').Select(w => w.Trim()).Where(w => w.Length > 0).ToArray();
                pick = all.Where(m => words.Any(w => m.Id.Contains(w))).ToList();
            }
            else
            {
                // one of each body, and for people-shaped foes one of each look
                pick = new List<MonsterDef>(); var seen = new HashSet<string>();
                foreach (var m in all)
                {
                    string key = m.Model + "|" + (CreatureRig.LookOf(m) ?? "") + "|" + CreatureRig.SpeciesOf(m);
                    if (seen.Add(key)) pick.Add(m);
                }
            }
            var made = new List<GameObject>();
            var origin = new Vector3(9000, 0, 9000);
            var others = new List<Light>();
            foreach (var o in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (o.enabled) { o.enabled = false; others.Add(o); }
            var amb = RenderSettings.ambientLight; var ambMode = RenderSettings.ambientMode;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.45f, 0.48f, 0.53f);
            int rows = Mathf.Max(1, (pick.Count + cols - 1) / cols);
            var sheet = new Texture2D(cell * cols, cell * rows, TextureFormat.RGB24, false);
            try
            {
                var sun = new GameObject("monSun"); made.Add(sun);
                var l = sun.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.1f; l.shadows = LightShadows.None;
                sun.transform.rotation = Quaternion.Euler(40, -150, 0);
                var camGo = new GameObject("monCam"); made.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.66f, 0.76f);
                cam.fieldOfView = 30f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 200f;
                var rt = new RenderTexture(cell, cell, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                var ground = MeshKit.Spawn("monGround", MeshKit.Box(MeshKit.Hex("#6a7a4a")), null, origin + new Vector3(0, -0.05f, 0)); made.Add(ground);
                ground.transform.localScale = new Vector3(40, 0.1f, 40);
                var bf = BindingFlags.NonPublic | BindingFlags.Instance;
                for (int i = 0; i < pick.Count; i++)
                {
                    var holder = new GameObject("mon"); made.Add(holder);
                    holder.transform.position = origin;
                    var rig = CreatureRig.BuildMonster(holder.transform, pick[i]);
                    rig.GetType().GetMethod("Update", bf)?.Invoke(rig, null);   // settle into the idle pose
                    var b = new Bounds(origin + Vector3.up, Vector3.zero); bool any = false;
                    foreach (var r in holder.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                    float radius = Mathf.Max(0.3f, b.extents.magnitude);
                    float p = 14f * Mathf.Deg2Rad, y = -yaw * Mathf.Deg2Rad;   // in front (+Z), a little to its right and above
                    var dir = new Vector3(Mathf.Sin(y) * Mathf.Cos(p), Mathf.Sin(p), Mathf.Cos(y) * Mathf.Cos(p));
                    camGo.transform.position = b.center + dir * (radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.92f);
                    camGo.transform.LookAt(b.center);
                    cam.Render();
                    RenderTexture.active = rt;
                    sheet.ReadPixels(new Rect(0, 0, cell, cell), (i % cols) * cell, (rows - 1 - i / cols) * cell);
                    RenderTexture.active = null;
                    Object.DestroyImmediate(holder); made.Remove(holder);
                }
                sheet.Apply();
                cam.targetTexture = null; Object.DestroyImmediate(rt);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                return string.Join(" ", pick.Select(m => m.Id));
            }
            finally
            {
                Object.DestroyImmediate(sheet);
                foreach (var g in made) if (g) Object.DestroyImmediate(g);
                foreach (var o in others) if (o) o.enabled = true;
                RenderSettings.ambientLight = amb; RenderSettings.ambientMode = ambMode;
            }
        }
    }
}
