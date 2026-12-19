using System.IO;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.Core
{
    /// <summary>
    /// B319 (user 12-18 07:09: "maybe build a shared recompilation stuff that other gemes use,.... why dont we use that or need
    /// that? or is that already happening?"): the game builds its graphics pipeline states (PSOs: a shader variant with its blend,
    /// depth and vertex layout) ahead of play, the way the "compiling shaders" step of other games does, so the first grenade, the
    /// first rain or the first look at a new map no longer hitches while the driver compiles one on the spot.
    /// <para>Unity 7's <see cref="GraphicsStateCollection"/>: every state the game draws with is recorded while it runs
    /// (<see cref="GraphicsStateCollection.BeginTrace"/>) and kept in the player's own folder, one file per graphics API; at the
    /// next start the boot screen builds them all (<see cref="GraphicsStateCollection.WarmUpProgressively"/>) behind its progress
    /// bar. A file in StreamingAssets, if there is one, is built too (a set shipped with the game). States depend on the GPU and
    /// the driver, so they are not shared between machines; the driver keeps its own compiled copies on disk as well, which makes
    /// the second warm-up much faster than the first.</para>
    /// <para>Live play only; <c>-lr2PsoWarm</c> / <c>-lr2PsoTrace</c> in scripted runs, <c>-lr2NoPso</c> off.</para>
    /// </summary>
    public static class LR2PsoCache
    {
        private static GraphicsStateCollection s_warm, s_trace;
        private static JobHandle s_job;
        private static bool s_started, s_hooked;
        private static int s_total;

        public static bool WarmEnabled => !LR2RunFlags.HasFlag("-lr2NoPso") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2PsoWarm"));
        public static bool TraceEnabled => !LR2RunFlags.HasFlag("-lr2NoPso") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2PsoTrace"));

        /// <summary>States to build at this start (0 when there is no file yet).</summary>
        public static int Total => s_total;
        public static int Built => s_warm != null ? s_warm.completedWarmupCount : 0;
        public static bool Done => s_warm == null || s_total == 0 || s_warm.isWarmedUp;
        public static float Progress => s_total <= 0 ? 1f : Mathf.Clamp01(Built / (float)s_total);

        private static string FileName => $"LR2_PSO_{SystemInfo.graphicsDeviceType}.graphicsstate";
        // -lr2PsoOut <file>: where a scripted trace run keeps its states (never the player's own folder)
        private static string UserPath
        {
            get
            {
                var a = System.Environment.GetCommandLineArgs();
                int i = System.Array.IndexOf(a, "-lr2PsoOut");
                if (i >= 0 && i + 1 < a.Length) return a[i + 1];
                return LR2RunFlags.IsAutomatedRun ? Path.Combine(Application.temporaryCachePath, FileName) : Path.Combine(Application.persistentDataPath, FileName);
            }
        }
        private static string ShippedPath => Path.Combine(Application.streamingAssetsPath, FileName);

        // B319: the shipped states come from one recording run per map: LR2_PSO_<api>.graphicsstate and LR2_PSO_<api>_<map>.graphicsstate
        private static string[] ShippedPaths()
        {
            try
            {
                string dir = Application.streamingAssetsPath;
                if (!Directory.Exists(dir)) return new[] { ShippedPath };
                var found = Directory.GetFiles(dir, $"LR2_PSO_{SystemInfo.graphicsDeviceType}*.graphicsstate");
                System.Array.Sort(found, System.StringComparer.Ordinal);
                return found;
            }
            catch (System.Exception) { return new[] { ShippedPath }; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_warm = null; s_trace = null; s_job = default; s_started = false; s_total = 0; s_hooked = false; }

        // scripted trace runs (a development build with -lr2PsoTrace) record from before the first scene; they never pass the boot screen
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void TraceFromStart()
        {
            if (LR2RunFlags.IsAutomatedRun && LR2RunFlags.HasFlag("-lr2PsoTrace")) Begin();
        }

        /// <summary>Loads the recorded states and starts recording new ones. Called once by the boot screen.</summary>
        public static void Begin()
        {
            if (s_started) return;
            s_started = true;
            try
            {
                if (WarmEnabled)
                {
                    var all = new GraphicsStateCollection();
                    int files = 0;
                    var paths = new System.Collections.Generic.List<string>(ShippedPaths()) { UserPath };
                    foreach (var path in paths)
                    {
                        if (!File.Exists(path)) continue;
                        var c = new GraphicsStateCollection();
                        if (!c.LoadFromFile(path)) { Debug.LogWarning("[LR2] B319 PSO file unreadable: " + Path.GetFileName(path)); continue; }
                        if (c.graphicsDeviceType != SystemInfo.graphicsDeviceType) continue;
                        all.Append(c);
                        files++;
                    }
                    s_total = all.totalGraphicsStateCount + all.computeVariantCount;
                    if (s_total > 0) s_warm = all;
                    Debug.Log($"[LR2] B319 PSO warm-up: {s_total} states from {files} file(s) ({SystemInfo.graphicsDeviceType}, {all.variantCount} variants)");
                }
                if (TraceEnabled)
                {
                    s_trace = new GraphicsStateCollection();
                    bool on = s_trace.BeginTrace();
                    Debug.Log("[LR2] B319 PSO recording " + (on ? "on" : "could not start"));
                    if (!on) s_trace = null;
                    if (s_trace != null && !s_hooked)
                    {
                        s_hooked = true;
                        Application.quitting += Save;
                        SceneManager.sceneLoaded += OnScene;
                    }
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B319 PSO cache: " + e.Message); s_warm = null; s_total = 0; }
        }

        /// <summary>Builds up to <paramref name="count"/> more states; call once a frame until <see cref="Done"/>.</summary>
        public static void Step(int count)
        {
            if (s_warm == null || Done || !s_job.IsCompleted) return;
            s_job.Complete();
            s_job = s_warm.WarmUpProgressively(count, default);
        }

        public static void Finish()
        {
            s_job.Complete();
            if (s_warm != null) Debug.Log($"[LR2] B319 PSO warm-up done: {Built} of {s_total}");
        }

        // back in the menu after a match: keep what was recorded so far (a crash later loses nothing)
        private static void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (scene.name.Contains("MainMenu") || LR2RunFlags.IsAutomatedRun) Save();
        }

        private static void Save()
        {
            if (s_trace == null) return;
            try
            {
                s_trace.EndTrace();
                int fresh = s_trace.totalGraphicsStateCount + s_trace.computeVariantCount;
                if (fresh > 0)
                {
                    var keep = new GraphicsStateCollection();
                    if (File.Exists(UserPath)) keep.LoadFromFile(UserPath);
                    int before = keep.totalGraphicsStateCount + keep.computeVariantCount;
                    keep.Append(s_trace);
                    int after = keep.totalGraphicsStateCount + keep.computeVariantCount;
                    if (after > before)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(UserPath));
                        bool ok = keep.SaveToFile(UserPath);
                        Debug.Log($"[LR2] B319 PSO file {(ok ? "saved" : "NOT saved")}: {after} states ({after - before} new)");
                    }
                }
                s_trace = new GraphicsStateCollection();
                if (!s_trace.BeginTrace()) s_trace = null;
            }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B319 PSO save: " + e.Message); }
        }
    }
}
