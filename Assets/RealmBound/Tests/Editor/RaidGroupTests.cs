using System.Linq;
using NUnit.Framework;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;

namespace RealmBound.Tests
{
    /// <summary>AI raid groups hold together until the raid is done: nobody logs off, hops worlds or wanders off mid-raid, and anyone who does move on leaves the group.</summary>
    public class RaidGroupTests
    {
        static ContentDb Db() => ContentDb.Load(Resources.LoadAll<TextAsset>("Content").OrderBy(t => t.name).Select(t => t.text));

        static (Simulation sim, Adventurer[] crew, Party party) Crew()
        {
            var db = Db();
            var sim = WorldFactory.Create(db, 29, 4, 0);
            var crew = sim.State.Adventurers.Where(a => !a.IsHuman).Take(3).ToArray();
            var party = sim.Groups.CreateParty(crew[0], "raid:hollowcrown_barrow");
            foreach (var a in crew)
            {
                a.Online = true; a.World = 1; a.Location = db.SpawnLocation; a.Delve = null; a.Action = new ActionState();
                if (a != crew[0]) sim.Groups.Join(a, party);
                a.Current = new Goal { Kind = GoalKind.Raid, Item = "hollowcrown_barrow", Monster = db.Locations["hollowcrown_barrow"].Monsters[0].Monster, Target = 1, CreatedTick = sim.Tick };
                a.Goals.Add(a.Current);
            }
            return (sim, crew, party);
        }

        [Test]
        public void RaidersStayOnlineToFinishTheRaid()
        {
            var (sim, crew, _) = Crew();
            var a = crew[1];
            Assert.IsTrue(Raids.Committed(sim, a));
            a.SessionEndTick = sim.Tick - 1;   // their usual time to log off has come
            sim.Brain.Wake(a);
            Assert.IsTrue(a.Online, "they stay on while their raid group is counting on them");
            Assert.AreNotEqual(0, a.PartyId);
            a.SessionEndTick = sim.Tick - Raids.StayForRaid - 1;   // but not forever
            a.Action = new ActionState();
            sim.Brain.Wake(a);
            Assert.IsFalse(a.Online, "after an hour and a half more they log off anyway");
            Assert.AreEqual(0, a.PartyId, "and leave the group");
        }

        [Test]
        public void RaidersDontHopWorldsAndThoseWhoMoveOnLeaveTheGroup()
        {
            var (sim, crew, party) = Crew();
            sim.Brain.TryHop(crew[2], "test");
            Assert.AreEqual(1, crew[2].World, "a party plays in one world");
            crew[2].Current = new Goal { Kind = GoalKind.ReachLevel, Skill = "mining", Target = 20 };   // moved on to something else
            Raids.Prune(sim, party);
            Assert.AreEqual(0, crew[2].PartyId, "someone with other plans leaves the raid group");
            Assert.AreEqual(2, party.Members.Count, "so the leader sees one short and can find someone else");
            Assert.IsTrue(Raids.Committed(sim, crew[0]) && Raids.Committed(sim, crew[1]));
        }
    }
}
