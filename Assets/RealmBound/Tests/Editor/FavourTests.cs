using System.Linq;
using NUnit.Framework;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Asking an adventurer for something in chat, and goals that mean something when they talk about them.</summary>
    public class FavourTests
    {
        ContentDb db;
        Simulation sim;
        Adventurer human, friend;

        [SetUp]
        public void SetUp()
        {
            db = ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));
            sim = WorldFactory.Create(db, 42, 2, 0);
            human = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            human.Location = "whispering_stones";
            human.Online = true;
            foreach (var a in sim.State.Adventurers.Where(a => !a.IsHuman)) a.Online = false;
            friend = sim.State.Adventurers.First(a => !a.IsHuman);
            friend.Online = true; friend.World = human.World; friend.Location = human.Location;
            friend.Rel(human.Id).Friend = true; friend.Rel(human.Id).Affinity = 0.6f;
        }

        string Reply(string said)
        {
            int before = sim.State.Chat.Count;
            sim.Player.Say(ChatChannel.Private, said, friend.Id);
            for (int i = 0; i < 12; i++) { sim.State.Tick += 10; sim.Chat.Process(); }
            return sim.State.Chat.Skip(before).LastOrDefault(x => x.From == friend.Id)?.Text;
        }

        void Level(Adventurer a, string skill, int lvl) => a.Skills.Xp[skill] = XpTable.XpForLevel(lvl);

        [Test]
        public void AskingTheirLevelGetsTheLevelEvenWithATypo()
        {
            Level(friend, SkillIds.Cooking, 23);
            var r = Reply("so whats your cokking lvl?");
            StringAssert.Contains("23", r);
            StringAssert.Contains("cooking", r.ToLowerInvariant());
        }

        [Test]
        public void GoalsAreSaidInPlainWords()
        {
            friend.Current = new Goal { Kind = GoalKind.ReachLevel, Skill = SkillIds.Fletching, Target = 10, For = "Oak shortbow" };
            var line = sim.Chat.GoalTalk(friend, human);
            StringAssert.DoesNotContain("Reach level", line);
            StringAssert.Contains("10", line);
            StringAssert.Contains("fletching", line);
            // in your party, they talk about being with you, not their own goal
            sim.Groups.Join(friend, sim.Groups.CreateParty(human));
            StringAssert.DoesNotContain("fletching", sim.Chat.GoalTalk(friend, human));
        }

        [Test]
        public void SkillGoalsAimForWhatTheSkillOpensUp()
        {
            var (target, what) = Milestones.Next(db, SkillIds.Fletching, 1, 2, 10);
            Assert.IsNotNull(what, "fletching should open something up in its first levels");
            Assert.Greater(target, 2);
            int named = 0, skillGoals = 0;
            var many = WorldFactory.Create(db, 7, 120, 0);
            sim = many;
            foreach (var a in sim.State.Adventurers.Where(x => !x.IsHuman))
                for (int i = 0; i < 6; i++)
                {
                    a.Goals.Clear(); a.Current = null;
                    sim.Brain.ChooseGoal(a);
                    if (a.Current?.Kind == GoalKind.ReachLevel) { skillGoals++; if (a.Current.For != null) named++; }
                }
            Assert.Greater(skillGoals, 10);
            Assert.Greater(named, skillGoals * 6 / 10, $"{named} of {skillGoals} skill goals say what they're for");
        }

        [Test]
        public void APartyMemberAskedToTrainCookingThenSupplyFoodDoesBoth()
        {
            sim.Groups.Join(friend, sim.Groups.CreateParty(human));
            Level(friend, SkillIds.Cooking, 3); Level(friend, SkillIds.Fishing, 30);
            var r = Reply("i want you to lvl cooking and then we can travel together and you supply food ill supply monster drops");
            Assert.IsNotNull(friend.Current, r);
            Assert.AreEqual(GoalKind.ReachLevel, friend.Current.Kind, r);
            Assert.AreEqual(SkillIds.Cooking, friend.Current.Skill);
            Assert.AreEqual(human.Id, friend.Current.ForWhom);
            Assert.AreEqual("food", friend.Current.Then);
            StringAssert.Contains(friend.Current.Target.ToString(), r);
            StringAssert.Contains("cook", r);

            // they go and do it instead of following you around
            human.Location = db.LocationList.First(l => l.Id != friend.Location && l.Social && GameRules.LocationAccessible(db, friend, l.Id)).Id;
            sim.Brain.Decide(friend);
            Assert.AreNotEqual("following " + human.Name, friend.Action.Reason);

            // done: they say so and start cooking for you
            Level(friend, SkillIds.Cooking, (int)friend.Current.Target);
            sim.Brain.Decide(friend);
            var food = friend.Current?.Item;
            Assert.AreEqual(GoalKind.AcquireItem, friend.Current?.Kind);
            Assert.Greater(db.Item(food).Heal, 0);
            Assert.AreEqual(Brain.FoodFavourQty, friend.Current.Gift);

            // cooked: they bring them over and hand them to you
            friend.Inv.Add(db, food, (int)friend.Current.Target);
            sim.Brain.Decide(friend);
            Assert.AreEqual(ActionKind.Travel, friend.Action.Kind);
            Assert.AreEqual(human.Location, friend.Action.Location);
            friend.Location = human.Location;
            sim.Brain.Decide(friend);
            Assert.AreEqual(Brain.FoodFavourQty, human.Inv.Count(food) + human.Bank.Count(food));
            Assert.IsFalse(friend.Goals.Any(g => g.ForWhom == human.Id), "the favour is done");
        }

        [Test]
        public void SomeoneWhoCantCookYetOffersToTrainFirst()
        {
            Level(friend, SkillIds.Cooking, 1); Level(friend, SkillIds.Fishing, 1);
            friend.Inv.Slots.Clear(); friend.Bank.Slots.Clear();
            var r = Reply("can you make me some good food");
            StringAssert.Contains("train", r);
            var yes = Reply("yes");
            Assert.AreEqual(GoalKind.ReachLevel, friend.Current?.Kind, yes);
            Assert.AreEqual(SkillIds.Cooking, friend.Current.Skill);
            Assert.AreEqual("food", friend.Current.Then);
        }
    }
}
