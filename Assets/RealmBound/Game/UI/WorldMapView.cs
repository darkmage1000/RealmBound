using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>
    /// The world map's pan and zoom, and keeping it readable. Icons and labels keep their size while the map grows
    /// under them, so zooming in spreads a crowded town out. Where icons would still sit on top of each other the
    /// most important one stays and the rest fold into it (a "+3" badge; tap it to zoom in), and a label is only
    /// shown where it has room. Mouse wheel or pinch to zoom, drag to pan.
    /// </summary>
    public class WorldMapView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        public const float MinZoom = 1f, MaxZoom = 8f;
        /// <summary>Zoomed in this far, the places inside a town (its shops, bank, smithy) get their names too.</summary>
        public const float InnerLabelsZoom = 2.4f;
        static float _savedZoom = 1f;

        public class Mark
        {
            public LocationDef Loc;
            public Vector2 At;               // 0..1 across the map
            public RectTransform Icon, Ring, Label, Badge;
            public Text BadgeText;
            public float Size, LabelW;
            public int Priority;
            public bool Inner;               // a building inside a town: named only when zoomed in
            public readonly List<Mark> Folded = new List<Mark>();
            public bool Shown;
        }

        readonly List<Mark> _marks = new List<Mark>();
        RectTransform _view, _content;
        float _zoom = 1f;
        bool _dirty = true, _dragging, _pinching, _started;
        float _dragEnd = -1f, _pinchDist;
        Vector2 _pinchMid, _focus = new Vector2(-1, -1);
        public float Zoom => _zoom;
        public event Action Changed;

        /// <summary>A drag or pinch just ended: the release that follows is not a click.</summary>
        public bool JustDragged => _dragging || _pinching || Time.unscaledTime - _dragEnd < 0.2f;

        public static WorldMapView Create(RectTransform view, RectTransform content, Vector2 focus)
        {
            view.gameObject.AddComponent<RectMask2D>();
            view.pivot = new Vector2(0.5f, 0.5f);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0.5f, 0.5f);
            var v = view.gameObject.AddComponent<WorldMapView>();
            v._view = view; v._content = content;
            v._zoom = _savedZoom; v._focus = focus;
            return v;
        }

        public void Add(Mark m) { _marks.Add(m); _dirty = true; }

        void Start() { Apply(); }

        Vector2 ViewSize => _view.rect.size;

        void Apply()
        {
            var vs = ViewSize;
            if (vs.x < 1 || vs.y < 1) return;
            _content.sizeDelta = vs * _zoom;
            if (!_started)
            {
                _started = true;
                _marks.Sort((a, b) => b.Priority.CompareTo(a.Priority));
                if (_focus.x >= 0) _content.anchoredPosition = -(_focus - new Vector2(0.5f, 0.5f)) * _content.sizeDelta;   // open on where you are
            }
            Clamp();
            _dirty = true;
        }

        void Clamp()
        {
            var max = (_content.sizeDelta - ViewSize) * 0.5f;
            var p = _content.anchoredPosition;
            _content.anchoredPosition = new Vector2(Mathf.Clamp(p.x, -max.x, max.x), Mathf.Clamp(p.y, -max.y, max.y));
        }

        /// <summary>Zoom by a factor, keeping the map point under this screen point where it is.</summary>
        public void ZoomAt(Vector2 screen, float factor)
        {
            float nz = Mathf.Clamp(_zoom * factor, MinZoom, MaxZoom);
            if (Mathf.Approximately(nz, _zoom)) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_view, screen, null, out var q);
            var pos = _content.anchoredPosition;
            _content.anchoredPosition = q - (q - pos) * (nz / _zoom);
            _zoom = _savedZoom = nz;
            Apply();
        }

        public void ZoomBy(float factor) => ZoomAt(RectTransformUtility.WorldToScreenPoint(null, _view.TransformPoint(_view.rect.center)), factor);

        /// <summary>Centre the map on a point (0..1 across the map).</summary>
        public void CenterOn(Vector2 at)
        {
            _content.anchoredPosition = -(at - new Vector2(0.5f, 0.5f)) * _content.sizeDelta;
            Clamp();
        }

        /// <summary>Zoom in on a crowded spot until what's folded there comes apart (or as far as it goes).</summary>
        public void Open(Mark m)
        {
            float need = _zoom;
            var size = _content.sizeDelta;
            foreach (var f in m.Folded)
            {
                float d = Vector2.Scale(f.At - m.At, size).magnitude / _zoom;   // apart at zoom 1
                if (d > 0.01f) need = Mathf.Max(need, (m.Size + f.Size) * 0.5f * 1.05f / d);
                else need = MaxZoom;
            }
            need = Mathf.Clamp(Mathf.Max(need, _zoom * 1.6f), MinZoom, MaxZoom);
            _zoom = _savedZoom = need;
            _content.sizeDelta = ViewSize * _zoom;
            CenterOn(m.At);
            _dirty = true;
        }

        /// <summary>A gold ring that pulses around whatever the search found.</summary>
        public RectTransform Highlight;
        float _highlightUntil;
        public IReadOnlyList<Mark> Marks => _marks;

        /// <summary>Search visible map services throughout the realm and detailed contents of discovered places.</summary>
        public List<(Mark mark, string kind, string detail)> Search(ContentDb db, ISet<string> knownLocations, Vector2 from, string query)
        {
            var words = (query ?? "").Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++)
            {
                switch (words[i])
                {
                    case "altars": case "alter": case "alters": words[i] = "altar"; break;
                    case "essense": words[i] = "essence"; break;
                }
            }
            string q = string.Join(" ", words);
            if (q.Length < 2) return new List<(Mark, string, string)>();
            if (q == "runestone") q = "rune essence";
            var hits = new List<(Mark mark, string kind, string detail, int score, float distance)>();
            bool Has(string s) => !string.IsNullOrEmpty(s) && s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (var mark in _marks)
            {
                var l = mark.Loc;
                bool known = knownLocations.Contains(l.Id);
                string kind = MapIcons.KindFor(db, l);
                string detail = MapIcons.Label(kind);
                string altars = string.Join(", ", MapIcons.MatchingRuneAltars(db, l, q));
                int score = 0;
                if (altars.Length > 0)
                {
                    kind = "rune";
                    detail = altars;
                    score = 65;
                }
                if (known && l.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase)) score = 100;
                else if (known && Has(l.Name)) score = 80;
                else if (score == 0 && (Has(detail) || Has(kind) || (kind == "essence" && (Has("mining") || Has("rune essence mines"))))) score = 60;
                else if (score == 0 && known)
                {
                    ShopDef shop = null;
                    if (!string.IsNullOrEmpty(l.Shop)) db.Shops.TryGetValue(l.Shop, out shop);
                    if (shop != null && Has(shop.Name)) score = 55;
                    else if (l.Bank && Has("bank") || l.Exchange && (Has("tradehall") || Has("exchange"))) score = 55;
                    else if (l.Npcs.Any(n => Has(n.Name) || Has(n.Role))) score = 45;
                    else if (l.Stations.Any(s => Has(s.Replace('_', ' ')))) score = 40;
                    else if (l.Nodes.Any(n => db.Nodes.TryGetValue(n.Node, out var nd) && (Has(nd.Name) || Has(nd.Skill)))) score = 35;
                    else if (l.Monsters.Any(x => db.Monsters.TryGetValue(x.Monster, out var md) && Has(md.Name))) score = 30;
                    else if (shop != null)
                    {
                        var stock = shop.Stock.FirstOrDefault(st => Has(db.ItemName(st.Item)));
                        if (stock != null)
                        {
                            detail = "Sells " + db.ItemName(stock.Item);
                            score = 25;
                        }
                    }
                }
                if (score > 0) hits.Add((mark, kind, detail, score, (new Vector2(l.X, l.Z) - from).sqrMagnitude));
            }
            return hits.OrderByDescending(h => h.score).ThenBy(h => h.distance).Take(8)
                .Select(h => (h.mark, h.kind, h.detail)).ToList();
        }

        /// <summary>Show one place: zoom in until it has its own icon (not folded under a neighbour), centre on it and ring it.</summary>
        public void FocusOn(Mark m)
        {
            if (!_started) Apply();
            _zoom = Mathf.Max(_zoom, 3f);
            for (int i = 0; i < 12; i++)
            {
                _content.sizeDelta = ViewSize * _zoom;
                Layout();
                if (m.Shown || _zoom >= MaxZoom) break;
                _zoom = Mathf.Min(MaxZoom, _zoom * 1.35f);
            }
            _savedZoom = _zoom;
            CenterOn(m.At);
            _dirty = true;
            if (Highlight != null)
            {
                Highlight.anchorMin = Highlight.anchorMax = m.At;
                Highlight.gameObject.SetActive(true);
                Highlight.SetAsLastSibling();
                _highlightUntil = Time.unscaledTime + 6f;
            }
        }

        void PulseHighlight()
        {
            if (Highlight == null || !Highlight.gameObject.activeSelf) return;
            if (Time.unscaledTime > _highlightUntil) { Highlight.gameObject.SetActive(false); return; }
            float s = 44f + 10f * Mathf.Sin(Time.unscaledTime * 6f);
            Highlight.sizeDelta = new Vector2(s, s);
        }

        // ===================== input =====================
        public void OnBeginDrag(PointerEventData e) { _dragging = true; }
        public void OnDrag(PointerEventData e)
        {
            if (_pinching) return;
            float s = Mathf.Max(0.0001f, _view.lossyScale.x);
            _content.anchoredPosition += e.delta / s;
            Clamp();
        }
        public void OnEndDrag(PointerEventData e) { _dragging = false; _dragEnd = Time.unscaledTime; }
        public void OnScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.y) < 0.01f) return;
            ZoomAt(e.position, e.scrollDelta.y > 0 ? 1.25f : 0.8f);
        }

        void Update()
        {
            Pinch();
            PulseHighlight();
            if (_dirty) { _dirty = false; Layout(); Changed?.Invoke(); }
        }

        void Pinch()
        {
            var ts = Touchscreen.current;
            if (ts == null) { _pinching = false; return; }
            Vector2 a = default, b = default; int n = 0;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                if (n == 0) a = t.position.ReadValue(); else if (n == 1) b = t.position.ReadValue();
                n++;
            }
            if (n < 2)
            {
                if (_pinching) { _pinching = false; _dragEnd = Time.unscaledTime; }
                return;
            }
            float d = Vector2.Distance(a, b); var mid = (a + b) * 0.5f;
            if (!_pinching)
            {
                if (!RectTransformUtility.RectangleContainsScreenPoint(_view, mid, null)) return;
                _pinching = true; _pinchDist = Mathf.Max(1f, d); _pinchMid = mid;
                return;
            }
            float s = Mathf.Max(0.0001f, _view.lossyScale.x);
            _content.anchoredPosition += (mid - _pinchMid) / s;
            _pinchMid = mid;
            if (d > 1f) { ZoomAt(mid, d / _pinchDist); _pinchDist = d; }
            Clamp();
        }

        // ===================== keeping it readable =====================
        static bool Overlap(Rect a, Rect b) => a.xMin < b.xMax && b.xMin < a.xMax && a.yMin < b.yMax && b.yMin < a.yMax;

        void Layout()
        {
            var size = _content.sizeDelta;
            var shown = new List<Mark>();
            // icons: the most important stays, anything mostly underneath it folds into it
            foreach (var m in _marks)
            {
                m.Folded.Clear();
                var c = Vector2.Scale(m.At, size);
                Mark host = null;
                foreach (var s in shown)
                    if ((Vector2.Scale(s.At, size) - c).magnitude < (s.Size + m.Size) * 0.5f * 0.92f) { host = s; break; }
                m.Shown = host == null;
                if (host != null) host.Folded.Add(m); else shown.Add(m);
                if (m.Icon.gameObject.activeSelf != m.Shown) m.Icon.gameObject.SetActive(m.Shown);
                if (m.Ring != null && m.Ring.gameObject.activeSelf != m.Shown) m.Ring.gameObject.SetActive(m.Shown);
            }
            foreach (var m in _marks)
            {
                bool badge = m.Shown && m.Folded.Count > 0;
                if (m.Badge != null)
                {
                    if (m.Badge.gameObject.activeSelf != badge) m.Badge.gameObject.SetActive(badge);
                    if (badge) m.BadgeText.text = "+" + m.Folded.Count;
                }
            }
            // labels: only where there's room, never over an icon
            var taken = new List<Rect>();
            foreach (var m in shown) { var c = Vector2.Scale(m.At, size); taken.Add(new Rect(c.x - m.Size * 0.42f, c.y - m.Size * 0.42f, m.Size * 0.84f, m.Size * 0.84f)); }
            foreach (var m in _marks)
            {
                if (m.Label == null) continue;
                bool show = m.Shown && (!m.Inner || _zoom >= InnerLabelsZoom);
                if (show)
                {
                    var c = Vector2.Scale(m.At, size);
                    var r = new Rect(c.x - m.LabelW * 0.5f, c.y - m.Size * 0.5f - 18f, m.LabelW, 16f);
                    foreach (var t in taken) if (Overlap(r, t)) { show = false; break; }
                    if (show) taken.Add(r);
                }
                if (m.Label.gameObject.activeSelf != show) m.Label.gameObject.SetActive(show);
            }
        }
    }

    /// <summary>Passes the mouse wheel on (the minimap's zoom).</summary>
    public class ScrollAction : MonoBehaviour, IScrollHandler
    {
        public Action<float> Scrolled;
        public void OnScroll(PointerEventData e) { if (Mathf.Abs(e.scrollDelta.y) > 0.01f) Scrolled?.Invoke(e.scrollDelta.y); }
    }
}
