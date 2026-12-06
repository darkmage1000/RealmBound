using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Social
{
    /// <summary>
    /// Parties and clans. Every rule here applies to the human and the AI alike: invitations are accepted or refused
    /// for real reasons (mood, friendship, level, being busy), founding a clan costs the same charter fee for anyone,
    /// and clan XP is only ever the XP members actually earn.
    /// </summary>
    public class GroupSystem
    {
        public const long ClanCharterCost = 10000;
        public const long InviteTicks = 2 * Simulation.TicksPerMinute;
        readonly Simulation _s;
        Dictionary<int, Clan> _clans;
        Dictionary<int, Party> _parties;

        public GroupSystem(Simulation s) { _s = s; }

        Dictionary<int, Clan> ClanIndex => _clans ?? (_clans = _s.State.Clans.ToDictionary(c => c.Id));
        Dictionary<int, Party> PartyIndex => _parties ?? (_parties = _s.State.Parties.ToDictionary(p => p.Id));

        // ============================== parties ==============================
        public Party PartyOf(Adventurer a) => a != null && a.PartyId > 0 && PartyIndex.TryGetValue(a.PartyId, out var p) ? p : null;
        public Party PartyById(int id) => PartyIndex.TryGetValue(id, out var p) ? p : null;
        public IEnumerable<Adventurer> Members(Party p) => p == null ? Enumerable.Empty<Adventurer>() : p.Members.Select(id => _s.ById.TryGetValue(id, out var x) ? x : null).Where(x => x != null);

        /// <summary>Party members online in this world at this location (raids count these).</summary>
        public int PresentAt(Party p, int world, string loc) => Members(p).Count(m => m.Online && m.World == world && m.Location == loc);

        public Party CreateParty(Adventurer leader, string purpose = "")
        {
            if (leader.PartyId > 0) Leave(leader, "started a new party");
            var p = new Party { Id = _s.State.NextPartyId++, Leader = leader.Id, CreatedTick = _s.Tick, Purpose = purpose ?? "" };
            p.Members.Add(leader.Id);
            _s.State.Parties.Add(p); PartyIndex[p.Id] = p;
            leader.PartyId = p.Id;
            return p;
        }

        /// <summary>
        /// Invite someone. An AI answers straight away for its own reasons; the human gets an invitation to accept or decline.
        /// The inviter's party is created if they have none.
        /// </summary>
        public bool Invite(Adventurer from, Adventurer to, string purpose, out string msg)
        {
            msg = null;
            if (from == null || to == null || from == to) { msg = "Invite who?"; return false; }
            if (!to.Online || to.World != from.World) { msg = $"{to.Name} isn't in your world."; return false; }
            var p = PartyOf(from);
            if (p != null && p.Leader != from.Id) { msg = "Only the party leader can invite."; return false; }
            if (p != null && p.Members.Count >= Party.MaxSize) { msg = "Your party is full."; return false; }
            if (p != null && p.Members.Contains(to.Id)) { msg = $"{to.Name} is already in your party."; return false; }
            if (to.PartyId > 0) { msg = $"{to.Name} is already in a party."; return false; }
            if (to.IsHuman)
            {
                if (_s.State.PartyInvites.Any(i => i.To == to.Id && i.From == from.Id && i.ExpiresTick > _s.Tick)) { msg = "Already invited."; return false; }
                if (p == null) p = CreateParty(from, purpose);
                _s.State.PartyInvites.Add(new PartyInvite { Party = p.Id, From = from.Id, To = to.Id, ExpiresTick = _s.Tick + InviteTicks });
                _s.Chat.System($"{from.Name} has invited you to join their party{(purpose != null && purpose.StartsWith("raid:") ? " for a raid on " + _s.Db.LocName(purpose.Substring(5)) : "")}. Open Group to accept.", to.World);
                msg = $"Invited {to.Name}.";
                return true;
            }
            if (!AiAccepts(to, from, purpose ?? p?.Purpose ?? "", out var why))
            {
                msg = $"{to.Name} declines: {why}.";
                if (from.IsHuman) _s.Chat.Post(to, ChatChannel.Private, DeclineLine(why), 40, from.Id);
                return false;
            }
            if (p == null) p = CreateParty(from, purpose);
            Join(to, p);
            msg = $"{to.Name} joined your party.";
            if (from.IsHuman) _s.Chat.Post(to, ChatChannel.Party, _s.Rng.Pick(new[] { "hey!", "im in", "ty for the invite", "lets go", "o/" }), 30);
            return true;
        }

        static string DeclineLine(string why) => why.StartsWith("busy: ") ? why.Substring(6) :
            why.Contains("level") ? "sorry, too low for that" : why.Contains("busy") ? "busy rn sorry" : why.Contains("party") ? "already got a group" : "nah, solo for now";

        /// <summary>Why an AI would or wouldn't join: friendship, how cooperative they are, being busy, and (for raids) whether they can fight.</summary>
        public bool AiAccepts(Adventurer ai, Adventurer from, string purpose, out string why)
        {
            why = null;
            if (ai.PartyId > 0) { why = "already in a party"; return false; }
            if (!ai.Online || ai.World != from.World) { why = "not here"; return false; }
            if (ai.Delve != null || ai.Action.Kind == ActionKind.Duel) { why = "busy"; return false; }
            var rel = ai.Rel(from.Id);
            if (rel.Ignored || rel.Rival) { why = "not with you"; return false; }
            if (purpose != null && purpose.StartsWith("raid:") && _s.Db.Locations.TryGetValue(purpose.Substring(5), out var lair))
            {
                if (ai.CombatLevel < Raids.RecommendedCombat(_s.Db, lair) - 8) { why = "level too low for that raid"; return false; }
                if (!Raids.Rested(_s, ai)) { why = "just did a raid"; return false; }
                if (!GameRules.LocationAccessible(_s.Db, ai, lair.Id)) { why = "can't get in there"; return false; }
            }
            float want = ai.P.Cooperation * 0.5f + ai.P.Sociability * 0.35f + rel.Affinity * 0.6f + (rel.Friend ? 0.35f : 0f)
                       + (ai.ClanId > 0 && ai.ClanId == from.ClanId ? 0.3f : 0f) + (purpose != null && purpose.StartsWith("raid:") ? ai.P.RiskTolerance * 0.2f + ai.P.Competitiveness * 0.15f : 0f);
            want += Math.Min(0.25f, rel.GotValue / 4000f) + Math.Min(0.3f, rel.Outings * 0.06f);   // they helped me before / we often play together
            if (ai.Current != null && ai.Current.Kind == GoalKind.CompleteQuest) want -= 0.1f;   // in the middle of something
            if (from.IsHuman && _s.Bonds.Obligation(ai, from, out var promised)) { why = "busy: " + promised; return false; }   // their own plans come first
            if (ai.Current != null && ai.Current.Kind == GoalKind.Raid && purpose == "raid:" + ai.Current.Item) want += 0.6f;   // looking for exactly this group
            if (want + (float)_s.Rng.NextDouble() * 0.35f < 0.55f) { why = "busy"; return false; }
            return true;
        }

        public bool AcceptInvite(Adventurer a, int partyId, out string msg)
        {
            msg = null;
            var inv = _s.State.PartyInvites.FirstOrDefault(i => i.To == a.Id && i.Party == partyId && i.ExpiresTick > _s.Tick);
            _s.State.PartyInvites.RemoveAll(i => i.To == a.Id);
            var p = PartyById(partyId);
            if (inv == null || p == null) { msg = "That invitation has expired."; return false; }
            if (p.Members.Count >= Party.MaxSize) { msg = "That party is full now."; return false; }
            Join(a, p);
            msg = "You joined the party.";
            return true;
        }

        public void DeclineInvites(Adventurer a) => _s.State.PartyInvites.RemoveAll(i => i.To == a.Id);
        public IEnumerable<PartyInvite> InvitesFor(Adventurer a) => _s.State.PartyInvites.Where(i => i.To == a.Id && i.ExpiresTick > _s.Tick && PartyById(i.Party) != null);

        public void Join(Adventurer a, Party p)
        {
            if (a.PartyId > 0 && a.PartyId != p.Id) Leave(a, "joined another party");
            if (!p.Members.Contains(a.Id)) p.Members.Add(a.Id);
            a.PartyId = p.Id;
            foreach (var m in Members(p)) if (m != a) _s.Social.Interact(m, a, 0.04f, "party");
            PartySystemLine(p, $"{a.Name} has joined the party.");
            a.Log(_s.Tick, $"Joined {(_s.ById.TryGetValue(p.Leader, out var l) ? l.Name + "'s" : "a")} party");
        }

        public void Leave(Adventurer a, string why)
        {
            var p = PartyOf(a);
            a.PartyId = 0;
            if (p == null) return;
            if (p.Purpose.StartsWith("raid:")) Diagnostics.RaidDiag.Note("left raid party: " + why);
            p.Members.Remove(a.Id);
            PartySystemLine(p, $"{a.Name} has left the party.");
            if (!a.IsHuman) a.Log(_s.Tick, $"Left the party ({why})");
            if (p.Members.Count <= 1) { Disband(p); return; }
            if (p.Leader == a.Id)
            {
                // the most experienced member left takes over
                var next = Members(p).OrderByDescending(m => m.CombatLevel).First();
                p.Leader = next.Id;
                PartySystemLine(p, $"{next.Name} now leads the party.");
            }
        }

        public bool Kick(Adventurer leader, Adventurer who, out string msg)
        {
            var p = PartyOf(leader);
            if (p == null || p.Leader != leader.Id) { msg = "Only the party leader can do that."; return false; }
            if (who == null || !p.Members.Contains(who.Id) || who == leader) { msg = "They aren't in your party."; return false; }
            Leave(who, "removed by the leader");
            msg = $"{who.Name} was removed from the party.";
            return true;
        }

        public void Disband(Party p)
        {
            foreach (var m in Members(p).ToList()) if (m.PartyId == p.Id) m.PartyId = 0;
            p.Members.Clear();
            _s.State.Parties.Remove(p); PartyIndex.Remove(p.Id);
            _s.State.PartyInvites.RemoveAll(i => i.Party == p.Id);
        }

        void PartySystemLine(Party p, string text)
        {
            var h = _s.Human;
            if (h != null && h.PartyId == p.Id) _s.Chat.System(text, h.World);
        }

        // ============================== clans ==============================
        public Clan ClanOf(Adventurer a) => a != null && a.ClanId > 0 && ClanIndex.TryGetValue(a.ClanId, out var c) ? c : null;
        public Clan ClanById(int id) => ClanIndex.TryGetValue(id, out var c) ? c : null;
        public IEnumerable<Adventurer> Members(Clan c) => c == null ? Enumerable.Empty<Adventurer>() : c.Members.Select(m => _s.ById.TryGetValue(m.Id, out var x) ? x : null).Where(x => x != null);
        public ClanRank RankOf(Adventurer a) => ClanOf(a)?.Members.FirstOrDefault(m => m.Id == a.Id)?.Rank ?? ClanRank.Recruit;

        public bool FoundClan(Adventurer founder, string name, out Clan clan, out string msg)
        {
            clan = null;
            name = (name ?? "").Trim();
            if (name.Length < 3 || name.Length > 20) { msg = "A clan name needs 3 to 20 letters."; return false; }
            if (_s.State.Clans.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))) { msg = "There's already a clan by that name."; return false; }
            if (founder.ClanId > 0) { msg = "Leave your clan first."; return false; }
            if (!_s.PayCoins(founder, ClanCharterCost, allowBank: true)) { msg = $"A clan charter costs {ClanCharterCost:N0} coins."; return false; }
            _s.CoinsDestroyed(ClanCharterCost, "clan charters");
            clan = new Clan { Id = _s.State.NextClanId++, Name = name, Founder = founder.Id, CreatedTick = _s.Tick };
            clan.Members.Add(new ClanMember { Id = founder.Id, Rank = ClanRank.Leader, JoinedTick = _s.Tick });
            _s.State.Clans.Add(clan); ClanIndex[clan.Id] = clan;
            founder.ClanId = clan.Id;
            founder.Milestone(_s.Tick, $"Founded the clan {name}");
            _s.News.Add("social", $"{founder.Name} founded a new clan: {name}.", founder.Id, 1);
            msg = $"You founded {name}.";
            return true;
        }

        public bool JoinClan(Adventurer a, Clan c, out string msg)
        {
            if (c == null) { msg = "No such clan."; return false; }
            if (a.ClanId == c.Id) { msg = "You're already in it."; return false; }
            if (a.ClanId > 0) { msg = "Leave your clan first."; return false; }
            if (c.Members.Count >= Clan.MaxSize) { msg = $"{c.Name} is full."; return false; }
            if (a.Skills.Total(_s.Db.Skills.Keys) < c.MinTotal) { msg = $"{c.Name} wants total level {c.MinTotal}+."; return false; }
            c.Members.Add(new ClanMember { Id = a.Id, Rank = ClanRank.Recruit, JoinedTick = _s.Tick });
            a.ClanId = c.Id;
            a.ClanHall = c.HallTier;
            a.Milestone(_s.Tick, $"Joined the clan {c.Name}");
            ClanLine(c, $"{a.Name} has joined the clan.");
            // the clan says hello
            var greeter = Members(c).Where(m => m != a && m.Online && !m.IsHuman).OrderByDescending(m => m.Chat.Talkativeness + (float)_s.Rng.NextDouble()).FirstOrDefault();
            if (greeter != null) _s.Chat.Post(greeter, ChatChannel.Clan, _s.Rng.Pick(new[] { $"welcome {a.Name}!", "welcome :)", $"hey {a.Name}, welcome aboard", "wb... oh wait, new one. welcome!" }), 60);
            msg = $"You joined {c.Name}.";
            return true;
        }

        /// <summary>Asking to join: the clan's leaders say yes if you meet their bar and there's room.</summary>
        public bool RequestJoin(Adventurer a, Clan c, out string msg) => JoinClan(a, c, out msg);

        public bool InviteToClan(Adventurer from, Adventurer to, out string msg)
        {
            var c = ClanOf(from);
            if (c == null) { msg = "You aren't in a clan."; return false; }
            if (RankOf(from) < ClanRank.Officer) { msg = "Only officers and the leader can invite."; return false; }
            if (to.ClanId > 0) { msg = $"{to.Name} is already in a clan."; return false; }
            if (to.IsHuman)
            {
                _s.Chat.System($"{from.Name} invites you to join the clan {c.Name}. Open Group to join.", to.World);
                _s.State.PartyInvites.Add(new PartyInvite { Party = -c.Id, From = from.Id, To = to.Id, ExpiresTick = _s.Tick + InviteTicks * 5 });
                msg = $"Invited {to.Name}."; return true;
            }
            var rel = to.Rel(from.Id);
            float want = to.P.Sociability * 0.6f + rel.Affinity * 0.5f + (rel.Friend ? 0.4f : 0f) + to.P.Cooperation * 0.2f;
            if (want + (float)_s.Rng.NextDouble() * 0.3f < 0.6f) { msg = $"{to.Name} isn't interested."; return false; }
            return JoinClan(to, c, out msg) ? (msg = $"{to.Name} joined {c.Name}.") != null : false;
        }

        public bool AcceptClanInvite(Adventurer a, int clanId, out string msg)
        {
            bool had = _s.State.PartyInvites.Any(i => i.To == a.Id && i.Party == -clanId && i.ExpiresTick > _s.Tick);
            _s.State.PartyInvites.RemoveAll(i => i.To == a.Id && i.Party == -clanId);
            if (!had) { msg = "That invitation has expired."; return false; }
            return JoinClan(a, ClanById(clanId), out msg);
        }

        public void LeaveClan(Adventurer a, string why)
        {
            var c = ClanOf(a);
            a.ClanId = 0; a.ClanHall = 0;
            if (c == null) return;
            c.Members.RemoveAll(m => m.Id == a.Id);
            ClanLine(c, $"{a.Name} has left the clan.");
            if (!a.IsHuman) a.Log(_s.Tick, $"Left the clan {c.Name} ({why})");
            if (c.Members.Count == 0)
            {
                if (c.Coffers > 0) _s.CoinsDestroyed(c.Coffers, "clan halls");   // nobody left to build with it
                _s.State.Clans.Remove(c); ClanIndex.Remove(c.Id); return;
            }
            if (!c.Members.Any(m => m.Rank == ClanRank.Leader))
            {
                var next = c.Members.OrderByDescending(m => m.Rank).ThenBy(m => m.JoinedTick).First();
                next.Rank = ClanRank.Leader;
                if (_s.ById.TryGetValue(next.Id, out var nl)) ClanLine(c, $"{nl.Name} now leads the clan.");
            }
        }

        public bool SetRank(Adventurer by, Adventurer who, ClanRank rank, out string msg)
        {
            var c = ClanOf(by);
            if (c == null || RankOf(by) != ClanRank.Leader) { msg = "Only the clan leader can change ranks."; return false; }
            var m = c.Members.FirstOrDefault(x => x.Id == who.Id);
            if (m == null || who == by) { msg = "They aren't in your clan."; return false; }
            if (rank == ClanRank.Leader) c.Members.First(x => x.Id == by.Id).Rank = ClanRank.Officer;
            m.Rank = rank;
            ClanLine(c, $"{who.Name} is now {rank}.");
            msg = $"{who.Name} is now {rank}.";
            return true;
        }

        // ============================== clan halls ==============================

        /// <summary>Every member knows their clan's hall stage (the rules read it from them).</summary>
        public void RefreshHalls()
        {
            foreach (var a in _s.State.Adventurers) a.ClanHall = ClanOf(a)?.HallTier ?? 0;
        }

        public ClanHallTierDef NextHall(Clan c) => c == null ? null : GameRules.HallTier(_s.Db, c.HallTier + 1);

        /// <summary>How much of a material the next stage still needs.</summary>
        public int StillNeeds(Clan c, string item)
        {
            var t = NextHall(c);
            var m = t?.Materials.FirstOrDefault(x => x.Item == item);
            return m == null ? 0 : Math.Max(0, m.Qty - (c.Stock.TryGetValue(item, out var have) ? have : 0));
        }

        public long CoinsStillNeeded(Clan c) { var t = NextHall(c); return t == null ? 0 : Math.Max(0, t.Coins - c.Coffers); }

        /// <summary>Put coins in the clan's coffers toward the next stage of the hall (from the pack, then the bank).</summary>
        public bool DonateCoins(Adventurer a, long amount, out string msg)
        {
            var c = ClanOf(a);
            if (c == null) { msg = "You're not in a clan."; return false; }
            var next = NextHall(c);
            if (next == null) { msg = "The hall is finished: there's nothing left to build."; return false; }
            amount = Math.Min(amount, CoinsStillNeeded(c));
            if (amount <= 0) { msg = $"The coffers already hold enough for the {next.Name.ToLower()}: it waits on materials."; return false; }
            if (!_s.PayCoins(a, amount, allowBank: true)) { msg = "You don't have that many coins."; return false; }
            c.Coffers += amount;
            msg = $"You give {amount:N0} coins toward the {next.Name.ToLower()}.";
            ClanLine(c, $"{a.Name} gave {amount:N0} coins toward the {next.Name.ToLower()}.");
            TryBuild(c, a);
            return true;
        }

        /// <summary>Give whatever the next stage still needs from what you carry (and, if <paramref name="fromBank"/>, your bank). Returns how many items went in.</summary>
        public int DonateMaterials(Adventurer a, bool fromBank, out string msg)
        {
            var c = ClanOf(a);
            msg = null;
            if (c == null) { msg = "You're not in a clan."; return 0; }
            var next = NextHall(c);
            if (next == null) { msg = "The hall is finished: there's nothing left to build."; return 0; }
            int total = 0;
            var gave = new List<string>();
            foreach (var m in next.Materials)
            {
                int need = StillNeeds(c, m.Item);
                if (need <= 0) continue;
                int got = a.Inv.Remove(m.Item, Math.Min(need, a.Inv.Count(m.Item)));
                if (fromBank && got < need) got += a.Bank.Remove(m.Item, Math.Min(need - got, a.Bank.Count(m.Item)));
                if (got <= 0) continue;
                c.Stock[m.Item] = (c.Stock.TryGetValue(m.Item, out var h) ? h : 0) + got;
                _s.Ledger.Used(m.Item, got); _s.State.EconomyToday.ItemsConsumed += got;
                total += got; gave.Add($"{got}x {_s.Db.ItemName(m.Item)}");
            }
            if (total == 0) { msg = "You have nothing the builders still need."; return 0; }
            msg = $"You give {string.Join(", ", gave)} toward the {next.Name.ToLower()}.";
            ClanLine(c, $"{a.Name} gave {string.Join(", ", gave)} toward the {next.Name.ToLower()}.");
            TryBuild(c, a);
            return total;
        }

        /// <summary>Everything for the next stage is in: it's built (the coins are paid to the builders and gone, the materials used up).</summary>
        void TryBuild(Clan c, Adventurer by)
        {
            var next = NextHall(c);
            if (next == null || c.Coffers < next.Coins || next.Materials.Any(m => StillNeeds(c, m.Item) > 0)) return;
            c.Coffers -= next.Coins;
            _s.CoinsDestroyed(next.Coins, "clan halls");
            foreach (var m in next.Materials) c.Stock[m.Item] -= m.Qty;
            c.Stock = c.Stock.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
            c.HallTier = next.Tier;
            foreach (var m in Members(c)) m.ClanHall = c.HallTier;
            ClanLine(c, $"The {next.Name.ToLower()} is finished! {next.Description}");
            _s.Publish(new SimEvent { Type = SimEventType.ClanHallBuilt, Actor = by.Id, Text = $"{c.Name} finished their {next.Name.ToLower()} in the Banner Halls", Location = GameRules.ClanHallLocation, World = by.World, Value = next.Tier });
            foreach (var m in Members(c).Where(m => !m.IsHuman && m.Online).OrderBy(_ => _s.Rng.Value()).Take(3))
                _s.Chat.Post(m, ChatChannel.Clan, _s.Rng.Pick(new[] { "WOOO the hall!!", "finally :D", "gg clan", "looks amazing", $"thanks {by.Name}!", "worth every coin" }), 40 + _s.Rng.Range(0, 200));
        }

        /// <summary>A member rests in their clan's hall: life points and prayer back to full.</summary>
        public bool RestInHall(Adventurer a, out string msg)
        {
            msg = null;
            if (a.Location != GameRules.ClanHallLocation) { msg = "You need to be at the Banner Halls."; return false; }
            if (!GameRules.ClanHallRest(_s.Db, a)) { msg = a.ClanId == 0 ? "Only a clan's own members rest in its hall." : "Your clan hasn't built its hall yet."; return false; }
            a.Hitpoints = Math.Max(a.Hitpoints, a.MaxHp);
            a.PrayerPoints = Math.Max(a.PrayerPoints, a.Skills.Level("prayer"));
            msg = "You rest by the hall's fire. Life points and prayer restored.";
            return true;
        }

        /// <summary>
        /// Hourly: AI members chip in toward their hall. Coins from what they can spare (the generous and loyal give more,
        /// officers and leaders most); materials the builders need, from what they carry and bank.
        /// </summary>
        void FundHalls(List<Adventurer> online)
        {
            foreach (var a in online)
            {
                if (a.ClanId == 0 || a.IsHuman || a.Ironman) continue;
                var c = ClanOf(a);
                if (NextHall(c) == null) continue;
                var rank = RankOf(a);
                float keen = 0.15f + a.P.Generosity * 0.35f + a.P.Cooperation * 0.25f + (rank >= ClanRank.Officer ? 0.25f : 0f);
                if (!_s.Rng.Chance(keen)) continue;
                long spare = a.Coins - 5000 - a.Skills.Total(_s.Db.Skills.Keys) * 10L;   // (Coins counts the bank too)
                long need = CoinsStillNeeded(c);
                if (spare > 500 && need > 0)
                {
                    long give = Math.Min(need, (long)(spare * (0.04f + a.P.Generosity * 0.12f + (rank >= ClanRank.Officer ? 0.08f : 0f))));
                    if (give >= 100) DonateCoins(a, give, out _);
                }
                if (NextHall(c) != null) DonateMaterials(a, fromBank: true, out _);
            }
        }

        void ClanLine(Clan c, string text)
        {
            var h = _s.Human;
            if (h != null && h.ClanId == c.Id) _s.Chat.System("[Clan] " + text, h.World);
        }

        /// <summary>Clan XP is exactly what members earn while they belong.</summary>
        public void OnXp(Adventurer a, double amount)
        {
            if (a.ClanId > 0 && ClanIndex.TryGetValue(a.ClanId, out var c)) c.Xp += amount;
        }

        // ============================== the AI's social life ==============================
        static readonly string[] ClanFirst = { "Ember", "Iron", "Silver", "Thorn", "Azure", "Gilded", "Hollow", "Wild", "Lantern", "Oak", "Storm", "Ash", "Moss", "Crown", "Raven", "Tide", "Frost", "Copper", "Dawn", "Gloam" };
        static readonly string[] ClanSecond = { "Oath", "Wardens", "Company", "Circle", "Kin", "Guard", "Wayfarers", "Hearth", "Banner", "Lodge", "Order", "Pact", "Covenant", "Fellowship", "Watch", "Union" };

        string NewClanName()
        {
            for (int i = 0; i < 40; i++)
            {
                string n = _s.Rng.Pick(ClanFirst) + " " + _s.Rng.Pick(ClanSecond);
                if (_s.Rng.Chance(0.25)) n = "The " + n;
                if (!_s.State.Clans.Any(c => c.Name == n)) return n;
            }
            return "Clan " + _s.State.NextClanId;
        }

        /// <summary>Hourly: sociable AI found clans (paying the charter), recruit friends, drift in and out. Parties of absent members break up.</summary>
        public void Hourly()
        {
            var st = _s.State;
            // parties: anyone offline or in another world drops out; empty parties disband
            foreach (var p in st.Parties.ToList())
                foreach (var m in Members(p).ToList())
                    if (!m.Online || (_s.ById.TryGetValue(p.Leader, out var ld) && m.World != ld.World)) Leave(m, m.Online ? "the party was in another world" : "logged out");
            st.PartyInvites.RemoveAll(i => i.ExpiresTick <= _s.Tick);
            // AI raid groups that never got going break up after a couple of hours
            foreach (var p in st.Parties.Where(p => p.Purpose.StartsWith("raid:") && _s.Tick - p.CreatedTick > 2 * Simulation.TicksPerHour
                                                    && _s.ById.TryGetValue(p.Leader, out var l) && !l.IsHuman).ToList()) { Diagnostics.RaidDiag.Note("raid party disbanded after 2 hours"); Disband(p); }

            var online = st.Adventurers.Where(a => a.Online && !a.IsHuman).ToList();
            if (online.Count == 0) return;
            int wantClans = Math.Max(1, st.Adventurers.Count / 40);
            // founding
            if (st.Clans.Count < wantClans)
            {
                var founder = online.Where(a => a.ClanId == 0 && !a.Ironman && a.Coins >= ClanCharterCost * 3 / 2 && a.Skills.Total(_s.Db.Skills.Keys) >= 150)
                    .OrderByDescending(a => a.P.Sociability + a.P.Recognition + a.P.Cooperation * 0.5f + (float)_s.Rng.NextDouble() * 0.5f).FirstOrDefault();
                if (founder != null && founder.P.Sociability + founder.P.Recognition > 0.9f && FoundClan(founder, NewClanName(), out var nc, out _))
                {
                    nc.MinTotal = _s.Rng.Chance(0.5) ? 0 : 50 * _s.Rng.Range(2, 8);
                    nc.Motto = _s.Rng.Pick(new[] { "skill hard, help harder", "raids every weekend", "chill clan, no drama", "all levels welcome", "for the grind", "friends first" });
                }
            }
            if (st.Clans.Count == 0) return;
            FundHalls(online);
            foreach (var a in online)
            {
                if (a.Ironman && _s.Rng.Chance(0.7)) continue;
                if (a.ClanId == 0)
                {
                    if (!_s.Rng.Chance(0.05 + a.P.Sociability * 0.12)) continue;
                    // a clan where friends are, else one with people around in this world
                    var friendsClan = a.Relations.Values.Where(r => r.Friend && _s.ById.TryGetValue(r.Other, out var f) && f.ClanId > 0)
                        .Select(r => ClanById(_s.ById[r.Other].ClanId)).FirstOrDefault(c => c != null && c.Members.Count < Clan.MaxSize);
                    var pick = friendsClan ?? st.Clans.Where(c => c.Members.Count < Clan.MaxSize && a.Skills.Total(_s.Db.Skills.Keys) >= c.MinTotal)
                        .OrderByDescending(c => Members(c).Count(m => m.Online && m.World == a.World) + (float)_s.Rng.NextDouble() * 3).FirstOrDefault();
                    if (pick != null) JoinClan(a, pick, out _);
                }
                else if (_s.Rng.Chance(0.004 * (1.3f - a.P.Sociability)))
                {
                    var c = ClanOf(a);
                    if (c != null && Members(c).Count(m => m != a && a.Rel(m.Id).Affinity > 0.2f) == 0) LeaveClan(a, "never really fitted in");
                }
                else if (_s.Rng.Chance(0.01))
                {
                    // long-standing, helpful members get promoted
                    var c = ClanOf(a);
                    var me = c?.Members.FirstOrDefault(m => m.Id == a.Id);
                    if (me != null && me.Rank == ClanRank.Recruit && _s.Tick - me.JoinedTick > Simulation.TicksPerDay) me.Rank = ClanRank.Member;
                    else if (me != null && me.Rank == ClanRank.Member && a.P.Cooperation > 0.6f && _s.Tick - me.JoinedTick > Simulation.TicksPerDay * 5 && c.Members.Count(m => m.Rank == ClanRank.Officer) < 4) me.Rank = ClanRank.Officer;
                }
            }
        }

        /// <summary>Clanmates react to each other's real achievements in clan chat.</summary>
        public void OnEvent(SimEvent e)
        {
            if (e.Actor < 0 || !_s.ById.TryGetValue(e.Actor, out var a) || a.ClanId == 0) return;
            var c = ClanOf(a);
            if (c == null) return;
            if (e.Type == SimEventType.RareDrop || e.Type == SimEventType.QuestCompleted || (e.Type == SimEventType.LevelUp && (e.Level >= 50 && e.Level % 10 == 0 || e.Level == 99)))
            {
                if (!a.IsHuman && a.Online && _s.Rng.Chance(0.5 * a.Chat.Talkativeness + 0.2))
                {
                    string brag = e.Type == SimEventType.RareDrop ? _s.Rng.Pick(new[] { $"just got {_s.Db.ItemName(e.Item)}!!", $"{_s.Db.ItemName(e.Item)} drop :D", "rare drop!! " + _s.Db.ItemName(e.Item) })
                                : e.Type == SimEventType.QuestCompleted ? $"finally done {(_s.Db.Quests.TryGetValue(e.Quest ?? "", out var q) ? q.Name : "that quest")}"
                                : $"{e.Level} {(_s.Db.Skills.TryGetValue(e.Skill ?? "", out var sk) ? sk.Name.ToLower() : e.Skill)}!";
                    _s.Chat.Post(a, ChatChannel.Clan, brag, 10);
                }
                foreach (var m in Members(c).Where(m => m != a && m.Online && !m.IsHuman).OrderBy(_ => _s.Rng.Value()).Take(2))
                    if (_s.Rng.Chance(0.25 + m.Chat.Talkativeness * 0.5))
                    {
                        _s.Chat.Post(m, ChatChannel.Clan, _s.Rng.Pick(new[] { "gz!", "gratz", $"gz {a.Name}", "nice one", "grats!!", "gzzz" }), 80 + _s.Rng.Range(0, 200));
                        _s.Social.Interact(m, a, 0.03f, "clan");
                    }
            }
            else if (e.Type == SimEventType.LoggedIn && !a.IsHuman && _s.Rng.Chance(0.15 + a.Chat.Talkativeness * 0.3))
                _s.Chat.Post(a, ChatChannel.Clan, _s.Rng.Pick(new[] { "hey all", "evening clan", "o/", "hi everyone", "back again" }), 60);
        }
    }
}
