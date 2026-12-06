using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Sim
{
    /// <summary>
    /// Banner Clash: a team minigame on a field near Brackenford. Adventurers queue at the field; once enough are
    /// waiting on a world, they are split into two even teams (a snake draft by combat level). Each team has a banner.
    /// Raiders go to the enemy banner and hack at it; guards stay home and knock out the raiders who come for theirs.
    /// The first banner to fall loses; when time runs out, the side with more of its banner standing wins.
    ///
    /// Fights use the same attack and defence rolls as everything else, with the fighter's own gear and levels, but the
    /// match keeps its own life points: nobody dies, nothing is used up, and a knocked-out fighter is up again in
    /// a few seconds. Everyone earns points (more for the winners and for a big personal share) to spend with the herald.
    /// Only real adventurers ever play: an empty field stays empty.
    /// </summary>
    public class ClashSystem
    {
        public const string MinigameId = "banner_clash";
        public const int MinPlayers = 6, MinAfterWait = 4, MaxPlayers = 10;
        public const long WaitTicks = 300;                 // after 3 minutes, four will do
        public const long MatchTicks = 600, CountdownTicks = 10, KoTicks = 30, RaidWalk = 12, GuardWalk = 5, Linger = 200;
        public const long HeraldEvery = Simulation.TicksPerHour / 2;
        public const int BannerPerHit = 30;                // banner life points per fighter on the bigger side, per point of their average max hit
        public const int WinPoints = 40, LossPoints = 15, DrawPoints = 25, PersonalMax = 25;
        public const float BannerHitChance = 0.8f;

        readonly Simulation _s;
        public ClashSystem(Simulation s) { _s = s; }
        // counters for this session (diagnostics, not saved)
        public readonly Dictionary<string, int> LeftWhy = new Dictionary<string, int>();
        public int Started, BannersDown, TimeUps, Draws, Walkovers, Players, PointsPaid, Joins, MaxQueue, Dropped, HeraldCallsMade, HeraldInvited;
        ContentDb Db => _s.Db;
        long T => _s.Tick;

        public MinigameDef Def => Db.Minigames.TryGetValue(MinigameId, out var m) ? m : null;
        public string Field => Def?.Location;
        public static string TeamName(int team) => team == 0 ? "Gold" : "Azure";

        // ===================== lookups =====================
        public ClashMatch MatchOf(Adventurer a) => a == null ? null : _s.State.Clashes.FirstOrDefault(m => !m.Over && m.World == a.World && m.Fighters.Any(f => f.Id == a.Id));
        public bool InMatch(Adventurer a) => MatchOf(a) != null;
        public static ClashFighter FighterOf(ClashMatch m, int id) => m?.Fighters.FirstOrDefault(f => f.Id == id);
        public ClashQueue QueueFor(int world) => _s.State.ClashQueues.FirstOrDefault(q => q.World == world);
        public bool Queued(Adventurer a) => a != null && QueueFor(a.World)?.Ids.Contains(a.Id) == true;
        /// <summary>The match this adventurer is in, or the one they just finished (for the scoreboard).</summary>
        public ClashMatch Recent(Adventurer a) => a == null ? null : _s.State.Clashes.Where(m => m.World == a.World && m.Fighters.Any(f => f.Id == a.Id) && (!m.Over || T - m.OverTick < Linger))
            .OrderByDescending(m => m.StartTick).FirstOrDefault();

        bool CanPlay(Adventurer a, int world) => a != null && a.Online && a.World == world && a.Location == Field && a.Delve == null && a.Voyage == null
            && !(a.Action.Kind == ActionKind.Travel && a.Action.Location != Field) && a.Action.Kind != ActionKind.Teleport;

        // ===================== joining =====================
        public bool Join(Adventurer a, out string msg)
        {
            var mg = Def;
            if (mg == null) { msg = "There's no Banner Clash in this realm."; return false; }
            if (a.Location != mg.Location) { msg = $"Join {mg.Name} at {Db.LocName(mg.Location)}."; return false; }
            if (a.CombatLevel < mg.MinCombat) { msg = $"{mg.Name} is for combat level {mg.MinCombat} and up."; return false; }
            if (InMatch(a)) { msg = "You're already in a match."; return false; }
            if (a.Delve != null || a.Voyage != null) { msg = "Finish what you're doing first."; return false; }
            var q = QueueFor(a.World);
            if (q == null) { q = new ClashQueue { World = a.World, Since = T }; _s.State.ClashQueues.Add(q); }
            if (q.Ids.Contains(a.Id)) { msg = $"You're already waiting for the next match ({q.Ids.Count} waiting)."; return false; }
            if (q.Ids.Count == 0) q.Since = T;
            q.Ids.Add(a.Id);
            Joins++; MaxQueue = Math.Max(MaxQueue, q.Ids.Count);
            msg = $"You join the queue for {mg.Name}: {q.Ids.Count} waiting. A match starts with {MinPlayers}, or {MinAfterWait} after a short wait.";
            if (a.IsHuman) InviteNearby(a, q);
            return true;
        }

        public bool Leave(Adventurer a, out string msg)
        {
            var q = QueueFor(a.World);
            if (q != null && q.Ids.Remove(a.Id)) { msg = "You leave the queue."; return true; }
            var m = MatchOf(a);
            if (m != null)
            {
                m.Fighters.RemoveAll(f => f.Id == a.Id);
                a.Log(T, $"Left a {Def.Name} match before the end (no points)");
                msg = "You leave the match. Nobody earns points for a match they walk out of.";
                return true;
            }
            msg = "You aren't queued or playing.";
            return false;
        }

        /// <summary>
        /// A call to the field: nearby adventurers on that world hear it, and the competitive and the sociable come to
        /// play. They walk over like anyone else and queue when they get there, so a quiet world stays quiet.
        /// </summary>
        public int CallToField(int world, string caller, double range, int cap, double otherWorlds = 0)
        {
            var field = Db.Locations[Field];
            var q = QueueFor(world);
            int asked = 0;
            // the world's own players first; then (for the human's call) players nearby on other worlds, who hop over to play
            var pool = _s.OnlineIn(world).OrderBy(x => x.Id).ToList();
            if (otherWorlds > 0)
                pool.AddRange(_s.State.Adventurers.Where(x => x.Online && x.World != world && x.PartyId == 0 && WorldRules.CanEnter(_s, world, x)).OrderBy(x => x.Id));
            foreach (var a in pool)
            {
                if (a.IsHuman || q != null && q.Ids.Contains(a.Id) || a.Location == null || a.Delve != null || a.Voyage != null || a.CombatLevel < Math.Max(5, Def.MinCombat)) continue;
                var k = a.Action.Kind;
                if (k != ActionKind.Idle && k != ActionKind.Socialize && k != ActionKind.Gather && k != ActionKind.None) continue;
                if (Raids.Committed(_s, a) || a.PartyId > 0 || a.Current?.Kind == GoalKind.Raid || a.Current?.Kind == GoalKind.HuntPlayers) continue;
                if (a.Current?.Kind == GoalKind.Minigame && a.Current.Item == MinigameId) continue;
                if (!Db.Locations.TryGetValue(a.Location, out var l)) continue;
                double d = Math.Sqrt((l.X - field.X) * (l.X - field.X) + (l.Z - field.Z) * (l.Z - field.Z));
                bool away = a.World != world;
                if (d > (away ? Math.Min(range, 320) : range)) continue;
                double p = 0.2 + a.P.Competitiveness * 0.35 + a.P.Sociability * 0.25 + (Pvpers.Is(a) ? 0.4 : 0) - d / (range * 3);
                if (away) p *= otherWorlds;
                if (!_s.Rng.Chance(p)) continue;
                Invite(a, $"answering {caller}'s call for {Def.Name}");
                if (++asked >= cap) break;
            }
            return asked;
        }

        void InviteNearby(Adventurer h, ClashQueue q) => CallToField(h.World, h.Name, 700, MaxPlayers + 2, otherWorlds: 0.5);

        /// <summary>
        /// Every half hour the herald calls a match: on the minigames world, and on the busiest world where nothing is
        /// forming yet. Players nearby hear it, and some on other worlds hop over to play, the way a crowd gathers on a
        /// minigame world. Nobody is made up: if too few come, the queue simply doesn't fill.
        /// </summary>
        void HeraldCalls()
        {
            var worlds = Db.Worlds.Where(w => !w.Pvp && w.FreshStartDays == 0 && QueueFor(w.Id) == null && !_s.State.Clashes.Any(m => !m.Over && m.World == w.Id)).ToList();
            var picks = worlds.Where(w => w.Focus == "minigames").Take(1)
                .Concat(worlds.Where(w => w.Focus != "minigames").OrderByDescending(w => _s.OnlineCount(w.Id)).Take(1)).ToList();
            foreach (var w in picks)
            {
                if (_s.OnlineCount(w.Id) < 8 && w.Focus != "minigames") continue;
                int n = CallToField(w.Id, Def.Keeper, 320, MaxPlayers, otherWorlds: 0.4);
                if (n > 0) { HeraldCallsMade++; HeraldInvited += n; }
            }
        }

        /// <summary>Give an AI adventurer the goal of playing (they still have to walk there and queue).</summary>
        public void Invite(Adventurer a, string why)
        {
            var g = new Goal { Kind = GoalKind.Minigame, Item = MinigameId, Target = 1, CreatedTick = T, Reason = why };
            a.Goals.Add(g); if (a.Goals.Count > 8) a.Goals.RemoveAt(0);
            a.Current = g; a.GoalStartedTick = T;
            a.Log(T, $"New goal: {g.Describe(Db)} ({why})");
            _s.Actions.ReleaseNode(a);
            a.Action = new ActionState();
            _s.Schedule(a, T + _s.Rng.Range(1, 30));
        }

        // ===================== the clock =====================
        public void Tick()
        {
            var st = _s.State;
            if (T % HeraldEvery == 0 && Def != null && Db.Locations.ContainsKey(Field ?? "")) HeraldCalls();
            if (st.ClashQueues.Count == 0 && st.Clashes.Count == 0) return;
            if (Def == null) { st.ClashQueues.Clear(); st.Clashes.Clear(); return; }
            if (T % 10 == 0) foreach (var q in st.ClashQueues.ToList()) TickQueue(q);
            foreach (var m in st.Clashes) if (!m.Over) TickMatch(m);
            if (T % 100 == 0) st.Clashes.RemoveAll(m => m.Over && T - m.OverTick > Linger);
        }

        void TickQueue(ClashQueue q)
        {
            Dropped += q.Ids.RemoveAll(id => !_s.ById.TryGetValue(id, out var a) || !CanPlay(a, q.World) || InMatch(a));
            if (q.Ids.Count == 0) { _s.State.ClashQueues.Remove(q); return; }
            if (q.Ids.Count >= MinPlayers || (q.Ids.Count >= MinAfterWait && T - q.Since >= WaitTicks))
            {
                var ids = q.Ids.Take(MaxPlayers).ToList();
                q.Ids.RemoveRange(0, ids.Count);
                q.Since = T;
                Start(q.World, ids);
            }
        }

        // ===================== a match =====================
        public ClashMatch Start(int world, List<int> ids)
        {
            var players = ids.Select(id => _s.ById[id]).OrderByDescending(a => a.CombatLevel).ThenBy(a => a.Id).ToList();
            var m = new ClashMatch { Id = _s.State.NextClashId++, World = world, StartTick = T, EndTick = T + CountdownTicks + MatchTicks };
            for (int i = 0; i < players.Count; i++)
            {
                var a = players[i];
                int team = i % 4 == 0 || i % 4 == 3 ? 0 : 1;   // snake draft: 0 1 1 0 0 1 1 0...
                m.Fighters.Add(new ClashFighter { Id = a.Id, Team = team, MaxHp = a.MaxHp, Hp = a.MaxHp, ReadyTick = T + CountdownTicks + GuardWalk, NextAttackTick = T + CountdownTicks + a.Id % 4 });
            }
            // a banner stands up to a fair while against the fighters actually playing: sized by their hitting power
            int per = Math.Max(m.Fighters.Count(f => f.Team == 0), m.Fighters.Count(f => f.Team == 1));
            double hit = players.Average(a => { Ready(a, out var st, out var sp); return (double)GameRules.MaxHit(Db, a, st, sp); });
            m.BannerMax = (int)Math.Max(60, BannerPerHit * hit * per);
            m.Banner[0] = m.Banner[1] = m.BannerMax;
            // the bold raid, the steady guard: at least one of each where the side has the numbers
            for (int team = 0; team < 2; team++)
            {
                var side = m.Fighters.Where(f => f.Team == team && !_s.ById[f.Id].IsHuman).OrderByDescending(f => Boldness(_s.ById[f.Id])).ToList();
                int n = m.Fighters.Count(f => f.Team == team);
                int guards = n <= 1 ? 0 : Math.Max(1, n / 3);
                for (int i = 0; i < side.Count; i++)
                {
                    side[i].Stance = i >= side.Count - guards ? 2 : 1;
                    if (side[i].Stance == 1) side[i].ReadyTick = T + CountdownTicks + RaidWalk;
                }
            }
            _s.State.Clashes.Add(m);
            Started++; Players += m.Fighters.Count;
            foreach (var f in m.Fighters)
            {
                var a = _s.ById[f.Id];
                a.Log(T, $"{Def.Name} begins: on the {TeamName(f.Team)} side with {string.Join(", ", m.Fighters.Where(o => o.Team == f.Team && o != f).Select(o => _s.ById[o.Id].Name))}");
                if (a.IsHuman) _s.Player.Message = $"{Def.Name} begins! You fight for {TeamName(f.Team)}. Go to the enemy banner to raid it, or stand by your own to guard it.";
                else { a.Action.EndTick = Math.Min(a.Action.EndTick, T); _s.Schedule(a, T + 1); }   // stop waiting and start fighting
            }
            return m;
        }

        static float Boldness(Adventurer a) => a.P.Competitiveness + a.P.RiskTolerance + (Pvpers.Is(a) ? 0.6f : 0f) + (a.Id * 0.618f % 1f) * 0.3f;

        void TickMatch(ClashMatch m)
        {
            long t = T;
            // anyone who walked off, logged out or changed world is out of the match (and earns nothing)
            foreach (var f in m.Fighters.ToList())
                if (!_s.ById.TryGetValue(f.Id, out var a) || !CanPlay(a, m.World))
                {
                    m.Fighters.Remove(f);
                    a?.Log(t, $"Left a {Def.Name} match before the end");
                    if (a != null) { string why = !a.Online ? "offline" : a.World != m.World ? "hopped" : a.Location != Field ? "walked to " + a.Location + " (" + a.Action.Kind + ": " + a.Action.Reason + ")" : "delve/voyage"; LeftWhy[why] = LeftWhy.TryGetValue(why, out var c) ? c + 1 : 1; }
                }
            bool gold = m.Fighters.Any(f => f.Team == 0), azure = m.Fighters.Any(f => f.Team == 1);
            if (!gold || !azure) { End(m, gold ? 0 : azure ? 1 : -1, gold || azure ? $"the {TeamName(gold ? 1 : 0)} side left the field" : "everyone left"); return; }
            foreach (var f in m.Fighters)
                if (f.KoUntil > 0 && t >= f.KoUntil) { f.KoUntil = 0; f.Hp = f.MaxHp; f.ReadyTick = t + (f.Stance == 1 ? RaidWalk : GuardWalk); }
            if (t % 50 == 0) Rebalance(m);
            foreach (var f in m.Fighters.OrderBy(f => f.Id).ToList())
            {
                if (f.Stance == 0 || f.Out(t) || t < f.ReadyTick || t < f.NextAttackTick) continue;
                var a = _s.ById[f.Id];
                Ready(a, out var style, out var spell);
                int speed = style == CombatStyle.Magic ? spell?.Speed ?? 5 : a.Gear.Def(Db, EquipSlot.Weapon)?.AttackSpeed ?? 4;
                var foe = PickFoe(m, f);
                if (foe != null) { Strike(m, f, a, foe, style, spell); f.NextAttackTick = t + speed; continue; }
                if (f.Stance != 1) continue;   // a guard with nobody at the banner waits
                int enemy = 1 - f.Team;
                int dmg = _s.Rng.Chance(BannerHitChance) ? _s.Rng.Range(1, GameRules.MaxHit(Db, a, style, spell) + 1) : 0;
                dmg = Math.Min(dmg, m.Banner[enemy]);
                m.Banner[enemy] -= dmg; f.BannerDamage += dmg;
                f.AttackTick = t; f.AttackOn = -1; f.AttackDmg = dmg;
                f.NextAttackTick = t + speed;
                if (m.Banner[enemy] <= 0) { End(m, f.Team, $"{a.Name} brought down the {TeamName(enemy)} banner"); return; }
            }
            if (t >= m.EndTick)
            {
                int k0 = m.Fighters.Where(f => f.Team == 0).Sum(f => f.Kos), k1 = m.Fighters.Where(f => f.Team == 1).Sum(f => f.Kos);
                if (m.Banner[0] != m.Banner[1]) End(m, m.Banner[0] > m.Banner[1] ? 0 : 1, "time ran out with more of their banner standing");
                else if (k0 != k1) End(m, k0 > k1 ? 0 : 1, "time ran out; the banners were level, the knockouts were not");
                else End(m, -1, "time ran out with nothing between the sides");
            }
        }

        void Ready(Adventurer a, out CombatStyle style, out SpellDef spell)
        {
            // gear and levels count; ammunition and runes don't run out in a match (and none are used up)
            if (!GameRules.CombatReady(Db, a, out style, out spell, out _) || style == CombatStyle.Magic && spell == null)
            {
                spell = null;
                style = CombatStyle.Melee;
            }
        }

        /// <summary>
        /// Who a fighter swings at: guards take the raiders at their banner (the one they chose, else the weakest).
        /// Raiders hit the banner, unless they chose a guard or the guards outnumber them there (then clear the way first).
        /// </summary>
        ClashFighter PickFoe(ClashMatch m, ClashFighter f)
        {
            long t = T;
            bool Up(ClashFighter o) => !o.Out(t) && t >= o.ReadyTick;
            if (f.Stance == 2)
            {
                var raiders = m.Fighters.Where(o => o.Team != f.Team && o.Stance == 1 && Up(o)).ToList();
                if (raiders.Count == 0) return null;
                return raiders.FirstOrDefault(o => o.Id == f.Target) ?? raiders.OrderBy(o => o.Hp).ThenBy(o => o.Id).First();
            }
            if (f.Stance != 1) return null;
            var guards = m.Fighters.Where(o => o.Team != f.Team && o.Stance == 2 && Up(o)).ToList();
            if (guards.Count == 0) return null;
            var chosen = guards.FirstOrDefault(o => o.Id == f.Target);
            if (chosen != null) return chosen;
            if (_s.ById[f.Id].IsHuman) return null;   // you pick your own fights
            int mates = m.Fighters.Count(o => o.Team == f.Team && o.Stance == 1 && Up(o));
            return guards.Count > mates ? guards.OrderBy(o => o.Hp).ThenBy(o => o.Id).First() : null;
        }

        void Strike(ClashMatch m, ClashFighter f, Adventurer att, ClashFighter foe, CombatStyle style, SpellDef spell)
        {
            long t = T;
            var def = _s.ById[foe.Id];
            float ph = GameRules.HitChance(GameRules.AttackRoll(Db, att, style, spell), GameRules.DefenseRoll(Db, def, style));
            int dmg = _s.Rng.Chance(ph) ? _s.Rng.Range(0, GameRules.MaxHit(Db, att, style, spell) + 1) : 0;
            if (dmg > 0 && GameRules.Protected(Db, def, style)) dmg = (int)(dmg * 0.6f);
            dmg = Math.Min(dmg, foe.Hp);
            foe.Hp -= dmg; f.Damage += dmg;
            f.AttackTick = t; f.AttackOn = foe.Id; f.AttackDmg = dmg;
            foe.HitTick = t; foe.HitDmg = dmg;
            if (foe.Hp > 0) return;
            foe.KoUntil = t + KoTicks; foe.Downs++; f.Kos++;
            if (foe.Target == f.Id) foe.Target = -1;
            if (f.Target == foe.Id) f.Target = -1;
            if (def.IsHuman) _s.Player.Message = $"{att.Name} knocks you down! You'll be back on your feet in a few seconds, at your own banner.";
            else if (att.IsHuman) _s.Player.Message = $"You knock down {def.Name}!";
        }

        /// <summary>
        /// Every half-minute each side looks at the field: enough guards for the raiders coming at their banner
        /// (but never everyone), and the rest go raiding. The human's stance is theirs to choose.
        /// </summary>
        void Rebalance(ClashMatch m)
        {
            long t = T;
            for (int team = 0; team < 2; team++)
            {
                var side = m.Fighters.Where(f => f.Team == team).ToList();
                if (side.Count < 2) { foreach (var f in side.Where(f => f.Stance == 2 && !_s.ById[f.Id].IsHuman)) { f.Stance = 1; f.ReadyTick = t + RaidWalk; } continue; }
                int enemyRaiders = m.Fighters.Count(f => f.Team != team && f.Stance == 1);
                int need = Math.Max(1, Math.Min(side.Count - 1, (int)Math.Ceiling(enemyRaiders * 0.6)));
                // falling behind on the banners: one more guard
                if (m.Banner[team] < m.Banner[1 - team] - m.BannerMax / 5) need = Math.Min(side.Count - 1, need + 1);
                int guards = side.Count(f => f.Stance == 2);
                var ai = side.Where(f => !_s.ById[f.Id].IsHuman && !f.Out(t)).ToList();
                if (guards < need)
                {
                    var f = ai.Where(x => x.Stance != 2).OrderBy(x => Boldness(_s.ById[x.Id])).FirstOrDefault();
                    if (f != null) { f.Stance = 2; f.Target = -1; f.ReadyTick = t + GuardWalk; }
                }
                else if (guards > need + 1)
                {
                    var f = ai.Where(x => x.Stance == 2).OrderByDescending(x => Boldness(_s.ById[x.Id])).FirstOrDefault();
                    if (f != null) { f.Stance = 1; f.Target = -1; f.ReadyTick = t + RaidWalk; }
                }
            }
        }

        void End(ClashMatch m, int winner, string why)
        {
            long t = T;
            m.Winner = winner; m.OverTick = t; m.EndTick = Math.Min(m.EndTick, t);
            string verdict = winner < 0 ? "A draw" : $"{TeamName(winner)} wins";
            m.Result = $"{verdict}: {why}.";
            if (why.Contains("brought down")) BannersDown++; else if (why.StartsWith("time")) { if (winner < 0) Draws++; else TimeUps++; } else Walkovers++;
            var mg = Def;
            foreach (var f in m.Fighters)
            {
                if (!_s.ById.TryGetValue(f.Id, out var a)) continue;
                int personal = Math.Min(PersonalMax, f.Kos * 3 + f.BannerDamage / 15 + f.Damage / 30);
                bool won = winner == f.Team;
                f.Points = (winner < 0 ? DrawPoints : won ? WinPoints : LossPoints) + personal;
                a.Points[mg.Id] = Minigames.Points(a, mg.Id) + f.Points;
                PointsPaid += f.Points;
                a.Log(t, $"{mg.Name}: {(winner < 0 ? "a draw" : won ? "won" : "lost")} on the {TeamName(f.Team)} side ({f.Kos} knockouts, {f.BannerDamage} banner damage). +{f.Points} points");
                if (won)
                {
                    if (!a.History.Any(x => x.Text == "Won a match of " + mg.Name)) a.Milestone(t, "Won a match of " + mg.Name);
                    _s.Publish(new SimEvent { Type = SimEventType.MinigameWon, Actor = a.Id, Item = mg.Id, Value = f.Points, World = a.World, Location = mg.Location });
                }
                if (a.IsHuman) { _s.Player.Message = $"{m.Result} +{f.Points} points ({Minigames.Points(a, mg.Id)} in all): spend them with {mg.Keeper}."; continue; }
                if (a.Current != null && a.Current.Kind == GoalKind.Minigame && a.Current.Item == mg.Id) a.Current.Cycles++;
                Minigames.AiSpend(_s, a, mg);
                a.Action.EndTick = Math.Min(a.Action.EndTick, t);
                _s.Schedule(a, t + 1);
            }
        }

        // ===================== the human's choices =====================
        /// <summary>The client reports where you stand: 0 away from the banners, 1 at the enemy banner, 2 at your own.</summary>
        public void SetStance(Adventurer a, int stance)
        {
            var f = FighterOf(MatchOf(a), a.Id);
            if (f == null || f.Stance == stance) return;
            f.Stance = Math.Max(0, Math.Min(2, stance));
            f.Target = -1;
        }

        /// <summary>Pick a foe to fight (an adventurer id), or -1 to go back to the banner or the nearest raider.</summary>
        public bool SetTarget(Adventurer a, int foeId, out string msg)
        {
            var m = MatchOf(a);
            var f = FighterOf(m, a.Id);
            if (f == null) { msg = "You aren't in a match."; return false; }
            if (foeId < 0) { f.Target = -1; msg = f.Stance == 1 ? "You go back to the banner." : "You'll take whoever comes."; return true; }
            var foe = FighterOf(m, foeId);
            if (foe == null || foe.Team == f.Team) { msg = "They aren't on the other side."; return false; }
            if (f.Stance == 0) { msg = "Get to a banner first: raid theirs or guard yours."; return false; }
            bool reach = f.Stance == 1 ? foe.Stance == 2 : foe.Stance == 1;
            if (!reach) { msg = $"{_s.ById[foeId].Name} isn't within reach of you."; return false; }
            f.Target = foeId;
            msg = $"You go for {_s.ById[foeId].Name}.";
            return true;
        }
    }
}
