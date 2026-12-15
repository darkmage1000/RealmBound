using System;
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

        public bool IsGateOpen(string gate) => _s.State.OpenGates.Contains($"{H.World}:{gate}");

        public void SetGateOpen(string gate, bool open)
        {
            string key = $"{H.World}:{gate}";
            if (open) _s.State.OpenGates.Add(key);
            else _s.State.OpenGates.Remove(key);
        }

        public bool StartGather(string loc, string node, int idx)
        {
            var nd = Db.Nodes[node];
            H.Location = loc;
            if (!_s.Actions.CanGather(H, nd, out var why)) { Message = why; return false; }
            if (!_s.NodeAvailable(H.World, loc, node, idx)) { Message = nd.Model == "rock" ? "There is no ore currently available in this rock." : nd.Skill == "woodcutting" ? "That tree has been cut down. It will grow back soon." : "Nothing to gather here right now."; return false; }
            Begin(new ActionState { Kind = ActionKind.Gather, Location = loc, Target = node, NodeIndex = idx, ActivityId = $"gather:{node}@{loc}" });
            _s.JoinNode(H);
            Message = GameRules.StartGatherText(nd);
            var rivals = nd.HasStock ? _s.OthersAt(H.World, loc, node, idx, H.Id) : null;
            if (rivals != null && rivals.Count > 0) Message += $" You're sharing it with {GameRules.Names(rivals)}: whoever {GameRules.WorksWord(nd)} faster gets more.";
            return true;
        }

        public void SelectCombatStyle(CombatStyle style)
        {
            switch (style)
            {
                case CombatStyle.None: H.SelectedStyle = null; return;
                case CombatStyle.Magic:
                    if (H.AutoSpell == null || !Db.Spells.ContainsKey(H.AutoSpell))
                        H.AutoSpell = (GameRules.BestSpell(Db, H, true) ?? Db.SpellList.FirstOrDefault(s => s.Level <= H.Skills.Level(SkillIds.Magic)))?.Id;
                    break;
                case CombatStyle.Melee:
                case CombatStyle.Ranged: break;
                default: return;
            }
            H.SelectedStyle = style;
        }

        public void SelectMeleeTraining(string skill)
        {
            if (skill != SkillIds.Attack && skill != SkillIds.Strength && skill != SkillIds.Defense) return;
            H.SelectedStyle = CombatStyle.Melee;
            H.TrainingFocus = skill;
        }

        public bool SelectSpell(string id)
        {
            if (id == null || !Db.Spells.TryGetValue(id, out var spell)) { Message = "Unknown spell."; return false; }
            if (H.Skills.Level(SkillIds.Magic) < spell.Level) { Message = $"{spell.Name} requires Magic level {spell.Level}."; return false; }
            H.AutoSpell = id;
            H.SelectedStyle = CombatStyle.Magic;
            return true;
        }

        /// <summary>Go down into a delve entrance's dungeon: a new floor of rooms is generated for you.</summary>
        public bool EnterDelve(string loc, string node)
        {
            if (!Db.Nodes.TryGetValue(node ?? "", out var n) || !Delving.IsDungeon(n)) { Message = "That isn't a dungeon."; return false; }
            if (H.Delve != null && !H.Delve.Complete) { Message = "You're already in a dungeon."; return false; }
            if (H.Voyage != null) { Message = "Dock your boat first."; return false; }
            if (Busy) Stop();
            H.Location = loc;
            H.Delve = null;
            var run = Delving.Enter(_s, H, n, loc, out Message);
            if (run == null) return false;
            var mg = Minigames.Of(Db, n);
            var dd = Delving.Def(Db, run);
            string first = Message;   // anything the first room said (a trap, its description)
            Message = mg != null ? $"You step into {mg.Name}: {run.Rooms} waves. Beat every monster in a wave to bring on the next."
                    : dd != null ? (dd.OuterOf != null ? $"Too green for the deep halls, you keep to the outer passages: {dd.Name}. {dd.Intro}" : $"You descend into {dd.Name}. {dd.Intro}") + (string.IsNullOrEmpty(first) ? "" : " " + first)
                                 : $"You descend into the {n.Name.ToLower()}: {run.Rooms - 1} rooms and a boss. Clear each room to open the next door."
                                   + (Delving.Designed(Db, n) != null ? " (Only the outer passages: the deeper halls want a stronger fighter.)" : "");
            return true;
        }

        /// <summary>You walked into another room of a designed floor (the client reports it): traps spring, empty rooms clear.</summary>
        public bool EnterDelveRoom(int room)
        {
            if (H.Delve == null || H.Delve.Dungeon == null || room == H.Delve.Current) return false;
            bool ok = Delving.EnterRoom(_s, H, H.Delve, room, out var msg);
            Message = msg;
            return ok;
        }

        /// <summary>Pull a lever by a dungeon's lever door.</summary>
        public bool PullLever(int room, int lever)
        {
            if (H.Delve == null) { Message = "There's no lever here."; return false; }
            bool ok = Delving.PullLever(_s, H, H.Delve, room, lever, out var msg);
            Message = msg;
            return ok;
        }

        /// <summary>Climb back out (finished or not). Delving XP from cleared rooms is kept.</summary>
        public bool LeaveDelve()
        {
            if (H.Delve == null) return false;
            if (Busy) Stop();
            Message = H.Delve.Complete ? "You climb back up to the surface." : "You leave the dungeon before the boss. The rooms you cleared still count.";
            H.Location = H.Delve.Location;
            H.Delve = null;
            return true;
        }

        /// <summary>Push off in your boat and sail a voyage's buoy course yourself.</summary>
        public bool StartVoyage(string loc, string node)
        {
            if (!Db.Nodes.TryGetValue(node ?? "", out var n)) { Message = "You can't sail a course there."; return false; }
            if (H.Delve != null) { Message = "Not from inside a dungeon."; return false; }
            if (Busy) Stop();
            H.Location = loc;
            var v = Sailing.Start(_s, H, n, loc, out Message);
            if (v == null) return false;
            Message = $"You push off in your {GameRules.CarriedTool(Db, H, n.ToolType).Name.ToLower()}. Sail through the {v.Buoys} buoys in order.";
            return true;
        }

        public bool PassBuoy(int index)
        {
            bool ok = Sailing.PassBuoy(_s, H, index, out _, out var msg);
            if (msg != null) Message = msg;
            return ok;
        }

        /// <summary>The boat ran onto a rock (the client detects the collision; the rules decide the damage).</summary>
        public bool HitRock()
        {
            bool ok = Sailing.HitRock(_s, H, out _, out var msg);
            if (msg != null) Message = msg;
            return ok;
        }

        /// <summary>The boat sailed over flotsam (the client spots it; the rules decide what it was).</summary>
        public bool Salvage()
        {
            bool ok = Sailing.Salvage(_s, H, out var msg);
            if (msg != null) Message = msg;
            return ok;
        }

        public bool Dock()
        {
            if (H.Voyage == null) return false;
            var v = H.Voyage;
            H.Location = v.Location;
            H.Voyage = null;
            Message = v.Laps > 0 ? $"You come ashore after {v.Laps} lap{(v.Laps == 1 ? "" : "s")} ({v.XpEarned:N0} Sailing XP)." : "You come ashore.";
            return true;
        }

        public bool StartFight(string loc, string monster, int idx)
        {
            if (H.Delve != null && H.Delve.Location == loc && idx >= 0 && idx < H.Delve.Foes.Count && H.Delve.Foes[idx].Monster == monster)
            {
                var run = H.Delve;
                var foe = run.Foes[idx];
                if (foe.Dead) { Message = "It's already dead."; return false; }
                if (run.Dungeon != null)
                {
                    if (foe.Room != run.Current && !Delving.EnterRoom(_s, H, run, foe.Room, out Message)) return false;   // walked in without the client noticing
                }
                else if (foe.Room != run.Room) { Message = "Clear the room you're in first."; return false; }
                if (!GameRules.CombatReady(Db, H, out _, out _, out Message)) return false;
                H.Location = loc;
                Begin(new ActionState { Kind = ActionKind.Fight, Location = loc, Target = monster, NodeIndex = idx, Count = 1, NextAttackTick = _s.Tick + 1, MonsterNextAttackTick = _s.Tick + 2,
                                        ActivityId = $"gather:{run.Node}@{loc}", DelveNode = run.Node });
                return true;
            }
            if (Db.Locations.ContainsKey(loc) && (!GameRules.LocationAccessible(Db, H, loc) || !GameRules.HasKey(Db, H, loc)))
            { Message = GameRules.LockedReason(Db, H, loc); return false; }
            H.Location = loc;
            var mi = _s.Monster(H.World, loc, monster, idx);
            if (mi.RespawnTick > _s.Tick) { Message = "It's already dead."; return false; }
            if (Raids.IsLair(Db, loc) && !Raids.PartyReady(_s, H, loc, out var notReady)) { Message = notReady; return false; }
            if (mi.EngagedBy >= 0 && mi.EngagedBy != H.Id && _s.ById.TryGetValue(mi.EngagedBy, out var other) && other.Online && other.World == H.World && other.Action.Kind == ActionKind.Fight && other.Action.NodeIndex == idx && other.Action.Target == monster
                && !Raids.FightTogether(_s, H, other, loc))
            { Message = $"{other.Name} is already fighting that."; return false; }
            if (Db.Monsters.TryGetValue(monster, out var md) && !GameRules.CanFight(Db, H, md)) { Message = $"You need Slaying {md.SlayLevel} to fight {md.Name}."; return false; }
            if (!GameRules.CombatReady(Db, H, out _, out _, out Message)) return false;
            if (mi.EngagedBy < 0 || !Raids.SharesFights(_s, H, loc)) mi.EngagedBy = H.Id;
            Begin(new ActionState { Kind = ActionKind.Fight, Location = loc, Target = monster, NodeIndex = idx, Count = 1, NextAttackTick = _s.Tick + 1, MonsterNextAttackTick = _s.Tick + 2, ActivityId = $"combat:{monster}@{loc}" });
            return true;
        }

        // ---------------- trading face to face ----------------
        /// <summary>The trade you have open (or the one that just ended, so its outcome can be shown).</summary>
        public RealmBound.Core.Economy.TradeSession Trade => _s.Trade.Current;
        public Adventurer TradePartner => _s.Trade.Partner;

        public bool RequestTrade(int id)
        {
            if (!_s.ById.TryGetValue(id, out var o)) { Message = "They're gone."; return false; }
            if (Busy && H.Action.Kind != ActionKind.Socialize) Stop();   // you stop what you're doing to trade
            bool ok = _s.Trade.Request(H, o, out Message);
            return ok;
        }

        public int TradeOfferable(string item) => _s.Trade.Offerable(item);
        public bool TradeOffer(string item, int qty) => _s.Trade.Offer(item, qty, out Message);
        public void TradeTakeBack(string item, int qty) => _s.Trade.TakeBack(item, qty);
        public void TradeGift(bool gift) => _s.Trade.SetGift(gift);
        public void TradeAccept() => _s.Trade.Accept();
        public void TradeClose() => _s.Trade.Close("You closed the trade.");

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
            _s.State.EconomyToday.ItemsConsumed++; _s.Ledger.Used(item, 1);
            H.Hitpoints = System.Math.Min(H.MaxHp, H.Hitpoints + d.Heal);
            if (H.Action.Kind == ActionKind.Fight) H.Action.NextAttackTick = System.Math.Max(H.Action.NextAttackTick, _s.Tick + 2);
            Message = $"You eat the {d.Name.ToLower()}. It heals some health.";
            return true;
        }

        public bool Drink(string item)
        {
            var d = Db.Item(item);
            if (GameRules.IsCompanion(d))
            {
                if (!H.Inv.Has(item)) return false;
                if (!GameRules.MeetsReqs(H, d.EquipReqs)) { Message = $"You need {GameRules.CompanionSkill(d)} level {GameRules.CompanionSkillLevel(d)} to use that."; return false; }
                GameRules.Drink(_s, H, item);
                Message = GameRules.IsThrall(d) ? $"A {d.Companion} thrall rises to fight beside you for {d.CompanionMinutes} minutes."
                                                : $"Your {d.Companion} familiar appears and will fight beside you for {d.CompanionMinutes} minutes.";
                return true;
            }
            if (!GameRules.Drink(_s, H, item)) { Message = "You can't drink that."; return false; }
            Message = $"You drink the {d.Name.ToLower()}: " + string.Join(", ", H.Boosts.Select(kv => $"{Db.Skills[kv.Key].Name} +{kv.Value}")) + $" for {d.BoostMinutes} minutes.";
            return true;
        }

        public bool TogglePrayer(string id)
        {
            bool on = !H.ActivePrayers.Contains(id);
            GameRules.DrainPrayer(Db, H, _s.Tick);
            if (!GameRules.SetPrayer(Db, H, id, on, out var why)) { Message = why; return false; }
            H.PrayerTick = _s.Tick;
            Message = on ? $"You activate {Db.Prayers[id].Name}." : $"{Db.Prayers[id].Name} deactivated.";
            return true;
        }

        public bool PrayAtAltar(string loc)
        {
            if (!GameRules.HasStation(Db, H, loc, "altar")) { Message = "There's no altar here."; return false; }
            H.Location = loc;
            GameRules.RechargePrayer(H);
            Message = "You pray at the altar. Your prayer points are fully restored.";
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
            if (q == 0) { Message = "There's nothing to drop."; return; }
            if (item == "coins") _s.CoinsDestroyed(q, "dropped");
            else _s.State.EconomyToday.ItemsDestroyed += q;
            Message = $"Dropped {Db.ItemName(item)} ×{q:N0}.";
        }

        public bool Deposit(string item, int qty) => _s.Actions.Deposit(H, item, qty);

        /// <summary>A ghost at a waystone comes back to life there; the grave is left behind.</summary>
        public bool ReviveHere() { bool ok = _s.Actions.ReviveAtWaystone(H, out var m); Message = m; return ok; }

        /// <summary>A ghost at their grave pays the gravedigger, takes back their things and lives again right here.</summary>
        public bool RecoverGrave() { bool ok = _s.Actions.RecoverGrave(H, out var m); Message = m; return ok; }
        public bool Withdraw(string item, int qty) => _s.Actions.Withdraw(H, item, qty);
        public void DepositAll() { foreach (var s in H.Inv.Slots.ToList()) _s.Actions.Deposit(H, s.Id, s.Qty); }

        public bool TakeSlayingTask(string loc)
        {
            H.Location = loc;
            bool ok = _s.Actions.TakeSlayingTask(H, out var m);
            Message = m;
            return ok;
        }

        /// <summary>Buy a deed at Hearthfield Lots (called by the client when the player is at the plots).</summary>
        public bool BuyHouse()
        {
            H.Location = GameRules.HouseLocation;
            bool ok = _s.Actions.BuyHouse(H, out var m);
            Message = m;
            return ok;
        }

        public bool TakeSupplies(string npc)
        {
            bool ok = _s.Actions.TakeSupplies(H, npc, out var m);
            Message = m;
            return ok;
        }

        public bool TakeFerry(string loc)
        {
            H.Location = loc;
            bool ok = _s.Actions.TakeFerry(H, out var m);
            Message = m;
            return ok;
        }

        public bool Teleport(string to)
        {
            bool ok = _s.Actions.Teleport(H, to, out var m);
            Message = m;
            return ok;
        }

        public int Buy(string shop, string item, int qty) { H.Location = Db.Shops[shop].Location; int n = _s.Shops.Buy(H, shop, item, qty, out var m); Message = m; return n; }
        public int Sell(string shop, string item, int qty)
        {
            H.Location = Db.Shops[shop].Location;
            long before = H.CoinsEarned;
            int sold = _s.Shops.Sell(H, shop, item, qty);
            long paid = H.CoinsEarned - before;
            Message = sold > 0 ? $"Sold {Db.ItemName(item)} ×{sold:N0} for {paid:N0} {(paid == 1 ? "coin" : "coins")}."
                : !_s.Shops.WillBuy(Db.Shops[shop], item) ? (_s.Shops.IsCrafted(item) ? "This shop doesn't buy that item." : "Shops only buy crafted goods. Sell raw materials and loot on the Tradehall, or work them into something.")
                : !_s.Shops.WillPay(Db.Shops[shop], item) ? "The shopkeeper won't pay anything for that. Someone at the Tradehall might." : "There's nothing to sell.";
            return sold;
        }

        public MarketOrder PlaceOrder(string item, bool buy, int qty, int price)
        {
            if (!_s.Exchange.AtExchange(H)) H.Location = Db.NearestExchange(H.Location);
            var o = _s.Exchange.Place(H, item, buy, qty, price, out var m);
            Message = o == null ? m : o.Remaining == 0 ? "Your offer was completed instantly." : "Offer placed. It will fill when someone trades at your price.";
            return o;
        }

        /// <summary>
        /// "Go to X" steps (no one to talk to there) complete the moment the player walks in. Returns what happens
        /// (the step's lines and the next instruction), or null when nothing did.
        /// </summary>
        public string ArriveForQuests()
        {
            if (H.Location == null) return null;
            foreach (var q in H.Quests.Where(kv => !kv.Value.Completed).Select(kv => kv.Key).ToList())
            {
                var st = _s.Quests.CurrentStep(H, q);
                if (st == null || st.Npc != null || (st.Kind != QuestStepKind.Visit && st.Kind != QuestStepKind.Talk)) continue;
                if (_s.Quests.StepLocation(H, q) != H.Location || st.Wear != null && !GameRules.Wearing(H, st.Wear)) continue;
                if (!_s.Quests.Interact(H, q, out _)) continue;
                var def = Db.Quests[q];
                var next = _s.Quests.CurrentStep(H, q);
                var said = st.Dialogue != null && st.Dialogue.Count > 0 ? string.Join(" ", st.Dialogue) + " " : "";
                return $"{def.Name}: {said}" + (H.QuestDone(q) ? "Quest complete!" : next != null ? "Next: " + next.Journal : "");
            }
            return null;
        }

        public bool QuestInteract(string quest, string loc)
        {
            H.Location = loc;
            bool ok = _s.Quests.Interact(H, quest, out var m);
            Message = m;
            return ok;
        }

        public void Say(Model.ChatChannel ch, string text, int to = -1) => _s.Chat.HumanSays(ch, text, to);
        /// <summary>Whether this line should wait for the chat model's reading before anyone answers.</summary>
        public bool NeedsReading(Model.ChatChannel ch, string text, int to = -1) => _s.Chat.NeedsReading(ch, text, to);
        /// <summary>Post the line now; answers come when <see cref="SayMeant"/> is called with the model's reading.</summary>
        public bool Post(Model.ChatChannel ch, string text, int to = -1) => _s.Chat.HumanPosts(ch, text, to);
        /// <summary>Answer a posted line, using the model's reading of it if it passes the check (null: as written).</summary>
        public void SayMeant(Model.ChatChannel ch, string text, int to, string meaning) => _s.Chat.HumanMeans(ch, text, to, _s.Chat.AcceptMeaning(text, meaning));

        // ---------------- parties, clans, PvP, minigames ----------------
        Adventurer ById(int id) => _s.ById.TryGetValue(id, out var a) ? a : null;
        public Party Party => _s.Groups.PartyOf(H);
        public Clan Clan => _s.Groups.ClanOf(H);
        /// <summary>Coins toward the next stage of your clan's hall (pack first, then bank).</summary>
        public bool DonateToClanHall(long coins) { bool ok = _s.Groups.DonateCoins(H, coins, out var m); Message = m; return ok; }
        /// <summary>Give the builders whatever they still need from your pack and bank.</summary>
        public bool GiveClanHallMaterials() { bool ok = _s.Groups.DonateMaterials(H, fromBank: true, out var m) > 0; Message = m; return ok; }
        /// <summary>Rest by your clan hall's fire (you must be at the Banner Halls).</summary>
        public bool RestInClanHall() { bool ok = _s.Groups.RestInHall(H, out var m); Message = m; return ok; }
        // ---- utility spells ----
        /// <summary>
        /// Cast a teleport (you arrive at once) or an alchemy spell on an item in your pack (count: how many to turn into coins).
        /// Superheating and the like are magic recipes: StartCraft.
        /// </summary>
        public bool Cast(string spellId, string item = null, int count = 1)
        {
            if (!Db.UtilitySpells.TryGetValue(spellId ?? "", out var s)) { Message = "There's no such spell."; return false; }
            if (!GameRules.CanCast(Db, H, s, item, out var why)) { Message = why; return false; }
            if (s.Kind == "teleport")
            {
                _s.Actions.ReleaseNode(H);
                H.Action = new ActionState();
                bool ok = _s.Actions.CastOnce(H, s, null, out var m);
                Message = m;
                return ok;
            }
            Begin(new ActionState { Kind = ActionKind.Cast, Location = H.Location, Target = spellId, Item = item, Count = Math.Max(1, count), ActivityId = "cast:" + spellId });
            Message = $"Casting {s.Name} on your {Db.ItemName(item)}.";
            return true;
        }

        // ---- friends ----
        /// <summary>Add an adventurer to your friends list by typing their name (any case). Only real adventurers of this realm.</summary>
        public bool AddFriendByName(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) { Message = "Type the name of the adventurer you want to add."; return false; }
            var a = _s.State.Adventurers.FirstOrDefault(x => !x.IsHuman && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            if (a == null) { Message = $"Nobody in this realm is called {name}."; return false; }
            if (H.Rel(a.Id).Friend) { Message = $"{a.Name} is already on your friends list."; return false; }
            _s.Social.AddFriend(H, a);
            Message = $"{a.Name} added to your friends list.";
            return true;
        }

        /// <summary>Adventurers whose names start with (or contain) what you've typed so far, for the friends box.</summary>
        public List<Adventurer> FindByName(string part, int max = 6)
        {
            part = (part ?? "").Trim();
            if (part.Length < 2) return new List<Adventurer>();
            return _s.State.Adventurers.Where(x => !x.IsHuman && x.Name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(x => x.Name.StartsWith(part, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenByDescending(x => x.Online).ThenBy(x => x.Name)
                .Take(max).ToList();
        }

        // ---- Banner Clash ----
        /// <summary>Queue for Banner Clash (you must be at the field).</summary>
        public bool JoinClash() { bool ok = _s.Clash.Join(H, out var m); Message = m; return ok; }
        public bool LeaveClash() { bool ok = _s.Clash.Leave(H, out var m); Message = m; return ok; }
        /// <summary>Where you stand in a match: 0 away from the banners, 1 at the enemy banner (raiding), 2 at your own (guarding).</summary>
        public void ClashStance(int stance) => _s.Clash.SetStance(H, stance);
        /// <summary>Go for one foe in a match (an adventurer id), or -1 to fight whoever is nearest (or hit the banner).</summary>
        public bool ClashTarget(int foe) { bool ok = _s.Clash.SetTarget(H, foe, out var m); Message = m; return ok; }
        public ClashMatch ClashMatch => _s.Clash.Recent(H);
        public bool ClashQueued => _s.Clash.Queued(H);
        public bool InviteToParty(int who) { bool ok = _s.Groups.Invite(H, ById(who), "", out var m); Message = m; return ok; }
        public bool AcceptPartyInvite(int party) { bool ok = _s.Groups.AcceptInvite(H, party, out var m); Message = m; return ok; }
        public void DeclineInvites() { _s.Groups.DeclineInvites(H); Message = "Invitations declined."; }
        public void LeaveParty() { if (H.PartyId == 0) { Message = "You aren't in a party."; return; } _s.Groups.Leave(H, "left"); Message = "You left the party."; }
        public bool KickFromParty(int who) { bool ok = _s.Groups.Kick(H, ById(who), out var m); Message = m; return ok; }
        public bool FoundClan(string name) { bool ok = _s.Groups.FoundClan(H, name, out _, out var m); Message = m; return ok; }
        public bool JoinClan(int clan) { bool ok = _s.Groups.RequestJoin(H, _s.Groups.ClanById(clan), out var m); Message = m; return ok; }
        public bool AcceptClanInvite(int clan) { bool ok = _s.Groups.AcceptClanInvite(H, clan, out var m); Message = m; return ok; }
        public void LeaveClan() { if (H.ClanId == 0) { Message = "You aren't in a clan."; return; } var c = Clan; _s.Groups.LeaveClan(H, "left"); Message = $"You left {c?.Name}."; }
        public bool InviteToClan(int who) { bool ok = _s.Groups.InviteToClan(H, ById(who), out var m); Message = m; return ok; }
        public bool SetClanRank(int who, ClanRank rank) { bool ok = _s.Groups.SetRank(H, ById(who), rank, out var m); Message = m; return ok; }

        /// <summary>Attack another adventurer (lawless zones only).</summary>
        public bool AttackPlayer(int who)
        {
            if (Busy) Stop();
            bool ok = Pvp.Attack(_s, H, ById(who), out var m);
            Message = ok ? $"You attack {ById(who)?.Name}!" : m;
            return ok;
        }

        public int MinigamePoints(string id) => Minigames.Points(H, id);
        public bool BuyMinigameReward(string id, int index) { bool ok = Minigames.Buy(_s, H, Db.Minigames.TryGetValue(id ?? "", out var mg) ? mg : null, index, out var m); Message = m; return ok; }
    }
}
