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
    }
}
