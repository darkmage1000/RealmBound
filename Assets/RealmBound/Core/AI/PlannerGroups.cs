using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Core.Social;

namespace RealmBound.Core.AI
{
    /// <summary>Group play for the AI: raiding with a party, hunting in lawless zones, minigames, and following a human party leader.</summary>
    public partial class Brain
    {
        /// <summary>Goal candidates for raids, lawless hunting and minigames (added to the usual list in ChooseGoal).</summary>
        void GroupGoals(Adventurer a, Action<Goal, float, string> add)
        {
            var world = WorldRules.Def(Db, a.World);
            float arenaWorld = world?.Focus == "minigames" ? 0.6f : 0f;
            // one raid on the cards at a time: of the lairs this adventurer is ready for and could find a group for, the one
            // the director finds least crowded and most rewarding lately (the toughest when they're even)
            var lairs = Db.LocationList.Where(l => l.MinParty > 0 && l.Monsters.Count > 0 && a.CombatLevel >= Raids.RecommendedCombat(Db, l) - 5)
                .OrderByDescending(l => _s.Director.Demand.Appeal(new Goal { Kind = GoalKind.Raid, Item = l.Id }, a.World) + Raids.RecommendedCombat(Db, l) / 1000f);
            // a raid is an outing for some, not the whole world at once: when plenty here are already on one, the rest get on with other things
            var (online, raiding) = RaidShare(a.World);
            if (raiding >= Math.Max(6, online / 12)) lairs = Enumerable.Empty<LocationDef>().OrderBy(l => 0);
            foreach (var lair in lairs)
            {
                int rec = Raids.RecommendedCombat(Db, lair);
                if (!GameRules.LocationAccessible(Db, a, lair.Id) || !Raids.Rested(_s, a)) continue;
                // nobody strong enough around to raid with in this world: not now
                if (a.PartyId == 0 && !_s.OnlineIn(a.World).Any(o => o != a && o.PartyId == 0 && o.CombatLevel >= rec - 8 && o.Delve == null && Raids.Rested(_s, o))) continue;
                // an outing for those strong enough, now and then: regulars come back, but the novelty wears off after many kills
                float s = 1.6f + Like(a, "combat") * 1.0f + a.P.Cooperation * 0.5f + a.P.Competitiveness * 0.4f + (a.ClanId > 0 ? 0.2f : 0f)
                        + (a.RaidKills > 0 ? 0.3f : 0f) - Math.Min(1f, a.RaidKills * 0.03f) + arenaWorld;
                Diagnostics.RaidDiag.Note("candidate raid goal");
                add(new Goal { Kind = GoalKind.Raid, Item = lair.Id, Monster = lair.Monsters[0].Monster, Target = 1 }, s, "wants to raid " + lair.Name);
                break;
            }
            // a small share of the population enjoys fighting other adventurers
            float pker = Pvpers.Is(a) ? 0f : Noise(a.Id, "pker", 0);   // PvPers always fancy a fight
            float lover = Pvpers.Is(a) ? 1.4f : 0f;
            if (a.CombatLevel >= 20 && pker < 0.18f + a.P.Competitiveness * 0.25f + a.P.RiskTolerance * 0.2f - a.P.Generosity * 0.15f)
                foreach (var z in Db.LocationList.Where(l => l.Pvp && a.CombatLevel >= l.DangerLevel - 15 && GameRules.LocationAccessible(Db, a, l.Id)))
                    add(new Goal { Kind = GoalKind.HuntPlayers, Item = z.Id, Target = 6 }, 1.5f + lover + a.P.Competitiveness * 1.2f + a.P.RiskTolerance * 0.8f + (a.PvpKills > 0 ? 0.5f : 0f), "looking for a fight in " + z.Name);
            // on a PvP world the whole wilderness is lawless: the bolder go where other adventurers in their range are
            if (world != null && world.Pvp && a.CombatLevel >= 20 && pker < 0.35f + a.P.Competitiveness * 0.3f + a.P.RiskTolerance * 0.3f - a.P.Generosity * 0.15f)
            {
                var spot = _s.OnlineIn(a.World).Where(o => o != a && Math.Abs(o.CombatLevel - a.CombatLevel) <= Pvp.LevelRange && o.Location != null
                        && WorldRules.Lawless(Db, a.World, o.Location) && !Db.Locations[o.Location].Pvp && GameRules.LocationAccessible(Db, a, o.Location))
                    .GroupBy(o => o.Location).OrderByDescending(gr => gr.Count()).FirstOrDefault();
                if (spot != null)
                    add(new Goal { Kind = GoalKind.HuntPlayers, Item = spot.Key, Target = 4 }, 1.8f + lover + a.P.Competitiveness * 1.2f + a.P.RiskTolerance * 0.8f + (a.PvpKills > 0 ? 0.5f : 0f), "hunting adventurers in " + Db.LocName(spot.Key));
            }
            foreach (var mg in Db.Minigames.Values)
            {
                if (a.CombatLevel < Math.Max(5, mg.MinCombat) || MinigameLocation(mg) == null) continue;
                if (mg.Team)
                {
                    // a team game needs company: a queue already forming on this world draws people in
                    int waiting = _s.Clash.QueueFor(a.World)?.Ids.Count ?? 0;
                    bool humanWaits = waiting > 0 && _s.Human != null && _s.Clash.Queued(_s.Human);
                    add(new Goal { Kind = GoalKind.Minigame, Item = mg.Id, Target = 1 }, 0.5f + Like(a, "combat") * 0.7f + a.P.Competitiveness * 0.5f + a.P.Sociability * 0.4f + lover * 0.5f
                        + (Minigames.Points(a, mg.Id) > 0 ? 0.2f : 0f) + (waiting > 0 ? 0.5f + 0.15f * Math.Min(6, waiting) : 0f) + (humanWaits ? 0.6f : 0f) + arenaWorld, "fancies a round of " + mg.Name);
                    continue;
                }
                add(new Goal { Kind = GoalKind.Minigame, Item = mg.Id, Target = 1 }, 0.9f + Like(a, "combat") * 0.9f + a.P.Competitiveness * 0.5f + a.P.Curiosity * 0.2f
                    + (Minigames.Points(a, mg.Id) > 0 ? 0.2f : 0f) + arenaWorld, "fancies a go at " + mg.Name);
            }
        }

