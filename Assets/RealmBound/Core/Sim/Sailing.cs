using System;
using System.Collections.Generic;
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
    /// find at a time). AI sailors steer the same course rules (SailLap): the wind, tacking, the current and the rocks,
    /// and are paid for their laps exactly as the player is.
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

        // ---------------- AI sailors steer the course ----------------
        public const float BuoyRadius = 3.6f;            // reach a buoy within this (the player's boat too)
        public const float RockRadius = 1.9f;
        public const float CurrentHalfWidth = 4f;

        /// <summary>A course on open water: buoys round a ring, rocks in and around it, a band of current across it.</summary>
        public class SeaCourse
        {
            public float Radius, StartX, StartZ;
            public readonly List<(float x, float z)> Buoys = new List<(float x, float z)>();
            public readonly List<(float x, float z)> Rocks = new List<(float x, float z)>();
            public float CurX, CurZ, CurDirX, CurDirZ, CurSpeed, CurLen;
        }

        /// <summary>
        /// Lay out a course for a voyage seed, centred on the origin: the same buoy ring, rocks and current the player's
        /// course is built from (the client fits its ring to the coastline; on open water the ring is this size).
        /// </summary>
        public static SeaCourse Course(ContentDb db, VoyageRun v, ResourceNodeDef n)
        {
            int tier = Math.Max(0, Tier(db, n));
            var c = new SeaCourse { Radius = 16f + 2f * tier };
            var rnd = new Random(v.Seed);
            double start = rnd.NextDouble() * Math.PI * 2;
            for (int i = 0; i < v.Buoys; i++)
            {
                double ang = start + i * Math.PI * 2 / v.Buoys + (rnd.NextDouble() - 0.5) * 0.5;
                double r = c.Radius * (0.75 + rnd.NextDouble() * 0.25);
                c.Buoys.Add(((float)(Math.Cos(ang) * r), (float)(Math.Sin(ang) * r)));
            }
            // start just outside the ring, short of the first buoy
            c.StartX = (float)(Math.Cos(start - 0.7) * c.Radius * 1.25); c.StartZ = (float)(Math.Sin(start - 0.7) * c.Radius * 1.25);
            int want = RocksFor(db, n);
            for (int tries = 0; tries < want * 30 && c.Rocks.Count < want; tries++)
            {
                double ang = rnd.NextDouble() * Math.PI * 2, r = c.Radius * (0.3 + rnd.NextDouble() * 0.85);
                float x = (float)(Math.Cos(ang) * r), z = (float)(Math.Sin(ang) * r);
                bool clear = Dist(x, z, c.StartX, c.StartZ) > 9f && c.Buoys.All(b => Dist(x, z, b.x, b.z) >= 6.5f) && c.Rocks.All(o => Dist(x, z, o.x, o.z) >= 5f);
                if (clear) c.Rocks.Add((x, z));
            }
            Current(db, v, out float toward, out c.CurSpeed, out float offset);
            c.CurDirX = (float)Math.Sin(toward * Math.PI / 180); c.CurDirZ = (float)Math.Cos(toward * Math.PI / 180);
            c.CurX = c.CurDirZ * offset * c.Radius; c.CurZ = -c.CurDirX * offset * c.Radius;   // the band's middle, off to one side
            c.CurLen = c.Radius * 2.6f;
            return c;
        }

        static float Dist(float ax, float az, float bx, float bz) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        /// <summary>How the current carries a boat at (x, z): full strength in its band, easing off at the edges.</summary>
        public static void CurrentAt(SeaCourse c, float x, float z, out float vx, out float vz)
        {
            vx = vz = 0;
            if (c.CurSpeed <= 0) return;
            float dx = x - c.CurX, dz = z - c.CurZ;
            float across = Math.Abs(dx * c.CurDirZ - dz * c.CurDirX), along = Math.Abs(dx * c.CurDirX + dz * c.CurDirZ);
            if (across > CurrentHalfWidth + 1.5f || along > c.CurLen * 0.5f) return;
            float edge = Math.Min(1f, Math.Max(0f, (CurrentHalfWidth + 1.5f - across) / 1.5f));
            vx = c.CurDirX * c.CurSpeed * edge; vz = c.CurDirZ * c.CurSpeed * edge;
        }

        /// <summary>
        /// An AI sailor sails one real lap of the course: the same wind (tacking when the next buoy is upwind), the same
        /// boat speed, leeway and current, and the same rocks. How well they steer comes from their Sailing level over the
        /// voyage's and how much they know: a good helmsman looks further ahead for rocks and picks the better tack; a
        /// careless one lets their attention slip. Returns the ticks the lap took; <paramref name="hits"/> rocks were struck.
        /// </summary>

        public static long SailLap(ContentDb db, Adventurer a, ResourceNodeDef n, VoyageRun v, Rng rng, long fromTick, out int hits, out bool finished)
        {
            var c = Course(db, v, n);
            float skill = Math.Min(1f, Math.Max(0f, a.Knowledge * 0.5f + (a.Skills.Level(Skill) - n.Level) / 30f * 0.5f + 0.1f));
            float lookAhead = 3f + 9f * skill, lapse = (1f - skill) * 0.12f;
            float top = BoatSpeed(db, a, n), dt = Simulation.TickSeconds;
            float x = c.StartX, z = c.StartZ, yaw = (float)(Math.Atan2(-x, -z) * 180 / Math.PI), speed = 0;
            int next = 0, tack = 0, held = 0; float lastHeading = 0; bool ferrying = false; float closest = float.MaxValue, wpx = 0, wpz = 0; int sinceCloser = 0, ferryTicks = 0;
            long lastBuoy = -MinTicksPerBuoy, lastHit = -HitCooldownTicks, cap = (long)v.Buoys * CapTicksPerBuoy * 2;
            hits = 0; finished = false;
            long t = 0;
            for (; t < cap && !finished; t++)
            {
                Wind(v, fromTick + t, out float windTo, out float windStr);
                var (bx, bz) = c.Buoys[next];
                // getting nowhere on the buoy for a while (a strong stream against them)? Then try another way in.
                float dNow = Dist(x, z, bx, bz);
                if (dNow < closest - 1f) { closest = dNow; sinceCloser = 0; } else sinceCloser++;
                bool wasFerrying = ferrying;
                var (gx, gz) = Approach(c, x, z, bx, bz, sinceCloser > 20, ref ferrying, ref wpx, ref wpz, ref ferryTicks);
                if (ferrying || wasFerrying) { closest = dNow; sinceCloser = 0; }
                // still stuck with no way round the stream (hemmed in by rocks, say)? Thread closer past them.
                bool squeeze = sinceCloser > 20;
                float bearing = (float)(Math.Atan2(gx - x, gz - z) * 180 / Math.PI);
                float ux = (float)Math.Sin(bearing * Math.PI / 180), uz = (float)Math.Cos(bearing * Math.PI / 180);
                // pick the heading that makes the most way towards the buoy over the ground: boat speed for that point of
                // sail, plus leeway and the current. Upwind that means tacking; across a strong current it means crabbing.
                // The able stick to a good tack; the less able dither between tacks and settle for less.
                float lwx = (float)Math.Sin(windTo * Math.PI / 180) * 0.35f * windStr, lwz = (float)Math.Cos(windTo * Math.PI / 180) * 0.35f * windStr;
                CurrentAt(c, x, z, out float ccx, out float ccz);
                float drift = (lwx + ccx) * ux + (lwz + ccz) * uz;
                float Made(float h) => top * WindFactor(h, windTo, windStr) * (float)Math.Cos(DeltaAngle(h, bearing) * Math.PI / 180) + drift;
                // rocks within sight along a heading (the attentive look further; a lapse and they don't look at all)
                bool looking = !rng.Chance(lapse);
                float toBuoy = Dist(x, z, gx, gz);
                // the way the boat will actually go on a heading: its own speed plus what the wind and stream push it
                void Track(float h, out float fx, out float fz)
                {
                    float sp = Math.Max(0.6f, top * WindFactor(h, windTo, windStr));
                    float vx = (float)Math.Sin(h * Math.PI / 180) * sp + lwx + ccx, vz = (float)Math.Cos(h * Math.PI / 180) * sp + lwz + ccz;
                    float l = (float)Math.Sqrt(vx * vx + vz * vz);
                    if (l < 0.01f) { fx = 0; fz = 0; return; }
                    fx = vx / l; fz = vz / l;
                }
                bool Clear(float h)
                {
                    if (!looking) return true;
                    Track(h, out float fx, out float fz);
                    foreach (var (rx, rz) in c.Rocks)
                    {
                        float dx = rx - x, dz = rz - z, ahead = dx * fx + dz * fz, side = dx * fz - dz * fx;
                        if (ahead > -0.5f && ahead < Math.Min(squeeze ? Math.Min(lookAhead, 4f) : lookAhead, toBuoy + RockRadius) && Math.Abs(side) < RockRadius + (squeeze ? 0.7f : 1.2f)) return false;
                    }
                    return true;
                }
                float heading = bearing, best = float.MinValue;
                for (int k = -18; k < 18; k++)
                {
                    float h = bearing + k * 10f;
                    if (!Clear(h)) continue;
                    float m = Made(h);
                    if (m > best) { best = m; heading = h; }
                }
                if (best == float.MinValue && looking)
                {
                    // hemmed in: steer the way that opens the most room from the nearest rock
                    float room = float.MinValue;
                    for (int k = -18; k < 18; k++)
                    {
                        float h = bearing + k * 10f;
                        Track(h, out float fx, out float fz);
                        float px = x + fx * 2f, pz = z + fz * 2f, near = float.MaxValue;
                        foreach (var (rx, rz) in c.Rocks) near = Math.Min(near, Dist(px, pz, rx, rz));
                        if (near > room) { room = near; heading = h; }
                    }
                    best = Made(heading);
                }
                // a tack (a big change of heading) costs way, so it has to pay: hold the current tack for a while, and only
                // go about when the other way is clearly better. The able hold longer and want a bigger gain; the less able dither.
                if (tack != 0 && Math.Abs(DeltaAngle(heading, lastHeading)) > 40f)
                {
                    float margin = top * (0.1f + 0.3f * skill), minHold = 3 + 6 * skill;
                    float keep = lastHeading, kept = float.MinValue;
                    for (int k = -3; k <= 3; k++)
                    {
                        float h = lastHeading + k * 10f;
                        if (!Clear(h)) continue;
                        float m = Made(h);
                        if (m > kept) { kept = m; keep = h; }
                    }
                    if (kept > 0 && (held < minHold || best < kept + margin)) heading = keep;
                }
                if (Math.Abs(DeltaAngle(heading, lastHeading)) > 40f) held = 0; else held++;
                tack = 1; lastHeading = heading;
                // sail it: four short steps a tick, as smooth as the player's boat (no skipping past a buoy or through a rock)
                for (int sub = 0; sub < 4 && !finished; sub++)
                {
                    float st = dt / 4f;
                    float turn = DeltaAngle(yaw, heading), maxTurn = 110f * st;   // 110 degrees a second
                    yaw += Math.Max(-maxTurn, Math.Min(maxTurn, turn));
                    float facing = Math.Max(0f, 1f - Math.Abs(DeltaAngle(yaw, heading)) / 120f);
                    float want = top * WindFactor(yaw, windTo, windStr) * (0.35f + 0.65f * facing);
                    speed = speed < want ? Math.Min(want, speed + 4f * st) : Math.Max(want, speed - 4f * st);
                    float hx = (float)Math.Sin(yaw * Math.PI / 180), hz = (float)Math.Cos(yaw * Math.PI / 180);
                    CurrentAt(c, x, z, out float cx, out float cz);
                    x += (hx * speed + lwx + cx) * st; z += (hz * speed + lwz + cz) * st;
                    foreach (var (rx, rz) in c.Rocks)
                    {
                        float d = Dist(x, z, rx, rz);
                        if (d >= RockRadius) continue;
                        float ax = d > 0.001f ? (x - rx) / d : -hx, az = d > 0.001f ? (z - rz) / d : -hz;
                        x = rx + ax * (RockRadius + 0.6f); z = rz + az * (RockRadius + 0.6f);   // bounce off, as the player's boat does
                        speed = -1.5f;
                        if (t - lastHit >= HitCooldownTicks) { hits++; lastHit = t; }
                        break;
                    }
                    if (Dist(x, z, bx, bz) <= BuoyRadius && t - lastBuoy >= MinTicksPerBuoy)
                    {
                        lastBuoy = t;
                        next++; closest = float.MaxValue; sinceCloser = 0; ferrying = false; ferryTicks = 0;
                        if (next >= v.Buoys) finished = true;
                        break;
                    }
                }
            }
            return Math.Max(1, t);
        }

        /// <summary>
        /// Where to steer for the buoy at (bx, bz). A sailor getting nowhere against the stream tries another way in: out of
        /// the band on the buoy's side if they're in it, or, for a buoy in the stream, round to a spot above it so the current
        /// carries them on. Fighting the stream head-on gets nowhere when it runs nearly as fast as the boat. Once picked,
        /// the detour mark is held until reached (or given up on), not changed every moment.
        /// </summary>
        static (float x, float z) Approach(SeaCourse c, float x, float z, float bx, float bz, bool stalled, ref bool ferrying, ref float wx, ref float wz, ref int ferryTicks)
        {
            if (ferrying)
            {
                if (Dist(x, z, wx, wz) < 3f || ++ferryTicks > 60) ferrying = false;
                else return (wx, wz);
            }
            if (!stalled || c.CurSpeed <= 0) return (bx, bz);
            float px = c.CurDirZ, pz = -c.CurDirX;   // across the band
            float Along(float ax, float az) => (ax - c.CurX) * c.CurDirX + (az - c.CurZ) * c.CurDirZ;
            float Across(float ax, float az) => (ax - c.CurX) * px + (az - c.CurZ) * pz;
            bool InBand(float ax, float az) => Math.Abs(Across(ax, az)) < CurrentHalfWidth + 1.5f && Math.Abs(Along(ax, az)) < c.CurLen * 0.5f;
            float bAcross = Across(bx, bz), side = bAcross >= 0 ? 1f : -1f;   // leave the band on the buoy's side
            float edge = side * (CurrentHalfWidth + 2.5f);
            float[] ups;
            float baseAlong;
            if (InBand(x, z) && !InBand(bx, bz)) { baseAlong = Along(x, z); ups = new[] { 3f, 6f, 0f, 9f }; }       // get out of the stream
            else if (InBand(bx, bz) && Along(x, z) > Along(bx, bz) - 1.5f) { baseAlong = Along(bx, bz); ups = new[] { 5f, 8f, 3f, 11f }; }   // come at it from above
            else return (bx, bz);
            foreach (float up in ups)   // a spot that isn't on a rock
            {
                float qx = c.CurX + c.CurDirX * (baseAlong - up) + px * edge, qz = c.CurZ + c.CurDirZ * (baseAlong - up) + pz * edge;
                if (!c.Rocks.All(r => Dist(qx, qz, r.x, r.z) > RockRadius + 2.5f)) continue;
                ferrying = true; ferryTicks = 0; wx = qx; wz = qz;
                return (wx, wz);
            }
            return (bx, bz);
        }

        /// <summary>
        /// One lap by an AI sailor, steered for real (<see cref="SailLap"/>), paid exactly as the player's lap is: XP for the
        /// time taken (capped), plus the clean-lap bonus if no rock was struck; each rock costs some life (never the last
        /// point). Now and then they salvage flotsam on the way. Returns the ticks the lap took.
        /// </summary>
        public static long AiLap(Simulation s, Adventurer a, ResourceNodeDef n)
        {
            var v = new VoyageRun { Node = n.Id, Seed = s.Rng.Range(1, int.MaxValue), Buoys = BuoysFor(s.Db, n), StartTick = s.Tick };
            long ticks = SailLap(s.Db, a, n, v, s.Rng, s.Tick, out int hits, out bool finished);
            int tier = Math.Max(0, Tier(s.Db, n));
            for (int i = 0; i < hits; i++)
            {
                int dmg = Math.Min(Math.Max(0, a.Hitpoints - 1), 1 + tier * 2 + s.Rng.Range(0, 2));
                a.Hitpoints -= dmg;
            }
            if (finished)
            {
                long spent = Math.Min(ticks, (long)v.Buoys * CapTicksPerBuoy);
                s.AddXp(a, Skill, XpPerTick(s.Db, a, n) * (spent + (hits == 0 ? v.Buoys * LapBonusBuoys : 0)));
            }
            if (n.Finds.Count > 0 && s.Rng.Chance(AiFindChance))
            {
                var item = RollFind(n, s.Rng, out int qty);
                if (item != null) Give(s, a, item, qty, out _);
            }
            return ticks;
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
