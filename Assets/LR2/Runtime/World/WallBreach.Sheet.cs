using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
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
                // the outline wanders: torn, not cut along the squares it is made of
                float u1 = u, w1 = w;
                u += (Mathf.PerlinNoise(u1 * 13f, w1 * 13f + 3f) - 0.5f) * 0.07f; w += (Mathf.PerlinNoise(w1 * 12f + 9f, u1 * 12f) - 0.5f) * 0.07f;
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

        /// <summary>What a wall of boards loses falls as boards: lengths of them with splintered ends.</summary>
        private Mesh BoardPiece(IEnumerable<int> cells, LR2SheetWalls.Panel p)
        {
            var from = new SortedDictionary<int, (float a0, float a1, float lo, float hi)>();
            foreach (int k in cells)
            {
                float u = (k % _nu + 0.5f) * _cu, w = (k / _nu + 0.5f) * _cv, b = p.Lying ? u : w, half = (p.Lying ? _cu : _cv) * 0.5f;
                int n = p.BoardAt(u, w, out float a0, out float a1);
                if (from.TryGetValue(n, out var had)) from[n] = (a0, a1, Mathf.Min(had.lo, b - half), Mathf.Max(had.hi, b + half));
                else from[n] = (a0, a1, b - half, b + half);
            }
            var v = new List<Vector3>(); var nn = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3 through = WorldAxisT, size = transform.lossyScale;
            foreach (var kv in from)
            {
                var q = kv.Value;
                float z = (Hash01(kv.Key, 5, p.index) - 0.5f) * 0.05f, lean = (Hash01(kv.Key, 6, p.index) - 0.5f) * 0.10f;
                int seed = p.index * 31 + kv.Key * 7, row = seed & 7;
                Vector3 At(float a, float b, float d) => PlaneToWorld(p.Lying ? b : a, p.Lying ? a : b, 0f) + through * (z + lean * (b - q.lo) + d);
                const int N = 8;
                float zone = Mathf.Min(0.07f, (q.hi - q.lo) * 0.4f);
                float End(int i, bool top) => (top ? q.hi : q.lo) + (top ? -1f : 1f) * zone * ((i & 1) == 0 ? 0.9f * Hash01(i, top ? 1 : 2, seed) : 0.5f + 0.5f * Hash01(i, top ? 3 : 4, seed));
                void Face(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n, float g0, float g1, float b0, float b1, float b2, float b3)
                {
                    int at = v.Count;
                    foreach (var x in new[] { p0, p1, p2, p3 }) { v.Add(transform.InverseTransformPoint(x)); nn.Add(Vector3.Scale(transform.InverseTransformDirection(n), size).normalized); }
                    float V(float g) => (row + 0.05f + 0.9f * g) / 8f;
                    uv.Add(new Vector2(0.4f + b0 * 0.4f, V(g0))); uv.Add(new Vector2(0.4f + b1 * 0.4f, V(g0))); uv.Add(new Vector2(0.4f + b2 * 0.4f, V(g1))); uv.Add(new Vector2(0.4f + b3 * 0.4f, V(g1)));
                    bool flip = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), n) < 0f;
                    t.Add(at); t.Add(at + (flip ? 2 : 1)); t.Add(at + (flip ? 1 : 2));
                    t.Add(at); t.Add(at + (flip ? 3 : 2)); t.Add(at + (flip ? 2 : 3));
                }
                for (int i = 0; i < N; i++)
                {
                    float a0 = Mathf.Lerp(q.a0, q.a1, i / (float)N), a1 = Mathf.Lerp(q.a0, q.a1, (i + 1f) / N);
                    float l0 = End(i, false), l1 = End(i + 1, false), h0 = End(i, true), h1 = End(i + 1, true);
                    for (int s = 1; s >= -1; s -= 2)
                        Face(At(a0, l0, s * LR2SheetWalls.Board), At(a0, h0, s * LR2SheetWalls.Board), At(a1, h1, s * LR2SheetWalls.Board), At(a1, l1, s * LR2SheetWalls.Board), through * s, i / (float)N, (i + 1f) / N, l0, h0, h1, l1);
                }
                Vector3 side = p.Lying ? Vector3.up : WorldAxisL;
                for (int e = 0; e < 2; e++)
                {
                    float a = e == 0 ? q.a0 : q.a1, lo = End(e * N, false), hi = End(e * N, true);
                    Face(At(a, lo, -LR2SheetWalls.Board), At(a, hi, -LR2SheetWalls.Board), At(a, hi, LR2SheetWalls.Board), At(a, lo, LR2SheetWalls.Board), side * (e == 0 ? -1f : 1f), e, Mathf.Abs(e - 0.12f), lo, hi, hi, lo);
                }
            }
            var mesh = new Mesh { name = "B424 broken boards" };
            mesh.SetVertices(v); mesh.SetNormals(nn); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The mesh and the stuff of what fell out of a panel; null when it fell out of the wall itself.</summary>
        private Mesh SheetPiece(IEnumerable<int> cells, out Material stuff)
        {
            stuff = null;
            if (_sheets == null) return null;
            foreach (int k in cells)
            {
                var p = PanelAt((k % _nu + 0.5f) * _cu, (k / _nu + 0.5f) * _cv);
                if (p == null) return null;      // the first cell tells
                stuff = p.wood ? LR2SheetWalls.WoodSkin : LR2SheetWalls.TinSkin;
                return p.wood ? BoardPiece(cells, p) : TinPiece(cells, p);
            }
            return null;
        }

        private LR2SheetWalls.Panel PanelAt(float u, float v)
        {
            if (_sheets == null) return null;
            foreach (var p in _sheets) if (u > p.u0 && u < p.u1 && v > p.v0 && v < p.v1) return p;
            return null;
        }

        // ------------------------------------------------------------------------------------------------ boards break one by one

        private const int BoardNeeds = 7;
        private const float BoardReach = 0.10f;
        private readonly List<(Vector2 c, float half, int hits)> _breaks = new List<(Vector2, float, int)>();

        /// <summary>Seven rounds on 20 cm of one board break it there; their middle.</summary>
        internal static bool BoardCluster(LR2SheetWalls.Panel p, List<Vector3> hits, Vector2 at, out Vector2 centre)
        {
            centre = at;
            int k = p.BoardAt(at.x, at.y, out _, out _), n = 0;
            float b = p.Lying ? at.x : at.y, sum = 0f;
            bool Near(Vector3 h) => Mathf.Abs((p.Lying ? h.x : h.y) - b) <= BoardReach && p.BoardAt(h.x, h.y, out _, out _) == k;
            foreach (var h in hits) if (Near(h)) { n++; sum += p.Lying ? h.x : h.y; }
            if (n < BoardNeeds) return false;
            if (p.Lying) centre.x = sum / n; else centre.y = sum / n;
            hits.RemoveAll(Near);
            return true;
        }

        /// <summary>A round into a panel of boards. True: it is dealt with here.</summary>
        private bool BoardHit(Vector2 at, Vector3 point, Vector3 normal, Vector3 dir)
        {
            var p = PanelAt(at.x, at.y);
            if (p == null || !p.wood) return false;
            int k = p.BoardAt(at.x, at.y, out _, out _);
            for (int i = 0; i < _breaks.Count; i++)
            {
                var q = _breaks[i];
                if (p.BoardAt(q.c.x, q.c.y, out _, out _) != k || Mathf.Abs(p.Lying ? at.x - q.c.x : at.y - q.c.y) > q.half + 0.10f) continue;
                q.hits++;
                if (q.hits >= 3 && q.half < MaxHoleRadius - 0.01f)
                {
                    q.hits = 0; q.half = Mathf.Min(MaxHoleRadius, q.half + 0.04f);
                    TakeBoard(p, q.c, q.half);
                    Opened(PlaneToWorld(q.c.x, q.c.y, 0f), q.half, point, normal, dir, false);
                    NetHoleAt(q.c, q.half, NetHoleKind.Wider);
                }
                _breaks[i] = q;
                return true;
            }
            if (_holes.Count >= MaxShotHoles) return true;
            float now = Time.time;
            _hits.RemoveAll(x => now - x.z > HitMemorySeconds);
            _hits.Add(new Vector3(at.x, at.y, now));
            // two broken boards side by side would be a gap a man fits through
            if (BoardCluster(p, _hits, at, out Vector2 centre) && !TooCloseToHole(centre)) OpenShotHole(centre, point, normal, dir);
            return true;
        }

        private bool BreakBoard(Vector2 c)
        {
            var p = PanelAt(c.x, c.y);
            if (p == null || !p.wood) return false;
            _breaks.Add((c, 0.08f, 0));
            TakeBoard(p, c, 0.08f);
            return true;
        }

        /// <summary>A length of board that no nail holds any more falls: short ends between two breaks hung in the air in rows.</summary>
        private void LooseBoards()
        {
            foreach (var p in _sheets)
            {
                if (!p.wood) continue;
                int all = p.Lying ? _nu : _nv;
                float step = p.Lying ? _cu : _cv, from = p.Lying ? p.u0 : p.v0, to = p.Lying ? p.u1 : p.v1;
                for (int k = 0; k < p.BoardCount; k++)
                {
                    p.BoardSpan(k, out float a0, out float a1);
                    int start = -1;
                    for (int m = 0; m <= all; m++)
                    {
                        float b = (m + 0.5f) * step;
                        bool on = m < all && b > from && b < to && BoardStands(p, a0, a1, b);
                        if (on) { if (start < 0) start = m; continue; }
                        if (start < 0) continue;
                        float lo = start * step, hi = m * step;
                        start = -1;
                        if (hi - lo > (to - from) * 0.95f || p.Nailed(lo, hi)) continue;
                        TakeLength(p, a0, a1, lo, hi);
                    }
                }
            }
        }

        private bool BoardStands(LR2SheetWalls.Panel p, float a0, float a1, float b)
        {
            int gone = 0;
            for (int j = 0; j < 4; j++)
            {
                float x = Mathf.Lerp(a0, a1, (j + 0.5f) / 4f);
                if (p.Lying ? GoneAt(b, x) : GoneAt(x, b)) gone++;
            }
            return gone < 2;
        }

        private void TakeLength(LR2SheetWalls.Panel p, float a0, float a1, float lo, float hi)
        {
            bool dust = _dustOn;
            _dustOn = LR2WallDust.Enabled;
            float u0 = p.Lying ? lo : a0, u1 = p.Lying ? hi : a1, v0 = p.Lying ? a0 : lo, v1 = p.Lying ? a1 : hi;
            for (int j = Mathf.Max(0, (int)(v0 / _cv)); j <= Mathf.Min(_nv - 1, (int)(v1 / _cv)); j++)
                for (int i = Mathf.Max(0, (int)(u0 / _cu)); i <= Mathf.Min(_nu - 1, (int)(u1 / _cu)); i++)
                {
                    float u = (i + 0.5f) * _cu, v = (j + 0.5f) * _cv;
                    if (u >= u0 && u <= u1 && v >= v0 && v <= v1) SetEmpty(i, j);
                }
            _dustOn = dust;
        }

        private void TakeBoard(LR2SheetWalls.Panel p, Vector2 c, float half)
        {
            p.BoardAt(c.x, c.y, out float a0, out float a1);
            float u0 = p.Lying ? c.x - half : a0, u1 = p.Lying ? c.x + half : a1, v0 = p.Lying ? a0 : c.y - half, v1 = p.Lying ? a1 : c.y + half;
            for (int j = Mathf.Max(0, (int)(v0 / _cv)); j <= Mathf.Min(_nv - 1, (int)(v1 / _cv)); j++)
                for (int i = Mathf.Max(0, (int)(u0 / _cu)); i <= Mathf.Min(_nu - 1, (int)(u1 / _cu)); i++)
                {
                    float u = (i + 0.5f) * _cu, v = (j + 0.5f) * _cv;
                    if (u >= u0 && u <= u1 && v >= v0 && v <= v1) SetEmpty(i, j);
                }
        }

        // ------------------------------------------------------------------------------------------------ what is left of the sheet

        internal bool GoneAt(float u, float v) => Gone(Mathf.Clamp((int)(u / _cu), 0, _nu - 1), Mathf.Clamp((int)(v / _cv), 0, _nv - 1));

        /// <summary>Which face the pieces flew out of: +1 along the wall's thickness, -1 against it.</summary>
        internal int TornTowards => _exitFace == 0 ? 1 : -1;

        private const float Soft = 0.115f;

        /// <summary>Metres, about, to the torn edge of a sheet of tin; negative where it is gone. The squares are smoothed into one wandering
        /// line. 1 far from any.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        internal float GoneSoft(float u, float v)
        {
            float x = u + (Mathf.PerlinNoise(u * 8f, v * 8f + 2f) - 0.5f) * 0.09f + (Mathf.PerlinNoise(u * 27f + 5f, v * 27f) - 0.5f) * 0.02f;
            float y = v + (Mathf.PerlinNoise(v * 8f + 7f, u * 8f) - 0.5f) * 0.09f + (Mathf.PerlinNoise(v * 27f, u * 27f + 3f) - 0.5f) * 0.02f;
            int ci = Mathf.FloorToInt(x / _cu), cj = Mathf.FloorToInt(y / _cv);
            float all = 0f, gone = 0f;
            for (int j = cj - 2; j <= cj + 2; j++)
                for (int i = ci - 2; i <= ci + 2; i++)
                {
                    float dx = (i + 0.5f) * _cu - x, dy = (j + 0.5f) * _cv - y, w = 1f - (dx * dx + dy * dy) / (Soft * Soft);
                    if (w <= 0f) continue;
                    w *= w;
                    all += w;
                    if (Gone(Mathf.Clamp(i, 0, _nu - 1), Mathf.Clamp(j, 0, _nv - 1))) gone += w;
                }
            return gone <= 0f || all <= 0f ? 1f : (0.45f - gone / all) * 0.13f;
        }

        /// <summary>The gone squares of a rectangle that have metal beside them: their middles and the way from the metal into the opening.</summary>
        internal void TornEdge(float u0, float v0, float u1, float v1, int seed, List<(Vector2 at, Vector2 into, float roll)> list)
        {
            int i0 = Mathf.Max(0, Mathf.CeilToInt(u0 / _cu - 0.5f)), j0 = Mathf.Max(0, Mathf.CeilToInt(v0 / _cv - 0.5f));
            for (int j = j0; j < _nv && (j + 0.5f) * _cv < v1; j++)
                for (int i = i0; i < _nu && (i + 0.5f) * _cu < u1; i++)
                {
                    if (!Gone(i, j)) continue;
                    for (int d = 0; d < 4; d++)
                    {
                        int x = d == 0 ? 1 : d == 1 ? -1 : 0, y = d == 2 ? 1 : d == 3 ? -1 : 0;
                        if (S(i + x, j + y)) list.Add((new Vector2((i + 0.5f) * _cu, (j + 0.5f) * _cv), new Vector2(-x, -y), Hash01(i * 4 + d, j, seed)));
                    }
                }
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
