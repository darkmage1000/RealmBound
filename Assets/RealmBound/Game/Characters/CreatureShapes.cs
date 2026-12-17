using System.Collections.Generic;
using RealmBound.Core.Content;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.Characters
{
    /// <summary>
    /// Creatures that are neither four-legged beasts nor people: scorpions, spiders, crabs, beetles, snakes, wyrms, golems,
    /// floating spirits and things that fly. Each is a handful of simple parts on joints, moved by <see cref="CreatureRig"/>.
    /// </summary>
    public partial class CreatureRig
    {
        /// <summary>The monster models built here (anything else is a beast, a bird or a person).</summary>
        public static readonly HashSet<string> Shapes = new HashSet<string> { "scorpion", "spider", "crab", "beetle", "serpent", "wyrm", "golem", "spirit", "flyer" };

        readonly List<(Transform t, Quaternion rest, float side, int pair)> _crawl = new List<(Transform, Quaternion, float, int)>();   // jointed legs, walked in pairs
        readonly List<Transform> _chain = new List<Transform>();                                                                        // a tail or a snake's body, swaying joint by joint
        readonly List<(Transform t, float side)> _wings = new List<(Transform, float)>();
        readonly List<(Transform t, float side)> _arms = new List<(Transform, float)>();
        readonly List<Transform> _orbit = new List<Transform>();
        Quaternion[] _chainRest;
        string _shape;
        float _bodyY;

        static Color Hx(string s) => MeshKit.Hex(s);

        static CreatureRig BuildShape(Transform parent, MonsterDef m, Color col)
        {
            var go = new GameObject(m.Id);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<CreatureRig>();
            r.Scale = m.Scale; r._shape = m.Model;
            go.transform.localScale = Vector3.one * m.Scale;
            var root = go.transform;
            Color dark = Shade(col, 0.62f), light = Color.Lerp(col, Color.white, 0.3f);
            if (ShapeModelled(m.Model))
                switch (m.Model)
                {
                    case "scorpion": r.ScorpionM(root, col, dark, true); break;
                    case "crab": r.ScorpionM(root, col, dark, false); break;
                    case "spider": r.SpiderM(root, col, dark); break;
                    case "beetle": r.BeetleM(root, col, dark); break;
                    case "serpent": r.SerpentM(root, col); break;
                    case "wyrm": r.WyrmM(root, col); break;
                    case "golem": r.GolemM(root, col); break;
                    case "spirit": r.SpiritM(root, col, light); break;
                    case "flyer": r.FlyerM(root, col); break;
                }
            else switch (m.Model)
            {
                case "scorpion": r.Scorpion(root, col, dark, light, true); break;
                case "crab": r.Scorpion(root, col, dark, light, false); break;
                case "spider": r.Spider(root, col, dark); break;
                case "beetle": r.Beetle(root, col, dark, light); break;
                case "serpent": r.Serpent(root, col, dark, light); break;
                case "wyrm": r.Wyrm(root, col, dark, light); break;
                case "golem": r.Golem(root, col, dark, light); break;
                case "spirit": r.Spirit(root, col, light); break;
                case "flyer": r.Flyer(root, col, dark); break;
            }
            if (r._body) r._bodyY = r._body.localPosition.y;
            r._chainRest = new Quaternion[r._chain.Count];
            for (int i = 0; i < r._chain.Count; i++) r._chainRest[i] = r._chain[i].localRotation;
            return r;
        }

        static Color Shade(Color c, float f) => new Color(c.r * f, c.g * f, c.b * f, 1);

        static Transform Jt(Transform p, string n, Vector3 pos, Vector3 euler) { var t = J(p, n, pos); t.localRotation = Quaternion.Euler(euler); return t; }

        /// <summary>A jointed leg: out and up to the knee, then down to the ground.</summary>
        void CrawlLeg(Transform body, float side, int pair, float z, float fan, float reach, float bodyH, float thick, Color col)
        {
            var hip = Jt(body, "leg", new Vector3(side * 0.22f, 0, z), new Vector3(0, fan, 0));
            var mesh = MeshKit.Tube(col, 0.7f);
            float up = reach * 0.35f;
            Segment(hip, mesh, Vector3.zero, new Vector3(side * reach * 0.5f, up, 0), thick);
            Segment(hip, mesh, new Vector3(side * reach * 0.5f, up, 0), new Vector3(side * reach, -bodyH, 0), thick * 0.8f);
            _crawl.Add((hip, hip.localRotation, side, pair));
        }

        static void Segment(Transform p, Mesh mesh, Vector3 a, Vector3 b, float thick)
        {
            var d = b - a;
            MeshKit.Part("seg", p, mesh, (a + b) / 2, new Vector3(thick, d.magnitude, thick), Quaternion.FromToRotation(Vector3.up, d));
        }

        static void Eyes(Transform head, string col, float gap, Vector3 at, float size)
        {
            var eye = MeshKit.Box(Hx(col));
            MeshKit.Part("eL", head, eye, new Vector3(-gap, at.y, at.z), Vector3.one * size);
            MeshKit.Part("eR", head, eye, new Vector3(gap, at.y, at.z), Vector3.one * size);
        }

        // a low plated body on eight legs, two claws in front; a scorpion has a jointed tail over its back, a crab hasn't
        void Scorpion(Transform root, Color col, Color dark, Color light, bool tail)
        {
            const float h = 0.42f;
            _body = J(root, "body", new Vector3(0, h, 0));
            MeshKit.Part("shell", _body, MeshKit.Ball(col), Vector3.zero, tail ? new Vector3(0.62f, 0.36f, 1.0f) : new Vector3(1.1f, 0.42f, 0.75f));
            if (tail) for (int i = 0; i < 4; i++) MeshKit.Part("plate", _body, MeshKit.Ball(i % 2 == 0 ? dark : col), new Vector3(0, 0.1f, 0.25f - i * 0.2f), new Vector3(0.56f - i * 0.05f, 0.22f, 0.2f));
            _head = J(_body, "head", new Vector3(0, 0.04f, tail ? 0.45f : 0.32f));
            MeshKit.Part("face", _head, MeshKit.Ball(col), Vector3.zero, new Vector3(0.42f, 0.24f, 0.3f));
            Eyes(_head, "#141010", 0.08f, new Vector3(0, 0.12f, 0.1f), 0.06f);
            foreach (var s in new[] { -1f, 1f })
            {
                var arm = Jt(_body, "claw arm", new Vector3(s * 0.26f, 0, tail ? 0.42f : 0.25f), new Vector3(0, s * 34f, 0));
                Segment(arm, MeshKit.Tube(col), Vector3.zero, new Vector3(0, 0.05f, 0.4f), 0.11f);
                var claw = Jt(arm, "claw", new Vector3(0, 0.05f, 0.42f), new Vector3(0, -s * 44f, 0));
                MeshKit.Part("palm", claw, MeshKit.Ball(col), new Vector3(0, 0, 0.12f), new Vector3(0.24f, 0.18f, 0.32f));
                MeshKit.Part("pincer", claw, MeshKit.Box(dark), new Vector3(0.08f, 0, 0.36f), new Vector3(0.06f, 0.08f, 0.28f), Quaternion.Euler(0, -10, 0));
                MeshKit.Part("pincer", claw, MeshKit.Box(dark), new Vector3(-0.08f, 0, 0.36f), new Vector3(0.06f, 0.08f, 0.28f), Quaternion.Euler(0, 10, 0));
                _arms.Add((arm, s));
                for (int i = 0; i < 4; i++) CrawlLeg(_body, s, i, 0.24f - i * 0.18f, -s * (16 - i * 14), 0.62f, h, 0.07f, dark);
            }
            if (!tail) return;
            // each joint bends the next a little further up and over
            Transform at = Jt(_body, "tail", new Vector3(0, 0.08f, -0.46f), new Vector3(-24, 180, 0));
            for (int i = 0; i < 6; i++)
            {
                _chain.Add(at);
                float len = 0.25f, thick = 0.2f - i * 0.018f;
                MeshKit.Part("joint", at, MeshKit.Ball(i % 2 == 0 ? col : dark), new Vector3(0, 0, len * 0.5f), new Vector3(thick, thick, len * 1.2f));
                at = Jt(at, "tail" + i, new Vector3(0, 0, len), new Vector3(-34, 0, 0));
            }
            MeshKit.Part("bulb", at, MeshKit.Ball(dark), new Vector3(0, 0, 0.08f), new Vector3(0.18f, 0.18f, 0.24f));
            MeshKit.Part("sting", at, MeshKit.Tube(Hx("#1a1410"), 0.1f), new Vector3(0, -0.04f, 0.26f), new Vector3(0.07f, 0.2f, 0.07f), Quaternion.Euler(110, 0, 0));
        }

        void Spider(Transform root, Color col, Color dark)
        {
            const float h = 0.6f;
            _body = J(root, "body", new Vector3(0, h, 0));
            MeshKit.Part("thorax", _body, MeshKit.Ball(dark), new Vector3(0, 0, 0.18f), new Vector3(0.5f, 0.36f, 0.55f));
            MeshKit.Part("abdomen", _body, MeshKit.Ball(col), new Vector3(0, 0.16f, -0.48f), new Vector3(0.85f, 0.75f, 1.0f));
            MeshKit.Part("mark", _body, MeshKit.Ball(Color.Lerp(col, Hx("#e04a2a"), 0.6f)), new Vector3(0, 0.46f, -0.48f), new Vector3(0.3f, 0.16f, 0.5f));
            _head = J(_body, "head", new Vector3(0, 0.02f, 0.48f));
            MeshKit.Part("skull", _head, MeshKit.Ball(dark), Vector3.zero, new Vector3(0.32f, 0.28f, 0.3f));
            Eyes(_head, "#e03a2a", 0.07f, new Vector3(0, 0.07f, 0.12f), 0.06f); Eyes(_head, "#e03a2a", 0.13f, new Vector3(0, 0.11f, 0.06f), 0.04f);
            foreach (var s in new[] { -1f, 1f })
            {
                MeshKit.Part("fang", _head, MeshKit.Tube(Hx("#e8e0d0"), 0.2f), new Vector3(s * 0.06f, -0.14f, 0.12f), new Vector3(0.05f, 0.16f, 0.05f), Quaternion.Euler(180, 0, 0));
                for (int i = 0; i < 4; i++) CrawlLeg(_body, s, i, 0.34f - i * 0.12f, -s * (48 - i * 32), 1.05f, h, 0.075f, i % 2 == 0 ? dark : col);
            }
        }

        void Beetle(Transform root, Color col, Color dark, Color light)
        {
            const float h = 0.42f;
            _body = J(root, "body", new Vector3(0, h, 0));
            foreach (var s in new[] { -1f, 1f }) MeshKit.Part("wingcase", _body, MeshKit.Ball(col), new Vector3(s * 0.13f, 0.1f, -0.14f), new Vector3(0.62f, 0.62f, 1.1f), Quaternion.Euler(0, 0, -s * 6));
            MeshKit.Part("seam", _body, MeshKit.Box(dark), new Vector3(0, 0.38f, -0.14f), new Vector3(0.03f, 0.08f, 0.8f));
            MeshKit.Part("collar", _body, MeshKit.Ball(light), new Vector3(0, 0.08f, 0.4f), new Vector3(0.6f, 0.42f, 0.3f));
            _head = J(_body, "head", new Vector3(0, 0, 0.56f));
            MeshKit.Part("skull", _head, MeshKit.Ball(dark), Vector3.zero, new Vector3(0.36f, 0.26f, 0.3f));
            MeshKit.Part("horn", _head, MeshKit.Tube(dark, 0.3f), new Vector3(0, 0.16f, 0.2f), new Vector3(0.08f, 0.36f, 0.08f), Quaternion.Euler(50, 0, 0));
            Eyes(_head, "#f0c050", 0.13f, new Vector3(0, 0.06f, 0.08f), 0.06f);
            foreach (var s in new[] { -1f, 1f })
                for (int i = 0; i < 3; i++) CrawlLeg(_body, s, i, 0.28f - i * 0.28f, -s * (26 - i * 26), 0.62f, h, 0.07f, dark);
        }

        void Serpent(Transform root, Color col, Color dark, Color light)
        {
            _body = J(root, "body", new Vector3(0, 0.16f, 0));
            // the front third rears up; the rest lies in a curve on the ground behind
            var neck = Jt(_body, "neck", new Vector3(0, 0, 0.2f), new Vector3(-62, 0, 0));
            for (int i = 0; i < 4; i++)
            {
                _chain.Add(neck);
                MeshKit.Part("coil", neck, MeshKit.Ball(i % 2 == 0 ? col : dark), new Vector3(0, 0, 0.13f), new Vector3(0.28f, 0.24f, 0.36f));
                MeshKit.Part("belly", neck, MeshKit.Ball(light), new Vector3(0, -0.07f, 0.13f), new Vector3(0.18f, 0.16f, 0.3f));
                neck = Jt(neck, "neck" + i, new Vector3(0, 0, 0.26f), new Vector3(i == 0 ? -8 : 20, 0, 0));
            }
            _head = neck;
            MeshKit.Part("skull", _head, MeshKit.Ball(col), new Vector3(0, 0, 0.14f), new Vector3(0.34f, 0.2f, 0.42f));
            MeshKit.Part("tongue", _head, MeshKit.Box(Hx("#c02a3a")), new Vector3(0, -0.03f, 0.42f), new Vector3(0.03f, 0.01f, 0.2f));
            Eyes(_head, "#f0d040", 0.12f, new Vector3(0, 0.07f, 0.2f), 0.05f);
            var at = Jt(_body, "tail", new Vector3(0, 0, 0.2f), new Vector3(0, 200, 0));
            for (int i = 0; i < 8; i++)
            {
                _chain.Add(at);
                float th = 0.3f - i * 0.028f;
                MeshKit.Part("coil", at, MeshKit.Ball(i % 2 == 0 ? dark : col), new Vector3(0, 0, 0.14f), new Vector3(th, th * 0.85f, 0.38f));
                at = Jt(at, "tail" + i, new Vector3(0, 0, 0.27f), new Vector3(0, i < 4 ? 44 : -40, 0));
            }
        }

        void Wyrm(Transform root, Color col, Color dark, Color light)
        {
            const float h = 0.72f;
            _body = J(root, "body", new Vector3(0, h, 0));
            MeshKit.Part("torso", _body, MeshKit.Ball(col), Vector3.zero, new Vector3(0.72f, 0.64f, 1.5f));
            MeshKit.Part("belly", _body, MeshKit.Ball(light), new Vector3(0, -0.12f, 0.04f), new Vector3(0.56f, 0.5f, 1.3f));
            for (int i = 0; i < 5; i++) MeshKit.Part("spine", _body, MeshKit.Tube(dark, 0.05f), new Vector3(0, 0.38f - Mathf.Abs(i - 2) * 0.03f, 0.5f - i * 0.25f), new Vector3(0.12f, 0.26f, 0.2f), Quaternion.Euler(-24, 0, 0));
            var neck = Jt(_body, "neck", new Vector3(0, 0.12f, 0.6f), new Vector3(-38, 0, 0));
            for (int i = 0; i < 3; i++)
            {
                MeshKit.Part("neck", neck, MeshKit.Ball(i % 2 == 0 ? col : Shade(col, 0.9f)), new Vector3(0, 0, 0.12f), new Vector3(0.38f - i * 0.04f, 0.38f - i * 0.04f, 0.4f));
                neck = Jt(neck, "neck" + i, new Vector3(0, 0, 0.24f), new Vector3(13, 0, 0));
            }
            _head = J(neck, "head", Vector3.zero);
            MeshKit.Part("skull", _head, MeshKit.Ball(col), new Vector3(0, 0, 0.08f), new Vector3(0.38f, 0.32f, 0.44f));
            MeshKit.Part("jaw", _head, MeshKit.Box(Shade(col, 0.85f)), new Vector3(0, -0.02f, 0.36f), new Vector3(0.2f, 0.14f, 0.32f));
            foreach (var s in new[] { -1f, 1f })
            {
                MeshKit.Part("horn", _head, MeshKit.Tube(Hx("#e8dcc0"), 0.1f), new Vector3(s * 0.13f, 0.2f, -0.1f), new Vector3(0.07f, 0.3f, 0.07f), Quaternion.Euler(-50, 0, -s * 14));
                MeshKit.Part("fang", _head, MeshKit.Box(Hx("#f4ecd8")), new Vector3(s * 0.07f, -0.12f, 0.46f), new Vector3(0.03f, 0.1f, 0.03f));
                // a folded leathery wing on each flank
                var wing = Jt(_body, "wing", new Vector3(s * 0.2f, 0.17f, 0.3f), new Vector3(0, s * 14, s * 34));
                MeshKit.Part("shoulder", wing, MeshKit.Ball(col), new Vector3(s * 0.02f, 0, -0.06f), new Vector3(0.26f, 0.2f, 0.42f));
                MeshKit.Part("bone", wing, MeshKit.Tube(dark, 0.6f), new Vector3(s * 0.42f, 0.02f, 0), new Vector3(0.08f, 0.86f, 0.08f), Quaternion.Euler(0, 0, 90));
                for (int i = 0; i < 3; i++) MeshKit.Part("skin", wing, MeshKit.Box(i % 2 == 0 ? light : col), new Vector3(s * (0.2f + i * 0.24f), 0, -0.3f + i * 0.05f), new Vector3(0.25f, 0.03f, 0.64f - i * 0.12f), Quaternion.Euler(0, -s * i * 8, 0));
                _wings.Add((wing, s));
            }
            Eyes(_head, "#ffd040", 0.115f, new Vector3(0, 0.09f, 0.2f), 0.06f);
            var leg = MeshKit.Capsule(dark);
            _fl = Leg(_body, "fl", new Vector3(-0.27f, -0.06f, 0.42f), leg, h); _fr = Leg(_body, "fr", new Vector3(0.27f, -0.06f, 0.42f), leg, h);
            _bl = Leg(_body, "bl", new Vector3(-0.27f, -0.06f, -0.42f), leg, h); _br = Leg(_body, "br", new Vector3(0.27f, -0.06f, -0.42f), leg, h);
            foreach (var l in new[] { _fl, _fr, _bl, _br }) MeshKit.Part("haunch", l, MeshKit.Ball(Shade(col, 0.94f)), new Vector3(0, -0.06f, 0), new Vector3(0.26f, 0.46f, 0.38f));   // joins leg to body
            var at = Jt(_body, "tail", new Vector3(0, 0.02f, -0.62f), new Vector3(14, 180, 0));
            for (int i = 0; i < 5; i++)
            {
                _chain.Add(at);
                float th = 0.4f - i * 0.065f;
                MeshKit.Part("tail", at, MeshKit.Ball(i % 2 == 0 ? col : Shade(col, 0.88f)), new Vector3(0, 0, 0.16f), new Vector3(th, th, 0.46f));
                at = Jt(at, "tail" + i, new Vector3(0, 0, 0.3f), new Vector3(i == 0 ? -6 : -4, 0, 0));
            }
            MeshKit.Part("barb", at, MeshKit.Tube(dark, 0.05f), new Vector3(0, 0, 0.1f), new Vector3(0.14f, 0.3f, 0.14f), Quaternion.Euler(90, 0, 0));
        }

        // stacked slabs with a light inside
        void Golem(Transform root, Color col, Color dark, Color light)
        {
            const float h = 1.05f;
            _body = J(root, "body", new Vector3(0, h, 0));
            MeshKit.Part("hips", _body, MeshKit.Box(dark), new Vector3(0, -0.22f, 0), new Vector3(0.56f, 0.26f, 0.4f));
            MeshKit.Part("chest", _body, MeshKit.Box(col), new Vector3(0, 0.22f, 0), new Vector3(0.95f, 0.66f, 0.56f), Quaternion.Euler(4, 0, 0));
            MeshKit.Part("back", _body, MeshKit.Box(light), new Vector3(0.14f, 0.44f, -0.22f), new Vector3(0.5f, 0.5f, 0.3f), Quaternion.Euler(-18, 12, 8));
            MeshKit.Part("core", _body, MeshKit.Ball(Hx("#ffe090")), new Vector3(0, 0.22f, 0.26f), new Vector3(0.24f, 0.24f, 0.12f), null, MeshKit.Glow(Hx("#ffb040") * 0.8f));
            _head = J(_body, "head", new Vector3(0, 0.66f, 0.06f));
            MeshKit.Part("skull", _head, MeshKit.Box(col), new Vector3(0, 0.06f, 0), new Vector3(0.34f, 0.3f, 0.34f), Quaternion.Euler(0, 8, 0));
            Eyes(_head, "#ffe090", 0.08f, new Vector3(0, 0.08f, 0.18f), 0.06f);
            foreach (var s in new[] { -1f, 1f })
            {
                MeshKit.Part("shoulder", _body, MeshKit.Box(light), new Vector3(s * 0.58f, 0.48f, 0), new Vector3(0.36f, 0.34f, 0.42f), Quaternion.Euler(0, 0, s * 16));
                var arm = J(_body, "arm", new Vector3(s * 0.6f, 0.36f, 0));
                MeshKit.Part("upper", arm, MeshKit.Box(dark), new Vector3(0, -0.26f, 0), new Vector3(0.2f, 0.5f, 0.2f));
                MeshKit.Part("fist", arm, MeshKit.Box(col), new Vector3(0, -0.68f, 0.04f), new Vector3(0.34f, 0.46f, 0.36f), Quaternion.Euler(0, s * 10, 0));
                _arms.Add((arm, s));
                var leg = J(_body, "leg", new Vector3(s * 0.22f, -0.28f, 0));
                MeshKit.Part("shin", leg, MeshKit.Box(col), new Vector3(0, -0.34f, 0), new Vector3(0.28f, 0.62f, 0.3f));
                MeshKit.Part("foot", leg, MeshKit.Box(dark), new Vector3(0, -0.68f, 0.06f), new Vector3(0.36f, 0.18f, 0.46f));
                if (s < 0) _fl = leg; else _fr = leg;
            }
        }

        // a figure from the waist up, trailing off into a twist of light, with shards circling it
        void Spirit(Transform root, Color col, Color light)
        {
            _body = J(root, "body", new Vector3(0, 1.05f, 0));
            var glow = MeshKit.Glow(Shade(col, 0.45f));
            MeshKit.Part("chest", _body, MeshKit.Ball(col), new Vector3(0, 0.24f, 0), new Vector3(0.62f, 0.6f, 0.4f), null, glow);
            for (int i = 0; i < 5; i++)
            {
                float th = 0.46f - i * 0.085f;
                MeshKit.Part("trail", _body, MeshKit.Ball(Color.Lerp(col, light, i / 5f)), new Vector3(Mathf.Sin(i * 1.1f) * 0.08f, -0.06f - i * 0.18f, -i * 0.03f), new Vector3(th, 0.3f, th), null, glow);
            }
            _head = J(_body, "head", new Vector3(0, 0.66f, 0.02f));
            MeshKit.Part("skull", _head, MeshKit.Ball(light), Vector3.zero, new Vector3(0.3f, 0.36f, 0.3f), null, glow);
            MeshKit.Part("flame", _head, MeshKit.Tube(light, 0.05f), new Vector3(0, 0.28f, -0.04f), new Vector3(0.2f, 0.34f, 0.2f), Quaternion.Euler(-14, 0, 0), glow);
            Eyes(_head, "#201830", 0.07f, new Vector3(0, 0.03f, 0.14f), 0.055f);
            foreach (var s in new[] { -1f, 1f })
            {
                var arm = Jt(_body, "arm", new Vector3(s * 0.32f, 0.4f, 0), new Vector3(-34, 0, s * 24));
                MeshKit.Part("arm", arm, MeshKit.Capsule(col), new Vector3(0, -0.28f, 0), new Vector3(0.14f, 0.3f, 0.14f), null, glow);
                MeshKit.Part("hand", arm, MeshKit.Ball(light), new Vector3(0, -0.6f, 0), Vector3.one * 0.16f, null, glow);
                _arms.Add((arm, s));
            }
            for (int i = 0; i < 4; i++)
            {
                var o = Jt(_body, "orbit", new Vector3(0, 0.1f, 0), new Vector3(0, i * 90, 0));
                MeshKit.Part("shard", o, MeshKit.Box(light), new Vector3(0, (i % 2) * 0.3f, 0.66f), new Vector3(0.08f, 0.24f, 0.08f), Quaternion.Euler(20, 45, 14));
                _orbit.Add(o);
            }
        }

        void Flyer(Transform root, Color col, Color dark)
        {
            _body = J(root, "body", new Vector3(0, 1.25f, 0));
            MeshKit.Part("torso", _body, MeshKit.Ball(col), Vector3.zero, new Vector3(0.42f, 0.4f, 0.85f), Quaternion.Euler(-12, 0, 0));
            MeshKit.Part("ruff", _body, MeshKit.Ball(Hx("#e8e0d0")), new Vector3(0, 0.1f, 0.36f), new Vector3(0.3f, 0.26f, 0.2f));
            _head = J(_body, "head", new Vector3(0, 0.18f, 0.52f));
            MeshKit.Part("skull", _head, MeshKit.Ball(Hx("#c88a78")), Vector3.zero, new Vector3(0.2f, 0.2f, 0.24f));
            MeshKit.Part("beak", _head, MeshKit.Tube(Hx("#3a3430"), 0.2f), new Vector3(0, -0.03f, 0.18f), new Vector3(0.08f, 0.2f, 0.08f), Quaternion.Euler(105, 0, 0));
            Eyes(_head, "#141010", 0.08f, new Vector3(0, 0.04f, 0.06f), 0.035f);
            foreach (var s in new[] { -1f, 1f })
            {
                var wing = J(_body, "wing", new Vector3(s * 0.16f, 0.1f, 0.06f));
                MeshKit.Part("inner", wing, MeshKit.Box(col), new Vector3(s * 0.34f, 0, 0), new Vector3(0.68f, 0.05f, 0.5f));
                for (int i = 0; i < 4; i++) MeshKit.Part("feather", wing, MeshKit.Box(dark), new Vector3(s * (0.76f + i * 0.06f), 0, 0.16f - i * 0.14f), new Vector3(0.44f, 0.035f, 0.11f), Quaternion.Euler(0, s * (-8 + i * 12), 0));
                _wings.Add((wing, s));
                MeshKit.Part("talon", _body, MeshKit.Box(Hx("#d8b060")), new Vector3(s * 0.1f, -0.26f, 0.04f), new Vector3(0.05f, 0.22f, 0.05f));
            }
            _tail = J(_body, "tail", new Vector3(0, 0, -0.46f));
            MeshKit.Part("fan", _tail, MeshKit.Box(dark), new Vector3(0, 0, -0.14f), new Vector3(0.34f, 0.04f, 0.34f));
        }

        void MoveShape(float dt)
        {
            float t = Time.time, strike = Mathf.Sin(_strike * Mathf.PI), walk = Speed > 0.1f ? 1f : 0f;
            for (int i = 0; i < _crawl.Count; i++)
            {
                var (leg, rest, side, pair) = _crawl[i];
                float p = _phase * 1.7f + pair * Mathf.PI * 0.75f + (side > 0 ? Mathf.PI : 0);
                leg.localRotation = rest * Quaternion.Euler(0, Mathf.Sin(p) * 16f * walk, side * Mathf.Max(0, Mathf.Cos(p)) * 12f * walk);
            }
            float sway = _shape == "serpent" ? 9f : 4f, quick = _shape == "serpent" ? 2.4f + walk * 5f : 1.6f;
            for (int i = 0; i < _chain.Count; i++)
            {
                float bend = _shape == "scorpion" ? -strike * 17f : 0;   // the tail whips over
                _chain[i].localRotation = _chainRest[i] * Quaternion.Euler(bend, Mathf.Sin(t * quick - i * 0.7f) * sway, 0);
            }
            foreach (var (wing, s) in _wings)
                wing.localRotation = _shape == "flyer"
                    ? Quaternion.Euler(0, 0, s * (Mathf.Sin(t * (5f + walk * 4f)) * 26f + 8f))
                    : Quaternion.Euler(0, s * 14f, s * (34f + Mathf.Sin(t * 1.3f) * 4f + strike * 34f));
            for (int i = 0; i < _arms.Count; i++)
            {
                var (arm, s) = _arms[i];
                switch (_shape)
                {
                    case "golem": arm.localRotation = Quaternion.Euler(-strike * 115f + Mathf.Sin(_phase) * s * 22f * walk, 0, s * 5f); break;
                    case "spirit": arm.localRotation = Quaternion.Euler(-34f - strike * 70f + Mathf.Sin(t * 1.4f + i) * 7f, 0, s * 24f); break;
                    default: arm.localRotation = Quaternion.Euler(0, s * (34f - strike * 26f + Mathf.Sin(t * 1.1f + i) * 3f), 0); break;
                }
            }
            foreach (var o in _orbit) o.localRotation *= Quaternion.Euler(0, 70f * dt, 0);
            float hover = _shape == "spirit" ? Mathf.Sin(t * 1.7f) * 0.09f : _shape == "flyer" ? Mathf.Sin(t * (5f + walk * 4f) + 1.6f) * 0.06f : 0;
            if (_body) _body.localPosition = new Vector3(0, _bodyY + hover, strike * 0.22f);
        }
    }
}
