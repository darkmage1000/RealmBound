using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Everything the human player can do, expressed through the same rules the AI uses.
    /// The client calls these; nothing here trusts the client beyond "the player is standing here".
    /// </summary>
    public class HumanInterface
    {
        readonly Simulation _s;
        public HumanInterface(Simulation s) { _s = s; }
        Adventurer H => _s.Human;
        ContentDb Db => _s.Db;
        public string Message;   // last feedback line for the UI

        void Begin(ActionState a)
        {
            _s.Actions.ReleaseNode(H);
            a.HumanDriven = true;
            a.StartTick = _s.Tick;
            H.Action = a;
            H.NextWakeTick = _s.Tick + 1;
        }

        public void Stop()
        {
            if (H == null) return;
            _s.Actions.ReleaseNode(H);
            H.Action = new ActionState();
        }

        public bool Busy => H != null && H.Action.Kind != ActionKind.None;

        public bool StartGather(string loc, string node, int idx)
        {
            var nd = Db.Nodes[node];
            H.Location = loc;
            if (!_s.Actions.CanGather(H, nd, out var why)) { Message = why; return false; }
            if (!_s.NodeAvailable(H.World, loc, node, idx)) { Message = nd.Model == "rock" ? "There is no ore currently available in this rock." : "Nothing to gather here right now."; return false; }
            Begin(new ActionState { Kind = ActionKind.Gather, Location = loc, Target = node, NodeIndex = idx, ActivityId = $"gather:{node}@{loc}" });
            _s.NodeUsers[Simulation.NodeKey(H.World, loc, node, idx)] = H.Id;
            Message = nd.Skill == "mining" ? "You swing your pickaxe at the rock." : nd.Skill == "woodcutting" ? "You swing your axe at the tree." : "You attempt to catch a fish.";
            return true;
        }

        public bool StartFight(string loc, string monster, int idx)
        {
            H.Location = loc;
            var mi = _s.Monster(H.World, loc, monster, idx);
            if (mi.RespawnTick > _s.Tick) { Message = "It's already dead."; return false; }
            if (mi.EngagedBy >= 0 && mi.EngagedBy != H.Id && _s.ById.TryGetValue(mi.EngagedBy, out var other) && other.Online && other.World == H.World && other.Action.Kind == ActionKind.Fight && other.Action.NodeIndex == idx && other.Action.Target == monster)
            { Message = $"{other.Name} is already fighting that."; return false; }
            var style = GameRules.StyleOf(Db, H);
            if (style == CombatStyle.Ranged && !GameRules.CanUseRanged(Db, H)) { Message = "You have no suitable ammunition equipped."; return false; }
            if (style == CombatStyle.Magic && GameRules.BestSpell(Db, H, true) == null) { Message = "You don't have the runes to cast a spell."; return false; }
            mi.EngagedBy = H.Id;
            Begin(new ActionState { Kind = ActionKind.Fight, Location = loc, Target = monster, NodeIndex = idx, Count = 1, NextAttackTick = _s.Tick + 1, MonsterNextAttackTick = _s.Tick + 2, ActivityId = $"combat:{monster}@{loc}" });
            return true;
        }

        /// <summary>Recipes the player could make here (at this station, or anywhere for tool-only recipes).</summary>
        public List<RecipeDef> RecipesAt(string station, string usingItem = null)
        {
            return Db.Recipes.Values.Where(r => (station == null ? r.Station == "none" : r.Station == station)
                                               && (usingItem == null || r.Inputs.Any(i => i.Item == usingItem)))
                .OrderBy(r => r.Skill).ThenBy(r => r.Level).ToList();
        }

        public bool StartCraft(string recipe, int count, string loc)
        {
            var rc = Db.Recipes[recipe];
            H.Location = loc ?? H.Location;
            if (!_s.Actions.CanCraft(H, rc, out var why)) { Message = why; return false; }
            Begin(new ActionState { Kind = ActionKind.Craft, Location = H.Location, Target = recipe, Count = count, ActivityId = "craft:" + recipe });
            return true;
        }

        public bool Eat(string item)
        {
            var d = Db.Item(item);
            if (d == null || d.Heal <= 0 || !H.Inv.Has(item)) return false;
            if (H.Hitpoints >= H.MaxHp) { Message = "You're already at full health."; }
            H.Inv.Remove(item, 1);
            _s.State.EconomyToday.ItemsConsumed++;
            H.Hitpoints = System.Math.Min(H.MaxHp, H.Hitpoints + d.Heal);
            if (H.Action.Kind == ActionKind.Fight) H.Action.NextAttackTick = System.Math.Max(H.Action.NextAttackTick, _s.Tick + 2);
            Message = $"You eat the {d.Name.ToLower()}. It heals some health.";
            return true;
        }

        public bool Equip(string item)
        {
            var d = Db.Item(item);
            if (d == null || d.Slot == EquipSlot.None) return false;
            if (!GameRules.MeetsReqs(H, d.EquipReqs)) { Message = "You need " + string.Join(", ", d.EquipReqs.Select(r => $"{r.Level} {Db.Skills[r.Skill].Name}")) + " to wear that."; return false; }
            if (!GameRules.Equip(_s, H, item)) { Message = "Not enough inventory space."; return false; }
            return true;
        }

        public bool Unequip(EquipSlot slot)
        {
            if (!GameRules.Unequip(_s, H, slot)) { Message = "Not enough inventory space."; return false; }
            return true;
        }

        public void Drop(string item, int qty)
        {
            int q = H.Inv.Remove(item, qty);
            _s.State.EconomyToday.ItemsDestroyed += q;
            Message = $"You drop the {Db.ItemName(item).ToLower()}.";
        }

        public bool Deposit(string item, int qty) => _s.Actions.Deposit(H, item, qty);
        public bool Withdraw(string item, int qty) => _s.Actions.Withdraw(H, item, qty);
        public void DepositAll() { foreach (var s in H.Inv.Slots.ToList()) _s.Actions.Deposit(H, s.Id, s.Qty); }

        public int Buy(string shop, string item, int qty) { H.Location = Db.Shops[shop].Location; int n = _s.Shops.Buy(H, shop, item, qty, out var m); Message = m; return n; }
        public int Sell(string shop, string item, int qty) { H.Location = Db.Shops[shop].Location; return _s.Shops.Sell(H, shop, item, qty); }

        public MarketOrder PlaceOrder(string item, bool buy, int qty, int price)
        {
            H.Location = Db.ExchangeLocation;
            var o = _s.Exchange.Place(H, item, buy, qty, price, out var m);
            Message = o == null ? m : o.Remaining == 0 ? "Your offer was completed instantly." : "Offer placed. It will fill when someone trades at your price.";
            return o;
        }

        public bool QuestInteract(string quest, string loc)
        {
            H.Location = loc;
            bool ok = _s.Quests.Interact(H, quest, out var m);
            Message = m;
            return ok;
        }

        public void Say(Model.ChatChannel ch, string text, int to = -1) => _s.Chat.HumanSays(ch, text, to);
    }
}
