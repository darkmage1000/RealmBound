using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Core.Social;

namespace RealmBound.Core.AI
{
    /// <summary>
    /// Favours the player asked for in chat ("get your cooking up", "cook me some food"). A favour becomes the adventurer's
    /// goal, sets their own plans aside (even in your party: they go and do it, then come back), and isn't dropped out of
    /// boredom. When it's done they say so; things they made for you they bring over and hand to you. Everything they hand
    /// over they made or owned themselves.
    /// </summary>
    public partial class Brain
    {
        public const int FoodFavourQty = 10;

        /// <summary>Take on a favour: it becomes the current goal straight away.</summary>
        public void TakeFavour(Adventurer a, Goal g, Adventurer forWhom, string log)
        {
            g.ForWhom = forWhom.Id;
            g.CreatedTick = _s.Tick;
            if (string.IsNullOrEmpty(g.Reason)) g.Reason = "asked by " + forWhom.Name;
            a.Goals.RemoveAll(x => x.ForWhom == forWhom.Id);   // a new ask replaces an old one
            a.Goals.Add(g); if (a.Goals.Count > 8) a.Goals.RemoveAt(0);
            a.Current = g; a.GoalStartedTick = _s.Tick;
            _s.Actions.ReleaseNode(a);
            a.Action = new ActionState();
            a.Log(_s.Tick, log);
            _s.Schedule(a, _s.Tick + _s.Rng.Range(3, 12));
        }

        /// <summary>A favour still to do for this person (null if none).</summary>
        public Goal FavourFor(Adventurer a, int who) => a.Goals.FirstOrDefault(g => g.ForWhom == who && g.ForWhom != 0 && !IsComplete(a, g));

        /// <summary>
        /// The food this adventurer would cook for someone: the best-healing food they can cook now from fish or meat they
        /// can catch themselves (or already have). Null if they can't cook anything worth eating.
        /// </summary>
        public string FoodTheyCanCook(Adventurer a)
        {
            var best = Db.Recipes.Values.Where(r => r.Skill == SkillIds.Cooking && GameRules.MeetsRecipe(a, r) && r.Outputs.Count > 0
                                                    && (Db.Item(r.Outputs[0].Item)?.Heal ?? 0) > 0 && r.Inputs.All(i => Obtainable(a, i.Item, i.Qty * FoodFavourQty)))
                .OrderByDescending(r => Db.Item(r.Outputs[0].Item).Heal).ThenBy(r => r.Level).FirstOrDefault();
            return best?.Outputs[0].Item;
        }

        bool Obtainable(Adventurer a, string item, int qty) =>
            a.Inv.Count(item) + a.Bank.Count(item) >= qty
            || Db.Nodes.Values.Any(n => n.Minigame == null && a.Skills.Level(n.Skill) >= n.Level && n.Products.Select((p, i) => (p, i)).Any(x => x.p == item && (x.i >= n.ProductLevels.Count || a.Skills.Level(n.Skill) >= n.ProductLevels[x.i]))
                                         && Db.LocationList.Any(l => l.Nodes.Any(ln => ln.Node == n.Id) && GameRules.LocationAccessible(Db, a, l.Id)));

        /// <summary>
        /// Favour bookkeeping before the usual planning: keep working on an unfinished favour, report a finished one, and
        /// bring over what they made. True when this took the turn.
        /// </summary>
        bool KeepFavours(Adventurer a)
        {
            var done = a.Goals.FirstOrDefault(g => g.ForWhom != 0 && IsComplete(a, g));
            if (done != null) return FinishFavour(a, done);
            var open = a.Goals.FirstOrDefault(g => g.ForWhom != 0);
            if (open != null && a.Current != open) { a.Current = open; a.GoalStartedTick = _s.Tick; }
            return false;
        }

