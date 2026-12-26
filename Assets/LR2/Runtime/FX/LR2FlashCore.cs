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
        private static ParticleSystem s_ps;
        private static readonly System.Random Rnd = new System.Random(5113);

        private static float R(float a, float b) => a + (b - a) * (float)Rnd.NextDouble();

        public static void Emit(Transform muzzle, float size)
        {
            if (muzzle == null) return;
            if (s_ps == null && !Make()) return;
            Vector3 fwd = muzzle.forward, side = muzzle.right, up = muzzle.up;
            Send(muzzle.position + fwd * R(0.04f, 0.07f), R(0.13f, 0.24f) * size, new Color(1f, 0.93f, 0.76f, 1f));
            for (int i = 0; i < 2; i++)
                Send(muzzle.position + fwd * R(0.10f, 0.24f) + side * R(-0.05f, 0.05f) + up * R(-0.04f, 0.06f), R(0.06f, 0.14f) * size,
                    new Color(1f, 0.62f, 0.28f, 0.9f));
        }

        /// <summary>The same ragged hot gas for a detonation: <paramref name="count"/> lumps within <paramref name="reach"/> m,
        /// white-yellow for their two or three frames (no colour over life, unlike flame).</summary>
        public static void Burst(Vector3 at, int count, float reach, float small, float large)
        {
            if (s_ps == null && !Make()) return;
            for (int i = 0; i < count; i++)
            {
                var d = new Vector3(R(-1f, 1f), R(-0.2f, 1f), R(-1f, 1f));
                Send(at + d * (reach * R(0.2f, 1f)), R(small, large), new Color(1f, R(0.82f, 0.96f), R(0.55f, 0.82f), 1f));
            }
        }

        private static void Send(Vector3 at, float size, Color color)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = at, velocity = Vector3.zero, startSize = size, startColor = color, startLifetime = R(0.022f, 0.038f),
                rotation = R(0f, 360f), randomSeed = (uint)Rnd.Next(1, int.MaxValue), applyShapeToPosition = false,
            };
            s_ps.Emit(ep, 1);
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
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = lib.fire;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 0.3f;      // never a wall of light in front of an eye
            ps.Play();
            s_ps = ps;
            return true;
        }
    }
}
