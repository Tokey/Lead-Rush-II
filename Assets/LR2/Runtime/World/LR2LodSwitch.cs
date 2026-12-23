using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// For measurements (12-23): <see cref="Hidden"/> draws everything on the map at its finest level, meshes with levels as well as LODGroups. The difference in the
    /// time of a frame is what the levels save, so the number is below zero. Nothing runs unless a compare run asks for it (LR2CompareRun).
    /// What the detail system makes has a switch of its own (LR2Detail.ForcedLevel) and is left out.
    /// </summary>
    public static class LR2LodSwitch
    {
        private static readonly List<Renderer> s_meshes = new List<Renderer>();
        private static readonly List<LODGroup> s_groups = new List<LODGroup>();
        private static bool s_hidden;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { s_hidden = false; s_meshes.Clear(); s_groups.Clear(); }

        public static bool Hidden
        {
            get => s_hidden;
            set
            {
                if (value == s_hidden) return;
                s_hidden = value;
                if (value) Collect();
                foreach (var r in s_meshes) if (r != null) r.forceMeshLod = (short)(value ? 0 : -1);
                foreach (var g in s_groups) if (g != null) g.ForceLOD(value ? 0 : -1);
            }
        }

        /// <summary>Things on the map now that have levels, for the log.</summary>
        public static string Count()
        {
            Collect();
            return $"{s_meshes.Count} renderers with levels in the mesh, {s_groups.Count} LODGroups";
        }

        private static void Collect()
        {
            s_meshes.Clear();
            s_groups.Clear();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name.StartsWith("[LR2", System.StringComparison.Ordinal)) continue;
                    s_groups.AddRange(root.GetComponentsInChildren<LODGroup>(true));
                    foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    {
                        var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
                        if (mesh == null || mesh.lodCount < 2 || r.forceMeshLod >= 0) continue;
                        if (r.name.StartsWith("LR2D_", System.StringComparison.Ordinal) && !r.name.StartsWith("LR2D_RS_", System.StringComparison.Ordinal)) continue;
                        s_meshes.Add(r);
                    }
                }
            }
        }
    }
}