        /// <summary>How many AI are online in a world, and how many of them are on a raid.</summary>
        (int online, int raiding) RaidShare(int world)
        {
            int online = 0, raiding = 0;
            foreach (var o in _s.OnlineIn(world)) { if (o.IsHuman) continue; online++; if (o.Current != null && o.Current.Kind == GoalKind.Raid && !IsComplete(o, o.Current)) raiding++; }
            return (online, raiding);
        }

        string MinigameLocation(MinigameDef mg) => mg.Team ? (mg.Location != null && Db.Locations.ContainsKey(mg.Location) ? mg.Location : null)
            : Db.LocationList.FirstOrDefault(l => l.Nodes.Any(n => n.Node == mg.Node))?.Id;

        // ===================== raids =====================
        ActionState PlanRaid(Adventurer a, Goal g, List<string> trace)
        {
            if (!Db.Locations.TryGetValue(g.Item ?? "", out var lair)) return null;
            int rec = Raids.RecommendedCombat(Db, lair);
            var party = _s.Groups.PartyOf(a);
            // waited at the lair twice for a party that never came: call it off rather than wait a third time
            if (a.Failures.Count(f => f.Tick >= g.CreatedTick && f.Text.EndsWith("the raid party never gathered")) >= 2)
            {
                if (party != null) _s.Groups.Leave(a, "the raid never got going");
                g.Method = "gave-up"; a.RaidCalledOffTick = _s.Tick;
                a.Log(_s.Tick, $"Gave up on raiding {lair.Name} for now: the party never gathered");
                trace.Add("the raid never got going");
                return new ActionState { Kind = ActionKind.Idle, Location = a.Location, EndTick = _s.Tick + _s.Rng.Range(50, 200), Reason = "giving up on the raid" };
            }
            // someone who joined another's raid group and saw it break up: the keen ones put a new group together, the rest go their own way
            if (party == null && g.Reason != null && g.Reason.StartsWith("joined ") && Noise(a.Id, "raidlead" + g.CreatedTick, 0) > 0.35f + a.P.Cooperation * 0.3f + a.P.Competitiveness * 0.3f)
            {
                g.Method = "gave-up"; a.RaidCalledOffTick = _s.Tick;
                a.Log(_s.Tick, $"The raid group for {lair.Name} broke up");
                trace.Add("the raid group broke up");
                return new ActionState { Kind = ActionKind.Idle, Location = a.Location, EndTick = _s.Tick + _s.Rng.Range(20, 100), Reason = "the raid group broke up" };
            }
            if (party == null || party.Members.Count < lair.MinParty)
            {
                if (party != null && party.Leader != a.Id)
                {
                    // the leader is still putting the group together: wait a while, then drift off (a normal outcome, not a failure)
                    g.Failures++;
                    if (g.Failures >= 4) { _s.Groups.Leave(a, "the raid never got going"); g.Method = "gave-up"; a.RaidCalledOffTick = _s.Tick; _s.Director.Demand.Failed(g); }
                    trace.Add("waiting on the party leader");
                    return new ActionState { Kind = ActionKind.Idle, Location = a.Location, EndTick = _s.Tick + _s.Rng.Range(300, 700), Reason = "waiting for the raid leader" };
                }
                if (!GatherRaidParty(a, lair, trace))
                {
                    // nobody free to raid with right now: ask around for a while, and give up after a few tries (a normal outcome, not a failure)
                    g.Failures++;
                    string the = lair.Name.StartsWith("The ") ? "the " + lair.Name.Substring(4) : lair.Name;
                    if (g.Failures >= 3) { g.Method = "gave-up"; a.RaidCalledOffTick = _s.Tick; _s.Director.Demand.Failed(g); a.Log(_s.Tick, $"Gave up on raiding {the} for now: couldn't get a group together"); }
                    else if (a.Chat.Talkativeness > 0.15f)
                    {
                        _s.Chat.Post(a, ChatChannel.World, _s.Rng.Pick(new[] { $"lf {lair.MinParty - 1} for {the}", $"anyone up for {the}? need {lair.MinParty - 1}", $"lfg {the} raid, combat {rec - 8}+" }), 10);
                        _s.Chat.Propose(a, -1, ChatChannel.World, "raid", lair.Id);   // "I'm in" from the player gets a real party invite
                    }
                    trace.Add("looking for a raid group");
                    return new ActionState { Kind = ActionKind.Idle, Location = a.Location, EndTick = _s.Tick + _s.Rng.Range(400, 900), Reason = "looking for a raid group" };
                }
                party = _s.Groups.PartyOf(a);
            }
            trace.Add($"raid with a party of {party.Members.Count}");
            var act = PlanCombat(a, g.Monster, lair.Id, 0, trace);
            if (act != null && act.Kind == ActionKind.Fight && act.Location == lair.Id) act.Reason = "raiding the " + lair.Name;
            return act;
        }

