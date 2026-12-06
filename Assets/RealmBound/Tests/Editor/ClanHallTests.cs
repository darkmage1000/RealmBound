using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Clan halls: raised in stages from what members give, each stage giving members something real.</summary>
    public class ClanHallTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        [Test]
        public void HallStagesAreWellFormed()
        {
            var db = Db();
            Assert.IsTrue(db.Locations.ContainsKey(GameRules.ClanHallLocation));
            Assert.GreaterOrEqual(db.ClanHallTiers.Count, 3);
            for (int i = 0; i < db.ClanHallTiers.Count; i++)
            {
                var t = db.ClanHallTiers[i];
                Assert.AreEqual(i + 1, t.Tier, "stages run 1, 2, 3...");
                Assert.Greater(t.Coins, 0);
                Assert.IsNotEmpty(t.Materials);
                foreach (var m in t.Materials) Assert.IsTrue(db.Items.ContainsKey(m.Item), $"{t.Name}: {m.Item}");
                Assert.IsTrue(t.Rest || t.Stations.Count > 0 || t.XpBonus > 0, t.Name + " gives members something");
            }
        }

        static (Simulation sim, Adventurer h, Clan c) WithClan(int seed)
        {
            var sim = WorldFactory.Create(Db(), seed, 30, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            h.Inv.Add(sim.Db, "coins", 400000);
            Assert.IsTrue(sim.Player.FoundClan("Testers Hall"), sim.Player.Message);
            return (sim, h, sim.Player.Clan);
        }

        static void GiveMaterials(Simulation sim, Adventurer h, ClanHallTierDef t)
        {
            foreach (var m in t.Materials) h.Bank.Add(sim.Db, m.Item, m.Qty);
        }

        [Test]
        public void MembersRaiseTheHallStageByStage()
        {
            var (sim, h, c) = WithClan(91);
            var t1 = GameRules.HallTier(sim.Db, 1);
            long coins = h.Inv.Count("coins");
            long destroyed = sim.State.EconomyToday.CoinsDestroyed;
            Assert.IsTrue(sim.Player.DonateToClanHall(t1.Coins), sim.Player.Message);
            Assert.AreEqual(coins - t1.Coins, h.Inv.Count("coins"), "the coins came out of the pack");
            Assert.AreEqual(t1.Coins, c.Coffers);
            Assert.IsFalse(sim.Player.DonateToClanHall(500), "the coffers already hold enough: it waits on materials");
            Assert.AreEqual(0, c.HallTier, "not built without its materials");
            Assert.IsFalse(sim.Player.GiveClanHallMaterials(), "nothing to give yet");
            GiveMaterials(sim, h, t1);
            h.Bank.Add(sim.Db, t1.Materials[0].Item, 10);   // a little extra stays with you
            Assert.IsTrue(sim.Player.GiveClanHallMaterials(), sim.Player.Message);
            Assert.AreEqual(1, c.HallTier, "the hall stands");
            Assert.AreEqual(1, h.ClanHall);
            Assert.AreEqual(0, c.Coffers, "the builders were paid");
            Assert.AreEqual(10, h.Bank.Count(t1.Materials[0].Item), "only what the builders needed was taken");
            Assert.GreaterOrEqual(sim.State.EconomyToday.CoinsDestroyed - destroyed, t1.Coins, "the coins left the realm");

            // stage one: rest by the fire, but only at the Banner Halls
            h.Hitpoints = 1;
            h.Location = "brackenford_square";
            Assert.IsFalse(sim.Player.RestInClanHall());
            h.Location = GameRules.ClanHallLocation;
            Assert.IsTrue(sim.Player.RestInClanHall(), sim.Player.Message);
            Assert.AreEqual(h.MaxHp, h.Hitpoints);
            Assert.IsFalse(GameRules.HasStation(sim.Db, h, GameRules.ClanHallLocation, "furnace"), "no workshop yet");

            // stage two: the workshop's stations, for members only
            var t2 = GameRules.HallTier(sim.Db, 2);
            GiveMaterials(sim, h, t2);
            Assert.IsTrue(sim.Player.GiveClanHallMaterials());
            Assert.AreEqual(1, c.HallTier, "still waiting on coins");
            Assert.IsTrue(sim.Player.DonateToClanHall(t2.Coins));
            Assert.AreEqual(2, c.HallTier);
            foreach (var st in t2.Stations) Assert.IsTrue(GameRules.HasStation(sim.Db, h, GameRules.ClanHallLocation, st), st);
            var outsider = sim.State.Adventurers.First(a => !a.IsHuman && a.ClanId == 0);
            Assert.IsFalse(GameRules.HasStation(sim.Db, outsider, GameRules.ClanHallLocation, "furnace"), "not for outsiders");

            // stage three: a little more XP in everything
            var t3 = GameRules.HallTier(sim.Db, 3);
            GiveMaterials(sim, h, t3);
            sim.Player.GiveClanHallMaterials();
            sim.Player.DonateToClanHall(t3.Coins);
            Assert.AreEqual(3, c.HallTier);
            long before = h.Skills.GetXp("cooking");
            sim.AddXp(h, "cooking", 1000);
            Assert.AreEqual(1000 * (1 + t3.XpBonus), h.Skills.GetXp("cooking") - before, 1.0);
            Assert.IsFalse(sim.Player.DonateToClanHall(1000), "the hall is finished");
        }

        [Test]
        public void TheHallBelongsToMembers()
        {
            var (sim, h, c) = WithClan(92);
            var t1 = GameRules.HallTier(sim.Db, 1);
            GiveMaterials(sim, h, t1);
            sim.Player.GiveClanHallMaterials();
            sim.Player.DonateToClanHall(t1.Coins);
            Assert.AreEqual(1, h.ClanHall);
            var ai = sim.State.Adventurers.First(a => !a.IsHuman && a.ClanId == 0);
            Assert.IsTrue(sim.Groups.JoinClan(ai, c, out var msg), msg);
            Assert.AreEqual(1, ai.ClanHall, "a new member shares the hall");
            sim.Groups.LeaveClan(ai, "test");
            Assert.AreEqual(0, ai.ClanHall, "and loses it on leaving");
            // a saved realm knows its halls when it loads
            var back = new Simulation(sim.Db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Halls")));
            Assert.AreEqual(1, back.Groups.ClanById(c.Id).HallTier);
            Assert.AreEqual(1, back.State.Adventurers.First(a => a.IsHuman).ClanHall);
        }

        // AI members chip in from their own coins and materials: nothing is made up.
        [Test]
        public void AiMembersFundTheirHall()
        {
            var sim = WorldFactory.Create(Db(), 93, 200, 0);
            var ai = sim.State.Adventurers.Where(a => !a.IsHuman && !a.Ironman).Take(12).ToList();
            var founder = ai[0];
            founder.Inv.Add(sim.Db, "coins", 30000);
            Assert.IsTrue(sim.Groups.FoundClan(founder, "The Builders", out var c, out var msg), msg);
            foreach (var a in ai.Skip(1)) sim.Groups.JoinClan(a, c, out _);
            foreach (var a in ai) { a.Inv.Add(sim.Db, "coins", 60000); a.Online = true; a.World = 1; a.SessionEndTick = sim.Tick + Simulation.TicksPerDay; a.P.Generosity = 0.9f; }
            founder.Bank.Add(sim.Db, "oak_plank", 30);
            founder.P.Cooperation = 1f; founder.P.Generosity = 1f;   // a leader this keen chips in every hour
            sim.Groups.Hourly();   // the hourly round of giving (run directly: in three hours of play the founder might sell the planks first)
            Assert.Greater(c.Coffers + (c.HallTier > 0 ? GameRules.HallTier(sim.Db, 1).Coins : 0), 0, "coins went into the coffers");
            Assert.IsTrue(c.HallTier > 0 || c.Stock.TryGetValue("oak_plank", out var planks) && planks > 0, "and the founder's planks");
            Assert.IsTrue(sim.State.Adventurers.All(a => a.Coins >= 0));
        }
    }
}
