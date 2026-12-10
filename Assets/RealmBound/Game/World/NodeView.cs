using RealmBound.Core.Content;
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
        GameObject _full, _empty;
        Transform _ripple;
        float _next;
        bool _available = true;
        public bool Available => _available;

        public void Init(Simulation sim, string loc, ResourceNodeDef def, int index)
        {
            _sim = sim; Location = loc; Def = def; Index = index;
            int seed = (loc + def.Id + index).GetHashCode();
            var ore = MeshKit.Hex(def.Color);
            if (def.Model == "fishspot")
            {
                var b = new MeshBuilder();
                for (int i = 0; i < 16; i++)
                {
                    float a0 = i * Mathf.PI / 8, a1 = (i + 1) * Mathf.PI / 8;
                    var p0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)); var p1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                    b.Quad(p0 * 0.8f, p0, p1, p1 * 0.8f, new Color(0.9f, 0.96f, 1f));
                }
                _full = MeshKit.Spawn("ripple", b.Build("ripple"), transform, transform.position + Vector3.up * 0.06f, null, false);
                _ripple = _full.transform;
                var bub = new MeshBuilder();
                for (int i = 0; i < 4; i++) bub.Sphere(new Vector3(Mathf.Cos(i * 1.6f) * 0.5f, 0.05f, Mathf.Sin(i * 1.6f) * 0.5f), Vector3.one * 0.12f, 3, 5, new Color(0.85f, 0.95f, 1f));
                MeshKit.Spawn("bubbles", bub.Build("bubbles"), _full.transform, transform.position, null, false);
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
            else if (def.Model == "patch") { Props.Patch(full, ore, true, seed); Props.Patch(empty, ore, false, seed); }
            else if (def.Model == "trap") { Props.Trap(full, ore, true); Props.Trap(empty, ore, false); }
            else if (def.Model == "course") { Props.Course(full); Props.Course(empty); }
            else if (def.Model == "stall") { Props.ThiefStall(full, def.Products, ore, seed, true); Props.ThiefStall(empty, def.Products, ore * 0.7f, seed, false); }
            else if (def.Model == "npc") { Props.Person(full, ore); Props.Person(empty, ore * 0.7f); }
            else if (def.Model == "guard") { Props.Guard(full, ore); Props.Guard(empty, ore * 0.7f); }
            else if (def.Model == "wisp") { Props.Wisp(full, ore, true, seed); Props.Wisp(empty, ore, false, seed); }
            else if (def.Model == "digsite") { Props.DigSite(full, ore, true, seed); Props.DigSite(empty, ore, false, seed); }
            else
            {
                string kind = def.Model == "oak" || def.Model == "willow" || def.Model == "maple" || def.Model == "elder" || def.Model == "spiritbark" ? def.Model : "normal";
                Props.Tree(full, kind, seed, 1.15f);
                Props.Stump(empty, seed);
            }
            _full = MeshKit.Spawn("full", full.Build(def.Id), transform, transform.position);
            _full.transform.rotation = transform.rotation;
            _empty = MeshKit.Spawn("depleted", empty.Build(def.Id + "_d"), transform, transform.position);
            _empty.transform.rotation = transform.rotation;
            _empty.SetActive(false);
        }

        void Update()
        {
            if (_ripple != null)
            {
                float t = (Time.time * 0.7f + Index * 0.37f) % 1f;
                _ripple.localScale = Vector3.one * (0.6f + t * 1.4f);
            }
            if (Time.time < _next || _sim == null) return;
            _next = Time.time + 0.25f;
            int world = _sim.Human?.World ?? 1;
            bool avail = _sim.NodeAvailable(world, Location, Def.Id, Index);
            if (avail == _available) return;
            _available = avail;
            if (_empty != null) { _full.SetActive(avail); _empty.SetActive(!avail); }
            else if (_full != null) _full.SetActive(avail);   // salvage spots vanish while they respawn
        }
    }
}
