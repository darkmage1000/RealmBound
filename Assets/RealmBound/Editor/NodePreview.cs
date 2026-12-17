using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Game.Render;
using RealmBound.Game.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealmBound.EditorTools
{
    /// <summary>
    /// Renders skill spots and scenery as the game builds them, one per cell, framed to fill it: every resource node
    /// (trees, rocks, fishing spots, patches, traps, wisps, dig sites, stalls...), the scenery trees, stumps, bushes and
    /// boulders, and the crafting stations. Edit mode only; nothing is saved. From MCP execute_code:
    /// <c>NodePreview.Sheet(path)</c> for everything, or <c>NodePreview.Sheet(path, "tree,rock")</c> for entries whose
    /// label contains any of the words. Returns the labels in grid order (left to right, top to bottom).
    /// </summary>
    public static class NodePreview
    {
        static List<(string label, Action<Transform> build)> Entries()
        {
            var db = ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));
            var list = new List<(string, Action<Transform>)>();
            void Mesh(string label, Action<MeshBuilder> make) => list.Add((label, t => { var b = new MeshBuilder(); make(b); MeshKit.Spawn(label, b.Build(label), t, t.position); }));
            foreach (var k in new[] { "normal", "oak", "willow", "maple", "elder", "spiritbark", "pine", "dead" })
            {
                for (int v = 0; v < 2; v++) { int seed = 11 + v * 7; Mesh("tree_" + k + v, b => Props.Tree(b, k, seed, 1.1f)); }
                Mesh("stump_" + k, b => Props.Stump(b, 5, k));
            }
            Mesh("bush", b => Props.Bush(b, 3)); Mesh("flowers", b => Props.Flowers(b, 3)); Mesh("reeds", b => RealmProps.Reeds(b, 3));
            for (int v = 0; v < 3; v++) { int seed = 21 + v * 13; Mesh("boulder" + v, b => Props.Rock(b, Props.Stone, seed, true, 1f)); }
            foreach (var nd in db.Nodes.Values.OrderBy(n => n.Model).ThenBy(n => n.Id))
            {
                var def = nd;
                list.Add(("node_" + def.Model + "_" + def.Id, t => { var go = new GameObject(def.Id); go.transform.SetParent(t, false); go.AddComponent<NodeView>().Init(null, "preview", def, 0); }));
                if (def.Model == "rock") list.Add(("node_rock_" + def.Id + "_mined", t => { var b = new MeshBuilder(); Props.OreRock(b, def.Products.Count > 0 ? def.Products[0] : def.Id, MeshKit.Hex(def.Color), ("preview" + def.Id + 0).GetHashCode(), true); MeshKit.Spawn("m", b.Build("m"), t, t.position); }));
            }
            foreach (var crop in new[] { "potato", "wheat", "flax", "brightleaf", "marshwort", "emberroot", "frostcap", "starbloom", "voidmoss" })
                Mesh("crop_young_" + crop, b => GatherArt.Crop(b, crop, 2, 5));
            Mesh("crop_sprout", b => GatherArt.Crop(b, "potato", 1, 5));
            Mesh("stall_robbed", b => Props.ThiefStall(b, new[] { "bread", "cake" }, MeshKit.Hex("#d9a066") * 0.7f, 3, false));
            Mesh("chest_robbed", b => Props.ThiefStall(b, new[] { "coins", "thread" }, MeshKit.Hex("#8a6a3a") * 0.7f, 3, false));
            foreach (var trap in new[] { "bird_snare_spot", "grouse_run", "rabbit_burrow", "fox_den", "lynx_den", "salamander_pool" })
                Mesh("trap_caught_" + trap, b => { var e = GatherArt.Hunt(trap, 3).Empty; b.Append(e.V.ToArray(), e.N.ToArray(), e.C.ToArray(), e.T.ToArray()); });
            foreach (var w in new[] { "pale_wisp", "flickering_wisp", "glowing_wisp", "radiant_wisp", "starlit_wisp" })
                Mesh("wisp_drained_" + w, b => { var e = GatherArt.Wisp(w, MeshKit.Hex("#c0a0ff"), 3).Empty; b.Append(e.V.ToArray(), e.N.ToArray(), e.C.ToArray(), e.T.ToArray()); });
            foreach (var d in new[] { "barrow_spoil", "bandit_dig", "stones_dig", "delver_dig", "sunking_dig", "warden_dig" })
                Mesh("dig_dug_" + d, b => { var e = GatherArt.Dig(d, MeshKit.Hex("#a08040"), 3).Empty; b.Append(e.V.ToArray(), e.N.ToArray(), e.C.ToArray(), e.T.ToArray()); });
            Mesh("fish_trout", b => GatherArt.Fish(b, 0.6f, MeshKit.Hex("#7a8a50"), MeshKit.Hex("#e8d8b0"), MeshKit.Hex("#6a7040"), spots: true));
            Mesh("fish_swordfish", b => GatherArt.Fish(b, 1.5f, MeshKit.Hex("#2a4a6a"), MeshKit.Hex("#c8d0d8"), MeshKit.Hex("#1a2a3a"), bill: true));
            Mesh("fish_eel", b => GatherArt.Fish(b, 1.1f, MeshKit.Hex("#2a2a3a"), MeshKit.Hex("#4a4a5a"), MeshKit.Hex("#1a1a2a"), eel: true));
            Mesh("station_furnace", Props.Furnace); Mesh("station_anvil", Props.Anvil); Mesh("station_range", Props.Range);
            Mesh("station_tanning", Props.TanningRack); Mesh("station_workbench", b => Props.Workbench(b, Props.Timber)); Mesh("station_sawmill", Props.Sawmill);
            Mesh("station_spinning", Props.SpinningWheel); Mesh("station_bloomery", Props.Bloomery); Mesh("station_mill", Props.Mill);
            Mesh("station_altar", b => Props.Altar(b, MeshKit.Hex("#9ad0ff")));
            // buildings and walls
            Mesh("bld_house_thatch", b => Props.House(b, 7, 6, 3f, Props.Plaster, Props.Thatch, 300));
            Mesh("bld_house_red", b => Props.House(b, 8.5f, 6.5f, 3f, MeshKit.Hex("#e8dcc0"), Props.RoofRed, 301));
            Mesh("bld_house_slate_tall", b => Props.House(b, 7.5f, 6f, 4.4f, Props.Plaster, Props.RoofSlate, 302));
            Mesh("bld_house_blue_stone", b => Props.House(b, 6.5f, 5.5f, 3f, MeshKit.Hex("#9aa0a4"), Props.RoofBlue, 303, false));
            Mesh("bld_house_shop", b => Props.House(b, 10f, 8f, 3.2f, Props.Plaster, MeshKit.Hex("#5b3d8a"), 304));
            Mesh("bld_house_manor", b => Props.House(b, 16f, 10f, 5.2f, Props.Plaster, Props.RoofBlue, 31));
            Mesh("bld_desert_city", b => DesertProps.House(b, 7.5f, 6f, 4.2f, 305, true));
            Mesh("bld_desert_village", b => DesertProps.House(b, 6.5f, 5.5f, 3f, 306, false));
            Mesh("bld_wall", b => { b.M = Matrix4x4.TRS(new Vector3(0, -0.6f, 0), Quaternion.Euler(0, 90, 0), Vector3.one); RealmProps.WallSegment(b, 10f, 6.1f);
                                     b.M = Matrix4x4.Translate(new Vector3(5.6f, -0.4f, 0)); RealmProps.WallTower(b, 8.5f); b.M = Matrix4x4.identity; });
            Mesh("bld_gate", b => { b.M = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(0, 90, 0), Vector3.one); Props.Building(b, "gate_arch", Vector3.zero, 0, new Vector3(1, 1, 1.2f), z => z == "stone" ? RealmProps.WallStone : (Color?)null);
                                     foreach (var x in new[] { -6f, 6f }) { b.M = Matrix4x4.Translate(new Vector3(x, -0.4f, 0)); RealmProps.WallTower(b, 8.5f); } b.M = Matrix4x4.identity; });
            Mesh("bld_dome", b => { DesertProps.House(b, 7f, 6f, 3f, 999, true); DesertProps.Dome(b, new Vector3(0, 3.6f, -0.6f), 1.8f, DesertProps.DomeBlue); });
            Mesh("bld_keep", RealmProps.Keep);
            Mesh("bld_cathedral", b => RealmProps.Cathedral(b, 12, 14));
            Mesh("bld_tower", Props.Tower);
            Mesh("bld_hut", b => RealmProps.Hut(b, 3));
            Mesh("bld_palisade", b => { for (int i = 0; i < 6; i++) { b.M = Matrix4x4.Translate(new Vector3(i * 0.62f - 1.6f, 0, 0)); RealmProps.PalisadePost(b, 3.4f + (i % 3) * 0.3f, i); } b.M = Matrix4x4.identity; });
            return list;
        }

        public static string Sheet(string path, string filter = null, int cell = 240, int cols = 10, float yaw = 35f, float pitch = 18f)
        {
            var all = Entries();
            var pick = string.IsNullOrEmpty(filter) ? all
                : all.Where(e => filter.Split(',').Select(w => w.Trim()).Where(w => w.Length > 0).Any(w => e.label.Contains(w))).ToList();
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
                var sun = new GameObject("nodeSun"); made.Add(sun);
                var l = sun.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.1f; l.shadows = LightShadows.None;
                sun.transform.rotation = Quaternion.Euler(40, -150, 0);
                var camGo = new GameObject("nodeCam"); made.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.66f, 0.76f);
                cam.fieldOfView = 30f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f;
                var rt = new RenderTexture(cell, cell, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                var ground = MeshKit.Spawn("nodeGround", MeshKit.Box(MeshKit.Hex("#6a7a4a")), null, origin + new Vector3(0, -0.06f, 0)); made.Add(ground);
                ground.transform.localScale = new Vector3(60, 0.1f, 60);
                for (int i = 0; i < pick.Count; i++)
                {
                    var holder = new GameObject("node"); made.Add(holder);
                    holder.transform.position = origin;
                    pick[i].build(holder.transform);
                    var b = new Bounds(origin + Vector3.up, Vector3.zero); bool any = false;
                    foreach (var r in holder.GetComponentsInChildren<Renderer>()) { if (!r.enabled || !r.gameObject.activeInHierarchy) continue; if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                    if (pick[i].label.StartsWith("node_fishspot")) b.Encapsulate(new Bounds(origin, new Vector3(2.6f, 1.2f, 2.6f)));
                    float radius = Mathf.Max(0.4f, b.extents.magnitude);
                    float p = pitch * Mathf.Deg2Rad, y = -yaw * Mathf.Deg2Rad;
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
                return string.Join(" ", pick.Select(e => e.label));
            }
            finally
            {
                Object.DestroyImmediate(sheet);
                foreach (var g in made) if (g) Object.DestroyImmediate(g);
                foreach (var o in others) if (o) o.enabled = true;
                RenderSettings.ambientLight = amb; RenderSettings.ambientMode = ambMode;
            }
        }

        /// <summary>Triangles in one of each scenery tree, bush and boulder, to keep the forests cheap on a phone.</summary>
        public static string Tris()
        {
            var parts = new List<string>();
            foreach (var k in new[] { "normal", "oak", "willow", "maple", "elder", "spiritbark", "pine", "dead" })
            { var b = new MeshBuilder(); Props.Tree(b, k, 11, 1.1f); parts.Add(k + " " + b.T.Count / 3); }
            { var b = new MeshBuilder(); Props.Bush(b, 3); parts.Add("bush " + b.T.Count / 3); }
            { var b = new MeshBuilder(); Props.Rock(b, Props.Stone, 3, true); parts.Add("boulder " + b.T.Count / 3); }
            return string.Join(", ", parts);
        }
    }
}
