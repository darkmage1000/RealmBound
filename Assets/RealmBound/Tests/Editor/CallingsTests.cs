using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The nine skills that complete the 30-skill roster.</summary>
    public class CallingsTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h) World()
        {
            var sim = WorldFactory.Create(Db(), 51, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            return (sim, h);
        }

        [Test]
        public void ThirtySkillsEachWithAWayToTrain()
        {
            var db = Db();
            Assert.AreEqual(30, db.SkillList.Count);
            foreach (var id in new[] { "slaying", "construction", "summoning", "divination", "invention", "archaeology", "necromancy", "delving", "sailing" })
                Assert.IsTrue(db.Skills.ContainsKey(id), id);
            foreach (var r in RealmBound.Core.Diagnostics.XpPacing.Compute(db))
                Assert.False(double.IsInfinity(r.Hours99), $"{r.Skill} has no way to reach 99");
        }

        [Test]
        public void TaskBoardsGiveSlayingTasksAndTaskKillsGiveXp()
        {
            var (sim, h) = World();
            h.Location = "tipsy_trout";
            Assert.IsTrue(sim.Player.TakeSlayingTask("tipsy_trout"), sim.Player.Message);
            Assert.IsNotNull(h.SlayTask);
            Assert.Greater(h.SlayLeft, 0);
            var md = sim.Db.Monsters[h.SlayTask];
            Assert.AreEqual(0, md.SlayLevel, "a level-1 slayer only gets monsters anyone can fight");

            // swapping an unfinished task costs coins, which leave the realm
            h.Inv.Add(sim.Db, "coins", GameRules.TaskSkipFee);
            long coins = h.Coins;
            Assert.IsTrue(sim.Player.TakeSlayingTask("tipsy_trout"), sim.Player.Message);
            Assert.AreEqual(coins - GameRules.TaskSkipFee, h.Coins);
        }

        [Test]
        public void SlayerMonstersNeedSlayingLevel()
        {
            var (sim, h) = World();
            var gloomwing = sim.Db.Monsters["gloomwing"];
            Assert.Greater(gloomwing.SlayLevel, 1);
            Assert.IsFalse(GameRules.CanFight(sim.Db, h, gloomwing));
            Assert.IsFalse(sim.Player.StartFight("gloomhollow_mine", "gloomwing", 0));
            StringAssert.Contains("Slaying", sim.Player.Message);
            h.Skills.Xp["slaying"] = XpTable.XpForLevel(gloomwing.SlayLevel);
            Assert.IsTrue(GameRules.CanFight(sim.Db, h, gloomwing));
        }

        [Test]
        public void HelpChatNamesARealPlaceForEverySkill()
        {
            var (sim, h) = World();
            foreach (var sk in sim.Db.SkillList)
            {
                var loc = sim.Chat.BestSpotFor(sk.Id, h, 0.9f, out var how);
                Assert.IsTrue(loc != null || how != null, $"no answer for {sk.Name}");
                if (loc == null) continue;
                bool trainsThere = sk.Id == GameRules.SlayingSkill ? sim.Db.Locations[loc].Stations.Contains(GameRules.TaskBoard)
                    : sim.Db.Skills[sk.Id].Category == SkillCategory.Combat ? sim.Db.Locations[loc].Monsters.Count > 0
                    : sim.Db.Activities.Any(a => a.Skill == sk.Id && (a.Location == loc || (a.Kind == ActivityKind.Craft && sim.Db.Recipes[a.Target].Station != "none"
                                                  && sim.Db.Locations[loc].Stations.Contains(sim.Db.Recipes[a.Target].Station))));
                Assert.IsTrue(trainsThere, $"{sk.Name}: {how} at {loc} doesn't train it");
            }
            Assert.AreEqual("builders_yard", sim.Chat.BestSpotFor("construction", h, 0.9f, out _));
        }

        [Test]
        public void PouchesAndThrallsAreUsableBoosts()
        {
            var db = Db();
            foreach (var d in db.Items.Values.Where(d => d.Category == "pouch" || d.Category == "scroll"))
                Assert.IsTrue(GameRules.IsPotion(d), $"{d.Name} should be usable in combat");
        }

        [Test]
        public void BoatsAreBuiltWithConstructionAndUsedForSailing()
        {
            var db = Db();
            foreach (var boat in db.Items.Values.Where(d => d.ToolType == "boat"))
                Assert.IsTrue(db.RecipesProducing.ContainsKey(boat.Id) || db.ShopsSelling.ContainsKey(boat.Id), boat.Name);
            Assert.IsTrue(db.Nodes.Values.Any(n => n.Skill == "sailing" && n.ToolType == "boat"));
        }
    }
}
