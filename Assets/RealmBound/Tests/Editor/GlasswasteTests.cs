using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Characters;
using RealmBound.Game.World;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Zarathel and the Glasswaste, the lairs out in the wilds, and the quests that go with them.</summary>
    public class GlasswasteTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        [Test]
        public void ZarathelIsAWholeCity()
        {
            var db = Db();
            Assert.IsEmpty(db.Warnings);
            var town = db.LocationList.Where(l => l.Town == "zarathel_plaza").ToList();
            Assert.IsTrue(town.Any(l => l.Exchange), "a Tradehall");
            Assert.IsTrue(town.Any(l => l.Bank), "a bank");
            Assert.GreaterOrEqual(town.Count(l => l.Shop != null), 3, "shops");
            var plazas = db.LocationList.Where(l => l.Exchange).Select(l => l.Town).Distinct().ToList();
            Assert.AreEqual(5, plazas.Count, "five cities with a Tradehall: " + string.Join(", ", plazas));
        }

        [Test]
        public void TheOnlyWayToTheGlasswasteIsTheFerry()
        {
            var db = Db();
            var across = db.LocationList.Where(l => l.Region == "zarath").SelectMany(l => l.Links.Where(o => db.Locations[o].Region != "zarath").Select(o => (l.Id, o))).ToList();
            Assert.AreEqual(1, across.Count, string.Join(", ", across));
            Assert.AreEqual(("sandhaven", "stormbreak_cove"), across[0]);
            Assert.IsTrue(db.Locations["stormbreak_cove"].Ferry == "sandhaven" || db.Locations["sandhaven"].Ferry == "stormbreak_cove", "the link is a ferry");
            var L = new WorldLayout(db);
            foreach (var l in db.LocationList.Where(x => x.Region == "zarath" && x.Inside == null)) Assert.IsFalse(L.IsWater(l.X, l.Z), l.Id + " is in the sea");
        }

        // The point of the new places: there is always somewhere else to fight, at every level.
        [Test]
        public void EveryLevelHasSeveralPlacesToFight()
        {
            var db = Db();
            foreach (var (lo, hi) in new[] { (7, 15), (16, 24), (25, 34), (35, 44), (45, 54), (55, 64), (65, 74), (75, 84), (85, 94), (95, 110) })
            {
                var spots = db.LocationList.SelectMany(l => l.Monsters.Select(m => (l.Id, m.Count, Level: ContentDb.CombatLevelOf(db.Monsters[m.Monster])))).Where(s => s.Level >= lo && s.Level <= hi).ToList();
                Assert.GreaterOrEqual(spots.Select(s => s.Id).Distinct().Count(), 4, $"places to fight at level {lo} to {hi}");
                Assert.GreaterOrEqual(spots.Sum(s => s.Count), 14, $"monsters of level {lo} to {hi}");
            }
        }

        [Test]
        public void QuestsComeShortAndLong()
        {
            var db = Db();
            var story = db.QuestList.Where(q => !q.Repeatable).ToList();
            Assert.GreaterOrEqual(db.QuestList.Count, 150);
            Assert.GreaterOrEqual(story.Count(q => q.Steps.Count <= 3), 15, "short errands");
            Assert.GreaterOrEqual(story.Count(q => q.Steps.Count >= 7), 8, "long quests");
            foreach (var s in story.Where(q => q.Series != null).GroupBy(q => q.Series))
                CollectionAssert.AreEqual(Enumerable.Range(1, s.Count()), s.Select(q => q.SeriesPart).OrderBy(x => x), s.Key + " has every part");
            foreach (var q in db.QuestList) foreach (var s in q.Steps.Where(s => s.Kind == QuestStepKind.Deliver && !db.Items[s.Item].Stackable))
                Assert.LessOrEqual(s.Qty, 25, $"{q.Id}: {s.Item} has to fit in one pack");
        }

        [Test]
        public void TheFirstSunsHallOpensWithTheLantern()
        {
            var sim = WorldFactory.Create(Db(), 5, 20, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            var hall = sim.Db.Locations["hall_of_the_first_sun"];
            Assert.AreEqual("a_lantern_for_the_dead", hall.RequiresQuest);
            Assert.IsFalse(a.QuestDone(hall.RequiresQuest));
            Assert.IsTrue(sim.Db.Quests["noon_without_end"].Steps.Any(s => s.Monster == "the_first_sun"));
            Assert.Contains("a_lantern_for_the_dead", sim.Db.Quests["noon_without_end"].RequiredQuests, "nobody is sent to a door they can't open");
        }

        /// <summary>Every creature can be built, has something to see, and stands on the ground rather than in it.</summary>
        [Test]
        public void EveryCreatureHasABody()
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;   // shader chatter from building meshes outside play mode
            var root = new GameObject("creatures") { hideFlags = HideFlags.DontSave };
            try
            {
                foreach (var m in Db().Monsters.Values)
                {
                    var rig = CreatureRig.BuildMonster(root.transform, m);
                    var rs = rig.GetComponentsInChildren<Renderer>();
                    Assert.IsNotEmpty(rs, m.Id);
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    Assert.Greater(b.size.y, 0.1f, m.Id + " is flat");
                    Assert.Greater(b.min.y, -0.6f * Mathf.Max(1f, m.Scale), m.Id + " is sunk in the ground");
                }
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
