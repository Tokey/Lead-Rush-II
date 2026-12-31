using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>Things of the base: signs, rails, wheels, bottles, crates, consoles, chairs, server and suit racks, benches.</summary>
    public static class MoonProps
    {
        /// <summary>A sign plate; outward is the way it faces. Row of the sign atlas.</summary>
        public static void Sign(MoonShape s, Vector3 at, Vector3 outward, float width, int row)
        {
            outward.Normalize();
            var q = Quaternion.LookRotation(outward);
            float h = width / 8f;
            s.Bevel(MoonMat.HullDark, at, new Vector3(width + 0.06f, h + 0.06f, 0.04f), q, 0.012f);
            Vector3 rt = Vector3.Cross(Vector3.up, -outward).normalized * (width * 0.5f), up = Vector3.up * (h * 0.5f), f = at + outward * 0.024f;
            s.Picture(MoonMat.Sign, f - rt - up, f + rt - up, f + rt + up, f - rt + up, MoonTextures.SignRect(row));
        }

        public static void Rail(MoonShape s, Vector3 a, Vector3 b)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(a, b) / 1.3f));
            for (int i = 0; i <= n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)n);
                s.Tube(MoonMat.HullGrey, p, p + Vector3.up * 1.02f, 0.028f, 6);
            }
            s.Tube(MoonMat.SafetyAmber, a + Vector3.up * 1.04f, b + Vector3.up * 1.04f, 0.04f, 8);
            s.Tube(MoonMat.HullGrey, a + Vector3.up * 0.56f, b + Vector3.up * 0.56f, 0.022f, 6);
        }

        public static void Wheel(MoonShape s, Vector3 at, Vector3 axis, float r)
        {
            var q = Quaternion.LookRotation(axis);
            var ring = new Vector3[17];
            for (int i = 0; i <= 16; i++) ring[i] = at + q * new Vector3(Mathf.Cos(i * Mathf.PI / 8f) * r, Mathf.Sin(i * Mathf.PI / 8f) * r, 0f);
            s.Tube(MoonMat.RedPaint, ring, r * 0.11f, 6, false);
            for (int i = 0; i < 3; i++) s.Tube(MoonMat.HullGrey, at, ring[i * 5 + 1], r * 0.07f, 5);
            s.Tube(MoonMat.HullDark, at - axis.normalized * 0.12f, at + axis.normalized * 0.04f, r * 0.18f, 8);
        }

        public static void Bottle(MoonShape s, Vector3 foot, float r, float h, MoonMat paint)
        {
            s.Lathe(paint, foot, Quaternion.identity, new[] {
                new Vector2(r * 0.85f, 0f), new Vector2(r, 0.04f), new Vector2(r, h * 0.82f), new Vector2(r * 0.7f, h * 0.92f), new Vector2(r * 0.25f, h * 0.95f) }, 12);
            s.Tube(MoonMat.HullDark, foot + Vector3.up * (h * 0.94f), foot + Vector3.up * (h * 1.04f), r * 0.24f, 8);
        }

        /// <summary>One transport case: body with a lid seam, corner caps, latches, a plate.</summary>
        public static void Case(MoonShape s, Vector3 foot, Vector3 size, float yaw, MoonMat paint)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 c = foot + Vector3.up * (size.y * 0.5f);
            s.Bevel(paint, c, size, q, 0.06f);
            s.Bevel(MoonMat.Rubber, c + Vector3.up * (size.y * 0.22f), new Vector3(size.x + 0.02f, 0.035f, size.z + 0.02f), q, 0.012f);
            for (int ix = -1; ix <= 1; ix += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                    s.Bevel(MoonMat.HullDark, c + q * new Vector3(ix * (size.x * 0.5f - 0.035f), 0f, iz * (size.z * 0.5f - 0.035f)), new Vector3(0.11f, size.y + 0.025f, 0.11f), q, 0.035f);
            for (int iz = -1; iz <= 1; iz += 2)
            {
                for (int k = -1; k <= 1; k += 2)
                    s.Bevel(MoonMat.HullGrey, c + q * new Vector3(k * size.x * 0.24f, size.y * 0.22f, iz * (size.z * 0.5f + 0.015f)), new Vector3(0.09f, 0.14f, 0.035f), q, 0.012f);
                Vector3 n = q * new Vector3(0f, 0f, iz), at = c + n * (size.z * 0.5f + 0.008f) - Vector3.up * size.y * 0.14f;
                Vector3 rt = Vector3.Cross(Vector3.up, -n) * (size.x * 0.24f), up = Vector3.up * (size.x * 0.03f);
                s.Picture(MoonMat.Hazard, at - rt - up, at + rt - up, at + rt + up, at - rt + up, new Rect(0f, 0f, 4f, 0.5f));
            }
        }

        /// <summary>A stack of one to three cases that gives cover.</summary>
        public static void Crates(MoonContext c, Transform home, MoonShape s, Vector3 at, float yaw, int count)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            c.Solid(home, "Cases_Low", at + Vector3.up * 0.45f, new Vector3(1.3f, 0.9f, 0.9f), q, SurfaceType.Metal, null, false);
            Case(s, at, new Vector3(1.3f, 0.9f, 0.9f), yaw, MoonMat.HullGrey);
            if (count > 1)
            {
                c.Solid(home, "Cases_Top", at + Vector3.up * 1.22f, new Vector3(0.95f, 0.64f, 0.75f), q * Quaternion.Euler(0f, 9f, 0f), SurfaceType.Metal, null, false);
                Case(s, at + Vector3.up * 0.9f, new Vector3(0.95f, 0.64f, 0.75f), yaw + 9f, count > 2 ? MoonMat.SafetyAmber : MoonMat.HullWhite);
            }
            if (count > 2)
            {
                Vector3 side = at + q * new Vector3(1.2f, 0f, 0.1f);
                c.Solid(home, "Cases_Side", side + Vector3.up * 0.35f, new Vector3(0.9f, 0.7f, 0.8f), q * Quaternion.Euler(0f, -14f, 0f), SurfaceType.Metal, null, false);
                Case(s, side, new Vector3(0.9f, 0.7f, 0.8f), yaw - 14f, MoonMat.HullWhite);
            }
        }

        /// <summary>A desk console with slanted screens: waist-high cover. Screens face local -z.</summary>
        public static void Console(MoonContext c, Transform home, MoonShape s, string name, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            c.Solid(home, name, L(0f, 0.55f, 0f), new Vector3(2.5f, 1.1f, 0.85f), q, SurfaceType.Metal, null, false);
            s.Bevel(MoonMat.HullWhite, L(0f, 0.55f, 0.18f), new Vector3(2.5f, 1.1f, 0.48f), q, 0.08f);
            s.Bevel(MoonMat.HullGrey, L(0f, 0.8f, -0.2f), new Vector3(2.45f, 0.09f, 0.44f), q, 0.03f);
            for (int i = -1; i <= 1; i += 2) s.Bevel(MoonMat.HullDark, L(i * 1.2f, 0.4f, -0.2f), new Vector3(0.12f, 0.8f, 0.42f), q, 0.04f);
            for (int i = -1; i <= 1; i++)
            {
                var tilt = q * Quaternion.Euler(18f, i * -8f, 0f);
                Vector3 m = L(i * 0.8f, 1.13f, -0.04f - Mathf.Abs(i) * 0.06f);
                s.Bevel(MoonMat.HullDark, m, new Vector3(0.74f, 0.44f, 0.07f), tilt, 0.025f);
                Vector3 f = m + tilt * Vector3.back * 0.04f, rt = tilt * Vector3.right * 0.33f, up = tilt * Vector3.up * 0.18f;
                s.Picture(MoonMat.Screen, f - rt - up, f + rt - up, f + rt + up, f - rt + up, new Rect(i == 0 ? 0.5f : 0f, 0f, 0.5f, 1f));
                for (int k = 0; k < 7; k++) s.Bevel(k == 2 ? MoonMat.LampRed : k == 5 ? MoonMat.LampCyan : MoonMat.HullDark,
                    L(i * 0.8f - 0.24f + k * 0.08f, 0.855f, -0.3f), new Vector3(0.05f, 0.025f, 0.07f), q, 0.008f);
                s.Bevel(MoonMat.Rubber, L(i * 0.8f, 0.86f, -0.17f), new Vector3(0.44f, 0.022f, 0.14f), q, 0.008f);
                // vents on the far side
                for (int k = 0; k < 4; k++) s.Bevel(MoonMat.HullDark, L(i * 0.8f, 0.24f + k * 0.11f, 0.425f), new Vector3(0.6f, 0.045f, 0.02f), q, 0.008f);
            }
        }

        public static void Chair(MoonShape s, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            for (int i = 0; i < 5; i++) s.Tube(MoonMat.HullDark, L(0f, 0.1f, 0f), at + Quaternion.Euler(0f, yaw + i * 72f, 0f) * new Vector3(0f, 0.04f, 0.3f), 0.025f, 5);
            s.Tube(MoonMat.HullGrey, L(0f, 0.08f, 0f), L(0f, 0.46f, 0f), 0.04f, 8);
            s.Bevel(MoonMat.Rubber, L(0f, 0.5f, 0f), new Vector3(0.46f, 0.1f, 0.44f), q, 0.045f);
            s.Bevel(MoonMat.Rubber, L(0f, 0.86f, -0.2f), new Vector3(0.42f, 0.52f, 0.09f), q * Quaternion.Euler(-8f, 0f, 0f), 0.04f);
        }

        /// <summary>A server cabinet with slots and small lamps; its front is local +z.</summary>
        public static void Rack(MoonContext c, Transform home, MoonShape s, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            c.Solid(home, "Rack", L(0f, 1.0f, 0f), new Vector3(0.85f, 2.0f, 0.7f), q, SurfaceType.Metal, null, false);
            s.Bevel(MoonMat.HullDark, L(0f, 1.0f, 0f), new Vector3(0.85f, 2.0f, 0.7f), q, 0.05f);
            for (int i = 0; i < 12; i++)
            {
                float y = 0.22f + i * 0.145f;
                s.Bevel(i % 4 == 3 ? MoonMat.Rubber : MoonMat.HullGrey, L(0f, y, 0.35f), new Vector3(0.7f, 0.12f, 0.035f), q, 0.012f);
                if (i % 4 != 3) s.Bevel(i % 5 == 2 ? MoonMat.LampRed : MoonMat.LampCyan, L(0.26f - (i % 3) * 0.05f, y, 0.372f), new Vector3(0.022f, 0.022f, 0.012f), q, 0.005f);
            }
        }

        /// <summary>A suit hanging in its frame; the front is local +z.</summary>
        public static void Suit(MoonShape s, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            s.Bevel(MoonMat.Suit, L(0f, 1.22f, 0f), new Vector3(0.5f, 0.62f, 0.3f), q, 0.13f);
            s.Bevel(MoonMat.Suit, L(0f, 0.86f, 0f), new Vector3(0.42f, 0.22f, 0.26f), q, 0.09f);
            s.Bevel(MoonMat.HullGrey, L(0f, 1.3f, 0.17f), new Vector3(0.26f, 0.2f, 0.09f), q, 0.03f);
            s.Bevel(MoonMat.LampCyan, L(0.07f, 1.33f, 0.222f), new Vector3(0.04f, 0.02f, 0.008f), q, 0.003f);
            s.Bevel(MoonMat.HullWhite, L(0f, 1.3f, -0.24f), new Vector3(0.42f, 0.68f, 0.22f), q, 0.07f);
            s.Lathe(MoonMat.HullWhite, L(0f, 1.52f, 0f), q, new[] { new Vector2(0.16f, 0f), new Vector2(0.2f, 0.06f), new Vector2(0.21f, 0.17f), new Vector2(0.17f, 0.29f), new Vector2(0.08f, 0.355f), new Vector2(0.01f, 0.37f) }, 16);
            // the gold visor
            s.Lathe(MoonMat.FoilGold, L(0f, 1.52f, 0.012f), q, new[] { new Vector2(0.195f, 0.07f), new Vector2(0.218f, 0.17f), new Vector2(0.18f, 0.27f) }, 10, 35f, 145f);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                s.Tube(MoonMat.Suit, new[] { L(sg * 0.26f, 1.44f, 0f), L(sg * 0.37f, 1.15f, 0.02f), L(sg * 0.38f, 0.82f, 0.07f) }, 0.085f, 8);
                s.Bevel(MoonMat.Rubber, L(sg * 0.38f, 0.73f, 0.08f), new Vector3(0.11f, 0.16f, 0.12f), q, 0.045f);
                s.Tube(MoonMat.HullGrey, L(sg * 0.365f, 0.87f, 0.065f), L(sg * 0.37f, 0.82f, 0.072f), 0.095f, 8);
                s.Tube(MoonMat.Suit, new[] { L(sg * 0.12f, 0.82f, 0f), L(sg * 0.14f, 0.45f, 0.02f), L(sg * 0.15f, 0.14f, 0f) }, 0.105f, 8);
                s.Tube(MoonMat.HullGrey, L(sg * 0.14f, 0.47f, 0.02f), L(sg * 0.14f, 0.42f, 0.02f), 0.116f, 8);
                s.Bevel(MoonMat.HullDark, L(sg * 0.15f, 0.09f, 0.06f), new Vector3(0.2f, 0.17f, 0.34f), q, 0.06f);
                s.Tube(MoonMat.Rubber, new[] { L(sg * 0.14f, 1.5f, -0.3f), L(sg * 0.27f, 1.2f, -0.14f), L(sg * 0.12f, 1.14f, 0.18f) }, 0.022f, 5);
            }
        }

        public static void SuitRack(MoonContext c, Transform home, MoonShape s, Vector3 at, float yaw, int count)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            float w = count * 0.95f;
            c.Solid(home, "SuitRack", L(0f, 1.0f, -0.1f), new Vector3(w, 2.0f, 0.55f), q, SurfaceType.Metal, null, false);
            for (int i = 0; i <= count; i++)
            {
                float x = -w * 0.5f + i * 0.95f;
                s.Tube(MoonMat.HullGrey, L(x, 0f, -0.42f), L(x, 2.15f, -0.42f), 0.035f, 6);
                s.Bevel(MoonMat.HullDark, L(x, 0.04f, -0.2f), new Vector3(0.1f, 0.08f, 0.6f), q, 0.02f);
            }
            s.Tube(MoonMat.SafetyAmber, L(-w * 0.5f, 2.12f, -0.42f), L(w * 0.5f, 2.12f, -0.42f), 0.045f, 8);
            s.Bevel(MoonMat.HullWhite, L(0f, 0.3f, -0.4f), new Vector3(w, 0.45f, 0.14f), q, 0.04f);
            for (int i = 0; i < count; i++) Suit(s, L(-w * 0.5f + 0.475f + i * 0.95f, 0.02f, -0.08f), yaw + (i % 2 == 0 ? 7f : -6f));
        }

        public static void Bench(MoonContext c, Transform home, MoonShape s, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            c.Solid(home, "Bench", L(0f, 0.48f, 0f), new Vector3(2.4f, 0.96f, 0.9f), q, SurfaceType.Metal, null, false);
            s.Bevel(MoonMat.HullGrey, L(0f, 0.92f, 0f), new Vector3(2.4f, 0.08f, 0.9f), q, 0.02f);
            for (int ix = -1; ix <= 1; ix += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                    s.Bevel(MoonMat.HullDark, L(ix * 1.1f, 0.44f, iz * 0.36f), new Vector3(0.09f, 0.88f, 0.09f), q, 0.02f);
            s.Bevel(MoonMat.RedPaint, L(-0.55f, 0.55f, 0f), new Vector3(0.95f, 0.6f, 0.78f), q, 0.04f);
            for (int i = 0; i < 3; i++)
            {
                s.Bevel(MoonMat.HullGrey, L(-0.55f, 0.36f + i * 0.19f, 0.4f), new Vector3(0.55f, 0.035f, 0.03f), q, 0.01f);
                s.Tube(MoonMat.HullWhite, L(0.15f + i * 0.14f, 0.99f, -0.2f), L(0.25f + i * 0.2f, 0.99f, 0.25f), 0.022f, 6);
            }
            s.Bevel(MoonMat.SafetyAmber, L(0.85f, 1.08f, 0.05f), new Vector3(0.42f, 0.24f, 0.3f), q * Quaternion.Euler(0f, 18f, 0f), 0.05f);
            s.Bevel(MoonMat.HullDark, L(-0.8f, 1.05f, 0.2f), new Vector3(0.26f, 0.18f, 0.18f), q, 0.04f);
            s.Tube(MoonMat.HullGrey, L(-0.98f, 1.08f, 0.2f), L(-0.62f, 1.08f, 0.2f), 0.018f, 6);
        }
    }
}
