using System.Collections.Generic;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// The wall's side of a replay (<see cref="ReplayWorld"/>). The match log names every cell a wall lost, and a replay takes the same
    /// ones out: at once and in silence for what happened before the clip, with dust, sound and falling pieces for what happens in it.
    /// A clip that starts again gets its walls back. Nothing is decided here: no support is checked and no edge is roughened, the
    /// cells that went that way have rows of their own.
    /// </summary>
    public sealed partial class CellWall
    {
        /// <summary>The wall before the replay touched it.</summary>
        private bool[] _wholeSolid;
        private int[] _wholeCrown;
        private int _wholeEmptied;
        /// <summary>Pieces of a logged fall that have not left yet: a few in each frame, as in the match.</summary>
        private readonly Queue<List<List<int>>> _replayFall = new Queue<List<List<int>>>();
        private Vector3 _replaySide;
        private float _replayV0, _replayV1;

        internal bool SameGrid(int nu, int nv) => _nu == nu && _nv == nv;

        private bool _exitFixed;
        /// <summary>The logged face the first shots came out of.</summary>
        internal void ReplayExitFace(int face) { _exitFace = face; _exitFixed = true; }
        internal bool ReplayFalling => _replayFall.Count > 0;
        /// <summary>Metres along the wall and up from its foot.</summary>
        internal Vector2 ReplayPlane(Vector3 world) => PlanePoint(transform, _lenZ, world);

        /// <summary>Notes the whole wall. <paramref name="pieces"/>: something falls off it in the clip, so its chunks are laid out now and
        /// not in the frame it breaks.</summary>
        internal void ReplayReady(bool pieces)
        {
            if (_wholeSolid != null) return;
            _wholeSolid = (bool[])_solid.Clone();
            _wholeCrown = (int[])_crown?.Clone();
            _wholeEmptied = _emptied;
            if (pieces && Building && !Bricked) EnsureChunks();
        }

        /// <summary>The wall as it stood after the first <paramref name="rows"/> of these rows: no dust, no sound, nothing falls.</summary>
        internal void ReplayShow(List<int[]> gone, int rows, float t)
        {
            ReplayReady(false);
            if (Bricked) { ShowBricks(gone, rows, t); return; }
            while (_replayFall.Count > 0) foreach (var cells in _replayFall.Dequeue()) Return(cells);
            var want = (bool[])_wholeSolid.Clone();
            int empty = _wholeEmptied;
            for (int r = 0; r < rows && r < gone.Count; r++)
                foreach (int k in gone[r])
                    if (k >= 0 && k < want.Length && want[k]) { want[k] = false; empty++; }
            bool same = true;
            for (int k = 0; k < want.Length && same; k++) same = want[k] == _solid[k];
            if (same) return;
            System.Array.Copy(want, _solid, want.Length);
            SheetCellsChanged();
            if (_crown != null)
                for (int i = 0; i < _nu; i++) _crown[i] = _wholeCrown[i] >= 0 && want[_wholeCrown[i] * _nu + i] ? _wholeCrown[i] : -1;
            _emptied = empty;
            _skinStep = 0;
            if (_chunk != null)
            {
                System.Array.Clear(_chunkSolid, 0, _chunkSolid.Length);
                for (int k = 0; k < _solid.Length; k++) if (_solid[k]) _chunkSolid[_chunk[k]]++;
            }
            _dustCells.Clear();
            RebuildAll();
            SayRedrawn(true);
        }

        /// <summary>
        /// The cells of one row leave now. <paramref name="way"/>: where the round or the blast went (zero: not known).
        /// <paramref name="fall"/>: the rectangle (u0, v0, u1, v1 in metres) of a fall that is going on; what lies in it drops in pieces.
        /// <paramref name="hole"/>: centre and radius of the hole a blast made at that moment; that part goes as dust.
        /// </summary>
        internal void ReplayBreak(int[] cells, Vector3 way, bool blast, Vector4 fall, Vector3 hole)
        {
            if (cells == null) return;
            if (Bricked) { BreakBricks(cells, blast); return; }
            if (way.sqrMagnitude > 1e-6f) SetThrough(way);
            bool falls = _chunk != null && fall.z > fall.x;
            _groupShare.Clear();
            if (_chunk != null && !blast && !falls)
                foreach (int k in cells)
                {
                    if (k < 0 || k >= _solid.Length || !_solid[k]) continue;
                    _groupShare.TryGetValue(_chunk[k], out int n);
                    _groupShare[_chunk[k]] = n + 1;
                }
            var dust = Borrow();
            var down = Borrow();
            Dictionary<int, List<int>> off = null;
            foreach (int k in cells)
            {
                if (k < 0 || k >= _solid.Length || !_solid[k]) continue;
                if (falls)
                {
                    float u = (k % _nu + 0.5f) * _cu, v = (k / _nu + 0.5f) * _cv;
                    bool inHole = hole.z > 0f && (new Vector2(u, v) - new Vector2(hole.x, hole.y)).sqrMagnitude < hole.z * hole.z;
                    (!inHole && u > fall.x - _cu && u < fall.z + _cu && v > fall.y - _cv && v < fall.w + _cv ? down : dust).Add(k);
                    continue;
                }
                // a chunk that leaves as a whole, all at once, was shot off its edge
                int share = 0;
                if (_groupShare.Count > 0) _groupShare.TryGetValue(_chunk[k], out share);
                if (share < 24 || share < _chunkSolid[_chunk[k]]) { dust.Add(k); continue; }
                off ??= new Dictionary<int, List<int>>();
                if (!off.TryGetValue(_chunk[k], out var chunk)) off[_chunk[k]] = chunk = Borrow();
                chunk.Add(k);
            }
            if (down.Count > 0) ReplayDrop(down);
            _dustOn = LR2WallDust.Enabled;
            if (blast) _dustPower = 1.7f;
            foreach (int k in dust) SetEmpty(k % _nu, k / _nu);
            _dustOn = false;
            if (off != null) foreach (var chunk in off.Values) { ReplayKnockOff(chunk); Return(chunk); }
            Return(dust);
            Return(down);
        }

        /// <summary>One chunk goes to the far side.</summary>
        private void ReplayKnockOff(List<int> cells)
        {
            var piece = NewPiece();
            bool solidPiece = AddFragment(piece, cells);
            float u = 0f, v = 0f;
            foreach (int k in cells) { u += (k % _nu + 0.5f) * _cu; v += (k / _nu + 0.5f) * _cv; SetEmpty(k % _nu, k / _nu); }
            RebuildDirty();     // the collider takes the new shape before the piece gets its body
            if (solidPiece)
                Launch(piece, _through * Random.Range(0.9f, 1.6f) + Vector3.down * 0.3f + WorldAxisL * Random.Range(-0.3f, 0.3f),
                       Vector3.Cross(Vector3.up, _through) * Random.Range(1.5f, 4f) + Random.insideUnitSphere * 1.5f, 0.35f);
            else Destroy(piece.go);
            LR2BreakSounds.ChunkOff(PlaneToWorld(u / cells.Count, v / cells.Count, 0f), _surface);
        }

        /// <summary>These cells come down: along the chunks and in a handful of pieces, as <see cref="FallInChunks"/> lets them fall.</summary>
        private void ReplayDrop(List<int> cells)
        {
            _replaySide = -_through;      // it tips to the side the fire came from
            _take.Clear();
            float v0 = float.MaxValue, v1 = 0f;
            foreach (int k in cells)
            {
                _take.Add(_chunk[k]);
                float v = (k / _nu + 0.5f) * _cv;
                v0 = Mathf.Min(v0, v);
                v1 = Mathf.Max(v1, v);
            }
            if (_replayFall.Count == 0) { _replayV0 = v0; _replayV1 = v1; }
            else { _replayV0 = Mathf.Min(_replayV0, v0); _replayV1 = Mathf.Max(_replayV1, v1); }
            int f = 0;
            while ((_take.Count >> (2 * f)) > MaxFragments && f < 3) f++;
            int p = f + 1;
            for (; p < 7; p++)
            {
                _pieceKeys.Clear();
                foreach (int c in _take) _pieceKeys.Add(Key(c, p, 0, 0));
                if (_pieceKeys.Count <= MaxPieces) break;
            }
            var fragments = new Dictionary<int, List<int>>();
            foreach (int k in cells)
            {
                int key = Key(_chunk[k], f, 0, 0);
                if (!fragments.TryGetValue(key, out var list)) fragments[key] = list = Borrow();
                list.Add(k);
            }
            var pieces = new Dictionary<int, List<List<int>>>();
            foreach (var fragment in fragments.Values)
            {
                int key = Key(_chunk[fragment[0]], p, 0, 0);
                if (!pieces.TryGetValue(key, out var list)) pieces[key] = list = new List<List<int>>(4);
                list.Add(fragment);
            }
            foreach (var piece in pieces.Values) _replayFall.Enqueue(piece);

            if (!LR2WallDust.Enabled) return;
            // dust along the line where the falling part leaves the wall that stays
            var places = LR2WallDust.Places;
            places.Clear();
            var gone = new HashSet<int>(cells);
            bool Stands(int i, int j) => S(i, j) && !gone.Contains(j * _nu + i);
            foreach (int k in cells)
            {
                int i = k % _nu, j = k / _nu;
                if (Stands(i - 1, j) || Stands(i + 1, j) || Stands(i, j - 1) || Stands(i, j + 1) || (i * 7 + j * 13) % 41 == 0)
                    places.Add(PlaneToWorld((i + 0.5f) * _cu, (j + 0.5f) * _cv, 0f));
            }
            LR2WallDust.Seam(DustKind, _replaySide, _thick, cells.Count * _cu * _cv);
        }

        /// <summary>For the check: cells that are not as these rows leave them (0 while a fall is still on its way).</summary>
        internal int ReplayWrong(List<int[]> gone, int rows)
        {
            if (_wholeSolid == null || _replayFall.Count > 0) return 0;
            var want = (bool[])_wholeSolid.Clone();
            for (int r = 0; r < rows && r < gone.Count; r++)
                foreach (int k in gone[r]) if (k >= 0 && k < want.Length) want[k] = false;
            int wrong = 0;
            for (int k = 0; k < want.Length; k++) if (want[k] != _solid[k]) wrong++;
            return wrong;
        }

        internal void ReplayCrumble(Vector3 at, float area) => LR2BreakSounds.Crumble(at, area, _surface);

        internal void ReplayClearStubs() => DestroyStubs();

        /// <summary>The bent bars that a logged fall left in the edge (rect: u0, v0, u1, v1 in metres; fall: its number in the match).</summary>
        internal void ReplayStubs(Vector4 rect, int fall, Vector3 way)
        {
            if (_surface == LR2.Combat.SurfaceType.Wood || _surface == LR2.Combat.SurfaceType.Plastic || _surface == LR2.Combat.SurfaceType.Metal || _thick < 0.15f
                || _jagged && (Kind == WallKind.Brick || Kind == WallKind.Render)) return;
            Collapses = fall;
            Stubs(Mathf.RoundToInt(rect.x / _cu), Mathf.RoundToInt(rect.z / _cu) - 1, Mathf.RoundToInt(rect.y / _cv), Mathf.RoundToInt(rect.w / _cv) - 1,
                  Vector3.Dot(way, WorldAxisT) > 0f ? -WorldAxisT : WorldAxisT);
        }

        /// <summary>The next pieces of a fall leave the wall, no more in one frame than in the match.</summary>
        internal void ReplayStep()
        {
            if (_replayFall.Count == 0) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int n = 0; _replayFall.Count > 0 && (n == 0 || n < 3 && clock.Elapsed.TotalMilliseconds < FallFrameBudgetMs); n++)
            {
                var piece = NewPiece();
                int parts = 0;
                foreach (var cells in _replayFall.Dequeue())
                {
                    bool solidPart = AddFragment(piece, cells);
                    if (solidPart) parts++;
                    _dustOn = !solidPart && LR2WallDust.Enabled;      // crumbs go as dust
                    foreach (int k in cells) SetEmpty(k % _nu, k / _nu);
                    _dustOn = false;
                    Return(cells);
                }
                if (parts == 0) { Destroy(piece.go); continue; }
                float high = Mathf.InverseLerp(_replayV0, _replayV1, piece.vSum / piece.cells);
                Launch(piece, _replaySide * Mathf.Lerp(0.15f, 0.9f, high) * Random.Range(0.7f, 1.3f) + Vector3.down * Random.Range(0.3f, 0.8f) + WorldAxisL * Random.Range(-0.35f, 0.35f),
                       Vector3.Cross(Vector3.up, _replaySide) * Random.Range(0.3f, 1.5f) * Mathf.Lerp(0.6f, 1.3f, high) + Random.insideUnitSphere * 0.6f, 1f);
            }
            RebuildDirty();
        }
    }
}
