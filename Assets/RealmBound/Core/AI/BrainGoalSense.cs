using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.AI
{
    public partial class Brain
    {
        Dictionary<string, List<ActivityDef>> _bySkill;

        /// <summary>
        /// Whether getting a skill to <paramref name="target"/> is something this adventurer can realistically do now: a way
        /// to train it is open at their level, and it either needs no materials (gathering, agility, thieving...) or the
        /// materials are ones they can gather themselves, already have, or can afford. Someone who doesn't care for a
        /// skill only takes it up when this holds; a beginner with no coins doesn't chase Summoning through 420 bought arrows.
        /// </summary>
        public bool Realistic(Adventurer a, string skill, long target)
        {
            if (_bySkill == null) _bySkill = Db.Activities.Where(x => x.Skill != null).GroupBy(x => x.Skill).ToDictionary(g => g.Key, g => g.ToList());
            if (!_bySkill.TryGetValue(skill, out var all)) return false;
            int lvl = a.Skills.Level(skill);
            var open = all.Where(x => x.Level <= lvl).ToList();
            if (open.Count == 0) return false;
            if (open.Any(x => x.Kind != ActivityKind.Craft)) return true;   // just go and do it
            long xpNeeded = Math.Max(1, XpTable.XpForLevel((int)Math.Min(99, target)) - a.Skills.GetXp(skill));
            long budget = a.Coins + 300;
            foreach (var x in open)
            {
                if (!Db.Recipes.TryGetValue(x.Target ?? "", out var r) || r.Xp <= 0) continue;
                long crafts = (xpNeeded + r.Xp - 1) / r.Xp;
                long cost = crafts * r.CoinCost;
                foreach (var i in r.Inputs)
                {
                    long need = crafts * i.Qty - a.Inv.Count(i.Item) - a.Bank.Count(i.Item);
                    if (need <= 0 || Obtainable(a, i.Item, int.MaxValue)) continue;   // theirs already, or they can gather it
                    // bought: from a shop, or from what's actually listed on the Tradehall (not a pile nobody is selling)
                    bool shop = Db.ShopsSelling.ContainsKey(i.Item);
                    if (!shop && (a.Ironman || _s.Exchange.AskQtyAtOrBelow(i.Item, int.MaxValue, a.Id) < need)) { cost = long.MaxValue; break; }
                    cost += need * Math.Max(1, _s.Exchange.Guide(i.Item));
                    if (cost > budget) break;
                }
                if (cost <= budget) return true;
            }
            return false;
        }
    }
}
