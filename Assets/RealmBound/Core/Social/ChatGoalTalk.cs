using System;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Social
{
    public partial class ChatSystem
    {
        /// <summary>
        /// What someone is working on, the way a player would say it ("getting fletching to 10 for oak shortbows"),
        /// never the journal wording ("Reach level 10 Fletching"). Talking to someone in their party, it's about them.
        /// </summary>
        public string GoalTalk(Adventurer a, Adventurer listener = null)
        {
            var g = a.Current;
            if (listener != null && a.PartyId > 0 && a.PartyId == listener.PartyId && (g == null || g.ForWhom != listener.Id))
                return ChatStyler.Pick(_s.Rng, new[] { "sticking with you for now", "just tagging along with you", "whatever you're doing, I'm in" });
            if (g == null) return "nothing much, just playing";
            bool forYou = listener != null && g.ForWhom == listener.Id;
            switch (g.Kind)
            {
                case GoalKind.ReachLevel:
                    {
                        string sk = Skill(g.Skill).ToLower();
                        int lv = a.Skills.Level(g.Skill);
                        if (forYou) return $"getting {sk} to {g.Target} like you asked, {lv} now";
                        if (g.For != null)
                            return ChatStyler.Pick(_s.Rng, new[] { $"getting {sk} to {g.Target} for {g.For.ToLower()}", $"{sk} {lv}, want {g.Target} for {g.For.ToLower()}", $"pushing for {g.Target} {sk}, {g.For.ToLower()} unlocks there" });
                        return ChatStyler.Pick(_s.Rng, new[] { $"getting {sk} to {g.Target}", $"{sk} {lv}, going for {g.Target}" });
                    }
                case GoalKind.CombatLevel: return $"trying to get combat to {g.Target}, I'm {a.CombatLevel}";
                case GoalKind.CompleteQuest:
                    {
                        var q = Db.Quests[g.Quest];
                        if (_s.Quests.Status(a, q.Id) == QuestStatus.InProgress) return $"doing {q.Name}";
                        var need = q.Requirements.FirstOrDefault(r => a.Skills.Level(r.Skill) < r.Level);
                        return need != null ? $"getting {need.Level} {Skill(need.Skill).ToLower()} for {q.Name}" : $"about to start {q.Name}";
                    }
                case GoalKind.EarnCoins:
                    if (g.Item != null) return $"making {Db.ItemName(g.Item).ToLower()} for buyers on the Tradehall";
                    if (g.Reason != null && g.Reason.StartsWith("saving for a")) return $"{g.Reason.Split('(')[0].Trim()}, got {a.Coins:N0} so far";
                    return $"saving up coins, {a.Coins:N0} so far";
                case GoalKind.AcquireItem:
                    if (forYou) return $"cooking your {Db.ItemName(g.Item).ToLower()}";
                    if (g.Method == "buy") return $"picking up {Db.ItemName(g.Item).ToLower()} cheap on the Tradehall";
                    if (g.Reason != null && g.Reason.StartsWith("for the clan hall")) return $"getting {Db.ItemName(g.Item).ToLower()} for our clan hall";
                    return $"getting myself {(g.Target > 1 ? "some " : "a ")}{Db.ItemName(g.Item).ToLower()}";
                case GoalKind.BuyHouse: return $"saving for a house, {a.Coins:N0} so far";
                case GoalKind.UpgradeGear: return g.Reason != null && g.Reason.Contains(": ") ? $"getting a {g.Reason.Substring(g.Reason.IndexOf(": ") + 2).ToLower()}" : "upgrading my gear";
                case GoalKind.KillMonster:
                    {
                        var md = Db.Monsters[g.Monster];
                        int kc = a.KillCounts.TryGetValue(g.Monster, out var k) ? k : 0;
                        return $"hunting {md.Name.ToLower()}s for drops, {kc} kills";
                    }
                case GoalKind.Raid: return $"trying to get a group for {Db.LocName(g.Item)}";
                case GoalKind.Minigame: return Db.Minigames.TryGetValue(g.Item ?? "", out var mg) ? $"playing {mg.Name}" : "playing minigames";
                case GoalKind.HuntPlayers: return $"looking for a fight in {Db.LocName(g.Item)}";
                case GoalKind.Explore: return $"exploring, heading for {Db.LocName(g.Item)}";
                case GoalKind.Merchanting: return "flipping stuff on the Tradehall";
                case GoalKind.Socialize: return "just hanging out";
            }
            return g.Describe(Db).ToLower();
        }
    }
}
