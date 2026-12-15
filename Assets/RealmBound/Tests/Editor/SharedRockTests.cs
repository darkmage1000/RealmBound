using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>A rock holds several ore, everyone mining it draws from the same pile, and the better miner gets more of it.</summary>
    public class SharedRockTests
    {
        const string Rock = "iron_rock";
        static ContentDb _db;
        static ContentDb Db => _db ?? (_db = ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text)));

        static (Simulation sim, string loc) World(int seed = 5)
        {
            var sim = WorldFactory.Create(Db, seed, 20, 0);
            return (sim, Db.LocationList.First(l => l.Nodes.Any(n => n.Node == Rock)).Id);
        }

        static Adventurer Miner(Simulation sim, int skip, int level, string pick, string loc, int world = 1)
        {
            var a = sim.State.Adventurers.Where(x => !x.IsHuman).Skip(skip).First();
            a.Online = true; a.World = world; a.Location = loc;
            a.Skills.Xp["mining"] = XpTable.XpForLevel(level);
            a.P = new Personality();   // neither pushy nor sociable
            a.Inv.Slots.Clear(); a.Gear = new Equipment(); a.Inv.Add(Db, pick, 1);
            a.Action = new ActionState { Kind = ActionKind.Gather, Location = loc, Target = Rock, NodeIndex = 0 };
            sim.JoinNode(a);
            return a;
        }

        [Test]
        public void EveryTreeHoldsSeveralLogsForEveryoneChoppingIt()
        {
            var trees = Db.Nodes.Values.Where(n => n.Skill == "woodcutting").ToList();
            Assert.GreaterOrEqual(trees.Count, 6);
            foreach (var n in trees)
            {
                Assert.IsTrue(n.HasStock, n.Id);
                Assert.GreaterOrEqual(n.StockMin, 4, n.Id);
                Assert.GreaterOrEqual(n.StockMax, n.StockMin, n.Id);
            }
            Assert.AreEqual("logs", GameRules.StockWord(Db.Nodes["oak_tree"]));
            Assert.AreEqual("The tree falls.", GameRules.EmptiedText(Db.Nodes["oak_tree"]));
            Assert.AreEqual("The rock is empty.", GameRules.EmptiedText(Db.Nodes[Rock]));
        }

        [Test]
        public void EveryOreRockHoldsSeveralAndRunsOut()
        {
            foreach (var n in Db.Nodes.Values.Where(n => n.Skill == "mining" && n.DepleteChance > 0))
            {
                Assert.GreaterOrEqual(n.StockMin, 2, n.Id);
                Assert.GreaterOrEqual(n.StockMax, n.StockMin, n.Id);
            }
            var (sim, loc) = World();
            var a = Miner(sim, 0, 60, "bronze_pickaxe", loc);
            for (int round = 0; round < 6; round++)
            {
                int stock = sim.NodeStock(1, loc, Rock, 0);
                Assert.That(stock, Is.InRange(Db.Nodes[Rock].StockMin, Db.Nodes[Rock].StockMax));
                for (int i = 0; i < stock; i++)
                {
                    Assert.AreEqual(stock - i, sim.NodeLeft(1, loc, Rock, 0));
                    Assert.AreEqual(i == stock - 1, sim.TakeFromNode(a, loc, Rock, 0));
                }
                sim.Deplete(1, loc, Rock, 0, 50);
                Assert.AreEqual(0, sim.NodeLeft(1, loc, Rock, 0));
                Assert.IsFalse(sim.State.NodeTaken.ContainsKey(Simulation.NodeKey(1, loc, Rock, 0)));
                sim.State.Tick += 50;
                Assert.Greater(sim.NodeLeft(1, loc, Rock, 0), 0, "it refills");
            }
        }

        [Test]
        public void TheBetterMinerTakesMostOfASharedRock()
        {
            var (sim, loc) = World();
            string best = Db.Items.Values.Where(i => i.ToolType == "pickaxe" && i.EquipReqs.All(r => r.Skill != "mining" || r.Level <= 60)).OrderByDescending(i => i.ToolTier).First().Id;
            var novice = Miner(sim, 0, 15, "bronze_pickaxe", loc); var expert = Miner(sim, 1, 60, best, loc);
            foreach (var q in Db.Items[best].EquipReqs) expert.Skills.Xp[q.Skill] = System.Math.Max(expert.Skills.Xp.TryGetValue(q.Skill, out var x) ? x : 0, XpTable.XpForLevel(q.Level));
            int n = 0, e = 0;
            for (int rock = 0; rock < 60; rock++)
            {
                foreach (var m in new[] { novice, expert })
                {
                    m.Inv.Remove("iron_ore", 99);
                    m.Action = new ActionState { Kind = ActionKind.Gather, Location = loc, Target = Rock, NodeIndex = 0 };
                    sim.JoinNode(m);
                }
                sim.Materialized.Add(novice.Id); sim.Materialized.Add(expert.Id);
                int stock = sim.NodeStock(1, loc, Rock, 0);
                for (int t = 0; t < 400 && sim.NodeAvailable(1, loc, Rock, 0); t++)
                {
                    foreach (var m in rock % 2 == 0 ? new[] { novice, expert } : new[] { expert, novice })
                        if (m.Action.Kind == ActionKind.Gather && m.Action.NodeIndex == 0 && sim.NodeAvailable(1, loc, Rock, 0)) sim.Actions.Step(m, out _);
                }
                int got = novice.Inv.Count("iron_ore") + expert.Inv.Count("iron_ore");
                Assert.AreEqual(stock, got, "nobody mines ore the rock doesn't hold, and none is lost");
                n += novice.Inv.Count("iron_ore"); e += expert.Inv.Count("iron_ore");
                sim.State.Tick += 100;
            }
            Assert.Greater(n, 0, "the beginner still gets some");
            Assert.Greater(e, n * 2, $"expert {e}, beginner {n}");
        }

        [Test]
        public void AStrongMinerJumpsOnABeginnersFullRock()
        {
            var (sim, loc) = World();
            int count = sim.NodeCount(loc, Rock);
            var novice = Miner(sim, 0, 15, "bronze_pickaxe", loc);
            var expert = Miner(sim, 1, 70, "bronze_pickaxe", loc); sim.LeaveNode(expert); expert.Action = new ActionState();
            for (int i = 1; i < count; i++)   // every free rock is down to its last ore
                while (sim.NodeLeft(1, loc, Rock, i) > 1) sim.TakeFromNode(novice, loc, Rock, i);
            Assert.AreEqual(0, sim.FindNode(1, loc, Rock, expert.Id), "more to gain by sharing the full one");
            sim.LeaveNode(novice); novice.Action = new ActionState();
            expert.Action = new ActionState { Kind = ActionKind.Gather, Location = loc, Target = Rock, NodeIndex = 0 }; sim.JoinNode(expert);
            for (int i = 1; i < count; i++) sim.State.NodeTaken.Remove(Simulation.NodeKey(1, loc, Rock, i));
            Assert.AreNotEqual(0, sim.FindNode(1, loc, Rock, novice.Id), "a beginner picks a free rock over fighting an expert for one");
        }

        [Test]
        public void PushyMinersMuscleInOnlyWhereTheyWouldWin()
        {
            var (sim, loc) = World();
            var pushy = Miner(sim, 0, 50, "bronze_pickaxe", loc); sim.LeaveNode(pushy); pushy.Action = new ActionState();
            pushy.P = new Personality { Competitiveness = 1f };
            var other = Miner(sim, 1, 15, "bronze_pickaxe", loc);
            int Jumps() { int j = 0; for (int i = 0; i < 400; i++) if (sim.FindNode(1, loc, Rock, pushy.Id) == 0) j++; return j; }
            int weak = Jumps();
            Assert.That(weak, Is.InRange(120, 320), "often, but not every time");
            other.Skills.Xp["mining"] = XpTable.XpForLevel(80);
            Assert.Less(Jumps(), 20, "not against someone who'd out-mine them");
        }

        [Test]
        public void AHalfMinedRockSurvivesASaveAndOldSavesStartFull()
        {
            var (sim, loc) = World();
            var a = Miner(sim, 0, 60, "bronze_pickaxe", loc);
            int stock = sim.NodeStock(1, loc, Rock, 0);
            sim.TakeFromNode(a, loc, Rock, 0); sim.TakeFromNode(a, loc, Rock, 0);
            var back = new Simulation(Db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "t")));
            Assert.AreEqual(stock - 2, back.NodeLeft(1, loc, Rock, 0));
            Assert.AreEqual(0, new WorldState().NodeTaken.Count);
        }

        [Test]
        public void ThePlayerKeepsMiningTheRockAndIsToldWhoGotWhat()
        {
            var (sim, loc) = World();
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true; h.World = 1; h.Location = loc; h.Skills.Xp["mining"] = XpTable.XpForLevel(60);
            h.Inv.Slots.Clear(); h.Inv.Add(Db, "bronze_pickaxe", 1);
            var rival = Miner(sim, 0, 15, "bronze_pickaxe", loc);
            Assert.IsTrue(sim.Player.StartGather(loc, Rock, 0), sim.Player.Message);
            StringAssert.Contains("sharing it with " + rival.Name, sim.Player.Message);
            sim.TakeFromNode(rival, loc, Rock, 0);
            int left = sim.NodeLeft(1, loc, Rock, 0);
            while (left > 1) { sim.Actions.Step(h, out var r); Assert.AreEqual(StepResult.Continue, r, "one click works the rock until it's empty"); left = sim.NodeLeft(1, loc, Rock, 0); }
            sim.TakeFromNode(rival, loc, Rock, 0); sim.Deplete(1, loc, Rock, 0, 50);   // the rival snatches the last one
            sim.Actions.Step(h, out var end);
            Assert.AreEqual(StepResult.Completed, end);
            Assert.AreEqual($"The rock is empty. You got {h.Inv.Count("iron_ore")} and {rival.Name} got 2.", sim.Actions.LastMessage);
        }
    }
}
