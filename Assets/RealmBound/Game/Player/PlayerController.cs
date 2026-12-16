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
        Interactable _distanceTarget;
        Vector3? _approachTarget;
        string _gearSig; int _deaths; long _lastAttack, _lastMonsterAttack; int _lastDone;
        float _pressStart; Vector2 _pressPos; bool _pressing, _longFired;
        public Vector2 JoystickInput;
        public NavMeshAgent Agent => _agent;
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
            CompanionView.Attach(sim, H, transform);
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
            if (AwaitingWarp()) { PlayerAnchor.Position = transform.position; return; }
            CameraRig.PointerOverUi = OverUi();
            if (H.Voyage == null)   // while sailing, the boat takes the controls (SailingView)
            {
                HandlePointer();
                HandleKeys();
                CheckArrival();
                GuardSanctum();
            }
            else CancelPending();
            UpdateSimState();
            CheckAmbush();
            Animate();
            PlayerAnchor.Position = transform.position;
        }

        // ---------------- hostile monsters ----------------
        float _nextAmbushCheck, _ambushQuietUntil;
        PopulationPresenter _pres;

        /// <summary>Hostile monsters (goblins of the Gnarl Hills, bog lurkers) set on you when you come close, unless you're strong enough or disguised.</summary>
        void CheckAmbush()
        {
            if (Time.time < _nextAmbushCheck) return;
            _nextAmbushCheck = Time.time + 0.4f;
            if (Time.time < _ambushQuietUntil || H.Action.Kind == ActionKind.Fight || H.Delve != null || H.Voyage != null || H.Hitpoints <= 0) return;
            if (_pres == null) _pres = FindFirstObjectByType<PopulationPresenter>();
            if (_pres == null) return;
            foreach (var mv in _pres.MonstersNear(transform.position, 7.5f))
            {
                if (!GameRules.WillAggroNow(_sim, H, mv.Def)) continue;
                var it = mv.GetComponent<Interactable>();
                if (it == null || _sim.Monster(H.World, it.Location, it.Id, it.Index).RespawnTick > _sim.Tick) continue;
                _ambushQuietUntil = Time.time + 3f;
                _hud.Game($"<color=#ff7060>A {mv.Def.Name.ToLower()} attacks you!</color>");
                Attack(it);
                return;
            }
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
                CancelPending(); StopNonCombatAction();
                _agent.ResetPath();
                var yaw = _cam.transform.eulerAngles.y;
                var dir = Quaternion.Euler(0, yaw, 0) * new Vector3(move.x, 0, move.y);
                dir = Vector3.ClampMagnitude(dir, 1);
                _agent.Move(dir * _agent.speed * Time.deltaTime);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 12);
                PushGate(dir);
            }
        }

        RaycastHit[] _hits = new RaycastHit[16];

        Interactable Pick(Vector2 screen, out Vector3 point)
        {
            point = default;
            var ray = _cam.ScreenPointToRay(screen);
            int n = Physics.RaycastNonAlloc(ray, _hits, 400f);
            Interactable best = null; float bd = float.MaxValue, gd = float.MaxValue; Vector3 groundPt = default; bool ground = false;
            for (int i = 0; i < n; i++)
            {
                var it = _hits[i].collider.GetComponentInParent<Interactable>();
                if (it == null) continue;
                if (it.Kind == InteractKind.Ground) { if (_hits[i].distance < gd) { gd = _hits[i].distance; groundPt = _hits[i].point; ground = true; } continue; }
                if (it.Kind == InteractKind.Adventurer && it.AdventurerId == H.Id) continue;
                if (World.TowerZone.OtherFloor(it.transform.position)) continue;   // up (or down) the tower: through the floor, not clickable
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
            if (it.Kind == InteractKind.Monster && _sim.Db.Monsters.TryGetValue(it.Id, out var md) && GameRules.WillAggro(_sim.Db, H, md))
                HoverText += GameRules.Tolerated(_sim, H, md) ? $" <color=#{UiKit.Hex(UiKit.Dim)}>(used to you now)</color>" : " <color=#ff7060>(aggressive)</color>";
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
        /// <summary>" It has 5 ore left. Joren (level 42) is mining it."</summary>
        string OreText(Interactable it, ResourceNodeDef nd)
        {
            if (!nd.HasStock) return "";
            int left = _sim.NodeLeft(H.World, it.Location, it.Id, it.Index);
            if (left <= 0) return nd.Skill == "woodcutting" ? " It's a stump for now." : " It's empty for now.";
            var on = _sim.OthersAt(H.World, it.Location, it.Id, it.Index, H.Id).OrderByDescending(x => x.Skills.Level(nd.Skill)).ToList();
            return $" It has {left} {GameRules.StockWord(nd)} left." + (on.Count == 0 ? "" : " " + string.Join(", ", on.Take(3).Select(x => $"{x.Name} (level {x.Skills.Level(nd.Skill)})"))
                + (on.Count > 3 ? $" and {on.Count - 3} more" : "") + (on.Count == 1 ? " is" : " are") + $" {GameRules.WorkWord(nd)} it.");
        }

        public List<(string label, Action act)> Options(Interactable it)
        {
            var o = new List<(string, Action)>();
            var db = _sim.Db;
            switch (it.Kind)
            {
                case InteractKind.Node:
                    var nd = db.Nodes[it.Id];
                    string verb = ActivityAnim.Verb(nd);
                    if (Delving.IsDungeon(nd))
                        o.Add(($"Enter-dungeon <color=#ffd060>{nd.Name}</color>", () => GoAndDo(it, () => { if (_sim.Player.EnterDelve(it.Location, it.Id)) Sfx.Play("quest", 0.5f); _hud.Game(_sim.Player.Message); })));
                    if (Sailing.IsVoyage(nd))
                        o.Add(($"Sail <color=#ffd060>{nd.Name}</color>", () => GoAndDo(it, () => { if (_sim.Player.StartVoyage(it.Location, it.Id)) Sfx.Play("splash", 0.6f); _hud.Game(_sim.Player.Message); })));
                    int ore = _sim.NodeLeft(H.World, it.Location, it.Id, it.Index);
                    o.Add(($"{verb} <color=#ffd060>{nd.Name}</color>{(ore > 0 ? $" ({ore} left)" : "")}", () => GoAndDo(it, () => { if (!_sim.Player.StartGather(it.Location, it.Id, it.Index)) _hud.Game(_sim.Player.Message); else _hud.Game(_sim.Player.Message); })));
                    o.Add(($"Examine <color=#ffd060>{nd.Name}</color>", () => _hud.Game($"{nd.Name}: {db.Skills[nd.Skill].Name} level {nd.Level}" + (nd.ToolType != null ? $", needs a {nd.ToolType}" : "") + (nd.Bait != null ? $" and {db.ItemName(nd.Bait).ToLower()}s" : "") + "." + OreText(it, nd))));
                    break;
                case InteractKind.Monster:
                    var md = db.Monsters[it.Id];
                    o.Add(($"Attack <color=#ffff40>{md.Name}</color> <color=#80ff80>(level-{ContentDb.CombatLevelOf(md)})</color>", () => Attack(it)));
                    if (md.Pickpocket != null && db.Nodes.TryGetValue(md.Pickpocket, out var pocket))   // a guard on patrol: rob them instead
                        o.Add(($"Pickpocket <color=#ffff40>{md.Name}</color> <color=#80ff80>(Thieving {pocket.Level})</color>", () => GoAndDo(it, () => { _sim.Player.StartGather(it.Location, md.Pickpocket, it.Index); _hud.Game(_sim.Player.Message); })));
                    o.Add(($"Examine <color=#ffff40>{md.Name}</color>", () => _hud.Game($"{md.Name}: {md.Hitpoints} life points, max hit {md.MaxHit}. Drops: {string.Join(", ", md.Always.Concat(md.Drops).Select(d => db.ItemName(d.Item)).Distinct().Take(6))}.")));
                    break;
                case InteractKind.Npc:
                    var npc = db.Npcs[it.Id];
                    o.Add(($"Talk-to <color=#ffff40>{npc.Name}</color>", () => GoAndDo(it, () => _hud.OpenDialogue(it.Id, it.Location))));
                    var shop = db.Shops.Values.FirstOrDefault(s => s.Location == it.Location);
                    if (shop != null) o.Add(($"Trade <color=#ffff40>{npc.Name}</color>", () => GoAndDo(it, () => _hud.OpenShop(shop.Id))));
                    // a minigame's keeper trades its points for rewards
                    var mgHere = db.Minigames.Values.FirstOrDefault(m => m.Team ? m.Location == it.Location : db.Locations[it.Location].Nodes.Any(n => n.Node == m.Node));
                    if (mgHere != null && mgHere.Team && npc.Role == "Pitmaster")
                    {
                        // the herald runs the queue
                        if (_sim.Player.ClashQueued) o.Insert(0, ($"Leave the queue <color=#ffff40>{mgHere.Name}</color>", () => { _sim.Player.LeaveClash(); _hud.Game(_sim.Player.Message); }));
                        else if (!_sim.Clash.InMatch(H)) o.Insert(0, ($"Join <color=#ffff40>{mgHere.Name}</color>", () => GoAndDo(it, () => { H.Location = it.Location; _sim.Player.JoinClash(); _hud.Game(_sim.Player.Message); })));
                    }
                    if (mgHere != null && npc.Role == "Pitmaster") o.Add(($"Rewards <color=#ffff40>{npc.Name}</color> ({_sim.Player.MinigamePoints(mgHere.Id)} points)", () => GoAndDo(it, () => _hud.OpenMinigameRewards(mgHere.Id))));
                    break;
                case InteractKind.Shop:
                    o.Add(($"Trade <color=#ffff40>{it.Label}</color>", () => GoAndDo(it, () => _hud.OpenShop(it.Id))));
                    break;
                case InteractKind.Bank:
                    o.Add(($"Bank <color=#ffff40>{(string.IsNullOrEmpty(it.Label) ? "Bank booth" : it.Label)}</color>", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenBank(); })));
                    break;
                case InteractKind.Stairs:
                    var stairs = (StairLink)it;
                    o.Add(($"{(stairs.Down ? "Climb-down" : "Climb-up")} <color=#e0d0a0>{it.Label}</color>", () => GoAndDo(it, () =>
                    {
                        var locked = stairs.Down ? GameRules.LockedReason(_sim.Db, H, it.Location) : null;
                        if (locked != null) { _hud.Game(locked); Sfx.Play("click", 0.3f); return; }   // a locked gate at the foot of the stairs
                        WarpTo(stairs.To);
                        H.Location = it.Location;
                        Sfx.Play("click", 0.5f);
                        if (stairs.Down) _hud.Game($"You climb down into {_sim.Db.LocName(it.Location)}.");
                    })));
                    break;
                case InteractKind.House:
                    if (H.House == null)
                        o.Add(($"Buy-deed <color=#ffd060>House</color> ({GameRules.HouseCost:N0} coins)", () => GoAndDo(it, () => { if (_sim.Player.BuyHouse()) Sfx.Play("quest", 0.7f); _hud.Game(_sim.Player.Message); })));
                    o.Add(("View <color=#ffd060>Your house</color>", () => GoAndDo(it, () => _hud.OpenHouse())));
                    break;
                case InteractKind.Ferry:
                    o.Add(($"Board <color=#60e0ff>{it.Label}</color>", () => GoAndDo(it, () =>
                    {
                        if (!_sim.Player.TakeFerry(it.Location)) { _hud.Game(_sim.Player.Message); return; }
                        var L = App.GameApp.I.Layout;
                        if (L.Ferries.TryGetValue(it.Id, out var land)) WarpTo(land.dock); else WarpTo(L.Center(it.Id));
                        Sfx.Play("splash", 0.6f);
                        _hud.Game(_sim.Player.Message);
                    })));
                    break;
                case InteractKind.Portal:
                    o.Add(($"Climb-out <color=#60e0ff>{it.Label}</color>", () => GoAndDo(it, () => { _sim.Player.LeaveDelve(); _hud.Game(_sim.Player.Message); })));
                    break;
                case InteractKind.ClanHall:
                    o.Add(("Rest-by <color=#ffd060>Clan hall fire</color>", () => GoAndDo(it, () =>
                    {
                        H.Location = it.Location;
                        if (_sim.Player.RestInClanHall()) Sfx.Play("eat", 0.6f);
                        _hud.Game(_sim.Player.Message);
                    })));
                    o.Add(("Give-materials <color=#ffd060>Clan hall builders</color>", () => GoAndDo(it, () => { _sim.Player.GiveClanHallMaterials(); _hud.Game(_sim.Player.Message); })));
                    break;
                case InteractKind.Lever:
                    if (H.Delve == null || !int.TryParse(it.Id, out int lroom)) break;
                    var ldd = Delving.Def(_sim.Db, H.Delve);
                    if (ldd == null) break;
                    if (it.Index < 0) o.Add(("Read <color=#ffd060>Plaque</color>", () => GoAndDo(it, () => _hud.Game(Delving.Plaque(ldd, H.Delve, lroom)))));
                    else o.Add(($"Pull <color=#ffd060>{it.Label}</color>", () => GoAndDo(it, () =>
                    {
                        bool ok = _sim.Player.PullLever(lroom, it.Index);
                        Sfx.Play(ok ? "quest" : "hit", 0.4f);
                        _hud.Game(_sim.Player.Message);
                    })));
                    break;
                case InteractKind.Door:
                    var sd = (SanctumDoor)it;
                    o.Add(("Open <color=#c0a0ff>Sanctum door</color>", () => GoAndDo(sd, () =>
                    {
                        if (sd.HumanMayEnter) _hud.Game("The ward-sigil fades as you touch it, and the door swings open.");
                        else _hud.Game(SealedText);
                    })));
                    o.Add(("Examine <color=#c0a0ff>Sanctum door</color>", () => _hud.Game(sd.HumanMayEnter
                        ? "The way up to the Sealed Sanctum. Ilvara has lifted the ward; something waits at the top."
                        : "A ward-sigil glows on the door. Whatever is up there, Archmage Ilvara wants it kept there.")));
                    break;
                case InteractKind.Gate:
                    var gate = (FieldGate)it;
                    bool open = !gate.IsOpen;
                    o.Add(($"{(open ? "Open" : "Close")} <color=#ffd060>{gate.Label}</color>", () => GoAndDo(gate, () =>
                    {
                        if (!gate.SetOpen(open, transform.position)) _hud.Game("There's no room for the gate to swing.");
                    })));
                    break;
                case InteractKind.Exchange:
                    o.Add(("Exchange <color=#ffff40>Tradehall clerk</color>", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenExchange(); })));
                    o.Add(("Bank <color=#ffff40>Tradehall clerk</color>", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenBank(); })));
                    break;
                case InteractKind.Station:
                    if (it.Id == GameRules.TaskBoard)
                    {
                        bool hasTask = H.SlayTask != null && H.SlayLeft > 0;
                        o.Add((hasTask ? $"Swap-task <color=#ffd060>Task board</color> ({GameRules.TaskSkipFee} coins)" : "Get-task <color=#ffd060>Task board</color>",
                            () => GoAndDo(it, () => { _sim.Player.TakeSlayingTask(it.Location); _hud.Game(_sim.Player.Message); })));
                        break;
                    }
                    if (it.Id == GameRules.Waystone) { o.Add(("Teleport-via <color=#60e0ff>Waystone</color>", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenWaystones(it.Location); }))); break; }
                    if (it.Id == "altar" || it.Id == "gilded_altar") o.Add(($"Pray-at <color=#ffd060>{it.Label}</color>", () => GoAndDo(it, () => { _sim.Player.PrayAtAltar(it.Location); _hud.Game(_sim.Player.Message); Sfx.Play("quest", 0.5f); })));
                    string stVerb = it.Id switch
                    {
                        "altar" or "gilded_altar" or "forsaken_altar" => "Offer bones at",
                        "ossuary_well" => "Pour bonemeal into",
                        "cenotaph" => "Lay armour to rest at",
                        "funeral_pyre" => "Burn on",
                        "bloomery" => "Smelt in",
                        _ => "Use",
                    };
                    o.Add(($"{stVerb} <color=#ffd060>{it.Label}</color>", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenCraft(it.Id, it.Location, null); })));
                    // a gilded altar is an altar too: urns, shards and hallowed offerings are made on the plain altar list
                    if (it.Id == "gilded_altar") o.Add(("Use <color=#ffd060>Altar</color> (urns, shards, hallowed offerings)", () => GoAndDo(it, () => { H.Location = it.Location; _hud.OpenCraft("altar", it.Location, null); })));
                    break;
                case InteractKind.Adventurer:
                    if (_sim.ById.TryGetValue(it.AdventurerId, out var a))
                    {
                        string lbl = $"<color=#ffffff>{a.Name}</color> <color=#80ff80>(level-{a.CombatLevel})</color>";
                        o.Add(($"Inspect {lbl}", () => _hud.OpenInspect(a.Id)));
                        if (!a.IsHuman && a.Online) o.Add(($"Trade with {lbl}", () => GoAndDo(it, () => { if (a.World == H.World) H.Location = a.Location; _hud.OpenTrade(a.Id); })));
                        o.Add(($"Message {lbl}", () => _hud.StartPrivate(a.Id)));
                        o.Add(($"Add friend {lbl}", () => { _sim.Social.AddFriend(H, a); _hud.Game($"{a.Name} added to your friends list."); }));
                        o.Add(($"Follow {lbl}", () => _follow = a.Id));
                        foreach (var g in _hud.GroupOptions(a, lbl))
                        {
                            var gg = g;
                            // attacking means closing in first, like any fight
                            if (gg.label.Contains("Attack")) o.Insert(0, (gg.label, () => GoAndDo(it, gg.act)));
                            else o.Add(gg);
                        }
                    }
                    break;
            }
            return o;
        }

        int _follow = -1;

        void Attack(Interactable target)
        {
            GoAndDo(target, () =>
            {
                if (!IsCurrentOpponent(target) && !_sim.Player.StartFight(target.Location, target.Id, target.Index)) _hud.Game(_sim.Player.Message);
                else if (GameRules.StyleOf(_sim.Db, H) != CombatStyle.Melee) _distanceTarget = target;
            });
        }

        bool IsCurrentOpponent(Interactable it) => it.Kind == InteractKind.Monster && H.Action.Kind == ActionKind.Fight
            && H.Action.Target == it.Id && H.Action.Location == it.Location && H.Action.NodeIndex == it.Index;

        // ---------------- movement & arrival ----------------
        public void WalkTo(Vector3 p, float searchRadius = 6f)
        {
            _ambushQuietUntil = Time.time + 5f;   // a moment to run for it
            CancelPending(); _follow = -1;
            StopNonCombatAction();
            var layout = App.GameApp.I != null ? App.GameApp.I.Layout : null;
            bool underground = DungeonView.I != null && DungeonView.I.Inside || layout != null && layout.BelowAt(p) != null;
            bool upTower = layout?.Tower != null && layout.Tower.InFootprint(p, 0.5f) && p.y > layout.Sample(p.x, p.z) + 0.6f;   // a click on one of the Spire's floors
            if (!underground && !upTower) p.y = layout != null ? Mathf.Max(0f, layout.Sample(p.x, p.z)) : transform.position.y;   // map clicks arrive at y = 0
            if (upTower && SanctumSealed(p)) { _hud.Game(SealedText); return; }
            if (NavMesh.SamplePosition(p, out var hit, searchRadius, NavMesh.AllAreas)) { _agent.SetDestination(hit.position); _hud.ClickMarker(hit.position, false); _walkGoal = hit.position; }
        }

        // ---------------- the Azure Spire's sealed sanctum ----------------
        float _sealMsgAt, _questArriveAt;
        string SealedText
        {
            get
            {
                var l = _sim.Db.Locations[_L.Tower.FloorLocs[2]];
                return $"The sanctum door is sealed by Archmage Ilvara's wards. You'll need to finish {_sim.Db.Quests[l.RequiresQuest].Name} first.";
            }
        }

        bool SanctumSealed(Vector3 p) => _L?.Tower != null && _L.Tower.InSanctum(p) && !GameRules.LocationAccessible(_sim.Db, H, _L.Tower.FloorLocs[2]);

        /// <summary>The ward-door holds: without the quest you're turned back at the top of the stairs.</summary>
        void GuardSanctum()
        {
            if (!SanctumSealed(transform.position)) return;
            CancelPending(); _agent.ResetPath();
            _agent.Warp(_L.Tower.BelowDoor);
            if (Time.time > _sealMsgAt) { _sealMsgAt = Time.time + 3f; _hud.Game(SealedText); }
        }

        // ---------------- field gates ----------------
        // The player uses the paddock gate the way AI adventurers do: heading for something on the other side of the
        // fence walks you to the gate, opens it and carries on; walking into a closed gate with the keys or joystick opens it.
        FieldGate _gate; bool _gateSearched;
        Vector3? _walkGoal; bool _walkDetour;
        float _gateMsgAt;

        FieldGate Gate
        {
            get
            {
                if (!_gateSearched) { _gate = FindFirstObjectByType<FieldGate>(); _gateSearched = true; }
                return _gate;
            }
        }

        /// <summary>True while the gate is in the way of reaching <paramref name="dest"/> (the player is then being walked to it or opening it).</summary>
        bool ThroughGate(Vector3 dest)
        {
            var g = Gate;
            if (g == null || (DungeonView.I != null && DungeonView.I.Inside)) return false;
            if (g.IsOpen)   // still swinging: wait a moment beside it so the path isn't planned round the moving leaf
                return g.enabled && (g.Entrance - transform.position).sqrMagnitude < 12f;
            bool inside = g.Field.Contains(transform.position);
            if (inside == g.Field.Contains(dest)) return false;
            var spot = g.Entrance + (inside ? Vector3.right : Vector3.left) * 1.8f;
            var flat = spot - transform.position; flat.y = 0;
            if (flat.sqrMagnitude < 1.4f)
            {
                _agent.ResetPath();
                if (!g.SetOpen(true, transform.position) && Time.time > _gateMsgAt) { _gateMsgAt = Time.time + 3f; _hud.Game("Something is standing in the gateway."); }
                return true;
            }
            if (!_agent.hasPath || _agent.pathPending == false && (_agent.destination - spot).sqrMagnitude > 1.5f)
                if (NavMesh.SamplePosition(spot, out var hit, 2.5f, NavMesh.AllAreas)) _agent.SetDestination(hit.position);
            return true;
        }

        void PushGate(Vector3 dir)
        {
            var g = Gate;
            if (g == null || g.IsOpen) return;
            var d = g.Entrance - transform.position; d.y = 0;
            if (d.sqrMagnitude > 2.6f * 2.6f) return;
            var through = g.Field.Contains(transform.position) ? Vector3.left : Vector3.right;
            if (Vector3.Dot(dir.normalized, through) > 0.3f) g.SetOpen(true, transform.position);
        }

        /// <summary>Instantly move the player (waystones).</summary>
        /// <summary>A line in the game chat (for world objects that have something to say).</summary>
        public void Say(string msg) { if (!string.IsNullOrEmpty(msg)) _hud.Game(msg); }

        public void WarpTo(Vector3 p)
        {
            CancelPending(); _follow = -1; _distanceTarget = null;
            if (NavMesh.SamplePosition(p, out var hit, 8f, NavMesh.AllAreas)) { _agent.Warp(hit.position); return; }
            if (NavBaker.Ready) return;
            // the far side of the realm is still being baked (the first seconds after logging in): wait there for it
            _warpPending = p; _agent.enabled = false; transform.position = _L.Ground(p.x, p.z);
        }

        Vector3? _warpPending;
        /// <summary>True while waiting for the ground under a warp to be baked; nothing else moves the player meanwhile.</summary>
        bool AwaitingWarp()
        {
            if (_warpPending == null) return false;
            var p = _warpPending.Value;
            if (!NavMesh.SamplePosition(p, out var hit, 8f, NavMesh.AllAreas))
            {
                if (!NavBaker.Ready) return true;
                if (!NavMesh.SamplePosition(p, out hit, 40f, NavMesh.AllAreas)) return true;   // should never happen: there's ground somewhere near every place
            }
            _agent.enabled = true; _agent.Warp(hit.position); _warpPending = null;
            return false;
        }

        void GoAndDo(Interactable it, Action act)
        {
            _follow = -1;
            if (it.Kind == InteractKind.Gate || IsCurrentOpponent(it)) StopNonCombatAction();
            else
            {
                _distanceTarget = null;
                if (_sim.Player.Busy) _sim.Player.Stop();
            }
            _pending = it; _pendingAct = act;
            _approachTarget = null;
            _hud.ClickMarker(it.Point, true);
        }

        void CancelPending() { _pending = null; _pendingAct = null; _walkGoal = null; _walkDetour = false; }

        void StopNonCombatAction()
        {
            if (_sim.Player.Busy && H.Action.Kind != ActionKind.Fight) _sim.Player.Stop();
        }

        void CheckArrival()
        {
            if (_follow >= 0)
            {
                var v = FindObjectsByType<AdventurerView>(FindObjectsSortMode.None).FirstOrDefault(x => x.A != null && x.A.Id == _follow && x.gameObject.activeSelf);
                if (v == null) _follow = -1;
                else if (Vector3.Distance(transform.position, v.transform.position) > 2.5f && Time.frameCount % 10 == 0) _agent.SetDestination(v.transform.position);
            }
            if (_distanceTarget != null && (H.Action.Kind != ActionKind.Fight || GameRules.StyleOf(_sim.Db, H) == CombatStyle.Melee))
            {
                var target = _distanceTarget;
                _distanceTarget = null;
                // Switching to a close-range attack must go through the normal approach again.
                if (H.Action.Kind == ActionKind.Fight && _pending == null)
                {
                    if (!target.GetComponent<MonsterView>().InReach(transform.position, CombatStyle.Melee)) Attack(target);
                }
            }
            if (_pending != null) ApproachPending();
            else if (_walkGoal.HasValue && _follow < 0)
            {
                if (ThroughGate(_walkGoal.Value)) _walkDetour = true;
                else
                {
                    if (_walkDetour) { _walkDetour = false; _agent.SetDestination(_walkGoal.Value); }
                    else if (!_agent.pathPending && _agent.remainingDistance < 0.3f) _walkGoal = null;
                }
            }
        }

        void ApproachPending()
        {
            var target = _pending.Point;
            if (_pending.Kind != InteractKind.Gate && ThroughGate(target)) { _approachTarget = null; return; }
            var d = target - transform.position; d.y = 0;
            bool attacking = _pending.Kind == InteractKind.Monster;
            // indoors: you have to be in the same room (no banking through the wall)
            bool sameRoom = _pending.Interior == null || (_L.Interiors.TryGetValue(_pending.Interior, out var room) && room.Contains(transform.position, 0.1f));
            bool close = attacking ? _pending.GetComponent<MonsterView>().InReach(transform.position, GameRules.StyleOf(_sim.Db, H))
                : d.magnitude <= (_pending.WorkDist > 0 ? _pending.WorkDist + 0.15f : _pending.Reach + 0.4f) && sameRoom;
            bool stuck = _approachTarget.HasValue && !attacking && !_agent.pathPending && _agent.remainingDistance < 0.2f && d.magnitude <= _pending.Reach + 2.5f;
            if (close || stuck && sameRoom)
            {
                _agent.ResetPath();
                if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
                var act = _pendingAct; CancelPending();
                act?.Invoke();
                return;
            }
            if (!_approachTarget.HasValue || (!_agent.pathPending && (target - _approachTarget.Value).sqrMagnitude > 1f))
            {
                _approachTarget = target;
                // Aim for walkable ground near the target and stop as soon as it is within reach.
                var approach = _pending.ApproachPoint ?? target - d.normalized * (_pending.WorkDist > 0 ? _pending.WorkDist : Mathf.Max(0.8f, _pending.Reach - 0.5f));
                if (NavMesh.SamplePosition(approach, out var hit, _pending.ApproachPoint.HasValue ? 1.2f : _pending.Reach + 3f, NavMesh.AllAreas) && _agent.SetDestination(hit.position)) return;
                _agent.ResetPath();
            }
            else if (_agent.pathPending || (_agent.hasPath && _agent.remainingDistance > _agent.stoppingDistance + 0.05f)) return;
            _hud.Game("I can't reach that."); CancelPending();
        }

        // ---------------- simulation sync ----------------
        void UpdateSimState()
        {
            if (H.Action.Kind == ActionKind.Fight && !Delving.IsDelve(H.Action))
            {
                var area = _sim.Db.Locations[H.Action.Location];
                // Small steps keep aggro. Leaving the hunting area releases the opponent.
                float leash = 2.2f * area.Radius + 4f;
                if (new Vector2(transform.position.x - area.X, transform.position.z - area.Z).sqrMagnitude > leash * leash)
                    _sim.Player.Stop();
            }
            var loc = H.Delve != null || H.Voyage != null ? null : _L.NearestLocation(transform.position, 2.2f);   // underground / afloat: stay at the entrance
            if (H.Delve != null || H.Voyage != null) { }
            else if (loc != null && !_sim.Player.Busy) H.Location = loc;
            else if (loc == null && !_sim.Player.Busy)
            {
                // in the wilds: the nearest place is where you "are" for knowledge and chat purposes
                H.Location = _sim.Db.LocationList.OrderBy(l => (new Vector2(l.X, l.Z) - new Vector2(transform.position.x, transform.position.z)).sqrMagnitude).First().Id;
            }
            if (H.Location != null) H.KnownLocations.Add(H.Location);
            if (loc != null && Time.time > _questArriveAt)
            {
                _questArriveAt = Time.time + 0.5f;   // a "go to X" quest step finishes on arrival
                var qm = _sim.Player.ArriveForQuests();
                if (qm != null) { _hud.Game($"<color=#ffe060>{qm}</color>"); Sfx.Play("quest", 0.6f); }
            }
            if (H.Deaths != _deaths)
            {
                _deaths = H.Deaths;
                if (H.Grave != null) { _hud.GravePos = transform.position; ClearGraveView(); }   // the grave lies where you fell
                var sp = _L.IdleSpot(H.Location ?? _sim.Db.SpawnLocation, H.Id);   // you wake by the nearest waystone
                if (NavMesh.SamplePosition(sp, out var hit, 8, NavMesh.AllAreas)) _agent.Warp(hit.position);
                Sfx.Play("death");
                _hud.Banner("Oh dear, you are dead!", UiKit.Red);
            }
            var msg = _sim.Actions.LastMessage;
            if (!string.IsNullOrEmpty(msg)) { _hud.Game(msg); _sim.Actions.LastMessage = null; }
            GhostLook(H.Ghost);
            UpdateGraveView();
        }

        void Animate()
        {
            var act = H.Action;
            var db = _sim.Db;
            float speed = _agent.enabled ? _agent.velocity.magnitude : 0f;
            Rig.Speed = speed;
            _agent.speed = 5.6f * GameRules.AgilitySpeed(H);   // Agility: faster travel for everyone, same as the simulation
            RigAction ra = RigAction.Idle; string tool = null; Color tc = Color.gray;
            switch (act.Kind)
            {
                case ActionKind.Gather:
                    var nd = db.Nodes[act.Target];
                    var t = GameRules.CarriedTool(db, H, nd.ToolType); tc = t != null ? MeshKit.Hex(t.Color) : Color.gray;
                    ra = ActivityAnim.ForNode(nd, out tool, out bool laps);
                    if (laps) Rig.Speed = 5f;   // running the course
                    Rig.ActionRate = 1f / (nd.AttemptTicks * Simulation.TickSeconds);
                    if (act.Done != _lastDone) { _lastDone = act.Done; Sfx.Play(nd.Skill == "mining" ? "mine" : nd.Skill == "woodcutting" ? "chop" : nd.Skill == "fishing" ? "splash" : nd.Skill == "thieving" ? "coins" : "click", 0.7f); }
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
                    var mv = pres != null ? pres.FoeView(H) : null;
                    if (mv != null) { var d = mv.transform.position - transform.position; d.y = 0; if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Time.deltaTime * 10); }
                    if (act.LastAttackTick != 0 && act.LastAttackTick != _lastAttack)
                    {
                        _lastAttack = act.LastAttackTick; Rig.Strike();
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

        // ===================== ghost and grave =====================
        readonly Dictionary<Renderer, Material[]> _livingMats = new Dictionary<Renderer, Material[]>();
        bool _ghostLook; float _ghostCheck;

        /// <summary>A ghost is see-through; checked now and then so gear changed while dead turns ghostly too.</summary>
        void GhostLook(bool on)
        {
            if (on == _ghostLook && (!on || Time.time < _ghostCheck)) return;
            _ghostCheck = Time.time + 0.5f;
            if (on)
            {
                foreach (var r in Rig.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.GetComponent<TextMesh>() != null) continue;
                    if (!_livingMats.ContainsKey(r)) _livingMats[r] = r.sharedMaterials;
                    var mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = MeshKit.GlassPane;
                    r.sharedMaterials = mats;
                }
            }
            else
            {
                foreach (var kv in _livingMats) if (kv.Key) kv.Key.sharedMaterials = kv.Value;
                _livingMats.Clear();
            }
            _ghostLook = on;
        }

        GameObject _graveGo; TextMesh _graveLabel; Grave _graveShown;

        void ClearGraveView() { if (_graveGo) Destroy(_graveGo); _graveGo = null; _graveShown = null; }

        /// <summary>Your grave where you fell: a headstone with a pale light above it and the time it has left.</summary>
        void UpdateGraveView()
        {
            var g = H.Grave;
            if (g == null || g.World != H.World) { if (_graveGo) ClearGraveView(); return; }
            if (_graveShown != g || !_graveGo)
            {
                ClearGraveView();
                _graveShown = g;
                var pos = _hud.GravePos ?? _L.IdleSpot(g.Location, H.Id);
                if (NavMesh.SamplePosition(pos, out var hit, 6, NavMesh.AllAreas)) pos = hit.position;
                _graveGo = new GameObject("your grave");
                _graveGo.transform.position = pos;
                var b = new MeshBuilder();
                var stone = MeshKit.Hex("#8c8c94");
                b.Box(new Vector3(0, 0.08f, 0), new Vector3(1.2f, 0.16f, 1.9f), MeshKit.Hex("#5a4632"));   // the mound
                b.Box(new Vector3(0, 0.6f, -0.85f), new Vector3(0.85f, 1.1f, 0.2f), stone);                 // headstone
                b.Box(new Vector3(0, 1.2f, -0.85f), new Vector3(0.55f, 0.18f, 0.2f), stone);
                var stoneGo = new GameObject("headstone");
                stoneGo.transform.SetParent(_graveGo.transform, false);
                stoneGo.AddComponent<MeshFilter>().sharedMesh = b.Build("grave");
                stoneGo.AddComponent<MeshRenderer>().sharedMaterial = MeshKit.Lit;
                var beam = new GameObject("grave light");
                beam.transform.SetParent(_graveGo.transform, false);
                var bb = new MeshBuilder(); bb.Box(new Vector3(0, 4f, -0.85f), new Vector3(0.12f, 6f, 0.12f), Hud.GhostCol);
                beam.AddComponent<MeshFilter>().sharedMesh = bb.Build("grave light");
                beam.AddComponent<MeshRenderer>().sharedMaterial = MeshKit.Glow(Hud.GhostCol);
                _graveLabel = WorldBuilder.Label("", pos + Vector3.up * 2.2f, 0.4f, _graveGo.transform, Hud.GhostCol);
            }
            long left = Math.Max(0, g.ExpireTick - _sim.Tick);
            int secs = (int)(left * Simulation.TickSeconds);
            _graveLabel.text = $"Your grave  {secs / 60}:{secs % 60:00}";
        }
    }
}
