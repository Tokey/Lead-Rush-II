using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// Torn cloth: a fine sagging sheet cut along the outline of irregular holes (no square gaps), with worn edges and threads that
    /// hang over the rims. The town's random stream is drawn from exactly as often as by the plain sheet before, so nothing moves.
    /// </summary>
    internal static class DesertCloth
    {
        private struct Tear { public Vector2 at; public float r, stretch, turn, phase; }

        public sealed class Sheet
        {
            public Vector3[] v;
            public Vector2[] uv;
            public int[] t;

            public Mesh ToMesh()
            {
                var mesh = new Mesh { name = "town cloth" };
                mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
                mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                return mesh;
            }

            /// <summary>The same normals without a mesh, for another thread.</summary>
            public Vector3[] Normals()
            {
                var n = new Vector3[v.Length];
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    var face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    n[t[i]] += face; n[t[i + 1]] += face; n[t[i + 2]] += face;
                }
                for (int i = 0; i < n.Length; i++) n[i] = n[i].sqrMagnitude > 1e-16f ? n[i] / n[i].magnitude : Vector3.up;
                return n;
            }
        }

        public static Sheet Make(System.Random town, float w, float d, float sag, float tear)
        {
            float R() => (float)town.NextDouble();
            float ph = R() * 6f;
            var drawn = new float[15 + 14 * 8];
            for (int i = 0; i < drawn.Length; i++) drawn[i] = R();
            var rng = new System.Random((int)(ph * 100000f) + 17);
            float Q(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            var tears = new List<Tear>();
            for (int z = 0; z < 8; z++)
                for (int x = 0; x < 14; x++)
                {
                    bool edge = z == 0 || x == 0 || x == 13;
                    if (drawn[15 + z * 14 + x] >= tear * (edge ? 2.2f : 0.55f)) continue;
                    var at = new Vector2(((x + Q(0.1f, 0.9f)) / 14f - 0.5f) * w, ((z + Q(0.1f, 0.9f)) / 8f - 0.5f) * d);
                    // at an edge the tear runs in from it
                    if (x == 0) at.x = -w * 0.5f; else if (x == 13) at.x = w * 0.5f;
                    if (z == 0) at.y = -d * 0.5f;
                    tears.Add(new Tear { at = at, r = Q(0.07f, 0.2f) * (edge ? 1.3f : 1f), stretch = Q(1.1f, 2.4f), turn = Q(-0.8f, 0.8f), phase = Q(0f, 60f) });
                }

            int nx = Mathf.Clamp(Mathf.RoundToInt(w / 0.13f), 18, 56), nz = Mathf.Clamp(Mathf.RoundToInt(d / 0.13f), 10, 30);

            Vector3 Point(Vector2 p)
            {
                float fx = p.x / w + 0.5f, fz = p.y / d + 0.5f;
                float y = -Mathf.Sin(fx * Mathf.PI) * sag - Mathf.Sin(fz * Mathf.PI) * sag * 0.4f + Mathf.Sin(fx * 21f + ph) * 0.025f * Mathf.Sin(fz * Mathf.PI)
                    + (Mathf.PerlinNoise(p.x * 2.3f + ph, p.y * 2.9f) - 0.5f) * 0.05f;
                return new Vector3(p.x, y, p.y);
            }

            // above zero: cloth
            float Field(Vector2 p)
            {
                float fuzz = (Mathf.PerlinNoise(p.x * 11f + ph, p.y * 11f) - 0.5f) * 0.12f + (Mathf.PerlinNoise(p.x * 31f, p.y * 31f + ph) - 0.5f) * 0.07f;
                float f = 1f;
                // the free edges are worn: scallops on the front, a little on the sides
                float front = p.y + d * 0.5f - 0.02f - 0.17f * Mathf.PerlinNoise(p.x * 3.1f + ph, 0.7f) * Mathf.PerlinNoise(p.x * 0.9f, ph);
                float side = w * 0.5f - Mathf.Abs(p.x) - 0.07f * Mathf.PerlinNoise(p.y * 4.3f, ph + Mathf.Sign(p.x));
                f = Mathf.Min(f, Mathf.Min(front, side) + fuzz * 0.4f);
                foreach (var t in tears)
                {
                    Vector2 q = p - t.at;
                    float cs = Mathf.Cos(t.turn), sn = Mathf.Sin(t.turn);
                    var u = new Vector2(q.x * cs + q.y * sn, (q.y * cs - q.x * sn) / t.stretch);
                    float len = u.magnitude;
                    if (len > t.r * 2.2f) continue;
                    float a = Mathf.Atan2(u.y, u.x);
                    float rim = t.r * (0.55f + 0.9f * Mathf.PerlinNoise(Mathf.Cos(a) * 1.7f + t.phase, Mathf.Sin(a) * 1.7f));
                    f = Mathf.Min(f, len - rim + fuzz);
                }
                return f;
            }

            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            var index = new Dictionary<Vector2, int>();
            int Add(Vector2 p)
            {
                if (index.TryGetValue(p, out int i)) return i;
                v.Add(Point(p)); uv.Add(new Vector2(0.06f + (p.x / w + 0.5f) * 0.88f, 0.06f + (p.y / d + 0.5f) * 0.88f));
                return index[p] = v.Count - 1;
            }

            var grid = new Vector2[nx + 1, nz + 1];
            var val = new float[nx + 1, nz + 1];
            for (int z = 0; z <= nz; z++)
                for (int x = 0; x <= nx; x++)
                {
                    var p = new Vector2(((float)x / nx - 0.5f) * w, ((float)z / nz - 0.5f) * d);
                    grid[x, z] = p; val[x, z] = Field(p);
                }

            var poly = new List<Vector2>(5);
            var cut = new List<Vector2>(2);
            var ps = new Vector2[3]; var fs = new float[3];
            void Clip()
            {
                poly.Clear(); cut.Clear();
                for (int i = 0; i < 3; i++)
                {
                    int j = (i + 1) % 3;
                    if (fs[i] > 0f) poly.Add(ps[i]);
                    if (fs[i] > 0f != fs[j] > 0f)
                    {
                        // the same point from both sides of the edge
                        bool turn = ps[i].x > ps[j].x || ps[i].x == ps[j].x && ps[i].y > ps[j].y;
                        var m = turn ? Vector2.Lerp(ps[j], ps[i], fs[j] / (fs[j] - fs[i])) : Vector2.Lerp(ps[i], ps[j], fs[i] / (fs[i] - fs[j]));
                        poly.Add(m); cut.Add(m);
                    }
                }
                for (int i = 2; i < poly.Count; i++) { tri.Add(Add(poly[0])); tri.Add(Add(poly[i - 1])); tri.Add(Add(poly[i])); }
                // a loose thread or a rag of the weave hanging over the rim
                if (cut.Count == 2 && rng.NextDouble() < 0.5)
                {
                    Vector2 a = cut[0], b = cut[1], mid = (a + b) * 0.5f, n = new Vector2(a.y - b.y, b.x - a.x).normalized;
                    if (Field(mid + n * 0.03f) > 0f) n = -n;
                    float len = Q(0.02f, 0.09f) * (rng.NextDouble() < 0.12 ? 2.2f : 1f);
                    var tip = Point(mid + n * len + new Vector2(Q(-0.02f, 0.02f), Q(-0.02f, 0.02f)));
                    tip.y -= len * Q(0.3f, 1.4f);
                    int i0 = Add(Vector2.Lerp(a, mid, 0.55f)), i1 = Add(Vector2.Lerp(b, mid, 0.55f));
                    int it = v.Count; v.Add(tip); uv.Add(uv[i0]);
                    tri.Add(i0); tri.Add(i1); tri.Add(it);
                }
            }

            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    ps[0] = grid[x, z]; fs[0] = val[x, z]; ps[1] = grid[x, z + 1]; fs[1] = val[x, z + 1]; ps[2] = grid[x + 1, z]; fs[2] = val[x + 1, z];
                    Clip();
                    ps[0] = grid[x + 1, z]; fs[0] = val[x + 1, z]; ps[1] = grid[x, z + 1]; fs[1] = val[x, z + 1]; ps[2] = grid[x + 1, z + 1]; fs[2] = val[x + 1, z + 1];
                    Clip();
                }

            return new Sheet { v = v.ToArray(), uv = uv.ToArray(), t = tri.ToArray() };
        }
    }
}
