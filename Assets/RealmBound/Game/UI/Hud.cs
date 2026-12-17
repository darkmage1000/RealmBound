using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Diagnostics;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.App;
using RealmBound.Game.Audio;
using RealmBound.Game.Player;
using RealmBound.Game.Render;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>The in-game interface. Built in code; refreshed from simulation state.</summary>
    public partial class Hud : MonoBehaviour
    {
        Simulation _sim; Transform _canvas; PlayerController _player;
        Adventurer H => _sim.Human;
        ContentDb Db => _sim.Db;

        Text _status, _hover, _clock, _worldInfo, _actionLine; Image _hpFill; Text _hpText; GameObject _actionPanel;
        Button _leaveBtn;   // "Leave dungeon" / "Dock" while delving or sailing
        RectTransform _side, _sideBody; string _tab = "inventory";
        RectTransform _ctx;
        Text _banner; float _bannerUntil;
        RectTransform _xpDrops;
        RawImage _minimap; Camera _miniCam; RenderTexture _miniRt;
        public Action OnLogout;
        public Func<string> PerfInfo;
        float _nextRefresh;
        readonly Dictionary<string, long> _xpSeen = new Dictionary<string, long>();

        public void Init(Simulation sim, Transform canvas, PlayerController player)
        {
            _sim = sim; _canvas = canvas; _player = player;
            foreach (var sk in Db.SkillList) _xpSeen[sk.Id] = H.Skills.GetXp(sk.Id);
            BuildStatus();
            BuildMinimap();
            BuildEventStrip();
            BuildSide();
            BuildChat();
            BuildMobileControls();
            BuildHudToggles();
            BuildGhost();
            _banner = UiKit.Label(_canvas, "", 40, UiKit.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _banner.rectTransform.Place(new Vector2(0.5f, 0.78f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200, 80));
            _xpDrops = UiKit.Rect("xpdrops", _canvas).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-300, -40), new Vector2(160, 300));
            _sim.OnEvent += OnSimEvent;
            Game($"Welcome to RealmBound. {_sim.OnlineCount(H.World)} adventurers are online in World {H.World}.");
        }

        void OnDestroy()
        {
            if (_sim != null) { _sim.OnEvent -= OnSimEvent; _sim.Chat.OnMessage -= OnChatMessage; }
            if (ChatVoice.I != null) ChatVoice.I.Released -= OnVoiceReleased;
            if (_miniRt != null) _miniRt.Release();
        }

        void OnSimEvent(SimEvent e)
        {
            GroupEvent(e);
            if (e.Actor != H.Id) return;
            switch (e.Type)
            {
                case SimEventType.LevelUp:
                    Banner($"Congratulations! {Db.Skills[e.Skill].Name} level {e.Level}", UiKit.Gold);
                    Game($"<color=#ffd060>You've just advanced a {Db.Skills[e.Skill].Name} level! You are now level {e.Level}.</color>");
                    Sfx.Play("levelup");
                    break;
                case SimEventType.QuestCompleted:
                    Banner($"{(Db.Quests[e.Quest].Repeatable ? "Contract" : "Quest")} complete: {Db.Quests[e.Quest].Name}", UiKit.Green);
                    Sfx.Play("quest");
                    break;
                case SimEventType.RareDrop:
                    Banner($"Rare drop: {Db.ItemName(e.Item)}!", new Color(1f, 0.5f, 0.9f));
                    break;
            }
        }

        // ===================== status / top-left =====================
        void BuildStatus()
        {
            var p = UiKit.Panel(_canvas, "status").rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -10), new Vector2(380, 118));
            _statusGo = p.gameObject;
            _status = UiKit.Label(p, "", 18, UiKit.Gold, TextAnchor.UpperLeft, FontStyle.Bold); _status.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(10, -32), new Vector2(-10, -6));
            var bar = UiKit.Bar(p, new Color(0.75f, 0.15f, 0.15f), out _hpFill); bar.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(10, -56), new Vector2(-10, -36));
            _hpText = UiKit.Label(bar.transform, "", 14, Color.white, TextAnchor.MiddleCenter); _hpText.rectTransform.Fill();
            _worldInfo = UiKit.Label(p, "", 14, UiKit.Dim, TextAnchor.UpperLeft); _worldInfo.rectTransform.Anchor(new Vector2(0, 0), new Vector2(1, 0), new Vector2(10, 30), new Vector2(-10, 58));
            _clock = UiKit.Label(p, "", 14, UiKit.Dim, TextAnchor.UpperLeft); _clock.rectTransform.Anchor(new Vector2(0, 0), new Vector2(1, 0), new Vector2(10, 6), new Vector2(-10, 30));
            _leaveBtn = UiKit.Button(_canvas, "Leave", () =>
            {
                if (H.Voyage != null) _sim.Player.Dock(); else if (H.Delve != null) _sim.Player.LeaveDelve(); else _sim.Player.LeaveClash();
                Game(_sim.Player.Message);
            }, new Color(0.18f, 0.3f, 0.42f), 18);
            _leaveBtn.GetComponent<RectTransform>().Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -52), new Vector2(200, 44));
            _leaveBtn.gameObject.SetActive(false);
            // what you're doing on a voyage or in a dungeon, under the Dock/Leave button (the status panel has no room for it)
            var ap = UiKit.Panel(_canvas, "action line", new Color(0.08f, 0.07f, 0.06f, 0.78f), false);
            ap.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -102), new Vector2(660, 46));
            ap.raycastTarget = false;
            _actionPanel = ap.gameObject;
            _actionLine = UiKit.Label(ap.transform, "", 15, Color.white, TextAnchor.MiddleCenter); _actionLine.rectTransform.Fill(6);
            _actionLine.raycastTarget = false;
            _actionPanel.SetActive(false);
            _hover = UiKit.Label(_canvas, "", 18, Color.white, TextAnchor.UpperLeft, FontStyle.Bold);
            _hover.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(400, -12), new Vector2(700, 30));
        }

        // ===================== minimap =====================
        void BuildMinimap()
        {
            var frame = UiKit.Panel(_canvas, "minimap", UiKit.Bg).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -10), new Vector2(250, 250));
            frame.GetComponent<Image>().sprite = UiKit.Circle; frame.GetComponent<Image>().type = Image.Type.Simple;
            var mask = UiKit.Rect("mask", frame).Fill(8);
            var mi = mask.gameObject.AddComponent<Image>(); mi.sprite = UiKit.Circle;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            _minimap = UiKit.Rect("map", mask).Fill().gameObject.AddComponent<RawImage>();
            _miniRt = new RenderTexture(Application.isMobilePlatform ? 192 : 320, Application.isMobilePlatform ? 192 : 320, 16);
            var camGo = new GameObject("MinimapCamera");
            _miniCam = camGo.AddComponent<Camera>();
            _miniCam.orthographic = true; _miniCam.orthographicSize = Mathf.Clamp(PlayerPrefs.GetFloat(MiniZoomKey, 38f), MiniMin, MiniMax); _miniCam.targetTexture = _miniRt; _miniCam.clearFlags = CameraClearFlags.SolidColor;
            _miniCam.backgroundColor = MeshKit.Hex("#2a4a6a"); _miniCam.farClipPlane = 200; _miniCam.depth = -10;
            _minimap.texture = _miniRt;
            var hover = _minimap.gameObject.AddComponent<UiHover>();
            hover.Tip = () => "Tap to open the map";
            hover.OnLeft = () => OpenMap();
            BuildMinimapIcons(mask);
            _miniMarkLayer = UiKit.Rect("marks", mask).Fill();
            var dot = UiKit.Panel(mask, "you", Color.white, false); dot.sprite = UiKit.Circle; dot.raycastTarget = false; dot.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 10));
            _miniGo = frame.gameObject;
            // zoom: the mouse wheel over the minimap, or the - and + in its lower corners
            mask.gameObject.AddComponent<ScrollAction>().Scrolled = d => MiniZoom(d > 0 ? 1 / 1.25f : 1.25f);
            var zOut = UiKit.Button(frame, "−", () => MiniZoom(1.3f), null, 22);
            zOut.GetComponent<RectTransform>().Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(36, 36));
            var zIn = UiKit.Button(frame, "+", () => MiniZoom(1 / 1.3f), null, 22);
            zIn.GetComponent<RectTransform>().Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(36, 36));
            var row = UiKit.Rect("mapbtns", _canvas).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -266), new Vector2(250, 34));
            var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 4; hl.childForceExpandWidth = true; hl.childControlWidth = true; hl.childControlHeight = true;
            UiKit.Button(row, "Inspector", () => OpenInspector(), null, 14);
            UiKit.Button(row, "Population", () => OpenDashboard(), null, 14);
            UiKit.Button(row, "Events", () => OpenEvents(), null, 14);
            _miniBtnsGo = row.gameObject;
        }

        /// <summary>Things to dot on the minimap this frame (a sailing course's buoys and rocks); whoever owns them refills it.</summary>
        public readonly List<(Vector3 pos, Color col, float size)> MiniMarks = new List<(Vector3, Color, float)>();
        readonly List<Image> _miniMarkDots = new List<Image>();
        readonly List<(Vector3, Color, float)> _miniAll = new List<(Vector3, Color, float)>();
        Characters.PopulationPresenter _pres;
        public static readonly Color PartyGreen = new Color(0.35f, 1f, 0.45f);
        RectTransform _miniMarkLayer;

        void UpdateMinimapMarks()
        {
            if (!_miniCam || _miniMarkLayer == null) return;
            var r = _minimap.rectTransform.rect;
            float half = r.width * 0.5f, span = _miniCam.orthographicSize * 2;
            var c = _miniCam.transform.position;
            Vector3 right = _miniCam.transform.right, up = _miniCam.transform.up;
            // party members in your world: green, and pinned to the rim when they're off the minimap so you can find them
            var marks = _miniAll; marks.Clear(); marks.AddRange(MiniMarks);
            GraveMark(marks);
            var party = _sim.Groups.PartyOf(H);
            if (party != null)
            {
                if (_pres == null) _pres = FindFirstObjectByType<Characters.PopulationPresenter>();
                if (_pres != null)
                    foreach (var m in _sim.Groups.Members(party))
                        if (m != H && m.Online && m.World == H.World && m.Delve == null) marks.Add((_pres.EstimatePos(m), PartyGreen, 11f));
            }
            while (_miniMarkDots.Count < marks.Count)
            {
                var dot = UiKit.Panel(_miniMarkLayer, "mark", Color.white, false);
                dot.sprite = UiKit.Circle; dot.raycastTarget = false;
                dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                _miniMarkDots.Add(dot);
            }
            for (int i = 0; i < _miniMarkDots.Count; i++)
            {
                var dot = _miniMarkDots[i];
                bool show = i < marks.Count;
                if (show)
                {
                    var (pos, col, size) = marks[i];
                    var d = new Vector3(pos.x - c.x, 0, pos.z - c.z);
                    var local = new Vector2(Vector3.Dot(d, right), Vector3.Dot(d, up)) / span * r.width;
                    show = local.magnitude < half - 6;
                    if (!show && size >= 11f) { local = local.normalized * (half - 9); show = true; }   // the one that matters most (the next buoy) waits at the rim, pointing the way
                    if (show) { dot.rectTransform.anchoredPosition = local; dot.rectTransform.sizeDelta = new Vector2(size, size); dot.color = col; }
                }
                if (dot.gameObject.activeSelf != show) dot.gameObject.SetActive(show);
            }
        }

        const string MiniZoomKey = "minimap_zoom";
        const float MiniMin = 16f, MiniMax = 95f;

        /// <summary>Show more (factor above 1) or less of the land around you on the minimap; remembered between sessions.</summary>
        void MiniZoom(float factor)
        {
            if (!_miniCam) return;
            _miniCam.orthographicSize = Mathf.Clamp(_miniCam.orthographicSize * factor, MiniMin, MiniMax);
            PlayerPrefs.SetFloat(MiniZoomKey, _miniCam.orthographicSize);
        }

        // location icons on the minimap: hover for what is there; a tap, like anywhere on the minimap, opens the map
        readonly List<(LocationDef loc, RectTransform icon)> _miniIcons = new List<(LocationDef, RectTransform)>();
        readonly List<Vector2> _miniPlaced = new List<Vector2>();

        void BuildMinimapIcons(RectTransform mask)
        {
            _miniIcons.Clear();
            var layer = UiKit.Rect("icons", mask).Fill();
            foreach (var l in Db.LocationList)
            {
                var loc = l;
                var img = UiKit.Panel(layer, l.Id, Color.white, false);
                MapIcons.SetLocationIcon(img, Db, l, MapIcons.KindFor(Db, l));
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                img.rectTransform.sizeDelta = new Vector2(24, 24);
                var hv = img.gameObject.AddComponent<UiHover>();
                hv.Tip = () => MapIcons.Describe(Db, loc, H, H.KnownLocations.Contains(loc.Id));
                hv.OnLeft = () => OpenMap();
                img.gameObject.SetActive(false);
                _miniIcons.Add((l, img.rectTransform));
            }
            // most important first, so where two would overlap the town or bank is the one you see
            int Pri(LocationDef l) { var k = MapIcons.KindFor(Db, l); return l.City ? 6 : l.Town == l.Id || l.Kind == LocationKind.Town ? 5 : k == "bank" || k == "exchange" ? 4 : k == "dungeon" ? 3 : MapIcons.IsShop(k) ? 2 : 1; }
            _miniIcons.Sort((a, b) => Pri(b.loc).CompareTo(Pri(a.loc)));
            for (int i = 0; i < _miniIcons.Count; i++) _miniIcons[i].icon.SetSiblingIndex(_miniIcons.Count - 1 - i);   // and it's drawn on top
        }

        void UpdateMinimapIcons()
        {
            if (_miniIcons.Count == 0 || !_miniCam) return;
            var r = _minimap.rectTransform.rect;
            float half = r.width * 0.5f, span = _miniCam.orthographicSize * 2;
            var c = _miniCam.transform.position;
            Vector3 right = _miniCam.transform.right, up = _miniCam.transform.up;
            // icons shrink a little as you zoom out, and one that would sit on top of a more important one waits until you zoom in
            float size = Mathf.Clamp(24f * Mathf.Sqrt(38f / _miniCam.orthographicSize), 15f, 30f), gap = size * 0.8f;
            _miniPlaced.Clear();
            foreach (var (loc, icon) in _miniIcons)
            {
                var d = new Vector3(loc.X - c.x, 0, loc.Z - c.z);
                var local = new Vector2(Vector3.Dot(d, right), Vector3.Dot(d, up)) / span * r.width;
                bool show = local.magnitude < half - 12;
                if (show) foreach (var q in _miniPlaced) if ((q - local).sqrMagnitude < gap * gap) { show = false; break; }
                if (icon.gameObject.activeSelf != show) icon.gameObject.SetActive(show);
                if (show) { icon.anchoredPosition = local; icon.sizeDelta = new Vector2(size, size); _miniPlaced.Add(local); }
            }
        }

        // ===================== side panel tabs =====================
        void BuildSide()
        {
            _side = UiKit.Panel(_canvas, "side").rectTransform.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-10, 10), new Vector2(330, 470));
            // two rows of tabs: what you carry and fight with on top, everything else below
            _sideTabs.Clear();
            TabRow(new[] { ("inventory", "Pack"), ("equipment", "Gear"), ("combat", "Combat"), ("prayer", "Prayer"), ("spells", "Spells") }, -34, -4);
            TabRow(new[] { ("skills", "Skills"), ("quests", "Quests"), ("friends", "Friends"), ("group", "Group"), ("settings", "Settings") }, -66, -36);
            _combatShortcut = _sideTabs["combat"].GetComponentInChildren<Text>();
            _prayerShortcut = _sideTabs["prayer"].GetComponentInChildren<Text>();
            _sideBody = UiKit.Rect("body", _side).Anchor(Vector2.zero, Vector2.one, new Vector2(8, 8), new Vector2(-8, -72));
            RefreshSide(true);
        }

        readonly Dictionary<string, Button> _sideTabs = new Dictionary<string, Button>();

        void TabRow((string id, string label)[] row, float bottom, float top)
        {
            var tabs = UiKit.Rect("tabs", _side).Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(4, bottom), new Vector2(-4, top));
            var hl = tabs.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 2; hl.childControlWidth = true; hl.childForceExpandWidth = true; hl.childControlHeight = true;
            foreach (var (id, label) in row)
            {
                string tab = id;
                var b = UiKit.Button(tabs, label, () =>
                {
                    CloseContextMenu();
                    _tab = tab; RefreshSide(true);
                }, tab == "spells" ? new Color(0.2f, 0.17f, 0.3f) : (Color?)null, 13);
                var bt = b.GetComponentInChildren<Text>(); bt.rectTransform.Fill(0); bt.horizontalOverflow = HorizontalWrapMode.Overflow;
                _sideTabs[tab] = b;
            }
        }

        /// <summary>The open tab's button is lit, so you can see where you are.</summary>
        void HighlightTabs()
        {
            foreach (var pair in _sideTabs)
            {
                var col = pair.Key == "spells" ? new Color(0.2f, 0.17f, 0.3f) : UiKit.ButtonCol;
                pair.Value.image.color = pair.Key == _tab ? UiKit.PlayCol : col;
            }
        }

        readonly List<(Image icon, Text qty, Image bg)> _slots = new List<(Image, Text, Image)>();
        string _builtTab;

        void RefreshSide(bool rebuild)
        {
            UpdateCombatShortcut();
            UpdatePrayerShortcut();
            if (rebuild || _builtTab != _tab) { UiKit.Clear(_sideBody); _slots.Clear(); _builtTab = _tab; HighlightTabs(); }
            switch (_tab)
            {
                case "inventory": InventoryTab(); break;
                case "equipment": EquipmentTab(rebuild); break;
                case "combat": if (rebuild) BuildCombatTab(); RefreshCombatTab(); break;
                case "prayer": if (rebuild) BuildPrayerTab(); RefreshPrayerTab(); break;
                case "spells": if (rebuild || _sideBody.childCount == 0 || (Time.frameCount % 90 == 0 && H.Action.Kind == ActionKind.Cast)) { UiKit.Clear(_sideBody); SpellsTab(); } break;
                case "skills": if (rebuild || _sideBody.childCount == 0) SkillsTab(); else UpdateSkills(); break;
                case "quests": if (rebuild || _sideBody.childCount == 0) QuestsTab(); break;
                case "friends": if (rebuild || _sideBody.childCount == 0 || (Time.frameCount % 120 == 0 && !(_friendInput != null && _friendInput.isFocused))) { UiKit.Clear(_sideBody); FriendsTab(); } break;
                case "group": if (rebuild || _sideBody.childCount == 0 || (Time.frameCount % 120 == 0 && !GroupTabBusy)) { UiKit.Clear(_sideBody); GroupTab(); } break;
                case "settings": if (rebuild || _sideBody.childCount == 0) SettingsTab(); break;
            }
        }

        // ---- inventory ----
        void InventoryTab()
        {
            if (_slots.Count == 0)
            {
                var grid = UiKit.Rect("grid", _sideBody).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 22));
                var gl = grid.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(72, 52); gl.spacing = new Vector2(6, 4); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 4;
                var hint = UiKit.Label(_sideBody, Application.isMobilePlatform ? "Hold for options · Drops are permanent" : "Right-click for options · Drops are permanent", 13, UiKit.Dim, TextAnchor.MiddleCenter);
                hint.rectTransform.Anchor(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 22));
                for (int i = 0; i < Inventory.CarrySlots; i++)
                {
                    int idx = i;
                    var bg = UiKit.Panel(grid, "slot", SlotCol, false);
                    var icon = UiKit.Rect("icon", bg.transform).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46, 46)).gameObject.AddComponent<Image>();
                    icon.preserveAspect = true; icon.raycastTarget = false;
                    var qty = UiKit.Label(bg.transform, "", 13, new Color(1f, 1f, 0.4f), TextAnchor.UpperLeft); qty.rectTransform.Fill(3);
                    var h = bg.gameObject.AddComponent<UiHover>();
                    h.Tip = () => idx < H.Inv.Slots.Count ? ItemTip(H.Inv.Slots[idx].Id) : null;
                    h.OnLeft = () => InvClick(idx, false);
                    h.OnRight = () => InvClick(idx, true);
                    _slots.Add((icon, qty, bg));
                }
            }
            // stolen goods (until banked) sit on a red slot
            _stolenLeft.Clear();
            for (int i = 0; i < _slots.Count; i++)
            {
                var (icon, qty, bg) = _slots[i];
                bool stolen = false;
                if (i < H.Inv.Slots.Count)
                {
                    var s = H.Inv.Slots[i];
                    icon.sprite = Icons.For(Db.Item(s.Id)); icon.enabled = true;
                    qty.text = s.Qty > 1 || Db.Item(s.Id).Stackable ? UiKit.Coins(s.Qty) : "";
                    if (!_stolenLeft.TryGetValue(s.Id, out int left)) left = GameRules.StolenIn(H, s.Id);
                    stolen = left > 0;
                    _stolenLeft[s.Id] = left - s.Qty;
                }
                else { icon.enabled = false; qty.text = ""; }
                bg.color = stolen ? StolenSlot : SlotCol;
            }
        }

        readonly Dictionary<string, int> _stolenLeft = new Dictionary<string, int>();
        static readonly Color SlotCol = new Color(0.13f, 0.11f, 0.09f, 0.9f), StolenSlot = new Color(0.42f, 0.09f, 0.08f, 0.95f);

        string ItemTip(string id)
        {
            var d = Db.Item(id);
            if (d == null) return null;
            var s = $"<b>{d.Name}</b>\n<color=#{UiKit.Hex(UiKit.Dim)}>{d.Examine}</color>";
            if (Db.Rarity(id) is WheelSize rar) s += $"\n<color=#{UiKit.Hex(RarityColor(rar))}>{ContentDb.RarityName(rar)}</color> <color=#{UiKit.Hex(UiKit.Dim)}>({(rar == WheelSize.Tiny ? "very small" : rar.ToString().ToLower())} slot on the wheel)</color>";
            if (d.Heal > 0) s += $"\nHeals {d.Heal}";
            if (d.Slot != EquipSlot.None)
            {
                var b = new List<string>();
                if (d.AttackBonus != 0) b.Add($"Att +{d.AttackBonus}"); if (d.StrengthBonus != 0) b.Add($"Str +{d.StrengthBonus}");
                if (d.RangedBonus != 0) b.Add($"Rng +{d.RangedBonus}"); if (d.RangedStrength != 0) b.Add($"Rng str +{d.RangedStrength}");
                if (d.MagicBonus != 0) b.Add($"Mag +{d.MagicBonus}"); if (d.DefMelee != 0) b.Add($"Def +{d.DefMelee}");
                if (b.Count > 0) s += "\n" + string.Join("  ", b);
                if (d.AmmoRecoverPct > 0) s += $"\n<color=#90d890>Recovers {d.AmmoRecoverPct}% of fired arrows</color>";
                if (!string.IsNullOrEmpty(d.ProvidesRune)) s += $"\n<color=#90d890>Unlimited {Db.ItemName(d.ProvidesRune).ToLower()}s</color>";
                if (d.EquipReqs.Count > 0) s += "\nRequires " + string.Join(", ", d.EquipReqs.Select(r => $"{r.Level} {Db.Skills[r.Skill].Name}"));
            }
            if (d.Tradeable && id != "coins") s += $"\nTradehall ~{_sim.Exchange.Guide(id):N0} coins";
            int stolen = GameRules.StolenIn(H, id);
            if (stolen > 0) s += $"\n<color=#ff7a6a>Stolen: {stolen:N0}. Bank them to keep them; if you're caught at that stall or pocket again, they're taken back.</color>";
            return s;
        }

        void InvClick(int idx, bool right)
        {
            CloseContextMenu();
            if (idx >= H.Inv.Slots.Count) return;
            var s = H.Inv.Slots[idx]; var d = Db.Item(s.Id);
            if (!right && _bankOpen) { _sim.Player.Deposit(s.Id, d.Stackable ? s.Qty : 1); RefreshWindows(); return; }
            if (!right && _tradeOpen) { TradeFromPack(s.Id, d.Stackable ? s.Qty : 1); return; }
            if (!right && _shopOpen != null) { SellFromPack(s.Id, 1); return; }
            if (!right && _tradehall != null) { _tradehall.SellFromPack(s.Id); return; }
            var opts = new List<(string, Action)>();
            int count = H.Inv.Count(s.Id);
            if (_shopOpen != null && _sim.Shops.WillBuy(Db.Shops[_shopOpen], s.Id))
            {
                int price = _sim.Shops.BuyPrice(Db.Shops[_shopOpen], s.Id);
                if (price <= 0) opts.Add(("<color=#a0a0a0>Worth nothing to this shop (try the Tradehall)</color>", () => Game("The shopkeeper won't pay anything for that. Someone at the Tradehall might.")));
                else
                {
                    opts.Add(($"Sell 1 for {price:N0} {(price == 1 ? "coin" : "coins")}", () => SellFromPack(s.Id, 1)));
                    if (count > 1) opts.Add(($"Sell all ({count:N0})", () => SellFromPack(s.Id, count)));
                }
            }
            if (d.Heal > 0) opts.Add(($"Eat <color=#ff9040>{d.Name}</color>", () => { if (_sim.Player.Eat(s.Id)) Sfx.Play("eat"); Game(_sim.Player.Message); }));
            if (GameRules.IsPotion(d)) opts.Add(($"{(d.Category == "pouch" ? "Summon" : d.Category == "scroll" ? "Conjure" : d.Category == "spikes" ? "Fit" : "Drink")} <color=#ff9040>{d.Name}</color>", () => { if (_sim.Player.Drink(s.Id)) Sfx.Play("eat"); Game(_sim.Player.Message); }));
            if (d.Slot != EquipSlot.None) opts.Add(($"{(d.Slot == EquipSlot.Weapon ? "Wield" : "Wear")} <color=#ff9040>{d.Name}</color>", () => { if (!_sim.Player.Equip(s.Id)) Game(_sim.Player.Message); }));
            var uses = _sim.Player.RecipesAt(null, s.Id);
            if (uses.Count > 0) opts.Add(($"Use <color=#ff9040>{d.Name}</color>", () => OpenCraft(null, H.Location, s.Id)));
            if (_tradeOpen)
            {
                opts.Add(($"Offer 1 <color=#ff9040>{d.Name}</color>", () => TradeFromPack(s.Id, 1)));
                if (count > 1) opts.Add(($"Offer 10", () => TradeFromPack(s.Id, 10)));
                if (count > 1) opts.Add(($"Offer all ({count:N0})", () => TradeFromPack(s.Id, count)));
            }
            if (_bankOpen) opts.Add(($"Deposit-All <color=#ff9040>{d.Name}</color>", () => { _sim.Player.Deposit(s.Id, H.Inv.Count(s.Id)); RefreshWindows(); }));
            if (!right && opts.Count > 0) { opts[0].Item2(); return; }
            opts.Add(($"Examine <color=#ff9040>{d.Name}</color>", () => Game(d.Examine.Length > 0 ? d.Examine : $"It's a {d.Name.ToLower()}.")));
            opts.Add(("Drop 1", () => DropFromPack(s.Id, 1)));
            if (count > 1) opts.Add(($"Drop all ({count:N0})", () => DropFromPack(s.Id, count)));
            opts.Add(("Cancel", () => { }));
            ShowContextMenu(RectTransformUtility.WorldToScreenPoint(null, _slots[idx].bg.rectTransform.position), d.Name, opts);
        }

        void SellFromPack(string item, int qty)
        {
            if (_shopOpen == null) return;
            if (_sim.Player.Sell(_shopOpen, item, qty) > 0) Sfx.Play("coins");
            Game(_sim.Player.Message);
            RefreshSide(false);
            RefreshWindows();
        }

        void DropFromPack(string item, int qty)
        {
            _sim.Player.Drop(item, qty);
            Game(_sim.Player.Message);
            RefreshSide(false);
        }

        // ---- equipment ----
        static readonly EquipSlot[] SlotOrder = { EquipSlot.Head, EquipSlot.Cape, EquipSlot.Neck, EquipSlot.Ammo, EquipSlot.Weapon, EquipSlot.Body, EquipSlot.Shield, EquipSlot.Legs, EquipSlot.Hands, EquipSlot.Feet };
        Text _bonusText;
        CombatStyle GearStyle() { GameRules.CombatReady(Db, H, out var st, out _, out _); return st == CombatStyle.None ? CombatStyle.Melee : st; }
        readonly List<Text> _gearMarks = new List<Text>();
        readonly Dictionary<EquipSlot, (string item, bool inPack)> _gearUpgrades = new Dictionary<EquipSlot, (string, bool)>();
        int _gearCheckedFrame = -999;

        void EquipmentTab(bool rebuild)
        {
            if (_slots.Count == 0)
            {
                _gearMarks.Clear();
                var grid = UiKit.Rect("grid", _sideBody).Anchor(Vector2.up, Vector2.one, new Vector2(0, -216), Vector2.zero);
                var gl = grid.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(100, 50); gl.spacing = new Vector2(6, 5); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 3;
                foreach (var slot in SlotOrder)
                {
                    var sl = slot;
                    var bg = UiKit.Panel(grid, slot.ToString(), new Color(0.13f, 0.11f, 0.09f, 0.9f), false);
                    var icon = UiKit.Rect("icon", bg.transform).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 6), new Vector2(36, 36)).gameObject.AddComponent<Image>(); icon.preserveAspect = true; icon.raycastTarget = false;
                    var lab = UiKit.Label(bg.transform, slot.ToString(), 11, UiKit.Dim, TextAnchor.LowerCenter); lab.rectTransform.Fill(1);
                    lab.horizontalOverflow = HorizontalWrapMode.Wrap; lab.verticalOverflow = VerticalWrapMode.Overflow; lab.raycastTarget = false;
                    // ▲: something better for this slot is in your pack or bank
                    var mark = UiKit.Label(bg.transform, "", 15, new Color(0.45f, 1f, 0.45f), TextAnchor.UpperRight, FontStyle.Bold); mark.rectTransform.Fill(2); mark.raycastTarget = false;
                    _gearMarks.Add(mark);
                    var h = bg.gameObject.AddComponent<UiHover>();
                    // an empty slot says what this character could wear there and where it comes from
                    h.Tip = () =>
                    {
                        string tip = H.Gear.Get(sl) != null ? ItemTip(H.Gear.Get(sl)) : $"<b>{sl}</b> (empty)\n{GearSlots.Suggest(Db, H, sl, GearStyle())}";
                        if (_gearUpgrades.TryGetValue(sl, out var up)) tip += $"\n<color=#90ff90>Better: {Db.ItemName(up.item)} in your {(up.inPack ? "pack" : "bank")}</color>";
                        return tip;
                    };
                    h.OnLeft = () =>
                    {
                        if (H.Gear.Get(sl) != null) { if (!_sim.Player.Unequip(sl)) Game(_sim.Player.Message); }
                        else Game($"{sl} slot: {GearSlots.Suggest(Db, H, sl, GearStyle())}");
                    };
                    _slots.Add((icon, lab, bg));
                }
                _bonusText = UiKit.Label(_sideBody, "", 15, UiKit.TextCol, TextAnchor.UpperLeft);
                _bonusText.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(4, 0), new Vector2(-4, -222));
                _bonusText.verticalOverflow = VerticalWrapMode.Truncate;
                _gearCheckedFrame = -999;
            }
            var style = GearStyle();
            if (rebuild || Time.frameCount - _gearCheckedFrame > 30) { FindGearUpgrades(style); _gearCheckedFrame = Time.frameCount; }
            for (int i = 0; i < SlotOrder.Length; i++)
            {
                var sl = SlotOrder[i];
                var id = H.Gear.Get(sl);
                _slots[i].icon.enabled = id != null;
                if (id != null) _slots[i].icon.sprite = Icons.For(Db.Item(id));
                // the item's name under it (ammo with its count); an empty slot just says which slot it is
                _slots[i].qty.text = id == null ? sl.ToString() : sl == EquipSlot.Ammo ? $"{ShortName(Db.ItemName(id))} ×{UiKit.Coins(H.Gear.AmmoQty)}" : ShortName(Db.ItemName(id));
                _slots[i].qty.color = id == null ? UiKit.Dim : UiKit.TextCol;
                _gearMarks[i].text = _gearUpgrades.ContainsKey(sl) ? "▲" : "";
            }
            _bonusText.text = GearSummary(style);
        }

        static string ShortName(string n) => n.Length <= 16 ? n : n.Substring(0, 15) + "…";

        /// <summary>For each slot, the best piece in your pack or bank you can wear that beats what's on (for the style you fight with).</summary>
        void FindGearUpgrades(CombatStyle style)
        {
            _gearUpgrades.Clear();
            void Look(Inventory inv, bool pack)
            {
                foreach (var s in inv.Slots)
                {
                    var d = Db.Item(s.Id);
                    if (d == null || d.Slot == EquipSlot.None || d.Slot == EquipSlot.Ammo || d.Category == "cosmetic" || !GameRules.CanEquip(Db, H, d)) continue;
                    var worn = H.Gear.Def(Db, d.Slot);
                    int score = RealmBound.Core.AI.Brain.GearScore(d, style);
                    if (score <= (worn == null ? 0 : RealmBound.Core.AI.Brain.GearScore(worn, style))) continue;
                    if (_gearUpgrades.TryGetValue(d.Slot, out var had) && RealmBound.Core.AI.Brain.GearScore(Db.Item(had.item), style) >= score) continue;
                    _gearUpgrades[d.Slot] = (d.Id, pack);
                }
            }
            Look(H.Bank, false);
            Look(H.Inv, true);   // the pack wins a tie: it's right there
        }

        string GearSummary(CombatStyle style)
        {
            var g = H.Gear;
            bool ready = GameRules.CombatReady(Db, H, out var st, out var spell, out var why);
            if (st == CombatStyle.None) st = style;
            var weapon = g.Def(Db, EquipSlot.Weapon);
            int speed = st == CombatStyle.Magic && spell != null ? spell.Speed : weapon?.AttackSpeed ?? 4;
            string gold = "#" + UiKit.Hex(UiKit.Gold), dim = "#" + UiKit.Hex(UiKit.Dim);
            var sb = new System.Text.StringBuilder();
            sb.Append($"<color={gold}><b>{st}</b></color>   Max hit <b>{(ready ? GameRules.MaxHit(Db, H, st, spell) : 0)}</b>   ·   a hit every {speed * 0.6f:0.0}s\n");
            // the bonuses that count for the style you fight with
            switch (st)
            {
                case CombatStyle.Ranged: sb.Append($"Ranged accuracy +{g.Sum(Db, d => d.RangedBonus)}   ·   arrow strength +{g.Def(Db, EquipSlot.Ammo)?.RangedStrength ?? 0}\n"); break;
                case CombatStyle.Magic: sb.Append($"Magic accuracy +{g.Sum(Db, d => d.MagicBonus)}{(spell != null ? $"   ·   {spell.Name}" : "")}\n"); break;
                default: sb.Append($"Accuracy +{g.Sum(Db, d => d.AttackBonus)}   ·   Strength +{g.Sum(Db, d => d.StrengthBonus)}\n"); break;
            }
            sb.Append($"Defence vs melee +{g.Sum(Db, d => d.DefMelee)}   ranged +{g.Sum(Db, d => d.DefRanged)}   magic +{g.Sum(Db, d => d.DefMagic)}\n");
            if (!ready && why != null) sb.Append($"<color=#ffac88>{why}</color>\n");
            // what to do about it: better pieces you already own, else the next thing worth getting
            if (_gearUpgrades.Count > 0)
            {
                var ups = _gearUpgrades.Take(3).Select(u => $"{Db.ItemName(u.Value.item)} ({(u.Value.inPack ? "pack" : "bank")})");
                sb.Append($"<color=#90ff90>▲ Better gear you own: {string.Join(", ", ups)}{(_gearUpgrades.Count > 3 ? "…" : "")}</color>\n");
            }
            var empty = new[] { EquipSlot.Weapon, EquipSlot.Body, EquipSlot.Legs, EquipSlot.Head, EquipSlot.Shield, EquipSlot.Feet, EquipSlot.Hands }
                .Where(sl => g.Get(sl) == null && !_gearUpgrades.ContainsKey(sl) && !(sl == EquipSlot.Shield && weapon != null && weapon.TwoHanded)).ToList();
            if (empty.Count > 0)
                sb.Append($"<color={dim}>Empty {empty[0]}: {GearSlots.Suggest(Db, H, empty[0], st)}</color>");
            else
            {
                string next = GearSlots.Suggest(Db, H, EquipSlot.Weapon, st);
                int at = next.IndexOf("Next:", System.StringComparison.Ordinal);
                if (at >= 0) sb.Append($"<color={dim}>Weapon {next.Substring(at)}</color>");
            }
            return sb.ToString();
        }

        // ---- skills ----
        readonly List<(string skill, Text text, Image fill)> _skillRows = new List<(string, Text, Image)>();
        Text _totalText;
        bool _compactSkills;

        void SkillsTab()
        {
            _skillRows.Clear();
            var grid = UiKit.Rect("grid", _sideBody).Anchor(new Vector2(0, 0.1f), Vector2.one);
            int rows = Mathf.CeilToInt(Db.SkillList.Count / 3f);
            float cellH = Mathf.Clamp(372f / rows - 3f, 30f, 46f);   // 30 skills fit without scrolling
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(100, cellH); gl.spacing = new Vector2(4, 3); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 3;
            _compactSkills = cellH < 40;
            foreach (var sk in Db.SkillList)
            {
                var id = sk.Id;
                var bg = UiKit.Panel(grid, sk.Name, new Color(0.13f, 0.11f, 0.09f, 0.9f), false);
                var t = UiKit.Label(bg.transform, "", _compactSkills ? 12 : 14, UiKit.TextCol, _compactSkills ? TextAnchor.MiddleCenter : TextAnchor.UpperCenter);
                if (_compactSkills) t.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(2, 7), new Vector2(-2, 0)); else t.rectTransform.Fill(2);
                var bar = UiKit.Bar(bg.transform, MeshKit.Hex(sk.Color), out var fill);
                bar.rectTransform.Anchor(new Vector2(0, 0), new Vector2(1, 0), new Vector2(6, _compactSkills ? 2 : 4), new Vector2(-6, _compactSkills ? 7 : 12));
                var h = bg.gameObject.AddComponent<UiHover>();
                h.Tip = () =>
                {
                    long xp = H.Skills.GetXp(id); int lvl = H.Skills.Level(id);
                    return $"<b>{sk.Name}</b> — {sk.Description}\nXP: {xp:N0}" + (lvl < 99 ? $"\nNext level at: {XpTable.XpForLevel(lvl + 1):N0}\nRemaining: {XpTable.XpForLevel(lvl + 1) - xp:N0}" : "");
                };
                _skillRows.Add((id, t, fill));
            }
            _totalText = UiKit.Label(_sideBody, "", 16, UiKit.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _totalText.rectTransform.Anchor(Vector2.zero, new Vector2(1, 0.09f));
            UpdateSkills();
        }

        void UpdateSkills()
        {
            foreach (var (skill, text, fill) in _skillRows)
            {
                int lvl = H.Skills.Level(skill);
                text.text = _compactSkills ? $"{Db.Skills[skill].Name} <b>{lvl}</b>" : $"{Db.Skills[skill].Name}\n<b>{lvl}</b>";
                UiKit.SetFill(fill, XpTable.ProgressToNext(H.Skills.GetXp(skill)));
            }
            if (_totalText) _totalText.text = $"Total level: {H.Skills.Total(Db.Skills.Keys)}   Combat: {H.CombatLevel}";
        }

        // ---- quests ----
        // Grouped by region (tap a heading to fold it) so the list stays usable with hundreds of quests;
        // repeatable contracts sit in their own section with their cooldowns.
        static readonly HashSet<string> _foldedRegions = new HashSet<string>();
        static bool _hideFinishedQuests;
        static readonly string[] RegionOrder = { "dawnmere", "thornvale", "westmarch", "highcrown", "carnel", "northreach", "gnarl", "sunfall", "rimefell", "emberreach", "zarath" };
        static readonly string[] DifficultyOrder = { "Novice", "Intermediate", "Experienced", "Master", "Grandmaster" };
        public static string RegionName(string r) => string.IsNullOrEmpty(r) ? "Elsewhere" : r == "dawnmere" ? "Dawnmere Isle" : r == "sunfall" ? "The Sunfall Coast" : r == "rimefell" ? "The Rimefell" : r == "carnel" ? "The Carnel Vale" : r == "zarath" ? "The Glasswaste" : r == "gnarl" ? "The Gnarl Hills" : char.ToUpper(r[0]) + r.Substring(1);
        static int Rank(string[] order, string v) { int i = System.Array.IndexOf(order, v); return i < 0 ? 99 : i; }

        void QuestsTab()
        {
            var list = UiKit.ScrollList(_sideBody, out _);
            list.parent.GetComponent<RectTransform>().Fill();
            UiKit.Label(list, $"Quest points: {_sim.Quests.QuestPoints(H)} / {_sim.Quests.TotalQuestPoints}", 15, UiKit.Gold).Size(24);
            var hide = UiKit.Button(list, _hideFinishedQuests ? "Show finished quests" : "Hide finished quests", () => { _hideFinishedQuests = !_hideFinishedQuests; RefreshSide(true); }, new Color(0.18f, 0.16f, 0.12f, 0.9f), 13);
            hide.Size(26);
            foreach (var region in Db.QuestList.Where(q => !q.Repeatable).GroupBy(q => q.Region).OrderBy(g => Rank(RegionOrder, g.Key)).ThenBy(g => g.Key))
            {
                string key = region.Key ?? "";
                bool folded = _foldedRegions.Contains(key);
                int done = region.Count(q => H.QuestDone(q.Id)), going = region.Count(q => _sim.Quests.Status(H, q.Id) == QuestStatus.InProgress);
                var head = UiKit.Button(list, $"{(folded ? "+" : "-")}  {RegionName(key)}   {done}/{region.Count()}{(going > 0 ? $"  <color=#ffe060>({going} under way)</color>" : "")}",
                    () => { if (!_foldedRegions.Remove(key)) _foldedRegions.Add(key); RefreshSide(true); }, new Color(0.22f, 0.18f, 0.1f, 0.95f), 15);
                head.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft; head.GetComponentInChildren<Text>().color = UiKit.Gold;
                head.Size(28);
                if (folded) continue;
                foreach (var q in region.OrderBy(q => Rank(DifficultyOrder, q.Difficulty)).ThenBy(q => q.Series ?? q.Name).ThenBy(q => q.SeriesPart).ThenBy(q => q.Name))
                {
                    var st = _sim.Quests.Status(H, q.Id);
                    if (_hideFinishedQuests && st == QuestStatus.Completed) continue;
                    QuestRow(list, q, st, null);
                }
            }
            var contracts = Db.QuestList.Where(q => q.Repeatable).ToList();
            if (contracts.Count == 0) return;
            UiKit.Label(list, "Contracts (repeatable)", 15, UiKit.Gold).Size(24);
            foreach (var q in contracts.OrderBy(q => Rank(RegionOrder, q.Region)).ThenBy(q => q.RequiredCombat))
            {
                var st = _sim.Quests.Status(H, q.Id);
                string note = st == QuestStatus.Completed ? $"back in {Simulation.Duration(_sim.Quests.CooldownLeft(H, q.Id))}" : st == QuestStatus.InProgress ? "under way" : "on offer";
                QuestRow(list, q, st, note);
            }
        }

        void QuestRow(Transform list, QuestDef q, QuestStatus st, string note)
        {
            bool ready = st != QuestStatus.NotStarted || _sim.Quests.MeetsRequirements(H, q, out _);
            var col = st == QuestStatus.Completed ? UiKit.Green : st == QuestStatus.InProgress ? new Color(1f, 0.9f, 0.3f) : ready ? new Color(0.95f, 0.95f, 0.95f) : UiKit.Red;
            var b = UiKit.Button(list, "   " + q.Name + (note != null ? $"  <size=12><color=#bbbbbb>{note}</color></size>" : ""), () => ShowJournal(q), new Color(0.13f, 0.11f, 0.09f, 0.9f), 15);
            b.GetComponentInChildren<Text>().color = col; b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
            b.Size(30);
        }

        string RewardText(QuestDef q)
        {
            var parts = q.Reward.Xp.Select(x => $"{x.Amount:N0} {Db.Skills[x.Skill].Name} xp").ToList();
            parts.AddRange(q.Reward.Items.Select(i => (i.Qty > 1 ? $"{i.Qty}x " : "") + Db.ItemName(i.Item)));
            if (q.Reward.Coins > 0) parts.Add($"{q.Reward.Coins:N0} coins");
            if (!q.Repeatable) parts.Add("1 quest point");
            return string.Join(", ", parts);
        }

        void ShowJournal(QuestDef q)
        {
            var st = _sim.Quests.Status(H, q.Id);
            string text = $"<b>{q.Name}</b> ({q.Difficulty}{(q.Repeatable ? ", contract" : "")})\n<color=#bbbbbb>{RegionName(q.Region)}{(string.IsNullOrEmpty(q.Series) ? "" : $" · {q.Series}, part {q.SeriesPart}")}</color>\n{q.Summary}\n\n";
            if (q.Repeatable)
            {
                int times = _sim.Quests.TimesDone(H, q.Id);
                if (times > 0) text += $"<color=#bbbbbb>Done {times} time{(times == 1 ? "" : "s")}.</color>\n";
                if (st == QuestStatus.Completed) text += $"<color=#bbbbbb>Offered again in {Simulation.Duration(_sim.Quests.CooldownLeft(H, q.Id))}.</color>\n";
            }
            if (st == QuestStatus.NotStarted)
            {
                text += $"Start by speaking to {(Db.Npcs.TryGetValue(q.StartNpc, out var n) ? n.Name : "someone")} at {Db.LocName(q.StartLocation)}.\n";
                foreach (var r in q.Requirements) text += $"\n{(H.Skills.Level(r.Skill) >= r.Level ? "<color=#60d060>" : "<color=#d06050>")}Requires {r.Level} {Db.Skills[r.Skill].Name}</color>";
                foreach (var rq in q.RequiredQuests) text += $"\n{(H.QuestDone(rq) ? "<color=#60d060>" : "<color=#d06050>")}Requires {Db.Quests[rq].Name}</color>";
                if (q.RequiredCombat > 0) text += $"\n{(H.CombatLevel >= q.RequiredCombat ? "<color=#60d060>" : "<color=#d06050>")}Requires combat level {q.RequiredCombat}</color>";
                text += $"\n\nRewards: {RewardText(q)}";
            }
            else
            {
                var p = H.Quests[q.Id];
                for (int i = 0; i < q.Steps.Count; i++)
                {
                    if (i < p.Step || p.Completed) text += $"<color=#7a7a7a>{q.Steps[i].Journal}</color>\n";
                    else if (i == p.Step)
                    {
                        var cur = q.Steps[i];
                        string count = cur.Kind == QuestStepKind.Kill && cur.Qty > 1 ? (string.IsNullOrEmpty(cur.Item) ? $" ({p.Count}/{cur.Qty})" : $" ({System.Math.Min(H.Inv.Count(cur.Item), cur.Qty)}/{cur.Qty})")
                                     : cur.Kind == QuestStepKind.Deliver && cur.Qty > 1 ? $" ({System.Math.Min(H.Inv.Count(cur.Item), cur.Qty)}/{cur.Qty} carried)" : "";
                        text += $"<color=#ffe060>{cur.Journal}{count}</color>\n";
                        var hint = _sim.Quests.StepHint(H, q.Id);
                        if (!string.IsNullOrEmpty(hint)) text += $"\n<size=14><color=#c8d8e8>{hint}</color></size>\n";
                        break;
                    }
                }
                if (p.Completed) text += $"\n<color=#60d060>{(q.Repeatable ? "CONTRACT COMPLETE!" : "QUEST COMPLETE!")}</color>\nRewards: {RewardText(q)}";
            }
            ShowMessageWindow(q.Name, text);
        }

        // ---- friends ----
        void FriendsTab()
        {
            var list = UiKit.ScrollList(_sideBody, out _);
            list.parent.GetComponent<RectTransform>().Fill();
            var friends = H.Relations.Values.Where(r => r.Friend).Select(r => _sim.ById[r.Other]).OrderByDescending(f => f.Online).ThenBy(f => f.Name).ToList();
            // add anyone by name: type it (any case), press Enter or Add, or pick from the names that match
            var addRow = UiKit.Row(list, 36);
            _friendInput = UiKit.Input(addRow.transform, "Add a friend by name...", n => AddFriendNamed(n), 14);
            _friendInput.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            _friendInput.text = _friendQuery;
            var addBtn = UiKit.Button(addRow.transform, "Add", () => AddFriendNamed(_friendInput.text), UiKit.PlayCol, 14);
            addBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 64;
            var suggest = UiKit.Rect("suggest", list);
            var sv = suggest.gameObject.AddComponent<VerticalLayoutGroup>(); sv.spacing = 2; sv.childControlWidth = sv.childControlHeight = true; sv.childForceExpandHeight = false;
            suggest.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            void Suggest(string q)
            {
                _friendQuery = q;
                UiKit.Clear(suggest);
                foreach (var a in _sim.Player.FindByName(q))
                {
                    var aa = a;
                    bool already = H.Rel(a.Id).Friend;
                    string state = already ? "<color=#bbbbbb>friend</color>" : a.Online ? $"<color=#60d060>World {a.World}</color>" : "<color=#d06050>offline</color>";
                    var sb = UiKit.Button(suggest, $"{(already ? "" : "+ ")}{a.Name}  {state}  <color=#bba987><size=11>combat {a.CombatLevel}</size></color>", () => { if (!already) AddFriendNamed(aa.Name); }, new Color(0.16f, 0.14f, 0.1f, 0.95f), 13);
                    sb.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                    sb.Size(28);
                }
            }
            _friendInput.onValueChanged.AddListener(Suggest);
            Suggest(_friendQuery);
            UiKit.Label(list, $"Friends ({friends.Count(f => f.Online)}/{friends.Count} online)", 15, UiKit.Gold).Size(24);
            if (friends.Count == 0) UiKit.Label(list, "Type a name above, or right-click an adventurer or their name in chat, to add them as a friend. People you spend time with may add you too.", 14, UiKit.Dim).Size(70);
            else UiKit.Label(list, "Ask a friend to \"get mining to 40 together\" or \"race you to 50 fishing\". Hand them things with \"here, have 5 trout\".", 12, UiKit.Dim).Size(34);
            foreach (var f in friends)
            {
                var ff = f;
                string where = f.Online ? $"<color=#60d060>World {f.World}</color>" : "<color=#d06050>Offline</color>";
                var fr = UiKit.Row(list, 30, 4);
                var b = UiKit.Button(fr.transform, $"{f.Name}  {where}", () => StartPrivate(ff.Id), new Color(0.13f, 0.11f, 0.09f, 0.9f), 14);
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                b.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                if (f.Online && f.World == H.World)
                {
                    bool together = f.PartyId > 0 && f.PartyId == H.PartyId;
                    var inv = UiKit.Button(fr.transform, together ? "With you" : "Invite", () => { if (!together) { _sim.Player.InviteToParty(ff.Id); Game(_sim.Player.Message); RefreshSide(true); } },
                        together ? new Color(0.2f, 0.32f, 0.2f) : UiKit.PlayCol, 12);
                    inv.gameObject.AddComponent<LayoutElement>().preferredWidth = 74;
                }
                var bond = _sim.Bonds.Summary(f, H);   // regulars, a shared goal or race, a rivalry, the latest thing you did together
                if (bond != null) UiKit.Label(list, "   " + bond, 12, UiKit.Dim).Size(bond.Length > 60 ? 32 : 18);
                b.gameObject.AddComponent<UiHover>().Tip = () => ff.Online ? $"{ff.Name}: {ff.Current?.Describe(Db) ?? "online"}\nat {Db.LocName(ff.Location)}" : $"{ff.Name} was last online {Simulation.Duration(_sim.Tick - ff.LastLogoutTick)} ago";
            }
            var recent = _sim.OnlineIn(H.World).Where(a => !a.IsHuman && H.Rel(a.Id).Interactions > 0 && !H.Rel(a.Id).Friend).Take(8).ToList();
            if (recent.Count > 0)
            {
                UiKit.Label(list, "Recently met", 15, UiKit.Gold).Size(24);
                foreach (var a in recent) { var aa = a; UiKit.Button(list, a.Name, () => OpenInspect(aa.Id), new Color(0.13f, 0.11f, 0.09f, 0.9f), 14).Size(28); }
            }
        }

        InputField _friendInput;
        string _friendQuery = "";

        void AddFriendNamed(string name)
        {
            bool ok = _sim.Player.AddFriendByName(name);
            Game(_sim.Player.Message);
            if (ok) { _friendQuery = ""; RefreshSide(true); }
        }

        // ---- settings ----
        void SettingsTab()
        {
            var list = UiKit.ScrollList(_sideBody, out _);
            list.parent.GetComponent<RectTransform>().Fill();
            HudSettings(list);
            UiKit.Label(list, "Performance", 15, UiKit.Gold).Size(22);
            HorizontalLayoutGroup row = null; int n = 0;
            foreach (PerfProfile p in Enum.GetValues(typeof(PerfProfile)))
            {
                if (n++ % 2 == 0) row = UiKit.Row(list, 34);   // two to a row so the names fit
                var pp = p;
                var b = UiKit.Button(row.transform, GameSettings.ProfileName(p), () => { GameSettings.Profile = pp; GameApp.I.ApplyProfile(); RefreshSide(true); }, GameSettings.Profile == p ? UiKit.PlayCol : (Color?)null, 14);
                b.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            }
            UiKit.Label(list, PerfInfo?.Invoke() ?? "", 13, UiKit.Dim).Size(66);
            Slider(list, "Music", GameSettings.Music, v => { GameSettings.Music = v; Sfx.MusicVolume = v; });
            Slider(list, "Sound effects", GameSettings.Sound, v => { GameSettings.Sound = v; Sfx.SfxVolume = v; });
            Slider(list, "Interface scale", (GameSettings.UiScale - 0.7f) / 1.1f, v => { GameSettings.UiScale = 0.7f + v * 1.1f; GameApp.I.ApplyUiScale(); });
            var off = _sim.State.Settings;
            UiKit.Button(list, $"Realm carries on while you're away: {(off.OfflineProgression ? "on" : "off")} (up to {off.MaxCatchUpHours} hours)", () => { off.OfflineProgression = !off.OfflineProgression; RefreshSide(true); }, null, 14).Size(32);
            ChatVoiceSettings(list);
            UiKit.Button(list, $"Frame rate counter on screen: {(GameSettings.ShowFps ? "on" : "off")}", () => { GameSettings.ShowFps = !GameSettings.ShowFps; RefreshSide(true); }, null, 14).Size(32);
            UiKit.Button(list, $"Touch joystick: {(GameSettings.ShowJoystick ? "shown" : "hidden")}", () => { GameSettings.ShowJoystick = !GameSettings.ShowJoystick; _joy?.gameObject.SetActive(GameSettings.ShowJoystick); RefreshSide(true); }, null, 14).Size(32);
            UiKit.Button(list, "Save now", () => { GameApp.I.SaveWorld(); Game("World saved."); }, null, 14).Size(32);
            UiKit.Button(list, "Log out to launcher", () => OnLogout?.Invoke(), new Color(0.45f, 0.15f, 0.12f), 15).Size(36);
        }

        readonly ChatVoicePanel _voicePanel = new ChatVoicePanel();
        void ChatVoiceSettings(Transform list) => _voicePanel.Build(list, () => RefreshSide(true));
        void UpdateVoiceSettings() { if (_tab == "settings" && _voicePanel.Stale()) RefreshSide(true); }

        void Slider(Transform parent, string label, float value, Action<float> set)
        {
            UiKit.Label(parent, label, 14).Size(20);
            var bg = UiKit.Panel(parent, "slider", new Color(0.05f, 0.05f, 0.05f, 0.9f), false); bg.Size(22);
            var s = bg.gameObject.AddComponent<Slider>();
            var fillArea = UiKit.Rect("fillArea", bg.transform).Fill(3);
            var fill = UiKit.Panel(fillArea, "fill", UiKit.Border, false); fill.rectTransform.Fill();
            s.fillRect = fill.rectTransform; s.targetGraphic = fill; s.value = Mathf.Clamp01(value);
            s.onValueChanged.AddListener(v => set(v));
        }

        // ===================== messages, banners, markers =====================
        public void Banner(string text, Color c) { _banner.text = text; _banner.color = c; _bannerUntil = Time.time + 3.5f; }

        GameObject _marker;
        public void ClickMarker(Vector3 p, bool red)
        {
            if (_marker == null)
            {
                var b = new MeshBuilder();
                for (int i = 0; i < 4; i++) { var r = Quaternion.Euler(0, i * 90, 0); b.M = Matrix4x4.Rotate(r); b.Box(new Vector3(0, 0.05f, 0.5f), new Vector3(0.12f, 0.05f, 0.5f), Color.white); }
                _marker = MeshKit.Spawn("marker", b.Build("marker"), null, p, null, false);
            }
            _marker.transform.position = p + Vector3.up * 0.05f;
            _marker.GetComponent<MeshRenderer>().material.SetColor("_BaseColor", red ? new Color(1, 0.2f, 0.2f) : new Color(1, 1, 0.3f));
            _marker.SetActive(true);
            _markerUntil = Time.time + 0.6f;
        }
        float _markerUntil;

        // ===================== context menu =====================
        public void ShowContextMenu(Vector2 screen, string title, List<(string label, Action act)> opts)
        {
            CloseContextMenu();
            Tooltip.Hide();
            _ctx = UiKit.Panel(_canvas, "context", new Color(0.08f, 0.07f, 0.05f, 0.97f)).rectTransform;
            float w = 300, h = 30 + opts.Count * 30;
            var root = (RectTransform)_canvas;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out var local);
            var pos = local - root.rect.min;
            var size = root.rect.size;
            pos.x = Mathf.Clamp(pos.x - w / 2, 0, size.x - w); pos.y = Mathf.Clamp(pos.y, h, size.y);
            _ctx.anchorMin = _ctx.anchorMax = Vector2.zero; _ctx.pivot = new Vector2(0, 1); _ctx.anchoredPosition = pos; _ctx.sizeDelta = new Vector2(w, h);
            var t = UiKit.Label(_ctx, title, 15, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold); t.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(8, -28), new Vector2(-4, -2));
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                var b = UiKit.Button(_ctx, o.label, () => { CloseContextMenu(); o.act(); }, new Color(0, 0, 0, 0.01f), 15);
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                Destroy(b.GetComponent<Outline>());
                b.GetComponent<RectTransform>().Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(6, -58 - i * 30), new Vector2(-6, -30 - i * 30));
            }
        }

        float _nextSoundscape; World.DayNight _dayNightRef;
        /// <summary>Twice a second: the music and background sound for where the player is (see <see cref="Audio.Soundscape"/>).</summary>
        void UpdateSoundscape()
        {
            if (Time.unscaledTime < _nextSoundscape) return;
            _nextSoundscape = Time.unscaledTime + 0.5f;
            if (!_dayNightRef) _dayNightRef = FindFirstObjectByType<World.DayNight>();
            float hour = _dayNightRef ? _dayNightRef.Hour : 12f;
            bool night = hour < 5.5f || hour >= 20.5f;
            Db.Locations.TryGetValue(_sim.Human?.Location ?? "", out var loc);
            bool inDelve = World.DungeonView.I != null && World.DungeonView.I.Inside;
            var (music, bed) = Audio.Soundscape.Pick(Db, loc, night, inDelve, BossFight());
            Audio.Sfx.SetScene(music, bed);
        }

        /// <summary>The player is fighting a boss: a lair's monster (a place that needs a party) or a delve's final foe.</summary>
        bool BossFight()
        {
            var h = _sim.Human;
            if (h == null || h.Action.Kind != Core.Model.ActionKind.Fight) return false;
            if (Core.Sim.Delving.IsDelve(h.Action))
                return h.Delve != null && h.Action.NodeIndex >= 0 && h.Action.NodeIndex < h.Delve.Foes.Count && h.Delve.Foes[h.Action.NodeIndex].Boss;
            return Core.Sim.Raids.IsLair(Db, h.Action.Location);
        }

        public void CloseContextMenu() { if (_ctx) Destroy(_ctx.gameObject); _ctx = null; }

        // ===================== per-frame =====================
        void Update()
        {
            if (_sim == null) return;
            Tooltip.Follow();
            UpdateVoiceSettings();
            UpdateSoundscape();
            if (_hover) _hover.text = _player.HoverText;
            _banner.gameObject.SetActive(Time.time < _bannerUntil);
            if (_marker && Time.time > _markerUntil) _marker.SetActive(false);
            if (_miniCam && _player && _miniGo && _miniGo.activeSelf)
            {
                var cam = Camera.main;
                float yaw = cam ? cam.transform.eulerAngles.y : 0;
                _miniCam.transform.position = _player.transform.position + Vector3.up * 120;
                _miniCam.transform.rotation = Quaternion.Euler(90, yaw, 0);
                int every = GameSettings.Profile == PerfProfile.BatterySaver ? 10 : GameSettings.Profile == PerfProfile.Balanced ? 4 : 2;
                _miniCam.enabled = Time.frameCount % every == 0;
                UpdateMinimapIcons();
                UpdateMinimapMarks();
            }
            Hotkeys();
            UpdateTypingBar();
            GroupFrame();
            UpdateGhost();
            UpdateEvents();
            if (Time.time >= _nextRefresh)
            {
                _nextRefresh = Time.time + 0.25f;
                _status.text = $"{H.Name}  <color=#7fd0ff>Combat {H.CombatLevel}</color>  <color=#{UiKit.Hex(UiKit.Dim)}>Total {H.Skills.Total(Db.Skills.Keys)}</color>";
                UiKit.SetFill(_hpFill, H.Hitpoints / (float)Mathf.Max(1, H.MaxHp));
                _hpText.text = $"Life points {H.Hitpoints} / {H.MaxHp}";
                bool clashing = H.Delve == null && H.Voyage == null && (_sim.Player.ClashQueued || _sim.Clash.InMatch(H));
                bool away = H.Delve != null || H.Voyage != null || clashing;
                if (_leaveBtn.gameObject.activeSelf != away) _leaveBtn.gameObject.SetActive(away);
                if (away) _leaveBtn.SetLabel(H.Voyage != null ? "Dock" : clashing ? (_sim.Player.ClashQueued ? "Leave queue" : "Leave match") : H.Delve.Complete ? "Climb out" : "Leave dungeon");
                _worldInfo.text = $"World {H.World} — {_sim.OnlineCount(H.World)} online ({_sim.State.Adventurers.Count(a => a.Online)} across all worlds)";
                var line = ActionLine();
                if (_actionPanel.activeSelf != !string.IsNullOrEmpty(line)) _actionPanel.SetActive(!string.IsNullOrEmpty(line));
                _actionLine.text = line;
                var t = _sim.Now;
                _clock.text = $"{Db.LocName(H.Location)} · Realm day {_sim.Day + 1}, {((_sim.Tick % 6000) / 250):00}:{((_sim.Tick % 250) * 60 / 250):00} · {H.Coins:N0} coins"
                              + (H.SlayTask != null && H.SlayLeft > 0 && Db.Monsters.TryGetValue(H.SlayTask, out var task) ? $" · Task: {H.SlayLeft} {task.Name}" : "")
                              + string.Concat(GameRules.Companions(H, _sim.Tick).Select(c => $" · {Db.Item(c.Item).Companion} {Mathf.CeilToInt((c.Expires - _sim.Tick) / (float)Simulation.TicksPerMinute)}m"));
                RefreshSide(false);
                RefreshWindows();
                XpDrops();
            }
        }

        string ActionLine()
        {
            if (H.Voyage != null) return RealmBound.Game.World.SailingView.I?.Status() ?? "";
            if (H.Delve != null)
            {
                var run = H.Delve;
                int left = run.Foes.Count(f => f.Room == run.Room && !f.Dead);
                string where = run.Complete ? "floor cleared — take the portal" : run.Room == run.Rooms - 1 ? $"boss room, {left} left" : $"room {run.Room + 1}/{run.Rooms - 1}, {left} monster{(left == 1 ? "" : "s")} left";
                var fight = H.Action.Kind == ActionKind.Fight ? $" · fighting {Db.Monsters[H.Action.Target].Name}" : "";
                var ddef = Delving.Def(Db, run);
                if (ddef != null)
                {
                    int here = run.Foes.Count(f => f.Room == run.Current && !f.Dead);
                    var rd = ddef.Rooms[run.Current];
                    string state = run.Complete ? "floor cleared — take the portal" : here > 0 ? $"{here} monster{(here == 1 ? "" : "s")} here" : rd.Levers > 0 && !run.Solved.Contains(run.Current) ? "the levers wait" : "clear";
                    return $"<color=#c890ff>{ddef.Name}: {rd.Name} ({run.Room}/{ddef.Rooms.Count(x => !x.Side)} halls) · {state}{(run.HasKey ? " · key" : "")}{fight}</color>";
                }
                var mg = Minigames.Of(Db, run.Node);
                if (mg != null) return $"<color=#ffb060>{mg.Name}: {(run.Complete ? "all waves survived — climb out" : $"wave {run.Room + 1}/{run.Rooms}, {left} left")}{fight} · {_sim.Player.MinigamePoints(mg.Id)} points</color>";
                return $"<color=#c890ff>{Db.Nodes[run.Node].Name}: {where}{fight}</color>";
            }
            var clash = ClashLine();
            if (clash != null) return clash;
            var a = H.Action;
            switch (a.Kind)
            {
                case ActionKind.Gather: return $"<color=#ffd060>{Db.Nodes[a.Target].Name}: {a.Done} gathered{OreLeft(a)}</color>";
                case ActionKind.Craft: return $"<color=#ffd060>{Db.Pretty(Db.Recipes[a.Target])} ({a.Done}{(a.Count > 0 ? "/" + a.Count : "")})</color>";
                case ActionKind.Fight: return $"<color=#ff8060>Fighting {Db.Monsters[a.Target].Name}</color>";
                case ActionKind.Duel: return DuelLine() ?? "";
            }
            return "";
        }

        /// <summary>" · 4 left · shared with Joren": what's left in the rock you're mining, and who you're up against for it.</summary>
        string OreLeft(ActionState a)
        {
            if (!Db.Nodes[a.Target].HasStock || a.NodeIndex < 0) return "";
            int left = _sim.NodeLeft(H.World, a.Location, a.Target, a.NodeIndex);
            if (left <= 0) return "";
            var rivals = _sim.OthersAt(H.World, a.Location, a.Target, a.NodeIndex, H.Id);
            return $" · {left} left" + (rivals.Count == 0 ? "" : rivals.Count == 1 ? $" · shared with {rivals[0].Name}" : $" · shared with {rivals.Count} others");
        }

        /// <summary>Banner Clash: the queue, the scoreboard while you play, and the result for a little while after.</summary>
        string ClashLine()
        {
            var mg = _sim.Clash.Def;
            if (mg == null) return null;
            if (_sim.Player.ClashQueued)
            {
                var q = _sim.Clash.QueueFor(H.World);
                int n = q?.Ids.Count ?? 1;
                return $"<color=#ffd060>{mg.Name}: {n} in the queue · starts at {ClashSystem.MinPlayers}, or {ClashSystem.MinAfterWait} after a short wait</color>";
            }
            var m = _sim.Player.ClashMatch;
            if (m == null && H.Location == mg.Location)   // watching from the side
            {
                var live = _sim.State.Clashes.FirstOrDefault(x => x.World == H.World && !x.Over);
                if (live != null) return $"<color=#ffd040>Gold {live.Banner[0] * 100 / Mathf.Max(1, live.BannerMax)}%</color> · <color=#60b0ff>Azure {live.Banner[1] * 100 / Mathf.Max(1, live.BannerMax)}%</color> · a match of {mg.Name} is on ({live.Fighters.Count} playing)";
            }
            if (m == null) return null;
            var me = ClashSystem.FighterOf(m, H.Id);
            int g = m.Banner[0] * 100 / Mathf.Max(1, m.BannerMax), z = m.Banner[1] * 100 / Mathf.Max(1, m.BannerMax);
            string score = $"<color=#ffd040>Gold {g}%</color> · <color=#60b0ff>Azure {z}%</color>";
            if (m.Over) return $"{score} · {m.Result}{(me != null ? $" +{me.Points} points" : "")}";
            long left = Math.Max(0, m.EndTick - _sim.Tick);
            string clock = _sim.Tick < m.StartTick + ClashSystem.CountdownTicks ? "starting..." : $"{left * Simulation.TickSeconds / 60f:0}:{(int)(left * Simulation.TickSeconds) % 60:00} left";
            string you = me == null ? "" : me.Out(_sim.Tick) ? $" · <color=#ff8060>knocked down ({(me.KoUntil - _sim.Tick) * Simulation.TickSeconds:0}s)</color>"
                : me.Stance == 1 ? $" · raiding the {ClashSystem.TeamName(1 - me.Team)} banner" : me.Stance == 2 ? $" · guarding your banner" : $" · go to a banner: raid theirs or guard yours";
            string team = me == null ? "" : $" · you're <color={(me.Team == 0 ? "#ffd040" : "#60b0ff")}>{ClashSystem.TeamName(me.Team)}</color>, {me.Kos} KOs, {me.BannerDamage} banner damage";
            return $"{score} · {clock}{team}{you}";
        }

        void XpDrops()
        {
            foreach (var sk in Db.SkillList)
            {
                long xp = H.Skills.GetXp(sk.Id);
                if (!_xpSeen.TryGetValue(sk.Id, out var prev)) prev = xp;
                if (xp > prev)
                {
                    // make room: drops still on screen move up so two skills' xp never print on top of each other
                    float floor = 24f;
                    foreach (var r in _xpDrops.Cast<RectTransform>().OrderBy(r => r.anchoredPosition.y))
                    {
                        if (r.anchoredPosition.y < floor) r.anchoredPosition = new Vector2(r.anchoredPosition.x, floor);
                        floor = r.anchoredPosition.y + 24f;
                    }
                    var t = UiKit.Label(_xpDrops, $"+{xp - prev} {sk.Name} xp", 16, MeshKit.Hex(sk.Color), TextAnchor.MiddleRight, FontStyle.Bold);
                    t.rectTransform.Anchor(new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 24));
                    t.gameObject.AddComponent<FloatUp>();
                }
                _xpSeen[sk.Id] = xp;
            }
        }

        void Hotkeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            var events = UnityEngine.EventSystems.EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;
            // A menu or shop refresh can destroy the currently selected button.
            bool typing = selected != null && selected.TryGetComponent<InputField>(out _);
            if (kb.enterKey.wasPressedThisFrame && !typing) { ShowHudPart("chat"); _chatInput.Select(); _chatInput.ActivateInputField(); }
            if (typing) return;
            if (kb.escapeKey.wasPressedThisFrame) { CloseContextMenu(); CloseAllWindows(); }
            if (kb.iKey.wasPressedThisFrame || kb.bKey.wasPressedThisFrame) OpenTab("inventory");
            if (kb.kKey.wasPressedThisFrame) OpenTab("skills");
            if (kb.jKey.wasPressedThisFrame) OpenTab("quests");
            if (kb.gKey.wasPressedThisFrame) OpenTab("equipment");
            if (kb.cKey.wasPressedThisFrame) OpenCombat();
            if (kb.pKey.wasPressedThisFrame) OpenPrayer();
            if (kb.fKey.wasPressedThisFrame) OpenTab("friends");
            if (kb.lKey.wasPressedThisFrame) OpenTab("group");
            if (kb.mKey.wasPressedThisFrame) OpenMap();
            if (kb.hKey.wasPressedThisFrame) ToggleAllHud();
            if (kb.f9Key.wasPressedThisFrame) OpenInspector();
            if (kb.f10Key.wasPressedThisFrame) OpenDashboard();
        }

        // ===================== mobile controls =====================
        RectTransform _joy;
        void BuildMobileControls()
        {
            _joy = UiKit.Rect("joystick", _canvas).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(560, 40), new Vector2(200, 200));
            var bg = _joy.gameObject.AddComponent<Image>(); bg.sprite = UiKit.Circle; bg.color = new Color(0, 0, 0, 0.3f);
            var knob = UiKit.Rect("knob", _joy).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(80, 80));
            var ki = knob.gameObject.AddComponent<Image>(); ki.sprite = UiKit.Circle; ki.color = new Color(0.93f, 0.78f, 0.42f, 0.6f);
            var j = _joy.gameObject.AddComponent<VirtualJoystick>(); j.Knob = knob; j.OnMove = v => _player.JoystickInput = v;
            _joy.gameObject.SetActive(GameSettings.ShowJoystick);
        }
    }

    public class FloatUp : MonoBehaviour
    {
        float _t;
        void Update()
        {
            _t += Time.deltaTime;
            var r = (RectTransform)transform; r.anchoredPosition += new Vector2(0, 60 * Time.deltaTime);
            var t = GetComponent<Text>(); if (t) { var c = t.color; c.a = Mathf.Clamp01(2.2f - _t); t.color = c; }
            if (_t > 2.2f) Destroy(gameObject);
        }
    }

    public class VirtualJoystick : MonoBehaviour, UnityEngine.EventSystems.IDragHandler, UnityEngine.EventSystems.IPointerUpHandler, UnityEngine.EventSystems.IPointerDownHandler
    {
        public RectTransform Knob; public Action<Vector2> OnMove;
        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) => OnDrag(e);
        public void OnDrag(UnityEngine.EventSystems.PointerEventData e)
        {
            var r = (RectTransform)transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(r, e.position, e.pressEventCamera, out var lp);
            var v = Vector2.ClampMagnitude(lp / (r.rect.width * 0.5f), 1f);
            Knob.anchoredPosition = v * r.rect.width * 0.35f;
            OnMove?.Invoke(v);
        }
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { Knob.anchoredPosition = Vector2.zero; OnMove?.Invoke(Vector2.zero); }
    }
}
