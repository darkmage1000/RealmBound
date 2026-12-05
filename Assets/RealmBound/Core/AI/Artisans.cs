using System;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Core.Util;

namespace RealmBound.Core.AI
{
    /// <summary>
    /// Artisans: adventurers who level production skills (smithing, prayer, cooking...) on materials bought in bulk on the
    /// Tradehall, and earn the coins for them some other way (thieving, loot, quests, contracts, or turning cheap goods into
    /// dearer ones). They are the buyers the gatherers sell to. A realm saved before they existed gets its share on load.
    /// </summary>
    public static class Artisans
    {
        /// <summary>Skills trained mostly by using up bought materials (ore and bars, bones, raw food, logs, hides, herbs, essence, planks).</summary>
        public static readonly string[] Skills = { "smithing", "prayer", "cooking", "crafting", "fletching", "firemaking", "herbalism", "runebinding", "construction" };
        /// <summary>Skills that produce raw materials; artisans would rather buy what these make.</summary>
        public static readonly string[] GatherSkills = { "mining", "woodcutting", "fishing", "farming", "hunter", "divination", "archaeology" };
        /// <summary>About one adventurer in eleven.</summary>
        public const float Share = 0.09f;
        /// <summary>Most artisans buy several working batches at once (and bank the rest), rather than an inventory at a time.</summary>
        public const int MaxBatches = 6;

        public static bool Is(Adventurer a) => a != null && !a.IsHuman && a.Archetype == Archetype.Artisan;
        public static bool IsGatherSkill(string skill) => Array.IndexOf(GatherSkills, skill) >= 0;

        /// <summary>Gives an adventurer an artisan's tastes: a production skill to master, no love of gathering, and a willingness to spend.</summary>
        public static void Shape(Adventurer a, Rng r, Func<string, bool> skillExists)
        {
            var mine = Skills.Where(skillExists).ToList();
            if (mine.Count == 0) return;
            a.Archetype = Archetype.Artisan;
            string fav = mine[r.Range(0, mine.Count)];
            foreach (var s in mine) a.Likes[s] = Math.Max(a.Likes.TryGetValue(s, out var v) ? v : 0, r.Range(0.35f, 0.7f));
            a.Likes[fav] = r.Range(0.8f, 1f);
            foreach (var s in GatherSkills.Where(skillExists)) a.Likes[s] = r.Range(0f, 0.1f);
            a.Likes["thieving"] = r.Range(0.4f, 0.85f);
            a.Likes["combat"] = r.Range(0.2f, 0.6f);
            a.Likes["quest"] = Math.Max(a.Likes.TryGetValue("quest", out var q) ? q : 0, r.Range(0.3f, 0.7f));
            a.Likes["merchant"] = Math.Max(a.Likes.TryGetValue("merchant", out var m) ? m : 0, r.Range(0.25f, 0.55f));
            a.P.Spending = Clamp(0.75f + (float)r.Gaussian(0, 0.12));
            a.P.Efficiency = Clamp(0.7f + (float)r.Gaussian(0, 0.12));
            a.P.Patience = Clamp(0.6f + (float)r.Gaussian(0, 0.15));
            a.Ambition.Kind = r.Chance(0.75) ? AmbitionKind.MasterSkill : AmbitionKind.TotalLevel;
            a.Ambition.Skill = a.Ambition.Kind == AmbitionKind.MasterSkill ? fav : null;
        }

        static float Clamp(float v) => Math.Max(0, Math.Min(1, v));

        /// <summary>
        /// A realm saved before artisans existed: some of its casual and beginner adventurers (and skill specialists whose
        /// ambition is a gathering skill) take up a craft instead, until about one in eleven are artisans. Picked by id, so the
        /// same adventurers are chosen every time; once the share is met nothing changes.
        /// </summary>
        public static int EnsureShare(Simulation s)
        {
            var ai = s.State.Adventurers.Where(x => !x.IsHuman && !x.Ironman).ToList();
            int want = (int)Math.Round(ai.Count * Share) - ai.Count(Is);
            if (want <= 0) return 0;
            var pool = ai.Where(x => x.Archetype == Archetype.Casual || x.Archetype == Archetype.Beginner
                                     || x.Archetype == Archetype.SkillSpecialist && x.Ambition?.Skill != null && IsGatherSkill(x.Ambition.Skill))
                         .OrderBy(x => (uint)(x.Id * 2654435761u)).Take(want).ToList();
            foreach (var a in pool)
            {
                var r = new Rng((ulong)a.Id * 7919UL + 17);
                Shape(a, r, id => s.Db.Skills.ContainsKey(id));
                a.Ambition.Text = a.Ambition.Kind == AmbitionKind.MasterSkill ? "Reach 99 " + s.Db.Skills[a.Ambition.Skill].Name : "Raise total level as high as possible";
                a.Log(s.Tick, "Took up " + (a.Ambition.Skill != null ? s.Db.Skills[a.Ambition.Skill].Name : "crafting") + ": buying materials, not gathering them");
            }
            return pool.Count;
        }
    }
}
