using LR2.Characters;
using LR2.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// B430: helmet read-out (air, outside pressure, outside temperature) and subtle visor-edge condensation drops
    /// for <see cref="LR2Suit"/>. Matches the dark plate and clean typography of <see cref="HUDController"/>.
    /// Completely dormant on Earth maps (zero objects built, zero per-frame allocations).
    /// </summary>
    public sealed class LR2SuitHud
    {
        private const int DropCount = 18;
        private static readonly Color PlateColor = new Color(0.012f, 0.016f, 0.022f, 0.78f);
        private static readonly Color CyanColor = new Color(0.62f, 0.84f, 1f, 0.95f);
        private static readonly Color TextColor = new Color(1f, 1f, 1f, 0.92f);
        private static readonly Color DimColor = new Color(0.76f, 0.84f, 0.92f, 0.82f);
        private static readonly Color WarnColor = new Color(1f, 0.71f, 0.28f, 0.98f);
        private static readonly Color AlertColor = new Color(0.95f, 0.26f, 0.22f, 0.98f);

        private struct VisorDrop
        {
            public Image image;
            public RectTransform rt;
            public float x, y;          // normalized viewport 0..1, always outside center (>0.72 radius)
            public float baseY;
            public float size;
            public float speed;
            public float phase;
            public float alpha;
        }

        private GameObject _panelRoot;
        private Image _airFill;
        private Image _accentBar;
        private TMP_Text _airLabel;
        private TMP_Text _pressureLabel;
        private TMP_Text _tempLabel;
        private GameObject _visorRoot;
        private readonly VisorDrop[] _drops = new VisorDrop[DropCount];
        private bool _built;
        private bool _shown;

        // Cached display keys so zero strings allocate during steady frames.
        private int _lastAirPct = int.MinValue;
        private int _lastSealTenths = int.MinValue;
        private int _lastKpaTenths = int.MinValue;
        private int _lastTempC = int.MinValue;
        private bool _lastLeaking;

        private static Sprite _dropSprite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _dropSprite = null;

        public void Tick(HUDController hud, SoldierController soldier, float dt)
        {
            var suit = soldier != null ? soldier.Suit : null;
            bool show = suit != null && suit.SuitActive && !soldier.IsDead && !LR2.World.KillcamDirector.IsPlaying;
            if (!show)
            {
                if (_shown) SetVisible(false);
                return;
            }
            if (!_built && !Build(hud)) return;
            if (!_shown) SetVisible(true);

            UpdateReadout(suit, dt);
            UpdateVisorDrops(suit, dt);
        }

        private void SetVisible(bool on)
        {
            _shown = on;
            if (_panelRoot != null) _panelRoot.SetActive(on);
            if (_visorRoot != null) _visorRoot.SetActive(on);
        }

        private bool Build(HUDController hud)
        {
            if (hud == null || hud.healthFill == null || hud.healthText == null) return false;
            var healthParent = hud.healthFill.transform.parent as RectTransform;
            var canvasRoot = hud.hudGroup != null ? hud.hudGroup.transform as RectTransform : hud.transform as RectTransform;
            if (healthParent == null || canvasRoot == null) return false;

            // 1. Compact helmet read-out strip tucked between health/armor (y <= 68) and bottom-left minimap (y >= 166)
            var panel = new GameObject("LR2_SuitReadout", typeof(RectTransform), typeof(Image));
            var prt = (RectTransform)panel.transform;
            prt.SetParent(healthParent, false);
            prt.anchorMin = prt.anchorMax = Vector2.zero;
            prt.pivot = Vector2.zero;
            prt.anchoredPosition = new Vector2(340f, 0f);   // right of the health plate: above it the minimap covers it
            prt.sizeDelta = new Vector2(320f, 44f);
            var bg = panel.GetComponent<Image>();
            bg.sprite = hud.healthFill.sprite;
            bg.color = PlateColor;
            bg.raycastTarget = false;
            _panelRoot = panel;

            // Thin left edge indicator bar
            _accentBar = MakeImage("Accent", prt, hud.healthFill.sprite, CyanColor,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, 0f));

            // Thin O2 bar along the bottom edge of the readout plate
            MakeImage("AirBack", prt, hud.healthFill.sprite, new Color(0f, 0f, 0f, 0.5f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(2f, 2f), new Vector2(-10f, 3f));
            _airFill = MakeImage("AirFill", prt, hud.healthFill.sprite, CyanColor,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(2f, 2f), new Vector2(-10f, 3f));
            _airFill.type = Image.Type.Filled;
            _airFill.fillMethod = Image.FillMethod.Horizontal;
            _airFill.fillAmount = 1f;

            _airLabel = CloneLabel(hud.healthText, prt, "SuitAir", new Vector2(12f, 10f), new Vector2(118f, 28f), 17f, TextAlignmentOptions.MidlineLeft, TextColor);
            _pressureLabel = CloneLabel(hud.healthText, prt, "SuitPressure", new Vector2(130f, 10f), new Vector2(104f, 28f), 16f, TextAlignmentOptions.Midline, DimColor);
            _tempLabel = CloneLabel(hud.healthText, prt, "SuitTemp", new Vector2(236f, 10f), new Vector2(76f, 28f), 16f, TextAlignmentOptions.MidlineRight, DimColor);

            // 2. Subtle visor edge droplets (strictly around the outer rim; center/crosshair stays 100% clear)
            _visorRoot = new GameObject("LR2_SuitVisorDrops", typeof(RectTransform));
            var vrt = (RectTransform)_visorRoot.transform;
            vrt.SetParent(canvasRoot, false);
            vrt.anchorMin = Vector2.zero;
            vrt.anchorMax = Vector2.one;
            vrt.offsetMin = Vector2.zero;
            vrt.offsetMax = Vector2.zero;
            vrt.SetAsFirstSibling();

            Sprite spr = GetDropSprite();
            for (int i = 0; i < DropCount; i++)
            {
                // Deterministic rim placement (no UnityEngine.Random touch)
                float h1 = Frac((i + 1) * 0.7548776f);
                float h2 = Frac((i + 1) * 0.5698403f);
                float h3 = Frac((i + 1) * 0.4142135f);
                // Place mostly along left, right and bottom-outer visor rim
                float angle = (i / (float)DropCount) * Mathf.PI * 2f + (h1 - 0.5f) * 0.25f;
                float rad = Mathf.Lerp(0.41f, 0.495f, h2);
                float nx = Mathf.Clamp(0.5f + Mathf.Cos(angle) * rad * 1.04f, 0.015f, 0.985f);
                float ny = Mathf.Clamp(0.5f + Mathf.Sin(angle) * rad * 0.96f, 0.02f, 0.98f);
                float sz = Mathf.Lerp(9f, 22f, h3 * h3);

                var go = new GameObject("Drop", typeof(RectTransform), typeof(Image));
                var drt = (RectTransform)go.transform;
                drt.SetParent(vrt, false);
                drt.anchorMin = drt.anchorMax = new Vector2(nx, ny);
                drt.pivot = new Vector2(0.5f, 0.5f);
                drt.anchoredPosition = Vector2.zero;
                drt.sizeDelta = new Vector2(sz * 0.86f, sz * 1.14f);
                var img = go.GetComponent<Image>();
                img.sprite = spr;
                img.color = new Color(0.86f, 0.94f, 1f, 0f);
                img.raycastTarget = false;

                _drops[i] = new VisorDrop
                {
                    image = img,
                    rt = drt,
                    x = nx,
                    y = ny,
                    baseY = ny,
                    size = sz,
                    speed = Mathf.Lerp(0.004f, 0.018f, h3),
                    phase = h1 * 6.283185f,
                    alpha = 0f
                };
            }

            _built = true;
            _shown = true;
            return true;
        }

        private void UpdateReadout(LR2Suit suit, float dt)
        {
            float air01 = Mathf.Clamp01(suit.AirSupply * 0.01f);
            bool leaking = suit.IsLeaking;
            bool low = suit.AirSupply < 30f;

            if (_airFill != null)
            {
                _airFill.fillAmount = Mathf.MoveTowards(_airFill.fillAmount, air01, dt * 3f);
                float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 8f);
                Color barColor = low ? Color.Lerp(AlertColor, Color.white, 0.25f * pulse)
                    : leaking ? Color.Lerp(WarnColor, AlertColor, 0.35f * pulse)
                    : CyanColor;
                _airFill.color = barColor;
                if (_accentBar != null) _accentBar.color = barColor;
            }

            int airPct = Mathf.Clamp(Mathf.RoundToInt(suit.AirSupply), 0, 100);
            int sealTenths = leaking ? Mathf.Max(0, Mathf.CeilToInt(suit.LeakRemaining * 10f)) : -1;
            if (airPct != _lastAirPct || sealTenths != _lastSealTenths || leaking != _lastLeaking)
            {
                _lastAirPct = airPct;
                _lastSealTenths = sealTenths;
                _lastLeaking = leaking;
                if (_airLabel != null)
                {
                    _airLabel.text = leaking
                        ? string.Concat("SEAL ", (sealTenths / 10).ToString(), ".", (sealTenths % 10).ToString(), "s")
                        : string.Concat("O2  ", airPct.ToString(), "%");
                    _airLabel.color = low ? AlertColor : leaking ? WarnColor : TextColor;
                }
            }

            int kpaTenths = Mathf.Max(0, Mathf.RoundToInt(suit.AmbientPressureKpa * 10f));
            if (kpaTenths != _lastKpaTenths)
            {
                _lastKpaTenths = kpaTenths;
                if (_pressureLabel != null)
                {
                    _pressureLabel.text = kpaTenths >= 1000
                        ? string.Concat((kpaTenths / 10).ToString(), " kPa")
                        : string.Concat((kpaTenths / 10).ToString(), ".", (kpaTenths % 10).ToString(), " kPa");
                    _pressureLabel.color = kpaTenths < 50 ? WarnColor : DimColor;
                }
            }

            int tempC = Mathf.RoundToInt(suit.AmbientTemperatureC);
            if (tempC != _lastTempC)
            {
                _lastTempC = tempC;
                if (_tempLabel != null)
                {
                    _tempLabel.text = tempC > 0
                        ? string.Concat("+", tempC.ToString(), "\u00b0C")
                        : string.Concat(tempC.ToString(), "\u00b0C");
                }
            }
        }

        private void UpdateVisorDrops(LR2Suit suit, float dt)
        {
            if (_visorRoot == null) return;
            float fog = suit.VisorFog;
            float gravGlide = Mathf.Sqrt(Mathf.Clamp(LR2World.GravityScale, 0.08f, 2f));
            float t = Time.unscaledTime;

            for (int i = 0; i < DropCount; i++)
            {
                ref var d = ref _drops[i];
                if (d.image == null) continue;

                // Subtle rim droplets thicken with heavy breath or airlock temp change and slowly slide under gravity
                float wave = 0.65f + 0.35f * Mathf.Sin(t * 0.7f + d.phase);
                float targetAlpha = Mathf.Clamp01(0.08f + fog * 0.42f) * wave;
                d.alpha = Mathf.MoveTowards(d.alpha, targetAlpha, dt * (targetAlpha > d.alpha ? 0.45f : 0.22f));

                if (d.alpha > 0.14f)
                {
                    d.y -= d.speed * gravGlide * (0.4f + fog) * dt;
                    if (d.y < 0.02f)
                    {
                        d.y = Mathf.Clamp(d.baseY + 0.18f, 0.15f, 0.96f);
                        d.alpha *= 0.2f;
                    }
                    d.rt.anchorMin = d.rt.anchorMax = new Vector2(d.x, d.y);
                }
                d.image.color = new Color(0.84f, 0.93f, 1f, d.alpha);
            }
        }

        private static TMP_Text CloneLabel(TMP_Text template, Transform parent, string name, Vector2 pos, Vector2 size,
            float fontSize, TextAlignmentOptions align, Color color)
        {
            var t = Object.Instantiate(template, parent);
            t.name = name;
            // the health number carries the armour plate and its number as children: the copy does not want them
            foreach (Transform child in t.transform) { child.gameObject.SetActive(false); Object.Destroy(child.gameObject); }
            t.text = "";
            t.fontSize = fontSize;
            t.enableAutoSizing = false;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return t;
        }

        private static Image MakeImage(string name, Transform parent, Sprite sprite, Color color,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static float Frac(float v) => v - Mathf.Floor(v);

        /// <summary>Procedural refractive-style visor droplet sprite (dark rim, upper highlight glint, soft lower arc).</summary>
        private static Sprite GetDropSprite()
        {
            if (_dropSprite != null) return _dropSprite;
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "LR2_SuitVisorDrop"
            };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S * 2f - 1f;
                float v = (y + 0.5f) / S * 2f - 1f;
                // Slightly teardrop-tapered upper lobe
                float taper = v > 0f ? 1f + 0.22f * v : 1f;
                float r = Mathf.Sqrt(u * u * taper * taper + v * v);
                float edge = Mathf.Clamp01((0.94f - r) / 0.14f);
                if (edge <= 0.001f) { px[y * S + x] = new Color32(0, 0, 0, 0); continue; }

                // Thin dark rim + bright upper-left specular dot + soft refracted lower crescent
                float rim = Mathf.Clamp01((r - 0.72f) / 0.22f);
                float spec = Mathf.Exp(-((u + 0.28f) * (u + 0.28f) + (v - 0.32f) * (v - 0.32f)) * 18f);
                float lower = Mathf.Clamp01((-v - 0.2f) * 1.4f) * (1f - rim);
                float lum = Mathf.Clamp01(0.55f - 0.35f * rim + 0.55f * spec + 0.35f * lower);
                float alpha = edge * Mathf.Clamp01(0.24f + 0.52f * rim + 0.65f * spec + 0.25f * lower);
                byte c = (byte)Mathf.RoundToInt(lum * 255f);
                px[y * S + x] = new Color32(c, c, (byte)Mathf.Min(255, c + 12), (byte)Mathf.RoundToInt(alpha * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _dropSprite = Sprite.Create(tex, new Rect(0f, 0f, S, S), new Vector2(0.5f, 0.5f), 100f);
            return _dropSprite;
        }
    }
}
