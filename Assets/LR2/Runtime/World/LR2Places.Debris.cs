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

        /// <summary>A heap of demolition waste filling the box of an edge berm: a core of grit, broken slabs tilted into it,
        /// chunks of all sizes, brick pieces, bent bars and a skirt of pebbles. <paramref name="far"/>: only core and slabs.</summary>
        private static Mesh PileMesh(int variant, bool far)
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

        /// <summary>A few broken pieces where one faceted lump lay.</summary>
        private static Mesh ChunkMesh(int variant)
        {
            var b = new Builder(6, 9300 + variant * 11);
            b.UnitBox = ChunkSize;
            float ground = -0.5f * ChunkSize.y;
            b.Slab(Con, new Vector3(b.R(-0.1f, 0.1f), ground + 0.11f, b.R(-0.08f, 0.08f)), b.R(0.45f, 0.62f), 0.11f, b.R(0.3f, 0.45f), Quaternion.Euler(b.R(-25f, 25f), b.R(0f, 360f), b.R(-25f, 25f)));
            for (int k = 0; k < 5; k++)
            {
                float s = b.R(0.1f, 0.26f);
                b.Box(k == 0 ? Pale : Con, new Vector3(b.R(-0.3f, 0.3f), ground + s * 0.28f, b.R(-0.26f, 0.26f)), new Vector3(s, s * 0.7f, s * 0.85f), Quaternion.Euler(b.R(-30f, 30f), b.R(0f, 360f), b.R(-30f, 30f)), 0.35f);
            }
            for (int k = 0; k < 3; k++)
                b.Box(Brick, new Vector3(b.R(-0.4f, 0.4f), ground + 0.035f, b.R(-0.34f, 0.34f)), new Vector3(0.2f, 0.066f, 0.1f), Quaternion.Euler(b.R(-12f, 12f), b.R(0f, 360f), b.R(-12f, 12f)), 0.18f);
            for (int k = 0; k < 26; k++)
            {
                float s = b.R(0.018f, 0.06f);
                b.Box(k % 3 == 0 ? Dust : Con, new Vector3(b.R(-0.55f, 0.55f), ground + s * 0.25f, b.R(-0.5f, 0.5f)), Vector3.one * s, Quaternion.Euler(b.R(-40f, 40f), b.R(0f, 360f), b.R(-40f, 40f)), 0.4f);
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

        private static void BuildDebris(Scene_ map)
        {
            var piles = new Mesh[4];
            var piles1 = new Mesh[4];
            var chunks = new Mesh[4];
            var blocks = new Mesh[3];
            Mesh Keep(Mesh m) { map.owned.Add(m); return m; }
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
                var mats = new[] { block || chunk ? src : map.Concrete ?? src, map.Dirt ?? src, map.Brick ?? src, map.Steel ?? src, chunk ? src : map.Pale ?? src, map.Wood ?? src };
                int v = rnd.Next(12);
                if (pile)
                {
                    int k = v % piles.Length;
                    if (piles[k] == null) { piles[k] = Keep(PileMesh(k, false)); piles1[k] = Keep(PileMesh(k, true)); }
                    var holder = new GameObject("LR2 debris pile").transform;
                    holder.SetParent(t, false);
                    // turned half round now and then: four meshes read as eight
                    if ((v / 4 & 1) == 1) holder.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    var near = Draw(holder, "near", piles[k], mats, true);
                    var farOne = Draw(holder, "far", piles1[k], mats, true);
                    var lod = holder.gameObject.AddComponent<LODGroup>();
                    lod.SetLODs(new[]
                    {
                        new LOD(0.16f, new Renderer[] { near.GetComponent<MeshRenderer>() }),
                        new LOD(0.006f, new Renderer[] { farOne.GetComponent<MeshRenderer>() }),
                    });
                    lod.RecalculateBounds();
                    nPile++;
                }
                else if (chunk)
                {
                    int k = v % chunks.Length;
                    if (chunks[k] == null) chunks[k] = Keep(ChunkMesh(k));
                    Draw(t, "LR2 debris chunks", chunks[k], mats, false);
                    nChunk++;
                }
                else
                {
                    int k = v % blocks.Length;
                    if (blocks[k] == null) blocks[k] = Keep(BlockMesh(k));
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
