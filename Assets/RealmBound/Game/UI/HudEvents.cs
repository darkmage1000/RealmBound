using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>Realm events: the strip under the minimap, the events window, and the prize wheel a winner spins.</summary>
    public partial class Hud
    {
        GameObject _eventGo; Text _eventLine; float _nextEventLine;
        RectTransform _eventsWin, _eventsList; float _eventsRebuild;

        public static Color RarityColor(WheelSize s) =>
            s == WheelSize.Big ? new Color(0.86f, 0.86f, 0.84f) : s == WheelSize.Medium ? new Color(0.45f, 0.88f, 0.42f)
          : s == WheelSize.Small ? new Color(0.42f, 0.66f, 1f) : new Color(1f, 0.68f, 0.18f);

        string Clock(long tick) => _sim.Events.Clock(tick).ToString("HH:mm");
        static string Left(long ticks) { int s = Mathf.Max(0, (int)(ticks * Simulation.TickSeconds)); return $"{s / 60}:{s % 60:00}"; }

        void BuildEventStrip()
        {
            var p = UiKit.Panel(_canvas, "event strip", new Color(0.2f, 0.12f, 0.05f, 0.9f));
            p.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -304), new Vector2(250, 52));
            _eventLine = UiKit.Label(p.transform, "", 14, UiKit.Gold, TextAnchor.MiddleCenter); _eventLine.rectTransform.Fill(4);
            _eventLine.raycastTarget = false;
            var hv = p.gameObject.AddComponent<UiHover>();
            hv.Tip = () => "Realm events: tap for times, scores and prizes";
            hv.OnLeft = OpenEvents;
            _eventGo = p.gameObject;
            _eventGo.SetActive(false);
        }

        void UpdateEvents()
        {
            if (H.Spin != null) { var sp = H.Spin; H.Spin = null; OpenWheel(sp); }
            if (_eventsWin != null && _window == (RectTransform)_eventsWin.parent && Time.time > _eventsRebuild) BuildEventsList();
            if (Time.time < _nextEventLine || _eventGo == null) return;
            _nextEventLine = Time.time + 0.5f;
            string text = null;
            var run = _sim.Events.Running(H.World).FirstOrDefault();
            if (run != null && _sim.Events.Def(run) is RealmEventDef ev)
            {
                int rank = _sim.Events.Rank(run, H.Id);
                text = $"<b>{ev.Name}</b>  {Left(run.EndTick - _sim.Tick)} left\n" +
                       (rank > 0 ? $"You: {_sim.Events.Score(run, H.Id):N0} {_sim.Events.Unit(ev)} · {Ord(rank)} of {run.Scores.Count}" : $"Earn {_sim.Events.Unit(ev)} to enter");
            }
            else
            {
                var next = _sim.Events.Upcoming(1, H.World).FirstOrDefault();
                if (next.ev != null && next.tick - _sim.Tick < RealmEvents.WarnMinutes * Simulation.TicksPerMinute)
                    text = $"<b>{next.ev.Name}</b> starts in {Left(next.tick - _sim.Tick)}\n<color=#{UiKit.Hex(UiKit.Dim)}>{next.ev.Description}</color>";
            }
            if (text != null) _eventLine.text = text;
            bool show = text != null && (_miniBtnsGo == null || _miniBtnsGo.activeSelf);
            if (_eventGo.activeSelf != show) _eventGo.SetActive(show);
        }

        static string Ord(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th");

        // ===================== the events window =====================
        public void OpenEvents()
        {
            OpenWindow("Realm events", new Vector2(720, 660), body =>
            {
                _eventsWin = body;
                _eventsList = UiKit.ScrollList(body, out _, 4);
                ((RectTransform)_eventsList.parent).Fill();
                BuildEventsList();
            });
        }

        void BuildEventsList()
        {
            _eventsRebuild = Time.time + 1f;
            var list = _eventsList; if (list == null) return;
            UiKit.Clear(list);
            string dim = UiKit.Hex(UiKit.Dim), gold = UiKit.Hex(UiKit.Gold);
            void Line(string s, int size = 16, float h = 26) => UiKit.Label(list, s, size, UiKit.TextCol, TextAnchor.MiddleLeft).Size(h);
            void Head(string s) => UiKit.Label(list, s, 19, UiKit.Gold, TextAnchor.LowerLeft, FontStyle.Bold).Size(34);

            Head($"Now on World {H.World}");
            var here = _sim.Events.Running(H.World).ToList();
            if (here.Count == 0) Line($"<color=#{dim}>Nothing running right now.</color>");
            foreach (var run in here)
            {
                var ev = _sim.Events.Def(run); if (ev == null) continue;
                Line($"<b>{ev.Name}</b> · {Left(run.EndTick - _sim.Tick)} left · most {_sim.Events.Unit(ev)} wins a spin", 17, 28);
                int i = 0;
                foreach (var kv in _sim.Events.Leaders(run).Take(5))
                {
                    string who = kv.Key == H.Id ? "<b>You</b>" : _sim.ById.TryGetValue(kv.Key, out var a) ? a.Name : "?";
                    Line($"   {++i}. {who}  <color=#{gold}>{kv.Value:N0}</color>", 15, 22);
                }
                int rank = _sim.Events.Rank(run, H.Id);
                if (rank > 5) Line($"   {rank}. <b>You</b>  <color=#{gold}>{_sim.Events.Score(run, H.Id):N0}</color>", 15, 22);
                else if (rank == 0) Line($"   <color=#{dim}>{ev.Description} Start now to get on the board.</color>", 15, 22);
            }
            var elsewhere = Db.Worlds.Where(w => w.Id != H.World).SelectMany(w => _sim.Events.Running(w.Id)).ToList();
            if (elsewhere.Count > 0)
            {
                Head("On other worlds");
                foreach (var run in elsewhere.Take(8))
                    if (_sim.Events.Def(run) is RealmEventDef ev) Line($"World {run.World}: {ev.Name} · {Left(run.EndTick - _sim.Tick)} left", 15, 22);
            }
            Head("Coming up");
            foreach (var (ev, world, tick) in _sim.Events.Upcoming(12))
            {
                string col = world == H.World ? gold : UiKit.Hex(UiKit.TextCol);
                Line($"<color=#{col}>{Clock(tick)}  World {world}  {ev.Name}</color>  <color=#{dim}>in {Left(tick - _sim.Tick)} · {ev.Minutes} min</color>", 15, 22);
            }
            var wheel = Db.Wheels.Values.FirstOrDefault();
            if (wheel != null)
            {
                Head($"{wheel.Name} prizes");
                int total = wheel.Slots.Sum(s => ContentDb.SlotWeight(s.Size));
                foreach (var g in wheel.Slots.GroupBy(s => s.Size).OrderBy(g => g.Key))
                {
                    var row = UiKit.Row(list, 44, 6);
                    var tag = UiKit.Label(row.transform, $"{ContentDb.RarityName(g.Key)}\n<size=12>{(g.Key == WheelSize.Tiny ? "very small" : g.Key.ToString().ToLower())} slot · {100f * ContentDb.SlotWeight(g.Key) / total:0.#}% each</size>", 15, RarityColor(g.Key));
                    tag.Size(44, 150);
                    foreach (var s in g)
                    {
                        var d = Db.Item(s.Item); if (d == null) continue;
                        var img = UiKit.Panel(row.transform, d.Id, Color.white, false); img.sprite = Icons.For(d); img.preserveAspect = true; img.Size(42, 42);
                        var hv = img.gameObject.AddComponent<UiHover>(); hv.Tip = () => ItemTip(d.Id);
                    }
                }
                UiKit.Button(list, "Look at the wheel", () => OpenWheel(null), null, 16).Size(44);
            }
            var recent = _sim.Events.Recent.Where(r => r.Winner >= 0).Take(8).ToList();
            if (recent.Count > 0)
            {
                Head("Recent winners");
                foreach (var r in recent)
                {
                    var ev = _sim.Events.Def(r); var d = Db.Item(r.Prize ?? "");
                    string who = r.Winner == H.Id ? "You" : _sim.ById.TryGetValue(r.Winner, out var a) ? a.Name : "?";
                    var rar = d != null ? Db.Rarity(d.Id) : null;
                    Line($"World {r.World} {ev?.Name}: {who} spun <color=#{(rar != null ? UiKit.Hex(RarityColor(rar.Value)) : gold)}>{d?.Name}</color>", 15, 22);
                }
            }
        }

        // ===================== the prize wheel =====================
        static readonly Dictionary<string, Texture2D> _wheelTex = new Dictionary<string, Texture2D>();

        /// <summary>The wheel's face: one wedge per slot, its width its share of the odds, coloured by how rare its prize is.</summary>
        static Texture2D WheelFace(PrizeWheelDef w)
        {
            if (_wheelTex.TryGetValue(w.Id, out var t) && t != null) return t;
            const int N = 512; float R = N / 2f - 2;
            t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[N * N];
            float total = w.Slots.Sum(s => ContentDb.SlotWeight(s.Size));
            var edges = new float[w.Slots.Count + 1];
            for (int i = 0; i < w.Slots.Count; i++) edges[i + 1] = edges[i] + 360f * ContentDb.SlotWeight(w.Slots[i].Size) / total;
            var rim = new Color(0.55f, 0.4f, 0.16f); var hub = new Color(0.3f, 0.2f, 0.1f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x + 0.5f - N / 2f, dy = y + 0.5f - N / 2f, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(R - r + 0.5f);
                    if (a <= 0) { px[y * N + x] = Color.clear; continue; }
                    Color c;
                    if (r > R - 14) c = Color.Lerp(rim, new Color(0.95f, 0.8f, 0.4f), Mathf.PingPong((r - (R - 14)) / 7f, 1));
                    else if (r < 34) c = r > 28 ? rim : hub;
                    else
                    {
                        float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg; if (ang < 0) ang += 360;
                        int i = 0; while (i < w.Slots.Count - 1 && ang >= edges[i + 1]) i++;
                        c = (w.Slots[i].Size == WheelSize.Big ? new Color(0.95f, 0.87f, 0.68f) : RarityColor(w.Slots[i].Size)) * (i % 2 == 0 ? 0.86f : 0.7f);
                        float edgeDist = Mathf.Min(ang - edges[i], edges[i + 1] - ang) * Mathf.Deg2Rad * r;
                        if (edgeDist < 1.6f) c = Color.Lerp(new Color(0.18f, 0.12f, 0.06f), c, edgeDist / 1.6f);
                        c *= 0.85f + 0.15f * (r / R);
                    }
                    c.a = a; px[y * N + x] = c;
                }
            t.SetPixels(px); t.Apply();
            return _wheelTex[w.Id] = t;
        }

        /// <summary>Show the wheel. With a won spin it turns and lands on the slot the game already rolled; without one it's just a look.</summary>
        public void OpenWheel(PrizeSpin spin)
        {
            var wheel = spin != null && Db.Wheels.TryGetValue(spin.Wheel ?? "", out var ww) ? ww : Db.Wheels.Values.FirstOrDefault();
            if (wheel == null || wheel.Slots.Count == 0) return;
            var ev = spin != null ? Db.Events.FirstOrDefault(e => e.Id == spin.Event) : null;
            OpenWindow(wheel.Name, new Vector2(640, 760), body =>
            {
                var top = UiKit.Label(body, ev != null ? $"You won the {ev.Name}! Spinning..." : "Win a realm event to spin. The smaller the slot, the rarer the prize.", 18, UiKit.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
                top.rectTransform.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(10, -50), new Vector2(-10, -6));
                var holder = UiKit.Rect("wheel", body).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -62), new Vector2(520, 520));
                var face = UiKit.Rect("face", holder).Fill();
                face.gameObject.AddComponent<RawImage>().texture = WheelFace(wheel);
                float total = wheel.Slots.Sum(s => ContentDb.SlotWeight(s.Size)), at = 0;
                var mids = new float[wheel.Slots.Count];
                for (int i = 0; i < wheel.Slots.Count; i++)
                {
                    float span = 360f * ContentDb.SlotWeight(wheel.Slots[i].Size) / total;
                    mids[i] = at + span / 2; at += span;
                    var d = Db.Item(wheel.Slots[i].Item); if (d == null) continue;
                    float size = wheel.Slots[i].Size == WheelSize.Big ? 62 : wheel.Slots[i].Size == WheelSize.Medium ? 50 : wheel.Slots[i].Size == WheelSize.Small ? 40 : 24;
                    float rad = wheel.Slots[i].Size == WheelSize.Tiny ? 222 : 180;
                    var img = UiKit.Panel(face, d.Id, Color.white, false); img.sprite = Icons.For(d); img.preserveAspect = true;
                    img.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(Mathf.Sin(mids[i] * Mathf.Deg2Rad), Mathf.Cos(mids[i] * Mathf.Deg2Rad)) * rad, new Vector2(size, size));
                    img.rectTransform.localRotation = Quaternion.Euler(0, 0, -mids[i]);   // upright when its slot is under the pointer
                    var hv = img.gameObject.AddComponent<UiHover>(); hv.Tip = () => ItemTip(d.Id);
                }
                // the pointer at the top
                var ptr = UiKit.Panel(holder, "pointer", UiKit.Gold, false);
                ptr.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(34, 34));
                ptr.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                var ptr2 = UiKit.Panel(holder, "pointer tip", new Color(0.35f, 0.22f, 0.08f), false);
                ptr2.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(18, 18));
                ptr2.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                var result = UiKit.Label(body, "", 20, UiKit.TextCol, TextAnchor.MiddleCenter, FontStyle.Bold);
                result.rectTransform.Anchor(new Vector2(0, 0), new Vector2(1, 0), new Vector2(10, 70), new Vector2(-10, 166));
                var close = UiKit.Button(body, "Close", CloseAllWindows, null, 18);
                close.GetComponent<RectTransform>().Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(spin != null ? 90 : 0, 12), new Vector2(160, 52));
                if (spin == null)
                {
                    result.text = string.Join("   ", wheel.Slots.GroupBy(s => s.Size).OrderBy(g => g.Key)
                        .Select(g => $"<color=#{UiKit.Hex(RarityColor(g.Key))}>{ContentDb.RarityName(g.Key)} {100f * ContentDb.SlotWeight(g.Key) / total:0.#}%</color>"));
                    face.localRotation = Quaternion.Euler(0, 0, 0);
                    return;
                }
                var won = Db.Item(spin.Item);
                var wear = UiKit.Button(body, "Wear it", () => { _sim.Player.Equip(spin.Item); Game(_sim.Player.Message); CloseAllWindows(); }, UiKit.PlayCol, 18);
                wear.GetComponent<RectTransform>().Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-90, 12), new Vector2(160, 52));
                wear.gameObject.SetActive(false);
                int slot = Mathf.Clamp(spin.Slot, 0, wheel.Slots.Count - 1);
                float myspan = 360f * ContentDb.SlotWeight(wheel.Slots[slot].Size) / total;
                float land = mids[slot] + Random.Range(-0.35f, 0.35f) * myspan + 360f * 6;
                StartCoroutine(SpinWheel(face, land, () =>
                {
                    var size = wheel.Slots[slot].Size;
                    result.text = $"<color=#{UiKit.Hex(RarityColor(size))}>{won?.Name}</color>\n<size=15>{ContentDb.RarityName(size)} · it's in your {(H.Inv.Has(spin.Item) ? "pack" : "bank")}</size>";
                    top.text = ev != null ? $"You won the {ev.Name}!" : "";
                    if (H.Inv.Has(spin.Item)) wear.gameObject.SetActive(true);
                    Banner($"{ContentDb.RarityName(size)}: {won?.Name}!", RarityColor(size));
                }));
            });
        }

        IEnumerator SpinWheel(RectTransform face, float land, System.Action done)
        {
            const float T = 5.5f;
            for (float t = 0; t < T; t += Time.unscaledDeltaTime)
            {
                if (!face) yield break;
                float k = 1 - Mathf.Pow(1 - t / T, 3.2f);   // fast, then easing to a stop
                face.localRotation = Quaternion.Euler(0, 0, land * k);
                yield return null;
            }
            if (!face) yield break;
            face.localRotation = Quaternion.Euler(0, 0, land);
            done();
        }
    }
}
