// LR2BevelBox.cs - bevelled / rounded box mesh DATA generator (no UnityEngine.Mesh, no engine objects).
// C# 9.0, netstandard2.1. Uses only Vector2/Vector3/Color32 value types and System.Math, so a console
// harness can compile it unchanged against UnityEngine.CoreModule.dll.
//
// Everything is generated in UNIT space ([-0.5,+0.5]^3). The owning GameObject keeps localScale = world size
// and its BoxCollider. The bevel is a true rounded box of the WORLD size (sx,sy,sz) with radius r metres,
// divided by the size per axis, so it is anisotropic in unit space and round / r metres wide in the world.
//
// Topology: 8 corner patches (triangular lattice, n segments per side), 12 edge strips (n quads wide, one quad
// long), 6 flat faces (one quad each). Lattice vertex (i,j,k), i+j+k=n  ->  direction normalize(f(i),f(j),f(k)),
// f(m)=sin(90deg*m/n), so the arc on every strip is uniformly spaced in angle.
// Surface point = sign*(halfSize - r + r*dir) per axis, world normal = dir.
using System;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>Mesh data in unit space. Stored normals are normalize(S * worldNormal) so that Unity's
    /// inverse-transpose transform for the non-uniformly scaled object gives back the wanted world normal.</summary>
    public sealed class LR2BevelMeshData
    {
        public Vector3[] vertices;
        public Vector3[] normals;
        public Vector2[] uv;
        public Color32[] colors32;
        public int[] triangles;
        public Vector3 worldSize;      // size the mesh was built for
        public float radiusUsed;       // radius after clamping (metres)
        public int segments;
        public int VertexCount { get { return vertices.Length; } }
        public int TriangleCount { get { return triangles.Length / 3; } }
    }

    /// <summary>Cache key. qx/qy/qz = size in millimetres quantised to 1 cm below 1 m and 5 cm above (relative error <= 5 % for sizes >= 10 cm), qr = radius in mm, segments, chip seed and probability in 1 % steps. BuildFromKey(key) is a pure function of the key.</summary>
    public struct LR2BevelKey : IEquatable<LR2BevelKey>
    {
        public int qx, qy, qz, qr, segments, chipSeed, chipProbQ;
        public bool Equals(LR2BevelKey o)
        {
            return qx == o.qx && qy == o.qy && qz == o.qz && qr == o.qr && segments == o.segments
                && chipSeed == o.chipSeed && chipProbQ == o.chipProbQ;
        }
        public override bool Equals(object obj) { return obj is LR2BevelKey && Equals((LR2BevelKey)obj); }
        public override int GetHashCode()
        {
            unchecked
            {
                int h = qx; h = h * 31 + qy; h = h * 31 + qz; h = h * 31 + qr; h = h * 31 + segments;
                h = h * 31 + chipSeed; h = h * 31 + chipProbQ; return h;
            }
        }
        public override string ToString()
        {
            return "SM_LR2_Bevel_" + qx + "_" + qy + "_" + qz + "_r" + qr + "_n" + segments + "_c" + chipSeed + "_p" + chipProbQ;
        }
    }

    public static class LR2BevelBox
    {
        public const float MaxRadiusFraction = 0.45f; // r <= 0.45 * smallest dimension
        public const float ChipMinDepth = 0.04f;      // metres
        public const float ChipMaxDepth = 0.10f;      // metres
        private const double Sqrt2 = 1.4142135623730951;
        private const double Sqrt3 = 1.7320508075688772;

        // ------------------------------------------------------------------ public helpers
        public static float ClampRadius(float sx, float sy, float sz, float r)
        {
            float m = Math.Min(sx, Math.Min(sy, sz));
            float c = Math.Min(r, MaxRadiusFraction * m);
            return c >= 1e-5f ? c : 1e-5f; // also catches NaN and negative
        }

        /// <summary>Quantise one dimension, result in millimetres: 1 cm steps below 1 m, 5 cm steps from 1 m (at least 10 mm).
        /// Relative error is at most 5 % for sizes >= 10 cm, so the bevel of the real (scaled) box stays within 5 % of r.</summary>
        public static int QuantizeMm(float v)
        {
            if (!(v > 0.01f)) return 10;
            if (v < 1f) { int q = (int)Math.Round(v * 100f, MidpointRounding.AwayFromZero); if (q < 1) q = 1; return q >= 100 ? 1000 : q * 10; }
            return (int)Math.Round(v * 20f, MidpointRounding.AwayFromZero) * 50;
        }

        public static float QuantizeSize(float v) { return QuantizeMm(v) * 0.001f; }

        public static LR2BevelKey MakeKey(float sx, float sy, float sz, float radius, int segments, int chipSeed, float chipProbability)
        {
            LR2BevelKey k;
            k.qx = QuantizeMm(sx); k.qy = QuantizeMm(sy); k.qz = QuantizeMm(sz);
            float rc = ClampRadius(k.qx * 0.001f, k.qy * 0.001f, k.qz * 0.001f, radius);
            k.qr = (int)Math.Round(rc * 1000f);
            k.segments = Math.Max(1, Math.Min(8, segments));
            // probability in 1 % steps, at least 1 % when chips were requested at all, so a tiny p never aliases with "no chips"
            int pq = chipProbability > 0f ? (int)Math.Round(Math.Min(1f, chipProbability) * 100f) : 0;
            if (chipProbability > 0f && pq < 1) pq = 1;
            k.chipProbQ = pq;
            k.chipSeed = pq > 0 ? chipSeed : 0;
            return k;
        }

        public static string MakeKeyString(float sx, float sy, float sz, float radius, int segments, int chipSeed, float chipProbability)
        {
            return MakeKey(sx, sy, sz, radius, segments, chipSeed, chipProbability).ToString();
        }

        public static LR2BevelMeshData BuildFromKey(LR2BevelKey k)
        {
            return Build(k.qx * 0.001f, k.qy * 0.001f, k.qz * 0.001f, k.qr * 0.001f, k.segments, k.chipSeed, k.chipProbQ * 0.01f);
        }

        // ------------------------------------------------------------------ hashing
        private static uint Hash(uint a, uint b)
        {
            unchecked
            {
                uint h = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u) * 0x85EBCA6Bu;
                h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
                return h;
            }
        }
        private static double Hash01(int seed, int salt)
        {
            return (Hash((uint)seed, (uint)salt) >> 8) / 16777216.0;
        }

        // ------------------------------------------------------------------ main entry
        /// <param name="segments">1 = flat chamfer, 2 or 3 = rounded.</param>
        /// <param name="chipSeed">seed for chips (used only when chipProbability &gt; 0)</param>
        /// <param name="chipProbability">0..1, chance per corner and per strip end</param>
        public static LR2BevelMeshData Build(float sx, float sy, float sz, float radius, int segments, int chipSeed, float chipProbability)
        {
            if (!(sx >= 1e-4f)) sx = 1e-4f;
            if (!(sy >= 1e-4f)) sy = 1e-4f;
            if (!(sz >= 1e-4f)) sz = 1e-4f;
            int n = Math.Max(1, Math.Min(8, segments));
            double[] S = { sx, sy, sz };
            double r = ClampRadius(sx, sy, sz, radius);
            int W = n + 1, perCorner = W * W, nLat = 8 * perCorner;

            // ---- lattice: direction, base position, final position (world metres, origin at box centre)
            double[] f = new double[n + 1];
            for (int m = 0; m <= n; m++) f[m] = Math.Sin(Math.PI * 0.5 * m / n);
            f[0] = 0.0; f[n] = 1.0;
            double[] dir = new double[nLat * 3];
            double[] basePos = new double[nLat * 3];
            double[] pos = new double[nLat * 3];
            bool[] chipped = new bool[nLat];
            int[] latI = new int[nLat * 3]; // lattice comps per axis

            for (int c = 0; c < 8; c++)
                for (int j = 0; j <= n; j++)
                    for (int k = 0; j + k <= n; k++)
                    {
                        int id = c * perCorner + j * W + k;
                        int i = n - j - k;
                        double dx = f[i], dy = f[j], dz = f[k];
                        double len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                        dx /= len; dy /= len; dz /= len;
                        dir[id * 3] = dx; dir[id * 3 + 1] = dy; dir[id * 3 + 2] = dz;
                        latI[id * 3] = i; latI[id * 3 + 1] = j; latI[id * 3 + 2] = k;
                        for (int a = 0; a < 3; a++)
                        {
                            double sg = ((c >> a) & 1) == 1 ? 1.0 : -1.0;
                            double d = dir[id * 3 + a];
                            double h = S[a] * 0.5;
                            double w = d >= 1.0 - 1e-12 ? h : (h - r) + r * d;
                            basePos[id * 3 + a] = sg * w;
                            pos[id * 3 + a] = sg * w;
                        }
                    }

            // ---- chips (world metres): displace lattice vertices inward along the corner / edge diagonal
            if (chipProbability > 0f)
                ApplyChips(S, n, perCorner, nLat, latI, basePos, pos, dir, chipped, chipSeed, chipProbability, r);

            // ---- triangles
            int maxT = 12 + 24 * n + 8 * n * n;
            int[] tl = new int[maxT * 3];
            int[] tOwner = new int[maxT];
            int[] tG = new int[maxT];
            int T = 0;

            // flat faces: axis a, sign s
            for (int a = 0; a < 3; a++)
            {
                int p = (a + 1) % 3, q = (a + 2) % 3; // cyclic so (p,q,a) is right-handed; orientation is fixed below anyway
                for (int s = 0; s < 2; s++)
                {
                    int c00 = Corner(a, s, p, 0, q, 0), c10 = Corner(a, s, p, 1, q, 0), c11 = Corner(a, s, p, 1, q, 1), c01 = Corner(a, s, p, 0, q, 1);
                    int l00 = PureLat(c00, a, n, W, perCorner), l10 = PureLat(c10, a, n, W, perCorner);
                    int l11 = PureLat(c11, a, n, W, perCorner), l01 = PureLat(c01, a, n, W, perCorner);
                    int owner = a * 2 + s;
                    AddTri(tl, tOwner, tG, ref T, basePos, l00, l10, l11, owner, 0);
                    AddTri(tl, tOwner, tG, ref T, basePos, l00, l11, l01, owner, 0);
                }
            }

            // edge strips: axis a is the long axis; corners A (bit a = 0) and B (bit a = 1)
            for (int a = 0; a < 3; a++)
            {
                int p = a == 0 ? 1 : 0, q = a == 2 ? 1 : 2; // the two other axes, ascending
                for (int sp = 0; sp < 2; sp++)
                    for (int sq = 0; sq < 2; sq++)
                    {
                        int cA = (sp << p) | (sq << q);
                        int cB = cA | (1 << a);
                        for (int t = 0; t < n; t++)
                        {
                            int a0 = RowLat(cA, a, p, q, n, t, W, perCorner), a1 = RowLat(cA, a, p, q, n, t + 1, W, perCorner);
                            int b0 = RowLat(cB, a, p, q, n, t, W, perCorner), b1 = RowLat(cB, a, p, q, n, t + 1, W, perCorner);
                            double dp = dir[a0 * 3 + p] + dir[a1 * 3 + p], dq = dir[a0 * 3 + q] + dir[a1 * 3 + q];
                            int ax = dp >= dq - 1e-9 ? p : q;
                            int sgn = ax == p ? sp : sq;
                            int owner = ax * 2 + sgn;
                            AddTri(tl, tOwner, tG, ref T, basePos, a0, a1, b1, owner, 0);
                            AddTri(tl, tOwner, tG, ref T, basePos, a0, b1, b0, owner, 0);
                        }
                    }
            }

            // corner patches: triangular lattice (j,k) with i = n-j-k
            for (int c = 0; c < 8; c++)
            {
                for (int j = 0; j < n; j++)
                    for (int k = 0; j + k < n; k++)
                    {
                        int l0 = c * perCorner + j * W + k;
                        int l1 = c * perCorner + (j + 1) * W + k;
                        int l2 = c * perCorner + j * W + (k + 1);
                        AddTri(tl, tOwner, tG, ref T, basePos, l0, l1, l2, PatchOwner(c, dir, l0, l1, l2), 1);
                        if (j + k + 2 <= n)
                        {
                            int l3 = c * perCorner + (j + 1) * W + (k + 1);
                            AddTri(tl, tOwner, tG, ref T, basePos, l1, l3, l2, PatchOwner(c, dir, l1, l3, l2), 1);
                        }
                    }
            }

            // ---- vertex dedupe: key = (lattice vertex, uv owner face, patch flag)
            int[] vmap = new int[nLat * 12];
            for (int i = 0; i < vmap.Length; i++) vmap[i] = -1;
            int[] triVert = new int[T * 3];
            int[] vLat = new int[T * 3], vOwner = new int[T * 3], vG = new int[T * 3];
            int V = 0;
            for (int t = 0; t < T; t++)
                for (int e = 0; e < 3; e++)
                {
                    int lat = tl[t * 3 + e];
                    int key = (lat * 6 + tOwner[t]) * 2 + tG[t];
                    int vi = vmap[key];
                    if (vi < 0) { vi = V++; vmap[key] = vi; vLat[vi] = lat; vOwner[vi] = tOwner[t]; vG[vi] = tG[t]; }
                    triVert[t * 3 + e] = vi;
                }

            // ---- chip normals: area weighted average of the final triangles around each chipped lattice vertex
            double[] acc = null;
            if (chipProbability > 0f)
            {
                acc = new double[nLat * 3];
                for (int t = 0; t < T; t++)
                {
                    int l0 = tl[t * 3], l1 = tl[t * 3 + 1], l2 = tl[t * 3 + 2];
                    double ux = pos[l1 * 3] - pos[l0 * 3], uy = pos[l1 * 3 + 1] - pos[l0 * 3 + 1], uz = pos[l1 * 3 + 2] - pos[l0 * 3 + 2];
                    double vx = pos[l2 * 3] - pos[l0 * 3], vy = pos[l2 * 3 + 1] - pos[l0 * 3 + 1], vz = pos[l2 * 3 + 2] - pos[l0 * 3 + 2];
                    double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                    for (int e = 0; e < 3; e++)
                    {
                        int l = tl[t * 3 + e];
                        acc[l * 3] += nx; acc[l * 3 + 1] += ny; acc[l * 3 + 2] += nz;
                    }
                }
            }

            // ---- output arrays
            var res = new LR2BevelMeshData();
            res.vertices = new Vector3[V]; res.normals = new Vector3[V]; res.uv = new Vector2[V];
            res.colors32 = new Color32[V]; res.triangles = new int[T * 3];
            res.worldSize = new Vector3(sx, sy, sz); res.radiusUsed = (float)r; res.segments = n;
            for (int t = 0; t < T * 3; t++) res.triangles[t] = triVert[t];

            for (int v = 0; v < V; v++)
            {
                int lat = vLat[v];
                double ux = pos[lat * 3] / S[0], uy = pos[lat * 3 + 1] / S[1], uz = pos[lat * 3 + 2] / S[2];
                ux = Clamp(ux, -0.5, 0.5); uy = Clamp(uy, -0.5, 0.5); uz = Clamp(uz, -0.5, 0.5);
                res.vertices[v] = new Vector3((float)ux, (float)uy, (float)uz);

                // world normal -> stored normal normalize(S * nWorld)
                double wx = dir[lat * 3], wy = dir[lat * 3 + 1], wz = dir[lat * 3 + 2];
                // sign of the octant
                int c = lat / perCorner;
                wx *= ((c & 1) != 0) ? 1.0 : -1.0; wy *= ((c & 2) != 0) ? 1.0 : -1.0; wz *= ((c & 4) != 0) ? 1.0 : -1.0;
                if (acc != null && chipped[lat])
                {
                    double ax = acc[lat * 3], ay = acc[lat * 3 + 1], az = acc[lat * 3 + 2];
                    double al = Math.Sqrt(ax * ax + ay * ay + az * az);
                    if (al > 1e-20) { wx = ax / al; wy = ay / al; wz = az / al; }
                }
                double sxn = wx * S[0], syn = wy * S[1], szn = wz * S[2];
                double sl = Math.Sqrt(sxn * sxn + syn * syn + szn * szn);
                res.normals[v] = new Vector3((float)(sxn / sl), (float)(syn / sl), (float)(szn / sl));

                // uv: continue the owner face, always 0..1 over the full face (unit-cube projection)
                int owner = vOwner[v];
                res.uv[v] = FaceUV(owner, ux, uy, uz);

                // colours
                double dxm = dir[lat * 3], dym = dir[lat * 3 + 1], dzm = dir[lat * 3 + 2];
                double mx = Math.Max(dxm, Math.Max(dym, dzm)), mn = Math.Min(dxm, Math.Min(dym, dzm));
                double mid = dxm + dym + dzm - mx - mn;
                double edge;
                if (n == 1)
                {
                    int oa = owner >> 1;
                    edge = dir[lat * 3 + oa] < 0.5 ? 1.0 : 0.0; // chamfer has no centre vertex: ramps 0 -> 1 across the strip
                }
                else edge = Math.Atan2(mid, mx) / (Math.PI * 0.25); // 0 on the face boundary, 1 on the 45 degree centre line
                byte rr = (byte)Math.Round(Clamp(edge, 0, 1) * 255.0);
                byte gg = vG[v] == 1 ? (byte)255 : (byte)0;
                byte bb = (byte)Math.Round(Clamp(uy + 0.5, 0, 1) * 255.0);
                res.colors32[v] = new Color32(rr, gg, bb, 255);
            }
            return res;
        }

        // ------------------------------------------------------------------ internals
        private static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        // corner index from (axis a at sign s) and two other axes' bits
        private static int Corner(int a, int s, int p, int bp, int q, int bq) { return (s << a) | (bp << p) | (bq << q); }

        private static int PureLat(int corner, int axis, int n, int W, int perCorner)
        {
            int j = axis == 1 ? n : 0, k = axis == 2 ? n : 0; // lattice comps: i->x, j->y, k->z
            return corner * perCorner + j * W + k;
        }

        // lattice id on the strip boundary row of corner c: comp along a is 0, comp p = n-t, comp q = t
        private static int RowLat(int c, int a, int p, int q, int n, int t, int W, int perCorner)
        {
            int ci = 0, cj = 0, ck = 0;
            int vp = n - t, vq = t;
            SetComp(a, 0, ref ci, ref cj, ref ck);
            SetComp(p, vp, ref ci, ref cj, ref ck);
            SetComp(q, vq, ref ci, ref cj, ref ck);
            return c * perCorner + cj * W + ck;
        }
        private static void SetComp(int axis, int v, ref int i, ref int j, ref int k)
        {
            if (axis == 0) i = v; else if (axis == 1) j = v; else k = v;
        }

        private static int PatchOwner(int c, double[] dir, int l0, int l1, int l2)
        {
            double sx = dir[l0 * 3] + dir[l1 * 3] + dir[l2 * 3];
            double sy = dir[l0 * 3 + 1] + dir[l1 * 3 + 1] + dir[l2 * 3 + 1];
            double sz = dir[l0 * 3 + 2] + dir[l1 * 3 + 2] + dir[l2 * 3 + 2];
            double m = Math.Max(sx, Math.Max(sy, sz));
            int ax = sx >= m - 1e-9 ? 0 : (sy >= m - 1e-9 ? 1 : 2);
            return ax * 2 + ((c >> ax) & 1);
        }

        // adds a triangle, flipping it if its normal (from the un-chipped positions) points toward the box centre
        private static void AddTri(int[] tl, int[] tOwner, int[] tG, ref int T, double[] bp, int l0, int l1, int l2, int owner, int g)
        {
            double ux = bp[l1 * 3] - bp[l0 * 3], uy = bp[l1 * 3 + 1] - bp[l0 * 3 + 1], uz = bp[l1 * 3 + 2] - bp[l0 * 3 + 2];
            double vx = bp[l2 * 3] - bp[l0 * 3], vy = bp[l2 * 3 + 1] - bp[l0 * 3 + 1], vz = bp[l2 * 3 + 2] - bp[l0 * 3 + 2];
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            double cx = bp[l0 * 3] + bp[l1 * 3] + bp[l2 * 3], cy = bp[l0 * 3 + 1] + bp[l1 * 3 + 1] + bp[l2 * 3 + 1], cz = bp[l0 * 3 + 2] + bp[l1 * 3 + 2] + bp[l2 * 3 + 2];
            if (nx * cx + ny * cy + nz * cz < 0) { int tmp = l1; l1 = l2; l2 = tmp; }
            tl[T * 3] = l0; tl[T * 3 + 1] = l1; tl[T * 3 + 2] = l2;
            tOwner[T] = owner; tG[T] = g; T++;
        }

        private static Vector2 FaceUV(int owner, double x, double y, double z)
        {
            int a = owner >> 1; bool pos = (owner & 1) == 1;
            double u, v;
            // Unity is left-handed: seen from outside, screen-right = cross(up, viewDirection). The maps below are therefore
            // +x: u=+z, -x: u=-z, +z: u=-x, -z: u=+x (v=+y on all four), +y: u=+x v=+z, -y: u=-x v=+z, so no face is mirrored.
            if (a == 0) { u = pos ? 0.5 + z : 0.5 - z; v = 0.5 + y; }
            else if (a == 2) { u = pos ? 0.5 - x : 0.5 + x; v = 0.5 + y; }
            else { u = pos ? 0.5 + x : 0.5 - x; v = 0.5 + z; }
            return new Vector2((float)Clamp(u, 0, 1), (float)Clamp(v, 0, 1));
        }

        // Chips (simplified notch, see README): a chipped corner patch is translated RIGIDLY inward by 4..10 cm (world metres)
        //  - corner chip: along the corner diagonal (all three axes), edge chip: along the edge diagonal (two axes, away
        //    from the strip's axis). The strip behind the patch is stretched between the moved end and the unmoved far end,
        //    so an edge chip is a dent that tapers along the strip. Per vertex hash jitter (<= 5 % of r) makes it irregular.
        // Rigid translation (not per vertex noise of the 4..10 cm size) is what keeps the surface from folding: the patch
        // lattice spacing is only ~r, much smaller than the chip depth.
        // Corners 0 (-,-,-) and 7 (+,+,+) are never chipped: together they keep the mesh touching all six bounding planes.
        // Pure displacement of shared lattice vertices => the surface stays closed and inside the unit cube.
        private static void ApplyChips(double[] S, int n, int perCorner, int nLat, int[] latI, double[] basePos, double[] pos,
                                       double[] dir, bool[] chipped, int seed, float prob, double r)
        {
            double minDim = Math.Min(S[0], Math.Min(S[1], S[2]));
            double maxDepth = Math.Min(ChipMaxDepth, 0.35 * minDim);
            double minDepth = Math.Min(ChipMinDepth, maxDepth);
            double[] shift = new double[8 * 3]; // inward shift per corner and axis (metres, >= 0)
            for (int c = 1; c < 7; c++)
            {
                if (Hash01(seed, c * 31 + 1) < prob)
                {
                    double d = (minDepth + (maxDepth - minDepth) * Hash01(seed, c * 31 + 2)) / Sqrt3;
                    shift[c * 3] += d; shift[c * 3 + 1] += d; shift[c * 3 + 2] += d;
                }
                for (int a = 0; a < 3; a++)
                {
                    int p = a == 0 ? 1 : 0, q = a == 2 ? 1 : 2;
                    int sp = (c >> p) & 1, sq = (c >> q) & 1, end = (c >> a) & 1;
                    int e = ((a * 4 + sp * 2 + sq) * 2) + end;
                    if (Hash01(seed, 1000 + e * 31 + 1) >= prob) continue;
                    double d = (minDepth + (maxDepth - minDepth) * Hash01(seed, 1000 + e * 31 + 2)) / Sqrt2;
                    shift[c * 3 + p] += d; shift[c * 3 + q] += d;
                }
                // a corner chip and its edge chips may hit the same patch: keep the total move within the documented 4..10 cm
                double tot = Math.Sqrt(shift[c * 3] * shift[c * 3] + shift[c * 3 + 1] * shift[c * 3 + 1] + shift[c * 3 + 2] * shift[c * 3 + 2]);
                if (tot > maxDepth) { double k = maxDepth / tot; shift[c * 3] *= k; shift[c * 3 + 1] *= k; shift[c * 3 + 2] *= k; }
                for (int a = 0; a < 3; a++)
                {
                    double cap = 0.3 * (S[a] * 0.5 - r); // stays well away from the centre plane and from the opposite patch
                    if (shift[c * 3 + a] > cap) shift[c * 3 + a] = cap;
                    if (S[a] * 0.5 - r < 0.5 * ChipMinDepth) shift[c * 3 + a] = 0.0; // too thin to host a notch on this axis
                }
            }
            for (int id = 0; id < nLat; id++)
            {
                int c = id / perCorner, rem = id % perCorner, j = rem / (n + 1), k = rem % (n + 1);
                if (j + k > n) continue;
                bool any = false;
                for (int a = 0; a < 3; a++)
                {
                    double s = shift[c * 3 + a];
                    if (s <= 0) continue;
                    double ih = S[a] * 0.5 - r;
                    double jit = Math.Min(0.05 * r, 0.1 * ih) * (Hash01(seed, id * 7 + a) - 0.5);
                    double m = s + jit;
                    double b = basePos[id * 3 + a];
                    pos[id * 3 + a] = b > 0 ? b - m : b + m;
                    any = true;
                }
                for (int a = 0; a < 3; a++) // a vertex that only slides inside its own face plane keeps the exact axis normal
                    if (dir[id * 3 + a] >= 1.0 - 1e-12 && shift[c * 3 + a] <= 0) any = false;
                chipped[id] = any;
            }
        }
    }
}
