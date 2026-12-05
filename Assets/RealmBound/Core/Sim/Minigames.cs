using System;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Minigames run on the Delving engine: the arena's gate is a delve entrance whose "rooms" are waves of real monsters
    /// picked for the fighter's strength. Waves pay minigame points (not Delving XP); points buy the minigame's rewards.
    /// </summary>
    public static class Minigames
    {
        public static MinigameDef Of(ContentDb db, ResourceNodeDef n) => n?.Minigame != null && db.Minigames.TryGetValue(n.Minigame, out var m) ? m : null;
        public static MinigameDef Of(ContentDb db, string nodeId) => db.Nodes.TryGetValue(nodeId ?? "", out var n) ? Of(db, n) : null;
        public static int Points(Adventurer a, string id) => a.Points.TryGetValue(id, out var p) ? p : 0;

        /// <summary>Called by Delving when a wave is cleared. Returns the message to show.</summary>
        public static string OnWave(Simulation s, Adventurer a, MinigameDef mg, DelveRun run, bool last)
        {
            int pts = mg.PointsPerWave * run.Room + (last ? mg.FinishBonus : 0);   // later waves are worth more (Room already counts this wave)
            a.Points[mg.Id] = Points(a, mg.Id) + pts;
            if (!last) return $"Wave {run.Room} cleared! +{pts} {mg.Name} points. The next wave is coming...";
            a.Milestone(s.Tick, $"Survived all {mg.Waves} waves of {mg.Name}");
            if (a.Current != null && a.Current.Kind == GoalKind.Minigame && a.Current.Item == mg.Id) a.Current.Cycles++;
            s.Publish(new SimEvent { Type = SimEventType.MinigameWon, Actor = a.Id, Item = mg.Id, Value = pts, World = a.World, Location = run.Location });
            return $"You survived every wave! +{pts} points ({Points(a, mg.Id)} in all). Spend them with the Pitmaster.";
        }

        public static bool Buy(Simulation s, Adventurer a, MinigameDef mg, int rewardIndex, out string msg)
        {
            if (mg == null || rewardIndex < 0 || rewardIndex >= mg.Rewards.Count) { msg = "There's nothing like that on offer."; return false; }
            var r = mg.Rewards[rewardIndex];
            if (Points(a, mg.Id) < r.Cost) { msg = $"That costs {r.Cost} points; you have {Points(a, mg.Id)}."; return false; }
            var d = s.Db.Item(r.Item);
            if (d == null) { msg = "That reward is missing."; return false; }
            if (!d.Stackable && a.Inv.FreeSlots < r.Qty || d.Stackable && a.Inv.FreeSlots < 1 && !a.Inv.Has(r.Item)) { msg = "Make some room in your pack first."; return false; }
            int got = a.Inv.Add(s.Db, r.Item, r.Qty);
            if (got <= 0) { msg = "Make some room in your pack first."; return false; }
            a.Points[mg.Id] = Points(a, mg.Id) - r.Cost;
            a.CollectionLog.Add(r.Item);
            s.State.EconomyToday.ItemsGathered += got; s.Ledger.Made(r.Item, got);
            msg = $"You trade {r.Cost} points for {(r.Qty > 1 ? r.Qty + "x " : "")}{d.Name}.";
            return true;
        }

        /// <summary>AI spend points on the best reward they'd use: something they can wear and don't own, else a trophy to sell.</summary>
        public static void AiSpend(Simulation s, Adventurer a, MinigameDef mg)
        {
            for (int guard = 0; guard < 4; guard++)
            {
                int pts = Points(a, mg.Id);
                int best = -1; float score = 0;
                for (int i = 0; i < mg.Rewards.Count; i++)
                {
                    var r = mg.Rewards[i]; var d = s.Db.Item(r.Item);
                    if (d == null || r.Cost > pts) continue;
                    bool owned = a.Inv.Has(r.Item) || a.Bank.Has(r.Item) || a.Gear.Worn.ContainsValue(r.Item);
                    float sc = d.Slot != EquipSlot.None ? (owned || !GameRules.MeetsReqs(a, d.EquipReqs) ? 0 : 3f + r.Cost / 100f)
                             : GameRules.IsPotion(d) ? (a.P.Efficiency > 0.5f ? 1.2f : 0.4f) : d.Value > 0 ? 1f : 0f;
                    if (sc > score) { score = sc; best = i; }
                }
                // saving up for the cape beats small buys for the ambitious
                var cape = mg.Rewards.FirstOrDefault(r => s.Db.Item(r.Item)?.Slot == EquipSlot.Cape);
                if (best < 0 || (cape != null && s.Db.Item(mg.Rewards[best].Item)?.Slot != EquipSlot.Cape && !a.Gear.Worn.ContainsValue(cape.Item) && !a.Bank.Has(cape.Item) && a.P.Ambition > 0.4f)) return;
                if (!Buy(s, a, mg, best, out var msg)) return;
                a.Log(s.Tick, msg);
            }
        }
    }
}
