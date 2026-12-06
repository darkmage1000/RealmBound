using System;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Util;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Steered Sailing. The player sails their own boat round a course of buoys; every completed lap pays Sailing XP
    /// for the time spent at exactly the hourly rate an AI earns on the same voyage (same level, same boat), capped so
    /// drifting about earns nothing extra, plus a small bonus for a clean lap (no rocks struck).
    /// The sea has a wind that shifts slowly through the voyage: running with it or across it is quick, heading
    /// into it nearly stops the boat, so upwind legs are sailed by tacking. Each course has rocks; striking one
    /// splinters the hull (a little life lost, never fatal) and spoils the clean-lap bonus.
    /// A current runs through each course: a band of water that carries the boat along its bearing (quick downstream,
    /// a slog against it). Flotsam drifts on the open sea; sailing over it salvages it (the voyage's own find table, one
    /// find at a time). AI sailors sail the abstract laps of the same voyage nodes at the same hourly rate; on each lap
    /// they may strike a rock (the careless and the under-levelled more often), earn the clean-lap bonus when they don't,
    /// and now and then salvage something.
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

        // ---------------- currents and flotsam ----------------

        public const int FindCooldownTicks = 150;        // one piece of flotsam about every ninety seconds at most
        public const float AiFindChance = 0.12f;         // per AI lap
        public const float CleanLapBonus = 0.08f;        // an AI's clean lap: about what the clean-lap bonus pays a steering player

        /// <summary>
        /// The course's current: the bearing it flows toward (same compass as the wind), its speed in metres per second
        /// (faster on the harder voyages) and where its band crosses the course (an offset from the centre, as a share of the radius).
        /// </summary>
        public static void Current(ContentDb db, VoyageRun v, out float toward, out float speed, out float offset)
        {
            uint h = (uint)v.Seed * 2246822519u + 7u;
            toward = h % 360u;
            int tier = db != null && db.Nodes.TryGetValue(v.Node, out var n) ? Math.Max(0, Tier(db, n)) : 0;
            speed = (1.2f + (h >> 11) % 100u / 100f * 1.4f) * (1f + 0.25f * tier);
            offset = ((h >> 19) % 100u / 100f - 0.5f) * 0.8f;
        }

        /// <summary>Roll a voyage's find table.</summary>
        public static string RollFind(ResourceNodeDef n, Rng rng, out int qty)
        {
            qty = 0;
            if (n.Finds.Count == 0) return null;
            var e = n.Finds[rng.WeightedIndex(n.Finds.Select(f => (float)f.Weight).ToList())];
            qty = rng.Range(Math.Max(1, e.Min), Math.Max(e.Min, e.Max) + 1);
            return e.Item;
        }

        static bool Give(Simulation s, Adventurer a, string item, int qty, out string msg)
        {
            msg = null;
            if (item == "coins")
            {
                int got = a.Inv.Add(s.Db, "coins", qty);
                if (got <= 0) { msg = "Your pack is full."; return false; }
                s.CoinsCreated(got, "salvage"); a.CoinsEarned += got;
                msg = $"You fish a waterlogged purse out of the sea: {got} coins.";
                return true;
            }
            if (!s.Db.Items.ContainsKey(item) || !a.Inv.CanAdd(s.Db, item, qty)) { msg = "Your pack is full: you leave it bobbing."; return false; }
            a.Inv.Add(s.Db, item, qty);
            a.CollectionLog.Add(item); s.State.EconomyToday.ItemsGathered += qty; s.Ledger.Made(item, qty);
            msg = $"You haul some flotsam aboard: {(qty > 1 ? qty + "x " : "")}{s.Db.ItemName(item)}.";
            return true;
        }

        /// <summary>The player sailed over a piece of flotsam. One find at a time (the rest is just driftwood).</summary>
        public static bool Salvage(Simulation s, Adventurer a, out string msg)
        {
            msg = null;
            var v = a.Voyage;
            if (v == null || s.Tick - v.LastFindTick < FindCooldownTicks) return false;
            var n = s.Db.Nodes[v.Node];
            var item = RollFind(n, s.Rng, out int qty);
            if (item == null) return false;
            if (!Give(s, a, item, qty, out msg)) return false;
            v.LastFindTick = s.Tick; v.Finds++;
            s.AddXp(a, Skill, XpPerTick(s.Db, a, n) * 10);   // a little seamanship for the detour
            if (v.Finds == 1) a.Log(s.Tick, $"Salvaged flotsam on the {n.Name}");
            return true;
        }

        /// <summary>
        /// An AI sailor finished a lap (the lap's own XP is already paid): did they strike a rock (a little life, no
        /// bonus), sail it clean (the bonus a steering player gets) or salvage something on the way?
        /// </summary>
        public static void AiLap(Simulation s, Adventurer a, ResourceNodeDef n, double lapXp)
        {
            int tier = Math.Max(0, Tier(s.Db, n));
            int over = a.Skills.Level(Skill) - n.Level;
            double hit = Math.Max(0.03, Math.Min(0.6, 0.3 + 0.08 * tier - over * 0.008 - a.Knowledge * 0.2));
            if (s.Rng.Chance((float)hit))
            {
                int dmg = Math.Min(Math.Max(0, a.Hitpoints - 1), 1 + tier * 2 + s.Rng.Range(0, 2));
                a.Hitpoints -= dmg;
            }
            else s.AddXp(a, Skill, lapXp * CleanLapBonus);
            if (n.Finds.Count > 0 && s.Rng.Chance(AiFindChance))
            {
                var item = RollFind(n, s.Rng, out int qty);
                if (item != null) Give(s, a, item, qty, out _);
            }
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
