using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Social
{
    /// <summary>
    /// Deeper friendships, built only from what really happens:
    /// - shared history (raids, dungeons, quests and goals done together),
    /// - outings that turn friends into regulars,
    /// - gifts of real surplus and remembering who helped them,
    /// - shared goals (pacts and races) the AI really trains for,
    /// - rivalries over a skill or a monster's kill count,
    /// - their own plans, which can come before your invitation.
    /// Companions stay independent: every yes or no comes from their own state and personality.
    /// </summary>
    public class BondSystem
    {
        public const int RegularOutings = 3;     // outings that make someone one of your regulars
        public const int MemoriesKept = 6;
        const long PactDays = 7;
        readonly Simulation _s;
        int _humanWorld;          // the world the human was last seen in (0: offline)
        long _welcomeAt;          // when a friend greets the human who just came online

        public BondSystem(Simulation s) { _s = s; }

        Content.ContentDb Db => _s.Db;
        string Skill(string s) => Db.Skills.TryGetValue(s ?? "", out var d) ? d.Name : s;
        string SkillLow(string s) => Skill(s).ToLowerInvariant();
        Adventurer ById(int id) => _s.ById.TryGetValue(id, out var x) ? x : null;
        long Delay(Adventurer a, int min, int max) => _s.Rng.Range(min, max) + (long)((1 - a.Chat.Talkativeness) * 15);
        void Pm(Adventurer ai, Adventurer h, string text, long delay = 5) => _s.Chat.Post(ai, ChatChannel.Private, text, delay, h.Id);

        // ===================== shared history =====================
        /// <summary>Both remember it. <paramref name="text"/> reads after "we".</summary>
        public void Remember(Adventurer a, Adventurer b, string key, string text)
        {
            if (a == null || b == null || a == b) return;
            Add(a.Rel(b.Id)); Add(b.Rel(a.Id));
            void Add(Relation r)
            {
                r.Memories.RemoveAll(m => m.Key == key);
                r.Memories.Add(new SharedMemory { Tick = _s.Tick, Key = key, Text = text });
                if (r.Memories.Count > MemoriesKept) r.Memories.RemoveAt(0);
                r.LastShared = text;
            }
        }

        public SharedMemory Memory(Adventurer a, Adventurer b, bool newest = false)
        {
            var m = a.Rel(b.Id).Memories;
            return m.Count == 0 ? null : newest ? m[m.Count - 1] : m[_s.Rng.Range(0, m.Count)];
        }

        /// <summary>Party members online beside <paramref name="a"/> (same world and place).</summary>
        IEnumerable<Adventurer> Beside(Adventurer a, string loc)
        {
            var p = _s.Groups.PartyOf(a);
            if (p == null) return Enumerable.Empty<Adventurer>();
            return _s.Groups.Members(p).Where(m => m != a && m.Online && m.World == a.World && m.Location == (loc ?? a.Location));
        }

        void RememberWithParty(Adventurer a, string loc, string key, string text)
        {
            var with = Beside(a, loc).ToList();
            foreach (var m in with) Remember(a, m, key, text);
            for (int i = 0; i < with.Count; i++) for (int j = i + 1; j < with.Count; j++) Remember(with[i], with[j], key, text);
        }

        public bool IsRegular(Adventurer a, Adventurer b) => a.Rel(b.Id).Outings >= RegularOutings;

        // ===================== events =====================
        public void OnEvent(SimEvent e)
        {
            var a = e.Actor >= 0 ? ById(e.Actor) : null;
            if (a == null) return;
            switch (e.Type)
            {
                case SimEventType.RaidCleared:
                    RememberWithParty(a, e.Location, "raid:" + e.Location, $"took down the {Db.Monsters[e.Monster].Name} together");
                    break;
                case SimEventType.DungeonCleared:
                    RememberWithParty(a, e.Location, "delve:" + e.Item, $"cleared the {(Db.Nodes.TryGetValue(e.Item ?? "", out var n) ? n.Name : "dungeon")} together");
                    break;
                case SimEventType.QuestCompleted:
                    if (Db.Quests.TryGetValue(e.Quest ?? "", out var q)) RememberWithParty(a, a.Location, "quest:" + q.Id, $"finished {q.Name} together");
                    break;
                case SimEventType.MonsterKilled:
                    if (a.PartyId > 0 && Db.Monsters.TryGetValue(e.Monster ?? "", out var md) && md.Hitpoints >= 60 && e.Value % 10 == 1)
                        RememberWithParty(a, e.Location, "kill:" + md.Id, $"fought {md.Name}s together");
                    RivalKills(a, e);
                    break;
                case SimEventType.LevelUp:
                    PactProgress(a, e);
                    RivalLevels(a, e);
                    if (a.IsHuman) MaybeChallenge(a, e);
                    break;
                case SimEventType.GoalCompleted:
                    if (!a.IsHuman && a.LaterFor != 0) ComeBack(a);
                    break;
            }
        }

        // ===================== every minute =====================
        public void Minute()
        {
            var h = _s.Human;
            int world = h != null && h.Online ? h.World : 0;
            if (world != _humanWorld) { _humanWorld = world; if (world != 0) _welcomeAt = _s.Tick + _s.Rng.Range(1, 3) * Simulation.TicksPerMinute; }
            if (_welcomeAt > 0 && _s.Tick >= _welcomeAt) { _welcomeAt = 0; Welcome(); }
            if (_s.Tick % (Simulation.TicksPerMinute * 10) == 0) { Together(10); Gifts(); }
            if (_s.Tick % Simulation.TicksPerHour == 0) ExpirePacts();
        }

        // ===================== proactive invitations =====================
        /// <summary>The human just came online: the friend who most wants to play reaches out, with a real offer.</summary>
        void Welcome()
        {
            var h = _s.Human;
            if (h == null || !h.Online) return;
            var friend = _s.OnlineIn(h.World).Where(o => !o.IsHuman && (o.PartyId == 0 || o.PartyId == h.PartyId) && !Raids.Committed(_s, o))
                .Where(o => { var r = o.Rel(h.Id); return !r.Rival && !r.Ignored && (r.Friend || r.Affinity > 0.35f || r.Outings >= RegularOutings); })
                .OrderByDescending(o =>
                {
                    var r = o.Rel(h.Id);
                    return r.Affinity + Math.Min(5, r.Outings) * 0.15f + (ActivePact(o)?.B == h.Id ? 1f : 0f) + o.P.Sociability * 0.5f + _s.Rng.Value() * 0.5f;
                }).FirstOrDefault();
            if (friend == null) return;
            var rel = friend.Rel(h.Id);
            rel.LastTick = _s.Tick;
            string where = Db.LocName(friend.Location);
            var pact = ActivePact(friend);
            if (pact != null && pact.B == h.Id)
            {
                int mine = friend.Skills.Level(pact.Skill), yours = h.Skills.Level(pact.Skill);
                Pm(friend, h, pact.Race ? $"you're on! {SkillLow(pact.Skill)} race: I'm {mine}, you're {yours}. first to {pact.Target}"
                                        : $"hey! I'm {mine} {SkillLow(pact.Skill)} now, you're {yours}. train together? I'm at {where}");
                if (!pact.Race) _s.Chat.Propose(friend, h.Id, ChatChannel.Private, "train", pact.Skill);
                return;
            }
            if (rel.RivalSkill != null && _s.Rng.Chance(0.5))
            {
                Pm(friend, h, $"back for more? {SkillLow(rel.RivalSkill)}: me {friend.Skills.Level(rel.RivalSkill)}, you {h.Skills.Level(rel.RivalSkill)}");
                return;
            }
            if (friend.Current != null && friend.Current.Kind == GoalKind.Raid && Db.Locations.ContainsKey(friend.Current.Item ?? ""))
            {
                Pm(friend, h, $"hey! thinking of raiding {Db.LocName(friend.Current.Item)}, want in?");
                _s.Chat.Propose(friend, h.Id, ChatChannel.Private, "raid", friend.Current.Item);
                return;
            }
            if (rel.Outings >= RegularOutings)
            {
                Pm(friend, h, $"hey {h.Name}! the usual? I'm at {where}");
                _s.Chat.Propose(friend, h.Id, ChatChannel.Private, "party", null);
                return;
            }
            if (friend.Current?.Kind == GoalKind.ReachLevel && h.Skills.Level(friend.Current.Skill) > 1)
            {
                Pm(friend, h, $"hey! want to train {SkillLow(friend.Current.Skill)} together? I'm at {where}");
                _s.Chat.Propose(friend, h.Id, ChatChannel.Private, "train", friend.Current.Skill);
                return;
            }
            var mem = Memory(friend, h);
            if (mem != null) { Pm(friend, h, $"hey, you're on! still thinking about when we {mem.Text}"); return; }
            Pm(friend, h, "hey, you're on! want to team up?");
            _s.Chat.Propose(friend, h.Id, ChatChannel.Private, "party", null);
        }

        /// <summary>"Ask me again after": the goal is done, so they get back to you as they said.</summary>
        void ComeBack(Adventurer a)
        {
            var who = ById(a.LaterFor);
            bool due = a.LaterUntil > _s.Tick;
            a.LaterFor = 0; a.LaterUntil = 0;
            if (!due || who == null || !who.IsHuman || !who.Online || who.World != a.World || a.PartyId > 0) return;
            Pm(a, who, $"done! {a.Goals.LastOrDefault()?.Describe(Db).ToLowerInvariant() ?? "finished what I was doing"}. still want to team up?", Delay(a, 5, 20));
            _s.Chat.Propose(a, who.Id, ChatChannel.Private, "party", null);
        }

        // ===================== their own plans =====================
        /// <summary>
        /// Something they've already committed to that comes before a new invitation: a promise to someone else, a meet-up,
        /// or a goal they're about to finish (they'll get back to you after). <paramref name="line"/> is what they say.
        /// </summary>
        public bool Obligation(Adventurer ai, Adventurer asker, out string line)
        {
            line = null;
            if (ai.IsHuman) return false;
            var pact = ActivePact(ai);
            if (pact != null && pact.B != asker.Id && ai.Current != null && ai.Current.Kind == GoalKind.ReachLevel && ai.Current.Skill == pact.Skill)
            {
                var partner = ById(pact.B);
                line = $"promised {partner?.Name ?? "a friend"} we'd get {SkillLow(pact.Skill)} to {pact.Target}, sorry";
                return true;
            }
            if (ai.PendingMeetWith != 0 && ai.PendingMeetWith != asker.Id && ai.PendingMeetLocation != null)
            {
                line = $"on my way to meet {ById(ai.PendingMeetWith)?.Name ?? "someone"}, sorry";
                return true;
            }
            var g = ai.Current;
            if (g == null || !_s.Rng.Chance(0.3 + ai.P.Persistence * 0.6)) return false;
            if (g.Kind == GoalKind.ReachLevel && g.Target - ai.Skills.Level(g.Skill) == 1 && g.Target % 5 == 0)
                line = $"almost {g.Target} {SkillLow(g.Skill)}, ask me again after?";
            else if (g.Kind == GoalKind.KillMonster && Db.Monsters.TryGetValue(g.Monster ?? "", out var md)
                     && (ai.KillCounts.TryGetValue(g.Monster, out var k) ? k : 0) >= g.Target * 0.8)
                line = $"a few more {md.Name.ToLowerInvariant()}s for my goal, after that?";
            if (line == null) return false;
            if (asker.IsHuman) { ai.LaterFor = asker.Id; ai.LaterUntil = _s.Tick + Simulation.TicksPerHour * 2; }
            return true;
        }

        // ===================== outings and regulars =====================
        /// <summary>Time side by side (in a party at the same place, or friends at the same activity) adds up into outings.</summary>
        public void Together(int minutes)
        {
            var seen = new HashSet<long>();
            foreach (var p in _s.State.Parties)
            {
                var here = _s.Groups.Members(p).Where(m => m.Online).ToList();
                for (int i = 0; i < here.Count; i++)
                    for (int j = i + 1; j < here.Count; j++)
                        if (here[i].World == here[j].World && here[i].Location == here[j].Location) Accrue(here[i], here[j], minutes, seen);
            }
            foreach (var g in _s.State.Adventurers.Where(x => x.Online && x.Action.ActivityId != null).GroupBy(x => x.World + "|" + x.Action.ActivityId))
            {
                var list = g.ToList();
                if (list.Count < 2 || list.Count > 40) continue;
                var ids = new HashSet<int>(list.Select(x => x.Id));
                foreach (var a in list)
                    foreach (var r in a.Relations.Values)
                        if (r.Friend && r.Other > a.Id && ids.Contains(r.Other)) Accrue(a, _s.ById[r.Other], minutes, seen);
            }
        }

        void Accrue(Adventurer a, Adventurer b, int minutes, HashSet<long> seen)
        {
            long key = ((long)Math.Min(a.Id, b.Id) << 32) | (uint)Math.Max(a.Id, b.Id);
            if (!seen.Add(key)) return;
            var ra = a.Rel(b.Id); var rb = b.Rel(a.Id);
            ra.TogetherMinutes += minutes; rb.TogetherMinutes = ra.TogetherMinutes;
            if (ra.TogetherMinutes < 20 || ra.LastOutingTick > 0 && _s.Tick - ra.LastOutingTick < Simulation.TicksPerHour * 3) return;
            ra.Outings++; rb.Outings = ra.Outings;
            ra.TogetherMinutes = rb.TogetherMinutes = 0;
            ra.LastOutingTick = rb.LastOutingTick = _s.Tick;
            _s.Social.Interact(a, b, 0.05f, "");
            if (ra.Outings != RegularOutings) return;
            a.Milestone(_s.Tick, $"{b.Name} became one of my regulars");
            b.Milestone(_s.Tick, $"{a.Name} became one of my regulars");
            var ai = a.IsHuman ? b : b.IsHuman ? a : null;
            var h = ai == a ? b : a;
            if (ai != null && h.Online && ai.Online) Pm(ai, h, ChatStyler.Pick(_s.Rng, new[] { "we should make this a regular thing :)", "good team, us. same again next time?", "fun as always. you're one of my regulars now" }), 20);
        }

        // ===================== gifts and favours =====================
        /// <summary>
        /// A friend standing with you sometimes hands over something they really have spare and you could use right now:
        /// food while you fight, materials for what you're making. More often if you've helped them before.
        /// </summary>
        void Gifts()
        {
            var h = _s.Human;
            if (h == null || !h.Online) return;
            foreach (var ai in _s.State.Adventurers.Where(o => o.Online && !o.IsHuman && o.World == h.World && o.Location == h.Location).ToList())
            {
                var rel = ai.Rel(h.Id);
                if (!(rel.Friend || rel.Affinity > 0.4f) || rel.Ignored || _s.Tick - rel.LastGiftTick < Simulation.TicksPerDay) continue;
                bool owes = rel.GotValue > rel.GaveValue;
                double chance = 0.02 + ai.P.Generosity * 0.06 + (owes ? 0.08 : 0) + (rel.Outings >= RegularOutings ? 0.02 : 0);
                if (!_s.Rng.Chance(chance)) continue;
                if (!SpareFor(ai, h, out var item, out int qty)) continue;
                int got = h.Inv.Add(Db, item, qty);
                if (got <= 0) continue;
                ai.Inv.Remove(item, got);
                long value = (long)_s.Exchange.Guide(item) * got;
                rel.GaveValue += value; rel.LastGiftTick = _s.Tick;
                var back = h.Rel(ai.Id); back.GotValue += value; back.GotItem = item;
                ai.Log(_s.Tick, $"Gave {got} {Db.ItemName(item)} to {h.Name}");
                _s.Social.Interact(ai, h, 0.06f, "");
                _s.Chat.System($"{ai.Name} gave you {got} {Db.ItemName(item)}.", h.World);
                Pm(ai, h, owes ? $"you helped me out before, have some {Db.ItemName(item).ToLowerInvariant()}" : $"had some spare {Db.ItemName(item).ToLowerInvariant()}, take these", 4);
                return;   // one gift at a time
            }
        }

        /// <summary>What <paramref name="ai"/> can really spare that the human needs for what they're doing now.</summary>
        bool SpareFor(Adventurer ai, Adventurer h, out string item, out int qty)
        {
            item = null; qty = 0;
            var keep = _s.Brain.KeepList(ai);
            bool aiFights = ai.Action.Kind == ActionKind.Fight || ai.Current != null && (ai.Current.Kind == GoalKind.CombatLevel || ai.Current.Kind == GoalKind.Raid);
            if (h.Action.Kind == ActionKind.Fight && GameRules.FoodCount(Db, h.Inv) < 5)
            {
                var food = ai.Inv.Slots.Where(s => (Db.Item(s.Id)?.Heal ?? 0) > 0).OrderByDescending(s => s.Qty).FirstOrDefault();
                if (food != null && food.Qty - (aiFights ? 12 : 0) >= 3) { item = food.Id; qty = Math.Min(5, food.Qty - (aiFights ? 12 : 0)); }
            }
            else if (h.Action.Kind == ActionKind.Craft && Db.Recipes.TryGetValue(h.Action.Target ?? "", out var rc))
            {
                foreach (var input in rc.Inputs)
                {
                    int spare = ai.Inv.Count(input.Item);
                    if (spare < input.Qty * 3 || keep.Contains(input.Item)) continue;
                    item = input.Item; qty = Math.Min(spare, input.Qty * 10);
                    break;
                }
            }
            if (item == null) return false;
            long cap = Math.Max(500, ai.Coins / 20);
            int each = Math.Max(1, _s.Exchange.Guide(item));
            qty = (int)Math.Min(qty, cap / each);
            return qty > 0;
        }

        /// <summary>The human hands an AI something, face to face. They remember it, and it makes them readier to help back.</summary>
        public bool HumanGives(Adventurer h, Adventurer ai, string item, int qty, out string msg)
        {
            msg = null;
            if (ai == null || ai.IsHuman || item == null || item == "coins") { msg = "You can only hand over items."; return false; }
            if (!ai.Online || ai.World != h.World || ai.Location != h.Location) { msg = $"You need to be with {ai.Name} to hand things over."; return false; }
            int have = h.Inv.Count(item);
            if (have <= 0) { msg = $"You don't have any {Db.ItemName(item)} in your pack."; return false; }
            qty = Math.Min(have, qty > 0 ? qty : (Db.Item(item)?.Stackable ?? false) ? Math.Min(have, 5) : 1);
            int got = ai.Inv.Add(Db, item, qty);
            if (got <= 0) { msg = $"{ai.Name}'s pack is full."; return false; }
            h.Inv.Remove(item, got);
            long value = (long)_s.Exchange.Guide(item) * got;
            var rel = ai.Rel(h.Id); rel.GotValue += value; rel.GotItem = item;
            h.Rel(ai.Id).GaveValue += value;
            ai.Log(_s.Tick, $"Got {got} {Db.ItemName(item)} from {h.Name}");
            _s.Social.Interact(ai, h, 0.05f + Math.Min(0.25f, value / 2000f), $"shared {Db.ItemName(item).ToLowerInvariant()}");
            bool food = (Db.Item(item)?.Heal ?? 0) > 0;
            bool needed = food ? GameRules.FoodCount(Db, ai.Inv) - got < 4 && (ai.Action.Kind == ActionKind.Fight || ai.Current?.Kind == GoalKind.CombatLevel)
                               : ai.PlanText.Contains(Db.ItemName(item));
            Pm(ai, h, needed ? ChatStyler.Pick(_s.Rng, new[] { "you're a lifesaver, I was running low", "oh nice, I actually needed these. ty!", "perfect timing, thanks!" })
                             : ChatStyler.Pick(_s.Rng, new[] { "aw thanks!", "ty! I owe you one", "that's kind, thanks" }), 3);
            msg = $"You gave {ai.Name} {got} {Db.ItemName(item)}.";
            return true;
        }

        // ===================== shared goals =====================
        public Pact ActivePact(Adventurer a) => _s.State.Pacts.FirstOrDefault(p => p.Outcome == "" && (p.A == a.Id || p.B == a.Id));

        /// <summary>"Let's both get mining to 40" / "race you to 50 fishing". The AI says yes only if it suits them, and then really trains.</summary>
        public string AskPact(Adventurer ai, Adventurer h, string skill, int target, bool race, bool direct, bool theyAsked = false)
        {
            var rel = ai.Rel(h.Id);
            int mine = ai.Skills.Level(skill), yours = h.Skills.Level(skill);
            string sk = SkillLow(skill);
            var cur = ActivePact(ai);
            if (cur != null)
            {
                if (cur.B == h.Id) return $"we've already got our {SkillLow(cur.Skill)} thing going, I'm {ai.Skills.Level(cur.Skill)}/{cur.Target}";
                return direct ? $"already promised {ById(cur.B)?.Name ?? "someone"} we'd do {SkillLow(cur.Skill)} to {cur.Target}, after that?" : null;
            }
            if (target < 2 || target > 99) return direct ? "to what level?" : null;
            if (mine >= target) return race ? $"I'm already {mine} {sk}, you'd lose lol" : $"I'm already {mine} {sk}. pick a higher one?";
            if (target - mine > 15) return direct ? $"that's way too far for me rn, I'm only {mine} {sk}" : null;
            if (rel.Rival && !race) return direct ? "no thanks" : null;
            float want = race ? ai.P.Competitiveness * 0.8f + (rel.Rival ? 0.4f : 0f) + rel.Affinity * 0.3f
                              : ai.P.Cooperation * 0.5f + ai.P.Sociability * 0.3f + rel.Affinity * 0.6f + (rel.Friend ? 0.3f : 0f) + Math.Min(0.3f, rel.Outings * 0.06f);
            want += Like(ai, skill) * 0.3f;
            if (!theyAsked && want + _s.Rng.Value() * 0.3f < 0.55f)
                return direct ? ChatStyler.Pick(_s.Rng, new[] { $"nah, not feeling {sk} rn", "doing my own thing atm, sorry", $"{sk}'s not really my thing" }) : null;
            var p = new Pact { Id = _s.State.NextPactId++, A = ai.Id, B = h.Id, Skill = skill, Target = target, Race = race, Tick = _s.Tick };
            _s.State.Pacts.Add(p);
            if (race) { ai.Rel(h.Id).RivalSkill = skill; h.Rel(ai.Id).RivalSkill = skill; ai.Rel(h.Id).RivalLead = h.Rel(ai.Id).RivalLead = 0; }
            CommitTo(ai, p, h);
            _s.Social.Interact(ai, h, 0.08f, "");
            return race ? $"you're on! I'm {mine}, you're {yours}. first to {target} {sk}" : $"deal! I'm {mine} {sk}, let's both get {target}";
        }

        float Like(Adventurer a, string key) => a.Likes.TryGetValue(key, out var v) ? v : 0.2f;

        /// <summary>Make the pact their current goal (unless a raid or match is under way: then it comes next).</summary>
        void CommitTo(Adventurer ai, Pact p, Adventurer h)
        {
            var g = PactGoal(ai, p);
            if (g == null) return;
            ai.Log(_s.Tick, p.Race ? $"Racing {h.Name} to {p.Target} {Skill(p.Skill)}" : $"Agreed with {h.Name} to get {Skill(p.Skill)} to {p.Target}");
            if (Raids.Committed(_s, ai) || _s.Clash.InMatch(ai)) return;
            ai.Current = g; ai.GoalStartedTick = _s.Tick;
            if (!ai.Goals.Contains(g)) { ai.Goals.Add(g); if (ai.Goals.Count > 8) ai.Goals.RemoveAt(0); }
        }

        public Goal PactGoal(Adventurer ai, Pact p)
        {
            if (ai.Skills.Level(p.Skill) >= p.Target) return null;
            var who = ById(p.B);
            return ai.Goals.FirstOrDefault(g => g.Kind == GoalKind.ReachLevel && g.Skill == p.Skill && g.Target == p.Target)
                ?? new Goal { Kind = GoalKind.ReachLevel, Skill = p.Skill, Target = p.Target, CreatedTick = _s.Tick, Reason = (p.Race ? "racing " : "promised ") + (who?.Name ?? "a friend") };
        }

        void PactProgress(Adventurer a, SimEvent e)
        {
            foreach (var p in _s.State.Pacts.Where(p => p.Outcome == "" && p.Skill == e.Skill && (p.A == a.Id || p.B == a.Id)).ToList())
            {
                var ai = ById(p.A); var other = ById(p.B);
                if (ai == null || other == null) { p.Outcome = "dropped"; continue; }
                bool talk = other.IsHuman && other.Online && ai.Online;
                string sk = SkillLow(p.Skill);
                int lvAi = ai.Skills.Level(p.Skill), lvOther = other.Skills.Level(p.Skill);
                if (p.Race)
                {
                    if (e.Level < p.Target) { if (a == ai && talk && _s.Rng.Chance(0.3)) Pm(ai, other, $"{lvAi} {sk}. you're on {lvOther}, better hurry", Delay(ai, 4, 20)); continue; }
                    p.Winner = a.Id; p.Outcome = "done"; p.EndTick = _s.Tick;
                    Remember(ai, other, "race:" + p.Skill + p.Target, $"raced to {p.Target} {sk}");
                    ai.Milestone(_s.Tick, a == ai ? $"Beat {other.Name} to {p.Target} {Skill(p.Skill)}" : $"Lost a race to {p.Target} {Skill(p.Skill)} to {other.Name}");
                    if (talk) Pm(ai, other, a == ai ? $"{p.Target} {sk}! I win :P gg" : ChatStyler.Pick(_s.Rng, new[] { "gz, you got there first. well played", $"ugh, gg. I'm only {lvAi}", "you win this one. rematch some time?" }), Delay(ai, 3, 15));
                    _s.Social.Interact(ai, other, 0.12f, "");
                    continue;
                }
                if (lvAi >= p.Target && lvOther >= p.Target)
                {
                    p.Outcome = "done"; p.EndTick = _s.Tick;
                    Remember(ai, other, "pact:" + p.Skill + p.Target, $"got {sk} to {p.Target} together");
                    ai.Milestone(_s.Tick, $"Got {Skill(p.Skill)} to {p.Target} with {other.Name}");
                    _s.Social.Interact(ai, other, 0.2f, "");
                    if (talk) Pm(ai, other, $"we both made {p.Target} {sk}! :D", Delay(ai, 3, 15));
                }
                else if (e.Level >= p.Target)
                {
                    if (talk) Pm(ai, other, a == ai ? $"made {p.Target} {sk}! how close are you?" : $"gz! I'm {lvAi}, catching up", Delay(ai, 3, 15));
                }
                else if (a == ai && talk && _s.Rng.Chance(0.3)) Pm(ai, other, $"{lvAi} {sk} now, {p.Target - lvAi} to go. you?", Delay(ai, 4, 20));
            }
        }

        void ExpirePacts()
        {
            foreach (var p in _s.State.Pacts.Where(p => p.Outcome == "" && _s.Tick - p.Tick > PactDays * Simulation.TicksPerDay))
            {
                p.Outcome = "dropped"; p.EndTick = _s.Tick;
                var ai = ById(p.A); var other = ById(p.B);
                ai?.Log(_s.Tick, $"Let our {Skill(p.Skill)} pact with {other?.Name} go (a week went by)");
                if (ai != null && other != null && other.IsHuman && other.Online && ai.Online)
                    Pm(ai, other, $"gonna call our {SkillLow(p.Skill)} thing off for now, it's been a week. another time?", 5);
            }
            _s.State.Pacts.RemoveAll(p => p.Outcome != "" && _s.Tick - p.EndTick > 30L * Simulation.TicksPerDay);
        }

        // ===================== rivalries =====================
        /// <summary>A competitive adventurer at your level in a skill notices, and challenges you to a race.</summary>
        void MaybeChallenge(Adventurer h, SimEvent e)
        {
            if (e.Level < 15 || e.Level % 5 != 0 || !h.Online || !Db.Skills.ContainsKey(e.Skill ?? "")) return;
            var ai = _s.OnlineIn(h.World).Where(o => !o.IsHuman && o.P.Competitiveness > 0.6f && Math.Abs(o.Skills.Level(e.Skill) - e.Level) <= 1)
                .Where(o => { var r = o.Rel(h.Id); return r.Interactions >= 2 && r.RivalSkill == null && !r.Ignored && ActivePact(o) == null; })
                .OrderByDescending(o => o.P.Competitiveness + _s.Rng.Value()).FirstOrDefault();
            if (ai == null || !_s.Rng.Chance(0.35)) return;
            int target = Math.Min(99, (e.Level / 10 + 1) * 10);
            ai.Rel(h.Id).RivalSkill = e.Skill; h.Rel(ai.Id).RivalSkill = e.Skill;
            ai.Milestone(_s.Tick, $"Started a {Skill(e.Skill)} rivalry with {h.Name}");
            Pm(ai, h, $"saw you hit {e.Level} {SkillLow(e.Skill)}. I'm {ai.Skills.Level(e.Skill)}. race you to {target}?", Delay(ai, 10, 40));
            _s.Chat.Propose(ai, h.Id, ChatChannel.Private, "race", e.Skill + ":" + target);
        }

        void RivalLevels(Adventurer a, SimEvent e)
        {
            foreach (var r in a.Relations.Values.Where(r => r.RivalSkill == e.Skill).ToList())
            {
                var o = ById(r.Other);
                if (o == null) continue;
                int lead = Math.Sign(a.Skills.Level(e.Skill) - o.Skills.Level(e.Skill));
                int was = r.RivalLead;
                r.RivalLead = lead; o.Rel(a.Id).RivalLead = -lead;
                if (lead <= 0 || was > 0) continue;   // only overtaking is news
                a.Milestone(_s.Tick, $"Overtook {o.Name} in {Skill(e.Skill)}");
                var h = a.IsHuman ? a : o.IsHuman ? o : null;
                if (h == null) continue;
                var ai = h == a ? o : a;
                if (!ai.Online || !h.Online || ai.World != h.World) continue;
                Pm(ai, h, ai == a ? ChatStyler.Pick(_s.Rng, new[] { $"{e.Level} {SkillLow(e.Skill)}, passed you ;)", $"look who's ahead in {SkillLow(e.Skill)} now", $"{e.Level} {SkillLow(e.Skill)}. catch me if you can" })
                                 : ChatStyler.Pick(_s.Rng, new[] { $"ugh, you passed me in {SkillLow(e.Skill)}. not for long", $"gz... I'll get you back in {SkillLow(e.Skill)}", "ok that's it, I'm grinding tonight" }), Delay(ai, 5, 25));
            }
        }

        void RivalKills(Adventurer a, SimEvent e)
        {
            if (e.Monster == null) return;
            int kc = (int)e.Value;
            if (a.IsHuman && kc >= 10 && kc % 25 == 0)
            {
                // someone hunting the same monster as hard as you takes notice
                var ai = _s.OnlineIn(a.World).Where(o => !o.IsHuman && o.P.Competitiveness > 0.6f && o.KillCounts.TryGetValue(e.Monster, out var k) && Math.Abs(k - kc) <= Math.Max(10, kc / 4))
                    .FirstOrDefault(o => { var r = o.Rel(a.Id); return r.Interactions >= 2 && r.RivalMonster == null && !r.Ignored; });
                if (ai != null && _s.Rng.Chance(0.35))
                {
                    ai.Rel(a.Id).RivalMonster = e.Monster; a.Rel(ai.Id).RivalMonster = e.Monster;
                    ai.Milestone(_s.Tick, $"Started a {Db.Monsters[e.Monster].Name} kill-count rivalry with {a.Name}");
                    Pm(ai, a, $"{kc} {Db.Monsters[e.Monster].Name} kills? I'm on {ai.KillCounts[e.Monster]}. bet I stay ahead", Delay(ai, 10, 40));
                }
            }
            foreach (var r in a.Relations.Values.Where(r => r.RivalMonster == e.Monster).ToList())
            {
                var o = ById(r.Other);
                if (o == null) continue;
                int theirs = o.KillCounts.TryGetValue(e.Monster, out var k2) ? k2 : 0;
                if (kc != theirs + 1) continue;   // only the kill that takes the lead
                a.Milestone(_s.Tick, $"Passed {o.Name}'s {Db.Monsters[e.Monster].Name} kill count");
                var h = a.IsHuman ? a : o.IsHuman ? o : null;
                if (h == null) continue;
                var ai = h == a ? o : a;
                if (ai.Online && h.Online && ai.World == h.World)
                    Pm(ai, h, ai == a ? $"{kc} {Db.Monsters[e.Monster].Name} kills, one up on you ;)" : $"you passed my {Db.Monsters[e.Monster].Name} kc?! not having that", Delay(ai, 5, 25));
            }
        }

        // ===================== goals for the planner =====================
        /// <summary>Promises, rivalries and regular friends become goal candidates (Brain.ChooseGoal scores them with everything else).</summary>
        public void GoalIdeas(Adventurer a, Action<Goal, float, string> add)
        {
            var pact = ActivePact(a);
            if (pact != null && pact.A == a.Id)
            {
                var g = PactGoal(a, pact);
                if (g != null) add(g, 2.4f + a.P.Persistence * 0.8f + a.Rel(pact.B).Affinity * 0.5f, $"keeping a promise to {ById(pact.B)?.Name}");
            }
            foreach (var r in a.Relations.Values)
            {
                var o = ById(r.Other);
                if (o == null) continue;
                if (r.RivalSkill != null && Db.Skills.ContainsKey(r.RivalSkill))
                {
                    int mine = a.Skills.Level(r.RivalSkill), theirs = o.Skills.Level(r.RivalSkill);
                    if (theirs >= mine && mine < 99)
                        add(new Goal { Kind = GoalKind.ReachLevel, Skill = r.RivalSkill, Target = Math.Min(99, Math.Min(theirs + 1, mine + 5)) },
                            0.8f + a.P.Competitiveness * 1.4f, $"catching up with {o.Name}");
                }
                if (r.RivalMonster != null && Db.Monsters.TryGetValue(r.RivalMonster, out var md) && GameRules.CanFight(Db, a, md))
                {
                    int mine = a.KillCounts.TryGetValue(r.RivalMonster, out var k) ? k : 0, theirs = o.KillCounts.TryGetValue(r.RivalMonster, out var k2) ? k2 : 0;
                    if (theirs >= mine) add(new Goal { Kind = GoalKind.KillMonster, Monster = r.RivalMonster, Target = theirs + 5 }, 0.6f + a.P.Competitiveness * 1.2f, $"out-killing {o.Name}");
                }
            }
            // a regular (or close) friend online in the same world: train what they're training, where they are
            int n = 0;
            foreach (var r in a.Relations.Values.Where(r => r.Friend && (r.Outings >= 2 || r.Affinity > 0.5f)).OrderByDescending(r => r.Outings + r.Affinity))
            {
                if (n >= 2) break;
                var o = ById(r.Other);
                if (o == null || o.IsHuman || !o.Online || o.World != a.World || o.Current?.Kind != GoalKind.ReachLevel) continue;
                string skill = o.Current.Skill;
                if (Db.Skills[skill].Category == Content.SkillCategory.Combat || a.Skills.Level(skill) >= 99) continue;
                var act = o.Action.ActivityId != null ? Db.Activities.FirstOrDefault(x => x.Id == o.Action.ActivityId && x.Skill == skill && x.Level <= a.Skills.Level(skill)
                                                                                     && (x.Location == null || GameRules.LocationAccessible(Db, a, x.Location))) : null;
                if (act == null) continue;
                // no point crowding a spot with room for one (a single stall, a lone rock): train apart instead
                if (act.Kind == Content.ActivityKind.Gather && act.Location != null
                    && _s.OnlineIn(a.World).Count(x => x.Location == act.Location && x.Action.Kind == ActionKind.Gather && x.Action.Target == act.Target) >= _s.NodeCount(act.Location, act.Target)) continue;
                n++;
                add(new Goal { Kind = GoalKind.ReachLevel, Skill = skill, Target = Math.Min(99, a.Skills.Level(skill) + 2), Method = act?.Id, Reason = "training with " + o.Name },
                    0.6f + a.P.Sociability * 0.9f + Math.Min(0.6f, r.Outings * 0.1f), $"training {Skill(skill)} with {o.Name}");
            }
        }

        // ===================== for the Friends list =====================
        /// <summary>One line about what you two share (from their side): regulars, a pact, a rivalry, the latest memory.</summary>
        public string Summary(Adventurer ai, Adventurer h)
        {
            var r = ai.Rel(h.Id);
            var parts = new List<string>();
            if (r.Outings >= RegularOutings) parts.Add($"regular ({r.Outings} outings)");
            else if (r.Outings > 0) parts.Add($"{r.Outings} outing{(r.Outings == 1 ? "" : "s")}");
            var p = _s.State.Pacts.FirstOrDefault(x => x.Outcome == "" && x.A == ai.Id && x.B == h.Id);
            if (p != null) parts.Add($"{(p.Race ? "race" : "goal")}: {Skill(p.Skill)} {p.Target} ({ai.Skills.Level(p.Skill)} vs {h.Skills.Level(p.Skill)})");
            if (r.RivalSkill != null && (p == null || !p.Race)) parts.Add($"rival in {Skill(r.RivalSkill)} ({ai.Skills.Level(r.RivalSkill)} vs {h.Skills.Level(r.RivalSkill)})");
            if (r.RivalMonster != null && Db.Monsters.TryGetValue(r.RivalMonster, out var md))
                parts.Add($"{md.Name} kc {(ai.KillCounts.TryGetValue(md.Id, out var k) ? k : 0)} vs {(h.KillCounts.TryGetValue(md.Id, out var k2) ? k2 : 0)}");
            if (r.Memories.Count > 0) parts.Add("we " + r.Memories[r.Memories.Count - 1].Text);
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }
}
