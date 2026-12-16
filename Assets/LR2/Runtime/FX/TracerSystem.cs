using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>Fast streak of light travelling along a bullet path.</summary>

    public static class TracerSystem
    {
        /// <param name="muzzle">Optional: the streak starts from this transform every frame, so it moves with the shooter.</param>
        /// <param name="path">B273: how the path of the round bends; the streak follows it.</param>
        /// <param name="own">The round of the player who is looking: nothing burns in front of the sight.</param>
        public static void Spawn(Vector3 from, Vector3 to, bool? isFriendlyTeam = null, Transform muzzle = null, BulletPath path = default, bool own = false)
        {
            if ((to - from).sqrMagnitude < 2.25f) return;
            if (LR2TracerFx.Launch(from, to, isFriendlyTeam, muzzle, path, own)) return;
            var lib = SurfaceLibrary.Instance;
            if (lib == null || lib.tracerPrefab == null) return;
            var tracer = LR2Pool.Spawn(lib.tracerPrefab, from, Quaternion.identity);
            var t = tracer != null ? tracer.GetComponent<Tracer>() : null;
            if (t != null) t.Launch(from, to, isFriendlyTeam, muzzle);
        }
    }
}
