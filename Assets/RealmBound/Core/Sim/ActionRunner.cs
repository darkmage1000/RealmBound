using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    public enum StepResult { Continue, Completed, Failed }

    /// <summary>
    /// Executes actions one unit at a time. Rendered ("materialized") adventurers and the human advance
    /// per swing/attack; abstract adventurers resolve whole units at once with identical odds, costs and rewards.
    /// </summary>
    public partial class ActionRunner
    {
        readonly Simulation _s;
        ContentDb Db => _s.Db;
        public ActionRunner(Simulation s) { _s = s; }

        public string LastMessage;   // for the human UI ("You need a pickaxe")
        // Live encounters use the scene's current positions and walkable terrain.
        public Func<Adventurer, CombatStyle, bool> InAttackReach;

        /// <summary>A hostile monster here that is alive and free to set on the adventurer (a dead boss ambushes nobody).</summary>
        MonsterDef LiveAmbusher(Adventurer a)
        {
            if (GameRules.Ambusher(Db, a, a.Location) == null) return null;
            foreach (var mp in Db.Locations[a.Location].Monsters)
                if (Db.Monsters.TryGetValue(mp.Monster, out var md) && GameRules.WillAggroNow(_s, a, md) && _s.FindMonster(a.World, a.Location, md.Id, a.Id) >= 0) return md;
            return null;
        }

        /// <summary>Runs the current unit of work. Returns ticks until the next wake.</summary>
        public long Step(Adventurer a, out StepResult result)
        {
            bool fine = a.IsHuman || _s.Materialized.Contains(a.Id);
            var act = a.Action;
            result = StepResult.Continue;
            if (a.Ghost && act.Kind != ActionKind.Travel && act.Kind != ActionKind.None)
            {
                result = StepResult.Failed;
                if (a.IsHuman) LastMessage = "You're a ghost. Come back to life at a waystone, or recover your grave first.";
                return 1;
            }
            // hostile ground: anything but fighting gets interrupted by whatever sets on you (the human is jumped by the live monsters in the scene).
            // A quest step there ("find the camp") only needs you to arrive, and changing gear is instant, so neither is interrupted.
            // Nor is a teleport out (waystone or spell): someone who retreated hurt and foodless has to be able to get away.
            if (!a.IsHuman && act.Kind != ActionKind.Fight && act.Kind != ActionKind.Travel && act.Kind != ActionKind.None && act.Kind != ActionKind.QuestTalk && act.Kind != ActionKind.Equip
                && act.Kind != ActionKind.Teleport && !(act.Kind == ActionKind.Cast && Db.UtilitySpells.TryGetValue(act.Target ?? "", out var tp) && tp.Kind == "teleport")
                && a.Delve == null && a.Voyage == null
                && a.Location != null && act.Location == a.Location && LiveAmbusher(a) is MonsterDef amb)
            {
                a.Log(_s.Tick, $"Was set upon by a {amb.Name.ToLower()} at {Db.LocName(a.Location)}");
                DrawForAFight(a);
                a.Action = act = new ActionState { Kind = ActionKind.Fight, Location = a.Location, Target = amb.Id, NodeIndex = -1, Count = 1, StartTick = _s.Tick,
                                                   Reason = $"fighting off a {amb.Name.ToLower()}", ActivityId = $"combat:{amb.Id}@{a.Location}" };
            }
            switch (act.Kind)
            {
                case ActionKind.None: result = StepResult.Completed; return 1;
                case ActionKind.Idle:
                case ActionKind.Socialize:
                    if (act.Kind == ActionKind.Socialize && a.ClanHall > 0 && a.Location == GameRules.ClanHallLocation) _s.Groups.RestInHall(a, out _);   // by the clan hall's fire
                    if (_s.Tick >= act.EndTick) { result = StepResult.Completed; return 1; }
                    return Math.Min(act.EndTick - _s.Tick, 200);
                case ActionKind.Travel: return Travel(a, out result);
                case ActionKind.Gather: return Gather(a, fine, out result);
                case ActionKind.Craft: return Craft(a, fine, out result);
                case ActionKind.Fight: return Fight(a, fine, out result);
                case ActionKind.Duel: return Duel(a, fine, out result);
                case ActionKind.Bank: result = DoBank(a); return 2;
                case ActionKind.ShopBuy:
                    result = _s.Shops.Buy(a, act.Target, act.Item, act.Count, out var msg) > 0 ? StepResult.Completed : StepResult.Failed;
                    if (result == StepResult.Failed) Fail(a, msg);
                    return 2;
                case ActionKind.ShopSell:
                    result = _s.Shops.Sell(a, act.Target, act.Item, act.Count > 0 ? act.Count : a.Inv.Count(act.Item)) > 0 ? StepResult.Completed : StepResult.Failed;
                    return 2;
                case ActionKind.Exchange: return _s.Exchange.StepAgent(a, out result);
                case ActionKind.QuestTalk:
                    result = _s.Quests.Interact(a, act.Target, out var qmsg) ? StepResult.Completed : StepResult.Failed;
                    if (result == StepResult.Failed) Fail(a, qmsg);
                    return 3;
                case ActionKind.Pray:
                    if (!GameRules.HasStation(Db, a, a.Location, "altar")) { result = StepResult.Failed; Fail(a, "no altar here"); return 1; }
                    GameRules.RechargePrayer(a);
                    result = StepResult.Completed; return 3;
                case ActionKind.Equip:
                    {
                        int worn = 0, tried = 0; string stuck = null;
                        foreach (var id in (act.Item ?? "").Split(';').Where(x => x.Length > 0))
                        {
                            tried++;
                            bool ok;
                            // "-Weapon" takes off whatever is in that slot (same rule a player uses to unequip)
                            if (id[0] == '-') ok = System.Enum.TryParse<EquipSlot>(id.Substring(1), out var slot) && GameRules.Unequip(_s, a, slot);
                            else ok = GameRules.Equip(_s, a, id);
                            if (ok) worn++; else stuck = stuck ?? id;
                        }
                        // nothing went on (no room in the pack for what it would take off): say so, rather than "done" and the same swap again
                        if (tried > 0 && worn == 0)
                        {
                            result = StepResult.Failed;
                            Fail(a, stuck[0] == '-' ? "no room in the pack to take that off" : "no room in the pack to swap in " + Db.ItemName(stuck));
                            return 1;
                        }
                        result = StepResult.Completed; return 1;
                    }
                case ActionKind.TakeTask:
                    result = TakeSlayingTask(a, out var smsg) ? StepResult.Completed : StepResult.Failed;
                    if (result == StepResult.Failed) Fail(a, smsg);
                    return 3;
                case ActionKind.BuyHouse:
                    result = BuyHouse(a, out var hmsg) ? StepResult.Completed : StepResult.Failed;
                    if (result == StepResult.Failed) Fail(a, hmsg);
                    return 3;
                case ActionKind.Cast: return Cast(a, out result);
                case ActionKind.Teleport:
                    result = Teleport(a, act.Target, out var tmsg) ? StepResult.Completed : StepResult.Failed;
                    if (result == StepResult.Failed) Fail(a, tmsg);
                    return 5;
            }
            result = StepResult.Completed;
            return 1;
        }

        void Fail(Adventurer a, string why)
        {
            a.Action.Fails++;
            if (a.IsHuman) LastMessage = why;
            else a.Fail(_s.Tick, $"{a.Action.Kind} {a.Action.Target}: {why}");
        }

        /// <summary>The human's action is advanced per tick by the client-facing sim loop.</summary>
        public void StepHuman(Adventurer h)
        {
            if (h.Action.Kind == ActionKind.None || _s.Tick < h.NextWakeTick) return;
            long wait = Step(h, out var r);
            h.NextWakeTick = _s.Tick + Math.Max(1, wait);
            if (r != StepResult.Continue) { ReleaseNode(h); h.Action = new ActionState(); }
        }

        public void ReleaseNode(Adventurer a)
        {
            var act = a.Action;
            if (act.Kind == ActionKind.Gather && act.NodeIndex >= 0) _s.LeaveNode(a);
            if (act.Kind == ActionKind.Fight && !Delving.IsDelve(act) && act.NodeIndex >= 0 && act.Location != null && _s.Db.Monsters.ContainsKey(act.Target ?? ""))
            {
                var m = _s.Monster(a.World, act.Location, act.Target, act.NodeIndex);
                if (m.EngagedBy == a.Id) m.EngagedBy = -1;
            }
        }

        // ---------------- travel ----------------
        public void BeginTravel(Adventurer a, string dest, string reason)
        {
            var route = Db.Route(a.Location ?? Db.SpawnLocation, dest);
            float dist = Db.Distance(a.Location ?? Db.SpawnLocation, dest);
            a.Action = new ActionState
            {
                Kind = ActionKind.Travel, Location = dest, Route = route, StartTick = _s.Tick,
                EndTick = _s.Tick + Math.Max(2, (long)(dist / (Simulation.TravelMetersPerTick * GameRules.AgilitySpeed(a)))), Reason = reason
            };
            if (Diagnostics.GoalChoice.Enabled && !a.IsHuman) Diagnostics.GoalChoice.Trip(a.Current?.Kind.ToString(), reason, a.Action.EndTick - a.Action.StartTick);
        }

        /// <summary>Free supplies from a tutor (the same rule for everyone; a short cooldown stops it being a coin mill).</summary>
        public bool TakeSupplies(Adventurer a, string npcId, out string msg)
        {
            msg = null;
            if (!Db.Npcs.TryGetValue(npcId, out var npc) || !Db.NpcLocation.TryGetValue(npcId, out var where) || where != a.Location) { msg = "There's nobody here to ask."; return false; }
            if (npc.Supplies.Count == 0) { msg = $"{npc.Name} has nothing to hand out."; return false; }
            if (a.TutorTicks.TryGetValue(npcId, out var last) && _s.Tick - last < GameRules.TutorCooldownTicks) { msg = $"{npc.Name}: \"I've just given you a kit. Come back in a little while.\""; return false; }
            var give = GameRules.TutorSupplies(Db, a, npc);
            if (give.Count == 0)
            {
                bool outgrown = npc.Supplies.All(sp => sp.Skill != null && a.Skills.Level(sp.Skill) >= sp.Below);
                msg = outgrown ? $"{npc.Name}: \"You've outgrown my starter kit. The shops on the mainland will serve you better.\"" : $"{npc.Name}: \"You've already got everything I hand out.\"";
                return false;
            }
            if (a.Inv.FreeSlots < give.Count(g => !Db.Items[g.Item].Stackable || !a.Inv.Has(g.Item))) { msg = "Make some room in your pack first."; return false; }
            foreach (var g in give) _s.Give(a, g.Item, g.Qty);
            a.TutorTicks[npcId] = _s.Tick;
            msg = $"{npc.Name} hands you " + string.Join(", ", give.Select(g => g.Qty > 1 ? $"{g.Qty}x {Db.ItemName(g.Item)}" : Db.ItemName(g.Item))) + ".";
            a.Log(_s.Tick, $"Got starter supplies from {npc.Name}");
            return true;
        }

        /// <summary>Take the ferry from here to where it sails (free).</summary>
        public bool TakeFerry(Adventurer a, out string msg)
        {
            msg = null;
            var here = a.Location != null && Db.Locations.TryGetValue(a.Location, out var l) ? l : null;
            if (here?.Ferry == null) { msg = "There's no ferry here."; return false; }
            a.Location = here.Ferry;
            a.KnownLocations.Add(here.Ferry);
            msg = $"The ferry carries you across to {Db.LocName(here.Ferry)}.";
            return true;
        }

        // ---------------- utility spells ----------------
        long Cast(Adventurer a, out StepResult r)
        {
            var act = a.Action;
            r = StepResult.Continue;
            if (!Db.UtilitySpells.TryGetValue(act.Target ?? "", out var s)) { r = StepResult.Failed; Fail(a, "no such spell"); return 1; }
            if (!CastOnce(a, s, act.Item, out var msg))
            {
                r = act.Done > 0 ? StepResult.Completed : StepResult.Failed;
                if (r == StepResult.Failed) Fail(a, msg);
                return 1;
            }
            act.Done++;
            if (a.IsHuman) LastMessage = msg;
            if (s.Kind == "teleport" || act.Done >= Math.Max(1, act.Count)) r = StepResult.Completed;
            return s.Kind == "teleport" ? 3 : 5;   // alchemy: a cast every five ticks
        }

        /// <summary>Cast a teleport or alchemy spell once: runes are used up, Magic is trained, and the effect follows the same rule for everyone.</summary>
        public bool CastOnce(Adventurer a, SpellDef s, string item, out string msg)
        {
            if (!GameRules.CanCast(Db, a, s, item, out msg)) return false;
            var free = GameRules.ProvidedRunes(Db, a);
            foreach (var rn in s.Runes) if (!free.Contains(rn.Item)) { a.Inv.Remove(rn.Item, rn.Qty); _s.Ledger.Used(rn.Item, rn.Qty); }
            _s.AddXp(a, SkillIds.Magic, s.Xp);
            if (!a.IsHuman) _s.AiCasts[s.Name] = (_s.AiCasts.TryGetValue(s.Name, out var nc) ? nc : 0) + 1;
            if (s.Kind == "teleport")
            {
                a.Location = s.Destination;
                a.KnownLocations.Add(s.Destination);
                msg = $"You cast {s.Name} and arrive at {Db.LocName(s.Destination)}.";
                return true;
            }
            int coins = GameRules.AlchemyCoins(Db, s, item);
            a.Inv.Remove(item, 1);
            _s.Ledger.Used(item, 1);
            _s.State.EconomyToday.ItemsDestroyed++;
            _s.ReceiveCoins(a, coins, false);
            _s.CoinsCreated(coins, "alchemy");
            msg = $"Your {Db.ItemName(item)} turns into {coins:N0} coins.";
            return true;
        }

        /// <summary>Pay the waystone fee (coins leave the realm) and arrive at another stone.</summary>
        public bool Teleport(Adventurer a, string to, out string msg)
        {
            msg = null;
            if (!GameRules.HasWaystone(Db, a, a.Location)) { msg = "There's no waystone here."; return false; }
            if (!GameRules.HasWaystone(Db, a, to) || to == a.Location) { msg = "That isn't a waystone you can reach."; return false; }
            int fee = GameRules.WaystoneFee(Db, a.Location, to);
            if (!_s.PayCoins(a, fee, true)) { msg = $"The waystone keeper wants {fee:N0} coins."; return false; }
            _s.CoinsDestroyed(fee, "waystone fees");
            a.Location = to;
            a.KnownLocations.Add(to);
            msg = $"You pay {fee:N0} coins and step through to {Db.LocName(to)}.";
            return true;
        }

        /// <summary>A task board hands out a monster the adventurer can actually beat. Swapping an unfinished task costs a fee (a coin sink).</summary>
        public bool TakeSlayingTask(Adventurer a, out string msg)
        {
            msg = null;
            if (a.Location == null || !Db.Locations[a.Location].Stations.Contains(GameRules.TaskBoard)) { msg = "There's no task board here."; return false; }
            if (a.SlayTask != null && a.SlayLeft > 0)
            {
                if (!_s.PayCoins(a, GameRules.TaskSkipFee, true)) { msg = $"Swapping a task costs {GameRules.TaskSkipFee} coins."; return false; }
                _s.CoinsDestroyed(GameRules.TaskSkipFee, "task swaps");
            }
            var options = Db.Activities.Where(x => x.Kind == ActivityKind.Combat && GameRules.LocationAccessible(Db, a, x.Location))
                .Select(x => Db.Monsters[x.Target]).Distinct()
                .Where(m => m.Id != a.SlayTask && GameRules.CanFight(Db, a, m))
                .Where(m => { GameRules.EstimateFight(Db, a, m, out float ttk, out float dmg); return ttk < 300 && dmg < a.MaxHp * 0.7f; })
                .ToList();
            if (options.Count == 0) { msg = "The board has nothing you could handle yet."; return false; }
            var pick = options[_s.Rng.WeightedIndex(options.Select(m => (float)Math.Sqrt(m.Hitpoints) * (m.SlayLevel > 0 ? 2f : 1f)).ToList())];
            a.SlayTask = pick.Id;
            a.SlayLeft = _s.Rng.Range(12, 30) + a.Skills.Level(GameRules.SlayingSkill) / 4;
            msg = $"New slaying task: kill {a.SlayLeft} {pick.Name}.";
            a.Log(_s.Tick, msg);
            return true;
        }

        void OnSlayingKill(Adventurer a, MonsterDef md)
        {
            if (a.SlayTask != md.Id || a.SlayLeft <= 0) return;
            a.SlayLeft--;
            _s.AddXp(a, GameRules.SlayingSkill, md.Hitpoints * Db.XpRate(GameRules.SlayingSkill));
            if (a.SlayLeft == 0)
            {
                a.SlayTask = null; a.SlayTasksDone++;
                _s.AddXp(a, GameRules.SlayingSkill, md.Hitpoints * 5 * Db.XpRate(GameRules.SlayingSkill));   // completion bonus
                if (a.IsHuman) LastMessage = $"Slaying task complete! ({a.SlayTasksDone} done) Visit a task board for another.";
            }
            else if (a.IsHuman && a.SlayLeft % 5 == 0) LastMessage = $"{a.SlayLeft} {md.Name} left on your slaying task.";
        }

        /// <summary>Caught stealing: the owner takes back what you stole from them, you're roughed up and stunned, and you pay a fine.</summary>
        bool Caught(Adventurer a, ResourceNodeDef n)
        {
            string at = a.Action.Location;
            var back = new List<string>();
            for (int pi = 0; pi < n.Products.Count; pi++)
            {
                var prod = n.Products[pi];
                // they take back what you just lifted from them (one haul of each of their goods); bank often to keep the rest
                int q = Math.Min(GameRules.StolenIn(a, prod), GameRules.TakenBackCap(n, pi));
                if (q <= 0) continue;
                q = a.Inv.Remove(prod, q);
                if (a.Stolen.TryGetValue(prod, out var left)) { left -= q; if (left > 0) a.Stolen[prod] = left; else a.Stolen.Remove(prod); }
                if (prod == "coins") _s.CoinsDestroyed(q, "stolen coins taken back");
                else { _s.State.EconomyToday.ItemsConsumed += q; _s.Ledger.Used(prod, q); }
                back.Add(prod == "coins" ? $"{q} coins" : $"{q} {Db.ItemName(prod).ToLower()}");
            }
            int fine = Math.Min(a.Inv.Count("coins"), GameRules.PickpocketFine(n));
            if (fine > 0) { a.Inv.Remove("coins", fine); _s.CoinsDestroyed(fine, "pickpocket fines"); a.CoinsSpent += fine; }
            int hurt = GameRules.CaughtDamage(a);   // a knock, not a death sentence: never below half your life points
            a.Hitpoints -= hurt;
            bool guard = CallTheGuard(a, at);
            if (a.IsHuman)
                LastMessage = "You're caught!" + (back.Count > 0 ? $" They take back the stolen {string.Join(" and ", back)}." : "")
                            + (hurt > 0 ? $" You take {hurt} damage" : "") + (fine > 0 ? $"{(hurt > 0 ? " and" : " You")} pay a {fine}-coin fine." : hurt > 0 ? "." : "")
                            + (guard ? " A city guard comes for you!" : " Bank stolen goods to keep them.");
            else if (guard) a.Log(_s.Tick, $"Caught stealing at {Db.LocName(at)}; a guard came for them");
            return guard;
        }

        /// <summary>
        /// A guard walking his beat here comes for a thief who's just been caught: a fight he won't finish. He beats them down
        /// to a quarter of their life points and lets them go with a warning (see <see cref="GameRules.ArrestFloor"/>).
        /// </summary>
        /// <summary>
        /// Set upon (by a monster, or a guard who caught them stealing) with a bow and nothing to shoot: draw a melee weapon
        /// from the pack, or fight bare-handed. (A thief with an empty training bow used to fail the fight outright, over and over.)
        /// </summary>
        void DrawForAFight(Adventurer a)
        {
            if (GameRules.CombatReady(Db, a, out _, out _, out _) || a.Gear.Def(Db, EquipSlot.Weapon)?.WeaponStyle != CombatStyle.Ranged) return;
            var melee = a.Inv.Slots.Select(s => Db.Item(s.Id)).Where(d => d != null && d.Slot == EquipSlot.Weapon && d.WeaponStyle == CombatStyle.Melee && GameRules.CanEquip(Db, a, d))
                .OrderByDescending(d => d.AttackBonus + d.StrengthBonus).FirstOrDefault();
            if (melee != null && GameRules.Equip(_s, a, melee.Id)) return;
            if (a.Inv.FreeSlots > 0) GameRules.Unequip(_s, a, EquipSlot.Weapon);
        }

        bool CallTheGuard(Adventurer a, string loc)
        {
            if (loc == null || a.Delve != null || !Db.Locations.TryGetValue(loc, out var l)) return false;
            foreach (var mp in l.Monsters)
            {
                if (!Db.Monsters.TryGetValue(mp.Monster, out var md) || !md.Patrol) continue;
                for (int i = 0; i < mp.Count; i++)
                {
                    var mi = _s.Monster(a.World, loc, md.Id, i);
                    if (mi.RespawnTick > _s.Tick) continue;
                    if (mi.EngagedBy >= 0 && mi.EngagedBy != a.Id && _s.ById.TryGetValue(mi.EngagedBy, out var o) && o.Online && o.World == a.World
                        && o.Action.Kind == ActionKind.Fight && o.Action.Target == md.Id && o.Action.NodeIndex == i && o.Action.Location == loc) continue;   // busy with someone else
                    ReleaseNode(a);
                    mi.EngagedBy = a.Id;
                    if (!a.IsHuman) DrawForAFight(a);
                    a.Action = new ActionState { Kind = ActionKind.Fight, Location = loc, Target = md.Id, NodeIndex = i, Count = 1, StartTick = _s.Tick,
                                                 NextAttackTick = _s.Tick + 2, MonsterNextAttackTick = _s.Tick + 1, Arrest = true, HumanDriven = a.IsHuman,
                                                 Reason = "a guard caught them stealing", ActivityId = $"combat:{md.Id}@{loc}" };
                    return true;
                }
            }
            return false;
        }

        long Travel(Adventurer a, out StepResult r)
        {
            var act = a.Action;
            if (_s.Tick < act.EndTick) { r = StepResult.Continue; return act.EndTick - _s.Tick; }
            if (act.Route != null) foreach (var l in act.Route) a.KnownLocations.Add(l);
            a.Location = act.Location;
            a.KnownLocations.Add(a.Location);
            r = StepResult.Completed;
            return 1;
        }

        // ---------------- gathering ----------------
        public bool CanGather(Adventurer a, ResourceNodeDef n, out string why)
        {
            why = null;
            if (a.Skills.Level(n.Skill) < n.Level) { why = $"You need level {n.Level} {Db.Skills[n.Skill].Name}."; return false; }
            if (!string.IsNullOrEmpty(n.ToolType) && GameRules.CarriedTool(Db, a, n.ToolType) == null) { why = $"You need a {n.ToolType} you can use."; return false; }
            if (!string.IsNullOrEmpty(n.Bait) && !a.Inv.Has(n.Bait)) { why = $"You need {Db.ItemName(n.Bait)}."; return false; }
            if (n.Products.Count > 0 && !a.Inv.CanAdd(Db, n.Products[0], 1)) { why = "Your inventory is full."; return false; }
            return true;
        }

        /// <summary>" You got 3 of its ore and Joren got 5.", or nothing if they had the rock to themselves.</summary>
        string RockTally(Adventurer a, int idx)
        {
            int mine = _s.ShareOf(a.Id, a.World, a.Action.Location, a.Action.Target, idx, out var rival, out int theirs);
            return rival == null ? "" : $" You got {mine} and {rival.Name} got {theirs}.";
        }

        long Gather(Adventurer a, bool fine, out StepResult r)
        {
            var act = a.Action;
            r = StepResult.Continue;
            var n = Db.Nodes[act.Target];
            if (a.Location != act.Location) { r = StepResult.Failed; Fail(a, "not at location"); return 1; }
            if (!CanGather(a, n, out var why)) { r = act.Done > 0 ? StepResult.Completed : StepResult.Failed; if (r == StepResult.Failed) Fail(a, why); return 1; }

            if (act.HumanDriven && act.NodeIndex >= 0 && !_s.NodeAvailable(a.World, act.Location, act.Target, act.NodeIndex) && n.Model == "stall")
            {
                // a robbed stall is restocked in a few moments: the thief lingers and carries on, rather than walking off after every item
                if (act.Fails++ == 0) LastMessage = "The stall is bare. You wait for it to be restocked.";
                return 2;
            }
            act.Fails = act.HumanDriven && act.Fails > 0 && n.Model == "stall" ? 0 : act.Fails;
            if (act.HumanDriven && act.NodeIndex >= 0 && !_s.NodeAvailable(a.World, act.Location, act.Target, act.NodeIndex))
            {
                // the player chose this rock/tree: when it's gone, they stop (like any MMO)
                r = StepResult.Completed; LastMessage = n.HasStock ? GameRules.EmptiedText(n) + RockTally(a, act.NodeIndex) : n.Model == "rock" ? "The rock has been depleted." : "There's nothing left here.";
                return 1;
            }
            if (act.NodeIndex < 0 || !_s.NodeAvailable(a.World, act.Location, act.Target, act.NodeIndex))
            {
                ReleaseNode(a);
                int idx = _s.FindNode(a.World, act.Location, act.Target, a.Id);
                if (idx < 0)
                {
                    act.Fails++;
                    if (act.Fails > (a.IsHuman ? 1000000 : 6)) { r = StepResult.Failed; Fail(a, "all nodes taken or depleted"); _s.Publish(new SimEvent { Type = SimEventType.NodeContested, Actor = a.Id, Location = act.Location, Item = n.Id, World = a.World }); return 1; }
                    act.NodeIndex = -1;
                    return 5;
                }
                act.NodeIndex = idx;
                _s.JoinNode(a);
                if (fine) return 2; // walk to the rock/tree
            }

            if (!a.IsHuman && Sailing.IsVoyage(n))
            {
                // an AI sailor sails a real lap of the course: steering, tacking, rocks and all
                long lap = Sailing.AiLap(_s, a, n);
                act.Done++;
                if ((act.Count > 0 && act.Done >= act.Count) || (act.Count == 0 && act.Done >= 12)) r = StepResult.Completed;
                return lap;
            }
            var tool = GameRules.CarriedTool(Db, a, n.ToolType);
            int lvl = a.Skills.Level(n.Skill);
            float p = GameRules.GatherChance(n, lvl, tool?.ToolTier ?? 1);
            long ticks;
            if (fine)
            {
                if (!_s.Rng.Chance(p))
                {
                    if (n.Skill == "thieving" && _s.Rng.Chance(GameRules.CaughtChance)) { if (Caught(a, n)) return 1; return n.AttemptTicks + GameRules.CaughtStunTicks; }
                    return n.AttemptTicks;
                }
                ticks = n.AttemptTicks;
            }
            else
            {
                long attempts = _s.Rng.AttemptsUntilSuccess(p);
                ticks = attempts * n.AttemptTicks;
                if (n.Skill == "thieving")
                    for (long f = 0; f < Math.Min(attempts - 1, 40); f++)
                        if (_s.Rng.Chance(GameRules.CaughtChance))
                        {
                            if (Caught(a, n)) return Math.Max(1, (f + 1) * n.AttemptTicks);   // a guard has them: no haul this time
                            ticks += GameRules.CaughtStunTicks;
                        }
            }

            int pi = GameRules.ProductIndexFor(n, lvl, _s.Rng);
            string prod = n.Products.Count > 0 ? n.Products[pi] : null;   // agility laps award xp only
            if (!string.IsNullOrEmpty(n.Bait)) { a.Inv.Remove(n.Bait, 1); _s.State.EconomyToday.ItemsConsumed++; _s.Ledger.Used(n.Bait, 1); }
            if (prod != null)
            {
                int qty = pi < n.ProductQty.Count ? Math.Max(1, n.ProductQty[pi]) : 1;
                if (prod == "coins") qty = _s.Rng.Range(Math.Max(1, qty / 2), qty + 1);
                int got = a.Inv.Add(Db, prod, qty);
                if (n.Skill == "thieving") GameRules.MarkStolen(a, prod, got);
                if (prod == "coins") { _s.CoinsCreated(got, "pickpocketing"); a.CoinsEarned += got; }   // pickpocketing brings new coins into the realm
                else { a.CollectionLog.Add(prod); _s.State.EconomyToday.ItemsGathered += got; _s.Ledger.Made(prod, got); }
            }
            _s.AddXp(a, n.Skill, GameRules.ProductXp(n, pi));
            act.Done++;
            int worked = act.NodeIndex;
            bool emptied = n.HasStock ? _s.TakeFromNode(a, act.Location, act.Target, act.NodeIndex) : _s.Rng.Chance(n.DepleteChance);
            if (emptied)
            {
                _s.Deplete(a.World, act.Location, act.Target, act.NodeIndex, n.RespawnTicks);
                ReleaseNode(a);
                act.NodeIndex = -1;
            }
            if ((act.Count > 0 && act.Done >= act.Count) || (prod != null && !a.Inv.CanAdd(Db, n.Products[0], 1))) r = StepResult.Completed;
            if (prod == null && act.Count == 0 && act.Done >= 12 && !act.HumanDriven) r = StepResult.Completed;  // a session of laps, then reconsider
            if (act.HumanDriven && act.NodeIndex < 0) r = StepResult.Completed;
            if (a.IsHuman) LastMessage = prod == null ? $"You complete the {n.Name.ToLower()}." : prod == "coins" ? "You steal some coins. (Stolen until banked.)"
                                       : n.Skill == "thieving" ? $"You steal some {Db.ItemName(prod).ToLower()}. (Stolen until banked.)" : $"You get some {Db.ItemName(prod).ToLower()}.";
            if (a.IsHuman && n.HasStock && emptied) LastMessage += (n.Skill == "woodcutting" ? " The tree falls." : " That was the last of it.") + RockTally(a, worked);
            if (a.IsHuman && prod != null && r == StepResult.Completed && !a.Inv.CanAdd(Db, n.Products[0], 1) && GameRules.SpotRecipe(Db, n) is RecipeDef spot)
                LastMessage = $"Your pack is full. Weave your {Db.ItemName(spot.Inputs[0].Item).ToLower()} into {Db.ItemName(spot.Outputs[0].Item).ToLower()} (Crafting) to make room.";
            return ticks;
        }

        // ---------------- crafting ----------------
        public bool CanCraft(Adventurer a, RecipeDef rc, out string why)
        {
            why = null;
            if (a.Skills.Level(rc.Skill) < rc.Level) { why = $"You need level {rc.Level} {Db.Skills[rc.Skill].Name}."; return false; }
            if (!string.IsNullOrEmpty(rc.Skill2) && a.Skills.Level(rc.Skill2) < rc.Level2) { why = $"You need level {rc.Level2} {Db.Skills[rc.Skill2].Name}."; return false; }
            if (!GameRules.HasRecipeTool(Db, a, rc)) { why = $"You need a {rc.Tool}."; return false; }
            foreach (var i in rc.Inputs)   // never use up what a quest still wants handed in (a goblin banner, an ember core)
            {
                int need = GameRules.QuestNeed(Db, a, i.Item, out var quest);
                if (need > 0 && a.Inv.Count(i.Item) + a.Bank.Count(i.Item) - i.Qty < need) { why = $"You still need your {Db.ItemName(i.Item).ToLower()} for {quest}."; return false; }
            }
            if (rc.Station != "none")
            {
                var l = Db.Locations[a.Location ?? Db.SpawnLocation];
                if (!GameRules.HasStation(Db, a, l.Id, rc.Station)) { why = $"You need to be at a {rc.Station}."; return false; }
            }
            if (GameRules.MaxCraftable(a, rc, a.Inv) <= 0) { why = "You don't have the materials."; return false; }
            int outSlotsNeeded = rc.Outputs.Sum(o => Db.Item(o.Item).Stackable ? (a.Inv.Has(o.Item) ? 0 : 1) : o.Qty);
            int freed = rc.Inputs.Sum(i => Db.Item(i.Item).Stackable ? 0 : i.Qty);
            if (a.Inv.FreeSlots + freed < outSlotsNeeded) { why = "Not enough inventory space."; return false; }
            return true;
        }

        long Craft(Adventurer a, bool fine, out StepResult r)
        {
            var act = a.Action;
            var rc = Db.Recipes[act.Target];
            r = StepResult.Continue;
            long total = 0;
            int units = fine ? 1 : 28;
            for (int u = 0; u < units; u++)
            {
                if (!CanCraft(a, rc, out var why))
                {
                    r = act.Done > 0 ? StepResult.Completed : StepResult.Failed;
                    if (r == StepResult.Failed) Fail(a, why);
                    return Math.Max(1, total);
                }
                CraftOne(a, rc);
                act.Done++;
                total += rc.Ticks;
                if (act.Count > 0 && act.Done >= act.Count) { r = StepResult.Completed; break; }
            }
            return Math.Max(1, total);
        }

        public bool CraftOne(Adventurer a, RecipeDef rc)
        {
            foreach (var i in rc.Inputs) a.Inv.Remove(i.Item, i.Qty);
            _s.State.EconomyToday.ItemsConsumed += rc.Inputs.Sum(i => i.Qty);
            foreach (var i in rc.Inputs) _s.Ledger.Used(i.Item, i.Qty);
            if (rc.CoinCost > 0) { a.Inv.Remove("coins", rc.CoinCost); _s.CoinsDestroyed(rc.CoinCost, "crafting fees"); a.CoinsSpent += rc.CoinCost; _s.Ledger.Spent(a, rc.CoinCost); }
            float fail = GameRules.CraftFailChance(rc, a.Skills.Level(rc.Skill));
            if (_s.Rng.Chance(fail))
            {
                if (!string.IsNullOrEmpty(rc.FailItem)) a.Inv.Add(Db, rc.FailItem, 1);
                _s.State.EconomyToday.ItemsDestroyed++;
                return false;
            }
            foreach (var o in rc.Outputs) { a.Inv.Add(Db, o.Item, o.Qty); a.CollectionLog.Add(o.Item); _s.Ledger.Made(o.Item, o.Qty); }
            _s.State.EconomyToday.ItemsCrafted += rc.Outputs.Sum(o => o.Qty);
            _s.AddXp(a, rc.Skill, rc.Xp);
            if (!string.IsNullOrEmpty(rc.Skill2) && rc.Xp2 > 0) _s.AddXp(a, rc.Skill2, rc.Xp2);
            if (!a.IsHuman && rc.Skill == SkillIds.Magic) _s.AiCasts[rc.Name] = (_s.AiCasts.TryGetValue(rc.Name, out var nc) ? nc : 0) + 1;
            // furniture built in your own house stays there (later builds of the same piece just train)
            if (GameRules.IsFurniture(rc) && a.House != null && a.Location == GameRules.HouseLocation && !a.House.Furniture.Contains(rc.Id))
            {
                a.House.Furniture.Add(rc.Id);
                a.Milestone(_s.Tick, $"Built a {rc.Name.ToLower()} in their house");
                _s.Publish(new SimEvent { Type = SimEventType.HouseBuilt, Actor = a.Id, Text = rc.Name, World = a.World, Location = a.Location });
                if (a.IsHuman) LastMessage = $"You build a {rc.Name.ToLower()} in your house." + (rc.Furniture != "decor" ? " Your house now has " + GameRules.FurniturePerk(rc.Furniture) + "." : "");
            }
            return true;
        }

        // ---------------- combat ----------------
        public float EatThreshold(Adventurer a)
        {
            if (a.IsHuman) return 0.4f;
            float careful = 1f - a.P.RiskTolerance;
            float skill = a.Knowledge;
            return 0.25f + 0.3f * careful * (0.5f + 0.5f * skill);
        }

        long Fight(Adventurer a, bool fine, out StepResult r)
        {
            var act = a.Action;
            r = StepResult.Continue;
            if (a.Location != act.Location) { r = StepResult.Failed; Fail(a, "not at location"); return 1; }
            // ---- inside a Delving dungeon: the monsters are this run's own, everything else is a normal fight ----
            bool delve = Delving.IsDelve(act), fresh = false;
            DelveRun run = a.Delve;
            long walk = 0;
            if (delve)
            {
                if (run == null && !a.IsHuman)
                {
                    run = Delving.Enter(_s, a, Db.Nodes[act.DelveNode], act.Location, out var why);
                    if (run == null) { r = StepResult.Failed; Fail(a, why); return 1; }
                    a.Log(_s.Tick, $"Entered the {Db.Nodes[act.DelveNode].Name} ({run.Rooms} rooms)");
                }
                if (run == null || run.Complete || run.Node != act.DelveNode) { r = run != null && run.Complete ? StepResult.Completed : StepResult.Failed; if (r == StepResult.Failed) Fail(a, "You're not in that dungeon."); return 1; }
                if (act.NodeIndex < 0 || act.NodeIndex >= run.Foes.Count || run.Foes[act.NodeIndex].Dead)
                {
                    if (a.IsHuman && act.Done > 0) { r = StepResult.Completed; return 1; }
                    int next = Delving.NextFoe(run);
                    if (next < 0 && run.Dungeon != null && !a.IsHuman && !run.Complete) { Delving.AiAdvance(_s, a, run); next = Delving.NextFoe(run); }   // on through the floor
                    if (next < 0) { r = StepResult.Completed; return 1; }
                    act.NodeIndex = next; act.Target = run.Foes[next].Monster; fresh = true;
                    if (!a.IsHuman && _s.Tick < run.RoomStartTick) walk = run.RoomStartTick - _s.Tick;   // walking into the next room
                }
            }
            if (!delve && !GameRules.HasKey(Db, a, act.Location)) { r = StepResult.Failed; Fail(a, GameRules.LockedReason(Db, a, act.Location)); return 1; }
            var md = Db.Monsters[act.Target];
            if (!GameRules.CombatReady(Db, a, out var style, out var spell, out var reason))
            {
                r = act.Done > 0 ? StepResult.Completed : StepResult.Failed;
                if (act.Done > 0) a.Log(_s.Tick, $"Stopped fighting {md.Name}s: {reason}");   // ran out of arrows/runes after some kills: a normal end
                else Fail(a, reason);
                return 1;
            }

            // ---- a raid lair: only a party with enough members here can take the boss on ----
            bool lair = !delve && Raids.IsLair(Db, act.Location);
            if (lair && !Raids.PartyReady(_s, a, act.Location, out var notReady))
            {
                if (a.IsHuman) { r = StepResult.Failed; Fail(a, notReady); return 1; }
                if (act.EndTick == 0) act.EndTick = _s.Tick + 20 * Simulation.TicksPerMinute;
                // the boss just fell to this group (which breaks up once it's down): the raid is over, not a failure
                if (a.LastRaidTick > 0 && _s.Tick - a.LastRaidTick < 10 * Simulation.TicksPerMinute) { r = StepResult.Completed; return 1; }
                // the group fell apart (members logged out or gave up): stop waiting, so the leader can recruit again
                Raids.Prune(_s, _s.Groups.PartyOf(a));
                var wp = _s.Groups.PartyOf(a);
                if (wp == null || _s.Groups.PresentAt(wp, a.World, act.Location) + Raids.OnTheirWay(_s, a, act.Location) < Db.Locations[act.Location].MinParty)
                {
                    Diagnostics.RaidDiag.Note(wp == null ? "fell apart: no party" : $"fell apart: party {wp.Members.Count}, here {_s.Groups.PresentAt(wp, a.World, act.Location)}, coming {Raids.OnTheirWay(_s, a, act.Location)}");
                    if (wp != null && Diagnostics.RaidDiag.Enabled)
                        foreach (var m in _s.Groups.Members(wp).Where(m => m != a && m.Location != act.Location && m.Current != null && m.Current.Kind != GoalKind.Raid))
                            Diagnostics.RaidDiag.Sample($"{m.Name} (leader {(wp.Leader == m.Id ? "yes" : "no")}, goal {m.Current.Describe(Db)}): " + string.Join(" | ", m.Decisions.Skip(Math.Max(0, m.Decisions.Count - 8)).Select(d => $"[{d.Tick / Simulation.TicksPerMinute}m] {d.Text}")));
                    if (wp != null && Diagnostics.RaidDiag.Enabled)
                        foreach (var m in _s.Groups.Members(wp).Where(m => m != a && m.Location != act.Location))
                            Diagnostics.RaidDiag.Note("  not coming: " + (!m.Online ? "offline" : m.World != a.World ? "other world" : m.Current == null ? "no goal, doing " + m.Action.Kind + " " + m.Action.Reason : m.Current.Kind != GoalKind.Raid ? "goal " + m.Current.Kind : m.Current.Item != act.Location ? "other lair" : "?"));
                    r = StepResult.Failed; Fail(a, "the raid party fell apart"); return 1;
                }
                // keep waiting (up to 40 minutes more) while enough of the party is still on its way
                if (_s.Tick > act.EndTick && act.Fails < 4 && _s.Groups.PresentAt(_s.Groups.PartyOf(a), a.World, act.Location) + Raids.OnTheirWay(_s, a, act.Location) >= Db.Locations[act.Location].MinParty)
                { act.EndTick = _s.Tick + 10 * Simulation.TicksPerMinute; act.Fails++; }
                if (_s.Tick > act.EndTick && Diagnostics.RaidDiag.Enabled)
                {
                    var dp = _s.Groups.PartyOf(a);
                    if (dp == null) Diagnostics.RaidDiag.Note("fail: no party any more");
                    else
                    {
                        Diagnostics.RaidDiag.Note($"fail: party of {dp.Members.Count}, {_s.Groups.PresentAt(dp, a.World, act.Location)} here, needs {Db.Locations[act.Location].MinParty}, leader {(dp.Leader == a.Id ? "me" : "other")}");
                        foreach (var m in _s.Groups.Members(dp).Where(m => m != a && m.Location != act.Location))
                            Diagnostics.RaidDiag.Note("absent: " + (!m.Online ? "offline" : m.World != a.World ? "other world" : m.Current == null || m.Current.Kind != GoalKind.Raid ? "other goal " + (m.Current?.Kind.ToString() ?? "none") : $"{m.Action.Kind} {m.Action.Reason}"));
                    }
                }
                if (_s.Tick > act.EndTick) { r = StepResult.Failed; Fail(a, "the raid party never gathered"); if (a.Current?.Kind == GoalKind.Raid) _s.Director.Demand.Failed(a.Current); return 1; }
                act.Reason = "waiting for the raid party";
                return 30;
            }
            // an open-world monster the party fights together: whoever swings first tanks it (it attacks only them, the kill is theirs)
            bool tanked = !delve && !lair && Raids.SharesFights(_s, a, act.Location);

            if (delve ? fresh : act.NodeIndex < 0 || _s.Monster(a.World, act.Location, act.Target, act.NodeIndex).RespawnTick > _s.Tick)
            {
                // the player's own target fell to a party member's blow: this fight is over
                if (a.IsHuman && act.NodeIndex >= 0 && tanked) { r = StepResult.Completed; return 1; }
                if (!delve)
                {
                    int idx = _s.FindMonster(a.World, act.Location, act.Target, a.Id);
                    if (idx < 0 && lair) { r = StepResult.Completed; return 1; }   // the boss is down (or not back yet): the raid is over for now
                    if (idx < 0)
                    {
                        act.Fails++;
                        if (!a.IsHuman && act.Fails > 8) { r = StepResult.Failed; Fail(a, "no free monsters"); _s.Director.Demand.NoteContested($"combat:{act.Target}@{act.Location}", a.World); return 1; }
                        act.NodeIndex = -1;
                        return 5;
                    }
                    act.NodeIndex = idx;
                    _s.Monster(a.World, act.Location, act.Target, idx).EngagedBy = a.Id;
                }
                act.NextAttackTick = _s.Tick + walk + (fine ? 2 : 0);
                // experienced fighters drink a carried potion when a fight starts and no boost is active
                if (!a.IsHuman && a.Boosts.Count == 0 && a.Knowledge > 0.25f)
                {
                    var pot = a.Inv.Slots.Select(sl => Db.Item(sl.Id)).FirstOrDefault(d => GameRules.IsPotion(d) && d.BoostSkills.Contains(GameRules.OffenceSkill(a, style)) || GameRules.IsPotion(d) && style == CombatStyle.Melee && (d.BoostSkills.Contains(SkillIds.Strength) || d.BoostSkills.Contains(SkillIds.Defense)));
                    if (pot != null) GameRules.Drink(_s, a, pot.Id);
                }
                // and call out a familiar / thrall they carry when none is with them
                if (!a.IsHuman)
                    foreach (var sl in a.Inv.Slots.ToList())
                    {
                        var cd = Db.Item(sl.Id);
                        if (!GameRules.IsCompanion(cd) || !GameRules.MeetsReqs(a, cd.EquipReqs)) continue;
                        var cur = GameRules.IsThrall(cd) ? a.Thrall : a.Familiar;
                        if (cur == null || !cur.Active(_s.Tick)) GameRules.Drink(_s, a, sl.Id);
                    }
                // the same prayers the player can use: pick offensive ones, and a ward or defence prayer if it hurts
                if (!a.IsHuman && a.ActivePrayers.Count == 0 && a.Knowledge > 0.2f && a.PrayerPoints >= 1)
                {
                    GameRules.EstimateFight(Db, a, md, out _, out float hurt);
                    GameRules.AutoPrayers(Db, a, style, md, hurt > a.MaxHp * 0.15f);
                    a.PrayerTick = _s.Tick;
                }
                if (!a.IsHuman && a.PrayerPoints < GameRules.MaxPrayer(a) * 0.2f)
                {
                    var tonic = a.Inv.Slots.Select(sl => Db.Item(sl.Id)).FirstOrDefault(d => d != null && d.RestorePrayerFlat > 0);
                    if (tonic != null) GameRules.Drink(_s, a, tonic.Id);
                }
                act.MonsterNextAttackTick = _s.Tick + walk + (fine ? 3 : 1);
                if (fine) return 2 + walk;
            }
            var mi = delve ? run.Foes[act.NodeIndex].M : _s.Monster(a.World, act.Location, act.Target, act.NodeIndex);
            mi.EngagedBy = a.Id;
            int spread = lair ? Raids.Fighters(_s, a, act.Location, act.Target) : 1;   // the boss splits its attacks between everyone on it
            int weaponSpeed = a.Gear.Def(Db, EquipSlot.Weapon)?.AttackSpeed ?? 4;
            if (style == CombatStyle.Magic) weaponSpeed = spell?.Speed ?? 5;

            long t = fine ? _s.Tick : Math.Max(_s.Tick, Math.Min(act.NextAttackTick, act.MonsterNextAttackTick));
            long start = _s.Tick;
            int guard = 0;
            while (guard++ < 2000)
            {
                // ---- eat ----
                if (a.Hitpoints < a.MaxHp * EatThreshold(a))
                {
                    var food = GameRules.BestFood(Db, a.Inv);
                    if (food != null)
                    {
                        a.Inv.Remove(food, 1);
                        _s.State.EconomyToday.ItemsConsumed++; _s.Ledger.Used(food, 1);
                        a.Hitpoints = Math.Min(a.MaxHp, a.Hitpoints + Db.Item(food).Heal);
                        act.NextAttackTick = Math.Max(act.NextAttackTick, t + 2);
                    }
                    else if (!a.IsHuman && a.Hitpoints < a.MaxHp * 0.3f * (0.4f + a.Knowledge))
                    {
                        mi.EngagedBy = -1;
                        r = StepResult.Completed; act.Reason = "retreating: out of food";
                        a.Log(_s.Tick, $"Retreated from {md.Name} at {a.Hitpoints} hp with no food");
                        return Math.Max(1, t - start + 1);
                    }
                }
                // ---- player attacks ----
                if (t >= act.NextAttackTick && (!fine || InAttackReach?.Invoke(a, style) != false))
                {
                    if (style == CombatStyle.Ranged)
                    {
                        if (!GameRules.CanUseRanged(Db, a)) { r = StepResult.Completed; return Math.Max(1, t - start + 1); }
                        if (!_s.Rng.Chance(GameRules.AmmoRecoverChance(Db, a)))   // a quiver may catch the arrow
                        {
                            if (a.Gear.Worn.TryGetValue(EquipSlot.Ammo, out var ammoId)) _s.Ledger.Used(ammoId, 1);
                            a.Gear.AmmoQty--; _s.State.EconomyToday.ItemsConsumed++;
                            if (a.Gear.AmmoQty <= 0) a.Gear.Worn.Remove(EquipSlot.Ammo);
                        }
                    }
                    if (style == CombatStyle.Magic)
                    {
                        if (!GameRules.HasRunesFor(Db, a, spell, 1)) { r = StepResult.Completed; return Math.Max(1, t - start + 1); }
                        GameRules.ConsumeRunes(Db, a, spell); _s.State.EconomyToday.ItemsConsumed += spell.Runes.Count;
                        foreach (var rq in spell.Runes) _s.Ledger.Used(rq.Item, rq.Qty);
                        _s.AddXp(a, SkillIds.Magic, spell.Xp);
                    }
                    if (tanked && mi.Tank != a.Id && Raids.TankOf(_s, mi, a.World, act.Location, act.Target, act.NodeIndex) == null) mi.Tank = a.Id;   // first swing: it turns on you
                    float ph = GameRules.HitChance(GameRules.AttackRoll(Db, a, style, spell), GameRules.MonsterDefenseRoll(md, style));
                    int dmg = _s.Rng.Chance(ph) ? _s.Rng.Range(0, GameRules.MaxHit(Db, a, style, spell) + 1) : 0;
                    dmg = Math.Min(dmg, mi.Hp);
                    mi.Hp -= dmg;
                    if (lair) Raids.RecordHit(mi, a, dmg);
                    act.Price = dmg; // last hit, read by the client for hitsplats
                    act.LastAttackTick = t;
                    if (dmg > 0) GiveCombatXp(a, style, dmg);
                    if (dmg > 0 && style == CombatStyle.Magic && spell.Slow > 0) act.MonsterNextAttackTick += spell.Slow;   // water spells: the foe staggers
                    if (dmg > 0) a.Hitpoints = Math.Min(a.MaxHp, a.Hitpoints + GameRules.PrayerShare(Db, a, p => p.HealPct, dmg, _s.Rng));   // Soul Siphon
                    act.NextAttackTick = t + weaponSpeed;
                    if (mi.Hp <= 0) return Killed(a, md, mi, run, fine, t - start, out r);
                }
                // ---- familiar / thrall attacks ----
                foreach (var c in GameRules.Companions(a, t))
                {
                    if (t < c.NextHit) continue;
                    var cd = Db.Item(c.Item);
                    int cdmg = Math.Min(GameRules.CompanionHit(_s, cd, md), mi.Hp);
                    mi.Hp -= cdmg;
                    if (lair) Raids.RecordHit(mi, a, cdmg);
                    c.LastHit = cdmg; c.LastHitTick = t;
                    c.NextHit = t + Math.Max(1, cd.CompanionSpeed);
                }
                if (mi.Hp <= 0) return Killed(a, md, mi, run, fine, t - start, out r);
                // ---- monster attacks ----
                // fought together, it only goes for its tank (whoever swung first) while they're still on it
                bool onMe = !tanked || mi.Tank < 0 || mi.Tank == a.Id || Raids.TankOf(_s, mi, a.World, act.Location, act.Target, act.NodeIndex) == null;
                if (!onMe && t >= act.MonsterNextAttackTick) act.MonsterNextAttackTick = t + md.AttackSpeed;
                else if (t >= act.MonsterNextAttackTick && (!fine || InAttackReach?.Invoke(a, md.AttackStyle) != false))
                {
                    float mh = GameRules.HitChance(GameRules.MonsterAttackRoll(md), GameRules.DefenseRoll(Db, a, md.AttackStyle));
                    int dmg = _s.Rng.Chance(mh) ? _s.Rng.Range(0, md.MaxHit + 1) : 0;
                    if (dmg > 0 && GameRules.Protected(Db, a, md.AttackStyle)) dmg = (int)(dmg * 0.4f);   // protection ward
                    _s.AddXp(a, SkillIds.Defense, GameRules.BlockXp(Db, md, dmg == 0));   // Defence learns from being attacked, whatever your style
                    if (act.Arrest) dmg = Math.Min(dmg, Math.Max(0, a.Hitpoints - GameRules.ArrestFloor(a)));   // a beating, never a death
                    a.Hitpoints -= dmg;
                    act.MonsterHp = dmg; // last monster hit (client hitsplat)
                    act.LastMonsterAttackTick = t;
                    act.MonsterNextAttackTick = t + md.AttackSpeed * spread;
                    if (act.Arrest && a.Hitpoints <= GameRules.ArrestFloor(a))
                    {
                        // beaten down: he lets you go with a warning (and the guard is free again)
                        mi.EngagedBy = -1;
                        if (a.IsHuman) LastMessage = $"The {md.Name.ToLower()} knocks you down and lets you go with a warning. Mind your fingers in the city.";
                        else a.Log(_s.Tick, $"Beaten down by a {md.Name.ToLower()} for stealing and let go");
                        a.Action = new ActionState { Kind = ActionKind.Idle, Location = act.Location, EndTick = t + GameRules.CaughtStunTicks, Reason = "getting back up after a beating" };
                        r = StepResult.Continue; return Math.Max(1, t - start + 1);
                    }
                    if (a.Hitpoints <= 0) { Die(a, md); r = StepResult.Failed; return 3; }
                    int thorns = Math.Min(mi.Hp, GameRules.PrayerShare(Db, a, p => p.ReflectPct, dmg, _s.Rng));   // Thornmantle
                    if (thorns > 0)
                    {
                        mi.Hp -= thorns;
                        if (lair) Raids.RecordHit(mi, a, thorns);
                        if (mi.Hp <= 0) return Killed(a, md, mi, run, fine, t - start, out r);
                    }
                }
                long next = Math.Min(act.NextAttackTick, act.MonsterNextAttackTick);
                foreach (var c in GameRules.Companions(a, t)) next = Math.Min(next, Math.Max(t + 1, c.NextHit));
                if (fine) return Math.Max(1, next - _s.Tick);
                t = Math.Max(t + 1, next);
                if (lair && t - start >= Raids.SliceTicks) return Math.Max(1, t - start);   // let the rest of the party take their turns
            }
            return Math.Max(1, t - start);
        }

        long Killed(Adventurer a, MonsterDef md, MonsterInstance mi, DelveRun run, bool fine, long spent, out StepResult r)
        {
            var act = a.Action;
            r = StepResult.Continue;
            OnKill(a, md, mi);
            act.Done++;
            act.NodeIndex = -1;
            bool stop;
            long extra = 0;
            if (Delving.IsDelve(act) && run != null)
            {
                // a dungeon: loot that doesn't fit is left behind, the run goes on room by room until the boss falls
                extra = Delving.OnFoeKilled(_s, a, run, out bool finished, out var dmsg);
                if (dmsg != null) { if (a.IsHuman) LastMessage = dmsg; else if (finished) a.Log(_s.Tick, dmsg); }
                stop = finished || a.IsHuman;
                if (!a.IsHuman && !finished && GameRules.FoodCount(Db, a.Inv) == 0 && a.Hitpoints < a.MaxHp * 0.5f)
                {
                    // out of food: catch their breath before the next fight (life points come back a point a minute, anywhere).
                    // The rest doesn't count toward the next room's Delving XP. Only a very long rest makes them give up.
                    int want = (int)(a.MaxHp * 0.8f) - a.Hitpoints;
                    long rest = (long)Math.Ceiling(want / Math.Max(0.1, GameRules.RegenMult(Db, a))) * Simulation.TicksPerMinute;
                    if (rest <= 20 * Simulation.TicksPerMinute)
                    {
                        extra += rest;
                        run.RoomStartTick += rest;
                        a.Log(_s.Tick, $"Rested in the {Db.Nodes[run.Node].Name} ({rest / Simulation.TicksPerMinute} min) before pressing on");
                    }
                    else { stop = true; a.Log(_s.Tick, $"Left the {Db.Nodes[run.Node].Name} early: low on life points and out of food"); }
                }
            }
            else
            {
                stop = (act.Count > 0 && act.Done >= act.Count) || (a.Inv.IsFull && !a.IsHuman) || a.IsHuman;
                if (!a.IsHuman && GameRules.FoodCount(Db, a.Inv) == 0 && a.Hitpoints < a.MaxHp * 0.5f) stop = true;
            }
            if (stop) r = StepResult.Completed;
            return Math.Max(1, spent + (fine ? 2 : 3) + extra);
        }

        // ---------------- duels (lawless zones) ----------------
        /// <summary>
        /// A fight between two adventurers. With the human involved each side swings on its own timer, tick by tick;
        /// between two AI the whole fight is played out at once with the same rules.
        /// </summary>
        long Duel(Adventurer a, bool fine, out StepResult r)
        {
            var act = a.Action;
            r = StepResult.Continue;
            int oid = Pvp.Opponent(act);
            if (!_s.ById.TryGetValue(oid, out var b) || !b.Online || b.World != a.World || b.Location != a.Location || a.Location != act.Location
                || !Pvp.IsLawless(Db, a.World, a.Location) || b.Hitpoints <= 0 || (b.Action.Kind == ActionKind.Travel && !b.IsHuman))
            {
                if (a.IsHuman && b != null) LastMessage = $"{b.Name} got away.";
                else if (b != null) a.Log(_s.Tick, $"{b.Name} got away");
                r = StepResult.Completed; return 1;
            }
            bool live = a.IsHuman || b.IsHuman;
            var bAct = b.Action.Kind == ActionKind.Duel && Pvp.Opponent(b.Action) == a.Id ? b.Action : null;
            long start = _s.Tick, t = _s.Tick;
            for (int guard = 0; guard < 3000; guard++)
            {
                if (DuelTurn(a, b, act, t, out bool aDone))
                {
                    if (a.Action != act && a.Action.Kind == ActionKind.Travel) { r = StepResult.Continue; return 1; }   // ran for it: keep travelling
                    r = aDone ? StepResult.Completed : StepResult.Failed; return Math.Max(1, t - start + 2);
                }
                if (live) return Math.Max(1, act.NextAttackTick - _s.Tick);
                if (bAct != null && DuelTurn(b, a, bAct, t, out bool bDone)) { r = bDone ? StepResult.Failed : StepResult.Completed; return Math.Max(1, t - start + 2); }
                if (b.Action.Kind == ActionKind.Travel) { r = StepResult.Completed; return Math.Max(1, t - start + 1); }   // they ran
                if (a.Action != act) { r = StepResult.Completed; return Math.Max(1, t - start + 1); }                      // we ran
                long next = act.NextAttackTick;
                if (bAct != null) next = Math.Min(next, bAct.NextAttackTick);
                t = Math.Max(t + 1, next);
            }
            r = StepResult.Completed;
            return Math.Max(1, t - start);
        }

        /// <summary>One side's moment in a duel: eat if hurt, run if beaten, swing if ready. True when the duel is over (won = this side won).</summary>
        bool DuelTurn(Adventurer att, Adventurer def, ActionState aAct, long t, out bool won)
        {
            won = false;
            if (att.Hitpoints < att.MaxHp * EatThreshold(att))
            {
                var food = GameRules.BestFood(Db, att.Inv);
                if (food != null)
                {
                    att.Inv.Remove(food, 1);
                    _s.State.EconomyToday.ItemsConsumed++; _s.Ledger.Used(food, 1);
                    att.Hitpoints = Math.Min(att.MaxHp, att.Hitpoints + Db.Item(food).Heal);
                    aAct.NextAttackTick = Math.Max(aAct.NextAttackTick, t + 2);
                }
                else if (!att.IsHuman && att.Hitpoints < att.MaxHp * 0.3f && _s.Rng.Chance(0.5 - att.P.RiskTolerance * 0.3))
                {
                    Pvp.Flee(_s, att, def);
                    return true;
                }
            }
            if (t < aAct.NextAttackTick) return false;
            if (!GameRules.CombatReady(Db, att, out var style, out var spell, out var why))
            {
                if (att.IsHuman) { LastMessage = why; return true; }
                Pvp.Flee(_s, att, def); return true;
            }
            if (style == CombatStyle.Ranged && !_s.Rng.Chance(GameRules.AmmoRecoverChance(Db, att)))
            {
                if (att.Gear.Worn.TryGetValue(EquipSlot.Ammo, out var ammoId)) _s.Ledger.Used(ammoId, 1);
                att.Gear.AmmoQty--; _s.State.EconomyToday.ItemsConsumed++;
                if (att.Gear.AmmoQty <= 0) att.Gear.Worn.Remove(EquipSlot.Ammo);
            }
            if (style == CombatStyle.Magic)
            {
                GameRules.ConsumeRunes(Db, att, spell); _s.State.EconomyToday.ItemsConsumed += spell.Runes.Count;
                foreach (var rq in spell.Runes) _s.Ledger.Used(rq.Item, rq.Qty);
                _s.AddXp(att, SkillIds.Magic, spell.Xp);
            }
            float ph = GameRules.HitChance(GameRules.AttackRoll(Db, att, style, spell), GameRules.DefenseRoll(Db, def, style));
            int dmg = _s.Rng.Chance(ph) ? _s.Rng.Range(0, GameRules.MaxHit(Db, att, style, spell) + 1) : 0;
            if (dmg > 0 && GameRules.Protected(Db, def, style)) dmg = (int)(dmg * 0.6f);   // wards do less against a person than a beast
            dmg = Math.Min(dmg, Math.Max(0, def.Hitpoints));
            def.Hitpoints -= dmg;
            aAct.Price = dmg; aAct.LastAttackTick = t;
            def.Action.MonsterHp = dmg; def.Action.LastMonsterAttackTick = t;   // the hit the defender takes (client hitsplat)
            if (dmg > 0) GiveCombatXp(att, style, dmg);
            if (dmg > 0) att.Hitpoints = Math.Min(att.MaxHp, att.Hitpoints + GameRules.PrayerShare(Db, att, p => p.HealPct, dmg, _s.Rng));
            int speed = style == CombatStyle.Magic ? spell?.Speed ?? 5 : att.Gear.Def(Db, EquipSlot.Weapon)?.AttackSpeed ?? 4;
            aAct.NextAttackTick = t + speed;
            if (def.Hitpoints <= 0) { Pvp.Kill(_s, att, def); won = true; return true; }
            if (!def.IsHuman && Pvp.Opponent(def.Action) != att.Id && def.Action.Kind != ActionKind.Travel) Pvp.Defend(_s, def, att);
            return false;
        }

        void GiveCombatXp(Adventurer a, CombatStyle style, int dmg)
        {
            string skill = GameRules.CombatXpSkill(a, style);
            _s.AddXp(a, skill, dmg * (style == CombatStyle.Magic ? 2 : 4) * Db.XpRate(skill));
            _s.AddXp(a, SkillIds.Constitution, dmg * 1.33 * Db.XpRate(SkillIds.Constitution));
        }

        void OnKill(Adventurer a, MonsterDef md, MonsterInstance mi)
        {
            mi.RespawnTick = _s.Tick + md.RespawnTicks;
            mi.EngagedBy = -1;
            _s.Events.OnKill(a);
            string loc = a.Action.Location;
            if (Raids.IsLair(Db, loc) && !Delving.IsDelve(a.Action))
            {
                // a raid boss: everyone who did a real share of the work rolls the drop table for themselves
                var helpers = Raids.Helpers(_s, a, md, mi, loc);
                foreach (var h in helpers) { KillCredit(h, md, loc); h.RaidKills++; if (h.IsHuman) LastMessage = $"The {md.Name} falls! Your share of the loot is in your pack."; }
                a.RaidKills++;
                var party = _s.Groups.PartyOf(a);
                var names = new[] { a }.Concat(helpers).Select(x => x.Name).ToList();
                foreach (var x in new[] { a }.Concat(helpers))
                {
                    var c = _s.Groups.ClanOf(x); if (c != null) c.RaidKills++;
                    x.LastRaidTick = _s.Tick;
                    if (x.Current != null && x.Current.Kind == GoalKind.Raid && x.Current.Item == loc) x.Current.Cycles++;
                }
                _s.Publish(new SimEvent { Type = SimEventType.RaidCleared, Actor = a.Id, Monster = md.Id, Location = loc, World = a.World, Value = names.Count, Text = string.Join(", ", names) });
                mi.Hits = null;
                KillCredit(a, md, loc);
                // an AI-led raid group breaks up once the boss is down (a human's party stays together)
                if (party != null && party.Purpose.StartsWith("raid:") && _s.ById.TryGetValue(party.Leader, out var lead) && !lead.IsHuman) _s.Groups.Disband(party);
                return;
            }
            // fought together in the open world: the kill (count, loot, quest and Slaying credit) goes to whoever swung first
            var tank = Delving.IsDelve(a.Action) ? null : Raids.TankOf(_s, mi, a.World, loc, md.Id, a.Action.NodeIndex);
            mi.Tank = -1;
            if (tank != null && tank != a && Raids.FightTogether(_s, a, tank, loc))
            {
                KillCredit(tank, md, loc);
                if (tank.IsHuman) LastMessage = $"{a.Name} finishes off the {md.Name}. You hit it first, so the loot is yours.";
                else if (a.IsHuman) LastMessage = $"The {md.Name} falls. {tank.Name} hit it first, so the loot is theirs.";
                return;
            }
            KillCredit(a, md, loc);
        }

        /// <summary>One adventurer's credit for a kill: kill count, their own roll on the drop table, quests and Slaying.</summary>
        void KillCredit(Adventurer a, MonsterDef md, string loc)
        {
            a.KillCounts[md.Id] = (a.KillCounts.TryGetValue(md.Id, out var k) ? k : 0) + 1;
            var drops = new List<ItemQty>();
            foreach (var l in md.Always) drops.Add(new ItemQty(l.Item, _s.Rng.Range(l.Min, l.Max + 1)));
            for (int i = 0; i < md.DropRolls; i++)
            {
                if (md.Drops.Count == 0) break;
                var weights = md.Drops.Select(d => (float)d.Weight).ToList();
                weights.Add(md.NothingWeight);
                int pick = _s.Rng.WeightedIndex(weights);
                if (pick < md.Drops.Count) { var d = md.Drops[pick]; drops.Add(new ItemQty(d.Item, _s.Rng.Range(d.Min, d.Max + 1))); }
            }
            bool rare = false;
            if (md.RareChance > 0 && md.Rare.Count > 0 && _s.Rng.Range(0, md.RareChance) == 0)
            {
                var d = md.Rare[_s.Rng.WeightedIndex(md.Rare.Select(x => (float)x.Weight).ToList())];
                drops.Add(new ItemQty(d.Item, _s.Rng.Range(d.Min, d.Max + 1)));
                rare = true;
            }
            _s.Quests.OnKill(a, md.Id, drops);
            OnSlayingKill(a, md);
            foreach (var d in drops)
            {
                if (d.Item != "coins" && AutoBury(a, d.Item, d.Qty)) continue;   // a bone satchel grinds bones as they drop
                int got = a.Inv.Add(Db, d.Item, d.Qty);   // loot that doesn't fit stays on the ground and is lost
                if (got <= 0) continue;
                if (d.Item == "coins") { _s.CoinsCreated(got, "monster drops"); a.CoinsEarned += got; }
                else { a.CollectionLog.Add(d.Item); _s.State.EconomyToday.ItemsGathered += got; _s.Ledger.Made(d.Item, got); }
            }
            _s.Publish(new SimEvent { Type = SimEventType.MonsterKilled, Actor = a.Id, Monster = md.Id, Location = loc, World = a.World, Value = a.KillCounts[md.Id] });
            if (rare)
            {
                var item = drops[drops.Count - 1].Item;
                a.Milestone(_s.Tick, $"Rare drop: {Db.ItemName(item)} from {md.Name} (kc {a.KillCounts[md.Id]})");
                _s.Publish(new SimEvent { Type = SimEventType.RareDrop, Actor = a.Id, Monster = md.Id, Item = item, World = a.World, Location = a.Location, Value = a.KillCounts[md.Id] });
            }
        }

        /// <summary>
        /// Carrying a bone satchel (an item with AutoBuryPct) whose requirements you meet: bones that drop are ground up
        /// on the spot for that share of the Prayer XP burying them would give. Nothing is fabricated; the bones are used up.
        /// </summary>
        public bool AutoBury(Adventurer a, string item, int qty)
        {
            if (qty <= 0 || !Db.Recipes.TryGetValue("bury_" + item, out var bury) || bury.Skill != "prayer") return false;
            ItemDef satchel = null;
            foreach (var s in a.Inv.Slots)
            {
                var d = Db.Item(s.Id);
                if (d != null && d.AutoBuryPct > 0 && d.EquipReqs.All(q => a.Skills.Level(q.Skill) >= q.Level) && (satchel == null || d.AutoBuryPct > satchel.AutoBuryPct)) satchel = d;
            }
            if (satchel == null) return false;
            _s.AddXp(a, "prayer", bury.Xp * qty * satchel.AutoBuryPct / 100.0);
            _s.State.EconomyToday.ItemsGathered += qty; _s.State.EconomyToday.ItemsConsumed += qty;
            _s.Ledger.Made(item, qty); _s.Ledger.Used(item, qty);
            return true;
        }

        void Die(Adventurer a, MonsterDef md)
        {
            ReleaseNode(a);
            long lost = 0;
            foreach (var s in a.Inv.Slots) { lost += (long)(Db.Item(s.Id)?.Value ?? 0) * s.Qty; }
            string fell = a.Delve != null ? a.Location : a.Action.Location ?? a.Location;
            a.Delve = null;   // dying in a dungeon ends the run (the Delving XP from cleared rooms is kept)
            a.Deaths++;
            Bury(a, fell, md.Name);   // the pack lies in a grave where they fell; they wake as a ghost at the nearest waystone
            a.Frustration = Math.Min(1f, a.Frustration + 0.35f * (1.2f - a.P.FrustrationTolerance));
            a.Log(_s.Tick, a.Grave != null ? $"Died to {md.Name}; their pack (~{lost:N0}) lies in a grave at {Db.LocName(a.Grave.Location)}" : $"Died to {md.Name}");
            a.Milestone(_s.Tick, $"Died to {md.Name}");
            if (a.IsHuman) LastMessage = $"Oh dear, you are dead! The {md.Name} got the better of you. " + (a.Grave != null
                ? $"Your things lie in a grave at {Db.LocName(a.Grave.Location)} for 10 minutes. You're a ghost at the {Db.LocName(a.Location)} waystone."
                : $"You wake at the {Db.LocName(a.Location)} waystone.");
            _s.Publish(new SimEvent { Type = SimEventType.Died, Actor = a.Id, Monster = md.Id, Value = lost, World = a.World, Location = a.Action.Location });
        }

        // ---------------- banking ----------------
        public bool AtBank(Adventurer a) => a.Location != null && (Db.Locations[a.Location].Bank || Db.Locations[a.Location].Exchange
                                                                   || (a.Location == GameRules.HouseLocation && GameRules.HomeHas(Db, a, "bank")));

        /// <summary>Buy a house deed at Hearthfield Lots: the coins leave the realm.</summary>
        public bool BuyHouse(Adventurer a, out string msg)
        {
            msg = null;
            if (a.House != null) { msg = "You already own a house."; return false; }
            if (a.Location != GameRules.HouseLocation) { msg = "Deeds are sold at Hearthfield Lots."; return false; }
            if (!_s.PayCoins(a, GameRules.HouseCost, true)) { msg = $"A deed costs {GameRules.HouseCost:N0} coins."; return false; }
            _s.CoinsDestroyed(GameRules.HouseCost, "house deeds");
            a.House = new HouseState { BoughtTick = _s.Tick };
            a.Milestone(_s.Tick, "Bought a house at Hearthfield Lots");
            _s.Publish(new SimEvent { Type = SimEventType.HouseBuilt, Actor = a.Id, Text = "deed", World = a.World, Location = a.Location });
            msg = "You buy a deed. Build furniture here with Construction: it stays in your house.";
            return true;
        }

        StepResult DoBank(Adventurer a)
        {
            if (!AtBank(a)) { Fail(a, "not at a bank"); return StepResult.Failed; }
            var keep = !string.IsNullOrEmpty(a.Action.Target) ? new HashSet<string>(a.Action.Target.Split(';')) : new HashSet<string>();
            keep.Add("coins");
            // the best tool of each type stays in the pack (no walking back for it); spares go in the bank
            var bestTools = new Dictionary<string, string>();
            foreach (var s in a.Inv.Slots)
            {
                var d = Db.Item(s.Id);
                if (d?.ToolType == null || (d.Category == "tool" && !GameRules.MeetsReqs(a, d.EquipReqs))) continue;
                if (!bestTools.TryGetValue(d.ToolType, out var cur) || Db.Item(cur).ToolTier < d.ToolTier) bestTools[d.ToolType] = s.Id;
            }
            var keptOnce = new HashSet<string>();
            foreach (var s in a.Inv.Slots.ToList())
            {
                var d = Db.Item(s.Id);
                if (d != null && !d.Tradeable && !d.QuestItem && d.Value <= 0 && s.Id != "coins") { a.Inv.Remove(s.Id, s.Qty); continue; } // drop unsellable junk
                int hot = GameRules.StolenIn(a, s.Id);
                if (hot > 0) { int qh = a.Inv.Remove(s.Id, hot); a.Bank.Add(Db, s.Id, qh); GameRules.Banked(a, s.Id, qh); if (a.Inv.Count(s.Id) == 0) continue; }   // stolen goods are banked to keep them
                if (d?.ToolType != null && bestTools.ContainsValue(s.Id) && keptOnce.Add(s.Id)) continue;
                if (keep.Contains(s.Id) && d?.ToolType == null) continue;
                int q = a.Inv.Remove(s.Id, s.Qty);
                a.Bank.Add(Db, s.Id, q);
                GameRules.Banked(a, s.Id, q);
            }
            foreach (var junk in a.Bank.Slots.Where(x => { var d = Db.Item(x.Id); return d != null && !d.Tradeable && !d.QuestItem && d.Value <= 0 && x.Id != "coins"; }).ToList())
                a.Bank.Remove(junk.Id, junk.Qty);
            // a pack already full of one input (14 iron ore) has no room for the other (the coal a steel bar needs):
            // put back what's carried beyond the amount asked for, or the same trip repeats forever
            var wants = new List<(string id, int want)>();
            foreach (var pair in (a.Action.Item ?? "").Split(';'))
            {
                if (pair.Length == 0) continue;
                var parts = pair.Split(':');
                wants.Add((parts[0], parts.Length > 1 ? int.Parse(parts[1]) : 1));
            }
            bool Short() => wants.Any(w => Math.Min(w.want - a.Inv.Count(w.id), a.Bank.Count(w.id)) > a.Inv.SpaceFor(Db, w.id));
            if (Short())
                foreach (var (id, want) in wants)
                {
                    var d = Db.Item(id);
                    if (d == null || d.Stackable || a.Inv.Count(id) <= want) continue;
                    Deposit(a, id, a.Inv.Count(id) - want);
                }
            // a batch that needs the whole pack (a bloomery's 14 ore and 14 coal): tools, arrows and the rest go in the bank too,
            // and are fetched again when needed
            if (Short())
                foreach (var s in a.Inv.Slots.ToList())
                    if (s.Id != "coins" && !wants.Any(w => w.id == s.Id) && Db.Item(s.Id)?.QuestItem != true) Deposit(a, s.Id, s.Qty);
            foreach (var pair in (a.Action.Item ?? "").Split(';'))
            {
                if (pair.Length == 0) continue;
                var parts = pair.Split(':');
                string id = parts[0]; int want = parts.Length > 1 ? int.Parse(parts[1]) : 1;
                int need = want - a.Inv.Count(id);
                if (need <= 0) continue;
                int canFit = Math.Min(need, a.Inv.SpaceFor(Db, id));
                int took = a.Bank.Remove(id, Math.Min(canFit, a.Bank.Count(id)));
                a.Inv.Add(Db, id, took);
            }
            _s.Director?.Market.BrowseOnBankVisit(a);
            return StepResult.Completed;
        }

        public bool Deposit(Adventurer a, string id, int qty)
        {
            if (a.Ghost) return false;
            int q = a.Inv.Remove(id, qty);
            a.Bank.Add(Db, id, q);
            GameRules.Banked(a, id, q);
            return q > 0;
        }

        public bool Withdraw(Adventurer a, string id, int qty)
        {
            if (a.Ghost) return false;
            int canFit = Math.Min(qty, a.Inv.SpaceFor(Db, id));
            int took = a.Bank.Remove(id, Math.Min(canFit, a.Bank.Count(id)));
            a.Inv.Add(Db, id, took);
            return took > 0;
        }
    }
}
