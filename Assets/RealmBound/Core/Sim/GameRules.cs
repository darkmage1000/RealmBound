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

        // ---------------- hostile monsters, disguises, tutors, ferries ----------------
        public static bool Wearing(Adventurer a, string item) => item != null && a.Gear.Worn.ContainsValue(item);

        /// <summary>A hostile or aggressive monster goes for anyone under twice its combat level, unless they wear its disguise.</summary>
        public static bool WillAggro(ContentDb db, Adventurer a, MonsterDef m) =>
            m != null && !a.Ghost && (m.Hostile || m.Aggressive) && a.CombatLevel < ContentDb.CombatLevelOf(m) * 2 && !Wearing(a, m.PeaceItem);

        /// <summary>How long you must stay in one place before its wild beasts stop setting on you.</summary>
        public const int ToleranceTicks = 10 * Simulation.TicksPerMinute;

        /// <summary>Wild (aggressive, not hostile) beasts lose interest in someone who has stayed at their spot for ten minutes.
        /// Camp guards, raiders and goblins never do. Notes where the adventurer is, so the clock starts on arrival.</summary>
        public static bool Tolerated(Simulation s, Adventurer a, MonsterDef m)
        {
            if (a.TolerLoc != a.Location) { a.TolerLoc = a.Location; a.TolerSinceTick = s.Tick; }
            return m != null && m.Aggressive && !m.Hostile && s.Tick - a.TolerSinceTick >= ToleranceTicks;
        }

        /// <summary>Will this monster set on the adventurer right now (level, disguise and tolerance)?</summary>
        public static bool WillAggroNow(Simulation s, Adventurer a, MonsterDef m) => WillAggro(s.Db, a, m) && !Tolerated(s, a, m);

        /// <summary>The first monster at this location that would set on the adventurer, or null.</summary>
        public static MonsterDef Ambusher(ContentDb db, Adventurer a, string loc)
        {
            if (loc == null || !db.Locations.TryGetValue(loc, out var l)) return null;
            foreach (var mp in l.Monsters)
                if (db.Monsters.TryGetValue(mp.Monster, out var md) && WillAggro(db, a, md)) return md;
            return null;
        }

        public const int TutorCooldownTicks = 30 * Simulation.TicksPerMinute;

        /// <summary>What a tutor would hand over now: each starter item topped up to its amount (counting pack, bank and gear) while the skill is low.</summary>
        public static List<ItemQty> TutorSupplies(ContentDb db, Adventurer a, NpcDef npc)
        {
            var list = new List<ItemQty>();
            foreach (var sp in npc.Supplies)
            {
                if (sp.Skill != null && a.Skills.Level(sp.Skill) >= sp.Below) continue;
                int have = a.Inv.Count(sp.Item) + a.Bank.Count(sp.Item) + (Wearing(a, sp.Item) ? 1 : 0)
                           + (a.Gear.Get(EquipSlot.Ammo) == sp.Item ? a.Gear.AmmoQty : 0);
                if (have < sp.Qty) list.Add(new ItemQty(sp.Item, sp.Qty - have));
            }
            return list;
        }

        public static bool LocationAccessible(ContentDb db, Adventurer a, string loc)
        {
            var l = db.Locations[loc];
            return string.IsNullOrEmpty(l.RequiresQuest) || a.QuestDone(l.RequiresQuest);
        }

        /// <summary>How many of this item an unfinished quest still wants handed in (0 if none), and which quest.</summary>
        public static int QuestNeed(ContentDb db, Adventurer a, string item, out string quest)
        {
            quest = null; int need = 0;
            foreach (var kv in a.Quests)
            {
                if (kv.Value.Completed || !db.Quests.TryGetValue(kv.Key, out var q)) continue;
                for (int i = kv.Value.Step; i < q.Steps.Count; i++)
                    if (q.Steps[i].Kind == QuestStepKind.Deliver && q.Steps[i].Item == item) { need += q.Steps[i].Qty; quest = q.Name; }
            }
            return need;
        }

        /// <summary>A locked hall's key: owning one (carried or banked) is enough, the warden keeps a ledger of holders.</summary>
        public static bool HasKey(ContentDb db, Adventurer a, string loc)
        {
            if (loc == null || !db.Locations.TryGetValue(loc, out var l) || string.IsNullOrEmpty(l.KeyItem)) return true;
            return a.Inv.Has(l.KeyItem) || a.Bank.Count(l.KeyItem) > 0;
        }

        /// <summary>Why someone can't fight or go down here yet (null when they can).</summary>
        public static string LockedReason(ContentDb db, Adventurer a, string loc)
        {
            if (loc == null || !db.Locations.TryGetValue(loc, out var l)) return null;
            if (!string.IsNullOrEmpty(l.RequiresQuest) && !a.QuestDone(l.RequiresQuest))
                return $"You can't get in there yet: finish {(db.Quests.TryGetValue(l.RequiresQuest, out var q) ? q.Name : l.RequiresQuest)} first.";
            if (!HasKey(db, a, loc))
            {
                var keeper = l.Npcs.Count > 0 ? l.Npcs[0].Name : "the warden";
                return $"The gate to {l.Name} is locked. {keeper} sells a {db.ItemName(l.KeyItem)} at the top of the stairs.";
            }
            return null;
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
            int freeNeeded = SwapRoom(sim.Db, a, d);
            var prev = a.Gear.Get(d.Slot);
            string shieldToRemove = d.TwoHanded ? a.Gear.Get(EquipSlot.Shield) : null;
            a.Inv.Remove(itemId, 1);
            if (a.Inv.FreeSlots < freeNeeded) { a.Inv.Add(sim.Db, itemId, 1); return false; }
            if (prev != null) a.Inv.Add(sim.Db, prev, 1);
            if (shieldToRemove != null) { a.Inv.Add(sim.Db, shieldToRemove, 1); a.Gear.Worn.Remove(EquipSlot.Shield); }
            if (d.Slot == EquipSlot.Shield && a.Gear.Def(sim.Db, EquipSlot.Weapon)?.TwoHanded == true)
            { a.Inv.Add(sim.Db, a.Gear.Get(EquipSlot.Weapon), 1); a.Gear.Worn.Remove(EquipSlot.Weapon); }
            a.Gear.Worn[d.Slot] = itemId;
            // wielding a real weapon picks your fighting style; a pickaxe or axe for gathering does not
            if (d.Slot == EquipSlot.Weapon && d.ToolType == null && d.Category != "tool") a.PreferredStyle = d.WeaponStyle == CombatStyle.None ? CombatStyle.Melee : d.WeaponStyle;
            return true;
        }

        /// <summary>
        /// Pack slots that putting this on frees up gear into: the old item in that slot, plus the shield a two-handed bow
        /// takes off (or the two-handed weapon a shield does). The item itself leaves the pack.
        /// </summary>
        public static int SwapRoom(ContentDb db, Adventurer a, ItemDef d)
        {
            if (d == null || d.Slot == EquipSlot.Ammo || d.Slot == EquipSlot.None) return 0;
            int n = a.Gear.Get(d.Slot) != null ? 1 : 0;
            if (d.TwoHanded && a.Gear.Get(EquipSlot.Shield) != null) n++;
            if (d.Slot == EquipSlot.Shield && a.Gear.Def(db, EquipSlot.Weapon)?.TwoHanded == true) n++;
            return n;
        }

        /// <summary>Is there room in the pack for what putting this on takes off?</summary>
        public static bool RoomToEquip(ContentDb db, Adventurer a, string itemId)
        {
            var d = db.Item(itemId);
            if (d == null) return true;
            int freed = a.Inv.Count(itemId) == 1 || !d.Stackable ? 1 : 0;
            return a.Inv.FreeSlots + freed >= SwapRoom(db, a, d);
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
            var spot = SpotRecipe(db, n);
            if (spot != null && MeetsRecipe(a, spot))
            {
                // the haul is worked on the spot between harvests: its xp counts, and so does the time
                float units = Math.Max(1, n.ProductQty.Count > 0 ? n.ProductQty[0] : 1) / (float)spot.Inputs[0].Qty;
                return (xp + units * spot.Xp) / (1f / Math.Max(0.0001f, perTick) + units * spot.Ticks) * Simulation.TicksPerHour * 0.8f;
            }
            return perTick * xp * Simulation.TicksPerHour * 0.8f;
        }

        /// <summary>True for a recipe that only works a node's haul where it's gathered (it's trained by gathering, not on its own).</summary>
        public static bool IsSpotRecipe(ContentDb db, RecipeDef rc) =>
            rc.Inputs.Count == 1 && rc.Station == "none" && string.IsNullOrEmpty(rc.Tool)
            && db.Nodes.Values.Any(n => n.Skill == rc.Skill && n.Products.Count > 0 && n.Products[0] == rc.Inputs[0].Item);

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
                    // out of runes: an AI adventurer bashes with the staff (or fists) instead of standing there
                    if (spell == null && !a.IsHuman) style = CombatStyle.Melee;
                    else if (spell == null) reason = "You don't have the runes to cast a spell.";
                }
            }
            return reason == null;
        }

        public static string OffenceSkill(Adventurer a, CombatStyle s) =>
            s == CombatStyle.Ranged ? SkillIds.Ranged : s == CombatStyle.Magic ? SkillIds.Magic : SkillIds.Attack;

        /// <summary>Defence XP for a monster's attack on you, in any style: more when you block it or shrug it off than when it lands.
        /// Harder-hitting monsters teach more.</summary>
        public static double BlockXp(ContentDb db, MonsterDef m, bool blocked) => (1 + m.MaxHit * 0.6) * (blocked ? 1.0 : 0.5) * db.XpRate(SkillIds.Defense);

        public static string CombatXpSkill(Adventurer a, CombatStyle style)
        {
            if (style == CombatStyle.Melee && (a.TrainingFocus == SkillIds.Strength || a.TrainingFocus == SkillIds.Defense)) return a.TrainingFocus;
            return OffenceSkill(a, style);
        }

        // ---------------- support skills & potions ----------------
        /// <summary>Level including active potion boosts (boosts are cleared when they expire, see Brain.Regen).</summary>
        public static int Eff(Adventurer a, string skill) => a.Skills.Level(skill) + (a.Boosts.TryGetValue(skill, out var b) ? b : 0);

        // ---------------- prayer ----------------
        public static int MaxPrayer(Adventurer a) => a.Skills.Level("prayer");

        static int PrayerSum(ContentDb db, Adventurer a, Func<PrayerDef, int> f)
        {
            int t = 0;
            foreach (var id in a.ActivePrayers) if (db.Prayers.TryGetValue(id, out var p)) t += f(p);
            return t;
        }

        public static float PrayerMult(ContentDb db, Adventurer a, Func<PrayerDef, int> f) => 1f + PrayerSum(db, a, f) / 100f;
        public static bool Protected(ContentDb db, Adventurer a, CombatStyle s) => s != CombatStyle.None && a.ActivePrayers.Any(id => db.Prayers.TryGetValue(id, out var p) && p.Protect == s);
        /// <summary>A share of an amount from active prayers (Soul Siphon's heal, Thornmantle's thorns); the fraction left over is a chance of one more.</summary>
        public static int PrayerShare(ContentDb db, Adventurer a, Func<PrayerDef, int> f, int amount, RealmBound.Core.Util.Rng rng)
        {
            if (amount <= 0 || a.ActivePrayers.Count == 0) return 0;
            int pct = PrayerSum(db, a, f);
            if (pct <= 0) return 0;
            float v = amount * pct / 100f;
            int n = (int)v;
            return n + (rng.Chance(v - n) ? 1 : 0);
        }
        public static float RegenMult(ContentDb db, Adventurer a) { float m = 1; foreach (var id in a.ActivePrayers) if (db.Prayers.TryGetValue(id, out var p)) m = Math.Max(m, p.RegenMult); return m; }
        public static float PrayerDrain(ContentDb db, Adventurer a) { float d = 0; foreach (var id in a.ActivePrayers) if (db.Prayers.TryGetValue(id, out var p)) d += p.DrainPerMinute; return d; }

        /// <summary>Turns a prayer on or off. Turning one on switches off any active prayer sharing a group.</summary>
        public static bool SetPrayer(ContentDb db, Adventurer a, string id, bool on, out string why)
        {
            why = null;
            if (!db.Prayers.TryGetValue(id, out var p)) { why = "Unknown prayer."; return false; }
            if (!on) { a.ActivePrayers.Remove(id); return true; }
            if (a.Skills.Level("prayer") < p.Level) { why = $"You need level {p.Level} Prayer for {p.Name}."; return false; }
            if (a.PrayerPoints < 1) { why = "You have run out of prayer points. Recharge at an altar."; return false; }
            foreach (var other in a.ActivePrayers.ToList())
                if (db.Prayers.TryGetValue(other, out var o) && o.Groups.Intersect(p.Groups).Any()) a.ActivePrayers.Remove(other);
            a.ActivePrayers.Add(id);
            return true;
        }

        /// <summary>Applies drain for the time since the last call. Prayers switch off when points run out.</summary>
        public static void DrainPrayer(ContentDb db, Adventurer a, long now)
        {
            if (a.PrayerTick == 0 || a.ActivePrayers.Count == 0) { a.PrayerTick = now; return; }
            float minutes = (now - a.PrayerTick) / (float)Simulation.TicksPerMinute;
            a.PrayerTick = now;
            if (minutes <= 0) return;
            a.PrayerPoints -= PrayerDrain(db, a) * minutes;
            if (a.PrayerPoints <= 0) { a.PrayerPoints = 0; a.ActivePrayers.Clear(); }
        }

        public static void RechargePrayer(Adventurer a) => a.PrayerPoints = MaxPrayer(a);

        /// <summary>Picks the strongest unlocked prayers for a fight (used by AI adventurers).</summary>
        public static void AutoPrayers(ContentDb db, Adventurer a, CombatStyle style, MonsterDef md, bool dangerous)
        {
            if (a.PrayerPoints < 1) return;
            int lvl = a.Skills.Level("prayer");
            var known = db.PrayerList.Where(p => p.Level <= lvl).ToList();
            PrayerDef Best(Func<PrayerDef, int> f) => known.Where(p => f(p) > 0 && p.Groups.Count == 1).OrderByDescending(f).FirstOrDefault();
            int Offence(PrayerDef p) => style == CombatStyle.Ranged ? p.RangedPct : style == CombatStyle.Magic ? p.MagicPct + p.MagicDamagePct : p.AttackPct + p.StrengthPct;
            var picks = new List<PrayerDef>();
            // an oath (one prayer, several boosts) beats the single prayers it replaces once it's stronger than them together
            var oath = known.Where(p => p.Groups.Count > 1 && Offence(p) > 0).OrderByDescending(Offence).FirstOrDefault();
            if (style == CombatStyle.Ranged) picks.Add(Best(p => p.RangedPct));
            else if (style == CombatStyle.Magic) picks.Add(Best(p => p.MagicPct + p.MagicDamagePct));
            else { picks.Add(Best(p => p.AttackPct)); picks.Add(Best(p => p.StrengthPct)); }
            if (oath != null && Offence(oath) > picks.Where(p => p != null).Sum(Offence)) { picks.Clear(); picks.Add(oath); }
            if (dangerous)
            {
                var ward = known.FirstOrDefault(p => p.Protect == md.AttackStyle);
                if (ward != null) picks.Add(ward);
                else if (!picks.Any(p => p != null && p.DefensePct > 0)) picks.Add(Best(p => p.DefensePct));
                if (a.PrayerPoints >= 30) picks.Add(Best(p => p.HealPct));   // a deep pool of points: siphon life too
            }
            foreach (var p in picks) if (p != null) SetPrayer(db, a, p.Id, true, out _);
        }

        public static int AttackPrayerPct(PrayerDef p, CombatStyle s) => s == CombatStyle.Ranged ? p.RangedPct : s == CombatStyle.Magic ? p.MagicPct : p.AttackPct;

        /// <summary>Agility: +0.4% travel speed per level (about +39% at 99).</summary>
        public static float AgilitySpeed(Adventurer a) => 1f + (a.Skills.Level("agility") - 1) * 0.004f;

        public static bool IsPotion(ItemDef d) => d != null && (d.BoostSkills.Count > 0 || d.RestorePrayerFlat > 0 || d.RestorePrayerPercent > 0 || IsCompanion(d));

        // ---------------- familiars & thralls ----------------
        public static bool IsCompanion(ItemDef d) => d != null && d.CompanionMaxHit > 0;
        /// <summary>Spirit pouches summon a Summoning familiar; thrall scrolls raise a Necromancy thrall. One of each at a time.</summary>
        public static bool IsThrall(ItemDef d) => d != null && d.Category == "scroll";
        public static int CompanionSkillLevel(ItemDef d) => d?.EquipReqs.FirstOrDefault()?.Level ?? 1;
        public static string CompanionSkill(ItemDef d) => IsThrall(d) ? "necromancy" : "summoning";

        public static bool Summon(Simulation s, Adventurer a, ItemDef d, out string why)
        {
            why = null;
            if (!MeetsReqs(a, d.EquipReqs)) { why = $"You need {CompanionSkill(d)} level {CompanionSkillLevel(d)} to use that."; return false; }
            var c = new CompanionState { Item = d.Id, Expires = s.Tick + d.CompanionMinutes * Simulation.TicksPerMinute, NextHit = s.Tick + 2 };
            if (IsThrall(d)) a.Thrall = c; else a.Familiar = c;
            return true;
        }

        public static IEnumerable<CompanionState> Companions(Adventurer a, long tick)
        {
            if (a.Familiar != null && a.Familiar.Active(tick)) yield return a.Familiar;
            if (a.Thrall != null && a.Thrall.Active(tick)) yield return a.Thrall;
        }

        /// <summary>One companion swing at a monster: same hit formula as everyone else, with the pouch's own accuracy and max hit.</summary>
        public static int CompanionHit(Simulation s, ItemDef d, MonsterDef md)
        {
            var style = d.Companion == "lich" || d.Companion == "owl" ? CombatStyle.Magic : d.Companion == "hawk" ? CombatStyle.Ranged : CombatStyle.Melee;
            float ph = HitChance((d.CompanionAccuracy + 9) * 64, MonsterDefenseRoll(md, style));
            return s.Rng.Chance(ph) ? s.Rng.Range(0, d.CompanionMaxHit + 1) : 0;
        }

        /// <summary>Average damage per tick a companion adds (AI planning only).</summary>
        public static float CompanionDps(ContentDb db, Adventurer a, MonsterDef md, long tick)
        {
            float dps = 0;
            foreach (var c in Companions(a, tick))
            {
                var d = db.Item(c.Item);
                dps += HitChance((d.CompanionAccuracy + 9) * 64, MonsterDefenseRoll(md, CombatStyle.Melee)) * d.CompanionMaxHit / 2f / Math.Max(1, d.CompanionSpeed);
            }
            return dps;
        }

        /// <summary>Drinks a potion: raises the listed levels until it wears off. Re-drinking refreshes, never stacks.</summary>
        public static bool Drink(Simulation s, Adventurer a, string item)
        {
            var d = s.Db.Item(item);
            if (!IsPotion(d) || !a.Inv.Has(item)) return false;
            if (IsCompanion(d))
            {
                if (!Summon(s, a, d, out _)) return false;
                a.Inv.Remove(item, 1);
                s.State.EconomyToday.ItemsConsumed++; s.Ledger.Used(item, 1);
                return true;
            }
            a.Inv.Remove(item, 1);
            s.State.EconomyToday.ItemsConsumed++; s.Ledger.Used(item, 1);
            if (d.RestorePrayerFlat > 0 || d.RestorePrayerPercent > 0)
                a.PrayerPoints = Math.Min(MaxPrayer(a), a.PrayerPoints + d.RestorePrayerFlat + MaxPrayer(a) * d.RestorePrayerPercent / 100f);
            if (d.BoostSkills.Count > 0)
            {
                a.Boosts.Clear();
                foreach (var sk in d.BoostSkills) a.Boosts[sk] = d.BoostFlat + a.Skills.Level(sk) * d.BoostPercent / 100;
                a.BoostUntilTick = s.Tick + d.BoostMinutes * Simulation.TicksPerMinute;
            }
            return true;
        }

        public static int AttackRoll(ContentDb db, Adventurer a, CombatStyle s, SpellDef spell = null)
        {
            int lvl, bonus;
            if (s == CombatStyle.Ranged) { lvl = Eff(a, SkillIds.Ranged); bonus = a.Gear.Sum(db, d => d.RangedBonus); }
            else if (s == CombatStyle.Magic) { lvl = Eff(a, SkillIds.Magic); bonus = a.Gear.Sum(db, d => d.MagicBonus); }
            else { lvl = Eff(a, SkillIds.Attack); bonus = a.Gear.Sum(db, d => d.AttackBonus); }
            float spellAcc = s == CombatStyle.Magic && spell != null ? 1f + spell.Accuracy / 100f : 1f;
            return (int)((lvl + 8) * (bonus + 64) * PrayerMult(db, a, p => AttackPrayerPct(p, s)) * spellAcc);
        }

        public static int DefenseRoll(ContentDb db, Adventurer a, CombatStyle incoming)
        {
            int lvl = Eff(a, SkillIds.Defense);
            int bonus = incoming == CombatStyle.Ranged ? a.Gear.Sum(db, d => d.DefRanged)
                : incoming == CombatStyle.Magic ? a.Gear.Sum(db, d => d.DefMagic) : a.Gear.Sum(db, d => d.DefMelee);
            if (incoming == CombatStyle.Magic) lvl = (int)(lvl * 0.3 + Eff(a, SkillIds.Magic) * 0.7);
            return (int)((lvl + 9) * (Math.Max(-60, bonus) + 64) * PrayerMult(db, a, p => p.DefensePct));
        }

        public static int MaxHit(ContentDb db, Adventurer a, CombatStyle s, SpellDef spell)
        {
            if (s == CombatStyle.Magic) return spell == null ? 0 : (int)((spell.MaxHit + Eff(a, SkillIds.Magic) / 20) * PrayerMult(db, a, p => p.MagicDamagePct));
            int lvl, bonus;
            if (s == CombatStyle.Ranged)
            {
                lvl = (int)(Eff(a, SkillIds.Ranged) * PrayerMult(db, a, p => p.RangedPct));
                bonus = a.Gear.Def(db, EquipSlot.Ammo)?.RangedStrength ?? 0;
            }
            else { lvl = (int)(Eff(a, SkillIds.Strength) * PrayerMult(db, a, p => p.StrengthPct)); bonus = a.Gear.Sum(db, d => d.StrengthBonus); }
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

        /// <summary>The strongest known spell (by damage over time, see SpellPower), optionally only one the runes carried pay for.</summary>
        public static SpellDef BestSpell(ContentDb db, Adventurer a, bool requireRunes, bool includeBank = false)
        {
            SpellDef best = null;
            foreach (var s in db.SpellList)
            {
                if (s.Level > a.Skills.Level(SkillIds.Magic)) continue;
                if (requireRunes && !HasRunesFor(db, a, s, 1, includeBank)) continue;
                if (best == null || SpellPower(s) >= SpellPower(best)) best = s;
            }
            return best;
        }

        /// <summary>Rough damage a tick: max hit (plus a little for accuracy and slowing the foe) over cast speed.</summary>
        public static float SpellPower(SpellDef s) => s.MaxHit * (1f + s.Accuracy / 200f + s.Slow * 0.05f) / Math.Max(1, s.Speed);

        /// <summary>A spell's rank, named by the runes it costs: cantrips need only elemental runes (free with the right staff),
        /// bolts a mind rune, blasts a chaos rune, surges storm or void runes on top of elemental ones.</summary>
        public static string SpellTier(SpellDef s)
        {
            if (s.Runes.Any(r => r.Item == "chaos_rune")) return "Blast";
            if (s.Runes.Any(r => r.Item == "mind_rune")) return "Bolt";
            if (s.Runes.Count > 1 && s.Runes.Any(r => r.Item == "storm_rune" || r.Item == "void_rune")) return "Surge";
            return "Cantrip";
        }

        /// <summary>What a spell does besides damage, in a few words.</summary>
        public static string SpellPerk(SpellDef s)
        {
            var parts = new List<string>();
            if (s.Speed < 5) parts.Add("quick cast");
            if (s.Slow > 0) parts.Add($"slows the foe ({s.Slow * 0.6f:0.#}s)");
            if (s.Accuracy > 0) parts.Add($"+{s.Accuracy}% accuracy");
            return string.Join(", ", parts);
        }

        /// <summary>The rune the wielded staff supplies (kept for callers that only care about the weapon).</summary>
        public static string StaffRune(ContentDb db, Adventurer a) => a.Gear.Def(db, EquipSlot.Weapon)?.ProvidesRune;

        /// <summary>Every rune supplied without limit by worn equipment: elemental staffs, tomes, pendants.</summary>
        public static HashSet<string> ProvidedRunes(ContentDb db, Adventurer a)
        {
            var set = new HashSet<string>();
            foreach (var kv in a.Gear.Worn) { var d = db.Item(kv.Value); if (!string.IsNullOrEmpty(d?.ProvidesRune)) set.Add(d.ProvidesRune); }
            return set;
        }

        /// <summary>Coins of runes a spell burns per cast once equipment has supplied what it can.</summary>
        public static int RuneCostPerCast(ContentDb db, Adventurer a, SpellDef s, Func<string, int> price)
        {
            var free = ProvidedRunes(db, a);
            return s.Runes.Where(r => !free.Contains(r.Item)).Sum(r => r.Qty * Math.Max(1, price(r.Item)));
        }

        public static bool HasRunesFor(ContentDb db, Adventurer a, SpellDef s, int casts, bool includeBank = false)
        {
            var free = ProvidedRunes(db, a);
            foreach (var r in s.Runes)
            {
                if (free.Contains(r.Item)) continue;
                int have = a.Inv.Count(r.Item) + (includeBank ? a.Bank.Count(r.Item) : 0);
                if (have < r.Qty * casts) return false;
            }
            return true;
        }

        public static void ConsumeRunes(ContentDb db, Adventurer a, SpellDef s)
        {
            var free = ProvidedRunes(db, a);
            foreach (var r in s.Runes) if (!free.Contains(r.Item)) a.Inv.Remove(r.Item, r.Qty);
        }

        // ---------------- utility spells ----------------
        /// <summary>Has the levels a recipe asks for (its own skill, and a second one if it has one, like superheating).</summary>
        /// <summary>
        /// The recipe that works a node's haul where it was gathered, if it has one: the same skill, no station, the node's
        /// product as its only input (wisp memories are woven into energy on the spot, so they fill the pack and are worked
        /// between harvests instead of stacking forever).
        /// </summary>
        public static RecipeDef SpotRecipe(ContentDb db, ResourceNodeDef n) =>
            n.Products.Count == 0 || !db.RecipesUsing.TryGetValue(n.Products[0], out var rs) ? null
            : rs.FirstOrDefault(r => r.Skill == n.Skill && r.Station == "none" && r.Inputs.Count == 1 && string.IsNullOrEmpty(r.Tool));

        public static bool MeetsRecipe(Adventurer a, RecipeDef r) => a.Skills.Level(r.Skill) >= r.Level && (string.IsNullOrEmpty(r.Skill2) || a.Skills.Level(r.Skill2) >= r.Level2);

        /// <summary>Coins an alchemy spell turns one of these into (0: it can't be). Untradeable things and coins can't.</summary>
        public static int AlchemyCoins(ContentDb db, SpellDef s, string item)
        {
            var d = db.Item(item);
            if (s == null || d == null || item == "coins" || !d.Tradeable || d.Value <= 0 || db.IsPrize(item)) return 0;
            return Math.Max(1, d.Value * s.Percent / 100);
        }

        /// <summary>How many times the runes carried (plus what worn staffs supply) pay for this spell.</summary>
        public static int CastsAffordable(ContentDb db, Adventurer a, SpellDef s)
        {
            var free = ProvidedRunes(db, a);
            int n = int.MaxValue;
            foreach (var r in s.Runes) if (!free.Contains(r.Item)) n = Math.Min(n, a.Inv.Count(r.Item) / Math.Max(1, r.Qty));
            return n == int.MaxValue ? 9999 : n;
        }

        public static bool CanCast(ContentDb db, Adventurer a, SpellDef s, string item, out string why)
        {
            why = null;
            if (a.Skills.Level(SkillIds.Magic) < s.Level) { why = $"You need level {s.Level} Magic for {s.Name}."; return false; }
            if (!HasRunesFor(db, a, s, 1)) { why = $"{s.Name} needs " + string.Join(", ", s.Runes.Select(r => $"{r.Qty} {db.ItemName(r.Item)}")) + "."; return false; }
            switch (s.Kind)
            {
                case "teleport":
                    if (a.Delve != null || a.Voyage != null) { why = "No spell can carry you out of here."; return false; }
                    if (a.Location == s.Destination) { why = "You're already there."; return false; }
                    if (!LocationAccessible(db, a, s.Destination)) { why = "Something keeps you from going there yet."; return false; }
                    return true;
                case "alchemy":
                    if (string.IsNullOrEmpty(item) || !a.Inv.Has(item)) { why = "Pick something in your pack to turn into coins."; return false; }
                    if (AlchemyCoins(db, s, item) <= 0) { why = $"{db.ItemName(item)} can't be turned into coins."; return false; }
                    return true;
            }
            why = "That spell isn't cast like that."; return false;
        }

        // ---------------- Slaying ----------------
        public const string SlayingSkill = "slaying", TaskBoard = "task_board";
        public const int TaskSkipFee = 60;
        public static bool CanFight(ContentDb db, Adventurer a, MonsterDef m) => m.SlayLevel <= a.Skills.Level(SlayingSkill);

        // ---------------- waystones & fines (coin sinks) ----------------
        public const string Waystone = "waystone";
        public static bool HasWaystone(ContentDb db, string loc) => loc != null && db.Locations.TryGetValue(loc, out var l) && l.Stations.Contains(Waystone);
        /// <summary>Waystones plus the owner's own house portal.</summary>
        public static bool HasWaystone(ContentDb db, Adventurer a, string loc) => HasWaystone(db, loc) || (loc == HouseLocation && HomeHas(db, a, Waystone));

        // ---------------- player houses (Construction) ----------------
        public const string HouseLocation = "hearthfield";
        public const int HouseCost = 1000;
        /// <summary>Stations an owner's house provides: a build spot always, plus whatever the furniture built there gives.</summary>
        public static bool HomeHas(ContentDb db, Adventurer a, string station) =>
            a.House != null && (station == "build_site" || a.House.Furniture.Any(f => db.Recipes.TryGetValue(f, out var r) && (r.Furniture == station || station == "altar" && r.Furniture == "gilded_altar")));   // a gilded altar is an altar too
        /// <summary>Is this station usable by this adventurer here (shared stations, or their own house)?</summary>
        public static bool HasStation(ContentDb db, Adventurer a, string loc, string station) =>
            loc != null && ((db.Locations.TryGetValue(loc, out var l) && l.Stations.Contains(station)) || (loc == HouseLocation && HomeHas(db, a, station))
                            || (loc == ClanHallLocation && ClanHallHas(db, a, station)));

        // ---------------- clan halls ----------------
        public const string ClanHallLocation = "banner_halls";
        public static ClanHallTierDef HallTier(ContentDb db, int tier) => db.ClanHallTiers.FirstOrDefault(t => t.Tier == tier);
        /// <summary>A station the adventurer's clan hall gives its members.</summary>
        public static bool ClanHallHas(ContentDb db, Adventurer a, string station) =>
            a.ClanHall > 0 && db.Locations.ContainsKey(ClanHallLocation) && db.ClanHallTiers.Any(t => t.Tier <= a.ClanHall && t.Stations.Contains(station));
        public static bool ClanHallRest(ContentDb db, Adventurer a) => a.ClanHall > 0 && db.ClanHallTiers.Any(t => t.Tier <= a.ClanHall && t.Rest);
        public static float ClanHallXpBonus(ContentDb db, Adventurer a) => a.ClanHall > 0 ? db.ClanHallTiers.Where(t => t.Tier <= a.ClanHall).Sum(t => t.XpBonus) : 0f;
        public static bool IsFurniture(RecipeDef r) => !string.IsNullOrEmpty(r?.Furniture);
        public static string FurniturePerk(string f) => f == "bank" ? "a storage wardrobe (bank)" : f == "range" ? "a fireplace to cook on" : f == "waystone" ? "a portal (free teleports home)"
                                                     : f == "altar" ? "an altar (pray and offer bones at home)" : f == "gilded_altar" ? "a gilded altar (bones offered here give more Prayer XP)" : "decoration";

        /// <summary>Coins the waystone keeper charges to send you from one stone to another: a base fee plus distance.</summary>
        public static int WaystoneFee(ContentDb db, string from, string to) => from == HouseLocation || to == HouseLocation ? 0 : 25 + (int)Math.Round(db.Distance(from, to) * 0.6f);

        /// <summary>A thief caught in the act pays a fine (up to what they carry), is roughed up and stunned, and hands back what they stole from that stall or pocket.</summary>
        public static int PickpocketFine(ResourceNodeDef n) => 5 + n.Level / 2;
        public const float CaughtChance = 0.12f;
        public const int CaughtStunTicks = 8;   // about 5 seconds before you can try again
        /// <summary>A fixed knock (no roll): a small share of your life points, never taking you below half. Safe to leave running.</summary>
        public static int CaughtDamage(Adventurer a) => Math.Min(Math.Max(1, (a.MaxHp + 5) / 10), Math.Max(0, a.Hitpoints - (a.MaxHp + 1) / 2));

        /// <summary>Geared and levelled enough to start a fight with this monster on their own (rather than only joining yours).</summary>
        public static bool ReadyToStart(ContentDb db, Adventurer a, MonsterDef md)
        {
            if (!CanFight(db, a, md) || a.Hitpoints < a.MaxHp * 0.6f || !CombatReady(db, a, out _, out _, out _)) return false;
            if (a.CombatLevel < ContentDb.CombatLevelOf(md)) return false;
            EstimateFight(db, a, md, out _, out float dmg);
            return dmg < a.MaxHp * 0.35f || FoodCount(db, a.Inv) >= 3;   // the fights won't wear them down, or they brought food
        }

        /// <summary>
        /// Who keeps a wheel prize they win: those set on fine outfits, and about one in five others. The rest put it on the
        /// Tradehall, where it's worth far more to a collector than to them.
        /// </summary>
        public static bool KeepsPrizes(Adventurer a) => a.Ambition.Kind == AmbitionKind.Fashion || (a.Id * 2654435761u) % 100 < 20;

        /// <summary>A guard who's caught you stealing beats you down to this many life points, then lets you go.</summary>
        public static int ArrestFloor(Adventurer a) => Math.Max(1, a.MaxHp / 4);

        /// <summary>What you see when you start working a rock, tree, stall or spot.</summary>
        /// <summary>"Joren", "Joren and Mira" or "Joren, Mira and 2 others".</summary>
        public static string Names(List<Adventurer> l) => l.Count == 0 ? "nobody" : l.Count == 1 ? l[0].Name : l.Count == 2 ? $"{l[0].Name} and {l[1].Name}" : $"{l[0].Name}, {l[1].Name} and {l.Count - 2} other{(l.Count == 3 ? "" : "s")}";

        /// <summary>Words for a node that holds a set amount (rocks and trees): "ore"/"logs", "mining"/"chopping", "mines"/"chops".</summary>
        public static string StockWord(ResourceNodeDef n) => n.Skill == "woodcutting" ? "logs" : "ore";
        public static string WorkWord(ResourceNodeDef n) => n.Skill == "woodcutting" ? "chopping" : "mining";
        public static string WorksWord(ResourceNodeDef n) => n.Skill == "woodcutting" ? "chops" : "mines";
        /// <summary>"The rock is empty." / "The tree falls."</summary>
        public static string EmptiedText(ResourceNodeDef n) => n.Skill == "woodcutting" ? "The tree falls." : "The rock is empty.";

        public static string StartGatherText(ResourceNodeDef n)
        {
            string name = n.Name.ToLower();
            switch (n.Skill)
            {
                case "mining": return "You swing your pickaxe at the rock.";
                case "woodcutting": return "You swing your axe at the tree.";
                case "fishing": return "You attempt to catch a fish.";
                case "thieving": return n.Model == "npc" || n.Model == "guard" ? $"You try to pick the {name}'s pocket." : $"You reach for the {name} while no one's looking.";
                case "farming": return $"You tend the {name}.";
                case "hunter": return $"You set to work at the {name}.";
                case "agility": return $"You start the {name}.";
                default: return $"You start on the {name}.";
            }
        }

        /// <summary>The most of one product a victim takes back when they catch you: what you could have just lifted from them.</summary>
        public static int TakenBackCap(ResourceNodeDef n, int productIndex) => Math.Max(1, productIndex < n.ProductQty.Count ? n.ProductQty[productIndex] : 1);

        /// <summary>How many of this item in the pack are stolen (marked until banked).</summary>
        public static int StolenIn(Adventurer a, string id) => a.Stolen.TryGetValue(id, out var n) ? Math.Min(n, a.Inv.Count(id)) : 0;

        public static void MarkStolen(Adventurer a, string id, int qty)
        {
            if (qty <= 0) return;
            a.Stolen[id] = StolenIn(a, id) + qty;
        }

        /// <summary>Banking cleans stolen goods: the stolen ones go in first.</summary>
        public static void Banked(Adventurer a, string id, int qty)
        {
            if (qty <= 0 || !a.Stolen.TryGetValue(id, out var n)) return;
            n = Math.Min(n, a.Inv.Count(id) + qty) - qty;
            if (n > 0) a.Stolen[id] = n; else a.Stolen.Remove(id);
        }

        /// <summary>Chance (0..1) that a fired arrow is recovered: the best quiver worn counts (they don't stack).</summary>
        /// <summary>Share of arrows anyone picks back up after a fight; quivers catch more.</summary>
        public const int BaseArrowPickupPct = 30;

        public static float AmmoRecoverChance(ContentDb db, Adventurer a)
        {
            int best = BaseArrowPickupPct;
            foreach (var kv in a.Gear.Worn) { var d = db.Item(kv.Value); if (d != null && d.AmmoRecoverPct > best) best = d.AmmoRecoverPct; }
            return Math.Min(90, best) / 100f;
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
            float pHit = HitChance(AttackRoll(db, a, style, spell), MonsterDefenseRoll(m, style));
            int max = Math.Max(1, MaxHit(db, a, style, spell));
            int speed = spell != null ? spell.Speed : a.Gear.Def(db, EquipSlot.Weapon)?.AttackSpeed ?? 4;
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
            var ids = db.StationLocations.TryGetValue(r.Station, out var locs) ? locs.Where(l => LocationAccessible(db, a, l.Id)).Select(l => l.Id).ToList() : new List<string>();
            // owners build furniture at home (that's where it stays) and use what their house provides
            if (HomeHas(db, a, r.Station) && db.Locations.ContainsKey(HouseLocation))
            {
                if (IsFurniture(r) || ids.Count == 0) return HouseLocation;
                ids.Add(HouseLocation);
            }
            if (!IsFurniture(r) && ClanHallHas(db, a, r.Station)) ids.Add(ClanHallLocation);   // the clan's workshop
            return ids.Count == 0 ? null : db.NearestOf(from ?? db.SpawnLocation, ids);
        }
    }
}
