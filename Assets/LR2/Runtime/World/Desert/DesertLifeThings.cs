using System.Collections.Generic;
using LR2.World.Detail;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Shapes of the small man-made things and remains. Y is up, the foot at 0.</summary>
    public static class DesertLifeThings
    {
        private static float R(System.Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();

        /// <summary>A turned body: rings of (radius, height) round the up axis, hard edges where a point is given twice.</summary>
        public static void Turned(LifeShape s, Vector2[] profile, int sides, float dent = 0f, System.Random r = null)
        {
            var squash = new float[sides];
            for (int k = 0; k < sides; k++) squash[k] = r == null ? 1f : 1f - (float)r.NextDouble() * dent;
            for (int i = 0; i + 1 < profile.Length; i++)
            {
                Vector2 a = profile[i], b = profile[i + 1];
                if ((a - b).sqrMagnitude < 1e-8f) continue;
                var slope = new Vector2(b.y - a.y, a.x - b.x).normalized;
                int first = s.v.Count;
                for (int k = 0; k <= sides; k++)
                {
                    float an = k / (float)sides * Mathf.PI * 2f, q = squash[k % sides];
                    var o = new Vector3(Mathf.Cos(an), 0f, Mathf.Sin(an));
                    var nn = o * slope.x + Vector3.up * slope.y;
                    s.V(o * (a.x * q) + Vector3.up * a.y, nn, new Vector2(k / (float)sides * 3f, a.y * 2f));
                    s.V(o * (b.x * q) + Vector3.up * b.y, nn, new Vector2(k / (float)sides * 3f, b.y * 2f));
                }
                for (int k = 0; k < sides; k++)
                {
                    int p = first + k * 2;
                    Add(s, p, p + 1, p + 3); Add(s, p, p + 3, p + 2);
                }
            }
        }

        private static void Add(LifeShape s, int a, int b, int c)
        {
            Vector3 f = Vector3.Cross(s.v[b] - s.v[a], s.v[c] - s.v[a]);
            if (f.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(f, s.n[a] + s.n[b] + s.n[c]) < 0f) { s.t.Add(a); s.t.Add(c); s.t.Add(b); }
            else { s.t.Add(a); s.t.Add(b); s.t.Add(c); }
        }

        private static Vector2 P(float radius, float y) => new Vector2(radius, y);

        /// <summary>A spent rifle case, lying on its side along x.</summary>
        public static LifeShape Case()
        {
            var up = new LifeShape();
            Turned(up, new[] { P(0f, 0f), P(0.0062f, 0f), P(0.0062f, 0.004f), P(0.0058f, 0.032f), P(0.0038f, 0.038f), P(0.0038f, 0.045f), P(0f, 0.044f) }, 5);
            return Lay(up, 0.0062f);
        }

        private static LifeShape Lay(LifeShape up, float radius)
        {
            var q = Quaternion.Euler(0f, 0f, -90f);
            for (int i = 0; i < up.v.Count; i++) { up.v[i] = q * up.v[i] + Vector3.up * radius; up.n[i] = q * up.n[i]; }
            return up;
        }

        public static LifeShape Can(System.Random r, bool lying)
        {
            var s = new LifeShape();
            Turned(s, new[] { P(0f, 0.004f), P(0.031f, 0f), P(0.034f, 0.008f), P(0.033f, 0.014f), P(0.033f, 0.05f), P(0.031f, 0.056f), P(0.033f, 0.062f), P(0.033f, 0.105f), P(0.028f, 0.114f), P(0.026f, 0.111f), P(0f, 0.11f) }, 8, 0.28f, r);
            return lying ? Lay(s, 0.028f) : s;
        }

        public static LifeShape Bottle(bool lying, bool broken)
        {
            var s = new LifeShape();
            if (broken) Turned(s, new[] { P(0f, 0.012f), P(0.034f, 0f), P(0.036f, 0.01f), P(0.036f, 0.09f), P(0.033f, 0.11f), P(0.031f, 0.075f), P(0.031f, 0.016f), P(0f, 0.018f) }, 10, 0.1f, new System.Random(3));
            else Turned(s, new[] { P(0f, 0.014f), P(0.03f, 0f), P(0.036f, 0.01f), P(0.036f, 0.15f), P(0.033f, 0.175f), P(0.014f, 0.215f), P(0.012f, 0.262f), P(0.0155f, 0.268f), P(0.0155f, 0.282f), P(0f, 0.282f) }, 11);
            return lying ? Lay(s, 0.036f) : s;
        }

        /// <summary>A torn sheet of paper or a rag: crumpled grid with a ragged rim, seen from both sides.</summary>
        public static LifeShape Sheet(System.Random r, float wide, float deep, float crumple)
        {
            const int N = 4;
            var g = new Vector3[N + 1, N + 1];
            for (int i = 0; i <= N; i++)
                for (int j = 0; j <= N; j++)
                {
                    float x = (i / (float)N - 0.5f) * wide, z = (j / (float)N - 0.5f) * deep;
                    if (i == 0 || i == N) x *= R(r, 0.65f, 1.1f);
                    if (j == 0 || j == N) z *= R(r, 0.65f, 1.1f);
                    g[i, j] = new Vector3(x + R(r, -0.02f, 0.02f) * wide, 0.006f + (float)r.NextDouble() * crumple, z + R(r, -0.02f, 0.02f) * deep);
                }
            var s = new LifeShape();
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    Vector2 U(int a, int b) => new Vector2(a / (float)N, b / (float)N);
                    s.Leaf(g[i, j], g[i + 1, j], g[i + 1, j + 1], U(i, j), U(i + 1, j), U(i + 1, j + 1));
                    s.Leaf(g[i, j], g[i + 1, j + 1], g[i, j + 1], U(i, j), U(i + 1, j + 1), U(i, j + 1));
                }
            return s;
        }

        /// <summary>A mud or clay brick, often with an end knocked off.</summary>
        public static LifeShape Brick(System.Random r, bool half)
        {
            var s = new LifeShape();
            s.Block(new Vector3(0f, 0.04f, 0f), new Vector3(half ? R(r, 0.1f, 0.17f) : 0.26f, 0.085f, 0.125f), Quaternion.identity, half ? 0f : 0.011f, half ? 0.024f : 0.008f, r);
            return s;
        }

        /// <summary>A weathered board with splintered ends, along x.</summary>
        public static LifeShape Plank(System.Random r, float len)
        {
            var s = new LifeShape();
            float w = R(r, 0.11f, 0.17f);
            s.Block(new Vector3(0f, 0.018f, 0f), new Vector3(len, 0.032f, w), Quaternion.identity, 0.006f, 0.008f, r);
            for (int end = -1; end <= 1; end += 2)
                for (int i = 0; i < 3; i++)
                {
                    float z0 = -w * 0.5f + w * i / 3f, z1 = z0 + w / 3f, x = end * len * 0.5f, tip = x + end * R(r, 0.02f, 0.16f);
                    var a = new Vector3(x, 0.03f, z0); var b = new Vector3(x, 0.03f, z1); var c = new Vector3(tip, 0.02f, R(r, z0, z1));
                    s.Tri(a, b, c, Vector3.up); s.Tri(a - Vector3.up * 0.025f, b - Vector3.up * 0.025f, c, Vector3.down);
                    s.Tri(a, a - Vector3.up * 0.025f, c, Vector3.back); s.Tri(b, b - Vector3.up * 0.025f, c, Vector3.forward);
                }
            return s;
        }

        /// <summary>An old tyre lying flat: rounded walls, tread blocks. The rim hole stays open.</summary>
        public static LifeShape Tyre()
        {
            var s = new LifeShape();
            Turned(s, new[] { P(0.23f, 0.06f), P(0.25f, 0.025f), P(0.33f, 0f), P(0.385f, 0.012f), P(0.41f, 0.05f), P(0.41f, 0.17f), P(0.385f, 0.208f), P(0.33f, 0.22f), P(0.25f, 0.195f), P(0.23f, 0.16f), P(0.265f, 0.14f), P(0.265f, 0.08f), P(0.23f, 0.06f) }, 18);
            for (int i = 0; i < 22; i++)
            {
                float a = i / 22f * Mathf.PI * 2f;
                var q = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                for (int row = 0; row < 2; row++)
                    s.Block(q * new Vector3(0.413f, 0.075f + row * 0.072f, (row - 0.5f) * 0.02f), new Vector3(0.018f, 0.06f, 0.065f), q, 0f, 0f, null);
            }
            return s;
        }

        /// <summary>A steel fuel can, standing: rounded body, pressed cross, three handles and the neck.</summary>
        public static LifeShape Jerrycan()
        {
            var s = new LifeShape();
            s.Block(new Vector3(0f, 0.2f, 0f), new Vector3(0.34f, 0.4f, 0.14f), Quaternion.identity, 0.028f, 0f, null);
            for (int side = -1; side <= 1; side += 2)
                for (int d = -1; d <= 1; d += 2)
                    s.Block(new Vector3(0f, 0.19f, side * 0.071f), new Vector3(0.34f, 0.022f, 0.012f), Quaternion.Euler(0f, 0f, d * 43f), 0.004f, 0f, null);
            for (int i = -1; i <= 1; i++)
                s.Tube(new[] { new Vector3(-0.11f, 0.39f, i * 0.035f), new Vector3(-0.09f, 0.45f, i * 0.035f), new Vector3(0.05f, 0.45f, i * 0.035f), new Vector3(0.07f, 0.39f, i * 0.035f) }, new[] { 0.011f, 0.011f, 0.011f, 0.011f }, 6);
            s.Tube(new[] { new Vector3(0.12f, 0.39f, 0f), new Vector3(0.15f, 0.455f, 0f) }, new[] { 0.028f, 0.028f }, 8, true);
            return s;
        }

        /// <summary>A 200 litre drum with its two hoops and rims.</summary>
        public static LifeShape Drum(System.Random r)
        {
            var s = new LifeShape();
            Turned(s, new[] { P(0f, 0.015f), P(0.272f, 0.015f), P(0.292f, 0f), P(0.298f, 0.02f), P(0.286f, 0.035f), P(0.286f, 0.28f), P(0.302f, 0.3f), P(0.286f, 0.32f), P(0.286f, 0.57f), P(0.302f, 0.59f), P(0.286f, 0.61f), P(0.286f, 0.845f), P(0.298f, 0.86f), P(0.292f, 0.885f), P(0.272f, 0.865f), P(0f, 0.868f) }, 22, 0.05f, r);
            return s;
        }

        /// <summary>A filled sack that has slumped: flat below, folds, tied ear at one end.</summary>
        public static LifeShape Sack(System.Random r)
        {
            var s = new LifeShape();
            const int A = 14, B = 9;
            var g = new Vector3[A + 1, B + 1];
            float ph = R(r, 0f, 6f);
            for (int i = 0; i <= A; i++)
                for (int j = 0; j <= B; j++)
                {
                    float u = i / (float)A * 2f - 1f, a = j / (float)B * Mathf.PI * 2f;
                    float round = Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Abs(u), 3.5f)), 0.45f);
                    float c = Mathf.Cos(a), n = Mathf.Sin(a);
                    float fold = 1f + 0.07f * Mathf.Sin(a * 3f + u * 7f + ph) + 0.05f * Mathf.Sin(u * 11f - a * 2f);
                    float z = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.7f) * 0.2f, y = Mathf.Sign(n) * Mathf.Pow(Mathf.Abs(n), 0.8f) * (n > 0f ? 0.17f : 0.06f);
                    g[i, j] = new Vector3(u * 0.34f, 0.06f + y * round * fold, z * round * fold);
                }
            for (int i = 0; i < A; i++)
                for (int j = 0; j < B; j++)
                {
                    Vector3 mid = (g[i, j] + g[i + 1, j + 1]) * 0.5f;
                    s.Quad(g[i, j], g[i + 1, j], g[i + 1, j + 1], g[i, j + 1], mid - new Vector3(mid.x * 0.8f, 0.07f, 0f), 2f);
                }
            s.Tube(new[] { new Vector3(0.32f, 0.07f, 0f), new Vector3(0.39f, 0.09f, 0.02f), new Vector3(0.45f, 0.05f, 0.05f) }, new[] { 0.035f, 0.018f, 0.045f }, 6, true);
            return s;
        }

        /// <summary>The remains of a pack animal: spine, ribs, skull, leg bones.</summary>
        public static LifeShape Skeleton(System.Random r)
        {
            var s = new LifeShape();
            var spine = new List<Vector3>(); var rad = new List<float>();
            for (int i = 0; i <= 16; i++) { spine.Add(new Vector3(i * 0.085f - 0.68f, 0.05f + Mathf.Sin(i * 0.19f) * 0.06f, Mathf.Sin(i * 0.3f) * 0.07f)); rad.Add((i & 1) == 0 ? 0.035f : 0.022f); }
            s.Tube(spine, rad, 6, true);
            for (int i = 4; i <= 11; i++)
                for (int side = -1; side <= 1; side += 2)
                {
                    if (r.Next(5) == 0) continue;
                    Vector3 a = spine[i];
                    float w = 0.3f - Mathf.Abs(i - 7.5f) * 0.028f, h = side < 0 ? 0.28f : 0.14f;
                    s.Tube(new[] { a, a + new Vector3(0.02f, h * 0.8f, side * w * 0.6f), a + new Vector3(0.05f, h, side * w), a + new Vector3(0.09f, h * 0.45f, side * w * 1.35f), a + new Vector3(0.1f, -0.03f, side * w * 1.4f) },
                        new[] { 0.017f, 0.015f, 0.013f, 0.011f, 0.007f }, 5);
                }
            // skull with horns or long nose
            var head = new Vector3(0.95f, 0.07f, 0.12f);
            s.Stone(head, new Vector3(0.12f, 0.085f, 0.09f), 2, 0.18f, r, Quaternion.identity);
            s.Tube(new[] { head, head + new Vector3(0.13f, -0.015f, 0.01f), head + new Vector3(0.27f, -0.045f, 0.02f) }, new[] { 0.065f, 0.038f, 0.022f }, 7, true);
            for (int side = -1; side <= 1; side += 2)
                s.Tube(new[] { head + new Vector3(-0.04f, 0.05f, side * 0.06f), head + new Vector3(-0.09f, 0.14f, side * 0.14f), head + new Vector3(-0.02f, 0.21f, side * 0.2f) }, new[] { 0.024f, 0.016f, 0.004f }, 5);
            for (int i = 0; i < 5; i++)
            {
                var a = new Vector3(R(r, -0.9f, 0.8f), 0.025f, R(r, 0.3f, 0.75f) * (i % 2 == 0 ? 1f : -1f));
                Bone(s, a, a + Quaternion.Euler(0f, R(r, 0f, 360f), 0f) * Vector3.forward * R(r, 0.22f, 0.4f));
            }
            return s;
        }

        public static void Bone(LifeShape s, Vector3 a, Vector3 b)
        {
            Vector3 d = (b - a).normalized;
            s.Tube(new[] { a - d * 0.025f, a, a + d * 0.05f, b - d * 0.05f, b, b + d * 0.025f }, new[] { 0.018f, 0.032f, 0.017f, 0.015f, 0.03f, 0.014f }, 6, true);
        }

        /// <summary>A crate of the game's detailed kind (the drawing of the detail family), split by wood and iron.</summary>
        public static void Crate(Vector3 size, int make, int seed, LifeShape wood, LifeShape metal)
        {
            var host = new DetailHost { Name = "desert crate", Path = "Desert/Crate", Kind = HostKind.Crate, Size = size, Seed = seed, ToWorld = Matrix4x4.identity, Materials = new[] { "a", "b", "c" } };
            var sink = new DetailSink();
            var family = new DetailCrates();
            sink.Start(host, "crates", DetailLod.Cell);
            family.DrawMake(host, sink, make);
            sink.End();
            foreach (var piece in sink.Pieces)
                foreach (var part in piece.Parts)
                {
                    var to = part.Mat == DetailMat.Rust || part.Mat == DetailMat.DarkMetal || part.Mat == DetailMat.Paint ? metal : wood;
                    var index = part.Index[0];
                    int first = to.v.Count;
                    for (int i = 0; i < part.P.Count; i++) { to.v.Add(part.P[i] + Vector3.up * (size.y * 0.5f)); to.n.Add(part.N[i]); to.uv.Add(part.Uv[i]); }
                    for (int i = 0; i < index.Count; i++) to.t.Add(first + index[i]);
                }
        }
    }
}
