using LR2.Core;
using LR2.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// B224: one quiet line at the bottom of a menu that names the keys, only while the menu is used by keyboard or gamepad. The
    /// first move of the mouse takes it away, so a mouse player never sees it. The words follow the device used last.
    /// </summary>
    public sealed class LR2MenuHints : MonoBehaviour
    {
        private enum Device { Mouse, Keys, Pad }

        private Device _device = Device.Mouse;
        private Canvas _canvas;
        private CanvasGroup _group;
        private TMP_Text _text;
        private MainMenuController _menu;
        private float _nextLook;

        /// <summary>For the menu probe: the line on the screen, or null.</summary>
        public static string Shown { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            Shown = null;
            if (!LR2UIFocus.Enabled || FindAnyObjectByType<LR2MenuHints>() != null) return;
            var go = new GameObject("[LR2 Menu Hints]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2MenuHints>();
        }

        private void Update()
        {
            var mouse = Mouse.current;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame
                || kb.rightArrowKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) _device = Device.Keys;
            if (pad != null && (pad.dpad.ReadValue() != Vector2.zero || pad.leftStick.ReadValue().sqrMagnitude > 0.25f
                || pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)) _device = Device.Pad;
            if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 9f || mouse.leftButton.wasPressedThisFrame)) _device = Device.Mouse;

            var es = EventSystem.current;
            var held = es != null ? es.currentSelectedGameObject : null;
            bool show = _device != Device.Mouse && held != null && held.activeInHierarchy && Cursor.lockState != CursorLockMode.Locked
                && !LR2.Net.NetConsole.Visible;
            Shown = show ? Words() : null;
            if (_group == null)
            {
                if (!show) return;
                Build();
            }
            if (show && _text.text != Shown) _text.text = Shown;
            float want = show ? 1f : 0f;
            if (_group.alpha != want) _group.alpha = Mathf.MoveTowards(_group.alpha, want, Time.unscaledDeltaTime * 8f);
            if (_canvas.enabled != _group.alpha > 0f) _canvas.enabled = _group.alpha > 0f;
        }

        private string Words()
        {
            bool back = CanGoBack();
            if (_device == Device.Keys) return back ? "ARROWS  MOVE      ENTER  SELECT      ESC  BACK" : "ARROWS  MOVE      ENTER  SELECT";
            bool sony = Gamepad.current is DualShockGamepad;
            string select = sony ? "CROSS  SELECT" : "A  SELECT";
            return back ? select + (sony ? "      CIRCLE  BACK" : "      B  BACK") : select;
        }

        private bool CanGoBack()
        {
            if (LR2Confirm.IsOpen) return true;
            var mm = MatchManager.Instance;
            if (mm != null && mm.State == MatchState.Ended) return false;
            if (_menu == null && Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + 1f;
                _menu = FindAnyObjectByType<MainMenuController>();
            }
            return _menu == null || !_menu.AtRoot;
        }

        private void Build()
        {
            var theme = Resources.Load<UITheme>("LR2/UITheme");
            var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            go.transform.SetParent(transform, false);
            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 1001;    // over the question panel, which has keys of its own
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            _group = go.GetComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.interactable = _group.blocksRaycasts = false;
            var line = new GameObject("Line", typeof(RectTransform));
            line.transform.SetParent(go.transform, false);
            _text = line.AddComponent<TextMeshProUGUI>();
            if (theme != null && theme.bodyFont != null) _text.font = theme.bodyFont;
            _text.fontSize = 18f;
            _text.color = theme != null ? theme.textDim : new Color(1f, 1f, 1f, 0.6f);
            _text.alignment = TextAlignmentOptions.Center;
            _text.textWrappingMode = TextWrappingModes.NoWrap;
            _text.raycastTarget = false;
            var rt = _text.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 18f);
            rt.sizeDelta = new Vector2(900f, 26f);
        }
    }
}
