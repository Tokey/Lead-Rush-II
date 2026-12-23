using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// The brickwork of one wall: which bricks its 5 cm cells stand for, and how it is drawn.
    ///
    /// The cells of <see cref="CellWall"/> stay the truth (rounds, sight, support, the match log). Every cell belongs to a brick, or to
    /// one half of a cracked one, by the picture on the wall: 24 x 8 cm with the joints, every second course half a brick along. So the
    /// cells say exactly which bricks stand, and everything here follows from them and the wall alone. Round a break the wall is drawn
    /// brick by brick in two leaves (one behind each face, mortar between them): teeth, brick ends, broken halves, beds with the mortar
    /// still on them. On the side the blow came out more bricks of the outer leaf are gone. Further away it is flat as before.
    ///
    /// Nothing in here touches the scene: a worker thread runs it. The pieces that come out are in LR2BrickWork.Fall.cs.
    /// </summary>
    internal sealed partial class LR2BrickWork
    {
        public const float Pitch = 0.24f, Course = 0.08f, Joint = 0.011f, LeafDeep = 0.115f, CoatThick = 0.017f;

        // the wall, set once
        public readonly float len, height, thick, cu, cv;
        public readonly int nu, nv, seed;
        public readonly bool lenZ, coat;
        public readonly float U0, Us, V0;
        public readonly Vector3 foot, axL, axT;
        /// <summary>Half the wall without its coat; depth of one leaf; how many leaves.</summary>
        public readonly float face, leaf;
        public readonly int leaves;

        private readonly int _a0, _b0, _cols, _rows, _slots;
        private readonly int[] _cellSlot;
        private readonly byte[] _cellsIn;

        public LR2BrickWork(float len, float height, float thick, int nu, int nv, bool lenZ, bool coat, int seed, float U0, float Us, float V0, Vector3 foot, Vector3 axL, Vector3 axT)
        {
            this.len = len; this.height = height; this.thick = thick; this.nu = nu; this.nv = nv; this.lenZ = lenZ; this.coat = coat; this.seed = seed;
            this.U0 = U0; this.Us = Us; this.V0 = V0; this.foot = foot; this.axL = axL; this.axT = axT;
            cu = len / nu;
            cv = height / nv;
            face = thick * 0.5f - (coat ? CoatThick : 0f);
            leaves = face * 2f >= 0.17f ? 2 : 1;
            leaf = leaves == 1 ? face * 2f : Mathf.Min(LeafDeep, face - 0.006f);
            float lo = Mathf.Min(U0, U0 + Us * len), hi = Mathf.Max(U0, U0 + Us * len);
            _a0 = Mathf.FloorToInt(lo / Pitch) - 1;
            _cols = Mathf.FloorToInt(hi / Pitch) + 1 - _a0;
            _b0 = Mathf.FloorToInt((V0 + 1e-4f) / Course);
            _rows = Mathf.CeilToInt((V0 + height - 1e-4f) / Course) - _b0;
            _slots = _rows * _cols * 2;
            _cellSlot = new int[nu * nv];
            _cellsIn = new byte[_slots];
        }

        private volatile bool _laid;

        /// <summary>
        /// Which brick each cell belongs to (the rule of CellWall.FacetAt). Worked out once, by the worker that needs it first; the other
        /// one waits here until the tables are full.
        /// </summary>
        private void Lay()
        {
            if (_laid) return;
            lock (_cellSlot)
            {
                if (_laid) return;
                for (int j = 0; j < nv; j++)
                {
                    float V = V0 + (j + 0.5f) * cv;
                    int b = Mathf.FloorToInt(V / Course);
                    float s = (b & 1) * Pitch * 0.5f, y = V / Course - b;
                    for (int i = 0; i < nu; i++)
                    {
                        float x = (U0 + Us * (i + 0.5f) * cu - s) / Pitch;
                        int a = Mathf.FloorToInt(x), k = Slot(a, b, x - a > CrackAt(a, b, y) ? 1 : 0);
                        _cellSlot[j * nu + i] = k;
                        _cellsIn[k]++;
                    }
                }
                _laid = true;
            }
        }

        private int Slot(int a, int b, int part) => ((b - _b0) * _cols + (a - _a0)) * 2 + part;
        private bool Inside(int a, int b) => a >= _a0 && a < _a0 + _cols && b >= _b0 && b < _b0 + _rows;

        internal static float H(int a, int b, int salt) => CellWall.Hash01(a, b, salt);
        private float Rnd(int a, int b, int salt) => CellWall.Hash01(a, b, salt ^ seed);

        public static bool Cracked(int a, int b) => H(a, b, 11) < 0.75f;

        /// <summary>Where the brick is cracked across, as a share of its length (2: not at all). The same rule as CellWall.FacetAt.</summary>
        private static float CrackAt(int a, int b, float y) =>
            Cracked(a, b) ? 0.5f + (H(a, b, 12) - 0.5f) * 0.4f + (y - 0.5f) * (H(a, b, 13) - 0.5f) * 0.5f : 2f;

        private static float LeftOf(int a, int b) => a * Pitch + (b & 1) * Pitch * 0.5f;

        // ------------------------------------------------------------------------------------------------ which bricks stand

        /// <summary>One state of the wall: per half brick whether its cells are there, per leaf whether it is drawn.</summary>
        public sealed class State
        {
            public bool[] stands;
            public bool[][] leaf;
            // workings
            public int[] count;
            public bool[] rim, near;
        }

        private void StandingOf(bool[] solid, State st)
        {
            Lay();
            var stands = st.stands;
            var count = st.count;
            System.Array.Clear(count, 0, _slots);
            for (int k = 0; k < solid.Length; k++) if (solid[k]) count[_cellSlot[k]]++;
            for (int s = 0; s < _slots; s++) stands[s] = _cellsIn[s] > 0 && 2 * count[s] >= _cellsIn[s];
            // slivers at the wall's ends in which no cell has its middle go with the brick beside them
            for (int s = 0; s < _slots; s++) if (_cellsIn[s] == 0 && _cellsIn[s ^ 1] > 0) stands[s] = stands[s ^ 1];
            for (int r = 0; r < _rows; r++)
                for (int c = 0; c < _cols; c++)
                {
                    int s = (r * _cols + c) * 2;
                    if (_cellsIn[s] + _cellsIn[s + 1] > 0) continue;
                    int near = c > 0 && _cellsIn[s - 2] + _cellsIn[s - 1] > 0 ? s - 1 : c < _cols - 1 && _cellsIn[s + 2] + _cellsIn[s + 3] > 0 ? s + 2 : -1;
                    if (near < 0 && r > 0 && _cellsIn[s - 2 * _cols] + _cellsIn[s - 2 * _cols + 1] > 0) near = s - 2 * _cols;
                    if (near < 0 && r < _rows - 1 && _cellsIn[s + 2 * _cols] + _cellsIn[s + 2 * _cols + 1] > 0) near = s + 2 * _cols;
                    stands[s] = stands[s + 1] = near < 0 || stands[near];
                }
        }

        /// <summary>A half brick stands; what lies past the wall's ends counts as standing.</summary>
        private bool Up(bool[] on, int a, int b, int part)
        {
            if (!Inside(a, b)) return true;
            if (part == 1 && !Cracked(a, b)) part = 0;
            return on[Slot(a, b, part)];
        }

        private bool Past(int a, int b)
        {
            float x0 = LeftOf(a, b), u0 = (x0 - U0) * Us, u1 = (x0 + Pitch - U0) * Us;
            return Mathf.Max(u0, u1) < 1e-4f || Mathf.Min(u0, u1) > len - 1e-4f || (b + 1) * Course - V0 < 1e-4f || b * Course - V0 > height - 1e-4f;
        }

        /// <summary>True when all the brickwork over (up) or under a stretch of a course stands.</summary>
        private bool Covered(bool[] on, int a, int b, float x0, float x1, bool up)
        {
            int r = up ? b + 1 : b - 1;
            if (r < _b0 || r >= _b0 + _rows) return true;
            int first = (b & 1) == 0 ? a - 1 : a;
            for (int q = first; q <= first + 1; q++)
            {
                if (!Inside(q, r)) continue;
                float l = LeftOf(q, r), m = Cracked(q, r) ? l + Mathf.Clamp01(CrackAt(q, r, up ? 0f : 1f)) * Pitch : l + Pitch;
                if (x0 < m - 0.004f && x1 > l + 0.004f && !on[Slot(q, r, 0)]) return false;
                if (Cracked(q, r) && x0 < l + Pitch - 0.004f && x1 > m + 0.004f && !on[Slot(q, r, 1)]) return false;
            }
            return true;
        }

        /// <summary>Something next to this half brick is gone.</summary>
        private bool AtRim(bool[] on, int a, int b, int part)
        {
            bool cracked = Cracked(a, b);
            float l = LeftOf(a, b), m = cracked ? l + CrackAt(a, b, 0.5f) * Pitch : l + Pitch;
            float x0 = part == 0 ? l : m, x1 = part == 0 ? m : l + Pitch;
            if (cracked && !on[Slot(a, b, 1 - part)]) return true;
            if (part == 0 && !Up(on, a - 1, b, 1)) return true;
            if ((part == 1 || !cracked) && !Up(on, a + 1, b, 0)) return true;
            return !Covered(on, a, b, x0, x1, true) || !Covered(on, a, b, x0, x1, false);
        }

        /// <summary>
        /// The leaves: where the cells are gone both are. At the rim single bricks of one leaf broke out too, on the side the blow came
        /// out more of them and further from the hole, as a shell leaves it. The part of the hole that rounds and eyes pass is that of
        /// the cells. Once out a brick stays out: the shares only rise with what the wall has lost.
        /// </summary>
        private void LeavesOf(State st, int emptied, int exitFace)
        {
            for (int l = 0; l < 2; l++) System.Array.Copy(st.stands, st.leaf[l], _slots);
            if (leaves == 1 || emptied == 0) return;
            float r = Mathf.Sqrt(emptied * cu * cv / Mathf.PI), big = Mathf.Clamp01((r - 0.05f) / 0.5f);
            // which bricks are at the rim, and which places have one
            for (int b = _b0; b < _b0 + _rows; b++)
                for (int a = _a0; a < _a0 + _cols; a++)
                {
                    bool any = false;
                    int c = (b - _b0) * _cols + a - _a0;
                    if (!Past(a, b))
                        for (int p = 0; p < (Cracked(a, b) ? 2 : 1); p++)
                        {
                            int s = c * 2 + p;
                            bool rim = st.stands[s] && AtRim(st.stands, a, b, p);
                            st.rim[s] = rim;
                            any |= rim || !st.stands[s];
                        }
                    st.near[c] = any;
                }
            for (int b = _b0; b < _b0 + _rows; b++)
                for (int a = _a0; a < _a0 + _cols; a++)
                {
                    int c = (b - _b0) * _cols + a - _a0;
                    if (!st.near[c] && !Near(st, a - 1, b) && !Near(st, a + 1, b) && !Near(st, (b & 1) == 0 ? a - 1 : a, b + 1) && !Near(st, (b & 1) == 0 ? a : a + 1, b - 1)) continue;
                    if (Past(a, b)) continue;
                    for (int p = 0; p < (Cracked(a, b) ? 2 : 1); p++)
                    {
                        int s = c * 2 + p;
                        if (!st.stands[s]) continue;
                        // the second ring, next to a brick at the rim, loses a few whole ones; what it would lose there it has lost at the rim too
                        bool deep = Rnd(a, b, 301) < 0.16f * big;
                        if (!st.rim[s] && !deep) continue;
                        // whole bricks more often than halves
                        float h = Rnd(a, b, Rnd(a, b, 303) < 0.6f ? 311 : 311 + p);
                        if (deep || h < Mathf.Lerp(0.10f, 0.40f, big)) st.leaf[exitFace][s] = false;      // 0 front, 1 back
                        else if (h > 1f - 0.15f * big) st.leaf[1 - exitFace][s] = false;
                    }
                }
        }

        private bool Near(State st, int a, int b) => Inside(a, b) && st.near[(b - _b0) * _cols + a - _a0];

        private State NewState() => new State { stands = new bool[_slots], leaf = new[] { new bool[_slots], new bool[_slots] }, count = new int[_slots], rim = new bool[_slots], near = new bool[_rows * _cols] };

        // ------------------------------------------------------------------------------------------------ the wall drawn

        private State _drawn;
        private bool[] _detail;
        private byte[] _flat, _flatDone;
        private readonly Vector3[] _c = new Vector3[8];
        private readonly float[] _cut = new float[8];
        private readonly int[] _mats = new int[6];

        /// <summary>
        /// The mesh of the wall as these cells leave it. <paramref name="part"/>: only a part that falls is drawn (the cells of the rest
        /// are off), every brick of it by itself and without missing leaves.
        /// </summary>
        public void Draw(LR2BrickMesher m, bool[] solid, int emptied, int exitFace, bool part)
        {
            m.ForWall(this, part);
            var st = _drawn ??= NewState();
            StandingOf(solid, st);
            if (part)
            {
                // the wall round the part is not there: only cells that are on count
                for (int s = 0; s < _slots; s++) if (st.count[s] == 0) st.stands[s] = false;
                LeavesOf(st, 0, exitFace);
            }
            else LeavesOf(st, emptied, exitFace);

            _detail ??= new bool[_rows * _cols];
            for (int b = _b0; b < _b0 + _rows; b++)
                for (int a = _a0; a < _a0 + _cols; a++)
                {
                    bool some = false, all = true;
                    for (int p = 0; p < (Cracked(a, b) ? 2 : 1); p++)
                        for (int l = 0; l < 2; l++) { bool on = st.leaf[l][Slot(a, b, p)]; some |= on; all &= on; }
                    bool detail = some && !Past(a, b);
                    if (detail && all && !part)
                    {
                        detail = false;
                        for (int l = 0; l < leaves && !detail; l++)
                            detail = AtRim(st.leaf[l], a, b, 0) || Cracked(a, b) && AtRim(st.leaf[l], a, b, 1);
                    }
                    _detail[(b - _b0) * _cols + a - _a0] = detail;
                    if (detail) BrickAt(m, st, a, b);
                }
            if (coat) Coat(m, st, solid, emptied, exitFace, part);
            Flat(m, st);
            Ends(m, st, part);
        }

        /// <summary>One brick of the course at the break: what is left of it in each leaf, and the mortar round it.</summary>
        private void BrickAt(LR2BrickMesher m, State st, int a, int b)
        {
            bool cracked = Cracked(a, b);
            float l = LeftOf(a, b), y0 = b * Course, y1 = y0 + Course;
            bool through = leaves == 2;
            for (int p = 0; p < 2 && through; p++) through = st.leaf[0][Slot(a, b, p)] == st.leaf[1][Slot(a, b, p)] || !cracked && p == 1;
            for (int f = 0; f < leaves; f++)
            {
                var on = st.leaf[f];
                bool left = on[Slot(a, b, 0)], right = cracked ? on[Slot(a, b, 1)] : left;
                if (!left && !right) continue;
                float x0 = l, x1 = l + Pitch, t0 = CrackAt(a, b, 0f), t1 = CrackAt(a, b, 1f);
                bool cutLeft = !left, cutRight = !right;
                bool openL = cutLeft || !Up(on, a - 1, b, 1), openR = cutRight || !Up(on, a + 1, b, 0);
                float mid = l + CrackAt(a, b, 0.5f) * Pitch;
                if (cutLeft) x0 = mid;
                if (cutRight) x1 = mid;
                bool openD = !Covered(on, a, b, x0, x1, false), openU = !Covered(on, a, b, x0, x1, true);
                bool behind = leaves == 2 && (cracked ? (!left || st.leaf[1 - f][Slot(a, b, 0)]) && (!right || st.leaf[1 - f][Slot(a, b, 1)]) : st.leaf[1 - f][Slot(a, b, 0)]);
                float sign = f == 0 ? 1f : -1f;
                int salt = f * 7, id = b * 8191 + a;

                // ---- the brick
                float J = Joint * 0.5f;
                float bx0 = x0 + (cutLeft ? 0f : J), bx1 = x1 - (cutRight ? 0f : J), by0 = y0 + J, by1 = y1 - J;
                float outer = face, inner = leaves == 1 ? -face : face - leaf;
                bool rim = openL || openR || openU || openD;
                bool shifted = rim && Rnd(a, b, 401 + salt) < 0.45f;
                // loosened by the blow: a few millimetres out of the wall, turned a little
                float push = shifted ? (Rnd(a, b, 402 + salt) - 0.35f) * 0.014f : (Rnd(a, b, 402 + salt) - 0.5f) * 0.003f;
                float turn = shifted ? (Rnd(a, b, 403 + salt) - 0.5f) * 0.09f : 0f, tip = shifted ? (Rnd(a, b, 404 + salt) - 0.5f) * 0.06f : 0f;
                // now and then the picture's side broke off
                bool spalled = rim && Rnd(a, b, 405 + salt) < 0.22f;
                if (spalled) push -= 0.010f + 0.022f * Rnd(a, b, 406 + salt);
                Vector3 mc = new Vector3((bx0 + bx1) * 0.5f, (by0 + by1) * 0.5f, (outer + inner) * 0.5f);
                float cut0 = cutLeft ? t0 : 0f, cut1 = cutLeft ? t1 : 0f, end0 = cutRight ? t0 : 1f, end1 = cutRight ? t1 : 1f;
                for (int k = 0; k < 8; k++)
                {
                    bool r = (k & 1) != 0, u = (k & 2) != 0, o = (k & 4) != 0;
                    float x = r ? bx1 : bx0;
                    if (!r && cutLeft) x = l + (u ? cut1 : cut0) * Pitch + 0.008f + 0.012f * Rnd(id, k, 411 + salt);
                    if (r && cutRight) x = l + (u ? end1 : end0) * Pitch - 0.008f - 0.012f * Rnd(id, k, 411 + salt);
                    float y = u ? by1 : by0, t = o ? outer + push : inner;
                    float dx = x - mc.x, dy = y - mc.y, dt = t - mc.z;
                    var q = new Vector3(x + dy * tip - dt * turn, y - dx * tip, t + dx * turn);
                    q = InWall(q);
                    q.z *= sign;
                    // seen from behind the second leaf is mirrored: keep the corners' order right-handed
                    _c[k ^ (f == 0 ? 0 : 4)] = q;
                    float worn = Rnd(id, k, 421 + salt);
                    _cut[k ^ (f == 0 ? 0 : 4)] = rim && worn > 0.8f ? 0.010f + 0.05f * (worn - 0.8f) : 0.0025f + 0.0025f * worn;
                }
                int front = coat ? LR2BrickMesher.Under : LR2BrickMesher.Face;
                if (spalled) front = LR2BrickMesher.Core;
                for (int s = 0; s < 6; s++) _mats[s] = LR2BrickMesher.Core;
                _mats[f == 0 ? 5 : 4] = front;
                if (leaves == 1) _mats[4] = front;
                int open = (openL ? 1 : 0) | (openR ? 2 : 0) | (openD ? 4 : 0) | (openU ? 8 : 0);
                bool ends = AtEnd(ref open, x0, x1, y0, y1);
                open |= f == 0 ? 32 : 16;
                if (leaves == 1) open |= 48;
                else if (!behind) open |= f == 0 ? 16 : 32;      // the other leaf is out: its back is seen
                if (_c[1].x - _c[0].x > 0.012f && _c[2].y - _c[0].y > 0.008f)
                {
                    int solidSides = open;
                    if (cutLeft) solidSides &= ~1;
                    if (cutRight) solidSides &= ~2;
                    m.Brick(_c, _cut, solidSides, _mats);
                    if (cutRight) m.Broken(LR2BrickMesher.Core, Chip(1, 0, 4), Chip(3, 2, 6), Chip(7, 6, 2), Chip(5, 4, 0), Vector3.right, 0.016f, id + 3 * f);
                    if (cutLeft) m.Broken(LR2BrickMesher.Core, Chip(0, 1, 5), Chip(2, 3, 7), Chip(6, 7, 3), Chip(4, 5, 1), Vector3.left, 0.016f, id + 3 * f + 1);
                }

                // ---- the mortar: it fills the joints towards bricks that stand, a little behind the face
                const float Back = 0.0045f;
                // a little under its neighbours, so that no slit is seen where two of them end at another depth
                const float Lap = 0.006f;
                float fx0 = openL ? bx0 + 0.004f : x0 - Lap, fx1 = openR ? bx1 - 0.004f : x1 + Lap, fy0 = openD ? by0 + 0.003f : y0 - Lap, fy1 = openU ? by1 - 0.003f : y1 + Lap;
                float sunk = Mathf.Min(0f, push) - Mathf.Abs(turn) * Pitch * 0.5f - Mathf.Abs(tip) * 0.01f;
                float t0m = outer - Back + sunk - 0.003f * Rnd(a, b, 431 + salt), inside = leaves == 1 ? -outer + Back : behind ? -0.022f : (0.012f + 0.02f * Rnd(a, b, 432 + salt)) * (Rnd(a, b, 433 + salt) - 0.4f);
                if (cutLeft) fx0 += 0.02f;
                if (cutRight) fx1 -= 0.02f;
                var lo = InWall(new Vector3(fx0, fy0, 0f));
                var hi = InWall(new Vector3(fx1, fy1, 0f));
                int innerOpen = leaves == 2 && !behind ? 1 : 0;
                int mo = (open & 15) | (f == 0 ? 32 | innerOpen * 16 : 16 | innerOpen * 32);
                if (leaves == 1) mo |= 48;
                if (f == 0) { lo.z = inside; hi.z = t0m; }
                else { lo.z = -t0m; hi.z = -inside; }
                m.Lump(LR2BrickMesher.Mortar, lo, hi, mo, 0.003f, id * 3 + f);

                // ---- what still sticks to a brick laid bare: a bed of mortar on top, less below and at the ends
                float zo = outer - 0.004f, zi = inner - (behind ? 0.02f : -0.004f);
                void Bed(int side, float share, float x2, float x3, float y2, float y3)
                {
                    float h = Rnd(id, side, 441 + salt);
                    if (h > share) return;
                    float from = 0.35f * Rnd(id, side, 442 + salt), to = 1f - 0.35f * Rnd(id, side, 443 + salt), d0 = 0.3f * Rnd(id, side, 444 + salt), d1 = 1f - 0.25f * Rnd(id, side, 445 + salt);
                    if (side >= 2) { float w = x3 - x2; x3 = x2 + w * to; x2 += w * from; }
                    else { float w = y3 - y2; y3 = y2 + w * to; y2 += w * from * 0.5f; }
                    float za = Mathf.Lerp(zo, zi, d0), zb = Mathf.Lerp(zo, zi, d1);
                    var p0 = InWall(new Vector3(x2, y2, 0f));
                    var p1 = InWall(new Vector3(x3, y3, 0f));
                    p0.z = f == 0 ? zb : -za;
                    p1.z = f == 0 ? za : -zb;
                    m.Lump(LR2BrickMesher.Mortar, p0, p1, 63 & ~(1 << (side ^ 1)), 0.006f, id * 5 + side);
                }
                if (ends) continue;
                if (openU) Bed(3, 0.62f, bx0 + 0.004f, bx1 - 0.004f, by1 - 0.002f, by1 + 0.004f + 0.007f * Rnd(id, 3, 446));
                if (openD) Bed(2, 0.30f, bx0 + 0.004f, bx1 - 0.004f, by0 - 0.003f - 0.006f * Rnd(id, 2, 446), by0 + 0.002f);
                if (openR && !cutRight) Bed(1, 0.45f, bx1 - 0.002f, bx1 + 0.003f + 0.007f * Rnd(id, 1, 446), by0 + 0.004f, by1 - 0.004f);
                if (openL && !cutLeft) Bed(0, 0.45f, bx0 - 0.003f - 0.007f * Rnd(id, 0, 446), bx0 + 0.002f, by0 + 0.004f, by1 - 0.004f);
            }

            // ---- the shape for rounds: boxes over the whole pitch, open where the leaf is
            for (int f = 0; f < leaves; f++)
            {
                if (through && f == 1) break;
                var on = st.leaf[f];
                bool left = on[Slot(a, b, 0)], right = cracked ? on[Slot(a, b, 1)] : left;
                if (!left && !right) continue;
                float mid = l + CrackAt(a, b, 0.5f) * Pitch, x0 = left ? l : mid, x1 = right ? l + Pitch : mid;
                bool two = through || leaves == 1;
                int open = 48;
                if (!left || !Up(on, a - 1, b, 1) || two && leaves == 2 && !Up(st.leaf[1], a - 1, b, 1)) open |= 1;
                if (!right || !Up(on, a + 1, b, 0) || two && leaves == 2 && !Up(st.leaf[1], a + 1, b, 0)) open |= 2;
                if (!Covered(on, a, b, x0, x1, false) || two && leaves == 2 && !Covered(st.leaf[1], a, b, x0, x1, false)) open |= 4;
                if (!Covered(on, a, b, x0, x1, true) || two && leaves == 2 && !Covered(st.leaf[1], a, b, x0, x1, true)) open |= 8;
                AtEnd(ref open, x0, x1, y0, y1);
                Vector3 lo = InWall(new Vector3(x0, y0, 0f)), hi = InWall(new Vector3(x1, y1, 0f));
                lo.z = two ? -face : f == 0 ? 0f : -face;
                hi.z = two ? face : f == 0 ? face : 0f;
                if (hi.x - lo.x > 0.002f && hi.y - lo.y > 0.002f) m.SolidBox(lo, hi, open);
            }
        }

        /// <summary>A corner of the broken end, on the chamfer of the brick's long side so the two meet.</summary>
        private Vector3 Chip(int k, int along, int unused) => _c[k] + (_c[k] - _c[along]).normalized * 0.001f;

        private Vector3 InWall(Vector3 p)
        {
            float e0 = Mathf.Min(U0, U0 + Us * len), e1 = Mathf.Max(U0, U0 + Us * len);
            p.x = Mathf.Clamp(p.x, e0, e1);
            p.y = Mathf.Clamp(p.y, V0, V0 + height);
            return p;
        }

        /// <summary>The wall's own ends are drawn as flat strips: a brick that lies in one has no side of its own there.</summary>
        private bool AtEnd(ref int open, float x0, float x1, float y0, float y1)
        {
            float e0 = Mathf.Min(U0, U0 + Us * len), e1 = Mathf.Max(U0, U0 + Us * len);
            bool any = false;
            if (x0 < e0 + 1e-4f) { open &= ~1; any = true; }
            if (x1 > e1 - 1e-4f) { open &= ~2; any = true; }
            if (y0 < V0 + 1e-4f) { open &= ~4; any = true; }
            if (y1 > V0 + height - 1e-4f) { open &= ~8; any = true; }
            return any;
        }

        // ------------------------------------------------------------------------------------------------ the untouched wall

        /// <summary>Bricks away from any break as large rectangles on the grid of half bricks.</summary>
        private void Flat(LR2BrickMesher m, State st)
        {
            int w = _cols * 2 + 1;
            _flat ??= new byte[w * _rows];
            _flatDone ??= new byte[w * _rows];
            float left = _a0 * Pitch;
            for (int pass = 0; pass < (coat ? 3 : 1); pass++)
            {
                // without a coat: both faces and the shape for rounds at once. With one: the shape, then the brickwork under each face
                // where the coat is off
                System.Array.Clear(_flat, 0, _flat.Length);
                for (int r = 0; r < _rows; r++)
                    for (int c = 0; c < _cols; c++)
                    {
                        int a = c + _a0, b = r + _b0;
                        if (_detail[r * _cols + c] || Past(a, b) || !st.stands[Slot(a, b, 0)]) continue;
                        if (Cracked(a, b) && !st.stands[Slot(a, b, 1)]) continue;
                        int h = 2 * c + (b & 1);
                        for (int q = h; q < h + 2; q++)
                        {
                            if (pass > 0 && !Uncoated(pass - 1, left + q * Pitch * 0.5f, b * Course)) continue;
                            _flat[r * w + q] = 1;
                        }
                    }
                for (int r = 0; r < _rows; r++)
                    for (int q = 0; q < w; q++)
                    {
                        if (_flat[r * w + q] == 0) continue;
                        int e = q + 1, top = r + 1;
                        while (e < w && _flat[r * w + e] == 1) e++;
                        for (; top < _rows; top++)
                        {
                            bool all = true;
                            for (int i = q; i < e && all; i++) all = _flat[top * w + i] == 1;
                            if (!all) break;
                        }
                        for (int j = r; j < top; j++) for (int i = q; i < e; i++) _flat[j * w + i] = 0;
                        Vector3 lo = InWall(new Vector3(left + q * Pitch * 0.5f, (r + _b0) * Course, 0f)), hi = InWall(new Vector3(left + e * Pitch * 0.5f, (top + _b0) * Course, 0f));
                        if (hi.x - lo.x < 1e-4f || hi.y - lo.y < 1e-4f) continue;
                        for (int f = 0; f < 2; f++)
                        {
                            if (pass > 0 && f != pass - 1) continue;
                            float s = f == 0 ? 1f : -1f, z = s * (pass == 0 ? thick * 0.5f : face);
                            Vector3 A = new Vector3(lo.x, lo.y, z), B = new Vector3(lo.x, hi.y, z), C = new Vector3(hi.x, hi.y, z), D = new Vector3(hi.x, lo.y, z), look = new Vector3(0f, 0f, s);
                            if (pass == 0) m.Solid(A, B, C, D, look);
                            if (!coat) m.Quad(LR2BrickMesher.Face, A, B, C, D, look);
                            else if (pass > 0) m.Quad(LR2BrickMesher.Under, A, B, C, D, look);
                        }
                    }
            }
        }

        /// <summary>The wall's two ends and its top (and its foot, for a part that falls), as far as bricks stand there.</summary>
        private void Ends(LR2BrickMesher m, State st, bool part)
        {
            float e0 = Mathf.Min(U0, U0 + Us * len), e1 = Mathf.Max(U0, U0 + Us * len), h = thick * 0.5f;
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? e0 : e1, probe = side == 0 ? e0 + 0.002f : e1 - 0.002f;
                for (int f = 0; f < leaves; f++)
                    for (int r = 0; r < _rows;)
                    {
                        if (!StandsAt(st.leaf[f], probe, r + _b0)) { r++; continue; }
                        int q = r;
                        while (q < _rows && StandsAt(st.leaf[f], probe, q + _b0)) q++;
                        float y0 = Mathf.Max(V0, (r + _b0) * Course), y1 = Mathf.Min(V0 + height, (q + _b0) * Course);
                        Strip(m, new Vector3(x, y0, 0f), new Vector3(x, y1, 0f), f, h, new Vector3(side == 0 ? -1f : 1f, 0f, 0f));
                        r = q;
                    }
            }
            for (int side = part ? 0 : 1; side < 2; side++)
            {
                float y = side == 0 ? V0 : V0 + height;
                int b = side == 0 ? _b0 : _b0 + _rows - 1;
                for (int f = 0; f < leaves; f++)
                {
                    float from = float.NaN;
                    for (int c = 0; c <= _cols; c++)
                        for (int p = 0; p < 2; p++)
                        {
                            int a = c + _a0;
                            float x = c == _cols ? e1 : LeftOf(a, b) + (p == 1 ? Mathf.Clamp01(CrackAt(a, b, 0.5f)) * Pitch : 0f);
                            bool on = c < _cols && !Past(a, b) && Up(st.leaf[f], a, b, p);
                            x = Mathf.Clamp(x, e0, e1);
                            if (on && float.IsNaN(from)) from = x;
                            if (on || float.IsNaN(from)) continue;
                            if (x - from > 1e-3f) Strip(m, new Vector3(from, y, 0f), new Vector3(x, y, 0f), f, h, new Vector3(0f, side == 0 ? -1f : 1f, 0f));
                            from = float.NaN;
                        }
                }
            }
        }

        private bool StandsAt(bool[] on, float x, int b)
        {
            float q = (x - (b & 1) * Pitch * 0.5f) / Pitch;
            int a = Mathf.FloorToInt(q);
            return Up(on, a, b, q - a > CrackAt(a, b, 0.5f) ? 1 : 0);
        }

        private void Strip(LR2BrickMesher m, Vector3 p, Vector3 q, int f, float h, Vector3 look)
        {
            float z0 = leaves == 1 ? -h : f == 0 ? 0f : -h, z1 = leaves == 1 ? h : f == 0 ? h : 0f;
            Vector3 a = p, b = q, c = q, d = p;
            a.z = b.z = z0;
            c.z = d.z = z1;
            m.Quad(LR2BrickMesher.Face, a, b, c, d, look);
            m.Solid(a, b, c, d, look);
        }

        // ------------------------------------------------------------------------------------------------ the coat of render

        private byte[] _far;
        private bool[] _on0, _on1, _seen;

        /// <summary>
        /// The coat came off in plates, further than the bricks: lobes of 20 to 40 cm with tongues between them, more on the side the
        /// blow came out, and single patches beyond. It is drawn as a skin of 17 mm on the cells that kept it.
        /// </summary>
        private void Coat(LR2BrickMesher m, State st, bool[] solid, int emptied, int exitFace, bool part)
        {
            int n = nu * nv, cap = 40;
            _far ??= new byte[n];
            _on0 ??= new bool[n]; _on1 ??= new bool[n]; _seen ??= new bool[n];
            bool any = false;
            for (int k = 0; k < n; k++) { _far[k] = solid[k] ? (byte)cap : (byte)0; any |= !solid[k]; }
            if (any)
            {
                for (int j = 0; j < nv; j++)
                    for (int i = 0; i < nu; i++)
                    {
                        int k = j * nu + i, d = _far[k];
                        if (i > 0) d = Mathf.Min(d, _far[k - 1] + 2);
                        if (j > 0) { d = Mathf.Min(d, _far[k - nu] + 2); if (i > 0) d = Mathf.Min(d, _far[k - nu - 1] + 3); if (i < nu - 1) d = Mathf.Min(d, _far[k - nu + 1] + 3); }
                        _far[k] = (byte)d;
                    }
                for (int j = nv - 1; j >= 0; j--)
                    for (int i = nu - 1; i >= 0; i--)
                    {
                        int k = j * nu + i, d = _far[k];
                        if (i < nu - 1) d = Mathf.Min(d, _far[k + 1] + 2);
                        if (j < nv - 1) { d = Mathf.Min(d, _far[k + nu] + 2); if (i > 0) d = Mathf.Min(d, _far[k + nu - 1] + 3); if (i < nu - 1) d = Mathf.Min(d, _far[k + nu + 1] + 3); }
                        _far[k] = (byte)d;
                    }
            }
            float r = Mathf.Sqrt(emptied * cu * cv / Mathf.PI), wide = part ? 0.06f : 0.21f * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(r / 0.6f));
            float halo = part ? 0f : wide * 1.7f, sh = (seed & 1023) * 0.37f, half = 0.5f * Mathf.Min(cu, cv);
            for (int f = 0; f < 2; f++)
            {
                var on = f == 0 ? _on0 : _on1;
                var leafOn = st.leaf[f == 0 || leaves == 1 ? 0 : 1];
                float s0 = sh + f * 41.7f, w = wide * (f == exitFace ? 1.35f : 1f);
                for (int j = 0; j < nv; j++)
                    for (int i = 0; i < nu; i++)
                    {
                        int k = j * nu + i;
                        if (!solid[k]) { on[k] = false; continue; }
                        if (_far[k] >= cap) { on[k] = true; continue; }
                        float d = (_far[k] - 1) * half, u = (i + 0.5f) * cu, v = (j + 0.5f) * cv;
                        bool bare = _far[k] <= (part ? 2 : 3);
                        if (!bare && d < (w * 2f + halo) * 1.5f)
                        {
                            float lobe = Mathf.PerlinNoise(u * 3.3f + s0, v * 3.3f + 7.1f) * 0.72f + Mathf.PerlinNoise(u * 11f + 3.3f, v * 11f + s0) * 0.28f;
                            float back = w * Mathf.Clamp((lobe - 0.27f) * 3.6f, 0.05f, 2f);
                            bare = d < back || halo > 0f && d < back + halo && Mathf.PerlinNoise(u * 8.7f + s0 + 19f, v * 8.7f + 2.3f) > 0.66f + 0.2f * (d - back) / halo;
                        }
                        on[k] = !bare;
                    }
                // nothing holds the coat where the brick behind it is out
                for (int j = 0; j < nv; j++)
                    for (int i = 0; i < nu; i++)
                    {
                        int k = j * nu + i;
                        if (!on[k] || _far[k] > 14) continue;
                        float U = U0 + Us * (i + 0.5f) * cu, V = V0 + (j + 0.5f) * cv, du = 0.6f * cu, dv = 0.6f * cv;
                        on[k] = Behind(leafOn, U, V) && Behind(leafOn, U - du, V - dv) && Behind(leafOn, U + du, V - dv) && Behind(leafOn, U - du, V + dv) && Behind(leafOn, U + du, V + dv);
                    }
                // tongues and flakes one cell wide do not hold
                for (int pass = 0; pass < 2; pass++)
                    for (int j = 0; j < nv; j++)
                        for (int i = 0; i < nu; i++)
                        {
                            int k = j * nu + i;
                            if (!on[k] || _far[k] >= cap) continue;
                            bool l = i == 0 || on[k - 1], q = i == nu - 1 || on[k + 1], d = j == 0 || on[k - nu], t = j == nv - 1 || on[k + nu];
                            if (!(l && d || l && t || q && d || q && t)) on[k] = false;
                        }
                Skin(m, on, f);
            }
        }

        private bool Behind(bool[] on, float U, float V)
        {
            var p = InWall(new Vector3(U, V, 0f));
            int b = Mathf.Clamp(Mathf.FloorToInt(p.y / Course), _b0, _b0 + _rows - 1);
            return StandsAt(on, p.x, b);
        }

        /// <summary>Is some of the half brick from (x, y) on without its coat (front 0, back 1).</summary>
        private bool Uncoated(int f, float x, float y)
        {
            var on = f == 0 ? _on0 : _on1;
            float ua = (x - U0) * Us, ub = (x + Pitch * 0.5f - U0) * Us;
            // the edge of the coat wanders by half a cell
            int i0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(ua, ub) - 0.026f) / cu), 0, nu - 1), i1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(ua, ub) + 0.026f) / cu), 0, nu - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((y - V0 - 0.026f) / cv), 0, nv - 1), j1 = Mathf.Clamp(Mathf.FloorToInt((y + Course - V0 + 0.026f) / cv), 0, nv - 1);
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) if (!on[j * nu + i]) return true;
            return false;
        }

        private bool Kept(bool[] on, int i, int j) => i >= 0 && i < nu && j >= 0 && j < nv && on[j * nu + i];

        /// <summary>A corner of the coat; at its edge it wanders by up to half a cell.</summary>
        private Vector3 Edge(bool[] on, int x, int y, int f, float z)
        {
            int have = 0, all = 0;
            for (int j = y - 1; j <= y; j++)
                for (int i = x - 1; i <= x; i++)
                    if (i >= 0 && i < nu && j >= 0 && j < nv) { all++; if (on[j * nu + i]) have++; }
            float u = x * cu, v = y * cv;
            if (have > 0 && have < all)
            {
                if (x > 0 && x < nu) u += (CellWall.Hash01(x, y, seed + 103 + f * 13) - 0.5f) * 0.62f * cu;
                if (y > 0 && y < nv) v += (CellWall.Hash01(x, y, seed + 104 + f * 13) - 0.5f) * 0.62f * cv;
            }
            return new Vector3(U0 + Us * u, V0 + v, z);
        }

        private void Skin(LR2BrickMesher m, bool[] on, int f)
        {
            float s = f == 0 ? 1f : -1f, z = s * thick * 0.5f, deep = s * (face - 0.002f);
            var look = new Vector3(0f, 0f, s);
            System.Array.Clear(_seen, 0, _seen.Length);
            bool Whole(int i, int j)
            {
                for (int y = j - 1; y <= j + 1; y++)
                    for (int x = i - 1; x <= i + 1; x++)
                        if (x >= 0 && x < nu && y >= 0 && y < nv && !on[y * nu + x]) return false;
                return true;
            }
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    int k = j * nu + i;
                    if (_seen[k] || !on[k]) continue;
                    if (Whole(i, j))
                    {
                        int w = 1, h = 1;
                        while (i + w < nu && !_seen[k + w] && Whole(i + w, j)) w++;
                        for (; j + h < nv; h++)
                        {
                            bool all = true;
                            for (int x = 0; x < w && all; x++) all = !_seen[k + h * nu + x] && Whole(i + x, j + h);
                            if (!all) break;
                        }
                        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) _seen[k + y * nu + x] = true;
                        float x0 = U0 + Us * i * cu, x1 = U0 + Us * (i + w) * cu, y0 = V0 + j * cv, y1 = V0 + (j + h) * cv;
                        m.Quad(LR2BrickMesher.Face, new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z), new Vector3(x1, y0, z), look);
                        continue;
                    }
                    _seen[k] = true;
                    Vector3 a = Edge(on, i, j, f, z), b = Edge(on, i, j + 1, f, z), c = Edge(on, i + 1, j + 1, f, z), d = Edge(on, i + 1, j, f, z);
                    m.Quad(LR2BrickMesher.Face, a, b, c, d, look);
                    // the edge of the plate
                    if (i > 0 && !Kept(on, i - 1, j)) Step(m, a, b, deep, new Vector3(-Us, 0f, 0f));
                    if (i < nu - 1 && !Kept(on, i + 1, j)) Step(m, d, c, deep, new Vector3(Us, 0f, 0f));
                    if (j > 0 && !Kept(on, i, j - 1)) Step(m, a, d, deep, Vector3.down);
                    if (j < nv - 1 && !Kept(on, i, j + 1)) Step(m, b, c, deep, Vector3.up);
                }
        }

        private static void Step(LR2BrickMesher m, Vector3 a, Vector3 b, float deep, Vector3 look)
        {
            Vector3 c = b, d = a;
            c.z = d.z = deep;
            m.Quad(LR2BrickMesher.Mortar, a, b, c, d, look);
        }
    }
}
