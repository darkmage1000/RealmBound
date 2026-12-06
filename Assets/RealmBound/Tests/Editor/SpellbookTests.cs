using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Magic outside combat: teleports, alchemy, superheating and Bones to Loaves, cast by the same rules for everyone.</summary>
    public class SpellbookTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h) World(int magic)
        {
            var sim = WorldFactory.Create(Db(), 61, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            h.Skills.Xp[SkillIds.Magic] = XpTable.XpForLevel(magic);
            h.Inv.Slots.Clear();
            return (sim, h);
        }

        [Test]
        public void TheSpellbookIsWellFormed()
        {
            var db = Db();
            Assert.GreaterOrEqual(db.UtilityList.Count(s => s.Kind == "teleport"), 5);
            Assert.IsTrue(db.UtilityList.Any(s => s.Kind == "alchemy"));
            foreach (var s in db.UtilityList)
            {
                Assert.IsNotEmpty(s.Runes, s.Id);
                foreach (var r in s.Runes) Assert.IsTrue(db.Items.ContainsKey(r.Item), r.Item);
                if (s.Kind == "teleport") Assert.IsTrue(db.Locations.ContainsKey(s.Destination), s.Destination);
            }
            Assert.IsFalse(db.SpellList.Any(s => db.UtilitySpells.ContainsKey(s.Id)), "teleports are never picked as combat spells");
        }

        [Test]
        public void ATeleportTakesYouThereForItsRunes()
        {
            var (sim, h) = World(10);
            h.Location = "fernley";
            Assert.IsFalse(sim.Player.Cast("brackenford_teleport"), "no runes, no teleport");
            h.Inv.Add(sim.Db, "air_rune", 3); h.Inv.Add(sim.Db, "fire_rune", 1); h.Inv.Add(sim.Db, "chaos_rune", 1);
            Assert.IsFalse(sim.Player.Cast("highcrown_teleport"), "too low a level");
            Assert.IsTrue(sim.Player.Cast("brackenford_teleport"), sim.Player.Message);
            Assert.AreEqual("brackenford_square", h.Location);
            Assert.AreEqual(0, h.Inv.Count("air_rune") + h.Inv.Count("fire_rune") + h.Inv.Count("chaos_rune"), "runes used up");
            Assert.Greater(h.Skills.GetXp(SkillIds.Magic), XpTable.XpForLevel(10));
        }

        [Test]
        public void AlchemyTurnsAnItemIntoCoins()
        {
            var (sim, h) = World(55);
            h.Inv.Add(sim.Db, "fire_rune", 10); h.Inv.Add(sim.Db, "chaos_rune", 4);
            h.Inv.Add(sim.Db, "steel_platebody", 1);
            h.Inv.Add(sim.Db, "clash_banner_cape", 1);
            long before = h.Coins;
            var spell = sim.Db.UtilitySpells["greater_alchemy"];
            int pay = GameRules.AlchemyCoins(sim.Db, spell, "steel_platebody");
            Assert.AreEqual(sim.Db.Item("steel_platebody").Value * 70 / 100, pay);
            Assert.IsTrue(sim.Player.Cast("greater_alchemy", "steel_platebody"), sim.Player.Message);
            for (int i = 0; i < 10; i++) sim.StepTick();
            Assert.AreEqual(0, h.Inv.Count("steel_platebody"));
            Assert.AreEqual(before + pay, h.Coins);
            Assert.AreEqual(5, h.Inv.Count("fire_rune"));
            Assert.IsFalse(sim.Player.Cast("greater_alchemy", "clash_banner_cape"), "an earned cape can't be sold off");
        }

        [Test]
        public void SuperheatSmeltsAnywhereWithBothLevels()
        {
            var (sim, h) = World(43);
            h.Location = "fernley";
            h.Inv.Add(sim.Db, "fire_rune", 20); h.Inv.Add(sim.Db, "chaos_rune", 5);
            h.Inv.Add(sim.Db, "iron_ore", 2); h.Inv.Add(sim.Db, "coal", 4);
            Assert.IsFalse(sim.Player.StartCraft("superheat_iron", 0, h.Location), "needs Smithing 15 too");
            h.Skills.Xp["smithing"] = XpTable.XpForLevel(15);
            Assert.IsFalse(sim.Player.StartCraft("superheat_steel", 0, h.Location), "steel needs Smithing 30");
            Assert.IsTrue(sim.Player.StartCraft("superheat_iron", 1, h.Location), sim.Player.Message);
            for (int i = 0; i < 20; i++) sim.StepTick();
            Assert.AreEqual(1, h.Inv.Count("iron_bar"), "no furnace needed");
            Assert.Greater(h.Skills.GetXp("smithing"), XpTable.XpForLevel(15), "and it trains Smithing as well");
        }

        [Test]
        public void BonesToLoaves()
        {
            var (sim, h) = World(15);
            h.Inv.Add(sim.Db, "bones", 4); h.Inv.Add(sim.Db, "earth_rune", 2); h.Inv.Add(sim.Db, "water_rune", 2); h.Inv.Add(sim.Db, "mind_rune", 1);
            Assert.IsTrue(sim.Player.StartCraft("bones_to_loaves", 1, h.Location), sim.Player.Message);
            for (int i = 0; i < 10; i++) sim.StepTick();
            Assert.AreEqual(4, h.Inv.Count("bread"));
            Assert.AreEqual(0, h.Inv.Count("bones"));
        }
    }
}
