using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Core
{
    /// <summary>
    /// Which plants the ray traced light looks at (12-25). Saltworks has 9000 leaves cut out of cards, and every ray that crosses one has to
    /// look into its texture: a frame took 35 ms there and 23 on the other maps. Plants on the ground are left out of the bounce light and
    /// the reflections, leaves of trees out of the bounce light only (a tree without leaves in the water would be seen). The sun's
    /// shadows still have all of them. -lr2RtAllPlants keeps everything in.
    /// </summary>
    public static class LR2RtPlants
    {
        /// <summary>Layers without a name in the project; only things without a collider are put there.</summary>
        public const int GroundLayer = 27, LeafLayer = 28;
        public const int BounceMask = ~(1 << GroundLayer | 1 << LeafLayer), ReflectionMask = ~(1 << GroundLayer);
        private static readonly string[] Ground = { "Nettle", "Burdock", "Fern", "DryPlant", "DryGrass", "M_Grass" };
        private static bool Off => LR2RunFlags.HasFlag("-lr2RtAllPlants");

        public static void Sort(Scene scene)
        {
            if (Off || !scene.IsValid() || !scene.isLoaded) return;
            int ground = 0, leaf = 0;
            var mats = new List<Material>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.gameObject.layer != 0) continue;
                    r.GetSharedMaterials(mats);
                    bool isGround = mats.Count > 0, isLeaf = false;                 // a tree is trunk and leaves in one mesh
                    foreach (var m in mats)
                    {
                        // S_BaseMasked and S_BaseMaskedTranslucent are the pack's cut-out plants
                        bool cut = m != null && m.shader != null && m.shader.name.Contains("S_BaseMasked");
                        isGround &= cut && Named(m.name, Ground);
                        isLeaf |= cut;
                    }
                    if (!isLeaf || r.TryGetComponent<Collider>(out _)) continue;
                    if (isGround) { r.gameObject.layer = GroundLayer; ground++; }
                    else { r.gameObject.layer = LeafLayer; leaf++; }
                }
            if (ground + leaf > 0) Debug.Log($"[LR2] Ray tracing, {scene.name}: {ground} plants on the ground out of bounce light and reflections, {leaf} leaves out of the bounce light");
        }

        private static bool Named(string name, string[] words)
        {
            foreach (string w in words) if (name.Contains(w)) return true;
            return false;
        }
    }
}
