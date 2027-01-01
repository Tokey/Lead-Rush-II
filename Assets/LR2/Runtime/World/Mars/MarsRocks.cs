using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>Stones of the map: the broken ones of <see cref="MarsStones"/>. The older round shapes (subdivided icosahedra, cut by random
    /// planes) still give the boulders' colliders while the map is laid out, and stand in where the file is missing.</summary>
    public static class MarsRocks
    {
        private sealed class Stone { public Vector3[] v; public int[] t; }
        private const int Kinds = 7;
        private static readonly Stone[,] s_stones = new Stone[4, Kinds];

        public static float Noise3(Vector3 p)
        {
            float a = Mathf.PerlinNoise(p.x + 13.1f, p.y + 7.7f), b = Mathf.PerlinNoise(p.y + 31.3f, p.z + 2.9f), c = Mathf.PerlinNoise(p.z + 5.2f, p.x + 19.4f);
            return (a + b + c) / 3f * 2f - 1f;
        }

        private static Stone Get(int level, int kind)
        {
            if (s_stones[level, kind] != null) return s_stones[level, kind];
            float g = 1.618034f;
            var v = new List<Vector3>
            {
                new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g),
                new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var t = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            for (int l = 0; l < level; l++)
            {
                var mids = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
                    if (!mids.TryGetValue(key, out int m)) { mids[key] = m = v.Count; v.Add((v[a] + v[b]).normalized); }
                    return m;
                }
                var nt = new List<int>(t.Count * 4);
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                t = nt;
            }
            var rng = new System.Random(911 + kind * 37);
            float R() => (float)rng.NextDouble();
            var cutN = new Vector3[6];
            var cutD = new float[6];
            for (int i = 0; i < cutN.Length; i++)
            {
                cutN[i] = new Vector3(R() * 2f - 1f, R() * 2f - 1f, R() * 2f - 1f).normalized;
                cutD[i] = 0.68f + R() * 0.26f;
            }
            var shift = new Vector3(R(), R(), R()) * 20f;
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i];
                // a worn round body first, then the broken sides
                p *= 1f + Noise3(p * 1.3f + shift) * 0.5f + Noise3(p * 2.9f + shift) * 0.2f;
                for (int k = 0; k < cutN.Length; k++)
                {
                    float over = Vector3.Dot(p, cutN[k]) - cutD[k];
                    if (over > 0f) p -= cutN[k] * (over * 0.85f);
                }
                float split = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(Noise3(p * 2.4f + shift * 2f)) * 4f), 3f);
                p *= 1f + Noise3(p * 6f + shift) * 0.07f - split * 0.09f;
                v[i] = p;
            }
            return s_stones[level, kind] = new Stone { v = v.ToArray(), t = t.ToArray() };
        }

        /// <summary>One stone into the builder. Level 0 = 16 triangles, 1 = 70, 2 = 220, 3 = 700. <paramref name="seated"/>: it lies on the
        /// playing field; its surface is that of the near stones and what is under the ground is left out.</summary>
        public static void Add(MarsShape s, int level, int kind, Vector3 at, Vector3 scale, Quaternion rot, MarsMat mat, bool dust = true, bool seated = false)
        {
            if (MarsStones.Ready)
            {
                kind = Mathf.Abs(kind) % Kinds;
                bool basalt = mat == MarsMat.Basalt;
                float under = float.NegativeInfinity;
                if (seated) { under = MarsPlan.GroundY(at.x, at.z) - 0.04f - Mathf.Max(scale.x, scale.z) * 0.15f; mat = Near(mat); }
                MarsStones.Put(s, mat, MarsStones.Get(MarsStones.Levels - 1 - level, kind, basalt), at, scale, rot, under);
                if (dust && level >= 2) MarsStones.Put(s, seated ? MarsMat.Dust : MarsMat.Regolith, MarsStones.Cap(1, kind, basalt), at, scale, rot);
                return;
            }
            var st = Get(level, Mathf.Abs(kind) % Kinds);
            for (int i = 0; i < st.t.Length; i += 3)
            {
                Vector3 a = at + rot * Vector3.Scale(st.v[st.t[i]], scale);
                Vector3 b = at + rot * Vector3.Scale(st.v[st.t[i + 1]], scale);
                Vector3 c = at + rot * Vector3.Scale(st.v[st.t[i + 2]], scale);
                Vector3 n = Vector3.Cross(b - a, c - a);
                Vector3 mid = (a + b + c) / 3f - at;
                if (Vector3.Dot(n, mid) < 0f) n = -n;
                s.Tri(dust && n.normalized.y > 0.86f ? MarsMat.Regolith : mat, a, b, c, mid);
            }
        }

        /// <summary>The same stone as it is seen from close by: its picture is laid on smaller.</summary>
        private static MarsMat Near(MarsMat m) => m == MarsMat.RockTan ? MarsMat.StoneTan : m == MarsMat.RockRust ? MarsMat.StoneRust : m == MarsMat.Basalt ? MarsMat.StoneBasalt : m;

        /// <summary>A boulder that is cover: its own convex collider, small stones and a little drift at its foot.</summary>
        public static void Boulder(MarsContext c, Transform home, MarsShape s, Vector3 ground, float radius, float height, System.Random rng)
        {
            int kind = rng.Next(Kinds);
            var rot = Quaternion.Euler((float)rng.NextDouble() * 12f - 6f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 12f - 6f);
            var scale = new Vector3(radius, height * 0.72f, radius * (0.75f + (float)rng.NextDouble() * 0.3f));
            Vector3 at = ground + Vector3.up * (height * 0.33f);
            var mat = rng.Next(3) == 0 ? MarsMat.Basalt : rng.Next(2) == 0 ? MarsMat.RockRust : MarsMat.RockTan;
            bool broken = MarsStones.Ready, basalt = mat == MarsMat.Basalt;
            var body = new MarsShape();
            Vector3 old = scale;
            if (broken)
            {
                // as high as the old shape stood: it hides what it always hid
                float was = 0f, now = 0f;
                foreach (var p in Get(1, kind).v) was = Mathf.Max(was, (rot * Vector3.Scale(p, scale)).y);
                foreach (var p in MarsStones.Get(0, kind, basalt).v) now = Mathf.Max(now, (rot * Vector3.Scale(p, scale)).y);
                if (now > 0.01f) scale.y *= Mathf.Clamp(was / now, 1f, 1.3f);
                MarsStones.Put(body, Near(mat), MarsStones.Get(0, kind, basalt), at, scale, rot, ground.y - 0.5f);
                MarsStones.Put(body, MarsMat.Dust, MarsStones.Cap(0, kind, basalt), at, scale, rot);
            }
            else
            {
                Add(body, radius > 0.9f ? 3 : 2, kind, at, scale, rot, mat);
                body.Smooth(radius > 0.9f ? 40f : 50f);
            }
            body.FlushTo(c, 0);

            var st = Get(1, kind);
            var mesh = new Mesh { name = "MarsRockHull" };
            var pts = new Vector3[st.v.Length];
            for (int i = 0; i < pts.Length; i++) pts[i] = rot * Vector3.Scale(st.v[i], old);
            mesh.vertices = pts;
            mesh.triangles = st.t;
            c.MergedMeshes.Add(mesh);
            var go = new GameObject("Boulder");
            go.transform.SetParent(home, false);
            go.transform.position = at;
            go.layer = LR2Layers.Default;
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = true;
            if (broken) MarsStones.Fit(c, mc, MarsStones.Get(2, kind, basalt), scale, rot);
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Concrete;
            // no walking surface on top: bots jumped onto boulders under Mars gravity and stood there with no way on
            var no = go.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
            no.overrideArea = true;
            no.area = 1;

            for (int i = 0; i < 7; i++)
            {
                float ang = (float)rng.NextDouble() * 6.283f, d = radius * (0.85f + (float)rng.NextDouble() * 0.6f);
                float x = ground.x + Mathf.Cos(ang) * d, z = ground.z + Mathf.Sin(ang) * d;
                float r = 0.08f + (float)rng.NextDouble() * 0.2f;
                Add(s, 1, rng.Next(Kinds), new Vector3(x, MarsPlan.GroundY(x, z) + r * 0.2f, z), new Vector3(r, r * 0.7f, r), Quaternion.Euler(0f, ang * 57f, 0f), mat, true, true);
            }
            float yaw = (float)rng.NextDouble() * 360f;
            if (!broken) { MarsScatter.Drift(s, ground, radius * 1.7f, radius * 1.3f, 0.16f + radius * 0.08f, yaw); return; }
            // from here on dice of its own: the map's must fall as they always did
            var own = new System.Random(unchecked(Mathf.RoundToInt(ground.x * 100f) * 7919 + Mathf.RoundToInt(ground.z * 100f) * 104729));
            MarsStones.Skirt(s, MarsStones.Get(1, kind, basalt), at, scale, rot, ground, radius, own);
            // what has broken off lies about the foot, most of it close by
            for (int i = 0; i < 20; i++)
            {
                float ang = (float)own.NextDouble() * 6.283f, far = (float)own.NextDouble(), d = radius * (0.92f + far * far * 0.8f);
                float x = ground.x + Mathf.Cos(ang) * d, z = ground.z + Mathf.Sin(ang) * d, r = 0.022f + Mathf.Pow((float)own.NextDouble(), 3f) * 0.12f;
                Add(s, r > 0.07f ? 1 : 0, own.Next(Kinds), new Vector3(x, MarsPlan.GroundY(x, z) + r * 0.25f + Mathf.Max(0f, 0.09f - far * 0.3f), z),
                    new Vector3(r * (0.8f + (float)own.NextDouble() * 0.7f), r * 0.75f, r), Quaternion.Euler(own.Next(50) - 25, own.Next(360), own.Next(50) - 25), mat, false, true);
            }
        }
    }
}
