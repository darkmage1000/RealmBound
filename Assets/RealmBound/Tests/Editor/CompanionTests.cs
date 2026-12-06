using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Social;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>
    /// Playing with AI friends: asked along in chat, they join your party, follow you, and join in with what you do,
    /// using their own levels and tools. Told to go, they leave.
    /// </summary>
    public class CompanionTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h, Adventurer ai) Setup(string loc = null)
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 3, 4, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            loc = loc ?? db.SpawnLocation;
            h.Online = true; h.World = 1; h.Location = loc;
            var ai = sim.State.Adventurers.First(a => !a.IsHuman);
            ai.Online = true; ai.World = 1; ai.Location = loc; ai.Delve = null; ai.Action = new ActionState();
            ai.SessionEndTick = sim.Tick + Simulation.TicksPerDay; ai.BreakUntilTick = 0;
            ai.P.Cooperation = 1; ai.P.Sociability = 1; ai.Rel(h.Id).Friend = true; ai.Rel(h.Id).Affinity = 0.9f;
            return (sim, h, ai);
        }

        [Test]
        public void ChatAsksAreUnderstood()
        {
            var sim = Setup().sim;
            var chat = sim.Chat;
            Assert.AreEqual(IntentKind.Recruit, chat.Parse("come with me").Kind);
            Assert.AreEqual(IntentKind.Recruit, chat.Parse("wanna mine together?").Kind);
            Assert.AreEqual(IntentKind.Recruit, chat.Parse("party up?").Kind);
            Assert.AreEqual(IntentKind.Dismiss, chat.Parse("ok you can go now, thanks").Kind);
            Assert.AreEqual(IntentKind.Dismiss, chat.Parse("stop following me").Kind);
        }

        [Test]
        public void AFriendAskedAlongJoinsYourPartyAndLeavesWhenToldTo()
        {
            var (sim, h, ai) = Setup();
            sim.Player.Say(ChatChannel.Private, "come with me", ai.Id);
            Assert.IsTrue(ai.PartyId > 0 && ai.PartyId == h.PartyId, "they joined your party");
            Assert.AreEqual(h.Id, sim.Player.Party.Leader, "you lead");
            sim.Player.Say(ChatChannel.Private, "you can go now", ai.Id);
            Assert.AreEqual(0, ai.PartyId, "they went their own way");
        }

        [Test]
        public void FollowersGoWhereYouAreGoing()
        {
            var (sim, h, ai) = Setup();
            sim.Groups.Join(ai, sim.Groups.CreateParty(h));
            var dest = sim.Db.Locations[sim.Db.SpawnLocation].Links.First(l => GameRules.LocationAccessible(sim.Db, ai, l));
            sim.Actions.BeginTravel(h, dest, "test");
            sim.Brain.Decide(ai);
            Assert.AreEqual(ActionKind.Travel, ai.Action.Kind);
            Assert.AreEqual(dest, ai.Action.Location, "they head for where you're going, not where you were");
        }

        [Test]
        public void FollowersJoinInWithYourGathering()
        {
            var db = Db();
            // a spot with low-level mining rocks
            var loc = db.LocationList.First(l => !l.Remote && l.Nodes.Any(n => db.Nodes[n.Node].Skill == "mining" && db.Nodes[n.Node].Level == 1));
            var node = loc.Nodes.Select(n => db.Nodes[n.Node]).First(n => n.Skill == "mining" && n.Level == 1);
            var (sim, h, ai) = Setup(loc.Id);
            ai.Knowledge = 0;   // no shopping for a better pickaxe in the middle of it
            ai.Inv.Slots.Clear();
            var pick = sim.Db.Items.Values.Where(d => d.ToolType == node.ToolType && GameRules.MeetsReqs(ai, d.EquipReqs)).OrderBy(d => d.ToolTier).First();
            ai.Inv.Add(sim.Db, pick.Id, 1);
            sim.Groups.Join(ai, sim.Groups.CreateParty(h));
            h.Action = new ActionState { Kind = ActionKind.Gather, Location = loc.Id, Target = node.Id, Count = 5 };

            sim.Brain.Decide(ai);
            Assert.AreEqual(ActionKind.Gather, ai.Action.Kind, ai.PlanText);
            Assert.AreEqual(loc.Id, ai.Action.Location);
            Assert.AreEqual("mining", sim.Db.Nodes[ai.Action.Target].Skill, "same kind of gathering, at the same spot");
        }

        [Test]
        public void AFollowerWithoutTheToolsKeepsYouCompany()
        {
            var db = Db();
            var loc = db.LocationList.First(l => !l.Remote && l.Nodes.Any(n => db.Nodes[n.Node].Skill == "mining" && db.Nodes[n.Node].Level == 1));
            var node = loc.Nodes.Select(n => db.Nodes[n.Node]).First(n => n.Skill == "mining" && n.Level == 1);
            var (sim, h, ai) = Setup(loc.Id);
            ai.Knowledge = 0;
            ai.Inv.Slots.Clear(); ai.Bank.Slots.Clear();   // no pickaxe, no coins: nothing made up for them
            sim.Groups.Join(ai, sim.Groups.CreateParty(h));
            h.Action = new ActionState { Kind = ActionKind.Gather, Location = loc.Id, Target = node.Id, Count = 5 };

            sim.Brain.Decide(ai);
            Assert.AreNotEqual(ActionKind.Gather, ai.Action.Kind, "no pickaxe, no mining");
            Assert.IsTrue(ai.Action.Location == loc.Id || sim.Db.Distance(loc.Id, ai.Action.Location) <= ContentDb.BankReach, "they stay close: " + ai.PlanText);
        }
    }
}
