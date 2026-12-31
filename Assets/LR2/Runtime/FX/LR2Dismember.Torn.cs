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
            // (thick lappets with blunt, ragged ends, some bunched together: flat ones with a point made a star of the waist)
            float turnAll = d.Range(0f, 6.28f), size = Mathf.Lerp(0.045f, 0.095f, Mathf.InverseLerp(0.035f, 0.10f, radius));
            for (int k = 0; k < flaps; k++)
            {
                float a = turnAll + 6.2831853f * (k + d.Range(-0.8f, 0.8f)) / flaps, y0 = High(a, 0.9f);
                Flap(m, ref d, a, radius * Out(a) * d.Range(0.84f, 0.95f), y0 - radius * 0.1f, size * d.Range(0.28f, 0.95f), size * d.Range(0.45f, 1.05f), d.Range(1.3f, 2.9f), size * d.Range(0.07f, 0.13f));
            }
            // tendons and vessels
            for (int k = 0; k < strings; k++)
            {
                float a = d.Range(0f, 6.283f), f = d.Range(0.2f, 0.85f);
                String(m, ref d, new Vector3(Mathf.Cos(a) * radius * f, High(a, f) - 0.004f, Mathf.Sin(a) * radius * f), a, radius * d.Range(0.4f, 1.2f), radius * d.Range(0.03f, 0.065f));
            }
            // cloth: a low uneven collar and long torn strips
            // (real sizes, not shares of the radius: at the waist the shares gave stiff leaves of 15 cm)
            int shreds = Mathf.RoundToInt(6.2831853f * radius / 0.017f);
            for (int k = 0; k < shreds; k++)
            {
                bool longOne = d.Range(0f, 1f) > 0.78f;
                float a = 6.2831853f * (k + d.Range(-0.5f, 0.5f)) / shreds, inward = d.Range(0f, 1f);
                Shred(m, ref d, a, radius * Out(a) * 1.04f, Mathf.Min(High(a, 1f), 0f) - radius * 0.30f, longOne ? d.Range(0.05f, 0.105f) : d.Range(0.018f, 0.045f), longOne ? d.Range(0.012f, 0.026f) : d.Range(0.014f, 0.032f), inward);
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

        /// <summary>A lappet of flesh and skin: thick in the middle, thin at the sides, bent over the rim by its weight, with a blunt and uneven end.</summary>
        private static void Flap(CapDraft m, ref Dice d, float a, float at, float y, float length, float width, float bend, float thick)
        {
            const int Steps = 6, Across = 5;
            Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), side = new Vector3(-outward.z, 0f, outward.x);
            Vector3 p = outward * at + Vector3.up * y;
            float angle = d.Range(0.25f, 0.9f), roll = d.Range(-0.3f, 0.3f), turn = d.Range(-0.12f, 0.12f), sway = d.Range(-0.35f, 0.35f), lump = d.Range(0f, 6.28f);
            var end = new float[Across];
            for (int c = 0; c < Across; c++) { float s = c / (Across - 1f) * 2f - 1f; end[c] = d.Range(0.72f, 1.08f) * (1f - 0.30f * s * s); }
            var row = new int[(Steps + 1) * Across * 2];
            for (int i = 0; i <= Steps; i++)
            {
                float f = i / (float)Steps, w = width * (1f - 0.22f * f) * d.Range(0.90f, 1.08f);
                Vector3 along = (Vector3.up * Mathf.Cos(angle) + outward * Mathf.Sin(angle) + side * sway).normalized;
                Vector3 across = Quaternion.AngleAxis(roll * 57.3f, along) * side, face = Vector3.Cross(across, along).normalized;
                for (int c = 0; c < Across; c++)
                {
                    float s = c / (Across - 1f) * 2f - 1f, back = (1f - end[c]) * f * f * length;
                    float body = (thick * Mathf.Sqrt(Mathf.Max(0f, 1f - s * s * 0.96f)) * (1f - 0.45f * f * f) + 0.0005f) * (1f + 0.30f * Mathf.Sin(lump + f * 9f + c * 2.1f));
                    Vector3 q = p + across * (s * w * 0.5f) - along * back - face * (s * s * width * 0.10f);
                    Vector2 uv = FleshUv(a + s * 0.25f, Mathf.Lerp(0.95f, 0.45f, f));
                    row[(i * Across + c) * 2] = m.Add(q + face * body, uv); row[(i * Across + c) * 2 + 1] = m.Add(q - face * body, uv);
                }
                p += along * (length / Steps);
                angle += bend / Steps * d.Range(0.6f, 1.4f);
                roll += turn;
            }
            int At(int i, int c, int under) => row[(i * Across + c) * 2 + under];
            void Quad(int a0, int b0, int a1, int b1) { m.flesh.Add(a0); m.flesh.Add(a1); m.flesh.Add(b0); m.flesh.Add(b0); m.flesh.Add(a1); m.flesh.Add(b1); }
            for (int i = 0; i < Steps; i++)
            {
                for (int c = 0; c + 1 < Across; c++)
                {
                    Quad(At(i, c, 0), At(i, c + 1, 0), At(i + 1, c, 0), At(i + 1, c + 1, 0));
                    Quad(At(i, c + 1, 1), At(i, c, 1), At(i + 1, c + 1, 1), At(i + 1, c, 1));
                }
                Quad(At(i, Across - 1, 0), At(i, Across - 1, 1), At(i + 1, Across - 1, 0), At(i + 1, Across - 1, 1));
                Quad(At(i, 0, 1), At(i, 0, 0), At(i + 1, 0, 1), At(i + 1, 0, 0));
            }
            for (int c = 0; c + 1 < Across; c++) Quad(At(Steps, c, 0), At(Steps, c + 1, 0), At(Steps, c, 1), At(Steps, c + 1, 1));
        }

        /// <summary>A limp shred of cloth: it leaves the sleeve, folds over the rim (inward on some, outward on others), hangs in waves and ends frayed.</summary>
        private static void Shred(CapDraft m, ref Dice d, float a, float at, float y, float length, float width, float inward)
        {
            const int Steps = 7, Across = 4;
            Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), side = new Vector3(-outward.z, 0f, outward.x);
            bool over = inward < 0.42f;     // lies over the wound
            Vector3 p = outward * at + Vector3.up * y;
            float angle = over ? d.Range(-0.35f, 0f) : d.Range(0.05f, 0.35f), sway = d.Range(-0.45f, 0.45f), wave = d.Range(0f, 6.28f), u = d.Range(0f, 1f);
            var row = new int[(Steps + 1) * Across];
            var fray = new float[Across];
            for (int c = 0; c < Across; c++) fray[c] = d.Range(0.62f, 1.12f);
            for (int i = 0; i <= Steps; i++)
            {
                float f = i / (float)Steps, w = width * (1f - 0.35f * f) * d.Range(0.82f, 1.12f);
                Vector3 along = (Vector3.up * Mathf.Cos(angle) + outward * Mathf.Sin(angle) + side * sway * f).normalized, face = Vector3.Cross(side, along).normalized;
                for (int c = 0; c < Across; c++)
                {
                    float s = c / (Across - 1f) - 0.5f, curl = Mathf.Sin(wave + f * 7f + c * 1.3f) * 0.0035f * (0.3f + f);
                    Vector3 q = p + side * (s * w) + face * curl;
                    if (i == Steps) q -= along * (length / Steps) * (1.6f - fray[c] * 1.4f);
                    row[i * Across + c] = m.Add(q, new Vector2(u + s * w * 6f, f * length * 6f));
                }
                p += along * (length / Steps);
                angle += (over ? -1f : 1f) * d.Range(0.18f, 0.62f);
            }
            for (int i = 0; i < Steps; i++)
                for (int c = 0; c + 1 < Across; c++)
                {
                    int a0 = row[i * Across + c], b0 = a0 + 1, a1 = row[(i + 1) * Across + c], b1 = a1 + 1;
                    m.cloth.Add(a0); m.cloth.Add(a1); m.cloth.Add(b0); m.cloth.Add(b0); m.cloth.Add(a1); m.cloth.Add(b1);
                    m.cloth.Add(a0); m.cloth.Add(b0); m.cloth.Add(a1); m.cloth.Add(b0); m.cloth.Add(b1); m.cloth.Add(a1);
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
                angle += d.Range(0.25f, 0.75f);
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
