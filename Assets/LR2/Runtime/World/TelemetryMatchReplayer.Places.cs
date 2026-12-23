using System.Collections.Generic;
using LR2.Combat;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    public partial class TelemetryMatchReplayer
    {
        /// <summary>Where a soldier of the log stood at a match time (any time of the match, also ahead of the clock), for cameras that plan
        /// their way. False: he has no rows. <paramref name="alive"/> false: dead then, and the place is the last one.</summary>
        internal bool PlaceAt(int id, float t, out Vector3 pos, out float yaw, out bool alive)
        {
            pos = default; yaw = 0f; alive = false;
            if (!_actors.TryGetValue(id, out var m) || m.frames.Count == 0) return false;
            int lo = 0, hi = m.frames.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (m.frames[mid].t <= t) lo = mid; else hi = mid - 1;
            }
            var a = m.frames[lo];
            var b = lo + 1 < m.frames.Count ? m.frames[lo + 1] : a;
            float u = Mathf.Clamp01((t - a.t) / Mathf.Max(1e-4f, b.t - a.t));
            bool cut = (b.pos - a.pos).sqrMagnitude > 16f;
            pos = cut ? a.pos : Vector3.Lerp(a.pos, b.pos, u);
            yaw = cut ? a.yaw : Mathf.LerpAngle(a.yaw, b.yaw, u);
            alive = a.alive;
            return true;
        }

        internal Combatant SoldierOf(int id) => _actors.TryGetValue(id, out var m) ? m.combatant : null;
    }
}
