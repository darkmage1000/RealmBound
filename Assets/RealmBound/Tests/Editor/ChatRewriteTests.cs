using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Social;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>
    /// The optional chat model only rewords lines; the check keeps it from inventing anything.
    /// These run without the model: they test the guard itself.
    /// </summary>
    public class ChatRewriteTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        [Test]
        public void RewordingThatKeepsTheFactsIsShown()
        {
            var c = new ChatRewriteCheck(Db(), new[] { "Bramble" });
            Assert.IsTrue(c.Accept("selling Iron ore 40 each at the Highcrown Tradehall", "selling Iron ore for 40 apiece, come find me at the Highcrown Tradehall!", out var why), why);
            Assert.IsTrue(c.Accept("gz on 50 Mining!", "nice one, 50 Mining already, gz!", out why), why);
            Assert.IsTrue(c.Accept("hey Bramble, how's it going", "oi Bramble! how u doing", out why), why);
        }

        [Test]
        public void InventedFactsAreRejected()
        {
            var c = new ChatRewriteCheck(Db(), new[] { "Bramble", "Wren" });
            Assert.IsFalse(c.Accept("selling Iron ore 40 each", "selling Iron ore 35 each", out var why), "a changed price");
            StringAssert.Contains("numbers", why);
            Assert.IsFalse(c.Accept("just got 50 Mining", "just got 50 Mining and a Dragon bones drop", out why), "an extra item");
            Assert.IsFalse(c.Accept("heading to Silverpine Wood", "heading to the Rimehold Ironpits", out why), "a different place");
            Assert.IsFalse(c.Accept("hey Bramble", "hey Wren", out why), "somebody else");
            Assert.IsFalse(c.Accept("hi", "As an AI language model I can't chat", out why), "breaking character");
            Assert.IsFalse(c.Accept("hi", "", out why), "nothing");
        }

        [Test]
        public void ChangedMeaningIsRejected()
        {
            var c = new ChatRewriteCheck(Db());
            Assert.IsFalse(c.Accept("I'm heading to the bank now.", "I am coming home to my house.", out var why), "a different errand");
            Assert.IsFalse(c.Accept("anyone know where to get Coal?", "Anyone can get Coal in the mine.", out why), "a question turned into a claim");
            Assert.IsFalse(c.Accept("selling Iron ore 400 each", "I am holding Iron ore at 400 each.", out why), "selling became holding");
            Assert.IsFalse(c.Accept("Silverpine Wood has good willow trees.", "Silverpine Wood is cold and dark at night.", out why), "a different claim");
            Assert.IsTrue(c.Accept("anyone know where to get Coal?", "where do u get Coal?", out why), why);
            Assert.IsFalse(c.Accept("sure, omw", "i wanna cook at the level and then we go, you'll get food.", out why), "a short yes grown into a promise");
            Assert.IsTrue(c.Accept("sure, omw", "sure thing, omw", out why), why);
        }

        [Test]
        public void RepliesAreTrimmedToOneLine()
        {
            Assert.AreEqual("sure thing", ChatRewriteCheck.Clean("<think>they want a reply</think>\n\"sure thing\"\nanother line", "Bramble"));
            Assert.AreEqual("on my way", ChatRewriteCheck.Clean("Bramble: on my way", "Bramble"));
            Assert.AreEqual("omw rn", ChatRewriteCheck.Clean("New: omw rn | Style: terse"));
        }

        [Test]
        public void VoicedLinesMayUseTheFactsButInventNothing()
        {
            var c = new ChatRewriteCheck(Db(), new[] { "Bramble", "Kira" });
            var brief = new VoiceBrief { Name = "Bramble", Persona = "jokes a lot" };
            brief.Facts.Add("Bramble is combat level 31, at Silverpine Wood.");
            brief.Facts.Add("Best skills: Mining 47, Smithing 30.");
            brief.Chat.Add("Kira: whats your mining level");
            Assert.IsTrue(c.AcceptVoiced("47 mining", "47 mining rn, smithing's only 30 lol", brief, out var why), why);
            Assert.IsFalse(c.AcceptVoiced("47 mining", "47 mining, and 60 fishing", brief, out why), "a level that isn't true");
            Assert.IsFalse(c.AcceptVoiced("47 mining", "47 mining, just got Dragon bones", brief, out why), "an item from nowhere");
            Assert.IsFalse(c.AcceptVoiced("ok, heading to Silverpine Wood", "ok, on my way", brief, out why), "dropped where they're going");
            Assert.IsFalse(c.AcceptVoiced("busy rn, maybe later", "sure, I'll come help you", brief, out why), "a promise the game didn't make");
            StringAssert.Contains("promised", why);
            brief.RecentOwn.Add("haha yeah");
            Assert.IsFalse(c.AcceptVoiced("lol", "haha yeah", brief, out why), "saying the same thing again");
        }

        [Test]
        public void EmojiAreStrippedFromModelLines()
        {
            Assert.AreEqual("nice one lol", ChatRewriteCheck.Clean("nice one 😂 lol ✨"));
        }

        [Test]
        public void TheModelsReadingOfChatMustPointAtWhatWasSaid()
        {
            var db = Db();
            var sim = RealmBound.Core.Sim.WorldFactory.Create(db, 3, 2, 0);
            var chat = sim.Chat;
            Assert.IsTrue(chat.NeedsReading(RealmBound.Core.Model.ChatChannel.Private, "could you whip up something tasty for me", 5));
            Assert.IsFalse(chat.NeedsReading(RealmBound.Core.Model.ChatChannel.Private, "whats your mining level", 5), "the game already understands that");
            Assert.IsFalse(chat.NeedsReading(RealmBound.Core.Model.ChatChannel.World, "could you whip up something tasty for me", -1), "only lines said to someone");
            Assert.AreEqual("can you cook me some food", chat.AcceptMeaning("could you whip up something tasty for me", "can you cook me some food"));
            Assert.AreEqual("can you level your fishing", chat.AcceptMeaning("i want you to get better at fishing", "Can you level your fishing."));
            Assert.IsNull(chat.AcceptMeaning("the weather is nice", "chat"));
            Assert.IsNull(chat.AcceptMeaning("the weather is nice", "can you level your fishing"), "fishing was never mentioned");
            Assert.IsNull(chat.AcceptMeaning("hows it going today", "where do i get iron ore"), "nor iron ore");
        }
    }
}
