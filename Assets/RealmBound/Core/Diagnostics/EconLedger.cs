using System.Collections.Generic;
using RealmBound.Core.Model;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>
    /// Running economy counters for validation (not saved): what was produced and used up, item by item,
    /// what adventurers spent coins on (by the skill they were training), and how long Tradehall orders waited to fill.
    /// </summary>
    public class EconLedger
    {
        public readonly Dictionary<string, long> Produced = new Dictionary<string, long>();   // gathered, looted, crafted
        public readonly Dictionary<string, long> Consumed = new Dictionary<string, long>();   // crafted away, eaten, fired, offered, delivered
        public readonly Dictionary<string, long> SoldToShops = new Dictionary<string, long>();
        public readonly Dictionary<string, long> SpentBySkill = new Dictionary<string, long>(); // coins paid to the Tradehall, NPC shops and crafting fees
        public readonly Dictionary<string, long> SpentByArchetype = new Dictionary<string, long>();
        public readonly Dictionary<string, long> BoughtByArchetype = new Dictionary<string, long>();   // items bought on the Tradehall
        public readonly HashSet<int> TradehallBuyers = new HashSet<int>();
        public long BuyQtyFilled, SellQtyFilled, Trades;
        public double BuyWaitTicks, SellWaitTicks;                                             // quantity-weighted

        static void Add(Dictionary<string, long> d, string k, long q) { if (q == 0 || k == null) return; d[k] = (d.TryGetValue(k, out var v) ? v : 0) + q; }

        public void Made(string item, long qty) { if (item != "coins") Add(Produced, item, qty); }
        public void Used(string item, long qty) { if (item != "coins") Add(Consumed, item, qty); }
        public void ToShop(string item, long qty) => Add(SoldToShops, item, qty);

        /// <summary>Coins spent, filed under what the adventurer was working towards.</summary>
        public void Spent(Adventurer a, long coins)
        {
            var g = a?.Current;
            string key = g == null ? "other" : !string.IsNullOrEmpty(g.Skill) ? g.Skill : g.Kind.ToString();
            Add(SpentBySkill, key, coins);
            if (a != null && !a.IsHuman) Add(SpentByArchetype, a.Archetype.ToString(), coins);
        }

        public void BoughtOnTradehall(Adventurer a, long qty)
        {
            if (a == null || a.IsHuman || qty <= 0) return;
            TradehallBuyers.Add(a.Id);
            Add(BoughtByArchetype, a.Archetype.ToString(), qty);
        }

        public void Filled(long buyWait, long sellWait, int qty)
        {
            Trades++;
            BuyQtyFilled += qty; SellQtyFilled += qty;
            BuyWaitTicks += (double)buyWait * qty; SellWaitTicks += (double)sellWait * qty;
        }

        public void Reset()
        {
            Produced.Clear(); Consumed.Clear(); SoldToShops.Clear(); SpentBySkill.Clear(); SpentByArchetype.Clear(); BoughtByArchetype.Clear(); TradehallBuyers.Clear();
            BuyQtyFilled = SellQtyFilled = Trades = 0; BuyWaitTicks = SellWaitTicks = 0;
        }
    }
}
