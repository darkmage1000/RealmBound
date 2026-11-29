using System;
using System.Linq;
using System.Text;
using RealmBound.Core.AI;
using RealmBound.Core.Content;
using RealmBound.Core.Diagnostics;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>Developer tools: AI adventurer inspector (F9) and population/coverage dashboard (F10).</summary>
    public partial class Hud
    {
        /// <summary>uGUI Text has a vertex cap per label; long reports are split into 30-line labels.</summary>
        static void LongText(RectTransform list, string text)
        {
            UiKit.Clear(list);
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i += 30)
            {
                int n = System.Math.Min(30, lines.Length - i);
                var chunk = string.Join("\n", lines, i, n);
                int wrapped = 0; for (int k = i; k < i + n; k++) wrapped += 1 + lines[k].Length / 150;
                UiKit.Label(list, chunk, 13, UiKit.TextCol, TextAnchor.UpperLeft).Size(17 * wrapped + 4);
            }
        }

        public void OpenInspector(int focus = -1)
        {
            RectTransform detail = null; RectTransform list = null; int selected = focus;
            void Show()
            {
                if (detail == null) return;
                if (!_sim.ById.TryGetValue(selected, out var a)) { LongText(detail, "Select an adventurer."); return; }
                var sb = new StringBuilder();
                sb.AppendLine(WorldReport.Inspect(_sim, a));
                sb.AppendLine($"<b>Personality</b> ambition {a.P.Ambition:0.00} · patience {a.P.Patience:0.00} · sociability {a.P.Sociability:0.00} · risk {a.P.RiskTolerance:0.00} · efficiency {a.P.Efficiency:0.00} · persistence {a.P.Persistence:0.00} · spending {a.P.Spending:0.00} · curiosity {a.P.Curiosity:0.00}");
                sb.AppendLine($"<b>Voice</b> talkative {a.Chat.Talkativeness:0.00}{(a.Chat.Lowercase ? ", lowercase" : "")}{(a.Chat.Abbreviations ? ", abbreviations" : "")}{(a.Chat.TypoRate > 0 ? ", typos" : "")}{(a.Chat.Formal ? ", formal" : "")}");
                sb.AppendLine("<b>Schedule</b> " + string.Join("; ", a.Schedule.Select(s => $"{s.StartMinute / 60:00}:{s.StartMinute % 60:00} for {s.LengthMinutes}m (days {Convert.ToString(s.DayMask, 2).PadLeft(7, '0')})")) + (a.BreakUntilTick > _sim.Tick ? $" · on a break for {Simulation.Duration(a.BreakUntilTick - _sim.Tick)}" : ""));
                sb.AppendLine("<b>Goal stack</b> " + string.Join(" | ", a.Goals.Select(g => $"{g.Describe(Db)} (fails {g.Failures}, method {g.Method ?? "-"})")));
                sb.AppendLine("<b>Boredom</b> " + string.Join(", ", a.Boredom.Where(kv => kv.Value > 0.05f).Select(kv => $"{kv.Key} {kv.Value:0.00}")) + $" · frustration {a.Frustration:0.00}");
                sb.AppendLine("<b>Likes</b> " + string.Join(", ", a.Likes.OrderByDescending(kv => kv.Value).Take(6).Select(kv => $"{kv.Key} {kv.Value:0.00}")));
                sb.AppendLine($"<b>Known places</b> {a.KnownLocations.Count}/{Db.LocationList.Count} · collection log {a.CollectionLog.Count} items · earned {a.CoinsEarned:N0}, spent {a.CoinsSpent:N0}");
                var orders = _sim.Exchange.OrdersOf(a.Id).ToList();
                if (orders.Count > 0) sb.AppendLine("<b>Tradehall</b> " + string.Join(", ", orders.Select(o => $"{(o.Buy ? "buy" : "sell")} {o.Remaining} {Db.ItemName(o.Item)} @ {o.Price}")));
                var chat = _sim.State.Chat.Where(m => m.From == a.Id).Skip(Math.Max(0, _sim.State.Chat.Count(m => m.From == a.Id) - 5)).Select(m => $"[{m.Channel}] {m.Text}");
                sb.AppendLine("<b>Recent chat</b> " + string.Join(" / ", chat));
                // diagnosis
                var issues = new StringBuilder();
                if (a.Failures.Count(f => f.Tick > _sim.Tick - Simulation.TicksPerHour) > 10) issues.Append("repeated failures in the last hour; ");
                if (a.Online && a.Action.Kind == ActionKind.None) issues.Append("online but idle; ");
                if (a.Failures.Any(f => f.Text.StartsWith("Stuck"))) issues.Append("plan loop detected recently; ");
                if (a.Current != null && a.Current.Failures >= 2) issues.Append("current goal failing; ");
                sb.AppendLine("<b>Diagnosis</b> " + (issues.Length > 0 ? "<color=#ff8060>" + issues + "</color>" : "<color=#60d060>healthy</color>"));
                LongText(detail, sb.ToString());
            }
            OpenWindow("AI Adventurer Inspector (developer)", new Vector2(1180, 760), body =>
            {
                var left = UiKit.Rect("left", body).Anchor(Vector2.zero, new Vector2(0.24f, 1));
                var search = UiKit.Input(left, "Search name...", null, 14);
                search.GetComponent<RectTransform>().Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -32), Vector2.zero);
                list = UiKit.ScrollList(left, out _);
                ((RectTransform)list.parent).Anchor(Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0, -38));
                void Fill(string q)
                {
                    UiKit.Clear(list);
                    var people = _sim.State.Adventurers.Where(a => !a.IsHuman && (q.Length == 0 || a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                        .OrderByDescending(a => a.Online && a.World == H.World).ThenByDescending(a => a.Online).ThenBy(a => a.Name).Take(80);
                    foreach (var a in people)
                    {
                        var aa = a;
                        var b = UiKit.Button(list, $"{(a.Online ? "<color=#60d060>●</color>" : "<color=#606060>●</color>")} {a.Name} <color=#{UiKit.Hex(UiKit.Dim)}>{a.Archetype} cb{a.CombatLevel}</color>", () => { selected = aa.Id; Show(); }, new Color(0.13f, 0.11f, 0.09f, 0.9f), 13);
                        b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft; b.Size(26);
                    }
                }
                search.onValueChanged.AddListener(Fill);
                Fill("");
                detail = UiKit.ScrollList(body, out _);
                ((RectTransform)detail.parent).Anchor(new Vector2(0.25f, 0), Vector2.one);
                Show();
            }, () => { if (Time.frameCount % 8 == 0) Show(); });
        }

        public void OpenDashboard()
        {
            RectTransform list = null;
            void Show()
            {
                var d = _sim.Director;
                var sb = new StringBuilder();
                var all = _sim.State.Adventurers.Where(a => !a.IsHuman).ToList();
                sb.AppendLine($"<b><color=#ffd060>Population</color></b>  persistent {all.Count} · online {all.Count(a => a.Online)} · offline {all.Count(a => !a.Online)} · on a break {all.Count(a => a.BreakUntilTick > _sim.Tick)} · rendered near you {FindFirstObjectByType<Characters.PopulationPresenter>()?.RenderedCount}");
                sb.AppendLine("Per world: " + string.Join("  ", Db.Worlds.Select(w => $"{w.Name} ({w.Type}) {_sim.OnlineCount(w.Id)}")));
                var byLoc = all.Where(a => a.Online).GroupBy(a => a.Location).OrderByDescending(g => g.Count()).Select(g => $"{Db.LocName(g.Key)} {g.Count()}");
                sb.AppendLine("Where people are: " + string.Join(", ", byLoc.Take(14)));
                var arche = all.GroupBy(a => a.Archetype).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}");
                sb.AppendLine("Archetypes: " + string.Join(", ", arche));
                var cb = all.GroupBy(a => a.CombatLevel / 10 * 10).OrderBy(g => g.Key).Select(g => $"{g.Key}-{g.Key + 9}: {g.Count()}");
                sb.AppendLine("Combat levels: " + string.Join("  ", cb));
                var tl = all.GroupBy(a => a.Skills.Total(Db.Skills.Keys) / 100 * 100).OrderBy(g => g.Key).Select(g => $"{g.Key}+: {g.Count()}");
                sb.AppendLine("Total levels: " + string.Join("  ", tl));
                sb.AppendLine($"Chat: {_sim.Chat.MessagesPosted:N0} messages this session · speakers in last hour {_sim.State.Chat.Where(m => m.Tick > _sim.Tick - Simulation.TicksPerHour && m.From >= 0).Select(m => m.From).Distinct().Count()}");
                sb.AppendLine();
                sb.AppendLine($"<b><color=#ffd060>Activity coverage</color></b>  {d.CoveredFraction:P0} of {d.CoverableCount} coverable activities have their minimum right now ({d.Coverage.Count} registered automatically from content)");
                foreach (var c in d.Coverage.Values.OrderBy(c => c.Participants >= c.Activity.MinParticipants).ThenBy(c => c.Activity.Kind).ThenBy(c => c.Activity.Level))
                {
                    bool ok = c.Participants >= c.Activity.MinParticipants;
                    string col = ok ? "60d060" : c.Eligible == 0 ? "a0a0a0" : "ff8060";
                    sb.AppendLine($"<color=#{col}>{(ok ? "✔" : "✖")} {c.Activity.Kind,-7} {c.Activity.Name}</color>  {c.Participants}/{c.Activity.MinParticipants} (your world {c.ParticipantsHumanWorld}) · eligible {c.Eligible} ({c.EligibleOnline} online){(ok ? "" : " — " + c.Reason)}");
                }
                sb.AppendLine();
                sb.AppendLine("<b><color=#ffd060>World health report</color></b>");
                sb.AppendLine(WorldReport.Build(_sim));
                LongText(list, sb.ToString());
            }
            OpenWindow("Population & Activity Dashboard (developer)", new Vector2(1180, 760), body =>
            {
                list = UiKit.ScrollList(body, out _);
                ((RectTransform)list.parent).Fill();
                Show();
            }, () => { if (Time.frameCount % 300 == 0) Show(); });
        }
    }
}
