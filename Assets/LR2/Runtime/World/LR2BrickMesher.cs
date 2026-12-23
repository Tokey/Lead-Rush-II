using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-22 (user: "make the bricks even more modular. Break it like real bricks too"): collects the triangles of brickwork. Points
    /// come in as (along, up, through) in metres, with the bricks of the wall's picture as the grid; they leave as the wall's own unit
    /// space, or as plain metres for the loose bricks. Numbers only, so a worker thread can run it and a test outside Unity too.
    /// </summary>
    internal sealed class LR2BrickMesher
    {
        /// <summary>Sub-meshes: the wall's face, the inside of a brick, the bare brickwork under a coat, mortar.</summary>
        public const int Face = 0, Core = 1, Under = 2, Mortar = 3;

        public readonly List<Vector3> v, n;
        public readonly List<Vector4> tan;
        public readonly List<Vector2> uv;
        public readonly List<int>[] t;
        /// <summary>The same wall for rounds and feet: flat boxes without chamfers and mortar.</summary>
        public readonly List<Vector3> cv;
        public readonly List<int> ct;

        /// <summary>With room for about this many points: one that need not grow leaves nothing to collect.</summary>
        public LR2BrickMesher(int room = 4096)
        {
            v = new List<Vector3>(room); n = new List<Vector3>(room); tan = new List<Vector4>(room); uv = new List<Vector2>(room);
            t = new[] { new List<int>(room), new List<int>(room), new List<int>(room / 2), new List<int>(room) };
            cv = new List<Vector3>(room / 2); ct = new List<int>(room);
        }

        // the wall the points belong to
        private bool _lenZ, _flip, _worldUv, _loose;
        private float _u0, _us, _v0, _len, _height, _thick;
        private Vector3 _foot, _axL, _axT;

        public void Clear()
        {
            v.Clear(); n.Clear(); tan.Clear(); uv.Clear(); cv.Clear(); ct.Clear();
            foreach (var l in t) l.Clear();
        }

        /// <summary><paramref name="worldUv"/>: for a part that falls, the picture's place is kept in its own coordinates.</summary>
        public void ForWall(LR2BrickWork w, bool worldUv)
        {
            Clear();
            _loose = false;
            _lenZ = w.lenZ; _worldUv = worldUv;
            _u0 = w.U0; _us = w.Us; _v0 = w.V0; _len = w.len; _height = w.height; _thick = w.thick;
            _foot = w.foot; _axL = w.axL; _axT = w.axT;
            _flip = _lenZ ^ _us < 0f;
        }

        /// <summary>For a loose brick or clump: its own metres, and the picture's place is given by <see cref="Look"/>.</summary>
        public void ForPiece()
        {
            Clear();
            _loose = true;
            _flip = false;
        }

        // ------------------------------------------------------------------------------------------------ the picture on a loose brick

        private Vector3 _pc;
        private Vector2 _pu;
        public static readonly Vector2 MortarAt = new Vector2(1.67f, 1.655f), RawAt = new Vector2(2.662f, 3.188f);

        /// <summary>The brick around <paramref name="centre"/> shows brick (<paramref name="col"/>, <paramref name="row"/>) of the picture.</summary>
        public void Look(Vector3 centre, int col, int row)
        {
            _pc = centre;
            _pu = new Vector2(col * LR2BrickWork.Pitch + (row & 1) * LR2BrickWork.Pitch * 0.5f + LR2BrickWork.Pitch * 0.5f, (row + 0.5f) * LR2BrickWork.Course);
        }

        // ------------------------------------------------------------------------------------------------ points

        private int Put(Vector3 p, Vector3 nor, int mat)
        {
            int k = v.Count;
            if (_loose)
            {
                v.Add(p);
                n.Add(nor);
                Vector3 q = p - _pc;
                float x = Mathf.Abs(nor.x), y = Mathf.Abs(nor.y), z = Mathf.Abs(nor.z);
                Vector2 at;
                Vector3 tx;
                if (z >= x && z >= y) { at = new Vector2(q.x, q.y); tx = Vector3.right; }
                else if (y >= x) { at = new Vector2(q.x, q.z * 0.55f); tx = Vector3.right; }
                else { at = new Vector2(q.z, q.y); tx = Vector3.forward; }
                uv.Add(mat == Mortar ? MortarAt + new Vector2(Mathf.PingPong(p.x + 0.3f * p.z + 0.2f, 0.4f) - 0.2f, Mathf.PingPong(p.y + 0.5f * p.z + 0.07f, 0.14f) - 0.07f)
                     : mat == Core ? RawAt + new Vector2(Mathf.Clamp(at.x, -0.08f, 0.08f), Mathf.Clamp(at.y, -0.065f, 0.065f)) : _pu + at);
                Vector3 g = tx - nor * Vector3.Dot(tx, nor);
                g = g.sqrMagnitude > 1e-8f ? g.normalized : Vector3.up;
                tan.Add(new Vector4(g.x, g.y, g.z, 1f));
                return k;
            }
            float u = (p.x - _u0) * _us, h = p.y - _v0, th = p.z;
            nor.x *= _us;
            float a = u / _len - 0.5f, b = h / _height - 0.5f, c = th / _thick;
            v.Add(_lenZ ? new Vector3(c, b, a) : new Vector3(a, b, c));
            // a normal is drawn with the inverse of the wall's scale: multiplied by it here
            Vector3 s = new Vector3(nor.x * _len, nor.y * _height, nor.z * _thick);
            Vector3 on = (_lenZ ? new Vector3(s.z, s.y, s.x) : s).normalized;
            n.Add(on);
            int axis = Mathf.Abs(nor.z) >= Mathf.Abs(nor.x) && Mathf.Abs(nor.z) >= Mathf.Abs(nor.y) ? 2 : Mathf.Abs(nor.y) >= Mathf.Abs(nor.x) ? 1 : 0;
            if (_worldUv)
            {
                Vector3 w = _foot + _axL * u + Vector3.up * h + _axT * th, wn = _axL * nor.x + Vector3.up * nor.y + _axT * nor.z;
                float x = Mathf.Abs(wn.x), y = Mathf.Abs(wn.y), z = Mathf.Abs(wn.z);
                Vector3 du, dv;
                if (y >= x && y >= z) { uv.Add(new Vector2(w.x, w.z)); du = Vector3.right; dv = Vector3.forward; }
                else if (z >= x) { uv.Add(new Vector2(w.x, w.y)); du = Vector3.right; dv = Vector3.up; }
                else { uv.Add(new Vector2(w.z, w.y)); du = Vector3.forward; dv = Vector3.up; }
                Vector3 along = new Vector3(Vector3.Dot(du, _axL), 0f, Vector3.Dot(du, _axT));
                Vector3 ou = _lenZ ? new Vector3(along.z / _thick, 0f, along.x / _len) : new Vector3(along.x / _len, 0f, along.z / _thick);
                ou = ou.sqrMagnitude > 1e-10f ? ou.normalized : Vector3.up;
                tan.Add(new Vector4(ou.x, ou.y, ou.z, Vector3.Dot(Vector3.Cross(wn, du), dv) >= 0f ? 1f : -1f));
                return k;
            }
            Vector3 lenDir = _lenZ ? Vector3.forward : Vector3.right, want = axis == 0 ? (_lenZ ? Vector3.right : Vector3.forward) : lenDir;
            Vector3 tg = want - on * Vector3.Dot(want, on);
            tg = tg.sqrMagnitude > 1e-8f ? tg.normalized : Vector3.up;
            tan.Add(new Vector4(tg.x, tg.y, tg.z, 1f));
            float fu = u / _len, fv = h / _height, ft = th / _thick + 0.5f;
            uv.Add(axis == 2 ? new Vector2(nor.z > 0f ? fu : 1f - fu, fv) : axis == 1 ? new Vector2(fu, ft) : new Vector2(ft, fv));
            return k;
        }

        private void Tri(List<int> into, int a, int b, int c, bool forward)
        {
            into.Add(a);
            if (forward != _flip) { into.Add(b); into.Add(c); }
            else { into.Add(c); into.Add(b); }
        }

        /// <summary>Four corners round a flat face, in any turn, seen from the side of <paramref name="look"/>.</summary>
        public void Quad(int mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 look)
        {
            Vector3 nor = Vector3.Cross(c - a, d - b);
            if (nor.sqrMagnitude < 1e-14f) return;
            nor.Normalize();
            bool fwd = Vector3.Dot(nor, look) >= 0f;
            if (!fwd) nor = -nor;
            int k = Put(a, nor, mat);
            Put(b, nor, mat); Put(c, nor, mat); Put(d, nor, mat);
            Tri(t[mat], k, k + 1, k + 2, fwd);
            Tri(t[mat], k, k + 2, k + 3, fwd);
        }

        public void Triangle(int mat, Vector3 a, Vector3 b, Vector3 c, Vector3 look)
        {
            Vector3 nor = Vector3.Cross(b - a, c - a);
            if (nor.sqrMagnitude < 1e-14f) return;
            nor.Normalize();
            bool fwd = Vector3.Dot(nor, look) >= 0f;
            if (!fwd) nor = -nor;
            int k = Put(a, nor, mat);
            Put(b, nor, mat); Put(c, nor, mat);
            Tri(t[mat], k, k + 1, k + 2, fwd);
        }

        // ------------------------------------------------------------------------------------------------ the shape rounds meet

        public void Solid(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 look)
        {
            int k = cv.Count;
            Hard(a); Hard(b); Hard(c); Hard(d);
            bool fwd = Vector3.Dot(Vector3.Cross(c - a, d - b), look) >= 0f;
            Tri(ct, k, k + 1, k + 2, fwd);
            Tri(ct, k, k + 2, k + 3, fwd);
        }

        private void Hard(Vector3 p)
        {
            float a = (p.x - _u0) * _us / _len - 0.5f, b = (p.y - _v0) / _height - 0.5f, c = p.z / _thick;
            cv.Add(_lenZ ? new Vector3(c, b, a) : new Vector3(a, b, c));
        }

        /// <summary>The sides of a box that <paramref name="open"/> names (bit 2 * axis + 1 for the far side).</summary>
        public void SolidBox(Vector3 lo, Vector3 hi, int open)
        {
            for (int d = 0; d < 3; d++)
                for (int s = 0; s < 2; s++)
                {
                    if ((open & (1 << (2 * d + s))) == 0) continue;
                    Corners(lo, hi, d, s, out var a, out var b, out var c, out var e, out var look);
                    Solid(a, b, c, e, look);
                }
        }

        private static void Corners(Vector3 lo, Vector3 hi, int d, int s, out Vector3 a, out Vector3 b, out Vector3 c, out Vector3 e, out Vector3 look)
        {
            float f = s == 0 ? lo[d] : hi[d];
            int p = (d + 1) % 3, q = (d + 2) % 3;
            a = b = c = e = default;
            a[d] = b[d] = c[d] = e[d] = f;
            a[p] = lo[p]; a[q] = lo[q];
            b[p] = hi[p]; b[q] = lo[q];
            c[p] = hi[p]; c[q] = hi[q];
            e[p] = lo[p]; e[q] = hi[q];
            look = default;
            look[d] = s == 0 ? -1f : 1f;
        }

        // ------------------------------------------------------------------------------------------------ bricks and mortar

        private readonly Vector3[] _in = new Vector3[24];
        private readonly int[] _at = new int[24];

        /// <summary>
        /// A box with chamfered edges; its light runs over the chamfers, so a brick needs 24 points. <paramref name="c"/>: the eight
        /// corners (bit 0 along, 1 up, 2 through). <paramref name="open"/>: the sides that can be seen (bit 2 * axis + 1 for the far
        /// side). <paramref name="cut"/>: how much is knocked off each corner. <paramref name="mats"/>: the sub-mesh of each side.
        /// </summary>
        public void Brick(Vector3[] c, float[] cut, int open, int[] mats)
        {
            for (int k = 0; k < 8; k++)
                for (int d = 0; d < 3; d++)
                {
                    Vector3 e = c[k ^ (1 << d)] - c[k];
                    float m = e.magnitude;
                    _in[k * 3 + d] = m > 1e-6f ? e * (Mathf.Min(cut[k], m * 0.4f) / m) : Vector3.zero;
                }
            for (int k = 0; k < 24; k++) _at[k] = -1;
            for (int d = 0; d < 3; d++)
            {
                int p = 1 << ((d + 1) % 3), q = 1 << ((d + 2) % 3);
                for (int s = 0; s < 2; s++)
                {
                    int side = 2 * d + s;
                    if ((open & (1 << side)) == 0) continue;
                    int k = s << d, mat = mats[side];
                    int a = At(c, k, d, mat), b = At(c, k | p, d, mat), e = At(c, k | p | q, d, mat), f = At(c, k | q, d, mat);
                    Tri(t[mat], a, b, e, s == 1);
                    Tri(t[mat], a, e, f, s == 1);
                }
            }
            for (int d = 0; d < 3; d++)
            {
                int d1 = (d + 1) % 3, d2 = (d + 2) % 3;
                for (int s1 = 0; s1 < 2; s1++)
                    for (int s2 = 0; s2 < 2; s2++)
                    {
                        int one = 2 * d1 + s1, two = 2 * d2 + s2;
                        // an edge is cut where one of its sides is seen; the hidden one lies in a joint
                        if ((open & (1 << one)) == 0 && (open & (1 << two)) == 0) continue;
                        int k = (s1 << d1) | (s2 << d2), mat = Better(mats[one], mats[two]);
                        int a = At(c, k, d1, mats[one]), b = At(c, k | (1 << d), d1, mats[one]), e = At(c, k | (1 << d), d2, mats[two]), f = At(c, k, d2, mats[two]);
                        Tri(t[mat], a, b, e, s1 != s2);
                        Tri(t[mat], a, e, f, s1 != s2);
                    }
            }
            for (int k = 0; k < 8; k++)
            {
                int x = k & 1, y = 2 + ((k >> 1) & 1), z = 4 + ((k >> 2) & 1), seen = ((open >> x) & 1) + ((open >> y) & 1) + ((open >> z) & 1);
                if (seen == 0) continue;
                int mat = Better(Better(mats[x], mats[y]), mats[z]);
                int a = At(c, k, 0, mats[x]), b = At(c, k, 1, mats[y]), e = At(c, k, 2, mats[z]);
                Tri(t[mat], a, b, e, ((x + (y - 2) + (z - 4)) & 1) == 1);
            }
        }

        /// <summary>The chamfer of the picture's side belongs to the picture.</summary>
        private static int Better(int a, int b) => a == Face || a == Under ? a : b == Face || b == Under ? b : a;

        private int At(Vector3[] c, int k, int d, int mat)
        {
            int i = k * 3 + d;
            if (_at[i] >= 0) return _at[i];
            Vector3 p = c[k] + _in[k * 3 + (d + 1) % 3] + _in[k * 3 + (d + 2) % 3], nor = -_in[i];
            nor = nor.sqrMagnitude > 1e-12f ? nor.normalized : Vector3.up;
            return _at[i] = Put(p, nor, mat);
        }

        /// <summary>
        /// The rough face where a brick broke across: a grid over the four corners <paramref name="a"/> to <paramref name="d"/>
        /// (a to b up, a to d through) whose middle stands out along <paramref name="look"/> by up to <paramref name="rough"/>.
        /// </summary>
        public void Broken(int mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 look, float rough, int seed)
        {
            const int Y = 3, Z = 4;
            Vector3 P(int y, int z)
            {
                float fy = y / (float)Y, fz = z / (float)Z;
                Vector3 p = Vector3.LerpUnclamped(Vector3.LerpUnclamped(a, b, fy), Vector3.LerpUnclamped(d, c, fy), fz);
                if (y > 0 && y < Y && z > 0 && z < Z) p += look * (rough * (0.25f + 0.75f * CellWall.Hash01(y * 5 + z, seed, 17)));
                return p;
            }
            for (int y = 0; y < Y; y++)
                for (int z = 0; z < Z; z++)
                {
                    Vector3 p = P(y, z), q = P(y + 1, z), r = P(y + 1, z + 1), s = P(y, z + 1);
                    if (((y + z) & 1) == 0) { Triangle(mat, p, q, r, look); Triangle(mat, p, r, s, look); }
                    else { Triangle(mat, p, q, s, look); Triangle(mat, q, r, s, look); }
                }
        }

        private readonly Vector3[] _b = new Vector3[8];

        /// <summary>A plain box of mortar; corners on open sides wander by <paramref name="rough"/>.</summary>
        public void Lump(int mat, Vector3 lo, Vector3 hi, int open, float rough, int seed)
        {
            if (hi.x - lo.x < 0.002f || hi.y - lo.y < 0.001f || hi.z - lo.z < 0.002f) return;
            for (int k = 0; k < 8; k++)
            {
                Vector3 p = new Vector3((k & 1) == 0 ? lo.x : hi.x, (k & 2) == 0 ? lo.y : hi.y, (k & 4) == 0 ? lo.z : hi.z);
                for (int d = 0; d < 3; d++)
                    if ((open & (1 << (2 * d + ((k >> d) & 1)))) != 0) p[d] += (CellWall.Hash01(k, seed, 31 + d) - 0.5f) * rough;
                _b[k] = p;
            }
            for (int d = 0; d < 3; d++)
            {
                int p = 1 << ((d + 1) % 3), q = 1 << ((d + 2) % 3);
                for (int s = 0; s < 2; s++)
                {
                    if ((open & (1 << (2 * d + s))) == 0) continue;
                    int k = s << d;
                    Vector3 look = default;
                    look[d] = s == 0 ? -1f : 1f;
                    Quad(mat, _b[k], _b[k | p], _b[k | p | q], _b[k | q], look);
                }
            }
        }
    }
}
