using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Diagnostics;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>RuneScape-like xp pacing: curve totals, per-skill rates, and old saves keeping their levels.</summary>
    public class PacingTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));
        static long Old(int l) => (long)Math.Round(75.0 * (Math.Pow(1.1, l - 1) - 1) / 0.1);

        [Test]
        public void CurveMatchesRuneScapeTotals()
        {
            Assert.AreEqual(13_034_431, XpTable.XpForLevel(99), 2);
            Assert.That(XpTable.XpForLevel(92), Is.InRange(6_400_000, 6_800_000), "92 is about half-way to 99");
            Assert.AreEqual(99, XpTable.LevelForXp(13_034_431));
        }

        [Test]
        public void EverySkillHasA99PathNearItsTarget()
        {
            var db = Db();
            foreach (var r in XpPacing.Compute(db))
            {
                Assert.False(double.IsInfinity(r.Hours99), $"{r.Skill}: {r.Method99}");
                Assert.That(r.Hours99, Is.InRange(r.Target * 0.8, r.Target * 1.2), $"{r.Skill} takes {r.Hours99:0}h to 99 (target {r.Target}h)");
                Assert.That(r.Hours50, Is.LessThan(r.Hours99 * 0.05), $"{r.Skill}: level 50 should be a small slice of the road to 99");
            }
        }

        [Test]
        public void LegacyXpKeepsLevelAndProgress()
        {
            for (int l = 1; l < 99; l++)
            {
                long mid = (Old(l) + Old(l + 1)) / 2;
                Assert.AreEqual(l, XpTable.LevelForXp(XpTable.FromLegacy(Old(l))), $"exact level {l}");
                Assert.AreEqual(l, XpTable.LevelForXp(XpTable.FromLegacy(Old(l + 1) - 1)), $"just under {l + 1}");
                Assert.AreEqual(l, XpTable.LevelForXp(XpTable.FromLegacy(mid)), $"mid {l}");
                Assert.AreEqual(0.5f, XpTable.ProgressToNext(XpTable.FromLegacy(mid)), 0.02f);
            }
            Assert.AreEqual(99, XpTable.LevelForXp(XpTable.FromLegacy(Old(99))));
        }

        [Test]
        public void Version1SaveIsMigratedWithLevelsIntact()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 5, 3, 0);
            var bytes = SaveSystem.Serialize(sim.State, "test", "Old");
            var env = SaveSystem.ReadEnvelope(bytes);
            var o = JObject.Parse(env.Json);
            var xp = (JObject)o["Adventurers"][0]["Skills"]["Xp"];
            xp["mining"] = Old(40) + 10;
            xp["attack"] = Old(99);
            xp["fishing"] = 0;
            env.Version = 1;
            env.Json = o.ToString(Formatting.None);
            env.Checksum = Sha(env.Json);

            var back = SaveSystem.Deserialize(Gzip(JsonConvert.SerializeObject(env)));
            var a = back.Adventurers[0];
            Assert.AreEqual(40, a.Skills.Level("mining"));
            Assert.AreEqual(99, a.Skills.Level("attack"));
            Assert.AreEqual(0, a.Skills.GetXp("fishing"));
            Assert.AreEqual(SaveFormat.CurrentVersion, back.Version);
        }

        static string Sha(string s)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "");
        }

        static byte[] Gzip(string s)
        {
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) { var b = Encoding.UTF8.GetBytes(s); gz.Write(b, 0, b.Length); }
                return ms.ToArray();
            }
        }
    }
}
