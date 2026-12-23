using System;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B213: command-line graphics pins. They override the saved settings for this run only and are never written to
    /// PlayerPrefs, so a bench can fix its rendering without touching the player's choices.
    /// <list type="bullet">
    /// <item><c>-lr2Quality &lt;name|index&gt;</c>: HDRP quality level by name (Performant, Balanced, High Fidelity) or index.</item>
    /// <item><c>-lr2NoRayTracing</c>: DXR off whatever the setting says.</item>
    /// <item><c>-lr2Sky Physical|Hdri</c>: sky mode for this run.</item>
    /// <item><c>-lr2LegacyLighting</c>: the pre-B213 lighting controller (SSR/GI/AO only, GI off without DXR, sky untouched);
    /// the HLI bench uses it so iterations stay comparable with the ones before the lighting revamp.</item>
    /// <item><c>-lr2Upscaler Auto|Native|STP|TAAU|FSR1|DLSS|FSR2</c> and <c>-lr2UpscalerQuality Auto|Quality|Balanced|Performance|Ultra</c>
    /// (B258): upscaler for this run. Without it a bench run renders native.</item>
    /// <item><c>-lr2RtQuality Light|Full</c>, <c>-lr2RtParts gi,refl,ao,sun</c> (B258): how much is ray traced, to measure each part.</item>
    /// <item><c>-lr2ClusterRange N</c> (B257): range in metres of the light list that ray-traced bounces read.</item>
    /// <item><c>-lr2RtCull frustum|none|sphere:M|solid:DEG</c> (B283): which objects HDRP puts into the ray tracing scene: all in the
    /// widened view (HDRP's default), all, all within M metres, or only those that look at least DEG degrees wide from the camera.
    /// <c>-lr2RtShadowCull 0|1</c>: HDRP's widened shadow culling of lamps for ray tracing (on by default).</item>
    /// <item><c>-lr2DlssPreset K|L|M|J|F|default</c> (12-17): NVIDIA's DLSS model for this run, in place of the one in the pipeline asset
    /// (K, the first transformer model). L and M are the second transformer generation: sharper and steadier, and slower.</item>
    /// <item><c>-lr2FpsCap N</c> (B256): frame rate limit for this run, to see the game as a slow machine shows it.</item>
    /// <item><c>-lr2LightShots</c>: capture lighting comparison screenshots (see LR2.World.LightingShots).</item>
    /// <item><c>-lr2FrameGen 1..4</c>, <c>-lr2FrameWarp 0|1</c> (B260, B262), <c>-lr2Reflex 0|1|2</c> (B261), <c>-lr2Hdr 0|1</c> (B259):
    /// generated pictures, frame warp, NVIDIA Reflex and HDR output for this run. Without them a scripted run has none of the four.</item>
    /// <item>Checks of the presenter: <c>-lr2PresentLog</c> (one line a second), <c>-lr2PresentCheck N</c> (N predicted pictures next to the
    /// rendered ones), <c>-lr2PresentDump N</c> (N pictures as shown), <c>-lr2PresentCheckAt S</c> (seconds after the start, default 20),
    /// <c>-lr2PresentFolder PATH</c>, <c>-lr2TestMouse N</c> (a made-up mouse that goes N counts a second to the right), <c>-lr2PresentDebug</c>,
    /// <c>-lr2QueuedFrames N</c> (frames Unity lets wait for the card), <c>-lr2PresentDrive SCENE</c> (see LR2.World.LR2PresenterProbe).</item>
    /// </list>
    /// </summary>
    public static class LR2GraphicsCli
    {
        private static bool _parsed;
        private static int _qualityIndex = -1;
        private static bool _noRayTracing, _legacyLighting, _lightShots;
        private static int _sky = -1;
        private static string _qualityName;
        private static int _upscaler = -1, _upscalerQuality = -1, _rtQuality = -1, _fpsCap = -1;
        private static float _clusterRange = -1f;
        private static int _rtCull = -1, _rtShadowCull = -1, _dlssPreset = -1;
        private static float _rtCullValue = -1f;
        private static string _rtParts;
        private static int _frameGen = -1, _frameWarp = -1, _reflex = -1, _hdr = -1, _gsync = -1, _presentCheck, _presentDump;
        private static float _presentCheckAt = 20f, _testMouse;
        private static int _queuedFrames = -1;
        private static bool _presentLog, _presentDebug;
        private static string _presentFolder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _parsed = false; _qualityIndex = -1; _sky = -1; _qualityName = null;
            _upscaler = _upscalerQuality = _rtQuality = _fpsCap = -1; _clusterRange = -1f; _rtParts = null;
            _rtCull = _rtShadowCull = _dlssPreset = -1; _rtCullValue = -1f;
            _frameGen = _frameWarp = _reflex = _hdr = _gsync = -1; _presentCheck = _presentDump = 0; _presentCheckAt = 20f; _testMouse = 0f;
            _presentLog = _presentDebug = false; _presentFolder = null; _queuedFrames = -1;
        }

        private static void Parse()
        {
            if (_parsed) return;
            _parsed = true;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string next = i + 1 < args.Length ? args[i + 1] : null;
                if (Eq(a, "-lr2NoRayTracing")) _noRayTracing = true;
                else if (Eq(a, "-lr2LegacyLighting")) _legacyLighting = true;
                else if (Eq(a, "-lr2LightShots")) _lightShots = true;
                else if (Eq(a, "-lr2Quality") && next != null) _qualityName = next;
                else if (Eq(a, "-lr2Upscaler") && next != null) _upscaler = EnumValue<LR2UpscalerKind>(a, next);
                else if (Eq(a, "-lr2UpscalerQuality") && next != null) _upscalerQuality = EnumValue<LR2UpscaleQuality>(a, next);
                else if (Eq(a, "-lr2RtQuality") && next != null) _rtQuality = next.StartsWith("f", StringComparison.OrdinalIgnoreCase) || next == "1" ? 1 : 0;
                else if (Eq(a, "-lr2RtParts") && next != null) _rtParts = "," + next.ToLowerInvariant() + ",";
                else if (Eq(a, "-lr2ClusterRange") && next != null) float.TryParse(next, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _clusterRange);
                else if (Eq(a, "-lr2RtCull") && next != null) ParseRtCull(next);
                else if (Eq(a, "-lr2RtShadowCull") && next != null) _rtShadowCull = Number(next, 0, 1);
                else if (Eq(a, "-lr2DlssPreset") && next != null) _dlssPreset = DlssPresetNumber(next);
                else if (Eq(a, "-lr2FpsCap") && next != null) { if (int.TryParse(next, out int cap)) _fpsCap = Mathf.Clamp(cap, 5, 1000); }
                else if (Eq(a, "-lr2FrameGen") && next != null) _frameGen = Number(next, 1, 4);
                else if (Eq(a, "-lr2FrameWarp") && next != null) _frameWarp = Number(next, 0, 1);
                else if (Eq(a, "-lr2Reflex") && next != null) _reflex = Number(next, 0, 2);
                else if (Eq(a, "-lr2Hdr") && next != null) _hdr = Number(next, 0, 1);
                else if (Eq(a, "-lr2GSync") && next != null) _gsync = Number(next, 0, 1);
                else if (Eq(a, "-lr2QueuedFrames") && next != null) _queuedFrames = Number(next, 1, 4);
                else if (Eq(a, "-lr2PresentLog")) _presentLog = true;
                else if (Eq(a, "-lr2PresentDebug")) _presentDebug = true;
                else if (Eq(a, "-lr2PresentCheck") && next != null) _presentCheck = Mathf.Max(0, Number(next, 0, 40));
                else if (Eq(a, "-lr2PresentDump") && next != null) _presentDump = Mathf.Max(0, Number(next, 0, 80));
                else if (Eq(a, "-lr2PresentFolder") && next != null) _presentFolder = next;
                else if (Eq(a, "-lr2PresentCheckAt") && next != null) float.TryParse(next, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _presentCheckAt);
                else if (Eq(a, "-lr2TestMouse") && next != null) float.TryParse(next, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _testMouse);
                else if (Eq(a, "-lr2Sky") && next != null)
                    _sky = next.StartsWith("h", StringComparison.OrdinalIgnoreCase) ? 1 : next.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? 0 : -1;
            }
        }

        // NVIDIA's numbering of the render presets: default 0, A 1 ... F 6 ... J 10, K 11, L 12, M 13
        private static int DlssPresetNumber(string text)
        {
            if (int.TryParse(text, out int n)) return Mathf.Clamp(n, 0, 13);
            string t = text.Trim().ToUpperInvariant();
            if (t.StartsWith("PRESET_")) t = t.Substring(7);
            if (t == "DEFAULT" || t.Length == 0) return 0;
            int letter = t[0] - 'A' + 1;
            if (t.Length == 1 && letter >= 1 && letter <= 13) return letter;
            Debug.LogWarning($"[LR2] -lr2DlssPreset {text}: use K, L, M, J, F or default");
            return -1;
        }

        // values follow HDRP's RTASCullingMode: 0 ExtendedFrustum, 1 Sphere, 2 None, 3 SolidAngle
        private static void ParseRtCull(string text)
        {
            string t = text.ToLowerInvariant();
            int colon = t.IndexOf(':');
            string mode = colon >= 0 ? t.Substring(0, colon) : t;
            if (colon >= 0)
                float.TryParse(t.Substring(colon + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _rtCullValue);
            _rtCull = mode.StartsWith("f") ? 0 : mode.StartsWith("sp") ? 1 : mode.StartsWith("n") ? 2 : mode.StartsWith("so") ? 3 : -1;
            if (_rtCull < 0) Debug.LogWarning($"[LR2] -lr2RtCull {text}: use frustum, none, sphere:M or solid:DEG");
        }

        private static int EnumValue<T>(string flag, string text) where T : struct, Enum
        {
            if (Enum.TryParse(text, true, out T v) && Enum.IsDefined(typeof(T), v)) return Convert.ToInt32(v);
            Debug.LogWarning($"[LR2] {flag} {text}: use one of {string.Join(", ", Enum.GetNames(typeof(T)))}");
            return -1;
        }

        private static int Number(string text, int low, int high) => int.TryParse(text, out int n) ? Mathf.Clamp(n, low, high) : -1;

        private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Quality index pinned on the command line, or -1.</summary>
        public static int QualityIndex
        {
            get
            {
                Parse();
                if (_qualityIndex >= 0 || string.IsNullOrEmpty(_qualityName)) return _qualityIndex;
                var names = QualitySettings.names;
                if (names == null || names.Length == 0) return -1;
                if (int.TryParse(_qualityName, out int idx)) _qualityIndex = Mathf.Clamp(idx, 0, names.Length - 1);
                else
                    for (int i = 0; i < names.Length; i++)
                        if (Eq(names[i], _qualityName) || Eq(names[i].Replace(" ", ""), _qualityName.Replace(" ", ""))) { _qualityIndex = i; break; }
                if (_qualityIndex < 0) Debug.LogWarning($"[LR2] -lr2Quality {_qualityName}: no such quality level ({string.Join(", ", names)})");
                return _qualityIndex;
            }
        }

        public static bool NoRayTracing { get { Parse(); return _noRayTracing; } }
        public static bool LegacyLighting { get { Parse(); return _legacyLighting; } }
        public static bool LightShots { get { Parse(); return _lightShots; } }
        /// <summary>Upscaler (<see cref="LR2UpscalerKind"/>) and its quality (<see cref="LR2UpscaleQuality"/>) pinned for this run, or -1.</summary>
        public static int Upscaler { get { Parse(); return _upscaler; } }
        public static int UpscalerQuality { get { Parse(); return _upscalerQuality; } }
        /// <summary>0 light, 1 full, -1 not pinned.</summary>
        public static int RtQuality { get { Parse(); return _rtQuality; } }
        /// <summary>True when -lr2RtParts is absent or lists the part (gi, refl, ao, sun).</summary>
        public static bool RtPart(string part) { Parse(); return _rtParts == null || _rtParts.Contains("," + part + ","); }
        public static bool RtPartsPinned { get { Parse(); return _rtParts != null; } }
        public static float ClusterRange { get { Parse(); return _clusterRange; } }
        /// <summary>B283: pinned ray tracing culling (HDRP RTASCullingMode value) or -1; its metres or degrees or -1.</summary>
        public static int RtCull { get { Parse(); return _rtCull; } }
        public static float RtCullValue { get { Parse(); return _rtCullValue; } }
        /// <summary>12-17: NVIDIA DLSS render preset pinned for this run (0 default, 11 K, 12 L, 13 M), or -1.</summary>
        public static int DlssPreset { get { Parse(); return _dlssPreset; } }
        /// <summary>B283: HDRP's widened shadow culling for ray tracing pinned off (0) or on (1), or -1.</summary>
        public static int RtShadowCull { get { Parse(); return _rtShadowCull; } }
        public static int FpsCap { get { Parse(); return _fpsCap; } }
        /// <summary>B259 to B262, pinned for this run; -1 = not pinned.</summary>
        public static int FrameGen { get { Parse(); return _frameGen; } }
        public static int FrameWarp { get { Parse(); return _frameWarp; } }
        public static int Reflex { get { Parse(); return _reflex; } }
        public static int Hdr { get { Parse(); return _hdr; } }
        public static int GSync { get { Parse(); return _gsync; } }
        public static bool PresentLog { get { Parse(); return _presentLog; } }
        public static bool PresentDebug { get { Parse(); return _presentDebug; } }
        public static int PresentCheck { get { Parse(); return _presentCheck; } }
        public static int PresentDump { get { Parse(); return _presentDump; } }
        public static float PresentCheckAt { get { Parse(); return _presentCheckAt; } }
        public static string PresentFolder { get { Parse(); return _presentFolder; } }
        public static float TestMouse { get { Parse(); return _testMouse; } }
        public static int QueuedFrames { get { Parse(); return _queuedFrames; } }

        /// <summary>Sky mode pinned for this run (-1 none, 0 physical, 1 HDRI). LightingShots also sets it while capturing.</summary>
        public static int SkyOverride { get { Parse(); return _sky; } set { Parse(); _sky = value; } }
    }
}
