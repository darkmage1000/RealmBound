using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>While the human plays, more of the realm's own adventurers are online, and mostly in the human's world.</summary>
    public class PrimeTimeTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (int online, int inWorld) Run(int crowd, bool humanOn, int population = 300)
        {
            var sim = WorldFactory.Create(Db(), 77, population, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.World = 1; h.Online = humanOn;
            sim.State.Settings.PrimeTimeCrowd = crowd;
            sim.AdvanceTicks(Simulation.TicksPerHour / 2);
            var ai = sim.State.Adventurers.Where(a => !a.IsHuman).ToList();
            return (ai.Count(a => a.Online), ai.Count(a => a.Online && a.World == 1));
        }

        [Test]
        public void MorePlayOnlineWhileTheHumanIsOn()
        {
            var off = Run(100, humanOn: false);
            var on = Run(100, humanOn: true);
            Assert.GreaterOrEqual(on.inWorld, 95, $"in the human's world with them on {on.inWorld}, without {off.inWorld}");
            Assert.Greater(on.online, off.online);
        }

        // The default crowd is now 400; a realm still on an old default (100, then 200) moves up when it loads, a custom choice stays.
        [Test]
        public void OldDefaultCrowdMovesUpOnLoad()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 79, 50, 0);
            Assert.AreEqual(SimSettings.DefaultCrowd, sim.State.Settings.PrimeTimeCrowd);
            foreach (var (saved, expect) in new[] { (100, SimSettings.DefaultCrowd), (200, SimSettings.DefaultCrowd), (60, 60), (500, 500), (0, 0) })
            {
                sim.State.Settings.PrimeTimeCrowd = saved; sim.State.Settings.CrowdRev = 0;
                var back = new Simulation(db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Old")));
                Assert.AreEqual(expect, back.State.Settings.PrimeTimeCrowd, "saved with " + saved);
            }
        }

        [Test]
        public void LargerCrowdStartsRealSessionsInThePlayersWorld()
        {
            var crowd = Run(500, humanOn: true, population: 1500);
            Assert.GreaterOrEqual(crowd.inWorld, 490);
        }

        [Test]
        public void RealmGrowthSurvivesReloadAndStopsAtItsTarget()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 77, 20, 0);
            var human = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            var ids = sim.State.Adventurers.Select(a => a.Id).ToArray();
            sim.AdvanceTicks(Simulation.TicksPerMinute);
            Assert.AreEqual(21, sim.State.Adventurers.Count);
            sim.State.Settings.PopulationTarget = 33;
            sim.AdvanceTicks(Simulation.TicksPerMinute);
            Assert.AreEqual(30, sim.State.Adventurers.Count(a => !a.IsHuman));
            sim = new Simulation(db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Growing")));
            sim.AdvanceTicks(Simulation.TicksPerMinute * 2);
            Assert.AreEqual(33, sim.State.Adventurers.Count(a => !a.IsHuman));
            Assert.Zero(sim.State.Settings.PopulationTarget);
            Assert.IsTrue(ids.All(sim.ById.ContainsKey));
            Assert.IsTrue(sim.ById[human.Id].IsHuman);
            Assert.AreEqual(34, sim.State.Adventurers.Select(a => a.Name.ToLowerInvariant()).Distinct().Count());
            sim.State.Settings.PopulationTarget = 100;
            sim.AdvanceTicks(Simulation.TicksPerMinute);
            sim.State.Settings.PopulationTarget = 0;
            sim.AdvanceTicks(Simulation.TicksPerMinute);
            Assert.AreEqual(43, sim.State.Adventurers.Count(a => !a.IsHuman));
        }

        // A raid that came to nothing (the party never gathered, or they gave it up) is a rest too: they don't go straight
        // back for another, so a busy world isn't swallowed by raid groups forming and falling apart.
        [Test]
        public void ACalledOffRaidNeedsARestBeforeTheNext()
        {
            var sim = WorldFactory.Create(Db(), 80, 5, 0);
            var a = sim.State.Adventurers[0];
            Assert.IsTrue(RealmBound.Core.Sim.Raids.Rested(sim, a));
            sim.AdvanceTicks(10);
            a.RaidCalledOffTick = sim.Tick;
            Assert.IsFalse(RealmBound.Core.Sim.Raids.Rested(sim, a));
            sim.AdvanceTicks(2 * Simulation.TicksPerHour);
            Assert.IsTrue(RealmBound.Core.Sim.Raids.Rested(sim, a));
        }

        // An extra session in the human's world ends without starting a multi-day break: those are decided at the end of
        // an adventurer's own sessions.
        [Test]
        public void DropInSessionsDontStartBreaks()
        {
            var sim = WorldFactory.Create(Db(), 81, 60, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.World = 1; h.Online = true;
            foreach (var a in sim.State.Adventurers.Where(a => !a.IsHuman))
            {
                if (a.Online) sim.Brain.Logout(a, "test");   // an own session ending may start a break: clear it, then test drop-ins only
                a.BreakUntilTick = 0;
            }
            foreach (var a in sim.State.Adventurers.Where(a => !a.IsHuman))
                for (int i = 0; i < 40; i++)
                {
                    a.Frustration = 1f;                     // the most likely to take a break
                    sim.Brain.Login(a, sim.Tick + Simulation.TicksPerHour, joinWorld: 1);
                    sim.Brain.Logout(a, "session over");
                }
            Assert.IsTrue(sim.State.Adventurers.Where(a => !a.IsHuman).All(a => a.BreakUntilTick <= sim.Tick), "no drop-in started a break");
        }

        [Test]
        public void PrimeTimeCanBeTurnedOff()
        {
            var off = Run(0, humanOn: false);
            var on = Run(0, humanOn: true);
            Assert.LessOrEqual(on.online, off.online + 5);
        }

        [Test]
        public void DropInsAreRealSessionsThatEnd()
        {
            var sim = WorldFactory.Create(Db(), 78, 200, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.World = 1; h.Online = true;
            sim.State.Settings.PrimeTimeCrowd = 80;
            sim.AdvanceTicks(Simulation.TicksPerHour / 2);
            var dropped = sim.State.Adventurers.Where(a => !a.IsHuman && a.Online).ToList();
            Assert.IsTrue(dropped.All(a => a.SessionEndTick < sim.Tick + Simulation.TicksPerDay), "every session has an end");   // (some are past it, finishing a fight)
            h.Online = false;                                  // the human logs off: drop-ins finish their sessions and leave
            sim.AdvanceTicks(Simulation.TicksPerHour * 8);
            Assert.Less(sim.State.Adventurers.Count(a => !a.IsHuman && a.Online), dropped.Count);
        }
    }
}
