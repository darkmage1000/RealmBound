using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    public enum QuestStatus { NotStarted, InProgress, Completed }

    /// <summary>Data-driven quests. The human (via dialogue) and AI (via the planner) call the same Interact().</summary>
    public class QuestSystem
    {
        readonly Simulation _s;
        public QuestSystem(Simulation s) { _s = s; }

        public QuestStatus Status(Adventurer a, string q)
        {
            if (!a.Quests.TryGetValue(q, out var p)) return QuestStatus.NotStarted;
            if (p.Completed && CooldownLeft(a, q) == 0 && _s.Db.Quests.TryGetValue(q, out var d) && d.Repeatable) return QuestStatus.NotStarted;  // a contract on offer again
            return p.Completed ? QuestStatus.Completed : QuestStatus.InProgress;
        }

        /// <summary>Ticks until a finished repeatable contract is offered again (0 = available, or not repeatable).</summary>
        public long CooldownLeft(Adventurer a, string q)
        {
            if (!a.Quests.TryGetValue(q, out var p) || !p.Completed || !_s.Db.Quests.TryGetValue(q, out var d) || !d.Repeatable) return 0;
            return System.Math.Max(0, p.CompletedTick + (long)d.CooldownHours * Simulation.TicksPerHour - _s.Tick);
        }

        /// <summary>Times this adventurer has finished the quest (contracts can be finished many times).</summary>
        public int TimesDone(Adventurer a, string q) => a.Quests.TryGetValue(q, out var p) ? System.Math.Max(p.Times, p.Completed ? 1 : 0) : 0;

        public QuestStep CurrentStep(Adventurer a, string q)
        {
            if (!a.Quests.TryGetValue(q, out var p) || p.Completed) return null;
            var def = _s.Db.Quests[q];
            return p.Step < def.Steps.Count ? def.Steps[p.Step] : null;
        }

        public bool MeetsRequirements(Adventurer a, QuestDef q, out string why)
        {
            foreach (var r in q.Requirements)
                if (a.Skills.Level(r.Skill) < r.Level) { why = $"Requires level {r.Level} {_s.Db.Skills[r.Skill].Name}."; return false; }
            foreach (var rq in q.RequiredQuests)
                if (!a.QuestDone(rq)) { why = $"Requires completion of {_s.Db.Quests[rq].Name}."; return false; }
            if (a.CombatLevel < q.RequiredCombat) { why = $"Requires combat level {q.RequiredCombat}."; return false; }
            why = null; return true;
        }

        /// <summary>The location the adventurer has to be at for the current step.</summary>
        public string StepLocation(Adventurer a, string q)
        {
            var def = _s.Db.Quests[q];
            if (Status(a, q) == QuestStatus.NotStarted) return def.StartLocation;
            var st = CurrentStep(a, q);
            if (st == null) return null;
            if (st.Location != null) return st.Location;
            if (st.Npc != null && _s.Db.NpcLocation.TryGetValue(st.Npc, out var l)) return l;
            if (st.Monster != null && _s.Db.MonsterLocations.TryGetValue(st.Monster, out var ml))
                return _s.Db.NearestOf(a.Location ?? _s.Db.SpawnLocation, ml.Where(x => GameRules.LocationAccessible(_s.Db, a, x.Id)).Select(x => x.Id));
            return null;
        }

        /// <summary>
        /// Plain directions for the step they're on: what exactly to do, which monster (and how tough), how likely a quest
        /// drop is, and where the place is from the nearest town. Shown under the journal entry.
        /// </summary>
        public string StepHint(Adventurer a, string q)
        {
            var db = _s.Db;
            if (Status(a, q) == QuestStatus.NotStarted || !a.Quests.ContainsKey(q)) return null;
            var st = CurrentStep(a, q);
            if (st == null) return null;
            var loc = StepLocation(a, q);
            string npc = st.Npc != null && db.Npcs.TryGetValue(st.Npc, out var nd) ? nd.Name : null;
            var lines = new List<string>();
            switch (st.Kind)
            {
                case QuestStepKind.Visit:
                    lines.Add($"Walk into {db.LocName(loc)}: this step completes as soon as you arrive" + (st.Wear != null ? $" (wearing your {db.ItemName(st.Wear)})." : "."));
                    break;
                case QuestStepKind.Talk:
                    lines.Add(npc != null ? $"Talk to {npc} at {db.LocName(loc)}." : $"Go to {db.LocName(loc)}.");
                    break;
                case QuestStepKind.Kill:
                    if (db.Monsters.TryGetValue(st.Monster, out var md))
                    {
                        int lvl = ContentDb.CombatLevelOf(md);
                        string tough = lvl > a.CombatLevel + 10 ? " (much stronger than you: bring food)" : lvl > a.CombatLevel ? " (a bit stronger than you)" : "";
                        lines.Add($"Fight {md.Name}s, combat level {lvl}{tough}.");
                        if (!string.IsNullOrEmpty(st.Item))
                        {
                            int have = a.Inv.Count(st.Item) + a.Bank.Count(st.Item);
                            lines.Add($"Only {md.Name}s can drop the {db.ItemName(st.Item)}: about 1 kill in {System.Math.Max(1, (int)System.Math.Round(1 / System.Math.Max(0.01f, st.DropChance)))} drops one. You need {st.Qty}, you have {have}.");
                        }
                        else if (a.Quests.TryGetValue(q, out var p)) lines.Add($"Killed {p.Count} of {st.Qty}.");
                        if (db.MonsterLocations.TryGetValue(st.Monster, out var ml) && ml.Count > 1)
                            lines.Add("Also found at: " + string.Join(", ", ml.Where(l => l.Id != loc).Select(l => l.Name).Take(3)) + ".");
                    }
                    break;
                case QuestStepKind.Deliver:
                {
                    int have = a.Inv.Count(st.Item);
                    lines.Add($"Bring {st.Qty} {db.ItemName(st.Item)} to {npc ?? db.LocName(loc)}{(npc != null ? " at " + db.LocName(loc) : "")}. You're carrying {have}" + (a.Bank.Count(st.Item) > 0 ? $" ({a.Bank.Count(st.Item)} more in the bank)." : "."));
                    if (have + a.Bank.Count(st.Item) < st.Qty)
                    {
                        var shop = _s.Shops.CheapestSelling(st.Item, out int price);
                        if (shop != null) lines.Add($"{shop.Name} at {db.LocName(shop.Location)} sells it ({price} coins).");
                        else if (db.MonstersDropping.TryGetValue(st.Item, out var ms) && ms.Count > 0) lines.Add($"{ms[0].Name}s drop it.");
                        else if (db.RecipesProducing.TryGetValue(st.Item, out var rs) && rs.Count > 0) lines.Add($"Made with {db.Skills[rs[0].Skill].Name} (level {rs[0].Level}), or bought from other adventurers at a Tradehall.");
                        else if (db.NodesProducing.TryGetValue(st.Item, out var ns) && ns.Count > 0) lines.Add($"Gathered with {db.Skills[ns[0].Skill].Name} (level {ns[0].Level}).");
                    }
                    break;
                }
            }
            if (loc != null) lines.Add(WhereIs(a, loc));
            return string.Join("\n", lines);
        }

        /// <summary>"Silverpine Wood is north-west of Hammerdeep. From Brackenford, head toward Thornback Pass first."</summary>
        public string WhereIs(Adventurer a, string loc)
        {
            var db = _s.Db;
            var l = db.Locations[loc];
            if (a.Location == loc) return $"You're at {l.Name} now.";
            var towns = db.LocationList.Where(t => t.Town == t.Id && t.Id != loc && t.Town != l.Town).ToList();
            string where = l.Name;
            if (l.Town != null && db.Locations.TryGetValue(l.Town, out var own)) where += $" is in {own.Name}";
            else if (towns.Count > 0)
            {
                var t = towns.OrderBy(x => (x.X - l.X) * (x.X - l.X) + (x.Z - l.Z) * (x.Z - l.Z)).First();
                float dx = l.X - t.X, dz = l.Z - t.Z, d = (float)System.Math.Sqrt(dx * dx + dz * dz);
                string[] dirs = { "east", "north-east", "north", "north-west", "west", "south-west", "south", "south-east" };
                int oct = (int)System.Math.Round(System.Math.Atan2(dz, dx) / (System.Math.PI / 4));
                where += d < 25 ? $" is right by {t.Name}" : $" is {dirs[(oct + 8) % 8]} of {t.Name}";
            }
            if (l.Underground) where += ", down the stairs";
            var from = a.Location ?? db.SpawnLocation;
            var route = db.Route(from, loc);
            string go = route.Count > 2 ? $" From {db.LocName(from)}, head toward {db.LocName(route[1])} first." : "";
            return where + "." + go + " (Open the map and search its name to see it.)";
        }

        /// <summary>
        /// Quest items that drop on an earlier kill step can be lost (death, dropped, destroyed). Rather than leave the quest
        /// stuck, step back to that kill step so they can be got again. Returns true if the quest stepped back.
        /// </summary>
        public bool RecoverLostItems(Adventurer a, string q)
        {
            if (!a.Quests.TryGetValue(q, out var p) || p.Completed) return false;
            var def = _s.Db.Quests[q];
            if (p.Step >= def.Steps.Count || def.Steps[p.Step].Kind != QuestStepKind.Deliver) return false;
            var st = def.Steps[p.Step];
            if (a.Inv.Count(st.Item) + a.Bank.Count(st.Item) >= st.Qty) return false;
            for (int i = p.Step - 1; i >= 0; i--)
                if (def.Steps[i].Kind == QuestStepKind.Kill && def.Steps[i].Item == st.Item)
                {
                    p.Step = i; p.Count = 0;
                    a.Log(_s.Tick, $"Lost the {_s.Db.ItemName(st.Item).ToLower()} for {def.Name} and went back for more");
                    return true;
                }
            return false;
        }

        public bool Interact(Adventurer a, string q, out string msg)
        {
            var def = _s.Db.Quests[q];
            msg = null;
            if (Status(a, q) == QuestStatus.Completed)
            {
                msg = def.Repeatable ? $"Nothing new yet. Come back in {Simulation.Duration(CooldownLeft(a, q))}." : "You have already completed this quest.";
                return false;
            }
            if (Status(a, q) == QuestStatus.NotStarted)
            {
                if (a.Location != def.StartLocation) { msg = "You need to speak to the quest giver."; return false; }
                if (!MeetsRequirements(a, def, out msg)) return false;
                int times = TimesDone(a, q);
                a.Quests[q] = new QuestProgress { StartedTick = _s.Tick, Times = times };
                a.Log(_s.Tick, $"{(times > 0 ? "Took up" : "Started")} {(def.Repeatable ? "contract" : "quest")} {def.Name}");
                _s.Publish(new SimEvent { Type = SimEventType.QuestStarted, Actor = a.Id, Quest = q, World = a.World });
                // the first step is usually "talk to the quest giver", which we are doing right now
                var first = def.Steps.Count > 0 ? def.Steps[0] : null;
                if (first != null && first.Kind == QuestStepKind.Talk && StepLocation(a, q) == a.Location) Advance(a, def);
                return true;
            }
            var st = CurrentStep(a, q);
            if (st == null) { Complete(a, def); return true; }
            string loc = StepLocation(a, q);
            switch (st.Kind)
            {
                case QuestStepKind.Talk:
                case QuestStepKind.Visit:
                    if (a.Location != loc) { msg = $"Go to {_s.Db.LocName(loc)}."; return false; }
                    if (st.Wear != null && !GameRules.Wearing(a, st.Wear)) { msg = $"You need to be wearing your {_s.Db.ItemName(st.Wear)} for this."; return false; }
                    Advance(a, def); return true;
                case QuestStepKind.Deliver:
                    if (a.Location != loc) { msg = $"Bring the items to {_s.Db.LocName(loc)}."; return false; }
                    if (!a.Inv.Has(st.Item, st.Qty))
                    {
                        msg = RecoverLostItems(a, q) ? $"You've lost the {_s.Db.ItemName(st.Item).ToLower()}. {CurrentStep(a, q).Journal}" : $"You still need {st.Qty}x {_s.Db.ItemName(st.Item)}.";
                        return false;
                    }
                    a.Inv.Remove(st.Item, st.Qty);
                    _s.State.EconomyToday.ItemsConsumed += st.Qty; _s.Ledger.Used(st.Item, st.Qty);
                    Advance(a, def); return true;
                case QuestStepKind.Kill:
                    msg = st.Journal; return false;
            }
            return false;
        }

        public void OnKill(Adventurer a, string monster, List<ItemQty> drops)
        {
            foreach (var kv in a.Quests)
            {
                if (kv.Value.Completed) continue;
                var def = _s.Db.Quests[kv.Key];
                if (kv.Value.Step >= def.Steps.Count) continue;
                var st = def.Steps[kv.Value.Step];
                if (st.Kind != QuestStepKind.Kill || st.Monster != monster) continue;
                if (!string.IsNullOrEmpty(st.Item))
                {
                    int have = a.Inv.Count(st.Item) + a.Bank.Count(st.Item);   // ones put in the bank still count
                    if (have < st.Qty && _s.Rng.Chance(st.DropChance)) drops.Insert(0, new ItemQty(st.Item, 1));   // first into the pack, before the rest of the loot
                    if (have + (drops.Any(d => d.Item == st.Item) ? 1 : 0) >= st.Qty) kv.Value.Count = st.Qty;
                }
                else kv.Value.Count++;
                if (kv.Value.Count >= st.Qty) { kv.Value.Count = 0; kv.Value.Step++; }
                // no break: one kill counts for every quest and contract that wants it
            }
        }

        void Advance(Adventurer a, QuestDef def)
        {
            var p = a.Quests[def.Id];
            if (p.Step < def.Steps.Count)
                foreach (var g in def.Steps[p.Step].Gives)
                {
                    _s.Give(a, g.Item, g.Qty);
                    a.Log(_s.Tick, $"Was given {(g.Qty > 1 ? g.Qty + "x " : "")}{_s.Db.ItemName(g.Item)}");
                }
            p.Step++; p.Count = 0;
            if (p.Step >= def.Steps.Count) Complete(a, def);
        }

        void Complete(Adventurer a, QuestDef def)
        {
            var p = a.Quests[def.Id];
            if (p.Completed) return;
            p.Completed = true; p.CompletedTick = _s.Tick; p.Times = System.Math.Max(p.Times, 0) + 1;
            foreach (var x in def.Reward.Xp) _s.AddXp(a, x.Skill, x.Amount);
            foreach (var it in def.Reward.Items) _s.Give(a, it.Item, it.Qty);
            if (def.Reward.Coins > 0) { _s.ReceiveCoins(a, def.Reward.Coins, false); _s.CoinsCreated(def.Reward.Coins, "quest rewards"); }
            if (p.Times == 1) a.Milestone(_s.Tick, $"Completed {def.Name}");
            a.Log(_s.Tick, $"Completed {(def.Repeatable ? "contract" : "quest")} {def.Name}");
            _s.Publish(new SimEvent { Type = SimEventType.QuestCompleted, Actor = a.Id, Quest = def.Id, World = a.World });
        }

        /// <summary>One point per story quest finished; repeatable contracts give none.</summary>
        public int QuestPoints(Adventurer a) => a.Quests.Count(kv => (kv.Value.Completed || kv.Value.Times > 0) && _s.Db.Quests.TryGetValue(kv.Key, out var d) && !d.Repeatable);
        /// <summary>Quest points there are to earn.</summary>
        public int TotalQuestPoints => _s.Db.QuestList.Count(q => !q.Repeatable);
    }
}
