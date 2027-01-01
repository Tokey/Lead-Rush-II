using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Value and cell noise of the ground: pure functions, safe to call from worker threads.</summary>
    public static class LandNoise
    {
        public static float Hash(int a, int b, int seed)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
            }
        }

        private static int Floor(float v) { int i = (int)v; return v < i ? i - 1 : i; }

        /// <summary>0..1, one feature per unit.</summary>
        public static float Value(float x, float z, int seed)
        {
            int ix = Floor(x), iz = Floor(z);
            float fx = x - ix, fz = z - iz;
            fx = fx * fx * (3f - 2f * fx); fz = fz * fz * (3f - 2f * fz);
            float a = Hash(ix, iz, seed), b = Hash(ix + 1, iz, seed), c = Hash(ix, iz + 1, seed), d = Hash(ix + 1, iz + 1, seed);
            a += (b - a) * fx; c += (d - c) * fx;
            return a + (c - a) * fz;
        }

        public static float Fbm(float x, float z, int seed) =>
            Value(x, z, seed) * 0.57f + Value(x * 2.13f + 7.3f, z * 2.13f + 1.7f, seed + 1) * 0.29f + Value(x * 4.41f + 3.1f, z * 4.41f + 9.2f, seed + 2) * 0.14f;

        /// <summary>Tiles with the period: for textures. u and v in 0..1.</summary>
        public static float Tile(float u, float v, int period, int seed)
        {
            float x = u * period, z = v * period;
            int ix = Floor(x), iz = Floor(z);
            float fx = x - ix, fz = z - iz;
            fx = fx * fx * (3f - 2f * fx); fz = fz * fz * (3f - 2f * fz);
            int x0 = ((ix % period) + period) % period, z0 = ((iz % period) + period) % period, x1 = (x0 + 1) % period, z1 = (z0 + 1) % period;
            float a = Hash(x0, z0, seed), b = Hash(x1, z0, seed), c = Hash(x0, z1, seed), d = Hash(x1, z1, seed);
            a += (b - a) * fx; c += (d - c) * fx;
            return a + (c - a) * fz;
        }

        /// <summary>Distances to the two nearest cell points (one per unit) and a number of the nearest cell.</summary>
        public static void Cells(float x, float z, int seed, out float f1, out float f2, out float id)
        {
            int ix = Floor(x), iz = Floor(z);
            float a = 9f, b = 9f; id = 0f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int cx = ix + i, cz = iz + j;
                    unchecked
                    {
                        uint h = (uint)(cx * 374761393 + cz * 668265263 + seed * 1442695041);
                        h = (h ^ (h >> 13)) * 1274126177u;
                        h ^= h >> 16;
                        float dx = cx + (h & 1023) / 1023f - x, dz = cz + ((h >> 10) & 1023) / 1023f - z;
                        float d = dx * dx + dz * dz;
                        if (d < a) { b = a; a = d; id = ((h >> 20) & 4095) / 4095f; }
                        else if (d < b) b = d;
                    }
                }
            f1 = Mathf.Sqrt(a); f2 = Mathf.Sqrt(b);
        }

        /// <summary>The smooth step of shaders (Mathf.SmoothStep is another thing: it goes from the first value to the second).</summary>
        public static float Step(float e0, float e1, float v)
        {
            float t = (v - e0) / (e1 - e0);
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return t * t * (3f - 2f * t);
        }
    }
}
