using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Social
{
    /// <summary>Friendships and rivalries that grow out of shared time, help, trades and competition.</summary>
    public class RelationshipSystem
    {
        readonly Simulation _s;
        public RelationshipSystem(Simulation s) { _s = s; }

        public void Interact(Adventurer a, Adventurer b, float delta, string shared)
        {
            if (a == null || b == null || a.Id == b.Id) return;
            Bump(a, b, delta * (0.6f + a.P.Sociability * 0.8f), shared);
            Bump(b, a, delta * (0.6f + b.P.Sociability * 0.8f), shared);
        }

        void Bump(Adventurer a, Adventurer b, float d, string shared)
        {
            var r = a.Rel(b.Id);
            r.Affinity = Math.Max(-1f, Math.Min(1f, r.Affinity + d));
            r.Interactions++;
            r.LastTick = _s.Tick;
            if (!string.IsNullOrEmpty(shared)) r.LastShared = shared;
            if (!r.Friend && r.Affinity > 0.45f && r.Interactions >= 4)
            {
                r.Friend = true;
                a.Milestone(_s.Tick, "Became friends with " + b.Name);
                a.Log(_s.Tick, "Added " + b.Name + " as a friend");
                if (!a.IsHuman && b.IsHuman) _s.Chat.Post(a, ChatChannel.Private, "added you, see you around!", 30, b.Id);
            }
            if (a.Relations.Count > 60) Prune(a);
        }

        void Prune(Adventurer a)
        {
            var weakest = a.Relations.Values.Where(r => !r.Friend && !r.Rival).OrderBy(r => Math.Abs(r.Affinity)).Take(10).Select(r => r.Other).ToList();
            foreach (var w in weakest) a.Relations.Remove(w);
        }

        public void OnEvent(SimEvent e)
        {
            if (e.Type != SimEventType.LevelUp || e.Level < 20 || e.Level % 5 != 0) return;
            if (!_s.ById.TryGetValue(e.Actor, out var a) || a.P.Competitiveness < 0.55f) return;
            // a competitive player notices someone at the same level in the same skill → rivalry
            foreach (var o in _s.State.Adventurers)
            {
                if (o.Id == a.Id || !o.Online || o.World != a.World || o.P.Competitiveness < 0.5f) continue;
                if (Math.Abs(o.Skills.Level(e.Skill) - e.Level) > 1) continue;
                var r = a.Rel(o.Id); var r2 = o.Rel(a.Id);
                r.Interactions++; r2.Interactions++;
                if (!r.Rival && r.Interactions >= 3 && !r.Friend)
                {
                    r.Rival = r2.Rival = true;
                    r.RivalSkill = r2.RivalSkill = e.Skill;
                    a.Milestone(_s.Tick, $"Started a rivalry with {o.Name} over {_s.Db.Skills[e.Skill].Name}");
                    o.Milestone(_s.Tick, $"Started a rivalry with {a.Name} over {_s.Db.Skills[e.Skill].Name}");
                    if (a.Ambition.Kind != AmbitionKind.Rival && _s.Rng.Chance(0.3)) { a.Ambition = new Ambition { Kind = AmbitionKind.Rival, RivalId = o.Id, Text = "Overtake " + o.Name }; }
                }
                break;
            }
        }

        /// <summary>Called every 100 ticks: people working side by side get to know each other.</summary>
        public void Decay()
        {
            if (_s.Tick % 300 != 0) return;
            var groups = _s.State.Adventurers.Where(x => x.Online && x.Action.ActivityId != null).GroupBy(x => x.World + "|" + x.Action.ActivityId);
            foreach (var g in groups)
            {
                var list = g.ToList();
                if (list.Count < 2) continue;
                for (int k = 0; k < Math.Min(3, list.Count / 2 + 1); k++)
                {
                    var a = list[_s.Rng.Range(0, list.Count)];
                    // people gravitate to those they already know
                    var b = list.Where(x => x.Id != a.Id).OrderByDescending(x => a.Rel(x.Id).Affinity + _s.Rng.Value() * 0.3f).FirstOrDefault();
                    if (b == null) continue;
                    string what = _s.Db.ActivityById.TryGetValue(a.Action.ActivityId, out var act) ? act.Name.ToLower() : "hung out";
                    Interact(a, b, 0.05f, what);
                }
            }
        }

        public IEnumerable<Adventurer> Friends(Adventurer a) => a.Relations.Values.Where(r => r.Friend).Select(r => _s.ById.TryGetValue(r.Other, out var x) ? x : null).Where(x => x != null);

        public void AddFriend(Adventurer human, Adventurer other)
        {
            var r = human.Rel(other.Id); r.Friend = true;
            var back = other.Rel(human.Id);
            back.Affinity = Math.Max(back.Affinity, 0.25f + other.P.Sociability * 0.3f);
            back.Interactions++;
            if (back.Affinity > 0.4f) back.Friend = true;
        }
    }

    /// <summary>World news: only real, notable simulation events. Feeds the launcher and in-game news.</summary>
    public class NewsSystem
    {
        readonly Simulation _s;
        public NewsSystem(Simulation s) { _s = s; }
        readonly HashSet<string> _firsts = new HashSet<string>();

        public void Add(string cat, string text, int who, int importance)
        {
            _s.State.News.Add(new NewsItem { Tick = _s.Tick, Category = cat, Text = text, Adventurer = who, Importance = importance });
            if (_s.State.News.Count > 250) _s.State.News.RemoveRange(0, 50);
        }

        string N(int id) => _s.ById.TryGetValue(id, out var a) ? a.Name : "Someone";

        public void OnEvent(SimEvent e)
        {
            var db = _s.Db;
            switch (e.Type)
            {
                case SimEventType.LevelUp:
                    if (e.Level == 99) Add("skill", $"{N(e.Actor)} achieved level 99 {db.Skills[e.Skill].Name}!", e.Actor, 3);
                    else if (e.Level >= 30 && e.Level % 10 == 0)
                    {
                        var key = e.Skill + e.Level;
                        if (!_s.State.FirstCompletions.ContainsKey(key))
                        {
                            _s.State.FirstCompletions[key] = e.Actor;
                            Add("skill", $"{N(e.Actor)} is the first adventurer to reach {e.Level} {db.Skills[e.Skill].Name}.", e.Actor, 2);
                        }
                    }
                    break;
                case SimEventType.RareDrop:
                    Add("loot", $"{N(e.Actor)} received {db.ItemName(e.Item)} from a {db.Monsters[e.Monster].Name} after {e.Value} kills.", e.Actor, 2);
                    break;
                case SimEventType.QuestCompleted:
                    var qk = "quest:" + e.Quest;
                    if (!_s.State.FirstCompletions.ContainsKey(qk)) { _s.State.FirstCompletions[qk] = e.Actor; Add("quest", $"{N(e.Actor)} was the first to complete {db.Quests[e.Quest].Name}.", e.Actor, 1); }
                    break;
                case SimEventType.PriceSpike:
                    Add("economy", $"{db.ItemName(e.Item)} prices rose {e.Level}% to {e.Value} coins as demand outstripped supply.", -1, 1);
                    break;
                case SimEventType.PriceCrash:
                    Add("economy", $"{db.ItemName(e.Item)} prices fell {e.Level}% to {e.Value} coins on a flood of supply.", -1, 1);
                    break;
                case SimEventType.Died:
                    if (e.Value > 5000) Add("death", $"{N(e.Actor)} lost {e.Value:N0} coins worth of items to a {db.Monsters[e.Monster].Name}.", e.Actor, 1);
                    break;
            }
        }

        public void Daily()
        {
            var richest = _s.State.Adventurers.Where(a => !a.IsHuman).OrderByDescending(a => NetWorth(a)).FirstOrDefault();
            if (richest == null) return;
            if (!_s.State.FirstCompletions.TryGetValue("richest", out var prev) || prev != richest.Id)
            {
                _s.State.FirstCompletions["richest"] = richest.Id;
                Add("economy", $"{richest.Name} is now the wealthiest adventurer, worth {NetWorth(richest):N0} coins.", richest.Id, 2);
            }
        }

        public long NetWorth(Adventurer a)
        {
            long v = 0;
            foreach (var s in a.Inv.Slots) v += (long)(s.Id == "coins" ? 1 : _s.Exchange.Guide(s.Id)) * s.Qty;
            foreach (var s in a.Bank.Slots) v += (long)(s.Id == "coins" ? 1 : _s.Exchange.Guide(s.Id)) * s.Qty;
            foreach (var kv in a.Gear.Worn) v += _s.Exchange.Guide(kv.Value) * (kv.Key == Content.EquipSlot.Ammo ? Math.Max(1, a.Gear.AmmoQty) : 1);
            foreach (var o in _s.State.Orders.Where(o => o.Owner == a.Id)) v += o.Buy ? (long)o.Remaining * o.Price : (long)o.Remaining * _s.Exchange.Guide(o.Item);
            return v;
        }
    }
}
