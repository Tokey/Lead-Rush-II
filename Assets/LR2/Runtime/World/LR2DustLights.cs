using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// 12-23: the lamps, fires and sparks near the dust of a large fall, given to the shader of that dust (LR2/ParticleLit, globals
    /// <c>_LR2NearPos</c>, <c>_LR2NearColor</c>, <c>_LR2NearInfo</c>; only materials with a <c>_LampScale</c> over 0 read them). Particles are not lit by
    /// HDRP here: until now they knew the sun, the sky and the brightest explosion, so on a dark map the dust stayed black round a
    /// burning drum. At most eight, chosen again three times a second; a lamp behind a wall counts less. The lamp of the lightning is one of them.
    /// </summary>
    internal static class LR2DustLights
    {
        private const int Most = 8;
        private const float Reach = 30f, LookEvery = 0.35f;

        private struct One { public Light light; public float share, wants, score; }

        private static readonly int PosId = Shader.PropertyToID("_LR2NearPos"), ColorId = Shader.PropertyToID("_LR2NearColor"), InfoId = Shader.PropertyToID("_LR2NearInfo");
        private static readonly Vector4[] s_pos = new Vector4[Most], s_color = new Vector4[Most];
        private static readonly List<Light> s_map = new List<Light>(64), s_own = new List<Light>(4), s_more = new List<Light>(32);
        private static readonly List<One> s_near = new List<One>(Most);
        private static readonly List<(Light light, float score)> s_sort = new List<(Light, float)>(64);
        private static readonly System.Comparison<(Light light, float score)> s_by = (a, b) => b.score.CompareTo(a.score);
        private static float s_nextLook;
        private static bool s_on;
        private static int s_held = -10, s_ticked = -10;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetStatics() { s_map.Clear(); s_own.Clear(); s_more.Clear(); s_near.Clear(); s_on = false; s_nextLook = 0f; s_held = s_ticked = -10; Shader.SetGlobalVector(InfoId, Vector4.zero); }

        public static string Describe() => $"{s_near.Count} lamps in the dust of {s_map.Count}";

        /// <summary>The lamps of the map, once, some seconds after it was loaded.</summary>
        public static void Find()
        {
            s_map.Clear();
            s_near.Clear();
            foreach (var l in Object.FindObjectsByType<Light>())
            {
                if (!l.enabled || l.intensity <= 0f || (l.type != LightType.Point && l.type != LightType.Spot) || l == LR2StormFx.Lamp || s_own.Contains(l) || s_more.Contains(l)) continue;
                if (l.TryGetComponent(out HDAdditionalLightData hd) && !hd.affectsVolumetric || l.GetComponentInParent<Combatant>() != null) continue;
                s_map.Add(l);
            }
        }

        /// <summary>A lamp that comes with the fall itself (the fire at its top, a torn cable).</summary>
        public static void Own(Light l) { s_own.RemoveAll(o => o == null); s_own.Add(l); }

        /// <summary>A lamp made at run time that is no part of a fall or blast (the war lamps): it counts as a lamp of the map, so a
        /// wall dims it.</summary>
        public static void Also(Light l) { s_more.RemoveAll(o => o == null); s_more.Add(l); }

        /// <summary>In every frame while there is dust; <paramref name="middle"/>: of the dust, on the ground.</summary>
        public static void Tick(Vector3 middle)
        {
            float now = Time.unscaledTime;
            s_ticked = Time.frameCount;
            if (now >= s_nextLook || !s_on) { s_nextLook = now + LookEvery; Look(middle + Vector3.up * 2f, !s_on); }
            int n = 0;
            float step = Time.unscaledDeltaTime / 0.5f;
            for (int i = s_near.Count - 1; i >= 0; i--)
            {
                var o = s_near[i];
                o.share = Mathf.MoveTowards(o.share, o.wants, step);
                s_near[i] = o;
                if (o.light == null || o.share <= 0f && o.wants <= 0f) { s_near.RemoveAt(i); continue; }
                if (n < Most - 1 && o.light.isActiveAndEnabled) Give(n++, o.light, o.share);
            }
            var bolt = LR2StormFx.Lamp;
            if (bolt != null && bolt.isActiveAndEnabled) Give(n++, bolt, 1f);
            Shader.SetGlobalVectorArray(PosId, s_pos);
            Shader.SetGlobalVectorArray(ColorId, s_color);
            Shader.SetGlobalVector(InfoId, new Vector4(n, 0f, 0f, 0f));
            s_on = true;
            s_given = n;
        }

        /// <summary>B420: the fire of a drum keeps the lamps coming to the smoke while it burns, with no fall of dust near. In every frame.</summary>
        public static void Hold(Vector3 middle)
        {
            s_held = Time.frameCount;
            if (s_ticked != Time.frameCount) Tick(middle);
        }

        public static void Release() { s_held = -10; Off(); }

        public static void Off()
        {
            if (!s_on || Time.frameCount - s_held <= 1) return;
            s_on = false;
            s_near.Clear();
            Shader.SetGlobalVector(InfoId, Vector4.zero);
        }

        private static void Give(int n, Light l, float share)
        {
            Vector3 p = l.transform.position;
            Color c = l.color.linear;
            if (l.useColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature);
            float power = l.intensity * share;
            s_pos[n] = new Vector4(p.x, p.y, p.z, l.range);
            s_color[n] = new Vector4(c.r * power, c.g * power, c.b * power, 0f);
        }

        /// <summary>The same lamps for the dust simulation (LR2DustSim), after <paramref name="n"/> of its own; the count of all.</summary>
        internal static int Copy(Vector4[] pos, Vector4[] color, int n)
        {
            for (int i = 0; s_on && i < s_given && n < pos.Length; i++, n++) { pos[n] = s_pos[i]; color[n] = s_color[i]; }
            return n;
        }

        private static int s_given;

        private static void Look(Vector3 middle, bool atOnce)
        {
            s_sort.Clear();
            Score(s_own, middle, 4f);
            Score(s_map, middle, 1f);
            Score(s_more, middle, 1f);
            s_sort.Sort(s_by);
            for (int i = 0; i < s_near.Count; i++) { var o = s_near[i]; o.wants = 0f; s_near[i] = o; }
            for (int i = 0, taken = 0; i < s_sort.Count && taken < Most - 1; i++, taken++)
            {
                var l = s_sort[i].light;
                // is its light in the open, and does it get to the middle of the dust
                Vector3 p = l.transform.position, to = middle - p;
                float far = to.magnitude;
                Vector3 way = to / Mathf.Max(0.01f, far), from = p + way * Mathf.Min(0.35f, far * 0.5f);
                bool open = !Physics.Raycast(from, way, Mathf.Min(4f, far), LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                bool over = !Physics.Linecast(from, middle + Vector3.up * 1.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                float share = s_own.Contains(l) ? 1f : (open ? 0.6f : 0.12f) + (over ? 0.4f : 0f);
                int at = s_near.FindIndex(o => o.light == l);
                if (at >= 0) { var o = s_near[at]; o.wants = share; s_near[at] = o; }
                else s_near.Add(new One { light = l, wants = share, share = atOnce ? share : 0f });
            }
        }

        /// <summary>The light of the lamps and fires at one place, in lux, without their colour (the blood of a hit: once for each hit, at
        /// most four rays). A lamp behind a wall gives nothing.</summary>
        internal static float LuxAt(Vector3 at)
        {
            s_sort.Clear();
            Lux(s_map, at);
            Lux(s_more, at);
            Lux(s_own, at);
            s_sort.Sort(s_by);
            float sum = 0f;
            for (int i = 0; i < s_sort.Count && i < 4; i++)
            {
                Vector3 p = s_sort[i].light.transform.position, way = at - p;
                float far = way.magnitude;
                if (far < 0.7f || !Physics.Raycast(p + way / far * 0.35f, way / far, far - 0.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) sum += s_sort[i].score;
            }
            s_sort.Clear();
            return sum;
        }

        private static void Lux(List<Light> of, Vector3 at)
        {
            foreach (var l in of)
            {
                if (l == null || !l.isActiveAndEnabled) continue;
                Vector3 to = at - l.transform.position;
                float d2 = to.sqrMagnitude, r2 = l.range * l.range;
                if (d2 >= r2 || l.type == LightType.Spot && Vector3.Angle(l.transform.forward, to) > l.spotAngle * 0.5f) continue;
                float window = 1f - d2 * d2 / (r2 * r2);
                Color c = l.color.linear;
                if (l.useColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature);
                s_sort.Add((l, l.intensity * c.r * window * window / (d2 + 0.5f)));       // red is what blood gives back
            }
        }

        private static void Score(List<Light> of, Vector3 middle, float gain)
        {
            foreach (var l in of)
            {
                if (l == null || !l.isActiveAndEnabled) continue;
                float d2 = (l.transform.position - middle).sqrMagnitude, r = Reach + l.range * 0.5f;
                if (d2 < r * r) s_sort.Add((l, gain * l.intensity * l.range / (d2 + 25f)));
            }
        }
    }
}
