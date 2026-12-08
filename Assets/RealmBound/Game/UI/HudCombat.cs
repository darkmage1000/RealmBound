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
            if (_combatShortcut == null) return;
            // in a fight the tab says so, in red: one tap shows how it's going
            bool fighting = H.Action.Kind == ActionKind.Fight;
            _combatShortcut.text = "Combat";
            _combatShortcut.color = fighting ? new Color(1f, 0.55f, 0.45f) : UiKit.TextCol;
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

            _meleeChoices = UiKit.Rect("melee stances", _sideBody).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 150), new Vector2(0, -123));
            var stances = _meleeChoices.gameObject.AddComponent<VerticalLayoutGroup>();
            stances.spacing = 5; stances.childControlWidth = stances.childControlHeight = true; stances.childForceExpandHeight = false;
            foreach (var (skill, stance) in new[] { (SkillIds.Attack, "Accurate"), (SkillIds.Strength, "Aggressive"), (SkillIds.Defense, "Defensive") })
            {
                var b = UiKit.Button(_meleeChoices, $"{stance}   ·   {Db.Skills[skill].Name} XP", () => ChooseStance(skill));
                b.Size(43);
                _stanceButtons[skill] = b;
            }

            var spells = UiKit.ScrollList(_sideBody, out var scroll, 4);
            _spellChoices = scroll.viewport.Anchor(Vector2.zero, Vector2.one, new Vector2(0, 150), new Vector2(0, -123));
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

            _rangedDetails = UiKit.Rect("ranged equipment", _sideBody).Anchor(Vector2.zero, Vector2.one, new Vector2(4, 150), new Vector2(-4, -123));
            _rangedGear = UiKit.Label(_rangedDetails, "", 16, UiKit.TextCol, TextAnchor.UpperLeft);
            _rangedGear.rectTransform.Fill(4);

            var footer = UiKit.Panel(_sideBody, "combat readiness", UiKit.Bg, false).rectTransform;
            footer.Anchor(Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 144));
            _combatSummary = UiKit.Label(footer, "", 15, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            _combatSummary.rectTransform.Anchor(Vector2.up, Vector2.one, new Vector2(8, -26), new Vector2(-8, -3));
            _combatStatus = UiKit.Label(footer, "", 14, UiKit.TextCol, TextAnchor.UpperLeft);
            _combatStatus.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(8, 4), new Vector2(-8, -27));
            _combatStatus.verticalOverflow = VerticalWrapMode.Truncate;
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
            _combatSummary.text = $"Combat {H.CombatLevel}   ·   Training {Db.Skills[focus].Name}";
            _combatStatus.text = CombatReport(ready, style, spell, reason, weapon);
        }

        /// <summary>
        /// What you'd want to know mid-fight: your hit, speed, life and food, then how you match up against what you're
        /// fighting (or, out of a fight, the monsters here): how often you hit, how hard it hits back, how long a kill takes.
        /// Same sums the game fights by.
        /// </summary>
        string CombatReport(bool ready, CombatStyle style, SpellDef spell, string reason, string weapon)
        {
            var sb = new System.Text.StringBuilder();
            int speed = style == CombatStyle.Magic && spell != null ? spell.Speed : H.Gear.Def(Db, EquipSlot.Weapon)?.AttackSpeed ?? 4;
            if (ready) sb.Append($"Max hit <b>{GameRules.MaxHit(Db, H, style, spell)}</b>  ·  every {speed * 0.6f:0.0}s  ·  {(style == CombatStyle.Magic && spell != null ? spell.Name : weapon)}\n");
            else sb.Append($"<color=#ffac88>{reason}</color>\n");
            int food = GameRules.FoodCount(Db, H.Inv);
            int heal = H.Inv.Slots.Sum(sl => (Db.Item(sl.Id)?.Heal ?? 0) * sl.Qty);
            string hpCol = H.Hitpoints * 3 < H.MaxHp ? "#ff8070" : "#c8c0a8";
            sb.Append($"Life <color={hpCol}><b>{H.Hitpoints}/{H.MaxHp}</b></color>  ·  Food {(food > 0 ? $"{food} (heals {heal})" : "<color=#ffac88>none</color>")}\n");
            // the monster you're on, else what lives here
            MonsterDef foe = null;
            if (H.Action.Kind == ActionKind.Fight && H.Action.Target != null) Db.Monsters.TryGetValue(H.Action.Target, out foe);
            if (foe != null)
            {
                sb.Append($"<color=#{UiKit.Hex(UiKit.Gold)}>vs {foe.Name}</color> (lvl {ContentDb.CombatLevelOf(foe)})  {Mathf.Max(0, H.Action.MonsterHp)}/{foe.Hitpoints} life\n");
                sb.Append(Matchup(foe, style, spell, speed));
            }
            else if (Db.Locations.TryGetValue(H.Location ?? "", out var loc) && loc.Monsters.Count > 0)
            {
                var here = loc.Monsters.Select(m => Db.Monsters.TryGetValue(m.Monster, out var md) ? md : null).Where(m => m != null).Distinct().Take(3).ToList();
                foreach (var m in here) sb.Append($"<color=#{UiKit.Hex(UiKit.Gold)}>{m.Name}</color> (lvl {ContentDb.CombatLevelOf(m)}): {Verdict(m)}\n");
            }
            else sb.Append($"<color=#{UiKit.Hex(UiKit.Dim)}>No monsters here. Out of a fight this shows how you'd do against the ones nearby.</color>");
            return sb.ToString().TrimEnd('\n');
        }

        string Matchup(MonsterDef m, CombatStyle style, SpellDef spell, int speed)
        {
            float you = GameRules.HitChance(GameRules.AttackRoll(Db, H, style, spell), GameRules.MonsterDefenseRoll(m, style));
            float it = GameRules.HitChance(GameRules.MonsterAttackRoll(m), GameRules.DefenseRoll(Db, H, m.AttackStyle));
            GameRules.EstimateFight(Db, H, m, out float ticks, out float dmg);
            return $"You hit {you * 100:0}%  ·  it hits {it * 100:0}% for up to {m.MaxHit} ({m.AttackStyle.ToString().ToLower()})\n" +
                   $"~{ticks * 0.6f:0}s a kill, costing you ~{dmg:0} life";
        }

        /// <summary>One line on how a fight with this monster would go: kill time, life lost, and whether that's wise.</summary>
        string Verdict(MonsterDef m)
        {
            GameRules.EstimateFight(Db, H, m, out float ticks, out float dmg);
            string how = dmg > H.MaxHp ? "<color=#ff8070>too strong</color>" : dmg > H.MaxHp * 0.4f ? "<color=#ffc070>risky</color>" : "<color=#90e890>fine</color>";
            return $"{how}, ~{ticks * 0.6f:0}s a kill, ~{dmg:0} life";
        }
    }
}
