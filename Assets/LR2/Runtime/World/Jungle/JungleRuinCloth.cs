using System;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Cloth and sacks: canvas that sags, folds, has a hem, eyelets, patches and real tears; filled sacks with a seam, creases and a tied neck.</summary>
    internal sealed partial class Ruin
    {
        private static float Pn(float a, float b) => Mathf.PerlinNoise(a + 31.7f, b + 17.3f) - 0.5f;

        /// <summary>One filled sack lying along q's x: flattened where the next one rests, creased toward the ends, one end tied off.</summary>
        public void Sack(Vector3 at, Quaternion q, float len, float high, float wide)
        {
            float ph = F(0f, 40f), sag = F(-0.014f, 0.014f), twist = F(-0.08f, 0.08f), belly = F(-0.18f, 0.18f), end = Chance(0.5f) ? 1f : -1f;
            K.Sheet((u, w) =>
            {
                float a = u * Mathf.PI * 2f, t = w * 2f - 1f, te = t * end;   // te = 1 at the tied end
                float round = Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Abs(t), 8f)), 0.3f);   // squared, slumped ends
                float neck = 1f - 0.45f * Mathf.SmoothStep(0f, 1f, (te - 0.55f) / 0.45f);
                float fat = round * (1f + belly * 0.6f * t) * (1f + 0.17f * Pn(Mathf.Cos(a) * 1.3f + ph, Mathf.Sin(a) * 1.3f + t * 2.2f));
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                float z = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), 0.45f) * wide * 0.5f * fat * (0.6f + 0.4f * neck);
                float y = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), sa > 0f ? 0.45f : 0.3f) * high * 0.5f * fat * neck;
                // the seam stands out along both sides, creases run in toward the ends
                float seam = Mathf.Abs(sa) < 0.05f ? 0.016f * round : 0f;
                z += Mathf.Sign(ca) * seam;
                float crease = Mathf.Sin(a * 5f + ph + t * 3f) * 0.018f * Mathf.SmoothStep(0f, 1f, (Mathf.Abs(t) - 0.35f) / 0.5f) * round;
                y += crease * sa; z += crease * ca;
                // two deep folds across, and the top slumped where the bag above pressed it
                y += Mathf.Sin(t * 6.5f + ph * 2f + a) * 0.010f * round * sa;
                if (sa > 0f) y -= 0.022f * Mathf.Max(0f, 1f - t * t * 3f) * sa;
                return at + q * new Vector3(t * len * 0.5f, y + sag * Mathf.Sin(t * 4.5f) + twist * t * len * z, z);
            }, 12, 9, 0f, null, true);
            // the neck: a flat tuft of the mouth, turned over and tied
            Vector3 P(float x, float y, float z) => at + q * new Vector3(x * end, y, z);
            float tip = len * 0.5f - 0.01f;
            K.Tri(P(tip, 0f, -0.02f), P(tip + 0.065f, -0.012f, -wide * 0.2f), P(tip + 0.055f, 0.022f, wide * 0.16f), q * Vector3.up);
            K.Tri(P(tip, 0f, -0.02f), P(tip + 0.055f, 0.022f, wide * 0.16f), P(tip + 0.065f, -0.012f, -wide * 0.2f), q * Vector3.down);
        }

        // the slope of a pitched canvas: sags between the two poles, bellies across, is pulled into points where the ropes hold it
        private void TentCloth(Func<float, float, float, Vector3> P, float len, float half, float ph)
        {
            Vector3 Roof(float u, float v)
            {
                float side = (u - 0.5f) * 2f, s = Mathf.Abs(side), pull = Mathf.Abs(Mathf.Sin(v * Mathf.PI * 4f));
                float y = 2.16f - 0.17f * Mathf.Sin(v * Mathf.PI) * (1f - s * 0.5f) - s * 1.27f - 0.15f * Mathf.Sin(s * Mathf.PI)
                    + 0.09f * s * s * s * pull
                    + 0.04f * s * Mathf.Sin(v * len * 11f + ph + s * 4f + 3f * Pn(u * 3f, v * 3f));
                return P(side * (1.75f - 0.16f * s * s * s * pull), y, (v - 0.5f) * len);
            }
            HungCloth(Roof, 44, 40, 4.3f, len, ph, new[] { new Vector4(0.2f, 0.72f, 0.95f, 0.14f), new Vector4(0.8f, 0.3f, 0.7f, 0.07f) });
            // the short skirt along both eaves, hanging in ripples
            K.Use(RM.Tarp);
            foreach (float e in new[] { 0f, 1f })
                K.Sheet((u, v) =>
                {
                    Vector3 top = Roof(e, u);
                    float deep = 0.22f + 0.09f * Pn(u * 14f, e * 7f + ph);
                    return top + Vector3.down * (v * deep) + (top - P(0f, 0.9f, (u - 0.5f) * len)).normalized * (Mathf.Sin(u * len * 17f + ph) * 0.035f * v);
                }, 44, 3, 0.01f, (i, j) => j == 2 && Pn(i * 0.45f, e * 3f + ph) > 0.17f);
            // one gable end hangs half closed
            K.Sheet((u, v) =>
            {
                float side = (u - 0.5f) * 2f;
                Vector3 top = Roof(u, 0.01f);
                Vector3 low = P(side * 1.6f, 0.45f + 0.5f * Mathf.Abs(side) * Mathf.Abs(side) + 0.25f * Mathf.Max(0f, side), -half + 0.03f);
                Vector3 p = Vector3.Lerp(top, low, v * (1f - 0.6f * Mathf.SmoothStep(0f, 1f, (side - 0.2f) * 2f)));
                return p + (P(0f, 0f, -1f) - P(0f, 0f, 0f)) * (Mathf.Sin(u * 31f + ph) * 0.05f * v - 0.04f * v);
            }, 30, 10, 0.01f);
            // ropes from the eyelets of the eaves to pegs
            foreach (float e in new[] { 0f, 1f })
                foreach (float v in new[] { 0.25f, 0.5f, 0.75f })
                {
                    float s = e * 2f - 1f;
                    Vector3 from = Roof(e, v), peg = P(s * 2.45f, 0.04f, (v - 0.5f) * len * 1.1f);
                    K.Use(RM.Canvas, true);
                    K.Cable(from, peg, 0.025f, 0.007f);
                    K.Use(RM.WoodDark, true);
                    K.Rod(peg + Vector3.down * 0.12f, peg + (peg - from).normalized * 0.03f + Vector3.up * 0.07f, 0.016f, 5);
                }
        }

        /// <summary>A hung sheet: f gives its shape over 0..1 by 0..1, wide and deep are its size in metres. Each tear is (u, v, length m, half width m).</summary>
        private void HungCloth(Func<float, float, Vector3> f, int nx, int ny, float wide, float deep, float ph, Vector4[] tears)
        {
            // how far inside a tear a point is (above 0: cut away); near: how close to one
            float Torn(float u, float v, out float near)
            {
                float best = -1f;
                near = 0f;
                for (int i = 0; i < tears.Length; i++)
                {
                    var t = tears[i];
                    float an = ph * 1.7f + i * 2.1f, dx = (u - t.x) * wide, dy = (v - t.y) * deep, c = Mathf.Cos(an), s = Mathf.Sin(an);
                    float along = (dx * c + dy * s) / (t.z * 0.5f), across = -dx * s + dy * c;
                    across += 0.09f * Pn(along * 2.3f + i * 5f, ph) * 2f;
                    float w = t.w * Mathf.Max(0f, 1f - along * along) * (1f + 1.3f * Pn(dx * 13f, dy * 13f + i));
                    best = Mathf.Max(best, w - Mathf.Abs(across));
                    if (Mathf.Abs(along) < 1.2f) near = Mathf.Max(near, 1f - Mathf.Clamp01((Mathf.Abs(across) - t.w) / 0.14f));
                }
                return best;
            }
            Vector3 G(float u, float v)
            {
                Vector3 p = f(u, v);
                float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                p.y += (Pn(u * wide * 2.6f + ph, v * deep * 2.6f) * 0.07f + Pn(u * wide * 7f, v * deep * 7f + ph) * 0.028f) * Mathf.Clamp01(edge * 8f + 0.25f);
                Torn(u, v, out float near);
                if (near > 0f) p += new Vector3(Pn(u * 90f, v * 90f), -Mathf.Abs(Pn(u * 37f, v * 41f)) * 1.6f, Pn(v * 83f, u * 87f)) * (0.045f * near);
                return p;
            }
            K.World();
            K.Use(RM.Tarp);
            K.Sheet(G, nx, ny, 0.012f, null, false, (i, j, k) => Torn((i + (k == 0 ? 0.67f : 0.33f)) / nx, (j + (k == 0 ? 0.33f : 0.67f)) / ny, out _) > 0f);
            // rags hanging from the edges of the tears
            for (int i = 0; i < tears.Length; i++)
            {
                var t = tears[i];
                float an = ph * 1.7f + i * 2.1f, c = Mathf.Cos(an), s = Mathf.Sin(an);
                for (int k = 0; k < 5; k++)
                {
                    float along = (k - 2) * 0.3f, half = t.w * (1f - along * along);
                    Vector2 At(float a, float a2) => new Vector2(Mathf.Clamp01(t.x + (c * a * t.z * 0.5f - s * a2) / wide), Mathf.Clamp01(t.y + (s * a * t.z * 0.5f + c * a2) / deep));
                    float sign = k % 2 == 0 ? 1f : -1f;
                    Vector2 a0 = At(along - 0.13f, sign * (half + 0.015f)), a1 = At(along + 0.13f, sign * (half + 0.015f));
                    Vector3 q0 = G(a0.x, a0.y), q1 = G(a1.x, a1.y), low = (q0 + q1) * 0.5f + new Vector3(F(-0.06f, 0.06f), -F(0.08f, 0.26f), F(-0.06f, 0.06f));
                    K.Tri(q0, q1, low, Vector3.up);
                    Vector3 off = Vector3.Cross(q1 - q0, low - q0).normalized * 0.004f;
                    K.Tri(q0 - off, low - off, q1 - off, Vector3.down);
                    K.Tri(q0 + off, q1 + off, low + off, Vector3.up);
                }
            }
            // the folded hem all round, with eyelets
            foreach (int e in new[] { 0, 1, 2, 3 })
            {
                int n = e < 2 ? nx : ny;
                var path = new Vector3[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    float s = i / (float)n;
                    path[i] = e == 0 ? G(s, 0f) : e == 1 ? G(s, 1f) : e == 2 ? G(0f, s) : G(1f, s);
                }
                K.Use(RM.Patch);
                K.Tube(path, 0.017f, 0.017f, 5, false);
                K.Use(RM.Alloy, true);
                for (int k = 0; k <= 4; k++)
                {
                    Vector3 p = path[Mathf.Clamp(Mathf.RoundToInt(k * n / 4f), 1, n - 1)];
                    var ring = new Vector3[9];
                    for (int m = 0; m <= 8; m++) ring[m] = p + new Vector3(Mathf.Cos(m * 0.785f) * 0.026f, 0.014f, Mathf.Sin(m * 0.785f) * 0.026f);
                    K.Tube(ring, 0.006f, 0.006f, 4, false);
                }
            }
            // patches sewn on, lying on the folds, their edges ragged
            K.Use(RM.Patch);
            for (int i = 0; i < 3; i++)
            {
                float u0 = F(0.12f, 0.75f), v0 = F(0.1f, 0.75f), du = F(0.25f, 0.5f) / wide, dv = F(0.22f, 0.45f) / deep;
                K.Sheet((u, v) =>
                {
                    float uu = u0 + du * (u + (v - 0.5f) * 0.18f) + Pn(v * 7f, i) * 0.012f, vv = v0 + dv * v + Pn(u * 7f, i + 3f) * 0.012f;
                    return G(uu, vv) + Vector3.up * 0.017f;
                }, 6, 6, 0.004f);
            }
        }
    }

    internal static partial class RuinMats
    {
        private static Texture2D s_hessian, s_hessianNormal, s_waxed;

        // coarse sacking: thick threads with gaps between them, dried and wet mud worked into it
        private static Material Hessian(Color tint, float smooth)
        {
            var m = Cloth(tint);
            if (s_hessian == null)
            {
                const int S = 256;
                var d = new Color32[S * S]; var n = new Color32[S * S]; var h = new float[S * S];
                var rng = new System.Random(911);
                var thick = new float[64];
                for (int i = 0; i < 64; i++) thick[i] = 0.7f + 0.3f * (float)rng.NextDouble();
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        int cx = x / 8, cy = y / 8;
                        float wx = Mathf.Sin((x % 8 + 0.5f) / 8f * Mathf.PI), wy = Mathf.Sin((y % 8 + 0.5f) / 8f * Mathf.PI);
                        bool warp = ((cx + cy) & 1) == 0;
                        float thread = warp ? wx * thick[cx] : wy * thick[32 + cy];
                        float u = x / (float)S * Mathf.PI * 2f, v = y / (float)S * Mathf.PI * 2f;
                        float mud = Mathf.PerlinNoise(Mathf.Cos(u) * 0.8f + 3f + 0.6f * Mathf.Cos(v), Mathf.Sin(u) * 0.8f + 0.6f * Mathf.Sin(v) + 8f);
                        float fine = (float)rng.NextDouble();
                        float g = (0.6f + 0.22f * thread + 0.2f * fine) * (1f - 0.5f * Mathf.Clamp01((mud - 0.45f) * 3f));
                        byte r = (byte)Mathf.Clamp(g * 255f, 0f, 255f);
                        d[y * S + x] = new Color32(r, (byte)(r * 0.96f), (byte)(r * 0.9f), 255);
                        h[y * S + x] = thread * 1.6f + fine * 0.3f;
                    }
                Normals(h, n, S);
                s_hessian = Tex("jr_hessian", S, d, false);
                s_hessianNormal = Tex("jr_hessian_n", S, n, true);
            }
            m.SetTexture("_BaseColorMap", s_hessian);
            m.SetTexture("_NormalMap", s_hessianNormal);
            m.SetTextureScale("_BaseColorMap", Vector2.one * 1.8f);
            Set(m, "_NormalScale", 1.1f);
            Set(m, "_SmoothnessRemapMin", smooth); Set(m, "_SmoothnessRemapMax", smooth);
            return m;
        }

        // waxed canvas: the weave under streaks where rain ran down, pale sun-bleached patches, mud
        private static Material Waxed(Color tint, float smooth)
        {
            var m = Cloth(tint);
            if (s_waxed == null)
            {
                const int S = 256;
                var d = new Color32[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float u = x / (float)S * Mathf.PI * 2f, v = y / (float)S * Mathf.PI * 2f;
                        float cu = Mathf.Cos(u), su = Mathf.Sin(u), cv = Mathf.Cos(v), sv = Mathf.Sin(v);
                        float blotch = Mathf.PerlinNoise(cu * 1.3f + cv + 4f, su * 1.3f + sv + 2f);
                        float streak = Mathf.PerlinNoise(cu * 6f + 11f, su * 6f + sv * 0.6f + cv * 0.4f);
                        float mud = Mathf.PerlinNoise(cu * 3.3f + cv * 2.2f + 9f, su * 3.3f + sv * 2.2f + 5f);
                        float thread = ((x / 2 + y / 2) & 1) == 0 ? 0.05f : -0.05f;
                        float g = 0.55f + (blotch - 0.5f) * 0.4f + (streak - 0.5f) * 0.28f + thread;
                        var col = new Color(g, g, g * 0.94f);
                        col = Color.Lerp(col, new Color(0.62f, 0.42f, 0.22f) * 0.7f, Mathf.Clamp01((mud - 0.58f) * 4f));
                        d[y * S + x] = col;
                    }
                s_waxed = Tex("jr_waxed", S, d, false);
            }
            m.SetTexture("_BaseColorMap", s_waxed);
            m.SetTextureScale("_BaseColorMap", Vector2.one * 0.8f);
            Set(m, "_SmoothnessRemapMin", smooth); Set(m, "_SmoothnessRemapMax", smooth);
            return m;
        }

        private static void Normals(float[] h, Color32[] n, int S)
        {
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    var nv = new Vector3(h[y * S + (x + S - 1) % S] - h[y * S + (x + 1) % S], h[(y + S - 1) % S * S + x] - h[(y + 1) % S * S + x], 1f).normalized;
                    n[y * S + x] = new Color32(255, (byte)((nv.y * 0.5f + 0.5f) * 255f), 255, (byte)((nv.x * 0.5f + 0.5f) * 255f));
                }
        }
    }
}
