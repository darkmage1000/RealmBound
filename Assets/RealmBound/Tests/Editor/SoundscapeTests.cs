using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Game.Audio;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Each city has its own tune, dungeons and camps have theirs, and every theme and background bed renders cleanly.</summary>
    public class SoundscapeTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        [Test]
        public void EveryCityHasItsOwnTune()
        {
            var db = Db();
            var plazas = db.Locations.Values.Where(l => l.City).ToList();
            Assert.GreaterOrEqual(plazas.Count, 4);
            var tunes = plazas.Select(p => Soundscape.Pick(db, p, false, false).music).ToList();
            Assert.AreEqual(plazas.Count, tunes.Distinct().Count(), "two cities share a tune: " + string.Join(", ", tunes));
            foreach (var p in plazas)
            {
                // the city's buildings play the city's tune too
                foreach (var member in db.Locations.Values.Where(l => l.Town == p.Id))
                    Assert.AreEqual(Soundscape.Pick(db, p, false, false).music, Soundscape.Pick(db, member, false, false).music, member.Id);
            }
            Assert.AreNotEqual(MusicSynth.Wilds.Id, Soundscape.Pick(db, plazas[0], false, false).music);
        }

        [Test]
        public void DungeonsAndCampsHaveTheirOwnTunes()
        {
            var db = Db();
            foreach (var id in new[] { "old_barrow", "runestone_deep", "giants_hold" })
                Assert.AreEqual(MusicSynth.Dungeon.Id, Soundscape.Pick(db, db.Locations[id], false, false).music, id);
            Assert.AreEqual(MusicSynth.Dungeon.Id, Soundscape.Pick(db, db.Locations["brackenford_square"], false, true).music, "inside a delve");
            foreach (var id in new[] { "poachers_camp", "brigand_fort", "raiders_hold", "claimjumpers_camp", "mudtooth_camp" })
                Assert.AreEqual(MusicSynth.Camp.Id, Soundscape.Pick(db, db.Locations[id], false, false).music, id);
            foreach (var id in new[] { "mossback_ridge", "foxglove_heath", "brackenford_square" })
                Assert.AreEqual(MusicSynth.Wilds.Id, Soundscape.Pick(db, db.Locations[id], false, false).music, id + " isn't a camp");
        }

        [Test]
        public void BackgroundSoundFitsThePlace()
        {
            // the owner kept only water, coast, mine, cave and ember; elsewhere the music plays alone
            var db = Db();
            Assert.AreEqual(Soundscape.Quiet, Soundscape.Pick(db, db.Locations["brackenford_square"], false, false).bed);
            Assert.AreEqual(Soundscape.Quiet, Soundscape.Pick(db, db.Locations["brackenford_square"], true, false).bed);
            Assert.AreEqual("coast", Soundscape.Pick(db, db.Locations["saltmarsh_coast"], false, false).bed);
            Assert.AreEqual("cave", Soundscape.Pick(db, db.Locations["old_barrow"], false, false).bed);
            Assert.AreEqual("ember", Soundscape.Pick(db, db.Locations["brigand_fort"], false, false).bed);
            var beds = db.Locations.Values.Select(l => Soundscape.Pick(db, l, false, false).bed).Distinct().OrderBy(b => b).ToList();
            CollectionAssert.AreEqual(new[] { "cave", "coast", "ember", "mine", Soundscape.Quiet, "water" }.OrderBy(b => b).ToList(), beds);
        }

        [Test]
        public void EveryThemeAndBedRendersCleanly()
        {
            foreach (var id in new[] { "wilds", "highcrown", "rimehold", "corvane", "goldhallow", "dungeon", "camp", "city:a_new_city" })
            {
                var d = MusicSynth.Render(MusicSynth.Get(id));
                Assert.Greater(d.Length, MusicSynth.Rate * 20, id);
                Assert.IsFalse(d.Any(v => float.IsNaN(v) || Mathf.Abs(v) > 1f), id + " clips or has NaN");
            }
            foreach (var bed in AmbientSynth.Beds)
            {
                var d = AmbientSynth.Render(bed);
                Assert.IsFalse(d.Any(v => float.IsNaN(v) || Mathf.Abs(v) > 1f), bed + " clips or has NaN");
                Assert.Greater(d.Max(v => Mathf.Abs(v)), 0.05f, bed + " is silent");
            }
        }
    }
}
