using System;
using UnityEngine;

namespace LR2.UI
{
    /// <summary>
    /// B331 stage 3: the minimap's own icon shapes, drawn once in code from distance functions (as HudIcons draws its
    /// kill feed icons), so they need no art files and no UI rebuild. Each shape is white with a thin dark edge baked
    /// in: the Image colour tints the white and leaves the edge dark, so a red or amber icon stays readable on light
    /// and dark ground alike. Shapes, not only colours, tell the roles apart: an arrow is a soldier facing somewhere,
    /// a diamond is enemy news, a cross is your killer, a box is a crate.
    /// </summary>
    public static class MinimapGlyphs
    {
        public enum Glyph
        {
            Dot,               // drone
            PlayerArrow,       // you
            MateArrow,         // a team mate, turned to where they face
            FireDiamond,       // hollow: where an enemy fired
            SolidDiamond,      // a team mate's sighting
            Cross,             // your killer, after a respawn
            Crate,             // ammo crate
            Grenade,           // the grenade station
            Flag,              // capture tower
            Cone,              // your view, soft wedge under the arrow
            Frame,             // the bezel round the map
            Plate,             // dark cut plate under ammo and grenades
        }

        private static readonly Sprite[] Cache = new Sprite[Enum.GetValues(typeof(Glyph)).Length];

        // Editor play without a domain reload keeps this array: free the last session's shapes (they are kept from
        // unloading on purpose), then build again on first use. In a player this runs once, on an empty cache.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            for (int i = 0; i < Cache.Length; i++)
            {
                var s = Cache[i];
                if (s == null) continue;
                if (s.texture != null) UnityEngine.Object.DestroyImmediate(s.texture);
                UnityEngine.Object.DestroyImmediate(s);
            }
            Array.Clear(Cache, 0, Cache.Length);
        }

        public static Sprite Get(Glyph g)
        {
            var s = Cache[(int)g];
            if (s != null) return s; // a Unity null after a scene unload is rebuilt too
            s = Build(g);
            Cache[(int)g] = s;
            return s;
        }

        private static Sprite Build(Glyph g)
        {
            const float D45 = Mathf.PI * 0.25f;
            switch (g)
            {
                case Glyph.Dot:
                    return BakeShape("LR2_MapGlyph_Dot", 64, 9f, (u, v) => Mathf.Sqrt(u * u + v * v) - 0.62f);
                case Glyph.PlayerArrow:
                    return BakeShape("LR2_MapGlyph_Player", 96, 22f, (u, v) => SdPolygon(u, v, PlayerArrowPts));
                case Glyph.MateArrow:
                    return BakeShape("LR2_MapGlyph_Mate", 64, 13f, (u, v) => SdPolygon(u, v, MateArrowPts));
                case Glyph.FireDiamond:
                    return BakeShape("LR2_MapGlyph_Fire", 64, 15f, (u, v) => Mathf.Abs(SdRotBox(u, v, 0f, 0f, D45, 0.46f, 0.46f)) - 0.12f);
                case Glyph.SolidDiamond:
                    return BakeShape("LR2_MapGlyph_Spot", 64, 12f, (u, v) => SdRotBox(u, v, 0f, 0f, D45, 0.5f, 0.5f));
                case Glyph.Cross:
                    return BakeShape("LR2_MapGlyph_Cross", 64, 16f, (u, v) =>
                        Mathf.Min(SdRotBox(u, v, 0f, 0f, D45, 0.85f, 0.13f), SdRotBox(u, v, 0f, 0f, -D45, 0.85f, 0.13f)));
                case Glyph.Crate:       // three cartridges side by side: ammo at one look (until 12-22 a small box with a line)
                    return BakeShape("LR2_MapGlyph_Ammo", 96, 18f, (u, v) =>
                    {
                        float d = 9f;
                        for (int i = -1; i <= 1; i++)
                        {
                            float x = u - i * 0.52f;
                            float brass = SdBox(x, v + 0.32f, 0.17f, 0.36f);
                            float rim = SdBox(x, v + 0.74f, 0.2f, 0.05f);
                            // the bullet: narrows to a round tip
                            float tip = v < 0.12f ? SdBox(x, v - 0.12f, 0.13f, 0.02f)
                                : Mathf.Abs(x) - 0.14f * Mathf.Sqrt(Mathf.Max(0f, 1f - (v - 0.12f) / 0.68f)) + (v > 0.8f ? v - 0.8f : 0f);
                            d = Mathf.Min(d, Mathf.Min(brass, Mathf.Min(rim, tip)));
                        }
                        return d;
                    });
                case Glyph.Plate:
                    return BakeShape("LR2_MapGlyph_Plate", 64, 26f, (u, v) => SdBox(u, v, 0.72f, 0.72f) - 0.1f);
                case Glyph.Grenade:
                    return BakeShape("LR2_MapGlyph_Grenade", 64, 17f, (u, v) =>
                    {
                        float body = Mathf.Sqrt(u * u + (v + 0.2f) * (v + 0.2f)) - 0.5f;
                        float cap = SdBox(u + 0.02f, v - 0.42f, 0.17f, 0.12f);
                        float lever = SdRotBox(u, v, 0.3f, 0.3f, -0.95f, 0.26f, 0.065f);
                        return Mathf.Min(body, Mathf.Min(cap, lever));
                    });
                case Glyph.Flag:
                    return BakeShape("LR2_MapGlyph_Flag", 64, 18f, (u, v) =>
                    {
                        float pole = SdBox(u + 0.42f, v, 0.075f, 0.72f);
                        float cloth = SdPolygon(u, v, FlagClothPts);
                        return Mathf.Min(pole, cloth);
                    });
                case Glyph.Cone:
                    return BakeCone();
                case Glyph.Frame:
                    return BakeFrame();
            }
            return null;
        }

