using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using Unity.AI.Navigation;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// Sculpted Core desert & dry riverbed (wadi) terrain, Ring dunes with distant oil derricks, Far sandstone mesas,
    /// wadi rim ledges, and perimeter PlayerClip.
    /// </summary>
    public static class DesertTerrain
    {
        public static void Build(DesertContext c)
        {
            var ground = DesertContext.Child(c.Structures, "Ground");
            BuildCoreMeshAndCollider(c, ground);
            BuildOuterDunes(c, 50f, 160f, 24, false);
            BuildOuterDunes(c, 155f, 400f, 18, true);
            BuildOilRoad(c);
            BuildPlayerClip(c);
        }

        private static void BuildCoreMeshAndCollider(DesertContext c, Transform ground)
        {
            const int Half = 52, Step = 2;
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
                    float y = DesertPlan.GroundY(x, z);
                    int i = iz * (n + 1) + ix;
                    v[i] = new Vector3(x, y, z);
                    uv[i] = new Vector2(x, z);
                    float silt = Mathf.InverseLerp(-0.3f, -2.0f, y);
                    col[i] = Color.Lerp(new Color(1f, 0.96f, 0.88f), new Color(0.72f, 0.62f, 0.50f), silt);
                }
            int k = 0;
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    int i0 = iz * (n + 1) + ix, i1 = i0 + 1, i2 = i0 + n + 1, i3 = i2 + 1;
                    tris[k++] = i0; tris[k++] = i2; tris[k++] = i1;
                    tris[k++] = i1; tris[k++] = i2; tris[k++] = i3;
                }
            var mesh = new Mesh { name = "Desert_CoreTerrain" };
            mesh.vertices = v; mesh.uv = uv; mesh.colors32 = col; mesh.triangles = tris;
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();

            var go = new GameObject("Terrain_Core");
            go.transform.SetParent(ground, false);
            go.layer = LR2Layers.Default;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = c.Mat(DesertMat.SandPacked);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;
            c.MergedMeshes.Add(mesh);
        }

        private static void BuildOuterDunes(DesertContext c, float rIn, float rOut, int rings, bool far)
        {
            const int Segs = 48;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float rad = Mathf.Lerp(rIn, rOut, r / (float)rings);
                for (int s = 0; s <= Segs; s++)
                {
                    float a = s / (float)Segs * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * rad, z = Mathf.Sin(a) * rad;
                    float y = DesertPlan.GroundY(x, z);
                    if (r == 0) y -= 0.45f;
                    v.Add(new Vector3(x, y, z));
                    n.Add(Vector3.up);
                    uv.Add(new Vector2(x, z) * 0.14f);
                }
            }
            int st = Segs + 1;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < Segs; s++)
                {
                    int i0 = r * st + s, i1 = i0 + 1, i2 = i0 + st, i3 = i2 + 1;
                    t.Add(i0); t.Add(i1); t.Add(i2);
                    t.Add(i1); t.Add(i3); t.Add(i2);
                }
            c.DrawRaw(far ? DesertMat.Sand : DesertMat.Sand, v, n, uv, t, null, far);

            // Flat-topped desert mesas on the far horizon
            if (far)
            {
                Vector3[] mesas =
                {
                    new Vector3(-220f, 0f, 110f), new Vector3(-210f, 0f, -140f),
                    new Vector3(230f, 0f, 150f), new Vector3(215f, 0f, -165f), new Vector3(0f, 0f, 260f),
                };
                for (int i = 0; i < mesas.Length; i++)
                {
                    float h = 32f + (i % 3) * 14f;
                    float gy = DesertPlan.GroundY(mesas[i].x, mesas[i].z) - 4f;
                    c.Draw(DesertMat.Sandstone, DesertMeshes.Cylinder(44f, 28f, h, 9),
                        Matrix4x4.TRS(new Vector3(mesas[i].x, gy, mesas[i].z), Quaternion.Euler(0f, i * 41f, 0f), new Vector3(1.2f, 1f, 0.85f)), true);
                }
            }
        }

        private static void BuildOilRoad(DesertContext c)
        {
            // Worn gravel/asphalt oil field access road running N-S (one deliberate ~74 m sightline)
            c.Draw(DesertMat.AsphaltWorn, DesertMeshes.Box(new Vector3(7.4f, 0.14f, 140f), new Vector3(26f, 0.16f, 0f)),
                Matrix4x4.TRS(new Vector3(26f, 0.16f, 0f), Quaternion.identity, Vector3.one));
        }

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
