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
            var undersold = Items.Values.Where(p => p.Undersold && p.BestAsk > 0).ToList();
            if (undersold.Count == 0 || Db.ExchangeLocation == null) return;
            foreach (var a in _s.State.Adventurers)
            {
                if (a.IsHuman || a.Ironman || !a.KnownLocations.Contains(Db.ExchangeLocation)) continue;
                foreach (var p in undersold)
                {
                    var use = UseFor(a, p.Item, out float want);
                    if (use == null) continue;
                    p.Consumers++; p.ConsumerCoins += a.Coins;
                    if (a.Coins < p.BestAsk * 3L || p.BestAsk > a.Coins * 0.25f) continue;   // only what they can comfortably afford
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
                var r = uses.Where(x => a.Skills.Level(x.Skill) >= x.Level && a.Skills.Level(x.Skill) < 99)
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
            var d = Db.Item(item);
            int ask = Math.Max(1, _s.Exchange.BestAsk(item)?.Price ?? _s.Exchange.Guide(item));
            int listed = (int)Math.Min(int.MaxValue, _s.Exchange.OrdersFor(item, false).Where(o => o.Owner != a.Id).Sum(o => (long)o.Remaining));
            int batch = d.Slot != EquipSlot.None && d.Slot != EquipSlot.Ammo || d.ToolType != null ? 1 : d.Stackable ? 300 : 28;
            int afford = (int)Math.Min(int.MaxValue, (long)(a.Coins * 0.25) / ask);
            return Math.Max(0, Math.Min(batch, Math.Min(listed, afford)));
        }

        public IEnumerable<string> Report()
        {
            var watched = Items.Values.Where(p => p.SellQty + p.BuyQty > 0 || p.VolumeToday > 0).ToList();
            yield return $"Market watch: {Items.Count} items tracked, {watched.Count} active, {watched.Count(p => p.Undersold)} undersold; nudged {Nudged} adventurers, {NudgedBuysPlaced} buy offers placed from those nudges";
            foreach (var p in watched.Where(p => p.Undersold).OrderByDescending(p => p.SellQty).Take(6))
                yield return $"  {Db.ItemName(p.Item)}: {p.Sellers} sellers ({p.SellQty:N0}), {p.Buyers} buyers ({p.BuyQty:N0}), last trade {(p.TicksSinceTrade < 0 ? "never" : $"{p.TicksSinceTrade / (float)Simulation.TicksPerHour:0.0}h ago")}, "
                             + $"vol today {p.VolumeToday:N0}, {p.Consumers} could use it ({p.ConsumerCoins:N0} coins between them) — {p.Why}";
        }
    }
}
