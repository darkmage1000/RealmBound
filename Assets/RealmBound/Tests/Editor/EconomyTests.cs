using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Coins flow between players: shops don't print money for junk, and gear that supplies runes makes Magic affordable.</summary>
    public class EconomyTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h) World()
        {
            var sim = WorldFactory.Create(Db(), 41, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            return (sim, h);
        }

        [Test]
        public void ShopsPayNothingForCheapOrGluttedGoods()
        {
            var (sim, h) = World();
            var store = sim.Shops.GeneralStore();
            h.Location = store.Location;
            h.Inv.Add(sim.Db, "arrow_shaft", 500);
            long coins = h.Coins;
            Assert.AreEqual(0, sim.Shops.BuyPrice(store, "arrow_shaft"), "a 1-coin item is worth nothing to a shopkeeper");
            Assert.AreEqual(0, sim.Player.Sell(store.Id, "arrow_shaft", 500));
            Assert.AreEqual(coins, h.Coins, "no coins are created");
            Assert.AreEqual(500, h.Inv.Count("arrow_shaft"));

            // a valuable item sells, but the price falls to nothing as the shop fills up
            h.Inv.Add(sim.Db, "iron_ore", 20);
            int first = sim.Shops.BuyPrice(store, "iron_ore");
            Assert.Greater(first, 0);
            sim.Player.Sell(store.Id, "iron_ore", 20);
            Assert.Less(sim.Shops.BuyPrice(store, "iron_ore"), first);
        }

        [Test]
        public void ElementalStaffMakesOneRuneSpellsFree()
        {
            var (sim, h) = World();
            var gust = sim.Db.Spells["gust"];
            Assert.AreEqual(1, gust.Runes.Count);
            Assert.IsFalse(GameRules.HasRunesFor(sim.Db, h, gust, 1), "no runes, no staff");
            h.Inv.Add(sim.Db, "staff_of_air", 1);
            Assert.IsTrue(GameRules.Equip(sim, h, "staff_of_air"));
            Assert.IsTrue(GameRules.HasRunesFor(sim.Db, h, gust, 1000), "the staff supplies every air rune");
            Assert.AreEqual(0, GameRules.RuneCostPerCast(sim.Db, h, gust, _ => 5));
            Assert.AreEqual(gust.Id, GameRules.BestSpell(sim.Db, h, true).Id);
        }

        [Test]
        public void TomesAndStaffsCombine()
        {
            var (sim, h) = World();
            h.Skills.Xp["magic"] = XpTable.XpForLevel(20);
            h.Inv.Add(sim.Db, "staff_of_air", 1); h.Inv.Add(sim.Db, "tome_of_tides", 1);
            GameRules.Equip(sim, h, "staff_of_air"); GameRules.Equip(sim, h, "tome_of_tides");
            var provided = GameRules.ProvidedRunes(sim.Db, h);
            Assert.IsTrue(provided.Contains("air_rune") && provided.Contains("water_rune"));
            var waterBolt = sim.Db.Spells["water_bolt"];   // water + air + mind: only the mind rune is paid for
            Assert.AreEqual(1 * 7, GameRules.RuneCostPerCast(sim.Db, h, waterBolt, _ => 7));
        }

        [Test]
        public void PickaxesAndStarterDaggerKeepAMagesStyle()
        {
            var (sim, h) = World();
            h.PreferredStyle = CombatStyle.Magic;
            h.Inv.Add(sim.Db, "bronze_pickaxe", 1);
            GameRules.Equip(sim, h, "bronze_pickaxe");
            Assert.AreEqual(CombatStyle.Magic, h.PreferredStyle, "gathering tools don't change how you fight");
            var counts = sim.State.Adventurers.Where(a => !a.IsHuman).GroupBy(a => a.PreferredStyle).ToDictionary(g => g.Key, g => g.Count());
            var big = WorldFactory.Create(sim.Db, 9, 300, 0).State.Adventurers.GroupBy(a => a.PreferredStyle).ToDictionary(g => g.Key, g => g.Count());
            Assert.Greater(big.TryGetValue(CombatStyle.Ranged, out var r) ? r : 0, 15, "new worlds have archers");
            Assert.Greater(big.TryGetValue(CombatStyle.Magic, out var m) ? m : 0, 15, "new worlds have mages");
        }

        [Test]
        public void QuiversRecoverArrowsAndDontStack()
        {
            var (sim, h) = World();
            Assert.AreEqual(0f, GameRules.AmmoRecoverChance(sim.Db, h));
            h.Skills.Xp["ranged"] = XpTable.XpForLevel(50);
            h.Inv.Add(sim.Db, "lynx_quiver", 1);
            Assert.IsTrue(GameRules.Equip(sim, h, "lynx_quiver"));
            Assert.AreEqual(0.75f, GameRules.AmmoRecoverChance(sim.Db, h), 0.001f);
        }

        static int ArrowsUsed(bool quiver)
        {
            var (sim, h) = World();
            foreach (var s in new[] { "ranged", "constitution", "defense" }) h.Skills.Xp[s] = XpTable.XpForLevel(50);
            h.Hitpoints = h.MaxHp;
            foreach (var id in new[] { "maple_shortbow", "bronze_arrows" }) h.Inv.Add(sim.Db, id, id == "bronze_arrows" ? 400 : 1);
            GameRules.Equip(sim, h, "maple_shortbow"); GameRules.Equip(sim, h, "bronze_arrows");
            if (quiver) { h.Inv.Add(sim.Db, "lynx_quiver", 1); GameRules.Equip(sim, h, "lynx_quiver"); }
            var loc = sim.Db.Locations["haverley_fields"];
            h.Location = loc.Id;
            var mp = loc.Monsters.First(m => m.Monster == "cow");
            for (int k = 0; k < 40; k++)
            {
                if (!sim.Player.StartFight(loc.Id, mp.Monster, k % mp.Count)) { for (int i = 0; i < 30; i++) sim.StepTick(); continue; }
                for (int i = 0; i < 300 && sim.Player.Busy; i++) sim.StepTick();
            }
            return 400 - h.Gear.AmmoQty;
        }

        [Test]
        public void ALynxQuiverSavesMostArrows()
        {
            int without = ArrowsUsed(false), with = ArrowsUsed(true);
            Assert.Greater(without, 40, "the archer actually fought");
            Assert.Less(with, without * 0.5f, $"used {with} arrows with the quiver vs {without} without");
        }

        [Test]
        public void WaystonesChargeAFeeThatLeavesTheRealm()
        {
            var (sim, h) = World();
            h.Location = "chapel_of_dawn";
            int fee = GameRules.WaystoneFee(sim.Db, "chapel_of_dawn", "cragmoor_outpost");
            Assert.Greater(fee, 100, "a long journey is not cheap");
            h.Inv.Remove("coins", h.Inv.Count("coins")); h.Bank.Remove("coins", h.Bank.Count("coins"));
            Assert.IsFalse(sim.Player.Teleport("cragmoor_outpost"), "no coins, no journey");
            Assert.AreEqual("chapel_of_dawn", h.Location);
            h.Inv.Add(sim.Db, "coins", fee + 10);
            long destroyedBefore = sim.State.EconomyToday.CoinsDestroyed;
            Assert.IsTrue(sim.Player.Teleport("cragmoor_outpost"), sim.Player.Message);
            Assert.AreEqual("cragmoor_outpost", h.Location);
            Assert.AreEqual(10, h.Coins);
            Assert.AreEqual(destroyedBefore + fee, sim.State.EconomyToday.CoinsDestroyed);
            Assert.IsFalse(sim.Player.Teleport("haverley_fields"), "only between waystones");
        }

        [Test]
        public void AiUsesWaystonesAndThievesGetFined()
        {
            var sim = WorldFactory.Create(Db(), 77, 300, 0);
            sim.AdvanceTicks(Simulation.TicksPerDay * 3);
            var days = sim.State.EconomyHistory.Concat(new[] { sim.State.EconomyToday }).ToList();
            long Sink(string k) => days.Where(d => d.CoinSinks != null).Sum(d => d.CoinSinks.TryGetValue(k, out var v) ? v : 0);
            Assert.Greater(Sink("waystone fees"), 0, "AI adventurers pay for waystones on long trips");
            Assert.Greater(Sink("pickpocket fines"), 0, "thieves get caught sometimes");
        }

        [Test]
        public void EveryRuneProviderPowersAOneRuneSpell()
        {
            var db = Db();
            var oneRune = db.SpellList.Where(s => s.Runes.Count == 1).Select(s => s.Runes[0].Item).ToHashSet();
            foreach (var d in db.Items.Values.Where(d => !string.IsNullOrEmpty(d.ProvidesRune)))
                Assert.IsTrue(oneRune.Contains(d.ProvidesRune), $"{d.Name} supplies {d.ProvidesRune} but no one-rune spell uses it");
        }
    }
}
