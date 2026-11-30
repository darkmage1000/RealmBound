using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>The single rulebook. Both the human and every AI adventurer go through these checks.</summary>
    public static class GameRules
    {
        public const int ExchangeTaxPercent = 2;
        public const int StartingCoins = 25;

        public static bool MeetsReqs(Adventurer a, List<Requirement> reqs)
        {
            if (reqs == null) return true;
            foreach (var r in reqs) if (a.Skills.Level(r.Skill) < r.Level) return false;
            return true;
        }

        public static bool CanEquip(ContentDb db, Adventurer a, ItemDef d) =>
            d != null && d.Slot != EquipSlot.None && MeetsReqs(a, d.EquipReqs);

        public static bool LocationAccessible(ContentDb db, Adventurer a, string loc)
        {
            var l = db.Locations[loc];
            return string.IsNullOrEmpty(l.RequiresQuest) || a.QuestDone(l.RequiresQuest);
        }

        /// <summary>Moves an item from inventory into its equipment slot, swapping the old one back.</summary>
        public static bool Equip(Simulation sim, Adventurer a, string itemId)
        {
            var d = sim.Db.Item(itemId);
            if (!CanEquip(sim.Db, a, d) || !a.Inv.Has(itemId)) return false;
            if (d.Slot == EquipSlot.Ammo)
            {
                int qty = a.Inv.Count(itemId);
                var old = a.Gear.Get(EquipSlot.Ammo);
                if (old == itemId) { a.Inv.Remove(itemId, qty); a.Gear.AmmoQty += qty; return true; }
                if (old != null && a.Gear.AmmoQty > 0) a.Inv.Add(sim.Db, old, a.Gear.AmmoQty);
                a.Inv.Remove(itemId, qty);
                a.Gear.Worn[EquipSlot.Ammo] = itemId; a.Gear.AmmoQty = qty;
                return true;
            }
            int freeNeeded = 0;
            var prev = a.Gear.Get(d.Slot);
            if (prev != null) freeNeeded++;
            string shieldToRemove = null;
            if (d.TwoHanded && a.Gear.Get(EquipSlot.Shield) != null) { shieldToRemove = a.Gear.Get(EquipSlot.Shield); freeNeeded++; }
            if (d.Slot == EquipSlot.Shield && a.Gear.Def(sim.Db, EquipSlot.Weapon)?.TwoHanded == true) freeNeeded++;
            a.Inv.Remove(itemId, 1);
            if (a.Inv.FreeSlots < freeNeeded) { a.Inv.Add(sim.Db, itemId, 1); return false; }
            if (prev != null) a.Inv.Add(sim.Db, prev, 1);
            if (shieldToRemove != null) { a.Inv.Add(sim.Db, shieldToRemove, 1); a.Gear.Worn.Remove(EquipSlot.Shield); }
            if (d.Slot == EquipSlot.Shield && a.Gear.Def(sim.Db, EquipSlot.Weapon)?.TwoHanded == true)
            { a.Inv.Add(sim.Db, a.Gear.Get(EquipSlot.Weapon), 1); a.Gear.Worn.Remove(EquipSlot.Weapon); }
            a.Gear.Worn[d.Slot] = itemId;
            if (d.Slot == EquipSlot.Weapon) a.PreferredStyle = d.WeaponStyle == CombatStyle.None ? CombatStyle.Melee : d.WeaponStyle;
            return true;
        }

        public static bool Unequip(Simulation sim, Adventurer a, EquipSlot slot)
        {
            var id = a.Gear.Get(slot);
            if (id == null) return false;
            if (slot == EquipSlot.Ammo)
            {
                if (a.Inv.Add(sim.Db, id, a.Gear.AmmoQty) <= 0) return false;
                a.Gear.Worn.Remove(slot); a.Gear.AmmoQty = 0; return true;
            }
            if (a.Inv.FreeSlots <= 0) return false;
            a.Inv.Add(sim.Db, id, 1); a.Gear.Worn.Remove(slot);
            return true;
        }

        // ---------------- tools ----------------
        /// <summary>Best usable tool carried (inventory or wielded).</summary>
        public static ItemDef CarriedTool(ContentDb db, Adventurer a, string toolType)
        {
            if (string.IsNullOrEmpty(toolType)) return null;
            ItemDef best = null;
            foreach (var s in a.Inv.Slots) Consider(db.Item(s.Id));
            Consider(a.Gear.Def(db, EquipSlot.Weapon));
            return best;
            void Consider(ItemDef d)
            {
                if (d == null || d.ToolType != toolType) return;
                if (d.EquipReqs.Count > 0 && d.Slot == EquipSlot.Weapon && d.Category == "tool" && !MeetsReqs(a, d.EquipReqs)) return;
                if (best == null || d.ToolTier > best.ToolTier) best = d;
            }
        }

        /// <summary>Best usable tool owned anywhere (for planning).</summary>
        public static ItemDef OwnedTool(ContentDb db, Adventurer a, string toolType)
        {
            var best = CarriedTool(db, a, toolType);
            foreach (var s in a.Bank.Slots)
            {
                var d = db.Item(s.Id);
                if (d == null || d.ToolType != toolType) continue;
                if (d.Category == "tool" && !MeetsReqs(a, d.EquipReqs)) continue;
                if (best == null || d.ToolTier > best.ToolTier) best = d;
            }
            return best;
        }

        /// <summary>Best tool of a type the adventurer is allowed to use, among all items in content.</summary>
        public static ItemDef BestUsableToolInGame(ContentDb db, Adventurer a, string toolType) =>
            db.Items.Values.Where(d => d.ToolType == toolType && (d.Category != "tool" || MeetsReqs(a, d.EquipReqs)))
                .OrderByDescending(d => d.ToolTier).FirstOrDefault();

        // ---------------- gathering ----------------
        public static int ProductIndexFor(ResourceNodeDef n, int level, Util.Rng rng)
        {
            // Fishing spots hold several fish; the best ones you qualify for are rolled more often.
            if (n.Products.Count <= 1) return 0;
            var eligible = new List<int>();
            for (int i = 0; i < n.Products.Count; i++)
                if (i >= n.ProductLevels.Count || n.ProductLevels[i] <= level) eligible.Add(i);
            if (eligible.Count == 0) return 0;
            var w = eligible.Select((idx, k) => 1f + k * 0.6f).ToList();
            return eligible[rng.WeightedIndex(w)];
        }

        public static float GatherChance(ResourceNodeDef n, int level, int toolTier)
        {
            float c = n.BaseChance + (level - n.Level) * n.LevelScaling + Math.Max(0, toolTier - 1) * n.ToolScaling;
            return Math.Max(0.04f, Math.Min(0.92f, c));
        }

        public static int ProductXp(ResourceNodeDef n, int idx) => idx < n.ProductXp.Count ? n.ProductXp[idx] : (n.ProductXp.Count > 0 ? n.ProductXp[0] : 10);

        /// <summary>Estimated xp/hour including banking overhead.</summary>
        public static float GatherXpPerHour(ContentDb db, Adventurer a, ResourceNodeDef n, int toolTier)
        {
            int lvl = a.Skills.Level(n.Skill);
            float p = GatherChance(n, lvl, toolTier);
            float perTick = p / n.AttemptTicks;
            float xp = ProductXp(n, 0);
            return perTick * xp * Simulation.TicksPerHour * 0.8f;
        }

        // ---------------- combat ----------------
        public static CombatStyle StyleOf(ContentDb db, Adventurer a)
        {
            if (a.IsHuman && a.SelectedStyle.HasValue) return a.SelectedStyle.Value;
            var w = a.Gear.Def(db, EquipSlot.Weapon);
            if (w != null && w.WeaponStyle == CombatStyle.Ranged) return CombatStyle.Ranged;
            if (w != null && w.WeaponStyle == CombatStyle.Magic) return CombatStyle.Magic;
            if (a.AutoSpell != null && (w == null || w.WeaponStyle == CombatStyle.Magic)) return CombatStyle.Magic;
            return CombatStyle.Melee;
        }

        /// <summary>Resolve the attack that can actually be made with the current equipment and supplies.</summary>
        public static bool CombatReady(ContentDb db, Adventurer a, out CombatStyle style, out SpellDef spell, out string reason)
        {
            style = StyleOf(db, a);
            spell = null;
            reason = null;
            var weapon = a.Gear.Def(db, EquipSlot.Weapon);
            if (style == CombatStyle.Ranged)
            {
                if (weapon?.WeaponStyle != CombatStyle.Ranged) reason = "Equip a bow to use Ranged.";
                else if (!CanUseRanged(db, a)) reason = $"Equip arrows compatible with your {weapon.Name.ToLowerInvariant()}.";
            }
            else if (style == CombatStyle.Melee && weapon?.WeaponStyle == CombatStyle.Ranged)
                reason = "Switch weapons or unequip your bow to use Melee.";
            else if (style == CombatStyle.Magic)
            {
                if (a.AutoSpell != null) db.Spells.TryGetValue(a.AutoSpell, out spell);
                if (weapon != null && weapon.WeaponStyle != CombatStyle.Magic)
                    reason = "Equip a staff or leave your weapon slot empty to cast.";
                else if (a.IsHuman && a.AutoSpell != null)
                {
                    if (spell == null) reason = "Choose a spell from the spellbook.";
                    else if (spell.Level > a.Skills.Level(SkillIds.Magic)) reason = $"{spell.Name} requires Magic level {spell.Level}.";
                    else if (!HasRunesFor(db, a, spell, 1)) reason = $"You need more runes for {spell.Name}.";
                }
                else if (spell == null || spell.Level > a.Skills.Level(SkillIds.Magic) || !HasRunesFor(db, a, spell, 1))
                {
                    spell = BestSpell(db, a, true);
                    if (spell == null) reason = "You don't have the runes to cast a spell.";
                }
            }
            return reason == null;
        }

        public static string OffenceSkill(Adventurer a, CombatStyle s) =>
            s == CombatStyle.Ranged ? SkillIds.Ranged : s == CombatStyle.Magic ? SkillIds.Magic : SkillIds.Attack;

        public static string CombatXpSkill(Adventurer a, CombatStyle style)
        {
            if (style == CombatStyle.Melee && (a.TrainingFocus == SkillIds.Strength || a.TrainingFocus == SkillIds.Defense)) return a.TrainingFocus;
            return OffenceSkill(a, style);
        }

        public static int AttackRoll(ContentDb db, Adventurer a, CombatStyle s)
        {
            int lvl, bonus;
            if (s == CombatStyle.Ranged) { lvl = a.Skills.Level(SkillIds.Ranged); bonus = a.Gear.Sum(db, d => d.RangedBonus); }
            else if (s == CombatStyle.Magic) { lvl = a.Skills.Level(SkillIds.Magic); bonus = a.Gear.Sum(db, d => d.MagicBonus); }
            else { lvl = a.Skills.Level(SkillIds.Attack); bonus = a.Gear.Sum(db, d => d.AttackBonus); }
            return (lvl + 8) * (bonus + 64);
        }

        public static int DefenseRoll(ContentDb db, Adventurer a, CombatStyle incoming)
        {
            int lvl = a.Skills.Level(SkillIds.Defense);
            int bonus = incoming == CombatStyle.Ranged ? a.Gear.Sum(db, d => d.DefRanged)
                : incoming == CombatStyle.Magic ? a.Gear.Sum(db, d => d.DefMagic) : a.Gear.Sum(db, d => d.DefMelee);
            if (incoming == CombatStyle.Magic) lvl = (int)(lvl * 0.3 + a.Skills.Level(SkillIds.Magic) * 0.7);
            return (lvl + 9) * (Math.Max(-60, bonus) + 64);
        }

        public static int MaxHit(ContentDb db, Adventurer a, CombatStyle s, SpellDef spell)
        {
            if (s == CombatStyle.Magic) return spell == null ? 0 : spell.MaxHit + a.Skills.Level(SkillIds.Magic) / 20;
            int lvl, bonus;
            if (s == CombatStyle.Ranged)
            {
                lvl = a.Skills.Level(SkillIds.Ranged);
                bonus = a.Gear.Def(db, EquipSlot.Ammo)?.RangedStrength ?? 0;
            }
            else { lvl = a.Skills.Level(SkillIds.Strength); bonus = a.Gear.Sum(db, d => d.StrengthBonus); }
            return 1 + (lvl + 8) * (bonus + 64) / 640;
        }

        public static int MonsterAttackRoll(MonsterDef m)
        {
            int lvl = m.AttackStyle == CombatStyle.Ranged ? m.Ranged : m.AttackStyle == CombatStyle.Magic ? m.Magic : m.Attack;
            return (lvl + 8) * (m.AttackBonus + 64);
        }

        public static int MonsterDefenseRoll(MonsterDef m, CombatStyle incoming)
        {
            int bonus = incoming == CombatStyle.Ranged ? m.DefRanged : incoming == CombatStyle.Magic ? m.DefMagic : m.DefMelee;
            int lvl = incoming == CombatStyle.Magic ? m.Magic : m.Defense;
            return (lvl + 9) * (Math.Max(-60, bonus) + 64);
        }

        public static float HitChance(int atk, int def) => Math.Max(0.05f, Math.Min(0.95f, atk / (float)(atk + def)));

        public static SpellDef BestSpell(ContentDb db, Adventurer a, bool requireRunes, bool includeBank = false)
        {
            SpellDef best = null;
            foreach (var s in db.SpellList)
            {
                if (s.Level > a.Skills.Level(SkillIds.Magic)) continue;
                if (requireRunes && !HasRunesFor(db, a, s, 1, includeBank)) continue;
                best = s;
            }
            return best;
        }

        public static string StaffRune(ContentDb db, Adventurer a) => a.Gear.Def(db, EquipSlot.Weapon)?.ProvidesRune;

        public static bool HasRunesFor(ContentDb db, Adventurer a, SpellDef s, int casts, bool includeBank = false)
        {
            var staff = StaffRune(db, a);
            foreach (var r in s.Runes)
            {
                if (r.Item == staff) continue;
                int have = a.Inv.Count(r.Item) + (includeBank ? a.Bank.Count(r.Item) : 0);
                if (have < r.Qty * casts) return false;
            }
            return true;
        }

        public static void ConsumeRunes(ContentDb db, Adventurer a, SpellDef s)
        {
            var staff = StaffRune(db, a);
            foreach (var r in s.Runes) if (r.Item != staff) a.Inv.Remove(r.Item, r.Qty);
        }

        public static bool CanUseRanged(ContentDb db, Adventurer a)
        {
            var bow = a.Gear.Def(db, EquipSlot.Weapon);
            var ammo = a.Gear.Def(db, EquipSlot.Ammo);
            return bow != null && bow.WeaponStyle == CombatStyle.Ranged && ammo != null && ammo.AmmoClass == bow.AmmoClass
                   && ammo.AmmoTier <= bow.AmmoTier && a.Gear.AmmoQty > 0;
        }

        /// <summary>Rough estimate of fight outcome used by AI planning (not by resolution).</summary>
        public static void EstimateFight(ContentDb db, Adventurer a, MonsterDef m, out float ticksToKill, out float damageTakenPerKill)
        {
            var style = StyleOf(db, a);
            var spell = style == CombatStyle.Magic ? db.Spells.Values.FirstOrDefault(s => s.Id == a.AutoSpell) ?? BestSpell(db, a, false) : null;
            float pHit = HitChance(AttackRoll(db, a, style), MonsterDefenseRoll(m, style));
            int max = Math.Max(1, MaxHit(db, a, style, spell));
            int speed = a.Gear.Def(db, EquipSlot.Weapon)?.AttackSpeed ?? 4;
            float dpt = pHit * (max / 2f) / speed;
            ticksToKill = m.Hitpoints / Math.Max(0.01f, dpt);
            float mHit = HitChance(MonsterAttackRoll(m), DefenseRoll(db, a, m.AttackStyle));
            float mDpt = mHit * (m.MaxHit / 2f) / m.AttackSpeed;
            damageTakenPerKill = mDpt * ticksToKill;
        }

        public static string BestFood(ContentDb db, Inventory inv)
        {
            string best = null; int heal = 0;
            foreach (var s in inv.Slots)
            {
                var d = db.Item(s.Id);
                if (d != null && d.Heal > 0 && (best == null || d.Heal < heal)) { best = s.Id; heal = d.Heal; } // eat smallest first
            }
            return best;
        }

        public static int FoodCount(ContentDb db, Inventory inv)
        {
            int c = 0; foreach (var s in inv.Slots) if ((db.Item(s.Id)?.Heal ?? 0) > 0) c += s.Qty; return c;
        }

        // ---------------- recipes ----------------
        public static int MaxCraftable(Adventurer a, RecipeDef r, Inventory inv)
        {
            int max = int.MaxValue;
            foreach (var i in r.Inputs) max = Math.Min(max, inv.Count(i.Item) / Math.Max(1, i.Qty));
            if (r.CoinCost > 0) max = Math.Min(max, inv.Count("coins") / r.CoinCost);
            return max == int.MaxValue ? 0 : max;
        }

        public static float CraftFailChance(RecipeDef r, int level)
        {
            if (r.FailChanceAtLevel <= 0 || r.NoFailLevel <= r.Level) return 1f - r.SuccessChance;
            if (level >= r.NoFailLevel) return 0f;
            float t = (level - r.Level) / (float)(r.NoFailLevel - r.Level);
            return Math.Max(0, r.FailChanceAtLevel * (1 - t));
        }

        public static bool HasRecipeTool(ContentDb db, Adventurer a, RecipeDef r) =>
            string.IsNullOrEmpty(r.Tool) || CarriedTool(db, a, r.Tool) != null;

        public static string StationLocationFor(ContentDb db, Adventurer a, RecipeDef r, string from)
        {
            if (r.Station == "none") return null;
            if (!db.StationLocations.TryGetValue(r.Station, out var locs)) return null;
            return db.NearestOf(from ?? db.SpawnLocation, locs.Where(l => LocationAccessible(db, a, l.Id)).Select(l => l.Id));
        }
    }
}
