using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// 12-22: for the bots, the strip where something large is about to land, from the first creak until it lies. Nothing at any other
    /// time: <see cref="Active"/> is one comparison. A bot who stands in the strip walks out of it by the shorter side, one who wants to go
    /// there waits at its edge. Nothing else about him changes: he looks, aims and shoots as he likes.
    /// </summary>
    internal static class LR2LevoDanger
    {
        private static Vector3 s_from, s_to;
        private static float s_wide, s_until = -1f;

        public static bool Active => Time.time < s_until;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_until = -1f;

        public static void Set(Vector3 from, Vector3 to, float halfWide, float until) { s_from = from; s_to = to; s_wide = halfWide; s_until = until; }
        public static void Clear() => s_until = -1f;

        /// <summary>How far inside the strip a place is, metres (below 0: outside), and the way out.</summary>
        public static float Inside(Vector3 p, Vector3 from, Vector3 to, float halfWide, out Vector3 exit)
        {
            Vector3 d = to - from, o = p - from;
            d.y = o.y = 0f;
            float l2 = Mathf.Max(0.01f, d.sqrMagnitude), k = Mathf.Clamp01(Vector3.Dot(o, d) / l2);
            Vector3 mid = from + d * k, off = p - mid;
            off.y = 0f;
            float far = off.magnitude;
            Vector3 side = far > 0.05f ? off / far : Vector3.Cross(Vector3.up, d.normalized);
            exit = mid + side * (halfWide + 1.2f);
            exit.y = p.y;
            return halfWide - far;
        }

        /// <summary>Changes where a bot walks while it is dangerous; true when it did.</summary>
        public static bool Leave(Vector3 at, ref bool hasDestination, ref Vector3 destination)
        {
            if (Mathf.Abs(at.y - s_from.y) > 6f) return false;
            if (Inside(at, s_from, s_to, s_wide, out Vector3 exit) > 0f)
            {
                if (!NavMesh.SamplePosition(exit, out var hit, 1.5f, NavMesh.AllAreas))
                {
                    // a wall on this side: the other one
                    Vector3 way = at - exit;
                    way.y = 0f;
                    way.Normalize();
                    if (!NavMesh.SamplePosition(exit + way * (2f * (s_wide + 1.2f)), out hit, 2f, NavMesh.AllAreas)) return false;
                }
                hasDestination = true;
                destination = hit.position;
                return true;
            }
            if (!hasDestination || Inside(destination, s_from, s_to, s_wide, out Vector3 edge) <= 0f) return false;
            if (NavMesh.SamplePosition(edge, out var near, 2f, NavMesh.AllAreas)) destination = near.position;
            return true;
        }
    }
}
