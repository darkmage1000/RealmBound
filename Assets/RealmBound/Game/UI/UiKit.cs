using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace RealmBound.Game.UI
{
    /// <summary>Code-built uGUI widgets in RealmBound's dark-wood-and-gold style. No imported art required.</summary>
    public static class UiKit
    {
        public static readonly Color Bg = new Color(0.09f, 0.075f, 0.06f, 0.94f);
        public static readonly Color Bg2 = new Color(0.16f, 0.13f, 0.1f, 0.96f);
        public static readonly Color Border = new Color(0.62f, 0.49f, 0.26f, 1f);
        public static readonly Color Gold = new Color(0.93f, 0.78f, 0.42f, 1f);
        public static readonly Color TextCol = new Color(0.95f, 0.91f, 0.82f, 1f);
        public static readonly Color Dim = new Color(0.65f, 0.6f, 0.52f, 1f);
        public static readonly Color Green = new Color(0.35f, 0.75f, 0.35f, 1f);
        public static readonly Color Red = new Color(0.85f, 0.3f, 0.25f, 1f);
        public static readonly Color ButtonCol = new Color(0.25f, 0.2f, 0.14f, 1f);
        public static readonly Color PlayCol = new Color(0.24f, 0.36f, 0.2f, 1f);

        static Font _font;
        public static Font Font => _font != null ? _font : (_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        static Sprite _panel, _round, _circle, _white;
        public static Sprite PanelSprite => _panel != null ? _panel : (_panel = MakeRounded(32, 8, 2, true));
        public static Sprite RoundSprite => _round != null ? _round : (_round = MakeRounded(32, 10, 0, false));
        public static Sprite Circle => _circle != null ? _circle : (_circle = MakeCircle(128));
        public static Sprite White => _white != null ? _white : (_white = MakeRounded(8, 0, 0, false));

        static Sprite MakeRounded(int size, int radius, int border, bool bordered)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Max(radius - x, x - (size - 1 - radius)));
                    float dy = Mathf.Max(0, Mathf.Max(radius - y, y - (size - 1 - radius)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = radius > 0 ? Mathf.Clamp01(radius - d + 0.5f) : 1f;
                    float edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y));
                    bool isBorder = bordered && (edge < border || (radius > 0 && d > radius - border - 0.5f && d > 0));
                    // white base; border pixels slightly brighter alpha band lets tinting show a rim
                    t.SetPixel(x, y, isBorder ? new Color(1, 1, 1, a) : new Color(1, 1, 1, a * 0.999f));
                }
            t.Apply();
            int b = Mathf.Max(radius, border) + 1;
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        static Sprite MakeCircle(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float r = size / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(r - d)));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Anchor(this RectTransform r, Vector2 min, Vector2 max, Vector2 offMin = default, Vector2 offMax = default)
        {
            r.anchorMin = min; r.anchorMax = max; r.offsetMin = offMin; r.offsetMax = offMax; return r;
        }

        public static RectTransform Place(this RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            r.anchorMin = r.anchorMax = anchor; r.pivot = pivot; r.anchoredPosition = pos; r.sizeDelta = size; return r;
        }

        public static RectTransform Fill(this RectTransform r, float pad = 0) => r.Anchor(Vector2.zero, Vector2.one, new Vector2(pad, pad), new Vector2(-pad, -pad));

        public static Image Panel(Transform parent, string name, Color? color = null, bool border = true)
        {
            var r = Rect(name, parent);
            var img = r.gameObject.AddComponent<Image>();
            img.sprite = RoundSprite; img.type = Image.Type.Sliced; img.color = color ?? Bg;
            if (border)
            {
                var o = r.gameObject.AddComponent<Outline>();
                o.effectColor = Border; o.effectDistance = new Vector2(2, -2);
            }
            return img;
        }

        public static Text Label(Transform parent, string text, int size = 16, Color? color = null, TextAnchor align = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var r = Rect("text", parent);
            var t = r.gameObject.AddComponent<Text>();
            t.font = Font; t.text = text; t.fontSize = size; t.color = color ?? TextCol; t.alignment = align; t.fontStyle = style;
            t.supportRichText = true; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            var sh = r.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.8f); sh.effectDistance = new Vector2(1, -1);
            return t;
        }

        public static Button Button(Transform parent, string label, Action onClick, Color? color = null, int size = 16)
        {
            var img = Panel(parent, "btn:" + label, color ?? ButtonCol);
            var b = img.gameObject.AddComponent<Button>();
            var cb = b.colors; cb.highlightedColor = new Color(1.25f, 1.2f, 1.1f); cb.pressedColor = new Color(0.8f, 0.8f, 0.8f); cb.colorMultiplier = 1.2f; b.colors = cb;
            b.onClick.AddListener(() => { Audio.Sfx.Play("click"); onClick?.Invoke(); });
            var t = Label(img.transform, label, size, TextCol, TextAnchor.MiddleCenter);
            t.rectTransform.Fill(4);
            // words that don't fit get a little smaller instead of losing their last line
            t.resizeTextForBestFit = true; t.resizeTextMaxSize = size; t.resizeTextMinSize = Mathf.Max(9, size - 5);
            return b;
        }

        public static void SetLabel(this Button b, string s) { var t = b.GetComponentInChildren<Text>(); if (t) t.text = s; }

        public static InputField Input(Transform parent, string placeholder, Action<string> onSubmit, int size = 16)
        {
            var img = Panel(parent, "input", new Color(0.05f, 0.045f, 0.04f, 0.95f));
            var f = img.gameObject.AddComponent<InputField>();
            var txt = Label(img.transform, "", size, TextCol); txt.rectTransform.Fill(6); txt.raycastTarget = false;
            txt.supportRichText = false;
            var ph = Label(img.transform, placeholder, size, Dim); ph.rectTransform.Fill(6); ph.fontStyle = FontStyle.Italic;
            f.textComponent = txt; f.placeholder = ph;
            f.lineType = InputField.LineType.SingleLine;
            // fires for Enter on a keyboard and for the phone keyboard's Done/OK key; tapping elsewhere does not submit
            if (onSubmit != null) f.onSubmit.AddListener(s => onSubmit(s));
            return f;
        }

        /// <summary>Vertical scroll list; returns the content transform to add rows to.</summary>
        public static RectTransform ScrollList(Transform parent, out ScrollRect scroll, float spacing = 2, bool bottomUp = false)
        {
            var content = ScrollContent(parent, out scroll);
            var lay = content.gameObject.AddComponent<VerticalLayoutGroup>();
            lay.spacing = spacing; lay.childForceExpandHeight = false; lay.childControlHeight = true; lay.childControlWidth = true; lay.padding = new RectOffset(4, 4, 4, 4);
            return content;
        }

        public static RectTransform ScrollContent(Transform parent, out ScrollRect scroll)
        {
            var view = Rect("scroll", parent);
            var bg = view.gameObject.AddComponent<Image>(); bg.color = new Color(0, 0, 0, 0.001f);
            view.gameObject.AddComponent<RectMask2D>();
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 30;
            var content = Rect("content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content; scroll.viewport = view;
            return content;
        }

        public static LayoutElement Size(this Component c, float h, float w = -1)
        {
            var le = c.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = h; le.minHeight = h; if (w >= 0) { le.preferredWidth = w; le.minWidth = w; }
            return le;
        }

        public static HorizontalLayoutGroup Row(Transform parent, float h, float spacing = 4)
        {
            var r = Rect("row", parent);
            var hl = r.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = spacing; hl.childForceExpandWidth = false; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandHeight = true;
            r.gameObject.AddComponent<LayoutElement>().preferredHeight = h;
            r.gameObject.AddComponent<FairRow>();
            return hl;
        }

        public static void Clear(Transform t) { for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject); }

        public static Image Bar(Transform parent, Color fill, out Image fillImg)
        {
            var bg = Panel(parent, "bar", new Color(0.15f, 0.05f, 0.05f, 0.9f), false);
            var f = Panel(bg.transform, "fill", fill, false);
            f.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-2, -2));
            f.type = Image.Type.Sliced;
            fillImg = f;
            return bg;
        }

        public static void SetFill(Image fill, float f)
        {
            var r = fill.rectTransform; r.anchorMax = new Vector2(Mathf.Clamp01(f), 1);
        }

        /// <summary>A movable modal window with a title bar and close button.</summary>
        public static RectTransform Window(Transform parent, string title, Vector2 size, out Text titleText, Action onClose)
        {
            var w = Panel(parent, "window:" + title, Bg).rectTransform;
            w.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var bar = Panel(w, "titlebar", Bg2, false).rectTransform;
            bar.Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(4, -48), new Vector2(-4, -4));
            bar.gameObject.AddComponent<DragWindow>().Target = w;
            titleText = Label(bar, title, 20, Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            titleText.rectTransform.Fill(2);
            // a big X with a wider invisible pad round it, easy to hit with a thumb
            var pad = Rect("closepad", w);
            pad.Place(new Vector2(1, 1), new Vector2(1, 1), Vector2.zero, new Vector2(84, 60));
            var padImg = pad.gameObject.AddComponent<Image>(); padImg.color = new Color(0, 0, 0, 0.001f);
            pad.gameObject.AddComponent<Button>().onClick.AddListener(() => onClose?.Invoke());
            var close = Button(pad, "X", () => onClose?.Invoke(), new Color(0.55f, 0.16f, 0.12f), 24);
            close.GetComponent<RectTransform>().Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-6, -6), new Vector2(60, 40));
            var body = Rect("body", w);
            body.Anchor(Vector2.zero, Vector2.one, new Vector2(8, 8), new Vector2(-8, -54));
            // never bigger than the screen and never dragged off it, so the X is always there (phones, any interface scale)
            var keep = w.gameObject.AddComponent<KeepOnScreen>(); keep.Wanted = size; keep.Apply();
            return body;
        }

        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
        public static string Coins(long n) => n >= 10_000_000 ? $"{n / 1_000_000}M" : n >= 100_000 ? $"{n / 1000}K" : n.ToString("N0");
    }

    /// <summary>Shrinks a centred window to fit its canvas and keeps it inside it, every frame (the screen or interface scale can change).</summary>
    /// <summary>
    /// A row gives every button or text box that didn't ask for a width an even share of the row. Without this a
    /// layout row sizes a button by its background sprite, a few pixels wide, so its words show as a letter or two.
    /// Runs after the row is filled (LateUpdate, before the canvas lays out), so widths set by the caller still win.
    /// </summary>
    public class FairRow : MonoBehaviour
    {
        bool _dirty = true;
        void OnTransformChildrenChanged() => _dirty = true;
        void OnEnable() => _dirty = true;
        void LateUpdate()
        {
            if (!_dirty) return;
            _dirty = false;
            bool changed = false;
            foreach (Transform child in transform)
            {
                if (child.GetComponent<LayoutElement>() != null || child.GetComponent<Text>() != null || child.GetComponent<ILayoutGroup>() != null) continue;
                if (child.GetComponent<Selectable>() == null) continue;   // buttons, text boxes, toggles
                var le = child.gameObject.AddComponent<LayoutElement>(); le.flexibleWidth = 1; le.minWidth = 0;
                changed = true;
            }
            if (changed) LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
        }
    }

    /// <summary>A grid whose cells share the grid's width between a fixed number of columns, so it fits however wide its window is.</summary>
    [RequireComponent(typeof(GridLayoutGroup))]
    public class FitGrid : MonoBehaviour
    {
        void OnEnable() => Fit();
        void OnRectTransformDimensionsChange() => Fit();
        public void Fit()
        {
            var g = GetComponent<GridLayoutGroup>();
            float w = ((RectTransform)transform).rect.width;
            if (g == null || w <= 0 || g.constraintCount <= 0) return;
            float cell = Mathf.Floor((w - g.padding.horizontal - g.spacing.x * (g.constraintCount - 1)) / g.constraintCount);
            if (cell > 0 && Mathf.Abs(cell - g.cellSize.x) > 0.5f) g.cellSize = new Vector2(cell, g.cellSize.y);
        }
    }

    public class KeepOnScreen : MonoBehaviour
    {
        public Vector2 Wanted;
        const float Margin = 6f;

        void LateUpdate() => Apply();

        public void Apply()
        {
            var r = (RectTransform)transform;
            var p = r.parent as RectTransform;
            if (p == null) return;
            var room = p.rect.size - new Vector2(Margin * 2, Margin * 2);
            if (room.x <= 0 || room.y <= 0) return;
            var size = new Vector2(Mathf.Min(Wanted.x, room.x), Mathf.Min(Wanted.y, room.y));
            if (r.sizeDelta != size) r.sizeDelta = size;
            var max = Vector2.Max(Vector2.zero, (room - size) * 0.5f);
            var at = r.anchoredPosition;
            var kept = new Vector2(Mathf.Clamp(at.x, -max.x, max.x), Mathf.Clamp(at.y, -max.y, max.y));
            if (kept != at) r.anchoredPosition = kept;
        }
    }

    public class DragWindow : MonoBehaviour, IDragHandler
    {
        public RectTransform Target;
        public void OnDrag(PointerEventData e)
        {
            if (Target == null) return;
            var canvas = Target.GetComponentInParent<Canvas>();
            Target.anchoredPosition += e.delta / (canvas != null ? canvas.scaleFactor : 1f);
        }
    }

    /// <summary>Hover tooltip / right-click detection on UI elements.</summary>
    public class UiHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerClickHandler
    {
        public Func<string> Tip;
        public Action OnRight, OnLeft;
        float _pressedAt;
        public void OnPointerDown(PointerEventData e) { _pressedAt = Time.unscaledTime; }
        static bool IsTouch(PointerEventData e) => e is ExtendedPointerEventData p && p.pointerType == UIPointerType.Touch;
        public void OnPointerEnter(PointerEventData e) { if (Tip != null) Tooltip.Show(Tip(), IsTouch(e)); }
        public void OnPointerExit(PointerEventData e) { if (!IsTouch(e)) Tooltip.Hide(); }   // on a phone the tip stays readable after the finger lifts
        public void OnPointerClick(PointerEventData e)
        {
            bool heldTouch = e is ExtendedPointerEventData pointer && pointer.pointerType == UIPointerType.Touch
                && Time.unscaledTime - _pressedAt >= 0.55f && (e.position - e.pressPosition).sqrMagnitude < 400f;
            if (e.button == PointerEventData.InputButton.Right || (heldTouch && OnRight != null)) OnRight?.Invoke();
            else if (e.button == PointerEventData.InputButton.Left) OnLeft?.Invoke();
        }
    }

    /// <summary>Runs on touch-down rather than release: needed for buttons that vanish when the phone keyboard closes.</summary>
    public class PressAction : MonoBehaviour, IPointerDownHandler
    {
        public Action OnPress;
        public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) OnPress?.Invoke(); }
    }

    public static class Tooltip
    {
        static Text _t; static RectTransform _r;
        static float _hideAt = float.MaxValue;
        const float MaxWidth = 380f, Pad = 8f;

        public static void Init(Transform canvas)
        {
            var p = UiKit.Panel(canvas, "tooltip", new Color(0.05f, 0.04f, 0.03f, 0.95f));
            _r = p.rectTransform; _r.pivot = new Vector2(0, 1);
            p.raycastTarget = false;
            _t = UiKit.Label(_r, "", 15); _t.rectTransform.Fill(Pad);
            _t.raycastTarget = false;
            _t.horizontalOverflow = HorizontalWrapMode.Wrap; _t.verticalOverflow = VerticalWrapMode.Overflow;
            _r.gameObject.SetActive(false);
        }

        /// <summary>Show a tip. On touch screens the tip stays up for a few seconds after the finger lifts.</summary>
        public static void Show(string s, bool sticky = false)
        {
            if (_r == null || string.IsNullOrEmpty(s)) return;
            _t.text = s;
            // measure the real text size (wrapping at MaxWidth) instead of guessing from the character count
            float ppu = Mathf.Max(0.01f, _t.pixelsPerUnit);
            float w = Mathf.Min(MaxWidth - 2 * Pad, _t.cachedTextGeneratorForLayout.GetPreferredWidth(s, _t.GetGenerationSettings(Vector2.zero)) / ppu + 2);
            float h = _t.cachedTextGeneratorForLayout.GetPreferredHeight(s, _t.GetGenerationSettings(new Vector2(w, 0))) / ppu;
            _r.sizeDelta = new Vector2(w + 2 * Pad, h + 2 * Pad + 2);
            _hideAt = sticky ? Time.unscaledTime + 5f : float.MaxValue;
            _r.gameObject.SetActive(true);
            _r.SetAsLastSibling();
            Follow();
        }

        /// <summary>Place the tip next to the pointer, flipping left/up near the edges so it is always fully on screen.</summary>
        public static void Follow()
        {
            if (_r == null || !_r.gameObject.activeSelf) return;
            if (Time.unscaledTime > _hideAt) { Hide(); return; }
            var canvas = _r.GetComponentInParent<Canvas>();
            float sc = canvas ? canvas.scaleFactor : 1;
            var area = canvas ? ((RectTransform)canvas.transform).rect.size : new Vector2(Screen.width, Screen.height) / sc;
            var m = (UnityEngine.InputSystem.Pointer.current?.position.ReadValue() ?? Vector2.zero) / sc;
            var size = _r.sizeDelta;
            float x = m.x + 18, y = m.y - 10;                       // default: below-right of the pointer
            if (x + size.x > area.x - 4) x = m.x - 18 - size.x;      // no room on the right: open to the left
            if (y - size.y < 4) y = m.y + 14 + size.y;              // no room below: open above
            x = Mathf.Clamp(x, 4, Mathf.Max(4, area.x - size.x - 4));
            y = Mathf.Clamp(y, Mathf.Min(size.y + 4, area.y - 4), area.y - 4);
            _r.anchorMin = _r.anchorMax = Vector2.zero;
            _r.anchoredPosition = new Vector2(x, y);
        }

        public static void Hide() { if (_r) _r.gameObject.SetActive(false); _hideAt = float.MaxValue; }
    }
}
