using System.Collections.Generic;
using System.IO;
using System.Reflection;
using RealmBound.Core.Model;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.EditorTools
{
    /// <summary>
    /// Renders a line-up of characters in edit mode (no play mode, nothing saved): every body type, several hair
    /// styles and skin tones, plate with a helm, a robed mage, a hooded figure, a smith and a goblin. Used to judge
    /// the character models. <c>CharacterPreview.Shot(path, yaw, action)</c> from MCP execute_code.
    /// <c>weapons</c> ("sword,axe,pickaxe,...") puts one in each character's hand, in order; with action "Auto" each
    /// then takes the pose it is used in (mining for the pickaxe, chopping for the axe, and so on).
    /// </summary>
    public static class CharacterPreview
    {
        public static string Shot(string path, float yaw = 180f, string action = "Idle", int width = 1600, int height = 700, float zoom = 1f, string weapons = null)
        {
            var made = new List<GameObject>();
            var origin = new Vector3(8000, 0, 8000);
            var act = action == "Auto" ? RigAction.Idle : (RigAction)System.Enum.Parse(typeof(RigAction), action);
            var held = string.IsNullOrEmpty(weapons) ? new string[0] : weapons.Split(',');
            var looks = new[]
            {
                (new Appearance { BodyType = 0, SkinTone = 1, HairStyle = 1, HairColor = 2, ShirtColor = 1, PantsColor = 0 }, ""),
                (new Appearance { BodyType = 1, SkinTone = 0, HairStyle = 3, HairColor = 4, ShirtColor = 0, PantsColor = 1 }, ""),
                (new Appearance { BodyType = 2, SkinTone = 3, HairStyle = 5, HairColor = 0, ShirtColor = 2, PantsColor = 2 }, ""),
                (new Appearance { BodyType = 1, SkinTone = 4, HairStyle = 2, HairColor = 1, ShirtColor = 4, PantsColor = 3 }, ""),
                (new Appearance { BodyType = 0, SkinTone = 2, HairStyle = 6, HairColor = 7, ShirtColor = 8, PantsColor = 5 }, ""),
                (new Appearance { BodyType = 0, SkinTone = 1, HairStyle = 4, HairColor = 1, ShirtColor = 6, PantsColor = 3 }, "plate"),
                (new Appearance { BodyType = 1, SkinTone = 1, HairStyle = 3, HairColor = 5, ShirtColor = 1, PantsColor = 1 }, "mage"),
                (new Appearance { BodyType = 0, SkinTone = 5, HairStyle = 0, HairColor = 0, ShirtColor = 7, PantsColor = 0 }, "smith"),
                (new Appearance { BodyType = 1, SkinTone = 2, HairStyle = 1, HairColor = 3, ShirtColor = 5, PantsColor = 4 }, "hood"),
                (new Appearance { BodyType = 0, SkinTone = 1, HairStyle = 1, HairColor = 2, ShirtColor = 3, PantsColor = 0 }, "goblin"),
            };
            float gap = 0.95f;
            float x0 = -(looks.Length - 1) * gap / 2f;
            var bf = BindingFlags.NonPublic | BindingFlags.Instance;
            // only our own light: the open scene's sun (often an evening one) would tint everything
            var others = new List<Light>();
            foreach (var o in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (o.enabled) { o.enabled = false; others.Add(o); }
            var amb = RenderSettings.ambientLight; var ambMode = RenderSettings.ambientMode;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.42f, 0.45f, 0.5f);
            try
            {
                for (int i = 0; i < looks.Length; i++)
                {
                    var holder = new GameObject("preview" + i);
                    made.Add(holder);
                    holder.transform.position = origin + new Vector3(x0 + i * gap, 0, 0);
                    holder.transform.rotation = Quaternion.Euler(0, yaw, 0);
                    var rig = CharacterRig.Build(holder.transform, looks[i].Item1, "rig" + i);
                    switch (looks[i].Item2)
                    {
                        case "plate": rig.SetArmour(MeshKit.Hex("#8a8d91"), true); rig.SetLegs(MeshKit.Hex("#6a6d71")); rig.SetHelm("helm", MeshKit.Hex("#8a8d91")); rig.SetShield(MeshKit.Hex("#5a6a8a")); rig.SetWeapon("sword", MeshKit.Hex("#c9d1d8")); break;
                        case "mage": rig.DressFor("mage", 1); break;
                        case "smith": rig.DressFor("smith", 0); rig.SetWeapon("hammer", MeshKit.Hex("#7f8c8d")); break;
                        case "hood": rig.SetHelm("cowl", MeshKit.Hex("#3f5a3a")); rig.SetCape(MeshKit.Hex("#3f5a3a")); rig.SetWeapon("bow", MeshKit.Hex("#8a6a3a")); break;
                        case "goblin": rig.SetGoblin(true, MeshKit.Hex("#6a9a3a")); break;
                    }
                    var a = act;
                    if (i < held.Length)
                    {
                        var w = held[i].Trim();
                        // edit mode can't Destroy the preset weapon the rig would replace, so remove it here
                        foreach (var t in rig.GetComponentsInChildren<Transform>(true)) if (t && t.name == "weapon") Object.DestroyImmediate(t.gameObject);
                        rig.SetWeapon(w, MeshKit.Hex(w == "bow" || w == "rod" ? "#8a6a3a" : w == "staff" ? "#9ad0ff" : "#b8c0c8"));
                        if (action == "Auto") a = AutoAction(w);
                    }
                    rig.Action = a; rig.ActionRate = 0;
                    typeof(CharacterRig).GetField("_actT", bf)?.SetValue(rig, 0.3f);
                    typeof(CharacterRig).GetMethod("Update", bf)?.Invoke(rig, null);
                }
                var camGo = new GameObject("previewCam"); made.Add(camGo);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.66f, 0.76f);
                cam.fieldOfView = 24f / zoom; cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
                camGo.transform.position = origin + new Vector3(0, 1.25f, -11.5f);
                camGo.transform.LookAt(origin + new Vector3(0, 0.95f, 0));
                var sun = new GameObject("previewSun"); made.Add(sun);
                var l = sun.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.1f; l.shadows = LightShadows.None;
                sun.transform.rotation = Quaternion.Euler(38, 25, 0);
                var ground = MeshKit.Spawn("previewGround", MeshKit.Box(MeshKit.Hex("#6a7a4a")), null, origin + new Vector3(0, -0.05f, 0)); made.Add(ground);
                ground.transform.localScale = new Vector3(14, 0.1f, 6);
                var rt = new RenderTexture(width, height, 24) { antiAliasing = 4 };
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0); tex.Apply();
                RenderTexture.active = null; cam.targetTexture = null;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex); Object.DestroyImmediate(rt);
                return path;
            }
            finally
            {
                foreach (var g in made) if (g) Object.DestroyImmediate(g);
                foreach (var o in others) if (o) o.enabled = true;
                RenderSettings.ambientLight = amb; RenderSettings.ambientMode = ambMode;
            }
        }

        static RigAction AutoAction(string weapon)
        {
            switch (weapon)
            {
                case "pickaxe": return RigAction.Mine;
                case "axe": return RigAction.Chop;
                case "hammer": return RigAction.Smith;
                case "rod": case "net": return RigAction.Fish;
                case "bow": return RigAction.Ranged;
                case "staff": return RigAction.Cast;
                case "trowel": case "dagger": return RigAction.Craft;
                default: return RigAction.Melee;
            }
        }
    }
}
