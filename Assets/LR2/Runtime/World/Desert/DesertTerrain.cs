using System.Collections.Generic;
using System.Diagnostics;
using LR2.Combat;
using LR2.Core;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace LR2.World.Desert
{
    /// <summary>
    /// The ground everywhere: the core square (mesh, collider and painted pictures, with the dry riverbed cut into it), the dunes to the
    /// horizon, the worn road and the player clip. Heights come from <see cref="DesertPlan.GroundY"/>.
    /// </summary>
    public static class DesertTerrain
    {
        private const int ChunksX = 4, ChunksZ = 3;

        /// <summary>The ground is worked out on another thread; <see cref="Build"/> makes its meshes.</summary>
        public static void Begin(DesertContext c)
        {
            _ = DesertPlan.Grid;
            var ground = DesertContext.Child(c.Structures, "Ground");
            LR2Later.Start("ground", () =>
            {
                BuildCore(c, ground);
                BuildOuter(c, ground);
                BuildRoad(c, ground);
            });
            DesertLandPaint.Begin(ChunksX, ChunksZ, DesertPlan.CoreNx / ChunksX * DesertPlan.Cell, DesertPlan.CoreNz / ChunksZ * DesertPlan.Cell);
        }

        public static void Build(DesertContext c)
        {
            var clock = Stopwatch.StartNew();
            long waited = LR2Later.Finish("ground");
            BuildPlayerClip(c);
            if (LR2RunFlags.HasFlag("-lr2DesertCheck")) { c.Cook.Flush(); CheckHeights(c); }
            Debug.Log($"[LR2] DESERT land ground, outer and road {clock.ElapsedMilliseconds} ms (waited {waited})");
        }

        /// <summary>-lr2DesertCheck: the collider of the core against <see cref="DesertPlan.GroundY"/> at many places.</summary>
        private static void CheckHeights(DesertContext c)
        {
            Physics.SyncTransforms();
            var cols = c.Structures.Find("Ground").GetComponentsInChildren<MeshCollider>();
            var rng = new System.Random(7);
            float worst = 0f; int missed = 0, tried = 6000;
            for (int i = 0; i < tried; i++)
            {
                // half of the places in and beside the riverbed
                float z = (float)rng.NextDouble() * 92f - 46f;
                float x = i % 2 == 0 ? (float)rng.NextDouble() * 100f - 50f : DesertPlan.WadiX(z) + (float)rng.NextDouble() * 14f - 7f;
                var ray = new Ray(new Vector3(x, 40f, z), Vector3.down);
                bool got = false;
                foreach (var col in cols)
                    if (col.Raycast(ray, out var hit, 60f)) { worst = Mathf.Max(worst, Mathf.Abs(hit.point.y - DesertPlan.GroundY(x, z))); got = true; break; }
                if (!got) missed++;
            }
            string word = missed == 0 && worst <= 0.05f ? "ok" : "BAD";
            Debug.Log($"[LR2] DESERT CHECK {word} ground: {tried} places, {missed} without collider, mesh against GroundY worst {worst * 100f:F1} cm");
        }

        private static Vector3 NormalAt(float x, float z, float e)
        {
            float dx = DesertPlan.GroundY(x + e, z) - DesertPlan.GroundY(x - e, z);
            float dz = DesertPlan.GroundY(x, z + e) - DesertPlan.GroundY(x, z - e);
            return new Vector3(-dx, 2f * e, -dz).normalized;
        }

        /// <summary>Along +x in the ground's plane: its pictures run along x and z.</summary>
        private static Vector4[] Tangents(Vector3[] n)
        {
            var t = new Vector4[n.Length];
            for (int i = 0; i < t.Length; i++)
            {
                Vector3 a = new Vector3(1f - n[i].x * n[i].x, -n[i].x * n[i].y, -n[i].x * n[i].z).normalized;
                t[i] = new Vector4(a.x, a.y, a.z, -1f);
            }
            return t;
        }

        private static void BuildCore(DesertContext c, Transform ground)
        {
            var grid = DesertPlan.Grid;
            int perX = DesertPlan.CoreNx / ChunksX, perZ = DesertPlan.CoreNz / ChunksZ, row = DesertPlan.CoreNx + 1;
            for (int cz = 0; cz < ChunksZ; cz++)
                for (int cx = 0; cx < ChunksX; cx++)
                {
                    var v = new Vector3[(perX + 1) * (perZ + 1)];
                    var n = new Vector3[v.Length];
                    var uv = new Vector2[v.Length];
                    int ox = cx * perX, oz = cz * perZ;
                    System.Threading.Tasks.Parallel.For(0, perZ + 1, iz =>
                    {
                        for (int ix = 0; ix <= perX; ix++)
                        {
                            int gx = ox + ix, gz = oz + iz, i = iz * (perX + 1) + ix;
                            float x = -DesertPlan.CoreX + gx * DesertPlan.Cell, z = -DesertPlan.CoreZ + gz * DesertPlan.Cell;
                            v[i] = new Vector3(x, grid[gz * row + gx], z);
                            n[i] = NormalAt(x, z, 0.3f);
                            uv[i] = new Vector2(ix / (float)perX, iz / (float)perZ);
                        }
                    });
                    var tris = new int[perX * perZ * 6];
                    int k = 0;
                    for (int iz = 0; iz < perZ; iz++)
                        for (int ix = 0; ix < perX; ix++)
                        {
                            int i0 = iz * (perX + 1) + ix, i1 = i0 + 1, i2 = i0 + perX + 1, i3 = i2 + 1;
                            tris[k++] = i0; tris[k++] = i2; tris[k++] = i1;
                            tris[k++] = i1; tris[k++] = i2; tris[k++] = i3;
                        }
                    var tan = Tangents(n);
                    int chunk = cz * ChunksX + cx;
                    LR2Later.Do(() =>
                    {
                        var mesh = new Mesh { name = $"Desert_Ground_{chunk % ChunksX}_{chunk / ChunksX}" };
                        mesh.vertices = v; mesh.normals = n; mesh.uv = uv; mesh.triangles = tris;
                        mesh.tangents = tan; mesh.RecalculateBounds();
                        var go = new GameObject(mesh.name);
                        go.transform.SetParent(ground, false);
                        go.layer = LR2Layers.Default;
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var r = go.AddComponent<MeshRenderer>();
                        DesertLandPaint.Wants(r, chunk);
                        r.shadowCastingMode = ShadowCastingMode.On;
                        c.Cook.Add(go.AddComponent<MeshCollider>(), mesh);
                        go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;
                        c.MergedMeshes.Add(mesh);
                    });
                }
        }

        /// <summary>Square rings from the rim of the core to the horizon, finer near the field.</summary>
        private static void BuildOuter(DesertContext c, Transform ground)
        {
            float[] reach = { 0f, 1f, 2.5f, 4.5f, 7f, 10f, 13.5f, 18f, 23f, 29f, 36f, 44f, 53f, 63f, 74f, 86f, 100f, 116f, 134f, 155f, 180f, 210f, 245f, 290f, 345f, 410f };
            var rim = new List<Vector2>();
            float cx = DesertPlan.CoreX, cz = DesertPlan.CoreZ;
            for (float x = -cx; x < cx - 0.1f; x += 1f) rim.Add(new Vector2(x, -cz));
            for (float z = -cz; z < cz - 0.1f; z += 1f) rim.Add(new Vector2(cx, z));
            for (float x = cx; x > -cx + 0.1f; x -= 1f) rim.Add(new Vector2(x, cz));
            for (float z = cz; z > -cz + 0.1f; z -= 1f) rim.Add(new Vector2(-cx, z));
            int[] starts = { 0, (int)(2 * cx), (int)(2 * cx + 2 * cz), (int)(4 * cx + 2 * cz), rim.Count };
            for (int side = 0; side < 4; side++)
            {
                int count = starts[side + 1] - starts[side] + 1;
                var v = new Vector3[count * reach.Length];
                var n = new Vector3[v.Length];
                var uv = new Vector2[v.Length];
                int start = starts[side];
                System.Threading.Tasks.Parallel.For(0, reach.Length, r =>
                {
                    for (int s = 0; s < count; s++)
                    {
                        Vector2 p = rim[(start + s) % rim.Count];
                        var inner = new Vector2(Mathf.Clamp(p.x, -cx + 26f, cx - 26f), Mathf.Clamp(p.y, -cz + 26f, cz - 26f));
                        Vector2 q = p + (p - inner).normalized * reach[r];
                        float y = DesertPlan.GroundY(q.x, q.y);
                        int i = r * count + s;
                        v[i] = new Vector3(q.x, y, q.y);
                        n[i] = NormalAt(q.x, q.y, Mathf.Clamp(reach[r] * 0.1f, 0.3f, 5f));
                        uv[i] = new Vector2(DesertLandPaint.OuterU(q.x), DesertLandPaint.OuterU(q.y));
                    }
                });
                var tris = new int[(count - 1) * (reach.Length - 1) * 6];
                int k = 0;
                for (int r = 0; r < reach.Length - 1; r++)
                    for (int s = 0; s < count - 1; s++)
                    {
                        int i0 = r * count + s, i1 = i0 + 1, i2 = i0 + count, i3 = i2 + 1;
                        tris[k++] = i0; tris[k++] = i1; tris[k++] = i2;
                        tris[k++] = i1; tris[k++] = i3; tris[k++] = i2;
                    }
                var tan = Tangents(n);
                int name = side;
                LR2Later.Do(() =>
                {
                    var mesh = new Mesh { name = "Desert_Outer_" + name };
                    mesh.vertices = v; mesh.normals = n; mesh.uv = uv; mesh.triangles = tris;
                    mesh.tangents = tan; mesh.RecalculateBounds();
                    var go = new GameObject(mesh.name);
                    go.transform.SetParent(ground, false);
                    go.layer = LR2Layers.Default;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var rr = go.AddComponent<MeshRenderer>();
                    DesertLandPaint.Wants(rr, -1);
                    rr.shadowCastingMode = ShadowCastingMode.Off;
                    c.MergedMeshes.Add(mesh);
                });
            }
        }

        /// <summary>The oil field road, north to south and on to the horizon: broken edges, laid on the ground.</summary>
        private static void BuildRoad(DesertContext c, Transform ground)
        {
            var m = new LandMesh();
            const int Across = 7;
            var zs = new List<float>();
            for (float z = -230f; z < 230f; z += Mathf.Abs(z) < 47f ? 0.5f : 3f) zs.Add(z);
            zs.Add(230f);
            var row = new Vector3[Across];
            var last = new Vector3[Across];
            for (int i = 0; i < zs.Count; i++)
            {
                float z = zs[i];
                float left = 22.5f + LandNoise.Value(z * 0.45f, 0f, 61) * 0.8f, right = 29.6f - LandNoise.Value(z * 0.45f, 9f, 62) * 0.8f;
                for (int a = 0; a < Across; a++)
                {
                    float t = a / (float)(Across - 1), x = Mathf.Lerp(left, right, t);
                    float lift = a == 0 || a == Across - 1 ? -0.015f : 0.03f;
                    row[a] = new Vector3(x, DesertPlan.GroundY(x, z) + (Mathf.Abs(z) < 47f ? lift : lift + 0.08f), z);
                }
                if (i > 0)
                    for (int a = 0; a < Across - 1; a++)
                        m.Quad(last[a], row[a], row[a + 1], last[a + 1], RoadUv(last[a]), RoadUv(row[a]), RoadUv(row[a + 1]), RoadUv(last[a + 1]));
                System.Array.Copy(row, last, Across);
            }
            LR2Later.Do(() => m.Make(c, ground, "Desert_Road", DesertLandMats.Road(c), false));
        }

        private static Vector2 RoadUv(Vector3 p) => new Vector2((p.x - 22.5f) / 7.2f, p.z / 14.4f);

        private static void BuildPlayerClip(DesertContext c)
        {
            const float High = 18f, Low = -5f;
            var home = DesertContext.Child(c.Structures, "PlayerClip");
            void Wall(Vector3 at, Vector3 size, bool noNav)
            {
                var go = new GameObject("Clip");
                go.transform.SetParent(home, false);
                go.transform.localPosition = at;
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = size;
                if (noNav) go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            }
            float x = DesertPlan.HalfX, z = DesertPlan.HalfZ, h = High - Low, y = (High + Low) * 0.5f;
            Wall(new Vector3(-x - 0.2f, y, 0f), new Vector3(0.4f, h, z * 2f + 2f), false);
            Wall(new Vector3(x + 0.2f, y, 0f), new Vector3(0.4f, h, z * 2f + 2f), false);
            Wall(new Vector3(0f, y, -z - 0.2f), new Vector3(x * 2f + 2f, h, 0.4f), false);
            Wall(new Vector3(0f, y, z + 0.2f), new Vector3(x * 2f + 2f, h, 0.4f), false);
            Wall(new Vector3(0f, High + 0.2f, 0f), new Vector3(x * 2f + 2f, 0.4f, z * 2f + 2f), true);
        }
    }
}
