using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Diagnostics;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;

namespace RealmBound.Headless
{
    /// <summary>
    /// Accelerated, render-free world simulation.
    ///   dotnet run -c Release -- --pop 100 --days 7 [--seed 42] [--report-every 1] [--verbose] [--inspect 5] [--save out.rbworld] [--chat 40]
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            int pop = Arg(args, "--pop", 100);
            double days = Arg(args, "--days", 3.0);
            long seed = Arg(args, "--seed", 1234);
            double reportEvery = Arg(args, "--report-every", Math.Max(1, days));
            int inspect = Arg(args, "--inspect", 3);
            int chat = Arg(args, "--chat", 30);
            bool verbose = args.Contains("--verbose");
            string save = ArgS(args, "--save", null);
            string contentDir = ArgS(args, "--content", FindContentDir());

            var packs = Directory.GetFiles(contentDir, "*.json").OrderBy(f => f).Select(File.ReadAllText).ToList();
            var db = ContentDb.Load(packs);
            Console.WriteLine($"Content: {db.Items.Count} items, {db.Nodes.Count} nodes, {db.Recipes.Count} recipes, {db.Monsters.Count} monsters, {db.Locations.Count} locations, {db.Quests.Count} quests, {db.Activities.Count} activities");
            foreach (var w in db.Warnings) Console.WriteLine("  WARN " + w);
            if (db.Warnings.Count > 0 && args.Contains("--strict")) return 2;
            { int di = Array.IndexOf(args, "--pacing-detail"); if (di >= 0 && di + 2 < args.Length) { Console.WriteLine(RealmBound.Core.Diagnostics.XpPacing.Detail(db, args[di + 1], int.Parse(args[di + 2]))); return 0; } }
            if (args.Contains("--pacing")) { Console.WriteLine(RealmBound.Core.Diagnostics.XpPacing.Report(db)); return 0; }
            if (args.Contains("--drops")) { Console.WriteLine(RealmBound.Core.Diagnostics.DropUses.Report(db)); return 0; }
            if (args.Contains("--gear")) { Console.WriteLine(RealmBound.Core.Diagnostics.GearSlots.Report(db)); return 0; }
            if (args.Contains("--bands")) { Console.WriteLine(RealmBound.Core.Diagnostics.FightBands.Report(db)); return 0; }
            if (args.Contains("--banks"))
            {
                // every place a skill makes something (gathering spots and crafting stations), and how far its nearest bank is
                foreach (var l in db.LocationList.Where(db.MakesThings).OrderByDescending(l => db.Distance(l.Id, db.NearestOf(l.Id, db.BankLocations) ?? l.Id)))
                {
                    var bank = db.NearestOf(l.Id, db.BankLocations);
                    float d = bank == null ? -1 : db.Distance(l.Id, bank);
                    var what = l.Nodes.Select(n => n.Node).Concat(l.Stations).Distinct();
                    Console.WriteLine($"{d,7:0} {l.Id,-28} -> {bank,-24} [{l.Region}]{(l.Remote ? " REMOTE" : "")}{(l.Pvp ? " PVP" : "")}{(d > ContentDb.BankReach && !l.Remote && !l.Pvp ? " TOO FAR" : "")} {string.Join(",", what)}");
                }
                return 0;
            }
            if (args.Contains("--quests")) return QuestCheck(db, ArgS(args, "--quest", null), (int)seed, Arg(args, "--runs", 1));

