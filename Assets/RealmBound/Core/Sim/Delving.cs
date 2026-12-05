using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Util;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Delving dungeons: each delve entrance generates a floor of rooms filled with real monsters chosen for the
    /// adventurer's strength, ending in a boss. Fights use the normal combat code (same accuracy, damage, food, prayers
    /// and drops). Delving XP is earned per room at the same hourly rate as the old lap courses (plus a little for
    /// the danger), capped per room so dawdling earns nothing extra. Humans and AI enter, fight and clear the same way.
    /// </summary>
    public static class Delving
    {
        public const string Skill = "delving";
        public const int RoomWalkTicks = 8;                       // walking to the next room (AI; the player walks it)
        public const long RoomXpCapTicks = 4 * Simulation.TicksPerMinute;
        public const float DungeonXpBonus = 1.15f;                // a little more than laps: you're risking your life
        public const string ChestItem = "delver_bones";

        public static bool IsDungeon(ResourceNodeDef n) => n != null && n.Skill == Skill && n.Products.Count == 0;
        public static bool IsDelve(ActionState act) => act != null && act.DelveNode != null;

        /// <summary>0 for the first dungeon, 1 for the next, ...</summary>
        public static int Tier(ContentDb db, ResourceNodeDef n) =>
            db.Nodes.Values.Where(IsDungeon).OrderBy(x => x.Level).Select(x => x.Id).ToList().IndexOf(n.Id);

        /// <summary>Monsters found in the world that this adventurer could face on this floor.</summary>
        /// <summary>Farmyard animals and other things too feeble to guard a dungeon (chickens, cows, goblins).</summary>
        public const int CritterLevel = 5;

        public static List<MonsterDef> Candidates(ContentDb db, Adventurer a, ResourceNodeDef n)
        {
            var arena = n.Minigame != null && db.Minigames.TryGetValue(n.Minigame, out var mgd) ? mgd : null;
            int lvl = n.Minigame != null ? Math.Max(3, (int)(a.CombatLevel * (arena?.Difficulty ?? 1f))) : n.Level;   // a minigame arena matches the fighter, not a dungeon tier
            int lo = (int)(lvl * 0.6f), hi = 10 + (int)(lvl * 1.3f);
            var world = db.Activities.Where(x => x.Kind == ActivityKind.Combat).Select(x => db.Monsters[x.Target]).Distinct()
                .Where(m => m.Dungeon == null && GameRules.CanFight(db, a, m)).ToList();
            // the dungeon's own residents always belong on its floors, whatever their level
            var own = db.Monsters.Values.Where(m => m.Dungeon == n.Id && GameRules.CanFight(db, a, m)).ToList();
            bool Survivable(MonsterDef m, float hpShare)
            {
                GameRules.EstimateFight(db, a, m, out float ttk, out float dmg);
                return ttk < 250 && dmg < a.MaxHp * hpShare;
            }
            var pick = world.Where(m => { int c = ContentDb.CombatLevelOf(m); return c >= Math.Max(lo, CritterLevel) && c <= hi; })
                .Concat(own).Where(m => Survivable(m, 0.6f)).ToList();
            if (pick.Count < 2)   // too weak for this floor's usual crowd: the floor goes easy on them (critters only as a last resort)
                pick = world.Where(m => ContentDb.CombatLevelOf(m) <= hi && ContentDb.CombatLevelOf(m) >= CritterLevel).Concat(own)
                    .Where(m => Survivable(m, 0.9f)).OrderByDescending(ContentDb.CombatLevelOf).Take(4).ToList();
            if (pick.Count < 2)
                pick = world.Concat(own).Where(m => ContentDb.CombatLevelOf(m) <= hi && Survivable(m, 0.9f)).OrderByDescending(ContentDb.CombatLevelOf).Take(4).ToList();
            return pick.Distinct().OrderBy(ContentDb.CombatLevelOf).ThenBy(m => m.Id).ToList();
        }

        /// <summary>Lay out a new floor. Deterministic for a seed, so the client builds the same rooms.</summary>
        public static DelveRun Generate(ContentDb db, Adventurer a, ResourceNodeDef n, string loc, int seed, long tick)
        {
            var c = Candidates(db, a, n);
            if (c.Count == 0) return null;
            var rng = new Rng((ulong)(uint)seed * 2654435761UL + 1);
            int tier = Math.Max(0, Tier(db, n));
            var mg = n.Minigame != null && db.Minigames.TryGetValue(n.Minigame, out var mgd) ? mgd : null;
            var run = new DelveRun { Node = n.Id, Location = loc, Seed = seed, Rooms = mg != null ? mg.Waves : 3 + tier + 1, StartTick = tick, RoomStartTick = tick };
            for (int room = 0; room < run.Rooms - 1; room++)
            {
                int count = rng.Range(1, 3 + (tier >= 2 ? 1 : 0) + 1);
                for (int i = 0; i < count; i++)
                {
                    // early rooms lean on the weaker monsters, later rooms on the stronger
                    float bias = (room + 1f) / run.Rooms;
                    var w = c.Select((m, k) => (float)Math.Pow(1.0 + Math.Abs(k / Math.Max(1f, c.Count - 1f) - bias) * 4, -2)).ToList();
                    var md = c[rng.WeightedIndex(w)];
                    run.Foes.Add(new DelveFoe { Monster = md.Id, Room = room, MaxHp = md.Hitpoints, M = new MonsterInstance { Hp = md.Hitpoints } });
                }
            }
            var boss = c[c.Count - 1];
            int bossHp = boss.Hitpoints * 2;
            run.Foes.Add(new DelveFoe { Monster = boss.Id, Room = run.Rooms - 1, Boss = true, MaxHp = bossHp, M = new MonsterInstance { Hp = bossHp } });
            return run;
        }

        public static bool CanEnter(ContentDb db, Adventurer a, ResourceNodeDef n, out string why)
        {
            why = null;
            if (!IsDungeon(n)) { why = "That isn't a dungeon."; return false; }
            if (a.Skills.Level(Skill) < n.Level) { why = $"You need level {n.Level} Delving."; return false; }
            var mg = n.Minigame != null && db.Minigames.TryGetValue(n.Minigame, out var m) ? m : null;
            if (mg != null && a.CombatLevel < mg.MinCombat) { why = $"{mg.Name} takes fighters of combat {mg.MinCombat} and up."; return false; }
            if (!GameRules.CombatReady(db, a, out _, out _, out why)) return false;
            if (Candidates(db, a, n).Count == 0) { why = "You're not strong enough for anything down there yet."; return false; }
            return true;
        }

        public static DelveRun Enter(Simulation s, Adventurer a, ResourceNodeDef n, string loc, out string why)
        {
            if (!CanEnter(s.Db, a, n, out why)) return null;
            var run = Generate(s.Db, a, n, loc, s.Rng.Range(1, int.MaxValue), s.Tick);
            if (run == null) { why = "You're not strong enough for anything down there yet."; return null; }
            a.Delve = run;
            a.KnownLocations.Add(loc);
            return run;
        }

        /// <summary>The next living monster in the room being cleared, or -1.</summary>
        public static int NextFoe(DelveRun run)
        {
            for (int i = 0; i < run.Foes.Count; i++) if (run.Foes[i].Room == run.Room && !run.Foes[i].Dead) return i;
            return -1;
        }

        public static double XpPerTick(ContentDb db, Adventurer a, ResourceNodeDef n) =>
            GameRules.ProductXp(n, 0) * GameRules.GatherChance(n, a.Skills.Level(Skill), 1) / Math.Max(1, n.AttemptTicks) * DungeonXpBonus;   // ProductXp already carries the skill's XP rate

        /// <summary>Called after a dungeon monster dies. Clears rooms, pays Delving XP and the chest. Returns extra ticks (walking on).</summary>
        public static long OnFoeKilled(Simulation s, Adventurer a, DelveRun run, out bool finished, out string msg)
        {
            finished = false; msg = null;
            run.Kills++;
            if (run.Foes.Any(f => f.Room == run.Room && !f.Dead)) return 0;
            var n = s.Db.Nodes[run.Node];
            var mg = Minigames.Of(s.Db, n);
            if (mg != null)
            {
                // a minigame wave: points instead of Delving XP, a short breather before the next wave
                run.Room++;
                bool last = run.Room >= run.Rooms;
                run.RoomStartTick = s.Tick + (a.IsHuman ? 0 : RoomWalkTicks);
                msg = Minigames.OnWave(s, a, mg, run, last);
                if (last) { finished = true; run.Complete = true; if (!a.IsHuman) Minigames.AiSpend(s, a, mg); }
                return a.IsHuman || last ? 0 : RoomWalkTicks;
            }
            long spent = Math.Min(RoomXpCapTicks, Math.Max(10, s.Tick - run.RoomStartTick));
            double xp = XpPerTick(s.Db, a, n) * spent;
            s.AddXp(a, Skill, xp);
            run.XpEarned += xp;
            run.Room++;
            run.RoomStartTick = s.Tick + (a.IsHuman ? 0 : RoomWalkTicks);
            if (run.Room < run.Rooms)
            {
                msg = run.Room == run.Rooms - 1 ? $"Room cleared (+{xp:N0} Delving XP). The boss waits beyond the next door..." : $"Room cleared (+{xp:N0} Delving XP). The next door grinds open.";
                return a.IsHuman ? 0 : RoomWalkTicks;
            }
            // floor complete: the boss's chest and a bonus for finishing
            finished = true;
            run.Complete = true;
            int tier = Math.Max(0, Tier(s.Db, n));
            double bonus = XpPerTick(s.Db, a, n) * Simulation.TicksPerMinute;
            s.AddXp(a, Skill, bonus);
            run.XpEarned += bonus;
            int bones = 1 + tier;
            int got = 0; bool banked = false;
            if (s.Db.Items.ContainsKey(ChestItem))
            {
                got = a.Inv.Add(s.Db, ChestItem, bones);
                if (got < bones) { a.Bank.Add(s.Db, ChestItem, bones - got); banked = true; got = bones; }   // a full pack: the chest's contents are sent to the bank
            }
            if (got > 0) { a.CollectionLog.Add(ChestItem); s.State.EconomyToday.ItemsGathered += got; s.Ledger.Made(ChestItem, got); }
            a.DelvesDone++;
            if (a.DelvesDone == 1 || a.DelvesDone % 25 == 0) a.Milestone(s.Tick, $"Cleared {(a.DelvesDone == 1 ? "their first dungeon floor" : a.DelvesDone + " dungeon floors")} ({n.Name})");
            s.Publish(new SimEvent { Type = SimEventType.DungeonCleared, Actor = a.Id, Location = run.Location, Item = n.Id, Value = (long)run.XpEarned, World = a.World });
            msg = $"Floor cleared! The boss's chest holds {bones} delver bones{(banked ? " (sent to your bank — your pack is full)" : "")}. ({run.XpEarned:N0} Delving XP this floor.)" + (a.IsHuman ? " Take the portal back up when you're ready." : "");
            return 0;
        }
    }
}
