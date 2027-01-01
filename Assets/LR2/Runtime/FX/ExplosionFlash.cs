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

        // B420: a blast of LR2Blast makes its own light. The flash its caller asks for in the same frame at the same place is left out.
        private static int s_claimFrame = -1;
        private static readonly Vector3[] s_claimAt = new Vector3[4];
        private static int s_claims;
        private static float s_shadowUntil;
        private bool _blast;
        private float _cap = float.MaxValue;
        // B423: lux at the eye a near blast may give, per unit of 2^EV (at EV 10 the screen's white is about 1200 cd/m2)
        private const float EyeLux = 14f;

        public static void Spawn(Vector3 position, Color color, float lumens, float range, float duration)
        {
            if (Time.frameCount == s_claimFrame)
                for (int i = 0; i < s_claims; i++) if ((position - s_claimAt[i]).sqrMagnitude < 4f) return;
            Make(position, color, lumens, range, duration);
        }

        /// <summary>B420: the light of a detonation: full for two frames, then gone within <paramref name="duration"/>, from white to orange.
        /// <paramref name="shadows"/>: asked for one light at a time, near the eye.</summary>
        public static void SpawnBlast(Vector3 position, float lumens, float range, float duration, bool shadows, float charge = 1f)
        {
            var f = Make(position, new Color(1f, 0.86f, 0.64f), lumens, range, duration);
            f._blast = true;
            if (lumens >= 2000000f) LR2.World.LR2HoleLight.Smoke(position, 2.5f, 0.75f, 14f);      // B424: a detonation, not a strike: its smoke shows the light
            // B423: near the eye the light is held to what the exposure can show with form left in hands and gun; the particles
            // still take the whole flash (Push), and from far off nothing is held
            float ev = LR2.World.LR2AimExposure.Read;
            if (LR2Blast.NearEase && ev > 0f)
            {
                float d = Mathf.Max(1.5f, Vector3.Distance(position, LR2Blast.Eye(position)));
                f._cap = EyeLux * charge * Mathf.Pow(2f, ev) * 4f * Mathf.PI * d * d;
                LR2.World.LR2AimExposure.Blast(d);
            }
            f._now = f._lumens;
            f._light.intensity = Mathf.Min(f._now, f._cap);
            if (s_top == null || f._now > s_top._now) { s_top = f; f.Push(); }
            if (shadows && Time.time >= s_shadowUntil && (LR2ParticleLightSync.ViewNear(position) - position).sqrMagnitude < 45f * 45f)
            {
                s_shadowUntil = Time.time + duration;
                var hd = f.GetComponent<HDAdditionalLightData>();
                hd.EnableShadows(true);
                hd.SetShadowResolutionOverride(true);
                hd.SetShadowResolution(512);
                f._light.shadows = LightShadows.Soft;
            }
        }

        /// <summary>From now on in this frame, no second flash at this place.</summary>
        public static void Claim(Vector3 position)
        {
            if (Time.frameCount != s_claimFrame) { s_claimFrame = Time.frameCount; s_claims = 0; }
            if (s_claims < s_claimAt.Length) s_claimAt[s_claims++] = position;
        }

        private static ExplosionFlash Make(Vector3 position, Color color, float lumens, float range, float duration)
        {
            // B424: a detonation or a strike shows through holes, and its smoke stays in the light
            if (lumens > 100000f)
            {
                LR2.World.LR2HoleLight.Flash(position, color, 2.5f, Mathf.Min(duration, 0.35f));
                if (lumens < 2000000f) LR2.World.LR2HoleLight.Smoke(position, 2f, 0.7f, 9f);
            }
            var go = new GameObject("ExplosionFlash");
            go.transform.position = position;
            var f = go.AddComponent<ExplosionFlash>();
            f._light = go.AddComponent<Light>();
            f._light.type = LightType.Point;
            f._light.color = color;
            f._light.range = range;
            f._light.shadows = LightShadows.None;
            f._light.lightUnit = LightUnit.Lumen;
            float glare = LR2.World.Desert.DesertSandstorm.BlastGlare;
            lumens *= glare;
            f._light.intensity = lumens;
            if (!go.TryGetComponent<HDAdditionalLightData>(out var data)) data = go.AddComponent<HDAdditionalLightData>();
            if (glare < 1f) data.volumetricDimmer = 0.3f;       // or the dusty air round it turns into a white wall
            f._start = Time.time;
            f._duration = Mathf.Max(0.05f, duration);
            f._lumens = lumens;
            Destroy(go, duration + 0.05f);
            return f;
        }

        private void Update()
        {
            float k = 1f - Mathf.Clamp01((Time.time - _start) / _duration);
            _now = _lumens * k * k;
            if (_blast)
            {
                float t = Time.time - _start;
                _now = _lumens * k * (t < 0.025f ? 1f : Mathf.Exp(-(t - 0.025f) / 0.045f));
                if (_light != null) _light.color = Color.Lerp(new Color(1f, 0.86f, 0.64f), new Color(1f, 0.46f, 0.14f), t / 0.12f);
            }
            if (_light != null) _light.intensity = Mathf.Min(_now, _cap);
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
            s_claimFrame = -1; s_claims = 0; s_shadowUntil = 0f;
            Shader.SetGlobalVector(FlashPosId, Vector4.zero);
            Shader.SetGlobalVector(FlashColorId, Vector4.zero);
        }
    }
}
