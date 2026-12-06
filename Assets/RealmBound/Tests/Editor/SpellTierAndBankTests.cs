using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>Runes that are worth paying for, prayers that matter for every style, and a bank near every place a skill makes things.</summary>
    public class SpellTierAndBankTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // At every Magic level, the best spell you pay mind/chaos/storm/void runes for hits clearly harder than the best free cantrip.
        [Test]
        public void RuneSpellsAreWorthTheirRunes()
        {
            var db = Db();
            foreach (var s in db.SpellList) Assert.IsNotEmpty(GameRules.SpellTier(s), s.Id);
            for (int lvl = 1; lvl <= 99; lvl++)
            {
                var known = db.SpellList.Where(s => s.Level <= lvl).ToList();
                var cantrip = known.Where(s => GameRules.SpellTier(s) == "Cantrip").Max(s => (float?)GameRules.SpellPower(s)) ?? 0;
                var paid = known.Where(s => GameRules.SpellTier(s) != "Cantrip").Max(s => GameRules.SpellPower(s));
                Assert.GreaterOrEqual(paid, cantrip * 1.4f, $"level {lvl}: the best rune spell should beat the free cantrip by a wide margin");
            }
            // each tier steps up on the one before
            float Best(string tier) => db.SpellList.Where(s => GameRules.SpellTier(s) == tier).Max(s => GameRules.SpellPower(s));
            Assert.Less(Best("Bolt"), Best("Blast"));
            Assert.Less(Best("Blast"), Best("Surge"));
            // the elements play differently
            Assert.Less(db.Spells["wind_blast"].Speed, db.Spells["fire_blast"].Speed, "air casts quicker");
            Assert.Greater(db.Spells["water_blast"].Slow, 0, "water slows");
            Assert.Greater(db.Spells["earth_blast"].Accuracy, 0, "earth rarely misses");
            Assert.Greater(db.Spells["fire_blast"].MaxHit, db.Spells["earth_blast"].MaxHit, "fire hits hardest");
        }

        // A mage who can cast a bolt and a cantrip casts the bolt; AI mages with coins stock the runes for it.
        [Test]
        public void MagesPickTheStrongerSpell()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 7, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Skills.Xp[SkillIds.Magic] = XpTable.XpForLevel(60);
            h.Inv.Slots.Clear();
            h.Gear.Worn[EquipSlot.Weapon] = "staff_of_fire";
            Assert.AreEqual("Cantrip", GameRules.SpellTier(GameRules.BestSpell(db, h, true)), "a fire staff alone: the free cantrip");
            h.Inv.Add(db, "air_rune", 100); h.Inv.Add(db, "chaos_rune", 50);
            Assert.AreEqual("fire_blast", GameRules.BestSpell(db, h, true).Id, "with chaos runes: the blast");
        }

        // Magic prayers raise magic damage too; Soul Siphon heals, Thornmantle hits back.
        [Test]
        public void PrayersMatterForEveryStyle()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 8, 1, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            h.Skills.Xp["prayer"] = XpTable.XpForLevel(99);
            h.Skills.Xp[SkillIds.Magic] = XpTable.XpForLevel(80);
            GameRules.RechargePrayer(h);
            var blast = db.Spells["fire_blast"];
            int plain = GameRules.MaxHit(db, h, CombatStyle.Magic, blast);
            Assert.IsTrue(GameRules.SetPrayer(db, h, "mystic_might", true, out var why), why);
            Assert.Greater(GameRules.MaxHit(db, h, CombatStyle.Magic, blast), plain, "Mystic Might adds magic damage");
            foreach (var p in db.PrayerList.Where(p => p.MagicPct > 0)) Assert.Greater(p.MagicDamagePct, 0, p.Id + " boosts magic damage");
            Assert.IsTrue(GameRules.SetPrayer(db, h, "soul_siphon", true, out why), why);
            Assert.IsTrue(GameRules.SetPrayer(db, h, "thornmantle", true, out why), why);
            Assert.AreEqual(10, GameRules.PrayerShare(db, h, p => p.HealPct, 100, sim.Rng));
            Assert.AreEqual(25, GameRules.PrayerShare(db, h, p => p.ReflectPct, 100, sim.Rng));
            // an AI melee fighter at 99 Prayer takes up an oath rather than two single prayers
            h.ActivePrayers.Clear();
            GameRules.AutoPrayers(db, h, CombatStyle.Melee, db.Monsters.Values.First(), false);
            Assert.IsTrue(h.ActivePrayers.Any(id => db.Prayers[id].Groups.Count > 1), string.Join(",", h.ActivePrayers));
        }

        // Every common work site (mining, woodcutting, fishing, hunting, farming, crafting benches) is a short walk from a town bank;
        // only places marked Remote (rare ore, elder woods, deep water, altars out in the wilds) lie further out.
        [Test]
        public void CommonWorkSitesAreNearATownBank()
        {
            var db = Db();
            foreach (var l in db.LocationList.Where(db.MakesThings).Where(l => !l.Remote && !l.Pvp && l.MinParty == 0))
            {
                var bank = db.NearestOf(l.Id, db.BankLocations);
                Assert.LessOrEqual(db.Distance(l.Id, bank), ContentDb.BankReach, $"{l.Id} is {db.Distance(l.Id, bank):0} from {bank}");
            }
        }

        // Runestone Deep: a dedicated essence mine below Highcrown, across the street from the bank.
        [Test]
        public void RunestoneDeepIsAnEssenceMineUnderTheCity()
        {
            var db = Db();
            var deep = db.Locations["runestone_deep"];
            Assert.IsTrue(deep.Underground);
            Assert.GreaterOrEqual(deep.Nodes.Where(n => db.Nodes[n.Node].Products.Contains("rune_essence")).Sum(n => n.Count), 8);
            Assert.Less(db.Distance("runestone_deep", db.NearestOf("runestone_deep", db.BankLocations)), 40);
        }
    }
}
