using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The open sea: currents through the course, flotsam to salvage, AI sailors who can strike rocks.</summary>
    public class SailingSeaTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static string LocOf(Simulation sim, string node) => sim.Db.Activities.First(x => x.Kind == ActivityKind.Gather && x.Target == node).Location;

        [Test]
        public void EveryVoyageHasSomethingAdrift()
        {
            var db = Db();
            var voyages = db.Nodes.Values.Where(Sailing.IsVoyage).ToList();
            Assert.GreaterOrEqual(voyages.Count, 3);
            foreach (var n in voyages)
            {
                Assert.IsNotEmpty(n.Finds, n.Id);
                foreach (var f in n.Finds) Assert.IsTrue(db.Items.ContainsKey(f.Item), $"{n.Id}: {f.Item}");
            }
        }

        // A current: fixed for a voyage, a few metres a second, crossing the course somewhere near the middle.
        [Test]
        public void CurrentsAreFixedForAVoyage()
        {
            var db = Db();
            foreach (var seed in new[] { 1, 77, 12345, int.MaxValue - 3 })
            {
                var v = new VoyageRun { Node = "coastal_voyage", Seed = seed };
                Sailing.Current(db, v, out float to, out float sp, out float off);
                Sailing.Current(db, v, out float to2, out float sp2, out float off2);
                Assert.AreEqual((to, sp, off), (to2, sp2, off2));
                Assert.That(to, Is.InRange(0f, 360f));
                Assert.That(sp, Is.InRange(1f, 4f));
                Assert.That(off, Is.InRange(-0.4f, 0.4f));
                var deep = new VoyageRun { Node = "deep_sea_voyage", Seed = seed };
                Sailing.Current(db, deep, out _, out float spDeep, out _);
                Assert.Greater(spDeep, sp, "the deep sea runs faster");
            }
        }

        // Flotsam: what the voyage's table holds, one find at a time.
        [Test]
        public void SalvagingFlotsam()
        {
            var sim = WorldFactory.Create(Db(), 71, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            const string node = "coastal_voyage";
            h.Inv.Add(sim.Db, "rowboat", 1);
            Assert.IsFalse(sim.Player.Salvage(), "not at sea");
            Assert.IsTrue(sim.Player.StartVoyage(LocOf(sim, node), node), sim.Player.Message);
            var table = sim.Db.Nodes[node].Finds.Select(f => f.Item).ToHashSet();
            int before = h.Inv.Slots.Where(s => s != null).Sum(s => s.Qty);
            long xp = h.Skills.GetXp(Sailing.Skill);
            Assert.IsTrue(sim.Player.Salvage(), sim.Player.Message);
            Assert.Greater(h.Inv.Slots.Where(s => s != null).Sum(s => s.Qty), before, "something came aboard");
            Assert.IsTrue(h.Inv.Slots.Any(s => s != null && table.Contains(s.Id)), "from the voyage's own table");
            Assert.Greater(h.Skills.GetXp(Sailing.Skill), xp);
            Assert.IsFalse(sim.Player.Salvage(), "one find at a time");
            sim.AdvanceTicks(Sailing.FindCooldownTicks);
            Assert.IsTrue(sim.Player.Salvage(), sim.Player.Message);
            Assert.AreEqual(2, h.Voyage.Finds);
        }

        // AI sailors steer the same course as the player: wind, tacking, current and rocks. Laps go round every buoy,
        // novices strike rocks far more often than old hands, nobody dies of it, and now and then they salvage something.
        [Test]
        public void AiSailorsSteerTheRealCourse()
        {
            var sim = WorldFactory.Create(Db(), 72, 1, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            var n = sim.Db.Nodes["coastal_voyage"];
            int Hits(int level, float knowledge, out int laps, out long minTicks, out int found)
            {
                a.Skills.Xp[Sailing.Skill] = XpTable.XpForLevel(level); a.Knowledge = knowledge;
                int hits = 0; laps = 0; minTicks = long.MaxValue; found = 0;
                for (int i = 0; i < 150; i++)
                {
                    var v = new VoyageRun { Node = n.Id, Seed = 1000 + i, Buoys = Sailing.BuoysFor(sim.Db, n), StartTick = sim.Tick };
                    long t = Sailing.SailLap(sim.Db, a, n, v, sim.Rng, sim.Tick, out int h, out bool done);
                    hits += h; if (done) { laps++; minTicks = System.Math.Min(minTicks, t); }
                }
                for (int i = 0; i < 150; i++)
                {
                    a.Hitpoints = a.MaxHp; a.Inv.Slots.Clear();
                    long xp = a.Skills.GetXp(Sailing.Skill);
                    Sailing.AiLap(sim, a, n);
                    Assert.GreaterOrEqual(a.Hitpoints, 1, "rocks hurt, never kill");
                    Assert.Greater(a.Skills.GetXp(Sailing.Skill), xp - 1);
                    if (a.Inv.Slots.Any(s => s != null)) found++;
                }
                return hits;
            }
            int novice = Hits(n.Level, 0.1f, out int nLaps, out long nMin, out int nFound);
            int expert = Hits(90, 1f, out int eLaps, out long eMin, out _);
            Assert.GreaterOrEqual(nLaps, 140, "novices get round too"); Assert.GreaterOrEqual(eLaps, 145);
            Assert.GreaterOrEqual(System.Math.Min(nMin, eMin), Sailing.BuoysFor(sim.Db, n) * Sailing.MinTicksPerBuoy, "no lap faster than the buoys allow");
            Assert.Greater(novice, expert * 2, $"novices strike more rocks ({novice} vs {expert})");
            Assert.Greater(novice, 10, "novices do strike rocks");
            Assert.That(nFound, Is.InRange(5, 45), "the odd find");
        }
    }
}
