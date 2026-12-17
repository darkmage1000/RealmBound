using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Game.Characters;
using RealmBound.Core.Sim;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>A rock, tree or fishing spot. Shows depletion live from the simulation (in the player's world).</summary>
    public class NodeView : MonoBehaviour
    {
        Simulation _sim;
        public string Location;
        public ResourceNodeDef Def;
        public int Index;
        GameObject _full, _empty, _sprout, _young;
        Transform _ripple, _moving;
        NodeMotion _motion;
        Vector3 _home;
        float _next;
        bool _available = true, _low;
        GameObject _worked, _bar;
        Transform _fill;
        static Camera _cam;
        public bool Available => _available;

        public void Init(Simulation sim, string loc, ResourceNodeDef def, int index)
        {
            _sim = sim; Location = loc; Def = def; Index = index;
            int seed = (loc + def.Id + index).GetHashCode();
            var ore = MeshKit.Hex(def.Color);
            NodeArt art = null;
            string main = def.Products.Count > 0 ? def.Products[0] : def.Id;
            if (def.Model == "fishspot")
            {
                var b = new MeshBuilder();
                for (int i = 0; i < 16; i++)
                {
                    float a0 = i * Mathf.PI / 8, a1 = (i + 1) * Mathf.PI / 8;
                    var p0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)); var p1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                    b.Quad(p0 * 0.8f, p0, p1, p1 * 0.8f, new Color(0.9f, 0.96f, 1f));
                }
                var ripple = MeshKit.Spawn("ripple", b.Build("ripple"), transform, transform.position + Vector3.up * 0.06f, null, false);
                _ripple = ripple.transform;
                if (def.Skill == "fishing") art = GatherArt.FishSpot(def.Id, main, seed);
                else
                {
                    // sailing voyages and salvage: the ripple and a few bubbles, gone while salvage respawns
                    _full = ripple;
                    var bub = new MeshBuilder();
                    for (int i = 0; i < 4; i++) bub.Sphere(new Vector3(Mathf.Cos(i * 1.6f) * 0.5f, 0.05f, Mathf.Sin(i * 1.6f) * 0.5f), Vector3.one * 0.12f, 3, 5, new Color(0.85f, 0.95f, 1f));
                    MeshKit.Spawn("bubbles", bub.Build("bubbles"), _full.transform, transform.position, null, false);
                    return;
                }
            }
            else if (def.Model == "patch") art = GatherArt.Patch(main, seed);
            else if (def.Model == "trap") art = GatherArt.Hunt(def.Id, seed);
            else if (def.Model == "wisp") art = GatherArt.Wisp(def.Id, ore, seed);
            else if (def.Model == "digsite") art = GatherArt.Dig(def.Id, ore, seed);
            if (art != null) { Show(art, def, index); return; }
            if (def.Model == "npc" || def.Model == "guard")
            {
                // a mark to pick: a real person (the same rig as everyone else), dressed for who they are; warier and duller while they watch their purse
                _full = Mark(def, ore, 1f, seed); _empty = Mark(def, ore, 0.7f, seed); _empty.SetActive(false);
                return;
            }
            var full = new MeshBuilder(); var empty = new MeshBuilder();
            if (def.Model == "rock")
            {
                string what = def.Products.Count > 0 ? def.Products[0] : def.Id;
                Props.OreRock(full, what, ore, seed, false);
                if (def.Products.Contains("rune_essence"))
                {
                    full.M = Matrix4x4.TRS(Vector3.up * 0.5f, Quaternion.identity, Vector3.one * 0.68f);
                    Props.Crystal(full, seed, ore);
                }
                Props.OreRock(empty, what, ore, seed, true);
            }
            else if (def.Model == "course") { Props.Course(full, def, ore); Props.Course(empty, def, ore); }
            else if (def.Model == "stall") { Props.ThiefStall(full, def.Products, ore, seed, true); Props.ThiefStall(empty, def.Products, ore * 0.7f, seed, false); }
            else if (def.Model == "npc") { Props.Person(full, ore); Props.Person(empty, ore * 0.7f); }
            else if (def.Model == "guard") { Props.Guard(full, ore); Props.Guard(empty, ore * 0.7f); }
            else
            {
                string kind = def.Model == "oak" || def.Model == "willow" || def.Model == "maple" || def.Model == "elder" || def.Model == "spiritbark" ? def.Model : "normal";
                Props.Tree(full, kind, seed, 1.15f);
                Props.Stump(empty, seed, kind);
            }
            _full = MeshKit.Spawn("full", full.Build(def.Id), transform, transform.position);
            _full.transform.rotation = transform.rotation;
            _empty = MeshKit.Spawn("depleted", empty.Build(def.Id + "_d"), transform, transform.position);
            _empty.transform.rotation = transform.rotation;
            _empty.SetActive(false);
        }

        GameObject Mark(ResourceNodeDef def, Color col, float k, int seed)
        {
            var holder = new GameObject(k < 1f ? "depleted" : "full");
            holder.transform.SetParent(transform, false);
            int h = seed & 0x7fffffff;
            bool guard = def.Model == "guard", noble = def.Id.Contains("noble") || def.Id.Contains("guest");
            var look = new Appearance { BodyType = guard ? 0 : h % 2, SkinTone = h % 4, HairStyle = 1 + h % 5, HairColor = (h / 7) % 6 };
            var shirt = guard ? MeshKit.Hex("#8a8d91") : col * k;
            var rig = CharacterRig.Build(holder.transform, look, def.Name, null, shirt, (guard ? MeshKit.Hex("#3c3a40") : col * 0.55f) * k);
            if (guard)
            {
                rig.SetArmour(MeshKit.Hex("#8a8d91") * k, false); rig.SetApron(col * k); rig.SetLegs(MeshKit.Hex("#5a5e66") * k);
                rig.SetHelm("helm", MeshKit.Hex("#b4b8be") * k); rig.SetWeapon("spear", MeshKit.Hex("#b4b8be")); rig.SetShield(col * k);
            }
            else if (noble) { rig.SetCape(Color.Lerp(col, Props.Gold, 0.3f) * k); rig.SetHelm("circlet", Props.Gold); }
            else rig.SetApron(MeshKit.Hex("#8a6a40") * k);
            return holder;
        }

        GameObject Part(string name, MeshBuilder b, Transform parent, Material mat = null)
        {
            var go = MeshKit.Spawn(name, b.Build(Def.Id + name), parent, parent.position, mat);
            go.transform.rotation = parent.rotation;
            return go;
        }

        void Show(NodeArt art, ResourceNodeDef def, int index)
        {
            _full = Part("full", art.Full, transform, art.Glow.HasValue ? MeshKit.Glow(art.Glow.Value) : null);
            _home = _full.transform.localPosition;
            if (art.HasEmpty) { _empty = Part("depleted", art.Empty, transform); _empty.SetActive(false); }
            if (art.Sprout != null) { _sprout = Part("sprout", art.Sprout, transform); _sprout.SetActive(false); }
            if (art.Young != null) { _young = Part("young", art.Young, transform); _young.SetActive(false); }
            if (art.Moving != null && art.Moving.Count > 0)
            {
                _motion = art.Motion;
                var pivot = new GameObject("moving").transform;
                pivot.SetParent(_full.transform, false);
                pivot.localPosition = art.Motion == NodeMotion.Leap ? new Vector3(0, -0.35f, 0) : art.MovingAt;
                pivot.localRotation = Quaternion.Euler(0, (index * 67) % 360, 0);
                var spin = new GameObject("turn").transform; spin.SetParent(pivot, false);
                var m = MeshKit.Spawn("mesh", art.Moving.Build(def.Id + "_m"), spin, spin.position, art.Glow.HasValue ? MeshKit.Glow(art.Glow.Value) : null, false);
                m.transform.localRotation = Quaternion.identity;
                // a leaping fish sits up on the arc facing back along it; a circling fin sits out on the circle
                if (art.Motion == NodeMotion.Leap) { m.transform.localPosition = new Vector3(0, 1.0f, 0); m.transform.localRotation = Quaternion.Euler(0, 180, 0); }
                if (art.Motion == NodeMotion.Circle) { m.transform.localPosition = new Vector3(1.1f, 0, 0); }
                _moving = spin;
            }
        }

        void Animate()
        {
            float t = Time.time + Index * 1.37f;
            switch (_motion)
            {
                case NodeMotion.Leap:
                {
                    float period = 3.2f + (Index % 3) * 0.6f, ph = t % period, dur = 0.95f;
                    bool up = ph < dur;
                    if (_moving.gameObject.activeSelf != up) _moving.gameObject.SetActive(up);
                    if (up) _moving.localRotation = Quaternion.Euler(Mathf.Lerp(65f, -65f, ph / dur), 0, 0);
                    break;
                }
                case NodeMotion.Circle: _moving.localRotation = Quaternion.Euler(0, -t * 40f, 0); break;
                case NodeMotion.Surface:
                    _moving.localPosition = new Vector3(0, -0.45f + 0.42f * Mathf.Clamp01(Mathf.Sin(t * 0.7f) * 1.6f), 0);
                    _moving.localRotation = Quaternion.Euler(0, t * 8f, 0);
                    break;
                case NodeMotion.Orbit:
                    _moving.localRotation = Quaternion.Euler(0, t * 70f, 0);
                    _full.transform.localPosition = _home + new Vector3(0, Mathf.Sin(t * 1.6f) * 0.12f, 0);
                    break;
            }
        }

        /// <summary>A harvested patch grows back in stages: bare soil, shoots, then young plants.</summary>
        void ShowRegrowth(int world)
        {
            long until = _sim.NodeRespawnAt(world, Location, Def.Id, Index);
            float p = 1f - (until - _sim.Tick) / (float)Mathf.Max(1, Def.RespawnTicks);
            int stage = p < 0.2f ? 0 : p < 0.6f ? 1 : 2;
            _empty.SetActive(stage == 0); _sprout.SetActive(stage == 1); _young.SetActive(stage == 2);
        }

        /// <summary>A rock that holds a set amount of ore: it loses its ore as it's mined, and while anyone is on it a bar shows how much is left.</summary>
        void ShowOre(int world)
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam == null || (_cam.transform.position - transform.position).sqrMagnitude > 70 * 70) { if (_bar != null) _bar.SetActive(false); return; }
            int left = _sim.NodeLeft(world, Location, Def.Id, Index), stock = _sim.NodeStock(world, Location, Def.Id, Index);
            bool rock = Def.Model == "rock", low = rock && left > 0 && left * 2 <= stock;
            if (low != _low)
            {
                _low = low;
                if (low && _worked == null)
                {
                    var b = new MeshBuilder();
                    Props.OreRock(b, Def.Products[0], MeshKit.Hex(Def.Color), (Location + Def.Id + Index).GetHashCode(), false, 0.4f);
                    _worked = MeshKit.Spawn("worked", b.Build(Def.Id + "_w"), transform, transform.position);
                    _worked.transform.rotation = transform.rotation;
                }
            }
            if (_worked != null) _worked.SetActive(low);
            if (rock) _full.SetActive(left > 0 && !low);
            bool mined = left > 0 && _sim.OthersAt(world, Location, Def.Id, Index, -1).Count > 0;
            if (mined && _bar == null)
            {
                _bar = new GameObject("ore"); _bar.transform.SetParent(transform, false); var crown = rock ? null : _full.GetComponentInChildren<Renderer>();   // a tree's bar sits just over its crown, where the camera can see it
                _bar.transform.localPosition = new Vector3(0, crown != null ? crown.bounds.max.y - transform.position.y + 0.35f : 1.9f, 0);
                _bar.AddComponent<Billboard>();
                MeshKit.Part("bg", _bar.transform, MeshKit.Box(new Color(0.1f, 0.1f, 0.12f)), Vector3.zero, new Vector3(1.08f, 0.16f, 0.02f));
                _fill = MeshKit.Part("fill", _bar.transform, MeshKit.Box(rock ? new Color(0.95f, 0.72f, 0.25f) : new Color(0.55f, 0.85f, 0.35f)), Vector3.zero, Vector3.one).transform;
            }
            if (_bar == null) return;
            _bar.SetActive(mined);
            float f = Mathf.Clamp01(left / (float)Mathf.Max(1, stock));
            _fill.localScale = new Vector3(f, 0.1f, 0.02f); _fill.localPosition = new Vector3(-(1 - f) * 0.5f, 0, -0.012f);
        }

        void Update()
        {
            if (_ripple != null)
            {
                float t = (Time.time * 0.7f + Index * 0.37f) % 1f;
                _ripple.localScale = Vector3.one * (0.6f + t * 1.4f);
            }
            if (_moving != null && _full.activeSelf) Animate();
            if (Time.time < _next || _sim == null) return;
            _next = Time.time + 0.25f;
            int world = _sim.Human?.World ?? 1;
            bool avail = _sim.NodeAvailable(world, Location, Def.Id, Index);
            if (!avail && _sprout != null) ShowRegrowth(world);
            if (avail == _available) { if (Def.HasStock) ShowOre(world); return; }
            _available = avail;
            if (_sprout != null) { _full.SetActive(avail); if (avail) { _empty.SetActive(false); _sprout.SetActive(false); _young.SetActive(false); } }
            else if (_empty != null) { _full.SetActive(avail); _empty.SetActive(!avail); if (Def.HasStock) ShowOre(world); }
            else if (_full != null) _full.SetActive(avail);   // salvage spots vanish while they respawn
        }
    }
}
