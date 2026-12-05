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
    /// <summary>Artisans: adventurers who train production skills on bought materials and earn their coins some other way.</summary>
    public class ArtisanTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // About one adventurer in eleven is an artisan, who loves a production skill and has little time for gathering.
        [Test]
        public void ANewRealmHasArtisans()
        {
            var sim = WorldFactory.Create(Db(), 81, 600, 0);
            var ai = sim.State.Adventurers.Where(a => !a.IsHuman && !a.Ironman).ToList();
            var art = ai.Where(Artisans.Is).ToList();
            Assert.That(art.Count, Is.InRange(ai.Count * 5 / 100, ai.Count * 15 / 100), $"{art.Count} artisans of {ai.Count}");
            foreach (var a in art)
            {
                float best = Artisans.Skills.Max(s => a.Likes.TryGetValue(s, out var v) ? v : 0);
                float gather = Artisans.GatherSkills.Max(s => a.Likes.TryGetValue(s, out var v) ? v : 0);
                Assert.GreaterOrEqual(best, 0.8f, a.Name + " loves a production skill");
                Assert.LessOrEqual(gather, 0.1f, a.Name + " would rather not gather");
            }
        }

        // A realm saved before artisans existed gets its share when it loads, once; loading it again changes nobody.
        [Test]
        public void AnOldRealmTakesUpCraftsOnLoad()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 82, 400, 0);
            foreach (var a in sim.State.Adventurers.Where(Artisans.Is)) a.Archetype = Archetype.Casual;
            sim.State.ArtisansChecked = false;
            var loaded = new Simulation(db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Old")));
            var ai = loaded.State.Adventurers.Where(a => !a.IsHuman && !a.Ironman).ToList();
            int n = ai.Count(Artisans.Is);
            Assert.AreEqual((int)System.Math.Round(ai.Count * Artisans.Share), n, "about one in eleven took up a craft");
            Assert.IsTrue(loaded.State.ArtisansChecked);
            Assert.IsTrue(ai.Where(Artisans.Is).All(a => a.Ambition.Kind != AmbitionKind.MasterSkill || Artisans.Skills.Contains(a.Ambition.Skill)), "their ambition is a production skill");

            foreach (var a in loaded.State.Adventurers.Where(Artisans.Is).Take(5)) a.Archetype = Archetype.Casual;   // their own choice since
            var again = new Simulation(db, SaveSystem.Deserialize(SaveSystem.Serialize(loaded.State, "test", "Old")));
            Assert.AreEqual(n - 5, again.State.Adventurers.Count(Artisans.Is), "a realm that was checked is left alone");
        }

        // Artisans earn the coins for their materials; they don't make them up.
        [Test]
        public void ArtisansSpendRealCoins()
        {
            var sim = WorldFactory.Create(Db(), 83, 400, 0);
            sim.AdvanceTicks(Simulation.TicksPerDay / 2);
            Assert.Greater(sim.Ledger.SpentByArchetype.TryGetValue("Artisan", out var spent) ? spent : 0, 0, "artisans buy things");
            Assert.IsTrue(sim.State.Adventurers.All(a => a.Coins >= 0));
        }
    }
}
