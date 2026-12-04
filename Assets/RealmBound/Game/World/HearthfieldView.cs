using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// Hearthfield Lots: house plots. The player's plot shows an open-sided house with every piece of furniture they have built
    /// (the useful ones are clickable: fireplace, wardrobe, altar, portal) plus a build spot; other plots show AI owners' cottages.
    /// </summary>
    public class HearthfieldView : MonoBehaviour
    {
        Simulation _sim; WorldLayout _L;
        Vector3 _c, _fwd, _right;
        Transform _mine, _others;
        string _mineSig, _othersSig;
        float _nextCheck;

        public static HearthfieldView I { get; private set; }
        /// <summary>Where you arrive through your house portal.</summary>
        public Vector3 PortalLanding => PlotPos(0) + _fwd * 4.5f;

        public static void Create(Simulation sim, WorldLayout layout, Transform root)
        {
            if (!sim.Db.Locations.ContainsKey(GameRules.HouseLocation)) return;
            var v = new GameObject("Hearthfield Lots").AddComponent<HearthfieldView>();
            v.transform.SetParent(root);
            v._sim = sim; v._L = layout;
            v._c = layout.Center(GameRules.HouseLocation);
            // face the plots toward the Builders' Yard road
            var to = layout.Center("builders_yard") - v._c; to.y = 0;
            v._fwd = to.sqrMagnitude > 0.1f ? to.normalized : Vector3.forward;
            v._right = Vector3.Cross(Vector3.up, v._fwd);
            v.BuildSign();
            I = v;
        }

        Vector3 PlotPos(int i)
        {
            // plot 0 (the player's) front and centre, then a row either side and three behind
            var offs = new[] { new Vector2(0, 2), new Vector2(-9, 2), new Vector2(9, 2), new Vector2(-9, -8), new Vector2(0, -8), new Vector2(9, -8) };
            var o = offs[i % offs.Length];
            var p = _c + _right * o.x + _fwd * o.y;
            return _L.Ground(p.x, p.z);
        }

        void BuildSign()
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0, 0.7f, 0), new Vector3(0.12f, 1.4f, 0.12f), Props.Timber);
            mb.Box(new Vector3(0, 1.45f, 0), new Vector3(1.5f, 0.7f, 0.08f), MeshKit.Hex("#c9a45c"));
            var p = PlotPos(0) + _fwd * 4.2f + _right * 2.6f;
            var go = MeshKit.Spawn("deed sign", mb.Build("deed sign"), transform, p);
            go.transform.rotation = Quaternion.LookRotation(-_fwd);
            var it = go.AddComponent<Interactable>();
            it.Kind = InteractKind.House; it.Location = GameRules.HouseLocation; it.Label = "Hearthfield deed sign"; it.Reach = 2.4f;
            var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.2f, 0); bc.size = new Vector3(1.6f, 1.6f, 0.4f);
            WorldBuilder.Label("Houses for sale", p + Vector3.up * 2.2f, 0.45f, go.transform, new Color(1f, 0.9f, 0.5f));
        }

        void Update()
        {
            if (_sim == null || Time.time < _nextCheck) return;
            _nextCheck = Time.time + 1f;
            var h = _sim.Human;
            string sig = h.House == null ? "none" : string.Join(",", h.House.Furniture);
            if (sig != _mineSig) { _mineSig = sig; RebuildMine(h); }
            var owners = _sim.State.Adventurers.Where(a => !a.IsHuman && a.House != null).OrderByDescending(a => a.House.Furniture.Count).ThenBy(a => a.Id).Take(5).ToList();
            string osig = string.Join(",", owners.Select(a => a.Id + ":" + a.House.Furniture.Count));
            if (osig != _othersSig) { _othersSig = osig; RebuildOthers(owners); }
        }

        void RebuildOthers(List<Adventurer> owners)
        {
            if (_others) Destroy(_others.gameObject);
            _others = new GameObject("neighbours").transform; _others.SetParent(transform);
            for (int i = 0; i < owners.Count; i++)
            {
                var a = owners[i];
                var p = PlotPos(i + 1);
                var mb = new MeshBuilder();
                int seed = a.Id * 7919;
                bool big = a.House.Furniture.Count >= 4;
                Props.House(mb, big ? 7f : 5.5f, big ? 6f : 5f, big ? 3.4f : 3f, Props.Plaster, a.House.Furniture.Count >= 6 ? Props.RoofSlate : (a.Id % 2 == 0 ? Props.RoofRed : Props.Thatch), seed);
                var go = MeshKit.Spawn("house of " + a.Name, mb.Build("house"), _others, p);
                go.transform.rotation = Quaternion.LookRotation(_fwd);
                WorldBuilder.Label($"{a.Name}'s house", p + Vector3.up * 4.6f + _fwd * 1.5f, 0.42f, go.transform, new Color(0.9f, 0.9f, 1f));
            }
        }

        void RebuildMine(Adventurer h)
        {
            if (_mine) Destroy(_mine.gameObject);
            _mine = new GameObject("your house").transform; _mine.SetParent(transform);
            var p0 = PlotPos(0);
            _mine.position = p0; _mine.rotation = Quaternion.LookRotation(_fwd);
            if (h.House == null)
            {
                // an empty plot with stakes and string
                var mb0 = new MeshBuilder();
                foreach (var (x, z) in new[] { (-3.5f, -3f), (3.5f, -3f), (-3.5f, 3f), (3.5f, 3f) }) mb0.Box(new Vector3(x, 0.4f, z), new Vector3(0.1f, 0.8f, 0.1f), Props.Timber);
                mb0.Box(new Vector3(0, 0.7f, -3f), new Vector3(7f, 0.02f, 0.02f), Props.Plaster); mb0.Box(new Vector3(0, 0.7f, 3f), new Vector3(7f, 0.02f, 0.02f), Props.Plaster);
                Local(MeshKit.Spawn("empty plot", mb0.Build("plot"), _mine, p0), Vector3.zero);
                return;
            }
            // open-sided house: floor, back and side half-walls, posts and a high roof so the camera can see in
            var mb = new MeshBuilder();
            Color floor = MeshKit.Hex("#8a6a48"), wall = Props.Plaster;
            mb.Box(new Vector3(0, 0.1f, 0), new Vector3(8f, 0.2f, 7f), floor);
            mb.Box(new Vector3(0, 0.8f, -3.4f), new Vector3(8f, 1.4f, 0.2f), wall);
            mb.Box(new Vector3(-3.9f, 0.8f, 0), new Vector3(0.2f, 1.4f, 7f), wall);
            mb.Box(new Vector3(3.9f, 0.8f, 0), new Vector3(0.2f, 1.4f, 7f), wall);
            foreach (var (x, z) in new[] { (-3.9f, -3.4f), (3.9f, -3.4f), (-3.9f, 3.4f), (3.9f, 3.4f) }) mb.Box(new Vector3(x, 2.2f, z), new Vector3(0.3f, 4.4f, 0.3f), Props.Timber);
            mb.Roof(new Vector3(0, 4.4f, 0), 8.4f, 7.4f, 1.8f, 0.3f, Props.RoofRed);
            Local(MeshKit.Spawn("house", mb.Build("house"), _mine, p0), Vector3.zero);
            WorldBuilder.Label($"{h.Name}'s house", p0 + Vector3.up * 6.6f, 0.5f, _mine, new Color(0.6f, 1f, 0.6f));

            // the build spot is always there
            Furnish("build_site", new Vector3(2.6f, 0.2f, 2.2f), m => Props.BuildSite(m), InteractKind.Station, "build_site", "Build spot (your house)");
            foreach (var id in h.House.Furniture)
            {
                var rc = _sim.Db.Recipes[id];
                switch (id)
                {
                    case "build_chair": Furnish(id, new Vector3(-1.2f, 0.2f, 0.4f), Chair, InteractKind.Ground, null, rc.Name); break;
                    case "build_oak_table": Furnish(id, new Vector3(-0.2f, 0.2f, 0.4f), Table, InteractKind.Ground, null, rc.Name); break;
                    case "build_bookcase": Furnish(id, new Vector3(-3.3f, 0.2f, 1.6f), Bookcase, InteractKind.Ground, null, rc.Name, 90); break;
                    case "build_oak_staircase": Furnish(id, new Vector3(3.0f, 0.2f, -1.0f), Stairs, InteractKind.Ground, null, rc.Name, -90); break;
                    case "build_maple_wardrobe": Furnish(id, new Vector3(-3.2f, 0.2f, -1.6f), Wardrobe, InteractKind.Bank, null, "Wardrobe (your storage)", 90); break;
                    case "build_stone_fireplace": Furnish(id, new Vector3(0f, 0.2f, -2.8f), Fireplace, InteractKind.Station, "range", "Fireplace", 0, true); break;
                    case "build_elder_throne": Furnish(id, new Vector3(-1.6f, 0.2f, -2.4f), Throne, InteractKind.Ground, null, rc.Name); break;
                    case "build_gilded_altar": Furnish(id, new Vector3(1.8f, 0.2f, -2.5f), Props.GildedAltar, InteractKind.Station, "gilded_altar", "Gilded altar"); break;
                    case "build_limestone_altar": Furnish(id, new Vector3(2.9f, 0.2f, 1.4f), m => Props.Altar(m, MeshKit.Hex("#fff0b0")), InteractKind.Station, "altar", "Limestone altar", -90); break;
                    case "build_brick_hearth": Furnish(id, new Vector3(-2.9f, 0.2f, -2.8f), BrickHearth, InteractKind.Ground, null, rc.Name, 0, true); break;
                    case "build_long_bone_trophy": Furnish(id, new Vector3(-3.4f, 1.6f, -0.2f), LongBoneTrophy, InteractKind.Ground, null, rc.Name, 90); break;
                    case "build_curved_bone_arch": Furnish(id, new Vector3(0f, 0.2f, 2.9f), CurvedBoneArch, InteractKind.Ground, null, rc.Name); break;
                    case "build_grave_iron_coffer": Furnish(id, new Vector3(1.4f, 0.2f, 2.4f), Coffer, InteractKind.Ground, null, rc.Name); break;
                    case "build_star_portal": Furnish(id, new Vector3(-2.4f, 0.2f, 2.4f), Portal, InteractKind.Station, GameRules.Waystone, "House portal", 0, false, true); break;
                }
            }
        }

        void Furnish(string id, Vector3 local, System.Action<MeshBuilder> build, InteractKind kind, string station, string label, float yaw = 0, bool fire = false, bool portal = false)
        {
            var mb = new MeshBuilder();
            build(mb);
            var go = MeshKit.Spawn(id, mb.Build(id), _mine, _mine.TransformPoint(local));
            go.transform.rotation = _mine.rotation * Quaternion.Euler(0, 180 + yaw, 0);
            if (kind != InteractKind.Ground)
            {
                var it = go.AddComponent<Interactable>();
                it.Kind = kind; it.Location = GameRules.HouseLocation; it.Id = station; it.Label = label; it.Reach = 2.2f;
                var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.8f, 0); bc.size = new Vector3(1.6f, 1.6f, 1.2f);
            }
            if (fire || portal)
            {
                var lgo = new GameObject("glow"); lgo.transform.SetParent(go.transform, false); lgo.transform.localPosition = new Vector3(0, 1.2f, 0.5f);
                var li = lgo.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex(fire ? "#ff8a30" : "#9a70ff"); li.range = 5; li.intensity = 1.2f; li.shadows = LightShadows.None;
                if (fire) lgo.AddComponent<Flicker>();
            }
        }

        static void Local(GameObject go, Vector3 _) { go.transform.localRotation = Quaternion.identity; }

        // ---------------- furniture models ----------------
        static readonly Color Oak = MeshKit.Hex("#a0703c"), Maple = MeshKit.Hex("#b5523b"), Elder = MeshKit.Hex("#5a3a5a"), Pine = MeshKit.Hex("#c8a165");

        static void Chair(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.45f, 0), new Vector3(0.5f, 0.08f, 0.5f), Pine);
            foreach (var (x, z) in new[] { (-0.2f, -0.2f), (0.2f, -0.2f), (-0.2f, 0.2f), (0.2f, 0.2f) }) b.Box(new Vector3(x, 0.22f, z), new Vector3(0.06f, 0.45f, 0.06f), Pine);
            b.Box(new Vector3(0, 0.8f, -0.22f), new Vector3(0.5f, 0.65f, 0.06f), Pine);
        }
        static void Table(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.75f, 0), new Vector3(1.4f, 0.08f, 0.9f), Oak);
            foreach (var (x, z) in new[] { (-0.6f, -0.35f), (0.6f, -0.35f), (-0.6f, 0.35f), (0.6f, 0.35f) }) b.Box(new Vector3(x, 0.37f, z), new Vector3(0.08f, 0.74f, 0.08f), Oak);
        }
        static void Bookcase(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.9f, 0), new Vector3(1.2f, 1.8f, 0.4f), Pine);
            var cols = new[] { "#8a2f2f", "#2f5a8a", "#3f7a3a", "#8a7a2f", "#5a3a7a" };
            for (int s = 0; s < 3; s++) for (int i = 0; i < 7; i++) b.Box(new Vector3(-0.45f + i * 0.15f, 0.35f + s * 0.55f, 0.08f), new Vector3(0.1f, 0.38f, 0.26f), MeshKit.Hex(cols[(i + s) % cols.Length]));
        }
        static void Stairs(MeshBuilder b)
        {
            for (int i = 0; i < 6; i++) b.Box(new Vector3(0, 0.15f + i * 0.3f, -0.6f + i * 0.3f), new Vector3(1.2f, 0.3f + i * 0.0f, 0.3f), Oak);
            b.Box(new Vector3(0.62f, 1.2f, 0.2f), new Vector3(0.06f, 1f, 1.8f), Oak);
        }
        static void Wardrobe(MeshBuilder b)
        {
            b.Box(new Vector3(0, 1.0f, 0), new Vector3(1.2f, 2.0f, 0.6f), Maple);
            b.Box(new Vector3(0, 1.0f, 0.31f), new Vector3(0.03f, 1.8f, 0.02f), Props.DarkBark);
            b.Box(new Vector3(-0.1f, 1.0f, 0.33f), new Vector3(0.05f, 0.12f, 0.05f), Props.Gold); b.Box(new Vector3(0.1f, 1.0f, 0.33f), new Vector3(0.05f, 0.12f, 0.05f), Props.Gold);
        }
        static void BrickHearth(MeshBuilder b)
        {
            var brick = MeshKit.Hex("#a0503a");
            b.Box(new Vector3(0, 0.5f, 0), new Vector3(1.2f, 1.0f, 0.6f), brick);
            b.Box(new Vector3(0, 0.35f, 0.15f), new Vector3(0.6f, 0.45f, 0.35f), MeshKit.Hex("#2a1a10"));
            b.Box(new Vector3(0, 0.2f, 0.25f), new Vector3(0.4f, 0.12f, 0.2f), MeshKit.Hex("#ff7a20"));
            b.Box(new Vector3(0, 1.05f, 0), new Vector3(1.3f, 0.1f, 0.7f), MeshKit.Hex("#7a3a2a"));
        }
        static void LongBoneTrophy(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0, -0.05f), new Vector3(1.0f, 0.5f, 0.08f), Oak);
            b.Box(new Vector3(0, 0, 0.06f), new Vector3(0.95f, 0.09f, 0.09f), MeshKit.Hex("#f0e8d0"));
            foreach (var x in new[] { -0.5f, 0.5f }) b.Sphere(new Vector3(x, 0, 0.06f), Vector3.one * 0.09f, 3, 6, MeshKit.Hex("#e8e0c8"));
        }
        static void CurvedBoneArch(MeshBuilder b)
        {
            var bone = MeshKit.Hex("#f0e8d0");
            for (int i = 0; i <= 8; i++)
            {
                float a = Mathf.PI * i / 8f;
                b.Box(new Vector3(Mathf.Cos(a) * 1.1f, 0.1f + Mathf.Sin(a) * 2.0f, 0), new Vector3(0.22f, 0.32f, 0.22f), bone);
            }
            foreach (var x in new[] { -1.1f, 1.1f }) b.Box(new Vector3(x, 0.15f, 0), new Vector3(0.5f, 0.3f, 0.5f), Props.Stone);
        }
        static void Coffer(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.3f, 0), new Vector3(0.9f, 0.6f, 0.55f), Oak);
            b.Box(new Vector3(0, 0.62f, 0), new Vector3(0.95f, 0.08f, 0.6f), MeshKit.Hex("#4a5058"));
            foreach (var x in new[] { -0.35f, 0.35f }) b.Box(new Vector3(x, 0.3f, 0), new Vector3(0.07f, 0.62f, 0.6f), MeshKit.Hex("#4a5058"));
        }
        static void Fireplace(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.8f, 0), new Vector3(1.8f, 1.6f, 0.6f), Props.Stone);
            b.Box(new Vector3(0, 0.45f, 0.2f), new Vector3(1.0f, 0.7f, 0.3f), MeshKit.Hex("#2a1a10"));
            b.Box(new Vector3(0, 0.3f, 0.3f), new Vector3(0.6f, 0.2f, 0.2f), MeshKit.Hex("#ff7a20"));
            b.Box(new Vector3(0, 2.2f, -0.1f), new Vector3(0.8f, 1.4f, 0.4f), Props.DarkStone);
        }
        static void Throne(MeshBuilder b)
        {
            b.Box(new Vector3(0, 0.5f, 0), new Vector3(0.9f, 0.2f, 0.8f), Elder);
            b.Box(new Vector3(0, 1.2f, -0.35f), new Vector3(0.9f, 1.4f, 0.12f), Elder);
            b.Box(new Vector3(-0.42f, 0.75f, 0), new Vector3(0.1f, 0.5f, 0.8f), Elder); b.Box(new Vector3(0.42f, 0.75f, 0), new Vector3(0.1f, 0.5f, 0.8f), Elder);
            b.Box(new Vector3(0, 0.62f, 0.02f), new Vector3(0.7f, 0.06f, 0.6f), Props.Cloth);
            b.Box(new Vector3(0, 1.95f, -0.35f), new Vector3(0.3f, 0.2f, 0.14f), Props.Gold);
        }
        static void Portal(MeshBuilder b)
        {
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * Mathf.PI * 2;
                b.Box(new Vector3(Mathf.Cos(a) * 1.0f, 1.3f + Mathf.Sin(a) * 1.1f, 0), new Vector3(0.22f, 0.22f, 0.25f), MeshKit.Hex("#c9d1f8"));
            }
            b.Box(new Vector3(0, 1.3f, 0), new Vector3(1.6f, 1.8f, 0.04f), MeshKit.Hex("#6a40d0"));
            b.Box(new Vector3(0, 0.1f, 0), new Vector3(1.6f, 0.2f, 0.6f), Props.Stone);
        }
    }
}