        /// <summary>
        /// Leaders put a raid group together from online friends, clanmates and the merely willing (the human too, if
        /// they're friends or clanmates). Those who say yes drop what they're doing and head for the lair.
        /// </summary>
        bool GatherRaidParty(Adventurer a, LocationDef lair, List<string> trace)
        {
            int rec = Raids.RecommendedCombat(Db, lair);
            string purpose = "raid:" + lair.Id;
            // who can come along (they stay online past their usual time to see a raid through)
            bool CanCome(Adventurer o) => o.Online && o.World == a.World && o.CombatLevel >= rec - 8 && o.Delve == null && o.Action.Kind != ActionKind.Duel && Raids.Rested(_s, o)
 && GameRules.LocationAccessible(Db, o, lair.Id);
            // a member drops what they were doing and comes along
            void Bring(Adventurer o)
            {
                if (o.Current != null && o.Current.Kind == GoalKind.Raid && o.Current.Item == lair.Id && !IsComplete(o, o.Current)) return;
                var g = new Goal { Kind = GoalKind.Raid, Item = lair.Id, Monster = lair.Monsters[0].Monster, Target = 1, CreatedTick = _s.Tick, Reason = "joined " + a.Name + "'s raid" };
                _s.Actions.ReleaseNode(o);
                o.Action = new ActionState();
                o.Current = g; o.Goals.Add(g); o.GoalStartedTick = _s.Tick;
                _s.Director.Demand.Chosen(g);
                o.Log(_s.Tick, $"Joined {a.Name}'s raid on {lair.Name}");
                _s.Schedule(o, _s.Tick + _s.Rng.Range(2, 20));
            }
            Raids.Prune(_s, _s.Groups.PartyOf(a));
            var party = _s.Groups.PartyOf(a);
            if (party == null) party = _s.Groups.CreateParty(a, purpose);
            else if (party.Purpose != purpose)
            {
                // an ordinary party turning into a raid group: those who can come are asked along, the rest go their own way
                party.Purpose = purpose;
                foreach (var m in _s.Groups.Members(party).Where(m => m != a && !m.IsHuman).ToList())
                    if (CanCome(m)) Bring(m); else _s.Groups.Leave(m, "not up for the raid");
                party = _s.Groups.PartyOf(a) ?? _s.Groups.CreateParty(a, purpose);
                party.Purpose = purpose;
            }
            // a busy world isn't emptied into raid groups: once a quarter of it is raiding, nobody new is talked into one
            var (online, raiding) = RaidShare(a.World);
            bool room = raiding < Math.Max(10, online / 4);
            var pool = _s.OnlineIn(a.World).Where(o => o != a && o.PartyId == 0 && room && CanCome(o))
                .OrderByDescending(o => (a.Rel(o.Id).Friend ? 2f : 0f) + Math.Min(1.5f, a.Rel(o.Id).Outings * 0.3f) + (o.ClanId > 0 && o.ClanId == a.ClanId ? 1.5f : 0f) + a.Rel(o.Id).Affinity + o.P.Cooperation + _s.Rng.Value())
                .Take(12).ToList();
            foreach (var o in pool)
            {
                if (party.Members.Count >= Math.Min(Party.MaxSize, lair.MinParty + 1)) break;
                if (o.IsHuman && !(a.Rel(o.Id).Friend || (a.ClanId > 0 && a.ClanId == o.ClanId))) continue;
                if (!_s.Groups.Invite(a, o, party.Purpose, out _) || o.IsHuman) continue;
                Bring(o);
            }
            Diagnostics.RaidDiag.Note($"gather: pool {pool.Count}, party now {party.Members.Count}");
            if (party.Members.Count < lair.MinParty)
            {
                trace.Add($"couldn't find a raid group ({party.Members.Count}/{lair.MinParty})");
                // a human who was invited may still say yes: keep the party a little while; otherwise give up on it
                if (!_s.State.PartyInvites.Any(i => i.Party == party.Id)) _s.Groups.Disband(party);
                return false;
            }
            a.Log(_s.Tick, $"Put together a raid group for {lair.Name}: {string.Join(", ", _s.Groups.Members(party).Select(m => m.Name))}");
            if (a.Chat.Talkativeness > 0.2f) _s.Chat.Post(a, ChatChannel.Party, _s.Rng.Pick(new[] { "meet at the bastion", "ok lets do this", "everyone got food?", "gl all" }), 20);
            return true;
        }

