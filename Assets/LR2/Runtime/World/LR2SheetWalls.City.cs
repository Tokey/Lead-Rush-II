using System.Collections.Generic;
using LR2.World.City;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>B426: the hoardings and partitions of Manhattan. Their places are <see cref="CityPlan.Sheets"/> (whole boxes with their own renderer),
    /// so they need no rows in the table; the order of the list is the panel number that goes over the network.</summary>
    public static partial class LR2SheetWalls
    {
        private static void InCity(Scene scene)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var boxes = new Dictionary<string, BoxCollider>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var b in root.GetComponentsInChildren<BoxCollider>(false)) if (b.name.Contains("_Hoard_") || b.name.Contains("_Partition_")) boxes[b.name] = b;
            if (boxes.Count == 0) return;                   // the run-time city is not built yet; it asks again
            int missing = 0;
            foreach (var s in CityPlan.Sheets)
            {
                if (!boxes.TryGetValue(s.name, out var box) || box.GetComponent<MeshRenderer>() == null || !CellWall.IsWallShape(box.transform, box, out bool lenZ))
                {
                    missing++;
                    Debug.LogWarning("[LR2] SHEET no wall " + s.name);
                    continue;
                }
                try { Add(scene, box, lenZ, s.name, s.mat == CityMat.Wood, 0f, 0f, 1e4f, 1e4f); }
                catch (System.Exception e) { Debug.LogException(e); }
            }
            LR2HoleLight.Ensure(scene);
            LR2SheetHost.Ensure(scene);
            Last = $"Manhattan: {Panels.Count} panels of {CityPlan.Sheets.Length}, {missing} missing, {clock.Elapsed.TotalMilliseconds:F0} ms";
            Debug.Log("[LR2] SHEET " + Last);
        }
    }
}
