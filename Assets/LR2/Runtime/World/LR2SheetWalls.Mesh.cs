using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B424: how a tin or plank panel is drawn. It is built like a real one: ONE thin sheet of corrugated tin, or one layer of boards 2 cm
    /// thick with small gaps, nailed to one face of a timber frame (end posts, posts, rails) that fills the thickness of the wall's collider.
    /// So a hole is seen through from every side. The sheet lies on the outer face of sheds, on the face towards the map of the outer
    /// walls. It is made in squares of about 30 cm: columns across (a quarter wave of the tin, or a board) and rows along; a hit makes the
    /// squares it reaches again. (a, b) = across and along the boards; on a wall with lying boards that is (v, u).
    /// </summary>
    public static partial class LR2SheetWalls
    {
        private static Material s_tin, s_woodMat, s_timber, s_painted, s_soot;

        internal static Material TinSkin => s_tin;
        internal static Material WoodSkin => s_woodMat;
        private static Texture2D s_tinMap, s_tinMask, s_woodMap, s_woodMask, s_flat;

        private const float RowHeight = 0.3f, Quarter = 0.019f, Wave = 0.009f, Leaf = 0.0064f, TexMetres = 3.6f;
        /// <summary>Half the thickness of the boards.</summary>
        internal const float Board = 0.010f;

        internal static double MakeMs, PutMs;

        /// <summary>The materials of a panel's meshes: the sheet, what lies round the holes, the dark in the dents, the frame, boards of another
        /// colour, holes in the frame.</summary>
        private const int Sheet = 0, Round = 1, Soot = 2, Timber = 3, Painted = 4, InTimber = 5, Subs = 6;

        private sealed class Part
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector4> t = new List<Vector4>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int>[] tri = NewLists(0);
            public bool dirty = true;
            public void Clear() { v.Clear(); n.Clear(); t.Clear(); uv.Clear(); foreach (var l in tri) l.Clear(); }
        }

        private static List<int>[] NewLists(int room)
        {
            var l = new List<int>[Subs];
            for (int i = 0; i < Subs; i++) l[i] = new List<int>(room);
            return l;
        }

        private static readonly List<Vector3> s_v = new List<Vector3>(32768), s_n = new List<Vector3>(32768);
        private static readonly List<Vector4> s_t = new List<Vector4>(32768);
        private static readonly List<Vector2> s_uv = new List<Vector2>(32768);
        private static readonly int[][] s_triA = NewArrays(16384);
        private static readonly int[] s_triN = new int[Subs];
        private static int[][] NewArrays(int size) { var a = new int[Subs][]; for (int i = 0; i < Subs; i++) a[i] = new int[size]; return a; }

        public sealed partial class Panel
        {
            /// <summary>From the middle to the faces a hole's entry and exit are given on (the message and the log carry them).</summary>
            public float SkinAt => Mathf.Max(0.012f, thick * 0.5f - 0.012f);
            /// <summary>The face the sheet is nailed to, where its middle lies along the normal, half its thickness.</summary>
            public int side = 1;
            public float mid, half;
            private bool lie;               // boards that run along the wall
            private float A0 => lie ? v0 : u0;
            private float A1 => lie ? v1 : u1;
            private float B0 => lie ? u0 : v0;
            private float B1 => lie ? u1 : v1;
            private float[] _col;           // column edges across
            private float[] _gl, _gr;       // boards: the gap at their two edges
            private float[] _off, _tilt;    // boards: how far each sits back, and is turned
            private float[] _end;           // boards: how much of the top is broken off (0: sawn)
            private bool[] _paint;          // boards of another colour
            private byte[] _span;           // boards: which plank of the photograph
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
            internal void FrameAgain() { _cellsMoved = true; _stands = null; }
            internal Mesh[] Meshes => _meshes;

            private Vector3 AcrossDir => lie ? Vector3.up : along;
            private Vector3 AlongDir => lie ? along : Vector3.up;

            /// <summary>The face the sheet goes on: of an outer wall the one towards the map (what is seen is where the wall stops a man), of a shed
            /// or a building the one without a roof before it, else either.</summary>
            private int PickSide()
            {
                string n = box.name;
                if (n.StartsWith("Wall_Edge") || n.StartsWith("FencePanel")) return Vector3.Dot(-Centre, normal) >= 0f ? 1 : -1;
                bool Roof(int s)
                {
                    int hits = 0;
                    for (int i = 1; i <= 3; i++)
                    {
                        Vector3 at = At(Mathf.Lerp(u0, u1, i * 0.25f), v0 + 0.5f * (v1 - v0), s * (thick * 0.5f + 0.7f));
                        if (Physics.Raycast(at, Vector3.up, 7f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) hits++;
                    }
                    return hits >= 2;
                }
                bool a = Roof(1), b = Roof(-1);
                if (a != b) return a ? -1 : 1;
                return (WallBreach.StableHash(path) & 1) == 0 ? 1 : -1;
            }

            internal void Build(Scene scene)
            {
                int hash = WallBreach.StableHash(path);
                var rnd = new System.Random(hash);
                side = PickSide();
                half = wood ? Board : 0.0004f;
                mid = side * Mathf.Max(0.002f, thick * 0.5f - (wood ? Board + 0.001f : 0.018f));
                // doors and windows are boarded across, sheds mostly upright
                lie = wood && (!Whole || (hash >> 3) % 10 < 3);
                var cols = new List<float> { A0 };
                float a = A0;
                while (a < A1 - 1e-4f)
                {
                    float next = wood ? a + Mathf.Lerp(0.12f, 0.19f, (float)rnd.NextDouble()) : (Mathf.Floor(a / Quarter + 0.01f) + 1f) * Quarter;
                    if (next > A1 - (wood ? 0.07f : 0.003f)) next = A1;
                    cols.Add(next);
                    a = next;
                }
                _col = cols.ToArray();
                if (wood) Boards(rnd);
                var starts = new List<int> { 0 };
                for (int i = 1; i < _col.Length - 1; i++) if (_col[i] - _col[starts[starts.Count - 1]] >= 0.27f) starts.Add(i);
                starts.Add(_col.Length - 1);
                _chunkCol = starts.ToArray();
                _rows = Mathf.Max(1, Mathf.RoundToInt((B1 - B0) / RowHeight));
                _rowH = (B1 - B0) / _rows;
                _parts = new Part[(_chunkCol.Length - 1) * _rows];
                for (int i = 0; i < _parts.Length; i++) _parts[i] = new Part();
                Bars();

                Materials(scene, box);
                _go = new GameObject("B424 sheet " + index) { layer = box.gameObject.layer };
                SceneManager.MoveGameObjectToScene(_go, scene);
                int tiles = (_chunkCol.Length - 2 + PerTile) / PerTile;
                _meshes = new Mesh[tiles];
                _stale = new bool[tiles];
                _tris = new int[tiles];
                var mats = wood ? new[] { s_woodMat, s_woodHole, s_soot, s_timber, s_painted, s_woodHole }
                                : new[] { s_tin, s_tinHole, s_soot, s_timber, s_timber, s_woodHole };
                for (int i = 0; i < tiles; i++)
                {
                    var go = new GameObject("B424 sheet " + index + " tile " + i) { layer = box.gameObject.layer };
                    go.transform.SetParent(_go.transform, false);
                    _meshes[i] = new Mesh { name = "B424 sheet", indexFormat = IndexFormat.UInt32 };
                    _meshes[i].MarkDynamic();
                    go.AddComponent<MeshFilter>().sharedMesh = _meshes[i];
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = mats;
                    mr.shadowCastingMode = ShadowCastingMode.TwoSided;
                    mr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                }
                _frame = new Part();
                Frame(_frame);
                if (!Whole && cells == null) Surround(scene);
                Rebuild();
            }

            /// <summary>What makes one board unlike the next: its gaps, its seat, its picture; one or two of another colour, one or two whose
            /// top is broken off (only above the height of eyes: no new line of sight).</summary>
            private void Boards(System.Random rnd)
            {
                int n = _col.Length - 1;
                _gl = new float[n]; _gr = new float[n]; _off = new float[n]; _tilt = new float[n]; _end = new float[n]; _paint = new bool[n]; _span = new byte[n];
                float R(float x, float y) => Mathf.Lerp(x, y, (float)rnd.NextDouble());
                int last = -1;
                for (int k = 0; k < n; k++)
                {
                    bool wide = rnd.Next(4) == 0;
                    _gl[k] = k == 0 ? 0f : R(0.0006f, 0.0018f);
                    _gr[k] = k == n - 1 ? 0f : wide ? R(0.003f, 0.0055f) : R(0.0006f, 0.0022f);
                    _off[k] = R(0f, 0.005f);
                    _tilt[k] = R(-0.0022f, 0.0022f);
                    int s = rnd.Next(s_spans.Length);
                    if (s == last) s = (s + 3) % s_spans.Length;
                    _span[k] = (byte)(s | (rnd.Next(2) << 7));
                    last = s;
                }
                if (n >= 5) { _paint[1 + rnd.Next(n - 2)] = true; if (n >= 9 && rnd.Next(2) == 0) _paint[1 + rnd.Next(n - 2)] = true; }
                if (!lie && v1 - v0 > 2.05f && Whole)
                    for (int i = 0; i < 2; i++) { int k = 1 + rnd.Next(n - 2); if (!_paint[k]) _end[k] = R(0.05f, 0.15f); }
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

            private float Sag(float u, float v) => (Mathf.PerlinNoise(u * 1.9f + index * 3.7f, v * 1.6f + 5.1f) - 0.5f) * 0.016f;
            private float Corr(int k) => Wave * Mathf.Sin(_col[k] * Mathf.PI / (2f * Quarter));

            private int ColumnAt(float a)
            {
                int lo = 0, hi = _col.Length - 2;
                while (lo < hi) { int m = (lo + hi + 1) >> 1; if (_col[m] <= a) lo = m; else hi = m - 1; }
                return lo;
            }

            /// <summary>Depth of the sheet at (a, b) from its flat place. Tin: straight across a column, straight up a row.</summary>
            private float Depth(int k, int row, float a, float b)
            {
                float fu = (a - _col[k]) / (_col[k + 1] - _col[k]);
                if (wood) return -side * _off[k] + _tilt[k] * (fu - 0.5f) * 2f;
                float c = B0 + row * _rowH, d = c + _rowH;
                float fv = (b - c) / _rowH;
                float left = Corr(k) + Mathf.LerpUnclamped(Sag(_col[k], c), Sag(_col[k], d), fv);
                float right = Corr(k + 1) + Mathf.LerpUnclamped(Sag(_col[k + 1], c), Sag(_col[k + 1], d), fv);
                return Mathf.LerpUnclamped(left, right, fu);
            }

            /// <summary>A point on face <paramref name="s"/> (+1 or -1) of the sheet.</summary>
            public Vector3 Surface(float u, float v, int s, float lift) => At(u, v, SurfaceT(u, v, s, lift));

            private float SurfaceT(float u, float v, int s, float lift)
            {
                float a = lie ? v : u, b = lie ? u : v;
                int k = ColumnAt(a), row = Mathf.Clamp((int)((b - B0) / _rowH), 0, _rows - 1);
                return mid + s * (half + lift) + Depth(k, row, a, b);
            }

            /// <summary>Which board lies at a point, and its edges across (for what breaks).</summary>
            internal int BoardAt(float u, float v, out float a0, out float a1)
            {
                int k = ColumnAt(lie ? v : u);
                a0 = _col[k]; a1 = _col[k + 1];
                return k;
            }
            internal bool Lying => lie;

            // -------------------------------------------------------------------------------------------- what changed

            internal void Touch(float u, float v, float u2, float v2)
            {
                if (_parts == null || u2 < u0 || u > u1 || v2 < v0 || v > v1) return;
                float a = lie ? v : u, b = lie ? v2 : u2, c = lie ? u : v, d = lie ? u2 : v2;
                for (int i = 0; i + 1 < _chunkCol.Length; i++)
                {
                    if (_col[_chunkCol[i + 1]] < a || _col[_chunkCol[i]] > b) continue;
                    for (int j = 0; j < _rows; j++)
                    {
                        if (B0 + (j + 1) * _rowH < c || B0 + j * _rowH > d) continue;
                        _parts[j * (_chunkCol.Length - 1) + i].dirty = true;
                        Dirty = true;
                    }
                }
            }

            internal void TouchHole(Hole h)
            {
                float reach = h.r * 3f + 0.055f;
                Touch(h.su - reach, h.sv - reach, h.su + reach, h.sv + reach);
            }

            /// <summary>Cells of the wall under it went or came back: boards change over the length of their splinters.</summary>
            internal void TouchCells(float u, float v)
            {
                FrameAgain();
                float a = wood ? 0.10f : 0.17f, b = wood ? 0.24f : 0.17f;
                Touch(u - (lie ? b : a), v - (lie ? a : b), u + (lie ? b : a), v + (lie ? a : b));
            }

            /// <summary>Makes squares that changed for about <paramref name="budget"/> ms (at least one); the others stay as they are until the
            /// next frame, so that a blast costs no long frame.</summary>
            public void Rebuild(double budget = 1e9)
            {
                Dirty = false;
                int across = _chunkCol.Length - 1;
                bool slowly = budget < 1e8;
                // squares in one frame, the joining of them in the next: no frame bears both
                if (slowly && _toJoin > 0)
                {
                    bool more = false;
                    foreach (var p in _parts) more |= p.dirty;
                    if (!more || _toJoin >= 4) { _toJoin = 0; Dirty = more; Joined(across); return; }
                }
                _toJoin = slowly ? _toJoin + 1 : 0;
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
                if (slowly) { Dirty = true; return; }
                Joined(across);
            }

            private int _toJoin;

            private void Joined(int across)
            {
                long put = System.Diagnostics.Stopwatch.GetTimestamp();
                Triangles = 0;
                for (int tile = 0; tile < _meshes.Length; tile++)
                {
                    if (_stale[tile]) Assemble(tile, across);
                    Triangles += _tris[tile];
                }
                PutMs += NetWorld.Ms(put);
            }

            private void Assemble(int tile, int across)
            {
                _stale[tile] = false;
                s_v.Clear(); s_n.Clear(); s_t.Clear(); s_uv.Clear();
                System.Array.Clear(s_triN, 0, Subs);
                if (tile == 0) Append(_frame);
                for (int row = 0; row < _rows; row++)
                    for (int i = tile * PerTile; i < Mathf.Min(across, (tile + 1) * PerTile); i++) Append(_parts[row * across + i]);
                var mesh = _meshes[tile];
                mesh.Clear();
                mesh.subMeshCount = Subs;
                mesh.SetVertices(s_v);
                mesh.SetNormals(s_n);
                mesh.SetTangents(s_t);
                mesh.SetUVs(0, s_uv);
                int n = 0;
                for (int i = 0; i < Subs; i++) { mesh.SetTriangles(s_triA[i], 0, s_triN[i], i, false); n += s_triN[i] / 3; }
                mesh.RecalculateBounds();
                _tris[tile] = n;
            }

            private static void Append(Part p)
            {
                int b = s_v.Count;
                s_v.AddRange(p.v); s_n.AddRange(p.n); s_t.AddRange(p.t); s_uv.AddRange(p.uv);
                for (int k = 0; k < Subs; k++)
                {
                    var from = p.tri[k];
                    int n = from.Count, at = s_triN[k];
                    if (n == 0) continue;
                    if (s_triA[k].Length < at + n) System.Array.Resize(ref s_triA[k], Mathf.Max(at + n, s_triA[k].Length * 2));
                    var to = s_triA[k];
                    from.CopyTo(to, at);
                    for (int i = at; i < at + n; i++) to[i] += b;
                    s_triN[k] = at + n;
                }
            }

            // -------------------------------------------------------------------------------------------- one square

            private struct Cut { public float a, b, r, k; public Vector2 axis; }
            private static readonly List<Cut> s_cuts = new List<Cut>(64), s_cell = new List<Cut>(16);
            private Part _p;
            private int _k, _row, _s;
            private bool _cellsHere;

            /// <summary>Where the hole lies on the sheet: where its line meets it.</summary>
            public static void On(Hole h, int s, out float u, out float v, out float r)
            {
                u = h.su; v = h.sv;
                r = s == h.face ? h.r : h.r * 1.12f;
            }

            private float Field(float a, float b)
            {
                float best = 1f;
                for (int i = 0; i < s_cell.Count; i++)
                {
                    var c = s_cell[i];
                    float dx = a - c.a, dy = b - c.b;
                    float x = (dx * c.axis.x + dy * c.axis.y) / c.k, y = dy * c.axis.x - dx * c.axis.y;
                    float d = Mathf.Sqrt(x * x + y * y) - c.r;
                    if (d < best) best = d;
                }
                if (_cellsHere) best = Mathf.Min(best, cells.GoneSoft(a, b));      // tin only: there (a, b) is (u, v)
                return best;
            }

            private void Make(Part p, int chunk, int row)
            {
                p.dirty = false;
                p.Clear();
                _p = p; _row = row;
                int c0 = _chunkCol[chunk], c1 = _chunkCol[chunk + 1];
                float a = B0 + row * _rowH, b = row == _rows - 1 ? B1 : a + _rowH;
                float lo = _col[c0], hi = _col[c1];
                bool gone = cells != null && !wood && cells.GoneIn(Mathf.Max(0f, lo - 0.1f), Mathf.Max(0f, a - 0.1f), hi + 0.1f, b + 0.1f);
                s_cuts.Clear();
                foreach (var h in holes)
                {
                    if (!Shown(h) || wood && h.kind == Dent) continue;
                    float ca = lie ? h.sv : h.su, cb = lie ? h.su : h.sv;
                    float k = Oval(h, 2f * SkinAt, out Vector2 axis);
                    if (lie) axis = new Vector2(axis.y, axis.x);
                    float r0 = Opening(h, false, wood), rc = wood ? r0 + 0.0012f : DishRadius(h) * 0.94f;
                    k = (rc + (k - 1f) * r0) / rc;
                    float m = rc * k;
                    if (ca + m < lo || ca - m > hi || cb + m < a || cb - m > b) continue;
                    s_cuts.Add(new Cut { a = ca, b = cb, r = rc, k = k, axis = axis });
                }
                for (_k = c0; _k < c1; _k++)
                {
                    float x0 = _col[_k], x1 = _col[_k + 1];
                    s_cell.Clear();
                    foreach (var c in s_cuts) { float m = c.r * c.k; if (c.a + m >= x0 && c.a - m <= x1) s_cell.Add(c); }
                    if (wood) { _cellsHere = false; MakeBoard(x0 + _gl[_k], x1 - _gr[_k], a, b); continue; }
                    _cellsHere = gone && cells.GoneIn(Mathf.Max(0f, x0 - 0.1f), Mathf.Max(0f, a - 0.1f), x1 + 0.1f, b + 0.1f);
                    for (_s = 1; _s >= -1; _s -= 2)
                        if (s_cell.Count == 0 && !_cellsHere) Quad(x0, a, x1, b); else Split(x0, a, x1, b);
                }
                foreach (var h in holes)
                {
                    if (!Shown(h)) continue;
                    float ca = lie ? h.sv : h.su, cb = lie ? h.su : h.sv;
                    if (ca < lo || ca >= hi || cb < a || cb >= b) continue;
                    for (_s = 1; _s >= -1; _s -= 2) Dress(h);
                    InFrame(h);
                }
                if (gone) Tongues(lo, a, hi, b);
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
                        near = s_cell[i].a + m > a && s_cell[i].a - m < b && s_cell[i].b + m > c && s_cell[i].b - m < d;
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

            private void Clip(Vector2 a, Vector2 b, Vector2 c)
            {
                float fa = Field(a.x, a.y), fb = Field(b.x, b.y), fc = Field(c.x, c.y);
                int n = 0;
                Edge(a, fa, b, fb, ref n); Edge(b, fb, c, fc, ref n); Edge(c, fc, a, fa, ref n);
                if (n < 3) return;
                int at = _p.v.Count;
                for (int i = 0; i < n; i++) Vert(s_poly[i].x, s_poly[i].y);
                for (int i = 2; i < n; i++) Index(_p.tri[SkinOf(_k)], at, at + i - 1, at + i);
            }

            private static void Edge(Vector2 x, float fx, Vector2 y, float fy, ref int n)
            {
                if (fx >= 0f) s_poly[n++] = x;
                if (fx >= 0f != fy >= 0f) s_poly[n++] = Vector2.Lerp(x, y, fx / (fx - fy));
            }

            private int SkinOf(int k) => wood && _paint[k] && s_painted != s_woodMat ? Painted : Sheet;

            /// <summary>Three corners, turned so that the face looks the way of its normals.</summary>
            private void Index(List<int> list, int a, int b, int c)
            {
                bool flip = Vector3.Dot(Vector3.Cross(_p.v[b] - _p.v[a], _p.v[c] - _p.v[a]), _p.n[a]) < 0f;
                list.Add(a); list.Add(flip ? c : b); list.Add(flip ? b : c);
            }

            private void Quad(float a, float c, float b, float d)
            {
                int at = _p.v.Count;
                Vert(a, c); Vert(a, d); Vert(b, d); Vert(b, c);
                var list = _p.tri[SkinOf(_k)];
                Index(list, at, at + 1, at + 2);
                Index(list, at, at + 2, at + 3);
            }

            private Vector2 TinUv(int plate, float u, float v)
                => new Vector2((u + index * 0.91f) / TexMetres + CellWall.Hash01(plate, 1, index), v / TexMetres + CellWall.Hash01(plate, 2, index));

            private static int PlateOf(float u) => (int)(u / 0.9f);

            private void Vert(float a, float b)
            {
                float t = mid + _s * half + Depth(_k, _row, a, b);
                if (wood) { BoardVert(At(lie ? b : a, lie ? a : b, t), a, b, normal * _s, _k); return; }
                _p.v.Add(At(a, b, t));
                float slope = Wave * Mathf.PI / (2f * Quarter) * Mathf.Cos(a * Mathf.PI / (2f * Quarter));
                _p.n.Add((normal - along * slope).normalized * _s);
                _p.t.Add(new Vector4(along.x, along.y, along.z, _s));
                _p.uv.Add(TinUv(PlateOf((_col[_k] + _col[_k + 1]) * 0.5f), a, b));
            }

            // -------------------------------------------------------------------------------------------- boards

            /// <summary>Where the planks of the photograph lie: from joint to joint (0 to 1 across the picture), eight rows.</summary>
            private static readonly Vector3[] s_spans =
            {
                new Vector3(7, 0.372f, 0.880f), new Vector3(6, 0.436f, 0.980f), new Vector3(5, 0.032f, 0.556f), new Vector3(5, 0.576f, 1.012f),
                new Vector3(4, 0.455f, 1.050f), new Vector3(3, 0.698f, 1.376f), new Vector3(2, -0.022f, 0.478f), new Vector3(1, 0.240f, 0.744f), new Vector3(1, 0.764f, 1.218f),
                new Vector3(0, 0.374f, 0.916f)
            };

            private const int Fold = 5;       // rows from one end of the picture's plank to the other; then back

            /// <summary>A vertex of a board: the plank of the photograph laid along it, there and back, so that no joint shows.</summary>
            private void BoardVert(Vector3 at, float a, float b, Vector3 n, int k)
            {
                float g = Mathf.Clamp01((a - _col[k]) / (_col[k + 1] - _col[k]));
                // every board turns at a height of its own: turns side by side drew butterflies over the wall
                int from = (k * 7 + index * 3 + (_span[k] & 127)) % (Fold * 2);
                float w = ((b - B0) / _rowH + from) / Fold;
                int leg = Mathf.FloorToInt(Mathf.Clamp((_row + from + 0.5f) / Fold, 0f, 99f));
                w = Mathf.Clamp(w - leg, -0.2f, 1.2f);
                bool back = (leg & 1) == 1 != (_span[k] >= 128);
                if (back) w = 1f - w;
                Vector3 run = AlongDir * (back ? -1f : 1f);
                _p.v.Add(at); _p.n.Add(n);
                if (SkinOf(k) == Painted)
                {
                    _p.uv.Add(new Vector2((b * 0.42f + k * 0.371f) * (back ? 1f : 1f), ((k * 3 & 3) + 0.04f + 0.92f * g) / 4f));
                    run = AlongDir;
                }
                else if (s_woodPhoto)
                {
                    var sp = s_spans[_span[k] & 127];
                    _p.uv.Add(new Vector2(Mathf.LerpUnclamped(sp.y, sp.z, 0.05f + 0.9f * w), (sp.x + 0.045f + 0.91f * g) / 8f));
                }
                else
                {
                    _p.uv.Add(new Vector2(((k * 5 + index & 7) + g) / 8f, b / TexMetres + k * 0.137f));
                    _p.t.Add(new Vector4(AcrossDir.x, AcrossDir.y, AcrossDir.z, 1f));
                    return;
                }
                if (Mathf.Abs(Vector3.Dot(n, run)) > 0.9f) run = AcrossDir;
                _p.t.Add(new Vector4(run.x, run.y, run.z, Mathf.Sign(Vector3.Dot(Vector3.Cross(n, run), AcrossDir))));
            }

            private struct Seg { public float a, b; public bool brokenA, brokenB; }
            private List<Seg> _segsNow;             // of the board looked at now
            private List<Seg>[] _stands;           // kept until the wall behind loses or gets back cells

            /// <summary>The stretches of a board that still stand: broken across where the wall lost its cells under half its width.</summary>
            private void Standing(int k)
            {
                _stands ??= new List<Seg>[_col.Length];
                _segsNow = _stands[k];
                if (_segsNow != null) return;
                _segsNow = _stands[k] = new List<Seg>(2);
                float top = B1 - _end[k];
                if (cells == null) { _segsNow.Add(new Seg { a = B0, b = top, brokenB = _end[k] > 0f }); return; }
                float x0 = _col[k], x1 = _col[k + 1], step = 0.025f;
                int n = Mathf.Max(1, Mathf.CeilToInt((B1 - B0) / step));
                bool on = false; float from = 0f; bool fromBroken = false;
                for (int i = 0; i <= n; i++)
                {
                    float b = i == n ? B1 : B0 + i * step;
                    bool solid = false;
                    if (i < n)
                    {
                        int gone = 0;
                        for (int j = 0; j < 4; j++)
                        {
                            float x = Mathf.Lerp(x0, x1, (j + 0.5f) / 4f), y = b + step * 0.5f;
                            if (lie ? cells.GoneAt(y, x) : cells.GoneAt(x, y)) gone++;
                        }
                        solid = gone < 2;
                    }
                    if (solid && !on) { on = true; from = b; fromBroken = i > 0; }
                    else if (!solid && on)
                    {
                        on = false;
                        float e = Mathf.Min(b, top);
                        // no two boards broke at the same height
                        float s = fromBroken ? from - 0.06f * CellWall.Hash01(k, Mathf.RoundToInt(from * 20f), index + 5) : from;
                        if (i < n) e += 0.06f * CellWall.Hash01(k, Mathf.RoundToInt(e * 20f), index + 9);
                        if (e - s > 0.05f) _segsNow.Add(new Seg { a = s, b = e, brokenA = fromBroken, brokenB = i < n || _end[k] > 0f });
                    }
                }
            }

            private void MakeBoard(float x0, float x1, float a, float b)
            {
                Standing(_k);
                bool lastRow = _row == _rows - 1;
                for (int i = 0; i < _segsNow.Count; i++)
                {
                    var g = _segsNow[i];
                    float len = g.b - g.a;
                    float za = g.brokenA ? Mathf.Min(0.05f + 0.10f * CellWall.Hash01(_k, 71 + i, index), len * 0.45f) : 0f, zb = g.brokenB ? Mathf.Min(0.05f + 0.10f * CellWall.Hash01(_k, 81 + i, index), len * 0.45f) : 0f;
                    float s = g.a + za, e = g.b - zb;
                    float c = Mathf.Max(a, s), d = Mathf.Min(b, e);
                    if (d - c > 0.0005f)
                    {
                        for (_s = 1; _s >= -1; _s -= 2)
                            if (s_cell.Count == 0) Quad(x0, c, x1, d); else Split(x0, c, x1, d);
                        Sides(x0, x1, c, d);
                        if (!g.brokenA && c <= g.a + 1e-4f) Cap(x0, x1, c, -1f);
                        if (!g.brokenB && d >= g.b - 1e-4f) Cap(x0, x1, d, 1f);
                    }
                    if (g.brokenA && s >= a && (s < b || lastRow)) BrokenEnd(x0, x1, s, g.a, i * 2);
                    if (g.brokenB && e >= a && (e < b || lastRow)) BrokenEnd(x0, x1, e, g.b, i * 2 + 1);
                }
            }

            private float BoardT(int s, float a, float b) => mid + s * half + Depth(_k, _row, a, b);
            private Vector3 AtAB(float a, float b, float t) => At(lie ? b : a, lie ? a : b, t);

            /// <summary>The narrow faces of a board: what the light in the gaps falls on.</summary>
            private void Sides(float x0, float x1, float c, float d)
            {
                for (int e = 0; e < 2; e++)
                {
                    float x = e == 0 ? x0 : x1, inside = e == 0 ? x0 + 0.018f : x1 - 0.018f;
                    Vector3 n = AcrossDir * (e == 0 ? -1f : 1f);
                    int at = _p.v.Count;
                    BoardVert(AtAB(x, c, BoardT(-1, x, c)), x, c, n, _k); BoardVert(AtAB(x, d, BoardT(-1, x, d)), x, d, n, _k);
                    BoardVert(AtAB(x, d, BoardT(1, x, d)), inside, d, n, _k); BoardVert(AtAB(x, c, BoardT(1, x, c)), inside, c, n, _k);
                    var list = _p.tri[SkinOf(_k)];
                    Index(list, at, at + 1, at + 2); Index(list, at, at + 2, at + 3);
                }
            }

            /// <summary>A sawn end.</summary>
            private void Cap(float x0, float x1, float b, float way)
            {
                Vector3 n = AlongDir * way;
                int at = _p.v.Count;
                BoardVert(AtAB(x0, b, BoardT(-1, x0, b)), x0, b, n, _k); BoardVert(AtAB(x1, b, BoardT(-1, x1, b)), x1, b, n, _k);
                BoardVert(AtAB(x1, b, BoardT(1, x1, b)), x1, b - way * 0.02f, n, _k); BoardVert(AtAB(x0, b, BoardT(1, x0, b)), x0, b - way * 0.02f, n, _k);
                Index(_p.tri[Sheet], at, at + 1, at + 2); Index(_p.tri[Sheet], at, at + 2, at + 3);
            }

            private static readonly float[] s_x = new float[24], s_h = new float[24];

            /// <summary>Where a board broke across the grain: long splinters of unlike length on both faces, and pale torn fibres between.</summary>
            private void BrokenEnd(float x0, float x1, float from, float to, int which)
            {
                float zone = to - from;         // signed: the way the broken end points
                int n = Mathf.Clamp(Mathf.RoundToInt((x1 - x0) / 0.008f), 7, 22);
                for (int layer = -1; layer <= 1; layer++)
                {
                    int seed = index * 977 + _k * 131 + which * 17 + layer * 5;
                    for (int i = 0; i <= n; i++)
                    {
                        s_x[i] = Mathf.Lerp(x0, x1, (i + (i == 0 || i == n ? 0f : (CellWall.Hash01(i, 1, seed) - 0.5f) * 0.95f)) / n);
                        float big = CellWall.Hash01((i + _k) / 4, 2, index * 977 + _k * 131 + which * 17);       // whole parts of the width broke further out
                        float tooth = CellWall.Hash01(i, 3, seed);
                        s_h[i] = Mathf.Clamp01(0.03f + 0.40f * big + 0.12f * tooth + 0.62f * Mathf.Pow(tooth, 6f) * (layer == 0 ? 1.2f : 1f));
                    }
                    if (layer != 0)
                    {
                        _s = layer;
                        var list = _p.tri[SkinOf(_k)];
                        for (int i = 0; i < n; i++)
                        {
                            int at = _p.v.Count;
                            Vert(s_x[i], from); Vert(s_x[i], from + zone * s_h[i]); Vert(s_x[i + 1], from + zone * s_h[i + 1]); Vert(s_x[i + 1], from);
                            Index(list, at, at + 1, at + 2); Index(list, at, at + 2, at + 3);
                        }
                        continue;
                    }
                    // the torn heart of the board
                    for (int i = 0; i < n; i++)
                    {
                        float lean0 = (CellWall.Hash01(i, 5, seed) - 0.5f) * 0.012f, lean1 = (CellWall.Hash01(i + 1, 5, seed) - 0.5f) * 0.012f;
                        Vector3 p0 = AtAB(s_x[i], from, BoardT(0, s_x[i], from)), p1 = AtAB(s_x[i], from + zone * s_h[i], BoardT(0, s_x[i], from) + lean0);
                        Vector3 p2 = AtAB(s_x[i + 1], from + zone * s_h[i + 1], BoardT(0, s_x[i + 1], from) + lean1), p3 = AtAB(s_x[i + 1], from, BoardT(0, s_x[i + 1], from));
                        float gx = (which + i) % 4 + 0.38f + 0.2f * CellWall.Hash01(i, 6, seed), gy = 2f + (i & 1);
                        Loose4(p0, p1, p2, p3, new Vector2(gx / 4f, (gy + 0.62f) / 4f), new Vector2(gx / 4f, (gy + 0.92f) / 4f), new Vector2((gx + 0.05f) / 4f, (gy + 0.92f) / 4f), new Vector2((gx + 0.05f) / 4f, (gy + 0.62f) / 4f));
                    }
                }
            }

            /// <summary>A small four-cornered piece seen from both sides, in the picture round the holes.</summary>
            private void Loose4(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, int into = Round, int back = Round)
            {
                Vector3 n = Vector3.Cross(c - a, d - b);
                if (n.sqrMagnitude < 1e-14f) return;
                n.Normalize();
                for (int f = 1; f >= -1; f -= 2)
                {
                    int at = _p.v.Count;
                    _p.v.Add(a); _p.v.Add(b); _p.v.Add(c); _p.v.Add(d);
                    _p.uv.Add(ua); _p.uv.Add(ub); _p.uv.Add(uc); _p.uv.Add(ud);
                    for (int i = 0; i < 4; i++) { _p.n.Add(n * f); _p.t.Add(new Vector4(along.x, along.y, along.z, 1f)); }
                    var list = _p.tri[f > 0 ? into : back];
                    Index(list, at, at + 1, at + 2); Index(list, at, at + 2, at + 3);
                }
            }

            // -------------------------------------------------------------------------------------------- torn tin

            private static readonly List<(Vector2 at, Vector2 into, float roll)> s_torn = new List<(Vector2, Vector2, float)>(64);

            /// <summary>Where a piece was torn out of the tin, long tongues of the sheet hang bent at its edge.</summary>
            private void Tongues(float u, float v, float u2, float v2)
            {
                s_torn.Clear();
                cells.TornEdge(u, v, u2, v2, index, s_torn);
                foreach (var t in s_torn)
                {
                    if (t.roll > 0.17f) continue;
                    int seed = Mathf.RoundToInt(t.at.x * 20f) * 733 + Mathf.RoundToInt(t.at.y * 20f) * 19 + index;
                    float R(int i, float x, float y) => Mathf.Lerp(x, y, CellWall.Hash01(i, 11, seed));
                    // from the hole towards the metal until there is some
                    Vector2 q = t.at, step = -t.into * 0.008f;
                    int guard = 0;
                    while (guard++ < 14 && cells.GoneSoft(q.x, q.y) < 0.002f) q += step;
                    if (guard >= 14) continue;
                    q += step;
                    float turn = R(1, -0.7f, 0.7f), c = Mathf.Cos(turn), s = Mathf.Sin(turn);
                    Vector2 dir = new Vector2(t.into.x * c - t.into.y * s, t.into.x * s + t.into.y * c), wide = new Vector2(-dir.y, dir.x);
                    float w = R(2, 0.018f, 0.042f), len = R(3, 0.05f, 0.15f), bend = R(4, 0.7f, 2.9f), lead = R(5, -0.5f, 0.5f);
                    int way = cells.TornTowards != 0 ? cells.TornTowards : -side;
                    if (R(6, 0f, 1f) < 0.2f) way = -way;
                    int plate = PlateOf(q.x);
                    const int N = 7;
                    float x = 0f, z = 0f;
                    for (int i = 0; i <= N; i++)
                    {
                        float f = i / (float)N, ang = bend * f * f;
                        if (i > 0) { x += len / N * Mathf.Cos(ang); z += len / N * Mathf.Sin(ang); }
                        float ww = w * Mathf.Pow(1f - f, 0.7f) * (1f + 0.25f * (CellWall.Hash01(i, 12, seed) - 0.5f));
                        Vector2 m = q + dir * x + wide * (lead * w * f);
                        Vector2 l = m - wide * ww, r = m + wide * ww;
                        s_ta[i] = Tongue(l, z * way + 0.004f * f * Mathf.Sin(f * 5f + seed)); s_tb[i] = Tongue(r, z * way);
                        s_ua[i] = TinUv(plate, q.x + dir.x * f * len - wide.x * ww, q.y + dir.y * f * len - wide.y * ww);
                        s_ub[i] = TinUv(plate, q.x + dir.x * f * len + wide.x * ww, q.y + dir.y * f * len + wide.y * ww);
                    }
                    for (int i = 0; i < N; i++) Loose4(s_ta[i], s_ta[i + 1], s_tb[i + 1], s_tb[i], s_ua[i], s_ua[i + 1], s_ub[i + 1], s_ub[i], Sheet, Sheet);
                }
            }

            private static readonly Vector3[] s_ta = new Vector3[8], s_tb = new Vector3[8];
            private static readonly Vector2[] s_ua = new Vector2[8], s_ub = new Vector2[8];

            private Vector3 Tongue(Vector2 q, float z)
                => At(q.x, q.y, SurfaceT(Mathf.Clamp(q.x, u0, u1), Mathf.Clamp(q.y, v0, v1), 1, 0f) + z);

            // -------------------------------------------------------------------------------------------- the frame

            private struct Bar { public float u0, v0, u1, v1, t0, t1; public bool lies; }      // t0 at the sheet, t1 away from it
            private readonly List<Bar> _bars = new List<Bar>(12);
            private readonly List<float> _rails = new List<float>(6);      // heights (or, under lying boards, places along) where nails go

            /// <summary>The timbers behind the sheet: end posts, a top and a foot rail, posts and rails between.</summary>
            private void Bars()
            {
                _bars.Clear(); _rails.Clear();
                float back = -side * (thick * 0.5f - 0.0005f), near = mid - side * (wood ? half + 0.004f : 0.0165f);      // behind the waves
                bool deepWall = thick > 0.2f;
                float post = deepWall ? near - side * 0.09f : back;                 // the posts of a very thick wall do not fill it
                float rail = Mathf.Abs(back - near) > 0.07f ? near - side * Mathf.Min(0.05f, Mathf.Abs(back - near) * 0.6f) : back;
                float w = deepWall ? 0.05f : 0.06f, wide = u1 - u0, high = v1 - v0;
                void Add(float a, float c, float b, float d, float t, bool lies) => _bars.Add(new Bar { u0 = a, v0 = c, u1 = b, v1 = d, t0 = near, t1 = t, lies = lies });
                Add(u0, v0, u0 + w, v1, back, false);
                Add(u1 - w, v0, u1, v1, back, false);
                Add(u0 + w, v1 - 0.05f, u1 - w, v1, back, true);
                Add(u0 + w, v0, u1 - w, v0 + 0.07f, deepWall && v0 < 0.05f ? post : back, true);
                int posts = Mathf.Max(0, Mathf.RoundToInt(wide / (lie ? 0.75f : 1.25f)) - 1);
                for (int i = 1; i <= posts; i++)
                {
                    float u = Mathf.Lerp(u0, u1, i / (posts + 1f)) + (CellWall.Hash01(i, 21, index) - 0.5f) * 0.12f;
                    Add(u - 0.03f, v0 + 0.07f, u + 0.03f, v1 - 0.05f, post, false);
                }
                if (!lie)
                {
                    int rails = Mathf.Max(0, Mathf.RoundToInt(high / 0.95f) - 1);
                    for (int i = 1; i <= rails; i++)
                    {
                        float v = Mathf.Lerp(v0, v1, i / (rails + 1f)) + (CellWall.Hash01(i, 22, index) - 0.5f) * 0.08f;
                        float a = u0 + w;
                        // between the posts
                        for (int k = 0; k <= posts; k++)
                        {
                            float b = k < posts ? _bars[4 + k].u0 : u1 - w, next = k < posts ? _bars[4 + k].u1 : 0f;
                            Add(a, v - 0.035f, b, v + 0.035f, rail, true);
                            a = next;
                        }
                        _rails.Add(v);
                    }
                    _rails.Add(v0 + 0.035f); _rails.Add(v1 - 0.025f);
                }
                else
                {
                    _rails.Add(u0 + w * 0.5f); _rails.Add(u1 - w * 0.5f);
                    for (int i = 0; i < posts; i++) _rails.Add((_bars[4 + i].u0 + _bars[4 + i].u1) * 0.5f);
                }
            }

            /// <summary>The place along the wall nearest to <paramref name="u"/> with no upright timber within 13 cm (for pictures).</summary>
            internal float Between(float u, float v)
            {
                bool Free(float x) { foreach (var b in _bars) if (!b.lies && x > b.u0 - 0.13f && x < b.u1 + 0.13f) return false; return x > u0 + 0.15f && x < u1 - 0.15f; }
                float at = u;
                for (float d = 0f; d < 1.2f; d += 0.02f) { if (Free(u + d)) { at = u + d; break; } if (Free(u - d)) { at = u - d; break; } }
                if (wood && !lie) { int k = ColumnAt(at); at = (_col[k] + _col[k + 1]) * 0.5f; }      // on a board, not on a gap
                return at;
            }

            /// <summary>The first timber a line meets, given from a point of the wall (u, v, depth) on, and how far along.</summary>
            private int BarHit(Vector3 o, Vector3 d, float most, out float at)
            {
                int best = -1; at = most;
                for (int i = 0; i < _bars.Count; i++)
                {
                    var b = _bars[i];
                    float lo = 0f, hi = at;
                    if (!Slab(o.x, d.x, b.u0, b.u1, ref lo, ref hi) || !Slab(o.y, d.y, b.v0, b.v1, ref lo, ref hi)
                        || !Slab(o.z, d.z, Mathf.Min(b.t0, b.t1), Mathf.Max(b.t0, b.t1), ref lo, ref hi) || lo >= at) continue;
                    if (cells != null && cells.GoneAt(Mathf.Clamp(o.x + d.x * lo, 0.01f, len - 0.01f), Mathf.Clamp(o.y + d.y * lo, 0.01f, height - 0.01f))) continue;
                    at = lo; best = i;
                }
                return best;
            }

            private static bool Slab(float o, float d, float a, float b, ref float lo, ref float hi)
            {
                if (Mathf.Abs(d) < 1e-7f) return o >= a && o <= b;
                float x = (a - o) / d, y = (b - o) / d;
                if (x > y) { float q = x; x = y; y = q; }
                lo = Mathf.Max(lo, x); hi = Mathf.Min(hi, y);
                return lo <= hi;
            }

            private Vector3 Local(Vector3 world) { Vector3 d = world - origin; return new Vector3(Vector3.Dot(d, along), d.y, Vector3.Dot(d, normal)); }
            private Vector3 LocalDir(Vector3 d) => new Vector3(Vector3.Dot(d, along), d.y, Vector3.Dot(d, normal));

            internal int BoardCount => _col.Length - 1;
            internal void BoardSpan(int k, out float a0, out float a1) { a0 = _col[k]; a1 = _col[k + 1]; }

            /// <summary>Whether a length of board still hangs on a rail: on the lowest or highest one, or, when it is more than a stub, on any.</summary>
            internal bool Nailed(float lo, float hi)
            {
                float first = float.MaxValue, last = float.MinValue;
                foreach (float r in _rails) { first = Mathf.Min(first, r); last = Mathf.Max(last, r); }
                foreach (float r in _rails)
                    if (r > lo - 0.02f && r < hi + 0.02f && (r == first || hi - lo > (r == last ? 0.18f : 0.24f))) return true;
                return false;
            }

            /// <summary>Whether the sheet is gone at a point of it.</summary>
            internal bool OpenAt(Vector3 point)
            {
                if (gone) return true;
                Vector3 l = Local(point);
                return cells != null && cells.GoneAt(Mathf.Clamp(l.x, 0.01f, len - 0.01f), Mathf.Clamp(l.y, 0.01f, height - 0.01f));
            }

            /// <summary>Whether light that travels along <paramref name="travel"/> through the hole is stopped by the frame, before or behind the
            /// sheet; and the point from which it comes into the wall (to look for its source from there).</summary>
            internal bool FrameStops(Hole h, Vector3 travel, out Vector3 outside)
            {
                Vector3 o = new Vector3(h.su, h.sv, mid), d = LocalDir(travel);
                bool towards = d.z * side < 0f;         // leaves on the side of the frame
                float through = (thick * 0.5f + Mathf.Abs(mid)) / Mathf.Max(0.05f, Mathf.Abs(d.z)), rest = Mathf.Max(0.002f, (thick * 0.5f - Mathf.Abs(mid)) / Mathf.Max(0.05f, Mathf.Abs(d.z)));
                bool stopped = BarHit(o, towards ? d : -d, through, out _) >= 0;
                outside = At(h.su, h.sv, mid) - travel * ((towards ? rest : through) + 0.05f);
                return stopped;
            }

            /// <summary>Where a round is seen to strike and to leave: on the sheet, or on a timber of the frame that stands in its line.</summary>
            internal void Struck(Vector3 point, Vector3 dir, out Vector3 at, out Vector3 leaves)
            {
                float dn = Vector3.Dot(dir, normal), z = Vector3.Dot(point - origin, normal);
                float k = (mid - z) / dn;
                at = point + dir * Mathf.Max(0f, k - half / Mathf.Abs(dn));
                leaves = point + dir * (k + half / Mathf.Abs(dn));
                Vector3 o = Local(point), d = LocalDir(dir);
                int bar = BarHit(o, d, (thick + 0.05f) / Mathf.Abs(dn), out float first);
                if (bar < 0) return;
                var b = _bars[bar];
                if (dn * side < 0f) leaves = point + dir * Mathf.Max(k, (b.t1 - z) / dn);
                else at = point + dir * Mathf.Min(first, Mathf.Max(0f, k));
            }

            /// <summary>Screw or nail heads in rows on the timbers, on the face the sheet is nailed on.</summary>
            private void Heads(Part p)
            {
                void Head(float u, float v, float r)
                {
                    if (cells != null && (wood ? cells.GoneAt(u, v) : cells.GoneSoft(u, v) < 0.02f)) return;
                    Vector3 c = Surface(u, v, side, 0.0004f), n = normal * side;
                    int at = p.v.Count;
                    Vector2 swatch = wood ? new Vector2(0.125f, 0.125f) : SwatchAt(12, Vector2.zero);
                    for (int i = 0; i <= 6; i++)
                    {
                        float a = i * Mathf.PI / 3f;
                        Vector3 o = along * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                        p.v.Add(i == 6 ? c + n * (wood ? 0.0008f : 0.003f) : c + o * r);
                        p.n.Add(i == 6 ? n : (n + o * (wood ? 0.3f : 0.8f)).normalized);
                        p.t.Add(new Vector4(along.x, along.y, along.z, side));
                        p.uv.Add(swatch);
                    }
                    for (int i = 0; i < 6; i++) Index(p.tri[Round], at + i, at + (i + 1) % 6, at + 6);
                }
                foreach (float r in _rails)
                {
                    if (!wood)
                        for (float u = (Mathf.Floor(u0 / 0.152f) + 1f) * 0.152f + (side > 0 ? 1f : 3f) * Quarter; u < u1 - 0.02f; u += 0.152f) Head(u, r, 0.0046f);
                    else
                        for (int k = 0; k + 1 < _col.Length; k++)
                        {
                            float w = _col[k + 1] - _col[k];
                            for (int e = 0; e < 2; e++)
                            {
                                float a = _col[k] + w * (e == 0 ? 0.2f : 0.8f) + (CellWall.Hash01(k, e + 31, index) - 0.5f) * 0.02f, b = r + (CellWall.Hash01(k, e + 33, index) - 0.5f) * 0.025f;
                                if (b > B1 - _end[k] - 0.03f) continue;
                                Head(lie ? b : a, lie ? a : b, 0.0034f);
                            }
                        }
                }
            }

            private void Frame(Part p)
            {
                _p = p;
                int row = _row; _row = 0;
                Heads(p);
                foreach (var b in _bars)
                {
                    float len0 = b.lies ? b.u1 - b.u0 : b.v1 - b.v0;
                    // in short lengths: one that stood on wall which is gone went with it
                    int legs = Mathf.Max(1, Mathf.CeilToInt(len0 / 1.4f)), n = legs * (cells != null ? Mathf.CeilToInt(len0 / legs / 0.2f) : 1);
                    var stands = new bool[n];
                    for (int i = 0; i < n; i++)
                    {
                        float g = (i + 0.5f) / n, u = b.lies ? Mathf.Lerp(b.u0, b.u1, g) : (b.u0 + b.u1) * 0.5f, v = b.lies ? (b.v0 + b.v1) * 0.5f : Mathf.Lerp(b.v0, b.v1, g);
                        stands[i] = cells == null || !cells.GoneAt(Mathf.Clamp(u, 0.01f, len - 0.01f), Mathf.Clamp(v, 0.01f, height - 0.01f));
                    }
                    // a short length that hangs on nothing went too
                    for (int i = 0; i < n; i++)
                    {
                        if (!stands[i]) continue;
                        int e = i;
                        while (e < n && stands[e]) e++;
                        if (i > 0 && e < n && (e - i) * len0 / n < 0.5f) for (int j = i; j < e; j++) stands[j] = false;
                        i = e;
                    }
                    for (int i = 0; i < n; i++)
                    {
                        if (!stands[i]) continue;
                        float f = i / (float)n, g = (i + 1f) / n;
                        float a = b.lies ? Mathf.Lerp(b.u0, b.u1, f) : b.u0, a2 = b.lies ? Mathf.Lerp(b.u0, b.u1, g) : b.u1;
                        float c = b.lies ? b.v0 : Mathf.Lerp(b.v0, b.v1, f), c2 = b.lies ? b.v1 : Mathf.Lerp(b.v0, b.v1, g);
                        Beam(p, a, c, a2, c2, Mathf.Min(b.t0, b.t1), Mathf.Max(b.t0, b.t1), b.lies, f * len0, len0 / legs);
                    }
                }
                if (Whole) { _row = row; return; }
                // a piece let into a wall: a batten round it on each face
                float face = thick * 0.5f;
                for (int s = 1; s >= -1; s -= 2)
                {
                    float a = s > 0 ? face - 0.002f : -face - 0.018f, b = a + 0.020f;
                    Beam(p, u0 - 0.05f, v0, u0 + 0.02f, v1 + 0.05f, a, b, false, 0f, v1 - v0 + 0.05f);
                    Beam(p, u1 - 0.02f, v0, u1 + 0.05f, v1 + 0.05f, a, b, false, 0f, v1 - v0 + 0.05f);
                    Beam(p, u0 + 0.02f, v1 - 0.02f, u1 - 0.02f, v1 + 0.05f, a, b, true, 0f, u1 - u0);
                    if (v0 > 0.05f) Beam(p, u0 + 0.02f, v0 - 0.05f, u1 - 0.02f, v0 + 0.02f, a, b, true, 0f, u1 - u0);
                }
                _row = row;
            }

            /// <summary>A length of timber; the picture runs along it.</summary>
            private void Beam(Part p, float a, float c, float b, float d, float t0, float t1, bool lies, float s0, float leg)
            {
                Vector3 run = lies ? along : Vector3.up, over = lies ? Vector3.up : along;
                var sp = s_spans[(Mathf.Abs(Mathf.RoundToInt((a + c * 3f) * 7f)) + index) % s_spans.Length];
                void Face(Vector3 n, Vector3 q0, Vector3 q1, Vector3 q2, Vector3 q3, bool end)
                {
                    int at = p.v.Count;
                    void V(Vector3 q)
                    {
                        Vector3 l = q - At(a, c, t0);
                        float x = Vector3.Dot(l, run), y = Mathf.Abs(Vector3.Dot(l, over)) + Mathf.Abs(Vector3.Dot(l, normal));
                        float w = Mathf.PingPong((s0 + x) / leg, 1f);
                        p.v.Add(q); p.n.Add(n);
                        p.uv.Add(s_woodPhoto ? new Vector2(Mathf.Lerp(sp.y, sp.z, w), (sp.x + 0.06f + 0.88f * Mathf.Repeat(y / 0.16f, 1f)) / 8f) : new Vector2(Mathf.Repeat(y, 0.17f) * 0.7f, x / TexMetres));
                        Vector3 t = end ? over : run;
                        p.t.Add(new Vector4(t.x, t.y, t.z, Mathf.Sign(Vector3.Dot(Vector3.Cross(n, t), over) + 0.001f)));
                    }
                    V(q0); V(q1); V(q2); V(q3);
                    Index(p.tri[Timber], at, at + 1, at + 2); Index(p.tri[Timber], at, at + 2, at + 3);
                }
                Vector3 p000 = At(a, c, t0), p100 = At(b, c, t0), p110 = At(b, d, t0), p010 = At(a, d, t0);
                Vector3 p001 = At(a, c, t1), p101 = At(b, c, t1), p111 = At(b, d, t1), p011 = At(a, d, t1);
                Face(normal, p001, p101, p111, p011, false); Face(-normal, p000, p010, p110, p100, false);
                Face(along, p100, p101, p111, p110, lies); Face(-along, p000, p010, p011, p001, lies);
                Face(Vector3.up, p010, p011, p111, p110, !lies); Face(Vector3.down, p000, p100, p101, p001, !lies);
            }
        }

        // ------------------------------------------------------------------------------------------------ materials

        /// <summary>Copies of a wall material of the map that has a normal and a mask map, with pictures of our own laid by the mesh.</summary>
        private static void Materials(Scene scene, BoxCollider like)
        {
            if (s_tin != null && s_woodMat != null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            void Tick(string what) { TookWhat += $"{what} {clock.Elapsed.TotalMilliseconds - Took:F0} "; Took = clock.Elapsed.TotalMilliseconds; }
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
            Tick("like");
            if (s_tinHoleMap == null) PaintHoles();
            Tick("holes");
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
            s_timber = new Material(s_woodMat) { name = "B424 timber", hideFlags = HideFlags.DontSave };
            if (s_timber.HasProperty("_BaseColor")) s_timber.SetColor("_BaseColor", s_woodPhoto ? new Color(0.62f, 0.55f, 0.47f) : new Color(0.8f, 0.76f, 0.7f));
            Material crate = Pictured("CrateBoards_BC");
            s_painted = s_woodMat;
            if (crate != null)
            {
                s_painted = Copy(from, "B424 painted boards", crate.GetTexture("_BaseColorMap"), crate.GetTexture("_MaskMap") ?? Solid(new Color(0f, 1f, 0f, 0.14f), true), new Color(0.72f, 0.72f, 0.70f));
                var n = crate.GetTexture("_NormalMap");
                if (n != null && s_painted.HasProperty("_NormalMap")) s_painted.SetTexture("_NormalMap", n);
            }
            Tick("photographs");
            if (s_soot == null) s_soot = SootMaterial();
            s_tinHole = Copy(from, "B424 tin holes", s_tinHoleMap, s_tinHoleMask, Color.white);
            s_woodHole = Copy(from, "B424 wood holes", s_woodHoleMap, s_woodHoleMask, Color.white);
            Tick("rest");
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
                // soot of a blast that reached into a bush drew its leaves glaring white: leaves take no marks
                if (r != null && r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("Foliage")) { r.renderingLayerMask &= ~(1u << 8); continue; }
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
