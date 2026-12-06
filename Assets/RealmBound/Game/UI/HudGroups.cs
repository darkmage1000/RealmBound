using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>Parties, clans, lawless-zone warnings, duels and minigame rewards on the HUD.</summary>
    public partial class Hud
    {
        InputField _clanNameInput;
        string _lastLoc;

        // ===================== the Group tab =====================
        void GroupTab()
        {
            var list = UiKit.ScrollList(_sideBody, out _);
            list.parent.GetComponent<RectTransform>().Fill();
            var row = new Color(0.13f, 0.11f, 0.09f, 0.9f);

            // ---- invitations ----
            var invites = _sim.Groups.InvitesFor(H).ToList();
            foreach (var inv in invites)
            {
                var i = inv;
                bool clanInv = i.Party < 0;
                string from = _sim.ById.TryGetValue(i.From, out var f) ? f.Name : "Someone";
                string what = clanInv ? $"join the clan {_sim.Groups.ClanById(-i.Party)?.Name}" : "join their party";
                UiKit.Label(list, $"<color=#ffd060>{from}</color> invites you to {what}.", 14).Size(36);
                var r = UiKit.Row(list, 30);
                UiKit.Button(r.transform, "Accept", () =>
                {
                    bool ok = clanInv ? _sim.Player.AcceptClanInvite(-i.Party) : _sim.Player.AcceptPartyInvite(i.Party);
                    Game(_sim.Player.Message); if (ok) Sfx.Play("quest", 0.5f);
                    RefreshSide(true);
                }, UiKit.PlayCol, 14);
                UiKit.Button(r.transform, "Decline", () => { _sim.Player.DeclineInvites(); Game(_sim.Player.Message); RefreshSide(true); }, null, 14);
            }

            // ---- party ----
            var party = _sim.Player.Party;
            UiKit.Label(list, party == null ? "Party" : $"Party ({party.Members.Count}/{Party.MaxSize})", 15, UiKit.Gold).Size(24);
            if (party == null)
                UiKit.Label(list, "You're not in a party. Invite a friend from Friends, right-click an adventurer, or ask in chat (\"come with me\", \"wanna mine together?\"). Party members follow you and join in with what you do. Raid lairs need a party of three or more.", 13, UiKit.Dim).Size(70);
            else
            {
                bool lead = party.Leader == H.Id;
                foreach (var m in _sim.Groups.Members(party).OrderByDescending(m => m.Id == party.Leader).ThenBy(m => m.Name))
                {
                    var mm = m;
                    var r = UiKit.Row(list, 30, 4);
                    string where = !m.Online ? "<color=#d06050>offline</color>" : m.World != H.World ? $"<color=#d0a050>World {m.World}</color>"
                                 : m.Location == H.Location ? "<color=#60d060>here</color>" : $"<color=#{UiKit.Hex(UiKit.Dim)}>{Db.LocName(m.Location)}</color>";
                    var lbl = UiKit.Label(r.transform, $"{(m.Id == party.Leader ? "<color=#ffd060>★</color> " : "")}{m.Name} <color=#80ff80>({m.CombatLevel})</color> {m.Hitpoints}/{m.MaxHp}hp · {where}", 13);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    lbl.raycastTarget = true;
                    lbl.gameObject.AddComponent<UiHover>().Tip = () => mm.IsHuman ? "You" : $"{mm.Name}: {mm.Action.Reason ?? mm.Current?.Describe(Db) ?? "online"}";
                    if (lead && m.Id != H.Id) UiKit.Button(r.transform, "Kick", () => { _sim.Player.KickFromParty(mm.Id); Game(_sim.Player.Message); RefreshSide(true); }, new Color(0.4f, 0.15f, 0.12f), 12).Size(26, 52);
                    // what they're up to, without needing a hover (phones have none)
                    if (!m.IsHuman && m.Online && !string.IsNullOrEmpty(m.Action.Reason))
                        UiKit.Label(list, "    " + m.Action.Reason, 12, UiKit.Dim).Size(18);
                }
                var lair = Db.LocationList.FirstOrDefault(l => l.MinParty > 0 && (party.Purpose == "raid:" + l.Id || l.Id == H.Location));
                if (lair != null)
                {
                    int here = _sim.Groups.PresentAt(party, H.World, lair.Id);
                    UiKit.Label(list, $"{lair.Name}: {here}/{lair.MinParty} of your party there (recommended combat {Raids.RecommendedCombat(Db, lair)}).", 13, UiKit.Dim).Size(36);
                }
                UiKit.Button(list, "Leave party", () => { _sim.Player.LeaveParty(); Game(_sim.Player.Message); RefreshSide(true); }, new Color(0.4f, 0.15f, 0.12f), 14).Size(30);
            }

            // ---- clan ----
            var clan = _sim.Player.Clan;
            if (clan != null)
            {
                var members = _sim.Groups.Members(clan).ToList();
                var myRank = _sim.Groups.RankOf(H);
                UiKit.Label(list, $"{clan.Name}", 16, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold).Size(24);
                UiKit.Label(list, (string.IsNullOrEmpty(clan.Motto) ? "" : $"<i>\"{clan.Motto}\"</i>\n") + $"{members.Count(m => m.Online)}/{members.Count} online · you are {myRank}\n"
                                + $"Clan XP {clan.Xp:N0} · raid kills {clan.RaidKills} · PvP kills {clan.PvpKills}", 13, UiKit.Dim).Size(56);
                foreach (var m in members.OrderByDescending(m => m.Online).ThenByDescending(m => clan.Members.First(x => x.Id == m.Id).Rank).ThenBy(m => m.Name).Take(40))
                {
                    var mm = m;
                    var rank = clan.Members.First(x => x.Id == m.Id).Rank;
                    var r = UiKit.Row(list, 26, 4);
                    string on = m.Online ? $"<color=#60d060>W{m.World}</color>" : "<color=#806050>off</color>";
                    var lbl = UiKit.Label(r.transform, $"{m.Name} <color=#{UiKit.Hex(UiKit.Dim)}>{rank}</color> {on}", 13);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    lbl.raycastTarget = true;
                    var hv = lbl.gameObject.AddComponent<UiHover>();
                    hv.Tip = () => mm.Online ? $"{mm.Name} (combat {mm.CombatLevel}, total {mm.Skills.Total(Db.Skills.Keys)})\n{Db.LocName(mm.Location)}" : $"{mm.Name} is offline";
                    if (!m.IsHuman) hv.OnRight = () => NameMenu(mm.Id);
                    if (myRank >= ClanRank.Officer && m.Id != H.Id && rank < myRank && rank < ClanRank.Officer)
                        UiKit.Button(r.transform, "Promote", () => { _sim.Player.SetClanRank(mm.Id, rank + 1); Game(_sim.Player.Message); RefreshSide(true); }, null, 11).Size(24, 64);
                }
                // ---- the clan hall ----
                var hallNow = GameRules.HallTier(Db, clan.HallTier);
                var hallNext = _sim.Groups.NextHall(clan);
                UiKit.Label(list, "Clan hall (Banner Halls, south of Brackenford)", 14, UiKit.Gold).Size(22);
                var hallText = new System.Text.StringBuilder();
                hallText.Append(hallNow == null ? "Not built yet." : $"{hallNow.Name}: {string.Join(" ", Db.ClanHallTiers.Where(t => t.Tier <= clan.HallTier).Select(t => t.Description))}");
                if (hallNext != null)
                {
                    hallText.Append($"\nNext — {hallNext.Name}: {hallNext.Description}\n");
                    hallText.Append($"Coins {clan.Coffers:N0}/{hallNext.Coins:N0}");
                    foreach (var m in hallNext.Materials)
                    {
                        int have = clan.Stock.TryGetValue(m.Item, out var hv2) ? hv2 : 0;
                        string colr = have >= m.Qty ? "#60d060" : "#e0c080";
                        hallText.Append($" · <color={colr}>{Db.ItemName(m.Item)} {Mathf.Min(have, m.Qty)}/{m.Qty}</color>");
                    }
                }
                UiKit.Label(list, hallText.ToString(), 12, UiKit.Dim).Size(hallNext != null ? 92 : 44);
                if (hallNext != null)
                {
                    var hr = UiKit.Row(list, 28, 4);
                    foreach (var amt in new long[] { 1000, 10000, 50000 })
                    {
                        long give = amt;
                        UiKit.Button(hr.transform, $"Give {give:N0}", () => { if (_sim.Player.DonateToClanHall(give)) Sfx.Play("coins", 0.6f); Game(_sim.Player.Message); RefreshSide(true); }, null, 11);
                    }
                    UiKit.Button(list, "Give materials (pack and bank)", () => { if (_sim.Player.GiveClanHallMaterials()) Sfx.Play("coins", 0.6f); Game(_sim.Player.Message); RefreshSide(true); }, null, 13).Size(28);
                }
                UiKit.Button(list, "Leave clan", () => { _sim.Player.LeaveClan(); Game(_sim.Player.Message); RefreshSide(true); }, new Color(0.4f, 0.15f, 0.12f), 14).Size(30);
            }
            else
            {
                UiKit.Label(list, "Clans", 15, UiKit.Gold).Size(24);
                int total = H.Skills.Total(Db.Skills.Keys);
                foreach (var c in _sim.State.Clans.OrderByDescending(c => c.Members.Count).Take(20))
                {
                    var cc = c;
                    var r = UiKit.Row(list, 30, 4);
                    int online = _sim.Groups.Members(c).Count(m => m.Online);
                    var lbl = UiKit.Label(r.transform, $"{c.Name} <color=#{UiKit.Hex(UiKit.Dim)}>{c.Members.Count}/{Clan.MaxSize} · {online} on{(c.MinTotal > 0 ? $" · total {c.MinTotal}+" : "")}</color>", 13);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    lbl.raycastTarget = true;
                    lbl.gameObject.AddComponent<UiHover>().Tip = () => $"{cc.Name}: \"{cc.Motto}\"\nClan XP {cc.Xp:N0}, raid kills {cc.RaidKills}";
                    bool can = c.Members.Count < Clan.MaxSize && total >= c.MinTotal;
                    UiKit.Button(r.transform, "Join", () => { if (_sim.Player.JoinClan(cc.Id)) Sfx.Play("quest", 0.5f); Game(_sim.Player.Message); RefreshSide(true); }, can ? UiKit.PlayCol : (Color?)null, 12).Size(26, 52);
                }
                if (_sim.State.Clans.Count == 0) UiKit.Label(list, "No clans yet in this realm.", 13, UiKit.Dim).Size(22);
                UiKit.Label(list, $"Found your own clan: a charter costs {Core.Social.GroupSystem.ClanCharterCost:N0} coins.", 13, UiKit.Dim).Size(36);
                var fr = UiKit.Row(list, 32, 4);
                _clanNameInput = UiKit.Input(fr.transform, "Clan name...", null, 14);
                _clanNameInput.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                _clanNameInput.characterLimit = 20;
                var input = _clanNameInput;
                UiKit.Button(fr.transform, "Found", () =>
                {
                    if (_sim.Player.FoundClan(input.text)) { Sfx.Play("levelup"); Banner($"You founded {input.text.Trim()}!", UiKit.Gold); }
                    Game(_sim.Player.Message); _clanNameInput = null; RefreshSide(true);
                }, UiKit.PlayCol, 13).Size(30, 70);
            }
        }

        /// <summary>The Group tab rebuilds now and then to stay current, but never while you're typing a clan name.</summary>
        bool GroupTabBusy => _clanNameInput != null && _clanNameInput.isFocused;

        // ===================== right-click options for other adventurers =====================
        public List<(string label, Action act)> GroupOptions(Adventurer a, string lbl)
        {
            var o = new List<(string, Action)>();
            if (a == null || a.IsHuman) return o;
            if (Pvp.IsLawless(Db, H.World, H.Location) && a.Online && a.Location == H.Location && a.World == H.World)
                o.Add(($"<color=#ff6050>Attack</color> {lbl}", () => { if (_sim.Player.AttackPlayer(a.Id)) Sfx.Play("hit", 0.6f); Game(_sim.Player.Message); }));
            // Banner Clash: go for one of the other side's fighters within reach
            var cm = _sim.Clash.MatchOf(H);
            var mine = ClashSystem.FighterOf(cm, H.Id); var theirs = ClashSystem.FighterOf(cm, a.Id);
            if (mine != null && theirs != null && theirs.Team != mine.Team)
                o.Add(($"<color=#ff6050>Fight</color> {lbl} <color=#ffd060>(Banner Clash)</color>", () => { _sim.Player.ClashTarget(a.Id); Game(_sim.Player.Message); }));
            if (H.PartyId == 0 || (H.PartyId != a.PartyId && _sim.Player.Party?.Leader == H.Id))
                o.Add(($"Invite {lbl} to your party", () => { _sim.Player.InviteToParty(a.Id); Game(_sim.Player.Message); }));
            if (H.ClanId > 0 && a.ClanId != H.ClanId && _sim.Groups.RankOf(H) >= ClanRank.Member)
                o.Add(($"Invite {lbl} to {_sim.Player.Clan.Name}", () => { _sim.Player.InviteToClan(a.Id); Game(_sim.Player.Message); }));
            return o;
        }

        // ===================== warnings, duels, events =====================
        void GroupFrame()
        {
            if (H.Location == _lastLoc) return;
            string prev = _lastLoc; _lastLoc = H.Location;
            if (prev == null) return;
            if (Pvp.IsLawless(Db, H.World, H.Location) && !Pvp.IsLawless(Db, H.World, prev))
            {
                Banner("Lawless land: other adventurers can attack you here!", UiKit.Red);
                Game($"<color=#ff6050>You enter {Db.LocName(H.Location)}. Adventurers within {Pvp.LevelRange} combat levels of you may attack, and whoever wins takes the loser's pack (worn gear is kept).</color>");
                Sfx.Play("hit", 0.4f);
            }
            else if (!Pvp.IsLawless(Db, H.World, H.Location) && Pvp.IsLawless(Db, H.World, prev)) Game("You leave the lawless lands. You're safe from other adventurers again.");
            if (Raids.IsLair(Db, H.Location))
            {
                var lair = Db.Locations[H.Location];
                Game($"<color=#70c0ff>{lair.Name}: a raid lair. Its boss needs a party of {lair.MinParty} or more here (recommended combat {Raids.RecommendedCombat(Db, lair)}).</color>");
            }
        }

        string DuelLine()
        {
            int id = Pvp.Opponent(H.Action);
            if (id < 0 || !_sim.ById.TryGetValue(id, out var b)) return null;
            return $"<color=#ff6050>Fighting {b.Name} (level-{b.CombatLevel}) · their life points {b.Hitpoints}/{b.MaxHp}</color>";
        }

        void GroupEvent(SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.PlayerKilled:
                    if (e.Actor == H.Id && _sim.ById.TryGetValue(e.Other, out var loser)) { Banner($"You defeated {loser.Name}!", UiKit.Gold); Game(_sim.Player.Message); Sfx.Play("levelup", 0.6f); }
                    else if (e.Other == H.Id) Game(_sim.Player.Message);   // the controller handles the respawn like any death
                    break;
                case SimEventType.RaidCleared:
                    if (e.World == H.World && e.Location == H.Location && (e.Actor == H.Id || (e.Text ?? "").Split(new[] { ", " }, StringSplitOptions.None).Contains(H.Name)))
                    { Banner($"Raid cleared: {Db.Monsters[e.Monster].Name}!", UiKit.Gold); Sfx.Play("quest"); }
                    break;
                case SimEventType.MinigameWon:
                    if (e.Actor == H.Id) { Banner($"{Db.Minigames[e.Item].Name} complete!", UiKit.Gold); Sfx.Play("quest"); }
                    break;
            }
        }

        // ===================== minigame rewards =====================
        public void OpenMinigameRewards(string id)
        {
            if (!Db.Minigames.TryGetValue(id ?? "", out var mg)) return;
            RectTransform list = null; Text pts = null;
            OpenWindow(mg.Name + " rewards", new Vector2(560, 120 + mg.Rewards.Count * 50), body =>
            {
                pts = UiKit.Label(body, "", 15, UiKit.Gold); pts.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -44), Vector2.zero);
                list = UiKit.ScrollList(body, out _);
                ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -48));
            }, () =>
            {
                if (list == null) return;
                int have = _sim.Player.MinigamePoints(id);
                pts.text = $"You have {have} points. {mg.Description}";
                string sig = have + "|" + H.Inv.FreeSlots;
                if (list.name == sig) return;
                list.name = sig;
                UiKit.Clear(list);
                for (int i = 0; i < mg.Rewards.Count; i++)
                {
                    int idx = i; var r = mg.Rewards[i]; var d = Db.Item(r.Item);
                    var row = UiKit.Row(list, 44, 6);
                    var icon = UiKit.Rect("i", row.transform).gameObject.AddComponent<Image>(); icon.sprite = Icons.For(d); icon.preserveAspect = true; icon.Size(40, 40);
                    var lbl = UiKit.Label(row.transform, $"{(r.Qty > 1 ? r.Qty + "x " : "")}{d.Name}\n<color=#ffd060>{r.Cost} points</color>", 14);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    lbl.raycastTarget = true; lbl.gameObject.AddComponent<UiHover>().Tip = () => ItemTip(r.Item);
                    UiKit.Button(row.transform, "Buy", () => { if (_sim.Player.BuyMinigameReward(id, idx)) Sfx.Play("coins"); Game(_sim.Player.Message); list.name = ""; },
                        have >= r.Cost ? UiKit.PlayCol : (Color?)null, 13).Size(40, 70);
                }
            });
        }
    }
}
