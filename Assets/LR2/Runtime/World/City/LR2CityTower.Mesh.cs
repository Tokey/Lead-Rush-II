using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World.City
{
    // Lane D: the shapes of the tower's top, of the edge where it broke, and of what lies in the avenue afterwards.
    internal sealed partial class LR2CityTower
    {
        /// <summary>Half the plan of the top and how high one of its three sections is.</summary>
        internal const float HalfX = 7.6f, HalfZ = 5.9f, Part = 15f, Storey = 3.75f;

        private static float F(System.Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();

        /// <summary>One wall of a tower: piers that run through, spandrels set back between them, windows set back further. <paramref name="missing"/>:
        /// which bay of which storey is torn out. The frame: x along the wall, y up, z out of it; the origin at the middle of its foot.</summary>
        private static void Wall(CityShape s, Vector3 at, Quaternion turn, float wide, int storeys, float storey, System.Random r, System.Func<int, int, bool> missing, float lit, bool panes)
        {
            int bays = Mathf.Max(1, Mathf.RoundToInt(wide / 2.5f));
            float bay = wide / bays, high = storeys * storey;
            Vector3 P(float x, float y, float z) => at + turn * new Vector3(x, y, z);
            void B(CityMat m, float x, float y, float z, float sx, float sy, float sz) => s.Box(m, P(x, y, z), new Vector3(sx, sy, sz), turn);
            for (int b = 0; b <= bays; b++)
            {
                float x = -wide * 0.5f + b * bay;
                for (int f = 0; f < storeys; f++)
                {
                    bool left = b > 0 && missing(b - 1, f), right = b < bays && missing(b, f);
                    if ((b == 0 || left) && (b == bays || right)) continue;
                    B(CityMat.Limestone, x, f * storey + storey * 0.5f, 0.02f, 0.62f, storey, 0.62f);
                }
            }
            for (int f = 0; f < storeys; f++)
                for (int b = 0; b < bays; b++)
                {
                    float x = -wide * 0.5f + (b + 0.5f) * bay, y = f * storey, w = bay - 0.6f;
                    if (missing(b, f))
                    {
                        // what is left of it: a stump of the spandrel, bent mullions
                        if (r.NextDouble() < 0.6) s.Lump(CityMat.Concrete, P(x + F(r, -0.4f, 0.4f), y + 0.3f, -0.2f), new Vector3(w * F(r, 0.3f, 0.9f), 0.7f, 0.3f), turn, r, 0.4f);
                        if (r.NextDouble() < 0.5) s.Bent(CityMat.MetalDark, P(x, y + 0.2f, -0.2f), turn * new Vector3(F(r, -0.3f, 0.3f), 1f, F(r, 0f, 0.5f)).normalized, F(r, 1f, 2.6f), 0.05f, 70f, r);
                        continue;
                    }
                    B(CityMat.BrickDark, x, y + 0.42f, -0.12f, w, 1.55f, 0.30f);
                    B(CityMat.Limestone, x, y + 1.24f, 0.02f, w, 0.12f, 0.52f);
                    float y0 = y + 1.3f, y1 = y + storey - 0.36f;
                    double p = r.NextDouble();
                    if (panes && p > 0.22)
                    {
                        var glass = p < 0.22 + lit ? CityMat.GlassLit : CityMat.Glass;
                        Vector3 o = turn * Vector3.forward;
                        s.Plate(glass, P(x - w * 0.5f, y0, -0.24f), P(x + w * 0.5f, y0, -0.24f), P(x + w * 0.5f, y1, -0.24f), P(x - w * 0.5f, y1, -0.24f), o);
                    }
                    if (p > 0.08)
                    {
                        B(CityMat.MetalDark, x, (y0 + y1) * 0.5f, -0.2f, 0.07f, y1 - y0, 0.09f);
                        B(CityMat.MetalDark, x, y0 + (y1 - y0) * 0.55f, -0.2f, w, 0.06f, 0.08f);
                    }
                }
        }

        private static readonly Quaternion[] s_sides = { Quaternion.identity, Quaternion.Euler(0f, 90f, 0f), Quaternion.Euler(0f, 180f, 0f), Quaternion.Euler(0f, 270f, 0f) };

        /// <summary>One section, its middle at the origin, its axis upright. The torn corner looks south east, to the crossing.</summary>
        private static CityShape Section(int part, System.Random r, bool body)
        {
            var s = new CityShape();
            float foot = -Part * 0.5f;
            void Storeys(float y0, int storeys, float hx, float hz, System.Func<int, int, int, bool> gone, float lit)
            {
                for (int k = 0; k < 4; k++)
                {
                    float half = (k & 1) == 0 ? hz : hx, wide = 2f * ((k & 1) == 0 ? hx : hz);
                    int side = k;
                    Wall(s, new Vector3(0f, y0, 0f) + s_sides[k] * Vector3.forward * half, s_sides[k], wide, storeys, Storey, r, (b, f) => gone(side, b, f), lit, true);
                }
                for (int f = 0; f <= storeys; f++) s.Box(CityMat.Concrete, new Vector3(0f, y0 + f * Storey - 0.14f, 0f), new Vector3(2f * hx - 0.5f, 0.28f, 2f * hz - 0.5f));
                for (int f = 0; f < storeys; f++)
                    foreach (float cx in new[] { -hx + 2.4f, 0f, hx - 2.4f })
                        foreach (float cz in new[] { -hz + 2.2f, hz - 2.2f })
                            s.Beam(CityMat.MetalRust, new Vector3(cx, y0 + f * Storey, cz), new Vector3(cx, y0 + (f + 1) * Storey, cz), 0.35f, 0.4f);
                s.Box(CityMat.Concrete, new Vector3(0f, y0 + storeys * Storey * 0.5f, 0f), new Vector3(hx * 0.62f, storeys * Storey, hz * 0.55f));
            }
            // side 1 looks east (x along the wall runs to -z), side 2 south (x runs to -x)
            if (!body) { }
            else if (part < 2)
            {
                Storeys(foot, 4, HalfX, HalfZ, (side, b, f) =>
                {
                    if (part == 0)
                    {
                        // the wound: the lower storeys at the corner over the crossing
                        int from = side == 1 ? b - 2 : side == 2 ? 2 - b : -9;
                        if (from >= 0 && from >= f - 1) return true;
                    }
                    return r.NextDouble() < (part == 0 ? 0.09 : 0.05);
                }, 0.10f);
            }
            else
            {
                Storeys(foot, 2, HalfX, HalfZ, (side, b, f) => r.NextDouble() < 0.05, 0.12f);
                s.Box(CityMat.Limestone, new Vector3(0f, foot + 2f * Storey + 0.35f, 0f), new Vector3(2f * HalfX + 0.7f, 0.7f, 2f * HalfZ + 0.7f));
                Storeys(foot + 2f * Storey + 0.7f, 2, HalfX - 2.2f, HalfZ - 1.8f, (side, b, f) => r.NextDouble() < 0.06, 0.05f);
                // the crown: fins, a plant room, tanks
                float top = foot + 4f * Storey + 0.7f;
                for (int i = 0; i < 14; i++)
                {
                    float a = i / 14f * Mathf.PI * 2f;
                    s.Box(CityMat.Limestone, new Vector3(Mathf.Cos(a) * (HalfX - 2.6f), top + 0.9f, Mathf.Sin(a) * (HalfZ - 2.1f)), new Vector3(0.45f, F(r, 1.6f, 2.6f), 0.45f));
                }
                s.Box(CityMat.MetalDark, new Vector3(0f, top + 1.5f, 0f), new Vector3(5f, 3f, 4f));
                s.Box(CityMat.MetalRust, new Vector3(0f, top + 3.2f, 0f), new Vector3(5.6f, 0.4f, 4.6f));
            }
            // both ends as it tore: stumps of piers and wall, floors that hang, nothing cut straight
            for (int e = -1; e <= 1; e += 2)
            {
                if (part == 2 && e > 0) break;
                float end = e * Part * 0.5f;
                for (int i = 0; i < 34; i++)
                {
                    float a = i / 34f * 4f, u = (a - Mathf.Floor(a)) * 2f - 1f;
                    int side = (int)a;
                    Vector3 p = side == 0 ? new Vector3(u * HalfX, 0f, HalfZ) : side == 1 ? new Vector3(HalfX, 0f, u * HalfZ) : side == 2 ? new Vector3(u * HalfX, 0f, -HalfZ) : new Vector3(-HalfX, 0f, u * HalfZ);
                    float h = F(r, 0.3f, 2.6f) * F(r, 0.4f, 1f);
                    bool thin = i % 3 == 0;
                    s.Lump(thin ? CityMat.BrickDark : CityMat.Limestone, p + Vector3.up * (end + e * h * 0.45f), (side & 1) == 0 ? new Vector3(thin ? 1.9f : 0.62f, h, thin ? 0.32f : 0.6f) : new Vector3(thin ? 0.32f : 0.6f, h, thin ? 1.9f : 0.62f), Quaternion.Euler(F(r, -7f, 7f), 0f, F(r, -7f, 7f)), r, 0.32f);
                }
                for (int i = 0; i < 9; i++)
                {
                    var tilt = Quaternion.Euler(F(r, -34f, 34f), F(r, 0f, 360f), F(r, -34f, 34f));
                    s.Lump(CityMat.Concrete, new Vector3(F(r, -0.75f, 0.75f) * HalfX, end + e * F(r, 0.1f, 1.1f), F(r, -0.75f, 0.75f) * HalfZ), new Vector3(F(r, 2f, 4.6f), 0.26f, F(r, 1.6f, 3.6f)), tilt, r, 0.25f);
                }
                for (int i = 0; i < 26; i++)
                    s.Lump(CityMat.Rubble, new Vector3(F(r, -0.95f, 0.95f) * HalfX, end + e * F(r, 0.05f, 0.5f), F(r, -0.95f, 0.95f) * HalfZ), Vector3.one * F(r, 0.3f, 1.2f), Quaternion.Euler(F(r, 0f, 360f), F(r, 0f, 360f), 0f), r, 0.5f);
            }
            // steel out of both ends: seen when they come apart
            for (int e = -1; e <= 1; e += 2)
                for (int i = 0; i < 26; i++)
                {
                    if (part == 2 && e > 0) break;
                    float x = F(r, -HalfX + 0.5f, HalfX - 0.5f), z = F(r, -HalfZ + 0.5f, HalfZ - 0.5f);
                    s.Bent(CityMat.MetalRust, new Vector3(x, e * Part * 0.5f - e * 0.3f, z), new Vector3(F(r, -0.3f, 0.3f), e, F(r, -0.3f, 0.3f)).normalized, F(r, 0.8f, 2.4f), F(r, 0.03f, 0.07f), 60f, r, 3);
                }
            return s;
        }

        /// <summary>The mast on the crown: it goes first.</summary>
        private static CityShape Spire(System.Random r)
        {
            var s = new CityShape();
            const float H = 15f;
            for (int k = 0; k < 8; k++)
            {
                float y0 = k / 8f * H, y1 = (k + 1) / 8f * H, w0 = Mathf.Lerp(0.9f, 0.18f, k / 8f), w1 = Mathf.Lerp(0.9f, 0.18f, (k + 1) / 8f);
                Vector3 C(int c, float w, float y) => new Vector3((c == 0 || c == 3 ? -w : w), y, (c < 2 ? -w : w));
                for (int c = 0; c < 4; c++)
                {
                    s.Bar(CityMat.MetalRust, C(c, w0, y0), C(c, w1, y1), 0.10f);
                    s.Bar(CityMat.MetalRust, C(c, w0, y0), C((c + 1) % 4, w1, y1), 0.06f);
                    s.Bar(CityMat.MetalRust, C(c, w1, y1), C((c + 1) % 4, w1, y1), 0.06f);
                }
            }
            s.Bar(CityMat.MetalDark, new Vector3(0f, H, 0f), new Vector3(0f, H + 3f, 0f), 0.09f);
            for (int i = 0; i < 5; i++) s.Box(CityMat.MetalDark, new Vector3(0.7f * (i % 2 == 0 ? 1 : -1), 3f + i * 2f, 0.4f), new Vector3(0.5f, 0.9f, 0.25f));
            return s;
        }

        /// <summary>What stays standing at 105 m: broken piers, a slab with holes, steel that was pulled out.</summary>
        private static CityShape Stump(System.Random r)
        {
            var s = new CityShape();
            for (int i = 0; i < 40; i++)
            {
                float a = i / 40f * Mathf.PI * 2f, x = Mathf.Clamp(Mathf.Cos(a) * 1.4f, -1f, 1f) * (HalfX - 0.05f), z = Mathf.Clamp(Mathf.Sin(a) * 1.4f, -1f, 1f) * (HalfZ - 0.05f);
                // the far side tore high up, the side over which it went is crushed
                float far = Mathf.Clamp01(0.5f - 0.5f * (x / HalfX * 0.8f - z / HalfZ * 0.6f)), h = Mathf.Lerp(0.5f, 6.5f, far * far) * F(r, 0.4f, 1.1f);
                s.Lump(CityMat.Limestone, new Vector3(x, h * 0.5f, z), new Vector3(0.6f, h, 0.6f), Quaternion.identity, r, 0.25f);
                if (r.NextDouble() < 0.6) s.Lump(CityMat.BrickDark, new Vector3(x * 0.97f, h * 0.3f, z * 0.97f), new Vector3(2f, h * 0.55f, 0.35f), Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f) * Quaternion.Euler(0f, 90f, 0f), r, 0.35f);
            }
            s.Lump(CityMat.Concrete, new Vector3(-1.6f, 3.6f, 0.8f), new Vector3(10f, 0.28f, 8.5f), Quaternion.Euler(-4f, 0f, -6f), r, 0.3f);
            s.Lump(CityMat.Concrete, new Vector3(0f, 2f, 0f), new Vector3(4.6f, 5f, 3.2f), Quaternion.identity, r, 0.3f);
            for (int i = 0; i < 60; i++) s.Bent(CityMat.MetalRust, new Vector3(F(r, -HalfX, HalfX) * 0.95f, F(r, 0.2f, 3f), F(r, -HalfZ, HalfZ) * 0.95f), new Vector3(F(r, -0.2f, 0.6f), 1f, F(r, -0.5f, 0.2f)).normalized, F(r, 1f, 3.6f), F(r, 0.03f, 0.10f), 80f, r);
            for (int i = 0; i < 90; i++) s.Lump(CityMat.Rubble, new Vector3(F(r, -HalfX, HalfX), F(r, 0f, 0.7f), F(r, -HalfZ, HalfZ)), Vector3.one * F(r, 0.2f, 1.1f), Quaternion.Euler(F(r, 0, 360), F(r, 0, 360), 0f), r, 0.5f);
            return s;
        }

        // ------------------------------------------------------------------------------------------------ what lies there

        internal struct Hard { public Vector3 at, size; public Quaternion turn; }

        private static bool Under(Vector3 foot, Quaternion q, float wide, float tall)
        {
            for (int i = 0; i <= 6; i++)
                for (int k = 0; k <= 8; k++)
                {
                    Vector3 p = foot + q * new Vector3((i / 6f - 0.5f) * wide, k / 8f * tall, 0f);
                    if (p.y > 3.7f && p.z > 0.1f && p.z < 3.4f) return true;
                }
            return false;
        }

        /// <summary>A heap of <paramref name="f"/>'s size: the ground up storeys, slabs that slid over each other, whole pieces of the front that stick
        /// out of it, bent steel. <paramref name="hard"/> gets the boxes that stop feet and rounds; nothing of them leaves the footprint.</summary>
        private static CityShape Heap(CityPlan.Footprint f, float high, System.Random r, List<Hard> hard)
        {
            var s = new CityShape();
            const float Step = 0.5f;
            float w = f.x1 - f.x0, d = f.z1 - f.z0;
            int nx = Mathf.RoundToInt(w / Step), nz = Mathf.RoundToInt(d / Step);
            var h = new float[(nx + 1) * (nz + 1)];
            float ox = F(r, 0f, 50f), oz = F(r, 0f, 50f);
            float Height(float x, float z)
            {
                // its edge is torn, 0.2 to 1.6 m inside the footprint; steep, so that nobody walks up
                float n = Mathf.PerlinNoise(x * 0.45f + ox, z * 0.45f + oz), edge = Mathf.Min(Mathf.Min(x - f.x0, f.x1 - x), Mathf.Min(z - f.z0, f.z1 - z)) - 0.25f - 1.2f * n;
                float up = Mathf.SmoothStep(0f, 1f, edge / 1.3f);
                float body = 0.62f + 0.55f * Mathf.PerlinNoise(x * 0.22f + oz, z * 0.22f + ox) + 0.22f * Mathf.PerlinNoise(x * 1.1f, z * 1.1f + oz) - 0.1f;
                return up * high * body;
            }
            for (int z = 0; z <= nz; z++) for (int x = 0; x <= nx; x++) h[z * (nx + 1) + x] = Height(f.x0 + x * Step, f.z0 + z * Step) - 0.02f;
            s.Field(CityMat.Rubble, new Vector3(f.x0, 0f, f.z0), Step, nx, nz, h);

            // the boxes under it: columns of about 1.8 m, as high as the heap is over them
            int cx = Mathf.Max(2, Mathf.RoundToInt(w / 1.8f)), cz = Mathf.Max(2, Mathf.RoundToInt(d / 1.8f));
            for (int z = 0; z < cz; z++)
                for (int x = 0; x < cx; x++)
                {
                    float px = f.x0 + (x + 0.5f) * w / cx, pz = f.z0 + (z + 0.5f) * d / cz, low = 99f, sum = 0f;
                    for (int k = 0; k < 9; k++) { float q = Height(px + (k % 3 - 1) * 0.6f, pz + (k / 3 - 1) * 0.6f); low = Mathf.Min(low, q); sum += q / 9f; }
                    float up = Mathf.Lerp(low, sum, 0.7f);
                    if (up < 0.45f) continue;
                    up = Mathf.Max(up, 1.25f);
                    hard.Add(new Hard { at = new Vector3(px, up * 0.5f, pz), size = new Vector3(w / cx, up, d / cz), turn = Quaternion.identity });
                }

            Vector3 In(float inset) => new Vector3(F(r, f.x0 + inset, f.x1 - inset), 0f, F(r, f.z0 + inset, f.z1 - inset));
            // storeys that slid over each other
            for (int i = 0; i < 9; i++)
            {
                Vector3 p = In(3.2f), size = new Vector3(F(r, 3.5f, 6.5f), 0.28f, F(r, 2.6f, 4.6f));
                p.y = Mathf.Min(Height(p.x, p.z), high) * F(r, 0.75f, 1.05f) + 0.15f;
                var q = Quaternion.Euler(F(r, -16f, 16f), F(r, 0f, 360f), F(r, -20f, 20f));
                s.Lump(CityMat.Concrete, p, size, q, r, 0.16f);
                for (int k = 0; k < 7; k++) s.Bent(CityMat.MetalRust, p + q * new Vector3(size.x * 0.46f * (k % 2 == 0 ? 1 : -1), 0f, F(r, -0.45f, 0.45f) * size.z), q * new Vector3(k % 2 == 0 ? 1 : -1, F(r, -0.4f, 0.4f), F(r, -0.3f, 0.3f)).normalized, F(r, 0.5f, 1.5f), 0.028f, 90f, r);
            }
            // pieces of the front, as one knows it from above: two or three storeys, windows empty
            for (int i = 0; i < 6; i++)
            {
                int bays = 2 + r.Next(2), storeys = 1 + r.Next(2) + (i < 2 ? 1 : 0);
                float wide = bays * 2.5f, tall = storeys * Storey;
                float yaw = F(r, 0f, 360f), lean = i < 2 ? F(r, 32f, 52f) : F(r, 60f, 82f);
                var q = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(lean, 0f, 0f);
                // so far inside that both ends stay over the footprint
                float reach = Mathf.Max(wide * 0.55f, tall * 0.62f);
                Vector3 p = new Vector3(Mathf.Lerp(f.x0 + reach, f.x1 - reach, (i % 3) / 2f), 0f, Mathf.Lerp(f.z0 + reach, f.z1 - reach, F(r, 0f, 1f)));
                if (f.x1 - f.x0 < 2f * reach) p.x = (f.x0 + f.x1) * 0.5f;
                if (f.z1 - f.z0 < 2f * reach) p.z = (f.z0 + f.z1) * 0.5f;
                p.y = Height(p.x, p.z) * 0.85f;
                Vector3 foot = p - q * new Vector3(0f, tall * 0.5f, 0f);
                if (foot.y < -0.8f) foot.y = -0.8f;
                // the piece of frame that bridges the deck runs over the crossing: nothing stands up through it
                for (int again = 0; f.name == "A3" && again < 24 && Under(foot, q, wide, tall); again++)
                {
                    q = Quaternion.Euler(0f, F(r, 0f, 360f), 0f) * Quaternion.Euler(Mathf.Min(86f, lean + 2.5f * again), 0f, 0f);
                    foot = p - q * new Vector3(0f, tall * 0.5f, 0f);
                    if (foot.y < -0.8f) foot.y = -0.8f;
                }
                Wall(s, foot, q, wide, storeys, Storey, r, (b, y) => r.NextDouble() < 0.14, 0f, false);
                Vector3 mid = foot + q * new Vector3(0f, tall * 0.5f, 0f);
                hard.Add(new Hard { at = mid, size = new Vector3(wide, tall, 0.5f), turn = q });
            }
            // the frame
            for (int i = 0; i < 16; i++)
            {
                Vector3 p = In(2.6f);
                p.y = Height(p.x, p.z) * F(r, 0.5f, 1f);
                Vector3 way = Quaternion.Euler(0f, F(r, 0f, 360f), 0f) * new Vector3(0f, F(r, 0.05f, 1f), 1f).normalized;
                float l = F(r, 2.5f, 6f);
                Vector3 to = p + way * l;
                to.x = Mathf.Clamp(to.x, f.x0 + 0.3f, f.x1 - 0.3f); to.z = Mathf.Clamp(to.z, f.z0 + 0.3f, f.z1 - 0.3f);
                s.Beam(CityMat.MetalRust, p - way * 0.8f, to, F(r, 0.22f, 0.34f), F(r, 0.28f, 0.45f), F(r, 0f, 90f));
            }
            for (int i = 0; i < 70; i++)
            {
                Vector3 p = In(0.9f);
                p.y = Height(p.x, p.z);
                s.Bent(CityMat.MetalRust, p, new Vector3(F(r, -1f, 1f), F(r, 0.3f, 1.4f), F(r, -1f, 1f)).normalized, F(r, 0.6f, 2.2f), F(r, 0.02f, 0.035f), 110f, r);
            }
            // lumps on it, and what rolled off: too low to stop anybody
            for (int i = 0; i < 420; i++)
            {
                Vector3 p = In(0.5f);
                float size = 0.16f + 1.05f * Mathf.Pow((float)r.NextDouble(), 3f);
                p.y = Height(p.x, p.z) + size * 0.12f;
                if (p.y < 0.25f) size = Mathf.Min(size, 0.34f);
                var m = i % 9 == 0 ? CityMat.BrickDark : i % 5 == 0 ? CityMat.Limestone : i % 11 == 0 ? CityMat.Concrete : CityMat.Rubble;
                s.Lump(m, p, new Vector3(size, size * F(r, 0.4f, 0.9f), size * F(r, 0.6f, 1.3f)), Quaternion.Euler(F(r, 0f, 360f), F(r, 0f, 360f), F(r, 0f, 360f)), r, 0.45f);
            }
            for (int i = 0; i < 330; i++)
            {
                bool alongX = r.NextDouble() < w / (w + d);
                float off = Mathf.Pow((float)r.NextDouble(), 2f) * 4.2f, side = r.NextDouble() < 0.5 ? -1f : 1f;
                Vector3 p = alongX ? new Vector3(F(r, f.x0, f.x1), 0f, side < 0 ? f.z0 - off + 0.8f : f.z1 + off - 0.8f) : new Vector3(side < 0 ? f.x0 - off + 0.8f : f.x1 + off - 0.8f, 0f, F(r, f.z0, f.z1));
                float size = Mathf.Lerp(0.30f, 0.05f, Mathf.Clamp01(off / 3.5f)) * F(r, 0.4f, 1.1f);
                p.y = CityPlan.GroundY(p.x, p.z) + size * 0.2f;
                s.Lump(i % 7 == 0 ? CityMat.Limestone : CityMat.Rubble, p, new Vector3(size, size * 0.6f, size * 1.1f), Quaternion.Euler(F(r, -20f, 20f), F(r, 0f, 360f), F(r, -20f, 20f)), r, 0.45f);
            }
            return s;
        }

        // the ways the wreck opens: a storey that leans from the street to the west deck, and a piece of the frame over the gap of the deck
        internal static readonly Vector3 RampFoot = new Vector3(-16.3f, 0.10f, 10.5f), RampHead = new Vector3(-16.3f, 5.06f, 2.6f);
        internal static readonly Vector3[] Span = { new Vector3(-15.9f, 5.12f, 1.65f), new Vector3(-5f, 4.72f, 1.8f), new Vector3(4.6f, 4.9f, 1.7f), new Vector3(15.9f, 5.12f, 1.65f) };
        internal const float RampWide = 1.7f, SpanWide = 1.9f;
        /// <summary>Where the storey comes down that becomes the ramp: marked and cleared like the others.</summary>
        internal static readonly CityPlan.Footprint RampPlace = new CityPlan.Footprint("A4", -17.3f, 3.2f, -15.3f, 10.8f);

        private static void Along(Vector3 a, Vector3 b, float wide, float thick, List<Hard> hard)
        {
            var q = Quaternion.LookRotation(b - a, Vector3.up);
            hard.Add(new Hard { at = (a + b) * 0.5f - q * Vector3.up * (thick * 0.5f), size = new Vector3(wide, thick, Vector3.Distance(a, b) + 0.06f), turn = q });
        }

        private static CityShape Ramp(System.Random r, List<Hard> hard)
        {
            var s = new CityShape();
            Along(RampFoot, RampHead, RampWide, 0.3f, hard);
            var h = hard[hard.Count - 1];
            s.Lump(CityMat.Concrete, h.at, new Vector3(RampWide + 0.35f, 0.29f, h.size.z + 0.2f), h.turn, r, 0.05f);
            foreach (float x in new[] { -0.62f, 0.62f }) s.Beam(CityMat.MetalRust, h.at + h.turn * new Vector3(x, -0.33f, -h.size.z * 0.5f), h.at + h.turn * new Vector3(x, -0.33f, h.size.z * 0.52f), 0.2f, 0.36f);
            for (int i = 0; i < 34; i++)
                s.Bent(CityMat.MetalRust, h.at + h.turn * new Vector3((RampWide + 0.3f) * 0.5f * (i % 2 == 0 ? 1 : -1), 0f, F(r, -0.48f, 0.48f) * h.size.z), h.turn * new Vector3(i % 2 == 0 ? 1 : -1, F(r, -0.5f, 0.1f), F(r, -0.4f, 0.4f)).normalized, F(r, 0.3f, 1.0f), 0.025f, 80f, r);
            for (int i = 0; i < 60; i++)
            {
                float size = F(r, 0.05f, 0.2f);
                s.Lump(CityMat.Rubble, h.at + h.turn * new Vector3(F(r, -0.5f, 0.5f) * RampWide, 0.15f, F(r, -0.5f, 0.5f) * h.size.z), Vector3.one * size, Quaternion.Euler(F(r, 0f, 360f), F(r, 0f, 360f), 0f), r, 0.4f);
            }
            for (int i = 0; i < 26; i++) s.Lump(CityMat.Rubble, RampFoot + new Vector3(F(r, -1.6f, 1.6f), 0.08f, F(r, -0.4f, 1.3f)), Vector3.one * F(r, 0.1f, 0.3f), Quaternion.Euler(F(r, 0f, 360f), F(r, 0f, 360f), 0f), r, 0.4f);
            return s;
        }

        private static CityShape Girder(System.Random r, List<Hard> hard)
        {
            var s = new CityShape();
            for (int i = 0; i + 1 < Span.Length; i++)
            {
                Along(Span[i], Span[i + 1], SpanWide, 0.24f, hard);
                var h = hard[hard.Count - 1];
                s.Box(CityMat.Concrete, h.at + h.turn * new Vector3(0f, 0.02f, 0f), new Vector3(SpanWide + 0.1f, 0.2f, h.size.z), h.turn);
                foreach (float x in new[] { -0.8f, 0.8f }) s.Beam(CityMat.MetalRust, h.at + h.turn * new Vector3(x, -0.42f, -h.size.z * 0.5f), h.at + h.turn * new Vector3(x, -0.42f, h.size.z * 0.5f), 0.32f, 0.62f);
                int n = Mathf.RoundToInt(h.size.z / 1.9f);
                for (int k = 0; k <= n; k++) s.Beam(CityMat.MetalRust, h.at + h.turn * new Vector3(-0.8f, -0.35f, (k / (float)n - 0.5f) * h.size.z), h.at + h.turn * new Vector3(0.8f, -0.35f, (k / (float)n - 0.5f) * h.size.z), 0.12f, 0.24f);
                for (int k = 0; k < 26; k++)
                    s.Bent(CityMat.MetalRust, h.at + h.turn * new Vector3((SpanWide + 0.1f) * 0.5f * (k % 2 == 0 ? 1 : -1), 0f, F(r, -0.49f, 0.49f) * h.size.z), h.turn * new Vector3(k % 2 == 0 ? 1 : -1, F(r, -0.7f, 0.3f), F(r, -0.5f, 0.5f)).normalized, F(r, 0.2f, 0.9f), 0.025f, 90f, r);
                for (int k = 0; k < 24; k++) s.Lump(CityMat.Rubble, h.at + h.turn * new Vector3(F(r, -0.5f, 0.5f) * SpanWide, 0.14f, F(r, -0.5f, 0.5f) * h.size.z), Vector3.one * F(r, 0.05f, 0.18f), Quaternion.Euler(F(r, 0f, 360f), F(r, 0f, 360f), 0f), r, 0.4f);
            }
            return s;
        }
    }
}
