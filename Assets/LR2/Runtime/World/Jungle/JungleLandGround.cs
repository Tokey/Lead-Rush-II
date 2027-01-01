using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;

namespace LR2.World.Jungle
{
    /// <summary>
    /// The ground of the field: a fine mesh (0.5 m) in tiles, with floor, bank clay, stony bed and deep silt by where a
    /// triangle lies, a coarser collider, and the puddles standing in the hollows.
    /// </summary>
    public static class JungleLandGround
    {
        public const float X0 = -52f, Z0 = -50f, Step = 0.5f;
        public const int NX = 208, NZ = 200;
        private static float[] s_h;

        /// <summary>Height of the drawn ground (the mesh), for things that must lie exactly on it.</summary>
        public static float Surface(float x, float z)
        {
            float fx = (x - X0) / Step, fz = (z - Z0) / Step;
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            if (s_h == null || ix < 0 || iz < 0 || ix >= NX || iz >= NZ) return JunglePlan.GroundY(x, z);
            fx -= ix; fz -= iz;
            int i = iz * (NX + 1) + ix;
            float a = s_h[i], b = s_h[i + 1], c = s_h[i + NX + 1], d = s_h[i + NX + 2];
            return fx + fz <= 1f ? a + (b - a) * fx + (c - a) * fz : d + (c - d) * (1f - fx) + (b - d) * (1f - fz);
        }

        private static Task<float[]> s_heights;

        /// <summary>The heights are worked out on other threads; call it before the pictures are painted there.</summary>
        public static void Begin()
        {
            s_heights = Task.Run(() =>
            {
                var h = new float[(NX + 1) * (NZ + 1)];
                Parallel.For(0, NZ + 1, iz =>
                {
                    for (int ix = 0; ix <= NX; ix++) h[iz * (NX + 1) + ix] = JunglePlan.GroundY(X0 + ix * Step, Z0 + iz * Step);
                });
                return h;
            });
        }

        public static void Build(JungleContext c, Transform home)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (s_heights == null) Begin();
            s_h = s_heights.Result;
            s_heights = null;
            long waited = clock.ElapsedMilliseconds;
            var mats = new[] { JungleLandMaterials.Floor, JungleLandMaterials.Bank, JungleLandMaterials.Bed, JungleLandMaterials.Silt, JungleLandMaterials.Rock(true) };
            long painted = clock.ElapsedMilliseconds - waited;
            const int TilesX = 4, TilesZ = 5;
            int cx = NX / TilesX, cz = NZ / TilesZ;
            for (int tz = 0; tz < TilesZ; tz++)
                for (int tx = 0; tx < TilesX; tx++)
                    Tile(c, home, mats, tx * cx, tz * cz, cx, cz, $"Ground_{tx}_{tz}");
            Collider(c, home);
            Puddles(c, home);
            UnityEngine.Debug.Log($"[LR2] JUNGLE land ground: waited {waited} ms, materials {painted} ms, meshes {clock.ElapsedMilliseconds - painted - waited} ms");
        }

