using System.Collections.Generic;
using UnityEngine;

namespace LR2.Rendering
{
    /// <summary>What a camera remembers about the brightness of its last picture. Lives on the graphics card, nothing is read back.</summary>
    internal sealed class LR2Eye
    {
        /// <summary>1.2 (the light a real lens and sensor lose) as exposure steps: URP counts without it.</summary>
        internal const float LensLoss = 0.26303441f;

        private static readonly Dictionary<Camera, LR2Eye> s_eyes = new Dictionary<Camera, LR2Eye>();
        private static readonly List<Camera> s_gone = new List<Camera>();

        internal GraphicsBuffer State { get; private set; }
        internal GraphicsBuffer Bins { get; private set; }
        /// <summary>No measured picture yet.</summary>
        internal bool Fresh { get; set; } = true;
        internal int LastFrame { get; set; } = -1;
        internal double LastTime { get; set; }

        /// <summary>The eye of a camera. start: exposure (EV at ISO 100) before anything has been measured.</summary>
        internal static LR2Eye Of(Camera camera, float start)
        {
            if (!s_eyes.TryGetValue(camera, out var eye))
            {
                Prune();
                eye = new LR2Eye();
                s_eyes[camera] = eye;
            }
            if (eye.State == null || !eye.State.IsValid())
            {
                eye.Release();
                eye.State = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, 16) { name = "LR2 eye" };
                eye.Bins = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 128, 4) { name = "LR2 eye, brightness steps" };
                float factor = Mathf.Pow(2f, -(start + LensLoss));
                eye.State.SetData(new[] { new Vector4(start, factor, 1f / factor, 1f) });
                eye.Bins.SetData(new uint[128]);
                eye.Fresh = true;
            }
            return eye;
        }

        internal static bool TryGet(Camera camera, out LR2Eye eye)
        {
            eye = null;
            return camera != null && s_eyes.TryGetValue(camera, out eye) && eye.State != null && eye.State.IsValid() && !eye.Fresh;
        }

        private void Release()
        {
            State?.Release();
            Bins?.Release();
            State = Bins = null;
        }

        // cameras of earlier maps
        private static void Prune()
        {
            s_gone.Clear();
            foreach (var k in s_eyes) if (k.Key == null) { k.Value.Release(); s_gone.Add(k.Key); }
            for (int i = 0; i < s_gone.Count; i++) s_eyes.Remove(s_gone[i]);
        }

        internal static void ReleaseAll()
        {
            foreach (var k in s_eyes) k.Value.Release();
            s_eyes.Clear();
        }
    }
}
