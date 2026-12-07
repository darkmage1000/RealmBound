using System.Linq;
using NUnit.Framework;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Rules, economy, persistence and simulation invariants. Run from Window ▸ General ▸ Test Runner (EditMode).</summary>
    public class CoreTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        [Test]
        public void ContentLoadsWithoutWarnings()
        {
            var db = Db();
            Assert.IsEmpty(db.Warnings, string.Join("\n", db.Warnings));
            Assert.Greater(db.Activities.Count, 50);
            Assert.IsNotNull(db.ExchangeLocation);
        }

        [Test]
        public void XpCurveIsMonotonicAndReaches99()
        {
            for (int l = 2; l <= 99; l++) Assert.Greater(XpTable.XpForLevel(l), XpTable.XpForLevel(l - 1));
            Assert.AreEqual(99, XpTable.LevelForXp(XpTable.XpForLevel(99)));
            Assert.AreEqual(1, XpTable.LevelForXp(0));
        }

        [Test]
        public void GatesRememberTheirPositionPerWorld()
        {
            const string gate = "haverley_fields_west_gate";
            var db = Db();
            var sim = WorldFactory.Create(db, 12, 1, 0);
            var human = WorldFactory.CreateHuman(sim, "Farmer", new Appearance());
            human.World = 1;
            Assert.IsFalse(sim.Player.IsGateOpen(gate));
            sim.Player.SetGateOpen(gate, true);
            var restored = new Simulation(db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Farm")));
            Assert.IsTrue(restored.Player.IsGateOpen(gate));
            restored.Human.World = 2;
            Assert.IsFalse(restored.Player.IsGateOpen(gate));
            restored.Player.SetGateOpen(gate, true);
            restored.Human.World = 1;
            restored.Player.SetGateOpen(gate, false);
            Assert.IsFalse(restored.Player.IsGateOpen(gate));
            restored.Human.World = 2;
            Assert.IsTrue(restored.Player.IsGateOpen(gate));
        }

        [Test]
        public void InventoryRespectsSlotsAndStacking()
        {
            var db = Db();
            var inv = new Inventory();
            Assert.AreEqual(28, inv.Add(db, "copper_ore", 40));
            Assert.IsTrue(inv.IsFull);
            Assert.AreEqual(0, inv.Add(db, "tin_ore", 1));
            var inv2 = new Inventory();
            inv2.Add(db, "feather", 500); inv2.Add(db, "feather", 500);
            Assert.AreEqual(1, inv2.UsedSlots);
            Assert.AreEqual(1000, inv2.Count("feather"));
        }

        [Test]
        public void GeneralStoreRefusesWorthlessStacks()
        {
            // shops never print coins for cheap goods: feathers go to fletchers on the Tradehall, burnt food is junk
            var db = Db();
            var sim = WorldFactory.Create(db, 7, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Cook", new Appearance());
            h.Inv.Slots.Clear();
            h.Inv.Add(db, "burnt_food", 3);
            h.Inv.Add(db, "feather", 200);
            h.Inv.Add(db, "goblin_banner", 1);
            long coins = h.Coins;
            int feathers = sim.Shops.Stock("general_store", "feather");

            Assert.AreEqual(0, sim.Player.Sell("tackle_shop", "burnt_food", 1));
            Assert.AreEqual(0, sim.Player.Sell("general_store", "goblin_banner", 1));
            Assert.AreEqual(0, sim.Player.Sell("general_store", "burnt_food", 10));
            Assert.AreEqual(0, sim.Player.Sell("general_store", "feather", 200));
            StringAssert.Contains("Tradehall", sim.Player.Message);
            Assert.AreEqual(0, sim.Player.Sell("general_store", "coins", 1));
            Assert.AreEqual(coins, h.Coins);
            Assert.AreEqual(1, h.Inv.Count("goblin_banner"));
            Assert.AreEqual(3, h.Inv.Count("burnt_food"));
            Assert.AreEqual(200, h.Inv.Count("feather"));
            Assert.AreEqual(feathers, sim.Shops.Stock("general_store", "feather"));
        }

        [TestCase("burnt_food")]
        [TestCase("feather")]
        public void DroppingOnlyRemovesTheRequestedPackItems(string item)
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 7, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Cook", new Appearance());
            h.Inv.Slots.Clear();
            h.Inv.Add(db, item, 4);
            h.Inv.Add(db, "tin_ore", 1);
            h.Bank.Add(db, item, 5);
            long destroyed = sim.State.EconomyToday.ItemsDestroyed;

            sim.Player.Drop(item, 1);
            Assert.AreEqual(3, h.Inv.Count(item));
            sim.Player.Drop(item, 20);
            sim.Player.Drop(item, 1);
            Assert.AreEqual(0, h.Inv.Count(item));
            Assert.AreEqual(1, h.Inv.Count("tin_ore"));
            Assert.AreEqual(5, h.Bank.Count(item));
            Assert.AreEqual(destroyed + 4, sim.State.EconomyToday.ItemsDestroyed);
        }

        [Test]
        public void ExchangeEscrowsMatchesAndTaxes()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 7, 2, 0);
            var seller = sim.State.Adventurers[0]; var buyer = sim.State.Adventurers[1];
            seller.Location = buyer.Location = db.ExchangeLocation; seller.Ironman = buyer.Ironman = false;
            seller.Inv.Slots.Clear(); seller.Bank.Slots.Clear(); seller.Inv.Add(db, "iron_ore", 10);
            buyer.Inv.Slots.Clear(); buyer.Bank.Slots.Clear(); buyer.Inv.Add(db, "coins", 1000);
            long coinsBefore = seller.Coins + buyer.Coins;
            var sell = sim.Exchange.Place(seller, "iron_ore", false, 10, 20, out _);
            Assert.IsNotNull(sell);
            Assert.AreEqual(0, seller.Inv.Count("iron_ore"), "items go into escrow");
            sim.Exchange.Place(buyer, "iron_ore", true, 10, 25, out _);
            Assert.AreEqual(10, buyer.Bank.Count("iron_ore"));
            Assert.AreEqual(1000 - 200, buyer.Coins, "trade settles at the resting price and refunds the difference");
            Assert.AreEqual(200 - 4, seller.Coins, "2% tax is destroyed");
            Assert.AreEqual(coinsBefore - 4, seller.Coins + buyer.Coins);
        }

        [Test]
        public void MeleeMustHaveReachOnTheAttackTickWhileSpellsCanStillLand()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 413, 1, 0);
            var caster = WorldFactory.CreateHuman(sim, "Caster", new Appearance());
            caster.Online = true;
            sim.Player.Unequip(EquipSlot.Weapon);
            caster.Inv.Add(db, "air_rune", 20);
            caster.Inv.Add(db, "mind_rune", 20);
            Assert.IsTrue(sim.Player.SelectSpell("wind_bolt"));
            Assert.IsTrue(sim.Player.StartFight("haverley_fields", "cow", 0));
            var fight = caster.Action;
            int hp = caster.Hitpoints;
            sim.Actions.InAttackReach = (a, style) => style == CombatStyle.Magic;
            sim.AdvanceTicks(7);
            Assert.Greater(fight.LastAttackTick, 0);
            Assert.AreEqual(0, fight.LastMonsterAttackTick);
            Assert.AreEqual(hp, caster.Hitpoints);
            Assert.Greater(caster.Skills.GetXp(SkillIds.Magic), 0);
            int runes = caster.Inv.Count("mind_rune");
            sim.Actions.InAttackReach = (a, style) => false;
            sim.AdvanceTicks(10);
            Assert.AreEqual(runes, caster.Inv.Count("mind_rune"));
            Assert.AreEqual(0, fight.LastMonsterAttackTick);
            sim.Actions.InAttackReach = (a, style) => style == CombatStyle.Melee;
            sim.AdvanceTicks(1);
            Assert.AreEqual(sim.Tick, fight.LastMonsterAttackTick);
            Assert.AreEqual(runes, caster.Inv.Count("mind_rune"));
        }

        [Test]
        public void ChosenSpellSpendsItsOwnRunesAndStopsWhenTheyRunOut()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 42, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Caster", new Appearance());
            h.Online = true;
            sim.Player.SelectCombatStyle(CombatStyle.Magic);
            Assert.IsFalse(sim.Player.SelectSpell("water_bolt"));
            h.Skills.Xp[SkillIds.Magic] = XpTable.XpForLevel(13);
            Assert.IsTrue(sim.Player.SelectSpell("water_bolt"));
            Assert.IsFalse(sim.Player.SelectSpell("missing"));
            Assert.IsFalse(sim.Player.StartFight("haverley_fields", "cow", 0), "a dagger cannot cast");
            h.Inv.Add(db, "staff_of_air", 1);
            Assert.IsTrue(sim.Player.Equip("staff_of_air"));
            h.Inv.Add(db, "mind_rune", 6);
            h.Inv.Add(db, "fire_rune", 6);
            h.Inv.Add(db, "water_rune", 1);
            Assert.IsTrue(sim.Player.StartFight("haverley_fields", "cow", 0));
            sim.AdvanceTicks(10);
            Assert.AreEqual(0, h.Inv.Count("water_rune"));
            Assert.AreEqual(5, h.Inv.Count("mind_rune"));
            Assert.AreEqual(6, h.Inv.Count("fire_rune"));
            Assert.IsFalse(sim.Player.Busy);
            Assert.IsFalse(sim.Player.StartFight("haverley_fields", "cow", 0));
            StringAssert.Contains("Water Bolt", sim.Player.Message);
            Assert.AreEqual(-1, sim.Monster(h.World, "haverley_fields", "cow", 0).EngagedBy);

            var reloaded = new Simulation(db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Combat")));
            Assert.AreEqual(CombatStyle.Magic, reloaded.Human.SelectedStyle);
            Assert.AreEqual("water_bolt", reloaded.Human.AutoSpell);
        }

        [TestCase("cow")]
        [TestCase("chicken")]
        public void FarmAnimalsRespawnAtFullHealthAndAwardDamageXp(string monster)
        {
            const string field = "haverley_fields";
            var db = Db();
            db.XpRates[SkillIds.Attack] = 1f;   // four XP per damage, with no per-hit rounding
            var sim = new Simulation(db, new WorldState { Seed = 45 });
            var human = WorldFactory.CreateHuman(sim, "Farmer", new Appearance());
            human.Online = true;
            sim.Player.SelectMeleeTraining(SkillIds.Attack);
            var animal = sim.Monster(human.World, field, monster, 0);
            int fullHp = db.Monsters[monster].Hitpoints;
            Assert.AreEqual(fullHp, animal.Hp);

            animal.Hp = 0;
            animal.RespawnTick = sim.Tick + db.Monsters[monster].RespawnTicks;
            sim.AdvanceTicks(animal.RespawnTick - sim.Tick - 1);
            Assert.IsFalse(sim.Player.StartFight(field, monster, 0));
            sim = new Simulation(db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Farm")));
            human = sim.Human;
            sim.StepTick();

            Assert.IsTrue(sim.Player.StartFight(field, monster, 0), sim.Player.Message);
            animal = sim.Monster(human.World, field, monster, 0);
            Assert.AreEqual(fullHp, animal.Hp);
            Assert.AreEqual(0, animal.RespawnTick);
            long startingXp = human.Skills.GetXp(SkillIds.Attack);
            for (int i = 0; i < 500 && sim.Player.Busy; i++) sim.StepTick();
            Assert.Greater(animal.RespawnTick, sim.Tick, "The respawned animal should be dead again.");
            Assert.AreEqual(4 * fullHp, human.Skills.GetXp(SkillIds.Attack) - startingXp);
        }

        [TestCase(SkillIds.Attack)]
        [TestCase(SkillIds.Strength)]
        [TestCase(SkillIds.Defense)]
        public void MeleeHitsTrainTheChosenSkill(string skill)
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 45, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Fighter", new Appearance());
            h.Online = true;
            sim.Player.SelectMeleeTraining(skill);
            Assert.IsTrue(sim.Player.StartFight("haverley_fields", "chicken", 0));
            sim.AdvanceTicks(80);
            Assert.Greater(h.Skills.GetXp(skill), 0);
            // the other attacking skills get nothing (Defence learns from the chicken's attacks whatever you train)
            foreach (var other in new[] { SkillIds.Attack, SkillIds.Strength }.Where(s => s != skill))
                Assert.AreEqual(0, h.Skills.GetXp(other));
        }

        [Test]
        public void RangedNeedsABowAndCompatibleAmmoAndSpendsAnArrow()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 46, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Archer", new Appearance());
            h.Online = true;
            h.Inv.Remove("bronze_arrows", h.Inv.Count("bronze_arrows"));   // set the starter arrows aside
            sim.Player.SelectCombatStyle(CombatStyle.Ranged);
            Assert.IsFalse(sim.Player.StartFight("haverley_fields", "cow", 0));
            h.Inv.Add(db, "shortbow", 1);
            Assert.IsTrue(sim.Player.Equip("shortbow"));
            Assert.IsFalse(sim.Player.StartFight("haverley_fields", "cow", 0));
            h.Inv.Add(db, "bronze_arrows", 4);
            Assert.IsTrue(sim.Player.Equip("bronze_arrows"));
            Assert.IsTrue(sim.Player.StartFight("haverley_fields", "cow", 0));
            for (int t = 0; t < 10 && h.Gear.AmmoQty == 4; t++) sim.AdvanceTicks(1);   // the first shot (no quiver, so it isn't recovered)
            Assert.AreEqual(3, h.Gear.AmmoQty, "one arrow fired");
            sim.Player.SelectMeleeTraining(SkillIds.Defense);
            sim.AdvanceTicks(5);
            Assert.IsFalse(sim.Player.Busy);
            Assert.AreEqual(3, h.Gear.AmmoQty, "no more arrows fired once the fight stops");
            sim.Player.SelectCombatStyle(CombatStyle.None);
            Assert.AreEqual(CombatStyle.Ranged, GameRules.StyleOf(db, h));
        }

        [Test]
        public void GatheringFollowsRules()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 9, 1, 0);
            var a = sim.State.Adventurers[0];
            a.Location = "gloomhollow_mine";
            Assert.IsFalse(sim.Actions.CanGather(a, db.Nodes["iron_rock"], out var why));
            StringAssert.Contains("level 15", why);
            a.Inv.Slots.RemoveAll(s => s.Id == "bronze_pickaxe");
            a.Location = "redstone_quarry";
            Assert.IsFalse(sim.Actions.CanGather(a, db.Nodes["copper_rock"], out _), "no pickaxe, no ore");
        }

        [Test]
        public void QuestCanBeCompletedByHumanInterface()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 11, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            Assert.IsTrue(sim.Player.QuestInteract("smiths_apprentice", "smithy"));
            h.Inv.Add(db, "copper_ore", 5); h.Inv.Add(db, "tin_ore", 5);
            Assert.IsTrue(sim.Player.QuestInteract("smiths_apprentice", "smithy"));
            Assert.IsTrue(sim.Player.QuestInteract("smiths_apprentice", "smithy"));
            Assert.IsTrue(h.Inv.Has("bronze_dagger") || GameRules.Unequip(sim, h, EquipSlot.Weapon));
            Assert.IsTrue(sim.Player.QuestInteract("smiths_apprentice", "smithy"));
            Assert.IsTrue(h.QuestDone("smiths_apprentice"));
            Assert.IsTrue(h.Inv.Has("iron_pickaxe") || h.Bank.Has("iron_pickaxe"));
        }

        [Test]
        public void SaveRoundTripPreservesTheWorld()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 13, 40, 0.25);
            WorldFactory.CreateHuman(sim, "Saver", new Appearance { HairStyle = 3 });
            var bytes = SaveSystem.Serialize(sim.State, "test", "Test");
            var back = SaveSystem.Deserialize(bytes);
            Assert.AreEqual(sim.State.Adventurers.Count, back.Adventurers.Count);
            Assert.AreEqual(sim.State.Tick, back.Tick);
            var a0 = sim.State.Adventurers[5]; var b0 = back.Adventurers[5];
            Assert.AreEqual(a0.Name, b0.Name);
            Assert.AreEqual(a0.Skills.TotalXp(), b0.Skills.TotalXp());
            Assert.AreEqual(a0.Coins, b0.Coins);
            Assert.AreEqual(3, back.Adventurers.First(x => x.IsHuman).Look.HairStyle);
            bytes[bytes.Length / 2] ^= 0x5A;
            Assert.Catch(() => SaveSystem.Deserialize(bytes), "corruption is detected");
        }

        [Test]
        public void TwoSimulatedHoursRunCleanlyAndProduceActivity()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 21, 120, 0);
            sim.AdvanceTicks(Simulation.TicksPerHour * 2);
            var ai = sim.State.Adventurers.Where(a => !a.IsHuman).ToList();
            Assert.Greater(ai.Sum(a => a.Skills.TotalXp()), 0, "adventurers gained experience");
            Assert.Greater(sim.State.EconomyToday.ItemsGathered, 0, "resources were gathered");
            Assert.IsTrue(ai.All(a => a.Inv.UsedSlots <= Inventory.CarrySlots), "inventories never exceed 28 slots");
            Assert.IsTrue(ai.All(a => a.Coins >= 0), "nobody has negative coins");
        }

        [Test]
        public void DefenceLearnsFromBeingAttackedInAnyStyle()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 414, 1, 0);
            var caster = WorldFactory.CreateHuman(sim, "Caster", new Appearance());
            caster.Online = true;
            sim.Player.Unequip(EquipSlot.Weapon);
            caster.Inv.Add(db, "air_rune", 50);
            caster.Inv.Add(db, "mind_rune", 50);
            Assert.IsTrue(sim.Player.SelectSpell("wind_bolt"));
            sim.Monster(caster.World, "haverley_fields", "cow", 0).Hp = 1000;   // a long fight, so the cow gets its swings in
            Assert.IsTrue(sim.Player.StartFight("haverley_fields", "cow", 0));
            var fight = caster.Action;
            double before = caster.Skills.GetXp(SkillIds.Defense);
            sim.Actions.InAttackReach = (a, style) => true;
            for (int i = 0; i < 60 && fight.LastMonsterAttackTick == 0; i++) sim.AdvanceTicks(1);
            Assert.Greater(fight.LastMonsterAttackTick, 0, "the cow attacked");
            Assert.Greater(caster.Skills.GetXp(SkillIds.Defense), before, "a mage's Defence still learns from being attacked");
            Assert.Greater(GameRules.BlockXp(db, db.Monsters["cow"], true), GameRules.BlockXp(db, db.Monsters["cow"], false), "a block teaches more than a hit taken");
        }
    }
}
