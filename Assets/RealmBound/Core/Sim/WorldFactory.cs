using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Builds a new world. Adventurers start as genuine beginners and the realm's history is simulated
    /// (accelerated, same rules) so veterans earn their levels rather than being generated with them.
    /// </summary>
    public static class WorldFactory
    {
        /// <summary>
        /// Where a new realm's clock starts (real time, so the realm's day follows yours). Tests pin it, since who is
        /// online depends on the time of day.
        /// </summary>
        public static Func<DateTime> Clock = () => DateTime.UtcNow;

        public static Simulation Create(ContentDb db, long seed, int population, double historyDays, Action<string, float> progress = null)
        {
            var state = new WorldState { Seed = seed, EpochUtc = Clock().AddDays(-historyDays) };
            var sim = new Simulation(db, state);
            var factory = new PopulationFactory(sim);
            // ~35% of the population founded the world; the rest join throughout its history
            int founders = Math.Max(1, (int)(population * (historyDays > 0 ? 0.35 : 1.0)));
            for (int i = 0; i < founders; i++) Join(sim, factory);
            long historyTicks = (long)(historyDays * Simulation.TicksPerDay);
            int remaining = population - founders;
            var joinTicks = new List<long>();
            for (int i = 0; i < remaining; i++) joinTicks.Add((long)(historyTicks * Math.Pow(sim.Rng.NextDouble(), 0.8)));
            joinTicks.Sort();
            int j = 0;
            long chunk = Math.Max(1, historyTicks / 200);
            for (long t = 0; t < historyTicks; t += chunk)
            {
                long end = Math.Min(historyTicks, t + chunk);
                while (sim.Tick < end)
                {
                    while (j < joinTicks.Count && joinTicks[j] <= sim.Tick) { Join(sim, factory); j++; }
                    sim.StepTick();
                }
                progress?.Invoke($"Simulating the realm's history: day {Math.Min(sim.Day + 1, Math.Ceiling(historyDays)):0} of {Math.Ceiling(historyDays)}", (float)end / Math.Max(1, historyTicks));
            }
            while (j < joinTicks.Count) { Join(sim, factory); j++; }
            sim.State.RngState = sim.Rng.State;
            return sim;
        }

        public const int ArrivalsPerMinute = 10;

        internal static void AdmitNewcomers(Simulation sim)
        {
            var settings = sim.State.Settings;
            int target = Math.Min(settings.PopulationTarget, SimSettings.MaxRealmPopulation);
            int missing = target - sim.State.Adventurers.Count(a => !a.IsHuman);
            if (missing > 0)
            {
                // Use the same starter kit, unique names and scheduler as a new realm.
                var factory = new PopulationFactory(sim);
                for (int i = 0; i < Math.Min(ArrivalsPerMinute, missing); i++) Join(sim, factory);
            }
            if (missing <= ArrivalsPerMinute) settings.PopulationTarget = 0;
        }

        public static Adventurer Join(Simulation sim, PopulationFactory f, Archetype? arche = null)
        {
            var a = f.Create(arche);
            PopulationFactory.StarterKit(sim, a);
            return sim.AddAdventurer(a);
        }

        public static Adventurer CreateHuman(Simulation sim, string name, Appearance look, bool ironman = false)
        {
            var f = new PopulationFactory(sim);
            if (f.NameTaken(name)) throw new InvalidOperationException("That name is taken by another adventurer.");
            if (sim.Characters.Count >= Simulation.MaxCharacters) throw new InvalidOperationException($"A realm holds up to {Simulation.MaxCharacters} characters.");
            var cur = sim.Human;
            if (cur != null && cur.Online) throw new InvalidOperationException("Log out first.");
            if (cur != null && cur.PartyId > 0) sim.Groups.Leave(cur, "switched character");
            var a = new Adventurer { Name = name, IsHuman = true, Look = look ?? new Appearance(), Ironman = ironman, Archetype = Archetype.Beginner, Knowledge = 0 };
            a.Chat.Talkativeness = 0;
            PopulationFactory.StarterKit(sim, a);
            a.Location = sim.Db.HumanSpawnLocation;   // humans begin on the tutorial island; AI arrive on the mainland
            a.KnownLocations.Add(a.Location);
            sim.AddAdventurer(a);
            sim.State.HumanId = a.Id;
            return a;
        }
    }
}
