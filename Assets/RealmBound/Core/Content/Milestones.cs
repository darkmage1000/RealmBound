using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RealmBound.Core.Model;

namespace RealmBound.Core.Content
{
    /// <summary>
    /// The levels in each skill where something opens up: a new tree or rock, a recipe, a piece of gear you can wear, a
    /// spell, a quest's requirement. Skill goals aim for the next one ("Fletching 10 for Oak shortbows") instead of an
    /// arbitrary few levels, so a goal always means something the adventurer can say out loud.
    /// </summary>
    public static class Milestones
    {
        public struct Unlock
        {
            public int Level;
            public string What;   // display name: "Oak logs", "Iron platebody", "The Runaway Familiar"
        }

        static readonly ConditionalWeakTable<ContentDb, Dictionary<string, List<Unlock>>> Cache = new ConditionalWeakTable<ContentDb, Dictionary<string, List<Unlock>>>();

        /// <summary>Every unlock of a skill above level 1, lowest first (one entry per thing).</summary>
        public static List<Unlock> Of(ContentDb db, string skill)
        {
            var all = Cache.GetValue(db, Build);
            return skill != null && all.TryGetValue(skill, out var l) ? l : new List<Unlock>();
        }

        /// <summary>
        /// The next level worth aiming for above <paramref name="level"/>: the nearest unlock at least <paramref name="minStep"/>
        /// levels up and at most <paramref name="maxStep"/> (several at the same level: a seeded pick). With none in reach, the
        /// next round number (a multiple of 5 below 30, of 10 above), and no unlock name.
        /// </summary>
        public static (int target, string what) Next(ContentDb db, string skill, int level, int minStep, int maxStep, int seed = 0)
        {
            if (level >= 99) return (99, null);
            var near = Of(db, skill).Where(u => u.Level >= level + minStep && u.Level <= level + maxStep).ToList();
            if (near.Count > 0)
            {
                int at = near[0].Level;
                var same = near.Where(u => u.Level == at).ToList();
                return (at, same[(int)((uint)(seed * 2654435761u) % (uint)same.Count)].What);
            }
            int round = level < 30 ? 5 : 10;
            int t = (level + minStep + round - 1) / round * round;
            if (t < level + minStep) t += round;
            return (Math.Min(99, t), null);
        }

        static Dictionary<string, List<Unlock>> Build(ContentDb db)
        {
            var map = new Dictionary<string, Dictionary<string, int>>();   // skill → thing → lowest level
            void Add(string skill, int level, string what)
            {
                if (string.IsNullOrEmpty(skill) || string.IsNullOrEmpty(what) || level <= 1 || level > 99) return;
                if (!map.TryGetValue(skill, out var m)) map[skill] = m = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (!m.TryGetValue(what, out var old) || level < old) m[what] = level;
            }
            foreach (var n in db.Nodes.Values)
            {
                if (n.Minigame != null) continue;
                for (int i = 0; i < n.Products.Count; i++)
                {
                    if (n.Products[i] == "coins") continue;
                    int lvl = i < n.ProductLevels.Count ? Math.Max(n.Level, n.ProductLevels[i]) : n.Level;
                    Add(n.Skill, lvl, db.ItemName(n.Products[i]));
                }
            }
            foreach (var r in db.Recipes.Values)
            {
                var o = r.Outputs.FirstOrDefault();
                if (o == null) continue;
                Add(r.Skill, r.Level, db.ItemName(o.Item));
            }
            foreach (var it in db.Items.Values)
                foreach (var req in it.EquipReqs) Add(req.Skill, req.Level, it.Name);
            foreach (var s in db.SpellList) Add(SkillIds.Magic, s.Level, s.Name);
            foreach (var s in db.UtilityList) Add(SkillIds.Magic, s.Level, s.Name);
            foreach (var q in db.QuestList)
                foreach (var req in q.Requirements) Add(req.Skill, req.Level, q.Name);
            return map.ToDictionary(kv => kv.Key, kv => kv.Value.Select(x => new Unlock { Level = x.Value, What = x.Key }).OrderBy(u => u.Level).ThenBy(u => u.What).ToList());
        }
    }
}
