using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>Plain-text health report of a world, used by the headless simulator and the dashboards.</summary>
    public static class WorldReport
    {
        public static string Build(Simulation s, bool verbose = false)
        {
            var db = s.Db; var st = s.State;
            var sb = new StringBuilder();
            var ai = st.Adventurers.Where(a => !a.IsHuman).ToList();
            sb.AppendLine($"=== RealmBound world report — day {s.Day}, {Simulation.Duration(s.Tick)} simulated ===");
            sb.AppendLine($"Population {ai.Count} | online now {ai.Count(a => a.Online)} | per world: " + string.Join(", ", db.Worlds.Select(w => $"W{w.Id}={s.OnlineCount(w.Id)}")));
            sb.AppendLine($"Wakes processed: {s.WakeCount:N0} | chat messages: {s.Chat.MessagesPosted:N0} | news items: {st.News.Count}");

            // progression
            var totals = ai.Select(a => a.Skills.Total(db.Skills.Keys)).OrderBy(x => x).ToList();
            var cbs = ai.Select(a => a.CombatLevel).OrderBy(x => x).ToList();
            if (totals.Count > 0)
            {
                sb.AppendLine($"Total level  min {totals.First()} | median {totals[totals.Count / 2]} | p90 {totals[(int)(totals.Count * 0.9)]} | max {totals.Last()}");
                sb.AppendLine($"Combat level min {cbs.First()} | median {cbs[cbs.Count / 2]} | p90 {cbs[(int)(cbs.Count * 0.9)]} | max {cbs.Last()}");
            }
            sb.AppendLine("Highest levels: " + string.Join(", ", db.SkillList.Select(sk => $"{sk.Name} {ai.Select(a => a.Skills.Level(sk.Id)).DefaultIfEmpty(1).Max()}")));
            sb.AppendLine("Quests completed: " + string.Join(", ", db.QuestList.Where(q => !q.Repeatable).Select(q => $"{q.Name} {ai.Count(a => a.QuestDone(q.Id))}")));
            sb.AppendLine("Contracts done (times): " + string.Join(", ", db.QuestList.Where(q => q.Repeatable).Select(q => $"{q.Name} {ai.Sum(a => a.Quests.TryGetValue(q.Id, out var p) ? p.Times : 0)}")));

            // economy
            long coins = ai.Sum(a => a.Coins);
            var worth = ai.Select(a => s.News.NetWorth(a)).OrderByDescending(x => x).ToList();
            long top10 = worth.Take(Math.Max(1, worth.Count / 10)).Sum();
            sb.AppendLine($"Coins held {coins:N0} | in buy orders {st.Orders.Where(o => o.Buy).Sum(o => (long)o.Remaining * o.Price):N0} | top-10% share of wealth {(worth.Sum() > 0 ? 100.0 * top10 / worth.Sum() : 0):0}%");
            var days = st.EconomyHistory.Skip(Math.Max(0, st.EconomyHistory.Count - 7)).ToList();
            if (days.Count > 0)
                sb.AppendLine($"Last {days.Count}d: coins created {days.Sum(d => d.CoinsCreated):N0}, destroyed {days.Sum(d => d.CoinsDestroyed):N0}, gathered {days.Sum(d => d.ItemsGathered):N0}, crafted {days.Sum(d => d.ItemsCrafted):N0}, consumed {days.Sum(d => d.ItemsConsumed):N0}, exchange vol {days.Sum(d => d.ExchangeVolume):N0} ({days.Sum(d => d.ExchangeValue):N0} coins)");
                string Top(Func<EconomyDay, Dictionary<string, long>> f, int n) => string.Join(", ", days.Where(d => f(d) != null).SelectMany(d => f(d)).GroupBy(kv => kv.Key)
                    .Select(g => (g.Key, g.Sum(kv => kv.Value))).OrderByDescending(x => x.Item2).Take(n).Select(x => $"{x.Key} {x.Item2:N0}"));
                sb.AppendLine($"Coins in:  {Top(d => d.CoinSources, 8)}");
                sb.AppendLine($"Coins out: {Top(d => d.CoinSinks, 8)}");
                sb.AppendLine($"Most sold to NPC shops: {Top(d => d.ShopSales, 12)}");
            sb.AppendLine($"Open orders {st.Orders.Count} | trades logged {st.RecentTrades.Count}");
            var traded = st.Market.Where(kv => kv.Value.TotalVolume > 0).OrderByDescending(kv => kv.Value.TotalVolume).Take(verbose ? 30 : 12);
            sb.AppendLine("Market (guide / base value / volume): " + string.Join("; ", traded.Select(kv => $"{db.ItemName(kv.Key)} {kv.Value.Guide:0}/{db.Item(kv.Key).Value}/{kv.Value.TotalVolume}")));

            // coverage
            var d = s.Director;
            sb.AppendLine($"Activity coverage: {d.CoveredFraction:P0} of {d.CoverableCount} coverable activities ({d.Coverage.Count} registered)");
            var everUsed = d.TotalParticipantTicks.Keys.ToHashSet();
            var never = d.Coverage.Values.Where(c => !everUsed.Contains(c.Activity.Id)).Select(c => c.Activity.Name + (string.IsNullOrEmpty(c.Reason) ? "" : $" [{c.Reason}]")).ToList();
            sb.AppendLine($"Activities never used so far ({never.Count}): " + string.Join("; ", never.Take(verbose ? 200 : 25)));
            if (verbose)
                foreach (var c in d.Coverage.Values.OrderBy(c => c.Activity.Kind).ThenBy(c => c.Activity.Level))
                    sb.AppendLine($"  {c.Activity.Kind,-7} {c.Activity.Name,-48} now {c.Participants,3}/{c.Activity.MinParticipants}  eligible {c.Eligible,4}  time {Simulation.Duration(d.TotalParticipantTicks.TryGetValue(c.Activity.Id, out var t) ? t : 0),7}  {c.Reason}");

            // behaviour health
            var stuck = ai.Where(a => a.Failures.Count(f => f.Tick > s.Tick - Simulation.TicksPerDay) > 25).ToList();
            sb.AppendLine($"Adventurers with >25 failures in last day: {stuck.Count}");
            foreach (var a in stuck.Take(5)) sb.AppendLine($"   {a.Name}: {a.Failures.Last().Text}");
            var failKinds = ai.SelectMany(a => a.Failures.Where(f => f.Tick > s.Tick - Simulation.TicksPerDay)).GroupBy(f => Trim(f.Text)).OrderByDescending(g => g.Count()).Take(8);
            sb.AppendLine("Top failure reasons (24h): " + string.Join(" | ", failKinds.Select(g => $"{g.Count()}× {g.Key}")));
            var contested = ai.SelectMany(a => a.Failures.Where(f => f.Tick > s.Tick - Simulation.TicksPerDay && (f.Text.Contains("no free monsters") || f.Text.Contains("all nodes taken"))))
                .GroupBy(f => f.Text.Substring(0, f.Text.IndexOf(':') > 0 ? f.Text.IndexOf(':') : f.Text.Length)).OrderByDescending(g => g.Count()).Take(8);
            sb.AppendLine("Most contested (24h): " + string.Join(" | ", contested.Select(g => $"{g.Count()}× {g.Key}")));
            var goals = ai.Where(a => a.Current != null).GroupBy(a => a.Current.Kind).Select(g => $"{g.Key} {g.Count()}");
            sb.AppendLine("Current goals: " + string.Join(", ", goals));
            sb.AppendLine($"Bonds: regulars {ai.Sum(a => a.Relations.Values.Count(r => r.Outings >= Social.BondSystem.RegularOutings)) / 2} | outings {ai.Sum(a => a.Relations.Values.Sum(r => r.Outings)) / 2} | shared memories {ai.Sum(a => a.Relations.Values.Sum(r => r.Memories.Count)) / 2} | rivalries over a skill {ai.Sum(a => a.Relations.Values.Count(r => r.RivalSkill != null)) / 2} | pacts {st.Pacts.Count(p => p.Outcome == "")} on, {st.Pacts.Count(p => p.Outcome == "done")} done");
            sb.AppendLine($"Friendships {ai.Sum(a => a.Relations.Values.Count(r => r.Friend)) / 2} | rivalries {ai.Sum(a => a.Relations.Values.Count(r => r.Rival)) / 2} | deaths {ai.Sum(a => a.Deaths)} | rare drops {st.News.Count(n => n.Category == "loot")}");
            var clans = st.Clans.OrderByDescending(c => c.Members.Count).ToList();
            sb.AppendLine($"Groups: {st.Parties.Count} parties now ({st.Parties.Sum(p => p.Members.Count)} in them) | {clans.Count} clans, {ai.Count(a => a.ClanId > 0)} members"
                + (clans.Count > 0 ? $" (biggest: {string.Join(", ", clans.Take(3).Select(c => $"{c.Name} {c.Members.Count}"))})" : "")
                + $" | raid kills {ai.Sum(a => a.RaidKills)} by {ai.Count(a => a.RaidKills > 0)} | PvP kills {ai.Sum(a => a.PvpKills)} by {ai.Count(a => a.PvpKills > 0)}"
                + $" | minigame points held {ai.Sum(a => a.Points.Values.Sum())}, players {ai.Count(a => a.Points.Count > 0)}");
            sb.AppendLine(d.Demand.Report());
            var chatTexts = st.Chat.Where(m => m.From >= 0).Select(m => m.Text).ToList();
            if (chatTexts.Count > 0) sb.AppendLine($"Chat diversity: {chatTexts.Distinct().Count()} unique of last {chatTexts.Count} messages");
            return sb.ToString();
        }

        static string Trim(string s)
        {
            int i = s.IndexOf(':');
            var k = i > 0 && i + 1 < s.Length ? s.Substring(i + 1).Trim() : s;
            return k.Length > 60 ? k.Substring(0, 60) : k;
        }

        public static string Inspect(Simulation s, Adventurer a)
        {
            var db = s.Db;
            var sb = new StringBuilder();
            sb.AppendLine($"{a.Name} ({a.Archetype}{(a.Ironman ? ", Ironman" : "")}) — combat {a.CombatLevel}, total {a.Skills.Total(db.Skills.Keys)}, knowledge {a.Knowledge:0.00}");
            sb.AppendLine($"Ambition: {a.Ambition.Text} | Current: {a.Current?.Describe(db) ?? "-"} ({a.Current?.Reason})");
            sb.AppendLine($"Plan: {a.PlanText}");
            sb.AppendLine($"Action: {a.Action.Kind} {a.Action.Target} @ {db.LocName(a.Action.Location)} — {a.Action.Reason}");
            sb.AppendLine($"{(a.Online ? "Online W" + a.World : "Offline")} at {db.LocName(a.Location)} | coins {a.Coins:N0} | worth {s.News.NetWorth(a):N0}");
            sb.AppendLine("Skills: " + string.Join(", ", db.SkillList.Select(k => $"{k.Name} {a.Skills.Level(k.Id)}")));
            sb.AppendLine("Gear: " + string.Join(", ", a.Gear.Worn.Select(kv => db.ItemName(kv.Value))));
            sb.AppendLine("Inv: " + string.Join(", ", a.Inv.Slots.GroupBy(x => x.Id).Select(g => $"{db.ItemName(g.Key)} x{g.Sum(x => x.Qty)}")));
            sb.AppendLine("Bank: " + string.Join(", ", a.Bank.Slots.Take(25).Select(x => $"{db.ItemName(x.Id)} x{x.Qty}")));
            sb.AppendLine("Utility: " + string.Join(", ", a.LastUtility.Select(kv => $"{kv.Key}={kv.Value}")));
            sb.AppendLine("Recent decisions:");
            foreach (var d in a.Decisions.Skip(Math.Max(0, a.Decisions.Count - 12))) sb.AppendLine($"  [{Simulation.Duration(d.Tick)}] {d.Text}");
            sb.AppendLine("Recent failures:");
            foreach (var d in a.Failures.Skip(Math.Max(0, a.Failures.Count - 5))) sb.AppendLine($"  [{Simulation.Duration(d.Tick)}] {d.Text}");
            sb.AppendLine("Milestones: " + string.Join(" | ", a.History.Skip(Math.Max(0, a.History.Count - 8)).Select(h => h.Text)));
            sb.AppendLine("Friends: " + string.Join(", ", a.Relations.Values.Where(r => r.Friend).Select(r => s.ById[r.Other].Name)) + " | Rivals: " + string.Join(", ", a.Relations.Values.Where(r => r.Rival).Select(r => s.ById[r.Other].Name)));
            return sb.ToString();
        }
    }
}
