using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.Characters
{
    /// <summary>Four-legged animals and birds with gait, attack and death animation.</summary>
    public partial class CreatureRig : MonoBehaviour
    {
        public float Speed;
        public bool Dead;
        public float Scale = 1f;
        Transform _body, _head, _fl, _fr, _bl, _br, _tail;
        bool _bird;
        float _phase, _strike, _deadT;

        public void Strike() => _strike = 1f;

        static bool Any(string id, params string[] words) { foreach (var w in words) if (id.Contains(w)) return true; return false; }

        /// <summary>Which animal a four-legged beast or a bird is drawn as, from its id.</summary>
        public static string SpeciesOf(MonsterDef m)
        {
            var id = m.Id;
            if (m.Model == "bird") return Any(id, "strider", "heron", "crane", "stork") ? "heron" : Any(id, "chicken", "hen", "rooster") ? "chicken" : "crow";
            if (m.Model != "quadruped") return "";
            if (Any(id, "wolf", "jackal", "hound", "dog", "fox")) return "wolf";
            if (Any(id, "boar", "pig", "hog")) return "boar";
            if (Any(id, "bear")) return "bear";
            if (Any(id, "cow", "bull", "ox")) return "cow";
            if (Any(id, "sheep", "ram", "lamb")) return "sheep";
            if (Any(id, "goat")) return "goat";
            if (Any(id, "rat", "mouse")) return "rat";
            if (Any(id, "toad", "frog")) return "toad";
            return "wolf";
        }

        /// <summary>What a people-shaped foe looks like under its clothes (null: an ordinary person in the monster's colours).</summary>
        public static string LookOf(MonsterDef m)
        {
            if (m.Model != "humanoid") return null;
            var id = m.Id;
            if (Any(id, "goblin", "mudtooth", "krugg", "mudking")) return "goblin";
            if (Any(id, "skeleton", "hollow_", "sentinel", "pale_foreman", "bell_warden")) return "skeleton";
            if (Any(id, "ghoul", "ghast", "abbot", "bastion_tyrant", "drowned")) return "ghoul";
            if (Any(id, "wight", "shade", "wraith")) return "wraith";
            if (Any(id, "snowmaw", "hoarwarden")) return "yeti";
            if (Any(id, "troll", "ogre", "brute")) return "troll";
            if (Any(id, "giant", "warden", "tyrant")) return "giant";
            if (Any(id, "mirefolk", "lurker")) return "fishfolk";
            if (Any(id, "straw")) return "scarecrow";
            return null;
        }

        public static MonoBehaviour BuildMonster(Transform parent, MonsterDef m, string tint = null)
        {
            var col = MeshKit.Hex(string.IsNullOrEmpty(tint) ? m.Color : tint);   // a city dresses its guards in its own colours
            if (m.Model == "quadruped" || m.Model == "bird")
                return (MonoBehaviour)BuildBeast(parent, m, col) ?? Build(parent, m.Model == "bird", col, m.Scale, m.Id);
            if (Shapes.Contains(m.Model)) return BuildShape(parent, m, col);
            // humanoid monsters reuse the character rig with their own palette
            var look = new Appearance { BodyType = m.Id == "mossback_ogre" ? 2 : 0, HairStyle = m.Id == "bandit" ? 1 : 0, HairColor = 0, Height = 1 };
            Color skin = col, shirt = col * 0.8f, pants = col * 0.6f;
            if (m.Id == "bandit") { skin = Palette.Skin[2]; shirt = MeshKit.Hex("#3a2f28"); pants = MeshKit.Hex("#2a2420"); }
            if (m.Id == "skeleton") { skin = MeshKit.Hex("#e8e2d0"); shirt = MeshKit.Hex("#d8d2c0"); pants = MeshKit.Hex("#c8c2b0"); }
            if (m.Id == "goblin") { shirt = MeshKit.Hex("#5a4a2a"); pants = MeshKit.Hex("#4a3a22"); }
            if (m.Id == "deepdelver") { shirt = MeshKit.Hex("#2a3a40"); pants = MeshKit.Hex("#20282c"); }
            bool mummy = m.Model == "mummy";     // wrapped head to foot in old cloth; the great ones keep their gold
            if (mummy) { skin = col; shirt = col * 0.92f; pants = col * 0.84f; look.HairStyle = 0; }
            bool wizard = m.Model == "wizard";   // a robed spellcaster: a person in the monster's colours, with a pointed hat and a staff
            bool outlaw = m.Model == "outlaw";   // a person in the monster's colours, armed for how it fights
            if (wizard || outlaw) { skin = Palette.Skin[(m.Id.Length + m.Name.Length) % 4]; shirt = col; pants = col * 0.6f; look.HairStyle = 1 + m.Id.Length % 5; look.HairColor = m.Id.Length % 6; }
            if (outlaw && m.Scale >= 1.15f) look.BodyType = 2;
            string foe = LookOf(m);   // a skeleton, troll, giant, yeti, fish-folk, ghoul, wraith, scarecrow or goblin
            switch (foe)
            {
                case "troll": case "yeti": look.BodyType = 2; break;
                case "giant": look.BodyType = 2; skin = Palette.Skin[m.Id.Length % 4]; shirt = col; pants = col * 0.6f; look.HairStyle = 4 + m.Id.Length % 2 * 2; look.HairColor = new[] { 1, 2, 3, 6, 7 }[m.Id.Length % 5]; break;
                case "fishfolk": pants = MeshKit.Hex("#4a3424"); break;
                case "ghoul": shirt = MeshKit.Hex("#4a4640"); pants = MeshKit.Hex("#3a3632"); break;
                case "scarecrow": skin = MeshKit.Hex("#b89a6a"); shirt = col; pants = MeshKit.Hex("#4a5a7a"); break;
                case "wraith": shirt = col; pants = col * 0.8f; break;
                case "goblin": shirt = MeshKit.Hex("#5a4a2a"); pants = MeshKit.Hex("#4a3a22"); break;
            }
            bool guard = m.Model == "guard";     // a city guard: mail, a tabard in the monster's colour, helm, spear and shield
            if (guard) { skin = Palette.Skin[1]; shirt = MeshKit.Hex("#8a8d91"); pants = MeshKit.Hex("#3c3a40"); look.HairStyle = 1; look.HairColor = 2; }
            var rig = CharacterRig.Build(parent, look, m.Name, skin, shirt, pants, m.Scale);
            if (guard)
            {
                rig.SetArmour(MeshKit.Hex("#8a8d91"), false); rig.SetApron(col); rig.SetLegs(MeshKit.Hex("#5a5e66"));
                rig.SetHelm("helm", MeshKit.Hex("#b4b8be")); rig.SetWeapon("spear", MeshKit.Hex("#b4b8be")); rig.SetShield(col);
            }
            if (mummy)
            {
                rig.SetApron(col * 0.78f); rig.SetLegs(col * 0.88f);
                if (m.Scale >= 1.5f) { rig.SetHelm("circlet", MeshKit.Hex("#f0c050")); rig.SetCape(MeshKit.Hex(m.Magic > 0 ? "#b03a1e" : "#3a4a3a")); }
            }
            if (wizard) { rig.SetRobe(col); rig.SetHelm("wizardhat", col * 0.85f); rig.SetWeapon("staff", MeshKit.Hex(m.Hitpoints >= 60 ? "#ff2a14" : m.Hitpoints >= 30 ? "#b080ff" : "#9ad0ff")); }
            if (outlaw)
            {
                if (m.AttackStyle == CombatStyle.Ranged) rig.SetWeapon("bow", MeshKit.Hex("#6b4a2f"));
                else rig.SetWeapon(m.Hitpoints >= 65 ? "battleaxe" : m.Hitpoints >= 30 ? "sword" : "dagger", MeshKit.Hex(m.Hitpoints >= 60 ? "#3fa37a" : "#8a8d91"));
                var gear = OutlawHead(m.Id);   // a hat or a mask takes the place of the cowl
                if (gear == "wide_hat") { }
                else if (m.Scale >= 1.1f || gear == "helm_horns") rig.SetHelm("helm", MeshKit.Hex(m.Hitpoints >= 60 ? "#5a7a6a" : "#8a8d91"));
                else if (gear == null) rig.SetHelm("cowl", col * 0.7f);
            }
            switch (m.Id)
            {
                case "goblin": rig.SetWeapon("dagger", MeshKit.Hex("#8a6a3a")); break;
                case "bandit": rig.SetWeapon("sword", MeshKit.Hex("#8a8d91")); rig.SetHelm("cowl", MeshKit.Hex("#2a2420")); break;
                case "skeleton": rig.SetWeapon("sword", MeshKit.Hex("#7a8a8a")); rig.SetShield(MeshKit.Hex("#5a5a4a")); break;
                case "mossback_ogre": rig.SetWeapon("hammer", MeshKit.Hex("#6b4a2f")); break;
                case "deepdelver": rig.SetWeapon("battleaxe", MeshKit.Hex("#4db6ac")); rig.SetHelm("helm", MeshKit.Hex("#37474f")); break;
            }
            if (outlaw) DressOutlaw(rig, m, col);
            if (foe != null) ArmFoe(rig, m, foe, col);
            rig.SetFoe(mummy ? "mummy" : foe, foe == "skeleton" ? col : skin, Palette.Hair[look.HairColor % Palette.Hair.Length], foe == "skeleton" && Armoured(m));
            return rig;
        }

        /// <summary>A skeleton knight, king or sentinel: plate over the bones and a helm.</summary>
        static bool Armoured(MonsterDef m) => m.Hitpoints >= 100 || m.Id.Contains("knight") || m.Id.Contains("sentinel") || m.Id.Contains("king");

        static string Weapon(MonsterDef m, string light, string mid, string heavy) =>
            m.AttackStyle == CombatStyle.Magic ? "staff" : m.AttackStyle == CombatStyle.Ranged ? "bow" : m.Hitpoints >= 60 ? heavy : m.Hitpoints >= 25 ? mid : light;

        /// <summary>Outlaws by trade: raiders in horned helms, smugglers and highwaymen in wide hats, footpads and brigands masked.</summary>
        static string OutlawHead(string id) =>
            Any(id, "raider", "icebrand", "marauder", "berserker", "thane", "warchief") ? "helm_horns"
            : Any(id, "smuggler", "wrecker", "highwayman", "captain", "bosun") ? "wide_hat"
            : Any(id, "footpad", "brigand", "poacher", "jumper", "dunestalker", "deserter") ? "mask" : null;

        static void DressOutlaw(CharacterRig rig, MonsterDef m, Color col)
        {
            var gear = OutlawHead(m.Id);
            if (gear != null) rig.AddHeadPiece(gear, gear == "helm_horns" ? col : Shade(col, gear == "mask" ? 0.6f : 0.55f));
        }

        static void ArmFoe(CharacterRig rig, MonsterDef m, string foe, Color col)
        {
            var id = m.Id;
            var iron = MeshKit.Hex("#7a8a8a"); var wood = MeshKit.Hex("#6b4a2f");
            switch (foe)
            {
                case "goblin":
                    if (Any(id, "shaman")) rig.SetWeapon("staff", MeshKit.Hex("#7ad04a"));
                    else if (Any(id, "brute", "krugg", "mudking")) { rig.SetWeapon("hammer", wood); rig.SetHelm("helm", MeshKit.Hex("#6a5a44")); }
                    else if (Any(id, "warrior", "scrapper", "tunneler")) { rig.SetWeapon(Any(id, "tunneler") ? "pickaxe" : "sword", iron); if (Any(id, "warrior")) rig.SetShield(MeshKit.Hex("#5a4a2a")); }
                    else if (!Any(id, "goblin")) rig.SetWeapon("dagger", iron);
                    break;
                case "skeleton":
                    if (m.Id != "skeleton") rig.SetWeapon(Weapon(m, "sword", "sword", "battleaxe"), m.AttackStyle == CombatStyle.Melee ? iron : wood);
                    if (Armoured(m))
                    {
                        rig.SetArmour(Shade(col, 0.9f), true);
                        rig.SetHelm(id.Contains("king") ? "circlet" : "helm", id.Contains("king") ? MeshKit.Hex("#d9b44a") : Shade(col, 0.95f));
                        if (m.AttackStyle == CombatStyle.Melee && !id.Contains("king")) rig.SetShield(Shade(col, 0.7f));
                    }
                    break;
                case "troll": if (m.Id != "mossback_ogre") rig.SetWeapon(m.AttackStyle == CombatStyle.Magic ? "staff" : "hammer", wood); break;
                case "giant": rig.SetWeapon(m.Hitpoints >= 100 ? "battleaxe" : "hammer", m.Hitpoints >= 100 ? iron : wood); break;
                case "fishfolk": rig.SetWeapon(Any(id, "spear") ? "spear" : Any(id, "elder", "shaman") ? "staff" : "dagger", Any(id, "elder") ? MeshKit.Hex("#5ad0b0") : MeshKit.Hex("#8a9a8a")); break;
                case "ghoul": if (Any(id, "abbot", "tyrant")) { rig.SetRobe(Shade(col, 0.7f)); if (Any(id, "tyrant")) rig.SetWeapon("battleaxe", MeshKit.Hex("#3a6a7a")); } break;
                case "wraith": rig.SetWeapon(m.AttackStyle == CombatStyle.Magic ? "staff" : "sword", MeshKit.Hex(m.AttackStyle == CombatStyle.Magic ? "#9ad0ff" : "#6a7a8a")); break;
                case "scarecrow": rig.SetWeapon("spear", wood); break;
            }
        }

        public static CreatureRig Build(Transform parent, bool bird, Color col, float scale, string kind)
        {
            var go = new GameObject(kind);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<CreatureRig>();
            r._bird = bird; r.Scale = scale;
            go.transform.localScale = Vector3.one * scale;
            var dark = col * 0.6f;
            if (bird)
            {
                r._body = J(go.transform, "body", new Vector3(0, 0.55f, 0));
                MeshKit.Part("torso", r._body, MeshKit.Ball(col), Vector3.zero, new Vector3(0.6f, 0.55f, 0.75f));
                r._head = J(r._body, "head", new Vector3(0, 0.35f, 0.3f));
                MeshKit.Part("skull", r._head, MeshKit.Ball(col), Vector3.zero, Vector3.one * 0.32f);
                MeshKit.Part("beak", r._head, MeshKit.Box(MeshKit.Hex("#e8b030")), new Vector3(0, -0.02f, 0.18f), new Vector3(0.08f, 0.06f, 0.14f));
                MeshKit.Part("comb", r._head, MeshKit.Box(MeshKit.Hex("#d03030")), new Vector3(0, 0.17f, 0.02f), new Vector3(0.04f, 0.1f, 0.16f));
                r._fl = J(r._body, "legL", new Vector3(-0.12f, -0.2f, 0)); r._fr = J(r._body, "legR", new Vector3(0.12f, -0.2f, 0));
                var leg = MeshKit.Box(MeshKit.Hex("#e8b030"));
                MeshKit.Part("l", r._fl, leg, new Vector3(0, -0.17f, 0), new Vector3(0.05f, 0.34f, 0.05f));
                MeshKit.Part("l", r._fr, leg, new Vector3(0, -0.17f, 0), new Vector3(0.05f, 0.34f, 0.05f));
                r._tail = J(r._body, "tail", new Vector3(0, 0.15f, -0.35f));
                MeshKit.Part("t", r._tail, MeshKit.Box(col * 0.9f), Vector3.zero, new Vector3(0.1f, 0.3f, 0.15f), Quaternion.Euler(-30, 0, 0));
            }
            else
            {
                bool wolf = kind.Contains("wolf") || kind.Contains("jackal");
                float h = wolf ? 0.75f : 1.0f;
                r._body = J(go.transform, "body", new Vector3(0, h, 0));
                MeshKit.Part("torso", r._body, MeshKit.Ball(col), Vector3.zero, wolf ? new Vector3(0.55f, 0.55f, 1.3f) : new Vector3(0.9f, 0.85f, 1.7f));
                // only cattle are spotted and horned; goats keep the horns, boars have tusks, everything else has ears
                bool cattle = kind.Contains("cow"), horned = cattle || kind.Contains("goat"), boar = kind.Contains("boar");
                if (cattle) for (int i = 0; i < 3; i++) MeshKit.Part("spot", r._body, MeshKit.Ball(MeshKit.Hex("#2a2420")), new Vector3((i - 1) * 0.3f, 0.3f, i * 0.4f - 0.4f), new Vector3(0.35f, 0.3f, 0.4f));
                r._head = J(r._body, "head", new Vector3(0, wolf ? 0.25f : 0.2f, wolf ? 0.75f : 0.95f));
                MeshKit.Part("skull", r._head, MeshKit.Ball(col), Vector3.zero, wolf ? new Vector3(0.32f, 0.32f, 0.42f) : new Vector3(0.42f, 0.42f, 0.5f));
                MeshKit.Part("snout", r._head, MeshKit.Box(cattle ? MeshKit.Hex("#e0b0a0") : col * 0.8f), new Vector3(0, -0.05f, wolf ? 0.28f : 0.25f), wolf ? new Vector3(0.14f, 0.13f, 0.26f) : new Vector3(0.3f, 0.22f, 0.15f));
                if (wolf) { MeshKit.Part("earL", r._head, MeshKit.Box(dark), new Vector3(-0.1f, 0.2f, 0), new Vector3(0.06f, 0.14f, 0.06f)); MeshKit.Part("earR", r._head, MeshKit.Box(dark), new Vector3(0.1f, 0.2f, 0), new Vector3(0.06f, 0.14f, 0.06f)); }
                else if (!horned)
                {
                    MeshKit.Part("earL", r._head, MeshKit.Ball(dark), new Vector3(-0.17f, 0.19f, -0.04f), new Vector3(0.16f, 0.17f, 0.07f)); MeshKit.Part("earR", r._head, MeshKit.Ball(dark), new Vector3(0.17f, 0.19f, -0.04f), new Vector3(0.16f, 0.17f, 0.07f));
                    if (boar) foreach (var x in new[] { -0.14f, 0.14f }) MeshKit.Part("tusk", r._head, MeshKit.Box(MeshKit.Hex("#f0e8d0")), new Vector3(x, -0.06f, 0.34f), new Vector3(0.05f, 0.18f, 0.05f), Quaternion.Euler(-24, 0, 0));
                }
                else { MeshKit.Part("hornL", r._head, MeshKit.Box(MeshKit.Hex("#e8e0c0")), new Vector3(-0.2f, 0.2f, 0), new Vector3(0.18f, 0.05f, 0.05f)); MeshKit.Part("hornR", r._head, MeshKit.Box(MeshKit.Hex("#e8e0c0")), new Vector3(0.2f, 0.2f, 0), new Vector3(0.18f, 0.05f, 0.05f)); }
                var eye = MeshKit.Box(MeshKit.Hex("#111111"));
                MeshKit.Part("eL", r._head, eye, new Vector3(-0.1f, 0.06f, 0.18f), Vector3.one * 0.04f);
                MeshKit.Part("eR", r._head, eye, new Vector3(0.1f, 0.06f, 0.18f), Vector3.one * 0.04f);
                float lx = wolf ? 0.16f : 0.28f, lz = wolf ? 0.45f : 0.6f;
                var legMesh = MeshKit.Capsule(col * 0.85f);
                r._fl = Leg(r._body, "fl", new Vector3(-lx, -0.1f, lz), legMesh, h);
                r._fr = Leg(r._body, "fr", new Vector3(lx, -0.1f, lz), legMesh, h);
                r._bl = Leg(r._body, "bl", new Vector3(-lx, -0.1f, -lz), legMesh, h);
                r._br = Leg(r._body, "br", new Vector3(lx, -0.1f, -lz), legMesh, h);
                r._tail = J(r._body, "tail", new Vector3(0, 0.15f, wolf ? -0.65f : -0.85f));
                MeshKit.Part("t", r._tail, MeshKit.Capsule(col * 0.8f), new Vector3(0, -0.15f, -0.1f), new Vector3(0.08f, 0.25f, 0.08f), Quaternion.Euler(40, 0, 0));
            }
            return r;
        }

        static Transform J(Transform p, string n, Vector3 pos) { var t = new GameObject(n).transform; t.SetParent(p, false); t.localPosition = pos; return t; }
        static Transform Leg(Transform body, string n, Vector3 pos, Mesh mesh, float h)
        {
            var t = J(body, n, pos);
            MeshKit.Part("leg", t, mesh, new Vector3(0, -(h - 0.1f) / 2, 0), new Vector3(0.14f, (h - 0.1f) / 2, 0.14f));
            return t;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (Dead)
            {
                _deadT += dt;
                float t = Mathf.Clamp01(_deadT / 0.6f);
                transform.localRotation = Quaternion.Euler(0, transform.localEulerAngles.y, 90 * t);
                return;
            }
            if (_deadT > 0) { _deadT = 0; transform.localRotation = Quaternion.Euler(0, transform.localEulerAngles.y, 0); }
            _strike = Mathf.Max(0, _strike - dt * 3f);
            _phase += Speed / Mathf.Max(0.3f, Scale) * (_bird ? 9f : 4.5f) * dt;
            float s = Mathf.Sin(_phase), amp = Speed > 0.1f ? 30f : 0f;
            if (_fl) _fl.localRotation = Quaternion.Euler(s * amp, 0, 0);
            if (_fr) _fr.localRotation = Quaternion.Euler(-s * amp, 0, 0);
            if (_bl) _bl.localRotation = Quaternion.Euler(-s * amp, 0, 0);
            if (_br) _br.localRotation = Quaternion.Euler(s * amp, 0, 0);
            float peck = Mathf.Sin(_strike * Mathf.PI);
            if (_head) _head.localRotation = Quaternion.Euler((_bird ? 50f : 25f) * peck + (Speed < 0.1f ? Mathf.Sin(Time.time * 0.8f) * 6 : 0), 0, 0);
            if (_shape != null) MoveShape(dt);
            else if (_body) _body.localPosition = new Vector3(0, _body.localPosition.y, peck * 0.2f);
            if (_tail) _tail.localRotation = Quaternion.Euler(0, Mathf.Sin(Time.time * 3) * 15, 0);
        }
    }
}
