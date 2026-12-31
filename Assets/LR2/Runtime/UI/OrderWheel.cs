// B322 (user 12-18 11:01): "pressing v will pull up the instruction wheel, flanck, follow, cover rish instead of tuping in the chat.
// Order for the bots (or fellow players)". Hold V (or the left shoulder button), point with the mouse (or the right stick) and let
// go: the order goes to the team mate bots, and team mates who are people see it on their screen. Esc or the right mouse button
// closes the wheel without an order; a left click gives the order at once. The view stands still while the wheel is open, and
// the soldier can still move.
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LR2.UI
{
    public class OrderWheel : MonoBehaviour
    {
        /// <summary>True while the wheel is open: the player's look stands still and the gun does not fire.</summary>
        public static bool IsOpen { get; private set; }
        /// <summary>True while the wheel is open and until the left mouse button that closed it is let go.</summary>
        public static bool HoldFire { get; private set; }
        /// <summary>True while the wheel is open and until the right mouse button that cancelled it is let go.</summary>
        public static bool HoldAim { get; private set; }
        /// <summary>Frame number on which the wheel was closed, so Escape does not also open the pause menu.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        private static bool? s_inputQol;
        public static bool InputQoLEnabled => s_inputQol ??= !LR2RunFlags.HasFlag("-lr2NoInputQoL");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_inputQol = null;
            IsOpen = false;
            HoldFire = false;
            HoldAim = false;
            ClosedFrame = -1;
            Instance = null;
        }

        private const string WheelHint = "POINT AND LET GO  ·  ESC CANCELS";
        private const float Radius = 190f, Inner = 62f, PickDistance = 26f, CursorLimit = 140f;
        private static Sprite _disc;

        private InputAction _open, _stick;
        private RectTransform _root;
        private CanvasGroup _group;
        private Image[] _wedges;
        private TextMeshProUGUI[] _labels;
        private TextMeshProUGUI _centre, _hint;
        private RectTransform _pointer;
        private Vector2 _cursor;
        private int _pick = -1;
        private Combatant _me;
        private UITheme _theme;
        private bool _clickHeld;
        private bool _rmbHeld;
        private bool _pictureHold;

        public static OrderWheel Instance { get; private set; }

        /// <summary>Scripted pictures: shows the wheel open with one order picked, or closes it (pick below 0).</summary>
        public void ShowForPicture(int pick)
        {
            if (pick < 0) { _pictureHold = false; Close(); _group.alpha = 0f; return; }
            _pictureHold = true;
            IsOpen = true;
            float a = pick * 360f / SquadOrders.Wheel.Length * Mathf.Deg2Rad;
            _cursor = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 100f;
            _pick = pick;
            _hint.text = WheelHint;
            Paint();
            _group.alpha = 1f;
        }

        public static OrderWheel Mount(Transform hudParent)
        {
            var go = new GameObject("OrderWheel", typeof(RectTransform));
            go.transform.SetParent(hudParent, false);
            go.transform.SetAsLastSibling();
            var w = go.AddComponent<OrderWheel>();
            w.Build((RectTransform)go.transform);
            return w;
        }

        private void OnEnable()
        {
            Instance = this;
            SquadOrders.Called += OnCalled;
            LR2Bindings.Changed += Bind;
            Bind();
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
            SquadOrders.Called -= OnCalled;
            LR2Bindings.Changed -= Bind;
            Close();
            HoldFire = false;
            HoldAim = false;
            _rmbHeld = false;
            _open?.Disable(); _open?.Dispose(); _open = null;
            _stick?.Disable(); _stick?.Dispose(); _stick = null;   // Bind makes both again
        }

        private void Bind()
        {
            _open?.Disable(); _open?.Dispose();
            _open = new InputAction("OrderWheel", InputActionType.Button, LR2Bindings.GetPrimaryBindingPath("OrderWheel", "<Keyboard>/v"));
            _open.AddBinding("<Gamepad>/leftShoulder");
            _open.Enable();
            if (_stick == null)
            {
                _stick = new InputAction("OrderWheelStick", InputActionType.Value, "<Gamepad>/rightStick");
                _stick.Enable();
            }
        }

        // ------------------------------------------------------------------ building
        private static Sprite Disc()
        {
            if (_disc != null) return _disc;
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[N * N];
            float c = (N - 1) * 0.5f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = Mathf.Clamp01((1f - d) * c * 0.5f); // a soft edge of about two pixels
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _disc = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
            _disc.hideFlags = HideFlags.HideAndDontSave;
            return _disc;
        }

        private TextMeshProUGUI Text(Transform parent, string name, float size, Vector2 pos, Vector2 box, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = box;
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_theme != null && _theme.headingFont != null) t.font = _theme.headingFont;
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.color = Color.white;
            t.raycastTarget = false;
            return t;
        }

        private Image Circle(Transform parent, string name, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            var img = go.AddComponent<Image>();
            img.sprite = Disc();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private void Build(RectTransform rt)
        {
            _theme = Resources.Load<UITheme>("LR2/UITheme");
            _root = rt;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(Radius * 2f, Radius * 2f);
            _group = rt.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.interactable = false;
            _group.blocksRaycasts = false;

            int n = SquadOrders.Wheel.Length;
            float step = 360f / n, gap = 2.5f;
            _wedges = new Image[n];
            _labels = new TextMeshProUGUI[n];
            for (int i = 0; i < n; i++)
            {
                var w = Circle(rt, "Wedge" + i, Radius * 2f, new Color(0.03f, 0.035f, 0.045f, 0.92f));
                w.type = Image.Type.Filled;
                w.fillMethod = Image.FillMethod.Radial360;
                w.fillOrigin = (int)Image.Origin360.Top;
                w.fillClockwise = true;
                w.fillAmount = (step - gap) / 360f;
                // wedge i is centred on i * step degrees, clockwise from the top
                w.rectTransform.localEulerAngles = new Vector3(0f, 0f, step * 0.5f - gap * 0.5f - i * step);
                _wedges[i] = w;
            }
            Circle(rt, "Hole", Inner * 2f, new Color(0.02f, 0.025f, 0.03f, 0.92f));
            for (int i = 0; i < n; i++)
            {
                float a = i * step * Mathf.Deg2Rad, r = (Radius + Inner) * 0.5f + 4f;
                _labels[i] = Text(rt, "Label" + i, 21f, new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r, new Vector2(118f, 52f), FontStyles.Bold);
                _labels[i].lineSpacing = -28f;
                _labels[i].text = SquadOrders.Label(SquadOrders.Wheel[i]).Replace(" ", "\n");
            }
            _centre = Text(rt, "Centre", 19f, Vector2.zero, new Vector2(Inner * 1.8f, 56f), FontStyles.Bold);
            _centre.lineSpacing = -28f;
            _hint = Text(rt, "Hint", 20f, new Vector2(0f, -Radius - 26f), new Vector2(480f, 30f), FontStyles.Normal);
            if (_theme != null && _theme.bodyFont != null) _hint.font = _theme.bodyFont;
            _hint.color = Color.white;
            LR2UIPolish.OnScene(_hint);

            var p = Circle(rt, "Pointer", 10f, Color.white);
            _pointer = p.rectTransform;
        }

        // ------------------------------------------------------------------ use
        private bool CanOpen()
        {
            if (Time.timeScale <= 0f || Cursor.lockState != CursorLockMode.Locked) return false;
            if (TacticalChatSystem.IsTyping || LR2.World.KillcamDirector.IsPlaying) return false;
            var mm = MatchManager.Instance;
            if (mm == null || mm.State != MatchState.Playing) return false;
            if (_me == null || !_me.IsLocalPlayer) _me = Combatant.FindLocalPlayer();
            return _me != null && _me.IsAlive;
        }

        private void Update()
        {
            if (_open == null || _pictureHold) return;
            var mouse = Mouse.current;
            if (_clickHeld && (mouse == null || !mouse.leftButton.isPressed)) _clickHeld = false;
            if (_rmbHeld && (mouse == null || !mouse.rightButton.isPressed)) _rmbHeld = false;
            HoldFire = IsOpen || _clickHeld;
            HoldAim = InputQoLEnabled && (IsOpen || _rmbHeld);

            if (!IsOpen)
            {
                if (_open.WasPressedThisFrame() && CanOpen()) Open();
                Fade();
                return;
            }
            bool rmbCancel = mouse != null && mouse.rightButton.wasPressedThisFrame;
            if (!CanOpen() || (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) || rmbCancel)
            {
                if (InputQoLEnabled && rmbCancel) _rmbHeld = true;
                Close();
                HoldAim = InputQoLEnabled && _rmbHeld;
                Fade();
                return;
            }

            if (mouse != null) _cursor += mouse.delta.ReadValue() * 0.6f;
            Vector2 stick = _stick != null ? _stick.ReadValue<Vector2>() : Vector2.zero;
            if (stick.magnitude > 0.5f) _cursor = stick.normalized * CursorLimit;
            _cursor = Vector2.ClampMagnitude(_cursor, CursorLimit);
            int n = SquadOrders.Wheel.Length;
            int pick = -1;
            if (_cursor.magnitude >= PickDistance)
            {
                float deg = Mathf.Atan2(_cursor.x, _cursor.y) * Mathf.Rad2Deg; // clockwise from the top
                if (deg < 0f) deg += 360f;
                pick = Mathf.RoundToInt(deg / (360f / n)) % n;
            }
            if (pick != _pick)
            {
                _pick = pick;
                if (pick >= 0) Click(0.7f);
            }
            Paint();

            bool give = _open.WasReleasedThisFrame() || (mouse != null && mouse.leftButton.wasPressedThisFrame);
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) _clickHeld = true;
            if (give)
            {
                var call = _pick >= 0 ? SquadOrders.Wheel[_pick] : SquadCall.None;
                Close();
                if (call != SquadCall.None) { SquadOrders.Give(_me, call); Click(1.4f); }
            }
            HoldFire = IsOpen || _clickHeld;
            HoldAim = InputQoLEnabled && (IsOpen || _rmbHeld);
            Fade();
        }

        private void Open()
        {
            IsOpen = true;
            _cursor = Vector2.zero;
            _pick = -1;
            bool team = MatchManager.Instance != null && MatchManager.Instance.IsTeamMode;
            _hint.text = team ? WheelHint : "NO TEAM IN THIS MODE";
            Paint();
        }

        private void Close()
        {
            if (InputQoLEnabled && IsOpen) ClosedFrame = Time.frameCount;
            IsOpen = false;
            _pick = -1;
        }

        private void Fade()
        {
            if (_group == null) return;
            _group.alpha = Mathf.MoveTowards(_group.alpha, IsOpen ? 1f : 0f, Time.unscaledDeltaTime * 12f);
        }

        private void Paint()
        {
            Color accent = _theme != null ? _theme.accent : new Color(1f, 0.71f, 0.28f);
            for (int i = 0; i < _wedges.Length; i++)
            {
                bool on = i == _pick;
                _wedges[i].color = on ? new Color(accent.r, accent.g, accent.b, 0.92f) : new Color(0.03f, 0.035f, 0.045f, 0.90f);
                _labels[i].color = on ? new Color(0.06f, 0.06f, 0.06f, 1f) : Color.white;
            }
            _centre.text = _pick >= 0 ? SquadOrders.Label(SquadOrders.Wheel[_pick]) : "ORDERS";
            _centre.color = _pick >= 0 ? accent : Color.white;
            if (_pointer != null) _pointer.anchoredPosition = Vector2.ClampMagnitude(_cursor, Radius - 12f);
        }

        private static void Click(float pitch)
        {
            var common = LR2.Audio.LR2CommonSounds.Instance;
            if (common != null) LR2.Audio.LR2Audio.Play2D(common.uiClick, pitch);
        }

        /// <summary>An order was given somewhere: a person on this PC's team sees it on the screen.</summary>
        private void OnCalled(Combatant leader, SquadCall call, string ackName)
        {
            if (leader == null) return;
            if (_me == null || !_me.IsLocalPlayer) _me = Combatant.FindLocalPlayer();
            if (leader == _me)
            {
                HUDController.Notify("ORDER: " + SquadOrders.Label(call) + (ackName == null ? "  (no bot on the team)" : ""));
                return;
            }
            if (_me == null || TeamUtil.AreHostile(_me, leader)) return;
            HUDController.Notify(leader.DisplayName.ToUpperInvariant() + ": " + SquadOrders.Label(call));
            Click(1.1f);
        }
    }
}
