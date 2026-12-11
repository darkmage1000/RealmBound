using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The Carnel Vale: Goldhallow (the fourth city) and its towns, north of Highcrown, built to share out the realm's busiest gathering spots.</summary>
    public class CarnelValeTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // Goldhallow is a real city: a Tradehall on the shared book, two banks, shops, a forge and a waystone, on foot from Highcrown and the Northreach.
        [Test]
        public void GoldhallowIsACity()
        {
            var db = Db();
            var city = db.LocationList.Where(l => l.Town == "goldhallow_plaza").ToList();
            Assert.IsTrue(db.Locations["goldhallow_plaza"].City);
            Assert.IsTrue(city.Any(l => l.Exchange), "Goldhallow has a Tradehall");
            Assert.GreaterOrEqual(city.Count(l => l.Bank), 2, "and more than one bank");
            Assert.GreaterOrEqual(city.Count(l => l.Shop != null), 3, "and shops");
            Assert.IsTrue(city.Any(l => l.Stations.Contains("furnace")) && city.Any(l => l.Stations.Contains("anvil")) && city.Any(l => l.Stations.Contains("waystone")));
            Assert.Less(db.Distance(db.SpawnLocation, "goldhallow_plaza"), float.MaxValue / 8, "you can walk there from Brackenford");
            Assert.AreEqual("tradehall", db.ExchangeLocation, "the starting town's nearest Tradehall is still Highcrown's");
            Assert.IsTrue(db.Locations["brindlegate"].Links.Contains("highcrown_plaza"), "the Vale road leaves Highcrown through Brindlegate");
            Assert.IsTrue(db.Locations["shalebrook"].Links.Contains("crag_heights"), "and the high road joins the Northreach at Crag Heights");
            foreach (var town in new[] { "brindlegate", "wrenfold", "shalebrook" })
                Assert.IsTrue(db.Locations[town].Bank, town + " has a bank");
        }

        // The spots AI queued for most (gem rocks, gold rocks, gem stalls, coal) gain a good share of new places to work.
        [Test]
        public void TheValeAddsTheBusiestSpots()
        {
            var db = Db();
            int Count(string node, bool vale) => db.LocationList.Where(l => (l.Region == "carnel") == vale).Sum(l => l.Nodes.Where(n => n.Node == node).Sum(n => n.Count));
            foreach (var (node, atLeast) in new[] { ("gem_rock", 10), ("gold_rock", 10), ("gem_stall", 6), ("coal_rock", 8) })
            {
                Assert.GreaterOrEqual(Count(node, true), atLeast, node + " in the Vale");
                if (node != "coal_rock") Assert.Greater(Count(node, true) * 5, Count(node, false), node + ": the Vale adds a real share of what the realm had");
            }
            // every common work site in the Vale is a short walk from a bank
            foreach (var l in db.LocationList.Where(l => l.Region == "carnel" && !l.Remote && l.Nodes.Count > 0))
            {
                float best = db.LocationList.Where(b => b.Bank).Min(b => db.Distance(l.Id, b.Id));
                Assert.LessOrEqual(best, ContentDb.BankReach, l.Id + " is near a bank");
            }
        }

        // The claim jumpers' camp is a dead end with a boss, a story and a contract, like every other camp.
        [Test]
        public void TheClaimJumpersCampIsACamp()
        {
            var db = Db();
            var camp = db.Locations["claimjumpers_camp"];
            Assert.AreEqual(1, camp.Links.Count, "a dead end");
            Assert.IsTrue(camp.Monsters.All(m => db.Monsters[m.Monster].Hostile));
            Assert.IsTrue(camp.Monsters.Any(m => m.Monster == "claim_boss"));
            var parts = db.QuestList.Where(q => q.Series == "The Gilded Vale").OrderBy(q => q.SeriesPart).ToList();
            Assert.AreEqual(3, parts.Count);
            Assert.AreEqual("the_road_to_goldhallow", parts[0].Id);
            Assert.IsTrue(parts.Skip(1).All(q => q.RequiredQuests.Count > 0), "every part after the first has a prerequisite");
            Assert.IsTrue(db.QuestList.Any(q => q.Region == "carnel" && q.Repeatable && q.Steps.Any(s => s.Monster == "claim_jumper")), "a claim-jumper contract");
        }
    }
}
