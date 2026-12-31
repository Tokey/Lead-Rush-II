using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>The temple of a lost people: a stepped terrace of laid blocks with a passage through it, carved bands, broken walls,
    /// a sanctum under a half fallen roof, trodden stairs and columns broken at many heights.</summary>
    internal sealed partial class Ruin
    {
        private const float Cy = JunglePlan.TempleCourtyardY, Sy = JunglePlan.TempleSanctumY;
        private const float Wx = -33.1f, Ex = -19.9f, Sz = 2.2f, Nz = 17.8f;
        private const float P0 = 4.4f, P1 = 6.2f, PassTop = Cy + 2.2f;

        public void Temple()
        {
            Rng = C.Rng("temple");
            TerraceColliders();
            K.World();
            // the four faces; the west and east ones are cut by the passage
            Face(new Vector3(Wx, Cy, Sz), Vector3.right, Vector3.back, Ex - Wx, -1f, -1f);
            Face(new Vector3(Ex, Cy, Nz), Vector3.left, Vector3.forward, Ex - Wx, -1f, -1f);
            Face(new Vector3(Wx, Cy, Nz), Vector3.back, Vector3.left, Nz - Sz, Nz - P1, Nz - P0);
            Face(new Vector3(Ex, Cy, Sz), Vector3.forward, Vector3.right, Nz - Sz, P0 - Sz, P1 - Sz);
            Plinth();
            Paving();
            Passage();
            Stair(new Vector3(-26.5f, Cy, -2.5f), new Vector3(-26.5f, Sy, Sz), 2.8f);
            Stair(new Vector3(-26.5f, Cy, 22.5f), new Vector3(-26.5f, Sy, Nz), 2.8f);
            Stair(new Vector3(-15.2f, Cy, 10f), new Vector3(Ex, Sy, 10f), 2.6f);
            Walls();
            Altar();
            SanctumRoof();
            Columns();
            FallenStones();
            Roots();
            Battle();
        }

        private void TerraceColliders()
        {
            float h = Sy - Cy + 0.8f, mid = Cy - 0.8f + h * 0.5f, x = (Wx + Ex) * 0.5f;
            Solid("Terrace_S", new Vector3(x, mid, (Sz + P0) * 0.5f), new Vector3(Ex - Wx, h, P0 - Sz), SurfaceType.Concrete);
            Solid("Terrace_N", new Vector3(x, mid, (P1 + Nz) * 0.5f), new Vector3(Ex - Wx, h, Nz - P1), SurfaceType.Concrete);
            Solid("Terrace_Over", new Vector3(x, (PassTop + Sy) * 0.5f, (P0 + P1) * 0.5f), new Vector3(Ex - Wx, Sy - PassTop, P1 - P0), SurfaceType.Concrete);
        }

        // one face: courses of blocks, the third one carved; along runs right seen from outside; (g0,g1): the doorway
        private void Face(Vector3 foot, Vector3 along, Vector3 outN, float len, float g0, float g1)
        {
            var q = Quaternion.LookRotation(outN, Vector3.up);
            float[] high = { 0.62f, 0.6f, 0.66f, 0.72f };
            float y = 0f;
            for (int course = 0; course < 4; course++)
            {
                float h = high[course];
                if (course == 2) { Frieze(foot + Vector3.up * y, along, outN, len, h, g0, g1); y += h; continue; }
                float a = 0f;
                while (a < len - 0.01f)
                {
                    float w = F(0.55f, 1.35f);
                    if (len - a - w < 0.45f) w = len - a;
                    float from = a, to = a + w;
                    a += w;
                    float gap0 = g0, gap1 = g1;
                    if (course == 3 && g0 >= 0f) { gap0 -= 0.3f; gap1 += 0.3f; }
                    if (g0 >= 0f && to > gap0 && from < gap1)
                    {
                        if (from < gap0 - 0.15f) Stone(foot, along, outN, q, from, gap0, y, h, course);
                        if (to > gap1 + 0.15f) Stone(foot, along, outN, q, gap1, to, y, h, course);
                        continue;
                    }
                    Stone(foot, along, outN, q, from, to, y, h, course);
                }
                y += h;
            }
            if (g0 >= 0f)
            {
                // the lintel over the doorway, with a row of raised discs
                K.Use(RM.StoneDark);
                Vector3 m = foot + along * ((g0 + g1) * 0.5f);
                Block(m + Vector3.up * ((2.2f + Sy - Cy) * 0.5f - 0.02f) + outN * -0.14f, new Vector3(g1 - g0 + 0.66f, Sy - Cy - 2.2f, 0.56f), q, 0.04f, 0.12f);
                K.Use(RM.Stone, true);
                for (int i = -3; i <= 3; i++) Disc(m + along * (i * 0.3f) + Vector3.up * 2.4f + outN * 0.14f, along, Vector3.up, outN, 0.085f, 0.04f);
            }
        }

        private void Stone(Vector3 foot, Vector3 along, Vector3 outN, Quaternion q, float from, float to, float y, float h, int course)
        {
            bool top = course == 3;
            float thick = 0.45f, stick = F(-0.045f, 0.025f) + (top ? 0.11f : 0f) + (course == 0 ? 0.05f : 0f);
            Vector3 at = foot + along * ((from + to) * 0.5f) + Vector3.up * (y + h * 0.5f) + outN * (stick - thick * 0.5f);
            K.Use(course == 0 || Chance(0.25f) ? RM.StoneDark : RM.Stone);
            float slip = Chance(0.07f) ? F(3f, 7f) : F(-0.8f, 0.8f);
            Block(at, new Vector3(to - from - 0.022f, h - (top ? 0.012f : 0.022f), thick), q * Quaternion.Euler(F(-0.7f, 0.7f), slip, F(-0.5f, 0.5f)), 0.028f, 0.22f);
            Vector3 face = foot + along * F(from, to) + outN * (stick + 0.002f);
            if (course == 0 && Chance(0.55f)) Moss(face + Vector3.up * F(0.02f, 0.22f), outN, F(0.2f, 0.55f), F(0.12f, 0.3f));
            if (course == 3 && Chance(0.28f)) Moss(face + Vector3.up * (y + h * F(0.6f, 0.95f)), outN, F(0.15f, 0.4f), F(0.08f, 0.2f));
            if (course == 1 && Chance(0.08f)) Burst(face + Vector3.up * (y + h * 0.5f), outN, 0.45f, 3 + Rng.Next(6));
        }

        // carved band: framed panels, one beast or plant in each
        private void Frieze(Vector3 foot, Vector3 along, Vector3 outN, float len, float h, float g0, float g1)
        {
            var q = Quaternion.LookRotation(outN, Vector3.up);
            int n = Mathf.RoundToInt(len / 1.1f);
            float w = len / n;
            for (int i = 0; i < n; i++)
            {
                float from = i * w, to = from + w, mid = from + w * 0.5f;
                if (g0 >= 0f && to > g0 + 0.05f && from < g1 - 0.05f)
                {
                    K.Use(RM.Stone);
                    if (from < g0 - 0.1f) Block(foot + along * ((from + g0) * 0.5f) + Vector3.up * (h * 0.5f) - outN * 0.22f, new Vector3(g0 - from - 0.01f, h - 0.02f, 0.45f), q);
                    if (to > g1 + 0.1f) Block(foot + along * ((g1 + to) * 0.5f) + Vector3.up * (h * 0.5f) - outN * 0.22f, new Vector3(to - g1 - 0.01f, h - 0.02f, 0.45f), q);
                    continue;
                }
                Vector3 c = foot + along * mid + Vector3.up * (h * 0.5f);
                K.Use(RM.Stone);
                Block(c - outN * 0.27f, new Vector3(w - 0.018f, h - 0.018f, 0.45f), q * Quaternion.Euler(0f, F(-0.6f, 0.6f), 0f), 0.02f, 0.1f);
                Block(c + Vector3.up * (h * 0.5f - 0.05f) - outN * 0.035f, new Vector3(w - 0.03f, 0.075f, 0.09f), q, 0.012f, 0.3f);
                Block(c - Vector3.up * (h * 0.5f - 0.05f) - outN * 0.035f, new Vector3(w - 0.03f, 0.075f, 0.09f), q, 0.012f, 0.3f);
                Block(c - along * (w * 0.5f - 0.05f) - outN * 0.035f, new Vector3(0.07f, h - 0.17f, 0.09f), q, 0.012f, 0.3f);
                if (!Chance(0.08f)) Motif((i * 5 + Mathf.RoundToInt(len)) % 7, c - outN * 0.048f, along, Vector3.up, outN, Mathf.Min(w - 0.24f, 0.86f), h - 0.22f);
                if (Chance(0.18f)) Moss(c + Vector3.up * (h * 0.4f), outN, F(0.15f, 0.35f), 0.08f);
                if (Chance(0.12f)) Burst(c - outN * 0.04f, outN, 0.3f, 2 + Rng.Next(4));
            }
        }

        private void Disc(Vector3 c, Vector3 r, Vector3 u, Vector3 n, float radius, float depth)
        {
            var p = new Vector2[9];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(Mathf.Cos(i * 0.698f), Mathf.Sin(i * 0.698f)) * radius;
            K.Relief(p, c, r, u, n, depth, 0.7f);
        }

        private static Vector2[] V(params float[] xy)
        {
            var p = new Vector2[xy.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
            return p;
        }

        // the carvings of the lost people; w by h metres round c
        private void Motif(int kind, Vector3 c, Vector3 r, Vector3 u, Vector3 n, float w, float h)
        {
            // time took some of them; those left are shallow, chipped and dark in the hollows
            if (Chance(0.2f)) { Pock(c, n, F(0.04f, 0.07f), RM.StoneNew); Moss(c, n, w * 0.3f, h * 0.25f); return; }
            if (Chance(0.6f)) Moss(c + u * F(-0.4f, 0.1f) * h + r * F(-0.4f, 0.4f) * w, n, w * F(0.12f, 0.3f), h * F(0.08f, 0.2f));
            K.Use(Chance(0.3f) ? RM.StoneDark : RM.Stone);
            Vector3 P(float x, float y, float z = 0f) => c + r * (x * w) + u * (y * h) + n * z;
            Vector2[] S(Vector2[] p) { for (int i = 0; i < p.Length; i++) p[i] = new Vector2(p[i].x * w, p[i].y * h); return p; }
            float D = F(0.028f, 0.045f);
            switch (kind)
            {
                case 0:     // coiling serpent
                    var body = new Vector3[18];
                    for (int i = 0; i < body.Length; i++) { float t = i / 17f; body[i] = P(-0.48f + t * 0.8f, Mathf.Sin(t * 12f) * 0.27f, 0.018f); }
                    K.Tube(body, 0.014f, 0.05f, 7);
                    K.Relief(S(V(0.3f, -0.06f, 0.33f, 0.2f, 0.42f, 0.24f, 0.52f, 0.08f, 0.44f, 0.04f, 0.53f, -0.05f, 0.4f, -0.14f)), c, r, u, n, D * 1.3f);
                    Disc(P(0.39f, 0.11f, D), r, u, n, 0.022f, 0.02f);
                    break;
                case 1:     // long billed bird
                    K.Relief(S(V(-0.48f, -0.1f, -0.2f, 0f, -0.14f, 0.42f, 0.0f, 0.16f, 0.14f, 0.2f, 0.18f, 0.38f, 0.27f, 0.42f, 0.5f, 0.22f, 0.26f, 0.24f, 0.22f, 0.02f, 0.08f, -0.2f, -0.16f, -0.18f)), c, r, u, n, D);
                    K.Relief(S(V(-0.2f, 0.0f, -0.08f, 0.14f, 0.1f, 0.06f, -0.02f, -0.08f)), c + n * D, r, u, n, 0.025f);
                    K.Relief(S(V(-0.03f, -0.19f, 0.01f, -0.45f, 0.12f, -0.46f, 0.04f, -0.4f, 0.03f, -0.18f)), c, r, u, n, D * 0.7f);
                    Disc(P(0.24f, 0.33f, D), r, u, n, 0.02f, 0.02f);
                    break;
                case 2:     // frog from above
                    K.Relief(S(V(0f, 0.34f, 0.11f, 0.26f, 0.09f, 0.08f, 0.24f, 0.18f, 0.34f, 0.4f, 0.4f, 0.14f, 0.16f, -0.04f, 0.12f, -0.2f, 0.36f, -0.14f, 0.3f, -0.46f, 0.22f, -0.28f, 0.04f, -0.36f, -0.04f, -0.36f, -0.22f, -0.28f, -0.3f, -0.46f, -0.36f, -0.14f, -0.12f, -0.2f, -0.16f, -0.04f, -0.4f, 0.14f, -0.34f, 0.4f, -0.24f, 0.18f, -0.09f, 0.08f, -0.11f, 0.26f)), c, r, u, n, D);
                    Disc(P(-0.08f, 0.27f, D), r, u, n, 0.035f, 0.025f);
                    Disc(P(0.08f, 0.27f, D), r, u, n, 0.035f, 0.025f);
                    break;
                case 3:     // fish
                    K.Relief(S(V(-0.48f, 0.26f, -0.3f, 0.03f, -0.1f, 0.24f, 0.15f, 0.28f, 0.36f, 0.14f, 0.48f, 0f, 0.36f, -0.16f, 0.12f, -0.28f, -0.12f, -0.22f, -0.3f, -0.04f, -0.48f, -0.28f, -0.4f, 0f)), c, r, u, n, D);
                    for (int i = 0; i < 9; i++) Disc(P(-0.16f + (i % 5) * 0.085f + (i / 5) * 0.04f, i < 5 ? 0.07f : -0.09f, D * 0.8f), r, u, n, 0.028f, 0.018f);
                    Disc(P(0.32f, 0.05f, D), r, u, n, 0.03f, 0.025f);
                    break;
                case 4:     // broad leaf with veins
                    K.Relief(S(V(-0.46f, 0f, -0.3f, 0.22f, -0.08f, 0.36f, 0.14f, 0.32f, 0.32f, 0.18f, 0.48f, 0f, 0.3f, -0.2f, 0.1f, -0.34f, -0.14f, -0.34f, -0.32f, -0.2f)), c, r, u, n, D * 0.7f, 0.9f);
                    K.Rod(P(-0.48f, 0f, D * 0.8f), P(0.44f, 0f, D * 0.7f), 0.016f, 5);
                    for (int i = 0; i < 4; i++)
                    {
                        K.Rod(P(-0.28f + i * 0.17f, 0f, D * 0.75f), P(-0.16f + i * 0.17f, 0.24f - i * 0.02f, D * 0.6f), 0.008f, 4);
                        K.Rod(P(-0.28f + i * 0.17f, 0f, D * 0.75f), P(-0.16f + i * 0.17f, -0.24f + i * 0.02f, D * 0.6f), 0.008f, 4);
                    }
                    break;
                case 5:     // eight petalled flower between two buds
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 rr = r * Mathf.Cos(i * 0.785f) + u * Mathf.Sin(i * 0.785f), uu = Vector3.Cross(rr, n);
                        float l = h * 0.45f;
                        K.Relief(V(0.04f, 0f, l * 0.55f, 0.05f, l, 0f, l * 0.55f, -0.05f), c, rr, uu, n, D * 0.8f, 0.82f);
                    }
                    Disc(c, r, u, n, 0.05f, D * 1.4f);
                    foreach (float s in new[] { -0.38f, 0.38f })
                        K.Relief(S(V(s, 0.3f, s + 0.08f, 0.02f, s + 0.02f, -0.1f, s + 0.01f, -0.36f, s - 0.01f, -0.36f, s - 0.02f, -0.1f, s - 0.08f, 0.02f)), c, r, u, n, D * 0.7f);
                    break;
                default:    // face of a great cat
                    K.Relief(S(V(-0.24f, 0.46f, -0.12f, 0.28f, 0.12f, 0.28f, 0.24f, 0.46f, 0.3f, 0.12f, 0.24f, -0.22f, 0.1f, -0.44f, -0.1f, -0.44f, -0.24f, -0.22f, -0.3f, 0.12f)), c, r, u, n, D);
                    foreach (float s in new[] { -0.12f, 0.12f })
                    {
                        K.Relief(S(V(s - 0.08f, 0.06f, s, 0.14f, s + 0.08f, 0.06f, s, 0.01f)), c + n * D, r, u, n, 0.02f);
                        K.Relief(S(V(s * 0.6f - 0.02f, -0.24f, s * 0.6f + 0.02f, -0.24f, s * 0.6f, -0.36f)), c + n * D, r, u, n, 0.025f);
                    }
                    K.Relief(S(V(-0.06f, -0.08f, 0.06f, -0.08f, 0f, -0.18f)), c + n * D, r, u, n, 0.035f);
                    K.Rod(P(-0.14f, -0.22f, D + 0.01f), P(0.14f, -0.22f, D + 0.01f), 0.012f, 4);
                    foreach (float s in new[] { -0.4f, 0.4f }) { Disc(P(s, 0.1f), r, u, n, 0.06f, 0.035f); Disc(P(s, -0.22f), r, u, n, 0.04f, 0.03f); }
                    break;
            }
        }

        private void Plinth()
        {
            // a low step round the foot, walkable
            void Strip(float x0, float x1, float z0, float z1)
            {
                Solid("Plinth", new Vector3((x0 + x1) * 0.5f, Cy - 0.1f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.6f, z1 - z0), SurfaceType.Concrete);
                bool along = x1 - x0 > z1 - z0;
                float a = 0f, len = along ? x1 - x0 : z1 - z0;
                while (a < len - 0.01f)
                {
                    float w = F(0.6f, 1.5f);
                    if (len - a - w < 0.4f) w = len - a;
                    Vector3 at = along ? new Vector3(x0 + a + w * 0.5f, Cy + 0.04f, (z0 + z1) * 0.5f) : new Vector3((x0 + x1) * 0.5f, Cy + 0.04f, z0 + a + w * 0.5f);
                    K.Use(RM.StoneDark);
                    Block(at + Vector3.up * F(-0.02f, 0.012f), along ? new Vector3(w - 0.025f, 0.5f, z1 - z0 + 0.03f) : new Vector3(x1 - x0 + 0.03f, 0.5f, w - 0.025f),
                        Yaw(F(-1.2f, 1.2f)), 0.035f, 0.25f);
                    if (Chance(0.45f)) Moss(at + new Vector3(F(-0.2f, 0.2f), 0.255f, F(-0.2f, 0.2f)), Vector3.up, F(0.2f, 0.5f), F(0.12f, 0.24f));
                    a += w;
                }
            }
            Strip(Wx - 0.5f, Ex + 0.5f, Sz - 0.5f, Sz);
            Strip(Wx - 0.5f, Ex + 0.5f, Nz, Nz + 0.5f);
            Strip(Wx - 0.5f, Wx, Sz, Nz);
            Strip(Ex, Ex + 0.5f, Sz, Nz);
        }

        private void Paving()
        {
            float z = Sz + 0.3f;
            while (z < Nz - 0.32f)
            {
                float d = Mathf.Min(F(0.8f, 1.3f), Nz - 0.3f - z);
                if (Nz - 0.3f - z - d < 0.45f) d = Nz - 0.3f - z;
                float x = Wx + 0.3f;
                while (x < Ex - 0.32f)
                {
                    float w = F(0.7f, 1.6f);
                    if (Ex - 0.3f - x - w < 0.45f) w = Ex - 0.3f - x;
                    Vector3 at = new Vector3(x + w * 0.5f, Sy - 0.09f, z + d * 0.5f);
                    K.Use(Chance(0.3f) ? RM.StoneDark : RM.Stone);
                    if (Chance(0.05f)) { Rubble(new Vector3(at.x, Sy - 0.06f, at.z), Mathf.Min(w, d) * 0.4f, 5, 0.16f); K.Use(RM.Earth); Block(at - Vector3.up * 0.05f, new Vector3(w, 0.08f, d), Quaternion.identity); }
                    else Block(at + Vector3.up * F(-0.008f, 0.012f), new Vector3(w - 0.025f, 0.18f, d - 0.025f), Quaternion.Euler(F(-0.5f, 0.5f), F(-0.9f, 0.9f), F(-0.5f, 0.5f)), 0.018f, 0.25f);
                    if (Chance(0.12f)) Moss(new Vector3(x, Sy + 0.005f, z + F(0f, d)), Vector3.up, F(0.12f, 0.4f), F(0.1f, 0.3f));
                    x += w;
                }
                z += d;
            }
        }

        private void Passage()
        {
            float pm = (P0 + P1) * 0.5f;
            for (int side = 0; side < 2; side++)
            {
                float z = side == 0 ? P0 : P1;
                Vector3 n = side == 0 ? Vector3.forward : Vector3.back;
                float y = Cy;
                for (int course = 0; course < 4; course++)
                {
                    float h = 0.55f, x = Wx + 0.45f;
                    while (x < Ex - 0.47f)
                    {
                        float w = F(0.6f, 1.4f);
                        if (Ex - 0.45f - x - w < 0.4f) w = Ex - 0.45f - x;
                        K.Use(RM.StoneDark);
                        Block(new Vector3(x + w * 0.5f, y + h * 0.5f, z) - n * (0.17f - F(0f, 0.035f)), new Vector3(w - 0.02f, h - 0.018f, 0.34f), Yaw(F(-0.8f, 0.8f)), 0.025f, 0.2f);
                        if (course == 0 && Chance(0.3f)) Moss(new Vector3(x + w * 0.5f, y + 0.15f, z) + n * 0.04f, n, 0.3f, 0.15f);
                        if (course == 2 && Chance(0.12f)) Burst(new Vector3(x + w * 0.5f, y + 0.3f, z) + n * 0.04f, n, 0.3f, 4);
                        if (course == 2 && Chance(0.2f)) { K.Use(RM.Stone, true); Motif(Rng.Next(7), new Vector3(x + w * 0.5f, y + 0.27f, z) + n * 0.02f, side == 0 ? Vector3.left : Vector3.right, Vector3.up, n, 0.6f, 0.42f); }
                        x += w;
                    }
                    y += h;
                }
            }
            // beams overhead and worn flags under foot
            for (float x = Wx + 0.75f; x < Ex - 0.5f; x += 0.86f)
            {
                K.Use(RM.StoneDark);
                Block(new Vector3(x, PassTop + 0.16f, pm), new Vector3(F(0.74f, 0.83f), 0.34f, P1 - P0 + 0.3f), Quaternion.Euler(F(-1.5f, 1.5f), F(-2f, 2f), 0f), 0.04f, 0.3f);
            }
            for (float x = Wx + 0.2f; x < Ex - 0.3f; x += 0.92f)
                for (int s = 0; s < 2; s++)
                {
                    K.Use(s == 0 ? RM.StoneDark : RM.Stone);
                    Block(new Vector3(x + 0.4f, Cy - 0.05f + F(-0.008f, 0.01f), P0 + 0.45f + s * 0.9f), new Vector3(0.89f, 0.14f, 0.87f), Yaw(F(-2f, 2f)), 0.02f, 0.3f);
                }
            Rubble(new Vector3(-30.5f, Cy + 0.02f, P0 + 0.28f), 0.28f, 14, 0.2f);
            Rubble(new Vector3(-23.6f, Cy + 0.02f, P1 - 0.28f), 0.28f, 12, 0.2f);
            Litter(new Vector3(-27f, Cy + 0.02f, pm), 0.7f, 9);
        }

        private void Stair(Vector3 foot, Vector3 head, float width)
        {
            K.World();
            Vector3 run = head - foot, flat = new Vector3(run.x, 0f, run.z);
            Vector3 fwd = flat.normalized, right = Vector3.Cross(Vector3.up, fwd);
            var level = Quaternion.LookRotation(fwd);
            var slope = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, right).normalized);
            // the walking ramp
            Solid("Stair_Ramp", (foot + head) * 0.5f - slope * Vector3.up * 0.16f, new Vector3(width, 0.32f, run.magnitude), slope, SurfaceType.Concrete);
            for (int i = 1; i < 4; i++)
            {
                float from = i * 0.25f, h = run.y * from - 0.18f;
                if (h > 0.2f) Solid("Stair_Body", foot + flat * (from + 0.125f) + Vector3.up * (h * 0.5f - 0.1f), new Vector3(width, h + 0.2f, flat.magnitude * 0.25f), level, SurfaceType.Concrete);
            }
            int n = Mathf.RoundToInt(run.y / 0.2f);
            float going = flat.magnitude / n, rise = run.y / n;
            for (int i = 0; i < n; i++)
            {
                float x = -width * 0.5f;
                while (x < width * 0.5f - 0.01f)
                {
                    float w = F(0.6f, 1.3f);
                    if (width * 0.5f - x - w < 0.45f) w = width * 0.5f - x;
                    // worn: the middle stones sit lower
                    float wear = 0.028f * (1f - Mathf.Abs(x + w * 0.5f) / (width * 0.5f));
                    Vector3 at = foot + fwd * (going * (i + 0.5f)) + right * (x + w * 0.5f) + Vector3.up * (rise * (i + 0.62f) - 0.14f - wear);
                    K.Use(Chance(0.2f) ? RM.StoneDark : RM.Stone);
                    Block(at, new Vector3(w - 0.018f, 0.28f, going + 0.07f), level * Quaternion.Euler(F(-1.2f, 1.2f), F(-1.5f, 1.5f), F(-1f, 1f)), 0.032f, 0.3f);
                    x += w;
                }
                if (Chance(0.3f)) Moss(foot + fwd * (going * (i + 0.15f)) + right * ((Chance(0.5f) ? -1f : 1f) * (width * 0.5f - 0.15f)) + Vector3.up * (rise * (i + 1f) - 0.015f), Vector3.up, 0.2f, 0.12f);
                // the filled side under the treads
                float top = rise * i - 0.05f;
                if (top > 0.1f)
                {
                    K.Use(RM.StoneDark);
                    foreach (float s in new[] { -1f, 1f })
                        Block(foot + fwd * (going * (i + 0.5f)) + right * (s * (width * 0.5f - 0.18f)) + Vector3.up * (top * 0.5f - 0.05f), new Vector3(0.34f, top + 0.1f, going - 0.01f), level, 0.02f, 0.2f);
                }
            }
            // sloped cheek stones with a beast's head at the foot
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 off = right * (s * (width * 0.5f + 0.22f));
                Solid("Stair_Cheek", (foot + head) * 0.5f + off + slope * Vector3.up * 0.02f, new Vector3(0.42f, 0.56f, run.magnitude), slope, SurfaceType.Concrete);
                K.Use(RM.Stone);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 at = foot + run * ((i + 0.5f) / 4f) + off + slope * Vector3.up * (0.02f + F(-0.02f, 0.02f));
                    Block(at, new Vector3(0.44f, 0.58f, run.magnitude / 4f - 0.02f), slope * Quaternion.Euler(0f, F(-2f, 2f), F(-2f, 2f)), 0.04f, 0.25f);
                    if (Chance(0.6f)) Moss(at + slope * Vector3.up * 0.3f, slope * Vector3.up, 0.19f, 0.4f);
                }
                Head(foot + off - fwd * 0.1f, Quaternion.LookRotation(-fwd));
            }
        }

        // snout, brow, jaws and teeth of the stair's guardian; looks along q's z
        private void Head(Vector3 at, Quaternion q)
        {
            Vector3 P(float x, float y, float z) => at + q * new Vector3(x, y, z);
            K.Use(RM.StoneDark);
            Block(P(0f, 0.12f, 0.05f), new Vector3(0.56f, 0.3f, 0.62f), q, 0.05f, 0.1f);
            Block(P(0f, 0.55f, 0.02f), new Vector3(0.52f, 0.3f, 0.52f), q * Quaternion.Euler(-6f, 0f, 0f), 0.09f, 0.1f);
            Block(P(0f, 0.5f, 0.36f), new Vector3(0.34f, 0.19f, 0.3f), q * Quaternion.Euler(8f, 0f, 0f), 0.05f, 0.1f);
            Block(P(0f, 0.72f, 0.2f), new Vector3(0.6f, 0.1f, 0.2f), q * Quaternion.Euler(-14f, 0f, 0f), 0.025f, 0.2f);
            foreach (float s in new[] { -1f, 1f })
            {
                Disc(P(s * 0.17f, 0.62f, 0.285f), q * Vector3.right, Vector3.up, q * Vector3.forward, 0.065f, 0.045f);
                K.Use(RM.Black, true);
                Disc(P(s * 0.17f, 0.62f, 0.333f), q * Vector3.right, Vector3.up, q * Vector3.forward, 0.028f, 0.008f);
                K.Use(RM.StoneNew, true);
                for (int i = 0; i < 3; i++)
                {
                    Vector3 root = P(s * (0.05f + i * 0.045f), 0.41f, 0.49f - i * 0.06f);
                    K.Tube(new[] { root, root - Vector3.up * 0.1f }, 0.022f, 0.004f, 5);
                }
                K.Use(RM.StoneDark);
            }
        }
    }
}
