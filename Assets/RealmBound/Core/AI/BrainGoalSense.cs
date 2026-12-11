using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.AI
{
    public partial class Brain
    {
        Dictionary<string, List<ActivityDef>> _bySkill;

        /// <summary>
        /// Production skills they could train on what they already own: for each, the open recipe that makes the most XP
        /// from the materials in their pack and bank (at least a working batch). Like a player who mines a load, then smiths it.
        /// </summary>
        public List<(string skill, ActivityDef act, int crafts, double xp)> HaulWork(Adventurer a) => Haul(a, false);

        /// <summary>
        /// Materials in the bank they can't work yet: the smallest step up a production skill (within 20 levels) that opens
        /// a recipe for them. Ore they mined faster than they smith is a reason to train Smithing, not to sell the ore.
        /// </summary>
        public List<(string skill, ActivityDef act, int crafts, double xp)> HaulToGrowInto(Adventurer a) => Haul(a, true);

        List<(string skill, ActivityDef act, int crafts, double xp)> Haul(Adventurer a, bool ahead)
        {
            if (_bySkill == null) _bySkill = Db.Activities.Where(x => x.Skill != null).GroupBy(x => x.Skill).ToDictionary(g => g.Key, g => g.ToList());
            var res = new List<(string, ActivityDef, int, double)>();
            foreach (var sk in Db.SkillList)
            {
                if (sk.Category != SkillCategory.Production || a.Skills.Level(sk.Id) >= 99 || !_bySkill.TryGetValue(sk.Id, out var acts)) continue;
                ActivityDef best = null; int bestN = 0; double bestXp = 0;
                foreach (var x in acts)
                {
                    if (x.Kind != ActivityKind.Craft || !Db.Recipes.TryGetValue(x.Target ?? "", out var r) || r.Xp <= 0 || r.Inputs.Count == 0) continue;
                    if (ahead ? GameRules.MeetsRecipe(a, r) || r.Level > a.Skills.Level(sk.Id) + 20 || !string.IsNullOrEmpty(r.Skill2) && a.Skills.Level(r.Skill2) < r.Level2 : !GameRules.MeetsRecipe(a, r)) continue;
                    if (GameRules.IsFurniture(r) || !ahead && r.Station != "none" && GameRules.StationLocationFor(Db, a, r, a.Location) == null) continue;
                    int n = int.MaxValue;
                    foreach (var i in r.Inputs) n = Math.Min(n, (a.Inv.Count(i.Item) + a.Bank.Count(i.Item)) / Math.Max(1, i.Qty));
                    if (r.CoinCost > 0) n = (int)Math.Min(n, a.Coins / r.CoinCost);
                    if (n < 24) continue;
                    double xp = ahead ? -r.Level : (double)n * r.Xp;   // growing into it: the nearest recipe up
                    if (best == null || xp > bestXp) { best = x; bestN = n; bestXp = xp; }
                }
                if (best != null) res.Add((sk.Id, best, bestN, bestXp));
            }
            return res;
        }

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
