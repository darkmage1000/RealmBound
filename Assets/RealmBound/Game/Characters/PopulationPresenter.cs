using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Render;
using RealmBound.Game.World;
using UnityEngine;
using UnityEngine.AI;
using RealmBound.Game.App;
using RealmBound.Game.Audio;

namespace RealmBound.Game.Characters
{
    /// <summary>
    /// Simulation tier manager: adventurers and monsters near the player (in the player's world) are materialised
    /// as animated characters and stepped per swing by the simulation; everyone else stays abstract.
    /// </summary>
    public class PopulationPresenter : MonoBehaviour
    {
        Simulation _sim; WorldLayout _L; Transform _player;
        public float Radius = 85f;
        public int MaxAdventurers = 120;
        public int MaxMonsters = 60;
        /// <summary>New people built per frame. A crowd logging on (or a town coming into view) would otherwise build
        /// dozens of characters in one frame and stutter; the nearest come first and the rest follow over the next frames.</summary>
        public int NewPerFrame = 4;
        readonly Dictionary<int, AdventurerView> _views = new Dictionary<int, AdventurerView>();
        readonly Dictionary<string, MonsterView> _monsters = new Dictionary<string, MonsterView>();
        readonly Stack<AdventurerView> _pool = new Stack<AdventurerView>();
        float _nextScan;
        public int RenderedCount => _views.Count;
        public IEnumerable<AdventurerView> Views => _views.Values;
        public System.Func<float> SimTime;

        public FieldGate FarmGate { get; private set; }

        public void Init(Simulation sim, WorldLayout layout, Transform player, FieldGate farmGate)
        {
            _sim = sim; _L = layout; _player = player;
            FarmGate = farmGate;
            _sim.Actions.InAttackReach = InAttackReach;
            _sim.Chat.OnMessage += OnChat;
            _sim.OnEvent += OnSimEvent;
            if (ChatVoice.I != null) ChatVoice.I.Released += OnVoiceReleased;
        }

        /// <summary>Sparks round anyone in sight who gains a skill level (you included), so levelling shows on others too.</summary>
        void OnSimEvent(SimEvent e)
        {
            if (e.Type != SimEventType.LevelUp || !_sim.ById.TryGetValue(e.Actor, out var a) || _sim.Human == null || a.World != _sim.Human.World) return;
            var who = Fighter(a);
            if (!who || (_player && (who.position - _player.position).sqrMagnitude > Radius * Radius)) return;
            LevelSparks.Burst(who, _sim.Db.Skills.TryGetValue(e.Skill ?? "", out var sk) ? MeshKit.Hex(sk.Color) : Color.white);
        }

        void OnDestroy()
        {
            if (_sim == null) return;
            _sim.Chat.OnMessage -= OnChat;
            _sim.OnEvent -= OnSimEvent;
            if (ChatVoice.I != null) ChatVoice.I.Released -= OnVoiceReleased;
            if (_sim.Actions.InAttackReach == InAttackReach) _sim.Actions.InAttackReach = null;
        }

        internal Transform Fighter(Adventurer a) => a.IsHuman ? _player : ViewOf(a.Id)?.transform;

        bool InAttackReach(Adventurer a, CombatStyle style)
        {
            var monster = FoeView(a);
            var fighter = Fighter(a);
            if (!monster || !fighter) return !a.IsHuman;
            return monster.InReach(fighter.position, style);
        }

        void OnChat(ChatMessage m)
        {
            // a line being reworded on the device pops up over their head once it's ready, in its final words
            if (ChatVoice.Hold(m, _sim, _sim.Human)) return;
            Bubble(m);
        }

        void OnVoiceReleased(ChatMessage m) => Bubble(m);

        void Bubble(ChatMessage m)
        {
            if (m.From >= 0 && _views.TryGetValue(m.From, out var v) && (m.Channel == ChatChannel.Local || m.Channel == ChatChannel.World))
                v.Say(ChatVoice.TextOf(m));
        }

        public AdventurerView ViewOf(int id) => _views.TryGetValue(id, out var v) ? v : null;
        public IEnumerable<MonsterView> MonstersNear(Vector3 p, float r)
        {
            foreach (var mv in _monsters.Values)
                if (mv != null && (mv.transform.position - p).sqrMagnitude < r * r) yield return mv;
        }

        public MonsterView MonsterAt(string loc, string mon, int idx) => _monsters.TryGetValue(Simulation.MonsterKey(1, loc, mon, idx), out var v) ? v : null;

        void Update()
        {
            if (_sim == null || _player == null) return;
            if (Time.time >= _nextScan) { _nextScan = Time.time + 0.5f; Scan(); }
        }

