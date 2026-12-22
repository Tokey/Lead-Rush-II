using System;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Core;
using LR2.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace LR2.World
{
    /// <summary>
    /// The hand of the local player, for the files Input, Keys and Mouse. The Ticks hold what the game made of it once a frame; here is
    /// what came in: every rendered frame also while dead or in a menu, every key that means something in the game with the time of the
    /// device event, and every report of the mouse. A person's press and pull are finer than a frame, and only a person has them.
    /// </summary>
    public partial class ExperimentTelemetryRecorder
    {
        private struct InputFrame
        {
            public double matchTime, realTime;
            public int frame;
            public float frameDtMs, timeScale;
            public bool alive;
            public float mouseDx, mouseDy, scroll, stickYaw, stickPitch, lookYaw, lookPitch, degPerCount;
            public int inputMask, gunMask, uiMask;
            public float yaw, pitch, camYaw, camPitch, camRoll, fov, shownFps, latencyMs;
        }

        private struct KeyEdge
        {
            public double matchTime, realTime;
            public int frame;
            public string action, control;
            public bool down;
        }

        private struct MouseReport
        {
            public double realTime;
            public int frame;
            public float dx, dy;
            public byte buttons;
        }

        private sealed class KeyHook
        {
            public string name;
            public InputAction action;
            public bool own;                    // made here, so also removed here
            public Action<InputAction.CallbackContext> started, canceled;
        }

        private ActorTracker _human;
        private PlayerInputSource _hand;
        private int _hookedSet = -1;
        private bool _laserOn, _mouseHooked, _mergeChanged;
        private byte _mouseButtons;
        private readonly List<KeyHook> _hooks = new List<KeyHook>(40);
        private readonly HashSet<string> _keysDown = new HashSet<string>();

        /// <summary>Starts the three logs when a person plays in this match; nobody else has a hand.</summary>
        private void HookInput()
        {
            _laserOn = LR2Settings.LaserEnabled;
            foreach (var tr in _trackerList)
                if (tr.isHuman && !tr.remote && tr.soldier != null) { _human = tr; break; }
            _hand = _human != null ? _human.soldier.GetComponent<PlayerInputSource>() : null;
            if (_hand == null) return;
            HookKeys();
            LR2Bindings.Changed += OnBindingsChanged;
            InputSystem.onEvent += OnInputEvent;
            _mouseHooked = true;
        }

        private void UnhookInput()
        {
            UnhookKeys();
            LR2Bindings.Changed -= OnBindingsChanged;
            if (_mouseHooked) InputSystem.onEvent -= OnInputEvent;
            _mouseHooked = false;
            if (_mergeChanged && InputSystem.settings != null) InputSystem.settings.disableRedundantEventsMerging = false;
            _mergeChanged = false;
        }

        /// <summary>The Input System adds up mouse reports that arrive between two frames, unless it is told not to. The game reads the
        /// same sum either way. Not in the editor: there the switch would be written into the project's settings.</summary>
        private void KeepMouseReports()
        {
            if (Application.isEditor || InputSystem.settings == null || InputSystem.settings.disableRedundantEventsMerging) return;
            InputSystem.settings.disableRedundantEventsMerging = true;
            _mergeChanged = true;
        }

        private void OnBindingsChanged() => _hookedSet = -1;   // hooked again in the next frame

        private void HookKeys()
        {
            UnhookKeys();
            _hookedSet = _hand.ActionSet;
            foreach (var (name, action) in _hand.NamedActions())
            {
                if (name == "Look" || name == "LookStick") continue;
                if (name == "Move")
                {
                    // one value for four keys: each direction gets an action of its own on the same key
                    foreach (var b in action.bindings)
                        if (b.isPartOfComposite) Hook("Move" + char.ToUpperInvariant(b.name[0]) + b.name.Substring(1), b.effectivePath);
                }
                else if (name == "Scroll") HookScroll(action);
                else Hook(name, action, false);
            }
            Hook("Pause", "<Keyboard>/escape");
            Hook("Scoreboard", "<Keyboard>/tab");
            Hook("GrenadeAlt", "<Keyboard>/leftAlt");
            Hook("Chat", "<Keyboard>/t");
            Hook("FullMap", LR2Bindings.GetPrimaryBindingPath("Map", "<Keyboard>/m"));
            Hook("OrderWheel", LR2Bindings.GetPrimaryBindingPath("OrderWheel", "<Keyboard>/v"));
        }

        private void Hook(string name, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            // the first check: a key that is held already when play begins counts as pressed then
            Hook(name, new InputAction(name, InputActionType.Button, path) { wantsInitialStateCheck = true }, true);
        }

        private void Hook(string name, InputAction action, bool own)
        {
            var h = new KeyHook { name = name, action = action, own = own };
            h.started = ctx => LogKey(name, ctx.control, ctx.time, true);
            h.canceled = ctx => LogKey(name, ctx.control, ctx.time, false);
            action.started += h.started;
            action.canceled += h.canceled;
            if (own) action.Enable();
            _hooks.Add(h);
            // a key that is held when play begins has no press of its own any more
            if (action.type == InputActionType.Button && action.IsPressed() && !_keysDown.Contains(name))
                LogKey(name, action.activeControl, Time.realtimeSinceStartupAsDouble, true);
        }

        private void HookScroll(InputAction action)
        {
            var h = new KeyHook { name = "NextWeapon", action = action };
            h.started = ctx =>
            {
                if (!Recording || TacticalChatSystem.IsTyping || Mathf.Abs(ctx.ReadValue<float>()) <= 0.1f) return;
                AddKey("NextWeapon", "scroll", ctx.time, true);
            };
            action.performed += h.started;
            _hooks.Add(h);
        }

        private void UnhookKeys()
        {
            // the releases of these keys will not be heard any more
            foreach (string name in _keysDown)
                if (Recording) AddKey(name, "", Time.realtimeSinceStartupAsDouble, false);
            _keysDown.Clear();
            foreach (var h in _hooks)
            {
                if (h.canceled == null) { h.action.performed -= h.started; continue; }
                h.action.started -= h.started;
                h.action.canceled -= h.canceled;
                if (!h.own) continue;
                h.action.Disable();
                h.action.Dispose();
            }
            _hooks.Clear();
        }

        /// <summary>One press or release. Nothing is written while a chat line is typed, and a release only for a press that was
        /// written, so the text of a line can not be read back from the file.</summary>
        private void LogKey(string name, InputControl control, double time, bool down)
        {
            if (!Recording) return;
            if (down)
            {
                if (TacticalChatSystem.IsTyping || !_keysDown.Add(name)) return;
            }
            else if (!_keysDown.Remove(name)) return;
            AddKey(name, control != null ? control.path : "", time, down);
        }

        private void AddKey(string name, string control, double time, bool down)
        {
            ref var k = ref _rows.keys.Add();
            k.realTime = time - _realStart;
            k.matchTime = MatchNow;
            k.frame = Time.frameCount;
            k.action = name;
            k.control = control;
            k.down = down;
        }

        private void OnInputEvent(InputEventPtr e, InputDevice device)
        {
            if (!Recording || !(device is Mouse mouse) || !(e.IsA<StateEvent>() || e.IsA<DeltaStateEvent>())) return;
            if (!mouse.delta.x.ReadUnprocessedValueFromEvent(e, out float dx)) dx = 0f;
            if (!mouse.delta.y.ReadUnprocessedValueFromEvent(e, out float dy)) dy = 0f;
            int buttons = Held(mouse.leftButton, e, 1) | Held(mouse.rightButton, e, 2) | Held(mouse.middleButton, e, 4) | Held(mouse.backButton, e, 8) |
                          Held(mouse.forwardButton, e, 16);
            if (dx == 0f && dy == 0f && buttons == _mouseButtons) return;   // only the place of the pointer
            _mouseButtons = (byte)buttons;
            ref var m = ref _rows.mouse.Add();
            m.realTime = e.time - _realStart;
            m.frame = Time.frameCount;
            m.dx = dx;
            m.dy = dy;
            m.buttons = _mouseButtons;
        }

        private int Held(InputControl<float> button, InputEventPtr e, int bit) =>
            button.ReadUnprocessedValueFromEvent(e, out float v) ? (v > 0.5f ? bit : 0) : _mouseButtons & bit;

        /// <summary>One row of the Input file: this rendered frame, whatever the game is doing.</summary>
        private void LogInputFrame(bool stopped)
        {
            if (_hand == null || _human.soldier == null) return;
            if (_hookedSet != _hand.ActionSet) HookKeys();
            var sc = _human.soldier;
            Vector2 counts = _hand.LastMouseCounts;
            // in a pause the mouse moves the pointer, until the frame in which RESUME gives it back to the view
            if (!stopped || _hand.LastDegPerCount > 0f) _human.accMouse += counts;
            bool alive = !sc.IsDead;
            ref var f = ref _rows.input.Add();
            f.matchTime = MatchNow;
            f.realTime = RealNow;
            f.frame = Time.frameCount;
            f.frameDtMs = Time.unscaledDeltaTime * 1000f;
            f.timeScale = Time.timeScale;
            f.alive = alive;
            f.mouseDx = counts.x;
            f.mouseDy = counts.y;
            f.scroll = _hand.LastScroll;
            f.stickYaw = _hand.LastStickLook.x;
            f.stickPitch = _hand.LastStickLook.y;
            if (alive) { f.lookYaw = sc.LastRawLookDelta.x; f.lookPitch = sc.LastRawLookDelta.y; }   // 0 in a pause, which gives the view no input
            f.degPerCount = _hand.LastDegPerCount;
            f.inputMask = alive && _human.inputFrame == Time.frameCount ? _human.inputNow : 0;
            f.gunMask = alive ? GunMask(sc, sc.ActiveFirearm) : 0;
            f.uiMask = UiMask(true, sc);
            f.yaw = sc.Yaw;
            f.pitch = sc.Pitch;
            var cam = sc.ViewCamera;
            if (cam != null)
            {
                Vector3 a = cam.transform.eulerAngles;
                f.camYaw = a.y;
                f.camPitch = Mathf.DeltaAngle(0f, a.x);
                f.camRoll = Mathf.DeltaAngle(0f, a.z);
                f.fov = cam.fieldOfView;
            }
            else f.camYaw = f.camPitch = f.camRoll = f.fov = float.NaN;
            bool shown = LR2FramePresenter.IsShowing;
            f.shownFps = shown ? (float)LR2FramePresenter.Stats.shownFps : float.NaN;
            f.latencyMs = shown ? (float)LR2FramePresenter.Stats.inputToDisplayMs : float.NaN;
        }
    }
}
