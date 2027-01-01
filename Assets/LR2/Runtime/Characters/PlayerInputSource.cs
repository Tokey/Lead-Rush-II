using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LR2.Characters
{
    /// <summary>
    /// Keyboard/mouse + gamepad bindings for the local player (Input System, defined in code so nothing can be
    /// lost in an asset). Produces <see cref="SoldierInput"/> for the SoldierController.
    /// </summary>
    [RequireComponent(typeof(SoldierController))]
    public class PlayerInputSource : MonoBehaviour, ISoldierInputSource
    {
        [Header("Mouse")]
        [Tooltip("Degrees of rotation per mouse count at sensitivity 1.0 (0.07 = snappy CoD-style 1:1 mouse feel).")]
        [SerializeField] private float degreesPerCount = 0.07f;

        [Header("Gamepad")]
        [SerializeField] private float gamepadYawSpeed = 260f;
        [SerializeField] private float gamepadPitchSpeed = 180f;
        [SerializeField, Range(0f, 0.5f)] private float stickDeadzone = 0.12f;

        [Header("Behaviour")]
        [SerializeField] private bool toggleAim;
        [SerializeField] private bool toggleSprint;
        [Tooltip("Sprint automatically while moving forward (no key needed).")]
        [SerializeField] private bool autoSprint;

        private InputAction _move, _look, _lookStick, _fire, _aim, _sprint, _jump, _crouch, _prone, _reload, _leanL, _leanR,
            _slot1, _slot2, _next, _scroll, _interact, _laser, _crouchHold,
            _slot3, _slot4, _grenade, _cycleScope, _fireMode, _inspect, _melee; // B136
        private bool _aimToggled, _sprintToggled;
        // B90 (user 00:13): hold X to crouch, double-tap X to slide
        private const float SlideDoubleTapSeconds = 0.3f;
        private float _lastCrouchHoldPress = -10f;

        private void OnEnable()
        {
            _move = new InputAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _move.AddBinding("<Gamepad>/leftStick");

            _look = new InputAction("Look", InputActionType.Value, "<Mouse>/delta");
            _lookStick = new InputAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick");
            _fire = new InputAction("Fire", InputActionType.Button, "<Mouse>/leftButton");
            _fire.AddBinding("<Gamepad>/rightTrigger");
            _aim = new InputAction("Aim", InputActionType.Button, "<Mouse>/rightButton");
            _aim.AddBinding("<Gamepad>/leftTrigger");
            _sprint = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
            _sprint.AddBinding("<Gamepad>/leftStickPress");
            _jump = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _jump.AddBinding("<Gamepad>/buttonSouth");
            _crouch = new InputAction("Crouch", InputActionType.Button, "<Keyboard>/c");
            _crouch.AddBinding("<Keyboard>/leftCtrl");
            _crouch.AddBinding("<Gamepad>/buttonEast");
            _prone = new InputAction("Prone", InputActionType.Button, "<Keyboard>/z");
            _prone.AddBinding("<Gamepad>/dpad/down");
            _crouchHold = new InputAction("CrouchHold", InputActionType.Button, "<Keyboard>/x");
            _crouchHold.AddBinding("<Gamepad>/rightStickPress");
            _reload = new InputAction("Reload", InputActionType.Button, "<Keyboard>/r");
            _reload.AddBinding("<Gamepad>/buttonWest");
            _leanL = new InputAction("LeanLeft", InputActionType.Button, "<Keyboard>/q");
            _leanR = new InputAction("LeanRight", InputActionType.Button, "<Keyboard>/e");
            _slot1 = new InputAction("Slot1", InputActionType.Button, "<Keyboard>/1");
            _slot2 = new InputAction("Slot2", InputActionType.Button, "<Keyboard>/2");
            _next = new InputAction("NextWeapon", InputActionType.Button, "<Gamepad>/buttonNorth");
            _scroll = new InputAction("Scroll", InputActionType.Value, "<Mouse>/scroll/y");
            _interact = new InputAction("Interact", InputActionType.Button, "<Keyboard>/f");
            _laser = new InputAction("Laser", InputActionType.Button, "<Keyboard>/l");
            // B136: knife (3) and torch (4) slots, and Kinemation's demo actions on its own keys (G, V, B, I)
            _slot3 = new InputAction("Slot3", InputActionType.Button, "<Keyboard>/3");
            _slot4 = new InputAction("Slot4", InputActionType.Button, "<Keyboard>/4");
            _grenade = new InputAction("Grenade", InputActionType.Button, "<Keyboard>/g");
            _grenade.AddBinding("<Gamepad>/rightShoulder");
            _cycleScope = new InputAction("CycleScope", InputActionType.Button, "<Keyboard>/n");
            _cycleScope.AddBinding("<Gamepad>/dpad/up");
            _fireMode = new InputAction("FireMode", InputActionType.Button, "<Keyboard>/b");
            _fireMode.AddBinding("<Gamepad>/dpad/left");
            _inspect = new InputAction("Inspect", InputActionType.Button, "<Keyboard>/i");
            _inspect.AddBinding("<Gamepad>/dpad/right");
            _melee = new InputAction("Melee", InputActionType.Button, "<Keyboard>/f");

            ActionSet++;
            ApplyBindingsFromRegistry();
            LR2Bindings.Changed -= ApplyBindingsFromRegistry;
            LR2Bindings.Changed += ApplyBindingsFromRegistry;

            foreach (var a in All()) a.Enable();
        }

        private void OnDisable()
        {
            LR2Bindings.Changed -= ApplyBindingsFromRegistry;
            foreach (var a in All())
            {
                if (a == null) continue;
                a.Disable();
                a.Dispose();
            }
        }

        public string GetActiveBindingPath(string actionName)
        {
            var a = FindActionByName(actionName);
            if (a == null) return string.Empty;
            int idx = a == _move ? 1 : 0;
            return idx < a.bindings.Count ? a.bindings[idx].effectivePath : string.Empty;
        }

        private InputAction FindActionByName(string actionName) => actionName switch
        {
            "Move" => _move,
            "Fire" => _fire,
            "Aim" => _aim,
            "Sprint" => _sprint,
            "Jump" => _jump,
            "Crouch" => _crouch,
            "Prone" => _prone,
            "CrouchHold" => _crouchHold,
            "Reload" => _reload,
            "LeanLeft" => _leanL,
            "LeanRight" => _leanR,
            "Interact" => _interact,
            "Laser" => _laser,
            "Slot1" => _slot1,
            "Slot2" => _slot2,
            "Slot3" => _slot3,
            "Slot4" => _slot4,
            "Grenade" => _grenade,
            "CycleScope" => _cycleScope,
            "FireMode" => _fireMode,
            "Inspect" => _inspect,
            "Melee" => _melee,
            _ => null
        };

        private void ApplyBindingsFromRegistry()
        {
            SyncAction(_move, "Move", 1, "<Keyboard>/w");
            SyncAction(_fire, "Fire", 0, "<Mouse>/leftButton");
            SyncAction(_aim, "Aim", 0, "<Mouse>/rightButton");
            SyncAction(_sprint, "Sprint", 0, "<Keyboard>/leftShift");
            SyncAction(_jump, "Jump", 0, "<Keyboard>/space");
            SyncAction(_crouch, "Crouch", 0, "<Keyboard>/c");
            SyncAction(_prone, "Prone", 0, "<Keyboard>/z");
            SyncAction(_crouchHold, "CrouchHold", 0, "<Keyboard>/x");
            SyncAction(_reload, "Reload", 0, "<Keyboard>/r");
            SyncAction(_leanL, "LeanLeft", 0, "<Keyboard>/q");
            SyncAction(_leanR, "LeanRight", 0, "<Keyboard>/e");
            SyncAction(_interact, "Interact", 0, "<Keyboard>/f");
            SyncAction(_laser, "Laser", 0, "<Keyboard>/l");
            SyncAction(_slot1, "Slot1", 0, "<Keyboard>/1");
            SyncAction(_slot2, "Slot2", 0, "<Keyboard>/2");
            SyncAction(_slot3, "Slot3", 0, "<Keyboard>/3");
            SyncAction(_slot4, "Slot4", 0, "<Keyboard>/4");
            SyncAction(_grenade, "Grenade", 0, "<Keyboard>/g");
            SyncAction(_cycleScope, "CycleScope", 0, "<Keyboard>/n");
            SyncAction(_fireMode, "FireMode", 0, "<Keyboard>/b");
            SyncAction(_inspect, "Inspect", 0, "<Keyboard>/i");
            SyncAction(_melee, "Melee", 0, "<Keyboard>/f");
            if (LR2.UI.OrderWheel.InputQoLEnabled && _crouch != null && _crouch.bindings.Count > 1)
            {
                bool crouchRebound = !string.Equals(LR2Bindings.GetPrimaryBindingPath("Crouch", "<Keyboard>/c"), "<Keyboard>/c", System.StringComparison.OrdinalIgnoreCase);
                bool leftCtrlUsedElsewhere = false;
                var allActions = LR2Bindings.Actions;
                for (int i = 0; i < allActions.Count; i++)
                {
                    var act = allActions[i];
                    if (act == null || act.name == "Crouch") continue;
                    string p = LR2Bindings.GetPrimaryBindingPath(act.name, string.Empty);
                    if (string.Equals(p, "<Keyboard>/leftCtrl", System.StringComparison.OrdinalIgnoreCase))
                    {
                        leftCtrlUsedElsewhere = true;
                        break;
                    }
                }
                bool wasEnabled = _crouch.enabled;
                if (wasEnabled) _crouch.Disable();
                if (crouchRebound || leftCtrlUsedElsewhere) _crouch.ApplyBindingOverride(1, string.Empty);
                else _crouch.RemoveBindingOverride(1);
                if (wasEnabled) _crouch.Enable();
            }
        }

        private static void SyncAction(InputAction target, string registryName, int bindingIndex, string fallbackPath)
        {
            if (target == null || bindingIndex < 0 || bindingIndex >= target.bindings.Count) return;
            string path = LR2Bindings.GetPrimaryBindingPath(registryName, fallbackPath);
            if (string.IsNullOrEmpty(path)) return;
            bool wasEnabled = target.enabled;
            if (wasEnabled) target.Disable();
            target.ApplyBindingOverride(bindingIndex, path);
            if (wasEnabled) target.Enable();
        }

        // B334 (user 12-19: "Alt also fires grenades"): left Alt throws a grenade too, next to the rebindable key. A tap throws
        // when Alt comes up, a press held for AltCommitSec throws then; Alt+Tab, Alt+F4, Alt+Enter or losing the window spoil the
        // press, so leaving the game never throws one.
        private const float AltCommitSec = 0.2f;
        private float _altDownAt = -1f;
        private bool _altSpoiled;

        private bool LeftAltGrenade()
        {
            var kb = Keyboard.current;
            if (kb == null) { _altDownAt = -1f; return false; }
            var alt = kb.leftAltKey;
            if (alt.wasPressedThisFrame) { _altDownAt = Time.unscaledTime; _altSpoiled = false; }
            if (_altDownAt < 0f) return false;
            if (!Application.isFocused || kb.tabKey.isPressed || kb.f4Key.isPressed || kb.enterKey.isPressed || kb.escapeKey.isPressed
                || Time.unscaledTime - _altDownAt > 0.6f)              // not read for a while (menu): a stale press never throws
                _altSpoiled = true;
            bool released = alt.wasReleasedThisFrame || !alt.isPressed;
            bool held = alt.isPressed && Time.unscaledTime - _altDownAt >= AltCommitSec;
            if (!released && !held) return false;
            _altDownAt = -1f;
            return !_altSpoiled;
        }

        private InputAction[] All() => new[]
        {
            _move, _look, _lookStick, _fire, _aim, _sprint, _jump, _crouch, _prone, _reload, _leanL, _leanR, _slot1, _slot2, _next,
            _scroll, _interact, _laser, _crouchHold, _slot3, _slot4, _grenade, _cycleScope, _fireMode, _inspect, _melee
        };

        /// <summary>B262: degrees the view turns for one raw mouse count to the right (x) and down (y), for the frame warp.</summary>
        public Vector2 DegreesPerCount(SoldierController soldier)
        {
            float perCount = degreesPerCount * LookSensitivity(soldier);
            return new Vector2(perCount, LR2Settings.InvertY ? -perCount : perCount);
        }

        /// <summary>B260: degrees the stick turned the view in the last frame (right and down positive).</summary>
        public Vector2 LastStickLook { get; private set; }

        private static float LookSensitivity(SoldierController soldier) =>
            LR2Settings.MouseSensitivity * (soldier.IsAiming ? LR2Settings.AdsSensitivityMultiplier * soldier.ScopeSensitivity : 1f);

        // ------------------------------------------------------------------ for the match log (read only, the game uses none of this)
        private int _logFrame = -1;      // the frame GetInput last filled the three values below
        private Vector2 _logCounts;
        private float _logDegPerCount, _logScroll;

        // The soldier does not ask for input while he is dead, so on such a frame the device is read here instead: what the
        // hand did must be in the log even when the game throws it away.
        /// <summary>Mouse counts of this frame before any sensitivity, in the device's own sign. Also filled with the order wheel
        /// open, while dead, paused or with a free cursor.</summary>
        public Vector2 LastMouseCounts => _logFrame == Time.frameCount ? _logCounts : ReadCounts();
        /// <summary>Degrees one mouse count turned the view this frame; 0 when the view did not take the mouse.</summary>
        public float LastDegPerCount => _logFrame == Time.frameCount ? _logDegPerCount : 0f;
        /// <summary>Scroll wheel of this frame, as the device reports it.</summary>
        public float LastScroll => _logFrame == Time.frameCount ? _logScroll : ReadScroll();
        /// <summary>Degrees per mouse count at sensitivity 1 (the prefab's number).</summary>
        public float DegreesPerCountBase => degreesPerCount;
        // the prefab's own switches count too, not only the player's settings
        public bool EffectiveToggleAim => toggleAim || LR2Settings.ToggleAim;
        public bool EffectiveToggleSprint => toggleSprint || LR2Settings.ToggleSprint;
        public bool EffectiveAutoSprint => autoSprint || LR2Settings.AutoSprint;

        /// <summary>Counts up when the actions are made anew, so that who listens to them can listen to the new ones.</summary>
        public int ActionSet { get; private set; }

        /// <summary>Every input action of this player with its name, for the key log and the bindings in the match's Meta file.</summary>
        public IEnumerable<(string action, InputAction input)> NamedActions()
        {
            foreach (var a in All())
                if (a != null) yield return (a.name, a);
        }

        /// <summary>The jump key went down in this frame: read by the killcam, while the dead soldier takes no input.</summary>
        internal bool JumpPressed => _jump != null && _jump.enabled && _jump.WasPressedThisFrame();

        private Vector2 ReadCounts() => _look != null && _look.enabled ? _look.ReadValue<Vector2>() : Vector2.zero;
        private float ReadScroll() => _scroll != null && _scroll.enabled ? _scroll.ReadValue<float>() : 0f;

        public void GetInput(SoldierController soldier, ref SoldierInput input)
        {
            LastStickLook = Vector2.zero;
            // before the early returns: the log wants the mouse also on frames whose input is thrown away
            _logFrame = Time.frameCount;
            _logCounts = ReadCounts();
            _logScroll = ReadScroll();
            _logDegPerCount = 0f;
            if (soldier == null || soldier.IsDead)
            {
                _aimToggled = false;
                _sprintToggled = false;
                input.ClearAll();
                return;
            }
            bool gameplayFocused = (Cursor.lockState == CursorLockMode.Locked || LR2.World.LR2PresenterProbe.Driving || LR2.World.LR2InputProbe.Driving) && Time.timeScale > 0f
                                   && Time.frameCount != LR2.UI.GameMenuController.ResumedFrame;
            if (!gameplayFocused)
            {
                _aimToggled = false;
                if (LR2.UI.OrderWheel.InputQoLEnabled) _sprintToggled = false;
                input.ClearAll();
                return;
            }

            input.absoluteLook = false;
            input.move = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);

            float sens = LookSensitivity(soldier);
            Vector2 counts = LR2FramePresenter.TestLook(out Vector2 test) ? test : _look.ReadValue<Vector2>();
            _logCounts = counts;
            _logDegPerCount = LR2.UI.OrderWheel.IsOpen ? 0f : degreesPerCount * sens;   // with the wheel open the view stands
            Vector2 mouse = counts * (degreesPerCount * sens);
            Vector2 stick = _lookStick.ReadValue<Vector2>();
            if (stick.magnitude < stickDeadzone) stick = Vector2.zero;
            stick = stick * stick.magnitude; // response curve
            Vector2 pad = new Vector2(stick.x * gamepadYawSpeed, stick.y * gamepadPitchSpeed) * (Time.deltaTime * sens);
            LastStickLook = new Vector2(pad.x, LR2Settings.InvertY ? pad.y : -pad.y);
            Vector2 look = mouse + pad;
            input.look = new Vector2(look.x, LR2Settings.InvertY ? look.y : -look.y);
            // B322: the mouse points on the order wheel while it is open; the view stands still and the gun is quiet
            if (LR2.UI.OrderWheel.IsOpen) { input.look = Vector2.zero; LastStickLook = Vector2.zero; }

            input.fire = _fire.IsPressed() && !LR2.UI.OrderWheel.HoldFire;
            bool qol = LR2.UI.OrderWheel.InputQoLEnabled;
            bool useToggleAim = toggleAim || LR2Settings.ToggleAim;
            if (useToggleAim)
            {
                if (qol)
                {
                    if (_aim.WasPressedThisFrame() && !LR2.UI.OrderWheel.IsOpen && !LR2.UI.OrderWheel.HoldAim)
                        _aimToggled = !_aimToggled;
                    if (LR2.UI.OrderWheel.IsOpen
                        || (_sprint.WasPressedThisFrame() && input.move.y > 0.35f)
                        || _reload.WasPressedThisFrame()
                        || _grenade.WasPressedThisFrame()
                        || _melee.WasPressedThisFrame()
                        || (!soldier.IsEditingAttachments && (_slot1.WasPressedThisFrame() || _slot2.WasPressedThisFrame() || _slot3.WasPressedThisFrame())))
                        _aimToggled = false;
                }
                else
                {
                    if (_aim.WasPressedThisFrame()) _aimToggled = !_aimToggled;
                }
                input.aim = _aimToggled;
            }
            else input.aim = _aim.IsPressed();
            if (LR2.UI.OrderWheel.IsOpen || (qol && LR2.UI.OrderWheel.HoldAim)) input.aim = false; // the right button closes the wheel

            bool useAutoSprint = autoSprint || LR2Settings.AutoSprint;
            bool useToggleSprint = toggleSprint || LR2Settings.ToggleSprint;
            if (useAutoSprint) input.sprint = input.move.y > 0.7f;
            else if (useToggleSprint)
            {
                if (_sprint.WasPressedThisFrame()) _sprintToggled = !_sprintToggled;
                if (input.move.y < 0.3f) _sprintToggled = false;
                input.sprint = _sprintToggled;
            }
            else input.sprint = _sprint.IsPressed();

            input.jump |= _jump.WasPressedThisFrame();
            input.crouch |= _crouch.WasPressedThisFrame();
            input.prone |= _prone.WasPressedThisFrame();
            input.crouchHold = _crouchHold.IsPressed();
            if (_crouchHold.WasPressedThisFrame())
            {
                // second press inside the window: slide (SoldierMovement checks that the player still carries sprint speed)
                if (Time.unscaledTime - _lastCrouchHoldPress <= SlideDoubleTapSeconds) { input.slide = true; _lastCrouchHoldPress = -10f; }
                else _lastCrouchHoldPress = Time.unscaledTime;
            }
            input.reload |= _reload.WasPressedThisFrame();
            input.interact |= _interact.WasPressedThisFrame();
            if (_laser.WasPressedThisFrame())
            {
                LR2Settings.LaserEnabled = !LR2Settings.LaserEnabled;
                // the switch is heard and read: without it a laser that is off looks like a fault (user 12-16)
                if (qol)
                {
                    float laserPitch = LR2Settings.LaserEnabled ? 1.14f : 0.86f;
                    var fl = FoleyLibrary.Instance;
                    var common = LR2.Audio.LR2CommonSounds.Instance;
                    if (fl != null && fl.selector != null && fl.selector.IsValid)
                        LR2.Audio.LR2QolAudio.Play2D(fl.selector, 0.85f, laserPitch, 0f, 40);
                    else if (common != null && common.uiClick != null && common.uiClick.IsValid)
                        LR2.Audio.LR2QolAudio.Play2D(common.uiClick, 1.6f, laserPitch, 0f, 40);
                }
                else
                {
                    var common = LR2.Audio.LR2CommonSounds.Instance;
                    if (common != null) LR2.Audio.LR2Audio.Play2D(common.uiClick, 1.6f);
                }
                LR2.UI.HUDController.Notify(LR2Settings.LaserEnabled ? "LASER ON" : "LASER OFF");
            }
            input.lean = (_leanR.IsPressed() ? 1f : 0f) - (_leanL.IsPressed() ? 1f : 0f);

            input.grenade |= _grenade.WasPressedThisFrame() || LeftAltGrenade();
            input.cycleScope |= _cycleScope.WasPressedThisFrame();
            input.fireMode |= _fireMode.WasPressedThisFrame();
            input.inspect |= _inspect.WasPressedThisFrame();
            input.melee |= _melee.WasPressedThisFrame();
            if (LR2.World.LR2PresenterProbe.Driving) LR2.World.LR2PresenterProbe.Steer(ref input);

            if (soldier.IsEditingAttachments)
            {
                // Kinemation's attachment editing: 1 barrel, 2 grip, 3 sight (the slot keys are free while the gun is held up)
                if (_slot1.WasPressedThisFrame()) input.attachmentSlot = 1;
                if (_slot2.WasPressedThisFrame()) input.attachmentSlot = 2;
                if (_slot3.WasPressedThisFrame()) input.attachmentSlot = 3;
                return;
            }
            if (_slot1.WasPressedThisFrame()) input.weaponSlot = 0;
            if (_slot2.WasPressedThisFrame()) input.weaponSlot = 1;
            if (_slot3.WasPressedThisFrame()) input.weaponSlot = 2; // B136: knife
            if (_slot4.WasPressedThisFrame()) input.weaponSlot = 3; // B429: the weapon from a case
            float scroll = _scroll.ReadValue<float>();
            if (qol)
            {
                input.nextWeapon |= _next.WasPressedThisFrame();
                if (!LR2.UI.OrderWheel.IsOpen && input.weaponSlot < 0 && Mathf.Abs(scroll) > 0.1f && soldier.Items.Count > 1)
                {
                    int count = soldier.Items.Count;
                    int dir = scroll < 0f ? 1 : -1;
                    input.weaponSlot = (soldier.ActiveSlot + dir + count) % count;
                }
            }
            else
            {
                input.nextWeapon |= _next.WasPressedThisFrame() || Mathf.Abs(scroll) > 0.1f;
            }
        }
    }
}
