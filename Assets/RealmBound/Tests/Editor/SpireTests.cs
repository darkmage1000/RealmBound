using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The Azure Spire's three floors and the sanctum the quest unseals.</summary>
    public class SpireTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        [Test]
        public void TheSpireHasThreeFloorsAndALockedTop()
        {
            var db = Db();
            var floors = db.LocationList.Where(l => l.Inside == "azure_spire").OrderBy(l => l.Floor).ToList();
            Assert.AreEqual(new[] { 1, 2 }, floors.Select(l => l.Floor).ToArray());
            var sanctum = floors[1];
            Assert.AreEqual("spire_divided", sanctum.RequiresQuest);
            Assert.IsTrue(sanctum.Monsters.Any(m => m.Monster == "umbral_eidolon"));
            Assert.IsTrue(floors[0].Monsters.Any(m => m.Monster == "magister_vael"), "Vael (the quest's target) stays reachable below the seal");
        }

        [Test]
        public void TheSanctumDoorOpensOnlyAfterTheQuest()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 91, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.World = 1; h.Online = true;
            Assert.IsFalse(GameRules.LocationAccessible(db, h, "spire_sanctum"));
            Assert.IsFalse(sim.Player.StartFight("spire_sanctum", "umbral_eidolon", 0));
            StringAssert.Contains("The Spire Divided", sim.Player.Message);
            h.Quests["spire_divided"] = new QuestProgress { Completed = true };
            Assert.IsTrue(GameRules.LocationAccessible(db, h, "spire_sanctum"));
        }
    }
}
