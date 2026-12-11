using System;
using System.Linq;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Game.Render;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>
    /// The adventurer card you get by tapping someone: who they are and where, a row of headline numbers, their skills
    /// as a coloured grid, what they wear, and their latest milestones. The actions sit in a bar along the bottom.
    /// </summary>
    public partial class Hud
    {
        static readonly Color CardCol = new Color(0.13f, 0.105f, 0.08f, 0.96f);
        static readonly Color CellCol = new Color(0.17f, 0.14f, 0.105f, 0.95f);

        public void OpenInspect(int id)
        {
            if (!_sim.ById.TryGetValue(id, out var a)) return;
            OpenWindow("Adventurer", new Vector2(640, 640), body =>
            {
                // ---- who, where, and how they feel about you ----
                var head = UiKit.Panel(body, "who", CardCol, false).rectTransform;
                head.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -78), Vector2.zero);
                var name = UiKit.Label(head, a.Name, 22, UiKit.Gold, TextAnchor.UpperLeft, FontStyle.Bold);
                name.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(14, 0), new Vector2(-150, -8));
                var tags = new System.Collections.Generic.List<string>();
                var clan = _sim.Groups.ClanOf(a);
                if (clan != null) tags.Add($"<color=#{UiKit.Hex(UiKit.Gold)}>{clan.Name}</color>");
                if (a.Ironman) tags.Add("<color=#c8c8c8>Ironman</color>");
                string status = a.Online
                    ? $"<color=#70d070>●</color> Online in World {a.World} · {Db.LocName(a.Location)}"
                    : $"<color=#d06050>●</color> Offline · last seen {Simulation.Duration(_sim.Tick - a.LastLogoutTick)} ago";
                string doing = a.Online ? Capital(DescribeAct(a)) : null;
                var info = UiKit.Label(head, (tags.Count > 0 ? string.Join("  ·  ", tags) + "\n" : "") + status + (doing != null ? $"\n<color=#{UiKit.Hex(UiKit.Dim)}>{doing}</color>" : ""), 14, UiKit.TextCol, TextAnchor.LowerLeft);
                info.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(14, 8), new Vector2(-150, -34));

                var rel = a.Rel(H.Id);
                var (relText, relCol) = rel.Friend ? ("Friend", new Color(0.22f, 0.4f, 0.22f))
                    : rel.Affinity > 0.2f ? ("Friendly", new Color(0.2f, 0.32f, 0.22f))
                    : rel.Affinity < -0.2f ? ("Dislikes you", new Color(0.45f, 0.16f, 0.13f))
                    : ("Stranger", new Color(0.24f, 0.21f, 0.17f));
                var badge = UiKit.Panel(head, "relation", relCol, false).rectTransform;
                badge.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -12), new Vector2(124, 28));
                UiKit.Label(badge, relText, 14, UiKit.TextCol, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Fill();

                // ---- headline numbers ----
                var stats = UiKit.Rect("stats", body).Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -142), new Vector2(0, -86));
                var sl = stats.gameObject.AddComponent<HorizontalLayoutGroup>(); sl.spacing = 6; sl.childControlWidth = sl.childControlHeight = true; sl.childForceExpandWidth = sl.childForceExpandHeight = true;
                Stat(stats, "Combat", a.CombatLevel.ToString());
                Stat(stats, "Total level", a.Skills.Total(Db.Skills.Keys).ToString("N0"));
                Stat(stats, "Quests", $"{_sim.Quests.QuestPoints(a)}/{_sim.Quests.TotalQuestPoints}");
                Stat(stats, "Kills", a.KillCounts.Values.Sum().ToString("N0"));
                Stat(stats, "Deaths", a.Deaths.ToString("N0"));

                // ---- the actions, along the bottom ----
                var bar = UiKit.Rect("actions", body).Anchor(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 42));
                var bl = bar.gameObject.AddComponent<HorizontalLayoutGroup>(); bl.spacing = 6; bl.childControlWidth = bl.childControlHeight = true; bl.childForceExpandWidth = bl.childForceExpandHeight = true;
                if (a != H)
                {
                    UiKit.Button(bar, "Message", () => { CloseAllWindows(); StartPrivate(id); }, UiKit.PlayCol, 15);
                    if (rel.Friend) UiKit.Button(bar, "Already friends", null, new Color(0.16f, 0.14f, 0.11f), 14).interactable = false;
                    else UiKit.Button(bar, "Add friend", () => { _sim.Social.AddFriend(H, a); Game($"{a.Name} added to your friends list."); OpenInspect(id); }, null, 15);
                    if (a.Online && a.World == H.World && a.Location == H.Location) UiKit.Button(bar, "Trade", () => OpenTrade(id), null, 15);
                }
                UiKit.Button(bar, "AI details", () => OpenInspector(id), new Color(0.17f, 0.15f, 0.13f), 13);

                // ---- skills, gear, milestones ----
                var scrollArea = UiKit.Rect("detail", body).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 50), new Vector2(0, -150));
                var list = UiKit.ScrollList(scrollArea, out _, 6);
                ((RectTransform)list.parent).Fill();

                Section(list, "Skills");
                var grid = UiKit.Rect("skills", list);
                var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
                gl.cellSize = new Vector2(142, 26); gl.spacing = new Vector2(4, 4); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 4;
                grid.gameObject.AddComponent<FitGrid>();
                int rows = Mathf.CeilToInt(Db.SkillList.Count / 4f);
                grid.Size(rows * 30 - 4);
                foreach (var sk in Db.SkillList)
                {
                    int lvl = a.Skills.Level(sk.Id);
                    var cell = UiKit.Panel(grid, sk.Name, CellCol, false).rectTransform;
                    var stripe = UiKit.Panel(cell, "colour", MeshKit.Hex(sk.Color), false).rectTransform;
                    stripe.Anchor(Vector2.zero, new Vector2(0, 1), new Vector2(3, 4), new Vector2(7, -4));
                    bool trained = lvl > 1;
                    var n = UiKit.Label(cell, sk.Name, 13, trained ? UiKit.TextCol : UiKit.Dim);
                    n.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(13, 0), new Vector2(-30, 0));
                    var l = UiKit.Label(cell, lvl.ToString(), 14, lvl >= 99 ? UiKit.Gold : trained ? UiKit.TextCol : UiKit.Dim, TextAnchor.MiddleRight, FontStyle.Bold);
                    l.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(0, 0), new Vector2(-8, 0));
                }

                Section(list, "Equipment");
                var worn = a.Gear.Worn.OrderBy(kv => (int)kv.Key).Select(kv => Db.Item(kv.Value)).Where(d => d != null).ToList();
                if (worn.Count == 0) UiKit.Label(list, "Wearing nothing in particular.", 14, UiKit.Dim).Size(24);
                else
                {
                    var eg = UiKit.Rect("gear", list);
                    var egl = eg.gameObject.AddComponent<GridLayoutGroup>();
                    egl.cellSize = new Vector2(290, 34); egl.spacing = new Vector2(4, 4); egl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; egl.constraintCount = 2;
                    eg.gameObject.AddComponent<FitGrid>();
                    eg.Size(Mathf.CeilToInt(worn.Count / 2f) * 38 - 4);
                    foreach (var d in worn)
                    {
                        var cell = UiKit.Panel(eg, d.Name, CellCol, false).rectTransform;
                        var icon = UiKit.Rect("icon", cell).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(4, 0), new Vector2(28, 28));
                        var img = icon.gameObject.AddComponent<Image>(); img.sprite = Icons.For(d); img.preserveAspect = true; img.raycastTarget = false;
                        UiKit.Label(cell, d.Name, 14).rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(38, 0), new Vector2(-6, 0));
                    }
                }

                Section(list, "Recent milestones");
                var recent = a.History.Skip(Math.Max(0, a.History.Count - 6)).Reverse().ToList();
                if (recent.Count == 0) UiKit.Label(list, "Nothing to tell yet.", 14, UiKit.Dim).Size(24);
                foreach (var h in recent)
                {
                    var row = UiKit.Rect("milestone", list);
                    var dot = UiKit.Panel(row, "dot", UiKit.Gold, false); dot.sprite = UiKit.Circle;
                    dot.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(7, 7));
                    UiKit.Label(row, h.Text, 14).rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(20, 0), Vector2.zero);
                    row.Size(h.Text.Length > 70 ? 38 : 22);
                }
            });
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        void Stat(Transform parent, string caption, string value)
        {
            var box = UiKit.Panel(parent, caption, CardCol, false).rectTransform;
            UiKit.Label(box, value, 19, UiKit.TextCol, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Anchor(new Vector2(0, 0.38f), Vector2.one, Vector2.zero, new Vector2(0, -2));
            UiKit.Label(box, caption, 12, UiKit.Dim, TextAnchor.MiddleCenter).rectTransform.Anchor(Vector2.zero, new Vector2(1, 0.42f), new Vector2(0, 2), Vector2.zero);
        }

        void Section(Transform list, string title)
        {
            var r = UiKit.Rect("section", list);
            r.Size(28);
            UiKit.Label(r, title, 15, UiKit.Gold, TextAnchor.LowerLeft, FontStyle.Bold).rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(2, 6), Vector2.zero);
            var line = UiKit.Panel(r, "rule", new Color(UiKit.Border.r, UiKit.Border.g, UiKit.Border.b, 0.45f), false).rectTransform;
            line.Anchor(Vector2.zero, new Vector2(1, 0), new Vector2(0, 1), new Vector2(0, 2));
        }
    }
}
