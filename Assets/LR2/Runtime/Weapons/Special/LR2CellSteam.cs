using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Weapons.Special
{
    /// <summary>
    /// 1 January: the short jet of steam when a hot power cell is twisted out of its well. Thin, fast and gone within a third of a second;
    /// it blows to the side of the gun, never into the view. One particle system for all guns, lit by the place (LR2/ParticleLit), no
    /// allocation when it blows.
    /// </summary>
    internal static class LR2CellSteam
    {
        private static ParticleSystem s_jet;
        private static uint s_seed = 41;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_jet = null;

        private static float R(float a, float b)        // its own dice: the game's random numbers stay as they were
        {
            s_seed = s_seed * 1664525u + 1013904223u;
            return a + (b - a) * ((s_seed >> 8) / 16777216f);
        }

        public static void Jet(Vector3 at, Vector3 way, float much)
        {
            if (s_jet == null && !Build()) return;
            way.Normalize();
            Vector3 side = Vector3.Cross(way, Mathf.Abs(way.y) < 0.9f ? Vector3.up : Vector3.right).normalized, up = Vector3.Cross(way, side);
            int n = Mathf.RoundToInt(30f * much);
            for (int i = 0; i < n; i++)
            {
                float a = R(0f, 6.283f), open = R(0f, 0.16f), fast = R(1.2f, 4.6f) * (0.7f + 0.3f * much);
                var p = new ParticleSystem.EmitParams
                {
                    position = at + way * R(0f, 0.05f),
                    velocity = (way + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * open) * fast,
                    startLifetime = R(0.14f, 0.34f),
                    startSize = R(0.012f, 0.026f),
                    startColor = new Color(0.92f, 0.95f, 1f, R(0.10f, 0.26f)),
                };
                s_jet.Emit(p, 1);
            }
        }

        private static bool Build()
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null || !LR2WeaponFxSettings.Enabled) return false;
            LR2ParticleLightSync.Ensure();
            var go = new GameObject("[LR2 cell steam]");
            Object.DontDestroyOnLoad(go);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 220;
            main.gravityModifier = -0.02f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 0.35f;
            limit.dampen = 0.16f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 9f), new Keyframe(0.4f, 3.4f, 4f, 4f), new Keyframe(1f, 5f, 2f, 0f)));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.35f), new GradientAlphaKey(0f, 1f) });
            color.color = g;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = Mathf.Max(1, lib.smokeLitTiles.x);
            sheet.numTilesY = Mathf.Max(1, lib.smokeLitTiles.y);
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lib.smokeLit;
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = 1.2f;
            pr.velocityScale = 0.02f;
            pr.cameraVelocityScale = 0f;
            pr.maxParticleSize = 0.6f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            ps.Play();
            s_jet = ps;
            return true;
        }
    }
}
