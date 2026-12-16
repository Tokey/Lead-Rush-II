using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Core
{
    /// <summary>
    /// B260 to B262: the functions of LR2Present.dll (sources and build script in Tools/NativePresent). The library is part of the
    /// Windows player only. Ask <see cref="Ready"/> first; every other call is safe only after it returned true.
    /// </summary>
    public static class LR2PresentNative
    {
        private const string Dll = "LR2Present";

        /// <summary>Settings of the presenter; the layout is LR2Config in LR2Present.cpp.</summary>
        [StructLayout(LayoutKind.Sequential, Pack = 8, CharSet = CharSet.Unicode)]
        public struct Config
        {
            public int width, height, factor, warp, hdr, debug, mouse, slots;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 520)] public string mouseReader;
        }

        /// <summary>One rendered picture; the layout is LR2Frame in LR2Present.cpp.</summary>
        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        public struct Frame
        {
            public int slot, flags;
            public long id;
            public double simTime, dt, mouseX, mouseY;
            public float r00, r01, r02, r10, r11, r12, r20, r21, r22;
            public float tanX, tanY, degX, degY, pitch, pitchMin, pitchMax, extraYaw, extraPitch;
            public float lens0, lens1, lens2, lens3, paperWhite, gunShare;
            public float swayX, swayY, swayZ, reserved;
        }

        /// <summary>The layout is LR2Stats in LR2Present.cpp.</summary>
        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        public struct Stats
        {
            public int state, error;
            public long shown, rendered, late;
            public double shownFps, renderedFps, inputToDisplayMs, mouseToDisplayMs, gpuMs, marginMs, periodMs;
            public int composed, mouseReader;
            public double yaw, pitch, carry;
        }

        [DllImport(Dll)] private static extern int LR2P_Capabilities();
        [DllImport(Dll)] public static extern IntPtr LR2P_RenderEvent();
        [DllImport(Dll)] public static extern IntPtr LR2P_PlainEvent();
        [DllImport(Dll)] public static extern int LR2P_EventBase();
        [DllImport(Dll)] public static extern double LR2P_Time();
        [DllImport(Dll)] public static extern int LR2P_Start(ref Config config, [In] IntPtr[] textures);
        [DllImport(Dll)] public static extern void LR2P_Stop();
        [DllImport(Dll)] public static extern int LR2P_Reserve();
        [DllImport(Dll)] public static extern void LR2P_Show(int on);
        [DllImport(Dll)] public static extern void LR2P_Options(int factor, int warp, int debug);
        [DllImport(Dll)] public static extern int LR2P_Stats(out Stats stats);
        [DllImport(Dll)] public static extern int LR2P_Mouse(out double x, out double y);
        [DllImport(Dll, CharSet = CharSet.Unicode)] public static extern void LR2P_Check(int count, string folder);
        [DllImport(Dll, CharSet = CharSet.Unicode)] public static extern void LR2P_Dump(int count, string folder);
        [DllImport(Dll)] public static extern void LR2P_TestMouse(double countsPerSecond);
        [DllImport(Dll)] public static extern int LR2P_ReflexMode(int lowLatency, int boost, int minimumIntervalUs);
        [DllImport(Dll)] public static extern int LR2P_ReflexSleep();
        [DllImport(Dll)] public static extern void LR2P_ReflexMarker(int type, ulong frame);
        [DllImport(Dll)] public static extern int LR2P_ReflexLatency(out double simToGpuEndMs, out double gpuMs, out int sleepStatus);
        [DllImport(Dll)] public static extern int LR2P_VideoMemory(out double budget, out double used, out double elsewhere);
        [DllImport(Dll)] public static extern int LR2P_PumpMouse();
        [DllImport(Dll)] private static extern double LR2P_SdrWhite();

        private static int _caps = -1;

        /// <summary>True in the Windows player with Direct3D 12 and the library in place.</summary>
        public static bool Ready => (Caps & 1) != 0;
        /// <summary>True when the NVIDIA driver offers Reflex.</summary>
        public static bool Reflex => (Caps & 2) != 0;

        /// <summary>Brightness in nits at which Windows shows normal white beside HDR pictures (the slider in its display settings), or 0.</summary>
        public static float WindowsWhite
        {
            get
            {
                if (!Ready) return 0f;
                try { return (float)LR2P_SdrWhite(); }
                catch (EntryPointNotFoundException) { return 0f; }
            }
        }

        private static int Caps
        {
            get
            {
                if (_caps >= 0) return _caps;
                _caps = 0;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12) return _caps;
                try { _caps = LR2P_Capabilities(); }
                catch (Exception e) { Debug.LogWarning("[LR2] LR2Present.dll is not usable: " + e.Message); }
#endif
                return _caps;
            }
        }
    }
}
