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
            if (DesignedFor(db, a, n) is DungeonDef dd)
                return DesignedFoes(db, dd).OrderBy(ContentDb.CombatLevelOf).ThenBy(m => m.Id).ToList();
            // (not up to the designed halls yet: the outer passages, a floor laid out fresh each time)
            var arena = n.Minigame != null && db.Minigames.TryGetValue(n.Minigame, out var mgd) ? mgd : null;
            int lvl = n.Minigame != null ? Math.Max(3, (int)(a.CombatLevel * (arena?.Difficulty ?? 1f))) : n.Level;   // a minigame arena matches the fighter, not a dungeon tier
            int lo = (int)(lvl * 0.6f), hi = 10 + (int)(lvl * 1.3f);
            var world = db.Activities.Where(x => x.Kind == ActivityKind.Combat).Select(x => db.Monsters[x.Target]).Distinct()
                .Where(m => m.Dungeon == null && GameRules.CanFight(db, a, m)).ToList();
            // the dungeon's own residents always belong on its floors, whatever their level
            var bosses = Designed(db, n)?.Rooms.Where(r => r.Boss).SelectMany(r => r.Foes.Select(f => f.Monster)).ToHashSet() ?? new HashSet<string>();
            var own = db.Monsters.Values.Where(m => m.Dungeon == n.Id && !bosses.Contains(m.Id) && GameRules.CanFight(db, a, m)).ToList();   // (a designed floor's boss stays in its own hall)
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
            if (DesignedFor(db, a, n) is DungeonDef dd)
            {
                var d = new DelveRun { Node = n.Id, Location = loc, Seed = seed, Rooms = dd.Rooms.Count, StartTick = tick, RoomStartTick = tick, Dungeon = dd.Id };
                for (int i = 0; i < dd.Rooms.Count; i++)
                    foreach (var fp in dd.Rooms[i].Foes)
                    {
                        if (!db.Monsters.TryGetValue(fp.Monster, out var md)) continue;
                        for (int k = 0; k < Math.Max(1, fp.Count); k++)
                        {
                            bool isBoss = dd.Rooms[i].Boss && !d.Foes.Any(f => f.Room == i);   // the first one in the boss's hall is the boss; the rest are its guards
                            d.Foes.Add(new DelveFoe { Monster = md.Id, Room = i, Boss = isBoss, MaxHp = md.Hitpoints, M = new MonsterInstance { Hp = md.Hitpoints } });
                        }
                    }
                return d;
            }
            var c = Candidates(db, a, n);
            if (c.Count == 0) return null;
            var rng = new Rng((ulong)(uint)seed * 2654435761UL + 1);
            if (Outer(db, n) is DungeonDef od) return OuterRun(db, n, od, c, rng, loc, seed, tick);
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
            if (run.Dungeon != null) EnterRoom(s, a, run, 0, out why);   // the first room's description (and trap), said on the way in
            return run;
        }

        /// <summary>The next living monster in the room being cleared, or -1.</summary>
        public static int NextFoe(DelveRun run)
        {
            if (run.Dungeon != null)
            {
                for (int i = 0; i < run.Foes.Count; i++) if (run.Foes[i].Room == run.Current && !run.Foes[i].Dead) return i;
                return -1;
            }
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
            int roomNow = run.Dungeon != null ? run.Current : run.Room;
            if (run.Foes.Any(f => f.Room == roomNow && !f.Dead)) return 0;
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
            if (run.Dungeon != null) return OnDesignedRoomCleared(s, a, run, n, out finished, out msg);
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
            msg = FloorComplete(s, a, run, n);
            finished = true;
            return 0;
        }

        static string FloorComplete(Simulation s, Adventurer a, DelveRun run, ResourceNodeDef n)
        {
            // floor complete: the boss's chest and a bonus for finishing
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
            return $"Floor cleared! The boss's chest holds {bones} delver bones{(banked ? " (sent to your bank — your pack is full)" : "")}. ({run.XpEarned:N0} Delving XP this floor.)" + (a.IsHuman ? " Take the portal back up when you're ready." : "");
        }

        // ===================== designed floors =====================
        public static DungeonDef Designed(ContentDb db, ResourceNodeDef n) =>
            n != null && n.Minigame == null && db.Dungeons.TryGetValue(n.Id, out var dd) && dd.Rooms.Count > 0 ? dd : null;
        static List<MonsterDef> DesignedFoes(ContentDb db, DungeonDef dd) =>
            dd.Rooms.SelectMany(r => r.Foes.Select(f => f.Monster)).Distinct().Where(db.Monsters.ContainsKey).Select(id => db.Monsters[id]).ToList();

        /// <summary>The designed floor, if this adventurer is up to it: every resident fair game and the boss survivable.
        /// Anyone weaker gets the outer passages instead (a floor laid out fresh from easier monsters).</summary>
        public static DungeonDef DesignedFor(ContentDb db, Adventurer a, ResourceNodeDef n)
        {
            var dd = Designed(db, n);
            if (dd == null) return null;
            var foes = DesignedFoes(db, dd);
            if (foes.Count == 0 || foes.Any(m => !GameRules.CanFight(db, a, m))) return null;
            foreach (var r in dd.Rooms)
                foreach (var f in r.Foes)
                {
                    GameRules.EstimateFight(db, a, db.Monsters[f.Monster], out float t, out float dmg);
                    if (t * Math.Max(1, f.Count) >= (r.Boss ? 500 : 300) || dmg * Math.Max(1, f.Count) >= a.MaxHp * (r.Boss ? 0.9f : 0.75f)) return null;
                }
            return dd;
        }
        /// <summary>The outer passages of a delve: a designed floor for anyone not yet up to its main halls.</summary>
        public static DungeonDef Outer(ContentDb db, ResourceNodeDef n) =>
            n == null || n.Minigame != null ? null : db.Dungeons.Values.FirstOrDefault(d => d.OuterOf == n.Id && d.Rooms.Count > 0);

        public static readonly string[] Roles = { "@weak", "@mid", "@strong", "@boss" };

        /// <summary>
        /// Lay out the outer passages: the designed rooms, each role filled from the monsters fit for this delver (weakest
        /// third, middle, strongest third), and the strongest of them as the boss, tougher than usual.
        /// </summary>
        static DelveRun OuterRun(ContentDb db, ResourceNodeDef n, DungeonDef od, List<MonsterDef> c, Rng rng, string loc, int seed, long tick)
        {
            var run = new DelveRun { Node = n.Id, Location = loc, Seed = seed, Rooms = od.Rooms.Count, StartTick = tick, RoomStartTick = tick, Dungeon = od.Id };
            int third = Math.Max(1, (c.Count + 2) / 3);
            MonsterDef Pick(string role)
            {
                if (role == "@boss") return c[c.Count - 1];
                int from = role == "@weak" ? 0 : role == "@mid" ? Math.Min(c.Count - 1, third) : Math.Max(0, c.Count - third);
                int to = role == "@weak" ? Math.Min(c.Count, third) : role == "@mid" ? Math.Min(c.Count, third * 2) : c.Count;
                if (role == "@strong" && c.Count > 1) to = c.Count - 1;   // the strongest of all is kept for the boss
                if (to <= from) { from = Math.Max(0, Math.Min(from, c.Count - 1)); to = from + 1; }
                return c[rng.Range(from, to)];
            }
            for (int i = 0; i < od.Rooms.Count; i++)
                foreach (var fp in od.Rooms[i].Foes)
                    for (int k = 0; k < Math.Max(1, fp.Count); k++)
                    {
                        var md = db.Monsters.TryGetValue(fp.Monster, out var fixedFoe) ? fixedFoe : Pick(fp.Monster);
                        bool boss = od.Rooms[i].Boss && fp.Monster == "@boss" && k == 0;
                        int hp = boss ? md.Hitpoints * 2 : md.Hitpoints;
                        var foe = new DelveFoe { Monster = md.Id, Room = i, Boss = boss, MaxHp = hp, M = new MonsterInstance { Hp = hp } };
                        if (boss) run.Foes.Insert(run.Foes.FindIndex(f => f.Room == i) is int at && at >= 0 ? at : run.Foes.Count, foe);
                        else run.Foes.Add(foe);
                    }
            return run;
        }

        public static DungeonDef Def(ContentDb db, DelveRun run) => run?.Dungeon != null && db.Dungeons.TryGetValue(run.Dungeon, out var dd) ? dd : null;

        public static readonly string[] Runes = { "Sun", "Moon", "Star", "Flame", "Wave", "Crown" };

        /// <summary>The rune levers by a lever door (each lever is known by its rune's index in <see cref="Runes"/>).</summary>
        public static List<int> LeverRunes(DungeonRoomDef rd) =>
            rd.Order.Count > 0 ? rd.Order.Select(x => Array.IndexOf(Runes, x)).Where(k => k >= 0).OrderBy(k => k).ToList() : Enumerable.Range(0, rd.Levers).ToList();

        /// <summary>The order a room's levers must be pulled: the riddle's, or one fixed by the floor's seed (and spelled out on the plaque).</summary>
        public static List<int> LeverOrder(DungeonDef dd, DelveRun run, int room)
        {
            var rd = dd.Rooms[room];
            if (rd.Order.Count > 0) return rd.Order.Select(x => Array.IndexOf(Runes, x)).Where(k => k >= 0).ToList();
            var r = new Rng((ulong)(uint)run.Seed * 31UL + (ulong)room * 977UL + 5);
            var order = Enumerable.Range(0, rd.Levers).ToList();
            for (int i = order.Count - 1; i > 0; i--) { int j = r.Range(0, i + 1); (order[i], order[j]) = (order[j], order[i]); }
            return order;
        }

        public static string Plaque(DungeonDef dd, DelveRun run, int room)
        {
            var rd = dd.Rooms[room];
            string riddle = rd.Riddle.Length > 0 ? rd.Riddle + " " : "";
            if (rd.Order.Count > 0) return riddle + "Beside the door: the " + string.Join(", ", LeverRunes(rd).Select(k => Runes[k])) + " levers.";
            return riddle + "The plaque reads: " + string.Join(", then ", LeverOrder(dd, run, room).Select(k => Runes[k % Runes.Length])) + ".";
        }

        /// <summary>
        /// Where each room of a designed floor sits on a grid (the client draws it from this). The main path winds east (+x)
        /// and north (+z) one cell at a time; each side room hangs off its main room to the south if the path came in from
        /// the west, or to the west if it came in from the south — the one free side no later room can reach — so rooms never overlap.
        /// </summary>
        public static List<(int x, int z, float half)> GridPlan(DungeonDef dd, int seed)
        {
            var rnd = new System.Random(seed);
            int n = dd.Rooms.Count;
            var cell = new (int x, int z)[n]; var half = new float[n];
            var outDir = new (int x, int z)[n]; var inDir = new (int x, int z)[n];
            var taken = new Dictionary<int, List<(int, int)>>();
            int prev = -1;
            for (int i = 0; i < n; i++)
            {
                var rd = dd.Rooms[i];
                if (rd.Side) continue;
                cell[i] = prev < 0 ? (0, 0) : (cell[prev].x + outDir[prev].x, cell[prev].z + outDir[prev].z);
                half[i] = rd.Boss ? 10f : 6.5f + (float)rnd.NextDouble() * 1.5f;
                outDir[i] = rnd.NextDouble() < 0.5 ? (1, 0) : (0, 1);
                inDir[i] = prev < 0 ? (0, 0) : (-outDir[prev].x, -outDir[prev].z);
                prev = i;
            }
            for (int i = 0; i < n; i++)
            {
                var rd = dd.Rooms[i];
                if (!rd.Side) continue;
                int from = Math.Max(0, MainIndex(dd, rd.From));
                if (!taken.TryGetValue(from, out var used)) taken[from] = used = new List<(int, int)>();
                var dir = new[] { (0, -1), (-1, 0) }.FirstOrDefault(d => d != inDir[from] && !used.Contains(d));
                if (dir == (0, 0)) dir = (0, -1);
                used.Add(dir);
                cell[i] = (cell[from].x + dir.Item1, cell[from].z + dir.Item2);
                half[i] = 5.5f;
            }
            return Enumerable.Range(0, n).Select(i => (cell[i].x, cell[i].z, half[i])).ToList();
        }

        static int MainIndex(DungeonDef dd, string id) => dd.Rooms.FindIndex(r => r.Id == id && !r.Side);
        static int PrevMain(DungeonDef dd, int i) { for (int k = i - 1; k >= 0; k--) if (!dd.Rooms[k].Side) return k; return -1; }
        public static int NextMain(DungeonDef dd, int i) { for (int k = i + 1; k < dd.Rooms.Count; k++) if (!dd.Rooms[k].Side) return k; return -1; }
        public static bool RoomClear(DelveRun run, int i) => !run.Foes.Any(f => f.Room == i && !f.Dead);

        /// <summary>Can this room be entered yet? The way on opens when the room before is cleared (and its levers solved); a vault needs the key.</summary>
        public static bool Accessible(DungeonDef dd, DelveRun run, int i, out string why)
        {
            why = null;
            if (i <= 0) return true;
            var rd = dd.Rooms[i];
            if (rd.Side)
            {
                int from = MainIndex(dd, rd.From);
                if (from >= 0 && !run.Cleared.Contains(from)) { why = "Clear the room first."; return false; }
                if (rd.Locked && !run.HasKey) { why = "The door is locked. Someone down here carries the key."; return false; }
                return true;
            }
            int prev = PrevMain(dd, i);
            if (prev >= 0 && !run.Cleared.Contains(prev)) { why = "Clear the room you're in first."; return false; }
            if (prev >= 0 && dd.Rooms[prev].Levers > 0 && !run.Solved.Contains(prev)) { why = "The door won't budge. The levers must be pulled in the right order."; return false; }
            return true;
        }

        /// <summary>Step into a room: a trap springs the first time (Agility dodges it, Thieving disarms it), an empty room is cleared at once.</summary>
        public static bool EnterRoom(Simulation s, Adventurer a, DelveRun run, int i, out string msg)
        {
            msg = null;
            var dd = Def(s.Db, run);
            if (dd == null || i < 0 || i >= dd.Rooms.Count) return false;
            if (!Accessible(dd, run, i, out msg)) return false;
            if (i != run.Current) run.LeverStep = 0;   // half-pulled levers spring back when you walk away
            run.Current = i;
            var rd = dd.Rooms[i];
            var parts = new List<string>();
            if (!run.Visited.Contains(i))
            {
                run.Visited.Add(i);
                if (rd.Text.Length > 0) parts.Add(rd.Text);
                if (rd.TrapDamage > 0)
                {
                    string skill = rd.TrapSkill ?? "agility";
                    int lvl = a.Skills.Level(skill);
                    double chance = rd.TrapLevel <= 0 ? 1 : Math.Min(1.0, 0.3 + 0.7 * lvl / (double)rd.TrapLevel);
                    if (s.Rng.NextDouble() < chance)
                    {
                        s.AddXp(a, skill, rd.TrapLevel * 3);
                        parts.Add(skill == "thieving" ? "You spot the trap and disarm it." : "The floor gives way, but you leap clear.");
                    }
                    else
                    {
                        int dmg = Math.Min(rd.TrapDamage, Math.Max(0, a.Hitpoints - 1));   // a trap hurts, but never finishes you
                        a.Hitpoints -= dmg;
                        parts.Add($"A trap! You take {dmg} damage." + (lvl < rd.TrapLevel ? $" ({(skill == "thieving" ? "Thieving" : "Agility")} {rd.TrapLevel} gets you past every time.)" : ""));
                    }
                }
            }
            if (RoomClear(run, i) && !run.Cleared.Contains(i)) parts.Add(ClearRoom(s, a, run, dd, i));
            msg = string.Join(" ", parts.Where(p => !string.IsNullOrEmpty(p)));
            return true;
        }

        /// <summary>Everything in a room is dead: mark it, hand over its chest, and take the key if its keeper fell.</summary>
        static string ClearRoom(Simulation s, Adventurer a, DelveRun run, DungeonDef dd, int i)
        {
            run.Cleared.Add(i);
            var rd = dd.Rooms[i];
            var said = new List<string>();
            if (rd.KeyCarrier != null && !run.HasKey) { run.HasKey = true; said.Add("A heavy iron key falls from the body. You take it."); }
            if (rd.Chest.Count > 0)
            {
                var got = new List<string>();
                foreach (var c in rd.Chest)
                {
                    if (!s.Db.Items.ContainsKey(c.Item)) continue;
                    int inPack = a.Inv.Add(s.Db, c.Item, c.Qty);
                    if (inPack < c.Qty) a.Bank.Add(s.Db, c.Item, c.Qty - inPack);
                    a.CollectionLog.Add(c.Item); s.Ledger.Made(c.Item, c.Qty);
                    got.Add($"{c.Qty}x {s.Db.ItemName(c.Item)}");
                }
                if (got.Count > 0) said.Add("You open the chest: " + string.Join(", ", got) + ".");
            }
            if (rd.Levers > 0 && !run.Solved.Contains(i)) said.Add($"A door with {rd.Levers} levers beside it bars the way on. A plaque is set in the wall.");
            run.Room = run.Cleared.Count(k => !dd.Rooms[k].Side);
            return string.Join(" ", said);
        }

        /// <summary>Pull one of the room's levers. The right order opens the door; a wrong one resets them (and a dart flies).</summary>
        public static bool PullLever(Simulation s, Adventurer a, DelveRun run, int room, int lever, out string msg)
        {
            msg = null;
            var dd = Def(s.Db, run);
            if (dd == null || room < 0 || room >= dd.Rooms.Count || dd.Rooms[room].Levers <= 0 || !LeverRunes(dd.Rooms[room]).Contains(lever)) { msg = "There's no lever there."; return false; }
            if (run.Solved.Contains(room)) { msg = "The door is already open."; return false; }
            if (!run.Cleared.Contains(room)) { msg = "Not with monsters at your back."; return false; }
            if (room != run.Current) { msg = "You're not by those levers."; return false; }
            var order = LeverOrder(dd, run, room);
            if (order[run.LeverStep] == lever)
            {
                run.LeverStep++;
                if (run.LeverStep >= order.Count)
                {
                    run.Solved.Add(room); run.LeverStep = 0;
                    s.AddXp(a, Skill, XpPerTick(s.Db, a, s.Db.Nodes[run.Node]) * 30);
                    msg = "The last lever clicks home and the door grinds open.";
                }
                else msg = $"The {Runes[lever % Runes.Length]} lever locks down with a clunk.";
                return true;
            }
            run.LeverStep = 0;
            int dart = Math.Min(2 + Tier(s.Db, s.Db.Nodes[run.Node]) * 2, Math.Max(0, a.Hitpoints - 1));
            a.Hitpoints -= dart;
            msg = $"Wrong lever: they all spring back up and a dart hits you for {dart}. Read the plaque.";
            return false;
        }

        static long OnDesignedRoomCleared(Simulation s, Adventurer a, DelveRun run, ResourceNodeDef n, out bool finished, out string msg)
        {
            finished = false;
            var dd = Def(s.Db, run);
            int i = run.Current;
            long spent = Math.Min(RoomXpCapTicks, Math.Max(10, s.Tick - run.RoomStartTick));
            double xp = XpPerTick(s.Db, a, n) * spent;
            s.AddXp(a, Skill, xp);
            run.XpEarned += xp;
            run.RoomStartTick = s.Tick;
            string said = run.Cleared.Contains(i) ? "" : ClearRoom(s, a, run, dd, i);
            if (dd.Rooms[i].Boss)
            {
                finished = true;
                msg = (said.Length > 0 ? said + " " : "") + FloorComplete(s, a, run, n);
                return 0;
            }
            msg = $"Room cleared (+{xp:N0} Delving XP)." + (said.Length > 0 ? " " + said : "");
            return 0;
        }

        /// <summary>
        /// An AI adventurer moves on after a room is cleared: into a side room if they fancy it (always the vault once they
        /// hold the key), back out of a finished side room, through lever doors (thinking it over takes a while; the careless
        /// pull the wrong one first) and on along the main path. Returns the ticks this takes; stops at the next room with
        /// monsters in it.
        /// </summary>
        public static long AiAdvance(Simulation s, Adventurer a, DelveRun run)
        {
            var dd = Def(s.Db, run);
            if (dd == null || run.Complete) return 0;
            long ticks = 0;
            for (int guard = 0; guard < 40 && !run.Complete; guard++)
            {
                int cur = run.Current;
                if (!RoomClear(run, cur)) break;
                var rd = dd.Rooms[cur];
                // a side room off this room, if they want it
                int side = -1;
                if (!rd.Side)
                    for (int k = 0; k < dd.Rooms.Count; k++)
                    {
                        var sr = dd.Rooms[k];
                        if (!sr.Side || sr.From != rd.Id || run.Visited.Contains(k) || !Accessible(dd, run, k, out _)) continue;
                        float want = sr.Locked ? 1f : 0.3f + a.P.Curiosity * 0.4f + a.P.RiskTolerance * 0.2f + (sr.Chest.Count > 0 ? 0.15f : 0f);
                        if (((uint)(a.Id * 2654435761u) ^ (uint)(run.Seed + k * 7919)) % 1000 / 1000f < want) { side = k; break; }
                    }
                if (side < 0 && rd.Side) side = MainIndex(dd, rd.From);   // back to the main path
                if (side >= 0) { ticks += RoomWalkTicks; EnterRoom(s, a, run, side, out _); continue; }
                // a locked vault further back that the key now opens
                int vault = dd.Rooms.FindIndex(r => r.Side && r.Locked && run.HasKey && !run.Visited.Contains(dd.Rooms.IndexOf(r)) && run.Cleared.Contains(MainIndex(dd, r.From)));
                if (vault >= 0) { ticks += RoomWalkTicks * 2; EnterRoom(s, a, run, vault, out _); continue; }
                if (rd.Levers > 0 && !run.Solved.Contains(cur))
                {
                    ticks += 20 + (long)((1 - a.Knowledge) * 60);
                    var order = LeverOrder(dd, run, cur);
                    if (order.Count > 1 && s.Rng.Chance((1 - a.Knowledge) * 0.5f)) PullLever(s, a, run, cur, order[1], out _);   // the careless try their luck first
                    foreach (var k in order) PullLever(s, a, run, cur, k, out _);
                }
                int next = NextMain(dd, cur);
                if (next < 0) break;
                ticks += RoomWalkTicks;
                if (!EnterRoom(s, a, run, next, out _)) break;
            }
            run.RoomStartTick = s.Tick + ticks;
            return ticks;
        }
    }
}
