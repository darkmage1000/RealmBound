using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Social
{
    public enum IntentKind { None, Greeting, Directions, Advice, Price, Buy, Sell, Quest, Activity, Recruit, Duel, Clan, Thanks, Casual, ItemUse, Make, Story, KillCount, Dismiss, Give, Wait, Meet, Pact, Present, Recall, Level, Favour }

    public class Intent
    {
        public IntentKind Kind;
        public string Item, Skill, Location, Quest, Monster, Station;
        public int PreferredSpeaker = -1;
        public int Qty, Price;
        public string Raw;
        public bool Food;   // "food" with no particular item
        public bool Race;   // a shared goal as a race ("race you to 40")
        public bool Cook;   // a favour: cook something for the asker ("make me some food", "you supply food")
        public bool Good;   // "good food", "better food": more than beginner fare
    }

    /// <summary>Something an AI asked the player (or anyone) in chat that a "yes" should make happen.</summary>
    public class Proposal
    {
        public int From, To = -1;   // To -1: open to anyone in that channel
        public ChatChannel Channel;
        public int World;
        public long Tick;
        public string Kind, Target;
    }

    public partial class ChatSystem
    {
        /// <summary>
        /// The party leader asks a friend to kill something with them: geared and levelled for it, they go and start (Brain.FollowLeader);
        /// otherwise they say so and join in once the leader's fighting.
        /// </summary>
        string AskToFight(Adventurer r, string monster)
        {
            var md = Db.Monsters[monster];
            string them = md.Name.ToLowerInvariant().EndsWith("man") ? md.Name.ToLowerInvariant().Substring(0, md.Name.Length - 3) + "men" : md.Name.ToLowerInvariant() + "s";
            r.AskedFight = monster; r.AskedFightUntil = _s.Tick + 30 * Simulation.TicksPerMinute;
            if (GameRules.ReadyToStart(Db, r, md)) return ChatStyler.Pick(_s.Rng, new[] { $"on it, I'll start on the {them}", $"let's go, I'll pull the first {md.Name.ToLowerInvariant()}", $"sure, {them} it is. I'll get started" });
            if (!GameRules.CanFight(Db, r, md)) return $"I can't fight {them} yet (Slaying {md.SlayLevel}). I'll keep you company";
            return ChatStyler.Pick(_s.Rng, new[] { $"I'm not geared for {them} yet. you start, I'll jump in", $"{them} are a bit much for me, I'll join once you've got one on you", $"you tank, I'll help. not ready to take {them} on alone" });
        }

        // ===================== ambient conversations =====================
        public void Ambient()
        {
            foreach (var w in Db.Worlds)
            {
                var online = OnlineIn(w.Id).ToList();
                if (online.Count < 2) continue;
                // small talk between people standing in the same place
                foreach (var group in online.GroupBy(o => o.Location).Where(gr => gr.Count() >= 2).OrderBy(_ => _s.Rng.Value()).Take(2))
                {
                    var a = group.OrderByDescending(o => o.Chat.Talkativeness * _s.Rng.Value()).First();
                    if (!Speaks(a, 0.5f) || !Budget(w.Id)) continue;
                    var b = group.Where(o => o.Id != a.Id).OrderByDescending(o => a.Rel(o.Id).Affinity + _s.Rng.Value()).First();
                    SmallTalk(a, b);
                }
                // someone mentions what they're actually doing
                var talker = online[_s.Rng.Range(0, online.Count)];
                if (Speaks(talker, 0.25f) && Budget(w.Id)) Musing(talker);
            }
            ContactHuman();
            ExpireOffers();
        }

        void SmallTalk(Adventurer a, Adventurer b)
        {
            var rel = a.Rel(b.Id);
            string loc = Db.LocName(a.Location);
            if (rel.Rival && _s.Rng.Chance(0.6))
            {
                var sk = Db.SkillList.OrderByDescending(s => a.Skills.Level(s.Id) - b.Skills.Level(s.Id)).First();
                if (a.Skills.Level(sk.Id) > b.Skills.Level(sk.Id))
                {
                    Post(a, ChatChannel.Local, $"still behind me in {sk.Name}, {b.Name}? {a.Skills.Level(sk.Id)} vs {b.Skills.Level(sk.Id)}", 2);
                    Post(b, ChatChannel.Local, ChatStyler.Pick(_s.Rng, new[] { "not for long", "enjoy it while it lasts", "whatever, watch this week" }), Delay(b, 20, 60));
                    return;
                }
            }
            if (!Cooldown("st" + b.Id, Simulation.TicksPerHour * 2) || !Cooldown("st" + a.Id, Simulation.TicksPerHour / 2)) return;
            if (b.History.Count > 0 && _s.Rng.Chance(0.3))
            {
                Post(a, ChatChannel.Local, $"{b.Name}, anything worth writing home about?", 2);
                Post(b, ChatChannel.Local, Story(b, out var monster), Delay(b, 5, 14), styled: false, subjectMonster: monster);
                _s.Social.Interact(a, b, 0.04f, "swapped stories at " + loc);
                return;
            }
            if (b.Current != null && b.Online)
            {
                var g = b.Current;
                string skillName = g.Skill != null ? Skill(g.Skill).ToLower() : null;
                Post(a, ChatChannel.Local, skillName != null
                    ? ChatStyler.Pick(_s.Rng, new[] { $"how's the {skillName} going {b.Name}?", $"{b.Name} what's your {skillName} at now?", $"still grinding {skillName} {b.Name}?", $"you've been at it a while {b.Name}, what's the goal?" })
                    : ChatStyler.Pick(_s.Rng, new[] { $"what are you up to {b.Name}?", $"{b.Name} what's the plan today?", $"hey {b.Name}, busy?" }), 2);
                int lv = g.Skill != null ? b.Skills.Level(g.Skill) : 0;
                string reply = g.Kind == GoalKind.ReachLevel ? ChatStyler.Pick(_s.Rng, new[] { $"{lv} now, going for {g.Target}", $"{lv}. want {g.Target} before I log", $"slowly, {lv}/{g.Target}", $"{lv}, this is taking forever", $"{lv}! {g.Target - lv} more to go" })
                    : g.Kind == GoalKind.EarnCoins ? $"saving up, got {b.Coins:N0} so far"
                    : g.Kind == GoalKind.CompleteQuest ? $"working on {Db.Quests[g.Quest].Name}"
                    : g.Kind == GoalKind.CombatLevel ? $"combat {b.CombatLevel}, trying for {g.Target}"
                    : g.Describe(Db).ToLower();
                if (_s.Rng.Chance(0.3) && b.PlanText.Contains("need")) reply += ", " + b.PlanText.Split('→').Select(s => s.Trim()).FirstOrDefault(s => s.StartsWith("need")) ;
                Post(b, ChatChannel.Local, reply, Delay(b, 20, 60));
                _s.Social.Interact(a, b, 0.04f, "chatted at " + loc);
                return;
            }
            var mem = rel.Friend ? _s.Bonds.Memory(a, b) : null;
            if (mem != null || !string.IsNullOrEmpty(rel.LastShared) && rel.Friend)
            {
                Post(a, ChatChannel.Local, $"remember when we {mem?.Text ?? rel.LastShared}? good times", 2);
                Post(b, ChatChannel.Local, ChatStyler.Pick(_s.Rng, new[] { "haha yeah", "how could I forget", "lol that was something" }), Delay(b, 15, 50));
            }
        }

        void Musing(Adventurer a)
        {
            var act = a.Action;
            string line = null;
            switch (act.Kind)
            {
                case ActionKind.Gather:
                    var n = Db.Nodes[act.Target];
                    int users = OnlineNear(a.World, act.Location).Count(o => o.Action.Kind == ActionKind.Gather && o.Action.Target == act.Target);
                    line = users > Math.Max(2, _s.NodeCount(act.Location, act.Target))
                        ? $"{Db.LocName(act.Location)} is packed, can't get a single {n.Name.ToLower()}"
                        : ChatStyler.Pick(_s.Rng, new[] { $"{n.Name.ToLower()}s at {Db.LocName(act.Location)}, peaceful", $"{Skill(n.Skill)} {a.Skills.Level(n.Skill)}, slowly getting there", $"anyone else at {Db.LocName(act.Location)}?" });
                    break;
                case ActionKind.Fight:
                    int kc = a.KillCounts.TryGetValue(act.Target, out var k) ? k : 0;
                    line = ChatStyler.Pick(_s.Rng, new[] { $"{kc} {Db.Monsters[act.Target].Name} kills so far", $"{Db.Monsters[act.Target].Name}s hit harder than I thought", "anyone selling food?" });
                    if (line == "anyone selling food?" && GameRules.FoodCount(Db, a.Inv) > 5) line = null;
                    break;
                case ActionKind.Craft:
                    line = $"{Db.Pretty(Db.Recipes[act.Target]).ToLower()}, {Skill(Db.Recipes[act.Target].Skill)} is {a.Skills.Level(Db.Recipes[act.Target].Skill)}";
                    break;
                case ActionKind.Socialize:
                    if (a.Ambition != null && _s.Rng.Chance(0.5)) line = AmbitionLine(a);
                    break;
            }
            if (line != null && a.History.Count > 0 && _s.Rng.Chance(0.2) && Cooldown("story" + a.Id, Simulation.TicksPerHour))
                Post(a, ChatChannel.World, Story(a, out var monster), Delay(a), styled: false, subjectMonster: monster);
            else if (line != null) Post(a, ChatChannel.World, line, Delay(a));
        }

        string AmbitionLine(Adventurer a)
        {
            switch (a.Ambition.Kind)
            {
                case AmbitionKind.MasterSkill: return $"one day I'll have 99 {Skill(a.Ambition.Skill)}. currently {a.Skills.Level(a.Ambition.Skill)}";
                case AmbitionKind.Wealth: return $"{a.Coins:N0} coins and counting";
                case AmbitionKind.AllQuests: return $"{_s.Quests.QuestPoints(a)}/{_s.Quests.TotalQuestPoints} quests done";
                case AmbitionKind.Explorer: return $"I've been to {a.KnownLocations.Count} of {Db.LocationList.Count} places so far";
                case AmbitionKind.Casual: return "just here to relax tbh";
                case AmbitionKind.Rival: return _s.ById.TryGetValue(a.Ambition.RivalId, out var r) ? $"{r.Name} won't stay ahead of me forever" : null;
            }
            return null;
        }

        // ===================== AI reaching out to the human =====================
        void ContactHuman()
        {
            var h = _s.Human;
            if (h == null || !h.Online) return;
            if (!Cooldown("pm-human", Simulation.TicksPerHour / 3)) return;
            var friend = OnlineIn(h.World).Where(o => o.Rel(h.Id).Affinity > 0.3f && _s.Tick - o.Rel(h.Id).LastTick > Simulation.TicksPerHour)
                .OrderByDescending(o => o.Rel(h.Id).Affinity * (0.5f + o.P.Sociability) * _s.Rng.Value()).FirstOrDefault();
            if (friend == null) return;
            var rel = friend.Rel(h.Id);
            rel.LastTick = _s.Tick;
            var lastMilestone = friend.History.LastOrDefault(m => m.Tick > _s.Tick - Simulation.TicksPerDay);
            var hq = h.Quests.FirstOrDefault(q => !q.Value.Completed).Key;
            var options = new List<string>();
            if (lastMilestone != null) options.Add($"hey! {lastMilestone.Text.ToLower()} today");
            if (hq != null) options.Add($"did you ever finish {Db.Quests[hq].Name}?");
            if (friend.Current?.Kind == GoalKind.ReachLevel && h.Skills.Level(friend.Current.Skill) > 1)
                options.Add($"want to train {Skill(friend.Current.Skill).ToLower()} together? I'm at {Db.LocName(friend.Location)}");
            var mem = _s.Bonds.Memory(friend, h);
            if (mem != null) options.Add($"hey, good seeing you again. still thinking about when we {mem.Text}");
            else if (!string.IsNullOrEmpty(rel.LastShared)) options.Add($"hey, good seeing you again. still thinking about when we {rel.LastShared}");
            var pact = _s.Bonds.ActivePact(friend);
            if (pact != null && pact.B == h.Id) options.Add($"{friend.Skills.Level(pact.Skill)}/{pact.Target} {Skill(pact.Skill).ToLower()} here. how are you getting on? you're {h.Skills.Level(pact.Skill)}");
            if (rel.RivalSkill != null) options.Add($"{Skill(rel.RivalSkill).ToLower()} check: me {friend.Skills.Level(rel.RivalSkill)}, you {h.Skills.Level(rel.RivalSkill)}");
            if (options.Count == 0) options.Add("hey, how's it going?");
            var line = ChatStyler.Pick(_s.Rng, options);
            Post(friend, ChatChannel.Private, line, 5, h.Id);
            if (line.StartsWith("want to train")) Propose(friend, h.Id, ChatChannel.Private, "train", friend.Current.Skill);
        }

        void MaybeGreetHuman(Adventurer a)
        {
            var h = _s.Human;
            if (h == null || !h.Online || a.World != h.World) return;
            if (a.Rel(h.Id).Friend && _s.Rng.Chance(0.5))
                Post(a, ChatChannel.Private, ChatStyler.Pick(_s.Rng, new[] { "o/ just logged in", "hey hey", "back on, what are you doing today?" }), 60, h.Id);
        }

        // ===================== the human talks =====================
        public void HumanSays(ChatChannel ch, string text, int toId = -1)
        {
            if (HumanPosts(ch, text, toId)) HumanMeans(ch, text, toId, null);
        }

        /// <summary>The player's line goes into chat (what it leads to comes from <see cref="HumanMeans"/>).</summary>
        public bool HumanPosts(ChatChannel ch, string text, int toId = -1)
        {
            var h = _s.Human;
            if (h == null || string.IsNullOrWhiteSpace(text)) return false;
            Post(h, ch, text.Trim(), 0, toId, styled: false);
            return true;
        }

        /// <summary>
        /// Whether a line to an adventurer is worth the chat model's reading before anyone answers: it's said to someone
        /// (privately, to the party, or nearby), it isn't a yes/no to something they asked, and the keyword reading found
        /// no request in it.
        /// </summary>
        public bool NeedsReading(ChatChannel ch, string text, int toId)
        {
            if (string.IsNullOrWhiteSpace(text) || !(toId >= 0 || ch == ChatChannel.Party || ch == ChatChannel.Local)) return false;
            var t = " " + Regex.Replace(text.ToLowerInvariant(), @"[^\w']+", " ").Trim() + " ";
            if (t.Trim().Split(' ').Length < 3) return false;
            if (t.Trim().Split(' ').Length <= 6 && (YesWords.Any(t.Contains) || NoWords.Any(t.Contains))) return false;
            return Parse(text).Kind == IntentKind.Casual;
        }

        /// <summary>
        /// The chat model's reading of a line, as one of the plain requests the game understands ("can you level your
        /// cooking"), or null. Accepted only if it is a real request and everything it names (a skill, an item, a place)
        /// is something the player's own words point at, so the model can't put words in the player's mouth.
        /// </summary>
        public string AcceptMeaning(string original, string meaning)
        {
            if (string.IsNullOrWhiteSpace(meaning)) return null;
            meaning = meaning.Trim().Trim('"', '\'', '.').ToLowerInvariant();
            if (meaning == "chat" || meaning.Length > 80) return null;
            var it = Parse(meaning);
            if (it.Kind == IntentKind.Casual || it.Kind == IntentKind.Pact || it.Kind == IntentKind.Present || it.Kind == IntentKind.Buy || it.Kind == IntentKind.Sell) return null;
            var said = Parse(original);
            var low = " " + Regex.Replace(original.ToLowerInvariant(), @"[^\w']+", " ") + " ";
            bool Mentioned(string name) => name.ToLowerInvariant().Split(' ').Where(w => w.Length >= 4 && w != "raw").Any(w => low.Contains(" " + w.Substring(0, Math.Min(w.Length, 5))));
            // "cook me some food" names Cooking only in passing; "level your cooking" must come from their words
            bool justCooking = it.Cook && it.Skill == SkillIds.Cooking && !meaning.Contains("level");
            if (it.Skill != null && !justCooking && said.Skill != it.Skill && !Mentioned(Skill(it.Skill)) && !(it.Cook && it.Skill == SkillIds.Cooking && (low.Contains(" cook") || low.Contains(" food")))) return null;
            if (it.Item != null && said.Item != it.Item && !Mentioned(Db.ItemName(it.Item))) return null;
            if (it.Location != null && said.Location != it.Location && !Mentioned(Db.LocName(it.Location))) return null;
            if (it.Monster != null && said.Monster != it.Monster && !Mentioned(Db.Monsters[it.Monster].Name)) return null;
            return meaning;
        }

        /// <summary>What the player's line leads to: answers, favours, invitations. <paramref name="meaning"/> is the chat model's plain reading of it, if any.</summary>
        public void HumanMeans(ChatChannel ch, string text, int toId, string meaning)
        {
            var h = _s.Human;
            if (h == null || string.IsNullOrWhiteSpace(text)) return;
            if (AnswerProposal(h, ch, toId, text)) return;
            var intent = Parse(meaning ?? text);
            if (meaning != null) intent.Raw = text;
            if (intent.Kind == IntentKind.Directions && intent.Location == null && intent.Item == null && intent.Monster == null && intent.Skill == null &&
                (intent.Station == null || intent.Station == "altar"))
            {
                var last = RecentTopic(h, ch, toId, false);
                if (last != null && Db.Locations.ContainsKey(last.MapLocation) &&
                    (intent.Station == null || Db.Locations[last.MapLocation].Stations.Any(s => s == "altar" || s.EndsWith("_altar"))))
                    intent.Location = last.MapLocation;
            }
            if (intent.Kind == IntentKind.KillCount && intent.Monster == null)
            {
                var last = RecentTopic(h, ch, toId, true);
                if (last != null) { intent.Monster = last.SubjectMonster; intent.PreferredSpeaker = last.From; }
            }
            var responders = PickResponders(h, ch, toId, intent);
            if (TryGuideAnswer(intent, h, out var answer, out var mapLocation))
            {
                var helper = responders.FirstOrDefault(r => mapLocation == null || r.KnownLocations.Contains(mapLocation));
                bool guideChannel = ch == ChatChannel.Help || ch == ChatChannel.Local || ch == ChatChannel.World;
                if (helper == null && !guideChannel) helper = responders.FirstOrDefault();
                if (helper != null || guideChannel)
                {
                    Post(helper, ch, answer, helper == null ? 1 : _s.Rng.Range(2, 6), ch == ChatChannel.Private ? h.Id : -1, mapLocation: mapLocation, replyTo: h.Id);
                    if (helper != null) _s.Social.Interact(helper, h, 0.05f, "");
                    return;
                }
            }
            if (ch == ChatChannel.Help && (intent.Kind == IntentKind.Casual || intent.Kind == IntentKind.Directions || intent.Kind == IntentKind.Advice))
            {
                Post(null, ch, "Try asking where to mine an item, what you can make with it, or where to train a skill. You can tap a destination in the reply.", 1, replyTo: h.Id);
                return;
            }
            int answered = 0;
            foreach (var r in responders)
            {
                if (answered >= (intent.Kind == IntentKind.Dismiss ? Party.MaxSize : intent.Kind == IntentKind.Buy || intent.Kind == IntentKind.Sell ? 2 : 1)) break;
                if (Respond(r, h, intent, ch, answered)) answered++;
            }
            if (answered == 0 && toId >= 0 && _s.ById.TryGetValue(toId, out var target))
            {
                if (!target.Online) System($"{target.Name} is offline.");
                else Post(target, ChatChannel.Private, ChatStyler.Pick(_s.Rng, new[] { "?", "not sure what you mean", "sorry, busy rn" }), Delay(target, 20, 60), h.Id);
            }
        }

        List<Adventurer> PickResponders(Adventurer h, ChatChannel ch, int toId, Intent intent)
        {
            if (toId >= 0) return _s.ById.TryGetValue(toId, out var t) && t.Online ? new List<Adventurer> { t } : new List<Adventurer>();
            IEnumerable<Adventurer> pool = ch == ChatChannel.Local ? OnlineNear(h.World, h.Location)
                : ch == ChatChannel.Clan ? _s.State.Adventurers.Where(o => o.Online && !o.IsHuman && h.ClanId > 0 && o.ClanId == h.ClanId)
                : ch == ChatChannel.Party ? _s.State.Adventurers.Where(o => o.Online && !o.IsHuman && h.PartyId > 0 && o.PartyId == h.PartyId)
                : OnlineIn(h.World);
            var list = pool.ToList();
            Func<Adventurer, float> score = o => o.Chat.Helpfulness * 0.6f + o.Chat.Talkativeness * 0.4f + o.Rel(h.Id).Affinity + _s.Rng.Value() * 0.6f;
            if (intent.Kind == IntentKind.Buy && intent.Item != null)
                score = o => (o.Inv.Count(intent.Item) + o.Bank.Count(intent.Item) > 0 && !_s.Brain.KeepList(o).Contains(intent.Item) ? 2f : 0f) + o.P.Spending * 0.2f + _s.Rng.Value();
            if (intent.Kind == IntentKind.Sell && intent.Item != null)
                score = o => (o.Likes.Get0("merchant") + (o.PlanText.Contains(Db.ItemName(intent.Item)) ? 2f : 0f)) + _s.Rng.Value() * 0.5f;
            if (intent.Kind == IntentKind.Recruit || intent.Kind == IntentKind.Favour)   // friends first, then whoever likes company
                score = o => (o.Rel(h.Id).Friend ? 1f : 0f) + o.Rel(h.Id).Affinity + o.P.Cooperation * 0.5f + o.P.Sociability * 0.3f + _s.Rng.Value() * 0.4f;
            if (intent.Kind == IntentKind.Dismiss)
                score = o => o.PartyId > 0 && o.PartyId == h.PartyId ? 1f : 0f;
            if (intent.Kind == IntentKind.Advice || intent.Kind == IntentKind.Directions || intent.Kind == IntentKind.Quest)
                score = o => o.Knowledge + o.Chat.Helpfulness + _s.Rng.Value() * 0.4f;
            return list.OrderByDescending(o => o.Id == intent.PreferredSpeaker).ThenByDescending(score).Take(6).ToList();
        }

        bool Respond(Adventurer r, Adventurer h, Intent it, ChatChannel ch, int nth)
        {
            int to = ch == ChatChannel.Private ? h.Id : -1;
            long delay = _s.Rng.Range(2, 7) + nth * 3;
            void Say(string s, string pin = null, string monster = null) { Post(r, ch, s, delay, to, mapLocation: pin, subjectMonster: monster, replyTo: h.Id); _s.Social.Interact(r, h, 0.05f, ""); }
            switch (it.Kind)
            {
                case IntentKind.Greeting:
                    if (!_s.Rng.Chance(0.4 + r.P.Sociability * 0.5)) return false;
                    Say(ChatStyler.Pick(_s.Rng, new[] { $"hey {h.Name}", "hi!", "o/", "hello", "yo" })); return true;
                case IntentKind.Thanks:
                    if (to < 0) return false;
                    Say(ChatStyler.Pick(_s.Rng, new[] { "np", "anytime", "no problem!", "gl!" })); return true;
                case IntentKind.Activity:
                    Say(r.Current != null || r.PartyId > 0 && r.PartyId == h.PartyId ? $"{DescribeAction(r)}. {GoalTalk(r, h)}" : DescribeAction(r)); return true;
                case IntentKind.Story:
                    Say(Story(r, out var subject), monster: subject); return true;
                case IntentKind.KillCount:
                    var target = it.Monster ?? r.KillCounts.OrderByDescending(k => k.Value).FirstOrDefault().Key;
                    if (target == null || !Db.Monsters.TryGetValue(target, out var mob)) { Say("Which monster? My kill log is empty."); return true; }
                    r.KillCounts.TryGetValue(target, out int kills);
                    Say($"{mob.Name}? {kills:N0} kills in my log.", monster: target); return true;
                case IntentKind.Price:
                    {
                        if (it.Item == null) return false;
                        var m = _s.Exchange.Market(it.Item);
                        int g = _s.Exchange.Guide(it.Item);
                        string trend = "";
                        if (m.History.Count >= 3)
                        {
                            int old = m.History[Math.Max(0, m.History.Count - 7)].Avg;
                            int pct = old > 0 ? (int)Math.Round(100.0 * (g - old) / old) : 0;
                            trend = pct > 4 ? $", up {pct}% this week" : pct < -4 ? $", down {-pct}% this week" : ", pretty stable";
                        }
                        var ask = _s.Exchange.BestAsk(it.Item);
                        Say(m.TotalVolume == 0 && ask == null ? $"haven't seen anyone trade {Item(it.Item)} yet" : $"{Item(it.Item)} goes for about {g}{trend}" + (ask != null ? $", cheapest listing is {ask.Price}" : ""));
                        return true;
                    }
                case IntentKind.Buy: return OfferToSell(r, h, it, delay);
                case IntentKind.Sell: return OfferToBuy(r, h, it, delay);
                case IntentKind.Quest:
                    {
                        var q = it.Quest != null ? Db.Quests[it.Quest] : it.Location != null && Db.Locations[it.Location].RequiresQuest != null ? Db.Quests[Db.Locations[it.Location].RequiresQuest] : null;
                        if (q == null) return false;
                        if (r.Knowledge < 0.3f && !r.QuestDone(q.Id)) { Say("haven't done that one yet"); return true; }
                        var npc = Db.Npcs.TryGetValue(q.StartNpc ?? "", out var nd) ? nd.Name : "the quest giver";
                        var reqs = string.Join(", ", q.Requirements.Select(x => $"{x.Level} {Skill(x.Skill)}").Concat(q.RequiredQuests.Select(x => Db.Quests[x].Name)));
                        string unlock = it.Location != null ? $"you need {q.Name} for that. " : "";
                        Say($"{unlock}talk to {npc} at {Db.LocName(q.StartLocation)}" + (reqs.Length > 0 ? $", needs {reqs}" : ""), q.StartLocation);
                        return true;
                    }
                case IntentKind.Recruit:
                    {
                        // asked along: join the human's party, then follow them and join in with what they do (Brain.FollowLeader)
                        if (r.PartyId > 0 && r.PartyId == h.PartyId)
                        {
                            if (it.Monster != null) { Say(AskToFight(r, it.Monster)); return true; }
                            Say(ChatStyler.Pick(_s.Rng, new[] { "already with you!", "I'm right here lol", "already in your party" })); return true;
                        }
                        var hp = _s.Groups.PartyOf(h);
                        if ((hp == null || hp.Leader == h.Id) && r.World == h.World)
                        {
                            if (hp != null && hp.Members.Count >= Party.MaxSize) { if (to < 0) return false; Say("your party's full"); return true; }
                            if (!_s.Groups.AiAccepts(r, h, "", out var why))
                            {
                                if (to < 0) return false;   // in open chat, only someone who's up for it answers
                                Say(why.StartsWith("busy: ") ? why.Substring(6) : why.Contains("party") ? "already got a group, sorry" : why.Contains("not with") ? "no thanks" : ChatStyler.Pick(_s.Rng, new[] { "busy rn, maybe later", "can't right now sorry", "nah, doing my own thing atm" }));
                                return true;
                            }
                            var shared = _s.Bonds.Memory(r, h);
                            if (shared != null && _s.Rng.Chance(0.35)) Say($"I'm in. like when we {shared.Text}");
                            else Say(it.Skill != null && Db.Skills.ContainsKey(it.Skill) && Db.Skills[it.Skill].Category != SkillCategory.Combat
                                ? ChatStyler.Pick(_s.Rng, new[] { "sure, I'm in", "ok, lead the way", "sounds good, coming" })
                                : ChatStyler.Pick(_s.Rng, new[] { "sure, I'll tag along", "ok, lead the way", "I'm in, coming", "sure, omw" }));
                            _s.Groups.Join(r, hp ?? _s.Groups.CreateParty(h));
                            if (it.Monster != null) Say(AskToFight(r, it.Monster));
                            r.Log(_s.Tick, $"Went along with {h.Name}");
                            _s.Social.Interact(r, h, 0.06f, "");
                            return true;
                        }
                        // in someone else's party: just meet up or train the same thing nearby
                        if (!_s.Rng.Chance(0.25 + r.P.Sociability * 0.5 + r.Rel(h.Id).Affinity)) return false;
                        string skill = it.Skill;
                        if (skill != null && Db.Skills[skill].Category != SkillCategory.Combat && r.Skills.Level(skill) >= 1)
                        {
                            var g = new Goal { Kind = GoalKind.ReachLevel, Skill = skill, Target = r.Skills.Level(skill) + 2, Reason = "training with " + h.Name };
                            var act = Db.Activities.FirstOrDefault(x => x.Location == h.Location && x.Skill == skill && x.Level <= r.Skills.Level(skill));
                            if (act == null) goto meet;   // nothing of that skill where you are: meet you there instead
                            g.Method = act.Id;
                            r.Current = g; r.GoalStartedTick = _s.Tick; r.Goals.Add(g);
                            r.Log(_s.Tick, $"Agreed to train {Skill(skill)} with {h.Name}");
                            Say(ChatStyler.Pick(_s.Rng, new[] { "sure, omw", "I'm in, coming", "ok be there soon" }));
                            _s.Social.Interact(r, h, 0.12f, $"trained {Skill(skill).ToLower()} together");
                            return true;
                        }
                        meet:
                        if (r.Rel(h.Id).Affinity > 0.2f || r.P.Sociability > 0.6f)
                        {
                            if (!GameRules.LocationAccessible(Db, r, h.Location)) { if (to < 0) return false; Say("can't get in there, sorry"); return true; }
                            Meet(r, h, h.Location);
                            Say($"ok, heading to {Db.LocName(h.Location)}");
                            return true;
                        }
                        return false;
                    }
                case IntentKind.Give:
                    return GiveTo(r, h, it, ch, to, Say, delay);
                case IntentKind.Level:
                    {
                        if (to < 0 && ch != ChatChannel.Local && ch != ChatChannel.Party) return false;
                        int me = r.Skills.Level(it.Skill), you = h.Skills.Level(it.Skill);
                        string sk = Skill(it.Skill).ToLower();
                        var g = r.Current;
                        string extra = g != null && g.Kind == GoalKind.ReachLevel && g.Skill == it.Skill ? $", going for {g.Target}{(g.For != null ? " for " + g.For.ToLower() : "")}"
                            : me > you + 4 ? $". you're {you}, right? it gets better" : me < you - 4 ? $". you're way ahead of me, {you}" : you > 1 ? $", about the same as you" : "";
                        Say((me <= 5 ? ChatStyler.Pick(_s.Rng, new[] { $"only {me} {sk} lol", $"{sk}? {me}, barely touched it" }) : ChatStyler.Pick(_s.Rng, new[] { $"{me} {sk}", $"{sk}'s {me}", $"{me} in {sk}" })) + extra);
                        return true;
                    }
                case IntentKind.Favour:
                    return DoFavour(r, h, it, ch, to, s2 => Say(s2));
                case IntentKind.Pact:
                    {
                        if (to < 0 && ch != ChatChannel.Local && ch != ChatChannel.Party && !(r.Rel(h.Id).Friend || r.Rel(h.Id).Outings >= BondSystem.RegularOutings)) return false;
                        var line = _s.Bonds.AskPact(r, h, it.Skill, it.Qty, it.Race, direct: to >= 0 || ch == ChatChannel.Party);
                        if (line == null) return false;
                        Say(line);
                        return true;
                    }
                case IntentKind.Present:
                    {
                        if (to < 0 && ch != ChatChannel.Local && ch != ChatChannel.Party) return false;
                        if (r.Location != h.Location || r.World != h.World) { if (to < 0) return false; Say($"aw thanks, but I'm at {Db.LocName(r.Location)}. hand it over when we meet?"); return true; }
                        if (!_s.Bonds.HumanGives(h, r, it.Item, it.Qty, out var gmsg)) { System(gmsg, h.World); return true; }
                        System(gmsg, h.World);
                        return true;
                    }
                case IntentKind.Recall:
                    {
                        if (to < 0 && ch != ChatChannel.Party && ch != ChatChannel.Local) return false;
                        var mems = r.Rel(h.Id).Memories;
                        var rel = r.Rel(h.Id);
                        if (mems.Count == 0)
                        {
                            if (to < 0) return false;
                            Say(rel.GotItem != null ? $"you gave me {Item(rel.GotItem).ToLower()} once, that was nice. we should actually team up some time" : "hmm, don't think we've done much together yet. wanna fix that?");
                            Propose(r, h.Id, ChatChannel.Private, "party", null);
                            return true;
                        }
                        var m = mems[mems.Count - 1];
                        string ago = Simulation.Duration(_s.Tick - m.Tick);
                        Say(mems.Count > 1 ? $"of course! we {m.Text} {ago} ago. and before that we {mems[_s.Rng.Range(0, mems.Count - 1)].Text}" : $"how could I forget, we {m.Text} {ago} ago");
                        return true;
                    }
                case IntentKind.Wait:
                    {
                        if (to < 0 && ch != ChatChannel.Local) return false;
                        if (r.PartyId > 0 && r.PartyId == h.PartyId) { Say("I'm sticking with you anyway"); return true; }
                        if (!_s.Rng.Chance(0.4 + r.P.Patience * 0.4 + r.Rel(h.Id).Affinity)) { Say("sorry, can't wait around rn"); return true; }
                        Meet(r, h, r.Location);
                        Say($"ok, I'll wait at {Db.LocName(r.Location)}");
                        return true;
                    }
                case IntentKind.Meet:
                    {
                        string where = it.Location ?? h.Location;
                        if (to < 0 && ch != ChatChannel.Local && ch != ChatChannel.Party) return false;
                        if (!GameRules.LocationAccessible(Db, r, where)) { Say("can't get in there, sorry"); return true; }
                        if (!_s.Groups.AiAccepts(r, h, "", out var why2) && !(r.PartyId > 0 && r.PartyId == h.PartyId))
                        { Say(why2.StartsWith("busy: ") ? why2.Substring(6) : why2.Contains("not with") ? "no thanks" : "can't right now, sorry"); return true; }
                        Meet(r, h, where);
                        Say($"ok, see you at {Db.LocName(where)}");
                        return true;
                    }
                case IntentKind.Dismiss:
                    {
                        if (r.PartyId == 0 || r.PartyId != h.PartyId) return false;
                        Say(ChatStyler.Pick(_s.Rng, new[] { "ok, cya! that was fun", "alright, gl out there", "np, see you around", "ok, catch you later" }));
                        _s.Groups.Leave(r, "went their own way");
                        return true;
                    }
                case IntentKind.Duel:
                    Say($"You can fight other adventurers in lawless areas. Opponents must be within {Pvp.LevelRange} combat levels. Losing costs you the items in your pack.");
                    return true;
                case IntentKind.Clan:
                    var clan = _s.Groups.ClanOf(r);
                    Say(clan != null ? $"I'm with {clan.Name}. We've got {clan.Members.Count} members. Look us up in Group." :
                        _s.State.Clans.Count > 0 ? $"I'm independent. Look up {_s.State.Clans[0].Name} in Group." : "No clans yet. You can found one from Group.");
                    return true;
                case IntentKind.Casual:
                    {
                        if (to < 0 && !_s.Rng.Chance(0.25 * r.Chat.Talkativeness)) return false;
                        var line = CasualReply(r, h, it, out var pin, out var topic);
                        if (line == null) return false;
                        Say(line, pin, topic);
                        return true;
                    }
            }
            return false;
        }

        // ---------------- favours ----------------
        /// <summary>
        /// The player asks them to do something: get a skill up ("lvl your cooking"), cook for them, or both. Party members
        /// and friends say yes (it becomes their goal and their own plans wait); strangers mostly don't.
        /// </summary>
        bool DoFavour(Adventurer r, Adventurer h, Intent it, ChatChannel ch, int to, Action<string> Say)
        {
            if (to < 0 && ch != ChatChannel.Local && ch != ChatChannel.Party) return false;
            bool together = r.PartyId > 0 && r.PartyId == h.PartyId;
            var rel = r.Rel(h.Id);
            if (rel.Ignored || rel.Rival) { if (to < 0) return false; Say("lol no"); return true; }
            if (!together && !rel.Friend && rel.Affinity < 0.25f && !_s.Rng.Chance(0.15 + r.P.Cooperation * 0.35 + r.P.Generosity * 0.3))
            { if (to < 0) return false; Say(ChatStyler.Pick(_s.Rng, new[] { "nah sorry, got my own stuff going", "maybe if we team up some time", "can't right now, doing my own thing" })); return true; }
            if (!together && _s.Bonds.Obligation(r, h, out var promised)) { Say(promised); return true; }
            string cookId = SkillIds.Cooking;
            if (it.Cook && h.Ironman) { Say("you're an ironman, you'd have to cook your own lol"); return true; }
            string sk = it.Skill;
            if (sk != null && Db.Skills.TryGetValue(sk, out var sd))
            {
                string name = sd.Name.ToLower();
                if (sd.Category == SkillCategory.Combat)
                {
                    var cg = new Goal { Kind = GoalKind.CombatLevel, Target = r.CombatLevel + 3, Reason = "asked by " + h.Name };
                    _s.Brain.TakeFavour(r, cg, h, $"Agreed to get stronger for {h.Name}");
                    Say($"ok, I'll get some combat levels in. combat {r.CombatLevel} now, back at {cg.Target}");
                    return true;
                }
                int lv = r.Skills.Level(sk);
                if (lv >= 99) { Say($"already 99 {name} lol"); return true; }
                var (target, what) = Milestones.Next(Db, sk, lv, 2, 10, r.Id);
                if (it.Qty > lv && it.Qty <= 99 && it.Qty - lv <= 30) { target = it.Qty; what = null; }
                var g = new Goal { Kind = GoalKind.ReachLevel, Skill = sk, Target = target, For = what, Then = it.Cook ? "food" : null };
                _s.Brain.TakeFavour(r, g, h, $"Agreed to get {sd.Name} to {target} for {h.Name}");
                Say(ChatStyler.Pick(_s.Rng, new[] { $"ok! {name} {lv} now, I'll get it to {target}", $"sure, getting {name} to {target}", $"deal, {target} {name} coming up" })
                    + (it.Cook ? ", then I'll cook for you" : "") + (together ? ". back soon" : ""));
                _s.Social.Interact(r, h, 0.08f, "");
                return true;
            }
            if (it.Cook)
            {
                var food = _s.Brain.FoodTheyCanCook(r);
                int lv = r.Skills.Level(cookId);
                if (food == null || it.Good && lv < 20)
                {
                    Say(food == null ? $"my cooking's only {lv}, can't make anything good yet. want me to train it up first?"
                                     : $"my cooking's only {lv}, best I can do is {Item(food).ToLower()}. want me to train it up first?");
                    Propose(r, h.Id, to >= 0 ? ChatChannel.Private : ch, "trainfor", cookId);
                    return true;
                }
                int have = r.Inv.Count(food) + r.Bank.Count(food);
                _s.Brain.TakeFavour(r, new Goal { Kind = GoalKind.AcquireItem, Item = food, Target = have + Brain.FoodFavourQty, Gift = Brain.FoodFavourQty, Reason = "cooking for " + h.Name },
                                    h, $"Cooking {Brain.FoodFavourQty} {Item(food)} for {h.Name}");
                Say(ChatStyler.Pick(_s.Rng, new[] { $"sure, I'll cook you {Brain.FoodFavourQty} {Item(food).ToLower()}", $"ok, {Brain.FoodFavourQty} {Item(food).ToLower()} coming up", $"I can do {Item(food).ToLower()}, give me a bit" })
                    + (together ? "" : ", I'll bring them to you"));
                _s.Social.Interact(r, h, 0.08f, "");
                return true;
            }
            return false;
        }

        // ---------------- small talk ----------------
        /// <summary>The last kind of small-talk line each adventurer said to the player, and when (not saved: a fresh chat after a reload is fine).</summary>
        readonly Dictionary<int, (string kind, long tick)> _smallTalk = new Dictionary<int, (string, long)>();
        /// <summary>When each adventurer last brought up each topic with the player: a topic waits a while before it comes up again.</summary>
        readonly Dictionary<string, long> _topicSaid = new Dictionary<string, long>();

        static readonly string[] Shrugs = { " lol ", " lmao ", " haha ", " hah ", " ok ", " okay ", " k ", " kk ", " nice ", " cool ", " yeah ", " yea ", " ya ", " yep ", " true ",
                                            " same ", " fair ", " gl ", " good luck ", " np ", " sure ", " ah ", " oh ", " hmm ", " wow ", " damn ", " xd ", " gg ", " ikr ", " right " };

        /// <summary>
        /// A reply to chat that isn't a request: an answer to their own last question if that's what this is, a reaction to
        /// "lol"/"nice", their own news when asked back, or a line about what they or you are really doing. Never the same
        /// kind of line twice running, so a conversation moves on instead of looping.
        /// </summary>
        string CasualReply(Adventurer r, Adventurer h, Intent it, out string pin, out string monster)
        {
            pin = null; monster = null;
            var t = " " + Regex.Replace((it.Raw ?? "").ToLowerInvariant(), @"[^\w']+", " ").Trim() + " ";
            int words = t.Trim().Length == 0 ? 0 : t.Trim().Split(' ').Length;
            _smallTalk.TryGetValue(r.Id, out var last);
            bool recent = last.kind != null && _s.Tick - last.tick < 15 * Simulation.TicksPerMinute;
            string said = null;
            string Topic(string kind) => kind == "asked" ? "goal" : kind;   // "what are you chasing" is about their goal too
            string Mark(string kind, string line) { _smallTalk[r.Id] = (kind, _s.Tick); _topicSaid[r.Id + ":" + Topic(kind)] = _s.Tick; return line; }
            bool Fresh(string kind) => !_topicSaid.TryGetValue(r.Id + ":" + Topic(kind), out var at) || _s.Tick - at > 20 * Simulation.TicksPerMinute;

            // 1. they just asked what you're chasing: this is the answer
            if (recent && last.kind == "asked")
            {
                if (it.Skill != null && Db.Skills.ContainsKey(it.Skill))
                {
                    int you = h.Skills.Level(it.Skill), me = r.Skills.Level(it.Skill);
                    string sk = Skill(it.Skill);
                    string compare = me > you + 2 ? $"I'm {me}, it gets better" : me < you - 2 ? $"you're ahead of me there, I'm only {me}" : "we're about the same lol";
                    string how = null;
                    var spot = me > you ? BestSpotFor(it.Skill, h, r.Knowledge, out how) : null;
                    if (spot != null) { pin = spot; return Mark("answered", $"{you} {sk}, nice. {compare}. {Db.LocName(spot)} is good for you right now{(how != null ? $" ({how})" : "")}"); }
                    return Mark("answered", ChatStyler.Pick(_s.Rng, new[] { $"{sk} at {you}, nice. {compare}", $"ooh {sk}. {compare}", $"nice, {sk} is a good one. {compare}" }));
                }
                if (words > 0 && !Shrugs.Any(s => t == s))
                    return Mark("answered", ChatStyler.Pick(_s.Rng, new[] { "sounds good, gl with it", "nice, that's a solid plan", "ha, fair enough. gl!", "respect. tell me when you get there" }));
            }

            // 2. a quick "lol" / "nice" / "ok": a quick reaction back, not a speech (and not every time)
            if (words <= 3 && Shrugs.Any(s => t.Contains(s)))
            {
                if (recent && last.kind == "shrug") return null;   // two shrugs in a row: the conversation's run its course
                return Mark("shrug", ChatStyler.Pick(_s.Rng, new[] { "haha", "yeah", "ikr", "for real", "true", ":)", "lol yeah" }));
            }

            // 3. "you?" / "what about you": their own news
            if (t.Contains(" you ") && (t.Contains(" what about ") || t.Contains(" how about ") || t.Contains(" and you ") || t.Trim() == "you" || t.Contains(" hbu ") || t.Contains(" wbu ") || t.Contains(" u ")))
                said = "me";

            string storyMonster = null;
            var options = new List<(string kind, Func<string> line)>();
            string Doing(Adventurer a) => a.Action.Kind == ActionKind.None ? null : DescribeAction(a);
            bool asks = r.Current != null && r.P.Ambition > 0.5f && said == null;   // the ambitious ask back about your goal
            if (r.Current != null && !asks) options.Add(("goal", () => GoalTalk(r, h)));
            if (Doing(r) != null) options.Add(("doing", () => ChatStyler.Pick(_s.Rng, new[] { $"just {DescribeAction(r)} rn", $"{DescribeAction(r)}, the usual", $"been {DescribeAction(r)} for a bit" })));
            if (said == null)
            {
                if (r.History.Count > 0) options.Add(("story", () => Story(r, out storyMonster)));
                if (Doing(h) != null) options.Add(("you", () => ChatStyler.Pick(_s.Rng, new[] { $"how's the {DescribeAction(h)} going?", $"getting much from the {DescribeAction(h)}?" })));
                var best = Db.SkillList.Where(s => s.Id != SkillIds.Constitution).OrderByDescending(s => h.Skills.Level(s.Id)).First();
                options.Add(("you", () => $"your {Skill(best.Id).ToLower()}'s {h.Skills.Level(best.Id)} right? that's your best one"));
                if (asks)
                    options.Add(("asked", () => $"{GoalTalk(r, h)}. " + ChatStyler.Pick(_s.Rng, new[] { "what are you working on?", "what are you training these days?", "what are you up to lately?" })));
            }
            if (options.Count == 0) return Mark("place", $"I'm around {Db.LocName(r.Location ?? Db.SpawnLocation)}, not up to much. you?");
            // nothing they've said lately, and never the same kind of line twice running
            var pick = options.Where(o => Fresh(o.kind) && (!recent || o.kind != last.kind)).ToList();
            if (pick.Count == 0) pick = options.Where(o => o.kind != "asked" && o.kind != "goal" && (!recent || o.kind != last.kind)).ToList();   // never the same question again so soon
            if (pick.Count == 0) return Mark("shrug", ChatStyler.Pick(_s.Rng, new[] { "haha yeah", "true", "mhm", "lol" }));
            var chosen = pick[_s.Rng.Range(0, pick.Count)];
            var text = Mark(chosen.kind, chosen.line());
            monster = storyMonster;
            return text;
        }

        string DescribeAction(Adventurer a)
        {
            var act = a.Action;
            switch (act.Kind)
            {
                case ActionKind.Gather: return $"{Db.Nodes[act.Target].Skill} {Db.Nodes[act.Target].Name.ToLower()}s at {Db.LocName(act.Location)}";
                case ActionKind.Fight: return Delving.IsDelve(act) ? $"delving in the {Db.Nodes[act.DelveNode].Name.ToLower()}" : $"killing {Db.Monsters[act.Target].Name.ToLower()}s at {Db.LocName(act.Location)}";
                case ActionKind.Craft: return Db.Pretty(Db.Recipes[act.Target]).ToLower();
                case ActionKind.Travel: return $"walking to {Db.LocName(act.Location)}";
                case ActionKind.Bank: return "banking";
                case ActionKind.Exchange: return "trading at the Tradehall";
                case ActionKind.Socialize: return $"hanging out at {Db.LocName(a.Location)}";
            }
            return "not much";
        }

        /// <summary>
        /// Where the asker should train a skill. Advice uses the responder's knowledge (veterans name the best unlocked
        /// method, beginners something they know) but only suggests places the asker can actually use. Returns null with
        /// <paramref name="how"/> set when the skill is trained anywhere (fletching, brewing...), and null with no how when unknown.
        /// </summary>
        public string BestSpotFor(string skill, Adventurer asker, float knowledge, out string how)
        {
            how = null;
            if (skill == null || !Db.Skills.TryGetValue(skill, out var sd)) return null;
            int level = asker.Skills.Level(skill);
            string here = asker.Location ?? Db.SpawnLocation;
            if (skill == GameRules.SlayingSkill)
            {
                var boards = Db.LocationList.Where(l => l.Stations.Contains(GameRules.TaskBoard) && GameRules.LocationAccessible(Db, asker, l.Id)).Select(l => l.Id).ToList();
                if (boards.Count == 0) return null;
                how = "grab a task from the task board";
                return Db.NearestOf(here, boards);
            }
            string Describe(ActivityDef a) => a.Kind == ActivityKind.Combat ? $"{Db.Monsters[a.Target].Name}s" : a.Name.Split('(')[0].Trim().ToLower();
            List<ActivityDef> acts;
            if (sd.Category == SkillCategory.Combat)
                acts = Db.Activities.Where(a => a.Kind == ActivityKind.Combat && a.Level <= Math.Max(3, asker.CombatLevel + 2)
                                                && GameRules.CanFight(Db, asker, Db.Monsters[a.Target])).ToList();
            else
                acts = Db.Activities.Where(a => a.Skill == skill && a.Level <= level && (a.Kind == ActivityKind.Gather || a.Kind == ActivityKind.Craft)).ToList();
            var located = acts.Where(a => a.Location != null && GameRules.LocationAccessible(Db, asker, a.Location)).ToList();
            if (located.Count == 0)
            {
                // trained with a tool anywhere (fletching, brewing, burning logs...)
                var anywhere = acts.Where(a => a.Location == null).OrderByDescending(a => a.Level).FirstOrDefault();
                if (anywhere != null) { how = Describe(anywhere); return null; }
                // nothing unlocked yet: point at the first way in and say when it opens up
                var first = Db.Activities.Where(a => a.Skill == skill && a.Location != null && GameRules.LocationAccessible(Db, asker, a.Location)).OrderBy(a => a.Level).FirstOrDefault();
                if (first == null) return null;
                how = $"{Describe(first)} once you're level {first.Level}";
                return first.Location;
            }
            // the best unlocked method; among equally good ones, the nearest (the forge in town, not one at the far outpost)
            var pick = knowledge > 0.5f ? located.OrderByDescending(a => a.Level).ThenBy(a => Db.Distance(here, a.Location)).First() : located[_s.Rng.Range(0, located.Count)];
            how = Describe(pick);
            // a recipe can be made at any of its stations: name the nearest one the asker can reach
            if (pick.Kind == ActivityKind.Craft && Db.Recipes.TryGetValue(pick.Target, out var rc) && rc.Station != "none" && Db.StationLocations.TryGetValue(rc.Station, out var at))
            {
                var near = Db.NearestOf(here, at.Where(l => GameRules.LocationAccessible(Db, asker, l.Id)).Select(l => l.Id));
                if (near != null) return near;
            }
            return pick.Location;
        }

        // ===================== promises and proposals =====================
        readonly List<Proposal> _proposals = new List<Proposal>();
        static readonly string[] YesWords = { " yes ", " yeah ", " yep ", " yup ", " sure ", " ok ", " okay ", " k ", " im in ", " i'm in ", " count me in ",
            " me ", " sounds good ", " lets do it ", " let's do it ", " down ", " why not ", " ya ", " ye ", " lets go ", " let's go ", " definitely ", " absolutely " };
        static readonly string[] NoWords = { " no ", " nah ", " nope ", " no thanks ", " not now ", " maybe later ", " can't ", " cant ", " pass " };

        /// <summary>An AI asked something a plain "yes" should make happen (training together, a raid spot).</summary>
        public void Propose(Adventurer from, int to, ChatChannel ch, string kind, string target)
        {
            _proposals.RemoveAll(p => p.From == from.Id || _s.Tick - p.Tick > Simulation.TicksPerMinute * 10);
            _proposals.Add(new Proposal { From = from.Id, To = to, Channel = ch, World = from.World, Tick = _s.Tick, Kind = kind, Target = target });
        }

        /// <summary>A short yes or no to an AI's recent proposal: the AI does what it offered, or lets it go.</summary>
        bool AnswerProposal(Adventurer h, ChatChannel ch, int toId, string text)
        {
            var t = " " + Regex.Replace((text ?? "").ToLowerInvariant().Replace('’', '\''), @"[^\w']+", " ").Trim() + " ";
            if (t.Trim().Split(' ').Length > 6) return false;   // a longer message is about something else
            bool yes = YesWords.Any(t.Contains), no = NoWords.Any(t.Contains);
            if (yes == no) return false;
            _proposals.RemoveAll(p => _s.Tick - p.Tick > Simulation.TicksPerMinute * 10);
            var prop = _proposals.Where(p => p.World == h.World && (toId >= 0 ? p.From == toId && p.To == h.Id : p.To < 0 && p.Channel == ch))
                .OrderByDescending(p => p.Tick).FirstOrDefault();
            if (prop == null || !_s.ById.TryGetValue(prop.From, out var ai)) return false;
            if (prop.To < 0 && no) return false;   // nobody answers a "no" to an open call
            _proposals.Remove(prop);
            void Reply(string s) => Post(ai, ChatChannel.Private, s, Delay(ai, 3, 12), h.Id);
            if (!ai.Online || ai.World != h.World) { System($"{ai.Name} isn't in your world any more."); return true; }
            if (no) { Reply(prop.Kind == "race" ? ChatStyler.Pick(_s.Rng, new[] { "scared? lol. I'll beat you anyway", "fine, I'll still get there first" }) : ChatStyler.Pick(_s.Rng, new[] { "np, another time", "all good", "ok, maybe later" })); return true; }
            switch (prop.Kind)
            {
                case "race":
                    {
                        var bits = (prop.Target ?? "").Split(':');
                        if (bits.Length != 2 || !int.TryParse(bits[1], out int goal)) return true;
                        Reply(_s.Bonds.AskPact(ai, h, bits[0], goal, race: true, direct: true, theyAsked: true));
                        return true;
                    }
                case "trainfor":
                    {
                        var (target, what) = Milestones.Next(Db, prop.Target, ai.Skills.Level(prop.Target), 2, 10, ai.Id);
                        _s.Brain.TakeFavour(ai, new Goal { Kind = GoalKind.ReachLevel, Skill = prop.Target, Target = target, For = what, Then = "food" }, h, $"Agreed to get {Skill(prop.Target)} to {target} for {h.Name}");
                        Reply($"ok, {Skill(prop.Target).ToLower()} to {target} first, then I'll cook for you");
                        return true;
                    }
                case "train":
                case "party":
                    {
                        if (ai.PartyId > 0 && ai.PartyId == h.PartyId) { Reply("we're already together lol"); return true; }
                        var hp = _s.Groups.PartyOf(h);
                        if (ai.PartyId > 0 || hp != null && (hp.Leader != h.Id || hp.Members.Count >= Party.MaxSize))
                        { Reply(ai.PartyId > 0 ? "ah, I just joined a group, sorry" : "looks like you've got a group already, another time"); return true; }
                        _s.Groups.Join(ai, hp ?? _s.Groups.CreateParty(h));
                        ai.Log(_s.Tick, $"Teamed up with {h.Name}");
                        Reply(ai.Location == h.Location ? "nice, let's go" : "nice! coming to you");
                        return true;
                    }
                case "raid":
                    {
                        var party = _s.Groups.PartyOf(ai);
                        var lead = party != null && _s.ById.TryGetValue(party.Leader, out var l) ? l : ai;
                        if (party != null && party.Purpose != "raid:" + prop.Target) { Reply("sorry, plans changed"); return true; }
                        if (h.PartyId > 0 && h.PartyId == ai.PartyId) { Reply("you're already in!"); return true; }
                        if (!_s.Groups.Invite(lead, h, "raid:" + prop.Target, out var msg)) { Reply(msg.Contains("full") ? "sorry, we're full now" : "can't invite you right now, sorry"); return true; }
                        Reply("invited you, accept in Group");
                        return true;
                    }
            }
            return false;
        }

        /// <summary>Agree to meet: go there and wait a while (Brain.KeepMeeting).</summary>
        void Meet(Adventurer r, Adventurer h, string loc)
        {
            r.PendingMeetWith = h.Id; r.PendingMeetLocation = loc;
            r.PendingMeetUntil = _s.Tick + (long)(Db.Distance(r.Location ?? Db.SpawnLocation, loc) * 3) + Simulation.TicksPerMinute * 10;
            r.Log(_s.Tick, $"Agreed to meet {h.Name} at {Db.LocName(loc)}");
        }

        /// <summary>
        /// "Can you spare some food?": real items from their pack, given face to face, if they have spare and like you
        /// enough; otherwise an honest no (or an offer to sell, for people who don't know you well).
        /// </summary>
        bool GiveTo(Adventurer r, Adventurer h, Intent it, ChatChannel ch, int to, Action<string, string, string> say, long delay)
        {
            void Say(string s) => say(s, null, null);
            if (to < 0 && ch != ChatChannel.Local && ch != ChatChannel.Party) return false;   // ask someone directly or nearby
            string item = it.Item;
            bool fighting = r.Action.Kind == ActionKind.Fight || r.Current != null && (r.Current.Kind == GoalKind.CombatLevel || r.Current.Kind == GoalKind.Raid);
            if (item == null && it.Food)
                item = r.Inv.Slots.Where(x => (Db.Item(x.Id)?.Heal ?? 0) > 0).OrderByDescending(x => x.Qty).Select(x => x.Id).FirstOrDefault();
            if (item == null) { if (to < 0) return false; Say(it.Food ? "no food on me, sorry" : "give you what?"); return true; }
            if (item == "coins") { Say("can't spare coins, sorry"); return true; }
            bool food = (Db.Item(item)?.Heal ?? 0) > 0;
            int carried = r.Inv.Count(item);
            int spare = food ? carried - (fighting ? 6 : 0) : _s.Brain.KeepList(r).Contains(item) ? 0 : carried;
            if (spare <= 0)
            {
                if (to < 0) return false;
                Say(carried > 0 ? $"need my {Item(item).ToLower()} myself, sorry" : r.Bank.Count(item) > 0 ? $"my {Item(item).ToLower()} is in the bank, sorry" : $"don't have any {Item(item).ToLower()}, sorry");
                return true;
            }
            var rel = r.Rel(h.Id);
            bool owes = rel.GotValue > rel.GaveValue;   // you helped them before
            bool gift = rel.Friend || rel.Affinity > 0.3f || r.P.Generosity > 0.65f || owes;
            if (!gift) return OfferToSell(r, h, new Intent { Kind = IntentKind.Buy, Item = item, Qty = it.Qty }, delay) || (to >= 0 && Reply("nah, sorry"));
            if (r.Location != h.Location || r.World != h.World)
            {
                Meet(r, h, r.Location);
                Say($"got some, come find me at {Db.LocName(r.Location)} and ask again");
                return true;
            }
            int want = Math.Min(spare, it.Qty > 0 ? it.Qty : food ? 5 : Math.Min(spare, Db.Item(item).Stackable ? 10 : 1));
            int got = h.Inv.Add(Db, item, want);
            if (got <= 0) { Say("your pack's full"); return true; }
            r.Inv.Remove(item, got);
            long worth = (long)_s.Exchange.Guide(item) * got;
            rel.GaveValue += worth; var back = h.Rel(r.Id); back.GotValue += worth; back.GotItem = item;
            r.Log(_s.Tick, $"Gave {got} {Item(item)} to {h.Name}");
            _s.Social.Interact(r, h, 0.08f, $"shared {Item(item).ToLower()}");
            System($"{r.Name} gave you {got} {Item(item)}.", h.World);
            Say(owes && rel.GotItem != null ? $"you gave me {Item(rel.GotItem).ToLower()} before, of course. here" : ChatStyler.Pick(_s.Rng, new[] { "here you go", "there you go, gl", "np, take these" }));
            return true;
            bool Reply(string s) { Say(s); return true; }
        }

        // ===================== player-to-player trading via chat =====================
        bool OfferToSell(Adventurer r, Adventurer h, Intent it, long delay)
        {
            if (it.Item == null) return false;
            int have = r.Inv.Count(it.Item) + r.Bank.Count(it.Item);
            if (have <= 0 || _s.Brain.KeepList(r).Contains(it.Item)) return false;
            int qty = Math.Min(have, it.Qty > 0 ? it.Qty : have);
            int each = (int)Math.Ceiling(_s.Exchange.Guide(it.Item) * (1.0 + 0.12 * r.P.Competitiveness - 0.05 * r.P.Generosity));
            if (it.Price > 0 && it.Price >= each * 0.9) each = Math.Max(it.Price, (int)(each * 0.95));
            var offer = NewOffer(r, h, it.Item, qty, each * qty, sellerIsAi: true);
            Post(r, ChatChannel.Trade, $"I have {qty} {Item(it.Item)}, {each} each ({each * qty:N0} total). meet me at {Db.LocName(offer.MeetLocation)}?", delay, -1, offer.Id);
            return true;
        }

        bool OfferToBuy(Adventurer r, Adventurer h, Intent it, long delay)
        {
            if (it.Item == null || r.Ironman) return false;
            bool wants = r.PlanText.Contains(Db.ItemName(it.Item)) || r.Likes.Get0("merchant") > 0.5f;
            if (!wants) return false;
            int qty = it.Qty > 0 ? it.Qty : Math.Max(1, h.Inv.Count(it.Item) + h.Bank.Count(it.Item));
            int each = (int)Math.Floor(_s.Exchange.Guide(it.Item) * (0.9 + 0.08 * r.P.Generosity));
            if (it.Price > 0 && it.Price <= each * 1.1) each = it.Price;
            long total = (long)each * qty;
            if (r.Coins < total) { qty = (int)(r.Coins / Math.Max(1, each)); total = (long)each * qty; }
            if (qty <= 0) return false;
            var offer = NewOffer(r, h, it.Item, qty, (int)total, sellerIsAi: false);
            Post(r, ChatChannel.Trade, $"I'll take {qty} {Item(it.Item)} for {each} each. meet at {Db.LocName(offer.MeetLocation)}?", delay, -1, offer.Id);
            return true;
        }

        TradeOffer NewOffer(Adventurer ai, Adventurer h, string item, int qty, int price, bool sellerIsAi)
        {
            var o = new TradeOffer
            {
                Id = _s.State.NextOfferId++, From = ai.Id, To = h.Id, Item = item, Qty = qty, Price = price, SellerIsFrom = sellerIsAi,
                ExpiresTick = _s.Tick + Simulation.TicksPerMinute * 15, MeetLocation = Db.NearestExchange(ai.Location) ?? Db.SpawnLocation
            };
            _s.State.Offers.Add(o);
            return o;
        }

        /// <summary>The human accepts: the AI walks to the meeting place (a real commitment it will honour).</summary>
        public bool AcceptOffer(int id, out string msg)
        {
            var o = _s.State.Offers.FirstOrDefault(x => x.Id == id && !x.Resolved);
            msg = null;
            if (o == null) { msg = "That offer is no longer available."; return false; }
            var ai = _s.ById[o.From];
            if (!ai.Online) { msg = $"{ai.Name} has logged off."; o.Resolved = true; o.Outcome = "logged off"; return false; }
            var hum = _s.ById[o.To];
            var seller = o.SellerIsFrom ? ai : hum; var buyer = o.SellerIsFrom ? hum : ai;
            if (seller == ai && ai.Inv.Count(o.Item) + ai.Bank.Count(o.Item) < o.Qty)
            { o.Resolved = true; o.Outcome = "seller no longer has the items"; Post(ai, ChatChannel.Private, "ah sorry, they're gone already", 3, o.To); msg = $"{ai.Name} doesn't have them anymore."; return false; }
            if (buyer == ai && ai.Coins < o.Price)
            { o.Resolved = true; o.Outcome = "buyer couldn't pay"; Post(ai, ChatChannel.Private, "sorry, can't afford it any more", 3, o.To); msg = $"{ai.Name} can't pay that any more."; return false; }
            o.Accepted = true;
            o.ExpiresTick = _s.Tick + Simulation.TicksPerMinute * 20;
            ai.PendingMeetWith = o.To; ai.PendingMeetLocation = o.MeetLocation;
            ai.Log(_s.Tick, $"Agreed to trade with {_s.ById[o.To].Name} at {Db.LocName(o.MeetLocation)}");
            Post(ai, ChatChannel.Private, $"cool, heading to {Db.LocName(o.MeetLocation)} now", Delay(ai, 5, 20), o.To);
            return true;
        }

        public bool CanCompleteOffer(TradeOffer o) =>
            o != null && o.Accepted && !o.Resolved && _s.ById.TryGetValue(o.From, out var ai) && ai.Online && ai.Location == o.MeetLocation && ai.Action.Kind != ActionKind.Travel
            && _s.Human != null && _s.Human.Location == o.MeetLocation;

        /// <summary>Executes an agreed face-to-face trade. Both sides must still have what they promised.</summary>
        public bool CompleteOffer(int id, out string msg)
        {
            var o = _s.State.Offers.FirstOrDefault(x => x.Id == id);
            msg = null;
            if (!CanCompleteOffer(o)) { msg = "You both need to be at the meeting place."; return false; }
            var ai = _s.ById[o.From]; var h = _s.ById[o.To];
            var seller = o.SellerIsFrom ? ai : h; var buyer = o.SellerIsFrom ? h : ai;
            int stock = seller.Inv.Count(o.Item) + seller.Bank.Count(o.Item);
            if (stock < o.Qty)
            {
                o.Resolved = true; o.Outcome = "seller no longer has the items";
                if (seller == ai) Post(ai, ChatChannel.Private, "ah sorry, I sold them already", 3, h.Id);
                msg = seller == ai ? $"{ai.Name} doesn't have them anymore." : "You don't have the items any more."; return false;
            }
            if (buyer.Coins < o.Price) { o.Resolved = true; o.Outcome = "buyer couldn't pay"; msg = "Not enough coins."; return false; }
            _s.PayCoins(buyer, o.Price, true);
            int fromInv = seller.Inv.Remove(o.Item, o.Qty);
            seller.Bank.Remove(o.Item, o.Qty - fromInv);
            int got = buyer.Inv.Add(Db, o.Item, o.Qty);
            if (got < o.Qty) buyer.Bank.Add(Db, o.Item, o.Qty - got);
            buyer.CollectionLog.Add(o.Item);
            _s.ReceiveCoins(seller, o.Price, false);
            o.Resolved = true; o.Outcome = "completed";
            ai.PendingMeetWith = 0; ai.PendingMeetLocation = null;
            _s.Social.Interact(ai, h, 0.2f, $"traded {Item(o.Item)}");
            _s.Publish(new SimEvent { Type = SimEventType.TradeCompleted, Actor = buyer.Id, Other = seller.Id, Item = o.Item, Qty = o.Qty, Value = o.Price / Math.Max(1, o.Qty), World = h.World, Text = "direct" });
            Post(ai, ChatChannel.Private, ChatStyler.Pick(_s.Rng, new[] { "ty!", "pleasure doing business", "thanks, gl!" }), 3, h.Id);
            return true;
        }

        void ExpireOffers()
        {
            foreach (var o in _s.State.Offers.Where(x => !x.Resolved && x.ExpiresTick <= _s.Tick))
            {
                o.Resolved = true; o.Outcome = "expired";
                if (_s.ById.TryGetValue(o.From, out var ai) && ai.PendingMeetWith == o.To) { ai.PendingMeetWith = 0; ai.PendingMeetLocation = null; if (o.Accepted) Post(ai, ChatChannel.Private, "waited a while, gotta go", 2, o.To); }
            }
            _s.State.Offers.RemoveAll(o => o.Resolved && _s.Tick - o.ExpiresTick > Simulation.TicksPerHour);
        }

        // ===================== intent recognition (local, no LLM) =====================
        /// <summary>A skill named with a typo ("cokking", "fishng"): one letter off for short names, two for long ones.</summary>
        string FuzzySkill(string t)
        {
            foreach (var w in t.Split(' ').Where(w => w.Length >= 5))
                foreach (var s in Db.SkillList)
                {
                    var n = s.Name.ToLowerInvariant();
                    if (Math.Abs(n.Length - w.Length) > 2 || n[0] != w[0]) continue;
                    if (Edits(w, n) <= (n.Length >= 8 ? 2 : 1)) return s.Id;
                }
            return null;
        }

        static int Edits(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }

        static readonly Regex Num = new Regex(@"(\d+)\s*(k|m)?\b", RegexOptions.Compiled);

        public Intent Parse(string raw)
        {
            var t = " " + Regex.Replace((raw ?? "").ToLowerInvariant().Replace('’', '\''), @"[^\w']+", " ").Trim() + " ";
            t = t.Replace(" essense ", " essence ").Replace(" alters ", " altar ").Replace(" alter ", " altar ").Replace(" altars ", " altar ");
            var it = new Intent { Raw = raw };
            // entities (longest names first)
            foreach (var d in Db.Items.Values.OrderByDescending(x => x.Name.Length))
            {
                var n = d.Name.ToLowerInvariant();
                if (t.Contains(" " + n + " ") || t.Contains(" " + n + "s ") || t.Contains(" " + n + "es ")) { it.Item = d.Id; break; }
            }
            if (it.Item == null)
                foreach (var d in Db.Items.Values.OrderByDescending(x => x.Name.Length))
                {
                    var words = d.Name.ToLowerInvariant().Split(' ');
                    if (words.Length > 1 && t.Contains(" " + words[words.Length - 1] + " ") && t.Contains(" " + words[0] + " ")) { it.Item = d.Id; break; }
                }
            foreach (var s in Db.SkillList) if (t.Contains(" " + s.Name.ToLowerInvariant()) || t.Contains(" " + s.Id + " ")) { it.Skill = s.Id; break; }
            if (it.Skill == null)
            {
                if (t.Contains(" mine ") || t.Contains(" mining")) it.Skill = SkillIds.Mining;
                else if (t.Contains(" fish")) it.Skill = SkillIds.Fishing;
                else if (t.Contains(" chop") || t.Contains(" wc ")) it.Skill = SkillIds.Woodcutting;
                else if (t.Contains(" cook")) it.Skill = SkillIds.Cooking;
                else if (t.Contains(" smith") || t.Contains(" smelt")) it.Skill = SkillIds.Smithing;
                else if (t.Contains(" combat ") || t.Contains(" att ") || t.Contains(" str ")) it.Skill = SkillIds.Attack;
                // common short names for the newer skills
                else if (t.Contains(" slayer") || t.Contains(" slay")) it.Skill = "slaying";
                else if (t.Contains(" con ") || t.Contains(" construct") || t.Contains(" build")) it.Skill = "construction";
                else if (t.Contains(" summon")) it.Skill = "summoning";
                else if (t.Contains(" div ") || t.Contains(" wisp")) it.Skill = "divination";
                else if (t.Contains(" invent")) it.Skill = "invention";
                else if (t.Contains(" arch ") || t.Contains(" arch?") || t.Contains(" dig")) it.Skill = "archaeology";
                else if (t.Contains(" necro") || t.Contains(" ritual")) it.Skill = "necromancy";
                else if (t.Contains(" dung") || t.Contains(" delv")) it.Skill = "delving";
                else if (t.Contains(" sail") || t.Contains(" boat")) it.Skill = "sailing";
                else if (t.Contains(" rc ") || t.Contains(" runecraft")) it.Skill = "runebinding";
                else if (t.Contains(" herb")) it.Skill = "herbalism";
                else it.Skill = FuzzySkill(t);
            }
            // "mine iron", "chop maples", "catch lobster": a skill verb plus a material names the gathered item
            if (it.Item == null && it.Skill != null)
                foreach (var n in Db.Nodes.Values.Where(n => n.Skill == it.Skill))
                    foreach (var prod in n.Products)
                    {
                        var words = Db.ItemName(prod).ToLowerInvariant().Split(' ').Where(w => w != "raw" && w != "ore" && w != "logs" && w.Length > 2);
                        if (words.Any(w => t.Contains(" " + w + " ") || t.Contains(" " + w + "s "))) { it.Item = prod; break; }
                    }
            foreach (var l in Db.LocationList.OrderByDescending(x => x.Name.Length)) if (t.Contains(" " + l.Name.ToLowerInvariant())) { it.Location = l.Id; break; }
            foreach (var q in Db.QuestList) if (t.Contains(q.Name.ToLowerInvariant())) { it.Quest = q.Id; break; }
            foreach (var m in Db.Monsters.Values.OrderByDescending(x => x.Name.Length))
            {
                string nm = m.Name.ToLowerInvariant();
                if (t.Contains(" " + nm) || nm.EndsWith("man") && t.Contains(" " + nm.Substring(0, nm.Length - 3) + "men")) { it.Monster = m.Id; break; }   // "highwaymen" too
            }
            var nums = Num.Matches(t).Cast<Match>().Select(m => (int)(int.Parse(m.Groups[1].Value) * (m.Groups[2].Value == "k" ? 1000 : m.Groups[2].Value == "m" ? 1000000 : 1))).ToList();
            bool each = t.Contains(" ea ") || t.Contains(" each") || t.Contains("ea ") || t.Contains(" per ");
            if (nums.Count >= 2) { it.Qty = nums[0]; it.Price = nums[1]; }
            else if (nums.Count == 1) { if (each) it.Price = nums[0]; else it.Qty = nums[0]; }

            bool Has(params string[] keys) => keys.Any(k => t.Contains(k));
            it.Station = Db.StationLocations.Keys.Where(s => t.Contains(" " + s.Replace('_', ' ') + " ")).OrderByDescending(s => s.Length).FirstOrDefault();
            if (it.Item == null && Has(" essence ") && Db.Items.ContainsKey("rune_essence")) it.Item = "rune_essence";
            bool aimed = it.Skill != null && it.Qty >= 2 && it.Qty <= 99 && Has(" to ", " lvl", " level ", " first ");
            if (aimed && Has(" race ", " race you", " first to ", " challenge", " bet you", " beat you", " bet i "))
            { it.Kind = IntentKind.Pact; it.Race = true; }
            else if (aimed && Has(" both ", " together", " with me", " pact ", " same time", " goal ", " lets get", " let's get", " we get "))
                it.Kind = IntentKind.Pact;
            // asking them to do something for you: train a skill, cook for you
            else if (Has(" make me", " cook me", " cook for me", " cook us", " make us", " can you cook", " could you cook", " supply food", " supply me", " you supply", " bring me food", " make some food", " cook some food")
                     && (Has(" food", " cook", " eat", " fish ", " meat ") || it.Item != null && (Db.Item(it.Item)?.Heal ?? 0) > 0))
            { it.Kind = IntentKind.Favour; it.Cook = true; it.Good = Has(" good ", " better ", " decent ", " best ", " real "); if (Has(" lvl ", " level ", " train ", " get your ")) it.Skill = it.Skill ?? SkillIds.Cooking; }
            else if (it.Skill != null && Has(" you to lvl", " you to level", " you to train", " u to lvl", " u to level", " u to train", " can you lvl", " can you level", " can you train", " could you train",
                                            " could you level", " can u lvl", " can u level", " can u train", " go train", " go level", " go lvl", " get your", " level your", " lvl your", " train your", " work on your", " raise your"))
            { it.Kind = IntentKind.Favour; it.Cook = Has(" food", " supply", " cook for", " feed "); }
            else if (it.Skill != null && Has(" your ", " ur ", " u ") && Has(" lvl", " level", " what is", " what's", " whats", " how high", " how good", " at?", " at ")
                     && !Has(" how do u", " how do you", " how would u", " how would you", " how should i", " how can i", " how do i", " how to "))
                it.Kind = IntentKind.Level;
            else if (Has(" stop following", " stop follow", " dont follow", " don't follow", " you can go", " go do your own", " do your own thing",
                    " leave the party", " leave my party", " leave the group", " go solo", " dismissed ")) it.Kind = IntentKind.Dismiss;
            else if (Has(" follow me", " party up", " group up", " join my party", " join my group", " join the party", " tag along", " come along",
                         " come with me", " lets go together", " let's go together", " adventure together", " team up", " duo ")) it.Kind = IntentKind.Recruit;
            else if (Has(" wait for me", " wait here", " wait there", " hold on", " stay there", " stay here", " wait up")) it.Kind = IntentKind.Wait;
            else if (Has(" meet me", " meet up", " meet you", " meet at")) it.Kind = IntentKind.Meet;
            else if (Has(" give me", " spare ", " lend me", " can i have", " could i have", " share some", " hand me", " gimme ", " got any spare", " can i get some", " could you give"))
            { it.Kind = IntentKind.Give; it.Food = Has(" food", " something to eat", " fish ", " meat "); }
            else if (it.Item != null && Has(" here have ", " here take ", " take these", " take this", " take my ", " have these", " have this", " have some ", " have my ",
                                            " giving you", " for you ", " you can have", " i'll give you", " ill give you", " a gift", " gift you"))
                it.Kind = IntentKind.Present;
            else if (Has(" remember when", " remember that", " remember the", " do you remember", " good times", " last time we", " what have we done")) it.Kind = IntentKind.Recall;
            else if (Has(" help me kill", " help me fight", " help me out", " help me with", " need help killing", " need help fighting")) it.Kind = IntentKind.Recruit;
            else if (Has("how many kills", "kill count", " killcount", " kc ")) it.Kind = IntentKind.KillCount;
            else if (Has(" story ", " stories ", " gossip ", "any news", "what happened", "what's new", "whats new", "anything interesting")) it.Kind = IntentKind.Story;
            else if (Has("use my ", "use this ", "use rune essence", "what can i do with", "what do i do with", "what do i use", "what can i make with", "what is it for", "what now", " used for", "good for", " convert ", " bind ", " turn my ", " turn this ", " turn rune ", " turn essence ") && it.Item != null)
            {
                it.Kind = it.Item != "rune_essence" && Db.RecipesProducing.ContainsKey(it.Item) && Has(" into ", " bind ", " convert ") ? IntentKind.Make : IntentKind.ItemUse;
                if (Db.RecipesUsing.TryGetValue("rune_essence", out var bindings))
                {
                    var rune = bindings.Where(r => r.Skill == "runebinding").SelectMany(r => r.Outputs).FirstOrDefault(o =>
                        Has(" " + Item(o.Item).ToLowerInvariant() + " ", " " + Item(o.Item).ToLowerInvariant() + "s "));
                    if (rune != null) { it.Kind = IntentKind.Make; it.Item = rune.Item; }
                }
            }
            else if (it.Item != null && Has("how do i make", "how to make", "how do i craft", "how to craft", "where can i make", "where do i make", "how do i bind")) it.Kind = IntentKind.Make;
            else if (Has(" rune altar ") || it.Station == "altar" && it.Item == "rune_essence")
            {
                it.Kind = IntentKind.ItemUse; it.Item = "rune_essence"; it.Station = null;
            }
            else if (it.Station != null && Has(" where", " find ", " nearest ", " closest ")) it.Kind = IntentKind.Directions;
            else if (Has(" wtb ", " buying ", " looking for ", " anyone selling ", " selling any", " want to buy ", " i need ", " need some ")) it.Kind = IntentKind.Buy;
            else if (Has(" wts ", " selling ", " want to sell ", " anyone buying ")) it.Kind = IntentKind.Sell;
            else if (Has(" price", " how much", " worth ", " cost ")) it.Kind = IntentKind.Price;
            // "how do i start thieving" is about the skill, not a quest
            else if (Has(" quest", " unlock", " how do i start", " how do i get into ", " access ") && !(it.Skill != null && it.Quest == null && !Has(" quest", " unlock", " access "))) it.Kind = IntentKind.Quest;
            else if (Has(" how do i train", " how to train", " best way", " fastest", " how do i level", " how to level", " good xp", " where should i train", " what should i train", " tips ")
                     // "how to lvl thieving", "how do you level cooking?", "best place for thieving xp", "any tips for thieving?"
                     || it.Skill != null && Has(" lvl", " level", " train", " xp ", " exp ", " better at", " improve", " tip", " guide", " get into ", " start ")
                        && (Has(" how ", " where ", " what ", " best ", " any ", " quickest", " should ", " good ") || (raw ?? "").Contains("?")))
                it.Kind = it.Skill != null ? IntentKind.Advice : IntentKind.Casual;
            else if (Has(" where ", " how do i get", " how to get", " how do i find", " where's ", " wheres ", "how do i get there", "show me on the map")) it.Kind = IntentKind.Directions;
            else if (Has(" wanna ", " want to ", " join me", " come ", " with me", " anyone up for", " party ", " together")) it.Kind = IntentKind.Recruit;
            else if (Has(" duel", " pvp ", " fight me")) it.Kind = IntentKind.Duel;
            else if (Has(" clan")) it.Kind = IntentKind.Clan;
            else if (Has(" what are you doing", " wyd ", " what r u doing", " what you doing", " whatcha ", " what are u doing")) it.Kind = IntentKind.Activity;
            else if (Has(" thanks", " thank you", " ty ", " thx ")) it.Kind = IntentKind.Thanks;
            else if (Has(" hi ", " hello", " hey ", " yo ", " sup ", " o/ ", " hiya ")) it.Kind = IntentKind.Greeting;
            else it.Kind = IntentKind.Casual;
            if ((it.Kind == IntentKind.Buy || it.Kind == IntentKind.Sell || it.Kind == IntentKind.Price) && it.Item == null) it.Kind = IntentKind.Casual;
            return it;
        }
    }
}
