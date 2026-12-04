using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Diagnostics;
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
            var sw = Stopwatch.StartNew();
            // create with no history, then run the requested days in report chunks
            var sim = WorldFactory.Create(db, seed, pop, 0);
            Console.WriteLine($"Created {pop} adventurers in {sw.ElapsedMilliseconds} ms");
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
                if (RealmBound.Core.Diagnostics.Prof.Enabled) { Console.WriteLine(RealmBound.Core.Diagnostics.Prof.Report()); Console.WriteLine(RealmBound.Core.Diagnostics.Prof.TallyReport()); RealmBound.Core.Diagnostics.Prof.Reset(); }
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

        static T Arg<T>(string[] a, string name, T def)
        {
            int i = Array.IndexOf(a, name);
            if (i < 0 || i + 1 >= a.Length) return def;
            return (T)Convert.ChangeType(a[i + 1], typeof(T), System.Globalization.CultureInfo.InvariantCulture);
        }
        static string ArgS(string[] a, string name, string def) { int i = Array.IndexOf(a, name); return i < 0 || i + 1 >= a.Length ? def : a[i + 1]; }
    }
}
