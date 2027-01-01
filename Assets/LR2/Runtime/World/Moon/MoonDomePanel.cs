using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Moon
{
    /// <summary>B434: a quarter of a dome's glass. Every pane keeps its own harm: a star where it is hit, then the whole pane crazed,
    /// then it bursts. Drawn and hit as one mesh as long as the panes are whole.</summary>
    public sealed class MoonDomePanel : MonoBehaviour, IDamageable
    {
        public sealed class Pane
        {
            public Vector3 mid;
            public Mesh mesh;
            public float total, stress, last;
            /// <summary>0 whole, 1 starred, 2 crazed, 3 burst.</summary>
            public int step;
            public GameObject own, star;
        }

        public MoonDomeBreach breach;
        public MeshRenderer panelRenderer;
        public int quad;
        /// <summary>Middle of the pane field.</summary>
        public Vector3 at;
        public List<Pane> panes = new List<Pane>();
        private Mesh _drawn, _hit;

        public void Join()
        {
            if (_drawn == null) { _drawn = GetComponent<MeshFilter>().sharedMesh; _hit = new Mesh { name = name + "_Hit" }; }
            Combine(_drawn, p => p.step < 2);
            Combine(_hit, p => p.step < 3);
            var col = GetComponent<MeshCollider>();
            col.sharedMesh = null;
            if (_hit.vertexCount > 0) col.sharedMesh = _hit;
        }

        private void Combine(Mesh into, System.Func<Pane, bool> which)
        {
            var parts = new List<CombineInstance>(panes.Count);
            foreach (var p in panes) if (which(p)) parts.Add(new CombineInstance { mesh = p.mesh, transform = Matrix4x4.identity });
            into.Clear();
            if (parts.Count > 0) into.CombineMeshes(parts.ToArray(), true, true);
        }

        public int Nearest(Vector3 from)
        {
            int best = -1;
            float d = float.MaxValue;
            for (int i = 0; i < panes.Count; i++)
            {
                if (panes[i].step >= 3) continue;
                float q = (panes[i].mid - from).sqrMagnitude;
                if (q < d) { d = q; best = i; }
            }
            return best;
        }

        /// <summary>Shows pane <paramref name="i"/> at the given step, with the star at <paramref name="hit"/>.</summary>
        public void Show(int i, int step, Vector3 hit)
        {
            var p = panes[i];
            if (step <= p.step) return;
            p.step = step;
            if (p.star != null) { DropStar(p.star); p.star = null; }
            if (step < 3) p.star = Star(hit, p.mid, step == 1 ? 0.55f : 1.25f, i * 31 + quad * 977 + step);
            if (step == 2)
            {
                p.own = new GameObject("CrazedPane");
                p.own.transform.SetParent(transform, false);
                p.own.AddComponent<MeshFilter>().sharedMesh = p.mesh;
                var r = p.own.AddComponent<MeshRenderer>();
                r.sharedMaterial = MoonMaterials.Get(MoonMat.GlassCracked);
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (step == 3 && p.own != null) { Destroy(p.own); p.own = null; }
            if (step >= 2) Join();
        }

        private static void DropStar(GameObject star)
        {
            Destroy(star.GetComponent<MeshFilter>().sharedMesh);
            Destroy(star);
        }

        // the crack itself: thin jagged splinters of light from the point of the blow, and two broken rings
        private GameObject Star(Vector3 hit, Vector3 mid, float reach, int seed)
        {
            var rng = new System.Random(seed);
            Vector3 n = (mid - breach.center - Vector3.up * 1.25f).normalized;
            Vector3 u = Vector3.Cross(n, Vector3.up).normalized, w = Vector3.Cross(u, n);
            if (u.sqrMagnitude < 0.5f) { u = Vector3.right; w = Vector3.forward; }
            Vector3 at0 = hit + n * 0.03f;
            var v = new List<Vector3>();
            var tri = new List<int>();
            void Line(Vector3 a, Vector3 b, float wa, float wb)
            {
                Vector3 side = Vector3.Cross(b - a, n).normalized;
                int o = v.Count;
                v.Add(a - side * wa); v.Add(a + side * wa); v.Add(b + side * wb); v.Add(b - side * wb);
                tri.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3, o, o + 2, o + 1, o, o + 3, o + 2 });
            }
            int rays = 9 + rng.Next(5);
            var ring = new Vector3[rays];
            for (int r = 0; r < rays; r++)
            {
                float a = (r + (float)rng.NextDouble() * 0.6f) / rays * Mathf.PI * 2f;
                Vector3 from = at0;
                float len = reach * (0.45f + 0.75f * (float)rng.NextDouble());
                for (int k = 1; k <= 4; k++)
                {
                    float b = a + ((float)rng.NextDouble() - 0.5f) * 0.35f;
                    Vector3 to = from + (u * Mathf.Cos(b) + w * Mathf.Sin(b)) * (len * 0.25f);
                    Line(from, to, 0.007f * (1f - (k - 1) * 0.22f), 0.007f * (1f - k * 0.22f));
                    if (k == 1) ring[r] = to;
                    from = to;
                }
            }
            for (int r = 0; r < rays; r++) if (rng.NextDouble() < 0.75) Line(ring[r], ring[(r + 1) % rays], 0.004f, 0.004f);
            var mesh = new Mesh { name = "PaneStar" };
            mesh.SetVertices(v);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject("PaneStar");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MoonMaterials.Get(MoonMat.HullWhite);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            return go;
        }

        private void OnDestroy()
        {
            foreach (var p in panes)
            {
                if (p.mesh != null) Destroy(p.mesh);
                if (p.star != null) Destroy(p.star.GetComponent<MeshFilter>().sharedMesh);
            }
            if (_hit != null) Destroy(_hit);
        }

        public bool CanBeDamaged => breach != null;

        public float ApplyDamage(ref DamageInfo info)
        {
            if (breach == null || info.type == DamageType.Explosion) return 0f;       // blasts come through MoonDomeBreach.OnBlast
            int i = Nearest(info.point);
            if (i < 0) return 0f;
            breach.Harm(this, i, info.amount, info.point);
            return info.amount;
        }
    }
}
