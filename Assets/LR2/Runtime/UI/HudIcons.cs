using System;
using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.UI
{
    /// <summary>
    /// B247: Loads pre-rendered weapon silhouette sprites from <c>Resources/LR2/UI/Icons/</c> and builds crisp
    /// procedural icons for non-weapon kill feed causes (fall, drone, fire, explosion, debris).
    /// </summary>
    public static class HudIcons
    {
        private const string ResourceRoot = "LR2/UI/Icons/Icon_";
        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private static Sprite _fallSprite, _droneSprite, _explosionSprite, _fireSprite, _debrisSprite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            SpriteCache.Clear();
            _fallSprite = null;
            _droneSprite = null;
            _explosionSprite = null;
            _fireSprite = null;
            _debrisSprite = null;
        }

        /// <summary>A picture made while the game runs (roster guns), shown for that gun's name like the built ones.</summary>
        public static void Register(string displayName, Sprite sprite)
        {
            string key = NormalizeKey(displayName);
            if (!string.IsNullOrEmpty(key) && sprite != null) SpriteCache[key] = sprite;
        }

        /// <summary>Normalizes a display name to its icon key (uppercase, no spaces or hyphens).</summary>
        public static string NormalizeKey(string displayName)
        {
            if (string.IsNullOrEmpty(displayName)) return "";
            switch (displayName)
            {
                case "MK18": return "MK18";
                case "MK23": return "MK23";
                case "AK-12": return "AK12";
                case "AK-74N": return "AK74N";
                case "FAL": return "FAL";
                case "Knife": return "KNIFE";
                case "Torch": return "TORCH";
                case "Frag": return "FRAG";
            }

            var chars = new char[displayName.Length];
            int count = 0;
            for (int i = 0; i < displayName.Length; i++)
            {
                char c = displayName[i];
                if (c == ' ' || c == '-') continue;
                chars[count++] = char.ToUpperInvariant(c);
            }
            return count > 0 ? new string(chars, 0, count) : "";
        }

        /// <summary>Loads the weapon silhouette sprite (or suppressed <c>_S</c> variant), returning null if absent.</summary>
        public static Sprite WeaponSprite(string displayName, bool suppressed)
        {
            string key = NormalizeKey(displayName);
            if (string.IsNullOrEmpty(key)) return null;
            if (suppressed)
            {
                var sup = LoadResourceSprite(key + "_S");
                if (sup != null) return sup;
            }
            return LoadResourceSprite(key);
        }

        /// <summary>Returns the generated <c>Icon_FRAG</c> sprite, or the procedural frag silhouette fallback.</summary>
        public static Sprite GrenadeSprite(Sprite proceduralFallback)
        {
            return LoadResourceSprite("FRAG") ?? proceduralFallback;
        }

        /// <summary>Resolves the kill feed icon for a weapon or environmental cause, or null when text is clearer.</summary>
        public static Sprite KillCauseSprite(string weaponName, DamageType damageType, Sprite fragFallback)
        {
            if (!string.IsNullOrEmpty(weaponName))
            {
                if (string.Equals(weaponName, "Frag", StringComparison.OrdinalIgnoreCase))
                    return GrenadeSprite(fragFallback);

                var weapon = WeaponSprite(weaponName, false);
                if (weapon != null) return weapon;

                if (string.Equals(weaponName, "Fall", StringComparison.OrdinalIgnoreCase)) return FallSprite();
                if (string.Equals(weaponName, "Drone", StringComparison.OrdinalIgnoreCase)) return DroneSprite();
                if (string.Equals(weaponName, "Fire", StringComparison.OrdinalIgnoreCase)) return FireSprite();
                if (string.Equals(weaponName, "EXPLOSIVE", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(weaponName, "Explosion", StringComparison.OrdinalIgnoreCase)) return ExplosionSprite();
                if (string.Equals(weaponName, "DEBRIS", StringComparison.OrdinalIgnoreCase)) return DebrisSprite();
            }

            switch (damageType)
            {
                case DamageType.Fall: return FallSprite();
                case DamageType.Explosion: return ExplosionSprite();
                case DamageType.Melee: return WeaponSprite("Knife", false);
                default: return null;
            }
        }

        private static Sprite LoadResourceSprite(string key)
        {
            if (SpriteCache.TryGetValue(key, out var cached)) return cached;
            var sp = Resources.Load<Sprite>(ResourceRoot + key);
            SpriteCache[key] = sp;
            return sp;
        }

        private static Sprite BuildProcedural(string name, Func<float, float, float> sdf)
        {
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = name
            };
            var px = new Color32[S * S];
            float aa = 2.4f / S;
            for (int y = 0; y < S; y++)
            {
                float v = (y + 0.5f) / S * 2f - 1f;
                int row = y * S;
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S * 2f - 1f;
                    float d = sdf(u, v);
                    float a = Mathf.Clamp01(0.5f - d / aa);
                    px[row + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0f, 0f, S, S), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float SdBox(float x, float y, float hx, float hy)
        {
            float dx = Mathf.Abs(x) - hx;
            float dy = Mathf.Abs(y) - hy;
            return Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f)) +
                   Mathf.Min(Mathf.Max(dx, dy), 0f);
        }

        private static float SdRotBox(float x, float y, float cx, float cy, float angleRad, float hx, float hy)
        {
            float rx = x - cx, ry = y - cy;
            float c = Mathf.Cos(angleRad), s = Mathf.Sin(angleRad);
            return SdBox(rx * c + ry * s, -rx * s + ry * c, hx, hy);
        }

        private static Sprite FallSprite()
        {
            if (_fallSprite != null) return _fallSprite;
            _fallSprite = BuildProcedural("LR2_Icon_Fall", (u, v) =>
            {
                float floor = SdBox(u, v + 0.70f, 0.66f, 0.08f);
                float shaft = SdBox(u, v - 0.30f, 0.12f, 0.44f);
                float t = Mathf.Clamp01((v + 0.44f) / 0.52f);
                float head = Mathf.Max(Mathf.Abs(u) - 0.44f * t, Mathf.Max(-0.44f - v, v - 0.08f));
                return Mathf.Min(floor, Mathf.Min(shaft, head));
            });
            return _fallSprite;
        }

        private static Sprite DroneSprite()
        {
            if (_droneSprite != null) return _droneSprite;
            _droneSprite = BuildProcedural("LR2_Icon_Drone", (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                float outer = r - 0.54f;
                float eyeCut = 0.25f - r;
                float body = Mathf.Max(outer, eyeCut);
                float pupil = r - 0.11f;
                float armH = Mathf.Max(SdBox(u, v, 0.84f, 0.10f), r - 0.84f);
                float armV = Mathf.Max(SdBox(u, v, 0.10f, 0.84f), r - 0.84f);
                float arms = Mathf.Max(Mathf.Min(armH, armV), 0.46f - r);
                return Mathf.Min(Mathf.Min(body, pupil), arms);
            });
            return _droneSprite;
        }

        private static Sprite ExplosionSprite()
        {
            if (_explosionSprite != null) return _explosionSprite;
            _explosionSprite = BuildProcedural("LR2_Icon_Explosion", (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                float ang = Mathf.Atan2(v, u);
                float spike = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 4f)), 2.2f);
                float rad = 0.36f + 0.52f * spike;
                return r - rad;
            });
            return _explosionSprite;
        }

        internal static Sprite FireSprite()
        {
            if (_fireSprite != null) return _fireSprite;
            _fireSprite = BuildProcedural("LR2_Icon_Fire", (u, v) =>
            {
                float t = Mathf.Clamp01((0.84f - v) / 1.58f);
                float sway = 0.08f * (1f - t) * Mathf.Sin(t * 4.2f);
                float w = 0.58f * Mathf.Pow(t, 0.55f) * Mathf.Pow(Mathf.Max(0.01f, 1f - t * 0.42f), 0.65f);
                float outer = Mathf.Max(Mathf.Abs(u - sway) - w, Mathf.Max(-0.74f - v, v - 0.84f));

                float ti = Mathf.Clamp01((0.18f - v) / 0.84f);
                float wi = 0.24f * Mathf.Pow(ti, 0.55f) * Mathf.Pow(Mathf.Max(0.01f, 1f - ti * 0.42f), 0.65f);
                float inner = Mathf.Max(Mathf.Abs(u - sway * 0.4f) - wi, Mathf.Max(-0.66f - v, v - 0.18f));
                return Mathf.Max(outer, -inner);
            });
            return _fireSprite;
        }

        private static Sprite DebrisSprite()
        {
            if (_debrisSprite != null) return _debrisSprite;
            _debrisSprite = BuildProcedural("LR2_Icon_Debris", (u, v) =>
            {
                float a = SdRotBox(u, v, -0.34f, -0.18f, 0.38f, 0.30f, 0.20f);
                float b = SdRotBox(u, v, 0.32f, -0.26f, -0.52f, 0.28f, 0.16f);
                float c = SdRotBox(u, v, 0.04f, 0.38f, 0.24f, 0.24f, 0.14f);
                return Mathf.Min(a, Mathf.Min(b, c));
            });
            return _debrisSprite;
        }
    }
}
