using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Moon
{
    /// <summary>
    /// Regolith bags: a filled sack with its sewn ends pressed flat, a seam along the middle, folds and a slumped top.
    /// A pile keeps its own two meshes: the sewn shape near the eye, a plain rounded block further off.
    /// </summary>
    public sealed class MoonBags
    {
        private readonly List<(Vector3 at, Vector3 size, Quaternion rot, int shape)> _bags = new List<(Vector3, Vector3, Quaternion, int)>();
        private static MoonRockMesh[] s_shapes;
        private const int Shapes = 7, Long = 12, Round = 18;

        public void Add(Vector3 at, Vector3 size, Quaternion rot)
        {
            int k = _bags.Count;
            // every other bag lies the other way round, so that the same folds do not stand side by side
            _bags.Add((at, size, (k & 1) == 0 ? rot : rot * Quaternion.Euler(0f, 180f, 0f), (k * 5 + 3) % Shapes));
        }

        private static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        // unit size, long along x
        private static MoonRockMesh Shape(int seed)
        {
            var rng = new System.Random(900 + seed);
            float ox = (float)rng.NextDouble() * 40f, oy = (float)rng.NextDouble() * 40f;
            var v = new Vector3[(Long + 1) * Round + 2];
            var n = new Vector3[v.Length];
            var t = new List<int>();
            for (int i = 0; i <= Long; i++)
            {
                float u = i / (float)Long * 2f - 1f, au = Mathf.Abs(u);
                // closer rings towards the ends
                u = Mathf.Sign(u) * Mathf.Pow(au, 0.7f); au = Mathf.Abs(u);
                float end = Smooth(0.62f, 1f, au);
                float full = Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(au, 7f)), 0.4f);
                for (int k = 0; k < Round; k++)
                {
                    float a = k / (float)Round * Mathf.PI * 2f;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    // a rounded rectangle across
                    float z = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.62f), y = Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.62f);
                    float tall = Mathf.Lerp(full, 0.16f, end * end), wide = Mathf.Lerp(Mathf.Lerp(full, 1f, 0.5f), 0.86f, end);
                    float fold = (Mathf.PerlinNoise(ox + u * 3.2f + a * 0.7f, oy + a * 2.1f - u * 1.7f) - 0.5f) * 0.17f
                               + (Mathf.PerlinNoise(oy + u * 11f, ox + a * 1.3f) - 0.5f) * 0.11f * end;
                    float seam = k == 0 || k == Round / 2 ? 0.055f : 0f;       // the stitched ridge along both sides
                    float slump = y > 0f ? 0.07f * Mathf.Sin(u * 5f + seed) - 0.06f * (1f - au) : 0f;
                    float yy = y * tall * (1f + fold) * 0.5f + slump * full * (y > 0f ? y : 0f);
                    if (yy < -0.4f) yy = -0.4f + (yy + 0.4f) * 0.25f;          // lies flat on what is under it
                    v[i * Round + k] = new Vector3(u * 0.5f * (1f + 0.03f * Mathf.Sin(a * 3f + seed)), yy, z * wide * (1f + fold * 0.7f + seam) * 0.5f);
                }
            }
            int e0 = (Long + 1) * Round, e1 = e0 + 1;
            v[e0] = new Vector3(-0.515f, -0.02f, 0f);
            v[e1] = new Vector3(0.515f, -0.02f, 0f);
            void Tri(int a, int b, int c)
            {
                Vector3 f = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                Vector3 mid = (v[a] + v[b] + v[c]) / 3f;
                if (Vector3.Dot(f, new Vector3(mid.x * 0.3f, mid.y, mid.z)) < 0f) { int s = b; b = c; c = s; f = -f; }
                t.Add(a); t.Add(b); t.Add(c);
                n[a] += f; n[b] += f; n[c] += f;
            }
            for (int i = 0; i < Long; i++)
                for (int k = 0; k < Round; k++)
                {
                    int a = i * Round + k, b = i * Round + (k + 1) % Round;
                    Tri(a, b, b + Round); Tri(a, b + Round, a + Round);
                }
            for (int k = 0; k < Round; k++) { Tri(e0, k, (k + 1) % Round); Tri(e1, Long * Round + k, Long * Round + (k + 1) % Round); }
            for (int i = 0; i < n.Length; i++) n[i] = n[i].normalized;
            return new MoonRockMesh { v = v, n = n, t = t.ToArray() };
        }

        public void Build(MoonContext c, Transform parent, string name)
        {
            if (_bags.Count == 0) return;
            if (s_shapes == null)
            {
                s_shapes = new MoonRockMesh[Shapes];
                for (int i = 0; i < Shapes; i++) s_shapes[i] = Shape(i);
            }
            var near = new MoonShape();
            var far = new MoonShape();
            foreach (var b in _bags)
            {
                near.Stamp(MoonMat.Bag, s_shapes[b.shape], b.at, b.rot, b.size);
                far.Bevel(MoonMat.Bag, b.at, b.size * 0.96f, b.rot, b.size.y * 0.3f);
            }
            var go = new GameObject("Bags_" + name);
            go.transform.SetParent(parent, false);
            var a = near.ToMesh(MoonMat.Bag, "Bags_" + name + "_near");
            var d = far.ToMesh(MoonMat.Bag, "Bags_" + name + "_far");
            c.MergedMeshes.Add(a);
            c.MergedMeshes.Add(d);
            // the group needs a place in the middle of the pile to measure its distance from
            go.transform.position = a.bounds.center;
            Renderer Part(Mesh mesh, string part)
            {
                var g = new GameObject("Bags_" + part);
                g.transform.SetParent(go.transform, false);
                g.transform.position = Vector3.zero;
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = c.Mat(MoonMat.Bag);
                return r;
            }
            Renderer rn = Part(a, "near"), rf = Part(d, "far");
            MoonLod.Set(go, rn, rf, 16f);
            c.Count((a.GetIndexCount(0) + d.GetIndexCount(0)) / 3);
            if (!c.Editor) { a.UploadMeshData(false); d.UploadMeshData(false); }
        }
    }

    /// <summary>A two-step distance switch in metres.</summary>
    public static class MoonLod
    {
        /// <summary>near up to <paramref name="metres"/>, then far (none: nothing is drawn further off).</summary>
        public static void Set(GameObject go, Renderer near, Renderer far, float metres)
        {
            var group = go.AddComponent<LODGroup>();
            var lods = far != null ? new[] { new LOD(0.5f, new[] { near }), new LOD(0.001f, new[] { far }) } : new[] { new LOD(0.5f, new[] { near }) };
            group.SetLODs(lods);
            group.RecalculateBounds();
            // what part of the screen height the group fills at that distance, at the field of view of play
            float tan = Mathf.Tan(32f * Mathf.Deg2Rad);
            float h = group.size * go.transform.lossyScale.x / (2f * metres * tan) * QualitySettings.lodBias;
            lods[0].screenRelativeTransitionHeight = Mathf.Clamp(h, 0.01f, 0.99f);
            if (far != null) lods[1].screenRelativeTransitionHeight = 0.001f;
            group.SetLODs(lods);
        }
    }
}
