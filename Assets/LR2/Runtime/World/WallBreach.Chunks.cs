using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B329, second step (user 12-18 17:15: "the holes are awesome, but the broken wall after is too clean.... make it randomly rough,
    /// or fully modular, (where they shoot)"): a building's wall is made of irregular chunks, and it breaks along them.
    ///
    /// The first step let everything over a hole fall as one slab cut along the hole's two outermost columns, so the wall that stayed
    /// had two straight edges from the hole to the roof, and the slab turned into plain blocks. Now each wall has a map of chunks:
    /// every 5 cm cell belongs to the nearest of a set of scattered points (blocks of about 42 by 32 cm in masonry laid like a bond,
    /// boards of 22 cm in wood, sheets of 70 by 90 cm in metal), with the borders pushed about by noise so no two are alike.
    /// <list type="bullet">
    /// <item>What hangs too far still comes down, but whole chunks at a time: a chunk that is mostly over the hole goes with it (and
    /// bites into the wall beside it), a chunk that is mostly held stays and sticks out as a tooth. The edge left behind follows the
    /// chunks, is nibbled once more, and in masonry a few bent bars stay in it.</item>
    /// <item>The falling part is not one slab: it leaves in several pieces that tip at their own speed, and each piece breaks into
    /// its chunks where it lands. The chunks keep the wall's own faces and lie where they fell.</item>
    /// <item>Where they shoot: every hit counts for the chunk it lands in. A chunk at a free edge (a hole, an opening) that has
    /// taken enough hits breaks off and falls to the far side, so a hole and an opening are widened piece by piece.</item>
    /// </list>
    /// The idea of bonded chunks that leave as islands follows NVIDIA Blast (support graph, BSD-3) and the Voronoi fracture common in
    /// games; no code of either. <c>-lr2NoWallChunks</c> goes back to the single slab.
    /// </summary>
    public sealed partial class CellWall
    {
        public static bool ChunksOn => (CollapseOn || NetWorld.Shows) && !LR2RunFlags.HasFlag("-lr2NoWallChunks");
        public static int ChunksKnocked { get; private set; }

        private const int MaxFragments = 48, MaxPieces = 12;
        private const float FallFrameBudgetMs = 4f;
        /// <summary>For the pieces of a fall that are made while it still hangs in the wall.</summary>
        private const float PrepareFrameBudgetMs = 2.5f;
        private ushort[] _chunk;
        private int[] _chunkSolid;
        private ushort[] _chunkHits;
        private int _gx, _gy, _chunkSeed;
        private float _sx, _sy;
        private bool[] _only;
        private readonly Dictionary<int, int> _groupShare = new Dictionary<int, int>();
        private readonly HashSet<int> _take = new HashSet<int>();
        private readonly HashSet<int> _pieceKeys = new HashSet<int>();
        private readonly Dictionary<int, List<int>> _fragCells = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, List<List<int>>> _pendingGroups = new Dictionary<int, List<List<int>>>();
        private readonly Queue<PendingPiece> _pendingFall = new Queue<PendingPiece>();
        private int _pendingFi0, _pendingFi1, _pendingFj0, _pendingFj1;
        private float _pendingV0, _pendingV1, _pendingArea;
        private Vector3 _pendingSide, _pendingCentre;
        // B290: the pieces are made out of sight, a few ms in a frame, and let go together when the last one is ready
        private bool _fallWaiting;
        private FallingPiece _making;
        private List<List<int>> _makingParts;
        private int _makingAt, _fallFrames;
        private double _fallMs;
        private readonly List<FallingPiece> _ready = new List<FallingPiece>();
        private readonly List<int> _fallLeaves = new List<int>();
        private bool _pendingStubs;
        private readonly List<(GameObject bar, int cell)> _stubs = new List<(GameObject, int)>();
        private static readonly Stack<List<int>> s_lists = new Stack<List<int>>();

        private struct PendingPiece
        {
            public List<List<int>> fragments;
        }

        private sealed class FallingPiece
        {
            public GameObject go;
            public float area, uSum, vSum;
            public int cells, fragments;
        }

        private bool HasPendingFall => _fallWaiting || _pendingStubs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetChunks() { ChunksKnocked = 0; s_lists.Clear(); }

        // ------------------------------------------------------------------------------------------------ the chunk map

        /// <summary>Gives every cell its chunk: the nearest of the scattered points, with the borders pushed about by noise.</summary>
        private void EnsureChunks()
        {
            if (_chunk != null) return;
            StartChunks();
            while (_mapRow < _nv) MapRow(_mapRow++);
            FinishChunks();
        }

        // The map of a big wall takes 10 to 15 ms (B290). It is made over a few frames from the wall's first hole on; rounds that land
        // before it is there count when it is.
        private const float MapFrameBudgetMs = 2.5f;
        private ushort[] _map;
        private float[] _siteX, _siteY;
        private int _mapRow;
        private readonly List<(Vector2 p, Vector3 dir)> _earlyHits = new List<(Vector2, Vector3)>();

        /// <summary>True while the chunk map is being made: nothing breaks off or falls until it is there.</summary>
        private bool MapChunks()
        {
            if (_chunk != null || _map == null && _earlyHits.Count == 0 && !_supportDue) return false;
            if (!ChunksOn) return false;
            if (_map == null) StartChunks();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (_mapRow < _nv && clock.Elapsed.TotalMilliseconds < MapFrameBudgetMs) MapRow(_mapRow++);
            if (_mapRow < _nv) return true;
            FinishChunks();
            _dustOn = LR2WallDust.Enabled;
            for (int n = 0; n < _earlyHits.Count; n++) if (ChunkHit(_earlyHits[n].p, _earlyHits[n].dir)) _supportDue = true;
            _dustOn = false;
            _earlyHits.Clear();
            return false;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void StartChunks()
        {
            if (_map != null) return;
            bool wood = _surface == SurfaceType.Wood || _surface == SurfaceType.Plastic, metal = _surface == SurfaceType.Metal;
            float wantX = wood ? 0.22f : metal ? 0.70f : 0.42f, wantY = wood ? 1.10f : metal ? 0.90f : 0.32f;
            // B352: boards that lie across the wall break off along their grain
            bool lying = _jagged && Kind == WallKind.PlankH;
            if (lying) { wantX = 1.10f; wantY = 0.30f; }
            _gx = Mathf.Clamp(Mathf.RoundToInt(_len / wantX), 1, 250);
            _gy = Mathf.Clamp(Mathf.RoundToInt(_height / wantY), 1, 250);
            _sx = _len / _gx;
            _sy = _height / _gy;
            Vector3 at = transform.position;
            _chunkSeed = WallBreach.StableHash(name) ^ (Mathf.RoundToInt(at.x * 10f) * 73856093) ^ (Mathf.RoundToInt(at.z * 10f) * 19349663);
            float jx = lying ? 0.38f : wood ? 0.10f : 0.30f, jy = lying ? 0.10f : wood ? 0.38f : 0.28f;
            _siteX = new float[_gx * _gy];
            _siteY = new float[_gx * _gy];
            for (int b = 0; b < _gy; b++)
                for (int a = 0; a < _gx; a++)
                {
                    // every second course half a block along, as bricks and blocks are laid
                    float bond = (b & 1) == 1 ? 0.5f : 0f;
                    int idx = b * _gx + a;
                    _siteX[idx] = a + bond + 0.5f + (Hash01(a, b, _chunkSeed) - 0.5f) * 2f * jx;
                    _siteY[idx] = b + 0.5f + (Hash01(a, b, _chunkSeed + 17) - 0.5f) * 2f * jy;
                }
            _map = new ushort[_nu * _nv];
            _mapRow = 0;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void FinishChunks()
        {
            var solid = new int[_gx * _gy];
            for (int k = 0; k < _map.Length; k++) if (_solid[k]) solid[_map[k]]++;
            _chunkHits = new ushort[_gx * _gy];
            _chunkSolid = solid;
            _chunk = _map;
            _map = null;
            _siteX = _siteY = null;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void MapRow(int j)
        {
            bool wood = _surface == SurfaceType.Wood || _surface == SurfaceType.Plastic;
            float invSx = 1f / _sx, invSy = 1f / _sy, seedF = (_chunkSeed & 1023) * 0.37f, warp = wood ? 0.02f : 0.07f;
            if (_jagged) _facet ??= new int[_nu * _nv];
            float y = (j + 0.5f) * _cv;
            int rowOff = j * _nu;
            for (int i = 0; i < _nu; i++)
            {
                int k = rowOff + i;
                if (!_solid[k]) continue;
                float x = (i + 0.5f) * _cu, yc = y;
                // B352: a facet belongs to one chunk as a whole, so chunks part along bricks, plates and splinters
                if (_jagged) _facet[k] = FacetAt(x, y, out x, out yc);
                // the border wanders (noise of about 25 cm) and frays (a third of a cell)
                float qx = (x + (Mathf.PerlinNoise(x * 4f + seedF, yc * 4f + 3.1f) - 0.5f) * 2f * warp + (_jagged ? 0f : (Hash01(i, j, _chunkSeed) - 0.5f) * 0.35f * _cu)) * invSx;
                float qy = (yc + (Mathf.PerlinNoise(x * 4f + 9.7f, yc * 4f + seedF) - 0.5f) * 2f * warp) * invSy;
                int b0 = Mathf.Clamp(Mathf.FloorToInt(qy), 0, _gy - 1);
                int best = 0;
                float bestD = float.MaxValue;
                for (int b = Mathf.Max(0, b0 - 1); b <= Mathf.Min(_gy - 1, b0 + 1); b++)
                {
                    int a0 = Mathf.FloorToInt(qx - ((b & 1) == 1 ? 0.5f : 0f));
                    int bOff = b * _gx;
                    for (int a = a0 - 1; a <= a0 + 1; a++)
                    {
                        if (a < 0 || a >= _gx) continue;
                        int idx = bOff + a;
                        float dx = qx - _siteX[idx], dy = qy - _siteY[idx];
                        float d = dx * dx + dy * dy;
                        if (d < bestD) { bestD = d; best = idx; }
                    }
                }
                _map[k] = (ushort)best;
            }
        }

        /// <summary>Hits a chunk at a free edge takes before it breaks off.</summary>
        private int ChunkHitsToBreak()
        {
            switch (_surface)
            {
                case SurfaceType.Wood: return 3;
                case SurfaceType.Plastic: return 3;
                case SurfaceType.Metal: return Mathf.RoundToInt(7f + 12f * _thick);
                default: return Mathf.RoundToInt(6f + 14f * _thick);
            }
        }

        /// <summary>The cells a chunk can reach (its point and those around it), clamped to the wall.</summary>
        private void ChunkRange(int c, out int i0, out int i1, out int j0, out int j1)
        {
            int a = c % _gx, b = c / _gx;
            float more = _jagged ? 0.25f : 0f;     // half a facet lies past the points that chose the chunk
            i0 = Mathf.Max(0, Mathf.FloorToInt(((a - 1.3f) * _sx - more) / _cu));
            i1 = Mathf.Min(_nu - 1, Mathf.CeilToInt(((a + 2.8f) * _sx + more) / _cu));
            j0 = Mathf.Max(0, Mathf.FloorToInt(((b - 1.3f) * _sy - more) / _cv));
            j1 = Mathf.Min(_nv - 1, Mathf.CeilToInt(((b + 2.3f) * _sy + more) / _cv));
        }

        // ------------------------------------------------------------------------------------------------ where they shoot

        /// <summary>
        /// A round landed at <paramref name="p"/>: it counts for the chunk there, and a chunk at a free edge that has taken enough
        /// breaks off and falls to the far side. True when a chunk left the wall.
        /// </summary>
        private bool ChunkHit(Vector2 p, Vector3 dir)
        {
            if (_chunk == null)
            {
                if (_earlyHits.Count < 64) _earlyHits.Add((p, dir));
                return false;
            }
            int i = Mathf.Clamp(Mathf.FloorToInt(p.x / _cu), 0, _nu - 1), j = Mathf.Clamp(Mathf.FloorToInt(p.y / _cv), 0, _nv - 1);
            if (_jagged && !SolidNear(p, out i, out j)) return false;
            int k = j * _nu + i;
            if (!_solid[k])
            {
                // a hit on the side of a hole lands in the empty cell next to the wall it struck
                if (i > 0 && _solid[k - 1]) k--;
                else if (i < _nu - 1 && _solid[k + 1]) k++;
                else if (j > 0 && _solid[k - _nu]) k -= _nu;
                else if (j < _nv - 1 && _solid[k + _nu]) k += _nu;
                else return false;
            }
            int c = _chunk[k];
            if (_fallWaiting && _take.Contains(c)) return false;     // on its way down already
            int need = ChunkHitsToBreak();
            if (_chunkHits[c] < ushort.MaxValue) _chunkHits[c]++;
            if (_chunkHits[c] < need) return false;

            // free edge: the part of the chunk's border that faces air the fire made; a chunk held all round stays (holes are for that)
            ChunkRange(c, out int i0, out int i1, out int j0, out int j1);
            int border = 0, free = 0;
            var cells = Borrow();
            for (int y = j0; y <= j1; y++)
                for (int x = i0; x <= i1; x++)
                {
                    int q = y * _nu + x;
                    if (!_solid[q] || _chunk[q] != c) continue;
                    cells.Add(q);
                    bool edge = false, open = false;
                    if (x > 0) Side(q - 1, c, ref edge, ref open);
                    if (x < _nu - 1) Side(q + 1, c, ref edge, ref open);
                    if (y > 0) Side(q - _nu, c, ref edge, ref open);
                    if (y < _nv - 1) Side(q + _nu, c, ref edge, ref open);
                    if (edge) border++;
                    if (open) free++;
                }
            if (cells.Count == 0 || free < 3 || free < 0.18f * border)
            {
                // held all round: half the count stays, so a chunk laid bare later still needs hits of its own
                _chunkHits[c] = (ushort)(need / 2);
                Return(cells);
                return false;
            }

            _chunkHits[c] = 0;
            _groupShare.Clear();
            Vector3 push = dir.sqrMagnitude > 1e-6f ? dir.normalized : -WorldAxisT;
            // through the wall, away from the shooter
            Vector3 through = Vector3.Dot(push, WorldAxisT) >= 0f ? WorldAxisT : -WorldAxisT;
            float cu = 0f, cv = 0f;
            foreach (int q in cells) { cu += (q % _nu + 0.5f) * _cu; cv += (q / _nu + 0.5f) * _cv; }
            Vector3 centre = PlaneToWorld(cu / cells.Count, cv / cells.Count, 0f);
            var piece = Bricked ? null : NewPiece();
            bool solidPiece = piece != null && AddFragment(piece, cells);
            int net = NetMark();
            foreach (int q in cells) SetEmpty(q % _nu, q / _nu);
            if (solidPiece) NetPiece(net);
            // the wall's collider takes the new shape before the piece gets its body, or the piece starts inside the wall and is thrown out
            RebuildDirty();
            // what is left of a chunk the holes ate is a crumb: it goes as dust
            if (solidPiece)
                Launch(piece, through * Random.Range(0.9f, 1.6f) + Vector3.down * 0.3f + WorldAxisL * Random.Range(-0.3f, 0.3f),
                       Vector3.Cross(Vector3.up, through) * Random.Range(1.5f, 4f) + Random.insideUnitSphere * 1.5f, 0.35f);
            else if (piece != null) Destroy(piece.go);
            Return(cells);
            if (!LR2WallDust.Enabled) ImpactSystem.SpawnBulletImpact(centre + through * (_thick * 0.5f), through, push, _surface, true, null, false);
            LR2BreakSounds.ChunkOff(centre, _surface);
            ImpactSystem.ClearDecalsNear(centre, Mathf.Max(_sx, _sy), WorldAxisT, _thick * 0.5f + 0.25f);
            ChunksKnocked++;
            PruneStubs();
            return true;
        }

        private void Side(int q, int c, ref bool edge, ref bool open)
        {
            if (!_solid[q]) { edge = true; open = true; }
            else if (_chunk[q] != c) edge = true;
        }

        private static List<int> Borrow() => s_lists.Count > 0 ? s_lists.Pop() : new List<int>(256);
        private static void Return(List<int> l) { l.Clear(); if (s_lists.Count < 64) s_lists.Push(l); }

        // ------------------------------------------------------------------------------------------------ what falls, in chunks

        /// <summary>
        /// The hanging group comes down along the chunks: a chunk that is mostly in the group goes whole, a chunk that is mostly
        /// held stays whole. False when no chunk qualifies (a thin sliver): the caller lets the cells fall as they are. This only
        /// works out what goes; the pieces are made in the next frames (<see cref="PrepareFall"/>) and then let go at once.
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private bool FallInChunks(List<int> group)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EnsureChunks();
            _groupShare.Clear();
            int gi0 = _nu, gi1 = -1, gj0 = _nv, gj1 = -1;
            foreach (int k in group)
            {
                int c = _chunk[k];
                _groupShare.TryGetValue(c, out int have);
                _groupShare[c] = have + 1;
                int i = k % _nu, j = k / _nu;
                if (i < gi0) gi0 = i;
                if (i > gi1) gi1 = i;
                if (j < gj0) gj0 = j;
                if (j > gj1) gj1 = j;
            }
            _take.Clear();
            foreach (var kv in _groupShare)
                if (kv.Value >= 0.45f * Mathf.Max(1, _chunkSolid[kv.Key])) _take.Add(kv.Key);
            if (_take.Count == 0) return false;
            if (!Bricked) LayOut();

            // the cells of the chunks that go: the group's own and what those chunks hold of the standing wall beside it
            float past = _jagged ? 0.25f : 0f;
            int reachI = Mathf.CeilToInt((4.1f * _sx + past) / _cu), reachJ = Mathf.CeilToInt((2.7f * _sy + past) / _cv);
            int i0 = Mathf.Max(0, gi0 - reachI), i1 = Mathf.Min(_nu - 1, gi1 + reachI), j0 = Mathf.Max(0, gj0 - reachJ), j1 = Mathf.Min(_nv - 1, gj1 + reachJ);
            // a wall of bricks makes no pieces of its own: its cells leave at once and break into bricks (FallInBricks)
            var all = Bricked ? Borrow() : null;
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    int k = j * _nu + i;
                    if (!_solid[k] || !_take.Contains(_chunk[k])) continue;
                    if (all != null) all.Add(k); else Lay(i, j);
                }
            if (all != null)
            {
                bool any = all.Count > 0;
                if (any) FallInBricks(all);
                Return(all);
                return any;
            }
            if (!LaidOut(clock)) return false;
            NetSoon();
            return true;
        }

        private int _layFragment, _layPiece, _layTotal, _layI0, _layI1, _layJ0, _layJ1;

        /// <summary>How the chunks that go (<see cref="_take"/>) share out: fewer, bigger fragments for a big fall, which leave in a handful of
        /// pieces. Then <see cref="Lay"/> for each of their cells, row by row, and <see cref="LaidOut"/>.</summary>
        private void LayOut()
        {
            int f = 0;
            while ((_take.Count >> (2 * f)) > MaxFragments && f < 3) f++;
            int oa = Collapses & 1, ob = (Collapses >> 1) & 1;
            int p = f + 1;
            for (; p < 7; p++)
            {
                _pieceKeys.Clear();
                foreach (int c in _take) _pieceKeys.Add(Key(c, p, oa, ob));
                if (_pieceKeys.Count <= MaxPieces) break;
            }
            _layFragment = f;
            _layPiece = p;
            foreach (var l in _fragCells.Values) Return(l);
            _fragCells.Clear();
            _layTotal = 0;
            _layI0 = _nu; _layI1 = -1; _layJ0 = _nv; _layJ1 = -1;
        }

        private void Lay(int i, int j)
        {
            int k = j * _nu + i;
            int key = Key(_chunk[k], _layFragment, Collapses & 1, (Collapses >> 1) & 1);
            if (!_fragCells.TryGetValue(key, out var list)) { list = Borrow(); _fragCells[key] = list; }
            list.Add(k);
            _layTotal++;
            if (i < _layI0) _layI0 = i;
            if (i > _layI1) _layI1 = i;
            if (j < _layJ0) _layJ0 = j;
            if (j > _layJ1) _layJ1 = j;
        }

        /// <summary>The pieces wait for <see cref="PrepareFall"/>. False when there are none.</summary>
        private bool LaidOut(System.Diagnostics.Stopwatch clock)
        {
            if (_layTotal == 0) return false;
            int total = _layTotal, fi0 = _layI0, fi1 = _layI1, fj0 = _layJ0, fj1 = _layJ1;
            _pendingGroups.Clear();
            foreach (var kv in _fragCells)
            {
                int pieceKey = Key(_chunk[kv.Value[0]], _layPiece, Collapses & 1, (Collapses >> 1) & 1);
                if (!_pendingGroups.TryGetValue(pieceKey, out var frags)) { frags = new List<List<int>>(4); _pendingGroups[pieceKey] = frags; }
                frags.Add(kv.Value);
            }
            _fragCells.Clear();
            foreach (var kv in _pendingGroups) _pendingFall.Enqueue(new PendingPiece { fragments = kv.Value });
            _pendingGroups.Clear();
            _fallBy = _cause;

            float u0 = fi0 * _cu, u1 = (fi1 + 1) * _cu, v0 = fj0 * _cv, v1 = (fj1 + 1) * _cv;
            float area = total * _cu * _cv;
            Vector3 centre = PlaneToWorld((u0 + u1) * 0.5f, (v0 + v1) * 0.5f, 0f);
            Vector3 side = Vector3.Dot(_lastShotNormal, WorldAxisT) >= 0f ? WorldAxisT : -WorldAxisT;
            _pendingFi0 = fi0; _pendingFi1 = fi1; _pendingFj0 = fj0; _pendingFj1 = fj1;
            _pendingV0 = v0; _pendingV1 = v1; _pendingSide = side;
            _pendingStubs = _surface != SurfaceType.Wood && _surface != SurfaceType.Plastic && _surface != SurfaceType.Metal && _thick >= 0.15f
                            && !(_jagged && (Kind == WallKind.Brick || Kind == WallKind.Render));      // brickwork has no steel in it

            _pendingArea = area;
            _pendingCentre = centre;
            _fallWaiting = true;
            _fallNo = Collapses;
            _fallFrames = 0;
            _fallMs = clock.Elapsed.TotalMilliseconds;
            return true;
        }

        /// <summary>One frame's share of what hangs: pieces are made until the time is up, and in the frame after the last one they go.</summary>
        private void DrainPendingFall()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (!_fallWaiting)
            {
                Stubs(_pendingFi0, _pendingFi1, _pendingFj0, _pendingFj1, _pendingSide);
                _pendingStubs = false;
                _supportDue = true;
                _nextSupport = Time.time + 0.12f;
                Debug.Log(System.FormattableString.Invariant($"[LR2] B329 wall stubs batch: {clock.Elapsed.TotalMilliseconds:0.0} ms"));
                return;
            }
            if (_making == null && _pendingFall.Count == 0)
            {
                if (!StandingReady()) { _fallFrames++; _fallMs += clock.Elapsed.TotalMilliseconds; return; }
                if (NetWorld.Shows && !_netGo) { _netReady = true; return; }      // the server has not let it go yet
                LetGo(clock);
                return;
            }
            PrepareFall(clock);
            _fallFrames++;
            _fallMs += clock.Elapsed.TotalMilliseconds;
        }

        private void PrepareFall(System.Diagnostics.Stopwatch clock)
        {
            do
            {
                if (_making == null)
                {
                    if (_pendingFall.Count == 0) return;
                    _makingParts = _pendingFall.Dequeue().fragments;
                    _makingAt = 0;
                    _making = NewPiece();
                    _making.go.SetActive(false);
                }
                var cells = _makingParts[_makingAt++];
                try { AddFragment(_making, cells); }
                catch (System.Exception e) { Debug.LogException(e); }      // this part goes without a chunk, or the wall would hang there for good
                _fallLeaves.AddRange(cells);
                Return(cells);
                if (_makingAt < _makingParts.Count) continue;
                if (_making.fragments > 0) _ready.Add(_making);
                else Destroy(_making.go);
                _making = null;
            }
            while (clock.Elapsed.TotalMilliseconds < PrepareBudgetMs);
        }

        /// <summary>On a slow client the pieces take a like share of its longer frames, or its wall would come down long after the server's.</summary>
        private static float PrepareBudgetMs => NetWorld.Shows ? Mathf.Clamp(Time.unscaledDeltaTime * 150f, PrepareFrameBudgetMs, 8f) : PrepareFrameBudgetMs;

        private void LetGo(System.Diagnostics.Stopwatch clock)
        {
            int fi0 = _pendingFi0, fi1 = _pendingFi1, fj0 = _pendingFj0, fj1 = _pendingFj1, fragments = 0;
            float u0 = fi0 * _cu, u1 = (fi1 + 1) * _cu, v0 = _pendingV0, v1 = _pendingV1, area = _pendingArea;
            Vector3 centre = _pendingCentre, side = _pendingSide;
            _fallWaiting = false;
            bool newDust = LR2WallDust.Enabled;
            if (newDust) SeamPlaces(fi0, fi1, fj0, fj1);      // while the falling cells are still in the wall
            if (NetWorld.Decides) NetFlush();
            foreach (int k in _fallLeaves) SetEmpty(k % _nu, k / _nu);
            int net = NetMark();
            SwitchOffCover(centre, Mathf.Max(u1 - u0, v1 - v0) * 0.5f + 1f);
            if (newDust) LR2WallDust.Seam(DustKind, side, _thick, area);
            for (int d = 0; d < 3 && !newDust; d++)
                ImpactSystem.SpawnBulletImpact(PlaneToWorld(Mathf.Lerp(u0, u1, (d + 0.5f) / 3f), Mathf.Lerp(v0, v1, Hash01(d, Collapses, _chunkSeed)), 0f), side, Vector3.down, _surface, true, null, false);
            LR2BreakSounds.Crumble(centre, area, _surface);
            LR2.Audio.LR2ScorePlayer.NoteCollapse(centre, area);
            if (NetWorld.Shows) NetCrumble(_netEdge);
            else RoughenEdge(fi0, fi1, fj0, fj1);
            NetFell(_fallLeaves, net, side, false);
            Collapses++;
            LogCollapse(centre, area, u0, v0, u1, v1);
            double tCells = clock.Elapsed.TotalMilliseconds;
            // the wall's colliders take the new shape before the pieces get their bodies, or the pieces start inside the wall
            RebuildDirty();
            DropStanding();
            double tWall = clock.Elapsed.TotalMilliseconds;
            foreach (var piece in _ready)
            {
                fragments += piece.fragments;
                piece.go.SetActive(true);
                float high = Mathf.InverseLerp(v0, v1, piece.vSum / piece.cells);
                Vector3 vel = side * Mathf.Lerp(0.15f, 0.9f, high) * Random.Range(0.7f, 1.3f) + Vector3.down * Random.Range(0.3f, 0.8f) + WorldAxisL * Random.Range(-0.35f, 0.35f);
                Vector3 spin = Vector3.Cross(Vector3.up, side) * Random.Range(0.3f, 1.5f) * Mathf.Lerp(0.6f, 1.3f, high) + Random.insideUnitSphere * 0.6f;
                Launch(piece, vel, spin, 1f);
            }
            double tAll = clock.Elapsed.TotalMilliseconds;
            // B329/B290 hitch: what each stage took, and over how many frames the pieces were made before
            LastCollapse = System.FormattableString.Invariant($"{name}: {_fallLeaves.Count} cells in {_ready.Count} pieces of {fragments} chunks, {u1 - u0:0.00} x {v1 - v0:0.00} m at {u0:0.00},{v0:0.00}, {tAll:0.0} ms (cells, dust and sound {tCells:0.0}, wall {tWall - tCells:0.0} with {_aheadUsed} parts made before, pieces {tAll - tWall:0.0}), made before in {_fallMs:0.0} ms over {_fallFrames} frames");
            Debug.Log("[LR2] B329 wall piece falls: " + LastCollapse);
            _ready.Clear();
            _fallLeaves.Clear();
            if (NetWorld.Shows) NetFallDone();
            // what the fall left without a hold (a tooth cut off, a bite under a column) is looked at next
            if (!_pendingStubs) { _supportDue = true; _nextSupport = Time.time + 0.12f; }
        }

        /// <summary>The block of 2^shift by 2^shift chunks a chunk lies in (shift 0: the chunk itself).</summary>
        private int Key(int chunk, int shift, int oa, int ob) => (((chunk % _gx) + oa) >> shift) + 4096 * (((chunk / _gx) + ob) >> shift);

        private FallingPiece NewPiece()
        {
            var go = new GameObject("B329 falling wall") { layer = LR2Layers.Debris };
            go.transform.SetPositionAndRotation(transform.position, transform.rotation);
            go.transform.localScale = transform.lossyScale;
            return new FallingPiece { go = go };
        }

        /// <summary>One fragment of a piece: the wall's own mesher over these cells only, with a box to land on. False for a crumb.</summary>
        private bool AddFragment(FallingPiece piece, List<int> cells)
        {
            if (cells.Count < 6) return false;      // crumbs go as dust
            if (_only == null || _only.Length != _solid.Length) _only = new bool[_solid.Length];
            int i0 = _nu, i1 = -1, j0 = _nv, j1 = -1;
            float uSum = 0f, vSum = 0f;
            foreach (int k in cells)
            {
                _only[k] = true;
                int i = k % _nu, j = k / _nu;
                if (i < i0) i0 = i;
                if (i > i1) i1 = i;
                if (j < j0) j0 = j;
                if (j > j1) j1 = j;
                uSum += (i + 0.5f) * _cu;
                vSum += (j + 0.5f) * _cv;
            }
            var keep = _solid;
            _solid = _only;
            Mesh mesh;
            // the wall gets its cells back also when the mesh fails, or it would go on with those of the piece
            try { mesh = BuildSegment(i0, i1 + 1, j0, j1 + 1, true); }
            finally { _solid = keep; foreach (int k in cells) _only[k] = false; }
            if (mesh.vertexCount == 0) { Destroy(mesh); return false; }
            var own = SheetPiece(cells, out Material stuff);       // B424: tin or boards
            if (own != null) { Destroy(mesh); mesh = own; }
            mesh.name = "B329 chunk of " + name;

            var go = new GameObject("B329 wall chunk") { layer = LR2Layers.Debris };
            go.transform.SetParent(piece.go.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = own != null ? new[] { stuff } : PieceMaterials;
            r.renderingLayerMask = _orig.renderingLayerMask;
            r.shadowCastingMode = ShadowCastingMode.On;
            var box = go.AddComponent<BoxCollider>();
            Vector3 a = Unit(i0 * _cu, j0 * _cv, -_thick * 0.5f), b = Unit((i1 + 1) * _cu, (j1 + 1) * _cv, _thick * 0.5f);
            box.center = (a + b) * 0.5f;
            // the cells fill about two thirds of their box: a box that size lands and stacks without holding the others up
            box.size = new Vector3(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y), Mathf.Abs(b.z - a.z)) * 0.8f;
            float area = cells.Count * _cu * _cv;
            var part = go.AddComponent<LR2WallChunk>();
            part.Setup(mesh, Mathf.Clamp(area * _thick * 160f, 2f, 120f));
            part.Dust = DustKind;
            piece.area += area;
            piece.cells += cells.Count;
            piece.uSum += uSum;
            piece.vSum += vSum;
            piece.fragments++;
            return true;
        }

        private void Launch(FallingPiece piece, Vector3 velocity, Vector3 spin, float breakAfter)
        {
            var rb = piece.go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(piece.area * _thick * 160f, 4f, 400f);
            rb.maxDepenetrationVelocity = 1.5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearVelocity = velocity;
            rb.angularVelocity = spin;
            var fall = piece.go.AddComponent<LR2FallingWall>();
            var rubble = _sheets != null && _sheets.Count > 0 ? _sheets[0].wood ? LR2SheetWalls.WoodSkin : LR2SheetWalls.TinSkin : RubbleMat;
            fall.Setup(rubble, _surface, piece.area, _thick, Mathf.Sqrt(Mathf.Max(0.01f, piece.area)));
            fall.Dust = DustKind;
            fall.By = _lastBy;
            fall.InChunks(breakAfter);
        }

        private void SwitchOffCover(Vector3 centre, float reach)
        {
            for (int c = CoverPoint.All.Count - 1; c >= 0; c--)
            {
                var cp = CoverPoint.All[c];
                if (cp != null && (cp.transform.position - centre).sqrMagnitude < reach * reach) cp.gameObject.SetActive(false);
            }
            ImpactSystem.ClearDecalsNear(centre, reach, WorldAxisT, _thick * 0.5f + 0.25f);
        }

        // ------------------------------------------------------------------------------------------------ the edge left behind

        /// <summary>Nibbles the wall around what fell: patches of one to three cells break out of the new edge.</summary>
        private void RoughenEdge(int i0, int i1, int j0, int j1)
        {
            int a0 = Mathf.Max(0, i0 - 4), a1 = Mathf.Min(_nu - 1, i1 + 4), b0 = Mathf.Max(0, j0 - 4), b1 = Mathf.Min(_nv - 1, j1 + 4);
            if (_jagged) { _dustOn = LR2WallDust.Enabled; RoughenFacets(a0, a1, b0, b1); _dustOn = false; return; }
            float s = (Collapses * 31 + (_chunkSeed & 255)) * 0.173f;
            for (int pass = 0; pass < 2; pass++)
            {
                var gone = Borrow();
                for (int j = b0; j <= b1; j++)
                    for (int i = a0; i <= a1; i++)
                    {
                        int k = j * _nu + i;
                        if (!_solid[k]) continue;
                        bool rim = (i > 0 && !_solid[k - 1]) || (i < _nu - 1 && !_solid[k + 1]) || (j > 0 && !_solid[k - _nu]) || (j < _nv - 1 && !_solid[k + _nu]);
                        if (!rim) continue;
                        // patches: where the noise is high the edge loses a cell, and a second one behind it in the next pass
                        float nz = Mathf.PerlinNoise(i * 0.31f + s, j * 0.31f + s * 0.7f);
                        if (nz > (pass == 0 ? 0.56f : 0.68f)) gone.Add(k);
                    }
                foreach (int k in gone) SetEmpty(k % _nu, k / _nu);
                Return(gone);
            }
        }

        /// <summary>Bent bars left in the edge of a masonry wall, two to four of them, sticking out into the opening.</summary>
        private void Stubs(int i0, int i1, int j0, int j1, Vector3 side)
        {
            if (!RebarReady()) return;
            // from the logged rectangle, so a replay puts the same bars in the same places
            var rnd = new System.Random(_chunkSeed ^ (i0 * 73856093) ^ (i1 * 19349663) ^ (j0 * 83492791) ^ (j1 * 7919));
            int want = rnd.Next(2, 5), made = 0;
            for (int attempt = 0; attempt < 40 && made < want; attempt++)
            {
                int j = rnd.Next(Mathf.Max(1, j0), Mathf.Min(_nv - 1, j1) + 1);
                // from the left or the right edge of the opening
                bool fromLeft = rnd.Next(2) == 0;
                int i = fromLeft ? Mathf.Max(0, i0 - 5) : Mathf.Min(_nu - 1, i1 + 5);
                int step = fromLeft ? 1 : -1, found = -1;
                for (int n = 0; n < 12; n++, i += step)
                {
                    if (i < 0 || i >= _nu) break;
                    int next = i + step;
                    if (next < 0 || next >= _nu) break;
                    if (_solid[j * _nu + i] && !_solid[j * _nu + next]) { found = i; break; }
                }
                if (found < 0) continue;
                float t = F(rnd, -0.22f, 0.22f) * _thick, d = F(rnd, 0.012f, 0.018f);
                float u = (found + 0.5f) * _cu, v = (j + 0.5f) * _cv, len = F(rnd, 0.14f, 0.38f);
                Vector3 a = PlaneToWorld(u - step * 0.07f, v, t);
                Vector3 k = PlaneToWorld(u + step * (0.05f + len * 0.45f), v + F(rnd, -0.03f, 0.03f), t);
                Vector3 e = k + (WorldAxisL * step * F(rnd, 0.3f, 1f) + Vector3.down * F(rnd, 0.2f, 0.9f) + side * F(rnd, 0.1f, 0.8f)).normalized * len * 0.6f;
                int cell = j * _nu + found;
                _stubs.Add((StubBar(a, k, d), cell));
                _stubs.Add((StubBar(k, e, d), cell));
                made++;
            }
        }

        internal static void WarmRebar() => RebarReady();

        private static bool RebarReady()
        {
            if (s_cylinder == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tmp.SetActive(false);   // never drawn, nothing hits it
                s_cylinder = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
            if (s_rebar == null)
            {
                var sh = Shader.Find("HDRP/Lit");
                if (sh == null) return false;
                s_rebar = new Material(sh) { name = "M_LR2_B324_Rebar", hideFlags = HideFlags.DontSave };
                s_rebar.SetColor("_BaseColor", new Color(0.34f, 0.18f, 0.10f));
                s_rebar.SetFloat("_Metallic", 0.3f);
                s_rebar.SetFloat("_Smoothness", 0.22f);
            }
            return true;
        }

        private GameObject StubBar(Vector3 a, Vector3 b, float d)
        {
            Vector3 dv = b - a;
            var go = new GameObject("B329 rebar") { layer = LR2Layers.Debris };
            go.transform.SetParent(transform.parent, true);
            go.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, dv.sqrMagnitude > 1e-8f ? dv.normalized : Vector3.up));
            go.transform.localScale = new Vector3(d, Mathf.Max(0.005f, dv.magnitude * 0.5f), d);
            go.AddComponent<MeshFilter>().sharedMesh = s_cylinder;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = s_rebar;
            r.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        /// <summary>A bar goes when the wall it stuck in is gone.</summary>
        private void PruneStubs()
        {
            for (int n = _stubs.Count - 1; n >= 0; n--)
            {
                var (bar, cell) = _stubs[n];
                if (bar != null && _solid[cell]) continue;
                if (bar != null) Destroy(bar);
                _stubs.RemoveAt(n);
            }
        }

        private void DestroyStubs()
        {
            DropFall();
            foreach (var (bar, _) in _stubs) if (bar != null) Destroy(bar);
            _stubs.Clear();
        }

        /// <summary>What was being made ready to fall is thrown away.</summary>
        private void DropFall()
        {
            while (_pendingFall.Count > 0)
            {
                var p = _pendingFall.Dequeue();
                for (int i = 0; i < p.fragments.Count; i++) Return(p.fragments[i]);
            }
            if (_making != null) { Destroy(_making.go); _making = null; }
            foreach (var piece in _ready) Destroy(piece.go);
            _ready.Clear();
            _fallLeaves.Clear();
            _fallWaiting = false;
            _pendingStubs = false;
        }
    }

    /// <summary>
    /// B329: one chunk of a building's wall. It rides down inside its piece and gets its own body when the piece breaks; it lies
    /// where it lands. It keeps its body, asleep: when an older chunk under it is cleared away it wakes and settles again.
    /// </summary>
    public sealed class LR2WallChunk : MonoBehaviour
    {
        private Mesh _mesh;
        private Rigidbody _body;
        private float _mass, _since;

        public void Setup(Mesh mesh, float mass) { _mesh = mesh; _mass = mass; enabled = false; }

        /// <summary>The piece broke: the chunk goes on alone.</summary>
        public void Release(Vector3 velocity, Vector3 spin)
        {
            transform.SetParent(null, true);
            _body = gameObject.AddComponent<Rigidbody>();
            _body.mass = _mass;
            _body.maxDepenetrationVelocity = 1.2f;
            _body.linearVelocity = velocity;
            _body.angularVelocity = spin;
            _since = Time.time;
            enabled = true;
        }

        /// <summary>The first hard landing raises a little dust of its own.</summary>
        private void OnCollisionEnter(Collision c)
        {
            if (_dusted || _body == null || Time.time - _since < 0.1f) return;
            float speed = c.relativeVelocity.magnitude;
            if (speed < 1.8f || Time.frameCount == s_dustFrame) return;
            _dusted = true;
            s_dustFrame = Time.frameCount;       // one a frame: a whole wall lands at once
            var b = GetComponent<Renderer>().bounds;
            LR2WallDust.Landed(Dust, b, Mathf.Clamp(b.size.x * b.size.y + b.size.y * b.size.z, 0.02f, 0.3f), speed);
        }

        internal LR2WallDust.Kind Dust;
        private bool _dusted;
        private static int s_dustFrame;

        private void Update()
        {
            if (_body == null) { enabled = false; return; }
            float age = Time.time - _since;
            if ((age > 3f && _body.IsSleeping()) || age > 25f)
            {
                // at rest: the rain learns its place; a body asleep costs nothing
                enabled = false;
                LR2RainImpacts.Invalidate(GetComponent<Renderer>().bounds);
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
