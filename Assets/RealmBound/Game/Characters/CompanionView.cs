using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.Characters
{
    /// <summary>
    /// Shows an adventurer's Summoning familiar and Necromancy thrall: they trot after their owner and, during a fight,
    /// stand beside the monster and swing whenever the simulation says they did (CompanionState.LastHitTick).
    /// </summary>
    public class CompanionView : MonoBehaviour
    {
        Simulation _sim; Adventurer _a; Transform _owner; PopulationPresenter _pres;
        readonly Slot[] _slots = { new Slot(), new Slot() };

        class Slot
        {
            public string Item; public GameObject Go; public MonoBehaviour Rig; public long LastHit; public Vector3 Prev; public bool Ranged;
        }

        public static CompanionView Attach(Simulation sim, Adventurer a, Transform owner)
        {
            var go = new GameObject("companions:" + a.Name);
            var v = go.AddComponent<CompanionView>();
            v._sim = sim; v._a = a; v._owner = owner;
            return v;
        }

        public void Rebind(Adventurer a) { _a = a; foreach (var s in _slots) Clear(s); }

        void OnDestroy() { foreach (var s in _slots) Clear(s); }

        static void Clear(Slot s)
        {
            if (s.Go != null) Destroy(s.Go);
            s.Go = null; s.Rig = null; s.Item = null;
        }

        void Update()
        {
            if (_sim == null || _a == null || _owner == null) return;
            if (!_owner.gameObject.activeInHierarchy) { foreach (var s in _slots) if (s.Go) s.Go.SetActive(false); return; }
            if (_pres == null) _pres = FindFirstObjectByType<PopulationPresenter>();
            Tick(_slots[0], _a.Familiar, -1);
            Tick(_slots[1], _a.Thrall, 1);
        }

        void Tick(Slot s, CompanionState c, int side)
        {
            bool active = c != null && c.Active(_sim.Tick);
            if (!active) { if (s.Go != null) { Poof(s.Go.transform.position); Clear(s); } return; }
            if (s.Item != c.Item)
            {
                Clear(s);
                var d = _sim.Db.Item(c.Item);
                s.Item = c.Item;
                s.Go = new GameObject(d.Companion);
                s.Go.transform.position = _owner.position + _owner.right * side * 1.2f - _owner.forward;
                s.Rig = BuildModel(s.Go.transform, d.Companion);
                s.Ranged = d.Companion == "owl" || d.Companion == "hawk" || d.Companion == "lich";
                s.LastHit = c.LastHitTick;
                Poof(s.Go.transform.position);
            }
            s.Go.SetActive(true);

            // where to stand: beside the monster we're fighting, otherwise a step behind the owner
            MonsterView mv = null;
            var act = _a.Action;
            if (act.Kind == ActionKind.Fight && act.NodeIndex >= 0 && _pres != null) mv = _pres.FoeView(_a);
            Vector3 goal;
            Vector3 look;
            if (mv != null)
            {
                var toOwner = _owner.position - mv.transform.position; toOwner.y = 0;
                var side3 = Vector3.Cross(Vector3.up, toOwner.sqrMagnitude > 0.01f ? toOwner.normalized : Vector3.forward);
                goal = mv.transform.position + (toOwner.sqrMagnitude > 0.01f ? toOwner.normalized : Vector3.back) * (s.Ranged ? 3.5f : 1.3f) + side3 * side * 1.3f;
                look = mv.transform.position;
            }
            else
            {
                goal = _owner.position - _owner.forward * 1.4f + _owner.right * side * 1.1f;
                look = goal + _owner.forward;
            }
            goal.y = _owner.position.y;
            var t = s.Go.transform;
            var p = Vector3.MoveTowards(t.position, goal, Time.deltaTime * Mathf.Max(3f, (t.position - goal).magnitude * 2.5f));
            if ((p - goal).sqrMagnitude > 900f) p = goal;   // owner teleported
            float speed = (p - s.Prev).magnitude / Mathf.Max(0.001f, Time.deltaTime);
            s.Prev = p;
            t.position = p;
            var dir = look - t.position; dir.y = 0;
            if (dir.sqrMagnitude > 0.01f) t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 8f);
            if (s.Rig is CreatureRig cr) cr.Speed = speed;
            else if (s.Rig is CharacterRig ch) { ch.Speed = speed; ch.Action = mv != null ? (s.Ranged ? RigAction.Cast : RigAction.Melee) : RigAction.Idle; }

            if (c.LastHitTick != s.LastHit)
            {
                s.LastHit = c.LastHitTick;
                if (s.Rig is CreatureRig cr2) cr2.Strike(); else if (s.Rig is CharacterRig ch2) ch2.Strike();
                if (mv != null)
                {
                    if (s.Ranged) Projectile.Fire(t.position + Vector3.up, mv.transform.position + Vector3.up, MeshKit.Hex(_sim.Db.Item(c.Item).Color));
                    mv.TakeHit(c.LastHit);
                }
            }
        }

        static void Poof(Vector3 at)
        {
            for (int i = 0; i < 3; i++) Projectile.Fire(at + Vector3.up * 0.5f, at + Vector3.up * 1.6f + Random.insideUnitSphere, new Color(0.7f, 0.9f, 1f));
        }

        public static MonoBehaviour BuildModel(Transform parent, string kind)
        {
            switch (kind)
            {
                case "wolf": return CreatureRig.Build(parent, false, MeshKit.Hex("#9a9a9a"), 0.7f, "wolf");
                case "lynx": return CreatureRig.Build(parent, false, MeshKit.Hex("#c8b890"), 0.65f, "lynx-wolf");
                case "wyrm": return CreatureRig.Build(parent, false, MeshKit.Hex("#b0402a"), 0.9f, "wyrm-wolf");
                case "boar": return CreatureRig.Build(parent, false, MeshKit.Hex("#6a4a32"), 0.55f, "boar");
                case "owl": return CreatureRig.Build(parent, true, MeshKit.Hex("#a08a6a"), 0.8f, "owl");
                case "hawk": return CreatureRig.Build(parent, true, MeshKit.Hex("#7a5a3a"), 0.8f, "hawk");
            }
            var look = new Appearance { BodyType = kind == "ogre" || kind == "troll" ? 2 : 0, HairStyle = 0, Height = 1 };
            Color skin, shirt, pants; float scale = 0.85f;
            switch (kind)
            {
                case "ogre": skin = MeshKit.Hex("#7a8a4a"); shirt = MeshKit.Hex("#5a4a30"); pants = MeshKit.Hex("#4a3a26"); scale = 1.0f; break;
                case "troll": skin = MeshKit.Hex("#6a7a8a"); shirt = MeshKit.Hex("#4a5058"); pants = MeshKit.Hex("#3a4048"); scale = 1.1f; break;
                case "ghost": skin = MeshKit.Hex("#cfe6ff"); shirt = MeshKit.Hex("#b8d8f8"); pants = MeshKit.Hex("#a8c8e8"); break;
                case "lich": skin = MeshKit.Hex("#d8d0e8"); shirt = MeshKit.Hex("#3a2050"); pants = MeshKit.Hex("#2a1840"); break;
                default: skin = MeshKit.Hex("#e8e2d0"); shirt = MeshKit.Hex("#d8d2c0"); pants = MeshKit.Hex("#c8c2b0"); break;   // skeleton
            }
            var rig = CharacterRig.Build(parent, look, kind, skin, shirt, pants, scale);
            if (kind == "skeleton") rig.SetWeapon("sword", MeshKit.Hex("#7a8a8a"));
            if (kind == "ogre") rig.SetWeapon("hammer", MeshKit.Hex("#6b4a2f"));
            if (kind == "troll") rig.SetWeapon("battleaxe", MeshKit.Hex("#5a6068"));
            if (kind == "lich") { rig.SetWeapon("staff", MeshKit.Hex("#7a4aa0")); rig.SetHelm("cowl", MeshKit.Hex("#2a1840")); }
            return rig;
        }
    }
}
