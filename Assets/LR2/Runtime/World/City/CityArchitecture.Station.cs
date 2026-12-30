using System;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// The station under the crossing: two tracks in their beds, three platforms, a car that stands where its power went, tiles, iron, dead signs, an aid post
    /// (south) and a shelter (north). The south half is written; the north is its half turn, as in the plan.
    /// </summary>
    public static partial class CityArchitecture
    {
        private const float Pf = -5f, Bed = -5.95f, Mid = -4.1f, EdgeW = -5.75f, EdgeE = -2.45f;

        /// <summary>A piece of the sheet of signs on a front (pixels of the 2048 x 1024 sheet, from its top left corner).</summary>
        private static void Pic(in Face f, float x0, float y0, float x1, float y1, float d, int px, int py, int pw, int ph)
        {
            float u0 = px / 2048f, u1 = (px + pw) / 2048f, v1 = 1f - py / 1024f, v0 = 1f - (py + ph) / 1024f;
            s.Quad(CityMaterials.Signs, f.P(x0, y0, d), f.P(x0, y1, d), f.P(x1, y1, d), f.P(x1, y0, d), f.n, f.r, new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0), default, default, default, default);
        }
        private static Face Looking(Vector3 at, Vector3 n, float width) { Vector3 r = Vector3.Cross(Vector3.up, -n); return new Face(at - r * (width * 0.5f), r, n, width); }

        /// <summary>An iron column: two flanges and a web with rivets, a foot of concrete, rust where the water stood.</summary>
        private static void IronColumn(in CityPlan.Box b, System.Random rnd)
        {
            Vector3 o = new Vector3(b.Centre.x, b.min.y, b.Centre.z); float w = b.Size.x, h = b.Size.y, t = 0.03f;
            float rust = R(rnd, 0.22f, 0.5f); string paint = CityMaterials.Green;
            void B(string m, float x0, float y0, float z0, float x1, float y1, float z1, int cell) => s.Box(m, o.x + x0, o.y + y0, o.z + z0, o.x + x1, o.y + y1, o.z + z1, cell);
            B(Concrete, -w * 0.5f, 0f, -w * 0.5f, w * 0.5f, 0.12f, w * 0.5f, 50); float q = w * 0.5f;
            foreach (int e in new[] { -1, 1 })
            {
                B("MetalRust", -q, 0.12f, e > 0 ? q - t : -q, q, 0.12f + rust, e > 0 ? q : -q + t, 57); B(paint, -q, 0.12f + rust, e > 0 ? q - t : -q, q, h - 0.42f, e > 0 ? q : -q + t, 57);
                // angles that hold the web, and their rivets
                foreach (int a in new[] { -1, 1 }) { B(paint, a > 0 ? 0.012f : -0.07f, 0.12f + rust, e > 0 ? q - t - 0.06f : -q + t, a > 0 ? 0.07f : -0.012f, h - 0.42f, e > 0 ? q - t : -q + t + 0.06f, 58); }
                if (w > 0.4f) for (float y = 0.3f; y < h - 0.5f; y += 0.18f) foreach (int a in new[] { -1, 1 }) s.Tube(paint, o + new Vector3(a * 0.1f, y, e * (q - 0.001f)), o + new Vector3(a * 0.1f, y, e * (q + 0.012f)), 0.016f, 6, 57, true);
            }
            B("MetalRust", -0.012f, 0.12f, -q + t, 0.012f, 0.12f + rust, q - t, 57); B(paint, -0.012f, 0.12f + rust, -q + t, 0.012f, h - 0.42f, q - t, 57);
            // the head
            B(paint, -q - 0.05f, h - 0.46f, -q - 0.05f, q + 0.05f, h - 0.42f, q + 0.05f, 58);
        }

        private static void Station(CityContext c)
        {
            const string Iron = "MetalRust";
            var all = c.Rng("station");
            s.Use("Station", c.Structures);

            // ---- the ceiling: painted plaster between the beams, none where the road will fall or stairs go up
            float[] xs = { -13.5f, -10.4f, -8.5f, -5.75f, -2.05f, 1f, 2.05f, 5.75f, 8f, 10.4f, 13.5f }, zs = { -30f, -28.5f, -25.5f, -23.1f, -19.5f, -17f, -13f, -10.5f, -6f, -3f, 0f, 3f, 6f, 10.5f, 13.5f, 17f, 19.5f, 23.1f, 25.5f, 28.5f, 30f };
            bool Hole(float x, float z) => (x > 1f && x < 8f && z > -13f && z < -6f) || (x > 10.4f && z > -23.1f && z < -17f) || (x < -10.4f && z > 17f && z < 23.1f);
            for (int i = 0; i + 1 < xs.Length; i++) for (int j = 0; j + 1 < zs.Length; j++)
            {
                if (Hole((xs[i] + xs[i + 1]) * 0.5f, (zs[j] + zs[j + 1]) * 0.5f)) continue;
                s.Flat(CityMaterials.Ceiling, new Vector3(xs[i], -1.012f, zs[j + 1]), new Vector3(xs[i], -1.012f, zs[j]), new Vector3(xs[i + 1], -1.012f, zs[j]), new Vector3(xs[i + 1], -1.012f, zs[j + 1]), 48 + all.Next(8));
            }
            for (float z = -28.5f; z < 29f; z += 3f)
            {
                bool cut = z > -13.2f && z < -5.8f;
                foreach (var (a, b) in cut ? new[] { (-13.4f, 0.8f), (8.2f, 13.4f) } : new[] { (-13.4f, 13.4f) })
                {
                    if (!cut && z > -23.2f && z < -16.9f) { Beam(-13.4f, 10.3f); break; }
                    if (z < 23.2f && z > 16.9f) { Beam(-10.3f, 13.4f); break; }
                    Beam(a, b);
                }
                void Beam(float a, float b) { s.Box(CityMaterials.Green, a, -1.38f, z - 0.012f, b, -1f, z + 0.012f, 57); s.Box(CityMaterials.Green, a, -1.40f, z - 0.11f, b, -1.38f, z + 0.11f, 58); s.Box(CityMaterials.Green, a, -1.05f, z - 0.11f, b, -1.03f, z + 0.11f, 58); }
            }

            // ---- the walls: white tiles, a band of mosaic, a brown foot, pipes and cables under the ceiling
            foreach (var b in CityPlan.Solids)
            {
                if (!b.name.Contains("_Sub_Wall") && !b.name.Contains("_Sub_StairWall")) continue;
                var rnd = c.Rng("tiles" + b.name);
                bool stair = b.name.Contains("StairWall");
                foreach (int side in stair ? new[] { 1, 3 } : new[] { Mathf.Abs(b.Centre.x) > 13.45f ? b.Centre.x > 0f ? 3 : 1 : b.Centre.z < 0f ? 2 : 0 })
                {
                    var f = Face.Of(b.min.x, b.min.z, b.max.x, b.max.z, side); float lo = b.min.y, w = f.width; bool whole = lo < -4.9f;
                    for (float x = 0f; x < w - 0.01f;)
                    {
                        float e = Mathf.Min(w, x + 3.8f), y0 = Mathf.Max(lo, -4.82f);
                        Front(f, CityMaterials.WallTile, x, y0, e, -2.05f, 0.006f, new Dirt(48 + rnd.Next(8), x, -5f, 3.8f, 4f));
                        Front(f, CityMaterials.WallTile, x, Mathf.Max(lo, -1.78f), e, -1f, 0.006f, new Dirt(56 + rnd.Next(8), x, -2f, 3.8f, 1f));
                        if (whole) Front(f, BrickDark, x, -5f, e, -4.82f, 0.02f, All(48 + rnd.Next(8)));
                        x = e;
                    }
                    for (float x = 0f; x < w - 0.01f; x += 4.32f) { float e = Mathf.Min(w, x + 4.32f); if (lo < -2.05f) Pic(f, x, -2.05f, e, -1.78f, 0.008f, 0, 256, Mathf.RoundToInt(1024 * (e - x) / 4.32f), 64); }
                    if (!stair)
                    {
                        foreach (var (y, r, m, d) in new[] { (-1.28f, 0.055f, Iron, 0.12f), (-1.42f, 0.03f, "MetalDark", 0.1f), (-1.50f, 0.022f, "MetalDark", 0.09f), (-1.56f, 0.022f, "MetalDark", 0.09f) }) s.Tube(m, f.P(0f, y, d), f.P(w, y, d), r, 8);
                        for (float x = 0.6f; x < w; x += 2.4f) s.Box("MetalDark", f.P(x, -1.42f, 0.06f), new Vector3(0.05f, 0.4f, 0.12f), Quaternion.LookRotation(f.n), 57);
                    }
                    if (!whole || stair) continue;
                    // tablets with the name of the stop, maps, posters: what the soot and the damp left of them
                    bool end = side == 0 || side == 2; int n = 0;
                    for (float x = 2.2f; x < w - 1.6f; x += end ? 3.4f : 3.1f, n++)
                    {
                        Vector3 p = f.P(x, -3.4f, 0.45f);
                        if (Taken(p + new Vector3(-0.3f, -0.4f, -0.3f), p + new Vector3(0.3f, 0.6f, 0.3f))) continue;
                        if (n % 3 == 0) { Slat(f, "MetalDark", x - 1.24f, x + 1.24f, -3.21f, -2.55f, 0f, 0.012f, 58); Pic(f, x - 1.2f, -3.18f, x + 1.2f, -2.58f, 0.014f, end ? 1024 : 0, 0, 1024, 256); }
                        else if (rnd.Next(4) > 0)
                        {
                            int k = rnd.Next(3); Slat(f, CityMaterials.Steel, x - 0.50f, x + 0.50f, -3.88f, -2.42f, 0f, 0.03f, 58);
                            Pic(f, x - 0.45f, -3.83f, x + 0.45f, -2.48f, 0.033f, k * 320, 512, 320, 480);
                        }
                    }
                }
            }

            // ---- floors of the platforms
            foreach (var (x0, x1) in new[] { (-13.5f, EdgeW), (EdgeE, -EdgeE), (-EdgeW, 13.5f) })
                for (float z = -30f; z < 29.9f; z += 3.75f) for (float x = x0; x < x1 - 0.05f;) { float e = Mathf.Min(x1, x + 3.9f); if (x1 - e < 0.6f) e = x1; s.Flat(CityMaterials.Platform, new Vector3(x, Pf + 0.006f, z), new Vector3(x, Pf + 0.006f, z + 3.75f), new Vector3(e, Pf + 0.006f, z + 3.75f), new Vector3(e, Pf + 0.006f, z), 48 + all.Next(8)); x = e; }

            foreach (var b in CityPlan.Solids) if (b.name.Contains("_Sub_Column_") || b.name.Contains("Fx_Pillar")) IronColumn(b, c.Rng(b.name));

            for (int h = 0; h < 2; h++) Half(c, h == 0);
        }

        /// <summary>One track with its platforms, in the coordinates of the south half.</summary>
        private static void Half(CityContext c, bool south)
        {
            const string Iron = "MetalRust";
            var rnd = c.Rng("station" + (south ? "S" : "N"));
            float g = south ? 1f : -1f; var turn = Quaternion.Euler(0f, south ? 0f : 180f, 0f);
            Vector3 P(float x, float y, float z) => new Vector3(x * g, y, z * g);
            Vector3 V(float x, float z) => new Vector3(x * g, 0f, z * g);
            float R_(float a, float b) => R(rnd, a, b);
            void B(string m, float x0, float y0, float z0, float x1, float y1, float z1, int cell = 57) => s.Box(m, P((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, y1 - y0, z1 - z0), turn, cell);
            void F(string m, float x0, float z0, float x1, float z1, float y, int cell = 57) => s.Flat(m, P(x0, y, z0), P(x0, y, z1), P(x1, y, z1), P(x1, y, z0), cell);
            void T(string m, float x0, float y0, float z0, float x1, float y1, float z1, float r, int n = 6, bool caps = false) => s.Tube(m, P(x0, y0, z0), P(x1, y1, z1), r, n, 57, caps);
            void M(string m, float x, float y, float z, float yaw, float k = 1f) => s.Model(m, P(x, y, z), turn * Quaternion.Euler(0f, yaw, 0f), Vector3.one * k);
            Face Fc(float x, float y, float z, float nx, float nz, float w) => Looking(P(x, y, z), V(nx, nz), w);

            // ---- edges: a stone lip and plates of yellow, some lost
            foreach (int e in new[] { -1, 1 })
            {
                float x = e < 0 ? EdgeW : EdgeE;
                for (float z = -30f; z < 29.9f; z += 1.5f) B(Concrete, e < 0 ? x - 0.30f : x - 0.03f, Pf - 0.12f, z + 0.005f, e < 0 ? x + 0.03f : x + 0.30f, Pf + 0.010f, z + 1.495f, 48 + rnd.Next(8));
                for (float z = -30f; z < 29.9f; z += 0.75f) if (rnd.Next(11) > 0) { float a = e < 0 ? x - 0.92f : x + 0.32f; B("PaintYellow", a, Pf, z + 0.006f, a + 0.6f, Pf + 0.013f, z + 0.744f, 48 + rnd.Next(8)); }
            }

            // ---- the bed: ballast, sleepers, rails, the third rail under its board, water that found no drain
            for (float z = -24f; z < 36f; z += 2.5f) F("Roof", EdgeW, z, EdgeE, Mathf.Min(36.4f, z + 2.5f), Bed + 0.025f, 48 + rnd.Next(8));
            for (float z = -8.68f; z < 36.2f; z += 0.61f) Board("Wood", P(Mid + R_(-0.04f, 0.04f), Bed + 0.043f + R_(-0.01f, 0.006f), z + 0.115f), new Vector3(2.44f, 0.085f, 0.23f), turn * Quaternion.Euler(0f, R_(-1.5f, 1.5f), 0f), 48 + rnd.Next(8));
            foreach (int e in new[] { -1, 1 })
            {
                float x = Mid + e * 0.7175f;
                B(Iron, x - 0.065f, Bed + 0.08f, -9f, x + 0.065f, Bed + 0.10f, 36.4f); B(Iron, x - 0.01f, Bed + 0.10f, -9f, x + 0.01f, Bed + 0.19f, 36.4f); B(Iron, x - 0.034f, Bed + 0.19f, -9f, x + 0.034f, Bed + 0.228f, 36.4f); B(CityMaterials.Rail, x - 0.026f, Bed + 0.2285f, -9f, x + 0.026f, Bed + 0.230f, 36.4f);
                for (float z = -3.7f; z < 36f; z += 1.83f) { B(Iron, x - 0.12f, Bed + 0.082f, z - 0.09f, x + 0.12f, Bed + 0.094f, z + 0.14f); }
            }
            B(Iron, EdgeW + 0.30f, Bed + 0.16f, -4f, EdgeW + 0.38f, Bed + 0.25f, 36.4f); for (float z = -4f; z < 35f; z += 2.6f) { if (rnd.Next(5) > 0) B(CityMaterials.Planks, EdgeW + 0.24f, Bed + 0.36f, z, EdgeW + 0.50f, Bed + 0.395f, z + 2.56f, 48 + rnd.Next(8)); B("MetalDark", EdgeW + 0.28f, Bed, z + 0.4f, EdgeW + 0.40f, Bed + 0.16f, z + 0.5f); B("MetalDark", EdgeW + 0.24f, Bed + 0.1f, z + 0.4f, EdgeW + 0.27f, Bed + 0.37f, z + 0.46f); }
            for (float z = -3.6f; z < 34f;)
            {
                float l = R_(1.6f, 5f), w0 = R_(0.24f, 0.55f), w1 = R_(0.24f, 0.55f);
                for (int k = 0; k < 8; k++)      // ends rounded
                {
                    float a = k / 8f, b = (k + 1) / 8f, wa = Mathf.Lerp(w0, w1, a) * Mathf.Sqrt(Mathf.Max(0.02f, 1f - Mathf.Pow(2f * a - 1f, 4f))), wb = Mathf.Lerp(w0, w1, b) * Mathf.Sqrt(Mathf.Max(0.02f, 1f - Mathf.Pow(2f * b - 1f, 4f)));
                    s.Flat(CityMaterials.Water, P(Mid - wa, Bed + 0.05f, z + l * a), P(Mid - wb, Bed + 0.05f, z + l * b), P(Mid + wb, Bed + 0.05f, z + l * b), P(Mid + wa, Bed + 0.05f, z + l * a), 57);
                }
                z += l + R_(0.3f, 1.6f);
            }
            foreach (int e in new[] { -1, 1 }) for (float z = -24.4f; z < 30f; z += 3.4f)      // walls of the trough
            {
                float x = e < 0 ? EdgeW + 0.006f : EdgeE - 0.006f, z1 = Mathf.Min(30.4f, z + 3.4f); float a = e < 0 ? z1 : z, b = e < 0 ? z : z1;
                s.Flat(Concrete, P(x, Bed, b), P(x, Pf - 0.12f, b), P(x, Pf - 0.12f, a), P(x, Bed, a), 48 + rnd.Next(8));
            }
            for (int k = 0; k < 46; k++)
            {
                float x = R_(EdgeW + 0.6f, EdgeE - 0.2f), z = R_(-3.6f, 34f); if (z > 4f && z < 16.2f) continue;
                switch (rnd.Next(4))
                {
                    case 0: s.Model("can", P(x, Bed + 0.08f, z), Quaternion.Euler(90f, R_(0f, 360f), 0f), Vector3.one * 0.8f); break;
                    case 1: Vector3 q = P(x, Bed + 0.09f + k * 0.0004f, z); var u = Quaternion.Euler(R_(-6f, 6f), R_(0f, 360f), R_(-6f, 6f)); s.Flat(CityMaterials.PaintWhite, q + u * new Vector3(-0.1f, 0f, -0.14f), q + u * new Vector3(-0.1f, 0f, 0.14f), q + u * new Vector3(0.1f, 0f, 0.14f), q + u * new Vector3(0.1f, 0f, -0.14f), 48 + rnd.Next(8)); break;
                    default: s.Lump(rnd.Next(2) == 0 ? "Concrete" : "BrickDark", P(x, Bed + 0.05f, z), new Vector3(R_(0.06f, 0.24f), R_(0.05f, 0.14f), R_(0.06f, 0.2f)), Quaternion.Euler(R_(-20f, 20f), R_(0f, 360f), 0f), rnd, 0.6f, 57); break;
                }
            }

            // ---- the south end of the bed is filled: the tunnel fell in
            for (float z = -30f; z < -24.1f; z += 2f) F("Rubble", EdgeW, z, EdgeE, z + 2f, Pf - 0.03f, 48 + rnd.Next(8));
            for (int k = 0; k < 150; k++) { float t = (float)rnd.NextDouble(), z = -30f + 5.9f * t * t, q = R_(0.10f, 0.46f) * (1.15f - t); s.Lump(rnd.Next(3) == 0 ? "BrickDark" : "Concrete", P(R_(EdgeW, EdgeE), Pf + 0.02f * q, z), new Vector3(q, q * 0.5f, q * R_(0.6f, 1f)), Quaternion.Euler(R_(-14f, 14f), R_(0f, 360f), R_(-14f, 14f)), rnd, 0.6f, 48 + rnd.Next(8)); }
            for (int k = 0; k < 120; k++) { float y = R_(0f, 1.7f), q = R_(0.18f, 0.55f) * (1.1f - y * 0.35f); s.Lump(rnd.Next(3) == 0 ? "BrickDark" : "Concrete", P(R_(EdgeW + y * 0.4f, EdgeE - y * 0.4f), Pf + y, -29.95f + (1.8f - y) * 0.26f * (float)rnd.NextDouble()), new Vector3(q, q * 0.7f, q * 0.8f), Quaternion.Euler(R_(-30f, 30f), R_(0f, 360f), R_(-30f, 30f)), rnd, 0.55f, 48 + rnd.Next(8)); }

            // ---- a deck of timber over the bed, where the squads cross
            for (float z = 4.5f; z < 14.45f;) { float w = Mathf.Min(14.5f - z, R_(0.17f, 0.26f)); Board(rnd.Next(5) == 0 ? "Wood" : CityMaterials.Planks, P(Mid + R_(-0.03f, 0.03f), Pf - 0.025f + R_(-0.004f, 0.006f), z + w * 0.5f), new Vector3(3.26f + R_(0f, 0.07f), 0.05f, w - 0.011f), turn, 48 + rnd.Next(8)); z += w; }
            foreach (float z in new[] { 4.56f, 14.44f }) { B("Wood", EdgeW, Pf - 0.27f, z - 0.06f, EdgeE, Pf - 0.05f, z + 0.06f, 50); foreach (float x in new[] { -5.6f, -4.5f, -2.55f }) B("Wood", x - 0.08f, Bed, z - 0.07f, x + 0.08f, Pf - 0.27f, z + 0.07f, 50); }
            for (int k = 0; k < 2; k++) { float z = k == 0 ? 4.68f : 14.32f; Vector3 a = P(EdgeW, Bed, z), b = P(EdgeE, Bed, z); Vector3 up = Vector3.up * 0.9f; if (k == 0) s.Flat("MetalDark", a, a + up, b + up, b, 60); else s.Flat("MetalDark", b, b + up, a + up, a, 60); }

            // ---- the tunnel, and the train that never came in
            foreach (int e in new[] { -1, 1 }) for (int k = 0; k < 4; k++) T(k == 1 ? Iron : "MetalDark", e < 0 ? EdgeW + 0.07f : EdgeE - 0.07f, -3.2f + k * 0.16f, 30.4f, e < 0 ? EdgeW + 0.07f : EdgeE - 0.07f, -3.2f + k * 0.16f, 36.4f, 0.03f + 0.01f * (k % 2));
            B("Concrete", EdgeW - 0.35f, -1.95f, 29.86f, EdgeE + 0.35f, -1.72f, 30.0f, 49); foreach (int e in new[] { -1, 1 }) B("Concrete", e < 0 ? EdgeW - 0.35f : EdgeE, Pf, 29.88f, e < 0 ? EdgeW : EdgeE + 0.35f, -1.95f, 30.0f, 49);
            {
                var f = Fc(Mid, 0f, 35.2f, 0f, -1f, 3f);
                B(CityMaterials.Steel, -5.6f, -5.35f, 35.21f, -2.6f, -2.4f, 36.4f, 50); for (int k = 0; k < 6; k++) { float a = k / 6f * Mathf.PI, b = (k + 1) / 6f * Mathf.PI; s.Flat(CityMaterials.Steel, P(Mid - 1.5f * Mathf.Cos(b), -2.4f + 0.3f * Mathf.Sin(b), 35.21f), P(Mid - 1.5f * Mathf.Cos(b), -2.4f + 0.3f * Mathf.Sin(b), 36.4f), P(Mid - 1.5f * Mathf.Cos(a), -2.4f + 0.3f * Mathf.Sin(a), 36.4f), P(Mid - 1.5f * Mathf.Cos(a), -2.4f + 0.3f * Mathf.Sin(a), 35.21f), 57); Vector3 m = P(Mid, -2.4f, 35.21f); s.Triangle(CityMaterials.Steel, m, P(Mid - 1.5f * Mathf.Cos(a), -2.4f + 0.3f * Mathf.Sin(a), 35.21f), P(Mid - 1.5f * Mathf.Cos(b), -2.4f + 0.3f * Mathf.Sin(b), 35.21f), f.n, f.r, Vector2.zero, Vector2.right, Vector2.up); }
                Slat(f, "MetalDark", 0f, 3f, -5.45f, -5.1f, 0f, 0.05f, 50); Pic(f, 0.1f, -5.08f, 2.9f, -4.72f, 0.004f, 1152, 880, 896, 112);
                foreach (int e in new[] { -1, 1 })
                {
                    float x = 1.5f + e * 1.0f; Slat(f, "MetalDark", x - 0.38f, x + 0.38f, -3.95f, -2.95f, 0f, 0.025f, 57); Slat(f, "Glass", x - 0.33f, x + 0.33f, -3.90f, -3.0f, 0.02f, 0.028f, 57);
                    s.Tube(CityMaterials.Rail, f.P(x, -4.42f, 0f), f.P(x, -4.42f, 0.05f), 0.115f, 14, 57, true); s.Tube("Glass", f.P(x, -4.42f, 0.05f), f.P(x, -4.42f, 0.054f), 0.095f, 14, 57, true);
                }
                Slat(f, "MetalDark", 1.10f, 1.90f, -5.1f, -2.75f, 0f, 0.02f, 57); Slat(f, CityMaterials.Steel, 1.14f, 1.86f, -5.06f, -2.79f, 0.02f, 0.03f, 50); Slat(f, "Glass", 1.24f, 1.76f, -3.85f, -3.0f, 0.03f, 0.036f, 57);
                Pic(f, 0.95f, -2.72f, 2.05f, -2.42f, 0.034f, 1152, 640, 448, 128); Pic(f, 0.25f, -2.86f, 0.75f, -2.62f, 0.008f, 1152, 768, 224, 112);
            }
            for (int k = 0; k < 2; k++) { T("MetalDark", EdgeE - 0.12f, -2.9f + k * 0.26f, 31.6f, EdgeE - 0.12f, -2.9f + k * 0.26f, 31.42f, 0.085f, 10, true); } B("MetalDark", EdgeE - 0.24f, -3.05f, 31.6f, EdgeE, -2.45f, 31.7f);

            Car(c, south, rnd);

            // ---- turnstiles
            for (int k = 0; k < 4; k++)
            {
                float z = -29.4f + 1.2f * k;
// a cabinet of brushed steel on a dark plinth: round ends, seams, a black deck with the reader, a coin panel; no tombstone
                B("MetalDark", 9.02f, Pf, z - 0.145f, 9.98f, Pf + 0.09f, z + 0.145f);
                foreach (float x in new[] { 9.02f, 9.98f }) { T("MetalDark", x, Pf, z, x, Pf + 0.09f, z, 0.145f, 14, true); T(CityMaterials.Steel, x, Pf + 0.09f, z, x, Pf + 0.90f, z, 0.118f, 14, true); T("MetalDark", x, Pf + 0.90f, z, x, Pf + 0.93f, z, 0.128f, 14, true); }
                B(CityMaterials.Steel, 9.02f, Pf + 0.09f, z - 0.118f, 9.98f, Pf + 0.90f, z + 0.118f, 57); B("MetalDark", 9.02f, Pf + 0.90f, z - 0.128f, 9.98f, Pf + 0.93f, z + 0.128f);
                foreach (float e in new[] { -1f, 1f })
                {
                    float o = z + e * 0.119f;
                    B("MetalDark", 9.10f, Pf + 0.16f, Mathf.Min(o, o + e * 0.004f), 9.36f, Pf + 0.60f, Mathf.Max(o, o + e * 0.004f)); B("MetalDark", 9.64f, Pf + 0.16f, Mathf.Min(o, o + e * 0.004f), 9.90f, Pf + 0.60f, Mathf.Max(o, o + e * 0.004f));
                    B(CityMaterials.Steel, 9.12f, Pf + 0.18f, Mathf.Min(o, o + e * 0.007f), 9.34f, Pf + 0.58f, Mathf.Max(o, o + e * 0.007f)); B(CityMaterials.Steel, 9.66f, Pf + 0.18f, Mathf.Min(o, o + e * 0.007f), 9.88f, Pf + 0.58f, Mathf.Max(o, o + e * 0.007f));
                    B("MetalDark", 9.02f, Pf + 0.66f, Mathf.Min(o, o + e * 0.003f), 9.98f, Pf + 0.672f, Mathf.Max(o, o + e * 0.003f));
                }
                B("Glass", 9.06f, Pf + 0.93f, z - 0.09f, 9.24f, Pf + 0.955f, z + 0.09f); B("Glass", 9.76f, Pf + 0.93f, z - 0.09f, 9.94f, Pf + 0.955f, z + 0.09f);
                Pic(Fc(10.10f, 0f, z, 1f, 0f, 0.2f), 0f, Pf + 0.5f, 0.2f, Pf + 0.87f, 0.002f, 960, 640, 192, 352); Pic(Fc(8.90f, 0f, z, -1f, 0f, 0.2f), 0f, Pf + 0.5f, 0.2f, Pf + 0.87f, 0.002f, 960, 640, 192, 352);
                if (k == 2) continue;           // torn out
                for (int a = 0; a < 3; a++) { float t = (a * 120f + 20f + k * 11f) * Mathf.Deg2Rad; T(CityMaterials.Rail, 9.5f, Pf + 0.84f, z + 0.13f, 9.5f + Mathf.Sin(t) * 0.33f, Pf + 0.84f - 0.18f + Mathf.Cos(t) * 0.24f, z + 0.52f, 0.017f, 7, true); }
                s.Tube(CityMaterials.Steel, P(9.5f, Pf + 0.82f, z + 0.12f), P(9.5f, Pf + 0.80f, z + 0.2f), 0.07f, 10, 57, true);
            }

            // ---- the booth of the agent
            {
                float x0 = 11.2f, x1 = 13.49f, z0 = -16.6f, z1 = -14.4f, y = Pf;
                B(CityMaterials.Enamel, x0 + 0.03f, y, z0 + 0.03f, x1, y + 0.98f, z1 - 0.03f, 50); B("MetalDark", x0, y, z0, x1, y + 0.1f, z1, 50); B(CityMaterials.Steel, x0 - 0.03f, y + 0.98f, z0 - 0.03f, x1, y + 1.03f, z1 + 0.03f, 58);
                B("Glass", x0 + 0.05f, y + 1.03f, z0 + 0.05f, x1, y + 2.1f, z1 - 0.05f, 57); B(CityMaterials.Steel, x0, y + 2.1f, z0, x1, y + 2.5f, z1, 58); B(CityMaterials.Steel, x0 - 0.06f, y + 2.46f, z0 - 0.06f, x1, y + 2.5f, z1 + 0.06f, 57);
                foreach (float z in new[] { z0 + 0.03f, z0 + 0.74f, z1 - 0.74f, z1 - 0.03f }) B(CityMaterials.Steel, x0 + 0.01f, y + 1.03f, z - 0.03f, x0 + 0.07f, y + 2.1f, z + 0.03f); foreach (float x in new[] { x0 + 0.75f, x0 + 1.5f }) foreach (float z in new[] { z0 + 0.04f, z1 - 0.04f }) B(CityMaterials.Steel, x - 0.03f, y + 1.03f, z - 0.03f, x + 0.03f, y + 2.1f, z + 0.03f);
                var f = Fc(x0, 0f, -15.5f, -1f, 0f, 2.2f); Pic(f, 0.3f, y + 2.15f, 1.9f, y + 2.45f, 0.004f, 512, 336, 512, 160); Slat(f, CityMaterials.Steel, 0.85f, 1.35f, y + 1.03f, y + 1.12f, -0.02f, 0.14f, 58);
                for (int k = 0; k < 2; k++) { Vector3 hit = f.P(0.55f + k * 0.95f, y + 1.55f + 0.2f * k, -0.046f); for (int a = 0; a < 11; a++) { float t = a * 0.571f + R_(-0.2f, 0.2f), l = R_(0.08f, 0.36f); s.Bar(CityMaterials.GlassEdge, hit, hit + f.r * (Mathf.Cos(t) * l) + Vector3.up * (Mathf.Sin(t) * l), 0.002f, 57); } }
            }

            // ---- benches
            foreach (int e in new[] { 0, 1 })
            {
                float x0 = e == 0 ? -0.35f : 12.97f, x1 = e == 0 ? 0.35f : 13.45f, z0 = e == 0 ? -21f : -9.6f; int n = e == 0 ? 6 : 4;
                for (int k = 0; k < n; k++) { float a = Mathf.Lerp(x0, x1, k / (float)n), b = Mathf.Lerp(x0, x1, (k + 1) / (float)n); if (k == 2 && e == 0) continue; B("Wood", a + 0.006f, Pf + 0.43f, z0, b - 0.006f, Pf + 0.475f, z0 + 2.4f, 48 + rnd.Next(8)); }
                foreach (float z in new[] { 0.12f, 1.2f, 2.28f }) { B(Iron, x0 + 0.05f, Pf, z0 + z - 0.03f, x0 + 0.10f, Pf + 0.43f, z0 + z + 0.03f); B(Iron, x1 - 0.10f, Pf, z0 + z - 0.03f, x1 - 0.05f, Pf + 0.43f, z0 + z + 0.03f); B(Iron, x0 + 0.02f, Pf + 0.40f, z0 + z - 0.03f, x1 - 0.02f, Pf + 0.43f, z0 + z + 0.03f); B(Iron, x0 + 0.04f, Pf + 0.62f, z0 + z - 0.025f, x1 - 0.04f, Pf + 0.65f, z0 + z + 0.025f); B(Iron, x0 + 0.04f, Pf + 0.47f, z0 + z - 0.02f, x0 + 0.08f, Pf + 0.63f, z0 + z + 0.02f); B(Iron, x1 - 0.08f, Pf + 0.47f, z0 + z - 0.02f, x1 - 0.04f, Pf + 0.63f, z0 + z + 0.02f); }
            }
            M("suitcase", 0.05f, Pf + 0.475f, -20.4f, 78f, 0.9f); s.Blob(CityMaterials.Cloth, P(0f, Pf + 0.53f, -19.3f), new Vector3(0.42f, 0.13f, 0.6f), turn * Quaternion.Euler(0f, 14f, 0f), 0.6f, 12, 5);

            // ---- hanging signs, black, dead
            void Hang(float x, float z, float w, float hh, int px, int py, int pw, int ph, float drop = 0f)
            {
                float y = -2.42f; var q = turn * Quaternion.Euler(0f, 0f, drop); Vector3 o = P(x, y + hh * 0.5f, z);
                s.Box("MetalDark", o, new Vector3(w + 0.04f, hh + 0.04f, 0.09f), q, 58); foreach (int e in new[] { -1, 1 }) { T("MetalDark", x + e * w * 0.38f, y + hh, z, x + e * w * 0.38f, -1.02f, z, 0.012f, 5); }
                foreach (int e in new[] { -1, 1 })
                {
                    Vector3 n = V(0f, e), r = q * Vector3.Cross(Vector3.up, -new Vector3(0f, 0f, e)); var f = new Face(new Vector3(o.x, 0f, o.z) - new Vector3(r.x, 0f, r.z) * (w * 0.5f), new Vector3(r.x, 0f, r.z).normalized, n, w); Pic(f, 0f, y, w, y + hh, 0.047f, px, py, pw, ph);
                }
            }
            Hang(-10.6f, -14.2f, 2.2f, 0.41f, 1024, 256, 1024, 192); Hang(0f, -24f, 2.2f, 0.41f, 1024, 448, 1024, 192); Hang(0f, -6.6f, 2.2f, 0.41f, 1024, 256, 1024, 192); Hang(12f, -25.2f, 1.1f, 0.41f, 0, 320, 512, 192); Hang(9.6f, -24.2f, 1.1f, 0.41f, 0, 320, 512, 192);
            { var f = Fc(-13.48f, 0f, -5f, 1f, 0f, 3f); Slat(f, CityMaterials.Steel, 0.0f, 3f, -2.52f, -2.02f + 0.0f, 0.0f, 0.01f, 58); Pic(f, 0.03f, -2.50f, 2.97f, -2.04f, 0.012f, 1376, 768, 672, 112); }

            // ---- wires that came down
            for (int k = 0; k < 9; k++)
            {
                float x = R_(-13f, 0.6f), z = R_(-28f, 28f), x1 = x + R_(-1.4f, 1.4f), z1 = z + R_(0.8f, 2.6f), sag = R_(0.25f, 0.9f); Vector3 was = P(x, -1.3f, z); bool loose = k % 3 == 0;
                for (int i = 1; i <= 9; i++) { float t = i / 9f; Vector3 to = loose ? P(x + (x1 - x) * t * 0.25f, -1.3f - t * (sag + 0.6f), z + 0.12f * Mathf.Sin(t * 5f)) : P(Mathf.Lerp(x, x1, t), -1.3f - 4f * sag * t * (1f - t), Mathf.Lerp(z, z1, t)); s.Tube("MetalDark", was, to, 0.009f, 5); was = to; }
            }
            // plaster and tiles that fell, paper, along the walls and on the floors
            for (int k = 0; k < 170; k++)
            {
                float x = rnd.Next(3) > 0 ? -13.45f + R_(0f, 1f) * R_(0f, 1f) * 3f : R_(-13f, EdgeW - 0.4f), z = R_(-29.5f, 29.5f), q = R_(0.02f, 0.14f);
                if (rnd.Next(5) == 0) { Vector3 o = P(rnd.Next(2) == 0 ? x : R_(-2f, 2f), Pf + 0.012f + k * 0.0001f, z); var u = Quaternion.Euler(0f, R_(0f, 360f), 0f); s.Flat(CityMaterials.PaintWhite, o + u * new Vector3(-0.1f, 0f, -0.14f), o + u * new Vector3(-0.1f, 0f, 0.14f), o + u * new Vector3(0.1f, R_(0f, 0.03f), 0.14f), o + u * new Vector3(0.1f, 0f, -0.14f), 48 + rnd.Next(8)); }
                else s.Lump(rnd.Next(2) == 0 ? "Plaster" : "Concrete", P(x, Pf + 0.01f, z), new Vector3(q, q * R_(0.2f, 0.5f), q * R_(0.5f, 1f)), Quaternion.Euler(R_(-8f, 8f), R_(0f, 360f), R_(-8f, 8f)), rnd, 0.6f, 57);
            }

            // ---- people: an aid post in the south, families in the north
            for (int k = 0; k < 4; k++) Cot(P(-12.45f, Pf, -23.2f + 1.6f * k), 90f + (south ? 0f : 180f), south ? k % 2 == 0 ? CityMaterials.Blanket : CityMaterials.Olive : k % 2 == 0 ? CityMaterials.ClothRed : CityMaterials.Blanket, rnd);
            M("table", -12.95f, Pf, -15.75f, 90f, 0.98f); Lamp(P(-12.95f, Pf + 0.76f, -15.5f), 6200f, 8.5f);
            var wall = Fc(-13.48f, 0f, -17.5f, 1f, 0f, 2.4f);
            if (south)
            {
                Slat(wall, "MetalDark", 0.2f, 1.9f, -3.02f, -2.52f, 0.02f, 0.05f, 58); Pic(wall, 0.23f, -2.99f, 1.87f, -2.55f, 0.052f, 1600, 640, 448, 128);
                M("bottle", -12.9f, Pf + 0.76f, -16.3f, 20f); M("bottle", -13.05f, Pf + 0.76f, -16.45f, 70f, 0.8f); M("carton", -13f, Pf + 0.76f, -15.05f, 88f, 0.6f); s.Blob(CityMaterials.PaintWhite, P(-12.75f, Pf + 0.79f, -16f), new Vector3(0.3f, 0.07f, 0.2f), turn * Quaternion.Euler(0f, 30f, 0f), 0.5f, 10, 4);
                M("crate", -13.1f, Pf, -13.9f, 90f); M("crate", -13.1f, Pf + 0.3f, -13.9f, 86f); foreach (float z in new[] { -22.4f, -19.2f }) { T(CityMaterials.Rail, -13.35f, Pf, z, -13.35f, Pf + 1.75f, z, 0.012f, 6); T(CityMaterials.Rail, -13.35f, Pf + 1.75f, z - 0.1f, -13.35f, Pf + 1.75f, z + 0.1f, 0.008f, 5); s.Blob(CityMaterials.PaintWhite, P(-13.35f, Pf + 1.62f, z + 0.09f), new Vector3(0.09f, 0.2f, 0.04f), turn, 0.6f, 8, 5); T(CityMaterials.PaintWhite, -13.35f, Pf + 1.52f, z + 0.09f, -13f, Pf + 0.5f, z + 0.15f, 0.003f, 4); }
            }
            else
            {
                Pic(wall, 0.5f, -3.7f, 1.4f, -2.35f, 0.012f, 640, 512, 320, 480);
                M("suitcase", -13.1f, Pf, -13.7f, 80f); M("suitcase", -13.05f, Pf + 0.44f, -13.72f, 95f, 0.85f); M("carton", -13.2f, Pf, -14.3f, 86f); M("food", -12.9f, Pf + 0.76f, -16.2f, 40f); M("can", -12.8f, Pf + 0.76f, -15.9f, 0f, 0.7f); M("trash", -13.1f, Pf, -24.4f, 30f, 0.8f);
                for (int k = 0; k < 3; k++) s.Blob(k == 1 ? CityMaterials.Cloth : CityMaterials.Blanket, P(-12.6f + k * 0.1f, Pf + 0.5f, -23.2f + 1.6f * k), new Vector3(0.5f, 0.12f, 0.45f), turn * Quaternion.Euler(0f, 30f * k, 3f), 0.6f, 12, 5);
            }
            Bedroll(P(-1.55f, Pf + 0.01f, -13.2f), south ? 0f : 180f, CityMaterials.Olive, rnd); Bedroll(P(1.55f, Pf + 0.01f, -18.1f), south ? 2f : 182f, CityMaterials.Blanket, rnd); Kit(P(1.6f, Pf + 0.01f, -20f), south ? -90f : 90f, rnd);
            Lamp(P(-1.2f, Pf + 0.01f, 23.6f), 5200f, 7.5f); Bedroll(P(-1.6f, Pf + 0.01f, 23f), south ? 0f : 180f, CityMaterials.ClothRed, rnd);
        }

        /// <summary>The car: ribbed steel, a round roof, doors open since the power went; seats, poles, straps, posters, someone's bed.</summary>
        private static void Car(CityContext c, bool south, System.Random rnd)
        {
            float g = south ? 1f : -1f; var turn = Quaternion.Euler(0f, south ? 0f : 180f, 0f); string pre = south ? "S_Car_" : "N_Car_";
            const float X0 = -5.6f, X1 = -2.6f, Z0 = -24f, Z1 = -4f, Top = -2.5f; float xm = (X0 + X1) * 0.5f;
            Vector3 P(float x, float y, float z) => new Vector3(x * g, y, z * g);
            void B(string m, float x0, float y0, float z0, float x1, float y1, float z1, int cell = 57) => s.Box(m, P((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, y1 - y0, z1 - z0), turn, cell);
            void T(string m, Vector3 a, Vector3 b, float r, int n = 7) => s.Tube(m, P(a.x, a.y, a.z), P(b.x, b.y, b.z), r, n, 57, true);
            s.Use("StationCar", c.Structures);
            foreach (var b in CityPlan.Solids)
            {
                if (!b.name.StartsWith(pre, StringComparison.Ordinal) || b.name.EndsWith("Roof", StringComparison.Ordinal)) continue;
                s.Box(CityMaterials.Steel, b.Centre, b.Size, Quaternion.identity, 48 + rnd.Next(8));
                bool side = b.Size.x < 0.2f; float cx = -4.1f * g, cz = -14f * g;
                int outer = side ? b.Centre.x > cx ? 1 : 3 : b.Centre.z > cz ? 2 : 0, inner = side ? b.Centre.x > cx ? 3 : 1 : b.Centre.z > cz ? 0 : 2;
                Face o = Face.Of(b.min.x, b.min.z, b.max.x, b.max.z, outer), i = Face.Of(b.min.x, b.min.z, b.max.x, b.max.z, inner);
                if (b.min.y < -4.9f)
                {
                    Front(o, CityMaterials.Ribs, 0.02f, -4.92f, o.width - 0.02f, -4.08f, 0.008f, All(48 + rnd.Next(8))); if (b.max.y > -3f && side) Front(o, CityMaterials.Ribs, 0.02f, -2.95f, o.width - 0.02f, Top, 0.008f, All(57));
                    Front(i, CityMaterials.Trim, 0f, -4.88f, i.width, b.max.y, 0.006f, All(48 + rnd.Next(8))); Slat(i, "MetalDark", 0f, i.width, -5f, -4.88f, 0f, 0.02f, 50);
                    if (side && b.Size.z > 1.1f && b.max.y > -3f && b.Size.z < 2f) Pic(i, i.width * 0.5f - 0.27f, -3.75f, i.width * 0.5f + 0.27f, -2.95f, 0.012f, rnd.Next(3) * 320, 512, 320, 480);
                }
            }
            // windows of the sides: black rubber, a rim of glass; doors: the edges of their leaves
            foreach (int e in new[] { -1, 1 })
            {
                float xo = e < 0 ? X0 : X1; Vector3 n = new Vector3(e * g, 0f, 0f);
                foreach (float z in new[] { -17.5f, -10.5f })
                {
                    var f = Looking(P(xo, 0f, z), n, 3.2f);
                    foreach (var (a, b) in new[] { (0f, 1.04f), (1.08f, 2.12f), (2.16f, 3.2f) })
                    {
                        Slat(f, "MetalDark", a, a + 0.045f, -4f, Top, 0.012f, -0.132f); Slat(f, "MetalDark", b - 0.045f, b, -4f, Top, 0.012f, -0.132f); Slat(f, "MetalDark", a, b, -4f, -3.955f, 0.012f, -0.132f); Slat(f, "MetalDark", a, b, Top - 0.08f, Top, 0.012f, -0.132f);
                        Splinters(f, a + 0.045f, b - 0.045f, -3.955f, Top - 0.08f, -0.06f, rnd);
                    }
                    foreach (float a in new[] { 1.06f, 2.14f }) Slat(f, CityMaterials.Steel, a - 0.03f, a + 0.03f, -4f, Top, 0.006f, -0.126f);
                    GlassOnFloor(P(xo - e * 0.62f, Pf + 0.008f, z), new Vector3(0f, 0f, 1f), new Vector3(-e * g, 0f, 0f), 3f, 0.8f, 26, rnd);
                }
                foreach (float z in new[] { -21f, -14f, -7f })
                {
                    var f = Looking(P(xo, 0f, z), n, 1.5f); Slat(f, "MetalDark", 0f, 0.022f, Pf, -2.65f, -0.03f, -0.09f); Slat(f, "MetalDark", 1.478f, 1.5f, Pf, -2.65f, -0.03f, -0.09f); Slat(f, CityMaterials.Steel, 0.022f, 0.06f, Pf, -2.65f, -0.04f, -0.08f, 50); Slat(f, CityMaterials.Steel, 1.44f, 1.478f, Pf, -2.65f, -0.04f, -0.08f, 50);
                    Slat(f, CityMaterials.Steel, 0f, 1.5f, Pf, Pf + 0.008f, 0.02f, -0.14f, 50); Slat(f, "MetalDark", 0f, 1.5f, -2.66f, -2.6f, 0.012f, -0.132f);
                }
                { var f = Looking(P(xo, 0f, -19.7f), n, 0.6f); Pic(f, 0.03f, -3.02f, 0.57f, -2.75f, 0.012f, 1152, 768, 224, 112); }
                B("MetalDark", xo - 0.035f, Top - 0.015f, Z0, xo + 0.035f, Top + 0.07f, Z1); B("MetalDark", xo - 0.04f, Pf - 0.10f, Z0, xo + 0.04f, Pf + 0.003f, Z1, 50);
                // a fascia over the platform side, where the light strip ran
                B(CityMaterials.Trim, e < 0 ? X0 + 0.12f : X1 - 0.34f, Top - 0.10f, Z0 + 0.12f, e < 0 ? X0 + 0.34f : X1 - 0.12f, Top, Z1 - 0.12f, 50); for (float z = Z0 + 0.6f; z < Z1 - 1.4f; z += 1.5f) if (rnd.Next(4) > 0) B(CityMaterials.PaintWhite, e < 0 ? X0 + 0.42f : X1 - 0.58f, Top - 0.03f, z, e < 0 ? X0 + 0.58f : X1 - 0.42f, Top - 0.004f, z + 1.3f, 57);
                // seats of orange shells along the walls
                foreach (var (a, b) in new[] { (-23.75f, -21.95f), (-20.05f, -14.95f), (-13.05f, -7.95f), (-6.05f, -4.25f) })
                {
                    float x = xo - e * 0.12f, q = -e; int count = Mathf.FloorToInt((b - a) / 0.45f); float w = (b - a) / count;
                    B("MetalDark", Mathf.Min(x, x + q * 0.30f), Pf + 0.02f, a + 0.03f, Mathf.Max(x, x + q * 0.30f), Pf + 0.34f, b - 0.03f, 50); B(CityMaterials.Steel, Mathf.Min(x, x + q * 0.40f), Pf + 0.34f, a, Mathf.Max(x, x + q * 0.40f), Pf + 0.375f, b, 57);
                    for (int k = 0; k < count; k++)
                    {
                        if (rnd.Next(13) == 0) continue; float z = a + (k + 0.5f) * w; string m = k % 3 == 1 ? "PaintYellow" : CityMaterials.Seat;
                        s.Blob(m, P(x + q * 0.23f, Pf + 0.40f, z), new Vector3(0.43f, 0.055f, w - 0.02f), turn * Quaternion.Euler(0f, 0f, q * 4f), 0.35f, 14, 4, 48 + rnd.Next(8), 0f); s.Blob(m, P(x + q * 0.045f, Pf + 0.63f, z), new Vector3(0.05f, 0.40f, w - 0.02f), turn * Quaternion.Euler(0f, 0f, q * 7f), 0.35f, 14, 6, 48 + rnd.Next(8), 0f);
                    }
                    foreach (float z in new[] { a - 0.03f, b + 0.03f }) { float p = x + q * 0.42f; T(CityMaterials.Rail, new Vector3(p, Pf, z), new Vector3(p, Top, z), 0.016f); T(CityMaterials.Rail, new Vector3(x, Pf + 0.85f, z), new Vector3(p, Pf + 0.85f, z), 0.014f); }
                }
                // bar and straps
                float bx = xm + e * 0.86f; T(CityMaterials.Rail, new Vector3(bx, Top - 0.32f, Z0 + 0.2f), new Vector3(bx, Top - 0.32f, Z1 - 0.2f), 0.016f);
                for (float z = Z0 + 0.6f; z < Z1 - 0.4f; z += 0.62f)
                {
                    if (rnd.Next(5) == 0) continue; float sw = rnd.Next(4) == 0 ? 0.05f : 0f; Vector3 a = new Vector3(bx, Top - 0.33f, z), b = a + new Vector3(sw, -0.13f, 0f);
                    B("MetalDark", a.x - 0.004f, b.y, z - 0.014f, a.x + 0.004f, a.y + 0.03f, z + 0.014f); Vector3 l = b + new Vector3(0f, -0.10f, -0.065f), r = b + new Vector3(0f, -0.10f, 0.065f); T(CityMaterials.Trim, b, l, 0.007f, 5); T(CityMaterials.Trim, b, r, 0.007f, 5); T(CityMaterials.Trim, l, r, 0.009f, 5);
                }
            }
            // floor, ceiling, round roof
            for (float z = Z0; z < Z1 - 0.1f; z += 2.5f)
            {
                s.Flat(CityMaterials.Lino, P(X0, Pf + 0.005f, z), P(X0, Pf + 0.005f, z + 2.5f), P(X1, Pf + 0.005f, z + 2.5f), P(X1, Pf + 0.005f, z), 48 + rnd.Next(8)); s.Flat(CityMaterials.Trim, P(X0, Top - 0.004f, z + 2.5f), P(X0, Top - 0.004f, z), P(X1, Top - 0.004f, z), P(X1, Top - 0.004f, z + 2.5f), 48 + rnd.Next(8));
                for (int k = 0; k < 10; k++)
                {
                    float a = k / 10f * Mathf.PI, b = (k + 1) / 10f * Mathf.PI, r = 1.52f; Vector3 A(float t, float zz) => P(xm - r * Mathf.Cos(t), Top + 0.02f + 0.40f * Mathf.Pow(Mathf.Sin(t), 0.8f), zz);
                    s.Flat(CityMaterials.Steel, A(a, z), A(a, z + 2.5f), A(b, z + 2.5f), A(b, z), 48 + rnd.Next(8));
                }
            }
            foreach (int e in new[] { -1, 1 }) for (int k = 0; k < 10; k++)
            {
                float a = k / 10f * Mathf.PI, b = (k + 1) / 10f * Mathf.PI, z = e < 0 ? Z0 : Z1; Vector3 A(float t) => P(xm - 1.52f * Mathf.Cos(t), Top + 0.02f + 0.40f * Mathf.Pow(Mathf.Sin(t), 0.8f), z); Vector3 m = P(xm, Top, z), n = new Vector3(0f, 0f, e * g);
                s.Triangle(CityMaterials.Steel, m, e < 0 ? A(a) : A(b), e < 0 ? A(b) : A(a), n, Vector3.right, Vector2.zero, Vector2.right * 0.3f, Vector2.up * 0.3f);
            }
            foreach (float z in new[] { -20f, -14f, -8f }) B("MetalDark", xm - 0.5f, Top + 0.40f, z - 0.6f, xm + 0.5f, Top + 0.55f, z + 0.6f, 50);
            // under the ends: beam, coupler, wheels on the rails
            foreach (int e in new[] { -1, 1 })
            {
                float z = e < 0 ? Z0 : Z1, i = -e; void U(string m, float x0, float y0, float a, float x1, float y1, float b) => B(m, x0, y0, z + Mathf.Min(i * a, i * b), x1, y1, z + Mathf.Max(i * a, i * b), 50);
                U("MetalDark", X0 + 0.1f, Pf - 0.22f, 0.02f, X1 - 0.1f, Pf - 0.02f, 0.3f); U("MetalDark", xm - 0.14f, Pf - 0.36f, -0.42f, xm + 0.14f, Pf - 0.14f, 0.3f); U("MetalRust", xm - 0.2f, Pf - 0.4f, -0.5f, xm + 0.2f, Pf - 0.1f, -0.36f); U("MetalDark", X0 + 0.3f, Pf - 0.5f, 0.9f, X1 - 0.3f, Pf - 0.02f, 1.0f);
                foreach (int k in new[] { -1, 1 }) { float w = xm + k * 0.7175f; T("MetalRust", new Vector3(w - 0.05f, Pf - 0.36f, z + i * 0.8f), new Vector3(w + 0.05f, Pf - 0.36f, z + i * 0.8f), 0.34f, 18); T("MetalDark", new Vector3(xm + k * 0.4f, Pf - 0.12f, z - i * 0.1f), new Vector3(xm + k * 0.35f, Pf - 0.5f, z - i * 0.16f), 0.025f, 6); }
            }
            // ends: number and line over the door
            foreach (int e in new[] { -1, 1 }) { var f = Looking(P(xm, 0f, e < 0 ? Z0 : Z1), new Vector3(0f, 0f, e * g), 3f); Pic(f, 1f, -2.62f + 0.12f, 2f, -2.62f + 0.36f, 0.02f, 1152, 640, 448, 128); }
            // who lives here
            s.Blob(CityMaterials.Blanket, P(X0 + 0.35f, Pf + 0.48f, -16.6f), new Vector3(0.42f, 0.12f, 1.5f), turn, 0.5f, 14, 5); s.Blob(CityMaterials.Cloth, P(X0 + 0.34f, Pf + 0.52f, -15.6f), new Vector3(0.36f, 0.15f, 0.34f), turn, 0.6f, 10, 5);
            s.Model("suitcase", P(X1 - 0.35f, Pf, -23.6f), turn * Quaternion.Euler(0f, 95f, 0f), Vector3.one * 0.9f); s.Model("food", P(X1 - 0.36f, Pf + 0.435f, -11f), turn * Quaternion.Euler(0f, 70f, 0f), Vector3.one * 0.9f); Lamp(P(X1 - 0.36f, Pf + 0.435f, -10.3f), 4200f, 6f);
            for (int k = 0; k < 16; k++) { Vector3 o = P(R(rnd, X0 + 0.7f, X1 - 0.7f), Pf + 0.010f + k * 0.0004f, R(rnd, Z0 + 0.4f, Z1 - 0.4f)); var u = Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f); if (k % 4 == 0) s.Model("can", o + Vector3.up * 0.045f, u * Quaternion.Euler(90f, 0f, 0f), Vector3.one * 0.75f); else s.Flat(CityMaterials.PaintWhite, o + u * new Vector3(-0.1f, 0f, -0.14f), o + u * new Vector3(-0.1f, 0f, 0.14f), o + u * new Vector3(0.1f, 0.01f, 0.14f), o + u * new Vector3(0.1f, 0f, -0.14f), 48 + rnd.Next(8)); }
            s.Use("Station", c.Structures);
        }
    }
}
