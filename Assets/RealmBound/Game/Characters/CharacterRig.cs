using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.Characters
{
    public enum RigAction { Idle, Mine, Chop, Fish, Smith, Cook, Craft, Fletch, Melee, Ranged, Cast, Dead, Wave, Sit }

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
        GameObject _neck, _face, _nose, _fistL, _fistR, _earL, _earR;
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

        void Assemble(Appearance look)
        {
            float wide = look.BodyType == 2 ? 1.18f : look.BodyType == 1 ? 0.9f : 1f;
            Hips = Joint("hips", transform, new Vector3(0, 0.95f, 0));
            MeshKit.Part("pelvis", Hips, MeshKit.Box(_pants), new Vector3(0, -0.02f, 0), new Vector3(0.36f * wide, 0.18f, 0.22f));
            Torso = Joint("torso", Hips, new Vector3(0, 0.08f, 0));
            _torsoGo = MeshKit.Part("chest", Torso, MeshKit.Box(_shirt), new Vector3(0, 0.27f, 0), new Vector3(0.42f * wide, 0.5f, 0.24f));
            if (look.BodyType == 1) MeshKit.Part("bust", Torso, MeshKit.Ball(_shirt), new Vector3(0, 0.36f, 0.08f), new Vector3(0.34f, 0.16f, 0.14f));
            MeshKit.Part("belt", Torso, MeshKit.Box(MeshKit.Hex("#3a2a1a")), new Vector3(0, 0.03f, 0), new Vector3(0.43f * wide, 0.06f, 0.25f));
            _neck = MeshKit.Part("neck", Torso, MeshKit.Tube(_skin), new Vector3(0, 0.56f, 0), new Vector3(0.1f, 0.08f, 0.1f));
            Head = Joint("head", Torso, new Vector3(0, 0.6f, 0));
            _face = MeshKit.Part("face", Head, MeshKit.Ball(_skin), new Vector3(0, 0.14f, 0), new Vector3(0.25f, 0.28f, 0.25f));
            _nose = MeshKit.Part("nose", Head, MeshKit.Box(_skin * 0.92f), new Vector3(0, 0.12f, 0.125f), new Vector3(0.04f, 0.06f, 0.05f));
            var eye = MeshKit.Box(MeshKit.Hex("#1a1a1a"));
            MeshKit.Part("eyeL", Head, eye, new Vector3(-0.055f, 0.17f, 0.115f), new Vector3(0.035f, 0.035f, 0.02f));
            MeshKit.Part("eyeR", Head, eye, new Vector3(0.055f, 0.17f, 0.115f), new Vector3(0.035f, 0.035f, 0.02f));
            BuildHair(look);

            ShoulderL = Joint("shoulderL", Torso, new Vector3(-0.26f * wide, 0.47f, 0));
            ShoulderR = Joint("shoulderR", Torso, new Vector3(0.26f * wide, 0.47f, 0));
            _upperL = MeshKit.Part("upperL", ShoulderL, MeshKit.Capsule(_shirt), new Vector3(0, -0.14f, 0), new Vector3(0.11f, 0.17f, 0.11f));
            _upperR = MeshKit.Part("upperR", ShoulderR, MeshKit.Capsule(_shirt), new Vector3(0, -0.14f, 0), new Vector3(0.11f, 0.17f, 0.11f));
            ElbowL = Joint("elbowL", ShoulderL, new Vector3(0, -0.29f, 0));
            ElbowR = Joint("elbowR", ShoulderR, new Vector3(0, -0.29f, 0));
            _lowerL = MeshKit.Part("lowerL", ElbowL, MeshKit.Capsule(_skin), new Vector3(0, -0.13f, 0), new Vector3(0.095f, 0.15f, 0.095f));
            _lowerR = MeshKit.Part("lowerR", ElbowR, MeshKit.Capsule(_skin), new Vector3(0, -0.13f, 0), new Vector3(0.095f, 0.15f, 0.095f));
            HandL = Joint("handL", ElbowL, new Vector3(0, -0.28f, 0));
            HandR = Joint("handR", ElbowR, new Vector3(0, -0.28f, 0));
            _fistL = MeshKit.Part("fistL", HandL, MeshKit.Ball(_skin), Vector3.zero, Vector3.one * 0.1f);
            _fistR = MeshKit.Part("fistR", HandR, MeshKit.Ball(_skin), Vector3.zero, Vector3.one * 0.1f);

            LegL = Joint("legL", Hips, new Vector3(-0.1f * wide, -0.06f, 0));
            LegR = Joint("legR", Hips, new Vector3(0.1f * wide, -0.06f, 0));
            _thighL = MeshKit.Part("thighL", LegL, MeshKit.Capsule(_pants), new Vector3(0, -0.21f, 0), new Vector3(0.15f, 0.25f, 0.15f));
            _thighR = MeshKit.Part("thighR", LegR, MeshKit.Capsule(_pants), new Vector3(0, -0.21f, 0), new Vector3(0.15f, 0.25f, 0.15f));
            KneeL = Joint("kneeL", LegL, new Vector3(0, -0.43f, 0));
            KneeR = Joint("kneeR", LegR, new Vector3(0, -0.43f, 0));
            _shinL = MeshKit.Part("shinL", KneeL, MeshKit.Capsule(_pants * 0.9f), new Vector3(0, -0.2f, 0), new Vector3(0.12f, 0.24f, 0.12f));
            _shinR = MeshKit.Part("shinR", KneeR, MeshKit.Capsule(_pants * 0.9f), new Vector3(0, -0.2f, 0), new Vector3(0.12f, 0.24f, 0.12f));
            var boot = MeshKit.Box(MeshKit.Hex("#3a2818"));
            MeshKit.Part("footL", KneeL, boot, new Vector3(0, -0.44f, 0.05f), new Vector3(0.13f, 0.08f, 0.26f));
            MeshKit.Part("footR", KneeR, boot, new Vector3(0, -0.44f, 0.05f), new Vector3(0.13f, 0.08f, 0.26f));
        }

        void BuildHair(Appearance look)
        {
            var hc = Palette.Hair[Mathf.Abs(look.HairColor) % Palette.Hair.Length];
            var m = MeshKit.Ball(hc);
            switch (Mathf.Abs(look.HairStyle) % 7)
            {
                case 0: break; // bald
                case 1: _hair = MeshKit.Part("hair", Head, m, new Vector3(0, 0.22f, -0.01f), new Vector3(0.27f, 0.17f, 0.27f)); break;
                case 2: _hair = MeshKit.Part("hair", Head, m, new Vector3(0, 0.2f, -0.03f), new Vector3(0.28f, 0.22f, 0.29f)); MeshKit.Part("tail", Head, MeshKit.Capsule(hc), new Vector3(0, 0.08f, -0.16f), new Vector3(0.08f, 0.16f, 0.08f)); break;
                case 3: _hair = MeshKit.Part("hair", Head, m, new Vector3(0, 0.17f, -0.03f), new Vector3(0.29f, 0.3f, 0.29f)); MeshKit.Part("long", Head, MeshKit.Box(hc), new Vector3(0, 0.0f, -0.1f), new Vector3(0.27f, 0.3f, 0.08f)); break;
                case 4: _hair = MeshKit.Part("hair", Head, MeshKit.Box(hc), new Vector3(0, 0.28f, 0), new Vector3(0.24f, 0.1f, 0.26f)); break; // flat top
                case 5: _hair = MeshKit.Part("hair", Head, m, new Vector3(0, 0.22f, -0.01f), new Vector3(0.27f, 0.17f, 0.27f)); MeshKit.Part("beard", Head, MeshKit.Box(hc), new Vector3(0, 0.02f, 0.09f), new Vector3(0.2f, 0.14f, 0.1f)); break;
                default: _hair = MeshKit.Part("hair", Head, m, new Vector3(0, 0.25f, 0), new Vector3(0.22f, 0.14f, 0.24f)); MeshKit.Part("mohawk", Head, MeshKit.Box(hc), new Vector3(0, 0.33f, -0.02f), new Vector3(0.05f, 0.12f, 0.26f)); break;
            }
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
            if (h != null && !goblin) SetHelm(h.Model, MeshKit.Hex(h.Color));
            var body = gear.Def(db, EquipSlot.Body);
            SetArmour(body != null ? MeshKit.Hex(body.Color) : _shirt, body != null && body.Model == "platebody");
            var legs = gear.Def(db, EquipSlot.Legs);
            SetLegs(legs != null ? MeshKit.Hex(legs.Color) : _pants);
            var cape = gear.Def(db, EquipSlot.Cape);
            if (cape != null) SetCape(MeshKit.Hex(cape.Color));
        }

        public void SetArmour(Color c, bool plate)
        {
            var mf = _torsoGo.GetComponent<MeshFilter>();
            mf.sharedMesh = MeshKit.Box(c);
            _upperL.GetComponent<MeshFilter>().sharedMesh = MeshKit.Capsule(c);
            _upperR.GetComponent<MeshFilter>().sharedMesh = MeshKit.Capsule(c);
            foreach (Transform t in Torso) if (t.name == "pauldron") Destroy(t.gameObject);
            if (plate)
            {
                MeshKit.Part("pauldron", Torso, MeshKit.Ball(c * 1.1f), new Vector3(-0.27f, 0.48f, 0), new Vector3(0.2f, 0.14f, 0.22f));
                MeshKit.Part("pauldron", Torso, MeshKit.Ball(c * 1.1f), new Vector3(0.27f, 0.48f, 0), new Vector3(0.2f, 0.14f, 0.22f));
            }
        }

        /// <summary>A goblin glamour: green skin, long pointed ears, no hair and a head shorter.</summary>
        public void SetGoblin(bool on, Color c)
        {
            if (on == _goblin) return;
            _goblin = on;
            var skin = on ? c : _skin;
            _neck.GetComponent<MeshFilter>().sharedMesh = MeshKit.Tube(skin);
            _face.GetComponent<MeshFilter>().sharedMesh = MeshKit.Ball(skin);
            _nose.GetComponent<MeshFilter>().sharedMesh = MeshKit.Box(skin * 0.92f);
            _nose.transform.localScale = on ? new Vector3(0.06f, 0.08f, 0.11f) : new Vector3(0.04f, 0.06f, 0.05f);
            _lowerL.GetComponent<MeshFilter>().sharedMesh = MeshKit.Capsule(skin);
            _lowerR.GetComponent<MeshFilter>().sharedMesh = MeshKit.Capsule(skin);
            _fistL.GetComponent<MeshFilter>().sharedMesh = MeshKit.Ball(skin);
            _fistR.GetComponent<MeshFilter>().sharedMesh = MeshKit.Ball(skin);
            if (_earL) Destroy(_earL); if (_earR) Destroy(_earR);
            _earL = _earR = null;
            if (on)
            {
                _earL = MeshKit.Part("earL", Head, MeshKit.Box(skin), new Vector3(-0.16f, 0.17f, -0.01f), new Vector3(0.16f, 0.05f, 0.05f), Quaternion.Euler(0, 15, -28));
                _earR = MeshKit.Part("earR", Head, MeshKit.Box(skin), new Vector3(0.16f, 0.17f, -0.01f), new Vector3(0.16f, 0.05f, 0.05f), Quaternion.Euler(0, -15, 28));
            }
            if (_hair) _hair.SetActive(!on);
            transform.localScale = Vector3.one * Scale * (on ? 0.8f : 1f);
        }

        public void SetLegs(Color c)
        {
            _thighL.GetComponent<MeshFilter>().sharedMesh = MeshKit.Capsule(c);
            _thighR.GetComponent<MeshFilter>().sharedMesh = MeshKit.Capsule(c);
            _shinL.GetComponent<MeshFilter>().sharedMesh = MeshKit.Capsule(c * 0.92f);
            _shinR.GetComponent<MeshFilter>().sharedMesh = MeshKit.Capsule(c * 0.92f);
        }

        public void SetHelm(string model, Color c)
        {
            if (_helm) Destroy(_helm);
            var b = new MeshBuilder();
            switch (model)
            {
                case "wizardhat": b.Cone(new Vector3(0, 0.22f, 0), 0.2f, 0.45f, 10, c); b.Cylinder(new Vector3(0, 0.2f, 0), 0.28f, 0.28f, 0.03f, 12, c); break;
                case "cap": b.Sphere(new Vector3(0, 0.25f, 0), new Vector3(0.28f, 0.14f, 0.28f), 4, 10, c); b.Box(new Vector3(0.12f, 0.36f, -0.05f), new Vector3(0.03f, 0.22f, 0.03f), MeshKit.Hex("#f2f2f2")); break;
                case "circlet": for (int i = 0; i < 10; i++) { float a = i * Mathf.PI / 5; b.Box(new Vector3(Mathf.Cos(a) * 0.135f, 0.22f, Mathf.Sin(a) * 0.135f), new Vector3(0.05f, 0.04f, 0.05f), c); } break;
                case "cowl": b.Sphere(new Vector3(0, 0.16f, -0.02f), new Vector3(0.3f, 0.32f, 0.3f), 5, 10, c); break;
                default: b.Sphere(new Vector3(0, 0.18f, 0), new Vector3(0.3f, 0.3f, 0.3f), 5, 10, c); b.Box(new Vector3(0, 0.13f, 0.13f), new Vector3(0.04f, 0.14f, 0.04f), c * 0.8f); break;
            }
            _helm = MeshKit.Part("helm", Head, b.Build("helm"), Vector3.zero, Vector3.one);
            if (_hair) _hair.SetActive(model == "circlet");
        }

        public void SetShield(Color c)
        {
            if (_shield) Destroy(_shield);
            var b = new MeshBuilder();
            b.Box(Vector3.zero, new Vector3(0.06f, 0.5f, 0.4f), c);
            b.Box(new Vector3(-0.035f, 0, 0), new Vector3(0.02f, 0.1f, 0.1f), MeshKit.Hex("#d9b44a"));
            _shield = MeshKit.Part("shield", ElbowL, b.Build("shield"), new Vector3(-0.08f, -0.14f, 0), Vector3.one);
        }

        public void SetCape(Color c)
        {
            if (_cape) Destroy(_cape);
            _cape = MeshKit.Part("cape", Torso, MeshKit.Box(c), new Vector3(0, 0.12f, -0.14f), new Vector3(0.44f, 0.78f, 0.03f), Quaternion.Euler(8, 0, 0));
        }

        public void SetWeapon(string model, Color c)
        {
            if (_weapon) Destroy(_weapon);
            _weapon = BuildWeapon(model, c, HandR);
        }

        public static GameObject BuildWeapon(string model, Color c, Transform hand)
        {
            var b = new MeshBuilder();
            var wood = MeshKit.Hex("#6b4a2f"); var grip = MeshKit.Hex("#3a2a1a"); var gold = MeshKit.Hex("#d9b44a");
            switch (model)
            {
                case "dagger": b.Box(new Vector3(0, -0.05f, 0), new Vector3(0.04f, 0.12f, 0.04f), grip); b.Box(new Vector3(0, 0.02f, 0), new Vector3(0.12f, 0.03f, 0.04f), gold); b.Box(new Vector3(0, 0.16f, 0), new Vector3(0.05f, 0.26f, 0.015f), c); break;
                case "sword": b.Box(new Vector3(0, -0.07f, 0), new Vector3(0.04f, 0.16f, 0.04f), grip); b.Box(new Vector3(0, 0.03f, 0), new Vector3(0.2f, 0.04f, 0.05f), gold); b.Box(new Vector3(0, 0.42f, 0), new Vector3(0.07f, 0.74f, 0.02f), c); break;
                case "battleaxe": b.Box(new Vector3(0, 0.25f, 0), new Vector3(0.05f, 0.95f, 0.05f), wood); b.Box(new Vector3(0.12f, 0.6f, 0), new Vector3(0.24f, 0.3f, 0.03f), c); b.Box(new Vector3(-0.08f, 0.6f, 0), new Vector3(0.12f, 0.2f, 0.03f), c); break;
                case "pickaxe": b.Box(new Vector3(0, 0.25f, 0), new Vector3(0.05f, 0.8f, 0.05f), wood); b.Box(new Vector3(0, 0.62f, 0), new Vector3(0.55f, 0.06f, 0.05f), c); break;
                case "axe": b.Box(new Vector3(0, 0.22f, 0), new Vector3(0.05f, 0.72f, 0.05f), wood); b.Box(new Vector3(0.1f, 0.5f, 0), new Vector3(0.18f, 0.22f, 0.03f), c); break;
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
            var go = MeshKit.Part("weapon", hand, b.Build("weapon:" + model), Vector3.zero, Vector3.one, Quaternion.Euler(90, 0, 0));
            return go;
        }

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
            if (!moving || Action == RigAction.Melee || Action == RigAction.Ranged || Action == RigAction.Cast)
            {
                float t = _actT * Mathf.PI * 2;
                float swing = Mathf.Pow(Mathf.Max(0, Mathf.Sin(t)), 3);  // sharp downstroke
                switch (Action)
                {
                    case RigAction.Mine:
                        ra = Quaternion.Euler(-150 + swing * 130, 0, 10); re = Quaternion.Euler(-30 + swing * 25, 0, 0);
                        la = Quaternion.Euler(-120 + swing * 100, 0, -10); le = Quaternion.Euler(-40, 0, 0);
                        Torso.localRotation = Quaternion.Euler(10 + swing * 18, 0, 0); break;
                    case RigAction.Chop:
                        ra = Quaternion.Euler(-80, 0, 60 - swing * 110); re = Quaternion.Euler(-20, 0, 0);
                        la = Quaternion.Euler(-70, 0, 40 - swing * 80); le = Quaternion.Euler(-30, 0, 0);
                        Torso.localRotation = Quaternion.Euler(6, 25 - swing * 45, 0); break;
                    case RigAction.Fish:
                        ra = Quaternion.Euler(-55 + Mathf.Sin(t * 0.3f) * 6, 0, 8); re = Quaternion.Euler(-30, 0, 0);
                        la = Quaternion.Euler(-45, 0, -8); le = Quaternion.Euler(-50, 0, 0); break;
                    case RigAction.Smith:
                        ra = Quaternion.Euler(-70 + swing * 55, 0, 6); re = Quaternion.Euler(-50 + swing * 35, 0, 0);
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
                        ra = Quaternion.Euler(-40 - (1 - _strike) * 0 - Mathf.Sin(_strike * Mathf.PI) * 100 + _strike * 60, 0, 15); re = Quaternion.Euler(-35, 0, 0);
                        la = Quaternion.Euler(-30, 0, -12); le = Quaternion.Euler(-60, 0, 0);
                        Torso.localRotation = Quaternion.Euler(6 + Mathf.Sin(_strike * Mathf.PI) * 10, -Mathf.Sin(_strike * Mathf.PI) * 25, 0); break;
                    case RigAction.Ranged:
                        la = Quaternion.Euler(-90, 0, -5); le = Quaternion.Euler(0, 0, 0);
                        ra = Quaternion.Euler(-90, 0, 25 + (1 - _strike) * 20); re = Quaternion.Euler(-100 + _strike * 60, 0, 0);
                        Torso.localRotation = Quaternion.Euler(0, -35, 0); break;
                    case RigAction.Cast:
                        float k = Mathf.Sin(_strike * Mathf.PI);
                        ra = Quaternion.Euler(-60 - k * 30, 0, 10); re = Quaternion.Euler(-20, 0, 0);
                        la = Quaternion.Euler(-60 - k * 30, 0, -10); le = Quaternion.Euler(-20, 0, 0); break;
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
