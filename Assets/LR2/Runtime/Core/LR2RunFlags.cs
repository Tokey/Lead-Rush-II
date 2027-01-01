using System;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B226 review (12-14): one answer to "is a script driving this run?". Runtime features that change frame time or the
    /// picture on their own (the performance governor, the countdown inspect) must stay off on benches, media captures and
    /// headless checks, and each feature used to keep its own partial list of flags.
    /// </summary>
    public static class LR2RunFlags
    {
        // Every runtime flag that starts a scripted run: the HLI bench, media and screenshot modes, QA and pose checks.
        private static readonly string[] AutomationFlags =
        {
            "-lr2AimBench", "-lr2MenuMedia", "-lr2KillcamMedia", "-lr2FxMedia", "-lr2FxShots", "-lr2CaptureMedia",
            "-lr2CapturePreviews", "-lr2LightShots", "-lr2GifRun", "-lr2QaBot", "-lr2Robot", "-lr2PoseCheck",
            "-lr2ReplayCheck", "-lr2Verify", "-lr2DemoProbe", "-lr2DeathTest", "-lr2GripCheck", "-lr2AimTest",
            "-lr2AdsWallCheck", "-lr2AdsWalkCheck", "-lr2ExtrasCheck", "-lr2FlipGuard", "-lr2AutoExit", "-lr2Duration",
            "-lr2AimLabCheck", "-lr2TweakProbe", "-lr2PresentDrive", "-lr2InputProbe", "-lr2HudShots", "-lr2QuickMatch", "-lr2UiTour",
            // B320: scripted network runs, the AI-played client and the server without a player
            "-lr2NetAuto", "-lr2NetBot", "-lr2Server",
        };

        // the command line never changes, and every question for it used to copy it: flags that are asked for each frame made garbage
        private static string[] s_args;
        private static string[] Args => s_args ??= Environment.GetCommandLineArgs();

        private static bool _parsed;
        private static string _automationFlag;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _parsed = false; _automationFlag = null; }

#if !UNITY_EDITOR
        /// <summary>
        /// A scripted run must not stop when its window loses focus: the project setting runInBackground is 0 (the game
        /// pauses on alt-tab for players), and on 12-14 a bench map stalled for 7 minutes because the developer clicked
        /// another window (v3i56, TestRange: no telemetry). Player builds only: in the editor this property writes the
        /// project setting itself.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void KeepScriptedRunsAlive()
        {
            if (IsAutomatedRun) Application.runInBackground = true;
        }
#endif

        /// <summary>The first automation flag on the command line, "batchmode", or null for a person playing.</summary>
        public static string AutomationReason
        {
            get
            {
                if (Application.isBatchMode) return "batchmode";
                if (!_parsed)
                {
                    _parsed = true;
                    var args = Args;
                    for (int i = 0; i < args.Length && _automationFlag == null; i++)
                        for (int f = 0; f < AutomationFlags.Length; f++)
                            if (string.Equals(args[i], AutomationFlags[f], StringComparison.OrdinalIgnoreCase))
                            {
                                _automationFlag = AutomationFlags[f];
                                break;
                            }
                }
                return _automationFlag;
            }
        }

        public static bool IsAutomatedRun => AutomationReason != null;

        /// <summary>A server program that waits for its players: it looks like a scripted run to itself, but follows the rules of live play.</summary>
        public static bool ServesPeople => HasFlag("-lr2Server") && !HasFlag("-lr2NetAuto") && !HasFlag("-lr2NetTest");

        public static bool HasFlag(string flag)
        {
            var args = Args;
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The word that follows <paramref name="flag"/> on the command line, or the fallback.</summary>
        public static string Text(string flag, string fallback)
        {
            var args = Args;
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return fallback;
        }

        /// <summary>The number that follows <paramref name="flag"/> on the command line (tuning from picture runs), or the fallback.</summary>
        public static float Number(string flag, float fallback)
        {
            var args = Args;
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)
                    && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v))
                    return v;
            return fallback;
        }
    }
}
