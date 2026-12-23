using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Office and workshop: desk, lockers, stack of chairs, workbench. Each draws its far levels by hand, so the helpers here take the
    /// last level a part is drawn at.
    /// </summary>
    internal sealed partial class DetailMachines
    {
        // ------------------------------------------------------------------------------------------------ helpers with a last level

        /// <summary>Box up to level <paramref name="last"/>, with cut edges on the two near levels when they show.</summary>
        private static void Of(DetailSink s, int last, Vector3 c, Vector3 size, Quaternion q, float bevel = 0f, Faces skip = Faces.None, int first = 0)
        {
            for (int l = first; l <= last && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l < 2 && bevel > 0f && bevel >= s.Error(l) * 0.7f) OfCut(s, c, size, q, bevel, skip);
                else DetailKit.One(s, l, c, size, q, skip);
            }
        }
        private static void Of(DetailSink s, int last, Vector3 c, Vector3 size, float bevel = 0f, Faces skip = Faces.None, int first = 0) => Of(s, last, c, size, Quaternion.identity, bevel, skip, first);

        private static void OfCut(DetailSink s, Vector3 c, Vector3 size, Quaternion q, float b, Faces skip)
        {
            Vector3 h = size * 0.5f;
            b = Mathf.Min(b, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.45f);
            bool Gone(int axis, int side) => ((int)skip & (1 << (axis * 2 + side))) != 0;
            // the point of the face that looks along axis a, at corner (x, y, z)
            int P(int a, int x, int y, int z)
            {
                Vector3 p = Vector3.zero, n = Vector3.zero;
                for (int i = 0; i < 3; i++)
                {
                    int side = i == 0 ? x : i == 1 ? y : z;
                    p[i] = (side * 2 - 1) * (h[i] - (i == a || Gone(i, side) ? 0f : b));
                    if (i == a) n[i] = side * 2 - 1;
                }
                return s.V(c + q * p, q * n, a == 0 ? new Vector2(p.z, p.y) : a == 1 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y));
            }
            int At(int a, int sa, int u, int w)
            {
                int o = (a + 1) % 3;
                int x = a == 0 ? sa : o == 0 ? u : w, y = a == 1 ? sa : o == 1 ? u : w, z = a == 2 ? sa : o == 2 ? u : w;
                return P(a, x, y, z);
            }
            for (int a = 0; a < 3; a++)
                for (int sa = 0; sa < 2; sa++)
                    if (!Gone(a, sa)) s.Q(At(a, sa, 0, 0), At(a, sa, 1, 0), At(a, sa, 1, 1), At(a, sa, 0, 1));
            for (int a = 0; a < 3; a++)
            {
                int o = (a + 1) % 3;
                for (int sa = 0; sa < 2; sa++)
                    for (int so = 0; so < 2; so++)
                        if (!Gone(a, sa) && !Gone(o, so)) s.Q(At(a, sa, so, 0), At(a, sa, so, 1), At(o, so, 1, sa), At(o, so, 0, sa));
            }
            for (int k = 0; k < 8; k++)
            {
                int x = k & 1, y = (k >> 1) & 1, z = k >> 2;
                if (!Gone(0, x) && !Gone(1, y) && !Gone(2, z)) s.T(P(0, x, y, z), P(1, x, y, z), P(2, x, y, z));
            }
        }

        /// <summary>Flat face with its middle at c, looking along +z of q.</summary>
        private static void OfQuad(DetailSink s, int first, int last, Vector3 c, float w, float h, Quaternion q)
        {
            Vector3 x = q * Vector3.right * (w * 0.5f), y = q * Vector3.up * (h * 0.5f), n = q * Vector3.forward;
            for (int l = first; l <= last && l < s.Levels; l++)
                if (s.Level(l)) s.Quad(c - x - y, c + x - y, c + x + y, c - x + y, n);
        }

        /// <summary>Convex outline in x and y of q, pushed along z: thick in all, c in its middle.</summary>
        private static void OfPrism(DetailSink s, int first, int last, Vector2[] o, float thick, Vector3 c, Quaternion q, bool back = true)
        {
            float area = 0f;
            for (int i = 0, j = o.Length - 1; i < o.Length; j = i++) area += o[j].x * o[i].y - o[i].x * o[j].y;
            float turn = area < 0f ? -1f : 1f;
            Vector3 P(int i, float z) => c + q * new Vector3(o[i].x, o[i].y, z);
            for (int l = first; l <= last && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                Vector3 n = q * Vector3.forward;
                for (int i = 1; i + 1 < o.Length; i++)
                {
                    s.Tri(P(0, thick * 0.5f), P(i, thick * 0.5f), P(i + 1, thick * 0.5f), n);
                    if (back) s.Tri(P(0, -thick * 0.5f), P(i, -thick * 0.5f), P(i + 1, -thick * 0.5f), -n);
                }
                for (int i = 0; i < o.Length; i++)
                {
                    int j = (i + 1) % o.Length;
                    Vector2 d = (o[j] - o[i]).normalized;
                    s.Quad(P(i, -thick * 0.5f), P(j, -thick * 0.5f), P(j, thick * 0.5f), P(i, thick * 0.5f), q * new Vector3(d.y * turn, -d.x * turn, 0f));
                }
            }
        }

        /// <summary>Round bar along a path with mitred corners. Sides by level: near, next, far (0: not there).</summary>
        private static void OfTube(DetailSink s, Vector3[] p, float radius, int near, int next, int far, int last, bool caps = false, bool closed = false)
        {
            for (int l = 0; l <= last && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                int n = l == 0 ? near : l == 1 ? next : far;
                if (n < 3 || radius * 2f < s.Error(l) * 0.7f) continue;
                int m = p.Length;
                Vector3 first = (p[1] - p[0]).normalized;
                Vector3 x = Vector3.Cross(Mathf.Abs(first.y) < 0.9f ? Vector3.up : Vector3.right, first).normalized, before = first;
                var ring = new int[n];
                var last_ = new int[n];
                int count = closed ? m + 1 : m;
                for (int i = 0; i < count; i++)
                {
                    int k = i % m;
                    Vector3 a = closed || i > 0 ? (p[k] - p[(k - 1 + m) % m]).normalized : (p[1] - p[0]).normalized;
                    Vector3 b = closed || i < m - 1 ? (p[(k + 1) % m] - p[k]).normalized : a;
                    Vector3 d = (a + b).sqrMagnitude > 1e-6f ? (a + b).normalized : b;
                    x = Quaternion.FromToRotation(before, d) * x; x = (x - d * Vector3.Dot(x, d)).normalized; before = d;
                    Vector3 y = Vector3.Cross(d, x);
                    for (int j = 0; j < n; j++)
                    {
                        float w = (j + 0.5f) * Mathf.PI * 2f / n;
                        Vector3 o = x * Mathf.Cos(w) + y * Mathf.Sin(w);
                        ring[j] = s.V(p[k] + o * radius, o, new Vector2(j * radius, i * 0.2f));
                    }
                    if (i > 0) for (int j = 0; j < n; j++) s.Q(last_[j], last_[(j + 1) % n], ring[(j + 1) % n], ring[j]);
                    (ring, last_) = (last_, ring);
                    if (caps && !closed && (i == 0 || i == m - 1))
                    {
                        Vector3 face = i == 0 ? -d : d;
                        Vector3 C(int j) { float w = (j + 0.5f) * Mathf.PI * 2f / n; return p[k] + (x * Mathf.Cos(w) + y * Mathf.Sin(w)) * radius; }
                        for (int j = 1; j + 1 < n; j++) s.Tri(C(0), C(j), C(j + 1), face);
                    }
                }
            }
        }
        private static void OfRod(DetailSink s, int last, Vector3 a, Vector3 b, float radius, int sides, bool caps = true) => OfTube(s, new[] { a, b }, radius, sides, Mathf.Max(4, sides - 2), 4, last, caps);

        // ------------------------------------------------------------------------------------------------ desk

        /// <summary>One drawer of the desk: front with a gap round it, a bar pull on two posts, a card holder, on the top one a lock.</summary>
        private static void DeskDrawer(DetailSink s, float x, float y, float w, float high, float face, float pull, float yaw, bool lockIt)
        {
            var q = Quaternion.AngleAxis(yaw, Vector3.up);
            Vector3 c = V(x, y, face - pull + 0.007f);
            Vector3 P(float a, float b, float d) => c + q * V(a, b, d);
            s.Mat(DetailMat.Host2);
            Of(s, 1, c, V(w, high, 0.014f), q, 0.004f, pull > 0f ? Faces.None : Faces.Front);
            OfQuad(s, 2, 3, P(0f, 0f, -0.007f), w, high, Front * q);
            if (pull > 0f)
            {
                // the walls of the box that shows, and the paper in it
                for (int i = -1; i <= 1; i += 2) Of(s, 1, P(i * (w * 0.5f - 0.022f), -0.008f, 0.007f + pull * 0.5f + 0.01f), V(0.004f, high - 0.030f, pull + 0.02f), q, 0f, Faces.Back);
                s.Mat(DetailMat.Paint);
                Of(s, 0, P(0.03f, high * 0.5f - 0.012f, 0.012f), V(w * 0.55f, 0.010f, 0.008f), q);
            }
            float up = high * 0.5f - 0.035f;
            s.Mat(DetailMat.Host3);
            Of(s, 1, P(0f, up, -0.018f), V(0.140f, 0.014f, 0.010f), q, 0.003f);
            for (int i = -1; i <= 1; i += 2) Of(s, 0, P(i * 0.055f, up, -0.010f), V(0.012f, 0.012f, 0.006f), q, 0f, Faces.Back | Faces.Front);
            float ly = up - 0.040f;
            for (int i = -1; i <= 1; i += 2)
            {
                Of(s, 0, P(0f, ly + i * 0.014f, -0.0085f), V(0.072f, 0.004f, 0.003f), q, 0f, Faces.Front);
                Of(s, 0, P(i * 0.034f, ly, -0.0085f), V(0.004f, 0.024f, 0.003f), q, 0f, Faces.Front | Faces.Bottom | Faces.Top);
            }
            s.Mat(DetailMat.Paint);
            OfQuad(s, 0, 0, P(0f, ly, -0.0078f), 0.062f, 0.022f, Front * q);
            if (!lockIt) return;
            s.Mat(DetailMat.Host3);
            OfRod(s, 0, P(w * 0.38f, up, -0.007f), P(w * 0.38f, up, -0.012f), 0.009f, 10);
            s.Mat(DetailMat.Host3);
            Of(s, 0, P(w * 0.38f, up, -0.0122f), V(0.002f, 0.009f, 0.001f), q, 0f, Faces.Front);
        }

        /// <summary>Steel office desk: a pedestal of drawers on the left, a panel leg or a second pedestal on the right, one drawer pulled a
        /// little; blotter, keyboard, letter tray and papers on the linoleum top. The middle of the top stays free for the lamp.</summary>
        private static void Desk(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            float F = -z.y * 0.5f, T = z.y * 0.5f, W = z.x, D = z.z, front = -D * 0.5f;
            var r = new DetailRng(h.Seed);
            bool two = (h.Seed & 1) == 1;
            s.Begin(DetailMat.Host);
            // top with a steel band round it and caps on the corners
            DetailKit.Box(s, V(0f, T - 0.015f, 0f), V(W, 0.030f, D), 0f);
            s.Mat(DetailMat.Host3);
            float by = T - 0.0178f;
            for (int i = -1; i <= 1; i += 2)
            {
                Of(s, 1, V(0f, by, i * (D * 0.5f + 0.001f)), V(W, 0.034f, 0.004f), 0.0015f, i > 0 ? Faces.Back : Faces.Front);
                Of(s, 1, V(i * (W * 0.5f + 0.001f), by, 0f), V(0.004f, 0.034f, D), 0.0015f, i > 0 ? Faces.Left : Faces.Right);
                OfQuad(s, 2, 2, V(0f, by, i * (D * 0.5f + 0.003f)), W + 0.006f, 0.034f, i > 0 ? Rear : Front);
                OfQuad(s, 2, 2, V(i * (W * 0.5f + 0.003f), by, 0f), D + 0.006f, 0.034f, i > 0 ? East : West);
                for (int j = -1; j <= 1; j += 2) Of(s, 1, V(i * (W * 0.5f - 0.011f), T - 0.019f, j * (D * 0.5f - 0.011f)), V(0.030f, 0.0368f, 0.030f), 0.006f);
            }
            s.Mat(DetailMat.Host3);
            Of(s, 2, V(0f, T - 0.034f, 0f), V(W - 0.016f, 0.008f, D - 0.016f), 0f, Faces.Top);

            // the carcasses reach up into the top slab: the dark strip under it ends at level 2
            float low = F + 0.060f, high = T - 0.038f, shut = T - 0.030f;
            // pedestals: carcass, stiles round the drawers, drawers, feet
            void Pedestal(float x0, float x1, bool left)
            {
                float x = (x0 + x1) * 0.5f, w = x1 - x0, back = D * 0.5f - 0.022f, face = front + 0.018f;
                s.Mat(DetailMat.Host2);
                Of(s, 4, V(x, (low + shut) * 0.5f, (face + back) * 0.5f), V(w, shut - low, back - face), 0.005f, Faces.Top);
                for (int i = -1; i <= 1; i += 2) Of(s, 1, V(x + i * (w * 0.5f - 0.009f), (low + high) * 0.5f, face - 0.004f), V(0.018f, high - low, 0.008f), 0.002f);
                Of(s, 1, V(x, high - 0.009f, face - 0.004f), V(w - 0.036f, 0.018f, 0.008f), 0.002f, Faces.Ends);
                Of(s, 1, V(x, low + 0.007f, face - 0.004f), V(w - 0.036f, 0.014f, 0.008f), 0.002f, Faces.Ends);
                s.Mat(DetailMat.Host3);
                OfQuad(s, 0, 3, V(x, (low + high) * 0.5f, face - 0.0008f), w - 0.034f, high - low - 0.024f, Front);
                float y0 = low + 0.014f, y1 = high - 0.018f, gap = 0.008f;
                float[] tall = left ? new[] { y1 - y0 - 0.31f - gap * 4f, 0.16f, 0.15f } : new[] { y1 - y0 - 0.24f - gap * 3f, 0.24f };
                float y = y0 + gap;
                int open = left ? 1 + r.Int(0, 2) : -1;
                for (int k = 0; k < tall.Length; k++)
                {
                    float pull = k == open ? r.Range(0.008f, 0.013f) : 0f;
                    DeskDrawer(s, x, y + tall[k] * 0.5f, w - 0.040f, tall[k], front + 0.004f, pull, pull > 0f ? 0.8f : 0f, k == tall.Length - 1);
                    y += tall[k] + gap;
                }
                // pressed frames on the back and the outer side
                s.Mat(DetailMat.Host2);
                float side = left ? x0 : x1, sign = left ? -1f : 1f, ym = (low + high) * 0.5f, hh = high - low - 0.09f, mz = (face + back) * 0.5f, dz = back - face - 0.09f;
                for (int i = -1; i <= 1; i += 2)
                {
                    Of(s, 1, V(side + sign * 0.002f, ym + i * (hh * 0.5f - 0.015f), mz), V(0.004f, 0.030f, dz), 0.0015f, left ? Faces.Right : Faces.Left);
                    Of(s, 1, V(side + sign * 0.002f, ym, mz + i * (dz * 0.5f - 0.015f)), V(0.004f, hh - 0.06f, 0.030f), 0.0015f, (left ? Faces.Right : Faces.Left) | Faces.Top | Faces.Bottom);
                    Of(s, 1, V(x, ym + i * (hh * 0.5f - 0.015f), back + 0.002f), V(w - 0.09f, 0.030f, 0.004f), 0.0015f, Faces.Back);
                    Of(s, 1, V(x + i * (w * 0.5f - 0.060f), ym, back + 0.002f), V(0.030f, hh - 0.06f, 0.004f), 0.0015f, Faces.Back | Faces.Top | Faces.Bottom);
                }
                // feet with glides
                s.Mat(DetailMat.Host3);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = V(x + ((i & 1) * 2 - 1) * (w * 0.5f - 0.05f), F, (i & 2) == 0 ? face + 0.045f : back - 0.05f);
                    Of(s, 2, p + Vector3.up * 0.035f, V(0.040f, 0.052f, 0.040f), 0.004f, Faces.Top | Faces.Bottom);
                    OfRod(s, 1, p, p + Vector3.up * 0.010f, 0.022f, 10, false);
                    OfQuad(s, 0, 0, p + Vector3.up * 0.010f, 0.030f, 0.030f, Up);
                }
            }
            float pw = Mathf.Min(0.44f, W * 0.28f), lx = -W * 0.5f + 0.010f;
            Pedestal(lx, lx + pw, true);
            float inner;
            if (two) { inner = W * 0.5f - 0.390f; Pedestal(inner, W * 0.5f - 0.010f, false); }
            else
            {
                // end panel between two posts, a pressed frame on it
                inner = W * 0.5f - 0.041f;
                float ex = W * 0.5f - 0.025f, bot = F + 0.040f, ym = (bot + high) * 0.5f, tall = high - bot;
                s.Mat(DetailMat.Host2);
                Of(s, 4, V(ex, (bot + shut) * 0.5f, 0f), V(0.032f, shut - bot, D - 0.10f), 0.003f, Faces.Top);
                for (int j = -1; j <= 1; j += 2)
                {
                    Of(s, 3, V(ex, (F + 0.008f + shut) * 0.5f, j * (D * 0.5f - 0.045f)), V(0.040f, shut - F - 0.008f, 0.040f), 0.006f, Faces.Top | Faces.Bottom);
                    s.Mat(DetailMat.Host3);
                    OfRod(s, 1, V(ex, F, j * (D * 0.5f - 0.045f)), V(ex, F + 0.010f, j * (D * 0.5f - 0.045f)), 0.024f, 10, false);
                    s.Mat(DetailMat.Host2);
                    Of(s, 1, V(ex + 0.018f, ym + j * (tall * 0.5f - 0.06f), 0f), V(0.004f, 0.030f, D - 0.17f), 0.0015f, Faces.Left);
                    Of(s, 1, V(ex + 0.018f, ym, j * (D * 0.5f - 0.11f)), V(0.004f, tall - 0.15f, 0.030f), 0.0015f, Faces.Left | Faces.Top | Faces.Bottom);
                }
            }
            // modesty panel with two ribs, reaching into both sides
            float m0 = lx + pw - 0.004f, m1 = inner + 0.004f, mzz = D * 0.5f - 0.040f, mb = F + 0.110f;
            s.Mat(DetailMat.Host2);
            Of(s, 4, V((m0 + m1) * 0.5f, (mb + shut) * 0.5f, mzz), V(m1 - m0, shut - mb, 0.016f), 0f, Faces.Ends | Faces.Top);
            for (int i = 0; i < 2; i++) Of(s, 1, V((m0 + m1) * 0.5f, Mathf.Lerp(mb, high, 0.28f + i * 0.44f), mzz + 0.011f), V(m1 - m0 - 0.08f, 0.040f, 0.006f), 0.003f, Faces.Back);
            // pencil drawer over the knee hole
            float a0 = lx + pw + 0.030f, a1 = inner - 0.030f, ax = (a0 + a1) * 0.5f, ay = high - 0.008f - 0.040f;
            Of(s, 1, V(ax, ay, front + 0.20f), V(a1 - a0 - 0.02f, 0.066f, 0.34f), 0f);
            Of(s, 1, V(ax, ay, front + 0.019f), V(a1 - a0, 0.080f, 0.014f), 0.004f);
            OfQuad(s, 2, 2, V(ax, ay, front + 0.012f), a1 - a0, 0.080f, Front);
            s.Mat(DetailMat.Host3);
            Of(s, 1, V(ax, ay, front - 0.002f), V(0.100f, 0.014f, 0.010f), 0.003f);
            for (int i = -1; i <= 1; i += 2) Of(s, 0, V(ax + i * 0.040f, ay, front + 0.006f), V(0.012f, 0.012f, 0.006f), 0f, Faces.Back | Faces.Front);

            // ---- on the top, nothing over 3 cm
            float bx = W * 0.24f;
            s.Mat(DetailMat.Rubber);
            Of(s, 2, V(bx, T + 0.002f, front + 0.235f), V(0.600f, 0.004f, 0.420f), Quaternion.identity, 0f, Faces.Bottom);
            var kq = Quaternion.AngleAxis(r.Range(-12f, 8f), Vector3.up);
            Vector3 kb = V(bx - 0.04f, T + 0.004f, front + 0.170f);
            Of(s, 2, kb + Vector3.up * 0.007f, V(0.450f, 0.014f, 0.160f), kq, 0.003f, Faces.Bottom);
            for (int i = -1; i <= 1; i += 2)
            {
                Of(s, 0, kb + kq * V(0f, 0.016f, i * 0.0755f), V(0.446f, 0.005f, 0.007f), kq, 0f, Faces.Bottom);
                Of(s, 0, kb + kq * V(i * 0.2215f, 0.016f, 0f), V(0.007f, 0.005f, 0.144f), kq, 0f, Faces.Bottom | Faces.Front | Faces.Back);
            }
            var keys = new DetailRng(h.Seed, 5);
            s.Mat(DetailMat.Host3);
            for (int l = 0; l < 1; l++)
                if (s.Level(l))
                    for (int row = 0; row < 4; row++)
                        for (int k = 0; k < 13; k++)
                        {
                            if (row == 3 && k > 3 && k < 9) continue;
                            if (keys.Chance(0.04f)) continue;
                            OfQuad(s, l, l, kb + kq * V(-0.198f + k * 0.033f + (row & 1) * 0.006f, 0.0185f, -0.052f + row * 0.035f), 0.026f, 0.026f, kq * Up);
                        }
            for (int l = 0; l < 1; l++) OfQuad(s, l, l, kb + kq * V(0f, 0.0185f, 0.053f), 0.150f, 0.024f, kq * Up);
            // cable over the back edge
            OfTube(s, new[] { kb + kq * V(0.05f, 0.010f, 0.080f), V(bx + 0.02f, T + 0.008f, front + 0.46f), V(bx - 0.02f, T + 0.006f, D * 0.5f - 0.01f), V(bx - 0.02f, T - 0.004f, D * 0.5f + 0.012f),
                V(bx - 0.025f, T - 0.22f, D * 0.5f + 0.014f), V(bx - 0.06f, T - 0.40f, D * 0.5f - 0.005f), V(bx - 0.075f, F + 0.060f, D * 0.5f - 0.004f), V(bx - 0.095f, F + 0.014f, D * 0.5f + 0.006f),
                V(bx - 0.190f, F + 0.014f, D * 0.5f + 0.012f) }, 0.004f, 5, 4, 0, 1, true);
            // letter tray with sheets in it
            float tx = W * 0.38f, tz = D * 0.5f - 0.150f;
            s.Mat(DetailMat.Host3);
            Of(s, 1, V(tx, T + 0.002f, tz), V(0.330f, 0.004f, 0.250f), 0f, Faces.Bottom);
            for (int i = -1; i <= 1; i += 2)
            {
                Of(s, 1, V(tx + i * 0.162f, T + 0.016f, tz), V(0.006f, 0.024f, 0.250f), 0.002f, Faces.Bottom);
                Of(s, 1, V(tx, T + (i > 0 ? 0.016f : 0.010f), tz + i * 0.122f), V(0.318f, i > 0 ? 0.024f : 0.012f, 0.006f), 0.002f, Faces.Bottom | Faces.Ends);
            }
            Of(s, 2, V(tx, T + 0.014f, tz), V(0.330f, 0.028f, 0.250f), 0f, Faces.Bottom, 2);
            s.Mat(DetailMat.Paint);
            for (int k = 0; k < 3; k++) Of(s, k == 2 ? 1 : 0, V(tx + r.Range(-0.008f, 0.008f), T + 0.007f + k * 0.005f, tz), V(0.210f, 0.0012f, 0.230f), Quaternion.AngleAxis(r.Range(-5f, 5f), Vector3.up), 0f, Faces.Bottom);
            // loose sheets left of the lamp, the top one with a corner up
            for (int k = 0; k < 5; k++)
            {
                var q = Quaternion.AngleAxis(r.Range(-55f, 55f), Vector3.up);
                Vector3 p = V(-W * 0.5f + 0.24f + r.Range(0f, 1f) * (W * 0.5f - 0.54f), T + 0.0012f + k * 0.0015f, r.Range(-0.18f, 0.17f) * D);
                float hw = 0.105f, hd = 0.1485f, lift = k == 4 ? 0.010f : 0f;
                Vector3 A(float a, float b, float up = 0f) => p + q * V(a, up, b);
                for (int l = 0; l <= 2 && l < s.Levels; l++)
                {
                    if (!s.Level(l) || l == 2 && k < 3) continue;
                    if (lift <= 0f || l > 0) { s.Quad(A(-hw, -hd), A(hw, -hd), A(hw, hd), A(-hw, hd), Vector3.up); continue; }
                    s.Tri(A(-hw, -hd), A(hw, -hd), A(-hw, hd), Vector3.up);
                    Vector3 c = A(hw, hd, lift);
                    s.Tri(A(hw, -hd), c, A(-hw, hd), Vector3.Cross(c - A(hw, -hd), A(-hw, hd) - A(hw, -hd)).y < 0f ? -Vector3.Cross(c - A(hw, -hd), A(-hw, hd) - A(hw, -hd)) : Vector3.Cross(c - A(hw, -hd), A(-hw, hd) - A(hw, -hd)));
                }
            }
            // a folder with a tab, and a pencil
            var fq = Quaternion.AngleAxis(r.Range(-20f, 20f), Vector3.up);
            Vector3 f = V(-W * 0.5f + 0.27f, T + 0.009f, D * 0.5f - 0.20f);
            s.Mat(DetailMat.Host2);
            Of(s, 1, f + Vector3.up * 0.0005f, V(0.240f, 0.008f, 0.320f), fq, 0.002f, Faces.Bottom);
            Of(s, 0, f + fq * V(0.126f, 0f, 0.07f), V(0.012f, 0.004f, 0.075f), fq, 0f, Faces.Left);
            s.Mat(DetailMat.Host3);
            Vector3 pen = V(-W * 0.21f, T + 0.0046f, front + 0.13f), way = Quaternion.AngleAxis(r.Range(40f, 130f), Vector3.up) * V(0f, 0f, 0.085f);
            OfRod(s, 0, pen - way, pen + way, 0.0045f, 6);
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ lockers

        /// <summary>Bank of steel lockers with doors on both faces in a frame. One stands ajar, one has lost its door and shows a coat
        /// and boots.</summary>
        private static void Lockers(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            bool longX = z.x > z.z;
            float L = longX ? z.x : z.z, D = longX ? z.z : z.x, F = -z.y * 0.5f, T = z.y * 0.5f;
            if (longX) s.At = DetailSink.Matrix(Vector3.zero, Quaternion.AngleAxis(90f, Vector3.up));
            // from here: length along z, doors to +-x
            var blue = h.Has("PaintBlue") && h.Materials[0].EndsWith("PaintBlue", System.StringComparison.Ordinal) ? DetailMat.Host : DetailMat.Host2;
            var r = new DetailRng(h.Seed);
            int n = Mathf.Max(2, Mathf.RoundToInt(L / 0.4f));
            float w = L / n, y0 = F + 0.111f, y1 = T - 0.048f, ob = y0 + 0.036f, ot = y1 - 0.012f, out_ = D * 0.5f + 0.002f, deep = D * 0.5f - 0.010f;
            int lost = (h.Seed & 1) + 1, ajar = n - 1 - (h.Seed & 1);
            int locked = r.Int(0, n), locked2 = (locked + 1 + r.Int(0, n - 1)) % n;
            s.Begin(DetailMat.DarkMetal);
            // plinth set back, an angle foot at every column line
            Of(s, 4, V(0f, (F + y0) * 0.5f, 0f), V(D - 0.06f, y0 - F, L - 0.02f), 0f, Faces.Bottom | Faces.Top);
            for (int k = 0; k <= n; k++)
            {
                float zf = Mathf.Clamp(-L * 0.5f + k * w, -L * 0.5f + 0.028f, L * 0.5f - 0.028f);
                for (int i = -1; i <= 1; i += 2)
                {
                    Of(s, 1, V(i * (D * 0.5f - 0.003f), F + 0.05f, zf), V(0.006f, 0.10f, 0.050f), 0f, Faces.Bottom);
                    Of(s, 0, V(i * (D * 0.5f - 0.019f), F + 0.003f, zf), V(0.028f, 0.006f, 0.050f), 0f, Faces.Bottom);
                }
            }
            s.Mat(blue);
            // carcass: top, bottom, ends, walls between the columns, back to back plate
            Of(s, 4, V(0f, T - 0.024f, 0f), V(D + 0.004f, 0.048f, L + 0.004f), 0.004f);
            Of(s, 2, V(0f, y0 - 0.007f, 0f), V(D - 0.01f, 0.014f, L), 0f);
            for (int k = 0; k <= n; k++)
            {
                // the end walls keep their top: the cut edge of the block over them leaves a slot
                bool end = k == 0 || k == n;
                Vector3 c = V(0f, (y0 + y1) * 0.5f, -L * 0.5f + Mathf.Clamp(k * w, 0.008f, L - 0.008f));
                Of(s, 2, c, V(2f * deep, y1 - y0, 0.016f), 0f, end ? Faces.Bottom : Faces.Top | Faces.Bottom);
                // far off they reach the doors, or one sees in past the corner
                if (end) Of(s, 4, c, V(2f * out_, y1 - y0, 0.016f), 0f, Faces.Top | Faces.Bottom, 3);
            }
            Of(s, 2, V(0f, (y0 + y1) * 0.5f, 0f), V(0.012f, y1 - y0, L - 0.03f), 0f, Faces.Top | Faces.Bottom | Faces.Front | Faces.Back);
            // seams on the top
            for (int k = 1; k < n; k++) Of(s, 0, V(0f, T + 0.0005f, -L * 0.5f + k * w), V(D - 0.02f, 0.003f, 0.008f), 0f, Faces.Bottom);
            for (int side = -1; side <= 1; side += 2)
            {
                var q = side < 0 ? West : East;
                // front frame: stiles, header, sill
                float fx = side * (D * 0.5f - 0.004f);
                Faces hid = side < 0 ? Faces.Right : Faces.Left;
                s.Mat(blue);
                for (int k = 0; k <= n; k++) Of(s, 2, V(fx, (y0 + y1) * 0.5f, Mathf.Clamp(-L * 0.5f + k * w, -L * 0.5f + 0.012f, L * 0.5f - 0.012f)), V(0.012f, y1 - y0, 0.024f), 0f, hid | (k == 0 || k == n ? Faces.Bottom : Faces.Top | Faces.Bottom));
                Of(s, 2, V(fx, (ot + y1) * 0.5f, 0f), V(0.0118f, y1 - ot, L - 0.01f), 0f, hid | Faces.Front | Faces.Back);
                Of(s, 2, V(fx, (y0 + ob) * 0.5f, 0f), V(0.0118f, ob - y0, L - 0.01f), 0f, hid | Faces.Front | Faces.Back);
                for (int k = 0; k < n; k++)
                {
                    float zc = -L * 0.5f + w * (k + 0.5f), dw = w - 0.030f, dh = ot - ob - 0.006f, mid = (ob + ot) * 0.5f;
                    bool hinge = (k & 1) == 0;
                    float way = hinge ? 1f : -1f;
                    if (side < 0 && k == lost) { OpenLocker(s, blue, zc, w, y0, y1, ob, ot, deep, out_, way, h.Seed); continue; }
                    // dark behind the gaps
                    s.Mat(DetailMat.DarkMetal);
                    OfQuad(s, 0, 4, V(side * (D * 0.5f - 0.0085f), mid, zc), w - 0.020f, ot - ob, q);
                    float turn = side < 0 && k == ajar ? 1.2f : 0f;
                    var dq = q * Quaternion.AngleAxis(-way * turn, Vector3.up);
                    Vector3 pin = V(side * (out_ - 0.005f), mid, zc) + q * V(-way * dw * 0.5f, 0f, 0f);
                    Vector3 c = pin + dq * V(way * dw * 0.5f, 0f, 0f);
                    Vector3 P(float u, float v, float d) => c + dq * V(u, v, d);
                    s.Mat(blue);
                    Of(s, 1, c, V(dw, dh, 0.010f), dq, 0.003f, turn > 0f ? Faces.None : Faces.Back);
                    OfQuad(s, 2, 2, P(0f, 0f, 0.005f), dw, dh, dq);
                    // far off the frame is gone: the doors close the whole column
                    OfQuad(s, 3, 4, V(side * out_, (y0 + y1) * 0.5f, zc), w, y1 - y0, q);
                    // pressed field, set toward the hinges
                    Of(s, 1, P(-way * 0.040f, 0f, 0.007f), V(w - 0.180f, dh - 0.420f, 0.004f), dq, 0.004f, Faces.Back);
                    // louvre hoods, five above and three below
                    float lw = w * 0.25f;
                    for (int v = 0; v < 8; v++)
                    {
                        float y = v < 5 ? dh * 0.5f - 0.048f - v * 0.030f : -dh * 0.5f + 0.130f - (v - 5) * 0.030f;
                        for (int l = 0; l < 2 && l < s.Levels; l++)
                        {
                            if (!s.Level(l)) continue;
                            s.Mat(blue);
                            Vector3 a = P(-lw, y, 0.005f), b = P(lw, y, 0.005f), a1 = P(-lw, y - 0.020f, 0.014f), b1 = P(lw, y - 0.020f, 0.014f);
                            s.Quad(a, b, b1, a1, dq * V(0f, 0.41f, 0.91f));
                            Vector3 a0 = P(-lw, y - 0.020f, 0.005f), b0 = P(lw, y - 0.020f, 0.005f);
                            s.Tri(a, a1, a0, dq * Vector3.left);
                            s.Tri(b, b1, b0, dq * Vector3.right);
                            s.Mat(DetailMat.DarkMetal);
                            s.Quad(a0, b0, b1, a1, dq * Vector3.down);
                            // the slot seen under the lip
                            if (l == 0) s.Quad(P(-lw, y - 0.0202f, 0.0052f), P(lw, y - 0.0202f, 0.0052f), P(lw, y - 0.027f, 0.0052f), P(-lw, y - 0.027f, 0.0052f), dq * Vector3.forward);
                        }
                    }
                    s.Mat(DetailMat.DarkMetal);
                    for (int v = 0; v < 2; v++) OfQuad(s, 2, 2, P(0f, dh * 0.5f - 0.075f - v * 0.070f, 0.0058f), lw * 2f, 0.026f, dq);
                    OfQuad(s, 2, 2, P(0f, -dh * 0.5f + 0.100f, 0.0058f), lw * 2f, 0.026f, dq);
                    // recessed handle: rim, dark floor, lift lever
                    float hv = F + 1.05f - mid, hu = way * (dw * 0.5f - 0.052f);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        Of(s, 1, P(hu + i * 0.029f, hv, 0.008f), V(0.012f, 0.140f, 0.006f), dq, 0f, Faces.Back);
                        Of(s, 1, P(hu, hv + i * 0.064f, 0.008f), V(0.046f, 0.012f, 0.006f), dq, 0f, Faces.Back | Faces.Ends);
                    }
                    OfQuad(s, 0, 2, P(hu, hv, 0.0056f), 0.050f, 0.120f, dq);
                    Of(s, 1, P(hu, hv + 0.006f, 0.011f), V(0.022f, 0.060f, 0.012f), dq, 0f, Faces.Back);
                    OfRod(s, 0, P(hu, hv - 0.045f, 0.005f), P(hu, hv - 0.045f, 0.012f), 0.009f, 6);
                    if (k == (side < 0 ? locked : locked2))
                    {
                        // padlock through the lever
                        Vector3 pl = P(hu, hv - 0.066f, 0.017f);
                        Vector3 X = dq * Vector3.right, Y = Vector3.up;
                        s.Mat(DetailMat.DarkMetal);
                        OfTube(s, new[] { pl + X * -0.011f, pl + X * -0.011f + Y * 0.026f, pl + Y * 0.038f, pl + X * 0.011f + Y * 0.026f, pl + X * 0.011f }, 0.0035f, 6, 4, 0, 1);
                        s.Mat(DetailMat.Paint);
                        Of(s, 1, pl + Y * -0.014f, V(0.040f, 0.035f, 0.016f), dq, 0.004f);
                    }
                    // number plate with two rivets
                    s.Mat(DetailMat.Paint);
                    Of(s, 1, P(-way * 0.040f, dh * 0.21f, 0.0098f), V(0.060f, 0.028f, 0.0015f), dq, 0f, Faces.Back);
                    s.Mat(DetailMat.DarkMetal);
                    for (int i = -1; i <= 1; i += 2) OfQuad(s, 0, 0, P(-way * 0.040f + i * 0.022f, dh * 0.21f, 0.0108f), 0.006f, 0.006f, dq * Quaternion.AngleAxis(45f, Vector3.forward));
                    OfQuad(s, 0, 0, P(-way * 0.040f, dh * 0.21f, 0.0107f), 0.022f, 0.012f, dq);
                    // three hinge knuckles
                    for (int e = -1; e <= 1; e++)
                    {
                        Vector3 k0 = pin + V(side * 0.006f, e * dh * 0.38f, 0f);
                        OfRod(s, 1, k0 + Vector3.down * 0.030f, k0 + Vector3.up * 0.030f, 0.005f, 4);
                    }
                }
            }
            // far off: the gaps between the doors and, a little nearer, the two vent patches of each door
            s.Mat(DetailMat.DarkMetal);
            for (int side = -1; side <= 1; side += 2)
            {
                var q = side < 0 ? West : East;
                float x = side * (out_ + 0.0015f), tall = ot - ob;
                for (int k = 0; k <= n; k++)
                {
                    float zz = Mathf.Clamp(-L * 0.5f + k * w, -L * 0.5f + 0.010f, L * 0.5f - 0.010f);
                    OfQuad(s, 3, 4, V(x, (ob + ot) * 0.5f, zz), k == 0 || k == n ? 0.012f : 0.018f, tall, q);
                }
                for (int k = 0; k < n; k++)
                {
                    if (side < 0 && k == lost) continue;
                    float zz = -L * 0.5f + w * (k + 0.5f);
                    for (int v = 0; v < 2; v++) OfQuad(s, 3, 3, V(x, ot - 0.075f - v * 0.070f, zz), w * 0.5f, 0.026f, q);
                    OfQuad(s, 3, 3, V(x, ob + 0.100f, zz), w * 0.5f, 0.026f, q);
                }
            }
            // ends: pressed frame with bolts, on one of them the rest of a label
            for (int i = -1; i <= 1; i += 2)
            {
                float zf = i * (L * 0.5f + 0.004f), ym = (y0 + y1) * 0.5f, hh = y1 - y0 - 0.08f, wide = D - 0.08f;
                Faces hid = i < 0 ? Faces.Front : Faces.Back;
                s.Mat(blue);
                for (int j = -1; j <= 1; j += 2)
                {
                    Of(s, 2, V(j * (wide * 0.5f - 0.015f), ym, zf), V(0.030f, hh, 0.004f), 0f, hid);
                    Of(s, 2, V(0f, ym + j * (hh * 0.5f - 0.015f), zf), V(wide - 0.06f, 0.030f, 0.004f), 0f, hid | Faces.Ends);
                }
                Of(s, 1, V(0f, ym + 0.12f, zf), V(wide - 0.06f, 0.030f, 0.004f), 0f, hid | Faces.Ends);
                s.Mat(DetailMat.DarkMetal);
                for (int k = 0; k < 6; k++)
                {
                    Vector3 p = V((k & 1) == 0 ? -(wide * 0.5f - 0.015f) : wide * 0.5f - 0.015f, ym + (k / 2 - 1) * (hh * 0.5f - 0.045f), i * (L * 0.5f + 0.006f));
                    OfRod(s, 0, p, p + V(0f, 0f, i * 0.004f), 0.006f, 6);
                }
                if (i != ((h.Seed & 2) == 0 ? -1 : 1)) continue;
                s.Mat(DetailMat.Paint);
                var lq = (i < 0 ? Front : Rear) * Quaternion.AngleAxis(r.Range(-4f, 4f), Vector3.forward);
                OfPrism(s, 0, 2, new[] { new Vector2(-0.085f, -0.055f), new Vector2(0.030f, -0.050f), new Vector2(0.088f, -0.012f), new Vector2(0.082f, 0.056f), new Vector2(-0.086f, 0.052f) }, 0.001f, V(0.02f, ym - 0.10f, i * (L * 0.5f + 0.0028f)), lq, false);
            }
            s.End();
        }

        /// <summary>The column whose door is gone, on the -x face: shelf, rod, hooks, a coat on a hanger, boots, a tin.</summary>
        private static void OpenLocker(DetailSink s, DetailMat blue, float zc, float w, float y0, float y1, float ob, float ot, float deep, float out_, float way, int seed)
        {
            var r = new DetailRng(seed, 3);
            float inw = w - 0.024f, shelf = y1 - 0.29f, rod = shelf - 0.06f;
            // the dark of the inside
            s.Mat(DetailMat.DarkMetal);
            OfQuad(s, 0, 2, V(-0.0065f, (ob + ot) * 0.5f, zc), inw, ot - ob, West);
            OfQuad(s, 3, 4, V(-out_, (y0 + y1) * 0.5f, zc), w, y1 - y0, West);
            s.Mat(blue);
            Of(s, 2, V(-deep * 0.5f, shelf, zc), V(deep - 0.02f, 0.012f, inw), 0.002f, Faces.Right | Faces.Front | Faces.Back);
            // empty hinge leaves
            float hz = zc + way * (w * 0.5f - 0.016f);
            for (int e = -1; e <= 1; e += 2) Of(s, 1, V(-(out_ + 0.001f), (ob + ot) * 0.5f + e * (ot - ob) * 0.38f, hz), V(0.006f, 0.060f, 0.014f), 0f, Faces.Right);
            s.Mat(DetailMat.DarkMetal);
            OfRod(s, 1, V(-0.16f, rod, zc - inw * 0.5f), V(-0.16f, rod, zc + inw * 0.5f), 0.008f, 6, false);
            for (int i = -1; i <= 1; i++) OfTube(s, new[] { V(-0.012f, shelf - 0.09f, zc + i * 0.11f), V(-0.055f, shelf - 0.10f, zc + i * 0.11f), V(-0.060f, shelf - 0.075f, zc + i * 0.11f) }, 0.005f, 4, 4, 0, 1, true);
            // hanger and coat
            var cq = West * Quaternion.AngleAxis(r.Range(-5f, 5f), Vector3.up);
            Vector3 top = V(-0.16f, rod - 0.055f, zc);
            OfTube(s, new[] { top + Vector3.up * 0.035f, top + Vector3.up * 0.072f, V(-0.175f, rod + 0.012f, zc) }, 0.003f, 4, 4, 0, 0);
            OfTube(s, new[] { top + cq * V(-0.150f, -0.045f, 0f), top + Vector3.up * 0.035f, top + cq * V(0.150f, -0.045f, 0f) }, 0.006f, 5, 4, 0, 1);
            s.Mat(DetailMat.DarkMetal);
            OfPrism(s, 0, 2, new[] { new Vector2(-0.045f, 0.012f), new Vector2(-0.150f, -0.050f), new Vector2(-0.125f, -0.300f), new Vector2(-0.140f, -0.680f), new Vector2(0.130f, -0.695f), new Vector2(0.122f, -0.300f), new Vector2(0.152f, -0.052f), new Vector2(0.045f, 0.012f) }, 0.070f, top, cq);
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 a = top + cq * V(i * 0.140f, -0.060f, 0.012f), b = top + cq * V(i * 0.160f, -0.60f, 0.030f);
                OfTube(s, new[] { a, Vector3.Lerp(a, b, 0.55f) + cq * V(i * 0.006f, 0f, 0.012f), b }, 0.034f, 7, 5, 4, 2, true);
                OfPrism(s, 0, 0, new[] { new Vector2(0f, 0f), new Vector2(i * 0.075f, -0.035f), new Vector2(i * 0.020f, -0.120f) }, 0.006f, top + cq * V(0f, 0.004f, 0.040f), cq, false);
            }
            // front edges of the coat and two pocket flaps
            Of(s, 0, top + cq * V(0f, -0.36f, 0.039f), V(0.026f, 0.56f, 0.007f), cq, 0f, Faces.Back);
            for (int i = -1; i <= 1; i += 2) Of(s, 0, top + cq * V(i * 0.070f, -0.46f, 0.039f), V(0.080f, 0.030f, 0.009f), cq, 0f, Faces.Back);
            // boots
            for (int i = -1; i <= 1; i += 2)
            {
                var bq = Quaternion.AngleAxis(i * 4f + r.Range(-8f, 8f), Vector3.up);
                Vector3 p = V(-0.17f, y0, zc + i * 0.068f);
                Of(s, 0, p + bq * V(0f, 0.008f, 0f), V(0.250f, 0.016f, 0.108f), bq, 0.004f, Faces.Bottom);
                Of(s, 2, p + bq * V(-0.018f, 0.048f, 0f), V(0.215f, 0.066f, 0.098f), bq, 0.028f, Faces.Bottom);
                OfRod(s, 1, p + bq * V(0.045f, 0.070f, 0f), p + bq * V(0.050f, 0.215f, 0f), 0.048f, 8);
                OfRod(s, 0, p + bq * V(0.050f, 0.213f, 0f), p + bq * V(0.0505f, 0.227f, 0f), 0.052f, 8);
            }
            // a tin on the shelf
            s.Mat(DetailMat.Paint);
            Vector3 t = V(-0.12f, shelf + 0.006f, zc + 0.07f);
            OfRod(s, 1, t, t + Vector3.up * 0.11f, 0.045f, 10);
            OfRod(s, 0, t + Vector3.up * 0.108f, t + Vector3.up * 0.118f, 0.047f, 10);
        }

        // ------------------------------------------------------------------------------------------------ chairs

        /// <summary>Rectangle with its corners cut off.</summary>
        private static Vector2[] Clipped(float w, float h, float cut)
        {
            float x = w * 0.5f, y = h * 0.5f;
            return new[] { new Vector2(-x + cut, -y), new Vector2(x - cut, -y), new Vector2(x, -y + cut), new Vector2(x, y - cut), new Vector2(x - cut, y), new Vector2(-x + cut, y), new Vector2(-x, y - cut), new Vector2(-x, -y + cut) };
        }

        /// <summary>The box of the old chair is 1.75 m high, twice a chair, and rounds stop at it: a stack of steel and ply chairs on a
        /// dolly fills it.</summary>
        private static void Chairs(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            const float seat = 0.45f, back = 0.84f, tube = 0.011f, dolly = 0.14f;
            float F = -z.y * 0.5f, stack = z.y - back - dolly, w = Mathf.Min(0.46f, z.x - 0.06f) * 0.5f, d = Mathf.Min(0.46f, z.z - 0.10f) * 0.5f;
            int n = Mathf.Max(1, Mathf.FloorToInt(stack / 0.068f) + 1);
            float pitch = n > 1 ? stack / (n - 1) : 0f, lean = 0.009f;
            var r = new DetailRng(h.Seed);
            int bare = r.Chance(0.5f) ? 4 + r.Int(0, 5) : -1;
            s.Begin(DetailMat.Host);
            // dolly: a frame of square tube on four castors
            float dx = Mathf.Min(0.25f, z.x * 0.5f - 0.04f), dz = Mathf.Min(0.28f, z.z * 0.5f - 0.04f), top = F + dolly - 0.015f;
            for (int i = -1; i <= 1; i += 2)
            {
                Of(s, 4, V(i * (dx - 0.015f), top, 0f), V(0.030f, 0.030f, dz * 2f), 0.004f);
                Of(s, 3, V(0f, top, i * (dz - 0.015f)), V(dx * 2f - 0.046f, 0.0296f, 0.030f), 0.004f, Faces.Ends);
                Of(s, 1, V(0f, top - 0.004f, i * dz * 0.33f), V(dx * 2f - 0.06f, 0.022f, 0.030f), 0f, Faces.Ends);
            }
            for (int k = 0; k < 4; k++)
            {
                Vector3 at = V(((k & 1) * 2 - 1) * (dx - 0.030f), F + 0.0375f, ((k & 2) - 1) * (dz - 0.040f));
                var q = Quaternion.AngleAxis(r.Range(-70f, 70f), Vector3.up);
                s.Mat(DetailMat.Host);
                Of(s, 2, V(at.x, F + dolly - 0.035f, at.z), V(0.060f, 0.008f, 0.060f), 0f);
                for (int i = -1; i <= 1; i += 2) Of(s, 1, at + q * V(i * 0.022f, 0.028f, 0f), V(0.005f, 0.072f, 0.040f), q);
                OfRod(s, 0, at + q * V(-0.028f, 0f, 0f), at + q * V(0.028f, 0f, 0f), 0.006f, 6);
                s.Mat(DetailMat.Host);
                OfRod(s, 3, at + q * V(-0.015f, 0f, 0f), at + q * V(0.015f, 0f, 0f), 0.0375f, 9);
                s.Mat(DetailMat.Host);
            }
            for (int k = 0; k < n; k++)
            {
                float y = F + dolly + k * pitch, off = (k - (n - 1) * 0.5f) * -lean + r.Bell() * 0.003f;
                bool top_ = k == n - 1;
                var q = Quaternion.AngleAxis(r.Bell() * 2.5f + (top_ ? 4f : 0f), Vector3.up);
                float aside = r.Bell() * 0.005f + (top_ && (h.Seed & 1) == 1 ? 0.022f : 0f);
                Vector3 P(float a, float b, float c) => V(aside, y, off) + q * V(a, b, c);
                for (int i = -1; i <= 1; i += 2)
                {
                    float x = i * w;
                    s.Mat(DetailMat.Host);
                    // front leg, seat rail and back post in one bent tube, and the rear leg
                    for (int l = 0; l < 2 && l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        var path = new[] { P(x, 0f, -d - 0.02f), P(x, seat - 0.075f, -d + 0.024f), P(x, seat - 0.030f, -d + 0.041f), P(x, seat - 0.020f, -d + 0.085f),
                            P(x, seat - 0.020f, d - 0.095f), P(x, seat - 0.006f, d - 0.052f), P(x, seat + 0.040f, d - 0.030f), P(x, back, d + 0.050f) };
                        OfSpan(s, l, path, tube, l == 0 ? 5 : 4);
                        Vector3 up = (path[7] - path[6]).normalized, side = V(tube, 0f, 0f), across = Vector3.Cross(up, side);
                        s.Quad(path[7] - side, path[7] + across, path[7] + side, path[7] - across, up);
                        OfSpan(s, l, new[] { P(x * 1.02f, 0f, d + 0.04f), P(x * 0.99f, seat - 0.021f, d - 0.096f) }, tube, 4);
                    }
                    // the rear leg ends under the seat rail
                    for (int l = 0; l < 2 && l < s.Levels; l++)
                        if (s.Level(l)) OfEnd(s, l, P(x * 0.99f, seat - 0.021f, d - 0.096f), P(x * 1.02f, 0f, d + 0.04f), P(x * 0.99f, seat - 0.021f, d - 0.096f), tube, 4);
                    // further out one stick to a leg, every end that shows closed
                    Vector3 foot_ = P(x, 0f, -d - 0.02f), knee = P(x, seat - 0.02f, -d + 0.04f), bend = P(x, seat - 0.02f, d - 0.05f), tip = P(x, back, d + 0.050f);
                    if (2 < s.Levels && s.Level(2))
                    {
                        // front leg, rail and back post in one, so nothing is open along the rail
                        OfSpan(s, 2, new[] { foot_, knee, bend, tip }, 0.013f, 4);
                        OfEnd(s, 2, tip, bend, tip, 0.013f, 4);
                        Vector3 a = P(x * 1.02f, 0f, d + 0.04f), b = P(x * 0.985f, seat - 0.030f, d - 0.10f);
                        OfSpan(s, 2, new[] { a, b }, 0.013f, 4);
                        OfEnd(s, 2, b, a, b, 0.013f, 4);
                    }
                    if (3 < s.Levels && s.Level(3))
                    {
                        OfSpan(s, 3, new[] { foot_, knee }, 0.015f, 3);
                        OfEnd(s, 3, knee, foot_, knee, 0.015f, 3);
                        OfSpan(s, 3, new[] { bend, tip }, 0.015f, 3);
                        OfEnd(s, 3, tip, bend, tip, 0.015f, 3);
                        OfEnd(s, 3, bend, bend, tip, 0.015f, 3, true);
                    }
                    if (k == 0) for (int e = -1; e <= 1; e += 2) OfRod(s, 1, P(x * (e > 0 ? 1.02f : 1f), -0.001f, e > 0 ? d + 0.04f : -d - 0.02f), P(x * (e > 0 ? 1.02f : 1f), 0.028f, e > 0 ? d + 0.037f : -d - 0.017f), 0.016f, 7);
                }
                s.Mat(DetailMat.Host);
                OfTube(s, new[] { P(-w, seat - 0.052f, -d + 0.030f), P(w, seat - 0.052f, -d + 0.030f) }, 0.009f, 5, 4, 0, 1);
                OfTube(s, new[] { P(-w, 0.20f, d - 0.012f), P(w, 0.20f, d - 0.012f) }, 0.009f, 5, 4, 0, 1);
                s.Mat(DetailMat.Host2);
                // seat of ply with its front lip turned down
                float sw = w * 2f - 0.026f, sd = d * 2f - 0.045f;
                var flat = q * Quaternion.LookRotation(Vector3.up, Vector3.forward);
                OfPrism(s, 0, 0, Clipped(sw, sd, 0.045f), 0.012f, P(0f, seat + 0.002f, -0.010f), flat);
                OfPrism(s, 1, 1, Clipped(sw, sd, 0.02f), 0.012f, P(0f, seat + 0.002f, -0.010f), flat);
                Of(s, 3, P(0f, seat + 0.002f, -0.010f), V(sw, 0.014f, sd), q, 0f, Faces.None, 2);
                var lip = q * Quaternion.AngleAxis(-28f, Vector3.right);
                OfPrism(s, 0, 0, new[] { new Vector2(-sw * 0.5f + 0.03f, -0.006f), new Vector2(sw * 0.5f - 0.03f, -0.006f), new Vector2(sw * 0.5f - 0.03f, 0.006f), new Vector2(-sw * 0.5f + 0.03f, 0.006f) },
                    0.038f, P(0f, seat - 0.0065f, -0.010f - sd * 0.5f - 0.014f), lip);
                if (k == bare) continue;
                // the back in two halves, a little toed in, so that it curves
                for (int i = -1; i <= 1; i += 2)
                {
                    var bq = q * Quaternion.LookRotation(V(i * 0.11f, 0.20f, -1f).normalized, Vector3.up);
                    Vector3 c = P(i * (w - 0.001f) * 0.5f, back - 0.094f, d + 0.020f);
                    float hw = w * 0.5f + 0.004f, hh = 0.088f;
                    OfPrism(s, 0, 1, new[] { new Vector2(-hw, -hh), new Vector2(hw, -hh), new Vector2(hw, hh - (i < 0 ? 0.04f : 0f)), new Vector2(i < 0 ? hw - 0.035f : hw - 0.001f, hh),
                        new Vector2(i < 0 ? -hw + 0.001f : -hw + 0.035f, hh), new Vector2(-hw, hh - (i < 0 ? 0f : 0.04f)) }, 0.012f, c, bq);
                    Of(s, 3, c, V(hw * 2f, hh * 2f, 0.012f), bq, 0f, Faces.None, 2);
                    if (k < n - 2) continue;
                    s.Mat(DetailMat.Host);
                    for (int e = -1; e <= 1; e += 2) OfRod(s, 0, c + bq * V(i * (hw - 0.020f), e * 0.04f, 0.005f), c + bq * V(i * (hw - 0.020f), e * 0.04f, 0.009f), 0.006f, 6);
                    s.Mat(DetailMat.Host2);
                }
            }
            if (4 < s.Levels && s.Level(4))
            {
                // a closed stack at the last level: the seats as one tapered block, the backs as one plane, two side frames
                float y0 = F + dolly, ys = y0 + seat - 0.030f, zb = (n - 1) * 0.5f * lean, lift = stack + 0.010f, slide = -(n - 1) * lean;
                s.Mat(DetailMat.Host2);
                Vector3 at = V(0f, ys, zb);
                Frustum(s, at + V(0f, 0f, -0.010f), w - 0.004f, d - 0.026f, at + V(0f, lift, slide - 0.010f), w - 0.016f, d - 0.030f);
                Frustum(s, at + V(0f, 0.020f, d + 0.012f), w, 0.008f, at + V(0f, back - seat + stack + 0.030f, slide + d + 0.028f), w, 0.008f);
                // each side frame is the bundle of front legs and that of back legs
                s.Mat(DetailMat.Host);
                for (int i = -1; i <= 1; i += 2)
                {
                    Frustum(s, V(i * w, y0, zb - d), 0.013f, 0.030f, V(i * w, ys + lift, zb + slide - d + 0.045f), 0.013f, 0.030f);
                    Frustum(s, V(i * w, y0, zb + d + 0.020f), 0.013f, 0.030f, V(i * w, ys + lift, zb + slide + d - 0.060f), 0.013f, 0.045f);
                }
            }
            s.End();
        }

        /// <summary>Closed block from a rectangle of half sizes (ax, az) round a to one of (bx, bz) round b over it, at the level in hand.</summary>
        private static void Frustum(DetailSink s, Vector3 a, float ax, float az, Vector3 b, float bx, float bz)
        {
            Vector3 A(int i, int k) => a + V(i * ax, 0f, k * az);
            Vector3 B(int i, int k) => b + V(i * bx, 0f, k * bz);
            Vector3 d = b - a;
            for (int i = -1; i <= 1; i += 2)
            {
                s.Quad(A(i, -1), A(i, 1), B(i, 1), B(i, -1), V(i * d.y, i * (ax - bx) - i * 0f, 0f).normalized);
                s.Quad(A(-1, i), A(1, i), B(1, i), B(-1, i), V(0f, -i * d.z + (az - bz), i * d.y).normalized);
            }
            s.Quad(A(-1, -1), A(1, -1), A(1, 1), A(-1, 1), Vector3.down);
            s.Quad(B(-1, -1), B(1, -1), B(1, 1), B(-1, 1), Vector3.up);
        }

        /// <summary>Closes one end of an <see cref="OfSpan"/> from <paramref name="a"/> to <paramref name="b"/> at <paramref name="at"/>.</summary>
        private static void OfEnd(DetailSink s, int level, Vector3 at, Vector3 a, Vector3 b, float radius, int sides, bool start = false)
        {
            if (!s.Level(level)) return;
            Vector3 d = (b - a).normalized, x = (Vector3.right - d * Vector3.Dot(Vector3.right, d)).normalized, y = Vector3.Cross(d, x), n = start ? -d : d;
            Vector3 C(int j) { float t = (j + 0.5f) * Mathf.PI * 2f / sides; return at + (x * Mathf.Cos(t) + y * Mathf.Sin(t)) * radius; }
            for (int j = 1; j + 1 < sides; j++) s.Tri(C(0), C(j), C(j + 1), n);
        }

        /// <summary>A bent tube at one level only.</summary>
        private static void OfSpan(DetailSink s, int level, Vector3[] p, float radius, int sides)
        {
            Vector3 x = Vector3.right;
            var ring = new int[sides];
            var last = new int[sides];
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 a = i > 0 ? (p[i] - p[i - 1]).normalized : (p[1] - p[0]).normalized;
                Vector3 b = i < p.Length - 1 ? (p[i + 1] - p[i]).normalized : a;
                Vector3 d = (a + b).normalized;
                x = (x - d * Vector3.Dot(x, d)).normalized;
                Vector3 y = Vector3.Cross(d, x);
                for (int j = 0; j < sides; j++)
                {
                    float w = (j + 0.5f) * Mathf.PI * 2f / sides;
                    Vector3 o = x * Mathf.Cos(w) + y * Mathf.Sin(w);
                    ring[j] = s.V(p[i] + o * radius, o, new Vector2(j * radius, i * 0.2f));
                }
                if (i > 0) for (int j = 0; j < sides; j++) s.Q(last[j], last[(j + 1) % sides], ring[(j + 1) % sides], ring[j]);
                (ring, last) = (last, ring);
            }
        }

        // ------------------------------------------------------------------------------------------------ workbench

        /// <summary>Workbench: thick planks with steel edges on an angle frame, a leg vice and a drawer in front, goods on the shelf below,
        /// flat tools on the top.</summary>
        private static void Bench(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            float F = -z.y * 0.5f, T = z.y * 0.5f, W = z.x, D = z.z, t = 0.060f, under = T - t, front = -D * 0.5f;
            var r = new DetailRng(h.Seed);
            s.Begin(DetailMat.Wood);
            int rows = Mathf.Max(3, Mathf.RoundToInt(D / 0.225f)), split = r.Int(0, rows);
            float cutAt = r.Range(0.24f, 0.34f) * W, st = D / rows;
            for (int l = 0; l < s.Levels && l < 3; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l), gap = e < 0.006f ? 0.005f : 0f;
                for (int k = 0; k < rows; k++)
                {
                    var one = new DetailRng(h.Seed + k, 9);
                    float zc = front + st * (k + 0.5f), y = T - t * 0.5f - one.Range(0f, 0.002f);
                    var q = Quaternion.LookRotation(Vector3.up, Vector3.back);
                    float jag = e < 0.005f ? 0.008f : 0f, cut = e < 0.0016f ? 0.004f : 0f;
                    if (k != split || l > 1) { DetailWood.Plank(s, l, V(0f, y, zc), q, V(W, st - gap, t), h.Seed + k, jag, cut, Faces.None); continue; }
                    DetailWood.Plank(s, l, V(-W * 0.5f + cutAt * 0.5f, y - 0.0015f, zc), q, V(cutAt - 0.003f, st - gap, t), h.Seed + k, jag, cut, Faces.None);
                    DetailWood.Plank(s, l, V(cutAt * 0.5f, y, zc), q, V(W - cutAt, st - gap, t), h.Seed + k + 31, jag, cut, Faces.None);
                }
            }
            // one plank of the picture over the whole top: the sheet of eight shows as a jointed deck with nails
            DetailKit.Grain(s, h.Seed, W * 0.5f, D * 0.5f, t, false);
            for (int l = 3; l < s.Levels; l++) DetailKit.One(s, l, V(0f, T - t * 0.5f, 0f), V(W, t, D), Quaternion.identity);
            s.Uv(new Vector2(1f, 1f), Vector2.zero);

            // ---- frame of angle iron
            s.Mat(DetailMat.Host2);
            float lx = W * 0.5f - 0.032f, lz = D * 0.5f - 0.032f;
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    float x = i * lx, zz = j * lz;
                    // the two flanges of the angle, corner outward
                    Of(s, 2, V(x, (F + under) * 0.5f, zz + j * 0.027f), V(0.060f, under - F, 0.006f), 0f, Faces.Top | Faces.Bottom);
                    Of(s, 2, V(x + i * 0.027f, (F + under) * 0.5f, zz - j * 0.003f), V(0.006f, under - F, 0.054f), 0f, Faces.Top | Faces.Bottom);
                    Of(s, 4, V(x, (F + under) * 0.5f, zz), V(0.056f, under - F, 0.056f), Quaternion.identity, 0f, Faces.Top | Faces.Bottom, 3);
                    Of(s, 1, V(x - i * 0.012f, F + 0.004f, zz - j * 0.012f), V(0.100f, 0.008f, 0.100f), 0.002f, Faces.Bottom);
                    OfRod(s, 0, V(x - i * 0.040f, F + 0.008f, zz - j * 0.040f), V(x - i * 0.040f, F + 0.016f, zz - j * 0.040f), 0.008f, 6);
                    OfRod(s, 0, V(x, under - 0.030f, zz + j * 0.030f), V(x, under - 0.030f, zz + j * 0.0375f), 0.008f, 6);
                    // gussets under the top rails
                    var side = new[] { new Vector2(0f, 0f), new Vector2(-i * 0.090f, 0f), new Vector2(0f, -0.090f) };
                    OfPrism(s, 0, 1, side, 0.005f, V(x - i * 0.030f, under - 0.050f, zz + j * 0.022f), Quaternion.identity);
                    var end = new[] { new Vector2(0f, 0f), new Vector2(-j * 0.090f, 0f), new Vector2(0f, -0.090f) };
                    OfPrism(s, 0, 1, end, 0.005f, V(x + i * 0.022f, under - 0.050f, zz - j * 0.030f), Quaternion.LookRotation(Vector3.left, Vector3.up));
                    for (int l = 0; l < 1; l++)
                        if (j < 0 && s.Level(l))
                        {
                            DetailKit.One(s, l, V(x, F + 0.011f, zz + j * 0.032f), V(0.052f, 0.007f, 0.005f), Quaternion.identity, Faces.Bottom);
                            DetailKit.One(s, l, V(x + i * 0.032f, F + 0.011f, zz), V(0.005f, 0.007f, 0.052f), Quaternion.identity, Faces.Bottom);
                        }
                }
            float low = F + 0.150f;
            for (int j = -1; j <= 1; j += 2)
            {
                // top rails: flange down on the outside, flange in under the planks
                Of(s, 3, V(0f, under - 0.025f, j * (D * 0.5f - 0.007f)), V(W - 0.008f, 0.050f, 0.005f), 0f);
                Of(s, 1, V(0f, under - 0.0028f, j * (D * 0.5f - 0.032f)), V(W - 0.12f, 0.005f, 0.045f), 0f, Faces.Top | Faces.Ends);
                Of(s, 3, V(j * (W * 0.5f - 0.007f), under - 0.0252f, 0f), V(0.005f, 0.0495f, D - 0.012f), 0f);
                Of(s, 1, V(j * (W * 0.5f - 0.032f), under - 0.0031f, 0f), V(0.045f, 0.005f, D - 0.12f), 0f, Faces.Top);
                // lower rails
                Of(s, 2, V(0f, low, j * (lz - 0.004f)), V(W - 0.07f, 0.040f, 0.040f), 0f, Faces.Ends);
                Of(s, 2, V(j * (lx - 0.004f), low, 0f), V(0.040f, 0.040f, D - 0.11f), 0f, Faces.Front | Faces.Back);
                // shelf lips
                Of(s, 1, V(0f, low + 0.042f, j * (D * 0.5f - 0.090f)), V(W - 0.14f, 0.030f, 0.008f), 0f, Faces.Bottom);
            }
            float shelf = low + 0.031f;
            Of(s, 4, V(0f, low + 0.020f, 0f), V(W - 0.12f, 0.022f, D - 0.17f), 0.002f);

            // ---- steel on the top: edges, end straps with coach bolts, a work plate
            s.Mat(DetailMat.DarkMetal);
            for (int j = -1; j <= 1; j += 2)
            {
                Of(s, 2, V(0f, T - 0.024f, j * (D * 0.5f - 0.0002f)), V(W + 0.002f, 0.050f, 0.0064f), 0f, j > 0 ? Faces.Back : Faces.Front);
                Of(s, 2, V(0f, T + 0.0006f, j * (D * 0.5f - 0.022f)), V(W + 0.002f, 0.003f, 0.049f), 0f, Faces.Bottom);
                Of(s, 2, V(j * (W * 0.5f - 0.032f), T + 0.0012f, 0f), V(0.060f, 0.004f, D - 0.098f), 0f, Faces.Bottom);
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 p = V(j * (W * 0.5f - 0.032f), T + 0.0032f, k * D * 0.28f);
                    OfRod(s, 1, p, p + Vector3.up * 0.005f, 0.009f, 4);
                }
            }
            for (int j = -1; j <= 1; j += 2)
            {
                OfQuad(s, 3, 4, V(0f, T - 0.0229f, j * (D * 0.5f + 0.003f)), W + 0.002f, 0.050f, j > 0 ? Rear : Front);
                OfQuad(s, 3, 4, V(0f, T + 0.0021f, j * (D * 0.5f - 0.0215f)), W + 0.002f, 0.049f, Up);
            }
            float px = -W * 0.30f;
            Of(s, 3, V(px, T + 0.002f, 0.010f), V(0.900f, 0.004f, D - 0.22f), 0.0015f, Faces.Bottom);
            for (int k = 0; k < 6; k++)
            {
                Vector3 p = V(px + (k % 3 - 1) * 0.42f, T + 0.004f, 0.010f + (k < 3 ? -1f : 1f) * (D * 0.5f - 0.13f));
                OfRod(s, 0, p, p + Vector3.up * 0.002f, 0.007f, 4);
            }

            // ---- leg vice on the front, left
            float vx = -W * 0.5f + 0.25f;
            for (int k = 0; k < 2; k++)
            {
                // fixed jaw on the bench, moving jaw on its leg
                float zz = k == 0 ? front - 0.004f : front - 0.019f, deep = k == 0 ? 0.008f : 0.014f;
                Of(s, 3, V(vx, T - 0.030f, zz), V(0.130f, 0.064f, deep), 0.002f);
                Of(s, 1, V(vx, T - 0.007f, zz + (k == 0 ? -0.004f : 0.007f)), V(0.126f, 0.016f, 0.003f), 0f);
            }
            Of(s, 3, V(vx, (F + 0.06f + T - 0.06f) * 0.5f, front - 0.015f), V(0.046f, T - 0.06f - F - 0.06f, 0.018f), 0f, Faces.Top);
            Vector3 boss = V(vx, T - 0.200f, front - 0.022f);
            OfRod(s, 2, boss + V(0f, 0f, 0.02f), boss + V(0f, 0f, -0.006f), 0.030f, 12);
            float tilt = r.Range(-0.5f, 0.5f);
            Vector3 along = V(Mathf.Cos(tilt), Mathf.Sin(tilt), 0f), bar = boss + V(0f, 0f, 0.003f), slide = along * r.Range(-0.04f, 0.04f);
            OfRod(s, 2, bar + slide - along * 0.150f, bar + slide + along * 0.150f, 0.008f, 8);
            for (int i = -1; i <= 1; i += 2) OfRod(s, 1, bar + slide + along * (i * 0.140f), bar + slide + along * (i * 0.162f), 0.0115f, 8);
            Of(s, 1, V(vx, F + 0.080f, front - 0.004f), V(0.030f, 0.020f, 0.008f), 0f);
            OfRod(s, 0, V(vx, F + 0.080f, front - 0.022f), V(vx, F + 0.080f, front - 0.028f), 0.006f, 6);

            // ---- drawer hung under the top, right of the middle
            float dx = W * 0.23f, dy = under - 0.055f - 0.075f;
            s.Mat(DetailMat.Host2);
            Of(s, 3, V(dx, dy, 0.010f), V(0.500f, 0.150f, D - 0.12f), 0.003f);
            for (int i = -1; i <= 1; i += 2) Of(s, 1, V(dx + i * 0.262f, dy + 0.055f, 0.010f), V(0.020f, 0.150f, 0.040f), 0f);
            Of(s, 2, V(dx, dy - 0.002f, front + 0.022f), V(0.470f, 0.128f, 0.028f), 0f, Faces.Front);
            s.Mat(DetailMat.DarkMetal);
            Of(s, 1, V(dx, dy + 0.012f, front - 0.004f), V(0.170f, 0.014f, 0.010f), 0f);
            for (int i = -1; i <= 1; i += 2) Of(s, 0, V(dx + i * 0.070f, dy + 0.012f, front + 0.004f), V(0.012f, 0.012f, 0.008f), 0f, Faces.Front | Faces.Back);
            OfRod(s, 1, V(dx, dy - 0.032f, front + 0.008f), V(dx, dy - 0.032f, front + 0.003f), 0.010f, 8);

            // ---- on the shelf: tool chest
            s.Mat(DetailMat.Host3);
            float cw = Mathf.Min(0.55f, W * 0.25f), cd = Mathf.Min(0.28f, D * 0.4f);
            Vector3 c = V(-W * 0.20f, shelf + 0.119f, -0.03f);
            Of(s, 4, c + V(0f, -0.004f, 0f), V(cw, 0.206f, cd), 0.006f, Faces.Bottom);
            Of(s, 3, c + V(0f, 0.114f, 0f), V(cw + 0.014f, 0.036f, cd + 0.014f), 0.008f);
            for (int i = -1; i <= 1; i += 2) Of(s, 1, c + V(0f, 0.135f, i * cd * 0.22f), V(cw - 0.04f, 0.008f, 0.036f), 0f, Faces.Bottom);
            for (int k = 0; k < 2; k++) Of(s, 2, c + V(0f, -0.060f + k * 0.085f, -cd * 0.5f - 0.004f), V(cw - 0.04f, 0.076f, 0.010f), 0f, Faces.Front);
            s.Mat(DetailMat.DarkMetal);
            for (int k = 0; k < 2; k++) Of(s, 1, c + V(0f, -0.040f + k * 0.085f, -cd * 0.5f - 0.016f), V(cw * 0.66f, 0.012f, 0.014f), 0f, Faces.Front);
            for (int i = -1; i <= 1; i += 2)
            {
                Of(s, 1, c + V(i * cw * 0.32f, 0.088f, -cd * 0.5f - 0.012f), V(0.036f, 0.050f, 0.010f), 0f, Faces.Front);
                for (int k = 0; k < 4; k++) if (((k >> 1) * 2 - 1) == i) Of(s, 0, c + V(i * (cw * 0.5f - 0.025f), -0.113f, ((k & 1) * 2 - 1) * (cd * 0.5f - 0.025f)), V(0.030f, 0.012f, 0.030f), 0f);
                Vector3 e = c + V(i * (cw * 0.5f + 0.004f), 0.050f, 0f);
                OfTube(s, new[] { e + V(0f, 0f, -0.055f), e + V(i * 0.022f, -0.006f, -0.045f), e + V(i * 0.022f, -0.006f, 0.045f), e + V(0f, 0f, 0.055f) }, 0.006f, 4, 4, 0, 1);
            }
            OfTube(s, new[] { c + V(-0.10f, 0.135f, 0f), c + V(-0.08f, 0.170f, 0f), c + V(0.08f, 0.170f, 0f), c + V(0.10f, 0.135f, 0f) }, 0.008f, 5, 4, 4, 2);

            // a jerry can
            var jq = Quaternion.AngleAxis(r.Range(-12f, 12f), Vector3.up);
            Vector3 j0 = V(W * 0.5f - 0.33f, shelf, 0.02f);
            Vector3 J(float a, float b, float e) => j0 + jq * V(a, b, e);
            s.Mat(DetailMat.Host2);
            var can = new[] { new Vector2(-0.155f, 0f), new Vector2(0.155f, 0f), new Vector2(0.1725f, 0.018f), new Vector2(0.1725f, 0.395f), new Vector2(0.140f, 0.425f), new Vector2(-0.100f, 0.425f), new Vector2(-0.1725f, 0.360f), new Vector2(-0.1725f, 0.018f) };
            OfPrism(s, 0, 2, can, 0.165f, j0, jq);
            Of(s, 4, J(0f, 0.212f, 0f), V(0.345f, 0.424f, 0.165f), jq, 0f, Faces.Bottom, 3);
            for (int i = -1; i <= 1; i += 2)
                for (int k = -1; k <= 1; k += 2)
                    Of(s, 1, J(0f, 0.205f, i * 0.0845f), V(0.350f, 0.024f, 0.006f), jq * Quaternion.AngleAxis(k * 46f, Vector3.forward), 0f, i < 0 ? Faces.Front : Faces.Back);
            for (int k = -1; k <= 1; k++) OfTube(s, new[] { J(-0.060f, 0.420f, k * 0.048f), J(-0.045f, 0.462f, k * 0.048f), J(0.085f, 0.462f, k * 0.048f), J(0.100f, 0.420f, k * 0.048f) }, 0.011f, 5, 4, 0, 1);
            s.Mat(DetailMat.DarkMetal);
            OfRod(s, 2, J(-0.135f, 0.385f, 0f), J(-0.156f, 0.412f, 0f), 0.030f, 8);
            OfRod(s, 0, J(-0.156f, 0.412f, 0f), J(-0.163f, 0.421f, 0f), 0.033f, 8);

            // paint tins and a coil of cable
            for (int k = 0; k < 3; k++)
            {
                float high = k == 2 ? 0.105f : 0.130f;
                Vector3 p = V(W * 0.180f + k * 0.125f + r.Range(-0.01f, 0.01f), shelf, (k & 1) == 0 ? -0.12f : 0.06f);
                if (k == 2) p = V(W * 0.180f + 0.012f, shelf + 0.130f, -0.118f);
                s.Mat(k == 1 ? DetailMat.Host3 : DetailMat.Host2);
                OfRod(s, 2, p, p + Vector3.up * high, 0.055f, 10);
                s.Mat(DetailMat.DarkMetal);
                OfRod(s, 1, p + Vector3.up * (high - 0.010f), p + Vector3.up * (high - 0.001f), 0.0568f, 10);
                OfRod(s, 0, p + Vector3.up * 0.001f, p + Vector3.up * 0.010f, 0.0575f, 8);
                for (int l = 0; l < 2 && l < s.Levels; l++) if (s.Level(l)) OfQuad(s, l, l, p + Vector3.up * (high + 0.0004f), 0.072f, 0.072f, Quaternion.AngleAxis(45f, Vector3.up) * Up);
                if (k == 1) OfTube(s, new[] { p + V(-0.056f, high - 0.015f, 0f), p + V(-0.045f, high + 0.020f, -0.040f), p + V(0f, high + 0.012f, -0.062f), p + V(0.045f, high + 0.020f, -0.040f), p + V(0.056f, high - 0.015f, 0f) }, 0.0025f, 4, 4, 0, 0);
            }
            s.Mat(DetailMat.Rubber);
            for (int k = 0; k < 2; k++)
            {
                var ring = new Vector3[10];
                for (int i = 0; i < ring.Length; i++) { float a = i * Mathf.PI * 2f / ring.Length; ring[i] = V(W * 0.05f + Mathf.Cos(a) * (0.14f - k * 0.008f), shelf + 0.012f + k * 0.021f, 0.07f + Mathf.Sin(a) * (0.14f - k * 0.008f)); }
                OfTube(s, ring, 0.011f, 4, 4, 4, k == 0 ? 2 : 1, false, true);
            }
            // a wooden box of boards
            var wq = Quaternion.AngleAxis(r.Range(-7f, 7f), Vector3.up);
            Vector3 b0 = V(-W * 0.5f + 0.34f, shelf, 0.03f);
            s.Mat(DetailMat.Wood);
            s.Uv(new Vector2(0.65f, 1f), Vector2.zero, true);
            Of(s, 3, b0 + V(0f, 0.088f, 0f), V(0.372f, 0.174f, 0.272f), wq, 0f, Faces.Bottom);
            for (int k = 0; k < 3; k++)
                for (int i = -1; i <= 1; i += 2)
                {
                    float y = 0.028f + k * 0.060f;
                    Of(s, 1, b0 + wq * V(0f, y, i * 0.143f), V(0.400f, 0.052f, 0.014f), wq, 0f, i < 0 ? Faces.Front : Faces.Back);
                    Of(s, 1, b0 + wq * V(i * 0.193f, y, 0f), V(0.014f, 0.052f, 0.270f), wq, 0f, i < 0 ? Faces.Right : Faces.Left);
                }
            for (int k = 0; k < 4; k++) Of(s, 1, b0 + wq * V(((k & 1) * 2 - 1) * 0.190f, 0.098f, ((k & 2) - 1) * 0.140f), V(0.034f, 0.192f, 0.034f), wq, 0f, Faces.Bottom);
            s.Uv(new Vector2(1f, 1f), Vector2.zero);

            // ---- tools lying on the top, none higher than 3 cm
            Quaternion Lie(float turn) => Quaternion.AngleAxis(turn, Vector3.up) * Quaternion.LookRotation(Vector3.up, Vector3.forward);
            s.Mat(DetailMat.DarkMetal);
            // spanners: open jaw one end, ring the other
            for (int k = 0; k < 2; k++)
            {
                var q = Lie(r.Range(-35f, 35f));
                float len = 0.11f + k * 0.03f;
                Vector3 p = V(px - 0.14f + k * 0.17f, T + 0.009f, r.Range(-0.12f, 0.08f));
                var jaw = new[] { new Vector2(-0.008f, -len), new Vector2(0.008f, -len), new Vector2(0.009f, len * 0.7f), new Vector2(0.026f, len * 0.86f), new Vector2(0.022f, len * 1.18f), new Vector2(0.009f, len * 1.14f),
                    new Vector2(0.010f, len * 0.95f), new Vector2(-0.010f, len * 0.95f), new Vector2(-0.009f, len * 1.14f), new Vector2(-0.022f, len * 1.18f), new Vector2(-0.026f, len * 0.86f), new Vector2(-0.009f, len * 0.7f) };
                DetailKit.Slab(s, jaw, 0.008f, p, q, 0f, true);
                var ring = new Vector3[7];
                for (int i = 0; i < ring.Length; i++) { float a = i * Mathf.PI * 2f / ring.Length; ring[i] = p + q * V(Mathf.Cos(a) * 0.017f, -len - 0.013f + Mathf.Sin(a) * 0.017f, 0f); }
                OfTube(s, ring, 0.0065f, 4, 4, 0, 1, false, true);
            }
            // hammer
            {
                var q = Quaternion.AngleAxis(r.Range(20f, 70f), Vector3.up);
                Vector3 p = V(W * 0.06f, T, 0.05f);
                Of(s, 2, p + q * V(0f, 0.015f, 0.150f), V(0.072f, 0.028f, 0.028f), q, 0f, Faces.Bottom);
                OfRod(s, 1, p + q * V(-0.036f, 0.015f, 0.150f), p + q * V(-0.058f, 0.015f, 0.150f), 0.012f, 8);
                OfRod(s, 0, p + q * V(0.036f, 0.015f, 0.150f), p + q * V(0.048f, 0.015f, 0.150f), 0.0155f, 10);
                s.Mat(DetailMat.Wood);
                Of(s, 2, p + q * V(0f, 0.0105f, -0.020f), V(0.026f, 0.018f, 0.310f), q, 0.006f, Faces.Bottom);
                Of(s, 0, p + q * V(0f, 0.012f, -0.135f), V(0.033f, 0.023f, 0.085f), q, 0f, Faces.Bottom);
                s.Mat(DetailMat.DarkMetal);
            }
            // file with its tang and handle
            {
                var q = Quaternion.AngleAxis(r.Range(60f, 120f), Vector3.up);
                Vector3 p = V(W * 0.33f, T + 0.004f, r.Range(-0.16f, -0.06f));
                Of(s, 1, p, V(0.022f, 0.007f, 0.230f), q, 0f, Faces.Bottom);
                Of(s, 0, p + q * V(0f, 0f, 0.130f), V(0.008f, 0.005f, 0.030f), q, 0f, Faces.Back);
                s.Mat(DetailMat.Host3);
                OfRod(s, 1, p + q * V(0f, 0.008f, 0.143f), p + q * V(0f, 0.008f, 0.240f), 0.0125f, 8);
                s.Mat(DetailMat.DarkMetal);
            }
            // hacksaw lying: bow, blade, grip
            {
                var q = Quaternion.AngleAxis(r.Range(-20f, 20f), Vector3.up);
                Vector3 p = V(W * 0.34f, T + 0.007f, 0.20f);
                Vector3 P(float a, float e) => p + q * V(a, 0f, e);
                OfTube(s, new[] { P(-0.155f, -0.045f), P(-0.150f, 0.050f), P(-0.120f, 0.062f), P(0.125f, 0.062f), P(0.150f, 0.040f), P(0.150f, -0.045f) }, 0.006f, 6, 4, 4, 2);
                Of(s, 1, P(-0.002f, -0.045f), V(0.305f, 0.002f, 0.013f), q, 0f, Faces.Bottom);
                s.Mat(DetailMat.Host3);
                Of(s, 2, P(0.190f, -0.030f), V(0.085f, 0.022f, 0.040f), q, 0f);
                s.Mat(DetailMat.DarkMetal);
            }
            // nuts and bolts, a sheet offcut
            for (int k = 0; k < 6; k++)
            {
                Vector3 p = V(px + 0.20f + r.Range(-0.09f, 0.09f), T + 0.004f, 0.17f + r.Range(-0.06f, 0.05f));
                if (k < 4) OfRod(s, 0, p, p + Vector3.up * 0.009f, 0.008f, 6);
                else OfRod(s, 0, p + V(0f, 0.005f, 0f), p + V(0f, 0.005f, 0f) + Quaternion.AngleAxis(r.Range(0f, 360f), Vector3.up) * V(0.045f, 0f, 0f), 0.005f, 6);
            }
            OfPrism(s, 0, 1, new[] { new Vector2(-0.10f, -0.05f), new Vector2(0.08f, -0.065f), new Vector2(0.115f, 0.01f), new Vector2(-0.02f, 0.07f) }, 0.003f, V(W * 0.17f, T + 0.0018f, -0.17f), Lie(r.Range(-40f, 40f)), false);
            // a rag
            {
                s.Mat(DetailMat.Host2);
                var q = Quaternion.AngleAxis(r.Range(-40f, 40f), Vector3.up);
                Vector3 p = V(-W * 0.085f, T + 0.001f, -0.14f);
                const int nx = 6, nz = 5;
                var at = new Vector3[nx + 1, nz + 1];
                var rag = new DetailRng(h.Seed, 17);
                for (int i = 0; i <= nx; i++)
                    for (int k = 0; k <= nz; k++)
                    {
                        bool rim = i == 0 || i == nx || k == 0 || k == nz;
                        float x = (i / (float)nx - 0.5f) * 0.25f + rag.Range(-0.008f, 0.008f), e = (k / (float)nz - 0.5f) * 0.19f + rag.Range(-0.008f, 0.008f);
                        at[i, k] = p + q * V(x, rim ? rag.Range(0f, 0.003f) : rag.Range(0.004f, 0.024f), e);
                    }
                for (int l = 0; l <= 2 && l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    int step = l == 0 ? 1 : l == 1 ? 2 : 3;
                    for (int i = 0; i < nx; i += step)
                        for (int k = 0; k < nz; k += step)
                        {
                            int i1 = Mathf.Min(i + step, nx), k1 = Mathf.Min(k + step, nz);
                            void Face(Vector3 a, Vector3 b, Vector3 d)
                            {
                                Vector3 m = Vector3.Cross(b - a, d - a);
                                s.Tri(a, b, d, m.y < 0f ? -m : m);
                            }
                            Face(at[i, k], at[i1, k], at[i1, k1]); Face(at[i, k], at[i1, k1], at[i, k1]);
                        }
                }
            }
            s.End();
        }
    }
}
