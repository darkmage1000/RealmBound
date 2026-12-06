using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.App;
using RealmBound.Game.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>
    /// The spellbook: magic outside combat. Teleports take you to a town at once; alchemy turns something in your pack
    /// into coins; superheating smelts ore in your hands; Bones to Loaves feeds you. Combat spells stay on the Combat tab.
    /// Every cast goes through the simulation (runes used, Magic trained, the same rules the AI casts by).
    /// </summary>
    public partial class Hud
    {
        string _alchSpell;   // the alchemy spell picked: the tab lists what it can turn into coins

        void BuildSpellsShortcut(RectTransform statusPanel)
        {
            var b = UiKit.Button(statusPanel, "Spells", OpenSpells, new Color(0.2f, 0.17f, 0.3f), 16);
            b.GetComponent<RectTransform>().Place(Vector2.zero, Vector2.up, new Vector2(266, -5), new Vector2(114, 36));
        }

        void OpenSpells()
        {
            CloseContextMenu();
            _tab = "spells"; ShowHudPart("side");
            RefreshSide(true);
        }

        static readonly Color SpellOff = new Color(0.16f, 0.14f, 0.2f, 0.95f), SpellLocked = new Color(0.09f, 0.08f, 0.09f, 0.9f);

        string Runes(SpellDef s) => string.Join(", ", s.Runes.Select(r => $"{r.Qty} {Db.ItemName(r.Item).Replace(" rune", "")}"));

        void SpellsTab()
        {
            var list = UiKit.ScrollList(_sideBody, out _);
            list.parent.GetComponent<RectTransform>().Fill();
            int magic = H.Skills.Level(SkillIds.Magic);
            UiKit.Label(list, $"Spellbook   <color=#bbbbbb><size=13>Magic {magic}</size></color>", 20, UiKit.Gold, TextAnchor.MiddleLeft, FontStyle.Bold).Size(30);

            // ---- teleports ----
            UiKit.Label(list, "Teleports", 15, UiKit.Gold).Size(22);
            foreach (var s in Db.UtilityList.Where(x => x.Kind == "teleport"))
            {
                var sp = s;
                bool can = magic >= s.Level, runes = GameRules.HasRunesFor(Db, H, s, 1);
                string tail = !can ? $"<color=#d06050>level {s.Level}</color>" : runes ? "<color=#60d060>ready</color>" : "<color=#bbbbbb>need runes</color>";
                var b = UiKit.Button(list, $"{s.Name}   {tail}", () => CastTeleport(sp), can ? SpellOff : SpellLocked, 14);
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                b.Size(32);
                b.gameObject.AddComponent<UiHover>().Tip = () => $"<b>{sp.Name}</b> (Magic {sp.Level})\n{sp.Description}\nRunes: {Runes(sp)}\n{sp.Xp} Magic xp";
            }

            // ---- alchemy ----
            UiKit.Label(list, "Alchemy", 15, UiKit.Gold).Size(22);
            var row = UiKit.Row(list, 32);
            foreach (var s in Db.UtilityList.Where(x => x.Kind == "alchemy"))
            {
                var sp = s;
                bool can = magic >= s.Level;
                var b = UiKit.Button(row.transform, $"{s.Name}{(can ? "" : $" ({s.Level})")}", () => { if (magic < sp.Level) { Game($"You need level {sp.Level} Magic for {sp.Name}."); return; } _alchSpell = _alchSpell == sp.Id ? null : sp.Id; RefreshSide(true); },
                    _alchSpell == s.Id ? UiKit.PlayCol : can ? SpellOff : SpellLocked, 14);
                b.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                b.gameObject.AddComponent<UiHover>().Tip = () => $"<b>{sp.Name}</b> (Magic {sp.Level})\n{sp.Description}\nPays {sp.Percent}% of an item's value\nRunes: {Runes(sp)}\n{sp.Xp} Magic xp";
            }
            if (_alchSpell != null && Db.UtilitySpells.TryGetValue(_alchSpell, out var alch))
            {
                int casts = GameRules.CastsAffordable(Db, H, alch);
                var items = H.Inv.Slots.Where(x => x != null && GameRules.AlchemyCoins(Db, alch, x.Id) > 0).GroupBy(x => x.Id)
                    .Select(g => (id: g.Key, qty: g.Sum(x => x.Qty))).OrderByDescending(x => GameRules.AlchemyCoins(Db, alch, x.id)).ToList();
                UiKit.Label(list, casts <= 0 ? $"<color=#d06050>You need {Runes(alch)} to cast it.</color>" : items.Count == 0 ? "Nothing in your pack can be turned into coins." : $"Runes for {casts} casts. Tap an item:", 13, UiKit.Dim).Size(20);
                foreach (var it in items)
                {
                    var item = it;
                    int coins = GameRules.AlchemyCoins(Db, alch, it.id);
                    var r = UiKit.Row(list, 30);
                    var one = UiKit.Button(r.transform, $"{Db.ItemName(it.id)}{(it.qty > 1 ? $" x{it.qty}" : "")}  <color=#ffd060>{coins:N0} coins</color>", () => CastAlchemy(alch, item.id, 1), new Color(0.14f, 0.12f, 0.1f, 0.95f), 13);
                    one.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                    one.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    if (it.qty > 1)
                    {
                        var all = UiKit.Button(r.transform, "All", () => CastAlchemy(alch, item.id, item.qty), null, 13);
                        all.gameObject.AddComponent<LayoutElement>().preferredWidth = 48;
                    }
                }
            }

            // ---- magic recipes: superheating, Bones to Loaves ----
            UiKit.Label(list, "Enchantments", 15, UiKit.Gold).Size(22);
            foreach (var rc in Db.Recipes.Values.Where(r => r.Skill == SkillIds.Magic && r.Station == "none").OrderBy(r => r.Level).ThenBy(r => r.Level2))
            {
                var recipe = rc;
                bool meets = GameRules.MeetsRecipe(H, rc);
                int n = GameRules.MaxCraftable(H, rc, H.Inv);
                if (rc.Id.StartsWith("superheat_") && !meets && rc.Level2 > H.Skills.Level(rc.Skill2) + 10) continue;   // only the bars you could soon make
                string tail = !meets ? $"<color=#d06050>Magic {rc.Level}{(rc.Skill2 != null ? $", {Db.Skills[rc.Skill2].Name} {rc.Level2}" : "")}</color>" : n > 0 ? $"<color=#60d060>x{n}</color>" : "<color=#bbbbbb>need items</color>";
                var b = UiKit.Button(list, $"{rc.Name}   {tail}", () =>
                {
                    if (_sim.Player.StartCraft(recipe.Id, 0, H.Location)) Game($"You cast {recipe.Name}."); else Game(_sim.Player.Message);
                }, meets ? SpellOff : SpellLocked, 14);
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                b.Size(30);
                b.gameObject.AddComponent<UiHover>().Tip = () => $"<b>{recipe.Name}</b>\nUses: " + string.Join(", ", recipe.Inputs.Select(i => $"{i.Qty} {Db.ItemName(i.Item)}")) +
                    "\nMakes: " + string.Join(", ", recipe.Outputs.Select(o => $"{o.Qty} {Db.ItemName(o.Item)}")) + $"\n{recipe.Xp} Magic xp" + (recipe.Skill2 != null ? $", {recipe.Xp2} {Db.Skills[recipe.Skill2].Name} xp" : "");
            }
            UiKit.Label(list, "Combat spells are on the Combat tab (choose Magic).", 12, UiKit.Dim).Size(20);
        }

        void CastTeleport(SpellDef s)
        {
            if (!_sim.Player.Cast(s.Id)) { Game(_sim.Player.Message); return; }
            Sfx.Play("pm", 0.8f);
            CloseAllWindows();
            _player.WarpTo(GameApp.I.Layout.Center(s.Destination));
            Game(_sim.Player.Message);
            RefreshSide(true);
        }

        void CastAlchemy(SpellDef s, string item, int count)
        {
            if (!_sim.Player.Cast(s.Id, item, count)) { Game(_sim.Player.Message); return; }
            Sfx.Play("click", 0.6f);
            Game(_sim.Player.Message);
        }
    }
}
