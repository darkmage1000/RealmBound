using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Realm events: timed contests that start at set clock hours on set worlds (the realm clock runs in real time).
    /// While one runs on a world, everyone there scores by the same rule: XP earned in its skill, or monsters killed.
    /// When it ends the top scorer spins its prize wheel; the slot it lands on (bigger slots, likelier) gives a cosmetic.
    /// AI hear the crier like the player does and some drop what they're doing to enter.
    /// </summary>
    public class RealmEvents
    {
        readonly Simulation _s;
        ContentDb Db => _s.Db;
        readonly List<EventRun> _live = new List<EventRun>();
        public const int WarnMinutes = 10;
        /// <summary>Diagnostics (not saved): events held, won, AI who entered, scorers, and prizes by slot size.</summary>
        public int Held, Won, Entered, Scorers; public readonly int[] Prizes = new int[4];

        public RealmEvents(Simulation s)
        {
            _s = s;
            _live.AddRange(s.State.EventRuns.Where(r => !r.Over));
        }

        public RealmEventDef Def(EventRun r) => Db.Events.FirstOrDefault(e => e.Id == r.Event);
        public IEnumerable<EventRun> Running(int world) => _live.Where(r => r.World == world);
        public IEnumerable<EventRun> Recent => _s.State.EventRuns.Where(r => r.Over).OrderByDescending(r => r.EndTick);

        /// <summary>The realm's clock (local time) at a tick: events run by it.</summary>
        public DateTime Clock(long tick) => _s.TimeAt(tick).ToLocalTime();

        static bool OnWorld(EventTimes t, int world) => t.Worlds.Count == 0 || t.Worlds.Contains(world);

        /// <summary>The next starts of every event on every world, soonest first.</summary>
        public List<(RealmEventDef ev, int world, long tick)> Upcoming(int count, int onlyWorld = 0)
        {
            var now = Clock(_s.Tick);
            var list = new List<(RealmEventDef, int, long)>();
            foreach (var ev in Db.Events)
                foreach (var w in Db.Worlds)
                {
                    if (onlyWorld > 0 && w.Id != onlyWorld) continue;
                    double best = double.MaxValue;
                    foreach (var t in ev.Schedule)
                    {
                        if (!OnWorld(t, w.Id)) continue;
                        foreach (int h in t.Hours)
                        {
                            var at = now.Date.AddHours(h).AddMinutes(t.Minute);
                            if (at <= now) at = at.AddDays(1);
                            best = Math.Min(best, (at - now).TotalSeconds);
                        }
                    }
                    if (best < double.MaxValue) list.Add((ev, w.Id, _s.Tick + (long)Math.Ceiling(best / Simulation.TickSeconds)));
                }
            return list.OrderBy(x => x.Item3).Take(count).ToList();
        }

        public long Score(EventRun r, int id) => r.Scores.TryGetValue(id, out var v) ? v : 0;
        public List<KeyValuePair<int, long>> Leaders(EventRun r) => r.Scores.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).ToList();
        public int Rank(EventRun r, int id) { var l = Leaders(r); int i = l.FindIndex(kv => kv.Key == id); return i < 0 ? 0 : i + 1; }
        public string Unit(RealmEventDef ev) => ev.Kills ? "kills" : Db.Skills.TryGetValue(ev.Skill ?? "", out var sk) ? sk.Name + " XP" : "points";

        // ---------------- scoring (the same for the player and AI) ----------------
        public void OnXp(Adventurer a, string skill, long xp)
        {
            if (_live.Count == 0 || xp <= 0) return;
            foreach (var r in _live)
                if (r.World == a.World && _s.Tick < r.EndTick && Def(r) is RealmEventDef ev && !ev.Kills && ev.Skill == skill)
                    r.Scores[a.Id] = Score(r, a.Id) + xp;
        }

        public void OnKill(Adventurer a)
        {
            if (_live.Count == 0) return;
            foreach (var r in _live)
                if (r.World == a.World && _s.Tick < r.EndTick && Def(r) is RealmEventDef ev && ev.Kills)
                    r.Scores[a.Id] = Score(r, a.Id) + 1;
        }

        // ---------------- the clock ----------------
        public void Minute()
        {
            var now = Clock(_s.Tick);
            var soon = now.AddMinutes(WarnMinutes);
            foreach (var ev in Db.Events)
                foreach (var t in ev.Schedule)
                {
                    bool starts = now.Minute == t.Minute && t.Hours.Contains(now.Hour);
                    bool warn = soon.Minute == t.Minute && t.Hours.Contains(soon.Hour);
                    if (!starts && !warn) continue;
                    foreach (var w in Db.Worlds)
                    {
                        if (!OnWorld(t, w.Id)) continue;
                        if (warn) _s.Chat.System($"The {ev.Name} starts in {WarnMinutes} minutes on this world. {ev.Description}", w.Id);
                        if (starts && !_live.Any(r => r.Event == ev.Id && r.World == w.Id)) Start(ev, w.Id);
                    }
                }
            for (int i = _live.Count - 1; i >= 0; i--)
                if (_s.Tick >= _live[i].EndTick) { var r = _live[i]; _live.RemoveAt(i); Finish(r); }
        }

        public EventRun Start(RealmEventDef ev, int world)
        {
            var r = new EventRun { Event = ev.Id, World = world, StartTick = _s.Tick, EndTick = _s.Tick + ev.Minutes * Simulation.TicksPerMinute };
            _s.State.EventRuns.Add(r);
            _live.Add(r); Held++;
            string wheel = Db.Wheels.TryGetValue(ev.Wheel ?? "", out var wd) ? wd.Name : "prize wheel";
            _s.Chat.System($"The {ev.Name} has begun! Most {Unit(ev)} in the next {ev.Minutes} minutes wins a spin of the {wheel}.", world);
            CallEntrants(ev, r);
            return r;
        }

        /// <summary>The crier's call: AI online on that world who can take part may drop what they're doing and enter.</summary>
        void CallEntrants(RealmEventDef ev, EventRun r)
        {
            foreach (var a in _s.State.Adventurers)
            {
                if (a.IsHuman || !a.Online || a.World != r.World || a.Ghost || a.Delve != null || a.Voyage != null || a.PartyId > 0) continue;
                if (_s.Clash.InMatch(a) || _s.Clash.Queued(a) || Raids.Committed(_s, a) || a.Action.Kind == ActionKind.Duel || a.Action.Kind == ActionKind.Fight) continue;
                if (!_s.Rng.Chance(0.04 + a.P.Competitiveness * 0.15 + a.P.Sociability * 0.06)) continue;
                Goal g;
                if (ev.Kills)
                {
                    if (a.CombatLevel < 5 || !GameRules.CombatReady(Db, a, out _, out _, out _)) continue;
                    g = new Goal { Kind = GoalKind.CombatLevel, Target = a.CombatLevel + 3 };
                }
                else
                {
                    if (!Db.Skills.ContainsKey(ev.Skill ?? "")) continue;
                    int lvl = a.Skills.Level(ev.Skill);
                    var act = Db.Activities.Where(x => x.Skill == ev.Skill && x.Level <= lvl && x.Location != null && GameRules.LocationAccessible(Db, a, x.Location) && GameRules.HasKey(Db, a, x.Location))
                        .OrderBy(x => a.Location == null ? 0 : Db.Distance(a.Location, x.Location)).Take(5).OrderByDescending(x => x.Level).FirstOrDefault();
                    if (act == null) continue;
                    g = new Goal { Kind = GoalKind.ReachLevel, Skill = ev.Skill, Target = lvl + 3, Method = act.Id };
                }
                g.CreatedTick = _s.Tick; g.Reason = "in the " + ev.Name;
                _s.Actions.ReleaseNode(a);
                a.Action = new ActionState();
                a.Goals.Add(g); if (a.Goals.Count > 8) a.Goals.RemoveAt(0);
                a.Current = g; a.GoalStartedTick = _s.Tick;
                a.Log(_s.Tick, $"Entered the {ev.Name}");
                r.Entrants.Add(a.Id); Entered++;
                _s.Schedule(a, _s.Tick + _s.Rng.Range(2, 30));
            }
        }

        void Finish(EventRun r)
        {
            r.Over = true; Scorers += r.Scores.Count;
            var ev = Def(r);
            // entrants go back to their own plans
            foreach (int id in r.Entrants)
                if (_s.ById.TryGetValue(id, out var a) && a.Current != null && ev != null && a.Current.Reason == "in the " + ev.Name)
                { a.Goals.Remove(a.Current); a.Current = null; }
            var top = Leaders(r).FirstOrDefault();
            if (ev == null || top.Value < Math.Max(1, ev.MinScore) || !_s.ById.TryGetValue(top.Key, out var win))
            {
                if (ev != null && r.Scores.Count > 0) _s.Chat.System($"The {ev.Name} is over. Nobody scored enough to win the wheel this time.", r.World);
                Prune(); return;
            }
            r.Winner = win.Id;
            Spin(win, ev, r);
            Prune();
        }

        /// <summary>The winner's spin: a slot rolled by its share of the wheel, and its prize into their pack (or bank, if full).</summary>
        public void Spin(Adventurer a, RealmEventDef ev, EventRun r)
        {
            if (!Db.Wheels.TryGetValue(ev.Wheel ?? "", out var wheel) || wheel.Slots.Count == 0) return;
            int slot = RollSlot(wheel);
            var item = Db.Item(wheel.Slots[slot].Item);
            if (item == null) return;
            r.Slot = slot; r.Prize = item.Id; Won++; Prizes[(int)wheel.Slots[slot].Size]++;
            if (a.Inv.Add(Db, item.Id, 1) <= 0) a.Bank.Add(Db, item.Id, 1);
            else if (!a.IsHuman && GameRules.KeepsPrizes(a) && item.Slot != EquipSlot.None && !a.Gear.Worn.ContainsKey(item.Slot)) GameRules.Equip(_s, a, item.Id);   // a collector shows it off; most sell theirs
            a.CollectionLog.Add(item.Id);
            _s.Ledger.Made(item.Id, 1); _s.State.EconomyToday.ItemsGathered++;
            var size = wheel.Slots[slot].Size;
            string rare = ContentDb.RarityName(size);
            a.Milestone(_s.Tick, $"Won the {ev.Name} and spun a {item.Name} ({rare}) on the {wheel.Name}");
            _s.Chat.System($"{a.Name} wins the {ev.Name} with {Score(r, a.Id):N0} {Unit(ev)}! The {wheel.Name} lands on {item.Name} ({rare}).", r.World);
            if (size >= WheelSize.Small) _s.News.Add("event", $"{a.Name} won the {ev.Name} and spun the {rare.ToLower()} {item.Name}", a.Id, size == WheelSize.Tiny ? 3 : 2);
            _s.Publish(new SimEvent { Type = SimEventType.EventWon, Actor = a.Id, Item = item.Id, Value = (int)size, World = r.World });
            if (a.IsHuman) a.Spin = new PrizeSpin { Wheel = wheel.Id, Event = ev.Id, Item = item.Id, Slot = slot, Tick = _s.Tick };
        }

        public int RollSlot(PrizeWheelDef wheel)
        {
            int total = wheel.Slots.Sum(s => ContentDb.SlotWeight(s.Size));
            int roll = _s.Rng.Range(0, total);
            for (int i = 0; i < wheel.Slots.Count; i++) { roll -= ContentDb.SlotWeight(wheel.Slots[i].Size); if (roll < 0) return i; }
            return wheel.Slots.Count - 1;
        }

        void Prune()
        {
            var runs = _s.State.EventRuns;
            runs.RemoveAll(r => r.Over && _s.Tick - r.EndTick > Simulation.TicksPerDay);
            while (runs.Count(r => r.Over) > 60) runs.Remove(runs.First(r => r.Over));
        }
    }
}
