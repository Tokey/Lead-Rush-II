#if UNITY_EDITOR
using System;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B264: the noise the gun surfaces are made of. Everything is a function of a point on the gun in metres, so a
    /// pattern runs over seams of the texture layout without a break. Plain floats, no engine calls: these run on worker threads.
    /// </summary>
    internal static class LR2SurfNoise
    {
        public static uint Hash(int x, int y, int z, uint seed)
        {
            uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)z * 0xcb1ab31fu ^ seed * 0x9e3779b9u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; h ^= h >> 15;
            return h;
        }

        /// <summary>
        /// A vector made one long, whatever its length. Unity's own normalized and Normalize() return zero for anything
        /// shorter than 1e-5, which a cross product or an area-weighted sum of small triangles (square metres) always is.
        /// </summary>
        public static Vector3 Unit(Vector3 v)
        {
            double m = Math.Sqrt((double)v.x * v.x + (double)v.y * v.y + (double)v.z * v.z);
            if (!(m > 1e-30)) return Vector3.zero;
            double f = 1.0 / m;
            return new Vector3((float)(v.x * f), (float)(v.y * f), (float)(v.z * f));
        }

        public static float Hash01(int x, int y, int z, uint seed) => (Hash(x, y, z, seed) >> 8) * (1f / 16777216f);

        private static int Floor(float v) { int i = (int)v; return v < i ? i - 1 : i; }

        private static float Grad(uint h, float x, float y, float z)
        {
            switch (h & 15u)
            {
                case 0: return x + y; case 1: return -x + y; case 2: return x - y; case 3: return -x - y;
                case 4: return x + z; case 5: return -x + z; case 6: return x - z; case 7: return -x - z;
                case 8: return y + z; case 9: return -y + z; case 10: return y - z; case 11: return -y - z;
                case 12: return x + y; case 13: return -x + y; case 14: return -y + z; default: return -y - z;
            }
        }

        /// <summary>Gradient noise, about -1 to 1.</summary>
        public static float Noise(float x, float y, float z, uint seed)
        {
            int ix = Floor(x), iy = Floor(y), iz = Floor(z);
            float fx = x - ix, fy = y - iy, fz = z - iz;
            float u = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
            float v = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
            float w = fz * fz * fz * (fz * (fz * 6f - 15f) + 10f);
            float a = Grad(Hash(ix, iy, iz, seed), fx, fy, fz), b = Grad(Hash(ix + 1, iy, iz, seed), fx - 1f, fy, fz);
            float c = Grad(Hash(ix, iy + 1, iz, seed), fx, fy - 1f, fz), d = Grad(Hash(ix + 1, iy + 1, iz, seed), fx - 1f, fy - 1f, fz);
            float e = Grad(Hash(ix, iy, iz + 1, seed), fx, fy, fz - 1f), f = Grad(Hash(ix + 1, iy, iz + 1, seed), fx - 1f, fy, fz - 1f);
            float g = Grad(Hash(ix, iy + 1, iz + 1, seed), fx, fy - 1f, fz - 1f), h = Grad(Hash(ix + 1, iy + 1, iz + 1, seed), fx - 1f, fy - 1f, fz - 1f);
            float x0 = a + (b - a) * u, x1 = c + (d - c) * u, x2 = e + (f - e) * u, x3 = g + (h - g) * u;
            float y0 = x0 + (x1 - x0) * v, y1 = x2 + (x3 - x2) * v;
            return (y0 + (y1 - y0) * w) * 0.97f;
        }

        /// <summary>Noise at a wavelength in metres. Fades to zero when the wavelength falls under 2.5 texels, so nothing aliases.</summary>
        public static float At(in Vector3 p, float wavelength, float texel, uint seed)
        {
            float fade = Mathf.Clamp01((wavelength / texel - 2.2f) / 1.5f);
            if (fade <= 0f) return 0f;
            float f = 1f / wavelength;
            return Noise(p.x * f, p.y * f, p.z * f, seed) * fade;
        }

        /// <summary>Several octaves from a longest wavelength down, each half as long and half as strong. About -1 to 1.</summary>
        public static float Fbm(in Vector3 p, float wavelength, int octaves, float texel, uint seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += At(p, wavelength, texel, seed + (uint)i * 131u) * amp;
                norm += amp;
                wavelength *= 0.5f; amp *= 0.5f;
            }
            return sum / norm * 1.35f;
        }

        public static float Fbm01(in Vector3 p, float wavelength, int octaves, float texel, uint seed)
            => Mathf.Clamp01(Fbm(p, wavelength, octaves, texel, seed) * 0.5f + 0.5f);

        public static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Nearest scattered point: distance in cells (0 to about 1), a random number of that point, and the point.</summary>
        public static float Cells(in Vector3 p, float cell, uint seed, out float rnd, out Vector3 at)
        {
            float f = 1f / cell;
            float x = p.x * f, y = p.y * f, z = p.z * f;
            int ix = Floor(x), iy = Floor(y), iz = Floor(z);
            float best = 9f; rnd = 0f; at = p;
            for (int k = -1; k <= 1; k++)
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                    {
                        int cx = ix + i, cy = iy + j, cz = iz + k;
                        uint h = Hash(cx, cy, cz, seed);
                        float px = cx + (h & 1023u) * (1f / 1024f), py = cy + ((h >> 10) & 1023u) * (1f / 1024f), pz = cz + ((h >> 20) & 1023u) * (1f / 1024f);
                        float dx = px - x, dy = py - y, dz = pz - z;
                        float d = dx * dx + dy * dy + dz * dz;
                        if (d < best)
                        {
                            best = d;
                            rnd = (Hash(cx, cy, cz, seed ^ 0x5bd1e995u) >> 8) * (1f / 16777216f);
                            at = new Vector3(px * cell, py * cell, pz * cell);
                        }
                    }
            return Mathf.Sqrt(best);
        }

        /// <summary>
        /// Straight scratches. Space is cut into cells; a cell holds a scratch with the given chance: a line through a random
        /// point, mostly along <paramref name="along"/>, lying in the surface. Returns how deep the point sits in the nearest
        /// scratch (0 outside, 1 on its centre line) and a random number of that scratch.
        /// </summary>
        public static float Scratch(in Vector3 p, in Vector3 normal, in Vector3 along, float cell, float width, float least, float chance, float spread, uint seed, out float rnd)
        {
            float f = 1f / cell;
            // the centres lie 0.75 to 1.25 cells after a cell's corner and a scratch reaches 0.48 cells: a point reads the two
            // cells whose centres can lie within one cell of it
            float x = p.x * f - 1f, y = p.y * f - 1f, z = p.z * f - 1f;
            int ix = Floor(x), iy = Floor(y), iz = Floor(z);
            float best = 0f; rnd = 0f;
            for (int k = 0; k <= 1; k++)
                for (int j = 0; j <= 1; j++)
                    for (int i = 0; i <= 1; i++)
                    {
                        int cx = ix + i, cy = iy + j, cz = iz + k;
                        uint h = Hash(cx, cy, cz, seed);
                        if ((h & 0xffffu) * (1f / 65536f) > chance) continue;
                        uint h2 = Hash(cx, cy, cz, seed ^ 0x68bc21ebu), h3 = Hash(cx, cy, cz, seed ^ 0x02e5be93u);
                        // centre in the middle half of the cell, so a scratch of up to one cell stays inside the eight cells read
                        float px = (cx + 0.75f + ((h >> 16) & 255u) * (0.5f / 256f)) * cell;
                        float py = (cy + 0.75f + ((h >> 24) & 255u) * (0.5f / 256f)) * cell;
                        float pz = (cz + 0.75f + (h2 & 255u) * (0.5f / 256f)) * cell;
                        float dx = p.x - px, dy = p.y - py, dz = p.z - pz;
                        // direction: the wanted one plus a random part
                        float rx = ((h2 >> 8) & 255u) * (2f / 255f) - 1f, ry = ((h2 >> 16) & 255u) * (2f / 255f) - 1f, rz = ((h2 >> 24) & 255u) * (2f / 255f) - 1f;
                        float ax = along.x + rx * spread, ay = along.y + ry * spread, az = along.z + rz * spread;
                        // keep the part that lies in the surface
                        float an = ax * normal.x + ay * normal.y + az * normal.z;
                        ax -= normal.x * an; ay -= normal.y * an; az -= normal.z * an;
                        float al = Mathf.Sqrt(ax * ax + ay * ay + az * az);
                        if (al < 1e-4f) continue;
                        ax /= al; ay /= al; az /= al;
                        float t = dx * ax + dy * ay + dz * az;                         // along the scratch
                        float half = cell * (0.12f + 0.36f * (h3 & 255u) * (1f / 255f));  // half length
                        float end = 1f - (t * t) / (half * half);
                        if (end <= 0f) continue;
                        // across: the side vector in the surface
                        float sx = normal.y * az - normal.z * ay, sy = normal.z * ax - normal.x * az, sz = normal.x * ay - normal.y * ax;
                        float s = Mathf.Abs(dx * sx + dy * sy + dz * sz);
                        // a scratch thinner than the texture can show is drawn at the least width, and fainter instead
                        float wHere = width * (0.5f + ((h3 >> 8) & 255u) * (1f / 255f)) * (0.35f + 0.65f * end);
                        float faint = wHere < least ? wHere / least : 1f;
                        if (wHere < least) wHere = least;
                        float v = (1f - s / (0.5f * wHere)) * faint;
                        if (v > best) { best = v; rnd = ((h3 >> 16) & 0xffffu) * (1f / 65536f); }
                    }
            return best;
        }
    }
}
#endif
