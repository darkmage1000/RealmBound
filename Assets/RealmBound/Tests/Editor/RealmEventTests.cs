using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Realm events run on a clock, score everyone by the same rule, and the winner spins a wheel whose slot sizes set the odds and the rarity.</summary>
    public class RealmEventTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        [Test]
        public void TheWheelHasEverySlotSizeAndSmallerSlotsAreRarer()
        {
            var db = Db();
            var w = db.Wheels["festival_wheel"];
            Assert.Greater(w.Slots.Count(s => s.Size == WheelSize.Big), 0);
            Assert.Greater(w.Slots.Count(s => s.Size == WheelSize.Medium), 0);
            Assert.Greater(w.Slots.Count(s => s.Size == WheelSize.Small), 0);
            Assert.AreEqual(1, w.Slots.Count(s => s.Size == WheelSize.Tiny), "one very small slot");
            foreach (var s in w.Slots)
            {
                Assert.IsNotNull(db.Item(s.Item), s.Item);
                Assert.AreEqual("cosmetic", db.Item(s.Item).Category);
                Assert.AreEqual(s.Size, db.Rarity(s.Item), "rarity comes from the slot it sits in");
            }
            Assert.AreEqual("Legendary", ContentDb.RarityName(db.Rarity(w.Slots.First(s => s.Size == WheelSize.Tiny).Item).Value));

            var sim = WorldFactory.Create(db, 5, 10, 0);
            var hits = new int[w.Slots.Count];
            for (int i = 0; i < 40000; i++) hits[sim.Events.RollSlot(w)]++;
            float Per(WheelSize z) => (float)Enumerable.Range(0, w.Slots.Count).Where(i => w.Slots[i].Size == z).Average(i => hits[i]);
            Assert.Greater(Per(WheelSize.Big), Per(WheelSize.Medium));
            Assert.Greater(Per(WheelSize.Medium), Per(WheelSize.Small));
            Assert.Greater(Per(WheelSize.Small), Per(WheelSize.Tiny));
            Assert.Greater(Per(WheelSize.Tiny), 0, "the very small slot still comes up");
        }

        [Test]
        public void EveryoneScoresByTheSameRuleAndTheWinnerSpinsForAPrize()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 9, 30, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true; h.World = 1;
            var rival = sim.State.Adventurers.First(a => !a.IsHuman);
            var away = sim.State.Adventurers.First(a => !a.IsHuman && a != rival);
            rival.World = 1; away.World = 2;
            var ev = db.Events.First(e => e.Skill == "fishing");
            var run = sim.Events.Start(ev, 1);
            sim.AddXp(h, "fishing", 600000);
            sim.AddXp(rival, "fishing", 300);
            sim.AddXp(away, "fishing", 5000);      // another world: doesn't count here
            sim.AddXp(rival, "mining", 5000);      // another skill: doesn't count
            Assert.AreEqual(600000, sim.Events.Score(run, h.Id));
            Assert.AreEqual(300, sim.Events.Score(run, rival.Id));
            Assert.AreEqual(0, sim.Events.Score(run, away.Id));
            Assert.AreEqual(1, sim.Events.Rank(run, h.Id));

            sim.AdvanceTicks(run.EndTick - sim.Tick + Simulation.TicksPerMinute);
            Assert.IsTrue(run.Over);
            Assert.AreEqual(h.Id, run.Winner);
            Assert.IsNotNull(run.Prize);
            Assert.IsNotNull(h.Spin, "the player gets to watch the spin");
            Assert.AreEqual(run.Prize, h.Spin.Item);
            Assert.AreEqual(run.Prize, db.Wheels[ev.Wheel].Slots[h.Spin.Slot].Item, "the wheel shows the slot that was rolled");
            Assert.IsTrue(h.Inv.Has(run.Prize) || h.Bank.Has(run.Prize));
            Assert.IsTrue(h.CollectionLog.Contains(run.Prize));
        }

        [Test]
        public void PrizesAreTradedBetweenPlayersOnlyAndPricedByRarity()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 5, 10, 0);
            var w = db.Wheels["festival_wheel"];
            int Val(WheelSize z) => w.Slots.Where(s => s.Size == z).Max(s => db.Item(s.Item).Value);
            int Min(WheelSize z) => w.Slots.Where(s => s.Size == z).Min(s => db.Item(s.Item).Value);
            Assert.Less(Val(WheelSize.Big), Min(WheelSize.Medium));
            Assert.Less(Val(WheelSize.Medium), Min(WheelSize.Small));
            Assert.Less(Val(WheelSize.Small), Min(WheelSize.Tiny));
            var alch = db.UtilityList.Last(s => s.Kind == "alchemy");
            foreach (var s in w.Slots)
            {
                Assert.IsTrue(db.Item(s.Item).Tradeable, s.Item);
                Assert.IsFalse(sim.Shops.WillBuy(sim.Shops.GeneralStore(), s.Item), "no shop buys a prize: " + s.Item);
                Assert.AreEqual(0, GameRules.AlchemyCoins(db, alch, s.Item), "alchemy can't turn a prize into coins");
            }
        }

        [Test]
        public void ShopsBuyOnlyCraftedGoodsAndForATenthOfTheirWorth()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 5, 10, 0);
            var gs = sim.Shops.GeneralStore();
            foreach (var raw in new[] { "copper_ore", "logs", "bones" })
                if (db.Items.ContainsKey(raw)) Assert.IsFalse(sim.Shops.WillBuy(gs, raw), raw + " is raw: Tradehall only");
            Assert.IsTrue(sim.Shops.WillBuy(gs, "bronze_bar"), "a bar is made, so the shop takes it");
            Assert.LessOrEqual(sim.Shops.BuyPrice(gs, "bronze_bar"), (int)(db.Item("bronze_bar").Value * 0.1f) + 0);
        }

        [Test]
        public void AnAdventurerWithOreInTheBankWantsToSmeltIt()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 5, 10, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            a.Inv.Slots.Clear(); a.Bank.Slots.Clear();
            Assert.IsFalse(sim.Brain.HaulWork(a).Any(h => h.skill == SkillIds.Smithing), "nothing to smelt yet");
            a.Bank.Add(db, "copper_ore", 200); a.Bank.Add(db, "tin_ore", 200);
            var smith = sim.Brain.HaulWork(a).FirstOrDefault(h => h.skill == SkillIds.Smithing);
            Assert.IsNotNull(smith.act, "a load of copper and tin is a smithing session");
            Assert.GreaterOrEqual(smith.crafts, 24);
        }

        [Test]
        public void EventsStartOnTheirScheduleAndNobodyWinsWithoutScoring()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 11, 20, 0);
            var next = sim.Events.Upcoming(1, 1).First();
            Assert.LessOrEqual(next.tick - sim.Tick, Simulation.TicksPerHour + Simulation.TicksPerMinute, "something starts on World 1 every hour");
            sim.AdvanceTicks(next.tick - sim.Tick + Simulation.TicksPerMinute);
            var run = sim.Events.Running(1).FirstOrDefault(r => r.Event == next.ev.Id);
            Assert.IsNotNull(run, next.ev.Name + " started on time");
            run.Scores.Clear();
            sim.AdvanceTicks(run.EndTick - sim.Tick + Simulation.TicksPerMinute);
            Assert.IsTrue(run.Over);
            if (run.Scores.Values.DefaultIfEmpty(0).Max() < next.ev.MinScore) Assert.AreEqual(-1, run.Winner);
            foreach (var id in run.Entrants) Assert.AreNotEqual("in the " + next.ev.Name, sim.ById[id].Current?.Reason, "entrants go back to their own plans");
        }
    }
}
