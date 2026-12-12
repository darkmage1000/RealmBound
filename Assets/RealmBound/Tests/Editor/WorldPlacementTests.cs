using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The built world: nothing grows inside anything else, fountains are solid, and everything can be walked to.</summary>
    public class WorldPlacementTests
    {
        // building the world outside play mode logs harmless complaints about Destroy
        static void Quiet() => UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;

        [Test]
        public void NothingStandsInsideAnythingElse()
        {
            Quiet();
            var hits = WorldAudit.Run(out var root, out var L);
            Object.DestroyImmediate(root);
            string List(System.Collections.Generic.IEnumerable<WorldAudit.Hit> h) => string.Join("\n", h.Take(12));

            var rocks = hits.Where(h => h.Kind == "node" && h.Into.StartsWith("solid")).ToList();
            Assert.IsEmpty(rocks, "resources inside a building, station or another resource:\n" + List(rocks));
            var people = hits.Where(h => h.Kind == "npc" && h.Into.StartsWith("solid")).ToList();
            Assert.IsEmpty(people, "people standing inside something solid:\n" + List(people));
            // pictures don't quite match footprints on slopes, and some benches and drooping branches are fine to brush against:
            // 3,321 overlaps before placement checked footprints, under 300 since
            Assert.Less(hits.Count, 400, List(hits.Where(h => h.Kind != "idle" && h.Kind != "walker")));
            Assert.Less(hits.Count(h => h.Kind == "node"), 10, List(hits.Where(h => h.Kind == "node")));

            // nobody idles in, works in or walks through a fountain
            foreach (var id in L.Fountains)
            {
                var c = L.Center(id);
                bool In(Vector3 p) => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(c.x, c.z)) < RealmBound.Game.World.WorldLayout.FountainR;
                for (int a = 1; a < 300; a++) Assert.IsFalse(In(L.IdleSpot(id, a)), "idling in the fountain at " + id);
                foreach (var npc in L.Db.Locations[id].Npcs) Assert.IsFalse(In(L.NpcPos(npc.Id)), npc.Id + " stands in the fountain");
                var links = L.Db.Locations[id].Links;
                foreach (var from in links) foreach (var to in links.Where(t => t != from))
                    for (int k = 0; k <= 200; k++)
                        Assert.IsFalse(In(L.AlongRoute(new System.Collections.Generic.List<string> { from, id, to }, k / 200f, k % 5)), $"walking {from} to {to} goes through the fountain at {id}");
            }
        }

        [Test]
        public void FountainsAreSolidAndResourcesCanBeReached()
        {
            Quiet();
            var report = WorldAudit.Walkable(out int throughFountain, out int unreachable);
            Assert.AreEqual(0, throughFountain, report);
            Assert.AreEqual(0, unreachable, report);
        }
    }
}
