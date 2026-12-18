using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Persistence;
using RealmBound.Core.Sim;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using RealmBound.Game.UI;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.App
{
    /// <summary>
    /// The MMORPG-style launcher (integrated on Android, the in-game front end on Windows).
    /// Every number and headline it shows comes from the simulated realm.
    /// </summary>
    public class LauncherUI : MonoBehaviour
    {
        RectTransform _root, _content;
        string _tab = "play";
        GameApp App => GameApp.I;
        float _nextRefresh;
        Text _busy; Image _busyFill; RectTransform _busyPanel;
        // character creation state
        Appearance _look = new Appearance { BodyType = 0, SkinTone = 1, HairStyle = 1, HairColor = 2, ShirtColor = 1, PantsColor = 0 };
        string _newName = ""; bool _ironman, _creating;
        static readonly int[] RealmSizes = { 300, 600, 1000, 1500, 2000, SimSettings.MaxRealmPopulation };
        int _pop = Application.isMobilePlatform ? 600 : 1500; float _history = Application.isMobilePlatform ? 3 : 7;
        CharacterRig _preview; Camera _previewCam; RenderTexture _previewRt;
        string _status = "";
        string _realmName = "Thornvale";
        int _displayedPopulation;
        ScrollRect _settingsScroll;

        public void Init(Transform ui)
        {
            _root = UiKit.Rect("Launcher", ui).Fill();
            var bg = _root.gameObject.AddComponent<Image>(); bg.color = new Color(0.035f, 0.03f, 0.03f, 1f);
            var art = UiKit.Rect("bgart", _root).Fill().gameObject.AddComponent<RawImage>(); art.texture = HeroArt(512, 288); art.color = new Color(0.35f, 0.33f, 0.36f, 1);
            var frame = UiKit.Panel(_root, "frame", new Color(0.07f, 0.065f, 0.06f, 0.94f)).rectTransform;
            // fill the screen with a margin so it fits any aspect ratio and UI scale (phones run at 125%)
            frame.Anchor(new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.97f));
            var fit = frame.gameObject.AddComponent<UnityEngine.UI.LayoutElement>(); fit.ignoreLayout = true;
            var title = UiKit.Label(frame, "<b>REALMBOUND</b>", 40, UiKit.Gold, TextAnchor.MiddleLeft);
            title.rectTransform.Anchor(new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(28, -64), new Vector2(0, -12));
            var ver = UiKit.Label(frame, $"v{GameApp.Version} · offline · free forever", 14, UiKit.Dim, TextAnchor.MiddleRight);
            ver.rectTransform.Anchor(new Vector2(0.5f, 1), new Vector2(1, 1), new Vector2(0, -64), new Vector2(-28, -12));
            var tabs = UiKit.Rect("tabs", frame).Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -110), new Vector2(-24, -70));
            var hl = tabs.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 6; hl.childControlWidth = true; hl.childForceExpandWidth = true; hl.childControlHeight = true;
            foreach (var (id, label) in new[] { ("play", "Play"), ("worlds", "Worlds"), ("character", "Character"), ("leaders", "Leaderboards"), ("news", "World news"), ("saves", "Realm & saves"), ("settings", "Settings"), ("notes", "Patch notes") })
                UiKit.Button(tabs, label, () => { _tab = id; Rebuild(); }, null, 16);
            _content = UiKit.Rect("content", frame).Anchor(Vector2.zero, Vector2.one, new Vector2(24, 24), new Vector2(-24, -120));
            _busyPanel = UiKit.Panel(_root, "busy", new Color(0.05f, 0.04f, 0.03f, 0.97f)).rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 150));
            _busy = UiKit.Label(_busyPanel, "", 20, UiKit.Gold, TextAnchor.MiddleCenter); _busy.rectTransform.Anchor(new Vector2(0, 0.45f), Vector2.one, new Vector2(16, 0), new Vector2(-16, -8));
            var bar = UiKit.Bar(_busyPanel, UiKit.Gold, out _busyFill); bar.rectTransform.Anchor(new Vector2(0, 0.15f), new Vector2(1, 0.38f), new Vector2(30, 0), new Vector2(-30, 0));
            Rebuild();
        }

        public void Hide() { _root.gameObject.SetActive(false); DestroyPreview(); }
        /// <summary>The phone answered about a realm file: show it on the saves screen.</summary>
        public void ShowSaves() { _status = PhoneFiles.Status; if (_root.gameObject.activeSelf) { _tab = "saves"; Rebuild(); } }
        public void Show() { _root.gameObject.SetActive(true); _tab = "play"; Rebuild(); }

        void Update()
        {
            if (!_root.gameObject.activeSelf) return;
            Audio.Sfx.SetScene(Audio.Soundscape.Title, Audio.Soundscape.Quiet);   // the main theme; the HUD takes over in the world
            _busyPanel.gameObject.SetActive(App.Busy);
            if (App.Busy) { _busy.text = App.BusyText; UiKit.SetFill(_busyFill, App.BusyProgress); }
            if (Time.unscaledTime > _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + (App.Busy ? 0.5f : 3f);
                if (_tab == "settings" && App.Sim != null && !App.Busy && _displayedPopulation != App.Sim.State.Adventurers.Count(a => !a.IsHuman))
                {
                    float position = _settingsScroll.verticalNormalizedPosition;
                    Rebuild();
                    Canvas.ForceUpdateCanvases();
                    _settingsScroll.verticalNormalizedPosition = position;
                }
                else if (_tab != "character" && _tab != "saves" && _tab != "settings") Rebuild();
            }
            if (_preview) _preview.transform.Rotate(0, 25 * Time.deltaTime, 0);
            if (_tab == "settings" && Time.unscaledTime > _nextVoiceCheck) { _nextVoiceCheck = Time.unscaledTime + 1f; if (_voicePanel.Stale()) Rebuild(); }
        }
        float _nextVoiceCheck;

        void Rebuild()
        {
            // the saves screen stays where it was scrolled to
            float scrolled = _tab == "saves" && _savesScroll ? _savesScroll.content.anchoredPosition.y : 0;
            UiKit.Clear(_content); _savesScroll = null;
            if (_tab != "character") DestroyPreview();
            switch (_tab)
            {
                case "play": PlayTab(); break;
                case "worlds": WorldsTab(); break;
                case "character": CharacterTab(); break;
                case "leaders": LeadersTab(); break;
                case "news": NewsTab(); break;
                case "saves": SavesTab(); break;
                case "settings": SettingsTab(); break;
                case "notes": NotesTab(); break;
            }
            if (scrolled > 0 && _savesScroll) { Canvas.ForceUpdateCanvases(); _savesScroll.content.anchoredPosition = new Vector2(0, scrolled); }
        }

        // ===================== play (the mock's layout) =====================
        void PlayTab()
        {
            var sim = App.Sim;
            var left = UiKit.Panel(_content, "card", new Color(0.1f, 0.09f, 0.08f, 0.95f)).rectTransform.Anchor(Vector2.zero, new Vector2(0.62f, 1));
            var hero = UiKit.Rect("hero", left).Anchor(new Vector2(0, 0.36f), Vector2.one, new Vector2(14, 0), new Vector2(-14, -14)).gameObject.AddComponent<RawImage>();
            hero.texture = HeroArt(640, 300);
            UiKit.Label(left, "<b>Your adventure awaits</b>", 26, UiKit.TextCol).rectTransform.Anchor(new Vector2(0, 0.26f), new Vector2(1, 0.34f), new Vector2(22, 0), Vector2.zero);
            UiKit.Label(left, "Explore. Train. Trade. Conquer.", 17, UiKit.Dim).rectTransform.Anchor(new Vector2(0, 0.2f), new Vector2(1, 0.26f), new Vector2(22, 0), Vector2.zero);
            string playLabel = sim == null ? "CREATE YOUR REALM" : sim.Human == null ? "CREATE CHARACTER" : "PLAY GAME";
            var play = UiKit.Button(left, playLabel, () =>
            {
                if (App.Sim == null) { _tab = "saves"; Rebuild(); }
                else if (App.Sim.Human == null) { _tab = "character"; Rebuild(); }
                else if (!WorldRules.CanEnter(App.Sim, WorldRules.Def(App.Db, GameSettings.LastServer), App.Sim.Human, out var why)) { App.LastError = why + " Pick another world."; _tab = "worlds"; Rebuild(); }
                else App.EnterWorld(GameSettings.LastServer);
            }, UiKit.PlayCol, 26);
            play.GetComponentInChildren<Text>().color = new Color(0.75f, 0.95f, 0.6f);
            play.GetComponent<RectTransform>().Anchor(new Vector2(0, 0.06f), new Vector2(0.6f, 0.18f), new Vector2(22, 0), Vector2.zero);
            string ready = App.LastError ?? (sim == null ? "No realm yet — create one to begin." : sim.Human == null ? $"Realm '{App.RealmName}' is alive. Create your character." : $"{sim.Human.Name} · combat {sim.Human.CombatLevel} · total level {sim.Human.Skills.Total(sim.Db.Skills.Keys)} · World {GameSettings.LastServer}");
            UiKit.Label(left, $"Version {GameApp.Version} · {ready}", 14, App.LastError != null ? UiKit.Red : UiKit.Dim).rectTransform.Anchor(new Vector2(0, 0), new Vector2(1, 0.06f), new Vector2(22, 0), Vector2.zero);

            var right = UiKit.Rect("right", _content).Anchor(new Vector2(0.64f, 0), Vector2.one);
            var status = UiKit.Panel(right, "status", new Color(0.1f, 0.09f, 0.08f, 0.95f)).rectTransform.Anchor(new Vector2(0, 0.62f), Vector2.one);
            UiKit.Label(status, "<b>World status</b>", 20, UiKit.Gold).rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -40), new Vector2(-8, -6));
            if (sim != null)
            {
                int w = GameSettings.LastServer;
                var wd = sim.Db.Worlds.FirstOrDefault(x => x.Id == w) ?? sim.Db.Worlds[0];
                UiKit.Label(status, $"<color=#60d060>●</color> {wd.Name} — Active\n<b>{sim.OnlineCount(wd.Id)}</b> adventurers online\n<color=#{UiKit.Hex(UiKit.Dim)}>{sim.State.Adventurers.Count(a => a.Online)} online in all worlds · {sim.State.Adventurers.Count(a => !a.IsHuman)} adventurers call this realm home · realm day {sim.Day + 1}</color>", 17)
                    .rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(16, 8), new Vector2(-8, -44));
            }
            else UiKit.Label(status, "No realm loaded.", 17, UiKit.Dim).rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(16, 8), new Vector2(-8, -44));
            var news = UiKit.Panel(right, "news", new Color(0.1f, 0.09f, 0.08f, 0.95f)).rectTransform.Anchor(Vector2.zero, new Vector2(1, 0.6f));
            UiKit.Label(news, "<b>World news</b>", 20, UiKit.Gold).rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -40), new Vector2(-8, -6));
            var list = UiKit.ScrollList(news, out _);
            ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, new Vector2(10, 8), new Vector2(-8, -44));
            if (sim != null)
                foreach (var n in sim.State.News.OrderByDescending(x => x.Importance * 1000000L + x.Tick).Take(4).Concat(sim.State.News.AsEnumerable().Reverse().Take(10)).Distinct().Take(10))
                    UiKit.Label(list, $"{n.Text} <color=#{UiKit.Hex(UiKit.Dim)}>— day {n.Tick / Simulation.TicksPerDay + 1}</color>", 15).Size(42);
        }

        // ===================== worlds =====================
        void WorldsTab()
        {
            var sim = App.Sim;
            UiKit.Label(_content, "<b>Select your world</b>   <color=#a09080>Every world is free. Player counts are the adventurers actually logged in to each world.</color>", 18, UiKit.TextCol)
                .rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -36), Vector2.zero);
            if (sim == null) return;
            var list = UiKit.ScrollList(_content, out _);
            ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -44));
            foreach (var w in sim.Db.Worlds)
            {
                var ww = w;
                int online = sim.OnlineCount(w.Id);
                var top = sim.OnlineIn(w.Id).GroupBy(a => a.Location).OrderByDescending(g => g.Count()).FirstOrDefault();
                var row = UiKit.Row(list, 64, 10);
                string rules = WorldRules.Describe(w);
                string lockWhy = null;
                bool open = sim.Human == null || WorldRules.CanEnter(sim, w, sim.Human, out lockWhy);
                var info = UiKit.Label(row.transform, $"<b>{w.Name} — {(w.Pvp ? "<color=#ff6050>" + w.Type + "</color>" : w.Type)}</b>{(w.Id == GameSettings.LastServer ? "  <color=#60d060>(selected)</color>" : "")}\n<color=#a09080>{w.Activity}{(rules.Length > 0 ? " · " + rules : "")}{(top != null ? $" · busiest spot: {sim.Db.LocName(top.Key)} ({top.Count()})" : "")}</color>{(open ? "" : "\n<color=#d06050>" + lockWhy + "</color>")}", 15);
                info.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                var cnt = UiKit.Label(row.transform, $"<color=#60d060>{online} players</color>\n<color=#a09080>Simulated</color>", 17, UiKit.TextCol, TextAnchor.MiddleRight); cnt.Size(64, 180);
                if (open) UiKit.Button(row.transform, "Select", () => { GameSettings.LastServer = ww.Id; App.LastError = null; Rebuild(); }, ww.Id == GameSettings.LastServer ? UiKit.PlayCol : (Color?)null, 16).Size(64, 130);
                else UiKit.Label(row.transform, "Locked", 16, UiKit.Dim, TextAnchor.MiddleCenter).Size(64, 130);
            }
            UiKit.Label(list, "<color=#a09080>All worlds share one realm and one economy: the Tradehall, prices and news are the same everywhere. A world's type decides who may log in and where adventurers may fight each other, and draws the adventurers who like that kind of play.</color>", 14).Size(50);
        }

        // ===================== character =====================
        void CharacterTab()
        {
            var sim = App.Sim;
            if (sim == null) { UiKit.Label(_content, "Create a realm first (Realm & saves tab).", 18).rectTransform.Fill(); return; }
            var left = UiKit.Panel(_content, "preview", new Color(0.1f, 0.09f, 0.08f, 0.95f)).rectTransform.Anchor(Vector2.zero, new Vector2(0.38f, 1));
            var img = UiKit.Rect("img", left).Fill(10).gameObject.AddComponent<RawImage>();
            EnsurePreview(); img.texture = _previewRt;
            var right = UiKit.ScrollList(_content, out _);
            ((RectTransform)right.parent).Anchor(new Vector2(0.4f, 0), Vector2.one);
            if (sim.Human != null && !_creating)
            {
                var h = sim.Human;
                _look = h.Look; RefreshPreview();
                // every character in this realm: play one at a time, the others stay logged out
                var chars = sim.Characters;
                UiKit.Label(right, $"<b>Your characters</b>  <color=#a09080>({chars.Count}/{Simulation.MaxCharacters} in this realm)</color>", 20, UiKit.Gold).Size(30);
                foreach (var c in chars)
                {
                    var cc = c;
                    var row = UiKit.Row(right, 40, 8);
                    var lbl = UiKit.Label(row.transform, $"<b>{c.Name}</b>{(c.Ironman ? " <color=#bbbbbb>Ironman</color>" : "")}  <color=#a09080>combat {c.CombatLevel} · total {c.Skills.Total(sim.Db.Skills.Keys)}</color>", 16);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    if (c == h) UiKit.Label(row.transform, "<color=#60d060>Playing</color>", 16, UiKit.TextCol, TextAnchor.MiddleCenter).Size(40, 120);
                    else UiKit.Button(row.transform, "Play as", () =>
                    {
                        if (App.SelectCharacter(cc.Id, out var why)) { _status = ""; Rebuild(); }
                        else { _status = why; Rebuild(); }
                    }, null, 15).Size(40, 120);
                }
                if (chars.Count < Simulation.MaxCharacters)
                    UiKit.Button(right, "Create another character", () => { _creating = true; _newName = ""; _look = new Appearance(); _ironman = false; _status = ""; RefreshPreview(); Rebuild(); }, null, 16).Size(38);
                if (!string.IsNullOrEmpty(_status)) UiKit.Label(right, _status, 15, UiKit.Red).Size(26);
                UiKit.Label(right, $"<b>{h.Name}</b>{(h.Ironman ? "  <color=#bbbbbb>Ironman</color>" : "")}\nCombat {h.CombatLevel} · Total level {h.Skills.Total(sim.Db.Skills.Keys)} · {h.Coins:N0} coins · quests {sim.Quests.QuestPoints(h)}/{sim.Db.QuestList.Count}\nCreated on realm day {h.CreatedTick / Simulation.TicksPerDay + 1}.\n\n" +
                    string.Join("\n", sim.Db.SkillList.Select(s => $"{s.Name}: {h.Skills.Level(s.Id)}")), 17, UiKit.TextCol, TextAnchor.UpperLeft).Size(420);
                UiKit.Label(right, "<color=#a09080>Your characters share this realm and its AI population, but not their banks, coins or progress. The AI remember each of them separately.</color>", 14).Size(40);
                return;
            }
            UiKit.Label(right, sim.Human == null ? "<b>Create your adventurer</b>" : "<b>Create another adventurer</b>", 22, UiKit.Gold).Size(34);
            if (sim.Human != null) UiKit.Button(right, "Back to your characters", () => { _creating = false; _status = ""; Rebuild(); }, null, 15).Size(32);
            var name = UiKit.Input(right, "Character name (1-12 letters/numbers)", null, 18); name.Size(40); name.text = _newName; name.characterLimit = 12;
            name.onValueChanged.AddListener(s => _newName = s);
            Option(right, "Body", new[] { "Broad", "Slender", "Stocky" }, _look.BodyType, v => _look.BodyType = v);
            Option(right, "Skin", Enumerable.Range(1, Palette.Skin.Length).Select(i => i.ToString()).ToArray(), _look.SkinTone, v => _look.SkinTone = v, Palette.Skin);
            Option(right, "Hair", new[] { "Bald", "Short", "Tail", "Long", "Flat", "Beard", "Crest" }, _look.HairStyle, v => _look.HairStyle = v);
            Option(right, "Hair colour", Enumerable.Range(1, Palette.Hair.Length).Select(i => i.ToString()).ToArray(), _look.HairColor, v => _look.HairColor = v, Palette.Hair);
            Option(right, "Tunic", Enumerable.Range(1, Palette.Shirt.Length).Select(i => i.ToString()).ToArray(), _look.ShirtColor, v => _look.ShirtColor = v, Palette.Shirt);
            Option(right, "Trousers", Enumerable.Range(1, Palette.Pants.Length).Select(i => i.ToString()).ToArray(), _look.PantsColor, v => _look.PantsColor = v, Palette.Pants);
            UiKit.Button(right, $"Ironman mode: {(_ironman ? "ON (no trading, no Tradehall)" : "OFF")}", () => { _ironman = !_ironman; Rebuild(); }, null, 16).Size(36);
            var status = UiKit.Label(right, _status, 15, UiKit.Red); status.Size(26);
            UiKit.Button(right, "Create character and enter the realm", () =>
            {
                var n = (_newName ?? "").Trim();
                if (n.Length < 1 || n.Length > 12 || !n.All(char.IsLetterOrDigit)) { _status = "Names are 1-12 letters or numbers."; Rebuild(); return; }
                try { App.CreateCharacter(n, _look, _ironman); _status = ""; _creating = false; _tab = "play"; Rebuild(); }
                catch (Exception e) { _status = e.Message; Rebuild(); }
            }, UiKit.PlayCol, 20).Size(52);
        }

        void Option(Transform parent, string label, string[] options, int current, Action<int> set, Color[] swatches = null)
        {
            var row = UiKit.Row(parent, 34, 3);
            UiKit.Label(row.transform, label, 15).Size(34, 110);
            for (int i = 0; i < options.Length; i++)
            {
                int ii = i;
                var b = UiKit.Button(row.transform, swatches != null ? "" : options[i], () => { set(ii); RefreshPreview(); Rebuild(); }, swatches != null ? swatches[i] : i == current ? UiKit.PlayCol : (Color?)null, 13);
                if (swatches != null && i == current) b.GetComponent<Outline>().effectColor = Color.white;
                b.Size(34, swatches != null ? 34 : 70);
            }
        }

        void EnsurePreview()
        {
            if (_previewRt == null) _previewRt = new RenderTexture(512, 640, 16);
            if (_previewCam == null)
            {
                var go = new GameObject("PreviewCam");
                _previewCam = go.AddComponent<Camera>(); _previewCam.targetTexture = _previewRt; _previewCam.clearFlags = CameraClearFlags.SolidColor; _previewCam.backgroundColor = new Color(0.12f, 0.1f, 0.09f);
                go.transform.position = new Vector3(0, -499f, 3.6f); go.transform.LookAt(new Vector3(0, -499.1f, 0));
                var lg = new GameObject("PreviewLight"); lg.transform.SetParent(go.transform); var l = lg.AddComponent<Light>(); l.type = LightType.Directional; lg.transform.rotation = Quaternion.Euler(30, 160, 0);
            }
            RefreshPreview();
        }

        void RefreshPreview()
        {
            if (_previewCam == null) return;
            if (_preview) Destroy(_preview.gameObject);
            _preview = CharacterRig.Build(null, _look, "preview");
            _preview.transform.position = new Vector3(0, -500, 0);
            _preview.transform.rotation = Quaternion.Euler(0, 180, 0);
            var h = App.Sim?.Human;
            if (h != null) _preview.ApplyGear(App.Db, h.Gear); else _preview.SetWeapon("dagger", MeshKit.Hex("#b87333"));
        }

        void DestroyPreview()
        {
            if (_preview) Destroy(_preview.gameObject);
            if (_previewCam) Destroy(_previewCam.gameObject);
            _preview = null; _previewCam = null;
        }

        // ===================== leaderboards =====================
        void LeadersTab()
        {
            var sim = App.Sim;
            if (sim == null) return;
            var db = sim.Db;
            var everyone = sim.State.Adventurers;
            Board(new Vector2(0, 0.5f), new Vector2(0.32f, 1), "Overall (total level)", everyone.OrderByDescending(a => a.Skills.Total(db.Skills.Keys)).ThenByDescending(a => a.Skills.TotalXp()).Take(10).Select(a => (a, $"{a.Skills.Total(db.Skills.Keys)}")));
            Board(new Vector2(0.34f, 0.5f), new Vector2(0.66f, 1), "Wealth (net worth)", everyone.OrderByDescending(a => sim.News.NetWorth(a)).Take(10).Select(a => (a, UiKit.Coins(sim.News.NetWorth(a)))));
            Board(new Vector2(0.68f, 0.5f), new Vector2(1, 1), "Combat level", everyone.OrderByDescending(a => a.CombatLevel).ThenByDescending(a => a.Skills.TotalXp()).Take(10).Select(a => (a, a.CombatLevel.ToString())));
            Board(new Vector2(0, 0), new Vector2(0.32f, 0.48f), "Quest points", everyone.OrderByDescending(a => sim.Quests.QuestPoints(a)).Take(10).Select(a => (a, sim.Quests.QuestPoints(a).ToString())));
            Board(new Vector2(0.34f, 0), new Vector2(0.66f, 0.48f), "Monster kills", everyone.OrderByDescending(a => a.KillCounts.Values.Sum()).Take(10).Select(a => (a, a.KillCounts.Values.Sum().ToString("N0"))));
            var skill = db.SkillList[(int)(Time.unscaledTime / 6) % db.SkillList.Count];
            Board(new Vector2(0.68f, 0), new Vector2(1, 0.48f), $"{skill.Name} (rotates)", everyone.OrderByDescending(a => a.Skills.GetXp(skill.Id)).Take(10).Select(a => (a, $"{a.Skills.Level(skill.Id)}  ({a.Skills.GetXp(skill.Id):N0} xp)")));
        }

        void Board(Vector2 min, Vector2 max, string title, System.Collections.Generic.IEnumerable<(Adventurer a, string v)> rows)
        {
            var p = UiKit.Panel(_content, title, new Color(0.1f, 0.09f, 0.08f, 0.95f)).rectTransform.Anchor(min, max, new Vector2(4, 4), new Vector2(-4, -4));
            UiKit.Label(p, $"<b>{title}</b>", 17, UiKit.Gold).rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -30), new Vector2(-8, -4));
            var body = UiKit.Rect("rows", p).Anchor(Vector2.zero, Vector2.one, new Vector2(12, 6), new Vector2(-12, -32));
            var vl = body.gameObject.AddComponent<VerticalLayoutGroup>(); vl.childControlHeight = true; vl.childForceExpandHeight = true; vl.childControlWidth = true;
            int i = 1;
            foreach (var (a, v) in rows)
                UiKit.Label(body, $"{i++}. {(a.IsHuman ? "<color=#80ff80>" + a.Name + "</color>" : a.Name)} <color=#{UiKit.Hex(UiKit.Dim)}>— {v}</color>", 15);
        }

        // ===================== news =====================
        void NewsTab()
        {
            var sim = App.Sim;
            var list = UiKit.ScrollList(_content, out _);
            ((RectTransform)list.parent).Fill();
            if (sim == null) return;
            UiKit.Label(list, "<b>World news</b> <color=#a09080>— generated only from things that actually happened in the simulation</color>", 18, UiKit.Gold).Size(30);
            foreach (var n in sim.State.News.AsEnumerable().Reverse().Take(80))
                UiKit.Label(list, $"<color=#a09080>Day {n.Tick / Simulation.TicksPerDay + 1} · {n.Category}</color>  {n.Text}", 15).Size(26);
        }

        // ===================== realm & saves =====================
        readonly Dictionary<string, SaveInfo> _copyInfo = new Dictionary<string, SaveInfo>();   // backups never change, so each is read once

        ScrollRect _savesScroll;

        /// <summary>Deleting can't be undone, so it takes two separate taps: the first asks, and it forgets after a few seconds.</summary>
        static void DeleteButton(Transform row, float height, Action delete)
        {
            float asked = -100;
            Button b = null;
            b = UiKit.Button(row, "Delete", () =>
            {
                float since = Time.unscaledTime - asked;
                if (since > 0.5f && since < 5f) { delete(); return; }
                if (since <= 0.5f) return;   // a double tap isn't an answer
                asked = Time.unscaledTime; b.SetLabel("Tap again to delete"); b.GetComponent<Image>().color = UiKit.Red;
                Later(b, 5f, () => { b.SetLabel("Delete"); b.GetComponent<Image>().color = UiKit.ButtonCol; });
            }, null, 13);
            b.Size(height, 84);
        }
        static void Later(Button b, float seconds, Action then) { GameApp.I.StartCoroutine(Wait()); System.Collections.IEnumerator Wait() { yield return new WaitForSecondsRealtime(seconds); if (b) then(); } }

        void SavesTab()
        {
            var list = UiKit.ScrollList(_content, out _savesScroll);
            bool told = !string.IsNullOrEmpty(_status);
            ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, told ? -34 : 0));
            if (told) UiKit.Label(_content, _status, 15, UiKit.Gold, TextAnchor.MiddleLeft).rectTransform.Anchor(new Vector2(0, 1), Vector2.one, new Vector2(6, -32), Vector2.zero);   // always in view
            if (PhoneFiles.OnPhone)
            {
                var top = UiKit.Row(list, 40);
                UiKit.Button(top.transform, "Bring back a saved realm (from Downloads, Drive...)", () => { PhoneFiles.BringBack(); _status = PhoneFiles.Status; Rebuild(); }, null, 15);
                if (PhoneFiles.HasDownloads)
                    UiKit.Button(top.transform, $"Keep copies in Downloads by itself: {(GameSettings.DownloadsCopy ? "ON" : "OFF")}", () => { GameSettings.DownloadsCopy = !GameSettings.DownloadsCopy; Rebuild(); }, GameSettings.DownloadsCopy ? UiKit.PlayCol : (Color?)null, 15);
                UiKit.Label(list, "<color=#a09080>Uninstalling the game deletes the realms inside it, but not copies in Downloads/RealmBound." + (PhoneFiles.HasDownloads && PhoneFiles.LastCopy != "" ? " Last copy: " + PhoneFiles.LastCopy + "." : "") + "</color>", 14).Size(26);
            }
            UiKit.Label(list, "<b>Create a new realm</b>", 20, UiKit.Gold).Size(30);
            UiKit.Label(list, $"A realm is a complete living world: its AI adventurers, economy, history and your character. History is simulated with the same rules as live play, so veterans earn their levels. Larger populations and longer histories take longer to create.", 14, UiKit.Dim).Size(44);
            var nameIn = UiKit.Input(list, "Realm name", null, 16); nameIn.text = _realmName; nameIn.onValueChanged.AddListener(value => _realmName = value); nameIn.Size(36);
            for (int i = 0; i < RealmSizes.Length; i += 3)
            {
                var row = UiKit.Row(list, 34);
                foreach (int size in RealmSizes.Skip(i).Take(3))
                    UiKit.Button(row.transform, $"{size:N0} adventurers", () => { _pop = size; Rebuild(); }, _pop == size ? UiKit.PlayCol : (Color?)null, 13);
            }
            var row2 = UiKit.Row(list, 34);
            foreach (var d in new[] { 0f, 1f, 3f, 7f, 14f, 30f }) { float dd = d; UiKit.Button(row2.transform, d == 0 ? "No history" : $"{d} days of history", () => { _history = dd; Rebuild(); }, Math.Abs(_history - d) < 0.01f ? UiKit.PlayCol : (Color?)null, 13); }
            UiKit.Button(list, $"Create realm ({_pop} adventurers, {_history} days of history)", () => { App.CreateRealm(string.IsNullOrWhiteSpace(nameIn.text) ? "Thornvale" : nameIn.text, _pop, _history, DateTime.UtcNow.Ticks & 0x7fffffff); _tab = "play"; Rebuild(); }, UiKit.PlayCol, 17).Size(44);

            UiKit.Label(list, "<b>Your realms</b>", 20, UiKit.Gold).Size(36);
            foreach (var r in App.ListRealms())
            {
                var rr = r;
                bool current = r.Path == App.SavePath;
                var rw = UiKit.Row(list, 52, 6);
                var lbl = UiKit.Label(rw.transform, $"<b>{r.WorldName ?? Path.GetFileNameWithoutExtension(r.Path)}</b>{(current ? " <color=#60d060>(loaded)</color>" : "")}{(r.Valid ? "" : " <color=#d06050>DAMAGED: " + r.Error + "</color>")}\n<color=#a09080>{r.HumanName ?? "no character"} · {r.Population} adventurers · saved {r.SavedUtc.ToLocalTime():g} · format v{r.Version}</color>", 14);
                lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                UiKit.Button(rw.transform, "Load", () => { if (App.InWorld) return; App.LoadRealm(rr.Path); _tab = "play"; Rebuild(); }, null, 13).Size(52, 70);
                UiKit.Button(rw.transform, "Backup", () => { _status = "Backup written: " + SaveSystem.ManualBackup(rr.Path); Rebuild(); }, null, 13).Size(52, 80);
                if (PhoneFiles.OnPhone)
                {
                    if (PhoneFiles.HasDownloads) UiKit.Button(rw.transform, "Save to\nphone", () => { if (current) App.SaveWorld(); PhoneFiles.SaveToDownloads(rr.Path); _status = PhoneFiles.Status; Rebuild(); }, UiKit.PlayCol, 13).Size(52, 80);
                    UiKit.Button(rw.transform, "Save to\nDrive...", () => { if (current) App.SaveWorld(); PhoneFiles.SaveSomewhere(rr.Path); _status = PhoneFiles.Status; Rebuild(); }, null, 13).Size(52, 80);
                }
                else UiKit.Button(rw.transform, "Export", () =>
                {
                    Directory.CreateDirectory(GameApp.ExportDir);
                    var dst = Path.Combine(GameApp.ExportDir, Path.GetFileName(rr.Path));
                    if (current) App.SaveWorld();
                    File.Copy(rr.Path, dst, true); _status = "Exported to " + dst; Rebuild();
                }, null, 13).Size(52, 80);
                UiKit.Button(rw.transform, "Restore", () =>
                {
                    var bak = rr.Path + ".bak1";
                    if (!File.Exists(bak)) { _status = "No automatic backup yet."; Rebuild(); return; }
                    try { SaveSystem.Deserialize(File.ReadAllBytes(bak)); File.Copy(bak, rr.Path, true); _status = "Restored the previous automatic save."; if (current && !App.InWorld) App.LoadRealm(rr.Path); }
                    catch (Exception e) { _status = "Backup unusable: " + e.Message; }
                    Rebuild();
                }, null, 13).Size(52, 80);
                DeleteButton(rw.transform, 52, () =>
                {
                    var name = Path.GetFileNameWithoutExtension(rr.Path).Replace('_', ' ');
                    _status = App.DeleteRealm(rr.Path, out var why) ? $"Deleted {name}. Any backups or copies of it are still listed below." : why;
                    Rebuild();
                });
            }
            if (!PhoneFiles.OnPhone || Directory.Exists(GameApp.ExportDir))   // phones hide this folder; the buttons above do its job
            {
            UiKit.Label(list, "<b>Import a realm</b> <color=#a09080>(PC ⇄ Android: copy a .rbworld file into the folder below, then import)</color>", 17, UiKit.Gold).Size(34);
            UiKit.Label(list, $"<color=#a09080>Import/export folder: {GameApp.ExportDir}\nSaves folder: {GameApp.SavesDir}</color>", 13).Size(40);
            Directory.CreateDirectory(GameApp.ExportDir);
            foreach (var f in Directory.GetFiles(GameApp.ExportDir, "*" + SaveSystem.Extension))
            {
                var ff = f; var info = SaveSystem.Inspect(f);
                var rw = UiKit.Row(list, 40, 6);
                var lbl = UiKit.Label(rw.transform, $"{Path.GetFileName(f)} — {(info.Valid ? $"{info.Population} adventurers, {info.HumanName ?? "no character"}, from {info.WorldName}" : "<color=#d06050>invalid: " + info.Error + "</color>")}", 14);
                lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                UiKit.Button(rw.transform, "Import", () =>
                {
                    try { var p = SaveSystem.Import(ff, GameApp.SavesDir); _status = "Imported as " + Path.GetFileName(p) + ". Load it above."; }
                    catch (Exception e) { _status = "Import failed (nothing was changed): " + e.Message; }
                    Rebuild();
                }, UiKit.PlayCol, 13).Size(40, 90);
            }
            }
            var kept = SaveSystem.BackupsDir(GameApp.SavesDir);
            var copies = Directory.Exists(kept) ? Directory.GetFiles(kept, "*" + SaveSystem.Extension).Select(f => _copyInfo.TryGetValue(f, out var ci0) ? ci0 : _copyInfo[f] = SaveSystem.Inspect(f)).OrderByDescending(x => x.SavedUtc).ToList() : new List<SaveInfo>();
            if (copies.Count > 0)
            {
                UiKit.Label(list, "<b>Backups</b> <color=#a09080>(yours, and the copy kept of each realm before a game update)</color>", 17, UiKit.Gold).Size(34);
                foreach (var info in copies)
                {
                    var ci = info; bool auto = Path.GetFileName(ci.Path).Contains("_before_update_");
                    var rw = UiKit.Row(list, 40, 6);
                    var lbl = UiKit.Label(rw.transform, $"{ci.WorldName ?? Path.GetFileName(ci.Path)}{(auto ? " before an update" : "")} — {(ci.Valid ? $"{ci.HumanName ?? "no character"}, saved {ci.SavedUtc.ToLocalTime():g}" : "<color=#d06050>damaged</color>")}", 14);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    if (ci.Valid) UiKit.Button(rw.transform, "Bring back", () =>
                    {
                        try { var p = SaveSystem.Import(ci.Path, GameApp.SavesDir); _status = "Brought back as a separate realm: " + Path.GetFileName(p) + ". Load it above."; }
                        catch (Exception e) { _status = "Couldn't bring it back (nothing was changed): " + e.Message; }
                        Rebuild();
                    }, UiKit.PlayCol, 13).Size(40, 110);
                    DeleteButton(rw.transform, 40, () =>
                    {
                        try { File.Delete(ci.Path); _copyInfo.Remove(ci.Path); _status = "Deleted the backup."; }
                        catch (Exception e) { _status = "Couldn't delete it: " + e.Message; }
                        Rebuild();
                    });
                }
            }
            var phone = PhoneFiles.Copies();
            if (phone.Count > 0)
            {
                UiKit.Label(list, "<b>Copies in Downloads/RealmBound</b>", 17, UiKit.Gold).Size(34);
                foreach (var name in phone)
                {
                    var n = name; var rw = UiKit.Row(list, 40, 6);
                    var lbl = UiKit.Label(rw.transform, n, 14);
                    lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    DeleteButton(rw.transform, 40, () => { PhoneFiles.DeleteCopy(n); _status = PhoneFiles.Status; Rebuild(); });
                }
            }
        }

        // ===================== settings =====================
        readonly RealmBound.Game.UI.ChatVoicePanel _voicePanel = new RealmBound.Game.UI.ChatVoicePanel();

        void SettingsTab()
        {
            var list = UiKit.ScrollList(_content, out _settingsScroll);
            ((RectTransform)list.parent).Fill();
            UiKit.Label(list, "<b>Performance profile</b>", 18, UiKit.Gold).Size(28);
            var row = UiKit.Row(list, 40);
            foreach (PerfProfile p in Enum.GetValues(typeof(PerfProfile)))
            {
                var pp = p; var v = GameSettings.Values(p);
                UiKit.Button(row.transform, $"{GameSettings.ProfileName(p)}\n<size=11>{(v.Fps < 0 ? "no frame limit" : v.Fps + " frames a second")} · {v.MaxAdventurers} nearby</size>", () => { GameSettings.Profile = pp; App.ApplyProfile(); Rebuild(); }, GameSettings.Profile == p ? UiKit.PlayCol : (Color?)null, 14).gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            }
            UiKit.Button(list, $"Show fewer adventurers automatically if the game slows down: {(GameSettings.AutoPerf ? "on" : "off")}", () => { GameSettings.AutoPerf = !GameSettings.AutoPerf; Rebuild(); }, null, 15).Size(36);
            UiKit.Button(list, $"Frame rate counter on screen: {(GameSettings.ShowFps ? "on" : "off")}", () => { GameSettings.ShowFps = !GameSettings.ShowFps; Rebuild(); }, null, 15).Size(36);
            UiKit.Label(list, "<color=#a09080>Profiles only change rendering and how many adventurers are shown near you. Every adventurer is always simulated and all content stays available.</color>", 14).Size(40);
            if (App.Sim != null)
            {
                var s = App.Sim.State.Settings;
                UiKit.Label(list, "<b>Offline progression</b>", 18, UiKit.Gold).Size(28);
                UiKit.Button(list, $"The realm keeps living while the game is closed: {(s.OfflineProgression ? "ON" : "OFF")}", () => { s.OfflineProgression = !s.OfflineProgression; Rebuild(); }, null, 15).Size(36);
                var r2 = UiKit.Row(list, 36);
                foreach (var h in new[] { 6, 24, 72, 168 }) { int hh = h; UiKit.Button(r2.transform, $"Catch up max {h}h", () => { s.MaxCatchUpHours = hh; Rebuild(); }, s.MaxCatchUpHours == h ? UiKit.PlayCol : (Color?)null, 13); }
                var r3 = UiKit.Row(list, 36);
                foreach (var sp in new[] { 0.25f, 0.5f, 1f }) { float ss = sp; UiKit.Button(r3.transform, $"Offline speed x{sp}", () => { s.OfflineSpeed = ss; Rebuild(); }, Math.Abs(s.OfflineSpeed - sp) < 0.01f ? UiKit.PlayCol : (Color?)null, 13); }
                UiKit.Label(list, "<color=#a09080>Your own character never trains or spends money while you're away.</color>", 14).Size(26);
                int population = _displayedPopulation = App.Sim.State.Adventurers.Count(a => !a.IsHuman);
                UiKit.Label(list, $"<b>Realm population</b>   {population:N0} AI adventurers", 18, UiKit.Gold).Size(28);
                if (population < SimSettings.MaxRealmPopulation)
                {
                    UiKit.Label(list, s.PopulationTarget > population
                        ? $"New adventurers are joining toward {s.PopulationTarget:N0}."
                        : $"Choose a target to admit up to {WorldFactory.ArrivalsPerMinute} new adventurers per game minute.", 14, UiKit.Dim).Size(28);
                    var sizes = UiKit.Row(list, 36);
                    foreach (int size in RealmSizes.Where(n => n > population))
                        UiKit.Button(sizes.transform, $"{size:N0}", () => { s.PopulationTarget = size; Rebuild(); }, s.PopulationTarget == size ? UiKit.PlayCol : (Color?)null, 13);
                    if (s.PopulationTarget > population)
                        UiKit.Button(list, "Stop new arrivals", () => { s.PopulationTarget = 0; Rebuild(); }, null, 14).Size(32);
                }
                UiKit.Label(list, "<b>While you play</b>", 18, UiKit.Gold).Size(28);
                // two rows of three, so each label has room on a phone
                HorizontalLayoutGroup r7 = null; int ci = 0;
                foreach (var (crowd, label) in new[] { (0, "Own schedules only"), (100, "Lively"), (200, "Busy"), (300, "Packed"), (500, "Bustling"), (800, "Thronged") })
                {
                    if (ci++ % 3 == 0) r7 = UiKit.Row(list, 36);
                    int cr = crowd;
                    UiKit.Button(r7.transform, crowd <= 0 ? label : $"{label} (~{crowd})", () => { s.PrimeTimeCrowd = cr; Rebuild(); }, s.PrimeTimeCrowd == cr ? UiKit.PlayCol : (Color?)null, 13);
                }
                if (s.PrimeTimeCrowd > population * 2 / 3)
                    UiKit.Label(list, $"<color=#a09080>With {population:N0} adventurers in the realm, about half can be online at once (the rest are resting or on a break). Raise the realm population above for a bigger crowd.</color>", 13).Size(34);
                UiKit.Label(list, "<color=#a09080>Your play time is the realm's prime time: adventurers with time to spare log in to your world for extra sessions while you're on. They're the realm's real adventurers playing by the normal rules. More people online costs a little more CPU.</color>", 14).Size(44);
            }
            _voicePanel.Build(list, Rebuild, 18);
            UiKit.Label(list, "<b>Audio</b>", 18, UiKit.Gold).Size(28);
            var r4 = UiKit.Row(list, 36);
            foreach (var m in new[] { 0f, 0.2f, 0.35f, 0.6f }) { float mm = m; UiKit.Button(r4.transform, $"Music {Mathf.RoundToInt(m * 100)}%", () => { GameSettings.Music = mm; Audio.Sfx.MusicVolume = mm; Rebuild(); }, Math.Abs(GameSettings.Music - m) < 0.01f ? UiKit.PlayCol : (Color?)null, 13); }
            var r5 = UiKit.Row(list, 36);
            foreach (var m in new[] { 0f, 0.4f, 0.7f, 1f }) { float mm = m; UiKit.Button(r5.transform, $"Effects {Mathf.RoundToInt(m * 100)}%", () => { GameSettings.Sound = mm; Audio.Sfx.SfxVolume = mm; Rebuild(); }, Math.Abs(GameSettings.Sound - m) < 0.01f ? UiKit.PlayCol : (Color?)null, 13); }
            UiKit.Label(list, "<b>Interface</b>", 18, UiKit.Gold).Size(28);
            var r6 = UiKit.Row(list, 36);
            foreach (var u in new[] { 0.85f, 1f, 1.15f, 1.3f, 1.5f }) { float uu = u; UiKit.Button(r6.transform, $"UI {u * 100:0}%", () => { GameSettings.UiScale = uu; App.ApplyUiScale(); Rebuild(); }, Math.Abs(GameSettings.UiScale - u) < 0.01f ? UiKit.PlayCol : (Color?)null, 13); }
            // buttons in a row share its width evenly, so their words fit (without this they shrink to a letter or two)
            foreach (Transform child in list)
            {
                if (child.GetComponent<HorizontalLayoutGroup>() == null) continue;
                foreach (Transform b in child)
                {
                    var le = b.GetComponent<LayoutElement>() ?? b.gameObject.AddComponent<LayoutElement>();
                    le.flexibleWidth = 1; le.minWidth = 0;
                }
            }
        }

        void NotesTab()
        {
            var list = UiKit.ScrollList(_content, out _, 8);
            ((RectTransform)list.parent).Fill();
            var notes = Resources.Load<TextAsset>("PatchNotes");
            if (notes == null) { UiKit.Label(list, "No patch notes found.", 16, UiKit.TextCol, TextAnchor.UpperLeft); return; }
            // one label per paragraph, sized by the layout to its wrapped text, so long lines on a phone are never cut off;
            // "# " is the title and "## " a heading, then the lines under it
            foreach (var para in notes.text.Replace("\r", "").Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string p = para.Trim('\n');
                if (p.StartsWith("# ")) { UiKit.Label(list, p.Substring(2), 22, UiKit.Gold, TextAnchor.UpperLeft, FontStyle.Bold); continue; }
                if (p.StartsWith("## "))
                {
                    int nl = p.IndexOf('\n');
                    string head = nl < 0 ? p.Substring(3) : p.Substring(3, nl - 3);
                    UiKit.Label(list, head, 18, UiKit.Gold, TextAnchor.UpperLeft, FontStyle.Bold);
                    if (nl < 0) continue;
                    p = p.Substring(nl + 1);
                }
                UiKit.Label(list, p, 16, UiKit.TextCol, TextAnchor.UpperLeft);
            }
        }

        // ===================== procedural hero art =====================
        static Texture2D _heroCache;
        public static Texture2D HeroArt(int w, int h)
        {
            if (_heroCache != null) return _heroCache;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[w * h];
            Color skyTop = MeshKit.Hex("#3a4a78"), skyMid = MeshKit.Hex("#e8a060"), sun = MeshKit.Hex("#fff0c0");
            Vector2 sunPos = new Vector2(w * 0.34f, h * 0.62f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float fy = y / (float)h;
                    var c = Color.Lerp(skyMid, skyTop, Mathf.Pow(fy, 0.8f));
                    float d = Vector2.Distance(new Vector2(x, y), sunPos) / h;
                    c = Color.Lerp(c, sun, Mathf.Clamp01(0.22f - d) * 4f);
                    px[y * w + x] = c;
                }
            void Ridge(float baseY, float amp, float freq, Color col, int seed)
            {
                for (int x = 0; x < w; x++)
                {
                    float n = Mathf.PerlinNoise(x * freq / w + seed, seed * 0.37f) * amp + Mathf.PerlinNoise(x * freq * 3 / w + seed, 1.7f) * amp * 0.3f;
                    int top = (int)(h * baseY + n * h);
                    for (int y = 0; y < Mathf.Min(h, top); y++) px[y * w + x] = Color.Lerp(col, px[y * w + x], 0.12f * (top - y) / (float)h);
                }
            }
            Ridge(0.38f, 0.32f, 3f, MeshKit.Hex("#6a6a88"), 3);
            Ridge(0.28f, 0.2f, 5f, MeshKit.Hex("#4a5a5a"), 7);
            // castle silhouette
            int cx = (int)(w * 0.58f), cy = (int)(h * 0.36f);
            void Rect(int x0, int y0, int x1, int y1, Color col) { for (int y = Mathf.Max(0, y0); y < Mathf.Min(h, y1); y++) for (int x = Mathf.Max(0, x0); x < Mathf.Min(w, x1); x++) px[y * w + x] = col; }
            var stone = MeshKit.Hex("#3a3036");
            Rect(cx - 60, cy, cx + 60, cy + 40, stone);
            foreach (var tx in new[] { -60, -25, 20, 55 }) { Rect(cx + tx - 7, cy, cx + tx + 7, cy + 70 + (tx == -25 ? 40 : 0), stone); Rect(cx + tx - 9, cy + 70 + (tx == -25 ? 40 : 0), cx + tx + 9, cy + 76 + (tx == -25 ? 40 : 0), stone); }
            for (int i = 0; i < 6; i++) Rect(cx - 50 + i * 20, cy + 40, cx - 44 + i * 20, cy + 46, MeshKit.Hex("#ffd070"));
            Ridge(0.16f, 0.12f, 7f, MeshKit.Hex("#2f4a2a"), 11);
            // river
            for (int y = 0; y < h * 0.2f; y++)
            {
                float rx = w * 0.45f + Mathf.Sin(y * 0.05f) * 30 + (h * 0.2f - y) * 0.9f;
                for (int x = (int)rx - 10 - (int)((h * 0.2f - y) * 0.2f); x < rx + 10 + (h * 0.2f - y) * 0.2f; x++) if (x >= 0 && x < w) px[y * w + x] = Color.Lerp(MeshKit.Hex("#7ab0d0"), MeshKit.Hex("#f0c080"), 0.25f);
            }
            Ridge(0.04f, 0.08f, 11f, MeshKit.Hex("#1f2f1a"), 17);
            t.SetPixels(px); t.Apply();
            _heroCache = t;
            return t;
        }
    }
}
