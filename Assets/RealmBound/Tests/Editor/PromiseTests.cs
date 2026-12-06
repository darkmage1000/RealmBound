using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>
    /// What an AI agrees to in chat, it does: a yes to its own invitation, a meet-up, waiting, sharing food, a trade.
    /// What it can't do, it says so, and nothing is made up.
    /// </summary>
    public class PromiseTests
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
            ai.P.Cooperation = 1; ai.P.Sociability = 1; ai.P.Patience = 1; ai.Rel(h.Id).Friend = true; ai.Rel(h.Id).Affinity = 0.9f;
            return (sim, h, ai);
        }

        static string Elsewhere(Simulation sim, Adventurer a) =>
            sim.Db.Locations[a.Location].Links.First(l => GameRules.LocationAccessible(sim.Db, a, l));

        [Test]
        public void SayingYesToTheirInvitationTeamsYouUp()
        {
            var (sim, h, ai) = Setup();
            sim.Chat.Propose(ai, h.Id, ChatChannel.Private, "train", "mining");
            sim.Player.Say(ChatChannel.Private, "sure!", ai.Id);
            Assert.IsTrue(ai.PartyId > 0 && ai.PartyId == h.PartyId, "a yes puts them in your party");
        }

        [Test]
        public void SayingNoLetsItGo()
        {
            var (sim, h, ai) = Setup();
            sim.Chat.Propose(ai, h.Id, ChatChannel.Private, "train", "mining");
            sim.Player.Say(ChatChannel.Private, "nah not now", ai.Id);
            Assert.AreEqual(0, ai.PartyId);
            sim.Player.Say(ChatChannel.Private, "ok", ai.Id);
            Assert.AreEqual(0, ai.PartyId, "the invitation was answered already");
        }

        [Test]
        public void ImInForARaidCallGetsARealInvite()
        {
            var (sim, h, ai) = Setup();
            var lair = sim.Db.LocationList.First(l => l.MinParty > 0);
            sim.Chat.Propose(ai, -1, ChatChannel.World, "raid", lair.Id);
            sim.Player.Say(ChatChannel.World, "I'm in");
            var inv = sim.Groups.InvitesFor(h).FirstOrDefault();
            Assert.IsNotNull(inv, "the player has a party invitation to accept");
            Assert.AreEqual("raid:" + lair.Id, sim.Groups.PartyById(inv.Party).Purpose);
        }

        [Test]
        public void AMeetUpIsKeptAndTheyJoinYouWhenYouArrive()
        {
            var (sim, h, ai) = Setup();
            var there = Elsewhere(sim, h);
            h.Location = there;
            sim.Player.Say(ChatChannel.Private, "meet me here", ai.Id);
            Assert.AreEqual(there, ai.PendingMeetLocation, "they agreed to come");
            sim.Brain.Decide(ai);
            Assert.AreEqual(ActionKind.Travel, ai.Action.Kind);
            Assert.AreEqual(there, ai.Action.Location, "they set off");
            // arrived: you're there, so they team up
            ai.Location = there; ai.Action = new ActionState();
            sim.Brain.Decide(ai);
            Assert.IsTrue(ai.PartyId > 0 && ai.PartyId == h.PartyId, "they joined you once you met");
        }

        [Test]
        public void AskedToWaitTheyStayPut()
        {
            var (sim, h, ai) = Setup();
            string spot = ai.Location;
            sim.Player.Say(ChatChannel.Private, "wait for me", ai.Id);
            h.Location = Elsewhere(sim, h);
            for (int i = 0; i < 5; i++) { sim.Brain.Decide(ai); Assert.AreEqual(spot, ai.Action.Location ?? ai.Location, "still waiting where they said"); }
            Assert.AreNotEqual(ActionKind.Travel, ai.Action.Kind);
        }

        [Test]
        public void AFriendSharesRealFoodAndSaysSoWhenTheyHaveNone()
        {
            var (sim, h, ai) = Setup();
            var food = sim.Db.Items.Values.First(d => d.Heal > 0);
            ai.Inv.Slots.Clear(); h.Inv.Slots.Clear();
            ai.Inv.Add(sim.Db, food.Id, 10);
            int before = ai.Inv.Count(food.Id);
            sim.Player.Say(ChatChannel.Private, "can you spare some food?", ai.Id);
            int given = h.Inv.Count(food.Id);
            Assert.Greater(given, 0, "they handed some over");
            Assert.AreEqual(before - given, ai.Inv.Count(food.Id), "it came out of their pack: nothing made up");

            var (sim2, h2, ai2) = Setup();
            ai2.Inv.Slots.Clear(); ai2.Bank.Slots.Clear(); h2.Inv.Slots.Clear();
            sim2.Player.Say(ChatChannel.Private, "can you spare some food?", ai2.Id);
            Assert.AreEqual(0, h2.Inv.Slots.Count, "no food, no gift");
        }

        [Test]
        public void ATradeTheyCanNoLongerHonourIsCalledOffNotFaked()
        {
            var (sim, h, ai) = Setup();
            var item = sim.Db.Items.Values.First(d => d.Tradeable && d.Stackable && d.Value > 5 && !d.QuestItem);
            ai.Inv.Slots.Clear(); ai.Bank.Slots.Clear();
            ai.Inv.Add(sim.Db, item.Id, 5);
            var offer = new TradeOffer { Id = sim.State.NextOfferId++, From = ai.Id, To = h.Id, Item = item.Id, Qty = 5, Price = 100, SellerIsFrom = true, ExpiresTick = sim.Tick + 1000, MeetLocation = ai.Location };
            sim.State.Offers.Add(offer);
            Assert.IsTrue(sim.Brain.KeepList(ai).Contains(item.Id), "goods on offer aren't sold elsewhere meanwhile");
            ai.Inv.Remove(item.Id, 5);   // gone anyway (used up)
            Assert.IsFalse(sim.Chat.AcceptOffer(offer.Id, out var msg));
            Assert.IsTrue(offer.Resolved);
            Assert.AreEqual(0, ai.PendingMeetWith, "no pointless trip to a trade that can't happen");
        }
    }
}