        // ===================== lawless hunting =====================
        ActionState PlanHunt(Adventurer a, Goal g, List<string> trace)
        {
            string zone = g.Item;
            if (!Db.Locations.TryGetValue(zone ?? "", out var z)) return null;
            // gear up like for any fight there (food, supplies), against the zone's own monsters
            var mon = z.Monsters.FirstOrDefault()?.Monster;
            if (mon != null)
            {
                var prep = PlanCombat(a, mon, zone, 0, trace);
                if (prep == null) return null;
                if (prep.Kind != ActionKind.Fight || prep.Location != zone) return prep;
            }
            else { var go = GoTo(a, zone, "looking for a fight"); if (go != null) return go; }
            var targets = _s.OnlineIn(a.World).Where(b => b.Location == zone && Pvp.CanAttack(_s, a, b, out _)).ToList();
            g.Cycles++;
            if (targets.Count > 0)
            {
                // the best-loaded, least dangerous-looking target
                var t = targets.OrderByDescending(b => b.Inv.Slots.Sum(sl => (long)(Db.Item(sl.Id)?.Value ?? 1) * sl.Qty) / 2000f + (a.CombatLevel - b.CombatLevel) * 0.3f + _s.Rng.Value() * 2).First();
                trace.Add("attack " + t.Name);
                if (Pvp.Attack(_s, a, t, out _)) return a.Action;
            }
            trace.Add("nobody to fight yet");
            return new ActionState { Kind = ActionKind.Idle, Location = zone, EndTick = _s.Tick + _s.Rng.Range(600, 1500), Reason = "lurking in " + z.Name };   // 6-15 minutes at a time
        }

