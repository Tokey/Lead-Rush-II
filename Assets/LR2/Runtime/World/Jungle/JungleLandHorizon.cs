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

        private sealed class Land
        {
            public Vector3[] v; public Vector2[] uv; public List<int> forest, near;
            public List<Vector3> cliffs; public List<Vector2> cliffUv; public List<int> cliffTri;
        }

        private static System.Threading.Tasks.Task<Land> s_work;

        /// <summary>Starts the arithmetic of the hills and walls (no engine objects) beside the building of the field.</summary>
        public static void Begin() => s_work = System.Threading.Tasks.Task.Run(Shape);

        private static Land Shape()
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
            System.Threading.Tasks.Parallel.For(0, S + 1, i =>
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
            });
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
                // what stands up is rock, near the field too: the floor's and the crowns' pictures lie flat and would smear down it
                var list = far > 7f && n.y < (far > 24f ? 0.55f : 0.68f) + (JungleLandHeight.Noise(m.x * 0.11f, m.z * 0.11f) - 0.5f) * 0.3f ? stone : far < 15f ? near : forest;
                list.Add(a); list.Add(b); list.Add(d);
            }

            var joined = new bool[v.Length];
            foreach (int i in forest) joined[i] = true;
            foreach (int i in near) joined[i] = true;
            var land = new Land { v = v, uv = uv, forest = forest, near = near };
            Cliffs(land, v, stone, joined);
            return land;
        }

        public static void Build(JungleContext c, Transform home)
        {
            if (s_work == null) Begin();
            var land = s_work.Result;
            s_work = null;
            var mesh = new Mesh { name = "JLand hills", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = land.v; mesh.uv = land.uv;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(land.forest, 0);
            mesh.SetTriangles(land.near, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            c.MergedMeshes.Add(mesh);
            Put(home, "Hills", mesh, new[] { JungleLandMaterials.Canopy, JungleLandMaterials.Floor });
            if (land.cliffTri != null)
            {
                var wall = new Mesh { name = "JLand cliffs", indexFormat = IndexFormat.UInt32 };
                wall.SetVertices(land.cliffs); wall.SetUVs(0, land.cliffUv); wall.SetTriangles(land.cliffTri, 0);
                wall.RecalculateNormals(); wall.RecalculateTangents(); wall.RecalculateBounds();
                c.MergedMeshes.Add(wall);
                Put(home, "Cliffs", wall, new[] { JungleLandMaterials.Cliff });
            }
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

        // the walls get their own corners, cut finer and roughened in beds; where they meet the forest nothing moves
        private static void Cliffs(Land land, Vector3[] v, List<int> tri, bool[] joined)
        {
            var map = new Dictionary<int, int>();
            var p = new List<Vector3>();
            var n = new List<Vector3>();
            var held = new List<bool>();
            var t = new List<int>(tri.Count);
            foreach (int i in tri)
            {
                if (!map.TryGetValue(i, out int j)) { map[i] = j = p.Count; p.Add(v[i]); n.Add(Vector3.zero); held.Add(joined[i]); }
                t.Add(j);
            }
            if (t.Count == 0) return;
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 face = Vector3.Cross(p[t[i + 1]] - p[t[i]], p[t[i + 2]] - p[t[i]]);
                n[t[i]] += face; n[t[i + 1]] += face; n[t[i + 2]] += face;
            }
            for (int i = 0; i < p.Count; i++)
            {
                n[i] = n[i].normalized;
                if (held[i]) continue;
                Vector3 at = p[i];
                var side = new Vector3(n[i].x, 0f, n[i].z).normalized;
                float shelf = JungleLandHeight.Noise(at.y * 0.42f, (at.x + at.z) * 0.05f) - 0.5f;
                p[i] = at + side * (shelf * 3.4f + (JungleLandHeight.Noise(at.x * 0.33f + at.y * 0.2f, at.z * 0.33f) - 0.5f) * 2.2f);
            }
            // two cuts: every edge halved, the new corner pushed in or out (the same from both sides of the edge)
            for (int cut = 0; cut < 2; cut++)
            {
                float amp = cut == 0 ? 1.5f : 0.75f;
                var mid = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
                    if (mid.TryGetValue(key, out int m)) return m;
                    Vector3 at = (p[a] + p[b]) * 0.5f, out_ = (n[a] + n[b]).normalized;
                    bool fixed_ = held[a] && held[b];
                    if (!fixed_)
                        at += out_ * ((JungleLandHeight.Noise(at.x * 0.45f + at.y * 0.9f, at.z * 0.45f - at.y * 0.3f) - 0.5f) * amp
                            + (JungleLandHeight.Noise(at.y * 1.3f, (at.x + at.z) * 0.12f) - 0.5f) * amp * 0.6f);
                    m = p.Count;
                    p.Add(at); n.Add(out_); held.Add(fixed_);
                    return mid[key] = m;
                }
                var next = new List<int>(t.Count * 4);
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], d = t[i + 2], ab = Mid(a, b), bd = Mid(b, d), da = Mid(d, a);
                    next.AddRange(new[] { a, ab, da, b, bd, ab, d, da, bd, ab, bd, da });
                }
                t = next;
            }
            var uv = new List<Vector2>(p.Count);
            foreach (var at in p) uv.Add(new Vector2(at.x + at.z, at.y));
            land.cliffs = p; land.cliffUv = uv; land.cliffTri = t;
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