        private static void Tile(JungleContext c, Transform home, Material[] mats, int x0, int z0, int w, int d, string name)
        {
            var v = new Vector3[(w + 1) * (d + 1)];
            var n = new Vector3[v.Length];
            var uv = new Vector2[v.Length];
            for (int iz = 0; iz <= d; iz++)
                for (int ix = 0; ix <= w; ix++)
                {
                    int gx = x0 + ix, gz = z0 + iz, i = iz * (w + 1) + ix;
                    float x = X0 + gx * Step, z = Z0 + gz * Step;
                    v[i] = new Vector3(x, s_h[gz * (NX + 1) + gx], z);
                    float l = s_h[gz * (NX + 1) + Mathf.Max(0, gx - 1)], r = s_h[gz * (NX + 1) + Mathf.Min(NX, gx + 1)];
                    float b = s_h[Mathf.Max(0, gz - 1) * (NX + 1) + gx], f = s_h[Mathf.Min(NZ, gz + 1) * (NX + 1) + gx];
                    n[i] = new Vector3(l - r, 2f * Step, b - f).normalized;
                    uv[i] = new Vector2(x, z);
                }
            var sub = new List<int>[mats.Length];
            for (int m = 0; m < sub.Length; m++) sub[m] = new List<int>();
            for (int iz = 0; iz < d; iz++)
                for (int ix = 0; ix < w; ix++)
                {
                    int i0 = iz * (w + 1) + ix, i1 = i0 + 1, i2 = i0 + w + 1, i3 = i2 + 1;
                    Add(sub, v, i0, i2, i1);
                    Add(sub, v, i1, i2, i3);
                }
            var mesh = new Mesh { name = "JLand " + name };
            mesh.vertices = v; mesh.normals = n; mesh.uv = uv;
            var used = new List<Material>();
            int count = 0;
            for (int m = 0; m < sub.Length; m++) if (sub[m].Count > 0) count++;
            mesh.subMeshCount = count;
            for (int m = 0, s = 0; m < sub.Length; m++)
                if (sub[m].Count > 0) { mesh.SetTriangles(sub[m], s++); used.Add(mats[m]); }
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            c.MergedMeshes.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(home, false);
            go.layer = LR2Layers.Default;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = used.ToArray();
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void Add(List<int>[] sub, Vector3[] v, int a, int b, int d)
        {
            float x = (v[a].x + v[b].x + v[d].x) / 3f, z = (v[a].z + v[b].z + v[d].z) / 3f, y = (v[a].y + v[b].y + v[d].y) / 3f;
            int m = 0;
            float off = Mathf.Abs(x - JunglePlan.RiverX(z)) - JunglePlan.RiverHalfWidth(z);
            if (off < 4.5f)
            {
                float water = z > 47f ? JunglePlan.WaterY + 1.25f : JunglePlan.WaterY;
                float wild = (JungleLandHeight.Noise(x * 1.1f, z * 1.1f) - 0.5f) * 0.3f;
                if (y < water - 0.55f + wild * 0.5f) m = 3;
                else if (y < water + 0.07f + wild * 0.3f) m = 2;
                else if (y < water + 0.45f + wild || off < 1.2f + wild * 4f) m = 1;
            }
            // a face that stands up (the sides of the raised ground) is rock: the flat picture would smear down it
            if (m < 2 && off > 4.2f && Vector3.Cross(v[b] - v[a], v[d] - v[a]).normalized.y < 0.72f) m = 4;
            sub[m].Add(a); sub[m].Add(b); sub[m].Add(d);
        }

        private static void Collider(JungleContext c, Transform ground)
        {
            const int Skip = 2;
            int w = NX / Skip, d = NZ / Skip;
            var v = new Vector3[(w + 1) * (d + 1)];
            var t = new int[w * d * 6];
            for (int iz = 0; iz <= d; iz++)
                for (int ix = 0; ix <= w; ix++)
                    v[iz * (w + 1) + ix] = new Vector3(X0 + ix * Skip * Step, s_h[iz * Skip * (NX + 1) + ix * Skip], Z0 + iz * Skip * Step);
            int k = 0;
            for (int iz = 0; iz < d; iz++)
                for (int ix = 0; ix < w; ix++)
                {
                    int i0 = iz * (w + 1) + ix, i1 = i0 + 1, i2 = i0 + w + 1, i3 = i2 + 1;
                    t[k++] = i0; t[k++] = i2; t[k++] = i1;
                    t[k++] = i1; t[k++] = i2; t[k++] = i3;
                }
            var mesh = new Mesh { name = "Jungle_CoreTerrain" };
            mesh.vertices = v; mesh.triangles = t;
            mesh.RecalculateBounds();
            c.MergedMeshes.Add(mesh);
            var go = new GameObject("Terrain_Core");
            go.transform.SetParent(ground, false);
            go.layer = LR2Layers.Default;
            c.Cook.Add(go.AddComponent<MeshCollider>(), mesh);
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;
        }

        private static void Puddles(JungleContext c, Transform home)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            var spots = new List<Vector4>(JungleLandHeight.Hollows);
            foreach (var q in JungleLandHeight.Craters) spots.Add(new Vector4(q.x, q.y, q.z * 0.62f, -q.w * 0.5f));
            foreach (var q in spots)
            {
                float level = q.w > 0f ? Surface(q.x, q.y) + q.w * 0.42f : Surface(q.x, q.y) - q.w * 0.2f;
                int first = v.Count;
                const int Sides = 56;
                v.Add(new Vector3(q.x, level, q.y)); n.Add(Vector3.up); uv.Add(new Vector2(q.x, q.y) * 0.4f);
                for (int s = 0; s < Sides; s++)
                {
                    // out until the ground comes up through the water: the shore is the ground's own, ragged line
                    float a = -s / (float)Sides * Mathf.PI * 2f, r = 0.12f, cs = Mathf.Cos(a), sn = Mathf.Sin(a);
                    float most = q.z * (1.15f + 0.35f * JungleLandHeight.Noise(s * 0.9f, q.x));
                    while (r < most && Surface(q.x + cs * r, q.y + sn * r) < level + 0.004f) r += 0.07f;
                    // bays and tongues of mud (the noise is taken round a circle, so the shore closes)
                    r *= 0.3f + 1.05f * JungleLandHeight.Noise(cs * 2.1f + q.x * 3f, sn * 2.1f + q.y) + 0.5f * (JungleLandHeight.Noise(cs * 6.5f + q.y, sn * 6.5f + q.x) - 0.35f);
                    r = Mathf.Clamp(r, 0.1f, q.z * 1.35f);
                    var p = new Vector3(q.x + cs * r, level, q.y + sn * r);
                    v.Add(p); n.Add(Vector3.up); uv.Add(new Vector2(p.x, p.z) * 0.4f);
                    t.Add(first); t.Add(first + 1 + s); t.Add(first + 1 + (s + 1) % Sides);
                }
            }
            Flat(c, home, "Puddles", v, n, uv, t, JungleLandMaterials.Puddle);
        }

        /// <summary>One merged renderer that casts no shadow and stays out of ray tracing.</summary>
        public static MeshRenderer Flat(JungleContext c, Transform home, string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Material m)
        {
            var mesh = new Mesh { name = "JLand " + name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v);
            if (n != null) mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            if (n == null) mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            c.MergedMeshes.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(home, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.rayTracingMode = RayTracingMode.Off;
            return r;
        }
    }
}
