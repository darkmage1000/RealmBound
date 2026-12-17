using System.Collections.Generic;
using System.Globalization;
using RealmBound.Core.Content;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.Characters
{
    /// <summary>
    /// Creatures modelled in Blender (Tools/Blender/creatures.py, Resources/Models/Creatures). Beasts and birds take
    /// their joints from rigs.txt, written by the same script; the stranger shapes keep the joints CreatureShapes.cs
    /// gives them and swap each joint's simple pieces for one modelled part. Every part's "body" zone takes the
    /// monster's colour. If a model is missing the procedural creature is built as before.
    /// </summary>
    public partial class CreatureRig
    {
        static Mesh Model(string name, Color body) => ModelLib.Get("Creatures/" + name, ("body", body));
        static bool HasModel(string name) => ModelLib.Has("Creatures/" + name);

        /// <summary>One modelled part on a joint; side -1 mirrors it for the left.</summary>
        static GameObject P(string name, Transform at, Color body, float side = 1f, Vector3? scale = null, Material mat = null)
        {
            var s = scale ?? Vector3.one;
            return MeshKit.Part(name, at, Model(name, body), Vector3.zero, new Vector3(s.x * side, s.y, s.z), null, mat);
        }

        // ---------------- beasts and birds
        class BeastRig { public float H; public Vector3 Head, FL, BL, Tail; public bool HasBL, HasTail, Bird; }
        static Dictionary<string, BeastRig> _beasts;

        static BeastRig RigFor(string species)
        {
            if (_beasts == null)
            {
                _beasts = new Dictionary<string, BeastRig>();
                var ta = ModelLib.Enabled ? Resources.Load<TextAsset>("Models/Creatures/rigs") : null;
                if (ta != null)
                    foreach (var raw in ta.text.Split('\n'))
                    {
                        var line = raw.Trim();
                        if (line.Length == 0 || line[0] == '#') continue;
                        var w = line.Split(' ');
                        var r = new BeastRig();
                        float F(int i) => float.Parse(w[i], CultureInfo.InvariantCulture);
                        Vector3 V(int i) => new Vector3(F(i), F(i + 1), F(i + 2));
                        for (int i = 1; i < w.Length; i++)
                            switch (w[i])
                            {
                                case "h": r.H = F(i + 1); i += 1; break;
                                case "head": r.Head = V(i + 1); i += 3; break;
                                case "fl": r.FL = V(i + 1); i += 3; break;
                                case "bl": r.BL = V(i + 1); r.HasBL = true; i += 3; break;
                                case "tail": r.Tail = V(i + 1); r.HasTail = true; i += 3; break;
                                case "bird": r.Bird = true; break;
                            }
                        _beasts[w[0]] = r;
                    }
            }
            return _beasts.TryGetValue(species, out var b) ? b : null;
        }

        /// <summary>A modelled beast or bird, or null when there is no model for it.</summary>
        static CreatureRig BuildBeast(Transform parent, MonsterDef m, Color col)
        {
            string sp = SpeciesOf(m);
            var spec = RigFor(sp);
            if (spec == null || !HasModel(sp + "_body")) return null;
            var go = new GameObject(m.Id);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<CreatureRig>();
            r._bird = spec.Bird; r.Scale = m.Scale;
            go.transform.localScale = Vector3.one * m.Scale;
            r._body = J(go.transform, "body", new Vector3(0, spec.H, 0));
            P(sp + "_body", r._body, col);
            r._head = J(r._body, "head", spec.Head);
            P(sp + "_head", r._head, col);
            var mirror = new Vector3(-1, 1, 1);
            r._fr = J(r._body, "fr", spec.FL); P(sp + "_leg_f", r._fr, col);
            r._fl = J(r._body, "fl", Vector3.Scale(spec.FL, mirror)); P(sp + "_leg_f", r._fl, col, -1);
            if (spec.HasBL)
            {
                r._br = J(r._body, "br", spec.BL); P(sp + "_leg_b", r._br, col);
                r._bl = J(r._body, "bl", Vector3.Scale(spec.BL, mirror)); P(sp + "_leg_b", r._bl, col, -1);
            }
            if (spec.HasTail && HasModel(sp + "_tail")) { r._tail = J(r._body, "tail", spec.Tail); P(sp + "_tail", r._tail, col); }
            return r;
        }

        // ---------------- the stranger shapes, joint for joint as in CreatureShapes.cs
        static bool ShapeModelled(string shape) => HasModel((shape == "crab" ? "crab" : shape) + "_body");

        void CrawlLegM(Transform body, float side, int pair, float z, float fan, string mesh, Color col)
        {
            var hip = Jt(body, "leg", new Vector3(side * 0.22f, 0, z), new Vector3(0, fan, 0));
            P(mesh, hip, col, side);
            _crawl.Add((hip, hip.localRotation, side, pair));
        }

        void ScorpionM(Transform root, Color col, Color dark, bool tail)
        {
            const float h = 0.42f;
            string k = tail ? "scorpion" : "crab";
            _body = J(root, "body", new Vector3(0, h, 0));
            P(k + "_body", _body, col);
            _head = J(_body, "head", new Vector3(0, 0.04f, tail ? 0.45f : 0.32f));
            P(k + "_head", _head, col);
            foreach (var s in new[] { -1f, 1f })
            {
                var arm = Jt(_body, "claw arm", new Vector3(s * 0.26f, 0, tail ? 0.42f : 0.25f), new Vector3(0, s * 34f, 0));
                P("scorpion_arm", arm, col, s);
                var claw = Jt(arm, "claw", new Vector3(0, 0.05f, 0.42f), new Vector3(0, -s * 44f, 0));
                P(k + "_claw", claw, col, s);
                _arms.Add((arm, s));
                for (int i = 0; i < 4; i++) CrawlLegM(_body, s, i, 0.24f - i * 0.18f, -s * (16 - i * 14), "crawl_leg", dark);
            }
            if (!tail) return;
            Transform at = Jt(_body, "tail", new Vector3(0, 0.08f, -0.46f), new Vector3(-24, 180, 0));
            for (int i = 0; i < 6; i++)
            {
                _chain.Add(at);
                float thick = 0.2f - i * 0.018f;
                P("scorpion_tail", at, i % 2 == 0 ? col : Shade(col, 0.85f), 1, Vector3.one * (thick / 0.2f));
                at = Jt(at, "tail" + i, new Vector3(0, 0, 0.25f), new Vector3(-34, 0, 0));
            }
            P("scorpion_sting", at, col);
        }

        void SpiderM(Transform root, Color col, Color dark)
        {
            const float h = 0.6f;
            _body = J(root, "body", new Vector3(0, h, 0));
            P("spider_body", _body, col);
            _head = J(_body, "head", new Vector3(0, 0.02f, 0.48f));
            P("spider_head", _head, col);
            foreach (var s in new[] { -1f, 1f })
                for (int i = 0; i < 4; i++) CrawlLegM(_body, s, i, 0.34f - i * 0.12f, -s * (48 - i * 32), "spider_leg", i % 2 == 0 ? dark : col);
        }

        void BeetleM(Transform root, Color col, Color dark)
        {
            const float h = 0.42f;
            _body = J(root, "body", new Vector3(0, h, 0));
            P("beetle_body", _body, col);
            _head = J(_body, "head", new Vector3(0, 0, 0.56f));
            P("beetle_head", _head, col);
            foreach (var s in new[] { -1f, 1f })
                for (int i = 0; i < 3; i++) CrawlLegM(_body, s, i, 0.28f - i * 0.28f, -s * (26 - i * 26), "crawl_leg", dark);
        }

        void SerpentM(Transform root, Color col)
        {
            _body = J(root, "body", new Vector3(0, 0.16f, 0));
            var neck = Jt(_body, "neck", new Vector3(0, 0, 0.2f), new Vector3(-62, 0, 0));
            for (int i = 0; i < 4; i++)
            {
                _chain.Add(neck);
                P("serpent_seg", neck, col, 1, new Vector3(0.28f, 0.24f, 1f));
                neck = Jt(neck, "neck" + i, new Vector3(0, 0, 0.26f), new Vector3(i == 0 ? -8 : 20, 0, 0));
            }
            _head = neck;
            P("serpent_head", _head, col);
            var at = Jt(_body, "tail", new Vector3(0, 0, 0.2f), new Vector3(0, 200, 0));
            for (int i = 0; i < 8; i++)
            {
                _chain.Add(at);
                float th = 0.3f - i * 0.028f;
                P("serpent_seg", at, col, 1, new Vector3(th, th * 0.85f, 1f));
                at = Jt(at, "tail" + i, new Vector3(0, 0, 0.27f), new Vector3(0, i < 4 ? 44 : -40, 0));
            }
        }

        void WyrmM(Transform root, Color col)
        {
            const float h = 0.72f;
            _body = J(root, "body", new Vector3(0, h, 0));
            P("wyrm_body", _body, col);
            var neck = Jt(_body, "neck", new Vector3(0, 0.12f, 0.6f), new Vector3(-38, 0, 0));
            for (int i = 0; i < 3; i++)
            {
                float s = 0.38f - i * 0.04f;
                P("wyrm_neck", neck, col, 1, new Vector3(s, s, 1f));
                neck = Jt(neck, "neck" + i, new Vector3(0, 0, 0.24f), new Vector3(13, 0, 0));
            }
            _head = J(neck, "head", Vector3.zero);
            P("wyrm_head", _head, col);
            foreach (var s in new[] { -1f, 1f })
            {
                var wing = Jt(_body, "wing", new Vector3(s * 0.2f, 0.17f, 0.3f), new Vector3(0, s * 14, s * 34));
                P("wyrm_wing", wing, col, s);
                _wings.Add((wing, s));
            }
            _fl = J(_body, "fl", new Vector3(-0.27f, -0.06f, 0.42f)); P("wyrm_leg", _fl, col, -1);
            _fr = J(_body, "fr", new Vector3(0.27f, -0.06f, 0.42f)); P("wyrm_leg", _fr, col);
            _bl = J(_body, "bl", new Vector3(-0.27f, -0.06f, -0.42f)); P("wyrm_leg", _bl, col, -1);
            _br = J(_body, "br", new Vector3(0.27f, -0.06f, -0.42f)); P("wyrm_leg", _br, col);
            var at = Jt(_body, "tail", new Vector3(0, 0.02f, -0.62f), new Vector3(14, 180, 0));
            for (int i = 0; i < 5; i++)
            {
                _chain.Add(at);
                float th = 0.4f - i * 0.065f;
                P("wyrm_tail", at, col, 1, new Vector3(th, th, 1f));
                at = Jt(at, "tail" + i, new Vector3(0, 0, 0.3f), new Vector3(i == 0 ? -6 : -4, 0, 0));
            }
            P("wyrm_barb", at, col);
        }

        void GolemM(Transform root, Color col)
        {
            const float h = 1.05f;
            _body = J(root, "body", new Vector3(0, h, 0));
            P("golem_body", _body, col);
            MeshKit.Part("core", _body, MeshKit.Ball(Hx("#ffe090")), new Vector3(0, 0.22f, 0.27f), new Vector3(0.22f, 0.22f, 0.1f), null, MeshKit.Glow(Hx("#ffb040") * 0.8f));
            _head = J(_body, "head", new Vector3(0, 0.66f, 0.06f));
            P("golem_head", _head, col);
            foreach (var s in new[] { -1f, 1f })
            {
                var arm = J(_body, "arm", new Vector3(s * 0.6f, 0.36f, 0));
                P("golem_arm", arm, col, s);
                _arms.Add((arm, s));
                var leg = J(_body, "leg", new Vector3(s * 0.22f, -0.28f, 0));
                P("golem_leg", leg, col, s);
                if (s < 0) _fl = leg; else _fr = leg;
            }
        }

        void SpiritM(Transform root, Color col, Color light)
        {
            _body = J(root, "body", new Vector3(0, 1.05f, 0));
            var glow = MeshKit.Glow(Shade(col, 0.45f));
            P("spirit_body", _body, col, 1, null, glow);
            _head = J(_body, "head", new Vector3(0, 0.66f, 0.02f));
            P("spirit_head", _head, col, 1, null, glow);
            foreach (var s in new[] { -1f, 1f })
            {
                var arm = Jt(_body, "arm", new Vector3(s * 0.32f, 0.4f, 0), new Vector3(-34, 0, s * 24));
                P("spirit_arm", arm, col, s, null, glow);
                _arms.Add((arm, s));
            }
            for (int i = 0; i < 4; i++)
            {
                var o = Jt(_body, "orbit", new Vector3(0, 0.1f, 0), new Vector3(0, i * 90, 0));
                MeshKit.Part("shard", o, MeshKit.Box(light), new Vector3(0, (i % 2) * 0.3f, 0.66f), new Vector3(0.08f, 0.24f, 0.08f), Quaternion.Euler(20, 45, 14));
                _orbit.Add(o);
            }
        }

        void FlyerM(Transform root, Color col)
        {
            _body = J(root, "body", new Vector3(0, 1.25f, 0));
            P("flyer_body", _body, col);
            _head = J(_body, "head", new Vector3(0, 0.18f, 0.52f));
            P("flyer_head", _head, col);
            foreach (var s in new[] { -1f, 1f })
            {
                var wing = J(_body, "wing", new Vector3(s * 0.16f, 0.1f, 0.06f));
                P("flyer_wing", wing, col, s);
                _wings.Add((wing, s));
            }
            _tail = J(_body, "tail", new Vector3(0, 0, -0.46f));
            P("flyer_tail", _tail, col);
        }
    }
}
