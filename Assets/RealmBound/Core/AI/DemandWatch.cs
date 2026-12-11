using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.AI
{
    /// <summary>A group niche the director watches: a raid lair, a lawless hunting ground or an arena (generated from content).</summary>
    public class Niche
    {
        public string Key, Name;
        public GoalKind Kind;
        public float Tried, Failed, Won;   // decaying tallies (half-life DemandWatch.OutcomeHalfLife)
        public int Active;                 // online adventurers pursuing it now
        public int Capacity;               // adventurers the content serves at once in one world (0 = no limit)
        public long LastWon = -1;
        public float Damp = 1f, Boost;
        public readonly Dictionary<int, int> ActiveIn = new Dictionary<int, int>();
    }

    /// <summary>
    /// Demand feedback for the population director. It watches what adventurers choose and what comes of it (raids
    /// cleared or never gathered, PvP kills, arena runs, contested resource nodes, who is online in which world), and
    /// turns that into appeal multipliers the Brain reads: crowded or failing niches lose appeal, empty ones gain it,
    /// and worlds drift toward their fair share of the online population. It only changes preferences: it never
    /// assigns anyone, and it creates nothing.
    /// </summary>
    public class DemandWatch
    {
        readonly Simulation _s;
        ContentDb Db => _s.Db;
        public readonly Dictionary<string, Niche> Niches = new Dictionary<string, Niche>();
        // kept in the world state, so it's saved with the realm
        Dictionary<string, float> _contested => _s.State.Demand.Contested;
        readonly Dictionary<int, int> _online = new Dictionary<int, int>();
        readonly Dictionary<int, float> _eligible = new Dictionary<int, float>();
        readonly Dictionary<int, float> _balance = new Dictionary<int, float>();
        int _onlineTotal;

        /// <summary>Outcomes fade with a half-life of half a game day; contested nodes, a transient thing, in a few hours.</summary>
        public const long OutcomeHalfLife = Simulation.TicksPerHour * 12, ContestHalfLife = Simulation.TicksPerHour * 3;

        public DemandWatch(Simulation s)
        {
            _s = s;
            foreach (var l in Db.LocationList)
            {
                if (l.MinParty > 0 && l.Monsters.Count > 0)
                    Niches["raid:" + l.Id] = new Niche { Key = "raid:" + l.Id, Name = l.Name, Kind = GoalKind.Raid };
                if (l.Pvp) Niches["hunt:" + l.Id] = new Niche { Key = "hunt:" + l.Id, Name = l.Name, Kind = GoalKind.HuntPlayers };
            }
            if (Db.Worlds.Any(w => w.Pvp)) Niches["hunt:wilds"] = new Niche { Key = "hunt:wilds", Name = "PvP-world wilds", Kind = GoalKind.HuntPlayers };
            foreach (var mg in Db.Minigames.Values) Niches["minigame:" + mg.Id] = new Niche { Key = "minigame:" + mg.Id, Name = mg.Name, Kind = GoalKind.Minigame };
            // a loaded realm picks up where the director left off (older saves have nothing here and start fresh)
            if (_s.State.Demand == null) _s.State.Demand = new DirectorMemory();
            if (_s.State.Demand.Contested == null) _s.State.Demand.Contested = new Dictionary<string, float>();
            if (_s.State.Demand.Niches == null) _s.State.Demand.Niches = new Dictionary<string, NicheMemory>();
            foreach (var kv in _s.State.Demand.Niches)
                if (Niches.TryGetValue(kv.Key, out var n)) { n.Tried = kv.Value.Tried; n.Failed = kv.Value.Failed; n.Won = kv.Value.Won; n.LastWon = kv.Value.LastWon; }
        }

        /// <summary>Copies the niche tallies into the world state (called at each refresh, so a save always has them).</summary>
        void Remember()
        {
            var mem = _s.State.Demand.Niches;
            foreach (var n in Niches.Values)
            {
                if (n.Tried < 0.01f && n.Failed < 0.01f && n.Won < 0.01f && n.LastWon < 0) { mem.Remove(n.Key); continue; }
                if (!mem.TryGetValue(n.Key, out var m)) mem[n.Key] = m = new NicheMemory();
                m.Tried = n.Tried; m.Failed = n.Failed; m.Won = n.Won; m.LastWon = n.LastWon;
            }
        }

        /// <summary>The niche a goal belongs to, or null for everyday goals the activity coverage already looks after.</summary>
        public string KeyOf(Goal g)
        {
            if (g == null) return null;
            switch (g.Kind)
            {
                case GoalKind.Raid: return "raid:" + g.Item;
                case GoalKind.Minigame: return "minigame:" + g.Item;
                case GoalKind.HuntPlayers: return g.Item != null && Db.Locations.TryGetValue(g.Item, out var l) && l.Pvp ? "hunt:" + g.Item : "hunt:wilds";
            }
            return null;
        }

        Niche Of(Goal g) { var k = KeyOf(g); return k != null && Niches.TryGetValue(k, out var n) ? n : null; }

        // ---------- what the director observes ----------
        public void Chosen(Goal g) { var n = Of(g); if (n != null) n.Tried++; }
        public void Failed(Goal g) { var n = Of(g); if (n != null) n.Failed++; }

        /// <summary>Someone gave up at a spot because every node or monster there was taken.</summary>
        public void NoteContested(string activityId, int world)
        {
            var key = activityId + "|" + world;
            _contested[key] = (_contested.TryGetValue(key, out var c) ? c : 0) + 1;
        }

        public void OnEvent(SimEvent e)
        {
            Niche n = null; float won = 1;
            switch (e.Type)
            {
                case SimEventType.RaidCleared: Niches.TryGetValue("raid:" + e.Location, out n); won = Math.Max(1, e.Value); break;
                case SimEventType.MinigameWon: Niches.TryGetValue("minigame:" + e.Item, out n); break;
                case SimEventType.PlayerKilled:
                    Niches.TryGetValue(e.Location != null && Db.Locations.TryGetValue(e.Location, out var l) && l.Pvp ? "hunt:" + e.Location : "hunt:wilds", out n); break;
                case SimEventType.NodeContested: NoteContested($"gather:{e.Item}@{e.Location}", e.World); return;
            }
            if (n == null) return;
            n.Won += won; n.LastWon = _s.Tick;
        }

        // ---------- periodic refresh (from PopulationDirector.Refresh) ----------
        public void Refresh(bool eligibility)
        {
            int dt = _s.State.Settings.DirectorIntervalTicks;
            float fo = (float)Math.Pow(0.5, dt / (double)OutcomeHalfLife), fc = (float)Math.Pow(0.5, dt / (double)ContestHalfLife);
            foreach (var n in Niches.Values) { n.Tried *= fo; n.Failed *= fo; n.Won *= fo; n.Active = 0; n.ActiveIn.Clear(); }
            if (_contested.Count > 0)
                foreach (var k in _contested.Keys.ToList()) { float v = _contested[k] * fc; if (v < 0.05f) _contested.Remove(k); else _contested[k] = v; }

            _online.Clear(); _onlineTotal = 0;
            foreach (var a in _s.State.Adventurers)
            {
                if (!a.Online) continue;
                if (!a.IsHuman) { _online[a.World] = (_online.TryGetValue(a.World, out var o) ? o : 0) + 1; _onlineTotal++; }
                var n = Of(a.Current);
                if (n == null) continue;
                n.Active++;
                n.ActiveIn[a.World] = (n.ActiveIn.TryGetValue(a.World, out var c) ? c : 0) + 1;
            }
            foreach (var n in Niches.Values)
            {
                if (n.Kind == GoalKind.Raid)
                {
                    // a lair serves one full party per boss at a time
                    var lair = Db.Locations[n.Key.Substring(5)];
                    n.Capacity = Party.MaxSize * Math.Max(1, _s.MonsterCount(lair.Id, lair.Monsters[0].Monster));
                }
                // outcomes: the share of tries that end well (with one imagined success, so a quiet niche starts at full appeal)
                float r = (n.Won + 1f) / (n.Won + n.Failed + 1f);
                n.Damp = 0.2f + 0.8f * r;
                // an empty niche: nobody has managed it for a while, and few are trying
                float sinceHours = (_s.Tick - (n.LastWon < 0 ? 0 : n.LastWon)) / (float)Simulation.TicksPerHour;
                // (a nudge, not a takeover: at most +50%, so the niche wins only for those who already rate it highly)
                bool empty = n.LastWon < 0 || _s.Tick - n.LastWon > OutcomeHalfLife;
                n.Boost = empty && n.Failed < 1f + n.Tried * 0.5f ? 0.2f + 0.3f * Math.Min(1f, sinceHours / 12f) : 0f;
            }
            Remember();
            if (eligibility) RefreshEligibility();
            // worlds: their fair share of who's online is their preference weight times how many may enter
            float wsum = 0;
            foreach (var w in Db.Worlds) wsum += w.PreferenceWeight * (_eligible.TryGetValue(w.Id, out var e) ? e : 1f);
            _balance.Clear();
            foreach (var w in Db.Worlds)
            {
                float fair = wsum <= 0 ? 0 : _onlineTotal * w.PreferenceWeight * (_eligible.TryGetValue(w.Id, out var e) ? e : 1f) / wsum;
                int pop = _online.TryGetValue(w.Id, out var p) ? p : 0;
                _balance[w.Id] = Math.Max(0.25f, Math.Min(3f, (fair + 3f) / (pop + 3f)));
            }
        }

        void RefreshEligibility()
        {
            _eligible.Clear();
            var all = _s.State.Adventurers;
            int stride = Math.Max(1, all.Count / 300), seen = 0;
            var counts = new Dictionary<int, int>();
            for (int i = 0; i < all.Count; i += stride)
            {
                if (all[i].IsHuman) continue;
                seen++;
                foreach (var w in Db.Worlds) if (WorldRules.CanEnter(_s, w, all[i], out _)) counts[w.Id] = (counts.TryGetValue(w.Id, out var c) ? c : 0) + 1;
            }
            foreach (var w in Db.Worlds) _eligible[w.Id] = seen == 0 ? 1f : (counts.TryGetValue(w.Id, out var c) ? c : 0) / (float)seen;
        }

        // ---------- what the Brain reads ----------
        /// <summary>
        /// Appeal multiplier for a candidate goal (1 for everyday goals): crowded or failing niches are damped, empty ones
        /// boosted. Only those who already put the goal on their list ever see it.
        /// </summary>
        public float Appeal(Goal g, int world)
        {
            var n = Of(g);
            if (n == null) return 1f;
            float crowd = 1f;
            if (n.Capacity > 0 && n.ActiveIn.TryGetValue(world, out var here) && here > n.Capacity) crowd = n.Capacity / (float)here;
            return n.Damp * crowd * (1f + n.Boost);
        }

        /// <summary>How the director weighs a world for someone choosing where to log in: below its fair share draws, above it repels.</summary>
        public float WorldBalance(int world) => _balance.TryGetValue(world, out var b) ? b : 1f;

        /// <summary>Recent "all nodes taken" / "no free monsters" failures at a spot in one world (fades over a few hours).</summary>
        public float Contested(string activityId, int world) => _contested.TryGetValue(activityId + "|" + world, out var v) ? v : 0f;

        public string Report()
        {
            var parts = Niches.Values.OrderBy(n => n.Key).Select(n => $"{n.Key} x{n.Damp * (1f + n.Boost):0.00} (active {n.Active}, won {n.Won:0}, failed {n.Failed:0})");
            var worlds = Db.Worlds.Select(w => $"W{w.Id} x{WorldBalance(w.Id):0.00}");
            return "Director demand: " + string.Join("; ", parts) + "\nDirector world balance: " + string.Join(", ", worlds)
                 + $" | contested gathering spots {_contested.Count(kv => kv.Value >= 1f)}";
        }
    }
}
