using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    public partial class Hud
    {
        Text _combatShortcut, _combatSummary, _combatStatus, _rangedGear, _combatHeading;
        Button _autoStyle, _defenseStyle;
        RectTransform _meleeChoices, _spellChoices, _rangedDetails;
        readonly Dictionary<CombatStyle, Button> _styleButtons = new Dictionary<CombatStyle, Button>();
        readonly Dictionary<string, Button> _stanceButtons = new Dictionary<string, Button>();
        readonly List<(SpellDef spell, Button button, Text label)> _spellButtons = new List<(SpellDef, Button, Text)>();

        void OpenCombat()
        {
            CloseContextMenu();
            _tab = "combat"; ShowHudPart("side");
            RefreshSide(_builtTab != _tab);
        }

        void UpdateCombatShortcut()
        {
            var style = GameRules.StyleOf(Db, H);
            var focus = Db.Skills[GameRules.CombatXpSkill(H, style)].Name;
            string detail = style == CombatStyle.Melee ? $"Melee / {focus}" : style.ToString();
            _combatShortcut.text = $"Combat   ·   {detail}";
        }

        void BuildCombatTab()
        {
            _styleButtons.Clear();
            _stanceButtons.Clear();
            _spellButtons.Clear();

            var title = UiKit.Label(_sideBody, "Combat style", 20, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Anchor(Vector2.up, Vector2.one, new Vector2(4, -32), new Vector2(-112, 0));
            _autoStyle = UiKit.Button(_sideBody, "Follow weapon", () => ChooseStyle(CombatStyle.None), null, 14);
            _autoStyle.GetComponent<RectTransform>().Place(Vector2.one, Vector2.one, Vector2.zero, new Vector2(110, 32));
            var modes = UiKit.Rect("combat modes", _sideBody).Anchor(Vector2.up, Vector2.one, new Vector2(0, -82), new Vector2(0, -40));
            var row = modes.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 4; row.childControlWidth = row.childControlHeight = true; row.childForceExpandWidth = true;
            foreach (var style in new[] { CombatStyle.Melee, CombatStyle.Magic, CombatStyle.Ranged })
                _styleButtons[style] = UiKit.Button(modes, style.ToString(), () => ChooseStyle(style), null, 15);
            _defenseStyle = UiKit.Button(modes, "Defense", () => ChooseStance(SkillIds.Defense), null, 15);

            _combatHeading = UiKit.Label(_sideBody, "", 16, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            _combatHeading.rectTransform.Anchor(Vector2.up, Vector2.one, new Vector2(4, -118), new Vector2(-4, -92));

            _meleeChoices = UiKit.Rect("melee stances", _sideBody).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 82), new Vector2(0, -123));
            var stances = _meleeChoices.gameObject.AddComponent<VerticalLayoutGroup>();
            stances.spacing = 5; stances.childControlWidth = stances.childControlHeight = true; stances.childForceExpandHeight = false;
            foreach (var (skill, stance) in new[] { (SkillIds.Attack, "Accurate"), (SkillIds.Strength, "Aggressive"), (SkillIds.Defense, "Defensive") })
            {
                var b = UiKit.Button(_meleeChoices, $"{stance}   ·   {Db.Skills[skill].Name} XP", () => ChooseStance(skill));
                b.Size(43);
                _stanceButtons[skill] = b;
            }

            var spells = UiKit.ScrollList(_sideBody, out var scroll, 4);
            _spellChoices = scroll.viewport.Anchor(Vector2.zero, Vector2.one, new Vector2(0, 82), new Vector2(0, -123));
            foreach (var spell in Db.SpellList)
            {
                var b = UiKit.Button(spells, spell.Name, () =>
                {
                    if (!_sim.Player.SelectSpell(spell.Id)) Game(_sim.Player.Message);
                    RefreshSide(false);
                }, null, 15);
                b.Size(66);
                var label = b.GetComponentInChildren<Text>();
                label.alignment = TextAnchor.MiddleLeft;
                label.rectTransform.Fill(5);
                _spellButtons.Add((spell, b, label));
            }

            _rangedDetails = UiKit.Rect("ranged equipment", _sideBody).Anchor(Vector2.zero, Vector2.one, new Vector2(4, 82), new Vector2(-4, -123));
            _rangedGear = UiKit.Label(_rangedDetails, "", 16, UiKit.TextCol, TextAnchor.UpperLeft);
            _rangedGear.rectTransform.Fill(4);

            var footer = UiKit.Panel(_sideBody, "combat readiness", UiKit.Bg, false).rectTransform;
            footer.Anchor(Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 74));
            _combatSummary = UiKit.Label(footer, "", 15, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            _combatSummary.rectTransform.Anchor(Vector2.up, Vector2.one, new Vector2(8, -29), new Vector2(-8, -3));
            _combatStatus = UiKit.Label(footer, "", 14);
            _combatStatus.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(8, 4), new Vector2(-8, -30));
        }

        void ChooseStyle(CombatStyle style)
        {
            _sim.Player.SelectCombatStyle(style);
            RefreshSide(false);
        }

        void ChooseStance(string skill)
        {
            _sim.Player.SelectMeleeTraining(skill);
            RefreshSide(false);
        }

        void RefreshCombatTab()
        {
            bool ready = GameRules.CombatReady(Db, H, out var style, out var spell, out var reason);
            string focus = GameRules.CombatXpSkill(H, style);
            string weapon = H.Gear.Def(Db, EquipSlot.Weapon)?.Name ?? "Unarmed";
            _autoStyle.image.color = H.SelectedStyle == null ? UiKit.PlayCol : UiKit.ButtonCol;
            foreach (var pair in _styleButtons) pair.Value.image.color = style == pair.Key ? UiKit.PlayCol : UiKit.ButtonCol;
            _defenseStyle.image.color = focus == SkillIds.Defense ? UiKit.PlayCol : UiKit.ButtonCol;
            _meleeChoices.gameObject.SetActive(style == CombatStyle.Melee);
            _spellChoices.gameObject.SetActive(style == CombatStyle.Magic);
            _rangedDetails.gameObject.SetActive(style == CombatStyle.Ranged);

            switch (style)
            {
                case CombatStyle.Melee:
                    _combatHeading.text = "Melee training";
                    foreach (var pair in _stanceButtons) pair.Value.image.color = focus == pair.Key ? UiKit.PlayCol : UiKit.ButtonCol;
                    break;
                case CombatStyle.Magic:
                    int level = H.Skills.Level(SkillIds.Magic);
                    _combatHeading.text = $"Spellbook   ·   Magic level {level}";
                    var provided = GameRules.ProvidedRunes(Db, H);
                    foreach (var entry in _spellButtons)
                    {
                        var s = entry.spell;
                        entry.button.interactable = s.Level <= level;
                        entry.button.image.color = s.Id == (H.AutoSpell ?? spell?.Id) ? UiKit.PlayCol : UiKit.ButtonCol;
                        var costs = s.Runes.Select(r => provided.Contains(r.Item) ? $"<color=#90d890>{Db.ItemName(r.Item)} (free)</color>"
                            : $"<color={(H.Inv.Has(r.Item, r.Qty) ? "#c8c0a8" : "#ffac88")}>{r.Qty} {Db.ItemName(r.Item)}</color>");
                        string tier = GameRules.SpellTier(s), perk = GameRules.SpellPerk(s);
                        string tierCol = tier == "Cantrip" ? "#a8a8a8" : tier == "Bolt" ? "#c0a0ff" : tier == "Blast" ? "#ff9a60" : "#60d8ff";
                        entry.label.text = $"<b>{s.Name}</b>  <color={tierCol}><size=12>{tier}</size></color>   ·   Lv {s.Level}" +
                            $"\n<size=13>Max hit {GameRules.MaxHit(Db, H, CombatStyle.Magic, s)}{(perk.Length > 0 ? $"   ·   <color=#e8d890>{perk}</color>" : "")}</size>" +
                            $"\n<size=13>{string.Join("   ", costs)}</size>";
                    }
                    break;
                case CombatStyle.Ranged:
                    _combatHeading.text = "Ranged equipment";
                    var ammo = H.Gear.Def(Db, EquipSlot.Ammo);
                    int recover = Mathf.RoundToInt(GameRules.AmmoRecoverChance(Db, H) * 100);
                    _rangedGear.text = $"Weapon   {weapon}\n\nAmmunition   {(ammo == null ? "None" : $"{ammo.Name} ×{H.Gear.AmmoQty:N0}")}" + (recover > GameRules.BaseArrowPickupPct ? $"\n\nQuiver recovers {recover}% of arrows" : $"\n\nYou pick up {recover}% of your arrows (a quiver catches more)");
                    break;
            }
            _combatSummary.text = $"Training {Db.Skills[focus].Name}" + (ready ? $"   ·   Max hit {GameRules.MaxHit(Db, H, style, spell)}" : "");
            _combatStatus.text = reason ?? (style == CombatStyle.Magic ? $"Casting {spell.Name}" : weapon);
            _combatStatus.color = ready ? UiKit.TextCol : new Color(1f, 0.67f, 0.52f);
        }
    }
}
