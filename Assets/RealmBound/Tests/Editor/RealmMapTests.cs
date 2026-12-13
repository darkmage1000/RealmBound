using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>The 0.6 realm: tutorial isle, new regions and their quests.</summary>
    public class RealmMapTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // Every quest in the game (story quests and contracts) is handed to a seasoned AI (level 60 everywhere, coins in
        // the bank), which must finish it using only the normal rules: gathering, buying, crafting, fighting and walking.
        // New quests are picked up automatically, so this keeps working at hundreds of quests.
        static System.Collections.Generic.IEnumerable<string> AllQuests() => Db().QuestList.Select(q => q.Id);

        [TestCaseSource(nameof(AllQuests))]
        public void SeasonedAiCanFinishTheRealmQuests(string quest) => Assert.IsTrue(RunSeasoned(quest, out var why), why);

        /// <summary>Level 60 everywhere, or well above the combat level the quest (or anything it requires) asks for.</summary>
        public static int SeasonedLevel(ContentDb db, string quest, int depth = 0)
        {
            var q = db.Quests[quest];
            int lvl = System.Math.Max(60, q.RequiredCombat + 25);
            if (depth < 10) foreach (var rq in q.RequiredQuests) lvl = System.Math.Max(lvl, SeasonedLevel(db, rq, depth + 1));
            return System.Math.Min(99, lvl);
        }

        static Simulation SeasonedWorld(out Adventurer a, string quest = null, int seed = 61)
        {
            var sim = WorldFactory.Create(Db(), seed, 40, 0);
            a = sim.State.Adventurers.First(x => !x.IsHuman);
            int lvl = quest == null ? 60 : SeasonedLevel(sim.Db, quest);
            foreach (var s in sim.Db.Skills.Keys) if (a.Skills.Level(s) < lvl) a.Skills.AddXp(s, XpTable.XpForLevel(lvl) - a.Skills.GetXp(s));
            if (quest != null) foreach (var r in sim.Db.Quests[quest].Requirements) if (a.Skills.Level(r.Skill) < r.Level) a.Skills.AddXp(r.Skill, XpTable.XpForLevel(r.Level) - a.Skills.GetXp(r.Skill));   // and the skills it asks for
            a.Hitpoints = a.MaxHp;
            a.Bank.Add(sim.Db, "coins", 50000);
            a.Bank.Add(sim.Db, "cooked_lobster", 150);   // a seasoned adventurer keeps food in the bank (tiny test worlds have no food sellers)
            return sim;
        }

        // Long gathering quests run out of time now and then (the Crown plate commission: 1 world in 50), so a miss gets one more world.
        static bool RunSeasoned(string quest, out string why)
        {
            var sim = SeasonedWorld(out var a, quest); if (RunQuest(sim, a, quest, out why)) return true;
            sim = SeasonedWorld(out a, quest, 62); if (RunQuest(sim, a, quest, out var again)) return true;
            why += " || and in a second world: " + again; return false;
        }

        static bool RunQuest(Simulation sim, Adventurer a, string quest, out string why)
        {
            a.Online = true; a.World = 1; a.SessionEndTick = sim.Tick + 10 * Simulation.TicksPerDay;
            var g = new Goal { Kind = GoalKind.CompleteQuest, Quest = quest };
            a.Goals.Add(g); a.Current = g;
            a.Action = new ActionState { Kind = ActionKind.None };
            sim.Schedule(a, sim.Tick + 1);
            bool Done() => sim.Quests.Status(a, quest) == QuestStatus.Completed;
            for (int t = 0; t < 3 * Simulation.TicksPerDay && !Done(); t++)
            {
                if (a.Current != g && !Done()) { if (!a.Goals.Contains(g)) a.Goals.Add(g); a.Current = g; }
                a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
                sim.StepTick();
            }
            why = $"{quest} unfinished at step {(a.Quests.TryGetValue(quest, out var st) ? st.Step : -1)}: "
                + string.Join(" | ", a.History.Skip(System.Math.Max(0, a.History.Count - 10)).Select(e => e.Text)) + " || " + string.Join(" | ", a.Failures.Skip(System.Math.Max(0, a.Failures.Count - 6)).Select(e => e.Text))
                + " || plan: " + a.PlanText + " || " + string.Join(" | ", a.Decisions.Skip(System.Math.Max(0, a.Decisions.Count - 8)).Select(d => d.Text));
            return Done();
        }

        // Contracts can be done again once their cooldown has passed; they count each time but give no quest point.
        [Test]
        public void ContractsComeBackAfterTheirCooldown()
        {
            var sim = SeasonedWorld(out var a);
            var q = sim.Db.Quests["contract_smugglers"];
            Assert.IsTrue(q.Repeatable);
            int points = sim.Quests.QuestPoints(a);
            Assert.IsTrue(RunQuest(sim, a, q.Id, out var why), why);
            Assert.AreEqual(points, sim.Quests.QuestPoints(a), "contracts give no quest point");
            Assert.Greater(sim.Quests.CooldownLeft(a, q.Id), 0);
            Assert.IsFalse(sim.Quests.Interact(a, q.Id, out _), "not offered again straight away");
            a.Quests[q.Id].CompletedTick -= q.CooldownHours * Simulation.TicksPerHour;   // the cooldown passes
            Assert.AreEqual(QuestStatus.NotStarted, sim.Quests.Status(a, q.Id));
            Assert.IsTrue(a.QuestDone(q.Id), "still counts as done once");
            Assert.IsTrue(RunQuest(sim, a, q.Id, out why), why);
            Assert.AreEqual(2, sim.Quests.TimesDone(a, q.Id));
        }

        // A kill counts for every quest that wants it, so a contract and a story quest at the same camp go together.
        [Test]
        public void OneKillCountsForEveryQuestThatWantsIt()
        {
            var sim = SeasonedWorld(out var a);
            a.Quests["contract_brigands"] = new QuestProgress { Step = 1 };
            a.Quests["storming_the_stockade"] = new QuestProgress { Step = 2 };
            sim.Quests.OnKill(a, "brigand", new System.Collections.Generic.List<ItemQty>());
            Assert.AreEqual(1, a.Quests["contract_brigands"].Count);
            Assert.AreEqual(1, a.Quests["storming_the_stockade"].Count);
        }

        // Brackenford is the starter town: gathering, cooking and smelting only. The Tradehall and the magic and
        // bow shops are in Highcrown, which has more than one bank.
        [Test]
        public void BrackenfordIsAStarterTownAndHighcrownIsTheCity()
        {
            var db = Db();
            var town = db.LocationList.Where(l => l.Town == "brackenford_square").ToList();
            Assert.IsFalse(town.Any(l => l.Exchange), "no Tradehall in Brackenford");
            Assert.IsFalse(town.Any(l => l.Shop != null && db.Shops[l.Shop].Stock.Any(s => s.Item.EndsWith("_rune") || s.Item.EndsWith("_arrows"))), "no rune or arrow shop in Brackenford");
            Assert.IsTrue(town.Any(l => l.Stations.Contains("furnace")) && town.Any(l => l.Stations.Contains("range")) && town.Any(l => l.Bank));
            Assert.AreEqual("highcrown_plaza", db.Locations[db.ExchangeLocation].Town);
            Assert.GreaterOrEqual(db.LocationList.Count(l => l.Town == "highcrown_plaza" && l.Bank), 2);
            Assert.IsTrue(db.Monsters.Values.Any(m => db.LocationList.First(l => l.Id == "azure_spire").Monsters.Any(s => s.Monster == m.Id) && m.Drops.Any(d => d.Item == "wizard_hat")),
                "the Azure Spire's wizards drop the outfit");
        }

        // Enemy camps for farming: each has residents and a danger level, and camps whose residents attack first
        // sit at the end of their own road, so nobody walks through one on the way somewhere else.
        [Test]
        public void EnemyCampsAreFarmableAndOffTheThroughRoads()
        {
            var db = Db();
            var camps = new[] { "poachers_camp", "smugglers_cove", "brigand_fort", "umbral_encampment", "raiders_hold", "marauder_camp" };
            int last = 0;
            foreach (var id in camps)
            {
                var l = db.Locations[id];
                Assert.Greater(l.Monsters.Sum(m => m.Count), 4, id + " has enough to fight");
                Assert.Greater(l.DangerLevel, last, id + " is harder than the camp before it");
                last = l.DangerLevel;
                if (l.Monsters.Any(m => db.Monsters[m.Monster].Hostile)) Assert.AreEqual(1, l.Links.Count, id + " is a dead end");
            }
        }

        [Test]
        public void GoblinsLeaveDisguisedAndStrongAdventurersAlone()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 62, 5, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            var warrior = db.Monsters["goblin_warrior"];
            Assert.IsTrue(GameRules.WillAggro(db, a, warrior), "a fresh adventurer is jumped in Gnarlwick");
            a.Gear.Worn[db.Items["goblin_guise"].Slot] = "goblin_guise";
            Assert.IsFalse(GameRules.WillAggro(db, a, warrior), "the guise fools them");
            a.Gear.Worn.Remove(db.Items["goblin_guise"].Slot);
            foreach (var s in SkillIds.Combat) a.Skills.AddXp(s, XpTable.XpForLevel(90));
            Assert.IsFalse(GameRules.WillAggro(db, a, warrior), "goblins don't pick fights they can't win");
        }

        [Test]
        public void NewCharactersStartOnTheTutorialIsleAndTutorsHelp()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 63, 5, 0);
            var h = WorldFactory.CreateHuman(sim, "Newcomer", new Appearance());
            h.Online = true;
            Assert.AreEqual("dawnmere_landing", h.Location);
            var tutor = db.LocationList.SelectMany(l => l.Npcs).First(n => n.Supplies.Count > 0);
            h.Location = db.LocationList.First(l => l.Npcs.Contains(tutor)).Id;
            foreach (var sp in tutor.Supplies) { h.Inv.Slots.RemoveAll(s => s.Id == sp.Item); h.Bank.Slots.RemoveAll(s => s.Id == sp.Item); }
            Assert.IsTrue(sim.Player.TakeSupplies(tutor.Id), sim.Player.Message);
            Assert.IsTrue(tutor.Supplies.All(sp => h.Inv.Has(sp.Item)), "supplies handed over");
            Assert.IsFalse(sim.Player.TakeSupplies(tutor.Id), "tutors have a cooldown");
        }
    }
}
