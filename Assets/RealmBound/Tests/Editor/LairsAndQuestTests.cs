using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Diagnostics;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Something to fight at every level, giants kept behind a locked gate, and quest steps that tell you what to do.</summary>
    public class LairsAndQuestTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // 1-2, 4-5, 7-10, 12-15, 17-20, then every ten levels: at least two places and a decent crowd of monsters in each,
        // so adventurers of one level spread out instead of queueing for the same spawn.
        [Test]
        public void EveryLevelBandHasPlacesToFight()
        {
            foreach (var b in FightBands.Of(Db()))
            {
                Assert.GreaterOrEqual(b.Places, 2, $"levels {b.Lo}-{b.Hi}: too few places to fight");
                Assert.GreaterOrEqual(b.Spawns, 8, $"levels {b.Lo}-{b.Hi}: too few monsters");
            }
        }

        // Giants live only in their holds under the cities, behind a gate whose key the warden at the stairs sells.
        [Test]
        public void GiantsLiveBehindALockedGate()
        {
            var db = Db();
            var giants = db.Monsters.Values.Where(m => m.Id.EndsWith("_giant")).ToList();
            Assert.GreaterOrEqual(giants.Count, 4);
            foreach (var g in giants)
                foreach (var l in db.MonsterLocations[g.Id])
                {
                    Assert.IsTrue(l.Underground, $"{g.Name} out in the open at {l.Name}");
                    Assert.IsNotNull(l.KeyItem, $"{l.Name} isn't locked");
                    Assert.IsTrue(db.Shops.Values.Any(s => s.Location == l.Id && s.Stock.Any(x => x.Item == l.KeyItem)), $"nobody sells the key at {l.Name}");
                }

            var sim = WorldFactory.Create(db, 5, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            foreach (var sk in new[] { "attack", "strength", "defense", "hitpoints" }) h.Skills.Xp[sk] = XpTable.XpForLevel(40);
            Assert.IsFalse(sim.Player.StartFight("giants_hold", "stonefist_giant", 0), "no key, no fight");
            StringAssert.Contains("locked", sim.Player.Message);
            sim.Give(h, "coins", 2000);
            Assert.AreEqual(1, sim.Player.Buy("giants_hold_gate", "hold_key", 1), sim.Player.Message);
            Assert.IsTrue(GameRules.HasKey(db, h, "giants_hold"));
            Assert.IsTrue(GameRules.HasKey(db, h, "rimeholm_vaults"), "one key opens both holds");
            h.Bank.Add(db, "hold_key", 1); h.Inv.Remove("hold_key", 1);
            Assert.IsTrue(GameRules.HasKey(db, h, "giants_hold"), "a banked key still counts: the warden keeps a ledger");
        }

        // An adventurer out to kill giants buys the Hold key from the warden first, then goes down and fights.
        [Test]
        public void AiBuyTheKeyThenFightTheGiants()
        {
            var sim = WorldFactory.Create(Db(), 61, 40, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            foreach (var s in sim.Db.Skills.Keys) if (a.Skills.Level(s) < 50) a.Skills.AddXp(s, XpTable.XpForLevel(50) - a.Skills.GetXp(s));
            a.Hitpoints = a.MaxHp;
            a.Bank.Add(sim.Db, "coins", 20000);
            a.Bank.Add(sim.Db, "cooked_lobster", 150);
            Assert.IsFalse(GameRules.HasKey(sim.Db, a, "giants_hold"));
            a.Online = true; a.World = 1;
            var g = new Goal { Kind = GoalKind.KillMonster, Monster = "stonefist_giant", Target = 3 };
            a.Goals.Add(g); a.Current = g;
            a.Action = new ActionState { Kind = ActionKind.None };
            sim.Schedule(a, sim.Tick + 1);
            bool Done() => a.KillCounts.TryGetValue("stonefist_giant", out var k) && k >= 3;
            for (int t = 0; t < 2 * Simulation.TicksPerDay && !Done(); t++)
            {
                if (a.Current != g) { if (!a.Goals.Contains(g)) a.Goals.Add(g); a.Current = g; }
                a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
                sim.StepTick();
            }
            Assert.IsTrue(GameRules.HasKey(sim.Db, a, "giants_hold"), "bought the key: " + string.Join(" | ", a.Failures.Select(f => f.Text).Reverse().Take(6)));
            Assert.IsTrue(Done(), "killed giants: " + string.Join(" | ", a.History.Select(h => h.Text).Reverse().Take(8)) + " || " + string.Join(" | ", a.Failures.Select(f => f.Text).Reverse().Take(6)));
        }

        // "Go to X" steps finish when you walk in; the journal says which monster, how tough, how likely the drop and where.
        [Test]
        public void VisitStepsCompleteOnArrivalAndHintsSayWhatToDo()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 6, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Skills.Xp[SkillIds.Magic] = XpTable.XpForLevel(20);
            Assert.IsTrue(sim.Player.QuestInteract("runaway_familiar", "azure_spire"), sim.Player.Message);
            Assert.AreEqual(QuestStepKind.Visit, sim.Quests.CurrentStep(h, "runaway_familiar").Kind);
            StringAssert.Contains("Silverpine", sim.Quests.StepHint(h, "runaway_familiar"));
            h.Location = "silverpine";
            var said = sim.Player.ArriveForQuests();
            Assert.IsNotNull(said, "arriving finishes the step");
            var st = sim.Quests.CurrentStep(h, "runaway_familiar");
            Assert.AreEqual(QuestStepKind.Kill, st.Kind);
            var hint = sim.Quests.StepHint(h, "runaway_familiar");
            StringAssert.Contains("Dire boar", hint);
            StringAssert.Contains("combat level", hint);
            StringAssert.Contains("1 kill in", hint);
        }

        // Every monster drop is good for something besides the shop: a recipe, gear, food, runes, bait...
        // A quest hand-in doesn't count on its own, since the drop keeps falling after the quest is done.
        [Test]
        public void EveryMonsterDropHasAPurpose()
        {
            var db = Db();
            var none = DropUses.SellOnly(db);
            Assert.IsEmpty(none, "drops with no use: " + string.Join(", ", none));
            var unknown = DropUses.Drops(db).Keys.Where(i => !db.Items.ContainsKey(i)).ToList();
            Assert.IsEmpty(unknown, "monsters drop unknown items: " + string.Join(", ", unknown));
        }

        // A goblin war banner can be unpicked for thread, but not while Mudtooth Menace still wants it.
        [Test]
        public void QuestItemsCantBeCraftedAwayMidQuest()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 7, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Skills.Xp["crafting"] = XpTable.XpForLevel(10);
            sim.Give(h, "knife", 1);
            sim.Give(h, "goblin_banner", 1);
            h.Quests["mudtooth_menace"] = new QuestProgress { Step = 1 };
            Assert.IsFalse(sim.Player.StartCraft("unpick_goblin_banner", 1, null), "the quest still needs it");
            StringAssert.Contains("Mudtooth Menace", sim.Player.Message);
            sim.Give(h, "goblin_banner", 1);
            Assert.IsTrue(sim.Player.StartCraft("unpick_goblin_banner", 1, null), "a spare one is fine: " + sim.Player.Message);
            h.Quests["mudtooth_menace"].Completed = true;
            Assert.IsTrue(sim.Actions.CanCraft(h, db.Recipes["unpick_goblin_banner"], out var why), why);
        }
    }
}