        // ===================== minigames =====================
        ActionState PlanMinigame(Adventurer a, Goal g, List<string> trace)
        {
            if (Db.Minigames.TryGetValue(g.Item ?? "", out var team) && team.Team) return PlanClash(a, team, g, trace);
            if (!Db.Minigames.TryGetValue(g.Item ?? "", out var mg) || !Db.Nodes.TryGetValue(mg.Node ?? "", out var n)) return null;
            var loc = MinigameLocation(mg);
            if (loc == null) return null;
            var act = PlanDelve(a, n, loc, $"gather:{n.Id}@{loc}", trace);
            if (act != null && act.Kind == ActionKind.Fight && act.DelveNode == n.Id) act.Reason = "playing " + mg.Name;
            return act;
        }

        /// <summary>
        /// Banner Clash: walk to the field, queue, wait for the match to fill (giving up after three long waits),
        /// then stand in it while the match engine plays it out. The engine decides who raids and who guards.
        /// </summary>
        ActionState PlanClash(Adventurer a, MinigameDef mg, Goal g, List<string> trace)
        {
            string loc = MinigameLocation(mg);
            if (loc == null) return null;
            var m = _s.Clash.MatchOf(a);
            if (m != null)
            {
                var f = ClashSystem.FighterOf(m, a.Id);
                trace.Add("in a match");
                string role = f.Out(_s.Tick) ? "knocked down" : f.Stance == 1 ? "raiding the " + ClashSystem.TeamName(1 - f.Team) + " banner" : "guarding the " + ClashSystem.TeamName(f.Team) + " banner";
                return new ActionState { Kind = ActionKind.Idle, Location = loc, EndTick = _s.Tick + 40, Reason = $"{mg.Name}: {role}", ActivityId = "minigame:" + mg.Id };
            }
            if (g.Failures >= (Pvpers.Is(a) ? 6 : 4))   // each long wait that ended without a match counts
            {
                _s.Clash.Leave(a, out _);
                g.Method = "gave-up";
                a.Log(_s.Tick, $"Gave up waiting for {mg.Name}: not enough players came");
                trace.Add("not enough players");
                return new ActionState { Kind = ActionKind.Idle, Location = a.Location, EndTick = _s.Tick + _s.Rng.Range(30, 120), Reason = "giving up on " + mg.Name };
            }
            if (!_s.Clash.Queued(a) && a.PartyId == 0)
            {
                // players gather where a match is forming: the human's queue first, then the longest, else the minigames world
                var here = _s.Clash.QueueFor(a.World)?.Ids.Count ?? 0;
                var best = _s.State.ClashQueues.Where(q => q.World != a.World && q.Ids.Count > here && CanHopTo(a, q.World))
                    .OrderByDescending(q => _s.Human != null && q.Ids.Contains(_s.Human.Id) ? 100 : q.Ids.Count).FirstOrDefault();
                int to = best?.World ?? (here == 0 ? Db.Worlds.FirstOrDefault(w => w.Focus == "minigames" && w.Id != a.World && CanHopTo(a, w.Id))?.Id ?? 0 : 0);
                if (to > 0)
                {
                    int from = a.World;
                    a.World = to; a.LastWorld = to;
                    a.Log(_s.Tick, $"Hopped World {from} → {to} (to play {mg.Name})");
                    _s.Publish(new SimEvent { Type = SimEventType.WorldHopped, Actor = a.Id, World = to, Value = from, Text = "to play " + mg.Name });
                    trace.Add($"hop to World {to}");
                }
            }
            if (a.Location != loc) { trace.Add("go to " + Db.LocName(loc)); return GoTo(a, loc, "off to play " + mg.Name); }
            if (!_s.Clash.Queued(a))
            {
                if (!_s.Clash.Join(a, out var why)) { trace.Add(why); return null; }
                trace.Add("joined the queue");
            }
            else if (g.Method == "waiting") g.Failures++;
            g.Method = "waiting";
            int n = _s.Clash.QueueFor(a.World)?.Ids.Count ?? 1;
            return new ActionState { Kind = ActionKind.Socialize, Location = loc, EndTick = _s.Tick + 300, Reason = $"waiting for {mg.Name} ({n} in the queue)", ActivityId = "social@" + loc };
        }

        bool CanHopTo(Adventurer a, int world)
        {
            var w = Db.Worlds.FirstOrDefault(x => x.Id == world);
            return w != null && !w.Pvp && w.FreshStartDays == 0 && WorldRules.CanEnter(_s, w, a, out _);
        }

