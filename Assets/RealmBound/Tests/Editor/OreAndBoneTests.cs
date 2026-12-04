using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The ore and bone expansion: every new material has somewhere to go, and the new sinks really consume it.</summary>
    public class OreAndBoneTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h) World()
        {
            var sim = WorldFactory.Create(Db(), 43, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            return (sim, h);
        }

        static void Run(Simulation sim, int ticks = 3000) { for (int t = 0; t < ticks && sim.Player.Busy; t++) sim.StepTick(); }

        [Test]
        public void EveryNewMaterialHasAUse()
        {
            var db = Db();
            var mats = new[] { "clay", "limestone", "spirit_quartz", "brimstone", "fired_brick", "clay_urn", "limestone_block",
                               "bat_bones", "wolf_bones", "barrow_remains", "ogre_bones", "elder_wyrm_bones", "long_bone", "curved_bone",
                               "blessed_bone_shard", "ash_urn", "great_ash_urn", "grave_iron_bar", "grave_steel_bar", "bone_arrowheads",
                               "bonemeal", "wolf_bonemeal", "big_bonemeal", "ogre_bonemeal", "wyrm_bonemeal", "ancient_bonemeal" };
            foreach (var m in mats)
            {
                Assert.IsNotNull(db.Item(m), m);
                bool used = db.Recipes.Values.Any(r => r.Inputs.Any(i => i.Item == m)) || db.Quests.Values.Any(q => q.Steps.Any(s => s.Item == m));
                Assert.IsTrue(used, $"{m} is used by some recipe or quest");
                bool made = db.Recipes.Values.Any(r => r.Outputs.Any(o => o.Item == m)) || db.Nodes.Values.Any(n => n.Products.Contains(m))
                            || db.Monsters.Values.Any(x => x.Always.Concat(x.Drops).Any(d => d.Item == m));
                Assert.IsTrue(made, $"{m} can be obtained");
            }
            // every metal tier gets reinforced armour (which can be taken apart), remembrance plate, throwing knives and spikes
            foreach (var metal in new[] { "bronze", "iron", "steel", "verdite", "emberite", "starmetal" })
            {
                Assert.IsTrue(db.Recipes.ContainsKey($"smith_reinforced_{metal}_platebody"), metal);
                Assert.IsTrue(db.Recipes.ContainsKey($"disassemble_reinforced_{metal}_platebody"), metal);
                Assert.IsTrue(db.Recipes.ContainsKey($"inter_{metal}_remembrance_plate"), metal);
                Assert.IsNotNull(db.Item($"{metal}_throwing_knife"), metal);
                Assert.IsTrue(GameRules.IsPotion(db.Item($"{metal}_armour_spikes")), metal + " spikes are a consumable boost");
            }
        }

        [Test]
        public void RemembrancePlateIsForgedThenLaidToRest()
        {
            var (sim, h) = World();
            var smith = sim.Db.Recipes["smith_iron_remembrance_plate"];
            var lay = sim.Db.Recipes["inter_iron_remembrance_plate"];
            string forge = sim.Db.LocationList.First(l => l.Stations.Contains("anvil") && l.Stations.Contains("cenotaph")).Id;
            h.Skills.Xp["smithing"] = XpTable.XpForLevel(lay.Level);
            h.Inv.Add(sim.Db, "hammer", 1);
            h.Inv.Add(sim.Db, "iron_bar", 6);
            h.Location = forge;
            Assert.IsTrue(sim.Player.StartCraft(smith.Id, 1, forge), sim.Player.Message);
            Run(sim);
            if (h.Inv.Count("iron_remembrance_plate") == 0) { h.Inv.Add(sim.Db, "iron_bar", 6); sim.Player.StartCraft(smith.Id, 1, forge); Run(sim); }
            Assert.AreEqual(1, h.Inv.Count("iron_remembrance_plate"));
            Assert.IsFalse(sim.Db.Item("iron_remembrance_plate").Tradeable, "remembrance armour can't be traded");
            long xp = h.Skills.GetXp("smithing");
            Assert.IsTrue(sim.Player.StartCraft(lay.Id, 1, forge), sim.Player.Message);
            Run(sim);
            Assert.AreEqual(0, h.Inv.Count("iron_remembrance_plate"), "the plate is used up");
            Assert.Greater(h.Skills.GetXp("smithing"), xp);
            Assert.Greater(sim.Ledger.Consumed["iron_remembrance_plate"], 0, "the economy ledger saw it consumed");
        }

        [Test]
        public void BoneSatchelBuriesDropsAsYouFight()
        {
            var (sim, h) = World();
            Assert.IsFalse(sim.Actions.AutoBury(h, "big_bones", 2), "no satchel, no auto-bury");
            h.Inv.Add(sim.Db, "bone_satchel", 1);
            Assert.IsFalse(sim.Actions.AutoBury(h, "big_bones", 2), "needs the Prayer level to use it");
            h.Skills.Xp["prayer"] = XpTable.XpForLevel(30);
            long xp = h.Skills.GetXp("prayer");
            Assert.IsTrue(sim.Actions.AutoBury(h, "big_bones", 2));
            Assert.GreaterOrEqual(h.Skills.GetXp("prayer"), xp + sim.Db.Recipes["bury_big_bones"].Xp * 2 - 1, "full burial XP for both bones");
            Assert.AreEqual(0, h.Inv.Count("big_bones"), "the bones never reach the pack");
            Assert.IsFalse(sim.Actions.AutoBury(h, "iron_ore", 1), "only bones");
        }

        [Test]
        public void HouseGildedAltarIsAlsoAnAltar()
        {
            var (sim, h) = World();
            h.Inv.Add(sim.Db, "coins", GameRules.HouseCost);
            Assert.IsTrue(sim.Player.BuyHouse(), sim.Player.Message);
            Assert.IsFalse(GameRules.HasStation(sim.Db, h, GameRules.HouseLocation, "gilded_altar"));
            h.House.Furniture.Add("build_gilded_altar");
            Assert.IsTrue(GameRules.HasStation(sim.Db, h, GameRules.HouseLocation, "gilded_altar"));
            Assert.IsTrue(GameRules.HasStation(sim.Db, h, GameRules.HouseLocation, "altar"), "pray and offer at home");
            Assert.Greater(sim.Db.Recipes["gild_offer_big_bones"].Xp, sim.Db.Recipes["offer_big_bones"].Xp, "the gilded altar is better");
            Assert.IsTrue(sim.Player.PrayAtAltar(GameRules.HouseLocation), sim.Player.Message);
        }

        [Test]
        public void CommissionsAreRepeatableSmithingWork()
        {
            var db = Db();
            var cs = db.Quests.Values.Where(q => q.Id.StartsWith("commission_")).ToList();
            Assert.GreaterOrEqual(cs.Count, 5);
            foreach (var q in cs)
            {
                Assert.IsTrue(q.Repeatable, q.Id);
                var deliver = q.Steps.First(s => s.Kind == QuestStepKind.Deliver);
                var make = db.Recipes.Values.FirstOrDefault(r => r.Outputs.Any(o => o.Item == deliver.Item));
                Assert.IsNotNull(make, q.Id + " delivers something craftable");
                int req = q.Requirements.First(r => r.Skill == "smithing").Level;
                Assert.GreaterOrEqual(req, make.Level, q.Id + ": the requirement covers making the item");
            }
        }
    }
}
