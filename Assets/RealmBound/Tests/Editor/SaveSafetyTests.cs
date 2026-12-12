using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Newtonsoft.Json;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>
    /// Players' realms must survive every update. "Shipped" holds, for each public release, a realm saved by that build and a list of
    /// everything a save from it may name (fields, choices, items, places, quests...). Both are checked for good: never edit or delete them.
    /// If one of these tests fails, the change would break someone's realm: keep the old id, or add a migration in SaveSystem (and list the
    /// old name in <see cref="Migrated"/>). Before each public release, call <see cref="Record"/> to add that build's pair.
    /// </summary>
    public class SaveSafetyTests
    {
        const string Dir = "Assets/RealmBound/Tests/Editor/Shipped";

        /// <summary>Shipped names that are gone because a migration in SaveSystem turns them into something else.</summary>
        static readonly HashSet<string> Migrated = new HashSet<string>();

        string _tmp;
        [SetUp] public void Up() { _tmp = Path.Combine(Path.GetTempPath(), "rb_savesafety_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_tmp); SaveSystem.AppBuild = null; }
        [TearDown] public void Down() { SaveSystem.AppBuild = null; Directory.Delete(_tmp, true); }

        // ---------------- what a save may name ----------------
        static SortedSet<string> Contract(ContentDb db)
        {
            var c = new SortedSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<Type>();
            void Walk(Type t)
            {
                if (t.IsArray) { Walk(t.GetElementType()); return; }
                if (t.IsGenericType) foreach (var g in t.GetGenericArguments()) Walk(g);
                if (t.Namespace == null || !t.Namespace.StartsWith("RealmBound") || !seen.Add(t)) return;
                if (t.IsEnum) { foreach (var n in Enum.GetNames(t)) c.Add($"choice {t.Name}.{n}"); return; }
                void Member(string name, Type mt) { c.Add($"field {t.Name}.{name} : {Short(mt)}"); Walk(mt); }
                foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) if (!f.IsDefined(typeof(JsonIgnoreAttribute), true)) Member(f.Name, f.FieldType);
                foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    if (p.CanRead && p.GetSetMethod() != null && p.GetIndexParameters().Length == 0 && !p.IsDefined(typeof(JsonIgnoreAttribute), true)) Member(p.Name, p.PropertyType);
            }
            Walk(typeof(WorldState));

            foreach (var f in typeof(ContentDb).GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (typeof(IDictionary).IsAssignableFrom(f.FieldType) && f.FieldType.GetGenericArguments()[0] == typeof(string)
                    && f.FieldType.GetGenericArguments()[1].Name.EndsWith("Def") && f.Name != "ActivityById")   // activities are worked out from the rest
                    foreach (var k in ((IDictionary)f.GetValue(db)).Keys) c.Add($"{f.Name} {k}");
            foreach (var q in db.Quests.Values) for (int i = 0; i < q.Steps.Count; i++) c.Add($"Quests {q.Id} step {i}");
            foreach (var w in db.Worlds) c.Add($"Worlds {w.Id}");
            foreach (var e in db.Events) c.Add($"Events {e.Id}");
            return c;
        }
        static string Short(Type t) => t.IsGenericType ? t.Name.Split('`')[0] + "<" + string.Join(",", t.GetGenericArguments().Select(Short)) + ">" : t.Name;

        /// <summary>Adds the pair of files for a release: a lived-in realm whose player owns one of everything and has every quest under way, and the list of names.</summary>
        public static string Record(string build)
        {
            var db = WorldAudit.Db();
            var sim = WorldFactory.Create(db, 54, 60, 1);
            var h = WorldFactory.CreateHuman(sim, "Traveller", new Appearance { HairStyle = 2 });
            h.Bank.Capacity = db.Items.Count + 50;   // more room than a real bank, so everything fits
            foreach (var i in db.Items.Keys) if (!h.Bank.Has(i)) h.Bank.Add(db, i, 1);
            foreach (var s in db.Skills.Keys) h.Skills.AddXp(s, 5000);
            int n = 0;
            foreach (var q in db.Quests.Values) h.Quests[q.Id] = new QuestProgress { Step = n++ % Math.Max(1, q.Steps.Count), StartedTick = sim.Tick };
            Directory.CreateDirectory(Dir);
            var path = Path.Combine(Dir, build + SaveSystem.Extension);
            if (File.Exists(path)) return build + " is already recorded";
            File.WriteAllBytes(path, SaveSystem.Serialize(sim.State, "test", "Shipped " + build));
            var c = Contract(db);
            File.WriteAllLines(Path.Combine(Dir, build + ".txt"), c);
            return $"{build}: {new FileInfo(path).Length / 1024} KB realm, {c.Count} names";
        }

        static string[] Shipped(string ext)
        {
            var f = Directory.GetFiles(Dir, "*" + ext);
            Assert.IsNotEmpty(f, "no shipped releases recorded");
            return f;
        }

        [Test]
        public void NothingAShippedSaveNamesIsEverRemoved()
        {
            var now = Contract(WorldAudit.Db());
            foreach (var f in Shipped(".txt"))
            {
                var gone = File.ReadAllLines(f).Where(l => l.Length > 0 && !now.Contains(l) && !Migrated.Contains(l)).ToList();
                Assert.IsEmpty(gone, $"realms from {Path.GetFileNameWithoutExtension(f)} may hold these, and they were removed, renamed or changed type:\n" + string.Join("\n", gone.Take(30)));
            }
        }

        [Test]
        public void RealmsFromEveryReleaseStillOpenWithEverythingInThem()
        {
            var db = WorldAudit.Db();
            foreach (var f in Shipped(SaveSystem.Extension))
            {
                var raw = Newtonsoft.Json.Linq.JObject.Parse(SaveSystem.ReadEnvelope(File.ReadAllBytes(f)).Json);
                var st = SaveSystem.Load(f, out var recovered);
                Assert.IsNull(recovered);
                var sim = new Simulation(db, st);
                var h = sim.Human;
                Assert.AreEqual("Traveller", h.Name);
                Assert.AreEqual(((Newtonsoft.Json.Linq.JArray)raw["Adventurers"]).Count, st.Adventurers.Count);
                var rh = raw["Adventurers"].First(a => (bool?)a["IsHuman"] == true);
                foreach (var p in ((Newtonsoft.Json.Linq.JObject)rh["Skills"]["Xp"]).Properties()) Assert.AreEqual((long)p.Value, h.Skills.GetXp(p.Name), p.Name);
                foreach (var p in ((Newtonsoft.Json.Linq.JObject)rh["Quests"]).Properties()) Assert.AreEqual((int?)p.Value["Step"] ?? 0, h.Quests[p.Name].Step, p.Name);
                foreach (var line in File.ReadAllLines(Path.ChangeExtension(f, ".txt")).Where(l => l.StartsWith("Items "))) Assert.IsTrue(h.Bank.Has(line.Substring(6)), line + " is missing from the bank");
                Assert.IsTrue(Newtonsoft.Json.Linq.JToken.DeepEquals(rh["Bank"]["Slots"], Newtonsoft.Json.Linq.JToken.FromObject(h.Bank.Slots, JsonSerializer.Create(ContentDb.JsonSettings()))), "the bank changed on loading");

                h.Online = true; h.World = 1;   // log in and let the realm live for two hours
                sim.AdvanceTicks(2 * Simulation.TicksPerHour);
                var again = SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Again"));
                Assert.AreEqual(st.Adventurers.Count, again.Adventurers.Count);
                Assert.AreEqual(h.Skills.TotalXp(), again.Adventurers.First(a => a.IsHuman).Skills.TotalXp());
            }
        }

        // ---------------- files ----------------
        static WorldState Small(string human = "Saver")
        {
            var sim = WorldFactory.Create(WorldAudit.Db(), 13, 20, 0);
            WorldFactory.CreateHuman(sim, human, new Appearance());
            return sim.State;
        }

        [Test]
        public void ARealmIsNeverLostWhenTheGameIsKilledWhileSaving()
        {
            var path = Path.Combine(_tmp, "Vale" + SaveSystem.Extension);
            var st = Small();
            st.Tick = 100; SaveSystem.Write(path, st, "test", "Vale");
            st.Tick = 200; SaveSystem.Write(path, st, "test", "Vale");
            Assert.AreEqual(200, SaveSystem.Load(path, out _).Tick);
            Assert.IsFalse(File.Exists(path + ".tmp"));
            Assert.AreEqual(100, SaveSystem.Deserialize(File.ReadAllBytes(path + ".bak1")).Tick);
            Assert.IsEmpty(SaveSystem.RecoverInterrupted(_tmp), "nothing to bring back");

            // killed with the main file gone: the newest backup comes back
            File.Delete(path);
            Assert.AreEqual(1, SaveSystem.RecoverInterrupted(_tmp).Count);
            Assert.AreEqual(100, SaveSystem.Load(path, out _).Tick);

            // the finished new file wins over a backup; a half-written one doesn't
            st.Tick = 300; File.WriteAllBytes(path + ".tmp", SaveSystem.Serialize(st, "test", "Vale")); File.Delete(path);
            SaveSystem.RecoverInterrupted(_tmp);
            Assert.AreEqual(300, SaveSystem.Load(path, out _).Tick);
            File.WriteAllBytes(path + ".tmp", File.ReadAllBytes(path).Take(500).ToArray()); File.Delete(path);
            SaveSystem.RecoverInterrupted(_tmp);
            Assert.AreEqual(100, SaveSystem.Load(path, out _).Tick);
        }

        [Test]
        public void EachUpdateKeepsACopyOfTheRealmFromBeforeIt()
        {
            var path = Path.Combine(_tmp, "Vale" + SaveSystem.Extension); var kept = SaveSystem.BackupsDir(_tmp);
            string[] Copies() => Directory.Exists(kept) ? Directory.GetFiles(kept).OrderBy(f => f, StringComparer.Ordinal).ToArray() : new string[0];
            var st = Small();
            st.Tick = 1; SaveSystem.Write(path, st, "test", "Vale");   // from a build that didn't say which it was
            var before = File.ReadAllBytes(path);

            SaveSystem.AppBuild = "A";
            st = SaveSystem.Load(path, out _);
            Assert.AreEqual(1, Copies().Length);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(Copies()[0]));
            for (int i = 0; i < 8; i++) { st.Tick++; SaveSystem.Write(path, st, "test", "Vale"); }   // the rotating backups have all moved on
            CollectionAssert.AreEqual(before, File.ReadAllBytes(Copies()[0]));
            SaveSystem.Load(path, out _);
            Assert.AreEqual(1, Copies().Length, "the same build makes no more copies");
            var back = SaveSystem.Import(Copies()[0], _tmp);
            Assert.AreNotEqual(path, back);
            Assert.AreEqual(1, SaveSystem.Deserialize(File.ReadAllBytes(back)).Tick);

            foreach (var b in new[] { "B", "C", "D", "E" })
            {
                System.Threading.Thread.Sleep(1100);   // copies are named by the second
                SaveSystem.Write(path, st, "test", "Vale"); SaveSystem.AppBuild = b; st = SaveSystem.Load(path, out _);
            }
            Assert.AreEqual(SaveSystem.UpdateCopiesKept, Copies().Length);
        }

        [Test]
        public void CopiesInDownloadsAreTidiedAndComeBackUnderTheirOwnName()
        {
            var d = new DateTime(2026, 12, 12, 9, 5, 0);
            string N(string realm, int day, int hour, bool auto = true) => SaveSystem.CopyName("/x/" + realm + ".rbworld", d.AddDays(day).AddHours(hour), auto);
            Assert.AreEqual("Vale_auto_2026-12-12_090500.rbworld", N("Vale", 0, 0));
            var all = new List<string> { N("Vale", -4, 0), N("Vale", -2, 0), N("Vale", -1, 0), N("Vale", -1, 2), N("Vale", 0, 0), N("Vale", 0, 1), N("Vale", 0, 3), N("Vale", -9, 0, false), N("Vale_1", -9, 0), "holiday.rbworld" };
            CollectionAssert.AreEquivalent(new[] { N("Vale", -4, 0), N("Vale", -1, 0), N("Vale", 0, 0), N("Vale", 0, 1) }, SaveSystem.CopiesToDrop("/x/Vale.rbworld", all));
            Assert.IsEmpty(SaveSystem.CopiesToDrop("/x/Vale.rbworld", new string[0]));

            Assert.AreEqual("Vale", SaveSystem.RealmNameOf("Vale_auto_2026-12-12_090500 (1).rbworld"));
            Assert.AreEqual("Vale_1", SaveSystem.RealmNameOf("Vale_1_saved_2026-12-12_090500.rbworld"));
            Assert.AreEqual("Vale", SaveSystem.RealmNameOf("Vale_before_update_20261212_013313.rbworld"));
            Assert.AreEqual("Realm", SaveSystem.RealmNameOf("...rbworld"));

            // a picked file arrives under a working name; a realm already there is never overwritten
            var picked = Path.Combine(_tmp, "picked.tmp"); var saves = Path.Combine(_tmp, "Realms");
            File.WriteAllBytes(picked, SaveSystem.Serialize(Small(), "test", "Vale"));
            Assert.AreEqual("Vale.rbworld", Path.GetFileName(SaveSystem.Import(picked, saves, N("Vale", 0, 0))));
            Assert.AreEqual("Vale_1.rbworld", Path.GetFileName(SaveSystem.Import(picked, saves, N("Vale", 0, 0))));
            File.WriteAllText(picked, "a photo, not a realm");
            Assert.Catch(() => SaveSystem.Import(picked, saves, "photo.jpg"));
            Assert.AreEqual(2, Directory.GetFiles(saves).Length);
        }

        [Test]
        public void ADeletedRealmStaysDeletedAndTakesNothingElseWithIt()
        {
            string P(string n) => Path.Combine(_tmp, n + SaveSystem.Extension);
            var st = Small();
            foreach (var n in new[] { "Vale", "Vale_1" }) for (int i = 0; i < SaveSystem.BackupsKept + 2; i++) SaveSystem.Write(P(n), st, "test", n);
            var copy = SaveSystem.ManualBackup(P("Vale"));
            File.WriteAllBytes(P("Vale") + ".tmp", File.ReadAllBytes(P("Vale")));
            int others = Directory.GetFiles(_tmp, "Vale_1*").Length;

            SaveSystem.DeleteRealm(P("Vale"));
            Assert.IsEmpty(SaveSystem.RecoverInterrupted(_tmp), "it came back");
            Assert.IsEmpty(Directory.GetFiles(_tmp).Where(f => Path.GetFileName(f).StartsWith("Vale.")));
            Assert.AreEqual(1 + SaveSystem.BackupsKept, others);
            Assert.AreEqual(others, Directory.GetFiles(_tmp, "Vale_1*").Length, "the other realm is whole");
            Assert.AreEqual("Vale.rbworld", Path.GetFileName(SaveSystem.Import(copy, _tmp, "Vale.rbworld")), "a backup still brings it back");
        }

        [Test]
        public void AnOlderGameLeavesANewerRealmAlone()
        {
            var path = Path.Combine(_tmp, "Vale" + SaveSystem.Extension);
            var st = Small();
            SaveSystem.Write(path, st, "test", "Vale"); SaveSystem.Write(path, st, "test", "Vale");   // there's an older backup it could open
            var env = SaveSystem.ReadEnvelope(File.ReadAllBytes(path)); env.Version = SaveFormat.CurrentVersion + 1;
            using (var ms = new MemoryStream())
            {
                using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest, true))
                { var b = System.Text.Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(env)); gz.Write(b, 0, b.Length); }
                File.WriteAllBytes(path, ms.ToArray());
            }
            var was = File.ReadAllBytes(path);
            Assert.Throws<SaveSystem.NewerVersionException>(() => SaveSystem.Load(path, out _));
            CollectionAssert.AreEqual(was, File.ReadAllBytes(path));
        }
    }
}
