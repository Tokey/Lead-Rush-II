using System.Collections.Generic;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>Builds the worn edges, the holographic sight's details and the round sight marks of one mesh.</summary>
    public static partial class LR2GunFinish
    {
        /// <summary>The new geometry: every point is bound as the source point it was made from.</summary>
        private sealed class Lay
        {
            public readonly List<Vector3> p = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<BoneWeight> w = new List<BoneWeight>();
            public readonly List<int>[] tri = new List<int>[Kinds];
            public BoneWeight[] from;

            public int Add(Vector3 pos, Vector3 nor, int like)
            {
                p.Add(pos); n.Add(nor);
                if (from != null) w.Add(from[like]);
                return p.Count - 1;
            }

            /// <summary>A triangle that faces the way <paramref name="face"/> does.</summary>
            public void Tri(int kind, int a, int b, int c, Vector3 face)
            {
                var t = tri[kind] ??= new List<int>();
                if (Vector3.Dot(Vector3.Cross(p[b] - p[a], p[c] - p[a]), face) < 0f) { int h = b; b = c; c = h; }
                t.Add(a); t.Add(b); t.Add(c);
            }

            public void Quad(int kind, int a, int b, int c, int d, Vector3 face) { Tri(kind, a, b, c, face); Tri(kind, a, c, d, face); }
        }

        private struct Side { public int a, b, c; public Vector3 n; }

        private static float Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        private static float NoiseAt(Vector3 v)
        {
            Vector3Int i = Vector3Int.FloorToInt(v);
            Vector3 f = v - i;
            f = new Vector3(f.x * f.x * (3 - 2 * f.x), f.y * f.y * (3 - 2 * f.y), f.z * f.z * (3 - 2 * f.z));
            float At(int x, int y, int z) => Hash(i.x + x, i.y + y, i.z + z);
            return Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(At(0, 0, 0), At(1, 0, 0), f.x), Mathf.Lerp(At(0, 1, 0), At(1, 1, 0), f.x), f.y),
                              Mathf.Lerp(Mathf.Lerp(At(0, 0, 1), At(1, 0, 1), f.x), Mathf.Lerp(At(0, 1, 1), At(1, 1, 1), f.x), f.y), f.z);
        }

        private static Mesh Build(Transform gun, Renderer source, Mesh mesh, out int[] kinds)
        {
            Vector3[] p = mesh.vertices, n = mesh.normals;
            var lay = new Lay();
            var skinned = source as SkinnedMeshRenderer;
            var weights = skinned != null ? mesh.boneWeights : null;
            if (weights != null && weights.Length == p.Length) lay.from = weights;
            // every point in gun space: z to the muzzle, y up
            var g = new Vector3[p.Length];
            var toGun = new Matrix4x4[p.Length];
            var boneMatrix = new Dictionary<int, Matrix4x4>();
            for (int i = 0; i < p.Length; i++)
            {
                int bone = lay.from != null ? lay.from[i].boneIndex0 : 0;
                if (!boneMatrix.TryGetValue(bone, out var m)) boneMatrix[bone] = m = ToGun(gun, source, mesh, weights, i);
                toGun[i] = m;
                g[i] = m.MultiplyPoint3x4(p[i]);
            }
            float mm = 0.001f / Mathf.Max(toGun[0].MultiplyVector(Vector3.right).magnitude, 1e-6f);    // one millimetre in mesh units

            var mats = source.sharedMaterials;
            bool holo = mesh.name.StartsWith("EXPS2");
            bool body = skinned != null;
            bool can = mesh.name.ToLowerInvariant().Contains("suppress");
            var centre = new Bounds(g[0], Vector3.zero);
            foreach (var v in g) centre.Encapsulate(v);

            var ids = new Dictionary<Vector3Int, int>();
            var vid = new int[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                var key = Vector3Int.RoundToInt(p[i] / (0.02f * mm));
                if (!ids.TryGetValue(key, out int v)) ids[key] = v = ids.Count;
                vid[i] = v;
            }
            var edges = new Dictionary<long, (Side first, Side second, int count)>();
            var inner = new List<Side>();
            var sights = new List<int>();
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                string name = sub < mats.Length && mats[sub] != null ? mats[sub].name : "";
                var tri = mesh.GetTriangles(sub);
                if (name == "sights") { sights.AddRange(tri); continue; }
                if (!name.StartsWith("M_Surf_")) continue;
                for (int i = 0; i + 2 < tri.Length; i += 3)
                {
                    int a = tri[i], b = tri[i + 1], c = tri[i + 2];
                    // in millimetres: Unity gives no direction for a vector shorter than a hundred-thousandth, and a black pixel after it
                    Vector3 face = Vector3.Cross((p[b] - p[a]) / mm, (p[c] - p[a]) / mm);
                    if (face.sqrMagnitude < 1e-4f) continue;
                    face.Normalize();
                    if (n.Length == p.Length && Vector3.Dot(face, n[a] + n[b] + n[c]) < 0f) face = -face;
                    if (holo && Inner(g[a], g[b], g[c], toGun[a].MultiplyVector(face).normalized, centre.center))
                    {
                        inner.Add(new Side { a = a, b = b, c = c, n = face });
                        continue;
                    }
                    for (int e = 0; e < 3; e++)
                    {
                        int u = e == 0 ? a : e == 1 ? b : c, v = e == 0 ? b : e == 1 ? c : a, o = e == 0 ? c : e == 1 ? a : b;
                        long key = vid[u] < vid[v] ? ((long)vid[u] << 32) | (uint)vid[v] : ((long)vid[v] << 32) | (uint)vid[u];
                        var side = new Side { a = u, b = v, c = o, n = face };
                        if (!edges.TryGetValue(key, out var had)) edges[key] = (side, default, 1);
                        else edges[key] = (had.first, side, had.count + 1);
                    }
                }
            }

            foreach (var e in edges.Values)
            {
                if (e.count != 2) continue;
                Side s = e.first, t = e.second;
                if (Vector3.Dot(s.n, t.n) > 0.78f) continue;
                bool outer = Vector3.Dot(s.n, p[t.c] - p[s.a]) < 0f;
                if (!outer) { if (holo) DustLine(lay, p, s, t, g, mm); continue; }
                Vector3 at = (g[s.a] + g[s.b]) * 0.5f;
                // the body: the metal at the top of the gun, which is what one sees; grips, magazines and stocks are not metal
                if (body && (at.y < -0.012f || at.z < -0.19f)) continue;
                Wear(lay, p, g, s, mm, can ? 0.5f : holo ? 1.25f : 1f);
                Wear(lay, p, g, t, mm, can ? 0.5f : holo ? 1.25f : 1f);
            }
            if (holo) Holo(lay, p, inner, toGun[0], centre.center, mm);
            if (sights.Count > 0) Dots(lay, p, n, sights, vid, mm);

            var made = new Mesh { name = mesh.name + " (wear)", hideFlags = HideFlags.HideAndDontSave };
            var used = new List<int>();
            for (int k = 0; k < Kinds; k++) if (lay.tri[k] != null) used.Add(k);
            kinds = used.ToArray();
            if (used.Count == 0) { Object.Destroy(made); return null; }
            if (lay.p.Count > 65000) made.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            made.SetVertices(lay.p); made.SetNormals(lay.n);
            // the gun's shader reads a tangent even with no normal map: without one the pixels come out as not-a-number
            var tangents = new Vector4[lay.p.Count];
            for (int i = 0; i < tangents.Length; i++)
            {
                Vector3 nor = lay.n[i], t = Vector3.Cross(nor, Mathf.Abs(nor.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                tangents[i] = new Vector4(t.x, t.y, t.z, 1f);
            }
            made.tangents = tangents;
            made.uv = new Vector2[lay.p.Count];
            if (skinned != null && lay.from != null) { made.boneWeights = lay.w.ToArray(); made.bindposes = mesh.bindposes; }
            made.subMeshCount = used.Count;
            for (int i = 0; i < used.Count; i++) made.SetTriangles(lay.tri[used[i]], i);
            made.RecalculateBounds();
            return made;
        }

        /// <summary>A ragged strip of bare metal on one face along its edge: patchy, wider where it was rubbed more.</summary>
        private static void Wear(Lay lay, Vector3[] p, Vector3[] g, Side s, float mm, float share)
        {
            Vector3 a = p[s.a], b = p[s.b], along = b - a;
            float length = along.magnitude;
            if (length < 1.2f * mm) return;
            along /= length;
            Vector3 into = p[s.c] - a;
            into -= along * Vector3.Dot(into, along);
            float room = into.magnitude;
            if (room < 0.3f * mm) return;
            into /= room;
            // never more than about a third of a face, so a narrow rail tooth keeps its coat in the middle
            float most = Mathf.Min(0.85f * mm * share, room * 0.35f);
            int steps = Mathf.Clamp(Mathf.CeilToInt(length / (1.6f * mm)), 1, 40);
            int lastA = -1, lastB = -1; float lastW = 0f;
            Vector3 lift = s.n * (0.035f * mm);
            for (int i = 0; i <= steps; i++)
            {
                float u = (float)i / steps;
                Vector3 at = a + along * (length * u), where = Vector3.Lerp(g[s.a], g[s.b], u);
                float wide = Mathf.Clamp01((NoiseAt(where / 0.022f) - 0.36f) * 3.2f);
                float w = most * wide * Mathf.Clamp01((NoiseAt(where / 0.0028f) - 0.22f) * 1.9f);
                // the strip begins and ends in a point at the corner
                if (i == 0 || i == steps) w *= 0.45f;
                int i0 = lay.Add(at + lift, s.n, s.a), i1 = lay.Add(at + into * w + lift, s.n, s.a);
                if (lastA >= 0 && (w > 0.03f * mm || lastW > 0.03f * mm)) lay.Quad(Worn, lastA, i0, i1, lastB, s.n);
                lastA = i0; lastB = i1; lastW = w;
            }
        }

        /// <summary>Dust that stays in an inside corner: a thin pale line, broken.</summary>
        private static void DustLine(Lay lay, Vector3[] p, Side s, Side t, Vector3[] g, float mm)
        {
            foreach (var side in new[] { s, t })
            {
                Vector3 a = p[side.a], b = p[side.b], along = (b - a).normalized, into = p[side.c] - a;
                into -= along * Vector3.Dot(into, along);
                float room = into.magnitude, length = (b - a).magnitude;
                if (room < 0.5f * mm || length < 2f * mm) continue;
                into /= room;
                int steps = Mathf.Clamp(Mathf.CeilToInt(length / (1.5f * mm)), 1, 30), lastA = -1, lastB = -1;
                Vector3 lift = side.n * (0.03f * mm);
                for (int i = 0; i <= steps; i++)
                {
                    float u = (float)i / steps;
                    Vector3 where = Vector3.Lerp(g[side.a], g[side.b], u);
                    float w = Mathf.Min(0.5f * mm, room * 0.25f) * Mathf.Clamp01((NoiseAt(where / 0.006f + Vector3.one * 7.3f) - 0.45f) * 2.6f) * NoiseAt(where / 0.0011f);
                    Vector3 at = a + along * (length * u) + lift;
                    int i0 = lay.Add(at, side.n, side.a), i1 = lay.Add(at + into * w, side.n, side.a);
                    if (lastA >= 0 && w > 0.02f * mm) lay.Quad(Dust, lastA, i0, i1, lastB, side.n);
                    lastA = i0; lastB = i1;
                }
            }
        }

        // ------------------------------------------------------------------ the holographic sight
        // Places are metres in gun space from the middle of the sight's box, read off the mesh (z to the muzzle).

        /// <summary>A face inside the window's tunnel that looks toward its middle.</summary>
        private static bool Inner(Vector3 a, Vector3 b, Vector3 c, Vector3 face, Vector3 centre)
        {
            Vector3 m = (a + b + c) / 3f - centre;
            if (Mathf.Abs(m.x) > 0.0197f || m.y < -0.0033f || m.y > 0.0252f) return false;
            var to = new Vector2(-m.x, 0.0129f - m.y);
            return to.sqrMagnitude > 1e-8f && Vector2.Dot(new Vector2(face.x, face.y), to.normalized) > 0.3f;
        }

        /// <summary>The face of the back plate toward the eye: upright below, leaning forward toward the window.</summary>
        private static float Plate(float y) => y < -0.0119f ? -0.0346f : Mathf.Lerp(-0.0346f, -0.0324f, Mathf.InverseLerp(-0.0119f, 0.0035f, y));

        private static void Holo(Lay lay, Vector3[] p, List<Side> inner, Matrix4x4 toGun, Vector3 centre, float mm)
        {
            // matt black inside: what was glossy tan lies under it
            foreach (var s in inner)
            {
                Vector3 lift = s.n * (0.05f * mm);
                lay.Tri(Matt, lay.Add(p[s.a] + lift, s.n, s.a), lay.Add(p[s.b] + lift, s.n, s.b), lay.Add(p[s.c] + lift, s.n, s.c), s.n);
            }
            Matrix4x4 back = toGun.inverse;
            Vector3 toEye = back.MultiplyVector(Vector3.back).normalized;
            // a point on the plate: x to the right, y up, out toward the eye
            int At(float x, float y, float outward, Vector3 normal) =>
                lay.Add(back.MultiplyPoint3x4(centre + new Vector3(x, y, Plate(y) - outward)), back.MultiplyVector(normal).normalized, 0);
            void Line(int kind, Vector2 a, Vector2 b, float width, float outward)
            {
                Vector2 d = (b - a).normalized, s = new Vector2(-d.y, d.x) * (width * 0.5f);
                a -= d * (width * 0.35f); b += d * (width * 0.35f);
                lay.Quad(kind, At(a.x + s.x, a.y + s.y, outward, Vector3.back), At(b.x + s.x, b.y + s.y, outward, Vector3.back),
                         At(b.x - s.x, b.y - s.y, outward, Vector3.back), At(a.x - s.x, a.y - s.y, outward, Vector3.back), toEye);
            }
            // a turned form round a point of the plate: rings of (radius, height) from outside to the middle
            void Turned(int kind, float x, float y, params Vector2[] profile)
            {
                const int N = 32;
                for (int r = 0; r + 1 < profile.Length; r++)
                {
                    Vector2 u = profile[r], v = profile[r + 1], d = v - u;
                    var slope = new Vector2(d.y, -d.x).normalized;     // (outward from the middle, toward the eye)
                    if (slope.y < 0f) slope = -slope;
                    for (int k = 0; k < N; k++)
                    {
                        float a0 = k * 2f * Mathf.PI / N, a1 = (k + 1) * 2f * Mathf.PI / N;
                        var d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)); var d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                        Vector3 N0 = new Vector3(d0.x * slope.x, d0.y * slope.x, -slope.y), N1 = new Vector3(d1.x * slope.x, d1.y * slope.x, -slope.y);
                        lay.Quad(kind, At(x + d0.x * u.x, y + d0.y * u.x, u.y, N0), At(x + d1.x * u.x, y + d1.y * u.x, u.y, N1),
                                 At(x + d1.x * v.x, y + d1.y * v.x, v.y, N1), At(x + d0.x * v.x, y + d0.y * v.x, v.y, N0), toEye);
                    }
                }
            }

            // a seat round each of the four screws: a raised lip with a dark groove inside it
            foreach (var screw in new[] { new Vector2(-0.0163f, -0.0003f), new Vector2(0.0146f, 0f), new Vector2(-0.0159f, -0.0228f), new Vector2(0.0145f, -0.0223f) })
            {
                Turned(Rubber, screw.x, screw.y, new Vector2(0.0043f, 0f), new Vector2(0.0040f, 0.0007f), new Vector2(0.0035f, 0.0008f), new Vector2(0.0032f, 0.0002f));
                Turned(Worn, screw.x, screw.y, new Vector2(0.0040f, 0.00071f), new Vector2(0.00385f, 0.00078f));
            }

            // three rubber keys with their signs
            float keys = -0.0128f;
            for (int k = -1; k <= 1; k++)
            {
                float x = k * 0.0072f - 0.0008f;
                Turned(Matt, x, keys, new Vector2(0.0034f, 0.00005f), new Vector2(0.0030f, 0.00012f));
                Turned(Rubber, x, keys, new Vector2(0.0028f, 0.0001f), new Vector2(0.0026f, 0.0009f), new Vector2(0.0021f, 0.00125f), new Vector2(0.0001f, 0.0014f));
                const float o = 0.00146f;
                if (k < 0) Write(Line, "NV", x, keys, 0.0017f, 0.00026f, o);
                else
                {
                    float up = k == 0 ? 1f : -1f;
                    Line(Paint, new Vector2(x - 0.0011f, keys - 0.0005f * up), new Vector2(x, keys + 0.0008f * up), 0.0003f, o);
                    Line(Paint, new Vector2(x, keys + 0.0008f * up), new Vector2(x + 0.0011f, keys - 0.0005f * up), 0.0003f, o);
                }
            }

            const float face = 0.00007f;
            Write(Line, "RS-2", -0.0008f, -0.0024f, 0.0020f, 0.00026f, face);
            Write(Line, "REFLEX SIGHT", -0.0008f, -0.0055f, 0.0011f, 0.00016f, face);
            Write(Line, "SN 041277", -0.0008f, -0.0188f, 0.0012f, 0.00017f, face);
            Write(Line, "CLASS 2", -0.0008f, -0.0214f, 0.0010f, 0.00015f, face);

            // scratches from rough use: a few, thin, each its own way
            for (int k = 0; k < 16; k++)
            {
                var a = new Vector2(Mathf.Lerp(-0.019f, 0.017f, Hash(k, 1, 5)), Mathf.Lerp(-0.026f, -0.002f, Hash(k, 2, 5)));
                float turn = Mathf.Lerp(-0.9f, 0.5f, Hash(k, 3, 5)), len = Mathf.Lerp(0.0012f, 0.006f, Hash(k, 4, 5) * Hash(k, 5, 5));
                Line(Worn, a, a + new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * len, Mathf.Lerp(0.00004f, 0.0001f, Hash(k, 6, 5)), 0.00005f);
            }
        }

        // strokes on a grid 4 wide and 6 high: pairs of points, "x y" digits
        private static readonly Dictionary<char, string> s_font = new Dictionary<char, string>
        {
            {'A', "0004 0426 2644 4440 0242"}, {'C', "4636 3616 1605 0501 0110 1030 3041"}, {'E', "4606 0600 0040 0333"}, {'F', "4606 0600 0333"},
            {'G', "4536 3616 1605 0501 0110 1030 3041 4143 4323"}, {'H', "0006 4046 0343"}, {'I', "2026 1636 1030"}, {'L', "0600 0040"},
            {'N', "0006 0640 4046"}, {'R', "0006 0636 3645 4544 4433 3303 2340"}, {'S', "4536 3616 1605 0504 0413 1333 3342 4241 4130 3010 1001"},
            {'T', "0646 2620"}, {'V', "0620 2046"}, {'X', "0046 0640"}, {'-', "1333"},
            {'0', "1030 3041 4145 4536 3616 1605 0501 0110"}, {'1', "1526 2620 1030"}, {'2', "0516 1636 3645 4544 4400 0040"},
            {'4', "3630 3602 0242"}, {'7', "0646 4620"},
        };

        private static void Write(System.Action<int, Vector2, Vector2, float, float> line, string text, float x, float y, float high, float width, float outward)
        {
            float unit = high / 6f, step = 5.6f * unit, at = x - (text.Length * step - 1.6f * unit) * 0.5f, low = y - high * 0.5f;
            foreach (char c in text)
            {
                if (s_font.TryGetValue(c, out string strokes))
                    foreach (string s in strokes.Split(' '))
                        line(Paint, new Vector2(at + (s[0] - '0') * unit, low + (s[1] - '0') * unit),
                                    new Vector2(at + (s[2] - '0') * unit, low + (s[3] - '0') * unit), width, outward);
                at += step;
            }
        }

        // ------------------------------------------------------------------ the pistol's sight marks

        /// <summary>Each diamond of the "sights" part is covered by a dark seat and a round mark.</summary>
        private static void Dots(Lay lay, Vector3[] p, Vector3[] n, List<int> tri, int[] vid, float mm)
        {
            var group = new Dictionary<int, int>();
            int Find(int i) { while (group.TryGetValue(i, out int up) && up != i) i = up; return i; }
            for (int i = 0; i + 2 < tri.Count; i += 3)
            {
                int a = Find(vid[tri[i]]), b = Find(vid[tri[i + 1]]), c = Find(vid[tri[i + 2]]);
                group[a] = a; group[b] = a; group[c] = a;
            }
            var marks = new Dictionary<int, List<int>>();
            for (int i = 0; i < tri.Count; i++)
            {
                int g = Find(vid[tri[i]]);
                if (!marks.TryGetValue(g, out var list)) marks[g] = list = new List<int>();
                list.Add(tri[i]);
            }
            foreach (var mark in marks.Values)
            {
                var box = new Bounds(p[mark[0]], Vector3.zero);
                Vector3 face = Vector3.zero;
                foreach (int i in mark) { box.Encapsulate(p[i]); face += n[i]; }
                face.Normalize();
                Vector3 mid = box.center;
                float half = 0f, front = -1e9f;
                foreach (int i in mark)
                {
                    Vector3 d = p[i] - mid;
                    float h = Vector3.Dot(d, face);
                    front = Mathf.Max(front, h);
                    half = Mathf.Max(half, (d - face * h).magnitude);
                }
                if (half > 3f * mm) continue;
                mid += face * front;
                Vector3 x = Vector3.Cross(face, Mathf.Abs(face.y) < 0.9f ? Vector3.up : Vector3.right).normalized, y = Vector3.Cross(face, x);
                void Disc(int kind, float radius, float outward)
                {
                    const int N = 24;
                    int c = lay.Add(mid + face * outward, face, mark[0]), last = -1, first = -1;
                    for (int k = 0; k < N; k++)
                    {
                        float a = k * 2f * Mathf.PI / N;
                        int v = lay.Add(mid + face * outward + (x * Mathf.Cos(a) + y * Mathf.Sin(a)) * radius, face, mark[0]);
                        if (last >= 0) lay.Tri(kind, c, last, v, face); else first = v;
                        last = v;
                    }
                    lay.Tri(kind, c, last, first, face);
                }
                Disc(Matt, half * 1.12f, 0.03f * mm);
                Disc(Dot, half * 0.7f, 0.07f * mm);
            }
        }
    }
}
