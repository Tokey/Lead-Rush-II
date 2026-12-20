using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>B112: the short HDRP light pulse of an explosion (the Particle Pack's own lights are built-in pipeline).
    /// 12-19: the brightest live flash also lights the lit smoke (LR2/ParticleLit, globals <c>_LR2FlashPos</c> and
    /// <c>_LR2FlashColor</c>). Before, the smoke knew only the sun and the sky: a grenade's flash lit the wall behind its own dark
    /// smoke, and for a few frames the blast was a flat orange slab cut off at the wall's edges (user 12-19: "the grenade fx in this
    /// build looks odd").</summary>
    public class ExplosionFlash : MonoBehaviour
    {
        private static readonly int FlashPosId = Shader.PropertyToID("_LR2FlashPos");
        private static readonly int FlashColorId = Shader.PropertyToID("_LR2FlashColor");
        private static ExplosionFlash s_top;

        private Light _light;
        private float _start, _duration, _lumens, _now;

        public static void Spawn(Vector3 position, Color color, float lumens, float range, float duration)
        {
            var go = new GameObject("ExplosionFlash");
            go.transform.position = position;
            var f = go.AddComponent<ExplosionFlash>();
            f._light = go.AddComponent<Light>();
            f._light.type = LightType.Point;
            f._light.color = color;
            f._light.range = range;
            f._light.shadows = LightShadows.None;
            f._light.lightUnit = LightUnit.Lumen;
            f._light.intensity = lumens;
            if (!go.TryGetComponent<HDAdditionalLightData>(out _)) go.AddComponent<HDAdditionalLightData>();
            f._start = Time.time;
            f._duration = Mathf.Max(0.05f, duration);
            f._lumens = lumens;
            Destroy(go, duration + 0.05f);
        }

        private void Update()
        {
            float k = 1f - Mathf.Clamp01((Time.time - _start) / _duration);
            _now = _lumens * k * k;
            if (_light != null) _light.intensity = _now;
            if (s_top == null || s_top == this || _now > s_top._now) { s_top = this; Push(); }
        }

        private void Push()
        {
            if (_light == null) return;
            Vector3 p = transform.position;
            Shader.SetGlobalVector(FlashPosId, new Vector4(p.x, p.y, p.z, _light.range));
            Color c = _light.color.linear * (_now / (4f * Mathf.PI));       // lumens of a point light -> candela
            Shader.SetGlobalVector(FlashColorId, new Vector4(c.r, c.g, c.b, 0f));
        }

        private void OnDestroy()
        {
            if (s_top != this) return;
            s_top = null;
            Shader.SetGlobalVector(FlashPosId, Vector4.zero);
            Shader.SetGlobalVector(FlashColorId, Vector4.zero);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetStatics()
        {
            s_top = null;
            Shader.SetGlobalVector(FlashPosId, Vector4.zero);
            Shader.SetGlobalVector(FlashColorId, Vector4.zero);
        }
    }
}
