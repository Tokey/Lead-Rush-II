using System.Collections.Generic;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// 12-31 (owner: "Dismemberment also needs to have imperfection, not a clean cut"): the wounds are torn, not sawn. A stump is a crooked,
    /// lumpy break with muscle bundles of uneven height, a splintered bone away from the middle, flaps and strings that hang out of it and long
    /// tatters of cloth; four different ones of each kind. The edge of a cut piece is ripped as well (<see cref="TearEdge"/>).
    /// </summary>
    public static partial class LR2Dismember
    {
        private const int CapVariants = 4;
        private static readonly Dictionary<int, Mesh> s_tornCaps = new Dictionary<int, Mesh>(40);
        private static int s_nextCap;

        private static Mesh GetCapMesh(CapKind kind) => TornCap(kind, s_nextCap++ % CapVariants);

        private static void WarmCaps()
        {
            for (int c = 0; c <= (int)CapKind.HeadBurst; c++) for (int v = 0; v < CapVariants; v++) TornCap((CapKind)c, v);
        }

        private sealed class CapDraft
        {
            public readonly List<Vector3> verts = new List<Vector3>(1400);
            public readonly List<Vector2> uvs = new List<Vector2>(1400);
            public readonly List<int> cloth = new List<int>(1200), flesh = new List<int>(3600), bone = new List<int>(400);
            public int Add(Vector3 p, Vector2 uv) { verts.Add(p); uvs.Add(uv); return verts.Count - 1; }
        }

        private static Vector2 FleshUv(float angle, float frac) => new Vector2(0.5f + Mathf.Cos(angle) * 0.49f * frac, 0.5f + Mathf.Sin(angle) * 0.49f * frac);

        private static Mesh TornCap(CapKind kind, int variant)
        {
            int key = (int)kind * 16 + variant;
            if (s_tornCaps.TryGetValue(key, out var done) && done != null) return done;
            float radius = 0.06f, boneLen = 0.05f; int bones = 1, flaps = 5, strings = 4, tatters = 7;
            switch (kind)
            {
                case CapKind.Wrist: radius = 0.038f; boneLen = 0.030f; bones = 2; flaps = 4; strings = 4; tatters = 5; break;
                case CapKind.Elbow: radius = 0.050f; boneLen = 0.045f; bones = 2; flaps = 5; tatters = 6; break;
                case CapKind.Shoulder: radius = 0.070f; boneLen = 0.060f; flaps = 6; strings = 5; tatters = 8; break;
                case CapKind.Knee: radius = 0.064f; boneLen = 0.055f; bones = 2; flaps = 6; tatters = 7; break;
                case CapKind.Hip: radius = 0.092f; boneLen = 0.075f; flaps = 7; strings = 6; tatters = 9; break;
                case CapKind.Neck: radius = 0.064f; boneLen = 0.035f; flaps = 6; strings = 7; tatters = 5; break;
                case CapKind.Waist: radius = 0.145f; boneLen = 0.060f; flaps = 10; strings = 9; tatters = 12; break;
                case CapKind.HeadBurst: radius = 0.084f; boneLen = 0.035f; bones = 0; flaps = 8; strings = 6; tatters = 3; break;
            }
            var d = new Dice(0xC49000u + (uint)kind * 131u + (uint)variant * 7919u);
            var m = new CapDraft();

            // the break is crooked: higher on one side by a good part of the radius
            float leanAt = d.Range(0f, 6.283f), lean = d.Range(0.28f, 0.62f), nx = d.Range(0f, 50f), nz = d.Range(0f, 50f);
            float o1 = d.Range(0f, 6.28f), o2 = d.Range(0f, 6.28f), o3 = d.Range(0f, 6.28f);
            float Out(float a) => 1f + 0.13f * Mathf.Sin(a * 2f + o1) + 0.10f * Mathf.Sin(a * 3f + o2) + 0.07f * Mathf.Sin(a * 7f + o3);
            float High(float a, float frac)
            {
                float x = Mathf.Cos(a) * frac, z = Mathf.Sin(a) * frac;
                // bundles of muscle: rounded lumps with deep gaps, finer tears on top
                float lump = Mathf.PerlinNoise(nx + x * 2.6f, nz + z * 2.6f), tear = Mathf.PerlinNoise(nx + 9f + x * 8f, nz + z * 8f);
                float h = (Mathf.Abs(lump - 0.5f) * -2.4f + 0.62f) * 0.62f + (tear - 0.5f) * 0.42f;
                return radius * (h + lean * frac * Mathf.Cos(a - leanAt) - 0.16f * (1f - frac));
            }

            // flesh
            const int Segs = 30, Rings = 8;
            int middle = m.Add(new Vector3(0f, High(0f, 0f), 0f), new Vector2(0.5f, 0.5f)), first = m.verts.Count;
            for (int r = 1; r <= Rings; r++)
                for (int i = 0; i < Segs; i++)
                {
                    float a = 6.2831853f * (i + d.Range(-0.3f, 0.3f)) / Segs, f = r / (float)Rings, to = radius * f * Out(a);
                    float y = r == Rings ? Mathf.Min(High(a, 1f), 0f) - radius * 0.35f : High(a, f);     // the last ring goes down into the sleeve
                    m.Add(new Vector3(Mathf.Cos(a) * to * (r == Rings ? 0.97f : 1f), y, Mathf.Sin(a) * to), FleshUv(a, f));
                }
            for (int i = 0; i < Segs; i++)
            {
                int j = (i + 1) % Segs;
                m.flesh.Add(middle); m.flesh.Add(first + j); m.flesh.Add(first + i);
                for (int r = 0; r + 1 < Rings; r++)
                {
                    int a = first + r * Segs + i, b = first + r * Segs + j, c = a + Segs, e = b + Segs;
                    m.flesh.Add(a); m.flesh.Add(b); m.flesh.Add(c); m.flesh.Add(b); m.flesh.Add(e); m.flesh.Add(c);
                }
            }

            // flaps of flesh and skin: root in the rim, bent outward and hanging
            for (int k = 0; k < flaps; k++)
            {
                float a = 6.2831853f * (k + d.Range(-0.35f, 0.35f)) / flaps, y0 = High(a, 0.9f);
                Strip(m, m.flesh, ref d, a, radius * Out(a) * 0.92f, y0 - radius * 0.1f, radius * d.Range(0.45f, 1.5f), radius * d.Range(0.18f, 0.42f), d.Range(0.25f, 1.25f), 0.0035f, true);
            }
            // tendons and vessels
            for (int k = 0; k < strings; k++)
            {
                float a = d.Range(0f, 6.283f), f = d.Range(0.2f, 0.85f);
                String(m, ref d, new Vector3(Mathf.Cos(a) * radius * f, High(a, f) - 0.004f, Mathf.Sin(a) * radius * f), a, radius * d.Range(0.5f, 1.7f), radius * d.Range(0.025f, 0.06f));
            }
            // cloth: a low uneven collar and long torn strips
            for (int k = 0; k < tatters * 3; k++)
            {
                bool longOne = k % 3 == 0;
                float a = 6.2831853f * (k + d.Range(-0.4f, 0.4f)) / (tatters * 3);
                Strip(m, m.cloth, ref d, a, radius * Out(a) * 1.05f, -radius * 0.42f, radius * (longOne ? d.Range(0.9f, 2.0f) : d.Range(0.25f, 0.75f)), radius * (longOne ? d.Range(0.16f, 0.40f) : d.Range(0.30f, 0.50f)), longOne ? d.Range(0.15f, 1.1f) : d.Range(-0.1f, 0.35f), 0f, false);
            }
            // bone: broken aslant, away from the middle
            Vector3 off = new Vector3(d.Range(-0.2f, 0.2f), 0f, d.Range(-0.2f, 0.2f)) * radius;
            if (bones == 1) BrokenBone(m, ref d, off + Vector3.up * (High(0f, 0.2f) - 0.01f), radius * (kind == CapKind.Waist ? 0.17f : 0.24f), boneLen);
            else if (bones == 2)
            {
                BrokenBone(m, ref d, off + new Vector3(-radius * 0.32f, High(3.14f, 0.3f) - 0.008f, 0f), radius * 0.18f, boneLen);
                BrokenBone(m, ref d, off + new Vector3(radius * 0.30f, High(0f, 0.3f) - 0.008f, radius * 0.1f), radius * 0.14f, boneLen * d.Range(0.3f, 0.8f));
            }
            else
                for (int k = 0; k < 7; k++)
                {
                    float a = 6.2831853f * (k + d.Range(-0.3f, 0.3f)) / 7f;
                    BrokenBone(m, ref d, new Vector3(Mathf.Cos(a) * radius * 0.72f, High(a, 0.7f) - 0.008f, Mathf.Sin(a) * radius * 0.72f), radius * d.Range(0.10f, 0.17f), boneLen * d.Range(0.4f, 1.3f));
                }

            var mesh = new Mesh { name = "LR2TornStump_" + kind + variant, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(m.verts);
            mesh.SetUVs(0, m.uvs);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(m.cloth, 0);
            mesh.SetTriangles(m.flesh, 1);
            mesh.SetTriangles(m.bone, 2);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return s_tornCaps[key] = mesh;
        }

        /// <summary>A tapering, twisted strip from the rim: up out of the wound, then over and down. Seen from both sides.</summary>
        private static void Strip(CapDraft m, List<int> tris, ref Dice d, float a, float at, float y, float length, float width, float bend, float thick, bool flesh)
        {
            const int Steps = 6;
            Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), side = new Vector3(-outward.z, 0f, outward.x);
            Vector3 p = outward * at + Vector3.up * y;
            float angle = d.Range(0.02f, 0.25f), twist = 0f, turn = d.Range(-0.22f, 0.22f), sway = d.Range(-0.25f, 0.25f), u = d.Range(0f, 1f);
            var ring = new int[(Steps + 1) * 4];
            for (int i = 0; i <= Steps; i++)
            {
                float f = i / (float)Steps, w = width * Mathf.Pow(1f - f, 0.62f) * d.Range(0.72f, 1.2f) + (i == Steps ? 0.0006f : 0.0012f);
                Vector3 along = (Vector3.up * Mathf.Cos(angle) + outward * Mathf.Sin(angle) + side * sway).normalized;
                Vector3 across = Quaternion.AngleAxis(twist * 57.3f, along) * side, face = Vector3.Cross(across, along).normalized * (thick * (1f - 0.6f * f) + 0.0004f);
                Vector2 uvA = flesh ? FleshUv(a, Mathf.Lerp(0.95f, 0.45f, f)) : new Vector2(u, f * 0.12f), uvB = flesh ? FleshUv(a + 0.35f, Mathf.Lerp(0.95f, 0.45f, f)) : new Vector2(u + 0.05f, f * 0.12f);
                ring[i * 4] = m.Add(p - across * w * 0.5f + face, uvA); ring[i * 4 + 1] = m.Add(p + across * w * 0.5f + face, uvB);
                ring[i * 4 + 2] = m.Add(p - across * w * 0.5f - face, uvA); ring[i * 4 + 3] = m.Add(p + across * w * 0.5f - face, uvB);
                p += along * (length / Steps);
                angle += bend * d.Range(0.25f, 0.55f);
                twist += turn;
            }
            for (int i = 0; i < Steps; i++)
            {
                int q = i * 4, n = q + 4;
                void Quad(int a0, int b0, int a1, int b1) { tris.Add(ring[a0]); tris.Add(ring[a1]); tris.Add(ring[b0]); tris.Add(ring[b0]); tris.Add(ring[a1]); tris.Add(ring[b1]); }
                Quad(q, q + 1, n, n + 1); Quad(q + 3, q + 2, n + 3, n + 2);
                if (thick > 0f) { Quad(q + 1, q + 3, n + 1, n + 3); Quad(q + 2, q, n + 2, n); }
            }
        }

        private static void String(CapDraft m, ref Dice d, Vector3 p, float a, float length, float r)
        {
            const int Steps = 7, Sides = 5;
            Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), side = new Vector3(-outward.z, 0f, outward.x);
            float angle = d.Range(-0.2f, 0.4f), swing = d.Range(-0.5f, 0.5f);
            int from = m.verts.Count;
            for (int i = 0; i <= Steps; i++)
            {
                float f = i / (float)Steps, w = r * (1f - 0.55f * f) * d.Range(0.8f, 1.25f);
                Vector3 along = (Vector3.up * Mathf.Cos(angle) + outward * Mathf.Sin(angle) + side * swing * f).normalized;
                Vector3 x = Vector3.Cross(along, side).normalized, z = Vector3.Cross(along, x);
                for (int s = 0; s < Sides; s++)
                {
                    float t = 6.2831853f * s / Sides;
                    m.Add(p + (x * Mathf.Cos(t) + z * Mathf.Sin(t)) * w, FleshUv(a + 0.05f * s, Mathf.Lerp(0.8f, 0.97f, f)));
                }
                p += along * (length / Steps);
                angle += d.Range(0.12f, 0.55f);
            }
            for (int i = 0; i < Steps; i++)
                for (int s = 0; s < Sides; s++)
                {
                    int a0 = from + i * Sides + s, b0 = from + i * Sides + (s + 1) % Sides, a1 = a0 + Sides, b1 = b0 + Sides;
                    m.flesh.Add(a0); m.flesh.Add(a1); m.flesh.Add(b0); m.flesh.Add(b0); m.flesh.Add(a1); m.flesh.Add(b1);
                    m.flesh.Add(a0); m.flesh.Add(b0); m.flesh.Add(a1); m.flesh.Add(b0); m.flesh.Add(b1); m.flesh.Add(a1);
                }
        }

        /// <summary>A hollow shaft that broke aslant, with two or three long splinters.</summary>
        private static void BrokenBone(CapDraft m, ref Dice d, Vector3 at, float r, float length)
        {
            const int Sides = 12;
            float slant = d.Range(0f, 6.283f), tilt = d.Range(-0.28f, 0.28f), tilt2 = d.Range(-0.28f, 0.28f);
            var lean = Quaternion.Euler(tilt * 57.3f, 0f, tilt2 * 57.3f);
            int from = m.verts.Count;
            for (int i = 0; i < Sides; i++)
            {
                float a = 6.2831853f * i / Sides, wide = r * d.Range(0.88f, 1.12f);
                float up = length * (0.42f + 0.34f * Mathf.Cos(a - slant) + (d.Range(0f, 1f) > 0.76f ? d.Range(0.25f, 0.62f) : d.Range(-0.12f, 0.10f)));
                Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float v = i / (float)Sides;
                m.Add(at + lean * (o * wide * 1.1f - Vector3.up * r), new Vector2(v, 0f));
                m.Add(at + lean * (o * wide * 0.92f + Vector3.up * Mathf.Max(up, 0.003f)), new Vector2(v, 0.72f));
                m.Add(at + lean * (o * wide * 0.52f + Vector3.up * Mathf.Max(up * 0.86f, 0.002f)), new Vector2(v, 0.86f));
                m.Add(at + lean * (o * wide * 0.40f), new Vector2(v, 1f));
            }
            for (int i = 0; i < Sides; i++)
            {
                int a = from + i * 4, b = from + (i + 1) % Sides * 4;
                for (int k = 0; k < 3; k++)
                {
                    m.bone.Add(a + k); m.bone.Add(a + k + 1); m.bone.Add(b + k);
                    m.bone.Add(b + k); m.bone.Add(a + k + 1); m.bone.Add(b + k + 1);
                }
            }
        }

        /// <summary>Rips the edge of a cut piece: every point of its open edge near the cut (the origin) is pulled back or left standing at random,
        /// points that lie on each other stay together.</summary>
        private static void TearEdge(List<Vector3> v, List<List<int>> tris)
        {
            if (v.Count == 0) return;
            var ids = new Dictionary<Vector3Int, int>(v.Count);
            var weld = new int[v.Count];
            Vector3 middle = Vector3.zero;
            for (int i = 0; i < v.Count; i++)
            {
                var q = Vector3Int.RoundToInt(v[i] * 5000f);
                if (!ids.TryGetValue(q, out weld[i])) ids[q] = weld[i] = ids.Count;
                middle += v[i];
            }
            middle /= v.Count;
            Vector3 away = middle.sqrMagnitude > 1e-6f ? middle.normalized : Vector3.down;
            var edges = new Dictionary<long, int>(v.Count * 3);
            foreach (var list in tris)
                for (int i = 0; i + 2 < list.Count; i += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = weld[list[i + k]], b = weld[list[i + (k + 1) % 3]];
                        long e = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                        edges.TryGetValue(e, out int n);
                        edges[e] = n + 1;
                    }
            var open = new bool[ids.Count];
            foreach (var e in edges) if (e.Value == 1) { open[(int)(e.Key >> 32)] = true; open[(int)(e.Key & 0xffffffff)] = true; }
            for (int i = 0; i < v.Count; i++)
            {
                if (!open[weld[i]] || v[i].sqrMagnitude > 0.24f * 0.24f) continue;
                var h = new Dice((uint)(weld[i] * 2654435761u) ^ 0x51u);
                float pull = h.Range(0f, 1f);
                pull = pull > 0.55f ? h.Range(0.020f, 0.055f) : h.Range(-0.012f, 0.012f);
                Vector3 side = Vector3.ProjectOnPlane(v[i], away);
                v[i] += away * pull + side.normalized * h.Range(-0.006f, 0.010f);
            }
        }
    }
}
