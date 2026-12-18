using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    public enum ShadowUpdateMode { EveryFrame = 0, OnEnable = 1, OnDemand = 2 }

    /// <summary>
    /// What the game wants from a light beyond Unity's own settings: the size of the sun's disc, and the distances from the camera at which a
    /// lamp and its shadow fade out. URP has no such distances, so <see cref="LR2LightFade"/> applies them for every camera.
    /// </summary>
    [DisallowMultipleComponent, ExecuteAlways, RequireComponent(typeof(Light)), AddComponentMenu("LR2/Light Data")]
    public sealed class LR2LightData : MonoBehaviour
    {
        [Serializable]
        private struct ShadowSize
        {
            public int m_Override;
            public bool m_UseOverride;
            public int m_Level;
        }

        [SerializeField, Tooltip("Size of the sun's disc in degrees. Decides how soft its shadows get with distance.")] private float m_AngularDiameter = 0.5f;
        [SerializeField, Tooltip("Metres from the camera at which the light is gone.")] private float m_FadeDistance = 10000f;
        [SerializeField, Tooltip("Metres from the camera at which the shadow is gone.")] private float m_ShadowFadeDistance = 10000f;
        [SerializeField, Range(0f, 1f)] private float m_ShadowDimmer = 1f;
        [SerializeField, Range(0f, 16f)] private float m_VolumetricDimmer = 1f;
        [SerializeField] private float m_ShadowNearPlane = 0.1f;
        [SerializeField] private ShadowSize m_ShadowResolution = new ShadowSize { m_Override = 512, m_UseOverride = true };
        [SerializeField] private bool m_UseScreenSpaceShadows;
        [SerializeField] private bool m_UseRayTracedShadows;
        [SerializeField] private ShadowUpdateMode m_ShadowUpdateMode = ShadowUpdateMode.EveryFrame;

        private Light _light;
        private UniversalAdditionalLightData _urp;

        internal static readonly List<LR2LightData> All = new List<LR2LightData>(128);

        public Light Light => _light != null || TryGetComponent(out _light) ? _light : null;
        public float angularDiameter { get => m_AngularDiameter; set { m_AngularDiameter = value; Push(); } }
        public float fadeDistance { get => m_FadeDistance; set => m_FadeDistance = value; }
        public float shadowFadeDistance { get => m_ShadowFadeDistance; set => m_ShadowFadeDistance = value; }
        public float shadowDimmer { get => m_ShadowDimmer; set { m_ShadowDimmer = value; Push(); } }
        public float volumetricDimmer { get => m_VolumetricDimmer; set { m_VolumetricDimmer = value; Push(); } }
        public float shadowNearPlane { get => m_ShadowNearPlane; set { m_ShadowNearPlane = value; Push(); } }
        public ShadowUpdateMode shadowUpdateMode { get => m_ShadowUpdateMode; set => m_ShadowUpdateMode = value; }
        public bool useScreenSpaceShadows { get => m_UseScreenSpaceShadows; set => m_UseScreenSpaceShadows = value; }
        public bool useRayTracedShadows { get => m_UseRayTracedShadows; set => m_UseRayTracedShadows = value; }

        public void EnableShadows(bool on) { if (Light != null) _light.shadows = on ? LightShadows.Soft : LightShadows.None; }
        public void SetShadowResolutionOverride(bool on) { m_ShadowResolution.m_UseOverride = on; Push(); }
        public void SetShadowResolution(int pixels) { m_ShadowResolution.m_Override = pixels; Push(); }

        private void OnEnable() { if (!All.Contains(this)) All.Add(this); Push(); }
        private void OnDisable() { All.Remove(this); }
        private void OnValidate() { if (isActiveAndEnabled) Push(); }

        // the size of the sun's disc has no public setter in URP, and the shadow size may only be set in play mode; the saved fields can be
        // filled like the inspector does it
        [Serializable]
        private struct SunPart { public float m_SoftShadowAngularDiameter; }
        [Serializable]
        private struct LampPart { public int m_AdditionalLightsShadowResolutionTier; }

        internal void Push()
        {
            if (Light == null) return;
            if (_urp == null && !TryGetComponent(out _urp)) _urp = gameObject.AddComponent<UniversalAdditionalLightData>();
            if (_urp == null) return;
            _light.shadowNearPlane = Mathf.Max(0.01f, m_ShadowNearPlane);
            _light.shadowStrength = Mathf.Clamp01(m_ShadowDimmer);
            _urp.softShadowQuality = SoftShadowQuality.UsePipelineSettings;
            _urp.volumetricMultiplier = m_VolumetricDimmer;
            if (_light.type == LightType.Directional)
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(new SunPart { m_SoftShadowAngularDiameter = Mathf.Max(0.05f, m_AngularDiameter) }), _urp);
            else if (m_ShadowResolution.m_UseOverride)
            {
                int p = Mathf.Clamp(m_ShadowResolution.m_Override, 128, 2048);
                int custom = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierCustom;
                if (Application.isPlaying) _urp.additionalLightsShadowResolutionTier = custom;
                else if (_urp.additionalLightsShadowResolutionTier != custom)
                    JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(new LampPart { m_AdditionalLightsShadowResolutionTier = custom }), _urp);
                _light.shadowCustomResolution = p;
            }
        }
    }

    /// <summary>
    /// Dims lamps and their shadows with the distance from the camera that is being drawn, and puts the values back afterwards. Without it
    /// every lamp of a map would be calculated all the time.
    /// </summary>
    internal static class LR2LightFade
    {
        private struct Saved { public Light light; public float intensity, strength; public LightShadows shadows; public bool enabled; }
        private static readonly List<Saved> s_saved = new List<Saved>(128);

        internal static void Begin(Camera camera)
        {
            if (s_saved.Count > 0) End();
            var kind = camera.cameraType;
            if (kind == CameraType.Preview) return;
            // a reflection probe or an overview picture sees the whole map at once: there the lamps stay on
            bool near = kind != CameraType.Reflection;
            Vector3 eye = camera.transform.position;
            var all = LR2LightData.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var d = all[i];
                if (d == null) { all.RemoveAt(i); continue; }
                var l = d.Light;
                if (l == null || !l.isActiveAndEnabled || l.type == LightType.Directional) continue;
                float dist = Vector3.Distance(eye, l.transform.position);
                float light = near ? Fade(dist, d.fadeDistance) : 1f;
                float shadow = l.shadows == LightShadows.None ? 1f : near ? Fade(dist, d.shadowFadeDistance) : 0f;
                if (light >= 1f && shadow >= 1f) continue;
                s_saved.Add(new Saved { light = l, intensity = l.intensity, strength = l.shadowStrength, shadows = l.shadows, enabled = l.enabled });
                if (light <= 0f) { l.enabled = false; continue; }
                if (light < 1f) l.intensity *= light;
                if (shadow <= 0f) l.shadows = LightShadows.None;
                else if (shadow < 1f) l.shadowStrength *= shadow;
            }
        }

        internal static void End()
        {
            for (int i = 0; i < s_saved.Count; i++)
            {
                var s = s_saved[i];
                if (s.light == null) continue;
                s.light.intensity = s.intensity;
                s.light.shadowStrength = s.strength;
                if (s.light.shadows != s.shadows) s.light.shadows = s.shadows;
                if (s.light.enabled != s.enabled) s.light.enabled = s.enabled;
            }
            s_saved.Clear();
        }

        // gone at the distance, full at nine tenths of it
        private static float Fade(float distance, float gone) => 1f - Mathf.Clamp01((distance - 0.9f * gone) / Mathf.Max(0.01f, 0.1f * gone));
    }
}
