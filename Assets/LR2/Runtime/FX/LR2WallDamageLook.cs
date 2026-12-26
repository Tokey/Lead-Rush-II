using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.FX
{
    /// <summary>
    /// The damage a map was built with, made to belong to its wall (12-26). The pictures of the craters are a cold pale grey:
    /// in the dark they stood out as if lit, and several hits drawn as one patch read as a pale lump of 40 cm. Here the colour
    /// takes the wall's warm dirt, and every such patch is drawn as a few small separate holes in small craters. Decals only:
    /// no collider, nothing of play. <c>-lr2OldDamage</c> turns it off.
    /// </summary>
    public static class LR2WallDamageLook
    {
        private static readonly Color CraterTint = new Color(1f, 0.95f, 0.85f, 0.97f);    // a fresh hole
        private static readonly Color OldTint = new Color(0.7f, 0.61f, 0.5f, 0.82f);        // weathered since
        // the big rebar break, its relief as the picture has it (large broken pieces since 12-26; before that pale speckle, which
        // needed 0.4 and 0.7 here)
        private static readonly Color BreakTint = new Color(0.76f, 0.71f, 0.64f, 0.93f);
        private static readonly Dictionary<Material, Material> BreakCopy = new Dictionary<Material, Material>();
        private static readonly Dictionary<Material, Material> FreshCopy = new Dictionary<Material, Material>();
        private static readonly Dictionary<Material, Material> OldCopy = new Dictionary<Material, Material>();

        /// <summary>The hole of a shot fired now, in the colour of broken plaster rather than of chalk.</summary>
        public static Material Fresh(Material m) => Tinted(FreshCopy, m, CraterTint);

        private static Material Tinted(Dictionary<Material, Material> made, Material m, Color tint)
        {
            if (m == null || !m.HasProperty("_BaseColor")) return m;
            if (made.TryGetValue(m, out var copy) && copy != null) return copy;
            copy = new Material(m) { name = m.name + " (dirt)", hideFlags = HideFlags.DontSave };
            copy.SetColor("_BaseColor", m.GetColor("_BaseColor") * tint);
            made[m] = copy;
            return copy;
        }

        internal static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!LR2RealFx.Damage) return;
            var lib = SurfaceLibrary.Instance;
            var small = lib != null ? Tinted(OldCopy, lib.Get(SurfaceType.Concrete).holeMaterial, OldTint) : null;
            int changed = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var d in root.GetComponentsInChildren<DecalProjector>(true))
                {
                    if (d.name != "WallDamage" || d.material == null) continue;
                    changed++;
                    if (small != null && d.material.name.Contains("Spall")) Separate(d, small);
                    else if (d.material.name.Contains("WallBreak")) d.material = Tinted(BreakCopy, d.material, BreakTint);
                    else d.material = Tinted(OldCopy, d.material, OldTint);
                }
            if (changed > 0) Debug.Log($"[LR2] Wall damage: {changed} old marks of {scene.name} given the wall's dirt");
        }

        /// <summary>One patch becomes five small hits round its middle, placed from a number of its own place.</summary>
        private static void Separate(DecalProjector patch, Material hole)
        {
            var at = patch.transform;
            Vector3 p = at.position;
            var rnd = new System.Random(Mathf.RoundToInt(p.x * 31f) * 7919 ^ Mathf.RoundToInt(p.y * 31f) * 613 ^ Mathf.RoundToInt(p.z * 31f));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            float reach = patch.size.x * 0.22f;
            for (int i = 0; i < 5; i++)
            {
                var go = new GameObject("WallHit");
                go.SetActive(false);      // a projector switched on without its material registers an empty decal set
                go.transform.SetParent(at.parent, false);
                float a = (i + R(0f, 0.8f)) * 1.2566f, far = i == 0 ? 0f : R(0.4f, 1f) * reach;
                go.transform.SetPositionAndRotation(p + at.right * (Mathf.Cos(a) * far) + at.up * (Mathf.Sin(a) * far * 0.7f),
                    at.rotation * Quaternion.Euler(0f, 0f, R(0f, 360f)));
                var d = go.AddComponent<DecalProjector>();
                d.material = hole;
                float size = R(0.1f, 0.17f);
                d.size = new Vector3(size, size, patch.size.z);
                d.pivot = patch.pivot;
                d.uvScale = new Vector2(0.5f, 0.5f);
                d.uvBias = new Vector2(rnd.Next(2) * 0.5f, rnd.Next(2) * 0.5f);
                d.drawDistance = 45f;
                d.fadeScale = 0.9f;
                go.SetActive(true);
            }
            patch.gameObject.SetActive(false);
        }
    }
}
