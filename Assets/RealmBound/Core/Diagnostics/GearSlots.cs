using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RealmBound.Core.Content;
using RealmBound.Core.AI;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>
    /// What can go in each gear slot, for each combat style, at what level, and how you come by it
    /// (a shop, a recipe, a monster, a quest). A slot with nothing obtainable for a style is a hole in the gear tab.
    /// </summary>
    public static class GearSlots
    {
        public struct Piece { public ItemDef Item; public string Style; public int Level; public string Source; }

        public static readonly EquipSlot[] Slots = { EquipSlot.Head, EquipSlot.Cape, EquipSlot.Neck, EquipSlot.Ammo, EquipSlot.Weapon, EquipSlot.Body, EquipSlot.Shield, EquipSlot.Legs, EquipSlot.Hands, EquipSlot.Feet };
        public static readonly string[] Styles = { "melee", "ranged", "magic" };

        /// <summary>Which combat style a piece is for: its weapon style, else the bonus it gives (melee armour by default).</summary>
        public static string StyleOf(ItemDef d)
        {
            if (d.WeaponStyle == CombatStyle.Ranged || d.Slot == EquipSlot.Ammo) return "ranged";
            if (d.WeaponStyle == CombatStyle.Magic) return "magic";
            if (d.WeaponStyle == CombatStyle.Melee) return "melee";
            if (d.MagicBonus > 0 && d.RangedBonus > 0 && d.AttackBonus > 0) return "any";   // a hybrid piece fits every hand
            if (d.MagicBonus > 0 && d.MagicBonus >= d.RangedBonus && d.MagicBonus >= d.AttackBonus) return "magic";
            if (d.RangedBonus > 0 && d.RangedBonus >= d.AttackBonus) return "ranged";
            if (d.AttackBonus > 0 || d.StrengthBonus > 0 || d.DefMelee > 0) return "melee";
            return "any";
        }

        public static int LevelOf(ItemDef d) => d.EquipReqs.Count == 0 ? 1 : d.EquipReqs.Max(r => r.Level);

        /// <summary>How a player comes by an item, or null when nothing gives it.</summary>
        public static string SourceOf(ContentDb db, string item)
        {
            if (db.ShopsSelling.TryGetValue(item, out var sh) && sh.Count > 0) return "shop";
            if (db.RecipesProducing.TryGetValue(item, out var rs) && rs.Any(r => r.Station == "none" || db.StationLocations.ContainsKey(r.Station))) return "made (" + rs[0].Skill + ")";
            if (db.MonstersDropping.TryGetValue(item, out var ms) && ms.Count > 0) return "drop";
            if (db.QuestList.Any(q => q.Reward.Items.Any(i => i.Item == item) || q.Steps.Any(st => st.Gives.Any(i => i.Item == item)))) return "quest";
            if (db.Minigames.Values.Any(m => m.Rewards.Any(r => r.Item == item))) return "minigame";
            return null;
        }

        public static List<Piece> All(ContentDb db) =>
            db.Items.Values.Where(d => d.Slot != EquipSlot.None && d.Category != "tool" && d.ToolType == null)
                .Select(d => new Piece { Item = d, Style = StyleOf(d), Level = LevelOf(d), Source = SourceOf(db, d.Id) })
                .Where(p => p.Source != null).ToList();

        /// <summary>Pieces a style can wear in a slot (pieces for "any" style fit everyone).</summary>
        public static List<Piece> For(ContentDb db, EquipSlot slot, string style) =>
            All(db).Where(p => p.Item.Slot == slot && (p.Style == style || p.Style == "any")).OrderBy(p => p.Level).ToList();

        /// <summary>Where to get a piece, in words: the shop, the recipe and level, the monster, the quest or the minigame.</summary>
        public static string WhereToGet(ContentDb db, string item)
        {
            if (db.ShopsSelling.TryGetValue(item, out var sh) && sh.Count > 0) return "sold at " + sh[0].Name;
            if (db.RecipesProducing.TryGetValue(item, out var rs) && rs.Count > 0) { var r = rs.OrderBy(x => x.Level).First(); return $"made with {db.Skills[r.Skill].Name} {r.Level}"; }
            if (db.MonstersDropping.TryGetValue(item, out var ms) && ms.Count > 0) return "dropped by " + string.Join(" or ", ms.Take(2).Select(m => m.Name.ToLower()));
            var q = db.QuestList.FirstOrDefault(x => x.Reward.Items.Any(i => i.Item == item) || x.Steps.Any(st => st.Gives.Any(i => i.Item == item)));
            if (q != null) return "from the quest " + q.Name;
            var mg = db.Minigames.Values.FirstOrDefault(m => m.Rewards.Any(r => r.Item == item));
            if (mg != null) return "a " + mg.Name + " reward";
            var wh = db.Wheels.Values.FirstOrDefault(w => w.Slots.Any(s => s.Item == item));
            return wh != null ? $"a {ContentDb.RarityName(db.Rarity(item).Value).ToLower()} prize on the {wh.Name} (win a realm event)" : "";
        }

        /// <summary>
        /// What an adventurer could put in an empty slot for their style: the best piece they can wear now,
        /// and the next one to aim for. Cosmetics only if there's nothing else.
        /// </summary>
        public static string Suggest(ContentDb db, Adventurer a, EquipSlot slot, CombatStyle style)
        {
            string st = style == CombatStyle.Ranged ? "ranged" : style == CombatStyle.Magic ? "magic" : "melee";
            var all = For(db, slot, st).Where(p => !p.Item.QuestItem).ToList();
            var real = all.Where(p => p.Item.Category != "cosmetic" && p.Style != "any").ToList();
            if (real.Count == 0) real = all;
            if (real.Count == 0) return $"Nothing for {st} goes here.";
            var now = real.Where(p => GameRules.CanEquip(db, a, p.Item)).OrderByDescending(p => Brain.GearScore(p.Item, style)).ThenByDescending(p => p.Level).FirstOrDefault();
            var next = real.Where(p => !GameRules.CanEquip(db, a, p.Item) && (now.Item == null || Brain.GearScore(p.Item, style) > Brain.GearScore(now.Item, style)))
                           .OrderBy(p => p.Level).FirstOrDefault();
            var sb = new StringBuilder();
            if (now.Item != null) sb.Append($"For {st}: {now.Item.Name}, {WhereToGet(db, now.Item.Id)}.");
            if (next.Item != null) sb.Append($"{(sb.Length > 0 ? " " : "")}Next: {next.Item.Name} at level {next.Level}, {WhereToGet(db, next.Item.Id)}.");
            return sb.ToString();
        }

        public static string Report(ContentDb db)
        {
            var sb = new StringBuilder("Gear by slot and style (equip level: item [source]):\n");
            foreach (var s in Slots)
            {
                sb.Append($"{s}\n");
                foreach (var st in Styles)
                {
                    var ps = All(db).Where(p => p.Item.Slot == s && p.Style == st).OrderBy(p => p.Level).ToList();
                    sb.Append($"  {st,-6} {ps.Count,2}: {string.Join(", ", ps.Select(p => $"{p.Level} {p.Item.Id} [{p.Source}]"))}\n");
                }
                var any = All(db).Where(p => p.Item.Slot == s && p.Style == "any").OrderBy(p => p.Level).ToList();
                if (any.Count > 0) sb.Append($"  any    {any.Count,2}: {string.Join(", ", any.Select(p => $"{p.Level} {p.Item.Id} [{p.Source}]"))}\n");
            }
            var none = db.Items.Values.Where(d => d.Slot != EquipSlot.None && SourceOf(db, d.Id) == null).Select(d => d.Id).ToList();
            if (none.Count > 0) sb.Append("Equippable but nothing gives it: " + string.Join(", ", none) + "\n");
            return sb.ToString();
        }
    }
}
