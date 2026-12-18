using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.Rendering
{
    /// <summary>
    /// How much of the sky a camera's place sees: 1 in the open, near 0 deep inside a building. URP lights fog with the whole sky and knows nothing
    /// of a roof; without this the thin mist on the floor of a dark hall glows as if it lay in the yard. A few rays per picture, nothing to bake.
    /// </summary>
    internal static class LR2SkyView
    {
        private const int Rays = 24, PerPicture = 3;
        /// <summary>A yard between walls still counts as open.</summary>
        private const float FullyOpen = 0.6f;
        /// <summary>What comes in through doors and off the walls even where no ray finds the sky.</summary>
        private const float Least = 0.05f;

        private sealed class Place
        {
            public readonly bool[] open = new bool[Rays];
            public int next, frame = -1;
            public Vector3 at;
            public float light = 1f;
            public bool known;
        }

        private static readonly Dictionary<Camera, Place> s_places = new Dictionary<Camera, Place>(), s_targets = new Dictionary<Camera, Place>();
        private static readonly List<Camera> s_gone = new List<Camera>();
        private static readonly Vector3[] s_to = Upward();

        // a spiral over the upper half of the sphere, every ray stands for the same piece of sky
        private static Vector3[] Upward()
        {
            var to = new Vector3[Rays];
            for (int i = 0; i < Rays; i++)
            {
                float y = (i + 0.5f) / Rays, r = Mathf.Sqrt(1f - y * y), a = i * 2.3999632f;
                to[i] = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            }
            return to;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_places.Clear(); s_targets.Clear(); }

        /// <summary>Factor on the light that fog around this camera gets from the sky.</summary>
        internal static float FogLight(Camera camera)
        {
            if (!Application.isPlaying || camera.cameraType != CameraType.Game) return 1f;
            return Of(s_places, camera, camera.transform.position);
        }

        /// <summary>The same for the place this camera looks at: what a lens shows can lie in a dark hall on the other side of the yard.</summary>
        internal static float TargetLight(Camera camera)
        {
            if (!Application.isPlaying || camera.cameraType != CameraType.Game) return 1f;
            var t = camera.transform;
            if (!Physics.Raycast(t.position, t.forward, out var hit, 200f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return 1f;
            return Of(s_targets, camera, hit.point + hit.normal * 0.4f);
        }

        private static float Of(Dictionary<Camera, Place> places, Camera camera, Vector3 at)
        {
            if (!places.TryGetValue(camera, out var p))
            {
                s_gone.Clear();
                foreach (var k in places) if (k.Key == null) s_gone.Add(k.Key);
                for (int i = 0; i < s_gone.Count; i++) places.Remove(s_gone[i]);
                places[camera] = p = new Place();
            }
            if (p.frame == Time.frameCount) return p.light;
            p.frame = Time.frameCount;
            bool jump = !p.known || (at - p.at).sqrMagnitude > 9f;
            p.known = true;
            p.at = at;
            for (int i = 0, n = jump ? Rays : PerPicture; i < n; i++)
            {
                p.open[p.next] = !Physics.Raycast(at, s_to[p.next], 60f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                p.next = (p.next + 1) % Rays;
            }
            int open = 0;
            for (int i = 0; i < Rays; i++) if (p.open[i]) open++;
            float light = Mathf.Max(Least, Mathf.Clamp01(open / (Rays * FullyOpen)));
            p.light = jump ? light : Mathf.Lerp(p.light, light, 1f - Mathf.Exp(-4f * Time.deltaTime));
            return p.light;
        }
    }
}
