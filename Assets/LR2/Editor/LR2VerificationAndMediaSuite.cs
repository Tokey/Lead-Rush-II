using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using LR2.Weapons;
using LR2.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;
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

        [MenuItem("LR2/QA/Run Dec 7 Visual & AimLab Verifier", priority = 287)]
        public static void RunDec7VerifyMenu() => Start(exitWhenDone: false, mode: "dec7");

        public static void RunDec7VerifyBatch()
        {
            AssetDatabase.DisallowAutoRefresh();
            Start(exitWhenDone: true, mode: "dec7");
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
            string startScene = mode == "dec7" ? "Assets/LR2/Scenes/LR2_TestRange.unity" : DefaultScene;
            EditorSceneManager.OpenScene(startScene, OpenSceneMode.Single);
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
                if (SessionState.GetString(KeyMode, "full") == "dec7")
                {
                    yield return RunDec7VerificationSuite();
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

            private sealed class ScriptedInputDriver : ISoldierInputSource
            {
                public SoldierInput cmd;
                public void GetInput(SoldierController s, ref SoldierInput input) => input = cmd;
            }

            private IEnumerator RunDec7VerificationSuite()
            {
                string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string logDir = Path.Combine(root, "Logs", "LR2_Dec7Verify");
                Directory.CreateDirectory(logDir);

                bool prevRec = LR2Settings.RecordTelemetry;
                string prevPlayerName = LR2Settings.PlayerName;
                int prevWeapon = LR2Session.SelectedPrimaryWeapon;
                int prevScope = LR2Session.SelectedPrimaryScope;
                var prevPending = LR2Session.PendingSettings;

                _report.AppendLine($"LR2 Dec 7 Visual, Point-Aim, NATO Crate & AimLab Suite ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");

                // -------------------------------------------------------------- PART A: LR2_TestRange (Point-Aim V + HitFeedbackHUD + NATO Crate)
                _report.AppendLine("--- PART A: LR2_TestRange (Point-Aim V, Headshot Kill HUD, NATO AmmoCrate) ---");
                LR2Settings.RecordTelemetry = false;
                ExperimentTelemetryRecorder.CliOutputRoot = "";
                ExperimentSessionRunner.ClearSessionState();
                LR2Session.SelectedPrimaryWeapon = 0; // MK18
                LR2Session.SelectedPrimaryScope = 1;  // HOLO (EOTECH)
                SkirmishSetup.ApplyPreset("1V1");
                SkirmishSetup.PlayerSpectates = false;
                SkirmishSetup.BlindMode = false;
                SkirmishSetup.Active = true;
                LR2Session.PendingSettings = AssetDatabase.LoadAssetAtPath<MatchSettings>("Assets/LR2/Data/Game/MatchSettings_Duel.asset");
                var opTr = SceneManager.LoadSceneAsync("LR2_TestRange", LoadSceneMode.Single);
                while (opTr != null && !opTr.isDone) yield return null;
                yield return WaitUntilPlaying(25f);

                Combatant localCb = Combatant.FindLocalPlayer();
                SoldierController playerSc = localCb != null ? localCb.GetComponent<SoldierController>() : null;
                var drv = new ScriptedInputDriver();
                if (playerSc != null)
                {
                    playerSc.InputSource = drv;
                    drv.cmd = new SoldierInput { absoluteLook = true, aimYaw = playerSc.Yaw, aimPitch = 0f, aim = true };
                    var gunA = playerSc.ActiveFirearm;
                    if (gunA != null) gunA.ApplyScopeChoice(1);
                }
                yield return new WaitForSecondsRealtime(0.55f);

                // Press V once while ADS to toggle canted side-of-gun point aiming
                drv.cmd.cycleScope = true;
                yield return null;
                drv.cmd.cycleScope = false;
                yield return new WaitForSecondsRealtime(0.45f);

                var activeGun = playerSc != null ? playerSc.ActiveFirearm : null;
                bool pointAimOn = activeGun != null && activeGun.IsPointAiming;
                Check(pointAimOn, "PartA.PointAimV", $"gun={activeGun?.name}, isPointAiming={pointAimOn}");
                yield return CaptureSinglePng(Path.Combine(logDir, "dec7_point_aim_v.png"));
                Check(File.Exists(Path.Combine(logDir, "dec7_point_aim_v.png")), "PartA.PointAimPng", "captured dec7_point_aim_v.png");

                int prevHitStyle = LR2Settings.HitmarkerStyle;
                bool prevGrenInd = LR2Settings.GrenadeIndicator;
                LR2Settings.HitmarkerStyle = 1;
                int s1 = LR2Settings.HitmarkerStyle;
                LR2Settings.HitmarkerStyle = 2;
                int s2 = LR2Settings.HitmarkerStyle;
                LR2Settings.HitmarkerStyle = 0; // default: SLEEK VECTOR
                LR2Settings.GrenadeIndicator = true;
                Check(s1 == 1 && s2 == 2 && LR2Settings.HitmarkerStyle == 0, "PartA.HitmarkerStyleCycle", $"s1={s1} s2={s2} reset={LR2Settings.HitmarkerStyle}");

                Vector3 hitWorld = playerSc != null
                    ? playerSc.transform.position + playerSc.transform.forward * 6f + playerSc.transform.right * 0.45f + Vector3.up * 1.15f
                    : Vector3.forward * 6f;
                // 1) Body hit (thin pointy sleek white darts + floating world damage popup)
                HitFeedbackHUD.ShowReplayHit(false, false, hitWorld, false, false, 24f);
                yield return null;
                yield return new WaitForSecondsRealtime(0.03f);
                int dmgPopBody = HitFeedbackHUD.Instance != null ? HitFeedbackHUD.Instance.ActiveDamagePopupCount : 0;
                yield return CaptureSinglePng(Path.Combine(logDir, "dec7_hit_body.png"));
                yield return new WaitForSecondsRealtime(0.38f);

                // 2) Armor break (cyan cracked splitting shield halves + thin cyan ring + damage popup)
                HitFeedbackHUD.ShowReplayHit(false, false, hitWorld + Vector3.up * 0.25f, true, true, 36f);
                yield return null;
                yield return new WaitForSecondsRealtime(0.035f);
                yield return CaptureSinglePng(Path.Combine(logDir, "dec7_hit_armor_break.png"));
                yield return new WaitForSecondsRealtime(0.55f);

                // 3) Body kill (razor crimson double-X darts + clean minimalist skull + damage popup)
                HitFeedbackHUD.ShowReplayHit(false, true, hitWorld + Vector3.up * 0.20f, false, false, 34f);
                yield return null;
                yield return new WaitForSecondsRealtime(0.04f);
                yield return CaptureSinglePng(Path.Combine(logDir, "dec7_hit_kill.png"));
                yield return new WaitForSecondsRealtime(0.65f);

                // 4) Headshot kill (most intense sleek tier: gold precision diamond + winged skull + dual hairline rings + dmg popup)
                HitFeedbackHUD.ShowReplayHit(true, true, hitWorld + Vector3.up * 0.55f, false, false, 112f);
                yield return null;
                yield return new WaitForSecondsRealtime(0.04f);
                int dmgPopHead = HitFeedbackHUD.Instance != null ? HitFeedbackHUD.Instance.ActiveDamagePopupCount : 0;
                yield return CaptureSinglePng(Path.Combine(logDir, "dec7_hit_headshot_kill.png"));
                Check(File.Exists(Path.Combine(logDir, "dec7_hit_headshot_kill.png")), "PartA.HitTiersCaptured", "captured body, armor_break, kill, headshot_kill");
                Check(dmgPopBody >= 1 && dmgPopHead >= 1, "PartA.DamagePopups", $"bodyPopups={dmgPopBody}, headKillPopups={dmgPopHead}");
                yield return new WaitForSecondsRealtime(0.75f);

                // 5) Grenade Threat Indicator check: front lethal grenade + off-screen left chevron grenade
                if (playerSc != null)
                {
                    Vector3 gFrontPos = playerSc.transform.position + playerSc.transform.forward * 2.4f + Vector3.up * 0.45f;
                    Vector3 gLeftPos = playerSc.transform.position - playerSc.transform.right * 4.2f + Vector3.up * 0.65f;
                    var g1 = LR2Grenade.Throw(null, null, gFrontPos, Vector3.zero);
                    var g2 = LR2Grenade.Throw(null, null, gLeftPos, Vector3.zero);
                    if (g1 != null && g1.TryGetComponent<Rigidbody>(out var rb1)) rb1.isKinematic = true;
                    if (g2 != null && g2.TryGetComponent<Rigidbody>(out var rb2)) rb2.isKinematic = true;
                    yield return null;
                    yield return null;
                    yield return new WaitForSecondsRealtime(0.04f);
                    var hud = FindAnyObjectByType<HUDController>();
                    int indCount = hud != null ? hud.ActiveGrenadeIndicatorCount : -1;
                    yield return CaptureSinglePng(Path.Combine(logDir, "dec7_grenade_indicator.png"));
                    Check(indCount >= 2, "PartA.GrenadeIndicator", $"activeIndicators={indCount}");
                    if (g1 != null) Destroy(g1.gameObject);
                    if (g2 != null) Destroy(g2.gameObject);
                    yield return null;
                }
                LR2Settings.HitmarkerStyle = prevHitStyle;
                LR2Settings.GrenadeIndicator = prevGrenInd;

                // Close-up framing of NATO LR2_AmmoCrate
                GameObject tempCrate = null;
                AmmoCrate sceneCrate = FindAnyObjectByType<AmmoCrate>();
                Vector3 cratePos;
                if (sceneCrate != null)
                {
                    cratePos = sceneCrate.transform.position;
                }
                else
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/LR2/Prefabs/Props/LR2_AmmoCrate.prefab");
                    cratePos = playerSc != null
                        ? playerSc.transform.position + playerSc.transform.forward * 3.5f
                        : new Vector3(0f, 0f, 3.5f);
                    if (Physics.Raycast(cratePos + Vector3.up * 5f, Vector3.down, out RaycastHit gh, 20f))
                        cratePos.y = gh.point.y;
                    if (prefab != null) tempCrate = UnityEngine.Object.Instantiate(prefab, cratePos, Quaternion.Euler(0f, 25f, 0f));
                    sceneCrate = tempCrate != null ? tempCrate.GetComponent<AmmoCrate>() : null;
                }
                var camGo = new GameObject("[LR2 Dec7 CrateCam]");
                var closeCam = camGo.AddComponent<Camera>();
                closeCam.fieldOfView = 42f;
                closeCam.nearClipPlane = 0.03f;
                closeCam.depth = 100f;
                camGo.AddComponent<HDAdditionalCameraData>();
                Vector3 focusTarget = cratePos + Vector3.up * 0.25f;
                Vector3 camPos = focusTarget + (sceneCrate != null
                    ? (-sceneCrate.transform.forward * 1.10f + sceneCrate.transform.right * 0.55f + Vector3.up * 0.55f)
                    : new Vector3(0.55f, 0.55f, -1.10f));
                camGo.transform.position = camPos;
                camGo.transform.LookAt(focusTarget);
                if (playerSc != null && playerSc.ViewCamera != null) playerSc.ViewCamera.enabled = false;
                yield return new WaitForSecondsRealtime(0.06f);
                yield return CaptureSinglePng(Path.Combine(logDir, "dec7_nato_ammo_crate.png"));
                if (playerSc != null && playerSc.ViewCamera != null) playerSc.ViewCamera.enabled = true;
                Destroy(camGo);
                if (tempCrate != null) Destroy(tempCrate);
                Check(sceneCrate != null && File.Exists(Path.Combine(logDir, "dec7_nato_ammo_crate.png")),
                    "PartA.NatoAmmoCrate", $"cratePresent={sceneCrate != null}");

                // -------------------------------------------------------------- PART B: LR2_AimLab Live Shootout + v5 Deferred Queue Telemetry
                _report.AppendLine("--- PART B: LR2_AimLab Shootout & v5 Queue Telemetry ---");
                bool hadBestDrones = PlayerPrefs.HasKey(MatchManager.AimLabBestDronesKey);
                bool hadBestDpm = PlayerPrefs.HasKey(MatchManager.AimLabBestDpmKey);
                int prevBestDrones = PlayerPrefs.GetInt(MatchManager.AimLabBestDronesKey, 0);
                float prevBestDpm = PlayerPrefs.GetFloat(MatchManager.AimLabBestDpmKey, 0f);
                PlayerPrefs.DeleteKey(MatchManager.AimLabBestDronesKey);
                PlayerPrefs.DeleteKey(MatchManager.AimLabBestDpmKey);
                LR2Settings.PlayerName = "Tokey";
                LR2Settings.RecordTelemetry = true;
                // B223: AK-12, not the MK18 the rival used to get by default, so the weapon-parity check below can fail.
                LR2Session.SelectedPrimaryWeapon = 1; // AK-12
                LR2Session.SelectedPrimaryScope = 1;  // HOLO
                SkirmishSetup.Active = true;
                SkirmishSetup.PlayerSpectates = false;
                SkirmishSetup.BlindMode = false;
                SkirmishSetup.Mode = GameModeType.AimLab;
                SkirmishSetup.Bots.Clear();
                SkirmishSetup.Bots.Add(new SkirmishBot { archetype = BotArchetype.HumanLike, difficulty = 2, team = TeamId.Bravo });
                LR2Session.PendingSettings = AssetDatabase.LoadAssetAtPath<MatchSettings>("Assets/LR2/Data/Game/MatchSettings_AimLab.asset");

                string skirmishRoot = ExperimentPaths.CategoryLogsRoot(ExperimentLogCategory.Skirmish);
                var existingDirs = new HashSet<string>(
                    Directory.Exists(skirmishRoot) ? Directory.GetDirectories(skirmishRoot) : Array.Empty<string>(),
                    StringComparer.OrdinalIgnoreCase);

                int droneSpawns = 0;
                int grenadesThrown = 0;
                void OnDroneSpawn(DroneSpawnedEvent e) => droneSpawns++;
                void OnGrenThrow(GrenadeThrownEvent e) => grenadesThrown++;
                GameEvents.DroneSpawned += OnDroneSpawn;
                GameEvents.GrenadeThrown += OnGrenThrow;

                var opAl = SceneManager.LoadSceneAsync("LR2_AimLab", LoadSceneMode.Single);
                while (opAl != null && !opAl.isDone) yield return null;
                yield return WaitUntilPlaying(25f);

                bool isAimLab = MatchManager.IsAimLabActive;
                var alPlayer = Combatant.FindLocalPlayer();
                var alPlayerSc = alPlayer != null ? alPlayer.GetComponent<SoldierController>() : null;
                Combatant rivalBot = null;
                foreach (var c in Combatant.All)
                    if (c != null && c.IsBot && c.GetComponent<OrbDrone>() == null) { rivalBot = c; break; }

                bool sideBySideOk = alPlayer != null && rivalBot != null &&
                                    Mathf.Abs(alPlayer.transform.position.z - rivalBot.transform.position.z) < 1.2f &&
                                    Mathf.Abs(alPlayer.transform.position.x - rivalBot.transform.position.x) > 1.5f;
                Check(isAimLab && sideBySideOk, "PartB.AimLabBootAndSideBySide",
                    $"isAimLab={isAimLab}, playerPos={alPlayer?.transform.position}, rivalPos={rivalBot?.transform.position}");

                Vector3 startPos = alPlayer != null ? alPlayer.transform.position : Vector3.zero;
                var alDrv = new ScriptedInputDriver();
                if (alPlayerSc != null) alPlayerSc.InputSource = alDrv;

                // Try moving, sprinting, and throwing grenade: AimLab must keep player stationary and grenade-free
                float lockEnd = Time.realtimeSinceStartup + 0.65f;
                while (Time.realtimeSinceStartup < lockEnd)
                {
                    alDrv.cmd = new SoldierInput
                    {
                        move = new Vector2(1f, 1f),
                        sprint = true,
                        grenade = true,
                        aim = true,
                        absoluteLook = true,
                        aimYaw = 0f,
                        aimPitch = 0f
                    };
                    yield return null;
                }
                float distMoved = alPlayer != null ? Vector3.Distance(startPos, alPlayer.transform.position) : 99f;
                Check(distMoved < 0.06f && grenadesThrown == 0, "PartB.AimLabMovementAndGrenadeLock",
                    $"distMoved={distMoved:0.0000}m, grenadesThrown={grenadesThrown}");

                // Fire a few player test shots at nearest drone while capturing 1P and wide booth views
                OrbDrone nearest = FindAnyObjectByType<OrbDrone>();
                if (nearest != null && alPlayerSc != null)
                {
                    Vector3 aimDir = (nearest.transform.position - alPlayerSc.AimOrigin).normalized;
                    Vector2 yp = LR2Math.DirectionToYawPitch(aimDir);
                    alDrv.cmd = new SoldierInput { absoluteLook = true, aimYaw = yp.x, aimPitch = yp.y, aim = true, fire = true };
                    yield return new WaitForSecondsRealtime(0.25f);
                    alDrv.cmd.fire = false;
                }
                yield return CaptureSinglePng(Path.Combine(logDir, "dec7_aimlab_live.png"));

                var boothGo = new GameObject("[LR2 Dec7 BoothCam]");
                var boothCam = boothGo.AddComponent<Camera>();
                boothCam.fieldOfView = 55f;
                boothCam.nearClipPlane = 0.05f;
                boothCam.depth = 100f;
                boothGo.AddComponent<HDAdditionalCameraData>();
                boothGo.transform.position = new Vector3(4.2f, 2.7f, -10.8f);
                boothGo.transform.LookAt(new Vector3(0f, 1.8f, 4.5f));
                if (alPlayerSc != null && alPlayerSc.ViewCamera != null) alPlayerSc.ViewCamera.enabled = false;
                yield return new WaitForSecondsRealtime(0.06f);
                yield return CaptureSinglePng(Path.Combine(logDir, "dec7_aimlab_booth.png"));
                if (alPlayerSc != null && alPlayerSc.ViewCamera != null) alPlayerSc.ViewCamera.enabled = true;
                Destroy(boothGo);

                // Let shootout run ~7.5s so Rival Bot actively engages & spawns drones, verifying zero mid-round disk writes
                yield return new WaitForSecondsRealtime(7.5f);

                bool midRoundDirWritten = false;
                if (Directory.Exists(skirmishRoot))
                {
                    foreach (string d in Directory.GetDirectories(skirmishRoot))
                    {
                        if (existingDirs.Contains(d)) continue;
                        if (Directory.GetFiles(d, "Ticks_*.csv").Length > 0 || Directory.GetFiles(d, "Targets_*.csv").Length > 0)
                            midRoundDirWritten = true;
                    }
                }
                int activeOrbs = FindObjectsByType<OrbDrone>().Length;
                int botShots = rivalBot != null ? rivalBot.stats.shotsFired : 0;
                Check(!midRoundDirWritten && ExperimentTelemetryRecorder.Instance != null, "PartB.DeferredRamQueueNoMidRoundIO",
                    $"recorder={ExperimentTelemetryRecorder.Instance != null}, midRoundDirWritten={midRoundDirWritten}");
                Check((droneSpawns > 0 || activeOrbs > 0) && botShots > 0, "PartB.AimLabDronesAndRivalBotFiring",
                    $"droneSpawns={droneSpawns}, activeOrbs={activeOrbs}, rivalShots={botShots}");

                // B223 D2: the rival must race with the player's gun.
                var rivalSc = rivalBot != null ? rivalBot.GetComponent<SoldierController>() : null;
                var pDef = alPlayerSc != null && alPlayerSc.ActiveFirearm != null ? alPlayerSc.ActiveFirearm.Definition : null;
                var rDef = rivalSc != null && rivalSc.ActiveFirearm != null ? rivalSc.ActiveFirearm.Definition : null;
                Check(pDef != null && pDef == rDef, "PartB.AimLabSameWeapon", $"player={pDef?.name}, rival={rDef?.name}");

                // B223 D7: empty minimap and grenade badge hidden in Aim Lab; HUD states which limit ends the run.
                var alHud = FindAnyObjectByType<HUDController>();
                bool minimapHidden = alHud != null && !alHud.IsMinimapVisible;
                string weapLabel = alHud != null && alHud.weaponName != null ? alHud.weaponName.text : "";
                bool fragHidden = !string.IsNullOrEmpty(weapLabel) && weapLabel.IndexOf("FRAG", StringComparison.OrdinalIgnoreCase) < 0;
                string limitLabel = alHud != null && alHud.limitText != null ? alHud.limitText.text : "";
                bool limitExplicit = limitLabel.IndexOf("DRONES", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                     limitLabel.IndexOf("0:00", StringComparison.OrdinalIgnoreCase) >= 0;
                Check(minimapHidden && fragHidden && limitExplicit, "PartB.AimLabHudCleanAndLimit",
                    $"minimapHidden={minimapHidden}, fragHidden={fragHidden} ('{weapLabel}'), limit='{limitLabel}'");

                yield return EndMatchAndAwaitSave("PartB.AimLabEndAndFlush");
                // B223 D9: drones stop moving once the run has ended.
                int movingOrbs = 0;
                foreach (var o in UnityEngine.Object.FindObjectsByType<OrbDrone>(FindObjectsSortMode.None))
                    if (o != null && o.enabled && !o.IsDead) movingOrbs++;
                Check(movingOrbs == 0, "PartB.AimLabDronesStopAtEnd", $"enabledLiveDrones={movingOrbs}");

                // B223 D6: Aim Lab results screen shows DRONES, ACC, STREAK, DRONES/MIN, personal best, RETRY, and no deaths column.
                var gmc = FindAnyObjectByType<GameMenuController>();
                float waitEnd = Time.realtimeSinceStartup + 2.2f;
                while (Time.realtimeSinceStartup < waitEnd && (gmc == null || gmc.endPanel == null || gmc.endPanel.alpha < 0.9f))
                    yield return null;
                string endSub = gmc != null && gmc.endSubtitle != null ? gmc.endSubtitle.text : "";
                string endBoard = gmc != null && gmc.endScoreboard != null ? gmc.endScoreboard.text : "";
                string retryLbl = gmc != null && gmc.endRestartButton != null
                    ? (gmc.endRestartButton.GetComponentInChildren<TMPro.TMP_Text>(true)?.text ?? "")
                    : "";
                bool endSubOk = endSub.IndexOf("DRONES", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                endSub.IndexOf("ACC", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                endSub.IndexOf("STREAK", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                endSub.IndexOf("DRONES/MIN", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                endSub.IndexOf("BEST", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                endSub.IndexOf("KILLS", StringComparison.OrdinalIgnoreCase) < 0;
                bool endBoardOk = endBoard.IndexOf("DRONES", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                  endBoard.IndexOf("ACC", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                  endBoard.IndexOf("STREAK", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                  endBoard.IndexOf("DRONES/M", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                  endBoard.IndexOf("<pos=65%>D<pos=75%>A", StringComparison.OrdinalIgnoreCase) < 0 &&
                                  endBoard.IndexOf("KILLS", StringComparison.OrdinalIgnoreCase) < 0;
                bool retryOk = string.Equals(retryLbl, "RETRY", StringComparison.OrdinalIgnoreCase);
                bool elapsedOk = MatchManager.Instance != null && MatchManager.Instance.ElapsedPlayingSeconds > 4f;
                bool pbOk = alPlayer == null || alPlayer.stats.kills == 0 ||
                            (PlayerPrefs.GetInt(MatchManager.AimLabBestDronesKey, 0) >= alPlayer.stats.kills &&
                             PlayerPrefs.GetFloat(MatchManager.AimLabBestDpmKey, 0f) > 0f);
                Check(endSubOk && endBoardOk && retryOk && elapsedOk && pbOk, "PartB.AimLabEndScreenAndStats",
                    $"sub='{endSub}', retry='{retryLbl}', elapsed={MatchManager.Instance?.ElapsedPlayingSeconds:0.0}s, pbOk={pbOk}");
                // B223 D5 / D11: Aim Lab respects RecordTelemetry and preserves AimLab mode in replay resolution.
                bool telGateOk = !ExperimentTelemetryRecorder.ShouldRecordForMatch(false, false, false) &&
                                 ExperimentTelemetryRecorder.ShouldRecordForMatch(true, false, false);
                Check(telGateOk, "PartB.AimLabTelemetryRespectsSetting",
                    $"off={ExperimentTelemetryRecorder.ShouldRecordForMatch(false, false, false)}, on={ExperimentTelemetryRecorder.ShouldRecordForMatch(true, false, false)}");
                bool replayModeOk = TuringTestRunner.ResolveGameMode("AimLab") == GameModeType.AimLab && MatchManager.IsAimLabActive;
                Check(replayModeOk, "PartB.AimLabReplayPreservesMode",
                    $"resolved={TuringTestRunner.ResolveGameMode("AimLab")}, isAimLabActive={MatchManager.IsAimLabActive}");
                GameEvents.DroneSpawned -= OnDroneSpawn;
                GameEvents.GrenadeThrown -= OnGrenThrow;

                string savedAimLabDir = "";
                if (Directory.Exists(skirmishRoot))
                {
                    foreach (string d in Directory.GetDirectories(skirmishRoot))
                    {
                        if (!existingDirs.Contains(d)) { savedAimLabDir = d; break; }
                    }
                }
                bool hasTokeyName = !string.IsNullOrEmpty(savedAimLabDir) &&
                                    Path.GetFileName(savedAimLabDir).IndexOf("Tokey", StringComparison.OrdinalIgnoreCase) >= 0;
                bool hasTicks = !string.IsNullOrEmpty(savedAimLabDir) && Directory.GetFiles(savedAimLabDir, "Ticks_*.csv", SearchOption.AllDirectories).Length > 0;
                string[] targetFiles = !string.IsNullOrEmpty(savedAimLabDir) ? Directory.GetFiles(savedAimLabDir, "Targets_*.csv", SearchOption.AllDirectories) : Array.Empty<string>();
                bool hasTargets = targetFiles.Length > 0;
                bool hasEvents = !string.IsNullOrEmpty(savedAimLabDir) && Directory.GetFiles(savedAimLabDir, "Events_*.csv", SearchOption.AllDirectories).Length > 0;
                bool hasSummary = !string.IsNullOrEmpty(savedAimLabDir) && Directory.GetFiles(savedAimLabDir, "Summary_*.csv", SearchOption.AllDirectories).Length > 0;
                bool hasMeta = !string.IsNullOrEmpty(savedAimLabDir) && Directory.GetFiles(savedAimLabDir, "Meta_*.json", SearchOption.AllDirectories).Length > 0;
                int targetRows = hasTargets ? File.ReadAllLines(targetFiles[0]).Length : 0;
                _report.AppendLine($"SAVED_AIMLAB_DIR={savedAimLabDir}");
                Check(hasTokeyName && hasTicks && hasTargets && hasEvents && hasSummary && hasMeta && targetRows > 1,
                    "PartB.TelemetryV5FilesAndTargets",
                    $"tokey={hasTokeyName} ticks={hasTicks} targets={hasTargets}(rows={targetRows}) events={hasEvents} summary={hasSummary} meta={hasMeta}");

                // -------------------------------------------------------------- PART C: Continuous Adaptive Spectrum in Spectate UI
                _report.AppendLine("--- PART C: Continuous Adaptive Spectrum Mid-Match & Spectate UI ---");
                LR2Settings.RecordTelemetry = false;
                LR2Settings.BotDebugHudMode = 1;
                LR2Settings.SpectatorViewMode = 0;
                SkirmishSetup.Active = true;
                SkirmishSetup.PlayerSpectates = true;
                SkirmishSetup.BlindMode = false;
                SkirmishSetup.PlayerTeam = TeamId.None;
                SkirmishSetup.Mode = GameModeType.TeamDeathmatch;
                SkirmishSetup.Bots.Clear();
                SkirmishSetup.Bots.Add(new SkirmishBot { archetype = BotArchetype.HumanFitted, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 5, team = TeamId.Alpha });
                SkirmishSetup.Bots.Add(new SkirmishBot { archetype = BotArchetype.HumanFitted, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 5, team = TeamId.Bravo });
                LR2Session.PendingSettings = AssetDatabase.LoadAssetAtPath<MatchSettings>("Assets/LR2/Data/Game/MatchSettings_TDM.asset");
                yield return ReloadSaltworksAndWaitPlaying(25f);

                Combatant adpCb = FindActiveBot(BotArchetype.HumanFitted);
                BotController adpBot = adpCb != null ? adpCb.GetComponent<BotController>() : null;
                var spec = SpectatorCamera.Instance;
                if (spec != null && adpCb != null) spec.SetTarget(adpCb);
                yield return new WaitForSecondsRealtime(1.0f);
                if (adpBot != null)
                {
                    AdaptiveDifficultyTracker.ManualNudge(adpBot, +0.85f);
                }
                yield return new WaitForSecondsRealtime(2.5f);
                var snapAdp = AdaptiveDifficultyTracker.GetSnapshot(adpBot);
                yield return CaptureSinglePng(Path.Combine(logDir, "dec7_adaptive_spectate.png"));
                Check(adpBot != null && adpBot.IsAdaptiveMode && snapAdp.shiftCount >= 1 && snapAdp.currentTier > 2.0f,
                    "PartC.AdaptiveSpectrumSpectate",
                    $"isAdp={adpBot?.IsAdaptiveMode} tier={snapAdp.currentTier:0.00} delta={snapAdp.lastDelta:0.00} shifts={snapAdp.shiftCount} reason={snapAdp.reason}");

                // Restore settings cleanly
                if (hadBestDrones) PlayerPrefs.SetInt(MatchManager.AimLabBestDronesKey, prevBestDrones);
                else PlayerPrefs.DeleteKey(MatchManager.AimLabBestDronesKey);
                if (hadBestDpm) PlayerPrefs.SetFloat(MatchManager.AimLabBestDpmKey, prevBestDpm);
                else PlayerPrefs.DeleteKey(MatchManager.AimLabBestDpmKey);
                LR2Settings.RecordTelemetry = prevRec;
                LR2Settings.PlayerName = prevPlayerName;
                LR2Settings.Save();
                LR2Session.SelectedPrimaryWeapon = prevWeapon;
                LR2Session.SelectedPrimaryScope = prevScope;
                LR2Session.PendingSettings = prevPending;
                SkirmishSetup.Active = false;
                ExperimentSessionRunner.ClearSessionState();

                Check(_runtimeErrors == 0, "Dec7.ZeroRuntimeErrors", $"runtimeErrors={_runtimeErrors}");

                Application.logMessageReceived -= OnLog;
                _report.AppendLine($"Failures: {_failures.Count}");
                string reportPath = Path.Combine(logDir, "report.txt");
                File.WriteAllText(reportPath, _report.ToString(), new UTF8Encoding(false));
                Debug.Log($"[LR2] Dec7VerificationSuite complete -> {reportPath} (Failures: {_failures.Count})");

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
