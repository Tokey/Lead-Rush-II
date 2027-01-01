using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B420: a wall with a broken top kept the old square breaks, so a hole in it was a regular staircase of 5 cm blocks. Its cells
    /// and its collider stay exactly as they were (rounds, sight, bots, support, replays and the log see the same squares); only
    /// what is drawn is another mesh: the broken mesher of the other walls, its edge smoothed off the stair and bitten unevenly,
    /// no corner more than 3 cm from where it was, the inside of the wall showing, and ends of bent steel left in the break (no
    /// collider). <c>-lr2NoRoughHoles</c> turns it off.
    /// </summary>
    public sealed partial class CellWall
    {
        private bool _dressed;
        private float[] _crestLine;             // LR2Places.DrawnTops of this wall; null without one

        /// <summary>The height the drawn wall may reach at <paramref name="u"/> metres along it.</summary>
        private float CrestAt(float u)
        {
            float f = Mathf.Clamp(u / 0.1f - 0.5f, 0f, _crestLine.Length - 1);
            int k = (int)f;
            return Mathf.Lerp(_crestLine[k], _crestLine[Mathf.Min(k + 1, _crestLine.Length - 1)], f - k) + _height * 0.5f;
        }

        /// <summary>A wall part's drawn mesh held under the crest. The mesh the collider uses is not touched: where the two are
        /// one mesh, a copy is drawn. The faces are big merged quads, so those that reach into a bite are first cut into strips
        /// where the crest line has its points (every 10 cm), then their vertices are brought down to it.</summary>
        private Mesh Crested(Mesh look, Mesh shape)
        {
            if (_crestLine == null) LR2Places.DrawnTops.TryGetValue(transform, out _crestLine);   // walls cut while the map loads come before the crests
            if (_crestLine == null || look == null || look.vertexCount == 0) return look;
            float lowest = float.MaxValue;
            foreach (float y in _crestLine) lowest = Mathf.Min(lowest, y);
            float floor = lowest / _height;                 // nothing under this is ever moved
            if (look.bounds.max.y <= floor + 1e-4f) return look;

            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tan = new List<Vector4>();
            look.GetVertices(v); look.GetNormals(n); look.GetUVs(0, uv); look.GetTangents(tan);
            bool hasN = n.Count == v.Count, hasUv = uv.Count == v.Count, hasTan = tan.Count == v.Count;
            float Along(int i) => ((_lenZ ? v[i].z : v[i].x) + 0.5f) * _len;

            // a new vertex between two, at the share s of the way
            int Between(int a, int b, float s)
            {
                v.Add(Vector3.LerpUnclamped(v[a], v[b], s));
                if (hasN) n.Add(Vector3.Lerp(n[a], n[b], s).normalized);
                if (hasUv) uv.Add(Vector2.LerpUnclamped(uv[a], uv[b], s));
                if (hasTan) tan.Add(Vector4.Lerp(tan[a], tan[b], s));
                return v.Count - 1;
            }
            // the part of a polygon on one side of the plane across the wall at u = at
            List<int> Side(List<int> poly, float at, bool beyond)
            {
                var to = new List<int>(6);
                for (int i = 0; i < poly.Count; i++)
                {
                    int a = poly[i], b = poly[(i + 1) % poly.Count];
                    float da = (Along(a) - at) * (beyond ? 1f : -1f), db = (Along(b) - at) * (beyond ? 1f : -1f);
                    if (da >= 0f) to.Add(a);
                    if (da > 1e-6f && db < -1e-6f || da < -1e-6f && db > 1e-6f) to.Add(Between(a, b, da / (da - db)));
                }
                return to;
            }

            var parts = new List<int>[look.subMeshCount];
            for (int m = 0; m < parts.Length; m++)
            {
                var tri = look.GetTriangles(m);
                var keep = parts[m] = new List<int>(tri.Length);
                for (int t = 0; t + 2 < tri.Length; t += 3)
                {
                    int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                    float u0 = Mathf.Min(Along(a), Mathf.Min(Along(b), Along(c))), u1 = Mathf.Max(Along(a), Mathf.Max(Along(b), Along(c)));
                    if (Mathf.Max(v[a].y, Mathf.Max(v[b].y, v[c].y)) <= floor || u1 - u0 <= 0.1f) { keep.Add(a); keep.Add(b); keep.Add(c); continue; }
                    var rest = new List<int> { a, b, c };
                    for (int k = Mathf.Max(0, Mathf.FloorToInt(u0 / 0.1f - 0.5f)); rest.Count >= 3; k++)
                    {
                        float at = (k + 0.5f) * 0.1f;
                        if (at <= u0 + 1e-4f) continue;
                        bool last = at >= u1 - 1e-4f;
                        var strip = last ? rest : Side(rest, at, false);
                        for (int i = 2; i < strip.Count; i++) { keep.Add(strip[0]); keep.Add(strip[i - 1]); keep.Add(strip[i]); }
                        if (last) break;
                        rest = Side(rest, at, true);
                    }
                }
            }
            bool cut = false;
            for (int i = 0; i < v.Count; i++)
            {
                float most = CrestAt(Along(i)) / _height - 0.5f;
                if (v[i].y > most + 1e-5f) { var p = v[i]; p.y = most; v[i] = p; cut = true; }
            }
            if (!cut) return look;
            var drawn = look == shape ? new Mesh { name = look.name + " drawn" } : look;
            if (drawn == look) drawn.Clear();
            drawn.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            drawn.SetVertices(v);
            if (hasN) drawn.SetNormals(n);
            if (hasUv) drawn.SetUVs(0, uv);
            if (hasTan) drawn.SetTangents(tan);
            drawn.subMeshCount = parts.Length;
            for (int m = 0; m < parts.Length; m++) drawn.SetTriangles(parts[m], m);
            drawn.RecalculateBounds();
            return drawn;
        }
        private bool[] _never;                  // cells above the broken top: never there
        private Mesh[] _barMesh;
        private GameObject[] _bars;

        private void InitDressed() =>
            _dressed = JaggedOn && _crown != null && Masonry && _thick >= 0.05f && !LR2RunFlags.HasFlag("-lr2NoRoughHoles");

        private void PutDressed(int k, Mesh cells)
        {
            var seg = _segs[k];
            Mesh oldShape = seg.mc.sharedMesh, oldLook = seg.mf.sharedMesh;
            cells.name = "B324 " + name + " part " + k + " cells";
            seg.mc.sharedMesh = null;
            seg.mc.sharedMesh = cells.vertexCount > 0 ? cells : null;
            long from = LR2HitchLog.Begin;
            var look = BuildJagged(seg.c0, seg.c1, 0, _nv, false);
            look.name = "B324 " + name + " part " + k;
            seg.mf.sharedMesh = Crested(look, cells);
            seg.mr.enabled = cells.vertexCount > 0;
            if (oldShape != null) Destroy(oldShape);
            if (cells.vertexCount == 0) Destroy(cells);       // no cell left: nobody holds it
            if (oldLook != null) Destroy(oldLook);
            PutBars(k);
            LR2HitchLog.Took("wall dressed", from);
        }

        // ------------------------------------------------------------------------------------------------ the edge

        /// <summary>True when the side between two neighbouring corners has wall on one hand and a break on the other.</summary>
        private bool EdgeU(int x, int y) => Gone(x, y - 1) && S(x, y) || Gone(x, y) && S(x, y - 1);       // from (x, y) to (x+1, y)
        private bool EdgeV(int x, int y) => Gone(x - 1, y) && S(x, y) || Gone(x, y) && S(x - 1, y);       // from (x, y) to (x, y+1)

        /// <summary>A corner of the break after one step of smoothing along it: half itself, half its neighbours on the edge.</summary>
        private Vector2 Eased(int x, int y)
        {
            Vector2 sum = Vector2.zero;
            int n = 0;
            if (EdgeU(x, y)) { sum += new Vector2(_cu, 0f); n++; }
            if (EdgeU(x - 1, y)) { sum += new Vector2(-_cu, 0f); n++; }
            if (EdgeV(x, y)) { sum += new Vector2(0f, _cv); n++; }
            if (EdgeV(x, y - 1)) { sum += new Vector2(0f, -_cv); n++; }
            return n == 2 ? sum * 0.25f : Vector2.zero;
        }

        /// <summary>Where a corner of a dressed wall is drawn, from its place on the grid.</summary>
        private Vector2 Bitten(int x, int y)
        {
            float wide = (H(x, y, _wallSeed + 301) - 0.5f) * 0.5f, high = (H(x, y, _wallSeed + 302) - 0.5f) * 0.5f;
            if (!Rim(x, y, out float gu, out float gv)) return new Vector2(wide * _cu, high * _cv);
            // twice smoothed: a stair of cells becomes a slope
            Vector2 own = Eased(x, y), sum = Vector2.zero;
            int n = 0;
            if (EdgeU(x, y)) { sum += Eased(x + 1, y) + new Vector2(_cu, 0f); n++; }
            if (EdgeU(x - 1, y)) { sum += Eased(x - 1, y) - new Vector2(_cu, 0f); n++; }
            if (EdgeV(x, y)) { sum += Eased(x, y + 1) + new Vector2(0f, _cv); n++; }
            if (EdgeV(x, y - 1)) { sum += Eased(x, y - 1) - new Vector2(0f, _cv); n++; }
            Vector2 move = n == 2 ? own * 0.5f + sum * 0.25f : own;
            // uneven bites: lumps of 10 to 25 cm and a ragged rim on them, more into the wall than out of it
            float u = x * _cu + (_wallSeed & 255) * 0.31f, v = y * _cv;
            float bite = (Mathf.PerlinNoise(u * 7.3f, v * 7.3f) - 0.42f) * 0.075f + (Mathf.PerlinNoise(u * 19f + 5f, v * 19f) - 0.5f) * 0.03f;
            move += new Vector2(gu, gv) * bite + new Vector2(wide * _cu, high * _cv) * 0.5f;
            return Vector2.ClampMagnitude(move, 0.6f * _cu);
        }

        /// <summary>The top cells of the broken top, drawn as before: up to its line, a sloped face on them.</summary>
        private void Crowns(int c0, int c1, int r0, int r1)
        {
            float h = _thick * 0.5f;
            for (int i = c0; i < c1; i++)
            {
                int c = CrownOf(i);
                if (c < r0 || c >= r1) continue;
                float u0 = i * _cu, u1 = (i + 1) * _cu, hl = BoundaryTop(i), hr = BoundaryTop(i + 1);
                int q = R(i, c);
                for (int face = 0; face < 2; face++)
                {
                    var bare = face == 0 ? _bareF : _bareB;
                    Vector3 a = OnFace(i, c, face, bare[q]), d = OnFace(i + 1, c, face, bare[q]);
                    float t = face == 0 ? h : -h;
                    Face4(a, new Vector3(u0, hl, t), new Vector3(u1, hr, t), d, new Vector3(0f, 0f, face == 0 ? 1f : -1f), _t, 2, true);
                }
                Face4(new Vector3(u0, hl, -h), new Vector3(u0, hl, h), new Vector3(u1, hr, h), new Vector3(u1, hr, -h), Vector3.up, _t, 1, true);
                if (Gone(i, c - 1)) Break(i, c, i, c, i + 1, c, new Vector3(0f, -1f, 0f));
                for (int side = -1; side < 2; side += 2)
                {
                    bool gone = Gone(i + side, c);
                    if (!gone && i + side >= 0 && i + side < _nu) continue;
                    int x = side < 0 ? i : i + 1;
                    float u = x * _cu, top = side < 0 ? hl : hr;
                    var look = new Vector3(side, 0f, 0f);
                    // beside a hole: from the bitten corner that the faces and the cells below end at, up to the top's own line
                    if (gone) Break(i, c, x, c, x, c + 1, look, top);
                    else Face4(new Vector3(u, c * _cv, h), new Vector3(u, top, h), new Vector3(u, top, -h), new Vector3(u, c * _cv, -h), look, _t, 0, false);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ the steel

        private const float BarEveryUp = 0.30f, BarEveryAlong = 0.35f;
        private readonly List<Vector3> _barV = new List<Vector3>(), _barN = new List<Vector3>();
        private readonly List<int> _barT = new List<int>();

        /// <summary>Ends of the reinforcement standing out of the break, on a grid as it was laid, about two in three. From the
        /// cells alone, so a replay and every player of a match have the same.</summary>
        private void PutBars(int k)
        {
            _barV.Clear(); _barN.Clear(); _barT.Clear();
            var seg = _segs[k];
            int up = Mathf.Max(2, Mathf.RoundToInt(BarEveryUp / _cv)), along = Mathf.Max(2, Mathf.RoundToInt(BarEveryAlong / _cu));
            // a brick wall has no steel in it
            if (Kind != WallKind.Brick && _thick >= 0.12f)
            {
                for (int j = up / 2 + (_wallSeed & 1); j < _nv; j += up)
                    for (int i = seg.c0; i < seg.c1; i++)
                        for (int d = -1; d < 2; d += 2)
                            if (S(i, j) && Gone(i + d, j) && Gone(i + d * 3, j)) Stub(i, j, d, 0);
                for (int i = seg.c0; i < seg.c1; i++)
                {
                    if ((i + (_wallSeed >> 1)) % along != 0) continue;
                    for (int j = 1; j < _nv - 1; j++)
                        for (int d = -1; d < 2; d += 2)
                            if (S(i, j) && Gone(i, j + d) && Gone(i, j + d * 3)) Stub(i, j, 0, d);
                }
            }
            if (_bars == null) { _bars = new GameObject[_segs.Length]; _barMesh = new Mesh[_segs.Length]; }
            if (_barMesh[k] != null) Destroy(_barMesh[k]);
            _barMesh[k] = null;
            if (_barT.Count == 0 || !RebarReady()) { if (_bars[k] != null) _bars[k].SetActive(false); return; }
            if (_bars[k] == null)
            {
                _bars[k] = new GameObject("B420 wall bars " + k) { layer = LR2Layers.Debris };
                _bars[k].transform.SetParent(transform, false);
                _bars[k].AddComponent<MeshFilter>();
                var r = _bars[k].AddComponent<MeshRenderer>();
                r.sharedMaterial = s_rebar;
                r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            }
            var m = _barMesh[k] = new Mesh { name = "B420 wall bars" };
            m.SetVertices(_barV);
            m.SetNormals(_barN);
            m.SetTriangles(_barT, 0);
            m.RecalculateBounds();
            _bars[k].GetComponent<MeshFilter>().sharedMesh = m;
            _bars[k].SetActive(true);
        }

        private void Stub(int i, int j, int du, int dv)
        {
            int salt = _wallSeed + 331 + du * 3 + dv * 7;
            if (H(i, j, salt) > 0.66f) return;
            float t = (H(i, j, salt + 1) < 0.5f ? 0.22f : -0.22f) * _thick;
            var edge = new Vector3((i + 0.5f + du * 0.5f) * _cu, (j + 0.5f + dv * 0.5f) * _cv, t);
            var way = new Vector3(du, dv, 0f);
            float len = 0.05f + 0.13f * H(i, j, salt + 2) * H(i, j, salt + 3) * 2f;
            var knee = edge + way * (len * 0.45f);
            // the free end is bent: down, and out to one face
            var bend = (way + new Vector3((H(i, j, salt + 4) - 0.5f) * 0.8f, -0.9f * H(i, j, salt + 5), (H(i, j, salt + 6) - 0.5f) * 1.6f)).normalized;
            Rod(edge - way * 0.06f, knee);
            Rod(knee, knee + bend * (len * 0.6f));
        }

        private static readonly Vector3[] s_rod = new Vector3[4];

        /// <summary>A four-sided rod of 14 mm between two points, in metres of the wall.</summary>
        private void Rod(Vector3 a, Vector3 b)
        {
            Vector3 way = (b - a).normalized;
            Vector3 p = Vector3.Cross(way, Mathf.Abs(way.z) < 0.9f ? Vector3.forward : Vector3.up).normalized, q = Vector3.Cross(way, p);
            const float Half = 0.007f;
            for (int side = 0; side < 4; side++)
            {
                Vector3 n = side == 0 ? p : side == 1 ? q : side == 2 ? -p : -q, w = side == 0 ? q : side == 1 ? -p : side == 2 ? -q : p;
                int at = _barV.Count;
                Vector3 s = new Vector3(n.x * _len, n.y * _height, n.z * _thick);
                Vector3 on = (_lenZ ? new Vector3(s.z, s.y, s.x) : s).normalized;
                s_rod[0] = a + (n - w) * Half; s_rod[1] = a + (n + w) * Half; s_rod[2] = b + (n + w) * Half; s_rod[3] = b + (n - w) * Half;
                foreach (var v in s_rod)
                {
                    _barV.Add(Unit(v.x, v.y, v.z));
                    _barN.Add(on);
                }
                // wound to face outwards, also where the wall's axes are mirrored
                Vector3 face = Vector3.Cross(_barV[at + 1] - _barV[at], _barV[at + 2] - _barV[at]);
                if (Vector3.Dot(face, on) >= 0f) { _barT.Add(at); _barT.Add(at + 1); _barT.Add(at + 2); _barT.Add(at); _barT.Add(at + 2); _barT.Add(at + 3); }
                else { _barT.Add(at); _barT.Add(at + 2); _barT.Add(at + 1); _barT.Add(at); _barT.Add(at + 3); _barT.Add(at + 2); }
            }
        }
    }
}
