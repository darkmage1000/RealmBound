using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.App;
using RealmBound.Game.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    public partial class Hud
    {
        RectTransform _chatContent; ScrollRect _chatScroll; InputField _chatInput; Text _chatTarget;
        RectTransform _typingBar; Text _typingText;
        string _chatTab = "All";
        int _pmTarget = -1;
        readonly List<(ChatMessage msg, bool game)> _chatLog = new List<(ChatMessage, bool)>();
        static readonly string[] ChatTabs = { "All", "World", "Local", "Trade", "Help", "Clan", "Party", "Private", "System" };
        readonly Dictionary<string, Button> _tabButtons = new Dictionary<string, Button>();
        bool _chatDirty;

        void BuildChat()
        {
            var box = UiKit.Panel(_canvas, "chat", new Color(0.06f, 0.05f, 0.04f, 0.82f)).rectTransform;
            _chatGo = box.gameObject;
            box.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 10), new Vector2(560, 270));
            var tabs = UiKit.Rect("tabs", box).Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(4, -30), new Vector2(-4, -3));
            var hl = tabs.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 2; hl.childControlWidth = true; hl.childForceExpandWidth = true; hl.childControlHeight = true;
            foreach (var t in ChatTabs)
            {
                var tt = t;
                _tabButtons[t] = UiKit.Button(tabs, t, () => { _chatTab = tt; if (tt != "Private") _pmTarget = -1; RebuildChat(); }, null, 13);
            }
            _chatContent = UiKit.ScrollList(box, out _chatScroll, 0);
            ((RectTransform)_chatContent.parent).Anchor(Vector2.zero, Vector2.one, new Vector2(4, 36), new Vector2(-4, -32));
            _chatTarget = UiKit.Label(box, "", 13, UiKit.Gold, TextAnchor.MiddleLeft);
            _chatTarget.rectTransform.Anchor(new Vector2(0, 0), new Vector2(0, 0), new Vector2(6, 4), new Vector2(110, 32));
            _chatInput = UiKit.Input(box, Application.isMobilePlatform ? "Tap to chat..." : "Press Enter to chat...", Send, 15);
            _chatInput.GetComponent<RectTransform>().Anchor(new Vector2(0, 0), new Vector2(1, 0), new Vector2(112, 4), new Vector2(-72, 32));
            _chatInput.shouldHideMobileInput = false;
            var send = UiKit.Button(box, "Send", () => Send(_chatInput.text), UiKit.PlayCol, 14);
            send.GetComponent<RectTransform>().Anchor(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-68, 4), new Vector2(-4, 32));
            BuildTypingBar();
            _sim.Chat.OnMessage += OnChatMessage;
            if (ChatVoice.I != null) ChatVoice.I.Released += OnVoiceReleased;
            foreach (var m in _sim.State.Chat.Skip(Math.Max(0, _sim.State.Chat.Count - 60)).Where(ForMe)) _chatLog.Add((m, false));
            RebuildChat();
        }

        /// <summary>Whether a message reaches you: PMs to you, your world's chat, your clan (any world) and your party.</summary>
        bool ForMe(ChatMessage m)
        {
            bool mine = m.From == H.Id || m.To == H.Id;
            if (m.Channel == ChatChannel.Private) return mine;                  // other people's PMs are private
            if (m.Channel == ChatChannel.Clan) return mine || (H.ClanId > 0 && m.Clan == H.ClanId);
            if (m.Channel == ChatChannel.Party) return mine || (H.PartyId > 0 && m.Party == H.PartyId);
            if (m.World != 0 && m.World != H.World && m.Channel != ChatChannel.Global && !mine) return false;
            if (m.Channel == ChatChannel.Local && m.Location != H.Location && !mine) return false;
            return true;
        }

        void OnVoiceReleased(ChatMessage m) => _chatDirty = true;

        void OnChatMessage(ChatMessage m)
        {
            if (!ForMe(m)) return;
            ChatVoice.Hold(m, _sim, H);   // optional on-device rewording: the line shows when it's ready (or after a few seconds)
            _chatLog.Add((m, false));
            if (m.Channel == ChatChannel.Private && m.To == H.Id) Sfx.Play("pm");
            if (_chatLog.Count > 300) _chatLog.RemoveRange(0, 60);
            _chatDirty = true;
            NoteHiddenChat();
        }

        /// <summary>A line of game feedback (only you see it).</summary>
        public void Game(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _chatLog.Add((new ChatMessage { Channel = ChatChannel.System, Text = text, From = -2, Tick = _sim.Tick }, true));
            _chatDirty = true;
        }

        void LateUpdate()
        {
            if (_chatDirty) { _chatDirty = false; RebuildChat(keepScroll: true); }
            foreach (var kv in _tabButtons) kv.Value.GetComponent<Image>().color = kv.Key == _chatTab ? UiKit.PlayCol : UiKit.ButtonCol;
            _chatTarget.text = _pmTarget >= 0 && _sim.ById.TryGetValue(_pmTarget, out var t) ? $"To {t.Name}:" : _chatTab == "All" || _chatTab == "Private" || _chatTab == "System" ? "World:" : _chatTab + ":";
        }

        bool Visible(ChatMessage m, bool game)
        {
            if (!game && ChatVoice.Holding(m)) return false;
            switch (_chatTab)
            {
                case "All": return true;
                case "System": return m.Channel == ChatChannel.System || game;
                case "World": return m.Channel == ChatChannel.World || m.Channel == ChatChannel.Global;
                case "Local": return m.Channel == ChatChannel.Local;
                case "Trade": return m.Channel == ChatChannel.Trade;
                case "Help": return m.Channel == ChatChannel.Help;
                case "Private": return m.Channel == ChatChannel.Private;
                case "Clan": return m.Channel == ChatChannel.Clan;
                case "Party": return m.Channel == ChatChannel.Party;
            }
            return true;
        }

        static string ChannelColor(ChatChannel c)
        {
            switch (c)
            {
                case ChatChannel.Trade: return "#e8b060";
                case ChatChannel.Help: return "#80e0a0";
                case ChatChannel.Local: return "#ffff80";
                case ChatChannel.Private: return "#ff9aff";
                case ChatChannel.System: return "#ffb050";
                case ChatChannel.Clan: return "#70c0ff";
                case ChatChannel.Party: return "#60e0c0";
                default: return "#ffffff";
            }
        }

        void RebuildChat(bool keepScroll = false)
        {
            bool reading = keepScroll && _chatScroll.verticalNormalizedPosition > 0.02f && _chatContent.rect.height > _chatScroll.viewport.rect.height;
            var previousOffset = _chatContent.anchoredPosition;
            foreach (Transform child in _chatContent) child.gameObject.SetActive(false);
            UiKit.Clear(_chatContent);
            var lines = _chatLog.Where(x => Visible(x.msg, x.game)).Skip(Math.Max(0, _chatLog.Count(x => Visible(x.msg, x.game)) - 45)).ToList();
            foreach (var (m, game) in lines)
            {
                var row = UiKit.Row(_chatContent, 20, 2);
                var rowSize = row.GetComponent<LayoutElement>();
                rowSize.preferredHeight = -1; rowSize.minHeight = 22;
                row.childForceExpandWidth = false;
                if (game)
                {
                    var t = UiKit.Label(row.transform, m.Text, 14, new Color(0.85f, 0.82f, 0.75f));
                    t.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    continue;
                }
                string tag = m.Channel == ChatChannel.World ? "" : $"<color={ChannelColor(m.Channel)}>[{m.Channel}]</color> ";
                if (m.From < 0)
                {
                    string source = m.FromName == "Field guide" ? "Field guide · " : "";
                    var t = UiKit.Label(row.transform, $"{tag}<color=#ffb050>{source}{Escape(ChatVoice.TextOf(m))}</color>", 14);
                    t.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    AddChatMapButton(row.transform, m);
                    continue;
                }
                string prefix = m.Channel == ChatChannel.Private ? (m.From == H.Id ? $"To {(_sim.ById.TryGetValue(m.To, out var to) ? to.Name : "?")}" : $"From {m.FromName}") : m.FromName;
                var nameBtn = UiKit.Label(row.transform, $"{tag}<color=#8fd0ff>{prefix}</color>:", 14);
                nameBtn.raycastTarget = true;
                nameBtn.horizontalOverflow = HorizontalWrapMode.Overflow;
                nameBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = Mathf.Min(200, nameBtn.preferredWidth + 3);
                int fromId = m.From;
                var h = nameBtn.gameObject.AddComponent<UiHover>();
                h.OnLeft = () => { if (fromId != H.Id) StartPrivate(fromId); };
                h.OnRight = () => NameMenu(fromId);
                var txt = UiKit.Label(row.transform, $"<color={ChannelColor(m.Channel)}>{Escape(ChatVoice.TextOf(m))}</color>", 14);
                var messageSize = txt.gameObject.AddComponent<LayoutElement>();
                messageSize.flexibleWidth = 1; messageSize.preferredWidth = 0;
                AddChatMapButton(row.transform, m);
                if (m.OfferId > 0 && m.From != H.Id)
                {
                    var offer = _sim.State.Offers.FirstOrDefault(o => o.Id == m.OfferId);
                    if (offer != null && !offer.Resolved)
                    {
                        int oid = offer.Id;
                        string lbl = offer.Accepted ? (_sim.Chat.CanCompleteOffer(offer) ? "Trade now" : "Meeting...") : "Accept";
                        var b = UiKit.Button(row.transform, lbl, () => OfferClick(oid), UiKit.PlayCol, 12);
                        b.GetComponentInChildren<Text>().rectTransform.Fill(0);
                        b.Size(20, 90);
                    }
                }
            }
            Canvas.ForceUpdateCanvases();
            if (reading) _chatContent.anchoredPosition = previousOffset;
            else _chatScroll.verticalNormalizedPosition = 0;
        }

        void AddChatMapButton(Transform row, ChatMessage m)
        {
            if (string.IsNullOrEmpty(m.MapLocation) || !Db.Locations.ContainsKey(m.MapLocation)) return;
            UiKit.Button(row, "Show on map", () => OpenMap(m.MapLocation), UiKit.PlayCol, 13).Size(32, 94);
        }

        static string Escape(string s) => s.Replace("<", "‹").Replace(">", "›");

        void OfferClick(int id)
        {
            var o = _sim.State.Offers.FirstOrDefault(x => x.Id == id);
            if (o == null) return;
            if (!o.Accepted)
            {
                if (_sim.Chat.AcceptOffer(id, out var msg)) Game($"You agreed to meet {_sim.ById[o.From].Name} at {_sim.Db.LocName(o.MeetLocation)} to trade."); else Game(msg);
            }
            else if (_sim.Chat.CompleteOffer(id, out var m2)) { Game($"Trade complete: {o.Qty}x {_sim.Db.ItemName(o.Item)} for {o.Price:N0} coins."); Sfx.Play("coins"); }
            else Game(m2);
            _chatDirty = true;
        }

        void NameMenu(int id)
        {
            if (!_sim.ById.TryGetValue(id, out var a) || a.IsHuman) return;
            var opts = new List<(string, Action)>
            {
                ($"Message {a.Name}", () => StartPrivate(id)),
                ($"Inspect {a.Name}", () => OpenInspect(id)),
                ($"Add friend {a.Name}", () => { _sim.Social.AddFriend(H, a); Game($"{a.Name} added to your friends list."); }),
            };
            if (a.Online) opts.AddRange(GroupOptions(a, a.Name).Where(o => !o.label.Contains("Attack")));
            opts.Add(("Cancel", () => { }));
            ShowContextMenu(UnityEngine.InputSystem.Pointer.current.position.ReadValue(), a.Name, opts);
        }

        public void StartPrivate(int id)
        {
            _pmTarget = id; _chatTab = "Private"; RebuildChat();
            ShowHudPart("chat");
            _chatInput.Select(); _chatInput.ActivateInputField();
        }

        // While typing on a phone the keyboard covers the chat box, so mirror the message at the top of the screen with its own Send button.
        void BuildTypingBar()
        {
            _typingBar = UiKit.Panel(_canvas, "typing", new Color(0.06f, 0.05f, 0.04f, 0.96f)).rectTransform;
            _typingBar.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(980, 64));
            _typingText = UiKit.Label(_typingBar, "", 20, UiKit.TextCol, TextAnchor.MiddleLeft);
            _typingText.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(14, 4), new Vector2(-132, -4));
            _typingText.horizontalOverflow = HorizontalWrapMode.Wrap;
            // send on touch-down: tapping anywhere closes the phone keyboard, which hides this bar before a normal click completes
            var b = UiKit.Button(_typingBar, "Send", null, UiKit.PlayCol, 18);
            b.gameObject.AddComponent<PressAction>().OnPress = () => { Sfx.Play("click"); Send(_chatInput.text); };
            b.GetComponent<RectTransform>().Anchor(new Vector2(1, 0), new Vector2(1, 1), new Vector2(-122, 8), new Vector2(-8, -8));
            _typingBar.gameObject.SetActive(false);
        }

        string ChatDestination()
        {
            if (_pmTarget >= 0) return _sim.ById.TryGetValue(_pmTarget, out var t) ? "To " + t.Name : "Private";
            return _chatTab == "Local" || _chatTab == "Trade" || _chatTab == "Help" || _chatTab == "Clan" || _chatTab == "Party" ? _chatTab : "World";
        }

        void UpdateTypingBar()
        {
            if (_typingBar == null) return;
            bool show = _chatInput.isFocused && (Application.isMobilePlatform || TouchScreenKeyboard.visible);
            if (_typingBar.gameObject.activeSelf != show) _typingBar.gameObject.SetActive(show);
            if (!show) return;
            string caret = (Time.unscaledTime % 1f) < 0.5f ? "|" : " ";
            _typingText.text = $"<color=#{UiKit.Hex(UiKit.Gold)}>{ChatDestination()}:</color>  {Escape(_chatInput.text ?? "")}{caret}";
        }

        /// <summary>
        /// Send a line. With smarter chat on, a line the game's keyword reading doesn't understand is read by the chat model
        /// first, so "could you whip up something tasty" gets the same answer as "can you cook me some food". Your line shows
        /// straight away; the answer comes once it's read.
        /// </summary>
        void SayToThem(ChatChannel ch, string text, int to)
        {
            var sim = _sim;
            if (!RealmBound.Game.App.ChatVoice.CanRead || !sim.Player.NeedsReading(ch, text, to)) { sim.Player.Say(ch, text, to); return; }
            if (!sim.Player.Post(ch, text, to)) return;
            RealmBound.Game.App.ChatVoice.I.Read(text, meant => { if (_sim == sim) sim.Player.SayMeant(ch, text, to, meant); });
        }

        void Send(string text)
        {
            text = text?.Trim();
            _chatInput.text = "";
            if (string.IsNullOrEmpty(text)) { UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null); return; }
            // "@Name message" sends a private message
            if (text.StartsWith("@"))
            {
                int sp = text.IndexOf(' ');
                var who = _sim.Find(sp > 0 ? text.Substring(1, sp - 1) : text.Substring(1));
                if (who == null) { Game("Nobody by that name."); return; }
                _pmTarget = who.Id; text = sp > 0 ? text.Substring(sp + 1) : "";
                if (text.Length == 0) return;
            }
            if (_pmTarget >= 0) SayToThem(ChatChannel.Private, text, _pmTarget);
            else
            {
                var ch = _chatTab == "Local" ? ChatChannel.Local : _chatTab == "Trade" ? ChatChannel.Trade : _chatTab == "Help" ? ChatChannel.Help
                       : _chatTab == "Clan" ? ChatChannel.Clan : _chatTab == "Party" ? ChatChannel.Party : ChatChannel.World;
                if (ch == ChatChannel.Clan && H.ClanId == 0) { Game("You aren't in a clan. Join one from the Group tab."); return; }
                if (ch == ChatChannel.Party && H.PartyId == 0) { Game("You aren't in a party."); return; }
                SayToThem(ch, text, -1);
            }
            if (Application.isMobilePlatform) { _chatInput.DeactivateInputField(); UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null); }
            else _chatInput.ActivateInputField();   // keep typing on a PC
        }
    }
}