        // ===================== meet-ups agreed in chat =====================
        /// <summary>
        /// A meet-up or trade agreed in chat is kept: walk to the place and wait there (for a trade, until it's done or
        /// expires; for a meet-up, until the agreed time runs out). When the human turns up for a meet-up, join their
        /// party and carry on together. Returns true while it's still the thing to do.
        /// </summary>
        bool KeepMeeting(Adventurer a)
        {
            string loc = a.PendingMeetLocation;
            _s.ById.TryGetValue(a.PendingMeetWith, out var who);
            bool offerPending = _s.State.Offers.Any(o => o.From == a.Id && o.Accepted && !o.Resolved);
            bool meetOn = a.PendingMeetUntil > _s.Tick && who != null && who.Online;
            if (!offerPending && !meetOn)
            {
                if (a.PendingMeetUntil > 0 && who != null && who.IsHuman && who.Online && a.Location == loc && who.Location != loc)
                    _s.Chat.Post(a, ChatChannel.Private, "waited a while, gotta go. another time!", 2, who.Id);
                ClearMeeting(a);
                return false;
            }
            if (a.Location != loc)
            {
                if (a.Action.Kind == ActionKind.Travel && a.Action.Location == loc) return true;
                _s.Actions.BeginTravel(a, loc, "meeting " + (who?.Name ?? "a friend"));
                return true;
            }
            if (offerPending) { a.Action = new ActionState { Kind = ActionKind.Idle, Location = loc, EndTick = _s.Tick + 20, Reason = "waiting to trade" }; return true; }
            if (who.IsHuman && who.World == a.World && who.Location == loc)
            {
                // they're here: team up
                ClearMeeting(a);
                var p = _s.Groups.PartyOf(who);
                if (a.PartyId == 0 && (p == null || p.Leader == who.Id && p.Members.Count < Party.MaxSize))
                {
                    _s.Groups.Join(a, p ?? _s.Groups.CreateParty(who));
                    _s.Chat.Post(a, ChatChannel.Private, _s.Rng.Pick(new[] { "hey! what's the plan?", "there you are, lead the way", "o/ ready when you are" }), 3, who.Id);
                    return FollowLeader(a);
                }
                _s.Chat.Post(a, ChatChannel.Private, "hey! good to see you", 3, who.Id);
                return false;
            }
            a.Action = new ActionState { Kind = ActionKind.Socialize, Location = loc, EndTick = _s.Tick + 30, Reason = "waiting for " + who.Name, ActivityId = "social@" + loc };
            return true;
        }

        static void ClearMeeting(Adventurer a) { a.PendingMeetWith = 0; a.PendingMeetLocation = null; a.PendingMeetUntil = 0; }

