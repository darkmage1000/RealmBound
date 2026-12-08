using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>
    /// Choosing what stays on screen. The Settings tab has a switch for each big panel (chat, the side panel, the minimap
    /// and the status box). One small button on screen hides everything at once and brings it all back ("Hide all" /
    /// "Show all"); H does the same on a keyboard. Remembered per device.
    /// </summary>
    public partial class Hud
    {
        GameObject _statusGo, _miniGo, _miniBtnsGo, _chatGo;
        Button _hideAllBtn;
        int _chatUnread;

        static readonly (string id, string label, string what)[] HudParts =
        {
            ("chat", "Chat box", "messages and the chat line"),
            ("side", "Side panel", "pack, gear, skills, quests and these settings"),
            ("map", "Minimap", "tap it for the full map; with the Inspector and Population buttons"),
            ("status", "Status box", "life points, world, place, time and coins"),
        };

        static bool HudShown(string part) => PlayerPrefs.GetInt("rb.hud." + part, 1) == 1;
        static void SetHudShown(string part, bool on) => PlayerPrefs.SetInt("rb.hud." + part, on ? 1 : 0);

        void BuildHudToggles()
        {
            _hideAllBtn = UiKit.Button(_canvas, "Hide all", ToggleAllHud, new Color(0.2f, 0.16f, 0.12f, 0.8f), 14);
            _hideAllBtn.GetComponent<RectTransform>().Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -218), new Vector2(110, 36));
            ApplyHud();
        }

        /// <summary>The "Show on screen" part of the Settings tab.</summary>
        void HudSettings(Transform list)
        {
            UiKit.Label(list, "Show on screen", 15, UiKit.Gold).Size(22);
            foreach (var (id, label, what) in HudParts)
            {
                var part = id;
                bool on = HudShown(id);
                UiKit.Button(list, $"{label}: {(on ? "shown" : "hidden")}\n<size=11>{what}</size>", () => { SetHudShown(part, !HudShown(part)); ApplyHud(); RefreshSide(true); },
                    on ? UiKit.PlayCol : (Color?)null, 14).Size(42);
            }
            UiKit.Label(list, "The Hide all button on the left clears the screen; tap it again (Show all) to bring everything back.", 12, UiKit.Dim).Size(34);
        }

        /// <summary>Hide every panel, or show them all again.</summary>
        void ToggleAllHud()
        {
            bool anyShown = HudParts.Any(p => HudShown(p.id));
            foreach (var p in HudParts) SetHudShown(p.id, !anyShown);
            ApplyHud();
        }

        /// <summary>Make sure a panel is showing (a hotkey, or Enter for chat, brings its panel back).</summary>
        void ShowHudPart(string part)
        {
            if (HudShown(part)) return;
            SetHudShown(part, true);
            ApplyHud();
        }

        void OpenTab(string tab) { _tab = tab; ShowHudPart("side"); RefreshSide(true); }

        void ApplyHud()
        {
            if (_statusGo) _statusGo.SetActive(HudShown("status"));
            bool map = HudShown("map");
            if (_miniGo) _miniGo.SetActive(map);
            if (_miniBtnsGo) _miniBtnsGo.SetActive(map);
            if (!map && _miniCam) _miniCam.enabled = false;
            if (_side) _side.gameObject.SetActive(HudShown("side"));
            bool chat = HudShown("chat");
            if (_chatGo) _chatGo.SetActive(chat);
            if (chat) _chatUnread = 0;
            // the joystick sits beside the chat box; with chat hidden it moves to the corner
            if (_joy) _joy.anchoredPosition = new Vector2(chat ? 560 : 40, 40);
            RefreshHideAll();
        }

        void RefreshHideAll()
        {
            if (!_hideAllBtn) return;
            bool anyShown = HudParts.Any(p => HudShown(p.id));
            _hideAllBtn.SetLabel(anyShown ? "Hide all" : _chatUnread > 0 ? $"Show all ({Mathf.Min(_chatUnread, 99)} new)" : "Show all");
            ((RectTransform)_hideAllBtn.transform).sizeDelta = new Vector2(!anyShown && _chatUnread > 0 ? 160 : 110, 36);
        }

        /// <summary>Counts chat lines that arrive while the chat box is hidden; "Show all" shows the count.</summary>
        void NoteHiddenChat()
        {
            if (HudShown("chat")) return;
            _chatUnread++;
            RefreshHideAll();
        }
    }
}
