using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The Sunfall Coast (Corvane, the second city), a second Tradehall, and wild beasts that get used to you.</summary>
    public class SunfallTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // Corvane is a real city: a Tradehall, more than one bank, bow and rune shops, a waystone, and a smithy.
        [Test]
        public void CorvaneIsTheSecondCity()
        {
            var db = Db();
            var city = db.LocationList.Where(l => l.Town == "corvane_plaza").ToList();
            Assert.IsTrue(db.Locations["corvane_plaza"].City);
            Assert.IsTrue(city.Any(l => l.Exchange), "Corvane has a Tradehall");
            Assert.GreaterOrEqual(city.Count(l => l.Bank), 2, "and more than one bank");
            Assert.IsTrue(city.Any(l => l.Shop != null && db.Shops[l.Shop].Stock.Any(s => s.Item.EndsWith("_arrows"))), "a bow shop");
            Assert.IsTrue(city.Any(l => l.Shop != null && db.Shops[l.Shop].Stock.Any(s => s.Item.EndsWith("_rune"))), "a rune shop");
            Assert.IsTrue(city.Any(l => l.Stations.Contains("furnace")) && city.Any(l => l.Stations.Contains("anvil")) && city.Any(l => l.Stations.Contains("waystone")));
            Assert.Less(db.Distance(db.SpawnLocation, "corvane_plaza"), float.MaxValue / 8, "you can walk there from Brackenford");
        }

        // Two Tradehalls share one order book; the first (nearest the starting town) is still Highcrown's.
        [Test]
        public void BothTradehallsShareOneBook()
        {
            var db = Db();
            Assert.GreaterOrEqual(db.ExchangeLocations.Count, 2);
            Assert.AreEqual("tradehall", db.ExchangeLocation);
            Assert.AreEqual("corvane_tradehall", db.NearestExchange("corvane_plaza"));
            Assert.AreEqual("tradehall", db.NearestExchange("highcrown_plaza"));
            var sim = WorldFactory.Create(db, 71, 6, 0);
            var ais = sim.State.Adventurers.Where(x => !x.IsHuman && !x.Ironman).ToList();
            var seller = ais[0]; var buyer = ais[1];
            seller.Location = "corvane_tradehall"; buyer.Location = "tradehall";
            seller.Inv.Add(db, "iron_ore", 5);
            Assert.IsNotNull(sim.Exchange.Place(seller, "iron_ore", false, 5, 7, out var m1), m1);
            buyer.Inv.Add(db, "coins", 100);
            var buy = sim.Exchange.Place(buyer, "iron_ore", true, 5, 7, out var m2);
            Assert.IsNotNull(buy, m2);
            Assert.AreEqual(5, buy.Filled, "ore listed in Corvane is bought in Highcrown");
        }

        // Wild beasts (aggressive) stop setting on you after ten minutes in one place; camp guards and goblins (hostile) never do.
        [Test]
        public void WildBeastsGetUsedToYouButGuardsDoNot()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 73, 4, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            var jackal = db.Monsters["saltcliff_jackal"];
            var wrecker = db.Monsters["wrecker"];
            Assert.IsTrue(jackal.Aggressive && !jackal.Hostile && wrecker.Hostile);
            a.Location = "saltspray_road";
            Assert.IsTrue(GameRules.WillAggroNow(sim, a, jackal), "a jackal goes for a fresh adventurer who just arrived");
            a.TolerSinceTick = sim.Tick - GameRules.ToleranceTicks;
            Assert.IsFalse(GameRules.WillAggroNow(sim, a, jackal), "after ten minutes there, the pack loses interest");
            a.Location = "wreckers_cove";
            Assert.IsTrue(GameRules.WillAggroNow(sim, a, wrecker), "moving on starts the clock again, and wreckers never tire of you");
            a.TolerSinceTick = sim.Tick - GameRules.ToleranceTicks * 10;
            Assert.IsTrue(GameRules.WillAggroNow(sim, a, wrecker), "however long you stay");
            foreach (var s in SkillIds.Combat) a.Skills.AddXp(s, XpTable.XpForLevel(70));
            a.Location = "saltspray_road";
            Assert.IsFalse(GameRules.WillAggroNow(sim, a, jackal), "jackals leave strong adventurers alone");
        }

        // Every camp on the coast whose residents attack first is a dead end, so nobody walks through one on the way somewhere else.
        [Test]
        public void SunfallCampsAreDeadEndsAndGetHarder()
        {
            var db = Db();
            var camps = new[] { "wreckers_cove", "mirefolk_stilts", "sellsword_camp", "highfang_den" };
            int last = 0;
            foreach (var id in camps)
            {
                var l = db.Locations[id];
                Assert.AreEqual(1, l.Links.Count, id + " is a dead end");
                Assert.Greater(l.DangerLevel, last, id + " is harder than the camp before it");
                Assert.Greater(l.Monsters.Sum(m => m.Count), 4, id + " has enough to fight");
                last = l.DangerLevel;
            }
            Assert.GreaterOrEqual(db.LocationList.Where(l => l.Nodes.Any(n => n.Node == "gem_rock")).Sum(l => l.Nodes.Where(n => n.Node == "gem_rock").Sum(n => n.Count)), 12, "more gem rocks to go round");
        }
    }
}
