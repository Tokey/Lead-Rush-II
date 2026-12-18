using UnityEngine;

namespace LR2.Core
{
    /// <summary>A mass on a spring with a damper, solved exactly, so that every frame rate gives the same motion.</summary>
    public struct LR2Spring
    {
        public float x, v;

        /// <summary>A push whose swing peaks at <paramref name="peak"/>.</summary>
        public void Push(float peak, float hz, float damping) => v += peak * Speed(hz, damping);

        /// <summary>Speed that makes a spring at rest swing out to 1.</summary>
        public static float Speed(float hz, float damping)
        {
            float root = Mathf.Sqrt(1f - damping * damping);
            return 2f * Mathf.PI * hz * Mathf.Exp(damping / root * Mathf.Acos(damping));
        }

        public void Step(float target, float hz, float damping, float dt)
        {
            float w = 2f * Mathf.PI * hz, wd = w * Mathf.Sqrt(1f - damping * damping), e = Mathf.Exp(-damping * w * dt);
            float c = Mathf.Cos(wd * dt), s = Mathf.Sin(wd * dt), y = x - target;
            x = target + e * (y * (c + damping * w / wd * s) + v * s / wd);
            v = e * (v * (c - damping * w / wd * s) - y * w * w / wd * s);
        }
    }

    /// <summary>The same for three directions that share one tempo.</summary>
    public struct LR2Spring3
    {
        public Vector3 x, v;

        public void Push(Vector3 peak, float hz, float damping) => v += peak * LR2Spring.Speed(hz, damping);

        public void Step(Vector3 target, float hz, float damping, float dt)
        {
            float w = 2f * Mathf.PI * hz, wd = w * Mathf.Sqrt(1f - damping * damping), e = Mathf.Exp(-damping * w * dt);
            float c = Mathf.Cos(wd * dt), s = Mathf.Sin(wd * dt);
            Vector3 y = x - target;
            x = target + e * (y * (c + damping * w / wd * s) + v * (s / wd));
            v = e * (v * (c - damping * w / wd * s) - y * (w * w / wd * s));
        }

        public bool Calm => x.sqrMagnitude < 1e-9f && v.sqrMagnitude < 1e-7f;
    }
}
