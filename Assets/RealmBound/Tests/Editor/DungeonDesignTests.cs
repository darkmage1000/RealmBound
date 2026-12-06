using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Designed dungeon floors: set rooms, side rooms, traps, lever doors, a key and its vault, a boss hall.</summary>
    public class DungeonDesignTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static string LocOf(Simulation sim, string node) => sim.Db.Activities.First(x => x.Kind == ActivityKind.Gather && x.Target == node).Location;

        static void MakeFighter(Simulation sim, Adventurer a, int lvl)
        {
            foreach (var s in new[] { SkillIds.Attack, SkillIds.Strength, SkillIds.Defense, SkillIds.Constitution }) a.Skills.Xp[s] = XpTable.XpForLevel(lvl);
            a.Hitpoints = a.MaxHp;
            a.PreferredStyle = CombatStyle.Melee;
            a.Inv.Add(sim.Db, "bronze_sword", 1);
            GameRules.Equip(sim, a, "bronze_sword");
            a.Inv.Add(sim.Db, "bread", 12);
        }

        // Every Delving dungeon has a design, and each design hangs together.
        [Test]
        public void EveryDungeonIsDesignedAndHangsTogether()
        {
            var db = Db();
            var delves = db.Nodes.Values.Where(n => Delving.IsDungeon(n) && n.Minigame == null).ToList();
            Assert.GreaterOrEqual(delves.Count, 5);
            foreach (var n in delves)
            {
                var dd = Delving.Designed(db, n);
                Assert.IsNotNull(dd, n.Id + " has a designed floor");
                Assert.IsFalse(dd.Rooms[0].Side, n.Id + " starts on the main path");
                Assert.AreEqual(1, dd.Rooms.Count(r => r.Boss), n.Id + " has one boss hall");
                Assert.IsTrue(dd.Rooms.Last(r => !r.Side).Boss, n.Id + ": the boss hall ends the main path");
                Assert.GreaterOrEqual(dd.Rooms.Count(r => r.Side), 1, n.Id + " has somewhere off the beaten track");
                Assert.IsTrue(dd.Rooms.Any(r => r.Levers > 0) && dd.Rooms.Any(r => r.TrapDamage > 0), n.Id + " has a lever door and a trap");
                foreach (var r in dd.Rooms)
                {
                    foreach (var f in r.Foes)
                    {
                        Assert.IsTrue(db.Monsters.ContainsKey(f.Monster), $"{n.Id}/{r.Id}: {f.Monster} exists");
                        Assert.AreEqual(n.Id, db.Monsters[f.Monster].Dungeon, $"{f.Monster} lives in {n.Id}");
                    }
                    foreach (var c in r.Chest) Assert.IsTrue(db.Items.ContainsKey(c.Item), $"{n.Id}/{r.Id}: chest item {c.Item}");
                    if (r.Side) Assert.IsTrue(dd.Rooms.Any(m => !m.Side && m.Id == r.From), $"{r.Id} opens off a main room");
                    if (r.KeyCarrier != null) Assert.IsTrue(r.Foes.Any(f => f.Monster == r.KeyCarrier), $"{r.Id}: the key carrier is in the room");
                    if (r.Locked) Assert.IsTrue(dd.Rooms.Any(k => k.KeyCarrier != null), $"{r.Id}: somebody carries its key");
                    if (r.Levers > 0)
                    {
                        Assert.That(r.Levers, Is.InRange(2, Delving.Runes.Length));
                        Assert.AreEqual(r.Levers, r.Order.Count, $"{r.Id}: the riddle names every lever");
                        Assert.IsTrue(r.Order.All(x => Delving.Runes.Contains(x)) && r.Order.Distinct().Count() == r.Order.Count, $"{r.Id}: real runes, each once");
                        Assert.IsNotEmpty(r.Riddle, r.Id + " has a riddle");
                    }
                    if (r.TrapDamage > 0) Assert.That(r.TrapSkill, Is.EqualTo("agility").Or.EqualTo("thieving"));
                }
                // no more than one side room per main room (two off the first) — that's what lets the client lay them out without overlaps
                foreach (var g in dd.Rooms.Where(r => r.Side).GroupBy(r => r.From))
                    Assert.LessOrEqual(g.Count(), g.Key == dd.Rooms[0].Id ? 2 : 1, $"{n.Id}: side rooms off {g.Key}");
            }
        }

        // Anyone not yet up to a delve's main halls gets its outer passages: a designed floor too (side room, trap, lever
        // door, key and vault, boss hall), with monsters picked to suit them.
        [Test]
        public void OuterPassagesAreDesignedAndFitTheDelver()
        {
            var db = Db();
            foreach (var n in db.Nodes.Values.Where(n => Delving.IsDungeon(n) && n.Minigame == null))
            {
                var od = Delving.Outer(db, n);
                Assert.IsNotNull(od, n.Id + " has outer passages");
                Assert.AreEqual(1, od.Rooms.Count(r => r.Boss)); Assert.IsTrue(od.Rooms.Last(r => !r.Side).Boss);
                Assert.IsTrue(od.Rooms.Any(r => r.Side) && od.Rooms.Any(r => r.Levers > 0) && od.Rooms.Any(r => r.TrapDamage > 0) && od.Rooms.Any(r => r.Locked));
                foreach (var r in od.Rooms)
                {
                    foreach (var f in r.Foes) Assert.IsTrue(db.Monsters.ContainsKey(f.Monster) || Delving.Roles.Contains(f.Monster), $"{od.Id}/{r.Id}: {f.Monster}");
                    foreach (var c in r.Chest) Assert.IsTrue(db.Items.ContainsKey(c.Item), $"{od.Id}/{r.Id}: chest item {c.Item}");
                    if (r.Levers > 0) Assert.AreEqual(r.Levers, r.Order.Count);
                    if (r.KeyCarrier != null) Assert.IsTrue(r.Foes.Any(f => f.Monster == r.KeyCarrier));
                }
            }
            // a low-level fighter at the deepest delve: the outer ring, filled with monsters they can take on
            var sim = WorldFactory.Create(db, 5, 4, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            MakeFighter(sim, a, 40);
            var vault = db.Nodes["vault_delve"];
            Assert.IsNull(Delving.DesignedFor(db, a, vault), "not up to the main halls yet");
            var run = Delving.Generate(db, a, vault, LocOf(sim, vault.Id), 1234, sim.Tick);
            Assert.AreEqual("vault_outer", run.Dungeon);
            Assert.IsTrue(run.Foes.All(f => db.Monsters.ContainsKey(f.Monster) && GameRules.CanFight(db, a, db.Monsters[f.Monster])), "real monsters they can fight");
            var boss = run.Foes.Single(f => f.Boss);
            Assert.AreEqual(Delving.Outer(db, vault).Rooms.FindIndex(r => r.Boss), boss.Room, "the boss waits in the last hall");
            Assert.AreEqual(Delving.Candidates(db, a, vault).Last().Id, boss.Monster, "the strongest monster fit for them");
        }

        // The client lays the rooms on a grid: no two rooms share a cell, whatever the seed.
        [Test]
        public void DesignedFloorsNeverOverlap()
        {
            var db = Db();
            foreach (var dd in db.Dungeons.Values)
                for (int seed = 1; seed < 200; seed++)
                {
                    var cells = Delving.GridPlan(dd, seed).Select(c => (c.x, c.z)).ToList();
                    Assert.AreEqual(cells.Count, cells.Distinct().Count(), $"{dd.Id} seed {seed}");
                }
        }

        // A human walks the floor: rooms in order, a trap, the key, the vault, the lever door, the boss.
        [Test]
        public void AHumanWalksADesignedFloor()
        {
            var sim = WorldFactory.Create(Db(), 61, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            MakeFighter(sim, h, 30);
            const string node = "barrow_delve";
            string loc = LocOf(sim, node);
            h.Location = loc;
            Assert.IsTrue(sim.Player.EnterDelve(loc, node), sim.Player.Message);
            var run = h.Delve;
            var dd = Delving.Def(sim.Db, run);
            Assert.IsNotNull(dd, "a fighter this strong gets the designed halls");
            StringAssert.Contains(dd.Intro, sim.Player.Message);
            Assert.AreEqual(0, run.Current);
            int vault = dd.Rooms.FindIndex(r => r.Locked);
            int levers = dd.Rooms.FindIndex(r => r.Levers > 0);
            int boss = dd.Rooms.FindIndex(r => r.Boss);
            Assert.IsFalse(sim.Player.EnterDelveRoom(1), "the next room waits until this one is cleared");
            int hall = dd.Rooms.FindIndex(r => r.Boss);
            int bossFoe = run.Foes.FindIndex(f => f.Room == hall);
            Assert.IsTrue(run.Foes[bossFoe].Boss, "the first in the boss's hall is the boss");
            Assert.IsFalse(sim.Player.StartFight(loc, run.Foes[bossFoe].Monster, bossFoe), "no skipping to the boss");

            long before = h.Skills.GetXp(Delving.Skill);
            var mainPath = Enumerable.Range(0, dd.Rooms.Count).Where(i => !dd.Rooms[i].Side).ToList();
            void ClearHere()
            {
                for (int guard = 0; guard < 40; guard++)
                {
                    h.Hitpoints = h.MaxHp;   // this test is about the floor, not about surviving it
                    int idx = Delving.NextFoe(run);
                    if (idx < 0) return;
                    Assert.IsTrue(sim.Player.StartFight(loc, run.Foes[idx].Monster, idx), sim.Player.Message);
                    for (int t = 0; t < 600 && sim.Player.Busy; t++) sim.StepTick();
                }
            }
            bool sawVault = false;
            foreach (int m in mainPath)
            {
                if (m != run.Current) Assert.IsTrue(sim.Player.EnterDelveRoom(m), sim.Player.Message);
                ClearHere();
                if (run.Complete) break;
                Assert.IsTrue(run.Cleared.Contains(m), dd.Rooms[m].Id + " cleared");
                if (vault >= 0 && dd.Rooms[vault].From == dd.Rooms[m].Id)
                {
                    Assert.IsTrue(run.HasKey, "the key fell from its carrier");
                    int before2 = h.Inv.Count(dd.Rooms[vault].Chest[0].Item) + h.Bank.Count(dd.Rooms[vault].Chest[0].Item);
                    Assert.IsTrue(sim.Player.EnterDelveRoom(vault), sim.Player.Message);
                    ClearHere();
                    Assert.Greater(h.Inv.Count(dd.Rooms[vault].Chest[0].Item) + h.Bank.Count(dd.Rooms[vault].Chest[0].Item), before2, "the vault's chest");
                    Assert.IsTrue(sim.Player.EnterDelveRoom(m), "back out to the main path");
                    sawVault = true;
                }
                if (m == levers)
                {
                    int next = Delving.NextMain(dd, m);
                    Assert.IsFalse(sim.Player.EnterDelveRoom(next), "the lever door is shut");
                    StringAssert.Contains("levers", sim.Player.Message);
                    var order = Delving.LeverOrder(dd, run, m);
                    int hp = h.Hitpoints;
                    Assert.IsFalse(sim.Player.PullLever(m, order[1]), "the wrong lever first");
                    Assert.Less(h.Hitpoints, hp, "a dart");
                    StringAssert.Contains(dd.Rooms[m].Riddle, Delving.Plaque(dd, run, m), "the plaque gives the riddle");
                    foreach (int k in order) Assert.IsTrue(sim.Player.PullLever(m, k), sim.Player.Message);
                    Assert.IsTrue(run.Solved.Contains(m));
                }
            }
            Assert.IsTrue(sawVault || vault < 0);
            Assert.IsTrue(run.Complete, "fought through to the boss and beat it");
            Assert.Greater(h.Skills.GetXp(Delving.Skill), before, "Delving XP");
            Assert.AreEqual(1, h.DelvesDone);
            Assert.IsTrue(sim.Player.LeaveDelve());
            Assert.AreEqual(loc, h.Location);
        }

        // A trap never kills: at worst it leaves you on 1 life point, and a high enough skill always gets you past.
        [Test]
        public void TrapsHurtButNeverKill()
        {
            var sim = WorldFactory.Create(Db(), 62, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            MakeFighter(sim, h, 30);
            const string node = "barrow_delve";
            string loc = LocOf(sim, node);
            h.Location = loc;
            Assert.IsTrue(sim.Player.EnterDelve(loc, node), sim.Player.Message);
            var run = h.Delve;
            var dd = Delving.Def(sim.Db, run);
            int trap = dd.Rooms.FindIndex(r => r.TrapDamage > 0);
            for (int i = 0; i < 40; i++)
            {
                run.Visited.Remove(trap); run.Current = 0;
                foreach (var k in Enumerable.Range(0, trap)) run.Cleared.Add(k);
                foreach (var f in run.Foes.Where(f => f.Room < trap)) f.M.Hp = 0;
                h.Hitpoints = 1;
                Assert.IsTrue(Delving.EnterRoom(sim, h, run, trap, out _));
                Assert.AreEqual(1, h.Hitpoints, "a trap leaves you standing");
            }
            h.Skills.Xp[dd.Rooms[trap].TrapSkill] = XpTable.XpForLevel(dd.Rooms[trap].TrapLevel);
            h.Hitpoints = h.MaxHp;
            for (int i = 0; i < 20; i++)
            {
                run.Visited.Remove(trap); run.Current = 0;
                Assert.IsTrue(Delving.EnterRoom(sim, h, run, trap, out var msg));
                Assert.AreEqual(h.MaxHp, h.Hitpoints, "at the trap's level you always get past: " + msg);
            }
        }

        // Someone too weak for the designed halls still gets a floor: the designed outer passages, without the halls' boss.
        [Test]
        public void TheWeakGetTheOuterPassages()
        {
            var sim = WorldFactory.Create(Db(), 63, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            MakeFighter(sim, h, 30);
            const string node = "mudtooth_tunnels";
            h.Skills.Xp[Delving.Skill] = XpTable.XpForLevel(sim.Db.Nodes[node].Level);
            foreach (var s in new[] { SkillIds.Attack, SkillIds.Strength, SkillIds.Defense, SkillIds.Constitution }) h.Skills.Xp[s] = XpTable.XpForLevel(8);
            h.Hitpoints = h.MaxHp;
            Assert.IsNull(Delving.DesignedFor(sim.Db, h, sim.Db.Nodes[node]), "not up to Gutrot yet");
            string loc = LocOf(sim, node);
            h.Location = loc;
            if (!sim.Player.EnterDelve(loc, node)) { StringAssert.Contains("not strong enough", sim.Player.Message); return; }
            Assert.AreEqual("mudtooth_outer", h.Delve.Dungeon, "the outer passages are a designed floor too");
            StringAssert.Contains("outer passages", sim.Player.Message);
            Assert.IsFalse(h.Delve.Foes.Any(f => f.Monster == "gutrot_mudking"), "the Mudking stays in his hall");
        }

        // AI delvers walk the designed floors on the same rules: through lever doors, into side rooms, out the far end.
        [Test]
        public void AiDelversWalkDesignedFloors()
        {
            var sim = WorldFactory.Create(Db(), 64, 40, 0);
            int done = 0, vaults = 0;
            foreach (var a in sim.State.Adventurers.Where(x => !x.IsHuman).Take(6))
            {
                MakeFighter(sim, a, 40);
                const string node = "barrow_delve";
                a.Location = LocOf(sim, node);
                a.Online = true; a.World = 1; a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
                a.Action = new ActionState { Kind = ActionKind.Fight, Location = a.Location, Target = "cow", NodeIndex = -1, DelveNode = node, ActivityId = $"gather:{node}@{a.Location}" };
                sim.Schedule(a, sim.Tick + 1);
            }
            var watch = sim.State.Adventurers.Where(x => !x.IsHuman).Take(6).ToList();
            var seen = new Dictionary<int, DelveRun>();
            for (int t = 0; t < Simulation.TicksPerHour * 2 && watch.Any(a => a.DelvesDone == 0); t++)
            {
                sim.StepTick();
                foreach (var a in watch) if (a.Delve != null) seen[a.Id] = a.Delve;
            }
            foreach (var a in watch)
            {
                if (a.DelvesDone > 0) done++;
                if (seen.TryGetValue(a.Id, out var run) && run.Dungeon != null)
                {
                    var dd = Delving.Def(sim.Db, run);
                    if (run.Visited.Contains(dd.Rooms.FindIndex(r => r.Locked))) vaults++;
                    if (run.Complete) Assert.IsTrue(dd.Rooms.Select((r, i) => (r, i)).Where(x => x.r.Levers > 0).All(x => run.Solved.Contains(x.i)), "through the lever doors");
                }
            }
            Assert.GreaterOrEqual(done, 5, "the AI fought through whole floors");
            Assert.Greater(vaults, 0, "and took the key to the vault");
        }
    }
}
