using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LR2.AI;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using LR2.World;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LR2.EditorTools
{
    /// <summary>
    /// Visible end-to-end Editor PlayMode audit for the Combat Lobby overhaul,
    /// UI zero-overlap verification across all tabs/sub-tabs, and full Turing Test flow
    /// (Practice Human Playback -> Practice Dumb Bot -> Blind Main Trial -> Verdict -> Reveal Scorecard + CSV/JSON).
    /// </summary>
    [InitializeOnLoad]
    public static class LR2TuringTestAudit
    {
        private const string KeyActive = "LR2TuringAudit.Active";
        private const string KeyDone = "LR2TuringAudit.Done";
        private const string KeyExitCode = "LR2TuringAudit.ExitCode";
        private const string KeyPrevRunInBg = "LR2TuringAudit.PrevRunInBg";
        private const string MenuScenePath = "Assets/LR2/Scenes/LR2_MainMenu.unity";

        private static Type _cachedGameViewType;
        private static EditorWindow _cachedGameView;

        static LR2TuringTestAudit()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update -= PumpGameView;
            EditorApplication.update += PumpGameView;
        }

        private static void FocusGameView()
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
            catch { }
        }

        private static void PumpGameView()
        {
            if (!SessionState.GetBool(KeyActive, false) || !EditorApplication.isPlaying) return;
            if (_cachedGameView == null) FocusGameView();
            else _cachedGameView.Repaint();
        }

        [MenuItem("LR2/QA/Run Turing Test & Lobby UI Audit", priority = 288)]
        public static void RunMenu() => Start(exitWhenDone: false);

        public static void RunBatch()
        {
            AssetDatabase.DisallowAutoRefresh();
            Start(exitWhenDone: true);
        }

        private static void Start(bool exitWhenDone)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[LR2] LR2TuringTestAudit: editor already in Play Mode.");
                return;
            }

            TuringTestRunner.ClearSessionState();
            ExperimentSessionRunner.ClearSessionState();
            SkirmishSetup.Active = false;
            SkirmishSetup.PlayerSpectates = false;
            SkirmishSetup.BlindMode = false;

            SessionState.SetBool(KeyActive, true);
            SessionState.SetBool(KeyDone, false);
            SessionState.SetInt(KeyExitCode, exitWhenDone ? 0 : -1);
            SessionState.SetBool(KeyPrevRunInBg, Application.runInBackground);
            Application.runInBackground = true;

            EditorApplication.ExecuteMenuItem("Window/General/Game");
            FocusGameView();
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.OpenScene(MenuScenePath, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(KeyActive, false)) return;

            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.runInBackground = true;
                FocusGameView();
                var go = new GameObject("[LR2 TuringAudit Runner]");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<AuditRunner>();
            }
            else if (state == PlayModeStateChange.EnteredEditMode &&
                     SessionState.GetBool(KeyDone, false) &&
                     SessionState.GetInt(KeyExitCode, -1) < 0)
            {
                FinishRun();
            }
        }

        private static void FinishRun()
        {
            if (!SessionState.GetBool(KeyActive, false) || !SessionState.GetBool(KeyDone, false)) return;
            int code = SessionState.GetInt(KeyExitCode, -1);
            SessionState.SetBool(KeyActive, false);
            SessionState.SetBool(KeyDone, false);
            Application.runInBackground = SessionState.GetBool(KeyPrevRunInBg, false);
            TuringTestRunner.ClearSessionState();
            TuringTestRunner.ClearBanner();
            SkirmishSetup.Active = false;
            SkirmishSetup.PlayerSpectates = false;
            SkirmishSetup.BlindMode = false;

            if (code >= 0)
            {
                if (File.Exists(MenuScenePath))
                {
                    string setupPath = Path.Combine(Directory.GetCurrentDirectory(), "Library", "LastSceneManagerSetup.txt");
                    File.WriteAllText(setupPath,
                        "sceneSetups:\n- path: " + MenuScenePath + "\n  isLoaded: 1\n  isActive: 1\n  isSubScene: 0\n");
                }
                EditorApplication.Exit(code);
            }
        }

        private sealed class AuditRunner : MonoBehaviour
        {
            private readonly StringBuilder _report = new StringBuilder();
            private readonly List<string> _failures = new List<string>();
            private int _runtimeErrors;
            private string _outDir;

            private void OnLog(string msg, string stack, LogType type)
            {
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                if (msg.Contains("PlasticSCM") || msg.Contains("unityplastic") ||
                    msg.Contains("UnityConnect") || msg.Contains("OAuth") || msg.Contains("oauth2") ||
                    msg.Contains("Unity ID") || msg.Contains("Access token"))
                    return;
                _runtimeErrors++;
                if (_runtimeErrors <= 12) _report.AppendLine($"  ERR: {type}: {msg}");
            }

            private void Awake() => Application.logMessageReceived += OnLog;
            private void OnDestroy() => Application.logMessageReceived -= OnLog;

            private IEnumerator Start()
            {
                _outDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Logs", "LR2_TuringAudit"));
                Directory.CreateDirectory(_outDir);
                _report.AppendLine($"LR2 Turing Test & Lobby UI Audit - {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                _report.AppendLine("----------------------------------------------------------------");

                // 1. Main Menu
                yield return WaitFrames(8);
                yield return WaitSecondsUnscaled(0.8f);
                AuditOverlap("MainMenu");
                yield return Capture("01_main_menu.png");

                var menu = FindAnyObjectByType<MainMenuController>();
                Check(menu != null, "Menu.MainMenuControllerFound", menu != null ? menu.name : "null");
                var lobby = FindAnyObjectByType<SkirmishLobby>(FindObjectsInactive.Include);
                Check(lobby != null, "Menu.SkirmishLobbyFound", lobby != null ? lobby.name : "null");

                if (menu != null && lobby != null)
                {
                    // Open lobby via PLAY button
                    if (menu.duelButton != null) menu.duelButton.onClick.Invoke();
                    yield return WaitSecondsUnscaled(0.65f);

                    // 2. Skirmish Tab
                    lobby.SwitchTab(false);
                    yield return WaitFrames(4);
                    AuditOverlap("SkirmishLobby");
                    yield return Capture("02_skirmish_lobby.png");

                    // 3. Spectate -> Live Spectate Sub-tab
                    lobby.SwitchSpectateSubMode(false);
                    yield return WaitFrames(4);
                    AuditOverlap("SpectateLive");
                    yield return Capture("03_spectate_live.png");

                    // 4. Spectate -> Turing Test Sub-tab
                    lobby.SwitchSpectateSubMode(true);
                    yield return WaitFrames(5);
                    AuditOverlap("SpectateTuringTest");
                    yield return Capture("04_spectate_turing.png");

                    var tv = lobby.TuringView;
                    Check(tv != null, "TuringUI.TabViewCreated", tv != null ? "ok" : "null");
                    if (tv != null)
                    {
                        bool hasLogs = tv.ScannedLogCount > 0;
                        string firstMatch = hasLogs ? tv.AvailableLogs[0].sessionLabel + "/" + tv.AvailableLogs[0].matchLabel : "none";
                        Check(hasLogs && firstMatch.IndexOf("4_Tokey_3hjH", StringComparison.OrdinalIgnoreCase) >= 0,
                            "TuringUI.AutoScanFindsTokeyLog",
                            $"count={tv.ScannedLogCount} first={firstMatch}");
                    }

                    // 5. Experiments Tab
                    lobby.SwitchTab(true);
                    yield return WaitFrames(4);
                    AuditOverlap("ExperimentsTab");
                    yield return Capture("05_experiments.png");

                    // Return to Turing Test and start accelerated end-to-end session
                    lobby.SwitchSpectateSubMode(true);
                    yield return WaitFrames(3);

                    var testCfg = new TuringTestConfig
                    {
                        configName = "AUDIT_TURING_E2E",
                        sourceMatchDir = tv != null && tv.AvailableLogs.Count > 0 ? tv.AvailableLogs[0].matchDir : "",
                        clipStartMode = TuringClipStartMode.AutoAction,
                        syncSettingsFromLog = true,
                        practiceEnabled = true,
                        practiceHumanSeconds = 15f,
                        practiceDumbSeconds = 15f,
                        mainTrialSeconds = 15f,
                        humanPlaybackTrials = 0,
                        humanBotTrials = 1,
                        llmBotTrials = 0,
                        dumbBotTrials = 0,
                        humanBotSubtype = HumanBotSubtype.TokeyFit,
                        humanBotDifficulty = 3,
                        dumbBotDifficulty = 3,
                        cameraLock = TuringCameraLockMode.FirstPersonEye,
                        randomizeMainOrder = false,
                        blindHideIdentity = true,
                        // 12-11: the audit walks the live-bot flow (match ends, verdict card); recorded bots / loops are newer
                        botTrials = TuringBotTrialSource.Live,
                        loopUntilRated = false
                    };
                    lobby.OnStartTuringTest?.Invoke(testCfg);

                    // 6. Trial 0: Practice 1 (Real Human Playback)
                    yield return WaitUntil(() =>
                        TuringTestRunner.IsSessionActive &&
                        TuringTestRunner.CurrentTrialIndex == 0 &&
                        !LR2LoadingIntro.IsCoveringScreen &&
                        MatchManager.Instance != null &&
                        MatchManager.Instance.State == MatchState.Playing &&
                        TuringTestHUD.Instance != null &&
                        TuringTestHUD.Instance.IsBannerVisible, 20f, "Trial0.Practice1Ready");

                    yield return WaitSecondsUnscaled(1.6f);
                    Check(TelemetryMatchReplayer.IsPlaying, "Trial0.ReplayerIsPlaying", $"playing={TelemetryMatchReplayer.IsPlaying}");
                    AuditOverlap("LivePractice1Banner");
                    yield return Capture("06_turing_practice1_human.png");

                    TuringTestHUD.Instance.FinishCurrentTrialEarly();
                    yield return WaitFrames(3);
                    Check(TuringTestHUD.Instance.IsPracticeVisible, "Trial0.PracticeBriefVisible", "");
                    AuditOverlap("Practice1BriefOverlay");
                    yield return Capture("07_turing_practice1_brief.png");
                    TuringTestHUD.Instance.AdvancePracticeForAudit();

                    // 7. Trial 1: Practice 2 (Dumb Bot Baseline)
                    yield return WaitUntil(() =>
                        TuringTestRunner.IsSessionActive &&
                        TuringTestRunner.CurrentTrialIndex == 1 &&
                        !LR2LoadingIntro.IsCoveringScreen &&
                        MatchManager.Instance != null &&
                        MatchManager.Instance.State == MatchState.Playing &&
                        TuringTestHUD.Instance != null &&
                        TuringTestHUD.Instance.IsBannerVisible, 20f, "Trial1.Practice2Ready");

                    yield return WaitSecondsUnscaled(1.6f);
                    int p2Count = MatchManager.Instance != null ? MatchManager.Instance.Participants.Count : 0;
                    Check(p2Count >= 2 && !TelemetryMatchReplayer.IsPlaying, "Trial1.DumbBotsLive", $"participants={p2Count} replay={TelemetryMatchReplayer.IsPlaying}");
                    yield return Capture("08_turing_practice2_dumb.png");

                    TuringTestHUD.Instance.FinishCurrentTrialEarly();
                    yield return WaitFrames(3);
                    Check(TuringTestHUD.Instance.IsPracticeVisible, "Trial1.Practice2BriefVisible", "");
                    TuringTestHUD.Instance.AdvancePracticeForAudit();

                    // 8. Trial 2: Blind Main Trial (HumanBot)
                    yield return WaitUntil(() =>
                        TuringTestRunner.IsSessionActive &&
                        TuringTestRunner.CurrentTrialIndex == 2 &&
                        !LR2LoadingIntro.IsCoveringScreen &&
                        MatchManager.Instance != null &&
                        MatchManager.Instance.State == MatchState.Playing &&
                        TuringTestHUD.Instance != null &&
                        TuringTestHUD.Instance.IsBannerVisible, 20f, "Trial2.BlindMainReady");

                    yield return WaitSecondsUnscaled(1.6f);
                    bool botHudSuppressed = AIBotDebugHUD.IsCurrentlyHidden;
                    Check(TuringTestRunner.IsBlindActive && botHudSuppressed,
                        "Trial2.BlindModeAndHudSuppressed",
                        $"blind={TuringTestRunner.IsBlindActive} hudSuppressed={botHudSuppressed}");
                    yield return Capture("09_turing_blind_live.png");

                    TuringTestHUD.Instance.FinishCurrentTrialEarly();
                    yield return WaitFrames(3);
                    Check(TuringTestHUD.Instance.IsVerdictVisible, "Trial2.VerdictVisible", "");
                    AuditOverlap("BlindVerdictOverlay");
                    yield return Capture("10_turing_verdict.png");

                    TuringTestHUD.Instance.SubmitVerdictForAudit(true, 78f, 4, "AIM JITTER|FLICK ARCS");
                    yield return WaitFrames(4);

                    // 9. Scorecard + CSV/JSON Export verification
                    Check(TuringTestRunner.IsScorecardReady && TuringTestHUD.Instance.IsScorecardVisible,
                        "Scorecard.Visible", $"ready={TuringTestRunner.IsScorecardReady}");
                    AuditOverlap("FinalScorecardOverlay");
                    yield return Capture("11_turing_scorecard.png");

                    string csvPath = TuringTestRunner.ExportedCsvPath;
                    string jsonPath = TuringTestRunner.ExportedJsonPath;
                    bool csvOk = !string.IsNullOrEmpty(csvPath) && File.Exists(csvPath) && new FileInfo(csvPath).Length > 10;
                    bool jsonOk = !string.IsNullOrEmpty(jsonPath) && File.Exists(jsonPath) && new FileInfo(jsonPath).Length > 10;
                    Check(csvOk && jsonOk, "Scorecard.ExportsExist", $"csv={csvOk} json={jsonOk}");

                    // Archive proof copies into Logs/LR2_TuringAudit and clean synthetic Data/Logs/TuringTests dir
                    try
                    {
                        if (csvOk) File.Copy(csvPath, Path.Combine(_outDir, Path.GetFileName(csvPath)), true);
                        if (jsonOk) File.Copy(jsonPath, Path.Combine(_outDir, Path.GetFileName(jsonPath)), true);
                        if (!string.IsNullOrEmpty(TuringTestRunner.SessionDirPath) &&
                            TuringTestRunner.SessionDirPath.IndexOf("TuringTests", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            Directory.Exists(TuringTestRunner.SessionDirPath))
                        {
                            Directory.Delete(TuringTestRunner.SessionDirPath, true);
                        }
                    }
                    catch (Exception ex)
                    {
                        _report.AppendLine($"  WARN: cleanup/copy note: {ex.Message}");
                    }
                }

                Check(_runtimeErrors == 0, "Runtime.ZeroErrors", $"errors={_runtimeErrors}");

                _report.AppendLine("----------------------------------------------------------------");
                _report.AppendLine(_failures.Count == 0
                    ? "RESULT: PASS (all UI overlap, replay, blind Turing & export checks passed)"
                    : $"RESULT: FAIL ({_failures.Count} failures: {string.Join("; ", _failures)})");

                string reportPath = Path.Combine(_outDir, "audit_report.txt");
                File.WriteAllText(reportPath, _report.ToString());
                Debug.Log($"[LR2 TuringAudit] Wrote report to {reportPath}\n{_report}");

                Time.timeScale = 1f;
                AudioListener.pause = false;
                SessionState.SetBool(KeyDone, true);
                if (SessionState.GetInt(KeyExitCode, -1) >= 0)
                    SessionState.SetInt(KeyExitCode, _failures.Count == 0 ? 0 : 1);

                EditorApplication.isPlaying = false;
                if (SessionState.GetInt(KeyExitCode, -1) >= 0)
                    EditorApplication.delayCall += FinishRun;
            }

            private IEnumerator WaitFrames(int n)
            {
                for (int i = 0; i < n; i++) yield return null;
            }

            private IEnumerator WaitSecondsUnscaled(float s)
            {
                float t = Time.unscaledTime + s;
                while (Time.unscaledTime < t) yield return null;
            }

            private IEnumerator WaitUntil(Func<bool> pred, float timeoutSec, string checkName)
            {
                float deadline = Time.unscaledTime + timeoutSec;
                while (Time.unscaledTime < deadline && !pred())
                    yield return null;
                Check(pred(), checkName, $"elapsed<={timeoutSec:0}s");
            }

            private IEnumerator Capture(string fileName)
            {
                FocusGameView();
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex == null)
                {
                    Check(false, "Screenshot." + fileName, "null texture");
                    yield break;
                }
                string p = Path.Combine(_outDir, fileName);
                File.WriteAllBytes(p, tex.EncodeToPNG());
                Check(File.Exists(p) && new FileInfo(p).Length > 0, "Screenshot." + fileName, $"bytes={new FileInfo(p).Length}");
                Destroy(tex);
            }

            private void AuditOverlap(string stage)
            {
                Canvas.ForceUpdateCanvases();
                var controls = new List<(Selectable el, Rect r)>();
                foreach (var c in FindObjectsByType<Selectable>(FindObjectsInactive.Exclude))
                {
                    if (c == null || !c.isActiveAndEnabled || !IsVisibleUI(c.transform)) continue;
                    if (c.GetComponent<Scrollbar>() != null) continue;
                    var rt = c.transform as RectTransform;
                    if (rt == null) continue;
                    Rect b = ScreenRect(rt);
                    if (b.width > 1f && b.height > 1f) controls.Add((c, Shrink(b, 1.5f)));
                }

                int ctrlOverlaps = 0;
                int textOverlaps = 0;
                var examples = new List<string>();
                for (int i = 0; i < controls.Count; i++)
                {
                    for (int j = i + 1; j < controls.Count; j++)
                    {
                        var a = controls[i];
                        var b = controls[j];
                        if (a.el.transform.IsChildOf(b.el.transform) || b.el.transform.IsChildOf(a.el.transform)) continue;
                        if (a.r.Overlaps(b.r))
                        {
                            ctrlOverlaps++;
                            if (examples.Count < 4) examples.Add($"{a.el.name}/{b.el.name}");
                        }
                    }
                }

                int visTexts = 0;
                foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude))
                {
                    if (t == null || !t.isActiveAndEnabled || t.color.a <= 0.01f ||
                        string.IsNullOrWhiteSpace(t.text) || !IsVisibleUI(t.transform) ||
                        !TryRenderedTextRect(t, out Rect tb))
                        continue;
                    visTexts++;
                    Rect shrunk = Shrink(tb, 1.5f);
                    foreach (var ctrl in controls)
                    {
                        if (t.transform.IsChildOf(ctrl.el.transform) || ctrl.el.transform.IsChildOf(t.transform)) continue;
                        if (shrunk.Overlaps(ctrl.r))
                        {
                            textOverlaps++;
                            if (examples.Count < 4) examples.Add($"{t.text.Replace("\n", " ")}/{ctrl.el.name}");
                        }
                    }
                }

                Check(controls.Count > 0 && visTexts > 0 && ctrlOverlaps == 0 && textOverlaps == 0,
                    $"UIOverlap.{stage}",
                    $"controls={controls.Count} texts={visTexts} ctrlOver={ctrlOverlaps} txtCtrlOver={textOverlaps}" +
                    (examples.Count > 0 ? $" [{string.Join(", ", examples)}]" : ""));
            }

            private static Rect Shrink(Rect r, float pad) =>
                r.width > pad * 2f && r.height > pad * 2f
                    ? Rect.MinMaxRect(r.xMin + pad, r.yMin + pad, r.xMax - pad, r.yMax - pad)
                    : r;

            private static bool IsVisibleUI(Transform t)
            {
                if (t == null || !t.gameObject.activeInHierarchy) return false;
                var c = t.GetComponentInParent<Canvas>();
                if (c == null || !c.isActiveAndEnabled) return false;
                for (var cur = t; cur != null; cur = cur.parent)
                {
                    var cg = cur.GetComponent<CanvasGroup>();
                    if (cg != null && cg.alpha <= 0.01f) return false;
                }
                return true;
            }

            private static Rect ScreenRect(RectTransform rt)
            {
                var c = rt.GetComponentInParent<Canvas>();
                Camera cam = c != null && c.renderMode != RenderMode.ScreenSpaceOverlay ? c.worldCamera : null;
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                Vector2 min = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
                Vector2 max = min;
                for (int i = 1; i < 4; i++)
                {
                    Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, corners[i]);
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
                return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }

            private static bool TryRenderedTextRect(TMP_Text text, out Rect bounds)
            {
                text.ForceMeshUpdate();
                var info = text.textInfo;
                bool found = false;
                Vector2 min = Vector2.zero, max = Vector2.zero;
                var c = text.GetComponentInParent<Canvas>();
                Camera cam = c != null && c.renderMode != RenderMode.ScreenSpaceOverlay ? c.worldCamera : null;
                for (int i = 0; i < info.characterCount; i++)
                {
                    var ch = info.characterInfo[i];
                    if (!ch.isVisible) continue;
                    Vector3[] gc = { ch.bottomLeft, ch.topLeft, ch.topRight, ch.bottomRight };
                    foreach (var pLocal in gc)
                    {
                        Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, text.transform.TransformPoint(pLocal));
                        if (!found) { min = max = p; found = true; }
                        else { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
                    }
                }
                bounds = found ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) : default;
                return found;
            }

            private void Check(bool ok, string name, string detail)
            {
                string line = $"{(ok ? "PASS" : "FAIL")} | {name} | {detail}";
                _report.AppendLine(line);
                if (!ok) _failures.Add(name + (string.IsNullOrEmpty(detail) ? "" : $" ({detail})"));
            }
        }
    }
}
