using System.Collections.Generic;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// B334 (user 12-19: "Make the gun more reflective and also make it change color based on the light bouncing on it"). Two parts, for
    /// the local player's item in hand only:
    /// <list type="bullet">
    /// <item>Sheen: the item's Lit materials are swapped once for copies with a higher, tighter smoothness (shared copies, one per source
    /// material), so lamps and the sky show as sharp highlights along the receiver and rail.</item>
    /// <item>Colour pickup: every 0.1 s the lamps and fires near the gun are summed as light arriving at the gun (candela over distance
    /// squared, spot cone, range fade, a line-of-sight check for the strongest few). One small light that touches only the gun (its own
    /// light layer, no shadows, no fog) sits on the side of that light and gives the gun <see cref="Pickup"/> times what arrives, in its
    /// colour. Walk under a red lamp and the metal goes red; pass a cyan tube and the highlights go cyan.</item>
    /// </list>
    /// <c>-lr2NoGunSheen</c> turns both off; <c>-lr2GunPickup X</c> scales the colour pickup (default 1.8, 0 off).
    /// </summary>
    public sealed class LR2GunLightPickup : MonoBehaviour
    {
        private const uint GunLayer = 1u << 7;                 // "Light Layer 7": nothing else in the game uses it
        private const float ScanEvery = 1.5f, SumEvery = 0.1f, Reach = 28f, LightOffset = 0.5f, LightRange = 1.4f;
        private const float MinDistance = 0.75f, MaxCandela = 4000f, Follow = 7f;
        private const int Blockers = 4;

        public static LR2GunLightPickup Instance { get; private set; }
        public static readonly bool Enabled = !LR2RunFlags.HasFlag("-lr2NoGunSheen");
        public static float Pickup { get; private set; } = 1.8f;

        private static readonly Dictionary<Material, Material> s_sheen = new Dictionary<Material, Material>();
        private static readonly HashSet<Material> s_copies = new HashSet<Material>();

        private readonly List<Light> _lights = new List<Light>(128);
        private readonly HashSet<Renderer> _done = new HashSet<Renderer>();
        private readonly List<(Light l, float e, Vector3 dir, Color c)> _hits = new List<(Light, float, Vector3, Color)>(32);
        private Light _fill;
        private HDAdditionalLightData _fillData;
        private LR2Item _item;
        private Transform _owner;
        private float _nextScan, _nextSum;
        private Vector3 _dirTarget = Vector3.up, _dir = Vector3.up;
        private Color _colTarget = Color.black, _col = Color.black;     // linear colour x candela at the fill light

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; s_sheen.Clear(); s_copies.Clear(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null || !Enabled) return;
            Pickup = Mathf.Max(0f, LR2RunFlags.Number("-lr2GunPickup", 1.8f));
            var go = new GameObject("[LR2 Gun Light Pickup]") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LR2GunLightPickup>();
            Debug.Log($"[LR2] Gun sheen and light pickup: on (pickup {Pickup:0.##})");
        }

        private void Awake()
        {
            var lg = new GameObject("Gun Fill");
            lg.transform.SetParent(transform, false);
            _fill = lg.AddComponent<Light>();
            _fill.type = LightType.Point;
            _fill.range = LightRange;
            _fill.shadows = LightShadows.None;
            _fill.lightUnit = LightUnit.Candela;
            _fill.intensity = 0f;
            _fill.enabled = false;
            _fillData = lg.AddComponent<HDAdditionalLightData>();
            _fillData.affectsVolumetric = false;
            _fillData.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)GunLayer;
        }

        private void LateUpdate()
        {
            var item = CurrentItem();
            if (item != _item)
            {
                _item = item;
                if (item != null) Dress(item);
                _col = _colTarget = Color.black;
            }
            if (item == null || Pickup <= 0f || !item.isActiveAndEnabled) { _fill.enabled = false; return; }

            Vector3 gun = item.transform.position;
            if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + ScanEvery; Scan(); }
            if (Time.unscaledTime >= _nextSum) { _nextSum = Time.unscaledTime + SumEvery; Sum(gun); }

            float k = 1f - Mathf.Exp(-Follow * Time.unscaledDeltaTime);
            _col = Color.Lerp(_col, _colTarget, k);
            _dir = Vector3.Slerp(_dir, _dirTarget, k).normalized;
            float cd = Mathf.Max(_col.r, Mathf.Max(_col.g, _col.b));
            _fill.enabled = cd > 0.5f;
            if (!_fill.enabled) return;
            _fill.transform.position = gun + _dir * LightOffset;
            _fill.color = new Color(_col.r / cd, _col.g / cd, _col.b / cd).gamma;
            _fill.intensity = Mathf.Min(cd, MaxCandela);
        }

        private LR2Item CurrentItem()
        {
            var local = Combatant.FindLocalPlayer();
            if (local == null || !local.IsAlive) return null;
            _owner = local.transform;
            var sc = local.GetComponent<SoldierController>();
            return sc != null ? sc.ActiveItem : null;
        }

        // ------------------------------------------------------------------ sheen and light layer

        private void Dress(LR2Item item)
        {
            foreach (var r in item.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !_done.Add(r) || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                r.renderingLayerMask |= GunLayer;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = Sheen(mats[i]);
                    if (m != mats[i]) { mats[i] = m; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        private static Material Sheen(Material src)
        {
            if (src == null || s_copies.Contains(src)) return src;
            if (s_sheen.TryGetValue(src, out var copy) && copy != null) return copy;
            var sh = src.shader;
            bool lit = sh != null && sh.name.EndsWith("/Lit") && (!src.HasProperty("_SurfaceType") || src.GetFloat("_SurfaceType") < 0.5f);
            if (!lit) { s_sheen[src] = src; return src; }
            copy = new Material(src) { name = src.name + " (LR2 sheen)", hideFlags = HideFlags.DontSave };
            if (src.HasProperty("_MaskMap") && src.GetTexture("_MaskMap") != null && src.HasProperty("_SmoothnessRemapMax"))
            {
                float lo = src.GetFloat("_SmoothnessRemapMin"), hi = src.GetFloat("_SmoothnessRemapMax");
                float nhi = Mathf.Max(hi, 0.93f);
                copy.SetFloat("_SmoothnessRemapMax", nhi);
                copy.SetFloat("_SmoothnessRemapMin", Mathf.Lerp(lo, nhi, 0.45f));
            }
            else if (src.HasProperty("_Smoothness"))
                copy.SetFloat("_Smoothness", Mathf.Lerp(src.GetFloat("_Smoothness"), 0.95f, 0.55f));
            s_sheen[src] = copy;
            s_copies.Add(copy);
            return copy;
        }

        // ------------------------------------------------------------------ light arriving at the gun

        private void Scan()
        {
            _lights.Clear();
            foreach (var l in FindObjectsByType<Light>())
            {
                if (l == null || l == _fill || l.type == LightType.Directional) continue;
                if (_owner != null && l.transform.IsChildOf(_owner)) continue;      // own torch, muzzle flash, laser spill
                _lights.Add(l);
            }
        }

        private void Sum(Vector3 gun)
        {
            _hits.Clear();
            foreach (var l in _lights)
            {
                if (l == null || !l.isActiveAndEnabled || l.intensity <= 0f) continue;
                Vector3 to = gun - l.transform.position;
                float d = to.magnitude;
                if (d > Reach || d > l.range) continue;
                float cone = 1f;
                if (l.type == LightType.Spot)
                {
                    float ang = Vector3.Angle(l.transform.forward, to);
                    float outer = l.spotAngle * 0.5f, inner = Mathf.Min(outer - 0.5f, l.innerSpotAngle * 0.5f);
                    cone = Mathf.Clamp01((outer - ang) / Mathf.Max(0.5f, outer - inner));
                    if (cone <= 0f) continue;
                }
                else if (l.type != LightType.Point) continue;
                float cd = LightUnitUtils.ConvertIntensity(l, l.intensity, l.lightUnit, LightUnit.Candela);
                float dd = Mathf.Max(d, MinDistance);
                float win = Mathf.Clamp01(1f - Mathf.Pow(d / l.range, 4f));
                float e = cd * cone * win * win / (dd * dd);                              // lux at the gun
                if (e < 0.05f) continue;
                Color c = l.color.linear;
                if (l.useColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature).linear;
                _hits.Add((l, e, -to / Mathf.Max(d, 1e-3f), c));
            }
            _hits.Sort((a, b) => b.e.CompareTo(a.e));
            Color sum = Color.black; Vector3 dir = Vector3.zero;
            for (int i = 0; i < _hits.Count; i++)
            {
                var h = _hits[i];
                if (i < Blockers && Physics.Linecast(gun + h.dir * 0.3f, h.l.transform.position - h.dir * 0.3f, ~0, QueryTriggerInteraction.Ignore))
                    continue;                                                              // behind a wall: no colour from it
                sum += h.c * h.e;
                dir += h.dir * h.e;
            }
            if (dir.sqrMagnitude > 1e-6f) _dirTarget = dir.normalized;
            // candela at LightOffset that gives Pickup x the lux that arrives
            _colTarget = sum * (Pickup * LightOffset * LightOffset);
        }
    }
}
