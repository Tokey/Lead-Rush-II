using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using LR2.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.EditorTools
{
    /// <summary>
    /// B181 verification harness for <see cref="AIBotDebugHUD"/> in a live AI vs AI match.
    /// Captures Off / Followed / All / Eye-View screenshots in <c>Logs/LR2_BotHudAudit/</c> and asserts:
    /// zero cost when off, path fidelity, 100% LOS color vs targetVisible agreement, countdown timers,
    /// killcam/pause hiding, frame budget &lt; 0.30 ms across 8 bots, and zero runtime errors.
    /// Batch: <c>-executeMethod LR2.EditorTools.LR2BotHudAudit.RunBatch [-lr2Scene Assets/LR2/Scenes/LR2_Saltworks.unity]</c>.
    /// </summary>
    [InitializeOnLoad]
    public static class LR2BotHudAudit
    {
        private const string KeyActive = "LR2BotHudAudit.Active";
        private const string KeyDone = "LR2BotHudAudit.Done";
        private const string KeyExitCode = "LR2BotHudAudit.ExitCode";
        private const string KeyPrevRunInBg = "LR2BotHudAudit.PrevRunInBg";
        private const string DefaultScene = "Assets/LR2/Scenes/LR2_Saltworks.unity";
        private static Type _cachedGameViewType;
        private static EditorWindow _cachedGameView;

        static LR2BotHudAudit()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update -= PumpGameViewWhileActive;
            EditorApplication.update += PumpGameViewWhileActive;
        }

        private static void FocusAndRepaintGameView()
        {
            try
            {
                if (_cachedGameViewType == null)
                    _cachedGameViewType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
                if (_cachedGameViewType == null) return;
                if (_cachedGameView == null)
                    _cachedGameView = EditorWindow.GetWindow(_cachedGameViewType);
                if (_cachedGameView != null)
                {
                    _cachedGameView.Show();
                    _cachedGameView.Focus();
                    _cachedGameView.Repaint();
                }
            }
            catch
            {
                // Ignore window-focus errors when running headless.
            }
        }

        private static void PumpGameViewWhileActive()
        {
            if (!SessionState.GetBool(KeyActive, false) || !EditorApplication.isPlaying) return;
            if (_cachedGameView == null) FocusAndRepaintGameView();
            else _cachedGameView.Repaint();
        }

        [MenuItem("LR2/QA/Run AI HUD Audit (B181)", priority = 285)]
        public static void RunMenu() => Start(defaultScene: DefaultScene, exitWhenDone: false);

        public static string RunFromBridge()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "editor already in Play Mode";
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return "open scene has unsaved changes";
            Start(defaultScene: DefaultScene, exitWhenDone: false);
            return null;
        }

        public static void RunBatch()
        {
            AssetDatabase.DisallowAutoRefresh(); // R12: never recompile mid-PlayMode run
            string scenePath = DefaultScene;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], "-lr2Scene", StringComparison.OrdinalIgnoreCase) && File.Exists(args[i + 1]))
                    scenePath = args[i + 1];
            Start(scenePath, exitWhenDone: true);
        }

        private static void Start(string defaultScene, bool exitWhenDone)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[LR2] LR2BotHudAudit: editor already in Play Mode.");
                return;
            }

            ExperimentSessionRunner.ClearSessionState();
            SkirmishSetup.Active = true;
            SkirmishSetup.ApplyPreset("AI VS AI");
            SkirmishSetup.PlayerSpectates = true;
            SkirmishSetup.BlindMode = false;

            SessionState.SetBool(KeyActive, true);
            SessionState.SetBool(KeyDone, false);
            SessionState.SetInt(KeyExitCode, exitWhenDone ? 0 : -1);
            SessionState.SetBool(KeyPrevRunInBg, Application.runInBackground);
            Application.runInBackground = true; // mirror LR2SmokeTest so unfocused audit windows keep stepping
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            FocusAndRepaintGameView();
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.OpenScene(defaultScene, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ConfigureBeforeSceneLoad()
        {
            if (!SessionState.GetBool(KeyActive, false)) return;
            ExperimentSessionRunner.ClearSessionState();
            SkirmishSetup.Active = true;
            SkirmishSetup.ApplyPreset("AI VS AI");
            SkirmishSetup.PlayerSpectates = true;
            SkirmishSetup.BlindMode = false;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(KeyActive, false)) return;

            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.runInBackground = true;
                FocusAndRepaintGameView();
                var go = new GameObject("[LR2 BotHudAudit Runner]");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<AuditRunner>();
            }
            else if (state == PlayModeStateChange.EnteredEditMode &&
                     SessionState.GetBool(KeyDone, false) &&
                     SessionState.GetInt(KeyExitCode, -1) < 0)
            {
                CompleteAndMaybeExit();
            }
        }

        private static void CompleteAndMaybeExit()
        {
            if (!SessionState.GetBool(KeyActive, false) || !SessionState.GetBool(KeyDone, false)) return;
            int exitCode = SessionState.GetInt(KeyExitCode, -1);
            SessionState.SetBool(KeyActive, false);
            SessionState.SetBool(KeyDone, false);
            Application.runInBackground = SessionState.GetBool(KeyPrevRunInBg, false);
            SkirmishSetup.Active = false;
            SkirmishSetup.PlayerSpectates = false;

            if (exitCode >= 0)
            {
                if (File.Exists(LR2MapBuilder.MenuScenePath))
                {
                    string setupPath = Path.Combine(Directory.GetCurrentDirectory(), "Library", "LastSceneManagerSetup.txt");
                    File.WriteAllText(setupPath,
                        "sceneSetups:\n- path: " + LR2MapBuilder.MenuScenePath.Replace('\\', '/') + "\n  isLoaded: 1\n  isActive: 1\n  isSubScene: 0\n");
                }
                EditorApplication.Exit(exitCode);
            }
        }

        private sealed class AuditRunner : MonoBehaviour
        {
            private readonly StringBuilder _report = new StringBuilder();
            private readonly List<string> _failures = new List<string>();
            private int _runtimeErrors;

            private void OnLog(string msg, string stack, LogType type)
            {
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                if (msg.Contains("PlasticSCM") || msg.Contains("unityplastic")) return;
                _runtimeErrors++;
                if (_runtimeErrors <= 10) _report.AppendLine($"  ERR: {type} {msg}");
            }

            private void Check(bool cond, string label, string detail)
            {
                _report.AppendLine($"  [{(cond ? "PASS" : "FAIL")}] {label}: {detail}");
                if (!cond) _failures.Add($"{label}: {detail}");
            }

            private IEnumerator Start()
            {
                Application.logMessageReceived += OnLog;
                string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "LR2_BotHudAudit"));
                Directory.CreateDirectory(outDir);

                _report.AppendLine($"B181 AI vs AI Bot Debug HUD Audit ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
                _report.AppendLine($"Scene: {SceneManager.GetActiveScene().name}");

                yield return null;
                Debug.Log($"[LR2 BotHudAudit] AuditRunner entered: active={SkirmishSetup.Active} spec={SpectatorCamera.Instance != null}");

                // Enter-Play-Mode Domain Reload clears static SkirmishSetup fields; reload once cleanly with AI VS AI set.
                if (!SkirmishSetup.Active || !SkirmishSetup.PlayerSpectates || SpectatorCamera.Instance == null)
                {
                    ExperimentSessionRunner.ClearSessionState();
                    SkirmishSetup.Active = true;
                    SkirmishSetup.ApplyPreset("AI VS AI");
                    SkirmishSetup.PlayerSpectates = true;
                    SkirmishSetup.BlindMode = false;
                    string activeScene = SceneManager.GetActiveScene().name;
                    var op = SceneManager.LoadSceneAsync(activeScene, LoadSceneMode.Single);
                    while (op != null && !op.isDone) yield return null;
                    yield return null;
                    _runtimeErrors = 0;
                }

                // Wait for match countdown & SpectatorCamera + HUD spawn
                float deadline = Time.realtimeSinceStartup + 25f;
                while ((MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing ||
                        SpectatorCamera.Instance == null || AIBotDebugHUD.Instance == null) &&
                       Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                var hud = AIBotDebugHUD.Instance;
                var spec = SpectatorCamera.Instance;
                var mm = MatchManager.Instance;
                Check(mm != null && mm.State == MatchState.Playing && spec != null && hud != null,
                    "HUD.Prerequisites",
                    $"mm={(mm != null ? mm.State.ToString() : "null")} spec={spec != null} hud={hud != null}");

                if (mm == null || spec == null || hud == null)
                {
                    Finish(outDir);
                    yield break;
                }

                Debug.Log("[LR2 BotHudAudit] Scene ready; sampling OFF + followed HUD.");

                // Wait 2.0 s so bots spread cleanly along NavMesh paths
                yield return new WaitForSecondsRealtime(2.0f);

                // 1. Mode 0: OFF -> verify zero alloc & zero active visuals across 10 frames + capture b181_01_off.png
                AIBotDebugHUD.SetModeForAudit(0);
                yield return null;
                long maxOffAlloc = 0;
                bool anyOffActive = false;
                float maxOffMs = 0f;
                for (int i = 0; i < 10; i++)
                {
                    yield return null;
                    if (hud.LastOffAllocBytes > maxOffAlloc) maxOffAlloc = hud.LastOffAllocBytes;
                    if (hud.LastFrameCostMs > maxOffMs) maxOffMs = hud.LastFrameCostMs;
                    if (hud.IsOverlayVisible || hud.IsCanvasEnabled ||
                        hud.IsInputsPanelVisible || hud.IsWirePanelVisible ||
                        hud.ActiveLineCount != 0 || hud.ActiveBadgeCount != 0 ||
                        hud.ActiveLinePoolEnabledCount != 0 || hud.ActiveBadgePoolEnabledCount != 0)
                        anyOffActive = true;
                }
                Check(!anyOffActive && maxOffAlloc == 0 && maxOffMs <= 0.05f,
                    "HUD.OffZeroCost",
                    $"anyActive={anyOffActive} canvas={hud.IsCanvasEnabled} inVis={hud.IsInputsPanelVisible} wireVis={hud.IsWirePanelVisible} allocB={maxOffAlloc} poolL={hud.ActiveLinePoolEnabledCount} poolB={hud.ActiveBadgePoolEnabledCount} costMs={maxOffMs.ToString("0.000", CultureInfo.InvariantCulture)}");
                Debug.Log("[LR2 BotHudAudit] Capturing b181_01_off.png");
                yield return Capture(outDir, "b181_01_off.png");

                // 2. Mode 1: FOLLOWED BOT -> sample live combat/path/LOS/timers + capture b181_02_followed.png
                AIBotDebugHUD.SetModeForAudit(1);
                float tStart = Time.realtimeSinceStartup;
                int pathChecks = 0, pathMatches = 0;
                int losSamples = 0, losMatches = 0;
                int timerTicks = 0;
                float prevThink = -1f, prevVision = -1f;
                bool sawFollowedCombatOrMove = false;
                bool sawKeyMaskNonZero = false;
                float moveStartDist = -1f;
                Vector3 botStartPos = Vector3.zero;
                BotController trackedBot = null;

                for (int frame = 0; frame < 200; frame++)
                {
                    yield return new WaitForEndOfFrame();
                    if ((frame == 45 && pathChecks == 0) ||
                        (losSamples == 0 && (frame == 35 || frame == 75 || frame == 110)))
                    {
                        Combatant bestFallback = null;
                        foreach (var cand in Combatant.All)
                        {
                            if (cand == null || !cand.IsBot || !cand.IsAlive) continue;
                            var cb = cand.GetComponent<BotController>();
                            if (cb == null) continue;
                            if (losSamples == 0)
                            {
                                if (cb.Blackboard.target != null && cb.Blackboard.targetVisible) { bestFallback = cand; break; }
                                if (cb.Blackboard.target != null && bestFallback == null) bestFallback = cand;
                            }
                            else if (cb.Agent != null && cb.Agent.hasPath)
                            {
                                bestFallback = cand;
                                break;
                            }
                        }
                        if (bestFallback != null) spec.SetTarget(bestFallback);
                    }
                    var bot = hud.LastFollowedBot;
                    if (bot == null || bot.Soldier == null || bot.Soldier.IsDead) continue;

                    if (trackedBot != bot)
                    {
                        trackedBot = bot;
                        botStartPos = bot.transform.position;
                    }
                    else
                    {
                        moveStartDist = Mathf.Max(moveStartDist, Vector3.Distance(botStartPos, bot.transform.position));
                    }

                    if (bot.Agent != null && bot.Agent.hasPath && hud.LastPathCornerCount >= 2)
                    {
                        pathChecks++;
                        float endDelta = Vector3.Distance(bot.Agent.pathEndPosition, hud.LastPathEnd);
                        if (endDelta <= 1.0f) pathMatches++;
                    }

                    if (hud.LastFollowedHasTargetThreat && hud.LastFollowedTargetIsBbTarget)
                    {
                        losSamples++;
                        Color c = hud.LastFollowedTargetLosColor;
                        bool vis = hud.LastFollowedTargetVisible;
                        bool bbVis = bot.Blackboard.targetVisible;
                        bool greenOrRed = (c.g > 0.85f && c.r < 0.45f) || (c.r > 0.88f && c.g < 0.35f);
                        bool amber = c.r > 0.88f && c.g >= 0.50f && c.g <= 0.85f;
                        if (vis == bbVis && ((bbVis && greenOrRed) || (!bbVis && amber))) losMatches++;
                    }

                    if (prevThink > 0f && bot.ThinkTimeLeft < prevThink && bot.ThinkTimeLeft > 0f) timerTicks++;
                    if (prevVision > 0f && bot.VisionTimeLeft < prevVision && bot.VisionTimeLeft > 0f) timerTicks++;
                    prevThink = bot.ThinkTimeLeft;
                    prevVision = bot.VisionTimeLeft;

                    if (hud.ActiveKeycapMask != 0) sawKeyMaskNonZero = true;
                    if (bot.GoalHistoryCount >= 1) sawFollowedCombatOrMove = true;
                    if (frame >= 90 && pathMatches >= 10 && timerTicks >= 10 && losSamples >= 15 && sawKeyMaskNonZero) break;
                }

                bool leftPopulated = hud.LastLeftText.Contains("GOAL:") && hud.LastLeftText.Contains("THREATS");
                bool rightPopulated = hud.LastRightText.Contains("TIMERS") && hud.LastRightText.Contains("GOAL TIMELINE");
                Check(hud.IsOverlayVisible && leftPopulated && rightPopulated && sawFollowedCombatOrMove,
                    "HUD.FollowedPanelPopulated",
                    $"visible={hud.IsOverlayVisible} left={leftPopulated} right={rightPopulated} lines={hud.ActiveLineCount}");

                bool inputsOk = hud.IsInputsPanelVisible && hud.LastInputsText.Contains("INPUTS:") && sawKeyMaskNonZero;
                bool wireOk = hud.IsWirePanelVisible && (hud.LastWireText.Contains("POLL:") || hud.LastWireText.Contains("4 Hz C# rules"));
                Check(inputsOk && wireOk,
                    "HUD.InputsAndWirePopulated",
                    $"inVis={hud.IsInputsPanelVisible} keyMask={hud.ActiveKeycapMask} sawNonZeroKey={sawKeyMaskNonZero} wireVis={hud.IsWirePanelVisible}");

                Check(pathChecks > 0 && pathMatches == pathChecks && moveStartDist > 0.1f,
                    "HUD.PathMatchesWalk",
                    $"pathChecks={pathChecks} matches={pathMatches} moved={moveStartDist.ToString("0.00", CultureInfo.InvariantCulture)}m");

                Check(losSamples > 0 && losMatches == losSamples,
                    "HUD.LosColorMatchesTargetVisible",
                    $"samples={losSamples} exactMatches={losMatches}");

                Check(timerTicks >= 4, "HUD.TimersCountDown", $"decrementObservations={timerTicks}");

                Debug.Log("[LR2 BotHudAudit] Capturing b181_02_followed.png");
                yield return Capture(outDir, "b181_02_followed.png");

                // 3. Mode 2: ALL BOTS -> frame time budget < 0.30 ms + capture b181_03_all.png
                AIBotDebugHUD.SetModeForAudit(2);
                yield return new WaitForSecondsRealtime(0.4f);
                List<float> costs = new List<float>(64);
                int maxBadges = 0, maxLines = 0;
                for (int i = 0; i < 60; i++)
                {
                    yield return null;
                    costs.Add(hud.LastFrameCostMs);
                    if (hud.ActiveBadgeCount > maxBadges) maxBadges = hud.ActiveBadgeCount;
                    if (hud.ActiveLineCount > maxLines) maxLines = hud.ActiveLineCount;
                }
                costs.Sort();
                float sum = 0f;
                for (int i = 0; i < costs.Count; i++) sum += costs[i];
                float avgMs = costs.Count > 0 ? sum / costs.Count : 99f;
                float p95Ms = costs.Count > 0 ? costs[Mathf.Min(costs.Count - 1, Mathf.FloorToInt(costs.Count * 0.95f))] : 99f;

                Check(avgMs < 0.30f && p95Ms < 0.45f && maxLines > 0,
                    "HUD.FrameBudgetUnder03ms",
                    $"avgMs={avgMs.ToString("0.000", CultureInfo.InvariantCulture)} p95Ms={p95Ms.ToString("0.000", CultureInfo.InvariantCulture)} maxLines={maxLines} maxBadges={maxBadges}");

                Debug.Log("[LR2 BotHudAudit] Capturing b181_03_all.png");
                yield return Capture(outDir, "b181_03_all.png");

                // 4. Eye view mode + followed HUD screenshot + B186 identical human/bot FP camera contract
                spec.SetView(1);
                AIBotDebugHUD.SetModeForAudit(1);
                yield return new WaitForSecondsRealtime(1.0f);
                yield return new WaitForEndOfFrame();
                var eyeBot = hud.LastFollowedBot;
                if (eyeBot == null || eyeBot.Soldier == null || eyeBot.Soldier.IsDead)
                {
                    foreach (var cand in Combatant.All)
                    {
                        if (cand != null && cand.IsBot && cand.IsAlive && cand.GetComponent<BotController>() != null)
                        {
                            spec.SetTarget(cand);
                            yield return new WaitForSecondsRealtime(0.25f);
                            yield return new WaitForEndOfFrame();
                            eyeBot = cand.GetComponent<BotController>();
                            break;
                        }
                    }
                }
                var esc = eyeBot != null ? eyeBot.Soldier : null;
                bool eyePipeOk = esc != null && !esc.IsDead && esc.ViewCamera != null && esc.CameraController != null &&
                                 esc.ViewCamera.gameObject.activeInHierarchy && !esc.ViewCamera.enabled &&
                                 esc.ViewCamera.GetComponent<BodycamRig>() != null && esc.IsViewedFirstPerson && esc.IsHeadHidden;
                float posErr = eyePipeOk ? Vector3.Distance(spec.Cam.transform.position, esc.ViewCamera.transform.position) : 99f;
                float rotErr = eyePipeOk ? Quaternion.Angle(spec.Cam.transform.rotation, esc.ViewCamera.transform.rotation) : 99f;
                float fovErr = eyePipeOk ? Mathf.Abs(spec.Cam.fieldOfView - esc.ViewCamera.fieldOfView) : 99f;
                float nearErr = Mathf.Abs(spec.Cam.nearClipPlane - 0.015f);
                bool shakeOk = CameraShake.Instance != null && CameraShake.Instance.ActiveViewerSoldier == esc && CameraShake.Instance.ActiveViewerCamera == spec.Cam;
                Debug.Log("[LR2 BotHudAudit] Capturing b181_04_eye.png");
                yield return Capture(outDir, "b181_04_eye.png");
                spec.SetView(0);
                yield return null;
                yield return null;
                bool headRestored = esc == null || !esc.IsHeadHidden;
                Check(eyePipeOk && posErr <= 0.005f && rotErr <= 0.5f && fovErr <= 0.1f && nearErr <= 0.001f && shakeOk && headRestored,
                    "HUD.EyeCamMatchesHumanPipeline",
                    $"pipe={eyePipeOk} posErr={posErr.ToString("0.0000", CultureInfo.InvariantCulture)} rotErr={rotErr.ToString("0.00", CultureInfo.InvariantCulture)} fovErr={fovErr.ToString("0.00", CultureInfo.InvariantCulture)} nearErr={nearErr.ToString("0.0000", CultureInfo.InvariantCulture)} shake={shakeOk} headRestored={headRestored}");

                // 5. Killcam and pause hide contracts (yield WaitForEndOfFrame so AIBotDebugHUD.LateUpdate order 650 runs first)
                bool pauseHidden = false;
                var menu = FindAnyObjectByType<GameMenuController>();
                if (menu != null)
                {
                    menu.Pause();
                    yield return new WaitForEndOfFrame();
                    pauseHidden = !hud.IsOverlayVisible;
                    menu.Resume();
                    yield return new WaitForEndOfFrame();
                }
                Check(pauseHidden, "HUD.PauseHidesOverlay", $"hiddenOnPause={pauseHidden}");

                bool killcamHidden = false;
                var kc = KillcamDirector.Instance;
                var kcPlayField = kc != null ? typeof(KillcamDirector).GetField("_playing", BindingFlags.Instance | BindingFlags.NonPublic) : null;
                var kcInstProp = typeof(KillcamDirector).GetProperty("Instance", BindingFlags.Static | BindingFlags.Public);
                if (kc != null && kcPlayField != null && kcInstProp != null)
                {
                    bool prev = (bool)kcPlayField.GetValue(kc);
                    bool prevEnabled = kc.enabled;
                    kc.enabled = false; // OnDisable clears Instance & _playing; restore both for 1-frame audit check
                    kcInstProp.SetValue(null, kc);
                    kcPlayField.SetValue(kc, true);
                    yield return new WaitForEndOfFrame();
                    killcamHidden = !hud.IsOverlayVisible && KillcamDirector.IsPlaying;
                    kcPlayField.SetValue(kc, prev);
                    kc.enabled = prevEnabled;
                    kcInstProp.SetValue(null, kc);
                    yield return new WaitForEndOfFrame();
                }
                Check(killcamHidden, "HUD.KillcamHidesOverlay", $"hiddenDuringKillcam={killcamHidden}");
                Check(_runtimeErrors == 0, "HUD.ZeroRuntimeErrors", $"runtimeErrors={_runtimeErrors}");

                Finish(outDir);
            }

            private static IEnumerator Capture(string outDir, string fileName)
            {
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null)
                {
                    File.WriteAllBytes(Path.Combine(outDir, fileName), tex.EncodeToPNG());
                    Destroy(tex);
                }
            }

            private void Finish(string outDir)
            {
                Application.logMessageReceived -= OnLog;
                AIBotDebugHUD.SetModeForAudit(-1);
                _report.AppendLine($"Failures: {_failures.Count}");
                string reportPath = Path.Combine(outDir, "report.txt");
                File.WriteAllText(reportPath, _report.ToString());
                Debug.Log($"[LR2] B181 BotHudAudit done -> {reportPath} (Failures: {_failures.Count})");

                int currentExit = SessionState.GetInt(KeyExitCode, -1);
                int finalExit = _failures.Count == 0 ? 0 : 1;
                if (currentExit >= 0) SessionState.SetInt(KeyExitCode, finalExit);
                SessionState.SetBool(KeyDone, true);
                if (currentExit >= 0)
                {
                    bool exited = false;
                    void ExitWhenStopped()
                    {
                        if (exited || EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
                        exited = true;
                        EditorApplication.update -= ExitWhenStopped;
                        CompleteAndMaybeExit();
                    }
                    EditorApplication.update += ExitWhenStopped;
                }
                EditorApplication.isPlaying = false;
            }
        }
    }
}
