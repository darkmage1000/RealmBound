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
    }
}