            if (args.Contains("--help-answers"))
            {
                // what a helpful veteran would tell a new player (level 1) and a level-60 player about every skill
                var hs = WorldFactory.Create(db, seed, 5, 0);
                var asker = hs.State.Adventurers[0];
                foreach (int lvl in new[] { 1, 60 })
                {
                    foreach (var sk in db.SkillList) asker.Skills.Xp[sk.Id] = RealmBound.Core.Model.XpTable.XpForLevel(lvl);
                    Console.WriteLine($"--- asker at level {lvl} ---");
                    foreach (var sk in db.SkillList)
                    {
                        var loc = hs.Chat.BestSpotFor(sk.Id, asker, 0.9f, out var how);
                        Console.WriteLine($"  {sk.Name,-12} {(loc == null ? (how == null ? "(no answer)" : how + ", anywhere") : $"{how} at {db.LocName(loc)}")}");
                    }
                }
                return 0;
            }
            RealmBound.Core.Diagnostics.Prof.Enabled = args.Contains("--prof");
            RealmBound.Core.Diagnostics.RaidDiag.Enabled = args.Contains("--raid-diag");
            RealmBound.Core.Diagnostics.XpSource.Enabled = args.Contains("--xp-why");
            string load = ArgS(args, "--load", null);
            if (load != null) return LoadCheck(db, load, Arg(args, "--hours", 2));
            var sw = Stopwatch.StartNew();
            // create with no history, then run the requested days in report chunks
            var sim = WorldFactory.Create(db, seed, pop, 0);
            Console.WriteLine($"Created {pop} adventurers in {sw.ElapsedMilliseconds} ms");
            // --contested: where AI found every node taken, by spot and place (the report's own line only groups by node)
            var contestedAt = new System.Collections.Generic.Dictionary<string, int>();
            if (args.Contains("--contested"))
                sim.OnEvent += e => { if (e.Type == SimEventType.NodeContested && sim.Tick > (long)(days * Simulation.TicksPerDay) - Simulation.TicksPerDay) { var k = e.Item + " @ " + e.Location; contestedAt[k] = contestedAt.TryGetValue(k, out var n) ? n + 1 : 1; } };
            if (args.Contains("--trace-online"))
            {
                // follow a few ordinary online AI for an hour after a day: every change of action, with minutes since the last change
                sim.AdvanceTicks(Simulation.TicksPerDay);
                var picks = sim.State.Adventurers.Where(x => !x.IsHuman && x.Online).OrderBy(x => x.Id * 7919 % 1000).Take(Arg(args, "--n", 4)).ToList();
                var last = picks.ToDictionary(x => x.Id, x => ""); var since = picks.ToDictionary(x => x.Id, x => sim.Tick);
                for (long t = 0; t < Simulation.TicksPerHour; t++)
                {
                    sim.StepTick();
                    foreach (var x in picks)
                    {
                        string s = $"{x.Action.Kind} {x.Action.Target} {x.Action.Item} @{x.Action.Location} ({x.Action.Reason}) goal={x.Current?.Describe(db)}";
                        if (s != last[x.Id]) { Console.WriteLine($"[{t / (double)Simulation.TicksPerMinute,5:0.0}m +{(sim.Tick - since[x.Id]) / (double)Simulation.TicksPerMinute,4:0.0}] {x.Name} at {x.Location}: {s}"); last[x.Id] = s; since[x.Id] = sim.Tick; }
                    }
                }
                return 0;
            }
            if (args.Contains("--trace-delver"))
            {
                // follow AI delvers for a few hours: every change of action and every log line
                sim.AdvanceTicks(Simulation.TicksPerDay);
                var picks = sim.State.Adventurers.Where(x => !x.IsHuman && x.CombatLevel >= 8).Take(Arg(args, "--n", 3)).ToList();
                foreach (var x in picks)
                {
                    var g = new RealmBound.Core.Model.Goal { Kind = RealmBound.Core.Model.GoalKind.ReachLevel, Skill = "delving", Target = x.Skills.Level("delving") + 15 };
                    x.Goals.Add(g); x.Current = g; x.GoalStartedTick = sim.Tick;
                    if (!x.Online) { x.Online = true; x.World = 1; }
                    x.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
                    x.Action = new RealmBound.Core.Model.ActionState(); sim.Schedule(x, sim.Tick + 1);
                    Console.WriteLine($"== {x.Name} cb {x.CombatLevel} delving {x.Skills.Level("delving")} coins {x.Coins} at {x.Location}");
                }
                var last = picks.ToDictionary(x => x.Id, x => "");
                var hist = picks.ToDictionary(x => x.Id, x => x.History.Count);
                for (long t = 0; t < 3 * Simulation.TicksPerHour; t++)
                {
                    sim.StepTick();
                    foreach (var x in picks)
                    {
                        string s = $"{x.Action.Kind} {x.Action.Target} @{x.Action.Location} ({x.Action.Reason}) delve={(x.Delve != null ? $"room {x.Delve.Room}/{x.Delve.Rooms}" : "-")} goal={x.Current?.Describe(db)}";
                        if (s != last[x.Id]) { Console.WriteLine($"[{t,5}] {x.Name}: {s}  hp {x.Hitpoints}/{x.MaxHp}"); last[x.Id] = s; }
                        while (hist[x.Id] < x.History.Count) Console.WriteLine($"[{t,5}] {x.Name} LOG: {x.History[hist[x.Id]++].Text}");
                        if (x.History.Count < hist[x.Id]) hist[x.Id] = x.History.Count;
                    }
                }
                foreach (var x in picks) Console.WriteLine($"== {x.Name}: delving {x.Skills.Level("delving")}, floors {x.DelvesDone}; plan: {x.PlanText}");
                return 0;
            }
            if (args.Contains("--play"))
            {
                // a human logs in to World 1 and stays: how full is World 1, how many activities does it cover, how busy is the Tradehall
                if (args.Contains("--crowd")) sim.State.Settings.PrimeTimeCrowd = Arg(args, "--crowd", 200);
                sim.AdvanceTicks(Simulation.TicksPerDay);   // a day of history first
                var h = WorldFactory.CreateHuman(sim, "Watcher", new RealmBound.Core.Model.Appearance());
                h.Location = db.SpawnLocation; h.World = 1; h.Online = !args.Contains("--nobody"); h.OnlineSinceTick = sim.Tick;
                int playDays = (int)Math.Max(1, days - 1);
                Console.WriteLine($"Human online in World 1 for {playDays} days, crowd setting {sim.State.Settings.PrimeTimeCrowd}");
                bool timeUse = args.Contains("--time-use");
                RealmBound.Core.Diagnostics.GoalChoice.Enabled = timeUse;
                var useGoal = new System.Collections.Generic.Dictionary<string, long>();
                var useAct = new System.Collections.Generic.Dictionary<string, long>();
                var useAll = new System.Collections.Generic.Dictionary<string, long>();
                for (int d = 0; d < playDays; d++)
                {
                    sim.Ledger.Reset();
                    double on1 = 0, onAll = 0, cov1 = 0, covAll = 0, coverable = 0, trading = 0; int samples = 0;
                    for (int hr = 0; hr < 24; hr++)
                    {
                        if (timeUse)
                            for (int m5 = 0; m5 < 12; m5++)
                            {
                                sim.AdvanceTicks(Simulation.TicksPerHour / 12);
                                foreach (var x in sim.State.Adventurers)
                                {
                                    if (x.IsHuman || !x.Online || x.World != 1) continue;
                                    string gk = x.Current?.Kind.ToString() ?? "none";
                                    string ak = x.Action.Kind.ToString();
                                    useGoal[gk] = useGoal.TryGetValue(gk, out var u1) ? u1 + 1 : 1;
                                    useAct[gk + "/" + ak] = useAct.TryGetValue(gk + "/" + ak, out var u2) ? u2 + 1 : 1;
                                    useAll[ak] = useAll.TryGetValue(ak, out var u3) ? u3 + 1 : 1;
                                }
                            }
                        else sim.AdvanceTicks(Simulation.TicksPerHour);
                        samples++;
                        foreach (var x in sim.State.Adventurers) if (!x.IsHuman && x.Online) { onAll++; if (x.World == 1) { on1++; if (x.Action.Kind == RealmBound.Core.Model.ActionKind.Exchange) trading++; } }
                        foreach (var c in sim.Director.Coverage.Values)
                        {
                            if (c.Eligible <= 0) continue;
                            coverable++;
                            if (c.ParticipantsHumanWorld >= c.Activity.MinParticipants) cov1++;
                            if (c.Participants >= c.Activity.MinParticipants) covAll++;
                        }
                    }
                    var L = sim.Ledger;
                    int onBreak = 0, cooling = 0, free = 0;
                    foreach (var x in sim.State.Adventurers)
                    {
                        if (x.IsHuman || x.Online) continue;
                        if (sim.Tick < x.BreakUntilTick) onBreak++;
                        else if (x.LastLogoutTick > 0 && sim.Tick - x.LastLogoutTick < Simulation.TicksPerHour) cooling++;
                        else free++;
                    }
                    Console.WriteLine($"  offline at day end: on a break {onBreak}, just logged off {cooling}, free {free}");
                    var w1 = sim.State.Adventurers.Where(x => !x.IsHuman && x.Online && x.World == 1).ToList();
                    Console.WriteLine("  World 1 doing: " + string.Join(", ", w1.GroupBy(x => x.Action.Kind).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
                    Console.WriteLine("  World 1 goals: " + string.Join(", ", w1.GroupBy(x => x.Current?.Kind.ToString() ?? "none").OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
                    Console.WriteLine("  World 1 where: " + string.Join(", ", w1.GroupBy(x => x.Location).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key} {g.Count()}")));
                    Console.WriteLine("  World 1 reasons: " + string.Join(" | ", w1.GroupBy(x => x.Action.Reason ?? "").OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key} ×{g.Count()}")));
                    Console.WriteLine($"  World 1 online past session end: {w1.Count(x => x.SessionEndTick < sim.Tick)}, median coins {w1.Select(x => x.Coins).OrderBy(c => c).ElementAtOrDefault(w1.Count / 2)}");
                    if (timeUse)
                    {
                        long tot = Math.Max(1, useGoal.Values.Sum());
                        Console.WriteLine("  World 1 time by action: " + string.Join(", ", useAll.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {100.0 * kv.Value / tot:0.0}%")));
                        Console.WriteLine("  World 1 time by goal (share of online time; of which travel / bank / exchange / the goal's own work):");
                        foreach (var kv in useGoal.OrderByDescending(kv => kv.Value))
                        {
                            long Get(string ak) => useAct.TryGetValue(kv.Key + "/" + ak, out var v) ? v : 0;
                            long tr = Get("Travel") + Get("Teleport"), bk = Get("Bank"), ex = Get("Exchange") + Get("ShopBuy") + Get("ShopSell");
                            Console.WriteLine($"    {kv.Key,-14} {100.0 * kv.Value / tot,5:0.0}%   travel {100.0 * tr / kv.Value,4:0}%  bank {100.0 * bk / kv.Value,4:0}%  trade {100.0 * ex / kv.Value,4:0}%  work {100.0 * (kv.Value - tr - bk - ex) / kv.Value,4:0}%  ("
                                + string.Join(", ", useAct.Where(u => u.Key.StartsWith(kv.Key + "/")).OrderByDescending(u => u.Value).Take(5).Select(u => u.Key.Substring(kv.Key.Length + 1) + " " + (100 * u.Value / kv.Value) + "%")) + ")");
                        }
                        foreach (var l in RealmBound.Core.Diagnostics.GoalChoice.Report()) Console.WriteLine(l);
                        foreach (var l in RealmBound.Core.Diagnostics.GoalChoice.TripReport(Simulation.TicksPerMinute)) Console.WriteLine(l);
                        RealmBound.Core.Diagnostics.GoalChoice.Reset(); useGoal.Clear(); useAct.Clear(); useAll.Clear();
                    }
                    Console.WriteLine($"Day {d + 1}: World 1 online {on1 / samples:0} (realm {onAll / samples:0}) | activities covered in World 1 {cov1 / samples:0} of {coverable / samples:0} eligible ({100 * cov1 / Math.Max(1, coverable):0}%), realm-wide {covAll / samples:0} | at the Tradehall in World 1 {trading / samples:0.0} | trades {L.Trades:N0}, {L.BuyQtyFilled:N0} items, {L.TradehallBuyers.Count:N0} distinct AI buyers");
                }
                Console.WriteLine($"Total {sw.Elapsed.TotalSeconds:0}s real");
                return 0;
            }
            string econDays = ArgS(args, "--econ-days", null);
            if (econDays != null)
            {
                // economy validation: run to each checkpoint day, printing the world report and the economy ledger for the period since the last one
                int prevDay = 0;
                foreach (int d in econDays.Split(',').Select(int.Parse))
                {
                    var t0 = sw.Elapsed;
                    sim.AdvanceTicks((long)(d - prevDay) * Simulation.TicksPerDay);
                    Console.WriteLine();
                    Console.WriteLine($"######## DAY {d} (pop {pop}) — {(sw.Elapsed - t0).TotalSeconds:0}s real for {d - prevDay} days");
                    Console.WriteLine(WorldReport.Build(sim, false));
                    Console.WriteLine(EconReport(sim, d - prevDay));
                    sim.Ledger.Reset();
                    prevDay = d;
                }
                { var ai = sim.State.Adventurers.Where(x => !x.IsHuman).Select(x => x.Coins).OrderBy(c => c).ToList();
                  Console.WriteLine($"Savings: median {ai[ai.Count / 2]:N0}, p75 {ai[ai.Count * 3 / 4]:N0}, p90 {ai[ai.Count * 9 / 10]:N0}, max {ai[^1]:N0}; holding 5k+ {ai.Count(c => c >= 5000)}, 10k+ {ai.Count(c => c >= 10000)}; waystone trips {sim.Brain.WaystonesTaken:N0}; Tradehall buys rounded up to a lot {sim.Brain.LotsRounded:N0}"); }
                { var tr = sim.State.RecentTrades;
                  if (tr.Count > 0) Console.WriteLine($"Latest trades ({tr.Count}): one item {tr.Count(t => t.Qty == 1) * 100 / tr.Count}%, 2-9 {tr.Count(t => t.Qty > 1 && t.Qty < 10) * 100 / tr.Count}%, 10+ {tr.Count(t => t.Qty >= 10) * 100 / tr.Count}%; median qty {tr.Select(t => t.Qty).OrderBy(q => q).ElementAt(tr.Count / 2)}; one-item by category: "
                      + string.Join(", ", tr.Where(t => t.Qty == 1).GroupBy(t => sim.Db.Item(t.Item)?.Category ?? "?").OrderByDescending(g => g.Count()).Take(6).Select(g => g.Key + " " + g.Count()))
                      + $"; one-item trades that are part of a bigger fill (same buyer, item, tick) {tr.Count(t => t.Qty == 1 && tr.Count(u => u.Buyer == t.Buyer && u.Item == t.Item && u.Tick == t.Tick) > 1)}"
                      + $"; buyer is human {tr.Count(t => t.Qty == 1 && sim.State.Adventurers.Any(x => x.Id == t.Buyer && x.IsHuman))}"
                      + $"; sell orders of 1 on the book {sim.State.Orders.Where(o => o.Remaining > 0).Count(o => !o.Buy && o.Remaining == 1)} of {sim.State.Orders.Where(o => o.Remaining > 0).Count(o => !o.Buy)}, buy orders of 1 {sim.State.Orders.Where(o => o.Remaining > 0).Count(o => o.Buy && o.Remaining == 1)} of {sim.State.Orders.Where(o => o.Remaining > 0).Count(o => o.Buy)}"
                      + "; e.g. " + string.Join(", ", tr.Where(t => t.Qty == 1).GroupBy(t => t.Item).OrderByDescending(g => g.Count()).Take(8).Select(g => g.Key + " " + g.Count()))); }
                if (sim.Brain.OneBids.Count > 0) Console.WriteLine("One-item bids: " + string.Join(", ", sim.Brain.OneBids.OrderByDescending(kv => kv.Value).Take(14).Select(kv => kv.Key + " " + kv.Value)));
                if (sim.Shops.BoughtCoins.Count > 0) Console.WriteLine("AI shop spending by item: " + string.Join(", ", sim.Shops.BoughtCoins.OrderByDescending(kv => kv.Value).Take(16).Select(kv => kv.Key + " " + kv.Value.ToString("N0"))));
                Console.WriteLine($"Haul work: offered {sim.Brain.HaulOffered:N0} times, chosen {sim.Brain.HaulChosen:N0} of {sim.Brain.GoalsChosen:N0} goals");
                if (args.Contains("--haul-diag"))
                    foreach (var x in sim.State.Adventurers.Where(x => !x.IsHuman && sim.Brain.HaulWork(x).Count > 0).Take(8))
                        Console.WriteLine($"  {x.Name}: haul {string.Join(",", sim.Brain.HaulWork(x).Select(h => h.skill + " x" + h.crafts))}; goal {x.Current?.Describe(sim.Db)} ({x.Current?.Reason}); top: {string.Join(" | ", x.LastUtility.OrderByDescending(kv => kv.Value).Take(7).Select(kv => kv.Key + " " + kv.Value))}");
                if (args.Contains("--xp-why")) { Console.WriteLine("--- XP by the goal it was earned under ---"); foreach (var l in RealmBound.Core.Diagnostics.XpSource.Report()) Console.WriteLine(l); }
                { var e = sim.Events;
                  Console.WriteLine($"Realm events: {e.Held} held, {e.Won} won (prizes common {e.Prizes[0]}, uncommon {e.Prizes[1]}, rare {e.Prizes[2]}, legendary {e.Prizes[3]}); {e.Entered} AI entries");
                  Console.WriteLine("  prizes on the Tradehall (sold / listed now / wanted now / guide): " + string.Join("; ", sim.Db.Wheels.Values.SelectMany(w => w.Slots).Select(p => { var m = sim.Exchange.Market(p.Item);
                      return $"{sim.Db.ItemName(p.Item)} {m.TotalVolume}/{sim.Exchange.OrdersFor(p.Item, false).Sum(o => o.Remaining)}/{sim.Exchange.OrdersFor(p.Item, true).Sum(o => o.Remaining)}/{sim.Exchange.Guide(p.Item):N0}"; }))); }
                return 0;
            }
            long total = (long)(days * Simulation.TicksPerDay);
            long chunk = (long)(reportEvery * Simulation.TicksPerDay);
            for (long done = 0; done < total; done += chunk)
            {
                var t0 = sw.Elapsed;
                sim.AdvanceTicks(Math.Min(chunk, total - done));
                var el = sw.Elapsed - t0;
                Console.WriteLine();
                Console.WriteLine($"[{el.TotalSeconds:0.0}s real for {Math.Min(chunk, total - done) / (double)Simulation.TicksPerDay:0.##} sim days — {Math.Min(chunk, total - done) * Simulation.TickSeconds / Math.Max(0.001, el.TotalSeconds):N0}x real time]");
                Console.WriteLine(WorldReport.Build(sim, verbose));
                if (contestedAt.Count > 0) Console.WriteLine("Contested by place (last day): " + string.Join(" | ", contestedAt.OrderByDescending(kv => kv.Value).Take(25).Select(kv => $"{kv.Value}x {kv.Key}")));
                if (RealmBound.Core.Diagnostics.Prof.Enabled) { Console.WriteLine(RealmBound.Core.Diagnostics.Prof.Report()); Console.WriteLine(RealmBound.Core.Diagnostics.Prof.TallyReport()); RealmBound.Core.Diagnostics.Prof.Reset(); }
            }
            string OrderAge(Simulation sm, long t) => $"{(sm.Tick - t) / (double)Simulation.TicksPerHour:0.#}h";
            int pi = Array.IndexOf(args, "--prices");
            if (pi >= 0 && pi + 1 < args.Length)
            {
                // chosen items: guide vs base value, last day's volume, what's waiting on the book, and recipes using it today
                Console.WriteLine("Prices (guide / base, traded last day, listed / wanted):");
                foreach (var id in args[pi + 1].Split(','))
                {
                    var d = sim.Db.Item(id);
                    if (d == null) { Console.WriteLine($"  {id}: unknown item"); continue; }
                    var m = sim.Exchange.Market(id);
                    long last = m.History.Count > 0 ? m.History[m.History.Count - 1].Volume : 0;
                    long asks = sim.Exchange.OrdersFor(id, false).Sum(o => (long)o.Remaining), bids = sim.Exchange.OrdersFor(id, true).Sum(o => (long)o.Remaining);
                    Console.WriteLine($"  {d.Name}: {sim.Exchange.Guide(id)} / {d.Value}, traded {last:N0}, listed {asks:N0} / wanted {bids:N0}");
                    // the biggest waiting buyers and what they want it for
                    if (bids > 1000)
                        foreach (var o in sim.Exchange.OrdersFor(id, true).OrderByDescending(o => o.Remaining).Take(3))
                        {
                            var buyer = sim.State.Adventurers.FirstOrDefault(x => x.Id == o.Owner);
                            Console.WriteLine($"      {o.Remaining}x @ {o.Price}, {(OrderAge(sim, o.Tick))} old: {buyer?.PlanText ?? "?"}");
                        }
                }
            }
            if (args.Contains("--deaths"))
            {
                // what's killing adventurers: deaths by monster, with the victims' average combat level
                var died = sim.State.Adventurers.SelectMany(x => x.History.Where(h => h.Text.StartsWith("Died to ")).Select(h => (m: h.Text.Substring(8), lvl: x.CombatLevel)))
                    .GroupBy(d => d.m).OrderByDescending(g => g.Count()).Take(12);
                Console.WriteLine("Deaths by monster: " + string.Join("; ", died.Select(g => $"{g.Key} {g.Count()} (victims' combat now ~{g.Average(d => d.lvl):0})")));
                // what the victims of the top killers were doing just before
                foreach (var g in died.Take(3))
                {
                    var seen = new System.Collections.Generic.Dictionary<string, int>();
                    foreach (var x in sim.State.Adventurers)
                        for (int k = 1; k < x.Decisions.Count; k++)
                            if (x.Decisions[k].Text.StartsWith("Died to " + g.Key + ","))
                            {
                                string before = x.Decisions[k - 1].Text;
                                before = before.Length > 70 ? before.Substring(0, 70) : before;
                                seen[before] = seen.TryGetValue(before, out int c) ? c + 1 : 1;
                            }
                    Console.WriteLine($"  {g.Key}: " + string.Join(" | ", seen.OrderByDescending(kv => kv.Value).Take(4).Select(kv => $"{kv.Value}x {kv.Key}")));
                }
            }
            Console.WriteLine("--- sample adventurers ---");
            var rng = new Random(1);
            foreach (var a in sim.State.Adventurers.OrderBy(_ => rng.Next()).Take(inspect)) Console.WriteLine(WorldReport.Inspect(sim, a));
            if (args.Contains("--styles"))
                foreach (var g in sim.State.Adventurers.GroupBy(x => x.PreferredStyle))
                    Console.WriteLine($"style {g.Key}: {g.Count()} adventurers, avg Ranged {g.Average(x => x.Skills.Level("ranged")):0.0}, avg Magic {g.Average(x => x.Skills.Level("magic")):0.0}, avg combat {g.Average(x => x.CombatLevel):0.0}, "
                        + $"combat xp share {g.Sum(x => x.Skills.Xp.Where(kv => sim.Db.Skills[kv.Key].Category == RealmBound.Core.Content.SkillCategory.Combat).Sum(kv => kv.Value)) * 100.0 / Math.Max(1, g.Sum(x => x.Skills.Xp.Values.Sum())):0}%");
            {
                var owners = sim.State.Adventurers.Where(x => x.House != null).ToList();
                Console.WriteLine($"Houses: {owners.Count} owned; furniture: " + string.Join(", ", owners.SelectMany(x => x.House.Furniture).GroupBy(f => f).OrderByDescending(g => g.Count()).Select(g => $"{sim.Db.Recipes[g.Key].Name} {g.Count()}")));
                if (args.Contains("--why"))
                {
                    // why AI do or don't buy houses / run dungeons (reads the brain's own private checks)
                    var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                    var wantsHouse = typeof(RealmBound.Core.AI.Brain).GetMethod("WantsHouse", bf);
                    var wantsDungeon = typeof(RealmBound.Core.AI.Brain).GetMethod("WantsDungeon", bf);
                    var ai = sim.State.Adventurers.Where(x => !x.IsHuman).ToList();
                    var want = ai.Where(x => x.House == null && (bool)wantsHouse.Invoke(sim.Brain, new object[] { x })).ToList();
                    Console.WriteLine($"  why houses: {want.Count} of {ai.Count} want one; worth >= 1,250: {want.Count(x => sim.News.NetWorth(x) >= 1250)}; coins >= 1,000: {want.Count(x => x.Coins >= 1000)}; " +
                        $"BuyHouse goal now {ai.Count(x => x.Current?.Kind == RealmBound.Core.Model.GoalKind.BuyHouse)}, kept {ai.Count(x => x.Goals.Any(g => g.Kind == RealmBound.Core.Model.GoalKind.BuyHouse))}; median worth {ai.Select(x => sim.News.NetWorth(x)).OrderBy(x => x).ElementAt(ai.Count / 2):N0}");
                    var dl = ai.Where(x => x.Skills.Level("delving") > 1).ToList();
                    Console.WriteLine($"  why dungeons: {dl.Count} delvers; combat >= 5: {dl.Count(x => x.CombatLevel >= 5)}; want dungeons: {dl.Count(x => (bool)wantsDungeon.Invoke(sim.Brain, new object[] { x }))}; cleared one: {dl.Count(x => x.DelvesDone > 0)}; " +
                        $"wanted but never cleared: {dl.Count(x => x.DelvesDone == 0 && (bool)wantsDungeon.Invoke(sim.Brain, new object[] { x }))}; died in one (recent log): {dl.Count(x => x.History.Any(h => h.Text.StartsWith("Entered the")) && x.History.Any(h => h.Text.StartsWith("Died to")))}; " +
                        $"entered (recent log): {dl.Count(x => x.History.Any(h => h.Text.StartsWith("Entered the")))}; left early (recent log): {ai.Sum(x => x.History.Count(h => h.Text.StartsWith("Left the")))}; rested between rooms: {ai.Sum(x => x.History.Count(h => h.Text.StartsWith("Rested in the")))}");
                    var planDelve = typeof(RealmBound.Core.AI.Brain).GetMethod("PlanDelve", bf);
                    foreach (var x in dl.Where(x => x.DelvesDone == 0 && (bool)wantsDungeon.Invoke(sim.Brain, new object[] { x })).Take(6))
                    {
                        var node = sim.Db.Nodes.Values.Where(n => RealmBound.Core.Sim.Delving.IsDungeon(n) && n.Level <= x.Skills.Level("delving")).OrderByDescending(n => n.Level).FirstOrDefault();
                        string verdict = "no dungeon for level";
                        if (node != null)
                        {
                            var act = sim.Db.Activities.First(q => q.Target == node.Id);
                            var trace = new System.Collections.Generic.List<string>();
                            var res = (RealmBound.Core.Model.ActionState)planDelve.Invoke(sim.Brain, new object[] { x, node, act.Location, act.Id, trace });
                            RealmBound.Core.Sim.Delving.CanEnter(sim.Db, x, node, out var why);
                            verdict = $"{node.Name}: plan {(res == null ? "null" : res.Kind + (res.DelveNode != null ? " (delve)" : ""))} [{string.Join(" > ", trace)}] canEnter: {why ?? "yes"}; candidates {RealmBound.Core.Sim.Delving.Candidates(sim.Db, x, node).Count}";
                        }
                        Console.WriteLine($"    {x.Name} cb {x.CombatLevel} delving {x.Skills.Level("delving")} goal '{x.Current?.Describe(sim.Db)}' method {x.Current?.Method}: {verdict}");
                    }
                }
                { const string dl = "delving"; var dv = sim.State.Adventurers.Where(x => x.DelvesDone > 0).ToList(); var lap = sim.State.Adventurers.Where(x => x.Skills.Level("delving") > 1).ToList();
                  Console.WriteLine($"Dungeons: {dv.Sum(x => x.DelvesDone):N0} floors cleared by {dv.Count} delvers (of {lap.Count} with Delving > 1), {sim.State.Adventurers.Count(x => x.Delve != null)} inside now; avg Delving {(lap.Count > 0 ? lap.Average(x => x.Skills.Level(dl)) : 0):0.0}, top {(lap.Count > 0 ? lap.Max(x => x.Skills.Level(dl)) : 0)}"); }
                { var c = sim.Clash; var waiting = sim.State.ClashQueues.Sum(q => q.Ids.Count);
                  Console.WriteLine($"Banner Clash: {c.Started} matches ({c.Players} places, avg {(c.Started > 0 ? c.Players / (double)c.Started : 0):0.0} a match): {c.BannersDown} banners down, {c.TimeUps} on time, {c.Draws} draws, {c.Walkovers} walkovers; "
                      + $"{c.PointsPaid:N0} points paid; {waiting} queued now, {sim.State.Clashes.Count(m => !m.Over)} live; capes {sim.State.Adventurers.Count(x => x.Gear.Worn.ContainsValue("clash_banner_cape") || x.Bank.Has("clash_banner_cape") || x.Inv.Has("clash_banner_cape"))}; "
                      + $"herald calls {c.HeraldCallsMade} ({c.HeraldInvited} answered), joins {c.Joins}, biggest queue {c.MaxQueue}, dropped from queue {c.Dropped}; gave up waiting {sim.State.Adventurers.Sum(x => x.History.Count(h => h.Text.StartsWith("Gave up waiting for Banner Clash")))} (recent logs)");
                  if (c.LeftWhy.Count > 0) Console.WriteLine("  left mid-match: " + string.Join(" | ", c.LeftWhy.OrderByDescending(kv => kv.Value).Take(6).Select(kv => $"{kv.Value}x {kv.Key}"))); }
                { var e = sim.Events;
                  Console.WriteLine($"Realm events: {e.Held} held, {e.Won} won (prizes common {e.Prizes[0]}, uncommon {e.Prizes[1]}, rare {e.Prizes[2]}, legendary {e.Prizes[3]}); "
                      + $"{e.Entered} AI entries, avg {(e.Held > 0 ? e.Scorers / (double)e.Held : 0):0.0} scorers an event; cosmetics worn now {sim.State.Adventurers.Count(x => x.Gear.Worn.Values.Any(i => sim.Db.Rarity(i) != null))}");
                  var prizes = sim.Db.Wheels.Values.SelectMany(w => w.Slots).ToList();
                  Console.WriteLine("  prizes on the Tradehall (sold / listed now / wanted now / guide): " + string.Join("; ", prizes.Select(p => { var m = sim.Exchange.Market(p.Item);
                      return $"{sim.Db.ItemName(p.Item)} {m.TotalVolume}/{sim.Exchange.OrdersFor(p.Item, false).Sum(o => o.Remaining)}/{sim.Exchange.OrdersFor(p.Item, true).Sum(o => o.Remaining)}/{sim.Exchange.Guide(p.Item):N0}"; }))); }
                Console.WriteLine("Spells cast by AI: " + (sim.AiCasts.Count == 0 ? "none" : string.Join(", ", sim.AiCasts.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value:N0}")))
                    + $"; magic 21+ {sim.State.Adventurers.Count(x => !x.IsHuman && x.Skills.Level("magic") >= 21)}, 43+ {sim.State.Adventurers.Count(x => !x.IsHuman && x.Skills.Level("magic") >= 43)}");
                foreach (var line in sim.Director.Market.Report()) Console.WriteLine(line);
                Console.WriteLine("Companions active now: " + sim.State.Adventurers.Count(x => RealmBound.Core.Sim.GameRules.Companions(x, sim.Tick).Any()));
            }
            if (args.Contains("--styles"))
            {
                var archers = sim.State.Adventurers.Where(x => x.PreferredStyle == RealmBound.Core.Content.CombatStyle.Ranged || x.NaturalStyle == RealmBound.Core.Content.CombatStyle.Ranged).ToList();
                Console.WriteLine($"archers (preferred or natural): {archers.Count}, now melee {archers.Count(x => x.PreferredStyle == RealmBound.Core.Content.CombatStyle.Melee)}, goals: "
                    + string.Join(", ", archers.GroupBy(x => x.Current?.Kind.ToString() ?? "none").OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
                Console.WriteLine("archer failures: " + string.Join(" | ", archers.SelectMany(x => x.Failures).GroupBy(f => System.Text.RegularExpressions.Regex.Replace(f.Text, @"\d+", "#"))
                    .OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Count()}× {g.Key}")));
            }
            if (args.Contains("--styles"))
                foreach (var x in sim.State.Adventurers.Where(x => x.PreferredStyle != RealmBound.Core.Content.CombatStyle.Melee && x.Current?.Kind == RealmBound.Core.Model.GoalKind.CombatLevel).Take(2))
                    Console.WriteLine(WorldReport.Inspect(sim, x));
            string who = ArgS(args, "--who", null);   // e.g. --who Ranged : inspect adventurers whose goal or plan mentions it
            if (who != null)
            {
                Console.WriteLine($"--- adventurers working on '{who}' ---");
                foreach (var a in sim.State.Adventurers.Where(a => (a.Current?.Describe(sim.Db) ?? "").Contains(who) || a.Failures.Any(f => f.Text.Contains(who))).Take(3))
                    Console.WriteLine(WorldReport.Inspect(sim, a));
            }
            if (args.Contains("--xp-why")) { Console.WriteLine("--- XP by the goal it was earned under ---"); foreach (var l in RealmBound.Core.Diagnostics.XpSource.Report()) Console.WriteLine(l); }
            if (args.Contains("--raid-diag")) Console.WriteLine("--- raid parties ---" + Environment.NewLine + RealmBound.Core.Diagnostics.RaidDiag.Report());
            if (args.Contains("--stuck"))
            {
                Console.WriteLine("--- stuck adventurers ---");
                foreach (var a in sim.State.Adventurers.Where(a => a.Failures.Count(f => f.Text.StartsWith("Stuck") && f.Tick > sim.Tick - Simulation.TicksPerDay) > 3).Take(4))
                    Console.WriteLine(WorldReport.Inspect(sim, a));
            }
            Console.WriteLine("--- recent chat ---");
            foreach (var m in sim.State.Chat.Skip(Math.Max(0, sim.State.Chat.Count - chat)))
                Console.WriteLine($"[{m.Channel}] W{m.World} {m.FromName}: {m.Text}");
            Console.WriteLine("--- news ---");
            foreach (var n in sim.State.News.Skip(Math.Max(0, sim.State.News.Count - 12))) Console.WriteLine($"  day {n.Tick / Simulation.TicksPerDay}: {n.Text}");
            if (save != null)
            {
                SaveSystem.Write(save, sim.State, "headless", "Headless");
                var back = SaveSystem.Load(save, out _);
                Console.WriteLine($"Saved {new FileInfo(save).Length / 1024} KB; reload OK with {back.Adventurers.Count} adventurers, tick {back.Tick}");
                var sim2 = new Simulation(db, back);
                sim2.AdvanceTicks(Simulation.TicksPerHour);
                Console.WriteLine($"Resumed reloaded world for 1h: tick {sim2.Tick}, online {sim2.State.Adventurers.Count(a => a.Online)}");
            }
            return 0;
        }

        static string FindContentDir()
        {
            var dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8 && dir != null; i++)
            {
                var c = Path.Combine(dir, "Assets", "RealmBound", "Resources", "Content");
                if (Directory.Exists(c)) return c;
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }
            return Path.Combine("..", "..", "Assets", "RealmBound", "Resources", "Content");
        }

        // Hands every quest (or one, with --quest id) to a seasoned AI (level 60 everywhere, 50k coins) and reports
        // whether it finishes within three game days using the normal rules, how long it took and where it got stuck.
        static readonly string[] Watch = { "copper_ore", "tin_ore", "iron_ore", "coal", "gold_ore", "verdite_ore", "clay", "limestone", "spirit_quartz", "brimstone",
            "bronze_bar", "iron_bar", "steel_bar", "gold_bar", "verdite_bar", "bones", "wolf_bones", "bat_bones", "barrow_remains", "big_bones", "ogre_bones", "delver_bones", "wyrm_bones", "ancient_bones",
            "iron_platebody", "steel_platebody", "reinforced_iron_platebody", "iron_rivets", "bonemeal", "bone_arrows", "bone_satchel", "grave_iron_bar", "feather", "pale_energy", "flickering_energy" };

        static string Cat(ContentDb db, string id)
        {
            var d = db.Item(id);
            if (d == null) return "other";
            if (id.Contains("bone") && d.Category != "food" && d.Category != "ammo" && d.Category != "pouch" && d.Category != "tool" && !id.Contains("meal") && !id.Contains("shard") && !id.Contains("thrall") || id == "barrow_remains") return "bones";
            if (d.Category == "ore") return "ore & minerals";
            if (d.Category == "bar") return "bars & blocks";
            if (d.Slot != EquipSlot.None && d.Slot != EquipSlot.Ammo && (d.Category == "weapon" || d.Category == "armour" || d.Category == "tool")) return "equipment";
            return "other";
        }

        /// <summary>Ore, bone, bar and equipment flows, the Tradehall book, prices, spending by skill and inflation since the last checkpoint.</summary>
        static string EconReport(Simulation sim, int days)
        {
            var db = sim.Db; var L = sim.Ledger; var sb = new System.Text.StringBuilder();
            sb.AppendLine($"=== ECON ({days} days) ===");
            foreach (var cat in new[] { "ore & minerals", "bars & blocks", "bones", "equipment" })
            {
                long made = L.Produced.Where(kv => Cat(db, kv.Key) == cat).Sum(kv => kv.Value), used = L.Consumed.Where(kv => Cat(db, kv.Key) == cat).Sum(kv => kv.Value);
                long shop = L.SoldToShops.Where(kv => Cat(db, kv.Key) == cat).Sum(kv => kv.Value);
                sb.AppendLine($"  {cat,-15} produced {made,10:N0} | used up {used,10:N0} ({(made > 0 ? 100.0 * used / made : 0):0}%) | sold to NPC shops {shop,9:N0} ({(made > 0 ? 100.0 * shop / made : 0):0}%)");
            }
            long laid = L.Consumed.Where(kv => kv.Key.EndsWith("_remembrance_plate")).Sum(kv => kv.Value);
            sb.AppendLine($"  remembrance plate laid to rest {laid:N0} | equipment disassembled {L.Consumed.Where(kv => Cat(db, kv.Key) == "equipment").Sum(kv => kv.Value):N0}");
            sb.AppendLine("  top used up: " + string.Join(", ", L.Consumed.Where(kv => Cat(db, kv.Key) != "other").OrderByDescending(kv => kv.Value).Take(14).Select(kv => $"{kv.Key} {kv.Value:N0}")));
            var orders = sim.State.Orders.Where(o => o.Remaining > 0).ToList();
            sb.AppendLine($"  Tradehall: {orders.Count(o => o.Buy):N0} buy orders ({orders.Where(o => o.Buy).Sum(o => (long)o.Remaining):N0} items) | {orders.Count(o => !o.Buy):N0} sell orders ({orders.Where(o => !o.Buy).Sum(o => (long)o.Remaining):N0} items) | trades {L.Trades:N0}, {L.BuyQtyFilled:N0} items, {L.TradehallBuyers.Count:N0} distinct AI buyers");
            sb.AppendLine($"  order waits (item-weighted): buyers {(L.BuyQtyFilled > 0 ? L.BuyWaitTicks / L.BuyQtyFilled / Simulation.TicksPerHour : 0):0.0}h, sellers {(L.SellQtyFilled > 0 ? L.SellWaitTicks / L.SellQtyFilled / Simulation.TicksPerHour : 0):0.0}h");
            sb.AppendLine("  prices (guide/base, traded last day): " + string.Join("; ", Watch.Where(id => db.Item(id) != null).Select(id =>
            {
                var m = sim.Exchange.Market(id); long v = m.History.Count > 0 ? m.History[m.History.Count - 1].Volume : 0;
                return $"{id} {sim.Exchange.Guide(id)}/{db.Item(id).Value} ({v:N0})";
            })));
            var ex = sim.Exchange;
            sb.AppendLine($"  AI listings: {ex.ListedAlone:N0} only seller, {ex.ListedPatient:N0} patient, {ex.ListedHurried:N0} hurried, {ex.ListedUrgent:N0} needing coins, {ex.ListedCareless:N0} careless; {ex.ListedAtFloor:N0} held at the seller's lowest price"
                + $" | trades vs guide: {ex.TradedUnder:N0} under, {ex.TradedNear:N0} near, {ex.TradedOver:N0} over");
            {
                var ai = sim.State.Adventurers.Where(x => !x.IsHuman).ToList();
                bool Has(Adventurer x, string id) => x.Inv.Has(id) || x.Bank.Count(id) > 0 || x.Gear.Worn.ContainsValue(id);
                var regalia = db.Items.Values.Where(d => d.Category == "cosmetic" && d.Value >= 5000).Select(d => d.Id).ToList();
                var rares = db.Monsters.Values.SelectMany(m => m.Rare).Select(r => r.Item).Distinct().ToList();
                long sinceRegalia = regalia.Sum(id => (long)ai.Count(x => Has(x, id)) * db.Item(id).Value);
                sb.AppendLine($"  dreams: regalia owned " + string.Join(", ", regalia.Select(id => $"{id} {ai.Count(x => Has(x, id))}")) + $" (~{sinceRegalia:N0} coins)"
                    + $" | rares held {ai.Sum(x => rares.Count(id => Has(x, id)))} | saving for a dream now {ai.Count(x => x.Current?.Kind == GoalKind.EarnCoins && x.Current.Reason != null && x.Current.Reason.StartsWith("saving for a"))}"
                    + $" | supplying a shortage now {ai.Count(x => x.Current?.Kind == GoalKind.EarnCoins && x.Current.Item != null)} | top shortages: "
                    + string.Join(", ", sim.Exchange.TopShortages(5).Select(t => $"{t.item} {t.qty}@{t.price}")));
            }
            var arts = sim.State.Adventurers.Where(x => !x.IsHuman && x.Archetype == Archetype.Artisan).ToList();
            if (arts.Count > 0)
                sb.AppendLine($"  artisans {arts.Count}: median coins {arts.Select(x => x.Coins).OrderBy(c => c).ElementAt(arts.Count / 2):N0}, median total level {arts.Select(x => x.Skills.Total(db.Skills.Keys)).OrderBy(t => t).ElementAt(arts.Count / 2)}"
                    + $" | Tradehall items bought by type: " + string.Join(", ", L.BoughtByArchetype.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} {kv.Value:N0}"))
                    + $" | coins spent by type: " + string.Join(", ", L.SpentByArchetype.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} {kv.Value:N0}")));
            var pvpers = sim.State.Adventurers.Where(x => !x.IsHuman && x.Archetype == Archetype.Pvper).ToList();
            if (pvpers.Count > 0)
                sb.AppendLine($"  pvpers {pvpers.Count}: median combat {pvpers.Select(x => x.CombatLevel).OrderBy(c => c).ElementAt(pvpers.Count / 2)} (everyone {sim.State.Adventurers.Where(x => !x.IsHuman).Select(x => x.CombatLevel).OrderBy(c => c).ElementAt(sim.State.Adventurers.Count(x => !x.IsHuman) / 2)})"
                    + $", PvP kills {pvpers.Sum(x => x.PvpKills)} of {sim.State.Adventurers.Sum(x => x.PvpKills)} | hunting now {pvpers.Count(x => x.Current?.Kind == GoalKind.HuntPlayers)}, on a PvP world {pvpers.Count(x => x.Online && db.Worlds.Any(w => w.Id == x.World && w.Pvp))} of {pvpers.Count(x => x.Online)} online");
            long spent = L.SpentBySkill.Values.Sum();
            sb.AppendLine($"  AI spending {spent:N0} coins by goal: " + string.Join(", ", L.SpentBySkill.OrderByDescending(kv => kv.Value).Take(16).Select(kv => $"{kv.Key} {kv.Value:N0}")));
            // inflation: coins in circulation, and a price index over the 40 most traded goods (guide / base value)
            long coins = sim.State.Adventurers.Sum(x => x.Coins) + sim.State.Orders.Where(o => o.Buy).Sum(o => (long)o.Remaining * o.Price);
            var traded = sim.State.Market.Where(kv => kv.Value.TotalVolume > 0 && db.Item(kv.Key) != null).OrderByDescending(kv => kv.Value.TotalVolume).Take(40).ToList();
            double index = traded.Count == 0 ? 0 : traded.Average(kv => kv.Value.Guide / Math.Max(1, db.Item(kv.Key).Value));
            sb.AppendLine($"  coins in circulation {coins:N0} ({coins / Math.Max(1, sim.State.Adventurers.Count):N0} per adventurer) | price index (top 40 traded, guide/base) {index:0.00}");
            var tl = sim.State.Adventurers.Where(x => !x.IsHuman).Select(x => x.Skills.Total(db.Skills.Keys)).OrderBy(x => x).ToList();
            sb.AppendLine($"  total level median {tl[tl.Count / 2]}, p90 {tl[tl.Count * 9 / 10]}; Smithing/Prayer/Mining/Necromancy/Summoning/Divination/Invention medians (of those above 1): " +
                string.Join(", ", new[] { "smithing", "prayer", "mining", "necromancy", "summoning", "divination", "invention" }.Select(k =>
                {
                    var ls = sim.State.Adventurers.Select(x => x.Skills.Level(k)).Where(l => l > 1).OrderBy(l => l).ToList();
                    return ls.Count == 0 ? $"{k} -" : $"{k} {ls[ls.Count / 2]} (max {ls[ls.Count - 1]}, n {ls.Count})";
                })));
            sb.AppendLine("  realm XP by skill (thousands): " + string.Join(", ", db.Skills.Keys.Select(k => (k, xp: sim.State.Adventurers.Where(x => !x.IsHuman).Sum(x => (double)x.Skills.GetXp(k))))
                .OrderByDescending(t => t.xp).Select(t => $"{t.k} {t.xp / 1000:N0}")));
            if (Environment.GetEnvironmentVariable("RB_METHODS") != null)
            {
                var hist = sim.State.Adventurers.SelectMany(x => x.Decisions).Select(e => e.Text)
                    .Where(t => t.StartsWith("Training ") || t.StartsWith("New goal:") || t.StartsWith("Set aside"))
                    .Select(t => t.StartsWith("New goal:") ? System.Text.RegularExpressions.Regex.Replace(t.Split('(')[0], @"\d+x? ", "N ") : t.StartsWith("Set aside") ? "Set aside: " + t.Split(':').Last() : t)
                    .GroupBy(t => t).OrderByDescending(g => g.Count()).Take(70);
                foreach (var g in hist) sb.AppendLine($"  {g.Count(),6}  {g.Key}");
            }
            var acts = Environment.GetEnvironmentVariable("RB_ACTS");   // a regex of recipe/node/monster ids: adventurer-hours spent on each so far
            if (acts != null)
            {
                var rx = new System.Text.RegularExpressions.Regex(acts);
                var rows = db.Activities.Where(x => rx.IsMatch(x.Target ?? ""))
                    .Select(x => (x, h: (sim.Director.TotalParticipantTicks.TryGetValue(x.Id, out var t) ? t : 0) / (double)Simulation.TicksPerHour)).OrderByDescending(r => r.h).ToList();
                sb.AppendLine($"  activity hours ({rows.Count(r => r.h > 0)} of {rows.Count} used): " + string.Join("; ", rows.Select(r => $"{r.x.Target} {r.h:0}")));
            }
            var gsk = Environment.GetEnvironmentVariable("RB_GOAL");
            if (gsk != null)
                foreach (var x in sim.State.Adventurers.Where(x => x.Current?.Skill == gsk).Take(12))
                    sb.AppendLine($"  [{gsk}] {x.Name} lvl {x.Skills.Level(gsk)} coins {x.Coins} at {x.Location}: {x.PlanText}");
            if (Environment.GetEnvironmentVariable("RB_SLOWEST") != null)
                foreach (var x in sim.State.Adventurers.Where(x => !x.IsHuman).OrderBy(x => x.Skills.Total(db.Skills.Keys)).Take(6))
                {
                    sb.AppendLine($"  slow: {x.Name} total {x.Skills.Total(db.Skills.Keys)} coins {x.Coins} at {x.Location}; plan: {x.PlanText}");
                    foreach (var e in x.Decisions.Skip(Math.Max(0, x.Decisions.Count - 10))) sb.AppendLine("       " + e.Text);
                }
            return sb.ToString();
        }

        /// <summary>
        /// --load realm.rbworld [--hours 2]: loads a copy of a real realm (the file itself is only read), runs it a few game hours,
        /// then saves to a temp file and loads that back, checking it survives the round trip (director memory included).
        /// </summary>
        static int LoadCheck(ContentDb db, string path, int hours)
        {
            var sw = Stopwatch.StartNew();
            var state = SaveSystem.Load(path, out var recovered);
            var sim = new Simulation(db, state);
            int ai = sim.State.Adventurers.Count(a => !a.IsHuman);
            Console.WriteLine($"Loaded {Path.GetFileName(path)}{(recovered != null ? " (from backup " + recovered + ")" : "")} in {sw.ElapsedMilliseconds} ms: {ai} AI, day {sim.Tick / Simulation.TicksPerDay}, "
                + $"director memory {sim.State.Demand.Niches.Count} niches / {sim.State.Demand.Contested.Count} contested spots");
            sw.Restart();
            sim.AdvanceTicks(hours * Simulation.TicksPerHour);
            var fails = sim.State.Adventurers.Where(a => !a.IsHuman).SelectMany(a => a.Failures.Where(f => f.Tick > sim.Tick - hours * Simulation.TicksPerHour))
                .GroupBy(f => f.Text.Length > 60 ? f.Text.Substring(0, 60) : f.Text).OrderByDescending(g => g.Count()).Take(6);
            Console.WriteLine($"Ran {hours} game hours in {sw.ElapsedMilliseconds} ms; online now {sim.State.Adventurers.Count(a => a.Online)}; top failures: " + string.Join(" | ", fails.Select(g => g.Count() + "x " + g.Key)));
            string tmp = Path.Combine(Path.GetTempPath(), "rb_loadcheck" + SaveSystem.Extension);
            SaveSystem.Write(tmp, sim.State, "headless", "LoadCheck");
            var back = new Simulation(db, SaveSystem.Load(tmp, out _));
            bool ok = back.State.Adventurers.Count == sim.State.Adventurers.Count && back.Tick == sim.Tick
                      && back.State.Demand.Niches.Count == sim.State.Demand.Niches.Count && sim.State.Demand.Contested.All(c => c.Value < 0.1f || back.State.Demand.Contested.ContainsKey(c.Key));   // loading fades them one step, which drops the faintest
            Console.WriteLine($"Saved and reloaded: {(ok ? "ok" : "MISMATCH")} (AI {sim.State.Adventurers.Count}→{back.State.Adventurers.Count}, tick {sim.Tick}→{back.Tick}, niches {sim.State.Demand.Niches.Count}→{back.State.Demand.Niches.Count}, contested spots {sim.State.Demand.Contested.Count}→{back.State.Demand.Contested.Count})");
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), "rb_loadcheck*")) File.Delete(f);
            return ok ? 0 : 4;
        }

        static int QuestCheck(ContentDb db, string only, int seed, int runs)
        {
            int failed = 0;
            foreach (var q in db.QuestList.Where(x => only == null || x.Id == only))
                for (int r = 0; r < runs; r++)
                {
                    var sw = Stopwatch.StartNew();
                    var sim = WorldFactory.Create(db, seed + r, 40, 0);
                    var a = sim.State.Adventurers.First(x => !x.IsHuman);
                    int lvl = SeasonedLevel(db, q.Id, 0);
                    foreach (var s in db.Skills.Keys) if (a.Skills.Level(s) < lvl) a.Skills.AddXp(s, XpTable.XpForLevel(lvl) - a.Skills.GetXp(s));
                    foreach (var rq in q.Requirements) if (a.Skills.Level(rq.Skill) < rq.Level) a.Skills.AddXp(rq.Skill, XpTable.XpForLevel(rq.Level) - a.Skills.GetXp(rq.Skill));   // and the skills it asks for
                    a.Hitpoints = a.MaxHp; a.Bank.Add(db, "coins", 50000); a.Bank.Add(db, "cooked_lobster", 150);   // a seasoned adventurer keeps food in the bank
                    a.Online = true; a.World = 1;
                    var g = new Goal { Kind = GoalKind.CompleteQuest, Quest = q.Id };
                    a.Goals.Add(g); a.Current = g; a.Action = new ActionState { Kind = ActionKind.None };
                    sim.Schedule(a, sim.Tick + 1);
                    long start = sim.Tick;
                    bool Done() => sim.Quests.Status(a, q.Id) == QuestStatus.Completed;
                    for (int t = 0; t < 3 * Simulation.TicksPerDay && !Done(); t++)
                    {
                        if (a.Current != g && !Done()) { if (!a.Goals.Contains(g)) a.Goals.Add(g); a.Current = g; }
                        a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
                        sim.StepTick();
                    }
                    bool ok = Done();
                    if (!ok) failed++;
                    int step = a.Quests.TryGetValue(q.Id, out var p) ? p.Step : -1;
                    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {q.Id,-26} {Simulation.Duration(sim.Tick - start),-12} kills {a.KillCounts.Values.Sum(),5}  ({sw.ElapsedMilliseconds} ms){(ok ? "" : $"  stuck at step {step}: {(step >= 0 && step < q.Steps.Count ? q.Steps[step].Journal : "")}")}");
                    if (!ok)
                    {
                        foreach (var e in a.History.Skip(Math.Max(0, a.History.Count - 6))) Console.WriteLine("       history: " + e.Text);
                        foreach (var e in a.Failures.Skip(Math.Max(0, a.Failures.Count - 6))) Console.WriteLine("       failure: " + e.Text);
                        foreach (var e in a.Decisions.Skip(Math.Max(0, a.Decisions.Count - 8))) Console.WriteLine("       log: " + e.Text);
                        Console.WriteLine("       plan: " + a.PlanText);
                        Console.WriteLine($"       deaths {a.Deaths}, level {lvl} | doing: {a.Action?.Kind} {a.Action?.Target} at {a.Location} | kills: {string.Join(", ", a.KillCounts.Select(k => k.Key + " " + k.Value))} | pack {a.Inv.Slots.Count}: {string.Join(", ", a.Inv.Slots.Take(40).Select(x => x.Id + "x" + x.Qty))} | bank: {string.Join(", ", a.Bank.Slots.Take(40).Select(x => x.Id + "x" + x.Qty))}");
                    }
                }
            Console.WriteLine(failed == 0 ? "All quests finished." : $"{failed} run(s) unfinished.");
            return failed == 0 ? 0 : 3;
        }

        static int SeasonedLevel(ContentDb db, string quest, int depth)
        {
            var q = db.Quests[quest];
            int lvl = Math.Max(60, q.RequiredCombat + 25);
            if (depth < 10) foreach (var rq in q.RequiredQuests) lvl = Math.Max(lvl, SeasonedLevel(db, rq, depth + 1));
            return Math.Min(99, lvl);
        }

        static T Arg<T>(string[] a, string name, T def)
        {
            int i = Array.IndexOf(a, name);
            if (i < 0 || i + 1 >= a.Length) return def;
            return (T)Convert.ChangeType(a[i + 1], typeof(T), System.Globalization.CultureInfo.InvariantCulture);
        }
        static string ArgS(string[] a, string name, string def) { int i = Array.IndexOf(a, name); return i < 0 || i + 1 >= a.Length ? def : a[i + 1]; }
    }
}
