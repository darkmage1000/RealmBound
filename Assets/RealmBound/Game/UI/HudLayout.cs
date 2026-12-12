using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>
    /// Choosing what stays on screen. The Settings tab has a switch for the chat box, the minimap and the status box, and a
    /// "Hide all" / "Show all" button for all three; H does the same on a keyboard. The side panel (pack, tabs, Settings)
    /// always stays, so the way back is never hidden; its size is set with Interface scale. Remembered per device.
    /// </summary>
    public partial class Hud
    {
        GameObject _statusGo, _miniGo, _miniBtnsGo, _chatGo;
        int _chatUnread;

        static readonly (string id, string label, string what)[] HudParts =
        {
            ("chat", "Chat box", "messages and the chat line"),
            ("map", "Minimap", "tap it for the full map; with the Inspector and Population buttons"),
            ("status", "Status box", "life points, world, place, time and coins"),
        };

        static bool HudShown(string part) => PlayerPrefs.GetInt("rb.hud." + part, 1) == 1;
        static void SetHudShown(string part, bool on) => PlayerPrefs.SetInt("rb.hud." + part, on ? 1 : 0);

        void BuildHudToggles()
        {
            SetHudShown("side", true);   // older builds could hide the side panel; it always shows now
            ApplyHud();
        }

        /// <summary>The "Show on screen" part of the Settings tab.</summary>
        void HudSettings(Transform list)
        {
            UiKit.Label(list, "Show on screen", 15, UiKit.Gold).Size(22);
            bool anyShown = HudParts.Any(p => HudShown(p.id));
            UiKit.Button(list, anyShown ? "Hide all\n<size=11>chat, minimap and status box (H on a keyboard)</size>"
                                        : _chatUnread > 0 ? $"Show all ({Mathf.Min(_chatUnread, 99)} new in chat)" : "Show all",
                () => { ToggleAllHud(); RefreshSide(true); }, null, 14).Size(42);
            foreach (var (id, label, what) in HudParts)
            {
                var part = id;
                bool on = HudShown(id);
                UiKit.Button(list, $"{label}: {(on ? "shown" : "hidden")}\n<size=11>{what}</size>", () => { SetHudShown(part, !HudShown(part)); ApplyHud(); RefreshSide(true); },
                    on ? UiKit.PlayCol : (Color?)null, 14).Size(42);
            }
            UiKit.Label(list, "The side panel always stays. Make it bigger or smaller with Interface scale below.", 12, UiKit.Dim).Size(34);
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
            if (_side) _side.gameObject.SetActive(true);
            bool chat = HudShown("chat");
            if (_chatGo) _chatGo.SetActive(chat);
            if (chat) _chatUnread = 0;
            // the joystick sits beside the chat box; with chat hidden it moves to the corner
            if (_joy) _joy.anchoredPosition = new Vector2(chat ? 560 : 40, 40);
        }

        /// <summary>Counts chat lines that arrive while the chat box is hidden; "Show all" in Settings shows the count.</summary>
        void NoteHiddenChat()
        {
            if (HudShown("chat")) return;
            _chatUnread++;
        }
    }
}
