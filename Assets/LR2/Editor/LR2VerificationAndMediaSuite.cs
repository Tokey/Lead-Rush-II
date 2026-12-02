using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using LR2.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace LR2.EditorTools
{
    /// <summary>
    /// Visible verification suite for B190 (3-folder schemaVersion 4 logs across Skirmish, AIvsAI, Experiments),
    /// B183 R35 live bench check, and presentation gameplay GIF/PNG capture in Saltworks.
    /// </summary>
    [InitializeOnLoad]
    public static class LR2VerificationAndMediaSuite
    {
        private const string KeyActive = "LR2VerifySuite.Active";
        private const string KeyDone = "LR2VerifySuite.Done";
        private const string KeyExitCode = "LR2VerifySuite.ExitCode";
        private const string KeyPrevRunInBg = "LR2VerifySuite.PrevRunInBg";
        private const string KeyMode = "LR2VerifySuite.Mode";
        private const string DefaultScene = "Assets/LR2/Scenes/LR2_Saltworks.unity";

        static LR2VerificationAndMediaSuite()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("LR2/QA/Run B190 & Presentation Verification Suite", priority = 286)]
        public static void RunMenu() => Start(exitWhenDone: false, mode: "full");

        public static void RunBatch()
        {
            AssetDatabase.DisallowAutoRefresh();
            Start(exitWhenDone: true, mode: "full");
        }

        public static void CaptureHumanFpOnlyBatch()
        {
            AssetDatabase.DisallowAutoRefresh();
            Start(exitWhenDone: true, mode: "humanfp");
        }

        private static void Start(bool exitWhenDone, string mode)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[LR2] VerificationSuite: editor already in Play Mode.");
                return;
            }

            SessionState.SetBool(KeyActive, true);
            SessionState.SetBool(KeyDone, false);
            SessionState.SetString(KeyMode, mode);
            SessionState.SetInt(KeyExitCode, exitWhenDone ? 0 : -1);
            SessionState.SetBool(KeyPrevRunInBg, PlayerSettings.runInBackground);
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.OpenScene(DefaultScene, OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(KeyActive, false)) return;

            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.runInBackground = true;
                var go = new GameObject("[LR2 VerificationSuite Runner]");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<SuiteRunner>();
            }
            else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(KeyDone, false))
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
            ExperimentSessionRunner.ClearSessionState();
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

        private sealed class SuiteRunner : MonoBehaviour
        {
            private readonly StringBuilder _report = new StringBuilder();
            private readonly List<string> _failures = new List<string>();
            private int _runtimeErrors;

            private void OnLog(string msg, string stack, LogType type)
            {
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                if (msg.Contains("PlasticSCM") || msg.Contains("unityplastic") || msg.Contains("SearchDatabase")) return;
                _runtimeErrors++;
                if (_runtimeErrors <= 15) _report.AppendLine($"  ERR: {type} {msg}");
            }

            private void Check(bool cond, string label, string detail)
            {
                _report.AppendLine($"  [{(cond ? "PASS" : "FAIL")}] {label}: {detail}");
                if (!cond) _failures.Add($"{label}: {detail}");
            }

            private IEnumerator Start()
            {
                Application.logMessageReceived += OnLog;
                if (SessionState.GetString(KeyMode, "full") == "humanfp")
                {
                    yield return RunHumanFpCaptureOnly();
                    yield break;
                }
                string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string logDir = Path.Combine(root, "Logs", "LR2_VerificationSuite");
                string capRoot = Path.Combine(root, "Logs", "PresentationCapture");
                string presMediaDir = Path.Combine(root, "Docs", "Media", "presentation");
                Directory.CreateDirectory(logDir);
                Directory.CreateDirectory(capRoot);
                Directory.CreateDirectory(presMediaDir);

                bool prevRecordTelemetry = LR2Settings.RecordTelemetry;
                int prevHudMode = LR2Settings.BotDebugHudMode;
                int prevSpecMode = LR2Settings.SpectatorViewMode;
                ExperimentSessionConfig prevDraft = ExperimentSessionRunner.LoadDraft();

                ExperimentTelemetryRecorder.CliOutputRoot = "";
                LR2Settings.RecordTelemetry = true;

                _report.AppendLine($"LR2 B190 / B183 R35 / Presentation Capture Suite ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");

                // -------------------------------------------------------------- STAGE 1: SKIRMISH
                _report.AppendLine("--- STAGE 1: SKIRMISH ---");
                ExperimentSessionRunner.ClearSessionState();
                SkirmishSetup.ApplyPreset("1V1");
                SkirmishSetup.PlayerSpectates = false;
                SkirmishSetup.BlindMode = false;
                SkirmishSetup.Active = true;
                SkirmishSetup.Bots[0].archetype = BotArchetype.HumanLike;
                SkirmishSetup.Bots[0].difficulty = 1;
                LR2Session.PendingSettings = AssetDatabase.LoadAssetAtPath<MatchSettings>("Assets/LR2/Data/Game/MatchSettings_Duel.asset");
                yield return ReloadSaltworksAndWaitPlaying(25f);

                Check(MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Playing && ExperimentTelemetryRecorder.Instance != null,
                    "Stage1.SkirmishBoot", $"state={MatchManager.Instance?.State}, recorder={ExperimentTelemetryRecorder.Instance != null}");
                yield return new WaitForSecondsRealtime(7.5f);
                yield return EndMatchAndAwaitSave("Stage1.SkirmishSave");

                // -------------------------------------------------------------- STAGE 2: AIvsAI (SPECTATE) + CAPTURES + B183 R35 BENCH
                _report.AppendLine("--- STAGE 2: AIvsAI + B183 R35 + PRESENTATION CAPTURES ---");
                ExperimentSessionRunner.ClearSessionState();
                SkirmishSetup.Active = true;
                SkirmishSetup.PlayerSpectates = true;
                SkirmishSetup.BlindMode = false;
                SkirmishSetup.PlayerTeam = TeamId.None;
                SkirmishSetup.Mode = GameModeType.TeamDeathmatch;
                SkirmishSetup.Bots.Clear();
                for (int t = 0; t < 4; t++)
                    SkirmishSetup.Bots.Add(new SkirmishBot { archetype = BotArchetype.HumanLike, difficulty = t, team = TeamId.Alpha });
                for (int t = 0; t < 4; t++)
                    SkirmishSetup.Bots.Add(new SkirmishBot { archetype = BotArchetype.DumbRobotic, difficulty = t, team = TeamId.Bravo });

                LR2Settings.BotDebugHudMode = 1;
                LR2Settings.SpectatorViewMode = 0;
                LR2Session.PendingSettings = AssetDatabase.LoadAssetAtPath<MatchSettings>("Assets/LR2/Data/Game/MatchSettings_TDM.asset");
                yield return ReloadSaltworksAndWaitPlaying(25f);

                var spec = SpectatorCamera.Instance;
                var hud = AIBotDebugHUD.Instance;
                Check(MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Playing && spec != null && hud != null,
                    "Stage2.SpectateBoot", $"mm={MatchManager.Instance?.State}, spec={spec != null}, hud={hud != null}");

                yield return new WaitForSecondsRealtime(4.0f);

                // Clip A: Chase Cam + Followed HUD on an active HumanLike bot
                Combatant hlTarget = FindActiveBot(BotArchetype.HumanLike);
                if (hlTarget != null && spec != null)
                {
                    spec.SetTarget(hlTarget);
                    spec.SetViewTransient(0);
                    yield return new WaitForSecondsRealtime(0.4f);
                }
                yield return CaptureSequence(Path.Combine(capRoot, "aivsai_chase_hud"), 28, 0.11f);
                Check(Directory.GetFiles(Path.Combine(capRoot, "aivsai_chase_hud"), "*.jpg").Length == 28,
                    "Capture.ChaseHud", "28 frames captured");

                // Clip B: Human bot FP View (Eye View)
                hlTarget = FindActiveBot(BotArchetype.HumanLike);
                if (hlTarget != null && spec != null)
                {
                    spec.SetTarget(hlTarget);
                    spec.SetViewTransient(1);
                    yield return new WaitForSecondsRealtime(0.45f);
                }
                yield return CaptureSequence(Path.Combine(capRoot, "human_bot_fp_hud"), 28, 0.11f);
                Check(Directory.GetFiles(Path.Combine(capRoot, "human_bot_fp_hud"), "*.jpg").Length == 28,
                    "Capture.HumanBotFp", "28 frames captured");

                // Clip C: Dumb bot FP View (Eye View)
                Combatant dumbTarget = FindActiveBot(BotArchetype.DumbRobotic);
                if (dumbTarget != null && spec != null)
                {
                    spec.SetTarget(dumbTarget);
                    spec.SetViewTransient(1);
                    yield return new WaitForSecondsRealtime(0.45f);
                }
                yield return CaptureSequence(Path.Combine(capRoot, "dumb_bot_fp_hud"), 28, 0.11f);
                Check(Directory.GetFiles(Path.Combine(capRoot, "dumb_bot_fp_hud"), "*.jpg").Length == 28,
                    "Capture.DumbBotFp", "28 frames captured");

                // Still D: All-Bots Overhead Free Camera + All Bots HUD
                AIBotDebugHUD.SetModeForAudit(2);
                if (spec != null)
                {
                    Vector3 center = ComputeArenaCenter();
                    spec.SetFreePose(center + new Vector3(0f, 18f, -20f), center);
                }
                yield return new WaitForSecondsRealtime(0.55f);
                yield return CaptureSinglePng(Path.Combine(presMediaDir, "aivsai_all_bots.png"));
                Check(File.Exists(Path.Combine(presMediaDir, "aivsai_all_bots.png")),
                    "Capture.AllBotsOverhead", Path.Combine(presMediaDir, "aivsai_all_bots.png"));

                AIBotDebugHUD.SetModeForAudit(-1);
                LR2Settings.BotDebugHudMode = 1;
                if (spec != null) spec.SetViewTransient(0);

                // Let AI vs AI fight finish cleanly for ~18s more to gather richer B183 R35 telemetry
                yield return new WaitForSecondsRealtime(18.0f);
                LogBenchSummary();
                yield return EndMatchAndAwaitSave("Stage2.AIvsAISave");

                // -------------------------------------------------------------- STAGE 3: EXPERIMENTS
                _report.AppendLine("--- STAGE 3: EXPERIMENTS ---");
                ExperimentSessionRunner.ClearSessionState();
                var cfg = new ExperimentSessionConfig
                {
                    sessionName = "VERIFICATION_V4",
                    blindCondition = false,
                    randomizeOrder = false,
                    promptHumanRating = false,
                    telemetryHz = 20,
                    matches = new List<ExperimentMatchSpec>()
                };
                var mSpec = ExperimentSessionRunner.MakeMatch("VERIFY V4", true, GameModeType.TeamDeathmatch, 0, 25, 120f, LlmIntegrationMode.Off);
                mSpec.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanLike, difficulty = 1, team = TeamId.Alpha });
                mSpec.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanLike, difficulty = 3, team = TeamId.Alpha });
                mSpec.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.DumbRobotic, difficulty = 1, team = TeamId.Bravo });
                mSpec.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.DumbRobotic, difficulty = 3, team = TeamId.Bravo });
                cfg.matches.Add(mSpec);

                ExperimentSessionRunner.StartSession(
                    cfg,
                    _ => AssetDatabase.LoadAssetAtPath<MatchSettings>("Assets/LR2/Data/Game/MatchSettings_TDM.asset"),
                    _ => SceneManager.LoadScene("LR2_Saltworks"));
                if (prevDraft != null) ExperimentSessionRunner.SaveDraft(prevDraft);

                yield return WaitUntilPlaying(25f);
                Check(MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Playing && ExperimentSessionRunner.IsSessionActive,
                    "Stage3.ExperimentBoot", $"session={ExperimentSessionRunner.SessionId}");
                yield return new WaitForSecondsRealtime(8.5f);
                yield return EndMatchAndAwaitSave("Stage3.ExperimentSave");
                ExperimentPaths.AdvanceSessionId(ExperimentSessionRunner.SessionNumId);
                ExperimentSessionRunner.ClearSessionState();

                // Restore settings cleanly
                LR2Settings.RecordTelemetry = prevRecordTelemetry;
                LR2Settings.BotDebugHudMode = prevHudMode;
                LR2Settings.SpectatorViewMode = prevSpecMode;
                LR2Settings.Save();

                Check(_runtimeErrors == 0, "Suite.ZeroRuntimeErrors", $"runtimeErrors={_runtimeErrors}");

                Application.logMessageReceived -= OnLog;
                _report.AppendLine($"Failures: {_failures.Count}");
                string reportPath = Path.Combine(logDir, "report.txt");
                File.WriteAllText(reportPath, _report.ToString(), new UTF8Encoding(false));
                Debug.Log($"[LR2] VerificationSuite complete -> {reportPath} (Failures: {_failures.Count})");

                int currentExit = SessionState.GetInt(KeyExitCode, -1);
                if (currentExit >= 0) SessionState.SetInt(KeyExitCode, _failures.Count == 0 ? 0 : 1);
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

            private IEnumerator RunHumanFpCaptureOnly()
            {
                string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string capDir = Path.Combine(root, "Logs", "PresentationCapture", "human_bot_fp_hud");
                bool prevRec = LR2Settings.RecordTelemetry;
                int prevHud = LR2Settings.BotDebugHudMode;
                int prevSpec = LR2Settings.SpectatorViewMode;

                ExperimentTelemetryRecorder.CliOutputRoot = "";
                LR2Settings.RecordTelemetry = false;
                ExperimentSessionRunner.ClearSessionState();
                SkirmishSetup.Active = true;
                SkirmishSetup.PlayerSpectates = true;
                SkirmishSetup.BlindMode = false;
                SkirmishSetup.PlayerTeam = TeamId.None;
                SkirmishSetup.Mode = GameModeType.TeamDeathmatch;
                SkirmishSetup.Bots.Clear();
                for (int t = 0; t < 4; t++)
                    SkirmishSetup.Bots.Add(new SkirmishBot { archetype = BotArchetype.HumanLike, difficulty = t, team = TeamId.Alpha });
                for (int t = 0; t < 4; t++)
                    SkirmishSetup.Bots.Add(new SkirmishBot { archetype = BotArchetype.HumanLike, difficulty = t, team = TeamId.Bravo });

                LR2Settings.BotDebugHudMode = 1;
                LR2Settings.SpectatorViewMode = 1;
                LR2Session.PendingSettings = AssetDatabase.LoadAssetAtPath<MatchSettings>("Assets/LR2/Data/Game/MatchSettings_TDM.asset");
                yield return ReloadSaltworksAndWaitPlaying(25f);

                var spec = SpectatorCamera.Instance;
                float deadline = Time.realtimeSinceStartup + 14f;
                Combatant hlTarget = null;
                while (Time.realtimeSinceStartup < deadline)
                {
                    hlTarget = FindActiveBot(BotArchetype.HumanLike);
                    if (hlTarget != null && hlTarget.GetComponent<BotController>()?.Blackboard.targetVisible == true) break;
                    yield return new WaitForSecondsRealtime(0.25f);
                }
                if (hlTarget != null && spec != null)
                {
                    spec.SetTarget(hlTarget);
                    spec.SetViewTransient(1);
                    yield return new WaitForSecondsRealtime(0.35f);
                }
                yield return CaptureSequence(capDir, 28, 0.11f);

                LR2Settings.RecordTelemetry = prevRec;
                LR2Settings.BotDebugHudMode = prevHud;
                LR2Settings.SpectatorViewMode = prevSpec;
                LR2Settings.Save();
                Application.logMessageReceived -= OnLog;

                int currentExit = SessionState.GetInt(KeyExitCode, -1);
                if (currentExit >= 0) SessionState.SetInt(KeyExitCode, 0);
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

            private IEnumerator ReloadSaltworksAndWaitPlaying(float timeoutSec)
            {
                var op = SceneManager.LoadSceneAsync("LR2_Saltworks", LoadSceneMode.Single);
                while (op != null && !op.isDone) yield return null;
                yield return WaitUntilPlaying(timeoutSec);
            }

            private IEnumerator WaitUntilPlaying(float timeoutSec)
            {
                float deadline = Time.realtimeSinceStartup + timeoutSec;
                while ((MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing) &&
                       Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                yield return null;
            }

            private IEnumerator EndMatchAndAwaitSave(string checkName)
            {
                var mm = MatchManager.Instance;
                if (mm != null && mm.State != MatchState.Ended) mm.EndMatch();
                float deadline = Time.realtimeSinceStartup + 20f;
                while (!ExperimentTelemetryRecorder.IsIdleOrSaveComplete && Time.realtimeSinceStartup < deadline)
                    yield return null;
                yield return new WaitForSecondsRealtime(0.55f);
                Check(ExperimentTelemetryRecorder.IsIdleOrSaveComplete, checkName,
                    $"idleOrComplete={ExperimentTelemetryRecorder.IsIdleOrSaveComplete}");
            }

            private void LogBenchSummary()
            {
                var mm = MatchManager.Instance;
                if (mm == null) return;
                foreach (var c in mm.Participants)
                {
                    if (c == null) continue;
                    var b = c.GetComponent<BotController>();
                    string arch = b != null ? b.Archetype.ToString() : "Human";
                    int tier = b != null ? b.TierIndex : -1;
                    _report.AppendLine($"  Actor {c.DisplayName} [{arch}/T{tier}] team={c.Team} K={c.stats.kills} D={c.stats.deaths}");
                }
            }

            private static Combatant FindActiveBot(BotArchetype arch)
            {
                Combatant fallback = null;
                foreach (var c in Combatant.All)
                {
                    if (c == null || !c.IsBot || !c.IsAlive) continue;
                    var b = c.GetComponent<BotController>();
                    if (b == null || b.Archetype != arch) continue;
                    if (b.Blackboard.target != null && b.Blackboard.targetVisible) return c;
                    if (fallback == null) fallback = c;
                }
                return fallback;
            }

            private static Vector3 ComputeArenaCenter()
            {
                var tri = NavMesh.CalculateTriangulation();
                if (tri.vertices == null || tri.vertices.Length == 0) return Vector3.zero;
                Vector3 sum = Vector3.zero;
                for (int i = 0; i < tri.vertices.Length; i++) sum += tri.vertices[i];
                return sum / tri.vertices.Length;
            }

            private static IEnumerator CaptureSequence(string folder, int frameCount, float intervalSec)
            {
                Directory.CreateDirectory(folder);
                foreach (string old in Directory.GetFiles(folder, "*.jpg")) File.Delete(old);
                for (int i = 0; i < frameCount; i++)
                {
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    if (tex != null)
                    {
                        File.WriteAllBytes(Path.Combine(folder, $"frame_{i:00}.jpg"), tex.EncodeToJPG(88));
                        Destroy(tex);
                    }
                    yield return new WaitForSecondsRealtime(intervalSec);
                }
            }

            private static IEnumerator CaptureSinglePng(string path)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null)
                {
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Destroy(tex);
                }
            }
        }
    }
}
