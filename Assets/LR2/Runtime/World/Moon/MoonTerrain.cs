using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Moon
{
    /// <summary>
    /// B434: grey cratered lunar regolith (MeshCollider), sunken basalt boulders, rolling crater ridges,
    /// far highland ring + solar farm silhouette, and the Earth hanging low over the NNE ridge.
    /// </summary>
    public static class MoonTerrain
    {
        public static MeshRenderer EarthRenderer { get; private set; }

        public static void Build(MoonContext c)
        {
            EarthRenderer = null;
            var home = MoonContext.Child(c.Structures, "Terrain");
            var boulders = MoonContext.Child(c.Props, "Boulders");

            BuildPlayGround(c, home);
            BuildBoulders(c, boulders);
            BuildRingRidges(c);
            BuildFarHighlands(c);
            BuildEarth(c);
        }

        private static void BuildPlayGround(MoonContext c, Transform home)
        {
            const int nx = 54, nz = 50;
            float x0 = -MoonPlan.HalfX - 10f, x1 = MoonPlan.HalfX + 10f;
            float z0 = -MoonPlan.HalfZ - 10f, z1 = MoonPlan.HalfZ + 10f;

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
                    float y = MoonPlan.GroundY(x, z);
                    v.Add(new Vector3(x, y, z));
                    uv.Add(new Vector2(x, z));

                    float hl = MoonPlan.GroundY(x - 0.6f, z);
                    float hr = MoonPlan.GroundY(x + 0.6f, z);
                    float hd = MoonPlan.GroundY(x, z - 0.6f);
                    float hu = MoonPlan.GroundY(x, z + 0.6f);
                    Vector3 norm = new Vector3(hl - hr, 1.2f, hd - hu).normalized;
                    n.Add(norm);

                    // Subtle tonal breakup across crater floors, ejecta rims and flat regolith
                    float noise = Mathf.PerlinNoise(x * 0.09f + 7.1f, z * 0.09f - 3.4f);
                    float rim = Mathf.InverseLerp(-0.9f, 0.5f, y);
                    byte lum = (byte)Mathf.Clamp(Mathf.Lerp(175f, 248f, rim) * (0.86f + 0.22f * noise), 110f, 255f);
                    col.Add(new Color32(lum, lum, (byte)Mathf.Min(255, lum + 4), 255));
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

            var mesh = new Mesh { name = "MoonPlayGround" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            if (!c.Editor) mesh.UploadMeshData(false);
            c.MergedMeshes.Add(mesh);

            var go = new GameObject("MoonGround");
            go.transform.SetParent(home, false);
            go.layer = LR2Layers.Default;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = c.Mat(MoonMat.Regolith);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;
        }

        private static void BuildBoulders(MoonContext c, Transform home)
        {
            var rng = c.Rng("moon_boulders");
            var s = new MoonShape();
            for (int i = 0; i < MoonPlan.Boulders.Length; i++)
            {
                var b = MoonPlan.Boulders[i];
                float x = b.x, z = b.y, r = b.z, hs = b.w;
                float gy = MoonPlan.GroundY(x, z);
                s.Boulder(i % 2 == 0 ? MoonMat.Basalt : MoonMat.Regolith, new Vector3(x, gy - r * 0.22f, z), r, hs, rng, 4, 8);
                float colW = r * 1.42f;
                float colH = Mathf.Max(1.05f, r * hs * 1.15f);
                c.Solid(home, "LunarBoulder_" + i, new Vector3(x, gy + colH * 0.42f, z),
                    new Vector3(colW, colH, colW * 0.9f), Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f),
                    SurfaceType.Concrete, null, false);
            }
            s.FlushTo(c, 0);
        }

        private static void BuildRingRidges(MoonContext c)
        {
            var rng = c.Rng("moon_ring");
            var s = new MoonShape();
            for (int i = 0; i < 30; i++)
            {
                float ang = (i / 30f) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.08f;
                float azDeg = Mathf.Atan2(Mathf.Cos(ang), Mathf.Sin(ang)) * Mathf.Rad2Deg;
                float dist = 70f + (float)rng.NextDouble() * 82f;
                float x = Mathf.Cos(ang) * dist;
                float z = Mathf.Sin(ang) * dist;
                // Open NNE saddle so the Earth hangs prominently low over the crater ridge
                bool earthSaddle = Mathf.Abs(Mathf.DeltaAngle(azDeg, 25f)) < 26f;
                float h = earthSaddle ? 6f + (float)rng.NextDouble() * 5f : 14f + (float)rng.NextDouble() * 20f;
                float r = 16f + (float)rng.NextDouble() * 14f;
                s.Boulder(i % 3 == 0 ? MoonMat.Basalt : MoonMat.Regolith, new Vector3(x, -3f, z), r, h / r, rng, 4, 8);
            }
            s.FlushTo(c, 1);
        }

        private static void BuildFarHighlands(MoonContext c)
        {
            var rng = c.Rng("moon_far");
            var s = new MoonShape();
            for (int i = 0; i < 20; i++)
            {
                float ang = (i / 20f) * Mathf.PI * 2f;
                float azDeg = Mathf.Atan2(Mathf.Cos(ang), Mathf.Sin(ang)) * Mathf.Rad2Deg;
                float dist = 240f + (float)rng.NextDouble() * 160f;
                float x = Mathf.Cos(ang) * dist;
                float z = Mathf.Sin(ang) * dist;
                bool earthSaddle = Mathf.Abs(Mathf.DeltaAngle(azDeg, 25f)) < 28f;
                float h = earthSaddle ? 10f : 32f + (float)rng.NextDouble() * 44f;
                float r = 42f + (float)rng.NextDouble() * 34f;
                s.Boulder(MoonMat.Basalt, new Vector3(x, -8f, z), r, h / r, rng, 4, 9);
            }

            // Distant horizon comms dish & solar farm on NW highland
            Vector3 dishBase = new Vector3(-210f, 10f, 190f);
            s.Cylinder(MoonMat.HullGrey, dishBase + Vector3.down * 8f, dishBase + Vector3.up * 26f, 2.4f, 1.1f, 8, true);
            s.Cylinder(MoonMat.HullWhite, dishBase + Vector3.up * 26f, dishBase + new Vector3(14f, 34f, -10f), 1.6f, 14f, 12, false);
            for (int i = 0; i < 5; i++)
            {
                Vector3 at = new Vector3(-185f + i * 16f, 4f, -210f);
                s.Box(MoonMat.SolarCell, at, new Vector3(10f, 0.4f, 6f), Quaternion.Euler(28f, 18f, 0f));
                s.Strut(MoonMat.HullDark, at + Vector3.down * 8f, at, 0.8f, 0.8f);
            }
            s.FlushTo(c, 2);
        }

        private static void BuildEarth(MoonContext c)
        {
            var eHome = MoonContext.Child(c.Background, "EarthOverRidge");
            eHome.position = MoonPlan.EarthPosition;

            var mesh = MoonShape.BuildSphere("EarthSphere", MoonPlan.EarthRadius, 24, 36);
            c.MergedMeshes.Add(mesh);
            var go = new GameObject("EarthGlobe");
            go.transform.SetParent(eHome, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            EarthRenderer = go.AddComponent<MeshRenderer>();
            EarthRenderer.sharedMaterial = c.Mat(MoonMat.EarthSurface);
            EarthRenderer.shadowCastingMode = ShadowCastingMode.Off;
            EarthRenderer.receiveShadows = false;

            // Thin blue atmospheric limb halo shell
            var haloMesh = MoonShape.BuildSphere("EarthHaloSphere", MoonPlan.EarthRadius * 1.045f, 18, 28);
            c.MergedMeshes.Add(haloMesh);
            var hgo = new GameObject("EarthAtmosphereHalo");
            hgo.transform.SetParent(eHome, false);
            hgo.AddComponent<MeshFilter>().sharedMesh = haloMesh;
            var hr = hgo.AddComponent<MeshRenderer>();
            hr.sharedMaterial = c.Mat(MoonMat.EarthHalo);
            hr.shadowCastingMode = ShadowCastingMode.Off;
            hr.receiveShadows = false;
        }
    }
}
