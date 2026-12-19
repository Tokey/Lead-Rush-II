using System;
using System.Collections;
using System.Globalization;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-19 check for both editions (user: "Have the logging be there", about the public build): <c>-lr2QuickMatch [seconds]</c>
    /// starts an AI vs AI skirmish from the main menu with the lobby's saved bots and map, ends it by its time limit
    /// (default 60 s), waits for the match logs to be written (ExperimentTelemetryRecorder, Data/Logs next to the exe), logs
    /// where they went and quits. Nothing is saved to the lobby settings. Inert without the flag.
    /// </summary>
    public class LR2QuickMatch : MonoBehaviour
    {
        private static bool _started;
        private Action _start;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _started = false;

        public static float Seconds
        {
            get
            {
                var a = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(a, "-lr2QuickMatch");
                if (i < 0) return 0f;
                if (i + 1 < a.Length && float.TryParse(a[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float s)) return Mathf.Clamp(s, 20f, 900f);
                return 60f;
            }
        }

        /// <summary>Called by the main menu once it can launch matches; <paramref name="start"/> launches the match.</summary>
        public static bool TryStartFromMenu(Action start)
        {
            if (_started || start == null || Seconds <= 0f) return false;
            _started = true;
            var go = new GameObject("[LR2 QuickMatch]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2QuickMatch>()._start = start;
            return true;
        }

        /// <summary>Called by the menu's Play after the match settings are prepared: the short time limit.</summary>
        public static void Apply(MatchSettings s)
        {
            if (_started && s != null) s.timeLimitSeconds = Seconds;
        }

        private IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(3f);
            Debug.Log($"[LR2] Quick match: AI vs AI, {Seconds:F0} s, edition {LR2Edition.Name}");
            _start();
            float give = Time.realtimeSinceStartup + Seconds + 300f;
            while (Time.realtimeSinceStartup < give)
            {
                var mm = MatchManager.Instance;
                if (mm != null && mm.State == MatchState.Ended) break;
                yield return null;
            }
            float t = Time.realtimeSinceStartup + 30f;
            while (!ExperimentTelemetryRecorder.IsIdleOrSaveComplete && Time.realtimeSinceStartup < t) yield return null;
            yield return new WaitForSecondsRealtime(3f);
            Debug.Log($"[LR2] Quick match done ({(MatchManager.Instance != null ? MatchManager.Instance.State.ToString() : "no match")}), logs under {ExperimentPaths.LogsRoot}");
            Application.Quit(0);
        }
    }
}