        void Scan()
        {
            var h = _sim.Human;
            int world = h?.World ?? 1;
            var p = _player.position;
            // ---- adventurers ----
            var want = new List<(Adventurer a, float d)>();
            foreach (var a in _sim.State.Adventurers)
            {
                if (a.IsHuman || !a.Online || a.World != world || a.Delve != null) continue;   // delvers are underground
                var pos = EstimatePos(a);
                float d = (pos - p).sqrMagnitude;
                if (d < Radius * Radius) want.Add((a, d));
            }
            var nearest = want.OrderBy(x => x.d).Take(MaxAdventurers).Select(x => x.a.Id).ToList();
            var keep = new HashSet<int>(nearest);
            foreach (var id in _views.Keys.ToList())
                if (!keep.Contains(id)) { var v = _views[id]; _views.Remove(id); _sim.Materialized.Remove(id); v.Release(); _pool.Push(v); }
            int built = 0;
            foreach (var id in nearest)
            {
                if (_views.ContainsKey(id)) continue;
                if (built++ >= NewPerFrame) { _nextScan = Time.time; break; }   // more to show: carry on next frame
                var a = _sim.ById[id];
                var v = _pool.Count > 0 ? _pool.Pop() : new GameObject("adventurer").AddComponent<AdventurerView>();
                v.transform.SetParent(transform, false);
                v.Bind(_sim, _L, a, this);
                v.transform.position = EstimatePos(a);
                _views[id] = v;
                _sim.Materialized.Add(id);
            }
            // ---- monsters ----
            var wantM = new HashSet<string>();
            foreach (var l in _sim.Db.LocationList)
            {
                if (l.Monsters.Count == 0) continue;
                var at = l.Underground && _L.Below.TryGetValue(l.Id, out var below) ? new Vector3(below.x, p.y, below.z) : new Vector3(l.X, p.y, l.Z);   // a hold's giants live down in its hall
                float reach = Radius + (l.Underground ? WorldLayout.HallHalf : l.Radius);
                if ((at - p).sqrMagnitude > reach * reach) continue;
                foreach (var mp in l.Monsters)
                    for (int i = 0; i < mp.Count && wantM.Count < MaxMonsters; i++)
                    {
                        var key = Simulation.MonsterKey(world, l.Id, mp.Monster, i);
                        wantM.Add(key);
                        if (!_monsters.ContainsKey(key))
                        {
                            var mv = new GameObject("monster").AddComponent<MonsterView>();
                            mv.transform.SetParent(transform, false);
                            mv.Bind(_sim, _L, world, l.Id, _sim.Db.Monsters[mp.Monster], i, this);
                            _monsters[key] = mv;
                        }
                    }
            }
            foreach (var k in _monsters.Keys.ToList()) if (!wantM.Contains(k)) { Destroy(_monsters[k].gameObject); _monsters.Remove(k); }
        }

        public MonsterView FindMonster(int world, string loc, string mon, int idx) => _monsters.TryGetValue(Simulation.MonsterKey(world, loc, mon, idx), out var v) ? v : null;

        /// <summary>The monster you rob when you work this thieving node here (a city guard on patrol), if it's in view.</summary>
        public MonsterView Mark(int world, string loc, string node, int idx)
        {
            var md = PickpocketMonster(_sim.Db, loc, node);
            return md == null ? null : FindMonster(world, loc, md.Id, idx);
        }

        /// <summary>The monster placed here that this node robs (its Pickpocket), or null.</summary>
        public static MonsterDef PickpocketMonster(ContentDb db, string loc, string node)
        {
            if (!db.Locations.TryGetValue(loc, out var l)) return null;
            foreach (var mp in l.Monsters) if (db.Monsters.TryGetValue(mp.Monster, out var md) && md.Pickpocket == node) return md;
            return null;
        }

        /// <summary>Is anyone in view (or the player) picking this monster's pocket right now? It stops walking its beat while they do.</summary>
        public bool BeingRobbed(int world, string loc, string node, int idx)
        {
            bool Robbing(Adventurer a) => a.World == world && a.Action.Kind == ActionKind.Gather && a.Action.Target == node && a.Action.NodeIndex == idx && a.Action.Location == loc;
            if (_sim.Human != null && Robbing(_sim.Human)) return true;
            foreach (var v in _views.Values) if (v.A != null && Robbing(v.A)) return true;
            return false;
        }

        /// <summary>The monster this adventurer is fighting (a dungeon monster when the player is delving).</summary>
        public MonsterView FoeView(Adventurer a)
        {
            var act = a.Action;
            if (Delving.IsDelve(act)) return a.IsHuman && World.DungeonView.I != null ? World.DungeonView.I.Foe(act.NodeIndex) : null;
            return FindMonster(a.World, act.Location, act.Target, act.NodeIndex);
        }

        public float Now => SimTime != null ? SimTime() : _sim.Tick;

        /// <summary>A minigame field that places its own fighters (Banner Clash): where they stand, what they face, their last swing.</summary>
        public interface IFieldPlacer { bool Place(Adventurer a, out Vector3 stand, out Vector3 face, out long swingTick, out bool down); }
        public static IFieldPlacer Field;

        /// <summary>Is this adventurer crossing on a ferry right now (in the boat)?</summary>
        public bool OnFerry(Adventurer a)
        {
            var act = a.Action;
            if (act.Kind != ActionKind.Travel || act.Route == null || act.EndTick <= act.StartTick) return false;
            _L.AlongRoute(act.Route, (Now - act.StartTick) / (act.EndTick - act.StartTick), a.Id, out bool ferry);
            return ferry;
        }

