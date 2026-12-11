using System.Linq;
using NUnit.Framework;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>AI behaviour fixes: gear swaps with a full pack, small shop shelves, and the director remembering across a reload.</summary>
    public class AiBehaviourTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        // A two-handed bow over a sword and shield puts both back in the pack. With no room the swap can't happen: it used to
        // fail quietly and be tried again and again ("Stuck repeating Equip"). Now they bank what they don't need first.
        [Test]
        public void SwappingToABowWithAFullPackBanksFirst()
        {
            var sim = WorldFactory.Create(Db(), 41, 20, 0);
            var a = sim.State.Adventurers.First(x => !x.IsHuman);
            a.Online = true; a.World = 1; a.Location = sim.Db.SpawnLocation; a.Delve = null; a.Action = new ActionState();
            a.Gear.Worn[EquipSlot.Weapon] = "bronze_sword";
            a.Gear.Worn[EquipSlot.Shield] = "bronze_shield";
            a.Gear.Worn.Remove(EquipSlot.Ammo); a.Gear.AmmoQty = 0;
            a.Inv.Slots.Clear();
            a.Inv.Add(sim.Db, "shortbow", 1);
            while (a.Inv.FreeSlots > 0) a.Inv.Add(sim.Db, "logs", 1);

            Assert.IsFalse(GameRules.RoomToEquip(sim.Db, a, "shortbow"), "sword and shield need two free slots");
            Assert.IsFalse(GameRules.Equip(sim, a, "shortbow"));
            Assert.AreEqual("bronze_sword", a.Gear.Get(EquipSlot.Weapon), "nothing changed");

            a.Goals.Clear();
            a.Current = new Goal { Kind = GoalKind.ReachLevel, Skill = SkillIds.Ranged, Target = a.Skills.Level(SkillIds.Ranged) + 5 };
            a.Goals.Add(a.Current);
            sim.Brain.Decide(a);
            Assert.IsFalse(a.Action != null && a.Action.Kind == ActionKind.Equip && a.Action.Item == "shortbow" && !GameRules.RoomToEquip(sim.Db, a, "shortbow"),
                "planned a swap there's no room for: " + a.PlanText);
            StringAssert.Contains("room to put on", a.PlanText);
        }

        // The forge near Brackenford keeps three bronze swords on the shelf. Invention trainers used to treat it as a full supply
        // and walk back for one or two swords at a time; a method whose inputs aren't really for sale now fades.
        [Test]
        public void ASmallShopShelfIsNotATrainingSupply()
        {
            var sim = WorldFactory.Create(Db(), 42, 60, 0);
            int thin = 0, picked = 0;
            foreach (var a in sim.State.Adventurers.Where(x => !x.IsHuman).Take(40))
            {
                a.Skills.Xp["invention"] = 0;
                a.Bank.Slots.Clear(); a.Inv.Slots.Clear();
                a.Inv.Add(sim.Db, "coins", 5000);
                foreach (var l in sim.Db.LocationList) a.KnownLocations.Add(l.Id);
                var m = sim.Brain.ChooseTrainingMethod(a, "invention", new System.Collections.Generic.List<string>());
                if (m == null || m.Kind != ActivityKind.Craft) continue;
                picked++;
                var input = sim.Db.Recipes[m.Target].Inputs[0].Item;
                int shelf = sim.Db.ShopsSelling.TryGetValue(input, out var shops) ? shops.Sum(s => sim.Shops.Stock(s.Id, input)) : 0;
                if (shelf < 10 && sim.Exchange.AskQtyAtOrBelow(input, int.MaxValue) < 10) thin++;
            }
            Assert.Greater(picked, 20);
            Assert.Less(thin, picked / 3, $"{thin} of {picked} chose a method fed by a shelf of a few items");
        }

        // What the director learned (failed raids, contested rocks) used to be lost on reload and rebuilt over a few game hours.
        [Test]
        public void DirectorMemorySurvivesASave()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 43, 40, 0);
            var demand = sim.Director.Demand;
            var niche = demand.Niches.Values.First(n => n.Kind == GoalKind.Raid);
            niche.Won = 4; niche.Failed = 2; niche.LastWon = sim.Tick;
            for (int i = 0; i < 3; i++) demand.NoteContested("gather:gem_rock@kingstone_quarry", 1);
            demand.Refresh(false);
            float contested = demand.Contested("gather:gem_rock@kingstone_quarry", 1);
            Assert.Greater(contested, 1f);

            var back = new Simulation(db, SaveSystem.Deserialize(SaveSystem.Serialize(sim.State, "test", "Director")));
            // (loading may run one refresh, which fades the tallies by a fraction of a percent)
            var n2 = back.Director.Demand.Niches[niche.Key];
            Assert.AreEqual(niche.Won, n2.Won, niche.Won * 0.02f);
            Assert.AreEqual(niche.Failed, n2.Failed, niche.Failed * 0.02f);
            Assert.AreEqual(niche.LastWon, n2.LastWon);
            Assert.AreEqual(contested, back.Director.Demand.Contested("gather:gem_rock@kingstone_quarry", 1), contested * 0.05f);
        }
    }
}
