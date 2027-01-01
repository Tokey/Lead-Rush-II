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
    /// sizes of mesh each and a cap of dust for the two largest. A test build that has no such asset reads the same file from
    /// StreamingAssets/LR2/Mars; without both, <see cref="Ready"/> is false and the map keeps its old round stones.
    /// </summary>
    public static class MarsStones
    {
        public sealed class Body
        {
            public Vector3[] v;     // the corners once each
            public int[] t;
            public float[] rim;     // a cap of dust: how far each corner lies from its edge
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
                Soften(all[i], cap ? 70f : 36f);
                if (cap) Rim(all[i]);
            });
            s_bodies = all;
        }

        private static void Rim(Body b)
        {
            var once = new HashSet<(int, int)>();
            for (int i = 0; i < b.t.Length; i++)
            {
                int p = b.t[i], q = b.t[i % 3 == 2 ? i - 2 : i + 1];
                if (!once.Remove((q, p))) once.Add((p, q));
            }
            b.rim = new float[b.v.Length];
            for (int i = 0; i < b.rim.Length; i++)
            {
                float best = 1f;
                foreach (var (p, q) in once)
                {
                    Vector3 a = b.v[p], d = b.v[q] - a, r = b.v[i] - a;
                    best = Mathf.Min(best, (r - d * Mathf.Clamp01(Vector3.Dot(r, d) / Mathf.Max(1e-9f, d.sqrMagnitude))).sqrMagnitude);
                }
                b.rim[i] = Mathf.Sqrt(best);
            }
        }

        private static void Soften(Body b, float angle)
        {
            float min = Mathf.Cos(angle * Mathf.Deg2Rad);
            var face = new Vector3[b.t.Length / 3];        // as long as twice the area: large faces count for more
            var unit = new Vector3[face.Length];
            var at = new List<int>[b.v.Length];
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
                Vector3 me = unit[i / 3], sum = Vector3.zero;
                foreach (int f in at[b.t[i]]) if (Vector3.Dot(unit[f], me) >= min) sum += face[f];
                float l = Mathf.Sqrt(sum.sqrMagnitude);
                b.n[i] = l > 1e-9f ? sum / l : me;
            }
        }

        public static Body Get(int level, int kind, bool basalt) => s_bodies[((basalt ? Kinds : 0) + kind % Kinds) * (Levels + 2) + level];
        public static Body Cap(int level, int kind, bool basalt) => s_bodies[((basalt ? Kinds : 0) + kind % Kinds) * (Levels + 2) + Levels + level];

        /// <summary>Puts a body into the builder. <paramref name="under"/>: what lies wholly below this height is never seen and is left out.</summary>
        public static void Put(MarsShape s, MarsMat mat, Body b, Vector3 at, Vector3 scale, Quaternion rot, float under = float.NegativeInfinity)
        {
            var w = new Vector3[b.v.Length];
            for (int i = 0; i < w.Length; i++) w[i] = at + rot * Vector3.Scale(b.v[i], scale);
            var inv = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            for (int i = 0; i < b.t.Length; i += 3)
            {
                Vector3 p = w[b.t[i]], q = w[b.t[i + 1]], r = w[b.t[i + 2]];
                if (p.y < under && q.y < under && r.y < under) continue;
                if (mat != MarsMat.Dust) { s.Corner3(mat, p, q, r, Turn(b.n[i]), Turn(b.n[i + 1]), Turn(b.n[i + 2])); continue; }
                // the picture of the dust runs along the edge (round the stone) and inward from it: grain by grain it thins out there
                Vector3 m = (b.v[b.t[i]] + b.v[b.t[i + 1]] + b.v[b.t[i + 2]]) / 3f;
                float mid = Mathf.Atan2(m.z, m.x);
                Vector2 Uv(int k)
                {
                    Vector3 o = b.v[k];
                    float turn = Mathf.Repeat(Mathf.Atan2(o.z, o.x) - mid + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
                    return new Vector2((mid + turn) / (2f * Mathf.PI) * 5f, b.rim[k] / 0.9f);
                }
                s.Corner3(mat, p, q, r, Turn(b.n[i]), Turn(b.n[i + 1]), Turn(b.n[i + 2]), Uv(b.t[i]), Uv(b.t[i + 1]), Uv(b.t[i + 2]));
            }
            Vector3 Turn(Vector3 n) { n = Vector3.Scale(n, inv); return rot * (n / Mathf.Sqrt(Mathf.Max(1e-12f, n.sqrMagnitude))); }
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

        /// <summary>Sand blown against the foot of a boulder: it follows the outline, lies higher on one side and runs out on the ground.</summary>
        public static void Skirt(MarsShape into, Body b, Vector3 at, Vector3 scale, Quaternion rot, Vector3 ground, float radius, System.Random rng)
        {
            const int n = 44;
            float R() => (float)rng.NextDouble();
            var reach = new float[n];
            foreach (var v in b.v)
            {
                Vector3 p = at + rot * Vector3.Scale(v, scale);
                float over = p.y - MarsPlan.GroundY(p.x, p.z);
                if (over < -0.12f || over > 0.32f) continue;
                float dx = p.x - ground.x, dz = p.z - ground.z;
                int k = (int)((Mathf.Atan2(dz, dx) / (2f * Mathf.PI) + 1f) * n) % n;
                reach[k] = Mathf.Max(reach[k], Mathf.Sqrt(dx * dx + dz * dz));
            }
            for (int pass = 0; pass < n; pass++)        // empty directions take their neighbours'
            {
                bool open = false;
                for (int k = 0; k < n; k++)
                    if (reach[k] <= 0f) { open = true; reach[k] = -Mathf.Max(Mathf.Abs(reach[(k + 1) % n]), Mathf.Abs(reach[(k + n - 1) % n])); }
                for (int k = 0; k < n; k++) if (reach[k] < 0f) reach[k] = -reach[k];
                if (!open) break;
            }
            float lee = R() * 6.283f, shift = R() * 50f;
            var s = new MarsShape();
            var ring = new Vector3[4, n];
            for (int k = 0; k < n; k++)
            {
                float a = (k + 0.5f) / n * 2f * Mathf.PI, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                float rough = MarsRocks.Noise3(new Vector3(cos * 1.9f + shift, sin * 1.9f, shift)), fine = MarsRocks.Noise3(new Vector3(cos * 6f, shift, sin * 6f));
                float behind = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(a - lee)), 2f);
                float foot = (reach[(k + n - 1) % n] + reach[k] * 2f + reach[(k + 1) % n]) * 0.25f;
                float high = Mathf.Max(0.015f, 0.075f + rough * 0.16f + fine * 0.05f + behind * 0.13f) * Mathf.Clamp(radius, 0.7f, 1.3f);
                float wide = (0.34f + rough * 0.35f + behind * 0.75f) * radius;
                for (int j = 0; j < 4; j++)
                {
                    float d = foot + (j == 0 ? -0.16f : j == 1 ? 0.03f : j == 2 ? wide * 0.4f : Mathf.Max(0.16f, wide));
                    float h = j == 0 ? high * 1.15f : j == 1 ? high * 0.8f : j == 2 ? high * (0.3f + fine * 0.25f) : -0.02f;
                    float x = ground.x + cos * d, z = ground.z + sin * d;
                    ring[j, k] = new Vector3(x, MarsPlan.GroundY(x, z) + h, z);
                }
            }
            for (int k = 0; k < n; k++)
                for (int j = 0; j < 3; j++)
                {
                    int m = (k + 1) % n;
                    s.Tri(MarsMat.Regolith, ring[j, k], ring[j, m], ring[j + 1, m], Vector3.up);
                    s.Tri(MarsMat.Regolith, ring[j, k], ring[j + 1, m], ring[j + 1, k], Vector3.up);
                }
            s.Smooth(75f);
            s.MoveTo(into);
        }
    }
}
