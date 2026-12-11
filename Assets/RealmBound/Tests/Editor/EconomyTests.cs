using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Economy;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Coins flow between players: shops don't print money for junk, and gear that supplies runes makes Magic affordable.</summary>
    public class EconomyTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h) World()
        {
            var sim = WorldFactory.Create(Db(), 41, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            return (sim, h);
        }

        [Test]
        public void ShopsPayNothingForCheapOrGluttedGoods()
        {
            var (sim, h) = World();
            var store = sim.Shops.GeneralStore();
            h.Location = store.Location;
            h.Inv.Add(sim.Db, "arrow_shaft", 500);
            long coins = h.Coins;
            Assert.AreEqual(0, sim.Shops.BuyPrice(store, "arrow_shaft"), "a 1-coin item is worth nothing to a shopkeeper");
            Assert.AreEqual(0, sim.Player.Sell(store.Id, "arrow_shaft", 500));
            Assert.AreEqual(coins, h.Coins, "no coins are created");
            Assert.AreEqual(500, h.Inv.Count("arrow_shaft"));

            // a valuable item sells, but the price falls to nothing as the shop fills up
            h.Inv.Add(sim.Db, "iron_ore", 20);
            int first = sim.Shops.BuyPrice(store, "iron_ore");
            Assert.Greater(first, 0);
            sim.Player.Sell(store.Id, "iron_ore", 20);
            Assert.Less(sim.Shops.BuyPrice(store, "iron_ore"), first);
        }

        [Test]
        public void ElementalStaffMakesOneRuneSpellsFree()
        {
            var (sim, h) = World();
            var gust = sim.Db.Spells["gust"];
            Assert.AreEqual(1, gust.Runes.Count);
            Assert.IsFalse(GameRules.HasRunesFor(sim.Db, h, gust, 1), "no runes, no staff");
            h.Inv.Add(sim.Db, "staff_of_air", 1);
            Assert.IsTrue(GameRules.Equip(sim, h, "staff_of_air"));
            Assert.IsTrue(GameRules.HasRunesFor(sim.Db, h, gust, 1000), "the staff supplies every air rune");
            Assert.AreEqual(0, GameRules.RuneCostPerCast(sim.Db, h, gust, _ => 5));
            Assert.AreEqual(gust.Id, GameRules.BestSpell(sim.Db, h, true).Id);
        }

        [Test]
        public void TomesAndStaffsCombine()
        {
            var (sim, h) = World();
            h.Skills.Xp["magic"] = XpTable.XpForLevel(20);
            h.Inv.Add(sim.Db, "staff_of_air", 1); h.Inv.Add(sim.Db, "tome_of_tides", 1);
            GameRules.Equip(sim, h, "staff_of_air"); GameRules.Equip(sim, h, "tome_of_tides");
            var provided = GameRules.ProvidedRunes(sim.Db, h);
            Assert.IsTrue(provided.Contains("air_rune") && provided.Contains("water_rune"));
            var waterBolt = sim.Db.Spells["water_bolt"];   // water + air + mind: only the mind rune is paid for
            Assert.AreEqual(1 * 7, GameRules.RuneCostPerCast(sim.Db, h, waterBolt, _ => 7));
        }

        [Test]
        public void PickaxesAndStarterDaggerKeepAMagesStyle()
        {
            var (sim, h) = World();
            h.PreferredStyle = CombatStyle.Magic;
            h.Inv.Add(sim.Db, "bronze_pickaxe", 1);
            GameRules.Equip(sim, h, "bronze_pickaxe");
            Assert.AreEqual(CombatStyle.Magic, h.PreferredStyle, "gathering tools don't change how you fight");
            var counts = sim.State.Adventurers.Where(a => !a.IsHuman).GroupBy(a => a.PreferredStyle).ToDictionary(g => g.Key, g => g.Count());
            var big = WorldFactory.Create(sim.Db, 9, 300, 0).State.Adventurers.GroupBy(a => a.PreferredStyle).ToDictionary(g => g.Key, g => g.Count());
            Assert.Greater(big.TryGetValue(CombatStyle.Ranged, out var r) ? r : 0, 15, "new worlds have archers");
            Assert.Greater(big.TryGetValue(CombatStyle.Magic, out var m) ? m : 0, 15, "new worlds have mages");
        }

        [Test]
        public void TradehallPricesAreFreeFromOneCoinToTheCoinStackLimit()
        {
            var (sim, h) = World();
            h.Location = sim.Db.ExchangeLocation;
            h.Inv.Slots.Clear();
            h.Inv.Add(sim.Db, "iron_ore", 3);
            int value = sim.Db.Item("iron_ore").Value;
            // 1 coin is the floor, and nothing ties a price to the item's value in either direction
            Assert.IsNotNull(sim.Exchange.Place(h, "iron_ore", false, 1, 1, out var m1), m1);
            Assert.IsNotNull(sim.Exchange.Place(h, "iron_ore", false, 1, value * 1000, out var m2), m2);
            Assert.IsNull(sim.Exchange.Place(h, "iron_ore", false, 1, 0, out _));
            // the only ceiling: an offer's total must fit in one pile of coins
            Assert.IsNull(sim.Exchange.Place(h, "iron_ore", false, 2, int.MaxValue, out var m3));
            StringAssert.Contains("pile of coins", m3);
            // ±5% buttons always move by at least one coin and never below 1
            Assert.AreEqual(95, Exchange.Nudge(100, -1));
            Assert.AreEqual(105, Exchange.Nudge(100, 1));
            Assert.AreEqual(4, Exchange.Nudge(3, 1));
            Assert.AreEqual(1, Exchange.Nudge(1, -1));
            Assert.AreEqual(int.MaxValue, Exchange.Nudge(int.MaxValue, 1));
        }

        static Adventurer Trader(Simulation sim, int i, float patience, float knowledge)
        {
            var a = sim.State.Adventurers.Where(x => !x.IsHuman && !x.Ironman).ElementAt(i);
            a.P.Patience = patience; a.Knowledge = knowledge;
            a.Location = sim.Db.ExchangeLocation;
            return a;
        }

        [Test]
        public void SupplyAndPatienceSetTheAskingPrice()
        {
            var sim = WorldFactory.Create(Db(), 43, 20, 0);
            const string ore = "iron_ore";
            int guide = sim.Exchange.Guide(ore);
            var hasty = Trader(sim, 0, 0.2f, 1f);      // knows the market (no careless slips) but won't wait
            var patient = Trader(sim, 1, 0.9f, 1f);
            Assert.Greater(sim.Exchange.AiAskPrice(hasty, ore), guide, "the only seller names a price above the going rate");

            // ten rivals ask a fifth over the going rate: a seller in a hurry undercuts them, but not below the going rate
            int dear = guide * 6 / 5;
            for (int i = 2; i < 12; i++)
            {
                var r = Trader(sim, i, 0.5f, 0.5f);
                r.Bank.Add(sim.Db, ore, 60);
                Assert.IsNotNull(sim.Exchange.Place(r, ore, false, 50, dear, out var m), m);
            }
            int hastyAsk = sim.Exchange.AiAskPrice(hasty, ore);
            Assert.Less(hastyAsk, dear, "a crowded market gets undercut");
            Assert.GreaterOrEqual(hastyAsk, (int)(guide * 0.96f), "an impatient seller still sells at about the going rate");
            Assert.Greater(sim.Exchange.AiAskPrice(patient, ore), guide, "most sellers ask a bit over the going rate");

            // some rivals dump far below the going rate (the Tradehall itself has no price floor)
            int dump = guide / 3;
            for (int i = 2; i < 5; i++) Assert.IsNotNull(sim.Exchange.Place(sim.State.Adventurers.Where(x => !x.IsHuman && !x.Ironman).ElementAt(i), ore, false, 10, dump, out var m), m);
            Assert.GreaterOrEqual(sim.Exchange.AiAskPrice(patient, ore), guide, "a seller who can wait doesn't chase the dumpers");
            int urgentAsk = sim.Exchange.AiAskPrice(hasty, ore, urgent: true);
            Assert.Less(urgentAsk, guide * 0.97f, "a seller who needs coins now sells under the going rate");
            Assert.Greater(urgentAsk, dump, "but isn't as reckless as the dumpers");
        }

        // A glut sinks the going rate, but sellers who know what ore is worth stop undercutting at their own lowest price
        // (never under what the general store pays), and merchants buy up the dumped stock to sell on at its worth.
        [Test]
        public void SellersStopUndercuttingAndMerchantsBuyTheDumps()
        {
            var sim = WorldFactory.Create(Db(), 47, 20, 0);
            const string ore = "iron_ore";
            int value = sim.Db.Item(ore).Value;
            sim.Exchange.Market(ore).Guide = value / 6.0;   // a long glut has dragged the going rate down
            var dumper = Trader(sim, 0, 0.1f, 0.1f);
            dumper.Bank.Add(sim.Db, ore, 20);
            Assert.IsNotNull(sim.Exchange.Place(dumper, ore, false, 20, 3, out var m0), m0);

            var greedy = Trader(sim, 1, 0.1f, 1f);
            greedy.P.Competitiveness = 1f; greedy.P.Generosity = 0f;
            int ask = sim.Exchange.AiAskPrice(greedy, ore);
            Assert.GreaterOrEqual(ask, (int)(value * 0.85f), "a greedy seller who knows ore keeps close to its worth");
            Assert.GreaterOrEqual(sim.Exchange.AiAskPrice(greedy, ore, urgent: true), (int)(value * 0.65f), "even when short of coins");

            var meek = Trader(sim, 2, 0.1f, 0.3f);
            meek.P.Competitiveness = 0f; meek.P.Generosity = 1f;
            int meekAsk = sim.Exchange.AiAskPrice(meek, ore);
            Assert.Less(meekAsk, ask, "a generous seller lets it go cheaper");
            Assert.GreaterOrEqual(meekAsk, sim.Exchange.Reservation(meek, ore), "but not under their own lowest price");
            Assert.Greater(sim.Exchange.Reservation(meek, ore), (int)(value * sim.Shops.PayRate(sim.Shops.GeneralStore())), "and never under what the store pays");

            var merchant = Trader(sim, 3, 0.7f, 1f);
            merchant.Bank.Add(sim.Db, "coins", 100000);
            merchant.P.RiskTolerance = 1f; merchant.Current = null;
            Merchant.Act(sim, merchant);
            Assert.AreEqual(20, merchant.Bank.Count(ore), "the merchant bought the dumped ore");
            Merchant.Act(sim, merchant);
            var relist = sim.Exchange.OrdersOf(merchant.Id).FirstOrDefault(o => !o.Buy && o.Item == ore);
            Assert.IsNotNull(relist, "and lists it again");
            Assert.Greater(relist.Price, 3, "for more than they paid");
            Assert.GreaterOrEqual(relist.Price, sim.Exchange.FairValue(ore), "at about what it's worth");
        }

        [Test]
        public void BrowsingAiBuysBargainsItWillUse()
        {
            var sim = WorldFactory.Create(Db(), 44, 20, 0);
            var recipe = sim.Db.Recipes.Values.First(r => r.Level == 1 && r.Inputs.Count == 1 && sim.Db.Item(r.Inputs[0].Item).Tradeable
                                                         && !sim.Db.Item(r.Inputs[0].Item).QuestItem);
            string item = recipe.Inputs[0].Item;
            var seller = Trader(sim, 0, 0.5f, 0.5f);
            seller.Bank.Add(sim.Db, item, 100);
            int cheap = System.Math.Max(1, sim.Exchange.Guide(item) / 2);
            Assert.IsNotNull(sim.Exchange.Place(seller, item, false, 100, cheap, out var m), m);
            var buyer = Trader(sim, 1, 0.5f, 0.5f);
            buyer.Likes[recipe.Skill] = 1f;
            buyer.KnownLocations.Add(sim.Db.ExchangeLocation);
            buyer.Bank.Add(sim.Db, "coins", 100000);
            long coinsBefore = buyer.Coins, sellerBefore = seller.Coins;
            sim.Director.Market.ShopAround(buyer);
            int got = buyer.Bank.Count(item);
            Assert.Greater(got, 0, $"someone who trains {recipe.Skill} snaps up cheap {item}");
            Assert.AreEqual(coinsBefore - (long)got * cheap, buyer.Coins, "paid with their own coins at the listed price");
            Assert.Greater(seller.Coins, sellerBefore, "the seller was paid");
        }

        [Test]
        public void ExpensiveBackloggedStockComesWithinReachOfMoreBuyers()
        {
            var sim = WorldFactory.Create(Db(), 43, 20, 0);
            const string item = "iron_ore";
            var exchange = sim.Exchange;
            int value = sim.Db.Item(item).Value;
            exchange.Market(item).Guide = value * 4;
            var seller = Trader(sim, 0, 0.2f, 1f);
            Assert.Greater(exchange.AiAskPrice(seller, item), value * 4, "scarce stock can still command a premium");
            for (int i = 1; i <= 2; i++)
            {
                var rival = Trader(sim, i, 0.5f, 1f); rival.Bank.Add(sim.Db, item, 100);
                exchange.Place(rival, item, false, 100, value * 4, out _);
            }
            int quote = exchange.AiAskPrice(seller, item);
            Assert.Less(quote, value * 4);
            Assert.GreaterOrEqual(quote, exchange.Reservation(seller, item));
        }

        [Test]
        public void RestockQuoteHonorsBudgetStockAndPriceDepth()
        {
            var sim = WorldFactory.Create(Db(), 44, 20, 0);
            const string item = "iron_ore";
            var seller = Trader(sim, 0, 0.5f, 0.5f);
            var buyer = Trader(sim, 1, 0.5f, 0.5f);
            buyer.Bank.Remove("coins", int.MaxValue); buyer.Inv.Remove("coins", int.MaxValue);
            buyer.Bank.Add(sim.Db, "coins", 40);
            seller.Bank.Add(sim.Db, item, 100);
            sim.Exchange.Place(seller, item, false, 2, 3, out _);
            sim.Exchange.Place(seller, item, false, 5, 4, out _);
            sim.Exchange.Place(seller, item, false, 30, 500, out _);
            var market = sim.Director.Market;
            Assert.AreEqual(2, market.ListedRestock(buyer, item, 28, out int price));
            Assert.AreEqual(3, price, "do not raise the bid for a tier that adds no affordable units");
            buyer.Bank.Add(sim.Db, "coins", 10000);
            Assert.AreEqual(7, market.ListedRestock(buyer, item, 28, out price));
            Assert.AreEqual(4, price, "ignore the overpriced remainder of the book");
            buyer.Bank.Add(sim.Db, item, 600);
            Assert.Zero(market.BatchFor(buyer, item), "already stocked");
        }

        [Test]
        public void BankVisitorsRestockOnceAndCountAsDistinctBuyers()
        {
            var sim = WorldFactory.Create(Db(), 44, 20, 0);
            const string item = "iron_ore";
            var seller = Trader(sim, 0, 0.5f, 0.5f); seller.Bank.Add(sim.Db, item, 1000);
            sim.Exchange.Place(seller, item, false, 1000, 1, out _);
            var buyer = Trader(sim, 1, 0.5f, 0.5f);
            buyer.Skills.AddXp("smithing", 100000); buyer.Likes["smithing"] = 1;
            buyer.Bank.Add(sim.Db, "coins", 10000);
            var watch = sim.Director.Market;
            buyer.Ironman = true; watch.BrowseOnBankVisit(buyer);
            Assert.AreEqual(0, buyer.NextBankBrowseTick);
            buyer.Ironman = false;
            var hall = buyer.Location; buyer.Location = sim.Db.Locations.Values.First(l => !l.Exchange).Id;
            watch.BrowseOnBankVisit(buyer); Assert.AreEqual(0, buyer.NextBankBrowseTick);
            buyer.Location = hall; watch.BrowseOnBankVisit(buyer);
            Assert.AreEqual(1, sim.State.EconomyToday.TradehallBuyers);
            int held = buyer.Bank.Count(item);
            Assert.Greater(held, 0);
            buyer.Bank.Remove(item, held); watch.BrowseOnBankVisit(buyer);
            Assert.AreEqual(0, buyer.Bank.Count(item), "a second visit cannot immediately spend again");
            sim.Exchange.Place(buyer, item, true, 1, 1, out _);
            Assert.AreEqual(1, sim.State.EconomyToday.TradehallBuyers, "two fills by one buyer");
            sim.Exchange.Place(Trader(sim, 2, 0.5f, 0.5f), item, true, 1, 1, out _);
            Assert.AreEqual(2, sim.State.EconomyToday.TradehallBuyers);
        }

        [Test]
        public void MerchantsSnapUpCarelessListings()
        {
            var sim = WorldFactory.Create(Db(), 45, 20, 0);
            const string ore = "iron_ore";
            int guide = sim.Exchange.Guide(ore);
            var careless = Trader(sim, 0, 0.1f, 0f);
            careless.Bank.Add(sim.Db, ore, 40);
            Assert.IsNotNull(sim.Exchange.Place(careless, ore, false, 40, guide / 3, out var m), m);
            var merchant = Trader(sim, 1, 0.8f, 0.9f);
            merchant.Bank.Add(sim.Db, "coins", 50000);
            Merchant.Act(sim, merchant);
            Assert.AreEqual(40, merchant.Bank.Count(ore), "a merchant buys stock listed far under its worth");
        }

        [Test]
        public void AiWontGatherWhereMonstersWouldKillThem()
        {
            var sim = WorldFactory.Create(Db(), 46, 20, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            a.Skills.Xp["divination"] = XpTable.XpForLevel(45);       // glowing wisps grow in Blackfen, among the bog lurkers
            a.Knowledge = 1f; a.P.RiskTolerance = 0.5f;
            foreach (var l in sim.Db.LocationList) a.KnownLocations.Add(l.Id);
            Assert.IsNotNull(GameRules.Ambusher(sim.Db, a, "blackfen"), "bog lurkers set on a low-level adventurer");
            for (int i = 0; i < 20; i++)
            {
                var m = sim.Brain.ChooseTrainingMethod(a, "divination", new System.Collections.Generic.List<string>());
                Assert.IsNotNull(m);
                Assert.AreNotEqual("blackfen", m.Location, "a weak diviner trains somewhere the bog lurkers won't kill them");
            }
        }

        [Test]
        public void RawMaterialsHaveSeveralUses()
        {
            var db = Db();
            // recipes that use it, plus recipes that use what those make (ore -> bar -> parts)
            int Uses(string item, int depth) => !db.RecipesUsing.TryGetValue(item, out var rs) ? 0
                : rs.Count + (depth > 0 ? rs.SelectMany(r => r.Outputs).Select(o => o.Item).Distinct().Sum(o => Uses(o, depth - 1)) : 0);
            foreach (var raw in new[] { "copper_ore", "tin_ore", "iron_ore", "coal", "feather", "bones", "pale_energy", "flickering_energy", "glowing_energy", "radiant_energy" })
                Assert.GreaterOrEqual(Uses(raw, 2), 4, raw + " needs more uses");
            // nothing the workshop makes is a dead end: it's eaten, or built or crafted into something else
            foreach (var id in new[] { "bronze_wire", "bronze_rivets", "iron_rivets", "iron_chain", "steel_chain", "headless_arrow", "bone_broth" })
                Assert.IsTrue(db.RecipesUsing.ContainsKey(id) || db.Item(id).Heal > 0, id + " has no use");
            // arrows now take headless arrows (shafts + feathers) and arrowheads
            var arrows = db.RecipesProducing["bronze_arrows"].Single();
            CollectionAssert.AreEquivalent(new[] { "headless_arrow", "bronze_arrowheads" }, arrows.Inputs.Select(i => i.Item));
        }

        [Test]
        public void TradehallIsOneMarketAcrossAllWorlds()
        {
            var (sim, h) = World();
            h.World = 1;
            h.Location = sim.Db.ExchangeLocation;
            var seller = sim.State.Adventurers.First(x => !x.IsHuman && !x.Ironman);
            seller.World = 2;
            seller.Location = sim.Db.ExchangeLocation;
            seller.Inv.Add(sim.Db, "iron_ore", 5);
            Assert.IsNotNull(sim.Exchange.Place(seller, "iron_ore", false, 5, 7, out var m1), m1);
            h.Inv.Add(sim.Db, "coins", 100);
            var buy = sim.Exchange.Place(h, "iron_ore", true, 5, 7, out var m2);
            Assert.IsNotNull(buy, m2);
            Assert.AreEqual(5, buy.Filled, "a seller on world 2 fills a buyer on world 1");
        }

        [Test]
        public void QuiversRecoverArrowsAndDontStack()
        {
            var (sim, h) = World();
            Assert.AreEqual(GameRules.BaseArrowPickupPct / 100f, GameRules.AmmoRecoverChance(sim.Db, h), 0.001f, "everyone picks some arrows back up");
            h.Skills.Xp["ranged"] = XpTable.XpForLevel(50);
            h.Inv.Add(sim.Db, "lynx_quiver", 1);
            Assert.IsTrue(GameRules.Equip(sim, h, "lynx_quiver"));
            Assert.AreEqual(0.75f, GameRules.AmmoRecoverChance(sim.Db, h), 0.001f);
        }

        static int ArrowsUsed(bool quiver)
        {
            var (sim, h) = World();
            foreach (var s in new[] { "ranged", "constitution", "defense" }) h.Skills.Xp[s] = XpTable.XpForLevel(50);
            h.Hitpoints = h.MaxHp;
            h.Inv.Remove("bronze_arrows", h.Inv.Count("bronze_arrows"));   // count only the 400 below, not the starter arrows
            foreach (var id in new[] { "maple_shortbow", "bronze_arrows" }) h.Inv.Add(sim.Db, id, id == "bronze_arrows" ? 400 : 1);
            GameRules.Equip(sim, h, "maple_shortbow"); GameRules.Equip(sim, h, "bronze_arrows");
            if (quiver) { h.Inv.Add(sim.Db, "lynx_quiver", 1); GameRules.Equip(sim, h, "lynx_quiver"); }
            var loc = sim.Db.Locations["haverley_fields"];
            h.Location = loc.Id;
            var mp = loc.Monsters.First(m => m.Monster == "cow");
            for (int k = 0; k < 40; k++)
            {
                if (!sim.Player.StartFight(loc.Id, mp.Monster, k % mp.Count)) { for (int i = 0; i < 30; i++) sim.StepTick(); continue; }
                for (int i = 0; i < 300 && sim.Player.Busy; i++) sim.StepTick();
            }
            return 400 - h.Gear.AmmoQty;
        }

        [Test]
        public void ALynxQuiverSavesMostArrows()
        {
            int without = ArrowsUsed(false), with = ArrowsUsed(true);
            Assert.Greater(without, 25, "the archer actually fought (30% of arrows are picked back up even without a quiver)");
            Assert.Less(with, without * 0.5f, $"used {with} arrows with the quiver vs {without} without");
        }

        [Test]
        public void WaystonesChargeAFeeThatLeavesTheRealm()
        {
            var (sim, h) = World();
            h.Location = "chapel_of_dawn";
            int fee = GameRules.WaystoneFee(sim.Db, "chapel_of_dawn", "cragmoor_outpost");
            Assert.Greater(fee, 100, "a long journey is not cheap");
            h.Inv.Remove("coins", h.Inv.Count("coins")); h.Bank.Remove("coins", h.Bank.Count("coins"));
            Assert.IsFalse(sim.Player.Teleport("cragmoor_outpost"), "no coins, no journey");
            Assert.AreEqual("chapel_of_dawn", h.Location);
            h.Inv.Add(sim.Db, "coins", fee + 10);
            long destroyedBefore = sim.State.EconomyToday.CoinsDestroyed;
            Assert.IsTrue(sim.Player.Teleport("cragmoor_outpost"), sim.Player.Message);
            Assert.AreEqual("cragmoor_outpost", h.Location);
            Assert.AreEqual(10, h.Coins);
            Assert.AreEqual(destroyedBefore + fee, sim.State.EconomyToday.CoinsDestroyed);
            Assert.IsFalse(sim.Player.Teleport("haverley_fields"), "only between waystones");
        }

        [Test]
        public void AiUsesWaystonesAndThievesGetFined()
        {
            var sim = WorldFactory.Create(Db(), 77, 300, 0);
            // only adventurers with coins to spare pay for waystones; give this test world some so it doesn't hinge on a lucky economy
            foreach (var x in sim.State.Adventurers) x.Bank.Add(sim.Db, "coins", 3000);
            sim.AdvanceTicks(Simulation.TicksPerDay * 3);
            var days = sim.State.EconomyHistory.Concat(new[] { sim.State.EconomyToday }).ToList();
            long Sink(string k) => days.Where(d => d.CoinSinks != null).Sum(d => d.CoinSinks.TryGetValue(k, out var v) ? v : 0);
            Assert.Greater(Sink("waystone fees"), 0, "AI adventurers pay for waystones on long trips");
            Assert.Greater(Sink("pickpocket fines"), 0, "thieves get caught sometimes");
        }

        [Test]
        public void EveryRuneProviderPowersAOneRuneSpell()
        {
            var db = Db();
            var oneRune = db.SpellList.Where(s => s.Runes.Count == 1).Select(s => s.Runes[0].Item).ToHashSet();
            foreach (var d in db.Items.Values.Where(d => !string.IsNullOrEmpty(d.ProvidesRune)))
                Assert.IsTrue(oneRune.Contains(d.ProvidesRune), $"{d.Name} supplies {d.ProvidesRune} but no one-rune spell uses it");
        }
    }
}
