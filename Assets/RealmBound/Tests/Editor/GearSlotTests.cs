using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Diagnostics;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Every gear slot has something to wear for every combat style, from the start to the late game.</summary>
    public class GearSlotTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static readonly EquipSlot[] Armour = { EquipSlot.Head, EquipSlot.Body, EquipSlot.Legs, EquipSlot.Hands, EquipSlot.Feet };

        // Armour slots: a starter piece (level 10 or under), a mid piece (10-35) and a late one (45+) per style,
        // each from a shop, a recipe, a monster, a quest or a minigame.
        [Test]
        public void EveryArmourSlotHasTiersForEveryStyle()
        {
            var db = Db();
            foreach (var slot in Armour)
                foreach (var st in GearSlots.Styles)
                {
                    var ps = GearSlots.For(db, slot, st).Where(p => p.Style == st).ToList();
                    string what = $"{slot} for {st}: " + string.Join(", ", ps.Select(p => $"{p.Level} {p.Item.Id}"));
                    Assert.IsTrue(ps.Any(p => p.Level <= 10), "no starter piece. " + what);
                    Assert.IsTrue(ps.Any(p => p.Level >= 10 && p.Level <= 35), "no mid piece. " + what);
                    Assert.IsTrue(ps.Any(p => p.Level >= 45), "no late piece. " + what);
                }
        }

        // The other slots: something for each style that belongs there (any-style pieces count for capes and amulets).
        [Test]
        public void EveryOtherSlotHasSomethingForItsStyles()
        {
            var db = Db();
            foreach (var st in GearSlots.Styles)
            {
                Assert.GreaterOrEqual(GearSlots.For(db, EquipSlot.Weapon, st).Count(p => p.Style == st), 5, "weapons for " + st);
                Assert.GreaterOrEqual(GearSlots.For(db, EquipSlot.Neck, st).Count, 3, "amulets for " + st);
                Assert.GreaterOrEqual(GearSlots.For(db, EquipSlot.Cape, st).Count, 3, "capes for " + st);
            }
            Assert.GreaterOrEqual(GearSlots.For(db, EquipSlot.Shield, "melee").Count, 5, "shields");
            Assert.GreaterOrEqual(GearSlots.For(db, EquipSlot.Shield, "magic").Count, 3, "spell books for the off hand");
            Assert.GreaterOrEqual(GearSlots.For(db, EquipSlot.Ammo, "ranged").Count, 5, "arrows");
        }

        // Tapping an empty slot names something to wear there and where it comes from.
        [Test]
        public void EmptySlotsSuggestWhatToWear()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 9, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            var hands = GearSlots.Suggest(db, h, EquipSlot.Hands, CombatStyle.Melee);
            StringAssert.Contains("gauntlets", hands.ToLower());
            StringAssert.Contains("Next:", hands);
            var magic = GearSlots.Suggest(db, h, EquipSlot.Legs, CombatStyle.Magic);
            StringAssert.Contains("Wizard skirt", magic);
            StringAssert.Contains("sold at", magic);
        }
    }
}
