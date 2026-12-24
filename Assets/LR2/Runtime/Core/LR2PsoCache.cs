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
    /// (<see cref="GraphicsStateCollection.BeginTrace"/>) and kept in the player's own folder, one file per graphics API and
    /// group of settings; at the next start the boot screen builds them all (<see cref="GraphicsStateCollection.WarmUpProgressively"/>) behind its progress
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
        private static int s_total, s_built;

        public static bool WarmEnabled => !LR2RunFlags.HasFlag("-lr2NoPso") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2PsoWarm"));
        public static bool TraceEnabled => !LR2RunFlags.HasFlag("-lr2NoPso") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2PsoTrace"));

        /// <summary>States to build at this start (0 when there is no file yet).</summary>
        public static int Total => s_total;
        public static int Built => s_warm != null ? s_warm.completedWarmupCount : s_built;
        public static bool Done => s_warm == null || s_total == 0 || s_warm.isWarmedUp;
        public static float Progress => s_total <= 0 ? 1f : Mathf.Clamp01(Built / (float)s_total);

        private static string FileName => $"LR2_PSO_{SystemInfo.graphicsDeviceType}.graphicsstate";
        // -lr2PsoOut <file>: where a scripted trace run keeps its states (never the player's own folder)
        private static string PsoOut
        {
            get
            {
                var a = System.Environment.GetCommandLineArgs();
                int i = LR2Edition.Research ? System.Array.IndexOf(a, "-lr2PsoOut") : -1;
                return i >= 0 && i + 1 < a.Length ? Path.GetFullPath(a[i + 1]) : null;   // in full: Unity writes the file, .NET moves it
            }
        }
        private static string UserDir => LR2RunFlags.IsAutomatedRun ? Application.temporaryCachePath : Application.persistentDataPath;
        // The own list is kept per group of settings like the shipped ones (what High draws would only make Balanced wait longer at its start).
        // The group is that of the player's setting: the governor can stand a level lower at the save than the match was drawn at.
        private static string UserPath => PsoOut ?? Path.Combine(UserDir, $"LR2_PSO_{SystemInfo.graphicsDeviceType}_{Group(ChosenLevel)}.graphicsstate");
        private static string ShippedPath => Path.Combine(Application.streamingAssetsPath, FileName);
        private static string LevelName => QualitySettings.names[QualitySettings.GetQualityLevel()];

        // the level that the player (or -lr2Quality) asked for
        private static int ChosenLevel
        {
            get
            {
                int q = LR2GraphicsCli.QualityIndex;
                if (q < 0) q = GraphicsPresetContract.ResolveQualityIndex((LR2GraphicsPreset)LR2Settings.GraphicsPreset);
                return q < 0 || q >= QualitySettings.names.Length ? QualitySettings.GetQualityLevel() : q;
            }
        }

        private static string Group(int level)
        {
            if (!QualitySettings.names[level].StartsWith("High", System.StringComparison.OrdinalIgnoreCase)) return "medium";
            return LR2Settings.RayTracing && !LR2GraphicsCli.NoRayTracing && SystemInfo.supportsRayTracing ? "highrt" : "high";
        }

        private static System.Collections.Generic.List<string> UserPaths()
        {
            var paths = new System.Collections.Generic.List<string>();
            if (PsoOut != null) { paths.Add(PsoOut); return paths; }
            foreach (var group in new[] { "medium", "high", "highrt" })
            {
                string path = Path.Combine(UserDir, $"LR2_PSO_{SystemInfo.graphicsDeviceType}_{group}.graphicsstate");
                if (Fits(path)) paths.Add(path);
            }
            // the one mixed list of older builds is read until these settings have a list of their own
            if (!File.Exists(UserPath)) paths.Add(Path.Combine(UserDir, FileName));
            return paths;
        }

        // B319, 12-23: High Fidelity draws nearly everything with other shader variants than Balanced (longer shadow filters), and ray tracing with others
        // again. So the states are recorded and shipped in three files, and only what fits the player's settings is built.
        private static bool Fits(string file)
        {
            string n = Path.GetFileNameWithoutExtension(file);
            if (!n.EndsWith("_medium") && !n.EndsWith("_high") && !n.EndsWith("_highrt")) return true;
            string group = Group(ChosenLevel);
            // with ray tracing on both are needed: the governor and the plain world of an experiment switch it off in a match
            return group == "highrt" ? !n.EndsWith("_medium") : n.EndsWith("_" + group);
        }

        // LR2_PSO_<api>.graphicsstate for all settings, LR2_PSO_<api>_<settings>.graphicsstate for some
        private static string[] ShippedPaths()
        {
            try
            {
                string dir = Application.streamingAssetsPath;
                if (!Directory.Exists(dir)) return new[] { ShippedPath };
                var found = Directory.GetFiles(dir, $"LR2_PSO_{SystemInfo.graphicsDeviceType}*.graphicsstate");
                found = System.Array.FindAll(found, Fits);
                System.Array.Sort(found, System.StringComparer.Ordinal);
                return found;
            }
            catch (System.Exception) { return new[] { ShippedPath }; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_job.Complete();
            Application.quitting -= OnQuit;
            SceneManager.sceneLoaded -= OnScene;
            Drop(ref s_warm);
            Drop(ref s_trace);
            s_job = default; s_started = false; s_total = 0; s_built = 0; s_hooked = false;
        }

        // An empty collection says neither which graphics interface nor which platform it is for, and Append does not bring that along. The files
        // written before 12-23 lack it too; the interface stands in their names, so it is not looked at when they are read.
        private static GraphicsStateCollection Fresh() => new GraphicsStateCollection { graphicsDeviceType = SystemInfo.graphicsDeviceType, runtimePlatform = Application.platform, qualityLevelName = LevelName };

        // a collection is a native object: without this it stays in memory until the next scene load clears unused objects away
        private static void Drop(ref GraphicsStateCollection c)
        {
            if (c != null) Object.Destroy(c);
            c = null;
        }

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
                    s_warm = Fresh();
                    int files = 0;
                    var paths = new System.Collections.Generic.List<string>(ShippedPaths());
                    paths.AddRange(UserPaths());
                    foreach (var path in paths)
                    {
                        if (!File.Exists(path)) continue;
                        var c = new GraphicsStateCollection();
                        if (c.LoadFromFile(path)) { s_warm.Append(c); files++; }
                        else Debug.LogWarning("[LR2] B319 PSO file unreadable: " + Path.GetFileName(path));
                        Drop(ref c);
                    }
                    s_total = s_warm.totalGraphicsStateCount + s_warm.computeVariantCount;
                    Debug.Log($"[LR2] B319 PSO warm-up: {s_total} states from {files} file(s) ({SystemInfo.graphicsDeviceType}, {s_warm.variantCount} variants, level {LevelName})");
                    if (s_total == 0) Drop(ref s_warm);
                }
                if (TraceEnabled)
                {
                    s_trace = new GraphicsStateCollection();
                    bool on = s_trace.BeginTrace();
                    Debug.Log("[LR2] B319 PSO recording " + (on ? "on" : "could not start"));
                    if (!on) Drop(ref s_trace);
                    if (s_trace != null && !s_hooked)
                    {
                        s_hooked = true;
                        Application.quitting += OnQuit;
                        SceneManager.sceneLoaded += OnScene;
                    }
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B319 PSO cache: " + e.Message); Drop(ref s_warm); s_total = 0; }
        }

        /// <summary>Builds up to <paramref name="count"/> more states; call once a frame until <see cref="Done"/>.</summary>
        public static void Step(int count)
        {
            if (s_warm == null || Done || !s_job.IsCompleted) return;
            s_job.Complete();
            // the list already fits the level in use (Fits); without its name Unity warns of a mismatch at every step
            string level = LevelName;
            if (s_warm.qualityLevelName != level) s_warm.qualityLevelName = level;
            s_job = s_warm.WarmUpProgressively(count, default);
        }

        /// <summary>Frees the list of states; call once, when the boot screen stops building.</summary>
        public static void Finish()
        {
            // a batch still being built after a stall is left to run out: waiting for it could hold the player on the boot screen
            if (s_warm == null || !s_job.IsCompleted) return;
            s_job.Complete();
            s_built = s_warm.completedWarmupCount;
            Debug.Log($"[LR2] B319 PSO warm-up done: {s_built} of {s_total}");
            Drop(ref s_warm);
        }

        // back in the menu after a match: keep what was recorded so far (a crash later loses nothing)
        private static void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (scene.name.Contains("MainMenu") || LR2RunFlags.IsAutomatedRun) Save(true);
        }

        private static void OnQuit() => Save(false);

        private static void Save(bool recordOn)
        {
            if (s_trace == null) return;
            GraphicsStateCollection keep = null;
            bool kept = true;
            try
            {
                s_trace.EndTrace();
                int fresh = s_trace.totalGraphicsStateCount + s_trace.computeVariantCount;
                if (fresh > 0)
                {
                    string path = UserPath;
                    keep = Fresh();
                    if (File.Exists(path) && !keep.LoadFromFile(path))
                    {
                        Debug.LogWarning("[LR2] B319 PSO file unreadable, written anew: " + Path.GetFileName(path));
                        Drop(ref keep);
                        keep = Fresh();
                    }
                    int before = keep.totalGraphicsStateCount + keep.computeVariantCount;
                    keep.Append(s_trace);
                    int after = keep.totalGraphicsStateCount + keep.computeVariantCount;
                    if (after > before)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        // written beside the old file first: a crash while writing never leaves half a file
                        string part = Path.ChangeExtension(path, ".new.graphicsstate");
                        kept = keep.SaveToFile(part);
                        if (kept) File.Move(part, path, true);
                        Debug.Log($"[LR2] B319 PSO file {(kept ? "saved" : "NOT saved")}: {after} states ({after - before} new)");
                    }
                }
            }
            catch (System.Exception e) { kept = false; Debug.LogWarning("[LR2] B319 PSO save: " + e.Message); }
            finally
            {
                // recording goes on unless the game is closing; what could not be saved stays in the collection for the next try
                Drop(ref keep);
                if (!recordOn) Drop(ref s_trace);
                else
                {
                    if (kept) { Drop(ref s_trace); s_trace = new GraphicsStateCollection(); }
                    if (!s_trace.BeginTrace()) Drop(ref s_trace);
                }
            }
        }
    }
}
