using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B424: a breakable wall under a tin or plank panel. Its faces there are not drawn (they stay in the collider), and the cells it loses
    /// are torn out of the sheet too.
    /// </summary>
    public sealed partial class CellWall
    {
        private readonly List<int> _tUnseen = new List<int>();
        private List<LR2SheetWalls.Panel> _sheets;

        internal void SheetOver(LR2SheetWalls.Panel p)
        {
            if (_sheets == null) _sheets = new List<LR2SheetWalls.Panel>(1);
            if (!_sheets.Contains(p)) _sheets.Add(p);
            _anyDirty = true;
            for (int k = 0; k < _segs.Length; k++) _segs[k].dirty = true;
            RebuildAll();
            LR2SheetWalls.CellsChangedAll(p);
        }

        /// <summary>A wall that is one sheet from end to end is drawn by the sheet alone: its own parts (faces, the core of a thick wall,
        /// bars) would show as a slab of masonry in a torn tin wall.</summary>
        internal void HideUnderSheet()
        {
            if (_segs == null) return;
            foreach (var s in _segs) if (s.mr != null) s.mr.forceRenderingOff = true;
            if (_bars != null) foreach (var b in _bars) if (b != null && b.TryGetComponent(out MeshRenderer r)) r.forceRenderingOff = true;
        }

        private bool UnderSheet(int i, int j)
        {
            if (_sheets == null) return false;
            float u = (i + 0.5f) * _cu, v = (j + 0.5f) * _cv;
            for (int k = 0; k < _sheets.Count; k++)
            {
                var p = _sheets[k];
                if (u > p.u0 && u < p.u1 && v > p.v0 && v < p.v1) return true;
            }
            return false;
        }

        private void SheetCellGone(int i, int j)
        {
            if (_sheets == null) return;
            foreach (var p in _sheets) LR2SheetWalls.CellsChanged(p, (i + 0.5f) * _cu, (j + 0.5f) * _cv);
        }

        private void SheetCellsChanged()
        {
            if (_sheets == null) return;
            foreach (var p in _sheets) LR2SheetWalls.CellsChangedAll(p);
        }

        /// <summary>Whether a cell that touches the rectangle is gone.</summary>
        internal bool GoneIn(float u0, float v0, float u1, float v1)
        {
            int i0 = Mathf.Max(0, (int)(u0 / _cu)), i1 = Mathf.Min(_nu - 1, (int)(u1 / _cu));
            int j0 = Mathf.Max(0, (int)(v0 / _cv)), j1 = Mathf.Min(_nv - 1, (int)(v1 / _cv));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                    if (Gone(i, j)) return true;
            return false;
        }

        /// <summary>Metres from a point of the wall to the nearest gone cell close by, negative inside one; 1 when none is near.</summary>
        internal float GoneDistance(float u, float v)
        {
            int ci = (int)(u / _cu), cj = (int)(v / _cv);
            float best = 1f;
            for (int j = cj - 1; j <= cj + 1; j++)
                for (int i = ci - 1; i <= ci + 1; i++)
                {
                    if (!Gone(i, j)) continue;
                    float dx = Mathf.Abs(u - (i + 0.5f) * _cu) - _cu * 0.5f, dy = Mathf.Abs(v - (j + 0.5f) * _cv) - _cv * 0.5f;
                    float d = dx > 0f || dy > 0f ? new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)).magnitude : Mathf.Max(dx, dy);
                    if (d < best) best = d;
                }
            return best - 0.006f;
        }
    }
}
