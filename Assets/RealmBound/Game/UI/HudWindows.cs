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
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    public partial class Hud
    {
        RectTransform _window; Action _windowRefresh;
        bool _bankOpen, _exchangeOpen; string _shopOpen;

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
            if (_window) Destroy(_window.gameObject);
            _window = null; _windowRefresh = null; _bankOpen = false; _exchangeOpen = false; _shopOpen = null;
            Tooltip.Hide();
        }

        void RefreshWindows()
        {
            // walking away closes counters, like any MMO
            if ((_bankOpen || _exchangeOpen || _shopOpen != null) && _player.GetComponent<UnityEngine.AI.NavMeshAgent>().velocity.sqrMagnitude > 1f) { CloseAllWindows(); return; }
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
            OpenWindow("Bank of Brackenford", new Vector2(640, 520), body =>
            {
                _bankOpen = true;
                info = UiKit.Label(body, "", 14, UiKit.Dim); info.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24), Vector2.zero);
                var list = UiKit.ScrollList(body, out _);
                ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 44), new Vector2(0, -28));
                Destroy(list.GetComponent<VerticalLayoutGroup>());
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
            OpenWindow(shop.Name, new Vector2(560, 520), body =>
            {
                _shopOpen = shopId;
                var hint = UiKit.Label(body, shop.BuysAnything ? "Click your items to sell them here. The store buys anything (at a low price)." : "Click your items to sell stocked goods back.", 13, UiKit.Dim);
                hint.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -22), Vector2.zero);
                list = UiKit.ScrollList(body, out _);
                ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -26));
            }, () =>
            {
                if (list == null) return;
                string sig = string.Join(",", shop.Stock.Select(s => _sim.Shops.Stock(shopId, s.Item))) + H.Coins;
                if (list.name == sig) return;
                list.name = sig;
                UiKit.Clear(list);
                foreach (var st in _sim.State.ShopStock[shopId].Keys.ToList())
                {
                    var item = st; var d = Db.Item(item);
                    int stock = _sim.Shops.Stock(shopId, item);
                    int price = _sim.Shops.SellPrice(shop, item);
                    var row = UiKit.Row(list, 44, 6);
                    var icon = UiKit.Rect("i", row.transform).gameObject.AddComponent<Image>(); icon.sprite = Icons.For(d); icon.preserveAspect = true; icon.Size(40, 40);
                    var lbl = UiKit.Label(row.transform, $"{d.Name}  <color=#{UiKit.Hex(UiKit.Dim)}>x{stock}</color>\n<color=#ffd060>{price:N0} coins</color>", 14);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    lbl.raycastTarget = true; lbl.gameObject.AddComponent<UiHover>().Tip = () => ItemTip(item);
                    foreach (var n in new[] { 1, 10 })
                    {
                        int nn = n;
                        UiKit.Button(row.transform, $"Buy {n}", () => { if (_sim.Player.Buy(shopId, item, nn) > 0) Sfx.Play("coins"); else Game(_sim.Player.Message); list.name = ""; }, null, 13).Size(40, 70);
                    }
                }
            });
        }

        // ===================== Tradehall =====================
        string _exItem; bool _exBuy = true; InputField _exQty, _exPrice; Text _exInfo; RectTransform _exResults, _exOrders; Image _exChart;

        public void OpenExchange()
        {
            OpenWindow("The Tradehall", new Vector2(860, 560), body =>
            {
                _exchangeOpen = true;
                var left = UiKit.Rect("left", body).Anchor(Vector2.zero, new Vector2(0.38f, 1));
                var search = UiKit.Input(left, "Search items...", null, 15);
                search.GetComponent<RectTransform>().Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -34), Vector2.zero);
                _exResults = UiKit.ScrollList(left, out _);
                ((RectTransform)_exResults.parent).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 0), new Vector2(0, -40));
                search.onValueChanged.AddListener(s => FillExchangeSearch(s));
                FillExchangeSearch("");
                var right = UiKit.Rect("right", body).Anchor(new Vector2(0.4f, 0), Vector2.one);
                _exInfo = UiKit.Label(right, "Select an item. Click items in your pack to sell them.", 15, UiKit.TextCol, TextAnchor.UpperLeft);
                _exInfo.rectTransform.Anchor(new Vector2(0, 0.62f), Vector2.one);
                var chartBg = UiKit.Panel(right, "chart", new Color(0.04f, 0.04f, 0.03f, 0.9f), false);
                chartBg.rectTransform.Anchor(new Vector2(0, 0.42f), new Vector2(1, 0.61f));
                _exChart = UiKit.Rect("img", chartBg.transform).Fill(2).gameObject.AddComponent<Image>();
                var form = UiKit.Rect("form", right).Anchor(new Vector2(0, 0.3f), new Vector2(1, 0.41f));
                var hl = form.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 6; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = true;
                var buyBtn = UiKit.Button(form, "Buy", () => { _exBuy = !_exBuy; }, UiKit.PlayCol, 15);
                _exQty = UiKit.Input(form, "Qty", null); _exPrice = UiKit.Input(form, "Price each", null);
                _exQty.contentType = InputField.ContentType.IntegerNumber; _exPrice.contentType = InputField.ContentType.IntegerNumber;
                UiKit.Button(form, "Place offer", PlaceOffer, new Color(0.5f, 0.4f, 0.15f), 15);
                buyBtn.onClick.AddListener(() => buyBtn.SetLabel(_exBuy ? "Buy" : "Sell"));
                UiKit.Label(right, "Your offers (click to cancel):", 14, UiKit.Gold).rectTransform.Anchor(new Vector2(0, 0.24f), new Vector2(1, 0.29f));
                _exOrders = UiKit.ScrollList(right, out _);
                ((RectTransform)_exOrders.parent).Anchor(Vector2.zero, new Vector2(1, 0.24f));
            }, RefreshExchange);
        }

        void FillExchangeSearch(string q)
        {
            UiKit.Clear(_exResults);
            var items = Db.Items.Values.Where(d => d.Tradeable && !d.QuestItem && d.Id != "coins" && (q.Length == 0 || d.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderByDescending(d => _sim.Exchange.Market(d.Id).TotalVolume).Take(40);
            foreach (var d in items)
            {
                var id = d.Id;
                var b = UiKit.Button(_exResults, $"{d.Name}  <color=#ffd060>{_sim.Exchange.Guide(id):N0}</color>", () => ExchangeSelect(id, true), new Color(0.13f, 0.11f, 0.09f, 0.9f), 14);
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft; b.Size(28);
            }
        }

        void ExchangeSelect(string id, bool buy)
        {
            _exItem = id; _exBuy = buy;
            var btn = _window?.GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentInChildren<Text>()?.text == "Buy" || b.GetComponentInChildren<Text>()?.text == "Sell");
            btn?.SetLabel(buy ? "Buy" : "Sell");
            int g = _sim.Exchange.Guide(id);
            if (_exPrice) _exPrice.text = (buy ? Mathf.CeilToInt(g * 1.05f) : Mathf.FloorToInt(g * 0.97f)).ToString();
            if (_exQty) _exQty.text = buy ? "1" : (H.Inv.Count(id) + H.Bank.Count(id)).ToString();
            DrawChart(id);
            RefreshExchange();
        }

        void PlaceOffer()
        {
            if (_exItem == null) { Game("Select an item first."); return; }
            int.TryParse(_exQty.text, out int qty); int.TryParse(_exPrice.text, out int price);
            var o = _sim.Player.PlaceOrder(_exItem, _exBuy, qty, price);
            Game(_sim.Player.Message);
            if (o != null) Sfx.Play("coins");
            RefreshExchange();
        }

        void RefreshExchange()
        {
            if (_exInfo == null) return;
            if (_exItem != null)
            {
                var m = _sim.Exchange.Market(_exItem); var d = Db.Item(_exItem);
                var ask = _sim.Exchange.BestAsk(_exItem); var bid = _sim.Exchange.BestBid(_exItem);
                var last = m.History.Count > 0 ? m.History[m.History.Count - 1] : null;
                _exInfo.text = $"<b><color=#ffd060>{d.Name}</color></b>\nGuide price: <b>{_sim.Exchange.Guide(_exItem):N0}</b> coins   (base value {d.Value})\n" +
                    $"Cheapest seller: {(ask != null ? $"{ask.Price:N0} ({_sim.Exchange.AskQtyAtOrBelow(_exItem, ask.Price)} available)" : "none")}\n" +
                    $"Best buyer: {(bid != null ? $"{bid.Price:N0} (wants {bid.Remaining})" : "none")}\n" +
                    $"Traded today: {m.VolumeToday:N0}   Yesterday: {(last != null ? last.Volume.ToString("N0") + $" @ ~{last.Avg:N0}" : "-")}\nYou own {H.Inv.Count(_exItem) + H.Bank.Count(_exItem):N0}.  Sellers pay a 2% tax.";
            }
            if (_exOrders != null)
            {
                string sig = string.Join(",", _sim.Exchange.OrdersOf(H.Id).Select(o => o.Id + ":" + o.Filled));
                if (_exOrders.name != sig)
                {
                    _exOrders.name = sig;
                    UiKit.Clear(_exOrders);
                    foreach (var o in _sim.Exchange.OrdersOf(H.Id).ToList())
                    {
                        var oo = o;
                        var b = UiKit.Button(_exOrders, $"{(o.Buy ? "BUY" : "SELL")} {Db.ItemName(o.Item)} {o.Filled}/{o.Qty} @ {o.Price:N0}", () => { _sim.Exchange.Cancel(oo); Game("Offer cancelled; items/coins returned to your bank."); }, new Color(0.13f, 0.11f, 0.09f, 0.9f), 13);
                        b.Size(26);
                    }
                }
            }
        }

        void DrawChart(string id)
        {
            var h = _sim.Exchange.Market(id).History;
            int W = 256, Hh = 80;
            var tex = new Texture2D(W, Hh, TextureFormat.RGBA32, false);
            var px = new Color[W * Hh];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0, 0, 0, 0);
            if (h.Count >= 2)
            {
                int min = h.Min(p => p.Avg), max = Mathf.Max(min + 1, h.Max(p => p.Avg));
                long vmax = Math.Max(1, h.Max(p => p.Volume));
                for (int x = 0; x < W; x++)
                {
                    float f = x / (float)(W - 1) * (h.Count - 1);
                    int i0 = Mathf.FloorToInt(f), i1 = Mathf.Min(h.Count - 1, i0 + 1);
                    float v = Mathf.Lerp(h[i0].Avg, h[i1].Avg, f - i0);
                    int y = Mathf.Clamp((int)((v - min) / (max - min) * (Hh - 12)) + 6, 0, Hh - 1);
                    int vol = (int)(h[i0].Volume / (float)vmax * 20);
                    for (int yy = 0; yy < vol; yy++) px[yy * W + x] = new Color(0.4f, 0.35f, 0.2f, 0.5f);
                    for (int yy = Mathf.Max(0, y - 1); yy <= Mathf.Min(Hh - 1, y + 1); yy++) px[yy * W + x] = UiKit.Gold;
                }
            }
            tex.SetPixels(px); tex.Apply();
            _exChart.sprite = Sprite.Create(tex, new Rect(0, 0, W, Hh), new Vector2(0.5f, 0.5f));
            _exChart.color = Color.white;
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
                // quests this npc is involved in
                foreach (var q in Db.QuestList)
                {
                    var status = _sim.Quests.Status(H, q.Id);
                    var step = _sim.Quests.CurrentStep(H, q.Id);
                    bool starts = q.StartNpc == npcId && status == QuestStatus.NotStarted;
                    bool stepHere = step != null && step.Npc == npcId;
                    if (!starts && !stepHere) continue;
                    var qq = q;
                    var b = UiKit.Button(opts, starts ? $"Ask about: {q.Name}" : $"{q.Name}: {step.Journal}", () =>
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
                        else if (st2 != null) body2 += $"\n\n<color=#ffe060>{st2.Journal}</color>";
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
            string title = station != null ? char.ToUpper(station[0]) + station.Substring(1) : $"Use {Db.ItemName(usingItem)}";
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
                    var outItem = Db.Item(r.Outputs[0].Item);
                    var row = UiKit.Row(list, 48, 6);
                    var icon = UiKit.Rect("i", row.transform).gameObject.AddComponent<Image>(); icon.sprite = Icons.For(outItem); icon.preserveAspect = true; icon.Size(44, 44);
                    string inputs = string.Join(", ", r.Inputs.Select(i => $"{i.Qty} {Db.ItemName(i.Item)}")) + (r.CoinCost > 0 ? $", {r.CoinCost} coins" : "") + (r.Tool != null ? $" · needs {r.Tool}" : "");
                    var lbl = UiKit.Label(row.transform, $"{(can ? "" : "<color=#d06050>")}{outItem.Name}{(r.Outputs[0].Qty > 1 ? " x" + r.Outputs[0].Qty : "")} — {Db.Skills[r.Skill].Name} {r.Level}{(can ? "" : "</color>")}  <color=#{UiKit.Hex(UiKit.Dim)}>{r.Xp} xp</color>\n<size=12>{inputs}</size>", 14);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    foreach (var (label, n) in new[] { ("1", 1), ("5", 5), ("All", 0) })
                    {
                        int nn = n;
                        UiKit.Button(row.transform, label, () => { if (_sim.Player.StartCraft(rc.Id, nn, loc)) CloseAllWindows(); else Game(_sim.Player.Message); }, can && have > 0 ? UiKit.PlayCol : UiKit.ButtonCol, 14).Size(44, 54);
                    }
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
                              $"Quests: {a.Quests.Values.Count(q => q.Completed)}/{Db.QuestList.Count}   Kills: {a.KillCounts.Values.Sum():N0}   Deaths: {a.Deaths}\n" +
                              $"Relationship with you: {(rel.Friend ? "friend" : rel.Affinity > 0.2f ? "friendly" : rel.Affinity < -0.2f ? "dislikes you" : "stranger")}\n\n<b>Skills</b>\n" +
                              string.Join("   ", Db.SkillList.Select(s => $"{s.Name} {a.Skills.Level(s.Id)}")) +
                              "\n\n<b>Equipment</b>\n" + (a.Gear.Worn.Count > 0 ? string.Join(", ", a.Gear.Worn.Values.Select(Db.ItemName)) : "nothing") +
                              "\n\n<b>Recent milestones</b>\n" + string.Join("\n", a.History.Skip(Math.Max(0, a.History.Count - 6)).Select(h => "• " + h.Text));
                UiKit.Label(list, text, 15, UiKit.TextCol, TextAnchor.UpperLeft).Size(460);
                var row = UiKit.Row(list, 36);
                UiKit.Button(row.transform, "Message", () => { CloseAllWindows(); StartPrivate(id); });
                UiKit.Button(row.transform, "Add friend", () => { _sim.Social.AddFriend(H, a); Game($"{a.Name} added to your friends list."); });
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
        public void OpenMap()
        {
            OpenWindow("Map of Thornvale", new Vector2(820, 720), body =>
            {
                var area = UiKit.Panel(body, "map", MeshKit.Hex("#2a4a6a"), false).rectTransform; area.Fill();
                var L = GameApp.I.Layout;
                var b = L.Bounds;
                int W = 380, HH = 370;
                var tex = new Texture2D(W, HH, TextureFormat.RGBA32, false);
                for (int y = 0; y < HH; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float wx = b.xMin + x * b.width / W, wz = b.yMin + y * b.height / HH;
                        float h = L.Sample(wx, wz);
                        Color c = h < 0 ? Color.Lerp(MeshKit.Hex("#5a9ac0"), MeshKit.Hex("#2a5a8a"), Mathf.Clamp01(-h / 3)) : h < 0.9f ? MeshKit.Hex("#d8c890") : Color.Lerp(MeshKit.Hex("#6fa64a"), MeshKit.Hex("#8c8478"), Mathf.Clamp01((h - 6) / 12));
                        tex.SetPixel(x, y, c);
                    }
                tex.Apply();
                var img = UiKit.Rect("img", area).Fill(4).gameObject.AddComponent<RawImage>(); img.texture = tex;
                Vector2 ToMap(Vector3 w) => new Vector2((w.x - b.xMin) / b.width, (w.z - b.yMin) / b.height);
                foreach (var l in Db.LocationList)
                {
                    var p = ToMap(new Vector3(l.X, 0, l.Z));
                    bool known = H.KnownLocations.Contains(l.Id);
                    var dot = UiKit.Panel(img.transform, "dot", l.DangerLevel > H.CombatLevel ? UiKit.Red : known ? UiKit.Gold : UiKit.Dim, false);
                    dot.sprite = UiKit.Circle; dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = p; dot.rectTransform.sizeDelta = new Vector2(10, 10);
                    if (new Vector2(l.X, l.Z).magnitude < 40 && l.Id != "brackenford_square") continue;
                    var t = UiKit.Label(img.transform, known ? l.Name : "???", 13, Color.white, TextAnchor.MiddleCenter);
                    t.rectTransform.anchorMin = t.rectTransform.anchorMax = p; t.rectTransform.sizeDelta = new Vector2(180, 20); t.rectTransform.anchoredPosition = new Vector2(0, 14);
                }
                var you = UiKit.Panel(img.transform, "you", Color.white, false); you.sprite = UiKit.Circle;
                var yp = ToMap(_player.transform.position); you.rectTransform.anchorMin = you.rectTransform.anchorMax = yp; you.rectTransform.sizeDelta = new Vector2(14, 14);
                // other adventurers in your world, as white specks (real positions)
                var pres = FindFirstObjectByType<Characters.PopulationPresenter>();
                foreach (var a in _sim.OnlineIn(H.World).Where(x => !x.IsHuman).Take(400))
                {
                    var sp = UiKit.Panel(img.transform, "a", new Color(1, 1, 1, 0.6f), false); sp.sprite = UiKit.Circle;
                    var ap = ToMap(pres != null ? pres.EstimatePos(a) : Vector3.zero);
                    sp.rectTransform.anchorMin = sp.rectTransform.anchorMax = ap; sp.rectTransform.sizeDelta = new Vector2(4, 4);
                }
            });
        }
    }
}
