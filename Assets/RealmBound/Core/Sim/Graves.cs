using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Death and getting back up. What you carried drops into a grave where you fell, kept for ten minutes. You wake as a
    /// ghost at the nearest waystone: come back to life there (the grave is left to crumble), or walk back and pay the
    /// gravedigger's fee to take your things and carry on from where you fell. Everyone, human or AI, follows these rules.
    /// </summary>
    public partial class ActionRunner
    {
        public const long GraveTicks = 10 * Simulation.TicksPerMinute;

        /// <summary>The gravedigger's fee to dig up a grave: a small part of what's in it.</summary>
        public static int GraveFee(long value) => (int)Math.Min(100_000, Math.Max(10, 10 + value / 20));

        /// <summary>Where a ghost appears: the nearest waystone they may use, else the realm's starting town.</summary>
        public string RespawnPoint(Adventurer a, string from)
        {
            from = from ?? Db.SpawnLocation;
            var stones = Db.LocationList.Where(l => GameRules.HasWaystone(Db, l.Id) && GameRules.LocationAccessible(Db, a, l.Id)).Select(l => l.Id);
            return Db.NearestOf(from, stones) ?? Db.SpawnLocation;
        }

        static long ItemsValue(Simulation s, IEnumerable<ItemStack> items) =>
            items.Sum(i => (long)(i.Id == "coins" ? 1 : s.Db.Item(i.Id)?.Value ?? 0) * i.Qty);

        /// <summary>Drop the pack into a grave where they fell and wake them as a ghost at the nearest waystone.</summary>
        void Bury(Adventurer a, string where, string cause)
        {
            if (where == null || !Db.Locations.ContainsKey(where)) where = a.Location ?? Db.SpawnLocation;
            LoseGrave(a, "an older grave was still waiting");   // only the latest grave is kept
            var items = a.Inv.Slots.Where(s => s.Qty > 0).Select(s => new ItemStack(s.Id, s.Qty)).ToList();
            a.Inv.Slots.Clear();
            a.Stolen.Clear();
            a.Hitpoints = a.MaxHp;
            a.Location = RespawnPoint(a, where);
            if (items.Count == 0) { a.Ghost = false; return; }   // nothing to go back for
            a.Grave = new Grave { Location = where, World = a.World, DiedTick = _s.Tick, ExpireTick = _s.Tick + GraveTicks, Value = ItemsValue(_s, items), Cause = cause, Items = items };
            a.Ghost = true;
        }

        /// <summary>The grave and everything in it are gone (time ran out, or they chose to live again at a waystone).</summary>
        void LoseGrave(Adventurer a, string why)
        {
            var g = a.Grave;
            if (g == null) return;
            int coins = g.Items.Where(i => i.Id == "coins").Sum(i => i.Qty);
            if (coins > 0) _s.CoinsDestroyed(coins, "lost on death");
            _s.State.EconomyToday.ItemsDestroyed += g.Items.Where(i => i.Id != "coins").Sum(i => i.Qty);
            a.Log(_s.Tick, $"Their grave at {Db.LocName(g.Location)} is gone ({why}); lost ~{g.Value:N0} coins' worth");
            a.Grave = null;
        }

        /// <summary>Ten minutes are up: the grave crumbles and a ghost comes back to life where they stand.</summary>
        public void ExpireGrave(Adventurer a)
        {
            if (a.Grave == null && a.Ghost) { a.Ghost = false; return; }
            if (a.Grave == null || _s.Tick < a.Grave.ExpireTick) return;
            var where = Db.LocName(a.Grave.Location);
            LoseGrave(a, "it crumbled");
            bool wasGhost = a.Ghost;
            a.Ghost = false;
            if (a.IsHuman) LastMessage = wasGhost ? $"Your grave at {where} has crumbled to dust, and what you carried with it. You return to life." : $"Your grave at {where} has crumbled to dust.";
        }

        /// <summary>Come back to life at a waystone, leaving the grave behind.</summary>
        public bool ReviveAtWaystone(Adventurer a, out string msg)
        {
            msg = null;
            if (!a.Ghost) { msg = "You're not a ghost."; return false; }
            if (!GameRules.HasWaystone(Db, a, a.Location)) { msg = "Ghosts come back to life at a waystone."; return false; }
            LoseGrave(a, "came back to life at a waystone instead");
            a.Ghost = false;
            a.Hitpoints = a.MaxHp;
            msg = $"You come back to life at the {Db.LocName(a.Location)} waystone. What you carried is lost.";
            return true;
        }

        /// <summary>At the grave: pay the gravedigger (from the grave's own coins first, then the bank), take everything back and live again here.</summary>
        public bool RecoverGrave(Adventurer a, out string msg)
        {
            msg = null;
            ExpireGrave(a);
            var g = a.Grave;
            if (g == null) { msg = "You have no grave to recover."; return false; }
            if (a.World != g.World || a.Location != g.Location) { msg = $"Your grave is at {Db.LocName(g.Location)}."; return false; }
            int fee = GraveFee(g.Value);
            var graveCoins = g.Items.FirstOrDefault(i => i.Id == "coins");
            int fromGrave = Math.Min(fee, graveCoins?.Qty ?? 0);
            if (graveCoins != null) { graveCoins.Qty -= fromGrave; if (graveCoins.Qty <= 0) g.Items.Remove(graveCoins); }
            int fromBank = Math.Min(fee - fromGrave, a.Bank.Count("coins"));
            if (fromBank > 0) a.Bank.Remove("coins", fromBank);
            int paid = fromGrave + fromBank;   // the poor pay what they have
            if (paid > 0) { _s.CoinsDestroyed(paid, "grave recovery fees"); a.CoinsSpent += paid; }
            foreach (var i in g.Items)
            {
                int got = a.Inv.Add(Db, i.Id, i.Qty);
                if (got < i.Qty) a.Bank.Add(Db, i.Id, i.Qty - got);   // their own things; what doesn't fit is sent to the bank
            }
            a.Grave = null;
            a.Ghost = false;
            a.Hitpoints = a.MaxHp;
            a.Log(_s.Tick, $"Recovered their grave at {Db.LocName(g.Location)} for {paid:N0} coins");
            msg = paid >= fee ? $"You pay the gravedigger {fee:N0} coins and take back your things." : $"You take back your things. The gravedigger takes the {paid:N0} coins you had toward the {fee:N0}-coin fee.";
            return true;
        }

        /// <summary>
        /// What a dead AI does: walk back for a grave that's worth the fee and can be reached in time, otherwise come back
        /// to life at the waystone. Returns the ticks to wait.
        /// </summary>
        public long GhostThinks(Adventurer a)
        {
            ExpireGrave(a);
            if (!a.Ghost) return 1;
            var g = a.Grave;
            if (a.Location == g.Location && a.World == g.World)
            {
                RecoverGrave(a, out _);
                return 1;
            }
            float dist = Db.Distance(a.Location ?? Db.SpawnLocation, g.Location);
            long walk = (long)(dist / (Simulation.TravelMetersPerTick * GameRules.AgilitySpeed(a))) + 10;
            bool worth = g.Value >= GraveFee(g.Value) * 2 && _s.Tick + walk < g.ExpireTick && a.World == g.World;
            if (worth)
            {
                BeginTravel(a, g.Location, "walking back to their grave");
                a.Log(_s.Tick, $"A ghost at {Db.LocName(a.Location)}, walking back to their grave at {Db.LocName(g.Location)}");
                return 1;
            }
            if (!GameRules.HasWaystone(Db, a, a.Location)) { BeginTravel(a, RespawnPoint(a, a.Location), "a ghost heading for a waystone"); return 1; }
            ReviveAtWaystone(a, out _);
            return 1;
        }
    }
}
