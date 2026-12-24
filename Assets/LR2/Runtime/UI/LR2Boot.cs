using System.Collections;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.UI
{
    /// <summary>
    /// B319 (user 12-18 07:09: "maybe add a splash screen that opens up as soon as i click the exe, shows loading or something
    /// iwth a progess bar at the bottom"): the first scene of the build is LR2_Boot, nearly empty, so the window shows the loading
    /// curtain (<see cref="LR2LoadingIntro"/>) within about a second of the click. Behind it the main menu loads and the recorded
    /// graphics states are built (<see cref="LR2PsoCache"/>), and the bar at the bottom shows both. Before, the first scene was
    /// the main menu itself, so nothing of the game was on screen until it had loaded.
    /// <para>Scripted runs go straight to the main menu, as before, and their own drivers take it from there (with <c>-lr2PsoWarm</c> they pass this
    /// screen, to measure it).</para>
    /// </summary>
    public class LR2Boot : MonoBehaviour
    {
        public const string BootScene = "LR2_Boot";
        private const int StatesPerStep = 64;
        private const float MinShow = 0.8f;
        private const float StallAfter = 30f;   // seconds without one new state before the menu opens without the rest

        public static bool IsBooting { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => IsBooting = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            if (SceneManager.GetActiveScene().name != BootScene) return;
            if (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2PsoWarm"))
            {
                SceneManager.LoadScene(LR2.Game.LR2Session.MenuScene);
                return;
            }
            IsBooting = true;
            new GameObject("[LR2 Boot]").AddComponent<LR2Boot>();
        }

        private IEnumerator Start()
        {
            float t0 = Time.realtimeSinceStartup;
            LR2LoadingIntro.SetBootProgress(0.02f, "STARTING");
            yield return null;   // the curtain is on screen before anything heavy starts

            // the level of the player's preset first, so that the states are built for the pipeline that will draw with them
            // (before, the main menu switched to it after the warm-up)
            LR2Settings.Apply();
            yield return null;
            LR2PsoCache.Begin();
            var op = SceneManager.LoadSceneAsync(LR2.Game.LR2Session.MenuScene);
            if (op == null)     // the menu is not in this build; Unity has written why
            {
                IsBooting = false;
                LR2LoadingIntro.SetBootProgress(0.02f, "THE MAIN MENU IS MISSING FROM THIS BUILD");
                yield break;
            }
            op.allowSceneActivation = false;
            bool warm = LR2PsoCache.Total > 0;
            float shareWarm = warm ? 0.6f : 0f;
            int built = -1;
            float still = 0f;
            while (!LR2PsoCache.Done || op.progress < 0.9f || Time.realtimeSinceStartup - t0 < MinShow)
            {
                LR2PsoCache.Step(StatesPerStep);
                // states from an older build or driver that never get ready must not hold the player on this screen
                if (LR2PsoCache.Built != built || op.progress < 0.9f) { built = LR2PsoCache.Built; still = 0f; }
                else still += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
                if (still > StallAfter) break;
                float load = Mathf.Clamp01(op.progress / 0.9f);
                float p = shareWarm * LR2PsoCache.Progress + (1f - shareWarm) * load;
                string status = warm && !LR2PsoCache.Done
                    ? $"PREPARING SHADERS  \u00b7  {LR2PsoCache.Built} / {LR2PsoCache.Total}"
                    : $"LOADING  \u00b7  {Mathf.RoundToInt(p * 100f)}%";
                LR2LoadingIntro.SetBootProgress(Mathf.Lerp(0.02f, 0.95f, p), status);
                yield return null;
            }
            if (!LR2PsoCache.Done) Debug.LogWarning($"[LR2] B319 boot: no new state for {StallAfter:F0} s, going on with {LR2PsoCache.Built} of {LR2PsoCache.Total}");
            LR2PsoCache.Finish();
            Debug.Log($"[LR2] B319 boot: menu loaded and {LR2PsoCache.Built} states built in {Time.realtimeSinceStartup - t0:F1} s");
            LR2LoadingIntro.SetBootProgress(0.96f, "LOADING  \u00b7  96%");
            IsBooting = false;
            op.allowSceneActivation = true;
        }
    }
}
