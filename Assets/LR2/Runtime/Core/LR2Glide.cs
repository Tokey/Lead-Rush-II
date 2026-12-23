using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// 12-22 (user: "And some animations also look janky when switching from one state to another"): the one way a part goes from one state
    /// to the next. It sets off from where it is with the speed it has and lands softly without swinging past: critically damped, solved
    /// exactly, so every frame rate gives the same motion. 95 % of the way are done after 4.75 times the time constant.
    /// </summary>
    public struct LR2Glide
    {
        public float x, v;

        public LR2Glide(float at) { x = at; v = 0f; }

        /// <param name="tau">Time constant in seconds. It may change on the way: place and speed stay.</param>
        public void Step(float goal, float tau, float dt)
        {
            if (dt <= 0f) return;
            float y = 1f / Mathf.Max(0.001f, tau), d = x - goal, b = v + d * y, e = Mathf.Exp(-y * dt);
            x = goal + (d + b * dt) * e;
            v = (v - b * y * dt) * e;
        }

        /// <summary>The same, and at rest on the goal once nobody could see the rest of the way.</summary>
        public void Step(float goal, float tau, float dt, float near)
        {
            Step(goal, tau, dt);
            if (Mathf.Abs(x - goal) < near && Mathf.Abs(v) * tau < near) { x = goal; v = 0f; }
        }
    }
}
