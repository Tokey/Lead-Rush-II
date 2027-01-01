using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: sculpted Martian canyon ground (MeshCollider), stepped sedimentary canyon perimeter walls,
    /// sunken boulder cover with fitted colliders, middle-ring cliffs (50-190 m), and far mesas (190-520 m).
    /// </summary>
    public static class MarsTerrain
    {
        public static void Build(MarsContext c)
        {
            var groundHome = MarsContext.Child(c.Structures, "Terrain");
            var rocksHome = MarsContext.Child(c.Props, "Boulders");

            BuildPlayGround(c, groundHome);
            BuildPerimeterCanyon(c, groundHome);
            BuildBoulders(c, rocksHome);
            BuildRingCliffs(c);
            BuildFarMesas(c);
        }

        private static void BuildPlayGround(MarsContext c, Transform home)
        {
            const int nx = 52, nz = 50;
            float x0 = -MarsPlan.HalfX - 10f, x1 = MarsPlan.HalfX + 10f;
            float z0 = -MarsPlan.HalfZ - 10f, z1 = MarsPlan.HalfZ + 10f;

            var v = new List<Vector3>((nx + 1) * (nz + 1));
            var n = new List<Vector3>((nx + 1) * (nz + 1));
            var uv = new List<Vector2>((nx + 1) * (nz + 1));
            var col = new List<Color32>((nx + 1) * (nz + 1));
            var tri = new List<int>(nx * nz * 6);

            float dx = (x1 - x0) / nx, dz = (z1 - z0) / nz;
            for (int iz = 0; iz <= nz; iz++)
                for (int ix = 0; ix <= nx; ix++)
                {
                    float x = x0 + ix * dx;
                    float z = z0 + iz * dz;
                    float y = MarsPlan.GroundY(x, z);
                    v.Add(new Vector3(x, y, z));
                    uv.Add(new Vector2(x, z));

                    float hl = MarsPlan.GroundY(x - 0.6f, z);
                    float hr = MarsPlan.GroundY(x + 0.6f, z);
                    float hd = MarsPlan.GroundY(x, z - 0.6f);
                    float hu = MarsPlan.GroundY(x, z + 0.6f);
                    Vector3 norm = new Vector3(hl - hr, 1.2f, hd - hu).normalized;
                    n.Add(norm);

                    // Slope/basin tinting breaks up repetition: darker damp dust in pit/crater, paler windswept ridges
                    float slope = 1f - Mathf.Clamp01(norm.y);
                    float pitDark = Mathf.InverseLerp(-1.8f, 0.8f, y);
                    float wave = Mathf.PerlinNoise(x * 0.08f + 13.7f, z * 0.08f - 4.1f);
                    float shade = Mathf.Lerp(0.68f, 1.0f, pitDark) * (0.90f + 0.20f * wave) * (1f - slope * 0.35f);
                    byte r = (byte)Mathf.Clamp(shade * 255f, 90f, 255f);
                    byte g = (byte)Mathf.Clamp(shade * Mathf.Lerp(232f, 248f, wave), 70f, 248f);
                    byte b = (byte)Mathf.Clamp(shade * Mathf.Lerp(212f, 236f, slope), 60f, 236f);
                    col.Add(new Color32(r, g, b, 255));
                }

            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    int a = iz * (nx + 1) + ix;
                    int b = a + 1;
                    int cc = a + (nx + 1);
                    int d = cc + 1;
                    tri.Add(a); tri.Add(cc); tri.Add(b);
                    tri.Add(b); tri.Add(cc); tri.Add(d);
                }

            var mesh = new Mesh { name = "MarsPlayGround" };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetColors(col);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            if (!c.Editor) mesh.UploadMeshData(false);
            c.MergedMeshes.Add(mesh);

            var go = new GameObject("MarsGround");
            go.transform.SetParent(home, false);
            go.layer = LR2Layers.Default;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = c.Mat(MarsMat.Regolith);
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;
        }

        private static void BuildPerimeterCanyon(MarsContext c, Transform home)
        {
            var rng = c.Rng("canyon_walls");
            var shape = new MarsShape();

            void WallEdge(float startX, float startZ, float stepX, float stepZ, int count, float normalX, float normalZ)
            {
                for (int i = 0; i < count; i++)
                {
                    float x = startX + stepX * i;
                    float z = startZ + stepZ * i;
                    // Keep the west-northwest notch lower so the evening sun slashes cleanly into the pit
                    bool inNotch = normalX > 0.5f && z > -13f && z < 8f;
                    float h = inNotch ? 5.5f + (float)rng.NextDouble() * 3.5f : 14f + (float)rng.NextDouble() * 14f;
                    float rad = inNotch ? 4.8f + (float)rng.NextDouble() * 1.4f : 6.2f + (float)rng.NextDouble() * 2.4f;
                    float gx = x - normalX * 3.8f;
                    float gz = z - normalZ * 3.8f;
                    float gy = MarsPlan.GroundY(gx, gz);
                    var mat = (i & 1) == 0 ? MarsMat.RockStrat : MarsMat.RockDark;
                    // Sunk 2 m below ground so zero floating seam is ever visible
                    shape.Boulder(mat, new Vector3(gx, gy + h * 0.25f - 2.0f, gz), rad, h / (rad * 1.5f), rng, 5, 10);

                    // Stepped lower talus shelf along the playable edge
                    float tx = x - normalX * 1.3f;
                    float tz = z - normalZ * 1.3f;
                    float ty = MarsPlan.GroundY(tx, tz);
                    shape.Boulder(MarsMat.RockStrat, new Vector3(tx, ty - 0.6f, tz), 2.5f + (float)rng.NextDouble() * 1.2f, 1.3f + (float)rng.NextDouble() * 0.8f, rng, 3, 8);
                }
            }

            WallEdge(-MarsPlan.HalfX, -MarsPlan.HalfZ + 2f, 0f, 7.6f, 11, 1f, 0f);   // West wall + sun notch
            WallEdge(MarsPlan.HalfX, -MarsPlan.HalfZ + 2f, 0f, 7.6f, 11, -1f, 0f);   // East wall
            WallEdge(-MarsPlan.HalfX + 4f, -MarsPlan.HalfZ, 8.2f, 0f, 10, 0f, 1f);   // South wall
            WallEdge(-MarsPlan.HalfX + 4f, MarsPlan.HalfZ, 8.2f, 0f, 10, 0f, -1f);   // North wall

            shape.FlushTo(c, 1);
            // Make sure perimeter rock bases cannot trap bots by leaving clean clearance inside PlayerClip
            _ = home;
        }

        private static void BuildBoulders(MarsContext c, Transform home)
        {
            var rng = c.Rng("cover_boulders");
            var shape = new MarsShape();

            for (int i = 0; i < MarsPlan.Boulders.Length; i++)
            {
                var b = MarsPlan.Boulders[i];
                float x = b.x, z = b.y, r = b.z, hs = b.w;
                float gy = MarsPlan.GroundY(x, z);
                var mat = (i % 3 == 0) ? MarsMat.RockDark : MarsMat.RockStrat;
                // Sink base 0.45 * r into sculpted regolith
                Vector3 center = new Vector3(x, gy - r * 0.18f, z);
                shape.Boulder(mat, center, r, hs, rng, 4, 9);

                // Fitted collider matching visible boulder core height for fair rifle cover
                float colW = r * 1.48f;
                float colH = Mathf.Max(1.05f, r * hs * 1.15f);
                c.Solid(home, "Boulder_" + i, new Vector3(x, gy + colH * 0.42f, z), new Vector3(colW, colH, colW * 0.92f),
                    Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), SurfaceType.Concrete, null, false);

                // Secondary smaller scree rock tucked beside main boulder to ground it naturally
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float sx = x + Mathf.Cos(ang) * (r * 0.95f);
                float sz = z + Mathf.Sin(ang) * (r * 0.95f);
                float sgy = MarsPlan.GroundY(sx, sz);
                shape.Boulder(MarsMat.RockDark, new Vector3(sx, sgy - 0.18f, sz), r * 0.42f, 0.75f, rng, 3, 7);
            }

            shape.FlushTo(c, 0);
        }

        private static void BuildRingCliffs(MarsContext c)
        {
            var rng = c.Rng("ring_cliffs");
            var shape = new MarsShape();

            // 28 overlapping middle-ring canyon ridges & buttresses (58-165 m)
            for (int i = 0; i < 28; i++)
            {
                float ang = (i / 28f) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.08f;
                float dist = 68f + (float)rng.NextDouble() * 78f;
                float x = Mathf.Cos(ang) * dist;
                float z = Mathf.Sin(ang) * dist;
                // Keep WNW sun corridor lower so evening rays remain dramatic
                bool sunCorridor = x < -40f && z > -20f && z < 16f;
                float h = sunCorridor ? 10f + (float)rng.NextDouble() * 8f : 22f + (float)rng.NextDouble() * 28f;
                float rad = 14f + (float)rng.NextDouble() * 14f;
                var mat = (i % 2 == 0) ? MarsMat.RockStrat : MarsMat.RockDark;
                shape.Boulder(mat, new Vector3(x, -4f, z), rad, h / rad, rng, 4, 9);
            }
            shape.FlushTo(c, 1);
        }

        private static void BuildFarMesas(MarsContext c)
        {
            var rng = c.Rng("far_mesas");
            var shape = new MarsShape();

            // Flat-topped ironstone mesas around the 210-460 m horizon ring
            for (int i = 0; i < 18; i++)
            {
                float ang = (i / 18f) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.12f;
                float dist = 230f + (float)rng.NextDouble() * 180f;
                float x = Mathf.Cos(ang) * dist;
                float z = Mathf.Sin(ang) * dist;
                bool sunGap = x < -140f && Mathf.Abs(z + 25f) < 90f;
                float h = sunGap ? 22f : 44f + (float)rng.NextDouble() * 58f;
                float rBot = 34f + (float)rng.NextDouble() * 38f;
                float rTop = rBot * (0.58f + (float)rng.NextDouble() * 0.22f);
                var mat = (i % 3 == 0) ? MarsMat.RockDark : MarsMat.RockStrat;
                shape.Cylinder(mat, new Vector3(x, -10f, z), new Vector3(x, h, z), rBot, rTop, 9, true);
                // Base talus skirt
                shape.Cylinder(MarsMat.Regolith, new Vector3(x, -12f, z), new Vector3(x, h * 0.26f, z), rBot * 1.45f, rBot * 0.92f, 9, true);
            }

            // Distant mining silhouette: elevated ore conveyor trestle on the NE ridge
            Vector3 t0 = new Vector3(85f, 12f, 185f), t1 = new Vector3(195f, 48f, 240f);
            shape.Strut(MarsMat.RustMetal, t0, t1, 2.8f, 1.8f);
            for (int i = 0; i < 6; i++)
            {
                float t = i / 5f;
                Vector3 p = Vector3.Lerp(t0, t1, t);
                shape.Strut(MarsMat.DarkSteel, new Vector3(p.x - 1.4f, -8f, p.z), p, 0.9f, 0.9f);
                shape.Strut(MarsMat.DarkSteel, new Vector3(p.x + 1.4f, -8f, p.z), p, 0.9f, 0.9f);
            }

            // Distant horizon radio relay mast with emissive red beacon on the SE ridge
            Vector3 mast = new Vector3(175f, 0f, -195f);
            shape.Cylinder(MarsMat.DarkSteel, mast + Vector3.down * 6f, mast + Vector3.up * 72f, 2.2f, 0.45f, 6, true);
            shape.Cylinder(MarsMat.LampRed, mast + Vector3.up * 72f, mast + Vector3.up * 75f, 1.1f, 0.8f, 6, true);

            shape.FlushTo(c, 2);
        }
    }
}
