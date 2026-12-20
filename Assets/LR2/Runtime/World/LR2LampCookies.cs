using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-19 (user: "RT on vs off minimal difference. lets go with off, and do more light texture fansy things so the game pops"):
    /// with ray tracing off, a lamp lit a perfect smooth disc. A real fixture never does: the wire cage round a bulb throws its bars
    /// on the walls, the prismatic glass of a wall pack breaks its beam into streaks and its hood cuts the top off hard, a tube's
    /// diffuser lays faint bands, a beacon's fresnel lens rings, and grime on any glass leaves soft blotches. Film lighting does
    /// the same on purpose (a gobo, a cookie) because textured light reads as real and makes a dark scene pop.
    ///
    /// Each spot lamp gets a cookie made here, once per kind and variant (128 px, grey; 2 variants a kind, so 8 at most), picked by
    /// the lamp's place so it is the same every match. The patterns keep most of the light (mean about 0.82); the lamp is lifted
    /// by 1/mean so a lamp is as bright as before on average, with darker bars and brighter gaps. A swinging cage moves its bars
    /// across the room by itself. Live play, -lr2Look or -lr2Cookies; -lr2NoCookies turns it off.
    /// </summary>
    internal static class LR2LampCookies
    {
        internal enum Kind { Cage, Wall, Tube, Beacon, Torch }

        private const int Size = 128, Variants = 2;
        private static readonly Texture2D[,] s_made = new Texture2D[5, Variants];
        private static readonly float[,] s_mean = new float[5, Variants];
        private static int s_on = -1;

        internal static bool On
        {
            get
            {
                if (s_on < 0)
                    s_on = LR2RunFlags.HasFlag("-lr2NoCookies") ? 0
                         : (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2Cookies")) ? 1 : 0;
                return s_on == 1;
            }
        }

        /// <summary>Puts a cookie on the light; returns what the lamp's power is multiplied by to stay as bright on average (1 if none).</summary>
        internal static float Apply(Light light, Kind kind, uint hash)
        {
            if (!On || light == null || light.type != LightType.Spot) return 1f;
            int v = (int)((hash >> 7) % Variants);
            var tex = Get(kind, v);
            if (tex == null) return 1f;
            light.cookie = tex;
            return 1f / Mathf.Max(0.5f, s_mean[(int)kind, v]);
        }

        private static Texture2D Get(Kind kind, int v)
        {
            var t = s_made[(int)kind, v];
            if (t != null) return t;
            var px = new Color32[Size * Size];
            float sum = 0f;
            uint seed = 0x9E3779B9u * (uint)(1 + (int)kind * 7 + v * 131);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                // centred coordinates, -1..1 over the spot's square
                float u = (x + 0.5f) / Size * 2f - 1f, w = (y + 0.5f) / Size * 2f - 1f;
                float a = kind switch
                {
                    Kind.Cage => Cage(u, w, v, seed),
                    Kind.Wall => Wall(u, w, v, seed),
                    Kind.Tube => Tube(u, w, v, seed),
                    Kind.Torch => Torch(u, w, v, seed),
                    _ => Beacon(u, w, v, seed),
                };
                a = Mathf.Clamp01(a * Grime(u, w, seed));
                // the edge of the square fades out so no square corner ever shows
                float r = Mathf.Sqrt(u * u + w * w);
                a *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 1f, r));
                byte b = (byte)Mathf.RoundToInt(a * 255f);
                px[y * Size + x] = new Color32(b, b, b, 255);
                if (r < 0.86f) sum += a;
            }
            int inside = 0;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = (x + 0.5f) / Size * 2f - 1f, w = (y + 0.5f) / Size * 2f - 1f;
                if (u * u + w * w < 0.86f * 0.86f) inside++;
            }
            s_mean[(int)kind, v] = sum / Mathf.Max(1, inside);
            // review q133: linear, so the stored grey is the multiplier (as sRGB 0.82 came out 0.63 and the lift fell short)
            t = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                name = $"LR2_Cookie_{kind}_{v}", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            t.SetPixels32(px);
            t.Apply(true, true);
            s_made[(int)kind, v] = t;
            Debug.Log($"[LR2] Lamp cookie {kind} {v}: mean {s_mean[(int)kind, v]:0.00}");
            return t;
        }

        /// <summary>A bulb in a wire cage seen from the bulb: 4 or 6 bars from the middle out and two rings, soft as the bulb is not a point.</summary>
        private static float Cage(float u, float w, int v, uint seed)
        {
            float r = Mathf.Sqrt(u * u + w * w), ang = Mathf.Atan2(w, u);
            int bars = v == 0 ? 4 : 6;
            float turn = v == 0 ? 0.3f : 0.1f;
            // angular distance to the nearest bar, in the angle a bar of fixed width takes at this radius
            float k = Mathf.Repeat((ang + turn) * bars / (2f * Mathf.PI), 1f);
            float dBar = Mathf.Abs(k - 0.5f) * 2f;             // 1 at a bar, 0 midway
            float barWidth = Mathf.Lerp(0.16f, 0.07f, Mathf.Clamp01(r * 1.2f));
            float bar = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - barWidth, 1f, dBar)) * Mathf.InverseLerp(0.05f, 0.25f, r);
            // the two rings of the cage
            float ring = 0f;
            foreach (float rr in new[] { 0.42f, 0.74f })
                ring = Mathf.Max(ring, 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(r - rr) / 0.035f));
            // the socket's shadow straight up is outside the spot; a faint hot middle from the bulb
            float hot = 1f + 0.12f * (1f - Mathf.Clamp01(r / 0.35f));
            return hot * (1f - 0.72f * Mathf.Max(bar, ring));
        }

        /// <summary>A wall pack: the hood cuts the top off hard, the prismatic glass breaks the beam into streaks, brighter below.</summary>
        private static float Wall(float u, float w, int v, uint seed)
        {
            // w > 0 is up in the spot (towards the top of the wall): the hood
            float hood = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(v == 0 ? 0.30f : 0.40f, v == 0 ? 0.38f : 0.47f, w));
            // vertical prism streaks, irregular
            float s = Mathf.Sin(u * (v == 0 ? 38f : 46f) + 1.7f * Mathf.Sin(w * 5f + v)) * 0.5f + 0.5f;
            float prism = 0.80f + 0.20f * s * s;
            // a hot spot below the middle, where the reflector throws most light
            float dx = u, dy = w + 0.22f;
            float hot = 0.86f + 0.24f * Mathf.Exp(-(dx * dx * 2.2f + dy * dy * 4f));
            // a faint shadow of the lamp's mounting bracket
            float bracket = 1f - 0.25f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(u) / 0.05f)) * Mathf.InverseLerp(0.05f, 0.3f, w);
            return hood * prism * hot * bracket;
        }

        /// <summary>A fluorescent tube under a ribbed diffuser: faint bands across the tube, darker at its two ends.</summary>
        private static float Tube(float u, float w, int v, uint seed)
        {
            float bands = 0.86f + 0.14f * Mathf.Abs(Mathf.Sin(w * (v == 0 ? 30f : 22f)));
            float ends = Mathf.Lerp(0.78f, 1f, 1f - Mathf.Pow(Mathf.Abs(u), 3f));
            return bands * ends;
        }

        /// <summary>A rotating beacon's fresnel lens: rings and a bright core.</summary>
        private static float Beacon(float u, float w, int v, uint seed)
        {
            float r = Mathf.Sqrt(u * u + w * w);
            float rings = 0.78f + 0.22f * Mathf.Abs(Mathf.Cos(r * 26f));
            return rings * (0.9f + 0.25f * (1f - Mathf.Clamp01(r / 0.4f)));
        }

        /// <summary>A torch's reflector: a hot core, a darker ring round it and the wide dim spill, with the faint rings of a cheap
        /// reflector (what makes a torch beam read as a torch).</summary>
        private static float Torch(float u, float w, int v, uint seed)
        {
            float r = Mathf.Sqrt(u * u + w * w);
            float core = Mathf.Exp(-r * r / 0.05f);
            float gap = 1f - 0.35f * Mathf.Exp(-Mathf.Pow((r - 0.34f) / 0.07f, 2f));
            float spill = 0.42f + 0.1f * Mathf.Abs(Mathf.Sin(r * (v == 0 ? 40f : 52f)));
            return Mathf.Max(core, spill) * gap * (r < 0.3f ? 1f : 0.95f);
        }

        /// <summary>Dirt on the glass: a few soft blotches and fine speckle, different per variant.</summary>
        private static float Grime(float u, float w, uint seed)
        {
            float g = 1f;
            uint s = seed;
            for (int i = 0; i < 7; i++)
            {
                float cx = Next(ref s) * 1.6f - 0.8f, cy = Next(ref s) * 1.6f - 0.8f, rad = 0.06f + Next(ref s) * 0.16f;
                float dx = u - cx, dy = w - cy;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / rad;
                g *= 1f - (0.10f + 0.16f * Next(ref s)) * Mathf.Exp(-d * d * 2f);
            }
            float n = Mathf.PerlinNoise(u * 9f + (seed & 255), w * 9f + ((seed >> 8) & 255));
            return g * (0.93f + 0.07f * n);
        }

        private static float Next(ref uint s)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return (s & 0xffffff) / 16777216f;
        }
    }
}
