using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using KINEMATION.Shared.KAnimationCore.Runtime.Rig;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.EditorTools
{
    /// <summary>
    /// Measures ADS and grip on the frame the player actually sees. For every rifle and sight (and the pistol) it records
    /// where the sight line lands on screen at 25 m, where the bullet ray lands, how far each hand slides on the gun between
    /// hip fire and ADS (Kinemation robot hands and the visible mirrored hands), how far the visible fingers sit from the
    /// robot's gripping fingers, and where the thumbs are relative to the sight picture. Nothing is pushed into place before
    /// measuring. A second ADS pass runs with WeaponAntiClip switched off, so Kinemation's own alignment can be compared.
    /// Screenshots (ADS with screen-centre / bullet / sight marks, hip, and side close-ups of the hands) go next to the report.
    /// Batch:  -executeMethod LR2.EditorTools.LR2AimGripAudit.RunBatch [-lr2AimGripTag before]
    /// Editor: LR2AgentBridge command "aim-audit [tag] [force] [motion|strafe|adstime|clip]"; the editor stays open and returns to the scene it had.
    /// "adstime" times ADS in and out per gun (standing and out of a sprint) and writes ads_trace.csv.
    /// "clip" measures how close the gun comes to the eye (near clip plane) while strafing, backing up and firing; clip_trace.csv.
    /// "pivot" (B233) measures how far the centre of the active sight is from the screen centre while aiming and moving, turning,
    /// firing, jumping, crouching and leaning, on the frame as it is drawn, with the sight pivot off and on; pivot.csv, pivot_trace.csv.
    /// "handling" (12-15) checks the hold at the hip, the moving gun parts, the reloads and the charm: LR2AimGripAuditHandling.cs.
    /// Batch mode picks the same modes with -lr2AimGripMode motion|strafe|adstime|clip|pivot|handling.
    /// </summary>
    [InitializeOnLoad]
    public static partial class LR2AimGripAudit
    {
        private const string KeyActive = "LR2AimGrip.Active", KeyDone = "LR2AimGrip.Done", KeyTag = "LR2AimGrip.Tag";
        private const string KeyExit = "LR2AimGrip.Exit", KeyCode = "LR2AimGrip.Code", KeyPrevScene = "LR2AimGrip.PrevScene";
        private const string KeyMotion = "LR2AimGrip.Motion", KeyStrafe = "LR2AimGrip.Strafe", KeyAdsTiming = "LR2AimGrip.AdsTiming";
        private const string KeyClearance = "LR2AimGrip.Clearance", KeyBotJerk = "LR2AimGrip.BotJerk", KeyPivot = "LR2AimGrip.Pivot", KeyHandling = "LR2AimGrip.Handling";
        private const string KeyRunInBgSaved = "LR2AimGrip.RunInBgSaved", KeyRunInBgWas = "LR2AimGrip.RunInBgWas";
        private const string Scene = "Assets/LR2/Scenes/LR2_TestRange.unity";
        private static bool _hosted;

        static LR2AimGripAudit()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (SessionState.GetBool(KeyActive, false)) EditorApplication.update += WaitForPlay;
        }

        public static void RunBatch()
        {
            string tag = "batch", mode = "";
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-lr2AimGripTag") tag = args[i + 1];
                if (args[i] == "-lr2AimGripMode") mode = args[i + 1];
            }
            // modes can be combined with '+', e.g. -lr2AimGripMode clip+botjerk
            var modes = new HashSet<string>(mode.Split('+'));
            // The audit measures the values written in the scripts, not the ones Unity kept from an older import of a prefab.
            LR2PrefabRefresh.ReimportAll();
            // A batch run owns its editor: scene changes left by a rebuild are discarded (11-29: a rebuild marked the open scene
            // dirty, Begin refused to switch scenes and the editor sat idle with nothing running).
            string error = Begin(tag, true, true, modes.Contains("motion"), modes.Contains("strafe"), modes.Contains("adstime"), modes.Contains("clip"),
                                 modes.Contains("botjerk"), modes.Contains("pivot"), modes.Contains("handling"));
            if (error != null)
            {
                Debug.LogError($"[LR2AimGrip] audit not started: {error}");
                EditorApplication.Exit(2);
            }
        }

        /// <summary>
        /// Batch entry (visible editor, no -quit): rebuilds weapons and soldiers (no maps), then runs the audit like RunBatch.
        /// Used when a fix lives in the weapon or soldier builders (eye points, flinch strength).
        /// </summary>
        public static void RebuildCharactersThenRunBatch()
        {
            bool ok = true;
            ok &= RebuildStep("Weapons", LR2ContentBuilder.BuildWeapons);
            ok &= RebuildStep("Soldiers", LR2ContentBuilder.BuildSoldiers);
            ok &= RebuildStep("Military visual mirror", LR2MilitaryVisualBuilder.ApplyToSoldiers);
            AssetDatabase.SaveAssets();
            EditorUtility.ClearProgressBar();
            Debug.Log($"[LR2AimGrip] characters rebuilt: {(ok ? "SUCCESS" : "FAILED")}");
            if (!ok)
            {
                EditorApplication.Exit(1);
                return;
            }
            RunBatch();
        }

        /// <summary>
        /// Batch entry (visible editor, no -quit): rebuilds the sights of the weapon prefabs only (iron-sight meshes, rear sights,
        /// optics, reflex marks), then runs the audit like RunBatch. Used when a fix lives in LR2ScopeBuilder.
        /// </summary>
        /// <summary>
        /// B242/B237: rebuilds the effects (textures, materials, the muzzle flash prefab, the FX library), then runs the audit.
        /// With -lr2FxCheck the pivot mode also holds fire at the hip and in the sight with every gun and saves what is seen.
        /// </summary>
        public static void RebuildFxThenRunBatch()
        {
            bool ok = RebuildStep("Effects", LR2ContentBuilder.BuildFx);
            AssetDatabase.SaveAssets();
            EditorUtility.ClearProgressBar();
            Debug.Log($"[LR2AimGrip] effects rebuilt: {(ok ? "SUCCESS" : "FAILED")}");
            if (!ok)
            {
                EditorApplication.Exit(1);
                return;
            }
            RunBatch();
        }

        /// <summary>Effects and weapon sights rebuilt in one editor session, then the audit.</summary>
        public static void RebuildFxAndSightsThenRunBatch()
        {
            bool ok = true;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2FxTextures") >= 0)
                ok &= RebuildStep("Effect textures", () => LR2WeaponFxBuilder.EnsureTextures(true));
            ok &= RebuildStep("Effects", LR2ContentBuilder.BuildFx);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2BuildRifle") >= 0)
                ok &= RebuildStep("Marksman rifle", LR2ContentBuilder.BuildMarksmanRifle);
            ok &= RebuildStep("Weapon sights", LR2ScopeBuilder.UpgradePipScopesAndGrenades);
            ok &= RebuildStep("Muzzle points", LR2WeaponFxBuilder.SeatMuzzlesOnBore);
            ok &= RebuildStep("Reload cues, hip holds and recoil", LR2ContentBuilder.RefreshHandlingData);
            ok &= RebuildStep("Cartridge cases", LR2BrassCaseModel.BuildPrefabs);
            ok &= RebuildStep("Laser devices", LR2ContentBuilder.RefreshLaserDevices);
            ok &= RebuildStep("Wood and bakelite", LR2ContentBuilder.RefreshWoodMaterials);
            ok &= RebuildStep("Gun surfaces", LR2GunSurface.BakeAll);   // B264: after everything that changes a gun
            ok &= RebuildStep("HUD icons", LR2HudIconBuilder.BuildIcons);
            AssetDatabase.SaveAssets();
            EditorUtility.ClearProgressBar();
            Debug.Log($"[LR2AimGrip] effects and weapon sights rebuilt: {(ok ? "SUCCESS" : "FAILED")}");
            if (!ok)
            {
                EditorApplication.Exit(1);
                return;
            }
            RunBatch();
        }

        public static void RebuildSightsThenRunBatch()
        {
            bool ok = RebuildStep("Weapon sights", LR2ScopeBuilder.UpgradePipScopesAndGrenades);
            ok &= RebuildStep("Gun surfaces", LR2GunSurface.BakeAll);
            AssetDatabase.SaveAssets();
            EditorUtility.ClearProgressBar();
            Debug.Log($"[LR2AimGrip] weapon sights rebuilt: {(ok ? "SUCCESS" : "FAILED")}");
            if (!ok)
            {
                EditorApplication.Exit(1);
                return;
            }
            RunBatch();
        }

        private static bool RebuildStep(string label, Action step)
        {
            try
            {
                step();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[LR2AimGrip] rebuild step '{label}' failed: {e}");
                return false;
            }
        }

        /// <summary>
        /// Started by LR2AgentBridge in the developer's open editor. Returns an error text, or null when started.
        /// <paramref name="discardSceneChanges"/> lets an agent proceed when its own rebuild marked the open scene dirty.
        /// </summary>
        public static string RunFromBridge(string tag, bool discardSceneChanges = false, bool motion = false, bool strafe = false, bool adsTiming = false,
                                           bool clearance = false, bool botJerk = false, bool pivot = false) =>
            Begin(string.IsNullOrEmpty(tag) ? "editor" : tag, false, discardSceneChanges, motion, strafe, adsTiming, clearance, botJerk, pivot);

        private static string Begin(string tag, bool exitWhenDone, bool discardSceneChanges = false, bool motion = false, bool strafe = false, bool adsTiming = false,
                                    bool clearance = false, bool botJerk = false, bool pivot = false, bool handling = false)
        {
            SessionState.SetBool(KeyPivot, pivot);
            SessionState.SetBool(KeyHandling, handling);
            SessionState.SetBool(KeyMotion, motion);
            SessionState.SetBool(KeyStrafe, strafe);
            SessionState.SetBool(KeyAdsTiming, adsTiming);
            SessionState.SetBool(KeyClearance, clearance);
            SessionState.SetBool(KeyBotJerk, botJerk);
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "already in play mode";
            for (int i = 0; i < SceneManager.sceneCount && !discardSceneChanges; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    return $"scene '{SceneManager.GetSceneAt(i).name}' has unsaved changes; not switching scenes (add 'force' to discard)";

            SessionState.SetString(KeyPrevScene, SceneManager.GetActiveScene().path);
            SessionState.SetString(KeyTag, tag);
            SessionState.SetBool(KeyExit, exitWhenDone);
            SessionState.SetBool(KeyDone, false);
            SessionState.SetInt(KeyCode, 0);
            SessionState.SetBool(KeyActive, true);
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            EditorApplication.update -= WaitForPlay;
            EditorApplication.update += WaitForPlay;
            EditorApplication.isPlaying = true;
            return null;
        }

        private static void WaitForPlay()
        {
            if (_hosted || !EditorApplication.isPlaying) return;
            _hosted = true;
            EditorApplication.update -= WaitForPlay;
            // The project pauses play mode while Unity is not the focused window (runInBackground off). Keep this
            // audit running behind the developer's other windows. In the editor this writes the project's Player setting,
            // so the value from before the audit is kept and restored when play mode ends.
            if (!SessionState.GetBool(KeyRunInBgSaved, false))
            {
                SessionState.SetBool(KeyRunInBgSaved, true);
                SessionState.SetBool(KeyRunInBgWas, Application.runInBackground);
            }
            Application.runInBackground = true;
            var host = new GameObject("LR2AimGripAudit");
            UnityEngine.Object.DontDestroyOnLoad(host);
            var runner = host.AddComponent<Runner>();
            runner.Tag = SessionState.GetString(KeyTag, "run");
            runner.MotionOnly = SessionState.GetBool(KeyMotion, false);
            runner.StrafeOnly = SessionState.GetBool(KeyStrafe, false);
            runner.AdsTimingOnly = SessionState.GetBool(KeyAdsTiming, false);
            runner.ClearanceOnly = SessionState.GetBool(KeyClearance, false);
            runner.BotJerkOnly = SessionState.GetBool(KeyBotJerk, false);
            runner.PivotOnly = SessionState.GetBool(KeyPivot, false);
            runner.HandlingOnly = SessionState.GetBool(KeyHandling, false);
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(KeyActive, false)) return;
            SessionState.SetBool(KeyActive, false);
            // Application.runInBackground IS the Player setting in the editor: restoring "from PlayerSettings" was a no-op and
            // left Run In Background on in ProjectSettings (11-29). Restore the value saved before the audit.
            if (SessionState.GetBool(KeyRunInBgSaved, false))
            {
                Application.runInBackground = SessionState.GetBool(KeyRunInBgWas, false);
                SessionState.EraseBool(KeyRunInBgSaved);
            }
            bool done = SessionState.GetBool(KeyDone, false);
            int code = SessionState.GetInt(KeyCode, 0);
            if (SessionState.GetBool(KeyExit, false))
            {
                EditorApplication.delayCall += () => EditorApplication.Exit(done ? code : 3);
                return;
            }
            string prev = SessionState.GetString(KeyPrevScene, "");
            if (!string.IsNullOrEmpty(prev) && File.Exists(prev)) EditorSceneManager.OpenScene(prev, OpenSceneMode.Single);
            LR2BuildPipeline.EnsureMainMenuPlayModeStart();
            File.AppendAllText(LR2AgentBridge.ResultPath,
                $"[{DateTime.Now:HH:mm:ss}] aim-audit {(done ? "finished" : "stopped early")} (Logs/LR2_AimGrip/{SessionState.GetString(KeyTag, "")})\n");
        }

        /// <summary>One measured frame.</summary>
        private struct Snap
        {
            public bool valid;
            public Vector3 eyeMm;            // active aim point in camera space (mm): where Kinemation put the eye
            public Vector2 sightPx;          // sight line at 25 m, pixels from screen centre (1080p scale, +x right, +y up)
            public Vector2 bulletPx;         // bullet ray at 25 m
            public float sightBulletPx;      // distance between the two
            public float bulletAngleDeg;     // bullet direction vs camera forward
            public float fovV;
            public Vector3 rHand, lHand;     // robot hands in gun space (m)
            public Quaternion rHandRot, lHandRot;
            public Vector3 vrHand, vlHand;   // visible (mirrored) hands in gun space (m)
            public Quaternion vrHandRot, vlHandRot;
            public float rIkGap, lIkGap;     // robot hand to its Kinemation IK target (m)
            public float fingerGapMax;       // largest visible-vs-robot finger joint distance (m)
            public string fingerGapBone;
            public float thumbLPx, thumbRPx; // visible thumb tip distance from screen centre (px)
            public bool thumbLFront, thumbRFront; // thumb tip nearer to the camera than the aim point + 0.5 m
            public bool lockApplied;
            public float lockWeight;
            public string segmentAngles;     // visible vs robot direction (deg) per left thumb / index segment
        }

        // After CameraShake (10000). CameraShake adds its offset only while the view camera renders, so samples here are
        // the player's frame without shot shake (none of these tests apply trauma).
        [DefaultExecutionOrder(20000)]
        private sealed partial class Runner : MonoBehaviour
        {
            public string Tag;
            public bool MotionOnly, StrafeOnly, AdsTimingOnly, ClearanceOnly, BotJerkOnly, PivotOnly, HandlingOnly;
            private const float RangeM = 25f;
            private static readonly string[] Prefabs =
            {
                "Assets/LR2/Prefabs/Weapons/LR2_Mk18.prefab",
                "Assets/LR2/Prefabs/Weapons/LR2_AK12.prefab",
                "Assets/LR2/Prefabs/Weapons/LR2_AK74N.prefab",
                "Assets/LR2/Prefabs/Weapons/LR2_FAL.prefab",
                "Assets/LR2/Prefabs/Weapons/LR2_Mk23.prefab",
                "Assets/LR2/Prefabs/Weapons/LR2_SVD.prefab",
            };
            private static readonly HumanBodyBones[] FingerJoints =
            {
                HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal, HumanBodyBones.LeftIndexDistal,
                HumanBodyBones.LeftMiddleDistal, HumanBodyBones.LeftRingDistal, HumanBodyBones.LeftLittleDistal,
                HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal, HumanBodyBones.RightIndexDistal,
                HumanBodyBones.RightMiddleDistal, HumanBodyBones.RightRingDistal, HumanBodyBones.RightLittleDistal,
            };

            private readonly StringBuilder _report = new StringBuilder();
            private readonly StringBuilder _csv = new StringBuilder();
            private string _outDir;
            private SoldierInput _cmd;
            private Action _atLateUpdate;
            private int _errors, _shots;
            private SoldierController _player;
            private Animator _anim;
            private GenericBoneMirror _mirror;
            private Transform _ikR, _ikL;

            private sealed class Driver : ISoldierInputSource
            {
                public Runner owner;
                public void GetInput(SoldierController s, ref SoldierInput input) => input = owner._cmd;
            }

            private sealed class Idle : ISoldierInputSource
            {
                public void GetInput(SoldierController s, ref SoldierInput input) => input.ClearAll();
            }

            private void OnLog(string msg, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    _errors++;
                    if (_errors <= 20) _report.AppendLine($"  [log {type}] {msg}");
                }
            }

            private void LateUpdate()
            {
                var action = _atLateUpdate;
                _atLateUpdate = null;
                action?.Invoke();
                if (_sampling) SampleStability();
                if (_respawnTraceFrames > 0) SampleRespawnTrace();
                if (_strafeSampling) SampleStrafe();
                if (_adsSampling) SampleAds();
                if (_clipSampling) SampleClearance();
                if (_jerkSampling) SampleBotJerk();
                if (_pivotSampling) SamplePivot(false);
                if (_reloadSampling) SampleReload();
                if (_placeSideCam != null && _sideCam != null) _placeSideCam(_sideCam.transform);
            }

            /// <summary>Runs <paramref name="action"/> at the end of this frame's LateUpdate chain and waits for it.</summary>
            private IEnumerator AtFrameEnd(Action action)
            {
                _atLateUpdate = action;
                while (_atLateUpdate != null) yield return null;
            }

            private IEnumerator Wait(float seconds)
            {
                float end = Time.time + seconds;
                while (Time.time < end) yield return null;
            }

            private void Line(string s)
            {
                _report.AppendLine(s);
                Debug.Log("[LR2AimGrip] " + s);
            }

            private IEnumerator Start()
            {
                _outDir = Path.Combine("Logs", "LR2_AimGrip", Tag);
                Directory.CreateDirectory(_outDir);
                Application.logMessageReceived += OnLog;
                Line($"=== LR2 aim + grip audit '{Tag}' {DateTime.Now:yyyy-MM-dd HH:mm} ===");
                _csv.AppendLine("gun,sight,pass,eye_x_mm,eye_y_mm,eye_z_mm,sight_px_x,sight_px_y,bullet_px_x,bullet_px_y,sight_bullet_px,bullet_deg," +
                                "slip_r_mm,slip_l_mm,slip_r_deg,slip_l_deg,vis_slip_r_mm,vis_slip_l_mm,ik_gap_r_mm,ik_gap_l_mm,finger_gap_mm,finger_gap_bone," +
                                "thumb_l_px,thumb_r_px,thumb_l_front,thumb_r_front,lock,lock_w,fov_v");

                float until = Time.realtimeSinceStartup + 25f;
                while (_player == null && Time.realtimeSinceStartup < until)
                {
                    var lp = Combatant.FindLocalPlayer();
                    if (lp != null) _player = lp.GetComponent<SoldierController>();
                    yield return null;
                }
                if (_player == null)
                {
                    Line("FAIL: no local player");
                    Finish(1);
                    yield break;
                }
                while (MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Countdown && Time.realtimeSinceStartup < until + 20f)
                {
                    if (PivotOnly) SampleCountdown(MatchManager.Instance.CountdownRemaining);
                    yield return null;
                }

                foreach (var bot in FindObjectsByType<BotController>())
                {
                    var s = bot.GetComponent<SoldierController>();
                    bot.enabled = false;
                    if (s != null) s.InputSource = new Idle();
                }
                if (PivotOnly && _cd.Count > 0)
                {
                    // the countdown pose has to be over when the match begins: keep measuring for 1.5 s
                    float go = Time.time;
                    while (Time.time - go < 1.5f)
                    {
                        SampleCountdown(go - Time.time);
                        yield return null;
                    }
                }

                _anim = _player.GetComponent<Animator>();
                _mirror = _player.GetComponent<GenericBoneMirror>();
                var rig = _player.GetComponentInChildren<KRigComponent>();
                if (rig != null)
                {
                    _ikR = rig.GetRigTransform("IK RightHand");
                    _ikL = rig.GetRigTransform("IK LeftHand");
                }
                bool visualOn = _mirror != null && _mirror.VisualRoot != null && _mirror.VisualRoot.activeInHierarchy;
                Line($"player={_player.name} mirror={(visualOn ? "visible" : "off")} ikTargets={(_ikR != null && _ikL != null)} cam={DescribeCamera()}");

                _player.InputSource = new Driver { owner = this };
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = _player.Yaw, aimPitch = 0f };
                yield return Wait(0.3f);

                var itemsField = typeof(SoldierController).GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic);
                var equip = typeof(SoldierController).GetMethod("EquipImmediate", BindingFlags.Instance | BindingFlags.NonPublic);
                var items = itemsField != null ? itemsField.GetValue(_player) as List<LR2Item> : null;
                if (items == null || equip == null || _player.ActiveItem == null)
                {
                    Line("FAIL: cannot reach the soldier's item list");
                    Finish(1);
                    yield break;
                }
                Transform weaponBone = _player.ActiveItem.transform.parent;
                Line($"weapon parent bone = {weaponBone.name}");

                // the match clock runs out after six minutes, in the middle of a run with five guns (b233_pivot5)
                var clock = typeof(MatchManager).GetProperty("TimeRemaining", BindingFlags.Instance | BindingFlags.Public);
                if (clock != null && MatchManager.Instance != null) clock.GetSetMethod(true)?.Invoke(MatchManager.Instance, new object[] { 3600f });

                if (HandlingOnly)
                {
                    yield return HandlingCheck(items, equip, weaponBone);
                    Line($"Runtime errors during audit: {_errors}");
                    Finish(_handlingFailures > 0 ? 1 : 0);
                    yield break;
                }

                if (ClearanceOnly || BotJerkOnly)
                {
                    if (ClearanceOnly) yield return ClearanceCheck(items, equip, weaponBone);
                    if (BotJerkOnly) yield return BotJerkCheck();
                    Line($"Runtime errors during audit: {_errors}");
                    Finish(_clipCutPhases > 0 ? 1 : 0);
                    yield break;
                }

                if (PivotOnly)
                {
                    yield return PivotCheck(items, equip, weaponBone);
                    Line($"Runtime errors during audit: {_errors}");
                    Finish(_pivotFailures > 0 ? 1 : 0);
                    yield break;
                }

                if (StrafeOnly)
                {
                    yield return StrafeFireCheck();
                    Line($"Runtime errors during audit: {_errors}");
                    Finish(0);
                    yield break;
                }

                if (AdsTimingOnly)
                {
                    yield return AdsTimingCheck(items, equip, weaponBone);
                    Line($"ADS reversal jumps: {_motionFailures}");
                    Line($"Runtime errors during audit: {_errors}");
                    Finish(_motionFailures > 0 ? 1 : 0);
                    yield break;
                }

                if (MotionOnly)
                {
                    yield return MotionCheck();
                    Line($"Runtime errors during audit: {_errors}");
                    Finish(_motionFailures > 0 ? 1 : 0);
                    yield break;
                }

                foreach (string path in Prefabs)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) { Line($"missing {path}"); continue; }
                    var go = Instantiate(prefab, weaponBone, false);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.SetActive(false);
                    var gun = go.GetComponent<LR2Firearm>();
                    if (gun == null) { Destroy(go); continue; }
                    items.Insert(0, gun);
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(0.9f);
                    yield return AuditGun(gun, Path.GetFileNameWithoutExtension(path).Replace("LR2_", ""));
                    items.RemoveAt(0);
                    Destroy(go);
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(0.3f);
                }

                yield return DriftCheck();

                Line($"Runtime errors during audit: {_errors}");
                Finish(0);
            }

            // ------------------------------------------------------------------ motion / stance stability
            private sealed class PhaseStats
            {
                public string name;
                public int frames, nan;
                public float muzzleAim, ikGapR, ikGapL, wristErr, gunRotStep, gunPosStep, camRollStep;
                public float sightDepthMin = float.MaxValue; // mm in front of the camera while aiming (< 0: the sight came behind the eye)
                public float stepAt, aimAt;                  // seconds into the phase of the biggest gun step / gun-vs-aim angle
                public string stepState, aimState;
                public int popDetails;
                public float stepSeverity;                   // biggest step against the pop thresholds (1 = 12 deg or 4 cm per 10 ms)
            }

            private float _phaseStart, _respawnedAt = -100f;
            private int _eyeDetails;
            private Transform _lastAimPoint;
            private float _aimPointChangedAt;

            private string SoldierState() =>
                $"aim={_player.AimBlend:0.00} sprint={_player.IsSprinting} prone={_player.IsProning} reload={(_player.ActiveFirearm != null && _player.ActiveFirearm.IsReloading)} " +
                $"switch={_player.IsSwitchingWeapon} fbw={_player.FullBodyWeightEffective:0.00}";

            private readonly List<PhaseStats> _phases = new List<PhaseStats>();
            private PhaseStats _current;
            private bool _sampling, _haveLast;
            private Vector3 _lastGunPos;
            private Quaternion _lastGunRot;
            private float _lastCamRoll, _yaw, _lastSampleTime;
            private int _motionFailures;

            // Phases where the gun legitimately leaves the aim line or the hands leave it (sprint carry, reload, prone, slide).
            private static bool GunMayLeaveAim(string phase) =>
                phase.StartsWith("sprint") || phase.StartsWith("reload") || phase.StartsWith("prone") || phase.StartsWith("slide");

            private void SampleStability()
            {
                if (_current == null || _player == null || _player.IsDead) { _haveLast = false; return; }
                var item = _player.ActiveItem;
                var cam = _player.ViewCamera != null ? _player.ViewCamera.transform : null;
                if (item == null || cam == null) return;
                var s = _current;
                s.frames++;
                Vector3 gunPos = cam.InverseTransformPoint(item.transform.position);
                Quaternion gunRot = Quaternion.Inverse(cam.rotation) * item.transform.rotation;
                float camRoll = cam.eulerAngles.z;
                if (float.IsNaN(gunPos.x) || float.IsNaN(gunRot.x) || float.IsNaN(camRoll)) { s.nan++; return; }
                float muzzleAim = Vector3.Angle(item.transform.forward, _player.AimDirection);
                if (muzzleAim > s.muzzleAim) { s.muzzleAim = muzzleAim; s.aimAt = Time.time - _phaseStart; s.aimState = SoldierState(); }
                var ap = _player.ActiveFirearm != null ? _player.ActiveFirearm.ActiveAimPointTransform : null;
                if (ap != _lastAimPoint) { _lastAimPoint = ap; _aimPointChangedAt = Time.time; }
                if (ap != null && _player.AimBlend > 0.5f && Time.time - _aimPointChangedAt > 0.6f)
                {
                    float depth = cam.InverseTransformPoint(ap.position).z * 1000f;
                    s.sightDepthMin = Mathf.Min(s.sightDepthMin, depth);
                    if (depth < -20f && _eyeDetails < 6)
                    {
                        _eyeDetails++;
                        var gun = _player.ActiveFirearm;
                        Line($"      INTO-EYE {s.name} +{Time.time - _phaseStart:0.00}s depth={depth:0.0}mm aimPoint={ap.name} (parent {ap.parent.name}) " +
                             $"apLocalToGun={item.transform.InverseTransformPoint(ap.position).ToString("F3")} ammo={(gun != null ? gun.AmmoInMagazine : -1)} " +
                             $"camLocal={cam.localPosition.ToString("F3")} | {SoldierState()}");
                    }
                }
                var rh = LR2Bones.Get(_anim, HumanBodyBones.RightHand);
                var lh = LR2Bones.Get(_anim, HumanBodyBones.LeftHand);
                // With FullBodyWeight up the body animation drives the arms (sprint carry, prone crawl: the crawl clip plants the
                // left hand on the ground), so the IK targets do not apply.
                bool armsUnderIk = _player.FullBodyWeightEffective < 0.5f;
                if (armsUnderIk && rh != null && _ikR != null) s.ikGapR = Mathf.Max(s.ikGapR, Vector3.Distance(rh.position, _ikR.position) * 1000f);
                if (armsUnderIk && lh != null && _ikL != null) s.ikGapL = Mathf.Max(s.ikGapL, Vector3.Distance(lh.position, _ikL.position) * 1000f);
                if (_mirror != null) s.wristErr = Mathf.Max(s.wristErr, Mathf.Max(_mirror.HandErrorLeft, _mirror.HandErrorRight) * 1000f);
                if (_haveLast)
                {
                    // a step measured over a long frame (a screenshot hitch) is scaled to a 10 ms frame
                    float frameScale = Mathf.Min(1f, 0.010f / Mathf.Max(0.0001f, Time.time - _lastSampleTime));
                    float frameDt = Time.time - _lastSampleTime;
                    float rotStep = Quaternion.Angle(_lastGunRot, gunRot) * frameScale;
                    float posStepCm = (gunPos - _lastGunPos).magnitude * 100f * frameScale;
                    float severity = Mathf.Max(rotStep / 12f, posStepCm / 4f);
                    if (severity > s.stepSeverity) { s.stepSeverity = severity; s.stepAt = Time.time - _phaseStart; s.stepState = SoldierState(); }
                    if ((rotStep > 12f || posStepCm > 4f) && s.popDetails < 3)
                    {
                        s.popDetails++;
                        var clips = _anim != null ? _anim.GetCurrentAnimatorClipInfo(0) : null;
                        var st = _anim != null ? _anim.GetCurrentAnimatorStateInfo(0) : default;
                        var ikWeapon = item.transform.parent;
                        Line($"      POP {s.name} +{Time.time - _phaseStart:0.00}s ({Time.time - _respawnedAt:0.00}s after respawn): step {rotStep:0.0}deg " +
                             $"{posStepCm:0.0}cm per 10 ms (frame {frameDt * 1000f:0} ms) | clip={(clips != null && clips.Length > 0 ? clips[0].clip.name : "-")} t={st.normalizedTime:0.00} " +
                             $"inTransition={(_anim != null && _anim.IsInTransition(0))} | ikWeaponLocal={(ikWeapon != null ? ikWeapon.localPosition.ToString("F3") : "-")} " +
                             $"itemLocal={item.transform.localPosition.ToString("F3")} | {SoldierState()}");
                    }
                    s.gunRotStep = Mathf.Max(s.gunRotStep, rotStep);
                    s.gunPosStep = Mathf.Max(s.gunPosStep, posStepCm);
                    s.camRollStep = Mathf.Max(s.camRollStep, Mathf.Abs(Mathf.DeltaAngle(_lastCamRoll, camRoll)));
                }
                _lastGunPos = gunPos;
                _lastGunRot = gunRot;
                _lastCamRoll = camRoll;
                _lastSampleTime = Time.time;
                _haveLast = true;
            }

            private SoldierInput Cmd(Vector2 move = default, bool aim = false, bool sprint = false, bool fire = false, float lean = 0f)
            {
                var c = SoldierInput.Empty;
                c.absoluteLook = true;
                c.aimYaw = _yaw;
                c.aimPitch = 0f;
                c.move = move;
                c.aim = aim;
                c.sprint = sprint;
                c.fire = fire;
                c.lean = lean;
                return c;
            }

            /// <summary>Holds <paramref name="cmd"/> for <paramref name="seconds"/> while every frame is measured under <paramref name="name"/>.</summary>
            private IEnumerator Phase(string name, float seconds, SoldierInput cmd, float yawSweep = 0f)
            {
                _current = new PhaseStats { name = name };
                _phases.Add(_current);
                // _haveLast is kept: the step across the phase boundary (a toggle pressed between phases, a sight changed just
                // before one) is measured as this phase's first step. Death and respawn still reset it (SampleStability).
                _cmd = cmd;
                _phaseStart = Time.time;
                float start = Time.time, yaw0 = cmd.aimYaw;
                while (Time.time - start < seconds)
                {
                    if (yawSweep != 0f) _cmd.aimYaw = yaw0 + yawSweep * Mathf.Clamp01((Time.time - start) / seconds);
                    yield return null;
                }
                if (yawSweep != 0f) _yaw = yaw0 + yawSweep;
            }

            /// <summary>A one-frame key press (crouch, prone, jump, slide, reload are toggles or one-shots).</summary>
            private IEnumerator Press(Func<SoldierInput, SoldierInput> press)
            {
                var held = _cmd;
                _cmd = press(held);
                yield return null;
                _cmd = held;
            }

            private IEnumerator Snapshot(string shotName)
            {
                yield return AtFrameEnd(() =>
                {
                    Capture(_player.ViewCamera, "motion_" + shotName + "_fp", null);
                    CaptureBody("motion_" + shotName + "_side");
                });
            }

            /// <summary>Third-person view of the whole soldier from its left, for stance and death poses.</summary>
            private void CaptureBody(string shotName)
            {
                var go = new GameObject("LR2AimGrip_BodyCam");
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = 50f;
                cam.nearClipPlane = 0.05f;
                cam.enabled = false;
                Vector3 centre = _player.transform.position + Vector3.up * 0.8f;
                go.transform.position = centre - _player.transform.right * 3.2f + Vector3.up * 0.6f;
                go.transform.rotation = Quaternion.LookRotation(centre - go.transform.position, Vector3.up);
                var tex = Render(cam, 960, 540);
                if (tex != null)
                {
                    File.WriteAllBytes(Path.Combine(_outDir, shotName + ".png"), tex.EncodeToPNG());
                    Destroy(tex);
                    _shots++;
                }
                Destroy(go);
            }

            private void HipPose(out Vector3 pos, out Quaternion rot)
            {
                var cam = _player.ViewCamera.transform;
                var item = _player.ActiveItem.transform;
                pos = cam.InverseTransformPoint(item.position);
                rot = Quaternion.Inverse(cam.rotation) * item.rotation;
            }

            private IEnumerator DieAndRespawn(string name, Vector3 basePos, Quaternion baseRot)
            {
                _current = null;
                var fatal = new DamageInfo { amount = 5000f, type = DamageType.Suicide, point = _player.transform.position };
                _player.Health.ApplyDamage(ref fatal);
                yield return Wait(0.6f);
                yield return AtFrameEnd(() => CaptureBody($"motion_{name}_dead_side"));
                // Let the match respawn the player as it would in play (respawn delay + killcam). Respawning by hand here
                // made the match's own scheduled respawn fire again ~1.7 s later and reset the Animator a second time.
                float giveUp = Time.time + 12f;
                while (_player.IsDead && Time.time < giveUp) yield return null;
                if (_player.IsDead) _player.Respawn(_player.transform.position, _yaw);
                _respawnedAt = Time.time;
                _yaw = _player.Yaw;
                yield return Phase($"respawn_after_{name}", 1.4f, Cmd());
                Vector3 pos = default;
                Quaternion rot = default;
                yield return AtFrameEnd(() =>
                {
                    HipPose(out pos, out rot);
                    Capture(_player.ViewCamera, $"motion_respawn_after_{name}_fp", null);
                });
                float dPos = (pos - basePos).magnitude * 100f, dRot = Quaternion.Angle(rot, baseRot);
                bool leak = dPos > 2f || dRot > 3f;
                if (leak) _motionFailures++;
                Line($"  respawn after {name}: hip gun pose vs first life {dPos:0.00} cm / {dRot:0.00} deg {(leak ? "LEAK" : "ok")} " +
                     $"(aimBlend {_player.AimBlend:0.00}, sprinting {_player.IsSprinting}, prone {_player.IsProning})");
            }

            // ------------------------------------------------------------------ strafing and tracers (11-26)
            private bool _strafeSampling;
            private float _tracerLagMax, _originLagMax, _sightOffMaxPx, _bulletVsSightMaxPx;
            private int _tracerSamples, _lastAmmoSeen = -1;
            private float _lastShotSeen = -10f;

            /// <summary>
            /// Fires while strafing. Per frame: how far each live tracer's tail sits off the line from the gun's current muzzle
            /// to the tracer's head (a trailing streak), and how far the shot origin is from where the camera is drawn.
            /// </summary>
            private IEnumerator StrafeFireCheck()
            {
                Line("--- strafe fire (tracer tail off the current muzzle line; shot origin vs rendered camera) ---");
                _yaw = MostOpenYaw() + 90f; // strafing then runs along the open direction
                var passes = new[] { ("hip_left", false, -1f, true), ("hip_right", false, 1f, true), ("ads_left", true, -1f, true), ("ads_right", true, 1f, true),
                                     ("ads_left_nofire", true, -1f, false), ("ads_right_nofire", true, 1f, false) };
                foreach (var (label, aim, side, fire) in passes)
                {
                    if (_player.ActiveFirearm != null) _player.ActiveFirearm.RefillAmmo();
                    yield return Phase("settle_" + label, 0.5f, Cmd(aim: aim));
                    _tracerLagMax = _originLagMax = _sightOffMaxPx = _bulletVsSightMaxPx = 0f;
                    _tracerSamples = 0;
                    _strafeSampling = true;
                    yield return Phase("strafe_fire_" + label, 1.4f, Cmd(new Vector2(side, 0f), aim: aim, fire: fire));
                    _strafeSampling = false;
                    if (label == "ads_left") yield return Snapshot("strafe_fire_ads");
                    Line($"  {label,-10} speed={_player.Movement.Velocity.magnitude:0.0} m/s  tracer tail off muzzle line: max {_tracerLagMax:0.0} cm over {_tracerSamples} samples  " +
                         $"shot origin vs rendered camera: max {_originLagMax:0.0} cm  sight off screen centre (ADS): max {_sightOffMaxPx:0.0} px  bullet vs sight between shots (ADS): max {_bulletVsSightMaxPx:0.0} px");
                }
            }

            private void SampleStrafe()
            {
                var gun = _player.ActiveFirearm;
                var cam = _player.ViewCamera;
                if (gun == null || cam == null) return;
                Vector3 muzzle = gun.Muzzle.position;
                _originLagMax = Mathf.Max(_originLagMax, Vector3.Distance(_player.AimOrigin, cam.transform.position) * 100f);
                if (gun.AmmoInMagazine != _lastAmmoSeen) { _lastAmmoSeen = gun.AmmoInMagazine; _lastShotSeen = Time.time; }
                var ap = gun.ActiveAimPointTransform;
                if (ap != null && _player.AimBlend > 0.95f)
                {
                    Vector2 sightPx = ToPx(cam, ap.position + ap.forward * RangeM);
                    _sightOffMaxPx = Mathf.Max(_sightOffMaxPx, sightPx.magnitude); // reticle vs screen centre
                    // reticle vs where the bullet goes; the recoil kick is in the reticle but deliberately not in the bullet,
                    // so this only counts frames without a fresh shot
                    if (Time.time - _lastShotSeen > 0.12f)
                        _bulletVsSightMaxPx = Mathf.Max(_bulletVsSightMaxPx, (ToPx(cam, _player.AimOrigin + _player.AimDirection * RangeM) - sightPx).magnitude);
                }
                foreach (var t in FindObjectsByType<LR2.FX.Tracer>())
                {
                    var lr = t.GetComponent<LineRenderer>();
                    if (lr == null || !lr.enabled || lr.positionCount < 2) continue;
                    Vector3 head = lr.GetPosition(0), tail = lr.GetPosition(1);
                    Vector3 axis = head - muzzle;
                    if (axis.sqrMagnitude < 0.01f) continue;
                    Vector3 rel = tail - muzzle;
                    float off = (rel - Vector3.Project(rel, axis.normalized)).magnitude * 100f;
                    _tracerLagMax = Mathf.Max(_tracerLagMax, off);
                    _tracerSamples++;
                }
            }

            // ------------------------------------------------------------------ sight pivot (B233, 12-15)
            // While aiming, the centre of the active sight has to stay at the centre of the screen and the rest of the gun moves
            // around it. Measured on the frame as it is drawn: the sampler runs in beginCameraRendering after CameraShake has
            // turned the camera, so the per-shot shake, the landing jolt and the bodycam offsets are all in the numbers.
            private sealed class PivotStats
            {
                public string gun, sight, variant, phase;
                public int frames, lateFrames, notAds, hitFrames; // hitFrames: left out, within 0.8 s of a hit on the player (the flinch is meant to move the view)
                public float pxMax, pxSumSq, pxMaxAt;      // sight centre from screen centre on the drawn frame (px at 1080p)
                public float latePxMax;                    // the same at the end of LateUpdate, before the render-time camera effects
                public float lineDegMax, rollDegMax;       // how far the gun turns about the sight: aim axis vs view axis, roll about it
                public float gripMmMax;                    // travel of the grip (weapon origin) in the view from its ADS rest pose
                public float rearPxMax;                    // iron sights: the rear sight from the screen centre (the two sights coming apart)
                public float swingDegMax, twistDegMax;     // what the layers after ADS added: swing of the aim axis, roll about it
                public float corrMmMax;                    // size of the pivot correction
                public float depthMin = float.MaxValue, depthMax = float.MinValue; // sight centre depth in the view (mm)
            }

            private const float PivotLimitPx = 4f;
            private bool _pivotSampling, _pivotHooked, _pivotJumpOnly;
            private int _pivotRenderFrame = -10, _pivotDrawnSamples, _pivotLateSamples;
            private PivotStats _pivot;
            private readonly List<PivotStats> _pivotPhases = new List<PivotStats>();
            private readonly StringBuilder _pivotTrace = new StringBuilder();
            private string _pvGun, _pvSight, _pvVariant;
            private Vector3 _pivotRestGrip;
            private float _pivotSightDepth, _pivotRearDepth; // m along the aim axis from the eye point: the sight centre that is measured; iron rear sight
            private Vector2 _pivotLatePx;
            private float _pivotPhaseStart;
            private int _pivotLastFrame = -1, _pivotFailures, _pivotLastAmmo = -1, _pivotHits;
            private float _pivotHitAt = -10f;
            private Vector2 _pivotLastPx;
            private string[] _pivotGuns; // -lr2PivotGuns Mk18,Mk23: only these guns (a short run while tuning)

            private void OnPivotHit(HitEvent e)
            {
                if (_player == null || e.victim != _player.Combatant || e.damage <= 0f) return;
                _pivotHitAt = Time.time;
                _pivotHits++;
                if (_pivotHits <= 6)
                    Line($"      hit on the player: {e.damage:0} damage ({e.type}) from {(e.attacker != null ? e.attacker.name : "nobody")} during " +
                         $"{(_pivot != null ? _pivot.gun + " " + _pivot.sight + " " + _pivot.variant + " " + _pivot.phase : "a pause")}; 0.8 s left out");
            }

            /// <summary>The frame as the Game view drew it, with the screen centre (cyan) and the measured sight centre (yellow) marked.</summary>
            private IEnumerator PivotShot(string shotName)
            {
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex == null) yield break;
                int w = tex.width, h = tex.height;
                float k = h / 1080f;
                // The middle of the frame without the marks, to judge the sight picture itself (the size and edge of a red dot)
                int cw = Mathf.Min(360, w), chh = Mathf.Min(360, h);
                var centre = new Texture2D(cw, chh, TextureFormat.RGB24, false);
                centre.SetPixels(tex.GetPixels((w - cw) / 2, (h - chh) / 2, cw, chh));
                centre.Apply();
                File.WriteAllBytes(Path.Combine(_outDir, shotName + "_centre.png"), centre.EncodeToPNG());
                Destroy(centre);
                Cross(tex, w / 2, h / 2, 10, 22, new Color(0f, 1f, 0.9f));
                Cross(tex, Mathf.RoundToInt(w / 2 + _pivotLastPx.x * k), Mathf.RoundToInt(h / 2 + _pivotLastPx.y * k), 0, 6, new Color(1f, 0.9f, 0f));
                tex.Apply();
                File.WriteAllBytes(Path.Combine(_outDir, shotName + ".png"), tex.EncodeToPNG());
                Destroy(tex);
                _shots++;
            }

            private void OnPivotCamera(ScriptableRenderContext ctx, Camera cam)
            {
                if (_player == null || cam != _player.ViewCamera) return;
                _pivotRenderFrame = Time.frameCount;
                if (_pivotSampling && Time.frameCount != _pivotLastFrame)
                {
                    _pivotLastFrame = Time.frameCount;
                    _pivotDrawnSamples++;
                    SamplePivot(true);
                }
                if (_jumpSampling && Time.frameCount != _jumpLastFrame)
                {
                    _jumpLastFrame = Time.frameCount;
                    SampleJump();
                }
                if (_laser != null && Time.frameCount != _laserLastFrame)
                {
                    _laserLastFrame = Time.frameCount;
                    SampleLaser();
                }
            }

            /// <summary><paramref name="drawn"/>: called while the view camera starts rendering (true) or from LateUpdate (false).</summary>
            private void SamplePivot(bool drawn)
            {
                var s = _pivot;
                var gun = _player != null ? _player.ActiveFirearm : null;
                var cam = _player != null ? _player.ViewCamera : null;
                var ap = gun != null ? gun.ActiveAimPointTransform : null;
                if (s == null || cam == null || ap == null || _pivotSightDepth <= 0f) return;
                // the sight centre the player looks at: reticle or lens centre, or the front sight post found on the mesh
                Vector3 pivot = ap.position + ap.forward * _pivotSightDepth;
                var ct = cam.transform;
                Vector3 c = ct.InverseTransformPoint(pivot);
                if (c.z <= 0.001f) return;
                float k = 540f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                Vector2 px = new Vector2(c.x, c.y) / c.z * k;
                float rearPx = 0f;
                if (_pivotRearDepth > 0f)
                {
                    Vector3 rc = ct.InverseTransformPoint(ap.position + ap.forward * _pivotRearDepth);
                    if (rc.z > 0.001f) rearPx = (new Vector2(rc.x, rc.y) / rc.z * k).magnitude;
                }
                float ads = gun.AdsEased;
                if (!drawn)
                {
                    _pivotLatePx = px;
                    if (ads >= 0.98f)
                    {
                        s.lateFrames++;
                        s.latePxMax = Mathf.Max(s.latePxMax, px.magnitude);
                    }
                    // the drawn frame is measured by OnPivotCamera; LateUpdate only stands in while the view is not drawn
                    if (_pivotRenderFrame >= Time.frameCount - 1) return;
                    _pivotLateSamples++;
                }
                if (ads < 0.98f) { s.notAds++; return; }
                if (Time.time - _pivotHitAt < 0.8f) { s.hitFrames++; return; }
                _pivotLastPx = px;

                float lineDeg = Vector3.Angle(ap.forward, ct.forward);
                Vector3 upInView = Vector3.ProjectOnPlane(ap.up, ct.forward);
                float roll = upInView.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(ct.up, upInView, ct.forward) : 0f;
                Vector3 grip = ct.InverseTransformPoint(gun.transform.position);
                Vector3 gripMm = (grip - _pivotRestGrip) * 1000f;
                var link = gun.SightPivot;
                float corrMm = link != null ? link.lastCorrection.magnitude * 1000f : 0f;
                float weight = link != null ? link.lastWeight : 0f;
                bool shot = _pivotLastAmmo >= 0 && gun.AmmoInMagazine < _pivotLastAmmo;
                _pivotLastAmmo = gun.AmmoInMagazine;

                s.frames++;
                float mag = px.magnitude;
                if (mag > s.pxMax) { s.pxMax = mag; s.pxMaxAt = Time.time - _pivotPhaseStart; }
                s.pxSumSq += mag * mag;
                s.lineDegMax = Mathf.Max(s.lineDegMax, lineDeg);
                s.rollDegMax = Mathf.Max(s.rollDegMax, Mathf.Abs(roll));
                s.gripMmMax = Mathf.Max(s.gripMmMax, gripMm.magnitude);
                s.rearPxMax = Mathf.Max(s.rearPxMax, rearPx);
                if (link != null && weight > 0f)
                {
                    s.swingDegMax = Mathf.Max(s.swingDegMax, link.lastSwingDeg);
                    s.twistDegMax = Mathf.Max(s.twistDegMax, link.lastTwistDeg);
                }
                s.corrMmMax = Mathf.Max(s.corrMmMax, corrMm);
                s.depthMin = Mathf.Min(s.depthMin, c.z * 1000f);
                s.depthMax = Mathf.Max(s.depthMax, c.z * 1000f);

                var ci = CultureInfo.InvariantCulture;
                _pivotTrace.Append(s.gun).Append(',').Append(s.sight).Append(',').Append(s.variant).Append(',').Append(s.phase).Append(',')
                    .Append(((Time.time - _pivotPhaseStart) * 1000f).ToString("0", ci)).Append(',')
                    .Append(px.x.ToString("0.00", ci)).Append(',').Append(px.y.ToString("0.00", ci)).Append(',')
                    .Append(_pivotLatePx.x.ToString("0.00", ci)).Append(',').Append(_pivotLatePx.y.ToString("0.00", ci)).Append(',')
                    .Append(lineDeg.ToString("0.000", ci)).Append(',').Append(roll.ToString("0.000", ci)).Append(',')
                    .Append(gripMm.x.ToString("0.00", ci)).Append(',').Append(gripMm.y.ToString("0.00", ci)).Append(',').Append(gripMm.z.ToString("0.00", ci)).Append(',')
                    .Append((c.z * 1000f).ToString("0.0", ci)).Append(',').Append(corrMm.ToString("0.00", ci)).Append(',')
                    .Append(weight.ToString("0.000", ci)).Append(',').Append(ads.ToString("0.000", ci)).Append(',').Append(shot ? '1' : '0').Append(',')
                    .Append(rearPx.ToString("0.00", ci)).Append(',').Append((link != null ? link.lastSwingDeg : 0f).ToString("0.000", ci)).Append(',')
                    .Append((link != null ? link.lastTwistDeg : 0f).ToString("0.000", ci)).Append('\n');
            }

            private IEnumerator PivotPhase(string phase, float seconds, SoldierInput cmd, float yawSweep = 0f, float pitchSwing = 0f, bool pulseFire = false,
                                           float shotAt = -1f)
            {
                _pivot = new PivotStats { gun = _pvGun, sight = _pvSight, variant = _pvVariant, phase = phase };
                _pivotPhases.Add(_pivot);
                _cmd = cmd;
                float start = Time.time, yaw0 = cmd.aimYaw;
                _pivotPhaseStart = start;
                _pivotSampling = true;
                while (Time.time - start < seconds)
                {
                    float u = Mathf.Clamp01((Time.time - start) / seconds);
                    if (yawSweep != 0f) _cmd.aimYaw = yaw0 + yawSweep * u;
                    if (pitchSwing != 0f) _cmd.aimPitch = pitchSwing * Mathf.Sin(u * Mathf.PI * 2f);
                    if (pulseFire) _cmd.fire = ((int)((Time.time - start) / 0.07f) & 1) == 0; // a semi-automatic gun needs a press per shot
                    if (shotAt >= 0f && Time.time - start >= shotAt)
                    {
                        shotAt = -1f;
                        yield return PivotShot($"pivot_{_pvGun}_{_pvSight}_{_pvVariant}_{phase}");
                        continue;
                    }
                    yield return null;
                }
                _pivotSampling = false;
                _cmd.aimPitch = 0f;
                if (yawSweep != 0f) _yaw = yaw0 + yawSweep;
            }

            private IEnumerator PivotTrials(LR2Firearm gun, string gunName, string sight, string variant, bool screenshot)
            {
                _pvGun = gunName;
                _pvSight = sight;
                _pvVariant = variant;
                bool semi = gun.Definition != null && !gun.Definition.allowAuto;
                var left = Vector2.left;
                var right = Vector2.right;
                _cmd = Cmd(aim: true);
                float limit = Time.time + 3f;
                while (_player.AimBlend < 0.999f && Time.time < limit) yield return null;
                yield return Wait(0.7f);
                yield return AtFrameEnd(() =>
                {
                    _pivotRestGrip = _player.ViewCamera.transform.InverseTransformPoint(gun.transform.position);
                    var ap = gun.ActiveAimPointTransform;
                    _pivotSightDepth = _pivotRearDepth = 0f;
                    if (ap == null || !gun.TryGetSightPivotWorld(out Vector3 pv)) return;
                    float used = Vector3.Dot(pv - ap.position, ap.forward);
                    float muzzleZ = Vector3.Dot(gun.Muzzle.position - ap.position, ap.forward);
                    _pivotSightDepth = used;
                    string post = "";
                    if (sight == "IRON")
                    {
                        // iron sights: the point that has to stay on the centre is the front sight post, found on the mesh
                        SightLineDepths(gun, ap, out float rear, out float front);
                        if (front > 0f) _pivotSightDepth = front;
                        _pivotRearDepth = rear;
                        post = $", rear sight found at {rear * 1000f:0} mm, front sight post at {front * 1000f:0} mm";
                    }
                    Line($"  {gunName} {sight} {variant}: pivot {used * 1000f:0} mm in front of the eye point, measured sight centre at {_pivotSightDepth * 1000f:0} mm " +
                         $"(muzzle at {muzzleZ * 1000f:0} mm{post})");
                });
                _pivotLastAmmo = -1;

                float shot = screenshot ? 0.45f : -1f;
                yield return PivotPhase("idle", 0.8f, Cmd(aim: true), 0f, 0f, false, shot);
                yield return PivotPhase("strafe_l", 0.9f, Cmd(left, aim: true));
                yield return PivotPhase("strafe_r", 0.9f, Cmd(right, aim: true));
                yield return PivotPhase("walk_fwd", 0.8f, Cmd(Vector2.up, aim: true));
                yield return PivotPhase("walk_back", 0.8f, Cmd(Vector2.down, aim: true));
                yield return PivotPhase("turn_r", 0.6f, Cmd(aim: true), 120f);
                yield return PivotPhase("turn_l", 0.6f, Cmd(aim: true), -120f);
                yield return PivotPhase("look_up_down", 1.0f, Cmd(aim: true), 0f, 25f);
                gun.RefillAmmo();
                yield return PivotPhase("fire", 1.2f, Cmd(aim: true, fire: true), 0f, 0f, semi);
                gun.RefillAmmo();
                yield return PivotPhase("strafe_fire", 1.2f, Cmd(left, aim: true, fire: true), 0f, 0f, semi, screenshot ? 0.7f : -1f);
                yield return PivotPhase("settle", 1.2f, Cmd(right, aim: true)); // walks back to where the strafing began (0.9 - 0.9 + 1.2 s left before)
                _cmd = Cmd(aim: true);
                yield return Press(c => { c.jump = true; return c; });
                yield return PivotPhase("jump_land", 1.1f, Cmd(aim: true));
                yield return Press(c => { c.crouch = true; return c; });
                yield return PivotPhase("crouch_in", 0.6f, Cmd(aim: true), 0f, 0f, false, shot >= 0f ? 0.25f : -1f);
                yield return Press(c => { c.crouch = true; return c; });
                yield return PivotPhase("crouch_out", 0.6f, Cmd(aim: true));
                yield return PivotPhase("lean_q", 0.6f, Cmd(aim: true, lean: -1f), 0f, 0f, false, shot);
                yield return PivotPhase("lean_e", 0.6f, Cmd(aim: true, lean: 1f));
                yield return PivotPhase("lean_back", 0.4f, Cmd(aim: true));
                _pivot = null;
                _cmd = Cmd();
                yield return Wait(0.45f);
            }

            /// <summary>
            /// Depths along the aim axis (m from the eye point) of the nearest and the furthest gun surface that reaches up to the
            /// sight line: with iron sights the rear sight and the tip of the front sight post. -1 when nothing is found.
            /// </summary>
            private void SightLineDepths(LR2Firearm gun, Transform ap, out float rear, out float front)
            {
                float best = -1f, nearest = float.MaxValue;
                if (_clipBake == null) _clipBake = new Mesh { name = "LR2AimGrip_ClipBake" };
                Matrix4x4 worldToAim = Matrix4x4.TRS(ap.position, ap.rotation, Vector3.one).inverse;
                foreach (var r in gun.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                    Vector3[] verts;
                    Matrix4x4 toWorld;
                    if (r is SkinnedMeshRenderer smr)
                    {
                        if (smr.sharedMesh == null) continue;
                        smr.BakeMesh(_clipBake, true);
                        verts = _clipBake.vertices;
                        toWorld = BakedToWorld(smr, PickBakeSpace(smr, verts, out _));
                    }
                    else
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null || !ReadRigid(mf.sharedMesh, out verts, out _, out _)) continue;
                        toWorld = r.localToWorldMatrix;
                    }
                    Matrix4x4 toAim = worldToAim * toWorld;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        // within 3 mm of the sight line sideways, from 10 mm under it to 2 mm over it
                        Vector3 v = toAim.MultiplyPoint3x4(verts[i]);
                        if (Mathf.Abs(v.x) >= 0.003f || v.y <= -0.010f || v.y >= 0.002f) continue;
                        if (v.z > 0.12f && v.z > best) best = v.z;
                        if (v.z > 0.015f && v.z < nearest) nearest = v.z;
                    }
                }
                front = best;
                rear = nearest < float.MaxValue ? nearest : -1f;
            }

            /// <summary>
            /// B242/B237/B238 (-lr2FxCheck): one magazine of held fire at the hip and one in the red dot. Writes, at set shot
            /// counts and while the barrel cools, the barrel heat, whether the heat glow is drawn, the heat waves, how many flash
            /// particles are alive, and saves the frame as the Game view drew it.
            /// </summary>
            private IEnumerator FxTrials(LR2Firearm gun, string gunName)
            {
                var fx = gun.GetComponent<LR2.FX.LR2GunFx>();
                var flash = gun.GetComponentInChildren<LR2.FX.MuzzleFlash>(true);
                var look = FindFirstObjectByType<LR2.World.LR2LookDirector>();
                var hud = FindFirstObjectByType<LR2.UI.HudLife>();
                Line($"--- effects ({gunName}, scene {SceneManager.GetActiveScene().name}): gun effects attached {(fx != null ? "yes" : "no")}, heat glow {(fx != null && fx.HasGlow ? "yes" : "no")}, " +
                     $"heat waves {(fx != null && fx.Shimmer != null ? "yes" : "no")}, flash v2 {(flash != null && flash.UsesV2 ? "yes" : "no")}, effects setting {(LR2.FX.LR2WeaponFxSettings.Enabled ? "on" : "off")}, " +
                     $"look director {(look != null ? "yes" : "no")}, HUD life {(hud != null && hud.isActiveAndEnabled ? "on" : "off")}, automated run {(LR2.Core.LR2RunFlags.IsAutomatedRun ? "yes" : "no")} ---");
                bool semi = gun.Definition != null && !gun.Definition.allowAuto;
                if (semi)
                {
                    Line("  semi-automatic: held fire not possible, skipped");
                    yield break;
                }
                if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(2);
                // No screenshot before the glow starts (20 shots in a row since run b242_fx8, user 12-15: "make it come
                // after 20 sustained fire"): writing a screenshot stalls the game for more than the 0.18 s that ends a run
                // of shots, so the glow never unlocked in run b242_fx1.
                int[] marks = { 3, 12, 19, 22, 28 };
                // hip and sight with the gun as it is equipped, then the hip again with the suppressor taken off (the glow
                // then sits on the bare barrel)
                foreach (string tag in new[] { "hip", "ads", "bare" })
                {
                    bool aim = tag == "ads";
                    bool bare = tag == "bare";
                    bool hadSuppressor = gun.IsSuppressed;
                    if (bare)
                    {
                        for (int i = 0; i < 6 && gun.IsSuppressed; i++) gun.OnAttachmentChanged(1);
                        if (gun.IsSuppressed)
                        {
                            Line("  bare: no barrel attachment without a suppressor, skipped");
                            continue;
                        }
                        if (!hadSuppressor) Line("  bare: the gun has no suppressor fitted, same as the hip series");
                    }
                    _cmd = Cmd(aim: aim);
                    yield return Wait(1.2f);
                    gun.RefillAmmo();
                    int shots0 = gun.ShotCounter;
                    yield return FxShot($"fx_{gunName}_{tag}_0_before", gun, shots0);
                    _cmd = Cmd(aim: aim, fire: true);
                    float until = Time.time + 6f;
                    int mi = 0;
                    while (mi < marks.Length && Time.time < until && (gun.AmmoInMagazine > 0 || gun.ShotCounter == shots0))
                    {
                        if (gun.ShotCounter - shots0 >= marks[mi])
                        {
                            yield return FxShot($"fx_{gunName}_{tag}_{mi + 1}_shot{marks[mi]}", gun, shots0, marks[mi] >= 22);
                            mi++;
                        }
                        else yield return null;
                    }
                    _cmd = Cmd(aim: aim);
                    yield return Wait(0.5f);
                    yield return FxShot($"fx_{gunName}_{tag}_6_after0.5s", gun, shots0);
                    // The hip view looks along the barrel from behind, so the front of the gun is hidden by the handguard and
                    // the hand: a second camera beside the muzzle shows the hot metal itself.
                    if (!aim) yield return FxSideShot($"fx_{gunName}_{tag}_side", gun);
                    yield return Wait(1.5f);
                    yield return FxShot($"fx_{gunName}_{tag}_7_after2s", gun, shots0);
                    yield return Wait(7f);
                    Line($"  {tag,-4} 9.5 s after: {FxState(gun, shots0)}");
                    if (bare && hadSuppressor)
                        for (int i = 0; i < 6 && !gun.IsSuppressed; i++) gun.OnAttachmentChanged(1);
                }
                _cmd = Cmd();
                yield return Wait(0.4f);
            }

            private string FxState(LR2Firearm gun, int shots0)
            {
                int flashParts = 0;
                foreach (var ps in gun.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (ps.transform.parent != null && ps.transform.parent.name == "V2") flashParts += ps.particleCount;
                }
                bool ornament = GameObject.Find("LR2 Gun Ornament") != null;
                var gfx = gun.GetComponent<LR2.FX.LR2GunFx>();
                return $"shots {gun.ShotCounter - shots0,2}, heat {gun.BarrelHeat:0.00}, unlocked {(gun.HeatFxUnlocked ? "yes" : "no")}, " +
                       $"suppressed {(gun.IsSuppressed ? "yes" : "no")}, glow {(gfx == null || gfx.GlowingParts == 0 ? "off" : (gfx.GlowsOnSuppressor ? "on the suppressor" : "on the bare barrel") + $", {gfx.GlowingParts} part(s)")} " +
                       $"(level {(gfx != null ? gfx.GlowLevel : 0f):0.00}), " +
                       $"heat waves {(gfx != null && gfx.Shimmer != null ? gfx.Shimmer.Level : 0f):0.00}, " +
                       $"flash particles {flashParts}, ornament {(ornament ? "yes" : "no")}";
            }

            private IEnumerator FxShot(string shotName, LR2Firearm gun, int shots0, bool capture = true)
            {
                yield return new WaitForEndOfFrame();
                Line($"  {shotName}: {FxState(gun, shots0)}");
                if (!capture) yield break;
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex == null) yield break;
                File.WriteAllBytes(Path.Combine(_outDir, shotName + ".png"), tex.EncodeToPNG());
                Destroy(tex);
                _shots++;
            }

            /// <summary>Switches off every orb drone, also the ones the match spawns later, while the pivot check is hooked.</summary>
            private IEnumerator KeepDronesOff()
            {
                int total = 0;
                yield return null;   // the caller sets _pivotHooked right after starting this
                while (_pivotHooked || _handling)
                {
                    foreach (var drone in FindObjectsByType<LR2.Game.OrbDrone>(FindObjectsInactive.Exclude))
                    {
                        drone.gameObject.SetActive(false);
                        total++;
                        Line($"  orb drone switched off for the measurement ({total} so far)");
                    }
                    yield return new WaitForSeconds(0.5f);
                }
            }

            /// <summary>Close view of the front of the gun from its left side (a second camera for a third of a second).</summary>
            private IEnumerator FxSideShot(string shotName, LR2Firearm gun)
            {
                var main = Camera.main;
                if (main == null || gun == null) yield break;
                var go = new GameObject("LR2 Fx Side Camera");
                var cam = go.AddComponent<Camera>();
                cam.CopyFrom(main);
                cam.fieldOfView = 26f;
                cam.nearClipPlane = 0.03f;
                cam.depth = main.depth - 1f;
                var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                // a third of a second: the camera's own exposure settles, the heat hardly falls
                for (int i = 0; i < 20; i++)
                {
                    Transform m = gun.Muzzle;
                    Vector3 target = m.position - m.forward * 0.11f;
                    go.transform.position = target - m.right * 0.34f + m.up * 0.09f - m.forward * 0.05f;
                    go.transform.rotation = Quaternion.LookRotation(target - go.transform.position, Vector3.up);
                    yield return null;
                }
                yield return new WaitForEndOfFrame();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(_outDir, shotName + ".png"), tex.EncodeToPNG());
                Destroy(tex);
                cam.targetTexture = null;
                Destroy(go);
                rt.Release();
                Destroy(rt);
                _shots++;
                var sideFx = gun.GetComponent<LR2.FX.LR2GunFx>();
                Line($"  {shotName}: side view saved, glow after {(sideFx != null ? sideFx.GlowAfterShots : 0)} rounds in a row, " +
                     $"glowing parts: {(sideFx != null ? sideFx.DescribeHotParts() : "none")}");
            }

            private IEnumerator PivotCheck(List<LR2Item> items, MethodInfo equip, Transform weaponBone)
            {
                Line($"--- sight pivot (B233): centre of the active sight vs the screen centre while aiming, on the drawn frame, px at 1080p (limit {PivotLimitPx:0} px). " +
                     "on / off = the same gun with the pivot and its sway and bob values on / off; the camera changes of B233 (shake and jolts scaled while aiming, bodycam fade) are active in both, so off is not the gun before B233. late = before the render-time camera effects. line, roll = how far the gun turns about the " +
                     "sight (deg). grip = travel of the grip in the view from its ADS rest pose (mm). corr = size of the pivot correction (mm) ---");
                _pivotTrace.Append("gun,sight,variant,phase,t_ms,px_x,px_y,late_px_x,late_px_y,line_deg,roll_deg,grip_x_mm,grip_y_mm,grip_z_mm,depth_mm,corr_mm,weight,ads,shot,rear_px,swing_deg,twist_deg\n");
                var pivotField = typeof(LR2Firearm).GetField("sightPivot", BindingFlags.Instance | BindingFlags.NonPublic);
                if (pivotField == null)
                {
                    Line("FAIL: LR2Firearm.sightPivot not found");
                    _pivotFailures++;
                    yield break;
                }
                LR2RecoilKickMotion.Muted = true; // B251: the kick moves the sight on purpose; the handling check measures it
                _yaw = MostOpenYaw() + 90f; // strafing then runs along the open direction
                // The range's orb drones keep bombing the player (47 damage each): the hit ends the ADS frames of a phase,
                // which then reads TOO-FEW-ADS-FRAMES (runs b242_fx3 and b242_fx6). They are switched off for the measurement.
                StartCoroutine(KeepDronesOff());
                RenderPipelineManager.beginCameraRendering += OnPivotCamera; // after CameraShake's own callback (it registered at scene start)
                GameEvents.Hit += OnPivotHit;
                _pivotHooked = true;
                var args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length - 1; i++)
                    if (args[i] == "-lr2PivotGuns") _pivotGuns = args[i + 1].Split(',');
                _pivotJumpOnly = Array.IndexOf(args, "-lr2PivotJumpOnly") >= 0;
                // -lr2PivotQuick: a short run while tuning the sights: no countdown, jump or laser check, pivot on only,
                // iron sights and the red dot only (both with screenshots)
                bool quick = Array.IndexOf(args, "-lr2PivotQuick") >= 0;
                if (quick) Line("  quick run: pivot on, iron, holographic and red dot sights only; the jump and laser checks are left out");
                if (quick) ReportCountdown();
                else
                {
                    ReportCountdown();
                    yield return JumpFeelCheck();
                    yield return LaserCheck();
                }
                if (_pivotJumpOnly)
                {
                    RenderPipelineManager.beginCameraRendering -= OnPivotCamera;
                    GameEvents.Hit -= OnPivotHit;
                    _pivotHooked = false;
                    yield break;
                }
                if (_pivotGuns != null) Line($"  guns in this run: {string.Join(", ", _pivotGuns)}");
                foreach (string path in Prefabs)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) { Line($"missing {path}"); continue; }
                    string gunName = Path.GetFileNameWithoutExtension(path).Replace("LR2_", "");
                    if (_pivotGuns != null && Array.IndexOf(_pivotGuns, gunName) < 0) continue;
                    foreach (bool on in new[] { false, true })
                    {
                        if (quick && !on) continue;
                        var go = Instantiate(prefab, weaponBone, false);
                        go.transform.localPosition = Vector3.zero;
                        go.transform.localRotation = Quaternion.identity;
                        go.SetActive(false);
                        var gun = go.GetComponent<LR2Firearm>();
                        if (gun == null) { Destroy(go); continue; }
                        pivotField.SetValue(gun, on); // read when the gun is equipped (EnsureRuntimeAdsProfile)
                        items.Insert(0, gun);
                        equip.Invoke(_player, new object[] { 0 });
                        yield return Wait(0.9f);
                        // iron sights and the red dot both ways; with the pivot on also the holo and the 4x
                        int[] sights = !gun.HasUnifiedScopes ? new[] { -1 } : on && !quick ? new[] { 0, 1, 2, 3 } : quick ? new[] { 0, 1, 2 } : new[] { 0, 2 };
                        foreach (int sc in sights)
                        {
                            if (sc >= 0) gun.ApplyScopeChoice(sc);
                            string sight = sc >= 0 ? LR2Session.ScopeNames[sc].Split(' ')[0] : "IRON";
                            yield return PivotTrials(gun, gunName, sight, on ? "on" : "off", sc <= 2);
                        }
                        if (on && Array.IndexOf(args, "-lr2FxCheck") >= 0) yield return FxTrials(gun, gunName);
                        if (on && Array.IndexOf(args, "-lr2InspectCheck") >= 0) yield return InspectTrial(gun, gunName);
                        if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(0);
                        _cmd = Cmd();
                        items.RemoveAt(0);
                        Destroy(go);
                        equip.Invoke(_player, new object[] { 0 });
                        yield return Wait(0.3f);
                    }
                }
                RenderPipelineManager.beginCameraRendering -= OnPivotCamera;
                GameEvents.Hit -= OnPivotHit;
                _pivotHooked = false;
                if (_pivotHits > 0) Line($"  hits on the player during the run: {_pivotHits} (0.8 s after each is left out of the numbers)");

                var ci = CultureInfo.InvariantCulture;
                var csv = new StringBuilder("gun,sight,phase,variant,frames,not_ads_frames,px_max,px_rms,px_max_at_s,late_px_max,line_deg_max,roll_deg_max,grip_mm_max,corr_mm_max,depth_min_mm,depth_max_mm,rear_px_max,swing_deg_max,twist_deg_max\n");
                float worstOn = 0f, worstOff = 0f;
                string worstOnAt = "-";
                int onPhases = 0;
                if (_pivotLateSamples > 0)
                    Line($"  NOTE: the view camera was not drawn in {_pivotLateSamples} of {_pivotLateSamples + _pivotDrawnSamples} measured frames (Game view hidden?): " +
                         "those numbers are from LateUpdate, without the render-time camera effects");
                foreach (var s in _pivotPhases)
                {
                    float rms = s.frames > 0 ? Mathf.Sqrt(s.pxSumSq / s.frames) : 0f;
                    csv.Append(string.Join(",", s.gun, s.sight, s.phase, s.variant, s.frames.ToString(ci), s.notAds.ToString(ci), s.pxMax.ToString("0.00", ci), rms.ToString("0.00", ci),
                        s.pxMaxAt.ToString("0.00", ci), s.latePxMax.ToString("0.00", ci), s.lineDegMax.ToString("0.000", ci), s.rollDegMax.ToString("0.000", ci),
                        s.gripMmMax.ToString("0.00", ci), s.corrMmMax.ToString("0.00", ci),
                        (s.frames > 0 ? s.depthMin : 0f).ToString("0.0", ci), (s.frames > 0 ? s.depthMax : 0f).ToString("0.0", ci),
                        s.rearPxMax.ToString("0.00", ci), s.swingDegMax.ToString("0.000", ci), s.twistDegMax.ToString("0.000", ci))).Append('\n');
                    if (s.variant != "on")
                    {
                        worstOff = Mathf.Max(worstOff, s.pxMax);
                        continue;
                    }
                    onPhases++;
                    PivotStats off = null;
                    foreach (var o in _pivotPhases)
                        if (o.variant == "off" && o.gun == s.gun && o.sight == s.sight && o.phase == s.phase) { off = o; break; }
                    // iron sights: the rear sight has to stay on the centre as well (the two sights coming apart is what looked wrong)
                    bool over = s.pxMax > PivotLimitPx || (s.sight == "IRON" && s.rearPxMax > PivotLimitPx);
                    // a phase that dropped out of ADS for most of its frames hides the very errors it is there to show
                    bool empty = s.frames < 10 || s.notAds > (s.frames + s.notAds) / 4;
                    if (over || empty) _pivotFailures++;
                    if (s.pxMax > worstOn) { worstOn = s.pxMax; worstOnAt = $"{s.gun} {s.sight} {s.phase}"; }
                    string rearText = s.sight == "IRON" ? $" rear {s.rearPxMax,5:0.0} px" : "";
                    string offText = off != null
                        ? $" | off: max {off.pxMax,5:0.0} rms {(off.frames > 0 ? Mathf.Sqrt(off.pxSumSq / off.frames) : 0f),4:0.0} px line {off.lineDegMax,4:0.00} roll {off.rollDegMax,4:0.00} deg grip {off.gripMmMax,5:0.0} mm" +
                          (s.sight == "IRON" ? $" rear {off.rearPxMax,5:0.0} px" : "")
                        : "";
                    Line($"  {s.gun,-6} {s.sight,-6} {s.phase,-12} on: max {s.pxMax,5:0.0} rms {rms,4:0.0} px (late {s.latePxMax,4:0.0}) line {s.lineDegMax,4:0.00} roll {s.rollDegMax,4:0.00} deg " +
                         $"grip {s.gripMmMax,5:0.0} mm corr {s.corrMmMax,5:0.0} mm added swing {s.swingDegMax,4:0.00} roll {s.twistDegMax,4:0.00} deg{rearText} frames {s.frames}{(s.notAds > 0 ? $" (+{s.notAds} not in ADS)" : "")}{(s.hitFrames > 0 ? $" (+{s.hitFrames} after a hit)" : "")}{offText}" +
                         $"{(over ? $" OVER at {s.pxMaxAt:0.00}s" : "")}{(empty ? " TOO-FEW-ADS-FRAMES" : "")}");
                }
                File.WriteAllText(Path.Combine(_outDir, "pivot.csv"), csv.ToString());
                File.WriteAllText(Path.Combine(_outDir, "pivot_trace.csv"), _pivotTrace.ToString());
                if (onPhases == 0)
                {
                    _pivotFailures++;
                    Line("FAIL: no phase ran with the pivot on");
                }
                Line($"sight pivot: worst with the pivot on {worstOn:0.0} px ({worstOnAt}); worst with it off {worstOff:0.0} px; phases over {PivotLimitPx:0} px or with too few ADS frames: {_pivotFailures} of {onPhases}");
            }

            // ------------------------------------------------------------------ jump feel (B233, 12-15, user: "jump anim too much")
            // What one jump adds to the view, from the key press to the end of the landing: how far the camera turns and how far
            // it moves against the soldier, and how far the gun travels and turns in the view. The commanded look is constant in
            // these trials, so every change is added motion. Measured on the drawn frame, like the sight pivot.
            private struct JumpPeak
            {
                public float camPitch, camRoll, camDropCm, camRiseCm, gunDownMm, gunUpMm, gunMoveMm, gunPitch, gunRoll;
            }

            private sealed class JumpStats
            {
                public string name;
                public int frames;
                public float landAt = -1f, settleAt;
                public JumpPeak air, land; // key press to touch-down; touch-down to 0.6 s after it
            }

            private JumpStats _jump;
            private readonly List<JumpStats> _jumps = new List<JumpStats>();
            private readonly StringBuilder _jumpTrace = new StringBuilder();
            private bool _jumpSampling;
            private int _jumpLastFrame = -1, _jumpAirFrames;
            private float _jumpStart;
            private Quaternion _jumpCamRest, _jumpGunRest;
            private Vector3 _jumpCamRestPos, _jumpGunRestPos;

            private static Vector3 SignedEuler(Quaternion q)
            {
                Vector3 e = q.eulerAngles;
                return new Vector3(Mathf.DeltaAngle(0f, e.x), Mathf.DeltaAngle(0f, e.y), Mathf.DeltaAngle(0f, e.z));
            }

            private void SampleJump()
            {
                var s = _jump;
                var gun = _player != null ? _player.ActiveFirearm : null;
                var cam = _player != null ? _player.ViewCamera : null;
                if (s == null || gun == null || cam == null) return;
                var ct = cam.transform;
                Vector3 camRot = SignedEuler(Quaternion.Inverse(_jumpCamRest) * ct.rotation);
                Vector3 camCm = (_player.transform.InverseTransformPoint(ct.position) - _jumpCamRestPos) * 100f;
                Vector3 gunMm = (ct.InverseTransformPoint(gun.transform.position) - _jumpGunRestPos) * 1000f;
                Vector3 gunRot = SignedEuler(Quaternion.Inverse(_jumpGunRest) * (Quaternion.Inverse(ct.rotation) * gun.transform.rotation));
                float t = Time.time - _jumpStart;
                bool air = _player.Movement != null && !_player.Movement.IsGrounded;
                if (air) _jumpAirFrames++;
                else if (s.landAt < 0f && _jumpAirFrames >= 3) s.landAt = t;

                s.frames++;
                bool landed = s.landAt >= 0f;
                if (!landed || t - s.landAt <= 0.6f)
                {
                    ref JumpPeak k = ref (landed ? ref s.land : ref s.air);
                    k.camPitch = Mathf.Max(k.camPitch, Mathf.Abs(camRot.x));
                    k.camRoll = Mathf.Max(k.camRoll, Mathf.Abs(camRot.z));
                    k.camDropCm = Mathf.Max(k.camDropCm, -camCm.y);
                    k.camRiseCm = Mathf.Max(k.camRiseCm, camCm.y);
                    k.gunDownMm = Mathf.Max(k.gunDownMm, -gunMm.y);
                    k.gunUpMm = Mathf.Max(k.gunUpMm, gunMm.y);
                    k.gunMoveMm = Mathf.Max(k.gunMoveMm, gunMm.magnitude);
                    k.gunPitch = Mathf.Max(k.gunPitch, Mathf.Abs(gunRot.x));
                    k.gunRoll = Mathf.Max(k.gunRoll, Mathf.Abs(gunRot.z));
                }
                // still moving: the camera more than 0.3 deg or 5 mm from rest, or the gun more than 0.5 deg or 3 mm
                if (landed && (Mathf.Abs(camRot.x) > 0.3f || Mathf.Abs(camRot.z) > 0.3f || camCm.magnitude > 0.5f ||
                               gunMm.magnitude > 3f || Mathf.Abs(gunRot.x) > 0.5f || Mathf.Abs(gunRot.z) > 0.5f))
                    s.settleAt = t - s.landAt;

                var ci = CultureInfo.InvariantCulture;
                _jumpTrace.Append(s.name).Append(',').Append((t * 1000f).ToString("0", ci)).Append(',').Append(air ? '1' : '0').Append(',')
                    .Append(camRot.x.ToString("0.000", ci)).Append(',').Append(camRot.y.ToString("0.000", ci)).Append(',').Append(camRot.z.ToString("0.000", ci)).Append(',')
                    .Append(camCm.x.ToString("0.00", ci)).Append(',').Append(camCm.y.ToString("0.00", ci)).Append(',').Append(camCm.z.ToString("0.00", ci)).Append(',')
                    .Append(gunMm.x.ToString("0.0", ci)).Append(',').Append(gunMm.y.ToString("0.0", ci)).Append(',').Append(gunMm.z.ToString("0.0", ci)).Append(',')
                    .Append(gunRot.x.ToString("0.000", ci)).Append(',').Append(gunRot.y.ToString("0.000", ci)).Append(',').Append(gunRot.z.ToString("0.000", ci)).Append('\n');
            }

            /// <summary>One jump: standing (move = zero) or while strafing, at the hip or in ADS.</summary>
            private IEnumerator JumpTrial(string name, bool aim, Vector2 move)
            {
                _cmd = Cmd(aim: aim);
                yield return Wait(aim ? 1.3f : 1.0f);
                yield return AtFrameEnd(() =>
                {
                    var ct = _player.ViewCamera.transform;
                    var gun = _player.ActiveFirearm;
                    _jumpCamRest = ct.rotation;
                    _jumpCamRestPos = _player.transform.InverseTransformPoint(ct.position);
                    _jumpGunRestPos = ct.InverseTransformPoint(gun.transform.position);
                    _jumpGunRest = Quaternion.Inverse(ct.rotation) * gun.transform.rotation;
                });
                bool moving = move != Vector2.zero;
                if (moving)
                {
                    _cmd = Cmd(move, aim: aim);
                    yield return Wait(0.3f);
                }
                _jump = new JumpStats { name = name };
                _jumps.Add(_jump);
                _jumpAirFrames = 0;
                _jumpStart = Time.time;
                _jumpSampling = true;
                yield return Press(c => { c.jump = true; return c; });
                yield return Wait(1.7f);
                _jumpSampling = false;
                _jump = null;
                if (moving)
                {
                    _cmd = Cmd(-move, aim: aim); // back to where the trial began
                    yield return Wait(2.0f);
                }
                _cmd = Cmd();
                yield return Wait(0.4f);
            }

            // ------------------------------------------------------------------ countdown pose (B233, 12-15, user: "idle anim mismatched with 3..2 1")
            // The gun against the view from the spawn to 1.5 s after the match begins. The inspect pose of the countdown has to be
            // over when the match begins, and it must not jump.
            private struct CdSample
            {
                public float toGo;
                public Quaternion rot;
                public Vector3 pos;
                /// <summary>Real seconds this frame took (not clamped, not scaled).</summary>
                public float dt;
            }

            private readonly List<CdSample> _cd = new List<CdSample>();

            private void SampleCountdown(float toGo)
            {
                var gun = _player != null ? _player.ActiveFirearm : null;
                var cam = _player != null ? _player.ViewCamera : null;
                if (gun == null || cam == null) return;
                var ct = cam.transform;
                _cd.Add(new CdSample { toGo = toGo, rot = Quaternion.Inverse(ct.rotation) * gun.transform.rotation, pos = ct.InverseTransformPoint(gun.transform.position),
                    dt = Time.unscaledDeltaTime });
            }

            private void ReportCountdown()
            {
                if (_cd.Count < 10)
                {
                    Line("--- countdown pose: not measured (no countdown in this run) ---");
                    return;
                }
                var rest = _cd[_cd.Count - 1];
                var ci = CultureInfo.InvariantCulture;
                var trace = new StringBuilder("to_go_s,angle_deg,travel_mm,step_deg,frame_ms\n");
                // Frame times (user 12-15: "the inspect anim lags a bit"): a long frame while the pose plays is seen as a stutter.
                var times = new List<float>(_cd.Count);
                float longest = 0f, longestAt = 0f;
                int slowFrames = 0;
                for (int i = 1; i < _cd.Count; i++)   // the first sample's frame time is the scene load
                {
                    times.Add(_cd[i].dt);
                    if (_cd[i].dt > longest) { longest = _cd[i].dt; longestAt = _cd[i].toGo; }
                }
                times.Sort();
                float medianMs = times.Count > 0 ? times[times.Count / 2] * 1000f : 0f;
                for (int i = 1; i < _cd.Count; i++) if (_cd[i].dt * 1000f > Mathf.Max(34f, 2.5f * medianMs)) slowFrames++;
                float peak = 0f, peakAt = 0f, leaves = float.NaN, back = float.NaN, maxStep = 0f, maxStepAt = 0f, atGoDeg = 0f, atGoMm = 0f, bestGo = float.MaxValue;
                for (int i = 0; i < _cd.Count; i++)
                {
                    var c = _cd[i];
                    float ang = Quaternion.Angle(rest.rot, c.rot), mm = (c.pos - rest.pos).magnitude * 1000f;
                    float step = i > 0 ? Quaternion.Angle(_cd[i - 1].rot, c.rot) : 0f;
                    trace.Append(c.toGo.ToString("0.000", ci)).Append(',').Append(ang.ToString("0.00", ci)).Append(',').Append(mm.ToString("0.0", ci)).Append(',')
                         .Append(step.ToString("0.00", ci)).Append(',').Append((c.dt * 1000f).ToString("0.0", ci)).Append('\n');
                    // the first 0.6 s are the weapon raise at the spawn (the gun comes up from below)
                    bool afterRaise = c.toGo < _cd[0].toGo - 0.6f;
                    if (afterRaise && ang > peak) { peak = ang; peakAt = c.toGo; }
                    if (afterRaise && step > maxStep) { maxStep = step; maxStepAt = c.toGo; }
                    if (ang > 3f || mm > 8f)
                    {
                        if (float.IsNaN(leaves) && afterRaise) leaves = c.toGo;
                        back = c.toGo;
                    }
                    if (Mathf.Abs(c.toGo) < bestGo) { bestGo = Mathf.Abs(c.toGo); atGoDeg = ang; atGoMm = mm; }
                }
                File.WriteAllText(Path.Combine(_outDir, "countdown_trace.csv"), trace.ToString());
                bool late = !float.IsNaN(back) && back < -0.10f;
                bool jump = maxStep > 8f;
                if (late || jump) _pivotFailures++;
                Line($"--- countdown pose: gun against the view, from {_cd[0].toGo:0.00} s before the match to 1.5 s after it begins ({_cd.Count} frames). " +
                     "Rest = the pose at the end. The pose has to be back (within 3 deg and 8 mm) by 0.10 s after the match begins, with no step over 8 deg in one frame ---");
                Line($"  largest turn {peak:0.0} deg at {peakAt:0.00} s to go; last frame away from rest at {(float.IsNaN(back) ? 0f : back):0.00} s to go (negative = after the match began); " +
                     $"at the start of the match {atGoDeg:0.0} deg and {atGoMm:0.0} mm from rest; largest step {maxStep:0.0} deg in one frame at {maxStepAt:0.00} s to go" +
                     $"{(late ? " LATE" : "")}{(jump ? " JUMP" : "")}");
                Line($"  frames: median {medianMs:0.0} ms, longest {longest * 1000f:0.0} ms at {longestAt:0.00} s to go, " +
                     $"{slowFrames} of {Mathf.Max(0, _cd.Count - 1)} over {Mathf.Max(34f, 2.5f * medianMs):0} ms (first frame after the scene load left out: {_cd[0].dt * 1000f:0} ms)");
            }

            // ------------------------------------------------------------------ inspect key (user 12-15: "the inspect anim lags a bit")
            /// <summary>
            /// -lr2InspectCheck: the inspect key is pressed once to raise the gun and once to bring it back. For each: how
            /// long after the key the gun first moves, how far it turns, when it comes to rest, the largest turn in one frame,
            /// and the frame times while it plays (a long frame is seen as a stutter).
            /// </summary>
            private IEnumerator InspectTrial(LR2Firearm gun, string gunName)
            {
                var cam = _player != null ? _player.ViewCamera : null;
                if (gun == null || cam == null) yield break;
                if (!gun.HasEditableAttachments)
                {
                    Line($"--- inspect key ({gunName}): no attachments to edit, the key does nothing on this gun ---");
                    yield break;
                }
                _cmd = Cmd();
                yield return Wait(1.0f);
                Line($"--- inspect key ({gunName}): gun against the view; 'first move' = seconds from the key to a turn of 0.5 deg or 2 mm ---");
                var ci = CultureInfo.InvariantCulture;
                var trace = new StringBuilder("part,t_s,angle_deg,travel_mm,step_deg,frame_ms\n");
                var ct = cam.transform;
                foreach (bool raise in new[] { true, false })
                {
                    Quaternion startRot = Quaternion.Inverse(ct.rotation) * gun.transform.rotation;
                    Vector3 startPos = ct.InverseTransformPoint(gun.transform.position);
                    var key = Cmd();
                    key.inspect = true;
                    _cmd = key;
                    yield return null;   // the key is down for one frame
                    _cmd = Cmd();
                    float t0 = Time.time, firstMove = -1f, lastMove = 0f, peak = 0f, maxStep = 0f, maxStepAt = 0f, longest = 0f, longestAt = 0f;
                    var times = new List<float>();
                    Quaternion prev = startRot;
                    bool editing = false;
                    float length = raise ? 3.0f : 4.5f;
                    while (Time.time - t0 < length)
                    {
                        yield return new WaitForEndOfFrame();
                        float t = Time.time - t0, dt = Time.unscaledDeltaTime;
                        Quaternion rel = Quaternion.Inverse(ct.rotation) * gun.transform.rotation;
                        float ang = Quaternion.Angle(startRot, rel), mm = (ct.InverseTransformPoint(gun.transform.position) - startPos).magnitude * 1000f;
                        float step = Quaternion.Angle(prev, rel);
                        prev = rel;
                        times.Add(dt);
                        if (dt > longest) { longest = dt; longestAt = t; }
                        if (firstMove < 0f && (ang > 0.5f || mm > 2f)) firstMove = t;
                        if (step > 0.06f) lastMove = t;
                        if (step > maxStep) { maxStep = step; maxStepAt = t; }
                        peak = Mathf.Max(peak, ang);
                        if (t > 0.3f && t < 0.5f) editing = _player.IsEditingAttachments;
                        trace.Append(raise ? "raise," : "return,").Append(t.ToString("0.000", ci)).Append(',').Append(ang.ToString("0.00", ci)).Append(',')
                             .Append(mm.ToString("0.0", ci)).Append(',').Append(step.ToString("0.00", ci)).Append(',').Append((dt * 1000f).ToString("0.0", ci)).Append('\n');
                    }
                    times.Sort();
                    float medianMs = times.Count > 0 ? times[times.Count / 2] * 1000f : 0f;
                    int slow = 0;
                    foreach (float dt in times) if (dt * 1000f > Mathf.Max(34f, 2.5f * medianMs)) slow++;
                    Line($"  {(raise ? "raise " : "return")}: editing {(editing ? "yes" : "no")}, first move {firstMove:0.000} s, largest turn {peak:0.0} deg, at rest after {lastMove:0.00} s, " +
                         $"largest step {maxStep:0.0} deg in one frame at {maxStepAt:0.00} s; frames: median {medianMs:0.0} ms, longest {longest * 1000f:0.0} ms at {longestAt:0.00} s, " +
                         $"{slow} of {times.Count} over {Mathf.Max(34f, 2.5f * medianMs):0} ms");
                }
                File.WriteAllText(Path.Combine(_outDir, $"inspect_trace_{gunName}.csv"), trace.ToString());
                _cmd = Cmd();
                yield return Wait(0.4f);
            }

            // ------------------------------------------------------------------ laser (B233, 12-15, user: "forces itself in the middle")
            // The beam has to leave the device straight (bend = angle between the beam and the device axis) and its dot follows
            // the gun. off = the dot from the screen centre on the drawn frame (px at 1080p); in ADS it stays near the centre
            // because the sight does, up close a little off by the height of the device under the sight line.
            private sealed class LaserStats
            {
                public string name;
                public int frames, dotFrames;
                public float pxMax, pxSum, pxMin = float.MaxValue, bendMax, distSum;
            }

            private LaserStats _laser;
            private readonly List<LaserStats> _lasers = new List<LaserStats>();
            private int _laserLastFrame = -1;

            private void SampleLaser()
            {
                var s = _laser;
                var gun = _player != null ? _player.ActiveFirearm : null;
                var cam = _player != null ? _player.ViewCamera : null;
                var laser = gun != null ? gun.GetComponent<LR2.Weapons.WeaponLaser>() : null;
                if (s == null || cam == null || laser == null) return;
                s.frames++;
                var origin = gun.LaserOrigin;
                if (origin != null && laser.BeamDirection.sqrMagnitude > 0.5f)
                    s.bendMax = Mathf.Max(s.bendMax, Vector3.Angle(laser.BeamDirection, origin.forward));
                if (!laser.HasDot) return;
                Vector3 c = cam.transform.InverseTransformPoint(laser.DotPosition);
                if (c.z <= 0.05f) return;
                float px = new Vector2(c.x, c.y).magnitude / c.z * (540f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
                s.dotFrames++;
                s.pxMax = Mathf.Max(s.pxMax, px);
                s.pxMin = Mathf.Min(s.pxMin, px);
                s.pxSum += px;
                s.distSum += c.z;
            }

            private IEnumerator LaserPhase(string name, float seconds, SoldierInput cmd, bool pulseFire = false, float yawSwing = 0f)
            {
                _cmd = cmd;
                _laser = new LaserStats { name = name };
                _lasers.Add(_laser);
                float start = Time.time, yaw0 = cmd.aimYaw;
                while (Time.time - start < seconds)
                {
                    if (pulseFire) _cmd.fire = ((int)((Time.time - start) / 0.07f) & 1) == 0;
                    // out and back, so the view ends where it began
                    if (yawSwing != 0f) _cmd.aimYaw = yaw0 + yawSwing * Mathf.Sin(Mathf.Clamp01((Time.time - start) / seconds) * Mathf.PI);
                    yield return null;
                }
                _cmd.aimYaw = yaw0;
                _laser = null;
            }

            private IEnumerator LaserCheck()
            {
                var gun = _player.ActiveFirearm;
                var laser = gun != null ? gun.GetComponent<LR2.Weapons.WeaponLaser>() : null;
                if (laser == null || !LR2.Core.LR2Settings.LaserEnabled)
                {
                    Line("--- laser: not measured (the laser setting is off, or the gun has no laser component) ---");
                    yield break;
                }
                bool semi = gun.Definition != null && !gun.Definition.allowAuto;
                _cmd = Cmd();
                yield return Wait(0.8f);
                yield return LaserPhase("hip_idle", 0.8f, Cmd());
                yield return LaserPhase("hip_strafe", 1.0f, Cmd(Vector2.left));
                yield return LaserPhase("hip_strafe_back", 1.0f, Cmd(Vector2.right));
                yield return LaserPhase("hip_turn", 0.8f, Cmd(), false, 60f);
                gun.RefillAmmo();
                yield return LaserPhase("hip_fire", 0.8f, Cmd(fire: true), semi);
                _cmd = Cmd(aim: true);
                yield return Wait(1.0f);
                yield return LaserPhase("ads_idle", 0.8f, Cmd(aim: true));
                yield return LaserPhase("ads_strafe", 1.0f, Cmd(Vector2.left, aim: true));
                yield return LaserPhase("ads_strafe_back", 1.0f, Cmd(Vector2.right, aim: true));
                gun.RefillAmmo();
                yield return LaserPhase("ads_fire", 0.8f, Cmd(aim: true, fire: true), semi);
                _cmd = Cmd();
                yield return Wait(0.5f);
                Line($"--- laser ({gun.name.Replace("LR2_", "").Replace("(Clone)", "").Trim()}, device: {(gun.LaserOrigin != null ? gun.LaserOrigin.name : "-")}): the dot from the screen centre on the drawn frame " +
                     "(px at 1080p; min / mean / max), how far away the dot is, and bend = the largest angle between the beam and the device axis (deg). " +
                     "Before 12-15 the dot was at 0 px in every frame by construction and the beam was bent to get there ---");
                var ci = CultureInfo.InvariantCulture;
                var csv = new StringBuilder("phase,frames,dot_frames,px_min,px_mean,px_max,dot_distance_m,bend_deg_max\n");
                foreach (var s in _lasers)
                {
                    float mean = s.dotFrames > 0 ? s.pxSum / s.dotFrames : 0f, dist = s.dotFrames > 0 ? s.distSum / s.dotFrames : 0f;
                    float min = s.dotFrames > 0 ? s.pxMin : 0f;
                    csv.Append(string.Join(",", s.name, s.frames.ToString(ci), s.dotFrames.ToString(ci), min.ToString("0.0", ci), mean.ToString("0.0", ci),
                        s.pxMax.ToString("0.0", ci), dist.ToString("0.00", ci), s.bendMax.ToString("0.000", ci))).Append('\n');
                    Line($"  {s.name,-16} dot {min,6:0.0} / {mean,6:0.0} / {s.pxMax,6:0.0} px from the centre, {dist,5:0.0} m away, bend {s.bendMax,5:0.00} deg ({s.dotFrames} of {s.frames} frames with a dot)");
                }
                File.WriteAllText(Path.Combine(_outDir, "laser.csv"), csv.ToString());
            }

            private IEnumerator JumpFeelCheck()
            {
                var gun = _player.ActiveFirearm;
                if (gun == null) yield break;
                string gunName = gun.name.Replace("LR2_", "").Replace("(Clone)", "").Trim();
                // The match-countdown inspect pose (B218) holds the gun rolled 60 deg; the first run measured it as jump motion.
                float introEnd = Time.time + 8f;
                while (_player.IsIntroInspecting && Time.time < introEnd) yield return null;
                _cmd = Cmd(aim: true); // any combat input ends the pose
                yield return Wait(0.5f);
                _cmd = Cmd();
                yield return Wait(1.2f);
                _jumpTrace.Append("trial,t_ms,air,cam_pitch_deg,cam_yaw_deg,cam_roll_deg,cam_x_cm,cam_y_cm,cam_z_cm,gun_x_mm,gun_y_mm,gun_z_mm,gun_pitch_deg,gun_yaw_deg,gun_roll_deg\n");
                yield return JumpTrial("hip_jump", false, Vector2.zero);
                yield return JumpTrial("hip_strafe_jump", false, Vector2.left);
                yield return JumpTrial("ads_jump", true, Vector2.zero);
                Line($"  settings in this run: bodycam motion {LR2.Core.LR2Settings.BodycamMotion:0.00}, camera shake {LR2.Core.LR2Settings.CameraShake:0.00}, laser {(LR2.Core.LR2Settings.LaserEnabled ? "on" : "off")}");
                Line($"--- jump feel ({gunName}): what one jump adds to the view, on the drawn frame. camera: turn (deg) and height against the soldier (cm). " +
                     "gun: travel in the view (mm) and turn against the view (deg). air = key press to touch-down, landing = the 0.6 s after it. " +
                     "settled = last moment after touch-down with the camera over 0.3 deg / 5 mm or the gun over 0.5 deg / 3 mm from rest ---");
                var ci = CultureInfo.InvariantCulture;
                var csv = new StringBuilder("trial,window,frames,land_at_s,settled_s,cam_pitch_deg,cam_roll_deg,cam_drop_cm,cam_rise_cm,gun_down_mm,gun_up_mm,gun_move_mm,gun_pitch_deg,gun_roll_deg\n");
                foreach (var s in _jumps)
                {
                    for (int w = 0; w < 2; w++)
                    {
                        JumpPeak k = w == 0 ? s.air : s.land;
                        string win = w == 0 ? "air" : "landing";
                        csv.Append(string.Join(",", s.name, win, s.frames.ToString(ci), s.landAt.ToString("0.00", ci), s.settleAt.ToString("0.00", ci),
                            k.camPitch.ToString("0.00", ci), k.camRoll.ToString("0.00", ci), k.camDropCm.ToString("0.00", ci), k.camRiseCm.ToString("0.00", ci),
                            k.gunDownMm.ToString("0.0", ci), k.gunUpMm.ToString("0.0", ci), k.gunMoveMm.ToString("0.0", ci),
                            k.gunPitch.ToString("0.00", ci), k.gunRoll.ToString("0.00", ci))).Append('\n');
                        Line($"  {s.name,-16} {win,-8} camera pitch {k.camPitch,4:0.0} roll {k.camRoll,4:0.0} deg, drop {k.camDropCm,4:0.0} rise {k.camRiseCm,4:0.0} cm | " +
                             $"gun down {k.gunDownMm,5:0.0} up {k.gunUpMm,5:0.0} travel {k.gunMoveMm,5:0.0} mm, pitch {k.gunPitch,4:0.0} roll {k.gunRoll,4:0.0} deg" +
                             (w == 1 ? $" | touch-down at {s.landAt:0.00} s, settled {s.settleAt:0.00} s after it ({s.frames} frames)" : ""));
                    }
                }
                File.WriteAllText(Path.Combine(_outDir, "jump.csv"), csv.ToString());
                File.WriteAllText(Path.Combine(_outDir, "jump_trace.csv"), _jumpTrace.ToString());
            }

            /// <summary>The yaw with the most free space ahead and behind (chest-height raycasts in 16 directions).</summary>
            private float MostOpenYaw() => MostOpenYaw(_player.transform.position);

            private float MostOpenYaw(Vector3 from)
            {
                Vector3 chest = from + Vector3.up * 1.2f;
                float best = _player.Yaw, bestRoom = -1f;
                for (int i = 0; i < 16; i++)
                {
                    float yaw = i * 22.5f;
                    Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    float ahead = Physics.Raycast(chest, fwd, out var h1, 40f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? h1.distance : 40f;
                    float behind = Physics.Raycast(chest, -fwd, out var h2, 40f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? h2.distance : 40f;
                    float room = Mathf.Min(ahead, 25f) + Mathf.Min(behind, 12f) * 0.5f;
                    if (room > bestRoom) { bestRoom = room; best = yaw; }
                }
                return best;
            }

            // ------------------------------------------------------------------ sight clearance (11-29)
            // In ADS the rear sight sits a few cm in front of the eye. Whatever moves the gun toward the eye (recoil, move sway,
            // the walk cycle) can push it through the camera's near clip plane, which then cuts the sight open on screen
            // (user 11-29: "it still clips, while strafing or going back and shooting"). Every frame this finds the closest gun
            // surface inside the view: each triangle near the eye point is clipped to the view pyramid and its nearest point is
            // compared with the near plane.
            private sealed class ClipStats
            {
                public string gun, sight, name;
                public int frames, cut;
                public float nearest = float.MaxValue, nearestAt;          // mm, closest gun surface inside the view
                public string nearestPart = "-";
                public Vector3 nearestInGun;                               // that point in the gun's frame (mm)
                public float eyeMin = float.MaxValue, eyeMax = float.MinValue; // aim point depth in camera space (mm)
                public float towardEye;                                    // largest move of the gun toward the eye vs its ADS rest pose (mm)
                public Vector3 recoilMin, recoilMax;                       // Kinemation recoil translation (OutLoc, weapon bone space, mm)
                public float speed;
            }

            private sealed class ClipPart
            {
                public Mesh source;     // the mesh the cache was built from (the gun body swaps meshes when the sight changes)
                public bool skinned;
                public int bakeSpace;   // which matrix puts the baked vertices back in the world (see BakedToWorld)
                public Vector3[] local; // rigid parts: vertices in the renderer's space
                public int[] tris;      // triangles near the eye point only
                public int[] used;      // the vertices those triangles use
                public string how;      // how the vertices were read
            }

            private bool _clipSampling, _clipRestPhase, _clipHaveRest;
            private ClipStats _clip;
            private readonly List<ClipStats> _clipPhases = new List<ClipStats>();
            private readonly Dictionary<Renderer, ClipPart> _clipParts = new Dictionary<Renderer, ClipPart>();
            private readonly List<Vector3> _clipVerts = new List<Vector3>();
            private readonly StringBuilder _clipTrace = new StringBuilder();
            private readonly Vector3[] _polyA = new Vector3[16], _polyB = new Vector3[16];
            private Vector3[] _clipCam = new Vector3[0];
            private Mesh _clipBake;
            private Vector3 _clipRestGun, _clipRestSum;
            private int _clipRestN, _clipCutPhases, _clipShots;

            private IEnumerator ClearanceCheck(List<LR2Item> items, MethodInfo equip, Transform weaponBone)
            {
                var cam = _player.ViewCamera;
                Line($"--- sight clearance: closest gun surface inside the view vs the near clip plane ({cam.nearClipPlane * 1000f:0.0} mm), " +
                     $"vertical FOV {cam.fieldOfView:0.0}; cut = frames where the near plane cut into the gun on screen ---");
                _clipTrace.AppendLine("gun,sight,phase,t_ms,nearest_mm,part,pt_gun_x_mm,pt_gun_y_mm,pt_gun_z_mm,eye_z_mm,gun_x_mm,gun_y_mm,gun_z_mm," +
                                      "cam_root_x_mm,cam_root_y_mm,cam_root_z_mm,recoil_x_mm,recoil_y_mm,recoil_z_mm,aim_blend,fov,near_mm,speed,shot");
                float open = MostOpenYaw();
                foreach (string path in Prefabs)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) { Line($"missing {path}"); continue; }
                    var go = Instantiate(prefab, weaponBone, false);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.SetActive(false);
                    var gun = go.GetComponent<LR2Firearm>();
                    if (gun == null) { Destroy(go); continue; }
                    items.Insert(0, gun);
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(0.9f);
                    string gunName = Path.GetFileNameWithoutExtension(path).Replace("LR2_", "");
                    // iron sights get the full set of moves; each optic gets the short set
                    int[] sights = gun.HasUnifiedScopes ? new[] { 0, 1, 2, 3, 4, 5 } : new[] { -1 };
                    foreach (int sc in sights)
                    {
                        if (sc >= 0) gun.ApplyScopeChoice(sc);
                        string sight = sc >= 0 ? LR2Session.ScopeNames[sc].Split(' ')[0] : "IRON";
                        _clipParts.Clear();
                        yield return ClearanceTrials(gunName, sight, open, sc <= 0);
                    }
                    if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(0);
                    items.RemoveAt(0);
                    Destroy(go);
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(0.3f);
                }
                File.WriteAllText(Path.Combine(_outDir, "clip_trace.csv"), _clipTrace.ToString());

                Line("--- clearance summary: closest gun surface in view (mm) at ADS rest / worst while moving or firing in ADS, frames cut ---");
                var seen = new HashSet<string>();
                foreach (var p in _clipPhases)
                {
                    string key = p.gun + "|" + p.sight;
                    if (!seen.Add(key)) continue;
                    float rest = float.MaxValue, worst = float.MaxValue, hipWorst = float.MaxValue;
                    int cut = 0, frames = 0;
                    string worstPhase = "-";
                    foreach (var q in _clipPhases)
                    {
                        if (q.gun != p.gun || q.sight != p.sight) continue;
                        cut += q.cut;
                        frames += q.frames;
                        if (q.name == "ads_still") rest = q.nearest;
                        else if (q.name.StartsWith("hip")) hipWorst = Mathf.Min(hipWorst, q.nearest);
                        else if (q.nearest < worst) { worst = q.nearest; worstPhase = q.name; }
                    }
                    Line($"  {p.gun,-5} {p.sight,-6} rest {Mm(rest),6}  worst ADS {Mm(worst),6} ({worstPhase})  hip {Mm(hipWorst),6}  cut {cut}/{frames}");
                }
                Line($"Phases where the near plane cut into the gun: {_clipCutPhases}");
            }

            private static string Mm(float v) => v < float.MaxValue ? v.ToString("0.0", CultureInfo.InvariantCulture) : "-";

            private IEnumerator ClearanceTrials(string gunName, string sight, float open, bool full)
            {
                // Strafes and back/forward moves all travel along the most open direction, so no wall gets close (Kinemation's
                // collision layer pulls the gun back near walls, which is a different case).
                float strafeYaw = open - 90f, backYaw = open + 180f;
                SoldierInput C(float yaw, Vector2 move, bool aim, bool fire)
                {
                    var c = Cmd(move, aim: aim, fire: fire);
                    c.aimYaw = yaw;
                    return c;
                }
                _cmd = C(strafeYaw, Vector2.zero, true, false);
                float limit = Time.time + 3f;
                while (_player.AimBlend < 0.999f && Time.time < limit) yield return null;
                yield return Wait(1.0f);
                _clipHaveRest = false;
                yield return ClipPhase(gunName, sight, "ads_still", 0.8f, C(strafeYaw, Vector2.zero, true, false), true);
                yield return ClipPhase(gunName, sight, "ads_still_fire", 1.0f, C(strafeYaw, Vector2.zero, true, true));
                yield return ClipPhase(gunName, sight, "ads_right_fire", 1.4f, C(strafeYaw, Vector2.right, true, true));
                yield return ClipPhase(gunName, sight, "ads_left_fire", 1.4f, C(strafeYaw, Vector2.left, true, true));
                if (full)
                {
                    yield return ClipPhase(gunName, sight, "ads_right_nofire", 1.2f, C(strafeYaw, Vector2.right, true, false));
                    yield return ClipPhase(gunName, sight, "ads_left_nofire", 1.2f, C(strafeYaw, Vector2.left, true, false));
                    // quick left-right strafing while firing (direction flips every 0.35 s)
                    if (_player.ActiveFirearm != null) _player.ActiveFirearm.RefillAmmo();
                    StartClipPhase(gunName, sight, "ads_adad_fire");
                    while (Time.time - _phaseStart < 2.1f)
                    {
                        int k = Mathf.FloorToInt((Time.time - _phaseStart) / 0.35f);
                        _cmd = C(strafeYaw, k % 2 == 0 ? Vector2.right : Vector2.left, true, true);
                        yield return null;
                    }
                    EndClipPhase();
                    _cmd = C(strafeYaw, Vector2.zero, false, false);
                    yield return Wait(0.6f);
                    // going into ADS: Kinemation's aiming motion pushes the gun along the barrel as it comes up
                    yield return ClipPhase(gunName, sight, "adsin_still", 0.6f, C(strafeYaw, Vector2.zero, true, false));
                    _cmd = C(strafeYaw, Vector2.zero, false, false);
                    yield return Wait(0.6f);
                    yield return ClipPhase(gunName, sight, "hip_right_fire", 1.0f, C(strafeYaw, Vector2.right, false, true));
                    yield return ClipPhase(gunName, sight, "hip_left_fire", 1.0f, C(strafeYaw, Vector2.left, false, true));
                }
                // turn so that backing up runs along the open direction, then settle in ADS again
                _cmd = C(backYaw, Vector2.zero, true, false);
                yield return Wait(1.4f);
                yield return ClipPhase(gunName, sight, "ads_back_fire", 1.4f, C(backYaw, Vector2.down, true, true));
                yield return ClipPhase(gunName, sight, "ads_fwd_fire", 1.4f, C(backYaw, Vector2.up, true, true));
                if (full)
                {
                    yield return ClipPhase(gunName, sight, "ads_back_nofire", 1.2f, C(backYaw, Vector2.down, true, false));
                    yield return ClipPhase(gunName, sight, "ads_fwd_nofire", 1.2f, C(backYaw, Vector2.up, true, false));
                    Vector2 diag = new Vector2(1f, -1f).normalized;
                    yield return ClipPhase(gunName, sight, "ads_backright_fire", 1.2f, C(backYaw, diag, true, true));
                    yield return ClipPhase(gunName, sight, "ads_fwdleft_fire", 1.2f, C(backYaw, -diag, true, true));
                    _cmd = C(backYaw, Vector2.zero, false, false);
                    yield return Wait(0.6f);
                    yield return ClipPhase(gunName, sight, "hip_back_fire", 1.0f, C(backYaw, Vector2.down, false, true));
                    yield return ClipPhase(gunName, sight, "hip_fwd_fire", 1.0f, C(backYaw, Vector2.up, false, true));
                    // into ADS while backing up and firing from the hip, then the same walking forward (back to the start)
                    if (_player.ActiveFirearm != null) _player.ActiveFirearm.RefillAmmo();
                    _cmd = C(backYaw, Vector2.down, false, true);
                    yield return Wait(0.35f);
                    yield return ClipPhase(gunName, sight, "adsin_back_fire", 0.8f, C(backYaw, Vector2.down, true, true));
                    _cmd = C(backYaw, Vector2.up, false, true);
                    yield return Wait(0.5f);
                    yield return ClipPhase(gunName, sight, "adsin_fwd_fire", 0.8f, C(backYaw, Vector2.up, true, true));
                }
                _cmd = C(backYaw, Vector2.zero, false, false);
                _yaw = backYaw;
                yield return Wait(0.5f);
            }

            private void StartClipPhase(string gunName, string sight, string name)
            {
                _clip = new ClipStats { gun = gunName, sight = sight, name = name };
                _clipPhases.Add(_clip);
                _phaseStart = Time.time;
                _clipSampling = true;
            }

            private void EndClipPhase()
            {
                _clipSampling = false;
                var s = _clip;
                if (s.cut > 0) _clipCutPhases++;
                string eye = s.eyeMin < float.MaxValue ? $"{s.eyeMin:0.0}..{s.eyeMax:0.0}" : "-";
                Line($"  {s.gun,-5} {s.sight,-6} {s.name,-18} nearest {Mm(s.nearest),6} mm (+{s.nearestAt:0.00}s {s.nearestPart} at " +
                     $"{s.nearestInGun.ToString("F0")} mm in gun)  cut {s.cut}/{s.frames}  eye z {eye} mm  gun toward eye {s.towardEye:0.0} mm  " +
                     $"recoil z {s.recoilMin.z:0.0}..{s.recoilMax.z:0.0} mm  speed {s.speed:0.0}");
            }

            private IEnumerator ClipPhase(string gunName, string sight, string name, float seconds, SoldierInput cmd, bool rest = false)
            {
                if (_player.ActiveFirearm != null) _player.ActiveFirearm.RefillAmmo();
                _cmd = cmd;
                _clipRestPhase = rest;
                _clipRestSum = Vector3.zero;
                _clipRestN = 0;
                StartClipPhase(gunName, sight, name);
                while (Time.time - _phaseStart < seconds) yield return null;
                EndClipPhase();
                _clipRestPhase = false;
                if (rest && _clipRestN > 0)
                {
                    _clipRestGun = _clipRestSum / _clipRestN;
                    _clipHaveRest = true;
                }
            }

            private void SampleClearance()
            {
                var s = _clip;
                var gun = _player.ActiveFirearm;
                var cam = _player.ViewCamera;
                if (s == null || gun == null || cam == null || _player.IsDead) return;
                var item = gun.transform;
                var ap = gun.ActiveAimPointTransform;
                var camT = cam.transform;
                float nearest = NearestGunSurface(cam, item, ap, out string part, out Vector3 ptCam);
                Vector3 gunCam = camT.InverseTransformPoint(item.position);
                float eyeZ = ap != null ? camT.InverseTransformPoint(ap.position).z * 1000f : float.NaN;
                Vector3 camRoot = _player.transform.InverseTransformPoint(camT.position);
                Vector3 recoil = _player.RecoilAnimation != null ? _player.RecoilAnimation.OutLoc * 1000f : Vector3.zero;
                bool shot = gun.AmmoInMagazine != _lastAmmoSeen;
                _lastAmmoSeen = gun.AmmoInMagazine;
                float speed = _player.Movement.Velocity.magnitude;
                Vector3 ptGun = Vector3.zero;

                if (s.frames == 0) { s.recoilMin = recoil; s.recoilMax = recoil; }
                s.frames++;
                s.speed = Mathf.Max(s.speed, speed);
                if (nearest < float.MaxValue)
                {
                    ptGun = item.InverseTransformPoint(camT.TransformPoint(ptCam)) * 1000f;
                    float mm = nearest * 1000f;
                    if (mm < s.nearest)
                    {
                        s.nearest = mm;
                        s.nearestAt = Time.time - _phaseStart;
                        s.nearestPart = part;
                        s.nearestInGun = ptGun;
                    }
                    if (nearest < cam.nearClipPlane)
                    {
                        s.cut++;
                        if (s.cut == 1 && _clipShots < 30)
                        {
                            _clipShots++;
                            Capture(cam, $"clip_{s.gun}_{s.sight}_{s.name}", null);
                        }
                    }
                }
                if (s.name == "ads_still" && s.frames == 10) Capture(cam, $"clip_{s.gun}_{s.sight}_rest", null);
                if (_player.AimBlend > 0.95f && !float.IsNaN(eyeZ))
                {
                    s.eyeMin = Mathf.Min(s.eyeMin, eyeZ);
                    s.eyeMax = Mathf.Max(s.eyeMax, eyeZ);
                }
                if (_clipRestPhase) { _clipRestSum += gunCam; _clipRestN++; }
                else if (_clipHaveRest && _player.AimBlend > 0.95f) s.towardEye = Mathf.Max(s.towardEye, (_clipRestGun.z - gunCam.z) * 1000f);
                s.recoilMin = Vector3.Min(s.recoilMin, recoil);
                s.recoilMax = Vector3.Max(s.recoilMax, recoil);

                var c = CultureInfo.InvariantCulture;
                _clipTrace.AppendLine(string.Join(",", s.gun, s.sight, s.name, ((Time.time - _phaseStart) * 1000f).ToString("0", c),
                    nearest < float.MaxValue ? (nearest * 1000f).ToString("0.0", c) : "", part,
                    ptGun.x.ToString("0.0", c), ptGun.y.ToString("0.0", c), ptGun.z.ToString("0.0", c),
                    float.IsNaN(eyeZ) ? "" : eyeZ.ToString("0.0", c),
                    (gunCam.x * 1000f).ToString("0.0", c), (gunCam.y * 1000f).ToString("0.0", c), (gunCam.z * 1000f).ToString("0.0", c),
                    (camRoot.x * 1000f).ToString("0.0", c), (camRoot.y * 1000f).ToString("0.0", c), (camRoot.z * 1000f).ToString("0.0", c),
                    recoil.x.ToString("0.0", c), recoil.y.ToString("0.0", c), recoil.z.ToString("0.0", c),
                    _player.AimBlend.ToString("0.000", c), cam.fieldOfView.ToString("0.0", c), (cam.nearClipPlane * 1000f).ToString("0.0", c),
                    speed.ToString("0.00", c), shot ? "1" : "0"));
            }

            /// <summary>Depth (m) of the closest gun surface inside the camera's view pyramid, or float.MaxValue.</summary>
            private float NearestGunSurface(Camera cam, Transform item, Transform ap, out string part, out Vector3 ptCam)
            {
                part = "-";
                ptCam = Vector3.zero;
                float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * cam.aspect;
                Matrix4x4 worldToCam = cam.transform.worldToLocalMatrix;
                float best = float.MaxValue;
                foreach (var r in item.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                    if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || (cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                    var p = ClipPartFor(r, item, ap);
                    if (p == null || p.tris.Length == 0) continue;
                    Matrix4x4 toCam;
                    int count;
                    if (p.skinned)
                    {
                        var smr = (SkinnedMeshRenderer)r;
                        smr.BakeMesh(_clipBake, true);
                        _clipBake.GetVertices(_clipVerts);
                        count = _clipVerts.Count;
                        toCam = worldToCam * BakedToWorld(smr, p.bakeSpace);
                    }
                    else
                    {
                        count = p.local.Length;
                        toCam = worldToCam * r.localToWorldMatrix;
                    }
                    if (_clipCam.Length < count) _clipCam = new Vector3[count];
                    foreach (int i in p.used)
                        if (i < count) _clipCam[i] = toCam.MultiplyPoint3x4(p.skinned ? _clipVerts[i] : p.local[i]);
                    for (int t = 0; t + 2 < p.tris.Length; t += 3)
                    {
                        if (p.tris[t] >= count || p.tris[t + 1] >= count || p.tris[t + 2] >= count) continue;
                        float z = ClipMinZ(_clipCam[p.tris[t]], _clipCam[p.tris[t + 1]], _clipCam[p.tris[t + 2]], tanH, tanV, out Vector3 at);
                        if (z < best) { best = z; part = r.name; ptCam = at; }
                    }
                }
                return best;
            }

            /// <summary>Caches the triangles of <paramref name="r"/> within reach of the eye point (rebuilt when the renderer swaps mesh).</summary>
            private ClipPart ClipPartFor(Renderer r, Transform item, Transform ap)
            {
                var mf = r is SkinnedMeshRenderer ? null : r.GetComponent<MeshFilter>();
                Mesh source = r is SkinnedMeshRenderer smr0 ? smr0.sharedMesh : (mf != null ? mf.sharedMesh : null);
                if (source == null) return null;
                if (_clipParts.TryGetValue(r, out var cached) && cached.source == source) return cached;
                if (_clipBake == null) _clipBake = new Mesh { name = "LR2AimGrip_ClipBake" };
                var p = new ClipPart { source = source, skinned = r is SkinnedMeshRenderer, tris = new int[0], used = new int[0] };
                _clipParts[r] = p;
                Vector3[] verts;
                int[] tris;
                Matrix4x4 toItem;
                if (p.skinned)
                {
                    var smr = (SkinnedMeshRenderer)r;
                    smr.BakeMesh(_clipBake, true);
                    verts = _clipBake.vertices;
                    tris = _clipBake.triangles;
                    p.bakeSpace = PickBakeSpace(smr, verts, out float boundsErr);
                    toItem = item.worldToLocalMatrix * BakedToWorld(smr, p.bakeSpace);
                    p.how = $"baked each frame, space {p.bakeSpace}, bounds off by {boundsErr * 1000f:0} mm";
                }
                else
                {
                    if (!ReadRigid(source, out verts, out tris, out p.how))
                    {
                        Line($"    part {r.name}: cannot read its mesh ({p.how}); not measured");
                        return p;
                    }
                    p.local = verts;
                    toItem = item.worldToLocalMatrix * r.localToWorldMatrix;
                }
                // keep triangles near the eye point: 5 cm behind it to 25 cm in front, 8 cm either side and up/down
                Vector3 eye = ap != null ? item.InverseTransformPoint(ap.position) : Vector3.zero;
                var keep = new List<int>();
                var used = new HashSet<int>();
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    bool near = false;
                    for (int k = 0; k < 3 && !near; k++)
                    {
                        Vector3 v = toItem.MultiplyPoint3x4(verts[tris[t + k]]) - eye;
                        near = v.z > -0.05f && v.z < 0.25f && Mathf.Abs(v.x) < 0.08f && Mathf.Abs(v.y) < 0.08f;
                    }
                    if (!near) continue;
                    for (int k = 0; k < 3; k++) { keep.Add(tris[t + k]); used.Add(tris[t + k]); }
                }
                p.tris = keep.ToArray();
                p.used = new List<int>(used).ToArray();
                Line($"    part {r.name} ({p.how}): {p.tris.Length / 3} of {tris.Length / 3} triangles within reach of the eye point");
                return p;
            }

            /// <summary>
            /// Matrix from BakeMesh output to world. Whether the renderer's Transform scale is in the baked vertices depends on
            /// the case (the MK18, AK-74N, FAL and MK23 bodies hang on 100x-scaled transforms, the AK-12 on 1x), so the space is
            /// picked once per part by matching the renderer's world bounds (PickBakeSpace).
            /// </summary>
            private static Matrix4x4 BakedToWorld(SkinnedMeshRenderer smr, int space)
            {
                var t = smr.transform;
                if (space == 1) return t.localToWorldMatrix;
                if (space == 2)
                {
                    Vector3 s = t.lossyScale;
                    return Matrix4x4.TRS(t.position, t.rotation, new Vector3(1f / s.x, 1f / s.y, 1f / s.z));
                }
                return Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
            }

            private static int PickBakeSpace(SkinnedMeshRenderer smr, Vector3[] verts, out float error)
            {
                Bounds target = smr.bounds;
                int best = 0;
                error = float.MaxValue;
                if (verts == null || verts.Length == 0) return best;
                for (int space = 0; space < 3; space++)
                {
                    var m = BakedToWorld(smr, space);
                    var b = new Bounds(m.MultiplyPoint3x4(verts[0]), Vector3.zero);
                    for (int i = 1; i < verts.Length; i += 5) b.Encapsulate(m.MultiplyPoint3x4(verts[i]));
                    float err = (b.center - target.center).magnitude + (b.size - target.size).magnitude;
                    if (err < error) { error = err; best = space; }
                }
                return best;
            }

            /// <summary>
            /// Vertices and triangles of a rigid part. Play mode refuses scripts direct access to a mesh that is not Read/Write
            /// enabled, but a skinned renderer bakes any mesh (the pose check bakes the gun bodies the same way), so the part is
            /// baked through a temporary one.
            /// </summary>
            private static bool ReadRigid(Mesh mesh, out Vector3[] verts, out int[] tris, out string how)
            {
                verts = null;
                tris = null;
                if (mesh.isReadable)
                {
                    verts = mesh.vertices;
                    tris = mesh.triangles;
                    how = "readable";
                    return true;
                }
                how = "baked once";
                var go = new GameObject("LR2AimGrip_RigidBake") { hideFlags = HideFlags.HideAndDontSave };
                var copy = new Mesh();
                try
                {
                    var smr = go.AddComponent<SkinnedMeshRenderer>();
                    smr.sharedMesh = mesh;
                    smr.BakeMesh(copy, false);
                    if (copy.vertexCount > 0 && copy.isReadable)
                    {
                        verts = copy.vertices;
                        tris = copy.triangles;
                    }
                    else how = "bake returned no vertices";
                }
                catch (Exception e) { how = "bake failed: " + e.Message; }
                finally
                {
                    UnityEngine.Object.Destroy(copy);
                    UnityEngine.Object.Destroy(go);
                }
                return verts != null && verts.Length > 0;
            }

            /// <summary>Clips a camera-space triangle to the view pyramid and returns the depth of its nearest remaining point.</summary>
            private float ClipMinZ(Vector3 a, Vector3 b, Vector3 c, float tanH, float tanV, out Vector3 at)
            {
                at = default;
                var src = _polyA;
                var dst = _polyB;
                src[0] = a; src[1] = b; src[2] = c;
                int n = 3;
                for (int plane = 0; plane < 4 && n > 0; plane++)
                {
                    int m = 0;
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 p = src[i], q = src[i + 1 == n ? 0 : i + 1];
                        float dp = PyramidSide(p, plane, tanH, tanV), dq = PyramidSide(q, plane, tanH, tanV);
                        if (dp >= 0f) dst[m++] = p;
                        if ((dp >= 0f) != (dq >= 0f)) dst[m++] = p + (q - p) * (dp / (dp - dq));
                    }
                    n = m;
                    var swap = src; src = dst; dst = swap;
                }
                float best = float.MaxValue;
                for (int i = 0; i < n; i++)
                    if (src[i].z < best) { best = src[i].z; at = src[i]; }
                return best;
            }

            private static float PyramidSide(Vector3 p, int plane, float tanH, float tanV)
            {
                switch (plane)
                {
                    case 0: return p.z * tanH - p.x;
                    case 1: return p.z * tanH + p.x;
                    case 2: return p.z * tanV - p.y;
                    default: return p.z * tanV + p.y;
                }
            }

            // ------------------------------------------------------------------ bot gun jerk (B182, 11-29)
            // The AI-view killcam looks through the killing bot's eyes: the camera keeps the bot's aim angles while the gun replays
            // its recorded pose (KillcamDirector). This measures, on a live bot, how far its gun points off that aim line while it
            // fires and while it is hit from the front (HitReactions bends the robot's chest away from the hit; the gun hangs from
            // the head, so it turns with the chest). Pass 1 uses the soldier as built, pass 2 the flinch strength before B182.
            private sealed class BotDriver : ISoldierInputSource
            {
                public SoldierInput cmd;
                public void GetInput(SoldierController s, ref SoldierInput input) => input = cmd;
            }

            private SoldierController _jerkBot;
            private BotDriver _jerkDriver;
            private bool _jerkSampling, _jerkCollectBase, _jerkInRise;
            private string _jerkPass = "", _jerkPhase = "";
            private float _jerkBaseHip, _jerkBaseAds, _jerkBaseSum, _jerkMax, _jerkMaxAt, _jerkFlinchMax, _jerkLastHit = -10f;
            private int _jerkBaseN, _jerkEvents, _jerkAmmo = -1;
            private readonly List<Vector2> _jerkRecent = new List<Vector2>(); // (time, pitch) over the last 0.15 s
            private readonly StringBuilder _jerkTrace = new StringBuilder();

            private IEnumerator BotJerkCheck()
            {
                Line("--- bot gun vs its own aim line (what the AI-view killcam shows): firing, hit from the front, both ---");
                foreach (var b in FindObjectsByType<BotController>())
                {
                    var s = b.GetComponent<SoldierController>();
                    if (s != null && !s.IsDead && s.ActiveFirearm != null) { _jerkBot = s; break; }
                }
                if (_jerkBot == null)
                {
                    Line("FAIL: no armed bot in the scene");
                    _errors++;
                    yield break;
                }
                _jerkDriver = new BotDriver();
                _jerkBot.InputSource = _jerkDriver;
                float yaw = MostOpenYaw(_jerkBot.transform.position);
                var flinch = _jerkBot.GetComponent<HitReactions>();
                _jerkTrace.AppendLine("pass,phase,t_ms,pitch_up_deg,yaw_off_deg,flinch_deg,aim_blend,hit,shot");
                Line($"bot={_jerkBot.name} gun={_jerkBot.ActiveFirearm.name} flinch as built: {(flinch != null ? flinch.Describe() : "none")}");
                yield return JerkPasses("as built", yaw);
                if (flinch != null)
                {
                    flinch.SetStrength(28f, 16f); // the values before B182
                    Line($"  flinch set to the pre-B182 values for comparison: {flinch.Describe()}");
                    yield return JerkPasses("pre-B182 flinch", yaw);
                    flinch.SetStrength(HitReactions.RobotMaxAngle, HitReactions.RobotDegreesPer25Damage);
                }
                File.WriteAllText(Path.Combine(_outDir, "botjerk_trace.csv"), _jerkTrace.ToString());
            }

            private IEnumerator JerkPasses(string pass, float yaw)
            {
                SoldierInput B(bool aim, bool fire)
                {
                    var c = SoldierInput.Empty;
                    c.absoluteLook = true;
                    c.aimYaw = yaw;
                    c.aimPitch = 0f;
                    c.aim = aim;
                    c.fire = fire;
                    return c;
                }
                _jerkDriver.cmd = B(false, false);
                yield return Wait(1.0f);
                yield return JerkPhase(pass, "hip_still", 0.8f, B(false, false), 0f, true);
                yield return JerkPhase(pass, "hip_fire", 1.5f, B(false, true), 0f);
                _jerkDriver.cmd = B(false, false);
                yield return Wait(0.8f);
                yield return JerkPhase(pass, "hip_hits", 2.0f, B(false, false), 0.35f);
                _jerkDriver.cmd = B(true, false);
                yield return Wait(0.9f);
                yield return JerkPhase(pass, "ads_still", 0.8f, B(true, false), 0f, true);
                yield return JerkPhase(pass, "ads_fire", 1.5f, B(true, true), 0f);
                _jerkDriver.cmd = B(true, false);
                yield return Wait(0.8f);
                yield return JerkPhase(pass, "ads_hits", 2.0f, B(true, false), 0.35f);
                yield return JerkPhase(pass, "ads_fire_hits", 2.0f, B(true, true), 0.35f);
                _jerkDriver.cmd = B(false, false);
                yield return Wait(0.6f);
            }

            private IEnumerator JerkPhase(string pass, string name, float seconds, SoldierInput cmd, float hitEvery, bool baseline = false)
            {
                if (_jerkBot.ActiveFirearm != null) _jerkBot.ActiveFirearm.RefillAmmo();
                _jerkDriver.cmd = cmd;
                _jerkPass = pass;
                _jerkPhase = name;
                _jerkMax = float.MinValue;
                _jerkMaxAt = 0f;
                _jerkFlinchMax = 0f;
                _jerkEvents = 0;
                _jerkInRise = false;
                _jerkRecent.Clear();
                _jerkCollectBase = baseline;
                _jerkBaseSum = 0f;
                _jerkBaseN = 0;
                _phaseStart = Time.time;
                _jerkSampling = true;
                float nextHit = hitEvery > 0f ? Time.time + 0.1f : float.MaxValue;
                while (Time.time - _phaseStart < seconds)
                {
                    if (Time.time >= nextHit && !_jerkBot.IsDead)
                    {
                        nextHit += hitEvery;
                        HitFromFront(_jerkBot, 30f);
                    }
                    yield return null;
                }
                _jerkSampling = false;
                if (baseline && _jerkBaseN > 0)
                {
                    float b = _jerkBaseSum / _jerkBaseN;
                    if (name.StartsWith("ads")) _jerkBaseAds = b; else _jerkBaseHip = b;
                    Line($"  [{pass}] {name,-14} gun pitch over the aim line at rest: {b:+0.0;-0.0} deg");
                    yield break;
                }
                Line($"  [{pass}] {name,-14} gun up to {(_jerkMax > float.MinValue ? _jerkMax : 0f):+0.0;-0.0} deg over its rest pitch (+{_jerkMaxAt:0.00}s), " +
                     $"jerks (> 5 deg up within 0.15 s): {_jerkEvents}, chest flinch max {_jerkFlinchMax:0.0} deg");
            }

            /// <summary>A 30-damage rifle round into the chest from straight ahead; the bot is healed right after.</summary>
            private void HitFromFront(SoldierController bot, float damage)
            {
                var info = new DamageInfo
                {
                    amount = damage,
                    type = DamageType.Bullet,
                    zone = HitZone.UpperTorso,
                    attacker = _player != null ? _player.GetComponent<Combatant>() : null,
                    point = bot.transform.position + Vector3.up * 1.35f,
                    direction = -bot.transform.forward, // the round travels from the bot's front toward its back
                    distance = 15f,
                };
                bot.Health.ApplyDamage(ref info);
                bot.Health.Heal(damage);
                _jerkLastHit = Time.time;
            }

            private void SampleBotJerk()
            {
                var s = _jerkBot;
                if (s == null || s.IsDead || s.ActiveFirearm == null) return;
                Quaternion aim = Quaternion.Euler(s.Pitch, s.Yaw, 0f);
                Vector3 local = Quaternion.Inverse(aim) * s.ActiveFirearm.transform.forward;
                float pitchUp = Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg;
                float yawOff = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                var hr = s.GetComponent<HitReactions>();
                float flinch = hr != null ? Quaternion.Angle(Quaternion.identity, hr.SpineFlinch) : 0f;
                float t = Time.time;
                bool shot = s.ActiveFirearm.AmmoInMagazine != _jerkAmmo;
                _jerkAmmo = s.ActiveFirearm.AmmoInMagazine;
                if (_jerkCollectBase) { _jerkBaseSum += pitchUp; _jerkBaseN++; }
                else
                {
                    float rel = pitchUp - (_jerkPhase.StartsWith("ads") ? _jerkBaseAds : _jerkBaseHip);
                    if (rel > _jerkMax) { _jerkMax = rel; _jerkMaxAt = t - _phaseStart; }
                }
                _jerkFlinchMax = Mathf.Max(_jerkFlinchMax, flinch);
                // a jerk: the gun rises more than 5 deg within 0.15 s (counted once per rise)
                _jerkRecent.Add(new Vector2(t, pitchUp));
                while (_jerkRecent.Count > 0 && t - _jerkRecent[0].x > 0.15f) _jerkRecent.RemoveAt(0);
                float low = pitchUp;
                foreach (var v in _jerkRecent) low = Mathf.Min(low, v.y);
                bool rising = pitchUp - low > 5f;
                if (rising && !_jerkInRise && !_jerkCollectBase) _jerkEvents++;
                _jerkInRise = rising;
                var c = CultureInfo.InvariantCulture;
                _jerkTrace.AppendLine(string.Join(",", _jerkPass, _jerkPhase, ((t - _phaseStart) * 1000f).ToString("0", c), pitchUp.ToString("0.00", c),
                    yawOff.ToString("0.00", c), flinch.ToString("0.00", c), s.AimBlend.ToString("0.00", c), t - _jerkLastHit < 0.02f ? "1" : "0", shot ? "1" : "0"));
            }

            // ------------------------------------------------------------------ ADS timing (11-26)
            private struct AdsSample
            {
                public float t;           // s since the press (or release) was issued
                public bool aiming, canFire;
                public Vector2 farPx;     // sight line at 25 m, px from screen centre (the angle of the sight)
                public Vector2 nearPx;    // sight line 0.25 m past the eye point (lateral offset of the sight picture)
                public float fov, blend, kinW;
                public Vector3 gunPos;    // item in camera space (m)
                public Quaternion gunRot;
                public Vector3 camRoot, gunRoot; // camera and item in the soldier's root space (m): which of the two is moving
                public float sightVsCamDeg;      // full rotation between the active sight and the camera (0 in ADS)
            }

            private readonly List<AdsSample> _adsSamples = new List<AdsSample>();
            private readonly StringBuilder _adsTrace = new StringBuilder();
            private bool _adsSampling;
            private float _adsT0;
            private float _lastTrialYaw = float.NaN;

            /// <summary>
            /// How long ADS really takes, per gun: from the frame the aim button is pressed until the sight is on target
            /// (first within 10 px of where it comes to rest) and until it stays there, from standing and out of a sprint in
            /// both directions, plus the zoom, the way back to the hip pose, and a trial that reverses ADS half way in both
            /// directions to check the gun never jumps. 1080p pixels. The resting point drifts slowly with the idle head motion
            /// (a few px), so thresholds tighter than 10 px measure that drift, not the ADS.
            /// </summary>
            private IEnumerator AdsTimingCheck(List<LR2Item> items, MethodInfo equip, Transform weaponBone)
            {
                Line("--- ADS timing (ms from the press; onTarget = sight first within 10 px of its resting point, stays10 = within 10 px from then on; rebound = rise after onTarget; maxFrame = longest frame) ---");
                _yaw = MostOpenYaw();
                // phase "in": a/b = sight line at 25 m / at 0.25 m, px from its resting point; phase "out": a/b = gun offset from its hip pose, mm / deg
                _adsTrace.AppendLine("gun,sight,trial,phase,t_ms,a,b,fov,blend,kin_w,aiming,can_fire,cam_x_mm,cam_y_mm,cam_z_mm,gun_x_mm,gun_y_mm,gun_z_mm");
                int trial = 0;
                foreach (string path in Prefabs)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) { Line($"missing {path}"); continue; }
                    var go = Instantiate(prefab, weaponBone, false);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.SetActive(false);
                    var gun = go.GetComponent<LR2Firearm>();
                    if (gun == null) { Destroy(go); continue; }
                    items.Insert(0, gun);
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(0.9f);
                    string gunName = Path.GetFileNameWithoutExtension(path).Replace("LR2_", "");
                    Line($"  {gunName}: adsTime {gun.EffectiveAdsTime * 1000f:0} ms");
                    int[] sights = gun.HasUnifiedScopes ? new[] { 0, 2 } : new[] { -1 };
                    foreach (int sc in sights)
                    {
                        if (sc >= 0) gun.ApplyScopeChoice(sc);
                        string sight = sc >= 0 ? LR2Session.ScopeNames[sc].Split(' ')[0] : "IRON";
                        yield return AdsTrial(gunName, sight, false, trial++);
                    }
                    if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(0);
                    // out of a sprint both ways (forward, then back towards the start), so direction is not tied to the gun
                    yield return AdsTrial(gunName, "IRON", true, trial++, false);
                    yield return AdsTrial(gunName, "IRON", true, trial++, true);
                    yield return AdsReversalTrial(gunName);
                    items.RemoveAt(0);
                    Destroy(go);
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(0.3f);
                }
                // Prone crawl trials last, so going prone and standing up never changes the idle state the other guns'
                // standing trials start from.
                foreach (string path in Prefabs)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) continue;
                    var go = Instantiate(prefab, weaponBone, false);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.SetActive(false);
                    var gun = go.GetComponent<LR2Firearm>();
                    if (gun == null) { Destroy(go); continue; }
                    items.Insert(0, gun);
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(0.9f);
                    if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(0);
                    yield return AdsCrawlTrial(Path.GetFileNameWithoutExtension(path).Replace("LR2_", ""));
                    items.RemoveAt(0);
                    Destroy(go);
                    equip.Invoke(_player, new object[] { 0 });
                    yield return Wait(0.3f);
                }
                File.WriteAllText(Path.Combine(_outDir, "ads_trace.csv"), _adsTrace.ToString());
            }

            private IEnumerator AdsTrial(string gunName, string sight, bool fromSprint, int trial, bool reverse = false)
            {
                float yaw = _yaw + (reverse ? 180f : 0f);
                SoldierInput Still(bool aim) { var c = Cmd(aim: aim); c.aimYaw = yaw; return c; }
                _cmd = Still(false);
                // After a turn, Kinemation's turn layer swings the body round for about a second and the camera slides
                // ~6 cm with it; a trial started inside that measured the turn, not the ADS. Let it finish first.
                bool turned = float.IsNaN(_lastTrialYaw) || Mathf.Abs(Mathf.DeltaAngle(_lastTrialYaw, yaw)) > 1f;
                _lastTrialYaw = yaw;
                yield return Wait(turned ? 2.2f : 0.8f);
                Vector3 hipPos = default;
                Quaternion hipRot = default;
                float hipFov = 0f;
                yield return AtFrameEnd(() => { HipPose(out hipPos, out hipRot); hipFov = _player.ViewCamera.fieldOfView; });
                if (fromSprint)
                {
                    var run = Cmd(Vector2.up, sprint: true);
                    run.aimYaw = yaw;
                    _cmd = run;
                    float giveUp = Time.time + 2f;
                    while (!_player.IsSprinting && Time.time < giveUp) yield return null;
                    yield return Wait(0.7f);
                    if (!_player.IsSprinting) Line($"  {gunName} sprint trial: the soldier never sprinted");
                }

                string trialName = fromSprint ? (reverse ? "sprintR" : "sprint") : "stand";
                // ADS in: hold the button 1.0 s (the last 0.25 s is the resting point)
                _adsSamples.Clear();
                _cmd = Still(true);
                _adsT0 = Time.time;
                _adsSampling = true;
                yield return Wait(1.0f);
                _adsSampling = false;
                var inSamples = new List<AdsSample>(_adsSamples);

                // ADS out
                _adsSamples.Clear();
                _cmd = Still(false);
                _adsT0 = Time.time;
                _adsSampling = true;
                yield return Wait(0.8f);
                _adsSampling = false;
                var outSamples = new List<AdsSample>(_adsSamples);

                ReportAdsTrial(gunName, sight, trialName, inSamples, outSamples, hipPos, hipRot, hipFov);
            }

            private float _plainPeakMm, _plainPeakDeg;

            /// <summary>Fastest the gun moves relative to the camera between two samples (mm/s and deg/s).</summary>
            private static void AdsPeakSpeed(List<AdsSample> samples, out float mmPerS, out float degPerS)
            {
                mmPerS = degPerS = 0f;
                for (int i = 1; i < samples.Count; i++)
                {
                    float dt = samples[i].t - samples[i - 1].t;
                    if (dt <= 0.0001f) continue;
                    mmPerS = Mathf.Max(mmPerS, (samples[i].gunPos - samples[i - 1].gunPos).magnitude * 1000f / dt);
                    degPerS = Mathf.Max(degPerS, Quaternion.Angle(samples[i].gunRot, samples[i - 1].gunRot) / dt);
                }
            }

            /// <summary>
            /// Prone, crawl forward for a second, then aim while stopping: the gun comes up from the crawl carry (60-80 deg off
            /// the sight). Reports how long it takes and how fast the gun turns (it whipped in at up to 15 deg per frame).
            /// </summary>
            private IEnumerator AdsCrawlTrial(string gunName)
            {
                float yaw = _yaw;
                SoldierInput Still(bool aim) { var c = Cmd(aim: aim); c.aimYaw = yaw; return c; }
                _cmd = Still(false);
                bool turned = float.IsNaN(_lastTrialYaw) || Mathf.Abs(Mathf.DeltaAngle(_lastTrialYaw, yaw)) > 1f;
                _lastTrialYaw = yaw;
                yield return Wait(turned ? 2.2f : 0.8f);
                var down = Still(false); down.prone = true;
                _cmd = down;
                yield return null;
                _cmd = Still(false);
                yield return Wait(1.5f);
                if (!_player.IsProning) { Line($"  {gunName} crawl trial: the soldier did not go prone"); yield break; }
                var crawl = Cmd(Vector2.up);
                crawl.aimYaw = yaw;
                _cmd = crawl;
                yield return Wait(1.0f);
                float fov0 = _player.ViewCamera.fieldOfView;

                _adsSamples.Clear();
                _cmd = Still(true);
                _adsT0 = Time.time;
                _adsSampling = true;
                yield return Wait(1.0f);
                _adsSampling = false;
                var inSamples = new List<AdsSample>(_adsSamples);
                _adsSamples.Clear();
                _cmd = Still(false);
                _adsT0 = Time.time;
                _adsSampling = true;
                yield return Wait(0.8f);
                _adsSampling = false;
                var outSamples = new List<AdsSample>(_adsSamples);
                Vector3 restPos = outSamples.Count > 0 ? outSamples[outSamples.Count - 1].gunPos : default;
                Quaternion restRot = outSamples.Count > 0 ? outSamples[outSamples.Count - 1].gunRot : Quaternion.identity;
                ReportAdsTrial(gunName, "IRON", "crawl", inSamples, outSamples, restPos, restRot, fov0);

                var up = Still(false); up.prone = true;
                _cmd = up;
                yield return null;
                _cmd = Still(false);
                yield return Wait(1.8f);
            }

            /// <summary>
            /// Presses and releases ADS half way through each transition (in, then out) and compares the gun's top speed with
            /// a plain hip-to-ADS move. LR2Firearm.SetAdsCurve rebuilds Kinemation's ADS curve through the current point on
            /// every press and release; a jump there would show as a speed spike far above the plain move.
            /// </summary>
            private IEnumerator AdsReversalTrial(string gunName)
            {
                float yaw = _yaw;
                SoldierInput Still(bool aim) { var c = Cmd(aim: aim); c.aimYaw = yaw; return c; }
                _cmd = Still(false);
                bool turned = float.IsNaN(_lastTrialYaw) || Mathf.Abs(Mathf.DeltaAngle(_lastTrialYaw, yaw)) > 1f;
                _lastTrialYaw = yaw;
                yield return Wait(turned ? 2.2f : 0.8f);
                _adsSamples.Clear();
                _adsT0 = Time.time;
                _adsSampling = true;
                float limit;
                _cmd = Still(true);                                    // in ...
                limit = Time.time + 1f;
                while (_player.AimBlend < 0.5f && Time.time < limit) yield return null;
                _cmd = Still(false);                                   // ... let go half way
                limit = Time.time + 1f;
                while (_player.AimBlend > 0.25f && Time.time < limit) yield return null;
                _cmd = Still(true);                                    // ... and in again
                limit = Time.time + 1f;
                while (_player.AimBlend < 0.999f && Time.time < limit) yield return null;
                yield return Wait(0.3f);
                _cmd = Still(false);                                   // out ...
                limit = Time.time + 1f;
                while (_player.AimBlend > 0.5f && Time.time < limit) yield return null;
                _cmd = Still(true);                                    // ... back in half way
                limit = Time.time + 1f;
                while (_player.AimBlend < 0.999f && Time.time < limit) yield return null;
                yield return Wait(0.3f);
                _cmd = Still(false);
                yield return Wait(0.5f);
                _adsSampling = false;
                AdsPeakSpeed(_adsSamples, out float mm, out float deg);
                float rMm = _plainPeakMm > 1f ? mm / _plainPeakMm : 0f, rDeg = _plainPeakDeg > 1f ? deg / _plainPeakDeg : 0f;
                bool jump = rMm > 2.5f || rDeg > 2.5f;
                Line($"  {gunName,-6} reversal: gun top speed {mm,5:0} mm/s {deg,4:0} deg/s vs plain ADS {_plainPeakMm,5:0} / {_plainPeakDeg,4:0} " +
                     $"(x{rMm:0.00} / x{rDeg:0.00}){(jump ? " JUMP" : " ok")} over {_adsSamples.Count} frames");
                if (jump) _motionFailures++;
            }

            private void SampleAds()
            {
                var gun = _player.ActiveFirearm;
                var cam = _player.ViewCamera;
                float t = Time.time - _adsT0;
                if (gun == null || cam == null || t <= 0f) return; // the soldier reads the new input on the next frame
                var ap = gun.ActiveAimPointTransform;
                if (ap == null) return;
                var camT = cam.transform;
                _adsSamples.Add(new AdsSample
                {
                    t = t,
                    aiming = _player.IsAiming,
                    canFire = _player.CanShootNow,
                    farPx = ToPx(cam, ap.position + ap.forward * RangeM),
                    nearPx = ToPx(cam, ap.position + ap.forward * 0.25f),
                    fov = cam.fieldOfView,
                    blend = _player.AimBlend,
                    kinW = _player.UserInput != null ? _player.UserInput.GetValue<float>(KINEMATION.FPSAnimationFramework.Runtime.Core.FPSANames.AimingWeight) : -1f,
                    gunPos = camT.InverseTransformPoint(_player.ActiveItem.transform.position),
                    gunRot = Quaternion.Inverse(camT.rotation) * _player.ActiveItem.transform.rotation,
                    camRoot = _player.transform.InverseTransformPoint(camT.position),
                    gunRoot = _player.transform.InverseTransformPoint(_player.ActiveItem.transform.position),
                    sightVsCamDeg = Quaternion.Angle(ap.rotation, camT.rotation),
                });
            }

            private static string RootCols(AdsSample s, CultureInfo c) => string.Join(",",
                (s.camRoot.x * 1000f).ToString("0.0", c), (s.camRoot.y * 1000f).ToString("0.0", c), (s.camRoot.z * 1000f).ToString("0.0", c),
                (s.gunRoot.x * 1000f).ToString("0.0", c), (s.gunRoot.y * 1000f).ToString("0.0", c), (s.gunRoot.z * 1000f).ToString("0.0", c));

            private void ReportAdsTrial(string gunName, string sight, string trialName, List<AdsSample> inS, List<AdsSample> outS,
                                        Vector3 hipPos, Quaternion hipRot, float hipFov)
            {
                if (inS.Count < 10) { Line($"  {gunName} {sight} {trialName}: too few samples ({inS.Count})"); return; }
                Vector2 restFar = Vector2.zero, restNear = Vector2.zero;
                float restFov = 0f;
                int n = 0;
                foreach (var s in inS)
                    if (s.t >= 0.75f) { restFar += s.farPx; restNear += s.nearPx; restFov += s.fov; n++; }
                if (n == 0) { Line($"  {gunName} {sight} {trialName}: no resting samples"); return; }
                restFar /= n; restNear /= n; restFov /= n;

                float Err(AdsSample s) => Mathf.Max((s.farPx - restFar).magnitude, (s.nearPx - restNear).magnitude);
                float aimFlag = -1f, canFire = -1f, onTarget = -1f, fov95 = -1f, blendDone = -1f, kinDone = -1f, lastOver10 = 0f;
                float minAfter = float.MaxValue, rebound = 0f, maxFrame = 0f, prevT = 0f;
                float fovSpan = Mathf.Abs(hipFov - restFov);
                var c = CultureInfo.InvariantCulture;
                foreach (var s in inS)
                {
                    float e = Err(s);
                    if (aimFlag < 0f && s.aiming) aimFlag = s.t;
                    if (canFire < 0f && s.canFire) canFire = s.t;
                    if (onTarget < 0f && e <= 10f) onTarget = s.t;
                    if (fov95 < 0f && Mathf.Abs(s.fov - restFov) <= 0.05f * Mathf.Max(0.5f, fovSpan)) fov95 = s.t;
                    if (blendDone < 0f && s.blend >= 0.999f) blendDone = s.t;
                    if (kinDone < 0f && s.kinW >= 0.999f) kinDone = s.t;
                    if (s.t < 0.75f && e > 10f) lastOver10 = s.t;
                    if (onTarget >= 0f && s.t < 0.75f)
                    {
                        minAfter = Mathf.Min(minAfter, e);
                        rebound = Mathf.Max(rebound, e - minAfter); // how far it swings back out after arriving
                    }
                    maxFrame = Mathf.Max(maxFrame, s.t - prevT);
                    prevT = s.t;
                    _adsTrace.AppendLine(string.Join(",", gunName, sight, trialName, "in", (s.t * 1000f).ToString("0", c),
                        (s.farPx - restFar).magnitude.ToString("0.0", c), (s.nearPx - restNear).magnitude.ToString("0.0", c),
                        s.fov.ToString("0.00", c), s.blend.ToString("0.000", c), s.kinW.ToString("0.000", c), s.aiming ? "1" : "0", s.canFire ? "1" : "0", RootCols(s, c)));
                }
                AdsPeakSpeed(inS, out float peakMm, out float peakDeg);
                float restAngle = 0f;
                foreach (var s in inS) if (s.t >= 0.75f) restAngle += s.sightVsCamDeg;
                restAngle /= n;
                var gunNow = _player.ActiveFirearm;
                // stays10: the first frame after the last one that was more than 10 px off
                float stays10 = -1f;
                foreach (var s in inS) if (s.t > lastOver10) { stays10 = s.t; break; }
                if (trialName == "stand" && sight == "IRON") AdsPeakSpeed(inS, out _plainPeakMm, out _plainPeakDeg);

                var at = new StringBuilder();
                foreach (float probe in new[] { 0.05f, 0.1f, 0.15f, 0.2f, 0.25f, 0.3f, 0.4f, 0.5f })
                {
                    AdsSample best = inS[0];
                    foreach (var s in inS) if (Mathf.Abs(s.t - probe) < Mathf.Abs(best.t - probe)) best = s;
                    at.Append($" {probe * 1000f:0}:{Err(best):0}");
                }

                // out: back to the hip pose (within 6 mm and 1 deg of it) and the hip zoom; overshoot = how far the gun goes past
                // the hip pose along its way out
                float hipBack = -1f, fovBack = -1f, overshoot = 0f;
                Vector3 outDir = outS.Count > 0 ? outS[0].gunPos - hipPos : Vector3.zero;
                float outLen = outDir.magnitude;
                if (outLen > 0.001f) outDir /= outLen;
                foreach (var s in outS)
                {
                    if (outLen > 0.001f) overshoot = Mathf.Max(overshoot, -Vector3.Dot(s.gunPos - hipPos, outDir) * 1000f);
                    if (hipBack < 0f && (s.gunPos - hipPos).magnitude <= 0.006f && Quaternion.Angle(s.gunRot, hipRot) <= 1f) hipBack = s.t;
                    if (fovBack < 0f && Mathf.Abs(s.fov - hipFov) <= 0.05f * Mathf.Max(0.5f, fovSpan)) fovBack = s.t;
                    _adsTrace.AppendLine(string.Join(",", gunName, sight, trialName, "out", (s.t * 1000f).ToString("0", c),
                        ((s.gunPos - hipPos).magnitude * 1000f).ToString("0.0", c), Quaternion.Angle(s.gunRot, hipRot).ToString("0.00", c),
                        s.fov.ToString("0.00", c), s.blend.ToString("0.000", c), s.kinW.ToString("0.000", c), s.aiming ? "1" : "0", s.canFire ? "1" : "0", RootCols(s, c)));
                }
                string Ms(float v) => v < 0f ? "never" : $"{v * 1000f:0}";
                Line($"  {gunName,-6} {sight,-5} {trialName,-7} IN aim {Ms(aimFlag),4} canFire {Ms(canFire),4} onTarget {Ms(onTarget),4} stays10 {Ms(stays10),4} " +
                     $"fov95 {Ms(fov95),4} blend {Ms(blendDone),4} kin {Ms(kinDone),4} rebound {rebound,4:0.0}px maxFrame {maxFrame * 1000f,3:0}ms{(maxFrame > 0.03f ? " HITCH" : "")} " +
                     $"peak {peakDeg,4:0}deg/s {peakMm,5:0}mm/s swing {(gunNow != null ? gunNow.LastAdsSwingDeg : 0f),3:0}deg T {(gunNow != null ? gunNow.AdsTransitionTime * 1000f : 0f),3:0}ms restAngle {restAngle,3:0.0} " +
                     $"| OUT hip {Ms(hipBack),4} fov {Ms(fovBack),4} overshoot {overshoot,4:0.0}mm | err px at ms:{at}");
            }

            // Per-frame trace of the first frames of a new life: what the gun does right after Respawn (the gun used to pop
            // 36-59 deg a few frames in, and a soldier who died aiming kept Kinemation's ADS weight).
            private int _respawnTraceFrames, _respawnTraceIndex;
            private bool _rtHave;
            private Vector3 _rtLastPos;
            private Quaternion _rtLastRot;
            private float _rtStart, _rtLastT;
            private float _respawnMaxRotStep, _respawnMaxPosStep;

            private void OnPlayerRespawned(SoldierController s)
            {
                _respawnTraceFrames = 25;
                _respawnTraceIndex = 0;
                _rtHave = false;
                _rtStart = _rtLastT = Time.time;
                _respawnMaxRotStep = _respawnMaxPosStep = 0f;
                Line($"    respawn trace (frame {Time.frameCount}): f, ms after Respawn, frame ms, gun step deg/cm (camera space), gun vs aim, " +
                     "Kinemation AimingWeight, AimBlend, last IK motion @ its age, stance, FullBodyWeight");
            }

            private void SampleRespawnTrace()
            {
                _respawnTraceFrames--;
                var item = _player.ActiveItem;
                var cam = _player.ViewCamera != null ? _player.ViewCamera.transform : null;
                if (item == null || cam == null || _player.IsDead) return;
                Vector3 pos = cam.InverseTransformPoint(item.transform.position);
                Quaternion rot = Quaternion.Inverse(cam.rotation) * item.transform.rotation;
                float rotStep = _rtHave ? Quaternion.Angle(_rtLastRot, rot) : 0f;
                float posStep = _rtHave ? (pos - _rtLastPos).magnitude * 100f : 0f;
                if (_respawnTraceIndex > 0) { _respawnMaxRotStep = Mathf.Max(_respawnMaxRotStep, rotStep); _respawnMaxPosStep = Mathf.Max(_respawnMaxPosStep, posStep); }
                float kin = _player.UserInput != null ? _player.UserInput.GetValue<float>(KINEMATION.FPSAnimationFramework.Runtime.Core.FPSANames.AimingWeight) : -1f;
                Line($"      f{_respawnTraceIndex,-2} +{(Time.time - _rtStart) * 1000f,4:0}ms dt {(Time.time - _rtLastT) * 1000f,3:0} step {rotStep,5:0.0}deg {posStep,5:0.0}cm " +
                     $"gunVsAim {Vector3.Angle(item.transform.forward, _player.AimDirection),5:0.0} kinAim {kin:0.00} aimBlend {_player.AimBlend:0.00} " +
                     $"motion {_player.LastIkMotion}@{(Time.time - _player.LastIkMotionTime) * 1000f:0}ms stance {_player.Movement.Stance} fbw {_player.FullBodyWeightEffective:0.00}");
                _rtLastPos = pos;
                _rtLastRot = rot;
                _rtLastT = Time.time;
                _rtHave = true;
                _respawnTraceIndex++;
                if (_respawnTraceFrames == 0)
                {
                    bool pop = _respawnMaxRotStep > 12f || _respawnMaxPosStep > 4f;
                    if (pop) _motionFailures++;
                    Line($"    respawn trace max step after the first frame: {_respawnMaxRotStep:0.0}deg / {_respawnMaxPosStep:0.0}cm {(pop ? "POP" : "ok")}");
                }
            }

            private IEnumerator MotionCheck()
            {
                _player.Respawned -= OnPlayerRespawned;
                _player.Respawned += OnPlayerRespawned;
                Line("--- motion / stance stability (per-frame maxima; flags: FLIP gun > 50 deg off the aim line, POP > 12 deg or 4 cm per 10 ms frame " +
                     "(longer frames scaled down, so a hitch alone is not a pop), HANDS hand > 15 mm off its IK target while the arms are under IK) ---");
                _yaw = MostOpenYaw();
                Line($"  heading {_yaw:0} deg (most open direction; walls make Kinemation tuck the gun, which is not what this test is about)");
                var up = Vector2.up;
                _sampling = true;

                yield return Phase("idle", 1.2f, Cmd());
                HipPose(out Vector3 basePos, out Quaternion baseRot);
                yield return Phase("walk_forward", 1.0f, Cmd(up));
                yield return Phase("strafe_left", 0.8f, Cmd(Vector2.left));
                yield return Phase("strafe_right", 0.8f, Cmd(Vector2.right));
                yield return Phase("walk_back", 1.0f, Cmd(Vector2.down));
                yield return Phase("sprint", 1.0f, Cmd(up, sprint: true));
                yield return Snapshot("sprint");
                yield return Phase("sprint_turn", 0.8f, Cmd(up, sprint: true), 90f);
                yield return Phase("sprint_stop", 0.6f, Cmd());
                yield return Phase("turn_back", 0.6f, Cmd(), -90f);
                yield return Phase("walk_back_2", 1.6f, Cmd(Vector2.down));

                yield return Press(c => { c.crouch = true; return c; });
                yield return Phase("crouch_in", 0.7f, Cmd());
                yield return Snapshot("crouch");
                yield return Phase("crouch_walk", 1.0f, Cmd(up));
                yield return Phase("crouch_ads", 0.8f, Cmd(aim: true));
                yield return Press(c => { c.crouch = true; return c; });
                yield return Phase("crouch_out", 0.7f, Cmd());

                yield return Press(c => { c.prone = true; return c; });
                yield return Phase("prone_down", 1.3f, Cmd());
                yield return Snapshot("prone");
                yield return Phase("prone_crawl", 1.5f, Cmd(up));
                yield return Phase("prone_ads", 1.0f, Cmd(aim: true));
                yield return Phase("prone_ads_out", 0.4f, Cmd());
                yield return Press(c => { c.prone = true; return c; });
                yield return Phase("prone_up", 1.3f, Cmd());

                for (int j = 0; j < 3; j++)
                {
                    _cmd = Cmd(j == 1 ? Vector2.down : up);
                    yield return Press(c => { c.jump = true; return c; });
                    yield return Phase($"jump_{j + 1}", 0.45f, Cmd(j == 1 ? Vector2.down : up));
                    if (j == 0) yield return Snapshot("jump");
                    yield return Phase($"jump_{j + 1}_land", 0.5f, Cmd(j == 1 ? Vector2.down : up));
                }

                yield return Phase("sprint_into_slide", 0.7f, Cmd(up, sprint: true));
                yield return Press(c => { c.slide = true; return c; });
                yield return Phase("slide", 0.5f, Cmd(up, sprint: true));
                yield return Snapshot("slide");
                yield return Phase("slide_end", 0.8f, Cmd());
                yield return Phase("walk_back_3", 2.2f, Cmd(Vector2.down));

                yield return Phase("ads_in", 0.6f, Cmd(aim: true));
                yield return Phase("ads_walk", 1.0f, Cmd(up, aim: true));
                yield return Phase("ads_lean_q", 0.8f, Cmd(aim: true, lean: -1f));
                yield return Phase("ads_lean_e", 0.8f, Cmd(aim: true, lean: 1f));
                yield return Snapshot("ads_lean");
                yield return Phase("hip_fire", 0.8f, Cmd(fire: true));
                yield return Phase("ads_fire", 1.0f, Cmd(aim: true, fire: true));
                var rifle = _player.ActiveFirearm;
                for (int sight = 0; sight < 2 && rifle != null; sight++)
                {
                    if (rifle.HasUnifiedScopes) rifle.ApplyScopeChoice(sight == 0 ? 0 : 1);
                    rifle.RefillAmmo();
                    yield return Phase(sight == 0 ? "ads_spray_iron" : "ads_spray_holo", 3.0f, Cmd(aim: true, fire: true));
                    if (sight == 0) yield return Snapshot("ads_spray_iron");
                    yield return Phase("ads_settle_" + sight, 0.8f, Cmd(aim: true));
                }
                if (rifle != null && rifle.HasUnifiedScopes) rifle.ApplyScopeChoice(0);
                if (_player.ActiveFirearm != null) _player.ActiveFirearm.RefillAmmo();
                _cmd = Cmd(aim: true);
                yield return Press(c => { c.reload = true; return c; });
                yield return Phase("reload_ads", 2.6f, Cmd(aim: true));
                if (_player.ActiveFirearm != null) _player.ActiveFirearm.RefillAmmo();
                yield return Press(c => { c.reload = true; return c; });
                yield return Phase("reload_walk", 2.6f, Cmd(Vector2.down));

                yield return Press(c => { c.prone = true; return c; });
                yield return Phase("prone_for_death", 1.3f, Cmd());
                yield return DieAndRespawn("prone_death", basePos, baseRot);
                yield return Phase("sprint_for_death", 0.8f, Cmd(up, sprint: true));
                yield return DieAndRespawn("sprint_death", basePos, baseRot);
                yield return Press(c => { c.crouch = true; return c; });
                yield return Phase("crouch_ads_for_death", 1.0f, Cmd(aim: true));
                yield return DieAndRespawn("crouch_ads_death", basePos, baseRot);
                yield return Phase("final_idle", 1.0f, Cmd());
                _sampling = false;

                foreach (var p in _phases)
                {
                    bool flip = p.muzzleAim > 50f && !GunMayLeaveAim(p.name);
                    bool pop = p.gunRotStep > 12f || p.gunPosStep > 4f;
                    bool hands = (p.ikGapR > 15f || p.ikGapL > 15f) && !p.name.StartsWith("reload");
                    if (flip || pop || hands || p.nan > 0) _motionFailures++;
                    bool intoEye = p.sightDepthMin < -15f;
                    if (intoEye) _motionFailures++;
                    string depth = p.sightDepthMin < float.MaxValue ? $" sightDepthMin={p.sightDepthMin,6:0.0}mm" : "";
                    Line($"  {p.name,-22} frames={p.frames,4} gunVsAim={p.muzzleAim,5:0.0}deg ikGap R/L={p.ikGapR,5:0.0}/{p.ikGapL,5:0.0}mm " +
                         $"wrist={p.wristErr,4:0.0}mm step gun={p.gunRotStep,5:0.0}deg/{p.gunPosStep,4:0.0}cm camRoll={p.camRollStep,4:0.0}deg{depth}" +
                         $"{(flip ? " FLIP" : "")}{(pop ? " POP" : "")}{(hands ? " HANDS" : "")}{(intoEye ? " INTO-EYE" : "")}{(p.nan > 0 ? " NAN" : "")}");
                    if (pop || flip || p.gunRotStep > 12f)
                        Line($"      biggest step at {p.stepAt:0.00}s [{p.stepState}]; biggest gun-vs-aim at {p.aimAt:0.00}s [{p.aimState}]");
                }
                Line($"motion failures: {_motionFailures}");
            }

            private IEnumerator AuditGun(LR2Firearm gun, string gunName)
            {
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = _player.Yaw, aimPitch = 0f };
                yield return Wait(0.6f);
                Snap hip = default;
                yield return AtFrameEnd(() =>
                {
                    hip = Measure(gun);
                    Capture(_player.ViewCamera, $"{gunName}_hip", null);
                    CaptureHands(gun, $"{gunName}_hip");
                });
                Row(gunName, "-", "hip", hip, hip);

                int sights = gun.HasUnifiedScopes ? LR2Session.ScopeNames.Length : 1;
                var antiClip = _player.GetComponent<WeaponAntiClip>();
                for (int sc = 0; sc < sights; sc++)
                {
                    if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(sc);
                    string sight = gun.HasUnifiedScopes ? LR2Session.ScopeNames[sc].Split(' ')[0] : "IRON";
                    _cmd = new SoldierInput { absoluteLook = true, aimYaw = _player.Yaw, aimPitch = 0f, aim = true };
                    float limit = Time.time + 3f;
                    while (_player.AimBlend < 0.999f && Time.time < limit) yield return null;
                    yield return Wait(0.6f);

                    Snap ads = default;
                    yield return AtFrameEnd(() =>
                    {
                        ads = Measure(gun);
                        Capture(_player.ViewCamera, $"{gunName}_{sc}_{sight}_ads", ads);
                        if (sc == 0)
                        {
                            CaptureHands(gun, $"{gunName}_ads");
                            WithRobotShown(() =>
                            {
                                Capture(_player.ViewCamera, $"{gunName}_{sc}_{sight}_ads_robot", ads);
                                CaptureHands(gun, $"{gunName}_ads_robot");
                            });
                        }
                    });
                    Row(gunName, sight, "ads", ads, hip);

                    if (antiClip != null && antiClip.enabled && (sc == 0 || sc == 2))
                    {
                        antiClip.enabled = false;
                        yield return Wait(0.5f);
                        Snap raw = default;
                        yield return AtFrameEnd(() =>
                        {
                            raw = Measure(gun);
                            Capture(_player.ViewCamera, $"{gunName}_{sc}_{sight}_ads_noAntiClip", raw);
                        });
                        Row(gunName, sight, "ads_noAntiClip", raw, hip);
                        antiClip.enabled = true;
                    }

                    _cmd = new SoldierInput { absoluteLook = true, aimYaw = _player.Yaw, aimPitch = 0f };
                    yield return Wait(0.45f);
                }
            }

            /// <summary>Sight error after a long ADS spray and after respawns (the "drift" the developer saw).</summary>
            private IEnumerator DriftCheck()
            {
                var gun = _player.ActiveFirearm;
                if (gun == null) yield break;
                if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(0);
                string name = "drift_" + gun.DisplayName.Replace(' ', '_');

                _cmd = new SoldierInput { absoluteLook = true, aimYaw = _player.Yaw, aimPitch = 0f, aim = true };
                yield return Wait(1.0f);
                Snap before = default;
                yield return AtFrameEnd(() => before = Measure(gun));
                Row(name, "IRON", "ads_fresh", before, before);

                gun.RefillAmmo();
                float yaw = _player.Yaw;
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw, aimPitch = 0f, aim = true, fire = true };
                float end = Time.time + 3f;
                while (Time.time < end)
                {
                    if (gun.AmmoInMagazine < 5) gun.RefillAmmo();
                    yield return null;
                }
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw, aimPitch = 0f, aim = true };
                yield return Wait(1.2f);
                Snap afterSpray = default;
                yield return AtFrameEnd(() =>
                {
                    afterSpray = Measure(gun);
                    Capture(_player.ViewCamera, name + "_after_spray", afterSpray);
                });
                Row(name, "IRON", "ads_after_spray", afterSpray, before);

                for (int d = 0; d < 3; d++)
                {
                    _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw, aimPitch = 0f };
                    var fatal = new DamageInfo { amount = 5000f, type = DamageType.Suicide, point = _player.transform.position };
                    _player.Health.ApplyDamage(ref fatal);
                    yield return Wait(0.4f);
                    _player.Respawn(_player.transform.position, yaw);
                    yield return Wait(0.8f);
                }
                gun = _player.ActiveFirearm;
                if (gun == null) yield break;
                if (gun.HasUnifiedScopes) gun.ApplyScopeChoice(0);
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw, aimPitch = 0f, aim = true };
                yield return Wait(1.2f);
                Snap afterRespawn = default;
                yield return AtFrameEnd(() =>
                {
                    afterRespawn = Measure(gun);
                    Capture(_player.ViewCamera, name + "_after_3_respawns", afterRespawn);
                });
                Row(name, "IRON", "ads_after_3_respawns", afterRespawn, before);
            }

            private Snap Measure(LR2Firearm gun)
            {
                var s = new Snap();
                var cam = _player.ViewCamera;
                var ap = gun.ActiveAimPointTransform;
                if (cam == null || ap == null) return s;
                s.valid = true;
                var camT = cam.transform;
                s.fovV = cam.fieldOfView;
                s.eyeMm = camT.InverseTransformPoint(ap.position) * 1000f;
                Vector3 sightPoint = ap.position + ap.forward * RangeM;
                Vector3 bulletPoint = _player.AimOrigin + _player.AimDirection * RangeM;
                s.sightPx = ToPx(cam, sightPoint);
                s.bulletPx = ToPx(cam, bulletPoint);
                s.sightBulletPx = Vector2.Distance(s.sightPx, s.bulletPx);
                s.bulletAngleDeg = Vector3.Angle(_player.AimDirection, camT.forward);

                var gunT = gun.transform;
                var rh = LR2Bones.Get(_anim, HumanBodyBones.RightHand);
                var lh = LR2Bones.Get(_anim, HumanBodyBones.LeftHand);
                if (rh != null) { s.rHand = gunT.InverseTransformPoint(rh.position); s.rHandRot = Quaternion.Inverse(gunT.rotation) * rh.rotation; }
                if (lh != null) { s.lHand = gunT.InverseTransformPoint(lh.position); s.lHandRot = Quaternion.Inverse(gunT.rotation) * lh.rotation; }
                if (rh != null && _ikR != null) s.rIkGap = Vector3.Distance(rh.position, _ikR.position);
                if (lh != null && _ikL != null) s.lIkGap = Vector3.Distance(lh.position, _ikL.position);

                bool visualOn = _mirror != null && _mirror.VisualRoot != null && _mirror.VisualRoot.activeInHierarchy;
                if (visualOn)
                {
                    var vr = _mirror.VisualRightHand;
                    var vl = _mirror.VisualLeftHand;
                    if (vr != null) { s.vrHand = gunT.InverseTransformPoint(vr.position); s.vrHandRot = Quaternion.Inverse(gunT.rotation) * vr.rotation; }
                    if (vl != null) { s.vlHand = gunT.InverseTransformPoint(vl.position); s.vlHandRot = Quaternion.Inverse(gunT.rotation) * vl.rotation; }
                    foreach (var bone in FingerJoints)
                    {
                        var d = LR2Bones.Get(_anim, bone);
                        var v = _mirror.GetVisualBone(bone);
                        if (d == null || v == null) continue;
                        float gap = Vector3.Distance(d.position, v.position);
                        if (gap > s.fingerGapMax) { s.fingerGapMax = gap; s.fingerGapBone = bone.ToString(); }
                    }
                }

                if (visualOn) s.segmentAngles = SegmentAngles();
                ThumbTip(visualOn, true, cam, ap, out s.thumbLPx, out s.thumbLFront);
                ThumbTip(visualOn, false, cam, ap, out s.thumbRPx, out s.thumbRFront);

                var antiClip = _player.GetComponent<WeaponAntiClip>();
                if (antiClip != null && antiClip.enabled)
                {
                    var pa = typeof(WeaponAntiClip).GetProperty("LastLockApplied");
                    var pw = typeof(WeaponAntiClip).GetProperty("LastLockWeight");
                    if (pa != null) s.lockApplied = (bool)pa.GetValue(antiClip);
                    if (pw != null) s.lockWeight = (float)pw.GetValue(antiClip);
                }
                return s;
            }

            private static readonly HumanBodyBones[] SegmentBones =
            {
                HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal,
                HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
            };

            /// <summary>Angle between each visible finger segment and its robot twin (joint to next joint), plus the bone names.</summary>
            private string SegmentAngles()
            {
                var sb = new StringBuilder();
                foreach (var bone in SegmentBones)
                {
                    var d = LR2Bones.Get(_anim, bone);
                    var v = _mirror.GetVisualBone(bone);
                    if (d == null || v == null || d.childCount == 0 || v.childCount == 0) { sb.Append(bone).Append("=? "); continue; }
                    var dn = d.GetChild(0);
                    var vn = v.GetChild(0);
                    float ang = Vector3.Angle(dn.position - d.position, vn.position - v.position);
                    sb.Append($"{bone.ToString().Replace("Left", "")}={ang:0}deg[{d.name}>{dn.name}|{v.name}>{vn.name}] ");
                }
                return sb.ToString();
            }

            private void ThumbTip(bool visual, bool left, Camera cam, Transform ap, out float px, out bool front)
            {
                px = -1f;
                front = false;
                var mid = left ? HumanBodyBones.LeftThumbIntermediate : HumanBodyBones.RightThumbIntermediate;
                var dist = left ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal;
                Transform a = visual ? _mirror.GetVisualBone(mid) : LR2Bones.Get(_anim, mid);
                Transform b = visual ? _mirror.GetVisualBone(dist) : LR2Bones.Get(_anim, dist);
                if (a == null || b == null) return;
                Vector3 tip = b.position + (b.position - a.position) * 0.8f;
                Vector3 vp = cam.WorldToViewportPoint(tip);
                if (vp.z <= 0f) return;
                px = Vector2.Distance(new Vector2(vp.x - 0.5f, vp.y - 0.5f) * new Vector2(1080f * cam.aspect, 1080f), Vector2.zero);
                float apDepth = cam.transform.InverseTransformPoint(ap.position).z;
                front = vp.z < apDepth + 0.5f;
            }

            private static Vector2 ToPx(Camera cam, Vector3 world)
            {
                Vector3 vp = cam.WorldToViewportPoint(world);
                if (vp.z <= 0f) return new Vector2(9999f, 9999f);
                return new Vector2((vp.x - 0.5f) * 1080f * cam.aspect, (vp.y - 0.5f) * 1080f);
            }

            private void Row(string gun, string sight, string pass, Snap s, Snap hip)
            {
                if (!s.valid) { Line($"{gun} {sight} {pass}: no camera or aim point"); return; }
                float slipR = (s.rHand - hip.rHand).magnitude * 1000f, slipL = (s.lHand - hip.lHand).magnitude * 1000f;
                float slipRd = Quaternion.Angle(s.rHandRot, hip.rHandRot), slipLd = Quaternion.Angle(s.lHandRot, hip.lHandRot);
                float vSlipR = (s.vrHand - hip.vrHand).magnitude * 1000f, vSlipL = (s.vlHand - hip.vlHand).magnitude * 1000f;
                Line($"{gun,-6} {sight,-6} {pass,-20} eye=({s.eyeMm.x:0.0},{s.eyeMm.y:0.0},{s.eyeMm.z:0.0})mm sight=({s.sightPx.x:0.0},{s.sightPx.y:0.0})px " +
                     $"bullet=({s.bulletPx.x:0.0},{s.bulletPx.y:0.0})px sight-bullet={s.sightBulletPx:0.0}px | slip R={slipR:0.0}mm/{slipRd:0.0}deg L={slipL:0.0}mm/{slipLd:0.0}deg " +
                     $"visSlip R={vSlipR:0.0} L={vSlipL:0.0}mm ikGap R={s.rIkGap * 1000f:0.0} L={s.lIkGap * 1000f:0.0}mm finger={s.fingerGapMax * 1000f:0.0}mm({s.fingerGapBone}) " +
                     $"thumbL={s.thumbLPx:0}px{(s.thumbLFront ? "*" : "")} thumbR={s.thumbRPx:0}px{(s.thumbRFront ? "*" : "")} lock={s.lockApplied}/{s.lockWeight:0.00} fov={s.fovV:0.0}" +
                     (pass == "ads" && sight == "IRON" && !string.IsNullOrEmpty(s.segmentAngles) ? "\n        segments: " + s.segmentAngles : ""));
                var c = CultureInfo.InvariantCulture;
                _csv.AppendLine(string.Join(",", gun, sight, pass,
                    s.eyeMm.x.ToString("0.0", c), s.eyeMm.y.ToString("0.0", c), s.eyeMm.z.ToString("0.0", c),
                    s.sightPx.x.ToString("0.0", c), s.sightPx.y.ToString("0.0", c), s.bulletPx.x.ToString("0.0", c), s.bulletPx.y.ToString("0.0", c),
                    s.sightBulletPx.ToString("0.0", c), s.bulletAngleDeg.ToString("0.000", c),
                    slipR.ToString("0.0", c), slipL.ToString("0.0", c), slipRd.ToString("0.0", c), slipLd.ToString("0.0", c),
                    vSlipR.ToString("0.0", c), vSlipL.ToString("0.0", c), (s.rIkGap * 1000f).ToString("0.0", c), (s.lIkGap * 1000f).ToString("0.0", c),
                    (s.fingerGapMax * 1000f).ToString("0.0", c), s.fingerGapBone ?? "-",
                    s.thumbLPx.ToString("0", c), s.thumbRPx.ToString("0", c), s.thumbLFront ? "1" : "0", s.thumbRFront ? "1" : "0",
                    s.lockApplied ? "1" : "0", s.lockWeight.ToString("0.00", c), s.fovV.ToString("0.0", c)));
            }

            private string DescribeCamera()
            {
                var cam = _player.ViewCamera;
                if (cam == null) return "none";
                var ctrl = _player.CameraController;
                Transform bone = null;
                if (ctrl != null)
                {
                    var f = ctrl.GetType().GetField("cameraBone", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (f != null) bone = f.GetValue(ctrl) as Transform;
                }
                return $"{cam.name} parent={(cam.transform.parent != null ? cam.transform.parent.name : "-")} cameraBone={(bone != null ? bone.name : "-")}{(bone == cam.transform ? "(=camera)" : "")}";
            }

            private void Capture(Camera cam, string shotName, Snap? marks)
            {
                if (cam == null) return;
                const int w = 1280, h = 720;
                foreach (var pip in _player.GetComponentsInChildren<Camera>(false))
                    if (pip != cam && pip.enabled && pip.targetTexture != null) pip.Render();
                var tex = Render(cam, w, h);
                if (tex == null) return;
                Cross(tex, w / 2, h / 2, 10, 22, new Color(0f, 1f, 0.9f));          // screen centre (cyan ticks)
                if (marks.HasValue && marks.Value.valid)
                {
                    float k = h / 1080f;
                    var m = marks.Value;
                    Cross(tex, Mathf.RoundToInt(w / 2 + m.bulletPx.x * k), Mathf.RoundToInt(h / 2 + m.bulletPx.y * k), 0, 7, new Color(1f, 0f, 1f)); // bullet (magenta)
                    Cross(tex, Mathf.RoundToInt(w / 2 + m.sightPx.x * k), Mathf.RoundToInt(h / 2 + m.sightPx.y * k), 0, 5, new Color(1f, 0.9f, 0f));  // sight line (yellow)
                }
                tex.Apply();
                File.WriteAllBytes(Path.Combine(_outDir, shotName + ".png"), tex.EncodeToPNG());
                Destroy(tex);
                _shots++;
            }

            /// <summary>
            /// Runs <paramref name="capture"/> with Kinemation's robot drawn instead of the military mesh, to compare the visible
            /// grip with the real one. Same frame, same pose; renderers are restored afterwards.
            /// </summary>
            private void WithRobotShown(Action capture)
            {
                if (_mirror == null || _mirror.VisualRoot == null || !_mirror.VisualRoot.activeInHierarchy) return;
                var visualRoot = _mirror.VisualRoot.transform;
                var robot = new List<Renderer>();
                foreach (var r in _player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (!r.enabled && !r.transform.IsChildOf(visualRoot) && r.GetComponentInParent<LR2Item>(true) == null) robot.Add(r);
                var visual = new List<Renderer>();
                foreach (var r in visualRoot.GetComponentsInChildren<Renderer>())
                    if (r.enabled) visual.Add(r);
                foreach (var r in robot) r.enabled = true;
                foreach (var r in visual) r.enabled = false;
                try { capture(); }
                finally
                {
                    foreach (var r in robot) r.enabled = false;
                    foreach (var r in visual) r.enabled = true;
                }
            }

            /// <summary>Two side views of the hands on the gun (left side and right side), from a temporary camera.</summary>
            private void CaptureHands(LR2Firearm gun, string shotName)
            {
                var gunT = gun.transform;
                var go = new GameObject("LR2AimGrip_HandCam");
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = 34f;
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = 50f;
                cam.cullingMask = ~0;
                cam.enabled = false;
                Vector3 centre = gunT.position + gunT.forward * 0.12f + gunT.up * 0.02f;
                for (int side = 0; side < 2; side++)
                {
                    float sx = side == 0 ? -1f : 1f;
                    go.transform.position = centre + gunT.right * (0.55f * sx) + gunT.up * 0.08f;
                    go.transform.rotation = Quaternion.LookRotation(centre - go.transform.position, gunT.up);
                    var tex = Render(cam, 960, 540);
                    if (tex == null) continue;
                    File.WriteAllBytes(Path.Combine(_outDir, $"{shotName}_hands_{(side == 0 ? "left" : "right")}.png"), tex.EncodeToPNG());
                    Destroy(tex);
                    _shots++;
                }
                Destroy(go);
            }

            private static Texture2D Render(Camera cam, int w, int h)
            {
                var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                try
                {
                    var req = new RenderPipeline.StandardRequest { destination = rt };
                    if (RenderPipeline.SupportsRenderRequest(cam, req))
                        for (int p = 0; p < 3; p++) RenderPipeline.SubmitRenderRequest(cam, req);
                    else
                    {
                        var prev = cam.targetTexture;
                        cam.targetTexture = rt;
                        cam.Render();
                        cam.targetTexture = prev;
                    }
                    var prevActive = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    RenderTexture.active = prevActive;
                    return tex;
                }
                finally { RenderTexture.ReleaseTemporary(rt); }
            }

            private static void Cross(Texture2D tex, int cx, int cy, int from, int to, Color c)
            {
                for (int d = from; d <= to; d++)
                {
                    Put(tex, cx + d, cy, c); Put(tex, cx - d, cy, c); Put(tex, cx, cy + d, c); Put(tex, cx, cy - d, c);
                    if (from == 0) { Put(tex, cx + d, cy + 1, c); Put(tex, cx - d, cy + 1, c); Put(tex, cx + 1, cy + d, c); Put(tex, cx + 1, cy - d, c); }
                }
            }

            private static void Put(Texture2D tex, int x, int y, Color c)
            {
                if (x >= 0 && y >= 0 && x < tex.width && y < tex.height) tex.SetPixel(x, y, c);
            }

            private void Finish(int code)
            {
                if (_pivotHooked)
                {
                    RenderPipelineManager.beginCameraRendering -= OnPivotCamera;
                    GameEvents.Hit -= OnPivotHit;
                    _pivotHooked = false;
                }
                Line($"screenshots: {_shots} in {_outDir}");
                File.WriteAllText(Path.Combine(_outDir, "report.txt"), _report.ToString());
                File.WriteAllText(Path.Combine(_outDir, "metrics.csv"), _csv.ToString());
                Application.logMessageReceived -= OnLog;
                SessionState.SetInt(KeyCode, code);
                SessionState.SetBool(KeyDone, true);
                EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
            }
        }
    }
}
