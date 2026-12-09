using RealmBound.Core.Sim;
using RealmBound.Game.App;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>
    /// While you're a ghost: where your grave is and how long it lasts, and the two ways back. Come back to life at a
    /// waystone (the grave is left behind), or walk to the grave and pay the gravedigger to take your things and carry on there.
    /// </summary>
    public partial class Hud
    {
        /// <summary>Where you fell (the client knows the exact spot; the simulation only knows the place).</summary>
        public Vector3? GravePos;
        public static readonly Color GhostCol = new Color(0.62f, 0.85f, 1f);

        RectTransform _ghostPanel;
        Text _ghostText;
        Button _reviveBtn, _recoverBtn, _graveMapBtn;

        void BuildGhost()
        {
            _ghostPanel = UiKit.Panel(_canvas, "ghost", new Color(0.08f, 0.1f, 0.16f, 0.92f)).rectTransform
                .Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(620, 132));
            _ghostText = UiKit.Label(_ghostPanel, "", 16, GhostCol, TextAnchor.UpperCenter);
            _ghostText.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(10, 48), new Vector2(-10, -6));
            var row = UiKit.Rect("ghost buttons", _ghostPanel).Anchor(Vector2.zero, new Vector2(1, 0), new Vector2(8, 6), new Vector2(-8, 44));
            var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 6; hl.childControlWidth = hl.childControlHeight = true; hl.childForceExpandWidth = true;
            _reviveBtn = UiKit.Button(row, "Live again here", () => { _sim.Player.ReviveHere(); Game(_sim.Player.Message); }, null, 14);
            _recoverBtn = UiKit.Button(row, "Recover my things", () => { _sim.Player.RecoverGrave(); Game(_sim.Player.Message); }, UiKit.PlayCol, 14);
            _graveMapBtn = UiKit.Button(row, "Grave on map", () => { if (H.Grave != null) OpenMap(H.Grave.Location); }, null, 14);
            _ghostPanel.gameObject.SetActive(false);
        }

        void UpdateGhost()
        {
            if (_ghostPanel == null) return;
            bool ghost = H.Ghost && H.Grave != null;
            if (_ghostPanel.gameObject.activeSelf != ghost) _ghostPanel.gameObject.SetActive(ghost);
            if (!ghost) return;
            var g = H.Grave;
            long left = System.Math.Max(0, g.ExpireTick - _sim.Tick);
            int secs = (int)(left * Simulation.TickSeconds);
            int fee = ActionRunner.GraveFee(g.Value);
            bool atGrave = H.Location == g.Location && H.World == g.World;
            bool atStone = GameRules.HasWaystone(Db, H, H.Location);
            int items = 0; foreach (var i in g.Items) items += i.Id == "coins" ? 0 : i.Qty;
            _ghostText.text = $"<b>You are a ghost.</b>  Your grave at <b>{Db.LocName(g.Location)}</b> holds {items} item{(items == 1 ? "" : "s")} (~{UiKit.Coins(g.Value)} coins) for <b>{secs / 60}:{secs % 60:00}</b>.\n"
                + (atGrave ? $"You're at your grave: recover everything for a {fee:N0}-coin fee and carry on here."
                   : atStone ? $"Live again at this waystone (your things are lost), or walk back to the grave and pay {fee:N0} coins to recover them."
                   : $"Walk to your grave to recover your things ({fee:N0} coins), or to a waystone to live again without them.");
            _reviveBtn.interactable = atStone;
            _recoverBtn.interactable = atGrave;
            _recoverBtn.SetLabel(atGrave ? $"Recover my things ({fee:N0})" : "Recover my things");
        }

        /// <summary>The grave on the minimap, pinned to the rim when it's off the edge.</summary>
        void GraveMark(System.Collections.Generic.List<(Vector3, Color, float)> marks)
        {
            if (H.Grave == null || H.Grave.World != H.World) return;
            var pos = GravePos ?? GameApp.I.Layout.Center(H.Grave.Location);
            marks.Add((pos, GhostCol, 13f));
        }
    }
}