        // ===================== following a human leader =====================
        /// <summary>
        /// AI in the human's party go where the human goes and join in with what the human does: the same fight, the same
        /// kind of gathering at the same spot, the same craft at the same station. Each uses their own levels, tools and
        /// materials (a short bank or shop run nearby is fine); with nothing they can do there, they wait and keep you company.
        /// </summary>
        bool FollowLeader(Adventurer a)
        {
            var p = _s.Groups.PartyOf(a);
            if (p == null || p.Leader == a.Id || !_s.ById.TryGetValue(p.Leader, out var lead) || !lead.IsHuman || !lead.Online) return false;
            if (FavourFor(a, lead.Id) != null) return false;   // off doing what you asked; back with you once it's done
            if (lead.World != a.World)
            {
                // follow them to their world when they hop
                if (!CanHopTo(a, lead.World)) return false;
                int from = a.World;
                a.World = lead.World; a.LastWorld = lead.World;
                a.Log(_s.Tick, $"Hopped World {from} → {lead.World} (following {lead.Name})");
                _s.Publish(new SimEvent { Type = SimEventType.WorldHopped, Actor = a.Id, World = lead.World, Value = from, Text = "following " + lead.Name });
            }
            var la = lead.Action;
            string loc = lead.Delve != null ? lead.Delve.Location : la.Kind == ActionKind.Travel && la.Location != null ? la.Location : lead.Location;
            if (loc == null || !Db.Locations.ContainsKey(loc)) return false;
            var trace = new List<string> { "following " + lead.Name };
            ActionState Use(ActionState act, string reason, string shared)
            {
                if (act.Kind == ActionKind.Fight || act.Kind == ActionKind.Gather || act.Kind == ActionKind.Craft) act.Reason = reason;
                a.Action = act; a.PlanText = string.Join(" → ", trace); a.IdleWithLeaderSince = 0;
                if (shared != null && _s.Rng.Chance(0.08)) _s.Social.Interact(a, lead, 0.02f, shared);
                return act;
            }
            if (la.Kind == ActionKind.Fight && !Delving.IsDelve(la) && Db.Monsters.ContainsKey(la.Target ?? ""))
            {
                var act = PlanCombat(a, la.Target, la.Location, Raids.IsLair(Db, la.Location) ? 0 : 3, trace);
                if (act != null && Nearby(act, loc)) { Use(act, "fighting alongside " + lead.Name, $"fought {Db.Monsters[la.Target].Name.ToLower()}s together"); return true; }
                // their usual preparation (a food run to the Tradehall, a bank trip) would take them away from you: the monster goes for
                // whoever swung first, so they pitch in with what they carry rather than standing by and watching
                var md = Db.Monsters[la.Target];
                if (a.Location == la.Location && GameRules.CanFight(Db, a, md) && GameRules.HasKey(Db, a, la.Location) && a.Hitpoints > a.MaxHp * 0.3f)
                {
                    trace.Add("fight " + md.Name + " with what I have");
                    Use(new ActionState { Kind = ActionKind.Fight, Location = la.Location, Target = la.Target, Count = Raids.IsLair(Db, la.Location) ? 0 : 3, ActivityId = $"combat:{la.Target}@{la.Location}" },
                        "fighting alongside " + lead.Name, $"fought {md.Name.ToLower()}s together");
                    return true;
                }
            }
            // asked to go and kill something: a follower who's ready for it starts the fight (one who isn't waits to join yours)
            if (a.AskedFight != null && (_s.Tick > a.AskedFightUntil || !Db.Monsters.ContainsKey(a.AskedFight) || la.Kind == ActionKind.Fight && la.Target == a.AskedFight)) a.AskedFight = null;
            if (a.AskedFight != null && la.Kind != ActionKind.Fight && GameRules.ReadyToStart(Db, a, Db.Monsters[a.AskedFight]))
            {
                string spot = Db.LocationList.Where(l => l.Monsters.Any(m => m.Monster == a.AskedFight) && GameRules.LocationAccessible(Db, a, l.Id) && GameRules.HasKey(Db, a, l.Id) && !Raids.IsLair(Db, l.Id))
                    .OrderBy(l => Db.Distance(loc, l.Id)).Select(l => l.Id).FirstOrDefault();
                if (spot != null)
                {
                    trace.Add($"{lead.Name} asked me to kill {Db.Monsters[a.AskedFight].Name}s");
                    var act = PlanCombat(a, a.AskedFight, spot, 5, trace);
                    if (act != null) { Use(act, "starting on " + Db.Monsters[a.AskedFight].Name + "s for " + lead.Name, $"fought {Db.Monsters[a.AskedFight].Name.ToLower()}s together"); return true; }
                }
            }
            if (la.Kind == ActionKind.Gather && la.Location == loc && lead.Location == loc && Db.Nodes.TryGetValue(la.Target ?? "", out var node))
            {
                // the same rocks if they can, else something else of the same skill here, else anything here
                var options = Db.Locations[loc].Nodes.Select(n => Db.Nodes[n.Node]).Where(n => a.Skills.Level(n.Skill) >= n.Level)
                    .OrderByDescending(n => n.Id == node.Id).ThenByDescending(n => n.Skill == node.Skill).ThenByDescending(n => n.Level).Select(n => n.Id).Distinct().Take(4);
                foreach (var id in options)
                {
                    var t = new List<string>(trace);
                    var act = PlanGather(a, id, loc, 5, t, out bool impossible);
                    if (impossible || act == null || !Nearby(act, loc)) continue;
                    trace = t;
                    Use(act, $"{Db.Nodes[id].Skill} with {lead.Name}", $"went {Db.Skills[node.Skill].Name.ToLower()} together");
                    return true;
                }
            }
            if (la.Kind == ActionKind.Craft && la.Location == loc && lead.Location == loc && Db.Recipes.TryGetValue(la.Target ?? "", out var rc))
            {
                // the same recipe if they can, else the best one of that skill at the same station
                var options = Db.Recipes.Values.Where(r => r.Skill == rc.Skill && r.Station == rc.Station && GameRules.MeetsRecipe(a, r))
                    .OrderByDescending(r => r.Id == rc.Id).ThenByDescending(r => r.Level).Select(r => r.Id).Take(4);
                foreach (var id in options)
                {
                    var t = new List<string>(trace);
                    var act = PlanCraft(a, id, 5, t, out bool impossible, 0);
                    if (impossible || act == null || !Nearby(act, loc)) continue;
                    trace = t;
                    Use(act, $"{Db.Skills[rc.Skill].Name.ToLower()} with {lead.Name}", $"did some {Db.Skills[rc.Skill].Name.ToLower()} together");
                    return true;
                }
            }
            if (a.Location != loc)
            {
                if (!GameRules.LocationAccessible(Db, a, loc)) { Wait(a, a.Location, $"waiting for {lead.Name} (can't get in there)", trace); return true; }
                _s.Actions.BeginTravel(a, loc, "following " + lead.Name); a.PlanText = string.Join(" → ", trace);
                return true;
            }
            // nothing of yours they can join in with: they get on with something of their own close by, as real players do
            if (OwnThingNearby(a, lead, loc, trace)) { a.IdleWithLeaderSince = 0; return true; }
            // nothing for them here at all: they hang about a while, then head off (still friends, and happy to be asked again)
            if (a.IdleWithLeaderSince == 0) a.IdleWithLeaderSince = _s.Tick;
            else if (_s.Tick - a.IdleWithLeaderSince > 6 * Simulation.TicksPerMinute)
            {
                a.IdleWithLeaderSince = 0;
                _s.Chat.Post(a, ChatChannel.Party, ChatStyler.Pick(_s.Rng, new[] { "nothing for me to do here, I'll go train. shout if you need me!", "gonna go do my own thing for a bit, invite me again later", "I'll head off, nothing here for me. have fun!" }), 2);
                _s.Groups.Leave(a, "nothing for them to do there");
                return false;
            }
            Wait(a, loc, "keeping " + lead.Name + " company", trace);
            if (_s.Rng.Chance(0.05)) _s.Social.Interact(a, lead, 0.01f, "hung out at " + Db.LocName(loc));
            return true;
        }

