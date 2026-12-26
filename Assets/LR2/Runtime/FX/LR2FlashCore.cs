using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// The burning gas right at the muzzle: one hot lump and two smaller ones ahead of it, a different picture, size and turn on
    /// every shot, gone in two or three frames. The flash of the prefab showed from the side as the same thin V each time. One
    /// particle system for every gun in the scene, world space; its own number sequence.
    /// </summary>
    public static class LR2FlashCore
    {
        private static ParticleSystem s_ps, s_star;
        private static readonly System.Random Rnd = new System.Random(5113);

        private static float R(float a, float b) => a + (b - a) * (float)Rnd.NextDouble();

        public static void Emit(Transform muzzle, float size)
        {
            if (muzzle == null) return;
            if (s_ps == null && !Make()) return;      // made again after a change of map
            Vector3 fwd = muzzle.forward, side = muzzle.right, up = muzzle.up;
            Send(muzzle.position + fwd * R(0.03f, 0.06f), R(0.10f, 0.19f) * size, new Color(1f, 0.93f, 0.76f, 1f));
            for (int i = 0; i < 2; i++)
                // small and close to the muzzle: apart from it they read as two orange balls hanging in the air
                Send(muzzle.position + fwd * R(0.045f, 0.075f) + side * R(-0.015f, 0.015f) + up * R(-0.01f, 0.018f), R(0.03f, 0.06f) * size,
                    new Color(1f, 0.62f, 0.28f, 0.8f));
            if (s_star == null) return;
            // the points of the star: five or six short tongues of unequal length, a new set on every shot
            int points = 5 + Rnd.Next(2);
            float turn = R(0f, 6.283f);
            for (int i = 0; i < points; i++)
            {
                float a = turn + (i + R(-0.3f, 0.3f)) * 6.283f / points;
                Vector3 dir = ((side * Mathf.Cos(a) + up * Mathf.Sin(a)) + fwd * R(0.3f, 1.3f)).normalized;
                float wide = R(0.018f, 0.032f) * size, reach = wide * 1.6f;
                var ep = new ParticleSystem.EmitParams
                {
                    position = muzzle.position + fwd * 0.04f + dir * reach, velocity = dir * 0.05f, startSize = wide, startColor = new Color(1f, 0.8f, 0.48f, 1f),
                    startLifetime = R(0.036f, 0.048f), randomSeed = (uint)Rnd.Next(1, int.MaxValue), applyShapeToPosition = false,
                };
                s_star.Emit(ep, 1);
            }
        }

        private static void Send(Vector3 at, float size, Color color)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = at, velocity = Vector3.zero, startSize = size, startColor = color, startLifetime = R(0.036f, 0.052f),     // shorter and a frame of 33 ms would never show it
                rotation = R(0f, 360f), randomSeed = (uint)Rnd.Next(1, int.MaxValue), applyShapeToPosition = false,
            };
            s_ps.Emit(ep, 1);
        }

        /// <summary>Soft glows drawn out along their own direction: the points of the star.</summary>
        private static ParticleSystem Star(Material glow)
        {
            var go = new GameObject("[LR2 Flash Star]");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = 5114u;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = 160;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = glow;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 3.6f;
            r.velocityScale = 0f;
            r.cameraVelocityScale = 0f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 0.15f;
            ps.Play();
            return ps;
        }

        private static bool Make()
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.fire == null) return false;
            var go = new GameObject("[LR2 Flash Core]");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = 5113u;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = 96;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            LR2FxLibrary.ApplyFlipbook(ps, lib.fireTiles);
            // only the young, white-hot pictures of the sheet, one per lump: played through, a single frame of 33 ms showed
            // the last ones, which are brown smoke
            var sheet = ps.textureSheetAnimation;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0.02f, 0.22f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = lib.fire;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 0.3f;      // never a wall of light in front of an eye
            ps.Play();
            s_ps = ps;
            if (lib.fireGlow != null) s_star = Star(lib.fireGlow);
            return true;
        }
    }
}