        // Points in the -1..1 box, y up. The notch in the back of the arrow tells its facing at a glance.
        private static readonly Vector2[] PlayerArrowPts = { new Vector2(0f, 0.78f), new Vector2(0.52f, -0.62f), new Vector2(0f, -0.32f), new Vector2(-0.52f, -0.62f) };
        private static readonly Vector2[] MateArrowPts = { new Vector2(0f, 0.72f), new Vector2(0.5f, -0.58f), new Vector2(0f, -0.28f), new Vector2(-0.5f, -0.58f) };
        private static readonly Vector2[] FlagClothPts = { new Vector2(-0.38f, 0.7f), new Vector2(0.62f, 0.38f), new Vector2(-0.38f, 0.04f) };

        /// <summary>
        /// White shape with a dark edge about one screen pixel wide at <paramref name="nominalPx"/> (its size on a
        /// 1080p canvas). Four samples a pixel and mipmaps, so it stays clean when shown small or at 1440p.
        /// </summary>
        private static Sprite BakeShape(string name, int size, float nominalPx, Func<float, float, float> sdf)
        {
            float edge = 2.4f / nominalPx;    // about 1.2 screen pixels of dark edge
            float aa = 2.2f / size;           // soft edge of one texel
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fill = 0f, line = 0f;
                    for (int sy = 0; sy < 2; sy++)
                        for (int sx = 0; sx < 2; sx++)
                        {
                            float u = (x + 0.25f + 0.5f * sx) / size * 2f - 1f;
                            float v = (y + 0.25f + 0.5f * sy) / size * 2f - 1f;
                            float d = sdf(u, v);
                            fill += Mathf.Clamp01(0.5f - d / aa);
                            line += Mathf.Clamp01(0.5f - (d - edge) / aa);
                        }
                    fill *= 0.25f;
                    line *= 0.25f;
                    float a = fill + line * 0.78f * (1f - fill);
                    float white = a > 0.0001f ? fill / a : 0f;
                    byte c = (byte)Mathf.RoundToInt(white * 255f);
                    px[y * size + x] = new Color32(c, c, c, (byte)Mathf.RoundToInt(a * 255f));
                }
            return Finish(name, size, px);
        }

        /// <summary>The view wedge: 80 degrees, strongest at the arrow, gone by the rim of the image.</summary>
        private static Sprite BakeCone()
        {
            const int size = 128;
            const float half = 40f, soft = 7f;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float ang = Mathf.Abs(Mathf.Atan2(u, v) * Mathf.Rad2Deg);
                    float side = Mathf.Clamp01((half - ang) / soft + 0.5f);
                    float fall = Mathf.Pow(Mathf.Clamp01(1f - r / 0.98f), 1.3f);
                    float near = Mathf.Clamp01(r / 0.12f);   // clear under the arrow itself
                    float a = side * fall * near;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            return Finish("LR2_MapGlyph_Cone", size, px);
        }

        /// <summary>
        /// The bezel: a dark outer band, a worn light line just inside it, and four fixed notches (ahead, right,
        /// behind, left; north too when the map keeps north up), all the same length so the N never sits on one.
        /// Coloured in the texture, shown with a white Image.
        /// </summary>
        private static Sprite BakeFrame()
        {
            const int size = 256;
            var px = new Color32[size * size];
            float aa = 2.4f / size;
            var dark = new Color(0.035f, 0.04f, 0.045f);
            var light = new Color(0.84f, 0.85f, 0.8f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float ang = Mathf.Atan2(u, v);
                    // dark band from just inside the map's edge (0.966) to the rim
                    float band = Mathf.Clamp01(0.5f - (Mathf.Abs(r - 0.977f) - 0.02f) / aa);
                    // light line just inside it, worn unevenly round the circle
                    float wear = 0.55f + 0.45f * Mathf.PerlinNoise(Mathf.Cos(ang) * 2.2f + 7.1f, Mathf.Sin(ang) * 2.2f + 3.3f);
                    float line = Mathf.Clamp01(0.5f - (Mathf.Abs(r - 0.951f) - 0.0085f) / aa) * wear * 0.7f;
                    // notches every 90 degrees
                    float notch = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        float a0 = k * Mathf.PI * 0.5f;
                        float c = Mathf.Cos(a0), s = Mathf.Sin(a0);
                        float along = u * s + v * c;      // distance from the centre along this notch
                        float across = u * c - v * s;
                        const float inner = 0.885f;
                        float d = SdBox(across, along - (inner + 0.958f) * 0.5f, 0.011f, (0.958f - inner) * 0.5f);
                        notch = Mathf.Max(notch, Mathf.Clamp01(0.5f - d / aa) * 0.85f);
                    }
                    float grit = 0.93f + 0.07f * Mathf.PerlinNoise(x * 0.37f, y * 0.37f);
                    float aBand = band * 0.9f * grit;
                    float aLight = Mathf.Max(line, notch);
                    float a = aLight + aBand * (1f - aLight);
                    Color col = a > 0.0001f ? (light * aLight + dark * aBand * (1f - aLight)) / a : dark;
                    px[y * size + x] = new Color32((byte)Mathf.RoundToInt(col.r * 255f), (byte)Mathf.RoundToInt(col.g * 255f),
                        (byte)Mathf.RoundToInt(col.b * 255f), (byte)Mathf.RoundToInt(a * 255f));
                }
            return Finish("LR2_MapGlyph_Frame", size, px);
        }

        private static Sprite Finish(string name, int size, Color32[] px)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                name = name,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sp.name = name;
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        private static float SdBox(float x, float y, float hx, float hy)
        {
            float dx = Mathf.Abs(x) - hx;
            float dy = Mathf.Abs(y) - hy;
            float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f);
        }

        private static float SdRotBox(float x, float y, float cx, float cy, float angleRad, float hx, float hy)
        {
            float rx = x - cx, ry = y - cy;
            float c = Mathf.Cos(angleRad), s = Mathf.Sin(angleRad);
            return SdBox(rx * c + ry * s, -rx * s + ry * c, hx, hy);
        }

        /// <summary>Signed distance to a closed polygon (negative inside), after Inigo Quilez's sdPolygon.</summary>
        private static float SdPolygon(float x, float y, Vector2[] v)
        {
            var p = new Vector2(x, y);
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float sign = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) sign = -sign;
            }
            return sign * Mathf.Sqrt(d);
        }
    }
}