        bool FinishFavour(Adventurer a, Goal g)
        {
            _s.ById.TryGetValue(g.ForWhom, out var who);
            void Drop()
            {
                a.Goals.Remove(g);
                if (a.Current == g) a.Current = null;
            }
            if (who == null || !who.Online || who.World != a.World)
            {
                a.Log(_s.Tick, $"Finished a favour for {who?.Name ?? "a friend"} but they'd gone");
                Drop();
                return false;
            }
            bool together = a.PartyId > 0 && a.PartyId == who.PartyId;
            var ch = together ? ChatChannel.Party : ChatChannel.Private;
            if (g.Kind == GoalKind.ReachLevel)
            {
                string sk = Db.Skills[g.Skill].Name.ToLower();
                a.Log(_s.Tick, $"Got {Db.Skills[g.Skill].Name} to {g.Target} as {who.Name} asked");
                _s.Social.Interact(a, who, 0.1f, $"got {sk} up together");
                Drop();
                if (g.Then == "food")
                {
                    var food = FoodTheyCanCook(a);
                    if (food != null)
                    {
                        _s.Chat.Post(a, ch, ChatStyler.Pick(_s.Rng, new[] { $"{sk} {g.Target}! cooking you some {Db.ItemName(food).ToLower()} now", $"got {g.Target} {sk}. making your {Db.ItemName(food).ToLower()} next" }), 3, together ? -1 : who.Id);
                        int have = a.Inv.Count(food) + a.Bank.Count(food);
                        TakeFavour(a, new Goal { Kind = GoalKind.AcquireItem, Item = food, Target = have + FoodFavourQty, Gift = FoodFavourQty, Reason = "cooking for " + who.Name }, who, $"Cooking {FoodFavourQty} {Db.ItemName(food)} for {who.Name}");
                        return true;
                    }
                    _s.Chat.Post(a, ch, $"{sk} {g.Target}! but I can't catch anything good to cook yet, sorry", 3, together ? -1 : who.Id);
                    return false;
                }
                _s.Chat.Post(a, ch, ChatStyler.Pick(_s.Rng, new[] { $"{sk} {g.Target}, done like you asked!", $"got {sk} to {g.Target}!", $"{g.Target} {sk}. what next?" }), 3, together ? -1 : who.Id);
                return false;
            }
            if (g.Kind != GoalKind.AcquireItem || g.Gift <= 0) { Drop(); return false; }
            // hand over what they made: walk to you first
            string item = g.Item; string name = Db.ItemName(item);
            if (a.Location != who.Location)
            {
                if (g.Method != "delivering")
                {
                    g.Method = "delivering";
                    _s.Chat.Post(a, ch, $"got your {g.Gift} {name.ToLower()}, bringing them over", 3, together ? -1 : who.Id);
                }
                if (who.Location == null || !Db.Locations.ContainsKey(who.Location) || !GameRules.LocationAccessible(Db, a, who.Location)) { _s.Chat.Post(a, ChatChannel.Private, $"can't get to you there. come find me at {Db.LocName(a.Location)} for your {name.ToLower()}", 3, who.Id); Drop(); return false; }
                if (!(a.Action.Kind == ActionKind.Travel && a.Action.Location == who.Location)) _s.Actions.BeginTravel(a, who.Location, $"bringing {name.ToLower()} to {who.Name}");
                return true;
            }
            int carried = a.Inv.Count(item), banked = a.Bank.Count(item);
            int give = Math.Min(g.Gift, carried + banked);
            int got = give > 0 ? who.Inv.Add(Db, item, give) : 0, toBank = 0;
            if (got < give) { toBank = give - got; who.Bank.Add(Db, item, toBank); got = give; }
            int fromInv = a.Inv.Remove(item, got);
            if (got > fromInv) a.Bank.Remove(item, got - fromInv);
            long worth = (long)_s.Exchange.Guide(item) * got;
            var rel = a.Rel(who.Id); rel.GaveValue += worth;
            var back = who.Rel(a.Id); back.GotValue += worth; back.GotItem = item;
            who.CollectionLog.Add(item);
            a.Log(_s.Tick, $"Gave {got} {name} to {who.Name} (a favour)");
            _s.Social.Interact(a, who, 0.15f, $"cooked {name.ToLower()} for you");
            if (who.IsHuman) _s.Chat.System($"{a.Name} gave you {got} {name}." + (toBank > 0 ? $" Your pack was full: {toBank} went to your bank." : ""), who.World);
            _s.Chat.Post(a, ch, ChatStyler.Pick(_s.Rng, new[] { $"here's your {name.ToLower()}! {got} of them", $"there you go, {got} {name.ToLower()}", "fresh off the fire, enjoy" }), 2, together ? -1 : who.Id);
            Drop();
            return false;
        }

        /// <summary>A favour that couldn't be done: say so instead of silently dropping it.</summary>
        void FavourFailed(Adventurer a, Goal g, string why)
        {
            if (g.ForWhom == 0 || !_s.ById.TryGetValue(g.ForWhom, out var who) || !who.Online) return;
            bool together = a.PartyId > 0 && a.PartyId == who.PartyId;
            string what = g.Kind == GoalKind.ReachLevel ? $"the {Db.Skills[g.Skill].Name.ToLower()}" : g.Item != null ? $"your {Db.ItemName(g.Item).ToLower()}" : "that";
            _s.Chat.Post(a, together ? ChatChannel.Party : ChatChannel.Private, $"sorry, can't manage {what} right now ({why})", 3, together ? -1 : who.Id);
        }
    }
}
