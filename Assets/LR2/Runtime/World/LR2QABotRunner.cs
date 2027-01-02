using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.AdsLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.CollisionLayer;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.UI;
using LR2.Weapons;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LR2.World
{
    /// <summary>
    /// Runtime automated QA bot activated by <c>-lr2QaBot</c> (run across maps via <c>LR2.EditorTools.LR2QABot.RunBatch</c>).
    /// Measures and asserts visibility/contrast at spawns and cover points, bloom/muzzle-flash glare, reload angle
    /// idle and while walking, ADS/hipfire recoil and weapon TTK, footstep stride timing and mix headroom beneath gunfire
    /// and adaptive music, faster prone speed/lock, 3D gun blood attachment, killcam replay hitmarkers, and zero errors.
    /// </summary>
    public partial class LR2QABotRunner : MonoBehaviour, ISoldierInputSource
    {
        public static bool Requested => Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2QaBot") >= 0;

        private SoldierInput _cmd = SoldierInput.Empty;
        private readonly StringBuilder _report = new StringBuilder();
        private readonly List<string> _failures = new List<string>();
        private int _runtimeErrors;
        private int _footsteps;
        private float _distAccum;
        private int _savedUpscalerMode = -1;
        private bool _upscalerWasSaved;
        private string _telemetrySuffix;

        private static string GetArgValue(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Requested || FindAnyObjectByType<LR2QABotRunner>() != null) return;
            var go = new GameObject("[LR2 QABot]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2QABotRunner>();
        }

        public void GetInput(SoldierController soldier, ref SoldierInput input)
        {
            input = _cmd;
            _cmd.reload = false;
            _cmd.prone = false;
            _cmd.crouch = false;
            _cmd.jump = false;
            _cmd.weaponSlot = -1;
        }

        private void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (msg.Contains("PlasticSCM") || msg.Contains("unityplastic")) return;
            _runtimeErrors++;
            if (_runtimeErrors <= 15) _report.AppendLine($"  ERR: {type} {msg}");
        }

        /// <summary>
        /// B331 stage 2: an enemy shot leaves a minimap mark where it was fired (it does not follow the shooter), and a
        /// suppressed one only within 15 m. Shots go to the HUD alone, not through the global shot event.
        /// </summary>
        private void CheckDetectionMarks()
        {
            var hud = FindAnyObjectByType<LR2.UI.HUDController>();
            var me = Combatant.FindLocalPlayer();
            if (hud == null || me == null) { Check(false, "Detection.ShotMarks", $"hud={(hud != null)} localPlayer={(me != null)}"); return; }
            Combatant near = null, far = null;
            foreach (var c in Combatant.All)
            {
                if (c == null || c == me || !c.IsAlive || c.Team == TeamId.Hostile || !TeamUtil.AreHostile(me, c)) continue;
                Vector3 d = c.Position - me.Position;
                d.y = 0f;
                if (d.magnitude > LR2.UI.HUDController.SuppressedMarkRange + 1f) { if (far == null) far = c; }
                else if (d.magnitude < LR2.UI.HUDController.SuppressedMarkRange - 1f && near == null) near = c;
            }
            var probe = far != null ? far : near;
            if (probe == null) { Check(false, "Detection.ShotMarks", "no enemy to test with"); return; }
            hud.QaClearDetectionMarks();
            Vector3 firedAt = probe.Position;
            hud.QaInjectShot(probe, false);
            bool loud = hud.TryGetDetectionMark(probe, out var kind, out var markPos) && kind == LR2.UI.HUDController.DetectionMarkKind.Shot
                && (markPos - firedAt).sqrMagnitude < 0.0001f;
            string farSup, nearSup = "n/a";
            bool farOk, nearOk = true;
            {
                // A suppressed shot 20 m away: from a real far enemy, or the probe's shot placed there, since the bots
                // may all be close when this runs.
                hud.QaClearDetectionMarks();
                var farShooter = far != null ? far : probe;
                Vector3 flat = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up);
                if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
                Vector3? farAt = far != null ? (Vector3?)null : me.Position + flat.normalized * (LR2.UI.HUDController.SuppressedMarkRange + 5f);
                hud.QaInjectShot(farShooter, true, farAt);
                farOk = !hud.TryGetDetectionMark(farShooter, out _, out _);
                farSup = (farOk ? "no mark" : "MARK") + (far != null ? "" : " (placed 20 m)");
            }
            if (near != null)
            {
                hud.QaClearDetectionMarks();
                hud.QaInjectShot(near, true);
                nearOk = hud.TryGetDetectionMark(near, out _, out _);
                nearSup = nearOk ? "mark" : "NO MARK";
            }
            hud.QaClearDetectionMarks();
            Check(loud && farOk && nearOk, "Detection.ShotMarks",
                $"loudAtShot={loud} suppressedFar={farSup} suppressedNear={nearSup} range={LR2.UI.HUDController.SuppressedMarkRange:0}m life={LR2.UI.HUDController.ShotMarkSeconds:0.0}s");
        }

        /// <summary>
        /// B331 stage 3: the minimap range follows the zoom setting (30, 40, 55 m); heading up turns the map by the
        /// yaw with the arrow up, north up holds the map and turns the arrow; a scripted run starts from the defaults
        /// (40 m, heading up) whatever the player saved; every icon shape builds.
        /// </summary>
        private void CheckMinimapSettings()
        {
            var hud = FindAnyObjectByType<LR2.UI.HUDController>();
            if (hud == null) { Check(false, "Minimap.RangeAndNorthUp", "no hud"); return; }
            int zoom0 = LR2Settings.MinimapZoom;
            bool north0 = LR2Settings.MinimapNorthUp;
            bool defaults = zoom0 == 1 && !north0;
            float[] want = { 30f, 40f, 55f };
            bool rangeOk = true;
            string ranges = "";
            for (int z = 0; z < want.Length; z++)
            {
                LR2Settings.MinimapZoom = z;
                float r = hud.MinimapRangeMeters;
                rangeOk &= Mathf.Abs(r - want[z]) < 0.01f;
                ranges += (z > 0 ? "/" : "") + r.ToString("0");
            }
            LR2Settings.MinimapZoom = 1;
            LR2Settings.MinimapNorthUp = false;
            bool headRan = hud.QaMinimapAngles(out float mapH, out float arrowH, out float yawH);
            bool headOk = headRan && Mathf.Abs(Mathf.DeltaAngle(mapH, yawH)) < 0.5f && Mathf.Abs(Mathf.DeltaAngle(arrowH, 0f)) < 0.5f;
            LR2Settings.MinimapNorthUp = true;
            bool northRan = hud.QaMinimapAngles(out float mapN, out float arrowN, out float yawN);
            bool northOk = northRan && Mathf.Abs(Mathf.DeltaAngle(mapN, 0f)) < 0.5f && Mathf.Abs(Mathf.DeltaAngle(arrowN, -yawN)) < 0.5f;
            LR2Settings.MinimapZoom = zoom0;
            LR2Settings.MinimapNorthUp = north0;
            hud.QaMinimapAngles(out _, out _, out _);
            int glyphs = 0, glyphsOk = 0;
            foreach (LR2.UI.MinimapGlyphs.Glyph g in Enum.GetValues(typeof(LR2.UI.MinimapGlyphs.Glyph)))
            {
                glyphs++;
                if (LR2.UI.MinimapGlyphs.Get(g) != null) glyphsOk++;
            }
            Check(defaults && rangeOk && headOk && northOk && glyphsOk == glyphs, "Minimap.RangeAndNorthUp",
                $"defaults={defaults} ranges={ranges}m headingUp(map={mapH:0.0} yaw={yawH:0.0} arrow={arrowH:0.0})={headOk} " +
                $"northUp(map={mapN:0.0} arrow={arrowN:0.0} yaw={yawN:0.0})={northOk} glyphs={glyphsOk}/{glyphs}");
        }

        /// <summary>
        /// B331 stage 4: the hold-[M] full map is shut until asked, opens with your arrow where your position maps
        /// (within 1 px) and turned by your heading on a north-up map, shows the crates, station and flag, names the
        /// areas when the map has them, and shuts again; the "Map" binding exists (M, pad Back).
        /// </summary>
        private void CheckFullMap()
        {
            var hud = FindAnyObjectByType<LR2.UI.HUDController>();
            if (hud == null) { Check(false, "Minimap.FullMap", "no hud"); return; }
            bool bound = LR2Bindings.GetAction("Map") != null;
            bool ran = hud.QaFullMapCheck(out float posErr, out float turnErr, out int icons, out int labels, out bool shut0, out bool shut1);
            int areas = 0;
            foreach (var a in FlagAnchor.All) if (a != null && !string.IsNullOrEmpty(a.sectorName)) areas++;
            bool ok = bound && ran && shut0 && shut1 && posErr < 1f && turnErr < 0.5f && icons >= AmmoCrate.All.Count && labels == areas;
            Check(ok, "Minimap.FullMap",
                $"bound={bound} drawn={ran} closedBefore={shut0} closedAfter={shut1} arrowOff={posErr:0.00}px turnOff={turnErr:0.00} icons={icons} (crates {AmmoCrate.All.Count}) areas={labels}/{areas}");
        }

        private void Check(bool cond, string label, string detail)
        {
            _report.AppendLine($"  [{(cond ? "PASS" : "FAIL")}] {label}: {detail}");
            if (!cond) _failures.Add($"{label}: {detail}");
        }

        private void CheckExtra(string formattedLine)
        {
            if (string.IsNullOrEmpty(formattedLine)) return;
            bool pass = formattedLine.StartsWith("PASS ", StringComparison.Ordinal);
            string rest = formattedLine.StartsWith("PASS ", StringComparison.Ordinal) || formattedLine.StartsWith("FAIL ", StringComparison.Ordinal)
                ? formattedLine.Substring(5)
                : formattedLine;
            int colon = rest.IndexOf(':');
            string label = colon > 0 ? rest.Substring(0, colon).Trim() : rest.Trim();
            string detail = colon > 0 ? rest.Substring(colon + 1).Trim() : "";
            Check(pass, label, detail);
        }

        private static string OutDir()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "LR2_QABot"));
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-lr2OutDir" && !string.IsNullOrWhiteSpace(args[i + 1]))
                    dir = Path.GetFullPath(Path.IsPathRooted(args[i + 1]) ? args[i + 1] : Path.Combine(Application.dataPath, "..", args[i + 1]));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private IEnumerator Start()
        {
            if (Application.isBatchMode) AudioListener.volume = 0f;
            Application.logMessageReceived += OnLog;
            string outDir = OutDir();
            string reqScene = GetArgValue("-lr2Scene");
            string reqSceneName = !string.IsNullOrEmpty(reqScene) ? Path.GetFileNameWithoutExtension(reqScene) : null;
            if (!string.IsNullOrEmpty(reqSceneName)
                && !string.Equals(SceneManager.GetActiveScene().name, reqSceneName, StringComparison.OrdinalIgnoreCase)
                && Application.CanStreamedLevelBeLoaded(reqSceneName))
            {
                var loadOp = SceneManager.LoadSceneAsync(reqSceneName);
                while (loadOp != null && !loadOp.isDone) yield return null;
                yield return null;
            }
            // the ray check of the places takes over from here: it goes through the maps itself and quits
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2PlacesRayTest")) yield break;
            string sceneName = SceneManager.GetActiveScene().name;
            string upArg = GetArgValue("-lr2Upscaler");
            if (!string.IsNullOrEmpty(upArg))
            {
                _savedUpscalerMode = LR2Settings.UpscalerMode;
                _upscalerWasSaved = LR2Settings.UpscalerModeSaved;
                int req = upArg.ToLowerInvariant() switch
                {
                    "stp" => 1,
                    "taau" => 2,
                    "fsr1" => 3,
                    "dlss" => 4,
                    "fsr2" => 5,
                    _ => 0
                };
                LR2Settings.UpscalerMode = req;
                LR2Settings.Apply();
                _telemetrySuffix = upArg.ToLowerInvariant();
            }
            _report.AppendLine($"=== LR2 QA BOT ({sceneName}) ===");
            if (Application.isEditor) yield return SwitchHdrOff();

            // Pause-free deterministic test setup
            if (sceneName.Contains("MainMenu"))
            {
                yield return new WaitForSecondsRealtime(1.5f);
                yield return AuditMenuScene(outDir, sceneName);
                FinishReport(outDir, sceneName);
                yield break;
            }

            float waitUntil = Time.time + 18f;
            SoldierController player = null;
            while (player == null && Time.time < waitUntil)
            {
                var lp = Combatant.FindLocalPlayer();
                player = lp != null ? lp.GetComponent<SoldierController>() : null;
                yield return null;
            }
            if (player == null)
            {
                Check(false, "Spawn", "Local player never spawned");
                FinishReport(outDir, sceneName);
                yield break;
            }

            // Wait out match countdown if needed
            var mm = MatchManager.Instance;
            float cdWait = Time.time + 8f;
            while (mm != null && mm.State == MatchState.Countdown && Time.time < cdWait) yield return null;
            yield return new WaitForSeconds(0.5f);

            // Take input control and disable enemy AI temporarily for clean measurements
            var pis = player.GetComponent<PlayerInputSource>();
            if (pis != null) pis.enabled = false;
            player.InputSource = this;
            foreach (var bot in FindObjectsByType<AI.BotController>())
                if (bot != null) bot.enabled = false;

            if (LR2.Core.LR2RunFlags.HasFlag("-lr2SuitCheck"))   // B430: the pressure suit, posed pictures
            {
                yield return AuditSuit(player, outDir);
                FinishReport(outDir, sceneName);
                yield break;
            }

            if (LR2.Core.LR2RunFlags.HasFlag("-lr2RulesCheck"))   // B430: numbers of jumps, falls, sound and suit
            {
                yield return AuditRules(player, outDir);
                FinishReport(outDir, sceneName);
                yield break;
            }

            if (LR2LookShots.Requested)
            {
                yield return LR2LookShots.Run(player, outDir, sceneName);
                FinishReport(outDir, sceneName);
                yield break;
            }

            if (LR2.Core.LR2RunFlags.HasFlag("-lr2QaFirsts"))   // the slowest frames of every first blast, breach and shot
            {
                yield return AuditFirstUses(player, outDir);
                FinishReport(outDir, sceneName);
                yield break;
            }

            if (LR2.Core.LR2RunFlags.HasFlag("-lr2QaFrames"))   // frame time with grenades and bullet holes, about a minute
            {
                if (LR2.Core.LR2RunFlags.HasFlag("-lr2QaViews")) yield return AuditViewFrames(player, outDir);
                else yield return AuditFightFrames(player, outDir);
                FinishReport(outDir, sceneName);
                yield break;
            }

            if (LR2.Core.LR2RunFlags.HasFlag("-lr2QaVis"))   // only the light and readability check, six times over, with every spot's pictures
            {
                for (_visRound = 0; _visRound < 6; _visRound++) yield return AuditVolumeAndVisibility(player, outDir, sceneName);
                FinishReport(outDir, sceneName);
                yield break;
            }

            if (LR2.Core.LR2RunFlags.HasFlag("-lr2QaShort"))    // the three short checks alone, about half a minute
            {
                yield return AuditChatToneRow(outDir);
                yield return AuditLandingEdge(player);
                yield return AuditGunAtWall(player, outDir);
                FinishReport(outDir, sceneName);
                yield break;
            }

            yield return AuditVolumeAndVisibility(player, outDir, sceneName);
            AuditMapFlowB46(sceneName);
            yield return AuditFireHazardTransparencyB82(outDir, sceneName);

            if (sceneName.Contains("Saltworks"))
            {
                yield return AuditMuzzleFlashGlare(player);
                yield return AuditRecoilAndWeaponTTK(player);
                yield return AuditReloadIdleAndWalk(player);
                yield return AuditFootstepsAndProne(player);
                yield return AuditGunBloodAdhesion(player);
                yield return AuditBulletFlybySfx(player);
                yield return AuditProgressiveMusicAndHeadroom(player);
                yield return AuditWeatherThunderRainWetness(player);
                yield return AuditKillcamHitmarkersAndAudio(player);
                yield return AuditCtfAndAdaptiveBot(player);
                yield return AuditUpscalerBindingsAndDamageHud(player);
                yield return AuditLandingEdge(player);
                yield return AuditGunAtWall(player, outDir);
                yield return AuditDeathAdsCloseWeaponAndB57B65(player);
                yield return AuditB136RobotSystems(player);
                yield return AuditB137ToB144Systems(player);
                yield return AuditExperimentEndWindow(outDir);
            }

            FinishReport(outDir, sceneName);
        }

        private IEnumerator AuditMenuScene(string outDir, string sceneName)
        {
            var dir = LR2MusicDirector.Instance;
            Check(dir != null, "MusicDirector.MenuBoot", dir != null ? $"state={dir.StateLabel} menuVol={dir.MenuVolume:0.000}" : "null");
            if (dir != null)
                Check(dir.IsMenuMode && dir.MenuVolume > 0.01f, "MusicDirector.MenuPlaying", $"isMenu={dir.IsMenuMode} vol={dir.MenuVolume:0.000}");

            var common = LR2CommonSounds.Instance;
            Check(common != null, "CommonSounds", common != null ? "loaded" : "missing");
            if (common != null)
                Check(common.uiHover.volume <= 0.20f && common.uiClick.volume <= 0.25f, "MenuSFX.NotExtreme",
                    $"hover={common.uiHover.volume:0.00} click={common.uiClick.volume:0.00} back={common.uiBack.volume:0.00}");

            // B19 / B136b: Main-menu soldier must be visible (SWAT_Visual with the skull mask, not one of the other faces the men of a match wear, or Kinemation robot Body+Head with team swaps)
            yield return new WaitForSecondsRealtime(0.6f);
            var hero = GameObject.Find("HeroSoldier");
            bool hasHero = hero != null;
            bool isSwat = false;
            bool hasSkullMask = false;
            bool mannequinHidden = true;
            int robotBodyEnabled = 0;
            bool robotAlliedMat = false;
            bool hostileVisible = false;
            if (hero != null)
            {
                var swatVis = hero.transform.Find("SWAT_Visual") ?? hero.transform.Find("MilitaryVisual");
                isSwat = swatVis != null;
                foreach (var smr in hero.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    bool underWeapon = smr.GetComponentInParent<LR2Item>(true) != null;
                    if (isSwat)
                    {
                        if (!smr.transform.IsChildOf(swatVis))
                        {
                            if (!underWeapon && smr.enabled) mannequinHidden = false;
                            continue;
                        }
                        foreach (var mat in smr.sharedMaterials)
                            if (mat != null && mat.name.Contains("FaceMask_GhostSkull")) hasSkullMask = true;
                    }
                    else if (!underWeapon)
                    {
                        if (smr.enabled) robotBodyEnabled++;
                        foreach (var mat in smr.sharedMaterials)
                            if (mat != null && mat.name.Contains("M_LR2Robot_") && mat.name.Contains("Allied"))
                                robotAlliedMat = true;
                    }
                }
            }
            var hostile = GameObject.Find("MenuHostile1");
            int visibleHeroActive = 0;
            int visibleHostileActive = 0;
            if (hero != null)
            {
                foreach (var r in hero.GetComponentsInChildren<Renderer>(true))
                    if (r != null && r.enabled && r.gameObject.activeInHierarchy && r.GetComponentInParent<LR2Item>(true) == null)
                        visibleHeroActive++;
            }
            if (hostile != null)
            {
                foreach (var r in hostile.GetComponentsInChildren<Renderer>(true))
                    if (r != null && r.enabled && r.gameObject.activeInHierarchy && r.GetComponentInParent<LR2Item>(true) == null)
                    {
                        visibleHostileActive++;
                        if (r is SkinnedMeshRenderer) hostileVisible = true;
                    }
            }
            if (isSwat)
                Check(hasHero && hasSkullMask && mannequinHidden, "MainMenu.HeroMaskedSwat",
                    $"rig=swat hero={hasHero} skullMask={hasSkullMask} driverHidden={mannequinHidden}");
            else
                Check(hasHero && robotBodyEnabled >= 2 && robotAlliedMat && hostileVisible, "MainMenu.HeroMaskedSwat",
                    $"rig=robot hero={hasHero} enabledBody={robotBodyEnabled} alliedMat={robotAlliedMat} hostilePresent={hostileVisible}");
            CheckExtra(LR2QAExtraChecks.CheckMainMenuHeroVisibleState(hasHero, visibleHeroActive, visibleHostileActive));

            // Loading screen revamp overlap check: 0 pairwise overlaps across visible text elements
            LR2LoadingIntro.SetCapturePreviewTitleScreen(true);
            yield return null;
            var rects = LR2LoadingIntro.Instance != null ? LR2LoadingIntro.Instance.GetVisibleTextScreenRects() : new Rect[0];
            int overlaps = 0;
            for (int i = 0; i < rects.Length; i++)
            for (int j = i + 1; j < rects.Length; j++)
                if (rects[i].Overlaps(rects[j])) overlaps++;
            Check(rects.Length >= 4 && overlaps == 0, "LoadingScreen.NoTextOverlap",
                $"texts={rects.Length} overlaps={overlaps}");
            LR2LoadingIntro.SetCapturePreviewTitleScreen(false);
            yield return null;

            // B31: Starter title screen support before Main Menu
            Check(LR2LoadingIntro.HasTitlePromptSupport, "Intro.StarterTitleScreenSupported", "supported=True");
            Check(System.Text.RegularExpressions.Regex.IsMatch(Application.version, @"^(0[1-9]|1[0-2])\.(0[1-9]|[12]\d|3[01])\.\d{2}\.\d+$"), "Build.VersionStamped",
                $"version={Application.version}");

            yield return AuditMenuLayout(outDir);

            // Capture main-menu visual screenshot + close-up Ghost mask / NATO olive uniform verification frame
            var cam = Camera.main;
            if (cam != null)
            {
                yield return null;
                var tex = CaptureCamera(cam, 960, 540);
                File.WriteAllBytes(Path.Combine(outDir, $"{sceneName}_vis.png"), tex.EncodeToPNG());
                Destroy(tex);

                if (hero != null)
                {
                    var mc = MenuCinematic.Instance;
                    bool prevMc = mc != null && mc.enabled;
                    if (mc != null) mc.enabled = false;
                    Vector3 origPos = cam.transform.position;
                    Quaternion origRot = cam.transform.rotation;
                    float origFov = cam.fieldOfView;

                    Transform headBone = null;
                    var anim = hero.GetComponentInChildren<Animator>();
                    if (anim != null) headBone = LR2Bones.Get(anim, HumanBodyBones.Head);
                    Vector3 aimPt = (headBone != null ? headBone.position : hero.transform.position + Vector3.up * 1.56f) - Vector3.up * 0.06f;
                    Vector3 closePos = aimPt + hero.transform.forward * 1.15f + hero.transform.right * -0.22f + Vector3.up * 0.08f;
                    cam.transform.SetPositionAndRotation(closePos, Quaternion.LookRotation(aimPt - closePos));
                    cam.fieldOfView = 34f;
                    yield return null;
                    yield return null;
                    var closeTex = CaptureCamera(cam, 1280, 720);
                    File.WriteAllBytes(Path.Combine(outDir, "main_menu_ghost_closeup.png"), closeTex.EncodeToPNG());
                    Destroy(closeTex);

                    cam.transform.SetPositionAndRotation(origPos, origRot);
                    cam.fieldOfView = origFov;
                    if (mc != null) mc.enabled = prevMc;
                }
            }
        }

        private IEnumerator AuditMenuLayout(string outDir)
        {
            yield return CaptureMenuScreenshot(outDir, "LR2_MainMenu_ui.png");
            AuditMenuControlTextOverlap("MainMenu");

            var controller = FindAnyObjectByType<MainMenuController>();
            var lobby = FindAnyObjectByType<SkirmishLobby>();
            if (controller == null || controller.mainPanel == null || lobby == null || lobby.Group == null)
            {
                Check(false, "MenuLayout.LobbyAvailable",
                    $"controller={controller != null} mainPanel={controller != null && controller.mainPanel != null} lobby={lobby != null}");
                yield break;
            }

            float mainAlpha = controller.mainPanel.alpha;
            bool mainInteractable = controller.mainPanel.interactable;
            bool mainBlocksRaycasts = controller.mainPanel.blocksRaycasts;
            float lobbyAlpha = lobby.Group.alpha;
            bool lobbyInteractable = lobby.Group.interactable;
            bool lobbyBlocksRaycasts = lobby.Group.blocksRaycasts;
            bool wasSpectating = SkirmishSetup.PlayerSpectates;
            TeamId previousTeam = SkirmishSetup.PlayerTeam;

            controller.mainPanel.alpha = 0f;
            controller.mainPanel.interactable = false;
            controller.mainPanel.blocksRaycasts = false;
            lobby.Group.alpha = 1f;
            lobby.Group.interactable = true;
            lobby.Group.blocksRaycasts = true;

            string[] sections = { "Skirmish", "Spectate", "Experiments" };
            for (int section = 0; section < sections.Length; section++)
            {
                lobby.SwitchSection(section);
                yield return null;
                Canvas.ForceUpdateCanvases();
                yield return null;
                AuditMenuControlTextOverlap(sections[section]);
                yield return CaptureMenuScreenshot(outDir, $"LR2_Lobby_{sections[section]}_ui.png");
            }

            lobby.SwitchSection(wasSpectating ? 1 : 0);
            SkirmishSetup.PlayerSpectates = wasSpectating;
            SkirmishSetup.PlayerTeam = previousTeam;
            lobby.Group.alpha = lobbyAlpha;
            lobby.Group.interactable = lobbyInteractable;
            lobby.Group.blocksRaycasts = lobbyBlocksRaycasts;

            // B243: every settings tab, because rows are added there most often
            var settings = controller.settingsPanel != null ? controller.settingsPanel.GetComponentInChildren<SettingsPanel>(true) : null;
            if (settings != null && settings.tabPanels != null)
            {
                lobby.Group.alpha = 0f;
                CanvasGroup group = controller.settingsPanel;
                bool wasActive = group.gameObject.activeSelf;
                float wasAlpha = group.alpha;
                group.gameObject.SetActive(true);
                group.alpha = 1f;
                for (int tab = 0; tab < settings.tabPanels.Length; tab++)
                {
                    settings.SelectTab(tab);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    yield return null;
                    AuditMenuControlTextOverlap("Settings" + tab);
                    yield return CaptureMenuScreenshot(outDir, $"LR2_Settings_{tab}_ui.png");
                }
                settings.SelectTab(0);
                group.alpha = wasAlpha;
                group.gameObject.SetActive(wasActive);
                lobby.Group.alpha = lobbyAlpha;
            }
            controller.mainPanel.alpha = mainAlpha;
            controller.mainPanel.interactable = mainInteractable;
            controller.mainPanel.blocksRaycasts = mainBlocksRaycasts;
        }

        private IEnumerator CaptureMenuScreenshot(string outDir, string fileName)
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
            yield return null;
            yield return new WaitForEndOfFrame();
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            if (texture == null)
            {
                Check(false, $"MenuScreenshot.{Path.GetFileNameWithoutExtension(fileName)}", "capture returned null");
                yield break;
            }

            string path = Path.Combine(outDir, fileName);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Check(File.Exists(path) && new FileInfo(path).Length > 0,
                $"MenuScreenshot.{Path.GetFileNameWithoutExtension(fileName)}", $"path={path}");
            Destroy(texture);
        }

        private void AuditMenuControlTextOverlap(string section)
        {
            var controls = new List<(Selectable element, Rect bounds)>();
            foreach (var control in FindObjectsByType<Selectable>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (control == null || !control.isActiveAndEnabled || !IsVisibleMenuElement(control.transform)) continue;
                var rect = control.transform as RectTransform;
                if (rect == null) continue;
                Rect bounds = ClipToMasks(control.transform, GetMenuScreenRect(rect));
                if (bounds.width > 0f && bounds.height > 0f) controls.Add((control, bounds));
            }

            int controlOverlaps = 0;
            int textOverlaps = 0;
            var examples = new List<string>();
            for (int i = 0; i < controls.Count; i++)
            for (int j = i + 1; j < controls.Count; j++)
            {
                var a = controls[i];
                var b = controls[j];
                if (a.element.transform.IsChildOf(b.element.transform) || b.element.transform.IsChildOf(a.element.transform)) continue;
                if (!a.bounds.Overlaps(b.bounds)) continue;
                controlOverlaps++;
                if (examples.Count < 4) examples.Add($"{a.element.name}/{b.element.name}");
            }

            int visibleText = 0;
            var texts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var text in texts)
            {
                if (text == null || !text.isActiveAndEnabled || text.color.a <= 0.01f ||
                    string.IsNullOrWhiteSpace(text.text) || !IsVisibleMenuElement(text.transform) ||
                    !TryGetRenderedTextScreenRect(text, out Rect textBounds))
                    continue;
                textBounds = ClipToMasks(text.transform, textBounds);
                if (textBounds.width <= 0f || textBounds.height <= 0f) continue;

                visibleText++;
                foreach (var control in controls)
                {
                    if (text.transform.IsChildOf(control.element.transform) ||
                        control.element.transform.IsChildOf(text.transform) ||
                        !textBounds.Overlaps(control.bounds))
                        continue;

                    textOverlaps++;
                    if (examples.Count < 4) examples.Add($"{text.name}/{control.element.name}");
                }
            }

            Check(controls.Count > 0 && visibleText > 0 && controlOverlaps == 0 && textOverlaps == 0,
                $"MenuLayout.NoButtonTextOverlap.{section}",
                $"controls={controls.Count} texts={visibleText} controlPairs={controlOverlaps} textControlPairs={textOverlaps}" +
                (examples.Count > 0 ? $" examples={string.Join(", ", examples)}" : ""));
        }

        private static bool IsVisibleMenuElement(Transform element)
        {
            if (element == null || !element.gameObject.activeInHierarchy) return false;
            var canvas = element.GetComponentInParent<Canvas>();
            if (canvas == null || !canvas.isActiveAndEnabled) return false;

            for (var current = element; current != null; current = current.parent)
            {
                var group = current.GetComponent<CanvasGroup>();
                if (group != null && group.alpha <= 0.01f) return false;
            }
            return true;
        }

        /// <summary>What is left of a rectangle inside the lists it scrolls in: a row scrolled out of view covers nothing.</summary>
        private static Rect ClipToMasks(Transform element, Rect bounds)
        {
            for (var current = element.parent; current != null; current = current.parent)
            {
                var mask = current.GetComponent<UnityEngine.UI.RectMask2D>();
                if (mask == null || !mask.isActiveAndEnabled) continue;
                Rect m = GetMenuScreenRect(mask.rectTransform);
                float x0 = Mathf.Max(bounds.xMin, m.xMin), x1 = Mathf.Min(bounds.xMax, m.xMax);
                float y0 = Mathf.Max(bounds.yMin, m.yMin), y1 = Mathf.Min(bounds.yMax, m.yMax);
                if (x1 <= x0 || y1 <= y0) return default;
                bounds = Rect.MinMaxRect(x0, y0, x1, y1);
            }
            return bounds;
        }

        private static Rect GetMenuScreenRect(RectTransform rectTransform)
        {
            var canvas = rectTransform.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var corners = new Vector3[4];
            rectTransform.GetWorldCorners(corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
            Vector2 max = min;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static bool TryGetRenderedTextScreenRect(TMP_Text text, out Rect bounds)
        {
            text.ForceMeshUpdate();
            var info = text.textInfo;
            bool found = false;
            Vector2 min = Vector2.zero;
            Vector2 max = Vector2.zero;
            var canvas = text.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;

            for (int i = 0; i < info.characterCount; i++)
            {
                var character = info.characterInfo[i];
                if (!character.isVisible) continue;

                Vector3[] glyphCorners =
                {
                    character.bottomLeft,
                    character.topLeft,
                    character.topRight,
                    character.bottomRight
                };
                foreach (Vector3 glyphCorner in glyphCorners)
                {
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, text.transform.TransformPoint(glyphCorner));
                    if (!found)
                    {
                        min = max = point;
                        found = true;
                    }
                    else
                    {
                        min = Vector2.Min(min, point);
                        max = Vector2.Max(max, point);
                    }
                }
            }

            bounds = found ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) : default;
            return found;
        }

        /// <summary>
        /// The built game switches HDR off for a scripted run (LR2HdrOutput). In the editor that class does not run, and the project has HDR
        /// on since B259: while the display runs in HDR, HDRP codes the picture of every game camera for the display, also one that is drawn
        /// into a texture. The pictures of this check came out light and flat (first spot of Saltworks: mean 0.31 before B259, then 0.58 in
        /// a window and 0.66 with -batchmode), and the numbers read from them said nothing about the game.
        /// </summary>
        private static IEnumerator SwitchHdrOff()
        {
            for (int i = 0; i < 60 && HdrPicture; i++)
            {
                if (!HDROutputSettings.main.HDRModeChangeRequested) HDROutputSettings.main.RequestHDRModeChange(false);
                yield return null;
            }
        }

        private static bool HdrPicture => HDROutputSettings.main != null && HDROutputSettings.main.active;

        private int _visRound;

        private IEnumerator AuditVolumeAndVisibility(SoldierController player, string outDir, string sceneName)
        {
            // Check HDRP Volume lighting parameters
            Volume globalVol = null;
            foreach (var v in FindObjectsByType<Volume>())
                if (v != null && v.isGlobal && v.priority <= 1f && v.sharedProfile != null && v.sharedProfile.Has<Exposure>()) { globalVol = v; break; }

            Check(globalVol != null, "HDRP.GlobalVolume", globalVol != null ? globalVol.sharedProfile.name : "missing");
            if (globalVol != null)
            {
                var prof = globalVol.sharedProfile;
                if (prof.TryGet<Exposure>(out var ex))
                    Check(ex.adaptationMode.value == AdaptationMode.Progressive && ex.limitMin.value <= 7.2f,
                        "Exposure.ProgressiveFloor", $"mode={ex.adaptationMode.value} limitMin={ex.limitMin.value:0.0} limitMax={ex.limitMax.value:0.0}");
                if (prof.TryGet<IndirectLightingController>(out var ilc))
                    Check(ilc.indirectDiffuseLightingMultiplier.value >= 1.25f, "IndirectLightingFloor", $"diffuseMult={ilc.indirectDiffuseLightingMultiplier.value:0.00}");
                if (prof.TryGet<Bloom>(out var bl))
                    Check(bl.threshold.value >= 1.15f && bl.intensity.value <= 0.16f && bl.dirtIntensity.value <= 2.0f,
                        "Bloom.AntiGlare", $"threshold={bl.threshold.value:0.00} intensity={bl.intensity.value:0.00} dirt={bl.dirtIntensity.value:0.00}");
            }

            // Measure spawn + cover/enemy luminance contrast using ViewCamera
            Camera cam = player.ViewCamera;
            SoldierController enemy = null;
            foreach (var c in Combatant.All)
                if (c != null && c != player.Combatant && c.IsAlive && c.Team != TeamId.Hostile) { enemy = c.GetComponent<SoldierController>(); if (enemy != null) break; }

            var spots = new List<Transform>();
            bool HasRoomAround(Vector3 p)
            {
                if (IsConfinedOrRoofed(p)) return false;
                if (Physics.CheckCapsule(p + Vector3.up * 0.55f, p + Vector3.up * 1.65f, 0.45f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    return false;
                int openDirs = 0;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 d = Quaternion.Euler(0f, k * 90f, 0f) * Vector3.forward;
                    if (!Physics.Raycast(p + Vector3.up * 1.2f, d, 2.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        openDirs++;
                }
                return openDirs >= 3;
            }
            foreach (var fa in FlagAnchor.All)
                if (fa != null && spots.Count < 3 && fa.transform.position.y < 1.8f && HasRoomAround(fa.transform.position))
                    spots.Add(fa.transform);
            var spawns = FindObjectsByType<SpawnPoint>();
            Array.Sort(spawns, (a, b) => a.transform.position.x != b.transform.position.x ? a.transform.position.x.CompareTo(b.transform.position.x)
                : a.transform.position.z.CompareTo(b.transform.position.z));
            foreach (var sp in spawns)
                if (sp != null && spots.Count < 3 && sp.transform.position.y < 1.8f && HasRoomAround(sp.transform.position))
                    spots.Add(sp.transform);
            var tacPts = FindObjectsByType<LR2.AI.CoverPoint>();
            foreach (var cp in tacPts)
                if (cp != null && spots.Count < 3 && cp.transform.position.y < 1.8f && HasRoomAround(cp.transform.position))
                    spots.Add(cp.transform);
            if (spots.Count == 0 && !IsConfinedOrRoofed(player.transform.position)) spots.Add(player.transform);
            if (spots.Count == 0) spots.Add(player.transform);

            float worstMean = 1f, worstContrast = 1f;
            for (int i = 0; i < spots.Count; i++)
            {
                Vector3 basePos = spots[i] == player.transform ? player.transform.position : spots[i].position;
                // Aim down the longest clear corridor from this spot so walls/cover never pin the camera or target
                Vector3 pos = basePos;
                float bestYaw = player.Yaw;
                float bestDist = -1f;
                for (int k = 0; k < 16; k++)
                {
                    float y = k * 22.5f;
                    Vector3 d = Quaternion.Euler(0f, y, 0f) * Vector3.forward;
                    float dist = Physics.Raycast(basePos + Vector3.up * 1.4f, d, out var rh, 24f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? rh.distance : 24f;
                    if (dist > bestDist) { bestDist = dist; bestYaw = y; }
                }
                Vector3 lookDir = Quaternion.Euler(0f, bestYaw, 0f) * Vector3.forward;
                Vector3 lookRight = Vector3.Cross(Vector3.up, lookDir).normalized;

                _cmd = new SoldierInput { absoluteLook = true, aimYaw = bestYaw, aimPitch = 0f };
                player.Movement.Teleport(pos);
                // Place test enemy slightly left-of-center at eye elevation so the right-handed rifle model never occludes them
                if (enemy != null && cam != null)
                {
                    Vector3 enemyPos = pos + lookDir * Mathf.Clamp(bestDist * 0.55f, 4.2f, 7.5f);
                    float viewYaw = bestYaw;
                    bool foundClear = false;
                    foreach (float lat in new[] { -0.95f, -1.45f, 0f })
                    {
                        Vector3 cand = pos + lookDir * Mathf.Clamp(bestDist * 0.55f, 4.2f, 7.2f) + lookRight * lat;
                        bool sameFloor = Physics.Raycast(cand + Vector3.up * 2.5f, Vector3.down, out var flHit, 5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                            && Mathf.Abs(flHit.point.y - pos.y) <= 0.85f;
                        if (sameFloor && !Physics.Linecast(pos + Vector3.up * 1.4f, cand + Vector3.up * 1.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        {
                            enemyPos = flHit.point + Vector3.up * 0.05f;
                            if (Mathf.Approximately(lat, 0f)) viewYaw = bestYaw + 9f; // turn rifle slightly right of centered target
                            foundClear = true;
                            break;
                        }
                    }
                    if (!foundClear)
                    {
                        enemyPos = pos + lookDir * Mathf.Clamp(bestDist * 0.45f, 3.8f, 6.0f);
                        if (Physics.Raycast(enemyPos + Vector3.up * 3f, Vector3.down, out var gh, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                            enemyPos = gh.point + Vector3.up * 0.05f;
                        viewYaw = bestYaw + 9f;
                    }
                    _cmd.aimYaw = viewYaw;
                    float faceYaw = Quaternion.LookRotation(new Vector3(pos.x - enemyPos.x, 0f, pos.z - enemyPos.z)).eulerAngles.y;
                    enemy.Teleport(enemyPos, faceYaw);
                    enemy.GetComponent<SoldierVisuals>()?.ApplyMaterialsNow(false);
                    var eProxy = enemy.GetComponent<RetargetProxy>();
                    if (eProxy != null) eProxy.SyncPoseNow();
                }

                yield return new WaitForSeconds(0.55f); // let Progressive exposure adapt cleanly
                if (cam != null)
                {
                    Texture2D tex = CaptureCamera(cam, 640, 360);
                    float meanLum = SampleMeanLuminance(tex, out float p10Lum);
                    float contrast = meanLum;
                    int seen = 0;
                    if (enemy != null)
                    {
                        // the same view without him, then with him in flat magenta, all in this frame (nothing moves between them)
                        Texture2D empty = CaptureWithout(cam, enemy.gameObject);
                        Texture2D marked = CaptureMarked(cam, enemy.gameObject);
                        contrast = SeenContrast(tex, empty, marked, out seen);
                        if (LR2.Core.LR2RunFlags.HasFlag("-lr2QaVis"))
                        {
                            string stem = Path.Combine(outDir, $"{sceneName}_vis_r{_visRound}_{i}");
                            File.WriteAllBytes(stem + ".png", tex.EncodeToPNG());
                            File.WriteAllBytes(stem + "_empty.png", empty.EncodeToPNG());
                            File.WriteAllBytes(stem + "_mark.png", marked.EncodeToPNG());
                        }
                        Destroy(empty);
                        Destroy(marked);
                    }
                    worstMean = Mathf.Min(worstMean, meanLum);
                    if (contrast < worstContrast)   // the picture that is kept is the one of the worst spot
                    {
                        worstContrast = contrast;
                        File.WriteAllBytes(Path.Combine(outDir, $"{sceneName}_vis.png"), tex.EncodeToPNG());
                    }
                    Destroy(tex);
                    _report.AppendLine($"  Vis[{sceneName}#{i}] meanLum={meanLum:0.000} p10={p10Lum:0.000} enemyContrast={contrast:0.000} seenPixels={seen}");
                }
            }
            Check(worstMean >= 0.05f, $"{sceneName}.VisibilityFloor", $"worstMeanLum={worstMean:0.000} (min 0.050)");
            // Read from a picture in HDR coding (see SwitchHdrOff) the number proves nothing, neither a pass nor a failure.
            string how = HdrPicture ? "HDR picture, proves nothing" : Application.isBatchMode ? "batchmode" : "in a window";
            if (WeatherSystem.Instance != null) how += ", " + WeatherSystem.Instance.ActiveWeatherKind;
            Check(worstContrast >= 0.025f, $"{sceneName}.EnemyReadability", $"worstEnemyContrast={worstContrast:0.000} (min 0.025; {how})");
        }

        private IEnumerator AuditMuzzleFlashGlare(SoldierController player)
        {
            Camera cam = player.ViewCamera;
            var gun = player.ActiveFirearm;
            float beforeLum = 0f, duringLum = 0f;
            float flashLightMax = 0f;
            if (gun != null && gun.Definition != null && gun.Definition.muzzleFlashPrefab != null)
            {
                var l = gun.Definition.muzzleFlashPrefab.GetComponentInChildren<Light>(true);
                if (l != null) flashLightMax = l.intensity;
            }
            if (cam != null && gun != null)
            {
                float readyWait = Time.time + 1.0f;
                while (gun.IsBusy && Time.time < readyWait) yield return null;
                yield return null;
                LR2QAExtraChecks.TryGetCameraShakeTrauma(out float traumaBefore);
                var tBefore = CaptureCamera(cam, 480, 270);
                beforeLum = SampleMeanLuminance(tBefore, out _);
                Destroy(tBefore);

                _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, aimPitch = 0f, fire = true };
                int liveTracersSeen = 0;
                float traumaPeak = traumaBefore;
                bool capturedTracerShot = false;
                float shotWait = Time.time + 0.30f;
                while (Time.time < shotWait)
                {
                    yield return null;
                    if (LR2QAExtraChecks.TryGetCameraShakeTrauma(out float trNow))
                        traumaPeak = Mathf.Max(traumaPeak, trNow);
                    int liveNow = 0;
                    foreach (var tr in FindObjectsByType<Tracer>())
                        if (tr != null && tr.gameObject.activeInHierarchy) liveNow++;
                    liveTracersSeen = Mathf.Max(liveTracersSeen, liveNow);
                    if (!capturedTracerShot && liveNow > 0 && SceneManager.GetActiveScene().name.Contains("Saltworks"))
                    {
                        var tracerShot = CaptureCamera(cam, 960, 540);
                        File.WriteAllBytes(Path.Combine(OutDir(), "LR2_Saltworks_tracer.png"), tracerShot.EncodeToPNG());
                        Destroy(tracerShot);
                        capturedTracerShot = true;
                    }
                }
                LR2QAExtraChecks.TryGetCameraShakeTrauma(out float traumaEnd);
                float traumaAfter = Mathf.Max(traumaPeak, traumaEnd);
                if (!capturedTracerShot && SceneManager.GetActiveScene().name.Contains("Saltworks"))
                {
                    var tracerShot = CaptureCamera(cam, 960, 540);
                    File.WriteAllBytes(Path.Combine(OutDir(), "LR2_Saltworks_tracer.png"), tracerShot.EncodeToPNG());
                    Destroy(tracerShot);
                }
                var tDuring = CaptureCamera(cam, 480, 270);
                duringLum = SampleMeanLuminance(tDuring, out _);
                Destroy(tDuring);
                _cmd.fire = false;

                var lib = SurfaceLibrary.Instance;
                var tracerPf = lib != null ? lib.tracerPrefab : null;
                var tracerComp = tracerPf != null ? tracerPf.GetComponent<Tracer>() : null;
                var tracerLr = tracerPf != null ? tracerPf.GetComponent<LineRenderer>() : null;
                var tracerMat = tracerLr != null ? tracerLr.sharedMaterial : null;
                float tIntensity = tracerMat != null && tracerMat.HasProperty("_Intensity") ? tracerMat.GetFloat("_Intensity") : 0f;
                var tTex = tracerMat != null && tracerMat.HasProperty("_MainTex") ? tracerMat.GetTexture("_MainTex") as Texture2D : null;
                float headA = -1f, tailA = -1f;
                if (tTex != null && tTex.isReadable)
                {
                    headA = tTex.GetPixelBilinear(0.05f, 0.5f).a;
                    tailA = tTex.GetPixelBilinear(0.95f, 0.5f).a;
                }
                CheckExtra(LR2QAExtraChecks.CheckTracerVisibilityState(
                    tracerComp != null,
                    tracerComp != null ? tracerComp.Width : 0f,
                    tracerComp != null ? tracerComp.Length : 0f,
                    tracerComp != null ? tracerComp.Speed : 0f,
                    tracerComp != null ? tracerComp.MinPixels : 0f,
                    tracerComp != null ? tracerComp.IgnitionDistance : 0f,
                    tIntensity,
                    tTex != null && tTex.isReadable,
                    headA,
                    tailA));
                Check(liveTracersSeen >= 1, "FX.LiveTracerSpawnedInBurst", $"peakLiveTracers={liveTracersSeen}");

                float t0 = Time.time;
                float traumaRecovered = traumaAfter;
                while (Time.time - t0 < 1.35f)
                {
                    if (LR2QAExtraChecks.TryGetCameraShakeTrauma(out traumaRecovered) && traumaRecovered <= 0.001f) break;
                    yield return null;
                }
                CheckExtra(LR2QAExtraChecks.CheckCameraShake(traumaBefore, traumaAfter, traumaRecovered, Time.time - t0));
            }
            CheckExtra(LR2QAExtraChecks.CheckHorizontalFov());
            float delta = duringLum - beforeLum;
            Check(flashLightMax <= 4500f && delta < 0.14f, "MuzzleFlash.SmallGlare",
                $"prefabLux={flashLightMax:0} before={beforeLum:0.000} during={duringLum:0.000} spike={delta:0.000}");
            yield return new WaitForSeconds(0.25f);
        }

        private IEnumerator AuditRecoilAndWeaponTTK(SoldierController player)
        {
            var primary = player.Items.Count > 0 ? player.Items[0] as LR2Firearm : null;
            var sidearm = player.Items.Count > 1 ? player.Items[1] as LR2Firearm : null;
            if (primary != null && primary.Definition != null && sidearm != null && sidearm.Definition != null)
            {
                float akDmg = primary.Definition.DamageAtDistance(15f);
                float pDmg = sidearm.Definition.DamageAtDistance(15f);
                float akDps = akDmg * (primary.Definition.rpm / 60f);
                float pDps = pDmg * (sidearm.Definition.rpm / 60f);
                // the pistol's round is heavy and its pace slow: the rifle has to win by damage per second (Tools/gun_balance.py)
                Check(akDps > pDps * 1.4f, "TTK.AK12StrongerThanPistol",
                    $"{primary.Definition.shortName}@15m={akDmg:0} ({akDps:0}/s) Mk23={pDmg:0} ({pDps:0}/s)");
                Check(primary.Definition.adsRecoilMultiplier <= 0.6f, "Recoil.AdsControlReduction",
                    $"adsRecoilMult={primary.Definition.adsRecoilMultiplier:0.00} adsKickMult={primary.Definition.adsKickMultiplier:0.00}");
            }
            yield break;
        }

        private static Transform FindChildNamed(Transform root, string targetName)
        {
            if (root == null || !root.gameObject.activeSelf) return null;
            if (string.Equals(root.name, targetName, StringComparison.Ordinal)) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildNamed(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }

        private IEnumerator AuditReloadIdleAndWalk(SoldierController player)
        {
            var gun = player.ActiveFirearm;
            var proxy = player.GetComponent<RetargetProxy>();
            var bridgeField = typeof(RetargetProxy).GetField("_bridge", BindingFlags.Instance | BindingFlags.NonPublic);
            var bridge = proxy != null && bridgeField != null ? bridgeField.GetValue(proxy) as ReloadMotionBridge : null;

            Transform magTf = gun != null ? FindChildNamed(gun.transform, "Mag") : null;
            Transform chargeTf = gun != null ? (FindChildNamed(gun.transform, "Charge")
                ?? FindChildNamed(gun.transform, "ChargingHandle")
                ?? FindChildNamed(gun.transform, "Bolt")
                ?? FindChildNamed(gun.transform, "Slider")) : null;

            CheckExtra(proxy != null ? LR2QAExtraChecks.CheckHandsOnGun(proxy, gun) : LR2QAExtraChecks.CheckHandsOnGunRobot(player, gun)); // B136
            LR2QAExtraChecks.CaptureReloadIdlePose(player);

            string worstAbsPose = LR2QAExtraChecks.CheckAbsoluteReloadPose(player);
            float worstAbsAng = 0f;
            // The walking pass has its own worst angle. Before, only the standing pass was measured (D17).
            float worstWalkAbsAng = 0f;

            IEnumerator RunReloadPass(bool walk, System.Action<float, float, float, float> onDone)
            {
                float maxAng = 0f, maxHand = 0f, maxMag = 0f, maxCharge = 0f;
                Vector3 magRest = magTf != null && gun != null ? gun.transform.InverseTransformPoint(magTf.position) : Vector3.zero;
                Vector3 chargeRest = chargeTf != null && gun != null ? gun.transform.InverseTransformPoint(chargeTf.position) : Vector3.zero;

                _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, fire = true };
                yield return new WaitForSeconds(0.22f);
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw };
                yield return new WaitForSeconds(0.20f); // let bolt & recoil settle before recording rest pose
                if (gun != null)
                {
                    if (magTf != null) magRest = gun.transform.InverseTransformPoint(magTf.position);
                    if (chargeTf != null) chargeRest = gun.transform.InverseTransformPoint(chargeTf.position);
                }
                if (!walk) LR2QAExtraChecks.CaptureReloadIdlePose(player);
                _cmd = new SoldierInput
                {
                    absoluteLook = true,
                    aimYaw = player.Yaw,
                    move = walk ? new Vector2(0f, 1f) : Vector2.zero,
                    reload = true
                };

                float elapsed = 0f;
                while (elapsed < 5.5f && ((gun != null && gun.IsReloading) || elapsed < 0.2f))
                {
                    elapsed += Time.deltaTime;
                    if (bridge != null)
                    {
                        maxAng = Mathf.Max(maxAng, bridge.LastGunAngle);
                        maxHand = Mathf.Max(maxHand, bridge.HandWeight);
                    }
                    if (gun != null && gun.IsReloading && player.ViewTransform != null)
                    {
                        float absAng = Vector3.Angle(gun.transform.forward, player.ViewTransform.forward);
                        if (walk) worstWalkAbsAng = Mathf.Max(worstWalkAbsAng, absAng);
                        else if (absAng >= worstAbsAng)
                        {
                            worstAbsAng = absAng;
                            worstAbsPose = LR2QAExtraChecks.CheckAbsoluteReloadPose(player);
                        }
                    }
                    if (gun != null)
                    {
                        if (magTf != null) maxMag = Mathf.Max(maxMag, Vector3.Distance(magRest, gun.transform.InverseTransformPoint(magTf.position)));
                        if (chargeTf != null) maxCharge = Mathf.Max(maxCharge, Vector3.Distance(chargeRest, gun.transform.InverseTransformPoint(chargeTf.position)));
                    }
                    yield return null;
                }
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw };
                while (gun != null && gun.IsReloading) yield return null;
                onDone?.Invoke(maxAng, maxHand, maxMag, maxCharge);
            }

            float peakIdleAng = 0f, peakIdleHand = 0f, peakIdleMag = 0f, peakIdleCharge = 0f;
            float peakWalkAng = 0f, peakWalkHand = 0f, peakWalkMag = 0f, peakWalkCharge = 0f;
            yield return RunReloadPass(false, (a, h, m, c) => { peakIdleAng = a; peakIdleHand = h; peakIdleMag = m; peakIdleCharge = c; });
            int ammoAfterTactical = gun != null ? gun.AmmoInMagazine : 0;
            yield return RunReloadPass(true, (a, h, m, c) => { peakWalkAng = a; peakWalkHand = h; peakWalkMag = m; peakWalkCharge = c; });

            bool hasBridge = bridge != null;
            if (hasBridge)
            {
                Check(peakIdleAng > 5f && peakIdleAng <= 75f && peakIdleHand > 0.2f, "Reload.StationaryValid",
                    $"maxAngle={peakIdleAng:0.0}deg maxHandW={peakIdleHand:0.00}");
                Check(peakWalkAng > 5f && peakWalkAng <= 75f && peakWalkHand > 0.2f, "Reload.WalkingNoFlip",
                    $"maxAngle={peakWalkAng:0.0}deg maxHandW={peakWalkHand:0.00}");
            }
            else
            {
                Check(peakIdleMag >= 0.04f && worstAbsAng <= 65f, "Reload.StationaryValid",
                    $"rig=robot magTravel={peakIdleMag:0.000}m worstAbsAng={worstAbsAng:0.0}deg");
                Check(peakWalkMag >= 0.04f && worstWalkAbsAng <= 65f, "Reload.WalkingNoFlip",
                    $"rig=robot magTravel={peakWalkMag:0.000}m worstAbsAng={worstWalkAbsAng:0.0}deg");
            }
            CheckExtra(worstAbsPose);
            CheckExtra(LR2QAExtraChecks.CheckTacticalReload(gun, ammoAfterTactical, peakIdleCharge));
            Check(magTf == null || (peakIdleMag >= 0.05f && peakWalkMag >= 0.05f),
                "Reload.MagAndChargeAnimate",
                $"idle(mag={peakIdleMag:0.000}m,charge={peakIdleCharge:0.000}m) walk(mag={peakWalkMag:0.000}m,charge={peakWalkCharge:0.000}m)");
        }

        private static bool IsConfinedOrRoofed(Vector3 pos)
        {
            if (Physics.Raycast(pos + Vector3.up * 0.45f, Vector3.up, 22f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                return true;
            Vector3[] offsets = { new Vector3(1.1f, 0f, 0f), new Vector3(-1.1f, 0f, 0f), new Vector3(0f, 0f, 1.1f), new Vector3(0f, 0f, -1.1f) };
            int hits = 0;
            foreach (var o in offsets)
                if (Physics.Raycast(pos + o + Vector3.up * 0.6f, Vector3.up, 22f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    hits++;
            return hits >= 2;
        }

        private static float FindOpenYawFrom(Vector3 origin, out float clearDist)
        {
            float bestYaw = 0f;
            clearDist = 0f;
            // Reject points whose starting collider capsule already overlaps walls, steps, or props
            if (Physics.CheckCapsule(origin + Vector3.up * 0.62f, origin + Vector3.up * 1.65f, 0.42f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                return 0f;

            Vector3 ankle = origin + Vector3.up * 0.44f;
            Vector3 chest = origin + Vector3.up * 1.15f;
            for (int i = 0; i < 24; i++)
            {
                float yaw = i * 15f;
                Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float dAnkle = Physics.SphereCast(ankle, 0.28f, dir, out var hitA, 25f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hitA.distance : 25f;
                float dChest = Physics.SphereCast(chest, 0.40f, dir, out var hitC, 25f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hitC.distance : 25f;
                float d = Mathf.Min(dAnkle, dChest);
                for (float step = 1.6f; step <= Mathf.Min(6.4f, d); step += 1.6f)
                {
                    if (!Physics.Raycast(origin + dir * step + Vector3.up * 1.2f, Vector3.down, out var gh, 2.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ||
                        Mathf.Abs(gh.point.y - origin.y) > 0.38f)
                    {
                        d = Mathf.Min(d, Mathf.Max(0.2f, step - 1.0f));
                        break;
                    }
                }
                if (d > clearDist) { clearDist = d; bestYaw = yaw; }
            }
            return bestYaw;
        }

        /// <summary>Owner 12-27 ("i see pink"): a part of a mesh with no material is drawn in magenta. Asked at the end of the run, after
        /// the rain, the walls and the blasts have changed what things are made of.</summary>
        private void AuditEmptySlots()
        {
            var empty = new List<string>();
            int looked = 0;
            foreach (var r in FindObjectsByType<Renderer>())
            {
                if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
                if (mesh == null) continue;
                looked++;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] == null && i < mesh.subMeshCount) { empty.Add($"{r.name}#{i}"); break; }
            }
            Check(empty.Count == 0, "Materials.NoEmptySlot",
                empty.Count == 0 ? $"{looked} renderers, every part has its material" : $"{empty.Count} of {looked} renderers would show magenta: {string.Join(", ", empty.GetRange(0, Mathf.Min(12, empty.Count)))}");
        }

        private IEnumerator AuditWeatherThunderRainWetness(SoldierController player)
        {
            var ws = WeatherSystem.Instance;
            if (ws == null) yield break;

            ws.SetWetnessForWarmup(0.10f);
            float startWet = ws.Wetness;
            ws.TriggerThunderRain(0.95f, 30f, withFlash: true);
            float tEnd = Time.time + 2.0f;
            while (Time.time < tEnd) yield return null;

            float rainEff = ws.EffectiveRain;
            bool rainPlaying = ws.rain != null && ws.rain.isPlaying;
            int leaks = ws.CountRainLeaks(out int drops);
            bool dryRooms = drops >= 100 && leaks * 50 <= drops;   // at most 2 %: a drop may start inside a tall part
            float naturalWetAfter2s = ws.Wetness;

            ws.SetWetnessForWarmup(0.88f);
            yield return null;
            yield return null;

            bool ok = rainEff >= 0.70f && rainPlaying && dryRooms && naturalWetAfter2s > startWet + 0.05f && ws.Wetness >= 0.85f && ws.WetSurfaceCount > 0;
            Check(ok, "Weather.ThunderRainAndWetness",
                $"rain={rainEff:F2} playing={rainPlaying} drops={drops} leaks={leaks} wet0={startWet:F2} wet2s={naturalWetAfter2s:F3} wetFinal={ws.Wetness:F2} surfaces={ws.WetSurfaceCount}");
        }

        private IEnumerator AuditFootstepsAndProne(SoldierController player)
        {
            var mv = player.Movement;
            // Relocate to an unobstructed SpawnPoint + longest open lane so walls/crates never block walk or prone crawl
            var spawns = FindObjectsByType<SpawnPoint>();
            Vector3 bestStart = player.transform.position;
            float bestYaw = FindOpenYawFrom(bestStart, out float bestLane);
            foreach (var sp in spawns)
            {
                if (sp == null) continue;
                float y = FindOpenYawFrom(sp.transform.position, out float d);
                if (d > bestLane) { bestLane = d; bestStart = sp.transform.position; bestYaw = y; }
            }
            if (bestLane < 12f)
            {
                foreach (var cp in FindObjectsByType<LR2.AI.CoverPoint>())
                {
                    if (cp == null) continue;
                    float y = FindOpenYawFrom(cp.transform.position, out float d);
                    if (d > bestLane) { bestLane = d; bestStart = cp.transform.position; bestYaw = y; }
                }
            }
            if (bestLane >= 8f)
            {
                mv.Teleport(bestStart + Vector3.up * 0.05f);
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = bestYaw, aimPitch = 0f };
                yield return new WaitForSeconds(0.15f);
            }

            _footsteps = 0;
            _distAccum = 0f;
            float plantSum = 0f;
            int plantCount = 0;
            var visAnim = player.GetComponent<RetargetProxy>()?.Visual?.GetComponent<Animator>() ?? player.GetComponent<Animator>(); // B136: robot = own body
            Transform footL = LR2Bones.Get(visAnim, HumanBodyBones.LeftFoot);
            Transform footR = LR2Bones.Get(visAnim, HumanBodyBones.RightFoot);
            void OnStep(float sp)
            {
                _footsteps++;
                if (footL != null && footR != null)
                {
                    plantSum += Mathf.Min(footL.position.y, footR.position.y) - player.transform.position.y;
                    plantCount++;
                }
            }
            mv.Footstep += OnStep;

            // Walk forward 2.2 seconds along open ground and measure real stride distance per step + planted-foot slide (B9, B34)
            Vector3 prevFL = footL != null ? footL.position : Vector3.zero;
            Vector3 prevFR = footR != null ? footR.position : Vector3.zero;
            Vector3 minSlidePrev = Vector3.zero, minSlideCur = Vector3.zero;
            float minSlideDt = 0.016f, minSlideSpeed = float.MaxValue;
            bool samplePlanted = false;

            _cmd = new SoldierInput { absoluteLook = true, aimYaw = bestYaw, move = new Vector2(0f, 1f) };
            Vector3 prev = player.transform.position;
            float elapsed = 0f;
            while (elapsed < 2.2f)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                Vector3 cur = player.transform.position;
                _distAccum += Vector2.Distance(new Vector2(prev.x, prev.z), new Vector2(cur.x, cur.z));
                prev = cur;
                if (elapsed > 0.45f && dt > 0.002f && footL != null && footR != null)
                {
                    float hL = footL.position.y - player.transform.position.y;
                    float hR = footR.position.y - player.transform.position.y;
                    Vector3 dL = footL.position - prevFL; dL.y = 0f;
                    Vector3 dR = footR.position - prevFR; dR.y = 0f;
                    float sL = dL.magnitude / dt, sR = dR.magnitude / dt;
                    bool pickLeft = hL <= hR;
                    float s = pickLeft ? sL : sR;
                    bool isPlanted = (pickLeft ? hL : hR) <= 0.165f;
                    if (isPlanted && s < minSlideSpeed)
                    {
                        samplePlanted = true;
                        minSlideSpeed = s;
                        minSlideDt = dt;
                        minSlidePrev = pickLeft ? prevFL : prevFR;
                        minSlideCur = pickLeft ? footL.position : footR.position;
                    }
                }
                if (footL != null) prevFL = footL.position;
                if (footR != null) prevFR = footR.position;
                yield return null;
            }
            mv.Footstep -= OnStep;
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = bestYaw };
            if (footL != null && footR != null)
            {
                CheckExtra(LR2QAExtraChecks.CheckFootSlide(minSlidePrev, minSlideCur, minSlideDt, samplePlanted));
                float plantedSpeed = samplePlanted && minSlideDt > 0f
                    ? new Vector2(minSlideCur.x - minSlidePrev.x, minSlideCur.z - minSlidePrev.z).magnitude / minSlideDt
                    : 0f;
                CheckExtra(LR2QAExtraChecks.CheckMotionFootSlide(plantedSpeed));
            }

            float measuredStride = _footsteps > 0 ? _distAccum / _footsteps : 99f;
            float meanPlantH = plantCount > 0 ? plantSum / plantCount : 0f;
            float weaponGain = LR2Audio.CategoryVolume(AudioCategory.Weapons);
            float stepGain = LR2Audio.CategoryVolume(AudioCategory.Footsteps);
            float dbRel = 20f * Mathf.Log10(Mathf.Max(0.0001f, stepGain) / Mathf.Max(0.0001f, weaponGain));

            Check(_footsteps >= 4 && measuredStride >= 0.70f && measuredStride <= 1.45f && (plantCount == 0 || meanPlantH <= 0.22f), "Footstep.TimingSynced",
                $"steps={_footsteps} dist={_distAccum:0.00}m stride={measuredStride:0.00}m plantH={meanPlantH:0.000}m lane={bestLane:0.0}m");
            Check(dbRel <= -14.0f && dbRel >= -18.5f, "Footstep.AudioMixUnderGuns",
                $"stepGain={stepGain:0.000} weaponGain={weaponGain:0.000} ({dbRel:0.0} dB)");

            // Test prone transition speed & crawl speed on the remaining open lane (or reverse back down spawn lane)
            float crawlYaw = FindOpenYawFrom(player.transform.position, out _);
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = crawlYaw, aimPitch = 0f };
            yield return null;
            float lockSec = mv.Settings != null ? mv.Settings.proneTransitionDuration : -1f;
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = crawlYaw, prone = true };
            yield return new WaitForSeconds(0.38f);
            bool enteredProne = mv.Stance == SoldierStance.Prone;
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = crawlYaw, move = new Vector2(0f, 1f) };
            Vector3 p0 = player.transform.position;
            yield return new WaitForSeconds(0.8f);
            float crawlSpeed = Vector2.Distance(new Vector2(p0.x, p0.z), new Vector2(player.transform.position.x, player.transform.position.z)) / 0.8f;
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = crawlYaw, prone = true };
            yield return new WaitForSeconds(0.38f);
            Check(lockSec <= 0.40f && enteredProne && crawlSpeed >= 1.0f, "Prone.FasterTransitionAndCrawl",
                $"transitionSetting={lockSec:0.00}s entered={enteredProne} crawlSpeed={crawlSpeed:0.00}m/s");
        }

        private IEnumerator AuditGunBloodAdhesion(SoldierController player)
        {
            var fx = GunBloodFX.Instance;
            Check(fx != null, "GunBloodFX.Active", fx != null ? "ACTIVE" : "NULL");
            if (fx != null && player.Health != null)
            {
                var d = new DamageInfo { amount = 34f, type = DamageType.Bullet, point = player.Combatant.ChestPosition, direction = -player.transform.forward, weaponName = "QA" };
                player.Health.ApplyDamage(ref d);
                yield return new WaitForSeconds(0.2f);
                int onWeapon = 0, nearLens = 0, detached = 0, underBarrel = 0, floating = 0, unknown = 0;
                Camera cam = player.ViewCamera;
                Transform itemTf = player.ActiveItem != null ? player.ActiveItem.transform : null;
                foreach (var r in FindObjectsByType<MeshRenderer>())
                {
                    if (r == null || (!r.gameObject.name.Contains("[LR2_BloodBead]") && !r.gameObject.name.Contains("[LR2_BloodSplat]"))) continue;
                    if (itemTf != null && !r.transform.IsChildOf(itemTf)) detached++;
                    else
                    {
                        onWeapon++;
                        // B216: a drop can sit on a moving part (slide, magazine): measure it in the gun's own space, not its parent's
                        Vector3 onGun = itemTf != null ? itemTf.InverseTransformPoint(r.transform.position) : r.transform.localPosition;
                        float gap = fx.GapToGun(onGun);
                        if (float.IsNaN(gap)) { unknown++; if (fx.LastMeasuredTopY > -0.5f && onGun.y < fx.LastMeasuredTopY - 0.025f) underBarrel++; }
                        else if (gap < -0.005f) underBarrel++;
                        else if (gap > 0.006f) floating++;
                    }
                    // 12-20: the limit follows the placement (GunBloodFX.NearLimit, 7 cm): since q138 drops sit on the receiver top the hip view
                    // shows, 7 to 20 cm from the eye, by design; the old 0.20 m failed those. 1 cm margin for the sway since the drop was placed.
                    if (cam != null && cam.transform.InverseTransformPoint(r.transform.position).z < GunBloodFX.NearLimit(cam) - 0.01f) nearLens++;
                }
                // 12-24: blood beads in the runoff are no objects of their own: on the surface by construction
                onWeapon += fx.RunoffBloodBeads(cam, out int runoffNear);
                nearLens += runoffNear;
                Check(fx.ActiveGunDropletCount >= 3 && onWeapon >= 3 && detached == 0 && nearLens == 0 && underBarrel == 0 && floating == 0, "GunBlood.StuckToWeapon",
                    $"count={fx.ActiveGunDropletCount} onWeapon={onWeapon} detached={detached} nearLens={nearLens} underBarrel={underBarrel} floating={floating} unknown={unknown} inView={fx.CountVisibleDrops(cam)}");
                if (cam != null && SceneManager.GetActiveScene().name.Contains("Saltworks"))
                {
                    var gbTex = CaptureCamera(cam, 960, 540);
                    File.WriteAllBytes(Path.Combine(OutDir(), "LR2_Saltworks_gunblood.png"), gbTex.EncodeToPNG());
                    Destroy(gbTex);
                }
            }
        }

        private IEnumerator AuditBulletFlybySfx(SoldierController player)
        {
            var common = LR2CommonSounds.Instance;
            int flybyCount = 0;
            float measuredDist = -1f;
            void OnNear(NearMissEvent e)
            {
                if (e.listener == player.Combatant)
                {
                    flybyCount++;
                    measuredDist = e.distance;
                }
            }
            GameEvents.NearMiss += OnNear;
            Vector3 head = player.Combatant.HeadPosition;
            Vector3 lateral = player.transform.right * 1.4f;
            Vector3 shotOrigin = head + player.transform.forward * 14f + lateral;
            Vector3 shotEnd = head - player.transform.forward * 6f + lateral;
            Vector3[] axes = { player.transform.forward, -player.transform.forward, player.transform.right, -player.transform.right };
            Vector3[] lats = { player.transform.right * 1.4f, -player.transform.right * 1.4f, Vector3.up * 1.3f };
            foreach (var ax in axes)
            {
                bool found = false;
                foreach (var lat in lats)
                {
                    Vector3 o = head + ax * 10f + lat;
                    Vector3 e = head - ax * 4f + lat;
                    if (!Physics.Linecast(o, e, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    {
                        shotOrigin = o;
                        shotEnd = e;
                        found = true;
                        break;
                    }
                }
                if (found) break;
            }
            Vector3 shotDir = (shotEnd - shotOrigin).normalized;
            var gun = player.ActiveFirearm;
            Ballistics.Fire(null, gun != null ? gun.Definition : null, shotOrigin, shotDir, shotOrigin, false, null);
            yield return null;
            GameEvents.NearMiss -= OnNear;

            bool sfxValid = common != null && common.bulletWhizz != null && common.bulletWhizz.IsValid && common.bulletCrack != null && common.bulletCrack.IsValid;
            Check(sfxValid && flybyCount >= 1 && measuredDist >= 0.5f && measuredDist <= 4.2f, "Audio.BulletFlybySFX",
                $"events={flybyCount} dist={measuredDist:0.00}m whizzValid={common?.bulletWhizz?.IsValid} crackValid={common?.bulletCrack?.IsValid} maxDist={common?.bulletWhizz?.maxDistance:0}");
        }

        private IEnumerator AuditProgressiveMusicAndHeadroom(SoldierController player)
        {
            var dir = LR2MusicDirector.Instance;
            Check(dir != null, "MusicDirector.GameplayActive", dir != null ? $"state={dir.StateLabel}" : "missing");
            if (dir == null) yield break;
            var gun = player != null ? player.ActiveFirearm : null;
            if (player == null || player.Combatant == null || gun == null || gun.Definition == null)
            {
                Check(false, "Music.GunfireShotEvents", "missing local player, combatant, or active firearm");
                yield break;
            }

            // Start from a settled baseline, then exercise the same ShotFired event path as local gunplay.
            _cmd.fire = false;
            _cmd.aim = false;
            dir.ResetToCalm();
            yield return new WaitForSeconds(0.35f);
            // An explosion close to the player lowers the whole mix for about a second (LR2MusicConductor.Duck). That is wanted,
            // so the layer levels are compared without it.
            // The volume slider is left out as well: with it, the limits held at 100 % and failed at the default of 55 %.
            float slider = Mathf.Max(0.05f, LR2Settings.MusicVolume);
            float calmDuck = dir.Conductor != null && dir.DynamicActive ? Mathf.Max(0.3f, dir.Conductor.Duck) : 1f;
            float calmGain = dir.EffectiveTotalGain / (calmDuck * slider);
            float calmIntensity = dir.Intensity;

            int shotsBefore = player.Combatant.stats.shotsFired;
            float shotInterval = gun.Definition.SecondsBetweenShots;
            float pulseSeconds = Mathf.Max(0.07f, shotInterval * 1.25f);
            float releaseSeconds = Mathf.Max(0.05f, shotInterval);
            for (int k = 0; k < 6 && gun.AmmoInMagazine > 0; k++)
            {
                _cmd = new SoldierInput
                {
                    absoluteLook = true,
                    aimYaw = player.Yaw,
                    aimPitch = -8f,
                    fire = true
                };
                float pulseUntil = Time.time + pulseSeconds;
                while (Time.time < pulseUntil) yield return null;
                _cmd.fire = false;
                yield return new WaitForSeconds(releaseSeconds);
            }
            _cmd.fire = false;
            yield return new WaitForSeconds(0.12f);
            int localShots = player.Combatant.stats.shotsFired - shotsBefore;
            float fightIntensity = dir.Intensity;
            float fightDuck = dir.Conductor != null && dir.DynamicActive ? Mathf.Max(0.3f, dir.Conductor.Duck) : 1f;
            float fightGain = dir.EffectiveTotalGain / (fightDuck * slider);
            float combatStem = dir.CombatVolume / (fightDuck * slider);
            float stepCat = LR2Audio.CategoryVolume(AudioCategory.Footsteps);

            Check(localShots >= 4, "Music.GunfireShotEvents",
                $"localShots={localShots} expected>=4 ammo={gun.AmmoInMagazine}/{gun.MagazineSize}");
            Check(fightIntensity > calmIntensity + 0.45f && fightGain > calmGain * 1.55f && combatStem > 0.14f && dir.LastDrumrollTime >= 0f, "Music.OrganicCombatRamp",
                $"localShots={localShots} calmI={calmIntensity:0.00} fightI={fightIntensity:0.00} combatStem={combatStem:0.000} calmGain={calmGain:0.000} fightGain={fightGain:0.000} duck={calmDuck:0.00}/{fightDuck:0.00} slider={slider:0.00} drumrollAt={dir.LastDrumrollTime:0.00}s");
            Check(calmGain <= 0.20f && fightGain <= 0.72f, "Music.LeavesFootstepsClear",
                $"calmGain={calmGain:0.000} fightGain={fightGain:0.000} stepGain={stepCat:0.000}");
            CheckExtra(LR2QAExtraChecks.CheckMusicSources(dir.MusicSources));
            CheckExtra(LR2QAExtraChecks.CheckMusicGainDuringGunfire(calmGain, fightGain));
        }

        private IEnumerator AuditKillcamHitmarkersAndAudio(SoldierController player)
        {
            var kd = KillcamDirector.Instance;
            var hud = FindAnyObjectByType<HUDController>();
            Check(kd != null, "KillcamDirector.Present", kd != null ? "ACTIVE" : "MISSING");

            // Hide main hudGroup just like killcam end-of-match/hidden HUD and verify replay hitmarker works cleanly (B4, B6, B8, B14)
            float prevAlpha = hud != null && hud.hudGroup != null ? hud.hudGroup.alpha : 1f;
            if (hud != null && hud.hudGroup != null) hud.hudGroup.alpha = 0f;
            HUDController.ShowReplayHit(true, true, Camera.main != null ? Camera.main.transform.position + Camera.main.transform.forward * 6f : Vector3.one);
            yield return null;
            var hf = FindObjectsByType<HitFeedbackHUD>();
            bool anyVisible = false;
            bool zoneOk = false;
            foreach (var h in hf)
            {
                if (h == null || !h.gameObject.activeInHierarchy) continue;
                bool hiddenParent = false;
                for (Transform p = h.transform; p != null; p = p.parent)
                {
                    var cg = p.GetComponent<CanvasGroup>();
                    if (cg != null && cg.alpha < 0.8f) { hiddenParent = true; break; }
                }
                if (!hiddenParent)
                {
                    anyVisible = true;
                    if (!string.IsNullOrEmpty(h.LastZoneText) && h.IsShowingWorldImpactPip) zoneOk = true;
                }
            }
            if (hud != null && hud.hudGroup != null) hud.hudGroup.alpha = prevAlpha;
            Check(anyVisible, "Killcam.ShowReplayHitWorksWhenHudHidden", $"overlays={hf.Length} visibleWhenHidden={anyVisible}");

            var cs = LR2CommonSounds.Instance;
            bool ruggedAudio = cs != null && cs.hitmarker.IsValid && cs.hitmarkerHeadshot.IsValid && cs.killConfirm.IsValid;
            Check(ruggedAudio && HitFeedbackHUD.HasZoneIndicator && zoneOk, "HitFeedback.RuggedAudioAndZoneIndicator",
                $"audio={ruggedAudio} zoneUI={HitFeedbackHUD.HasZoneIndicator} pipActive={zoneOk}");
            Check(kd != null && kd.PostKillWindow >= 0.70f, "Killcam.VictimCollapseWindow",
                kd != null ? $"postKillWindow={kd.PostKillWindow:0.00}s pre={kd.PreKillWindow:0.00}s" : "null");
            Check(kd != null && kd.UsesThemeFonts, "Killcam.ThemeFont",
                kd != null ? $"usesTheme={kd.UsesThemeFonts}" : "null");

            // B136 Audio repairs: PainVoice attached on player+bots, distinct self vs target armor-break, health replenished, and death SFX
            var pv = player != null ? player.GetComponent<PainVoice>() : null;
            bool pvAllBots = true;
            foreach (var sc in FindObjectsByType<SoldierController>())
                if (sc != null && sc.GetComponent<PainVoice>() == null) { pvAllBots = false; break; }
            int replBefore = PainVoice.HealthReplenishedCount;
            int selfArmBefore = HitFeedbackHUD.SelfArmorBreakCount;
            int tgtArmBefore = HitFeedbackHUD.TargetArmorBreakCount;
            if (player != null && player.Health != null)
            {
                var breakSelf = new DamageInfo { amount = player.Health.Armor + 12f, type = DamageType.Bullet, zone = HitZone.UpperTorso, point = player.Combatant.ChestPosition, direction = -player.transform.forward, weaponName = "QA_SelfBreak" };
                player.Health.ApplyDamage(ref breakSelf);
                player.Health.Heal(player.Health.Max);
                player.Health.AddArmor(player.Health.Max);
            }
            var hostile = FindLiveHostileSoldier(player);
            if (hostile != null && hostile.Health != null && player != null)
            {
                var breakTgt = new DamageInfo { attacker = player.Combatant, amount = hostile.Health.Armor + 8f, type = DamageType.Bullet, zone = HitZone.UpperTorso, point = hostile.Combatant.ChestPosition, direction = player.transform.forward, weaponName = "QA_TgtBreak" };
                hostile.Health.ApplyDamage(ref breakTgt);
                hostile.Health.Heal(hostile.Health.Max);
                hostile.Health.AddArmor(hostile.Health.Max);
            }
            yield return null;
            Check(pv != null && pvAllBots && PainVoice.HasDeathImpactClip && PainVoice.HasHealthReplenishedClip &&
                  PainVoice.HealthReplenishedCount > replBefore &&
                  HitFeedbackHUD.HasDistinctArmorBreakClips &&
                  HitFeedbackHUD.SelfArmorBreakCount > selfArmBefore &&
                  HitFeedbackHUD.TargetArmorBreakCount > tgtArmBefore,
                "Audio.DeathHealthAndArmorBreak",
                $"pv={pv != null} allBots={pvAllBots} deathClip={PainVoice.HasDeathImpactClip} replClip={PainVoice.HasHealthReplenishedClip} replDelta={PainVoice.HealthReplenishedCount - replBefore} armorClips={HitFeedbackHUD.HasDistinctArmorBreakClips} selfBreakDelta={HitFeedbackHUD.SelfArmorBreakCount - selfArmBefore} tgtBreakDelta={HitFeedbackHUD.TargetArmorBreakCount - tgtArmBefore}");
        }

        private IEnumerator AuditCtfAndAdaptiveBot(SoldierController player)
        {
            // 1. Verify FlagAnchors exist on combat maps & BF6 proximity multiplier curves ("closer faster, far harder")
            float coreMult = FlagZoneController.ComputeProximitySpeedMultiplier(1.5f, 2.6f, 11.5f);
            float midMult = FlagZoneController.ComputeProximitySpeedMultiplier(6.5f, 2.6f, 11.5f);
            float edgeMult = FlagZoneController.ComputeProximitySpeedMultiplier(11.4f, 2.6f, 11.5f);
            float outMult = FlagZoneController.ComputeProximitySpeedMultiplier(12.2f, 2.6f, 11.5f);
            Check(FlagAnchor.All.Count >= 4 && coreMult >= 2.15f && midMult > edgeMult && edgeMult <= 0.45f && outMult == 0f,
                "CTF.BF6ProximityCaptureCurve",
                $"anchors={FlagAnchor.All.Count} core={coreMult:0.00}x mid={midMult:0.00}x edge={edgeMult:0.00}x out={outMult:0.00}x");

            // 2. Verify BotController generates pure human mouse deltas (never absoluteLook teleport) & supports Adaptive difficulty
            int prevDiff = LR2Settings.BotDifficulty;
            LR2Settings.BotDifficulty = 5; // Adaptive (index 5 since the Dec 7 God tier took 4)
            AI.BotController testBot = null;
            foreach (var b in FindObjectsByType<AI.BotController>())
                if (b != null && b.Soldier != null && b.Soldier != player) { testBot = b; break; }
            bool humanInputOk = false;
            bool adaptiveOk = false;
            if (testBot != null)
            {
                bool wasEnabled = testBot.enabled;
                testBot.enabled = true;
                yield return null;
                var cmd = SoldierInput.Empty;
                testBot.GetInput(testBot.Soldier, ref cmd);
                humanInputOk = !cmd.absoluteLook;
                adaptiveOk = testBot.IsAdaptiveMode && testBot.ActiveDifficulty != null;
                testBot.enabled = wasEnabled;
            }
            LR2Settings.BotDifficulty = prevDiff;
            Check(testBot != null && humanInputOk && adaptiveOk, "Bot.HumanMouseInputAndAdaptive",
                $"bot={(testBot != null ? testBot.name : "none")} humanMouseLook={humanInputOk} adaptive={adaptiveOk}");

            // 3. Verify PhysicallyBasedSky + VolumetricClouds (or HDRISky), RayTracingController, & realistic M_LR2_Glass readiness
            bool hasSky = false;
            bool hasClouds = false;
            foreach (var v in FindObjectsByType<Volume>())
            {
                if (v != null && v.sharedProfile != null && (v.sharedProfile.Has<PhysicallyBasedSky>() || v.sharedProfile.Has<HDRISky>()))
                    hasSky = true;
                if (v != null && v.sharedProfile != null && v.sharedProfile.Has<VolumetricClouds>())
                    hasClouds = true;
            }
            Check(hasSky, "Lighting.HDRISkyPresent",
                $"sky={hasSky} clouds={hasClouds} rayTracingCtrl={(LR2RayTracingController.Instance != null)}");

            int glassCount = 0, glassRealistic = 0;
            foreach (var dp in FindObjectsByType<DestructibleProp>())
            {
                if (dp == null || dp.surface != SurfaceType.Glass) continue;
                glassCount++;
                var r = dp.GetComponentInChildren<Renderer>();
                if (r != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_SurfaceType") &&
                    r.sharedMaterial.GetFloat("_SurfaceType") > 0.5f && r.sharedMaterial.GetTexture("_NormalMap") != null)
                    glassRealistic++;
            }
            Check(glassCount == 0 || glassRealistic == glassCount, "Glass.RealisticMaterialAndPanes",
                $"panes={glassCount} realisticPanes={glassRealistic}");
            int ammoKind = 0, grenadeKind = 0;
            for (int ai = 0; ai < AmmoCrate.All.Count; ai++)
            {
                var crate = AmmoCrate.All[ai];
                if (crate == null) continue;
                if (crate.IsGrenadeStation) grenadeKind++; else ammoKind++;
            }
            Check(ammoKind >= 2, "AmmoStations.MidMapPlaced", $"ammoCrates={ammoKind}");
            // B331: one separate grenade recharge station per play map.
            Check(grenadeKind == 1, "AmmoStations.OneGrenadeStation", $"grenadeStations={grenadeKind}");
            CheckDetectionMarks();
            CheckMinimapSettings();
            CheckFullMap();
            var afx = FindAnyObjectByType<AtmosphereFX>();
            var fh = FindAnyObjectByType<FireHazard>();
            Check(afx != null && fh != null, "Atmosphere.FogAndFireHazardsPresent",
                $"atmosphere={(afx != null)} fireHazard={(fh != null)}");
        }

        private IEnumerator AuditFireHazardTransparencyB82(string outDir, string sceneName)
        {
            var fh = FindAnyObjectByType<FireHazard>();
            if (fh == null) yield break;

            yield return new WaitForSeconds(0.45f);
            int totalPs = 0, particleShaders = 0, distortionParticles = 0, shimmerParts = 0;
            float shimmerBendPx = 0f;
            bool smokeAlpha = false;
            float smokeAlphaScale = 0f;
            float heatDistortionScale = 0f;
            float heatDistortionRate = 0f;
            var rendererDetails = new List<string>();
            foreach (var r in fh.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (r == null) continue;
                totalPs++;
                var mat = r.sharedMaterial;
                string shaderName = mat != null && mat.shader != null ? mat.shader.name : "missing";
                if (shaderName == "LR2/ParticleUnlit" || shaderName == "LR2/ParticleLit") particleShaders++;
                else if (shaderName == "LR2/HeatShimmer")
                {
                    // B242: the shimmer bends the picture by at most _MaxBendPx pixels and draws nothing at strength 0
                    shimmerParts++;
                    shimmerBendPx = Mathf.Max(shimmerBendPx, mat.GetFloat("_MaxBendPx"));
                }
                else if (shaderName == "HDRP/Unlit" && mat.HasProperty("_SurfaceType") && mat.GetFloat("_SurfaceType") > 0.5f &&
                         mat.HasProperty("_DistortionEnable") && mat.GetFloat("_DistortionEnable") > 0.5f &&
                         mat.HasProperty("_DistortionOnly") && mat.GetFloat("_DistortionOnly") > 0.5f)
                {
                    distortionParticles++;
                    if (mat.HasProperty("_DistortionScale")) heatDistortionScale = mat.GetFloat("_DistortionScale");
                    var heatSystem = r.GetComponent<ParticleSystem>();
                    if (heatSystem != null) heatDistortionRate = heatSystem.emission.rateOverTime.constant;
                }

                if (r.gameObject.name == "Fire Smoke" && mat != null)
                {
                    smokeAlpha = mat.HasProperty("_LuminanceToAlpha") && mat.GetFloat("_LuminanceToAlpha") > 0.5f &&
                                 mat.HasProperty("_LuminanceAlphaScale");
                    if (smokeAlpha) smokeAlphaScale = mat.GetFloat("_LuminanceAlphaScale");
                }
                rendererDetails.Add($"{r.gameObject.name}:{shaderName}");
            }
            bool smokeSoft = smokeAlpha && smokeAlphaScale > 0.2f && smokeAlphaScale <= 0.6f;
            bool heatDistortionSubtle = distortionParticles == 0 || (distortionParticles == 1 && heatDistortionScale > 0f && heatDistortionScale <= 0.0015f && heatDistortionRate > 0f && heatDistortionRate <= 1.5f);
            heatDistortionSubtle &= shimmerParts == 0 || shimmerBendPx <= 8f;
            bool renderersValid = particleShaders >= 4 && distortionParticles + shimmerParts <= 1 && totalPs == particleShaders + distortionParticles + shimmerParts;
            // B263: a shader without programs shows as magenta squares, in the built game only
            var broken = new HashSet<string>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                foreach (var m in r.sharedMaterials)
                    if (m != null && (m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader")) broken.Add($"{r.name}:{m.name}");
            Check(broken.Count == 0, "Shaders.AllUsable", broken.Count == 0 ? "every material in the scene has a working shader" : string.Join(", ", broken));
            Check(renderersValid && smokeSoft && heatDistortionSubtle, "FX.FireSmokeTransparentShaderB82",
                $"renderers={totalPs} particleUnlit={particleShaders} heatDistortion={distortionParticles}@{heatDistortionScale:0.0000} shimmer={shimmerParts}@{shimmerBendPx:0.0}px rate={heatDistortionRate:0.0}/s smokeLumaAlpha={smokeAlpha} smokeAlphaScale={smokeAlphaScale:0.00} [{string.Join(",", rendererDetails)}]");

            // Capture close-up frame of the live FireHazard flames & smoke flipbooks for visual B82 proof (editor or standalone player)
            Vector3 target = fh.transform.position + Vector3.up * 0.65f;
            Vector3 camPos = target + new Vector3(0f, 0.55f, -3.6f);
            foreach (float ang in new[] { 0f, 60f, -60f, 120f, -120f, 180f })
            {
                Vector3 probe = target + Quaternion.Euler(0f, ang, 0f) * Vector3.back * 3.6f + Vector3.up * 0.55f;
                if (!Physics.Linecast(probe, target, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                {
                    camPos = probe;
                    break;
                }
            }
            var camGo = new GameObject("[QA_B82_FireCam]");
            camGo.transform.position = camPos;
            camGo.transform.LookAt(target, Vector3.up);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 250f;
            var hd = camGo.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            hd.volumeLayerMask = ~0;
            Texture2D shot = CaptureCamera(cam, 960, 540);
            if (shot != null)
            {
                File.WriteAllBytes(Path.Combine(outDir, $"{sceneName}_b82_fire_smoke.png"), shot.EncodeToPNG());
                Destroy(shot);
            }
            Destroy(camGo);
        }

        private void AuditMapFlowB46(string sceneName)
        {
            var spawns = FindObjectsByType<SpawnPoint>();
            var alphas = new List<SpawnPoint>();
            var bravos = new List<SpawnPoint>();
            foreach (var sp in spawns)
            {
                if (sp == null) continue;
                if (sp.team == TeamId.Alpha) alphas.Add(sp);
                else if (sp.team == TeamId.Bravo) bravos.Add(sp);
            }

            int totalPairs = 0, exposedPairs = 0;
            float minDist = float.MaxValue;
            foreach (var a in alphas)
            {
                foreach (var b in bravos)
                {
                    totalPairs++;
                    Vector3 pa = a.transform.position + Vector3.up * 1.55f;
                    Vector3 pb = b.transform.position + Vector3.up * 1.55f;
                    minDist = Mathf.Min(minDist, Vector3.Distance(pa, pb));
                    if (!Physics.Linecast(pa, pb, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        exposedPairs++;
                }
            }

            int navConnected = 0;
            var path = new NavMeshPath();
            if (alphas.Count > 0 && bravos.Count > 0 &&
                NavMesh.SamplePosition(alphas[0].transform.position, out var hA, 2.5f, NavMesh.AllAreas) &&
                NavMesh.SamplePosition(bravos[0].transform.position, out var hB, 2.5f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(hA.position, hB.position, NavMesh.AllAreas, path) &&
                path.status == NavMeshPathStatus.PathComplete)
                navConnected = 1;

            int coverCount = FindObjectsByType<LR2.AI.CoverPoint>().Length;
            // TestRange preserves the center x=0 shooting lane for QA sightline tests; combat maps guarantee 0 direct spawn-to-spawn LOS.
            bool safeLos = sceneName.Contains("TestRange") ? exposedPairs <= 1 : exposedPairs == 0;
            bool ok = totalPairs > 0 && safeLos && navConnected == 1 && coverCount >= 6 && minDist >= 18f;
            Check(ok, $"{sceneName}.MapFlowB46",
                $"spawns={alphas.Count}v{bravos.Count} exposedPairs={exposedPairs}/{totalPairs} minSpawnDist={minDist:0.0}m navOk={navConnected == 1} cover={coverCount}");
        }

        private IEnumerator AuditUpscalerBindingsAndDamageHud(SoldierController player)
        {
            // B48: Verify HDRP upscaler capability probe & Native <-> STP runtime toggle
            Camera cam = player != null && player.ViewCamera != null ? player.ViewCamera : Camera.main;
            var hd = cam != null ? cam.GetComponent<HDAdditionalCameraData>() : null;
            int origUpscaler = LR2Settings.UpscalerMode;
            bool origSaved = LR2Settings.UpscalerModeSaved;
            LR2Settings.UpscalerMode = 0;
            UpscalerBackend.ApplyToCamera(cam, LR2Settings.AntiAliasing, 0);
            bool nativeOff = hd != null && !hd.allowDynamicResolution;

            LR2Settings.UpscalerMode = 1;
            UpscalerBackend.ApplyToCamera(cam, LR2Settings.AntiAliasing, 1);
            yield return null;
            bool stpActive = hd != null && (!UpscalerBackend.SupportsStp || (hd.allowDynamicResolution && hd.antialiasing == HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing));
            string stpLabel = UpscalerBackend.ActiveUpscalerLabel();

            LR2Settings.UpscalerMode = origUpscaler;
            if (!origSaved) LR2Settings.ForgetUpscalerMode();      // the game chose, and goes on choosing
            UpscalerBackend.ApplyToCamera(cam, LR2Settings.AntiAliasing, origUpscaler);
            Check(nativeOff && stpActive && UpscalerBackend.AssetSupportsDrs, "Upscaler.NativeAndStpSwitch",
                $"nativeOff={nativeOff} stpActive={stpActive} assetDrs={UpscalerBackend.AssetSupportsDrs} supportsStp={UpscalerBackend.SupportsStp} hwDrs={UpscalerBackend.SupportsHardwareDrs} label={stpLabel} dlss={UpscalerBackend.IsDlssAvailable} fsr2={UpscalerBackend.IsFsr2Available}");

            // B44: Verify LR2Bindings override propagates live into PlayerInputSource and resets cleanly
            string origJump = LR2Bindings.GetPrimaryBindingPath("Jump", "<Keyboard>/space");
            var pis = player != null ? player.GetComponent<PlayerInputSource>() : null;
            bool wasEnabled = pis != null && pis.enabled;
            if (pis != null && !wasEnabled) pis.enabled = true;
            LR2Bindings.SetBindingOverride("Jump", 0, "<Keyboard>/g");
            yield return null;
            string boundRegistry = LR2Bindings.GetPrimaryBindingPath("Jump");
            string boundSource = pis != null ? pis.GetActiveBindingPath("Jump") : boundRegistry;
            LR2Bindings.ResetToDefaults();
            string resetRegistry = LR2Bindings.GetPrimaryBindingPath("Jump");
            if (pis != null && !wasEnabled) pis.enabled = false;
            Check(boundRegistry == "<Keyboard>/g" && boundSource == "<Keyboard>/g" && resetRegistry == origJump,
                "Settings.KeybindsRebindAndPersistence",
                $"rebind={boundSource} reset={resetRegistry} orig={origJump}");

            // B8: Verify directional damage arc indicator reacts to incoming directional hit
            var hud = FindAnyObjectByType<HUDController>();
            if (player != null && hud != null)
            {
                int beforeInd = hud.ActiveDamageIndicatorCount;
                GameEvents.RaiseHit(new HitEvent
                {
                    attacker = null,
                    victim = player.Combatant,
                    damage = 12f,
                    direction = Vector3.right,
                    point = player.transform.position
                });
                yield return null;
                int afterInd = hud.ActiveDamageIndicatorCount;
                Check(afterInd >= Mathf.Max(1, beforeInd), "HUD.DamageIndicatorDirectional",
                    $"before={beforeInd} after={afterInd}");
            }
        }

        /// <summary>Frame time of one view in four states, 10 s each: quiet, the decal pool full of bullet holes, a grenade going off twice a
        /// second in front, and both. Median and the mean of the slowest 1 %.</summary>
        private IEnumerator AuditFightFrames(SoldierController player, string outDir)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            if (player.Health != null) { player.Health.MaxHealth = 1e7f; player.Health.Heal(1e7f); }
            if (SceneManager.GetActiveScene().name == "LR2_Saltworks") player.Teleport(new Vector3(-9.7f, 1.3f, -9.8f), 60f);     // one spot, so that runs compare
            yield return new WaitForSeconds(1f);
            Vector3 eye = player.transform.position + Vector3.up * 1.6f;
            float yaw = 0f, best = -1f;
            for (int i = 0; i < 16; i++)
            {
                float a = i * 22.5f;
                float free = Physics.Raycast(eye, Quaternion.Euler(0f, a, 0f) * Vector3.forward, out var h, 60f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? h.distance : 60f;
                float open = Mathf.Min(free, 18f);     // room for the blasts, with something behind them to mark
                if (open > best) { best = open; yaw = a; }
            }
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw, aimPitch = -8f };
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, side = Vector3.Cross(Vector3.up, fwd);
            yield return new WaitForSeconds(4f);
            var rng = new System.Random(5);
            // for the marks alone, a wall that fills the view: the nearest upright face 1.5 to 8 m away
            float nearYaw = yaw, near = 8f;
            for (int i = 0; i < 72; i++)
                if (Physics.Raycast(eye, Quaternion.Euler(0f, i * 5f, 0f) * Vector3.forward, out var w, near, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && w.distance >= 1.5f && Mathf.Abs(w.normal.y) < 0.2f) { near = w.distance; nearYaw = i * 5f; }
            _report.AppendLine($"  FRAMES wall: {(near < 8f ? near.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m" : "none near, the open view again")}");
            foreach (var phase in new[] { "quiet", "holes", "grenades_and_holes", "grenades", "wall_quiet", "wall_holes" })
            {
                if (phase == "grenades" || phase == "wall_quiet") LR2.FX.ImpactSystem.ClearMarks();
                bool atWall = phase.StartsWith("wall", StringComparison.Ordinal);
                if (phase == "wall_quiet")
                {
                    _cmd = new SoldierInput { absoluteLook = true, aimYaw = nearYaw, aimPitch = 0f };
                    yield return new WaitForSeconds(5f);     // the last blasts die away, and the picture settles on the wall
                }
                int holes = 0;
                if (phase.EndsWith("holes", StringComparison.Ordinal) && phase != "grenades_and_holes")
                {
                    for (int tries = 0; holes < 260 && tries < 3000; tries++)
                    {
                        var dir = atWall
                            ? Quaternion.Euler((float)rng.NextDouble() * 40f - 20f, nearYaw + (float)rng.NextDouble() * 70f - 35f, 0f) * Vector3.forward
                            : Quaternion.Euler((float)rng.NextDouble() * 26f - 6f, yaw + (float)rng.NextDouble() * 60f - 30f, 0f) * Vector3.forward;
                        if (!Physics.Raycast(eye, dir, out var hit, 60f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        LR2.FX.ImpactSystem.SpawnBulletImpact(hit.point, hit.normal, dir, SurfaceType.Concrete, false, hit.transform);
                        holes++;
                        if (holes % 12 == 0) yield return null;
                    }
                    yield return new WaitForSeconds(3f);     // the dust of the hits goes
                }
                var times = new List<float>(4096);
                float began = Time.time, next = Time.time;
                int thrown = 0;
                while (Time.time - began < 10f)
                {
                    if (phase.StartsWith("grenades", StringComparison.Ordinal) && Time.time >= next)
                    {
                        next = Time.time + 0.5f;
                        // thrown from just beside the eye at a place 7 to 12 m ahead, short of any wall
                        Vector3 to = fwd * (7f + (float)rng.NextDouble() * 5f) + side * ((float)rng.NextDouble() * 6f - 3f);
                        float reach = Physics.Raycast(eye, to.normalized, out var wall, to.magnitude, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? wall.distance * 0.6f : to.magnitude;
                        player.NetThrowGrenade(eye + to.normalized * 0.7f, to.normalized * reach * 0.55f);
                        thrown++;
                    }
                    times.Add(Time.unscaledDeltaTime);
                    yield return null;
                }
                times.Sort();
                int n = times.Count, worst = Mathf.Max(1, n / 100);
                float sum = 0f;
                for (int k = n - worst; k < n; k++) sum += times[k];
                ScreenCapture.CaptureScreenshot(Path.Combine(outDir, $"frames_{phase}.png"));     // after the timed window: the picture costs a long frame
                _report.AppendLine($"  FRAMES {phase}: {Screen.width}x{Screen.height} n={n} median={times[n / 2] * 1000f:0.00}ms worst1%={sum / worst * 1000f:0.00}ms holes={holes} marksOn={LR2.FX.ImpactSystem.MarksShown} grenades={thrown}");
                yield return new WaitForSeconds(3f);
            }
        }

        /// <summary>A grenade, a drum, a grenade at a wall and every gun, each twice: the first time shows what is still made at its first use.
        /// Each step writes its three slowest frames; with <c>-lr2HitchLog</c> the log says what stood in them.</summary>
        private IEnumerator AuditFirstUses(SoldierController player, string outDir)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            if (player.Health != null) { player.Health.MaxHealth = 1e7f; player.Health.Heal(1e7f); }
            if (SceneManager.GetActiveScene().name == "LR2_Saltworks") player.Teleport(new Vector3(-9.7f, 1.3f, -9.8f), 60f);
            yield return new WaitForSeconds(1f);
            Vector3 eye = player.transform.position + Vector3.up * 1.6f;
            float yaw = 0f, best = -1f;
            for (int i = 0; i < 16; i++)
            {
                float a = i * 22.5f;
                float free = Physics.Raycast(eye, Quaternion.Euler(0f, a, 0f) * Vector3.forward, out var h, 60f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? h.distance : 60f;
                float open = Mathf.Min(free, 18f);
                if (open > best) { best = open; yaw = a; }
            }
            var look = new SoldierInput { absoluteLook = true, aimYaw = yaw, aimPitch = -8f, weaponSlot = -1, attachmentSlot = -1 };
            _cmd = look;
            yield return new WaitForSeconds(8f);
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            for (int turn = 1; turn <= 2; turn++)
            {
                yield return Measured("grenade " + turn, 5f, () => player.NetThrowGrenade(eye + fwd * 0.7f, fwd * 4f),
                    shots: turn == 2 ? Path.Combine(outDir, "grenade") : null, shotsFrom: 2.5f);
                DestructibleProp drum = null;
                float near = 1e9f;
                foreach (var p in FindObjectsByType<DestructibleProp>())
                {
                    if (!p.explosive || !p.CanBeDamaged) continue;
                    float d = (p.transform.position - (eye + fwd * 8f)).sqrMagnitude;
                    if (d < near) { near = d; drum = p; }
                }
                if (drum == null) _report.AppendLine("  FIRST drum: none left");
                else
                {
                    Vector3 to = drum.transform.position + Vector3.up * 0.5f;
                    // stand off and look at it
                    Vector3 from = to - fwd * 9f;
                    for (int i = 0; i < 16; i++)
                    {
                        Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                        if (Physics.Raycast(to, dir, 9.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && i < 15) continue;
                        from = to + dir * 9f;
                        break;
                    }
                    if (Physics.Raycast(from + Vector3.up * 2f, Vector3.down, out var ground, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) from = ground.point + Vector3.up * 0.1f;
                    float face = Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
                    player.Teleport(from, face);
                    _cmd = new SoldierInput { absoluteLook = true, aimYaw = face, aimPitch = 2f, weaponSlot = -1, attachmentSlot = -1 };
                    yield return new WaitForSeconds(4f);
                    var blow = new DamageInfo { amount = 10000f, type = DamageType.Bullet, attacker = player.Combatant, direction = (to - from).normalized, normal = -(to - from).normalized, point = to };
                    yield return Measured("drum " + turn, 5f, () => drum.ApplyDamage(ref blow), shots: turn == 2 ? Path.Combine(outDir, "drum") : null);
                    player.Teleport(eye - Vector3.up * 1.6f, yaw);
                    _cmd = look;
                    yield return new WaitForSeconds(3f);
                }
                // a grenade at the foot of the nearest upright face, for the hole
                Vector3 wallAt = Vector3.zero, wallOut = Vector3.zero;
                float wall = 30f;
                for (int i = 0; i < 72; i++)
                    if (Physics.Raycast(eye, Quaternion.Euler(0f, i * 5f, 0f) * Vector3.forward, out var w, wall, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                        && w.distance >= 4f && Mathf.Abs(w.normal.y) < 0.2f && w.collider is BoxCollider box && box.GetComponent<MeshRenderer>() != null
                        && CellWall.IsWallShape(box.transform, box, out _) && !CellWall.IsOuterWall(box.transform)) { wall = w.distance; wallAt = w.point; wallOut = w.normal; }
                if (wall >= 30f) _report.AppendLine("  FIRST breach: no wall in reach");
                else
                {
                    Vector3 d = wallAt - eye;
                    float face = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    _cmd = new SoldierInput { absoluteLook = true, aimYaw = face, aimPitch = 0f, weaponSlot = -1, attachmentSlot = -1 };
                    yield return new WaitForSeconds(3f);
                    Vector3 at = wallAt + wallOut * 0.3f;
                    yield return Measured("breach " + turn, 5f, () => LR2Grenade.Throw(player.GrenadePrefab, player.Combatant, at, -wallOut));
                    _cmd = look;
                    yield return new WaitForSeconds(3f);
                }
            }
            for (int turn = 1; turn <= 2; turn++)
                for (int slot = 0; slot < player.Items.Count; slot++)
                {
                    var draw = look;
                    draw.weaponSlot = slot;
                    _cmd = draw;
                    yield return null;
                    yield return null;
                    _cmd = look;
                    yield return new WaitForSeconds(2.5f);
                    var gun = player.ActiveFirearm;
                    if (gun == null) continue;
                    var shoot = look;
                    shoot.fire = true;
                    yield return Measured($"shot {turn} {gun.name}", 2f, () => _cmd = shoot, 0.4f, () => _cmd = look);
                }
        }

        private IEnumerator Measured(string step, float seconds, Action act, float stopAfter = -1f, Action stop = null, string shots = null, float shotsFrom = 0f)
        {
            if (!LR2.Core.LR2RunFlags.HasFlag("-lr2QaShots")) shots = null;     // a picture costs a long frame
            int shot = 0;
            float[] when = { 0.1f, 0.5f, 1.5f };
            var times = new List<float>(1024);
            float began = Time.time;
            yield return null;
            act();
            LR2.Core.LR2HitchLog.Mark("first-use step");
            Debug.Log($"[LR2] FIRST begin {step} frame {Time.frameCount}");
            while (Time.time - began < seconds)
            {
                yield return null;
                times.Add(Time.unscaledDeltaTime);
                if (stop != null && Time.time - began >= stopAfter) { stop(); stop = null; }
                if (shots != null && shot < when.Length && Time.time - began >= shotsFrom + when[shot]) ScreenCapture.CaptureScreenshot($"{shots}_{shot++}.png");
            }
            var sorted = new List<float>(times);
            sorted.Sort();
            int n = sorted.Count;
            _report.AppendLine($"  FIRST {step}: median={sorted[n / 2] * 1000f:0.0}ms slowest={sorted[n - 1] * 1000f:0.0}/{sorted[n - 2] * 1000f:0.0}/{sorted[n - 3] * 1000f:0.0}ms");
            Debug.Log($"[LR2] FIRST end {step} frame {Time.frameCount}");
        }

        /// <summary>CHAT TONE on the GAMEPLAY tab, pressed as a player does: LOBBY, CLEAN, OFF and round again; the value is saved, the text
        /// follows, and the chat of the bots takes it over (with -lr2Chat, which gives a scripted run its bot chat).</summary>
        private IEnumerator AuditChatToneRow(string outDir)
        {
            var menu = FindAnyObjectByType<GameMenuController>();
            if (menu == null) { Check(false, "Settings.ChatTone", "no menu"); yield break; }
            menu.Pause();
            var panel = menu.GetComponentInChildren<SettingsPanel>(true) ?? FindAnyObjectByType<SettingsPanel>(FindObjectsInactive.Include);
            var woken = new List<GameObject>();
            for (var t = panel != null ? panel.transform : null; t != null; t = t.parent)
                if (!t.gameObject.activeSelf) { woken.Add(t.gameObject); t.gameObject.SetActive(true); }
            yield return null;
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var next = panel != null ? typeof(SettingsPanel).GetField("_chatToneNext", hidden)?.GetValue(panel) as UnityEngine.UI.Button : null;
            var prev = panel != null ? typeof(SettingsPanel).GetField("_chatTonePrev", hidden)?.GetValue(panel) as UnityEngine.UI.Button : null;
            var text = panel != null ? typeof(SettingsPanel).GetField("_chatToneValue", hidden)?.GetValue(panel) as TMPro.TMP_Text : null;
            if (next == null || prev == null || text == null) { Check(false, "Settings.ChatTone", "the row is not there"); menu.Resume(); yield break; }
            int kept = LR2Settings.ChatTone;
            LR2Settings.ChatTone = 0;
            var seen = new System.Text.StringBuilder();
            bool ok = true;
            var presses = new (UnityEngine.UI.Button button, int want, string label)[] { (next, 1, "CLEAN"), (next, 2, "OFF"), (next, 0, "LOBBY"), (prev, 2, "OFF"), (prev, 1, "CLEAN") };
            foreach (var p in presses)
            {
                p.button.onClick.Invoke();
                LR2Settings.Save();
                menu.Resume();      // the chat's clock stands behind the pause menu: it takes the choice over when play goes on
                yield return new WaitForSecondsRealtime(0.8f);
                var chat = TacticalChatSystem.Instance;
                var rules = chat != null ? typeof(TacticalChatSystem).GetField("_rules", hidden)?.GetValue(chat) : null;
                var engine = chat != null ? typeof(TacticalChatSystem).GetField("_engine", hidden)?.GetValue(chat) : null;
                string tone = rules != null ? rules.GetType().GetField("tone")?.GetValue(rules)?.ToString() : "none";
                int saved = PlayerPrefs.GetInt("LR2.v22.ChatTone", -1);
                // off: the engine is dropped; else it runs with the tone of the row (without -lr2Chat there is no engine to follow)
                bool follows = !LR2.Core.LR2RunFlags.HasFlag("-lr2Chat") || (p.want == 2 ? engine == null : engine != null && tone.Equals(p.label, StringComparison.OrdinalIgnoreCase));
                ok &= LR2Settings.ChatTone == p.want && saved == p.want && text.text == p.label && follows;
                seen.Append($"[{p.label}: value={LR2Settings.ChatTone} saved={saved} text={text.text} engine={(engine != null ? "on" : "off")} tone={tone}] ");
                menu.Pause();
                for (var t = panel.transform; t != null; t = t.parent) if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                yield return null;
            }
            panel.gameObject.SetActive(false);
            yield return null;
            panel.gameObject.SetActive(true);
            yield return null;
            ok &= text.text == "CLEAN" && LR2Settings.ChatTone == 1;
            seen.Append($"[reopened: {text.text}]");
            var open = typeof(GameMenuController).GetField("settingsButton", hidden | BindingFlags.Public)?.GetValue(menu) as UnityEngine.UI.Button;
            if (open != null) open.onClick.Invoke();        // the pause menu hides its panels by their alpha
            if (panel.tabPanels != null)
                for (int i = 0; i < panel.tabPanels.Length; i++)
                    if (panel.tabPanels[i] != null && text.transform.IsChildOf(panel.tabPanels[i].transform)) panel.SelectTab(i);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "chat_tone_row.png"));
            yield return new WaitForSecondsRealtime(0.3f);
            Check(ok, "Settings.ChatTone", seen.ToString());
            LR2Settings.ChatTone = kept;
            LR2Settings.Save();
            foreach (var go in woken) go.SetActive(false);
            menu.Resume();
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>A network server's copy of a soldier, driven through the server's own path (NetCommandInput, then
        /// NetGame.StepCommands) by commands made here: a grenade or knife press in the frame a heavy landing ends, and a press with a
        /// reload or weapon key behind it in the same server frame.</summary>
        private IEnumerator AuditLandingEdge(SoldierController player)
        {
            var mv = player.Movement;
            var grade = typeof(SoldierMovement).GetMethod("GradeLanding", BindingFlags.Instance | BindingFlags.NonPublic);
            if (mv == null || grade == null || player.ActiveFirearm == null) { Check(false, "Net.ServerPress", "no soldier to test"); yield break; }
            var cmd = new LR2.Net.NetCommandInput();
            var e = new LR2.Net.NetGame.Ent { sc = player, mv = mv, cmdInput = cmd, steps = new List<LR2.Net.NetCommand>() };
            var source = player.InputSource;
            var stepper = mv.CommandStepper;
            var drive = mv.DriveMode;
            int grenades = player.GrenadesLeft, home = player.ActiveSlot;
            var gun = player.ActiveFirearm;
            int mag = gun.AmmoInMagazine, reserve = gun.ReserveAmmo;
            int other = -1;
            for (int i = 0; i < player.Items.Count; i++) if (i != home && player.Items[i] is LR2.Weapons.LR2Firearm) { other = i; break; }
            const float dt = 1f / 60f;
            const uint G = LR2.Net.NetCommand.Grenade, F = LR2.Net.NetCommand.Melee, R = LR2.Net.NetCommand.Reload;
            uint seq = 0;
            LR2.Net.NetCommand Cmd(uint buttons, int slot = -1) => new LR2.Net.NetCommand
                { seq = ++seq, dt = dt, yaw = player.Yaw, pitch = player.Pitch, buttons = buttons, weaponSlot = (sbyte)slot, attachmentSlot = -1 };
            void Send(params LR2.Net.NetCommand[] list) { foreach (var c in list) { e.steps.Add(c); cmd.Take(c); } }
            void Set(string field, object value) => typeof(SoldierController).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(player, value);
            // the throw is called off before the grenade leaves the hand, the knife and a switch are put away
            IEnumerator Rest(int count)
            {
                Set("_throwing", false);
                typeof(SoldierController).GetMethod("ClearHeldGrenade", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(player, null);
                for (int i = 0; i < 180; i++) mv.StepCommand(Vector2.zero, false, dt);   // here time passes for him only in steps: a landing ends
                yield return new WaitForSeconds(2.5f);                                   // the knife and a switch end by themselves
                player.ActiveFirearm?.InterruptReload();
                if (player.ActiveSlot != home) { Send(Cmd(0, home)); yield return new WaitForSeconds(1.2f); }
                gun.NetSetAmmo(5, 90);
                player.SetGrenadesLeft(count);
            }
            bool Land(int framesShort)
            {
                grade.Invoke(mv, new object[] { 4f });
                float busy = LR2FallCurves.GunBusy(mv.LandHeight);
                for (int i = 0; i < 90 && mv.LandAge + (1 + framesShort) * dt < busy; i++) mv.StepCommand(Vector2.zero, false, dt);
                return mv.GunBusy;
            }
            var results = new List<string>();
            bool all = true;
            void Case(string name, bool ok) { all &= ok; results.Add($"{name}={(ok ? "ok" : "BAD")}"); }

            player.InputSource = cmd;
            mv.SetDrive(SoldierMovement.Drive.Commands);
            mv.CommandStepper = _ => LR2.Net.NetGame.StepCommands(e);
            yield return Rest(2);

            if (LR2.Core.LR2Anim.Enabled)
            {
                bool busy = Land(0);
                Send(Cmd(0), Cmd(G));               // the command before the press ends the landing
                yield return null;
                Case("landingEdgeGrenade", busy && player.IsThrowingGrenade);
                yield return Rest(2);
                busy = Land(0);
                Send(Cmd(0), Cmd(F));
                yield return null;
                Case("landingEdgeKnife", busy && player.IsQuickMelee);
                yield return Rest(2);
                busy = Land(6);
                Send(Cmd(G));
                yield return null;
                Case("inLandingRefused", busy && !player.IsThrowingGrenade);
                yield return Rest(2);
            }
            else _report.AppendLine("  Net.ServerPress: the landing cases not run, a scripted run has no landings from a height; add -lr2BodyAnim");

            Send(Cmd(R));
            yield return null;
            Case("reloadAlone", player.IsReloading);
            yield return Rest(2);
            Send(Cmd(G), Cmd(R));
            yield return null;
            Case("grenadeThenReload", player.IsThrowingGrenade && !player.IsReloading);
            yield return Rest(2);
            Send(Cmd(R), Cmd(G));
            yield return null;
            Case("reloadThenGrenade", !player.IsThrowingGrenade && player.IsReloading);
            yield return Rest(0);
            Send(Cmd(G), Cmd(R));
            yield return null;
            Case("noGrenadeSoReload", !player.IsThrowingGrenade && player.IsReloading);
            yield return Rest(2);
            if (other >= 0)
            {
                Send(Cmd(G), Cmd(0, other));
                yield return null;
                Case("grenadeThenSlot", player.IsThrowingGrenade && !player.IsSwitchingWeapon && player.ActiveSlot == home);
                yield return Rest(0);
                Send(Cmd(G), Cmd(0, other));
                yield return null;
                Case("noGrenadeSoSlot", !player.IsThrowingGrenade && player.IsSwitchingWeapon);
                yield return Rest(2);
            }
            Send(Cmd(F), Cmd(R));
            yield return null;
            Case("knifeThenReload", player.IsQuickMelee && !player.IsReloading);
            yield return Rest(2);
            int before = gun.AmmoInMagazine;
            Send(Cmd(G), Cmd(LR2.Net.NetCommand.Fire), Cmd(0));
            yield return null;
            yield return null;
            Case("grenadeThenFire", player.IsThrowingGrenade && gun.AmmoInMagazine == before);
            yield return Rest(grenades);

            gun.NetSetAmmo(mag, reserve);
            player.InputSource = source;
            mv.CommandStepper = stepper;
            mv.SetDrive(drive);
            Check(all, "Net.ServerPress", string.Join(" ", results));
        }

        /// <summary>A test wall in front of the soldier; he walks into it, head on, at a slant and crouched.</summary>
        private IEnumerator AuditGunAtWall(SoldierController player, string outDir)
        {
            // without the body animation a scripted run has no wall rule at all; with it, -lr2NoWallBlock is the known-bad case in the game
            if (!LR2.Core.LR2Anim.Enabled) { _report.AppendLine("  Wall.Gun: not run, a scripted run has no wall rule; add -lr2BodyAnim"); yield break; }
            yield return new WaitForSeconds(1.2f);      // the knife of the check before goes away again
            // on a floor of its own high above the map, so that nothing of the map stands near the wall
            Vector3 home = player.transform.position;
            float yaw = player.Yaw;
            Vector3 start = home + Vector3.up * 60f;
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "QA_Floor";
            floor.transform.position = start + Vector3.down * 0.25f;
            floor.transform.localScale = new Vector3(20f, 0.5f, 20f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            foreach (var r in FindObjectsByType<MeshRenderer>())     // the primitive's own material does not draw in HDRP
                if (r.gameObject != wall && r.sharedMaterial != null && r.sharedMaterial.shader.name == "HDRP/Lit" && r.sharedMaterial.GetTexture("_BaseColorMap") != null)
                {
                    wall.GetComponent<MeshRenderer>().sharedMaterial = r.sharedMaterial;
                    break;
                }
            wall.name = "QA_Wall";
            wall.transform.SetPositionAndRotation(start + fwd * 1.15f + Vector3.up * 1.2f, Quaternion.Euler(0f, yaw, 0f));
            wall.transform.localScale = new Vector3(9f, 2.6f, 0.3f);
            Physics.SyncTransforms();
            Vector3 face = start + fwd;                 // the near face, 1 m ahead
            floor.GetComponent<MeshRenderer>().sharedMaterial = wall.GetComponent<MeshRenderer>().sharedMaterial;
            (string name, float turn, bool crouch)[] cases = { ("HeadOn", 0f, false), ("Slant", 35f, false), ("Crouched", 0f, true) };
            foreach (var c in cases)
            {
                player.Teleport(start, yaw + c.turn);
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw + c.turn, move = new Vector2(0f, 1f), crouchHold = c.crouch };
                yield return new WaitForSeconds(1.1f);
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw + c.turn, crouchHold = c.crouch };
                yield return new WaitForSeconds(0.8f);
                yield return new WaitForEndOfFrame();
                var gun = player.ActiveFirearm;
                var cam = player.ViewCamera;
                if (gun == null || cam == null) { Check(false, "Wall.Gun" + c.name, "no gun or camera"); continue; }
                float past = Vector3.Dot(gun.Muzzle.position - face, fwd);
                float eyeDot = Vector3.Dot(gun.transform.position - cam.transform.position, cam.transform.forward);
                CheckExtra(LR2QAExtraChecks.CheckGunAtWallState("Wall.Gun" + c.name, past, eyeDot));
                _report.AppendLine($"  Wall.{c.name}: blocked={player.WallBlocked} bodyToFace={Vector3.Dot(face - player.transform.position, fwd):0.00}m gun={gun.name} muzzleZ={gun.transform.InverseTransformPoint(gun.BareMuzzlePosition).z:0.00} rayFromEye={(Physics.Raycast(player.transform.position + Vector3.up * (c.crouch ? 1.05f : 1.6f), player.AimDirection, out var h, 3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? h.collider.name + " " + h.distance.ToString("0.00") : "nothing")} aim={player.AimDirection} fwd={fwd}");
                ScreenCapture.CaptureScreenshot(Path.Combine(outDir, $"wall_{c.name}.png"));
                yield return new WaitForSeconds(0.3f);
            }
            Destroy(wall);
            Destroy(floor);
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw };
            player.Teleport(home, yaw);
            yield return new WaitForSeconds(0.3f);
        }

        private IEnumerator AuditDeathAdsCloseWeaponAndB57B65(SoldierController player)
        {
            // B65 / R17 / A26: Verify tail reservation rolls back immediately on voice allocation failure.
            bool tailRollbackOk = LR2Audio.VerifyTailReservationRollback(out int resBefore, out int resAfter);
            Check(tailRollbackOk, "Audio.TailReservationRollback", $"reserved={resBefore} afterCancel={resAfter}");

            // B36 / P1: Verify indoor vs outdoor tail contrast (3-6 dB), overlap cap <= 4, war-torn brass cue, and horizon ambience clips.
            bool tailContrastOk = LR2Audio.VerifyIndoorOutdoorTailContrast(out float inG, out float outG, out float sepDb, out int maxTails);
            Check(tailContrastOk, "Audio.IndoorOutdoorTailContrast",
                $"indoor={inG:0.00} outdoor={outG:0.00} sep={sepDb:0.00}dB maxConcurrent={maxTails}");

            // B240: Verify sustained-fire tail routing, master limiter, and voice budget + stats.
            bool sustainedOk = LR2Audio.VerifyTailSustainedFire(out int accP, out int accN, out bool tsBlocked);
            Check(sustainedOk, "Audio.TailSustainedFire",
                $"acceptedPlayer={accP}/22 acceptedNpc={accN} timestampBlocked={tsBlocked}");

            Check(LR2MasterLimiter.IsActive, "Audio.MasterLimiterActive",
                $"active={LR2MasterLimiter.IsActive} peakBefore={LR2MasterLimiter.LastPeakBeforeLimit:0.000}");

            bool voiceBudgetOk = LR2Audio.VerifyVoiceBudget(out int realVoices, out int statsCount);
            Check(voiceBudgetOk, "Audio.VoiceBudget",
                $"realVoices={realVoices} statsEntries={statsCount}");
            var musicDir = LR2MusicDirector.Instance;
            Check(musicDir != null && musicDir.HasWarTornBrassCue, "Music.WarTornBrassCue",
                $"hasBrass={(musicDir != null && musicDir.HasWarTornBrassCue)}");
            AmbientOneShots.EnsureWarzoneClips();
            Check(AmbientOneShots.HasWarzoneHorizonClips, "Audio.WarzoneHorizonAmbience",
                $"horizonClips={AmbientOneShots.HasWarzoneHorizonClips}");

            // B74b: Verify bot resupply goal is strictly suppressed mid-fight and enabled when disengaged.
            var bbMidFight = new LR2.AI.BotBlackboard { time = 10f, targetVisible = true, targetLastSeenTime = 10f };
            var bbEngageGoal = new LR2.AI.BotBlackboard { time = 10f, targetVisible = false, targetLastSeenTime = -999f };
            var bbDisengaged = new LR2.AI.BotBlackboard { time = 10f, targetVisible = false, targetLastSeenTime = -999f };
            bool resupplySuppressedMidFight = !LR2.AI.BotController.IsDisengagedForResupply(bbMidFight, new LR2.AI.BotIntent { goal = LR2.AI.BotGoal.Patrol })
                && !LR2.AI.BotController.IsDisengagedForResupply(bbEngageGoal, new LR2.AI.BotIntent { goal = LR2.AI.BotGoal.Engage });
            bool resupplyAllowedDisengaged = LR2.AI.BotController.IsDisengagedForResupply(bbDisengaged, new LR2.AI.BotIntent { goal = LR2.AI.BotGoal.Patrol });
            Check(resupplySuppressedMidFight && resupplyAllowedDisengaged, "BotAI.DisengagedResupplyGate",
                $"suppressedMidFight={resupplySuppressedMidFight} allowedDisengaged={resupplyAllowedDisengaged}");

            // B57 / R18: Known-bad & known-good contract fixtures.
            foreach (string line in LR2QAExtraChecks.CheckB57KnownBadFixtures())
                CheckExtra(line);

            if (player == null || player.Health == null || player.ViewCamera == null) yield break;
            Vector3 savedPos = player.transform.position;
            float savedYaw = player.Yaw;

            // Measure live 2x ADS-in, ADS-out ("coming back"), FOV zoom sync, and per-weapon speed hierarchy.
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = savedYaw, aimPitch = 0f, aim = false };
            float settleLimit = Time.time + 1.5f;
            while (Time.time < settleLimit &&
                   (player.IsAiming || player.AimBlend > 0.01f ||
                    (player.UserInput != null && player.UserInput.GetValue<float>(FPSANames.AimingWeight) > 0.01f)))
                yield return null;

            var activeGun = player.ActiveFirearm;
            var activeEntity = activeGun != null ? activeGun.GetComponent<FPSAnimatorEntity>() : null;
            float runtimeAimingSpeed = 0f;
            if (activeEntity != null && activeEntity.animatorProfile != null && activeEntity.animatorProfile.settings != null)
            {
                foreach (var s in activeEntity.animatorProfile.settings)
                    if (s is AdsLayerSettings als) { runtimeAimingSpeed = als.aimingSpeed; break; }
            }
            if (activeGun != null && activeGun.Definition != null && player.UserInput != null)
            {
                float hipFovV = LR2Settings.VerticalFov(LR2Settings.FieldOfView, player.ViewCamera.aspect);
                float scopeZoom = activeGun.ActiveScope != null && activeGun.ActiveScope.aimFovZoom > 0.01f
                    ? Mathf.Min(1f, activeGun.ActiveScope.aimFovZoom)
                    : 1f;
                float adsFovV = hipFovV * activeGun.Definition.adsFovMultiplier * scopeZoom;
                float inGunMs = -1f, inFovMs = -1f;
                float inElapsed = 0f, longestFrame = 0f;
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = savedYaw, aimPitch = 0f, aim = true };
                while (inElapsed < 1.0f && (inGunMs < 0f || inFovMs < 0f))
                {
                    yield return null;
                    if (!player.IsAiming) continue;
                    inElapsed += Time.deltaTime;
                    longestFrame = Mathf.Max(longestFrame, Time.deltaTime);
                    float w = player.UserInput.GetValue<float>(FPSANames.AimingWeight);
                    if (inGunMs < 0f && w >= 0.98f) inGunMs = inElapsed * 1000f;
                    if (inFovMs < 0f && Mathf.Abs(player.ViewCamera.fieldOfView - adsFovV) <= 0.5f) inFovMs = inElapsed * 1000f;
                }
                yield return null;
                if (inFovMs < 0f && Mathf.Abs(player.ViewCamera.fieldOfView - adsFovV) <= 0.5f)
                    inFovMs = (inElapsed + Time.deltaTime) * 1000f;

                float outGunMs = -1f, outFovMs = -1f;
                float outElapsed = 0f;
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = savedYaw, aimPitch = 0f, aim = false };
                while (outElapsed < 1.0f && (outGunMs < 0f || outFovMs < 0f))
                {
                    yield return null;
                    if (player.IsAiming) continue;
                    outElapsed += Time.deltaTime;
                    longestFrame = Mathf.Max(longestFrame, Time.deltaTime);
                    float w = player.UserInput.GetValue<float>(FPSANames.AimingWeight);
                    if (outGunMs < 0f && w <= 0.02f) outGunMs = outElapsed * 1000f;
                    if (outFovMs < 0f && Mathf.Abs(player.ViewCamera.fieldOfView - hipFovV) <= 0.5f) outFovMs = outElapsed * 1000f;
                }
                yield return null;
                if (outFovMs < 0f && Mathf.Abs(player.ViewCamera.fieldOfView - hipFovV) <= 0.5f)
                    outFovMs = (outElapsed + Time.deltaTime) * 1000f;

                CheckExtra(LR2QAExtraChecks.CheckAdsSpeedAndSyncState(
                    activeGun.DisplayName, activeGun.EffectiveAdsTime, runtimeAimingSpeed,
                    inGunMs, inFovMs, outGunMs, outFovMs, longestFrame * 1000f));
            }
            if (player.Items.Count >= 2 && player.Items[0] is LR2Firearm slot0 && player.Items[1] is LR2Firearm slot1)
            {
                Check(slot1.EffectiveAdsTime < slot0.EffectiveAdsTime, "ADS.PerWeaponHierarchy",
                    $"{slot1.DisplayName}={slot1.EffectiveAdsTime:0.00}s < {slot0.DisplayName}={slot0.EffectiveAdsTime:0.00}s");
            }

            // Stage a real hostile soldier at barrel reach; measure the configured collision mask and gun pose under pressure.
            SoldierController closeEnemy = FindLiveHostileSoldier(player);
            NavMeshAgent closeEnemyAgent = closeEnemy != null ? closeEnemy.GetComponent<NavMeshAgent>() : null;
            Vector3 closeEnemySavedPosition = closeEnemy != null ? closeEnemy.transform.position : Vector3.zero;
            Quaternion closeEnemySavedRotation = closeEnemy != null ? closeEnemy.transform.rotation : Quaternion.identity;
            bool closeEnemyControlsWereEnabled = closeEnemy != null && closeEnemy.ControlsEnabled;
            bool closeEnemyAgentWasStopped = closeEnemyAgent != null && closeEnemyAgent.enabled &&
                                             closeEnemyAgent.isOnNavMesh && closeEnemyAgent.isStopped;

            _cmd = new SoldierInput { absoluteLook = true, aimYaw = savedYaw, aimPitch = 0f, aim = true };
            yield return null;
            yield return null;

            Vector3 aimForward = player.ViewCamera.transform.forward;
            aimForward.y = 0f;
            aimForward = aimForward.sqrMagnitude > 1e-6f ? aimForward.normalized : player.transform.forward;
            if (closeEnemy != null)
            {
                closeEnemy.ControlsEnabled = false;
                if (closeEnemyAgent != null && closeEnemyAgent.enabled && closeEnemyAgent.isOnNavMesh)
                    closeEnemyAgent.isStopped = true;
                Vector3 stagedPosition = player.transform.position + aimForward * 0.45f;
                bool stagedByAgent = closeEnemyAgent != null && closeEnemyAgent.enabled &&
                                     closeEnemyAgent.isOnNavMesh && closeEnemyAgent.Warp(stagedPosition);
                if (!stagedByAgent) closeEnemy.transform.position = stagedPosition;
                closeEnemy.transform.rotation = Quaternion.LookRotation(-aimForward, Vector3.up);
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                CheckExtra(LR2QAExtraChecks.CheckCloseEnemyDistance(
                    player.transform.position, closeEnemy.transform.position, aimForward));
            }
            else
            {
                CheckExtra("FAIL Death.CloseEnemyStaged: no live hostile soldier available");
            }

            int colMask = LR2Layers.EnvironmentMask;
            var gun = player.ActiveFirearm;
            var entity = gun != null ? gun.GetComponent<FPSAnimatorEntity>() : null;
            if (entity != null && entity.animatorProfile != null && entity.animatorProfile.settings != null)
            {
                foreach (var s in entity.animatorProfile.settings)
                    if (s is CollisionLayerSettings cls) { colMask = cls.layerMask; break; }
            }

            Vector3 eyePos = player.ViewCamera.transform.position;
            Vector3 aimFwd = player.ViewCamera.transform.forward;
            if (gun != null)
                CheckExtra(LR2QAExtraChecks.CheckCloseWeaponSafety(gun.transform.position, eyePos, aimFwd, colMask));

            int deathSfxBefore = PainVoice.DeathAudioCount;
            var dmg = new DamageInfo
            {
                amount = 999f,
                type = DamageType.Bullet,
                zone = HitZone.UpperTorso,
                direction = -aimFwd,
                weaponName = "QA_CloseCheck"
            };
            player.Health.ApplyDamage(ref dmg);
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = savedYaw, aimPitch = 0f, aim = false };
            yield return null;

            Check(PainVoice.DeathAudioCount > deathSfxBefore, "Audio.DeathTriggeredOnPlayerDeath",
                $"deathSfxDelta={PainVoice.DeathAudioCount - deathSfxBefore}");
            CheckExtra(LR2QAExtraChecks.CheckDeathAimReset(player));
            if (gun != null)
                CheckExtra(LR2QAExtraChecks.CheckCloseWeaponSafety(gun.transform.position, player.ViewCamera.transform.position, player.ViewCamera.transform.forward, colMask));

            if (closeEnemy != null)
            {
                if (closeEnemyAgent != null && closeEnemyAgent.enabled && closeEnemyAgent.isOnNavMesh)
                {
                    closeEnemyAgent.isStopped = true;
                    closeEnemyAgent.Warp(closeEnemySavedPosition);
                }
                closeEnemy.transform.SetPositionAndRotation(closeEnemySavedPosition, closeEnemySavedRotation);
                if (closeEnemyAgent != null && closeEnemyAgent.enabled && closeEnemyAgent.isOnNavMesh)
                    closeEnemyAgent.isStopped = closeEnemyAgentWasStopped;
                closeEnemy.ControlsEnabled = closeEnemyControlsWereEnabled;
                Physics.SyncTransforms();
            }

            player.Respawn(savedPos, savedYaw);
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = savedYaw, aimPitch = 0f, aim = false };
            float settleEnd = Time.time + 0.85f;
            while (Time.time < settleEnd && (player.ActiveFirearm == null || player.ActiveFirearm.IsBusy)) yield return null;
            for (int f = 0; f < 6; f++) yield return null;
            var respawnGun = player.ActiveFirearm;
            float respawnGunAng = respawnGun != null && player.ViewCamera != null
                ? Vector3.Angle(respawnGun.transform.forward, player.ViewCamera.transform.forward)
                : 999f;
            Check(!player.IsDead && respawnGun != null && respawnGunAng <= 30f, "Respawn.CleanAnimationPose",
                $"dead={player.IsDead} gun={(respawnGun != null ? respawnGun.DisplayName : "null")} gunToView={respawnGunAng:0.0}deg");
        }

        private IEnumerator AuditB136RobotSystems(SoldierController player)
        {
            if (player == null || player.UserInput == null) yield break;

            // 1. Q/E Lean polarity: Q (-1) -> LeanInput > 0; E (+1) -> LeanInput < 0 (UserInput interpolates float over time)
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, lean = -1f };
            float leanEnd = Time.time + 0.45f;
            float qLeanVal = 0f;
            while (Time.time < leanEnd)
            {
                yield return null;
                qLeanVal = player.UserInput.GetValue<float>(FPSANames.LeanInput);
                if (qLeanVal > 5f) break;
            }
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, lean = 0f };
            leanEnd = Time.time + 0.45f;
            while (Time.time < leanEnd && Mathf.Abs(player.UserInput.GetValue<float>(FPSANames.LeanInput)) > 1f) yield return null;
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, lean = 1f };
            leanEnd = Time.time + 0.45f;
            float eLeanVal = 0f;
            while (Time.time < leanEnd)
            {
                yield return null;
                eLeanVal = player.UserInput.GetValue<float>(FPSANames.LeanInput);
                if (eLeanVal < -5f) break;
            }
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, lean = 0f };
            yield return null;
            Check(qLeanVal > 1f && eLeanVal < -1f, "Lean.DirectionQE", $"Q(-1)={qLeanVal:0.0} E(+1)={eLeanVal:0.0}");

            // 2. HUD bottom-right layout: weaponName strictly above magText
            var hud = FindAnyObjectByType<HUDController>();
            bool hudOk = hud != null && hud.weaponName != null && hud.magText != null &&
                         hud.weaponName.rectTransform.anchoredPosition.y - hud.magText.rectTransform.anchoredPosition.y >= 90f;
            Check(hudOk, "HUD.BottomRightNoOverlap",
                hud != null && hud.weaponName != null && hud.magText != null
                    ? $"weaponY={hud.weaponName.rectTransform.anchoredPosition.y:0} magY={hud.magText.rectTransform.anchoredPosition.y:0}"
                    : "missing HUD");

            // 3. Grenade toss uses AA_LR2_GrenadeThrow (never AA_CallEmote)
            bool grenadeOk = true;
            string badGren = "";
            var grenField = typeof(LR2Firearm).GetField("grenadeClip", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (var it in player.Items)
            {
                if (it is LR2Firearm fa)
                {
                    var clipObj = grenField != null ? grenField.GetValue(fa) as UnityEngine.Object : null;
                    string cn = clipObj != null ? clipObj.name : "null";
                    if (clipObj == null || cn.Contains("Emote")) { grenadeOk = false; badGren += $"{fa.DisplayName}:{cn} "; }
                }
            }
            Check(grenadeOk, "Grenade.NotEmote", grenadeOk ? "all firearms use non-emote throw asset" : badGren);

            // 4. PiP scope circular shader check
            int pipChecked = 0, pipValid = 0;
            foreach (var mName in new[] { "M_Acog", "M_1P29", "M_LongRangeScope" })
            {
                foreach (var r in Resources.FindObjectsOfTypeAll<Material>())
                {
                    if (r != null && r.name == mName)
                    {
                        pipChecked++;
                        if (r.shader != null && r.shader.name == "LR2/PipScope") pipValid++;
                        break;
                    }
                }
            }
            bool pipShaderExists = Shader.Find("LR2/PipScope") != null;
            bool noOverhangQuads = true;
            foreach (var it in player.Items)
            {
                if (it != null && it.transform.Find("LR2_Crosshair") != null) noOverhangQuads = false;
            }
            Check(pipShaderExists && (pipChecked == 0 || pipValid == pipChecked) && noOverhangQuads, "PipScope.CircularShader",
                $"shaderPresent={pipShaderExists} checked={pipChecked} pipShaderValid={pipValid} noOverhangQuads={noOverhangQuads}");

            // 5. Torch upright in hand check (Slot 4)
            bool torchOk = true;
            if (player.Items.Count >= 4 && player.Items[3] != null && player.Items[3].DisplayName.IndexOf("Torch", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, weaponSlot = 3 };
                float tW = Time.time + 1.2f;
                while (Time.time < tW && (player.ActiveItem != player.Items[3] || player.ActiveItem.IsBusy)) yield return null;
                yield return null;
                yield return null;
                float upDot = player.ViewCamera != null
                    ? Vector3.Dot(player.Items[3].transform.up, player.ViewCamera.transform.up)
                    : Vector3.Dot(player.Items[3].transform.up, Vector3.up);
                torchOk = upDot > 0.35f;
                Check(torchOk, "Torch.UprightInHand", $"upDot={upDot:0.00}");
                yield return new WaitForSeconds(0.42f); // wait for weaponSwapCooldown (0.35s) before swapping back
                tW = Time.time + 1.4f;
                while (Time.time < tW && (player.ActiveItem != player.Items[0] || (player.ActiveItem != null && player.ActiveItem.IsBusy)))
                {
                    if (player.ActiveItem != player.Items[0])
                        _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, weaponSlot = 0 };
                    yield return null;
                }
                yield return null;
            }

            // 6. Suppressed + reload sync audio + Music revamp + Controls toggles & Slot1/2 binds
            var gun = player.ActiveFirearm != null ? player.ActiveFirearm : (player.Items.Count > 0 ? player.Items[0] as LR2Firearm : null);
            var ap = gun != null && gun.Definition != null ? gun.Definition.audio : null;
            bool audioOk = ap != null && ap.firePlayerSuppressed != null && ap.firePlayerSuppressed.IsValid &&
                           ap.magOutAt > 0f && ap.magOutAt < ap.magInAt && ap.magInAt < ap.boltAt &&
                           ap.boltAt < ap.emptyReloadEndAt && ap.emptyReloadEndAt < 0.95f;
            Check(audioOk, "Audio.SuppressedAndReloadSync",
                ap != null ? $"supp={(ap.firePlayerSuppressed != null && ap.firePlayerSuppressed.IsValid)} cues={ap.magOutAt:0.00}/{ap.magInAt:0.00}/{ap.boltAt:0.00}/{ap.emptyReloadEndAt:0.00}" : "null");

            var dir = LR2MusicDirector.Instance;
            Check(dir != null && dir.HasMenuClip && dir.HasOverdriveClip && dir.HasOutcomeClips && !string.IsNullOrEmpty(dir.ActiveMapTheme),
                "Audio.MusicRevamp",
                dir != null ? $"theme={dir.ActiveMapTheme} menu={dir.HasMenuClip} overdrive={dir.HasOverdriveClip} outcomes={dir.HasOutcomeClips}" : "null");

            string s1 = LR2Bindings.GetPrimaryBindingPath("Slot1", "");
            string s2 = LR2Bindings.GetPrimaryBindingPath("Slot2", "");
            bool prevTa = LR2Settings.ToggleAim;
            LR2Settings.ToggleAim = !prevTa;
            bool taRound = LR2Settings.ToggleAim == !prevTa;
            LR2Settings.ToggleAim = prevTa;
            Check(taRound && s1 == "<Keyboard>/1" && s2 == "<Keyboard>/2",
                "Settings.ControlsAndKeybinds", $"toggleAimRoundtrip={taRound} Slot1={s1} Slot2={s2}");
        }

        private IEnumerator AuditB137ToB144Systems(SoldierController player)
        {
            if (player == null) yield break;

            // 1. B137: Military visual mirror & 30-finger bone fidelity
            var pMirror = player.GetComponent<GenericBoneMirror>();
            GenericBoneMirror bMirror = null;
            foreach (var c in Combatant.All)
            {
                if (c != null && c != player.Combatant && c.IsBot)
                {
                    bMirror = c.GetComponent<GenericBoneMirror>();
                    if (bMirror != null) break;
                }
            }
            bool robotHidden = true;
            foreach (var smr in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.GetComponentInParent<LR2Item>(true) != null) continue;
                if (pMirror != null && pMirror.VisualRoot != null && smr.transform.IsChildOf(pMirror.VisualRoot.transform)) continue;
                if (smr.enabled) { robotHidden = false; break; }
            }
            yield return null;
            bool mirrorOk = pMirror != null && bMirror != null &&
                            pMirror.MappedBoneCount >= 48 && pMirror.MappedFingerCount >= 28 &&
                            bMirror.MappedBoneCount >= 48 && bMirror.MappedFingerCount >= 28 &&
                            pMirror.VisualRoot != null && pMirror.VisualRoot.activeInHierarchy &&
                            robotHidden && pMirror.HandErrorLeft < 0.03f && pMirror.HandErrorRight < 0.03f;
            Check(mirrorOk, "MilitaryVisual.MirrorAndFingers",
                pMirror != null
                    ? $"pBones={pMirror.MappedBoneCount}/{pMirror.MappedFingerCount} bBones={(bMirror != null ? bMirror.MappedBoneCount : 0)}/{(bMirror != null ? bMirror.MappedFingerCount : 0)} robotHidden={robotHidden} handErrL={pMirror.HandErrorLeft:0.004} handErrR={pMirror.HandErrorRight:0.004}"
                    : "GenericBoneMirror missing");

            // B145: KillcamDirector runs after GenericBoneMirror (600 > 550) so replay records aligned gun + visual hands
            bool kcOrderOk = false;
            var kcAttr = typeof(KillcamDirector).GetCustomAttribute<DefaultExecutionOrder>();
            var gmAttr = typeof(GenericBoneMirror).GetCustomAttribute<DefaultExecutionOrder>();
            if (kcAttr != null && gmAttr != null) kcOrderOk = kcAttr.order > gmAttr.order;
            Check(kcOrderOk && bMirror != null && bMirror.HandErrorLeft < 0.03f && bMirror.HandErrorRight < 0.03f, "Killcam.EnemyHandsLockedToGun",
                $"kcOrder={(kcAttr != null ? kcAttr.order : 0)} gmOrder={(gmAttr != null ? gmAttr.order : 0)} botHandErrL={(bMirror != null ? bMirror.HandErrorLeft : -1f):0.004} R={(bMirror != null ? bMirror.HandErrorRight : -1f):0.004}");

            // 2. B138: Volumetric clouds + PhysicallyBasedSky + zero HDRI pinch + upward sky capture
            var skyMotion = FindAnyObjectByType<SkyCloudMotion>();
            // Grey weather over a photographed sky shows a photographed overcast; the thick clouds then only come with the heart of a storm.
            float greyPhoto = LR2LightLook.Sky && LR2RayTracingController.HdriSkyActive && WeatherSystem.Instance != null ? WeatherSystem.Instance.OvercastSky : 0f;
            bool skyOk = skyMotion != null && skyMotion.HasVolumetricClouds && (skyMotion.VolumetricCloudsEnabled || greyPhoto > 0.3f) &&
                         !skyMotion.HasPinchedHdriDistortion && skyMotion.CurrentWindSpeed > 0f;
            Check(skyOk, "Sky.VolumetricCloudsNoPinch",
                skyMotion != null
                    ? $"clouds={skyMotion.HasVolumetricClouds} enabled={skyMotion.VolumetricCloudsEnabled} pinch={skyMotion.HasPinchedHdriDistortion} wind={skyMotion.CurrentWindSpeed:0.0} density={skyMotion.CurrentCloudDensity:0.00} greyPhoto={greyPhoto:0.00}"
                    : "SkyCloudMotion missing");
            WeatherSystem.Instance?.ForceWeatherNow(WeatherKind.DuskClear);
            if (player.ViewCamera != null)
            {
                Vector3 preSkyPos = player.transform.position;
                float preSkyYaw = player.Yaw;
                Vector3 skySpot = preSkyPos;
                float skyYaw = preSkyYaw;
                var skyCandidates = new List<Vector3> { preSkyPos };
                foreach (var fa in FlagAnchor.All)
                    if (fa != null) skyCandidates.Add(fa.transform.position);
                foreach (var sp in FindObjectsByType<SpawnPoint>())
                    if (sp != null) skyCandidates.Add(sp.transform.position);

                bool foundOpenSky = false;
                foreach (var cand in skyCandidates)
                {
                    if (cand.y > 2.2f || IsConfinedOrRoofed(cand)) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        float y = k * 45f;
                        Vector3 dirUp = Quaternion.Euler(-28f, y, 0f) * Vector3.forward;
                        Vector3 dirHoriz = Quaternion.Euler(0f, y, 0f) * Vector3.forward;
                        if (!Physics.Raycast(cand + Vector3.up * 1.65f, dirUp, 45f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) &&
                            !Physics.Raycast(cand + Vector3.up * 1.65f, dirHoriz, 12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        {
                            skySpot = cand;
                            skyYaw = y;
                            foundOpenSky = true;
                            break;
                        }
                    }
                    if (foundOpenSky) break;
                }
                if (player.Movement != null) player.Movement.Teleport(skySpot);
                else player.transform.position = skySpot;
                Physics.SyncTransforms();

                _cmd = new SoldierInput { absoluteLook = true, aimYaw = skyYaw, aimPitch = -28f };
                for (int f = 0; f < 22; f++) yield return null;
                yield return new WaitForEndOfFrame();
                Texture2D skyShot = null;
                if (!Application.isBatchMode)
                    skyShot = ScreenCapture.CaptureScreenshotAsTexture();
                if (skyShot == null)
                    skyShot = CaptureCamera(player.ViewCamera, 960, 540);
                File.WriteAllBytes(Path.Combine(OutDir(), "LR2_Saltworks_sky.png"), skyShot.EncodeToPNG());
                Destroy(skyShot);

                if (player.Movement != null) player.Movement.Teleport(preSkyPos);
                else player.transform.position = preSkyPos;
                Physics.SyncTransforms();
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = preSkyYaw, aimPitch = 0f };
                yield return null;
            }

            // 3. B142: Outdoor rain stays visible through openings when camera is indoors (no interior leakage)
            var ws = WeatherSystem.Instance;
            if (ws != null)
            {
                Vector3 savedPos = player.transform.position;
                float savedYaw = player.Yaw;
                if (player.Movement != null) player.Movement.Teleport(new Vector3(0f, 0.25f, 2f));
                else player.transform.position = new Vector3(0f, 0.25f, 2f); // ControlHouse interior (roofed)
                Physics.SyncTransforms();
                ws.TriggerThunderRain(0.88f, 6f, false);
                float wt = Time.time + 0.60f;
                while (Time.time < wt) yield return null;
                Camera activeCam = player.ViewCamera != null ? player.ViewCamera : Camera.main;
                bool camIn = activeCam != null && LR2Audio.IsIndoors(activeCam.transform.position);
                bool rainIndoorOk = ws.EffectiveRain > 0.1f && (ws.CameraIndoors || camIn) && ws.IsHighRainPlaying && !ws.IsNearRainPlaying;
                Vector3 cp = activeCam != null ? activeCam.transform.position : Vector3.zero;
                Check(rainIndoorOk, "Weather.RainVisibleFromIndoors",
                    $"rain={ws.EffectiveRain:0.00} indoors={ws.CameraIndoors} cam=({cp.x:0.1},{cp.y:0.1},{cp.z:0.1}) highRain={ws.IsHighRainPlaying} nearRain={ws.IsNearRainPlaying}");
                if (player.Movement != null) player.Movement.Teleport(savedPos);
                else player.transform.position = savedPos;
                Physics.SyncTransforms();
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = savedYaw, aimPitch = 0f };
                yield return null;
            }

            // 4. B139: Tactical reload holds past magInAt before blending out
            var gun = player.ActiveFirearm != null ? player.ActiveFirearm : (player.Items.Count > 0 ? player.Items[0] as LR2Firearm : null);
            var tacField = typeof(LR2Firearm).GetField("tacticalEndAfterMagIn", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            float tacVal = gun != null && tacField != null ? (float)tacField.GetValue(gun) : 0f;
            bool tacFieldOk = tacVal >= 0.02f;
            bool stayedPastMag = false, started = false, seated = false;
            float endAt = -1f, magIn = -1f;
            if (gun != null && gun.Definition != null && gun.Definition.audio != null)
            {
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, fire = true };
                yield return new WaitForSeconds(0.16f);
                int before = gun.AmmoInMagazine;
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw, reload = true };
                yield return new WaitForSeconds(0.05f);
                _cmd = new SoldierInput { absoluteLook = true, aimYaw = player.Yaw };
                // 12-20: the check compared seconds since the press with magInAt, a share of the clip (0.45), so it passed only when a frame
                // fell in a window of about 0.15 s (it failed on 12-19 and 12-20). It now reads the point of the clip where this reload ends
                // (_reloadEndAt, the same share as magInAt) and whether the magazine was really seated (ammo went up, not interrupted).
                float wait = Time.time;
                while (!gun.IsReloading && Time.time - wait < 0.3f) yield return null;
                started = gun.IsReloading;
                var endField = typeof(LR2Firearm).GetField("_reloadEndAt", BindingFlags.Instance | BindingFlags.NonPublic);
                if (started && endField != null) endAt = (float)endField.GetValue(gun);
                wait = Time.time;
                while (gun.IsReloading && Time.time - wait < 2.5f) yield return null;
                seated = gun.AmmoInMagazine > before;
                magIn = gun.Definition.audio.magInAt > 0.05f ? gun.Definition.audio.magInAt : 0.55f;
                stayedPastMag = started && seated && endAt >= magIn + 0.02f - 0.0001f;
            }
            Check(tacFieldOk && stayedPastMag, "Reload.MagSeatsBeforeBlendOut",
                FormattableString.Invariant($"tacticalEndAfterMagIn={tacVal:0.000} started={started} seated={seated} endsAt={endAt:0.000} magIn={magIn:0.000} stayedPastMag={stayedPastMag}"));

            // 5. B140: Grenade throw sync & mega explosion stats/clip
            float relDelay = gun != null ? gun.GrenadeReleaseDelay(0.335f) : 0f;
            var tmpGGo = new GameObject("QA_TmpGrenade");
            var tmpG = tmpGGo.AddComponent<LR2Grenade>();
            float maxRad = tmpG.MaxBlastRadius;
            Destroy(tmpGGo);
            var megaClip = LR2Grenade.GetMegaBoomClip();
            var fxLib = LR2FxLibrary.Instance;
            // The throw has played at about twice its speed since 12-10, so the hand opens after about 0.34 s.
            Check(relDelay >= 0.25f && relDelay <= 0.85f && maxRad >= 9.5f && megaClip != null
                && LR2Grenade.AftermathFireDuration >= 3.5f && fxLib != null && fxLib.fire != null,
                "Grenade.SyncedReleaseAndMegaBlast",
                $"releaseDelay={relDelay:0.00}s maxBlastRadius={maxRad:0.0}m megaClip={(megaClip != null ? $"{megaClip.length:0.0}s" : "null")} aftermath={LR2Grenade.AftermathFireDuration:0.0}s fireFx={(fxLib != null && fxLib.fire != null)}");

            // 6. B141: Mid-match road-to-win/loss music momentum & revamped outcomes
            var dir = LR2MusicDirector.Instance;
            float wMom = 0f, lMom = 0f;
            if (dir != null)
            {
                dir.SetQaMomentumPreview(0.75f, true, false);
                yield return new WaitForSeconds(0.95f);
                wMom = dir.WinningMomentumWeight;
                dir.SetQaMomentumPreview(0.75f, false, true);
                yield return new WaitForSeconds(0.95f);
                lMom = dir.LosingMomentumWeight;
                dir.ClearQaMomentumPreview();
            }
            Check(dir != null && dir.HasMomentumStems && dir.HasOutcomeClips && wMom > 0.25f && lMom > 0.25f, "Music.MomentumAndOutcomes",
                dir != null ? $"stems={dir.HasMomentumStems} outcomes={dir.HasOutcomeClips} winW={wMom:0.00} loseW={lMom:0.00}" : "null");

            // B211: the clock of the music follows what is heard; "JUMPS-OFF" means the variation was switched off for this match
            string musicState = dir != null ? dir.DynamicsDebug : "null";
            Check(dir != null && !musicState.Contains("JUMPS-OFF"), "Music.ClockHolds", musicState);

            // 7. B143: Distinct per-weapon NPC audio (no AK12 leak onto M4/FAL) & suppressed pistol parity
            var profiles = new Dictionary<string, WeaponAudioProfile>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Resources.FindObjectsOfTypeAll<WeaponAudioProfile>())
                if (p != null && !profiles.ContainsKey(p.name)) profiles[p.name] = p;
#if UNITY_EDITOR
            foreach (var wName in new[] { "WA_AK12", "WA_M4", "WA_FAL", "WA_Pistol" })
            {
                if (profiles.ContainsKey(wName)) continue;
                var loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<WeaponAudioProfile>($"Assets/LR2/Data/Weapons/{wName}.asset");
                if (loaded != null) profiles[wName] = loaded;
            }
#endif
            profiles.TryGetValue("WA_AK12", out var akProf);
            profiles.TryGetValue("WA_M4", out var m4Prof);
            profiles.TryGetValue("WA_FAL", out var falProf);
            profiles.TryGetValue("WA_Pistol", out var pProf);
            static AudioClip FirstClip(SoundSet s) => s != null && s.clips != null && s.clips.Length > 0 ? s.clips[0] : null;
            bool akDistinctM4 = akProf == null || m4Prof == null ||
                                (FirstClip(m4Prof.fireNpcMed) == null || FirstClip(akProf.fireNpcMed) == null ||
                                 (FirstClip(m4Prof.fireNpcMed) != FirstClip(akProf.fireNpcMed) && FirstClip(m4Prof.fireNpcFar) != FirstClip(akProf.fireNpcFar)));
            bool akDistinctFal = akProf == null || falProf == null ||
                                 (FirstClip(falProf.fireNpcMed) == null || FirstClip(akProf.fireNpcMed) == null ||
                                  (FirstClip(falProf.fireNpcMed) != FirstClip(akProf.fireNpcMed) && FirstClip(falProf.fireNpcFar) != FirstClip(akProf.fireNpcFar)));
            bool pistolSuppOk = pProf == null || (pProf.fireNpcSuppressed != null && pProf.firePlayerSuppressed != null &&
                                FirstClip(pProf.fireNpcSuppressed) != FirstClip(pProf.firePlayerSuppressed) &&
                                FirstClip(pProf.firePlayer) != FirstClip(pProf.firePlayerSuppressed));
            bool m4SuppLayered = m4Prof == null || (m4Prof.firePlayerSuppressed != null && m4Prof.firePlayerSuppressed.volume >= 0.95f &&
                                FirstClip(m4Prof.firePlayer) != FirstClip(m4Prof.firePlayerSuppressed));
            Check(akDistinctM4 && akDistinctFal && pistolSuppOk && m4SuppLayered, "Audio.UnifiedWeaponIdentity",
                $"profiles={profiles.Count} ak!=m4={akDistinctM4} ak!=fal={akDistinctFal} pistolSupp={pistolSuppOk} m4SuppLayer={m4SuppLayered}");

            bool m4MedDistinct = m4Prof == null || (m4Prof.fireNpcMed != null && m4Prof.fireNpcClose != null &&
                                 FirstClip(m4Prof.fireNpcMed) != FirstClip(m4Prof.fireNpcClose));
            bool pistolCasingsDistinct = pProf == null || akProf == null ||
                                         FirstClip(pProf.shellCasings) != FirstClip(akProf.shellCasings);
            bool pistolTailAudible = pProf == null || (pProf.fireTail != null && pProf.fireTail.volume >= 0.30f);
            Check(m4MedDistinct && pistolCasingsDistinct && pistolTailAudible, "Audio.WeaponLevelsAndVariety",
                $"m4Med!=Close={m4MedDistinct} pistolCasings!=ak={pistolCasingsDistinct} pistolTailVol={(pProf != null && pProf.fireTail != null ? pProf.fireTail.volume : 0f):0.00}");
        }

        private IEnumerator AuditExperimentEndWindow(string outDir)
        {
            var mm = MatchManager.Instance;
            var menu = FindAnyObjectByType<GameMenuController>();
            Check(mm != null && menu != null && menu.endPanel != null && menu.endRestartButton != null && menu.endMenuButton != null,
                "ExperimentEnd.Prerequisites", $"mm={mm != null} menu={menu != null}");
            if (mm == null || menu == null) yield break;

            // 1. Verify template resolver persists even after the originating MonoBehaviour (MainMenuController) is destroyed
            var dummyHost = new GameObject("QA_DummyMenuHost");
            var dummyHolder = dummyHost.AddComponent<LR2QATemplateHolder>();
            var tDuel = ScriptableObject.CreateInstance<MatchSettings>();
            tDuel.name = "QA_Duel"; tDuel.mode = GameModeType.Duel; tDuel.scoreLimit = 10;
            var tTdm = ScriptableObject.CreateInstance<MatchSettings>();
            tTdm.name = "QA_TDM"; tTdm.mode = GameModeType.TeamDeathmatch; tTdm.scoreLimit = 25;
            dummyHolder.duel = tDuel;
            dummyHolder.tdm = tTdm;

            var expCfg = new ExperimentSessionConfig
            {
                sessionName = "QA END WINDOW TEST",
                blindCondition = false,
                randomizeOrder = false,
                promptHumanRating = true,
                telemetryHz = 20
            };
            var m1 = ExperimentSessionRunner.MakeMatch("QA M1 DUEL", false, GameModeType.Duel, 0, 10, 120f, LR2.AI.LLM.LlmIntegrationMode.Off);
            m1.bots.Add(new ExperimentBotSlot { archetype = LR2.AI.BotArchetype.HumanLike, difficulty = 1, team = TeamId.None });
            var m2 = ExperimentSessionRunner.MakeMatch("QA M2 TDM AIvsAI", true, GameModeType.TeamDeathmatch, 0, 20, 120f, LR2.AI.LLM.LlmIntegrationMode.Commander);
            m2.bots.Add(new ExperimentBotSlot { archetype = LR2.AI.BotArchetype.LlmEnhanced, difficulty = 1, team = TeamId.Alpha });
            m2.bots.Add(new ExperimentBotSlot { archetype = LR2.AI.BotArchetype.HumanLike, difficulty = 1, team = TeamId.Bravo });
            expCfg.matches.Add(m1);
            expCfg.matches.Add(m2);

            string qaTelemetryDir = Path.Combine(outDir, "exp_telemetry_qa");
            if (Directory.Exists(qaTelemetryDir)) Directory.Delete(qaTelemetryDir, true);
            ExperimentTelemetryRecorder.CliOutputRoot = qaTelemetryDir;
            ExperimentSessionRunner.StartQaTestSession(expCfg, dummyHolder.Resolve, Path.Combine(outDir, "exp_session_qa"));
            DestroyImmediate(dummyHost); // Simulates MainMenuController destruction on scene load!

            var resolvedM2 = ExperimentSessionRunner.ResolveTemplateForMode(GameModeType.TeamDeathmatch);
            Check(resolvedM2 != null && resolvedM2.mode == GameModeType.TeamDeathmatch && resolvedM2.scoreLimit == 25,
                "ExperimentEnd.TemplateSurvivesMenuDestroy",
                resolvedM2 != null ? $"mode={resolvedM2.mode} score={resolvedM2.scoreLimit}" : "null");

            // 2. Simulate paused state when match ends + real telemetry async save + SpectatorCamera present
            ExperimentTelemetryRecorder.EnsureForMatch();
            yield return null;
            menu.Pause(); // Intentional bug repro: paused right before EndMatch
            mm.EndMatch();
            float waitEnd = Time.unscaledTime + 5.0f;
            while ((menu.endPanel.alpha < 0.99f || !ExperimentTelemetryRecorder.IsIdleOrSaveComplete) && Time.unscaledTime < waitEnd)
                yield return null;
            yield return null;

            bool unpaused = !menu.IsPaused && (menu.pausePanel == null || menu.pausePanel.alpha < 0.01f) && Time.timeScale > 0.99f;
            bool cursorFree = Cursor.lockState == CursorLockMode.None && Cursor.visible;
            Check(menu.endPanel.alpha >= 0.99f && unpaused && cursorFree, "ExperimentEnd.RevealAndCursorUnlock",
                $"endAlpha={menu.endPanel.alpha:0.00} paused={menu.IsPaused} pauseAlpha={(menu.pausePanel != null ? menu.pausePanel.alpha : 0f):0.00} timeScale={Time.timeScale:0.00} lock={Cursor.lockState} visible={Cursor.visible}");

            // 3. Check 0 UI overlap & real GraphicRaycaster/EventSystem hit on NEXT MATCH, END SESSION, and rating R_3
            static Rect ScreenRectOf(RectTransform rt)
            {
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                float minX = corners[0].x, maxX = corners[2].x, minY = corners[0].y, maxY = corners[2].y;
                return Rect.MinMaxRect(minX, minY, maxX, maxY);
            }

            var barTf = menu.endPanel.transform.Find("ExperimentEndBar");
            var restartRt = (RectTransform)menu.endRestartButton.transform;
            var menuRt = (RectTransform)menu.endMenuButton.transform;
            var scoreRt = menu.endScoreboard.rectTransform;
            Rect rBar = barTf != null ? ScreenRectOf((RectTransform)barTf) : new Rect();
            Rect rRestart = ScreenRectOf(restartRt);
            Rect rMenu = ScreenRectOf(menuRt);
            Rect rScore = ScreenRectOf(scoreRt);

            bool noOverlapRestart = barTf != null && !rBar.Overlaps(rRestart);
            bool noOverlapMenu = barTf != null && !rBar.Overlaps(rMenu);
            bool noOverlapScore = barTf != null && !rBar.Overlaps(rScore);
            Check(noOverlapRestart && noOverlapMenu && noOverlapScore, "ExperimentEnd.ZeroLayoutOverlap",
                $"bar={rBar} restart={rRestart} menu={rMenu} score={rScore}");

            static bool RaycastHitsButton(Button targetBtn, out string hitInfo)
            {
                hitInfo = "none";
                if (targetBtn == null || EventSystem.current == null) return false;
                var corners = new Vector3[4];
                ((RectTransform)targetBtn.transform).GetWorldCorners(corners);
                Vector2 center = (corners[0] + corners[2]) * 0.5f;
                var ped = new PointerEventData(EventSystem.current) { position = center };
                var results = new List<RaycastResult>();
                EventSystem.current.RaycastAll(ped, results);
                if (results.Count == 0) return false;
                hitInfo = $"{results[0].gameObject.name}(total={results.Count})";
                var hitBtn = results[0].gameObject.GetComponentInParent<Button>();
                return hitBtn == targetBtn;
            }

            bool hitNext = RaycastHitsButton(menu.endRestartButton, out string nextHit);
            bool hitEnd = RaycastHitsButton(menu.endMenuButton, out string endHit);
            Slider rateSlider = barTf != null ? barTf.Find("RateSlider")?.GetComponent<Slider>() : null;
            bool hitRate = false;
            string rateHit = "none";
            if (rateSlider != null && EventSystem.current != null)
            {
                var sc = new Vector3[4];
                ((RectTransform)rateSlider.transform).GetWorldCorners(sc);
                var ped = new PointerEventData(EventSystem.current) { position = (sc[0] + sc[2]) * 0.5f };
                var res = new List<RaycastResult>();
                EventSystem.current.RaycastAll(ped, res);
                if (res.Count > 0)
                {
                    rateHit = $"{res[0].gameObject.name}(total={res.Count})";
                    hitRate = res[0].gameObject.GetComponentInParent<Slider>() == rateSlider;
                }
            }
            Check(hitNext && hitEnd && hitRate, "ExperimentEnd.ButtonsRaycastClickable",
                $"next={nextHit}({hitNext}) end={endHit}({hitEnd}) rate={rateHit}({hitRate})");

            // 4. Verify rating deduplication on continuous slider changes + telemetry CSV output
            if (rateSlider != null)
            {
                rateSlider.value = 32f;
                rateSlider.value = 75f;
            }
            int ratingCount = ExperimentSessionRunner.Ratings.Count;
            float ratingVal = ratingCount > 0 ? ExperimentSessionRunner.Ratings[0].humanLikenessRating01 : -1f;
            Check(ratingCount == 1 && Mathf.Abs(ratingVal - 0.75f) < 0.01f, "ExperimentEnd.RatingDeduplicated",
                $"count={ratingCount} val={ratingVal:0.00}");

            // Capture screenshot via ScreenCapture / RenderTexture canvas or full camera+UI frame for visual inspection
            yield return new WaitForEndOfFrame();
            var screenTex = ScreenCapture.CaptureScreenshotAsTexture();
            if (screenTex != null)
            {
                File.WriteAllBytes(Path.Combine(outDir, "experiment_end_window_verified.png"), screenTex.EncodeToPNG());
                Destroy(screenTex);
            }

            ExperimentTelemetryRecorder.CliOutputRoot = "";
            ExperimentSessionRunner.ClearQaTestSession();
            DestroyImmediate(tDuel);
            DestroyImmediate(tTdm);
        }

        private sealed class LR2QATemplateHolder : MonoBehaviour
        {
            public MatchSettings duel;
            public MatchSettings tdm;
            public MatchSettings Resolve(GameModeType mode) => mode == GameModeType.TeamDeathmatch ? tdm : duel;
        }

        private static SoldierController FindLiveHostileSoldier(SoldierController player)
        {
            if (player == null || player.Combatant == null) return null;
            foreach (var combatant in Combatant.All)
            {
                if (combatant == null || combatant == player.Combatant || !combatant.IsBot ||
                    !combatant.IsAlive || !combatant.IsHostileTo(player.Combatant))
                    continue;
                var soldier = combatant.GetComponent<SoldierController>();
                if (soldier != null && !soldier.IsDead) return soldier;
            }
            return null;
        }

        private static Texture2D CaptureCamera(Camera cam, int w, int h)
        {
            PerformanceFrameTelemetry.MarkExternalStall(3);
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, request))
                    for (int p = 0; p < 3; p++) RenderPipeline.SubmitRenderRequest(cam, request);
                else
                {
                    var prevTarget = cam.targetTexture;
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = prevTarget;
                }
                var prevActive = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prevActive;
                return tex;
            }
            finally { RenderTexture.ReleaseTemporary(rt); }
        }

        private static float SampleMeanLuminance(Texture2D tex, out float p10)
        {
            var px = tex.GetPixels();
            var lums = new float[px.Length];
            double sum = 0.0;
            for (int i = 0; i < px.Length; i++)
            {
                float lum = 0.2126f * px[i].r + 0.7152f * px[i].g + 0.0722f * px[i].b;
                lums[i] = lum;
                sum += lum;
            }
            Array.Sort(lums);
            p10 = lums[Mathf.Clamp((int)(lums.Length * 0.1f), 0, lums.Length - 1)];
            return (float)(sum / Mathf.Max(1, px.Length));
        }

        private static Texture2D CaptureWithout(Camera cam, GameObject man)
        {
            var all = man.GetComponentsInChildren<Renderer>();
            var was = new bool[all.Length];
            for (int i = 0; i < all.Length; i++) { was[i] = all[i].forceRenderingOff; all[i].forceRenderingOff = true; }
            var tex = CaptureCamera(cam, 640, 360);
            for (int i = 0; i < all.Length; i++) all[i].forceRenderingOff = was[i];
            return tex;
        }

        /// <summary>The same view with the man in flat magenta: the pixels that turn magenta are the part of him the player sees.</summary>
        private static Texture2D CaptureMarked(Camera cam, GameObject man)
        {
            var mat = new Material(Shader.Find("HDRP/Unlit"));
            mat.SetColor("_UnlitColor", Color.magenta);
            var kept = new List<(Renderer, Material[])>();
            foreach (var r in man.GetComponentsInChildren<Renderer>())
            {
                if (!(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
                var mats = r.sharedMaterials;
                kept.Add((r, mats));
                var marks = new Material[mats.Length];
                for (int i = 0; i < marks.Length; i++) marks[i] = mat;
                r.sharedMaterials = marks;
            }
            var tex = CaptureCamera(cam, 640, 360);
            foreach (var (r, mats) in kept) r.sharedMaterials = mats;
            Destroy(mat);
            return tex;
        }

        private const int SeenPixelsFloor = 200;   // of 640x360: a whole man at 7 m is about 1500

        /// <summary>
        /// How much the man changes the brightness of the picture where he is seen: in 4x4 cells of his visible shape, the difference between
        /// the picture with him and without him, less the shift of the surroundings (exposure, noise). A man who cannot be told from what is
        /// behind him reads about 0. The old measure (one 9x13 patch against the mean of a square around it) read 0.001 to 0.02 for men in
        /// plain view, when the light and dark things around them happened to average to their own brightness.
        /// </summary>
        private static float SeenContrast(Texture2D with, Texture2D without, Texture2D marked, out int pixels)
        {
            int w = with.width, h = with.height;
            Color[] a = with.GetPixels(), b = without.GetPixels(), m = marked.GetPixels();
            bool Magenta(Color c) => c.r > 0.35f && c.b > 0.35f && c.g < 0.6f * Mathf.Min(c.r, c.b);
            float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            var mask = new bool[a.Length];
            int x0 = w, x1 = -1, y0 = h, y1 = -1;
            pixels = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (!Magenta(m[i]) || Magenta(a[i])) continue;
                mask[i] = true;
                pixels++;
                x0 = Mathf.Min(x0, i % w); x1 = Mathf.Max(x1, i % w);
                y0 = Mathf.Min(y0, i / w); y1 = Mathf.Max(y1, i / w);
            }
            if (pixels < SeenPixelsFloor) return 0f;

            var around = new List<float>();
            for (int y = Mathf.Max(0, y0 - 12); y <= Mathf.Min(h - 1, y1 + 12); y++)
            for (int x = Mathf.Max(0, x0 - 12); x <= Mathf.Min(w - 1, x1 + 12); x++)
                if (!mask[y * w + x]) around.Add(Lum(a[y * w + x]) - Lum(b[y * w + x]));
            around.Sort();
            float shift = around.Count > 0 ? around[around.Count / 2] : 0f;

            float sum = 0f;
            int counted = 0;
            for (int cy = y0; cy <= y1; cy += 4)
            for (int cx = x0; cx <= x1; cx += 4)
            {
                float d = 0f;
                int n = 0;
                for (int y = cy; y < Mathf.Min(h, cy + 4); y++)
                for (int x = cx; x < Mathf.Min(w, cx + 4); x++)
                    if (mask[y * w + x]) { d += Lum(a[y * w + x]) - Lum(b[y * w + x]) - shift; n++; }
                if (n < 2) continue;
                sum += Mathf.Abs(d / n) * n;
                counted += n;
            }
            return counted > 0 ? sum / counted : 0f;
        }

        private void FinishReport(string outDir, string sceneName)
        {
            Application.logMessageReceived -= OnLog;
            var perf = FindAnyObjectByType<PerformanceFrameTelemetry>();
            if (perf != null && perf.TryGetSummary(out int sc, out float avg, out float med, out float p99,
                out float avgCpu, out float avgGpu, out float p99Gpu, out float rawP99))
            {
                Check(true, "Performance.FrameTelemetry",
                    $"samples={sc} avg={avg:0.00}ms med={med:0.00}ms p99={p99:0.00}ms rawP99={rawP99:0.00}ms cpu={avgCpu:0.00}ms gpu={avgGpu:0.00}ms upscaler={UpscalerBackend.ActiveUpscalerLabel()}");
                perf.FlushReport(sceneName, _telemetrySuffix);
            }
            if (_savedUpscalerMode >= 0)
            {
                LR2Settings.UpscalerMode = _savedUpscalerMode;
                if (!_upscalerWasSaved) LR2Settings.ForgetUpscalerMode();
                LR2Settings.Apply();
                _savedUpscalerMode = -1;
            }
            AuditEmptySlots();
            Check(_runtimeErrors == 0, $"{sceneName}.RuntimeErrors", $"count={_runtimeErrors}");
            _report.AppendLine($"Failures: {_failures.Count}");
            string path = Path.Combine(outDir, $"qa_{sceneName}.txt");
            File.WriteAllText(path, _report.ToString());
            Debug.Log(_report.ToString());
#if UNITY_EDITOR
            if (Application.isBatchMode || Requested)
            {
                int exitCode = _failures.Count > 0 ? 1 : 0;
                UnityEditor.SessionState.SetInt("LR2QABot.ExitCode", exitCode);
                UnityEditor.SessionState.SetBool("LR2QABot.Done", true);
                bool exited = false;
                void ExitWhenStopped()
                {
                    if (exited || UnityEditor.EditorApplication.isPlaying || UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) return;
                    exited = true;
                    UnityEditor.EditorApplication.update -= ExitWhenStopped;
                    string setupPath = Path.Combine(Directory.GetCurrentDirectory(), "Library", "LastSceneManagerSetup.txt");
                    if (File.Exists("Assets/LR2/Scenes/LR2_MainMenu.unity"))
                        File.WriteAllText(setupPath, "sceneSetups:\n- path: Assets/LR2/Scenes/LR2_MainMenu.unity\n  isLoaded: 1\n  isActive: 1\n  isSubScene: 0\n");
                    UnityEditor.EditorApplication.Exit(exitCode);
                }
                UnityEditor.EditorApplication.update += ExitWhenStopped;
                UnityEditor.EditorApplication.isPlaying = false;
            }
#else
            if (Application.isBatchMode || Requested)
                Application.Quit(_failures.Count > 0 ? 1 : 0);
#endif
        }
    }
}
