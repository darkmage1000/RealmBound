using System.Collections.Generic;
using System.Linq;
using System.Text;
using RealmBound.Core.Content;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>
    /// What every monster drop is good for, beyond selling it: a recipe that uses it (at a station that exists somewhere),
    /// something to wear or wield, food, a potion, runes for a spell, ammo, bait, a tool, a quest that wants it.
    /// A drop whose only purpose is the shop's coins is listed as "sell only".
    /// </summary>
    public static class DropUses
    {
        public static List<string> Uses(ContentDb db, string item)
        {
            var d = db.Item(item);
            var uses = new List<string>();
            if (item == "coins") { uses.Add("coins"); return uses; }
            if (db.RecipesUsing.TryGetValue(item, out var rs))
                foreach (var r in rs.Where(r => r.Station == "none" || db.StationLocations.ContainsKey(r.Station)).GroupBy(r => r.Skill))
                    uses.Add($"{db.Skills[r.Key].Name} {r.Min(x => x.Level)}+ ({r.Count()} recipe{(r.Count() > 1 ? "s" : "")})");
            if (d.Slot != EquipSlot.None) uses.Add("equip " + d.Slot);
            if (d.Heal > 0) uses.Add("food");
            if (GameRules.IsPotion(d) || d.RestorePrayerFlat > 0 || d.RestorePrayerPercent > 0) uses.Add("potion");
            if (d.Companion != null) uses.Add("companion");
            if (d.ToolType != null) uses.Add("tool");
            if (d.AutoBuryPct > 0) uses.Add("bone satchel");
            if (d.Category == "ammo") uses.Add("ammo");
            if (db.SpellList.Any(s => s.Runes.Any(r => r.Item == item))) uses.Add("spell rune");
            if (db.Nodes.Values.Any(n => n.Bait == item && n.Skill == "farming")) uses.Add("planted (Farming)");
            else if (db.Nodes.Values.Any(n => n.Bait == item)) uses.Add("bait");
            // a quest hand-in is a purpose only once: a drop that keeps falling after the quest needs a lasting use too
            var qs = db.QuestList.Where(q => q.Steps.Any(s => s.Kind == QuestStepKind.Deliver && s.Item == item)).Select(q => q.Name).ToList();
            if (qs.Count > 0 && uses.Count > 0 || qs.Count > 0 && db.QuestList.Any(q => q.Repeatable && qs.Contains(q.Name))) uses.Add("quest: " + string.Join(", ", qs.Take(2)));
            if (db.LocationList.Any(l => l.KeyItem == item)) uses.Add("key");
            return uses;
        }

        /// <summary>Every item any monster drops (always, table or rare), with the monsters that drop it.</summary>
        public static Dictionary<string, List<string>> Drops(ContentDb db)
        {
            var res = new Dictionary<string, List<string>>();
            foreach (var m in db.Monsters.Values)
                foreach (var l in m.Always.Concat(m.Drops).Concat(m.Rare))
                {
                    if (!res.TryGetValue(l.Item, out var list)) res[l.Item] = list = new List<string>();
                    if (!list.Contains(m.Name)) list.Add(m.Name);
                }
            return res;
        }

        public static List<string> SellOnly(ContentDb db) => Drops(db).Keys.Where(i => db.Items.ContainsKey(i) && Uses(db, i).Count == 0).OrderBy(i => i).ToList();

        public static string Report(ContentDb db)
        {
            var sb = new StringBuilder("Monster drops and what they're for:\n");
            foreach (var kv in Drops(db).OrderBy(k => Uses(db, k.Key).Count).ThenBy(k => k.Key))
            {
                if (!db.Items.ContainsKey(kv.Key)) { sb.Append($"  UNKNOWN {kv.Key}\n"); continue; }
                var u = Uses(db, kv.Key);
                sb.Append($"  {(u.Count == 0 ? "SELL ONLY " : "")}{db.ItemName(kv.Key),-26} {string.Join("; ", u)}   <- {string.Join(", ", kv.Value.Take(4))}{(kv.Value.Count > 4 ? $" +{kv.Value.Count - 4}" : "")}\n");
            }
            return sb.ToString();
        }
    }
}
