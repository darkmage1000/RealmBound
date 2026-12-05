using System;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Economy
{
    /// <summary>
    /// Merchant behaviour: buys below what goods are worth (the going rate, or most of their base value when a glut has
    /// sunk the market), relists above it, keeps standing bids on liquid goods. Undercutters who dump stock feed them, and
    /// their buying holds the price up.
    /// Uses only coins and items the merchant actually owns. Skill (knowledge) and risk tolerance shape margins.
    /// </summary>
    public static class Merchant
    {
        public static void Act(Simulation s, Adventurer a)
        {
            var ex = s.Exchange;
            // 1) tidy: cancel stale orders
            foreach (var o in ex.OrdersOf(a.Id).Where(o => s.Tick - o.Tick > Simulation.TicksPerHour * 8).ToList()) ex.Cancel(o);

            long coins = a.Coins;
            long capital = (long)(coins * (0.25 + 0.6 * a.P.RiskTolerance));
            if (capital < 50) { a.Log(s.Tick, "Merchanting: not enough capital"); return; }
            float skill = 0.4f + 0.6f * a.Knowledge;
            float buyBelow = 0.97f - 0.06f * skill;   // veterans demand bigger discounts
            float sellAbove = 1.02f + 0.05f * skill;

            // 2) relist inventory held for flipping (anything tradeable in bank that the merchant isn't using)
            var keep = s.Brain.KeepList(a);
            foreach (var st in a.Bank.Slots.ToList())
            {
                if (ex.OrdersOf(a.Id).Count() >= Exchange.MaxOrdersPerAgent) break;
                var d = s.Db.Item(st.Id);
                if (d == null || st.Id == "coins" || !d.Tradeable || d.QuestItem || keep.Contains(st.Id)) continue;
                if (ex.OrdersOf(a.Id).Any(o => o.Item == st.Id && !o.Buy)) continue;
                var m = ex.Market(st.Id);
                if (m.TotalVolume < 5 && ex.BestBid(st.Id) == null) continue;
                int price = Math.Max(ex.Reservation(a, st.Id), (int)Math.Round(ex.FairValue(st.Id) * (sellAbove + s.Rng.Range(-0.01f, 0.02f))));
                var bid = ex.BestBid(st.Id);
                if (bid != null && bid.Price >= price * 0.98) price = bid.Price; // just hit the bid
                ex.Place(a, st.Id, false, st.Qty, price, out _);
            }

            // 2b) someone bidding well over the going rate for something we hold: sell it to them
            foreach (var bid in s.State.Orders.Where(o => o.Buy && o.Owner != a.Id && o.Remaining > 0).ToList())
            {
                if (bid.Remaining <= 0 || bid.Price < ex.FairValue(bid.Item) * sellAbove * 1.1f) continue;
                int have = a.Inv.Count(bid.Item) + a.Bank.Count(bid.Item);
                if (have <= 0 || keep.Contains(bid.Item)) continue;
                int qty = Math.Min(have, bid.Remaining);
                if (ex.Place(a, bid.Item, false, qty, bid.Price, out _) != null)
                    a.Log(s.Tick, $"Sold {qty}x {s.Db.ItemName(bid.Item)} into an eager bid at {bid.Price} (guide {ex.Guide(bid.Item)})");
            }

            // 3) snap up underpriced asks (careless and desperate sellers are a merchant's living)
            var items = s.State.Orders.Where(o => !o.Buy && o.Owner != a.Id && o.Remaining > 0).Select(o => o.Item).Distinct().ToList();
            s.Rng.Shuffle(items);
            foreach (var item in items.Take(30))
            {
                if (ex.OrdersOf(a.Id).Count() >= Exchange.MaxOrdersPerAgent || capital <= 0) break;
                var ask = ex.BestAsk(item);
                if (ask == null) continue;
                int guide = ex.FairValue(item);
                if (ex.Market(item).TotalVolume < 10 && ask.Price > guide * 0.6f) continue;   // illiquid goods only at a steal
                if (ask.Price > guide * buyBelow || ask.Price >= guide) continue;
                // no more than about a day's trade: stock they can sell on, not a warehouse of it
                long room = Math.Max(100, ex.RecentVolume(item)) - a.Bank.Count(item) - a.Inv.Count(item);
                int qty = (int)Math.Min(Math.Min(ask.Remaining, room), capital / Math.Max(1, ask.Price));
                if (qty <= 0) continue;
                var o = ex.Place(a, item, true, qty, ask.Price, out _);
                if (o != null)
                {
                    capital -= (long)qty * ask.Price;
                    a.Log(s.Tick, $"Flipping: bought {qty}x {s.Db.ItemName(item)} at {ask.Price} (worth about {guide})");
                }
            }

            // 4) standing bids on liquid items
            var liquid = s.State.Market.Where(kv => kv.Value.History.Count > 0 && kv.Value.History.Last().Volume >= 40)
                .Select(kv => kv.Key).ToList();
            s.Rng.Shuffle(liquid);
            foreach (var item in liquid.Take(3))
            {
                if (ex.OrdersOf(a.Id).Count() >= Exchange.MaxOrdersPerAgent - 2 || capital <= 0) break;
                if (ex.OrdersOf(a.Id).Any(o => o.Item == item)) continue;
                int price = Math.Max(1, (int)(ex.FairValue(item) * (buyBelow - 0.02f)));
                int qty = (int)Math.Min(500, capital / 3 / Math.Max(1, price));
                if (qty < 5) continue;
                if (ex.Place(a, item, true, qty, price, out _) != null) capital -= (long)qty * price;
            }
        }
    }
}
