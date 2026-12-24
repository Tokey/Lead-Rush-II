using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B336 (user 12-19: "Give me a toggle in the settings for it too. Integrate it in our game"). The switch for the community DLSS 5
    /// neural rendering mod (ReShade <c>dxgi.dll</c> + RenoDX <c>renodx-dlss5.addon64</c> + <c>nvngx_dlssnr.dll</c>, put in the game
    /// folder by DLSS5oneclick). The game never ships those files; the switch only shows when they are next to the exe.
    /// <list type="bullet">
    /// <item>The stored state is the add-on's own: <c>NeuralUplift</c> under <c>[RenoDX.DLSS5]</c> in <c>ReShade.ini</c>, which the add-on
    /// reads when the game starts.</item>
    /// <item>A change in the menu takes effect at once: the add-on's toggle key (<c>NRToggleKey</c>, F6 by default) is posted to the game
    /// window, and the ini is written for the next start.</item>
    /// <item>The add-on works inside the game's own DLSS call, so turning it on also picks the DLSS upscaler.</item>
    /// </list>
    /// Cost measured 12-19 on an RTX 3080, Foundry, 2560x1440, DLSS Quality: 21-22 ms of graphics card time a frame (7.8 ms without,
    /// 29.5 ms with), four times what ray tracing costs there (+5.3 ms).
    /// </summary>
    public static class LR2NeuralRendering
    {
        private const string Section = "[RenoDX.DLSS5]", Key = "NeuralUplift", ToggleKeyName = "NRToggleKey";
        private static bool _probed, _available, _live;
        private static bool? _pending;          // chosen, waiting for the next start (the key could not be sent)
        private static int _toggleVk = 0x75;     // F6
        private static string _ini;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _pending = null; _probed = false; _available = false; _live = false; _toggleVk = 0x75; _ini = null; }

        /// <summary>The mod's files are next to the game (never in the editor).</summary>
        public static bool Available { get { Probe(); return _available; } }

        /// <summary>Neural rendering is running (as far as this game has switched it: F6 pressed by hand is not seen).</summary>
        public static bool Enabled
        {
            get { Probe(); return _available && (_pending ?? _live); }
            set
            {
                Probe();
                if (!_available || value == (_pending ?? _live)) return;
                if (_pending.HasValue && value == _live) { _pending = null; WriteIni(value); return; }
                if (value) PickDlss();
                bool now = PostToggle();
                if (now) _live = value; else _pending = value;
                WriteIni(value);
                Debug.Log($"[LR2] DLSS 5 neural rendering: {(value ? "on" : "off")} ({(now ? $"toggle key 0x{_toggleVk:X2} sent" : "from the next start")}, ini written)");
            }
        }

        /// <summary>Test: <c>-lr2NrToggleAt S</c> flips the switch S seconds after start (ReShade.log then says "NR toggled").</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void TestBoot()
        {
            float at = LR2RunFlags.Number("-lr2NrToggleAt", -1f);
            if (!LR2Edition.Research || at < 0f || !Available) return;
            var go = new GameObject("[LR2 DLSS5 toggle test]") { hideFlags = HideFlags.DontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<ToggleTest>().at = at;
        }

        private sealed class ToggleTest : MonoBehaviour
        {
            public float at;
            private void Update() { if (Time.realtimeSinceStartup >= at) { Enabled = !Enabled; Destroy(gameObject); } }
        }

        public static string Note =>
            !Available ? "DLSS 5 MOD NOT INSTALLED" : _pending.HasValue ? "DLSS 5 CHANGE APPLIES AT NEXT START" : Enabled ? "DLSS 5 ON: ABOUT 20 MS A FRAME ON RTX 30, NEEDS THE DLSS UPSCALER" : "DLSS 5 MOD FOUND";

        private static void Probe()
        {
            if (_probed) return;
            _probed = true;
            if (Application.isEditor) return;
            try
            {
                string dir = Path.GetDirectoryName(Application.dataPath);
                _ini = Path.Combine(dir, "ReShade.ini");
                _available = File.Exists(Path.Combine(dir, "dxgi.dll")) && File.Exists(Path.Combine(dir, "renodx-dlss5.addon64"))
                             && File.Exists(Path.Combine(dir, "nvngx_dlssnr.dll")) && File.Exists(_ini);
                if (!_available) return;
                _live = ReadIni(Key, "1") != "0";           // the add-on's default is on
                if (int.TryParse(ReadIni(ToggleKeyName, "117"), out int vk) && vk > 0 && vk < 256) _toggleVk = vk;
                Debug.Log($"[LR2] DLSS 5 neural rendering mod found: {(_live ? "on" : "off")} at start, toggle key 0x{_toggleVk:X2}");
            }
            catch (Exception e) { _available = false; Debug.LogWarning("[LR2] DLSS 5 mod probe failed: " + e.Message); }
        }

        private static void PickDlss()
        {
            int mode = LR2Settings.UpscalerMode;
            bool dlssNow = mode == (int)LR2UpscalerKind.DLSS || (mode == (int)LR2UpscalerKind.Auto && UpscalerBackend.IsDlssAvailable);
            if (dlssNow) return;
            LR2Settings.UpscalerMode = (int)LR2UpscalerKind.DLSS;
            LR2Settings.Apply();
        }

        // ------------------------------------------------------------------ ReShade.ini

        private static string ReadIni(string key, string fallback)
        {
            bool inSection = false;
            foreach (var raw in File.ReadAllLines(_ini))
            {
                string line = raw.Trim();
                if (line.StartsWith("[")) { inSection = line.Equals(Section, StringComparison.OrdinalIgnoreCase); continue; }
                if (inSection && line.StartsWith(key + "=", StringComparison.Ordinal)) return line.Substring(key.Length + 1).Trim();
            }
            return fallback;
        }

        private static void WriteIni(bool on)
        {
            try
            {
                var lines = new System.Collections.Generic.List<string>(File.ReadAllLines(_ini));
                int sec = lines.FindIndex(l => l.Trim().Equals(Section, StringComparison.OrdinalIgnoreCase));
                if (sec < 0) { lines.Add(""); lines.Add(Section); sec = lines.Count - 1; }
                int at = -1;
                for (int i = sec + 1; i < lines.Count && !lines[i].TrimStart().StartsWith("["); i++)
                    if (lines[i].TrimStart().StartsWith(Key + "=", StringComparison.Ordinal)) { at = i; break; }
                string v = Key + "=" + (on ? "1" : "0");
                if (at >= 0) lines[at] = v; else lines.Insert(sec + 1, v);
                // written beside it and moved over: ReShade keeps all its settings in this file, a stop half way would lose them
                string part = _ini + ".new";
                File.WriteAllLines(part, lines);
                File.Move(part, _ini, true);
            }
            catch (Exception e) { Debug.LogWarning("[LR2] DLSS 5: could not write ReShade.ini: " + e.Message); }
        }

        // ------------------------------------------------------------------ the add-on's hotkey

        // INPUT on 64-bit Windows: type, then the union at 8 (KEYBDINPUT), 40 bytes in all (the union is MOUSEINPUT's 32)
        [StructLayout(LayoutKind.Explicit, Size = 40)]
        private struct KeyInput
        {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public ushort vk;
            [FieldOffset(10)] public ushort scan;
            [FieldOffset(12)] public uint flags;
            [FieldOffset(16)] public uint time;
            [FieldOffset(24)] public IntPtr extra;
        }
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, KeyInput[] inputs, int size);
        [DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint code, uint mapType);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        /// <summary>The add-on reads the real keyboard (a posted window message does not reach it, tested 12-19), so the toggle key goes
        /// in through SendInput, and only while this game's window has the focus (the player just clicked the setting); otherwise the
        /// change waits for the next start through the ini.</summary>
        private static bool PostToggle()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            GetWindowThreadProcessId(fg, out uint pid);
            if (pid != (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return false;
            ushort scan = (ushort)(MapVirtualKeyW((uint)_toggleVk, 0) & 0xff);
            var keys = new[]
            {
                new KeyInput { type = 1, vk = (ushort)_toggleVk, scan = scan, flags = 0 },
                new KeyInput { type = 1, vk = (ushort)_toggleVk, scan = scan, flags = 2 },      // KEYEVENTF_KEYUP
            };
            return SendInput(2, keys, Marshal.SizeOf<KeyInput>()) == 2;
        }
    }
}
