using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Split system condensing unit on a roof: finned coil behind a wire guard on three sides, two fans in collars under dome guards,
    /// a closed service end to the west with access panel, disconnect box and the refrigerant lines, rails on rubber pads.
    /// </summary>
    internal sealed partial class DetailMachines
    {
        private const float FanR = 0.300f;

        private static void Cooler(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            float hx = z.x * 0.5f, foot = -z.y * 0.5f, hz = z.z * 0.5f, top = z.y * 0.5f;
            float y0 = foot + 0.08f, fx = hx + 0.012f, fz = hz + 0.012f, lid = top - 0.002f;
            float low = y0 + 0.045f, high = top - 0.060f, mid = (low + high) * 0.5f, tall = high - low;
            float cx = -hx + 0.40f;                       // divider between service end and coil
            float ex = fx - 0.070f, ez = fz - 0.070f;     // inner sides of the corner posts
            var r = new DetailRng(h.Seed, 5);
            float[] fans = { -0.135f, 0.545f };

            s.Begin(DetailMat.Host3);
            DetailKit.Box(s, V(0f, (y0 + top - 0.009f) * 0.5f, 0f), V(z.x - 0.018f, top - 0.009f - y0, z.z - 0.018f), 0f);

            // ---- painted frame: base and top bands, corner posts, divider
            s.Mat(DetailMat.Host2);
            foreach (var (by, bh) in new[] { (y0 + 0.0225f, 0.045f), (high + 0.0275f, 0.055f) })
                for (int i = -1; i <= 1; i += 2)
                {
                    Of(s, 3, V(0f, by, i * (hz + 0.0005f)), V(hx * 2f + 0.020f, bh, 0.019f), 0.004f, i < 0 ? Faces.Front : Faces.Back);
                    Of(s, 3, V(i * (hx + 0.0005f), by, 0f), V(0.019f, bh, z.z - 0.018f), 0.004f, (i < 0 ? Faces.Right : Faces.Left) | Faces.Front | Faces.Back);
                }
            for (int k = 0; k < 4; k++) Of(s, 3, V(((k & 1) * 2 - 1) * (fx - 0.035f), mid, ((k & 2) - 1) * (fz - 0.035f)), V(0.070f, tall, 0.070f), 0.010f, Faces.Bottom);
            for (int i = -1; i <= 1; i += 2) Of(s, 2, V(cx, mid, i * (hz - 0.001f)), V(0.050f, tall, 0.020f), 0.004f, Faces.Top | Faces.Bottom | (i < 0 ? Faces.Front : Faces.Back));

            // ---- service end: sheets on the three sides
            float sx0 = -ex, sx1 = cx - 0.025f, panel = hz + 0.005f, end = -hx + 0.005f;
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 n = V(0f, 0f, i);
                for (int l = 0; l < 3; l++) if (s.Level(l)) s.Quad(V(sx0, low, i * panel), V(sx1, low, i * panel), V(sx1, high, i * panel), V(sx0, high, i * panel), n);
                s.Mat(DetailMat.Host3);
                if (s.Level(0))
                    foreach (float gx in new[] { sx0 + 0.0015f, sx1 - 0.0015f })
                        s.Quad(V(gx - 0.0015f, low, i * (panel + 0.001f)), V(gx + 0.0015f, low, i * (panel + 0.001f)), V(gx + 0.0015f, high, i * (panel + 0.001f)), V(gx - 0.0015f, high, i * (panel + 0.001f)), n);
                s.Mat(DetailMat.Host2);
                for (int k = 0; k < 6; k++) Screw(s, V(k < 3 ? sx0 + 0.022f : sx1 - 0.022f, mid + (k % 3 - 1) * (tall * 0.5f - 0.035f), i * panel), n, 0.016f);
            }
            // pressed vent slots low on the south sheet, each under its own small hood
            for (int k = 0; k < 12; k++)
            {
                float x = (sx0 + sx1) * 0.5f + (k % 4 - 1.5f) * 0.070f, y = low + 0.060f + k / 4 * 0.055f, f = -panel;
                if (!s.Level(0) && !s.Level(1)) break;
                for (int l = 0; l < 2; l++)
                {
                    if (!s.Level(l)) continue;
                    s.Mat(DetailMat.Host3);
                    s.Quad(V(x - 0.029f, y - 0.010f, f - 0.001f), V(x + 0.029f, y - 0.010f, f - 0.001f), V(x + 0.029f, y + 0.003f, f - 0.001f), V(x - 0.029f, y + 0.003f, f - 0.001f), V(0f, 0f, -1f));
                    s.Mat(DetailMat.Host2);
                    if (l > 0) continue;
                    Vector3 a = V(x - 0.032f, y + 0.014f, f), b = V(x + 0.032f, y + 0.014f, f), c = V(x + 0.030f, y + 0.001f, f - 0.009f), d = V(x - 0.030f, y + 0.001f, f - 0.009f);
                    s.Quad(a, b, c, d, V(0f, 0.6f, -0.8f));
                    s.Tri(a, d, V(x - 0.030f, y + 0.001f, f), V(-1f, 0f, 0f));
                    s.Tri(b, c, V(x + 0.030f, y + 0.001f, f), V(1f, 0f, 0f));
                }
            }
            CoolerWest(s, h.Seed, end, low, high, ez);

            // ---- coil: fin ridges on south, north and east, some patches crushed flat, sheet joints across
            float a0 = cx + 0.025f;
            for (int face = 0; face < 3; face++)
            {
                Vector3 n = face == 0 ? V(0f, 0f, -1f) : face == 1 ? V(0f, 0f, 1f) : V(1f, 0f, 0f);
                Vector3 along = face < 2 ? V(1f, 0f, 0f) : V(0f, 0f, 1f);
                Vector3 origin = n * (face < 2 ? hz - 0.009f : hx - 0.009f);
                float from = face < 2 ? a0 : -ez, to = face < 2 ? ex : ez;
                Vector3 P(float u, float y, float d) => origin + along * u + V(0f, y, 0f) + n * d;
                // one crushed patch a face, the east one only now and then
                float hu = r.Range(0.045f, 0.095f), hv = r.Range(0.05f, 0.13f);
                float cu = r.Range(from + hu + 0.02f, to - hu - 0.02f), cv = r.Range(low + hv + 0.04f, high - hv - 0.04f);
                if (face == 2 && r.Chance(0.5f)) hu = 0f;
                s.Mat(DetailMat.Host2);
                for (int l = 0; l < 2; l++)
                {
                    if (!s.Level(l)) continue;
                    float pitch = l == 0 ? 0.030f : 0.090f, wide = l == 0 ? 0.0055f : 0.015f;
                    int count = Mathf.FloorToInt((to - from) / pitch);
                    float step = (to - from) / count;
                    var lean = new DetailRng(h.Seed, 40 + face);
                    for (int k = 0; k < count; k++)
                    {
                        float u = from + step * (k + 0.5f);
                        void Ridge(float ua, float ya, float ub, float yb, float da = 0.007f, float db = 0.007f)
                        {
                            Vector3 ta = P(ua, ya, da), tb = P(ub, yb, db);
                            s.Quad(P(ua - wide, ya, 0f), ta, tb, P(ub - wide, yb, 0f), (n * 0.8f - along).normalized);
                            s.Quad(P(ua + wide, ya, 0f), ta, tb, P(ub + wide, yb, 0f), (n * 0.8f + along).normalized);
                        }
                        float off = Mathf.Abs(u - cu);
                        if (l > 0 || off >= hu) { Ridge(u, low, u, high); continue; }
                        float cut = hv * (1f - 0.5f * off / hu), ya = cv - cut + lean.Range(-0.02f, 0.02f), yb = cv + cut + lean.Range(-0.02f, 0.02f);
                        float push = (1f - off / hu) * 0.016f + lean.Range(0f, 0.004f), ym = (ya + yb) * 0.5f, y1 = Mathf.Lerp(ya, ym, 0.6f), y2 = Mathf.Lerp(yb, ym, 0.6f);
                        Ridge(u, low, u, ya); Ridge(u, yb, u, high);
                        Ridge(u, ya, u + push, y1, 0.007f, 0.002f); Ridge(u + push, y1, u + push, y2, 0.002f, 0.002f); Ridge(u + push, y2, u, yb, 0.002f, 0.007f);
                    }
                    s.Mat(DetailMat.Host3);
                    for (int k = 0; k < 3; k++)
                    {
                        float y = mid + (k - 1) * tall * 0.25f + 0.02f;
                        s.Quad(P(from, y - 0.003f, 0.008f), P(to, y - 0.003f, 0.008f), P(to, y + 0.003f, 0.008f), P(from, y + 0.003f, 0.008f), n);
                    }
                    s.Mat(DetailMat.Host2);
                }
                for (int l = 2; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    float pitch = l == 2 ? 0.150f : l == 3 ? 0.300f : 0.450f;
                    int count = Mathf.Max(1, Mathf.RoundToInt((to - from) / pitch));
                    float step = (to - from) / count;
                    for (int k = 0; k < count; k++)
                    {
                        float u = from + step * (k + 0.5f), w = step * 0.11f;
                        s.Quad(P(u - w, low, 0.004f), P(u + w, low, 0.004f), P(u + w, high, 0.004f), P(u - w, high, 0.004f), n);
                    }
                }
                // wire guard over the coil
                s.Mat(DetailMat.Host);
                int wires = Mathf.RoundToInt((to - from) / 0.075f);
                float ws = (to - from) / wires;
                for (int l = 0; l < 2; l++)
                {
                    if (!s.Level(l)) continue;
                    int every = l == 0 ? 1 : 2;
                    const float w = 0.003f;
                    for (int k = 1; k < wires; k += every)
                    {
                        float u = from + ws * k;
                        // one wire has been hit and stands bent
                        bool bent = face == 0 && k == 5 + (h.Seed & 6);
                        void Piece(Vector3 p, Vector3 q)
                        {
                            s.Quad(p - along * w + n * 0.017f, p + along * w + n * 0.017f, q + along * w + n * 0.017f, q - along * w + n * 0.017f, n);
                            for (int i = -1; i <= 1; i += 2) s.Quad(p + along * (i * w) + n * 0.011f, p + along * (i * w) + n * 0.017f, q + along * (i * w) + n * 0.017f, q + along * (i * w) + n * 0.011f, along * i);
                        }
                        float u0 = low - 0.008f, u1 = high + 0.008f;
                        if (bent) { Vector3 m = P(u + 0.022f, mid - 0.09f, 0.008f); Piece(P(u, u0, 0f), m); Piece(m, P(u, u1, 0f)); }
                        else Piece(P(u, u0, 0f), P(u, u1, 0f));
                    }
                }
                for (int l = 0; l < 4; l++)
                {
                    if (!s.Level(l)) continue;
                    int bars = l < 2 ? 4 : l == 2 ? 2 : 1;
                    for (int k = 0; k < bars; k++)
                    {
                        float y = bars == 4 ? low + tall * (0.17f + 0.23f * k) : bars == 2 ? low + tall * (0.3f + 0.4f * k) : mid;
                        s.Quad(P(from - 0.009f, y - 0.004f, 0.019f), P(to + 0.009f, y - 0.004f, 0.019f), P(to + 0.009f, y + 0.004f, 0.019f), P(from - 0.009f, y + 0.004f, 0.019f), n);
                        if (l > 1) continue;
                        for (int i = -1; i <= 1; i += 2) s.Quad(P(from - 0.009f, y + i * 0.004f, 0.013f), P(to + 0.009f, y + i * 0.004f, 0.013f), P(to + 0.009f, y + i * 0.004f, 0.019f), P(from - 0.009f, y + i * 0.004f, 0.019f), V(0f, i, 0f));
                    }
                }
            }

            // ---- lid with two round openings, drip lip, raised seam, screws
            s.Mat(DetailMat.Host2);
            float ly = lid;
            void Top(float x0, float x1, float z0, float z1) => s.Quad(V(x0, ly, z0), V(x1, ly, z0), V(x1, ly, z1), V(x0, ly, z1), Vector3.up);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l >= 3) { Top(-fx, fx, -fz, fz); continue; }
                float left = fans[0] - FanR, right = fans[1] + FanR;
                Top(-fx, left, -fz, fz); Top(right, fx, -fz, fz); Top(fans[0] + FanR, fans[1] - FanR, -FanR, FanR);
                Top(left, right, -fz, -FanR); Top(left, right, FanR, fz);
                int n = l < 2 ? 24 : 12;
                foreach (float x in fans)
                    for (int k = 0; k < n; k++)
                    {
                        float a = k * Mathf.PI * 2f / n, b = (k + 1) * Mathf.PI * 2f / n, m = (a + b) * 0.5f;
                        s.Tri(V(x + Mathf.Cos(a) * FanR, ly, Mathf.Sin(a) * FanR), V(x + Mathf.Cos(b) * FanR, ly, Mathf.Sin(b) * FanR),
                            V(x + Mathf.Sign(Mathf.Cos(m)) * FanR, ly, Mathf.Sign(Mathf.Sin(m)) * FanR), Vector3.up);
                    }
            }
            for (int i = -1; i <= 1; i += 2)
            {
                Of(s, 2, V(0f, top - 0.005f, i * (hz + 0.013f)), V(hx * 2f + 0.036f, 0.014f, 0.010f), 0.003f);
                Of(s, 2, V(i * (hx + 0.013f), top - 0.005f, 0f), V(0.010f, 0.014f, hz * 2f + 0.016f), 0.003f, Faces.Front | Faces.Back);
            }
            float seam = cx + 0.012f;
            Of(s, 2, V(seam, ly + 0.0035f, 0f), V(0.014f, 0.007f, fz * 2f - 0.004f), 0.002f, Faces.Bottom);
            s.Mat(DetailMat.Host);
            int gone = r.Int(0, 16);
            for (int k = 0; k < 16; k++)
            {
                Vector3 p = k < 10 ? V(-fx + 0.05f + (k % 5) * (fx * 2f - 0.10f) / 4f, ly, (k < 5 ? -1f : 1f) * (fz - 0.030f))
                    : V((k < 13 ? -1f : 1f) * (fx - 0.030f), ly, ((k - 10) % 3 - 1) * 0.29f);
                if (k < 10 && k % 5 == 1) p.x = seam - 0.045f;
                if (k != gone) Screw(s, p, Vector3.up, 0.017f);
                else { s.Mat(DetailMat.Host3); Screw(s, p - Vector3.up * 0.0015f, Vector3.up, 0.012f); s.Mat(DetailMat.Host); }
            }

            // ---- fans
            for (int f = 0; f < 2; f++) CoolerFan(s, V(fans[f], top, 0f), r.Range(0f, 120f) * Mathf.Deg2Rad, f == 1 ? r.Int(2, 5) : -1);

            // ---- base rails on rubber pads
            for (int i = -1; i <= 1; i += 2)
            {
                float rz = i * (hz - 0.022f), web = rz + i * 0.0195f, yc = foot + 0.0475f;
                s.Mat(DetailMat.Host);
                Of(s, 1, V(0f, yc, web), V(hx * 2f + 0.060f, 0.065f, 0.006f), 0f);
                for (int k = -1; k <= 1; k += 2) Of(s, 1, V(0f, yc + k * 0.0295f, rz - i * 0.003f), V(hx * 2f + 0.060f, 0.006f, 0.039f), 0f, i < 0 ? Faces.Back : Faces.Front);
                for (int l = 2; l < s.Levels; l++) DetailKit.One(s, l, V(0f, yc, rz), V(hx * 2f + 0.060f, 0.065f, 0.045f), Quaternion.identity);
                for (int k = -1; k <= 1; k += 2)
                {
                    s.Mat(DetailMat.Host3);
                    for (int l = 0; l < 2; l++) if (s.Level(l)) Disc8(s, V(k * 0.65f, yc, web + i * 0.0036f), V(0f, 0f, i), 0.020f, 8);
                    s.Mat(DetailMat.Host);
                    Screw(s, V(k * 0.855f, yc - 0.008f, web + i * 0.003f), V(0f, 0f, i), 0.022f);
                    s.Mat(DetailMat.Rubber);
                    Of(s, 2, V(k * 0.78f, foot + 0.0075f, rz), V(0.100f, 0.015f, 0.080f), 0f, Faces.Bottom);
                }
            }
            s.End();
        }

        /// <summary>West end: end sheet, screwed access panel with two pulls, plates, disconnect box, conduits, refrigerant lines.</summary>
        private static void CoolerWest(DetailSink s, int seed, float end, float low, float high, float ez)
        {
            Vector3 n = V(-1f, 0f, 0f);
            void Face(int last, float x, float y0, float y1, float z0, float z1)
            {
                for (int l = 0; l <= last && l < s.Levels; l++)
                    if (s.Level(l)) s.Quad(V(x, y0, z0), V(x, y0, z1), V(x, y1, z1), V(x, y1, z0), n);
            }
            float w = end - 0.009f, pz0 = -ez + 0.012f, pz1 = 0.120f, py0 = low + 0.020f, py1 = high - 0.020f, pc = (pz0 + pz1) * 0.5f;
            s.Mat(DetailMat.Host2);
            Face(2, end, low, high, -ez, ez);
            s.Mat(DetailMat.Host3);
            Face(2, end - 0.001f, py0 - 0.009f, py1 + 0.009f, pz0 - 0.009f, pz1 + 0.009f);
            s.Mat(DetailMat.Host2);
            Of(s, 3, V(end - 0.0045f, (py0 + py1) * 0.5f, pc), V(0.009f, py1 - py0, pz1 - pz0), 0.003f, Faces.Right);
            s.Mat(DetailMat.Host);
            for (int k = 0; k < 8; k++)
            {
                float z = k < 6 ? (k < 3 ? pz0 + 0.025f : pz1 - 0.025f) : pc;
                float y = k < 6 ? Mathf.Lerp(py0 + 0.028f, py1 - 0.028f, (k % 3) * 0.5f) : k == 6 ? py0 + 0.025f : py1 - 0.025f;
                Screw(s, V(w, y, z), n, 0.018f);
            }
            foreach (float y in new[] { 0.305f, -0.255f })
                OfTube(s, new[] { V(w + 0.002f, y, pc - 0.066f), V(w - 0.020f, y, pc - 0.048f), V(w - 0.020f, y, pc + 0.048f), V(w + 0.002f, y, pc + 0.066f) }, 0.0065f, 6, 4, 0, 1);
            // name plate and under it the wiring diagram, one corner come loose
            s.Mat(DetailMat.Host3);
            Face(1, w - 0.0005f, 0.187f, 0.283f, -0.463f, -0.307f);
            s.Mat(DetailMat.Host2);
            Of(s, 2, V(w - 0.0015f, 0.235f, -0.385f), V(0.003f, 0.090f, 0.150f), 0f, Faces.Right);
            s.Mat(DetailMat.Host);
            for (int k = 0; k < 4; k++) Screw(s, V(w - 0.003f, 0.235f + ((k & 1) * 2 - 1) * 0.032f, -0.385f + ((k & 2) - 1) * 0.062f), n, 0.009f);
            s.Mat(DetailMat.Host3);
            if (s.Level(0)) for (int k = 0; k < 3; k++) Face(0, w - 0.0032f, 0.253f - k * 0.020f, 0.261f - k * 0.020f, -0.437f, -0.437f + (k == 0 ? 0.105f : 0.072f));
            Face(1, w - 0.0004f, -0.016f, 0.141f, -0.491f, -0.269f);
            for (int l = 0; l < 2; l++)
            {
                if (!s.Level(l)) continue;
                Vector3 a = V(w - 0.0012f, -0.010f, -0.485f), b = V(w - 0.0012f, -0.010f, -0.275f), c = V(w - 0.0012f, 0.135f, -0.275f), d = V(w - 0.0012f, 0.135f, -0.485f);
                Vector3 m = V(w - 0.0012f, 0.135f, -0.330f), m2 = V(w - 0.0012f, 0.090f, -0.275f), lift = V(w - 0.022f, 0.122f, -0.285f);
                s.Mat(DetailMat.Host2);
                s.Tri(a, b, m2, n); s.Tri(a, m2, m, n); s.Tri(a, m, d, n);
                Vector3 up = Vector3.Cross(m2 - m, lift - m).normalized; if (up.x > 0f) up = -up;
                s.Tri(m, m2, lift, up);
                s.Tri(m, m2, lift, -up);
                // the ruled lines of the diagram
                s.Mat(DetailMat.Host3);
                if (l == 0) for (int k = 0; k < 5; k++) Face(0, w - 0.0018f, 0.010f + k * 0.022f, 0.013f + k * 0.022f, -0.470f + (k % 2) * 0.020f, -0.345f + (k % 3) * 0.012f);
            }
            // disconnect box with lid, lever and hinge pins
            float bz = 0.285f, by = 0.150f;
            s.Mat(DetailMat.Host2);
            Of(s, 3, V(end - 0.0125f, by, bz), V(0.025f, 0.260f, 0.180f), 0.003f, Faces.Right);
            s.Mat(DetailMat.Host3);
            Face(1, end - 0.0255f, by - 0.127f, by + 0.127f, bz - 0.087f, bz + 0.087f);
            s.Mat(DetailMat.Host2);
            Of(s, 1, V(end - 0.0275f, by, bz), V(0.005f, 0.244f, 0.164f), 0.002f, Faces.Right);
            s.Mat(DetailMat.Host);
            Of(s, 2, V(end - 0.022f, by + 0.010f, bz + 0.103f), V(0.022f, 0.030f, 0.022f), 0.002f);
            Of(s, 2, V(end - 0.028f, by - 0.030f, bz + 0.108f), V(0.012f, 0.100f, 0.022f), 0.003f);
            for (int k = -1; k <= 1; k += 2) OfRod(s, 1, V(end - 0.026f, by + k * 0.085f - 0.018f, bz - 0.091f), V(end - 0.026f, by + k * 0.085f + 0.018f, bz - 0.091f), 0.0055f, 6);
            Screw(s, V(end - 0.030f, by - 0.095f, bz), n, 0.012f);
            // flexible conduits: one into the cabinet, one down to the roof
            float cxx = end - 0.016f, under = by - 0.130f, roof = -0.549f;
            s.Mat(DetailMat.Rubber);
            OfTube(s, new[] { V(cxx, under, bz + 0.040f), V(cxx, under - 0.075f, bz + 0.040f), V(cxx + 0.004f, under - 0.110f, bz + 0.040f), V(end - 0.004f, under - 0.130f, bz + 0.040f), V(end + 0.008f, under - 0.133f, bz + 0.040f) }, 0.014f, 8, 5, 0, 1);
            OfTube(s, new[] { V(cxx, under, bz - 0.040f), V(cxx, -0.36f, bz - 0.040f), V(cxx - 0.004f, -0.45f, bz - 0.050f), V(cxx - 0.004f, roof, bz - 0.052f) }, 0.014f, 8, 5, 4, 2);
            s.Mat(DetailMat.Host);
            foreach (float dz in new[] { 0.040f, -0.040f }) OfRod(s, 1, V(cxx, under - 0.024f, bz + dz), V(cxx, under + 0.001f, bz + dz), 0.019f, 6);
            OfRod(s, 1, V(cxx - 0.004f, roof, bz - 0.052f), V(cxx - 0.004f, roof + 0.022f, bz - 0.052f), 0.019f, 6);
            // refrigerant lines: thick lagged suction, thin bare liquid, each from its service valve through a grommet
            float x = end - 0.014f, sy = -0.180f, sz = 0.445f, ly = -0.290f, lz = 0.512f;
            s.Mat(DetailMat.Rubber);
            OfTube(s, new[] { V(x, sy - 0.012f, sz), V(x, -0.420f, sz), V(x - 0.001f, -0.480f, sz + 0.006f), V(x - 0.001f, roof, sz + 0.010f) }, 0.019f, 10, 6, 4, 2, true);
            foreach (float y in new[] { -0.240f, -0.330f, -0.450f })
                OfRod(s, 0, V(x + (y < -0.4f ? 0.000f : 0f), y, sz + (y < -0.4f ? 0.003f : 0f)), V(x + (y < -0.4f ? 0.000f : 0f), y + 0.011f, sz + (y < -0.4f ? 0.002f : 0f)), 0.0207f, 10, false);
            foreach (float z in new[] { sz, lz }) DetailKit.Lathe(s, V(end, z == sz ? sy : ly, z), n, new[] { new Vector2(0.034f, 0f), new Vector2(0.031f, 0.007f), new Vector2(0.023f, 0.007f), new Vector2(0.022f, 0.001f) }, 10);
            s.Mat(DetailMat.Host);
            OfTube(s, new[] { V(end - 0.012f, ly, lz), V(x + 0.003f, ly - 0.004f, lz), V(x, ly - 0.022f, lz), V(x, roof, lz) }, 0.0065f, 6, 4, 0, 1);
            foreach (var (y, z, rad) in new[] { (sy, sz, 0.021f), (ly, lz, 0.014f) })
            {
                OfRod(s, 2, V(end, y, z), V(end - 0.027f, y, z), rad, 6);
                OfRod(s, 1, V(end - 0.026f, y, z), V(end - 0.034f, y, z), rad * 0.55f, 6);
                // service port on top
                OfRod(s, 0, V(end - 0.018f, y + rad * 0.8f, z), V(end - 0.018f, y + rad + 0.022f, z), 0.007f, 6);
            }
            Of(s, 1, V(end - 0.012f, -0.400f, lz), V(0.022f, 0.014f, 0.022f), 0f, Faces.Right);
        }

        /// <summary>Fan in its collar: black well, hub, three swept blades, dome guard of rings and ribs, max 3 cm over the old top.</summary>
        private static void CoolerFan(DetailSink s, Vector3 c, float turn, int dent)
        {
            float t = c.y;
            Vector3 P(float a, float rad, float y) => V(c.x + Mathf.Cos(a) * rad, y, c.z + Mathf.Sin(a) * rad);
            Vector3 Out(float a) => V(Mathf.Cos(a), 0f, Mathf.Sin(a));
            // band of a turned shape between (r0, y0) and (r1, y1), smooth round the turn
            void Band(int n, float r0, float y0, float r1, float y1, int low = -1)
            {
                for (int k = 0; k < n; k++)
                {
                    float a = k * Mathf.PI * 2f / n, b = (k + 1) * Mathf.PI * 2f / n;
                    float da = k == low ? -0.009f : 0f, db = (k + 1) % n == low ? -0.009f : 0f;
                    int V_(float w, float rad, float y) { Vector3 nn = Out(w) * (y1 - y0) - Vector3.up * (r1 - r0); return s.V(P(w, rad, y), nn, new Vector2(w * rad, rad + y)); }
                    s.Q(V_(a, r0, y0 + da), V_(b, r0, y0 + db), V_(b, r1, y1 + db), V_(a, r1, y1 + da));
                }
            }
            void Disc(int n, float rad, float y) { for (int k = 1; k + 1 < n; k++) s.Tri(P(0f, rad, y), P(k * Mathf.PI * 2f / n, rad, y), P((k + 1) * Mathf.PI * 2f / n, rad, y), Vector3.up); }

            s.Mat(DetailMat.Host3);
            for (int l = 0; l < s.Levels; l++)
                if (s.Level(l)) Disc(l < 2 ? 24 : l == 2 ? 12 : 8, l < 3 ? FanR : FanR - 0.010f, l < 3 ? t - 0.008f : t - 0.001f);

            s.Mat(DetailMat.Host2);
            for (int l = 0; l < 4; l++)
            {
                if (!s.Level(l)) continue;
                int n = l < 2 ? 24 : l == 2 ? 12 : 8;
                if (l < 2) { Band(n, 0.325f, t - 0.002f, 0.317f, t + 0.012f); Band(n, 0.317f, t + 0.012f, 0.302f, t + 0.016f); }
                else Band(n, 0.325f, t - 0.002f, 0.302f, t + 0.016f);
                Band(n, 0.302f, t + 0.016f, 0.296f, t - 0.008f);
            }

            // hub and blades
            s.Mat(DetailMat.Host);
            for (int l = 0; l < 3; l++)
            {
                if (!s.Level(l)) continue;
                int n = l < 2 ? 12 : 8;
                Band(n, 0.070f, t - 0.008f, 0.070f, t + 0.010f); Band(n, 0.070f, t + 0.010f, 0.062f, t + 0.016f); Disc(n, 0.062f, t + 0.016f);
                int steps = l == 0 ? 4 : 2;
                s.Mat(DetailMat.Host2);
                for (int b = 0; b < 3; b++)
                {
                    Vector3 Edge(int i, float side)
                    {
                        float u = i / (float)steps, rad = Mathf.Lerp(0.062f, 0.285f, u), chord = Mathf.Lerp(0.050f, 0.105f, Mathf.Sqrt(u));
                        float a = turn + b * Mathf.PI * 2f / 3f + u * u * 0.55f;
                        return P(a + side * chord / rad, rad, t + 0.002f + side * 0.009f);
                    }
                    for (int i = 0; i < steps; i++)
                    {
                        Vector3 p = Edge(i, -1f), q = Edge(i + 1, -1f), e = Edge(i + 1, 1f), f = Edge(i, 1f);
                        Vector3 nn = Vector3.Cross(e - p, f - q).normalized; if (nn.y < 0f) nn = -nn;
                        s.Quad(p, q, e, f, nn);
                    }
                }
                s.Mat(DetailMat.Host);
            }

            // guard: rings and ribs with a ridged section, a flat band further out
            s.Mat(DetailMat.Host2);
            float[] rr = { 0.100f, 0.148f, 0.196f, 0.244f, 0.290f }, ry = { 0.0262f, 0.0254f, 0.0236f, 0.0212f, 0.0182f };
            int[] seg = { 14, 18, 22, 24, 28 };
            const float wire = 0.0032f;
            for (int i = 0; i < 5; i++)
            {
                float y = t + ry[i];
                if (s.Level(0))
                {
                    int low = i == 3 ? dent * 3 : -1;
                    Band(seg[i], rr[i] + wire, y - wire, rr[i], y + wire * 0.6f, low); Band(seg[i], rr[i], y + wire * 0.6f, rr[i] - wire, y - wire, low);
                }
                if (s.Level(1) && i != 1) Band(16, rr[i] + wire, y, rr[i] - wire, y);
                if (s.Level(2) && (i == 2 || i == 4)) Band(12, rr[i] + 0.005f, y, rr[i] - 0.005f, y);
                if (s.Level(3) && i == 4) Band(8, rr[i] + 0.006f, y, rr[i] - 0.006f, y);
            }
            for (int l = 0; l < 3; l++)
            {
                if (!s.Level(l)) continue;
                int ribs = l < 2 ? 8 : 4;
                for (int k = 0; k < ribs; k++)
                {
                    float a = (k + 0.5f) * Mathf.PI * 2f / ribs;
                    Vector3 side = V(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * wire;
                    Vector3 p0 = P(a, 0.050f, t + 0.0272f), p1 = P(a, 0.205f, t + 0.0252f), p2 = P(a, 0.316f, t + 0.0135f);
                    void Seg(Vector3 p, Vector3 q)
                    {
                        Vector3 up = Vector3.up * (wire * 0.8f);
                        if (l > 0) { s.Quad(p - side, p + side, q + side, q - side, Vector3.up); return; }
                        for (int i = -1; i <= 1; i += 2) s.Quad(p + side * i - up, p + up, q + up, q + side * i - up, (side.normalized * i + Vector3.up * 0.8f).normalized);
                    }
                    Seg(p0, p1); Seg(p1, p2);
                }
            }
            s.Mat(DetailMat.Host);
            for (int l = 0; l < 2; l++)
            {
                if (!s.Level(l)) continue;
                Band(12, 0.052f, t + 0.022f, 0.048f, t + 0.0295f); Disc(12, 0.048f, t + 0.0295f);
            }
            for (int k = 0; k < 4; k++) Screw(s, P((k + 0.25f) * Mathf.PI * 0.5f, 0.3095f, t + 0.014f), Vector3.up, 0.015f);
        }

        /// <summary>Screw head in six triangles, near level only.</summary>
        private static void Screw(DetailSink s, Vector3 at, Vector3 n, float d)
        {
            if (!s.Level(0)) return;
            Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(n, u), tip = at + n * (d * 0.32f);
            Vector3 P(int k) => at + (u * Mathf.Cos(k * Mathf.PI / 3f) + v * Mathf.Sin(k * Mathf.PI / 3f)) * (d * 0.5f);
            for (int k = 0; k < 6; k++) s.Tri(P(k), P(k + 1), tip, (n * 1.2f + (P(k) + P(k + 1) - at * 2f).normalized).normalized);
        }

        /// <summary>Flat round spot facing n, at the level that is written now.</summary>
        private static void Disc8(DetailSink s, Vector3 c, Vector3 n, float rad, int sides)
        {
            Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(n, u);
            Vector3 P(int k) => c + (u * Mathf.Cos(k * Mathf.PI * 2f / sides) + v * Mathf.Sin(k * Mathf.PI * 2f / sides)) * rad;
            for (int k = 1; k + 1 < sides; k++) s.Tri(P(0), P(k), P(k + 1), n);
        }
    }
}
