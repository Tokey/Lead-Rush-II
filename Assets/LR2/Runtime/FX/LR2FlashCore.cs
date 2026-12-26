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
            Send(muzzle.position + fwd * R(0.03f, 0.06f), R(0.10f, 0.19f) * size, new Color(1f, 0.93f, 0.76f, 1f));
            for (int i = 0; i < 2; i++)
                // small and close to the muzzle: apart from it they read as two orange balls hanging in the air
                Send(muzzle.position + fwd * R(0.07f, 0.13f) + side * R(-0.02f, 0.02f) + up * R(-0.015f, 0.025f), R(0.035f, 0.07f) * size,
                    new Color(1f, 0.62f, 0.28f, 0.8f));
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
            return true;
        }
    }
}
