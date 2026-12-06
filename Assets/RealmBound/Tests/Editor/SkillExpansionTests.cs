using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Prayer book, potions, and the new skills' rules.</summary>
    public class SkillExpansionTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h) World()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 31, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            return (sim, h);
        }

        [Test]
        public void EveryItemHasAUse()
        {
            var db = Db();
            // an item is "used" if a recipe consumes it, a node needs it as bait or tool, it's equipment, food, a potion, a quest delivery, ammo, a rune or an auto-burying satchel
            var unused = db.Items.Values.Where(d =>
                !db.RecipesUsing.ContainsKey(d.Id) && d.AutoBuryPct == 0 && d.Slot == EquipSlot.None && d.Heal == 0 && !GameRules.IsPotion(d) && d.ToolType == null
                && !db.Nodes.Values.Any(n => n.Bait == d.Id) && !db.QuestList.Any(q => q.Steps.Any(s => s.Item == d.Id))
                && !db.SpellList.Any(s => s.Runes.Any(r => r.Item == d.Id)) && d.Id != "coins" && d.Id != "burnt_food" && d.Category != "ammo" && !db.LocationList.Any(l => l.KeyItem == d.Id))
                .Select(d => d.Id).ToList();
            Assert.IsEmpty(unused, "items with no use: " + string.Join(", ", unused));
        }

        [Test]
        public void PrayersNeedLevelAndPointsAndShareGroups()
        {
            var (sim, h) = World();
            Assert.IsFalse(sim.Player.TogglePrayer("iron_hide"), "level 13 prayer locked at level 1");
            h.Skills.Xp["prayer"] = XpTable.XpForLevel(20);
            GameRules.RechargePrayer(h);
            Assert.AreEqual(20, (int)h.PrayerPoints);
            Assert.IsTrue(sim.Player.TogglePrayer("stone_hide"));
            Assert.IsTrue(sim.Player.TogglePrayer("iron_hide"));
            Assert.IsFalse(h.ActivePrayers.Contains("stone_hide"), "same group: the stronger one replaces it");
            float before = GameRules.DefenseRoll(sim.Db, h, CombatStyle.Melee);
            h.ActivePrayers.Clear();
            Assert.Greater(before, GameRules.DefenseRoll(sim.Db, h, CombatStyle.Melee), "defence prayer raises defence");
        }

        [Test]
        public void PrayerDrainsAndSwitchesOffWhenEmpty()
        {
            var (sim, h) = World();
            h.Skills.Xp["prayer"] = XpTable.XpForLevel(10);
            GameRules.RechargePrayer(h);
            sim.Player.TogglePrayer("stone_hide");   // 3 points per minute
            for (int i = 0; i < Simulation.TicksPerMinute * 2; i++) sim.StepTick();
            Assert.That(h.PrayerPoints, Is.EqualTo(4f).Within(0.2f));
            for (int i = 0; i < Simulation.TicksPerMinute * 2; i++) sim.StepTick();
            Assert.AreEqual(0f, h.PrayerPoints);
            Assert.IsEmpty(h.ActivePrayers);
            h.Location = "chapel_of_dawn";
            Assert.IsTrue(sim.Player.PrayAtAltar("chapel_of_dawn"));
            Assert.AreEqual(10, (int)h.PrayerPoints);
        }

        [Test]
        public void PotionsBoostAndTonicsRestore()
        {
            var (sim, h) = World();
            h.Inv.Add(sim.Db, "attack_potion", 1); h.Inv.Add(sim.Db, "prayer_tonic", 1);
            int baseAtk = GameRules.AttackRoll(sim.Db, h, CombatStyle.Melee);
            Assert.IsTrue(sim.Player.Drink("attack_potion"));
            Assert.AreEqual(3, h.Boosts["attack"], "+3 at level 1");
            Assert.Greater(GameRules.AttackRoll(sim.Db, h, CombatStyle.Melee), baseAtk);
            h.Skills.Xp["prayer"] = XpTable.XpForLevel(40); h.PrayerPoints = 0;
            Assert.IsTrue(sim.Player.Drink("prayer_tonic"));
            Assert.AreEqual(17, (int)h.PrayerPoints, "7 + 25% of 40");
        }

        [Test]
        public void AgilityLapsGiveXpWithoutItemsAndSpeedUpTravel()
        {
            var (sim, h) = World();
            h.Location = "ridgeway";
            float slow = GameRules.AgilitySpeed(h);
            Assert.IsTrue(sim.Player.StartGather("ridgeway", "village_course", 0));
            int slots = h.Inv.UsedSlots;
            for (int i = 0; i < 400; i++) sim.StepTick();
            Assert.Greater(h.Skills.GetXp("agility"), 0);
            Assert.AreEqual(slots, h.Inv.UsedSlots, "laps award xp only");
            h.Skills.Xp["agility"] = XpTable.XpForLevel(50);
            Assert.Greater(GameRules.AgilitySpeed(h), slow);
        }

        [Test]
        public void BuryingBonesUsesThemUpForPrayerXp()
        {
            var (sim, h) = World();
            h.Inv.Add(sim.Db, "bones", 3);
            Assert.IsTrue(sim.Player.StartCraft("bury_bones", 0, h.Location));
            for (int i = 0; i < 30; i++) sim.StepTick();
            Assert.AreEqual(0, h.Inv.Count("bones"));
            Assert.AreEqual(3 * sim.Db.Recipes["bury_bones"].Xp, h.Skills.GetXp("prayer"), "xp already includes the prayer XpRate");
            Assert.AreEqual(3 * (int)System.Math.Round(5 * sim.Db.XpRate("prayer")), h.Skills.GetXp("prayer"));
        }
    }
}
