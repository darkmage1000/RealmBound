using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Sim;
using RealmBound.Game.Audio;
using RealmBound.Game.Render;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>Prayer book: toggle prayers that drain points while active; recharge at altars or with prayer tonics.</summary>
    public partial class Hud
    {
        Text _prayerShortcut, _prayerInfo;
        Image _prayerFill;
        readonly List<(PrayerDef prayer, Image bg, Text label)> _prayerButtons = new List<(PrayerDef, Image, Text)>();
        static readonly Color PrayerOn = new Color(0.62f, 0.52f, 0.2f, 1f);
        static readonly Color PrayerOff = new Color(0.16f, 0.14f, 0.11f, 0.95f);
        static readonly Color PrayerLocked = new Color(0.09f, 0.08f, 0.07f, 0.9f);

        void BuildPrayerShortcut(RectTransform statusPanel)
        {
            var b = UiKit.Button(statusPanel, "Prayer", OpenPrayer, null, 16);
            b.GetComponent<RectTransform>().Place(Vector2.zero, Vector2.up, new Vector2(0, -45), new Vector2(260, 36));
            _prayerShortcut = b.GetComponentInChildren<Text>();
        }

        void OpenPrayer()
        {
            CloseContextMenu();
            _tab = "prayer"; ShowHudPart("side");
            RefreshSide(_builtTab != _tab);
        }

        void UpdatePrayerShortcut()
        {
            if (_prayerShortcut == null) return;
            int max = GameRules.MaxPrayer(H);
            string on = H.ActivePrayers.Count > 0 ? $"   ·   {H.ActivePrayers.Count} active" : "";
            _prayerShortcut.text = $"Prayer   {Mathf.CeilToInt(H.PrayerPoints)} / {max}{on}";
            _prayerShortcut.color = H.ActivePrayers.Count > 0 ? UiKit.Gold : UiKit.TextCol;
        }

        void BuildPrayerTab()
        {
            _prayerButtons.Clear();
            var title = UiKit.Label(_sideBody, "Prayer book", 20, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Anchor(Vector2.up, Vector2.one, new Vector2(4, -30), new Vector2(-120, 0));
            var off = UiKit.Button(_sideBody, "All off", () => { foreach (var id in H.ActivePrayers.ToList()) _sim.Player.TogglePrayer(id); RefreshSide(false); }, null, 14);
            off.GetComponent<RectTransform>().Place(Vector2.one, Vector2.one, Vector2.zero, new Vector2(110, 28));

            var bar = UiKit.Bar(_sideBody, MeshKit.Hex("#d8c860"), out _prayerFill);
            bar.rectTransform.Anchor(Vector2.up, Vector2.one, new Vector2(2, -54), new Vector2(-2, -36));
            _prayerInfo = UiKit.Label(bar.transform, "", 13, Color.black, TextAnchor.MiddleCenter, FontStyle.Bold);
            _prayerInfo.rectTransform.Fill();

            var list = UiKit.ScrollList(_sideBody, out var scroll, 4);
            scroll.viewport.Anchor(Vector2.zero, Vector2.one, new Vector2(0, 40), new Vector2(0, -58));
            Object.DestroyImmediate(list.GetComponent<VerticalLayoutGroup>());   // one layout group per object
            var grid = list.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(100, 50); grid.spacing = new Vector2(4, 4);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 3;
            grid.padding = new RectOffset(2, 2, 2, 2);
            foreach (var p in Db.PrayerList)
            {
                var prayer = p;
                var bg = UiKit.Panel(list, p.Id, PrayerOff, false);
                var label = UiKit.Label(bg.transform, "", 13, UiKit.TextCol, TextAnchor.MiddleCenter);
                label.rectTransform.Fill(3);
                var h = bg.gameObject.AddComponent<UiHover>();
                h.Tip = () => $"<b>{prayer.Name}</b> (Prayer {prayer.Level})\n{prayer.Description}\nDrains {prayer.DrainPerMinute:0.#} points per minute";
                h.OnLeft = () =>
                {
                    if (_sim.Player.TogglePrayer(prayer.Id)) Sfx.Play(H.ActivePrayers.Contains(prayer.Id) ? "pm" : "click", 0.6f);
                    else Game(_sim.Player.Message);
                    RefreshSide(false);
                };
                _prayerButtons.Add((p, bg, label));
            }
            var hint = UiKit.Label(_sideBody, "Recharge by praying at an altar (Chapel of Dawn) or drinking a prayer tonic.", 12, UiKit.Dim, TextAnchor.MiddleCenter);
            hint.rectTransform.Anchor(Vector2.zero, Vector2.right, new Vector2(2, 2), new Vector2(-2, 36));
        }

        void RefreshPrayerTab()
        {
            if (_prayerFill == null) return;
            int max = GameRules.MaxPrayer(H);
            UiKit.SetFill(_prayerFill, H.PrayerPoints / Mathf.Max(1, max));
            float drain = GameRules.PrayerDrain(Db, H);
            _prayerInfo.text = $"{Mathf.CeilToInt(H.PrayerPoints)} / {max} points" + (drain > 0 ? $"  ·  -{drain:0.#}/min" : "");
            int lvl = H.Skills.Level("prayer");
            foreach (var (p, bg, label) in _prayerButtons)
            {
                bool unlocked = lvl >= p.Level, on = H.ActivePrayers.Contains(p.Id);
                bg.color = on ? PrayerOn : unlocked ? PrayerOff : PrayerLocked;
                label.color = on ? new Color(0.12f, 0.09f, 0.04f) : UiKit.TextCol;   // dark text stays readable on gold
                var sh = label.GetComponent<Shadow>(); if (sh) sh.enabled = !on;
                label.text = unlocked ? $"<b>{p.Name}</b>\n<size=11>{Short(p)}</size>" : $"<color=#{UiKit.Hex(UiKit.Dim)}>{p.Name}\n<size=11>Level {p.Level}</size></color>";
            }
        }

        static string Short(PrayerDef p)
        {
            if (p.Protect != CombatStyle.None) return $"Ward: {p.Protect}";
            if (p.RegenMult > 1) return "Faster healing";
            var parts = new List<string>();
            if (p.AttackPct > 0) parts.Add($"Att +{p.AttackPct}%");
            if (p.StrengthPct > 0) parts.Add($"Str +{p.StrengthPct}%");
            if (p.DefensePct > 0) parts.Add($"Def +{p.DefensePct}%");
            if (p.RangedPct > 0) parts.Add($"Rng +{p.RangedPct}%");
            if (p.MagicPct > 0) parts.Add($"Mag +{p.MagicPct}%");
            return string.Join(" ", parts.Take(2));
        }
    }
}
