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

        // AI sailors on the same voyages: some laps strike a rock (never fatal), some are clean, and now and then they salvage something.
        [Test]
        public void AiSailorsStrikeRocksAndSalvage()
        {
            var sim = WorldFactory.Create(Db(), 72, 1, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            var n = sim.Db.Nodes["coastal_voyage"];
            a.Inv.Slots.Clear();
            a.Skills.Xp[Sailing.Skill] = XpTable.XpForLevel(5);   // a new sailor (old hands rarely touch a rock)
            a.Knowledge = 0.3f;
            int hurt = 0, clean = 0, found = 0;
            for (int lap = 0; lap < 400; lap++)
            {
                a.Hitpoints = a.MaxHp;
                long xp = a.Skills.GetXp(Sailing.Skill);
                int items = a.Inv.Slots.Where(s => s != null).Sum(s => s.Qty);
                Sailing.AiLap(sim, a, n, 10);
                if (a.Hitpoints < a.MaxHp) hurt++;
                if (a.Skills.GetXp(Sailing.Skill) > xp) clean++;
                if (a.Inv.Slots.Where(s => s != null).Sum(s => s.Qty) > items) found++;
                Assert.GreaterOrEqual(a.Hitpoints, 1);
                if (a.Inv.FreeSlots < 3) a.Inv.Slots.Clear();
            }
            Assert.Greater(hurt, 20, "rocks");
            Assert.Greater(clean, 100, "clean laps");
            Assert.That(found, Is.InRange(15, 90), "the odd find");
        }
    }
}