        /// <summary>Where the simulation says this adventurer is right now.</summary>
        public Vector3 EstimatePos(Adventurer a)
        {
            if (Field != null && Field.Place(a, out var stand, out _, out _, out _)) return stand;
            var act = a.Action;
            if (act.Kind == ActionKind.Travel && act.Route != null && act.EndTick > act.StartTick)
            {
                float t = (Now - act.StartTick) / (act.EndTick - act.StartTick);
                return _L.AlongRoute(act.Route, t, a.Id);
            }
            if (a.Location == null) return _L.Center(_sim.Db.SpawnLocation);
            var c = _L.Center(a.Location);
            switch (act.Kind)
            {
                case ActionKind.Gather:
                    if (act.NodeIndex >= 0)
                    {
                        var mark = Mark(a.World, act.Location, act.Target, act.NodeIndex);   // a patrolling guard: stand by them, wherever they stopped
                        if (mark) return _L.WorkSpot(mark.transform.position, c, a.Id, 1.1f);
                        return _L.WorkSpot(_L.NodePos(act.Location, act.Target, act.NodeIndex), c, a.Id, ActivityAnim.WorkDistance(_sim.Db.Nodes[act.Target]));
                    }
                    break;
                case ActionKind.Fight:
                    if (act.NodeIndex >= 0)
                    {
                        var style = GameRules.StyleOf(_sim.Db, a);
                        var monster = FindMonster(a.World, act.Location, act.Target, act.NodeIndex);
                        var fighter = Fighter(a);
                        if (style != CombatStyle.Melee && monster && fighter && monster.InReach(fighter.position, style)) return fighter.position;
                        var mpos = monster ? monster.transform.position : _L.MonsterHome(act.Location, act.Target, act.NodeIndex);
                        return _L.WorkSpot(mpos, c, a.Id, style == CombatStyle.Melee ? (monster ? monster.MeleeStand : ActivityAnim.MeleeStand(_sim.Db.Monsters[act.Target], false)) : WorldLayout.DistanceAttackReach - 0.25f);
                    }
                    break;
                case ActionKind.Craft:
                    var rc = _sim.Db.Recipes[act.Target];
                    if (rc.Station != "none") return _L.WorkSpot(_L.StationPos(act.Location, rc.Station), c, a.Id, ActivityAnim.StationDistance(rc.Station));
                    break;
            }
            return _L.IdleSpot(a.Location, a.Id);
        }
    }

    public class AdventurerView : MonoBehaviour
    {
        Simulation _sim; WorldLayout _L; PopulationPresenter _P;
        public Adventurer A;
        CharacterRig _rig;
        TextMesh _name, _bubble;
        float _bubbleUntil;
        string _gearSig;
        long _lastAttack; int _lastDone;
        Vector3 _vel;
        Interactable _it;
        NavMeshAgent _fieldWalker;
        float _nextPath, _nextWaterCheck;
        bool _wet;
        CompanionView _companions;

        /// <summary>Adventurers on screen right now (doors check who's walking through).</summary>
        public static readonly HashSet<AdventurerView> Active = new HashSet<AdventurerView>();
        void OnDisable() => Active.Remove(this);
        void OnEnable() => Active.Add(this);

        public void Bind(Simulation sim, WorldLayout layout, Adventurer a, PopulationPresenter p)
        {
            if (_companions == null) _companions = CompanionView.Attach(sim, a, transform); else _companions.Rebind(a);
            _sim = sim; _L = layout; A = a; _P = p;
            gameObject.SetActive(true);
            name = a.Name;
            if (_rig != null) Destroy(_rig.gameObject);
            _rig = CharacterRig.Build(transform, a.Look, "rig");
            _gearSig = null;
            if (_name == null)
            {
                _name = WorldBuilder.Label("", Vector3.zero, 0.45f, transform, new Color(1f, 1f, 1f));
                _bubble = WorldBuilder.Label("", Vector3.zero, 0.55f, transform, new Color(1f, 1f, 0.2f));
                var cc = gameObject.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 1, 0); cc.height = 2; cc.radius = 0.4f;
                _it = gameObject.AddComponent<Interactable>(); _it.Kind = InteractKind.Adventurer; _it.Reach = 2f;
            }
            _it.AdventurerId = a.Id; _it.Label = a.Name;
            _name.text = $"{a.Name} <color=#7fd0ff>(lvl {a.CombatLevel})</color>";
            _name.richText = true;
            _bubble.text = "";
            _lastAttack = a.Action.LastAttackTick;
        }

        public void Release()
        {
            if (_fieldWalker != null) _fieldWalker.enabled = false;
            SetBoat(false);
            gameObject.SetActive(false);
        }

        public void Say(string text)
        {
            _bubble.text = text.Length > 60 ? text.Substring(0, 57) + "..." : text;
            _bubbleUntil = Time.time + 4.5f;
        }

