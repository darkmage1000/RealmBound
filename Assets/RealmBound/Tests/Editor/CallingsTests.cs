using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The nine skills that complete the 30-skill roster.</summary>
    public class CallingsTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer h) World()
        {
            var sim = WorldFactory.Create(Db(), 51, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Online = true;
            return (sim, h);
        }

        [Test]
        public void ThirtySkillsEachWithAWayToTrain()
        {
            var db = Db();
            Assert.AreEqual(30, db.SkillList.Count);
            foreach (var id in new[] { "slaying", "construction", "summoning", "divination", "invention", "archaeology", "necromancy", "delving", "sailing" })
                Assert.IsTrue(db.Skills.ContainsKey(id), id);
            foreach (var r in RealmBound.Core.Diagnostics.XpPacing.Compute(db))
                Assert.False(double.IsInfinity(r.Hours99), $"{r.Skill} has no way to reach 99");
        }

        [Test]
        public void TaskBoardsGiveSlayingTasksAndTaskKillsGiveXp()
        {
            var (sim, h) = World();
            h.Location = "tipsy_trout";
            Assert.IsTrue(sim.Player.TakeSlayingTask("tipsy_trout"), sim.Player.Message);
            Assert.IsNotNull(h.SlayTask);
            Assert.Greater(h.SlayLeft, 0);
            var md = sim.Db.Monsters[h.SlayTask];
            Assert.AreEqual(0, md.SlayLevel, "a level-1 slayer only gets monsters anyone can fight");

            // swapping an unfinished task costs coins, which leave the realm
            h.Inv.Add(sim.Db, "coins", GameRules.TaskSkipFee);
            long coins = h.Coins;
            Assert.IsTrue(sim.Player.TakeSlayingTask("tipsy_trout"), sim.Player.Message);
            Assert.AreEqual(coins - GameRules.TaskSkipFee, h.Coins);
        }

        [Test]
        public void SlayerMonstersNeedSlayingLevel()
        {
            var (sim, h) = World();
            var gloomwing = sim.Db.Monsters["gloomwing"];
            Assert.Greater(gloomwing.SlayLevel, 1);
            Assert.IsFalse(GameRules.CanFight(sim.Db, h, gloomwing));
            Assert.IsFalse(sim.Player.StartFight("gloomhollow_mine", "gloomwing", 0));
            StringAssert.Contains("Slaying", sim.Player.Message);
            h.Skills.Xp["slaying"] = XpTable.XpForLevel(gloomwing.SlayLevel);
            Assert.IsTrue(GameRules.CanFight(sim.Db, h, gloomwing));
        }

        [Test]
        public void HelpChatNamesARealPlaceForEverySkill()
        {
            var (sim, h) = World();
            foreach (var sk in sim.Db.SkillList)
            {
                var loc = sim.Chat.BestSpotFor(sk.Id, h, 0.9f, out var how);
                Assert.IsTrue(loc != null || how != null, $"no answer for {sk.Name}");
                if (loc == null) continue;
                bool trainsThere = sk.Id == GameRules.SlayingSkill ? sim.Db.Locations[loc].Stations.Contains(GameRules.TaskBoard)
                    : sim.Db.Skills[sk.Id].Category == SkillCategory.Combat ? sim.Db.Locations[loc].Monsters.Count > 0
                    : sim.Db.Activities.Any(a => a.Skill == sk.Id && (a.Location == loc || (a.Kind == ActivityKind.Craft && sim.Db.Recipes[a.Target].Station != "none"
                                                  && sim.Db.Locations[loc].Stations.Contains(sim.Db.Recipes[a.Target].Station))));
                Assert.IsTrue(trainsThere, $"{sk.Name}: {how} at {loc} doesn't train it");
            }
            Assert.AreEqual("builders_yard", sim.Chat.BestSpotFor("construction", h, 0.9f, out _));
        }

        [Test]
        public void PouchesAndThrallScrollsSummonCompanionsThatFight()
        {
            var (sim, h) = World();
            foreach (var d in sim.Db.Items.Values.Where(d => d.Category == "pouch" || d.Category == "scroll"))
            {
                Assert.IsTrue(GameRules.IsCompanion(d), $"{d.Name} should summon a companion");
                Assert.IsNotEmpty(d.EquipReqs, $"{d.Name} needs a Summoning/Necromancy level");
            }
            // too low to summon a wyrm
            h.Inv.Add(sim.Db, "wyrm_pouch", 1);
            Assert.IsFalse(sim.Player.Drink("wyrm_pouch"));
            // a wolf familiar and a skeleton thrall, both fighting the same cow
            h.Skills.Xp["necromancy"] = XpTable.XpForLevel(10);
            h.Inv.Add(sim.Db, "wolf_pouch", 1);
            h.Inv.Add(sim.Db, "skeleton_thrall_scroll", 1);
            Assert.IsTrue(sim.Player.Drink("wolf_pouch"), sim.Player.Message);
            Assert.IsTrue(sim.Player.Drink("skeleton_thrall_scroll"), sim.Player.Message);
            Assert.AreEqual(2, GameRules.Companions(h, sim.Tick).Count());
            var cow = sim.Db.Monsters["cow"];
            int dealt = 0;
            for (int i = 0; i < 200; i++) dealt += GameRules.CompanionHit(sim, sim.Db.Item("skeleton_thrall_scroll"), cow);
            Assert.Greater(dealt, 0, "thralls hit monsters");
            h.Location = sim.Db.Activities.First(a => a.Kind == ActivityKind.Combat && a.Target == "cow").Location;
            Assert.IsTrue(sim.Player.StartFight(h.Location, "cow", 0), sim.Player.Message);
            for (int i = 0; i < 300 && h.Familiar.LastHitTick == 0; i++) sim.StepTick();
            Assert.Greater(h.Familiar.LastHitTick, 0, "the familiar swings during the fight");
            // they fade
            sim.AdvanceTicks(16 * Simulation.TicksPerMinute);
            Assert.AreEqual(0, GameRules.Companions(h, sim.Tick).Count());
        }

        [Test]
        public void HousesKeepTheFurnitureYouBuildAndItsPerks()
        {
            var (sim, h) = World();
            Assert.IsFalse(sim.Player.BuyHouse(), "a deed costs coins");
            h.Inv.Add(sim.Db, "coins", GameRules.HouseCost);
            long destroyed = sim.State.EconomyToday.CoinsDestroyed;
            Assert.IsTrue(sim.Player.BuyHouse(), sim.Player.Message);
            Assert.AreEqual(destroyed + GameRules.HouseCost, sim.State.EconomyToday.CoinsDestroyed, "deed coins leave the realm");
            Assert.IsTrue(GameRules.HasStation(sim.Db, h, GameRules.HouseLocation, "build_site"), "owners can build at home");
            Assert.IsFalse(GameRules.HasStation(sim.Db, h, GameRules.HouseLocation, "range"));
            // build a fireplace at home: it stays and gives the house a range
            var rc = sim.Db.Recipes["build_stone_fireplace"];
            h.Skills.Xp["construction"] = XpTable.XpForLevel(rc.Level);
            h.Inv.Add(sim.Db, "hammer", 1);
            foreach (var i in rc.Inputs) h.Inv.Add(sim.Db, i.Item, i.Qty);
            Assert.IsTrue(sim.Player.StartCraft(rc.Id, 1, GameRules.HouseLocation), sim.Player.Message);
            for (int t = 0; t < 400 && sim.Player.Busy; t++) sim.StepTick();
            if (!h.House.Furniture.Contains(rc.Id))   // a failed build (bad luck) just costs materials; try once more
            {
                foreach (var i in rc.Inputs) h.Inv.Add(sim.Db, i.Item, i.Qty);
                sim.Player.StartCraft(rc.Id, 1, GameRules.HouseLocation);
                for (int t = 0; t < 400 && sim.Player.Busy; t++) sim.StepTick();
            }
            CollectionAssert.Contains(h.House.Furniture, rc.Id);
            Assert.IsTrue(GameRules.HasStation(sim.Db, h, GameRules.HouseLocation, "range"), "the fireplace cooks");
            // someone else's house gives them nothing
            var other = sim.State.Adventurers.First(a => !a.IsHuman);
            Assert.IsFalse(GameRules.HasStation(sim.Db, other, GameRules.HouseLocation, "range"));
        }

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

        [Test]
        public void DelvingDungeonsAreRoomsOfRealMonstersEndingInABoss()
        {
            var (sim, h) = World();
            MakeFighter(sim, h, 30);
            const string node = "barrow_delve";
            foreach (var id in sim.Db.Dungeons.Values.Where(d => d.Id == node || d.OuterOf == node).Select(d => d.Id).ToList())
                sim.Db.Dungeons.Remove(id);   // a floor laid out fresh from the seed (the designed halls and outer passages have tests of their own)
            string loc = LocOf(sim, node);
            h.Location = loc;
            Assert.IsTrue(sim.Player.EnterDelve(loc, node), sim.Player.Message);
            var run = h.Delve;
            Assert.IsNotNull(run);
            Assert.GreaterOrEqual(run.Rooms, 4);
            Assert.IsTrue(run.Foes.Last().Boss && run.Foes.Last().Room == run.Rooms - 1, "the last room holds the boss");
            var spawned = sim.Db.Activities.Where(x => x.Kind == ActivityKind.Combat).Select(x => x.Target).ToHashSet();
            foreach (var f in run.Foes)
            {
                var md = sim.Db.Monsters[f.Monster];
                Assert.IsTrue(spawned.Contains(f.Monster) || md.Dungeon == node, $"{f.Monster} is a real monster from the world or a resident of this dungeon");
                Assert.GreaterOrEqual(ContentDb.CombatLevelOf(md), Delving.CritterLevel, $"no {md.Name}s guarding a dungeon");
            }
            Assert.AreEqual("barrow_wight", run.Foes.Last().Monster, "the barrow's own boss");
            // rooms are cleared in order
            int later = run.Foes.FindIndex(f => f.Room == 1);
            Assert.IsFalse(sim.Player.StartFight(loc, run.Foes[later].Monster, later));
            StringAssert.Contains("Clear the room", sim.Player.Message);
            long before = h.Skills.GetXp(Delving.Skill);
            for (int guard = 0; guard < 60 && !run.Complete; guard++)
            {
                h.Hitpoints = h.MaxHp;   // this test is about the dungeon, not about surviving it
                int idx = Delving.NextFoe(run);
                Assert.IsTrue(sim.Player.StartFight(loc, run.Foes[idx].Monster, idx), sim.Player.Message);
                for (int t = 0; t < 600 && sim.Player.Busy; t++) sim.StepTick();
            }
            Assert.IsTrue(run.Complete, "fought through every room and the boss");
            Assert.Greater(h.Skills.GetXp(Delving.Skill), before, "cleared rooms pay Delving XP");
            Assert.Greater(h.Inv.Count(Delving.ChestItem) + h.Bank.Count(Delving.ChestItem), 0, "the boss's chest (banked if the pack is full)");
            Assert.AreEqual(1, h.DelvesDone);
            Assert.IsTrue(sim.Player.LeaveDelve());
            Assert.IsNull(h.Delve);
            Assert.AreEqual(loc, h.Location);
        }

        [Test]
        public void AiDelversClearDungeonsWithTheSameFightRules()
        {
            var sim = WorldFactory.Create(Db(), 52, 40, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            MakeFighter(sim, a, 35);
            const string node = "barrow_delve";
            a.Location = LocOf(sim, node);
            a.Online = true; a.World = 1; a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
            a.Action = new ActionState { Kind = ActionKind.Fight, Location = a.Location, Target = "cow", NodeIndex = -1, DelveNode = node, ActivityId = $"gather:{node}@{a.Location}" };
            sim.Schedule(a, sim.Tick + 1);
            for (int t = 0; t < Simulation.TicksPerHour && a.DelvesDone == 0; t++) sim.StepTick();
            Assert.AreEqual(1, a.DelvesDone, "the AI fought through a whole floor");
            Assert.Greater(a.Skills.Level(Delving.Skill), 1);
            Assert.IsNull(a.Delve, "and came back up");
        }

        [Test]
        public void SailingLapsPayTheLapCourseRateForTheTimeSpent()
        {
            var (sim, h) = World();
            const string node = "coastal_voyage";
            string loc = LocOf(sim, node);
            Assert.IsFalse(sim.Player.StartVoyage(loc, node), "no boat");
            h.Inv.Add(sim.Db, "rowboat", 1);
            Assert.IsTrue(sim.Player.StartVoyage(loc, node), sim.Player.Message);
            var v = h.Voyage;
            Assert.AreEqual(Sailing.BuoysFor(sim.Db, sim.Db.Nodes[node]), v.Buoys);
            Assert.IsFalse(sim.Player.PassBuoy(0), "no boat is that fast");
            sim.AdvanceTicks(10);
            Assert.IsFalse(sim.Player.PassBuoy(1), "buoys go in order");
            long before = h.Skills.GetXp(Sailing.Skill);
            double rate = Sailing.XpPerTick(sim.Db, h, sim.Db.Nodes[node]);
            for (int i = 0; i < v.Buoys; i++)
            {
                if (i > 0) sim.AdvanceTicks(10);
                Assert.IsTrue(sim.Player.PassBuoy(i), sim.Player.Message);
            }
            Assert.AreEqual(1, v.Laps);
            long spent = 10L * v.Buoys;
            double expected = rate * (spent + v.Buoys * Sailing.LapBonusBuoys);
            Assert.AreEqual(expected, h.Skills.GetXp(Sailing.Skill) - before, 1.0, "the lap course's XP per tick for the time sailed, plus a small lap bonus");
            Assert.IsTrue(sim.Player.Dock());
            Assert.IsNull(h.Voyage);
        }

        [Test]
        public void SailingHasAShiftingWindAndRocksThatSpoilACleanLap()
        {
            var (sim, h) = World();
            const string node = "coastal_voyage";
            string loc = LocOf(sim, node);
            h.Inv.Add(sim.Db, "rowboat", 1);
            Assert.IsTrue(sim.Player.StartVoyage(loc, node), sim.Player.Message);
            var v = h.Voyage;
            // the wind: deterministic for the voyage, veering over time, never dead calm
            Sailing.Wind(v, sim.Tick, out float to0, out float s0);
            Sailing.Wind(v, sim.Tick, out float to0b, out _);
            Assert.AreEqual(to0, to0b);
            Sailing.Wind(v, sim.Tick + 3 * Simulation.TicksPerMinute, out float to1, out float s1);
            Assert.AreNotEqual(to0, to1, "the wind shifts");
            Assert.That(s0, Is.InRange(0.35f, 1f)); Assert.That(s1, Is.InRange(0.35f, 1f));
            // sailing across the wind is fastest, running is good, pointing into it stalls
            float beam = Sailing.WindFactor(to0 + 90, to0, s0), run = Sailing.WindFactor(to0, to0, s0), upwind = Sailing.WindFactor(to0 + 180, to0, s0);
            Assert.Greater(beam, run);
            Assert.Greater(run, 0.8f);
            Assert.Less(upwind, 0.3f, "in irons");
            // rocks: splinters, never fatal, and no clean-lap bonus
            Assert.Greater(Sailing.RocksFor(sim.Db, sim.Db.Nodes["deep_sea_voyage"]), Sailing.RocksFor(sim.Db, sim.Db.Nodes[node]));
            h.Hitpoints = 2;
            Assert.IsTrue(sim.Player.HitRock(), sim.Player.Message);
            Assert.AreEqual(1, h.Hitpoints, "a rock never takes the last life point");
            Assert.IsFalse(sim.Player.HitRock(), "one scrape at a time");
            h.Hitpoints = h.MaxHp;
            long before = h.Skills.GetXp(Sailing.Skill);
            double rate = Sailing.XpPerTick(sim.Db, h, sim.Db.Nodes[node]);
            for (int i = 0; i < v.Buoys; i++) { sim.AdvanceTicks(10); Assert.IsTrue(sim.Player.PassBuoy(i), sim.Player.Message); }
            Assert.AreEqual(rate * 10L * v.Buoys, h.Skills.GetXp(Sailing.Skill) - before, 1.0, "a scraped lap pays the time, without the clean-lap bonus");
            Assert.AreEqual(0, v.CleanLaps);
            Assert.AreEqual(0, v.LapHits, "the next lap starts clean");
        }

        [Test]
        public void AiSaveForAndBuyHouses()
        {
            var sim = WorldFactory.Create(Db(), 53, 40, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman && x.House == null);
            a.Bank.Add(sim.Db, "coins", GameRules.HouseCost + 300);
            a.Online = true; a.World = 1; a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
            var g = new Goal { Kind = GoalKind.BuyHouse };
            a.Goals.Add(g); a.Current = g;
            a.Action = new ActionState { Kind = ActionKind.None };
            sim.Schedule(a, sim.Tick + 1);
            long destroyed = sim.State.EconomyToday.CoinsDestroyed;
            for (int t = 0; t < 2 * Simulation.TicksPerHour && a.House == null; t++) sim.StepTick();
            Assert.IsNotNull(a.House, "the AI fetched the deed money, walked to the Lots and bought a house: " + string.Join(" | ", a.History.Skip(System.Math.Max(0, a.History.Count - 8)).Select(e => e.Text)) + " || " + string.Join(" | ", a.Failures.Select(e => e.Text).Take(5)));
            Assert.GreaterOrEqual(sim.State.EconomyToday.CoinsDestroyed - destroyed, GameRules.HouseCost, "paid in full: the deed coins leave the realm");
        }

        [Test]
        public void BoatsAreBuiltWithConstructionAndUsedForSailing()
        {
            var db = Db();
            foreach (var boat in db.Items.Values.Where(d => d.ToolType == "boat"))
                Assert.IsTrue(db.RecipesProducing.ContainsKey(boat.Id) || db.ShopsSelling.ContainsKey(boat.Id), boat.Name);
            Assert.IsTrue(db.Nodes.Values.Any(n => n.Skill == "sailing" && n.ToolType == "boat"));
        }

        [Test]
        public void DivinersWeaveTheirMemoriesBetweenHarvests()
        {
            var sim = WorldFactory.Create(Db(), 61, 40, 0);
            var db = sim.Db;
            Assert.IsFalse(db.Item("pale_memory").Stackable, "memories fill the pack");
            Assert.AreEqual("weave_pale_memory", GameRules.SpotRecipe(db, db.Nodes["pale_wisp"])?.Id);
            Assert.IsTrue(GameRules.IsSpotRecipe(db, db.Recipes["weave_pale_memory"]));
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            a.Skills.Xp["divination"] = XpTable.XpForLevel(5);
            a.Inv.Slots.Clear();
            a.Location = LocOf(sim, "pale_wisp");
            a.Online = true; a.World = 1; a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
            a.Current = new Goal { Kind = GoalKind.ReachLevel, Skill = "divination", Target = 99 };
            a.Action = new ActionState();
            sim.Schedule(a, sim.Tick + 1);
            long xp0 = a.Skills.GetXp("divination");
            bool wove = false;
            for (int t = 0; t < 2 * Simulation.TicksPerHour; t++)
            {
                sim.StepTick();
                if (a.Action?.Kind == ActionKind.Craft && a.Action.Target.EndsWith("_memory")) wove = true;
            }
            Assert.Greater(a.Skills.GetXp("divination"), xp0 + 2000, "trained divination");
            Assert.IsTrue(wove, "wove a packful of memories into energy");
            Assert.Less(a.Bank.Count("pale_memory") + a.Bank.Count("flickering_memory"), 30, "rather than banking them");
        }
    }
}
