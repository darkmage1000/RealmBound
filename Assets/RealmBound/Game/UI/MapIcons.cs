using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>
    /// Procedural map icons (round badge + pictogram, drawn with signed-distance shapes) and the rules that pick
    /// one icon per location from what is actually there: bank, shops, stations, resource nodes, monsters.
    /// </summary>
    public static class MapIcons
    {
        public static readonly string[] Kinds =
        {
            "bank", "exchange", "shop", "armoury", "bowyer", "magicshop", "apothecary", "tackle", "seeds", "tailor", "inn", "town", "altar", "anvil", "range", "craft", "rune", "mining", "woodcutting", "fishing",
            "essence", "hunter", "farming", "agility", "thieving", "combat", "dungeon",
            "slaying", "construction", "summoning", "divination", "invention", "archaeology", "necromancy", "delving", "sailing",
        };

        public static string Label(string kind)
        {
            switch (kind)
            {
                case "bank": return "Bank";
                case "exchange": return "Tradehall";
                case "shop": return "General store";
                case "armoury": return "Armourer";
                case "bowyer": return "Bowyer";
                case "magicshop": return "Magic shop";
                case "apothecary": return "Apothecary";
                case "tackle": return "Tackle";
                case "seeds": return "Seeds";
                case "tailor": return "Tailor";
                case "inn": return "Inn";
                case "town": return "Town";
                case "altar": return "Prayer altar";
                case "anvil": return "Smithing";
                case "range": return "Cooking";
                case "craft": return "Crafting";
                case "rune": return "Rune altar";
                case "essence": return "Rune essence";
                case "mining": return "Mining";
                case "woodcutting": return "Trees";
                case "fishing": return "Fishing";
                case "hunter": return "Hunting";
                case "farming": return "Farming";
                case "agility": return "Agility";
                case "thieving": return "Thieving";
                case "combat": return "Monsters";
                case "dungeon": return "Dungeon";
                case "slaying": return "Slaying";
                case "construction": return "Building";
                case "summoning": return "Summoning";
                case "divination": return "Wisps";
                case "invention": return "Invention";
                case "archaeology": return "Digs";
                case "necromancy": return "Rituals";
                case "delving": return "Delving";
                case "sailing": return "Sailing";
            }
            return kind;
        }

        // ---------------- which icon a location gets ----------------
        static IEnumerable<RecipeDef> RuneBindings(ContentDb db, LocationDef l)
        {
            if (!db.RecipesUsing.TryGetValue("rune_essence", out var recipes)) yield break;
            foreach (var r in recipes)
                if (r.Skill == "runebinding" && l.Stations.Contains(r.Station)) yield return r;
        }

        // Use the recipes so prayer altars never appear as places to turn essence into runes.
        public static IEnumerable<string> MatchingRuneAltars(ContentDb db, LocationDef l, string query)
        {
            bool all = query == "altar" || query == "rune altar" || query == "runebinding";
            return RuneBindings(db, l)
                .Where(r => all || Pretty(r.Station).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    || r.Outputs.Any(o => (db.ItemName(o.Item) + "s").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
                .Select(r => Pretty(r.Station)).Distinct();
        }

        public static void SetLocationIcon(Image image, ContentDb db, LocationDef l, string kind)
        {
            image.sprite = Get(kind);
            image.preserveAspect = true;
            if (kind == "rune" || !RuneBindings(db, l).Any()) return;
            var badge = UiKit.Rect("rune altar", image.transform)
                .Anchor(new Vector2(-0.14f, 0.48f), new Vector2(0.48f, 1.1f)).gameObject.AddComponent<Image>();
            badge.sprite = Get("rune");
            badge.color = image.color;
            badge.raycastTarget = false;
            badge.preserveAspect = true;
        }

        public static string KindFor(ContentDb db, LocationDef l)
        {
            if (l.Bank) return "bank";
            if (l.Exchange) return "exchange";
            if (l.Kind == LocationKind.Dungeon) return "dungeon";
            if (l.Kind == LocationKind.Shop || (l.Kind == LocationKind.Social && !string.IsNullOrEmpty(l.Shop))) return ShopKindAt(db, l);   // an inn is known for its bar
            if (l.Kind == LocationKind.Town) return "town";
            if (l.Nodes.Any(n => db.Nodes.TryGetValue(n.Node, out var node) && node.Skill == "mining" && node.Products.Contains("rune_essence"))) return "essence";
            if (l.Nodes.Count == 0 && RuneBindings(db, l).Any()) return "rune";
            // stations that define a place
            if (l.Stations.Contains("sawmill") || l.Stations.Contains("build_site") || l.Id == GameRules.HouseLocation) return "construction";
            if (l.Stations.Contains("restoration_bench") || l.Stations.Contains("museum_display")) return "archaeology";
            if (l.Stations.Contains("obelisk") && l.Kind == LocationKind.Landmark) return "summoning";
            // a place is known for its main activity; side activities (digs, wisps, routes, voyages) only count when there is nothing else
            var side = new HashSet<string> { "archaeology", "divination", "delving", "sailing" };
            var valid = l.Nodes.Where(n => db.Nodes.ContainsKey(n.Node)).ToList();
            var main = valid.Where(n => !side.Contains(db.Nodes[n.Node].Skill)).ToList();
            if (main.Count == 0 && l.Monsters.Count > 0) valid = new List<NodePlacement>();
            else if (main.Count > 0) valid = main;
            if (valid.Count > 0)
            {
                var skill = valid.GroupBy(n => db.Nodes[n.Node].Skill)
                                   .OrderByDescending(g => g.Sum(n => Math.Max(1, n.Count))).First().Key;
                switch (skill)
                {
                    case "mining": return "mining";
                    case "woodcutting": return "woodcutting";
                    case "fishing": return "fishing";
                    case "hunter": return "hunter";
                    case "farming": return "farming";
                    case "agility": return "agility";
                    case "thieving": return "thieving";
                    case "divination": return "divination";
                    case "archaeology": return "archaeology";
                    case "delving": return "delving";
                    case "sailing": return "sailing";
                }
            }
            if (l.Monsters.Count > 0) return "combat";
            if (l.Stations.Contains("altar") || l.Stations.Contains("gilded_altar") || l.Stations.Contains("forsaken_altar")
                || l.Stations.Contains("ossuary_well") || l.Stations.Contains("funeral_pyre")) return "altar";
            if (l.Stations.Contains("anvil") || l.Stations.Contains("furnace") || l.Stations.Contains("bloomery") || l.Stations.Contains("cenotaph")) return "anvil";
            if (l.Stations.Contains("range")) return "range";
            if (l.Stations.Contains("tannery") || l.Stations.Contains("spinning_wheel")) return "craft";
            if (RuneBindings(db, l).Any()) return "rune";
            if (l.Stations.Contains("mill")) return "farming";
            if (l.Stations.Contains("workbench")) return "invention";
            if (l.Stations.Contains("ritual_circle")) return "necromancy";
            if (l.Stations.Contains("obelisk")) return "summoning";
            if (l.Stations.Contains("task_board")) return "slaying";
            if (!string.IsNullOrEmpty(l.Shop)) return ShopKindAt(db, l);
            return "town";
        }

        static readonly HashSet<string> ShopKinds = new HashSet<string> { "shop", "armoury", "bowyer", "magicshop", "apothecary", "tackle", "seeds", "tailor", "inn" };
        public static bool IsShop(string kind) => ShopKinds.Contains(kind);

        static string ShopKindAt(ContentDb db, LocationDef l) => !string.IsNullOrEmpty(l.Shop) && db.Shops.TryGetValue(l.Shop, out var s) ? ShopKind(db, s) : "shop";

        /// <summary>What sort of shop this is, from what it sells: half the stock or more of one kind names it, otherwise it's a general store.</summary>
        public static string ShopKind(ContentDb db, ShopDef s)
        {
            if (!string.IsNullOrEmpty(s.Icon) && ShopKinds.Contains(s.Icon)) return s.Icon;
            var votes = new Dictionary<string, int>();
            foreach (var st in s.Stock)
            {
                if (!db.Items.TryGetValue(st.Item, out var d)) continue;
                var k = StockKind(d);
                if (k != null) votes[k] = (votes.TryGetValue(k, out var v) ? v : 0) + 1;
            }
            if (votes.Count == 0) return "shop";
            var top = votes.OrderByDescending(kv => kv.Value).First();
            return top.Value * 2 >= s.Stock.Count ? top.Key : "shop";
        }

        static string StockKind(ItemDef d)
        {
            if (d.Category == "cosmetic") return "tailor";
            if (d.Category == "rune" || d.ProvidesRune != null) return "magicshop";
            if (d.Category == "seed") return "seeds";
            if (d.Category == "ammo" || d.AmmoClass != null || d.AmmoRecoverPct > 0 || d.Id == "bowstring") return "bowyer";
            switch (d.ToolType)
            {
                case "net": case "flyrod": case "pot": case "harpoon": case "boat": return "tackle";
            }
            if (d.ToolType != null) return "shop";   // pickaxes, hammers, knives: a general store's stock
            if (d.Heal > 0) return "inn";
            if (GameRules.IsPotion(d) || d.Category == "potion-ingredient" || d.Id == "vial_of_water") return "apothecary";
            if (d.Slot != EquipSlot.None)
            {
                if (d.WeaponStyle == CombatStyle.Magic || d.MagicBonus > Math.Max(d.AttackBonus, d.RangedBonus)) return "magicshop";
                if (d.WeaponStyle == CombatStyle.Ranged || d.RangedBonus > d.AttackBonus) return "bowyer";
                return "armoury";
            }
            return null;
        }

        /// <summary>Tooltip text: everything a player can do there.</summary>
        public static string Describe(ContentDb db, LocationDef l, Adventurer h, bool known)
        {
            if (!known)
            {
                var services = MatchingRuneAltars(db, l, "altar").ToList();
                if (KindFor(db, l) == "essence") services.Insert(0, "Rune essence");
                services.Insert(0, "<b>Unexplored</b>");
                services.Add("Click to walk there and find out.");
                return string.Join("\n", services);
            }
            var lines = new List<string> { $"<b>{l.Name}</b>" };
            if (l.Bank) lines.Add("Bank");
            if (l.Underground) lines.Add("Below ground: take the stairs down");
            if (l.Exchange) lines.Add("Tradehall (buy and sell with everyone)");
            if (!string.IsNullOrEmpty(l.Shop) && db.Shops.TryGetValue(l.Shop, out var shop)) lines.Add("Shop: " + shop.Name);
            if (l.Stations.Count > 0) lines.Add(string.Join(", ", l.Stations.Select(Pretty)));
            var nodes = l.Nodes.Where(n => db.Nodes.ContainsKey(n.Node)).Select(n => db.Nodes[n.Node]).GroupBy(n => n.Id).Select(g => g.First()).ToList();
            if (nodes.Count > 0) lines.Add(string.Join(", ", nodes.Select(n => $"{n.Name} ({Cap(n.Skill)} {n.Level})")));
            var mons = l.Monsters.Where(m => db.Monsters.ContainsKey(m.Monster)).Select(m => db.Monsters[m.Monster]).GroupBy(m => m.Id).Select(g => g.First()).ToList();
            if (mons.Count > 0) lines.Add("Monsters: " + string.Join(", ", mons.Select(m => $"{m.Name} ({m.Hitpoints} life points)")));
            if (l.DangerLevel > h.CombatLevel) lines.Add($"<color=#ff7060>Dangerous for you (danger {l.DangerLevel})</color>");
            if (!string.IsNullOrEmpty(l.RequiresQuest) && db.Quests.TryGetValue(l.RequiresQuest, out var q)) lines.Add($"<color=#ffb060>Requires quest: {q.Name}</color>");
            if (!string.IsNullOrEmpty(l.KeyItem)) lines.Add($"<color=#ffb060>Locked: needs a {db.ItemName(l.KeyItem)} (sold at the stairs)</color>");
            var starts = db.QuestList.Where(x => x.StartLocation == l.Id && (x.Repeatable || !h.QuestDone(x.Id))).ToList();
            if (starts.Count > 0) lines.Add("<color=#ffd040>" + string.Join("\n", starts.Select(x => (x.Repeatable ? "Contract: " : "Quest: ") + x.Name)) + "</color>");
            lines.Add("<color=#bbbbbb>Click to walk there</color>");
            return string.Join("\n", lines);
        }

        static string Pretty(string id) { var s = id.Replace('_', ' '); return char.ToUpper(s[0]) + s.Substring(1); }
        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        // ---------------- sprites ----------------
        static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
        const int Size = 64;

        public static Sprite Get(string kind)
        {
            if (_cache.TryGetValue(kind, out var s) && s != null) return s;
            var (badge, glyph) = Shape(kind);
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var cream = new Color(1f, 0.97f, 0.88f);
            var rim = new Color(0.08f, 0.06f, 0.04f);
            float px = 2f / Size;   // one pixel in unit space
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var p = new Vector2((x + 0.5f) / Size * 2 - 1, (y + 0.5f) / Size * 2 - 1);
                    float dOuter = p.magnitude - 0.96f, dBadge = p.magnitude - 0.84f;
                    float aOuter = Mathf.Clamp01(0.5f - dOuter / px), aBadge = Mathf.Clamp01(0.5f - dBadge / px);
                    float g = glyph(p * 1.15f) / 1.15f;
                    float aGlyph = Mathf.Clamp01(0.5f - g / px) * aBadge;
                    float shade = 1f - 0.18f * Mathf.Clamp01((-p.y + 0.2f));   // light from above
                    var c = Color.Lerp(rim, badge * shade, aBadge);
                    c = Color.Lerp(c, cream, aGlyph);
                    c.a = aOuter;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            s = Sprite.Create(t, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f));
            s.name = "mapicon_" + kind;
            _cache[kind] = s;
            return s;
        }

        // signed-distance helpers (unit space, y up; negative = inside)
        static float Circ(Vector2 p, float cx, float cy, float r) => (p - new Vector2(cx, cy)).magnitude - r;
        static float Ring(Vector2 p, float cx, float cy, float r, float w) => Mathf.Abs(Circ(p, cx, cy, r)) - w;
        static float Box(Vector2 p, float cx, float cy, float hx, float hy, float round = 0.03f)
        {
            var d = new Vector2(Mathf.Abs(p.x - cx) - hx + round, Mathf.Abs(p.y - cy) - hy + round);
            return new Vector2(Mathf.Max(d.x, 0), Mathf.Max(d.y, 0)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0) - round;
        }
        static float Seg(Vector2 p, float ax, float ay, float bx, float by, float r)
        {
            Vector2 a = new Vector2(ax, ay), ba = new Vector2(bx, by) - a, pa = p - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - r;
        }
        static float Ell(Vector2 p, float cx, float cy, float rx, float ry)
        {
            var q = new Vector2((p.x - cx) / rx, (p.y - cy) / ry);
            return (q.magnitude - 1) * Mathf.Min(rx, ry);
        }
        static float Poly(Vector2 p, params float[] xy)
        {
            int n = xy.Length / 2;
            Vector2 V(int i) => new Vector2(xy[2 * i], xy[2 * i + 1]);
            float d = Vector2.Dot(p - V(0), p - V(0)), s = 1;
            for (int i = 0, j = n - 1; i < n; j = i, i++)
            {
                Vector2 e = V(j) - V(i), w = p - V(i);
                var b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= V(i).y, c2 = p.y < V(j).y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }
        static Vector2 Rot(Vector2 p, float deg) { float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r); return new Vector2(c * p.x - s * p.y, s * p.x + c * p.y); }
        static float U(params float[] d) => d.Min();
        static float Cut(float a, float b) => Mathf.Max(a, -b);

        static (Color badge, Func<Vector2, float> glyph) Shape(string kind)
        {
            Color H(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.gray;
            switch (kind)
            {
                case "bank":   // stacked coins
                    return (H("#c9961a"), p => U(Box(p, 0, -0.36f, 0.4f, 0.1f, 0.08f), Box(p, 0.04f, -0.1f, 0.4f, 0.1f, 0.08f), Box(p, -0.03f, 0.16f, 0.4f, 0.1f, 0.08f), Box(p, 0.02f, 0.42f, 0.4f, 0.1f, 0.08f)));
                case "exchange":   // scales
                    return (H("#8a6a1e"), p => U(Seg(p, 0, -0.45f, 0, 0.45f, 0.06f), Seg(p, -0.5f, 0.32f, 0.5f, 0.32f, 0.05f), Box(p, 0, -0.5f, 0.28f, 0.06f),
                        Seg(p, -0.48f, 0.32f, -0.62f, -0.02f, 0.03f), Seg(p, -0.48f, 0.32f, -0.3f, -0.02f, 0.03f), Cut(Ell(p, -0.46f, -0.04f, 0.2f, 0.12f), Box(p, -0.46f, 0.1f, 0.3f, 0.12f, 0)),
                        Seg(p, 0.48f, 0.32f, 0.3f, -0.02f, 0.03f), Seg(p, 0.48f, 0.32f, 0.62f, -0.02f, 0.03f), Cut(Ell(p, 0.46f, -0.04f, 0.2f, 0.12f), Box(p, 0.46f, 0.1f, 0.3f, 0.12f, 0))));
                case "shop":   // bag with handle
                    return (H("#c06a28"), p => U(Box(p, 0, -0.14f, 0.42f, 0.36f, 0.1f), Cut(Ring(p, 0, 0.24f, 0.2f, 0.06f), Box(p, 0, 0.05f, 0.5f, 0.15f, 0))));
                case "armoury":   // a heater shield with a sword through it
                    return (H("#4e6280"), p => U(Cut(Poly(p, -0.42f, 0.42f, 0.42f, 0.42f, 0.42f, -0.02f, 0f, -0.56f, -0.42f, -0.02f), Box(p, 0, 0, 0.07f, 0.7f, 0)),
                        Seg(p, 0, 0.62f, 0, -0.66f, 0.035f), Seg(p, -0.16f, 0.5f, 0.16f, 0.5f, 0.04f)));
                case "bowyer":   // a drawn bow with its arrow
                    return (H("#6a7a26"), p => U(Cut(Ring(p, 0.35f, 0, 0.62f, 0.06f), Box(p, 0.8f, 0, 0.55f, 1f, 0)), Seg(p, 0.25f, 0.6f, 0.25f, -0.6f, 0.025f),
                        Seg(p, 0.3f, 0, -0.5f, 0, 0.04f), Poly(p, -0.66f, 0, -0.46f, 0.12f, -0.46f, -0.12f), Seg(p, 0.3f, 0, 0.42f, 0.1f, 0.03f), Seg(p, 0.3f, 0, 0.42f, -0.1f, 0.03f)));
                case "magicshop":   // a wizard's hat with a star
                    return (H("#8a3fb0"), p => Cut(U(Poly(p, -0.36f, -0.24f, 0.36f, -0.24f, 0.12f, 0.62f), Ell(p, 0, -0.3f, 0.6f, 0.12f)),
                        Poly(p, -0.02f, 0.2f, 0.03f, 0.06f, 0.17f, 0.04f, 0.06f, -0.04f, 0.1f, -0.18f, -0.02f, -0.09f, -0.14f, -0.18f, -0.1f, -0.04f, -0.21f, 0.04f, -0.07f, 0.06f)));
                case "apothecary":   // a round flask
                    return (H("#24906a"), p => Cut(U(Circ(p, 0, -0.2f, 0.38f), Box(p, 0, 0.26f, 0.12f, 0.24f, 0.02f), Box(p, 0, 0.5f, 0.19f, 0.06f, 0.03f)),
                        U(Circ(p, -0.12f, -0.12f, 0.07f), Circ(p, 0.1f, -0.3f, 0.09f))));
                case "tackle":   // a fish hook
                    return (H("#1f86a8"), p => U(Seg(p, 0.16f, 0.48f, 0.16f, -0.16f, 0.06f), Ring(p, 0.16f, 0.58f, 0.08f, 0.035f),
                        Cut(Ring(p, -0.06f, -0.16f, 0.22f, 0.06f), Box(p, -0.06f, 0.1f, 0.35f, 0.26f, 0)), Poly(p, -0.34f, -0.16f, -0.34f, 0.16f, -0.18f, -0.02f)));
                case "seeds":   // three seeds
                    return (H("#a0862a"), p => U(Ell(Rot(p - new Vector2(-0.24f, -0.16f), 30), 0, 0, 0.16f, 0.27f), Ell(Rot(p - new Vector2(0.24f, -0.16f), -30), 0, 0, 0.16f, 0.27f),
                        Ell(p, 0, 0.26f, 0.16f, 0.27f)));
                case "tailor":   // a tunic
                    return (H("#b8406e"), p => Cut(Poly(p, -0.2f, 0.5f, 0.2f, 0.5f, 0.56f, 0.24f, 0.42f, 0.06f, 0.28f, 0.16f, 0.28f, -0.56f, -0.28f, -0.56f, -0.28f, 0.16f, -0.42f, 0.06f, -0.56f, 0.24f),
                        Circ(p, 0, 0.54f, 0.14f)));
                case "inn":   // a tankard with a head of foam
                    return (H("#b0742a"), p => U(Box(p, -0.08f, -0.14f, 0.3f, 0.38f, 0.05f), Cut(Ring(p, 0.24f, -0.1f, 0.2f, 0.06f), Box(p, 0.04f, -0.1f, 0.2f, 0.4f, 0)),
                        Circ(p, -0.26f, 0.3f, 0.13f), Circ(p, -0.04f, 0.34f, 0.14f), Circ(p, 0.16f, 0.29f, 0.12f)));
                case "town":   // house
                    return (H("#8a6e52"), p => Cut(U(Box(p, 0, -0.22f, 0.36f, 0.3f, 0.02f), Poly(p, -0.55f, 0.06f, 0.55f, 0.06f, 0, 0.55f)), Box(p, 0, -0.34f, 0.1f, 0.18f, 0.02f)));
                case "altar":   // cross on a block
                    return (H("#7a5fc0"), p => U(Box(p, 0, -0.44f, 0.42f, 0.1f), Seg(p, 0, -0.3f, 0, 0.55f, 0.08f), Seg(p, -0.28f, 0.26f, 0.28f, 0.26f, 0.08f)));
                case "anvil":
                    return (H("#5c6470"), p => U(Box(p, 0.08f, 0.2f, 0.42f, 0.11f), Poly(p, -0.34f, 0.31f, -0.34f, 0.09f, -0.66f, 0.26f), Box(p, 0.08f, -0.08f, 0.16f, 0.18f, 0.01f), Box(p, 0.08f, -0.36f, 0.36f, 0.09f)));
                case "range":   // flame
                    return (H("#c94a1e"), p => Cut(U(Circ(p, 0, -0.18f, 0.34f), Poly(p, -0.32f, -0.08f, 0.32f, -0.08f, 0.06f, 0.6f)), U(Circ(p, 0, -0.26f, 0.14f), Poly(p, -0.13f, -0.22f, 0.13f, -0.22f, 0.02f, 0.08f))));
                case "craft":   // spinning wheel
                    return (H("#9a6634"), p => U(Ring(p, 0, 0, 0.44f, 0.06f), Circ(p, 0, 0, 0.1f), Seg(p, -0.44f, 0, 0.44f, 0, 0.04f), Seg(p, 0, -0.44f, 0, 0.44f, 0.04f),
                        Seg(p, -0.31f, -0.31f, 0.31f, 0.31f, 0.04f), Seg(p, -0.31f, 0.31f, 0.31f, -0.31f, 0.04f)));
                case "rune":   // rune stone
                    return (H("#3f5fc8"), p => Cut(Poly(p, 0, 0.58f, 0.4f, 0, 0, -0.58f, -0.4f, 0), U(Seg(p, 0, 0.28f, 0, -0.28f, 0.05f), Seg(p, 0, 0.05f, 0.16f, 0.2f, 0.05f))));
                case "essence":   // two crystal spires, visible at minimap scale
                    return (H("#8751a8"), p => U(
                        Poly(p, -0.30f, -0.50f, -0.44f, 0.14f, -0.22f, 0.60f, 0.01f, 0.20f, -0.06f, -0.50f),
                        Poly(p, 0.04f, -0.50f, 0.12f, 0.03f, 0.44f, 0.30f, 0.48f, -0.06f, 0.24f, -0.50f)));
                case "mining":   // pickaxe
                    return (H("#7d5e44"), p0 =>
                    {
                        var p = Rot(p0, -40);
                        float head = Mathf.Max(Ring(p, 0, -0.55f, 0.95f, 0.08f), Box(p, 0, 0.42f, 0.62f, 0.2f, 0));
                        return U(head, Seg(p, 0, 0.36f, 0, -0.6f, 0.07f));
                    });
                case "woodcutting":   // tree
                    return (H("#2f7f34"), p => U(Poly(p, -0.46f, -0.12f, 0.46f, -0.12f, 0, 0.6f), Poly(p, -0.36f, 0.16f, 0.36f, 0.16f, 0, 0.5f), Box(p, 0, -0.36f, 0.1f, 0.24f, 0.02f)));
                case "fishing":
                    return (H("#2770b0"), p => Cut(U(Ell(p, -0.1f, 0, 0.4f, 0.24f), Poly(p, 0.2f, 0, 0.6f, 0.26f, 0.6f, -0.26f)), Circ(p, -0.3f, 0.06f, 0.06f)));
                case "hunter":   // paw print
                    return (H("#8c5a2e"), p => U(Ell(p, 0, -0.22f, 0.28f, 0.22f), Circ(p, -0.36f, 0.1f, 0.12f), Circ(p, -0.13f, 0.32f, 0.12f), Circ(p, 0.13f, 0.32f, 0.12f), Circ(p, 0.36f, 0.1f, 0.12f)));
                case "farming":   // sprout
                    return (H("#5c9a2c"), p => U(Seg(p, 0, -0.46f, 0, 0.2f, 0.06f), Ell(Rot(p - new Vector2(-0.22f, 0.22f), -25), 0, 0, 0.26f, 0.12f), Ell(Rot(p - new Vector2(0.22f, 0.34f), 25), 0, 0, 0.26f, 0.12f), Box(p, 0, -0.5f, 0.42f, 0.06f)));
                case "agility":   // running chevrons
                    return (H("#24928a"), p => U(Seg(p, -0.48f, 0.36f, -0.12f, 0, 0.08f), Seg(p, -0.12f, 0, -0.48f, -0.36f, 0.08f), Seg(p, -0.02f, 0.36f, 0.34f, 0, 0.08f), Seg(p, 0.34f, 0, -0.02f, -0.36f, 0.08f)));
                case "thieving":   // domino mask
                    return (H("#54407a"), p => Cut(U(Ell(p, 0, 0.04f, 0.56f, 0.26f), Seg(p, -0.5f, 0.1f, -0.66f, 0.2f, 0.04f), Seg(p, 0.5f, 0.1f, 0.66f, 0.2f, 0.04f)), U(Ell(p, -0.22f, 0.06f, 0.13f, 0.09f), Ell(p, 0.22f, 0.06f, 0.13f, 0.09f))));
                case "combat":   // sword
                    return (H("#b8322a"), p0 =>
                    {
                        var p = Rot(p0, 45);
                        return U(Seg(p, 0, -0.18f, 0, 0.52f, 0.08f), Poly(p, -0.08f, 0.5f, 0.08f, 0.5f, 0, 0.66f), Seg(p, -0.26f, -0.2f, 0.26f, -0.2f, 0.06f), Seg(p, 0, -0.2f, 0, -0.5f, 0.05f), Circ(p, 0, -0.56f, 0.08f));
                    });
                case "slaying":   // target
                    return (H("#8a1e1e"), p => U(Ring(p, 0, 0, 0.48f, 0.07f), Ring(p, 0, 0, 0.26f, 0.07f), Circ(p, 0, 0, 0.09f), Seg(p, -0.62f, 0.62f, -0.05f, 0.05f, 0.05f)));
                case "construction":   // hammer
                    return (H("#8a6a3a"), p0 =>
                    {
                        var p = Rot(p0, -35);
                        return U(Seg(p, 0, -0.55f, 0, 0.25f, 0.07f), Box(p, 0, 0.36f, 0.34f, 0.13f, 0.03f));
                    });
                case "summoning":   // crescent moon and star
                    return (H("#1f8a80"), p => U(Cut(Circ(p, -0.05f, 0, 0.45f), Circ(p, 0.15f, 0.1f, 0.38f)), Poly(p, 0.32f, 0.1f, 0.38f, 0.26f, 0.44f, 0.1f, 0.38f, -0.06f)));
                case "divination":   // wisp with a tail
                    return (H("#7a5ab0"), p => U(Circ(p, 0.08f, 0.12f, 0.26f), Seg(p, -0.1f, -0.05f, -0.4f, -0.4f, 0.07f), Circ(p, -0.42f, 0.32f, 0.08f), Circ(p, 0.42f, -0.28f, 0.06f)));
                case "invention":   // gear
                    return (H("#a07820"), p =>
                    {
                        float ang = Mathf.Atan2(p.y, p.x), rad = p.magnitude;
                        float teeth = rad - (0.38f + 0.1f * Mathf.Clamp(Mathf.Sin(ang * 8) * 3, -1, 1));
                        return Cut(teeth, Circ(p, 0, 0, 0.15f));
                    });
                case "archaeology":   // trowel
                    return (H("#8a6a40"), p0 =>
                    {
                        var p = Rot(p0, 40);
                        return U(Poly(p, -0.22f, 0.0f, 0.22f, 0.0f, 0, 0.6f), Seg(p, 0, -0.02f, 0, -0.55f, 0.07f));
                    });
                case "necromancy":   // ghost
                    return (H("#4a3a6a"), p => Cut(U(Circ(p, 0, 0.15f, 0.36f), Box(p, 0, -0.18f, 0.36f, 0.3f, 0),
                        Circ(p, -0.24f, -0.48f, 0.12f), Circ(p, 0, -0.48f, 0.12f), Circ(p, 0.24f, -0.48f, 0.12f)), U(Circ(p, -0.13f, 0.18f, 0.08f), Circ(p, 0.13f, 0.18f, 0.08f))));
                case "delving":   // ladder
                    return (H("#5a4a3a"), p => U(Seg(p, -0.25f, -0.55f, -0.25f, 0.55f, 0.06f), Seg(p, 0.25f, -0.55f, 0.25f, 0.55f, 0.06f),
                        Seg(p, -0.25f, -0.3f, 0.25f, -0.3f, 0.05f), Seg(p, -0.25f, 0.05f, 0.25f, 0.05f, 0.05f), Seg(p, -0.25f, 0.4f, 0.25f, 0.4f, 0.05f)));
                case "sailing":   // anchor
                    return (H("#2a5a8a"), p => U(Seg(p, 0, -0.5f, 0, 0.42f, 0.06f), Ring(p, 0, 0.5f, 0.1f, 0.05f), Seg(p, -0.25f, 0.25f, 0.25f, 0.25f, 0.05f),
                        Cut(Ring(p, 0, -0.1f, 0.42f, 0.06f), Box(p, 0, 0.25f, 0.6f, 0.35f, 0))));
                case "dungeon":   // skull
                    return (H("#3c3c44"), p => Cut(U(Circ(p, 0, 0.1f, 0.4f), Box(p, 0, -0.3f, 0.22f, 0.14f, 0.04f)), U(Circ(p, -0.15f, 0.08f, 0.11f), Circ(p, 0.15f, 0.08f, 0.11f), Poly(p, -0.05f, -0.1f, 0.05f, -0.1f, 0, 0.0f), Box(p, -0.08f, -0.38f, 0.025f, 0.08f, 0), Box(p, 0.08f, -0.38f, 0.025f, 0.08f, 0))));
            }
            return (Color.gray, p => Circ(p, 0, 0, 0.2f));
        }
    }
}
