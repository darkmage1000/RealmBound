using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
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
    }
}
