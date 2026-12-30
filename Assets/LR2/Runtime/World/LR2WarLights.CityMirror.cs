using System.Collections.Generic;
using LR2.Core;
using LR2.World.City;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2WarLights
    {
        /// <summary>B426: what the wet streets of Manhattan mirror. A lamp over wet asphalt stands in it as a long broken streak toward the eye:
        /// the ray traced mirrors know nothing of lamps (they are lights, not things) and of flames. For each light one place on the ground
        /// where its picture stands; whether the light is seen from there is asked a few times a second. Weak from above, strong along the road
        /// (Fresnel), longer the flatter one looks. Gone when the street is dry. <c>-lr2CityMirror</c> scales it, 0 = off.</summary>
        internal static bool MirrorsOff;
        private sealed class Mirror : Thing
        {
            private sealed class Source
            {
                public Vector3 at, home; public Color colour; public float wide, high; public Lamp lamp; public Transform on;
                public bool open; public float ground, shown;
            }
            private readonly List<Source> _all = new List<Source>();
            private int _ask;
            private static float? s_gain;
            private static float Gain => s_gain ??= LR2RunFlags.Number("-lr2CityMirror", 1f);

            public void Add(Vector3 at, Color colour, float wide, float high, Lamp lamp = null, Transform on = null) =>
                _all.Add(new Source { at = at, colour = colour, wide = wide, high = high, lamp = lamp, on = on, home = on != null ? on.position : default });

            private static bool Place(Vector3 eye, Vector3 at, float ground, out Vector3 p, out float far)
            {
                float a = eye.y - ground, b = at.y - ground; p = default; far = 0f;
                if (a < 0.3f || b < 0.3f) return false;
                p = Vector3.Lerp(new Vector3(eye.x, ground, eye.z), new Vector3(at.x, ground, at.z), a / (a + b));
                far = Mathf.Sqrt((at.x - eye.x) * (at.x - eye.x) + (at.z - eye.z) * (at.z - eye.z));
                return true;
            }

            public override void Draw(Runner r, float t, float dt)
            {
                var weather = WeatherSystem.Instance;
                float wet = weather != null ? Mathf.Clamp01((weather.Wetness - 0.35f) / 0.5f) : 0f;
                if (MirrorsOff || wet <= 0f || Gain <= 0f || _all.Count == 0 || r.Eye.y < -0.5f) return;
                for (int i = 0; i < 5; i++)
                {
                    _ask = (_ask + 1) % _all.Count; var s = _all[_ask]; s.open = false;
                    if (!Place(r.Eye, s.at, s.ground, out var p, out float far) || far > 110f) continue;
                    if (!Physics.Raycast(p + Vector3.up * 1.6f, Vector3.down, out var hit, 2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.98f || hit.point.y > 0.4f) continue;
                    s.ground = hit.point.y;
                    Vector3 from = hit.point + Vector3.up * 0.06f, to = s.at - from; float d = to.magnitude;
                    s.open = !Physics.Raycast(from, to / d, Mathf.Max(0.1f, d - 1.2f), LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                }
                foreach (var s in _all)
                {
                    s.shown = Mathf.MoveTowards(s.shown, s.open ? 1f : 0f, dt * 4f);
                    if (s.shown <= 0f || !Place(r.Eye, s.at, s.ground, out var p, out float far)) continue;
                    if (s.on != null && (!s.on.gameObject.activeInHierarchy || (s.on.position - s.home).sqrMagnitude > 0.25f)) continue;
                    Vector3 away = p - r.Eye; if (Vector3.Dot(away, r.Ahead) < 0f) continue;
                    float rise = r.Eye.y + s.at.y - 2f * s.ground, slope = rise / Mathf.Sqrt(rise * rise + far * far);
                    float back = 1f - slope; back *= back * back * back * back;
                    float k = Gain * wet * s.shown * (s.lamp != null ? s.lamp.level : 1f) * (0.02f + 0.98f * back) * 4.5f * Mathf.Clamp01(far / 6f);
                    if (k < 0.01f) continue;
                    float near = away.magnitude, part = near / Mathf.Max(0.1f, near + (s.at - p).magnitude);
                    away.y = 0f; Vector3 along = away.normalized, side = new Vector3(along.z, 0f, -along.x);
                    // the film is uneven by a few degrees: along the road that is metres, across it a hand
                    float eye = r.Eye.y - s.ground, half = Mathf.Min(0.42f * near, 0.075f * eye / (slope * slope) + s.high * 0.5f * part / Mathf.Max(0.12f, slope)), broad = s.wide * 0.5f * part + 0.022f * near;
                    // broken by the grain of the road: pieces that stay where they are in the street while the streak wanders with the eye
                    const int Pieces = 9; float step = 2f * half / Pieces;
                    for (int i = 0; i < Pieces; i++)
                    {
                        float u = (i + 0.5f) / Pieces * 2f - 1f; Vector3 q = p + along * (u * half); q.y = s.ground + 0.035f;
                        float grain = Mathf.PerlinNoise(q.x * 1.7f + 40f, q.z * 1.7f + 40f), fine = Mathf.PerlinNoise(q.x * 5.3f + 9f, q.z * 5.3f + 70f);
                        float level = k * Mathf.Exp(-2.2f * u * u) * 0.62f * Mathf.Clamp01(1.3f * grain + 0.12f) * (0.65f + 0.7f * fine);
                        if (level < 0.008f) continue;
                        q += side * ((fine - 0.5f) * broad * 0.5f);
                        r.Ground(q, side * (broad * (0.7f + 0.7f * grain)), along * (step * 1.6f), s.colour * (level * r.Dark), Glow);
                    }
                }
            }
        }
    }
}
