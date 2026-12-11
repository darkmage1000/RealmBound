using System.Linq;
using NUnit.Framework;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Diagnostics;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>AI spend their time doing things, not walking: quests don't win by sheer numbers, and selling is an errand now and then.</summary>
    public class TimeUseTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // Every unfinished quest used to be its own option (57 on average against one per skill), so quests took a third of all
        // goals. Now an adventurer weighs the quests they've started plus a few that appeal most.
        [Test]
        public void QuestsAreAFewIdeasNotTheWholeList()
        {
            var sim = WorldFactory.Create(Db(), 31, 120, 0);
            GoalChoice.Reset(); GoalChoice.Enabled = true;
            try
            {
                foreach (var a in sim.State.Adventurers.Where(a => !a.IsHuman).Take(80)) sim.Brain.ChooseGoal(a);
                Assert.AreEqual(80, GoalChoice.Choices);
                double perChoice = GoalChoice.Offered("CompleteQuest") / (double)GoalChoice.Choices;
                Assert.LessOrEqual(perChoice, Brain.QuestsInMind + 3, "quest options per goal choice");
                Assert.Greater(perChoice, 1, "quests are still on their minds");
            }
            finally { GoalChoice.Enabled = false; GoalChoice.Reset(); }
        }

        // Selling used to be a fresh dice roll at every step: AI set off to sell every few minutes, and most arrived and walked
        // off without selling. Now a trip is an errand they finish, half an hour or more after the last one.
        [Test]
        public void SellingTripsAreErrandsNotAHabit()
        {
            var sim = WorldFactory.Create(Db(), 32, 200, 0);
            sim.AdvanceTicks(Simulation.TicksPerHour);
            GoalChoice.Reset(); GoalChoice.Enabled = true;
            try
            {
                double aiHours = 0;
                for (int m = 0; m < 12; m++)
                {
                    sim.AdvanceTicks(Simulation.TicksPerHour / 6);
                    aiHours += sim.State.Adventurers.Count(a => !a.IsHuman && a.Online) / 6.0;
                }
                // surplus selling only: raising coins for something needed now (a pack of ore sold to buy a pickaxe) is its own loop
                long trips = GoalChoice.TripsWhere(r => r == "selling loot" || r == "selling at the general store");
                Assert.Greater(aiHours, 50);
                Assert.Less(trips / aiHours, 1.5, $"{trips} selling trips in {aiHours:0} AI-hours");
            }
            finally { GoalChoice.Enabled = false; GoalChoice.Reset(); }
        }
    }
}
