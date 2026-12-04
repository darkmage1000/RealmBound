using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Economy
{
    /// <summary>
    /// The Tradehall: a central order book shared by the standard worlds. Escrow on placement, price-time matching,
    /// trades settle at the resting order's price, 2% seller tax is destroyed. Prices emerge only from these trades.
    /// </summary>
    public class Exchange
    {
        readonly Simulation _s;
        public const int MaxOrdersPerAgent = 8;
        readonly Dictionary<string, List<MarketOrder>> _byItem = new Dictionary<string, List<MarketOrder>>();
        readonly Dictionary<int, List<MarketOrder>> _byOwner = new Dictionary<int, List<MarketOrder>>();
        static readonly List<MarketOrder> Empty = new List<MarketOrder>();

        public Exchange(Simulation s)
        {
            _s = s;
            foreach (var o in s.State.Orders) Index(o);
        }

        void Index(MarketOrder o)
        {
            if (!_byItem.TryGetValue(o.Item, out var l)) _byItem[o.Item] = l = new List<MarketOrder>();
            l.Add(o);
            if (!_byOwner.TryGetValue(o.Owner, out var l2)) _byOwner[o.Owner] = l2 = new List<MarketOrder>();
            l2.Add(o);
        }

        void Remove(MarketOrder o)
        {
            _s.State.Orders.Remove(o);
            if (_byItem.TryGetValue(o.Item, out var l)) l.Remove(o);
            if (_byOwner.TryGetValue(o.Owner, out var l2)) l2.Remove(o);
        }

        public const int MinPrice = 1;
        public const long MaxOfferTotal = int.MaxValue;   // the biggest coin stack
        /// <summary>Price buttons nudge by 5% (always at least 1 coin), clamped to the legal range.</summary>
        public static int Nudge(int price, int dir) =>
            (int)Math.Max(MinPrice, Math.Min(int.MaxValue, dir < 0 ? Math.Min(price - 1L, (long)Math.Round(price * 0.95)) : Math.Max(price + 1L, (long)Math.Round(price * 1.05))));

        public MarketItemState Market(string item)
        {
            if (!_s.State.Market.TryGetValue(item, out var m))
                _s.State.Market[item] = m = new MarketItemState { Guide = Math.Max(1, _s.Db.Item(item)?.Value ?? 1) };
            return m;
        }

        public int Guide(string item) => Math.Max(1, (int)Math.Round(Market(item).Guide));

        public IEnumerable<MarketOrder> OrdersFor(string item, bool buy) => (_byItem.TryGetValue(item, out var l) ? l : Empty).Where(o => o.Buy == buy && o.Remaining > 0);
        public MarketOrder BestAsk(string item) => OrdersFor(item, false).OrderBy(o => o.Price).ThenBy(o => o.Tick).FirstOrDefault();
        public MarketOrder BestBid(string item) => OrdersFor(item, true).OrderByDescending(o => o.Price).ThenBy(o => o.Tick).FirstOrDefault();
        /// <summary>Units offered at or below the price, not counting the asker's own listings (nobody can buy from themselves).</summary>
        public int AskQtyAtOrBelow(string item, int price, int exceptOwner = -1) => OrdersFor(item, false).Where(o => o.Price <= price && o.Owner != exceptOwner).Sum(o => o.Remaining);
        public IEnumerable<MarketOrder> OrdersOf(int owner) => (_byOwner.TryGetValue(owner, out var l) ? l : Empty).Where(o => o.Remaining > 0);
        public bool HasAnyOrders(string item) => _byItem.TryGetValue(item, out var l) && l.Count > 0;

        public bool AtExchange(Adventurer a) => a.Location != null && _s.Db.Locations[a.Location].Exchange;

        /// <summary>Places an order with escrow. Items/coins come from inventory then bank (the Tradehall has bank access).</summary>
        public MarketOrder Place(Adventurer a, string item, bool buy, int qty, int price, out string msg)
        {
            msg = null;
            var d = _s.Db.Item(item);
            if (d == null || !d.Tradeable || d.QuestItem || item == "coins") { msg = "That can't be traded on the Tradehall."; return null; }
            if (a.Ironman) { msg = "Ironmen stand alone: no Tradehall trading."; return null; }
            if (!AtExchange(a)) { msg = "You need to be at the Tradehall."; return null; }
            // Tradehall rules: any price from 1 coin up, no limits tied to an item's value, no forced or guide-locked prices;
            // the only ceiling is the biggest pile of coins that can exist (an offer's total must fit in one coin stack)
            if (qty <= 0 || price < MinPrice) { msg = "Invalid quantity or price."; return null; }
            if ((long)qty * price > MaxOfferTotal) { msg = $"That offer is worth more than {MaxOfferTotal:N0} coins, the most one pile of coins can hold."; return null; }
            if (OrdersOf(a.Id).Count() >= MaxOrdersPerAgent)
            {
                // AI players free up their stalest slot, like a real player would
                var oldest = a.IsHuman ? null : OrdersOf(a.Id).OrderBy(x => x.Buy ? 1 : 0).ThenBy(x => x.Tick).FirstOrDefault();
                if (oldest == null) { msg = "All your Tradehall slots are in use."; return null; }
                Cancel(oldest);
            }
            if (buy)
            {
                long cost = (long)qty * price;
                if (!_s.PayCoins(a, cost, true)) { msg = "You don't have enough coins."; return null; }
            }
            else
            {
                int have = a.Inv.Count(item) + a.Bank.Count(item);
                if (have < qty) { msg = "You don't have that many."; return null; }
                int fromInv = a.Inv.Remove(item, qty);
                a.Bank.Remove(item, qty - fromInv);
            }
            var o = new MarketOrder
            {
                Id = _s.State.NextOrderId++, Owner = a.Id, Item = item, Buy = buy, Qty = qty, Price = price, Tick = _s.Tick,
                ExpiresTick = _s.Tick + (a.IsHuman ? Simulation.TicksPerDay * 14 : Simulation.TicksPerDay * 2)
            };
            _s.State.Orders.Add(o);
            Index(o);
            _s.Publish(new SimEvent { Type = SimEventType.OrderPlaced, Actor = a.Id, Item = item, Qty = qty, Value = price, Text = buy ? "buy" : "sell", World = a.World });
            Match(o);
            return o;
        }

        void Match(MarketOrder o)
        {
            while (o.Remaining > 0)
            {
                var other = o.Buy
                    ? OrdersFor(o.Item, false).Where(x => x.Price <= o.Price && x.Owner != o.Owner).OrderBy(x => x.Price).ThenBy(x => x.Tick).FirstOrDefault()
                    : OrdersFor(o.Item, true).Where(x => x.Price >= o.Price && x.Owner != o.Owner).OrderByDescending(x => x.Price).ThenBy(x => x.Tick).FirstOrDefault();
                if (other == null) break;
                int qty = Math.Min(o.Remaining, other.Remaining);
                int price = other.Price; // resting order's price
                var buyOrder = o.Buy ? o : other;
                var sellOrder = o.Buy ? other : o;
                Settle(buyOrder, sellOrder, qty, price);
                if (other.Remaining <= 0) Remove(other);
            }
            if (o.Remaining <= 0) Remove(o);
        }

        void Settle(MarketOrder buy, MarketOrder sell, int qty, int price)
        {
            buy.Filled += qty; sell.Filled += qty;
            var buyer = _s.ById[buy.Owner]; var seller = _s.ById[sell.Owner];
            buyer.Bank.Add(_s.Db, buy.Item, qty);
            buyer.CollectionLog.Add(buy.Item);
            long refund = (long)(buy.Price - price) * qty;
            if (refund > 0) buyer.Bank.Add(_s.Db, "coins", (int)refund);
            long gross = (long)price * qty;
            long tax = gross * GameRules.ExchangeTaxPercent / 100;
            _s.ReceiveCoins(seller, gross - tax, true);
            _s.CoinsDestroyed(tax, "Tradehall tax");
            var m = Market(buy.Item);
            double alpha = Math.Min(0.5, 0.04 * Math.Sqrt(qty));
            m.Guide = m.Guide * (1 - alpha) + price * alpha;
            m.VolumeToday += qty; m.ValueToday += gross; m.TotalVolume += qty; m.LastTradeTick = _s.Tick;
            m.LowToday = Math.Min(m.LowToday, price); m.HighToday = Math.Max(m.HighToday, price);
            _s.State.EconomyToday.ExchangeVolume += qty; _s.State.EconomyToday.ExchangeValue += gross;
            _s.State.RecentTrades.Add(new TradeRecord { Tick = _s.Tick, Item = buy.Item, Qty = qty, Price = price, Buyer = buyer.Id, Seller = seller.Id });
            if (_s.State.RecentTrades.Count > 600) _s.State.RecentTrades.RemoveRange(0, 100);
            _s.Publish(new SimEvent { Type = SimEventType.TradeCompleted, Actor = buyer.Id, Other = seller.Id, Item = buy.Item, Qty = qty, Value = price, World = buyer.World });
        }

        public bool Cancel(MarketOrder o)
        {
            if (o == null || o.Remaining <= 0) return false;
            var a = _s.ById[o.Owner];
            if (o.Buy) a.Bank.Add(_s.Db, "coins", (int)Math.Min(int.MaxValue, (long)o.Remaining * o.Price));
            else a.Bank.Add(_s.Db, o.Item, o.Remaining);
            o.Qty = o.Filled;
            Remove(o);
            return true;
        }

        public void Housekeeping()
        {
            foreach (var o in _s.State.Orders.Where(x => x.ExpiresTick <= _s.Tick).ToList()) Cancel(o);
        }

        public void RollDay()
        {
            int day = _s.Day - 1;
            foreach (var kv in _s.State.Market)
            {
                var m = kv.Value;
                if (m.VolumeToday > 0)
                {
                    int avg = (int)(m.ValueToday / m.VolumeToday);
                    var prev = m.History.Skip(Math.Max(0, m.History.Count - 7)).ToList();
                    if (prev.Count >= 3 && m.VolumeToday >= 15)
                    {
                        double base7 = prev.Average(p => p.Avg);
                        if (avg > base7 * 1.25) _s.Publish(new SimEvent { Type = SimEventType.PriceSpike, Item = kv.Key, Value = avg, Level = (int)(100 * (avg / base7 - 1)) });
                        else if (avg < base7 * 0.78) _s.Publish(new SimEvent { Type = SimEventType.PriceCrash, Item = kv.Key, Value = avg, Level = (int)(100 * (1 - avg / base7)) });
                    }
                    m.History.Add(new PricePoint { Day = day, Avg = avg, Low = m.LowToday, High = m.HighToday, Volume = m.VolumeToday });
                    if (m.History.Count > 180) m.History.RemoveAt(0);
                }
                m.VolumeToday = 0; m.ValueToday = 0; m.LowToday = int.MaxValue; m.HighToday = 0;
            }
        }

        // ---------------- AI exchange behaviour ----------------
        public long StepAgent(Adventurer a, out StepResult r)
        {
            var act = a.Action;
            r = StepResult.Continue;
            if (!AtExchange(a)) { r = StepResult.Failed; a.Fail(_s.Tick, "exchange: not at the Tradehall"); return 1; }
            if (act.Target == "merchant")
            {
                Merchant.Act(_s, a);
                r = StepResult.Completed;
                return 150 + _s.Rng.Range(0, 200);
            }
            if (act.Target == "sell")
            {
                foreach (var pair in act.Item.Split(';'))
                {
                    if (pair.Length == 0) continue;
                    var p = pair.Split(':');
                    int qty = int.Parse(p[1]), price = int.Parse(p[2]);
                    Place(a, p[0], false, qty, price, out _);
                }
                r = StepResult.Completed;
                return 20;
            }
            // buy and wait
            var existing = _s.State.Orders.FirstOrDefault(o => o.Id == act.NodeIndex);
            if (act.NodeIndex <= 0 || (existing == null && act.Done == 0 && act.Fails == 0 && act.StartTick == 0))
            {
                act.StartTick = _s.Tick;
                var o = Place(a, act.Item, true, act.Count, act.Price, out var msg);
                if (o == null) { r = StepResult.Failed; a.Fail(_s.Tick, "buy " + act.Item + ": " + msg); return 1; }
                act.NodeIndex = o.Id;
                if (o.Remaining <= 0) { r = StepResult.Completed; return 5; }
                return 40;
            }
            if (existing == null) { r = StepResult.Completed; return 5; } // fully filled & removed
            long patience = (long)(400 + 2600 * a.P.Patience);
            if (_s.Tick - act.StartTick > patience)
            {
                if (act.Fails < 3 && a.P.Spending > 0.2f)
                {
                    int newPrice = (int)Math.Ceiling(existing.Price * (1.08 + 0.1 * (1 - a.P.Patience)));
                    int remaining = existing.Remaining;
                    Cancel(existing);
                    act.Fails++;
                    act.StartTick = _s.Tick;
                    act.Price = newPrice;
                    var o = Place(a, act.Item, true, remaining, newPrice, out var msg);
                    if (o == null) { r = act.Done > 0 ? StepResult.Completed : StepResult.Failed; return 1; }
                    act.NodeIndex = o.Id;
                    a.Log(_s.Tick, $"Raised bid for {_s.Db.ItemName(act.Item)} to {newPrice}");
                    return 40;
                }
                Cancel(existing);
                r = existing.Filled > 0 ? StepResult.Completed : StepResult.Failed;
                if (r == StepResult.Failed) a.Fail(_s.Tick, $"Nobody sold {_s.Db.ItemName(act.Item)} at {existing.Price}");
                return 5;
            }
            return 60;
        }
    }
}
