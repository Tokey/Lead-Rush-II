using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// 12-29 (B423): a blast a few metres from the eye. A storm grenade turned hands and gun into a flat white cut-out and then left the view
    /// nearly black. Three causes: the flash of 9 million lumen 3 m away, the eye's exposure closing for it and opening slowly, and a cloud of
    /// unlit black smoke in front of the face. Now the light near the eye is held to a multiple of what the exposure can show (it stays at
    /// full strength for those far off), the exposure does not close further than it stood, the smoke of a near grenade is shorter lived
    /// and thinner, and embers light it from inside. <c>-lr2NoNearBlast</c> gives the blast of before.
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
    }
}
