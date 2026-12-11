using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Economy
{
    /// <summary>
    /// NPC shops: limited stock of essentials (tools, feathers, runes...) and a general store that buys anything
    /// at a low floor price. Coins paid to shops leave the economy; coins paid by shops enter it.
    /// </summary>
    public class Shops
    {
        readonly Simulation _s;
        public Shops(Simulation s) { _s = s; }

        public void EnsureStock()
        {
            foreach (var shop in _s.Db.Shops.Values)
            {
                if (!_s.State.ShopStock.TryGetValue(shop.Id, out var st)) _s.State.ShopStock[shop.Id] = st = new Dictionary<string, int>();
                foreach (var it in shop.Stock) if (!st.ContainsKey(it.Item)) st[it.Item] = it.Qty;
            }
        }

        public void Restock()
        {
            foreach (var shop in _s.Db.Shops.Values)
            {
                if (_s.Tick % Math.Max(100, shop.RestockTicks) >= 100) continue;
                var st = _s.State.ShopStock[shop.Id];
                foreach (var it in shop.Stock)
                {
                    int cur = st.TryGetValue(it.Item, out var c) ? c : 0;
                    if (cur < it.Qty) st[it.Item] = cur + Math.Max(1, it.Qty / 10);
                    else if (cur > it.Qty) st[it.Item] = cur - Math.Max(1, (cur - it.Qty) / 10);   // player-sold surplus is shipped out (item sink)
                }
                foreach (var k in st.Keys.ToList()) if (!shop.Stock.Any(x => x.Item == k)) { st[k] = st[k] - Math.Max(1, st[k] / 8); if (st[k] <= 0) st.Remove(k); }
            }
        }

        public int Stock(string shop, string item) => _s.State.ShopStock.TryGetValue(shop, out var st) && st.TryGetValue(item, out var q) ? q : 0;

        public int SellPrice(ShopDef shop, string item)
        {
            // price rises as stock dwindles
            var d = _s.Db.Item(item);
            int baseQty = shop.Stock.FirstOrDefault(x => x.Item == item)?.Qty ?? 10;
            int stock = Stock(shop.Id, item);
            float scarcity = 1f + 0.5f * Math.Max(0, (baseQty - stock)) / Math.Max(1f, baseQty);
            return Math.Max(1, (int)Math.Round(d.Value * shop.SellMultiplier * scarcity));
        }

        /// <summary>Shops pay a tenth of what a thing is worth: anything worth having goes to the Tradehall, the shop is a last resort.</summary>
        public const float ShopPayShare = 0.1f;
        public float PayRate(ShopDef shop) => shop.BuyMultiplier > 0 ? Math.Min(shop.BuyMultiplier, ShopPayShare) : 0f;

        public int BuyPrice(ShopDef shop, string item)
        {
            var d = _s.Db.Item(item);
            int stock = Stock(shop.Id, item);
            float glut = 1f / (1f + stock * 0.05f);
            // no one-coin floor: cheap or glutted goods are worth nothing to a shopkeeper, so they go to players instead
            return Math.Max(0, (int)Math.Floor(d.Value * PayRate(shop) * glut));
        }

        /// <summary>The shop takes this item and would pay at least a coin for the next one.</summary>
        public bool WillPay(ShopDef shop, string item) => WillBuy(shop, item) && BuyPrice(shop, item) > 0;

        /// <summary>Something a recipe makes (a bar, a bow, a cooked fish...): the only kind of thing a shop will buy.</summary>
        /// <summary>Diagnostics (with --xp-why): coins AI spent at shops, by item.</summary>
        public readonly System.Collections.Generic.Dictionary<string, long> BoughtCoins = new System.Collections.Generic.Dictionary<string, long>();
        public bool IsCrafted(string item) => _s.Db.RecipesProducing.TryGetValue(item, out var rs) && rs.Count > 0;

        public bool WillBuy(ShopDef shop, string item)
        {
            var d = _s.Db.Item(item);
            if (d == null || !d.Tradeable || d.QuestItem || item == "coins" || _s.Db.IsPrize(item)) return false;   // wheel prizes are traded between players only
            if (!IsCrafted(item)) return false;   // shops buy made goods only: ore, logs, fish, crops, hides and loot go to the Tradehall (or get worked)
            return shop.BuysAnything || shop.Stock.Any(x => x.Item == item);
        }

        public int Buy(Adventurer a, string shopId, string item, int qty, out string msg)
        {
            msg = null;
            var shop = _s.Db.Shops[shopId];
            if (a.Location != shop.Location) { msg = "You're not at the shop."; return 0; }
            int bought = 0;
            for (int i = 0; i < qty; i++)
            {
                if (Stock(shopId, item) <= 0) { msg ??= "The shop has run out of stock."; break; }
                int price = SellPrice(shop, item);
                if (!a.Inv.CanAdd(_s.Db, item, 1)) { msg = "Your inventory is full."; break; }
                if (!_s.PayCoins(a, price, false)) { msg = "You don't have enough coins."; break; }
                _s.CoinsDestroyed(price, "NPC shop purchases"); _s.Ledger.Spent(a, price);
                if (Diagnostics.XpSource.Enabled && !a.IsHuman) BoughtCoins[item] = (BoughtCoins.TryGetValue(item, out var bc) ? bc : 0) + price;
                _s.State.ShopStock[shopId][item]--;
                a.Inv.Add(_s.Db, item, 1);
                bought++;
            }
            if (bought > 0) _s.Publish(new SimEvent { Type = SimEventType.BoughtFromShop, Actor = a.Id, Item = item, Qty = bought, World = a.World });
            return bought;
        }

        public int Sell(Adventurer a, string shopId, string item, int qty)
        {
            var shop = _s.Db.Shops[shopId];
            if (a.Location != shop.Location || !WillBuy(shop, item)) return 0;
            int sold = 0;
            int available = Math.Min(qty, a.Inv.Count(item));
            while (sold < available)
            {
                int price = BuyPrice(shop, item);
                if (price <= 0) break;   // the shop is full of these
                int count = 1;
                a.Inv.Remove(item, count);
                _s.State.ShopStock[shopId][item] = Stock(shopId, item) + count;
                int payment = price * count;
                _s.ReceiveCoins(a, payment, false);
                _s.CoinsCreated(payment, "selling to NPC shops");
                var day = _s.State.EconomyToday; day.ShopSales ??= new Dictionary<string, long>();
                day.ShopSales[item] = (day.ShopSales.TryGetValue(item, out var sv) ? sv : 0) + payment;
                sold += count;
            }
            if (sold > 0) { _s.Ledger.ToShop(item, sold); _s.Publish(new SimEvent { Type = SimEventType.SoldToShop, Actor = a.Id, Item = item, Qty = sold, World = a.World }); }
            return sold;
        }

        public ShopDef CheapestSelling(string item, out int price)
        {
            price = int.MaxValue; ShopDef best = null;
            if (!_s.Db.ShopsSelling.TryGetValue(item, out var list)) return null;
            foreach (var sh in list)
            {
                if (Stock(sh.Id, item) <= 0) continue;
                int p = SellPrice(sh, item);
                if (p < price) { price = p; best = sh; }
            }
            return best;
        }

        public ShopDef GeneralStore() => _s.Db.Shops.Values.FirstOrDefault(s => s.BuysAnything);
    }
}
