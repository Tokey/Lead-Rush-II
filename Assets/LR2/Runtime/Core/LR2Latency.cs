using System;
using System.Collections.Generic;
using LR2.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.LowLevel;
using UnityEngine.Rendering;

namespace LR2.Core
{
    /// <summary>
    /// B261: NVIDIA Reflex Low Latency with Boost, and the newest mouse movement for every frame.
    /// Reflex lets the main thread wait until the graphics card is ready for the next frame, instead of piling up frames that wait in
    /// a queue with old input. The wait is the last thing of a frame, because Windows hands over the mouse messages right after it.
    /// Unity's own limit of waiting frames stays as it is: with a limit of one, main thread, render thread and card worked one after the
    /// other, and a frame took 20.7 instead of 14.1 ms (measured on 12-16).
    /// This class also keeps the sum of the mouse counts the game has used, which the presenter needs (<see cref="LR2FramePresenter"/>).
    /// </summary>
    public static class LR2Latency
    {
        /// <summary>0 off, 1 on, 2 on with Boost: what runs now.</summary>
        public static int ActiveMode { get; private set; }
        /// <summary>Number of the frame that is simulated now, the same one the Reflex markers carry.</summary>
        public static ulong Frame { get; private set; }
        /// <summary>Sum of the raw mouse counts that the game has read, right and down positive.</summary>
        public static double MouseX { get; private set; }
        public static double MouseY { get; private set; }
        /// <summary>Clock of the presenter (s) when the input of this frame was read.</summary>
        public static double InputTime { get; private set; }
        /// <summary>Raised right after the input of a frame was read.</summary>
        public static event Action InputRead;

        private static bool _inLoop;
        private static int _interval;
        private static float _nextApply;
        private static ulong _markedFrame;
        private static IntPtr _event, _plainEvent;
        private static int _eventBase;

