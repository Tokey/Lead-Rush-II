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
    /// B329 (user 12-18 16:11: "The buildings shoudl cave, collapse and whatnot. With enough bullets in the right places. Like firstly
    /// it will create holes, then start collapsing. Just like real life"): walls of the buildings (not the outer walls) get holes that
    /// keep growing under fire, holes that join, and then the part of the wall that nothing holds any more comes down.
    ///
    /// What holds a piece of wall: a cell (5 cm) stands if the cells under it reach down to the foot of the wall and something is under
    /// that foot (the ground, a floor, the wall piece below a lintel). Cells over a hole hang from the wall beside it; they stay while
    /// they are close enough to a standing column (a lintel spans so far, then it breaks: Wood 0.8 m, sheet metal 1.2 m, masonry 0.9 m
    /// on each side). A group of hanging cells with one cell too far out, or with nothing beside it at all, falls as one piece: the
    /// piece is built from its own cells (the same ragged outline as the hole), drops and tips, and breaks into rubble where it lands.
    ///
    /// The rule follows the alternate-path idea of progressive-collapse design (a member over a lost support spans to the next one or
    /// fails; UFC 4-023-03) and the support graph and island removal of NVIDIA Blast; no code of either. In a network match the
    /// server works it out for everybody; off with <c>-lr2NoCollapse</c>; automated runs only with <c>-lr2Collapse</c> (and <c>-lr2Breach</c>).
    /// </summary>
    public sealed partial class CellWall
    {
        public static bool CollapseOn => WallBreach.ShotHolesOn && !LR2RunFlags.HasFlag("-lr2NoCollapse")
                                         && (NetWorld.Decides || !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Collapse"));
        public static int Collapses { get; private set; }
        public static string LastCollapse { get; private set; } = "";

        /// <summary>A wall of a building: holes grow without the small cap and may join, and what they leave hanging can fall.</summary>
        public bool Building { get; private set; }
        public float BiggestHole { get; private set; }
        private bool[] _footHeld;
        private bool _supportDue;
        private float _nextSupport;
        private Vector3 _lastShotNormal = Vector3.up;
        /// <summary>For the match log: who blew the hole that the next fall comes from (null: rounds, or not known), and who
        /// is behind the pieces still waiting to fall.</summary>
        private Combatant _supportBy, _fallBy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCollapse() { Collapses = 0; LastCollapse = ""; }

        /// <summary>Called at the end of Init: is this a building's wall, and where does its foot stand on something.</summary>
        private void InitCollapse()
        {
            Building = !UnderBoundary(transform);
            if (!Building) return;
            if (NetWorld.Shows) { LR2BreakSounds.WarmCrumble(); return; }      // what holds is the server's business
            _footHeld = new bool[_nu];
            int held = 0;
            Quaternion rot = transform.rotation;
            // from 25 cm below the foot to 15 cm into it (the wall's own box is off by now): a foot sunk into the ground or standing
            // a little above it counts
            Vector3 half = (_lenZ ? new Vector3(_thick * 0.4f, 0.2f, _cu * 0.4f) : new Vector3(_cu * 0.4f, 0.2f, _thick * 0.4f));
            for (int i = 0; i < _nu; i++)
            {
                Vector3 c = PlaneToWorld((i + 0.5f) * _cu, -0.05f, 0f);
                if (Physics.CheckBox(c, half, rot, LR2Layers.EnvironmentMask | (1 << LR2Layers.Water), QueryTriggerInteraction.Ignore)) { _footHeld[i] = true; held++; }
            }
            // a wall whose foot touches nothing that the test can see (floating on purpose, or a gap): it stands as built
            if (held == 0) { for (int i = 0; i < _nu; i++) _footHeld[i] = true; return; }
            // a gap under the foot that the wall spans as built (a ditch, a step, a door below a lintel) holds too: only holes that
            // the fire makes can bring the wall down
            int limit = Mathf.CeilToInt(SpanLimit / _cu);
            for (int a = 0; a < _nu;)
            {
                if (_footHeld[a]) { a++; continue; }
                int b = a;
                while (b < _nu && !_footHeld[b]) b++;
                bool edge = a == 0 || b == _nu;
                if (b - a > (edge ? limit : 2 * limit)) for (int i = a; i < b; i++) _footHeld[i] = true;
                a = b;
            }
            if (CollapseOn) LR2BreakSounds.WarmCrumble();
        }

        /// <summary>An outer wall of the map (under Structures/Boundary): it keeps its small shot holes and never falls.</summary>
        public static bool IsOuterWall(Transform t) => UnderBoundary(t);

        private static bool UnderBoundary(Transform t)
        {
            for (var p = t; p != null; p = p.parent) if (p.name == "Boundary") return true;
            return false;
        }

        /// <summary>How fast a hole in a building's wall widens with each hit at its edge (metres of radius).</summary>
        private float Grow(float r)
        {
            float k = _surface == SurfaceType.Wood || _surface == SurfaceType.Plastic ? 1.6f
                    : _surface == SurfaceType.Metal ? 0.75f
                    : Mathf.Clamp(0.3f / Mathf.Max(0.05f, _thick), 0.6f, 1.4f);
            return (r < 0.2f ? 0.018f : Mathf.Min(0.03f, 0.0075f / r)) * k;
        }

        /// <summary>One side of the span a lintel of this material carries over a hole before it breaks.</summary>
        private float SpanLimit => _surface == SurfaceType.Wood ? 0.8f : _surface == SurfaceType.Metal ? 1.2f : 0.9f;

        // The time limits of this work hold for a frame, not for each wall: two walls hit by one blast take turns.
        private static int s_workFrame = -1;

        private void CollapseLate()
        {
            LookAtLintels();
            // the flags last: this runs for every building wall in every frame
            if (HasPendingFall || _chunk == null && (_map != null || _earlyHits.Count > 0 || _supportDue) && ChunksOn)
            {
                if (s_workFrame == Time.frameCount) return;
                s_workFrame = Time.frameCount;
            }
            if (HasPendingFall) { _cause = _fallBy; DrainPendingFall(); return; }
            if (MapChunks()) return;
            if (!_supportDue || Time.time < _nextSupport || !CollapseOn) return;
            _supportDue = false;
            _nextSupport = Time.time + 0.15f;
            _cause = _supportBy;
            CheckSupport();
        }

        private readonly List<int> _fallCells = new List<int>();
        private int[] _dist, _mark;
        private bool[] _held;
        private readonly Stack<int> _stack = new Stack<int>();

        /// <summary>Finds the hanging groups of cells that nothing holds and lets them fall.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void CheckSupport()
        {
            if (_footHeld == null) return;
            if (_sheets != null) LooseBoards();
            int n = _nu * _nv;
            if (_held == null || _held.Length != n) { _held = new bool[n]; _dist = new int[n]; _mark = new int[n]; }
            // standing cells: solid all the way down to a foot that rests on something
            for (int i = 0; i < _nu; i++)
            {
                bool up = _footHeld[i];
                for (int j = 0; j < _nv; j++)
                {
                    int k = j * _nu + i;
                    up &= _solid[k];
                    _held[k] = up;
                }
            }
            // how far (in cells, through solid wall) each cell is from the nearest standing cell; a cell left hanging under another
            // at a ragged edge gets that cell's distance and one more
            if (_queue == null || _queue.Length != n) _queue = new int[n];
            int qh = 0, qt = 0;
            for (int k = 0; k < n; k++)
            {
                if (_held[k]) { _dist[k] = 0; _queue[qt++] = k; }
                else _dist[k] = Far;
            }
            // a lintel hangs from the walls at its ends; its own end cells may fall with the rest
            if (_ends != null)
                for (int j = 0; j < _nv; j++)
                {
                    if (_ends[0]) Relax(j * _nu, 1, ref qt);
                    if (_ends[1]) Relax(j * _nu + _nu - 1, 1, ref qt);
                }
            while (qh < qt)
            {
                int k = _queue[qh++], i = k % _nu, d1 = _dist[k] + 1;
                if (i > 0) Relax(k - 1, d1, ref qt);
                if (i < _nu - 1) Relax(k + 1, d1, ref qt);
                if (k >= _nu) Relax(k - _nu, d1, ref qt);
                if (k + _nu < n) Relax(k + _nu, d1, ref qt);
            }
            // the hanging groups: solid cells that do not stand, joined side by side and up and down
            System.Array.Clear(_mark, 0, n);
            int limit = Mathf.CeilToInt(SpanLimit / _cu);
            int fell = 0;
            for (int s = 0; s < n; s++)
            {
                if (!_solid[s] || _held[s] || _mark[s] != 0) continue;
                _fallCells.Clear();
                int worst = 0;
                _stack.Push(s);
                _mark[s] = 1;
                while (_stack.Count > 0)
                {
                    int k = _stack.Pop();
                    _fallCells.Add(k);
                    if (_dist[k] > worst) worst = _dist[k];
                    int i = k % _nu, j = k / _nu;
                    if (i > 0) Visit(k - 1);
                    if (i < _nu - 1) Visit(k + 1);
                    if (j > 0) Visit(k - _nu);
                    if (j < _nv - 1) Visit(k + _nu);
                }
                if (worst <= limit) continue;
                // a few loose cells at a hole's edge crumble to dust; a real piece falls
                if (_fallCells.Count < 24)
                {
                    _dustOn = LR2WallDust.Enabled;
                    foreach (int k in _fallCells) SetEmpty(k % _nu, k / _nu);
                    _dustOn = false;
                    continue;
                }
                if (!(ChunksOn && FallInChunks(_fallCells))) Fall(_fallCells);
                fell++;
                // the fall changed the wall under the other groups found in this pass: they are found again in the next one
                break;
            }
            if (fell > 0 && !_fallWaiting)
            {
                float rebuilt = Time.realtimeSinceStartup;
                int dirty = 0;
                foreach (var seg in _segs) if (seg.dirty) dirty++;
                RebuildDirty();
                Debug.Log(System.FormattableString.Invariant($"[LR2] B329 wall rebuilt after the fall: {dirty} of {_segs.Length} parts, {(Time.realtimeSinceStartup - rebuilt) * 1000f:0.0} ms"));
                // what the fall left without a hold (a tooth cut off, a bite under a column) is looked at next
                if (!HasPendingFall) { _supportDue = true; _nextSupport = Time.time + 0.12f; }
            }
        }

        private const int Far = 1 << 20;
        private int[] _queue;

        private void Relax(int q, int d, ref int qt)
        {
            if (_solid[q] && !_held[q] && _dist[q] >= Far) { _dist[q] = d; _queue[qt++] = q; }
        }

        private void Visit(int k)
        {
            if (_mark[k] != 0 || !_solid[k] || _held[k]) return;
            _mark[k] = 1;
            _stack.Push(k);
        }

        /// <summary>The group of cells leaves the wall as one piece that drops, tips and breaks where it lands.</summary>
        private void Fall(List<int> cells)
        {
            if (Bricked) { FallInBricks(cells); return; }
            int i0 = _nu, i1 = -1, j0 = _nv, j1 = -1;
            foreach (int k in cells)
            {
                int i = k % _nu, j = k / _nu;
                if (i < i0) i0 = i;
                if (i > i1) i1 = i;
                if (j < j0) j0 = j;
                if (j > j1) j1 = j;
            }
            // the piece's mesh: the wall's own mesher over a grid that holds only these cells
            if (_only == null || _only.Length != _solid.Length) _only = new bool[_solid.Length];
            var keep = _solid;
            foreach (int k in cells) _only[k] = true;
            _solid = _only;
            Mesh mesh;
            try { mesh = BuildSegment(i0, i1 + 1, j0, j1 + 1, true); }
            finally { _solid = keep; foreach (int k in cells) _only[k] = false; }
            if (NetWorld.Decides) NetFlush();
            foreach (int k in cells) SetEmpty(k % _nu, k / _nu);
            if (mesh.vertexCount == 0) { Destroy(mesh); return; }
            var own = SheetPiece(cells, out Material stuff);       // B424: tin or boards
            if (own != null) { Destroy(mesh); mesh = own; }
            mesh.name = "B329 fallen piece of " + name;

            float u0 = i0 * _cu, u1 = (i1 + 1) * _cu, v0 = j0 * _cv, v1 = (j1 + 1) * _cv;
            float area = cells.Count * _cu * _cv;
            Vector3 centre = PlaneToWorld((u0 + u1) * 0.5f, (v0 + v1) * 0.5f, 0f);
            var go = new GameObject("B329 falling wall") { layer = LR2Layers.Debris };
            go.transform.SetPositionAndRotation(transform.position, transform.rotation);
            go.transform.localScale = transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = own != null ? new[] { stuff } : PieceMaterials;
            r.renderingLayerMask = _orig.renderingLayerMask;
            r.shadowCastingMode = ShadowCastingMode.On;
            var box = go.AddComponent<BoxCollider>();
            Vector3 a = Unit(u0, v0, -_thick * 0.5f), b = Unit(u1, v1, _thick * 0.5f);
            box.center = (a + b) * 0.5f;
            box.size = new Vector3(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y), Mathf.Abs(b.z - a.z)) * 0.9f;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(area * _thick * 160f, 20f, 400f);
            rb.maxDepenetrationVelocity = 1.5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            // it slumps and tips to the side the fire came from
            Vector3 side = Vector3.Dot(_lastShotNormal, WorldAxisT) >= 0f ? WorldAxisT : -WorldAxisT;
            rb.linearVelocity = side * 0.4f + Vector3.down * 0.5f;
            rb.angularVelocity = Vector3.Cross(Vector3.up, side) * Random.Range(0.6f, 1.2f);
            var fall = go.AddComponent<LR2FallingWall>();
            fall.Setup(own != null ? stuff : RubbleMat, _surface, area, _thick, Mathf.Max(u1 - u0, v1 - v0));
            fall.Dust = DustKind;
            fall.By = _lastBy;

            // what the wall gave no longer hides anyone, and its marks go with it
            float reach = Mathf.Max(u1 - u0, v1 - v0) * 0.5f + 1f;
            for (int c = CoverPoint.All.Count - 1; c >= 0; c--)
            {
                var cp = CoverPoint.All[c];
                if (cp != null && (cp.transform.position - centre).sqrMagnitude < reach * reach) cp.gameObject.SetActive(false);
            }
            ImpactSystem.ClearDecalsNear(centre, reach, WorldAxisT, _thick * 0.5f + 0.25f);
            // dust along the break
            if (LR2WallDust.Enabled)
            {
                LR2WallDust.Places.Clear();
                foreach (int k in cells) if (LR2WallDust.Places.Count < 200) LR2WallDust.Places.Add(PlaneToWorld((k % _nu + 0.5f) * _cu, (k / _nu + 0.5f) * _cv, 0f));
                LR2WallDust.Seam(DustKind, side, _thick, area);
            }
            else for (int d = 0; d < 4; d++)
                ImpactSystem.SpawnBulletImpact(PlaneToWorld(Mathf.Lerp(u0, u1, (d + 0.5f) / 4f), v1, 0f), Vector3.up, Vector3.down, _surface, true, null, false);
            LR2BreakSounds.Crumble(centre, area, _surface);
            NetFell(cells, NetMark(), side, true);
            Collapses++;
            LogCollapse(centre, area, u0, v0, u1, v1);
            LastCollapse = System.FormattableString.Invariant($"{name}: {cells.Count} cells, {u1 - u0:0.00} x {v1 - v0:0.00} m at {u0:0.00},{v0:0.00}, mass {rb.mass:0}");
            Debug.Log("[LR2] B329 wall piece falls: " + LastCollapse);
        }

        /// <summary>A WALL_COLLAPSE row: the rectangle on the wall in metres (u along its length, v up from its foot).</summary>
        private void LogCollapse(Vector3 centre, float area, float u0, float v0, float u1, float v1)
        {
            if (Bricked) _rowFall = FallOf(u0, v0, u1, v1);
            if (!GameEvents.WorldLogWanted) return;
            NetWorld.Row(new WorldLogEvent
            {
                type = "WALL_COLLAPSE", actor = _cause, position = centre, size = area, item = LogPath,
                extra = System.FormattableString.Invariant($"u0={u0:0.###};v0={v0:0.###};u1={u1:0.###};v1={v1:0.###}")
            });
        }

        /// <summary>Radius of the hole of a blast right at the wall, and how far a blast still opens one, m (until 12-22 0.75 and 2.5; user: "make the grenade damage walls a bit more").</summary>
        internal const float BlastHole = 1.05f, BlastReach = 3.4f;

        /// <summary>A grenade or a burning drum went off near this building wall: a hole where the blast meets it.</summary>
        internal void OnBlast(Vector3 at, float power, Combatant by = null)
        {
            if (!Building) return;
            Vector2 p = PlanePoint(transform, _lenZ, at);
            p.x = Mathf.Clamp(p.x, 0f, _len);
            p.y = Mathf.Clamp(p.y, 0f, _height);
            Vector3 onWall = PlaneToWorld(p.x, p.y, 0f);
            float d = Mathf.Max(0f, Vector3.Distance(at, onWall) - _thick * 0.5f);   // past the end or above the top counts as far
            float r = Mathf.Lerp(BlastHole, 0.25f, Mathf.Clamp01(d / BlastReach)) * power * (_surface == SurfaceType.Wood ? 1.3f : _surface == SurfaceType.Metal ? 0.8f : 1f) * Mathf.Clamp(0.3f / _thick, 0.6f, 1.3f);
            if (r < 0.12f) return;
            var hole = new Hole { c = p, r = r, seed = WallBreach.StableHash(name) ^ (_holes.Count * 7919 + 31) };
            _holes.Add(hole);
            _cause = _supportBy = _lastBy = by;
            _lastShotNormal = (at - onWall).sqrMagnitude > 1e-4f ? (at - onWall).normalized : WorldAxisT;
            SetThrough(-_lastShotNormal);
            _dustOn = LR2WallDust.Enabled;
            _dustPower = 1.7f;
            if (_jagged) CarveFacets(hole.c, hole.r, hole.seed, hole.c, 99f);
            else Carve(hole.c, hole.r, hole.seed, hole.c, hole.r + 0.05f);
            _dustOn = false;
            if (r > BiggestHole) BiggestHole = r;
            WallBreach.HolesOpened++;
            Opened(onWall, r, onWall, _lastShotNormal, -_lastShotNormal, true);
            LogHole(onWall, r, "src=blast");
            NetHoleAt(p, r, NetHoleKind.Blast);
            _supportDue = true;
        }
    }

    /// <summary>B329: a piece of a building's wall on its way down; it breaks into rubble where it lands.</summary>
    public sealed class LR2FallingWall : MonoBehaviour
    {
        private const int MaxRubble = 260;
        private static readonly Queue<GameObject> s_rubble = new Queue<GameObject>();
        private Material _mat;
        private SurfaceType _surface;
        private float _area, _thick, _size, _born;
        private bool _broken, _counted, _chunks;
        private float _breakAfter = 1f;

        public static int Live { get; private set; }
        /// <summary>The most blocks of rubble it breaks into.</summary>
        internal int MaxBits = 18;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_rubble.Clear(); Live = 0; }

        public void Setup(Material mat, SurfaceType surface, float area, float thick, float size)
        {
            _mat = mat; _surface = surface; _area = area; _thick = thick; _size = size;
            _born = Time.time;
            Live++;
            _counted = true;
        }

        /// <summary>The piece is made of chunks (children with <see cref="LR2WallChunk"/>): it breaks into them, not into blocks.</summary>
        public void InChunks(float breakAfter) { _chunks = true; _breakAfter = breakAfter; }

        private void OnCollisionEnter(Collision c)
        {
            if (_broken || Time.time - _born < 0.12f) return;
            // pieces that left together rub on each other in the first moments: only what they hit hard breaks them then
            bool sibling = _chunks && c.collider.GetComponentInParent<LR2FallingWall>() != null;
            if (c.relativeVelocity.magnitude > (sibling ? 3.5f : 1.6f) || Time.time - _born > 0.6f * _breakAfter) Break();
        }

        /// <summary>What the wall was made of, for the dust it loses.</summary>
        internal LR2WallDust.Kind Dust;
        /// <summary>Who brought it down (null: rounds, or not known).</summary>
        internal Combatant By;
        private float _nextTrail;
        private Renderer _drawn;

        private void Update()
        {
            if (!_broken && Time.time - _born > 2.5f * _breakAfter) { Break(); return; }
            if (!_broken && LR2BrickFall.DebrisHurts) Crush();
            if (_broken || Time.time < _nextTrail) return;
            _nextTrail = Time.time + 0.07f;
            if (_drawn == null) _drawn = GetComponentInChildren<Renderer>();
            var body = GetComponent<Rigidbody>();
            if (_drawn != null && body != null && body.linearVelocity.sqrMagnitude > 0.6f) LR2WallDust.Trail(Dust, _drawn.bounds, body.linearVelocity);
        }

        /// <summary>A soldier under it is hit by all of it.</summary>
        private void Crush()
        {
            var body = GetComponent<Rigidbody>();
            if (body == null || body.linearVelocity.sqrMagnitude < 9f) return;
            _parts ??= GetComponentsInChildren<Renderer>();
            foreach (var part in _parts) if (part != null) LR2BrickFall.Crush(part.bounds, body.linearVelocity, _area * _thick * (_surface == SurfaceType.Wood || _surface == SurfaceType.Plastic ? 550f : 1800f), By);
        }

        private Renderer[] _parts;

        private static void Track(GameObject go)
        {
            s_rubble.Enqueue(go);
            while (s_rubble.Count > MaxRubble) { var old = s_rubble.Dequeue(); if (old != null) Destroy(old); }
        }

        private void BreakIntoChunks()
        {
            var body = GetComponent<Rigidbody>();
            var rnd = new System.Random(unchecked((int)(_born * 1000f) * 7919 + (int)(_area * 977f)));
            float F(float lo, float hi) => lo + (float)rnd.NextDouble() * (hi - lo);
            Bounds b = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            Vector3 spin = body != null ? body.angularVelocity : Vector3.zero;
            foreach (var chunk in GetComponentsInChildren<LR2WallChunk>())
            {
                var rb = chunk.GetComponent<Renderer>().bounds;
                if (!any) { b = rb; any = true; } else b.Encapsulate(rb);
                Vector3 v = body != null ? body.GetPointVelocity(rb.center) : Vector3.zero;
                chunk.Release(v * 0.7f + new Vector3(F(-0.7f, 0.7f), F(0f, 0.8f), F(-0.7f, 0.7f)), spin + new Vector3(F(-3f, 3f), F(-3f, 3f), F(-3f, 3f)));
                Track(chunk.gameObject);
            }
            // grit between the chunks: a few small blocks
            int bits = Mathf.Clamp(Mathf.RoundToInt(_area * 4f), 1, 6);
            for (int i = 0; i < bits && any; i++)
            {
                float big = Mathf.Clamp(_thick * F(0.25f, 0.6f), 0.04f, 0.16f);
                var go = new GameObject("B329 rubble") { layer = LR2Layers.Debris };
                Vector3 at = new Vector3(F(b.min.x, b.max.x), F(b.min.y + big, b.center.y + big), F(b.min.z, b.max.z));
                if (Physics.CheckBox(at, Vector3.one * big * 0.4f, Quaternion.identity, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) at.y += big * 1.5f;
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(F(0f, 360f), F(0f, 360f), F(0f, 360f)));
                go.transform.localScale = new Vector3(big * F(0.8f, 1.5f), big * F(0.5f, 0.9f), big * F(0.8f, 1.3f));
                go.AddComponent<MeshFilter>().sharedMesh = CellWall.RubbleMesh(rnd.Next(6));
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = _mat;
                r.shadowCastingMode = ShadowCastingMode.On;
                go.AddComponent<BoxCollider>().size = Vector3.one * 0.8f;
                var piece = go.AddComponent<Rigidbody>();
                piece.mass = Mathf.Clamp(big * big * big * 1600f, 0.5f, 20f);
                piece.maxDepenetrationVelocity = 1f;
                piece.linearVelocity = (body != null ? body.linearVelocity * 0.5f : Vector3.zero) + new Vector3(F(-1.4f, 1.4f), F(0.3f, 1.8f), F(-1.4f, 1.4f));
                piece.angularVelocity = new Vector3(F(-8f, 8f), F(-8f, 8f), F(-8f, 8f));
                Track(go);
            }
            if (any)
            {
                bool dust = LR2WallDust.Enabled;
                if (dust) LR2WallDust.Landed(Dust, b, _area, body != null ? body.linearVelocity.magnitude : 3f);
                for (int d = 0; d < 2 && !dust; d++)
                    ImpactSystem.SpawnBulletImpact(new Vector3(F(b.min.x, b.max.x), b.min.y + 0.1f, F(b.min.z, b.max.z)), Vector3.up, Vector3.down, _surface, true, null, false);
                LR2RainImpacts.Invalidate(b);
            }
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_counted) Live--;
            var mf = GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);   // the piece's own mesh, made for it
        }

        private void Break()
        {
            _broken = true;
            if (_chunks) { BreakIntoChunks(); return; }
            var body = GetComponent<Rigidbody>();
            Vector3 v = body != null ? body.linearVelocity : Vector3.zero;
            var b = GetComponent<Renderer>().bounds;
            // rubble: pieces as big as a wall of this thickness breaks into, more for a bigger piece
            int pieces = Mathf.Clamp(Mathf.RoundToInt(_area * 7f), 5, MaxBits);
            var rnd = new System.Random(unchecked((int)(_born * 1000f) * 7919 + (int)(_area * 977f)));
            float F(float lo, float hi) => lo + (float)rnd.NextDouble() * (hi - lo);
            for (int i = 0; i < pieces; i++)
            {
                float big = Mathf.Clamp(_thick * F(0.7f, 1.6f), 0.08f, 0.42f);
                var go = new GameObject("B329 rubble") { layer = LR2Layers.Debris };
                Vector3 at = new Vector3(F(b.min.x, b.max.x), F(b.min.y + big, Mathf.Lerp(b.min.y, b.max.y, 0.6f) + big), F(b.min.z, b.max.z));
                if (Physics.CheckBox(at, Vector3.one * big * 0.4f, Quaternion.identity, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) at.y += big * 1.5f;
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(F(0f, 360f), F(0f, 360f), F(0f, 360f)));
                go.transform.localScale = new Vector3(big * F(0.8f, 1.5f), big * F(0.5f, 0.9f), big * F(0.8f, 1.3f));
                go.AddComponent<MeshFilter>().sharedMesh = CellWall.RubbleMesh(rnd.Next(6));
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = _mat;
                r.shadowCastingMode = ShadowCastingMode.On;
                go.AddComponent<BoxCollider>().size = Vector3.one * 0.8f;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = Mathf.Clamp(big * big * big * 1600f, 1f, 60f);
                rb.maxDepenetrationVelocity = 1f;
                rb.linearVelocity = v * 0.5f + new Vector3(F(-1.2f, 1.2f), F(0.2f, 1.6f), F(-1.2f, 1.2f));
                rb.angularVelocity = new Vector3(F(-6f, 6f), F(-6f, 6f), F(-6f, 6f));
                s_rubble.Enqueue(go);
                while (s_rubble.Count > MaxRubble) { var old = s_rubble.Dequeue(); if (old != null) Destroy(old); }
            }
            // dust where it hit
            bool dust = LR2WallDust.Enabled;
            if (dust) LR2WallDust.Landed(Dust, b, _area, v.magnitude);
            for (int d = 0; d < 3 && !dust; d++)
                ImpactSystem.SpawnBulletImpact(new Vector3(F(b.min.x, b.max.x), b.min.y + 0.1f, F(b.min.z, b.max.z)), Vector3.up, Vector3.down, _surface, true, null, false);
            LR2RainImpacts.Invalidate(b);
            Destroy(gameObject);
        }
    }
}
