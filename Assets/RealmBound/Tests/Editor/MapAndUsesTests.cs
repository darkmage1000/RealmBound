using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.UI;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Shops you can tell apart on the map, and leftovers that are good for something.</summary>
    public class MapAndUsesTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // A shop's symbol comes from what it sells; a mixed bag is a general store.
        [Test]
        public void ShopsGetTheirOwnSymbols()
        {
            var db = Db();
            string K(string shop) => MapIcons.ShopKind(db, db.Shops[shop]);
            Assert.AreEqual("shop", K("general_store"));
            Assert.AreEqual("bowyer", K("archery_shop"));
            Assert.AreEqual("magicshop", K("magic_shop"));
            Assert.AreEqual("tackle", K("tackle_shop"));
            Assert.AreEqual("tailor", K("tailor_shop"));
            Assert.AreEqual("armoury", K("highcrown_armoury"));
            Assert.AreEqual("seeds", K("seed_shop"));
            Assert.AreEqual("inn", K("inn_shop"));
            Assert.AreEqual("apothecary", K("rimehold_apothecary"), "a shop can name its own symbol");
            var shopKinds = MapIcons.Kinds.Where(MapIcons.IsShop).ToList();
            Assert.GreaterOrEqual(shopKinds.Count, 9);
            foreach (var k in shopKinds)
            {
                Assert.AreNotEqual(k, MapIcons.Label(k), "every symbol has a name for the legend");
                Assert.IsNotNull(MapIcons.Get(k));
            }
            // every place on the map gets a symbol the legend knows
            foreach (var l in db.LocationList) Assert.Contains(MapIcons.KindFor(db, l), MapIcons.Kinds, l.Id);
        }

        [Test]
        public void MapFindsEssenceMinesAndRunebindingAltars()
        {
            var db = Db();
            var root = new GameObject("map search");
            try
            {
                var map = root.AddComponent<WorldMapView>();
                foreach (var loc in db.LocationList) map.Add(new WorldMapView.Mark { Loc = loc });
                var explored = new System.Collections.Generic.HashSet<string>();
                var mines = map.Search(db, explored, Vector2.zero, "Rune essense");
                CollectionAssert.AreEquivalent(new[] { "dawnmere_quarry", "whispering_stones", "azure_spire", "runestone_deep" }, mines.Select(h => h.mark.Loc.Id));
                Assert.IsTrue(mines.All(h => h.kind == "essence"));
                Assert.AreEqual("mining", MapIcons.KindFor(db, db.Locations["redstone_quarry"]));

                explored.UnionWith(db.Locations.Keys);
                var mineShortcut = map.Search(db, explored, Vector2.zero, "Essence mines");
                CollectionAssert.AreEquivalent(mines.Select(h => h.mark.Loc.Id), mineShortcut.Select(h => h.mark.Loc.Id));
                var expected = db.RecipesUsing["rune_essence"].Where(r => r.Skill == "runebinding")
                    .SelectMany(r => db.StationLocations[r.Station]).Select(l => l.Id).Distinct();
                var altars = map.Search(db, explored, Vector2.zero, " Rune Alters ");
                CollectionAssert.AreEquivalent(expected, altars.Select(h => h.mark.Loc.Id));
                Assert.IsTrue(altars.All(h => h.kind == "rune"));
                Assert.AreEqual("Void altar", altars.Single(h => h.mark.Loc.Id == "vault_of_echoes").detail);
                foreach (var query in new[] { "FIRE altar", "fire rune", "fire runes" })
                {
                    var fire = map.Search(db, explored, Vector2.zero, query).Where(h => h.kind == "rune").ToList();
                    CollectionAssert.AreEquivalent(new[] { "azure_spire", "gloomhollow_mine" }, fire.Select(h => h.mark.Loc.Id));
                    Assert.IsTrue(fire.All(h => h.detail == "Fire altar"));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        // Type a name (any case) to add that adventurer as a friend; names that don't exist add nobody.
        [Test]
        public void AddAFriendByTypingTheirName()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 42, 30, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            int count = sim.State.Adventurers.Count;
            Assert.IsTrue(sim.Player.FindByName(a.Name.Substring(0, 3).ToLowerInvariant()).Contains(a), "partial names suggest them");
            Assert.IsTrue(sim.Player.AddFriendByName("  " + a.Name.ToUpperInvariant() + " "), sim.Player.Message);
            Assert.IsTrue(h.Rel(a.Id).Friend);
            Assert.IsFalse(sim.Player.AddFriendByName(a.Name), "already a friend");
            Assert.IsFalse(sim.Player.AddFriendByName("Nobody Ever Called This"));
            Assert.IsFalse(sim.Player.AddFriendByName(h.Name), "not yourself");
            Assert.AreEqual(count, sim.State.Adventurers.Count, "nobody was made up");
        }

        // Leftovers with a second use: burnt food rots into compost for potted herbs, flax spins into thread, limestone fluxes iron.
        [Test]
        public void LeftoversAreGoodForSomething()
        {
            var db = Db();
            foreach (var id in new[] { "burnt_food", "flax", "wolf_fang", "limestone", "salamander_hide", "glimmer_shard", "brightleaf" })
                Assert.IsTrue(db.RecipesUsing.TryGetValue(id, out var rs) && rs.Count >= (id == "burnt_food" ? 1 : 2), id + " has more than one use");

            var sim = WorldFactory.Create(db, 41, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            h.Skills.Xp["farming"] = XpTable.XpForLevel(12);
            h.Inv.Slots.Clear();
            h.Inv.Add(db, "burnt_food", 6);
            h.Inv.Add(db, "brightleaf_seed", 2);
            Assert.IsTrue(sim.Player.StartCraft("compost_burnt_food", 0, h.Location), sim.Player.Message);
            for (int i = 0; i < 40; i++) sim.StepTick();
            Assert.AreEqual(0, h.Inv.Count("burnt_food"));
            Assert.AreEqual(2, h.Inv.Count("compost"));
            Assert.IsTrue(sim.Player.StartCraft("pot_brightleaf", 0, h.Location), sim.Player.Message);
            for (int i = 0; i < 60; i++) sim.StepTick();
            Assert.AreEqual(4, h.Inv.Count("brightleaf"), "two herbs a pot, grown anywhere");
            Assert.AreEqual(0, h.Inv.Count("compost"));
        }
    }
}
