using System;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Player-versus-player in lawless zones. Anyone there may attack anyone within the level range who isn't in their
    /// party or clan. Duels use the same accuracy, damage, food and supplies as monster fights. The loser keeps what
    /// they wear; their pack goes to the winner (what doesn't fit is lost). No items or coins are made up.
    /// </summary>
    public static class Pvp
    {
        public const int LevelRange = 12;
        public const long SkullTicks = 20 * Simulation.TicksPerMinute;

        public static bool IsLawless(ContentDb db, int world, string loc) => WorldRules.Lawless(db, world, loc);

        public static int Opponent(ActionState act) => act != null && act.Kind == ActionKind.Duel && int.TryParse(act.Target, out var id) ? id : -1;

        public static bool CanAttack(Simulation s, Adventurer a, Adventurer b, out string why)
        {
            why = null;
            if (b == null || a == b) { why = "Attack who?"; return false; }
            if (!IsLawless(s.Db, a.World, a.Location)) { why = WorldRules.Def(s.Db, a.World)?.Pvp == true ? "You can't fight other adventurers in towns, buildings, lairs or arenas." : "You can only attack other adventurers in lawless places like the Reaving Grounds, or on a PvP world."; return false; }
            if (!b.Online || b.World != a.World || b.Location != a.Location) { why = $"{b.Name} isn't here."; return false; }
            if (b.Delve != null || b.Voyage != null) { why = $"{b.Name} is out of reach."; return false; }
            if (a.Ghost) { why = "Ghosts can't fight."; return false; }
            if (b.Ghost) { why = $"{b.Name} is a ghost."; return false; }
            if (Math.Abs(a.CombatLevel - b.CombatLevel) > LevelRange) { why = $"{b.Name} is outside your combat range (±{LevelRange} levels)."; return false; }
            if (a.PartyId > 0 && a.PartyId == b.PartyId) { why = $"{b.Name} is in your party."; return false; }
            if (a.ClanId > 0 && a.ClanId == b.ClanId) { why = $"{b.Name} is in your clan."; return false; }
            int busy = Opponent(b.Action);
            if (busy >= 0 && busy != a.Id) { why = $"{b.Name} is already fighting someone."; return false; }
            if (!GameRules.CombatReady(s.Db, a, out _, out _, out why)) return false;
            return true;
        }

        /// <summary>Start a fight: the attacker is skulled; the defender fights back (or, if an AI who'd rather not, runs for it).</summary>
        public static bool Attack(Simulation s, Adventurer a, Adventurer b, out string why)
        {
            if (!CanAttack(s, a, b, out why)) return false;
            s.Actions.ReleaseNode(a);
            a.Action = new ActionState { Kind = ActionKind.Duel, Location = a.Location, Target = b.Id.ToString(), StartTick = s.Tick, NextAttackTick = s.Tick + 1,
                                         Reason = "fighting " + b.Name, HumanDriven = a.IsHuman };
            a.SkullUntilTick = s.Tick + SkullTicks;
            a.Log(s.Tick, $"Attacked {b.Name} in {s.Db.LocName(a.Location)}");
            Defend(s, b, a);
            if (!a.IsHuman) s.Schedule(a, s.Tick + 1);
            return true;
        }

        public static void Defend(Simulation s, Adventurer b, Adventurer a)
        {
            if (Opponent(b.Action) == a.Id) return;
            if (b.IsHuman)
            {
                s.Chat.System($"{a.Name} attacks you! You fight back. (Walk out of {s.Db.LocName(b.Location)} to escape.)", b.World);
                s.Player.Message = $"{a.Name} attacks you!";
            }
            else
            {
                // the timid, the weak and the unarmed run for the nearest safe ground
                bool ready = GameRules.CombatReady(s.Db, b, out _, out _, out _);
                float nerve = b.P.RiskTolerance * 0.6f + b.P.Competitiveness * 0.3f + (b.CombatLevel - a.CombatLevel) * 0.03f;
                if (!ready || nerve + s.Rng.Value() * 0.4f < 0.45f)
                {
                    Flee(s, b, a);
                    return;
                }
                b.Log(s.Tick, $"Fought back against {a.Name}");
            }
            s.Actions.ReleaseNode(b);
            b.Action = new ActionState { Kind = ActionKind.Duel, Location = b.Location, Target = a.Id.ToString(), StartTick = s.Tick, NextAttackTick = s.Tick + 2,
                                         Reason = "fighting off " + a.Name, HumanDriven = b.IsHuman };
            if (!b.IsHuman) s.Schedule(b, s.Tick + 2);
        }

        /// <summary>Run out of the lawless zone to the nearest linked place that isn't.</summary>
        public static void Flee(Simulation s, Adventurer b, Adventurer from)
        {
            var safe = s.Db.Locations[b.Location].Links.FirstOrDefault(l => !IsLawless(s.Db, b.World, l)) ?? s.Db.Locations[b.Location].Links.FirstOrDefault();   // on a PvP world, any road out will do
            b.Log(s.Tick, $"Ran from {from.Name}");
            s.Actions.ReleaseNode(b);
            b.Action = new ActionState();
            if (safe != null) s.Actions.BeginTravel(b, safe, "running from " + from.Name);
        }

        /// <summary>The loser drops their pack to the winner and wakes up at the respawn point.</summary>
        public static void Kill(Simulation s, Adventurer winner, Adventurer loser)
        {
            var db = s.Db;
            long value = 0; int moved = 0, lost = 0;
            foreach (var slot in loser.Inv.Slots.ToList())
            {
                value += (long)(db.Item(slot.Id)?.Value ?? (slot.Id == "coins" ? 1 : 0)) * slot.Qty;
                int got = winner.Inv.Add(db, slot.Id, slot.Qty);
                moved += got;
                if (got < slot.Qty)
                {
                    lost += slot.Qty - got;
                    if (slot.Id == "coins") s.CoinsDestroyed(slot.Qty - got, "lost on death");
                    else s.State.EconomyToday.ItemsDestroyed += slot.Qty - got;
                }
                if (slot.Id != "coins" && got > 0) winner.CollectionLog.Add(slot.Id);
            }
            loser.Inv.Slots.Clear();
            s.Actions.ReleaseNode(loser);
            loser.Action = new ActionState();
            loser.Delve = null;
            loser.Deaths++; loser.PvpDeaths++;
            loser.Hitpoints = loser.MaxHp;
            loser.Location = db.SpawnLocation;
            loser.ActivePrayers.Clear();
            loser.Frustration = Math.Min(1f, loser.Frustration + 0.4f * (1.2f - loser.P.FrustrationTolerance));
            winner.PvpKills++;
            var wc = s.Groups.ClanOf(winner); if (wc != null) wc.PvpKills++;
            winner.Log(s.Tick, $"Defeated {loser.Name} in {db.LocName(winner.Location)} and took their pack (~{value:N0} coins' worth)");
            loser.Log(s.Tick, $"Killed by {winner.Name} in {db.LocName(winner.Location)}, lost a pack worth ~{value:N0}");
            loser.Milestone(s.Tick, $"Killed by {winner.Name} in {db.LocName(winner.Location)}");
            if (winner.PvpKills == 1 || winner.PvpKills % 10 == 0) winner.Milestone(s.Tick, $"{winner.PvpKills} adventurer{(winner.PvpKills == 1 ? "" : "s")} defeated in the lawless lands");
            if (winner.IsHuman) s.Player.Message = $"You defeated {loser.Name}! Their pack is yours" + (lost > 0 ? " (what didn't fit was lost)." : ".");
            if (loser.IsHuman) s.Player.Message = $"Oh dear, you are dead! {winner.Name} took everything you were carrying.";
            if (winner.Action.Kind == ActionKind.Duel) winner.Action = new ActionState();
            s.Publish(new SimEvent { Type = SimEventType.PlayerKilled, Actor = winner.Id, Other = loser.Id, Value = value, World = winner.World, Location = winner.Location });
        }
    }
}
