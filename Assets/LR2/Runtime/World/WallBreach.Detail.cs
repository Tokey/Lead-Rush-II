using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// 12-23: what the detail on the walls (<see cref="LR2.World.Detail.LR2Detail"/>) needs to know of them: that a wall is drawn anew, and how
    /// much of an area still stands.
    /// </summary>
    public sealed partial class CellWall
    {
        /// <summary>The shape of a wall changed. True: a replay set it to another moment, so nothing falls.</summary>
        internal static event Action<CellWall, bool> Redrawn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRedrawn() => Redrawn = null;

        private void SayRedrawn(bool quiet = false) => Redrawn?.Invoke(this, quiet);

        internal BoxCollider Box => _box;
        internal MeshRenderer AsBuilt => _orig;

        /// <summary>0 to 1: how much of this area stands. Metres, x along the wall from its low end, y up from its foot. What lies beside the
        /// wall does not count; an area smaller than a cell takes the cell it lies in.</summary>
        internal float SolidShare(Rect area)
        {
            if (_solid == null) return 1f;
            int i0 = Mathf.Clamp(Mathf.FloorToInt(area.xMin / _cu + 0.25f), 0, _nu - 1), i1 = Mathf.Clamp(Mathf.CeilToInt(area.xMax / _cu - 0.25f) - 1, i0, _nu - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt(area.yMin / _cv + 0.25f), 0, _nv - 1), j1 = Mathf.Clamp(Mathf.CeilToInt(area.yMax / _cv - 0.25f) - 1, j0, _nv - 1);
            int solid = 0;
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) if (_solid[j * _nu + i]) solid++;
            return solid / (float)((i1 - i0 + 1) * (j1 - j0 + 1));
        }

        /// <summary>The thing was drawn by its detail and only cast the shadow; now it breaks and shows its own look again.</summary>
        internal void TakeBackLook(ShadowCastingMode mode)
        {
            if (_orig != null) _orig.shadowCastingMode = mode;
            foreach (var s in _segs) if (s.mr != null) s.mr.shadowCastingMode = mode;
        }
    }
}
