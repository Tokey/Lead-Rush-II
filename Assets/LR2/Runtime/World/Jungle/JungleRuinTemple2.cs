using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>The temple's upper walls, altar, fallen roof, columns, fallen stones, roots and the marks of the fighting.</summary>
    internal sealed partial class Ruin
    {
        private void Walls()
        {
            // centre x/z, length, height; alongX; lowest the columns may break to; window
            Wall(-32.8f, 5.2f, 5.2f, 4.0f, false, 2.2f, true);
            Wall(-32.8f, 14.8f, 5.2f, 4.0f, false, 3.1f, false);
            Wall(-30.5f, 17.5f, 4.5f, 3.6f, true, 3.1f, false);
            Wall(-22.5f, 17.5f, 4.5f, 3.2f, true, 1.3f, true);
            Wall(-30.5f, 2.5f, 4.5f, 3.0f, true, 1.0f, false);
            Wall(-22.5f, 2.5f, 4.5f, 3.8f, true, 1.6f, true);
            Wall(-20.1f, 5.5f, 5.4f, 3.4f, false, 2.3f, false);
            Wall(-20.1f, 14.5f, 5.4f, 3.4f, false, 2.3f, false);
            // the gate to the east stair: posts and stepped corbels that the lintel lies on
            foreach (float z in new[] { 8.2f, 11.8f })
            {
                Solid("Gate_Post", new Vector3(-20.1f, Sy + 1.13f, z), new Vector3(0.6f, 2.28f, 0.5f), SurfaceType.Concrete);
                K.Use(RM.Stone);
                for (int i = 0; i < 4; i++) Block(new Vector3(-20.1f, Sy + 0.25f + i * 0.49f, z), new Vector3(0.62f, 0.48f, 0.52f), Yaw(F(-2f, 2f)), 0.035f, 0.2f);
                Solid("Gate_Corbel", new Vector3(-19.5f, Sy + 2.11f, z), new Vector3(1.0f, 0.32f, 0.5f), SurfaceType.Concrete);
                K.Use(RM.StoneDark);
                Block(new Vector3(-19.65f, Sy + 2.11f, z), new Vector3(1.3f, 0.32f, 0.56f), Quaternion.identity, 0.04f, 0.2f);
                Block(new Vector3(-19.72f, Sy + 1.83f, z), new Vector3(0.6f, 0.26f, 0.5f), Quaternion.identity, 0.04f, 0.2f);
            }
        }

        private void Wall(float x, float z, float len, float high, bool alongX, float lowest, bool window)
        {
            const float Course = 0.45f, Thick = 0.55f;
            int cols = Mathf.Max(3, Mathf.RoundToInt(len / 1.1f));
            float cw = len / cols;
            var top = new float[cols];
            for (int i = 0; i < cols; i++) top[i] = Mathf.Round(Mathf.Clamp(high * F(0.45f, 1.12f), lowest, high + 0.2f) / Course) * Course;
            Vector3 along = alongX ? Vector3.right : Vector3.forward, across = alongX ? Vector3.forward : Vector3.right;
            var q = alongX ? Quaternion.identity : Yaw(90f);
            Vector3 foot = new Vector3(x, Sy, z) - along * (len * 0.5f);
            int win = window ? cols / 2 : -1;
            if (window) top[win] = Mathf.Max(top[win], Course * 6f);
            const float SillY = Course * 2f, HeadY = Course * 4f;
            for (int i = 0; i < cols; i++)
            {
                Vector3 c = foot + along * (cw * (i + 0.5f));
                if (i == win)
                {
                    Solid("Wall_Sill", c + Vector3.up * (SillY * 0.5f - 0.05f), new Vector3(cw, SillY + 0.1f, Thick), q, SurfaceType.Concrete);
                    Solid("Wall_Head", c + Vector3.up * ((HeadY + top[i]) * 0.5f), new Vector3(cw, top[i] - HeadY, Thick), q, SurfaceType.Concrete);
                }
                else Solid("Wall", c + Vector3.up * (top[i] * 0.5f - 0.05f), new Vector3(cw, top[i] + 0.1f, Thick), q, SurfaceType.Concrete);
            }
            float most = 0f;
            foreach (float t in top) most = Mathf.Max(most, t);
            for (int course = 0; course * Course < most - 0.05f; course++)
            {
                float y0 = course * Course, y1 = y0 + Course;
                float a = 0f, next = F(0.45f, 1.2f);
                while (a < len - 0.02f)
                {
                    float to = Mathf.Min(len, a + next);
                    if (len - to < 0.3f) to = len;
                    // cut at column edges where the neighbour is broken lower or the window is
                    int i0 = Mathf.Min(cols - 1, (int)((a + 0.01f) / cw));
                    for (int i = i0; i < cols - 1 && (i + 1) * cw < to - 0.01f; i++)
                        if (top[i] < y1 - 0.01f != top[i + 1] < y1 - 0.01f || (y0 >= SillY - 0.01f && y0 < HeadY - 0.01f && (i == win || i + 1 == win))) { to = (i + 1) * cw; break; }
                    int col = Mathf.Min(cols - 1, (int)((a + to) * 0.5f / cw));
                    bool hole = col == win && y0 >= SillY - 0.01f && y0 < HeadY - 0.01f;
                    if (!hole && top[col] >= y1 - 0.01f && to - a > 0.08f)
                    {
                        Vector3 at = foot + along * ((a + to) * 0.5f) + Vector3.up * (y0 + Course * 0.5f) + across * F(-0.02f, 0.02f);
                        bool crown = y1 >= top[col] - 0.01f;
                        K.Use(course == 0 || Chance(0.3f) ? RM.StoneDark : RM.Stone);
                        Block(at, new Vector3(to - a - 0.02f, Course - 0.018f, Thick + F(-0.04f, 0.03f)), q * Quaternion.Euler(0f, F(-1.4f, 1.4f), crown ? F(-2.5f, 2.5f) : 0f), 0.028f, crown ? 0.5f : 0.18f);
                        if (crown && Chance(0.6f)) Moss(at + Vector3.up * (Course * 0.5f), Vector3.up, Mathf.Min(0.45f, (to - a) * 0.45f), 0.22f);
                        foreach (float s in new[] { -1f, 1f })
                        {
                            Vector3 face = at + across * (s * (Thick * 0.5f + 0.016f));
                            if (course == 0 && Chance(0.35f)) Moss(face - Vector3.up * 0.1f, across * s, F(0.2f, 0.45f), F(0.1f, 0.22f));
                            if (course == 2 && Chance(0.14f)) Burst(face, across * s, 0.35f, 3 + Rng.Next(5));
                            if (course == 5 && Chance(0.7f) && to - a > 0.6f) { K.Use(RM.Stone); Motif(Rng.Next(7), face - across * (s * 0.012f), along * (alongX ? -s : s), Vector3.up, across * s, 0.55f, 0.34f); }
                        }
                    }
                    a = to;
                    next = F(0.45f, 1.2f);
                }
            }
            if (window)
            {
                Vector3 c = foot + along * (cw * (win + 0.5f));
                K.Use(RM.StoneDark);
                Block(c + Vector3.up * (HeadY + 0.09f), new Vector3(cw + 0.34f, 0.2f, Thick + 0.12f), q, 0.03f, 0.2f);
                Block(c + Vector3.up * (SillY - 0.05f), new Vector3(cw + 0.2f, 0.11f, Thick + 0.14f), q, 0.025f, 0.25f);
            }
            Rubble(new Vector3(x, Sy + 0.01f, z) + across * (x < -26f || z < 4f ? 0.6f : -0.6f) + along * F(-1f, 1f), 0.5f, 9, 0.26f);
        }

        private void Altar()
        {
            var at = new Vector3(-26.5f, Sy, 10f);
            Solid("Altar", at + Vector3.up * 0.55f, new Vector3(2.2f, 1.1f, 1.4f), SurfaceType.Concrete);
            K.Use(RM.StoneDark);
            Block(at + Vector3.up * 0.11f, new Vector3(2.3f, 0.24f, 1.5f), Quaternion.identity, 0.04f, 0.15f);
            K.Use(RM.Stone);
            Block(at + Vector3.up * 0.56f, new Vector3(1.9f, 0.68f, 1.12f), Quaternion.identity, 0.035f, 0.1f);
            K.Use(RM.StoneDark);
            Block(at + new Vector3(-0.47f, 1.0f, 0f), new Vector3(1.28f, 0.2f, 1.42f), Yaw(1.5f), 0.04f, 0.25f);
            Block(at + new Vector3(0.66f, 0.985f, 0.01f), new Vector3(0.92f, 0.2f, 1.4f), Quaternion.Euler(0f, -2.5f, -1.6f), 0.04f, 0.35f);
            for (int i = -1; i <= 1; i += 2)
            {
                K.Use(RM.Stone);
                Motif(i < 0 ? 6 : 0, at + new Vector3(0f, 0.56f, i * 0.565f), Vector3.right * -i, Vector3.up, Vector3.forward * i, 1.5f, 0.52f);
            }
            Moss(at + new Vector3(0.7f, 0.25f, -0.76f), Vector3.back, 0.35f, 0.14f);
            Burst(at + new Vector3(-0.96f, 0.7f, 0f), Vector3.left, 0.35f, 5);
        }

        private void SanctumRoof()
        {
            // two square pillars hold what is left of the roof on the north west corner
            const float H = 3.15f;
            foreach (float z in new[] { 11.6f, 15.7f })
            {
                Solid("Pillar", new Vector3(-28.3f, Sy + H * 0.5f, z), new Vector3(0.62f, H, 0.62f), SurfaceType.Concrete);
                K.Use(RM.Stone);
                Block(new Vector3(-28.3f, Sy + 0.18f, z), new Vector3(0.82f, 0.38f, 0.82f), Yaw(F(-3f, 3f)), 0.05f, 0.2f);
                for (int i = 0; i < 4; i++) Block(new Vector3(-28.3f, Sy + 0.37f + 0.64f * (i + 0.5f), z), new Vector3(0.58f, 0.625f, 0.58f), Yaw(F(-4f, 4f)), 0.05f, 0.2f);
                Block(new Vector3(-28.3f, Sy + H - 0.1f, z), new Vector3(0.9f, 0.24f, 0.9f), Quaternion.identity, 0.05f, 0.2f);
                foreach (var n in new[] { Vector3.right, Vector3.forward, Vector3.back })
                {
                    K.Use(RM.Stone, true);
                    Motif(4, new Vector3(-28.3f, Sy + 1.7f, z) + n * 0.29f, Vector3.Cross(Vector3.up, n), Vector3.up, n, 0.46f, 0.5f);
                }
            }
            float deck = Sy + H;
            // beams to the west wall and along the pillars
            Beam(new Vector3(-28.3f, deck + 0.17f, 10.9f), new Vector3(-28.3f, deck + 0.17f, 17.6f), 0.5f, 0.34f);
            foreach (float z in new[] { 11.6f, 13.7f, 15.7f, 17.35f }) Beam(new Vector3(-32.95f, deck + 0.5f, z), new Vector3(-28f + F(-0.3f, 0.5f), deck + 0.5f, z), 0.42f, 0.32f);
            for (float x = -32.5f; x < -28.4f; x += 0.86f)
                for (float z = 11.6f; z < 17f; z += 1.35f)
                {
                    if (x > -30.6f && z < 13.5f || Chance(0.12f)) continue;
                    var at = new Vector3(x + 0.1f, deck + 0.75f + F(-0.02f, 0.03f), z + 0.65f);
                    var size = new Vector3(0.82f, 0.17f, F(1.2f, 1.38f));
                    var q = Quaternion.Euler(F(-3f, 3f), F(-4f, 4f), F(-2f, 2f));
                    Solid("Roof_Slab", at, size, q, SurfaceType.Concrete);
                    K.Use(RM.StoneDark);
                    Block(at, size, q, 0.03f, 0.35f);
                    if (Chance(0.5f)) Moss(at + Vector3.up * 0.1f, Vector3.up, 0.4f, 0.55f);
                }
            // what came down: a slab leaning on the floor and a broken beam
            Fallen(new Vector3(-30.3f, Sy + 0.85f, 12.2f), new Vector3(1.6f, 0.2f, 2.0f), Quaternion.Euler(0f, 14f, 50f), RM.StoneDark);
            Fallen(new Vector3(-29.7f, Sy + 0.2f, 13.4f), new Vector3(0.45f, 0.34f, 2.3f), Quaternion.Euler(-6f, 62f, 0f), RM.Stone);
            Rubble(new Vector3(-29.9f, Sy + 0.01f, 12.6f), 1.3f, 34, 0.4f, RM.StoneDark);
        }

        private void Beam(Vector3 a, Vector3 b, float wide, float high)
        {
            Vector3 d = b - a;
            var q = Quaternion.LookRotation(d.normalized);
            Solid("Beam", (a + b) * 0.5f, new Vector3(wide, high, d.magnitude), q, SurfaceType.Concrete);
            K.Use(RM.StoneDark);
            Block((a + b) * 0.5f, new Vector3(wide, high, d.magnitude), q, 0.04f, 0.6f);
        }

        private void Fallen(Vector3 at, Vector3 size, Quaternion q, RM m)
        {
            Solid("Fallen", at, size, q, SurfaceType.Concrete);
            K.Use(m);
            Block(at, size, q, 0.05f, 0.45f);
            Moss(at + q * Vector3.up * (size.y * 0.5f), q * Vector3.up, size.x * 0.35f, size.z * 0.25f);
            Burst(at + q * Vector3.up * (size.y * 0.5f), q * Vector3.up, size.x * 0.3f, 2);
        }

        // a round drum of stone: chamfered chipped rims, lying along axis from a
        private void ColumnDrum(Vector3 a, Vector3 axis, float r, float h, bool broken, int seed)
        {
            axis.Normalize();
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(axis, u);
            const int S = 16;
            var ring = new Vector3[4][];
            var rng = new System.Random(seed);
            float Rand() => (float)rng.NextDouble();
            for (int k = 0; k < 4; k++)
            {
                ring[k] = new Vector3[S];
                for (int i = 0; i < S; i++)
                {
                    float ang = i * Mathf.PI * 2f / S;
                    float flute = i % 2 == 0 ? 1f : 0.93f;
                    float rr = r * flute * (k == 0 || k == 3 ? 0.93f : 1f) * (0.985f + 0.03f * Rand());
                    float y = k == 0 ? 0f : k == 1 ? 0.04f : k == 2 ? h - 0.04f : h;
                    if (Rand() < 0.09f && (k == 0 || k == 3)) { rr *= 0.8f; y += k == 0 ? 0.08f : -0.08f; }
                    if (broken && k >= 2) y = h * (0.62f + 0.5f * Mathf.Abs(Mathf.Sin(ang * 0.5f + seed)) + 0.2f * Rand()) - (k == 2 ? 0.04f : 0f);
                    ring[k][i] = a + axis * y + (u * Mathf.Cos(ang) + v * Mathf.Sin(ang)) * rr;
                }
            }
            Vector3 bottom = a, top = a + axis * (broken ? h * 0.8f : h);
            for (int i = 0; i < S; i++)
            {
                int j = (i + 1) % S;
                Vector3 outward = (ring[1][i] + ring[1][j]) * 0.5f - (a + axis * (h * 0.3f));
                for (int k = 0; k < 3; k++) K.Quad(ring[k][i], ring[k][j], ring[k + 1][j], ring[k + 1][i], outward);
                K.Tri(ring[0][i], ring[0][j], bottom, -axis);
                K.Tri(ring[3][i], ring[3][j], top, axis);
            }
        }

        private void Columns()
        {
            Vector3[] cols =
            {
                new Vector3(-35f, Cy, 0f), new Vector3(-35f, Cy, 20f), new Vector3(-16.5f, Cy, -1f),
                new Vector3(-16.5f, Cy, 21f), new Vector3(-22f, Cy, -8f), new Vector3(-31f, Cy, -8f),
                new Vector3(-22f, Cy, 25f), new Vector3(-31f, Cy, 25f),
            };
            float[] heights = { 2.1f, 4.3f, 4.9f, 1.6f, 3.0f, 3.7f, 2.4f, 5.1f };
            for (int i = 0; i < cols.Length; i++)
            {
                Vector3 at = cols[i];
                float h = heights[i];
                Solid("Column", at + Vector3.up * (h * 0.5f - 0.1f), new Vector3(0.88f, h + 0.2f, 0.88f), Yaw(F(0f, 40f)), SurfaceType.Concrete);
                K.Use(RM.StoneDark);
                Block(at + Vector3.up * 0.1f, new Vector3(1.2f, 0.32f, 1.2f), Yaw(F(-5f, 5f)), 0.06f, 0.3f);
                float y = 0.25f;
                int k = 0;
                while (y < h - 0.3f)
                {
                    float dh = Mathf.Min(F(0.65f, 0.95f), h - y);
                    bool last = y + dh >= h - 0.3f;
                    K.Use(k % 3 == 1 ? RM.StoneDark : RM.Stone);
                    ColumnDrum(at + new Vector3(F(-0.035f, 0.035f), y, F(-0.035f, 0.035f)), new Vector3(F(-0.012f, 0.012f), 1f, F(-0.012f, 0.012f)), 0.52f - y * 0.018f, dh - 0.02f, last && h < 4.5f, i * 17 + k);
                    if (k == 1)
                    {
                        // carved collar
                        K.Use(RM.StoneDark);
                        K.Tube(new[] { at + Vector3.up * (y + 0.05f), at + Vector3.up * (y + 0.17f) }, 0.53f, 0.53f, 16, false);
                        K.Use(RM.StoneNew, true);
                        for (int d = 0; d < 10; d++)
                        {
                            Vector3 n = Yaw(d * 36f) * Vector3.forward;
                            Disc(at + Vector3.up * (y + 0.11f) + n * 0.522f, Vector3.Cross(Vector3.up, n), Vector3.up, n, 0.04f, 0.03f);
                        }
                    }
                    y += dh;
                    k++;
                }
                if (h >= 4.5f)
                {
                    K.Use(RM.Stone);
                    Block(at + Vector3.up * (h + 0.1f), new Vector3(1.15f, 0.26f, 1.15f), Yaw(F(-8f, 8f)), 0.07f, 0.4f);
                    Moss(at + Vector3.up * (h + 0.235f), Vector3.up, 0.5f, 0.45f);
                }
                Moss(at + new Vector3(0f, 0.262f, -0.45f), Vector3.up, 0.5f, 0.2f);
                Rubble(at + new Vector3(F(-0.5f, 0.5f), 0.01f, F(-0.5f, 0.5f)), 1.1f, 8, 0.24f);
                if (i % 2 == 0) Burst(at + new Vector3(0.49f, 1.3f, 0f), Vector3.right, 0.08f, 3);
            }
        }

        private void FallenDrum(float x, float z, float yaw, float len)
        {
            Vector3 axis = Yaw(yaw) * Vector3.forward, at = On(x, z, 0.4f);
            Solid("Drum", at, new Vector3(0.84f, 0.84f, len), Yaw(yaw), SurfaceType.Concrete);
            K.Use(Chance(0.4f) ? RM.StoneDark : RM.Stone);
            ColumnDrum(at - axis * (len * 0.5f), axis + Vector3.up * F(-0.03f, 0.03f), 0.47f, len, false, (int)(x * 31f + z));
            Moss(at + Vector3.up * 0.47f, Vector3.up, 0.2f, len * 0.35f);
            Rubble(at - Vector3.up * 0.38f, 0.9f, 7, 0.2f);
        }

        private void FallenStones()
        {
            FallenDrum(-33.6f, -4.2f, 68f, 1.1f);
            FallenDrum(-32.2f, -3.6f, 81f, 0.8f);
            FallenDrum(-18.6f, -6.4f, 24f, 1.2f);
            FallenDrum(-19.2f, 23.6f, -52f, 1.0f);
            FallenDrum(-35.8f, 22.4f, 12f, 0.9f);
            Fallen(On(-27.8f, -7.4f, 0.24f), new Vector3(3.4f, 0.55f, 0.7f), Quaternion.Euler(3f, 17f, 2f), RM.Stone);
            Fallen(On(-25.2f, -6.8f, 0.14f), new Vector3(1.1f, 0.4f, 0.65f), Quaternion.Euler(-6f, -35f, 8f), RM.Stone);
            Fallen(On(-19.5f, 25.0f, 0.22f), new Vector3(2.8f, 0.5f, 0.66f), Quaternion.Euler(0f, -20f, -3f), RM.StoneDark);
            Fallen(On(-37.2f, 3.4f, 0.55f), new Vector3(0.55f, 0.6f, 3.0f), Quaternion.Euler(-14f, 8f, 0f), RM.StoneDark);
            // the low broken walls of the courtyard
            Parapet(-33f, -10.5f, 4.2f, 12f);
            Parapet(-33f, 26.5f, 4.0f, -8f);
            Parapet(-17f, -10.5f, 3.6f, -10f);
        }

        private void Parapet(float x, float z, float len, float yaw)
        {
            var q = Yaw(yaw);
            Vector3 at = new Vector3(x, Cy, z);
            Solid("Parapet", at + Vector3.up * 0.5f, new Vector3(len, 1.2f, 0.6f), q, SurfaceType.Concrete);
            for (int course = 0; course < 3; course++)
            {
                float a = -len * 0.5f;
                while (a < len * 0.5f - 0.02f)
                {
                    float w = F(0.5f, 1.2f);
                    if (len * 0.5f - a - w < 0.35f) w = len * 0.5f - a;
                    Vector3 p = at + q * new Vector3(a + w * 0.5f, 0.18f + course * 0.37f, F(-0.02f, 0.02f));
                    K.Use(course == 0 || Chance(0.3f) ? RM.StoneDark : RM.Stone);
                    Block(p, new Vector3(w - 0.02f, 0.36f, 0.6f), q * Yaw(F(-2f, 2f)), 0.03f, course == 2 ? 0.55f : 0.2f);
                    if (course == 2 && Chance(0.6f)) Moss(p + Vector3.up * 0.185f, Vector3.up, w * 0.4f, 0.22f);
                    if (course == 1 && Chance(0.4f)) Burst(p + q * Vector3.back * 0.31f, q * Vector3.back, 0.3f, 4);
                    a += w;
                }
            }
            Rubble(at + q * new Vector3(F(-1f, 1f), 0.01f, 0.6f), 0.8f, 10, 0.25f);
        }

        // a smooth root through the given points, tapering, with side shoots
        private void Root(float r0, float r1, int seed, params Vector3[] p)
        {
            var path = new List<Vector3>();
            for (int i = 0; i + 1 < p.Length; i++)
            {
                Vector3 a = p[Mathf.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Mathf.Min(p.Length - 1, i + 2)];
                for (int s = 0; s < 4; s++)
                {
                    float t = s / 4f;
                    Vector3 at = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
                    path.Add(at + new Vector3(F(-0.05f, 0.05f), F(-0.04f, 0.04f), F(-0.05f, 0.05f)));
                }
            }
            path.Add(p[p.Length - 1]);
            K.Use(RM.WoodDark);
            K.Tube(path, r0, r1, 9, true, 0.3f, seed);
            for (int i = 3; i < path.Count - 3; i += 4)
            {
                Vector3 from = path[i], side = new Vector3(F(-1f, 1f), F(-1.1f, 0f), F(-1f, 1f)).normalized;
                K.Tube(new[] { from, from + side * F(0.3f, 0.6f), from + side * F(0.6f, 1.0f) + Vector3.down * F(0.1f, 0.6f) }, r0 * 0.35f, 0.012f, 5);
            }
        }

        private void Roots()
        {
            var v = new Vector3(0f, 0f, 0f);
            Vector3 P(float x, float y, float z) => v + new Vector3(x, y, z);
            Root(0.34f, 0.07f, 1, P(-32.8f, Sy + 4.1f, 16.6f), P(-33.25f, Sy + 2.6f, 17.2f), P(-33.4f, Sy + 0.1f, 17.9f), P(-33.7f, Cy + 0.7f, 18.5f), P(-34.9f, Cy + 0.1f, 19.2f), P(-37f, Cy - 0.15f, 18.3f));
            Root(0.2f, 0.05f, 2, P(-33.0f, Sy + 2.9f, 16.4f), P(-33.45f, Sy + 1.2f, 14.6f), P(-33.45f, Sy - 0.6f, 13.6f), P(-33.9f, Cy + 0.2f, 13.2f), P(-35.6f, Cy - 0.1f, 14.4f));
            Root(0.28f, 0.06f, 3, P(-20.6f, Sy + 3.5f, 2.5f), P(-19.75f, Sy + 2.2f, 2.3f), P(-19.55f, Sy + 0.1f, 2.0f), P(-19.3f, Cy + 0.9f, 1.4f), P(-18.6f, Cy + 0.1f, 0.3f), P(-17.6f, Cy - 0.15f, -2.6f));
            Root(0.18f, 0.04f, 4, P(-19.8f, Sy + 2.6f, 3.0f), P(-19.6f, Sy + 0.6f, 3.6f), P(-19.5f, Cy + 1.2f, 3.4f), P(-19.1f, Cy + 0.1f, 2.9f), P(-17.2f, Cy - 0.1f, 3.6f));
            Root(0.3f, 0.06f, 5, P(-32.5f, Sy + 3.0f, 2.9f), P(-33.2f, Sy + 1.8f, 2.3f), P(-33.45f, Sy + 0.1f, 1.95f), P(-33.6f, Cy + 0.6f, 1.2f), P(-35.2f, Cy + 0.1f, 0.6f), P(-36.6f, Cy - 0.15f, -1.6f));
            Root(0.24f, 0.05f, 6, P(-22.0f, Sy + 3.2f, 17.55f), P(-21.3f, Sy + 1.4f, 17.95f), P(-20.3f, Sy + 0.1f, 18.05f), P(-19.6f, Cy + 0.8f, 18.5f), P(-18.0f, Cy + 0.1f, 18.9f), P(-16.0f, Cy - 0.15f, 18.0f));
        }

        private void Battle()
        {
            // shell bursts: a spray of holes, soot and the stone it threw down
            void Shell(Vector3 at, Vector3 n)
            {
                Burst(at, n, 0.75f, 16);
                for (int i = 0; i < 3; i++) Pock(at + Vector3.Cross(n, Vector3.up) * F(-0.25f, 0.25f) + Vector3.up * F(-0.2f, 0.2f), n, F(0.07f, 0.12f), RM.StoneNew);
                Vector3 foot = at + n * 0.8f;
                Rubble(new Vector3(foot.x, Ground(foot.x, foot.z) + 0.01f, foot.z), 1.2f, 30, 0.38f);
            }
            Shell(new Vector3(-22.4f, Cy + 1.5f, Sz - 0.04f), Vector3.back);
            Shell(new Vector3(Ex + 0.04f, Cy + 1.4f, 14.9f), Vector3.right);
            Shell(new Vector3(-30.6f, Cy + 1.3f, Nz + 0.04f), Vector3.forward);
            // soldiers held the terrace and the east court
            K.World();
            Sandbags(new Vector3(-21.0f, Sy, 13.9f), 90f, 2.4f, 5);
            Sandbags(new Vector3(-23.6f, Sy, 3.45f), 182f, 2.2f, 4);
            Sandbags(On(-15.3f, -5.2f), 100f, 3.4f, 5, 0.6f);
            Crate(new Vector3(-22.4f, Sy, 15.6f), 25f, new Vector3(0.9f, 0.5f, 0.55f), true, true);
            AmmoTin(new Vector3(-22.4f, Sy + 0.47f, 15.6f), 30f, true);
            AmmoTin(new Vector3(-21.7f, Sy, 14.9f), -15f);
            Lantern(new Vector3(-22.7f, Sy + 0.47f, 15.75f));
            Jerrycan(new Vector3(-23.4f, Sy, 16.2f), 80f);
            Lantern(new Vector3(-26.0f, Sy + 1.1f, 9.6f));
            Litter(new Vector3(-22.3f, Sy + 0.005f, 14.6f), 1.4f, 22);
            Litter(On(-16.2f, -5f), 1.2f, 18);
            Litter(On(-21f, 4f), 1.0f, 8);
            // plinths under the lamp braziers
            foreach (int i in new[] { 1, 2 })
            {
                var l = JunglePlan.Lamps[i];
                K.Use(RM.StoneDark);
                Block(new Vector3(l.at.x, Cy + 0.1f, l.at.z), new Vector3(0.9f, 0.36f, 0.9f), Yaw(9f), 0.06f, 0.3f);
                Block(new Vector3(l.at.x, l.at.y - 0.12f, l.at.z), new Vector3(0.82f, 0.14f, 0.82f), Yaw(-6f), 0.04f, 0.3f);
            }
        }
    }
}
