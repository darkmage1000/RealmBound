using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Audio;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using RealmBound.Game.UI;
using RealmBound.Game.World;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace RealmBound.Game.Player
{
    /// <summary>
    /// The human's avatar. Click/tap to walk or interact, right-click/long-press for options, WASD/joystick to move.
    /// Every interaction becomes a request to the simulation (same rules as the AI).
    /// </summary>
    public class PlayerController : MonoBehaviour
    {
        Simulation _sim; WorldLayout _L; Hud _hud; Camera _cam;
        public CharacterRig Rig;
        NavMeshAgent _agent;
        Interactable _pending; Action _pendingAct;
        string _gearSig; int _deaths; long _lastAttack, _lastMonsterAttack; int _lastDone;
        float _pressStart; Vector2 _pressPos; bool _pressing, _longFired;
        public Vector2 JoystickInput;
        public string HoverText = "";
        TextMesh _nameTag;
        Adventurer H => _sim.Human;

        public void Init(Simulation sim, WorldLayout layout, Hud hud)
        {
            _sim = sim; _L = layout; _hud = hud; _cam = Camera.main;
            var spawn = _L.IdleSpot(H.Location ?? sim.Db.SpawnLocation, H.Id);
            if (NavMesh.SamplePosition(spawn, out var hit, 10, NavMesh.AllAreas)) spawn = hit.position;
            transform.position = spawn;
            Rig = CharacterRig.Build(transform, H.Look, "rig");
            _agent = gameObject.AddComponent<NavMeshAgent>();
            _agent.speed = 5.6f; _agent.acceleration = 40; _agent.angularSpeed = 900; _agent.radius = 0.35f; _agent.height = 1.8f; _agent.stoppingDistance = 0.1f;
            _agent.autoBraking = true;
            _nameTag = WorldBuilder.Label(H.Name, transform.position + Vector3.up * 2.3f, 0.45f, transform, new Color(0.6f, 1f, 0.6f));
            _deaths = H.Deaths;
        }

        static bool OverUi()
        {
            if (EventSystem.current == null) return false;
            if (Touchscreen.current != null)
                foreach (var t in Touchscreen.current.touches)
                    if (t.press.isPressed && EventSystem.current.IsPointerOverGameObject(t.touchId.ReadValue())) return true;
            return EventSystem.current.IsPointerOverGameObject();
        }

        bool Typing => EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null && EventSystem.current.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>() != null;

        void Update()
        {
            if (_sim == null || H == null) return;
            CameraRig.PointerOverUi = OverUi();
            HandlePointer();
            HandleKeys();
            CheckArrival();
            UpdateSimState();
            Animate();
            PlayerAnchor.Position = transform.position;
        }

        // ---------------- input ----------------
        void HandlePointer()
        {
            var pointer = Pointer.current;
            if (pointer == null) return;
            var pos = pointer.position.ReadValue();
            if (!CameraRig.PointerOverUi) Hover(pos);
            bool down = pointer.press.wasPressedThisFrame, up = pointer.press.wasReleasedThisFrame;
            var mouse = Mouse.current;
            bool touch = Touchscreen.current != null && pointer is Touchscreen;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame && !CameraRig.PointerOverUi) { OpenMenu(pos); return; }
            if (down && !CameraRig.PointerOverUi) { _pressing = true; _pressStart = Time.unscaledTime; _pressPos = pos; _longFired = false; }
            if (_pressing && !_longFired && touch && Time.unscaledTime - _pressStart > 0.55f && Vector2.Distance(pos, _pressPos) < 20)
            {
                _longFired = true; OpenMenu(pos);   // long-press = right click on touch
            }
            if (up && _pressing)
            {
                _pressing = false;
                if (_longFired || Vector2.Distance(pos, _pressPos) > 25 || Time.unscaledTime - _pressStart > 0.9f) return; // drag (camera) or long press
                if (CameraRig.PointerOverUi) return;
                _hud.CloseContextMenu();
                var opts = OptionsAt(pos, out _);
                if (opts.Count > 0) { opts[0].act(); Sfx.Play("click", 0.4f); }
            }
        }

        void OpenMenu(Vector2 screen)
        {
            var opts = OptionsAt(screen, out var title);
            opts.Add(("Cancel", () => { }));
            _hud.ShowContextMenu(screen, title, opts);
        }

        void HandleKeys()
        {
            var kb = Keyboard.current;
            Vector2 move = JoystickInput;
            if (kb != null && !Typing)
            {
                if (kb.wKey.isPressed) move.y += 1; if (kb.sKey.isPressed) move.y -= 1;
                if (kb.aKey.isPressed) move.x -= 1; if (kb.dKey.isPressed) move.x += 1;
            }
            if (move.sqrMagnitude > 0.01f && _agent.isOnNavMesh)
            {
                CancelPending(); if (_sim.Player.Busy) _sim.Player.Stop();
                _agent.ResetPath();
                var yaw = _cam.transform.eulerAngles.y;
                var dir = Quaternion.Euler(0, yaw, 0) * new Vector3(move.x, 0, move.y);
                dir = Vector3.ClampMagnitude(dir, 1);
                _agent.Move(dir * _agent.speed * Time.deltaTime);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 12);
            }
        }

        RaycastHit[] _hits = new RaycastHit[16];

        Interactable Pick(Vector2 screen, out Vector3 point)
        {
            point = default;
            var ray = _cam.ScreenPointToRay(screen);
            int n = Physics.RaycastNonAlloc(ray, _hits, 400f);
            Interactable best = null; float bd = float.MaxValue; Vector3 groundPt = default; bool ground = false;
            for (int i = 0; i < n; i++)
            {
                var it = _hits[i].collider.GetComponentInParent<Interactable>();
                if (it == null) continue;
                if (it.Kind == InteractKind.Ground) { if (_hits[i].distance < bd || !ground) { groundPt = _hits[i].point; ground = true; } continue; }
                if (it.Kind == InteractKind.Adventurer && it.AdventurerId == H.Id) continue;
                if (_hits[i].distance < bd) { bd = _hits[i].distance; best = it; point = _hits[i].point; }
            }
            if (best == null && ground) { point = groundPt; return null; }
            if (best == null && !ground)
            {
                // clicked on water or sky: walk toward the nearest walkable point on that ray
                var p = new Plane(Vector3.up, Vector3.zero);
                if (p.Raycast(ray, out float d)) point = ray.GetPoint(d);
            }
            return best;
        }

        void Hover(Vector2 screen)
        {
            var it = Pick(screen, out _);
            if (it == null) { HoverText = ""; return; }
            var o = Options(it);
            HoverText = o.Count > 0 ? $"{o[0].label}" + (o.Count > 1 ? $" <color=#{UiKit.Hex(UiKit.Dim)}>/ {o.Count - 1} more option{(o.Count > 2 ? "s" : "")}</color>" : "") : "";
        }

        List<(string label, Action act)> OptionsAt(Vector2 screen, out string title)
        {
            var it = Pick(screen, out var point);
            title = it != null ? it.Label : "Choose option";
            if (it == null)
            {
                var p = point;
                return new List<(string, Action)> { ("Walk here", () => WalkTo(p)) };
            }
            var list = Options(it);
            list.Add(("Walk here", () => WalkTo(point)));
            return list;
        }

        // ---------------- options per target ----------------
        public List<(string label, Action act)> Options(Interactable it)
        {
            var o = new List<(string, Action)>();
            var db = _sim.Db;
            switch (it.Kind)
            {
                case InteractKind.Node:
                    var nd = db.Nodes[it.Id];
                    string verb = nd.Skill == "mining" ? "Mine" : nd.Skill == "woodcutting" ? "Chop down" : nd.ToolType == "net" ? "Net" : nd.ToolType == "flyrod" ? "Lure" : nd.ToolType == "pot" ? "Cage" : "Harpoon";
                    o.Add(($"{verb} <color=#ffd060>{nd.Name}</color>", () => GoAndDo(it, () => { if (!_sim.Player.StartGather(it.Location, it.Id, it.Index)) _hud.Game(_sim.Player.Message); else _hud.Game(_sim.Player.Message); })));
                    o.Add(($"Examine <color=#ffd060>{nd.Name}</color>", () => _hud.Game($"{nd.Name}: {db.Skills[nd.Skill].Name} level {nd.Level}" + (nd.ToolType != null ? $", needs a {nd.ToolType}" : "") + (nd.Bait != null ? $" and {db.ItemName(nd.Bait).ToLower()}s" : "") + ".")));
                    break;
                case InteractKind.Monster:
                    var md = db.Monsters[it.Id];
                    o.Add(($"Attack <color=#ffff40>{md.Name}</color> <color=#80ff80>(level-{ContentDb.CombatLevelOf(md)})</color>", () => GoAndDo(it, () => { if (!_sim.Player.StartFight(it.Location, it.Id, it.Index)) _hud.Game(_sim.Player.Message); })));
                    o.Add(($"Examine <color=#ffff40>{md.Name}</color>", () => _hud.Game($"{md.Name}: {md.Hitpoints} life points, max hit {md.MaxHit}. Drops: {string.Join(", ", md.Always.Concat(md.Drops).Select(d => db.ItemName(d.Item)).Distinct().Take(6))}.")));
                    break;
                case InteractKind.Npc:
                    var npc = db.Npcs[it.Id];
                    o.Add(($"Talk-to <color=#ffff40>{npc.Name}</color>", () => GoAndDo(it, () => _hud.OpenDialogue(it.Id, it.Location))));
                    var shop = db.Shops.Values.FirstOrDefault(s => s.Location == it.Location);
                    if (shop != null) o.Add(($"Trade <color=#ffff40>{npc.Name}</color>", () => GoAndDo(it, () => _hud.OpenShop(shop.Id))));
                    break;
                case InteractKind.Shop:
                    o.Add(($"Trade <color=#ffff40>{it.Label}</color>", () => GoAndDo(it, () => _hud.OpenShop(it.Id))));
                    break;
                case InteractKind.Bank:
                    o.Add(("Bank <color=#ffff40>Bank booth</color>", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenBank(); })));
                    break;
                case InteractKind.Exchange:
                    o.Add(("Exchange <color=#ffff40>Tradehall clerk</color>", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenExchange(); })));
                    o.Add(("Bank <color=#ffff40>Tradehall clerk</color>", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenBank(); })));
                    break;
                case InteractKind.Station:
                    o.Add(($"Use <color=#ffd060>{it.Label}</color>", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenCraft(it.Id, it.Location, null); })));
                    break;
                case InteractKind.Adventurer:
                    if (_sim.ById.TryGetValue(it.AdventurerId, out var a))
                    {
                        string lbl = $"<color=#ffffff>{a.Name}</color> <color=#80ff80>(level-{a.CombatLevel})</color>";
                        o.Add(($"Inspect {lbl}", () => _hud.OpenInspect(a.Id)));
                        o.Add(($"Message {lbl}", () => _hud.StartPrivate(a.Id)));
                        o.Add(($"Add friend {lbl}", () => { _sim.Social.AddFriend(H, a); _hud.Game($"{a.Name} added to your friends list."); }));
                        o.Add(($"Follow {lbl}", () => _follow = a.Id));
                    }
                    break;
            }
            return o;
        }

        int _follow = -1;

        // ---------------- movement & arrival ----------------
        public void WalkTo(Vector3 p)
        {
            CancelPending(); _follow = -1;
            if (_sim.Player.Busy) _sim.Player.Stop();
            if (NavMesh.SamplePosition(p, out var hit, 6f, NavMesh.AllAreas)) { _agent.SetDestination(hit.position); _hud.ClickMarker(hit.position, false); }
        }

        void GoAndDo(Interactable it, Action act)
        {
            _follow = -1;
            if (_sim.Player.Busy) _sim.Player.Stop();
            _pending = it; _pendingAct = act;
            var target = it.Point;
            var flat = transform.position - target; flat.y = 0;
            var approach = target + (flat.sqrMagnitude > 0.01f ? flat.normalized : Vector3.forward) * Mathf.Max(0.8f, it.Reach - 0.5f);
            if (NavMesh.SamplePosition(approach, out var hit, it.Reach + 3f, NavMesh.AllAreas)) _agent.SetDestination(hit.position);
            _hud.ClickMarker(target, true);
        }

        void CancelPending() { _pending = null; _pendingAct = null; }

        void CheckArrival()
        {
            if (_follow >= 0)
            {
                var v = FindObjectsByType<AdventurerView>(FindObjectsSortMode.None).FirstOrDefault(x => x.A != null && x.A.Id == _follow && x.gameObject.activeSelf);
                if (v == null) _follow = -1;
                else if (Vector3.Distance(transform.position, v.transform.position) > 2.5f && Time.frameCount % 10 == 0) _agent.SetDestination(v.transform.position);
            }
            if (_pending == null) return;
            var d = _pending.Point - transform.position; d.y = 0;
            bool close = d.magnitude <= _pending.Reach + 0.4f;
            bool stuck = !_agent.pathPending && _agent.remainingDistance < 0.2f && d.magnitude <= _pending.Reach + 2.5f;
            if (close || stuck)
            {
                _agent.ResetPath();
                if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
                var act = _pendingAct; CancelPending();
                act?.Invoke();
            }
            else if (!_agent.pathPending && !_agent.hasPath && d.magnitude > _pending.Reach + 2.5f) { _hud.Game("I can't reach that."); CancelPending(); }
        }

        // ---------------- simulation sync ----------------
        void UpdateSimState()
        {
            var loc = _L.NearestLocation(transform.position, 2.2f);
            if (loc != null && !_sim.Player.Busy) H.Location = loc;
            else if (loc == null && !_sim.Player.Busy)
            {
                // in the wilds: the nearest place is where you "are" for knowledge and chat purposes
                H.Location = _sim.Db.LocationList.OrderBy(l => (new Vector2(l.X, l.Z) - new Vector2(transform.position.x, transform.position.z)).sqrMagnitude).First().Id;
            }
            if (H.Location != null) H.KnownLocations.Add(H.Location);
            if (H.Deaths != _deaths)
            {
                _deaths = H.Deaths;
                var sp = _L.IdleSpot(_sim.Db.SpawnLocation, H.Id);
                if (NavMesh.SamplePosition(sp, out var hit, 8, NavMesh.AllAreas)) _agent.Warp(hit.position);
                Sfx.Play("death");
                _hud.Banner("Oh dear, you are dead!", UiKit.Red);
            }
            var msg = _sim.Actions.LastMessage;
            if (!string.IsNullOrEmpty(msg)) { _hud.Game(msg); _sim.Actions.LastMessage = null; }
        }

        void Animate()
        {
            var act = H.Action;
            var db = _sim.Db;
            float speed = _agent.velocity.magnitude;
            Rig.Speed = speed;
            RigAction ra = RigAction.Idle; string tool = null; Color tc = Color.gray;
            switch (act.Kind)
            {
                case ActionKind.Gather:
                    var nd = db.Nodes[act.Target];
                    var t = GameRules.CarriedTool(db, H, nd.ToolType); tc = t != null ? MeshKit.Hex(t.Color) : Color.gray;
                    ra = nd.Skill == "mining" ? RigAction.Mine : nd.Skill == "woodcutting" ? RigAction.Chop : RigAction.Fish;
                    tool = nd.Skill == "mining" ? "pickaxe" : nd.Skill == "woodcutting" ? "axe" : nd.ToolType == "net" ? "net" : nd.ToolType == "harpoon" ? "spear" : "rod";
                    Rig.ActionRate = 1f / (nd.AttemptTicks * Simulation.TickSeconds);
                    if (act.Done != _lastDone) { _lastDone = act.Done; Sfx.Play(nd.Skill == "mining" ? "mine" : nd.Skill == "woodcutting" ? "chop" : "splash", 0.7f); }
                    break;
                case ActionKind.Craft:
                    var rc = db.Recipes[act.Target];
                    ra = rc.Station == "anvil" ? RigAction.Smith : rc.Skill == "cooking" || rc.Station == "furnace" ? RigAction.Cook : rc.Skill == "fletching" ? RigAction.Fletch : RigAction.Craft;
                    if (ra == RigAction.Smith) { tool = "hammer"; tc = MeshKit.Hex("#7f8c8d"); }
                    Rig.ActionRate = 1f / (rc.Ticks * Simulation.TickSeconds);
                    if (act.Done != _lastDone) { _lastDone = act.Done; Sfx.Play(ra == RigAction.Smith ? "smith" : "fire", 0.5f); }
                    break;
                case ActionKind.Fight:
                    var style = GameRules.StyleOf(db, H);
                    ra = style == CombatStyle.Ranged ? RigAction.Ranged : style == CombatStyle.Magic ? RigAction.Cast : RigAction.Melee;
                    var pres = FindFirstObjectByType<PopulationPresenter>();
                    var mv = pres != null ? pres.FindMonster(H.World, act.Location, act.Target, act.NodeIndex) : null;
                    if (mv != null) { var d = mv.transform.position - transform.position; d.y = 0; if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Time.deltaTime * 10); }
                    if (act.NextAttackTick != _lastAttack)
                    {
                        _lastAttack = act.NextAttackTick; Rig.Strike();
                        if (mv != null)
                        {
                            mv.TakeHit(act.Price);
                            if (style != CombatStyle.Melee) Projectile.Fire(transform.position + Vector3.up * 1.4f, mv.transform.position + Vector3.up, style == CombatStyle.Magic ? MeshKit.Hex("#9ad0ff") : MeshKit.Hex("#c8a165"));
                        }
                        Sfx.Play(act.Price > 0 ? "hit" : "miss", 0.6f);
                    }
                    break;
                default: _lastDone = 0; break;
            }
            Rig.Action = ra;
            Rig.ShowTool(tool, tc);
            string sig = string.Join(",", H.Gear.Worn.Values);
            if (sig != _gearSig) { _gearSig = sig; Rig.ApplyGear(db, H.Gear); }
            if (_nameTag) _nameTag.transform.localPosition = new Vector3(0, 2.3f, 0);
        }
    }
}