        /// <summary>A follower who can't join in: something of their own at the leader's spot (or a short walk from it), not standing around.</summary>
        bool OwnThingNearby(Adventurer a, Adventurer lead, string loc, List<string> trace)
        {
            var here = Db.Locations[loc];
            foreach (var id in here.Nodes.Select(n => Db.Nodes[n.Node]).Where(n => a.Skills.Level(n.Skill) >= n.Level && a.Skills.Level(n.Skill) < 99)
                                         .OrderByDescending(n => n.Level).Select(n => n.Id).Distinct().Take(4))
            {
                var t = new List<string>(trace);
                var act = PlanGather(a, id, loc, 10, t, out bool impossible);
                if (impossible || act == null || !Nearby(act, loc)) continue;
                if (act.Kind == ActionKind.Gather || act.Kind == ActionKind.Craft) act.Reason = $"{Db.Skills[Db.Nodes[id].Skill].Name.ToLower()} near {lead.Name}";
                a.Action = act; a.PlanText = string.Join(" → ", t);
                return true;
            }
            foreach (var m in here.Monsters.Select(x => Db.Monsters[x.Monster]).Where(md => GameRules.CanFight(Db, a, md) && ContentDb.CombatLevelOf(md) <= a.CombatLevel)
                                         .OrderByDescending(ContentDb.CombatLevelOf).Take(2))
            {
                var t = new List<string>(trace);
                var act = PlanCombat(a, m.Id, loc, 5, t);
                if (act == null || !Nearby(act, loc)) continue;
                if (act.Kind == ActionKind.Fight) act.Reason = $"fighting {m.Name}s near {lead.Name}";
                a.Action = act; a.PlanText = string.Join(" → ", t);
                return true;
            }
            return false;
        }

        void Wait(Adventurer a, string loc, string reason, List<string> trace)
        {
            a.Action = new ActionState { Kind = ActionKind.Socialize, Location = loc, EndTick = _s.Tick + 25, Reason = reason, ActivityId = "social@" + loc };   // look again soon: the leader may start something
            a.PlanText = string.Join(" → ", trace);
        }

        /// <summary>Whether a step keeps a follower close: at the leader's spot, or a quick bank or shop run near it.</summary>
        bool Nearby(ActionState act, string loc) =>
            act.Location == null || act.Location == loc || Db.Distance(loc, act.Location) <= ContentDb.BankReach;
    }
}
