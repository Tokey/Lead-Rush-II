using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // submeshes of a debris mesh
        private const int Con = 0, Dust = 1, Brick = 2, Steel = 3, Pale = 4, Wood = 5, WallBit = 6;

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
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2PlacesPerf")) Debug.Log($"[LR2] Places pile {variant} far={far}: {b.Tris} triangles");
            return b.Make("LR2 places pile " + variant + (far ? " far" : ""));
        }

        /// <summary>
        /// The heap of an edge berm: demolition waste tipped and slumped. A steep flank that comes out to the collider's faces
        /// lower down (a round stops on something drawn), a ragged falling top line, a few big tilted slabs of thin floor plate
        /// with bars out of them, lumps of all sizes, bricks singly and in clumps, fine rubble in every gap, run out over the
        /// floor. <paramref name="far"/>: the shape and the big pieces only.
        /// </summary>
        private static Mesh PileMesh(int variant, bool far)
        {
            var b = new Builder(7, 9100 + variant * 7);
            b.UnitBox = PileSize;
            float hx = PileSize.x * 0.5f, hy = PileSize.y * 0.5f, hz = PileSize.z * 0.5f, ground = -0.265f * PileSize.y, high = hy - ground;     // the floor: berms stand a quarter sunk
            float ox = b.R(0f, 50f), oz = b.R(0f, 50f), leanX = b.R(-0.11f, 0.11f), leanZ = b.R(-0.11f, 0.11f);
            // the ray check: with a rounded flank from a quarter of the height, half of what the box stops was stopped in clear air
            bool full = Part("-lr2NoFullHeaps");
            // the surface of the heap over a point of its footprint
            float H(float x, float z)
            {
                float Round = full ? 0.3f : 0.55f;
                float dx = hx - Mathf.Abs(x), dz = hz - Mathf.Abs(z), d = Mathf.Min(dx, dz);
                if (dx < Round && dz < Round) d = Round - Mathf.Sqrt((Round - dx) * (Round - dx) + (Round - dz) * (Round - dz));
                float flank = Mathf.Lerp(0.24f, 1f, Mathf.Pow(Mathf.Clamp01(d / 0.6f), 0.6f));     // a steeper skin than this shows as hanging folds (tried, 12-26): the flanks are filled with rubble instead
                float crown = 0.9f + (Mathf.PerlinNoise(x * 0.95f + ox, z * 0.95f + oz) - 0.5f) * 0.42f + leanX * x / hx + leanZ * z / hz;
                float lumps = (Mathf.PerlinNoise(x * 2.6f + oz, z * 2.6f + ox) - 0.5f) * 0.26f + (Mathf.PerlinNoise(x * 6.5f, z * 6.5f + ox) - 0.5f) * 0.1f;
                if (full) crown += 0.05f;
                return Mathf.Clamp(ground + high * flank * Mathf.Clamp(crown, full ? 0.92f : 0.84f, full ? 1f : 0.98f) + lumps * (full ? 0.75f : 1f), ground + 0.05f, hy - 0.06f);
            }
            Vector3 Normal(float x, float z) => new Vector3(H(x - 0.12f, z) - H(x + 0.12f, z), 0.24f, H(x, z - 0.12f) - H(x, z + 0.12f)).normalized;

            // the body: fine rubble and dust, lumpy in itself
            int gx = far ? 9 : 34, gz = far ? 8 : 30;
            var g = new Vector3[gx + 1, gz + 1];
            for (int i = 0; i <= gx; i++)
                for (int j = 0; j <= gz; j++)
                {
                    bool ex = i == 0 || i == gx, ez = j == 0 || j == gz;
                    float x = -hx + PileSize.x * i / gx + (ex ? 0f : b.R(-0.035f, 0.035f)), z = -hz + PileSize.z * j / gz + (ez ? 0f : b.R(-0.035f, 0.035f));
                    g[i, j] = new Vector3(x, H(x, z) - (full ? 0.05f : 0.1f) + b.R(-0.06f, 0.06f), z);
                }
            for (int i = 0; i < gx; i++)
                for (int j = 0; j < gz; j++)
                {
                    b.Tri(Dust, g[i, j], g[i, j + 1], g[i + 1, j + 1]);
                    b.Tri(Dust, g[i, j], g[i + 1, j + 1], g[i + 1, j]);
                }
            // its edge goes down to the floor and runs out over it in a ragged apron
            var ring = new List<Vector3>();
            for (int i = 0; i < gx; i++) ring.Add(g[i, 0]);
            for (int j = 0; j < gz; j++) ring.Add(g[gx, j]);
            for (int i = gx; i > 0; i--) ring.Add(g[i, gz]);
            for (int j = gz; j > 0; j--) ring.Add(g[0, j]);
            var toe = new Vector3[ring.Count];
            for (int k = 0; k < ring.Count; k++)
            {
                var p = ring[k];
                var away = new Vector3(p.x / hx, 0f, p.z / hz);
                away = Mathf.Abs(away.x) > Mathf.Abs(away.z) ? new Vector3(Mathf.Sign(away.x), 0f, away.z * 0.5f) : new Vector3(away.x * 0.5f, 0f, Mathf.Sign(away.z));
                float run = 0.04f + Mathf.PerlinNoise(k * 0.23f + ox, oz) * 0.45f + b.R(-0.05f, 0.22f);
                toe[k] = new Vector3(p.x, ground - 0.035f, p.z) + away.normalized * run;
            }
            for (int k = 0; k < ring.Count; k++)
            {
                int n = (k + 1) % ring.Count;
                var outward = new Vector3(ring[k].x, 0.6f, ring[k].z);
                b.Out(Dust, ring[k], toe[k], toe[n], outward);
                b.Out(Dust, ring[k], toe[n], ring[n], outward);
            }

            b.Limit = new Vector3(hx + 0.03f, full ? hy - 0.04f : hy, hz + 0.03f);
            // a point on the heap: half of them on the flanks, which a choice by plan view alone leaves bare
            Vector3 On(out Vector3 n)
            {
                float x = b.R(-1f, 1f) * hx * 0.96f, z = b.R(-1f, 1f) * hz * 0.96f;
                if (b.rng.Next(3) < 2)
                {
                    float inset = b.R(0.02f, 0.56f);
                    if (b.rng.Next(2) == 0) x = (x < 0f ? -1f : 1f) * (hx - inset);
                    else z = (z < 0f ? -1f : 1f) * (hz - inset);
                }
                n = Normal(x, z);
                return new Vector3(x, H(x, z), z);
            }
            Quaternion Lying(Vector3 n, float follow, float tilt) =>
                Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, n, follow)) * Quaternion.Euler(b.R(-tilt, tilt), b.R(0f, 360f), b.R(-tilt, tilt));
            int Stone() { int k = b.rng.Next(20); return k < 10 ? Con : k < 16 ? Pale : k < 18 ? WallBit : Dust; }

            // the big slabs of floor: thin flat plate lying on the heap with one edge lifted clear, so its thickness and its
            // broken outline show against its own shadow
            var edge = new List<Vector3>();
            for (int k = 0; k < 7; k++)
            {
                Vector3 p, n;
                float w = k < 5 ? b.R(1.15f, 1.6f) : b.R(0.7f, 1f);
                if (k < 5)
                {
                    // one on each flank
                    int side = (k + variant) % 4;
                    var turn = Quaternion.Euler(0f, side * 90f, 0f);
                    float along = (side & 1) == 0 ? hx : hz, deep = (side & 1) == 0 ? hz : hx;
                    p = turn * new Vector3(b.R(-0.55f, 0.55f) * along, 0f, deep - b.R(0.3f, 0.55f));
                    p.y = H(p.x, p.z) - b.R(0f, 0.12f);
                    n = Normal(p.x, p.z);
                }
                else p = On(out n);
                // lifted: turned about a level line on the slope, so the downhill edge comes up out of the rubble
                var level = Vector3.Cross(Vector3.up, n);
                if (level.sqrMagnitude < 1e-4f) level = Vector3.right;
                var q = Quaternion.AngleAxis(-b.R(8f, 20f), level.normalized) * Lying(n, 0.8f, 9f);
                edge.Clear();
                float thick = b.R(0.085f, 0.11f), across = w * b.R(0.55f, 0.8f);
                var mid = p + n * 0.11f;
                b.Plate(k % 3 == 0 ? Pale : Con, mid, w, thick, across, q, edge, Dust);
                if (far) continue;
                // what has slid down on to it: no slab shows a clean face
                for (int bit = 0; bit < 55; bit++)
                {
                    float a = b.R(0f, 6.2832f), r = Mathf.Sqrt(b.R(0f, 1f)) * 0.34f, s = b.R(0f, 1f);
                    s = 0.015f + s * s * s * 0.085f;
                    var lie = mid + q * new Vector3(Mathf.Cos(a) * w * r, thick * 0.55f + s * 0.2f, Mathf.Sin(a) * across * r);
                    b.Box(bit % 7 == 0 ? Brick : bit % 3 == 0 ? Con : Dust, lie, new Vector3(s, s * 0.6f, s * b.R(0.6f, 1.2f)), q * Quaternion.Euler(b.R(-15f, 15f), b.R(0f, 360f), b.R(-15f, 15f)), 0.45f);
                }
                for (int bar = 1 + b.rng.Next(3); bar > 0; bar--)
                {
                    var p0 = edge[b.rng.Next(edge.Count)];
                    var out_ = (p0 - p).normalized;
                    var p1 = p0 + out_ * b.R(0.08f, 0.26f);
                    var p2 = p1 + (out_ + new Vector3(b.R(-0.8f, 0.8f), b.R(-1.1f, 0.4f), b.R(-0.8f, 0.8f))).normalized * b.R(0.06f, 0.24f);
                    b.Bar(Steel, 0.008f, p0 - out_ * 0.1f, p1, p2);
                }
            }
            // lumps of all sizes: mostly small, a few larger; blocks, flat bits of floor and broken lumps by turns
            for (int k = 0; k < (far ? 44 : 150); k++)
            {
                var p = On(out var n);
                float s = b.R(0f, 1f);
                s = 0.09f + s * s * s * 0.3f;
                if (far) s = Mathf.Max(0.3f, s * 1.3f);
                var size = new Vector3(s * b.R(0.8f, 1.35f), s * b.R(0.25f, 0.6f), s * b.R(0.55f, 1.05f));
                var at = p + n * (size.y * b.R(-0.35f, 0.05f));
                if (far) b.Box(Stone(), at, size, Lying(n, 0.6f, 30f), 0.4f);
                else if (k % 3 == 0) b.Slab(Stone(), at, s * 1.4f, b.R(0.045f, 0.075f), s * b.R(0.7f, 1.1f), Lying(n, 0.8f, 30f));
                else if (k % 3 == 1) b.Box(Stone(), at, size, Lying(n, 0.7f, 32f), 0.3f);
                else b.Chunk(Stone(), at, size, Lying(n, 0.7f, 32f), s * 0.18f);
            }
            if (!far)
            {
                // the middle sizes that cover the body between them
                for (int k = 0; k < 600; k++)
                {
                    var p = On(out var n);
                    float s = b.R(0.07f, 0.17f);
                    b.Box(Stone(), p - n * (s * 0.12f), new Vector3(s, s * b.R(0.35f, 0.65f), s * b.R(0.6f, 1.15f)), Lying(n, 0.8f, 34f), 0.42f);
                }
            }
            if (!far)
            {
                // bricks: singly and half ones, and where a piece of wall burst, a clump of them
                Vector3 heart = Vector3.zero;
                for (int k = 0; k < 130; k++)
                {
                    var p = On(out var n);
                    if (k % 22 == 0) heart = p;
                    if (k % 2 == 0)
                    {
                        float x = Mathf.Clamp(heart.x + b.R(-0.22f, 0.22f), -hx, hx), z = Mathf.Clamp(heart.z + b.R(-0.22f, 0.22f), -hz, hz);
                        p = new Vector3(x, H(x, z), z);
                        n = Normal(x, z);
                    }
                    var size = new Vector3(k % 3 == 0 ? b.R(0.08f, 0.13f) : 0.215f, 0.066f, 0.103f);
                    b.Box(Brick, p + n * b.R(-0.01f, 0.025f), size, Lying(n, 0.8f, 28f), 0.12f);
                }
                // and pieces of wall that held together
                for (int k = 0; k < 9; k++)
                {
                    var p = On(out var n);
                    var q = Lying(n, 0.8f, 28f);
                    int rows = 2 + b.rng.Next(3), cols = 1 + b.rng.Next(3);
                    for (int row = 0; row < rows; row++)
                        for (int col = 0; col <= cols; col++)
                        {
                            if (b.rng.Next(3) == 0) continue;
                            var at = new Vector3((col - cols * 0.5f) * 0.22f + (row & 1) * 0.11f, 0.035f, (row - rows * 0.5f) * 0.078f);
                            b.Box(Brick, p + q * (at + new Vector3(b.R(-0.02f, 0.02f), b.R(-0.02f, 0.015f), b.R(-0.008f, 0.008f))), new Vector3(0.208f, 0.1f, 0.066f),
                                q * Quaternion.Euler(b.R(-6f, 6f), b.R(-7f, 7f), b.R(-6f, 6f)), 0.14f);
                        }
                    b.Box(Dust, p, new Vector3(cols * 0.22f, 0.06f, rows * 0.07f), q, 0.35f);
                }
                // fine rubble in every gap
                for (int k = 0; k < 1000; k++)
                {
                    var p = On(out var n);
                    float s = b.R(0f, 1f);
                    s = 0.018f + s * s * 0.075f;
                    int mat = k % 9 == 0 ? Brick : k % 3 == 0 ? Con : k % 3 == 1 ? Pale : Dust;
                    b.Box(mat, p + n * (s * b.R(-0.35f, 0.05f)), new Vector3(s, s * 0.6f, s * b.R(0.6f, 1.2f)), Lying(n, 0.7f, 45f), 0.5f);
                }
                for (int k = 0; k < 4; k++)
                {
                    var p = On(out var n);
                    b.Box(Wood, p + n * 0.05f, new Vector3(b.R(0.6f, 1.3f), 0.035f, b.R(0.06f, 0.13f)), Lying(n, 0.9f, 18f), 0.08f);
                }
                // bars out of the top
                for (int k = 0; k < 6; k++)
                {
                    float x = b.R(-0.7f, 0.7f) * hx, z = b.R(-0.7f, 0.7f) * hz;
                    var p0 = new Vector3(x, H(x, z) - 0.15f, z);
                    var p1 = p0 + new Vector3(b.R(-0.25f, 0.25f), b.R(0.22f, 0.45f), b.R(-0.25f, 0.25f));
                    b.Limit = new Vector3(hx, hy + 0.14f, hz);
                    b.Bar(Steel, 0.009f, p0, p1, p1 + new Vector3(b.R(-0.3f, 0.3f), b.R(-0.2f, 0.06f), b.R(-0.3f, 0.3f)));
                }
                b.Limit = null;
                // the box stops rounds over the whole flank: rubble of all sizes stands out of the skin from the floor up
                b.Limit = new Vector3(hx + 0.03f, full ? hy - 0.04f : hy, hz + 0.03f);
                for (int k = 0; full && k < 520; k++)
                {
                    bool alongX = k % 2 == 0;
                    float way = k % 4 < 2 ? -1f : 1f, t = b.R(-0.98f, 0.98f), y = b.R(ground, ground + high * 0.86f), inset = 0f;
                    Vector3 At(float d) => alongX ? new Vector3(t * hx, y, way * (hz - d)) : new Vector3(way * (hx - d), y, t * hz);
                    while (inset < 0.6f && H(At(inset).x, At(inset).z) < y) inset += 0.04f;
                    if (H(At(inset).x, At(inset).z) < y - 0.08f) continue;
                    float s = Mathf.Lerp(0.07f, 0.27f, Mathf.Pow(b.R(0f, 1f), 1.8f));
                    var at = At(inset + s * b.R(0f, 0.25f));
                    b.Box(k % 6 == 0 ? Brick : Stone(), at, new Vector3(s * b.R(0.8f, 1.6f), s * b.R(0.4f, 0.8f), s * b.R(0.7f, 1.2f)),
                        Quaternion.Euler(b.R(-38f, 38f), b.R(0f, 360f), b.R(-38f, 38f)), 0.42f);
                }
                b.Limit = null;
                // the foot is all broken stuff: no smooth skirt of dust shows
                for (int k = 0; k < ring.Count * 4; k++)
                {
                    int i = k % ring.Count;
                    var at = Vector3.Lerp(Vector3.Lerp(ring[i], ring[(i + 1) % ring.Count], b.R(0f, 1f)), Vector3.Lerp(toe[i], toe[(i + 1) % ring.Count], b.R(0f, 1f)), b.R(-0.1f, 0.85f));
                    float s = b.R(0f, 1f);
                    s = 0.025f + s * s * s * 0.16f;
                    var turn = Quaternion.Euler(b.R(-35f, 35f), b.R(0f, 360f), b.R(-35f, 35f));
                    int mat = k % 8 == 0 ? Brick : k % 3 == 0 ? Con : k % 3 == 1 ? Pale : Dust;
                    if (s > 0.09f) b.Chunk(mat, at + Vector3.up * (s * 0.12f), new Vector3(s, s * 0.6f, s * b.R(0.6f, 1.1f)), turn, s * 0.2f);
                    else b.Box(mat, at + Vector3.up * (s * 0.2f), new Vector3(s, s * 0.6f, s * b.R(0.6f, 1.1f)), turn, 0.5f);
                }
                // what has rolled off: big near the foot, grit further out
                for (int k = 0; k < 260; k++)
                {
                    float a = b.R(0f, 6.2832f), out_ = Mathf.Pow(b.R(0f, 1f), 1.6f);
                    float cx = Mathf.Cos(a), cz = Mathf.Sin(a), e = 1f / Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cz));
                    float s = Mathf.Lerp(0.17f, 0.02f, out_) * b.R(0.5f, 1.3f);
                    var at = new Vector3(cx * e * (hx - 0.05f + out_ * 0.95f), ground + s * 0.2f + 0.02f * (1f - out_), cz * e * (hz - 0.05f + out_ * 0.95f));
                    var turn = Quaternion.Euler(b.R(-18f, 18f), b.R(0f, 360f), b.R(-18f, 18f));
                    int mat = k % 5 == 0 ? Brick : k % 2 == 0 ? Con : k % 4 == 1 ? Pale : Dust;
                    if (s > 0.09f) b.Chunk(mat, at, new Vector3(s, s * 0.55f, s * b.R(0.6f, 1.1f)), turn, s * 0.18f);
                    else b.Box(mat, at, new Vector3(s, s * 0.55f, s * b.R(0.6f, 1.1f)), turn, 0.45f);
                }
            }
            b.Limit = null;
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2PlacesPerf")) Debug.Log($"[LR2] Places pile {variant} far={far}: {b.Tris} triangles");
            return b.Make("LR2 places pile " + variant + (far ? " far" : ""));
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

        /// <summary>The height of the floor beside a berm, in its own box (-0.5 to 0.5).</summary>
        private static float Floor(Transform t, Vector3 size)
        {
            float low = float.MaxValue;
            for (int side = 0; side < 4; side++)
            {
                var way = side < 2 ? t.right * ((side & 1) * 2 - 1) * (size.x * 0.5f + 0.35f) : t.forward * ((side & 1) * 2 - 1) * (size.z * 0.5f + 0.35f);
                if (Physics.Raycast(t.position + way + Vector3.up * size.y, Vector3.down, out var hit, size.y * 2.5f, LR2.Core.LR2Layers.GroundMask, QueryTriggerInteraction.Ignore))
                    low = Mathf.Min(low, hit.point.y);
            }
            return low < float.MaxValue ? (low - t.position.y) / size.y : -0.265f;
        }

        private static void BuildDebris(Scene_ map)
        {
            var piles = new Mesh[4];
            var piles1 = new Mesh[4]; var shades = new Mesh[4];
            var chunks = new Mesh[4];
            var blocks = new Mesh[3];
            // dry and dusty: the floors' own pictures shine like foil on small facets in a low sun
            var dulls = new Dictionary<(Material, float), Material>();
            Material Dull(Material m, float bright)
            {
                if (m == null) return null;
                // grey with dust: the low sun warms it by itself. The hill map's walls are pale and its heaps lie in their shade.
                if (!dulls.TryGetValue((m, bright), out var d)) dulls[(m, bright)] = d = map.Tinted(m,
                    bright * (map.name == "LR2_Saltworks" ? new Color(1.55f, 1.5f, 1.42f) : new Color(1.2f, 1.2f, 1.17f)), 0.07f);
                return d;
            }
            var dust = map.Concrete != null ? map.Tinted(map.Concrete, map.name == "LR2_Saltworks" ? new Color(1.08f, 1.02f, 0.93f) : new Color(0.95f, 0.93f, 0.88f), 0.03f) : null;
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
                // a map with no brickwork of its own still has broken brick in its rubble
                var fired = map.Brick != null ? map.Tinted(map.Brick, new Color(0.76f, 0.66f, 0.6f), 0.07f) : Dull(map.Concrete ?? src, 0.7f);
                if (map.Brick == null) fired = map.Tinted(map.Concrete ?? src, new Color(0.66f, 0.45f, 0.35f), 0.07f);
                var mats = new[] { Dull(own, 0.72f), dust != null ? dust : Dull(src, 0.4f), fired, map.Steel ?? src, Dull(pile ? own : from, 0.95f), Dull(map.Wood ?? src, 0.7f), Dull(from, 0.7f) };
                int v = rnd.Next(12);
                var six = new[] { mats[0], mats[1], mats[2], mats[3], mats[4], mats[5] };     // a material too many draws the last part twice
                if (pile)
                {
                    int k = v % piles.Length;
                    if (piles[k] == null) { piles[k] = Once(k, () => PileMesh(k, false)); piles1[k] = Once(10 + k, () => PileMesh(k, true)); shades[k] = Once(20 + k, () => { s_onePart = true; try { return PileMesh(k, true); } finally { s_onePart = false; } }); }
                    var holder = new GameObject("LR2 debris pile").transform;
                    holder.SetParent(t, false);
                    // the meshes take the floor to be a quarter up the box: a berm sunk more or less than that is made up for
                    holder.localPosition = new Vector3(0f, Mathf.Clamp(Floor(t, s) + 0.265f, -0.12f, 0.12f), 0f);
                    // turned half round now and then: four meshes read as eight
                    if ((v / 4 & 1) == 1) holder.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    var near = Draw(holder, "near", piles[k], mats, true);
                    var farOne = Draw(holder, "far", piles1[k], mats, false);
                    // far off, one plain body throws the whole shadow
                    var proxy = Draw(holder, "far", shades[k], new[] { mats[0] }, true);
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
                    Draw(t, "LR2 debris chunks", chunks[k], six, false);
                    nChunk++;
                }
                else
                {
                    int k = v % blocks.Length;
                    if (blocks[k] == null) blocks[k] = Once(40 + k, () => BlockMesh(k));
                    Draw(t, "LR2 debris block", blocks[k], six, true);
                    nBlock++;
                }
                r.enabled = false;
                map.hidden.Add(r);
            }
            map.log.Append($" debris: {nPile} piles, {nChunk} chunk heaps, {nBlock} blocks;");
        }
    }
}
