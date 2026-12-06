using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>
    /// Deeper friendships come from real play: shared goals the AI trains for, races, memories of what was done together,
    /// favours remembered, regulars, and their own plans coming first.
    /// </summary>
    public class BondTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h, Adventurer ai) Setup()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 3, 4, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true; h.World = 1; h.Location = db.SpawnLocation;
            var ai = sim.State.Adventurers.First(a => !a.IsHuman);
            ai.Online = true; ai.World = 1; ai.Location = db.SpawnLocation; ai.Delve = null; ai.Action = new ActionState();
            ai.SessionEndTick = sim.Tick + Simulation.TicksPerDay; ai.BreakUntilTick = 0; ai.PartyId = 0;
            ai.P.Cooperation = 1; ai.P.Sociability = 1; ai.P.Persistence = 1; ai.Rel(h.Id).Friend = true; ai.Rel(h.Id).Affinity = 0.9f;
            return (sim, h, ai);
        }

        [Test]
        public void ASharedGoalIsAgreedAndTheyReallyTrainForIt()
        {
            var (sim, h, ai) = Setup();
            int target = ai.Skills.Level(SkillIds.Mining) + 5;
            sim.Player.Say(ChatChannel.Private, $"let's both get mining to {target} together", ai.Id);
            var pact = sim.Bonds.ActivePact(ai);
            Assert.IsNotNull(pact, "they agreed");
            Assert.AreEqual(SkillIds.Mining, pact.Skill); Assert.AreEqual(target, pact.Target); Assert.IsFalse(pact.Race);
            Assert.AreEqual(GoalKind.ReachLevel, ai.Current.Kind, "it's what they're doing now");
            Assert.AreEqual(SkillIds.Mining, ai.Current.Skill); Assert.AreEqual(target, ai.Current.Target);
            ai.Current = null;
            sim.Brain.ChooseGoal(ai);
            Assert.IsTrue(ai.LastUtility.Keys.Any(k => k.Contains("Mining") && k.Contains(target.ToString())), "the promise stays on their list of goals");
        }

        [Test]
        public void TooBigAnAskOrAnotherPromiseIsAnHonestNo()
        {
            var (sim, h, ai) = Setup();
            sim.Player.Say(ChatChannel.Private, $"let's both get mining to {ai.Skills.Level(SkillIds.Mining) + 40} together", ai.Id);
            Assert.IsNull(sim.Bonds.ActivePact(ai), "too far for them right now");

            var other = sim.State.Adventurers.First(a => !a.IsHuman && a != ai);
            sim.State.Pacts.Add(new Pact { Id = 99, A = ai.Id, B = other.Id, Skill = SkillIds.Fishing, Target = ai.Skills.Level(SkillIds.Fishing) + 3, Tick = sim.Tick });
            sim.Player.Say(ChatChannel.Private, $"let's both get mining to {ai.Skills.Level(SkillIds.Mining) + 3} together", ai.Id);
            Assert.AreEqual(1, sim.State.Pacts.Count, "they keep their word to the first friend");
        }

        [Test]
        public void ARaceEndsWhenSomeoneGetsThereAndBothRememberIt()
        {
            var (sim, h, ai) = Setup();
            int target = ai.Skills.Level(SkillIds.Fishing) + 3;
            sim.Player.Say(ChatChannel.Private, $"race you to {target} fishing", ai.Id);
            var pact = sim.Bonds.ActivePact(ai);
            Assert.IsNotNull(pact); Assert.IsTrue(pact.Race);
            Assert.AreEqual(SkillIds.Fishing, ai.Rel(h.Id).RivalSkill, "a friendly rivalry over fishing");
            sim.AddXp(h, SkillIds.Fishing, XpTable.XpForLevel(target) - h.Skills.GetXp(SkillIds.Fishing) + 1);
            Assert.AreEqual("done", pact.Outcome);
            Assert.AreEqual(h.Id, pact.Winner);
            Assert.IsTrue(ai.Rel(h.Id).Memories.Any(m => m.Text.Contains("raced")), "they remember it");
            Assert.IsTrue(h.Rel(ai.Id).Memories.Any(m => m.Text.Contains("raced")));
        }

        [Test]
        public void ARaidTogetherIsSharedHistory()
        {
            var (sim, h, ai) = Setup();
            var p = sim.Groups.CreateParty(h); sim.Groups.Join(ai, p);
            var boss = sim.Db.Monsters.Keys.First();
            sim.Publish(new SimEvent { Type = SimEventType.RaidCleared, Actor = h.Id, Monster = boss, Location = h.Location, World = 1 });
            var mem = sim.Bonds.Memory(ai, h, newest: true);
            Assert.IsNotNull(mem);
            StringAssert.Contains(sim.Db.Monsters[boss].Name, mem.Text);
            StringAssert.Contains(sim.Db.Monsters[boss].Name, sim.Bonds.Summary(ai, h), "shown in the Friends list");
        }

        [Test]
        public void WhatYouGiveIsRealAndTheyRememberTheFavour()
        {
            var (sim, h, ai) = Setup();
            var food = sim.Db.Items.Values.First(d => d.Heal > 0);
            h.Inv.Slots.Clear(); ai.Inv.Slots.Clear();
            h.Inv.Add(sim.Db, food.Id, 5);
            sim.Player.Say(ChatChannel.Private, $"here, have 3 {food.Name.ToLowerInvariant()}", ai.Id);
            Assert.AreEqual(2, h.Inv.Count(food.Id), "it left your pack");
            Assert.AreEqual(3, ai.Inv.Count(food.Id), "and is in theirs");
            Assert.Greater(ai.Rel(h.Id).GotValue, 0);

            // later, someone who isn't close but owes you hands food back instead of selling it
            ai.Rel(h.Id).Friend = false; ai.Rel(h.Id).Affinity = 0; ai.P.Generosity = 0;
            ai.Inv.Add(sim.Db, food.Id, 7);
            sim.Player.Say(ChatChannel.Private, "can you spare some food?", ai.Id);
            Assert.Greater(h.Inv.Count(food.Id), 2, "they paid the favour back");
        }

        [Test]
        public void TheirPromiseToSomeoneElseComesFirst()
        {
            var (sim, h, ai) = Setup();
            var other = sim.State.Adventurers.First(a => !a.IsHuman && a != ai);
            var pact = new Pact { Id = 7, A = ai.Id, B = other.Id, Skill = SkillIds.Mining, Target = ai.Skills.Level(SkillIds.Mining) + 3, Tick = sim.Tick };
            sim.State.Pacts.Add(pact);
            ai.Current = sim.Bonds.PactGoal(ai, pact);
            Assert.IsFalse(sim.Groups.Invite(h, ai, "", out var msg), "they turn the invitation down");
            StringAssert.Contains("promised", msg);
            Assert.AreEqual(0, ai.PartyId);
        }

        [Test]
        public void OutingsTogetherMakeRegularsWhoAskYouToPlay()
        {
            var (sim, h, ai) = Setup();
            var p = sim.Groups.CreateParty(h); sim.Groups.Join(ai, p);
            for (int i = 0; i < 3; i++)
            {
                sim.Bonds.Together(20);
                ai.Rel(h.Id).LastOutingTick = h.Rel(ai.Id).LastOutingTick = sim.Tick - Simulation.TicksPerDay;   // a later session
            }
            Assert.AreEqual(3, ai.Rel(h.Id).Outings);
            Assert.IsTrue(sim.Bonds.IsRegular(ai, h));
            // next time you log in, a regular asks you along, and a yes teams you up
            sim.Groups.Leave(ai, "logged out");
            ai.Current = null;
            h.Online = false; sim.Bonds.Minute();
            h.Online = true; sim.Bonds.Minute();
            sim.State.Tick += 4 * Simulation.TicksPerMinute;
            sim.Bonds.Minute();
            sim.Player.Say(ChatChannel.Private, "sure", ai.Id);
            Assert.IsTrue(ai.PartyId > 0 && ai.PartyId == h.PartyId, "the invitation was real");
        }
    }
}
