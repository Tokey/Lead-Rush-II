using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>An unmarked twin engine cargo plane that came down on the strip and broke behind the wing. Nose toward its +z, loading
    /// ramp at the tail; one walks in at the ramp or through the break. Everything is in the plane's own space.</summary>
    internal sealed partial class Ruin
    {
        private const float FloorTop = 0.3f, HullY = 1.6f, HullW = 1.72f, HullH = 1.66f;
        private Vector3 _planeAt;
        private Quaternion _planeQ;

        public void Plane()
        {
            Rng = C.Rng("plane");
            _planeAt = new Vector3(24f, JunglePlan.AirstripY + 0.04f, 2f);
            _planeQ = Quaternion.Euler(0.6f, -24f, 2.2f);
            K.Space(_planeAt, _planeQ);

            PlaneColliders();
            Hull(0.9f, 5.6f, 0f, true, false);
            Hull(-5.6f, -1.0f, 0f, false, true);
            Nose();
            Tail();
            Floor();
            Inside();
            Wings();
            Gear();
            Cargo();
            K.World();
            Engine();
            Strewn();
        }

        private Vector3 PW(float x, float y, float z) => _planeAt + _planeQ * new Vector3(x, y, z);

        private void PSolid(string name, Vector3 local, Vector3 size, Quaternion q, SurfaceType s = SurfaceType.Metal) =>
            Solid(name, PW(local.x, local.y, local.z), size, _planeQ * q, s);

        private void PlaneColliders()
        {
            PSolid("Plane_Floor", new Vector3(0f, FloorTop - 0.15f, 0f), new Vector3(3.2f, 0.3f, 11.4f), Quaternion.identity);
            foreach (float s in new[] { -1f, 1f })
            {
                // sides and the curve of the roof; a gap at the break, and a doorway behind on the left
                void Side(float z0, float z1)
                {
                    float m = (z0 + z1) * 0.5f, l = z1 - z0;
                    PSolid("Plane_Side", new Vector3(s * 1.67f, 1.3f, m), new Vector3(0.14f, 2.0f, l), Quaternion.identity);
                    PSolid("Plane_Curve", new Vector3(s * 1.3f, 2.74f, m), new Vector3(0.14f, 1.14f, l), Quaternion.Euler(0f, 0f, s * 43f));
                }
                Side(0.9f, 5.6f);
                if (s < 0f) { Side(-5.6f, -3.3f); Side(-2.0f, -1.0f); }
                else Side(-5.6f, -1.0f);
            }
            PSolid("Plane_Roof", new Vector3(0f, 3.18f, 3.25f), new Vector3(1.95f, 0.14f, 4.7f), Quaternion.identity);
            PSolid("Plane_Roof", new Vector3(0f, 3.18f, -3.3f), new Vector3(1.95f, 0.14f, 4.6f), Quaternion.identity);
            // loading ramp down to the strip, and plates laid at the break and the door
            Vector3 a = new Vector3(0f, -0.04f, -7.8f), b = new Vector3(0f, FloorTop, -5.65f);
            PSolid("Plane_Ramp", (a + b) * 0.5f + Vector3.down * 0.07f, new Vector3(2.6f, 0.14f, (b - a).magnitude), Quaternion.LookRotation((b - a).normalized));
            foreach (var (x, z, w) in new[] { (-2.05f, -0.05f, 1.6f), (2.05f, -0.05f, 1.6f), (-2.05f, -2.65f, 1.2f) })
            {
                Vector3 inner = new Vector3(Mathf.Sign(x) * 1.55f, FloorTop - 0.01f, z), outer = new Vector3(Mathf.Sign(x) * 2.6f, -0.08f, z);
                Vector3 d = inner - outer;
                PSolid("Plane_Step", (inner + outer) * 0.5f + Vector3.down * 0.05f, new Vector3(w, 0.1f, d.magnitude), Quaternion.LookRotation(d.normalized));
                K.Use(RM.Alloy);
                K.Beam(outer, inner, w, 0.07f);
                K.Use(RM.Iron, true);
                for (float u = 0.12f; u < 1f; u += 0.16f) K.Beam(Vector3.Lerp(outer, inner, u) + new Vector3(0f, 0.045f, -w * 0.45f), Vector3.Lerp(outer, inner, u) + new Vector3(0f, 0.045f, w * 0.45f), 0.035f, 0.02f);
            }
        }

        // point of the skin: angle round (0 right, 90 degrees up) and station, inset from the outside
        private static Vector3 Skin(float ang, float z, float inset, float wide = HullW, float high = HullH, float cy = HullY)
        {
            float c = Mathf.Cos(ang), s = Mathf.Sin(ang);
            return new Vector3(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.77f) * (wide - inset), cy + Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.77f) * (high - inset), z);
        }

        private static float Jag(float ang, float seed) =>
            (Mathf.PerlinNoise(ang * 4.5f + seed, seed * 3f) - 0.5f) * 0.9f + (Mathf.PerlinNoise(ang * 13f, seed) - 0.5f) * 0.35f;

        private void Hull(float z0, float z1, float droop, bool tornBack, bool tornFront)
        {
            const int Na = 44;
            int nz = Mathf.RoundToInt((z1 - z0) / 0.3f);
            float Z(float ang, float v)
            {
                float z = Mathf.Lerp(z0, z1, v);
                if (tornBack) z += Jag(ang, 2.3f) * Mathf.Clamp01(1f - v * 5f);
                if (tornFront) z += Jag(ang, 7.1f) * Mathf.Clamp01(1f - (1f - v) * 5f);
                return z;
            }
            bool Hole(int i, int j)
            {
                float ang = (i + 0.5f) / Na * Mathf.PI * 2f - Mathf.PI * 0.5f, z = Mathf.Lerp(z0, z1, (j + 0.5f) / nz), c = Mathf.Cos(ang), h = Skin(ang, z, 0f).y;
                if (h < 0.05f) return true;
                // small windows
                if (Mathf.Abs(c) > 0.9f && h > 1.65f && h < 2.1f && Mathf.Repeat(z + 0.3f, 1.2f) < 0.34f) return true;
                // the side door on the left
                if (c < -0.4f && h < 2.35f && z > -3.3f && z < -2.0f) return true;
                // shell holes
                if (Mathf.PerlinNoise(i * 0.37f + z0, j * 0.41f) > 0.76f && h > 1.2f) return true;
                return false;
            }
            K.Use(RM.Olive);
            K.Sheet((u, v) => { float ang = u * Mathf.PI * 2f - Mathf.PI * 0.5f; return Skin(ang, Z(ang, v), 0f); }, Na, nz, 0.045f, Hole);
            // panel joints and rivet rows
            K.Use(RM.Iron, true);
            for (float z = z0 + 0.55f; z < z1 - 0.3f; z += 0.9f)
            {
                for (int i = 2; i < 58; i++)
                {
                    float ang = i / 60f * Mathf.PI * 2f - Mathf.PI * 0.5f;
                    if (Skin(ang, z, 0f).y < 0.15f) continue;
                    Vector3 p = Skin(ang, z, -0.022f), n = (p - new Vector3(0f, HullY, z)).normalized;
                    K.Rivet(p, n, 0.016f);
                }
            }
            foreach (float a in new[] { -0.3f, 0.42f, 1.25f, 1.89f, 2.72f, 3.44f })
                K.Rod(Skin(a, z0 + 0.35f, -0.026f), Skin(a, z1 - 0.35f, -0.026f), 0.008f, 4, false);
            // frames and stringers seen inside and at the torn ends
            for (float z = z0 + 0.12f; z <= z1; z += 0.9f)
            {
                var ring = new Vector3[37];
                for (int i = 0; i < ring.Length; i++) ring[i] = Skin(Mathf.Lerp(-0.62f, Mathf.PI + 0.62f, i / 36f), z, 0.085f);
                if (z > -3.3f && z < -2.0f)
                {
                    var half = new Vector3[25];
                    System.Array.Copy(ring, 0, half, 0, 25);
                    ring = half;
                }
                K.Use(RM.Alloy);
                K.Tube(ring, 0.042f, 0.042f, 4);
            }
            K.Use(RM.Alloy, true);
            for (int i = 0; i <= 10; i++)
            {
                float a = Mathf.Lerp(0.05f, Mathf.PI - 0.05f, i / 10f);
                float e0 = tornBack ? F(-0.55f, 0.15f) : 0f, e1 = tornFront ? F(-0.15f, 0.55f) : 0f;
                K.Rod(Skin(a, z0 + e0, 0.05f), Skin(a, z1 + e1, 0.05f), 0.018f, 4);
            }
            // torn petals and trailing wiring at the broken end
            float end = tornBack ? z0 : z1, outDir = tornBack ? -1f : 1f;
            for (int k = 0; k < 5; k++)
            {
                float a = F(-0.2f, Mathf.PI + 0.2f), aw = F(0.1f, 0.22f), len = F(0.25f, 0.75f), bend = F(0.1f, 0.55f);
                float zz = end + Jag(a, tornBack ? 2.3f : 7.1f);
                K.Use(Chance(0.5f) ? RM.Olive : RM.Alloy);
                K.Sheet((u, v) =>
                {
                    float ang = a + (u - 0.5f) * aw * 1.5f * (1f - v * (0.25f + 0.3f * Mathf.PerlinNoise(u * 5f, a * 3f)));
                    Vector3 p = Skin(ang, zz + outDir * len * v * (0.6f + 0.8f * Mathf.PerlinNoise(u * 7f + a, 0.3f)), 0f);
                    Vector3 n = (p - new Vector3(0f, HullY, p.z)).normalized;
                    return p + n * (bend * v * v);
                }, 3, 4, 0.02f);
            }
            K.Use(RM.Black, true);
            for (int k = 0; k < 7; k++)
            {
                float a = F(0.2f, Mathf.PI - 0.2f);
                Vector3 p = Skin(a, end, 0.1f);
                K.Cable(p, p + new Vector3(F(-0.3f, 0.3f), -F(0.4f, 1.3f), outDir * F(0.2f, 0.6f)), F(0.05f, 0.25f), F(0.008f, 0.018f), 6);
            }
        }

        private void Nose()
        {
            float W(float v) => HullW * Mathf.Pow(Mathf.Max(0.02f, 1f - v * v), 0.55f);
            float H(float v) => HullH * Mathf.Pow(Mathf.Max(0.02f, 1f - v * v), 0.5f);
            Vector3 P(float ang, float v) => Skin(ang, 5.6f + v * 3.9f, 0f, W(v) * (1f - 0.28f * v), H(v) * (1f - 0.12f * v), HullY - 0.5f * v * v);
            const int Na = 36, Nz = 14;
            K.Use(RM.Olive);
            // the glass is gone: a band of openings above, between the posts
            K.Sheet((u, v) => P(u * Mathf.PI * 2f - Mathf.PI * 0.5f, v), Na, Nz, 0.05f, (i, j) =>
            {
                float ang = (i + 0.5f) / Na * Mathf.PI * 2f - Mathf.PI * 0.5f;
                Vector3 p = P(ang, (j + 0.5f) / Nz);
                if (p.y < 0.05f) return true;
                return j >= 5 && j <= 8 && Mathf.Sin(ang) > 0.28f && i % 4 != 0;
            });
            K.Use(RM.Black);
            foreach (float v in new[] { 5f / Nz, 9f / Nz })
            {
                var frame = new Vector3[19];
                for (int i = 0; i < frame.Length; i++) frame[i] = P(Mathf.Lerp(0.3f, Mathf.PI - 0.3f, i / 18f), v) + Vector3.up * 0.015f;
                K.Tube(frame, 0.04f, 0.04f, 5);
            }
            K.Use(RM.Black);
            K.Sheet((u, v) => P(u * Mathf.PI * 2f - Mathf.PI * 0.5f, 0.86f + v * 0.14f) * 1.002f, 20, 3, 0.02f);
            PSolid("Plane_Nose", new Vector3(0f, 1.45f, 6.5f), new Vector3(3.2f, 2.9f, 1.8f), Quaternion.identity);
            PSolid("Plane_Nose", new Vector3(0f, 1.15f, 8.35f), new Vector3(1.6f, 1.7f, 1.9f), Quaternion.identity);
            // bulkhead with a doorway, two seats and the panel
            K.Use(RM.Olive);
            foreach (float s in new[] { -1f, 1f }) Block(new Vector3(s * 1.05f, 1.55f, 5.62f), new Vector3(1.0f, 2.5f, 0.07f), Quaternion.identity, 0.02f, 0.3f);
            Block(new Vector3(0f, 2.75f, 5.62f), new Vector3(1.15f, 0.45f, 0.07f), Quaternion.identity, 0.02f, 0.3f);
            PSolid("Plane_Bulkhead", new Vector3(0f, 1.6f, 5.66f), new Vector3(3.2f, 2.9f, 0.1f), Quaternion.identity);
            K.Use(RM.Iron);
            foreach (float s in new[] { -0.55f, 0.55f })
            {
                Block(new Vector3(s, 1.05f, 6.3f), new Vector3(0.55f, 0.12f, 0.55f), Quaternion.identity, 0.04f, 0f);
                Block(new Vector3(s, 1.55f, 6.02f), new Vector3(0.55f, 0.95f, 0.12f), Quaternion.Euler(-10f, 0f, 0f), 0.05f, 0f);
            }
            Block(new Vector3(0f, 1.45f, 7.0f), new Vector3(2.0f, 0.55f, 0.16f), Quaternion.Euler(24f, 0f, 0f), 0.04f, 0f);
            K.Use(RM.Black, true);
            for (int i = 0; i < 14; i++) Disc(new Vector3(-0.8f + (i % 7) * 0.27f, 1.38f + (i / 7) * 0.2f, 6.9f + (i / 7) * 0.08f), Vector3.right, Vector3.up, Vector3.back, 0.065f, 0.02f);
        }

        private void Tail()
        {
            // the tail cone rises over the ramp: only its upper half and sides remain
            const int Na = 32, Nz = 14;
            Vector3 P(float ang, float v)
            {
                float z = -5.6f - v * 4.6f;
                return Skin(ang, z, 0f, Mathf.Lerp(HullW, 0.3f, v), Mathf.Lerp(HullH, 0.36f, v), Mathf.Lerp(HullY, 3.25f, v * (2f - v) * 0.5f + v * 0.5f));
            }
            K.Use(RM.Olive);
            K.Sheet((u, v) => P(Mathf.Lerp(-0.45f, Mathf.PI + 0.45f, u), v), Na, Nz, 0.045f, (i, j) => j < 5 && (i < 3 || i > Na - 4));
            K.Use(RM.Alloy);
            for (int k = 0; k < 5; k++)
            {
                var ring = new Vector3[25];
                for (int i = 0; i < ring.Length; i++)
                {
                    Vector3 p = P(Mathf.Lerp(-0.4f, Mathf.PI + 0.4f, i / 24f), k / 5f);
                    ring[i] = p - new Vector3(p.x, p.y - HullY - k * 0.2f, 0f).normalized * 0.09f;
                }
                K.Tube(ring, 0.04f, 0.04f, 4);
            }
            // fin and tailplanes
            Wing(new Vector3(0f, 3.4f, -8.4f), Vector3.up, 3.1f, 2.5f, 1.0f, -1.5f, 0.2f, RM.Olive, true);
            Wing(new Vector3(-0.3f, 3.25f, -9.0f), new Vector3(-1f, -0.04f, 0f).normalized, 4.2f, 1.7f, 0.75f, -0.8f, 0.16f, RM.Olive, false);
            Wing(new Vector3(0.3f, 3.25f, -9.0f), new Vector3(1f, 0.1f, 0f).normalized, 2.3f, 1.7f, 1.2f, -0.45f, 0.16f, RM.Olive, true);
            PSolid("Plane_Fin", new Vector3(0f, 4.9f, -9.2f), new Vector3(0.2f, 2.9f, 1.8f), Quaternion.identity);
            foreach (float s in new[] { -1f, 1f })
                PSolid("Plane_Tail", new Vector3(s * (s < 0f ? 2.4f : 1.5f), 3.25f, -9.3f), new Vector3(s < 0f ? 4.0f : 2.2f, 0.2f, 1.3f), Quaternion.identity);
            PSolid("Plane_Cone", new Vector3(0f, 3.15f, -7.6f), new Vector3(1.8f, 0.5f, 3.6f), Quaternion.Euler(9f, 0f, 0f));
            // the ramp: ribbed floor plates between two lips
            Vector3 a = new Vector3(0f, -0.04f, -7.8f), b = new Vector3(0f, FloorTop, -5.65f);
            var q = Quaternion.LookRotation((b - a).normalized);
            K.Use(RM.Alloy);
            K.Box((a + b) * 0.5f - q * Vector3.up * 0.04f, new Vector3(2.6f, 0.08f, (b - a).magnitude), q);
            K.Use(RM.Iron, true);
            for (float u = 0.08f; u < 1f; u += 0.11f) K.Box(Vector3.Lerp(a, b, u) + q * Vector3.up * 0.012f, new Vector3(2.45f, 0.025f, 0.05f), q);
            foreach (float s in new[] { -1.32f, 1.32f })
            {
                K.Beam(a + Vector3.right * s, b + Vector3.right * s, 0.07f, 0.1f);
                K.Rod(new Vector3(s, FloorTop + 0.1f, -5.7f), new Vector3(s * 1.04f, 2.3f, -5.55f), 0.05f, 8);
            }
        }

        // a tapered blade from the root along dir; chord lies along z, sweep shifts the tip
        private void Wing(Vector3 root, Vector3 dir, float span, float chord0, float chord1, float sweep, float thick, RM m, bool torn)
        {
            Vector3 up = Vector3.Cross(Vector3.forward, dir).normalized;
            if (up.y < -0.1f) up = -up;
            K.Use(m);
            int ns = Mathf.CeilToInt(span * 3f);
            K.Sheet((u, v) =>
            {
                float a = v * Mathf.PI * 2f, c = Mathf.Lerp(chord0, chord1, u), t = Mathf.Lerp(thick, thick * 0.45f, u);
                float along = Mathf.Cos(a) * 0.5f, high = Mathf.Sin(a) * 0.5f * (0.55f + 0.45f * (along + 0.5f));
                float tear = torn && u > 0.999f ? (Mathf.PerlinNoise(v * 9f, span) - 0.5f) * 0.9f : 0f;
                return root + dir * (u * span + tear) + Vector3.forward * (along * c + sweep * u) + up * (high * t);
            }, ns, 16, 0.012f);
            // spars and ribs at the torn end
            K.Use(RM.Alloy, true);
            if (torn)
                for (int i = -2; i <= 2; i++)
                    K.Rod(root + dir * (span - 0.4f) + Vector3.forward * (i * chord1 * 0.18f + sweep), root + dir * (span + F(0.1f, 0.55f)) + Vector3.forward * (i * chord1 * 0.2f + sweep) + up * F(-0.15f, 0.15f), 0.025f, 4);
            K.Use(RM.Iron, true);
            for (float u = 0.12f; u < 0.95f; u += 0.16f)
                for (float along = -0.4f; along < 0.45f; along += 0.09f)
                    K.Rivet(root + dir * (u * span) + Vector3.forward * (along * Mathf.Lerp(chord0, chord1, u) + sweep * u) + up * (Mathf.Sqrt(Mathf.Max(0f, 0.25f - along * along)) * (0.55f + 0.45f * (along + 0.5f)) * Mathf.Lerp(thick, thick * 0.45f, u) + 0.008f), up, 0.018f);
        }

        private void Wings()
        {
            // left: whole, drooping, its engine still under it; right: snapped off outboard of the root
            var left = new Vector3(-1f, -0.085f, 0f).normalized;
            Wing(new Vector3(-0.2f, 3.55f, 1.6f), left, 9.0f, 3.0f, 1.3f, -0.6f, 0.5f, RM.Olive, false);
            Wing(new Vector3(-0.2f, 3.55f, 1.6f), new Vector3(1f, 0.03f, 0f).normalized, 3.6f, 3.0f, 2.4f, -0.25f, 0.5f, RM.Olive, true);
            PSolid("Plane_Wing", new Vector3(-4.7f, 3.15f, 1.3f), new Vector3(9.0f, 0.3f, 1.9f), Quaternion.Euler(0f, 0f, 4.9f));
            PSolid("Plane_Wing", new Vector3(1.8f, 3.6f, 1.5f), new Vector3(3.4f, 0.3f, 2.3f), Quaternion.identity);
            Nacelle(new Vector3(-4.2f, 2.85f, 2.1f), Quaternion.Euler(3f, 0f, 0f), true, 0.62f);
            PSolid("Plane_Nacelle", new Vector3(-4.2f, 2.85f, 2.1f), new Vector3(1.15f, 1.15f, 2.4f), Quaternion.identity);
            K.Use(RM.Black, true);
            for (int i = 0; i < 6; i++) K.Cable(new Vector3(3.4f, 3.55f, F(0.5f, 2.4f)), new Vector3(F(3.6f, 4.4f), F(1.6f, 2.9f), F(0.2f, 2.6f)), F(0.1f, 0.4f), 0.012f, 6);
        }

        // cowling, cylinders, spinner and three blades; looks along q's z
        private void Nacelle(Vector3 at, Quaternion q, bool bent, float r)
        {
            Vector3 P(float x, float y, float z) => at + q * new Vector3(x, y, z);
            K.Use(RM.Olive);
            float[] zz = { -1.3f, -0.7f, 0f, 0.6f, 0.95f, 1.12f }, rr = { 0.3f, 0.78f, 0.98f, 1f, 0.96f, 0.86f };
            K.Sheet((u, v) =>
            {
                float k = v * (zz.Length - 1); int i = Mathf.Min((int)k, zz.Length - 2); float t = k - i;
                float a = u * Mathf.PI * 2f, rad = Mathf.Lerp(rr[i], rr[i + 1], t) * r;
                return P(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad, Mathf.Lerp(zz[i], zz[i + 1], t));
            }, 24, 10, 0.03f);
            K.Use(RM.Alloy);
            K.Tube(new[] { P(0f, 0f, 1.08f), P(0f, 0f, 1.16f) }, r * 0.87f, r * 0.84f, 24, false);
            K.Use(RM.Iron);
            K.Rod(P(0f, 0f, 0.6f), P(0f, 0f, 1.2f), r * 0.28f, 12);
            for (int i = 0; i < 9; i++)
            {
                var spin = Quaternion.Euler(0f, 0f, i * 40f);
                Vector3 d = spin * Vector3.up;
                Vector3 a = d * (r * 0.3f), b = d * (r * 0.76f);
                K.Use(RM.Iron);
                K.Rod(P(a.x, a.y, 0.93f), P(b.x, b.y, 0.93f), r * 0.11f, 8);
                K.Use(RM.Alloy, true);
                for (float u = 0.25f; u < 0.95f; u += 0.14f) { Vector3 c = Vector3.Lerp(a, b, u); K.Rod(P(c.x, c.y, 0.92f), P(c.x, c.y, 0.945f), r * 0.15f, 8); }
            }
            K.Use(RM.Black);
            K.Tube(new[] { P(0f, 0f, 1.15f), P(0f, 0f, 1.35f), P(0f, 0f, 1.5f) }, r * 0.24f, 0.03f, 14);
            K.Use(RM.Black);
            for (int i = 0; i < 3; i++)
            {
                var spin = Quaternion.Euler(0f, 0f, i * 120f + 15f);
                float curl = bent ? F(0.2f, 0.75f) : 0f, long_ = r * 2.3f * F(0.85f, 1f);
                K.Sheet((u, v) =>
                {
                    float c = (0.11f + 0.16f * Mathf.Sin(u * Mathf.PI * 0.9f)) * (v - 0.5f);
                    Vector3 p = new Vector3(c, 0.12f + u * long_, 1.27f + c * 0.5f - curl * u * u * u * 1.2f);
                    return P(0f, 0f, 0f) + q * (spin * p);
                }, 8, 2, 0.022f);
            }
        }

        private void Floor()
        {
            K.Use(RM.Alloy);
            for (float z = -5.65f; z < 5.55f; z += 0.93f)
                for (float x = -1.58f; x < 1.5f; x += 1.053f)
                    Block(new Vector3(x + 0.526f, FloorTop - 0.035f, z + 0.465f), new Vector3(1.04f, 0.07f, 0.915f), Quaternion.identity, 0.012f, 0.1f);
            K.Use(RM.Iron, true);
            foreach (float x in new[] { -1.1f, -0.52f, 0.52f, 1.1f })
            {
                K.Box(new Vector3(x, FloorTop + 0.008f, 0f), new Vector3(0.07f, 0.018f, 11.1f));
                for (float z = -5.3f; z < 5.4f; z += 0.45f) K.Rivet(new Vector3(x, FloorTop + 0.016f, z), Vector3.up, 0.03f);
            }
            // belly frames under the floor, seen at the break
            K.Use(RM.Alloy);
            for (float z = -5.4f; z < 5.6f; z += 0.9f) K.Box(new Vector3(0f, FloorTop - 0.17f, z), new Vector3(3.2f, 0.2f, 0.07f));
        }

        private void Inside()
        {
            // folding canvas seats on tube frames along the walls
            foreach (float s in new[] { -1f, 1f })
                for (float z = 1.4f; z < 5.0f; z += 0.62f)
                {
                    bool up = Chance(0.35f);
                    K.Use(RM.Tarp, true);
                    if (!up) Block(new Vector3(s * 1.36f, 0.78f, z), new Vector3(0.42f, 0.045f, 0.55f), Quaternion.Euler(0f, 0f, s * F(2f, 14f)), 0.012f, 0f);
                    Block(new Vector3(s * 1.55f, up ? 1.2f : 1.25f, z), new Vector3(0.04f, 0.68f, 0.55f), Quaternion.identity, 0.012f, 0f);
                    K.Use(RM.Alloy, true);
                    K.Rod(new Vector3(s * 1.55f, 1.62f, z - 0.28f), new Vector3(s * 1.55f, 1.62f, z + 0.28f), 0.018f, 5);
                    if (!up) K.Rod(new Vector3(s * 1.2f, FloorTop, z), new Vector3(s * 1.2f, 0.76f, z), 0.018f, 5);
                }
            K.Use(RM.Black, true);
            K.Rod(new Vector3(0f, 3.02f, -5.4f), new Vector3(0f, 3.02f, -1.1f), 0.014f, 4);
            K.Rod(new Vector3(0f, 3.02f, 1.0f), new Vector3(0f, 3.02f, 5.4f), 0.014f, 4);
            foreach (float z in new[] { 2.3f, 4.1f, -4.4f })
            {
                K.Use(RM.Iron, true);
                K.Box(new Vector3(0f, 3.08f, z), new Vector3(0.3f, 0.08f, 0.14f));
                K.Use(RM.Lamp, true);
                K.Box(new Vector3(0f, 3.035f, z), new Vector3(0.2f, 0.03f, 0.08f));
            }
        }

        private void Gear()
        {
            K.Use(RM.Iron);
            K.Rod(new Vector3(-1.5f, 0.55f, 1.4f), new Vector3(-2.45f, 0.18f, 2.5f), 0.1f, 10);
            K.Rod(new Vector3(-1.5f, 0.9f, 2.0f), new Vector3(-2.2f, 0.3f, 2.25f), 0.05f, 8);
            Wheel(new Vector3(-2.55f, 0.2f, 2.65f), new Vector3(-0.15f, 1f, 0.2f), 0.52f);
            Wheel(new Vector3(2.45f, 0.38f, 2.2f), new Vector3(1f, 0.25f, 0.1f), 0.52f);
            PSolid("Plane_Wheel", new Vector3(-2.55f, 0.2f, 2.65f), new Vector3(1.2f, 0.4f, 1.2f), Quaternion.identity, SurfaceType.Wood);
            PSolid("Plane_Wheel", new Vector3(2.4f, 0.45f, 2.2f), new Vector3(0.4f, 1.1f, 1.1f), Quaternion.identity, SurfaceType.Wood);
        }

        private void Wheel(Vector3 at, Vector3 axis, float r)
        {
            axis.Normalize();
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(axis, u);
            var tyre = new Vector3[25];
            for (int i = 0; i < tyre.Length; i++) tyre[i] = at + (u * Mathf.Cos(i / 24f * 6.2832f) + v * Mathf.Sin(i / 24f * 6.2832f)) * (r * 0.72f);
            K.Use(RM.Black);
            K.Tube(tyre, r * 0.28f, r * 0.28f, 10, false);
            foreach (float s in new[] { -0.24f, 0.24f })
            {
                var tread = new Vector3[25];
                for (int i = 0; i < tread.Length; i++) tread[i] = at + axis * (s * r * 0.6f) + (tyre[i] - at) * 1.34f;
                K.Tube(tread, r * 0.022f, r * 0.022f, 4, false);
            }
            K.Use(RM.Alloy);
            K.Rod(at - axis * (r * 0.14f), at + axis * (r * 0.14f), r * 0.5f, 16);
            K.Use(RM.Iron, true);
            K.Rod(at - axis * (r * 0.24f), at + axis * (r * 0.24f), r * 0.16f, 10);
            for (int i = 0; i < 6; i++) { Vector3 d = u * Mathf.Cos(i * 1.047f) + v * Mathf.Sin(i * 1.047f); K.Rivet(at + d * (r * 0.33f) + axis * (r * 0.14f), axis, 0.035f); }
        }

        // a net of rope over a domed or draped shape
        private void Net(Vector3 c, float wx, float wz, float top, float foot, int n)
        {
            Vector3 P(float u, float v)
            {
                float edge = Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f)) * 2f;
                float y = edge < 0.62f ? top : Mathf.Lerp(top, foot, (edge - 0.62f) / 0.38f);
                return c + new Vector3((u - 0.5f) * wx, y - 0.04f * Mathf.Sin(u * n * 3.14f) * Mathf.Sin(v * n * 3.14f), (v - 0.5f) * wz);
            }
            K.Use(RM.Canvas, true);
            for (int i = 0; i <= n; i++)
            {
                var a = new Vector3[n + 1]; var b = new Vector3[n + 1];
                for (int j = 0; j <= n; j++) { a[j] = P(i / (float)n, j / (float)n); b[j] = P(j / (float)n, i / (float)n); }
                K.Tube(a, 0.011f, 0.011f, 4, false);
                K.Tube(b, 0.011f, 0.011f, 4, false);
            }
        }

        private void Cargo()
        {
            // strapped pallet loads left and right inside, a way past each
            void Inner(float x, float z, float yaw, Vector3 s)
            {
                PSolid("Plane_Cargo", new Vector3(x, FloorTop + s.y * 0.5f, z), s, Yaw(yaw), SurfaceType.Wood);
                Matrix4x4 keep = K.At;
                Vector3 foot = PW(x, FloorTop, z);
                Crate(foot, _planeQ.eulerAngles.y + yaw, s, false, Chance(0.4f));
                K.At = keep;
            }
            Inner(0.95f, 3.9f, 4f, new Vector3(1.0f, 0.85f, 1.1f));
            Inner(0.95f, 2.65f, -7f, new Vector3(0.9f, 0.55f, 0.8f));
            Inner(-1.0f, -4.5f, -5f, new Vector3(0.95f, 0.9f, 1.0f));
            K.Space(_planeAt, _planeQ);
            Net(new Vector3(0.95f, FloorTop, 3.45f), 1.5f, 2.4f, 0.9f, 0.04f, 9);
        }

        private void Engine()
        {
            var at = new Vector3(33.2f, JunglePlan.AirstripY + 0.55f, -10f);
            Solid("Plane_Engine", at, new Vector3(1.6f, 1.35f, 2.6f), Quaternion.Euler(8f, 32f, 14f), SurfaceType.Metal);
            var q = Quaternion.Euler(8f, 212f, 14f);
            K.World();
            Nacelle(at, q, true, 0.75f);
            K.Use(RM.Black);
            for (int i = 0; i < 9; i++) K.Cable(at - q * new Vector3(F(-0.3f, 0.3f), F(-0.3f, 0.3f), 1.2f), at - q * new Vector3(F(-0.8f, 0.8f), 0.55f, F(1.6f, 2.6f)), F(0f, 0.2f), 0.022f, 5);
            Rubble(On(33.2f, -10f, 0.05f), 2.0f, 26, 0.22f, RM.Black);
        }

        private void Strewn()
        {
            // skin torn off and flung about, the trench it cut, and the cargo that fell out
            K.World();
            for (int i = 0; i < 26; i++)
            {
                float x = F(19f, 30f), z = F(-6f, 10f);
                if (Mathf.Abs(x - 24f) < 2.6f && Mathf.Abs(z - 2f) < 7f) continue;
                var at = On(x, z, 0.09f);
                var q = Quaternion.Euler(F(-9f, 9f), F(0f, 360f), F(-9f, 9f));
                float w = F(0.2f, 0.9f), l = F(0.25f, 1.1f), bend = F(0.05f, 0.28f), ph = F(0f, 9f);
                K.Use(Chance(0.55f) ? RM.Olive : RM.Alloy, true);
                K.Sheet((u, v) => at + q * new Vector3((u - 0.5f) * w * (1f - 0.6f * v * Mathf.PerlinNoise(u * 3f, ph)), bend * v * v - 0.04f + 0.05f * Mathf.Sin(u * 5f + ph) * v, (v - 0.5f) * l), 4, 4, 0.012f);
            }
            // parachute from the wing tip to the ground
            Vector3 tip = PW(-7.6f, 2.95f, 0.55f), tip2 = PW(-5.6f, 3.1f, 0.4f);
            K.Use(RM.Paper);
            K.Sheet((u, v) =>
            {
                Vector3 top = Vector3.Lerp(tip, tip2, u);
                Vector3 low = new Vector3(Mathf.Lerp(16.0f, 18.4f, u), 0f, Mathf.Lerp(-2.6f, -1.4f, u));
                low.y = Ground(low.x, low.z) + 0.07f;
                Vector3 p = Vector3.Lerp(top, low, v);
                p.y = Mathf.Lerp(top.y, low.y, 1f - (1f - v) * (1f - v)) + 0.02f;
                float fold = Mathf.Sin(u * 31f) * 0.2f * Mathf.Sin(v * Mathf.PI) + Mathf.Sin(u * 13f + v * 9f) * 0.17f * v;
                return p + new Vector3(fold, Mathf.Abs(fold) * 0.5f, fold * 0.5f);
            }, 36, 16, 0.006f, (i, j) => Mathf.PerlinNoise(i * 0.31f + 3f, j * 0.33f) > 0.74f);
            K.Use(RM.Canvas, true);
            for (int i = 0; i < 6; i++) K.Cable(Vector3.Lerp(tip, tip2, i / 5f), On(F(17f, 20f), F(-6.5f, -4f), 0.05f), F(0.1f, 0.5f), 0.006f, 6);
            // spilled load by the ramp's right side
            Crate(On(28.4f, -1.6f), 28f, new Vector3(1.2f, 0.9f, 0.9f));
            Crate(On(29.3f, -0.4f), -12f, new Vector3(0.8f, 0.55f, 0.6f), true, true);
            Crate(On(28.3f, -1.7f, 0.87f), 9f, new Vector3(0.75f, 0.5f, 0.55f), true, true);
            Net(On(28.6f, -1.3f), 2.6f, 2.4f, 1.44f, 0.05f, 11);
            Crate(On(19.6f, 4.4f), 64f, new Vector3(1.3f, 1.0f, 1.0f));
            for (int i = 0; i < 4; i++) AmmoTin(On(F(27.2f, 28f), F(-3.4f, -2.4f)), F(0f, 360f), Chance(0.4f));
            Litter(On(27.6f, -3f), 1.8f, 26);
            Litter(On(20.5f, 1f), 2.2f, 26);
        }
    }
}
