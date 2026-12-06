using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Economy;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    public sealed class TradehallWindow : MonoBehaviour
    {
        static readonly Color RowColor = new Color(0.15f, 0.13f, 0.10f);
        static readonly Color SelectedColor = new Color(0.34f, 0.27f, 0.15f);
        static readonly Color SellColor = new Color(0.42f, 0.27f, 0.16f);

        sealed class ItemRow
        {
            public ItemDef Item;
            public Button Button;
            public Text Count;
            public long Displayed = -1;
        }

        Simulation _sim;
        Action<string> _gameMessage;
        Adventurer Player => _sim.Human;
        bool _buy, _tradesView;
        string _item, _receipt, _orderSignature, _catalogOrder, _tradesSignature;
        readonly List<ItemRow> _rows = new List<ItemRow>();
        Button _buyTab, _sellTab, _tradesTab, _submit, _max, _best;
        InputField _search, _qty, _price;
        Text _balance, _listTitle, _listColumn, _emptyList, _name, _owned, _ask, _bid;
        Text _priceLabel, _total, _status, _ordersHeading, _historyInfo;
        RectTransform _ticket, _orders, _history, _offer, _tradesPanel, _tradeList;
        Text _tradesSummary;
        ScrollRect _listScroll;
        Image _icon;
        RawImage _chart;
        Texture2D _chartTexture;
        int _chartDay;

        // A horizontal band in the window's reference resolution, measured from the top.
        static RectTransform Band(Component c, float top, float height, float left = 0, float right = 1)
        {
            return ((RectTransform)c.transform).Anchor(new Vector2(left, 1), new Vector2(right, 1),
                new Vector2(4, -top - height), new Vector2(-4, -top));
        }

        public void Init(Simulation sim, Action<string> gameMessage)
        {
            _sim = sim;
            _gameMessage = gameMessage;
            _buyTab = UiKit.Button(transform, "Buy", () => SwitchTab(true), null, 19);
            _sellTab = UiKit.Button(transform, "Sell", () => SwitchTab(false), null, 19);
            _tradesTab = UiKit.Button(transform, "Latest trades", () => ShowTrades(!_tradesView), null, 17);
            Band(_buyTab, 4, 42, 0, 0.14f);
            Band(_sellTab, 4, 42, 0.14f, 0.28f);
            Band(_tradesTab, 4, 42, 0.28f, 0.5f);
            _balance = UiKit.Label(transform, "", 18, UiKit.Gold, TextAnchor.MiddleRight, FontStyle.Bold);
            Band(_balance, 4, 42, 0.52f);

            var left = UiKit.Panel(transform, "catalog", RowColor, false).rectTransform;
            left.Anchor(Vector2.zero, new Vector2(0.36f, 1), new Vector2(4, 4), new Vector2(-4, -58));
            BuildCatalog(UiKit.Rect("inset", left).Fill(8));
            var right = _offer = UiKit.Rect("offer", transform).Anchor(new Vector2(0.37f, 0), Vector2.one,
                new Vector2(4, 4), new Vector2(-4, -58));
            BuildTicket(right);
            BuildTrades();
            _ordersHeading = UiKit.Label(right, "", 17, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            Band(_ordersHeading, 330, 28);
            _orders = UiKit.ScrollList(right, out _);
            ((RectTransform)_orders.parent).Anchor(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -362));

            SetMode(true);
            SelectItem(FilterList());
            Refresh();
        }

        void BuildCatalog(RectTransform parent)
        {
            _listTitle = UiKit.Label(parent, "", 18, UiKit.TextCol, TextAnchor.MiddleLeft, FontStyle.Bold);
            _listColumn = UiKit.Label(parent, "", 14, UiKit.Dim, TextAnchor.MiddleRight);
            Band(_listTitle, 0, 30, 0, 0.65f);
            Band(_listColumn, 0, 30, 0.65f);
            _search = UiKit.Input(parent, "Search items…", null);
            Band(_search, 34, 38);
            var list = UiKit.ScrollList(parent, out _listScroll);
            ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 108), new Vector2(0, -80));
            _emptyList = UiKit.Label(list, "", 15, UiKit.Dim, TextAnchor.MiddleCenter);
            _emptyList.Size(40);

            var listed = new HashSet<string>(_sim.State.Orders.Where(o => !o.Buy && o.Remaining > 0 && o.Owner != Player.Id).Select(o => o.Item));
            var goods = _sim.Db.Items.Values.Where(d => d.Tradeable && !d.QuestItem && d.Id != "coins")
                .OrderByDescending(d => listed.Contains(d.Id)).ThenBy(d => d.Name);
            foreach (var item in goods)
            {
                var button = UiKit.Button(list, item.Name, () => { _tradesView = false; SelectItem(item.Id); Refresh(); }, RowColor, 16);
                button.Size(38);
                button.GetComponent<Outline>().enabled = false;
                var label = button.GetComponentInChildren<Text>();
                label.alignment = TextAnchor.MiddleLeft;
                label.rectTransform.Anchor(Vector2.zero, new Vector2(0.76f, 1), new Vector2(8, 0));
                var count = UiKit.Label(button.transform, "", 15, UiKit.Gold, TextAnchor.MiddleRight);
                count.rectTransform.Anchor(new Vector2(0.76f, 0), Vector2.one, Vector2.zero, new Vector2(-8, 0));
                _rows.Add(new ItemRow { Item = item, Button = button, Count = count });
            }
            _search.onValueChanged.AddListener(q =>
            {
                var first = FilterList();
                if (!_rows.Any(r => r.Item.Id == _item && r.Button.gameObject.activeSelf)) SelectItem(first);
                _listScroll.verticalNormalizedPosition = 1;
                Refresh();
            });

            _history = UiKit.Panel(parent, "history", UiKit.Bg, false).rectTransform;
            _history.Anchor(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 100));
            Band(UiKit.Label(_history, "Price history", 14, UiKit.Gold), 3, 20);
            _historyInfo = UiKit.Label(_history, "", 13, UiKit.Dim);
            Band(_historyInfo, 24, 20);
            _chart = UiKit.Rect("chart", _history).Anchor(Vector2.zero, Vector2.one,
                new Vector2(5, 5), new Vector2(-5, -47)).gameObject.AddComponent<RawImage>();
            _chart.raycastTarget = false;
        }

        void BuildTicket(RectTransform parent)
        {
            _icon = UiKit.Rect("item icon", parent).Place(Vector2.up, Vector2.up, new Vector2(4, -2), new Vector2(50, 50)).gameObject.AddComponent<Image>();
            _icon.preserveAspect = true;
            _name = UiKit.Label(parent, "", 24, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            _name.rectTransform.Anchor(Vector2.up, Vector2.one, new Vector2(64, -32), Vector2.zero);
            _owned = UiKit.Label(parent, "", 15, UiKit.Dim);
            _owned.rectTransform.Anchor(Vector2.up, Vector2.one, new Vector2(64, -57), new Vector2(0, -32));

            _ticket = UiKit.Rect("trade details", parent).Fill();
            _ask = QuoteBox("Lowest seller", 0, 0.5f);
            _bid = QuoteBox("Highest buyer", 0.5f, 1);
            Band(UiKit.Label(_ticket, "Quantity", 16), 132, 24, 0, 0.5f);
            _priceLabel = UiKit.Label(_ticket, "", 16);
            Band(_priceLabel, 132, 24, 0.5f);
            _qty = UiKit.Input(_ticket, "Quantity", null, 18);
            _price = UiKit.Input(_ticket, "Coins", null, 18);
            Band(_qty, 158, 38, 0, 0.5f);
            Band(_price, 158, 38, 0.5f, 0.76f);
            // ±5% price buttons (at least one coin each press)
            Band(UiKit.Button(_ticket, "-5%", () => { if (int.TryParse(_price.text, out int p) && p > 0) _price.text = Exchange.Nudge(p, -1).ToString(); }), 158, 38, 0.77f, 0.88f);
            Band(UiKit.Button(_ticket, "+5%", () => { if (int.TryParse(_price.text, out int p) && p > 0) _price.text = Exchange.Nudge(p, 1).ToString(); }), 158, 38, 0.89f, 1f);
            _qty.contentType = _price.contentType = InputField.ContentType.IntegerNumber;
            _qty.onValueChanged.AddListener(s => DraftChanged());
            _price.onValueChanged.AddListener(s => DraftChanged());
            Band(UiKit.Button(_ticket, "1", () => _qty.text = "1"), 202, 32, 0, 0.15f);
            Band(UiKit.Button(_ticket, "10", () => _qty.text = "10"), 202, 32, 0.15f, 0.30f);
            _max = UiKit.Button(_ticket, "Max", () => _qty.text = MaxQuantity().ToString());
            Band(_max, 202, 32, 0.30f, 0.5f);
            Band(UiKit.Button(_ticket, "Guide price", () => _price.text = _sim.Exchange.Guide(_item).ToString()), 202, 32, 0.5f, 0.75f);
            _best = UiKit.Button(_ticket, "Best price", () =>
            {
                var quote = Quote(!_buy);
                if (quote.price > 0) _price.text = quote.price.ToString();
            });
            Band(_best, 202, 32, 0.75f);
            _total = UiKit.Label(_ticket, "", 17, UiKit.TextCol, TextAnchor.MiddleLeft, FontStyle.Bold);
            Band(_total, 245, 42, 0, 0.54f);
            _submit = UiKit.Button(_ticket, "Place buy offer", Submit, UiKit.PlayCol, 18);
            Band(_submit, 245, 42, 0.54f);
            _status = UiKit.Label(parent, "", 15, UiKit.Dim);
            Band(_status, 290, 38);
        }

        // Everyone's latest Tradehall trades, newest first: who bought what from whom, and at what price.
        void BuildTrades()
        {
            _tradesPanel = UiKit.Rect("latest trades", transform).Anchor(new Vector2(0.37f, 0), Vector2.one,
                new Vector2(4, 4), new Vector2(-4, -58));
            Band(UiKit.Label(_tradesPanel, "Latest trades", 20, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold), 0, 30);
            _tradesSummary = UiKit.Label(_tradesPanel, "", 14, UiKit.Dim);
            Band(_tradesSummary, 30, 40);
            _tradeList = UiKit.ScrollList(_tradesPanel, out _);
            ((RectTransform)_tradeList.parent).Anchor(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -74));
            _tradesPanel.gameObject.SetActive(false);
        }

        void ShowTrades(bool on)
        {
            _tradesView = on;
            Refresh();
        }

        void RefreshTrades()
        {
            var trades = _sim.State.RecentTrades;
            var last = trades.LastOrDefault();
            string signature = $"{trades.Count}:{last?.Tick}:{_sim.State.NextOrderId}:{_sim.State.Orders.Count}:{_sim.Tick / 600}";
            if (_tradesSignature == signature) return;
            _tradesSignature = signature;
            var today = _sim.State.EconomyToday;
            var bids = _sim.State.Orders.Where(o => o.Buy && o.Remaining > 0).ToList();
            int bidders = bids.Select(o => o.Owner).Distinct().Count();
            int asks = _sim.State.Orders.Count(o => !o.Buy && o.Remaining > 0);
            _tradesSummary.text = $"Today: {today.TradehallBuyers:N0} AI buyers · {today.ExchangeVolume:N0} items · {Coins(today.ExchangeValue)}\nBook: {bidders:N0} bidders · {bids.Count:N0} buy offers · {asks:N0} sell offers";
            UiKit.Clear(_tradeList);
            if (trades.Count == 0) UiKit.Label(_tradeList, "No trades yet.", 15, UiKit.Dim).Size(34);
            for (int i = trades.Count - 1; i >= 0 && i >= trades.Count - 60; i--)
            {
                var t = trades[i];
                string buyer = _sim.ById.TryGetValue(t.Buyer, out var b) ? b.Name : "?";
                string seller = _sim.ById.TryGetValue(t.Seller, out var se) ? se.Name : "?";
                var row = UiKit.Row(_tradeList, 40, 6);
                var text = UiKit.Label(row.transform, $"{t.Qty:N0} × {_sim.Db.ItemName(t.Item)} at {Coins(t.Price)} each\n{buyer} bought from {seller}", 14);
                text.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                var when = UiKit.Label(row.transform, Ago(_sim.Tick - t.Tick), 13, UiKit.Dim, TextAnchor.MiddleRight);
                when.Size(36, 70);
                if (t.Buyer == Player.Id || t.Seller == Player.Id) text.color = UiKit.Gold;
            }
        }

        static string Ago(long ticks)
        {
            long minutes = ticks / (Simulation.TicksPerHour / 60);
            return minutes < 1 ? "just now" : minutes < 60 ? $"{minutes}m ago" : minutes < 60 * 48 ? $"{minutes / 60}h ago" : $"{minutes / 1440}d ago";
        }

        Text QuoteBox(string title, float left, float right)
        {
            var box = UiKit.Panel(_ticket, title, RowColor, false);
            Band(box, 66, 58, left, right);
            Band(UiKit.Label(box.transform, title, 14, UiKit.Dim), 3, 20);
            var value = UiKit.Label(box.transform, "", 17, UiKit.TextCol, TextAnchor.MiddleLeft, FontStyle.Bold);
            Band(value, 24, 30);
            return value;
        }

        long Owned(string id) => (long)Player.Inv.Count(id) + Player.Bank.Count(id);
        static string Coins(long n) => $"{n:N0} {(n == 1 ? "coin" : "coins")}";

        // Match the order book's self-trade rule and combine orders at the same price.
        (int price, long qty) Quote(bool bids)
        {
            int best = 0;
            long qty = 0;
            foreach (var order in _sim.Exchange.OrdersFor(_item, bids))
            {
                if (order.Owner == Player.Id) continue;
                if (best == 0 || (bids ? order.Price > best : order.Price < best)) { best = order.Price; qty = 0; }
                if (order.Price == best) qty += order.Remaining;
            }
            return (best, qty);
        }

        int MaxQuantity()
        {
            if (!_buy) return (int)Math.Min(int.MaxValue, Owned(_item));
            return int.TryParse(_price.text, out int price) && price > 0 ? (int)Math.Min(int.MaxValue, Player.Coins / price) : 0;
        }

        void SetMode(bool buy)
        {
            _buy = buy;
            _search.SetTextWithoutNotify("");
            _listScroll.verticalNormalizedPosition = 1;
            _buyTab.image.color = buy ? UiKit.PlayCol : RowColor;
            _sellTab.image.color = buy ? RowColor : SellColor;
            _submit.image.color = buy ? UiKit.PlayCol : SellColor;
            _submit.SetLabel(buy ? "Place buy offer" : "Place sell offer");
            _max.SetLabel(buy ? "Max" : "All");
            _best.SetLabel(buy ? "Seller price" : "Buyer price");
            _priceLabel.text = "Your price per item";
            _listTitle.text = buy ? "Market catalog" : "Your pack & bank";
            _listColumn.text = buy ? "Cheapest" : "Owned";
            foreach (var row in _rows) row.Displayed = -1;
        }

        void SwitchTab(bool buy)
        {
            if (_buy == buy) return;
            _tradesView = false;
            SetMode(buy);
            var first = FilterList();
            SelectItem(_item != null && (buy || Owned(_item) > 0) ? _item : first);
            Refresh();
        }

        public void SellFromPack(string id)
        {
            if (!_rows.Any(r => r.Item.Id == id))
            {
                SelectItem(null);
                _receipt = "This item cannot be traded at the Tradehall.";
                _gameMessage(_receipt);
                Refresh();
                return;
            }
            SetMode(false);
            FilterList();
            SelectItem(id);
            Refresh();
        }

        string FilterList()
        {
            string first = null;
            string q = _search.text.Trim();
            var cheapest = new Dictionary<string, int>();
            if (_buy)
                foreach (var o in _sim.State.Orders)
                    if (!o.Buy && o.Remaining > 0 && o.Owner != Player.Id && (!cheapest.TryGetValue(o.Item, out int c) || o.Price < c)) cheapest[o.Item] = o.Price;
            // goods on sale first, so the catalog opens on what you can buy right now
            string order = _buy ? string.Join(",", cheapest.Keys.OrderBy(k => k)) : "";
            if (order != _catalogOrder)
            {
                _catalogOrder = order;
                int index = 1;
                foreach (var row in _rows.OrderByDescending(r => _buy && cheapest.ContainsKey(r.Item.Id)).ThenBy(r => r.Item.Name)) row.Button.transform.SetSiblingIndex(index++);
            }
            foreach (var row in _rows.OrderBy(r => r.Button.transform.GetSiblingIndex()))
            {
                long value = _buy ? (cheapest.TryGetValue(row.Item.Id, out int c) ? c : 0) : Owned(row.Item.Id);
                bool show = (_buy || value > 0) && row.Item.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                if (row.Button.gameObject.activeSelf != show) row.Button.gameObject.SetActive(show);
                if (!show) continue;
                first ??= row.Item.Id;
                if (value != row.Displayed) { row.Count.text = value > 0 ? UiKit.Coins(value) : "—"; row.Displayed = value; }
            }
            _emptyList.gameObject.SetActive(first == null);
            if (first == null) _emptyList.text = q.Length > 0 ? "No matching items." : "No tradeable items in your pack or bank.";
            return first;
        }

        void SelectItem(string id)
        {
            _item = id;
            _receipt = null;
            _chartDay = -1;
            foreach (var row in _rows) row.Button.image.color = row.Item.Id == id ? SelectedColor : RowColor;
            _ticket.gameObject.SetActive(id != null);
            _icon.enabled = id != null;
            _owned.text = "";
            _name.text = id == null ? "Choose an item" : _sim.Db.ItemName(id);
            if (id == null) { _chart.enabled = false; _historyInfo.text = ""; return; }
            _icon.sprite = Icons.For(_sim.Db.Item(id));
            int price = Quote(!_buy).price;
            _price.SetTextWithoutNotify((price > 0 ? price : _sim.Exchange.Guide(id)).ToString());
            _qty.SetTextWithoutNotify("1");
        }

        void DraftChanged()
        {
            _receipt = null;
            RefreshTicket();
        }

        public void Refresh()
        {
            var window = (RectTransform)transform.parent;
            var space = ((RectTransform)window.parent).rect.size;
            window.localScale = Vector3.one * Mathf.Min(1, (space.x - 12) / window.rect.width, (space.y - 12) / window.rect.height);
            _balance.text = $"{Coins(Player.Coins)} available";
            _offer.gameObject.SetActive(!_tradesView);
            _tradesPanel.gameObject.SetActive(_tradesView);
            if (_tradesView && !_buy) SetMode(true);
            _tradesTab.image.color = _tradesView ? SelectedColor : RowColor;
            _buyTab.image.color = _buy && !_tradesView ? UiKit.PlayCol : RowColor;
            FilterList();
            if (_tradesView) { RefreshTrades(); return; }
            _tradesSignature = null;
            RefreshTicket();
            RefreshOrders();
        }

        void RefreshTicket()
        {
            if (_item == null) { _status.text = _receipt ?? ""; return; }
            var ask = Quote(false);
            var bid = Quote(true);
            _ask.text = ask.price == 0 ? "No sellers" : $"{Coins(ask.price)}  ·  {ask.qty:N0} for sale";
            _bid.text = bid.price == 0 ? "No buyers" : $"{Coins(bid.price)}  ·  {bid.qty:N0} wanted";
            int guide = _sim.Exchange.Guide(_item);
            _owned.text = $"Pack {Player.Inv.Count(_item):N0}   ·   Bank {Player.Bank.Count(_item):N0}   ·   Guide {Coins(guide)}";
            var quote = _buy ? ask : bid;
            _best.interactable = quote.price > 0;
            _max.interactable = MaxQuantity() > 0;
            bool validQty = int.TryParse(_qty.text, out int qty) && qty > 0;
            bool validPrice = int.TryParse(_price.text, out int price) && price > 0;
            long gross = (long)price * qty;
            int tax = GameRules.ExchangeTaxPercent;
            _total.text = !validQty || !validPrice ? "" : _buy ? $"Max cost  {Coins(gross)}" : $"Est. after tax  {Coins(gross - gross * tax / 100)}";
            string error = null;
            if (Player.Ironman) error = "Ironman characters cannot trade at the Tradehall.";
            else if (!validQty || !validPrice) error = "Enter a positive whole number for quantity and price.";
            else if (gross > Exchange.MaxOfferTotal) error = $"An offer can't be worth more than {Exchange.MaxOfferTotal:N0} coins.";
            else if (_buy && gross > Player.Coins) error = "You need more coins for this offer.";
            else if (!_buy && qty > Owned(_item)) error = $"You have {Owned(_item):N0} available to sell.";
            else if (_sim.Exchange.OrdersOf(Player.Id).Count() >= Exchange.MaxOrdersPerAgent) error = "All offer slots are in use.";
            _submit.interactable = error == null;
            _status.text = _receipt ?? error ?? MatchPreview(qty, price);
            _status.color = _receipt != null ? UiKit.Gold : error != null ? UiKit.Red : UiKit.Dim;
            RefreshHistory();
        }

        string MatchPreview(int qty, int price)
        {
            long available = _sim.Exchange.OrdersFor(_item, !_buy)
                .Where(o => o.Owner != Player.Id && (_buy ? o.Price <= price : o.Price >= price))
                .Sum(o => (long)o.Remaining);
            string match = available == 0 ? (_buy ? "Your offer will wait for a seller." : "Your offer will wait for a buyer.")
                : available < qty ? $"{available:N0} of {qty:N0} can fill now. The rest stays open."
                : $"All {qty:N0} can fill now.";
            return match + (_buy ? " Items go to your bank." : $" Coins go to your bank after {GameRules.ExchangeTaxPercent}% tax.");
        }

        void Submit()
        {
            RefreshTicket();
            if (_item == null || !_submit.interactable) return;
            int qty = int.Parse(_qty.text), price = int.Parse(_price.text);
            var order = _sim.Player.PlaceOrder(_item, _buy, qty, price);
            if (order == null) _receipt = _sim.Player.Message;
            else
            {
                string name = _sim.Db.ItemName(_item);
                string side = _buy ? "Buy" : "Sell";
                if (order.Filled == 0) _receipt = $"{side} offer open for {qty:N0} × {name} at {Coins(price)} each.";
                else
                {
                    _receipt = _buy ? $"Bought {order.Filled:N0} × {name}. Items sent to your bank."
                                    : $"Sold {order.Filled:N0} × {name}. Coins sent to your bank.";
                    if (order.Remaining > 0) _receipt += $" {order.Remaining:N0} still open.";
                }
                Sfx.Play("coins");
            }
            _gameMessage(_receipt);
            Refresh();
        }

        void RefreshOrders()
        {
            var orders = _sim.Exchange.OrdersOf(Player.Id).ToList();
            string signature = string.Join(",", orders.Select(o => $"{o.Id}:{o.Filled}"));
            if (_orderSignature == signature) return;
            _orderSignature = signature;
            UiKit.Clear(_orders);
            _ordersHeading.text = $"Open offers   {orders.Count} / {Exchange.MaxOrdersPerAgent}";
            if (orders.Count == 0) UiKit.Label(_orders, "You have no open offers.", 15, UiKit.Dim).Size(34);
            foreach (var order in orders)
            {
                var row = UiKit.Row(_orders, 40, 6);
                var text = UiKit.Label(row.transform, $"{(order.Buy ? "Buy" : "Sell")}  {_sim.Db.ItemName(order.Item)}\n{order.Filled:N0} / {order.Qty:N0} filled  ·  {Coins(order.Price)} each", 14);
                text.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                UiKit.Button(row.transform, "Cancel", () =>
                {
                    if (!_sim.Exchange.Cancel(order)) { Refresh(); return; }
                    _receipt = order.Buy ? "Offer cancelled. Reserved coins returned to your bank." : "Offer cancelled. Unsold items returned to your bank.";
                    _gameMessage(_receipt);
                    Refresh();
                }, null, 14).Size(36, 76);
            }
        }

        void RefreshHistory()
        {
            var market = _sim.Exchange.Market(_item);
            var history = market.History;
            var last = history.LastOrDefault();
            _historyInfo.text = last == null ? $"{market.VolumeToday:N0} traded today · No daily history yet"
                : $"{market.VolumeToday:N0} traded today · Last average {last.Avg:N0}";
            if (_chartDay == _sim.Day) return;
            _chartDay = _sim.Day;
            _chart.enabled = history.Count >= 2;
            int heightUsed = _chart.enabled ? 100 : 48;
            _history.sizeDelta = new Vector2(0, heightUsed);
            _listScroll.viewport.offsetMin = new Vector2(0, heightUsed + 8);
            if (!_chart.enabled) return;
            const int width = 256, height = 48;
            if (_chartTexture == null) _chart.texture = _chartTexture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            int min = history.Min(p => p.Avg), max = history.Max(p => p.Avg);
            long peak = Math.Max(1, history.Max(p => p.Volume));
            for (int x = 0; x < width; x++)
            {
                float sample = x / (float)(width - 1) * (history.Count - 1);
                int i = (int)sample;
                float value = Mathf.Lerp(history[i].Avg, history[Math.Min(i + 1, history.Count - 1)].Avg, sample - i);
                int y = max == min ? height / 2 : 2 + Mathf.RoundToInt((value - min) / (max - min) * (height - 5));
                int volume = Mathf.RoundToInt(history[i].Volume / (float)peak * 16);
                for (int v = 0; v < volume; v++) pixels[v * width + x] = SelectedColor;
                pixels[y * width + x] = pixels[(y + 1) * width + x] = UiKit.Gold;
            }
            _chartTexture.SetPixels(pixels);
            _chartTexture.Apply();
        }

        void OnDestroy() { if (_chartTexture != null) Destroy(_chartTexture); }
    }
}
