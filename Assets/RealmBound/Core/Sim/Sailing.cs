using System;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Steered Sailing. The player sails their own boat round a course of buoys; every completed lap pays Sailing XP
    /// for the time spent at exactly the hourly rate an AI earns on the same voyage (same level, same boat), capped so
    /// drifting about earns nothing extra, plus a small bonus for a clean lap (no rocks struck).
    /// The sea has a wind that shifts slowly through the voyage: running with it or across it is quick, heading
    /// into it nearly stops the boat, so upwind legs are sailed by tacking. Each course has rocks; striking one
    /// splinters the hull (a little life lost, never fatal) and spoils the clean-lap bonus.
    /// AI sailors keep sailing the abstract laps of the same voyage nodes at the same hourly rate.
    /// </summary>
    public static class Sailing
    {
        public const string Skill = "sailing";
        public const int MinTicksPerBuoy = 4;            // no boat crosses between buoys faster than this
        public const int CapTicksPerBuoy = 40;           // time beyond this per buoy doesn't count
        public const float LapBonusBuoys = 1;            // a clean lap is worth this many extra ticks of XP per buoy (~10% for sailing it well)
        public const int HitCooldownTicks = 3;           // one scrape at a time
        public const float InIronsAngle = 140f;          // closer to the wind than this (from dead downwind) and the sails luff

        public static bool IsVoyage(ResourceNodeDef n) => n != null && n.Skill == Skill && n.Products.Count == 0;

        public static int Tier(ContentDb db, ResourceNodeDef n) =>
            db.Nodes.Values.Where(IsVoyage).OrderBy(x => x.Level).Select(x => x.Id).ToList().IndexOf(n.Id);

        public static int BuoysFor(ContentDb db, ResourceNodeDef n) => 5 + Math.Max(0, Tier(db, n));

        /// <summary>Rocks on the course: more on the harder voyages.</summary>
        public static int RocksFor(ContentDb db, ResourceNodeDef n) => 3 + 3 * Math.Max(0, Tier(db, n));

        /// <summary>The lap course's own XP per tick for this sailor and boat (what an AI earns there).</summary>
        public static double XpPerTick(ContentDb db, Adventurer a, ResourceNodeDef n)
        {
            var boat = GameRules.CarriedTool(db, a, n.ToolType);
            return GameRules.ProductXp(n, 0) * GameRules.GatherChance(n, a.Skills.Level(Skill), boat?.ToolTier ?? 1) / Math.Max(1, n.AttemptTicks);
        }

        /// <summary>How fast the boat moves (metres per second) with a good wind — better boats are quicker.</summary>
        public static float BoatSpeed(ContentDb db, Adventurer a, ResourceNodeDef n) => 6f + 1.5f * ((GameRules.CarriedTool(db, a, n.ToolType)?.ToolTier ?? 1) - 1);

        // ---------------- wind ----------------

        /// <summary>
        /// The wind at a moment of the voyage: the compass bearing it blows TOWARD (degrees, 0 = +Z / north, 90 = +X / east)
        /// and its strength 0.35..1. Deterministic for the voyage seed, veering slowly over a few minutes.
        /// </summary>
        public static void Wind(VoyageRun v, long tick, out float toward, out float strength)
        {
            uint h = (uint)v.Seed * 2654435761u;
            float baseDir = h % 360u;
            float phase = (h >> 9) % 628u / 100f;
            double t = (tick - v.StartTick) / (double)Simulation.TicksPerMinute;
            toward = (float)((baseDir + 50.0 * Math.Sin(t / 2.7 + phase) + 360.0) % 360.0);
            strength = (float)(0.675 + 0.325 * Math.Sin(t / 1.9 + phase * 1.7));
        }

        /// <summary>
        /// Speed multiplier for a boat heading on <paramref name="heading"/> (degrees, same compass as Wind).
        /// Fastest across the wind, good running before it, crawling when pointed into it.
        /// </summary>
        public static float WindFactor(float heading, float windToward, float strength)
        {
            float off = Math.Abs(DeltaAngle(heading, windToward));        // 0 = wind dead behind, 180 = dead ahead
            float best = 0.85f + 0.4f * strength;                           // a beam reach
            if (off <= 90f) return best - (90f - off) / 90f * 0.15f * strength;   // running is a touch slower than reaching
            if (off <= InIronsAngle) return best + (0.45f - best) * (off - 90f) / (InIronsAngle - 90f);
            return 0.25f;                                                   // in irons: tack!
        }

        public static string Compass(float bearing)
        {
            string[] names = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
            return names[(int)Math.Round(((bearing % 360) + 360) % 360 / 45f) % 8];
        }

        static float DeltaAngle(float a, float b)
        {
            float d = (b - a) % 360f;
            if (d > 180f) d -= 360f;
            if (d < -180f) d += 360f;
            return d;
        }

        // ---------------- the voyage ----------------

        public static VoyageRun Start(Simulation s, Adventurer a, ResourceNodeDef n, string loc, out string why)
        {
            why = null;
            if (!IsVoyage(n)) { why = "You can't sail a course there."; return null; }
            if (a.Skills.Level(Skill) < n.Level) { why = $"You need level {n.Level} Sailing."; return null; }
            if (GameRules.CarriedTool(s.Db, a, n.ToolType) == null) { why = $"You need a {n.ToolType} you can use."; return null; }
            var v = new VoyageRun { Node = n.Id, Location = loc, Seed = s.Rng.Range(1, int.MaxValue), Buoys = BuoysFor(s.Db, n), StartTick = s.Tick, LapStartTick = s.Tick, LastBuoyTick = s.Tick, LastHitTick = -HitCooldownTicks };
            a.Voyage = v;
            a.KnownLocations.Add(loc);
            return v;
        }

        /// <summary>The boat struck a rock: splinters (some life, never the last point) and no clean-lap bonus this lap.</summary>
        public static bool HitRock(Simulation s, Adventurer a, out int damage, out string msg)
        {
            damage = 0; msg = null;
            var v = a.Voyage;
            if (v == null || s.Tick - v.LastHitTick < HitCooldownTicks) return false;
            v.LastHitTick = s.Tick;
            v.Hits++;
            v.LapHits++;
            int tier = Math.Max(0, Tier(s.Db, s.Db.Nodes[v.Node]));
            damage = Math.Min(Math.Max(0, a.Hitpoints - 1), 1 + tier * 2 + s.Rng.Range(0, 2));
            a.Hitpoints -= damage;
            msg = damage > 0 ? $"Crunch! You strike a rock and splinters fly ({damage} damage). No clean-lap bonus this lap." : "Crunch! You scrape a rock. No clean-lap bonus this lap.";
            return true;
        }

        /// <summary>The boat reached buoy <paramref name="index"/>. Only the next buoy counts. Returns XP paid if it finished a lap.</summary>
        public static bool PassBuoy(Simulation s, Adventurer a, int index, out double xp, out string msg)
        {
            xp = 0; msg = null;
            var v = a.Voyage;
            if (v == null || index != v.Next) return false;
            if (s.Tick - v.LastBuoyTick < MinTicksPerBuoy) return false;
            var n = s.Db.Nodes[v.Node];
            if (GameRules.CarriedTool(s.Db, a, n.ToolType) == null) { msg = $"You need a {n.ToolType} to keep sailing."; a.Voyage = null; return false; }
            v.LastBuoyTick = s.Tick;
            v.Next++;
            if (v.Next < v.Buoys) { msg = $"Buoy {v.Next}/{v.Buoys}"; return true; }
            long spent = Math.Min(s.Tick - v.LapStartTick, (long)v.Buoys * CapTicksPerBuoy);
            double rate = XpPerTick(s.Db, a, n);
            bool clean = v.LapHits == 0;
            xp = rate * (spent + (clean ? v.Buoys * LapBonusBuoys : 0));
            s.AddXp(a, Skill, xp);
            v.XpEarned += xp;
            v.Laps++;
            if (clean) v.CleanLaps++;
            v.Next = 0;
            v.LapHits = 0;
            v.LapStartTick = s.Tick;
            if (v.Laps == 1) a.Log(s.Tick, $"Sailed a lap of the {n.Name}");
            if (v.CleanLaps == 10) a.Milestone(s.Tick, $"Sailed ten clean laps of the {n.Name}");
            msg = $"Lap {v.Laps} complete{(clean ? " — clean, not a scratch" : "")}! +{xp:N0} Sailing XP. Round again, or dock to stop.";
            return true;
        }
    }
}
