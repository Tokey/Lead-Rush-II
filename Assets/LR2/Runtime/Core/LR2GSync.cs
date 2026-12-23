using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B388 (user 12-23: "enable gsync in the game"): the display waits for the game instead of the game for the display. G-Sync works
    /// in a borderless window as well (the driver's own choice "windowed and full screen"), but only for a program that shows each
    /// picture when it is ready. The presenter of frame generation and frame warp shows one for every refresh of the display, so the
    /// two are off while G-Sync is on. The user a little later: "let it run at max fps? when fps lowers than 165 then sycn up with monitor?":
    /// so there is no limit and no V-sync by itself. Below the refresh rate the display follows the game, above it the game runs as
    /// fast as it can. V-SYNC on and FRAME LIMIT stay the player's own choice.
    /// Experiments, Turing tests, and scripted runs keep what they had; <c>-lr2GSync 0|1</c> pins it for a test.
    /// </summary>
    public static class LR2GSync
    {
        [DllImport("nvapi64", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr Query(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitCall();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PrimaryCall(out uint display);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InfoCall(uint display, [In, Out] uint[] info);

        private static int _possible = -1;
        private static uint _display;
        private static InfoCall _info;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _possible = -1; _info = null; }

        /// <summary>True when the driver says that the first display can follow the game's own rate.</summary>
        public static bool Possible
        {
            get
            {
                if (_possible < 0) _possible = Flags() >= 0 && (Flags() & 2) != 0 ? 1 : 0;
                return _possible == 1;
            }
        }

        /// <summary>What the driver reports: bit 0 on for the program in front, bit 1 possible, bit 2 asked for, bit 4 display in this mode; -1: nothing.</summary>
        public static int Flags()
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) return -1;
            try
            {
                if (_info == null)
                {
                    IntPtr init = Query(0x0150E828), primary = Query(0x1E9D8A31), info = Query(0xDF8FDA57);
                    if (init == IntPtr.Zero || primary == IntPtr.Zero || info == IntPtr.Zero) return -1;
                    if (Marshal.GetDelegateForFunctionPointer<InitCall>(init)() != 0) return -1;
                    if (Marshal.GetDelegateForFunctionPointer<PrimaryCall>(primary)(out _display) != 0) return -1;
                    _info = Marshal.GetDelegateForFunctionPointer<InfoCall>(info);
                }
                var a = new uint[6];
                a[0] = 1u << 16 | 24;
                return _info(_display, a) == 0 ? (int)(a[1] & 31) : -1;
            }
            catch (Exception) { return -1; }     // no NVIDIA driver
        }

        /// <summary>True while the game shows its pictures at its own rate.</summary>
        public static bool Active
        {
            get
            {
                if (LR2GraphicsCli.GSync >= 0) return LR2GraphicsCli.GSync == 1;
                return !LR2RunFlags.IsAutomatedRun && !LR2PerformanceGovernor.StudySessionActive && LR2Settings.GSync && Possible;
            }
        }

        private static int _was = -1;
        private static float _logAt = -1f;

        /// <summary>Once a second from <see cref="LR2Latency"/>: takes a change over (the setting, or an experiment that begins).</summary>
        public static void Tick()
        {
            int on = Active ? 1 : 0;
            if (on != _was)
            {
                bool first = _was < 0;
                _was = on;
                if (!first || on == 1) Debug.Log($"[LR2] G-Sync: {(on == 1 ? "on" : "off")}, display {Screen.currentResolution.refreshRateRatio.value:0} Hz, V-sync {QualitySettings.vSyncCount}, limit {Application.targetFrameRate}");
                _logAt = on == 1 ? Time.unscaledTime + 8f : -1f;
            }
            if (_logAt > 0f && Time.unscaledTime > _logAt)
            {
                _logAt = -1f;
                int f = Flags();
                Debug.Log($"[LR2] G-Sync: the driver says {(f < 0 ? "nothing" : $"on {f & 1}, possible {f >> 1 & 1}, asked for {f >> 2 & 1}, display {f >> 4 & 1}")}; window {Screen.fullScreenMode}, in front {Application.isFocused}");
            }
        }
    }
}
