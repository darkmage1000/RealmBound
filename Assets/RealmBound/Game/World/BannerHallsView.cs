using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// The Banner Halls: one plot per clan hall. Your clan's plot is front and centre (scaffolding until its hall stands,
    /// then a hall with a fire to rest at, a workshop with a furnace, anvil, range and altar, and finally gilded trophy
    /// banners). The other plots show the realm's best-built clan halls. All rules live in the simulation.
    /// </summary>
    public class BannerHallsView : MonoBehaviour
    {
        Simulation _sim; WorldLayout _L;
        Vector3 _c, _fwd, _right;
        Transform _mine, _others;
        string _mineSig, _othersSig;
        float _nextCheck;

        public static void Create(Simulation sim, WorldLayout layout, Transform root)
        {
            if (!sim.Db.Locations.ContainsKey(GameRules.ClanHallLocation)) return;
            var v = new GameObject("Banner Halls").AddComponent<BannerHallsView>();
            v.transform.SetParent(root);
            v._sim = sim; v._L = layout;
            v._c = layout.Center(GameRules.ClanHallLocation);
            var to = layout.Center("hearthfield") - v._c; to.y = 0;   // halls face the lane to Hearthfield and the town
            v._fwd = to.sqrMagnitude > 0.1f ? Vector3.Cross(Vector3.up, to.normalized) : Vector3.forward;
            if (Vector3.Dot(v._fwd, -v._c) < 0) v._fwd = -v._fwd;      // ...and toward Brackenford
            v._right = Vector3.Cross(Vector3.up, v._fwd);
            v.BuildSign();
        }

        Vector3 PlotPos(int i)
        {
            var offs = new[] { new Vector2(0, 3), new Vector2(-11.5f, 3), new Vector2(11.5f, 3), new Vector2(-11.5f, -9), new Vector2(0, -9), new Vector2(11.5f, -9) };
            var o = offs[i % offs.Length];
            var p = _c + _right * o.x + _fwd * o.y;
            return _L.Ground(p.x, p.z);
        }

        public static Color ClanColor(Clan c)
        {
            float hue = (uint)(c.Id * 2654435761u) % 360u / 360f;
            return Color.HSVToRGB(hue, 0.65f, 0.75f);
        }

        void BuildSign()
        {
            var mb = new MeshBuilder();
            Props.Signpost(mb);
            var p = _c + _fwd * 9.5f + _right * 4f;
            var go = MeshKit.Spawn("banner halls sign", mb.Build("sign"), transform, _L.Ground(p.x, p.z));
            go.transform.rotation = Quaternion.LookRotation(-_fwd);
            WorldBuilder.Label("The Banner Halls", go.transform.position + Vector3.up * 3f, 0.6f, go.transform, new Color(1f, 0.9f, 0.5f));
        }

        void Update()
        {
            if (_sim == null || Time.time < _nextCheck) return;
            _nextCheck = Time.time + 1f;
            var mine = _sim.Groups.ClanOf(_sim.Human);
            string sig = mine == null ? "none" : $"{mine.Id}:{mine.HallTier}:{mine.Name}";
            if (sig != _mineSig) { _mineSig = sig; RebuildMine(mine); }
            var others = _sim.State.Clans.Where(c => c != mine && c.HallTier > 0).OrderByDescending(c => c.HallTier).ThenByDescending(c => c.Xp).Take(5).ToList();
            string osig = string.Join(",", others.Select(c => c.Id + ":" + c.HallTier));
            if (osig != _othersSig) { _othersSig = osig; RebuildOthers(others); }
        }

        void RebuildOthers(List<Clan> clans)
        {
            if (_others) Destroy(_others.gameObject);
            _others = new GameObject("other halls").transform; _others.SetParent(transform);
            for (int i = 0; i < clans.Count; i++)
            {
                var root = new GameObject("hall of " + clans[i].Name).transform;
                root.SetParent(_others);
                root.position = PlotPos(i + 1); root.rotation = Quaternion.LookRotation(_fwd);
                BuildHall(root, clans[i], false);
            }
        }

        void RebuildMine(Clan c)
        {
            if (_mine) Destroy(_mine.gameObject);
            _mine = new GameObject("your clan's hall").transform; _mine.SetParent(transform);
            _mine.position = PlotPos(0); _mine.rotation = Quaternion.LookRotation(_fwd);
            if (c == null || c.HallTier == 0)
            {
                // scaffolding on an empty plot
                var mb = new MeshBuilder();
                foreach (var (x, z) in new[] { (-5f, -4f), (5f, -4f), (-5f, 4f), (5f, 4f), (0f, -4f), (0f, 4f) }) mb.Box(new Vector3(x, 2f, z), new Vector3(0.18f, 4f, 0.18f), Props.Timber);
                mb.Box(new Vector3(0, 2.6f, -4f), new Vector3(10.2f, 0.12f, 0.6f), Props.Timber); mb.Box(new Vector3(0, 2.6f, 4f), new Vector3(10.2f, 0.12f, 0.6f), Props.Timber);
                mb.Box(new Vector3(-3f, 0.3f, 1f), new Vector3(1.6f, 0.6f, 1f), MeshKit.Hex("#a0703c"));   // a stack of planks
                mb.Box(new Vector3(3f, 0.3f, 1.5f), new Vector3(1.2f, 0.6f, 1.2f), MeshKit.Hex("#b8b0a0"));  // and stone
                var go = MeshKit.Spawn("hall plot", mb.Build("plot"), _mine, _mine.position);
                go.transform.rotation = _mine.rotation;
                string what = c == null ? "A plot for your clan's hall (join or found a clan)" : $"{c.Name}'s plot: the hall is being raised";
                WorldBuilder.Label(what, _mine.position + Vector3.up * 5f, 0.45f, _mine, new Color(0.9f, 0.9f, 1f));
                return;
            }
            BuildHall(_mine, c, true);
        }

        void BuildHall(Transform root, Clan c, bool mine)
        {
            var col = ClanColor(c);
            var mb = new MeshBuilder();
            float w = 9f + c.HallTier, d = 7f;
            Props.House(mb, w, d, 3.8f + c.HallTier * 0.4f, c.HallTier >= 3 ? MeshKit.Hex("#e8dcc0") : Props.Plaster, c.HallTier >= 2 ? Props.RoofSlate : Props.RoofRed, c.Id * 7919);
            // banner poles either side of the door, in the clan's colour (gold-trimmed for a trophy hall)
            foreach (float x in new[] { -w * 0.5f - 0.8f, w * 0.5f + 0.8f })
            {
                mb.Box(new Vector3(x, 2.5f, d * 0.5f + 0.6f), new Vector3(0.14f, 5f, 0.14f), Props.Timber);
                mb.Box(new Vector3(x, 3.6f, d * 0.5f + 0.75f), new Vector3(0.9f, 1.8f, 0.04f), col);
                if (c.HallTier >= 3) mb.Box(new Vector3(x, 2.65f, d * 0.5f + 0.77f), new Vector3(0.95f, 0.12f, 0.05f), Props.Gold);
            }
            var go = MeshKit.Spawn("clan hall", mb.Build("clan hall"), root, root.position);
            go.transform.rotation = root.rotation;
            var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 2.5f, 0); bc.size = new Vector3(w, 5f, d);
            string tier = GameRules.HallTier(_sim.Db, c.HallTier)?.Name ?? "Hall";
            WorldBuilder.Label($"{c.Name}\n<size=70%>{tier}</size>", root.position + Vector3.up * (6.8f + c.HallTier * 0.4f), 0.55f, root, mine ? new Color(0.6f, 1f, 0.6f) : Color.Lerp(col, Color.white, 0.5f));
            if (!mine) return;
            // the fire out front: members rest here
            Fixture(root, new Vector3(0, 0, d * 0.5f + 2.2f), Props.Campfire, InteractKind.ClanHall, "rest", "Clan hall fire", true);
            if (c.HallTier >= 2)
            {
                Fixture(root, new Vector3(-w * 0.5f - 2.2f, 0, d * 0.5f + 1.2f), Props.Furnace, InteractKind.Station, "furnace", "Clan furnace");
                Fixture(root, new Vector3(-w * 0.5f - 2.2f, 0, d * 0.5f - 1.4f), Props.Anvil, InteractKind.Station, "anvil", "Clan anvil");
                Fixture(root, new Vector3(w * 0.5f + 2.2f, 0, d * 0.5f + 1.2f), Props.Range, InteractKind.Station, "range", "Clan range");
                Fixture(root, new Vector3(w * 0.5f + 2.2f, 0, d * 0.5f - 1.4f), m => Props.Altar(m, MeshKit.Hex("#fff0b0")), InteractKind.Station, "altar", "Clan altar");
            }
        }

        void Fixture(Transform root, Vector3 local, System.Action<MeshBuilder> build, InteractKind kind, string id, string label, bool fire = false)
        {
            var mb = new MeshBuilder();
            build(mb);
            var p = root.TransformPoint(local);
            var go = MeshKit.Spawn(id, mb.Build(id), root, _L.Ground(p.x, p.z));
            go.transform.rotation = root.rotation * Quaternion.Euler(0, 180, 0);
            var it = go.AddComponent<Interactable>();
            it.Kind = kind; it.Location = GameRules.ClanHallLocation; it.Id = id; it.Label = label; it.Reach = 2.2f;
            var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.8f, 0); bc.size = new Vector3(1.6f, 1.6f, 1.4f);
            if (fire)
            {
                var lgo = new GameObject("glow"); lgo.transform.SetParent(go.transform, false); lgo.transform.localPosition = new Vector3(0, 1f, 0);
                var li = lgo.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex("#ff8a30"); li.range = 6; li.intensity = 1.3f; li.shadows = LightShadows.None;
                lgo.AddComponent<Flicker>();
            }
        }
    }
}
