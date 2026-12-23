using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// The parts of the interface that is built in code: one look for panels, buttons, keys and text, the look of the menus
    /// (LR2UIBuilder.Btn, <see cref="LR2Confirm"/>). Sizes are units of a 1920 x 1080 screen; a wider screen has more of them to the side.
    /// </summary>
    public static class LR2UIKit
    {
        public static readonly Color Panel = new Color(0.026f, 0.031f, 0.04f, 0.985f);
        public static readonly Color PanelThin = new Color(0.02f, 0.024f, 0.031f, 0.94f);
        public static readonly Color Raised = new Color(0.07f, 0.08f, 0.09f, 0.96f);
        public static readonly Color Row = new Color(1f, 1f, 1f, 0.035f);
        public static readonly Color Line = new Color(1f, 1f, 1f, 0.12f);
        public static readonly Color OnAccent = new Color(0.05f, 0.05f, 0.05f, 1f);
        public static readonly Color Good = new Color(0.45f, 0.82f, 0.52f, 1f);

        private static UITheme s_theme;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_theme = null;

        public static UITheme Theme => s_theme != null ? s_theme : s_theme = Resources.Load<UITheme>("LR2/UITheme");
        public static Color Accent => Theme != null ? Theme.accent : new Color(1f, 0.71f, 0.28f);
        public static Color Text => Theme != null ? Theme.text : new Color(1f, 1f, 1f, 0.92f);
        /// <summary>Side notes: quieter than <see cref="Text"/>, still 4.5 to 1 on every plate of this kit, also in front of a white sky.</summary>
        public static readonly Color Dim = new Color(1f, 1f, 1f, 0.74f);
        public static Color Bad => Theme != null ? Theme.enemy : new Color(1f, 0.3f, 0.27f);

        public static RectTransform Canvas(string name, Transform parent, int order, out Canvas canvas, out CanvasGroup group)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            if (parent != null) go.transform.SetParent(parent, false);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            group = go.GetComponent<CanvasGroup>();
            return (RectTransform)go.transform;
        }

        /// <summary>Buttons need one in the scene. The matches have it; a map started by itself may not.</summary>
        public static void NeedEvents(Transform owner)
        {
            if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule)).transform.SetParent(owner, false);
        }

        /// <summary>Puts a part at a corner, an edge or the middle (0..1) of what it is in, and <paramref name="pos"/> from there.</summary>
        public static T At<T>(T part, Vector2 anchor, Vector2 pos, Vector2 size) where T : Component
        {
            var rt = (RectTransform)part.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return part;
        }

        public static T Fill<T>(T part) where T : Component
        {
            var rt = (RectTransform)part.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return part;
        }

        public static RectTransform Group(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static Image Box(Transform parent, string name, Color color)
        {
            var img = Group(parent, name).gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>A panel with the accent line along its top. It keeps clicks from what lies under it.</summary>
        public static Image Card(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var card = At(Box(parent, name, Panel), anchor, pos, size);
            card.raycastTarget = true;
            At(Box(card.transform, "Top", Accent), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(size.x, 3f));
            return card;
        }

        public static TMP_Text Label(Transform parent, string text, float size, Color color, bool heading = false,
                                     TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var t = Group(parent, "Label").gameObject.AddComponent<TextMeshProUGUI>();
            var font = Theme == null ? null : heading ? Theme.headingFont : Theme.bodyFont;
            if (font != null) t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = heading ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;     // the heading font's lines are taller than its letters: cut, nothing would be left
            t.raycastTarget = false;
            t.text = text;
            return t;
        }

        /// <summary>A text that changes only when it says something else (a new text rebuilds its letters).</summary>
        public static void Say(TMP_Text label, string text)
        {
            if (label.text != text) label.text = text;
        }

        public static void Show(Component part, bool on)
        {
            if (part != null && part.gameObject.activeSelf != on) part.gameObject.SetActive(on);
        }

        /// <summary>A key as it is drawn everywhere: a small light frame with its name, and what it does beside it. Returns the width.</summary>
        public static float Key(Transform parent, string key, string does, Vector2 anchor, float x, float y)
        {
            var frame = At(Box(parent, "Key", new Color(0.24f, 0.255f, 0.28f, 1f)), anchor, new Vector2(x, y), new Vector2(20f, 26f));
            ((RectTransform)frame.transform).pivot = new Vector2(0f, 0.5f);
            var name = Label(frame.transform, key, 18f, Text);
            float w = Mathf.Ceil(name.GetPreferredValues(key).x) + 16f;
            frame.rectTransform.sizeDelta = new Vector2(w, 26f);
            Fill(name);
            if (string.IsNullOrEmpty(does)) return w;
            var what = At(Label(parent, does, 18f, Dim, false, TextAlignmentOptions.MidlineLeft), anchor, new Vector2(x + w + 8f, y), Vector2.zero);
            what.rectTransform.pivot = new Vector2(0f, 0.5f);
            float ww = Mathf.Ceil(what.GetPreferredValues(does).x) + 4f;
            what.rectTransform.sizeDelta = new Vector2(ww, 26f);
            return w + 8f + ww;
        }

        /// <summary>What every button of the menus does under the pointer: the accent bar at its left, a little larger, a soft tick.</summary>
        public static void Dress(Image back)
        {
            var bar = Box(back.transform, "Accent", Accent).rectTransform;
            bar.anchorMin = Vector2.zero;
            bar.anchorMax = new Vector2(0f, 1f);
            bar.pivot = new Vector2(0f, 0.5f);
            bar.offsetMin = Vector2.zero;
            bar.offsetMax = new Vector2(5f, 0f);
            bar.localScale = new Vector3(0f, 1f, 1f);
            var fx = back.gameObject.AddComponent<UIButtonFX>();
            fx.accentBar = bar;
            fx.hoverScale = 1.02f;
        }

        /// <summary>A choice that is made is amber with dark letters, one that is not is dark with light letters.</summary>
        public static void Choice(Image back, TMP_Text label, bool on)
        {
            if (back != null) back.color = on ? Accent : Raised;
            if (label != null) label.color = on ? OnAccent : Text;
        }

        /// <summary>A button of the menus. <see cref="Primary"/>: the one that goes on (amber). <see cref="On"/>: the choice that is made.</summary>
        public sealed class Button
        {
            public UnityEngine.UI.Button button;
            public Image back;
            public TMP_Text label;
            private bool _primary, _on, _enabled = true;

            public bool Primary { get => _primary; set { if (_primary != value) { _primary = value; Look(); } } }
            public bool On { get => _on; set { if (_on != value) { _on = value; Look(); } } }
            public bool Enabled { get => _enabled; set { if (_enabled != value) { _enabled = value; Look(); } } }

            internal void Look()
            {
                bool lit = (_primary || _on) && _enabled; // what cannot be pressed yet is dark, and still says what it waits for
                back.color = lit ? Accent : Raised;
                label.color = !_enabled ? Dim : lit ? OnAccent : Text;
                button.interactable = _enabled;
                var c = button.colors;
                c.normalColor = c.selectedColor = Color.white;
                c.highlightedColor = lit ? new Color(1.12f, 1.1f, 1.05f, 1f) : new Color(1.7f, 1.6f, 1.4f, 1f);
                c.pressedColor = lit ? new Color(0.85f, 0.83f, 0.8f, 1f) : new Color(2.1f, 1.9f, 1.6f, 1f);
                c.disabledColor = Color.white;
                c.fadeDuration = 0.05f;
                button.colors = c;
            }
        }

        public static Button Press(Transform parent, string text, float size, Vector2 anchor, Vector2 pos, Vector2 box, Action onClick, bool primary = false)
        {
            var b = new Button { back = At(Box(parent, "Button_" + text, Raised), anchor, pos, box) };
            b.back.raycastTarget = true;
            // the hover makes it a little larger: from its middle, wherever it hangs
            var rt = b.back.rectTransform;
            rt.anchoredPosition += (new Vector2(0.5f, 0.5f) - anchor) * box;
            rt.pivot = new Vector2(0.5f, 0.5f);
            b.button = b.back.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.button.navigation = new Navigation { mode = Navigation.Mode.None };
            b.button.onClick.AddListener(() =>
            {
                // a clicked button would keep the focus and take the next Enter for itself
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                onClick?.Invoke();
            });
            Dress(b.back);
            b.label = Fill(Label(b.back.transform, text, size, Text, true));
            b.label.margin = new Vector4(12f, 0f, 12f, 0f);
            b.Primary = primary;
            b.Look();
            return b;
        }
    }
}
