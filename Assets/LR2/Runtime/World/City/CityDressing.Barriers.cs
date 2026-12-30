using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.City
{
    public static partial class CityDressing
    {
        // ------------------------------------------------------------------------------------------------ concrete walls, barriers, wire, sandbags

        private static readonly Vector2[] s_jersey = { new Vector2(-0.30f, 0f), new Vector2(0.30f, 0f), new Vector2(0.30f, 0.08f), new Vector2(0.17f, 0.34f), new Vector2(0.095f, 1.06f), new Vector2(0.075f, 1.1f), new Vector2(-0.075f, 1.1f), new Vector2(-0.095f, 1.06f), new Vector2(-0.17f, 0.34f), new Vector2(-0.30f, 0.08f) };

        /// <summary>Road barriers over the length of a plan box along x, middle at the place of the kit.</summary>
        private static void Jersey(DressKit k, float len, bool stripes)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 2f));
            float one = len / n;
            for (int i = 0; i < n; i++)
            {
                float x0 = -len * 0.5f + i * one + 0.015f, x1 = x0 + one - 0.03f, bow = k.R(-0.02f, 0.02f);
                Vector3 a = new Vector3(x0, 0f, bow), b = new Vector3(x1, 0f, -bow);
                bool cast = CityVehicles.Piece(k, "jersey", stripes ? 0 : 1 + k.I(2), Matrix4x4.TRS((a + b) * 0.5f, Quaternion.Euler(0f, (k.Chance(0.5f) ? 180f : 0f) + bow * 115f, 0f), new Vector3((x1 - x0) / 1.97f, 1f, 1f)));
                if (!cast) { k.Mat(CityMat.Concrete); k.Prism(s_jersey, a, b, Vector3.up); }
                // the slots for the fork, the loops that join them, knocked off corners
                k.Mat(DressMat.Rubber);
                foreach (float q in new[] { 0.28f, 0.72f }) k.Box(Vector3.Lerp(a, b, q) + Vector3.up * 0.045f, new Vector3(0.24f, 0.09f, 0.612f));
                k.Mat(CityMat.MetalRust);
                foreach (float y in new[] { 0.42f, 0.86f }) k.Tube(0.009f, 4, new Vector3(x1 - 0.02f, y, 0.05f), new Vector3(x1 + 0.05f, y, 0.05f), new Vector3(x1 + 0.05f, y, -0.05f), new Vector3(x1 - 0.02f, y, -0.05f));
                k.Mat(CityMat.Concrete);
                for (int j = 0; j < 3; j++) k.Bit(new Vector3(k.R(x0, x1), 0.03f, (k.Chance(0.5f) ? 1f : -1f) * k.R(0.32f, 0.42f)), new Vector3(k.R(0.04f, 0.12f), 0.05f, k.R(0.04f, 0.1f)), Quaternion.Euler(0f, k.R(0f, 360f), 0f), 0.3f);
                if (!stripes || cast) continue;
                foreach (float s in new[] { -1f, 1f })
                    k.Picture(new Vector3((x0 + x1) * 0.5f, 0.70f, s * 0.137f), new Vector2(one - 0.3f, 0.30f), Quaternion.LookRotation(new Vector3(0f, 0.105f, s)), i % 2 == 0 ? DressSheet.Sign.RedWhite : DressSheet.Sign.Hazard);
            }
        }

        /// <summary>T-walls over the length of a plan box along x: a foot, a stem that grows thinner, slots, lifting eyes, stencils.</summary>
        private static void TWall(DressKit k, float len, float high, int stencil, bool wire)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.5f));
            float one = len / n;
            for (int i = 0; i < n; i++)
            {
                float x0 = -len * 0.5f + i * one + 0.012f, x1 = x0 + one - 0.024f, h = high - k.R(0f, 0.06f), lean = k.R(-0.02f, 0.02f);
                var s = new[] { new Vector2(-0.3f, 0f), new Vector2(0.3f, 0f), new Vector2(0.3f, 0.2f), new Vector2(0.19f, 0.5f), new Vector2(0.12f + lean, h - 0.03f), new Vector2(0.09f + lean, h), new Vector2(-0.09f + lean, h), new Vector2(-0.12f + lean, h - 0.03f), new Vector2(-0.19f, 0.5f), new Vector2(-0.3f, 0.2f) };
                Vector3 a = new Vector3(x0, 0f, 0f), b = new Vector3(x1, 0f, 0f);
                bool words = stencil >= 0 && i == n / 2, cast = CityVehicles.Piece(k, "twall", words ? 1 : (i * 3 + k.I(3)) % 4, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.Euler(lean * 25f, k.Chance(0.5f) ? 180f : 0f, 0f), new Vector3((x1 - x0) / 1.476f, h / 3f, 1f)));
                if (!cast) { k.Mat(CityMat.Concrete); k.Prism(s, a, b, Vector3.up); }
                k.Mat(DressMat.Rubber); k.Box(new Vector3((x0 + x1) * 0.5f, 0.04f, 0f), new Vector3(0.36f, 0.08f, 0.612f));
                k.Mat(CityMat.MetalRust);
                foreach (float q in new[] { 0.25f, 0.75f }) { Vector3 e = Vector3.Lerp(a, b, q) + new Vector3(0f, h, -lean); k.Tube(0.011f, 4, e + new Vector3(-0.06f, -0.01f, 0f), e + new Vector3(-0.045f, 0.08f, 0f), e + new Vector3(0.045f, 0.08f, 0f), e + new Vector3(0.06f, -0.01f, 0f)); }
                // blown out patches with bars in them
                if (!cast && k.Chance(0.3f))
                {
                    float y = k.R(0.9f, h - 0.5f), side = k.Chance(0.5f) ? 1f : -1f, w = Mathf.Lerp(0.19f, 0.12f, y / h);
                    Vector3 p = new Vector3(k.R(x0 + 0.35f, x1 - 0.35f), y, side * (w + 0.002f));
                    k.Mat(DressMat.Rubble); Blob(k, p, new Vector3(0f, 0f, side), k.R(0.16f, 0.3f));
                    k.Mat(CityMat.MetalRust); for (int j = -1; j <= 1; j++) k.Tube(0.007f, 3, p + new Vector3(j * 0.09f, -0.2f, side * 0.012f), p + new Vector3(j * 0.09f + 0.01f, 0.2f, side * 0.02f));
                }
                if (words)
                    for (int e = -1; e <= 1; e += 2) k.Picture(new Vector3((x0 + x1) * 0.5f, 1.75f, e * 0.19f), new Vector2(1.5f, 0.82f), Quaternion.LookRotation(new Vector3(0f, 0.03f, e)), Stencil(stencil), DressMat.Mark);
                else if (k.Chance(cast ? 0.08f : 0.16f)) k.Picture(new Vector3((x0 + x1) * 0.5f, 1.65f, 0.172f), new Vector2(0.60f, 0.40f), Quaternion.LookRotation(new Vector3(0f, 0.03f, 1f)) * Quaternion.Euler(0f, 0f, k.R(-3f, 3f)), k.I(3) == 0 ? DressSheet.Sign.Curfew : k.I(2) == 0 ? DressSheet.Sign.NoEntry : DressSheet.Sign.Ration);
            }
            // sprayed by somebody else
            if (len > 3.5f) k.Picture(new Vector3(k.R(-len * 0.25f, len * 0.25f), 1.25f, 0.2f), new Vector2(3.0f, 0.93f), Quaternion.LookRotation(new Vector3(0f, 0.03f, 1f)), Spray(k.I(4)), DressMat.Mark);
            if (wire) Razor(k, new Vector3(-len * 0.5f, high + 0.2f, 0f), new Vector3(len * 0.5f, high + 0.2f, 0f));
        }

        private static Rect Stencil(int i) => i % 7 == 0 ? DressSheet.Mark.Num0 : i % 7 == 1 ? DressSheet.Mark.Num1 : i % 7 == 2 ? DressSheet.Mark.Num2 : i % 7 == 3 ? DressSheet.Mark.Num3 : i % 7 == 4 ? DressSheet.Mark.Keep : i % 7 == 5 ? DressSheet.Mark.Halt : DressSheet.Mark.Sealed;
        private static Rect Spray(int i) => i == 0 ? DressSheet.Mark.Spray0 : i == 1 ? DressSheet.Mark.Spray1 : i == 2 ? DressSheet.Mark.Spray2 : DressSheet.Mark.Spray3;

        /// <summary>A flat patch with a ragged edge on a wall.</summary>
        private static void Blob(DressKit k, Vector3 p, Vector3 o, float r)
        {
            Vector3 u = Vector3.Cross(o, Mathf.Abs(o.y) > 0.9f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(u, o);
            const int N = 11; var e = new Vector3[N];
            for (int i = 0; i < N; i++) { float a = i * Mathf.PI * 2f / N; e[i] = p + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * (r * k.R(0.6f, 1.15f)); }
            for (int i = 0; i < N; i++) k.Tri(p, e[i], e[(i + 1) % N], o);
        }

        /// <summary>Two coils of razor wire, pulled about.</summary>
        private static void Razor(DressKit k, Vector3 a, Vector3 b)
        {
            bool was = k.Small; k.Small = true;
            k.Mat(CityMat.MetalDark);
            float len = (b - a).magnitude; Vector3 d = (b - a) / len, side = Vector3.Cross(Vector3.up, d);
            int turns = Mathf.CeilToInt(len / 0.30f), per = 12; var path = new List<Vector3>(turns * per + 1);
            float r = 0.25f; float ph = k.R(0f, 6f);
            for (int i = 0; i <= turns * per; i++)
            {
                float u = i / (float)(turns * per), w = i * Mathf.PI * 2f / per, rr = r * (1f + 0.16f * Mathf.Sin(u * 23f + ph));
                path.Add(a + d * (u * len + 0.05f * Mathf.Sin(w * 0.5f)) + (side * Mathf.Cos(w) + Vector3.up * Mathf.Sin(w)) * rr + Vector3.up * (0.06f * Mathf.Sin(u * 13f + ph)));
            }
            k.Tube(path, 0.0075f, 3, false);
            // blades: small crosswise plates
            k.Sign(DressSheet.Sign.Silver, 1f);
            for (int i = 0; i < path.Count - 1; i += 2) { Vector3 t = (path[i + 1] - path[i]).normalized * 0.026f, o = (path[i] - (a + d * Vector3.Dot(path[i] - a, d))).normalized; Vector3 q = Vector3.Cross(t, o).normalized * 0.016f; k.Quad(path[i] - t, path[i] + q, path[i] + t, path[i] - q, o); }
            k.Small = was;
        }

        /// <summary>A tied bag of refuse, black and creased.</summary>
        private static void Sack(DressKit k, Vector3 c, float r, Quaternion q)
        {
            k.Sign(DressSheet.Sign.BagBlack, 0.7f);
            const int A = 16, B = 9; var p = new Vector3[A + 1, B + 1]; var n = new Vector3[A + 1, B + 1]; float s0 = k.R(0f, 6f), s1 = k.R(0f, 6f), s2 = k.R(0f, 6f);
            for (int i = 0; i <= A; i++)
                for (int j = 0; j <= B; j++)
                {
                    float a = i * Mathf.PI * 2f / A, v = j / (float)B, y = -0.62f + 1.5f * v, w = Mathf.Sin(Mathf.PI * Mathf.Pow(v, 0.72f)); if (j == B) w = 0.10f; if (j == 0) w = 0.55f;
                    float crease = 1f + 0.09f * Mathf.Sin(a * 3f + s0 + v * 3f) + 0.06f * Mathf.Sin(a * 7f + s1 - v * 4f) + 0.05f * v * Mathf.Sin(a * 11f + s2);
                    p[i, j] = new Vector3(Mathf.Cos(a) * w * crease, y * (1f + 0.05f * Mathf.Sin(a * 2f + s2)), Mathf.Sin(a) * w * crease * 0.9f) * r;
                }
            for (int i = 0; i <= A; i++)
                for (int j = 0; j <= B; j++)
                {
                    Vector3 du = p[(i + 1) % A, j] - p[(i + A - 1) % A, j], dv = p[i, Mathf.Min(B, j + 1)] - p[i, Mathf.Max(0, j - 1)], m = Vector3.Cross(dv, du).normalized;
                    n[i, j] = q * (Vector3.Dot(m, p[i, j]) < 0f ? -m : m);
                }
            for (int i = 0; i < A; i++) for (int j = 0; j < B; j++)
                k.Quad(c + q * p[i, j], c + q * p[i + 1, j], c + q * p[i + 1, j + 1], c + q * p[i, j + 1], n[i, j], n[i + 1, j], n[i + 1, j + 1], n[i, j + 1]);
            k.Lathe(c + q * new Vector3(0f, r * 0.86f, 0f), q * Vector3.up, new[] { new Vector2(r * 0.10f, 0f), new Vector2(r * 0.09f, r * 0.10f), new Vector2(r * 0.30f, r * 0.42f) }, 7);
        }

        /// <summary>A filled bag that lies in a wall: flat below and above, round at the ends.</summary>
        private static void Bag(DressKit k, Vector3 c, Vector3 size, Quaternion q, int which = -1)
        {
            if (CityVehicles.Piece(k, "bag", which >= 0 ? which : k.I(5), Matrix4x4.TRS(c, q * Quaternion.Euler(0f, which < 0 && k.Chance(0.5f) ? 180f : 0f, 0f), new Vector3(size.x / 0.545f, size.y / 0.158f, size.z / 0.335f)))) return;
            k.Mat(DressMat.Burlap);
            const int A = 8, B = 5; Vector3 h = size * 0.5f; var p = new Vector3[A + 1, B + 1];
            float P(float x, float e) => Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), e);
            float dent = k.R(-0.12f, 0.12f), ph = k.R(0f, 6f);
            for (int i = 0; i <= A; i++)
                for (int j = 0; j <= B; j++)
                {
                    float a = i * Mathf.PI * 2f / A, b = (j / (float)B - 0.5f) * Mathf.PI, cb = P(Mathf.Cos(b), 0.55f);
                    var v = new Vector3(P(Mathf.Cos(a), 0.55f) * cb * h.x, P(Mathf.Sin(b), 0.6f) * h.y, P(Mathf.Sin(a), 0.6f) * cb * h.z);
                    v.y -= h.y * dent * Mathf.Cos(a * 2f + ph); p[i, j] = v;
                }
            Vector3 N(int i, int j) { Vector3 v = p[i, j]; return q * new Vector3(v.x / (h.x * h.x) * 0.6f, v.y / (h.y * h.y), v.z / (h.z * h.z)).normalized; }
            for (int i = 0; i < A; i++)
                for (int j = 0; j < B; j++)
                    k.Quad(c + q * p[i, j], c + q * p[i + 1, j], c + q * p[i + 1, j + 1], c + q * p[i, j + 1], N(i, j), N(i + 1, j), N(i + 1, j + 1), N(i, j + 1));
        }

        private static void Sandbags(DressKit k, float len, float deep, float high)
        {
            k.Mat(DressMat.Burlap);
            const float H = 0.158f; int rows = Mathf.RoundToInt(high / H);
            for (int r = 0; r < rows; r++)
            {
                float shrink = r * 0.03f, l = len - shrink; int n = Mathf.RoundToInt(l / 0.5f);
                for (int row = 0; row < 2; row++)
                    for (int i = 0; i < n; i++)
                    {
                        if (r == rows - 1 && k.Chance(0.22f)) continue;
                        float x = -l * 0.5f + (i + 0.5f + (r % 2 == 0 ? 0f : 0.25f) - 0.12f) * l / n, z = (row == 0 ? -1f : 1f) * (deep * 0.25f - shrink * 0.2f);
                        Bag(k, new Vector3(Mathf.Clamp(x, -len * 0.5f + 0.24f, len * 0.5f - 0.24f), (r + 0.5f) * H, z), new Vector3(l / n * 1.06f, H * 1.16f, deep * 0.52f), Quaternion.Euler(k.R(-4f, 4f), k.R(-8f, 8f), k.R(-4f, 4f)), row == 1 && (i == 1 && r == 1 || i == n - 1 && r == 3) ? 5 : -1);
                    }
            }
            Bag(k, new Vector3(len * 0.35f, 0.075f, deep * 0.5f + 0.18f), new Vector3(0.52f, 0.15f, 0.32f), Quaternion.Euler(0f, 24f, 0f));
            Bag(k, new Vector3(-len * 0.42f, 0.07f, -deep * 0.5f - 0.24f), new Vector3(0.50f, 0.13f, 0.33f), Quaternion.Euler(0f, -38f, 4f), 5);
            // what ran out of the torn ones
            CityVehicles.Piece(k, "spill", 0, Matrix4x4.Translate(new Vector3(-len * 0.5f + len * 0.27f, 0.004f, deep * 0.5f - 0.03f)));
            CityVehicles.Piece(k, "spill", 1, Matrix4x4.TRS(new Vector3(-len * 0.30f, 0.004f, -deep * 0.5f - 0.10f), Quaternion.Euler(0f, 200f, 0f), new Vector3(0.8f, 0.8f, 0.8f)));
        }

        private static void Barriers(CityContext c, DressKit k)
        {
            for (int h = 0; h < 2; h++)
            {
                Spot(k, h, -20f, 0.15f, -36.7f); TWall(k, 4f, 3f, 1 + h, true);
                Spot(k, h, -17f, 0.15f, -43.7f); TWall(k, 6f, 3f, 4, true);
                Spot(k, h, 6f, 0f, -43.7f); TWall(k, 18f, 3f, 5, true);
                Spot(k, h, -1.6f, 0f, -2.3f); TWall(k, 5.2f, 2.4f, 0 + h * 3, false);
                Spot(k, h, -2.5f, 0f, -11.7f); Jersey(k, 4f, true);
                Spot(k, h, 6.25f, 0f, -17.7f); Jersey(k, 2.5f, false);
                Spot(k, h, -7.5f, 0f, -32.7f); Jersey(k, 3f, true);
                Spot(k, h, 18f, 0.15f, -41.7f); Jersey(k, 4f, false);
                Spot(k, h, 12f, 0f, -3.3f); Jersey(k, 2.8f, true);
                Spot(k, h, -11f, 0.15f, -6.9f); Sandbags(k, 2.8f, 0.8f, 1.1f);
                Spot(k, h, -41.25f, 0.15f, -16.65f); Sandbags(k, 2.5f, 0.7f, 1.1f);
                Spot(k, h, -37.7f, 5f, -1.5f, 90f); TWall(k, 2.4f, 2.4f, 2 + h, false);
                Spot(k, h, -17.3f, 5f, -0.95f, 90f); Jersey(k, 2.7f, true);
                // the ends of the streets
                Spot(k, h, 0f, 0f, -47.7f); TWall(k, 30f, 3.2f, 6, true);
                Spot(k, h, -43.7f, 0f, -4.5f, 90f); TWall(k, 9f, 3.2f, 2, true);
                Spot(k, h, 43.7f, 0f, -4.5f, -90f); TWall(k, 9f, 3.2f, 3, true);
                // wire on the brick walls of the lots
                Spot(k, h, 0f, 0f, 0f);
                Razor(k, new Vector3(-23f, 4.88f, -47.8f), new Vector3(-15f, 4.88f, -47.8f));
                Razor(k, new Vector3(15f, 4.88f, -47.8f), new Vector3(43.8f, 4.88f, -47.8f));
                Razor(k, new Vector3(-43.8f, 4.88f, -34f), new Vector3(-43.8f, 4.88f, -9f));
                Razor(k, new Vector3(43.8f, 4.88f, -47.6f), new Vector3(43.8f, 4.88f, -9f));
                Planters(k, h);
                Gate(k, h);
                Rails(k, h);
            }
        }

        private static void Planters(DressKit k, int h)
        {
            void Tub(float w, float d)
            {
                const float H = 1.1f, T = 0.12f;
                bool cast = false; int many = Mathf.Max(1, Mathf.RoundToInt(w / 2f)); float one = w / many;
                foreach (float s in new[] { -1f, 1f })
                {
                    for (int i = 0; i < many; i++) cast = CityVehicles.Piece(k, "slab", (i + (s > 0f ? 1 : 0)) % 2, Matrix4x4.TRS(new Vector3(-w * 0.5f + (i + 0.5f) * one, 0f, s * (d - T) * 0.5f), Quaternion.Euler(0f, s > 0f ? 0f : 180f, 0f), new Vector3(one / 2f, 1f, 1f)));
                    if (cast) CityVehicles.Piece(k, "slab", s > 0f ? 0 : 1, Matrix4x4.TRS(new Vector3(s * (w - T) * 0.5f, 0f, 0f), Quaternion.Euler(0f, s * 90f, 0f), new Vector3((d - 2f * T + 0.02f) / 2f, 0.995f, 0.98f)));
                }
                k.Mat(CityMat.Concrete);
                if (!cast) foreach (float s in new[] { -1f, 1f })
                {
                    k.Box(new Vector3(0f, H * 0.5f, s * (d - T) * 0.5f), new Vector3(w, H, T), 0.02f);
                    k.Box(new Vector3(s * (w - T) * 0.5f, H * 0.5f, 0f), new Vector3(T, H, d - 2f * T), 0.02f);
                }
                k.Mat(DressMat.Rubble); Heap(k, new Vector3(0f, H - 0.2f, 0f), (w - T) * 0.5f, (d - T) * 0.5f, 0.16f, 0.10f, true);
            }
            Spot(k, h, 3f, 0f, -34f); Tub(2f, 2f); Tree(k, new Vector3(0f, 0.9f, 0f), 3.9f);
            Spot(k, h, 36f, 0.15f, -16.6f); Tub(4f, 0.8f); Tree(k, new Vector3(-0.9f, 0.9f, 0f), 2.2f); Tree(k, new Vector3(1.1f, 0.9f, 0f), 1.1f);
        }

        /// <summary>A tree the fires have been through.</summary>
        private static void Tree(DressKit k, Vector3 foot, float high)
        {
            k.Mat(DressMat.Rubber);
            void Grow(Vector3 a, Vector3 way, float len, float r, int depth)
            {
                var p = new List<Vector3> { a }; Vector3 q = a, d = way;
                for (int i = 0; i < 3; i++) { d = (d + new Vector3(k.R(-0.2f, 0.2f), 0.06f, k.R(-0.2f, 0.2f))).normalized; q += d * len / 3f; p.Add(q); }
                k.Tube(p, r, depth == 0 ? 8 : 4, false); if (depth == 0) k.Tube(r * 1.5f, 8, a - Vector3.up * 0.1f, a + Vector3.up * 0.25f);
                if (depth > 2) return;
                int n = depth == 0 ? 4 : 3;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)n * 0.5f + 0.5f; Vector3 b = Vector3.Lerp(a, q, t);
                    Grow(b, (d + Quaternion.Euler(0f, k.R(0f, 360f), 0f) * Vector3.forward * k.R(0.6f, 1.1f)).normalized, len * k.R(0.42f, 0.62f), r * 0.45f, depth + 1);
                }
            }
            Grow(foot, Vector3.up, high * 0.55f, 0.013f * high + 0.012f, 0);
        }

        /// <summary>The checkpoint: two posts, a beam with a display, an arm that stands open, a scanner.</summary>
        private static void Gate(DressKit k, int h)
        {
            Spot(k, h, -6.2f, 0f, -43.7f);
            k.Mat(CityMat.MetalDark);
            foreach (float x in new[] { -3f, 3.05f }) { k.Box(new Vector3(x, 2.3f, 0f), new Vector3(0.2f, 4.6f, 0.2f), 0.02f); k.Box(new Vector3(x, 0.17f, 0f), new Vector3(0.4f, 0.05f, 0.4f)); k.Sign(DressSheet.Sign.Hazard, 0.9f); k.Box(new Vector3(x, 1.0f, 0f), new Vector3(0.212f, 0.5f, 0.212f)); k.Mat(CityMat.MetalDark); }
            foreach (float y in new[] { 3.0f, 4.75f }) k.Box(new Vector3(0f, y, -0.04f), new Vector3(6.3f, 0.12f, 0.12f), 0.01f);
            for (int i = 0; i < 6; i++) k.Beam(new Vector3(-3f + i, i % 2 == 0 ? 3f : 4.75f, -0.10f), new Vector3(-2f + i, i % 2 == 0 ? 4.75f : 3f, -0.10f), 0.05f, 0.05f);
            k.Sign(DressSheet.Sign.RedWhite, 1.1f); k.Beam(new Vector3(-2.85f, 1.05f, 0.18f), new Vector3(-1.9f, 5.1f, 0.18f), 0.1f, 0.05f);
            k.Picture(new Vector3(-2.99f, 2.0f, 0.112f), new Vector2(0.6f, 0.4f), Quaternion.identity, DressSheet.Sign.Check);
            foreach (float x in new[] { -2.4f, 2.4f }) { k.Mat(CityMat.MetalDark); k.Box(new Vector3(x, 5.0f, 0.1f), new Vector3(0.44f, 0.32f, 0.2f), Quaternion.Euler(35f, 0f, 0f), 0.03f); k.Mat(DressMat.Lamp); k.Box(new Vector3(x, 4.93f, 0.2f), new Vector3(0.36f, 0.24f, 0.02f), Quaternion.Euler(35f, 0f, 0f)); }
        }

        /// <summary>The way down to the station: iron fence, two globes, the sign over the steps; and the fence of the deck.</summary>
        private static void Rails(DressKit k, int h)
        {
            Spot(k, h, 12f, 0.15f, -20f);
            Fence(k, new Vector3(-1.55f, 0f, -3.05f), new Vector3(-1.55f, 0f, 3f), true); Fence(k, new Vector3(1.55f, 0f, -3.05f), new Vector3(1.55f, 0f, 3f), false); Fence(k, new Vector3(-1.5f, 0f, -3.05f), new Vector3(1.5f, 0f, -3.05f), false);
            foreach (float x in new[] { -1.55f, 1.55f })
            {
                k.Sign(DressSheet.Sign.Green, 0.8f);
                k.Lathe(new Vector3(x, 0f, 3f), Vector3.up, new[] { new Vector2(0.13f, 0f), new Vector2(0.13f, 0.12f), new Vector2(0.08f, 0.2f), new Vector2(0.055f, 0.4f), new Vector2(0.045f, 2.9f), new Vector2(0.075f, 2.95f), new Vector2(0.11f, 3.02f), new Vector2(0.11f, 3.06f) }, 10);
                bool dead = x < 0f == (h == 0);
                if (dead) { k.Mat(DressMat.Pane); k.Lathe(new Vector3(x, 3.05f, 3f), Vector3.up, new[] { new Vector2(0.10f, 0f), new Vector2(0.19f, 0.09f), new Vector2(0.205f, 0.19f) }, 12); continue; }
                // green below and milky above, as they are
                Vector2[] Ball(float a, float b) { var o = new Vector2[5]; for (int i = 0; i < 5; i++) { float t = Mathf.Lerp(a, b, i / 4f); o[i] = new Vector2(Mathf.Max(0.001f, Mathf.Sin(t) * 0.21f), 0.2f - Mathf.Cos(t) * 0.21f); } return o; }
                k.Mat(DressMat.LampGreen); k.Lathe(new Vector3(x, 3.05f, 3f), Vector3.up, Ball(0.5f, 1.62f), 14);
                k.Sign(DressSheet.Sign.White, 1f); k.Lathe(new Vector3(x, 3.05f, 3f), Vector3.up, Ball(1.62f, 3.13f), 14);
            }
            k.Mat(CityMat.MetalDark); k.Box(new Vector3(0f, 2.62f, 3f), new Vector3(3.02f, 0.52f, 0.07f), 0.015f);
            k.Picture(new Vector3(0f, 2.62f, 3.04f), new Vector2(2.92f, 0.46f), Quaternion.identity, DressSheet.Sign.Subway);
            k.Picture(new Vector3(0f, 2.62f, 2.96f), new Vector2(1.9f, 0.40f), Quaternion.Euler(0f, 180f, 0f), DressSheet.Sign.SubwayOut);
            // the other rails of the plan: stairs, landings, cellar
            foreach (var b in CityPlan.Solids)
            {
                if (b.kind != CityPlan.Kind.Rail || (b.name[0] == 'S') != (h == 0) || b.name.Contains("_Sub_")) continue;
                bool along = b.Size.x > b.Size.z; k.Place(new Vector3(b.Centre.x, b.min.y, b.Centre.z)); Vector3 half = along ? Vector3.right * b.Size.x * 0.5f : Vector3.forward * b.Size.z * 0.5f;
                Fence(k, -half, half, h == 0);
            }
        }

        /// <summary>An iron fence as high as the rails of the plan (1.3 m).</summary>
        private static void Fence(DressKit k, Vector3 a, Vector3 b, bool bent)
        {
            Vector3 d = b - a; float len = d.magnitude; d /= len; int posts = Mathf.Max(1, Mathf.RoundToInt(len / 1.45f));
            k.Sign(DressSheet.Sign.Green, 0.8f);
            k.Beam(a + Vector3.up * 1.21f, b + Vector3.up * 1.21f, 0.055f, 0.045f, 0.01f); k.Beam(a + Vector3.up * 0.16f, b + Vector3.up * 0.16f, 0.035f, 0.035f); k.Beam(a + Vector3.up * 1.06f, b + Vector3.up * 1.06f, 0.03f, 0.03f);
            for (int i = 0; i <= posts; i++) { Vector3 p = a + d * (len * i / posts); k.Box(p + Vector3.up * 0.65f, new Vector3(0.07f, 1.3f, 0.07f), 0.01f); k.Lathe(p + Vector3.up * 1.29f, Vector3.up, new[] { new Vector2(0.045f, 0f), new Vector2(0.05f, 0.03f), new Vector2(0.03f, 0.08f), new Vector2(0f, 0.09f) }, 8); }
            int bars = Mathf.RoundToInt(len / 0.13f);
            for (int i = 1; i < bars; i++)
            {
                if (bent && k.Chance(0.12f)) continue;
                Vector3 p = a + d * (len * i / bars), o = Vector3.Cross(Vector3.up, d) * (bent && k.Chance(0.25f) ? k.R(-0.12f, 0.12f) : 0f);
                k.Tube(0.009f, 4, p + Vector3.up * 0.16f, p + Vector3.up * 0.55f + o, p + Vector3.up * 1.06f);
            }
        }

        /// <summary>A heap of rubble as one skin over a ground of rx by rz (square corners: a box full of it).</summary>
        private static void Heap(DressKit k, Vector3 c, float rx, float rz, float high, float rough, bool square = false, float peakX = 0f, float peakZ = 0f)
        {
            int nx = Mathf.Clamp(Mathf.RoundToInt(rx * 2f / 0.42f), 4, 34), nz = Mathf.Clamp(Mathf.RoundToInt(rz * 2f / 0.42f), 4, 34), seed = k.I(9999);
            var p = new Vector3[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    float u = i / (float)nx * 2f - 1f, v = j / (float)nz * 2f - 1f, x = u * rx, z = v * rz, du = u - peakX, dv = v - peakZ;
                    float r = Mathf.Sqrt(du * du + dv * dv), f = square ? 1f - 0.7f * r * r : Mathf.Pow(Mathf.Clamp01(1f - r / Mathf.Max(0.2f, 1f + (du * peakX + dv * peakZ) / Mathf.Max(0.01f, r))), 0.8f);
                    float n = DressCars.Noise(new Vector3(x * 0.55f, 3f, z * 0.55f), seed) * 0.55f + DressCars.Noise(new Vector3(x * 1.4f, 7f, z * 1.4f), seed + 1) * 0.35f + DressCars.Noise(new Vector3(x * 3.3f, 1f, z * 3.3f), seed + 2) * 0.2f;
                    float y = high * f + n * rough * (square ? 1f : Mathf.Clamp01(f * 4f));
                    if (!square && f <= 0.001f) y = -0.06f;
                    p[i, j] = c + new Vector3(x, y, z);
                }
            // laid from above over the whole heap, so that no seam runs over it; the height moves it a little, against stretching on the slopes
            Vector2 Flat(Vector3 q) => new Vector2(q.x + seed % 7 + q.y * 0.35f, q.z + q.y * 0.35f);
            Vector3 N(int i, int j) => Vector3.Cross(p[i, Mathf.Min(j + 1, nz)] - p[i, Mathf.Max(j - 1, 0)], p[Mathf.Min(i + 1, nx), j] - p[Mathf.Max(i - 1, 0), j]).normalized;
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    if (!square && p[i, j].y < c.y - 0.05f && p[i + 1, j].y < c.y - 0.05f && p[i, j + 1].y < c.y - 0.05f && p[i + 1, j + 1].y < c.y - 0.05f) continue;
                    int a = k.V(p[i, j], N(i, j), Flat(p[i, j])), b = k.V(p[i + 1, j], N(i + 1, j), Flat(p[i + 1, j])), d = k.V(p[i + 1, j + 1], N(i + 1, j + 1), Flat(p[i + 1, j + 1])), e = k.V(p[i, j + 1], N(i, j + 1), Flat(p[i, j + 1]));
                    k.T(a, b, d); k.T(a, d, e);
                }
        }
    }
}
