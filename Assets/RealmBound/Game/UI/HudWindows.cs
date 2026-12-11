using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.App;
using RealmBound.Game.Audio;
using RealmBound.Game.Render;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    public partial class Hud
    {
        RectTransform _window; Action _windowRefresh;
        bool _bankOpen; string _shopOpen;

        void OpenWindow(string title, Vector2 size, Action<RectTransform> build, Action refresh = null)
        {
            CloseAllWindows();
            var body = UiKit.Window(_canvas, title, size, out _, CloseAllWindows);
            _window = (RectTransform)body.parent;
            build(body);
            _windowRefresh = refresh;
        }

        public void CloseAllWindows()
        {
            CloseContextMenu();
            if (_window) Destroy(_window.gameObject);
            // closing the window walks away from an open trade
            if (_tradeOpen && _sim.Player.Trade != null && _sim.Player.Trade.Open) _sim.Player.TradeClose();
            _window = null; _windowRefresh = null; _bankOpen = false; _tradehall = null; _shopOpen = null; _tradeOpen = false;
            Tooltip.Hide();
        }

        void RefreshWindows()
        {
            // walking away closes counters, like any MMO
            if ((_bankOpen || _tradehall != null || _shopOpen != null) && _player.GetComponent<UnityEngine.AI.NavMeshAgent>().velocity.sqrMagnitude > 1f) { CloseAllWindows(); return; }
            _windowRefresh?.Invoke();
        }

        public void ShowMessageWindow(string title, string text)
        {
            OpenWindow(title, new Vector2(560, 440), body =>
            {
                var list = UiKit.ScrollList(body, out _);
                ((RectTransform)list.parent).Fill();
                var t = UiKit.Label(list, text, 16, UiKit.TextCol, TextAnchor.UpperLeft);
                t.Size(Mathf.Max(380, 22 * (text.Length / 55 + text.Split('\n').Length)));
            });
        }

        // ===================== bank =====================
        public void OpenBank()
        {
            RectTransform grid = null; Text info = null;
            string title = H.Location != null && Db.Locations.TryGetValue(H.Location, out var here) && (here.Bank || here.Exchange)
                ? (here.Name.Contains("Bank") ? here.Name : "Bank · " + here.Name) : "Bank";   // shared vault, named for where you stand
            OpenWindow(title, new Vector2(640, 520), body =>
            {
                _bankOpen = true;
                info = UiKit.Label(body, "", 14, UiKit.Dim); info.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24), Vector2.zero);
                var list = UiKit.ScrollContent(body, out _);
                ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 44), new Vector2(0, -28));
                var gl = list.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(64, 58); gl.spacing = new Vector2(4, 4); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 9;
                grid = list;
                var btns = UiKit.Rect("btns", body).Anchor(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 38));
                var hl = btns.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 6; hl.childControlWidth = true; hl.childForceExpandWidth = true; hl.childControlHeight = true;
                UiKit.Button(btns, "Deposit inventory", () => { _sim.Player.DepositAll(); Sfx.Play("coins", 0.4f); });
                UiKit.Button(btns, "Deposit gear", () => { foreach (EquipSlot s in Enum.GetValues(typeof(EquipSlot))) if (H.Gear.Get(s) != null && GameRules.Unequip(_sim, H, s)) { } _sim.Player.DepositAll(); });
            }, () =>
            {
                if (grid == null) return;
                info.text = $"{H.Bank.UsedSlots} item types stored · {H.Bank.Count("coins"):N0} coins · click to withdraw (right-click: withdraw all)";
                string sig = string.Join(",", H.Bank.Slots.Select(s => s.Id + s.Qty));
                if (grid.name == sig) return;
                grid.name = sig;
                UiKit.Clear(grid);
                foreach (var s in H.Bank.Slots)
                {
                    var st = s;
                    var bg = UiKit.Panel(grid, "slot", new Color(0.13f, 0.11f, 0.09f, 0.9f), false);
                    var icon = UiKit.Rect("i", bg.transform).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44, 44)).gameObject.AddComponent<Image>();
                    icon.sprite = Icons.For(Db.Item(s.Id)); icon.preserveAspect = true; icon.raycastTarget = false;
                    var q = UiKit.Label(bg.transform, UiKit.Coins(s.Qty), 12, new Color(1, 1, 0.4f), TextAnchor.UpperLeft); q.rectTransform.Fill(2);
                    var h = bg.gameObject.AddComponent<UiHover>();
                    h.Tip = () => ItemTip(st.Id);
                    h.OnLeft = () => { if (!_sim.Player.Withdraw(st.Id, 1)) Game("Your inventory is full."); };
                    h.OnRight = () => { if (!_sim.Player.Withdraw(st.Id, H.Bank.Count(st.Id))) Game("Your inventory is full."); };
                }
            });
        }

        // ===================== shop =====================
        public void OpenShop(string shopId)
        {
            var shop = Db.Shops[shopId];
            RectTransform list = null;
            OpenWindow(shop.Name, new Vector2(680, 600), body =>
            {
                _shopOpen = shopId;
                var hint = UiKit.Label(body, shop.BuysAnything ? "Select a tradeable item in your pack to sell it for at least 1 coin." : "Select a stocked item in your pack to sell it back.", 13, UiKit.Dim);
                hint.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -22), Vector2.zero);
                list = UiKit.ScrollList(body, out _, 10);   // well apart: a tap meant for one item can't land on the next
                ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -26));
            }, () =>
            {
                if (list == null) return;
                string sig = string.Join(",", _sim.State.ShopStock[shopId].Select(s => $"{s.Key}:{s.Value}"));
                if (list.name == sig) return;
                list.name = sig;
                UiKit.Clear(list);
                foreach (var st in _sim.State.ShopStock[shopId].Keys.ToList())
                {
                    var item = st; var d = Db.Item(item);
                    int stock = _sim.Shops.Stock(shopId, item);
                    int price = _sim.Shops.SellPrice(shop, item);
                    var row = UiKit.Row(list, 68, 12);
                    row.padding = new RectOffset(6, 6, 4, 4);
                    row.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.05f);   // each item on its own band
                    var icon = UiKit.Rect("i", row.transform).gameObject.AddComponent<Image>(); icon.sprite = Icons.For(d); icon.preserveAspect = true; icon.Size(56, 56);
                    var lbl = UiKit.Label(row.transform, $"{d.Name}  <color=#{UiKit.Hex(UiKit.Dim)}>x{stock}</color>\n<color=#ffd060>{price:N0} coins</color>", 17);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    lbl.raycastTarget = true; lbl.gameObject.AddComponent<UiHover>().Tip = () => ItemTip(item);
                    foreach (var n in new[] { 1, 10 })
                    {
                        int nn = n;
                        UiKit.Button(row.transform, $"Buy {n}", () => { if (_sim.Player.Buy(shopId, item, nn) > 0) Sfx.Play("coins"); else Game(_sim.Player.Message); list.name = ""; }, null, 18).Size(60, 104);
                    }
                }
            });
        }

        TradehallWindow _tradehall;

        public void OpenExchange()
        {
            OpenWindow("The Tradehall — one market shared by every world", new Vector2(1000, 660), body =>
            {
                _tradehall = body.gameObject.AddComponent<TradehallWindow>();
                _tradehall.Init(_sim, Game);
            }, () => _tradehall.Refresh());
        }

        // ===================== dialogue (NPCs & quests) =====================
        public void OpenDialogue(string npcId, string loc)
        {
            var npc = Db.Npcs[npcId];
            OpenWindow(npc.Name, new Vector2(620, 380), body =>
            {
                var text = UiKit.Label(body, "", 17, UiKit.TextCol, TextAnchor.UpperLeft); text.rectTransform.Anchor(new Vector2(0, 0.42f), Vector2.one, new Vector2(8, 0), new Vector2(-8, -4));
                var opts = UiKit.Rect("opts", body).Anchor(Vector2.zero, new Vector2(1, 0.4f));
                var vl = opts.gameObject.AddComponent<VerticalLayoutGroup>(); vl.spacing = 4; vl.childControlHeight = false; vl.childForceExpandHeight = false; vl.childControlWidth = true;
                string lines = $"<color=#ffd060>{npc.Name}</color> <color=#{UiKit.Hex(UiKit.Dim)}>({npc.Role})</color>\n\n{npc.Greeting}";
                // tutors hand out free starter supplies
                if (npc.Supplies.Count > 0)
                {
                    var sb = UiKit.Button(opts, "Ask for starter supplies", () =>
                    {
                        bool ok = _sim.Player.TakeSupplies(npcId);
                        if (ok) Sfx.Play("coins", 0.5f);
                        text.text = $"<color=#ffd060>{npc.Name}</color>\n\n{(ok ? "<color=#60d060>" : "<color=#d0a060>")}{_sim.Player.Message}</color>";
                    }, new Color(0.14f, 0.2f, 0.12f), 15);
                    sb.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                    sb.GetComponent<RectTransform>().sizeDelta = new Vector2(0, 34);
                    var skills = npc.Supplies.Where(x => x.Skill != null).Select(x => Db.Skills[x.Skill].Name).Distinct().ToList();
                    lines += $"\n\n<color=#{UiKit.Hex(UiKit.Dim)}>Free starter kit while your {string.Join(" or ", skills)} level is low.</color>";
                }
                // quests this npc is involved in
                foreach (var q in Db.QuestList)
                {
                    var status = _sim.Quests.Status(H, q.Id);
                    var step = _sim.Quests.CurrentStep(H, q.Id);
                    bool starts = q.StartNpc == npcId && status == QuestStatus.NotStarted;
                    bool stepHere = step != null && step.Npc == npcId;
                    if (!starts && !stepHere && q.Repeatable && q.StartNpc == npcId && status == QuestStatus.Completed)
                    {
                        lines += $"\n\n<color=#{UiKit.Hex(UiKit.Dim)}>{q.Name}: no new contract for {Simulation.Duration(_sim.Quests.CooldownLeft(H, q.Id))}.</color>";
                        continue;
                    }
                    if (!starts && !stepHere) continue;
                    var qq = q;
                    var b = UiKit.Button(opts, starts ? $"{(q.Repeatable ? "Contract" : "Ask about")}: {q.Name}" : $"{q.Name}: {step.Journal}", () =>
                    {
                        if (starts)
                        {
                            if (!_sim.Quests.MeetsRequirements(H, qq, out var why)) { text.text = $"<color=#ffd060>{npc.Name}</color>\n\n{qq.Summary}\n\n<color=#d06050>{why}</color>"; return; }
                        }
                        bool ok = _sim.Player.QuestInteract(qq.Id, loc);
                        var st2 = _sim.Quests.CurrentStep(H, qq.Id);
                        var dlg = starts ? qq.Steps[0].Dialogue : step.Dialogue;
                        string body2 = string.Join("\n", dlg ?? new List<string>());
                        if (!ok) body2 += $"\n\n<color=#d06050>{_sim.Player.Message}</color>";
                        else if (H.QuestDone(qq.Id)) body2 += $"\n\n<color=#60d060>Quest complete!</color>";
                        else if (st2 != null) body2 += $"\n\n<color=#ffe060>{st2.Journal}</color>\n<size=13><color=#c8d8e8>{_sim.Quests.StepHint(H, qq.Id)}</color></size>";
                        text.text = $"<color=#ffd060>{npc.Name}</color>\n\n{(starts ? qq.Summary + "\n\n" : "")}{body2}";
                    }, new Color(0.2f, 0.17f, 0.12f), 15);
                    b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                    b.GetComponent<RectTransform>().sizeDelta = new Vector2(0, 34);
                }
                var close = UiKit.Button(opts, "Goodbye.", CloseAllWindows, null, 15);
                close.GetComponent<RectTransform>().sizeDelta = new Vector2(0, 34);
                text.text = lines;
            });
        }

        // ===================== crafting =====================
        public void OpenCraft(string station, string loc, string usingItem)
        {
            var recipes = _sim.Player.RecipesAt(station, usingItem);
            string title = station != null ? Characters.ActivityAnim.Pretty(station) : $"Use {Db.ItemName(usingItem)}";
            OpenWindow(title, new Vector2(600, 520), body =>
            {
                var list = UiKit.ScrollList(body, out _);
                ((RectTransform)list.parent).Fill();
                if (recipes.Count == 0) UiKit.Label(list, "Nothing can be made here.", 15, UiKit.Dim).Size(30);
                foreach (var r in recipes)
                {
                    var rc = r;
                    int lvl = H.Skills.Level(r.Skill);
                    bool can = lvl >= r.Level;
                    int have = GameRules.MaxCraftable(H, r, H.Inv);
                    var outItem = r.Outputs.Count > 0 ? Db.Item(r.Outputs[0].Item) : Db.Item(r.Inputs[0].Item);
                    var row = UiKit.Row(list, 48, 6);
                    var icon = UiKit.Rect("i", row.transform).gameObject.AddComponent<Image>(); icon.sprite = Icons.For(outItem); icon.preserveAspect = true; icon.Size(44, 44);
                    string inputs = string.Join(", ", r.Inputs.Select(i => $"{i.Qty} {Db.ItemName(i.Item)}")) + (r.CoinCost > 0 ? $", {r.CoinCost} coins" : "") + (r.Tool != null ? $" · needs {r.Tool}" : "");
                    var lbl = UiKit.Label(row.transform, $"{(can ? "" : "<color=#d06050>")}{(r.Outputs.Count > 0 ? outItem.Name + (r.Outputs[0].Qty > 1 ? " x" + r.Outputs[0].Qty : "") : Db.Pretty(r))} — {Db.Skills[r.Skill].Name} {r.Level}{(can ? "" : "</color>")}  <color=#{UiKit.Hex(UiKit.Dim)}>{r.Xp} xp</color>\n<size=12>{inputs}</size>", 14);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    foreach (var (label, n) in new[] { ("1", 1), ("5", 5), ("All", 0) })
                    {
                        int nn = n;
                        UiKit.Button(row.transform, label, () => { if (_sim.Player.StartCraft(rc.Id, nn, loc)) CloseAllWindows(); else Game(_sim.Player.Message); }, can && have > 0 ? UiKit.PlayCol : UiKit.ButtonCol, 14).Size(44, 54);
                    }
                }
            });
        }

        // ===================== waystones =====================
        public void OpenWaystones(string from)
        {
            var stones = Db.LocationList.Where(l => l.Id != from && GameRules.HasWaystone(Db, H, l.Id)).OrderBy(l => l.Id == GameRules.HouseLocation ? -1 : Db.Distance(from, l.Id)).ToList();
            OpenWindow("Waystone", new Vector2(560, 120 + stones.Count * 54), body =>
            {
                var list = UiKit.ScrollList(body, out _);
                ((RectTransform)list.parent).Fill();
                UiKit.Label(list, $"The keeper charges a fee for each journey. You have {H.Coins:N0} coins (pack and bank).", 14, UiKit.Dim).Size(26);
                foreach (var l in stones)
                {
                    var dest = l;
                    int fee = GameRules.WaystoneFee(Db, from, dest.Id);
                    bool can = H.Coins >= fee;
                    var row = UiKit.Row(list, 46, 6);
                    var icon = UiKit.Rect("i", row.transform).gameObject.AddComponent<Image>();
                    MapIcons.SetLocationIcon(icon, Db, dest, MapIcons.KindFor(Db, dest)); icon.Size(36, 36);
                    var lbl = UiKit.Label(row.transform, $"<b>{dest.Name}</b>\n<size=12><color=#{UiKit.Hex(UiKit.Dim)}>{Db.Distance(from, dest.Id):0} m away{(dest.DangerLevel > H.CombatLevel ? " · <color=#ff7060>dangerous</color>" : "")}</color></size>", 15);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    UiKit.Button(row.transform, fee == 0 ? "Free" : $"{fee:N0} coins", () =>
                    {
                        if (_sim.Player.Teleport(dest.Id))
                        {
                            CloseAllWindows();
                            var L = GameApp.I.Layout;
                            if (dest.Id == GameRules.HouseLocation && RealmBound.Game.World.HearthfieldView.I != null) _player.WarpTo(RealmBound.Game.World.HearthfieldView.I.PortalLanding);
                            else
                            {
                                var stone = L.StationPos(dest.Id, GameRules.Waystone);
                                var toCentre = L.Center(dest.Id) - stone; toCentre.y = 0;   // step off toward the open centre, never into a building
                                _player.WarpTo(stone + (toCentre.sqrMagnitude > 0.01f ? toCentre.normalized * 2.2f : new Vector3(2.2f, 0, 0)));
                            }
                            Sfx.Play("quest", 0.6f);
                        }
                        Game(_sim.Player.Message);
                    }, can ? UiKit.PlayCol : UiKit.ButtonCol, 14).Size(40, 120);
                }
            });
        }

        // ===================== your house (Construction) =====================
        public void OpenHouse()
        {
            var furniture = Db.Recipes.Values.Where(GameRules.IsFurniture).OrderBy(r => r.Level).ToList();
            OpenWindow("Your house", new Vector2(600, 560), body =>
            {
                var list = UiKit.ScrollList(body, out _);
                ((RectTransform)list.parent).Fill();
                if (H.House == null)
                {
                    UiKit.Label(list, $"You don't own a house yet. A deed at Hearthfield Lots costs {GameRules.HouseCost:N0} coins (the coins leave the realm). Furniture you then build at the build spot in your house stays there.", 15, UiKit.TextCol).Size(70);
                    UiKit.Button(list, $"Buy a deed ({GameRules.HouseCost:N0} coins)", () => { if (_sim.Player.BuyHouse()) { Sfx.Play("quest", 0.7f); OpenHouse(); } Game(_sim.Player.Message); }, H.Coins >= GameRules.HouseCost ? UiKit.PlayCol : UiKit.ButtonCol, 16).Size(44);
                }
                else UiKit.Label(list, $"Built {H.House.Furniture.Count} of {furniture.Count} pieces. Use the build spot in your house (planks, nails and a hammer) — each piece stays once built, and rebuilding still trains Construction.", 14, UiKit.Dim).Size(48);
                foreach (var r in furniture)
                {
                    bool built = H.House != null && H.House.Furniture.Contains(r.Id);
                    bool can = H.Skills.Level(r.Skill) >= r.Level;
                    var row = UiKit.Row(list, 46, 6);
                    string perk = r.Furniture == "decor" ? "decoration" : GameRules.FurniturePerk(r.Furniture);
                    var lbl = UiKit.Label(row.transform, $"{(built ? "<color=#70e070>Built</color> · " : "")}<b>{r.Name}</b>  <color=#{UiKit.Hex(can ? UiKit.Dim : UiKit.Red)}>Construction {r.Level}</color>\n<size=12><color=#{UiKit.Hex(UiKit.Dim)}>{perk} · {string.Join(", ", r.Inputs.Select(i => $"{i.Qty} {Db.ItemName(i.Item)}"))}</color></size>", 15);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                }
            });
        }

        // ===================== inspect another adventurer =====================
        public void OpenInspect(int id)
        {
            if (!_sim.ById.TryGetValue(id, out var a)) return;
            OpenWindow(a.Name, new Vector2(560, 560), body =>
            {
                var list = UiKit.ScrollList(body, out _);
                ((RectTransform)list.parent).Fill();
                string online = a.Online ? $"<color=#60d060>Online in World {a.World}</color> at {Db.LocName(a.Location)}" : $"<color=#d06050>Offline</color> (last seen {Simulation.Duration(_sim.Tick - a.LastLogoutTick)} ago)";
                var rel = a.Rel(H.Id);
                string text = $"<b><color=#ffd060>{a.Name}</color></b>   Combat {a.CombatLevel} · Total level {a.Skills.Total(Db.Skills.Keys)}{(a.Ironman ? " · <color=#bbbbbb>Ironman</color>" : "")}\n{online}\n" +
                              (a.Online ? $"Doing: {DescribeAct(a)}\n" : "") +
                              $"Quests: {_sim.Quests.QuestPoints(a)}/{_sim.Quests.TotalQuestPoints}   Kills: {a.KillCounts.Values.Sum():N0}   Deaths: {a.Deaths}\n" +
                              $"Relationship with you: {(rel.Friend ? "friend" : rel.Affinity > 0.2f ? "friendly" : rel.Affinity < -0.2f ? "dislikes you" : "stranger")}\n\n<b>Skills</b>\n" +
                              string.Join("   ", Db.SkillList.Select(s => $"{s.Name} {a.Skills.Level(s.Id)}")) +
                              "\n\n<b>Equipment</b>\n" + (a.Gear.Worn.Count > 0 ? string.Join(", ", a.Gear.Worn.Values.Select(Db.ItemName)) : "nothing") +
                              "\n\n<b>Recent milestones</b>\n" + string.Join("\n", a.History.Skip(Math.Max(0, a.History.Count - 6)).Select(h => "• " + h.Text));
                UiKit.Label(list, text, 15, UiKit.TextCol, TextAnchor.UpperLeft).Size(460);
                var row = UiKit.Row(list, 36);
                UiKit.Button(row.transform, "Message", () => { CloseAllWindows(); StartPrivate(id); });
                UiKit.Button(row.transform, "Add friend", () => { _sim.Social.AddFriend(H, a); Game($"{a.Name} added to your friends list."); });
                if (a.Online && a.World == H.World && a.Location == H.Location && a != H) UiKit.Button(row.transform, "Trade", () => OpenTrade(id));
                UiKit.Button(row.transform, "AI details (dev)", () => OpenInspector(id));
            });
        }

        string DescribeAct(Adventurer a)
        {
            var act = a.Action;
            switch (act.Kind)
            {
                case ActionKind.Gather: return $"{Db.Nodes[act.Target].Name} at {Db.LocName(act.Location)}";
                case ActionKind.Fight: return $"fighting {Db.Monsters[act.Target].Name}s at {Db.LocName(act.Location)}";
                case ActionKind.Craft: return Db.Pretty(Db.Recipes[act.Target]);
                case ActionKind.Travel: return $"travelling to {Db.LocName(act.Location)}";
                case ActionKind.Exchange: return "trading at the Tradehall";
                case ActionKind.Socialize: return "hanging out";
                case ActionKind.Bank: return "banking";
            }
            return act.Kind.ToString().ToLower();
        }

        // ===================== world map =====================
        /// <summary>Which icon wins where two would sit on top of each other: towns, then banks and the Tradehall, then dungeons and shops.</summary>
        int MapPriority(LocationDef l, string kind, bool known)
        {
            int p = l.City ? 120 : l.Town == l.Id || l.Kind == LocationKind.Town ? 100 : kind == "bank" || kind == "exchange" ? 80 : kind == "dungeon" ? 70 : MapIcons.IsShop(kind) ? 50 : 40;
            return p * 2 + (known ? 1 : 0);
        }

        string MapTip(LocationDef loc, WorldMapView.Mark mark)
        {
            var tip = MapIcons.Describe(Db, loc, H, H.KnownLocations.Contains(loc.Id));
            if (mark.Folded.Count == 0) return tip;
            var names = mark.Folded.Where(f => H.KnownLocations.Contains(f.Loc.Id)).Select(f => f.Loc.Name).ToList();
            int unknown = mark.Folded.Count - names.Count;
            if (unknown > 0) names.Add(unknown == 1 ? "1 unexplored place" : unknown + " unexplored places");
            return tip.Replace("<color=#bbbbbb>Click to walk there</color>", "").TrimEnd('\n') +
                   "\n<color=#ffd060>Also here: " + string.Join(", ", names) + "</color>\n<color=#bbbbbb>Click to zoom in</color>";
        }

        /// <summary>Walk to a point picked on the world map (or a location's icon), closing the map so you can watch.</summary>
        void MapTravel(Vector3 world, LocationDef loc)
        {
            CloseAllWindows();
            _player.WalkTo(world, loc != null ? Mathf.Max(8f, loc.Radius) : 10f);
            Game(loc != null ? $"Walking to {(H.KnownLocations.Contains(loc.Id) ? loc.Name : "somewhere new")}." : "Walking there.");
        }

        public void OpenMap(string destination = null)
        {
            OpenWindow("Map of the Realm", new Vector2(1100, 880), body =>
            {
                var area = UiKit.Panel(body, "map", MeshKit.Hex("#2a4a6a"), false).rectTransform; area.Fill();
                var L = GameApp.I.Layout;
                var b = L.Bounds;
                int W = 640, HH = Mathf.RoundToInt(W * b.height / b.width);
                var tex = new Texture2D(W, HH, TextureFormat.RGBA32, false);
                for (int y = 0; y < HH; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float wx = b.xMin + x * b.width / W, wz = b.yMin + y * b.height / HH;
                        float h = L.Sample(wx, wz);
                        Color c = h < 0 ? Color.Lerp(MeshKit.Hex("#5a9ac0"), MeshKit.Hex("#2a5a8a"), Mathf.Clamp01(-h / 3)) : h < 0.9f ? MeshKit.Hex("#d8c890") : Color.Lerp(MeshKit.Hex("#6fa64a"), MeshKit.Hex("#8c8478"), Mathf.Clamp01((h - 11) / 16));
                        tex.SetPixel(x, y, c);
                    }
                // roads (bridges included) and the dashed ferry crossings
                void Stamp(Vector2 q, Color col, int r)
                {
                    int px = Mathf.RoundToInt((q.x - b.xMin) * W / b.width), py = Mathf.RoundToInt((q.y - b.yMin) * HH / b.height);
                    for (int dx = 0; dx < r; dx++) for (int dy = 0; dy < r; dy++)
                        if (px + dx >= 0 && py + dy >= 0 && px + dx < W && py + dy < HH) tex.SetPixel(px + dx, py + dy, col);
                }
                var roadCol = MeshKit.Hex("#b89a62");
                foreach (var (ra, rb) in L.Roads)
                {
                    int n = Mathf.CeilToInt(Vector2.Distance(ra, rb) / 1.2f);
                    for (int i = 0; i <= n; i++) Stamp(RealmBound.Game.World.WorldLayout.RoadPoint(ra, rb, i / (float)n), roadCol, 2);
                }
                foreach (var l in Db.LocationList)
                    if (l.Ferry != null && string.CompareOrdinal(l.Id, l.Ferry) < 0 && Db.Locations.TryGetValue(l.Ferry, out var fo))
                    {
                        Vector2 fa = new Vector2(l.X, l.Z), fb = new Vector2(fo.X, fo.Z);
                        int n = Mathf.CeilToInt(Vector2.Distance(fa, fb) / 1.2f);
                        for (int i = 0; i <= n; i++) if (i / 4 % 2 == 0) Stamp(Vector2.Lerp(fa, fb, i / (float)n), Color.white, 2);
                    }
                tex.Apply();
                // the map sits in a window you can zoom and drag; icons keep their size so a crowded town spreads out as you zoom in
                Vector2 ToMap(Vector3 w) => new Vector2((w.x - b.xMin) / b.width, (w.z - b.yMin) / b.height);
                var view = UiKit.Rect("view", area).Anchor(Vector2.zero, Vector2.one, new Vector2(4, 84), new Vector2(-4, -4));
                var content = UiKit.Rect("content", view);
                var mv = WorldMapView.Create(view, content, ToMap(GameApp.I.Layout.Surface(_player.transform.position)));
                var img = UiKit.Rect("img", content).Fill().gameObject.AddComponent<RawImage>(); img.texture = tex;
                // click anywhere on the map to walk there
                var mapClick = img.gameObject.AddComponent<UiHover>();
                mapClick.Tip = () => "Click to walk here\n<color=#bbbbbb>Scroll or pinch to zoom, drag to move the map</color>";
                mapClick.OnLeft = () =>
                {
                    if (mv.JustDragged) return;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(img.rectTransform, Pointer.current.position.ReadValue(), null, out var lp);
                    var r = img.rectTransform.rect;
                    float u = (lp.x - r.xMin) / r.width, v = (lp.y - r.yMin) / r.height;
                    MapTravel(new Vector3(b.xMin + u * b.width, 0, b.yMin + v * b.height), null);
                };
                var dots = UiKit.Rect("dots", content).Fill();   // adventurers under the icons
                var icons = UiKit.Rect("icons", content).Fill();
                var labels = UiKit.Rect("labels", content).Fill();
                foreach (var l in Db.LocationList)
                {
                    var loc = l;
                    var p = ToMap(new Vector3(l.X, 0, l.Z));
                    bool known = H.KnownLocations.Contains(l.Id);
                    bool town = l.Town != null;
                    bool inner = town && l.Town != l.Id;
                    string kind = MapIcons.KindFor(Db, l);
                    float size = inner ? 20 : 26;
                    var mark = new WorldMapView.Mark { Loc = l, At = p, Size = size, Inner = inner, Priority = MapPriority(l, kind, known) };
                    if (l.DangerLevel > H.CombatLevel)
                    {
                        var warn = UiKit.Panel(icons, "danger", UiKit.Red, false); warn.sprite = UiKit.Circle; warn.raycastTarget = false;
                        warn.rectTransform.anchorMin = warn.rectTransform.anchorMax = p; warn.rectTransform.sizeDelta = new Vector2(size + 8, size + 8);
                        mark.Ring = warn.rectTransform;
                    }
                    var icon = UiKit.Panel(icons, l.Id, known ? Color.white : new Color(0.6f, 0.6f, 0.6f, 0.8f), false);
                    MapIcons.SetLocationIcon(icon, Db, l, kind);
                    icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = p; icon.rectTransform.sizeDelta = new Vector2(size, size);
                    mark.Icon = icon.rectTransform;
                    // "+3": more places hidden under this one; tap to zoom in on them
                    var badge = UiKit.Panel(icon.transform, "more", new Color(0.1f, 0.08f, 0.06f, 0.92f), false); badge.sprite = UiKit.Circle; badge.raycastTarget = false;
                    badge.rectTransform.Place(new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(-2, -2), new Vector2(18, 18));
                    var bt = UiKit.Label(badge.transform, "", 10, UiKit.Gold, TextAnchor.MiddleCenter, FontStyle.Bold); bt.rectTransform.Fill(); bt.raycastTarget = false;
                    bt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    badge.gameObject.SetActive(false);
                    mark.Badge = badge.rectTransform; mark.BadgeText = bt;
                    var hv = icon.gameObject.AddComponent<UiHover>();
                    hv.Tip = () => MapTip(loc, mark);
                    hv.OnLeft = () =>
                    {
                        if (mv.JustDragged) return;
                        if (mark.Folded.Count > 0 && mv.Zoom < WorldMapView.MaxZoom) { Tooltip.Hide(); mv.Open(mark); }
                        else MapTravel(new Vector3(loc.X, 0, loc.Z), loc);
                    };
                    var t = UiKit.Label(labels, known ? l.Name : "???", inner ? 12 : 13, inner ? new Color(1f, 0.93f, 0.75f) : Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                    t.raycastTarget = false;
                    t.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.85f);
                    float w = Mathf.Min(220, t.preferredWidth + 6);
                    t.rectTransform.anchorMin = t.rectTransform.anchorMax = p; t.rectTransform.sizeDelta = new Vector2(w, 18); t.rectTransform.anchoredPosition = new Vector2(0, -size / 2 - 9);
                    mark.Label = t.rectTransform; mark.LabelW = w;
                    mv.Add(mark);
                }
                var you = UiKit.Panel(labels, "you", Color.black, false); you.sprite = UiKit.Circle; you.raycastTarget = false;   // black rim, white dot: "you are here"
                var yp = ToMap(GameApp.I.Layout.Surface(_player.transform.position)); you.rectTransform.anchorMin = you.rectTransform.anchorMax = yp; you.rectTransform.sizeDelta = new Vector2(18, 18);
                var youDot = UiKit.Panel(you.transform, "dot", Color.white, false); youDot.sprite = UiKit.Circle; youDot.raycastTarget = false; youDot.rectTransform.Fill(3);
                // zoom buttons, over the map's top-right corner
                var zoomCol = UiKit.Rect("zoom", area).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -12), new Vector2(52, 4 * 52));
                var zv = zoomCol.gameObject.AddComponent<VerticalLayoutGroup>(); zv.spacing = 4; zv.childControlWidth = zv.childControlHeight = true; zv.childForceExpandHeight = true;
                UiKit.Button(zoomCol, "+", () => mv.ZoomBy(1.6f), null, 26);
                UiKit.Button(zoomCol, "\u2212", () => mv.ZoomBy(1 / 1.6f), null, 26);
                UiKit.Button(zoomCol, "You", () => mv.CenterOn(ToMap(GameApp.I.Layout.Surface(_player.transform.position))), null, 13);
                UiKit.Button(zoomCol, "All", () => mv.ZoomBy(0.01f), null, 13);
                // search: a place, a kind of place, a shop, someone you can talk to, a monster, a rock or tree, or something to buy
                var found = UiKit.Panel(dots, "found", new Color(1f, 0.85f, 0.3f, 0.55f), false); found.sprite = UiKit.Circle; found.raycastTarget = false;
                found.gameObject.SetActive(false);
                mv.Highlight = found.rectTransform;
                var results = UiKit.Panel(area, "results", new Color(0.08f, 0.065f, 0.05f, 0.96f)).rectTransform;
                results.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -58), new Vector2(420, 10));
                var rv = results.gameObject.AddComponent<VerticalLayoutGroup>(); rv.padding = new RectOffset(4, 4, 4, 4); rv.spacing = 2; rv.childControlWidth = rv.childControlHeight = true; rv.childForceExpandHeight = false;
                results.gameObject.SetActive(false);
                var hits = new List<(WorldMapView.Mark mark, string kind, string detail)>();
                void Show(string q)
                {
                    UiKit.Clear(results);
                    var pos = GameApp.I.Layout.Surface(_player.transform.position);
                    hits = mv.Search(Db, H.KnownLocations, new Vector2(pos.x, pos.z), q);
                    results.gameObject.SetActive(hits.Count > 0 || q.Trim().Length >= 2);
                    if (hits.Count == 0) { UiKit.Label(results, "Nothing by that name that you know of.", 14, UiKit.Dim).Size(30); results.sizeDelta = new Vector2(420, 40); return; }
                    foreach (var (mark, kind, detail) in hits)
                    {
                        string place = H.KnownLocations.Contains(mark.Loc.Id) ? mark.Loc.Name : "Unexplored";
                        var b = UiKit.Button(results, "", () => { results.gameObject.SetActive(false); mv.FocusOn(mark); }, null, 15);
                        b.Size(42);
                        var bt = b.GetComponentInChildren<Text>(); bt.alignment = TextAnchor.MiddleLeft; bt.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(38, 0), new Vector2(-6, 0));
                        bt.text = $"{place}\n<color=#dbcaac><size=13>{detail}</size></color>";
                        var ic = UiKit.Rect("icon", b.transform).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(26, 26)).gameObject.AddComponent<Image>();
                        ic.sprite = MapIcons.Get(kind); ic.raycastTarget = false; ic.preserveAspect = true;
                    }
                    results.sizeDelta = new Vector2(420, 8 + hits.Count * 44);
                }
                var search = UiKit.Input(area, "Search places, items or altars (e.g. fire altar)", q => { if (hits.Count > 0) { results.gameObject.SetActive(false); mv.FocusOn(hits[0].mark); } }, 15);
                search.GetComponent<RectTransform>().Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -12), new Vector2(420, 42));
                search.onValueChanged.AddListener(Show);
                void Shortcut(string query, float x)
                {
                    var button = UiKit.Button(area, query, () =>
                    {
                        if (search.text == query) results.gameObject.SetActive(true);
                        else search.text = query;
                    }, null, 15);
                    button.GetComponent<RectTransform>().Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -12), new Vector2(116, 42));
                }
                Shortcut("Essence mines", 440);
                Shortcut("Rune altars", 564);
                // legend: two rows of symbols
                var legend = UiKit.Rect("legend", area).Anchor(Vector2.zero, Vector2.right, new Vector2(6, 4), new Vector2(-6, 82));
                var used = new HashSet<string>(Db.LocationList.Select(x => MapIcons.KindFor(Db, x)));
                if (Db.LocationList.Any(l => MapIcons.MatchingRuneAltars(Db, l, "altar").Any())) used.Add("rune");
                var kinds = MapIcons.Kinds.Where(used.Contains).ToList();
                int perRow = Mathf.CeilToInt(kinds.Count / 2f);
                var lg = legend.gameObject.AddComponent<GridLayoutGroup>();
                lg.constraint = GridLayoutGroup.Constraint.FixedColumnCount; lg.constraintCount = Mathf.Max(1, perRow);
                lg.cellSize = new Vector2((1100 - 24) / (float)Mathf.Max(1, perRow) - 2, 38); lg.spacing = new Vector2(2, 2);
                foreach (var k in kinds)
                {
                    var cell = UiKit.Rect(k, legend);
                    var li = UiKit.Rect("icon", cell).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 13), Vector2.zero).gameObject.AddComponent<Image>();
                    li.sprite = MapIcons.Get(k); li.preserveAspect = true; li.raycastTarget = false;
                    var lt = UiKit.Label(cell, MapIcons.Label(k), 10, UiKit.TextCol, TextAnchor.MiddleCenter); lt.raycastTarget = false;
                    lt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    lt.rectTransform.Anchor(Vector2.zero, Vector2.right, new Vector2(-10, 0), new Vector2(10, 13));
                }
                // other adventurers in your world, as white specks (real positions)
                var pres = FindFirstObjectByType<Characters.PopulationPresenter>();
                var party = _sim.Groups.PartyOf(H);
                var mates = new HashSet<int>(_sim.Groups.Members(party).Where(m => m != H).Select(m => m.Id));
                foreach (var a in _sim.OnlineIn(H.World).Where(x => !x.IsHuman && !mates.Contains(x.Id)).Take(400))
                {
                    var sp = UiKit.Panel(dots, "a", new Color(1, 1, 1, 0.6f), false); sp.sprite = UiKit.Circle; sp.raycastTarget = false;
                    var ap = ToMap(pres != null ? pres.EstimatePos(a) : Vector3.zero);
                    sp.rectTransform.anchorMin = sp.rectTransform.anchorMax = ap; sp.rectTransform.sizeDelta = new Vector2(4, 4);
                }
                // your party: green markers with their names, kept up to date while the map is open
                // (members offline, in another world or delving are listed under the map instead)
                if (party != null && mates.Count > 0 && pres != null)
                {
                    var live = area.gameObject.AddComponent<MapPartyMarks>();
                    live.Sim = _sim; live.Pres = pres; live.ToMap = ToMap;
                    foreach (var m in _sim.Groups.Members(party).Where(m => m != H))
                    {
                        var rim = UiKit.Panel(labels, "mate", Color.black, false); rim.sprite = UiKit.Circle;
                        rim.rectTransform.anchorMin = rim.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); rim.rectTransform.sizeDelta = new Vector2(16, 16);
                        var md = UiKit.Panel(rim.transform, "dot", Hud.PartyGreen, false); md.sprite = UiKit.Circle; md.raycastTarget = false; md.rectTransform.Fill(3);
                        var mate = m;
                        var mh = rim.gameObject.AddComponent<UiHover>();
                        mh.Tip = () => $"{mate.Name} (your party)\n<color=#bbbbbb>{(mate.Location != null && Db.Locations.TryGetValue(mate.Location, out var ml) ? ml.Name : "On the road")}</color>";
                        var nt = UiKit.Label(rim.transform, m.Name, 12, Hud.PartyGreen, TextAnchor.MiddleCenter, FontStyle.Bold); nt.raycastTarget = false;
                        nt.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.85f);
                        nt.horizontalOverflow = HorizontalWrapMode.Overflow;
                        nt.rectTransform.anchorMin = nt.rectTransform.anchorMax = new Vector2(0.5f, 1f); nt.rectTransform.sizeDelta = new Vector2(160, 16); nt.rectTransform.anchoredPosition = new Vector2(0, 9);
                        live.Marks.Add((m, rim.rectTransform));
                    }
                    var strip = UiKit.Panel(area, "party", new Color(0.08f, 0.065f, 0.05f, 0.85f), false); strip.raycastTarget = false;
                    strip.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(8, 90), new Vector2(640, 24));
                    var pl = UiKit.Label(strip.transform, "", 13, UiKit.TextCol, TextAnchor.MiddleLeft);
                    pl.raycastTarget = false; pl.supportRichText = true;
                    pl.rectTransform.Fill(); pl.rectTransform.offsetMin = new Vector2(8, 0);
                    live.Line = pl;
                    live.Refresh();
                }
                if (destination != null)
                {
                    var target = mv.Marks.FirstOrDefault(m => m.Loc.Id == destination);
                    if (target != null) { Canvas.ForceUpdateCanvases(); mv.FocusOn(target); }
                }
            });
        }
    }

    /// <summary>Keeps the world map's party markers where the party really is while the map is open.</summary>
    public class MapPartyMarks : MonoBehaviour
    {
        public Simulation Sim;
        public Characters.PopulationPresenter Pres;
        public System.Func<Vector3, Vector2> ToMap;
        public readonly List<(Adventurer a, RectTransform mark)> Marks = new List<(Adventurer, RectTransform)>();
        public Text Line;
        float _next;

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.25f;
            Refresh();
        }

        public void Refresh()
        {
            var h = Sim?.Human;
            if (h == null || Pres == null) return;
            var away = new List<string>();
            foreach (var (a, mark) in Marks)
            {
                if (!mark) continue;
                string why = a.PartyId != h.PartyId || h.PartyId == 0 ? null : !a.Online ? "offline" : a.World != h.World ? $"world {a.World}" : a.Delve != null ? "delving" : "";
                bool show = why == "";
                if (show) mark.anchorMin = mark.anchorMax = ToMap(Pres.EstimatePos(a));
                if (mark.gameObject.activeSelf != show) mark.gameObject.SetActive(show);
                if (!string.IsNullOrEmpty(why)) away.Add($"{a.Name} ({why})");
            }
            if (Line) Line.text = "<color=#5aff73>●</color> Your party" + (away.Count > 0 ? ": " + string.Join(", ", away) : "");
        }
    }
}
