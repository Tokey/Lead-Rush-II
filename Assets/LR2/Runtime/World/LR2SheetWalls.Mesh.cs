using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B424: the two skins of a tin or plank panel. A skin is made of narrow columns (a quarter wave of the corrugation, or one board) in
    /// rows of 60 cm; a column piece a hole reaches is split in halves down to 4 mm and its triangles are cut by the holes' outlines. A hit
    /// redoes the pieces of one 60 cm square and puts the mesh together again from the stored squares.
    /// </summary>
    public static partial class LR2SheetWalls
    {
        private static Material s_tin, s_woodMat, s_bare, s_fresh;

        internal static Material TinSkin => s_tin;
        private static Texture2D s_tinMap, s_tinMask, s_woodMap, s_woodMask, s_flat;

        private const float RowHeight = 0.3f, Quarter = 0.019f, Wave = 0.009f, Leaf = 0.0064f, TexMetres = 3.6f;

        internal static double MakeMs, PutMs;

        private sealed class Part
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector4> t = new List<Vector4>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> sheet = new List<int>(), edge = new List<int>(), hole = new List<int>();
            public bool dirty = true;
            public void Clear() { v.Clear(); n.Clear(); t.Clear(); uv.Clear(); sheet.Clear(); edge.Clear(); hole.Clear(); }
        }

        private static readonly List<Vector3> s_v = new List<Vector3>(32768), s_n = new List<Vector3>(32768);
        private static readonly List<Vector4> s_t = new List<Vector4>(32768);
        private static readonly List<Vector2> s_uv = new List<Vector2>(32768);
        private static readonly List<int> s_sheet = new List<int>(49152), s_edge = new List<int>(8192), s_hole = new List<int>(32768);

        public sealed partial class Panel
        {
            public float SkinAt => Mathf.Max(0.012f, thick * 0.5f - 0.012f);
            private float[] _col;           // column edges along the wall
            private float[] _off;           // planks: depth at each column edge
            private int[] _chunkCol;        // first column of each square
            private int _rows;
            private float _rowH;
            private Part[] _parts;
            private Part _frame;
            private const int PerTile = 3;      // squares side by side in one drawn mesh: a hit sends only that one up again
            private Mesh[] _meshes;
            private bool[] _stale;
            private int[] _tris;
            private GameObject _go, _surround;
            internal bool Dirty;
            public int Triangles;
            private bool _cellsMoved;
            internal void FrameAgain() => _cellsMoved = true;

            internal void Build(Scene scene)
            {
                var rnd = new System.Random(WallBreach.StableHash(path));
                var cols = new List<float> { u0 };
                float u = u0;
                while (u < u1 - 1e-4f)
                {
                    float next = wood ? u + Mathf.Lerp(0.14f, 0.22f, (float)rnd.NextDouble()) : (Mathf.Floor(u / Quarter + 0.01f) + 1f) * Quarter;
                    if (next > u1 - (wood ? 0.07f : 0.003f)) next = u1;
                    cols.Add(next);
                    u = next;
                }
                _col = cols.ToArray();
                _off = new float[_col.Length];
                if (wood) for (int i = 0; i < _off.Length; i++) _off[i] = -0.007f * (float)rnd.NextDouble();
                var starts = new List<int> { 0 };
                for (int i = 1; i < _col.Length - 1; i++) if (_col[i] - _col[starts[starts.Count - 1]] >= 0.3f) starts.Add(i);
                starts.Add(_col.Length - 1);
                _chunkCol = starts.ToArray();
                _rows = Mathf.Max(1, Mathf.RoundToInt((v1 - v0) / RowHeight));
                _rowH = (v1 - v0) / _rows;
                _parts = new Part[(_chunkCol.Length - 1) * _rows];
                for (int i = 0; i < _parts.Length; i++) _parts[i] = new Part();

                Materials(scene, box);
                _go = new GameObject("B424 sheet " + index) { layer = box.gameObject.layer };
                SceneManager.MoveGameObjectToScene(_go, scene);
                int tiles = (_chunkCol.Length - 2 + PerTile) / PerTile;
                _meshes = new Mesh[tiles];
                _stale = new bool[tiles];
                _tris = new int[tiles];
                for (int i = 0; i < tiles; i++)
                {
                    var go = new GameObject("B424 sheet " + index + " tile " + i) { layer = box.gameObject.layer };
                    go.transform.SetParent(_go.transform, false);
                    _meshes[i] = new Mesh { name = "B424 sheet", indexFormat = IndexFormat.UInt32 };
                    _meshes[i].MarkDynamic();
                    go.AddComponent<MeshFilter>().sharedMesh = _meshes[i];
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = new[] { wood ? s_woodMat : s_tin, wood ? s_fresh : s_bare, wood ? s_woodHole : s_tinHole };
                    mr.shadowCastingMode = ShadowCastingMode.TwoSided;
                    mr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                }
                _frame = new Part();
                Frame(_frame);
                if (!Whole && cells == null) Surround(scene);
                Rebuild();
            }

            /// <summary>The rest of a wall of which only a rectangle is a panel: plain boxes with the wall's own material.</summary>
            private void Surround(Scene scene)
            {
                var list = Over(box);
                if (list[0] != this)        // one for the wall, drawn again with every rectangle known
                {
                    list[0].DropSurround();
                    list[0].Surround(scene);
                    return;
                }
                var mr = box.GetComponent<MeshRenderer>();
                _surround = new GameObject("B424 rest of wall " + index);
                SceneManager.MoveGameObjectToScene(_surround, scene);
                var us = new List<float> { 0f, len };
                var vs = new List<float> { 0f, height };
                foreach (var p in list) { us.Add(p.u0); us.Add(p.u1); vs.Add(p.v0); vs.Add(p.v1); }
                us.Sort(); vs.Sort();
                var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                for (int i = 0; i + 1 < us.Count; i++)
                    for (int j = 0; j + 1 < vs.Count; j++)
                    {
                        float a = us[i], b = us[i + 1], c = vs[j], d = vs[j + 1];
                        if (b - a < 0.01f || d - c < 0.01f) continue;
                        bool inside = false;
                        foreach (var p in list) inside |= (a + b) * 0.5f > p.u0 && (a + b) * 0.5f < p.u1 && (c + d) * 0.5f > p.v0 && (c + d) * 0.5f < p.v1;
                        if (inside) continue;
                        var go = new GameObject("piece") { layer = box.gameObject.layer };
                        go.transform.SetParent(_surround.transform, false);
                        go.transform.SetPositionAndRotation(At((a + b) * 0.5f, (c + d) * 0.5f, 0f), Quaternion.LookRotation(normal, Vector3.up));
                        go.transform.localScale = new Vector3(b - a, d - c, thick);
                        go.AddComponent<MeshFilter>().sharedMesh = cube;
                        var r = go.AddComponent<MeshRenderer>();
                        r.sharedMaterial = mr.sharedMaterial;
                        r.shadowCastingMode = mr.shadowCastingMode;
                        r.renderingLayerMask = mr.renderingLayerMask;
                    }
            }

            internal void DropSurround()
            {
                var list = Over(box);
                if (list == null) return;
                foreach (var p in list) if (p._surround != null) { Object.Destroy(p._surround); p._surround = null; }
            }

            internal bool Owns(Renderer r) => r != null && (_go != null && r.transform.IsChildOf(_go.transform)
                || r.transform.parent != null && r.transform.parent.name.StartsWith("B424 rest"));

            // -------------------------------------------------------------------------------------------- shape

            private float Sag(float u, float v) => wood ? 0f : (Mathf.PerlinNoise(u * 1.9f + index * 3.7f, v * 1.6f + 5.1f) - 0.5f) * 0.016f;
            private float Corr(int k) => wood ? _off[k] : Wave * Mathf.Sin(_col[k] * Mathf.PI / (2f * Quarter));

            private int ColumnAt(float u)
            {
                int lo = 0, hi = _col.Length - 2;
                while (lo < hi) { int m = (lo + hi + 1) >> 1; if (_col[m] <= u) lo = m; else hi = m - 1; }
                return lo;
            }

            /// <summary>Depth of the sheet at (u, v) from its flat place: straight across a column, straight up a row.</summary>
            private float Depth(int k, int row, float u, float v)
            {
                float a = v0 + row * _rowH, b = a + _rowH;
                float fv = (v - a) / _rowH, fu = (u - _col[k]) / (_col[k + 1] - _col[k]);
                float left = Corr(k) + Mathf.LerpUnclamped(Sag(_col[k], a), Sag(_col[k], b), fv);
                float right = Corr(k + 1) + Mathf.LerpUnclamped(Sag(_col[k + 1], a), Sag(_col[k + 1], b), fv);
                return Mathf.LerpUnclamped(left, right, fu);
            }

            public Vector3 Surface(float u, float v, int s, float lift)
            {
                int k = ColumnAt(u), row = Mathf.Clamp((int)((v - v0) / _rowH), 0, _rows - 1);
                return At(u, v, s * (SkinAt + lift) + Depth(k, row, u, v));
            }

            // -------------------------------------------------------------------------------------------- what changed

            internal void Touch(float a, float c, float b, float d)
            {
                if (_parts == null || b < u0 || a > u1 || d < v0 || c > v1) return;
                for (int i = 0; i + 1 < _chunkCol.Length; i++)
                {
                    if (_col[_chunkCol[i + 1]] < a || _col[_chunkCol[i]] > b) continue;
                    for (int j = 0; j < _rows; j++)
                    {
                        if (v0 + (j + 1) * _rowH < c || v0 + j * _rowH > d) continue;
                        _parts[j * (_chunkCol.Length - 1) + i].dirty = true;
                        Dirty = true;
                    }
                }
            }

            internal void TouchHole(Hole h)
            {
                float reach = h.r * 2f + 0.06f;
                Touch(Mathf.Min(h.u, h.u + h.du) - reach, Mathf.Min(h.v, h.v + h.dv) - reach, Mathf.Max(h.u, h.u + h.du) + reach, Mathf.Max(h.v, h.v + h.dv) + reach);
            }

            /// <summary>Makes squares that changed for about <paramref name="budget"/> ms (at least one); the others stay as they are until the
            /// next frame, so that a blast costs no long frame.</summary>
            public void Rebuild(double budget = 1e9)
            {
                Dirty = false;
                int across = _chunkCol.Length - 1;
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int i = 0; i < _parts.Length; i++)
                {
                    if (!_parts[i].dirty) continue;
                    Make(_parts[i], i % across, i / across);
                    _stale[(i % across) / PerTile] = true;
                    if (NetWorld.Ms(start) < budget) continue;
                    for (int j = i + 1; j < _parts.Length; j++) Dirty |= _parts[j].dirty;
                    break;
                }
                if (_cellsMoved) { _cellsMoved = false; _frame.Clear(); Frame(_frame); _stale[0] = true; }
                if (cells != null && Whole) cells.HideUnderSheet();
                MakeMs += NetWorld.Ms(start);
                long put = System.Diagnostics.Stopwatch.GetTimestamp();
                Triangles = 0;
                for (int tile = 0; tile < _meshes.Length; tile++)
                {
                    if (_stale[tile]) Join(tile, across);
                    Triangles += _tris[tile];
                }
                PutMs += NetWorld.Ms(put);
            }

            private void Join(int tile, int across)
            {
                _stale[tile] = false;
                s_v.Clear(); s_n.Clear(); s_t.Clear(); s_uv.Clear(); s_sheet.Clear(); s_edge.Clear(); s_hole.Clear();
                if (tile == 0) Append(_frame);
                for (int row = 0; row < _rows; row++)
                    for (int i = tile * PerTile; i < Mathf.Min(across, (tile + 1) * PerTile); i++) Append(_parts[row * across + i]);
                var mesh = _meshes[tile];
                mesh.Clear();
                mesh.subMeshCount = 3;
                mesh.SetVertices(s_v);
                mesh.SetNormals(s_n);
                mesh.SetTangents(s_t);
                mesh.SetUVs(0, s_uv);
                mesh.SetTriangles(s_sheet, 0, false);
                mesh.SetTriangles(s_edge, 1, false);
                mesh.SetTriangles(s_hole, 2, false);
                mesh.RecalculateBounds();
                _tris[tile] = (s_sheet.Count + s_edge.Count + s_hole.Count) / 3;
            }

            private static void Append(Part p)
            {
                int b = s_v.Count;
                s_v.AddRange(p.v); s_n.AddRange(p.n); s_t.AddRange(p.t); s_uv.AddRange(p.uv);
                for (int i = 0; i < p.sheet.Count; i++) s_sheet.Add(p.sheet[i] + b);
                for (int i = 0; i < p.edge.Count; i++) s_edge.Add(p.edge[i] + b);
                for (int i = 0; i < p.hole.Count; i++) s_hole.Add(p.hole[i] + b);
            }

            // -------------------------------------------------------------------------------------------- one square

            private struct Cut { public float u, v, r, k; public Vector2 axis; }
            private static readonly List<Cut> s_cuts = new List<Cut>(64), s_cell = new List<Cut>(16);
            private Part _p;
            private int _k, _row, _s;
            private bool _cellsHere;

            /// <summary>Where the hole lies on skin <paramref name="s"/>: the entry, or where the line comes out.</summary>
            public static void On(Hole h, int s, out float u, out float v, out float r)
            {
                if (s == h.face) { u = h.u; v = h.v; r = h.r; }
                else { u = h.u + h.du; v = h.v + h.dv; r = h.r * 1.12f; }
            }

            private float Field(float u, float v)
            {
                float best = 1f;
                for (int i = 0; i < s_cell.Count; i++)
                {
                    var c = s_cell[i];
                    float dx = u - c.u, dy = v - c.v;
                    float a = (dx * c.axis.x + dy * c.axis.y) / c.k, b = dy * c.axis.x - dx * c.axis.y;
                    float d = Mathf.Sqrt(a * a + b * b) - c.r;
                    if (d < best) best = d;
                }
                if (_cellsHere)
                {
                    // where the wall behind lost its cells the sheet is torn off too, with a rough edge
                    float ju = u + (Mathf.PerlinNoise(u * 31f, v * 31f) - 0.5f) * 0.05f, jv = v + (Mathf.PerlinNoise(v * 29f + 7f, u * 29f) - 0.5f) * 0.05f;
                    float d = cells.GoneDistance(ju, jv);
                    if (d < best) best = d;
                }
                return best;
            }

            private void Make(Part p, int chunk, int row)
            {
                p.dirty = false;
                p.Clear();
                _p = p; _row = row;
                int c0 = _chunkCol[chunk], c1 = _chunkCol[chunk + 1];
                float a = v0 + row * _rowH, b = row == _rows - 1 ? v1 : a + _rowH;
                float lo = _col[c0], hi = _col[c1];
                bool gone = cells != null && cells.GoneIn(lo, a, hi, b);
                for (_s = 1; _s >= -1; _s -= 2)
                {
                    s_cuts.Clear();
                    foreach (var h in holes)
                    {
                        if (h.kind == Dent || !Shown(h)) continue;
                        On(h, _s, out float hu, out float hv, out _);
                        float r0 = Opening(h, _s != h.face, wood), rc = h.kind == Fragment && !wood ? r0 * 1.36f + 0.0012f : r0 + (wood ? 0.0014f : 0.0030f);
                        float k = Oval(h, 2f * SkinAt, out Vector2 axis);
                        k = (rc + (k - 1f) * r0) / rc;
                        float m = rc * k;
                        if (hu + m < lo || hu - m > hi || hv + m < a || hv - m > b) continue;
                        s_cuts.Add(new Cut { u = hu, v = hv, r = rc, k = k, axis = axis });
                    }
                    for (_k = c0; _k < c1; _k++)
                    {
                        s_cell.Clear();
                        float x0 = _col[_k], x1 = _col[_k + 1];
                        foreach (var c in s_cuts) { float m = c.r * c.k; if (c.u + m >= x0 && c.u - m <= x1) s_cell.Add(c); }
                        _cellsHere = gone && cells.GoneIn(x0 - 0.04f, a - 0.04f, x1 + 0.04f, b + 0.04f);
                        if (s_cell.Count == 0 && !_cellsHere) Quad(x0, a, x1, b); else Split(x0, a, x1, b);
                    }
                    foreach (var h in holes) Dress(h, lo, hi, a, b);
                }
            }

            private void Split(float a, float c, float b, float d)
            {
                float w = b - a, h = d - c, mu = (a + b) * 0.5f, mv = (c + d) * 0.5f;
                if (!_cellsHere)
                {
                    bool near = false;
                    for (int i = 0; i < s_cell.Count && !near; i++)
                    {
                        float m = s_cell[i].r * s_cell[i].k * 1.05f;
                        near = s_cell[i].u + m > a && s_cell[i].u - m < b && s_cell[i].v + m > c && s_cell[i].v - m < d;
                    }
                    if (!near) { Quad(a, c, b, d); return; }
                }
                float f = Field(mu, mv), reach = 0.5f * Mathf.Sqrt(w * w + h * h);
                if (f < -reach * 1.1f) return;                                  // all of it is hole
                if (f > reach * 1.15f + 0.001f) { Quad(a, c, b, d); return; }
                float leaf = s_cell.Count == 0 ? 0.02f : wood ? 0.005f : Leaf;
                if (h > leaf && h >= w) { Split(a, c, b, mv); Split(a, mv, b, d); return; }
                if (w > leaf) { Split(a, c, mu, d); Split(mu, c, b, d); return; }
                var p00 = new Vector2(a, c); var p10 = new Vector2(b, c); var p11 = new Vector2(b, d); var p01 = new Vector2(a, d);
                Clip(p00, p01, p11);
                Clip(p00, p11, p10);
            }

            private static readonly Vector2[] s_poly = new Vector2[8];
            private static readonly bool[] s_onEdge = new bool[8];

            private void Clip(Vector2 a, Vector2 b, Vector2 c)
            {
                float fa = Field(a.x, a.y), fb = Field(b.x, b.y), fc = Field(c.x, c.y);
                int n = 0;
                Edge(a, fa, b, fb, ref n); Edge(b, fb, c, fc, ref n); Edge(c, fc, a, fa, ref n);
                if (n < 3) return;
                int at = _p.v.Count;
                for (int i = 0; i < n; i++) Vert(s_poly[i].x, s_poly[i].y);
                for (int i = 2; i < n; i++) Index(_p.sheet, at, at + i - 1, at + i);
                if (_cellsHere && !wood) Curl(n);
            }

            /// <summary>Where a larger piece was torn out, the edge of the sheet is rolled outwards.</summary>
            private void Curl(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    if (!s_onEdge[i] || !s_onEdge[j]) continue;
                    Vector2 a = s_poly[i], b = s_poly[j], mid = (a + b) * 0.5f;
                    if ((b - a).sqrMagnitude < 0.00002f || cells.GoneDistance(mid.x, mid.y) > 0.03f) continue;
                    float roll = CellWall.Hash01((int)(mid.x * 400f), (int)(mid.y * 400f), index);
                    if (roll < 0.45f) continue;
                    var into = new Vector2(cells.GoneDistance(mid.x - 0.02f, mid.y) - cells.GoneDistance(mid.x + 0.02f, mid.y),
                        cells.GoneDistance(mid.x, mid.y - 0.02f) - cells.GoneDistance(mid.x, mid.y + 0.02f)).normalized;
                    float len = 0.006f + 0.022f * (roll - 0.45f);
                    Vector2 tip = mid + into * len * 0.45f;
                    Loose(Surface(a.x, a.y, _s, 0f), Surface(b.x, b.y, _s, 0f), Surface(Mathf.Clamp(tip.x, u0, u1), Mathf.Clamp(tip.y, v0, v1), _s, len * 0.8f), normal * _s, _p.sheet);
                }
            }

            private static void Edge(Vector2 x, float fx, Vector2 y, float fy, ref int n)
            {
                if (fx >= 0f) { s_onEdge[n] = false; s_poly[n++] = x; }
                if (fx >= 0f != fy >= 0f) { s_onEdge[n] = true; s_poly[n++] = Vector2.Lerp(x, y, fx / (fx - fy)); }
            }

            /// <summary>Corners given in the order foot left, head left, head right, foot right.</summary>
            private void Index(List<int> list, int a, int b, int c)
            {
                // clockwise on (u, v) is the front for one skin and the back for the other
                bool flip = Vector3.Dot(Vector3.Cross(_p.v[b] - _p.v[a], _p.v[c] - _p.v[a]), _p.n[a]) < 0f;
                list.Add(a); list.Add(flip ? c : b); list.Add(flip ? b : c);
            }

            private void Quad(float a, float c, float b, float d)
            {
                int at = _p.v.Count;
                Vert(a, c); Vert(a, d); Vert(b, d); Vert(b, c);
                Index(_p.sheet, at, at + 1, at + 2);
                Index(_p.sheet, at, at + 2, at + 3);
            }

            private void Vert(float u, float v)
            {
                _p.v.Add(At(u, v, _s * SkinAt + Depth(_k, _row, u, v)));
                float slope = wood ? 0f : Wave * Mathf.PI / (2f * Quarter) * Mathf.Cos(u * Mathf.PI / (2f * Quarter));
                _p.n.Add((normal - along * slope).normalized * _s);
                if (wood && s_woodPhoto)
                {
                    // eight planks lie across the photograph; this board is one of them, stood up
                    int row = (_k * 5 + index) & 7;
                    float g = Mathf.Clamp01((u - _col[_k]) / (_col[_k + 1] - _col[_k]));
                    Vector3 up = Vector3.up;
                    _p.t.Add(new Vector4(0f, 1f, 0f, Mathf.Sign(Vector3.Dot(Vector3.Cross(normal * _s, up), along))));
                    _p.uv.Add(new Vector2(v / 1.2f + _k * 0.371f, (row + 0.03f + 0.94f * g) / 8f));
                    return;
                }
                _p.t.Add(new Vector4(along.x, along.y, along.z, _s));
                if (wood)
                {
                    int board = (_k * 5 + index) & 7;
                    float f = Mathf.Clamp01((u - _col[_k]) / (_col[_k + 1] - _col[_k]));
                    _p.uv.Add(new Vector2((board + f) / 8f, v / TexMetres + _k * 0.137f));
                }
                else
                {
                    int plate = (int)((_col[_k] + _col[_k + 1]) * 0.5f / 0.9f);
                    _p.uv.Add(new Vector2((u + index * 0.91f) / TexMetres + CellWall.Hash01(plate, 1, index), v / TexMetres + CellWall.Hash01(plate, 2, index)));
                }
            }

            // -------------------------------------------------------------------------------------------- the torn edge

            private void Loose(Vector3 a, Vector3 b, Vector3 c, Vector3 look, List<int> into = null)
            {
                into ??= _p.edge;
                for (int side = 1; side >= -1; side -= 2)
                {
                    Vector3 n = Vector3.Cross(b - a, c - a).normalized * side;
                    int at = _p.v.Count;
                    _p.v.Add(a); _p.v.Add(side > 0 ? b : c); _p.v.Add(side > 0 ? c : b);
                    Vector3 lit = Vector3.Dot(n, look) < 0f ? (n + look * 0.7f).normalized : n;
                    for (int i = 0; i < 3; i++) { _p.n.Add(lit); _p.t.Add(new Vector4(along.x, along.y, along.z, 1f)); _p.uv.Add(new Vector2(0.5f, 0.5f)); }
                    into.Add(at); into.Add(at + 1); into.Add(at + 2);
                }
            }

            // -------------------------------------------------------------------------------------------- the frame

            /// <summary>Screw heads in rows along the battens behind the sheet, on the crests of the waves.</summary>
            private void Screws(Part p)
            {
                for (float v = v0 + 0.09f; v < v1 - 0.04f; v += 0.86f)
                    for (float u = (Mathf.Floor(u0 / 0.152f) + 1f) * 0.152f + Quarter; u < u1 - 0.03f; u += 0.152f)
                    {
                        if (cells != null && cells.GoneDistance(u, v) < 0.02f) continue;
                        for (int s = 1; s >= -1; s -= 2)
                        {
                            Vector3 c = Surface(u, v, s, 0.003f);
                            int at = p.v.Count;
                            for (int i = 0; i <= 6; i++)
                            {
                                float a = i * Mathf.PI / 3f;
                                p.v.Add(i == 6 ? c + normal * (s * 0.003f) : c + (along * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)) * 0.0046f);
                                p.n.Add(i == 6 ? normal * s : (normal * s + (along * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)) * 0.8f).normalized);
                                p.t.Add(new Vector4(along.x, along.y, along.z, s));
                                p.uv.Add(new Vector2(0.5f, 0.5f));
                            }
                            for (int i = 0; i < 6; i++)
                            {
                                bool flip = Vector3.Dot(Vector3.Cross(p.v[at + (i + 1) % 6] - p.v[at + i], p.v[at + 6] - p.v[at + i]), normal * s) < 0f;
                                p.edge.Add(at + i); p.edge.Add(at + (flip ? 6 : (i + 1) % 6)); p.edge.Add(at + (flip ? (i + 1) % 6 : 6));
                            }
                        }
                    }
            }

            /// <summary>The strips that close the gap round the rectangle, and on a piece let into a wall a batten round it on each face.</summary>
            private void Frame(Part p)
            {
                _p = p;
                float t = SkinAt + 0.008f;
                void Slab(float a, float c, float b, float d, float t0, float t1)
                {
                    if (cells == null) { Whole1(a, c, b, d, t0, t1); return; }
                    // in short lengths: one that stood on wall which is gone went with it
                    bool tall = d - c > b - a;
                    int n = Mathf.Max(1, Mathf.CeilToInt((tall ? d - c : b - a) / 0.2f));
                    for (int i = 0; i < n; i++)
                    {
                        float x = tall ? a : Mathf.Lerp(a, b, i / (float)n), x2 = tall ? b : Mathf.Lerp(a, b, (i + 1f) / n);
                        float y = tall ? Mathf.Lerp(c, d, i / (float)n) : c, y2 = tall ? Mathf.Lerp(c, d, (i + 1f) / n) : d;
                        float mu = Mathf.Clamp((x + x2) * 0.5f, 0.01f, len - 0.01f), mv = Mathf.Clamp((y + y2) * 0.5f, 0.01f, height - 0.01f);
                        if (cells.GoneDistance(mu, mv) > 0.01f) Whole1(x, y, x2, y2, t0, t1);
                    }
                }
                void Whole1(float a, float c, float b, float d, float t0, float t1)
                {
                    Vector3 p000 = At(a, c, t0), p100 = At(b, c, t0), p110 = At(b, d, t0), p010 = At(a, d, t0);
                    Vector3 p001 = At(a, c, t1), p101 = At(b, c, t1), p111 = At(b, d, t1), p011 = At(a, d, t1);
                    void Face(Vector3 q0, Vector3 q1, Vector3 q2, Vector3 q3, Vector3 n)
                    {
                        int at = p.v.Count;
                        foreach (var q in new[] { q0, q1, q2, q3 })
                        {
                            p.v.Add(q); p.n.Add(n); p.t.Add(new Vector4(along.x, along.y, along.z, 1f));
                            Vector3 l = q - origin;
                            p.uv.Add(wood ? new Vector2(Mathf.Repeat(Vector3.Dot(l, along) + Vector3.Dot(l, normal), 0.17f) * 0.7f, l.y / TexMetres)
                                          : new Vector2((Vector3.Dot(l, along) + Vector3.Dot(l, normal)) / TexMetres, l.y / TexMetres * 0.6f));
                        }
                        Index(p.sheet, at, at + 1, at + 2);
                        Index(p.sheet, at, at + 2, at + 3);
                    }
                    Face(p001, p101, p111, p011, normal); Face(p000, p010, p110, p100, -normal);
                    Face(p100, p101, p111, p110, along); Face(p000, p010, p011, p001, -along);
                    Face(p010, p011, p111, p110, Vector3.up); Face(p000, p100, p101, p001, Vector3.down);
                }
                const float w = 0.012f;
                if (!wood) Screws(p);
                Slab(u0, v0, u0 + w, v1, -t, t);
                Slab(u1 - w, v0, u1, v1, -t, t);
                Slab(u0, v1 - w, u1, v1, -t, t);
                if (v0 > 0.05f) Slab(u0, v0, u1, v0 + w, -t, t);
                if (Whole) return;
                float face = thick * 0.5f;
                for (int s = 1; s >= -1; s -= 2)
                {
                    float a = s > 0 ? face - 0.012f : -face - 0.014f, b = a + 0.026f;
                    Slab(u0 - 0.05f, v0, u0 + 0.02f, v1 + 0.05f, a, b);
                    Slab(u1 - 0.02f, v0, u1 + 0.05f, v1 + 0.05f, a, b);
                    Slab(u0 + 0.02f, v1 - 0.02f, u1 - 0.02f, v1 + 0.05f, a, b);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ materials

        /// <summary>Copies of a wall material of the map that has a normal and a mask map, with pictures of our own laid by the mesh.</summary>
        private static void Materials(Scene scene, BoxCollider like)
        {
            if (s_tin != null && s_woodMat != null) return;
            Material from = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var m = r.sharedMaterial;
                    if (m == null || m.shader == null || m.shader.name != "HDRP/Lit" || !m.IsKeywordEnabled("_MASKMAP") || m.renderQueue > 2450
                        || !(m.IsKeywordEnabled("_NORMALMAP") || m.IsKeywordEnabled("_NORMALMAP_TANGENT_SPACE")) || m.IsKeywordEnabled("_EMISSIVE_COLOR_MAP")) continue;
                    from = m;
                    if (m.name.Contains("WT_Sheet")) break;
                }
                if (from != null && from.name.Contains("WT_Sheet")) break;
            }
            if (from == null) from = like.GetComponent<MeshRenderer>().sharedMaterial;
            if (s_tinHoleMap == null) PaintHoles();
            // photographs where the build has them (old zinc sheet with rust, weathered planks); the computed pictures only without
            // (not every map has the old sheet loaded: rusted paint is the next best photograph of old tin)
            Material sheetPhoto = Pictured("WornSheet_BC"), rustPhoto = sheetPhoto == null ? Pictured("RustPaint_BC") : null;
            sheetPhoto = sheetPhoto ?? rustPhoto;
            Material plankPhoto = Pictured("FloorPlanks_BC");
            s_woodPhoto = plankPhoto != null;
            if ((sheetPhoto == null || plankPhoto == null) && s_tinMap == null) Paint();
            s_tin = sheetPhoto != null
                ? Copy(from, "B424 tin", sheetPhoto.GetTexture("_BaseColorMap"), sheetPhoto.GetTexture("_MaskMap") ?? Solid(new Color(0.45f, 1f, 0f, 0.3f), true), rustPhoto != null ? new Color(0.80f, 0.76f, 0.72f) : new Color(0.60f, 0.56f, 0.52f))
                : Copy(from, "B424 tin", s_tinMap, s_tinMask, Color.white);
            if (plankPhoto != null)
            {
                s_woodMat = Copy(from, "B424 planks", plankPhoto.GetTexture("_BaseColorMap"), plankPhoto.GetTexture("_MaskMap") ?? Solid(new Color(0f, 1f, 0f, 0.14f), true), new Color(0.86f, 0.80f, 0.72f));
                var grain = plankPhoto.GetTexture("_NormalMap");
                if (grain != null && s_woodMat.HasProperty("_NormalMap")) s_woodMat.SetTexture("_NormalMap", grain);
            }
            else s_woodMat = Copy(from, "B424 planks", s_woodMap, s_woodMask, Color.white);
            Debug.Log($"[LR2] SHEET pictures of the walls: tin {(sheetPhoto != null ? sheetPhoto.name : "computed")}, planks {(plankPhoto != null ? plankPhoto.name : "computed")}");
            s_bare = Copy(from, "B424 bare metal", Solid(new Color(0.27f, 0.26f, 0.24f), false), Solid(new Color(0.85f, 1f, 0f, 0.48f), true), Color.white);
            s_tinHole = Copy(from, "B424 tin holes", s_tinHoleMap, s_tinHoleMask, Color.white);
            s_woodHole = Copy(from, "B424 wood holes", s_woodHoleMap, s_woodHoleMask, Color.white);
            s_fresh = Copy(from, "B424 fresh wood", Solid(new Color(0.50f, 0.34f, 0.18f), false), Solid(new Color(0f, 1f, 0f, 0.14f), true), Color.white);
            Debug.Log("[LR2] SHEET materials from " + from.name);
        }

        private static bool s_woodPhoto;

        /// <summary>A loaded material whose colour picture is the named photograph.</summary>
        private static Material Pictured(string picture)
        {
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || m.name.StartsWith("B424") || !m.HasProperty("_BaseColorMap") || !m.HasProperty("_MaskMap")) continue;
                var t = m.GetTexture("_BaseColorMap");
                if (t != null && t.name.Contains(picture)) return m;
            }
            return null;
        }

        private static readonly Dictionary<uint, Texture2D> s_solids = new Dictionary<uint, Texture2D>();

        private static Texture2D Solid(Color c, bool linear)
        {
            Color32 q = c;
            uint key = (uint)((q.r >> 1) << 24 | q.g << 16 | q.b << 8 | (q.a & 254) | (linear ? 1 : 0)) ^ (uint)(q.r & 1) << 31;
            if (s_solids.TryGetValue(key, out var had) && had != null) return had;
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false, linear) { hideFlags = HideFlags.DontSave };
            s_solids[key] = t;
            var px = new Color[16];
            for (int i = 0; i < 16; i++) px[i] = c;
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        private static Material Copy(Material from, string name, Texture map, Texture mask, Color tint)
        {
            var m = new Material(from) { name = name, hideFlags = HideFlags.DontSave };
            void F(string key, float x) { if (m.HasProperty(key)) m.SetFloat(key, x); }
            void T(string key, Texture x) { if (!m.HasProperty(key)) return; m.SetTexture(key, x); m.SetTextureScale(key, Vector2.one); m.SetTextureOffset(key, Vector2.zero); }
            T("_BaseColorMap", map);
            T("_MaskMap", mask);
            if (s_flat == null) s_flat = Solid(new Color(0.5f, 0.5f, 1f, 1f), true);
            T("_NormalMap", s_flat);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
            F("_UVBase", 0f); F("_UVDetail", 0f); F("_Metallic", 1f); F("_Smoothness", 1f);
            F("_MetallicRemapMin", 0f); F("_MetallicRemapMax", 1f); F("_SmoothnessRemapMin", 0f); F("_SmoothnessRemapMax", 1f);
            F("_AORemapMin", 0f); F("_AORemapMax", 1f);
            F("_DetailAlbedoScale", 0f); F("_DetailNormalScale", 0f); F("_DetailSmoothnessScale", 0f); F("_CoatMask", 0f);
            if (m.HasProperty("_UVMappingMask")) m.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
            if (m.HasProperty("_UVDetailsMappingMask")) m.SetColor("_UVDetailsMappingMask", new Color(1f, 0f, 0f, 0f));
            m.DisableKeyword("_MAPPING_TRIPLANAR");
            m.DisableKeyword("_MAPPING_PLANAR");
            return m;
        }

        private static float Fbm(float x, float y) => Mathf.PerlinNoise(x, y) * 0.55f + Mathf.PerlinNoise(x * 3.1f + 11f, y * 3.1f) * 0.3f + Mathf.PerlinNoise(x * 9.7f, y * 9.7f + 5f) * 0.15f;

        /// <summary>The pictures: old corrugated sheet in 90 cm plates (dull zinc, faded paint, rust from the foot, the screws and in patches)
        /// and weathered boards with grain, nails and mud.</summary>
        private static void Paint()
        {
            const int S = 1024;
            var tin = new Color32[S * S]; var tinM = new Color32[S * S]; var wod = new Color32[S * S]; var wodM = new Color32[S * S];
            Color[] plates = { new Color(0.25f, 0.26f, 0.26f), new Color(0.17f, 0.21f, 0.17f), new Color(0.30f, 0.29f, 0.26f), new Color(0.21f, 0.22f, 0.23f) };
            float perM = S / TexMetres;
            for (int y = 0; y < S; y++)
            {
                float v = y / perM;
                for (int x = 0; x < S; x++)
                {
                    float u = x / perM;
                    int plate = (int)(u / 0.9f) & 3;
                    Color c = plates[plate] * (0.82f + 0.36f * Fbm(u * 2.3f, v * 0.9f));
                    float foot = Mathf.Clamp01(1f - v / 0.7f);
                    float patch = Fbm(u * 1.7f + plate * 7f, v * 1.9f);
                    float rust = Mathf.Clamp01((patch + foot * 0.34f - 0.56f) * 6f);
                    // streaks that run down from the rows of screws
                    float su = Mathf.Repeat(u, 0.152f) - 0.076f;
                    float dot = 0f, streak = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        float below = 0.12f + k * 0.86f - v;
                        if (below < -0.02f || below > 0.55f) continue;
                        float jit = (Mathf.PerlinNoise(u * 40f, k * 3.7f) - 0.5f) * 0.01f;
                        if (su * su + below * below < 0.00016f) dot = 1f;
                        if (below > 0f) streak = Mathf.Max(streak, Mathf.Clamp01(1f - Mathf.Abs(su + jit) / 0.016f) * (1f - below / 0.55f) * Mathf.PerlinNoise(Mathf.Floor(u / 0.152f) * 3.1f, k * 1.9f) * 1.6f);
                    }
                    float run = Mathf.Clamp01((Mathf.PerlinNoise(u * 23f, v * 1.3f) - 0.56f) * 3f) * Mathf.PerlinNoise(u * 2f + 9f, v * 2f);
                    rust = Mathf.Clamp01(Mathf.Max(rust, Mathf.Max(streak, run)));
                    Color r = Color.Lerp(new Color(0.20f, 0.085f, 0.035f), new Color(0.33f, 0.18f, 0.075f), Mathf.PerlinNoise(u * 26f, v * 26f)) * (0.75f + 0.5f * Fbm(u * 11f, v * 11f));
                    c = Color.Lerp(c, r, rust);
                    float seam = Mathf.Repeat(u, 0.9f);
                    if (seam < 0.012f) c *= 0.5f;
                    if (dot > 0f) c = new Color(0.09f, 0.07f, 0.05f);
                    float grime = Mathf.Clamp01(foot * foot * Fbm(u * 5f, v * 5f) * 1.6f);
                    c = Color.Lerp(c, new Color(0.11f, 0.09f, 0.065f), grime);
                    c.a = 1f;
                    tin[y * S + x] = c;
                    tinM[y * S + x] = new Color(Mathf.Lerp(0.55f, 0.05f, rust), 1f, 0f, Mathf.Lerp(0.34f, 0.10f, Mathf.Max(rust, grime)));

                    // planks: eight boards across the picture
                    float bx = x / (S / 8f);
                    int board = (int)bx;
                    float f = bx - board;
                    float grain = Mathf.PerlinNoise(f * 9f + board * 5.3f + Mathf.PerlinNoise(f * 2f, v * 1.4f + board) * 2.5f, v * 1.1f + board * 2.1f);
                    float line = Mathf.PerlinNoise(f * 31f + board * 13f, v * 2.2f);
                    Color w = Color.Lerp(new Color(0.155f, 0.105f, 0.062f), new Color(0.30f, 0.23f, 0.155f), grain);
                    w = Color.Lerp(w, new Color(0.25f, 0.24f, 0.22f), Mathf.Clamp01((Fbm(board * 3.7f + f, v * 0.7f) - 0.42f) * 3f) * 0.75f);
                    w *= 0.78f + 0.44f * line;
                    w *= 0.82f + 0.36f * Mathf.PerlinNoise(board * 7.3f, 0.5f);
                    float kx = (f - 0.3f - 0.4f * Mathf.PerlinNoise(board * 2.9f, 3f)) * 0.17f, ky = Mathf.Repeat(v + board * 0.53f, 1.3f) - 0.6f;
                    float knot = kx * kx + ky * ky * 0.25f;
                    if (knot < 0.0002f) w *= 0.45f;
                    if (f < 0.022f || f > 0.978f) w *= 0.3f;
                    float ny = Mathf.Repeat(v - 0.14f, 0.95f);
                    float nx = (f - 0.5f) * 0.17f;
                    if ((Mathf.Abs(nx) - 0.045f) * (Mathf.Abs(nx) - 0.045f) + (ny - 0.02f) * (ny - 0.02f) < 0.00005f) w = new Color(0.07f, 0.055f, 0.045f);
                    w = Color.Lerp(w, new Color(0.10f, 0.08f, 0.055f), Mathf.Clamp01(foot * foot * Fbm(u * 6f, v * 6f) * 1.8f));
                    w.a = 1f;
                    wod[y * S + x] = w;
                    wodM[y * S + x] = new Color(0f, 1f, 0f, 0.10f + 0.08f * line);
                }
            }
            Texture2D Tex(Color32[] px, bool linear, string name)
            {
                var t = new Texture2D(S, S, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, hideFlags = HideFlags.DontSave };
                t.SetPixels32(px);
                t.Apply(true, true);
                return t;
            }
            s_tinMap = Tex(tin, false, "B424 tin"); s_tinMask = Tex(tinM, true, "B424 tin mask");
            s_woodMap = Tex(wod, false, "B424 planks"); s_woodMask = Tex(wodM, true, "B424 planks mask");
        }

        // ------------------------------------------------------------------------------------------------ what hangs on the faces

        /// <summary>Signs, posters, decals and trim on a face that became tin or boards would hide its holes: they are not drawn.</summary>
        internal static void ClearDressing()
        {
            if (Panels.Count == 0) return;
            bool In(Vector3 at, Panel p, float depth)
            {
                Vector3 d = at - p.origin;
                float u = Vector3.Dot(d, p.along);
                return u > p.u0 && u < p.u1 && d.y > p.v0 && d.y < p.v1 && Mathf.Abs(Vector3.Dot(d, p.normal)) < p.thick * 0.5f + depth;
            }
            int hidden = 0, decals = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>())
            {
                if (r == null || !r.enabled || r.forceRenderingOff || r.name.StartsWith("B424") || r.name.StartsWith("B324") || r.name == "piece") continue;
                var b = r.bounds;
                foreach (var p in Panels)
                {
                    if (!In(b.center, p, 0.14f)) continue;
                    Vector3 e = b.extents;
                    float deep = Mathf.Abs(e.x * p.normal.x) + Mathf.Abs(e.z * p.normal.z), wide = Mathf.Abs(e.x * p.along.x) + Mathf.Abs(e.z * p.along.z);
                    if (deep > 0.11f || wide * 2f > p.u1 - p.u0 + 0.2f || e.y * 2f > p.v1 - p.v0 + 0.2f) continue;
                    if (p.Owns(r) || r.transform == p.box.transform || r.GetComponent<Collider>() != null || r.GetComponentInParent<Combatant>() != null) continue;
                    r.forceRenderingOff = true;
                    hidden++;
                    break;
                }
            }
            foreach (var d in Object.FindObjectsByType<DecalProjector>())
                foreach (var p in Panels)
                    if (d.enabled && In(d.transform.position, p, 0.2f) && d.GetComponentInParent<Combatant>() == null) { d.enabled = false; decals++; break; }
            Debug.Log($"[LR2] SHEET dressing off the panels: {hidden} meshes, {decals} decals");
        }
    }
}
