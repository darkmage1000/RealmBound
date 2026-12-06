using System;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Core.Util;

namespace RealmBound.Core.AI
{
    /// <summary>
    /// PvPers: adventurers who live for fighting other adventurers. They train combat and the skills that help it
    /// (Prayer, Herblore and Cooking for everyone; Smithing, Fletching or Runebinding for their own style), seek out lawless
    /// zones and the PvP world, and care little for gathering. They fight by the same rules as everyone: level ranges,
    /// lawless places only. A realm saved before they existed gets its share on load.
    /// </summary>
    public static class Pvpers
    {
        /// <summary>About one adventurer in fourteen.</summary>
        public const float Share = 0.07f;
        /// <summary>Skills that help in a fight for every style.</summary>
        public static readonly string[] Support = { "prayer", "herbalism", "cooking" };

        public static bool Is(Adventurer a) => a != null && !a.IsHuman && a.Archetype == Archetype.Pvper;

        public static string StyleSkill(CombatStyle s) => s == CombatStyle.Ranged ? "fletching" : s == CombatStyle.Magic ? "runebinding" : "smithing";

        /// <summary>Gives an adventurer a PvPer's tastes: combat first, the skills that feed it next, and a taste for risk.</summary>
        public static void Shape(Adventurer a, Rng r, Func<string, bool> skillExists)
        {
            a.Archetype = Archetype.Pvper;
            a.PreferredStyle = r.Chance(0.5) ? CombatStyle.Melee : r.Chance(0.5) ? CombatStyle.Ranged : CombatStyle.Magic;
            a.Likes["combat"] = r.Range(0.85f, 1f);
            foreach (var s in Support.Append(StyleSkill(a.PreferredStyle)).Where(skillExists)) a.Likes[s] = r.Range(0.45f, 0.75f);
            foreach (var s in Artisans.GatherSkills.Where(skillExists)) a.Likes[s] = Math.Min(a.Likes.TryGetValue(s, out var v) ? v : 0, r.Range(0f, 0.15f));
            a.Likes["social"] = r.Range(0.1f, 0.5f);
            a.Likes["quest"] = r.Range(0.2f, 0.5f);   // quests that unlock gear and prayers still matter
            a.P.Competitiveness = Clamp(0.85f + (float)r.Gaussian(0, 0.08));
            a.P.RiskTolerance = Clamp(0.8f + (float)r.Gaussian(0, 0.1));
            a.P.Generosity = Clamp(0.2f + (float)r.Gaussian(0, 0.1));
            a.P.Ambition = Clamp(0.7f + (float)r.Gaussian(0, 0.12));
            a.P.Spending = Clamp(0.6f + (float)r.Gaussian(0, 0.12));
            a.Ambition.Kind = AmbitionKind.CombatMastery;
            a.Ambition.Skill = null;
        }

        static float Clamp(float v) => Math.Max(0, Math.Min(1, v));

        /// <summary>
        /// A realm saved before PvPers existed: some combat specialists, competitors and casual players turn to PvP, until
        /// about one in fourteen are PvPers. Picked by id, so the same adventurers are chosen every time.
        /// </summary>
        public static int EnsureShare(Simulation s)
        {
            var ai = s.State.Adventurers.Where(x => !x.IsHuman && !x.Ironman).ToList();
            int want = (int)Math.Round(ai.Count * Share) - ai.Count(Is);
            if (want <= 0) return 0;
            var pool = ai.Where(x => x.Archetype == Archetype.CombatSpecialist || x.Archetype == Archetype.Competitor || x.Archetype == Archetype.Casual)
                         .OrderBy(x => x.Archetype == Archetype.Casual ? 1 : 0).ThenBy(x => (uint)(x.Id * 2246822519u)).Take(want).ToList();
            foreach (var a in pool)
            {
                var keep = a.PreferredStyle;
                Shape(a, new Rng((ulong)a.Id * 104729UL + 3), id => s.Db.Skills.ContainsKey(id));
                if (a.Skills.Level(SkillIds.Attack) + a.Skills.Level(SkillIds.Ranged) + a.Skills.Level(SkillIds.Magic) > 3) a.PreferredStyle = keep;   // keeps the style they've trained
                a.Ambition.Text = "Become a feared fighter";
                a.Log(s.Tick, "Took up PvP: fighting other adventurers in the lawless places");
            }
            return pool.Count;
        }
    }
}
