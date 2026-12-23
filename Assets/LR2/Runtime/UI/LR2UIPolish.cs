using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// One look for the widgets that come out of the UI prefabs (settings, mode rules, pause, end screen): the same dark buttons
    /// with an amber focus, icon arrows, thin sliders and clear switches as the lobby. It runs once when a screen wakes up and only
    /// changes colours, sizes and pictures; what a control does, its order and its navigation stay as built.
    /// </summary>
    public static class LR2UIPolish
    {
        public static readonly Color Amber = new Color(1f, 0.71f, 0.28f, 1f);
        /// <summary>Text and icons on top of an amber button.</summary>
        public static readonly Color OnAmber = new Color(0.05f, 0.05f, 0.05f, 1f);
        /// <summary>A button at rest. The hover and focus tints multiply it, so it must not be black.</summary>
        public static readonly Color ButtonFace = new Color(0.075f, 0.085f, 0.097f, 0.96f);
        public static readonly Color Card = new Color(0.028f, 0.034f, 0.042f, 0.90f);
        /// <summary>White at a low alpha shows much brighter than its number (linear colours): rows stay at 2 %.</summary>
        public static readonly Color RowBand = new Color(1f, 1f, 1f, 0.012f);
        /// <summary>The arrow buttons at the two ends of a stepper.</summary>
        public static readonly Color ArrowFace = new Color(0.075f, 0.085f, 0.097f, 0.96f);
        public static readonly Color DangerFace = new Color(0.20f, 0.055f, 0.05f, 0.85f);
        private static readonly Color Track = new Color(0.13f, 0.145f, 0.165f, 1f);

        // ------------------------------------------------------------------ buttons
        /// <summary>Normal, hover, focus, pressed and disabled tints of a dark button; an amber one only gets a little lighter or darker.</summary>
        public static void States(Selectable s, bool amberFace)
        {
            if (s == null) return;
            var cb = s.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = amberFace ? new Color(1f, 1.12f, 1.35f, 1f) : new Color(1.9f, 1.85f, 1.7f, 1f);
            cb.selectedColor = amberFace ? new Color(1f, 1.12f, 1.35f, 1f) : new Color(1.9f, 1.85f, 1.7f, 1f);
            cb.pressedColor = amberFace ? new Color(0.8f, 0.8f, 0.8f, 1f) : new Color(2.9f, 2.3f, 1.4f, 1f);
            cb.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.45f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            s.colors = cb;
        }

        public static void Button(Button b, bool primary = false, float fontSize = 0f)
        {
            if (b == null) return;
            if (b.TryGetComponent<Image>(out var img)) img.color = primary ? new Color(Amber.r, Amber.g, Amber.b, 0.95f) : ButtonFace;
            States(b, primary);
            var label = b.GetComponentInChildren<TMP_Text>(true);
            if (label == null) return;
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            label.rectTransform.offsetMin = new Vector2(12f, 0f);
            label.rectTransform.offsetMax = new Vector2(-12f, 0f);
            label.enableAutoSizing = true;
            label.fontSizeMin = 13f;
            label.fontSizeMax = fontSize > 0f ? fontSize : Mathf.Min(label.fontSize, 26f);
            label.color = primary ? OnAmber : new Color(1f, 1f, 1f, 0.94f);
        }

        /// <summary>A tab: amber with dark text when it is the open one, a dark button when it is not.</summary>
        public static void Tab(Button b, bool active)
        {
            if (b == null) return;
            if (b.TryGetComponent<Image>(out var img)) img.color = active ? new Color(Amber.r, Amber.g, Amber.b, 0.95f) : ButtonFace;
            States(b, active);
            var label = b.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.color = active ? OnAmber : new Color(1f, 1f, 1f, 0.86f);
        }

        /// <summary>The arrow buttons were the characters "&lt;" and "&gt;", which the heading font does not have: icons instead.</summary>
        private static void Chevron(Button b, bool right)
        {
            var label = b.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.gameObject.SetActive(false);
            if (b.TryGetComponent<Image>(out var img)) img.color = ArrowFace;
            States(b, false);
            var ic = Picture(b.transform, "Chevron", new Color(1f, 1f, 1f, 0.9f));
            ic.sprite = LR2Icons.Get(right ? "chev-right" : "chev-left");
            ic.rectTransform.anchorMin = ic.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            ic.rectTransform.sizeDelta = new Vector2(18f, 18f);
        }

        // ------------------------------------------------------------------ sliders and switches
        private static void SliderLook(Slider s)
        {
            var bg = s.transform.Find("Background");
            if (bg != null && bg.TryGetComponent<Image>(out var bgi))
            {
                bgi.sprite = null;
                bgi.color = Track;
                Bar((RectTransform)bg, 6f, 0f, 0f);
            }
            var area = s.transform.Find("Fill Area");
            if (area != null) Bar((RectTransform)area, 6f, 0f, 0f);
            if (s.fillRect != null)
            {
                s.fillRect.sizeDelta = Vector2.zero;
                if (s.fillRect.TryGetComponent<Image>(out var fi)) { fi.sprite = null; fi.color = Amber; }
            }
            var slide = s.transform.Find("Handle Slide Area");
            if (slide != null) { var rt = (RectTransform)slide; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
            if (s.handleRect != null)
            {
                s.handleRect.sizeDelta = new Vector2(8f, -12f);
                if (s.handleRect.TryGetComponent<Image>(out var hi)) { hi.sprite = null; hi.color = Color.white; }
            }
            var cb = s.colors;
            cb.normalColor = new Color(0.88f, 0.88f, 0.88f, 1f);
            cb.highlightedColor = Color.white;
            cb.selectedColor = Amber;
            cb.pressedColor = Amber;
            cb.disabledColor = new Color(0.35f, 0.35f, 0.35f, 1f);
            cb.fadeDuration = 0.08f;
            s.colors = cb;
        }

        /// <summary>A slider that cannot be moved shows it: no amber on its track.</summary>
        public static void SliderState(Slider s)
        {
            if (s != null && s.fillRect != null && s.fillRect.TryGetComponent<Image>(out var fi))
                fi.color = s.interactable ? Amber : new Color(0.24f, 0.25f, 0.27f, 1f);
        }

        /// <summary>
        /// The 22 pixel tick becomes a switch. The toggle fades only its own graphic, so that graphic is the whole amber track; the knob
        /// of the "on" side sits on it in the colour of the dark track, which hides it by itself while the switch is off.
        /// </summary>
        private static void SwitchLook(Toggle t)
        {
            var root = (RectTransform)t.transform;
            root.sizeDelta = new Vector2(root.sizeDelta.x, 34f);
            var bg = t.transform.Find("Background");
            if (bg == null || t.graphic == null) return;
            var brt = (RectTransform)bg;
            brt.anchorMin = brt.anchorMax = new Vector2(0f, 0.5f);
            brt.pivot = new Vector2(0f, 0.5f);
            brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = new Vector2(56f, 26f);
            if (bg.TryGetComponent<Outline>(out var ol)) ol.enabled = false;
            if (bg.TryGetComponent<Image>(out var bi)) { bi.sprite = null; bi.color = Track; }
            var off = Picture(bg, "OffKnob", new Color(0.62f, 0.64f, 0.67f, 1f));
            off.rectTransform.anchorMin = off.rectTransform.anchorMax = off.rectTransform.pivot = new Vector2(0f, 0.5f);
            off.rectTransform.anchoredPosition = new Vector2(4f, 0f);
            off.rectTransform.sizeDelta = new Vector2(22f, 18f);
            var g = t.graphic.rectTransform;
            g.SetAsLastSibling();
            g.anchorMin = Vector2.zero;
            g.anchorMax = Vector2.one;
            g.offsetMin = g.offsetMax = Vector2.zero;
            if (t.graphic is Image gi) gi.sprite = null;
            t.graphic.color = Amber;
            var on = Picture(g, "OnKnob", Track);
            on.rectTransform.anchorMin = on.rectTransform.anchorMax = on.rectTransform.pivot = new Vector2(1f, 0.5f);
            on.rectTransform.anchoredPosition = new Vector2(-4f, 0f);
            on.rectTransform.sizeDelta = new Vector2(22f, 18f);
            var cb = t.colors;
            cb.normalColor = cb.highlightedColor = cb.selectedColor = Color.white;
            cb.pressedColor = Color.white;
            cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            t.colors = cb;
        }

        // ------------------------------------------------------------------ rows
        private static RectTransform Child(Transform root, string name)
        {
            foreach (Transform c in root) if (c.name == name) return c as RectTransform;
            return null;
        }

        /// <summary>
        /// The rows of the prefab panels are a "Label_X", a "Slot_X" and for sliders a "Value_X" on the same height. Every row gets a
        /// faint band, its controls end on one right edge, and the band lights up while a control of the row has the focus.
        /// </summary>
        public static void Rows(Transform root, float rowWidth, float bandHeight)
        {
            const float labelW = 248f, gap = 14f;
            var slots = new System.Collections.Generic.List<RectTransform>();
            foreach (Transform t in root) if (t.name.StartsWith("Slot_", System.StringComparison.Ordinal)) slots.Add((RectTransform)t);
            foreach (var slot in slots)
            {
                string key = slot.name.Substring(5);
                var label = Child(root, "Label_" + key); // Find reads a name such as JUMP / MANTLE as a path
                if (label == null) continue;
                float left = label.anchoredPosition.x, y = label.anchoredPosition.y;
                var band = Picture(root, "Band_" + key, RowBand);
                band.transform.SetAsFirstSibling();
                band.rectTransform.anchorMin = band.rectTransform.anchorMax = label.anchorMin;
                band.rectTransform.pivot = new Vector2(0f, 0.5f);
                band.rectTransform.anchoredPosition = new Vector2(left - 14f, y);
                band.rectTransform.sizeDelta = new Vector2(rowWidth + 28f, bandHeight);

                float slotW = rowWidth - labelW - gap;
                var value = Child(root, "Value_" + key);
                if (value != null)
                {
                    value.pivot = new Vector2(1f, 0.5f);
                    value.anchoredPosition = new Vector2(left + rowWidth, y);
                    value.sizeDelta = new Vector2(96f, 34f);
                    if (value.TryGetComponent<TMP_Text>(out var vt)) { vt.color = new Color(1f, 1f, 1f, 0.92f); vt.fontSize = 20f; }
                    slotW -= 104f;
                }
                slot.sizeDelta = new Vector2(slotW, slot.sizeDelta.y);
                foreach (var n in new[] { "Bg", "TopBorder" })
                {
                    var part = slot.Find(n) as RectTransform;
                    if (part == null) continue;
                    part.sizeDelta = new Vector2(slotW, part.sizeDelta.y);
                    if (n == "TopBorder") part.gameObject.SetActive(false);
                    else if (part.TryGetComponent<Image>(out var pi)) pi.color = new Color(0.012f, 0.015f, 0.02f, 0.9f);
                }
                Widgets(slot);
                foreach (var s in slot.GetComponentsInChildren<Selectable>(true)) LR2FocusMark.OnRow(s, band);
            }
        }

        /// <summary>All buttons, sliders and switches below a transform.</summary>
        public static void Widgets(Transform root)
        {
            foreach (var b in root.GetComponentsInChildren<Button>(true))
            {
                if (b.name == "Button_<") Chevron(b, false);
                else if (b.name == "Button_>") Chevron(b, true);
                else Button(b);
            }
            foreach (var s in root.GetComponentsInChildren<Slider>(true)) SliderLook(s);
            foreach (var t in root.GetComponentsInChildren<Toggle>(true)) SwitchLook(t);
        }

        // ------------------------------------------------------------------ text over the open scene
        private static readonly System.Collections.Generic.Dictionary<TMP_FontAsset, Material> s_rims = new System.Collections.Generic.Dictionary<TMP_FontAsset, Material>();
        private static readonly System.Collections.Generic.Dictionary<TMP_FontAsset, Material> s_thinRims = new System.Collections.Generic.Dictionary<TMP_FontAsset, Material>();
        private static Sprite s_soft, s_softEdge;

        /// <summary>
        /// A dark rim around the letters, for text that stands on the picture of the match. The Shadow components of the prefab do
        /// nothing on these texts (TextMeshPro makes its mesh by itself), so white letters on a noon sky had no edge at all. One
        /// material for each font, shared by all texts; the rim is the shader's underlay. It grows with the letters, so big numbers
        /// and titles have a second material with a thin one.
        /// </summary>
        public static void OnScene(TMP_Text t)
        {
            if (t == null || t.font == null || t.font.material == null) return;
            bool big = t.fontSize >= 40f;
            var rims = big ? s_thinRims : s_rims;
            if (!rims.TryGetValue(t.font, out var rim) || rim == null)
            {
                rim = new Material(t.font.material) { name = t.font.name + " Rim", hideFlags = HideFlags.HideAndDontSave };
                // the build holds the underlay only together with the outline (the drop shadow material of TextMeshPro asks for
                // both), so both are on and the outline has no width
                rim.EnableKeyword(ShaderUtilities.Keyword_Outline);
                rim.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
                rim.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                rim.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 1f));
                rim.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
                rim.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
                rim.SetFloat(ShaderUtilities.ID_UnderlayDilate, big ? 0.42f : 0.9f);
                rim.SetFloat(ShaderUtilities.ID_UnderlaySoftness, big ? 0.25f : 0.1f);
                rims[t.font] = rim;
            }
            t.fontSharedMaterial = rim;
        }

        /// <summary>Every text below a transform, hidden ones and templates included.</summary>
        public static void AllOnScene(Transform root)
        {
            if (root == null) return;
            foreach (var t in root.GetComponentsInChildren<TMP_Text>(true))
                if (t.GetComponentInParent<OrderWheel>(true) == null) OnScene(t); // the wheel has plates of its own, and dark letters on amber
        }

        /// <summary>A dark plate without edges, for lines in the open such as the compass.</summary>
        /// <param name="keepEdge">The soft edge stays 28 wide and 10 high at any size, so the plate is whole up to there.</param>
        public static Image SoftPlate(Transform parent, Vector2 pos, Vector2 size, float alpha, bool keepEdge = false)
        {
            if (s_soft == null)
            {
                const int W = 128, H = 32;
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, name = "LR2_SoftPlate" };
                var px = new Color32[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float ex = Mathf.SmoothStep(0f, 1f, Mathf.Min(x, W - 1 - x) / (W * 0.22f)), ey = Mathf.SmoothStep(0f, 1f, Mathf.Min(y, H - 1 - y) / (H * 0.3f));
                        px[y * W + x] = new Color32(255, 255, 255, (byte)(255f * ex * ey));
                    }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                s_soft = Sprite.Create(tex, new Rect(0f, 0f, W, H), new Vector2(0.5f, 0.5f));
                s_soft.hideFlags = HideFlags.HideAndDontSave;
                s_softEdge = Sprite.Create(tex, new Rect(0f, 0f, W, H), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(29f, 10f, 29f, 10f));
                s_softEdge.hideFlags = HideFlags.HideAndDontSave;
            }
            var img = Picture(parent, "SoftPlate", new Color(0.006f, 0.008f, 0.011f, alpha));
            img.sprite = keepEdge ? s_softEdge : s_soft;
            if (keepEdge) img.type = Image.Type.Sliced;
            img.rectTransform.anchoredPosition = pos;
            img.rectTransform.sizeDelta = size;
            img.transform.SetAsFirstSibling();
            return img;
        }

        // ------------------------------------------------------------------ small helpers
        public static Image Picture(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Moves a widget that keeps its anchors.</summary>
        public static void Place(Component c, float x, float y)
        {
            if (c != null) ((RectTransform)c.transform).anchoredPosition = new Vector2(x, y);
        }

        private static void Bar(RectTransform rt, float height, float left, float right)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, -height * 0.5f);
            rt.offsetMax = new Vector2(-right, height * 0.5f);
        }
    }

    /// <summary>Keeps the icon of a button right beside its centred label, also after the text or the size of the button changed.</summary>
    public class LR2IconLabel : MonoBehaviour
    {
        private RectTransform _icon;
        private TMP_Text _label;
        private string _text;
        private float _width = -1f, _size;

        public static void On(Button b, Image icon, TMP_Text label, float size)
        {
            var c = b.gameObject.AddComponent<LR2IconLabel>();
            c._icon = icon.rectTransform;
            c._label = label;
            c._size = size;
            c._icon.anchorMin = c._icon.anchorMax = new Vector2(0.5f, 0.5f);
            c._icon.pivot = new Vector2(0f, 0.5f);
            c._icon.sizeDelta = new Vector2(size, size);
            label.rectTransform.offsetMin = new Vector2(size * 1.45f + 8f, 0f);
            label.rectTransform.offsetMax = new Vector2(-8f, 0f);
        }

        private void LateUpdate()
        {
            float w = ((RectTransform)transform).rect.width;
            if (ReferenceEquals(_text, _label.text) && Mathf.Abs(w - _width) < 0.5f) return;
            _text = _label.text;
            _width = w;
            _label.ForceMeshUpdate(true);
            float gap = _size * 0.45f, total = _label.textBounds.size.x + gap + _size;
            _icon.anchoredPosition = new Vector2(Mathf.Max(8f - w * 0.5f, -total * 0.5f), 0f);
        }
    }

    /// <summary>
    /// Shows which control the keyboard or the gamepad is on: an amber line under a button (white on an amber button), or the lit band
    /// of a settings row. A mouse click selects too, but the pointer already shows where it is, so it draws nothing.
    /// </summary>
    public class LR2FocusMark : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        private Image _mark, _band;

        public static void OnRow(Selectable s, Image band)
        {
            if (s == null) return;
            var m = s.gameObject.AddComponent<LR2FocusMark>();
            m._band = band;
            var old = band.transform.Find("Focus");
            m._mark = old != null ? old.GetComponent<Image>() : LR2UIPolish.Picture(band.transform, "Focus", LR2UIPolish.Amber);
            var rt = m._mark.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(4f, 0f);
            m._mark.enabled = false;
        }

        public void OnSelect(BaseEventData e)
        {
            if (e is PointerEventData) return;
            if (_mark == null)
            {
                _mark = LR2UIPolish.Picture(transform, "Focus", Color.white);
                var rt = _mark.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(0f, 4f);
            }
            if (_band == null)
            {
                bool amberFace = TryGetComponent<Image>(out var face) && face.color.r > 0.8f && face.color.a > 0.6f;
                _mark.color = amberFace ? Color.white : LR2UIPolish.Amber;
            }
            else _band.color = new Color(1f, 0.71f, 0.28f, 0.055f);
            _mark.enabled = true;
        }

        public void OnDeselect(BaseEventData e) => Clear();
        private void OnDisable() => Clear();

        private void Clear()
        {
            if (_mark != null) _mark.enabled = false;
            if (_band != null) _band.color = LR2UIPolish.RowBand;
        }
    }
}
