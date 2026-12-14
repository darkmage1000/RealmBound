using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.AI
{
    /// <summary>
    /// Backward-chaining planner. Every decision re-derives the next concrete action from real requirements:
    /// "train smithing" → need bars → need ore → need a pickaxe → buy one at the smithy → need coins → withdraw.
    /// Nothing is scripted per activity; new content is planned automatically.
    /// </summary>
    public partial class Brain
    {
        const int MaxDepth = 5;

        // ===================== goal → action =====================
        ActionState Plan(Adventurer a, Goal g, List<string> trace)
        {
            trace.Add(g.Describe(Db));
            if (g.Kind == GoalKind.Minigame && (_s.Clash.InMatch(a) || _s.Clash.Queued(a))) return PlanMinigame(a, g, trace);   // at the Clash Field: no errands now
            // housekeeping that any goal benefits from
            var eq = EquipOwnedUpgrades(a, trace);
            if (eq != null) return eq;
            // now and then, turn stockpiles into coins (this is where most Tradehall supply comes from)
            // A selling trip is an errand: once they set off they finish it (they used to arrive, roll again and walk off with
            // everything still in the pack). And it's an errand now and then, not every few minutes: in between, they sell
            // only when they happen to be at the Tradehall already.
            if (g.Kind != GoalKind.Merchanting && (a.SellErrand > 0 || SellTripDue(a) && _s.Rng.Chance(0.04 + 0.08 * a.P.Spending + (a.Bank.UsedSlots > 40 ? 0.1 : 0))))
            {
                bool wasErrand = a.SellErrand > 0;
                var sell = SellSurplus(a, trace, force: false);
                if (sell == null) a.SellErrand = 0;
                else
                {
                    bool underWay = sell.Kind == ActionKind.Travel || sell.Kind == ActionKind.Teleport || sell.Kind == ActionKind.Bank || sell.Kind == ActionKind.ShopSell;
                    if (!wasErrand && underWay) a.LastSellTripTick = _s.Tick;
                    a.SellErrand = underWay ? (wasErrand ? a.SellErrand - 1 : 6) : 0;
                    return sell;
                }
            }

            switch (g.Kind)
            {
                case GoalKind.ReachLevel:
                    if (a.Skills.Level(g.Skill) >= g.Target) return null;
                    return PlanTrain(a, g.Skill, g, trace);
                case GoalKind.CombatLevel:
                    if (a.CombatLevel >= g.Target) return null;
                    return PlanTrain(a, PickCombatSkill(a), g, trace);
                case GoalKind.TotalLevel:
                    var low = Db.SkillList.OrderBy(s => a.Skills.Level(s.Id)).First();
                    return PlanTrain(a, low.Id, g, trace);
                case GoalKind.CompleteQuest: return PlanQuest(a, g.Quest, trace, 0);
                case GoalKind.EarnCoins: return PlanEarn(a, g, trace);
                case GoalKind.BuyHouse: return PlanBuyHouse(a, trace);
                case GoalKind.Raid: return PlanRaid(a, g, trace);
                case GoalKind.HuntPlayers: return PlanHunt(a, g, trace);
                case GoalKind.Minigame: return PlanMinigame(a, g, trace);
                case GoalKind.AcquireItem:
                    {
                        if (g.Method == "buy") return BuyListed(a, g, trace);
                        var act = Obtain(a, g.Item, (int)g.Target, 0, trace, out bool imp);
                        return imp ? null : act;
                    }
                case GoalKind.KillMonster:
                    {
                        var locs = Db.MonsterLocations.TryGetValue(g.Monster, out var l) ? l.Where(x => GameRules.LocationAccessible(Db, a, x.Id)).ToList() : null;
                        if (locs == null || locs.Count == 0) { trace.Add("no accessible spawn"); return null; }
                        var loc = Db.NearestOf(a.Location, locs.Select(x => x.Id));
                        return PlanCombat(a, g.Monster, loc, 0, trace);
                    }
                case GoalKind.UpgradeGear:
                    {
                        var src = FindUpgrade(a, out var item, out _);
                        if (src == null) { g.Cycles++; return null; }
                        trace.Add("upgrade to " + Db.ItemName(item));
                        if (a.Inv.Has(item)) { g.Cycles++; return Wield(a, item, "equip upgrade", trace); }
                        var act = Obtain(a, item, 1, 0, trace, out bool imp);
                        if (imp) { g.Cycles++; return null; }
                        return act;
                    }
                case GoalKind.Merchanting:
                    {
                        var hall = ExchangeFor(a);
                        if (a.Ironman || hall == null) return null;
                        var go = GoTo(a, hall, "merchanting");
                        if (go != null) return go;
                        g.Cycles++;
                        return new ActionState { Kind = ActionKind.Exchange, Target = "merchant", Location = a.Location, Reason = "flipping", ActivityId = "trade@" + hall };
                    }
                case GoalKind.Socialize:
                    {
                        var spot = g.Item != null && Db.Locations.ContainsKey(g.Item) ? g.Item : PickSocialSpot(a);
                        var go = GoTo(a, spot, "hanging out");
                        if (go != null) return go;
                        g.Cycles++;
                        return new ActionState { Kind = ActionKind.Socialize, Location = spot, EndTick = _s.Tick + _s.Rng.Range(900, 3600), Reason = "socialising", ActivityId = "social@" + spot };
                    }
                case GoalKind.Explore:
                    {
                        var go = GoTo(a, g.Item, "exploring");
                        if (go != null) return go;
                        return new ActionState { Kind = ActionKind.Idle, Location = a.Location, EndTick = _s.Tick + 60, Reason = "taking in the view" };
                    }
            }
            return null;
        }

        string PickSocialSpot(Adventurer a)
        {
            var spots = Db.LocationList.Where(l => l.Social).ToList();
            if (spots.Count == 0) return Db.SpawnLocation;
            // go where friends are
            foreach (var r in a.Relations.Values.Where(r => r.Friend))
                if (_s.ById.TryGetValue(r.Other, out var f) && f.Online && f.World == a.World && spots.Any(s => s.Id == f.Location)) return f.Location;
            var need = spots.OrderByDescending(s => _s.Director.Deficit("social@" + s.Id)).First();
            return _s.Director.Deficit("social@" + need.Id) > 0 ? need.Id : spots[_s.Rng.Range(0, spots.Count)].Id;
        }

        string PickCombatSkill(Adventurer a)
        {
            if (a.PreferredStyle == CombatStyle.Ranged) return SkillIds.Ranged;
            if (a.PreferredStyle == CombatStyle.Magic) return SkillIds.Magic;
            var melee = new[] { SkillIds.Attack, SkillIds.Strength, SkillIds.Defense };
            // usually train the lowest, but strength-lovers overtrain strength
            var pick = melee.OrderBy(s => a.Skills.Level(s) - Like(a, s) * 8).First();
            return pick;
        }

        // ===================== training =====================
        /// <summary>Slaying: fetch a task from the nearest board, then hunt that monster wherever it is easiest to reach.</summary>
        ActionState PlanSlaying(Adventurer a, List<string> trace)
        {
            if (a.SlayTask == null || a.SlayLeft <= 0 || !Db.Monsters.ContainsKey(a.SlayTask))
            {
                var boards = Db.LocationList.Where(l => l.Stations.Contains(GameRules.TaskBoard) && GameRules.LocationAccessible(Db, a, l.Id)).Select(l => l.Id).ToList();
                if (boards.Count == 0) { trace.Add("no task board"); return null; }
                var board = Db.NearestOf(a.Location ?? Db.SpawnLocation, boards);
                var go = GoTo(a, board, "getting a slaying task");
                if (go != null) return go;
                trace.Add("take a slaying task");
                return new ActionState { Kind = ActionKind.TakeTask, Location = board, Reason = "new slaying task" };
            }
            var acts = Db.Activities.Where(x => x.Kind == ActivityKind.Combat && x.Target == a.SlayTask && GameRules.LocationAccessible(Db, a, x.Location)).ToList();
            if (acts.Count == 0) { a.SlayTask = null; a.SlayLeft = 0; trace.Add("task monster out of reach: dropped the task"); return null; }
            var act = acts.OrderBy(x => Db.Distance(a.Location ?? Db.SpawnLocation, x.Location)).First();
            trace.Add($"slaying task: {a.SlayLeft} x {Db.Monsters[a.SlayTask].Name}");
            var r = Execute(a, act, 0, trace, out bool impossible);
            if (impossible) { a.SlayTask = null; a.SlayLeft = 0; }
            return r;
        }

        ActionState PlanTrain(Adventurer a, string skill, Goal g, List<string> trace)
        {
            if (skill == GameRules.SlayingSkill) return PlanSlaying(a, trace);
            // builders who can afford it buy a house first, so the furniture they build stays (and pays off)
            if (skill == "construction" && a.House == null && a.Skills.Level(skill) >= 5 && a.Coins >= GameRules.HouseCost + 100 && Db.Locations.ContainsKey(GameRules.HouseLocation)
                && Noise(a.Id, "house", 0) < 0.8f + a.P.Ambition * 0.6f)
                return PlanBuyHouse(a, trace);
            ActivityDef method = null;
            if (g.Method != null && Db.ActivityById.TryGetValue(g.Method, out var m) && MethodStillValid(a, m, skill)) method = m;
            if (method == null)
            {
                method = ChooseTrainingMethod(a, skill, trace);
                g.Method = method?.Id;
                if (method != null) a.Log(_s.Tick, $"Training {Db.Skills[skill].Name} via {method.Name}");
            }
            if (method == null) { trace.Add("no known training method"); return null; }
            trace.Add(method.Name);
            if (Db.Skills[skill].Category == SkillCategory.Combat && skill != SkillIds.Ranged && skill != SkillIds.Magic) a.TrainingFocus = skill == SkillIds.Constitution ? SkillIds.Strength : skill;
            // training Ranged or Magic means fighting that way (and buying bows, arrows and runes from the players who make them)
            if (skill == SkillIds.Ranged) a.PreferredStyle = CombatStyle.Ranged;
            else if (skill == SkillIds.Magic) a.PreferredStyle = CombatStyle.Magic;
            else if (skill == SkillIds.Attack || skill == SkillIds.Strength || skill == SkillIds.Defense) a.PreferredStyle = CombatStyle.Melee;
            var act = Execute(a, method, 0, trace, out bool impossible);
            if (impossible) { g.Method = null; return null; }
            return act;
        }

        bool MethodStillValid(Adventurer a, ActivityDef m, string skill)
        {
            // they just found every rock (or monster) there taken, and others keep finding the same: look for another spot
            if (m.Location != null && JustContested(a) && _s.Director.Demand.Contested(m.Id, a.World) >= 1f) return false;
            if (m.Kind == ActivityKind.Combat) return m.Level >= a.CombatLevel * 0.45f && _s.Rng.Chance(0.9);   // outgrown it? re-check now and then
            if (m.Kind == ActivityKind.Gather) return a.Skills.Level(m.Skill) >= m.Level && !BetterMethodUnlocked(a, m, skill) && AmbushDanger(a, m.Location, out float tol) <= tol * 3;
            if (m.Kind == ActivityKind.Craft) return a.Skills.Level(m.Skill) >= m.Level && !BetterMethodUnlocked(a, m, skill);
            return true;
        }

        /// <summary>
        /// How badly a monster that attacks on sight at this place would hurt this adventurer (damage taken over a fight, as a
        /// share of their life points; 0 when nothing there would attack them), and how much danger they'd accept.
        /// Beginners misjudge it, just as they do for fights they pick.
        /// </summary>
        float AmbushDanger(Adventurer a, string loc, out float tolerance)
        {
            tolerance = 0.25f + a.P.RiskTolerance * 0.6f + (1 - a.Knowledge) * 0.4f;
            var md = GameRules.Ambusher(Db, a, loc);
            if (md == null) return 0;
            GameRules.EstimateFight(Db, a, md, out float ttk, out float dmg);
            return dmg / Math.Max(1, a.MaxHp);
        }

        bool JustContested(Adventurer a)
        {
            var f = a.Failures.Count > 0 ? a.Failures[a.Failures.Count - 1] : null;
            return f != null && _s.Tick - f.Tick < 3 * Simulation.TicksPerMinute && (f.Text.StartsWith("all nodes taken") || f.Text.StartsWith("no free monsters"));
        }

        bool BetterMethodUnlocked(Adventurer a, ActivityDef m, string skill) =>
            a.Knowledge > 0.3f && Db.Activities.Any(x => x.Skill == skill && x.Kind == m.Kind && x.Level > m.Level && x.Level <= a.Skills.Level(skill) && x.Level - m.Level >= 10);

        /// <summary>Utility-scores every legitimate way to train a skill. Director coverage and knowledge shape it.</summary>
        public ActivityDef ChooseTrainingMethod(Adventurer a, string skill, List<string> trace)
        {
            var scored = new List<(ActivityDef act, float score)>();
            int lvl = a.Skills.Level(skill);
            bool combat = Db.Skills[skill].Category == SkillCategory.Combat;
            foreach (var act in Db.Activities)
            {
                float xpHr;
                if (combat)
                {
                    if (act.Kind != ActivityKind.Combat) continue;
                    if (!GameRules.LocationAccessible(Db, a, act.Location)) continue;
                    bool needKey = !GameRules.HasKey(Db, a, act.Location);
                    if (needKey && !KeyAffordable(a, act.Location)) continue;
                    var md = Db.Monsters[act.Target];
                    if (!GameRules.CanFight(Db, a, md)) continue;
                    GameRules.EstimateFight(Db, a, md, out float ttk, out float dmg);
                    if (ttk > 400) continue;
                    float danger = dmg / Math.Max(1, a.MaxHp);
                    float tolerance = 0.25f + a.P.RiskTolerance * 0.6f + (1 - a.Knowledge) * 0.4f; // beginners misjudge danger
                    if (danger > tolerance * 3) continue;
                    xpHr = md.Hitpoints * 4f / (ttk + 8) * Simulation.TicksPerHour;
                    if (danger > tolerance) xpHr *= 0.4f;
                    if (needKey) xpHr *= 0.85f;   // a key to buy first: a small hurdle, paid once
                }
                else
                {
                    if (act.Skill != skill || act.Level > lvl) continue;
                    if (act.Location != null && !GameRules.LocationAccessible(Db, a, act.Location)) continue;
                    if (act.Kind == ActivityKind.Gather)
                    {
                        var nd = Db.Nodes[act.Target];
                        var tool = GameRules.OwnedTool(Db, a, nd.ToolType) ?? GameRules.BestUsableToolInGame(Db, a, nd.ToolType);
                        if (!string.IsNullOrEmpty(nd.ToolType) && tool == null) continue;
                        xpHr = GameRules.GatherXpPerHour(Db, a, nd, tool?.ToolTier ?? 1);
                    }
                    else if (act.Kind == ActivityKind.Craft)
                    {
                        var rc = Db.Recipes[act.Target];
                        if (rc.Station != "none" && act.Location == null) continue;
                        if (GameRules.IsSpotRecipe(Db, rc)) continue;   // woven between harvests, part of gathering
                        if (!InputsObtainable(a, rc, 0)) continue;
                        if (rc.Inputs.Any(i => GameRules.QuestNeed(Db, a, i.Item, out _) > 0)) continue;   // a quest still wants those
                        // rare quest leftovers (ember cores, goblin banners) are a bonus for whoever has them, not a way to train
                        if (rc.Inputs.Any(i => Db.Item(i.Item).QuestItem && a.Inv.Count(i.Item) + a.Bank.Count(i.Item) < i.Qty)) continue;
                        xpHr = rc.Xp / (float)rc.Ticks * Simulation.TicksPerHour * 0.55f * (1 - GameRules.CraftFailChance(rc, lvl));
                        // a part nobody sells and they can't make (a fletcher with no Smithing needing arrowheads) means hoping a buy order fills
                        if (!InputsObtainable(a, rc, 0, hope: false)) xpHr *= 0.02f;
                        float inputCost = rc.Inputs.Sum(i => _s.Exchange.Guide(i.Item) * i.Qty) + rc.CoinCost;
                        float coinsPerXp = inputCost / Math.Max(1, rc.Xp);
                        float affordability = a.Coins / Math.Max(1f, inputCost * 50);
                        if (coinsPerXp > 1f && affordability < 1 && !CanSelfSupply(a, rc)) xpHr *= 0.3f + 0.7f * affordability;
                        // a working batch they'd have to buy: can they pay for it, and is it even for sale?
                        xpHr *= BatchFeasibility(a, rc);
                    }
                    else continue;
                    // monsters there that set on anyone weak enough: skip a place they'd die at, think twice about a risky one
                    float ambush = AmbushDanger(a, act.Location, out float tol);
                    if (ambush > tol * 3) continue;
                    if (ambush > tol) xpHr *= 0.4f;
                }
                bool known = act.Location == null || a.KnownLocations.Contains(act.Location);
                float score = (float)Math.Pow(Math.Max(1, xpHr), 0.5f + a.P.Efficiency * 0.8f);
                score *= TripFactor(a, act.Location, 60);   // a slightly worse spot nearby beats a long walk for a little more
                if (!known) score *= 0.15f + 0.5f * a.P.Curiosity;
                score *= 1f + _s.Director.Bonus(act.Id, a) * (0.8f + a.P.Cooperation);   // coverage: under-served activities appeal more
                score /= 1f + _s.Director.Crowding(act.Id, a.World) * (1.2f - a.P.Sociability);
                score /= 1f + _s.Director.Demand.Contested(act.Id, a.World);         // others keep finding every rock there taken
                if (a.LastActivity == act.Id) score *= 1.15f;                         // habit
                score *= 0.6f + 0.8f * Noise(a.Id, act.Id, a.Knowledge);
                scored.Add((act, score));
            }
            if (scored.Count == 0) return null;
            var best = scored.OrderByDescending(x => x.score).First();
            if (!a.KnownLocations.Contains(best.act.Location ?? Db.SpawnLocation) && a.Knowledge < 0.5f)
                _s.Publish(new SimEvent { Type = SimEventType.NeedHelp, Actor = a.Id, Skill = skill, Location = best.act.Location, Text = "where", World = a.World });
            return best.act;
        }

        /// <summary>Deterministic per-agent noise: beginners have wildly wrong beliefs, veterans see true values.</summary>
        static float Noise(int id, string key, float knowledge)
        {
            int h = Hash(id, key.GetHashCode());
            float r = (h % 1000) / 1000f;
            return knowledge + (1 - knowledge) * r * 1.6f;
        }

        /// <summary>
        /// 0..1: how realistic a working batch (20 actions) of this recipe is for them. Inputs they hold, gather, loot or make
        /// themselves are free; the rest must be bought. Too poor for the batch, or too little of it for sale, and the method fades.
        /// </summary>
        float BatchFeasibility(Adventurer a, RecipeDef rc)
        {
            const int batch = 20;
            float cost = rc.CoinCost * batch, f = 1f;
            foreach (var i in rc.Inputs)
            {
                int need = i.Qty * batch - a.Inv.Count(i.Item) - a.Bank.Count(i.Item);
                if (need <= 0 || SelfSuppliable(a, i.Item, 0)) continue;
                cost += _s.Exchange.Guide(i.Item) * need;
                // a shop that keeps three swords on the shelf isn't a supply for twenty: the rest must be on the Tradehall
                int shelf = ShopShelf(i.Item);
                if (shelf >= need) continue;
                if (a.Ironman) { if (shelf > 0) { f *= 0.1f + 0.9f * shelf / need; continue; } return 0.05f; }
                int forSale = shelf + _s.Exchange.AskQtyAtOrBelow(i.Item, int.MaxValue, a.Id);
                if (forSale < need) f *= 0.1f + 0.9f * forSale / need;   // they'd be waiting on sellers who aren't there
            }
            if (cost > a.Coins) f *= 0.1f + 0.9f * a.Coins / cost;
            return f;
        }

        /// <summary>
        /// The nearest place to gather at, passing over a spot where others keep finding every rock taken when another isn't
        /// much further (each recent "all nodes taken" there counts as about two minutes' extra walk).
        /// </summary>
        string NearestUncrowded(Adventurer a, string nodeId, IEnumerable<string> locs)
        {
            string best = null; float bestCost = float.MaxValue;
            foreach (var l in locs)
            {
                float c = Db.Distance(a.Location, l) / 3f + 200f * Math.Min(10f, _s.Director.Demand.Contested($"gather:{nodeId}@{l}", a.World));
                if (c < bestCost) { bestCost = c; best = l; }
            }
            return best;
        }

        /// <summary>How many of an item the shops that sell it have on their shelves right now.</summary>
        int ShopShelf(string item) => Db.ShopsSelling.TryGetValue(item, out var list) ? list.Sum(sh => _s.Shops.Stock(sh.Id, item)) : 0;

        /// <summary>Can they get this by their own hands: gathering it, looting it from something they can fight, or making it from such things?</summary>
        bool SelfSuppliable(Adventurer a, string item, int depth)
        {
            if (Db.NodesProducing.TryGetValue(item, out var ns) && ns.Any(n => a.Skills.Level(n.Skill) >= n.Level && Db.NodeLocations.ContainsKey(n.Id))) return true;
            if (Db.MonstersDropping.TryGetValue(item, out var ms) && ms.Any(m => ContentDb.CombatLevelOf(m) <= a.CombatLevel + 3)) return true;
            if (depth < 2 && Db.RecipesProducing.TryGetValue(item, out var rs))
                foreach (var r in rs)
                    if (GameRules.MeetsRecipe(a, r) && r.Inputs.All(x => a.Inv.Has(x.Item) || Db.ShopsSelling.ContainsKey(x.Item) || SelfSuppliable(a, x.Item, depth + 1))) return true;
            return false;
        }

        bool CanSelfSupply(Adventurer a, RecipeDef rc) =>
            rc.Inputs.All(i => Db.NodesProducing.TryGetValue(i.Item, out var ns) && ns.Any(n => a.Skills.Level(n.Skill) >= n.Level));

        bool InputsObtainable(Adventurer a, RecipeDef rc, int depth, bool hope = true)
        {
            foreach (var i in rc.Inputs)
                if (!Obtainable(a, i.Item, depth + 1, hope)) return false;
            return true;
        }

        /// <param name="hope">count a buy order nobody may ever fill as a way to get it</param>
        bool Obtainable(Adventurer a, string item, int depth, bool hope = true)
        {
            if (depth > 3) return false;
            if (a.Inv.Has(item) || a.Bank.Has(item)) return true;
            if (Db.ShopsSelling.ContainsKey(item)) return true;
            if (!a.Ironman && _s.Exchange.AskQtyAtOrBelow(item, int.MaxValue, a.Id) > 0) return true;
            if (Db.NodesProducing.TryGetValue(item, out var ns) && ns.Any(n => a.Skills.Level(n.Skill) >= n.Level && Db.NodeLocations.ContainsKey(n.Id))) return true;
            if (Db.RecipesProducing.TryGetValue(item, out var rs) && rs.Any(r => GameRules.MeetsRecipe(a, r) && InputsObtainable(a, r, depth, hope))) return true;
            if (Db.MonstersDropping.TryGetValue(item, out var ms) && ms.Any(m => ContentDb.CombatLevelOf(m) <= a.CombatLevel + 5)) return true;
            if (hope && !a.Ironman && a.Coins > _s.Exchange.Guide(item) * 2) return true; // can post a buy order and hope
            return false;
        }

        ActionState Execute(Adventurer a, ActivityDef act, int count, List<string> trace, out bool impossible)
        {
            impossible = false;
            ActionState r = null;
            switch (act.Kind)
            {
                case ActivityKind.Gather:
                    if (Delving.IsDungeon(Db.Nodes[act.Target]))
                    {
                        if (WantsDungeon(a))
                        {
                            r = PlanDelve(a, Db.Nodes[act.Target], act.Location, act.Id, trace);
                            if (Diagnostics.Prof.Enabled) Diagnostics.Prof.Tally(r == null ? "delving: laps (no dungeon plan: " + (trace.Count > 0 ? trace[trace.Count - 1] : "?") + ")" : "delving: dungeon " + r.Kind + (r.Kind == ActionKind.Exchange || r.Kind == ActionKind.Bank ? " (" + string.Join(" > ", trace.Skip(1)) + ")" : ""));
                            if (r != null) break;
                        }
                        else if (Diagnostics.Prof.Enabled) Diagnostics.Prof.Tally("delving: laps (doesn't want dungeons)");
                    }
                    r = PlanGather(a, act.Target, act.Location, count, trace, out impossible); break;
                case ActivityKind.Craft: r = PlanCraft(a, act.Target, count, trace, out impossible, 0); break;
                case ActivityKind.Combat: r = PlanCombat(a, act.Target, act.Location, count, trace); impossible = r == null; break;
            }
            return r;
        }

        // ===================== primitives =====================
        List<string> _waystones;
        /// <summary>Diagnostics (not saved): waystone trips the AI chose.</summary>
        public long WaystonesTaken;

        /// <summary>
        /// Coins an adventurer keeps back from conveniences (waystones and the like): enough for a big batch of supplies or a
        /// prize off the Tradehall. Grows with their level; the thrifty keep more, free spenders less.
        /// </summary>
        public long SavingsReserve(Adventurer a) =>
            (long)((300 + a.Skills.Total(Db.Skills.Keys) * 6 + a.CombatLevel * 10) * (0.5f + 1.0f * (1 - a.P.Spending) + 0.3f * a.P.Ambition));

        /// <summary>For long trips, efficient adventurers with coins to spare pay for a waystone (a coin sink that scales with wealth).</summary>
        ActionState WaystonePlan(Adventurer a, string dest, string reason)
        {
            if (a.IsHuman || a.Location == null) return null;
            _waystones ??= Db.LocationList.Where(l => l.Stations.Contains(GameRules.Waystone)).Select(l => l.Id).ToList();
            if (_waystones.Count < 2) return null;
            string here = a.Location;
            float walk = Db.Distance(here, dest);
            if (walk < 120) return null;
            string from = Db.NearestOf(here, _waystones), to = Db.NearestOf(dest, _waystones);
            if (from == null || to == null || from == to) return null;
            float saved = walk - (Db.Distance(here, from) + Db.Distance(to, dest));
            if (saved < 150) return null;
            int fee = GameRules.WaystoneFee(Db, from, to);
            // a convenience, paid for only out of what's left over their savings (thrifty ones mostly walk)
            if (a.Coins - fee < SavingsReserve(a) + fee * 2 || !_s.Rng.Chance(0.15f + a.P.Efficiency * 0.35f + a.P.Spending * 0.1f)) return null;
            WaystonesTaken++;
            if (here != from)
            {
                _s.Actions.BeginTravel(a, from, "walking to the waystone");
                var t = a.Action; a.Action = new ActionState(); return t;
            }
            return new ActionState { Kind = ActionKind.Teleport, Location = here, Target = to, Reason = reason + " (by waystone)" };
        }

        /// <summary>A long trip and a teleport that lands much nearer, with the runes in the pack: cast it.</summary>
        ActionState SpellTeleportPlan(Adventurer a, string dest, string reason)
        {
            if (a.IsHuman || a.Location == null || Db.UtilityList.Count == 0) return null;
            float walk = Db.Distance(a.Location, dest);
            if (walk < 120) return null;
            SpellDef best = null; float bestLeft = walk - 100;
            foreach (var s in Db.UtilityList)
            {
                if (s.Kind != "teleport" || s.Level > a.Skills.Level(SkillIds.Magic)) continue;
                float left = Db.Distance(s.Destination, dest);
                if (left < bestLeft && GameRules.CanCast(Db, a, s, null, out _)) { best = s; bestLeft = left; }
            }
            return best == null ? null : new ActionState { Kind = ActionKind.Cast, Target = best.Id, Location = a.Location, Count = 1, Reason = reason + " (by teleport)" };
        }

        /// <summary>Share of a stint of <paramref name="minutes"/> spent working rather than walking there (1 when already there).</summary>
        float TripFactor(Adventurer a, string loc, float minutes)
        {
            if (loc == null || a.Location == null || loc == a.Location) return 1f;
            float walk = Db.Distance(a.Location, loc) / (Simulation.TravelMetersPerTick * Simulation.TicksPerMinute);
            return minutes / (minutes + Math.Min(60f, walk));
        }

        ActionState GoTo(Adventurer a, string loc, string reason)
        {
            if (loc == null || a.Location == loc) return null;
            var tp = SpellTeleportPlan(a, loc, reason) ?? WaystonePlan(a, loc, reason);
            if (tp != null) return tp;
            _s.Actions.BeginTravel(a, loc, reason);
            var t = a.Action; a.Action = new ActionState();
            return t;
        }

        /// <summary>The nearest Tradehall this adventurer knows of, else the nearest one at all (null if the realm has none).</summary>
        string ExchangeFor(Adventurer a) => KnownExchange(a) ?? Db.NearestExchange(a.Location);
        /// <summary>The nearest Tradehall this adventurer knows of, or null.</summary>
        string KnownExchange(Adventurer a) => Db.NearestOf(a.Location ?? Db.SpawnLocation, Db.ExchangeLocations.Where(a.KnownLocations.Contains));

        string NearestBank(Adventurer a) => Db.NearestOf(a.Location ?? Db.SpawnLocation, Db.BankLocations.Concat(Db.ExchangeLocations)
                                                          .Concat(GameRules.HomeHas(Db, a, "bank") ? new[] { GameRules.HouseLocation } : new string[0]));

        ActionState BankTrip(Adventurer a, string withdraw, IEnumerable<string> keep, string reason, List<string> trace)
        {
            var bank = NearestBank(a);
            if (bank == null) return null;
            trace.Add("bank: " + reason);
            var go = GoTo(a, bank, "banking: " + reason);
            if (go != null) return go;
            if (!string.IsNullOrEmpty(withdraw))
            {
                // a trip to fetch something keeps the supplies already packed: fetching one thing used to bank the runes
                // (or potions), and the next trip for those banked the first thing again (thousands of wasted trips a day)
                var k = new HashSet<string>(keep ?? new string[0]);
                bool room = a.Inv.FreeSlots >= 6;
                foreach (var t in a.Inv.Slots)
                {
                    var d = Db.Item(t.Id);
                    if (d != null && (d.ToolType != null || d.Category == "rune" || d.Category == "ammo" || room && (d.Heal > 0 || GameRules.IsPotion(d)))) k.Add(t.Id);
                }
                keep = k;
            }
            return new ActionState { Kind = ActionKind.Bank, Location = bank, Item = withdraw ?? "", Target = string.Join(";", keep ?? new string[0]), Reason = reason };
        }

        /// <summary>Items an adventurer wants to hold on to (not sell, not deposit when gathering).</summary>
        public HashSet<string> KeepList(Adventurer a)
        {
            var keep = new HashSet<string> { "coins" };
            // only the best usable tool of each type is worth keeping; spares can be sold
            foreach (var tt in a.Inv.Slots.Concat(a.Bank.Slots).Select(s => Db.Item(s.Id)?.ToolType).Where(t => t != null).Distinct().ToList())
            {
                var best = GameRules.OwnedTool(Db, a, tt);
                if (best != null) keep.Add(best.Id);
            }
            foreach (var s in a.Inv.Slots.Concat(a.Bank.Slots))
            {
                var d = Db.Item(s.Id);
                if (d == null) continue;
                if (d.QuestItem || d.Category == "cosmetic" && !(Db.IsPrize(d.Id) && !GameRules.KeepsPrizes(a)) || d.AutoBuryPct > 0) keep.Add(s.Id);
                if (d.Category == "rune" && (a.PreferredStyle == CombatStyle.Magic || a.Skills.Level(SkillIds.Magic) >= 10)) keep.Add(s.Id);
                if (GameRules.IsPotion(d) && Like(a, "combat") > 0.5f) keep.Add(s.Id);
                if (d.Category == "ammo" && d.AmmoClass != null && a.PreferredStyle == CombatStyle.Ranged) keep.Add(s.Id);
                if (d.Slot != EquipSlot.None && GameRules.CanEquip(Db, a, d) && Brain.GearScore(d, a.PreferredStyle) > Brain.GearScore(a.Gear.Def(Db, d.Slot), a.PreferredStyle)) keep.Add(s.Id);
            }
            if (a.Current != null && a.Current.Method != null && Db.ActivityById.TryGetValue(a.Current.Method, out var m) && m.Kind == ActivityKind.Craft)
                foreach (var i in Db.Recipes[m.Target].Inputs) keep.Add(i.Item);
            foreach (var kv in a.Quests)
            {
                if (kv.Value.Completed) continue;
                foreach (var st in Db.Quests[kv.Key].Steps) if (st.Item != null) keep.Add(st.Item);
            }
            // goods offered to someone in chat aren't sold elsewhere while the offer stands
            foreach (var o in _s.State.Offers) if (o.From == a.Id && o.SellerIsFrom && !o.Resolved) keep.Add(o.Item);
            return keep;
        }

        /// <summary>Make sure qty of item is in the inventory. Returns an action, or null when satisfied/impossible.</summary>
        ActionState EnsureCarried(Adventurer a, string item, int qty, int depth, List<string> trace, out bool impossible, IEnumerable<string> alsoKeep = null)
        {
            impossible = false;
            if (a.Inv.Count(item) >= qty) return null;
            if (a.Inv.Count(item) + a.Bank.Count(item) >= qty)
            {
                var keep = new HashSet<string>(alsoKeep ?? new string[0]) { item };
                return BankTrip(a, $"{item}:{qty}", keep, "withdraw " + Db.ItemName(item), trace);
            }
            return Obtain(a, item, qty - a.Inv.Count(item) - a.Bank.Count(item), depth, trace, out impossible);
        }

        ActionState EnsureTool(Adventurer a, string toolType, List<string> trace, out bool impossible)
        {
            impossible = false;
            if (string.IsNullOrEmpty(toolType)) return null;
            // a better pickaxe/axe/rod for sale that we can use and comfortably afford: buy it, like any player who'd rather spend than grind slower
            var have = GameRules.OwnedTool(Db, a, toolType);
            if (have != null && !a.Ironman && a.Knowledge > 0.2f)
            {
                var better = Db.Items.Values.Where(d => d.ToolType == toolType && d.ToolTier > have.ToolTier && GameRules.MeetsReqs(a, d.EquipReqs))
                    .Select(d => (d, price: Math.Min(_s.Shops.CheapestSelling(d.Id, out int sp) != null ? sp : int.MaxValue, _s.Exchange.BestAsk(d.Id)?.Price ?? int.MaxValue)))
                    .Where(x => x.price < int.MaxValue && x.price <= a.Coins * (0.15f + 0.3f * a.P.Spending))
                    .OrderByDescending(x => x.d.ToolTier).FirstOrDefault();
                if (better.d != null)
                {
                    trace.Add($"buy a better tool: {better.d.Name}");
                    var up = Obtain(a, better.d.Id, 1, 0, trace, out bool noUp);
                    if (!noUp && up != null) return up;
                }
            }
            if (GameRules.CarriedTool(Db, a, toolType) != null) return null;
            var owned = have;
            if (owned != null) return EnsureCarried(a, owned.Id, 1, 1, trace, out impossible);
            // buy/craft the best tool we can use and afford
            var options = Db.Items.Values.Where(d => d.ToolType == toolType && (d.Category != "tool" || GameRules.MeetsReqs(a, d.EquipReqs)))
                .OrderByDescending(d => d.ToolTier).ToList();
            foreach (var d in options)
            {
                bool affordable = a.Coins >= Math.Min(_s.Exchange.Guide(d.Id), d.Value) * 1.3 || Db.RecipesProducing.ContainsKey(d.Id) && a.Skills.Level(Db.RecipesProducing[d.Id][0].Skill) >= Db.RecipesProducing[d.Id][0].Level;
                if (!affordable && d != options.Last()) continue;
                trace.Add("need " + Db.ItemName(d.Id));
                var act = Obtain(a, d.Id, 1, 1, trace, out impossible);
                if (!impossible) return act;
            }
            impossible = true;
            return null;
        }

        // ===================== gathering =====================
        ActionState PlanGather(Adventurer a, string nodeId, string loc, int count, List<string> trace, out bool impossible)
        {
            impossible = false;
            var n = Db.Nodes[nodeId];
            if (a.Skills.Level(n.Skill) < n.Level) { impossible = true; trace.Add("level too low"); return null; }
            var tool = EnsureTool(a, n.ToolType, trace, out impossible);
            if (impossible) { trace.Add("no " + n.ToolType); return null; }
            if (tool != null) return tool;
            if (!string.IsNullOrEmpty(n.Bait) && !a.Inv.Has(n.Bait))
            {
                int perBatch = Db.Item(n.Bait).Value >= 5 ? 24 : 200;   // cheap bait (feathers) in bulk, seeds a batch at a time
                int want = a.Bank.Count(n.Bait) > 0 ? Math.Min(a.Bank.Count(n.Bait), perBatch * 2) : perBatch;
                var b = EnsureCarried(a, n.Bait, Math.Max(1, want), 1, trace, out impossible);
                if (impossible) return null;
                if (b != null) return b;
            }
            if (n.Products.Count > 0 && (!a.Inv.CanAdd(Db, n.Products[0], 1) || a.Inv.FreeSlots < 2 && !Db.Item(n.Products[0]).Stackable))
            {
                // a haul that's worked on the spot (wisp memories woven into energy) is worked there, not banked
                var spot = SpotWork(a, n);
                if (spot != null)
                {
                    var c = PlanCraft(a, spot.Id, a.Inv.Count(spot.Inputs[0].Item) / spot.Inputs[0].Qty, trace, out bool no, 0);
                    if (!no && c != null) return c;
                }
                var keep = a.Inv.Slots.Where(s => Db.Item(s.Id)?.ToolType != null || s.Id == n.Bait || s.Id == "coins").Select(s => s.Id).ToList();
                // money-minded players sell what they gathered instead of hoarding
                return BankTrip(a, null, keep, "inventory full", trace);
            }
            var go = GoTo(a, loc, "to gather " + n.Name);
            if (go != null) return go;
            trace.Add("gather");
            return new ActionState { Kind = ActionKind.Gather, Location = loc, Target = nodeId, Count = count, Reason = trace.Count > 0 ? trace[0] : "", ActivityId = $"gather:{nodeId}@{loc}" };
        }

        /// <summary>The recipe that works a node's haul where it was gathered (same skill, no station), if the gatherer can use it and carries some.</summary>
        RecipeDef SpotWork(Adventurer a, ResourceNodeDef n)
        {
            var rc = GameRules.SpotRecipe(Db, n);
            return rc != null && GameRules.MeetsRecipe(a, rc) && a.Inv.Count(rc.Inputs[0].Item) >= rc.Inputs[0].Qty ? rc : null;
        }

        // ===================== crafting =====================
        ActionState PlanCraft(Adventurer a, string recipeId, int count, List<string> trace, out bool impossible, int depth)
        {
            impossible = false;
            var rc = Db.Recipes[recipeId];
            if (!GameRules.MeetsRecipe(a, rc)) { impossible = true; return null; }
            if (!string.IsNullOrEmpty(rc.Tool))
            {
                var t = EnsureTool(a, rc.Tool, trace, out impossible);
                if (impossible) return null;
                if (t != null) return t;
            }
            // how many units fit in one inventory?
            int slotsPerUnit = rc.Inputs.Sum(i => Db.Item(i.Item).Stackable ? 0 : i.Qty);
            // a batch that can't fit in one pack beside its fee and tool (a bloomery load of ore and coal) can never be carried: use another way
            int extra = rc.Inputs.Count(i => Db.Item(i.Item).Stackable) + (rc.CoinCost > 0 ? 1 : 0) + (string.IsNullOrEmpty(rc.Tool) ? 0 : 1);
            if (slotsPerUnit + extra > a.Inv.Capacity) { impossible = true; trace.Add("too much to carry at once"); return null; }
            int free = a.Inv.FreeSlots + rc.Inputs.Sum(i => Db.Item(i.Item).Stackable ? 0 : a.Inv.Count(i.Item));
            int batch = slotsPerUnit == 0 ? 28 : Math.Max(1, (free - 1) / slotsPerUnit);
            if (count > 0) batch = Math.Min(batch, count);
            if (rc.CoinCost > 0)
            {
                // service fees (tanning): a batch is only as big as the fees we can pay, or we'd bank forever
                int affordable = (int)Math.Min(int.MaxValue, a.Coins / rc.CoinCost);
                if (affordable <= 0)
                {
                    trace.Add($"need {rc.CoinCost} coins per {Db.Pretty(rc).ToLower()}");
                    var earn = PlanEarn(a, new Goal { Kind = GoalKind.EarnCoins, Target = (long)rc.CoinCost * Math.Max(5, batch) }, trace, urgent: true);
                    if (earn != null) return earn;
                    impossible = true; return null;
                }
                batch = Math.Min(batch, affordable);
            }
            int carried = GameRules.MaxCraftable(a, rc, a.Inv);
            string station = GameRules.StationLocationFor(Db, a, rc, a.Location);
            if (rc.Station != "none" && station == null) { impossible = true; trace.Add("no station"); return null; }

            if (carried > 0)
            {
                // a full pack has no room for the product (e.g. a new stack of spirit shards): bank everything else first
                int outSlots = rc.Outputs.Sum(o => Db.Item(o.Item).Stackable ? (a.Inv.Has(o.Item) ? 0 : 1) : o.Qty);
                int freed = rc.Inputs.Sum(i => Db.Item(i.Item).Stackable ? 0 : i.Qty);
                if (a.Inv.FreeSlots + freed < outSlots)
                {
                    var keepRoom = rc.Inputs.Select(i => i.Item).Concat(new[] { "coins" }).ToList();
                    if (rc.Tool != null) { var tl0 = GameRules.CarriedTool(Db, a, rc.Tool); if (tl0 != null) keepRoom.Add(tl0.Id); }
                    return BankTrip(a, null, keepRoom, "room for " + Db.Pretty(rc).ToLower(), trace);
                }
            }
            if (carried >= Math.Min(batch, 1) && carried > 0 && (carried >= batch || NoMoreInputsAnywhere(a, rc, carried)))
            {
                var go = GoTo(a, station, "to " + rc.Station);
                if (go != null) return go;
                trace.Add("craft " + Db.Pretty(rc));
                return new ActionState { Kind = ActionKind.Craft, Location = station, Target = recipeId, Count = count, Reason = trace[0], ActivityId = "craft:" + recipeId };
            }
            // fetch inputs (bank first, then obtain)
            var keep = rc.Inputs.Select(i => i.Item).ToList();
            if (rc.Tool != null) { var tl = GameRules.CarriedTool(Db, a, rc.Tool); if (tl != null) keep.Add(tl.Id); }
            bool bankHasAll = rc.Inputs.All(i => a.Inv.Count(i.Item) + a.Bank.Count(i.Item) >= i.Qty);
            // ...and a trip there would add to what's carried (with it all in the pack already, the rest of the batch is gathered or bought)
            if (bankHasAll && rc.Inputs.Min(i => (a.Inv.Count(i.Item) + a.Bank.Count(i.Item)) / i.Qty) <= carried) bankHasAll = false;
            // ...and an input they gather themselves is only fetched from the bank once it completes the batch: taking out the one
            // banked gold ore, going to mine more and banking it again "to make room" went round and round
            if (bankHasAll && rc.Inputs.Any(i => a.Inv.Count(i.Item) + a.Bank.Count(i.Item) < i.Qty * batch && GathersItself(a, i.Item))) bankHasAll = false;
            if (bankHasAll)
            {
                int units = rc.Inputs.Min(i => (a.Inv.Count(i.Item) + a.Bank.Count(i.Item)) / i.Qty);
                units = Math.Min(units, batch);
                var withdraw = string.Join(";", rc.Inputs.Select(i => $"{i.Item}:{i.Qty * units}"));
                if (rc.CoinCost > 0) withdraw += $";coins:{rc.CoinCost * units}";
                keep.Add("coins");
                return BankTrip(a, withdraw, keep, "materials for " + Db.Pretty(rc), trace);
            }
            int batches = BulkBatches(a, rc, batch);
            foreach (var i in rc.Inputs)
            {
                int own = a.Inv.Count(i.Item) + a.Bank.Count(i.Item);
                int need = i.Qty * batch - own;
                if (need <= 0) continue;
                // an artisan buys several batches at once when the Tradehall has them, and banks the rest
                int bulk = i.Qty * batch * batches - own;
                if (bulk > need && _s.Exchange.AskQtyAtOrBelow(i.Item, (int)Math.Ceiling(Math.Max(1, _s.Exchange.Guide(i.Item)) * 1.3), a.Id) >= bulk) need = bulk;
                trace.Add("need " + need + "x " + Db.ItemName(i.Item));
                var act = Obtain(a, i.Item, need, depth + 1, trace, out impossible);
                if (impossible) return null;
                if (act != null) return act;
            }
            impossible = true;
            return null;
        }

        /// <summary>
        /// Nobody goes to the Tradehall for one ore or one rune. Supplies they use up steadily (runes, arrows, potions, materials
        /// for a craft they work) are bought by the stack: a fair share of their spare coins, up to what's listed at that price.
        /// </summary>
        int TradeLot(Adventurer a, string item, int qty, int price)
        {
            var d = Db.Item(item);
            if (d == null || price <= 0 || a.Ironman || a.IsHuman) return qty;
            if (!d.Stackable)
            {
                // food for a fighter comes by the pack-load, not a single trout
                if (d.Heal <= 0 || !Fights(a)) return qty;
                int room = a.Inv.FreeSlots - 4, foodLot = (int)Math.Min(Math.Min(15, room), Math.Max(120, a.Coins / 6) / price);
                foodLot = Math.Min(foodLot, _s.Exchange.AskQtyAtOrBelow(item, price * 6 / 5 + 1, a.Id));
                if (foodLot > qty) LotsRounded++;
                return Math.Max(qty, foodLot);
            }
            bool usesUp = d.Category == "rune" && (a.PreferredStyle == CombatStyle.Magic || a.Skills.Level(SkillIds.Magic) >= 10)
                || d.Category == "ammo" && a.PreferredStyle == CombatStyle.Ranged
                || GameRules.IsPotion(d) && Like(a, "combat") > 0.5f
                || d.Heal > 0 && Fights(a)
                || Db.RecipesUsing.TryGetValue(item, out var uses) && uses.Any(r => r.Xp > 0 && GameRules.MeetsRecipe(a, r) && Db.Skills.TryGetValue(r.Skill, out var rs) && rs.Category == SkillCategory.Production);
            if (!usesUp) return qty;
            long spare = Math.Max(0, a.Coins - SavingsReserve(a) / 2);
            long budget = Math.Min(4000, Math.Max(120, spare / 4));
            int lot = (int)Math.Min(budget / price, price <= 5 ? 500 : 200);
            lot = Math.Min(lot, _s.Exchange.AskQtyAtOrBelow(item, price * 6 / 5 + 1, a.Id));   // a little over the cheapest ask for a proper stack
            if (lot > qty) LotsRounded++;
            return Math.Max(qty, lot);
        }
        public long LotsRounded;
        /// <summary>Diagnostics: why AI bid for a single item (with --xp-why).</summary>
        public readonly Dictionary<string, int> OneBids = new Dictionary<string, int>();
        bool Fights(Adventurer a) => Like(a, "combat") > 0.3f || a.CombatLevel >= 15;

        /// <summary>How many working batches of a recipe's inputs an artisan buys at once: as many as 60% of their coins cover, up to six.</summary>
        int BulkBatches(Adventurer a, RecipeDef rc, int batch)
        {
            if (a.Ironman) return 1;
            // training the skill without having gathered for it: buy a big load at once, like a player stocking up for a session
            bool training = a.Current != null && a.Current.Kind == GoalKind.ReachLevel && a.Current.Skill == rc.Skill;
            if (!Artisans.Is(a) && !training) return 1;
            float perBatch = (rc.Inputs.Sum(i => Math.Max(1, _s.Exchange.Guide(i.Item)) * (float)i.Qty) + rc.CoinCost) * Math.Max(1, batch);
            int most = Artisans.Is(a) ? Artisans.MaxBatches : 4;
            return Math.Max(1, Math.Min(most, (int)(a.Coins * (Artisans.Is(a) ? 0.6f : 0.5f) / Math.Max(1f, perBatch))));
        }

        /// <summary>
        /// Craft what's carried now rather than fetch a full batch? Only when the pack is full, or an input is short in the bank
        /// and isn't one they gather themselves (a gatherer fills a proper load first: two clay and a walk to the furnace,
        /// over and over, was most of a brickmaker's day).
        /// </summary>
        bool NoMoreInputsAnywhere(Adventurer a, RecipeDef rc, int carried) =>
            a.Inv.FreeSlots == 0 || rc.Inputs.Any(i => a.Bank.Count(i.Item) < i.Qty && !GathersItself(a, i.Item));

        bool GathersItself(Adventurer a, string item) =>
            Db.NodesProducing.TryGetValue(item, out var ns) && ns.Any(n => a.Skills.Level(n.Skill) >= n.Level && Db.NodeLocations.ContainsKey(n.Id)
                && (string.IsNullOrEmpty(n.ToolType) || GameRules.OwnedTool(Db, a, n.ToolType) != null));

        // ===================== combat =====================
        /// <summary>
        /// Most delvers with a bit of fight in them (about three in four) run the generated dungeons; the timid rest stick to
        /// exploring the passages. Anyone who has cleared a floor is keener still. (Noise runs 0..1.6.)
        /// </summary>
        bool WantsDungeon(Adventurer a) => a.CombatLevel >= 3   // newcomers start around 3; the floor itself picks foes they can survive
            && Noise(a.Id, "dungeon", 0) < 0.95f + Like(a, "combat") * 0.6f + a.P.RiskTolerance * 0.2f + (a.DelvesDone > 0 ? 0.3f : 0f);

        /// <summary>Prepare like for any fight (food, supplies, prayer) against the floor's boss, then go down.</summary>
        ActionState PlanDelve(Adventurer a, ResourceNodeDef n, string loc, string activityId, List<string> trace)
        {
            if (a.Skills.Level(n.Skill) < n.Level) return null;
            var foes = Delving.Candidates(Db, a, n);
            if (foes.Count == 0) return null;
            trace.Add("delve the " + n.Name);
            var prep = PlanCombat(a, foes[foes.Count - 1].Id, loc, 0, trace, lightFood: true);
            // can't afford the supplies (selling things off to raise a few coins): explore the passages for now instead
            if (prep != null && prep.Kind == ActionKind.Exchange && trace.Any(t => t.StartsWith("need ") && t.Contains(" coins for")))
            {
                trace.Add("can't afford dungeon supplies: exploring the passages instead");
                return null;
            }
            // a fight somewhere else is a supply run (e.g. cows for beef to cook): do that first, it isn't the delve
            if (prep == null || prep.Kind != ActionKind.Fight || prep.Location != loc || prep.Target != foes[foes.Count - 1].Id) return prep;
            prep.DelveNode = n.Id; prep.NodeIndex = -1; prep.ActivityId = activityId;
            prep.Reason = "delving into the " + n.Name.ToLower();
            return prep;
        }

        /// <summary>Can they buy the key to a locked hall, and spare the coins?</summary>
        bool KeyAffordable(Adventurer a, string loc)
        {
            var key = Db.Locations[loc].KeyItem;
            return _s.Shops.CheapestSelling(key, out int price) != null && a.Coins >= price * (1.6f - a.P.Spending * 0.5f);
        }

        ActionState PlanCombat(Adventurer a, string monsterId, string loc, int count, List<string> trace, bool lightFood = false)
        {
            var md = Db.Monsters[monsterId];
            // a locked hall: buy the key from its warden first (once; it opens the gate for good)
            if (!GameRules.HasKey(Db, a, loc))
            {
                var key = Db.Locations[loc].KeyItem;
                trace.Add("need " + Db.ItemName(key) + " for " + Db.LocName(loc));
                var buy = Obtain(a, key, 1, 0, trace, out bool noKey);
                return noKey ? null : buy;
            }
            // prayer users top up at the nearest altar before heading out
            if (a.Skills.Level("prayer") >= 10 && a.PrayerPoints < GameRules.MaxPrayer(a) * 0.3f && a.Knowledge > 0.3f
                && Db.StationLocations.TryGetValue("altar", out var altars))
            {
                var altar = Db.NearestOf(a.Location, altars.Where(x => GameRules.LocationAccessible(Db, a, x.Id)).Select(x => x.Id)
                                                           .Concat(GameRules.HomeHas(Db, a, "altar") ? new[] { GameRules.HouseLocation } : new string[0]));
                if (altar != null)
                {
                    trace.Add("recharge prayer at " + Db.LocName(altar));
                    var toAltar = GoTo(a, altar, "recharge prayer");
                    if (toAltar != null) return toAltar;
                    return new ActionState { Kind = ActionKind.Pray, Location = altar, Reason = "recharging prayer" };
                }
            }
            if (a.Hitpoints < a.MaxHp * 0.5f && GameRules.FoodCount(Db, a.Inv) == 0)
            {
                // Resting where the locals attack you on sight only gets you set upon again: walk to a bank first.
                if (GameRules.Ambusher(Db, a, a.Location) != null && NearestBank(a) is string safe && safe != a.Location)
                {
                    trace.Add("leaving hostile ground to rest");
                    var away = GoTo(a, safe, "rest somewhere safe");
                    if (away != null) return away;
                }
                trace.Add("resting to recover life points");
                int mins = Math.Min(6, a.MaxHp - a.Hitpoints);
                return new ActionState { Kind = ActionKind.Idle, Location = a.Location, EndTick = _s.Tick + mins * Simulation.TicksPerMinute, Reason = "resting (low life points)" };
            }
            // style supplies
            if (a.PreferredStyle == CombatStyle.Ranged && !GameRules.CanUseRanged(Db, a))
            {
                var r = PlanRangedKit(a, trace);
                if (r != null) return r;
                if (!GameRules.CanUseRanged(Db, a))
                {
                    a.NaturalStyle = CombatStyle.Ranged; a.PreferredStyle = CombatStyle.Melee; trace.Add("gave up on ranged for now");
                    // a wielded bow forces Ranged, so swap to a melee weapon we carry, or put the bow away and use fists
                    if (a.Gear.Def(Db, EquipSlot.Weapon)?.WeaponStyle == CombatStyle.Ranged)
                    {
                        var melee = a.Inv.Slots.Select(s => Db.Item(s.Id)).Where(d => d != null && d.Slot == EquipSlot.Weapon && d.WeaponStyle == CombatStyle.Melee && GameRules.CanEquip(Db, a, d))
                            .OrderByDescending(d => d.AttackBonus + d.StrengthBonus).FirstOrDefault();
                        if (melee != null || a.Inv.FreeSlots > 0) return new ActionState { Kind = ActionKind.Equip, Item = melee?.Id ?? "-Weapon", Location = a.Location, Reason = "put the bow away" };
                    }
                }
            }
            if (a.PreferredStyle == CombatStyle.Magic)
            {
                // like any sensible mage: wear the staff, tome or pendant that pays for your best one-rune spell
                var freeSpell = Db.SpellList.LastOrDefault(s => s.Level <= a.Skills.Level(SkillIds.Magic) && s.Runes.Count == 1);
                if (freeSpell != null && !GameRules.ProvidedRunes(Db, a).Contains(freeSpell.Runes[0].Item))
                {
                    string rune = freeSpell.Runes[0].Item;
                    var givers = Db.Items.Values.Where(d => d.ProvidesRune == rune && GameRules.CanEquip(Db, a, d)).OrderBy(d => d.Value).ToList();
                    var ownedGiver = givers.FirstOrDefault(d => a.Inv.Has(d.Id) || a.Bank.Count(d.Id) > 0);
                    if (ownedGiver != null)
                    {
                        if (a.Inv.Has(ownedGiver.Id)) return Wield(a, ownedGiver.Id, "wear " + ownedGiver.Name, trace);
                        var w = EnsureCarried(a, ownedGiver.Id, 1, 1, trace, out _); if (w != null) return w;
                    }
                    else
                    {
                        var cheapest = givers.FirstOrDefault(d => Obtainable(a, d.Id, 1));
                        if (cheapest != null && a.Coins >= Math.Max(_s.Exchange.Guide(cheapest.Id), cheapest.Value) * 1.3)
                        {
                            trace.Add($"get {cheapest.Name} to cast {freeSpell.Name} for free");
                            var buy = Obtain(a, cheapest.Id, 1, 1, trace, out bool noGiver);
                            if (!noGiver && buy != null) return buy;
                        }
                    }
                }
                // a caster needs empty hands or a staff
                var wpn = a.Gear.Def(Db, EquipSlot.Weapon);
                if (wpn != null && wpn.WeaponStyle != CombatStyle.Magic)
                {
                    var staff = a.Inv.Slots.Concat(a.Bank.Slots).Select(s => Db.Item(s.Id)).Where(d => d != null && d.WeaponStyle == CombatStyle.Magic && GameRules.CanEquip(Db, a, d)).OrderByDescending(d => d.MagicBonus).FirstOrDefault();
                    if (staff != null && a.Inv.Has(staff.Id)) return Wield(a, staff.Id, "wield staff", trace);
                    if (staff != null) { var w = EnsureCarried(a, staff.Id, 1, 1, trace, out _); if (w != null) return w; }
                    var buy = Obtain(a, "staff", 1, 1, trace, out bool noStaff);
                    if (!noStaff && buy != null) return buy;
                    if (noStaff && a.Inv.FreeSlots > 0) GameRules.Unequip(_s, a, EquipSlot.Weapon);
                }
                var spell = GameRules.BestSpell(Db, a, true);
                {
                    // the strongest spell we can keep paying for. A free cantrip (staff runes) keeps us fighting, but a mage with
                    // the coins stocks mind or chaos runes for the bolt or blast that hits twice as hard.
                    int Cost(SpellDef s) => GameRules.RuneCostPerCast(Db, a, s, _s.Exchange.Guide);
                    var known = Db.SpellList.Where(s => s.Level <= a.Skills.Level(SkillIds.Magic)).ToList();
                    var want = known.Where(s => Cost(s) * 40L <= a.Coins * 0.6).OrderByDescending(GameRules.SpellPower).FirstOrDefault()
                               ?? (spell == null ? known.OrderBy(Cost).FirstOrDefault() : null);
                    if (want != null && spell != null && (GameRules.SpellPower(want) < GameRules.SpellPower(spell) * 1.25f || GameRules.HasRunesFor(Db, a, want, 1))) want = null;
                    if (want != null)
                    {
                        long perCast = Cost(want);
                        int casts = (int)Math.Max(20, Math.Min(200, a.Coins * 0.6 / Math.Max(1, perCast)));
                        foreach (var rq in want.Runes)
                        {
                            if (GameRules.ProvidedRunes(Db, a).Contains(rq.Item)) continue;
                            var act = EnsureCarried(a, rq.Item, rq.Qty * casts, 1, trace, out bool imp);
                            if (act != null) return act;
                            if (imp && spell != null) break;   // no bolt runes to be had: the cantrip will do
                            if (imp) { a.NaturalStyle = CombatStyle.Magic; a.PreferredStyle = CombatStyle.Melee; break; }
                        }
                    }
                }
                a.AutoSpell = GameRules.BestSpell(Db, a, true)?.Id;
                if (a.AutoSpell == null && a.PreferredStyle == CombatStyle.Magic)
                { a.NaturalStyle = CombatStyle.Magic; a.PreferredStyle = CombatStyle.Melee; trace.Add("no runes: melee for now, magic again once we can afford a staff"); }
            }
            if (a.PreferredStyle == CombatStyle.Melee && a.Gear.Def(Db, EquipSlot.Weapon)?.WeaponStyle != CombatStyle.Melee)
            {
                var w = a.Inv.Slots.Concat(a.Bank.Slots).Select(s => Db.Item(s.Id)).Where(d => d != null && d.Slot == EquipSlot.Weapon && d.WeaponStyle == CombatStyle.Melee && GameRules.CanEquip(Db, a, d))
                    .OrderByDescending(d => GearScore(d, CombatStyle.Melee)).FirstOrDefault();
                if (w != null)
                {
                    if (a.Inv.Has(w.Id)) return Wield(a, w.Id, "wield melee weapon", trace);
                    var r = EnsureCarried(a, w.Id, 1, 1, trace, out _);
                    if (r != null) return r;
                }
                // no melee weapon at all: fight with fists rather than holding an empty bow
                if (a.Gear.Def(Db, EquipSlot.Weapon)?.WeaponStyle == CombatStyle.Ranged && a.Inv.FreeSlots > 0) GameRules.Unequip(_s, a, EquipSlot.Weapon);
            }
            // a bone satchel turns the bones that drop into Prayer XP: fighters who own one carry it, and well-off ones who care about Prayer buy one
            if (!a.Inv.Slots.Any(sl => (Db.Item(sl.Id)?.AutoBuryPct ?? 0) > 0))
            {
                var satchel = Db.Items.Values.Where(d => d.AutoBuryPct > 0 && GameRules.MeetsReqs(a, d.EquipReqs)).OrderByDescending(d => d.AutoBuryPct).FirstOrDefault();
                if (satchel != null)
                {
                    if (a.Bank.Count(satchel.Id) > 0) { var w = EnsureCarried(a, satchel.Id, 1, 1, trace, out _); if (w != null) return w; }
                    else if (!a.Ironman && Like(a, "prayer") > 0.3f && a.Coins > Math.Max(_s.Exchange.Guide(satchel.Id), satchel.Value) * 4
                             && _s.Exchange.AskQtyAtOrBelow(satchel.Id, int.MaxValue, a.Id) > 0 && _s.Rng.Chance(0.3))
                    {
                        trace.Add("get a " + satchel.Name);
                        var bs = Obtain(a, satchel.Id, 1, 1, trace, out bool noS);
                        if (!noS && bs != null) return bs;
                    }
                }
            }
            // potions: veterans bring the ones they own, and well-off fighters buy some
            if (a.Knowledge > 0.25f && !a.Inv.Slots.Any(sl => GameRules.IsPotion(Db.Item(sl.Id))))
            {
                var owned = a.Bank.Slots.Select(sl => Db.Item(sl.Id)).FirstOrDefault(d => GameRules.IsPotion(d) && d.BoostSkills.Any(k => Db.Skills[k].Category == SkillCategory.Combat));
                if (owned != null)
                {
                    var w = EnsureCarried(a, owned.Id, Math.Min(3, a.Bank.Count(owned.Id)), 1, trace, out _);
                    if (w != null) return w;
                }
                else if (a.P.Efficiency > 0.55f && a.Coins > 3000 && !a.Ironman && _s.Rng.Chance(0.25))
                {
                    var off = GameRules.OffenceSkill(a, a.PreferredStyle == CombatStyle.None ? CombatStyle.Melee : a.PreferredStyle);
                    var want = Db.Items.Values.Where(d => GameRules.IsPotion(d) && (d.BoostSkills.Contains(off) || d.BoostSkills.Contains(SkillIds.Strength)) && _s.Exchange.BestAsk(d.Id) != null)
                        .OrderBy(d => _s.Exchange.BestAsk(d.Id).Price).FirstOrDefault();
                    if (want != null && _s.Exchange.BestAsk(want.Id).Price * 3 < a.Coins / 10)
                    {
                        trace.Add("stock up on " + want.Name);
                        var buy = Obtain(a, want.Id, 3, 1, trace, out bool noPot);
                        if (!noPot && buy != null) return buy;
                    }
                }
            }
            // familiars and thralls: summoners and necromancers bring the ones they made; well-off fighters buy one
            if (!a.Inv.Slots.Any(sl => GameRules.IsCompanion(Db.Item(sl.Id))) && !GameRules.Companions(a, _s.Tick).Any())
            {
                var ownedC = a.Bank.Slots.Select(sl => Db.Item(sl.Id)).Where(d => GameRules.IsCompanion(d) && GameRules.MeetsReqs(a, d.EquipReqs))
                    .OrderByDescending(d => d.CompanionMaxHit).FirstOrDefault();
                if (ownedC != null)
                {
                    var w = EnsureCarried(a, ownedC.Id, Math.Min(2, a.Bank.Count(ownedC.Id)), 1, trace, out _);
                    if (w != null) return w;
                }
                else if (a.Coins > 2000 && !a.Ironman && a.Knowledge > 0.3f && _s.Rng.Chance(0.2))
                {
                    var want = Db.Items.Values.Where(d => GameRules.IsCompanion(d) && GameRules.MeetsReqs(a, d.EquipReqs) && _s.Exchange.BestAsk(d.Id) != null
                                                          && _s.Exchange.BestAsk(d.Id).Price * 2 < a.Coins / 10).OrderByDescending(d => d.CompanionMaxHit).FirstOrDefault();
                    if (want != null)
                    {
                        trace.Add("get a " + want.Name);
                        var buy = Obtain(a, want.Id, 2, 1, trace, out bool noC);
                        if (!noC && buy != null) return buy;
                    }
                }
            }
            // food
            GameRules.EstimateFight(Db, a, md, out float ttk, out float dmg);
            int foodWanted = 0;
            if (dmg > a.MaxHp * 0.08f) foodWanted = (int)Math.Ceiling(Math.Min(20, 4 + dmg * 6 / 8f) * (1.2f - a.P.RiskTolerance));
            if (a.Knowledge < 0.15f && Noise(a.Id, "forgetfood", 0) > 0.7f) foodWanted = 0; // beginners forget to bring food
            int haveFood = GameRules.FoodCount(Db, a.Inv);
            if (lightFood && dmg * 2 < a.MaxHp * 0.6f) foodWanted = Math.Min(foodWanted, haveFood);   // an easy floor: go with what's in the pack
            foodWanted = Math.Min(foodWanted, a.Inv.Capacity - 10);   // leave room for runes, coins and loot (else "make room for loot" never ends)
            if (foodWanted > 0 && haveFood < Math.Max(1, foodWanted / 3))
            {
                string food = PickFood(a, foodWanted);
                if (food != null)
                {
                    trace.Add($"need food ({foodWanted}x {Db.ItemName(food)})");
                    var keepCombat = a.Inv.Slots.Where(s => (Db.Item(s.Id)?.Heal ?? 0) > 0 || Db.Item(s.Id)?.Category == "rune").Select(s => s.Id).ToList();
                    var act = EnsureCarried(a, food, foodWanted, 1, trace, out bool imp, keepCombat);
                    if (act != null) return act;
                }
            }
            if (a.Inv.FreeSlots < 4)
            {
                var keep = a.Inv.Slots.Where(s => (Db.Item(s.Id)?.Heal ?? 0) > 0 || Db.Item(s.Id)?.Category == "rune" || s.Id == "coins").Select(s => s.Id).ToList();
                // a pack stuffed with food would still be full after banking everything else: bank the food too (it gets re-withdrawn at the planned amount)
                int toolSlots = a.Inv.Slots.Select(s => Db.Item(s.Id)?.ToolType).Where(t => t != null).Distinct().Count();
                if (a.Inv.Slots.Count(s => keep.Contains(s.Id)) + toolSlots > a.Inv.Capacity - 4)
                    keep = keep.Where(id => Db.Item(id)?.Category == "rune" || id == "coins").Distinct().ToList();
                return BankTrip(a, null, keep, "make room for loot", trace);
            }
            var go = GoTo(a, loc, "to fight " + md.Name);
            if (go != null) return go;
            trace.Add("fight " + md.Name);
            return new ActionState { Kind = ActionKind.Fight, Location = loc, Target = monsterId, Count = count, Reason = trace[0], ActivityId = $"combat:{monsterId}@{loc}" };
        }

        ActionState PlanRangedKit(Adventurer a, List<string> trace)
        {
            var bow = a.Gear.Def(Db, EquipSlot.Weapon);
            if (bow == null || bow.WeaponStyle != CombatStyle.Ranged)
            {
                var owned = a.Inv.Slots.Concat(a.Bank.Slots).Select(s => Db.Item(s.Id)).Where(d => d != null && d.WeaponStyle == CombatStyle.Ranged && GameRules.CanEquip(Db, a, d))
                    .OrderByDescending(d => d.RangedBonus).FirstOrDefault();
                if (owned != null)
                {
                    if (a.Inv.Has(owned.Id)) return Wield(a, owned.Id, "wield bow", trace);
                    return EnsureCarried(a, owned.Id, 1, 1, trace, out _);
                }
                var best = Db.Items.Values.Where(d => d.WeaponStyle == CombatStyle.Ranged && GameRules.CanEquip(Db, a, d)).OrderBy(d => d.Value).FirstOrDefault();
                if (best == null) return null;
                var act = Obtain(a, best.Id, 1, 1, trace, out bool imp);
                return imp ? null : act;
            }
            var ammo = Db.Items.Values.Where(d => d.AmmoClass == bow.AmmoClass && d.Slot == EquipSlot.Ammo && d.AmmoTier <= bow.AmmoTier && GameRules.CanEquip(Db, a, d))
                .OrderByDescending(d => a.Inv.Count(d.Id) + a.Bank.Count(d.Id) > 0 ? 1000 + d.AmmoTier : d.AmmoTier).FirstOrDefault();
            if (ammo == null) return null;
            if (a.Inv.Has(ammo.Id)) return new ActionState { Kind = ActionKind.Equip, Item = ammo.Id, Reason = "equip arrows" };
            // a quiver that catches arrows pays for itself quickly
            if (GameRules.AmmoRecoverChance(Db, a) <= GameRules.BaseArrowPickupPct / 100f)
            {
                var quiver = Db.Items.Values.Where(d => d.AmmoRecoverPct > 0 && GameRules.CanEquip(Db, a, d)).OrderByDescending(d => d.AmmoRecoverPct).ToList();
                var ownedQ = quiver.FirstOrDefault(d => a.Inv.Has(d.Id) || a.Bank.Count(d.Id) > 0);
                if (ownedQ != null)
                {
                    if (a.Inv.Has(ownedQ.Id)) return Wield(a, ownedQ.Id, "wear " + ownedQ.Name, trace);
                    var wq = EnsureCarried(a, ownedQ.Id, 1, 1, trace, out _); if (wq != null) return wq;
                }
                else
                {
                    var buyable = quiver.FirstOrDefault(d => a.Coins >= Math.Max(_s.Exchange.Guide(d.Id), d.Value) * 2 && Obtainable(a, d.Id, 1));
                    // it's an optional upgrade: if a bid for a quiver or what goes into one just went unfilled, carry on without it for now
                    if (buyable != null && QuiverBidFailedRecently(a, quiver)) { trace.Add("no quiver for sale right now"); buyable = null; }
                    if (buyable != null) { trace.Add("get a " + buyable.Name); var bq = Obtain(a, buyable.Id, 1, 1, trace, out bool noQ); if (!noQ && bq != null) return bq; }
                }
            }
            // bring what we own; only buy more when we're nearly out, and only what we can afford
            int haveAmmo = a.Inv.Count(ammo.Id) + a.Bank.Count(ammo.Id);
            int each = Math.Max(1, _s.Exchange.Guide(ammo.Id));
            int want = haveAmmo >= 30 ? haveAmmo : Math.Max(30, Math.Min(150, (int)(a.Coins * 0.6 / each)));
            var r2 = EnsureCarried(a, ammo.Id, want, 1, trace, out bool imp2);
            return imp2 ? null : r2;
        }

        bool QuiverBidFailedRecently(Adventurer a, List<ItemDef> quivers)
        {
            var recent = a.Failures.Where(f => f.Tick > _s.Tick - 2 * Simulation.TicksPerHour && f.Text.StartsWith("Nobody sold ")).Select(f => f.Text).ToList();
            if (recent.Count == 0) return false;
            var names = new HashSet<string>();
            foreach (var q in quivers)
            {
                names.Add(q.Name);
                if (Db.RecipesProducing.TryGetValue(q.Id, out var rs)) foreach (var r in rs) foreach (var i in r.Inputs) names.Add(Db.ItemName(i.Item));
            }
            return recent.Any(t => names.Any(n => t.StartsWith("Nobody sold " + n + " at")));
        }

        string PickFood(Adventurer a, int want)
        {
            // prefer what we already own (enough of it to be worth the trip), then the food that costs least per life point
            // healed, counting the walk to get it: a fighter up north buys salmon at the outpost, not bread across the realm
            var owned = a.Bank.Slots.Select(s => Db.Item(s.Id)).Where(d => d != null && d.Heal > 0 && a.Bank.Count(d.Id) + a.Inv.Count(d.Id) >= Math.Max(3, want / 2))
                .OrderByDescending(d => d.Heal).FirstOrDefault();
            if (owned != null) return owned.Id;
            want = Math.Max(1, want);
            float cpt = CoinsPerTick(a), thrift = 1.4f - a.P.Spending;
            var hall = a.Ironman ? null : KnownExchange(a);
            string best = null; float bestCost = float.MaxValue;
            foreach (var d in Db.Items.Values)
            {
                if (d.Heal <= 0 || !Obtainable(a, d.Id, 1, hope: false)) continue;   // never plan on food nobody sells
                float walk = float.MaxValue;
                if (Db.ShopsSelling.TryGetValue(d.Id, out var shops))
                    foreach (var sh in shops)
                        if (_s.Shops.Stock(sh.Id, d.Id) > 0 && GameRules.LocationAccessible(Db, a, sh.Location)) walk = Math.Min(walk, Db.Distance(a.Location, sh.Location) / 3f);
                if (hall != null && d.Tradeable && _s.Exchange.AskQtyAtOrBelow(d.Id, Math.Max(1, _s.Exchange.Guide(d.Id)) * 3 / 2 + 1, a.Id) >= want / 2)
                    walk = Math.Min(walk, Db.Distance(a.Location, hall) / 3f);
                if (walk == float.MaxValue) walk = 3000;   // they'd have to make or catch it: possible, but a long job
                float cost = (Math.Max(1, _s.Exchange.Guide(d.Id)) * want * thrift / cpt + walk) / (d.Heal * (float)want);
                if (cost < bestCost) { bestCost = cost; best = d.Id; }
            }
            return best;
        }

        ActionState EquipOwnedUpgrades(Adventurer a, List<string> trace)
        {
            var style = a.PreferredStyle == CombatStyle.None ? CombatStyle.Melee : a.PreferredStyle;
            var list = new List<string>();
            foreach (var s in a.Inv.Slots)
            {
                var d = Db.Item(s.Id);
                if (d == null || d.Slot == EquipSlot.None || d.Slot == EquipSlot.Ammo || d.Category == "tool") continue;
                if (d.Slot == EquipSlot.Weapon && d.WeaponStyle != style) continue;
                if (d.Slot == EquipSlot.Shield && a.Gear.Def(Db, EquipSlot.Weapon)?.TwoHanded == true) continue;   // would take the bow off: the two swap forever
                if (!GameRules.CanEquip(Db, a, d)) continue;
                if (GearScore(d, style) > GearScore(a.Gear.Def(Db, d.Slot), style) && !list.Contains(d.Id)) list.Add(d.Id);
            }
            if (list.Count == 0) return null;
            if (list.Any(id => !GameRules.RoomToEquip(Db, a, id))) return Wield(a, list.First(id => !GameRules.RoomToEquip(Db, a, id)), "equip upgrades", trace);
            trace.Add("equip " + string.Join(", ", list.Select(Db.ItemName)));
            _s.Publish(new SimEvent { Type = SimEventType.EquipmentUpgraded, Actor = a.Id, Item = list[0], World = a.World });
            return new ActionState { Kind = ActionKind.Equip, Item = string.Join(";", list), Reason = "equip upgrades" };
        }

        /// <summary>
        /// Put something on. A two-handed bow over a sword and shield puts both back in the pack: with no room for them the
        /// swap can't happen, so bank what isn't needed first (this used to fail quietly and repeat).
        /// </summary>
        ActionState Wield(Adventurer a, string itemId, string reason, List<string> trace)
        {
            if (!GameRules.RoomToEquip(Db, a, itemId))
            {
                var keep = a.Inv.Slots.Select(s => s.Id).Where(id => id == itemId || id == "coins" || Db.Item(id) is ItemDef d
                    && (d.Heal > 0 || d.Category == "rune" || d.Slot == EquipSlot.Ammo)).Distinct().ToList();
                return BankTrip(a, null, keep, "room to put on " + Db.ItemName(itemId).ToLower(), trace);
            }
            return new ActionState { Kind = ActionKind.Equip, Item = itemId, Reason = reason };
        }

        // ===================== obtaining items =====================
        /// <summary>
        /// What an hour of this adventurer's time is worth in coins. Like real players, the better-off value their time more,
        /// so they'd rather buy materials than go and gather every one themselves.
        /// </summary>
        float CoinsPerTick(Adventurer a) => 0.15f + a.Skills.Total(Db.Skills.Keys) * 0.004f + a.CombatLevel * 0.01f
                                            + Math.Min(4f, (float)Math.Sqrt(Math.Max(0, a.Coins)) / 60f) * (0.5f + a.P.Efficiency);

        /// <summary>
        /// Stopping a skill session to gather or hunt its materials is a chore most players would pay to skip:
        /// efficient and wealthy adventurers buy their supplies, the thrifty and the ones who enjoy that skill still gather.
        /// </summary>
        float DetourFactor(Adventurer a, int depth, string skill)
        {
            if (depth < 1) return 1f;
            float f = 1.25f + 0.6f * a.P.Efficiency + 0.4f * a.P.Spending;
            if (skill != null) f *= 1.15f - 0.6f * Like(a, skill);
            return Math.Max(1f, f);
        }

        /// <summary>
        /// Chooses the cheapest legitimate way to obtain an item: shop, Tradehall, gathering, crafting or looting.
        /// </summary>
        int _obtainDepth;
        readonly HashSet<string> _obtaining = new HashSet<string>();

        public ActionState Obtain(Adventurer a, string item, int qty, int depth, List<string> trace, out bool impossible)
        {
            impossible = false;
            if (qty <= 0) return null;
            // cycle / depth guard: "food → cook fish → fight for fish → need food" must terminate
            if (_obtainDepth >= MaxDepth || _obtaining.Contains(item)) { impossible = true; trace.Add("circular need: " + Db.ItemName(item)); return null; }
            _obtainDepth++; _obtaining.Add(item);
            try { return ObtainInner(a, item, qty, depth, trace, out impossible); }
            finally { _obtainDepth--; _obtaining.Remove(item); }
        }

        string _waitingOnBid;

        /// <summary>How long an adventurer leaves a bid on the book before coming back to raise it.</summary>
        long BidPatience(Adventurer a) => (long)(Simulation.TicksPerHour * (0.5f + a.P.Patience));

        bool WaitingOnOwnBid(Adventurer a, string item) =>
            _s.Exchange.OrdersOf(a.Id).Any(o => o.Buy && o.Item == item && _s.Tick - o.Tick < BidPatience(a));

        ActionState ObtainInner(Adventurer a, string item, int qty, int depth, List<string> trace, out bool impossible)
        {
            impossible = false;
            var d = Db.Item(item);
            float cpt = CoinsPerTick(a);
            var opts = new List<(string kind, string target, float cost)>();
            float thrift = 1.4f - a.P.Spending;

            // the cheapest shop; for food, the one that's cheapest once the walk is counted (a fighter up north buys salmon at
            // the outpost, not across the realm). Letting every purchase go to the nearest shop instead took about 15% of the
            // Tradehall's trade away (feathers, thread...), so other goods keep the old rule.
            ShopDef shop = null; float shopCost = float.MaxValue;
            var cheapest = d.Heal > 0 ? null : _s.Shops.CheapestSelling(item, out _);
            if (Db.ShopsSelling.TryGetValue(item, out var sellers))
                foreach (var sh in sellers)
                {
                    int shelf = _s.Shops.Stock(sh.Id, item);
                    if (shelf <= 0 || !(a.KnownLocations.Contains(sh.Location) | a.Knowledge > 0.2f) || !GameRules.LocationAccessible(Db, a, sh.Location)) continue;
                    if (d.Heal <= 0 && sh != cheapest) continue;
                    // a shelf of three for a need of twenty means coming back again and again while it restocks
                    int trips = shelf >= qty ? 1 : (qty + shelf - 1) / shelf;
                    float c = _s.Shops.SellPrice(sh, item) * qty * thrift / cpt + Db.Distance(a.Location, sh.Location) / 3f + (trips - 1) * 600f;
                    if (c < shopCost) { shopCost = c; shop = sh; }
                }
            if (shop != null) opts.Add(("shop", shop.Id, shopCost));

            var knownHall = KnownExchange(a);
            if (!a.Ironman && knownHall != null && d.Tradeable)
            {
                int price = ExchangeBuyPrice(a, item, qty);
                // sellers listed right now make a bid quick; past trading only counts when no shop stocks it,
                // otherwise a low bid just waits for hours while the general store has it ("Nobody sold Thread at 5")
                int asks = _s.Exchange.AskQtyAtOrBelow(item, price, a.Id);
                // a big order (420 headless arrows) only counts as supplied if that much changed hands lately,
                // over and above what other buyers are already waiting for
                bool supply = asks >= Math.Min(qty, 5) || (shop == null
                    && _s.Exchange.RecentVolume(item) >= qty + _s.Exchange.OrdersFor(item, true).Where(o => o.Owner != a.Id).Sum(o => (long)o.Remaining));
                // a bid for this that just went unfilled: nobody is selling, so don't stand at the Tradehall again for a while
                string unsold = "Nobody sold " + d.Name + " at";
                bool justFailed = asks < qty && a.Failures.Any(f => f.Tick > _s.Tick - 2 * Simulation.TicksPerHour && f.Text.StartsWith(unsold));
                if (price > 0 && !justFailed)
                {
                    // A full, affordable batch at a fair ask saves a sourcing trip during training.
                    bool ready = asks >= qty && (long)price * qty <= a.Coins / 4 && price <= d.Value;
                    float cost = (long)price * qty * thrift / cpt;
                    if (ready) cost *= 1f - 0.45f * a.P.Efficiency;
                    opts.Add(("exchange", null, cost + Db.Distance(a.Location, knownHall) / 3f + (ready ? 5 : supply ? 50 : 900)));
                }
            }
            if (Db.NodesProducing.TryGetValue(item, out var nodes))
                foreach (var n in nodes)
                {
                    if (a.Skills.Level(n.Skill) < n.Level || !Db.NodeLocations.TryGetValue(n.Id, out var nl)) continue;
                    // the nearest place to gather it where nothing would set on them and kill them
                    // (somewhere a little risky only when there's nowhere safe)
                    var open = nl.Where(l => GameRules.LocationAccessible(Db, a, l.Id)).Select(l => (id: l.Id, risk: AmbushDanger(a, l.Id, out float tol) / Math.Max(0.01f, tol))).ToList();
                    var loc = NearestUncrowded(a, n.Id, open.Where(l => l.risk <= 1).Select(l => l.id)) ?? NearestUncrowded(a, n.Id, open.Where(l => l.risk <= 3).Select(l => l.id));
                    if (loc == null) continue;
                    var tool = GameRules.OwnedTool(Db, a, n.ToolType);
                    float rate = GameRules.GatherChance(n, a.Skills.Level(n.Skill), tool?.ToolTier ?? 1) / n.AttemptTicks;
                    float cost = qty / Math.Max(0.001f, rate) * 1.2f + Db.Distance(a.Location, loc) / 3f + (tool == null && !string.IsNullOrEmpty(n.ToolType) ? 300 : 0);
                    cost *= 0.8f + 0.4f * (1 - Like(a, n.Skill));
                    cost *= DetourFactor(a, depth, n.Skill);
                    opts.Add(("gather", n.Id + "@" + loc, cost));
                }
            if (Db.RecipesProducing.TryGetValue(item, out var recipes))
                foreach (var rc in recipes)
                {
                    // never plan a craft on a part nobody sells and they can't make (a fletcher with no Smithing bidding for arrowheads):
                    // that bid just waits; better to buy the finished thing or get it another way
                    if (!GameRules.MeetsRecipe(a, rc) || !InputsObtainable(a, rc, depth, hope: false)) continue;
                    if (rc.Inputs.Any(i => GameRules.QuestNeed(Db, a, i.Item, out _) > 0)) continue;
                    int perCraft = rc.Outputs.First(o => o.Item == item).Qty;
                    int crafts = (qty + perCraft - 1) / perCraft;
                    float inputs = rc.Inputs.Sum(i => (a.Inv.Count(i.Item) + a.Bank.Count(i.Item) >= i.Qty * crafts) ? 0 : _s.Exchange.Guide(i.Item) * i.Qty * crafts / cpt);
                    opts.Add(("craft", rc.Id, (crafts * rc.Ticks * 1.3f + inputs + rc.CoinCost * crafts / cpt) * DetourFactor(a, depth, rc.Skill)));
                }
            if (Db.MonstersDropping.TryGetValue(item, out var mons))
                foreach (var m in mons)
                {
                    if (!Db.MonsterLocations.TryGetValue(m.Id, out var ml)) continue;
                    var loc = Db.NearestOf(a.Location, ml.Where(l => GameRules.LocationAccessible(Db, a, l.Id)).Select(l => l.Id));
                    if (loc == null) continue;
                    GameRules.EstimateFight(Db, a, m, out float ttk, out float dmg);
                    if (dmg > a.MaxHp * 1.5f || ttk > 300) continue;
                    float p = DropRate(m, item);
                    if (p <= 0) continue;
                    opts.Add(("loot", m.Id + "@" + loc, (qty / p * (ttk + 10) + Db.Distance(a.Location, loc) / 3f) * DetourFactor(a, depth, "combat")));
                }
            if (opts.Count == 0) { impossible = true; trace.Add("can't obtain " + d.Name); return null; }
            // their bid for it is already on the book: no standing at the Tradehall waiting for it, they go and do
            // something else and come back when it fills (or once it's gone stale, to bid again a little higher)
            // (unless they can quickly make or gather it themselves: a dozen rivets from one bar beats waiting on a bid nobody fills)
            if (!a.IsHuman && !Raids.Committed(_s, a) && WaitingOnOwnBid(a, item) && !opts.Any(o => o.kind != "exchange" && o.cost < 600))
            {
                trace.Add("waiting on their Tradehall bid for " + d.Name);
                _waitingOnBid = item;
                return null;
            }
            long needCoins = 0;

            foreach (var o in opts.OrderBy(o => o.cost * (0.7f + 0.6f * Noise(a.Id, o.kind + item, a.Knowledge))))
            {
                bool imp;
                ActionState act = null;
                switch (o.kind)
                {
                    case "shop":
                        {
                            var sh = Db.Shops[o.target];
                            int canBuy = Math.Min(qty, _s.Shops.Stock(sh.Id, item));
                            long cost = (long)_s.Shops.SellPrice(sh, item) * canBuy;
                            if (a.Coins < cost) { if (a.Coins >= _s.Shops.SellPrice(sh, item)) canBuy = (int)(a.Coins / _s.Shops.SellPrice(sh, item)); else { needCoins = Math.Max(needCoins, cost); break; } cost = (long)_s.Shops.SellPrice(sh, item) * canBuy; }
                            canBuy = Math.Min(canBuy, a.Inv.SpaceFor(Db, item));
                            if (canBuy <= 0)
                            {
                                if (a.Inv.FreeSlots == 0) return BankTrip(a, null, new[] { "coins" }, "space to shop", trace);
                                break;
                            }
                            if (a.Inv.Count("coins") < cost)
                            {
                                trace.Add("withdraw coins");
                                return BankTrip(a, $"coins:{cost}", a.Inv.Slots.Where(s => Db.Item(s.Id)?.ToolType != null).Select(s => s.Id), "coins for shopping", trace);
                            }
                            var go = GoTo(a, sh.Location, "shopping at " + sh.Name);
                            if (go != null) { trace.Add("go to " + sh.Name); return go; }
                            trace.Add($"buy {canBuy}x {d.Name} from {sh.Name}");
                            return new ActionState { Kind = ActionKind.ShopBuy, Target = sh.Id, Item = item, Count = canBuy, Location = sh.Location, Reason = trace[0] };
                        }
                    case "exchange":
                        {
                            int price = ExchangeBuyPrice(a, item, qty);
                            int lot = TradeLot(a, item, qty, price);
                            if (lot > qty) price = Math.Max(price, ExchangeBuyPrice(a, item, lot));
                            int maxQty = (int)Math.Min(lot, a.Coins / Math.Max(1, price));
                            // nobody walks to the Tradehall for a single cheap thing they need several of: earn enough for a proper lot first
                            // (an artisan for a full one)
                            int minLot = Artisans.Is(a) ? Math.Min(qty, 14) : Math.Min(qty, price <= 100 ? 5 : price <= 1000 ? 2 : 1);
                            if (maxQty < minLot) { needCoins = Math.Max(needCoins, (long)price * qty); break; }
                            var hall = ExchangeFor(a);
                            var go = GoTo(a, hall, "buying " + d.Name);
                            if (go != null) { trace.Add("go to Tradehall"); return go; }
                            trace.Add($"bid {maxQty}x {d.Name} @ {price}");
                            if (maxQty == 1 && Diagnostics.XpSource.Enabled) { var k = (a.Current?.Kind.ToString() ?? "none") + (qty == 1 ? " needs 1" : " can afford 1") + " " + (d.Category ?? "?"); OneBids[k] = OneBids.TryGetValue(k, out var c) ? c + 1 : 1; }
                            return new ActionState { Kind = ActionKind.Exchange, Target = "buy", Item = item, Count = maxQty, Price = price, Location = a.Location, Reason = trace[0], ActivityId = "trade@" + hall };
                        }
                    case "gather":
                        {
                            var p = o.target.Split('@');
                            act = PlanGather(a, p[0], p[1], qty, trace, out imp);
                            if (!imp) return act;
                            break;
                        }
                    case "craft":
                        act = PlanCraft(a, o.target, qty, trace, out imp, depth);
                        if (!imp) return act;
                        break;
                    case "loot":
                        {
                            var p = o.target.Split('@');
                            act = PlanCombat(a, p[0], p[1], 0, trace);
                            if (act != null) return act;
                            break;
                        }
                }
            }
            if (needCoins > 0 && _obtainDepth <= 2)
            {
                // can't afford it: go make the money (sell surplus or do a money-making activity), then come back
                trace.Add($"need {needCoins:N0} coins for {d.Name}");
                var earn = PlanEarn(a, new Goal { Kind = GoalKind.EarnCoins, Target = needCoins }, trace, urgent: true);
                if (earn != null) return earn;
            }
            impossible = true;
            trace.Add("no affordable way to get " + d.Name);
            if (a.Knowledge < 0.4f) _s.Publish(new SimEvent { Type = SimEventType.NeedHelp, Actor = a.Id, Item = item, Text = "obtain", World = a.World });
            return null;
        }

        /// <summary>Buy goods that are already listed on the Tradehall, at the listed price, with our own coins.</summary>
        ActionState BuyListed(Adventurer a, Goal g, List<string> trace)
        {
            int need = (int)g.Target - a.Inv.Count(g.Item) - a.Bank.Count(g.Item);
            var bidHall = ExchangeFor(a);
            if (need <= 0 || a.Ironman || bidHall == null) { g.Cycles++; return null; }
            int qty = _s.Director.Market.ListedRestock(a, g.Item, need, out int price);
            if (qty <= 0) { g.Cycles++; return null; }
            var go = GoTo(a, bidHall, "buying " + Db.ItemName(g.Item));
            if (go != null) { trace.Add("go to Tradehall"); return go; }
            trace.Add($"bid {qty}x {Db.ItemName(g.Item)} @ {price}");
            g.Cycles++;
            _s.Director.Market.NudgedBuysPlaced++;
            return new ActionState { Kind = ActionKind.Exchange, Target = "buy", Item = g.Item, Count = qty, Price = price, Location = a.Location, Reason = trace[0], ActivityId = "trade@" + bidHall };
        }

        int ExchangeBuyPrice(Adventurer a, string item, int qty)
        {
            // what the goods are worth: the going rate, or most of their base value when a glut has sunk the market under it
            // (sellers who know better won't let them go for less, so bidding the sunken rate would only wait for ever)
            int guide = _s.Exchange.FairValue(item);
            // walk the ask book to find a price covering qty, capped by willingness to pay
            int acc = 0, price = 0;
            foreach (var o in _s.Exchange.OrdersFor(item, false).Where(o => o.Owner != a.Id).OrderBy(o => o.Price))
            {
                acc += o.Remaining; price = o.Price;
                if (acc >= qty) break;
            }
            // they need it: how far over the going rate they'll go to have it now. Impatient, free-spending and inexperienced
            // buyers pay up for the listed stock; patient ones hold out for the market price.
            float hurry = 1 - a.P.Patience;
            float willing = guide * (1.02f + 0.6f * hurry * (1 - 0.5f * a.Knowledge) + 0.12f * a.P.Spending);
            if (acc > 0 && price <= willing) return price;
            // nothing listed within reach: post a bid. A careless buyer sometimes bids far over the going rate
            // (the same mistake all day, so planning and buying agree), and sellers and merchants happily fill it.
            float slip = (Hash(a.Id, (item + _s.Day).GetHashCode()) % 1000) / 1000f;
            if (slip < (1 - a.Knowledge) * hurry * 0.3f) return Math.Max(1, (int)Math.Round(guide * (1.3f + slip * 2f)));
            // otherwise most buyers bid a little under the going rate and wait; the impatient bid at or over it
            return Math.Max(1, (int)Math.Round(guide * (0.88f + 0.22f * hurry)));
        }

        static float DropRate(MonsterDef m, string item)
        {
            if (m.Always.Any(l => l.Item == item)) return m.Always.First(l => l.Item == item).Min;
            float total = m.Drops.Sum(l => l.Weight) + m.NothingWeight;
            var e = m.Drops.FirstOrDefault(l => l.Item == item);
            if (e != null) return m.DropRolls * e.Weight / total * (e.Min + e.Max) / 2f;
            var r = m.Rare.FirstOrDefault(l => l.Item == item);
            if (r != null && m.RareChance > 0) return 1f / m.RareChance;
            return 0;
        }

        // ===================== earning =====================
        /// <summary>Raise the deed money (selling surplus first, then the best coins/hour work), fetch it from the bank, walk to the Lots and buy.</summary>
        ActionState PlanBuyHouse(Adventurer a, List<string> trace)
        {
            if (a.House != null) return null;
            trace.Add("buy a house deed");
            if (a.Coins < GameRules.HouseCost)
            {
                trace.Add($"saving: {a.Coins:N0}/{GameRules.HouseCost:N0} coins");
                return PlanEarn(a, new Goal { Kind = GoalKind.EarnCoins, Target = GameRules.HouseCost }, trace);
            }
            if (a.Inv.Count("coins") < GameRules.HouseCost) return BankTrip(a, $"coins:{GameRules.HouseCost}", null, "coins for a house deed", trace);
            var go = GoTo(a, GameRules.HouseLocation, "buying a house");
            if (go != null) return go;
            return new ActionState { Kind = ActionKind.BuyHouse, Location = GameRules.HouseLocation, Reason = "buying a house deed" };
        }

        /// <param name="urgent">the coins are for something needed now (not savings): sellers in that spot take less</param>
        ActionState PlanEarn(Adventurer a, Goal g, List<string> trace, bool urgent = false)
        {
            var sell = SellSurplus(a, trace, force: true, urgent: urgent);
            if (sell != null) return sell;
            // keep at the money-maker they picked (re-choosing every step had them walking between quarries all day as the
            // numbers wobbled); think again now and then, or when it just failed them (a crowded spot, nothing to fight)
            string kept = g.Method ?? (g.Item == null ? a.EarnMethod : null);   // a shortage they set out to fill picks its own
            bool justFailed = a.Failures.Count > 0 && a.Failures[a.Failures.Count - 1].Tick > _s.Tick - 3 * Simulation.TicksPerMinute;
            if (kept != null && !justFailed && !_s.Rng.Chance(0.05) && Db.ActivityById.TryGetValue(kept, out var keepAct))
            {
                var r0 = Execute(a, keepAct, 0, trace, out bool imp0);
                if (!imp0 && r0 != null) { trace.Add("money: " + keepAct.Name); return r0; }
            }
            // choose the best coins/hour activity we can do
            ActivityDef best = null; float bestRate = 0;
            foreach (var act in Db.Activities)
            {
                float rate = 0;
                if (act.Location != null && !GameRules.LocationAccessible(Db, a, act.Location)) continue;
                if (act.Kind == ActivityKind.Gather)
                {
                    if (AmbushDanger(a, act.Location, out float tol) > tol) continue;   // not worth dying for coins
                    var n = Db.Nodes[act.Target];
                    if (a.Skills.Level(n.Skill) < n.Level) continue;
                    var tool = GameRules.OwnedTool(Db, a, n.ToolType);
                    if (tool == null && !string.IsNullOrEmpty(n.ToolType)) continue;
                    float p = GameRules.GatherChance(n, a.Skills.Level(n.Skill), tool?.ToolTier ?? 1);
                    if (n.Products.Count == 0) continue;
                    // time per haul includes waiting for an emptied rock or stall to come back (shared over the spot's nodes)
                    float perHaul = n.AttemptTicks / Math.Max(0.01f, p) + n.EmptiesPerHaul * n.RespawnTicks / Math.Max(1, _s.NodeCount(act.Location, n.Id));
                    rate = (SaleValue(a, n.Products[0]) * (n.ProductQty.Count > 0 ? Math.Max(1, n.ProductQty[0]) : 1) - (n.Bait != null ? _s.Exchange.Guide(n.Bait) : 0)) / perHaul;
                    rate /= 1f + _s.Director.Demand.Contested(act.Id, a.World);   // others keep finding it all taken
                    if (Artisans.Is(a) && Artisans.IsGatherSkill(n.Skill)) rate *= 0.15f;   // they'd rather pick pockets, fight or trade than mine for money
                }
                else if (act.Kind == ActivityKind.Combat)
                {
                    var m = Db.Monsters[act.Target];
                    GameRules.EstimateFight(Db, a, m, out float ttk, out float dmg);
                    if (dmg > a.MaxHp * 0.6f || ttk > 200) continue;
                    float loot = m.Always.Sum(l => SaleValue(a, l.Item) * (l.Min + l.Max) / 2f);
                    float tot = m.Drops.Sum(x => x.Weight) + m.NothingWeight;
                    loot += m.Drops.Sum(l => SaleValue(a, l.Item) * (l.Min + l.Max) / 2f * l.Weight / tot) * m.DropRolls;
                    rate = loot / (ttk + 10);
                }
                else if (act.Kind == ActivityKind.Craft)
                {
                    rate = CraftProfitRate(a, Db.Recipes[act.Target]);
                    if (rate <= 0) continue;
                }
                else continue;
                if (g.Item != null && Produces(act, g.Item)) rate *= 1.6f;   // supplying a shortage they spotted
                rate *= 0.6f + 0.8f * Noise(a.Id, "money" + act.Id, a.Knowledge);
                rate *= 1f + _s.Director.Bonus(act.Id, a) * 0.5f;
                rate *= TripFactor(a, act.Location, 20);
                if (rate > bestRate) { bestRate = rate; best = act; }
            }
            if (best == null) { trace.Add("no money method"); return null; }
            trace.Add($"money: {best.Name} (~{bestRate * Simulation.TicksPerHour:N0}/h)");
            g.Method = best.Id; a.EarnMethod = best.Id;
            var r = Execute(a, best, 0, trace, out bool imp);
            return imp ? null : r;
        }

        bool Produces(ActivityDef act, string item)
        {
            switch (act.Kind)
            {
                case ActivityKind.Gather: return Db.Nodes.TryGetValue(act.Target, out var n) && n.Products.Contains(item);
                case ActivityKind.Combat: return Db.Monsters.TryGetValue(act.Target, out var m) && (m.Always.Any(l => l.Item == item) || m.Drops.Any(l => l.Item == item));
                case ActivityKind.Craft: return Db.Recipes.TryGetValue(act.Target, out var rc) && rc.Outputs.Any(o => o.Item == item);
                default: return false;
            }
        }

        /// <summary>
        /// Coins per tick from buying a recipe's inputs and selling what it makes, when the spread is worth it
        /// (glutted ore into bars, cheap bones into bonemeal...). Needs the inputs on sale (or owned) and money for a batch.
        /// </summary>
        float CraftProfitRate(Adventurer a, RecipeDef rc)
        {
            if (a.Ironman || KnownExchange(a) == null) return 0;
            if (rc.Outputs.Count == 0 || GameRules.IsFurniture(rc) || !GameRules.MeetsRecipe(a, rc)) return 0;
            if (rc.Station != "none" && GameRules.StationLocationFor(Db, a, rc, a.Location) == null) return 0;
            float fail = GameRules.CraftFailChance(rc, a.Skills.Level(rc.Skill));
            float outVal = rc.Outputs.Sum(o => SaleValue(a, o.Item) * (float)o.Qty) * (1 - fail);
            float guideCost = rc.Inputs.Sum(i => _s.Exchange.Guide(i.Item) * (float)i.Qty) + rc.CoinCost;
            if (outVal <= guideCost * 1.15f + 1) return 0;                                   // cheap check first
            const int batch = 14;
            float cost = rc.CoinCost;
            foreach (var i in rc.Inputs)
            {
                int need = i.Qty * batch, own = a.Inv.Count(i.Item) + a.Bank.Count(i.Item);
                if (own >= need) { cost += _s.Exchange.Guide(i.Item) * i.Qty; continue; }
                var ask = _s.Exchange.BestAsk(i.Item);
                if (ask == null || _s.Exchange.AskQtyAtOrBelow(i.Item, (int)Math.Ceiling(ask.Price * 1.2), a.Id) < need - own) return 0;
                cost += ask.Price * 1.1f * i.Qty;
            }
            if (outVal <= cost * 1.15f + 1 || cost * batch > a.Coins * 0.6f) return 0;
            // selling a whole batch must be plausible: someone bought these lately, or a shop takes them
            if (rc.Outputs.Any(o => StoreFloor(o.Item) * 1.15f < cost / rc.Outputs.Count && _s.Exchange.RecentVolume(o.Item) + _s.Exchange.Shortage(o.Item).qty < o.Qty * batch)) return 0;
            return (outVal - cost) / (rc.Ticks + 3f);
        }

        int StoreFloor(string item)
        {
            var gs = _s.Shops.GeneralStore();
            return gs == null || !_s.Shops.WillBuy(gs, item) ? 0 : Math.Max(0, (int)Math.Floor(Db.Item(item).Value * _s.Shops.PayRate(gs)));
        }

        int SaleValue(Adventurer a, string item)
        {
            if (item == "coins") return 1;
            int store = StoreFloor(item);
            if (a.Ironman || KnownExchange(a) == null) return store;
            int v = Math.Max(store, (int)(_s.Exchange.Guide(item) * 0.95f));
            // a shortage: buyers are waiting with bids nobody fills. Those who watch the market see the money in it
            if (a.Knowledge >= 0.3f)
            {
                var (bid, qty) = _s.Exchange.Shortage(item);
                if (qty >= 3 && bid > v) v = (int)(bid * 0.98f);
            }
            return v;
        }

        /// <summary>
        /// Time for a selling trip? Always when they're standing in a Tradehall town; otherwise half an hour to an hour after
        /// the last one (sooner with a crammed bank), so the surplus goes in one proper load instead of a trip every few minutes.
        /// </summary>
        bool SellTripDue(Adventurer a)
        {
            if (a.Location != null && a.Location == KnownExchange(a)) return true;
            long gap = (long)(Simulation.TicksPerMinute * (30 + 30 * a.P.Patience) * (a.Bank.UsedSlots > 40 ? 0.5f : 1f));
            return _s.Tick - a.LastSellTripTick >= gap;
        }

        /// <summary>Lists unneeded bank items for sale. Real supply only: everything listed is owned.</summary>
        public ActionState SellSurplus(Adventurer a, List<string> trace, bool force, bool urgent = false)
        {
            var keep = KeepList(a);
            var surplus = a.Bank.Slots.Concat(a.Inv.Slots)
                .Where(s => s.Id != "coins" && (Db.Item(s.Id)?.Tradeable ?? false))
                .GroupBy(s => s.Id).Select(gr => (id: gr.Key, qty: gr.Sum(x => x.Qty)))
                // kept equipment/tools: hold on to one, the rest are spares
                .Select(s => (id: s.id, qty: !keep.Contains(s.id) ? s.qty : (Db.Item(s.id).Slot != EquipSlot.None || Db.Item(s.id).ToolType != null ? s.qty - 1 : 0)))
                .Where(s => s.qty > 0).ToList();
            // fighters keep a stock of food (up to 20 of each kind) for the next trip out
            if (Fights(a))
                for (int i = 0; i < surplus.Count; i++)
                    if (Db.Item(surplus[i].id).Heal > 0) surplus[i] = (surplus[i].id, Math.Max(0, surplus[i].qty - 20));
            // keep a working stock of materials for skills we enjoy; sell the excess
            for (int i = 0; i < surplus.Count; i++)
            {
                var s = surplus[i];
                if (a.Current?.Kind == GoalKind.EarnCoins && a.Current.Item == s.id) continue;   // made to fill a shortage: sell it all
                if (Db.RecipesUsing.TryGetValue(s.id, out var uses) && uses.Any(r => Like(a, r.Skill) > 0.5f && GameRules.MeetsRecipe(a, r)))
                    surplus[i] = (s.id, Math.Max(0, s.qty - (Db.Item(s.id).Stackable ? 600 : 56)));
                // and a batch's worth for anything they can make from it (they'll work their own haul before buying)
                else if (uses != null && uses.Any(r => r.Xp > 0 && GameRules.MeetsRecipe(a, r) && Db.Skills.TryGetValue(r.Skill, out var rs) && rs.Category == SkillCategory.Production)
                         && Noise(a.Id, "works:" + s.id, 0) < 0.7f)
                    surplus[i] = (s.id, Math.Max(0, s.qty - (Db.Item(s.id).Stackable ? 300 : 120)));
            }
            surplus = surplus.Where(s => s.qty > 0 && SaleValue(a, s.id) > 0).ToList();
            long value = surplus.Sum(s => (long)SaleValue(a, s.id) * s.qty);
            if (surplus.Count == 0 || (!force && value < 120)) return null;
            var sellHall = KnownExchange(a);
            bool canExchange = !a.Ironman && sellHall != null && a.Knowledge > 0.08f;
            // items nobody trades go to the general store (that's where new coins enter the economy);
            // anything with a market goes to the Tradehall at whatever the market pays: no price floor, supply sets the price
            var forExchange = canExchange ? surplus.Where(s => _s.Exchange.HasAnyOrders(s.id) || _s.Exchange.Market(s.id).TotalVolume > 0 || Db.Item(s.id).Value >= 12
                                                                || Db.RecipesUsing.ContainsKey(s.id) || Db.Item(s.id).Slot != EquipSlot.None || _s.Rng.Chance(0.3 + a.Knowledge * 0.4)).ToList()
                                          : new List<(string id, int qty)>();
            // fill free offer slots (new stock of something already listed joins that listing). A listing that hasn't sold
            // in 6 hours can make way, like a player clearing a dead offer; anything fresher stays put (no churning the book)
            int slots = Economy.Exchange.MaxOrdersPerAgent - _s.Exchange.OrdersOf(a.Id).Count(o => o.Buy || _s.Tick - o.Tick < Simulation.TicksPerHour * 6);
            var listed = new HashSet<string>(_s.Exchange.OrdersOf(a.Id).Where(o => !o.Buy).Select(o => o.Item));
            var toList = new List<(string id, int qty)>();
            foreach (var s in forExchange.OrderByDescending(s => (long)_s.Exchange.Guide(s.id) * s.qty))
            {
                if (!listed.Contains(s.id)) { if (slots <= 0) continue; slots--; }
                toList.Add(s);
            }
            bool impatient = a.P.Patience < 0.3f || a.Knowledge < 0.2f;
            if (toList.Count > 0 && !(impatient && _s.Rng.Chance(0.2)))
            {
                var go = GoTo(a, sellHall, force ? "selling loot to raise coins" : "selling loot");
                if (go != null) { trace.Add("take surplus to Tradehall"); return go; }
                var list = toList.Select(s => $"{s.id}:{s.qty}:{_s.Exchange.AiAskPrice(a, s.id, urgent: urgent)}").ToList();
                trace.Add($"list {list.Count} items for sale");
                return new ActionState { Kind = ActionKind.Exchange, Target = "sell", Item = string.Join(";", list), Location = a.Location, Reason = "selling surplus", ActivityId = "trade@" + sellHall };
            }
            // with an alchemy spell and the runes for it, what the general store would take for pennies turns into coins right here
            var alch = Db.UtilityList.LastOrDefault(s => s.Kind == "alchemy" && s.Level <= a.Skills.Level(SkillIds.Magic) && GameRules.HasRunesFor(Db, a, s, 1));
            if (alch != null)
            {
                int runeCost = GameRules.RuneCostPerCast(Db, a, alch, id => _s.Exchange.Guide(id));
                var pick = surplus.Where(s => a.Inv.Has(s.id)).Select(s => (s.id, coins: GameRules.AlchemyCoins(Db, alch, s.id)))
                                  .Where(x => x.coins > runeCost * 1.3f + 5).OrderByDescending(x => x.coins).FirstOrDefault();
                if (pick.id != null)
                {
                    int n = Math.Min(Math.Min(a.Inv.Count(pick.id), surplus.First(s => s.id == pick.id).qty), GameRules.CastsAffordable(Db, a, alch));
                    trace.Add($"cast {alch.Name} on {Db.ItemName(pick.id)}");
                    return new ActionState { Kind = ActionKind.Cast, Target = alch.Id, Item = pick.id, Count = n, Location = a.Location, Reason = "turning loot into coins", ActivityId = "cast:" + alch.Id };
                }
            }
            var store = _s.Shops.GeneralStore();
            if (store == null) return null;
            var sellable = surplus.Where(s => _s.Shops.WillPay(store, s.id)).ToList();
            // nobody crosses the map to sell a few coins' worth of odds and ends: the walk has to pay (about 100 coins a minute
            // of walking, unless they're nearly there or have to raise the coins now)
            if (!force && a.Location != store.Location && sellable.Count > 0)
            {
                long storeValue = sellable.Sum(s => (long)_s.Shops.BuyPrice(store, s.id) * s.qty);
                float walkMin = Db.Distance(a.Location ?? Db.SpawnLocation, store.Location) / (Simulation.TravelMetersPerTick * Simulation.TicksPerMinute);
                if (walkMin > 0.5f && storeValue < 100 * walkMin) return null;
            }
            var first = sellable.FirstOrDefault(s => a.Inv.Has(s.id));          // sell what we're carrying first
            if (first.id == null) first = sellable.FirstOrDefault();
            if (first.id == null) return null;
            if (a.Inv.Count(first.id) == 0)
            {
                // one trip to the bank for a pack-load of everything the store takes, not a trip per kind of junk
                var take = new List<string>(); int room = Math.Max(1, a.Inv.FreeSlots - 1);
                foreach (var s in sellable)
                {
                    bool stack = Db.Item(s.id).Stackable;
                    int n = stack ? s.qty : Math.Min(s.qty, room);
                    if (n <= 0 || room <= 0) break;
                    take.Add($"{s.id}:{n}");
                    room -= stack ? 1 : n;
                }
                return BankTrip(a, string.Join(";", take), new[] { "coins" }, "sell at general store", trace);
            }
            var go2 = GoTo(a, store.Location, force ? "selling at the general store to raise coins" : "selling at the general store");
            if (go2 != null) return go2;
            trace.Add("sell to " + store.Name);
            return new ActionState { Kind = ActionKind.ShopSell, Target = store.Id, Item = first.id, Count = a.Inv.Count(first.id), Location = store.Location, Reason = "raising coins" };
        }

        // ===================== quests =====================
        ActionState PlanQuest(Adventurer a, string qid, List<string> trace, int depth)
        {
            var q = Db.Quests[qid];
            if (_s.Quests.Status(a, qid) == QuestStatus.Completed) return null;
            trace.Add(q.Name);
            if (depth > 8) return null;
            var status = _s.Quests.Status(a, qid);
            if (status == QuestStatus.NotStarted && !_s.Quests.MeetsRequirements(a, q, out var why))
            {
                trace.Add(why);
                foreach (var rq in q.RequiredQuests) if (!a.QuestDone(rq)) return PlanQuest(a, rq, trace, depth + 1);
                foreach (var r in q.Requirements)
                    if (a.Skills.Level(r.Skill) < r.Level)
                    {
                        var tmp = new Goal { Kind = GoalKind.ReachLevel, Skill = r.Skill, Target = r.Level };
                        var m = a.Current?.Kind == GoalKind.CompleteQuest && a.Current.Quest == qid ? a.Current : tmp;
                        return PlanTrain(a, r.Skill, m, trace);
                    }
                if (a.CombatLevel < q.RequiredCombat) return PlanTrain(a, PickCombatSkill(a), a.Current ?? new Goal(), trace);
                return null;
            }
            string loc = _s.Quests.StepLocation(a, qid);
            if (status == QuestStatus.NotStarted)
            {
                var go = GoTo(a, loc, "to start " + q.Name);
                if (go != null) return go;
                return new ActionState { Kind = ActionKind.QuestTalk, Target = qid, Location = loc, Reason = "start quest", ActivityId = "quest:" + qid };
            }
            _s.Quests.RecoverLostItems(a, qid);
            var st = _s.Quests.CurrentStep(a, qid);
            if (st == null) return new ActionState { Kind = ActionKind.QuestTalk, Target = qid, Location = a.Location, Reason = "finish quest", ActivityId = "quest:" + qid };
            trace.Add(st.Journal);
            switch (st.Kind)
            {
                case QuestStepKind.Talk:
                case QuestStepKind.Visit:
                    {
                        if (st.Wear != null && !GameRules.Wearing(a, st.Wear))
                        {
                            var e = EnsureCarried(a, st.Wear, 1, 1, trace, out bool imp);
                            if (imp) return null;
                            if (e != null) return e;
                            return new ActionState { Kind = ActionKind.Equip, Item = st.Wear, Location = a.Location, Reason = "putting on the " + Db.ItemName(st.Wear).ToLower(), ActivityId = "quest:" + qid };
                        }
                        var go = GoTo(a, loc, st.Journal);
                        if (go != null) { go.ActivityId = "quest:" + qid; return go; }
                        return new ActionState { Kind = ActionKind.QuestTalk, Target = qid, Location = loc, Reason = st.Journal, ActivityId = "quest:" + qid };
                    }
                case QuestStepKind.Deliver:
                    {
                        var e = EnsureCarried(a, st.Item, st.Qty, 1, trace, out bool imp);
                        if (imp) return null;
                        if (e != null) return e;
                        var go = GoTo(a, loc, st.Journal);
                        if (go != null) return go;
                        return new ActionState { Kind = ActionKind.QuestTalk, Target = qid, Location = loc, Reason = st.Journal, ActivityId = "quest:" + qid };
                    }
                case QuestStepKind.Kill:
                    {
                        if (loc == null) return null;
                        var p = a.Quests[qid];
                        var c = PlanCombat(a, st.Monster, loc, Math.Max(1, st.Qty - p.Count), trace);
                        if (c != null && c.Kind == ActionKind.Fight) c.ActivityId = "quest:" + qid;
                        return c;
                    }
            }
            return null;
        }
    }
}
