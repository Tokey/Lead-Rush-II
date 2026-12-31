using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Jungle
{
    /// <summary>
    /// The land outside the field: one mesh from the edge of the ground to 340 m, forest on the slopes, limestone where
    /// they stand up, a waterfall on one of the walls, and low clouds hanging at the ridges.
    /// </summary>
    public static class JungleLandHorizon
    {
        private const float EX = 51.6f, EZ = 49.6f;

        public static void Build(JungleContext c, Transform home)
        {
            // round the edge of the ground mesh, then out along the line from the middle
            var edge = new List<Vector2>();
            void Side(Vector2 a, Vector2 b) { int n = Mathf.CeilToInt((b - a).magnitude / 1.05f); for (int i = 0; i < n; i++) edge.Add(Vector2.Lerp(a, b, i / (float)n)); }
            Side(new Vector2(EX, -EZ), new Vector2(EX, EZ)); Side(new Vector2(EX, EZ), new Vector2(-EX, EZ));
            Side(new Vector2(-EX, EZ), new Vector2(-EX, -EZ)); Side(new Vector2(-EX, -EZ), new Vector2(EX, -EZ));
            var radii = new List<float> { 0f };
            for (float r = 0f, step = 1.1f; r < 300f; step = Mathf.Min(step * 1.085f, 13f)) radii.Add(r += step);
            int S = edge.Count, R = radii.Count - 1;
            var v = new Vector3[(S + 1) * (R + 1)];
            var uv = new Vector2[v.Length];
            for (int i = 0; i <= S; i++)
            {
                Vector2 e = edge[i % S], dir = e.normalized;
                for (int k = 0; k <= R; k++)
                {
                    float r = radii[k];
                    // further out the direction turns from the square to the circle
                    Vector2 p = e + dir * r;
                    float y = JunglePlan.GroundY(p.x, p.y);
                    if (k == 0) y -= 0.05f;
                    // lumps of tree crowns on the slopes
                    float lump = Mathf.Clamp01((r - 12f) / 14f);
                    y += lump * ((JungleLandHeight.Noise(p.x * 0.27f, p.y * 0.27f) - 0.45f) * 4.4f + (JungleLandHeight.Noise(p.x * 0.11f, p.y * 0.11f) - 0.5f) * 3.2f);
                    v[k * (S + 1) + i] = new Vector3(p.x, y, p.y);
                    uv[k * (S + 1) + i] = new Vector2(p.x, p.y);
                }
            }
            var forest = new List<int>();
            var near = new List<int>();
            var stone = new List<int>();
            for (int k = 0; k < R; k++)
                for (int i = 0; i < S; i++)
                {
                    int i0 = k * (S + 1) + i, i1 = i0 + 1, i2 = i0 + S + 1, i3 = i2 + 1;
                    Tri(i0, i2, i1); Tri(i1, i2, i3);
                }
            void Tri(int a, int b, int d)
            {
                Vector3 n = Vector3.Cross(v[b] - v[a], v[d] - v[a]).normalized;
                if (n.y < 0f) { n = -n; (b, d) = (d, b); }
                Vector3 m = (v[a] + v[b] + v[d]) / 3f;
                float far = JungleLandHeight.Beyond(m.x, m.z);
                var list = far > 24f && n.y < 0.5f + (JungleLandHeight.Noise(m.x * 0.11f, m.z * 0.11f) - 0.5f) * 0.3f ? stone : far < 15f ? near : forest;
                list.Add(a); list.Add(b); list.Add(d);
            }

            var mesh = new Mesh { name = "JLand hills", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = v; mesh.uv = uv;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(forest, 0);
            mesh.SetTriangles(near, 1);
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            c.MergedMeshes.Add(mesh);
            Put(home, "Hills", mesh, new[] { JungleLandMaterials.Canopy, JungleLandMaterials.Floor });
            Cliffs(c, home, v, normals, stone);
            Waterfall(c, home);
            Clouds(home);
        }

        private static void Put(Transform home, string name, Mesh mesh, Material[] mats)
        {
            var go = new GameObject(name);
            go.transform.SetParent(home, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // the walls get their own corners: beds of rock run level, and each bed stands out a little differently
        private static void Cliffs(JungleContext c, Transform home, Vector3[] v, Vector3[] n, List<int> tri)
        {
            var map = new Dictionary<int, int>();
            var p = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>(tri.Count);
            foreach (int i in tri)
            {
                if (!map.TryGetValue(i, out int j))
                {
                    Vector3 at = v[i];
                    var side = new Vector3(n[i].x, 0f, n[i].z).normalized;
                    float shelf = JungleLandHeight.Noise(at.y * 0.42f, (at.x + at.z) * 0.05f) - 0.5f;
                    at += side * (shelf * 3.4f + (JungleLandHeight.Noise(at.x * 0.33f + at.y * 0.2f, at.z * 0.33f) - 0.5f) * 2.2f);
                    map[i] = j = p.Count;
                    p.Add(at);
                    float along = Mathf.Abs(n[i].x) > Mathf.Abs(n[i].z) ? at.z : at.x;
                    uv.Add(new Vector2(along, at.y));
                }
                t.Add(j);
            }
            if (t.Count == 0) return;
            var mesh = new Mesh { name = "JLand cliffs", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(p); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            c.MergedMeshes.Add(mesh);
            Put(home, "Cliffs", mesh, new[] { JungleLandMaterials.Cliff });
        }

        /// <summary>Finds the highest steep drop seen to the north-west and lets water fall down it.</summary>
        private static void Waterfall(JungleContext c, Transform home)
        {
            Vector2 bestDir = Vector2.up; float bestFrom = 0f, bestTo = 0f, best = 0f;
            for (float yaw = -78f; yaw <= -28f; yaw += 3f)
            {
                var dir = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
                for (float r = 100f; r < 230f; r += 4f)
                {
                    float low = JunglePlan.GroundY(dir.x * r, dir.y * r);
                    for (float len = 8f; len <= 36f; len += 4f)
                    {
                        float high = JunglePlan.GroundY(dir.x * (r + len), dir.y * (r + len));
                        float score = (high - low) - len * 0.55f;
                        if (score > best && low > 8f) { best = score; bestDir = dir; bestFrom = r; bestTo = r + len; }
                    }
                }
            }
            if (best <= 0f) return;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            const int Down = 30, Across = 6;
            var side = new Vector2(bestDir.y, -bestDir.x);
            float fallen = 0f, lastY = 0f;
            for (int i = 0; i <= Down; i++)
            {
                float d = i / (float)Down, r = Mathf.Lerp(bestTo, bestFrom - 3f, d);
                float w = Mathf.Lerp(0.7f, 2.6f, d);
                float y0 = JunglePlan.GroundY(bestDir.x * r, bestDir.y * r);
                // falling water stands off the wall
                float y = y0 + 2.4f;
                if (i > 0) fallen += Mathf.Abs(y - lastY);
                lastY = y;
                for (int j = 0; j <= Across; j++)
                {
                    float u = j / (float)Across;
                    Vector2 q = bestDir * (r - 2.6f) + side * ((u - 0.5f) * w + (JungleLandHeight.Noise(d * 7f, 0.3f) - 0.5f) * 1.6f);
                    v.Add(new Vector3(q.x, y + (u - 0.5f) * (u - 0.5f) * -1.5f, q.y));
                    uv.Add(new Vector2(u * 1.3f, fallen * 0.045f));
                }
                if (i == 0) continue;
                for (int j = 0; j < Across; j++)
                {
                    int o = i * (Across + 1) + j, a = o - Across - 1;
                    t.Add(a); t.Add(o); t.Add(a + 1);
                    t.Add(a + 1); t.Add(o); t.Add(o + 1);
                    t.Add(a); t.Add(a + 1); t.Add(o);
                    t.Add(a + 1); t.Add(o + 1); t.Add(o);
                }
            }
            JungleLandGround.Flat(c, home, "Far_Waterfall", v, null, uv, t, JungleLandMaterials.Foam);
            Vector2 foot = bestDir * (bestFrom - 8f);
            Cloud(home, "FallSpray", new Vector3(foot.x, JunglePlan.GroundY(foot.x, foot.y) + 5f, foot.y), new Vector3(30f, 16f, 30f), 24f, new Color(0.9f, 0.92f, 0.9f));
            Debug.Log($"[LR2] JUNGLE land: waterfall at {foot.x:F0},{foot.y:F0}, drop score {best:F0}");
        }

        private static void Clouds(Transform home)
        {
            var white = new Color(0.86f, 0.87f, 0.84f);
            // yaw, distance from the middle, height, width, metres to fade into
            float[,] at =
            {
                { -60f, 112f, 16f, 70f, 46f }, { -12f, 132f, 26f, 90f, 55f }, { 38f, 108f, 14f, 64f, 50f }, { 84f, 146f, 30f, 96f, 60f },
                { 140f, 118f, 17f, 74f, 52f }, { 196f, 135f, 24f, 84f, 58f }, { 252f, 105f, 15f, 60f, 48f },
            };
            for (int i = 0; i < at.GetLength(0); i++)
            {
                float yaw = at[i, 0] * Mathf.Deg2Rad;
                var p = new Vector3(Mathf.Sin(yaw) * at[i, 1], at[i, 2], Mathf.Cos(yaw) * at[i, 1]);
                Cloud(home, "LowCloud_" + i, p, new Vector3(at[i, 3], 11f, at[i, 3] * 0.55f), at[i, 4], white, Quaternion.Euler(0f, at[i, 0], 0f));
            }
        }

        private static void Cloud(Transform home, string name, Vector3 centre, Vector3 size, float path, Color colour, Quaternion? turn = null)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(home, false);
            go.transform.SetPositionAndRotation(centre, turn ?? Quaternion.identity);
            var fog = go.AddComponent<LocalVolumetricFog>();
            fog.parameters = new LocalVolumetricFogArtistParameters(colour, path, 0f)
            {
                size = size, positiveFade = new Vector3(0.45f, 0.45f, 0.45f), negativeFade = new Vector3(0.45f, 0.3f, 0.45f),
                distanceFadeStart = 400f, distanceFadeEnd = 460f,
                blendingMode = LocalVolumetricFogBlendingMode.Additive, falloffMode = LocalVolumetricFogFalloffMode.Exponential
            };
            go.SetActive(true);
        }
    }
}
