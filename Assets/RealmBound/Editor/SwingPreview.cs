using System.Collections.Generic;
using System.IO;
using System.Reflection;
using RealmBound.Core.Model;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using RealmBound.Game.World;
using UnityEngine;

namespace RealmBound.EditorTools
{
    /// <summary>
    /// Renders each weapon or tool through its swing against what it's used on, standing where the game puts the
    /// worker or fighter (1.5 m from a tree, rock, anvil or man-sized monster): wind-up, mid-swing and the moment
    /// of contact from the side, and the contact again from the front. Edit mode only; nothing is saved.
    /// <c>SwingPreview.Sheet(path)</c> from MCP execute_code.
    /// </summary>
    public static class SwingPreview
    {
        struct Row { public string Weapon, Target; public RigAction Action; public string Hex; }

        static readonly Row[] Rows =
        {
            new Row { Weapon = "axe", Action = RigAction.Chop, Target = "tree", Hex = "#b8c0c8" },
            new Row { Weapon = "pickaxe", Action = RigAction.Mine, Target = "rock", Hex = "#b8c0c8" },
            new Row { Weapon = "hammer", Action = RigAction.Smith, Target = "anvil", Hex = "#9aa2a8" },
            new Row { Weapon = "sword", Action = RigAction.Melee, Target = "dummy", Hex = "#c9d1d8" },
            new Row { Weapon = "battleaxe", Action = RigAction.Melee, Target = "dummy", Hex = "#b8c0c8" },
            new Row { Weapon = "dagger", Action = RigAction.Melee, Target = "dummy", Hex = "#c9d1d8" },
            new Row { Weapon = "spear", Action = RigAction.Melee, Target = "dummy", Hex = "#b8c0c8" },
            new Row { Weapon = "trowel", Action = RigAction.Farm, Target = "patch", Hex = "#9aa2a8" },
        };

        /// <summary>The swing's phase for each column: wind-up, mid-swing, contact.</summary>
        static void Pose(CharacterRig rig, RigAction act, int col)
        {
            var bf = BindingFlags.NonPublic | BindingFlags.Instance;
            rig.Action = act; rig.ActionRate = 0;
            if (act == RigAction.Melee)
            {
                // Strike() sets _strike to 1 and it runs down to 0: the arm goes back, up overhead, then down to the front
                float strike = col == 0 ? 0.56f : col == 1 ? 0.33f : 0.2f;
                // Update runs it down by the frame time first, which in the editor can be large: add that back
                typeof(CharacterRig).GetField("_strike", bf).SetValue(rig, strike + Time.deltaTime * 3.2f);
                typeof(CharacterRig).GetField("_actT", bf).SetValue(rig, 0f);
            }
            else
            {
                // swing = sin(2 pi t)^3: 0 is the wind-up, 1 the bottom of the stroke (t = 0.25)
                float t = col == 0 ? 0.0f : col == 1 ? 0.146f : 0.25f;
                typeof(CharacterRig).GetField("_actT", bf).SetValue(rig, t);
            }
            typeof(CharacterRig).GetMethod("Update", bf).Invoke(rig, null);
        }

        static GameObject Target(string kind, Vector3 at)
        {
            var b = new MeshBuilder();
            switch (kind)
            {
                case "tree": Props.Tree(b, "oak", 3); break;
                case "rock": Props.OreRock(b, "copper_ore", MeshKit.Hex("#c47a3a"), 5, false); break;
                case "anvil": Props.Anvil(b); break;
                case "patch": GatherArt.Crop(b, "potato", 1, 5); break;
                default:   // a training dummy the height of a person
                    b.Cylinder(Vector3.zero, 0.05f, 0.05f, 1.0f, 6, MeshKit.Hex("#6b4a2f"));
                    b.Cylinder(new Vector3(0, 0.75f, 0), 0.2f, 0.18f, 0.75f, 8, MeshKit.Hex("#c9b18a"));
                    b.Sphere(new Vector3(0, 1.68f, 0), Vector3.one * 0.15f, 5, 8, MeshKit.Hex("#c9b18a"));
                    b.Box(new Vector3(0, 1.3f, 0), new Vector3(0.9f, 0.08f, 0.08f), MeshKit.Hex("#6b4a2f"));
                    break;
            }
            return MeshKit.Spawn("target", b.Build("swingTarget:" + kind), null, at);
        }

