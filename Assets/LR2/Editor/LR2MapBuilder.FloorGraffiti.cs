using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.EditorTools
{
    public static partial class LR2MapBuilder
    {
        /// <summary>
        /// 12-25: the scatter of the ground decals also laid the pack's spray-paint tags flat on the street, where they read as a
        /// violet stain (seen in the southern alley of Deadsector). A tag belongs on a wall: those that look down are taken away.
        /// The builder still draws the same random numbers for them, so every other decal stays where it was.
        /// </summary>
        private static bool IsFloorGraffiti(Material mat, Vector3 projection) =>
            mat != null && mat.name.Contains("Graffitti") && projection.y < -0.5f;

        /// <summary>Batch: takes the floor tags out of the built maps, without building the maps again.</summary>
        public static void FixFloorGraffitiBatch()
        {
            foreach (string path in new[] { ScenePath, DeadsectorScenePath, FoundryScenePath, TestRangeScenePath })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int gone = 0, kept = 0;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var d in root.GetComponentsInChildren<DecalProjector>(true))
                    {
                        if (d.material == null || !d.material.name.Contains("Graffitti")) continue;
                        if (!IsFloorGraffiti(d.material, d.transform.forward)) { kept++; continue; }
                        Object.DestroyImmediate(d.gameObject); gone++;
                    }
                if (gone > 0) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
                Debug.Log($"[LR2] Floor graffiti: {path}: {gone} taken away, {kept} on walls");
            }
        }
    }
}
