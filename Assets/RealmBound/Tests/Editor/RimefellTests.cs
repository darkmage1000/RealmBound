using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The Rimefell: Rimehold (the third city), its towns, camps and raid vault in the snowy north-east.</summary>
    public class RimefellTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // Rimehold is a real city: a Tradehall, more than one bank, shops, a waystone and a smithy, reachable on foot from both Kettlewick and Hammerdeep.
        [Test]
        public void RimeholdIsTheThirdCity()
        {
            var db = Db();
            var city = db.LocationList.Where(l => l.Town == "rimehold_plaza").ToList();
            Assert.IsTrue(db.Locations["rimehold_plaza"].City);
            Assert.IsTrue(city.Any(l => l.Exchange), "Rimehold has a Tradehall");
            Assert.GreaterOrEqual(city.Count(l => l.Bank), 2, "and more than one bank");
            Assert.GreaterOrEqual(city.Count(l => l.Shop != null), 3, "and shops");
            Assert.IsTrue(city.Any(l => l.Stations.Contains("furnace")) && city.Any(l => l.Stations.Contains("anvil")) && city.Any(l => l.Stations.Contains("waystone")));
            Assert.Less(db.Distance(db.SpawnLocation, "rimehold_plaza"), float.MaxValue / 8, "you can walk there from Brackenford");
            Assert.GreaterOrEqual(db.ExchangeLocations.Count, 3, "a Tradehall in every city, one book");
            Assert.AreEqual("rimehold_tradehall", db.NearestExchange("pinehollow"));
            Assert.AreEqual("tradehall", db.ExchangeLocation, "the starting town's nearest is still Highcrown's");
            // two ways in: up the pass from the Sunfall Coast, or the cairn road from the Northreach
            Assert.IsTrue(db.Locations["rimegate"].Links.Contains("kettlewick"));
            Assert.IsTrue(db.Locations["greycairn"].Links.Contains("hammerdeep"));
        }

        // Every camp whose residents attack first is a dead end, and each is harder than the one before.
        [Test]
        public void RimefellCampsAreDeadEndsAndGetHarder()
        {
            var db = Db();
            var camps = new[] { "coldhearth_camp", "icebrand_steading", "snowmaw_caves", "wyrmrest_glacier" };
            int last = 0;
            foreach (var id in camps)
            {
                var l = db.Locations[id];
                Assert.AreEqual(1, l.Links.Count, id + " is a dead end");
                Assert.AreEqual("rimefell", l.Region);
                Assert.Greater(l.DangerLevel, last, id + " is harder than the camp before it");
                Assert.Greater(l.Monsters.Sum(m => m.Count), 4, id + " has enough to fight");
                Assert.IsTrue(l.Monsters.All(m => db.Monsters[m.Monster].Hostile), id + "'s residents attack first");
                last = l.DangerLevel;
            }
            var vault = db.Locations["sleetcrown_vault"];
            Assert.AreEqual(3, vault.MinParty, "the Sleetcrown is a raid for three or more");
            Assert.AreEqual(1, vault.Links.Count);
        }

        // The north gives the realm a second home for the top gathering spots, which until now stood in one place each.
        [Test]
        public void TheNorthSharesTheTopGatheringSpots()
        {
            var db = Db();
            foreach (var node in new[] { "starmetal_rock", "deep_gem_rock", "elder_tree", "spiritbark_tree", "lynx_den", "deepwater_spot", "brineback_spot", "starlit_wisp", "frostcap_patch" })
            {
                var at = db.LocationList.Where(l => l.Nodes.Any(n => n.Node == node)).ToList();
                Assert.GreaterOrEqual(at.Count, 2, node + " stands in more than one place");
                Assert.IsTrue(at.Any(l => l.Region == "rimefell"), node + " is found in the Rimefell");
            }
        }

        // The Long Night story runs in order, and its finale needs the side quest about the snowmaws too.
        [Test]
        public void TheLongNightIsASeries()
        {
            var db = Db();
            var parts = db.QuestList.Where(q => q.Series == "The Long Night").OrderBy(q => q.SeriesPart).ToList();
            Assert.AreEqual(6, parts.Count);
            Assert.AreEqual("the_rimegate", parts[0].Id);
            Assert.AreEqual("the_long_nights_end", parts[5].Id);
            Assert.IsTrue(parts[5].RequiredQuests.Contains("snowmaw_winter"));
            Assert.IsTrue(parts.Skip(1).All(q => q.RequiredQuests.Count > 0), "every part after the first has a prerequisite");
            Assert.AreEqual(4, db.QuestList.Count(q => q.Region == "rimefell" && q.Repeatable), "four Huntmaster contracts");
        }
    }
}
