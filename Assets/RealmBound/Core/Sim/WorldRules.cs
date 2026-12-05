using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// What makes each world type different. The same rules hold for the human and the AI: who may log in to a world
    /// (Ironman-only, a total-level floor, fresh-start characters only) and where adventurers may attack each other
    /// (lawless zones everywhere, and on a PvP world everywhere outside towns and buildings). Focus worlds (roleplaying,
    /// skill-training, minigames) don't change the rules; they draw the adventurers who like that kind of play.
    /// </summary>
    public static class WorldRules
    {
        public static WorldDef Def(ContentDb db, int id) => db.Worlds.FirstOrDefault(w => w.Id == id);

        public static int TotalLevel(ContentDb db, Adventurer a) => a.Skills.Total(db.Skills.Keys);

        public static bool CanEnter(Simulation s, WorldDef w, Adventurer a, out string why)
        {
            why = null;
            if (w == null) { why = "There's no such world."; return false; }
            if (w.IronmanOnly && !a.Ironman) { why = $"{w.Name} is for Ironman characters only."; return false; }
            if (w.MinTotalLevel > 0 && TotalLevel(s.Db, a) < w.MinTotalLevel) { why = $"{w.Name} needs a total level of {w.MinTotalLevel} (you have {TotalLevel(s.Db, a)})."; return false; }
            if (w.FreshStartDays > 0 && !FreshStart(s, w, a)) { why = $"{w.Name} is for fresh starts: characters in their first {w.FreshStartDays} days or under total level {w.FreshStartTotal}."; return false; }
            return true;
        }

        public static bool CanEnter(Simulation s, int world, Adventurer a) => CanEnter(s, Def(s.Db, world), a, out _);

        static bool FreshStart(Simulation s, WorldDef w, Adventurer a) =>
            s.Tick - a.CreatedTick < (long)w.FreshStartDays * Simulation.TicksPerDay || (w.FreshStartTotal > 0 && TotalLevel(s.Db, a) < w.FreshStartTotal);

        /// <summary>Places that stay safe on a PvP world: towns, banks, shops, stations, buildings, raid lairs, minigame arenas and the tutorial island.</summary>
        public static bool SafeOnPvpWorld(ContentDb db, LocationDef l)
        {
            if (l.Town != null || l.City || l.Bank || l.Exchange || l.Shop != null || l.Social || l.Spawn || l.HumanSpawn || l.Inside != null || l.MinParty > 0) return true;
            switch (l.Kind) { case LocationKind.Town: case LocationKind.Bank: case LocationKind.Exchange: case LocationKind.Shop: case LocationKind.Station: case LocationKind.Social: return true; }
            if (l.Nodes.Any(n => db.Nodes.TryGetValue(n.Node, out var nd) && nd.Minigame != null)) return true;
            var tutorial = db.HumanSpawnLocation != null && db.Locations.TryGetValue(db.HumanSpawnLocation, out var hs) ? hs.Region : null;
            return tutorial != null && l.Region == tutorial && tutorial != db.Locations[db.SpawnLocation].Region;
        }

        /// <summary>Adventurers may attack each other here, in this world.</summary>
        public static bool Lawless(ContentDb db, int world, string loc)
        {
            if (loc == null || !db.Locations.TryGetValue(loc, out var l)) return false;
            if (l.Pvp) return true;
            var w = Def(db, world);
            return w != null && w.Pvp && !SafeOnPvpWorld(db, l);
        }

        /// <summary>One line describing what's special about the world (for the Worlds tab).</summary>
        public static string Describe(WorldDef w)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (w.Pvp) parts.Add("PvP everywhere outside towns and buildings");
            if (w.IronmanOnly) parts.Add("Ironman characters only");
            if (w.MinTotalLevel > 0) parts.Add($"total level {w.MinTotalLevel}+");
            if (w.FreshStartDays > 0) parts.Add($"characters in their first {w.FreshStartDays} days or under total level {w.FreshStartTotal}");
            switch (w.Focus)
            {
                case "busy": parts.Add("where the crowds are"); break;
                case "roleplay": parts.Add("adventurers speak in character"); break;
                case "skilling": parts.Add("draws skillers"); break;
                case "minigames": parts.Add("draws raiders and minigame players"); break;
            }
            return string.Join(" · ", parts);
        }
    }
}
