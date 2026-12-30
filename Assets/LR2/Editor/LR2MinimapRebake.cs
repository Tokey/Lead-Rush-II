using System;
using LR2.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B331 stage 3: bakes the minimap pictures again from the saved map scenes, without a map rebuild. Each scene is
    /// opened, its MinimapData gives the bounds and the PNG, the new floor-plan bake overwrites the PNG in place (same
    /// guid, so the scene keeps its reference) and the scene is closed unsaved. Only those PNGs and their import
    /// settings change.
    /// Batch: Unity -batchmode -executeMethod LR2.EditorTools.LR2MinimapRebake.RebakeAllBatch
    /// </summary>
    public static class LR2MinimapRebake
    {
        private static readonly string[] Scenes =
        {
            LR2MapBuilder.ScenePath, LR2MapBuilder.DeadsectorScenePath, LR2MapBuilder.FoundryScenePath,
            LR2MapBuilder.TestRangeScenePath, LR2MapBuilder.AimLabScenePath, LR2MapBuilder.ManhattanScenePath,
        };

        [MenuItem("LR2/Maps/Re-bake Minimap Pictures", priority = 230)]
        public static void RebakeAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Run();
        }

        public static void RebakeAllBatch()
        {
            bool ok;
            try { ok = Run(); }
            catch (Exception ex) { Debug.LogError($"[LR2] Minimap re-bake FAILED: {ex}"); ok = false; }
            Debug.Log(ok ? "[LR2] Minimap re-bake: SUCCESS" : "[LR2] Minimap re-bake: FAILED");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool Run()
        {
            bool ok = true;
            foreach (var path in Scenes)
            {
                // Manhattan is not committed as a map that every checkout has: built by LR2BuildPipeline.BuildManhattanBatch
                if (path == LR2MapBuilder.ManhattanScenePath && !System.IO.File.Exists(path)) continue;
                var t0 = DateTime.Now;
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var data = UnityEngine.Object.FindAnyObjectByType<MinimapData>(FindObjectsInactive.Include);
                string png = data != null && data.mapTexture != null ? AssetDatabase.GetAssetPath(data.mapTexture) : null;
                if (string.IsNullOrEmpty(png)) { Debug.LogError($"[LR2] Minimap re-bake: no MinimapData picture in {path}"); ok = false; continue; }
                Physics.SyncTransforms();
                // the city is drawn from its plan: the rays of the other maps' bake would see through the street into the station
                var tex = path == LR2MapBuilder.ManhattanScenePath ? LR2.World.City.CityMinimap.Paint(data.worldMin, data.worldMax)
                    : LR2MapBuilder.BakeMinimapTexture(data.worldMin, data.worldMax);
                LR2MapBuilder.SaveMinimapTexture(tex, png);
                Debug.Log($"[LR2] Minimap re-bake: {png} from {path} ({data.worldMin} to {data.worldMax}) in {(DateTime.Now - t0).TotalSeconds:0.0} s");
            }
            // leave the editor on an empty scene so nothing opened here can be saved by accident
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.SaveAssets();
            return ok;
        }
    }
}
