using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using Unity.AI.Navigation;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Sculpted Core terrain, Ring hills, Far misty ridges, glossy river water plane, puddle decals, and perimeter PlayerClip.
    /// Ground uses the exact same analytical <see cref="JunglePlan.GroundY"/> heightfield for visuals and physics.
    /// </summary>
    public static class JungleTerrain
    {
        public static void Build(JungleContext c)
        {
            var ground = JungleContext.Child(c.Structures, "Ground");
            BuildCoreMeshAndCollider(c, ground);
            BuildWaterPlane(c, ground);
            BuildOuterHills(c, 50f, 145f, 26, false);
            BuildOuterHills(c, 140f, 350f, 20, true);
            BuildPlayerClip(c);
            BuildPuddles(c);
        }

        private static void BuildCoreMeshAndCollider(JungleContext c, Transform ground)
        {
            const int Half = 50, Step = 2;
            int n = Half * 2 / Step;
            int verts = (n + 1) * (n + 1);
            var v = new Vector3[verts];
            var uv = new Vector2[verts];
            var col = new Color32[verts];
            var tris = new int[n * n * 6];
            for (int iz = 0; iz <= n; iz++)
                for (int ix = 0; ix <= n; ix++)
                {
                    float x = -Half + ix * Step, z = -Half + iz * Step;
                    float y = JunglePlan.GroundY(x, z);
                    int i = iz * (n + 1) + ix;
                    v[i] = new Vector3(x, y, z);
                    uv[i] = new Vector2(x, z);
                    float wet = Mathf.InverseLerp(0.15f, -0.45f, y);
                    col[i] = Color.Lerp(new Color(0.95f, 0.96f, 0.88f), new Color(0.55f, 0.52f, 0.44f), wet);
                }
            int k = 0;
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    int i0 = iz * (n + 1) + ix, i1 = i0 + 1, i2 = i0 + n + 1, i3 = i2 + 1;
                    tris[k++] = i0; tris[k++] = i2; tris[k++] = i1;
                    tris[k++] = i1; tris[k++] = i2; tris[k++] = i3;
                }
            var mesh = new Mesh { name = "Jungle_CoreTerrain" };
            mesh.vertices = v; mesh.uv = uv; mesh.colors32 = col; mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            var go = new GameObject("Terrain_Core");
            go.transform.SetParent(ground, false);
            go.layer = LR2Layers.Default;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = c.Mat(JungleMat.ForestFloor);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;
            c.MergedMeshes.Add(mesh);
        }

        private static void BuildWaterPlane(JungleContext c, Transform ground)
        {
            const int SegsZ = 48;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int i = 0; i <= SegsZ; i++)
            {
                float z = Mathf.Lerp(-120f, 120f, i / (float)SegsZ);
                float cx = JunglePlan.RiverX(z);
                float hw = JunglePlan.RiverHalfWidth(z) + 2.6f;
                v.Add(new Vector3(cx - hw, JunglePlan.WaterY, z));
                v.Add(new Vector3(cx + hw, JunglePlan.WaterY, z));
                n.Add(Vector3.up); n.Add(Vector3.up);
                uv.Add(new Vector2(-hw, z)); uv.Add(new Vector2(hw, z));
                if (i < SegsZ)
                {
                    int o = i * 2;
                    t.Add(o); t.Add(o + 2); t.Add(o + 1);
                    t.Add(o + 1); t.Add(o + 2); t.Add(o + 3);
                }
            }
            c.DrawRaw(JungleMat.Water, v, n, uv, t);

            // Thin trigger-free footstep water strip slightly above riverbed so SurfaceType.Water plays on wading
            var wMesh = new Mesh { name = "Jungle_WaterCol" };
            wMesh.SetVertices(v); wMesh.SetNormals(n); wMesh.SetTriangles(t, 0);
            wMesh.RecalculateBounds();
            var wGo = new GameObject("River_WaterSurface");
            wGo.transform.SetParent(ground, false);
            wGo.layer = LR2Layers.Water;
            var mc = wGo.AddComponent<MeshCollider>();
            mc.sharedMesh = wMesh;
            mc.convex = false;
            wGo.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Water;
            c.MergedMeshes.Add(wMesh);
        }

        private static void BuildOuterHills(JungleContext c, float rIn, float rOut, int rings, bool far)
        {
            const int Segs = 48;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float rad = Mathf.Lerp(rIn, rOut, r / (float)rings);
                for (int s = 0; s <= Segs; s++)
                {
                    float a = s / (float)Segs * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * rad, z = Mathf.Sin(a) * rad;
                    float y = JunglePlan.GroundY(x, z);
                    if (r == 0) y -= 0.45f; // sink seam below core/ring edge
                    if (far && r > rings / 2) y += 16f * ((r - rings * 0.5f) / (rings * 0.5f));
                    v.Add(new Vector3(x, y, z));
                    n.Add(Vector3.up);
                    uv.Add(new Vector2(x, z) * 0.15f);
                }
            }
            int stride = Segs + 1;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < Segs; s++)
                {
                    int i0 = r * stride + s, i1 = i0 + 1, i2 = i0 + stride, i3 = i2 + 1;
                    t.Add(i0); t.Add(i1); t.Add(i2);
                    t.Add(i1); t.Add(i3); t.Add(i2);
                }
            c.DrawRaw(far ? JungleMat.MossStone : JungleMat.ForestFloor, v, n, uv, t, null, far);

            // Distant stone monolith silhouettes on west ridge (far view storytelling)
            if (far)
            {
                var rng = c.Rng("far monoliths");
                for (int i = 0; i < 4; i++)
                {
                    float z = -80f + i * 55f + (float)(rng.NextDouble() * 18.0 - 9.0);
                    float x = -155f - (float)(rng.NextDouble() * 45.0);
                    float gy = JunglePlan.GroundY(x, z) - 2f;
                    float h = 24f + (float)(rng.NextDouble() * 20.0);
                    c.Draw(JungleMat.MossStone, JungleMeshes.WornBlock(new Vector3(9f, h, 9f), 0.7f, 900 + i),
                        Matrix4x4.TRS(new Vector3(x, gy + h * 0.5f, z), Quaternion.Euler(0f, i * 27f, (float)(rng.NextDouble() - 0.5) * 6f), Vector3.one), true);
                }
            }
        }

        private static void BuildPuddles(JungleContext c)
        {
            var lib = FX.LR2FxLibrary.Instance;
            if (lib == null || lib.lightningScorch == null) return;
            var home = JungleContext.Child(c.Props, "Puddles");
            var mask = LR2MapPuddles.Blob(128);
            var mat = new Material(lib.lightningScorch) { name = "M_Jungle_Puddle", hideFlags = HideFlags.DontSave };
            if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", mask);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.03f, 0.035f, 0.03f, 0.65f));
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.96f);

            Vector3[] spots =
            {
                new Vector3(23f, 0f, -20f), new Vector3(29f, 0f, -12f), new Vector3(26f, 0f, 14f),
                new Vector3(-24f, 0f, -24f), new Vector3(-26f, 0f, 19f), new Vector3(-12f, 0f, -6f),
                new Vector3(12f, 0f, 8f), new Vector3(20f, 0f, -2f),
            };
            var rng = c.Rng("puddles");
            for (int i = 0; i < spots.Length; i++)
            {
                float sx = spots[i].x, sz = spots[i].z;
                float sy = JunglePlan.GroundY(sx, sz);
                var go = new GameObject("Puddle_" + i);
                go.transform.SetParent(home, false);
                go.transform.SetPositionAndRotation(new Vector3(sx, sy + 0.15f, sz), Quaternion.Euler(90f, (float)rng.NextDouble() * 360f, 0f));
                var dp = go.AddComponent<UnityEngine.Rendering.HighDefinition.DecalProjector>();
                dp.material = mat;
                float szw = 3.2f + (float)rng.NextDouble() * 2.4f;
                dp.size = new Vector3(szw, szw * (0.75f + (float)rng.NextDouble() * 0.45f), 0.7f);
                dp.fadeFactor = 0.85f;
            }
        }

        private static void BuildPlayerClip(JungleContext c)
        {
            const float High = 16f, Low = -4f;
            var home = JungleContext.Child(c.Structures, "PlayerClip");
            void Wall(Vector3 at, Vector3 size, bool noNav)
            {
                var go = new GameObject("Clip");
                go.transform.SetParent(home, false);
                go.transform.localPosition = at;
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = size;
                if (noNav) go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            }
            float x = JunglePlan.HalfX, z = JunglePlan.HalfZ, h = High - Low, y = (High + Low) * 0.5f;
            Wall(new Vector3(-x - 0.2f, y, 0f), new Vector3(0.4f, h, z * 2f + 2f), false);
            Wall(new Vector3(x + 0.2f, y, 0f), new Vector3(0.4f, h, z * 2f + 2f), false);
            Wall(new Vector3(0f, y, -z - 0.2f), new Vector3(x * 2f + 2f, h, 0.4f), false);
            Wall(new Vector3(0f, y, z + 0.2f), new Vector3(x * 2f + 2f, h, 0.4f), false);
            Wall(new Vector3(0f, High + 0.2f, 0f), new Vector3(x * 2f + 2f, 0.4f, z * 2f + 2f), true);
        }
    }
}