        void Update()
        {
            if (A == null || _rig == null) return;
            var target = _P.EstimatePos(A);
            var pos = transform.position;
            float dist = Vector3.Distance(pos, target);
            float maxSpeed = A.Action.Kind == ActionKind.Travel ? 7.5f : 3f;
            Vector3 next;
            float moveSpeed = maxSpeed * (dist > 3 ? 1.6f : 1f);
            if (Time.time > _nextWaterCheck)
            {
                // a straight line through a stream or pond (inside a town, or catching up): walk round by the navmesh and its bridges instead
                _nextWaterCheck = Time.time + 0.5f;
                _wet = dist > 1f && dist <= 30f && !_P.OnFerry(A) && (_L.CrossesWater(pos, target) || _L.CrossesSolid(pos, target));   // or a fountain, stall or building
            }
            bool byNav = _P.FarmGate != null && _P.FarmGate.CrossesFence(pos, target) || dist <= 30f && _L.CrossesWalls(pos, target) || _wet;
            if (byNav)
                next = WalkByFence(pos, target, moveSpeed);   // fences, building walls and tower ramps: walk by the navmesh (gates, doors, stairs)
            else
            {
                if (_fieldWalker != null && _fieldWalker.enabled) _fieldWalker.enabled = false;
                next = dist > 30f ? target : Vector3.MoveTowards(pos, target, moveSpeed * Time.deltaTime);
                next.y = _L.StandHeight(next, dist > 30f ? target.y : pos.y);
            }
            // on a ferry crossing, out on the water: in a boat, not wading
            bool afloat = A.Action.Kind == ActionKind.Travel && _L.WaterAt(next.x, next.z) && _P.OnFerry(A);
            if (afloat) next.y = WorldLayout.WaterLevel + 0.2f;
            SetBoat(afloat);
            if (next.y < -0.3f) next.y = -0.3f;
            bool hide = TowerZone.Hides(next);   // up the tower, above the floor you're on
            if (_rig.gameObject.activeSelf == hide) { _rig.gameObject.SetActive(!hide); _name.gameObject.SetActive(!hide); _bubble.gameObject.SetActive(!hide); }
            var delta = next - pos; delta.y = 0;
            float speed = delta.magnitude / Mathf.Max(0.0001f, Time.deltaTime);
            _vel = Vector3.Lerp(_vel, delta / Mathf.Max(0.0001f, Time.deltaTime), 0.2f);
            transform.position = next;
            _rig.Speed = Mathf.Lerp(_rig.Speed, speed < 0.05f || afloat ? 0 : speed, 0.3f);   // in the boat they ride, not walk
            // facing
            Vector3 face = _vel.sqrMagnitude > 0.2f ? _vel : FaceTarget() - transform.position;
            face.y = 0;
            if (face.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), Time.deltaTime * 8f);
            Animate();
            if (_name != null)
            {
                _name.transform.localPosition = new Vector3(0, 2.25f * _rig.Scale, 0);
                _bubble.transform.localPosition = new Vector3(0, 2.6f * _rig.Scale, 0);
                if (Time.time > _bubbleUntil && _bubble.text.Length > 0) _bubble.text = "";
            }
            string sig = string.Join(",", A.Gear.Worn.Values) + A.CombatLevel;
            if (sig != _gearSig) { _gearSig = sig; _rig.ApplyGear(_sim.Db, A.Gear); _name.text = $"{A.Name} <color=#7fd0ff>(lvl {A.CombatLevel})</color>"; }
        }

        static Mesh _boatMesh;
        GameObject _boat;
        void SetBoat(bool on)
        {
            if (!on) { if (_boat && _boat.activeSelf) _boat.SetActive(false); return; }
            if (!_boat)
            {
                if (_boatMesh == null) { var bb = new MeshBuilder(); RealmProps.Boat(bb, MeshKit.Hex("#6a4a30"), false); _boatMesh = bb.Build("rowboat"); }
                _boat = MeshKit.Spawn("boat", _boatMesh, transform, transform.position, null, false);
                _boat.transform.localPosition = new Vector3(0, -0.37f, 0);
                _boat.transform.localRotation = Quaternion.identity;
                _boat.transform.localScale = Vector3.one * 0.6f;
            }
            if (!_boat.activeSelf) _boat.SetActive(true);
        }

        Vector3 WalkByFence(Vector3 pos, Vector3 target, float speed)
        {
            if (_fieldWalker == null || !_fieldWalker.enabled)
            {
                if (!NavMesh.SamplePosition(pos, out var start, 2f, NavMesh.AllAreas)) return pos;
                transform.position = start.position;
                if (_fieldWalker == null)
                {
                    _fieldWalker = gameObject.AddComponent<NavMeshAgent>();
                    _fieldWalker.radius = 0.35f;
                    _fieldWalker.updatePosition = false;
                    _fieldWalker.updateRotation = false;
                }
                _fieldWalker.enabled = true;
                _fieldWalker.Warp(start.position);
                _nextPath = 0;
            }
            _fieldWalker.speed = speed;
            if (Time.time >= _nextPath)
            {
                _nextPath = Time.time + 0.35f;
                var gate = _P.FarmGate;
                bool inside = gate != null && gate.Field.Contains(pos);
                if (gate != null && !gate.IsOpen && inside != gate.Field.Contains(target))
                {
                    var waitingSpot = gate.Entrance + (inside ? Vector3.right : Vector3.left) * 1.8f;
                    if ((pos - waitingSpot).sqrMagnitude > 1.3f || !gate.SetOpen(true, pos)) target = waitingSpot;
                }
                if (NavMesh.SamplePosition(target, out var end, 2.5f, NavMesh.AllAreas)) _fieldWalker.SetDestination(end.position);
            }
            return _fieldWalker.nextPosition;
        }

        Vector3 FaceTarget()
        {
            if (PopulationPresenter.Field != null && PopulationPresenter.Field.Place(A, out _, out var face, out _, out _)) return face;
            var act = A.Action;
            if (act.Kind == ActionKind.Gather && act.NodeIndex >= 0) return _L.NodePos(act.Location, act.Target, act.NodeIndex);
            if (act.Kind == ActionKind.Fight && act.NodeIndex >= 0)
            {
                var mv = _P.FindMonster(A.World, act.Location, act.Target, act.NodeIndex);
                return mv != null ? mv.transform.position : _L.MonsterHome(act.Location, act.Target, act.NodeIndex);
            }
            if (act.Kind == ActionKind.Craft)
            {
                var rc = _sim.Db.Recipes[act.Target];
                if (rc.Station != "none") return _L.StationPos(act.Location, rc.Station);
            }
            return transform.position + transform.forward;
        }

        void Animate()
        {
            var act = A.Action;
            var db = _sim.Db;
            RigAction ra = RigAction.Idle; string tool = null; Color toolCol = Color.gray;
            bool arrived = _rig.Speed < 0.3f;
            switch (act.Kind)
            {
                case ActionKind.Gather:
                    if (!arrived || act.NodeIndex < 0) break;
                    var nd = db.Nodes[act.Target];
                    var t = GameRules.CarriedTool(db, A, nd.ToolType);
                    toolCol = t != null ? MeshKit.Hex(t.Color) : Color.gray;
                    ra = ActivityAnim.ForNode(nd, out tool, out bool laps);
                    if (laps) _rig.Speed = 5f;
                    _rig.ActionRate = 1f / (nd.AttemptTicks * Simulation.TickSeconds);
                    if (act.Done != _lastDone) { if (act.Done > _lastDone && (_lastDone != 0 || act.Done == 1)) Sfx.World(SoundOf.Node(nd), transform.position); _lastDone = act.Done; }
                    break;
                case ActionKind.Craft:
                    if (!arrived) break;
                    var rc = db.Recipes[act.Target];
                    ra = ActivityAnim.ForRecipe(rc, out tool);
                    if (tool != null) toolCol = MeshKit.Hex(tool == "hammer" ? "#7f8c8d" : "#bdc3c7");
                    _rig.ActionRate = 1f / (rc.Ticks * Simulation.TickSeconds);
                    if (act.Done != _lastDone) { if (act.Done > _lastDone && (_lastDone != 0 || act.Done == 1)) Sfx.World(SoundOf.Recipe(rc), transform.position); _lastDone = act.Done; }
                    break;
                case ActionKind.Fight:
                    if (act.NodeIndex < 0) break;
                    var style = GameRules.StyleOf(db, A);
                    ra = style == CombatStyle.Ranged ? RigAction.Ranged : style == CombatStyle.Magic ? RigAction.Cast : RigAction.Melee;
                    if (act.LastAttackTick != 0 && act.LastAttackTick != _lastAttack)
                    {
                        _lastAttack = act.LastAttackTick;
                        _rig.Strike();
                        Sfx.World(SoundOf.Strike(style, act.Price), transform.position);
                        var mv = _P.FindMonster(A.World, act.Location, act.Target, act.NodeIndex);
                        if (mv != null) { mv.TakeHit(act.Price); if (style != CombatStyle.Melee) Projectile.Fire(transform.position + Vector3.up * 1.4f, mv.transform.position + Vector3.up, style == CombatStyle.Magic ? MeshKit.Hex("#9ad0ff") : MeshKit.Hex("#c8a165")); }
                    }
                    break;
                case ActionKind.Socialize:
                    if (arrived && (A.Id + (int)Time.time / 6) % 9 == 0) ra = RigAction.Wave;
                    break;
                case ActionKind.Idle:
                    if (arrived && act.Reason.StartsWith("resting")) ra = RigAction.Sit;
                    if (PopulationPresenter.Field != null && PopulationPresenter.Field.Place(A, out _, out var face, out long swing, out bool down))
                    {
                        if (down) { ra = RigAction.Sit; break; }
                        if (!arrived) break;
                        var cs = GameRules.StyleOf(db, A);
                        ra = cs == CombatStyle.Ranged ? RigAction.Ranged : cs == CombatStyle.Magic ? RigAction.Cast : RigAction.Melee;
                        if (swing != 0 && swing != _lastAttack)
                        {
                            _lastAttack = swing;
                            _rig.Strike();
                            Sfx.World(SoundOf.Strike(cs, 1), transform.position, 0.6f);
                            if (cs != CombatStyle.Melee) Projectile.Fire(transform.position + Vector3.up * 1.4f, face + Vector3.up, cs == CombatStyle.Magic ? MeshKit.Hex("#9ad0ff") : MeshKit.Hex("#c8a165"));
                        }
                    }
                    break;
            }
            _rig.Action = ra;
            _rig.ShowTool(tool, toolCol);
        }
    }

    public class MonsterView : MonoBehaviour
    {
        Simulation _sim; WorldLayout _L; PopulationPresenter _P;
        int _world; string _loc; MonsterDef _def; int _idx;
        public MonsterDef Def => _def;
        MonoBehaviour _rig; Vector3 _home, _wander; float _nextWander;
        NavMeshAgent _walker;
        float _meleeReach, _nextPath;
        /// <summary>How far from this monster's centre a melee fighter stands.</summary>
        public float MeleeStand { get; private set; } = 1.5f;
        bool _wasDead;
        long _lastAttack; Transform _hpBar, _hpFill; float _hpShowUntil;
        bool _delve;                       // one of the player's dungeon monsters (index into their DelveRun)
        int _beat = -1; float _nextRobCheck; bool _robbed;

        /// <summary>A guard's beat: a ring of posts round the plaza, each guard starting at its own post; it pauses at every other one to look about.</summary>
        void Patrol()
        {
            if (!_walker || !_walker.isOnNavMesh) return;
            const int posts = 8;
            var l = _sim.Db.Locations[_loc];
            if (_beat < 0) { _beat = _idx * 3 % posts; _nextWander = 0; }
            if (_walker.pathPending || Time.time < _nextWander) return;
            bool arrived = !_walker.hasPath || _walker.remainingDistance < 0.8f;
            if (!arrived) return;
            if (_nextWander > 0 && _beat % 2 == 0 && _wander != Vector3.zero) { _wander = Vector3.zero; _nextWander = Time.time + Random.Range(2f, 4f); return; }   // a look about
            _beat = (_beat + (_idx % 2 == 0 ? 1 : posts - 1)) % posts;   // half walk the ring one way, half the other
            float ang = _beat * Mathf.PI * 2 / posts + _idx * 0.35f;
            float r = Mathf.Max(4f, l.Radius * 0.78f);
            var target = _L.Ground(l.X + Mathf.Cos(ang) * r, l.Z + Mathf.Sin(ang) * r);
            _wander = target; _nextWander = Time.time + 0.5f; _nextPath = 0;
            WalkToward(target, 1.5f);
        }

        public void Bind(Simulation sim, WorldLayout layout, int world, string loc, MonsterDef def, int idx, PopulationPresenter p)
        {
            _sim = sim; _L = layout; _world = world; _loc = loc; _def = def; _idx = idx; _P = p;
            Setup(_L.MonsterHome(loc, def.Id, idx), false);
        }

        public void BindDelve(Simulation sim, WorldLayout layout, PopulationPresenter p, string loc, MonsterDef def, int foe, Vector3 pos, bool boss)
        {
            _sim = sim; _L = layout; _world = sim.Human.World; _loc = loc; _def = def; _idx = foe; _P = p; _delve = true;
            Setup(pos, boss);
        }

        void Setup(Vector3 home, bool boss)
        {
            var def = _def;
            name = def.Name;
            _home = home;
            transform.position = _home; _wander = _home;
            TryAttachWalker();
            string tint = null;
            if (!_delve && _sim.Db.Locations.TryGetValue(_loc ?? "", out var here)) tint = here.Monsters.FirstOrDefault(m => m.Monster == def.Id)?.Tint;
            _rig = CreatureRig.BuildMonster(transform, def, tint);
            if (boss) foreach (Transform t in transform) t.localScale *= 1.35f;
            var cc = gameObject.AddComponent<CapsuleCollider>(); cc.center = new Vector3(0, 0.9f * def.Scale, 0); cc.height = 1.8f * def.Scale; cc.radius = 0.5f * def.Scale;
            var it = gameObject.AddComponent<Interactable>();
            it.Kind = InteractKind.Monster; it.Location = _loc; it.Id = def.Id; it.Index = _idx; it.Reach = (1.6f + def.Scale * 0.5f) * (boss ? 1.3f : 1f);
            MeleeStand = ActivityAnim.MeleeStand(def, boss);
            _meleeReach = MeleeStand + 0.45f;   // close enough for a swing to land (see ActivityAnim.MeleeStand)
            it.Label = $"{(boss ? "Boss: " : "")}{def.Name} (level {ContentDb.CombatLevelOf(def)})";
            var bar = new GameObject("hp"); bar.transform.SetParent(transform, false); bar.transform.localPosition = new Vector3(0, 2.2f * def.Scale + 0.3f, 0);
            bar.AddComponent<World.Billboard>();
            _hpBar = MeshKit.Part("bg", bar.transform, MeshKit.Box(new Color(0.7f, 0.1f, 0.1f)), Vector3.zero, new Vector3(0.9f, 0.1f, 0.02f)).transform;
            _hpFill = MeshKit.Part("fill", bar.transform, MeshKit.Box(new Color(0.2f, 0.85f, 0.2f)), new Vector3(0, 0, -0.012f), new Vector3(0.9f, 0.1f, 0.02f)).transform;
            bar.SetActive(false);
        }

        float _nextWalkerTry;
        /// <summary>Monsters walk on the NavMesh. Right after logging in, far ground may still be baking; try again shortly.</summary>
        void TryAttachWalker()
        {
            if (_walker) return;
            _nextWalkerTry = Time.time + 1.5f;
            if (!NavMesh.SamplePosition(_home, out var spawn, 6f, NavMesh.AllAreas)) return;
            _home = spawn.position; transform.position = _home; _wander = _home;
            _walker = gameObject.AddComponent<NavMeshAgent>();
            _walker.radius = 0.35f * _def.Scale;
            _walker.updateRotation = false;
        }

        public void TakeHit(int dmg)
        {
            _hpShowUntil = Time.time + 5f;
            HitSplat.Spawn(transform.position + Vector3.up * (1.6f * _def.Scale), dmg, false);
        }

        public bool InReach(Vector3 fighter, CombatStyle style)
        {
            float reach = style == CombatStyle.Melee ? _meleeReach : WorldLayout.DistanceAttackReach;
            if ((fighter - transform.position).sqrMagnitude > reach * reach) return false;
            if (TowerZone.FloorsApart(fighter, transform.position)) return false;   // a tower floor between you: no shot through it
            if (style != CombatStyle.Melee) return true;
            return _walker && _walker.isOnNavMesh && !NavMesh.Raycast(transform.position, fighter, out _, NavMesh.AllAreas);
        }

        void WalkToward(Vector3 destination, float speed)
        {
            if (!_walker || !_walker.isOnNavMesh || Time.time < _nextPath) return;
            _nextPath = Time.time + 0.4f;
            _walker.speed = speed;
            if (NavMesh.SamplePosition(destination, out var end, 1.5f, NavMesh.AllAreas)) _walker.SetDestination(end.position);
        }

        void Stand()
        {
            if (_walker && _walker.isOnNavMesh && (_walker.hasPath || _walker.pathPending)) _walker.ResetPath();
            _nextPath = 0;
        }

        void Update()
        {
            if (_sim == null) return;
            if (!_walker && Time.time > _nextWalkerTry) TryAttachWalker();
            MonsterInstance mi; bool dead; int maxHp = _def.Hitpoints;
            Adventurer attacker = null;
            if (_delve)
            {
                var run = _sim.Human?.Delve;
                if (run == null || _idx >= run.Foes.Count) return;
                var f = run.Foes[_idx];
                mi = f.M; dead = f.Dead; maxHp = f.MaxHp;
                var ha = _sim.Human.Action;
                if (ha.Kind == ActionKind.Fight && Delving.IsDelve(ha) && ha.NodeIndex == _idx) attacker = _sim.Human;
            }
            else
            {
                mi = _sim.Monster(_world, _loc, _def.Id, _idx);
                dead = mi.RespawnTick > _sim.Tick;
            }
            if (!_delve && mi.EngagedBy >= 0 && _sim.ById.TryGetValue(mi.EngagedBy, out var at) && at.Online && at.World == _world && at.Action.Kind == ActionKind.Fight && at.Action.NodeIndex == _idx && at.Action.Target == _def.Id && at.Action.Location == _loc)
                attacker = at;
            // fought together by a party: it faces its tank (whoever swung first) rather than flicking between them
            if (!_delve && attacker != null && mi.Tank >= 0 && mi.Tank != attacker.Id)
            {
                var tank = Raids.TankOf(_sim, mi, _world, _loc, _def.Id, _idx);
                if (tank != null) attacker = tank;
            }
            var human = _rig as CharacterRig; var creature = _rig as CreatureRig;
            if (human) { human.Action = dead ? RigAction.Dead : attacker != null ? RigAction.Melee : RigAction.Idle; }
            if (creature) creature.Dead = dead;
            if (dead)
            {
                if (!_wasDead) Stand();
                _wasDead = true;
                _hpBar.parent.gameObject.SetActive(false);
                if (_delve || _sim.Tick - (mi.RespawnTick - _def.RespawnTicks) > 4) { foreach (Transform t in transform) if (t.name != "hp") t.gameObject.SetActive(false); }
                return;
            }
            if (_wasDead)
            {
                if (_walker && _walker.isOnNavMesh) _walker.Warp(_home);
                _wasDead = false;
                _nextWander = 0;
            }
            bool hidden = TowerZone.Hides(transform.position);
            foreach (Transform t in transform) if (t.name != "hp" && t.gameObject.activeSelf == hidden) t.gameObject.SetActive(!hidden);
            var fighter = attacker == null ? null : _P.Fighter(attacker);
            if (fighter)
            {
                var ap = fighter.position;
                var dir = ap - transform.position; dir.y = 0;
                if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 8);
                if (!InReach(ap, _def.AttackStyle)) WalkToward(ap, 3.5f);
                else Stand();
                _nextWander = 0;
                if (attacker.Action.LastMonsterAttackTick != 0 && attacker.Action.LastMonsterAttackTick != _lastAttack)
                {
                    _lastAttack = attacker.Action.LastMonsterAttackTick;
                    if (human) human.Strike(); if (creature) creature.Strike();
                    HitSplat.Spawn(ap + Vector3.up * 1.8f, attacker.Action.MonsterHp, true);
                    // the blow lands on the player (heard close) or on someone near them; now and then the monster cries out
                    if (attacker == _sim.Human) Sfx.Play("hurt", 0.55f); else Sfx.World("hurt", ap, 0.7f);
                    if (Random.value < 0.3f) Sfx.World(SoundOf.Voice(_def), transform.position, 0.9f);
                }
                _hpShowUntil = Time.time + 3f;
            }
            else if (!_delve && _def.Patrol)
            {
                if (_def.Pickpocket != null && Time.time > _nextRobCheck) { _nextRobCheck = Time.time + 0.4f; _robbed = _P.BeingRobbed(_world, _loc, _def.Pickpocket, _idx); }
                if (_robbed) { Stand(); _nextWander = 0; }
                else Patrol();
                var d = _walker ? _walker.velocity : Vector3.zero; d.y = 0;
                if (d.sqrMagnitude > 0.04f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Time.deltaTime * 4);
            }
            else
            {
                if (Time.time > _nextWander)
                {
                    _nextWander = Time.time + Random.Range(3f, 8f);
                    var r = Random.insideUnitCircle * 3f;
                    bool raised = _home.y > _L.Sample(_home.x, _home.z) + 1f;   // a tower floor
                    _wander = _delve || raised ? _home + new Vector3(r.x, 0, r.y) : _L.Ground(_home.x + r.x, _home.z + r.y);
                    if (!_delve && _P.FarmGate != null && _P.FarmGate.Location == _loc)
                    {
                        var paddock = _P.FarmGate.Field;
                        paddock.Expand(-1.5f);
                        _wander = paddock.ClosestPoint(_wander);
                    }
                    _nextPath = 0;
                    WalkToward(_wander, 1.2f);
                }
                var d = _walker ? _walker.velocity : Vector3.zero; d.y = 0;
                if (d.sqrMagnitude > 0.04f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Time.deltaTime * 4);
            }
            float spd = _walker ? _walker.velocity.magnitude : 0f;
            if (human) human.Speed = spd; if (creature) creature.Speed = spd;
            bool show = Time.time < _hpShowUntil;
            _hpBar.parent.gameObject.SetActive(show);
            if (show)
            {
                float f = Mathf.Clamp01(mi.Hp / (float)maxHp);
                _hpFill.localScale = new Vector3(0.9f * f, 0.1f, 0.02f);
                _hpFill.localPosition = new Vector3(-0.45f * (1 - f), 0, -0.012f);
            }
        }
    }

    /// <summary>Where the player's character stands (for monsters fighting the human).</summary>
    public static class PlayerAnchor { public static Vector3? Position; }

    public class HitSplat : MonoBehaviour
    {
        TextMesh _t; float _life;
        public static void Spawn(Vector3 pos, int dmg, bool onPlayer)
        {
            var go = new GameObject("hitsplat");
            go.transform.position = pos + Random.insideUnitSphere * 0.2f;
            var hs = go.AddComponent<HitSplat>();
            hs._t = World.WorldBuilder.Label(dmg.ToString(), go.transform.position, 0.8f, go.transform, dmg > 0 ? new Color(1f, 0.25f, 0.2f) : new Color(0.4f, 0.6f, 1f));
            hs._t.fontStyle = FontStyle.Bold;
        }
        void Update()
        {
            _life += Time.deltaTime;
            transform.position += Vector3.up * Time.deltaTime * 0.8f;
            if (_life > 1.1f) Destroy(gameObject);
        }
    }

    public class Projectile : MonoBehaviour
    {
        Vector3 _a, _b; float _t;
        public static void Fire(Vector3 from, Vector3 to, Color c)
        {
            var go = MeshKit.Spawn("projectile", MeshKit.Ball(c, 4, 6), null, from, MeshKit.Glow(c * 0.6f), false);
            go.transform.localScale = Vector3.one * 0.18f;
            var p = go.AddComponent<Projectile>(); p._a = from; p._b = to;
        }
        void Update()
        {
            _t += Time.deltaTime * 3f;
            transform.position = Vector3.Lerp(_a, _b, _t) + Vector3.up * Mathf.Sin(_t * Mathf.PI) * 0.6f;
            if (_t >= 1) Destroy(gameObject);
        }
    }
}
