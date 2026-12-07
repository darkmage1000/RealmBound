using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Economy
{
    /// <summary>One face-to-face trade between the player and an adventurer standing nearby.</summary>
    public class TradeSession
    {
        public int Human, Other;
        public readonly List<ItemStack> Mine = new List<ItemStack>();     // what the player puts in
        public readonly List<ItemStack> Theirs = new List<ItemStack>();   // what the other adventurer puts in
        public bool MineAccepted, TheirsAccepted;
        /// <summary>The player is giving their side away and wants nothing back.</summary>
        public bool Gift;
        public long OpenedTick;
        /// <summary>When the other adventurer next looks at the trade (0: nothing to look at).</summary>
        public long ReplyTick;
        /// <summary>Their latest words in the trade window.</summary>
        public string Status;
        /// <summary>Goes up on every change, so the window knows to redraw.</summary>
        public int Version;
        public bool Open = true;
        /// <summary>Why it closed, or what was swapped.</summary>
        public string Outcome;
    }

    /// <summary>
    /// Trading in person: pick someone near you, both put items in, both accept and the items swap hands at once.
    /// Any change to either side clears both accepts. The other adventurer weighs your side with the same guide prices
    /// and needs the AI use everywhere else, and only ever puts in what's really in their pack. Nothing is created.
    /// </summary>
    public sealed class TradeSystem
    {
        readonly Simulation _s;
        public TradeSession Current { get; private set; }
        public TradeSystem(Simulation s) { _s = s; }

        const int ReplyDelay = 4;   // ticks (about 2.5 s) for them to look over a change
        const int AcceptDelay = 3;

        /// <summary>The adventurer is in a trade with the player: they stand still and stay online until it's over.</summary>
        public bool Holds(Adventurer a) => Current != null && Current.Open && Current.Other == a.Id;

        public bool CanTrade(Adventurer h, Adventurer o, out string why)
        {
            why = null;
            if (h == null || o == null || h == o) { why = "There's nobody to trade with."; return false; }
            if (!o.Online || o.World != h.World || o.Location != h.Location) { why = $"{o.Name} isn't close enough to trade."; return false; }
            if (h.Ironman) { why = "Ironmen stand alone: no trading."; return false; }
            if (o.Ironman) { why = $"{o.Name} is an Ironman and doesn't trade."; return false; }
            if (h.Delve != null || o.Delve != null) { why = "Not in the middle of a delve."; return false; }
            return true;
        }

        /// <summary>Ask someone nearby to trade. Most say yes; someone busy fighting, travelling, raiding or who dislikes you says no.</summary>
        public bool Request(Adventurer h, Adventurer o, out string msg)
        {
            if (!CanTrade(h, o, out msg)) return false;
            if (Current != null && Current.Open) Close("You opened another trade.");
            if (!o.IsHuman)
            {
                var act = o.Action.Kind;
                if (act == ActionKind.Fight || act == ActionKind.Duel) { msg = $"{o.Name} is in the middle of a fight."; return false; }
                if (act == ActionKind.Travel) { msg = $"{o.Name} is on the move."; return false; }
                if (Raids.Committed(_s, o) || _s.Clash.InMatch(o)) { msg = $"{o.Name} is busy with their group."; return false; }
                if (o.Rel(h.Id).Affinity < -0.2f) { msg = $"{o.Name} doesn't want to trade with you."; return false; }
                // they stop what they're doing and turn to you
                _s.Actions.ReleaseNode(o);
                o.Action = new ActionState();
            }
            Current = new TradeSession { Human = h.Id, Other = o.Id, OpenedTick = _s.Tick, Status = Opening(o, h), Version = 1 };
            msg = $"Trading with {o.Name}.";
            return true;
        }

        string Opening(Adventurer o, Adventurer h) => o.Rel(h.Id).Friend ? "Sure, what've you got?" : "Alright, let's trade.";

        Adventurer H => Current != null && _s.ById.TryGetValue(Current.Human, out var a) ? a : null;
        public Adventurer Partner => Current != null && _s.ById.TryGetValue(Current.Other, out var a) ? a : null;

        /// <summary>Items the player can still put in (carried, tradeable, not already offered).</summary>
        public int Offerable(string item)
        {
            var h = H;
            if (h == null || !Tradeable(item)) return 0;
            return h.Inv.Count(item) - Current.Mine.Where(x => x.Id == item).Sum(x => x.Qty);
        }

        bool Tradeable(string item)
        {
            if (item == "coins") return true;
            var d = _s.Db.Item(item);
            return d != null && d.Tradeable && !d.QuestItem;
        }

        public bool Offer(string item, int qty, out string msg)
        {
            msg = null;
            if (Current == null || !Current.Open) { msg = "You're not trading with anyone."; return false; }
            if (!Tradeable(item)) { msg = $"{_s.Db.ItemName(item)} can't be traded."; return false; }
            qty = Math.Min(qty, Offerable(item));
            if (qty <= 0) { msg = "You don't have any more of that."; return false; }
            Add(Current.Mine, item, qty);
            Changed();
            return true;
        }

        public void TakeBack(string item, int qty)
        {
            if (Current == null || !Current.Open) return;
            var st = Current.Mine.FirstOrDefault(x => x.Id == item);
            if (st == null) return;
            st.Qty -= Math.Min(qty, st.Qty);
            if (st.Qty <= 0) Current.Mine.Remove(st);
            Changed();
        }

        public void SetGift(bool gift)
        {
            if (Current == null || !Current.Open || Current.Gift == gift) return;
            Current.Gift = gift;
            Changed();
        }

        static void Add(List<ItemStack> list, string item, int qty)
        {
            var st = list.FirstOrDefault(x => x.Id == item);
            if (st != null) st.Qty += qty; else list.Add(new ItemStack(item, qty));
        }

        /// <summary>Anything changed: both accepts are cleared (no switching items after the other side agreed), and they take another look.</summary>
        void Changed()
        {
            Current.MineAccepted = Current.TheirsAccepted = false;
            Current.ReplyTick = _s.Tick + ReplyDelay;
            Current.Version++;
        }

        public void Accept()
        {
            if (Current == null || !Current.Open || Current.MineAccepted) return;
            if (Current.Mine.Count == 0 && Current.Theirs.Count == 0) { Current.Status = "There's nothing in the trade yet."; Current.Version++; return; }
            Current.MineAccepted = true;
            Current.Version++;
            if (Current.TheirsAccepted) Complete();
            else if (Current.ReplyTick == 0) Current.ReplyTick = _s.Tick + AcceptDelay;
        }

        public void Close(string why)
        {
            if (Current == null || !Current.Open) return;
            Current.Open = false;
            Current.Outcome = why;
            Current.Version++;
            var o = Partner;
            if (o != null && !o.IsHuman) _s.Schedule(o, _s.Tick + 1);   // back to what they were doing
        }

        /// <summary>Every tick: the trade ends if either of you leaves, and the other adventurer answers changes.</summary>
        public void Tick()
        {
            var t = Current;
            if (t == null || !t.Open) return;
            var h = H; var o = Partner;
            if (h == null || o == null || !h.Online) { Close("The trade was cancelled."); return; }
            if (!o.Online || o.World != h.World || o.Location != h.Location) { Close($"{o.Name} is too far away now. Trade cancelled."); return; }
            if (h.Action.Kind == ActionKind.Travel || h.Action.Kind == ActionKind.Fight) { Close("You walked away from the trade."); return; }
            if (_s.Tick - t.OpenedTick > 10 * Simulation.TicksPerMinute) { Close($"{o.Name} got tired of waiting."); return; }
            if (o.IsHuman || t.ReplyTick == 0 || _s.Tick < t.ReplyTick) return;
            t.ReplyTick = 0;
            if (!t.TheirsAccepted && Respond(h, o)) { t.TheirsAccepted = true; t.Version++; }
            if (t.MineAccepted && t.TheirsAccepted) Complete();
        }

        // ---------------- how the other adventurer weighs it ----------------

        /// <summary>How fair they are with you: friends deal at the guide price, strangers keep a margin.</summary>
        float Fairness(Adventurer o, Adventurer h)
        {
            var r = o.Rel(h.Id);
            if (r.Friend) return 1f;
            return Math.Max(0.7f, Math.Min(0.95f, 0.82f + r.Affinity * 0.15f + o.P.Cooperation * 0.05f));
        }

        /// <summary>What an item is worth to them: the guide price if they'd use it, less if they'd only sell it on.</summary>
        int WorthTo(Adventurer o, string item)
        {
            if (item == "coins") return 1;
            int guide = _s.Exchange.Guide(item);
            return _s.Director.Market.UseFor(o, item, out _) != null ? guide : (int)(guide * 0.6f);
        }

        /// <summary>Things in their pack they can do without: not tools, worn-style ammo or food they fight with, nor anything they'd use.</summary>
        IEnumerable<ItemStack> Spare(Adventurer o)
        {
            foreach (var st in o.Inv.Slots.GroupBy(x => x.Id).Select(g => new ItemStack(g.Key, g.Sum(x => x.Qty))))
            {
                if (st.Id == "coins" || !Tradeable(st.Id)) continue;
                var d = _s.Db.Item(st.Id);
                if (d.Category == "tool" || d.ToolType != null) continue;
                if (d.Heal > 0 && o.CombatLevel >= 5) continue;
                if (d.Category == "rune" && o.PreferredStyle == CombatStyle.Magic) continue;
                if (_s.Director.Market.UseFor(o, st.Id, out _) != null) continue;
                yield return st;
            }
        }

        /// <summary>They set their side. True when they're happy to accept it as it stands (and it fits in both packs).</summary>
        bool Respond(Adventurer h, Adventurer o)
        {
            var t = Current;
            if (!Propose(h, o)) return false;
            if (!Fits(o.Inv, t.Theirs, t.Mine)) { t.Status = "My pack's full, I can't take all that. Try less?"; return false; }
            if (!Fits(h.Inv, t.Mine, t.Theirs)) { t.Status += " (You'll need more room in your pack.)"; return false; }
            return true;
        }

        static string Coins(long n) => n == 1 ? "1 coin" : $"{n:N0} coins";

        bool Propose(Adventurer h, Adventurer o)
        {
            var t = Current;
            t.Theirs.Clear();
            int carried = o.Inv.Count("coins");
            var goods = t.Mine.Where(x => x.Id != "coins").ToList();
            int coinsIn = t.Mine.Where(x => x.Id == "coins").Sum(x => x.Qty);
            if (t.Mine.Count == 0) { t.Status = "What did you have in mind?"; t.Version++; return false; }
            if (t.Gift)
            {
                t.Status = o.Rel(h.Id).Friend ? "For me? Thanks, friend!" : "That's kind of you. Thanks!";
                t.Version++;
                return true;
            }
            float fair = Fairness(o, h);
            if (goods.Count > 0)
            {
                // they pay coins for what you put in (and give back any coins you added on top)
                long worth = goods.Sum(x => (long)WorthTo(o, x.Id) * x.Qty);
                int pay = (int)Math.Min(int.MaxValue, worth * fair) + coinsIn;
                if (pay <= 0) { t.Status = "That's not worth anything to me."; t.Version++; return false; }
                int give = Math.Min(pay, carried);
                if (give > 0) Add(t.Theirs, "coins", give);
                string what = goods.Count == 1 ? (goods[0].Qty > 1 ? "those" : "that") : "those";
                t.Status = give <= 0 ? "I've no coins on me, sorry."
                         : give < pay ? $"I'd pay {pay:N0}, but {Coins(give)} is all I've got on me."
                         : $"I'll give you {Coins(give)} for {what}.";
                t.Version++;
                return give > 0;
            }
            // only coins in: they sell you things they can spare, at their price
            float markup = 2f - fair;
            long budget = coinsIn;
            foreach (var st in Spare(o).OrderByDescending(x => _s.Exchange.Guide(x.Id)))
            {
                int each = Math.Max(1, (int)Math.Ceiling(_s.Exchange.Guide(st.Id) * markup));
                int n = (int)Math.Min(st.Qty, budget / each);
                if (n <= 0) continue;
                Add(t.Theirs, st.Id, n);
                budget -= (long)n * each;
            }
            if (t.Theirs.Count == 0)
            {
                t.Status = Spare(o).Any() ? "That's not enough for anything I've got." : "I don't have anything spare to sell you.";
                t.Version++;
                return false;
            }
            // the coins you put in that their side doesn't cover: they won't pocket them, you take them back
            t.Status = budget > 0 ? $"That's what I can spare for {Coins(coinsIn - budget)}. Take back the other {Coins(budget)}."
                                  : "Here's what I can spare for that.";
            t.Version++;
            return budget <= 0;
        }

        // ---------------- the swap ----------------
        void Complete()
        {
            var t = Current; var h = H; var o = Partner;
            if (h == null || o == null) { Close("The trade was cancelled."); return; }
            // everything still there?
            foreach (var x in t.Mine) if (h.Inv.Count(x.Id) < x.Qty) { Fail("You no longer have everything you offered."); return; }
            foreach (var x in t.Theirs) if (o.Inv.Count(x.Id) < x.Qty) { Fail($"{o.Name} no longer has everything they offered."); return; }
            // room on both sides (tried on copies first, so a failed trade changes nothing)
            if (!Fits(h.Inv, t.Mine, t.Theirs)) { Fail("You don't have room in your pack for that."); return; }
            if (!Fits(o.Inv, t.Theirs, t.Mine)) { Fail($"{o.Name} doesn't have room in their pack."); return; }
            foreach (var x in t.Mine) { h.Inv.Remove(x.Id, x.Qty); o.Inv.Add(_s.Db, x.Id, x.Qty); }
            foreach (var x in t.Theirs) { o.Inv.Remove(x.Id, x.Qty); h.Inv.Add(_s.Db, x.Id, x.Qty); }
            string gave = Describe(t.Mine), got = Describe(t.Theirs);
            h.Log(_s.Tick, $"Traded with {o.Name}: gave {gave}, got {got}");
            o.Log(_s.Tick, $"Traded with {h.Name}: gave {got}, got {gave}");
            _s.Social.Interact(h, o, t.Gift ? 0.08f : 0.03f, t.Gift ? "got a gift" : "traded");
            t.Status = t.Gift ? "Thanks again!" : "Pleasure doing business!";
            Close(t.Theirs.Count == 0 ? $"You gave {o.Name} {gave}." : $"Trade done: you gave {gave} and got {got}.");
        }

        void Fail(string why)
        {
            Current.MineAccepted = Current.TheirsAccepted = false;
            Current.Status = why;
            Current.ReplyTick = 0;   // the reason stays up until something changes
            Current.Version++;
        }

        bool Fits(Inventory inv, List<ItemStack> outgoing, List<ItemStack> incoming)
        {
            var copy = new Inventory { Capacity = inv.Capacity, StackAll = inv.StackAll, Slots = inv.Slots.Select(x => new ItemStack(x.Id, x.Qty)).ToList() };
            foreach (var x in outgoing) copy.Remove(x.Id, x.Qty);
            foreach (var x in incoming) if (copy.Add(_s.Db, x.Id, x.Qty) < x.Qty) return false;
            return true;
        }

        string Describe(List<ItemStack> list) =>
            list.Count == 0 ? "nothing" : string.Join(", ", list.Select(x => x.Id == "coins" ? Coins(x.Qty) : x.Qty > 1 ? $"{_s.Db.ItemName(x.Id)} x{x.Qty:N0}" : _s.Db.ItemName(x.Id)));
    }
}
