using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Game.Audio;
using RealmBound.Game.Render;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>The face-to-face trade window: your offer on the left, theirs on the right, both accept to swap.</summary>
    public partial class Hud
    {
        bool _tradeOpen;

        /// <summary>Ask someone standing near you to trade, and open the window if they agree.</summary>
        public void OpenTrade(int id)
        {
            if (!_sim.Player.RequestTrade(id)) { Game(_sim.Player.Message); return; }
            Sfx.Play("click", 0.5f);
            var o = _sim.Player.TradePartner;
            Text status = null, mineInfo = null, theirInfo = null, accepts = null;
            RectTransform mine = null, theirs = null;
            Button accept = null, gift = null;
            int seen = -1;
            OpenWindow("Trade with " + o.Name, new Vector2(660, 560), body =>
            {
                _tradeOpen = true;
                status = UiKit.Label(body, "", 15, UiKit.TextCol, TextAnchor.MiddleLeft);
                status.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -40), Vector2.zero);

                // two columns: what you give, what you get
                var cols = UiKit.Rect("cols", body).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 128), new Vector2(0, -44));
                var hl = cols.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 8; hl.childControlWidth = true; hl.childForceExpandWidth = true; hl.childControlHeight = true; hl.childForceExpandHeight = true;
                mine = Column(cols, "Your offer", out mineInfo);
                theirs = Column(cols, o.Name + "'s offer", out theirInfo);

                // coins, gift, accept
                var coinRow = UiKit.Rect("coins", body).Anchor(Vector2.zero, new Vector2(1, 0), new Vector2(0, 86), new Vector2(0, 120));
                var ch = coinRow.gameObject.AddComponent<HorizontalLayoutGroup>(); ch.spacing = 4; ch.childControlWidth = true; ch.childForceExpandWidth = true; ch.childControlHeight = true;
                foreach (var n in new[] { 100, 1000, 10000 })
                {
                    int nn = n;
                    UiKit.Button(coinRow, $"+{UiKit.Coins(n)} coins", () => OfferCoins(nn), null, 13);
                }
                UiKit.Button(coinRow, "All coins", () => OfferCoins(int.MaxValue), null, 13);
                gift = UiKit.Button(coinRow, "Gift: off", () => { var t = _sim.Player.Trade; if (t != null) _sim.Player.TradeGift(!t.Gift); }, null, 13);

                accepts = UiKit.Label(body, "", 14, UiKit.Dim, TextAnchor.MiddleCenter);
                accepts.rectTransform.Anchor(Vector2.zero, new Vector2(1, 0), new Vector2(0, 46), new Vector2(0, 82));
                var btns = UiKit.Rect("btns", body).Anchor(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 42));
                var bh = btns.gameObject.AddComponent<HorizontalLayoutGroup>(); bh.spacing = 6; bh.childControlWidth = true; bh.childForceExpandWidth = true; bh.childControlHeight = true;
                accept = UiKit.Button(btns, "Accept", () => { _sim.Player.TradeAccept(); seen = -1; }, UiKit.PlayCol, 17);
                UiKit.Button(btns, "Close", () => { _sim.Player.TradeClose(); }, null, 17);
            }, () =>
            {
                var t = _sim.Player.Trade;
                if (t == null || mine == null) return;
                if (!t.Open)
                {
                    // done or cancelled: say how it went and put the window away
                    string outcome = t.Outcome;
                    CloseAllWindows();
                    if (outcome != null) Game(outcome);
                    if (outcome != null && outcome.StartsWith("Trade done") || outcome != null && outcome.StartsWith("You gave")) Sfx.Play("coins", 0.6f);
                    return;
                }
                if (t.Version == seen) return;
                seen = t.Version;
                status.text = $"<color=#ffd060>{o.Name}</color>: “{t.Status}”\n<size=12><color=#{UiKit.Hex(UiKit.Dim)}>Tap items in your pack to offer them. Tap an item in your offer to take it back.</color></size>";
                Fill(mine, t.Mine, true);
                Fill(theirs, t.Theirs, false);
                mineInfo.text = Worth(t.Mine);
                theirInfo.text = Worth(t.Theirs);
                gift.SetLabel(t.Gift ? "<color=#70e070>Gift: on</color>" : "Gift: off");
                accepts.text = $"You: {(t.MineAccepted ? "<color=#70e070>accepted</color>" : "not yet")}     {o.Name}: {(t.TheirsAccepted ? "<color=#70e070>accepted</color>" : t.ReplyTick > 0 ? "looking it over…" : "not yet")}";
                accept.SetLabel(t.MineAccepted ? "Waiting for them…" : t.TheirsAccepted ? "Accept (they have)" : "Accept");
            });
        }

        RectTransform Column(Transform parent, string title, out Text info)
        {
            var panel = UiKit.Panel(parent, "col", new Color(0.1f, 0.085f, 0.07f, 0.9f), true);
            var head = UiKit.Label(panel.transform, $"<b>{title}</b>", 15, UiKit.TextCol, TextAnchor.MiddleCenter);
            head.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(4, -26), new Vector2(-4, -2));
            info = UiKit.Label(panel.transform, "", 12, UiKit.Dim, TextAnchor.MiddleCenter);
            info.rectTransform.Anchor(Vector2.zero, new Vector2(1, 0), new Vector2(4, 2), new Vector2(-4, 22));
            var list = UiKit.ScrollList(panel.transform, out _);
            ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, new Vector2(4, 24), new Vector2(-4, -28));
            return list;
        }

        void Fill(RectTransform list, List<ItemStack> items, bool yours)
        {
            UiKit.Clear(list);
            if (items.Count == 0) { UiKit.Label(list, "nothing yet", 13, UiKit.Dim, TextAnchor.MiddleCenter).Size(30); return; }
            foreach (var st in items.ToList())
            {
                var s = st; var d = Db.Item(s.Id);
                var row = UiKit.Row(list, 40, 6);
                var icon = UiKit.Rect("i", row.transform).gameObject.AddComponent<Image>(); icon.sprite = Icons.For(d); icon.preserveAspect = true; icon.Size(36, 36);
                var lbl = UiKit.Label(row.transform, s.Id == "coins" ? (s.Qty == 1 ? "1 coin" : $"{s.Qty:N0} coins") : s.Qty > 1 ? $"{d.Name} x{s.Qty:N0}" : d.Name, 14);
                lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                lbl.raycastTarget = true;
                var h = lbl.gameObject.AddComponent<UiHover>();
                h.Tip = () => ItemTip(s.Id);
                if (yours)
                {
                    h.OnLeft = () => _sim.Player.TradeTakeBack(s.Id, s.Id == "coins" || d.Stackable ? s.Qty : 1);
                    h.OnRight = () => _sim.Player.TradeTakeBack(s.Id, s.Qty);
                }
            }
        }

        string Worth(List<ItemStack> items)
        {
            long v = items.Sum(x => x.Id == "coins" ? x.Qty : (long)_sim.Exchange.Guide(x.Id) * x.Qty);
            return items.Count == 0 ? "" : $"worth about {v:N0} coins (Tradehall guide)";
        }

        void OfferCoins(int n)
        {
            int can = _sim.Player.TradeOfferable("coins");
            if (can <= 0) { Game("You have no coins in your pack to offer."); return; }
            if (!_sim.Player.TradeOffer("coins", Mathf.Min(n, can))) Game(_sim.Player.Message);
        }

        /// <summary>A tap on an item in your pack while trading puts it in your offer.</summary>
        void TradeFromPack(string item, int qty)
        {
            if (!_sim.Player.TradeOffer(item, qty)) Game(_sim.Player.Message);
            else Sfx.Play("click", 0.3f);
        }
    }
}
