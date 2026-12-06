using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Banner Clash: a team minigame of real adventurers, played with match life points (nobody dies, nothing is used up).</summary>
    public class BannerClashTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        [Test]
        public void TheFieldAndItsRewardsAreWellFormed()
        {
            var db = Db();
            Assert.IsTrue(db.Minigames.TryGetValue(ClashSystem.MinigameId, out var mg));
            Assert.IsTrue(mg.Team);
            Assert.IsTrue(db.Locations.ContainsKey(mg.Location), "the field exists");
            Assert.IsTrue(db.Locations[mg.Location].Npcs.Any(n => n.Name == mg.Keeper), "and so does the herald who trades the points");
            Assert.IsNotEmpty(mg.Rewards);
            foreach (var r in mg.Rewards) Assert.IsTrue(db.Items.ContainsKey(r.Item), r.Item);
            var cape = mg.Rewards.Select(r => db.Items[r.Item]).Single(d => d.Slot == EquipSlot.Cape);
            Assert.IsFalse(cape.Tradeable, "the cape is earned, not bought");
        }

        static void Train(Adventurer a, int lvl)
        {
            foreach (var s in new[] { SkillIds.Attack, SkillIds.Strength, SkillIds.Defense, SkillIds.Constitution }) a.Skills.Xp[s] = XpTable.XpForLevel(lvl);
            a.Hitpoints = a.MaxHp;
        }

        static (Simulation sim, Adventurer h, List<Adventurer> ai) AtTheField(int seed, int aiCount)
        {
            var sim = WorldFactory.Create(Db(), seed, 60, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            string field = sim.Clash.Field;
            foreach (var s in new[] { SkillIds.Attack, SkillIds.Strength, SkillIds.Defense, SkillIds.Constitution }) h.Skills.Xp[s] = XpTable.XpForLevel(20);
            h.Hitpoints = h.MaxHp;
            h.Online = true; h.World = 1; h.Location = field;
            var ai = sim.State.Adventurers.Where(a => !a.IsHuman).Take(aiCount).ToList();
            for (int i = 0; i < ai.Count; i++) Train(ai[i], 10 + i * 4);
            Assert.AreEqual(aiCount, ai.Count);
            foreach (var a in ai)
            {
                a.Online = true; a.World = 1; a.Location = field; a.PartyId = 0;
                a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
                a.Action = new ActionState();
                sim.Clash.Invite(a, "test");
            }
            return (sim, h, ai);
        }

        static int Items(Adventurer a) => a.Inv.Slots.Where(s => s != null).Sum(s => s.Qty) + a.Bank.Slots.Where(s => s != null).Sum(s => s.Qty);

        // Queue, play, get paid: the match keeps its own life points and nothing is used up.
        [Test]
        public void AMatchFromQueueToPoints()
        {
            var (sim, h, ai) = AtTheField(101, 7);
            int hp = h.Hitpoints, items = Items(h);
            h.Location = "brackenford_square";
            Assert.IsFalse(sim.Player.JoinClash(), "join at the field");
            h.Location = sim.Clash.Field;
            Assert.IsTrue(sim.Player.JoinClash(), sim.Player.Message);
            Assert.IsTrue(sim.Player.ClashQueued);
            ClashMatch m = null;
            for (int i = 0; i < 600 && m == null; i++) { sim.StepTick(); m = sim.Clash.MatchOf(h); }
            Assert.IsNotNull(m, "the AI at the field queued and the match started");
            Assert.GreaterOrEqual(m.Fighters.Count, ClashSystem.MinAfterWait);
            Assert.LessOrEqual(m.Fighters.Count, ClashSystem.MaxPlayers);
            int gold = m.Fighters.Count(f => f.Team == 0), azure = m.Fighters.Count(f => f.Team == 1);
            Assert.LessOrEqual(System.Math.Abs(gold - azure), 1, "even sides");
            Assert.IsTrue(m.Fighters.Where(f => f.Id != h.Id).Any(f => f.Stance == 1) && m.Fighters.Where(f => f.Id != h.Id).Any(f => f.Stance == 2), "raiders and guards");
            Assert.Greater(m.BannerMax, 0);
            sim.Player.ClashStance(1);   // off to raid the enemy banner
            for (int i = 0; i < 1000 && !m.Over; i++) sim.StepTick();
            Assert.IsTrue(m.Over, "a match ends: a banner falls or time runs out");
            Assert.IsNotNull(m.Result);
            foreach (var f in m.Fighters)
            {
                var a = sim.ById[f.Id];
                Assert.Greater(f.Points, 0, a.Name + " earned points");
                if (a.IsHuman) Assert.AreEqual(f.Points, Minigames.Points(a, ClashSystem.MinigameId), "yours to spend with the herald");   // (AI spend theirs straight away)
            }
            var mine = ClashSystem.FighterOf(m, h.Id);
            Assert.IsNotNull(mine, "the human played to the end");
            Assert.Greater(mine.BannerDamage + mine.Damage, 0, "and hit something");
            Assert.AreEqual(hp, h.Hitpoints, "match damage isn't real damage");
            Assert.AreEqual(items, Items(h), "nothing used up");
            Assert.IsTrue(h.Online && h.Location == sim.Clash.Field);
        }

        // The rules: raiders hit the banner, guards knock raiders down, a downed fighter gets up again; walking off forfeits.
        [Test]
        public void RaidersGuardsKnockdownsAndWalkingOff()
        {
            var (sim, h, ai) = AtTheField(102, 5);
            var ids = ai.Take(4).Select(a => a.Id).ToList();
            var m = sim.Clash.Start(1, ids);
            Assert.AreEqual(2, m.Fighters.Count(f => f.Team == 0));
            // force a lopsided fight: Gold all raid, Azure all guard
            foreach (var f in m.Fighters) { f.Stance = f.Team == 0 ? 1 : 2; f.ReadyTick = sim.Tick; }
            int banner = m.Banner[1], kos = 0;
            bool rose = false;
            for (int i = 0; i < 400 && !m.Over; i++)
            {
                if (sim.Tick % 50 == 49) foreach (var f in m.Fighters) { f.Stance = f.Team == 0 ? 1 : 2; f.ReadyTick = System.Math.Min(f.ReadyTick, sim.Tick + 1); }   // hold the roles against the rebalancer
                sim.StepTick();
                kos = m.Fighters.Sum(f => f.Downs);
                if (kos > 0 && m.Fighters.Any(f => f.Downs > 0 && !f.Out(sim.Tick) && f.Hp == f.MaxHp)) rose = true;
            }
            Assert.Less(m.Banner[1], banner, "raiders chipped the Azure banner");
            Assert.Greater(kos, 0, "guards knocked raiders down");
            Assert.IsTrue(rose, "and they got up again with full match life");
            Assert.IsTrue(ai.All(a => a.Hitpoints > 0 && a.Online), "nobody really died");

            // a fresh match: someone walks off and forfeits their points
            var (sim2, h2, ai2) = AtTheField(103, 5);
            var m2 = sim2.Clash.Start(1, ai2.Take(4).Select(a => a.Id).ToList());
            var quitter = ai2.First(a => m2.Fighters.Any(f => f.Id == a.Id));
            int before = Minigames.Points(quitter, ClashSystem.MinigameId);
            quitter.Location = "brackenford_square";
            sim2.StepTick();
            Assert.IsNull(ClashSystem.FighterOf(m2, quitter.Id), "out of the match");
            for (int i = 0; i < 800 && !m2.Over; i++) sim2.StepTick();
            Assert.AreEqual(before, Minigames.Points(quitter, ClashSystem.MinigameId), "no points for walking out");
        }

        // When the human queues, nearby AI hear the call and walk over (only real adventurers, nobody conjured).
        [Test]
        public void TheHumansCallDrawsNearbyPlayers()
        {
            var sim = WorldFactory.Create(Db(), 104, 120, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            foreach (var s in new[] { SkillIds.Attack, SkillIds.Strength, SkillIds.Defense }) h.Skills.Xp[s] = XpTable.XpForLevel(15);
            h.Online = true; h.World = 1; h.Location = sim.Clash.Field;
            int count = sim.State.Adventurers.Count;
            var near = sim.State.Adventurers.Where(a => !a.IsHuman).Take(40).ToList();
            foreach (var a in near)
            {
                Train(a, 12);
                a.Online = true; a.World = 1; a.Location = "brackenford_square"; a.PartyId = 0;
                a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
                a.Action = new ActionState { Kind = ActionKind.Socialize, Location = a.Location, EndTick = sim.Tick + 500 };
                a.Current = null; a.P.Competitiveness = 0.8f; a.P.Sociability = 0.8f;
            }
            Assert.IsTrue(sim.Player.JoinClash(), sim.Player.Message);
            int answered = near.Count(a => a.Current?.Kind == GoalKind.Minigame && a.Current.Item == ClashSystem.MinigameId);
            Assert.GreaterOrEqual(answered, 4, "enough answered the call to make a match");
            ClashMatch m = null;
            for (int i = 0; i < 3000 && m == null; i++) { sim.StepTick(); m = sim.Clash.MatchOf(h); }
            Assert.IsNotNull(m, "they walked over, queued and played");
            Assert.AreEqual(count, sim.State.Adventurers.Count, "nobody was made up");
            Assert.IsTrue(m.Fighters.All(f => sim.ById[f.Id].Location == sim.Clash.Field));
        }

        [Test]
        public void AMatchSurvivesASave()
        {
            var (sim, h, ai) = AtTheField(105, 5);
            var m = sim.Clash.Start(1, ai.Take(4).Select(a => a.Id).ToList());
            sim.AdvanceTicks(60);
            var back = new Simulation(sim.Db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Clash")));
            var m2 = back.State.Clashes.Single();
            Assert.AreEqual(m.Fighters.Count, m2.Fighters.Count);
            Assert.AreEqual(m.Banner[0], m2.Banner[0]);
            Assert.AreEqual(m.Banner[1], m2.Banner[1]);
            Assert.IsTrue(back.Clash.InMatch(back.ById[ai[0].Id]) || !m.Fighters.Any(f => f.Id == ai[0].Id));
        }
    }
}
