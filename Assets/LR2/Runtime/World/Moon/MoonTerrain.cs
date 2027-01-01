using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Moon
{
    /// <summary>The regolith (walkable field and mountains as one surface), boulders, stones and the Earth.</summary>
    public static class MoonTerrain
    {
        public static MeshRenderer EarthRenderer { get; private set; }

        private const float X1 = 46f, Z1 = 42f;
        private const int Nx = 168, Nz = 154;

        public static void Build(MoonContext c)
        {
            EarthRenderer = null;
            var home = MoonContext.Child(c.Structures, "Terrain");
            var w = System.Diagnostics.Stopwatch.StartNew();
            _ = MoonPlan.GroundY(0f, 0f);
            long t0 = w.ElapsedMilliseconds;
            BuildField(c, home);
            long t1 = w.ElapsedMilliseconds;
            BuildMountains(c, MoonContext.Child(c.Background, "Mountains"));
            long t2 = w.ElapsedMilliseconds;
            BuildRocks(c, MoonContext.Child(c.Props, "Boulders"));
            long t3 = w.ElapsedMilliseconds;
            BuildEarth(c);
            Debug.Log($"[LR2] MOON terrain (ms): craters {t0} field {t1 - t0} mountains {t2 - t1} rocks {t3 - t2} earth {w.ElapsedMilliseconds - t3}");
        }

        private static Vector3 NormalAt(float x, float z, float e)
        {
            float hl = MoonPlan.GroundY(x - e, z), hr = MoonPlan.GroundY(x + e, z);
            float hd = MoonPlan.GroundY(x, z - e), hu = MoonPlan.GroundY(x, z + e);
            return new Vector3(hl - hr, 2f * e, hd - hu).normalized;
        }

        private static GameObject Ground(MoonContext c, Transform home, string name, List<Vector3> v, List<Vector3> n, List<int> tri, bool solid)
        {
            var uv = new List<Vector2>(v.Count);
            for (int i = 0; i < v.Count; i++) uv.Add(new Vector2(v[i].x, v[i].z));
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();     // the ground is mapped by world position: no tangents
            if (!c.Editor) mesh.UploadMeshData(false);
            c.MergedMeshes.Add(mesh);

            var go = new GameObject(name);
            go.transform.SetParent(home, false);
            go.layer = LR2Layers.Default;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = c.Mat(MoonMat.Regolith);
            if (!solid) return go;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;
            return go;
        }

        private static void BuildField(MoonContext c, Transform home)
        {
            var h = new float[Nx + 1, Nz + 1];
            var nor = new Vector3[Nx + 1, Nz + 1];
            System.Threading.Tasks.Parallel.For(0, Nx + 1, i =>
            {
                for (int k = 0; k <= Nz; k++)
                {
                    float x = Mathf.Lerp(-X1, X1, i / (float)Nx), z = Mathf.Lerp(-Z1, Z1, k / (float)Nz);
                    h[i, k] = MoonPlan.GroundY(x, z);
                    nor[i, k] = NormalAt(x, z, 0.3f);
                }
            });
            const int parts = 3;
            for (int px = 0; px < parts; px++)
                for (int pz = 0; pz < parts; pz++)
                {
                    int i0 = px * Nx / parts, i1 = (px + 1) * Nx / parts, k0 = pz * Nz / parts, k1 = (pz + 1) * Nz / parts, w = i1 - i0 + 1;
                    var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
                    for (int k = k0; k <= k1; k++)
                        for (int i = i0; i <= i1; i++)
                        {
                            v.Add(new Vector3(Mathf.Lerp(-X1, X1, i / (float)Nx), h[i, k], Mathf.Lerp(-Z1, Z1, k / (float)Nz)));
                            n.Add(nor[i, k]);
                        }
                    for (int k = 0; k < k1 - k0; k++)
                        for (int i = 0; i < i1 - i0; i++)
                        {
                            int a = k * w + i, b = a + 1, d = a + w, e = d + 1;
                            tri.Add(a); tri.Add(d); tri.Add(b);
                            tri.Add(b); tri.Add(d); tri.Add(e);
                        }
                    Ground(c, home, $"MoonGround_{px}_{pz}", v, n, tri, true);
                }
        }

        private static void BuildMountains(MoonContext c, Transform home)
        {
            // the edge of the field, counter-clockwise, on the very vertices of the field so that no crack opens
            var edge = new List<Vector2>();
            for (int i = 0; i < Nx; i++) edge.Add(new Vector2(Mathf.Lerp(-X1, X1, i / (float)Nx), -Z1));
            for (int k = 0; k < Nz; k++) edge.Add(new Vector2(X1, Mathf.Lerp(-Z1, Z1, k / (float)Nz)));
            for (int i = 0; i < Nx; i++) edge.Add(new Vector2(Mathf.Lerp(X1, -X1, i / (float)Nx), Z1));
            for (int k = 0; k < Nz; k++) edge.Add(new Vector2(-X1, Mathf.Lerp(Z1, -Z1, k / (float)Nz)));
            const int rings = 52, sectors = 8;
            var reach = new float[rings + 1];
            for (int r = 1; r <= rings; r++) reach[r] = reach[r - 1] + 0.6f * Mathf.Pow(1.093f, r - 1);
            int count = edge.Count;
            // far rings leave out what they cannot draw
            var least = new float[rings + 1];
            for (int r = 0; r <= rings; r++) least[r] = reach[r] < 8f ? 0f : Mathf.Min(14f, reach[r] * 0.09f);
            for (int s = 0; s < sectors; s++)
            {
                int from = s * count / sectors, to = (s + 1) * count / sectors, w = to - from + 1;
                var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
                var vs = new Vector3[(rings + 1) * w];
                var ns = new Vector3[vs.Length];
                System.Threading.Tasks.Parallel.For(0, rings + 1, r =>
                {
                    for (int i = from; i <= to; i++)
                    {
                        Vector2 p = edge[i % count];
                        Vector2 q = p + p.normalized * reach[r];
                        int k = r * w + i - from;
                        vs[k] = new Vector3(q.x, MoonPlan.Ground(q.x, q.y, least[r]), q.y);
                        float e2 = 0.3f + reach[r] * 0.04f;
                        ns[k] = new Vector3(MoonPlan.Ground(q.x - e2, q.y, least[r]) - MoonPlan.Ground(q.x + e2, q.y, least[r]), 2f * e2,
                            MoonPlan.Ground(q.x, q.y - e2, least[r]) - MoonPlan.Ground(q.x, q.y + e2, least[r])).normalized;
                    }
                });
                v.AddRange(vs);
                n.AddRange(ns);
                for (int r = 0; r < rings; r++)
                    for (int i = 0; i < w - 1; i++)
                    {
                        int a = r * w + i, b = a + 1, d = a + w, e = d + 1;
                        tri.Add(a); tri.Add(b); tri.Add(d);
                        tri.Add(b); tri.Add(e); tri.Add(d);
                    }
                var go = Ground(c, home, "MoonMountains_" + s, v, n, tri, false);
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;   // coarse slopes shadowing themselves drew combs
            }
        }

        private static void BuildRocks(MoonContext c, Transform home)
        {
            var rng = c.Rng("moon_rocks");
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            var big = new MoonRockMesh[4]; var mid = new MoonRockMesh[6]; var bit = new MoonRockMesh[4];
            for (int i = 0; i < big.Length; i++) big[i] = MoonRockMesh.Make(rng, 3, 0.16f, 0.22f);
            for (int i = 0; i < mid.Length; i++) mid[i] = MoonRockMesh.Make(rng, i < 4 ? 1 : 2, 0.22f);
            var lump = new MoonRockMesh[] { MoonRockMesh.Make(rng, 2, 0.14f), MoonRockMesh.Make(rng, 2, 0.14f) };     // hulls and far blocks
            for (int i = 0; i < bit.Length; i++) bit[i] = MoonRockMesh.Make(rng, i < 2 ? 0 : 1, 0.55f);
            var s = new MoonShape();

            // boulders that give cover: what is seen is what stops a bullet
            for (int i = 0; i < MoonPlan.Boulders.Length; i++)
            {
                var b = MoonPlan.Boulders[i];
                float x = b.x, z = b.y, r = b.z * 1.15f, hs = b.w;
                if (MoonPlan.InBase(x, z, r) || (x + 33.5f) * (x + 33.5f) + (z + 31.5f) * (z + 31.5f) < 90f) continue;     // none on the landing pad
                var rock = big[i % big.Length];
                var go = new GameObject("LunarBoulder_" + i);
                go.transform.SetParent(home, false);
                go.transform.SetPositionAndRotation(new Vector3(x, MoonPlan.GroundY(x, z) + r * hs * 0.45f, z), Quaternion.Euler(R(-8f, 8f), R(0f, 360f), R(-8f, 8f)));
                go.transform.localScale = new Vector3(r, r * hs * 1.15f, r * R(0.8f, 1.05f));
                go.layer = LR2Layers.Default;
                var col = go.AddComponent<MeshCollider>();
                col.sharedMesh = rock.Hull(17);
                c.MergedMeshes.Add(col.sharedMesh);     // freed with the map
                col.convex = true;
                go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Concrete;
                s.Stamp(MoonMat.Rock, rock, go.transform.position, go.transform.rotation, go.transform.localScale);
                for (int k = 0; k < 7; k++)
                {
                    float a = R(0f, 6.28f), d = r * R(0.95f, 1.8f), rr = R(0.16f, 0.5f);
                    float cx = x + Mathf.Cos(a) * d, cz = z + Mathf.Sin(a) * d;
                    s.Stamp(MoonMat.Rock, mid[rng.Next(4)], new Vector3(cx, MoonPlan.GroundY(cx, cz) - rr * 0.05f, cz),
                        Quaternion.Euler(R(0f, 40f), R(0f, 360f), R(0f, 40f)), new Vector3(rr, rr * R(0.5f, 0.8f), rr));
                }
            }
            // loose rocks and pebbles everywhere outside the buildings
            for (int i = 0; i < 2600; i++)
            {
                float x = R(-52f, 52f), z = R(-48f, 48f);
                float rr = 0.035f + 0.30f * Mathf.Pow(R(0f, 1f), 5f);
                if (MoonPlan.InBase(x, z, 0.3f)) continue;
                var rock = rr > 0.24f ? mid[rng.Next(4)] : bit[rng.Next(bit.Length)];
                // stones lie half sunk in the powder
                s.Stamp(rr > 0.2f ? MoonMat.Rock : MoonMat.Grit, rock, new Vector3(x, MoonPlan.GroundY(x, z) - rr * 0.12f, z),
                    Quaternion.Euler(R(0f, 360f), R(0f, 360f), 0f), new Vector3(rr, rr * R(0.45f, 0.8f), rr * R(0.7f, 1.2f)));
            }
            s.FlushTo(c, -1);

            var far = new MoonShape();
            for (int i = 0; i < 260; i++)
            {
                float a = R(0f, 6.283f), d = 55f + 220f * R(0f, 1f) * R(0f, 1f), rr = 0.5f + 4.5f * Mathf.Pow(R(0f, 1f), 3f);
                float x = Mathf.Cos(a) * d, z = Mathf.Sin(a) * d;
                if (Mathf.Abs(x) < 50f && Mathf.Abs(z) < 46f) continue;
                if (d > 80f) rr = Mathf.Max(rr, 2f);
                float tall = rr * R(0.45f, 0.7f);
                far.Stamp(MoonMat.Rock, rr > 3.5f && d < 110f ? lump[rng.Next(lump.Length)] : mid[rng.Next(4)], new Vector3(x, MoonPlan.GroundY(x, z) - tall * R(0.15f, 0.4f), z),
                    Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f)), new Vector3(rr, tall, rr * R(0.7f, 1.1f)));
                if (rr <= 1.5f || d > 120f) continue;
                for (int k = 0; k < 5; k++)
                {
                    float b = R(0f, 6.283f), e = rr * R(0.9f, 1.6f), small = rr * R(0.08f, 0.2f), px = x + Mathf.Cos(b) * e, pz = z + Mathf.Sin(b) * e;
                    far.Stamp(MoonMat.Rock, bit[2 + rng.Next(2)], new Vector3(px, MoonPlan.GroundY(px, pz), pz), Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(small, small * 0.6f, small));
                }
            }
            far.FlushTo(c, 1);
        }

        private static void BuildEarth(MoonContext c)
        {
            var eHome = MoonContext.Child(c.Background, "EarthOverRidge");
            eHome.position = MoonPlan.EarthPosition;
            var mesh = MoonShape.BuildSphere("EarthSphere", MoonPlan.EarthRadius, 48, 72);
            mesh.RecalculateTangents();
            c.MergedMeshes.Add(mesh);
            var go = new GameObject("EarthGlobe");
            go.transform.SetParent(eHome, false);
            // the axis leans; the poles stand across the line of sight
            go.transform.localRotation = Quaternion.Euler(8f, 40f, 23f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            EarthRenderer = go.AddComponent<MeshRenderer>();
            EarthRenderer.sharedMaterial = c.Mat(MoonMat.EarthSurface);
            EarthRenderer.shadowCastingMode = ShadowCastingMode.Off;
            EarthRenderer.receiveShadows = false;
            EarthRenderer.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
        }
    }
}
