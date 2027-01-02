using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// 12-29 (B423): a blast a few metres from the eye. A storm grenade turned hands and gun into a flat white cut-out and then left the view
    /// nearly black. Three causes: the flash of 9 million lumen 3 m away, the eye's exposure closing for it and opening slowly, and a cloud of
    /// unlit black smoke in front of the face. Now the light near the eye is held to a multiple of what the exposure can show (it stays at
    /// full strength for those far off), the exposure does not close further than it stood, embers light the cloud from
    /// inside, and only the smoke between eye and blast is thinned: the cloud itself keeps its mass (12-30, it had become a wisp). <c>-lr2NoNearBlast</c> gives the blast of before.
    /// </summary>
    public static partial class LR2Blast
    {
        public static bool NearEase => s_nearEase ??= !LR2RunFlags.HasFlag("-lr2NoNearBlast");
        private static bool? s_nearEase;

        /// <summary>1 for a blast within 4 m of the nearest eye, 0 from 11 m on.</summary>
        private static float Closeness(Vector3 at) => NearEase ? Mathf.InverseLerp(11f, 4f, Vector3.Distance(at, Eye(at))) : 0f;

        internal static Vector3 Eye(Vector3 at)
        {
            if (LR2ParticleLightSync.HasView) return LR2ParticleLightSync.ViewNear(at);
            var cam = LR2Math.CachedMainCamera();
            return cam != null ? cam.transform.position : at + Vector3.one * 100f;
        }

        // how near the blast is that is being sent out now; the smoke puffs born then are thinned by it (Send)
        private static float s_near;

        /// <summary>How much of the smoke is thinned at birth: some for a blast at the feet, none from 4.5 m on. What drifts within 2 m of the eye fades in the shaders.</summary>
        private static float s_thin;

        // the same as s_near, as far as the smoke needs help to be seen: all of it under a dark sky, next to nothing in the sun, where paler dirt is a white cloud
        private static float s_lift;
        private static float s_dark;
        // broad daylight, at any distance: earth-brown puffs of many shades
        private static float s_sunny;
        // share of the sun that reaches the cloud (the smoke shaders know no shadows): in the shade of a house it is no brighter than the house
        private static float s_sunned = 1f;

        // 01-01 (owner: "glitches"): a blast beside him under a roof by day was a black hole over a third of the picture as soon as the flash was
        // over (the puffs know only a small share of the daylight, and he stood in them). There they are pale brown dust of the floor and the walls.
        // -lr2NoShadeDust: as before
        private static float s_shade;
        private static readonly bool s_shadeDust = !LR2RunFlags.HasFlag("-lr2NoShadeDust");

        private static Color ShadeDust(Color c)
        {
            float v = Mathf.Lerp(0.45f, 0.85f, Mathf.Clamp01((c.r + c.g + c.b) * 1.4f));
            return Color.Lerp(c, new Color(v, v * 0.82f, v * 0.63f, c.a * 0.8f), s_shade);
        }

        /// <summary>Everything the smoke of the next blast needs to know about the eye and the light; 0 puts all of it back.</summary>
        private static void Near(float near, Vector3 at)
        {
            s_near = near;
            s_thin = near > 0f ? Mathf.InverseLerp(4.5f, 2f, Vector3.Distance(at + Vector3.up * 0.45f, Eye(at))) : 0f;
            float day = Mathf.InverseLerp(5000f, 8500f, LR2ParticleLightSync.OpenLux);      // the low sun of Saltworks gives about 9000
            s_sunny = NearEase ? day : 0f;
            // under a dark sky the cloud needs that help at any distance, or it is a black hole in the picture
            s_dark = NearEase ? 1f - day : 0f;
            s_lift = Mathf.Max(near, 0.8f * s_dark);
            s_sunned = 1f;
            s_shade = 0f;
            if (s_sunny <= 0f) return;
            Vector3 sun = LR2ParticleLightSync.ToSun;
            int free = 0;
            for (int i = 0; i < 4; i++)
                if (!Physics.Raycast(at + Vector3.up * (0.3f + 1.1f * i), sun, 60f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) free++;
            // in the shade, and more so under a roof, it needs some of that help still, or it is a black mass against the bright yard
            float open = Ceiling(at) < 1e3f ? 0.35f : 0.8f + 0.2f * free / 4f;
            s_lift = near * (1f - 0.85f * day * open);
            s_sunned = Mathf.Lerp(1f, 0.35f + 0.65f * free / 4f, day);
            if (s_shadeDust) s_shade = day * Mathf.InverseLerp(6f, 3.5f, Vector3.Distance(at + Vector3.up * 0.45f, Eye(at))) * (Ceiling(at) < 1e3f ? 1f : 0.6f * (1f - free / 4f));
        }

        private static void NearDone() { s_near = s_thin = s_lift = s_dark = s_sunny = s_shade = 0f; s_sunned = 1f; }

        private static Color Earth(Color c)
        {
            // no two puffs of the same shade, more dark ones than light ones; brown, as thrown-up earth is
            float shade = Mathf.Lerp(0.5f, 1.2f, Next() * Next()) * Mathf.Lerp(0.75f, 1f, s_sunned);
            return Color.Lerp(c, new Color(c.r * shade, c.g * (shade * 0.79f), c.b * (shade * 0.62f), c.a), s_sunny);
        }
    }
}
