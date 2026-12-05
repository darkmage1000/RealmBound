using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Raid lairs: their bosses are fought by a party together. The fight needs MinParty party members at the lair,
    /// the boss spreads its attacks over everyone fighting it, and everyone who did a real share of the damage gets
    /// their own roll on its drop table (the same table and odds a solo kill uses).
    /// </summary>
    public static class Raids
    {
        public const float ShareForLoot = 0.04f;     // at least 4% of the boss's life points to earn a drop
        public const int SliceTicks = 25;            // AI raid fights run in short slices so partners trade blows in turn

        /// <summary>AI rest a while between raids (they'd rather do other things in between); the human can raid as often as they like.</summary>
        public const long AiRaidRest = 8 * Simulation.TicksPerHour;
        public static bool Rested(Simulation s, Adventurer a) => a.IsHuman || a.LastRaidTick == 0 || s.Tick - a.LastRaidTick >= AiRaidRest;

        public static bool IsLair(ContentDb db, string loc) => loc != null && db.Locations.TryGetValue(loc, out var l) && l.MinParty > 0;

        public static int RecommendedCombat(ContentDb db, LocationDef lair)
        {
            if (lair.DangerLevel > 0) return lair.DangerLevel;
            return lair.Monsters.Select(m => db.Monsters.TryGetValue(m.Monster, out var md) ? ContentDb.CombatLevelOf(md) : 0).DefaultIfEmpty(0).Max() * 3 / 4;
        }

        /// <summary>Enough of your party is here to take the boss on.</summary>
        public static bool PartyReady(Simulation s, Adventurer a, string loc, out string why)
        {
            why = null;
            var lair = s.Db.Locations[loc];
            var p = s.Groups.PartyOf(a);
            if (p == null) { why = $"{lair.Name} needs a party of {lair.MinParty} or more."; return false; }
            int here = s.Groups.PresentAt(p, a.World, loc);
            if (here < lair.MinParty) { why = $"Your party needs {lair.MinParty} members here ({here} so far)."; return false; }
            return true;
        }

        /// <summary>Party members still travelling to this lair for the raid.</summary>
        public static int OnTheirWay(Simulation s, Adventurer a, string loc)
        {
            var p = s.Groups.PartyOf(a);
            if (p == null) return 0;
            return s.Groups.Members(p).Count(m => m.Online && m.World == a.World && m.Location != loc && m.Current != null && m.Current.Kind == GoalKind.Raid && m.Current.Item == loc);
        }

        /// <summary>Party members (at the lair) fighting this boss with you. The boss's attacks are split between them.</summary>
        public static int Fighters(Simulation s, Adventurer a, string loc, string monster)
        {
            var p = s.Groups.PartyOf(a);
            if (p == null) return 1;
            return Math.Max(1, s.Groups.Members(p).Count(m => m.Online && m.World == a.World && m.Location == loc
                                                              && m.Action.Kind == ActionKind.Fight && m.Action.Target == monster && m.Hitpoints > 0));
        }

        public static void RecordHit(MonsterInstance mi, Adventurer a, int dmg)
        {
            if (dmg <= 0) return;
            if (mi.Hits == null) mi.Hits = new Dictionary<int, int>();
            mi.Hits[a.Id] = (mi.Hits.TryGetValue(a.Id, out var d) ? d : 0) + dmg;
        }

        /// <summary>Everyone else who did a real share gets their own drop roll (the killer gets theirs through the normal kill).</summary>
        public static List<Adventurer> Helpers(Simulation s, Adventurer killer, MonsterDef md, MonsterInstance mi, string loc)
        {
            var list = new List<Adventurer>();
            if (mi.Hits == null) return list;
            int need = (int)Math.Ceiling(md.Hitpoints * ShareForLoot);
            foreach (var kv in mi.Hits)
                if (kv.Key != killer.Id && kv.Value >= need && s.ById.TryGetValue(kv.Key, out var h) && h.Online && h.World == killer.World && h.Location == loc)
                    list.Add(h);
            return list;
        }
    }
}
