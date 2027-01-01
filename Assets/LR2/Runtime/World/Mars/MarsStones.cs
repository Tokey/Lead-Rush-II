using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LR2.World.Mars
{
    /// <summary>
    /// The broken stones of Tools/mars/make_rocks.py (Resources/LR2/Mars/rocks.bytes): seven shapes of sandstone and seven of basalt, five
    /// sizes of mesh each and a sheet of dust for the first and the third. A test build that has no such asset reads the same file from
    /// StreamingAssets/LR2/Mars; without both, <see cref="Ready"/> is false and the map keeps its old round stones.
    /// </summary>
    public static class MarsStones
    {
        public sealed class Body
        {
            public Vector3[] v;     // the corners once each
            public int[] t;
            public List<int>[] at;  // the faces at every corner (only of the largest mesh)
            public int cell;        // a sheet of dust: its field on the picture of MarsTex
            public Vector3[] n;     // one for every corner of every triangle: round within a broken side, sharp between two
        }

        public const int Kinds = 7, Levels = 5;
        private static Body[] s_bodies;      // sort, kind, five bodies and two caps
        private static bool s_asked;
        private static readonly List<(MeshCollider hit, Mesh close)> s_settle = new List<(MeshCollider, Mesh)>();

        public static bool Ready { get { if (!s_asked) Load(); return s_bodies != null; } }

        public static void Forget() { s_bodies = null; s_asked = false; s_settle.Clear(); }

        /// <summary>A file of this map: out of the build, or beside it in a test build that was made before the file.</summary>
        public static byte[] File(string name)
        {
            var asset = Resources.Load<TextAsset>("LR2/Mars/" + name);
            if (asset != null)
            {
                var b = asset.bytes;
                if (Application.isPlaying) Resources.UnloadAsset(asset);
                return b;
            }
#if !UNITY_ANDROID || UNITY_EDITOR
            string path = Path.Combine(Application.streamingAssetsPath, "LR2/Mars/" + name + ".bytes");
            if (System.IO.File.Exists(path)) return System.IO.File.ReadAllBytes(path);
#endif
            return null;
        }

        private static void Load()
        {
            s_asked = true;
            var b = File("rocks");
            if (b == null || b.Length < 12 || b[0] != 'L' || b[3] != 'R') { Debug.LogWarning("[LR2] MARS: no rocks.bytes, the old round stones stand in"); return; }
            int count = BitConverter.ToInt32(b, 4), parts = BitConverter.ToInt32(b, 8), o = 12;
            var all = new Body[count * parts];
            for (int i = 0; i < all.Length; i++)
            {
                int nv = BitConverter.ToInt32(b, o), nt = BitConverter.ToInt32(b, o + 4);
                o += 8;
                var body = all[i] = new Body { v = new Vector3[nv], t = new int[nt * 3] };
                for (int k = 0; k < nv; k++, o += 6)
                    body.v[k] = new Vector3(BitConverter.ToInt16(b, o), BitConverter.ToInt16(b, o + 2), BitConverter.ToInt16(b, o + 4)) / 12000f;
                for (int k = 0; k < body.t.Length; k++, o += 2) body.t[k] = BitConverter.ToUInt16(b, o);
            }
            System.Threading.Tasks.Parallel.For(0, all.Length, i =>
            {
                bool cap = i % parts >= Levels;
                Soften(all[i], cap ? 0.5f : 0.906f, cap ? 0.17f : 0.643f);
                all[i].cell = i / parts;
                if (i % parts != 0) all[i].at = null;
            });
            s_bodies = all;
        }

        /// <summary>Faces that turn less than <paramref name="full"/> (a cosine) away count wholly, from there to <paramref name="none"/> less and less:
        /// with one hard limit a single face could fall out of a side and catch the sun alone.</summary>
        private static void Soften(Body b, float full, float none)
        {
            var face = new Vector3[b.t.Length / 3];        // as long as twice the area: large faces count for more
            var unit = new Vector3[face.Length];
            var at = b.at = new List<int>[b.v.Length];
            for (int f = 0; f < face.Length; f++)
            {
                Vector3 p = b.v[b.t[f * 3]], n = Vector3.Cross(b.v[b.t[f * 3 + 1]] - p, b.v[b.t[f * 3 + 2]] - p);
                float l = Mathf.Sqrt(n.sqrMagnitude);
                face[f] = n;
                unit[f] = l > 1e-9f ? n / l : Vector3.up;
                for (int k = 0; k < 3; k++) (at[b.t[f * 3 + k]] ??= new List<int>(8)).Add(f);
            }
            b.n = new Vector3[b.t.Length];
            for (int i = 0; i < b.t.Length; i++)
            {
                int o = i / 3 * 3;
                Vector3 me = unit[i / 3], sum = Vector3.zero, p = b.v[b.t[o]], q = b.v[b.t[o + 1]], r = b.v[b.t[o + 2]];
                // a narrow face between two sides is a worn edge: it is rounded into both, or it stands there as a plank
                float side = Mathf.Sqrt(Mathf.Max((q - p).sqrMagnitude, Mathf.Max((r - q).sqrMagnitude, (p - r).sqrMagnitude))), thin = Mathf.InverseLerp(0.09f, 0.04f, Mathf.Sqrt(face[i / 3].sqrMagnitude) / Mathf.Max(1e-6f, side));
                float from = Mathf.Lerp(full, 0.6f, thin), to = Mathf.Min(none, Mathf.Lerp(none, 0.05f, thin));
                foreach (int f in at[b.t[i]]) sum += face[f] * Mathf.Clamp01((Vector3.Dot(unit[f], me) - to) / (from - to));
                float l = Mathf.Sqrt(sum.sqrMagnitude);
                b.n[i] = l > 1e-9f ? sum / l : me;
            }
        }

        public static Body Get(int level, int kind, bool basalt) => s_bodies[((basalt ? Kinds : 0) + kind % Kinds) * (Levels + 2) + level];
        public static Body Cap(int level, int kind, bool basalt) => s_bodies[((basalt ? Kinds : 0) + kind % Kinds) * (Levels + 2) + Levels + level];

        private static readonly Vector3 ToSun = Quaternion.Euler(MarsAtmosphere.SunElev, MarsAtmosphere.SunBearing - 180f, 0f) * Vector3.back;

        /// <summary>Puts a body into the builder. <paramref name="under"/>: what lies wholly below this height is never seen and is left out.</summary>
        public static void Put(MarsShape s, MarsMat mat, Body b, Vector3 at, Vector3 scale, Quaternion rot, float under = float.NegativeInfinity)
        {
            if (mat == MarsMat.Dust && !MarsTex.HasDust) return;
            var w = new Vector3[b.v.Length];
            for (int i = 0; i < w.Length; i++) w[i] = at + rot * Vector3.Scale(b.v[i], scale);
            var inv = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            Vector3[] real = null;
            if (b.at != null)
            {
                real = new Vector3[b.t.Length / 3];
                for (int i = 0; i < real.Length; i++)
                {
                    Vector3 f = Vector3.Cross(w[b.t[i * 3 + 1]] - w[b.t[i * 3]], w[b.t[i * 3 + 2]] - w[b.t[i * 3]]);
                    real[i] = f / Mathf.Sqrt(Mathf.Max(1e-14f, f.sqrMagnitude));
                }
            }
            for (int i = 0; i < b.t.Length; i += 3)
            {
                Vector3 p = w[b.t[i]], q = w[b.t[i + 1]], r = w[b.t[i + 2]];
                if (p.y < under && q.y < under && r.y < under) continue;
                if (mat != MarsMat.Dust)
                {
                    Vector3 f = Vector3.Cross(q - p, r - p);
                    float area = Mathf.Sqrt(f.sqrMagnitude), side = Mathf.Sqrt(Mathf.Max((q - p).sqrMagnitude, Mathf.Max((r - q).sqrMagnitude, (p - r).sqrMagnitude)));
                    Vector3 na = Turn(b.n[i]), nb = Turn(b.n[i + 1]), nc = Turn(b.n[i + 2]);
                    if (area > 1e-9f && area / side > 0.008f) { f /= area; float most = Mathf.Lerp(1.9f, 1.48f, Mathf.InverseLerp(0.02f, 0.06f, area / side)); na = Lean(na, f, most); nb = Lean(nb, f, most); nc = Lean(nc, f, most); }
                    if (real != null) { na = Dusk(na, i, b.t[i]); nb = Dusk(nb, i, b.t[i + 1]); nc = Dusk(nc, i, b.t[i + 2]); }
                    s.Corner3(mat, p, q, r, na, nb, nc);
                    continue;
                }
                Vector3 way = Vector3.Cross(q - p, r - p);
                if (way.y < 0.5f * Mathf.Sqrt(way.sqrMagnitude)) continue;       // steep as it stands here: nothing lies there
                // the picture of the dust lies on from above, in the measure of the stone
                Vector2 Uv(int k) => new Vector2((b.cell % 4 + Mathf.Clamp(b.v[k].x / 1.7f + 0.5f, 0.01f, 0.99f)) / 4f, (b.cell / 4 + Mathf.Clamp(b.v[k].z / 1.7f + 0.5f, 0.01f, 0.99f)) / 4f);
                Vector2 ua = Uv(b.t[i]), ub = Uv(b.t[i + 1]), uc = Uv(b.t[i + 2]);
                Vector3 da = Turn(b.n[i]), db = Turn(b.n[i + 1]), dc = Turn(b.n[i + 2]);
                s.Corner3(mat, p, q, r, da, db, dc, ua, ub, uc);
                // the middle of a patch is sand like that on the ground, with its relief: it swells up through the picture and goes down under it, and
                // into the stone, before the edge, so that no side of a triangle is ever its border
                float ra = Rise(ua), rb = Rise(ub), rc = Rise(uc);
                if (Mathf.Max(ra, Mathf.Max(rb, rc)) > 0f) s.Corner3(MarsMat.Heap, p + da * ra, q + db * rb, r + dc * rc, da, db, dc);
            }
            // The sun of this map stands still. Where a side turns away from it the shadow goes by whole faces; the light of a lit face next to
            // such a one runs out toward it, so that no hard triangle is left of the border.
            Vector3 Dusk(Vector3 n, int i, int corner)
            {
                Vector3 me = real[i / 3];
                float lit = Vector3.Dot(n, ToSun);
                if (lit < 0.05f) return n;
                float dark = 0f;
                foreach (int f in b.at[corner]) if (Vector3.Dot(real[f], me) > 0.35f) dark = Mathf.Max(dark, Mathf.InverseLerp(0.1f, 0f, Vector3.Dot(real[f], ToSun)));
                if (dark <= 0f) return n;
                n -= ToSun * (Mathf.Min(lit - 0.05f, 0.45f) * dark);
                return n / Mathf.Sqrt(n.sqrMagnitude);
            }
            static float Rise(Vector2 uv) => Mathf.Clamp((MarsTex.Deep(uv) - 0.72f) * 0.06f, -0.014f, 0.01f);
            Vector3 Turn(Vector3 n) { n = Vector3.Scale(n, inv); return rot * (n / Mathf.Sqrt(Mathf.Max(1e-12f, n.sqrMagnitude))); }
        }

        /// <summary>The surface picture is laid on from three sides, and the softened direction says from which. Where that is far from the way the
        /// face really looks (narrow ledges, undersides) the picture is drawn out into fibres: there the direction goes back to the face's own.</summary>
        private static Vector3 Lean(Vector3 n, Vector3 f, float most)
        {
            most = Mathf.Max(most, Drawn(f, f) * 1.06f);
            if (Drawn(n, f) < most) return n;
            float lo = 0f, hi = 1f;
            for (int i = 0; i < 5; i++)
            {
                float t = (lo + hi) * 0.5f;
                if (Drawn(Vector3.Lerp(n, f, t), f) < most) hi = t; else lo = t;
            }
            n = Vector3.Lerp(n, f, hi);
            float l = Mathf.Sqrt(n.sqrMagnitude);
            return l > 1e-4f ? n / l : f;
        }

        /// <summary>How many times too long the picture comes out on face <paramref name="f"/> when direction <paramref name="n"/> chooses the side
        /// (the same sum as in the shader). The best a slanting face can have is 1.73.</summary>
        private static float Drawn(Vector3 n, Vector3 f)
        {
            float l = 1f / Mathf.Sqrt(Mathf.Max(1e-12f, n.sqrMagnitude));
            float x = Mathf.Max(0f, Mathf.Abs(n.x) * l - 0.2f), y = Mathf.Max(0f, Mathf.Abs(n.y) * l - 0.2f), z = Mathf.Max(0f, Mathf.Abs(n.z) * l - 0.2f);
            x *= x * x; y *= y * y; z *= z * z;
            return (x / Mathf.Max(0.04f, Mathf.Abs(f.x)) + y / Mathf.Max(0.04f, Mathf.Abs(f.y)) + z / Mathf.Max(0.04f, Mathf.Abs(f.z))) / Mathf.Max(1e-9f, x + y + z);
        }

        /// <summary>The collider that belongs to the shape that is seen. It lies within the old one and takes its place only when the whole
        /// map stands (<see cref="Settle"/>), so that everything that looks for open ground finds what it always found.</summary>
        public static void Fit(MarsContext c, MeshCollider hit, Body b, Vector3 scale, Quaternion rot)
        {
            var mesh = new Mesh { name = "MarsRockHull" };
            var w = new Vector3[b.v.Length];
            for (int i = 0; i < w.Length; i++) w[i] = rot * Vector3.Scale(b.v[i], scale);
            mesh.vertices = w;
            mesh.triangles = b.t;
            c.MergedMeshes.Add(mesh);
            s_settle.Add((hit, mesh));
        }

        public static void Settle(MarsContext c)
        {
            foreach (var (hit, close) in s_settle)
            {
                var old = hit.sharedMesh;
                hit.sharedMesh = close;
                if (old == null) continue;
                c.MergedMeshes.Remove(old);
                if (Application.isPlaying) Object.Destroy(old); else Object.DestroyImmediate(old);
            }
            s_settle.Clear();
        }

        /// <summary>Sand heaped against the foot of a boulder: it begins on the stone itself, as high as a shin, higher on the side away from the
        /// wind, falls as steeply as loose sand does and runs out on the ground. What has broken off lies in it and before it.</summary>
        public static void Skirt(MarsShape into, Body b, Vector3 at, Vector3 scale, Quaternion rot, Vector3 ground, float radius, MarsMat stone, System.Random rng)
        {
            const int n = 64, rows = 6;
            float R() => (float)rng.NextDouble();
            float size = Mathf.Clamp(radius, 0.75f, 1.35f);
            // the part of the stone that the heap can touch, round its own middle
            var near = new List<Vector3>(600);
            for (int i = 0; i < b.t.Length; i += 3)
            {
                Vector3 p = at + rot * Vector3.Scale(b.v[b.t[i]], scale) - ground, q = at + rot * Vector3.Scale(b.v[b.t[i + 1]], scale) - ground, r = at + rot * Vector3.Scale(b.v[b.t[i + 2]], scale) - ground;
                if (Mathf.Min(p.y, Mathf.Min(q.y, r.y)) > 1.1f || Mathf.Max(p.y, Mathf.Max(q.y, r.y)) < -0.7f) continue;
                near.Add(p); near.Add(q); near.Add(r);
            }
            // how far out the stone reaches in this direction at this height; less than 0: it is not there
            float Out(float cos, float sin, float y)
            {
                float best = -1f;
                var d = new Vector3(cos, 0f, sin);
                for (int i = 0; i < near.Count; i += 3)
                {
                    Vector3 p = near[i], q = near[i + 1], r = near[i + 2];
                    if ((p.y > y && q.y > y && r.y > y) || (p.y < y && q.y < y && r.y < y)) continue;
                    Vector3 e = q - p, f = r - p, h = Vector3.Cross(d, f);
                    float det = Vector3.Dot(e, h);
                    if (det > -1e-9f && det < 1e-9f) continue;
                    var s0 = new Vector3(-p.x, y - p.y, -p.z);
                    float u = Vector3.Dot(s0, h) / det;
                    if (u < -1e-4f || u > 1.0001f) continue;
                    Vector3 g = Vector3.Cross(s0, e);
                    float v = Vector3.Dot(d, g) / det;
                    if (v < -1e-4f || u + v > 1.0001f) continue;
                    best = Mathf.Max(best, Vector3.Dot(f, g) / det);
                }
                return best;
            }
            float lee = R() * 6.283f, shift = R() * 50f;
            var high = new float[n];
            var touch = new float[n];
            var foot = new float[n];
            for (int k = 0; k < n; k++)
            {
                float a = k / (float)n * 2f * Mathf.PI, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                float rough = MarsRocks.Noise3(new Vector3(cos * 2.1f + shift, sin * 2.1f, shift)), fine = MarsRocks.Noise3(new Vector3(cos * 6f, shift, sin * 6f));
                float behind = Mathf.Max(0f, Mathf.Cos(a - lee));
                high[k] = Mathf.Clamp(0.29f + rough * 0.3f + fine * 0.1f + behind * behind * 0.15f, 0.14f, 0.5f) * size;
                float floor = MarsPlan.GroundY(ground.x + cos * radius * 0.9f, ground.z + sin * radius * 0.9f) - ground.y;
                touch[k] = Out(cos, sin, floor + high[k]);
                foot[k] = Mathf.Max(touch[k], Out(cos, sin, floor + 0.03f));
                if (foot[k] < 0f) foot[k] = radius * 0.6f;
                if (touch[k] < 0f) touch[k] = foot[k];
            }
            var line = new float[n];
            for (int k = 0; k < n; k++) line[k] = Mathf.Max(foot[k], (foot[(k + n - 1) % n] + foot[k] * 2f + foot[(k + 1) % n]) * 0.25f);
            // j: 0 inside the stone, 1 on its surface, then down the slope
            float[] along = { 0f, 0f, 0.22f, 0.5f, 0.78f, 1f }, tall = { 1.12f, 1f, 0.66f, 0.3f, 0.08f, -0.03f };
            var ring = new Vector3[rows, n];
            for (int k = 0; k < n; k++)
            {
                float a = k / (float)n * 2f * Mathf.PI, cos = Mathf.Cos(a), sin = Mathf.Sin(a), wide = high[k] * 2.1f + 0.16f + 0.1f * MarsRocks.Noise3(new Vector3(cos * 3f, sin * 3f, shift + 9f));
                for (int j = 0; j < rows; j++)
                {
                    float d = j == 0 ? touch[k] - 0.14f : j == 1 ? touch[k] + 0.012f : line[k] + wide * along[j];
                    float x = ground.x + cos * d, z = ground.z + sin * d, lump = j > 1 && j < 5 ? MarsRocks.Noise3(new Vector3(x * 5f, shift, z * 5f)) * 0.035f : 0f;
                    ring[j, k] = new Vector3(x, MarsPlan.GroundY(x, z) + (j == rows - 1 ? -0.03f : high[k] * tall[j] + lump * (1f - along[j])), z);
                }
            }
            var s = new MarsShape();
            for (int k = 0; k < n; k++)
                for (int j = 0; j < rows - 1; j++)
                {
                    int m = (k + 1) % n;
                    s.Tri(MarsMat.Heap, ring[j, k], ring[j, m], ring[j + 1, m], Vector3.up);
                    s.Tri(MarsMat.Heap, ring[j, k], ring[j + 1, m], ring[j + 1, k], Vector3.up);
                }
            s.Smooth(75f);
            s.MoveTo(into);
            // the chips: many small ones on the slope, close to the stone, a few that rolled on
            for (int i = 0; i < 62; i++)
            {
                float a = R() * n, t = i < 30 ? 0.03f + R() * 0.4f : i < 50 ? R() * 0.95f : 1f + R() * R() * 1.6f, r = (0.022f + Mathf.Pow(R(), 2f) * 0.11f) * (i < 30 ? 0.75f : i % 9 == 0 ? 1.35f : 1f);
                int k = (int)a % n, m = (k + 1) % n;
                float f = a - (int)a;
                Vector3 p;
                if (t < 1f)
                {
                    int j = 1;
                    while (j < rows - 2 && t > along[j + 1]) j++;
                    float g = Mathf.InverseLerp(along[j], along[j + 1], t);
                    p = Vector3.Lerp(Vector3.Lerp(ring[j, k], ring[j, m], f), Vector3.Lerp(ring[j + 1, k], ring[j + 1, m], f), g);
                }
                else
                {
                    p = Vector3.Lerp(ring[1, k], ring[1, m], f) - ground;
                    p = ground + new Vector3(p.x, 0f, p.z) * (1f + (t - 0.7f) * 0.5f / Mathf.Max(0.4f, radius));
                    p.y = MarsPlan.GroundY(p.x, p.z);
                }
                p.y += r * 0.22f;
                MarsRocks.Add(into, r > 0.085f ? 1 : 0, rng.Next(Kinds), p, new Vector3(r * (0.8f + R() * 0.7f), r * 0.75f, r), Quaternion.Euler(rng.Next(50) - 25, rng.Next(360), rng.Next(50) - 25), i % 3 != 1 ? stone : stone == MarsMat.RockRust ? MarsMat.Basalt : MarsMat.RockRust, false, true);      // the wind and the shells bring others
            }
        }
    }
}
