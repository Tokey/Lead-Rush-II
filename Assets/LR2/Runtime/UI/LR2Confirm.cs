using System;
using LR2.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// B224: the small "are you sure" panel before Quit, Main Menu and Restart. It is built in code on its own canvas, so no
    /// scene and no prefab has to be built again. It has no animation and only uses unscaled time, so a paused match
    /// (time scale 0) keeps it alive. -lr2NoConfirm turns it off. Scripted runs act at once, as before, unless -lr2Confirm.
    /// </summary>
    public sealed class LR2Confirm : MonoBehaviour
    {
        private static LR2Confirm s_panel;
        private static int s_closedFrame = -1;
        private static bool? s_enabled;

        private TMP_Text _title, _body, _actionLabel;
        private Button _cancel, _action;
        private Selectable _opener;
        private Action _onConfirm;
        private GameObject _lastFocus;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_panel = null; s_closedFrame = -1; s_enabled = null; }

        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoConfirm")
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Confirm"));

        public static bool IsOpen => s_panel != null && s_panel.gameObject.activeSelf;

        /// <summary>Menus leave the keys alone while this is true. It stays true for the frame the panel closes in, so one
        /// press of Escape does not also close the screen underneath.</summary>
        public static bool Blocking => IsOpen || s_closedFrame == Time.frameCount;

        /// <summary>Asks first, then runs <paramref name="onConfirm"/>. With the panel switched off it runs at once.</summary>
        public static void Ask(string title, string body, string action, Selectable opener, Action onConfirm)
        {
            if (!Enabled) { onConfirm?.Invoke(); return; }
            if (IsOpen) return;
            if (s_panel == null) s_panel = Build();
            var p = s_panel;
            p._title.text = title;
            p._body.text = body;
            p._actionLabel.text = action;
            p._opener = opener;
            p._onConfirm = onConfirm;
            p.gameObject.SetActive(true);
            p._lastFocus = p._cancel.gameObject;
            LR2UIFocus.Select(p._cancel.gameObject);
        }

        /// <summary>Closes without doing anything and gives the focus back to the button that opened the panel.</summary>
        public static void Cancel()
        {
            if (!IsOpen) return;
            if (SettingsPanel.SettingsFixEnabled)
            {
                var cs = LR2.Audio.LR2CommonSounds.Instance;
                if (cs != null && cs.uiBack != null && cs.uiBack.IsValid) LR2.Audio.LR2QolAudio.Play2D(cs.uiBack);
            }
            var opener = s_panel._opener;
            s_panel.Close();
            if (opener != null) LR2UIFocus.Select(opener.gameObject);
        }

        private void Close()
        {
            s_closedFrame = Time.frameCount;
            _onConfirm = null;
            _opener = null;
            gameObject.SetActive(false);
            var es = EventSystem.current;
            if (es != null) es.SetSelectedGameObject(null);
        }

        private void Accept()
        {
            var act = _onConfirm;
            Close();
            act?.Invoke();
        }

        // Enter and the south button press the focused button through the input module, so only back is read here.
        private void Update()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame))
            {
                Cancel();
                return;
            }
            // the focus cannot leave the two buttons: a click on the shade would otherwise leave the keys dead
            var es = EventSystem.current;
            if (es == null) return;
            var sel = es.currentSelectedGameObject;
            if (sel == _cancel.gameObject || sel == _action.gameObject) _lastFocus = sel;
            else LR2UIFocus.Select(_lastFocus);
        }

        private static LR2Confirm Build()
        {
            var theme = Resources.Load<UITheme>("LR2/UITheme");
            Color accent = theme != null ? theme.accent : new Color(1f, 0.71f, 0.28f);
            Color dim = theme != null ? theme.textDim : new Color(1f, 1f, 1f, 0.55f);

            if (EventSystem.current == null && FindAnyObjectByType<EventSystem>() == null)
                DontDestroyOnLoad(new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)));

            var go = new GameObject("LR2_Confirm", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000; // over the menus and the save notice, under the loading screen
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;   // B224: 1920 x 1080 units always fit, also on an ultrawide screen
            var p = go.AddComponent<LR2Confirm>();

            var shade = Box("Shade", go.transform, new Color(0.01f, 0.012f, 0.015f, 0.78f), Vector2.zero, Vector2.zero);
            shade.raycastTarget = true; // nothing underneath can be clicked
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;

            var card = Box("Card", shade.transform, new Color(0.03f, 0.035f, 0.045f, 0.96f), Vector2.zero, new Vector2(760f, 320f));
            Box("Top", card.transform, accent, new Vector2(0f, 158.5f), new Vector2(760f, 3f));
            p._title = Label("Title", card.transform, theme != null ? theme.headingFont : null, 48f, Color.white,
                             new Vector2(0f, 90f), new Vector2(700f, 64f));
            p._body = Label("Body", card.transform, theme != null ? theme.bodyFont : null, 24f, dim,
                            new Vector2(0f, 20f), new Vector2(680f, 70f));
            p._body.textWrappingMode = TextWrappingModes.Normal;

            p._cancel = Choice(card.transform, "Cancel", new Vector2(-165f, -86f), theme, accent, out var cancelLabel);
            cancelLabel.text = "CANCEL";
            p._action = Choice(card.transform, "Accept", new Vector2(165f, -86f), theme, accent, out p._actionLabel);
            Wire(p._cancel, p._action);
            Wire(p._action, p._cancel);
            p._cancel.onClick.AddListener(Cancel);
            p._action.onClick.AddListener(p.Accept);
            go.SetActive(false);
            return p;
        }

        // every direction goes to the other button, so navigation never reaches the screen underneath
        private static void Wire(Button from, Button to) => from.navigation = new Navigation
        {
            mode = Navigation.Mode.Explicit,
            selectOnLeft = to, selectOnRight = to, selectOnUp = to, selectOnDown = to
        };

        private static Image Box(string name, Transform parent, Color color, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return img;
        }

        private static TMP_Text Label(string name, Transform parent, TMP_FontAsset font, float size, Color color, Vector2 pos, Vector2 box)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            t.rectTransform.anchoredPosition = pos;
            t.rectTransform.sizeDelta = box;
            return t;
        }

        // the same colours, accent bar and ticks as LR2UIBuilder.Btn
        private static Button Choice(Transform parent, string name, Vector2 pos, UITheme theme, Color accent, out TMP_Text label)
        {
            var img = Box("Button_" + name, parent, new Color(0.07f, 0.08f, 0.09f, 0.96f), pos, new Vector2(300f, 62f));
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.highlightedColor = new Color(1.7f, 1.6f, 1.4f, 1f);
            colors.pressedColor = new Color(2.1f, 1.9f, 1.6f, 1f);
            colors.selectedColor = colors.highlightedColor; // the focused button must be plain to see here
            colors.fadeDuration = 0.05f;
            b.colors = colors;
            var bar = Box("Accent", img.transform, accent, Vector2.zero, new Vector2(6f, 62f));
            var brt = bar.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0f, 0.5f);
            brt.pivot = new Vector2(0f, 0.5f);
            brt.localScale = new Vector3(0f, 1f, 1f);
            label = Label("Label", img.transform, theme != null ? theme.headingFont : null, 31f,
                          theme != null ? theme.text : Color.white, Vector2.zero, new Vector2(280f, 62f));
            img.gameObject.AddComponent<UIButtonFX>().accentBar = brt;
            return b;
        }
    }

    /// <summary>
    /// B224: gives every menu screen a focused button when it opens, so arrow keys and a gamepad work from the first press.
    /// -lr2NoAutoFocus turns it off. Scripted runs keep the old behaviour unless -lr2AutoFocus.
    /// </summary>
    public struct LR2UIFocus
    {
        private static bool? s_enabled;

        private CanvasGroup _screen;
        private int _part;
        private bool _pending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; }

        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoAutoFocus")
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2AutoFocus"));

        /// <summary>Selects without the hover tick: the player did not move anything.</summary>
        public static void Select(GameObject go)
        {
            var es = EventSystem.current;
            if (es == null || es.alreadySelecting) return;
            UIButtonFX.Quiet = true;
            es.SetSelectedGameObject(go);
            UIButtonFX.Quiet = false;
        }

        /// <summary>Forgets the screen, so the next <see cref="Tick"/> focuses it again.</summary>
        public void Reset() { _screen = null; _part = 0; _pending = false; }

        /// <summary>
        /// Call each frame with the screen in front, or null. <paramref name="part"/> changes when tabs swap what the
        /// screen shows. Acts when the screen opens, and on a navigation press when the focus has been lost (a mouse
        /// click on the background clears it).
        /// </summary>
        public void Tick(CanvasGroup screen, Selectable preferred, int part = 0)
        {
            if (!Enabled) return;
            var es = EventSystem.current;
            if (es == null) return;
            if (screen != _screen || part != _part)
            {
                // a screen that closed must not keep the focus: south and Enter would still be sent to its button
                if (screen == null && _screen != null && IsInside(es.currentSelectedGameObject, _screen)) es.SetSelectedGameObject(null);
                _screen = screen;
                _part = part;
                _pending = screen != null;
            }
            if (screen == null || !screen.interactable) return; // a sliding screen takes no input until it has arrived
            if (!_pending && !NavPressed()) return;
            _pending = false;
            var held = es.currentSelectedGameObject;
            if (IsInside(held, screen) && held.activeInHierarchy && held.TryGetComponent<Selectable>(out var s) && s.IsInteractable()) return;
            var pick = Usable(preferred) ? preferred : null;
            if (pick == null)
                foreach (var candidate in screen.GetComponentsInChildren<Selectable>())
                    if (Usable(candidate) && !(candidate is Slider) && !(candidate is Scrollbar) && !(candidate is TMP_InputField)) { pick = candidate; break; }
            if (pick != null) Select(pick.gameObject);
        }

        private static bool IsInside(GameObject go, CanvasGroup screen) => go != null && go.transform.IsChildOf(screen.transform);

        private static bool Usable(Selectable s) => s != null && s.isActiveAndEnabled && s.IsInteractable();

        private static bool NavPressed()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame
                || kb.rightArrowKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame)) return true;
            var pad = Gamepad.current;
            if (pad == null) return false;
            var d = pad.dpad;
            var l = pad.leftStick;
            return d.up.wasPressedThisFrame || d.down.wasPressedThisFrame || d.left.wasPressedThisFrame || d.right.wasPressedThisFrame
                || l.up.wasPressedThisFrame || l.down.wasPressedThisFrame || l.left.wasPressedThisFrame || l.right.wasPressedThisFrame;
        }
    }
}
