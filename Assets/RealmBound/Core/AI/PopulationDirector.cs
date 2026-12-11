using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Core.Util;

namespace RealmBound.Core.AI
{
    public class ActivityCoverage
    {
        public ActivityDef Activity;
        public int Participants;
        public int ParticipantsHumanWorld;
        public int Eligible;
        public int EligibleOnline;
        public long UncoveredSince = -1;
        public string Reason = "";
        public List<int> Who = new List<int>();
    }

    /// <summary>
    /// Watches every registered activity (generated automatically from content) and raises the appeal of
    /// under-served ones for adventurers who have a legitimate reason to do them. It never assigns anyone.
    /// </summary>
    public class PopulationDirector
    {
        readonly Simulation _s;
        public readonly Dictionary<string, ActivityCoverage> Coverage = new Dictionary<string, ActivityCoverage>();
        public float CoveredFraction;
        public int CoverableCount;
        public readonly List<float> CoverageHistory = new List<float>();
        public readonly Dictionary<string, long> TotalParticipantTicks = new Dictionary<string, long>();
        readonly Dictionary<string, int> _perWorld = new Dictionary<string, int>();
        long _lastEligibility = -1;

        /// <summary>Economic participation: watches the Tradehall and nudges adventurers with a real use for unsold goods.</summary>
        public readonly MarketWatch Market;

        /// <summary>Demand feedback: damps crowded or failing niches, boosts empty ones and balances worlds (preferences only).</summary>
        public readonly DemandWatch Demand;

        public PopulationDirector(Simulation s)
        {
            _s = s;
            Market = new MarketWatch(s);
            Demand = new DemandWatch(s);
            foreach (var a in s.Db.Activities) Coverage[a.Id] = new ActivityCoverage { Activity = a };
        }

        public static string ActivityOf(Adventurer a)
        {
            if (!a.Online) return null;
            var act = a.Action;
            if (act.ActivityId != null && (act.Kind != ActionKind.Travel)) return act.ActivityId;
            return null;
        }

        public void Refresh()
        {
            bool eligibility = _lastEligibility < 0 || _s.Tick - _lastEligibility >= 3000;
            foreach (var c in Coverage.Values)
            {
                c.Participants = 0; c.ParticipantsHumanWorld = 0; c.Who.Clear();
                if (eligibility) { c.Eligible = 0; c.EligibleOnline = 0; }
            }
            _perWorld.Clear();
            int humanWorld = _s.Human?.World ?? 1;
            var online = new List<Adventurer>();
            foreach (var a in _s.State.Adventurers)
            {
                if (a.Online) online.Add(a);
                var id = ActivityOf(a);
                // the current goal's committed activity also counts while travelling/banking for it
                if (id == null && a.Online && a.Current?.Method != null) id = a.Current.Method;
                if (id == null || !Coverage.TryGetValue(id, out var c)) continue;
                c.Participants++;
                c.Who.Add(a.Id);
                if (a.World == humanWorld) c.ParticipantsHumanWorld++;
                var key = id + "|" + a.World;
                _perWorld[key] = (_perWorld.TryGetValue(key, out var n) ? n : 0) + 1;
                TotalParticipantTicks[id] = (TotalParticipantTicks.TryGetValue(id, out var t) ? t : 0) + _s.State.Settings.DirectorIntervalTicks;
            }
            // eligibility (every ~30 min, sampled for large populations)
            int stride = Math.Max(1, _s.State.Adventurers.Count / 400);
            if (eligibility) { _lastEligibility = _s.Tick; Market.Refresh(); }
            Demand.Refresh(eligibility);
            for (int i = 0; eligibility && i < _s.State.Adventurers.Count; i += stride)
            {
                var a = _s.State.Adventurers[i];
                if (a.IsHuman) continue;
                foreach (var c in Coverage.Values)
                    if (Eligible(a, c.Activity)) { c.Eligible += stride; if (a.Online) c.EligibleOnline += stride; }
            }
            int covered = 0, coverable = 0;
            foreach (var c in Coverage.Values)
            {
                bool ok = c.Participants >= c.Activity.MinParticipants;
                if (ok) { c.UncoveredSince = -1; c.Reason = ""; }
                else if (c.UncoveredSince < 0) c.UncoveredSince = _s.Tick;
                if (!ok) c.Reason = Explain(c);
                if (c.Eligible > 0) { coverable++; if (ok) covered++; }
            }
            CoverableCount = coverable;
            CoveredFraction = coverable == 0 ? 1 : covered / (float)coverable;
            if (_s.Tick % (Simulation.TicksPerHour) < _s.State.Settings.DirectorIntervalTicks)
            {
                CoverageHistory.Add(CoveredFraction);
                if (CoverageHistory.Count > 24 * 30) CoverageHistory.RemoveAt(0);
            }
        }

