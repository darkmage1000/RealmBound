using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.AI
{
    /// <summary>One traded item as the director sees it.</summary>
    public class MarketPulse
    {
        public string Item;
        public int Buyers, Sellers;                 // distinct adventurers with open offers
        public long BuyQty, SellQty;                // outstanding quantities
        public long TicksSinceTrade = -1;           // -1: never traded
        public long VolumeToday, VolumeYesterday;
        public int Consumers;                       // adventurers who could legitimately use it right now
        public long ConsumerCoins;                  // their combined purchasing power (their own coins, nothing invented)
        public int BestAsk;
        public bool Undersold;                      // sellers waiting with too few buyers
        public string Why = "";
    }

    /// <summary>
    /// Economic participation for the population director. For every commonly traded item it tracks buyers, sellers,
    /// outstanding quantities, time since the last trade, daily volume, potential consumers and their purchasing power.
    /// Where sellers are left waiting, it finds adventurers who could genuinely use the item (a recipe they can make,
    /// an upgrade they can wear, food or supplies for fights they do) and can afford it with their own coins, and raises
    /// the appeal of a "buy it on the Tradehall" goal for them. It never places an order itself and never creates coins.
    /// </summary>
    public class MarketWatch
    {
        readonly Simulation _s;
        ContentDb Db => _s.Db;
        public readonly Dictionary<string, MarketPulse> Items = new Dictionary<string, MarketPulse>();
        /// <summary>Per adventurer: undersold items they have a real use for and can afford (refreshed periodically).</summary>
        readonly Dictionary<int, List<(string item, string use, float score)>> _offers = new Dictionary<int, List<(string, string, float)>>();
        public int Nudged, NudgedBuysPlaced;        // adventurers offered a goal / buy offers those goals placed (diagnostics)
        public const long QuietTicks = Simulation.TicksPerHour * 3;   // no trade for 3 hours with sellers waiting = undersold

        public MarketWatch(Simulation s) { _s = s; }

        public void Refresh()
        {
            Items.Clear();
            _offers.Clear();
            // every item with open offers or any trading history
            foreach (var o in _s.State.Orders)
            {
                if (o.Remaining <= 0) continue;
                if (!Items.TryGetValue(o.Item, out var p)) Items[o.Item] = p = new MarketPulse { Item = o.Item };
                if (o.Buy) p.BuyQty += o.Remaining; else p.SellQty += o.Remaining;
            }
            foreach (var kv in _s.State.Market)
                if (kv.Value.TotalVolume > 0 && !Items.ContainsKey(kv.Key)) Items[kv.Key] = new MarketPulse { Item = kv.Key };
            foreach (var p in Items.Values)
            {
                p.Buyers = _s.Exchange.OrdersFor(p.Item, true).Select(o => o.Owner).Distinct().Count();
                p.Sellers = _s.Exchange.OrdersFor(p.Item, false).Select(o => o.Owner).Distinct().Count();
                var m = _s.Exchange.Market(p.Item);
                p.TicksSinceTrade = m.LastTradeTick < 0 ? -1 : _s.Tick - m.LastTradeTick;
                p.VolumeToday = m.VolumeToday;
                p.VolumeYesterday = m.History.Count > 0 ? m.History[m.History.Count - 1].Volume : 0;
                p.BestAsk = _s.Exchange.BestAsk(p.Item)?.Price ?? 0;
                bool quiet = p.TicksSinceTrade < 0 || p.TicksSinceTrade > QuietTicks;
                p.Undersold = p.SellQty > 0 && p.BuyQty < p.SellQty * 0.2f && quiet;
                p.Why = !p.Undersold ? "" : p.Buyers == 0 ? "sellers waiting, no buyers" : "few buyers for the quantity listed";
                p.Consumers = 0; p.ConsumerCoins = 0;
            }
            // match undersold items with adventurers who'd genuinely use them and can pay
            // A small recent fill does not clear a backlog. Buyers can notice well-stocked bargains too.
            var bargains = Items.Values.Where(p => p.BestAsk > 0 && p.BestAsk <= RestockPrice(p.Item)
                && (p.Undersold || (p.Sellers >= 2 && p.SellQty >= 28 && p.SellQty > p.BuyQty * 5))).ToList();
            if (bargains.Count == 0 || Db.ExchangeLocations.Count == 0) return;
            foreach (var a in _s.State.Adventurers)
            {
                if (a.IsHuman || a.Ironman || !Db.ExchangeLocations.Any(a.KnownLocations.Contains)) continue;
                foreach (var p in bargains)
                {
                    var use = UseFor(a, p.Item, out float want);
                    if (use == null) continue;
                    p.Consumers++; p.ConsumerCoins += a.Coins;
                    if (p.BestAsk > a.Coins / 4 || StockRoom(a, p.Item) <= 0) continue;   // only what they can comfortably afford
                    if (!_offers.TryGetValue(a.Id, out var l)) _offers[a.Id] = l = new List<(string, string, float)>();
                    l.Add((p.Item, use, want));
                }
            }
        }

        public IReadOnlyList<(string item, string use, float score)> OffersFor(Adventurer a) =>
            _offers.TryGetValue(a.Id, out var l) ? l : (IReadOnlyList<(string, string, float)>)Array.Empty<(string, string, float)>();

        /// <summary>A real reason this adventurer would use the item now, or null. <paramref name="want"/> is how strongly (0..1).</summary>
        public string UseFor(Adventurer a, string item, out float want)
        {
            want = 0;
            var d = Db.Item(item);
            if (d == null || !d.Tradeable) return null;
            // materials for a recipe they can make (the most common reason players buy)
            if (Db.RecipesUsing.TryGetValue(item, out var uses))
            {
                var r = uses.Where(x => GameRules.MeetsRecipe(a, x) && a.Skills.Level(x.Skill) < 99)
                            .OrderByDescending(x => Like(a, x.Skill)).FirstOrDefault();
                if (r != null)
                {
                    want = 0.4f + Like(a, r.Skill) * 0.8f + a.P.Spending * 0.3f;
                    return Db.Skills[r.Skill].Name;
                }
            }
            // seeds and bait for something they gather
            if (Db.Nodes.Values.FirstOrDefault(n => n.Bait == item && a.Skills.Level(n.Skill) >= n.Level && a.Skills.Level(n.Skill) < 99) is ResourceNodeDef bn)
            {
                want = 0.4f + Like(a, bn.Skill) * 0.8f;
                return Db.Skills[bn.Skill].Name;
            }
            // runes for spells they cast and their gear doesn't already supply
            if (d.Category == "rune" && a.PreferredStyle == CombatStyle.Magic && !GameRules.ProvidedRunes(Db, a).Contains(item)
                && Db.SpellList.Any(sp => sp.Level <= a.Skills.Level(SkillIds.Magic) && sp.Runes.Any(r => r.Item == item)))
            { want = 0.6f + a.P.Spending * 0.3f; return "Magic"; }
            // gear that's an upgrade for how they fight
            if (d.Slot != EquipSlot.None && d.Slot != EquipSlot.Ammo && d.Category != "tool" && GameRules.CanEquip(Db, a, d))
            {
                var style = a.PreferredStyle == CombatStyle.None ? CombatStyle.Melee : a.PreferredStyle;
                if ((d.Slot != EquipSlot.Weapon || d.WeaponStyle == style) && Brain.GearScore(d, style) - Brain.GearScore(a.Gear.Def(Db, d.Slot), style) > 2
                    && !a.Inv.Has(item) && !a.Bank.Has(item))
                { want = 0.6f + a.P.Spending * 0.5f; return "an upgrade"; }
            }
            // a better tool for a skill they train
            if (d.ToolType != null && d.Category == "tool" && GameRules.MeetsReqs(a, d.EquipReqs))
            {
                var have = GameRules.OwnedTool(Db, a, d.ToolType);
                if (have != null && d.ToolTier > have.ToolTier) { want = 0.5f + a.P.Efficiency * 0.4f; return "a better " + d.ToolType; }
            }
            // ammo for their bow
            if (d.Slot == EquipSlot.Ammo && a.PreferredStyle == CombatStyle.Ranged)
            {
                var bow = a.Gear.Def(Db, EquipSlot.Weapon);
                if (bow != null && bow.AmmoClass == d.AmmoClass && d.AmmoTier <= bow.AmmoTier && GameRules.CanEquip(Db, a, d)) { want = 0.6f; return "arrows"; }
            }
            // fighters stock food, potions and companions
            if (a.CombatLevel >= 8 && Like(a, "combat") > 0.3f)
            {
                if (d.Heal > 0 && GameRules.FoodCount(Db, a.Bank) < 20) { want = 0.3f + Like(a, "combat") * 0.5f; return "food for fights"; }
                if (GameRules.IsPotion(d) && GameRules.MeetsReqs(a, d.EquipReqs) && a.Coins > 2000) { want = 0.3f + a.P.Spending * 0.5f; return "an edge in fights"; }
            }
            return null;
        }

        static float Like(Adventurer a, string key) => a.Likes.TryGetValue(key, out var v) ? v : 0.2f;

        /// <summary>How many to buy: a sensible batch, limited by what's listed and by a quarter of their own coins.</summary>
        public int BatchFor(Adventurer a, string item)
        {
            return ListedRestock(a, item, StockRoom(a, item), out _);
        }

        int RestockPrice(string item) => Db.Item(item) is ItemDef d ? Math.Max(1, Math.Min(d.Value, _s.Exchange.FairValue(item))) : 0;

        int StockRoom(Adventurer a, string item)
        {
            var d = Db.Item(item);
            int cap = d.Slot != EquipSlot.None && d.Slot != EquipSlot.Ammo || d.ToolType != null ? 1 : d.Stackable ? 120 : 28;
            return Math.Max(0, cap - a.Inv.Count(item) - a.Bank.Count(item));
        }

        // Only quote quantities actually posted within the shopper's price and escrow budget.
        public int ListedRestock(Adventurer a, string item, int need, out int price)
        {
            price = 0;
            if (need <= 0 || a.IsHuman || a.Ironman || _s.Exchange.OrdersOf(a.Id).Any(o => o.Item == item)) return 0;
            int limit = RestockPrice(item), count = 0;
            foreach (var ask in _s.Exchange.OrdersFor(item, false).Where(o => o.Owner != a.Id && o.Price <= limit).OrderBy(o => o.Price))
            {
                int affordable = (int)Math.Min(need, a.Coins / 4 / ask.Price);
                if (affordable <= count) break;
                count += Math.Min(affordable - count, ask.Remaining);
                price = ask.Price;
                if (count == need) break;
            }
            return count;
        }

        public int ShopperBuys, StandingBids;       // diagnostics: bargains bought / bids left by AI browsing the Tradehall

        public void BrowseOnBankVisit(Adventurer a)
        {
            if (a.IsHuman || a.Ironman || !_s.Exchange.AtExchange(a) || _s.Tick < a.NextBankBrowseTick) return;
            a.NextBankBrowseTick = _s.Tick + 6 * Simulation.TicksPerHour;
            ShopAround(a, restocking: true);
        }

        /// <summary>
        /// While an AI is at the Tradehall anyway, it browses like a player: buys goods it really uses when the asking price
        /// is a good deal for it, and leaves a standing bid under the market for supplies it goes through. Own coins only,
        /// a small share of them, and never more than it would keep in stock.
        /// </summary>
        public void ShopAround(Adventurer a, bool restocking = false)
        {
            if (a.IsHuman || a.Ironman || Db.ExchangeLocations.Count == 0) return;
            var ex = _s.Exchange;
            long budget = (long)(a.Coins * (0.04 + 0.12 * a.P.Spending));
            if (budget < (restocking ? 1 : 20)) return;
            var items = _s.State.Orders.Where(o => o.Remaining > 0 && o.Owner != a.Id && (!restocking || !o.Buy)).Select(o => o.Item).Distinct().ToList();
            // supplies they work with but nobody happens to be selling right now are worth a standing bid too
            if (!restocking)
            {
                foreach (var kv in _s.State.Market)
                    if (kv.Value.TotalVolume > 0 && !items.Contains(kv.Key) && _s.Rng.Chance(0.15)) items.Add(kv.Key);
            }
            _s.Rng.Shuffle(items);
            int bids = 0, looked = 0;
            foreach (var item in items)
            {
                if (budget <= 0 || ++looked > 30) break;
                if (ex.OrdersOf(a.Id).Count() >= Economy.Exchange.MaxOrdersPerAgent - 1) break;
                if (ex.OrdersOf(a.Id).Any(o => o.Item == item)) continue;
                var use = UseFor(a, item, out float want);
                if (use == null) continue;
                var d = Db.Item(item);
                // materials: only for skills they enjoy enough to keep a working stock (otherwise they'd sell it straight back)
                if (Db.RecipesUsing.TryGetValue(item, out var uses) && !uses.Any(r => Like(a, r.Skill) > 0.5f && GameRules.MeetsRecipe(a, r))) continue;
                int cap = d.Slot != EquipSlot.None && d.Slot != EquipSlot.Ammo || d.ToolType != null ? 1 : d.Stackable ? 600 : d.Heal > 0 ? 28 : 56;
                int room = cap - a.Inv.Count(item) - a.Bank.Count(item);
                if (room <= 0) continue;
                int guide = ex.Guide(item);
                // what it's worth to them: the going rate, more if they really want it
                int worth = Math.Max(1, (int)(guide * (0.85f + 0.3f * want)));
                worth = Math.Min(worth, RestockPrice(item));
                if (restocking) room = Math.Min(room, StockRoom(a, item));
                if (room <= 0) continue;
                var asks = ex.OrdersFor(item, false).Where(o => o.Owner != a.Id && o.Price <= worth).OrderBy(o => o.Price).ToList();
                if (asks.Count > 0)
                {
                    long qty = 0; int price = 0;
                    foreach (var o in asks) { qty += o.Remaining; price = o.Price; if (qty >= room) break; }
                    int n = (int)Math.Min(Math.Min(qty, room), budget / Math.Max(1, price));
                    if (n <= 0) continue;
                    var placed = ex.Place(a, item, true, n, price, out _);
                    if (placed == null) continue;
                    budget -= (long)n * price;
                    ShopperBuys++;
                    a.Log(_s.Tick, $"Picked up {n}x {Db.ItemName(item)} at {price} on the Tradehall ({use})");
                }
                else if (bids < 2 && cap > 1 && _s.Rng.Chance(0.35 + 0.4 * a.P.Patience))
                {
                    // nothing cheap enough: leave a bid under the market and let a seller come to them
                    int low = ex.BestAsk(item)?.Price ?? guide;
                    int price = Math.Max(1, (int)Math.Min(guide * 0.97f, Math.Min(low, guide) * (0.8f + 0.1f * want + _s.Rng.Range(-0.04f, 0.04f))));
                    price = Math.Min(price, RestockPrice(item));
                    int n = (int)Math.Min(room / 2, budget / 2 / price);
                    if (n < 5) continue;
                    if (ex.Place(a, item, true, n, price, out _) == null) continue;
                    budget -= (long)n * price;
                    bids++; StandingBids++;
                }
            }
        }

        public IEnumerable<string> Report()
        {
            var watched = Items.Values.Where(p => p.SellQty + p.BuyQty > 0 || p.VolumeToday > 0).ToList();
            yield return $"Market watch: {Items.Count} items tracked, {watched.Count} active, {watched.Count(p => p.Undersold)} undersold; nudged {Nudged} adventurers, {NudgedBuysPlaced} buy offers placed from those nudges; browsing AI bought {ShopperBuys} bargains and left {StandingBids} standing bids";
            var ex = _s.Exchange;
            long all = Math.Max(1, ex.TradedUnder + ex.TradedNear + ex.TradedOver);
            yield return $"  Trades vs guide price: average {ex.PriceVsGuide / Math.Max(1, ex.PriceVsGuideQty):0.00}x; {100 * ex.TradedUnder / all}% under (<0.95x), {100 * ex.TradedNear / all}% near, {100 * ex.TradedOver / all}% over (>1.05x)";
            yield return $"  AI listings: {ex.ListedAlone:N0} only seller, {ex.ListedPatient:N0} patient, {ex.ListedHurried:N0} hurried, {ex.ListedUrgent:N0} needing coins, {ex.ListedCareless:N0} careless, {ex.ListedAtFloor:N0} held at their lowest price; under-guide trades: {ex.UnderFromAsks:N0} from cheap listings, {ex.UnderFromBids:N0} from sellers hitting low bids";
            var book = _s.State.Orders.Where(o => o.Remaining > 0).ToList();
            double AskVs(bool buy) => book.Where(o => o.Buy == buy).Select(o => o.Price / Math.Max(1.0, ex.Market(o.Item).Guide)).DefaultIfEmpty(0).Average();
            yield return $"  Open book: {book.Count(o => !o.Buy):N0} sell offers averaging {AskVs(false):0.00}x guide, {book.Count(o => o.Buy):N0} buy offers averaging {AskVs(true):0.00}x guide";
            foreach (var p in watched.Where(p => p.Undersold).OrderByDescending(p => p.SellQty).Take(6))
                yield return $"  {Db.ItemName(p.Item)}: {p.Sellers} sellers ({p.SellQty:N0}), {p.Buyers} buyers ({p.BuyQty:N0}), last trade {(p.TicksSinceTrade < 0 ? "never" : $"{p.TicksSinceTrade / (float)Simulation.TicksPerHour:0.0}h ago")}, "
                             + $"vol today {p.VolumeToday:N0}, {p.Consumers} could use it ({p.ConsumerCoins:N0} coins between them) — {p.Why}";
        }
    }
}
