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

        /// <summary>Diagnostics (not saved): trades by where they settled against the guide price, weighted by quantity.</summary>
        public long TradedUnder, TradedNear, TradedOver;
        public double PriceVsGuide, PriceVsGuideQty;
        public long ListedAtFloor, ListedCareless, ListedUrgent, ListedHurried, ListedPatient, ListedAlone, UnderFromBids, UnderFromAsks;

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

        /// <summary>Units traded today plus on the last trading day, if that was yesterday: how much a bid could expect to fill soon.</summary>
        public long RecentVolume(string item)
        {
            var m = Market(item);
            int yesterday = _s.Day - 1;   // the day just closed is filed under Day - 1
            var last = m.History.Count > 0 ? m.History[m.History.Count - 1] : null;
            return m.VolumeToday + (last != null && last.Day >= yesterday ? last.Volume : 0);
        }

        public IEnumerable<MarketOrder> OrdersFor(string item, bool buy) => (_byItem.TryGetValue(item, out var l) ? l : Empty).Where(o => o.Buy == buy && o.Remaining > 0);
        public MarketOrder BestAsk(string item) => OrdersFor(item, false).OrderBy(o => o.Price).ThenBy(o => o.Tick).FirstOrDefault();
        public MarketOrder BestBid(string item) => OrdersFor(item, true).OrderByDescending(o => o.Price).ThenBy(o => o.Tick).FirstOrDefault();
        /// <summary>Units offered at or below the price, not counting the asker's own listings (nobody can buy from themselves).</summary>
        public int AskQtyAtOrBelow(string item, int price, int exceptOwner = -1) => OrdersFor(item, false).Where(o => o.Price <= price && o.Owner != exceptOwner).Sum(o => o.Remaining);
        public IEnumerable<MarketOrder> OrdersOf(int owner) => (_byOwner.TryGetValue(owner, out var l) ? l : Empty).Where(o => o.Remaining > 0);
        /// <summary>
        /// A shortage: buyers waiting with bids nobody's asks reach (no listing at or under their price). Returns the best
        /// such bid and how many units are wanted at all such bids. Refreshed every few game minutes; AI who watch the market
        /// treat it as what the goods would fetch, so gatherers, crafters and fighters drift towards what's in short supply.
        /// </summary>
        public (int price, int qty) Shortage(string item)
        {
            if (_s.Tick - _shortTick >= 300 || _shortTick < 0)
            {
                _shortTick = _s.Tick; _short.Clear();
                foreach (var kv in _byItem)
                {
                    int ask = int.MaxValue, best = 0, qty = 0;
                    foreach (var o in kv.Value) if (!o.Buy && o.Remaining > 0) ask = Math.Min(ask, o.Price);
                    foreach (var o in kv.Value)
                        if (o.Buy && o.Remaining > 0 && o.Price < ask) { best = Math.Max(best, o.Price); qty += o.Remaining; }
                    if (qty > 0) _short[kv.Key] = (best, qty);
                }
            }
            return _short.TryGetValue(item, out var v) ? v : (0, 0);
        }
        /// <summary>The biggest shortages right now (coins waiting in unfilled bids), largest first.</summary>
        public List<(string item, int price, int qty)> TopShortages(int n)
        {
            Shortage("coins");   // refresh the cache if it's stale
            return _short.Where(kv => _s.Db.Item(kv.Key)?.Tradeable == true)
                         .OrderByDescending(kv => (long)kv.Value.Item1 * kv.Value.Item2).Take(n)
                         .Select(kv => (kv.Key, kv.Value.Item1, kv.Value.Item2)).ToList();
        }
        readonly Dictionary<string, (int, int)> _short = new Dictionary<string, (int, int)>();
        long _shortTick = -1;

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
            double ratio = price / Math.Max(1.0, m.Guide);
            PriceVsGuide += ratio * qty; PriceVsGuideQty += qty;
            if (ratio < 0.95) { if (buy.Tick <= sell.Tick && buy.Id < sell.Id) UnderFromBids += qty; else UnderFromAsks += qty; }
            if (ratio < 0.95) TradedUnder += qty; else if (ratio <= 1.05) TradedNear += qty; else TradedOver += qty;
            // the guide follows trades, weighted by size, but no single trade drags it far
            double alpha = Math.Min(0.15, 0.015 * Math.Sqrt(qty));
            double seen = Math.Max(m.Guide * 0.75, Math.Min(m.Guide * 1.33, price));   // one odd trade (a steal, a fat-fingered bid) only nudges it
            m.Guide = m.Guide * (1 - alpha) + seen * alpha;
            m.VolumeToday += qty; m.ValueToday += gross; m.TotalVolume += qty; m.LastTradeTick = _s.Tick;
            m.LowToday = Math.Min(m.LowToday, price); m.HighToday = Math.Max(m.HighToday, price);
            var today = _s.State.EconomyToday;
            today.ExchangeVolume += qty; today.ExchangeValue += gross;
            if (!buyer.IsHuman && buyer.LastTradehallBuyDay != today.Day)
            {
                buyer.LastTradehallBuyDay = today.Day;
                today.TradehallBuyers++;
            }
            _s.Ledger.Filled(_s.Tick - buy.Tick, _s.Tick - sell.Tick, qty); _s.Ledger.Spent(buyer, gross); _s.Ledger.BoughtOnTradehall(buyer, qty);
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
        /// <summary>
        /// What goods are worth to someone who knows them: the going rate, or most of the item's base value when the
        /// market has sunk under it. Merchants and buyers who need the goods judge a listing against this, not just the
        /// last trades, so a glut doesn't drag the price down for ever.
        /// </summary>
        public int FairValue(string item) => Math.Max(Guide(item), (int)Math.Round((_s.Db.Item(item)?.Value ?? 1) * 0.85f));

        /// <summary>
        /// The least an AI seller will take. Nobody sells for less than the general store pays, and a seller who knows what
        /// things are worth won't let them go far under their base value: the greedier and better informed, the closer to it
        /// (about 55–90%). Someone who needs the coins right now (<paramref name="urgent"/>) bends a little further. Below
        /// that they keep the goods in the bank and wait for a buyer, so a seller can be undercut, but not without end.
        /// </summary>
        public int Reservation(Adventurer a, string item, bool urgent = false)
        {
            var d = _s.Db.Item(item);
            if (d == null || a == null) return MinPrice;
            var store = _s.Shops.GeneralStore();
            int shop = store != null && _s.Shops.WillBuy(store, item) ? (int)Math.Floor(d.Value * _s.Shops.PayRate(store)) : 0;
            float greed = Math.Max(0f, Math.Min(1f, 0.45f * a.P.Competitiveness + 0.3f * (1 - a.P.Generosity) + 0.25f * a.Knowledge));
            float keep = (0.55f + 0.35f * greed) * (urgent ? 0.8f : 1f);
            return Math.Max(MinPrice, Math.Max(shop + 1, (int)Math.Round(d.Value * keep)));
        }

        /// <summary>
        /// What an AI seller asks, read from the book as it stands. There is no floor: supply sets the price, and how far a
        /// seller bends to it depends on who they are. The only seller names a price above the guide. Most sellers can wait
        /// and ask a bit over the going rate; impatient sellers undercut the cheapest rival down to the going rate; anyone who
        /// needs coins right now (<paramref name="urgent"/>) goes under it and takes a lower bid. Careless sellers who don't
        /// know the market sometimes list far too cheap; merchants live off that.
        /// </summary>
        public int AiAskPrice(Adventurer a, string item, bool urgent = false)
        {
            int guide = Guide(item);
            // a careless seller who doesn't check the market: dumps it well under what it's worth
            if (_s.Rng.Chance((1 - a.Knowledge) * (1 - a.P.Patience) * 0.08f))
            {
                ListedCareless++;
                var store = _s.Shops.GeneralStore();
                int shop = store != null && _s.Shops.WillBuy(store, item) ? (int)Math.Floor((_s.Db.Item(item)?.Value ?? 0) * _s.Shops.PayRate(store)) : 0;
                return Math.Max(MinPrice, Math.Max(shop + 1, (int)Math.Round(guide * _s.Rng.Range(0.3f, 0.75f))));
            }
            float hurry = Math.Min(1f, (1 - a.P.Patience) + (urgent ? 0.45f : 0f));    // 0 = can wait, 1 = wants it gone now
            float jitter = _s.Rng.Range(-0.03f, 0.03f);
            // alone on the market: name your price
            int price = (int)Math.Round(guide * (1.08f + 0.25f * (1 - hurry) + 0.1f * a.Knowledge + jitter));
            int low = int.MaxValue, sellers = 0; long listed = 0;
            var seen = new HashSet<int>();
            foreach (var o in OrdersFor(item, false))
            {
                if (o.Owner == a.Id) continue;
                low = Math.Min(low, o.Price); listed += o.Remaining;
                if (seen.Add(o.Owner)) sellers++;
            }
            if (sellers == 0) ListedAlone++;
            else if (urgent) ListedUrgent++; else if (hurry < 0.6f) ListedPatient++; else ListedHurried++;
            if (sellers > 0)
            {
                var m = Market(item);
                long daily = Math.Max(m.VolumeToday, m.History.Count > 0 ? m.History[m.History.Count - 1].Volume : 0);
                float glut = listed / (float)Math.Max(10, daily);
                int market = Math.Max(MinPrice, (int)Math.Round(guide * (1 + jitter)));
                // most sellers can wait: they ask a bit over the going rate (just under a dearer rival) and let cheaper stock sell first
                if (hurry < 0.6f) price = Math.Min(price, Math.Max((int)Math.Round(guide * (1.02f + 0.12f * (1 - hurry) + jitter)), low - 1));
                else
                {
                    // in a hurry: undercut the cheapest rival (whole coins: a cut under half a coin just matches it).
                    // A seller in a hurry still sells at the going rate rather than under it; only one who needs the
                    // coins right now goes under it (to about 90–98%, the less patient the lower). Steals far under the
                    // going rate come only from careless sellers, above.
                    float crowd = 1f + Math.Min(1f, (float)Math.Log(1 + sellers, 2) * 0.2f) + Math.Min(1f, glut * 0.15f);
                    float cut = (0.01f + 0.08f * (hurry - 0.5f)) * crowd;               // a 1–9% undercut
                    int under = (int)Math.Round(low * (1 - cut));
                    int least = urgent ? (int)Math.Round(market * (0.9f + 0.08f * a.P.Patience)) : market;
                    price = Math.Min(price, Math.Max(under, least));
                }
                // Several sellers with over a day's unsold stock compete for buyers who cannot
                // afford the old guide. Scarce items and normal-priced stock keep their usual ask.
                int baseValue = _s.Db.Item(item).Value;
                if (sellers >= 2 && glut > 1f && guide > baseValue)
                {
                    float pressure = Math.Min(1f, glut - 1f) * (0.35f + 0.45f * hurry);
                    int clearance = guide - (int)Math.Round((guide - baseValue) * pressure);
                    price = Math.Min(price, clearance);
                }
            }
            int floor = Reservation(a, item, urgent);
            if (price < floor) { price = floor; ListedAtFloor++; }   // undercut down to what it's worth to them, and no further
            var bid = OrdersFor(item, true).Where(o => o.Owner != a.Id).OrderByDescending(o => o.Price).FirstOrDefault();
            // a buyer close enough to the asking price gets the goods now (sellers in a hurry take a worse bid)
            if (bid != null && bid.Price >= floor && bid.Price >= price * (urgent ? 0.8f : 0.98f - 0.15f * Math.Max(0f, hurry - 0.4f))) price = bid.Price;
            return Math.Max(MinPrice, price);
        }

        /// <summary>Sellers in a hurry whose listing a rival now undercuts, after a few hours: pull it and relist at today's price.</summary>
        void Reprice(Adventurer a)
        {
            if (a.IsHuman || a.P.Patience >= 0.5f) return;
            foreach (var o in OrdersOf(a.Id).Where(o => !o.Buy && _s.Tick - o.Tick > Simulation.TicksPerHour * 4).ToList())
            {
                var rival = OrdersFor(o.Item, false).Where(x => x.Owner != a.Id).Select(x => x.Price).DefaultIfEmpty(int.MaxValue).Min();
                if (rival >= o.Price) continue;
                int np = AiAskPrice(a, o.Item);
                if (np >= o.Price) continue;   // already as low as they'll go: wait for a buyer
                int qty = o.Remaining;
                Cancel(o);
                Place(a, o.Item, false, qty, np, out _);
            }
        }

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
                    // one listing per item: fold an older listing of the same goods into the new one at the new price
                    foreach (var old in OrdersOf(a.Id).Where(o => !o.Buy && o.Item == p[0]).ToList()) { qty += old.Remaining; Cancel(old); }
                    Place(a, p[0], false, qty, price, out _);
                }
                Reprice(a);
                _s.Director?.Market.ShopAround(a);
                r = StepResult.Completed;
                return 20;
            }
            // buy and wait
            var existing = _s.State.Orders.FirstOrDefault(o => o.Id == act.NodeIndex);
            if (act.NodeIndex <= 0 || (existing == null && act.Done == 0 && act.Fails == 0 && act.StartTick == 0))
            {
                act.StartTick = _s.Tick;
                // back at the Tradehall with an older bid for the same goods still open: replace it, a little higher
                // (within reason: a bid nobody fills at half again the going rate is given up on)
                if (!a.IsHuman)
                {
                    var olds = OrdersOf(a.Id).Where(x => x.Buy && x.Item == act.Item).ToList();
                    if (olds.Count > 0)
                    {
                        int top = olds.Max(x => x.Price);
                        int cap = Math.Max(act.Price, (int)(FairValue(act.Item) * 1.5f));
                        int raised = a.P.Spending > 0.2f ? (int)Math.Ceiling(top * (1.08 + 0.1 * (1 - a.P.Patience))) : top;
                        foreach (var x in olds) Cancel(x);
                        if (Math.Max(act.Price, Math.Min(raised, cap)) <= top && act.Price <= top)
                        {
                            r = StepResult.Failed;
                            a.Fail(_s.Tick, $"Nobody sold {_s.Db.ItemName(act.Item)} at {top}");
                            return 5;
                        }
                        act.Price = Math.Max(act.Price, Math.Min(raised, cap));
                        if (act.Price > top) a.Log(_s.Tick, $"Raised bid for {_s.Db.ItemName(act.Item)} to {act.Price}");
                    }
                }
                var o = Place(a, act.Item, true, act.Count, act.Price, out var msg);
                if (o == null) { r = StepResult.Failed; a.Fail(_s.Tick, "buy " + act.Item + ": " + msg); return 1; }
                act.NodeIndex = o.Id;
                Reprice(a);
                _s.Director?.Market.ShopAround(a);
                if (o.Remaining <= 0) { r = StepResult.Completed; return 5; }
                return 40;
            }
            if (existing == null) { r = StepResult.Completed; return 5; } // fully filled & removed
            long patience = (long)(400 + 2600 * a.P.Patience);
            bool hurry = Raids.Committed(_s, a);   // a raid group is waiting: one short bid, then go with what they have
            if (hurry) patience = Math.Min(patience, 300);
            // nobody filled it straight away: leave the bid on the book and go and do something else (the goods go to
            // their bank when it fills) rather than standing about at the Tradehall
            else if (!a.IsHuman && _s.Tick - act.StartTick > 300 + 300 * a.P.Patience)
            {
                a.Log(_s.Tick, $"Left a bid for {existing.Remaining}x {_s.Db.ItemName(act.Item)} at {existing.Price}; off to do something else while it fills");
                r = StepResult.Completed;
                return 5;
            }
            if (_s.Tick - act.StartTick > patience)
            {
                if (act.Fails < (hurry ? 1 : 3) && a.P.Spending > 0.2f)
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