        public bool Eligible(Adventurer a, ActivityDef act)
        {
            if (act.Location != null && !GameRules.LocationAccessible(_s.Db, a, act.Location)) return false;
            switch (act.Kind)
            {
                case ActivityKind.Gather:
                case ActivityKind.Craft:
                    return a.Skills.Level(act.Skill) >= act.Level;
                case ActivityKind.Combat:
                    return a.CombatLevel + 8 >= act.Level;
                case ActivityKind.Quest:
                    return _s.Db.Quests[act.Target].Repeatable ? _s.Quests.Status(a, act.Target) != QuestStatus.Completed && _s.Quests.MeetsRequirements(a, _s.Db.Quests[act.Target], out _)
                                                               : !a.QuestDone(act.Target);
                case ActivityKind.Trade:
                    return !a.Ironman && a.Coins > 100;
                case ActivityKind.Social:
                    return true;
            }
            return false;
        }

        string Explain(ActivityCoverage c)
        {
            var act = c.Activity;
            if (act.Kind == ActivityKind.Craft && act.Location == null && _s.Db.Recipes[act.Target].Station != "none")
                return "Requirements not implemented: station missing from the world";
            if (act.Location != null && !string.IsNullOrEmpty(_s.Db.Locations[act.Location].RequiresQuest) && c.Eligible == 0)
                return "Missing quest prerequisite: " + _s.Db.Quests[_s.Db.Locations[act.Location].RequiresQuest].Name;
            if (c.Eligible == 0) return act.Kind == ActivityKind.Quest ? "Everyone eligible has completed it" : $"No eligible adventurers (needs level {act.Level})";
            if (c.EligibleOnline == 0) return $"{c.Eligible} eligible adventurers, none online";
            long waited = _s.Tick - c.UncoveredSince;
            return $"Incentive raised for {c.EligibleOnline} eligible online ({Simulation.Duration(waited)} uncovered)";
        }

        /// <summary>0..~2 appeal boost for an activity that's under its minimum; grows the longer it stays empty.</summary>
        public float Bonus(string activityId, Adventurer who = null)
        {
            if (!Coverage.TryGetValue(activityId, out var c)) return 0;
            if (InHumanWorld(who))
            {
                // in the human's world, what counts is who is doing it here: someone in another world doesn't fill this one
                if (c.ParticipantsHumanWorld >= c.Activity.MinParticipants) return 0;
                if (c.Participants >= c.Activity.MinParticipants) return 0.6f + (NearHuman(c) ? 0.6f : 0f);
            }
            else if (c.Participants >= c.Activity.MinParticipants) return 0;
            float age = c.UncoveredSince < 0 ? 0 : Math.Min(1f, (_s.Tick - c.UncoveredSince) / (float)(Simulation.TicksPerHour / 2));
            return 0.6f + age + (NearHuman(c) ? 0.6f : 0f);
        }

        public bool InHumanWorld(Adventurer a) { var h = _s.Human; return a != null && !a.IsHuman && h != null && h.Online && a.Online && a.World == h.World; }

