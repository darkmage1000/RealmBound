using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.Characters
{
    public enum RigAction { Idle, Mine, Chop, Fish, Smith, Cook, Craft, Fletch, Melee, Ranged, Cast, Dead, Wave, Sit, Farm }

    public static class Palette
    {
        static Color H(string s) => MeshKit.Hex(s);
        public static readonly Color[] Skin = { H("#f1c9a5"), H("#e0ac84"), H("#c68a5e"), H("#9c6a43"), H("#6f4a2e"), H("#4a3020") };
        public static readonly Color[] Hair = { H("#1c1714"), H("#4a2e1a"), H("#7a4a24"), H("#b8732e"), H("#d9b061"), H("#e8d8a8"), H("#8a8a8a"), H("#a32d2d"), H("#2d4a8a") };
        public static readonly Color[] Shirt = { H("#8a2f2f"), H("#2f5a8a"), H("#3f7a3a"), H("#8a7a2f"), H("#5a3a7a"), H("#2f7a7a"), H("#a0a0a0"), H("#4a4a4a"), H("#c06a2a"), H("#7a2f5a"), H("#e0d8c0"), H("#2a2a50") };
        public static readonly Color[] Pants = { H("#3a3028"), H("#2a3a50"), H("#504030"), H("#3a3a3a"), H("#5a4a3a"), H("#30402a"), H("#5a2a2a"), H("#6a6050") };
    }

    /// <summary>
    /// Procedural humanoid made of simple parts on a joint hierarchy, animated in code.
    /// Walk cycle phase advances with actual ground speed (stride-locked) so feet don't slide.
    /// </summary>
    public class CharacterRig : MonoBehaviour
    {
        public Transform Hips, Torso, Head, ShoulderL, ShoulderR, ElbowL, ElbowR, HandL, HandR, LegL, LegR, KneeL, KneeR;
        public float Speed;            // metres/second, set by the controller each frame
        public RigAction Action;
        public float Scale = 1f;
        public float ActionRate = 1f;  // swings per second-ish
        Color _skin, _shirt, _pants;
        GameObject _neck, _face, _nose, _fistL, _fistR, _earL, _earR, _goblinNose;
        bool _goblin;
        GameObject _weapon, _shield, _helm, _cape, _torsoGo, _thighL, _thighR, _shinL, _shinR, _upperL, _upperR, _lowerL, _lowerR, _hair;
        float _phase, _actT, _strike, _hurt, _deadT;
        float _stride = 1.25f;
        public bool Quadruped => false;

        // ---------------- construction ----------------
        public static CharacterRig Build(Transform parent, Appearance look, string name, Color? skinOverride = null, Color? shirtOverride = null, Color? pantsOverride = null, float scale = 1f)
        {
            var root = new GameObject(name ?? "Character");
            root.transform.SetParent(parent, false);
            var rig = root.AddComponent<CharacterRig>();
            rig.Scale = scale * (look?.Height ?? 1f);
            look = look ?? new Appearance();
            rig._skin = skinOverride ?? Palette.Skin[Mathf.Abs(look.SkinTone) % Palette.Skin.Length];
            rig._shirt = shirtOverride ?? Palette.Shirt[Mathf.Abs(look.ShirtColor) % Palette.Shirt.Length];
            rig._pants = pantsOverride ?? Palette.Pants[Mathf.Abs(look.PantsColor) % Palette.Pants.Length];
            rig.Assemble(look);
            root.transform.localScale = Vector3.one * rig.Scale;
            return rig;
        }

        Transform Joint(string n, Transform parent, Vector3 pos)
        {
            var t = new GameObject(n).transform; t.SetParent(parent, false); t.localPosition = pos; return t;
        }

        // ---------------- part meshes (built once per colour and cached) ----------------
        // Each part is a model made in Blender (Tools/Blender/characters.py, Resources/Models/Characters) when it is
        // there, recoloured by zone; otherwise the simple procedural piece below.
        static Mesh Model(string name, params (string, Color)[] zones) => ModelLib.Get("Characters/" + name, zones);

        static Mesh TorsoMesh(Color c, Color collar, bool plate, bool fem) =>
            Model(plate ? (fem ? "torso_plate_f" : "torso_plate_m") : (fem ? "torso_f" : "torso_m"), ("cloth", c), ("metal", c), ("cloth*0.8", collar), ("metal*0.7", collar))
            ?? TorsoMesh(c, collar, plate);

        /// <summary>Chest: a tapered eight-sided trunk, broad at the shoulders, with a rounded top and a collar.</summary>
        static Mesh TorsoMesh(Color c, Color collar, bool plate) => MeshKit.Cached($"torso{c}{collar}{plate}", () =>
        {
            var b = new MeshBuilder();
            b.M = Matrix4x4.Scale(new Vector3(1f, 1f, 0.62f));
            b.Cylinder(new Vector3(0, 0, 0), 0.175f, 0.235f, 0.44f, 8, c, false);
            b.Sphere(new Vector3(0, 0.44f, 0), new Vector3(0.235f, 0.09f, 0.235f), 4, 8, c);
            if (plate)
            {
                b.Cylinder(new Vector3(0, 0.12f, 0.02f), 0.19f, 0.245f, 0.3f, 8, c * 1.12f, false);   // breastplate
                b.Box(new Vector3(0, 0.27f, 0.245f), new Vector3(0.03f, 0.26f, 0.03f), c * 0.75f);        // keel
            }
            b.M = Matrix4x4.identity;
            b.Cylinder(new Vector3(0, 0.47f, 0), 0.085f, 0.075f, 0.05f, 10, collar);                       // collar
            return b.Build("torso");
        });

        /// <summary>The tunic's hem over the hips, flaring a little (longer as a robe).</summary>
        static Mesh HemMesh(Color c, float length) => Model(length >= 0.5f ? "robe" : length >= 0.18f ? "hem_f" : "hem_m", ("cloth", c)) ?? MeshKit.Cached($"hem{c}{length}", () =>
        {
            var b = new MeshBuilder();
            b.M = Matrix4x4.Scale(new Vector3(1f, 1f, 0.7f));
            b.Cylinder(new Vector3(0, -length, 0), 0.215f + length * 0.25f, 0.18f, length, 10, c, true, c * 0.85f);
            return b.Build("hem");
        });

        static Mesh BeltMesh(Color leather, Color buckle) => Model("belt", ("leather", leather), ("buckle", buckle)) ?? MeshKit.Cached($"belt{leather}{buckle}", () =>
        {
            var b = new MeshBuilder();
            b.M = Matrix4x4.Scale(new Vector3(1f, 1f, 0.66f));
            b.Cylinder(new Vector3(0, -0.03f, 0), 0.185f, 0.185f, 0.065f, 10, leather);
            b.M = Matrix4x4.identity;
            b.Box(new Vector3(0, 0.003f, 0.122f), new Vector3(0.07f, 0.06f, 0.02f), buckle);
            b.Box(new Vector3(0, 0.003f, 0.131f), new Vector3(0.035f, 0.03f, 0.01f), leather);
            return b.Build("belt");
        });

        /// <summary>A head with a jaw, ears, nose and brow ridge. Eyes, brows and mouth are separate so they can be tinted.</summary>
        static Mesh HeadMesh(Color skin) => Model("head", ("skin", skin)) ?? MeshKit.Cached($"head{skin}", () =>
        {
            var b = new MeshBuilder();
            b.Sphere(new Vector3(0, 0.16f, -0.005f), new Vector3(0.132f, 0.145f, 0.14f), 7, 12, skin);
            b.Sphere(new Vector3(0, 0.075f, 0.03f), new Vector3(0.105f, 0.075f, 0.1f), 5, 10, skin);     // jaw and chin
            b.Sphere(new Vector3(0, 0.205f, 0.1f), new Vector3(0.1f, 0.035f, 0.04f), 4, 8, skin * 0.97f); // brow ridge
            foreach (var x in new[] { -0.132f, 0.132f }) b.Sphere(new Vector3(x, 0.15f, -0.005f), new Vector3(0.025f, 0.045f, 0.035f), 4, 6, skin * 0.95f);   // ears
            b.M = Matrix4x4.TRS(new Vector3(0, 0.135f, 0.138f), Quaternion.Euler(-12, 0, 0), Vector3.one);
            b.Box(new Vector3(0, 0, 0), new Vector3(0.04f, 0.065f, 0.04f), skin * 0.93f);                 // nose
            b.M = Matrix4x4.identity;
            return b.Build("head");
        });

        static Mesh FaceMesh(Color brows) => Model("face", ("brow", brows)) ?? MeshKit.Cached($"face{brows}", () =>
        {
            var b = new MeshBuilder();
            var white = MeshKit.Hex("#f4f0e8"); var iris = MeshKit.Hex("#2a2420");
            foreach (var x in new[] { -0.05f, 0.05f })
            {
                b.Box(new Vector3(x, 0.168f, 0.124f), new Vector3(0.042f, 0.026f, 0.012f), white);
                b.Box(new Vector3(x, 0.167f, 0.131f), new Vector3(0.018f, 0.022f, 0.006f), iris);
                b.M = Matrix4x4.TRS(new Vector3(x, 0.2f, 0.128f), Quaternion.Euler(0, 0, x < 0 ? -6 : 6), Vector3.one);
                b.Box(Vector3.zero, new Vector3(0.05f, 0.014f, 0.014f), brows);
                b.M = Matrix4x4.identity;
            }
            b.Box(new Vector3(0, 0.083f, 0.125f), new Vector3(0.05f, 0.01f, 0.01f), MeshKit.Hex("#8a4a3a"));   // mouth
            return b.Build("face");
        });

        /// <summary>A mitten hand with a thumb, for gripping tools.</summary>
        static Mesh HandMesh(Color skin) => Model("hand", ("skin", skin)) ?? MeshKit.Cached($"hand{skin}", () =>
        {
            var b = new MeshBuilder();
            b.Sphere(new Vector3(0, -0.01f, 0), new Vector3(0.05f, 0.065f, 0.045f), 4, 8, skin);
            b.M = Matrix4x4.TRS(new Vector3(0, 0.01f, 0.04f), Quaternion.Euler(-30, 0, 0), Vector3.one);
            b.Box(Vector3.zero, new Vector3(0.028f, 0.05f, 0.028f), skin * 0.96f);
            b.M = Matrix4x4.identity;
            return b.Build("hand");
        });

        static Mesh SleeveMesh(Color c) => Model("sleeve", ("cloth", c)) ?? MeshKit.Cached($"sleeve{c}", () =>
        {
            var b = new MeshBuilder();
            b.Sphere(new Vector3(0, 0.005f, 0), new Vector3(0.068f, 0.068f, 0.068f), 4, 8, c);              // shoulder ball
            b.Cylinder(new Vector3(0, -0.27f, 0), 0.058f, 0.066f, 0.27f, 8, c, false);
            b.Cylinder(new Vector3(0, -0.29f, 0), 0.064f, 0.064f, 0.04f, 8, c * 0.82f);                       // cuff
            return b.Build("sleeve");
        });

        static Mesh ForearmMesh(Color skin) => Model("forearm", ("skin", skin)) ?? MeshKit.Cached($"forearm{skin}", () =>
        {
            var b = new MeshBuilder();
            b.Sphere(Vector3.zero, Vector3.one * 0.052f, 4, 8, skin);
            b.Cylinder(new Vector3(0, -0.25f, 0), 0.04f, 0.052f, 0.25f, 8, skin, false);
            return b.Build("forearm");
        });

        static Mesh ThighMesh(Color c) => Model("thigh", ("cloth", c)) ?? MeshKit.Cached($"thigh{c}", () =>
        {
            var b = new MeshBuilder();
            b.Sphere(Vector3.zero, Vector3.one * 0.098f, 4, 8, c);
            b.Cylinder(new Vector3(0, -0.42f, 0), 0.074f, 0.098f, 0.42f, 8, c, false);
            return b.Build("thigh");
        });

        static Mesh ShinMesh(Color c) => Model("shin", ("cloth", c)) ?? MeshKit.Cached($"shin{c}", () =>
        {
            var b = new MeshBuilder();
            b.Sphere(Vector3.zero, Vector3.one * 0.076f, 4, 8, c);
            b.Cylinder(new Vector3(0, -0.3f, 0), 0.06f, 0.076f, 0.3f, 8, c, false);
            return b.Build("shin");
        });

        /// <summary>Boot: a shaft with a turned-down cuff, the foot and a rounded toe.</summary>
        static Mesh BootMesh(Color leather) => Model("boot", ("leather", leather)) ?? MeshKit.Cached($"boot{leather}", () =>
        {
            var b = new MeshBuilder();
            b.Cylinder(new Vector3(0, -0.44f, 0), 0.07f, 0.066f, 0.16f, 8, leather);
            b.Cylinder(new Vector3(0, -0.29f, 0), 0.079f, 0.081f, 0.045f, 8, leather * 1.25f);
            b.Box(new Vector3(0, -0.435f, 0.04f), new Vector3(0.12f, 0.07f, 0.2f), leather);
            b.Sphere(new Vector3(0, -0.435f, 0.14f), new Vector3(0.062f, 0.04f, 0.06f), 4, 8, leather);
            b.Box(new Vector3(0, -0.47f, 0.045f), new Vector3(0.125f, 0.02f, 0.27f), leather * 0.6f);         // sole
            return b.Build("boot");
        });

        static Mesh ApronMesh(Color c) => Model("apron", ("apron", c)) ?? MeshKit.Cached($"apron{c}", () =>
        {
            var b = new MeshBuilder();
            b.Box(new Vector3(0, 0.12f, 0.155f), new Vector3(0.28f, 0.34f, 0.015f), c);
            b.Box(new Vector3(0, -0.2f, 0.18f), new Vector3(0.32f, 0.36f, 0.015f), c);
            b.Box(new Vector3(0, 0.33f, 0.14f), new Vector3(0.3f, 0.02f, 0.01f), c * 0.7f);
            return b.Build("apron");
        });

        // ---------------- construction ----------------
        void Assemble(Appearance look)
        {
            float wide = look.BodyType == 2 ? 1.18f : look.BodyType == 1 ? 0.9f : 1f;
            _wide = wide; _fem = look.BodyType == 1;
            _hairCol = Palette.Hair[Mathf.Abs(look.HairColor) % Palette.Hair.Length];
            var collar = _shirt * 0.8f;
            _models = ModelLib.Has("Characters/torso_m");
            Hips = Joint("hips", transform, new Vector3(0, 0.95f, 0));
            _pelvis = _models ? MeshKit.Part("pelvis", Hips, Model("pelvis", ("cloth", _pants)), new Vector3(0, -0.02f, 0), new Vector3(wide, 1, 1))
                              : MeshKit.Part("pelvis", Hips, MeshKit.Ball(_pants), new Vector3(0, -0.02f, 0), new Vector3(0.34f * wide, 0.2f, 0.22f));
            Torso = Joint("torso", Hips, new Vector3(0, 0.08f, 0));
            _torsoGo = MeshKit.Part("chest", Torso, TorsoMesh(_shirt, collar, false, _fem), new Vector3(0, 0.03f, 0), new Vector3(wide * (_fem ? 0.94f : 1.04f), 1f, wide));
            if (_fem && !_models) _bust = MeshKit.Part("bust", Torso, MeshKit.Ball(_shirt), new Vector3(0, 0.34f, 0.075f), new Vector3(0.3f, 0.13f, 0.12f));
            _hem = MeshKit.Part("hem", Torso, HemMesh(_shirt * 0.92f, _fem ? 0.2f : 0.14f), new Vector3(0, 0.03f, 0), new Vector3(wide, 1f, wide));
            MeshKit.Part("belt", Torso, BeltMesh(MeshKit.Hex("#3a2a1a"), MeshKit.Hex("#d9b44a")), new Vector3(0, 0.03f, 0), new Vector3(wide * 1.02f, 1f, wide * 1.02f));
            _neck = MeshKit.Part("neck", Torso, NeckMesh(_skin), new Vector3(0, 0.55f, 0), _models ? Vector3.one : new Vector3(0.1f, 0.09f, 0.1f));
            Head = Joint("head", Torso, new Vector3(0, 0.58f, 0));
            Head.localScale = Vector3.one * 1.08f;   // a touch of the chunky, readable-at-a-distance style
            _face = MeshKit.Part("face", Head, HeadMesh(_skin), Vector3.zero, Vector3.one);
            _nose = MeshKit.Part("features", Head, FaceMesh(_hairCol * 0.85f), Vector3.zero, Vector3.one);
            BuildHair(look);

            ShoulderL = Joint("shoulderL", Torso, new Vector3(-0.25f * wide, 0.45f, 0));
            ShoulderR = Joint("shoulderR", Torso, new Vector3(0.25f * wide, 0.45f, 0));
            _upperL = MeshKit.Part("upperL", ShoulderL, SleeveMesh(_shirt), Vector3.zero, Vector3.one);
            _upperR = MeshKit.Part("upperR", ShoulderR, SleeveMesh(_shirt), Vector3.zero, Vector3.one);
            ElbowL = Joint("elbowL", ShoulderL, new Vector3(0, -0.29f, 0));
            ElbowR = Joint("elbowR", ShoulderR, new Vector3(0, -0.29f, 0));
            _lowerL = MeshKit.Part("lowerL", ElbowL, ForearmMesh(_skin), Vector3.zero, Vector3.one);
            _lowerR = MeshKit.Part("lowerR", ElbowR, ForearmMesh(_skin), Vector3.zero, Vector3.one);
            HandL = Joint("handL", ElbowL, new Vector3(0, -0.28f, 0));
            HandR = Joint("handR", ElbowR, new Vector3(0, -0.28f, 0));
            _fistL = MeshKit.Part("fistL", HandL, HandMesh(_skin), Vector3.zero, new Vector3(-1, 1, 1));
            _fistR = MeshKit.Part("fistR", HandR, HandMesh(_skin), Vector3.zero, Vector3.one);

            LegL = Joint("legL", Hips, new Vector3(-0.095f * wide, -0.06f, 0));
            LegR = Joint("legR", Hips, new Vector3(0.095f * wide, -0.06f, 0));
            _thighL = MeshKit.Part("thighL", LegL, ThighMesh(_pants), Vector3.zero, new Vector3(wide, 1, wide));
            _thighR = MeshKit.Part("thighR", LegR, ThighMesh(_pants), Vector3.zero, new Vector3(wide, 1, wide));
            KneeL = Joint("kneeL", LegL, new Vector3(0, -0.43f, 0));
            KneeR = Joint("kneeR", LegR, new Vector3(0, -0.43f, 0));
            _shinL = MeshKit.Part("shinL", KneeL, ShinMesh(_pants * 0.92f), Vector3.zero, Vector3.one);
            _shinR = MeshKit.Part("shinR", KneeR, ShinMesh(_pants * 0.92f), Vector3.zero, Vector3.one);
            var boot = BootMesh(MeshKit.Hex("#4a3220"));
            MeshKit.Part("footL", KneeL, boot, Vector3.zero, Vector3.one);
            MeshKit.Part("footR", KneeR, boot, Vector3.zero, Vector3.one);
        }

        float _wide = 1f; bool _fem, _models; Color _hairCol; GameObject _hem, _robe, _apron, _bust, _pelvis;
        Mesh NeckMesh(Color skin) => _models ? Model("neck", ("skin", skin)) : MeshKit.Tube(skin);

        void BuildHair(Appearance look)
        {
            var hc = _hairCol;
            var m = MeshKit.Ball(hc);
            var root = new GameObject("hair").transform; root.SetParent(Head, false);
            _hair = root.gameObject;
            int style = Mathf.Abs(look.HairStyle) % 7;
            var model = style == 0 ? null : Model("hair" + style, ("hair", hc));
            if (model != null) { MeshKit.Part("hair" + style, root, model, Vector3.zero, Vector3.one); return; }
            void P(string n, Mesh mesh, Vector3 at, Vector3 size, Quaternion? r = null) => MeshKit.Part(n, root, mesh, at, size, r);
            switch (Mathf.Abs(look.HairStyle) % 7)
            {
                case 0: break;   // bald (a fringe of stubble at the back)
                case 1:          // short, with a side-swept fringe
                    P("cap", m, new Vector3(0, 0.215f, -0.02f), new Vector3(0.285f, 0.2f, 0.29f));
                    P("fringe", m, new Vector3(0.03f, 0.245f, 0.095f), new Vector3(0.22f, 0.07f, 0.1f), Quaternion.Euler(0, 0, -10)); break;
                case 2:          // tied back in a tail
                    P("cap", m, new Vector3(0, 0.21f, -0.025f), new Vector3(0.29f, 0.23f, 0.3f));
                    P("tie", MeshKit.Ball(hc * 0.7f), new Vector3(0, 0.17f, -0.155f), new Vector3(0.06f, 0.06f, 0.05f));
                    P("tail", MeshKit.Capsule(hc), new Vector3(0, 0.07f, -0.17f), new Vector3(0.075f, 0.2f, 0.075f), Quaternion.Euler(-12, 0, 0)); break;
                case 3:          // long, past the shoulders
                    P("cap", m, new Vector3(0, 0.2f, -0.025f), new Vector3(0.3f, 0.27f, 0.3f));
                    P("back", MeshKit.Capsule(hc), new Vector3(0, 0.02f, -0.1f), new Vector3(0.26f, 0.3f, 0.1f));
                    P("lockL", MeshKit.Capsule(hc), new Vector3(-0.125f, 0.07f, 0.02f), new Vector3(0.06f, 0.17f, 0.07f));
                    P("lockR", MeshKit.Capsule(hc), new Vector3(0.125f, 0.07f, 0.02f), new Vector3(0.06f, 0.17f, 0.07f));
                    P("fringe", m, new Vector3(0, 0.25f, 0.09f), new Vector3(0.24f, 0.07f, 0.09f)); break;
                case 4:          // cropped flat top
                    P("top", MeshKit.Box(hc), new Vector3(0, 0.275f, -0.01f), new Vector3(0.24f, 0.08f, 0.26f));
                    P("sides", m, new Vector3(0, 0.2f, -0.025f), new Vector3(0.28f, 0.16f, 0.28f)); break;
                case 5:          // short hair and a full beard with a moustache
                    P("cap", m, new Vector3(0, 0.215f, -0.02f), new Vector3(0.28f, 0.19f, 0.285f));
                    P("beard", m, new Vector3(0, 0.06f, 0.06f), new Vector3(0.22f, 0.16f, 0.15f));
                    P("tache", MeshKit.Box(hc), new Vector3(0, 0.1f, 0.125f), new Vector3(0.09f, 0.022f, 0.02f)); break;
                default:         // shaved sides and a crest
                    P("sides", m, new Vector3(0, 0.215f, -0.01f), new Vector3(0.27f, 0.16f, 0.28f));
                    P("crest", MeshKit.Box(hc), new Vector3(0, 0.31f, -0.02f), new Vector3(0.055f, 0.1f, 0.27f)); break;
            }
        }

        /// <summary>A long robe over the legs (mages, priests): the tunic hem grows down to the ankles.</summary>
        public void SetRobe(Color c)
        {
            if (_robe) Destroy(_robe);
            _robe = MeshKit.Part("robe", Torso, HemMesh(c, 0.88f), new Vector3(0, 0.03f, 0), new Vector3(_wide * 1.05f, 1f, _wide * 1.05f));
            if (_hem) _hem.SetActive(false);
            SetArmour(c, false);
        }

        /// <summary>Dress a named townsperson for their trade: robes for mages and priests, aprons for smiths and cooks, plate for guards.</summary>
        public void DressFor(string role, int seed)
        {
            string r = (role ?? "").ToLowerInvariant();
            bool Has(params string[] w) { foreach (var x in w) if (r.Contains(x)) return true; return false; }
            if (Has("archmage", "mage", "wizard", "magister", "sorcer", "arcan", "rune"))
            {
                var robe = MeshKit.Hex(new[] { "#3a4a9a", "#5a3a8a", "#2a5a7a", "#7a2a4a" }[Mathf.Abs(seed) % 4]);
                SetRobe(robe); SetHelm("wizardhat", robe * 0.85f); SetWeapon("staff", MeshKit.Hex("#9ad0ff"));
            }
            else if (Has("priest", "monk", "cleric", "druid", "abbot", "acolyte", "shaman")) SetRobe(MeshKit.Hex(Has("druid", "shaman") ? "#4a6a3a" : "#d8d0b8"));
            else if (Has("smith", "forge", "armour", "armor", "miner", "tanner")) SetApron(MeshKit.Hex("#5a3a22"));
            else if (Has("cook", "chef", "baker", "brew", "inn", "barkeep", "tavern", "fishmonger", "butcher")) SetApron(MeshKit.Hex("#e8e0d0"));
            else if (Has("guard", "captain", "knight", "warden", "soldier", "sergeant", "commander", "quartermaster"))
            { SetArmour(MeshKit.Hex("#8a8d91"), true); SetLegs(MeshKit.Hex("#6a6d71")); if (!_weapon) SetWeapon("sword", MeshKit.Hex("#c9d1d8")); }
            else if (Has("merchant", "trader", "shop", "keeper", "clerk", "banker", "teller")) SetCape(MeshKit.Hex("#6a2a2a"));
        }

        /// <summary>A work apron (smiths, cooks, shopkeepers).</summary>
        public void SetApron(Color c)
        {
            if (_apron) Destroy(_apron);
            _apron = MeshKit.Part("apron", Torso, ApronMesh(c), Vector3.zero, new Vector3(_wide, 1, 1));
        }

        // ---------------- equipment visuals ----------------
        public void ClearGear()
        {
            foreach (var g in new[] { _weapon, _shield, _helm, _cape }) if (g) Destroy(g);
            _weapon = _shield = _helm = _cape = null;
            if (_hair) _hair.SetActive(!_goblin);
        }

        public void ApplyGear(ContentDb db, Equipment gear)
        {
            ClearGear();
            var w = gear.Def(db, EquipSlot.Weapon);
            if (w != null) SetWeapon(w.Model, MeshKit.Hex(w.Color));
            var s = gear.Def(db, EquipSlot.Shield);
            if (s != null) SetShield(MeshKit.Hex(s.Color));
            var h = gear.Def(db, EquipSlot.Head);
            bool goblin = h != null && h.Model == "goblin";
            SetGoblin(goblin, goblin ? MeshKit.Hex(h.Color) : _skin);
            if (h != null && !goblin) SetHelm(h.Model, MeshKit.Hex(h.Color), string.IsNullOrEmpty(h.Trim) ? (Color?)null : MeshKit.Hex(h.Trim), h.Glow);
            var body = gear.Def(db, EquipSlot.Body);
            SetArmour(body != null ? MeshKit.Hex(body.Color) : _shirt, body != null && body.Model == "platebody");
            var legs = gear.Def(db, EquipSlot.Legs);
            SetLegs(legs != null ? MeshKit.Hex(legs.Color) : _pants);
            var cape = gear.Def(db, EquipSlot.Cape);
            if (cape != null) SetCape(cape);
        }

        public void SetArmour(Color c, bool plate)
        {
            _torsoGo.GetComponent<MeshFilter>().sharedMesh = TorsoMesh(c, plate ? c * 0.7f : c * 0.8f, plate, _fem);
            _upperL.GetComponent<MeshFilter>().sharedMesh = SleeveMesh(c);
            _upperR.GetComponent<MeshFilter>().sharedMesh = SleeveMesh(c);
            if (_bust) _bust.GetComponent<MeshFilter>().sharedMesh = MeshKit.Ball(plate ? c * 1.12f : c);
            if (_hem) _hem.GetComponent<MeshFilter>().sharedMesh = HemMesh(c * (plate ? 0.8f : 0.92f), _fem ? 0.2f : 0.14f);
            foreach (Transform t in Torso) if (t.name == "pauldron") Destroy(t.gameObject);
            if (plate)
            {
                var shoulder = Model("pauldron", ("metal", c));
                foreach (var x in new[] { -0.26f, 0.26f })
                {
                    if (shoulder != null) { MeshKit.Part("pauldron", Torso, shoulder, new Vector3(x * _wide, 0.47f, 0), new Vector3(Mathf.Sign(x), 1, 1)); continue; }
                    MeshKit.Part("pauldron", Torso, MeshKit.Ball(c * 1.1f), new Vector3(x * _wide, 0.47f, 0), new Vector3(0.21f, 0.15f, 0.23f));
                    MeshKit.Part("pauldron", Torso, MeshKit.Ball(c * 0.85f), new Vector3(x * _wide * 1.05f, 0.43f, 0), new Vector3(0.19f, 0.06f, 0.21f));
                }
            }
        }

        /// <summary>A goblin glamour: green skin, long pointed ears, no hair and a head shorter.</summary>
        public void SetGoblin(bool on, Color c, bool shrink = true)
        {
            if (on == _goblin) return;
            _goblin = on;
            var skin = on ? c : _skin;
            _neck.GetComponent<MeshFilter>().sharedMesh = NeckMesh(skin);
            _face.GetComponent<MeshFilter>().sharedMesh = HeadMesh(skin);
            _nose.GetComponent<MeshFilter>().sharedMesh = FaceMesh(on ? skin * 0.6f : _hairCol * 0.85f);
            if (_goblinNose) Destroy(_goblinNose);
            var gNose = on ? Model("goblin_nose", ("skin", skin * 0.92f)) : null;
            if (on && gNose != null) _goblinNose = MeshKit.Part("goblin nose", Head, gNose, Vector3.zero, Vector3.one);
            else if (on) _goblinNose = MeshKit.Part("goblin nose", Head, MeshKit.Box(skin * 0.9f), new Vector3(0, 0.13f, 0.16f), new Vector3(0.06f, 0.08f, 0.11f), Quaternion.Euler(-15, 0, 0));
            _lowerL.GetComponent<MeshFilter>().sharedMesh = ForearmMesh(skin);
            _lowerR.GetComponent<MeshFilter>().sharedMesh = ForearmMesh(skin);
            _fistL.GetComponent<MeshFilter>().sharedMesh = HandMesh(skin);
            _fistR.GetComponent<MeshFilter>().sharedMesh = HandMesh(skin);
            if (_earL) Destroy(_earL); if (_earR) Destroy(_earR);
            _earL = _earR = null;
            var gEar = on ? Model("goblin_ear", ("skin", skin)) : null;
            if (on && gEar != null)
            {
                _earL = MeshKit.Part("earL", Head, gEar, Vector3.zero, new Vector3(-1, 1, 1));
                _earR = MeshKit.Part("earR", Head, gEar, Vector3.zero, Vector3.one);
            }
            else if (on)
            {
                _earL = MeshKit.Part("earL", Head, MeshKit.Box(skin), new Vector3(-0.16f, 0.17f, -0.01f), new Vector3(0.16f, 0.05f, 0.05f), Quaternion.Euler(0, 15, -28));
                _earR = MeshKit.Part("earR", Head, MeshKit.Box(skin), new Vector3(0.16f, 0.17f, -0.01f), new Vector3(0.16f, 0.05f, 0.05f), Quaternion.Euler(0, -15, 28));
            }
            if (_hair) _hair.SetActive(!on);
            transform.localScale = Vector3.one * Scale * (on && shrink ? 0.8f : 1f);
        }

        /// <summary>
        /// Dresses the rig as a monster shaped like a person (<see cref="CreatureRig.LookOf"/>): a skull and bare
        /// bones, a troll's or a yeti's head and bare hide, a fish-folk head, a ghoul, a hooded wraith in rags with no
        /// legs, a scarecrow's sack, a mummy's wraps, or a goblin's ears and nose. Call it after the gear, since
        /// armour and robes change the torso and sleeves. <paramref name="armoured"/> keeps the torso (plate on bones).
        /// </summary>
        public void SetFoe(string look, Color col, Color hair, bool armoured = false)
        {
            if (string.IsNullOrEmpty(look) || !_models) return;
            void Swap(GameObject go, Mesh m) { if (go && m != null) go.GetComponent<MeshFilter>().sharedMesh = m; }
            GameObject Child(Transform t, string n) { var c = t ? t.Find(n) : null; return c ? c.gameObject : null; }
            void Pair(GameObject a, GameObject b, Mesh m) { Swap(a, m); Swap(b, m); }
            var footL = Child(KneeL, "footL"); var footR = Child(KneeR, "footR"); var belt = Child(Torso, "belt");
            void HideFace() { if (_nose) _nose.SetActive(false); if (_hair) _hair.SetActive(false); }
            void Bare(Color skin, bool chest)   // bare hide: chest, arms, shins and feet
            {
                if (chest) { Swap(_torsoGo, Model("torso_bare", ("skin", skin), ("skin*0.93", skin * 0.9f))); if (_hem) _hem.SetActive(true); }
                var arm = Model("sleeve", ("cloth", skin), ("cloth*0.8", skin));
                Pair(_upperL, _upperR, arm);
                Pair(_lowerL, _lowerR, ForearmMesh(skin));
                Pair(_fistL, _fistR, HandMesh(skin));
                Pair(_shinL, _shinR, Model("shin", ("cloth", skin)));
                Pair(footL, footR, Model("bare_foot", ("skin", skin), ("skin*0.93", skin * 0.85f)));
                Swap(_neck, NeckMesh(skin));
            }
            var leather = MeshKit.Hex("#4a3424");
            switch (look)
            {
                case "goblin":
                    SetGoblin(true, col, false);
                    break;
                case "skeleton":
                {
                    var bone = Color.Lerp(col, MeshKit.Hex("#e6dfcb"), 0.55f);
                    (string, Color)[] Z() => new[] { ("bone", bone), ("bone*0.78", bone * 0.78f) };
                    Swap(_face, Model("skull", Z())); HideFace();
                    Swap(_neck, Model("bone_neck", Z()));
                    Pair(_upperL, _upperR, Model("bone_upper", Z()));
                    Pair(_lowerL, _lowerR, Model("bone_fore", Z()));
                    Pair(_fistL, _fistR, Model("bone_hand", Z()));
                    Pair(_shinL, _shinR, Model("bone_shin", Z()));
                    Pair(footL, footR, Model("bone_foot", Z()));
                    if (!armoured)
                    {
                        Swap(_torsoGo, Model("ribcage", Z()));
                        Pair(_thighL, _thighR, Model("bone_thigh", Z()));
                        Swap(_pelvis, Model("bone_pelvis", Z()));
                        if (_hem) _hem.SetActive(false); if (belt) belt.SetActive(false);
                    }
                    break;
                }
                case "troll":
                    Swap(_face, Model("troll_head", ("skin", col), ("skin*0.93", col * 0.85f))); HideFace();
                    Bare(col, true);
                    if (_hem) _hem.GetComponent<MeshFilter>().sharedMesh = HemMesh(leather, 0.14f);
                    SetLegs(leather);
                    Pair(_shinL, _shinR, Model("shin", ("cloth", col)));
                    break;
                case "yeti":
                    Swap(_face, Model("yeti_head", ("skin", col))); HideFace();
                    Bare(col, true);
                    if (_hem) _hem.SetActive(false); if (belt) belt.SetActive(false);
                    SetLegs(col * 0.95f);
                    MeshKit.Part("mantle", Torso, Model("fur_mantle", ("fur", col * 0.92f)), new Vector3(0, 0.03f, 0), new Vector3(_wide, 1, _wide));
                    break;
                case "giant":
                    MeshKit.Part("beard", Head, Model("giant_beard", ("hair", hair)), Vector3.zero, Vector3.one);
                    MeshKit.Part("mantle", Torso, Model("fur_mantle", ("fur", MeshKit.Hex("#8a7058"))), new Vector3(0, 0.03f, 0), new Vector3(_wide, 1, _wide));
                    break;
                case "fishfolk":
                    Swap(_face, Model("fish_head", ("skin", col), ("skin*0.7", col * 0.7f))); HideFace();
                    Bare(col, _robe == null);
                    if (_robe == null && _hem) _hem.GetComponent<MeshFilter>().sharedMesh = HemMesh(leather, 0.14f);
                    break;
                case "ghoul":
                    Swap(_face, Model("ghoul_head", ("skin", col), ("hair", MeshKit.Hex("#3a3632")))); HideFace();
                    Bare(col, _robe == null);
                    break;
                case "wraith":
                {
                    if (_face) _face.SetActive(false); HideFace();
                    if (_neck) _neck.SetActive(false);
                    if (_helm) Destroy(_helm);
                    _helm = MeshKit.Part("hood", Head, Model("wraith_hood", ("cloth", col * 0.8f)), Vector3.zero, Vector3.one);
                    var sleeve = Model("sleeve", ("cloth", col), ("cloth*0.8", col * 0.8f));
                    Pair(_lowerL, _lowerR, sleeve);
                    Pair(_fistL, _fistR, Model("bone_hand", ("bone", Color.Lerp(col, Color.white, 0.5f))));
                    foreach (var g in new[] { _thighL, _thighR, _shinL, _shinR, footL, footR, _pelvis, _robe }) if (g) g.SetActive(false);
                    if (_hem) _hem.SetActive(false); if (belt) belt.SetActive(false);
                    MeshKit.Part("rags", Torso, Model("tatters", ("cloth", col)), new Vector3(0, 0.03f, 0), new Vector3(_wide * 1.05f, 1f, _wide * 1.05f));
                    break;
                }
                case "scarecrow":
                    Swap(_face, Model("sack_head")); HideFace();
                    Pair(_fistL, _fistR, Model("hand", ("skin", MeshKit.Hex("#d8b850"))));
                    break;
                case "mummy":
                    Swap(_face, Model("mummy_head", ("cloth", col), ("cloth*0.8", col * 0.82f))); HideFace();
                    break;
            }
        }

        /// <summary>An extra modelled piece on the head (a scarf mask, a helm's horns, a wide hat).</summary>
        public void AddHeadPiece(string model, Color c)
        {
            var m = Model(model, ("cloth", c), ("metal", c), ("horn", MeshKit.Hex("#d8ccb0")));
            if (m == null) return;
            MeshKit.Part(model, Head, m, Vector3.zero, Vector3.one);
            if (model == "wide_hat" && _hair) _hair.SetActive(false);
        }

        public void SetLegs(Color c)
        {
            if (_models && _pelvis) _pelvis.GetComponent<MeshFilter>().sharedMesh = Model("pelvis", ("cloth", c));
            _thighL.GetComponent<MeshFilter>().sharedMesh = ThighMesh(c);
            _thighR.GetComponent<MeshFilter>().sharedMesh = ThighMesh(c);
            _shinL.GetComponent<MeshFilter>().sharedMesh = ShinMesh(c * 0.92f);
            _shinR.GetComponent<MeshFilter>().sharedMesh = ShinMesh(c * 0.92f);
        }

        public void SetHelm(string model, Color c, Color? trim = null, bool glow = false)
        {
            if (_helm) Destroy(_helm);
            var made = model == "cowl" ? Model("hood", ("cloth", c)) : model == "wizardhat" ? Model("wizardhat", ("cloth", c))
                     : IsMetalHelm(model) ? Model("helm", ("metal", c)) : null;
            if (made != null)
            {
                _helm = MeshKit.Part("helm", Head, made, Vector3.zero, Vector3.one, null, glow ? MeshKit.Glow(c * 0.35f) : null);
                if (_hair) _hair.SetActive(false);
                return;
            }
            var b = new MeshBuilder();
            var tr = trim ?? MeshKit.Hex("#d9b44a");
            switch (model)
            {
                case "sunhat":
                    b.Cylinder(new Vector3(0, 0.235f, 0), 0.34f, 0.32f, 0.02f, 18, c);
                    b.Cylinder(new Vector3(0, 0.24f, -0.01f), 0.165f, 0.135f, 0.13f, 14, c);
                    b.Cylinder(new Vector3(0, 0.255f, -0.01f), 0.168f, 0.162f, 0.035f, 14, tr, false);
                    break;
                case "jester":
                    b.Cylinder(new Vector3(0, 0.19f, -0.01f), 0.168f, 0.165f, 0.06f, 14, tr);
                    b.Sphere(new Vector3(0, 0.245f, -0.01f), new Vector3(0.16f, 0.09f, 0.16f), 4, 10, c);
                    foreach (var sx in new[] { -1f, 1f })
                    {
                        var old = b.M;
                        b.M = old * Matrix4x4.TRS(new Vector3(sx * 0.07f, 0.26f, -0.01f), Quaternion.Euler(0, 0, -sx * 58), Vector3.one);
                        b.Cone(Vector3.zero, 0.075f, 0.3f, 7, sx < 0 ? c : Color.Lerp(c, Color.white, 0.35f));
                        b.Sphere(new Vector3(0, 0.31f, 0), Vector3.one * 0.04f, 3, 6, tr);
                        b.M = old;
                    }
                    break;
                case "garland":
                    for (int i = 0; i < 14; i++)
                    {
                        float a = i * Mathf.PI * 2 / 14;
                        var p = new Vector3(Mathf.Cos(a) * 0.15f, 0.225f, Mathf.Sin(a) * 0.15f - 0.01f);
                        b.Box(p, new Vector3(0.045f, 0.02f, 0.045f), MeshKit.Hex("#3f8a3a"));
                        b.Sphere(p + Vector3.up * 0.018f, Vector3.one * 0.032f, 3, 6, i % 2 == 0 ? c : tr);
                    }
                    break;
                case "antlers":
                    Hood(b, c);
                    foreach (var sx in new[] { -1f, 1f })
                    {
                        var old = b.M;
                        b.M = old * Matrix4x4.TRS(new Vector3(sx * 0.09f, 0.3f, -0.03f), Quaternion.Euler(0, 0, -sx * 28), Vector3.one);
                        b.Box(new Vector3(0, 0.1f, 0), new Vector3(0.026f, 0.2f, 0.026f), tr);
                        var o2 = b.M;
                        b.M = o2 * Matrix4x4.TRS(new Vector3(0, 0.09f, 0), Quaternion.Euler(0, 0, -sx * 50), Vector3.one); b.Box(new Vector3(0, 0.05f, 0), new Vector3(0.02f, 0.1f, 0.02f), tr); b.M = o2;
                        b.M = o2 * Matrix4x4.TRS(new Vector3(0, 0.19f, 0), Quaternion.Euler(0, 0, sx * 35), Vector3.one); b.Box(new Vector3(0, 0.05f, 0), new Vector3(0.02f, 0.1f, 0.02f), tr); b.M = o2;
                        b.M = o2 * Matrix4x4.TRS(new Vector3(0, 0.19f, 0), Quaternion.Euler(0, 0, -sx * 30), Vector3.one); b.Box(new Vector3(0, 0.06f, 0), new Vector3(0.018f, 0.12f, 0.018f), tr); b.M = o2;
                        b.M = old;
                    }
                    break;
                case "spikecrown":
                    b.Cylinder(new Vector3(0, 0.2f, -0.01f), 0.165f, 0.162f, 0.05f, 16, c);
                    for (int i = 0; i < 10; i++)
                    {
                        float a = i * Mathf.PI / 5;
                        b.Cone(new Vector3(Mathf.Cos(a) * 0.155f, 0.245f, Mathf.Sin(a) * 0.155f - 0.01f), 0.028f, i % 2 == 0 ? 0.14f : 0.08f, 5, i % 2 == 0 ? Color.Lerp(c, Color.white, 0.4f) : c);
                    }
                    break;
                case "halo":
                    for (int i = 0; i < 20; i++)
                    {
                        float a = i * Mathf.PI / 10;
                        b.Sphere(new Vector3(Mathf.Cos(a) * 0.18f, 0.4f, Mathf.Sin(a) * 0.18f - 0.01f), new Vector3(0.045f, 0.026f, 0.045f), 3, 6, c);
                    }
                    break;
                case "wizardhat": b.Cone(new Vector3(0, 0.22f, 0), 0.2f, 0.45f, 10, c); b.Cylinder(new Vector3(0, 0.2f, 0), 0.28f, 0.28f, 0.03f, 12, c); break;
                case "cap": b.Sphere(new Vector3(0, 0.25f, 0), new Vector3(0.28f, 0.14f, 0.28f), 4, 10, c); b.Box(new Vector3(0.12f, 0.36f, -0.05f), new Vector3(0.03f, 0.22f, 0.03f), MeshKit.Hex("#f2f2f2")); break;
                case "circlet": for (int i = 0; i < 10; i++) { float a = i * Mathf.PI / 5; b.Box(new Vector3(Mathf.Cos(a) * 0.135f, 0.22f, Mathf.Sin(a) * 0.135f), new Vector3(0.05f, 0.04f, 0.05f), c); } break;
                case "cowl": Hood(b, c); break;
                default: MetalHelm(b, c); break;
            }
            _helm = MeshKit.Part("helm", Head, b.Build("helm"), Vector3.zero, Vector3.one, null, glow ? MeshKit.Glow(c * 0.35f) : null);
            if (_hair) _hair.SetActive(model == "circlet" || model == "garland" || model == "halo");
        }

        static bool IsMetalHelm(string model) =>
            model != "sunhat" && model != "jester" && model != "garland" && model != "antlers" && model != "spikecrown" && model != "halo"
            && model != "wizardhat" && model != "cap" && model != "circlet" && model != "cowl";

        /// <summary>An open-faced metal helm sized to the head: skull cap, brow band, nose guard, cheek and neck guards, a ridge on top.</summary>
        static void MetalHelm(MeshBuilder b, Color c)
        {
            var dark = Color.Lerp(c, Color.black, 0.3f); var shine = Color.Lerp(c, Color.white, 0.18f);
            b.Sphere(new Vector3(0, 0.215f, -0.012f), new Vector3(0.152f, 0.105f, 0.158f), 6, 12, c, d => d.y > 0.6f ? shine : c);   // skull cap
            b.Cylinder(new Vector3(0, 0.168f, -0.012f), 0.16f, 0.158f, 0.04f, 14, dark, false);                                       // brow band
            b.Box(new Vector3(0, 0.15f, 0.158f), new Vector3(0.026f, 0.085f, 0.016f), dark);                                          // nose guard
            foreach (var x in new[] { -1f, 1f })
            {
                var old = b.M;
                b.M = old * Matrix4x4.TRS(new Vector3(x * 0.128f, 0.105f, 0.05f), Quaternion.Euler(0, x * 14, x * -5), Vector3.one);
                b.Box(Vector3.zero, new Vector3(0.018f, 0.12f, 0.09f), c);                                                            // cheek guard, hugging the jaw
                b.M = old;
            }
            var o2 = b.M;
            b.M = o2 * Matrix4x4.TRS(new Vector3(0, 0.1f, -0.135f), Quaternion.Euler(-14, 0, 0), Vector3.one);
            b.Box(Vector3.zero, new Vector3(0.27f, 0.12f, 0.025f), c);                                                                // neck guard
            b.M = o2;
            for (int i = -3; i <= 3; i++)   // a low comb following the curve of the cap
            {
                float a = i * 0.36f;
                var at = new Vector3(0, 0.215f + 0.105f * Mathf.Cos(a), -0.012f + 0.158f * Mathf.Sin(a));
                var o3 = b.M; b.M = o3 * Matrix4x4.TRS(at, Quaternion.Euler(a * Mathf.Rad2Deg, 0, 0), Vector3.one);
                b.Box(new Vector3(0, 0.012f, 0), new Vector3(0.02f, 0.03f, 0.06f), dark);
                b.M = o3;
            }
            foreach (var a in new[] { -0.9f, -0.45f, 0.45f, 0.9f, 2.2f, -2.2f, 3.14f })   // rivets on the brow band
                b.Sphere(new Vector3(Mathf.Sin(a) * 0.162f, 0.188f, -0.012f + Mathf.Cos(a) * 0.162f), Vector3.one * 0.011f, 2, 4, shine);
        }

        /// <summary>A hood or coif: a crown over the head, flaps beside the face, and a collar draped to the shoulders.</summary>
        static void Hood(MeshBuilder b, Color c)
        {
            var rim = Color.Lerp(c, Color.black, 0.22f);
            b.Sphere(new Vector3(0, 0.19f, -0.04f), new Vector3(0.162f, 0.15f, 0.16f), 6, 12, c);                                    // crown, set back from the face
            foreach (var x in new[] { -1f, 1f })
            {
                var old = b.M;
                b.M = old * Matrix4x4.TRS(new Vector3(x * 0.142f, 0.1f, 0.03f), Quaternion.Euler(0, x * -10, 0), Vector3.one);
                b.Box(Vector3.zero, new Vector3(0.03f, 0.2f, 0.17f), c);                                                              // side flap
                b.Box(new Vector3(-x * 0.002f, 0, 0.088f), new Vector3(0.034f, 0.2f, 0.014f), rim);                                  // its edge
                b.M = old;
            }
            b.Cylinder(new Vector3(0, -0.04f, -0.01f), 0.17f, 0.2f, 0.08f, 12, c, false);                                             // collar
            b.Box(new Vector3(0, 0.03f, -0.13f), new Vector3(0.27f, 0.2f, 0.06f), c);                                                // back drape
        }

        public void SetShield(Color c)
        {
            if (_shield) Destroy(_shield);
            var made = Model("shield", ("paint", c));
            if (made != null) { _shield = MeshKit.Part("shield", ElbowL, made, new Vector3(-0.08f, -0.14f, 0), Vector3.one); return; }
            var b = new MeshBuilder();
            b.Box(Vector3.zero, new Vector3(0.06f, 0.5f, 0.4f), c);
            b.Box(new Vector3(-0.035f, 0, 0), new Vector3(0.02f, 0.1f, 0.1f), MeshKit.Hex("#d9b44a"));
            _shield = MeshKit.Part("shield", ElbowL, b.Build("shield"), new Vector3(-0.08f, -0.14f, 0), Vector3.one);
        }

        /// <summary>A worn cape: plain, or a cosmetic one with a hem, patches, stars or wings (glowing, for the rarest).</summary>
        public void SetCape(ItemDef d)
        {
            var c = MeshKit.Hex(d.Color);
            if (string.IsNullOrEmpty(d.Trim) && d.Model != "wings" && d.Model != "phoenix" && d.Model != "patchwork" && d.Model != "starcape" && !d.Glow) { SetCape(c); return; }
            if (_cape) Destroy(_cape);
            var tr = string.IsNullOrEmpty(d.Trim) ? MeshKit.Hex("#d9b44a") : MeshKit.Hex(d.Trim);
            var b = new MeshBuilder();
            float w = 0.44f * _wide;
            b.M = Matrix4x4.TRS(new Vector3(0, 0.12f, -0.168f), Quaternion.Euler(8, 0, 0), Vector3.one);
            if (d.Model == "wings" || d.Model == "phoenix")
            {
                var root = b.M;
                bool ph = d.Model == "phoenix";
                var mid = Color.Lerp(c, tr, 0.5f);
                foreach (var sx in new[] { -1f, 1f })
                {
                    b.M = root * Matrix4x4.TRS(new Vector3(sx * 0.06f, ph ? 0.3f : 0.22f, -0.02f), Quaternion.Euler(0, sx * (ph ? 20 : 28), sx * (ph ? -18 : 14)), Vector3.one * (ph ? 1.3f : 1f));
                    if (ph)   // flames: a fan of long feathers, red at the root, gold at the tips
                        for (int f = 0; f < 6; f++)
                        {
                            var o2 = b.M;
                            b.M = o2 * Matrix4x4.TRS(new Vector3(sx * 0.05f, -0.05f, -0.01f), Quaternion.Euler(0, 0, sx * (20 + f * 14)), Vector3.one);
                            b.Box(new Vector3(0, -0.28f, 0), new Vector3(0.07f, 0.42f, 0.02f), c);
                            b.Box(new Vector3(0, -0.56f, -0.002f), new Vector3(0.06f, 0.18f, 0.024f), f % 2 == 0 ? tr : mid);
                            b.M = o2;
                        }
                    b.Box(new Vector3(sx * 0.2f, -0.2f, 0), new Vector3(0.4f, 0.62f, 0.025f), c);
                    for (int f = 0; f < 4; f++)   // long feathers below
                        b.Box(new Vector3(sx * (0.06f + f * 0.1f), -0.55f + f * 0.06f, -0.005f), new Vector3(0.08f, 0.22f, 0.03f), f % 2 == 0 ? tr : c);
                    b.Box(new Vector3(sx * 0.2f, 0.1f, -0.004f), new Vector3(0.42f, 0.05f, 0.03f), tr);
                }
                b.M = root;
            }
            else
            {
                b.Box(Vector3.zero, new Vector3(w, 0.8f, 0.03f), c);
                b.Box(new Vector3(0, -0.38f, -0.002f), new Vector3(w + 0.006f, 0.05f, 0.034f), tr);   // hem
                b.Box(new Vector3(0, 0.39f, 0), new Vector3(w + 0.02f, 0.04f, 0.04f), tr);           // collar
                if (d.Model == "patchwork")
                    foreach (var (x, y, i) in new[] { (-0.1f, 0.2f, 0), (0.09f, 0.05f, 1), (-0.06f, -0.15f, 2), (0.11f, -0.26f, 0), (0.02f, 0.3f, 1) })
                        b.Box(new Vector3(x * _wide, y, -0.017f), new Vector3(0.12f, 0.12f, 0.005f), i == 0 ? tr : i == 1 ? c * 0.7f : Color.Lerp(c, Color.white, 0.25f));
                if (d.Model == "starcape")
                    for (int i = 0; i < 14; i++)
                    {
                        float x = Mathf.Sin(i * 2.4f) * 0.17f * _wide, y = 0.3f - i * 0.045f;
                        b.Box(new Vector3(x, y, -0.017f), new Vector3(0.026f, 0.026f, 0.005f), tr);
                    }
            }
            _cape = MeshKit.Part("cape", Torso, b.Build("cape:" + d.Id), Vector3.zero, Vector3.one, null, d.Glow ? MeshKit.Glow(c * 0.28f) : null);
        }

        public void SetCape(Color c)
        {
            if (_cape) Destroy(_cape);
            var made = Model("cape", ("cloth", c));
            if (made != null) { _cape = MeshKit.Part("cape", Torso, made, Vector3.zero, new Vector3(_wide, 1, 1)); return; }
            _cape = MeshKit.Part("cape", Torso, MeshKit.Box(c), new Vector3(0, 0.12f, -0.168f), new Vector3(0.44f * _wide, 0.8f, 0.03f), Quaternion.Euler(8, 0, 0));
        }

        public void SetWeapon(string model, Color c)
        {
            if (_weapon) Destroy(_weapon);
            _weapon = BuildWeapon(model, c, HandR);
            _short = model == "dagger"; _spear = model == "spear";
        }

        public static GameObject BuildWeapon(string model, Color c, Transform hand)
        {
            // modelled in Blender (Tools/Blender/weapons.py) when there is one; "tint" takes the item's colour
            var made = ModelLib.Get("Weapons/" + model, ("tint", c));
            if (made != null) return MeshKit.Part("weapon", hand, made, GripAt(model), Vector3.one, InHand(model));
            var b = new MeshBuilder();
            var wood = MeshKit.Hex("#6b4a2f"); var grip = MeshKit.Hex("#3a2a1a"); var gold = MeshKit.Hex("#d9b44a");
            switch (model)
            {
                case "dagger": b.Box(new Vector3(0, -0.05f, 0), new Vector3(0.04f, 0.12f, 0.04f), grip); b.Box(new Vector3(0, 0.02f, 0), new Vector3(0.12f, 0.03f, 0.04f), gold); b.Box(new Vector3(0, 0.16f, 0), new Vector3(0.05f, 0.26f, 0.015f), c); break;
                case "sword": b.Box(new Vector3(0, -0.07f, 0), new Vector3(0.04f, 0.16f, 0.04f), grip); b.Box(new Vector3(0, 0.03f, 0), new Vector3(0.2f, 0.04f, 0.05f), gold); b.Box(new Vector3(0, 0.42f, 0), new Vector3(0.07f, 0.74f, 0.02f), c); break;
                case "battleaxe": b.Box(new Vector3(0, 0.25f, 0), new Vector3(0.05f, 0.95f, 0.05f), wood); b.Box(new Vector3(0.12f, 0.6f, 0), new Vector3(0.24f, 0.3f, 0.03f), c); b.Box(new Vector3(-0.08f, 0.6f, 0), new Vector3(0.12f, 0.2f, 0.03f), c); break;
                case "pickaxe": b.Box(new Vector3(0, 0.25f, 0), new Vector3(0.05f, 0.8f, 0.05f), wood); b.Box(new Vector3(0, 0.62f, 0), new Vector3(0.55f, 0.06f, 0.05f), c); break;
                case "axe": b.Box(new Vector3(0, 0.22f, 0), new Vector3(0.05f, 0.72f, 0.05f), wood); b.Box(new Vector3(0.1f, 0.5f, 0), new Vector3(0.18f, 0.22f, 0.03f), c); break;
                case "trowel":   // short grip, neck, then a flat blade narrowing to a point
                    b.Box(new Vector3(0, 0.02f, 0), new Vector3(0.045f, 0.14f, 0.045f), wood); b.Box(new Vector3(0, 0.11f, 0), new Vector3(0.015f, 0.05f, 0.015f), new Color(c.r * 0.7f, c.g * 0.7f, c.b * 0.7f));
                    b.Box(new Vector3(0, 0.18f, 0), new Vector3(0.12f, 0.1f, 0.012f), c); b.Box(new Vector3(0, 0.26f, 0), new Vector3(0.08f, 0.07f, 0.012f), c); b.Box(new Vector3(0, 0.315f, 0), new Vector3(0.04f, 0.05f, 0.012f), c);
                    break;
                case "hammer": b.Box(new Vector3(0, 0.12f, 0), new Vector3(0.04f, 0.4f, 0.04f), wood); b.Box(new Vector3(0, 0.33f, 0), new Vector3(0.18f, 0.09f, 0.09f), c); break;
                case "staff": b.Cylinder(new Vector3(0, -0.5f, 0), 0.025f, 0.025f, 1.65f, 6, wood); b.Sphere(new Vector3(0, 1.2f, 0), Vector3.one * 0.1f, 4, 8, c); break;
                case "bow":
                    for (int i = -4; i <= 4; i++)
                    {
                        float a = i / 4f; var p = new Vector3(0, a * 0.55f, -Mathf.Cos(a * 1.2f) * 0.12f + 0.12f);
                        b.Box(p, new Vector3(0.03f, 0.15f, 0.03f), c);
                    }
                    b.Box(new Vector3(0, 0, 0.12f), new Vector3(0.006f, 1.1f, 0.006f), MeshKit.Hex("#f0e6d0"));
                    break;
                case "spear": b.Cylinder(new Vector3(0, -0.4f, 0), 0.025f, 0.025f, 1.7f, 6, wood); b.Cone(new Vector3(0, 1.3f, 0), 0.05f, 0.25f, 5, c); break;
                case "rod": b.Cylinder(Vector3.zero, 0.02f, 0.008f, 1.6f, 5, wood); break;
                case "net": b.Cylinder(Vector3.zero, 0.02f, 0.02f, 0.9f, 5, wood); b.Sphere(new Vector3(0, 1.0f, 0), new Vector3(0.25f, 0.2f, 0.25f), 4, 6, MeshKit.Hex("#c9b18a")); break;
                default: b.Box(new Vector3(0, 0.1f, 0), new Vector3(0.05f, 0.3f, 0.05f), c); break;
            }
            var go = MeshKit.Part("weapon", hand, b.Build("weapon:" + model), GripAt(model), Vector3.one, InHand(model));
            return go;
        }

        /// <summary>How a weapon sits in the fist: pointing out of it, and for anything with an edge or a head (axes,
        /// picks, hammers, blades, the trowel) turned so the edge leads the swing instead of facing sideways.</summary>
        static Quaternion InHand(string model)
        {
            switch (model)
            {
                case "axe": case "battleaxe": case "pickaxe": case "hammer": case "sword": case "dagger": case "trowel":
                    return Quaternion.Euler(90, 0, 0) * Quaternion.Euler(0, EdgeTurn, 0);
                default: return Quaternion.Euler(90, 0, 0);
            }
        }
        public static float EdgeTurn = -90f;

        /// <summary>Where along the weapon the fist holds it: a spear is held part way up the shaft (the butt
        /// behind the hand), so drawn back its point is short of the foe and the thrust drives it in.</summary>
        static Vector3 GripAt(string model) => model == "spear" ? new Vector3(0, 0, -SpearGrip) : Vector3.zero;
        public static float SpearGrip = 0.65f;

        /// <summary>Temporarily show a tool for an activity (pickaxe while mining, etc.) without touching gear.</summary>
        GameObject _tool; string _toolModel;
        public void ShowTool(string model, Color c)
        {
            if (_toolModel == model) return;
            if (_tool) Destroy(_tool);
            _toolModel = model;
            if (_weapon) _weapon.SetActive(model == null);
            if (model != null) _tool = BuildWeapon(model, c, HandR);
        }

        // ---------------- animation ----------------
        public void Strike() { _strike = 1f; }
        public void Hurt() { _hurt = 1f; }

        void Update()
        {
            float dt = Time.deltaTime;
            if (Action == RigAction.Dead) { Die(dt); return; }
            _deadT = 0;
            transform.localScale = Vector3.one * Scale;
            Hips.localRotation = Quaternion.identity;
            float spd = Speed / Mathf.Max(0.5f, Scale);
            bool moving = spd > 0.15f;
            bool running = spd > 3.2f;
            float stride = running ? 2.3f : _stride;
            _phase += spd / stride * Mathf.PI * 2 * dt;
            _actT += dt * ActionRate;
            _strike = Mathf.Max(0, _strike - dt * 3.2f);
            _hurt = Mathf.Max(0, _hurt - dt * 4f);

            float s = Mathf.Sin(_phase), c = Mathf.Cos(_phase);
            float legAmp = moving ? (running ? 44f : 28f) : 0f;
            float bob = moving ? Mathf.Abs(Mathf.Sin(_phase)) * (running ? 0.07f : 0.035f) : Mathf.Sin(Time.time * 1.6f) * 0.006f;
            Hips.localPosition = new Vector3(0, 0.95f + bob - (running ? 0.04f : 0), 0);
            LegL.localRotation = Quaternion.Euler(s * legAmp, 0, 0);
            LegR.localRotation = Quaternion.Euler(-s * legAmp, 0, 0);
            KneeL.localRotation = Quaternion.Euler(moving ? Mathf.Max(0, -c) * (running ? 75f : 40f) : 0, 0, 0);
            KneeR.localRotation = Quaternion.Euler(moving ? Mathf.Max(0, c) * (running ? 75f : 40f) : 0, 0, 0);
            Torso.localRotation = Quaternion.Euler((running ? 12f : moving ? 4f : 0) - _hurt * 12f, moving ? s * 5f : 0, 0);
            Head.localRotation = Quaternion.Euler(moving ? -4 : Mathf.Sin(Time.time * 0.4f) * 3, moving ? 0 : Mathf.Sin(Time.time * 0.23f) * 12, 0);

            // arms default: swing opposite to legs
            float armAmp = moving ? (running ? 50f : 26f) : 4f;
            Quaternion la = Quaternion.Euler(-s * armAmp, 0, -6f), ra = Quaternion.Euler(s * armAmp, 0, 6f);
            Quaternion le = Quaternion.Euler(moving ? -(running ? 70f : 20f) : -8f, 0, 0), re = le;
            float wrist = 0;   // bends the right hand: tips a held weapon down along the swing onto what it hits
            if (!moving || Action == RigAction.Melee || Action == RigAction.Ranged || Action == RigAction.Cast)
            {
                float t = _actT * Mathf.PI * 2;
                float swing = Mathf.Pow(Mathf.Max(0, Mathf.Sin(t)), 3);  // sharp downstroke
                switch (Action)
                {
                    case RigAction.Mine:
                        ra = Quaternion.Euler(-150 + swing * MineSwing, 0, 10); re = Quaternion.Euler(-30 + swing * 25, 0, 0); wrist = -20 + swing * MineWrist;
                        la = Quaternion.Euler(-120 + swing * 100, 0, -10); le = Quaternion.Euler(-40, 0, 0);
                        Torso.localRotation = Quaternion.Euler(10 + swing * 18, 0, 0); break;
                    case RigAction.Chop:
                        // one-handed: the axe hand winds up high and out, then cuts down and across; the free arm hangs loose for balance
                        ra = Quaternion.Euler(-160 + swing * ChopSwing, 0, 40 - swing * 50); re = Quaternion.Euler(-40 + swing * 30, 0, 0); wrist = -20 + swing * ChopWrist;
                        la = Quaternion.Euler(-12 + swing * 8, 0, -14); le = Quaternion.Euler(-25, 0, 0);
                        Torso.localRotation = Quaternion.Euler(4 + swing * 10, 15 - swing * 30, 0); break;
                    case RigAction.Fish:
                        ra = Quaternion.Euler(-55 + Mathf.Sin(t * 0.3f) * 6, 0, 8); re = Quaternion.Euler(-30, 0, 0);
                        la = Quaternion.Euler(-45, 0, -8); le = Quaternion.Euler(-50, 0, 0); break;
                    case RigAction.Smith:
                        ra = Quaternion.Euler(-75 + swing * SmithSwing, 0, 6); re = Quaternion.Euler(-55 + swing * 30, 0, 0); wrist = -10 + swing * SmithWrist;
                        la = Quaternion.Euler(-40, 0, -8); le = Quaternion.Euler(-60, 0, 0);
                        Torso.localRotation = Quaternion.Euler(14, 0, 0); break;
                    case RigAction.Cook:
                    case RigAction.Craft:
                    case RigAction.Fletch:
                        float w = Mathf.Sin(t * 2) * 10;
                        ra = Quaternion.Euler(-45 + w, 0, 14); re = Quaternion.Euler(-60, 0, 0);
                        la = Quaternion.Euler(-45 - w, 0, -14); le = Quaternion.Euler(-60, 0, 0);
                        Torso.localRotation = Quaternion.Euler(12, 0, 0); Head.localRotation = Quaternion.Euler(18, 0, 0); break;
                    case RigAction.Melee:
                        if (_spear) { SpearThrust(_strike, out ra, out re, out la, out le, out wrist); break; }
                        MeleeArm(_strike, _short, out var armX, out var elbowX, out wrist);
                        ra = Quaternion.Euler(armX, 0, 15); re = Quaternion.Euler(elbowX, 0, 0);
                        la = Quaternion.Euler(-30, 0, -12); le = Quaternion.Euler(-60, 0, 0);
                        // lean into the blow as it lands, so short weapons reach too
                        float lunge = Mathf.Exp(-Mathf.Pow((_strike - 0.2f) / 0.15f, 2));
                        Torso.localRotation = Quaternion.Euler(6 + Mathf.Sin(_strike * Mathf.PI) * 10 + lunge * (_short ? MeleeLeanShort : MeleeLean), -Mathf.Sin(_strike * Mathf.PI) * 25, 0); break;
                    case RigAction.Ranged:
                        la = Quaternion.Euler(-90, 0, -5); le = Quaternion.Euler(0, 0, 0);
                        ra = Quaternion.Euler(-90, 0, 25 + (1 - _strike) * 20); re = Quaternion.Euler(-100 + _strike * 60, 0, 0);
                        Torso.localRotation = Quaternion.Euler(0, -35, 0); break;
                    case RigAction.Cast:
                        float k = Mathf.Sin(_strike * Mathf.PI);
                        ra = Quaternion.Euler(-60 - k * 30, 0, 10); re = Quaternion.Euler(-20, 0, 0);
                        la = Quaternion.Euler(-60 - k * 30, 0, -10); le = Quaternion.Euler(-20, 0, 0); break;
                    case RigAction.Farm:
                        // down on one knee at the edge of the patch, leaning in, digging the trowel point-first into the soil
                        // in short stabs; the other hand rests on the raised knee
                        Hips.localPosition = new Vector3(0, FarmHips, 0);
                        LegL.localRotation = Quaternion.Euler(-80, 0, -6); KneeL.localRotation = Quaternion.Euler(82, 0, 0);
                        LegR.localRotation = Quaternion.Euler(-4, 0, 4); KneeR.localRotation = Quaternion.Euler(88, 0, 0);
                        Torso.localRotation = Quaternion.Euler(FarmLean + swing * 6, -10, 0); Head.localRotation = Quaternion.Euler(22, 5, 0);
                        ra = Quaternion.Euler(FarmArm + swing * FarmDig, 0, 10); re = Quaternion.Euler(-35 + swing * 15, 0, 0); wrist = FarmWrist + swing * 25;
                        la = Quaternion.Euler(-55, 0, -14); le = Quaternion.Euler(-45, 0, 0); break;
                    case RigAction.Wave:
                        ra = Quaternion.Euler(-160, 0, 30 + Mathf.Sin(Time.time * 8) * 20); re = Quaternion.Euler(-30, 0, 0); break;
                    case RigAction.Sit:
                        Hips.localPosition = new Vector3(0, 0.5f, 0);
                        LegL.localRotation = Quaternion.Euler(-85, 0, 0); LegR.localRotation = Quaternion.Euler(-85, 0, 0);
                        KneeL.localRotation = Quaternion.Euler(85, 0, 0); KneeR.localRotation = Quaternion.Euler(85, 0, 0); break;
                }
            }
            ShoulderL.localRotation = la; ShoulderR.localRotation = ra;
            ElbowL.localRotation = le; ElbowR.localRotation = re;
            HandR.localRotation = Quaternion.Euler(wrist, 0, 0);
        }

        // how far each work swing comes down, and how much the wrist snaps the tool onto the target at the bottom
        public static float FarmHips = 0.58f, FarmLean = 32, FarmArm = -75, FarmDig = 25, FarmWrist = 100;
        public static float MineSwing = 110, MineWrist = 55, ChopSwing = 95, ChopWrist = 60, SmithSwing = 50, SmithWrist = 40;
        public static float MeleeHitArm = -72, MeleeHitWrist = 68, MeleeLean = 14, MeleeLeanShort = 28, MeleeHitArmShort = -95, MeleeHitWristShort = 88;
        bool _spear;   // a spear stabs instead of swinging (SpearThrust)
        public static float SpearHitArm = -88, SpearLean = 18, SpearDip = 8;
        bool _short;   // a short blade (the dagger): thrust it straight out along the arm, leaning in, so it still lands

        /// <summary>A melee strike as _strike runs from 1 (just struck) to 0: the arm winds up overhead with the
        /// weapon cocked back, comes down hard to the front with the wrist snapping the blade onto the target, then
        /// eases back to guard.</summary>
        static void MeleeArm(float s, bool shortBlade, out float arm, out float elbow, out float wrist)
        {
            float hitArm = shortBlade ? MeleeHitArmShort : MeleeHitArm, hitWrist = shortBlade ? MeleeHitWristShort : MeleeHitWrist;
            if (s > 0.55f)
            {
                float u = (1 - s) / 0.45f; u = u * u * (3 - 2 * u);
                arm = Mathf.Lerp(-40, -155, u); elbow = Mathf.Lerp(-35, -60, u); wrist = Mathf.Lerp(10, -30, u);
            }
            else if (s > 0.2f)
            {
                float u = (0.55f - s) / 0.35f; u *= u;
                arm = Mathf.Lerp(-155, hitArm, u); elbow = Mathf.Lerp(-60, -5, u); wrist = Mathf.Lerp(-30, hitWrist, u);
            }
            else
            {
                float u = (0.2f - s) / 0.2f;
                arm = Mathf.Lerp(hitArm, -40, u); elbow = Mathf.Lerp(-5, -35, u); wrist = Mathf.Lerp(hitWrist, 10, u);
            }
        }

        /// <summary>A spear thrust as _strike runs from 1 (just struck) to 0: drawn back to the hip, driven straight
        /// out at chest height with a lean, then back to guard. The wrist keeps the point on the target the whole way
        /// (the spear's pitch is torso lean + shoulder + elbow + wrist, so the wrist takes up the rest), and the
        /// other hand comes forward under the shaft.</summary>
        void SpearThrust(float s, out Quaternion ra, out Quaternion re, out Quaternion la, out Quaternion le, out float wrist)
        {
            float a, e, lean, yaw;
            if (s > 0.55f)
            {
                float u = (1 - s) / 0.45f; u = u * u * (3 - 2 * u);
                a = Mathf.Lerp(-30, -12, u); e = Mathf.Lerp(-70, -110, u); lean = Mathf.Lerp(6, 0, u); yaw = Mathf.Lerp(0, -18, u);
            }
            else if (s > 0.2f)
            {
                float u = (0.55f - s) / 0.35f; u *= u;
                a = Mathf.Lerp(-12, SpearHitArm, u); e = Mathf.Lerp(-110, 0, u); lean = Mathf.Lerp(0, SpearLean, u); yaw = Mathf.Lerp(-18, 6, u);
            }
            else
            {
                float u = (0.2f - s) / 0.2f; u = u * u * (3 - 2 * u);
                a = Mathf.Lerp(SpearHitArm, -30, u); e = Mathf.Lerp(0, -70, u); lean = Mathf.Lerp(SpearLean, 6, u); yaw = Mathf.Lerp(6, 0, u);
            }
            wrist = SpearDip - (lean + a + e);
            ra = Quaternion.Euler(a, 0, 8); re = Quaternion.Euler(e, 0, 0);
            la = Quaternion.Euler(Mathf.Lerp(-35, -60, Mathf.InverseLerp(-12, SpearHitArm, a)), 0, -14); le = Quaternion.Euler(-45, 0, 0);
            Torso.localRotation = Quaternion.Euler(lean, yaw, 0);
        }

        void Die(float dt)
        {
            _deadT += dt;
            float t = Mathf.Clamp01(_deadT / 0.7f);
            Hips.localRotation = Quaternion.Euler(-85 * t * t, 0, 0);
            Hips.localPosition = new Vector3(0, Mathf.Lerp(0.95f, 0.28f, t), -0.3f * t);
            KneeL.localRotation = Quaternion.Euler(30 * t, 0, 0);
            ShoulderL.localRotation = Quaternion.Euler(-160 * t, 0, -30 * t);
            ShoulderR.localRotation = Quaternion.Euler(-160 * t, 0, 30 * t);
        }

        public void Recolor(Color shirt, Color pants, Color skin)
        {
            _shirt = shirt; _pants = pants;
            SetArmour(shirt, false); SetLegs(pants);
        }
    }
}
