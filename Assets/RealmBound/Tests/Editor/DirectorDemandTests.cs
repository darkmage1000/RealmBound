using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The population director's demand feedback: it damps failing niches, boosts empty ones and balances worlds, and touches nothing else.</summary>
    public class DirectorDemandTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        [Test]
        public void AFailingRaidLairLosesAppealAndWinsWinItBack()
        {
            var sim = WorldFactory.Create(Db(), 41, 5, 0);
            var demand = sim.Director.Demand;
            var lair = sim.Db.LocationList.First(l => l.MinParty > 0 && l.Monsters.Count > 0);
            var raid = new Goal { Kind = GoalKind.Raid, Item = lair.Id, Monster = lair.Monsters[0].Monster, Target = 1 };
            sim.Director.Refresh();
            float fresh = demand.Appeal(raid, 1);
            for (int i = 0; i < 12; i++) demand.Failed(raid);
            sim.Director.Refresh();
            float failing = demand.Appeal(raid, 1);
            Assert.Less(failing, fresh * 0.5f, "a lair where parties keep failing to gather should lose appeal");
            Assert.Greater(failing, 0f, "damped, never forbidden");
            for (int i = 0; i < 6; i++) sim.Publish(new SimEvent { Type = SimEventType.RaidCleared, Location = lair.Id, Monster = raid.Monster, World = 1, Value = 3 });
            sim.Director.Refresh();
            Assert.Greater(demand.Appeal(raid, 1), failing, "clears should win the appeal back");
        }

        [Test]
        public void AnEmptyNicheIsBoostedButOnlyModestly()
        {
            var sim = WorldFactory.Create(Db(), 42, 5, 0);
            var zone = sim.Db.LocationList.First(l => l.Pvp);
            var hunt = new Goal { Kind = GoalKind.HuntPlayers, Item = zone.Id, Target = 6 };
            sim.AdvanceTicks(Simulation.TicksPerHour * 13);
            float a = sim.Director.Demand.Appeal(hunt, 1);
            Assert.Greater(a, 1f, "nobody has fought anyone there: the niche should appeal a little more");
            Assert.LessOrEqual(a, 1.5f, "a nudge, not a takeover");
            sim.Publish(new SimEvent { Type = SimEventType.PlayerKilled, Location = zone.Id, World = 1 });
            sim.Director.Refresh();
            Assert.AreEqual(1f, sim.Director.Demand.Appeal(hunt, 1), 0.001f, "once someone has fought there it is no longer empty");
        }

        [Test]
        public void EverydayGoalsAreLeftToTheActivityCoverage()
        {
            var sim = WorldFactory.Create(Db(), 43, 5, 0);
            Assert.AreEqual(1f, sim.Director.Demand.Appeal(new Goal { Kind = GoalKind.ReachLevel, Skill = "mining", Target = 10 }, 1));
            Assert.AreEqual(1f, sim.Director.Demand.Appeal(new Goal { Kind = GoalKind.CombatLevel, Target = 10 }, 1));
        }

        [Test]
        public void ACrowdedWorldRepelsAndAnEmptyOneDraws()
        {
            var sim = WorldFactory.Create(Db(), 44, 60, 0);
            var busy = sim.Db.Worlds.First(w => w.Focus == "busy").Id;
            var plain = sim.Db.Worlds.First(w => w.Type == "Standard").Id;
            foreach (var a in sim.State.Adventurers.Where(x => !x.IsHuman)) { a.Online = true; a.World = busy; }
            sim.Director.Refresh();
            Assert.Less(sim.Director.Demand.WorldBalance(busy), 1f, "everyone piled into one world: it should draw fewer");
            Assert.Greater(sim.Director.Demand.WorldBalance(plain), 1f, "an empty world should draw more");
        }

        [Test]
        public void ContestedNodesMakeASpotLookCrowded()
        {
            var sim = WorldFactory.Create(Db(), 45, 5, 0);
            var act = sim.Db.Activities.First(x => x.Kind == ActivityKind.Gather);
            float before = sim.Director.Crowding(act.Id, 1);
            for (int i = 0; i < 6; i++) sim.Publish(new SimEvent { Type = SimEventType.NodeContested, Location = act.Location, Item = act.Target, World = 1 });
            Assert.Greater(sim.Director.Crowding(act.Id, 1), before, "repeated 'all nodes taken' should count as crowding");
            Assert.AreEqual(before, sim.Director.Crowding(act.Id, 2), 0.001f, "only in the world where it happened");
        }
    }
}
