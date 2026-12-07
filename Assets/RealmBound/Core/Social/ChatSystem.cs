using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Social
{
    /// <summary>
    /// Event-driven, personality-voiced chat. Every claim made in chat is backed by simulation state:
    /// announced levels happened, advertised items are owned, answers come from real content and market data.
    /// </summary>
    public partial class ChatSystem
    {
        readonly Simulation _s;
        ContentDb Db => _s.Db;
        public event Action<ChatMessage> OnMessage;
        readonly List<(long due, ChatMessage msg)> _pending = new List<(long, ChatMessage)>();
        readonly Dictionary<int, int> _worldBudget = new Dictionary<int, int>();
        long _budgetMinute = -1;
        readonly Dictionary<string, long> _topicCooldown = new Dictionary<string, long>();
        public int MessagesPosted;

        public ChatSystem(Simulation s) { _s = s; }

        // ===================== posting =====================
        public void Post(Adventurer from, ChatChannel ch, string text, long delay = 0, int to = -1, int offerId = 0, bool styled = true,
            string mapLocation = null, string subjectMonster = null, int replyTo = -1)
        {
            if (from != null && !from.Online && !from.IsHuman) return;
            var msg = new ChatMessage
            {
                Channel = ch, World = from?.World ?? (replyTo >= 0 ? _s.Human.World : 0), From = from?.Id ?? -1,
                FromName = from?.Name ?? (replyTo >= 0 ? "Field guide" : "System"),
                Text = from == null || !styled || from.IsHuman ? text
                     : WorldRules.Def(_s.Db, from.World)?.Focus == "roleplay" ? ChatStyler.InCharacter(text, _s.Rng) : ChatStyler.Apply(text, from.Chat, _s.Rng, replyTo >= 0 || mapLocation != null || subjectMonster != null),
                To = to, Location = from?.Location ?? (replyTo >= 0 ? _s.Human.Location : null), OfferId = offerId,
                MapLocation = mapLocation, SubjectMonster = subjectMonster, ReplyTo = replyTo,
                Clan = ch == ChatChannel.Clan ? from?.ClanId ?? 0 : 0, Party = ch == ChatChannel.Party ? from?.PartyId ?? 0 : 0
            };
            if (from != null) from.LastChatTick = _s.Tick + delay;
            _pending.Add((_s.Tick + Math.Max(0, delay), msg));
        }

        public void System(string text, int world = 0) => _pending.Add((_s.Tick, new ChatMessage { Channel = ChatChannel.System, World = world, Text = text, FromName = "System" }));

        public void Process()
        {
            if (_pending.Count == 0) return;
            for (int i = 0; i < _pending.Count; i++)
            {
                if (_pending[i].due > _s.Tick) continue;
                var m = _pending[i].msg;
                _pending.RemoveAt(i--);
                if (m.From >= 0 && _s.ById.TryGetValue(m.From, out var f) && !f.Online && !f.IsHuman) continue; // logged off before sending
                m.Tick = _s.Tick;
                _s.State.Chat.Add(m);
                if (_s.State.Chat.Count > 500) _s.State.Chat.RemoveRange(0, 100);
                MessagesPosted++;
                OnMessage?.Invoke(m);
            }
        }

        bool Budget(int world, int cost = 1)
        {
            long minute = _s.Tick / Simulation.TicksPerMinute;
            if (minute != _budgetMinute) { _worldBudget.Clear(); _budgetMinute = minute; }
            int used = _worldBudget.TryGetValue(world, out var u) ? u : 0;
            int cap = 4 + _s.OnlineCount(world) / 12;
            if (used + cost > cap) return false;
            _worldBudget[world] = used + cost;
            return true;
        }

        bool Cooldown(string topic, long ticks)
        {
            if (_topicCooldown.TryGetValue(topic, out var until) && until > _s.Tick) return false;
            _topicCooldown[topic] = _s.Tick + ticks;
            return true;
        }

        bool Speaks(Adventurer a, float scale = 1f)
        {
            if (a == null || !a.Online || a.IsHuman) return false;
            if (_s.Tick - a.LastChatTick < 150 + 600 * (1 - a.Chat.Talkativeness)) return false;
            return _s.Rng.Chance(a.Chat.Talkativeness * scale);
        }

        long Delay(Adventurer a, int min = 4, int max = 25) => _s.Rng.Range(min, max) + (long)((1 - a.Chat.Talkativeness) * 15);

        string Name(int id) => _s.ById.TryGetValue(id, out var a) ? a.Name : "someone";
        string Skill(string s) => Db.Skills.TryGetValue(s, out var d) ? d.Name : s;
        string Item(string i) => Db.ItemName(i);

        IEnumerable<Adventurer> OnlineNear(int world, string loc) => _s.State.Adventurers.Where(x => x.Online && !x.IsHuman && x.World == world && x.Location == loc);
        IEnumerable<Adventurer> OnlineIn(int world) => _s.State.Adventurers.Where(x => x.Online && !x.IsHuman && x.World == world);

        // ===================== reacting to the world =====================
        public void OnEvent(SimEvent e)
        {
            Adventurer a = e.Actor >= 0 && _s.ById.TryGetValue(e.Actor, out var x) ? x : null;
            switch (e.Type)
            {
                case SimEventType.LevelUp: PartyCheer(a, e); OnLevel(a, e); break;
                case SimEventType.RareDrop: PartyCheer(a, e); OnRare(a, e); break;
                case SimEventType.Died: OnDeath(a, e); break;
                case SimEventType.QuestCompleted:
                    if (a != null && !a.IsHuman && Speaks(a, 0.5f) && Budget(a.World))
                        Post(a, ChatChannel.World, ChatStyler.Pick(_s.Rng, new[] {
                            $"Finally finished {Db.Quests[e.Quest].Name}", $"{Db.Quests[e.Quest].Name} done!", $"That was a good quest, {Db.Quests[e.Quest].Name} complete",
                            $"just did {Db.Quests[e.Quest].Name}, {Db.Quests[e.Quest].Reward.Coins} coins and some xp, not bad" }), Delay(a));
                    if (a != null) Congratulate(a, 1);
                    break;
                case SimEventType.NeedHelp: OnHelp(a, e); break;
                case SimEventType.OrderPlaced: OnOrder(a, e); break;
                case SimEventType.PriceSpike: OnPrice(e, true); break;
                case SimEventType.PriceCrash: OnPrice(e, false); break;
                case SimEventType.Frustrated:
                    if (a != null && Budget(a.World))
                        Post(a, ChatChannel.World, ChatStyler.Pick(_s.Rng, new[] { "I'm done for today", "this is so frustrating", "ok that's enough for me tonight", "logging before I lose more stuff", "why do I even bother" }), 1);
                    break;
                case SimEventType.WorldHopped:
                    if (a != null && e.Text == "resource competition" && Speaks(a, 0.4f))
                        Post(a, ChatChannel.Local, ChatStyler.Pick(_s.Rng, new[] { "way too crowded here, hopping", "every rock is taken lol, bye", "hopping, this world is packed" }), 1);
                    break;
                case SimEventType.LoggedIn:
                    if (a != null && e.Value == 1 && Speaks(a, 0.8f) && Budget(a.World))
                        Post(a, ChatChannel.World, ChatStyler.Pick(_s.Rng, new[] { "back after a break, what did I miss?", "hey all, been a while", "first time logging in for days, prices look different" }), Delay(a, 30, 90));
                    if (a != null) MaybeGreetHuman(a);
                    break;
                case SimEventType.GoalChosen:
                    if (a != null && Speaks(a, 0.12f) && Budget(a.World))
                        Post(a, ChatChannel.World, ChatStyler.Pick(_s.Rng, new[] { $"time to {e.Text.ToLower()}", $"new plan: {e.Text.ToLower()}", $"ok, {e.Text.ToLower()} next" }), Delay(a));
                    break;
            }
        }

        /// <summary>In the player's party, members cheer each other's level-ups and drops in party chat (real events only).</summary>
        void PartyCheer(Adventurer a, SimEvent e)
        {
            var h = _s.Human;
            if (a == null || h == null || !h.Online || a.PartyId == 0 || h.PartyId != a.PartyId) return;   // only the player's party: nobody else reads it
            if (a.IsHuman)
            {
                var mate = _s.Groups.Members(_s.Groups.PartyOf(a)).Where(m => !m.IsHuman && m.Online && m.World == h.World).OrderBy(_ => _s.Rng.Value()).FirstOrDefault();
                if (mate == null) return;
                // a big level (every 10th, or 99) or a drop always gets a cheer; an everyday level now and then, not every time
                bool big = e.Type != SimEventType.LevelUp || e.Level % 10 == 0 || e.Level >= 99;
                if (!big && (!_s.Rng.Chance(0.2) || !Cooldown("partygz" + a.Id, 20 * Simulation.TicksPerMinute))) return;
                string line = e.Type == SimEventType.LevelUp
                    ? ChatStyler.Pick(_s.Rng, new[] { $"gz on {e.Level} {Skill(e.Skill)}!", $"nice, {e.Level} {Skill(e.Skill)}", "gz!!", "grats :)" })
                    : ChatStyler.Pick(_s.Rng, new[] { "nice drop!", "ooh gz on the drop", "lucky!" });
                Post(mate, ChatChannel.Party, line, Delay(mate, 4, 20));
            }
            else if (e.Type == SimEventType.LevelUp && (e.Level % 10 == 0 || _s.Rng.Chance(0.3)))
                Post(a, ChatChannel.Party, ChatStyler.Pick(_s.Rng, new[] { $"just hit {e.Level} {Skill(e.Skill)}", $"{e.Level} {Skill(e.Skill)} :)", $"yay, {e.Level} {Skill(e.Skill)}" }), Delay(a, 2, 10));
        }

        void Congratulate(Adventurer a, int max)
        {
            if (!Cooldown("gz" + a.World, 120)) return;
            int n = 0;
            var friends = a.Relations.Values.Where(r => r.Friend || r.Affinity > 0.2f).Select(r => r.Other).ToList();
            foreach (var other in OnlineIn(a.World).Where(o => o.Id != a.Id).OrderByDescending(o => friends.Contains(o.Id) ? 1 : 0).ThenBy(_ => _s.Rng.Value()).Take(8))
            {
                if (n >= max) break;
                float p = friends.Contains(other.Id) ? 0.6f : 0.08f;
                if (!Speaks(other, p / Math.Max(0.05f, other.Chat.Talkativeness) * other.Chat.Talkativeness + p)) continue;
                Post(other, ChatChannel.World, ChatStyler.Pick(_s.Rng, new[] { "gz", "Gz!", "grats", "congrats " + a.Name, "nice one", "gratz!!", "ggs" }), Delay(other, 8, 40));
                n++;
            }
        }

        void OnLevel(Adventurer a, SimEvent e)
        {
            if (a == null) return;
            int lvl = e.Level;
            string sk = Skill(e.Skill);
            if (lvl == 99) _s.Chat.System($"{a.Name} has reached level 99 {sk}!", 0);
            if (a.IsHuman) { if (lvl % 10 == 0) Congratulate(a, 2); return; }
            bool milestone = lvl % 10 == 0 || lvl == 99 || (lvl >= 50 && lvl % 5 == 0);
            if (!milestone) return;
            if (!Speaks(a, 0.4f + a.P.Recognition) || !Budget(a.World)) return;
            var lines = new List<string> { $"Finally hit {lvl} {sk}!", $"{lvl} {sk} :)", $"just got {lvl} {sk}", $"{sk} {lvl}, finally" };
            if (lvl >= 30 && e.Skill == SkillIds.Mining) lines.Add($"{lvl} mining. never touching another rock again");
            if (a.Ambition.Kind == AmbitionKind.MasterSkill && a.Ambition.Skill == e.Skill) lines.Add($"{lvl} {sk}, {99 - lvl} to go");
            if (a.Ambition.Kind == AmbitionKind.Rival && _s.ById.TryGetValue(a.Ambition.RivalId, out var rival) && a.Skills.Level(e.Skill) > rival.Skills.Level(e.Skill))
                lines.Add($"{lvl} {sk}, finally ahead of {rival.Name}");
            Post(a, ChatChannel.World, ChatStyler.Pick(_s.Rng, lines), Delay(a));
            Congratulate(a, lvl >= 50 ? 2 : 1);
        }

        void OnRare(Adventurer a, SimEvent e)
        {
            if (a == null) return;
            System($"{a.Name} received a rare drop: {Item(e.Item)} from {Db.Monsters[e.Monster].Name} (kill count {e.Value})!", a.World);
            if (!a.IsHuman && Speaks(a, 3f))
                Post(a, ChatChannel.World, e.Value > 150 ? ChatStyler.Pick(_s.Rng, new[] { "FINALLY!!!", $"{e.Value} kills and it finally dropped", "omg finally" }) :
                    ChatStyler.Pick(_s.Rng, new[] { $"Look what {Db.Monsters[e.Monster].Name} dropped. {Item(e.Item)}!", $"got {Item(e.Item)} at {e.Value} kc lol", $"{Item(e.Item)} is going straight into my bank." }), Delay(a, 3, 12), subjectMonster: e.Monster);
            // a dry hunter on the same monster complains, with their real kill count
            var dry = OnlineIn(a.World).Where(o => o.Id != a.Id && o.KillCounts.TryGetValue(e.Monster, out var kc) && kc > 100 && !o.CollectionLog.Contains(e.Item))
                .OrderByDescending(o => o.KillCounts[e.Monster]).FirstOrDefault();
            if (dry != null && Speaks(dry, 2f))
                Post(dry, ChatChannel.World, $"I've got {dry.KillCounts[e.Monster]} kills and still nothing", Delay(dry, 15, 40), subjectMonster: e.Monster);
            else Congratulate(a, 2);
        }

        void OnDeath(Adventurer a, SimEvent e)
        {
            if (a == null || a.IsHuman || !Speaks(a, 1.2f)) return;
            var m = Db.Monsters[e.Monster].Name;
            var lines = e.Value > 500
                ? new[] { $"just died to a {m} and lost {e.Value:N0} worth of stuff", $"rip my inventory, {m} got me", $"lost ~{e.Value:N0} coins of supplies to a {m}. great." }
                : new[] { $"died to a {m} lol", $"how did a {m} kill me", $"rip, {m} wins this time", "forgot to eat. oops" };
            Post(a, ChatChannel.Local, ChatStyler.Pick(_s.Rng, lines), Delay(a, 10, 40));
        }

        void OnOrder(Adventurer a, SimEvent e)
        {
            if (a == null || a.IsHuman) return;
            long total = e.Value * e.Qty;
            if (total < 800 || !Speaks(a, 0.35f + a.Likes.Get0("merchant") * 0.4f) || !Budget(a.World)) return;
            if (!Cooldown("adv" + e.Item, 1500)) return;
            string line = e.Text == "sell"
                ? ChatStyler.Pick(_s.Rng, new[] { $"Selling {e.Qty} {Item(e.Item)} at {e.Value} each on the Tradehall", $"wts {e.Qty} {Item(e.Item)}, {e.Value}ea, listed now", $"{Item(e.Item)} x{e.Qty} up on the Tradehall for {e.Value}" })
                : ChatStyler.Pick(_s.Rng, new[] { $"Buying {e.Qty} {Item(e.Item)} at {e.Value} each", $"wtb {Item(e.Item)} x{e.Qty}, paying {e.Value}ea", $"anyone selling {Item(e.Item)}? bid's up at {e.Value}" });
            Post(a, ChatChannel.Trade, line, Delay(a, 2, 10));
        }

        void OnPrice(SimEvent e, bool up)
        {
            if (!Cooldown("price" + e.Item, Simulation.TicksPerDay)) return;
            int world = _s.Human?.World ?? 1;
            var asker = OnlineIn(world).Where(o => o.Knowledge < 0.6f && o.Chat.Talkativeness > 0.3f).OrderBy(_ => _s.Rng.Value()).FirstOrDefault();
            if (asker == null) return;
            Post(asker, ChatChannel.Trade, up ? $"why are {Item(e.Item)} prices so high today?" : $"{Item(e.Item)} prices crashed, what happened?", 10);
            var expert = OnlineIn(world).Where(o => o.Id != asker.Id && o.Knowledge > 0.5f).OrderByDescending(o => o.Likes.Get0("merchant")).FirstOrDefault();
            if (expert == null) return;
            Post(expert, ChatChannel.Trade, ExplainPrice(e.Item, up), 40 + _s.Rng.Range(0, 40));
        }

        /// <summary>Explains a price move from the actual recent buyers/sellers and what they were doing.</summary>
        string ExplainPrice(string item, bool up)
        {
            var recent = _s.State.RecentTrades.Where(t => t.Item == item && _s.Tick - t.Tick < Simulation.TicksPerDay).ToList();
            if (recent.Count == 0) return "no idea, market's weird";
            var side = recent.GroupBy(t => up ? t.Buyer : t.Seller).OrderByDescending(gr => gr.Sum(t => t.Qty)).First();
            var who = _s.ById[side.Key];
            string why = who.Current != null ? who.Current.Describe(Db).ToLower() : "something";
            if (up) return $"{who.Name} and others are buying tons of it, probably for '{why}'";
            return $"people are dumping it, {who.Name} sold {side.Sum(t => t.Qty)} today";
        }

        void OnHelp(Adventurer a, SimEvent e)
        {
            if (a == null || a.IsHuman) return;
            if (!Cooldown("help" + a.Id, Simulation.TicksPerHour)) return;
            if (!_s.Rng.Chance(0.3 + a.Chat.Talkativeness * 0.6) || !Budget(a.World)) return;
            string question; string answerLoc = e.Location; string subject;
            if (e.Item != null)
            {
                subject = Item(e.Item);
                question = ChatStyler.Pick(_s.Rng, new[] { $"how do I get {subject}?", $"where can I get {subject}?", $"anyone know where to find {subject}" });
                answerLoc = WhereToGet(e.Item, out string how);
                if (answerLoc == null) return;
                subject = how;
            }
            else
            {
                if (e.Skill == null) return;
                subject = Skill(e.Skill);
                question = ChatStyler.Pick(_s.Rng, new[] { $"where's a good place to train {subject}?", $"best place for {subject} at level {a.Skills.Level(e.Skill)}?", $"how do I level {subject}?" });
                // answer with a real training spot for that skill (not wherever the asker happens to be standing)
                answerLoc = BestSpotFor(e.Skill, a, 0.7f, out var how);
                subject = how ?? "";
                if (answerLoc == null && how != null)
                {
                    Post(a, ChatChannel.Help, question, Delay(a));
                    var anyHelper = OnlineIn(a.World).Where(o => o.Id != a.Id && o.Knowledge > 0.45f && o.Skills.Level(e.Skill) > a.Skills.Level(e.Skill))
                        .OrderByDescending(o => o.Chat.Helpfulness + _s.Rng.Value() * 0.5f).FirstOrDefault();
                    if (anyHelper == null || !_s.Rng.Chance(0.3 + anyHelper.Chat.Helpfulness)) return;
                    Post(anyHelper, ChatChannel.Help, $"{how}, you can do that anywhere", Delay(anyHelper, 30, 80));
                    _s.Social.Interact(a, anyHelper, 0.15f, "helped with training");
                    return;
                }
            }
            if (answerLoc == null) return;
            Post(a, ChatChannel.Help, question, Delay(a));
            var helper = OnlineIn(a.World).Where(o => o.Id != a.Id && o.Knowledge > 0.45f && o.KnownLocations.Contains(answerLoc))
                .OrderByDescending(o => o.Chat.Helpfulness + _s.Rng.Value() * 0.5f).FirstOrDefault();
            if (helper == null || !_s.Rng.Chance(0.3 + helper.Chat.Helpfulness)) return;
            string dir = Directions(answerLoc);
            string locName = Db.LocName(answerLoc);
            string answer = string.IsNullOrEmpty(subject) ? $"{locName}, {dir}"
                : subject.IndexOf(locName, StringComparison.OrdinalIgnoreCase) >= 0 ? $"{subject} — {dir}" : $"{subject}, at {locName} — {dir}";
            Post(helper, ChatChannel.Help, answer, Delay(helper, 30, 80), mapLocation: answerLoc);
            // the answer really teaches the asker
            a.KnownLocations.Add(answerLoc);
            a.Knowledge = Math.Min(1f, a.Knowledge + 0.01f);
            _s.Social.Interact(a, helper, 0.15f, "helped with directions");
        }

        /// <summary>Returns the best location to obtain an item and a short "how".</summary>
        public string WhereToGet(string item, out string how)
        {
            how = "";
            if (Db.NodesProducing.TryGetValue(item, out var ns))
                foreach (var n in ns) if (Db.NodeLocations.TryGetValue(n.Id, out var l)) { how = $"{Skill(n.Skill).ToLower()} {n.Name.ToLower()}s (level {n.Level})"; return l[0].Id; }
            if (Db.ShopsSelling.TryGetValue(item, out var shops)) { how = "buy it from " + shops[0].Name; return shops[0].Location; }
            if (Db.RecipesProducing.TryGetValue(item, out var rs)) { var r = rs[0]; how = $"make it with {Skill(r.Skill)} {r.Level}" + (r.Station != "none" ? " at a " + r.Station : ""); return r.Station != "none" && Db.StationLocations.TryGetValue(r.Station, out var sl) ? sl[0].Id : Db.SpawnLocation; }
            if (Db.MonstersDropping.TryGetValue(item, out var ms) && Db.MonsterLocations.TryGetValue(ms[0].Id, out var ml)) { how = $"{ms[0].Name}s drop it"; return ml[0].Id; }
            return null;
        }

        public string Directions(string loc)
        {
            var from = Db.Locations[Db.SpawnLocation];
            var to = Db.Locations[loc];
            float dx = to.X - from.X, dz = to.Z - from.Z;
            float d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d < 30) return "right in " + from.Name;
            string ns = dz > d * 0.38f ? "north" : dz < -d * 0.38f ? "south" : "";
            string ew = dx > d * 0.38f ? "east" : dx < -d * 0.38f ? "west" : "";
            string dir = ns + (ns.Length > 0 && ew.Length > 0 ? "-" : "") + ew;
            var req = to.RequiresQuest != null ? $" (need {Db.Quests[to.RequiresQuest].Name} first)" : "";
            return $"{(d > 120 ? "far " : "")}{dir} of {from.Name}{req}";
        }
    }

    static class DictExt
    {
        public static float Get0(this Dictionary<string, float> d, string k) => d.TryGetValue(k, out var v) ? v : 0f;
    }
}
