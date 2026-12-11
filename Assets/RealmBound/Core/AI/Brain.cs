using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.AI
{
    /// <summary>
    /// The autonomous player mind: play schedule, world choice, hierarchical goals (ambition → goal → plan → action),
    /// utility scoring with personality, boredom, frustration and director coverage. Planning lives in Planner.cs.
    /// </summary>
    public partial class Brain
    {
        readonly Simulation _s;
        ContentDb Db => _s.Db;
        public Brain(Simulation s) { _s = s; }

        // ===================== lifecycle =====================
        public long Wake(Adventurer a)
        {
            if (!a.Online)
            {
                if (ShouldBeOnline(a, _s.Tick)) Login(a);
                else return NextLoginTick(a);
            }
            // trading with the player: they stand still and stay online until it's done
            if (_s.Trade.Holds(a)) return _s.Tick + 3;
            // a session ends at its time, unless mid-fight or in a raid group (they stay up to 90 minutes more to see it through)
            if (_s.Tick >= a.SessionEndTick && a.Action.Kind != ActionKind.Fight && a.Action.Kind != ActionKind.Duel
                && !(Raids.Committed(_s, a) && _s.Tick < a.SessionEndTick + Raids.StayForRaid) && !_s.Clash.InMatch(a) && !(_s.Clash.Queued(a) && _s.Tick < a.SessionEndTick + Simulation.TicksPerHour / 2))
            {
                Logout(a, "session over");
                return NextLoginTick(a);
            }
            long wait = 1;
            Regen(a);
            if (a.Action.Kind != ActionKind.None)
            {
                long p0 = Diagnostics.Prof.Begin();
                var kind = a.Action.Kind;
                wait = _s.Actions.Step(a, out var r);
                if (Diagnostics.Prof.Enabled) Diagnostics.Prof.End("step:" + kind, p0);
                Tire(a, wait);
                if (r == StepResult.Continue) return _s.Tick + Math.Max(1, wait);
                OnActionDone(a, r);
            }
            if (a.Ghost) return _s.Tick + Math.Max(1, _s.Actions.GhostThinks(a));   // dead: get the grave back or live again first
            long p1 = Diagnostics.Prof.Begin();
            Decide(a);
            Diagnostics.Prof.End("decide", p1);
            return _s.Tick + Math.Max(1, wait);
        }

        /// <summary>Life points regenerate 1 per minute, for everyone.</summary>
        public void Regen(Adventurer a)
        {
            if (a.Boosts.Count > 0 && _s.Tick >= a.BoostUntilTick) a.Boosts.Clear();   // potions wear off
            GameRules.DrainPrayer(_s.Db, a, _s.Tick);
            if (a.LastRegenTick == 0) a.LastRegenTick = _s.Tick;
            long mins = (_s.Tick - a.LastRegenTick) / Simulation.TicksPerMinute;
            if (mins <= 0) return;
            a.LastRegenTick += mins * Simulation.TicksPerMinute;
            if (a.Hitpoints < a.MaxHp) a.Hitpoints = (int)Math.Min(a.MaxHp, a.Hitpoints + mins * GameRules.RegenMult(_s.Db, a));
        }

        void OnActionDone(Adventurer a, StepResult r)
        {
            var act = a.Action;
            _s.Actions.ReleaseNode(a);
            if (a.Current != null)
            {
                if (r == StepResult.Failed) { a.Current.Failures++; if (act.ActivityId != null && act.ActivityId == a.Current.Method) a.Current.Method = null; }
                // raids, Pit runs and hunts count their own progress (a boss kill, a finished run, a round of hunting), not every step on the way
                else if (a.Current.Kind != GoalKind.Raid && a.Current.Kind != GoalKind.Minigame && a.Current.Kind != GoalKind.HuntPlayers) a.Current.Cycles++;
            }
            // crowded rocks: hop worlds, like any player. In the human's world they mostly find another spot instead
            // (the next plan steers clear of a contested one), so the world the human is in keeps its crowd
            if (r == StepResult.Failed && act.Kind == ActionKind.Gather && act.Fails > 6 && (!_s.Director.InHumanWorld(a) || _s.Rng.Chance(0.2))) TryHop(a, "resource competition");
            if (act.Kind == ActionKind.Fight && a.ActivePrayers.Count > 0) { GameRules.DrainPrayer(_s.Db, a, _s.Tick); a.ActivePrayers.Clear(); }   // conserve points between fights
            if (Delving.IsDelve(act)) a.Delve = null;   // a finished, abandoned or failed dungeon run: back up to the surface
            a.Action = new ActionState();
        }

        void Tire(Adventurer a, long ticks)
        {
            string cat = CategoryOf(a.Action);
            if (cat == null) return;
            float rate = ticks / (Simulation.TicksPerHour * (1.5f + 5f * a.P.Patience));
            a.Boredom[cat] = Math.Min(1.5f, (a.Boredom.TryGetValue(cat, out var b) ? b : 0) + rate);
            a.Frustration = Math.Max(0, a.Frustration - ticks / (float)(Simulation.TicksPerHour * 6));
        }

        string CategoryOf(ActionState act)
        {
            switch (act.Kind)
            {
                case ActionKind.Gather: return Db.Nodes[act.Target].Skill;
                case ActionKind.Craft: return Db.Recipes[act.Target].Skill;
                case ActionKind.Fight: return Delving.IsDelve(act) ? Delving.Skill : "combat";
                case ActionKind.Socialize: return "social";
                case ActionKind.Exchange: return act.Target == "merchant" ? "merchant" : null;
            }
            return null;
        }

        // ===================== schedule & worlds =====================
        static int Hash(int a, int b) { unchecked { int h = a * 73856093 ^ b * 19349663; h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return h & 0x7fffffff; } }

        bool ShouldBeOnline(Adventurer a, long tick)
        {
            if (tick < a.BreakUntilTick) return false;
            return SessionWindow(a, tick, out _, out _);
        }

        /// <summary>Is the tick inside one of today's (jittered) play sessions?</summary>
        bool SessionWindow(Adventurer a, long tick, out long start, out long end)
        {
            var now = _s.TimeAt(tick);
            start = end = 0;
            for (int dayBack = 0; dayBack <= 1; dayBack++)
            {
                var day = now.Date.AddDays(-dayBack);
                int dayIndex = (int)(day - _s.State.EpochUtc.Date).TotalDays;
                int wd = (int)day.DayOfWeek;
                for (int i = 0; i < a.Schedule.Count; i++)
                {
                    var ps = a.Schedule[i];
                    if ((ps.DayMask & (1 << wd)) == 0) continue;
                    int h = Hash(a.Id * 31 + i, dayIndex);
                    if (h % 100 < 12) continue;                     // skipped this session today
                    int jitter = (h / 100) % 81 - 40;
                    float lenScale = 0.65f + ((h / 8100) % 70) / 100f;
                    var s = day.AddMinutes(ps.StartMinute + jitter);
                    var e = s.AddMinutes(ps.LengthMinutes * lenScale);
                    if (now >= s && now < e)
                    {
                        start = TickAt(s); end = TickAt(e);
                        return true;
                    }
                }
            }
            return false;
        }

        long TickAt(DateTime t) => (long)((t - _s.State.EpochUtc).TotalSeconds / Simulation.TickSeconds);

        long NextLoginTick(Adventurer a)
        {
            long t = Math.Max(_s.Tick + 50, a.BreakUntilTick);
            // probe forward in 10 minute steps for up to 8 days
            for (int i = 0; i < 8 * 24 * 6; i++)
            {
                long probe = t + i * 1000L;
                if (SessionWindow(a, probe, out _, out _)) return probe;
            }
            return _s.Tick + Simulation.TicksPerDay;
        }

        /// <summary>
        /// Your play time is the realm's prime time: while the human is online, adventurers who are offline (and not on a
        /// break) drop in to the human's world for an extra session until about <see cref="SimSettings.PrimeTimeCrowd"/>
        /// are playing there. They are the realm's own adventurers, logging in and playing by the same rules: nothing is
        /// faked. A few arrive each minute, so the crowd builds up rather than appearing at once.
        /// </summary>
        public void PrimeTime()
        {
            var h = _s.Human;
            int crowd = _s.State.Settings.PrimeTimeCrowd;
            if (h == null || !h.Online || crowd <= 0) return;
            var all = _s.State.Adventurers;
            int here = 0;
            foreach (var x in all) if (!x.IsHuman && x.Online && x.World == h.World) here++;
            int want = crowd - here;
            if (want <= 0) return;
            int n = Math.Min(want, Math.Max(2, crowd / 10));
            // what nobody in this world is doing yet: those who can do one of these are the likelier to drop in
            var gaps = _s.Director.HumanWorldGaps(_s.Rng, 40);
            for (int tries = 0; tries < n * 12 && n > 0; tries++)
            {
                var a = all[_s.Rng.Range(0, all.Count)];
                if (a.IsHuman || a.Online || _s.Tick < a.BreakUntilTick) continue;
                if (a.LastLogoutTick > 0 && _s.Tick - a.LastLogoutTick < Simulation.TicksPerHour / 2) continue;   // just logged off
                if (!WorldRules.CanEnter(_s, h.World, a)) continue;   // the same entry rules as everyone
                if (gaps.Count > 0 && !gaps.Exists(g => _s.Director.Eligible(a, g)) && !_s.Rng.Chance(0.35)) continue;
                // longer for those who play long sessions anyway
                float len = a.Schedule.Count > 0 ? (float)a.Schedule.Average(s => s.LengthMinutes) : 90f;
                long end = _s.Tick + (long)(len * (0.8f + 0.7f * (float)_s.Rng.NextDouble())) * Simulation.TicksPerMinute;
                Login(a, end, joinWorld: h.World);
                _s.Schedule(a, _s.Tick + _s.Rng.Range(1, 60));
                n--;
            }
        }

        public void Login(Adventurer a, long sessionEnd = 0, int joinWorld = 0)
        {
            a.Online = true;
            a.OnlineSinceTick = _s.Tick;
            SessionWindow(a, _s.Tick, out _, out long end);
            if (sessionEnd > end) end = sessionEnd;
            a.SessionEndTick = end > _s.Tick ? end : _s.Tick + Simulation.TicksPerHour;
            bool dropIn = joinWorld > 0;
            a.DropIn = dropIn;
            a.World = dropIn ? joinWorld : ChooseWorld(a);
            a.LastWorld = a.World;
            if (a.Location == null) a.Location = Db.SpawnLocation;
            a.Hitpoints = Math.Max(a.Hitpoints, a.MaxHp);
            bool returning = a.LastLogoutTick > 0 && _s.Tick - a.LastLogoutTick > Simulation.TicksPerDay * 4;
            a.Log(_s.Tick, $"Logged in to World {a.World}" + (returning ? " after a long break" : dropIn ? " for a quick session" : ""));
            _s.Publish(new SimEvent { Type = SimEventType.LoggedIn, Actor = a.Id, World = a.World, Location = a.Location, Value = returning ? 1 : 0 });
        }

        public void Logout(Adventurer a, string why)
        {
            _s.Actions.ReleaseNode(a);
            if (a.PartyId > 0) _s.Groups.Leave(a, "logged out");
            a.Online = false;
            a.LastLogoutTick = _s.Tick;
            a.Action = new ActionState();
            a.Log(_s.Tick, "Logged out: " + why);
            _s.Publish(new SimEvent { Type = SimEventType.LoggedOut, Actor = a.Id, World = a.World });
            // occasionally take a multi-day break (less persistent players more often). That's decided at the end of a session
            // of their own: an extra one in the human's world doesn't add another roll
            bool dropIn = a.DropIn; a.DropIn = false;
            if (!dropIn && _s.Rng.Chance(0.015 * (1.5 - a.P.Persistence) + a.Frustration * 0.05))
            {
                int days = _s.Rng.Range(2, 15);
                a.BreakUntilTick = _s.Tick + days * (long)Simulation.TicksPerDay;
                a.Log(_s.Tick, $"Taking a {days}-day break");
            }
        }

        int ChooseWorld(Adventurer a)
        {
            var worlds = Db.Worlds;
            if (worlds.Count == 1) return worlds[0].Id;
            var w = new List<float>();
            foreach (var wd in worlds)
            {
                if (!WorldRules.CanEnter(_s, wd, a, out _)) { w.Add(0); continue; }
                float score = wd.PreferenceWeight * WorldAppeal(a, wd);
                if (wd.Id == a.LastWorld) score *= 2.5f;
                int friendsThere = a.Relations.Values.Count(r => r.Friend && _s.ById.TryGetValue(r.Other, out var f) && f.Online && f.World == wd.Id);
                score *= 1f + friendsThere * (0.6f + a.P.Sociability);
                int pop = _s.OnlineCount(wd.Id);
                score *= wd.Type == "Quiet" ? (1.2f - a.P.Sociability) : (0.7f + a.P.Sociability * 0.6f);
                if (wd.Focus == "busy") score *= 1f + Math.Min(pop, 300) / 300f;   // a crowd draws a crowd
                else score /= 1f + pop / 150f;
                // the human's world is where the action is: most newcomers join it (busy-world crowding still applies)
                var h = _s.Human;
                bool humanWorld = h != null && h.Online && h.World == wd.Id;
                if (humanWorld && !wd.IronmanOnly && !a.Ironman) score *= 2f + 2f * a.P.Sociability;
                // the director's world balance: below its fair share of who's online draws, above it repels (the human's world
                // is left to prime time, which tops it up to its crowd)
                if (!humanWorld) score *= _s.Director.Demand.WorldBalance(wd.Id);
                w.Add(score);
            }
            if (w.Sum() <= 0) return worlds.FirstOrDefault(x => WorldRules.CanEnter(_s, x, a, out _))?.Id ?? worlds[0].Id;
            return worlds[_s.Rng.WeightedIndex(w)].Id;
        }

        /// <summary>How much this adventurer likes the kind of world it is (PvP, Ironman, roleplay, skilling, minigames).</summary>
        float WorldAppeal(Adventurer a, WorldDef wd)
        {
            float s = 1f;
            if (wd.Pvp) s *= a.CombatLevel < 20 ? 0.05f : 0.1f + a.P.RiskTolerance * 1.2f + a.P.Competitiveness * 0.8f;   // most keep away; the bold seek it out
            if (wd.Pvp && Pvpers.Is(a) && a.CombatLevel >= 20) s *= 3f;   // home for those who live for it
            if (wd.IronmanOnly) s *= 4f;                                   // Ironmen like their own kind
            if (wd.MinTotalLevel > 0) s *= 1.5f;                           // the select few enjoy a world of their peers
            if (wd.FreshStartDays > 0) s *= 2.5f;                          // newcomers flock to a fresh start
            switch (wd.Focus)
            {
                case "busy": s *= 0.6f + a.P.Sociability * 1.4f; break;
                case "roleplay": s *= 0.3f + a.P.Sociability * 1.2f + a.P.Curiosity * 0.4f; break;
                case "skilling": { var cat = a.Current != null ? GoalCategory(a.Current) : null; s *= cat != null && cat != "combat" && cat != "merchant" && cat != "social" && cat != "quest" ? 2.2f : 0.6f; break; }
                case "minigames": s *= a.Current != null && (a.Current.Kind == GoalKind.Minigame || a.Current.Kind == GoalKind.Raid) ? 3f : 0.4f + a.P.Competitiveness * 0.6f; break;
            }
            return s;
        }

        public void TryHop(Adventurer a, string why)
        {
            if (Db.Worlds.Count < 2 || a.IsHuman || a.PartyId > 0) return;   // a party plays in one world: members don't hop away from it
            int from = a.World;
            var options = Db.Worlds.Where(w => w.Id != from && !w.Pvp && w.FreshStartDays == 0 && WorldRules.CanEnter(_s, w, a, out _)).ToList();
            if (options.Count == 0) return;
            var to = options.OrderBy(w => _s.OnlineCount(w.Id) + _s.Rng.Range(0, 30)).First();
            a.World = to.Id; a.LastWorld = to.Id;
            a.Log(_s.Tick, $"Hopped World {from} → {to.Id} ({why})");
            _s.Publish(new SimEvent { Type = SimEventType.WorldHopped, Actor = a.Id, World = to.Id, Value = from, Text = why });
        }

        // ===================== decisions =====================
        public void Decide(Adventurer a)
        {
            // frustration can end a session early
            if (a.Frustration > 0.85f && _s.Rng.Chance(0.3))
            {
                a.Publish(_s, SimEventType.Frustrated);
                Logout(a, "frustrated");
                a.Frustration *= 0.5f;
                return;
            }
            // promises made in chat are kept: walk to the meeting place and wait
            if (a.PendingMeetWith != 0 && a.PendingMeetLocation != null && KeepMeeting(a)) return;
            if (KeepFavours(a)) return;    // something the player asked of them comes first
            if (FollowLeader(a)) return;   // in the human's party: go where they go
            if (NeedsReconsider(a)) ChooseGoal(a);
            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (a.Current == null) ChooseGoal(a);
                if (a.Current == null) break;
                var trace = new List<string>();
                _waitingOnBid = null;
                var act = Plan(a, a.Current, trace);
                a.PlanText = string.Join(" → ", trace);
                if (_waitingOnBid != null && a.Current.ForWhom == 0 && !IsComplete(a, a.Current))
                {
                    // the goods are on order: train something else meanwhile instead of standing about at the Tradehall
                    // (whatever the rest of the plan came up with assumed it had them: a quest hand-in, a pot for the cages...)
                    a.Current.WaitFor = _waitingOnBid;
                    a.Current.WaitUntil = _s.Tick + BidPatience(a);
                    Abandon(a, $"waiting for their Tradehall bid for {Db.ItemName(_waitingOnBid)} to fill", soft: true);
                    continue;
                }
                if (act != null)
                {
                    // loop guard: the same instantaneous action over and over means the plan isn't progressing
                    string sig = act.Kind + "|" + act.Target + "|" + act.Item + "|" + act.Location;
                    bool instant = act.Kind == ActionKind.Bank || act.Kind == ActionKind.BuyHouse || act.Kind == ActionKind.Equip || act.Kind == ActionKind.ShopBuy || act.Kind == ActionKind.ShopSell || act.Kind == ActionKind.QuestTalk;
                    if (instant && sig == a.LastActionSig) a.RepeatCount++; else a.RepeatCount = 0;
                    a.LastActionSig = sig;
                    if (a.RepeatCount >= 3)
                    {
                        a.Fail(_s.Tick, $"Stuck repeating {act.Kind} ({a.PlanText})");
                        a.RepeatCount = 0;
                        if (a.Current != null) { a.Current.Method = null; a.Current.Failures += 2; }
                        Abandon(a, "plan was going in circles", soft: a.Current != null && a.Current.Failures < 3);
                        continue;
                    }
                    a.Action = act;
                    if (Diagnostics.Prof.Enabled && act.Kind == ActionKind.Bank) Diagnostics.Prof.Tally("bank: " + a.PlanText);
                    if (act.ActivityId != null) a.LastActivity = act.ActivityId;
                    return;
                }
                if (IsComplete(a, a.Current))
                {
                    a.Log(_s.Tick, "Achieved goal: " + a.Current.Describe(Db));
                    _s.Publish(new SimEvent { Type = SimEventType.GoalCompleted, Actor = a.Id, Text = a.Current.Describe(Db), World = a.World });
                    if (a.Current.Kind == GoalKind.AcquireItem && a.Current.Reason.StartsWith("for the clan hall")) _s.Groups.DonateMaterials(a, fromBank: true, out _);
                    a.Goals.Remove(a.Current);
                    a.Current = null;
                    continue;
                }
                if (a.Current.Kind == GoalKind.Raid) Diagnostics.RaidDiag.Note("raid: no viable plan: " + a.PlanText);
                a.Current.Failures++;
                a.Fail(_s.Tick, $"No viable plan for '{a.Current.Describe(Db)}': {a.PlanText}");
                if (a.Current.Failures >= 3) Abandon(a, "no viable plan");
                else a.Current = null;
            }
            // nothing workable right now: hang around town (and chat) for a bit
            string social = Db.LocationList.Where(l => l.Social).Select(l => l.Id).FirstOrDefault() ?? Db.SpawnLocation;
            if (a.Location != social) { _s.Actions.BeginTravel(a, social, "nothing planned"); return; }
            a.Action = new ActionState { Kind = ActionKind.Socialize, Location = social, EndTick = _s.Tick + _s.Rng.Range(600, 2400), Reason = "idle", ActivityId = "social@" + social };
        }

        bool Waiting(Adventurer a, Goal g) => g.WaitFor != null && g.WaitUntil > _s.Tick
            && _s.Exchange.OrdersOf(a.Id).Any(o => o.Buy && o.Item == g.WaitFor);

        bool NeedsReconsider(Adventurer a)
        {
            if (a.Current == null) return true;
            if (IsComplete(a, a.Current)) return true;
            if (a.Current.ForWhom != 0) return false;   // a favour isn't dropped out of boredom
            if (Raids.Committed(_s, a)) return false;   // the group is counting on them: no wandering off mid-raid
            if (_s.Clash.InMatch(a)) return false;      // nor mid-match
            string cat = GoalCategory(a.Current);
            float bored = cat != null && a.Boredom.TryGetValue(cat, out var b) ? b : 0;
            long spent = _s.Tick - a.GoalStartedTick;
            if (bored > 0.8f + 0.5f * a.P.Persistence && spent > Simulation.TicksPerHour / 2) { Abandon(a, "got bored", soft: true); return true; }
            if (a.Frustration > 0.6f && cat == "combat") { Abandon(a, "frustrated with combat", soft: true); return true; }
            if (spent > Simulation.TicksPerHour * (2 + 6 * a.P.Persistence) && _s.Rng.Chance(0.15 * (1.2f - a.P.Persistence))) { Abandon(a, "fancied a change", soft: true); return true; }
            return false;
        }

        void Abandon(Adventurer a, string why, bool soft = false)
        {
            if (a.Current == null) return;
            if (a.Current.Kind == GoalKind.Raid && a.PartyId > 0) Diagnostics.RaidDiag.Note("raid: abandoned in a party: " + why);
            if (a.Current.Kind == GoalKind.Raid) a.RaidCalledOffTick = _s.Tick;
            a.Log(_s.Tick, $"{(soft ? "Set aside" : "Abandoned")} goal '{a.Current.Describe(Db)}': {why}");
            _s.Publish(new SimEvent { Type = SimEventType.GoalAbandoned, Actor = a.Id, Text = why, World = a.World });
            if (!soft) { FavourFailed(a, a.Current, why); a.Goals.Remove(a.Current); }
            a.Current = null;
        }

        public bool IsComplete(Adventurer a, Goal g)
        {
            switch (g.Kind)
            {
                case GoalKind.ReachLevel: return a.Skills.Level(g.Skill) >= g.Target;
                case GoalKind.CombatLevel: return a.CombatLevel >= g.Target;
                case GoalKind.CompleteQuest: return _s.Quests.Status(a, g.Quest) == QuestStatus.Completed;
                case GoalKind.EarnCoins: return a.Coins >= g.Target || g.Item != null && _s.Exchange.Shortage(g.Item).qty == 0;   // a shortage someone else filled
                case GoalKind.AcquireItem: return (g.Method == "buy" && g.Cycles > 0) || a.Inv.Count(g.Item) + a.Bank.Count(g.Item) + (a.Gear.Worn.ContainsValue(g.Item) ? 1 : 0) >= g.Target;
                case GoalKind.KillMonster: return (a.KillCounts.TryGetValue(g.Monster, out var k) ? k : 0) >= g.Target;
                case GoalKind.Explore: return a.KnownLocations.Contains(g.Item) && a.Location == g.Item;
                case GoalKind.TotalLevel: return a.Skills.Total(Db.Skills.Keys) >= g.Target;
                case GoalKind.UpgradeGear: return g.Cycles > 0 && FindUpgrade(a, out _, out _) == null;
                case GoalKind.Merchanting: return g.Cycles >= g.Target;
                case GoalKind.Socialize: return g.Cycles >= g.Target;
                case GoalKind.Restock: return g.Cycles > 0;
                case GoalKind.BuyHouse: return a.House != null;
                case GoalKind.Raid: case GoalKind.Minigame: case GoalKind.HuntPlayers: return g.Cycles >= g.Target || g.Method == "gave-up";
            }
            return false;
        }

        string GoalCategory(Goal g)
        {
            switch (g.Kind)
            {
                case GoalKind.ReachLevel: return Db.Skills[g.Skill].Category == SkillCategory.Combat ? "combat" : g.Skill;
                case GoalKind.CombatLevel: case GoalKind.KillMonster: case GoalKind.Raid: case GoalKind.HuntPlayers: case GoalKind.Minigame: return "combat";
                case GoalKind.Merchanting: return "merchant";
                case GoalKind.BuyHouse: return "construction";
                case GoalKind.Socialize: return "social";
                case GoalKind.CompleteQuest: return "quest";
            }
            return null;
        }

        /// <summary>Quests not yet started that an adventurer weighs at once when choosing a goal (besides those under way).</summary>
        public const int QuestsInMind = 3;
        float Like(Adventurer a, string key) =>a.Likes.TryGetValue(key, out var v) ? v : 0.2f;
        /// <summary>Diagnostics (not saved): haul-work goals offered and chosen, out of all goals chosen.</summary>
        public long HaulOffered, HaulChosen, GoalsChosen;

        /// <summary>About half the population would like a house some day; builders and the ambitious most of all. (Noise runs 0..1.6.)</summary>
        bool WantsHouse(Adventurer a) => Db.Locations.ContainsKey(GameRules.HouseLocation)
            && Noise(a.Id, "house", 0) < 0.45f + Like(a, "construction") * 0.6f + a.P.Ambition * 0.3f;
        float Bored(Adventurer a, string key) => key != null && a.Boredom.TryGetValue(key, out var v) ? v : 0f;

        /// <summary>Generate candidate goals from ambition + needs, score them, pick one with personality-weighted randomness.</summary>
        public void ChooseGoal(Adventurer a)
        {
            if (Diagnostics.RaidDiag.Enabled && a.PartyId > 0 && (_s.Groups.PartyOf(a)?.Purpose ?? "").StartsWith("raid:"))
                Diagnostics.RaidDiag.Note("choosing a goal while in a raid party (current " + (a.Current == null ? "none" : a.Current.Kind + (a.Current.Kind == GoalKind.Raid && IsComplete(a, a.Current) ? " complete " + a.Current.Method : "")) + ")");
            // boredom of other categories recovers when we switch
            foreach (var k in a.Boredom.Keys.ToList()) a.Boredom[k] = Math.Max(0, a.Boredom[k] - 0.25f);
            // archers and mages who ran out of arrows or runes go back to their real style once they can afford it
            if (a.NaturalStyle != CombatStyle.None && a.PreferredStyle != a.NaturalStyle && a.Coins > 300 && _s.Rng.Chance(0.4))
            { a.PreferredStyle = a.NaturalStyle; a.NaturalStyle = CombatStyle.None; }
            var cands = new List<(Goal g, float score, string why)>();
            // goals set aside while a Tradehall bid fills stay aside until the goods arrive (or the bid goes stale)
            var waiting = new HashSet<string>(a.Goals.Where(g => Waiting(a, g)).Select(g => g.Describe(Db)));
            void Add(Goal g, float score, string why)
            {
                if (IsComplete(a, g)) return;
                if (waiting.Count > 0 && waiting.Contains(g.Describe(Db))) return;
                string cat = GoalCategory(g);
                score *= 1f - Math.Min(0.9f, Bored(a, cat) * 0.8f);
                if (a.Frustration > 0.4f && cat == "combat") score *= 0.4f;
                score *= _s.Director.Demand.Appeal(g, a.World);   // demand feedback: crowded or failing niches lose appeal, empty ones gain it
                score *= 0.75f + 0.5f * _s.Rng.Value() * (1.3f - a.P.Efficiency);
                cands.Add((g, score, why));
            }
            AmbitionGoals(a, Add);
            GroupGoals(a, Add);
            _s.Bonds.GoalIdeas(a, Add);   // promises, rivalries, training beside regular friends

            // ---- the market: goods other players are waiting to sell that we have a real use for (our own coins only) ----
            foreach (var (item, use, want) in _s.Director.Market.OffersFor(a).OrderByDescending(o => o.score).Take(2))
            {
                int batch = _s.Director.Market.BatchFor(a, item);
                if (batch <= 0) continue;
                int owned = a.Inv.Count(item) + a.Bank.Count(item);
                Add(new Goal { Kind = GoalKind.AcquireItem, Item = item, Target = owned + batch, Method = "buy" }, 1.4f + want * 2.0f,
                    $"{Db.ItemName(item)} is going cheap on the Tradehall (for {use})");
            }

            // ---- general wants every player has ----
            foreach (var sk in Db.SkillList)
            {
                int lvl = a.Skills.Level(sk.Id);
                if (lvl >= 99) continue;
                if (sk.Category == SkillCategory.Combat) continue; // combat handled as combat level
                // aim for the next thing the skill opens up (a new tree, a recipe, gear), not an arbitrary few levels
                var (target, what) = Milestones.Next(Db, sk.Id, lvl, lvl < 10 ? 2 : 3, lvl < 20 ? 10 : 8 + (int)(a.P.Ambition * 6), a.Id);
                // either they like the skill, or it's something they can really do now (not a far-off grind they can't pay for)
                if (Like(a, sk.Id) < 0.45f && !Realistic(a, sk.Id, target)) continue;
                float s = 0.5f + Like(a, sk.Id) * 1.6f;
                // coverage: someone should be doing this. It sways those who like the skill more than those who don't care for it
                s += _s.Director.SkillNeed(sk.Id, a) * 1.2f * Math.Min(1f, 0.15f + Like(a, sk.Id) * 1.2f);
                Add(new Goal { Kind = GoalKind.ReachLevel, Skill = sk.Id, Target = target, For = what }, s, what != null ? $"trains {sk.Name} for {what}" : "trains " + sk.Name);
            }
            // ---- work the haul: ore in the bank wants smelting, logs fletching, hides tanning, fish cooking ----
            foreach (var (skill, act, crafts, xp) in HaulWork(a))
            {
                HaulOffered++;
                int lvl = a.Skills.Level(skill);
                int target = Math.Max(lvl + 1, Math.Min(99, XpTable.LevelForXp(a.Skills.GetXp(skill) + (long)(xp * 0.8))));
                var r = Db.Recipes[act.Target];
                float s = 2.1f + Like(a, skill) * 1.0f + Math.Min(1.2f, crafts / 100f) + a.P.Efficiency * 0.4f;   // a bank full of makings is a strong pull, like any player
                Add(new Goal { Kind = GoalKind.ReachLevel, Skill = skill, Target = target, Method = act.Id }, s,
                    r.Outputs.Count > 0 ? $"has the makings of {crafts} {Db.ItemName(r.Outputs[0].Item).ToLower()} in the bank" : $"has {crafts} {Db.ItemName(r.Inputs[0].Item).ToLower()} to work in {Db.Skills[skill].Name}");
            }
            foreach (var (skill, act, crafts, _) in HaulToGrowInto(a))
            {
                if (HaulWork(a).Any(h => h.skill == skill)) continue;   // already has something to work in it
                var r = Db.Recipes[act.Target];
                HaulOffered++;
                float s = 1.8f + Like(a, skill) * 1.0f + Math.Min(1f, crafts / 120f) + a.P.Ambition * 0.3f;
                Add(new Goal { Kind = GoalKind.ReachLevel, Skill = skill, Target = r.Level, For = r.Outputs.Count > 0 ? Db.ItemName(r.Outputs[0].Item) : r.Name }, s,
                    $"has {crafts} {Db.ItemName(r.Inputs[0].Item).ToLower()} waiting for {Db.Skills[skill].Name} {r.Level}");
            }
            int cb = a.CombatLevel;
            Add(new Goal { Kind = GoalKind.CombatLevel, Target = cb + (cb < 20 ? 3 : 2) }, 0.9f + Like(a, "combat") * 1.9f + _s.Director.CombatNeed(a) * 1.2f, "wants to get stronger");
            // Quests: the ones already started, plus the few that appeal most. Offering every unfinished quest (57 on average)
            // against one option per skill meant quests won the draw by sheer numbers: a third of all goals and half of all
            // online time went to them. A player has a handful of quests in mind, not the whole list.
            var questIdeas = new List<(Goal g, float s, string why, bool started)>();
            foreach (var q in Db.QuestList)
            {
                var qs = _s.Quests.Status(a, q.Id);
                if (qs == QuestStatus.Completed) continue;
                bool ready = _s.Quests.MeetsRequirements(a, q, out _);
                if (q.Repeatable && !ready) continue;   // contracts are taken when you can do them, never trained for
                float s = (ready ? 0.9f : 0.25f) + Like(a, "quest") * 1.4f + _s.Director.QuestNeed(q.Id) * 1.0f;
                // a paid outing for fighters; commissions (a skill requirement, things to deliver) appeal to those who like that craft
                var craft = q.Requirements.FirstOrDefault(r => Db.Skills.TryGetValue(r.Skill, out var sd) && sd.Category != SkillCategory.Combat)?.Skill;
                if (q.Repeatable) s = 0.55f + Like(a, craft ?? "combat") * 0.9f + Like(a, "quest") * 0.5f;
                if (qs == QuestStatus.InProgress) s += 0.6f;  // already started: wants to finish
                questIdeas.Add((new Goal { Kind = GoalKind.CompleteQuest, Quest = q.Id }, s, ready ? "quest available" : "working toward quest requirements", qs == QuestStatus.InProgress));
            }
            int otherQuests = 0;
            foreach (var qi in questIdeas.OrderByDescending(x => x.started).ThenByDescending(x => x.s + 0.4f * _s.Rng.Value()))
                if (qi.started || otherQuests++ < QuestsInMind) Add(qi.g, qi.s, qi.why);
            // a place of their own: homebodies and builders save up for a deed (selling surplus is the usual way to raise it)
            if (a.House == null && WantsHouse(a))
            {
                long worth = _s.News.NetWorth(a);
                if (worth >= GameRules.HouseCost * 1.25)
                {
                    float afford = Math.Min(1f, a.Coins / (float)GameRules.HouseCost);
                    // a big life goal: it competes with their ambition (~2.2+) rather than with idle whims
                    Add(new Goal { Kind = GoalKind.BuyHouse }, 1.7f + Like(a, "construction") * 1.3f + (a.Skills.Level("construction") >= 5 ? 0.5f : 0f) + afford * 1.2f + a.P.Ambition * 0.4f,
                        afford >= 1 ? "can afford a house deed" : "saving for a house");
                }
            }
            // a dream purchase: something big to save for. City regalia (the coins go to the shop and are gone) or a rare
            // piece of gear bought from whoever looted it. Saving for it is ordinary earning; buying it is an ordinary purchase
            var dream = Dream(a, out long dreamPrice);
            if (dream != null)
            {
                bool vain = a.Ambition.Kind == AmbitionKind.Fashion || a.Ambition.Kind == AmbitionKind.Wealth;
                float want = 0.7f + a.P.Spending * 0.9f + a.P.Ambition * 0.5f + (vain ? 1.0f : 0f) + (Db.Item(dream).Category != "cosmetic" ? Like(a, "combat") * 0.6f : 0f);
                if (a.Coins >= dreamPrice * 1.05)
                    Add(new Goal { Kind = GoalKind.AcquireItem, Item = dream, Target = 1 }, want + 1.1f, $"can finally afford a {Db.ItemName(dream)}");
                else
                    Add(new Goal { Kind = GoalKind.EarnCoins, Target = (long)(dreamPrice * 1.1) }, want + 0.8f * Math.Min(1f, a.Coins / (float)dreamPrice),
                        $"saving for a {Db.ItemName(dream)} ({dreamPrice:N0} coins)");
            }
            // the clan hall: members who care fetch what the builders still need (bought or made, with their own coins),
            // and once it stands they meet up there (members rest by its fire)
            var clan = _s.Groups.ClanOf(a);
            if (clan != null && !a.Ironman)
            {
                var nextHall = _s.Groups.NextHall(clan);
                var short_ = nextHall?.Materials.Where(m => _s.Groups.StillNeeds(clan, m.Item) > 0 && Db.Items.ContainsKey(m.Item)).ToList();
                if (short_ != null && short_.Count > 0)
                {
                    var m = short_[_s.Rng.Range(0, short_.Count)];
                    int qty = Math.Min(_s.Groups.StillNeeds(clan, m.Item), 25);
                    long cost = (long)_s.Exchange.Guide(m.Item) * qty;
                    if (a.Coins > cost * 2 + 2000)
                        Add(new Goal { Kind = GoalKind.AcquireItem, Item = m.Item, Target = a.Inv.Count(m.Item) + a.Bank.Count(m.Item) + qty },
                            0.2f + a.P.Generosity * 0.6f + a.P.Cooperation * 0.5f + (_s.Groups.RankOf(a) >= ClanRank.Officer ? 0.4f : 0f), $"for the clan hall: {qty}x {Db.ItemName(m.Item)}");
                }
                if (clan.HallTier > 0)
                    Add(new Goal { Kind = GoalKind.Socialize, Item = GameRules.ClanHallLocation, Target = 1 }, 0.15f + a.P.Sociability * 0.6f + Like(a, "social") * 0.4f, "meeting the clan at the hall");
            }
            if (FindUpgrade(a, out var upItem, out _) != null) Add(new Goal { Kind = GoalKind.UpgradeGear }, 0.9f + a.P.Spending * 0.8f + Like(a, "combat") * 0.5f, "can afford better gear: " + Db.ItemName(upItem));
            Add(new Goal { Kind = GoalKind.Socialize, Target = 1 + _s.Rng.Range(0, 2) }, 0.3f + a.P.Sociability * 1.3f + Like(a, "social") * 1.0f + _s.Director.SocialNeed(a) * 0.9f, "feels like chatting");
            if (!a.Ironman && a.Coins > 300 && Db.ExchangeLocations.Any(a.KnownLocations.Contains))
                Add(new Goal { Kind = GoalKind.Merchanting, Target = 3 + _s.Rng.Range(0, 6) }, 0.05f + Like(a, "merchant") * 1.8f + _s.Director.TradeNeed() * 0.8f, "sees margins at the Tradehall");
            // a shortage: buyers waiting with bids nobody fills. Market-watchers (merchants above all) go and make or fetch it
            if (!a.Ironman && a.Knowledge >= 0.3f && Db.ExchangeLocations.Any(a.KnownLocations.Contains))
            {
                var top = _s.Exchange.TopShortages(5);
                if (top.Count > 0)
                {
                    var (item, price, qty) = top[_s.Rng.Range(0, top.Count)];
                    long worth = (long)price * qty;
                    if (worth >= 300)
                        Add(new Goal { Kind = GoalKind.EarnCoins, Item = item, Target = a.Coins + Math.Min(worth, 8000) },
                            0.15f + Like(a, "merchant") * 1.3f + a.Knowledge * 0.5f + a.P.Ambition * 0.3f + Math.Min(0.6f, worth / 10000f),
                            $"spotted a shortage: buyers want {qty}x {Db.ItemName(item)} at {price}");
                }
            }
            var unknown = Db.LocationList.Where(l => !a.KnownLocations.Contains(l.Id) && GameRules.LocationAccessible(Db, a, l.Id) && l.DangerLevel <= a.CombatLevel + 10).ToList();
            if (unknown.Count > 0)
            {
                var l = unknown[_s.Rng.Range(0, unknown.Count)];
                Add(new Goal { Kind = GoalKind.Explore, Item = l.Id }, 0.1f + a.P.Curiosity * 0.8f + Like(a, "explore") * 0.8f, "curious about " + l.Name);
            }
            // keep earlier, still valid goals (resume ambitions after a detour)
            foreach (var g in a.Goals.ToList())
            {
                if (IsComplete(a, g)) { a.Goals.Remove(g); continue; }
                if (Waiting(a, g)) continue;
                cands.Add((g, 1.0f + a.P.Persistence * 0.8f, g.WaitFor != null ? $"their {Db.ItemName(g.WaitFor)} came in" : "resuming"));
            }
            if (cands.Count == 0) { a.Current = null; return; }

            float temp = 0.25f + 0.6f * (1 - a.P.Efficiency);
            var weights = cands.Select(c => (float)Math.Exp(c.score / temp)).ToList();
            int pick = _s.Rng.WeightedIndex(weights);
            var chosen = cands[pick];
            if (Diagnostics.GoalChoice.Enabled) Diagnostics.GoalChoice.Note(cands.Select((c, i) => (c.g.Kind.ToString(), c.score, weights[i], c.why)).ToList(), pick);
            a.LastUtility.Clear();
            foreach (var c in cands.OrderByDescending(c => c.score).Take(10)) a.LastUtility[c.g.Describe(Db)] = (float)Math.Round(c.score, 2);
            a.Current = chosen.g;
            if (chosen.g.Kind == GoalKind.Raid) Diagnostics.RaidDiag.Note("chose raid goal");
            if (chosen.why.StartsWith("has ")) HaulChosen++;
            GoalsChosen++;
            if (chosen.g.Kind == GoalKind.AcquireItem && chosen.g.Method == "buy") _s.Director.Market.Nudged++;
            _s.Director.Demand.Chosen(chosen.g);
            if (!a.Goals.Contains(chosen.g)) { a.Goals.Add(chosen.g); if (a.Goals.Count > 8) a.Goals.RemoveAt(0); }
            chosen.g.CreatedTick = chosen.g.CreatedTick == 0 ? _s.Tick : chosen.g.CreatedTick;
            chosen.g.Reason = chosen.why;
            a.GoalStartedTick = _s.Tick;
            a.Log(_s.Tick, $"New goal: {chosen.g.Describe(Db)} ({chosen.why}, utility {chosen.score:0.00})");
            _s.Publish(new SimEvent { Type = SimEventType.GoalChosen, Actor = a.Id, Text = chosen.g.Describe(Db), World = a.World });
        }

        void AmbitionGoals(Adventurer a, Action<Goal, float, string> add)
        {
            var am = a.Ambition;
            const float W = 2.2f;
            switch (am.Kind)
            {
                case AmbitionKind.MasterSkill:
                    {
                        var (t, what) = Milestones.Next(Db, am.Skill, a.Skills.Level(am.Skill), 2, 8, a.Id);
                        add(new Goal { Kind = GoalKind.ReachLevel, Skill = am.Skill, Target = t, For = what }, W + a.P.Ambition, "ambition: master " + Db.Skills[am.Skill].Name);
                    }
                    break;
                case AmbitionKind.TotalLevel:
                case AmbitionKind.IronmanSelfMade:
                    var low = Db.SkillList.Where(s => s.Category != SkillCategory.Combat).OrderBy(s => a.Skills.Level(s.Id)).First();
                    {
                        var (t, what) = Milestones.Next(Db, low.Id, a.Skills.Level(low.Id), 2, 6, a.Id);
                        add(new Goal { Kind = GoalKind.ReachLevel, Skill = low.Id, Target = t, For = what }, W, "ambition: raise total level");
                    }
                    break;
                case AmbitionKind.Wealth:
                case AmbitionKind.Fashion:
                    add(new Goal { Kind = GoalKind.EarnCoins, Target = Math.Max(500, (long)(a.Coins * 1.4 + 1000)) }, W, am.Kind == AmbitionKind.Fashion ? "saving for cosmetics" : "ambition: wealth");
                    if (am.Kind == AmbitionKind.Fashion)
                    {
                        var cosmetic = Db.Items.Values.Where(i => i.Category == "cosmetic" && !a.CollectionLog.Contains(i.Id)).OrderBy(i => i.Value).FirstOrDefault();
                        if (cosmetic != null && a.Coins > cosmetic.Value * 1.2f)
                            add(new Goal { Kind = GoalKind.AcquireItem, Item = cosmetic.Id, Target = 1 }, W + 0.8f, "ambition: fashion");
                    }
                    break;
                case AmbitionKind.CombatMastery:
                    add(new Goal { Kind = GoalKind.CombatLevel, Target = a.CombatLevel + 3 }, W + a.P.Competitiveness, "ambition: combat mastery");
                    break;
                case AmbitionKind.AllQuests:
                    foreach (var q in Db.QuestList.Where(q => !q.Repeatable && !a.QuestDone(q.Id)).Take(2))
                        add(new Goal { Kind = GoalKind.CompleteQuest, Quest = q.Id }, W, "ambition: complete every quest");
                    break;
                case AmbitionKind.Collector:
                    var target = Db.Monsters.Values.Where(m => m.Rare.Count > 0 && ContentDb.CombatLevelOf(m) <= a.CombatLevel + 5)
                        .OrderByDescending(m => ContentDb.CombatLevelOf(m)).FirstOrDefault();
                    if (target != null)
                    {
                        int kc = a.KillCounts.TryGetValue(target.Id, out var k) ? k : 0;
                        add(new Goal { Kind = GoalKind.KillMonster, Monster = target.Id, Target = kc + 40 }, W, "ambition: hunting rare drops");
                    }
                    else add(new Goal { Kind = GoalKind.CombatLevel, Target = a.CombatLevel + 3 }, W, "ambition: strong enough to hunt rares");
                    break;
                case AmbitionKind.MasterMerchant:
                    if (a.Coins > 200 && !a.Ironman) add(new Goal { Kind = GoalKind.Merchanting, Target = 6 }, W + 0.5f, "ambition: master merchant");
                    else add(new Goal { Kind = GoalKind.EarnCoins, Target = 1500 }, W, "raising merchant capital");
                    break;
                case AmbitionKind.Helper:
                case AmbitionKind.Casual:
                    add(new Goal { Kind = GoalKind.Socialize, Target = 2 }, 1.2f + a.P.Sociability, "enjoys the community");
                    var fav = a.Likes.Where(kv => Db.Skills.ContainsKey(kv.Key)).OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault() ?? SkillIds.Fishing;
                    if (Db.Skills[fav].Category != SkillCategory.Combat)
                        add(new Goal { Kind = GoalKind.ReachLevel, Skill = fav, Target = a.Skills.Level(fav) + 2 }, 1.6f, "relaxing with " + Db.Skills[fav].Name);
                    break;
                case AmbitionKind.Explorer:
                    var unk = Db.LocationList.FirstOrDefault(l => !a.KnownLocations.Contains(l.Id) && GameRules.LocationAccessible(Db, a, l.Id));
                    if (unk != null) add(new Goal { Kind = GoalKind.Explore, Item = unk.Id }, W, "ambition: see every corner of the realm");
                    break;
                case AmbitionKind.Rival:
                    if (_s.ById.TryGetValue(am.RivalId, out var rival))
                    {
                        var gap = Db.SkillList.Where(s => s.Category != SkillCategory.Combat)
                            .OrderByDescending(s => rival.Skills.Level(s.Id) - a.Skills.Level(s.Id)).First();
                        add(new Goal { Kind = GoalKind.ReachLevel, Skill = gap.Id, Target = Math.Min(99, Math.Max(a.Skills.Level(gap.Id) + 2, rival.Skills.Level(gap.Id) + 1)) }, W + a.P.Competitiveness, "ambition: overtake " + rival.Name);
                    }
                    break;
            }
        }

        // ===================== upgrades =====================
        List<string> _rareGear;
        bool Owns(Adventurer a, string id) => a.CollectionLog.Contains(id) || a.Inv.Has(id) || a.Bank.Count(id) > 0 || a.Gear.Worn.ContainsValue(id);

        /// <summary>
        /// The big thing this adventurer saves for, if any: prestige regalia from a city shop (5,000+ coins) or a rare
        /// that would beat what they wear. Only something within reach (about four times their coins, plus a bit), and the
        /// cheapest of those first, so it's a goal they can finish.
        /// </summary>
        public string Dream(Adventurer a, out long price)
        {
            price = 0;
            if (a.Ironman || a.IsHuman) return null;
            long reach = a.Coins * 4 + 3000;
            string best = null; long bestPrice = long.MaxValue;
            string prize = null; long prizePrice = 0;
            foreach (var d in Db.Items.Values)
            {
                if (d.Category != "cosmetic" || Owns(a, d.Id)) continue;
                if (Db.IsPrize(d.Id))
                {
                    // a wheel prize someone's selling: the vain and the well-off want it (the asking price, never more than they have)
                    var ask = _s.Exchange.OrdersFor(d.Id, false).Where(o => o.Owner != a.Id).OrderBy(o => o.Price).FirstOrDefault();
                    if (ask == null || !Db.ExchangeLocations.Any(a.KnownLocations.Contains)) continue;
                    bool vain = a.Ambition.Kind == AmbitionKind.Fashion || a.Ambition.Kind == AmbitionKind.Wealth || a.P.Spending > 0.6f;
                    if (!vain && Noise(a.Id, "prize:" + d.Id, 0) > 0.5f) continue;
                    // the finest one they can pay for now; failing that, the cheapest one worth saving up for
                    bool now = ask.Price * 2 <= a.Coins, had = prize != null && prizePrice * 2 <= a.Coins;   // with coins to spare
                    if (ask.Price <= reach && (prize == null || now && (!had || ask.Price > prizePrice) || !now && !had && ask.Price < prizePrice)) { prize = d.Id; prizePrice = ask.Price; }
                    continue;
                }
                if (d.Value < 5000 || !Db.ShopsSelling.ContainsKey(d.Id)) continue;
                if (d.Value <= reach && d.Value < bestPrice) { best = d.Id; bestPrice = d.Value; }
            }
            if (Like(a, "combat") > 0.35f && Db.ExchangeLocations.Any(a.KnownLocations.Contains))
            {
                _rareGear ??= Db.Monsters.Values.SelectMany(m => m.Rare).Select(r => r.Item).Distinct()
                                 .Where(id => Db.Item(id) is ItemDef d && d.Tradeable && d.Slot != EquipSlot.None && d.Slot != EquipSlot.Ammo).ToList();
                foreach (var id in _rareGear)
                {
                    var d = Db.Item(id);
                    if (Owns(a, id) || !GameRules.CanEquip(Db, a, d)) continue;
                    if (d.Slot == EquipSlot.Weapon && d.WeaponStyle != a.PreferredStyle) continue;
                    if (GearScore(d, a.PreferredStyle) - GearScore(a.Gear.Def(Db, d.Slot), a.PreferredStyle) < 4) continue;
                    long p = _s.Exchange.FairValue(id);
                    if (p >= 3000 && p <= reach && p < bestPrice) { best = id; bestPrice = p; }
                }
            }
            // a wheel prize they want beats regalia or gear that costs less (the vain and the rich want to be seen in it)
            if (prize != null && (best == null || prizePrice >= bestPrice)) { best = prize; bestPrice = prizePrice; }
            if (best != null) price = bestPrice;
            return best;
        }

        public static int GearScore(ItemDef d, CombatStyle style)
        {
            if (d == null) return 0;
            int off = style == CombatStyle.Ranged ? d.RangedBonus * 2 + d.RangedStrength + d.AmmoRecoverPct / 4 : style == CombatStyle.Magic ? d.MagicBonus * 2 + (string.IsNullOrEmpty(d.ProvidesRune) ? 0 : 16) : d.AttackBonus + d.StrengthBonus;
            return off + (d.DefMelee + d.DefRanged) / 2;
        }

        /// <summary>Best affordable upgrade for any slot. Returns the source ("shop:x", "exchange", "craft:recipe") or null.</summary>
        public string FindUpgrade(Adventurer a, out string item, out int cost)
        {
            item = null; cost = 0;
            var style = a.PreferredStyle == CombatStyle.None ? CombatStyle.Melee : a.PreferredStyle;
            long budget = (long)(a.Coins * (0.3f + 0.6f * a.P.Spending));
            string bestSrc = null; float bestGain = 0;
            foreach (var d in Db.Items.Values)
            {
                if (d.Slot == EquipSlot.None || d.Slot == EquipSlot.Ammo || d.Category == "tool" || d.Category == "cosmetic") continue;
                if (d.Slot == EquipSlot.Weapon && d.WeaponStyle != style) continue;
                if (!GameRules.CanEquip(Db, a, d)) continue;
                var cur = a.Gear.Def(Db, d.Slot);
                int gain = GearScore(d, style) - GearScore(cur, style);
                if (gain <= 2) continue;
                if (a.Inv.Has(d.Id) || a.Bank.Has(d.Id)) { if (gain > bestGain) { bestGain = gain; item = d.Id; bestSrc = "owned"; cost = 0; } continue; }
                int price; string src;
                var shop = _s.Shops.CheapestSelling(d.Id, out int sp);
                int ex = !a.Ironman && Db.ExchangeLocations.Any(a.KnownLocations.Contains) && _s.Exchange.BestAsk(d.Id) != null ? _s.Exchange.BestAsk(d.Id).Price : int.MaxValue;
                if (shop != null && sp <= ex) { price = sp; src = "shop"; } else if (ex < int.MaxValue) { price = ex; src = "exchange"; } else continue;
                if (price > budget) continue;
                float value = gain / (float)Math.Max(1, Math.Sqrt(price));
                if (value > bestGain) { bestGain = value; item = d.Id; bestSrc = src; cost = price; }
            }
            return bestSrc;
        }
    }

    static class AdventurerEventExt
    {
        public static void Publish(this Adventurer a, Simulation s, SimEventType t) =>
            s.Publish(new SimEvent { Type = t, Actor = a.Id, World = a.World, Location = a.Location });
    }
}
