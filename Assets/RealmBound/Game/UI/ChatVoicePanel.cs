using System;
using RealmBound.Game.App;
using UnityEngine;

namespace RealmBound.Game.UI
{
    /// <summary>
    /// The "Smarter chat" settings section, shown in both the launcher's and the in-game Settings tab.
    /// The optional on-device chat model rewords what adventurers say to you; it never changes what they say.
    /// </summary>
    public class ChatVoicePanel
    {
        ChatVoice.State _shown;
        int _pct = -1;

        public void Build(Transform list, Action refresh, int titleSize = 15)
        {
            var v = ChatVoice.I;
            if (v == null) return;
            UiKit.Label(list, "Smarter chat (on-device AI)", titleSize, UiKit.Gold).Size(titleSize + 8);
            UiKit.Label(list, v.StatusText(), 13, UiKit.Dim).Size(48);
            string download = $"Download chat model ({ChatVoice.ModelBytes / 1048576} MB, once)";
            switch (v.Status)
            {
                case ChatVoice.State.Off when !ChatVoice.Downloaded:
                case ChatVoice.State.NotDownloaded:
                    UiKit.Button(list, download, () => { v.Download(); refresh(); }, UiKit.PlayCol, 14).Size(34);
                    if (v.Status == ChatVoice.State.NotDownloaded) UiKit.Button(list, "Keep it off", () => { v.TurnOff(); refresh(); }, null, 14).Size(30);
                    break;
                case ChatVoice.State.Off:
                    UiKit.Button(list, "Smarter chat: off (tap to turn on)", () => { v.TurnOn(); refresh(); }, null, 14).Size(34); break;
                case ChatVoice.State.Downloading:
                case ChatVoice.State.Loading:
                    UiKit.Button(list, "Cancel", () => { v.TurnOff(); refresh(); }, null, 14).Size(30); break;
                case ChatVoice.State.Ready:
                    UiKit.Button(list, "Smarter chat: on (tap to turn off)", () => { v.TurnOff(); refresh(); }, UiKit.PlayCol, 14).Size(34); break;
                default:
                    UiKit.Button(list, "Try again", () => { v.TurnOn(); refresh(); }, null, 14).Size(30);
                    UiKit.Button(list, "Turn it off", () => { v.TurnOff(); refresh(); }, null, 14).Size(30); break;
            }
            _shown = v.Status; _pct = (int)(v.Progress * 100);
        }

        /// <summary>Whether the section is out of date (the model's state or download progress moved on).</summary>
        public bool Stale()
        {
            var v = ChatVoice.I;
            return v != null && (v.Status != _shown || v.Status == ChatVoice.State.Downloading && (int)(v.Progress * 100) != _pct);
        }
    }
}
