using System.Collections.Generic;
using System.Threading;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// 12-22 (user: "make the bricks even more modular. Break it like real bricks too"): brick walls and plastered brick walls of the
    /// buildings break into their bricks. The cells stay what they were: rounds, blasts, support and the match log work on them with
    /// the same numbers. What changes is how a wall is drawn once it is hit (<see cref="LR2BrickWork"/>) and what comes out of it
    /// (<see cref="LR2BrickFall"/>).
    ///
    /// Everything new follows from the rows of the match log: a row of cells, the hole or the fall logged before it, and the side the
    /// blow went to. So the pieces leave with the row in the match too, and a replay shows the same ones. The work is done on worker
    /// threads; the wall changes when it is ready, two or three frames later.
    ///
    /// Off with <c>-lr2NoBricks</c> (the look and the pieces of before). Automated runs only with <c>-lr2Bricks</c>.
    /// </summary>
    public sealed partial class CellWall
    {
        private static int s_bricks = -1;
        public static bool BricksOn
        {
            get
            {
                if (s_bricks < 0) s_bricks = LR2RunFlags.HasFlag("-lr2NoBricks") ? 0 : !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Bricks") ? 1 : 2;
                // 2: a scripted run without -lr2Bricks. Rounds and feet meet the bricks, so in a network match where walls break every
                // PC has them, a server without a player like its players
                return (s_bricks == 1 || s_bricks == 2 && NetWorld.On) && JaggedOn;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetBricks() => s_bricks = -1;

        private LR2BrickWork _work;
        /// <summary>This wall breaks into bricks.</summary>
        internal bool Bricked => _work != null;

        /// <summary>At the end of InitJagged: the brickwork, if this is a wall of bricks of a building.</summary>
        private void InitBricks()
        {
            if (!BricksOn || !_jagged || LR2SheetWalls.Over(_box) != null || Kind != WallKind.Brick && Kind != WallKind.Render || _mortarMat == null || _thick < 0.15f || _thick > 0.42f) return;
            if (!InWorldMetres(_drawMats[0]) || UnderBoundary(transform)) return;
            // the picture lies along the world's axes: a wall that stands askew keeps the facets
            Vector3 along = WorldAxisL;
            if (Mathf.Max(Mathf.Abs(along.x), Mathf.Abs(along.z)) < 0.9995f || transform.up.y < 0.9999f) return;
            _work = new LR2BrickWork(_len, _height, _thick, _nu, _nv, _lenZ, Kind == WallKind.Render, _wallSeed, _worldU0, _worldUs, _worldV0,
                                     PlaneToWorld(0f, 0f, 0f), along, WorldAxisT);
        }

        /// <summary>At the end of Init: the wall stays as it is until its first broken shape is ready.</summary>
        private void StartBricks()
        {
            _orig.enabled = true;
            _box.enabled = true;
            WallBreach.Owners[_box] = this;
            _lastRow = (bool[])_solid.Clone();
            _anyDirty = false;
            AskGround();
            if (!TelemetryMatchReplayer.IsPlaying) LR2BrickFall.Warm();
        }

        // ------------------------------------------------------------------------------------------------ the ground on both sides

        private const float GroundStep = 0.25f;
        private NativeArray<RaycastCommand> _groundAsk;
        private NativeArray<RaycastHit> _groundHit;
        private JobHandle _groundJob;
        private bool _groundAsked;
        private int _gnx, _gnw;

        private void AskGround()
        {
            _gnx = Mathf.CeilToInt((_len + 2f * LR2BrickWork.Beside) / GroundStep) + 1;
            _gnw = Mathf.CeilToInt(2f * LR2BrickWork.Away / GroundStep) + 1;
            int down = _gnx * _gnw, outward = _gnx * 4, sideways = _gnw * 2;
            _groundAsk = new NativeArray<RaycastCommand>(down + outward + sideways, Allocator.Persistent);
            _groundHit = new NativeArray<RaycastHit>(_groundAsk.Length, Allocator.Persistent);
            var query = new QueryParameters(LR2Layers.EnvironmentMask, false, QueryTriggerInteraction.Ignore, false);
            Vector3 foot = PlaneToWorld(0f, 0f, 0f), along = WorldAxisL, through = WorldAxisT;
            int n = 0;
            for (int j = 0; j < _gnw; j++)
                for (int i = 0; i < _gnx; i++)
                    _groundAsk[n++] = new RaycastCommand(foot + along * (i * GroundStep - LR2BrickWork.Beside) + through * (j * GroundStep - LR2BrickWork.Away) + Vector3.up * 1.3f, Vector3.down, query, 9f);
            // how far it is free from the wall's faces, at two heights
            for (int k = 0; k < 4; k++)
                for (int i = 0; i < _gnx; i++)
                {
                    float side = (k & 1) == 0 ? 1f : -1f, u = Mathf.Clamp(i * GroundStep - LR2BrickWork.Beside, 0.05f, _len - 0.05f);
                    _groundAsk[n++] = new RaycastCommand(foot + along * u + through * (side * (_thick * 0.5f + 0.03f)) + Vector3.up * (k < 2 ? 0.35f : 1f), through * side, query, LR2BrickWork.Away);
                }
            // and past its two ends
            for (int k = 0; k < 2; k++)
                for (int j = 0; j < _gnw; j++)
                    _groundAsk[n++] = new RaycastCommand(foot + along * (k == 0 ? 0.12f : _len - 0.12f) + through * (j * GroundStep - LR2BrickWork.Away) + Vector3.up * 0.5f, k == 0 ? -along : along, query, LR2BrickWork.Beside + 0.12f);
            _groundJob = RaycastCommand.ScheduleBatch(_groundAsk, _groundHit, 64);
            JobHandle.ScheduleBatchedJobs();
            _groundAsked = true;
        }

        /// <summary>Takes the answers; they are worked out on the worker.</summary>
        private GroundHits Ground()
        {
            if (!_groundAsked) return null;
            long from = LR2HitchLog.Begin;
            _groundJob.Complete();
            _groundAsked = false;
            var g = new GroundHits { _groundHit = _groundHit.ToArray(), _gnx = _gnx, _gnw = _gnw, _len = _len, _thick = _thick, foot = PlaneToWorld(0f, 0f, 0f).y };
            _groundAsk.Dispose();
            _groundHit.Dispose();
            LR2HitchLog.Took("bricks ground", from);
            return g;
        }

        private sealed class GroundHits
        {
        public RaycastHit[] _groundHit;
        public int _gnx, _gnw;
        public float _len, _thick, foot;

        /// <summary>The answers as heights over the wall's foot; places behind something count as blocked.</summary>
        public void Into(LR2BrickWork work)
        {
            var y = new float[_gnx * _gnw];
            int down = y.Length;
            for (int n = 0; n < down; n++) y[n] = _groundHit[n].normal.sqrMagnitude > 0.1f ? _groundHit[n].point.y - foot : LR2BrickWork.Blocked;
            for (int j = 0; j < _gnw; j++)
                for (int i = 0; i < _gnx; i++)
                {
                    float w = j * GroundStep - LR2BrickWork.Away, u = i * GroundStep - LR2BrickWork.Beside, far = Mathf.Abs(w) - _thick * 0.5f + 0.10f;
                    int side = w >= 0f ? 0 : 1;
                    bool shut = false;
                    for (int h = 0; h < 2 && !shut; h++) { var hit = _groundHit[down + (h * 2 + side) * _gnx + i]; shut = hit.normal.sqrMagnitude > 0.1f && hit.distance < far; }
                    if (u < 0f || u > _len)
                    {
                        var hit = _groundHit[down + 4 * _gnx + (u < 0f ? 0 : _gnw) + j];
                        shut |= hit.normal.sqrMagnitude > 0.1f && hit.distance - 0.12f < (u < 0f ? -u : u - _len) + 0.10f;
                    }
                    if (shut) y[j * _gnx + i] = LR2BrickWork.Blocked;
                }
            work.SetGround(y, _gnx, _gnw, GroundStep);
        }
        }

        // ------------------------------------------------------------------------------------------------ one row, on a worker thread

        /// <summary>What a row of cells comes with.</summary>
        internal struct BrickRow { public float t; public Vector3 hole; public Vector4 fall; public int side; }

        private sealed class BrickJob
        {
            public LR2BrickWork work;
            public bool[] before, after;
            public LR2BrickWork.Row row;
            public int no;
            public GroundHits ground;
            public LR2BrickWork.Piece[] pieces;      // given: this row was worked out before
            public bool seekLoose;
            public Combatant by, cause;      // whose it is when it hurts; whom the log names for what comes loose after it
            public readonly List<(float t, int cell)> loose = new List<(float, int)>();
            public LR2BrickMesher drawn;
            private int _left;
            public volatile string fault;
            public bool Done => Volatile.Read(ref _left) == 0;

            public void Start()
            {
                _left = 2;
                ThreadPool.UnsafeQueueUserWorkItem(Plan, this);
                ThreadPool.UnsafeQueueUserWorkItem(Draw, this);
            }

            public void Now() { _left = 2; Plan(this); Draw(this); }

            private static readonly WaitCallback Plan = o =>
            {
                var j = (BrickJob)o;
                try
                {
                    j.ground?.Into(j.work);
                    j.pieces ??= j.work.Plan(j.before, j.after, j.row);
                    if (j.seekLoose) j.work.Unheld(j.after, j.no, j.loose);
                }
                catch (System.Exception e) { j.fault = e.ToString(); }
                Interlocked.Decrement(ref j._left);
            };

            private static readonly WaitCallback Draw = o =>
            {
                var j = (BrickJob)o;
                try { j.work.Draw(j.drawn, j.after, j.row.after, j.row.exitFace, false); }
                catch (System.Exception e) { j.fault = e.ToString(); }
                Interlocked.Decrement(ref j._left);
            };

            public LR2BrickFall.Hands hands;
            public bool ready;
        }

        private static readonly Stack<LR2BrickMesher> s_meshers = new Stack<LR2BrickMesher>();
        private const int MesherRoom = 24000;
        internal static void WarmMeshers() { while (s_meshers.Count < 2) s_meshers.Push(new LR2BrickMesher(MesherRoom)); }
        private readonly Queue<BrickJob> _brickRows = new Queue<BrickJob>();
        private BrickJob _brickJob;
        private Mesh _brickMesh, _brickShape;
        private JobHandle _brickCook;
        private bool _brickCooking;
        private float _brickAsked;
        private bool[] _lastRow;
        private int _lastRowGone, _rowNo;
        private Vector3 _rowHole;
        private Vector4 _rowFall;
        private readonly List<(float at, int cell)> _looseCells = new List<(float, int)>();
        private Combatant _looseBy;

        /// <summary>A shape is on its way that the scene does not show yet.</summary>
        private bool BricksBusy => _brickJob != null || _brickRows.Count > 0;

        private static float Fine(float v) => Mathf.Round(v * 20f) / 20f;
        private void NoteHole(Vector3 at, float r) { var p = PlanePoint(transform, _lenZ, at); _rowHole = HoleOf(p, r); }
        internal static Vector3 HoleOf(Vector2 p, float r) => new Vector3(Fine(p.x), Fine(p.y), Fine(r));
        internal static Vector4 FallOf(float u0, float v0, float u1, float v1) => new Vector4(Fine(u0), Fine(v0), Fine(u1), Fine(v1));

        /// <summary>The cells that left since the last row go into the match log now: their bricks go with them.</summary>
        private void BrickRowOut()
        {
            if (!isActiveAndEnabled) return;
            var row = new BrickRow { hole = _rowHole, fall = _rowFall, side = BlowSide };
            _rowHole = Vector3.zero;
            _rowFall = Vector4.zero;
            // the match goes on behind a killcam: what hangs loose is looked for then too, and let go after it
            AddRow(row, null, _lastBy, _goneMixed ? null : _goneBy, CollapseOn || KillcamDirector.IsPlaying && FallsLater);
        }

        /// <summary>What <see cref="CollapseOn"/> says once a killcam that plays now is over.</summary>
        private static bool FallsLater => WallBreach.Enabled && !TelemetryMatchReplayer.IsPlaying && LR2.Net.NetGame.Instance == null && !LR2RunFlags.HasFlag("-lr2NoShotHoles")
                                          && !LR2RunFlags.HasFlag("-lr2NoCollapse") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Collapse"));

        private int BlowSide => Vector3.Dot(_through, WorldAxisT) >= 0f ? 1 : -1;

        private void AddRow(BrickRow row, LR2BrickWork.Piece[] known, Combatant by, Combatant cause, bool seekLoose)
        {
            var after = (bool[])_solid.Clone();
            _brickRows.Enqueue(new BrickJob
            {
                work = _work, before = _lastRow, after = after, no = _rowNo++, pieces = known, by = by, cause = cause, seekLoose = seekLoose,
                row = new LR2BrickWork.Row { hole = row.hole, fall = row.fall, side = row.side, exitFace = _exitFace, before = _lastRowGone, after = _emptied }
            });
            _lastRow = after;
            _lastRowGone = _emptied;
        }

        /// <summary>Once a frame for a wall of bricks: rows out, work handed over, work taken back.</summary>
        private void BricksLate()
        {
            if (_looseCells.Count > 0) DropLoose();
            if (_gone != null && _gone.Count > 0 && Time.time >= _nextCellsLog) FlushCells();
            _anyDirty = _gone != null && _gone.Count > 0 || BricksBusy;
            if (_brickJob == null)
            {
                if (_brickRows.Count == 0) return;
                long from = LR2HitchLog.Begin;
                _brickJob = _brickRows.Dequeue();
                Ready(_brickJob);
                _brickJob.Start();
                _brickAsked = Time.realtimeSinceStartup;
                LR2HitchLog.Took("bricks asked", from);
                return;
            }
            // a step a frame: the picture, the shape for rounds, the objects of the pieces while that one is cooked, and then all is shown
            if (!_brickCooking)
            {
                if (!_brickJob.Done) return;
                if (_brickMesh == null) { MakeBrickMesh(_brickJob); return; }
                MakeBrickShape(_brickJob);
                long from = LR2HitchLog.Begin;
                _brickCook = _brickShape.vertexCount > 0 ? new CookJob { mesh = _brickShape.GetEntityId(), options = _segs[0].mc.cookingOptions }.Schedule() : default;
                JobHandle.ScheduleBatchedJobs();
                _brickCooking = true;
                LR2HitchLog.Took("bricks cook asked", from);
                return;
            }
            if (!_brickJob.ready) { _brickJob.ready = LR2BrickFall.Prepare(ref _brickJob.hands, this, _work, _brickJob.pieces, Matter); return; }
            if (!_brickCook.IsCompleted) return;
            long put = LR2HitchLog.Begin;
            _brickCook.Complete();
            _brickCooking = false;
            var done = _brickJob;
            _brickJob = null;
            KeepReplayed(done);
            PutBricks();
            LR2HitchLog.Took("bricks shown", put);
            if (done.pieces != null && done.pieces.Length > 0) LR2BrickFall.Let(this, _work, done.pieces, Time.time, done.by, Matter, done.hands);
            if (done.loose.Count > 0)
            {
                _looseBy = done.cause;
                foreach (var l in done.loose) _looseCells.Add((Time.time + l.t, l.cell));
            }
            _anyDirty = _gone != null && _gone.Count > 0 || BricksBusy;
        }

        private void Ready(BrickJob j)
        {
            j.ground = Ground();
            j.drawn = s_meshers.Count > 0 ? s_meshers.Pop() : new LR2BrickMesher(MesherRoom);
        }

        private void MakeBrickMesh(BrickJob j)
        {
            if (j.fault != null) Debug.LogWarning("[LR2] bricks of " + name + ": " + j.fault);
            long from = LR2HitchLog.Begin;
            var d = j.drawn;
            var m = new Mesh { name = "LR2 bricks of " + name };
            if (d.v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(d.v);
            m.SetNormals(d.n);
            m.SetUVs(0, d.uv);
            m.SetTangents(d.tan);
            m.subMeshCount = _liningMat != null ? 5 : 4;
            if (_liningMat != null) SplitLining(d, m);
            for (int s = 0; s < 4; s++) m.SetTriangles(d.t[s], s, false);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1.02f);
            _brickMesh = m;
            LR2HitchLog.Took("bricks mesh", from);
        }

        /// <summary>B426: the untouched part of the room side keeps its plaster; the bricks at the break stand bare. Large flat faces are the
        /// untouched part, everything near a break is drawn brick by brick.</summary>
        private void SplitLining(LR2BrickMesher d, Mesh m)
        {
            _tIn.Clear();
            var t = d.t[0];
            float side = _liningFace == 0 ? 1f : -1f;
            int keep = 0;
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 n = d.n[t[i]], a = d.v[t[i]], b = d.v[t[i + 1]] - a, c = d.v[t[i + 2]] - a;
                bool face = (_lenZ ? n.x : n.z) * side > 0.95f;
                if (face)
                {
                    float lb = _lenZ ? b.z * _len : b.x * _len, lc = _lenZ ? c.z * _len : c.x * _len;
                    face = Mathf.Abs(lb * c.y * _height - lc * b.y * _height) > 0.06f;
                }
                if (face) { _tIn.Add(t[i]); _tIn.Add(t[i + 1]); _tIn.Add(t[i + 2]); continue; }
                t[keep] = t[i]; t[keep + 1] = t[i + 1]; t[keep + 2] = t[i + 2];
                keep += 3;
            }
            t.RemoveRange(keep, t.Count - keep);
            m.SetTriangles(_tIn, 4, false);
        }

        /// <summary>Rounds and feet meet flat boxes without chamfers and joints.</summary>
        private void MakeBrickShape(BrickJob j)
        {
            long from = LR2HitchLog.Begin;
            var d = j.drawn;
            j.drawn = null;
            var c = new Mesh { name = "LR2 bricks of " + name + " (solid)" };
            if (d.cv.Count > 65000) c.indexFormat = IndexFormat.UInt32;
            c.SetVertices(d.cv);
            c.SetTriangles(d.ct, 0);
            _brickShape = c;
            if (s_meshers.Count < 4) s_meshers.Push(d);
            LR2HitchLog.Took("bricks shape", from);
        }

        private void PutBricks()
        {
            var seg = _segs[0];
            Mesh old = seg.mf.sharedMesh, oldShape = seg.mc.sharedMesh;
            bool any = _brickMesh.vertexCount > 0;
            seg.mf.sharedMesh = _brickMesh;
            seg.mc.sharedMesh = null;
            seg.mc.sharedMesh = _brickShape.vertexCount > 0 ? _brickShape : null;
            seg.mr.enabled = any;
            if (old != null) Destroy(old);
            if (oldShape != null) Destroy(oldShape);
            if (_brickShape.vertexCount == 0) Destroy(_brickShape);
            _brickMesh = _brickShape = null;
            SayRedrawn();
            if (!_box.enabled) return;
            // the first broken shape takes the place of the wall as built
            _orig.enabled = false;
            _box.enabled = false;
            WallBreach.Owners.Remove(_box);
        }

        /// <summary>What the loose pieces look like: the wall's bricks, its coat, and how the wall is lit.</summary>
        private LR2BrickFall.Look Matter
        {
            get
            {
                var from = DrawnMaterials;
                bool coat = _work.coat;
                return new LR2BrickFall.Look
                {
                    brickOf = coat && from.Length > 2 ? from[2] : from[0], coatOf = from[0], layers = _orig.renderingLayerMask, dust = DustKind, surface = _surface
                };
            }
        }

        private void DropBricks()
        {
            if (_work == null) return;
            WallBreach.Owners.Remove(_box);
            if (_groundAsked) { _groundJob.Complete(); _groundAsk.Dispose(); _groundHit.Dispose(); _groundAsked = false; }
            if (_brickCooking) _brickCook.Complete();
            if (_brickMesh != null) Destroy(_brickMesh);
            if (_brickShape != null) Destroy(_brickShape);
            _brickRows.Clear();
            LR2BrickFall.PutAway(_brickJob?.hands);
            _brickJob = null;
            if (_segs != null && _segs[0].mc != null && _segs[0].mc.sharedMesh != null) Destroy(_segs[0].mc.sharedMesh);
        }

        // ------------------------------------------------------------------------------------------------ what comes loose afterwards

        /// <summary>Bricks that nothing carries drop out a little later; not while a part of the wall is about to fall.</summary>
        private void DropLoose()
        {
            if (_fallWaiting) return;
            if (!CollapseOn) { if (!KillcamDirector.IsPlaying) _looseCells.Clear(); return; }
            bool any = false;
            var was = _cause;
            _cause = _looseBy;
            _dustOn = LR2WallDust.Enabled;
            for (int n = _looseCells.Count - 1; n >= 0; n--)
            {
                if (_looseCells[n].at > Time.time) continue;
                int k = _looseCells[n].cell;
                _looseCells.RemoveAt(n);
                if (!_solid[k]) continue;
                SetEmpty(k % _nu, k / _nu);
                any = true;
            }
            _dustOn = false;
            _cause = was;
            if (any) _supportDue = true;
        }

        /// <summary>A part of the wall comes down: its cells leave at once, and the row that follows breaks it into its bricks.</summary>
        private void FallInBricks(List<int> cells)
        {
            int i0 = _nu, i1 = -1, j0 = _nv, j1 = -1;
            foreach (int k in cells)
            {
                int i = k % _nu, j = k / _nu;
                i0 = Mathf.Min(i0, i); i1 = Mathf.Max(i1, i);
                j0 = Mathf.Min(j0, j); j1 = Mathf.Max(j1, j);
            }
            float u0 = i0 * _cu, u1 = (i1 + 1) * _cu, v0 = j0 * _cv, v1 = (j1 + 1) * _cv, area = cells.Count * _cu * _cv;
            Vector3 centre = PlaneToWorld((u0 + u1) * 0.5f, (v0 + v1) * 0.5f, 0f);
            // it tips to the side the fire came from
            Vector3 side = -_through;
            SeamOf(cells, side, area);
            if (NetWorld.Decides) NetFlush();
            foreach (int k in cells) SetEmpty(k % _nu, k / _nu);
            int net = NetMark();
            SwitchOffCover(centre, Mathf.Max(u1 - u0, v1 - v0) * 0.5f + 1f);
            LR2BreakSounds.Crumble(centre, area, _surface);
            LR2.Audio.LR2ScorePlayer.NoteCollapse(centre, area);
            _fallNo = Collapses;
            // on a client the server names what the new edge loses (NetCrumble)
            if (!NetWorld.Shows) RoughenEdge(i0, i1, j0, j1);
            NetFell(cells, net, side, true);
            Collapses++;
            LogCollapse(centre, area, u0, v0, u1, v1);
            LastCollapse = System.FormattableString.Invariant($"{name}: {cells.Count} cells in bricks, {u1 - u0:0.00} x {v1 - v0:0.00} m at {u0:0.00},{v0:0.00}");
            Debug.Log("[LR2] B329 wall piece falls: " + LastCollapse);
            // what the fall left without a hold is looked at next
            _supportDue = true;
            _nextSupport = Time.time + 0.12f;
        }

        /// <summary>Dust along the line where these cells leave the wall that stays.</summary>
        private void SeamOf(List<int> cells, Vector3 side, float area)
        {
            if (!LR2WallDust.Enabled) return;
            var places = LR2WallDust.Places;
            places.Clear();
            var gone = new HashSet<int>(cells);
            bool Stands(int i, int j) => S(i, j) && !gone.Contains(j * _nu + i);
            foreach (int k in cells)
            {
                int i = k % _nu, j = k / _nu;
                if (Stands(i - 1, j) || Stands(i + 1, j) || Stands(i, j - 1) || Stands(i, j + 1) || (i * 7 + j * 13) % 41 == 0) places.Add(PlaneToWorld((i + 0.5f) * _cu, (j + 0.5f) * _cv, 0f));
            }
            LR2WallDust.Seam(DustKind, side, _thick, area);
        }

        // ------------------------------------------------------------------------------------------------ replay

        private List<BrickRow> _replayRows;
        private readonly List<LR2BrickWork.Piece[]> _replayPieces = new List<LR2BrickWork.Piece[]>();
        private int _replayAt;

        /// <summary>What the log says about each row of cells of this wall (side 0: not known, as the row before).</summary>
        internal void ReplayBricks(List<BrickRow> rows)
        {
            if (_work == null) return;
            // logs from before 12-23 do not say it: the face the blow came out of
            int side = _exitFace == 0 ? 1 : -1;
            for (int n = 0; n < rows.Count; n++) { var r = rows[n]; if (r.side == 0) r.side = side; else side = r.side; rows[n] = r; }
            _replayRows = rows;
        }

        /// <summary>The wall and what lies before it as at this time: the rows are worked out one after the other, each once.</summary>
        private void ShowBricks(List<int[]> gone, int rows, float t)
        {
            StopBricks();
            LR2BrickFall.Clear(this);
            _gone?.Clear();
            _dustCells.Clear();
            var cells = (bool[])_wholeSolid.Clone();
            int empty = _wholeEmptied;
            for (int r = 0; r < rows && r < gone.Count; r++)
            {
                var before = (bool[])cells.Clone();
                int was = empty;
                foreach (int k in gone[r]) if (k >= 0 && k < cells.Length && cells[k]) { cells[k] = false; empty++; }
                var row = _replayRows != null && r < _replayRows.Count ? _replayRows[r] : new BrickRow { side = 1 };
                if (r >= _replayPieces.Count)
                {
                    var ground = Ground();
                    ground?.Into(_work);
                    _replayPieces.Add(_work.Plan(before, cells, new LR2BrickWork.Row { hole = row.hole, fall = row.fall, side = row.side, exitFace = _exitFace, before = was, after = empty }));
                }
                LR2BrickFall.Let(this, _work, _replayPieces[r], Time.time - Mathf.Max(0f, t - row.t), null, Matter);
            }
            System.Array.Copy(cells, _solid, cells.Length);
            _emptied = empty;
            _replayAt = rows;
            LR2BrickFall.Settle(this);
            DrawBricksNow(cells, empty == _wholeEmptied);
        }

        /// <summary>The wall as these cells leave it, drawn and solid at once, without pieces.</summary>
        private void DrawBricksNow(bool[] cells, bool whole)
        {
            int empty = _emptied;
            _lastRow = cells;
            _lastRowGone = empty;
            if (whole)
            {
                // whole again
                _orig.enabled = true;
                _box.enabled = true;
                WallBreach.Owners[_box] = this;
                _segs[0].mr.enabled = false;
                var shape = _segs[0].mc.sharedMesh;
                _segs[0].mc.sharedMesh = null;
                if (shape != null) Destroy(shape);
                SayRedrawn(true);
                return;
            }
            var j = new BrickJob { work = _work, before = cells, after = cells, pieces = System.Array.Empty<LR2BrickWork.Piece>(), row = new LR2BrickWork.Row { exitFace = _exitFace, before = empty, after = empty } };
            Ready(j);
            j.Now();
            MakeBrickMesh(j);
            MakeBrickShape(j);
            PutBricks();
            SayRedrawn(true);
        }

        /// <summary>A client gets the wall as the server has it. The row of the match log that may follow finds nothing new, so no
        /// brick flies for what broke before this PC came.</summary>
        private void NetShowBricks()
        {
            StopBricks();
            _looseCells.Clear();
            _dustCells.Clear();
            DrawBricksNow((bool[])_solid.Clone(), _emptied == 0);
        }

        /// <summary>The row <paramref name="cells"/> of the log happens now.</summary>
        private void BreakBricks(int[] cells, bool blast)
        {
            int r = _replayAt++;
            var row = _replayRows != null && r < _replayRows.Count ? _replayRows[r] : new BrickRow { side = 1 };
            _through = WorldAxisT * row.side;
            var now = Borrow();
            foreach (int k in cells) if (k >= 0 && k < _solid.Length && _solid[k]) now.Add(k);
            bool falls = row.fall.z > row.fall.x;
            if (falls) SeamOf(now, -_through, now.Count * _cu * _cv);
            _dustOn = !falls && LR2WallDust.Enabled;
            if (blast) _dustPower = 1.7f;
            foreach (int k in now) SetEmpty(k % _nu, k / _nu);
            _dustOn = false;
            _gone?.Clear();
            if (!falls && !blast && now.Count >= 24) LR2BreakSounds.ChunkOff(PlaneToWorld((now[0] % _nu + 0.5f) * _cu, (now[0] / _nu + 0.5f) * _cv, 0f), _surface);
            Return(now);
            AddRow(row, r < _replayPieces.Count ? _replayPieces[r] : null, null, null, false);
            _replayWait.Enqueue(r);
        }

        private readonly Queue<int> _replayWait = new Queue<int>();

        /// <summary>Keeps the pieces of a row that was worked out while the replay ran, for a later jump.</summary>
        private void KeepReplayed(BrickJob done)
        {
            if (_replayWait.Count == 0) return;
            int r = _replayWait.Dequeue();
            if (r == _replayPieces.Count && done.pieces != null) _replayPieces.Add(done.pieces);
        }

        private void StopBricks()
        {
            if (_brickCooking) { _brickCook.Complete(); _brickCooking = false; }
            if (_brickMesh != null) { Destroy(_brickMesh); _brickMesh = null; }
            if (_brickShape != null) { Destroy(_brickShape); _brickShape = null; }
            // rows on their way are finished here, so that the ground is as the rows after them expect it
            while (_brickJob != null || _brickRows.Count > 0)
            {
                if (_brickJob == null) { _brickJob = _brickRows.Dequeue(); Ready(_brickJob); _brickJob.Now(); }
                while (!_brickJob.Done) Thread.Sleep(0);
                if (_brickJob.drawn != null && s_meshers.Count < 4) s_meshers.Push(_brickJob.drawn);
                LR2BrickFall.PutAway(_brickJob.hands);
                KeepReplayed(_brickJob);
                _brickJob = null;
            }
            _replayWait.Clear();
        }
    }
}
