using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>
    /// Trading face to face: pick someone near you, both put items in, both accept, and the items change hands at once.
    /// The other adventurer only puts in what's really in their pack, and nothing is created or lost.
    /// </summary>
    public class TradeTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h, Adventurer ai) Setup()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 5, 4, 0);
            var h = WorldFactory.CreateHuman(sim, "Trader", new Appearance());
            string loc = db.SpawnLocation;
            h.Online = true; h.World = 1; h.Location = loc;
            var ai = sim.State.Adventurers.First(a => !a.IsHuman && !a.Ironman);
            ai.Online = true; ai.World = 1; ai.Location = loc; ai.Delve = null; ai.Action = new ActionState();
            ai.SessionEndTick = sim.Tick + Simulation.TicksPerDay; ai.BreakUntilTick = 0;
            ai.Inv.Slots.Clear(); h.Inv.Slots.Clear();
            return (sim, h, ai);
        }

        static long Total(Simulation sim, string item) => sim.State.Adventurers.Sum(a => (long)a.Inv.Count(item));

        static void Wait(Simulation sim) { for (int i = 0; i < 12; i++) sim.AdvanceTicks(1); }

        [Test]
        public void YouSellThemSomethingAndItSwapsWhenYouBothAccept()
        {
            var (sim, h, ai) = Setup();
            var ore = sim.Db.Items.Values.First(d => d.Id == "iron_ore" || d.Id == "copper_ore").Id;
            h.Inv.Add(sim.Db, ore, 5);
            ai.Inv.Add(sim.Db, "coins", 100000);
            long oreBefore = Total(sim, ore), coinsBefore = Total(sim, "coins");

            Assert.IsTrue(sim.Player.RequestTrade(ai.Id), sim.Player.Message);
            Assert.IsTrue(sim.Player.TradeOffer(ore, 5), sim.Player.Message);
            Assert.IsFalse(sim.Player.TradeOffer(ore, 1), "you can't offer more than you carry");
            Wait(sim);
            var t = sim.Player.Trade;
            Assert.IsTrue(t.TheirsAccepted, t.Status);
            int pay = t.Theirs.Single(x => x.Id == "coins").Qty;
            Assert.Greater(pay, 0);
            Assert.LessOrEqual(pay, sim.Exchange.Guide(ore) * 5, "never more than the guide price");

            // changing your side clears both accepts
            sim.Player.TradeTakeBack(ore, 1);
            Assert.IsFalse(t.TheirsAccepted);
            Assert.IsTrue(sim.Player.TradeOffer(ore, 1));
            Wait(sim);
            Assert.IsTrue(t.TheirsAccepted);

            sim.Player.TradeAccept();
            Assert.IsFalse(t.Open, t.Status);
            Assert.AreEqual(0, h.Inv.Count(ore));
            Assert.AreEqual(5, ai.Inv.Count(ore));
            Assert.AreEqual(pay, h.Inv.Count("coins"));
            Assert.AreEqual(oreBefore, Total(sim, ore), "nothing made or lost");
            Assert.AreEqual(coinsBefore, Total(sim, "coins"));
        }

        [Test]
        public void TheyOnlyPayWhatTheyCarry()
        {
            var (sim, h, ai) = Setup();
            var gem = sim.Db.Items.Values.Where(d => d.Tradeable && !d.QuestItem && d.Id != "coins").OrderByDescending(d => sim.Exchange.Guide(d.Id)).First().Id;
            h.Inv.Add(sim.Db, gem, 1);
            ai.Inv.Add(sim.Db, "coins", 7);
            Assert.IsTrue(sim.Player.RequestTrade(ai.Id));
            sim.Player.TradeOffer(gem, 1);
            Wait(sim);
            Assert.AreEqual(7, sim.Player.Trade.Theirs.Single().Qty, sim.Player.Trade.Status);
            StringAssert.Contains("all I've got", sim.Player.Trade.Status);
        }

        [Test]
        public void TheySaySoWhenTheirPackIsFull()
        {
            var (sim, h, ai) = Setup();
            var log = sim.Db.Items.Values.First(d => d.Tradeable && !d.Stackable && !d.QuestItem && d.Id != "coins").Id;
            ai.Inv.Add(sim.Db, "coins", 1000);
            while (!ai.Inv.IsFull) ai.Inv.Add(sim.Db, log, 1);
            h.Inv.Add(sim.Db, log, 1);
            Assert.IsTrue(sim.Player.RequestTrade(ai.Id));
            sim.Player.TradeOffer(log, 1);
            Wait(sim);
            var t = sim.Player.Trade;
            Assert.IsFalse(t.TheirsAccepted);
            StringAssert.Contains("pack's full", t.Status);
            sim.Player.TradeAccept();
            Wait(sim);
            Assert.IsTrue(t.Open, "nothing swaps");
            Assert.AreEqual(1, h.Inv.Count(log));
        }

        [Test]
        public void AGiftNeedsNothingBack()
        {
            var (sim, h, ai) = Setup();
            h.Inv.Add(sim.Db, "coins", 500);
            Assert.IsTrue(sim.Player.RequestTrade(ai.Id));
            sim.Player.TradeOffer("coins", 500);
            sim.Player.TradeGift(true);
            Wait(sim);
            Assert.IsTrue(sim.Player.Trade.TheirsAccepted, sim.Player.Trade.Status);
            Assert.AreEqual(0, sim.Player.Trade.Theirs.Count);
            sim.Player.TradeAccept();
            Assert.AreEqual(500, ai.Inv.Count("coins"));
            Assert.AreEqual(0, h.Inv.Count("coins"));
        }

        [Test]
        public void TheySellYouWhatTheyCanSpareForCoins()
        {
            var (sim, h, ai) = Setup();
            var spare = sim.Db.Items.Values.First(d => d.Tradeable && !d.QuestItem && d.Category != "tool" && d.ToolType == null && d.Heal <= 0
                                                       && d.Category != "rune" && sim.Director.Market.UseFor(ai, d.Id, out _) == null && d.Id != "coins");
            ai.Inv.Add(sim.Db, spare.Id, 1);
            h.Inv.Add(sim.Db, "coins", 1_000_000);
            Assert.IsTrue(sim.Player.RequestTrade(ai.Id));
            sim.Player.TradeOffer("coins", sim.Exchange.Guide(spare.Id) * 2);
            Wait(sim);
            var t = sim.Player.Trade;
            Assert.AreEqual(spare.Id, t.Theirs.Single().Id, t.Status);
        }

        [Test]
        public void OnlyNearbyAndNotIronmen()
        {
            var (sim, h, ai) = Setup();
            ai.Location = sim.Db.Locations[h.Location].Links.First();
            Assert.IsFalse(sim.Player.RequestTrade(ai.Id));
            ai.Location = h.Location;
            h.Ironman = true;
            Assert.IsFalse(sim.Player.RequestTrade(ai.Id));
            StringAssert.Contains("Ironmen", sim.Player.Message);
            h.Ironman = false;
            Assert.IsTrue(sim.Player.RequestTrade(ai.Id));
            ai.Location = sim.Db.Locations[h.Location].Links.First();   // they walk off: it's cancelled
            sim.AdvanceTicks(1);
            Assert.IsFalse(sim.Player.Trade.Open);
        }

        [Test]
        public void ABoredFollowerGoesOffToDoTheirOwnThing()
        {
            var (sim, h, ai) = Setup();
            ai.Bank.Slots.Clear();
            sim.Groups.Join(ai, sim.Groups.CreateParty(h));
            // you stand about doing nothing they can join: they find something of their own, or in the end head off
            bool ownThing = false;
            for (int i = 0; i < 20; i++)
            {
                h.Action = new ActionState();
                sim.Brain.Decide(ai);
                if (ai.PartyId == 0) break;
                if (ai.Action.Kind != ActionKind.Socialize && ai.Action.Kind != ActionKind.None) { ownThing = true; break; }
                sim.AdvanceTicks(Simulation.TicksPerMinute);
            }
            Assert.IsTrue(ownThing || ai.PartyId == 0, "they don't stand around forever: " + ai.PlanText);
        }
    }
}
