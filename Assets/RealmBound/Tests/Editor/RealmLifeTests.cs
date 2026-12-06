using System;
using System.Linq;
using NUnit.Framework;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Shortages worth chasing, big purchases worth saving for, adventurers who live for PvP, and ore wherever people live.</summary>
    public class RealmLifeTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // A shortage is buyers waiting with bids that no listing reaches; it ends when someone sells into it.
        [Test]
        public void AShortageIsBuyersNobodyFills()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 201, 3, 0);
            var buyer = sim.State.Adventurers[0]; var seller = sim.State.Adventurers[1];
            foreach (var a in new[] { buyer, seller }) { a.Location = db.ExchangeLocation; a.Ironman = false; a.Inv.Slots.Clear(); a.Bank.Slots.Clear(); }
            buyer.Inv.Add(db, "coins", 10000);
            seller.Bank.Add(db, "iron_ore", 10);   // only what they list: a seller who's online (the realm clock follows real time) has nothing spare to sell into the bids
            Assert.AreEqual(0, sim.Exchange.Shortage("iron_ore").qty, "no orders, no shortage");
            sim.Exchange.Place(seller, "iron_ore", false, 10, 90, out _);   // asking far more than anyone pays
            sim.Exchange.Place(buyer, "iron_ore", true, 40, 30, out _);
            sim.AdvanceTicks(300);
            var (price, qty) = sim.Exchange.Shortage("iron_ore");
            Assert.AreEqual(30, price);
            Assert.AreEqual(40, qty, "the buyers are waiting");
            Assert.IsTrue(sim.Exchange.TopShortages(10).Any(s => s.item == "iron_ore"));
            // someone who spotted it sells into it
            seller.Location = db.ExchangeLocation;   // (the AI went about its business meanwhile)
            seller.Bank.Add(db, "iron_ore", 40);
            Assert.IsNotNull(sim.Exchange.Place(seller, "iron_ore", false, 40, 30, out var m), m);
            sim.AdvanceTicks(300);
            Assert.AreEqual(0, sim.Exchange.Shortage("iron_ore").qty, "filled");
            Assert.AreEqual(40, buyer.Bank.Count("iron_ore") + buyer.Inv.Count("iron_ore"));
        }

        // Something big to save for: real shop stock or real loot, priced within reach, never for ironmen.
        [Test]
        public void DreamsAreRealAndWithinReach()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 202, 40, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman && !x.Ironman);
            a.Inv.Slots.Clear(); a.Bank.Slots.Clear();
            a.Inv.Add(db, "coins", 20000);
            var dream = sim.Brain.Dream(a, out long price);
            Assert.IsNotNull(dream, "a well-off adventurer has something to save for");
            var d = db.Item(dream);
            Assert.GreaterOrEqual(price, 3000, "a big purchase");
            Assert.LessOrEqual(price, a.Coins * 4 + 3000, "but not a fantasy");
            Assert.IsTrue(d.Category == "cosmetic" ? db.ShopsSelling.ContainsKey(dream) : d.Tradeable, "something that can really be bought");
            // once owned, they dream of something else
            a.Bank.Add(db, dream, 1);
            Assert.AreNotEqual(dream, sim.Brain.Dream(a, out _));
            a.Ironman = true;
            Assert.IsNull(sim.Brain.Dream(a, out _), "ironmen buy nothing");
        }

        // About one adventurer in fourteen lives for PvP: combat first, gathering last. Old realms get their share on load.
        [Test]
        public void PvpersAreAShareAndLiveForCombat()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 203, 400, 0);
            var ai = sim.State.Adventurers.Where(x => !x.IsHuman && !x.Ironman).ToList();
            var pvp = ai.Where(Pvpers.Is).ToList();
            Assert.That(pvp.Count / (double)ai.Count, Is.InRange(0.04, 0.11));
            foreach (var p in pvp)
            {
                Assert.GreaterOrEqual(p.Likes["combat"], 0.85f, p.Name);
                Assert.Greater(p.P.Competitiveness, 0.5f, p.Name);
                foreach (var s in Artisans.GatherSkills.Where(db.Skills.ContainsKey))
                    Assert.LessOrEqual(p.Likes.TryGetValue(s, out var v) ? v : 0, 0.15f, $"{p.Name} doesn't care for {s}");
            }
            // a realm from before PvPers existed
            foreach (var p in pvp) p.Archetype = Archetype.CombatSpecialist;
            Assert.AreEqual(0, ai.Count(Pvpers.Is));
            int made = Pvpers.EnsureShare(sim);
            Assert.AreEqual((int)Math.Round(ai.Count * Pvpers.Share), made);
            Assert.AreEqual(0, Pvpers.EnsureShare(sim), "only once");
        }

        // Ore wherever people live: big quarries by the cities, diggings by the towns, small seams out by the camps.
        [Test]
        public void OreSitesAreTieredByWhereTheyAre()
        {
            var db = Db();
            float Dist(LocationDef x, LocationDef y) => (float)Math.Sqrt((x.X - y.X) * (x.X - y.X) + (x.Z - y.Z) * (x.Z - y.Z));
            int Rocks(LocationDef l) => l.Nodes.Where(n => db.Nodes.TryGetValue(n.Node, out var nd) && nd.Skill == "mining").Sum(n => Math.Max(1, n.Count));
            var mines = db.LocationList.Where(l => l.Kind == LocationKind.Mine && Rocks(l) > 0).ToList();
            var big = mines.Where(l => Rocks(l) >= 25).ToList();
            var medium = mines.Where(l => Rocks(l) >= 10 && Rocks(l) < 25).ToList();
            var small = mines.Where(l => Rocks(l) <= 4).ToList();
            Assert.GreaterOrEqual(big.Count, 3, "big quarries");
            Assert.GreaterOrEqual(medium.Count, 5, "town diggings");
            Assert.GreaterOrEqual(small.Count, 8, "small seams");
            foreach (var m in medium.Where(x => x.Id.EndsWith("_diggings") || x.Id.EndsWith("_pits")))
                Assert.IsTrue(db.LocationList.Any(t => t.Kind == LocationKind.Town && Dist(t, m) < 90), m.Id + " is near a town");
            foreach (var s in small.Where(x => x.Id.EndsWith("_seam")))
                Assert.IsTrue(db.LocationList.Any(c => c.Monsters.Count > 0 && c.Kind != LocationKind.Mine && Dist(c, s) < 70), s.Id + " is out by the bad guys");
            foreach (var r in db.LocationList.Where(l => l.Kind == LocationKind.Town).Select(l => l.Region).Distinct())
                Assert.IsTrue(mines.Any(m => m.Region == r), "ore in " + r);
        }
    }
}
