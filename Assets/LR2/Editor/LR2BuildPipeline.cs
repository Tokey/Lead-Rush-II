using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>One-click (or batch-mode) build of all Lead Rush II content. Menu: LR2 > Build Everything.</summary>
    public static class LR2BuildPipeline
    {
        private const string AutoBuildVersion = "v108"; // Claude: Kinemation driver + SWAT visual proxy, gear
        private const string StampPath = "Library/LR2_AutoBuildStamp.txt";
        private const string ReportPath = "Library/LR2_AutoBuildReport.txt";

        [InitializeOnLoadMethod]
        private static void ScheduleAutoRebuildOnScriptReload()
        {
            var args = Environment.GetCommandLineArgs();
            bool automatedRun = Application.isBatchMode
                || Array.IndexOf(args, "-executeMethod") >= 0
                || Array.IndexOf(args, "-lr2PoseCheck") >= 0
                || Array.IndexOf(args, "-lr2QaBot") >= 0
                || Array.IndexOf(args, "-lr2CaptureMedia") >= 0;
            if (!automatedRun) EnsureMainMenuPlayModeStart();
            if (automatedRun) return;
            if (File.Exists(StampPath) && File.ReadAllText(StampPath).Trim() == AutoBuildVersion) return;
            EditorApplication.delayCall += RunAutoRebuildIfReady;
        }

        /// <summary>Ensures Editor Play always boots into LR2_MainMenu unless an automated test harness temporarily clears it.</summary>
        public static void EnsureMainMenuPlayModeStart()
        {
            if (Application.isBatchMode || Application.isPlaying) return;
            if (SessionState.GetBool("LR2Smoke.Active", false) || SessionState.GetBool("LR2GeminiVerify.Active", false) || SessionState.GetBool("LR2ReadmeMedia.Active", false)) return;
            var menuAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(LR2MapBuilder.MenuScenePath);
            if (menuAsset != null && EditorSceneManager.playModeStartScene != menuAsset)
                EditorSceneManager.playModeStartScene = menuAsset;
        }

        public static void RestoreMainMenuLastSceneSetup()
        {
            string setupPath = Path.Combine(Directory.GetCurrentDirectory(), "Library", "LastSceneManagerSetup.txt");
            if (File.Exists(LR2MapBuilder.MenuScenePath))
            {
                File.WriteAllText(setupPath,
                    "sceneSetups:\n- path: " + LR2MapBuilder.MenuScenePath.Replace('\\', '/') + "\n  isLoaded: 1\n  isActive: 1\n  isSubScene: 0\n");
            }
        }

        private static void RunAutoRebuildIfReady()
        {
            if (Application.isBatchMode) return;
            if (File.Exists(StampPath) && File.ReadAllText(StampPath).Trim() == AutoBuildVersion) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RunAutoRebuildIfReady;
                return;
            }

            File.WriteAllText(StampPath, AutoBuildVersion);
            bool ok = true;
            ok &= Step("FX", LR2ContentBuilder.BuildFx);
            ok &= Step("Audio", LR2ContentBuilder.BuildAudio);
            ok &= Step("Weapons", LR2ContentBuilder.BuildWeapons);
            ok &= Step("Soldiers", LR2ContentBuilder.BuildSoldiers);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string gripInfo = File.Exists("Library/LR2_GripCalibration.txt") ? File.ReadAllText("Library/LR2_GripCalibration.txt") : "n/a";
            File.WriteAllText(ReportPath,
                $"version={AutoBuildVersion}\nutc={DateTime.UtcNow:O}\nok={ok}\ngrip={gripInfo}\n");
            Debug.Log($"[LR2] Auto-rebuild {AutoBuildVersion}: {(ok ? "SUCCESS" : "FAILED")} ({gripInfo.Trim()})");
        }

        [MenuItem("LR2/Build Everything", priority = 0)]
        public static void BuildEverything() => Run(true);

        [MenuItem("LR2/Build All Maps Only", priority = 20)]
        public static void BuildMapOnly()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Step("Map: Saltworks", LR2MapBuilder.Build);
            Step("Map: Deadsector", LR2MapBuilder.BuildDeadsector);
            Step("Map: Foundry", LR2MapBuilder.BuildFoundry);
            Step("Map: Test Range", LR2MapBuilder.BuildTestRange);
            Step("Map: Aim Lab", LR2MapBuilder.BuildAimLab);
            Step("Map: Manhattan", LR2MapBuilder.BuildManhattan);
        }

        [MenuItem("LR2/Build Manhattan Only", priority = 22)]
        public static void BuildManhattanOnly()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (Step("Map: Manhattan", LR2MapBuilder.BuildManhattan)) Step("Manhattan preview", LR2MapPreviewCapture.CaptureManhattan);
        }

        /// <summary>
        /// B426: bakes Manhattan and takes its menu picture; the other maps and their pictures are not touched. Until lane B's pictures are
        /// assets, name their folder: Unity -batchmode -executeMethod LR2.EditorTools.LR2BuildPipeline.BuildManhattanBatch -lr2CityTex &lt;folder&gt; -quit
        /// </summary>
        public static void BuildManhattanBatch()
        {
            bool ok = Step("Map: Manhattan", LR2MapBuilder.BuildManhattan);
            if (ok && Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2NoPreviews") < 0) ok = Step("Manhattan preview", LR2MapPreviewCapture.CaptureManhattan);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] Build Manhattan: {(ok ? "SUCCESS" : "FAILED")}");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("LR2/Build Menu Scene Only", priority = 21)]
        public static void BuildMenuOnly() => Step("Menu scene", LR2MapBuilder.BuildMenuScene);

        [MenuItem("LR2/Open Saltworks", priority = 40)]
        public static void OpenMap() => EditorSceneManager.OpenScene(LR2MapBuilder.ScenePath);

        [MenuItem("LR2/Open Deadsector", priority = 41)]
        public static void OpenDeadsector() => EditorSceneManager.OpenScene(LR2MapBuilder.DeadsectorScenePath);

        [MenuItem("LR2/Open Foundry", priority = 42)]
        public static void OpenFoundry() => EditorSceneManager.OpenScene(LR2MapBuilder.FoundryScenePath);

        [MenuItem("LR2/Open Test Range", priority = 43)]
        public static void OpenTestRange() => EditorSceneManager.OpenScene(LR2MapBuilder.TestRangeScenePath);

        [MenuItem("LR2/Open Aim Lab", priority = 44)]
        public static void OpenAimLab() => EditorSceneManager.OpenScene(LR2MapBuilder.AimLabScenePath);

        [MenuItem("LR2/Open Manhattan", priority = 46)]
        public static void OpenManhattan() => EditorSceneManager.OpenScene(LR2MapBuilder.ManhattanScenePath);

        [MenuItem("LR2/Open Main Menu", priority = 45)]
        public static void OpenMenu() => EditorSceneManager.OpenScene(LR2MapBuilder.MenuScenePath);

        /// <summary>Batch entry: Unity -batchmode -executeMethod LR2.EditorTools.LR2BuildPipeline.BuildAllBatch -quit</summary>
        public static void BuildAllBatch()
        {
            try
            {
                bool ok = Run(false);
                if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LR2] BUILD FAILED with exception: {ex}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        /// <summary>
        /// Batch entry (12-13 map overhaul): rebuilds the map scenes (not weapons, soldiers or UI), then the menu map
        /// thumbnails. Unity -batchmode -executeMethod LR2.EditorTools.LR2BuildPipeline.BuildAllMapsBatch -quit
        /// </summary>
        public static void BuildAllMapsBatch()
        {
            bool ok = true;
            try
            {
                ok &= Step("Map: Saltworks", LR2MapBuilder.Build);
                ok &= Step("Map: Deadsector", LR2MapBuilder.BuildDeadsector);
                ok &= Step("Map: Foundry", LR2MapBuilder.BuildFoundry);
                ok &= Step("Map: Test Range", LR2MapBuilder.BuildTestRange);
                ok &= Step("Map: Aim Lab", LR2MapBuilder.BuildAimLab);
                ok &= Step("Map: Manhattan", LR2MapBuilder.BuildManhattan);
                AssetDatabase.SaveAssets();
                ok &= Step("Main menu scene", LR2MapBuilder.BuildMenuScene);
                // -lr2NoPreviews (12-13): the caller runs MapPreviewsBatch in its own Unity process. Building all maps and
                // then rendering in one process ran out of commit memory on a machine with a small page file.
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2NoPreviews") < 0)
                    ok &= Step("Map previews", () => LR2MapPreviewCapture.CaptureAllBatch());
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LR2] MAP BUILD FAILED with exception: {ex}");
                ok = false;
            }
            Debug.Log($"[LR2] Build All Maps: {(ok ? "SUCCESS" : "FAILED")}");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>
        /// Batch entry (12-17, B284/B285): rebuilds the maps named after <c>-lr2Maps</c> (saltworks,deadsector,foundry,testrange,aimlab,manhattan;
        /// default the first four) and writes the gameplay fingerprint of all maps before and after
        /// (Logs/LR2_MapFingerprint/pre_&lt;label&gt; and post_&lt;label&gt;, label from <c>-lr2FingerprintLabel</c>), so that
        /// Tools/map_fingerprint_diff.py can show that nothing a bot meets has moved.
        /// Unity -batchmode -executeMethod LR2.EditorTools.LR2BuildPipeline.RebuildMapsCheckedBatch
        /// </summary>
        public static void RebuildMapsCheckedBatch()
        {
            bool ok = true;
            try
            {
                var a = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(a, "-lr2Maps");
                string maps = "," + (i >= 0 && i + 1 < a.Length ? a[i + 1].ToLowerInvariant() : "saltworks,deadsector,foundry,testrange") + ",";
                int j = Array.IndexOf(a, "-lr2FingerprintLabel");
                string label = j >= 0 && j + 1 < a.Length ? a[j + 1] : DateTime.Now.ToString("MMdd_HHmm");
                ok &= Step("Fingerprint before", () => LR2MapGameplayFingerprint.Dump("pre_" + label));
                // B331: -lr2GameplayPrefabs rebuilds the ammo crate and grenade station prefabs before the maps place them.
                if (Array.IndexOf(a, "-lr2GameplayPrefabs") >= 0)
                    ok &= Step("Gameplay prefabs", LR2ContentBuilder.BuildGameplayPrefabs);
                if (maps.Contains(",saltworks,")) ok &= Step("Map: Saltworks", LR2MapBuilder.Build);
                if (maps.Contains(",deadsector,")) ok &= Step("Map: Deadsector", LR2MapBuilder.BuildDeadsector);
                if (maps.Contains(",foundry,")) ok &= Step("Map: Foundry", LR2MapBuilder.BuildFoundry);
                if (maps.Contains(",testrange,")) ok &= Step("Map: Test Range", LR2MapBuilder.BuildTestRange);
                if (maps.Contains(",aimlab,")) ok &= Step("Map: Aim Lab", LR2MapBuilder.BuildAimLab);
                if (maps.Contains(",manhattan,")) ok &= Step("Map: Manhattan", LR2MapBuilder.BuildManhattan);
                AssetDatabase.SaveAssets();
                ok &= Step("Fingerprint after", () => LR2MapGameplayFingerprint.Dump("post_" + label));
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LR2] MAP REBUILD FAILED with exception: {ex}");
                ok = false;
            }
            Debug.Log($"[LR2] Rebuild Maps Checked: {(ok ? "SUCCESS" : "FAILED")}");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>
        /// Map preview thumbnails only, for use after BuildAllMapsBatch -lr2NoPreviews.
        /// Unity -batchmode -executeMethod LR2.EditorTools.LR2BuildPipeline.MapPreviewsBatch
        /// </summary>
        public static void MapPreviewsBatch()
        {
            bool ok = Step("Map previews", () => LR2MapPreviewCapture.CaptureAllBatch());
            Debug.Log($"[LR2] Map previews: {(ok ? "SUCCESS" : "FAILED")}");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Builds the Windows 64-bit standalone executable into the configured build location.</summary>
        public static bool BuildWindowsPlayer() => BuildWindowsPlayer(false, null);

        /// <summary>
        /// 12-19: the public edition, "another non-research version (still log stuff) but remove the research stuff from there
        /// and also remove llm bots from there". Same scenes and content; the player scripts compile with LR2_PUBLIC
        /// (LR2Edition.Research == false), which hides the Experiments and Turing tabs, the LLM bot type and LLM settings,
        /// stubs the LLM web client and turns off the research benches. Match logs, latency, hitch and network logs stay.
        /// Default output: a Public folder inside the research build's folder (user 12-19: "Have the non research build be in a
        /// seperate folder inside the research build"). No Turing study recordings are copied.
        /// </summary>
        public static bool BuildWindowsPublic() => BuildWindowsPlayer(true, null);

        /// <summary>Batch entry for <see cref="BuildWindowsPublic"/>; -lr2BuildOut works as for the research build.</summary>
        public static void BuildWindowsPublicBatch()
        {
            bool ok = BuildWindowsPublic();
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("LR2/Build/Windows player (public, no research or LLM)")]
        private static void BuildWindowsPublicMenu() => BuildWindowsPublic();

        /// <summary>Builds one edition; <paramref name="outExeOverride"/> (null = the edition's own folder) names the exe, and
        /// -lr2BuildOut on the editor's command line wins over both.</summary>
        public static bool BuildWindowsPlayer(bool publicEdition, string outExeOverride)
        {
            ConfigureBuildIdentity();
            LR2BootScene.Ensure();   // B319: the boot scene first
            LR2MapBuilder.EnsureShellMaps();   // B431, B432: jungle and desert
            if (!File.Exists(LR2BootScene.Path))
            {
                Debug.LogError("[LR2] BUILD FAILED, no boot scene: saving the open scene was cancelled. Build again and choose Save or Don't Save.");
                return false;
            }
            var lost = LR2ScriptCheck.Lost();
            if (lost.Count > 0)
            {
                Debug.LogError($"[LR2] BUILD FAILED, {lost.Count} scripts have no class ({lost[0]} ...). Close other editors, delete Library/Bee and " +
                               "Library/ScriptAssemblies and build again (see LR2ScriptCheck).");
                return false;
            }
            // B264: a gun without its baked surface would ship with the wrong or no texture
            var bare = LR2GunSurface.Unbaked();
            if (bare.Count > 0 && Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2NoGunSurface") < 0)
            {
                Debug.LogError($"[LR2] BUILD FAILED, guns without a baked surface: {string.Join(", ", bare)}. Run LR2GunSurface.BakeBatch (or BuildWeapons) first.");
                return false;
            }
            // The build gets the values written in the scripts, not the ones Unity kept from an older import of a prefab.
            LR2PrefabRefresh.ReimportAll();
            EditorUserBuildSettings.buildScriptsOnly = false;
            // never straight into the play folder: a build is tested first and copied then
            string outExe = Path.GetFullPath(Path.Combine(Application.dataPath, publicEdition ? "../_Local/LR2_BuildPublic/Lead Rush II.exe" : "../_Local/LR2_Build/Lead Rush II.exe"));
            if (!string.IsNullOrWhiteSpace(outExeOverride)) outExe = outExeOverride;
            // -lr2BuildOut "<folder>/Lead Rush II.exe" (12-10): build straight into the developer's play folder or a bench copy.
            // Unity only replaces the exe and the *_Data folder, so the Data/ (logs, profiles) next to the exe is kept.
            var cli = Environment.GetCommandLineArgs();
            int outIdx = Array.IndexOf(cli, "-lr2BuildOut");
            if (outIdx >= 0 && outIdx + 1 < cli.Length && !string.IsNullOrWhiteSpace(cli[outIdx + 1])) outExe = cli[outIdx + 1];
            var scenes = Array.FindAll(EditorBuildSettings.scenes, s => s != null && s.enabled && File.Exists(s.path)
                && (!publicEdition || LR2.Game.LR2Session.InPublicEdition(Path.GetFileNameWithoutExtension(s.path))));
            var scenePaths = Array.ConvertAll(scenes, s => s.path);
            string outDir = Path.GetDirectoryName(outExe);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);   // empty when -lr2BuildOut is a bare file name

            var opts = new BuildPlayerOptions
            {
                scenes = scenePaths,
                locationPathName = outExe,
                target = BuildTarget.StandaloneWindows64,
                // -lr2BuildDev (B236): a development build, only for the profiler (LR2ProfileReport). Never for play or benches.
                options = Array.IndexOf(cli, "-lr2BuildDev") >= 0 ? BuildOptions.Development : BuildOptions.None,
                // the define only reaches this build's player scripts; the editor and saved settings are untouched
                extraScriptingDefines = publicEdition ? new[] { "LR2_PUBLIC" } : null
            };
            // the sniper's model is under a licence that keeps it out of the repository: it is baked into the project on the owner's computer
            const string LicensedGuns = "Assets/StreamingAssets/LR2/Guns";
            if (!publicEdition && !File.Exists(LicensedGuns + "/l115.bytes"))
                Debug.LogWarning("[LR2] CHECK: " + LicensedGuns + "/l115.bytes is missing, the sniper gets the plain model (run Tools/bake_gun_meshes.py)");
            Debug.Log("[LR2] Scenes of this build: " + string.Join(", ", Array.ConvertAll(scenePaths, Path.GetFileNameWithoutExtension)));
            Debug.Log($"[LR2] Building the {(publicEdition ? "PUBLIC (no research, no LLM bots)" : "research")} edition -> {outExe}");
            LR2ShaderGuard.Begin();
            var report = BuildPipeline.BuildPlayer(opts);
            bool ok = report != null && report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
            // only of a build that got to its end: one that stopped half way has counted passes before, but not yet after
            var empty = ok ? LR2ShaderGuard.Lost() : new System.Collections.Generic.List<string>();
            if (empty.Count > 0)
            {
                ok = false;   // B263: these would be magenta in the built game
                Debug.LogError("[LR2] BUILD FAILED, shaders without programs: " + string.Join("; ", empty));
            }
            Debug.Log($"[LR2] Windows Build result={report?.summary.result} size={report?.summary.totalSize} errors={report?.summary.totalErrors} -> {outExe}");
            if (ok && publicEdition)
            {
                // as readable meshes in a folder it may not be given away
                string guns = Path.Combine(Path.GetDirectoryName(outExe) ?? ".", Path.GetFileNameWithoutExtension(outExe) + "_Data", "StreamingAssets", "LR2", "Guns");
                if (Directory.Exists(guns)) Directory.Delete(guns, true);
                Debug.Log("[LR2] Public edition: no licensed gun meshes in it");
            }
            if (ok)
            {
                // B354: the licence of the motion capture data asks for the name of its maker wherever the data goes
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(outExe) ?? ".", "CREDITS.txt"),
                    "LEAD RUSH II\r\n\r\nLeg motion made from The 100STYLE Dataset - Ian Mason, https://zenodo.org/records/8127870\r\n" +
                    "Licence: CC BY 4.0, https://creativecommons.org/licenses/by/4.0/\r\nChanged: legs and pelvis only, scaled, 30 frames a second, packed.\r\n\r\n" +
                    "Manhattan: building shapes from the NYC 3-D Building Model (2014 survey), NYC Office of Technology and Innovation, NYC Open Data,\r\n" +
                    "https://data.cityofnewyork.us/d/tnru-abg2 ; changed: simplified, moved and in part altered for a fictional city. Surfaces: Poly Haven and ambientCG, CC0.\r\n\r\n" +
                    "Skies: Poly Haven, CC0. Fonts: Saira Stencil One and Barlow Condensed, SIL Open Font License 1.1.\r\n");
                // B206: ship the fitted TOKEY FIT profile next to the exe (HumanBehaviorProfileLoader reads <exe dir>/Data/Profiles
                // first). Without it a fresh build silently falls back to the compiled defaults, as the 12-10 2aiA session did.
                string profiles = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Data", "Profiles");
                // 12-23: the bot that plays recorded pieces, in both editions (owner: "Yes put that in the public edition pls"). Its profile only goes
                // out together with the pieces; on a computer without them (git leaves them out) the older profile is shipped.
                string pieces = Path.Combine(profiles, "look_fragments.bin"), withPieces = Path.Combine(profiles, "human_behavior_fit_pieces.json");
                bool recorded = File.Exists(pieces) && File.Exists(withPieces);
                string fit = recorded ? withPieces : Path.Combine(profiles, "human_behavior_fit.json");
                if (File.Exists(fit))
                {
                    string dstDir = Path.Combine(Path.GetDirectoryName(outExe) ?? ".", "Data", "Profiles");
                    Directory.CreateDirectory(dstDir);
                    File.Copy(fit, Path.Combine(dstDir, "human_behavior_fit.json"), true);
                    if (recorded) File.Copy(pieces, Path.Combine(dstDir, "look_fragments.bin"), true);
                    Debug.Log($"[LR2] Copied fitted profile{(recorded ? " with the recorded pieces" : "")} -> {dstDir}");
                }
                // 12-11: recorded bots for the blind Turing study's "recorded bots" trials (bench runs of the current TOKEY
                // FIT, staged in the gitignored <project>/Data/Logs/BotRecordings), so every trial can be a replay
                string recSrc = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Data", "Logs", "BotRecordings");
                if (!publicEdition && Directory.Exists(recSrc))
                {
                    string recDst = Path.Combine(Path.GetDirectoryName(outExe) ?? ".", "Data", "Logs", "BotRecordings");
                    CopyDirectory(recSrc, recDst);
                    Debug.Log($"[LR2] Copied bot recordings -> {recDst}");
                }
            }
            return ok;
        }

        private static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                string to = Path.Combine(dst, Path.GetFileName(f));
                var fi = new FileInfo(f);
                if (File.Exists(to) && new FileInfo(to).Length == fi.Length && File.GetLastWriteTimeUtc(to) >= fi.LastWriteTimeUtc) continue;
                File.Copy(f, to, true);
            }
            foreach (string d in Directory.GetDirectories(src)) CopyDirectory(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        /// <summary>Fast batch entry: rebuilds weapons/scopes, UI prefabs, and LR2_MainMenu hero scene without rebuilding map geometry.</summary>
        public static void RebuildWeaponsUiAndMenuBatch()
        {
            try
            {
                ConfigureBuildIdentity();
                bool ok = true;
                ok &= Step("Weapons & optics", LR2ScopeBuilder.UpgradePipScopesAndGrenades);
                ok &= Step("Gun surfaces", LR2GunSurface.BakeAll);
                ok &= Step("UI", LR2UIBuilder.Build);
                ok &= Step("Main menu scene", LR2MapBuilder.BuildMenuScene);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                RestoreMainMenuLastSceneSetup();
                Debug.Log(ok ? "[LR2] RebuildWeaponsUiAndMenuBatch: SUCCESS" : "[LR2] RebuildWeaponsUiAndMenuBatch: FAILED");
                if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LR2] RebuildWeaponsUiAndMenuBatch FAILED: {ex}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        /// <summary>Rebuilds the UI prefabs and the menu scene only (a new settings row, for example).</summary>
        public static void RebuildUiAndMenuBatch()
        {
            try
            {
                ConfigureBuildIdentity();
                bool ok = Step("UI", LR2UIBuilder.Build);
                ok &= Step("Main menu scene", LR2MapBuilder.BuildMenuScene);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                RestoreMainMenuLastSceneSetup();
                Debug.Log(ok ? "[LR2] RebuildUiAndMenuBatch: SUCCESS" : "[LR2] RebuildUiAndMenuBatch: FAILED");
                if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LR2] RebuildUiAndMenuBatch FAILED: {ex}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        /// <summary>B240: imports the repaired gun sounds and wires them into the weapon sound profiles. Nothing else is rebuilt.</summary>
        public static void RebuildWeaponAudioBatch()
        {
            try
            {
                AssetDatabase.Refresh();
                bool ok = Step("Gun sounds", LR2ContentBuilder.RebuildWeaponSounds);
                Debug.Log(ok ? "[LR2] RebuildWeaponAudioBatch: SUCCESS" : "[LR2] RebuildWeaponAudioBatch: FAILED");
                if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LR2] RebuildWeaponAudioBatch FAILED: {ex}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        /// <summary>Fast batch entry: rebuilds Ghost gear/uniforms, UI prefabs, and LR2_MainMenu hero scene without rebuilding map geometry.</summary>
        public static void RebuildGearUiAndMenuBatch()
        {
            try
            {
                ConfigureBuildIdentity();
                bool ok = true;
                ok &= Step("Military visual & gear", LR2MilitaryVisualBuilder.ApplyToSoldiers);
                ok &= Step("UI", LR2UIBuilder.Build);
                ok &= Step("Main menu scene", LR2MapBuilder.BuildMenuScene);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                RestoreMainMenuLastSceneSetup();
                Debug.Log(ok ? "[LR2] RebuildGearUiAndMenuBatch: SUCCESS" : "[LR2] RebuildGearUiAndMenuBatch: FAILED");
                if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LR2] RebuildGearUiAndMenuBatch FAILED: {ex}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        /// <summary>Batch entry: builds all content + maps if needed, then builds Windows 64-bit standalone executable.</summary>
        public static void BuildWindowsPlayerBatch()
        {
            bool ok = BuildWindowsPlayer();
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Batch entry: rebuilds all content &amp; scenes, then builds the Windows standalone executable.</summary>
        public static void BuildAllAndPlayerBatch()
        {
            bool ok = Run(false) && BuildWindowsPlayer();
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Fast batch entry: rebuilds Dec 7 data, weapons/irons/scopes, soldiers, NATO ammo crate, AimLab map, UI, menu & map previews.</summary>
        public static void RebuildDec7ContentBatch()
        {
            try
            {
                ConfigureBuildIdentity();
                bool ok = true;
                ok &= Step("Convert Kinemation demo materials", LR2ContentBuilder.ConvertDemoMaterials);
                ok &= Step("Data presets (incl. AimLab)", LR2ContentBuilder.BuildData);
                ok &= Step("Weapons + iron/scope/point-aim rebuild", LR2ContentBuilder.BuildWeapons);
                ok &= Step("Soldiers", LR2ContentBuilder.BuildSoldiers);
                ok &= Step("Military visual mirror", LR2MilitaryVisualBuilder.ApplyToSoldiers);
                ok &= Step("Gameplay prefabs (NATO AmmoCrate & OrbDrone)", LR2ContentBuilder.BuildGameplayPrefabs);
                ok &= Step("UI", LR2UIBuilder.Build);
                ok &= Step("Map: Saltworks", LR2MapBuilder.Build);
                ok &= Step("Map: Deadsector", LR2MapBuilder.BuildDeadsector);
                ok &= Step("Map: Foundry", LR2MapBuilder.BuildFoundry);
                ok &= Step("Map: Test Range", LR2MapBuilder.BuildTestRange);
                ok &= Step("Map: Aim Lab", LR2MapBuilder.BuildAimLab);
                ok &= Step("Map: Manhattan", LR2MapBuilder.BuildManhattan);
                ok &= Step("Main menu scene", LR2MapBuilder.BuildMenuScene);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                LR2MapPreviewCapture.CaptureAll(false);
                RestoreMainMenuLastSceneSetup();
                Debug.Log(ok ? "[LR2] RebuildDec7ContentBatch: SUCCESS" : "[LR2] RebuildDec7ContentBatch: FAILED");
                if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LR2] RebuildDec7ContentBatch FAILED: {ex}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        private static Texture2D LoadIcon(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && (ti.textureType != TextureImporterType.GUI || !ti.isReadable || ti.mipmapEnabled))
            {
                ti.textureType = TextureImporterType.GUI;
                ti.isReadable = true;
                ti.mipmapEnabled = false;
                ti.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex == null) Debug.LogWarning($"[LR2] Icon {path} is missing.");
            return tex;
        }

        [MenuItem("LR2/Configure Build Icon & Version", priority = 35)]
        public static void ConfigureBuildIdentity()
        {
            PlayerSettings.bundleVersion = "12.16.26.2";
            EditorUserBuildSettings.buildScriptsOnly = false;
            // B266: two drawings of the same scene. The small one has fewer and thicker parts, for the taskbar and for lists.
            var icon = LoadIcon("Assets/LR2/UI/Icons/LR2_AppIcon.png");
            var small = LoadIcon("Assets/LR2/UI/Icons/LR2_AppIcon_Small.png");
            if (icon != null)
            {
                PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
                int[] sizes = PlayerSettings.GetIconSizes(UnityEditor.Build.NamedBuildTarget.Standalone, IconKind.Any);
                if (sizes != null && sizes.Length > 0)
                {
                    var list = new Texture2D[sizes.Length];
                    for (int i = 0; i < sizes.Length; i++) list[i] = sizes[i] <= 48 && small != null ? small : icon;
                    PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Standalone, list, IconKind.Any);
                }
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Batch entry (no -quit): rebuild FX, audio, weapons and soldiers (no maps), then start the play-mode smoke test in
        /// the same process. Honours -lr2Scene, -lr2Duration, -lr2OutDir and the -lr2Robot / -lr2PoseCheck harness flags.
        /// The smoke test exits Unity when it finishes.
        /// </summary>
        public static void BuildCharactersThenPlayBatch()
        {
            bool ok = true;
            // B136: a Kinemation re-import brings URP materials back; convert them before the guns and soldiers are built
            ok &= Step("Convert Kinemation demo materials", LR2ContentBuilder.ConvertDemoMaterials);
            ok &= Step("FX", LR2ContentBuilder.BuildFx);
            ok &= Step("Audio", LR2ContentBuilder.BuildAudio);
            ok &= Step("Weapons", LR2ContentBuilder.BuildWeapons);
            ok &= Step("Soldiers", LR2ContentBuilder.BuildSoldiers);
            ok &= Step("Military visual mirror", LR2MilitaryVisualBuilder.ApplyToSoldiers);
            AssetDatabase.SaveAssets();
            EditorUtility.ClearProgressBar();
            Debug.Log($"[LR2] Characters rebuilt: {(ok ? "SUCCESS" : "FAILED")}");
            if (!ok && Application.isBatchMode)
            {
                EditorApplication.Exit(1);
                return;
            }
            LR2SmokeTest.RunBatch();
        }

        private static bool Run(bool interactive)
        {
            if (interactive && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            ConfigureBuildIdentity();
            bool ok = true;
            ok &= Step("Convert Kinemation demo materials", LR2ContentBuilder.ConvertDemoMaterials);
            ok &= Step("Data presets (difficulty, modes, fonts)", LR2ContentBuilder.BuildData);
            ok &= Step("FX", LR2ContentBuilder.BuildFx);
            ok &= Step("Audio", LR2ContentBuilder.BuildAudio);
            ok &= Step("Weapons", LR2ContentBuilder.BuildWeapons);
            ok &= Step("Soldiers", LR2ContentBuilder.BuildSoldiers);
            ok &= Step("Military visual mirror", LR2MilitaryVisualBuilder.ApplyToSoldiers);
            ok &= Step("Gameplay prefabs", LR2ContentBuilder.BuildGameplayPrefabs);
            ok &= Step("UI", LR2UIBuilder.Build);
            ok &= Step("Map: Saltworks", LR2MapBuilder.Build);
            ok &= Step("Map: Deadsector", LR2MapBuilder.BuildDeadsector);
            ok &= Step("Map: Foundry", LR2MapBuilder.BuildFoundry);
            ok &= Step("Map: Test Range", LR2MapBuilder.BuildTestRange);
            ok &= Step("Map: Aim Lab", LR2MapBuilder.BuildAimLab);
            ok &= Step("Map: Manhattan", LR2MapBuilder.BuildManhattan);
            ok &= Step("Main menu scene", LR2MapBuilder.BuildMenuScene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(ok ? "[LR2] BUILD EVERYTHING: SUCCESS" : "[LR2] BUILD EVERYTHING: FINISHED WITH ERRORS (see log)");
            if (ok)
            {
                EditorSceneManager.OpenScene(LR2MapBuilder.MenuScenePath);
                RestoreMainMenuLastSceneSetup();
            }
            return ok;
        }

        private static bool Step(string name, Action action)
        {
            try
            {
                EditorUtility.DisplayProgressBar("Lead Rush II", name, 0.5f);
                action();
                Debug.Log($"[LR2] Step OK: {name}");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[LR2] Step FAILED: {name}\n{e}");
                return false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