        /// <summary>How far from the target's centre each is rendered (the game's work and fight distances).</summary>
        public static float TreeDist = 1.22f, RockDist = 1.3f, AnvilDist = 0.68f, MeleeDist = 1.25f, PatchDist = 1.5f;   // = ActivityAnim distances for an oak, a rock, an anvil and a person-sized foe

        public static string Sheet(string path, int cell = 420)
        {
            var made = new List<GameObject>();
            var origin = new Vector3(9000, 0, 9000);
            var others = new List<Light>();
            foreach (var o in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (o.enabled) { o.enabled = false; others.Add(o); }
            var amb = RenderSettings.ambientLight; var ambMode = RenderSettings.ambientMode;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.45f, 0.48f, 0.53f);
            int cols = 4;
            var sheet = new Texture2D(cell * cols, cell * Rows.Length, TextureFormat.RGB24, false);
            try
            {
                var sun = new GameObject("swingSun"); made.Add(sun);
                var l = sun.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.1f; l.shadows = LightShadows.None;
                sun.transform.rotation = Quaternion.Euler(40, -60, 0);
                var camGo = new GameObject("swingCam"); made.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.66f, 0.76f);
                cam.fieldOfView = 40f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 60f;
                var rt = new RenderTexture(cell, cell, 24) { antiAliasing = 4 };
                cam.targetTexture = rt;
                var ground = MeshKit.Spawn("swingGround", MeshKit.Box(MeshKit.Hex("#6a7a4a")), null, origin + new Vector3(0, -0.05f, 0)); made.Add(ground);
                ground.transform.localScale = new Vector3(12, 0.1f, 12);
                var look = new Appearance { BodyType = 0, SkinTone = 1, HairStyle = 1, HairColor = 2, ShirtColor = 1, PantsColor = 0 };
                for (int r = 0; r < Rows.Length; r++)
                {
                    var row = Rows[r];
                    var holder = new GameObject("swinger"); made.Add(holder);
                    holder.transform.position = origin;
                    var rig = CharacterRig.Build(holder.transform, look, "swinger");
                    rig.SetWeapon(row.Weapon, MeshKit.Hex(row.Hex));
                    float dist = row.Target == "tree" ? TreeDist : row.Target == "rock" ? RockDist : row.Target == "anvil" ? AnvilDist : row.Target == "patch" ? PatchDist : MeleeDist;
                    var tgt = Target(row.Target, origin + new Vector3(0, 0, dist)); made.Add(tgt);
                    for (int c = 0; c < cols; c++)
                    {
                        Pose(rig, row.Action, Mathf.Min(c, 2));
                        var mid = origin + new Vector3(0, 1.05f, 0.75f);
                        // side view from the character's right; the last column looks at the contact from the front left
                        camGo.transform.position = c < 3 ? mid + new Vector3(4.2f, 0.4f, 0) : origin + new Vector3(-2.6f, 2.0f, 3.6f);
                        camGo.transform.LookAt(c < 3 ? mid : origin + new Vector3(0, 0.95f, 0.6f));
                        cam.Render();
                        RenderTexture.active = rt;
                        sheet.ReadPixels(new Rect(0, 0, cell, cell), c * cell, (Rows.Length - 1 - r) * cell);
                        RenderTexture.active = null;
                    }
                    Object.DestroyImmediate(holder); made.Remove(holder);
                    Object.DestroyImmediate(tgt); made.Remove(tgt);
                }
                sheet.Apply();
                cam.targetTexture = null; Object.DestroyImmediate(rt);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                return path;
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