        private struct LR2FrameStart { }
        private struct LR2BeforePresent { }
        private struct LR2AfterPresent { }
        private struct LR2FrameEnd { }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveMode = 0; Frame = 0; MouseX = MouseY = 0; InputTime = 0; InputRead = null; _inLoop = false;
            _interval = 0; _nextApply = 0f; _markedFrame = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!LR2PresentNative.Ready) return;
            _event = LR2PresentNative.LR2P_RenderEvent();
            _plainEvent = LR2PresentNative.LR2P_PlainEvent();
            _eventBase = LR2PresentNative.LR2P_EventBase();
            if (LR2GraphicsCli.QueuedFrames > 0) QualitySettings.maxQueuedFrames = LR2GraphicsCli.QueuedFrames;
            InstallInLoop();
            RenderPipelineManager.beginContextRendering -= RenderingStarts;
            RenderPipelineManager.beginContextRendering += RenderingStarts;
            InputSystem.onAfterUpdate -= AfterInput;
            InputSystem.onAfterUpdate += AfterInput;
            LR2Settings.Changed -= Apply;
            LR2Settings.Changed += Apply;
            Apply();
        }

        private static void InstallInLoop()
        {
            if (_inLoop) return;
            _inLoop = true;
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var top = new List<PlayerLoopSystem>(loop.subSystemList);
            for (int i = 0; i < top.Count; i++)
            {
                var phase = top[i];
                if (phase.type == typeof(UnityEngine.PlayerLoop.PreUpdate))
                {
                    var parts = new List<PlayerLoopSystem>(phase.subSystemList);
                    parts.Insert(0, new PlayerLoopSystem { type = typeof(LR2FrameStart), updateDelegate = FrameStart });
                    phase.subSystemList = parts.ToArray();
                    top[i] = phase;
                }
                else if (phase.type == typeof(UnityEngine.PlayerLoop.PostLateUpdate))
                {
                    var parts = new List<PlayerLoopSystem>(phase.subSystemList);
                    int present = parts.FindIndex(p => p.type == typeof(UnityEngine.PlayerLoop.PostLateUpdate.PresentAfterDraw));
                    if (present < 0) continue;
                    parts.Insert(present + 1, new PlayerLoopSystem { type = typeof(LR2AfterPresent), updateDelegate = AfterPresent });
                    parts.Insert(present, new PlayerLoopSystem { type = typeof(LR2BeforePresent), updateDelegate = BeforePresent });
                    phase.subSystemList = parts.ToArray();
                    top[i] = phase;
                }
            }
            top.Add(new PlayerLoopSystem { type = typeof(LR2FrameEnd), updateDelegate = FrameEnd });
            loop.subSystemList = top.ToArray();
            PlayerLoop.SetPlayerLoop(loop);
        }

        /// <summary>Takes over the setting. An experiment, a Turing test or a scripted run measures without it, unless a flag asks.</summary>
        public static void Apply()
        {
            if (!LR2PresentNative.Ready) return;
            int want = LR2GraphicsCli.Reflex >= 0 ? LR2GraphicsCli.Reflex
                : LR2RunFlags.IsAutomatedRun || LR2PerformanceGovernor.StudySessionActive ? 0 : LR2Settings.ReflexMode;
            if (!LR2PresentNative.Reflex) want = 0;
            // while the presenter shows its pictures, a rendered one for every refresh of the display is the most that can be seen
            double period = LR2FramePresenter.IsShowing ? LR2FramePresenter.Stats.periodMs : 0;
            // B386: never slower than the display's own rate; a display that follows the game made the measured period creep up
            double hz = Screen.currentResolution.refreshRateRatio.value;
            if (hz > 40 && period > 1000.0 / hz) period = 1000.0 / hz;
            int interval = want > 0 && period > 1 && period < 50 ? (int)(period * 1000) : 0;
            if (want == ActiveMode && Math.Abs(interval - _interval) < 60) return;
            if (LR2PresentNative.LR2P_ReflexMode(want > 0 ? 1 : 0, want > 1 ? 1 : 0, interval) == 0)
            {
                if (want != ActiveMode) Debug.LogWarning("[LR2] NVIDIA Reflex could not be set");
                want = 0;
            }
            if (want != ActiveMode) Debug.Log("[LR2] NVIDIA Reflex: " + (want == 0 ? "off" : want == 1 ? "on" : "on + Boost"));
            ActiveMode = want;
            _interval = interval;
        }

        private static void FrameStart()
        {
            Frame++;
            if (Time.unscaledTime >= _nextApply)
            {
                _nextApply = Time.unscaledTime + 1f;   // an experiment may have begun, or the presenter may have started
                LR2GSync.Tick();
                Apply();
            }
            if (ActiveMode > 0 || LR2FramePresenter.IsShowing) LR2PresentNative.LR2P_PumpMouse();
            if (ActiveMode > 0) LR2PresentNative.LR2P_ReflexMarker(0, Frame);   // the game's own work starts
        }

        private static void AfterInput()
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            InputTime = LR2PresentNative.LR2P_Time();
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 d = mouse.delta.ReadValue();
                MouseX += d.x;
                MouseY -= d.y;
            }
            InputRead?.Invoke();
        }

        /// <summary>The first camera of a frame: the game's own work ends and giving work to the card begins.</summary>
        private static void RenderingStarts(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (ActiveMode == 0 || _markedFrame == Frame) return;
            _markedFrame = Frame;
            LR2PresentNative.LR2P_ReflexMarker(1, Frame);
            var cmd = CommandBufferPool.Get("LR2 Reflex");
            cmd.IssuePluginEventAndData(_event, _eventBase + 1, (IntPtr)(long)Frame);
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        private static void BeforePresent()
        {
            if (ActiveMode == 0 || _markedFrame != Frame) return;
            GL.IssuePluginEvent(_plainEvent, _eventBase + 2);
            GL.IssuePluginEvent(_plainEvent, _eventBase + 3);
        }

        private static void AfterPresent()
        {
            if (ActiveMode > 0 && _markedFrame == Frame) GL.IssuePluginEvent(_plainEvent, _eventBase + 4);
        }

        private static void FrameEnd()
        {
            if (ActiveMode > 0) LR2PresentNative.LR2P_ReflexSleep();
        }
    }
}
