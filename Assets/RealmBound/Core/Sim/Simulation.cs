using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Economy;
using RealmBound.Core.Model;
using RealmBound.Core.Social;
using RealmBound.Core.Util;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// The authoritative world. Human and AI adventurers act through the same rules here.
    /// Unity only presents this state and forwards the human's intentions.
    /// </summary>
    public class Simulation
    {
        public const float TickSeconds = 0.6f;
        public const int TicksPerMinute = 100;
        public const int TicksPerHour = 6000;
        public const int TicksPerDay = 144000;
        public const float TravelMetersPerTick = 3.4f;

        public readonly ContentDb Db;
        public readonly WorldState State;
        public readonly Rng Rng;
        public readonly Brain Brain;
        public readonly ActionRunner Actions;
        public readonly QuestSystem Quests;
        public readonly Exchange Exchange;
        public readonly Shops Shops;
        public readonly ChatSystem Chat;
        public readonly PopulationDirector Director;
        /// <summary>Validation counters (not saved): production, consumption, spending, order waits.</summary>
        public readonly Diagnostics.EconLedger Ledger = new Diagnostics.EconLedger();
        /// <summary>Diagnostics (not saved): spells the AI cast outside combat, by name (teleports, alchemy, magic recipes).</summary>
        public readonly Dictionary<string, int> AiCasts = new Dictionary<string, int>();
        public readonly RelationshipSystem Social;
        public readonly BondSystem Bonds;
        public readonly NewsSystem News;
        public readonly HumanInterface Player;
        public readonly GroupSystem Groups;
        public readonly ClashSystem Clash;
        /// <summary>Timed contests on each world, and their prize wheels.</summary>
        public readonly RealmEvents Events;
        /// <summary>Face-to-face trades between the player and someone nearby.</summary>
        public readonly TradeSystem Trade;

        public event Action<SimEvent> OnEvent;
        public readonly Dictionary<int, Adventurer> ById = new Dictionary<int, Adventurer>();
        readonly TickHeap _heap = new TickHeap();

        /// <summary>Adventurers the client is rendering: stepped one unit at a time so visuals match.</summary>
        public readonly HashSet<int> Materialized = new HashSet<int>();
        // node occupancy: key "world|loc|node|idx" -> adventurer
        readonly Dictionary<string, List<int>> _nodeUsers = new Dictionary<string, List<int>>();
        readonly Dictionary<string, Dictionary<int, int>> _nodeShares = new Dictionary<string, Dictionary<int, int>>();   // who got how much from each rock since it last refilled
        public long WakeCount;

        public long Tick => State.Tick;
        public Adventurer Human => State.HumanId >= 0 && ById.TryGetValue(State.HumanId, out var h) ? h : null;

        /// <summary>A realm holds up to this many human characters; you play one at a time (the others stay logged out).</summary>
        public const int MaxCharacters = 8;
        public List<Adventurer> Characters => State.Adventurers.Where(a => a.IsHuman).OrderBy(a => a.Id).ToList();

        /// <summary>Switch which of your characters you'll play. Only while logged out; the old one leaves any party.</summary>
        public bool SelectCharacter(int id, out string why)
        {
            why = null;
            if (!ById.TryGetValue(id, out var a) || !a.IsHuman) { why = "That isn't one of your characters."; return false; }
            var cur = Human;
            if (cur == a) return true;
            if (cur != null && cur.Online) { why = "Log out first."; return false; }
            if (cur != null && cur.PartyId > 0) Groups.Leave(cur, "switched character");
            State.HumanId = a.Id;
            return true;
        }

        public Simulation(ContentDb db, WorldState state)
        {
            Db = db; State = state;
            Rng = new Rng(state.RngState != 0 ? state.RngState : (ulong)state.Seed * 2654435761UL + 1);
            foreach (var a in state.Adventurers) ById[a.Id] = a;
            Brain = new Brain(this);
            Actions = new ActionRunner(this);
            Quests = new QuestSystem(this);
            Exchange = new Exchange(this);
            Shops = new Shops(this);
            Chat = new ChatSystem(this);
            Director = new PopulationDirector(this);
            Social = new RelationshipSystem(this);
            Bonds = new BondSystem(this);
            News = new NewsSystem(this);
            Player = new HumanInterface(this);
            Groups = new GroupSystem(this);
            Groups.RefreshHalls();
            Clash = new ClashSystem(this);
            Events = new RealmEvents(this);
            Trade = new TradeSystem(this);
            foreach (var a in state.Adventurers)
            {
                if (a.IsHuman) continue;
                if (a.NextWakeTick < state.Tick) a.NextWakeTick = state.Tick + Rng.Range(1, 50);
                _heap.Push(a.NextWakeTick, a.Id);
            }
            foreach (var a in state.Adventurers)
                if (!a.IsHuman && a.Online && a.Action.Kind == ActionKind.Gather && a.Action.NodeIndex >= 0)
                    JoinNode(a);
            Shops.EnsureStock();
            Director.Refresh();
            if (!state.ArtisansChecked) { Artisans.EnsureShare(this); state.ArtisansChecked = true; }   // a realm from before artisans existed
            if (!state.PvpersChecked) { Pvpers.EnsureShare(this); state.PvpersChecked = true; }
            // the default crowd while you play went from 100 to 200, then to 400: a realm left on an old default gets the new one
            if (state.Settings.CrowdRev < 2)
            {
                if (state.Settings.PrimeTimeCrowd == 200 || (state.Settings.CrowdRev < 1 && state.Settings.PrimeTimeCrowd == 100)) state.Settings.PrimeTimeCrowd = SimSettings.DefaultCrowd;
                state.Settings.CrowdRev = 2;
            }
        }

        public void Publish(SimEvent e)
        {
            e.Tick = e.Tick == 0 ? Tick : e.Tick;
            OnEvent?.Invoke(e);
            Director?.Demand.OnEvent(e);
            Social.OnEvent(e);
            Bonds.OnEvent(e);
            News.OnEvent(e);
            Chat.OnEvent(e);
            Groups.OnEvent(e);
        }

        // ---------------- time ----------------
        public DateTime TimeAt(long tick) => State.EpochUtc.AddSeconds(tick * TickSeconds);
        public DateTime Now => TimeAt(Tick);
        public int Day => (int)(Tick / TicksPerDay);
        public static string Duration(long ticks)
        {
            var s = ticks * TickSeconds;
            if (s < 90) return $"{(int)s}s";
            if (s < 5400) return $"{(int)(s / 60)}m";
            if (s < 172800) return $"{s / 3600:0.#}h";
            return $"{s / 86400:0.#}d";
        }

        // ---------------- main loop ----------------
        public void Schedule(Adventurer a, long tick)
        {
            if (a.IsHuman) return;
            a.NextWakeTick = Math.Max(tick, Tick + 1);
            _heap.Push(a.NextWakeTick, a.Id);
        }

        public void StepTick()
        {
            State.Tick++;
            long t = State.Tick;
            while (_heap.Count > 0 && _heap.PeekTick <= t)
            {
                int id = _heap.Pop(out long at);
                if (!ById.TryGetValue(id, out var a) || a.NextWakeTick != at) continue;
                WakeCount++;
                long next = Brain.Wake(a);
                Schedule(a, next);
            }
            var h = Human;
            if (h != null && h.Online) { Brain.Regen(h); Actions.ExpireGrave(h); Actions.StepHuman(h); }

            Chat.Process();
            Clash.Tick();
            Trade.Tick();
            long p = Diagnostics.Prof.Begin();
            if (t % State.Settings.DirectorIntervalTicks == 0) { Director.Refresh(); Diagnostics.Prof.End("director", p); p = Diagnostics.Prof.Begin(); }
            if (t % TicksPerMinute == 0)
            {
                if (State.Settings.PopulationTarget > 0) WorldFactory.AdmitNewcomers(this);
                Brain.PrimeTime();
                Bonds.Minute();
                Events.Minute();
            }
            if (t % 100 == 0) { Shops.Restock(); Exchange.Housekeeping(); Social.Decay(); Diagnostics.Prof.End("periodic100", p); p = Diagnostics.Prof.Begin(); }
            if (t % 500 == 0) { Chat.Ambient(); Diagnostics.Prof.End("chatAmbient", p); }
            if (t % TicksPerHour == 0) Groups.Hourly();
            if (t % TicksPerDay == 0) RollDay();
        }

        public void AdvanceTicks(long ticks)
        {
            for (long i = 0; i < ticks; i++) StepTick();
            State.RngState = Rng.State;
        }

        /// <summary>Elapsed-time catch-up when the game was closed. Same rules, no rendering.</summary>
        public long CatchUp(TimeSpan elapsed, Action<float> progress = null)
        {
            if (!State.Settings.OfflineProgression) return 0;
            double hours = Math.Min(elapsed.TotalHours * State.Settings.OfflineSpeed, State.Settings.MaxCatchUpHours);
            long ticks = (long)(hours * TicksPerHour);
            var h = Human;
            bool wasOnline = h != null && h.Online;
            if (h != null) h.Online = false;
            long chunk = Math.Max(1, ticks / 100);
            for (long done = 0; done < ticks; done += chunk)
            {
                AdvanceTicks(Math.Min(chunk, ticks - done));
                progress?.Invoke((float)done / Math.Max(1, ticks));
            }
            if (h != null) h.Online = wasOnline;
            return ticks;
        }

        void RollDay()
        {
            Exchange.RollDay();
            News.Daily();
            var e = State.EconomyToday;
            e.Day = Day - 1;
            e.CoinsTotal = State.Adventurers.Sum(x => x.Coins) + State.Orders.Where(o => o.Buy).Sum(o => (long)o.Remaining * o.Price);
            State.EconomyHistory.Add(e);
            if (State.EconomyHistory.Count > 400) State.EconomyHistory.RemoveAt(0);
            State.EconomyToday = new EconomyDay { Day = Day };
        }

        // ---------------- item flow with economic accounting ----------------
        public int Give(Adventurer a, string item, int qty, bool toBank = false)
        {
            if (qty <= 0) return 0;
            int added = toBank ? a.Bank.Add(Db, item, qty) : a.Inv.Add(Db, item, qty);
            if (added < qty && !toBank) added += a.Bank.Add(Db, item, qty - added); // overflow lands in bank only via proper channels
            if (item != "coins" && a.CollectionLog.Add(item) && !a.IsHuman) { }
            return added;
        }

        public void CoinsCreated(long n, string source)
        {
            var d = State.EconomyToday; d.CoinsCreated += n;
            d.CoinSources ??= new Dictionary<string, long>();
            d.CoinSources[source] = (d.CoinSources.TryGetValue(source, out var v) ? v : 0) + n;
        }
        public void CoinsDestroyed(long n, string sink)
        {
            var d = State.EconomyToday; d.CoinsDestroyed += n;
            d.CoinSinks ??= new Dictionary<string, long>();
            d.CoinSinks[sink] = (d.CoinSinks.TryGetValue(sink, out var v) ? v : 0) + n;
        }

        /// <summary>Takes coins from inventory first, then bank (bank only when at a bank or exchange).</summary>
        public bool PayCoins(Adventurer a, long amount, bool allowBank)
        {
            if (amount <= 0) return true;
            long inv = a.Inv.Count("coins");
            long bank = allowBank ? a.Bank.Count("coins") : 0;
            if (inv + bank < amount) return false;
            long fromInv = Math.Min(inv, amount);
            a.Inv.Remove("coins", (int)fromInv);
            if (amount - fromInv > 0) a.Bank.Remove("coins", (int)(amount - fromInv));
            a.CoinsSpent += amount;
            return true;
        }

        public void ReceiveCoins(Adventurer a, long amount, bool toBank)
        {
            if (amount <= 0) return;
            if (toBank) a.Bank.Add(Db, "coins", (int)amount); else Give(a, "coins", (int)amount);
            a.CoinsEarned += amount;
        }

        public void AddXp(Adventurer a, string skill, double amount)
        {
            if (a.ClanHall > 0) amount *= 1 + GameRules.ClanHallXpBonus(Db, a);   // the clan's trophy hall
            int gained = a.Skills.AddXp(skill, (long)Math.Round(amount));
            Events.OnXp(a, skill, (long)Math.Round(amount));
            Diagnostics.XpSource.Note(a, skill, amount);
            Groups.OnXp(a, Math.Round(amount));
            if (gained > 0)
            {
                int lvl = a.Skills.Level(skill);
                if (skill == SkillIds.Constitution) a.Hitpoints += gained;
                Publish(new SimEvent { Type = SimEventType.LevelUp, Actor = a.Id, Skill = skill, Level = lvl, World = a.World, Location = a.Location });
                if (lvl % 10 == 0 || lvl == 99) a.Milestone(Tick, $"Reached {lvl} {Db.Skills[skill].Name}");
            }
        }

        // ---------------- resource node instances ----------------
        public static string NodeKey(int world, string loc, string node, int idx) => world + "|" + loc + "|" + node + "|" + idx;

        public int NodeCount(string loc, string node)
        {
            var l = Db.Locations[loc];
            foreach (var n in l.Nodes) if (n.Node == node) return n.Count;
            return 0;
        }

        public bool NodeAvailable(int world, string loc, string node, int idx) =>
            !State.DepletedUntil.TryGetValue(NodeKey(world, loc, node, idx), out var until) || until <= Tick;

        public long NodeRespawnAt(int world, string loc, string node, int idx) =>
            State.DepletedUntil.TryGetValue(NodeKey(world, loc, node, idx), out var until) ? until : 0;

        /// <summary>Counts an adventurer as working the node their action points at.</summary>
        public void JoinNode(Adventurer a)
        {
            var key = NodeKey(a.World, a.Action.Location, a.Action.Target, a.Action.NodeIndex);
            if (!_nodeUsers.TryGetValue(key, out var l)) _nodeUsers[key] = l = new List<int>(2);
            if (!l.Contains(a.Id)) l.Add(a.Id);
        }

        public void LeaveNode(Adventurer a)
        {
            var key = NodeKey(a.World, a.Action.Location, a.Action.Target, a.Action.NodeIndex);
            if (_nodeUsers.TryGetValue(key, out var l) && l.Remove(a.Id) && l.Count == 0) _nodeUsers.Remove(key);
        }

        /// <summary>Everyone else working this node right now.</summary>
        public List<Adventurer> OthersAt(int world, string loc, string node, int idx, int self)
        {
            var o = new List<Adventurer>();
            if (_nodeUsers.TryGetValue(NodeKey(world, loc, node, idx), out var l))
                foreach (int id in l)
                    if (id != self && ById.TryGetValue(id, out var u) && u.Online && u.World == world && u.Action.Kind == ActionKind.Gather
                        && u.Action.NodeIndex == idx && u.Action.Target == node && u.Action.Location == loc) o.Add(u);
            return o;
        }

        /// <summary>How much ore a rock holds when full: set by when it last ran out, so it's known before anyone swings and the same after a reload.</summary>
        public int NodeStock(int world, string loc, string node, int idx)
        {
            var n = Db.Nodes[node];
            if (!n.HasStock) return 0;
            var key = NodeKey(world, loc, node, idx);
            uint h = 2166136261;
            foreach (char c in key) h = (h ^ c) * 16777619;
            State.DepletedUntil.TryGetValue(key, out var until);
            h = (h ^ (uint)until) * 16777619; h ^= h >> 15;
            return n.StockMin + (int)(h % (uint)(n.StockMax - n.StockMin + 1));
        }

        /// <summary>Ore left in a rock (0 while it's empty, or for nodes that don't hold a fixed amount).</summary>
        public int NodeLeft(int world, string loc, string node, int idx)
        {
            if (!Db.Nodes[node].HasStock || !NodeAvailable(world, loc, node, idx)) return 0;
            State.NodeTaken.TryGetValue(NodeKey(world, loc, node, idx), out var taken);
            return Math.Max(1, NodeStock(world, loc, node, idx) - taken);
        }

        /// <summary>Takes one ore out of a rock for this adventurer. True if that was the last of it.</summary>
        public bool TakeFromNode(Adventurer a, string loc, string node, int idx)
        {
            var key = NodeKey(a.World, loc, node, idx);
            int left = NodeLeft(a.World, loc, node, idx);
            if (!State.NodeTaken.TryGetValue(key, out var taken)) _nodeShares.Remove(key);   // a fresh rock: a fresh tally
            if (!_nodeShares.TryGetValue(key, out var shares)) _nodeShares[key] = shares = new Dictionary<int, int>(2);
            shares[a.Id] = (shares.TryGetValue(a.Id, out var had) ? had : 0) + 1;
            State.NodeTaken[key] = taken + 1;
            return left <= 1;
        }

        /// <summary>How much this adventurer has had from a rock since it last refilled, and who else had the most.</summary>
        public int ShareOf(int self, int world, string loc, string node, int idx, out Adventurer rival, out int rivalGot)
        {
            rival = null; rivalGot = 0;
            if (!_nodeShares.TryGetValue(NodeKey(world, loc, node, idx), out var shares)) return 0;
            foreach (var kv in shares)
                if (kv.Key != self && kv.Value > rivalGot && ById.TryGetValue(kv.Key, out var r)) { rival = r; rivalGot = kv.Value; }
            return shares.TryGetValue(self, out var mine) ? mine : 0;
        }

        /// <summary>
        /// A rock to mine. Everyone there shares the ore, and the better miner gets more of it, so an adventurer weighs up how much
        /// is left against who's already on it: a strong miner will jump on a beginner's full rock rather than take the dregs of a free one.
        /// Pushy ones muscle in wherever they'd out-mine whoever is there, and sociable ones like company, even with free rocks about.
        /// </summary>
        int FindRock(Adventurer a, string loc, ResourceNodeDef n)
        {
            int count = NodeCount(loc, n.Id), best = -1, start = Rng.Range(0, Math.Max(1, count));
            float mine = GameRules.GatherChance(n, a.Skills.Level(n.Skill), GameRules.CarriedTool(Db, a, n.ToolType)?.ToolTier ?? 1), bestShare = 0;
            bool pushy = Rng.Chance(a.P.Competitiveness * 0.5f * (1f - a.P.Generosity * 0.5f)), company = !pushy && Rng.Chance(a.P.Sociability * 0.25f);
            for (int k = 0; k < count; k++)
            {
                int i = (start + k) % count;
                int left = NodeLeft(a.World, loc, n.Id, i);
                if (left <= 0) continue;
                float all = mine;
                foreach (var u in OthersAt(a.World, loc, n.Id, i, a.Id)) all += GameRules.GatherChance(n, u.Skills.Level(n.Skill), GameRules.CarriedTool(Db, u, n.ToolType)?.ToolTier ?? 1);
                float share = left * mine / all;
                if (all > mine && (company || pushy && mine > (all - mine) * 1.1f)) share *= 3f;
                if (share > bestShare) { bestShare = share; best = i; }
            }
            return best;
        }

        /// <summary>Find a free, non-depleted instance. Prefer instances nobody else is working (rocks: see FindRock).</summary>
        public int FindNode(int world, string loc, string node, int self)
        {
            if (Db.Nodes[node].HasStock) return FindRock(ById[self], loc, Db.Nodes[node]);
            int count = NodeCount(loc, node);
            int fallback = -1;
            int start = Rng.Range(0, Math.Max(1, count));
            for (int k = 0; k < count; k++)
            {
                int i = (start + k) % count;
                if (!NodeAvailable(world, loc, node, i)) continue;
                if (OthersAt(world, loc, node, i, self).Count > 0) { if (fallback < 0) fallback = i; continue; }
                return i;
            }
            return fallback;
        }

        public void Deplete(int world, string loc, string node, int idx, int respawn)
        {
            State.DepletedUntil[NodeKey(world, loc, node, idx)] = Tick + respawn;
            State.NodeTaken.Remove(NodeKey(world, loc, node, idx));
        }

        // ---------------- monster instances ----------------
        public static string MonsterKey(int world, string loc, string mon, int idx) => world + "|" + loc + "|" + mon + "|" + idx;

        public int MonsterCount(string loc, string mon)
        {
            foreach (var m in Db.Locations[loc].Monsters) if (m.Monster == mon) return m.Count;
            return 0;
        }

        public MonsterInstance Monster(int world, string loc, string mon, int idx)
        {
            var key = MonsterKey(world, loc, mon, idx);
            if (!State.MonsterStates.TryGetValue(key, out var m))
                State.MonsterStates[key] = m = new MonsterInstance { Hp = Db.Monsters[mon].Hitpoints };
            else if (m.RespawnTick > 0 && m.RespawnTick <= Tick)
            {
                m.Hp = Db.Monsters[mon].Hitpoints;
                m.EngagedBy = -1;
                m.Tank = -1;
                m.Hits = null;
                m.RespawnTick = 0;
            }
            return m;
        }

        public int FindMonster(int world, string loc, string mon, int self)
        {
            int count = MonsterCount(loc, mon);
            ById.TryGetValue(self, out var me);
            // a party that fights together joins the monster one of them is already on
            var party = me != null && Raids.SharesFights(this, me, loc) ? Groups.PartyOf(me) : null;
            if (party != null)
                foreach (var o in Groups.Members(party))
                    if (o != me && o.Online && o.World == world && o.Location == loc && o.Action.Kind == ActionKind.Fight && o.Action.Target == mon
                        && o.Action.Location == loc && o.Action.NodeIndex >= 0 && o.Action.NodeIndex < count && !Delving.IsDelve(o.Action)
                        && Monster(world, loc, mon, o.Action.NodeIndex).RespawnTick <= Tick)
                        return o.Action.NodeIndex;
            int start = Rng.Range(0, Math.Max(1, count));
            for (int k = 0; k < count; k++)
            {
                int i = (start + k) % count;
                var m = Monster(world, loc, mon, i);
                if (m.RespawnTick > Tick) continue;
                if (m.EngagedBy >= 0 && m.EngagedBy != self && ById.TryGetValue(m.EngagedBy, out var o) && o.Online
                    && o.Action.Kind == ActionKind.Fight && o.Action.NodeIndex == i && o.Action.Target == mon && o.World == world
                    && !Raids.FightTogether(this, me, o, loc)) continue;   // a raid boss, or a party with the player in it, fights together
                return i;
            }
            return -1;
        }

        // ---------------- population ----------------
        public Adventurer AddAdventurer(Adventurer a)
        {
            a.Id = State.NextAdventurerId++;
            a.CreatedTick = Tick;
            State.Adventurers.Add(a);
            ById[a.Id] = a;
            if (!a.IsHuman) Schedule(a, Tick + Rng.Range(1, 200));
            return a;
        }

        public IEnumerable<Adventurer> OnlineIn(int world) => State.Adventurers.Where(a => a.Online && a.World == world);
        public int OnlineCount(int world) => State.Adventurers.Count(a => a.Online && a.World == world);

        public Adventurer Find(string name) =>
            State.Adventurers.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