        bool NearHuman(ActivityCoverage c)
        {
            var h = _s.Human;
            return h != null && h.Location != null && c.Activity.Location != null && _s.Db.Distance(h.Location, c.Activity.Location) < 60;
        }

        int Here(ActivityCoverage c, Adventurer a) => InHumanWorld(a) ? c.ParticipantsHumanWorld : c.Participants;

        public int Deficit(string activityId) =>
            Coverage.TryGetValue(activityId, out var c) ? Math.Max(0, c.Activity.MinParticipants - c.Participants) : 0;

        public float Crowding(string activityId, int world)
        {
            if (!Coverage.TryGetValue(activityId, out var c)) return 0;
            int here = _perWorld.TryGetValue(activityId + "|" + world, out var n) ? n : 0;
            int capacity = 3;
            if (c.Activity.Kind == ActivityKind.Gather) capacity = Math.Max(1, _s.NodeCount(c.Activity.Location, c.Activity.Target));
            if (c.Activity.Kind == ActivityKind.Combat) capacity = Math.Max(1, _s.MonsterCount(c.Activity.Location, c.Activity.Target));
            // demand feedback: a spot where adventurers keep finding every node or monster taken is crowded, however few are there this minute
            float contested = c.Activity.Kind == ActivityKind.Gather || c.Activity.Kind == ActivityKind.Combat ? Demand.Contested(activityId, world) / capacity : 0f;
            return Math.Max(0, here - capacity * 0.6f) / capacity + contested;
        }

        public float SkillNeed(string skill, Adventurer a)
        {
            float best = 0;
            foreach (var c in Coverage.Values)
                if (c.Activity.Skill == skill && c.Activity.Kind != ActivityKind.Combat && Here(c, a) < c.Activity.MinParticipants && Eligible(a, c.Activity))
                    best = Math.Max(best, Bonus(c.Activity.Id, a));
            return best;
        }

        public float CombatNeed(Adventurer a)
        {
            float best = 0;
            foreach (var c in Coverage.Values)
                if (c.Activity.Kind == ActivityKind.Combat && Here(c, a) < 1 && a.CombatLevel + 5 >= c.Activity.Level && a.CombatLevel <= c.Activity.Level + 40 && Eligible(a, c.Activity))
                    best = Math.Max(best, Bonus(c.Activity.Id, a));
            return best;
        }

        public float QuestNeed(string quest) => Bonus("quest:" + quest) * 0.6f;
        public float SocialNeed(Adventurer a) => Coverage.Values.Where(c => c.Activity.Kind == ActivityKind.Social).Select(c => Bonus(c.Activity.Id)).DefaultIfEmpty(0).Max();
        public float TradeNeed() => Coverage.Values.Where(c => c.Activity.Kind == ActivityKind.Trade).Select(c => Bonus(c.Activity.Id)).DefaultIfEmpty(0).Max();

        /// <summary>Up to <paramref name="max"/> activities someone could do that nobody in the human's world is doing (random pick).</summary>
        public List<ActivityDef> HumanWorldGaps(Rng rng, int max)
        {
            var gaps = new List<ActivityDef>();
            foreach (var c in Coverage.Values)
                if (c.Eligible > 0 && c.ParticipantsHumanWorld < c.Activity.MinParticipants && c.Activity.Kind != ActivityKind.Quest) gaps.Add(c.Activity);
            for (int i = gaps.Count - 1; i > 0 && gaps.Count > max; i--) { int j = rng.Range(0, i + 1); var t = gaps[i]; gaps[i] = gaps[j]; gaps[j] = t; }
            if (gaps.Count > max) gaps.RemoveRange(max, gaps.Count - max);
            return gaps;
        }

        public IEnumerable<ActivityCoverage> Uncovered() => Coverage.Values.Where(c => c.Participants < c.Activity.MinParticipants);
    }
}
