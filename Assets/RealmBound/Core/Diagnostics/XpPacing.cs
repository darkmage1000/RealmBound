using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>
    /// Time-to-99 calculator. For every skill and level it finds the best method an efficient player can use
    /// (with the real success, tool, failure, inventory and banking-trip rules) and integrates hours over the curve.
    /// Used to tune per-skill XpRates toward RuneScape-like pacing.
    /// </summary>
    public static class XpPacing
    {
        /// <summary>Target hours from level 1 to 99 for an efficient (not extreme) player, modelled on RuneScape norms.</summary>
        public static readonly Dictionary<string, double> TargetHours = new Dictionary<string, double>
        {
            { "attack", 100 }, { "strength", 100 }, { "defense", 100 }, { "ranged", 85 }, { "magic", 75 },
            { "mining", 150 }, { "woodcutting", 125 }, { "fishing", 130 }, { "smithing", 65 }, { "cooking", 50 },
            { "crafting", 70 }, { "fletching", 45 }, { "prayer", 45 }, { "agility", 160 }, { "thieving", 90 },
            { "farming", 90 }, { "hunter", 110 }, { "firemaking", 45 }, { "herbalism", 55 }, { "runebinding", 180 },
            { "slaying", 160 }, { "construction", 60 }, { "summoning", 90 }, { "divination", 150 }, { "invention", 110 },
            { "archaeology", 140 }, { "necromancy", 100 }, { "delving", 120 }, { "sailing", 130 },
        };

        public class Row
        {
            public string Skill;
            public double Hours50, Hours70, Hours99, XpHr99;
            public string Method99;
            public double Target;
            public double SuggestedRate;
        }

        const int Inventory = 26;   // carried slots after tools

        public static List<Row> Compute(ContentDb db)
        {
            var rows = new List<Row>();
            foreach (var sk in db.SkillList)
            {
                if (sk.Id == SkillIds.Constitution) continue;
                double h = 0, h50 = 0, h70 = 0; string m99 = ""; double r99 = 0;
                for (int l = 1; l < 99; l++)
                {
                    var (rate, name) = Best(db, sk.Id, l);
                    if (rate <= 0) { h = double.PositiveInfinity; m99 = $"no method at level {l}"; break; }
                    h += (XpTable.XpForLevel(l + 1) - XpTable.XpForLevel(l)) / rate;
                    if (l == 49) h50 = h;
                    if (l == 69) h70 = h;
                    if (l == 98) { m99 = name; r99 = rate; }
                }
                double target = TargetHours.TryGetValue(sk.Id, out var t) ? t : 0;
                rows.Add(new Row
                {
                    Skill = sk.Id, Hours50 = h50, Hours70 = h70, Hours99 = h, XpHr99 = r99, Method99 = m99, Target = target,
                    SuggestedRate = target > 0 && !double.IsInfinity(h) ? db.XpRate(sk.Id) * h / target : db.XpRate(sk.Id)
                });
            }
            return rows;
        }

        public static string Report(ContentDb db)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{"Skill",-12} {"to 50",7} {"to 70",7} {"to 99",8} {"target",7}  {"xp/h @98",9}  rate→suggested   best method at 98");
            foreach (var r in Compute(db))
                sb.AppendLine($"{r.Skill,-12} {r.Hours50,6:0}h {r.Hours70,6:0}h {r.Hours99,7:0}h {r.Target,6:0}h  {r.XpHr99,9:N0}  {db.XpRate(r.Skill),4:0.00}→{r.SuggestedRate,4:0.00}   {r.Method99}");
            return sb.ToString();
        }

        /// <summary>Every method for one skill at one level, best first (for tuning content).</summary>
        public static string Detail(ContentDb db, string skill, int lvl)
        {
            var all = new List<(double rate, string name)>();
            Best(db, skill, lvl, (r, n) => all.Add((r, n)));
            var sb = new StringBuilder(); sb.AppendLine($"{skill} at level {lvl}:");
            foreach (var (r, n) in all.OrderByDescending(x => x.rate).Take(12)) sb.AppendLine($"  {r,9:N0} xp/h  {n}");
            return sb.ToString();
        }

        // ---------------- best method at a level ----------------
        static (double rate, string name) Best(ContentDb db, string skill, int lvl, Action<double, string> each = null)
        {
            double best = 0; string name = "";
            void Consider(double r, string n) { each?.Invoke(r, n); if (r > best) { best = r; name = n; } }
            var cat = db.Skills[skill].Category;
            if (skill == SkillIds.Attack || skill == SkillIds.Strength || skill == SkillIds.Defense || skill == SkillIds.Ranged || skill == SkillIds.Magic)
            {
                foreach (var a in db.Activities.Where(x => x.Kind == ActivityKind.Combat))
                    Consider(CombatRate(db, skill, lvl, db.Monsters[a.Target]), db.Monsters[a.Target].Name);
                return (best, name);
            }
            if (skill == GameRules.SlayingSkill)
            {
                // task kills give the monster's life points as xp, plus a completion bonus (5x one kill, ~20-kill tasks)
                foreach (var a in db.Activities.Where(x => x.Kind == ActivityKind.Combat))
                {
                    var m = db.Monsters[a.Target];
                    if (m.SlayLevel > lvl) continue;
                    double kills = CombatRate(db, SkillIds.Attack, lvl, m) / (m.Hitpoints * 4.0 * db.XpRate(SkillIds.Attack));
                    Consider(kills * m.Hitpoints * db.XpRate(skill) * 1.25 * 0.85, m.Name + " (task)");
                }
                return (best, name);
            }
            foreach (var loc in db.LocationList)
                foreach (var np in loc.Nodes)
                {
                    var n = db.Nodes[np.Node];
                    if (n.Skill == skill && n.Level <= lvl) Consider(GatherRate(db, n, loc, np.Count, lvl), $"{n.Name} ({loc.Name})");
                }
            // recipes that only work a node's haul on the spot are counted with the gathering, not on their own
            var spot = new HashSet<RecipeDef>(db.Nodes.Values.Select(n => GameRules.SpotRecipe(db, n)).Where(r => r != null));
            foreach (var rc in db.Recipes.Values)
                if (rc.Skill == skill && rc.Level <= lvl && !spot.Contains(rc)) Consider(CraftRate(db, rc, lvl), db.Pretty(rc));
            return (best, name);
        }

        static double Trip(ContentDb db, string loc)
        {
            if (loc == null) return 8;
            var bank = db.NearestOf(loc, db.BankLocations.Concat(db.ExchangeLocations));
            return 2 * db.Distance(loc, bank) / Simulation.TravelMetersPerTick + 8;
        }

        static double GatherRate(ContentDb db, ResourceNodeDef n, LocationDef loc, int count, int lvl)
        {
            int tier = 1;
            if (!string.IsNullOrEmpty(n.ToolType))
            {
                var tools = db.Items.Values.Where(d => d.ToolType == n.ToolType && d.EquipReqs.All(r => r.Skill != n.Skill || r.Level <= lvl)).ToList();
                if (tools.Count == 0) return 0;
                tier = tools.Max(d => d.ToolTier);
            }
            double p = GameRules.GatherChance(n, lvl, tier);
            // product mix, weighted like GameRules.ProductIndexFor
            var elig = Enumerable.Range(0, n.Products.Count).Where(i => i >= n.ProductLevels.Count || n.ProductLevels[i] <= lvl).ToList();
            double wsum = 0, xp = 0, qty = 0;
            if (elig.Count == 0) { xp = GameRules.ProductXp(n, 0); qty = 0; }
            for (int k = 0; k < elig.Count; k++)
            {
                double w = 1 + k * 0.6; wsum += w;
                xp += w * GameRules.ProductXp(n, elig[k]);
                qty += w * (elig[k] < n.ProductQty.Count ? Math.Max(1, n.ProductQty[elig[k]]) : 1) * (n.Products[elig[k]] == "coins" ? 0 : 1);
            }
            if (wsum > 0) { xp /= wsum; qty /= wsum; }
            double ticksPer = n.AttemptTicks / p + (n.HasStock ? 2 * n.EmptiesPerHaul : n.DepleteChance > 0.5 ? 2 : 0);
            // a solo player rotating between nodes can't beat their respawn
            if (n.EmptiesPerHaul > 0 && count > 0) ticksPer = Math.Max(ticksPer, n.RespawnTicks * n.EmptiesPerHaul / count);
            bool stacks = elig.All(i => n.Products[i] == "coins" || db.Item(n.Products[i]).Stackable);
            if (qty <= 0 || stacks) return xp / ticksPer * Simulation.TicksPerHour;   // laps, coins, stackable products (no bank trips)
            double perTrip = Inventory / qty;
            var spot = GameRules.SpotRecipe(db, n);
            if (spot != null && spot.Level <= lvl)
            {
                // the haul is worked on the spot instead of banked: harvest a packful, then work it all
                double units = qty / spot.Inputs[0].Qty;
                double fail = GameRules.CraftFailChance(spot, lvl);
                return (xp + units * spot.Xp * (1 - fail)) / (ticksPer + units * spot.Ticks) * Simulation.TicksPerHour;
            }
            return xp * perTrip / (perTrip * ticksPer + Trip(db, loc.Id)) * Simulation.TicksPerHour;
        }

        static double CraftRate(ContentDb db, RecipeDef rc, int lvl)
        {
            if (rc.Station != "none" && !db.StationLocations.ContainsKey(rc.Station)) return 0;
            double fail = GameRules.CraftFailChance(rc, lvl);
            int slots = rc.Inputs.Sum(i => db.Item(i.Item).Stackable ? 0 : i.Qty);
            int outSlots = rc.Outputs.Sum(o => db.Item(o.Item).Stackable ? 0 : o.Qty);
            double units = Inventory / (double)Math.Max(1, Math.Max(slots, outSlots));
            if (slots == 0 && outSlots == 0) units = 200;   // all stackable (e.g. arrows)
            string loc = rc.Station == "none" ? null : db.StationLocations[rc.Station][0].Id;
            return rc.Xp * (1 - fail) * units / (units * rc.Ticks + Trip(db, loc)) * Simulation.TicksPerHour;
        }

        static double CombatRate(ContentDb db, string skill, int lvl, MonsterDef m)
        {
            var a = new Adventurer();
            foreach (var s in SkillIds.Combat) a.Skills.Xp[s] = XpTable.XpForLevel(lvl);
            a.Skills.Xp[SkillIds.Constitution] = XpTable.XpForLevel(Math.Max(10, lvl));
            var style = skill == SkillIds.Ranged ? CombatStyle.Ranged : skill == SkillIds.Magic ? CombatStyle.Magic : CombatStyle.Melee;
            // best gear the level allows, leaving out rare-drop uniques (pacing is for the normal path)
            var rares = new HashSet<string>(db.Monsters.Values.SelectMany(x => x.Rare).Select(x => x.Item));
            foreach (var slot in new[] { EquipSlot.Weapon, EquipSlot.Head, EquipSlot.Body, EquipSlot.Legs, EquipSlot.Shield, EquipSlot.Hands, EquipSlot.Feet, EquipSlot.Neck, EquipSlot.Cape })
            {
                var cands = db.Items.Values.Where(d => d.Slot == slot && !rares.Contains(d.Id) && d.Category != "cosmetic" && d.Category != "tool" && GameRules.MeetsReqs(a, d.EquipReqs)
                                                       && (slot != EquipSlot.Weapon || d.WeaponStyle == style)).ToList();
                if (slot == EquipSlot.Shield && style == CombatStyle.Ranged) continue;
                var pick = cands.OrderByDescending(d => AI.Brain.GearScore(d, style)).FirstOrDefault();
                if (pick != null) a.Gear.Worn[slot] = pick.Id;
            }
            SpellDef spell = null;
            if (style == CombatStyle.Ranged)
            {
                var bow = a.Gear.Def(db, EquipSlot.Weapon); if (bow == null) return 0;
                var ammo = db.Items.Values.Where(d => d.AmmoClass == bow.AmmoClass && d.Slot == EquipSlot.Ammo && d.AmmoTier <= bow.AmmoTier && GameRules.MeetsReqs(a, d.EquipReqs)).OrderByDescending(d => d.RangedStrength).FirstOrDefault();
                if (ammo == null) return 0;
                a.Gear.Worn[EquipSlot.Ammo] = ammo.Id; a.Gear.AmmoQty = 1000;
            }
            if (style == CombatStyle.Magic) { spell = GameRules.BestSpell(db, a, false); if (spell == null) return 0; }
            float pHit = GameRules.HitChance(GameRules.AttackRoll(db, a, style, spell), GameRules.MonsterDefenseRoll(m, style));
            int max = Math.Max(1, GameRules.MaxHit(db, a, style, spell));
            int speed = style == CombatStyle.Magic ? spell.Speed : a.Gear.Def(db, EquipSlot.Weapon)?.AttackSpeed ?? 4;
            double dpt = pHit * (max / 2.0) / speed;
            double killTicks = m.Hitpoints / Math.Max(0.001, dpt) + 4;          // + finding the next target
            double xpPerKill = m.Hitpoints * (style == CombatStyle.Magic ? 2 : 4) * db.XpRate(skill)
                               + (style == CombatStyle.Magic ? spell.Xp * (killTicks / speed) : 0);
            if (skill == SkillIds.Defense)
            {
                // the Defence XP for being attacked comes on top of the melee Defence focus
                float mh = GameRules.HitChance(GameRules.MonsterAttackRoll(m), GameRules.DefenseRoll(db, a, m.AttackStyle));
                double landed = mh * m.MaxHit / (m.MaxHit + 1.0);
                xpPerKill += killTicks / Math.Max(1, m.AttackSpeed) * (landed * GameRules.BlockXp(db, m, false) + (1 - landed) * GameRules.BlockXp(db, m, true));
            }
            double rate = xpPerKill / killTicks * Simulation.TicksPerHour;
            return rate * 0.85;   // eating, banking for food, occasional deaths
        }
    }
}
