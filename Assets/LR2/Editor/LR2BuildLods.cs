using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.EditorTools
{
    /// <summary>
    /// Puts levels on the maps while a player is built (12-23); the scene files stay as they are. Static batching is a processor of the same kind in this
    /// Unity (UnityEditor.UnityBuildPostprocessor, order 0), so this one has to come before it: a batched object always draws its first level.
    /// Unity keeps the processed scene. It is done again when the scene, a mesh or a material it uses, or <see cref="Version"/> changes.
    /// <c>-lr2NoBuildLods</c> on the command line of the build leaves everything as it was.
    /// Report without a build, nothing is saved: -executeMethod LR2.EditorTools.LR2BuildLods.ReportBatch [-lr2Maps foundry,deadsector].
    /// </summary>
    public sealed class LR2BuildLods : AssetPostprocessor
    {
        /// <summary>Raise after every change to LR2MeshReduce, LR2MeshOrder, LR2LodMesh or LR2MapLods, else the kept scenes stay in use.</summary>
        private const uint Version = 5;
        private const string Switch = "LR2/BuildLods";
        private static readonly string[] Maps = { "Foundry", "Deadsector", "Saltworks", "TestRange" };     // not Manhattan (B426): its tower, cars and corner are cut out of the meshes at run time, and it was measured without levels

        private static bool Off => Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2NoBuildLods") >= 0;

        public override uint GetVersion() => Version;
        public override int GetPostprocessOrder() => -1000;

        [InitializeOnLoadMethod]
        private static void Register()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            AssetDatabase.RegisterCustomDependency(Switch, Hash128.Compute(Off ? "off" : "on"));
        }

        public void OnProcessScene(Scene scene, SceneImportContext why)
        {
            if (!Maps.Any(m => scene.path == PathOf(m))) return;
            context?.DependsOnCustomDependency(Switch);
            if (Off || why.loadingReason != ProcessSceneMode.PlayerBuild) return;
            var report = LR2MapLods.Apply(scene, path => context?.DependsOnSourceAsset(path));
            Debug.Log("[LR2] Levels for the build\n" + LR2MapLods.Table(report));
            if (report.Problems.Count > 0) Debug.LogWarning("[LR2] Levels for the build, PROBLEMS in " + scene.name + ":\n" + string.Join("\n", report.Problems));
        }

        private static string PathOf(string map) => "Assets/LR2/Scenes/LR2_" + map + ".unity";

        [MenuItem("LR2/Verification/Report the levels of the maps")]
        private static void Menu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Report();
        }

        public static void ReportBatch()
        {
            bool ok = false;
            try { ok = Report(); }
            catch (Exception e) { Debug.LogError("[LR2] Levels report failed: " + e); }
            Debug.Log("[LR2] Levels report: " + (ok ? "SUCCESS" : "FAILED"));
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Opens each map, does what the build does, writes the tables to Logs/LR2_Lods and closes the map without saving.</summary>
        private static bool Report()
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-lr2Maps");
            string want = i >= 0 && i + 1 < a.Length ? "," + a[i + 1].ToLowerInvariant() + "," : null;
            Directory.CreateDirectory("Logs/LR2_Lods");
            bool ok = true;
            foreach (string map in Maps)
            {
                if (want != null && !want.Contains("," + map.ToLowerInvariant() + ",")) continue;
                if (!File.Exists(PathOf(map))) { Debug.Log($"[LR2] Levels report: {map} is not built"); continue; }
                var scene = EditorSceneManager.OpenScene(PathOf(map), OpenSceneMode.Single);
                string before = Fingerprint(scene);
                var report = LR2MapLods.Apply(scene);
                if (before != Fingerprint(scene)) report.Problems.Add("objects, places or colliders of the map have changed");
                string table = LR2MapLods.Table(report);
                File.WriteAllText($"Logs/LR2_Lods/{map}.txt", table);
                Debug.Log("[LR2] Levels report\n" + table);
                ok &= report.Problems.Count == 0 && report.Own.Count > 0;
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string carried = LR2CarriedLods.Table();
            File.WriteAllText("Logs/LR2_Lods/Carried.txt", carried);
            Debug.Log("[LR2] Levels report, what people carry and wear\n" + carried);
            return ok;
        }

        /// <summary>All that the levels may not touch: names, order, places, colliders with their meshes, materials.</summary>
        private static string Fingerprint(Scene scene)
        {
            var t = new StringBuilder();
            void Walk(Transform x)
            {
                if (x.name.StartsWith("LR2D_", StringComparison.Ordinal)) return;
                t.Append(x.name).Append(x.GetSiblingIndex()).Append(x.localToWorldMatrix);
                foreach (var c in x.GetComponents<Collider>())
                {
                    t.Append(c.GetType().Name).Append(c.enabled).Append(c.bounds);
                    if (c is MeshCollider m && m.sharedMesh != null) t.Append(m.sharedMesh.name).Append(m.sharedMesh.vertexCount);
                }
                if (x.TryGetComponent<Renderer>(out var r)) foreach (var m in r.sharedMaterials) t.Append(m != null ? m.name : "none");
                foreach (Transform c in x) Walk(c);
            }
            foreach (var root in scene.GetRootGameObjects()) Walk(root.transform);
            return Hash128.Compute(t.ToString()).ToString();
        }
    }
}
