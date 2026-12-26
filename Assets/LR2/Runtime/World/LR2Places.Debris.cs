using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // submeshes of a debris mesh
        private const int Con = 0, Dust = 1, Brick = 2, Steel = 3, Pale = 4, Wood = 5;

        private static readonly Vector3 PileSize = new Vector3(3.4f, 2.4f, 3.0f);     // the usual berm box
        private static readonly Vector3 ChunkSize = new Vector3(0.7f, 0.36f, 0.6f);
        private static readonly Vector3 BlockSize = new Vector3(1.2f, 0.9f, 0.75f);

        /// <summary>A loose heap of demolition waste in the box of a berm: the far land only, where nothing is shot at: a core
        /// of grit and broken slabs tilted into it.</summary>
        private static Mesh HeapMesh(int variant, bool far)
        {
            var b = new Builder(6, 9100 + variant * 7);
            b.UnitBox = PileSize;
            float hx = PileSize.x * 0.5f, hz = PileSize.z * 0.5f;
            float ground = -0.38f * PileSize.y, high = PileSize.y * 0.5f - ground;
            float ox = b.R(0f, 50f), oz = b.R(0f, 50f);
            float H(float x, float z)
            {
                float u = Mathf.Abs(x) / (hx * 1.03f), w = Mathf.Abs(z) / (hz * 1.03f);
                float shape = Mathf.Clamp01(1f - u * u) * Mathf.Clamp01(1f - w * w);
                float n = Mathf.PerlinNoise(x * 1.3f + ox, z * 1.3f + oz), n2 = Mathf.PerlinNoise(x * 3.1f + oz, z * 3.1f + ox);
                return ground + high * Mathf.Pow(shape, 0.55f) * Mathf.Clamp(0.48f + 0.66f * n + 0.2f * n2, 0f, 0.97f);
            }
            // the core: close under the top pieces, so that nothing is seen through where the collider stops a round
            const int Gx = 11, Gz = 10;
            var g = new Vector3[Gx + 1, Gz + 1];
            for (int i = 0; i <= Gx; i++)
                for (int j = 0; j <= Gz; j++)
                {
                    bool rim = i == 0 || j == 0 || i == Gx || j == Gz;
                    float x = -hx + PileSize.x * i / Gx + (rim ? 0f : b.R(-0.14f, 0.14f)), z = -hz + PileSize.z * j / Gz + (rim ? 0f : b.R(-0.14f, 0.14f));
                    g[i, j] = new Vector3(x, rim ? ground - 0.05f : H(x, z) - 0.16f + b.R(-0.07f, 0.07f), z);
                }
            for (int i = 0; i < Gx; i++)
                for (int j = 0; j < Gz; j++)
                {
                    b.Tri(far ? Con : Dust, g[i, j], g[i, j + 1], g[i + 1, j + 1]);
                    b.Tri(far ? Con : Dust, g[i, j], g[i + 1, j + 1], g[i + 1, j]);
                }

            Vector3 Slope(float x, float z) => new Vector3(H(x - 0.2f, z) - H(x + 0.2f, z), 0.4f, H(x, z - 0.2f) - H(x, z + 0.2f)).normalized;
            // rim: the pieces go on the steep sides, which a choice by plan view alone leaves bare
            void On(int count, float minS, float maxS, float spreadX, float spreadZ, int kind, bool rim = false)
            {
                for (int k = 0; k < count; k++)
                {
                    float x = b.R(-1f, 1f) * hx * spreadX, z = b.R(-1f, 1f) * hz * spreadZ;
                    if (rim)
                    {
                        if (b.rng.Next(2) == 0) x = (x < 0f ? -1f : 1f) * hx * b.R(0.62f, 0.95f);
                        else z = (z < 0f ? -1f : 1f) * hz * b.R(0.62f, 0.95f);
                    }
                    float s = Mathf.Lerp(minS, maxS, Mathf.Pow(b.R(0f, 1f), 1.6f));
                    var up = Slope(x, z);
                    var q = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(b.R(-32f, 32f), b.R(0f, 360f), b.R(-32f, 32f));
                    int mat = b.rng.NextDouble() < 0.28 ? Pale : Con;
                    var at = new Vector3(x, Mathf.Max(ground + s * 0.12f, H(x, z) - s * 0.12f + b.R(-0.06f, 0.08f)), z);
                    if (kind == 0) b.Slab(mat, at, s, b.R(0.09f, 0.2f), s * b.R(0.55f, 0.95f), q);
                    else if (kind == 1) b.Box(mat, at, new Vector3(s, s * b.R(0.28f, 0.6f), s * b.R(0.55f, 1.05f)), q, 0.48f);
                    else if (kind == 2) b.Box(Brick, at + up * 0.05f, new Vector3(0.215f, 0.075f, 0.11f) * b.R(0.75f, 1.2f), q, 0.14f);
                    else if (kind == 3) b.Box(Wood, at + up * 0.1f, new Vector3(b.R(0.6f, 1.5f), 0.035f, b.R(0.07f, 0.15f)), q, 0.08f);
                }
            }
            On(far ? 14 : 17, 0.6f, 1.25f, 0.8f, 0.8f, 0);
            On(far ? 6 : 12, 0.5f, 0.9f, 1f, 1f, 0, true);
            if (!far)
            {
                On(16, 0.22f, 0.5f, 0.94f, 0.94f, 1);
                On(24, 0.18f, 0.45f, 0.95f, 0.95f, 1, true);
                On(30, 0.2f, 0.55f, 0.95f, 0.95f, 0);
                On(28, 0.2f, 0.45f, 1f, 1f, 0, true);
                On(70, 0.06f, 0.18f, 1.02f, 1.02f, 1);
                On(50, 0.06f, 0.16f, 1f, 1f, 1, true);
                On(34, 0.2f, 0.2f, 0.95f, 0.95f, 2);
                On(26, 0.2f, 0.2f, 1f, 1f, 2, true);
                On(5, 1f, 1f, 0.75f, 0.75f, 3);
                // what has rolled off: smaller the further out
                for (int k = 0; k < 110; k++)
                {
                    float a = b.R(0f, 6.2832f), out_ = Mathf.Pow(b.R(0f, 1f), 1.7f);
                    float cx = Mathf.Cos(a), cz = Mathf.Sin(a), edge = 1f / Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));
                    var at = new Vector3(cx * edge * (hx - 0.15f + out_ * 0.95f), 0f, cz * edge * (hz - 0.15f + out_ * 0.95f));
                    float s = Mathf.Lerp(0.2f, 0.035f, out_) * b.R(0.6f, 1.3f);
                    at.y = ground + s * 0.22f;
                    b.Box(k % 5 == 0 ? Brick : k % 2 == 0 ? Con : Dust, at, new Vector3(s, s * 0.55f, s * b.R(0.6f, 1.1f)), Quaternion.Euler(b.R(-15f, 15f), b.R(0f, 360f), b.R(-15f, 15f)), 0.35f);
                }
                for (int k = 0; k < 7; k++)
                {
                    float x = b.R(-0.75f, 0.75f) * hx, z = b.R(-0.75f, 0.75f) * hz;
                    var p0 = new Vector3(x, H(x, z) - 0.25f, z);
                    var d = (Slope(x, z) + new Vector3(b.R(-0.7f, 0.7f), b.R(0.1f, 0.7f), b.R(-0.7f, 0.7f))).normalized;
                    var p1 = p0 + d * b.R(0.35f, 0.65f);
                    var p2 = p1 + (d + new Vector3(b.R(-1f, 1f), b.R(-0.8f, 0.3f), b.R(-1f, 1f))).normalized * b.R(0.15f, 0.42f);
                    p1.y = Mathf.Min(p1.y, PileSize.y * 0.5f + 0.15f); p2.y = Mathf.Min(p2.y, PileSize.y * 0.5f + 0.2f);
                    b.Bar(Steel, 0.011f, p0, p1, p2);
                }
            }
            return b.Make("LR2 places pile " + variant + (far ? " far" : ""));
        }

        private struct Lump { public Vector3 at, size; public Quaternion turn; public int mat; public bool bricks; }

        /// <summary>Where the big pieces of a filled heap lie: courses of broken masonry and concrete round the sides and over the
        /// top, their outer faces within a few centimetres of the collider's, so a round or a body stops on something drawn.</summary>
        private static List<Lump> Lumps(Builder b)
        {
            var list = new List<Lump>(220);
            float hx = PileSize.x * 0.5f, hz = PileSize.z * 0.5f, top = PileSize.y * 0.5f, y = -0.38f * PileSize.y - 0.05f;
            int Mat() { int k = b.rng.Next(20); return k < 11 ? Con : k < 17 ? Pale : Dust; }
            while (y < top - 0.3f)
            {
                float high = b.R(0.24f, 0.5f);
                if (top - 0.22f - y - high < 0.18f) high = Mathf.Max(0.18f, top - 0.22f - y);
                for (int side = 0; side < 4; side++)
                {
                    var turn = Quaternion.Euler(0f, side * 90f, 0f);
                    float len = (side & 1) == 0 ? PileSize.x : PileSize.z, deep = (side & 1) == 0 ? hz : hx;
                    for (float u = -len * 0.5f; u < len * 0.5f - 0.02f;)
                    {
                        float l = b.R(0f, 1f);
                        l = 0.16f + l * l * 0.8f;
                        if (len * 0.5f - u - l < 0.18f) l = len * 0.5f - u;
                        float d = b.R(0.3f, 0.55f), back = b.rng.Next(5) == 0 ? b.R(0.07f, 0.15f) : b.R(0f, 0.06f);
                        float h = high * b.R(0.86f, 1.12f);
                        bool bricks = l > 0.35f && b.rng.Next(6) == 0;
                        list.Add(new Lump
                        {
                            at = turn * new Vector3(u + l * 0.5f, y + h * 0.5f + b.R(-0.03f, 0.03f), deep - d * 0.5f - back),
                            size = new Vector3(l - b.R(-0.02f, 0.035f), h, d),
                            turn = turn * Quaternion.Euler(b.R(-7f, 7f), b.R(-11f, 11f), b.R(-14f, 14f)),
                            mat = bricks ? Brick : Mat(),
                            bricks = bricks,
                        });
                        u += l;
                    }
                }
                y += high;
            }
            // the top: slabs and lumps lying as they fell
            for (float z = -hz; z < hz - 0.05f;)
            {
                float d = b.R(0.35f, 0.8f);
                if (hz - z - d < 0.25f) d = hz - z;
                for (float x = -hx; x < hx - 0.05f;)
                {
                    float l = b.R(0.3f, 1.05f);
                    if (hx - x - l < 0.25f) l = hx - x;
                    float h = b.R(0.14f, 0.34f), up = top - b.R(0f, 0.13f);
                    list.Add(new Lump
                    {
                        at = new Vector3(x + l * 0.5f, up - h * 0.5f, z + d * 0.5f), size = new Vector3(l * b.R(0.96f, 1.06f), h, d * b.R(0.96f, 1.06f)),
                        turn = Quaternion.Euler(b.R(-11f, 11f), b.R(-25f, 25f), b.R(-11f, 11f)), mat = Mat(),
                    });
                    x += l;
                }
                z += d;
            }
            return list;
        }

        /// <summary>The heap of an edge berm: broken blocks, bricks in their courses, grit in the gaps, bars out of the top and
        /// small rubble run off at its foot. <paramref name="far"/>: the big pieces as plain boxes.</summary>
        private static Mesh PileMesh(int variant, bool far)
        {
            var b = new Builder(6, 9100 + variant * 7);
            b.UnitBox = PileSize;
            float hx = PileSize.x * 0.5f, hy = PileSize.y * 0.5f, hz = PileSize.z * 0.5f, ground = -0.38f * PileSize.y;
            var lumps = Lumps(b);
            Core(b, Dust, 0.2f, 0.06f);
            foreach (var p in lumps)
            {
                if (far) { b.Box(p.mat, p.at, p.size, p.turn, 0.08f); continue; }
                if (!p.bricks) { b.Chunk(p.mat, p.at, p.size, p.turn, Mathf.Min(0.085f, 0.2f * Mathf.Min(p.size.x, p.size.y))); continue; }
                // a piece of brickwork still held together, broken at its ends
                int rows = Mathf.Max(2, Mathf.RoundToInt(p.size.y / 0.085f));
                float rh = p.size.y / rows;
                b.Box(Dust, p.at - p.turn * new Vector3(0f, 0f, 0.035f), Vector3.Scale(p.size, new Vector3(0.85f, 0.9f, 0.85f)), p.turn);
                for (int row = 0; row < rows; row++)
                    for (float u = -p.size.x * 0.5f - (row & 1) * 0.11f; u < p.size.x * 0.5f - 0.05f; u += 0.22f)
                    {
                        if (b.rng.Next(9) == 0) continue;
                        float u0 = Mathf.Max(u, -p.size.x * 0.5f), u1 = Mathf.Min(u + 0.21f, p.size.x * 0.5f);
                        if (u1 - u0 < 0.05f) continue;
                        b.Box(Brick, p.at + p.turn * new Vector3((u0 + u1) * 0.5f, -p.size.y * 0.5f + (row + 0.5f) * rh, p.size.z * 0.5f - 0.055f + b.R(-0.012f, 0.012f)),
                            new Vector3(u1 - u0, rh - 0.012f, 0.105f), p.turn, 0.07f);
                    }
            }
            if (!far)
            {
                // broken slabs lying against the faces at every angle: they break the lines of the courses
                for (int k = 0; k < 30; k++)
                {
                    int side = k % 4;
                    var turn = Quaternion.Euler(0f, side * 90f, 0f);
                    float along = (side & 1) == 0 ? hx : hz, deep = (side & 1) == 0 ? hz : hx;
                    float w = b.R(0.3f, 0.85f);
                    var at = turn * new Vector3(b.R(-1f, 1f) * (along - w * 0.4f), b.R(ground + 0.12f, hy - 0.28f), deep - b.R(0.045f, 0.075f));
                    // laid into the face: its thickness along the face's way out
                    b.Slab(k % 3 == 0 ? Pale : Con, at, w, b.R(0.07f, 0.11f), w * b.R(0.4f, 0.75f),
                        turn * Quaternion.Euler(b.R(-10f, 10f), b.R(-10f, 10f), b.R(-70f, 70f)) * Quaternion.Euler(90f, 0f, 0f));
                }
                // lodged in the gaps and on the ledges
                for (int k = 0; k < 420; k++)
                {
                    int side = b.rng.Next(5);
                    float s = b.R(0f, 1f);
                    s = 0.025f + s * s * 0.13f;
                    Vector3 at = side == 4 ? new Vector3(b.R(-hx, hx), hy - b.R(0.02f, 0.14f), b.R(-hz, hz))
                        : Quaternion.Euler(0f, side * 90f, 0f) * new Vector3(b.R(-1f, 1f) * ((side & 1) == 0 ? hx : hz), b.R(ground, hy - 0.1f), ((side & 1) == 0 ? hz : hx) - b.R(0.03f, 0.12f));
                    int mat = k % 7 == 0 ? Brick : k % 3 == 0 ? Con : k % 3 == 1 ? Pale : Dust;
                    var turn = Quaternion.Euler(b.R(-40f, 40f), b.R(0f, 360f), b.R(-40f, 40f));
                    if (s > 0.08f) b.Chunk(mat, at, new Vector3(s, s * 0.65f, s * 0.8f), turn, s * 0.16f);
                    else b.Box(mat, at, new Vector3(s, s * 0.65f, s * 0.8f), turn, 0.4f);
                }
                // run off at the foot: a low fan of grit, smaller the further out
                for (int k = 0; k < 150; k++)
                {
                    float a = b.R(0f, 6.2832f), out_ = Mathf.Pow(b.R(0f, 1f), 1.7f);
                    float cx = Mathf.Cos(a), cz = Mathf.Sin(a), edge = 1f / Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));
                    float s = Mathf.Lerp(0.19f, 0.025f, out_) * b.R(0.6f, 1.3f);
                    var at = new Vector3(cx * edge * (hx + out_ * 0.7f), ground + s * 0.2f, cz * edge * (hz + out_ * 0.7f));
                    var turn = Quaternion.Euler(b.R(-18f, 18f), b.R(0f, 360f), b.R(-18f, 18f));
                    int mat = k % 5 == 0 ? Brick : k % 2 == 0 ? Con : Dust;
                    if (s > 0.1f) b.Chunk(mat, at, new Vector3(s, s * 0.55f, s * b.R(0.6f, 1.1f)), turn, s * 0.16f);
                    else b.Box(mat, at, new Vector3(s, s * 0.55f, s * b.R(0.6f, 1.1f)), turn, 0.35f);
                }
                for (int k = 0; k < 7; k++)
                {
                    var p0 = new Vector3(b.R(-0.85f, 0.85f) * hx, hy - 0.2f, b.R(-0.85f, 0.85f) * hz);
                    var p1 = p0 + new Vector3(b.R(-0.15f, 0.15f), b.R(0.22f, 0.36f), b.R(-0.15f, 0.15f));
                    b.Bar(Steel, 0.009f, p0, p1, p1 + new Vector3(b.R(-0.28f, 0.28f), b.R(-0.1f, 0.06f), b.R(-0.28f, 0.28f)));
                }
            }
            return b.Make("LR2 places pile " + variant + (far ? " far" : ""));
        }

        /// <summary>The dark middle of a heap, so nothing is seen through between its pieces; also what throws its far shadow.</summary>
        private static void Core(Builder b, int sub, float inset, float rough)
        {
            float hx = PileSize.x * 0.5f - inset, hz = PileSize.z * 0.5f - inset, low = -0.38f * PileSize.y - 0.05f, high = PileSize.y * 0.5f - inset;
            b.Box(sub, new Vector3(0f, (low + high) * 0.5f, 0f), new Vector3(hx * 2f, high - low, hz * 2f), Quaternion.identity, rough);
        }

        private static Mesh ShadowMesh()
        {
            var b = new Builder(1, 9001);
            b.UnitBox = PileSize;
            Core(b, 0, 0.1f, 0.05f);
            return b.Make("LR2 places pile shadow");
        }

        /// <summary>A few broken pieces where one faceted lump lay.</summary>
        private static Mesh ChunkMesh(int variant)
        {
            var b = new Builder(6, 9300 + variant * 11);
            b.UnitBox = ChunkSize;
            float ground = -0.5f * ChunkSize.y;
            Quaternion Lying(float tilt) => Quaternion.Euler(b.R(-tilt, tilt), b.R(0f, 360f), b.R(-tilt, tilt));
            // a low bed of crushed stuff under it all
            const int Spokes = 11;
            var rim = new Vector3[Spokes];
            for (int k = 0; k < Spokes; k++)
            {
                float a = k * 6.2832f / Spokes, r = b.R(0.32f, 0.55f);
                rim[k] = new Vector3(Mathf.Cos(a) * r, ground - 0.005f, Mathf.Sin(a) * r * 0.85f);
            }
            var peak = new Vector3(b.R(-0.08f, 0.08f), ground + 0.07f, b.R(-0.07f, 0.07f));
            for (int k = 0; k < Spokes; k++) b.Out(Dust, peak, rim[k], rim[(k + 1) % Spokes], Vector3.up);
            // one slab or lump that gives the size, then a few middling, broken bricks, and a lot of small
            if (variant % 2 == 0) b.Slab(Con, new Vector3(b.R(-0.12f, 0.12f), ground + 0.1f, b.R(-0.1f, 0.1f)), b.R(0.3f, 0.5f), 0.08f, b.R(0.22f, 0.4f), Lying(24f));
            else b.Chunk(Con, new Vector3(b.R(-0.12f, 0.12f), ground + 0.11f, b.R(-0.1f, 0.1f)), new Vector3(b.R(0.26f, 0.38f), b.R(0.16f, 0.24f), b.R(0.2f, 0.3f)), Lying(20f), 0.045f);
            for (int k = 0; k < 4; k++)
            {
                float s = b.R(0.08f, 0.17f);
                b.Chunk(k == 0 ? Pale : Con, new Vector3(b.R(-0.34f, 0.34f), ground + s * 0.25f, b.R(-0.3f, 0.3f)), new Vector3(s, s * 0.65f, s * 0.8f), Lying(32f), s * 0.17f);
            }
            for (int k = 0; k < 6; k++)
                b.Chunk(Brick, new Vector3(b.R(-0.45f, 0.45f), ground + b.R(0.025f, 0.06f), b.R(-0.4f, 0.4f)),
                    new Vector3(k < 2 ? 0.21f : b.R(0.07f, 0.13f), 0.062f, 0.1f), Lying(16f), 0.012f);
            for (int k = 0; k < 90; k++)
            {
                float s = b.R(0f, 1f);
                s = 0.012f + s * s * s * 0.07f;
                float a = b.R(0f, 6.2832f), r = b.R(0f, 1f);
                b.Box(k % 3 == 0 ? Dust : k % 5 == 0 ? Brick : k % 2 == 0 ? Pale : Con,
                    new Vector3(Mathf.Cos(a) * r * 0.62f, ground + s * 0.25f + Mathf.Max(0f, 0.4f - r) * 0.12f, Mathf.Sin(a) * r * 0.56f),
                    new Vector3(s, s * 0.7f, s * b.R(0.6f, 1.2f)), Lying(40f), 0.45f);
            }
            return b.Make("LR2 places chunks " + variant);
        }

        /// <summary>A block of cover concrete: a broken-off piece of a footing, its top ragged, a corner gone, bars out of it.
        /// It keeps to its box within a few centimetres: players hide behind it.</summary>
        private static Mesh BlockMesh(int variant)
        {
            var b = new Builder(6, 9500 + variant * 13);
            b.UnitBox = BlockSize;
            float hx = BlockSize.x * 0.5f, hy = BlockSize.y * 0.5f, hz = BlockSize.z * 0.5f;
            const int Nx = 6, Nz = 4;
            var top = new Vector3[Nx + 1, Nz + 1];
            var low = new Vector3[Nx + 1, Nz + 1];
            int corner = variant % 2 == 0 ? 0 : Nx;
            for (int i = 0; i <= Nx; i++)
                for (int j = 0; j <= Nz; j++)
                {
                    bool ex = i == 0 || i == Nx, ez = j == 0 || j == Nz;
                    float x = -hx + BlockSize.x * i / Nx + (ex ? 0f : b.R(-0.05f, 0.05f)), z = -hz + BlockSize.z * j / Nz + (ez ? 0f : b.R(-0.04f, 0.04f));
                    float y = hy - b.R(0f, 0.07f) - (ex ? 0.02f : 0f) - (ez ? 0.02f : 0f);
                    int off = Mathf.Abs(i - corner);
                    if (off < 3 && j < 3) y -= (3 - off) * (3 - j) * 0.022f;
                    top[i, j] = new Vector3(x * (ex ? b.R(0.95f, 1f) : 1f), y, z * (ez ? b.R(0.93f, 1f) : 1f));
                    low[i, j] = new Vector3(x, -hy, z);
                }
            for (int i = 0; i < Nx; i++)
                for (int j = 0; j < Nz; j++) b.Quad(Con, top[i, j], top[i, j + 1], top[i + 1, j + 1], top[i + 1, j]);
            void Side(Vector3 l0, Vector3 t0, Vector3 l1, Vector3 t1, Vector3 outward)
            {
                Vector3 m0 = Vector3.Lerp(l0, t0, 0.55f) - outward * b.R(0f, 0.03f), m1 = Vector3.Lerp(l1, t1, 0.55f) - outward * b.R(0f, 0.03f);
                b.Quad(Con, l0, m0, m1, l1);
                b.Quad(Con, m0, t0, t1, m1);
            }
            for (int i = 0; i < Nx; i++)
            {
                Side(low[i, 0], top[i, 0], low[i + 1, 0], top[i + 1, 0], Vector3.back);
                Side(low[i + 1, Nz], top[i + 1, Nz], low[i, Nz], top[i, Nz], Vector3.forward);
            }
            for (int j = 0; j < Nz; j++)
            {
                Side(low[0, j + 1], top[0, j + 1], low[0, j], top[0, j], Vector3.left);
                Side(low[Nx, j], top[Nx, j], low[Nx, j + 1], top[Nx, j + 1], Vector3.right);
            }
            for (int k = 0; k < 2; k++)
            {
                var p0 = new Vector3(b.R(-0.4f, 0.4f), hy - 0.12f, b.R(-0.2f, 0.2f));
                var p1 = p0 + new Vector3(b.R(-0.08f, 0.08f), b.R(0.14f, 0.24f), b.R(-0.08f, 0.08f));
                b.Bar(Steel, 0.009f, p0, p1, p1 + new Vector3(b.R(-0.2f, 0.2f), b.R(-0.05f, 0.05f), b.R(-0.2f, 0.2f)));
            }
            for (int k = 0; k < 22; k++)
            {
                float s = b.R(0.025f, 0.11f), a = b.R(0f, 6.28f), cx = Mathf.Cos(a), cz = Mathf.Sin(a), e = 1f / Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));
                b.Box(k % 4 == 0 ? Brick : Con, new Vector3(cx * e * (hx + b.R(0f, 0.22f)), -hy + s * 0.3f, cz * e * (hz + b.R(0f, 0.22f))),
                    new Vector3(s, s * 0.6f, s * 0.8f), Quaternion.Euler(b.R(-25f, 25f), b.R(0f, 360f), b.R(-25f, 25f)), 0.35f);
            }
            return b.Make("LR2 places block " + variant);
        }

        // the same on every map, so made once a session (15 small meshes, kept)
        private static readonly Dictionary<int, Mesh> s_made = new Dictionary<int, Mesh>();

        private static Mesh Once(int key, System.Func<Mesh> make)
        {
            if (!s_made.TryGetValue(key, out var m) || m == null) s_made[key] = m = make();
            return m;
        }

        private static void BuildDebris(Scene_ map)
        {
            var piles = new Mesh[4];
            var piles1 = new Mesh[4];
            var chunks = new Mesh[4];
            var blocks = new Mesh[3];
            Mesh shade = null;
            // dry and dusty: the floors' own pictures shine like foil on small facets in a low sun
            var dulls = new Dictionary<Material, Material>();
            Material Dull(Material m, float bright)
            {
                if (m == null) return null;
                if (!dulls.TryGetValue(m, out var d)) dulls[m] = d = map.Tinted(m, new Color(bright, bright * 0.96f, bright * 0.9f), 0.07f);
                return d;
            }
            var dust = map.Concrete != null ? map.Tinted(map.Concrete, new Color(0.42f, 0.38f, 0.33f), 0.03f) : null;
            // the walls of the map: a heap holds pieces of the one it lies by
            var walls = new List<(Vector3 at, Material mat)>();
            foreach (var w in map.renderers)
                if (w != null && w.sharedMaterial != null && w.name.StartsWith("Wall", System.StringComparison.Ordinal)) walls.Add((w.bounds.center, w.sharedMaterial));
            var rnd = new System.Random(WallBreach.StableHash(map.name + " debris"));
            int nPile = 0, nChunk = 0, nBlock = 0;
            foreach (var r in map.renderers)
            {
                if (r == null || !r.enabled) continue;
                var t = r.transform;
                string n = t.name;
                bool pile = n.StartsWith("Berm", System.StringComparison.Ordinal), chunk = n == "RubbleChunk", block = n.StartsWith("ConcreteBlock_Edge", System.StringComparison.Ordinal);
                if (!pile && !chunk && !block) continue;
                var box = r.GetComponent<BoxCollider>();
                // a block thin enough to take holes keeps its own drawing, which the holes are cut into
                if (block && (box == null || WallBreach.Enabled && CellWall.IsWallShape(t, box, out _))) continue;
                Vector3 s = t.lossyScale;
                var src = r.sharedMaterial;
                Material own = block || chunk ? src : map.Concrete ?? src, from = chunk ? src : null;
                if (from == null)
                {
                    float best = 100f;
                    foreach (var w in walls)
                    {
                        float d = (w.at - t.position).sqrMagnitude;
                        if (d < best) { best = d; from = w.mat; }
                    }
                }
                if (from == null) from = map.Pale ?? src;
                var mats = new[] { Dull(own, 0.74f), dust != null ? dust : Dull(src, 0.4f), Dull(map.Brick ?? src, 0.8f), map.Steel ?? src, Dull(from, 0.82f), Dull(map.Wood ?? src, 0.8f) };
                int v = rnd.Next(12);
                if (pile)
                {
                    int k = v % piles.Length;
                    if (piles[k] == null) { piles[k] = Once(k, () => PileMesh(k, false)); piles1[k] = Once(10 + k, () => PileMesh(k, true)); }
                    var holder = new GameObject("LR2 debris pile").transform;
                    holder.SetParent(t, false);
                    // turned half round now and then: four meshes read as eight
                    if ((v / 4 & 1) == 1) holder.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    var near = Draw(holder, "near", piles[k], mats, true);
                    var farOne = Draw(holder, "far", piles1[k], mats, false);
                    // far off, one plain body throws the whole shadow
                    if (shade == null) shade = Once(20, ShadowMesh);
                    var proxy = Draw(holder, "far", shade, new[] { mats[Dust] }, true);
                    proxy.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                    var lod = holder.gameObject.AddComponent<LODGroup>();
                    lod.SetLODs(new[]
                    {
                        new LOD(0.16f, new Renderer[] { near.GetComponent<MeshRenderer>() }),
                        new LOD(0.006f, new Renderer[] { farOne.GetComponent<MeshRenderer>(), proxy.GetComponent<MeshRenderer>() }),
                    });
                    lod.RecalculateBounds();
                    nPile++;
                }
                else if (chunk)
                {
                    int k = v % chunks.Length;
                    if (chunks[k] == null) chunks[k] = Once(30 + k, () => ChunkMesh(k));
                    Draw(t, "LR2 debris chunks", chunks[k], mats, false);
                    nChunk++;
                }
                else
                {
                    int k = v % blocks.Length;
                    if (blocks[k] == null) blocks[k] = Once(40 + k, () => BlockMesh(k));
                    Draw(t, "LR2 debris block", blocks[k], mats, true);
                    nBlock++;
                }
                r.enabled = false;
                map.hidden.Add(r);
            }
            map.log.Append($" debris: {nPile} piles, {nChunk} chunk heaps, {nBlock} blocks;");
        }
    }
}
