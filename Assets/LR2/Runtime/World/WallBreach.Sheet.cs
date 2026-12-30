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

        /// <summary>The panel of tin that covers these cells, if one does.</summary>
        private LR2SheetWalls.Panel TinOver(IEnumerable<int> cells)
        {
            if (_sheets == null) return null;
            foreach (int k in cells)
            {
                float u = (k % _nu + 0.5f) * _cu, v = (k / _nu + 0.5f) * _cv;
                foreach (var p in _sheets)
                    if (!p.wood && u > p.u0 && u < p.u1 && v > p.v0 && v < p.v1) return p;
                return null;      // the first cell tells
            }
            return null;
        }

        /// <summary>What a tin wall loses falls as tin: a corrugated sheet over the cells it took, its ends bent, and not a slab of the
        /// wall's own stuff. Same space as the wall's mesher, so it takes the place of that mesh.</summary>
        private Mesh TinPiece(IEnumerable<int> cells, LR2SheetWalls.Panel p)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            float mu = 0f, mv = 0f; int count = 0;
            foreach (int k in cells) { mu += (k % _nu + 0.5f) * _cu; mv += (k / _nu + 0.5f) * _cv; count++; }
            if (count == 0) return null;
            mu /= count; mv /= count;
            Vector3 through = WorldAxisT, along = WorldAxisL, size = transform.lossyScale;
            float bend = (CellWall.Hash01(count, 3, p.index) - 0.5f) * 0.5f;
            Vector3 At(float u, float w)
            {
                float z = 0.009f * Mathf.Sin(u * Mathf.PI / 0.038f) + bend * ((u - mu) * (u - mu) * 0.5f + (w - mv) * (w - mv));
                return PlaneToWorld(u, w, 0f) + through * Mathf.Clamp(z, -0.12f, 0.12f);
            }
            int strips = Mathf.Max(1, Mathf.CeilToInt(_cu / 0.019f));
            foreach (int k in cells)
            {
                int i = k % _nu, j = k / _nu;
                for (int s = 0; s < strips; s++)
                {
                    float a = (i + s / (float)strips) * _cu, b = (i + (s + 1f) / strips) * _cu, c = j * _cv, d = c + _cv;
                    float slope = 0.009f * Mathf.PI / 0.038f * Mathf.Cos((a + b) * 0.5f * Mathf.PI / 0.038f);
                    Vector3 face = (through - along * slope).normalized;
                    for (int side = 1; side >= -1; side -= 2)
                    {
                        int at = v.Count;
                        void Put(float u, float w)
                        {
                            v.Add(transform.InverseTransformPoint(At(u, w) + face * (side * 0.0015f)));
                            n.Add(Vector3.Scale(transform.InverseTransformDirection(face * side), size).normalized);
                            uv.Add(new Vector2(u / 3.6f, w / 3.6f));
                        }
                        Put(a, c); Put(a, d); Put(b, d); Put(b, c);
                        bool flip = Vector3.Dot(Vector3.Cross(At(a, d) - At(a, c), At(b, d) - At(a, c)), face * side) < 0f;
                        t.Add(at); t.Add(at + (flip ? 2 : 1)); t.Add(at + (flip ? 1 : 2));
                        t.Add(at); t.Add(at + (flip ? 3 : 2)); t.Add(at + (flip ? 2 : 3));
                    }
                }
            }
            var mesh = new Mesh { name = "B424 torn tin", indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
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
