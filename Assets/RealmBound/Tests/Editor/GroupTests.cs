using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Parties, clans, raids, lawless-zone PvP and the Proving Pit: same rules for the human and the AI, nothing made up.</summary>
    public class GroupTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static void Strong(Simulation sim, Adventurer a, int level, string loc)
        {
            foreach (var s in SkillIds.Combat) a.Skills.Xp[s] = XpTable.XpForLevel(level);
            a.Hitpoints = a.MaxHp;
            a.Online = true; a.World = 1; a.Location = loc; a.BreakUntilTick = 0;
            a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
            a.Inv.Slots.Clear();
            var db = sim.Db;
            var weapon = db.Items.Values.Where(d => d.Slot == EquipSlot.Weapon && d.WeaponStyle == CombatStyle.Melee && GameRules.MeetsReqs(a, d.EquipReqs) && d.Tradeable)
                .OrderByDescending(d => d.AttackBonus + d.StrengthBonus).First();
            a.Inv.Add(db, weapon.Id, 1);
            GameRules.Equip(sim, a, weapon.Id);
            a.PreferredStyle = CombatStyle.Melee; a.SelectedStyle = CombatStyle.Melee;
        }

        [Test]
        public void AFriendlyAdventurerJoinsYourPartyAndItBreaksUpWhenYouLeave()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 3, 4, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true; h.World = 1; h.Location = db.SpawnLocation;
            var ai = sim.State.Adventurers.First(a => !a.IsHuman);
            ai.Online = true; ai.World = 1; ai.Location = db.SpawnLocation; ai.Delve = null; ai.Action = new ActionState();
            ai.P.Cooperation = 1; ai.P.Sociability = 1; ai.Rel(h.Id).Friend = true; ai.Rel(h.Id).Affinity = 0.8f;
            Assert.IsTrue(sim.Player.InviteToParty(ai.Id), sim.Player.Message);
            Assert.AreEqual(2, sim.Player.Party.Members.Count);
            Assert.AreEqual(h.PartyId, ai.PartyId);
            sim.Player.LeaveParty();
            Assert.AreEqual(0, ai.PartyId, "a party of one breaks up");
            Assert.AreEqual(0, sim.State.Parties.Count);
        }

        [Test]
        public void FoundingAClanCostsTheCharterAndClanXpIsWhatMembersEarn()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 5, 4, 0);
            var ais = sim.State.Adventurers.Where(a => !a.IsHuman).ToList();
            var f = ais[0];
            f.Inv.Slots.RemoveAll(s => s.Id == "coins"); f.Bank.Slots.RemoveAll(s => s.Id == "coins");
            f.Inv.Add(db, "coins", 25000);
            Assert.IsTrue(sim.Groups.FoundClan(f, "Test Lantern", out var clan, out var msg), msg);
            Assert.AreEqual(15000, f.Coins);
            Assert.IsFalse(sim.Groups.FoundClan(ais[1], "test lantern", out _, out _), "names are unique");
            Assert.IsTrue(sim.Groups.JoinClan(ais[1], clan, out msg), msg);
            double before = clan.Xp;
            sim.AddXp(ais[1], "mining", 500);
            Assert.AreEqual(before + 500, clan.Xp, 0.001);
            sim.Groups.LeaveClan(f, "test");
            Assert.AreEqual(ClanRank.Leader, sim.Groups.RankOf(ais[1]), "someone takes over when the leader leaves");
        }

        [Test]
        public void TheRaidBossNeedsAPartyAndEveryHelperGetsLoot()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 11, 3, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            Strong(sim, h, 80, "drowned_bastion");
            Assert.IsFalse(sim.Player.StartFight("drowned_bastion", "bastion_tyrant", 0), "alone, the tyrant can't be fought");
            StringAssert.Contains("party", sim.Player.Message);

            var crew = sim.State.Adventurers.Where(a => !a.IsHuman).Take(3).ToList();
            var party = sim.Groups.CreateParty(crew[0], "raid:drowned_bastion");
            foreach (var a in crew)
            {
                Strong(sim, a, 85, "drowned_bastion");
                a.Inv.Add(db, "cooked_swordfish", 20);   // a raid group brings food
                if (a != crew[0]) sim.Groups.Join(a, party);
                a.Current = new Goal { Kind = GoalKind.Raid, Item = "drowned_bastion", Monster = "bastion_tyrant", Target = 1 };
                a.Action = new ActionState { Kind = ActionKind.Fight, Location = "drowned_bastion", Target = "bastion_tyrant", NodeIndex = -1 };
                sim.Schedule(a, sim.Tick + 1);
            }
            for (int i = 0; i < 40 && crew.Any(a => !a.KillCounts.ContainsKey("bastion_tyrant")); i++) sim.AdvanceTicks(500);
            Assert.IsTrue(crew.All(a => a.KillCounts.TryGetValue("bastion_tyrant", out var k) && k >= 1), "everyone in the raid got kill credit and a drop roll: "
                + string.Join(", ", crew.Select(a => a.Name + " " + (a.KillCounts.TryGetValue("bastion_tyrant", out var k) ? k : 0) + " " + a.PlanText)));
            Assert.IsTrue(crew.All(a => a.RaidKills >= 1));
        }

        [Test]
        public void YouCanOnlyAttackPeopleInLawlessPlacesAndWithinRange()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 13, 3, 0);
            var ais = sim.State.Adventurers.Where(a => !a.IsHuman).ToList();
            Strong(sim, ais[0], 40, db.SpawnLocation);
            Strong(sim, ais[1], 36, db.SpawnLocation);
            Assert.IsFalse(Pvp.CanAttack(sim, ais[0], ais[1], out _), "no fighting in town");
            ais[0].Location = ais[1].Location = "reaving_grounds";
            Assert.IsTrue(Pvp.CanAttack(sim, ais[0], ais[1], out var why), why);
            Strong(sim, ais[2], 70, "reaving_grounds");
            Assert.IsFalse(Pvp.CanAttack(sim, ais[0], ais[2], out _), "too far apart in level");
            var p = sim.Groups.CreateParty(ais[0]); sim.Groups.Join(ais[1], p);
            Assert.IsFalse(Pvp.CanAttack(sim, ais[0], ais[1], out _), "not your own party");
        }

        [Test]
        public void ThePackGoesToTheWinnerAndNothingIsMadeUp()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 17, 2, 0);
            var ais = sim.State.Adventurers.Where(a => !a.IsHuman).ToList();
            Strong(sim, ais[0], 50, "reaving_grounds");
            Strong(sim, ais[1], 45, "reaving_grounds");
            ais[1].Inv.Add(db, "coins", 750);
            ais[1].Inv.Add(db, "gold_ore", 5);
            long coinsBefore = ais[0].Inv.Count("coins") + ais[1].Inv.Count("coins");
            Pvp.Kill(sim, ais[0], ais[1]);
            Assert.AreEqual(coinsBefore, ais[0].Inv.Count("coins"), "coins move, they aren't created");
            Assert.AreEqual(5, ais[0].Inv.Count("gold_ore"));
            Assert.AreEqual(0, ais[1].Inv.Slots.Count);
            Assert.IsTrue(ais[1].Gear.Worn.ContainsKey(EquipSlot.Weapon), "worn gear is kept");
            Assert.AreEqual(db.SpawnLocation, ais[1].Location);
            Assert.AreEqual(1, ais[0].PvpKills);
        }

        [Test]
        public void AnAttackStartsADuelOnBothSides()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 19, 2, 0);
            var ais = sim.State.Adventurers.Where(a => !a.IsHuman).ToList();
            Strong(sim, ais[0], 50, "reaving_grounds");
            Strong(sim, ais[1], 48, "reaving_grounds");
            ais[1].P.RiskTolerance = 1; ais[1].P.Competitiveness = 1;
            Assert.IsTrue(Pvp.Attack(sim, ais[0], ais[1], out var why), why);
            Assert.AreEqual(ActionKind.Duel, ais[0].Action.Kind);
            Assert.AreEqual(ais[0].Id, Pvp.Opponent(ais[1].Action), "they fight back");
            Assert.Greater(ais[0].SkullUntilTick, sim.Tick);
            for (int i = 0; i < 20 && ais.All(a => a.PvpDeaths == 0) && ais[1].Location == "reaving_grounds"; i++) sim.AdvanceTicks(200);
            Assert.IsTrue(ais.Any(a => a.PvpDeaths > 0) || ais[1].Location != "reaving_grounds" || ais[1].Action.Kind == ActionKind.Travel, "the duel ended in a kill or an escape");
        }

        [Test]
        public void TheProvingPitPaysPointsPerWaveAndThePointsBuyRewards()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 23, 2, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            Strong(sim, h, 30, "proving_pit");
            Assert.IsTrue(sim.Player.EnterDelve("proving_pit", "proving_pit_gate"), sim.Player.Message);
            var run = h.Delve;
            var mg = db.Minigames["proving_pit"];
            Assert.AreEqual(mg.Waves, run.Rooms);
            long mining = h.Skills.GetXp("delving");
            for (int wave = 0; wave < run.Rooms; wave++)
            {
                foreach (var f in run.Foes.Where(f => f.Room == wave)) f.M.Hp = 0;
                Delving.OnFoeKilled(sim, h, run, out bool done, out var msg);
                Assert.AreEqual(wave == run.Rooms - 1, done, msg);
            }
            int expected = Enumerable.Range(1, mg.Waves).Sum(w => w * mg.PointsPerWave) + mg.FinishBonus;
            Assert.AreEqual(expected, sim.Player.MinigamePoints("proving_pit"));
            Assert.AreEqual(mining, h.Skills.GetXp("delving"), "the Pit pays points, not Delving XP");
            Assert.IsTrue(sim.Player.BuyMinigameReward("proving_pit", 0), sim.Player.Message);
            Assert.AreEqual(1, h.Inv.Count(mg.Rewards[0].Item));
            Assert.AreEqual(expected - mg.Rewards[0].Cost, sim.Player.MinigamePoints("proving_pit"));
            Assert.IsFalse(sim.Player.BuyMinigameReward("proving_pit", mg.Rewards.Count - 1), "the cape needs more points than one run");
        }
    }
}
