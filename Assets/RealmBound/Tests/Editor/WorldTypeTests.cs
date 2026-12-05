using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Core.Social;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>World types, several characters per realm, and the second raid lair, lawless zone and minigame.</summary>
    public class WorldTypeTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static WorldDef World(ContentDb db, string type) => db.Worlds.First(w => w.Type == type);

        static void Strong(Simulation sim, Adventurer a, int level, string loc, int world = 1)
        {
            foreach (var s in SkillIds.Combat) a.Skills.Xp[s] = XpTable.XpForLevel(level);
            a.Hitpoints = a.MaxHp;
            a.Online = true; a.World = world; a.Location = loc; a.BreakUntilTick = 0;
            a.SessionEndTick = sim.Tick + Simulation.TicksPerDay;
            a.Inv.Slots.Clear();
            var db = sim.Db;
            var weapon = db.Items.Values.Where(d => d.Slot == EquipSlot.Weapon && d.WeaponStyle == CombatStyle.Melee && GameRules.MeetsReqs(a, d.EquipReqs) && d.Tradeable)
                .OrderByDescending(d => d.AttackBonus + d.StrengthBonus).First();
            a.Inv.Add(db, weapon.Id, 1);
            GameRules.Equip(sim, a, weapon.Id);
            a.PreferredStyle = CombatStyle.Melee; a.SelectedStyle = CombatStyle.Melee;
        }

        [Test]
        public void EveryPlannedWorldTypeExists()
        {
            var db = Db();
            foreach (var t in new[] { "Standard", "Quiet", "PvP", "Roleplaying", "Ironman", "High-population", "Fresh-start", "Skill-training", "Minigames" })
                Assert.IsTrue(db.Worlds.Any(w => w.Type == t), "missing world type " + t);
        }

        [Test]
        public void OnAPvpWorldTheWildernessIsLawlessButTownsAreSafe()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 31, 3, 0);
            var pvp = World(db, "PvP");
            var ais = sim.State.Adventurers.Where(a => !a.IsHuman).ToList();
            Strong(sim, ais[0], 40, "haverley_fields", 1);
            Strong(sim, ais[1], 38, "haverley_fields", 1);
            Assert.IsFalse(Pvp.CanAttack(sim, ais[0], ais[1], out _), "fields are safe on a standard world");
            ais[0].World = ais[1].World = pvp.Id;
            Assert.IsTrue(Pvp.CanAttack(sim, ais[0], ais[1], out var why), why);
            ais[0].Location = ais[1].Location = db.SpawnLocation;
            Assert.IsFalse(Pvp.CanAttack(sim, ais[0], ais[1], out _), "towns stay safe even on a PvP world");
            Assert.IsFalse(WorldRules.Lawless(db, pvp.Id, "hollowcrown_barrow"), "raid lairs stay safe");
            Assert.IsFalse(WorldRules.Lawless(db, pvp.Id, "ironhall_gauntlet"), "minigame arenas stay safe");
            Assert.IsFalse(WorldRules.Lawless(db, pvp.Id, db.HumanSpawnLocation), "the tutorial island stays safe");
        }

        [Test]
        public void WorldEntryRulesApplyToEveryone()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 37, 4, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            Assert.IsFalse(WorldRules.CanEnter(sim, World(db, "Ironman"), h, out _), "Ironman worlds are for Ironmen");
            h.Ironman = true;
            Assert.IsTrue(WorldRules.CanEnter(sim, World(db, "Ironman"), h, out var why), why);
            var skill = World(db, "Skill-training");
            Assert.IsFalse(WorldRules.CanEnter(sim, skill, h, out _), "a new character is below the total-level floor");
            foreach (var s in db.Skills.Keys) h.Skills.Xp[s] = XpTable.XpForLevel(40);
            Assert.IsTrue(WorldRules.CanEnter(sim, skill, h, out why), why);
            var fresh = World(db, "Fresh-start");
            Assert.IsTrue(WorldRules.CanEnter(sim, fresh, h, out why), "a character a few minutes old is a fresh start: " + why);
            h.CreatedTick = sim.Tick - (fresh.FreshStartDays + 1) * (long)Simulation.TicksPerDay;
            Assert.IsFalse(WorldRules.CanEnter(sim, fresh, h, out _), "an old, high-level character isn't");
        }

        [Test]
        public void AdventurersOnlyLogInToWorldsThatLetThemIn()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 41, 120, 0);
            foreach (var a in sim.State.Adventurers.Where(a => !a.IsHuman && !a.Online).ToList()) sim.Brain.Login(a);
            foreach (var a in sim.State.Adventurers.Where(a => a.Online))
                Assert.IsTrue(WorldRules.CanEnter(sim, a.World, a), $"{a.Name} (ironman {a.Ironman}, total {WorldRules.TotalLevel(db, a)}) logged in to World {a.World}");
        }

        [Test]
        public void RoleplayingWorldChatIsSpokenInCharacter()
        {
            var rng = new RealmBound.Core.Util.Rng(5);
            for (int i = 0; i < 20; i++)
            {
                var s = ChatStyler.InCharacter("lf 2 for the barrow lol", rng);
                StringAssert.DoesNotContain("lol", s);
                StringAssert.DoesNotContain("lf ", s.ToLowerInvariant() + " ");
                Assert.IsTrue(char.IsUpper(s[0]), s);
                Assert.IsTrue(s.EndsWith(".") || s.EndsWith("!") || s.EndsWith("?"), s);
            }
        }

        [Test]
        public void ARealmHoldsSeveralCharactersAndYouPlayOneAtATime()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 43, 3, 0);
            var first = WorldFactory.CreateHuman(sim, "First", new Appearance());
            var second = WorldFactory.CreateHuman(sim, "Second", new Appearance(), ironman: true);
            Assert.AreEqual(2, sim.Characters.Count);
            Assert.AreEqual(second, sim.Human, "a new character is the one you play");
            Assert.Throws<System.InvalidOperationException>(() => WorldFactory.CreateHuman(sim, "first", new Appearance()), "names stay unique");
            second.Online = true;
            Assert.IsFalse(sim.SelectCharacter(first.Id, out _), "log out before switching");
            second.Online = false;
            Assert.IsTrue(sim.SelectCharacter(first.Id, out var why), why);
            Assert.AreEqual(first, sim.Human);
            var ai = sim.State.Adventurers.First(a => !a.IsHuman);
            Assert.IsFalse(sim.SelectCharacter(ai.Id, out _), "you can't take over an AI adventurer");
        }

        [Test]
        public void TheSecondLairGauntletAndLawlessZoneFollowTheRules()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 47, 3, 0);
            var h = WorldFactory.CreateHuman(sim, "Tester", new Appearance());
            Strong(sim, h, 45, "hollowcrown_barrow");
            Assert.IsFalse(sim.Player.StartFight("hollowcrown_barrow", "hollow_king", 0), "the Hollow King needs a party");
            StringAssert.Contains("party", sim.Player.Message);
            Assert.IsTrue(WorldRules.Lawless(db, 1, "cinderwastes"), "the Cinderwastes are lawless on every world");

            var gate = db.Nodes["ironhall_gate"];
            Strong(sim, h, 25, "ironhall_gauntlet");
            Assert.IsFalse(Delving.CanEnter(db, h, gate, out var why), "combat 40 is needed");
            StringAssert.Contains("40", why);
            Strong(sim, h, 50, "ironhall_gauntlet");
            Assert.IsTrue(sim.Player.EnterDelve("ironhall_gauntlet", "ironhall_gate"), sim.Player.Message);
            Assert.AreEqual(db.Minigames["ironhall_gauntlet"].Waves, h.Delve.Rooms);
        }
    }
}
