using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.App;
using RealmBound.Game.Characters;
using RealmBound.Game.Player;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// The Clash Field: a gold banner at one end, an azure one at the other. While a match is on in your world the
    /// fighters stand where the simulation says they are (raiders at the enemy banner, guards by their own, the knocked
    /// down sitting out behind their banner), swing when it says they swing, and the banners sag as they're hacked down.
    /// Your own stance is simply where you stand: by their banner you raid, by yours you guard. All rules live in the simulation.
    /// </summary>
    public class ClashFieldView : MonoBehaviour, PopulationPresenter.IFieldPlacer
    {
        public const float Reach = 5f;   // how close to a banner counts as being at it
        Simulation _sim; WorldLayout _L; PlayerController _player;
        Vector3 _c, _axis, _side;
        readonly Vector3[] _banner = new Vector3[2];
        readonly Transform[] _flag = new Transform[2], _pole = new Transform[2];
        ClashMatch _shown;
        long _lastHit; bool _wasDown;
        float _nextStance;
        readonly System.Collections.Generic.Dictionary<int, long> _hitSeen = new System.Collections.Generic.Dictionary<int, long>();
        readonly long[] _bannerHitSeen = new long[2];

        public static void Create(Simulation sim, WorldLayout layout, Transform root, PlayerController player)
        {
            var field = sim.Clash.Field;
            if (field == null || !sim.Db.Locations.ContainsKey(field)) return;
            var v = new GameObject("Clash Field").AddComponent<ClashFieldView>();
            v.transform.SetParent(root);
            v._sim = sim; v._L = layout; v._player = player;
            v._c = layout.Center(field);
            var to = layout.Center("brackenford_square") - v._c; to.y = 0;
            v._axis = to.sqrMagnitude > 0.1f ? to.normalized : Vector3.forward;   // Gold faces the town, Azure the wilds
            v._side = Vector3.Cross(Vector3.up, v._axis);
            v.Build();
            PopulationPresenter.Field = v;
        }

        void OnDestroy() { if (ReferenceEquals(PopulationPresenter.Field, this)) PopulationPresenter.Field = null; }

        Vector3 G(Vector3 p) => _L.Ground(p.x, p.z);

        void Build()
        {
            var colors = new[] { MeshKit.Hex("#e0b030"), MeshKit.Hex("#3a7ad0") };
            for (int t = 0; t < 2; t++)
            {
                _banner[t] = G(_c + _axis * (t == 0 ? 10f : -10f));
                var root = new GameObject(ClashSystem.TeamName(t) + " banner").transform;
                root.SetParent(transform); root.position = _banner[t];
                root.rotation = Quaternion.LookRotation(_side);
                // the pole (it tips over when the banner falls)
                var mb = new MeshBuilder();
                mb.Box(new Vector3(0, 2.4f, 0), new Vector3(0.18f, 4.8f, 0.18f), Props.Timber);
                mb.Box(new Vector3(0, 4.85f, 0), new Vector3(0.3f, 0.3f, 0.3f), Props.Gold);
                var pole = MeshKit.Spawn("pole", mb.Build("pole"), root, root.position);
                pole.transform.rotation = root.rotation;
                _pole[t] = pole.transform;
                // the flag (shrinks as the banner loses life)
                var fb = new MeshBuilder();
                // two flags crossed, so the banner reads from every side of the field
                fb.Box(new Vector3(0.85f, -0.9f, 0), new Vector3(1.6f, 1.8f, 0.05f), colors[t]);
                fb.Box(new Vector3(0.85f, -1.85f, 0), new Vector3(1.6f, 0.12f, 0.06f), Props.Gold);
                fb.Box(new Vector3(0, -0.9f, 0.85f), new Vector3(0.05f, 1.8f, 1.6f), colors[t]);
                fb.Box(new Vector3(0, -1.85f, 0.85f), new Vector3(0.06f, 0.12f, 1.6f), Props.Gold);
                var flag = MeshKit.Spawn("flag", fb.Build("flag"), pole.transform, root.position + Vector3.up * 4.6f);
                flag.transform.rotation = root.rotation;
                _flag[t] = flag.transform;
                // a ring of stakes marks each banner's ground
                var sb = new MeshBuilder();
                for (int i = 0; i < 10; i++)
                {
                    float a = i * Mathf.PI * 2 / 10;
                    var p = new Vector3(Mathf.Cos(a) * Reach, 0, Mathf.Sin(a) * Reach);
                    sb.Box(new Vector3(p.x, 0.35f, p.z), new Vector3(0.12f, 0.7f, 0.12f), colors[t]);
                }
                MeshKit.Spawn("stakes", sb.Build("stakes"), root, root.position);
                WorldBuilder.Label(ClashSystem.TeamName(t) + " banner", root.position + Vector3.up * 5.6f, 0.5f, root, colors[t]);
            }
            // a halfway line of white stones
            var lb = new MeshBuilder();
            for (int i = -6; i <= 6; i++) lb.Box(_side * (i * 1.8f) + Vector3.up * 0.08f, new Vector3(0.5f, 0.16f, 0.5f), MeshKit.Hex("#e8e4d8"));
            MeshKit.Spawn("halfway line", lb.Build("line"), transform, G(_c));
            var sign = new MeshBuilder();
            Props.Signpost(sign);
            var sp = G(_c - _side * 6f);
            var sgo = MeshKit.Spawn("clash sign", sign.Build("sign"), transform, sp);
            sgo.transform.rotation = Quaternion.LookRotation(_axis);
            WorldBuilder.Label("Banner Clash\n<size=70%>talk to the herald to join</size>", sp + Vector3.up * 3f, 0.5f, sgo.transform, new Color(1f, 0.9f, 0.5f));
        }

        /// <summary>The match on the field in your world (the one you're in, else any being played, else the last one for a moment).</summary>
        ClashMatch Shown()
        {
            var h = _sim.Human;
            if (h == null) return null;
            return _sim.Clash.MatchOf(h) ?? _sim.State.Clashes.Where(m => m.World == h.World && (!m.Over || _sim.Tick - m.OverTick < ClashSystem.Linger)).OrderByDescending(m => m.StartTick).FirstOrDefault();
        }

        // ===================== placing the fighters =====================
        public bool Place(Adventurer a, out Vector3 stand, out Vector3 face, out long swingTick, out bool down)
        {
            stand = face = Vector3.zero; swingTick = 0; down = false;
            var m = _shown;
            if (m == null || m.Over || a.IsHuman || a.Location != _sim.Clash.Field) return false;
            var f = ClashSystem.FighterOf(m, a.Id);
            if (f == null) return false;
            long t = _sim.Tick;
            float ang = (a.Id * 137.508f) % 360f * Mathf.Deg2Rad;
            var own = _banner[f.Team]; var enemy = _banner[1 - f.Team];
            var toEnemy = (enemy - own).normalized;
            if (f.Out(t))
            {
                // sitting out behind their own banner
                down = true;
                stand = G(own - toEnemy * 4.5f + _side * (Mathf.Sin(ang) * 3f));
                face = own;
                return true;
            }
            if (f.Stance == 1)
            {
                // raiders crowd the enemy banner on their own side of it
                var off = Quaternion.Euler(0, Mathf.Sin(ang) * 70f, 0) * -toEnemy;
                stand = G(enemy + off * 1.7f);
                face = enemy;
            }
            else
            {
                var off = Quaternion.Euler(0, Mathf.Sin(ang) * 60f, 0) * toEnemy;
                stand = G(own + off * 3.2f);
                face = enemy;
            }
            swingTick = f.AttackTick;
            if (f.AttackOn >= 0 && _sim.ById.TryGetValue(f.AttackOn, out var foe))
            {
                var tr = foe.IsHuman ? _player.transform : GameApp.I?.Presenter?.ViewOf(foe.Id)?.transform;
                if (tr != null) face = tr.position;
            }
            return true;
        }

        // ===================== the field each frame =====================
        void Update()
        {
            if (_sim == null) return;
            _shown = Shown();
            var m = _shown;
            for (int t = 0; t < 2; t++)
            {
                float frac = m == null ? 1f : m.Banner[t] / (float)Mathf.Max(1, m.BannerMax);
                var flagScale = new Vector3(1f, Mathf.Lerp(0.15f, 1f, frac), 1f);
                _flag[t].localScale = Vector3.Lerp(_flag[t].localScale, flagScale, Time.deltaTime * 4f);
                var tilt = m != null && m.Banner[t] <= 0 ? Quaternion.AngleAxis(80f, _side) : Quaternion.identity;
                _pole[t].rotation = Quaternion.Slerp(_pole[t].rotation, tilt * Quaternion.LookRotation(_side), Time.deltaTime * 2f);
            }
            if (m == null) return;
            Splats(m);
            var h = _sim.Human;
            var me = ClashSystem.FighterOf(m, h.Id);
            if (me == null || m.Over) { _wasDown = false; return; }
            // knocked down: back to your own banner to get up again
            bool down = me.Out(_sim.Tick);
            if (down && !_wasDown) _player.WarpTo(_banner[me.Team] - (_banner[1 - me.Team] - _banner[me.Team]).normalized * 4f);
            _wasDown = down;
            if (Time.time < _nextStance) return;
            _nextStance = Time.time + 0.2f;
            var p = _player.transform.position;
            int stance = down ? 2 : Flat(p, _banner[1 - me.Team]) <= Reach ? 1 : Flat(p, _banner[me.Team]) <= Reach ? 2 : 0;
            _sim.Player.ClashStance(stance);
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

        void Splats(ClashMatch m)
        {
            foreach (var f in m.Fighters)
            {
                // hits taken by fighters
                if (f.HitTick > 0 && (!_hitSeen.TryGetValue(f.Id, out var seen) || seen != f.HitTick))
                {
                    bool fresh = _hitSeen.ContainsKey(f.Id);
                    _hitSeen[f.Id] = f.HitTick;
                    if (fresh && _sim.ById.TryGetValue(f.Id, out var a))
                    {
                        var tr = a.IsHuman ? _player.transform : GameApp.I?.Presenter?.ViewOf(a.Id)?.transform;
                        if (tr != null) HitSplat.Spawn(tr.position + Vector3.up * 1.8f, f.HitDmg, a.IsHuman);
                    }
                }
                // and the blows on the banners
                if (f.AttackOn == -1 && f.AttackTick > _bannerHitSeen[1 - f.Team] && f.AttackTick > 0)
                {
                    _bannerHitSeen[1 - f.Team] = f.AttackTick;
                    if (_sim.Tick - f.AttackTick < 3) HitSplat.Spawn(_banner[1 - f.Team] + Vector3.up * 3f, f.AttackDmg, false);
                }
            }
        }
    }
}
