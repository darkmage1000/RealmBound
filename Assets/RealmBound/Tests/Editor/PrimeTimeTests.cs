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

        static (int online, int inWorld) Run(int crowd, bool humanOn)
        {
            var sim = WorldFactory.Create(Db(), 77, 300, 0);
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

        // The default crowd is now 200; a realm still on the old default of 100 moves up when it loads, a custom choice stays.
        [Test]
        public void OldDefaultCrowdMovesUpOnLoad()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 79, 50, 0);
            Assert.AreEqual(SimSettings.DefaultCrowd, sim.State.Settings.PrimeTimeCrowd);
            foreach (var (saved, expect) in new[] { (100, SimSettings.DefaultCrowd), (60, 60), (0, 0) })
            {
                sim.State.Settings.PrimeTimeCrowd = saved; sim.State.Settings.CrowdRev = 0;
                var back = new Simulation(db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Old")));
                Assert.AreEqual(expect, back.State.Settings.PrimeTimeCrowd, "saved with " + saved);
            }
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
