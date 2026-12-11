using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Stolen goods stay marked until banked; dying leaves a grave you can walk back to as a ghost and pay to recover.</summary>
    public class DeathAndThievingTests
    {
        ContentDb db;
        Simulation sim;
        Adventurer human;

        [SetUp]
        public void SetUp()
        {
            db = ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));
            sim = WorldFactory.Create(db, 42, 20, 0);
            human = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            human.Online = true;
        }

        void Invoke(string method, params object[] args) =>
            typeof(ActionRunner).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(sim.Actions, args);

        [Test]
        public void StartingToStealDoesNotTalkAboutFish()
        {
            var stall = db.Nodes["bakery_stall"];
            StringAssert.DoesNotContain("fish", GameRules.StartGatherText(stall));
            StringAssert.Contains("fish", GameRules.StartGatherText(db.Nodes.Values.First(n => n.Skill == SkillIds.Fishing)));
        }

        [Test]
        public void AThiefWaitsAtARobbedStallInsteadOfWalkingOff()
        {
            var loc = db.LocationList.First(l => l.Nodes.Any(n => n.Node == "bakery_stall")).Id;
            human.World = 1; human.Location = loc; human.Hitpoints = human.MaxHp; human.Inv.Slots.Clear();
            Assert.IsTrue(sim.Player.StartGather(loc, "bakery_stall", 0), sim.Player.Message);
            string key = Simulation.NodeKey(human.World, loc, "bakery_stall", 0);
            sim.State.DepletedUntil[key] = sim.Tick + 20;   // just robbed bare
            for (int t = 0; t < 10; t++) sim.StepTick();
            Assert.AreEqual(ActionKind.Gather, human.Action.Kind, "still at the stall, waiting");
            Assert.AreEqual(0, human.Inv.Count("bread") + human.Inv.Count("cake"));
            for (int t = 0; t < 600 && human.Inv.Count("bread") + human.Inv.Count("cake") < 3; t++) sim.StepTick();
            Assert.GreaterOrEqual(human.Inv.Count("bread") + human.Inv.Count("cake"), 3, "carries on stealing once it's restocked, without another click");
            Assert.AreEqual(ActionKind.Gather, human.Action.Kind);
        }

        [Test]
        public void StolenGoodsAreMarkedUntilBankedAndTakenBackWhenCaught()
        {
            var stall = db.Nodes["bakery_stall"];
            human.Inv.Slots.Clear();
            human.Inv.Add(db, "coins", 100);
            human.Inv.Add(db, "bread", 3);
            GameRules.MarkStolen(human, "bread", 3);
            Assert.AreEqual(3, GameRules.StolenIn(human, "bread"));

            // caught at the stall: the baker takes the bread back, you pay a bigger fine and get hurt (never killed)
            human.Hitpoints = human.MaxHp;
            Invoke("Caught", human, stall);
            int haul = GameRules.TakenBackCap(stall, 0);
            Assert.AreEqual(3 - haul, human.Inv.Count("bread"), "they take back what you just lifted from them");
            Assert.AreEqual(3 - haul, GameRules.StolenIn(human, "bread"), "the rest is still marked stolen");
            human.Inv.Remove("bread", 3 - haul); human.Stolen.Clear();
            Assert.AreEqual(100 - GameRules.PickpocketFine(stall), human.Inv.Count("coins"));
            Assert.GreaterOrEqual(GameRules.PickpocketFine(stall), 5);
            Assert.Less(human.Hitpoints, human.MaxHp);
            human.Hitpoints = 1;
            Invoke("Caught", human, stall);
            Assert.AreEqual(1, human.Hitpoints);

            // banked goods are clean, and a later catch can't take them
            human.Inv.Add(db, "bread", 2);
            GameRules.MarkStolen(human, "bread", 2);
            Assert.IsTrue(sim.Actions.Deposit(human, "bread", 2));
            Assert.AreEqual(0, GameRules.StolenIn(human, "bread"));
            human.Inv.Add(db, "bread", 1);   // bought, not stolen
            Invoke("Caught", human, stall);
            Assert.AreEqual(1, human.Inv.Count("bread"));
        }

        [Test]
        public void CaughtInACityAGuardBeatsYouDownButNeverKillsYou()
        {
            const string loc = "highcrown_plaza";
            human.World = 1; human.Location = loc; human.Hitpoints = human.MaxHp; human.Inv.Slots.Clear();
            human.Action = new ActionState { Kind = ActionKind.Gather, Location = loc, Target = "gem_stall", NodeIndex = 0, HumanDriven = true };
            Invoke("Caught", human, db.Nodes["gem_stall"]);
            Assert.AreEqual(ActionKind.Fight, human.Action.Kind, "a guard on his beat comes for you");
            Assert.IsTrue(human.Action.Arrest);
            Assert.IsTrue(db.Monsters[human.Action.Target].Patrol);
            for (int t = 0; t < 4000 && human.Action.Kind == ActionKind.Fight; t++) sim.StepTick();
            Assert.AreNotEqual(ActionKind.Fight, human.Action.Kind, "he lets you go");
            Assert.AreEqual(0, human.Deaths, "a beating, never a death");
            Assert.GreaterOrEqual(human.Hitpoints, 1);
            Assert.LessOrEqual(human.Hitpoints, GameRules.ArrestFloor(human));

            // at a village stall there's no guard: just the knock and the fine
            var village = db.LocationList.First(l => l.Nodes.Any(n => n.Node == "bakery_stall") && !l.Monsters.Any(m => db.Monsters[m.Monster].Patrol)).Id;
            human.Location = village; human.Hitpoints = human.MaxHp;
            human.Action = new ActionState { Kind = ActionKind.Gather, Location = village, Target = "bakery_stall", NodeIndex = 0, HumanDriven = true };
            Invoke("Caught", human, db.Nodes["bakery_stall"]);
            Assert.AreEqual(ActionKind.Gather, human.Action.Kind);
        }

        [Test]
        public void DeathLeavesAGraveAndAGhostAtTheNearestWaystone()
        {
            var mob = db.Monsters.Values.First();
            human.Location = db.LocationList.First(l => !GameRules.HasWaystone(db, l.Id) && GameRules.LocationAccessible(db, human, l.Id)).Id;
            human.Action = new ActionState { Kind = ActionKind.Fight, Location = human.Location, Target = mob.Id };
            human.Inv.Slots.Clear();
            human.Inv.Add(db, "coins", 500);
            human.Inv.Add(db, "bread", 4);
            string fell = human.Location;
            Invoke("Die", human, mob);

            Assert.IsTrue(human.Ghost);
            Assert.AreEqual(0, human.Inv.UsedSlots);
            Assert.AreEqual(fell, human.Grave.Location);
            Assert.IsTrue(GameRules.HasWaystone(db, human.Location), human.Location);
            Assert.AreEqual(sim.Actions.RespawnPoint(human, fell), human.Location);

            // a ghost can't work
            human.Action = new ActionState { Kind = ActionKind.Gather, Location = human.Location, Target = "bakery_stall" };
            sim.Actions.Step(human, out var r);
            Assert.AreEqual(StepResult.Failed, r);

            // walk back and pay: the fee comes out of the grave's own coins, and you carry on where you fell
            int fee = ActionRunner.GraveFee(human.Grave.Value);
            human.Location = fell;
            Assert.IsTrue(sim.Actions.RecoverGrave(human, out _));
            Assert.IsFalse(human.Ghost);
            Assert.IsNull(human.Grave);
            Assert.AreEqual(4, human.Inv.Count("bread"));
            Assert.AreEqual(500 - fee, human.Inv.Count("coins"));
        }

        [Test]
        public void LivingAgainAtTheWaystoneOrWaitingTooLongLosesTheGrave()
        {
            var mob = db.Monsters.Values.First();
            human.Inv.Slots.Clear();
            human.Inv.Add(db, "bread", 2);
            Invoke("Die", human, mob);
            string stone = human.Location;
            human.Location = human.Grave.Location == stone ? db.LocationList.First(l => !GameRules.HasWaystone(db, l.Id)).Id : human.Grave.Location;
            Assert.IsFalse(sim.Actions.ReviveAtWaystone(human, out _), "only at a waystone");
            human.Location = stone;
            Assert.IsTrue(sim.Actions.ReviveAtWaystone(human, out _));
            Assert.IsFalse(human.Ghost);
            Assert.IsNull(human.Grave);
            Assert.AreEqual(0, human.Inv.Count("bread"));

            human.Inv.Add(db, "bread", 2);
            Invoke("Die", human, mob);
            sim.State.Tick = human.Grave.ExpireTick;
            sim.Actions.ExpireGrave(human);
            Assert.IsFalse(human.Ghost);
            Assert.IsNull(human.Grave);
        }

        [Test]
        public void DeadAdventurersGetBackOnTheirFeet()
        {
            var mob = db.Monsters.Values.First();
            var ais = sim.State.Adventurers.Where(a => !a.IsHuman).Take(8).ToList();
            foreach (var a in ais)
            {
                a.Online = true;
                a.SessionEndTick = sim.Tick + Simulation.TicksPerHour * 3;
                a.Inv.Add(db, "coins", 400);
                Invoke("Die", a, mob);
                Assert.IsTrue(a.Ghost);
            }
            for (int i = 0; i < ActionRunner.GraveTicks + 200; i++) sim.StepTick();
            foreach (var a in ais) Assert.IsFalse(a.Ghost, $"{a.Name} is still a ghost at {a.Location}");
            Assert.IsTrue(ais.Any(a => a.Inv.Count("coins") + a.Bank.Count("coins") > 0 && a.History.Concat(a.Decisions).Any(h => h.Text.Contains("Recovered"))) || ais.All(a => a.Grave == null));
        }
    }
}
