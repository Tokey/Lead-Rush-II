using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// The trees stood frozen in a storm. They are batched into one mesh and their shader has no wind, so each crown (its own
        /// submesh) is drawn here from that mesh: it leans from where it starts and shivers, with gusts, more in storms. Trunk
        /// and limbs stay as they stand, as their colliders do. The baked renderer stays for the shadows.
        /// </summary>
        private sealed class TreeSway : MonoBehaviour
        {
            private struct Part { public Mesh mesh; public int sub; public Material mat; public bool crown; }
            private sealed class Tree
            {
                public Vector3 foot;
                public float size, phase, stiff, hinge;
                public Bounds bounds;
                public Part[][] lods;
                public float[] from;       // screen height at which each level starts
                public Matrix4x4 lastCrown;
                public int lastDrawn = -10;
            }

            private readonly List<Tree> _trees = new List<Tree>();
            private readonly List<(Renderer r, ShadowCastingMode was)> _baked = new List<(Renderer, ShadowCastingMode)>();
            private readonly Plane[] _planes = new Plane[6];
            public int Count => _trees.Count;

            public void Add(Transform tree)
            {
                var group = tree.GetComponentInChildren<LODGroup>();
                var lods = group != null ? group.GetLODs() : null;
                if (lods == null)
                {
                    var all = tree.GetComponentsInChildren<Renderer>();
                    if (all.Length == 0) return;
                    lods = new[] { new LOD(0.005f, all) };
                }
                var t = new Tree { foot = tree.position, lods = new Part[lods.Length][], from = new float[lods.Length] };
                bool any = false;
                var taken = new List<Renderer>();
                for (int l = 0; l < lods.Length; l++)
                {
                    var parts = new List<Part>();
                    foreach (var r in lods[l].renderers)
                    {
                        if (!(r is MeshRenderer mr) || !mr.enabled || !mr.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
                        // the combined mesh is in the world already; a loose one stays as it is
                        if (!mr.isPartOfStaticBatch) continue;
                        var mats = mr.sharedMaterials;
                        int leaves = 0;
                        foreach (var m in mats) if (m != null && m.IsKeywordEnabled("_ALPHATEST_ON")) leaves++;
                        if (leaves == 0) continue;
                        for (int i = 0; i < mats.Length; i++)
                        {
                            if (mats[i] == null) continue;
                            int sub = mr.subMeshStartIndex + i;
                            if (sub >= mf.sharedMesh.subMeshCount) continue;
                            // a renderer is taken over as a whole: its limbs are drawn too, unmoved
                            parts.Add(new Part { mesh = mf.sharedMesh, sub = sub, mat = mats[i], crown = mats[i].IsKeywordEnabled("_ALPHATEST_ON") });
                        }
                        taken.Add(mr);
                        if (!any) t.bounds = mr.bounds; else t.bounds.Encapsulate(mr.bounds);
                        any = true;
                    }
                    t.lods[l] = parts.ToArray();
                    t.from[l] = lods[l].screenRelativeTransitionHeight;
                }
                if (!any) return;
                t.size = group != null ? group.size * Mathf.Abs(group.transform.lossyScale.y) : t.bounds.size.y;
                t.phase = tree.position.x * 0.31f + tree.position.z * 0.57f;
                // a tall trunk leans by a smaller angle than a sapling
                t.stiff = Mathf.Clamp(7f / Mathf.Max(3f, t.bounds.size.y), 0.35f, 1.6f);
                t.hinge = Mathf.Max(t.foot.y + 2f, t.bounds.min.y + t.bounds.size.y * 0.3f);
                t.bounds.Expand(0.8f);
                foreach (var r in taken)
                {
                    _baked.Add((r, r.shadowCastingMode));
                    // dead from the camera's side, its shadow stays
                    if (r.shadowCastingMode == ShadowCastingMode.Off) r.forceRenderingOff = true;
                    else r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                }
                _trees.Add(t);
            }

            /// <summary>After it was switched off for a check: the baked trees give way again.</summary>
            public void Again()
            {
                foreach (var b in _baked)
                    if (b.r != null) { if (b.was == ShadowCastingMode.Off) b.r.forceRenderingOff = true; else b.r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; }
            }

            private void OnDisable()
            {
                foreach (var b in _baked)
                    if (b.r != null) { b.r.shadowCastingMode = b.was; b.r.forceRenderingOff = false; }
            }

            private void LateUpdate()
            {
                var cam = LR2Math.CachedMainCamera();
                if (cam == null || _trees.Count == 0) return;
                float wind = WeatherSystem.Instance != null ? WeatherSystem.Wind : 0.3f;
                float now = Time.time;
                Vector3 eye = cam.transform.position;
                GeometryUtility.CalculateFrustumPlanes(cam, _planes);
                float perMetre = 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * QualitySettings.lodBias;
                var toward = new Vector3(0.94f, 0f, 0.34f);      // the way the weather's wind zone blows
                var axis = Vector3.Cross(Vector3.up, toward);
                int frame = Time.frameCount;
                for (int i = 0; i < _trees.Count; i++)
                {
                    var t = _trees[i];
                    if (!GeometryUtility.TestPlanesAABB(_planes, t.bounds)) continue;
                    float high = t.size * perMetre / Mathf.Max(0.5f, Vector3.Distance(eye, t.bounds.center));
                    int level = 0;
                    while (level < t.from.Length && high < t.from[level]) level++;
                    if (level >= t.from.Length) continue;
                    // gusts run across the map with the wind
                    float gust = Mathf.PerlinNoise(now * 0.23f - (t.foot.x * toward.x + t.foot.z * toward.z) * 0.035f, 4.3f);
                    float force = (0.1f + wind * wind * 1.15f + wind * 0.25f) * (0.35f + gust * 1.3f);
                    float lean = force * t.stiff * (0.45f * gust + 0.3f * Mathf.Sin(now * (1.5f + 0.5f * t.stiff) + t.phase) + 0.1f * Mathf.Sin(now * 3.1f + t.phase * 1.7f));
                    float side = force * t.stiff * 0.16f * Mathf.Sin(now * 1.17f + t.phase * 0.6f);
                    var hinge = new Vector3(t.foot.x, t.hinge, t.foot.z);
                    var bend = Matrix4x4.Translate(hinge) * Matrix4x4.Rotate(Quaternion.AngleAxis(lean * 0.45f, axis) * Quaternion.AngleAxis(side * 0.45f, toward)) * Matrix4x4.Translate(-hinge);
                    // the crown: quicker, a centimetre or two and a fraction of a degree of twist
                    float quick = force * (0.4f + 0.6f * gust);
                    var shiver = new Vector3(Mathf.Sin(now * 7.3f + t.phase), 0.5f * Mathf.Sin(now * 9.1f + t.phase * 2.3f), Mathf.Sin(now * 6.1f + t.phase * 1.3f)) * (0.012f * quick);
                    var crownMid = new Vector3(t.foot.x, t.bounds.center.y, t.foot.z);
                    var crown = bend * Matrix4x4.Translate(crownMid + shiver)
                        * Matrix4x4.Rotate(Quaternion.Euler(0f, 0.55f * quick * Mathf.Sin(now * 2.6f + t.phase * 1.9f), 0.12f * quick * Mathf.Sin(now * 4.4f + t.phase))) * Matrix4x4.Translate(-crownMid);
                    bool follows = t.lastDrawn == frame - 1;
                    foreach (var p in t.lods[level])
                    {
                        var rp = new RenderParams(p.mat)
                        {
                            worldBounds = t.bounds,
                            shadowCastingMode = ShadowCastingMode.Off,
                            receiveShadows = true,
                            motionVectorMode = MotionVectorGenerationMode.Object,
                            layer = LR2Layers.Default,
                        };
                        Graphics.RenderMesh(rp, p.mesh, p.sub, p.crown ? crown : Matrix4x4.identity, follows && p.crown ? t.lastCrown : (Matrix4x4?)null);
                    }
                    t.lastCrown = crown; t.lastDrawn = frame;
                }
            }
        }

        private static void BuildWind(Scene_ map)
        {
            TreeSway sway = null;
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(false))
                {
                    if (t.name != "Trees" || t.parent == null || t.parent.name != "Nature") continue;
                    if (sway == null) sway = map.home.gameObject.AddComponent<TreeSway>();
                    foreach (Transform tree in t) sway.Add(tree);
                }
            if (sway != null) map.log.Append($" {sway.Count} trees sway;");
        }
    }
}
