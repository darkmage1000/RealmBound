using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Social;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    public class ChatHelpTests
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
        }

        ChatMessage Ask(string question, ChatChannel ch = ChatChannel.Help, int to = -1)
        {
            sim.Player.Say(ch, question, to);
            sim.State.Tick += 10;
            sim.Chat.Process();
            return sim.State.Chat.Last();
        }

        [Test]
        public void EmptyWorldGuideLinksRealRecipesAndRemembersThePlace()
        {
            var answer = Ask("What do I use my rune essense for?");
            Assert.AreEqual("Field guide", answer.FromName);
            Assert.AreEqual(human.World, answer.World);
            Assert.AreEqual("whispering_stones", answer.MapLocation);
            StringAssert.Contains("air rune", answer.Text);
            StringAssert.Contains("Runebinding 1", answer.Text);
            var follow = Ask("Where's that alter?");
            Assert.AreEqual(answer.MapLocation, follow.MapLocation);
            StringAssert.Contains("already at", follow.Text);
            var specific = Ask("Where do I turn rune essence into fire runes?");
            CollectionAssert.Contains(db.Locations[specific.MapLocation].Stations, "fire_altar");
            StringAssert.Contains("Runebinding 14", specific.Text);
            human.Location = "dawnmere_quarry";
            Assert.AreEqual(human.Location, Ask("Where can I mine rune essence?").MapLocation);
        }

        [Test]
        public void HelpAnswersHowToTrainASkillHoweverItIsAsked()
        {
            foreach (var q in new[] { "how to lvl thieving", "how do i lvl thieving?", "whats the best way to level thieving", "how do you level thieving?",
                                      "any tips for thieving?", "where do i get thieving xp", "how do i start thieving", "thieving training?" })
            {
                Assert.AreEqual(IntentKind.Advice, sim.Chat.Parse(q).Kind, q);
                var answer = Ask(q);
                StringAssert.Contains("Thieving", answer.Text, q);
                Assert.IsNotNull(answer.MapLocation, q + " -> " + answer.Text);
            }
            // asking someone their level is still that
            Assert.AreEqual(IntentKind.Level, sim.Chat.Parse("what's your thieving level?").Kind);
        }

        [Test]
        public void PrivateStoriesAndHuntFollowupsComeFromTheSpeaker()
        {
            friend.Online = true;
            friend.World = human.World;
            friend.Location = human.Location;
            friend.KnownLocations.Add(human.Location);
            friend.Chat.ShortMessages = true;
            friend.Chat.TypoRate = 1;
            var mob = db.Monsters.Values.First();
            friend.KillCounts[mob.Id] = 37;
            friend.History.Clear();
            friend.Milestone(sim.Tick, "Died to " + mob.Name);
            var story = Ask("Got any stories?", ChatChannel.Private, friend.Id);
            Assert.AreEqual(mob.Id, story.SubjectMonster);
            Assert.AreEqual(friend.Id, story.From);
            var reply = Ask("How many kills?", ChatChannel.Private, friend.Id);
            StringAssert.Contains("37", reply.Text);
            Assert.AreEqual(human.Id, reply.To);
            var directions = Ask("What can I make with rune essence?", ChatChannel.Private, friend.Id);
            StringAssert.Contains("runebinding", directions.Text.ToLowerInvariant());
            Assert.AreEqual(human.Location, directions.MapLocation);
            Assert.IsNull(Ask("Where is that?", ChatChannel.Help).MapLocation);
        }

        [Test]
        public void SmallTalkMovesOnInsteadOfLooping()
        {
            friend.Online = true; friend.World = human.World; friend.Location = human.Location;
            friend.P.Ambition = 1; friend.Chat.Talkativeness = 1;
            friend.Current = new Goal { Kind = GoalKind.ReachLevel, Skill = SkillIds.Fishing, Target = 20 };
            string Reply(string said)
            {
                int before = sim.State.Chat.Count;
                sim.Player.Say(ChatChannel.Private, said, friend.Id);
                for (int i = 0; i < 12; i++) { sim.State.Tick += 10; sim.Chat.Process(); }
                var m = sim.State.Chat.Skip(before).LastOrDefault(x => x.From == friend.Id);
                return m?.Text;
            }
            var lines = new[] { "so this game is pretty fun", "i like the music", "the weather is nice in here", "what a day" }.Select(Reply).ToList();
            for (int i = 1; i < lines.Count; i++) Assert.AreNotEqual(lines[i - 1], lines[i], string.Join(" | ", lines));
            bool Asked(string l) => l != null && (l.Contains("working on?") || l.Contains("these days?") || l.Contains("lately?"));
            Assert.LessOrEqual(lines.Count(Asked), 1, string.Join(" | ", lines));

            // once they've asked, your next line is the answer
            Reply("random chatter here");
            sim.State.Tick += 31 * Simulation.TicksPerMinute;
            string ask = null;
            for (int i = 0; i < 8 && !Asked(ask); i++) ask = Reply("blah blah " + i);
            Assert.IsTrue(Asked(ask), ask);
            var answer = Reply("mining mostly");
            StringAssert.Contains("mining", answer.ToLowerInvariant());
        }
    }
}
