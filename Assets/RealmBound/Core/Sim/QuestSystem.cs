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
            return p.Completed ? QuestStatus.Completed : QuestStatus.InProgress;
        }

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

        public bool Interact(Adventurer a, string q, out string msg)
        {
            var def = _s.Db.Quests[q];
            msg = null;
            if (Status(a, q) == QuestStatus.Completed) { msg = "You have already completed this quest."; return false; }
            if (Status(a, q) == QuestStatus.NotStarted)
            {
                if (a.Location != def.StartLocation) { msg = "You need to speak to the quest giver."; return false; }
                if (!MeetsRequirements(a, def, out msg)) return false;
                a.Quests[q] = new QuestProgress { StartedTick = _s.Tick };
                a.Log(_s.Tick, $"Started quest {def.Name}");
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
                    Advance(a, def); return true;
                case QuestStepKind.Deliver:
                    if (a.Location != loc) { msg = $"Bring the items to {_s.Db.LocName(loc)}."; return false; }
                    if (!a.Inv.Has(st.Item, st.Qty)) { msg = $"You still need {st.Qty}x {_s.Db.ItemName(st.Item)}."; return false; }
                    a.Inv.Remove(st.Item, st.Qty);
                    _s.State.EconomyToday.ItemsConsumed += st.Qty;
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
                    if (a.Inv.Count(st.Item) < st.Qty && _s.Rng.Chance(st.DropChance)) drops.Add(new ItemQty(st.Item, 1));
                    if (a.Inv.Count(st.Item) + (drops.Any(d => d.Item == st.Item) ? 1 : 0) >= st.Qty) kv.Value.Count = st.Qty;
                }
                else kv.Value.Count++;
                if (kv.Value.Count >= st.Qty) { kv.Value.Count = 0; kv.Value.Step++; if (kv.Value.Step >= def.Steps.Count) { } }
                break;
            }
        }

        void Advance(Adventurer a, QuestDef def)
        {
            var p = a.Quests[def.Id];
            p.Step++; p.Count = 0;
            if (p.Step >= def.Steps.Count) Complete(a, def);
        }

        void Complete(Adventurer a, QuestDef def)
        {
            var p = a.Quests[def.Id];
            if (p.Completed) return;
            p.Completed = true; p.CompletedTick = _s.Tick;
            foreach (var x in def.Reward.Xp) _s.AddXp(a, x.Skill, x.Amount);
            foreach (var it in def.Reward.Items) _s.Give(a, it.Item, it.Qty);
            if (def.Reward.Coins > 0) { _s.ReceiveCoins(a, def.Reward.Coins, false); _s.CoinsCreated(def.Reward.Coins, "quest rewards"); }
            a.Milestone(_s.Tick, $"Completed {def.Name}");
            a.Log(_s.Tick, $"Completed quest {def.Name}");
            _s.Publish(new SimEvent { Type = SimEventType.QuestCompleted, Actor = a.Id, Quest = def.Id, World = a.World });
        }

        public int QuestPoints(Adventurer a) => a.Quests.Values.Count(q => q.Completed);
    }
}
