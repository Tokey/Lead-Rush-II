using System.Collections.Generic;
using System.Threading;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// 12-22: the loose masonry of the brick walls in the scene. A piece flies on the arcs <see cref="LR2BrickWork"/> worked out and
    /// is drawn as an object of a pool while it moves; where it comes to rest it is baked into a mesh of the heap and gives its object
    /// back, so a heap costs one draw call for some 90 pieces and nothing per frame. Heaps stay for the match.
    ///
    /// User 12-22: "kill people if they get crushed under. Similar to bf6. Debris damage": a soldier in the way of a piece is hurt by
    /// its mass and speed, read off its known path. Goes through <see cref="Health.ApplyDamage"/> with the cause of damage "DEBRIS"
    /// that props have had, credited to whoever broke the wall. Automated runs only with <c>-lr2DebrisDamage</c>; off with
    /// <c>-lr2NoDebrisDamage</c>; never in a replay, where the hits of the log decide. The match goes on behind a killcam, so there it hurts too.
    /// </summary>
    public sealed class LR2BrickFall : MonoBehaviour
    {
        internal struct Look { public Material brickOf, coatOf; public uint layers; public LR2WallDust.Kind dust; public SurfaceType surface; }

        private const int Bodies = LR2BrickWork.Bodies, PerMesh = 90;
        /// <summary>Pieces in the air and lying (checks).</summary>
        public static int Flying => s_one != null ? s_one._air.Count : 0;
        public static int Lying { get; private set; }

        // ------------------------------------------------------------------------------------------------ the shapes

        private sealed class ShapeData { public Mesh mesh; public Vector3[] v, n; public Vector4[] tan; public Vector2[] uv; public int[] t, coat; }
        // every shape, then again with coat on its front, then with coat on its back
        private static ShapeData[] s_shapes;
        private static LR2BrickFall s_one;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_shapes = null; s_own.Clear(); s_room.Clear(); s_one = null; Lying = 0; s_hurt = -1; s_hitAt.Clear(); s_near.Clear(); }

        // a brick in the hand is seen from closer than a wall: its relief is drawn a little flatter
        private const float Relief = 0.75f;
        private static readonly Dictionary<Material, Material> s_own = new Dictionary<Material, Material>();

        /// <summary>The wall's material for loose pieces, brought up to date with it (the rain changes it).</summary>
        private static Material Own(Material wall)
        {
            var from = CellWall.MovingVersionOf(wall);
            if (from == null) return null;
            if (!s_own.TryGetValue(from, out var mine) || mine == null) s_own[from] = mine = new Material(from) { name = from.name + " (loose)", hideFlags = HideFlags.DontSave };
            else mine.CopyPropertiesFromMaterial(from);
            if (mine.HasProperty("_NormalScale")) mine.SetFloat("_NormalScale", from.GetFloat("_NormalScale") * Relief);
            return mine;
        }

        /// <summary>
        /// While the map loads: shapes, objects, room for the first meshes. Then, once there is a camera, one brick of every kind of
        /// wall of this map is drawn for four frames, 0.3 mm small: the graphics card makes its programs for them now and not in the frame
        /// of the first grenade.
        /// </summary>
        internal static void WarmForMap()
        {
            Warm();
            CellWall.WarmMeshers();
            for (int i = s_room.Count; i < 3; i++) s_room.Push(new Room());
            var kinds = new List<Material>();
            foreach (var r in FindObjectsByType<MeshRenderer>())
            {
                var m = r.sharedMaterial;
                if (m != null && !kinds.Contains(m) && (m.name.Contains("WT_Brick") || m.name.Contains("WT_Render")) && kinds.Count < 8) kinds.Add(m);
            }
            var lib = LR2FxLibrary.Instance;
            if (kinds.Count > 0 && lib != null) foreach (var m in new[] { lib.wallBareBrick, lib.wallCoreRed, lib.wallMortar }) if (m != null && !kinds.Contains(m)) kinds.Add(m);
            if (kinds.Count > 0) s_one.StartCoroutine(s_one.FirstLook(kinds));
        }

        private System.Collections.IEnumerator FirstLook(List<Material> kinds)
        {
            Camera cam = null;
            for (int n = 0; n < 900 && cam == null; n++) { yield return null; cam = Camera.main; }
            if (cam == null) yield break;
            var shown = new List<Body>();
            foreach (var m in kinds)
            {
                if (_pool.Count == 0) break;
                var b = _pool.Pop();
                b.mf.sharedMesh = s_shapes[0].mesh;
                b.mr.sharedMaterial = Own(m);
                b.tf.localScale = Vector3.one * 0.0013f;
                b.mr.enabled = true;
                shown.Add(b);
            }
            for (int n = 0; n < 4 && cam != null; n++)
            {
                // moving, so that the pass for moving things is made too
                var c = cam.transform;
                for (int i = 0; i < shown.Count; i++) shown[i].tf.position = c.position + c.forward * 1.2f + c.right * (0.004f * i + 0.001f * n) - c.up * 0.1f;
                yield return null;
            }
            foreach (var b in shown) Back(b);
        }

        /// <summary>Makes the shapes and the objects of the pool, on the first wall that is hit; about 10 ms, or while a map loads.</summary>
        internal static void Warm()
        {
            if (s_shapes == null)
            {
                var m = new LR2BrickMesher();
                int kinds = LR2BrickWork.Shapes.Length;
                s_shapes = new ShapeData[kinds * 3];
                for (int i = 0; i < s_shapes.Length; i++)
                {
                    int shape = i % kinds, kind = LR2BrickWork.Shapes[shape].kind;
                    if (i >= kinds && kind > 2) { s_shapes[i] = s_shapes[shape]; continue; }
                    LR2BrickWork.DrawShape(m, shape);
                    var v = new List<Vector3>(m.v); var n = new List<Vector3>(m.n); var tan = new List<Vector4>(m.tan); var uv = new List<Vector2>(m.uv);
                    List<int> t = new List<int>(), c = new List<int>();
                    foreach (var l in m.t) (kind == 4 ? c : t).AddRange(l);
                    if (i >= kinds)
                    {
                        LR2BrickWork.DrawSkin(m, shape, i >= kinds * 2);
                        foreach (var l in m.t) foreach (int k in l) c.Add(k + v.Count);
                        v.AddRange(m.v); n.AddRange(m.n); tan.AddRange(m.tan); uv.AddRange(m.uv);
                    }
                    var d = new ShapeData { v = v.ToArray(), n = n.ToArray(), tan = tan.ToArray(), uv = uv.ToArray(), t = t.ToArray(), coat = c.ToArray() };
                    d.mesh = new Mesh { name = "LR2 brick " + i, hideFlags = HideFlags.DontSave };
                    d.mesh.SetVertices(d.v);
                    d.mesh.SetNormals(d.n);
                    d.mesh.SetTangents(d.tan);
                    d.mesh.SetUVs(0, d.uv);
                    bool both = t.Count > 0 && c.Count > 0;
                    d.mesh.subMeshCount = both ? 2 : 1;
                    d.mesh.SetTriangles(t.Count > 0 ? d.t : d.coat, 0);
                    if (both) d.mesh.SetTriangles(d.coat, 1);
                    d.mesh.UploadMeshData(false);
                    s_shapes[i] = d;
                }
            }
            if (s_one != null) return;
            s_one = new GameObject("LR2 loose bricks").AddComponent<LR2BrickFall>();
            for (int i = 0; i < Bodies; i++) s_one._pool.Push(s_one.NewBody());
        }

        private static ShapeData ShapeOf(in LR2BrickWork.Piece p) => s_shapes[p.shape + p.skin * LR2BrickWork.Shapes.Length];

        private sealed class Body { public GameObject go; public Transform tf; public MeshFilter mf; public MeshRenderer mr; }
        private readonly Stack<Body> _pool = new Stack<Body>(Bodies);
        private int _made;
        private const int MostBodies = 800;

        /// <summary>One from the pool, or a new one when several walls break at once; null past the limit.</summary>
        private Body Take() => _pool.Count > 0 ? _pool.Pop() : _made < MostBodies ? NewBody() : null;

        private Body NewBody()
        {
            _made++;
            var go = new GameObject("LR2 brick") { layer = LR2Layers.Debris };
            go.transform.SetParent(transform, false);
            var b = new Body { go = go, tf = go.transform, mf = go.AddComponent<MeshFilter>(), mr = go.AddComponent<MeshRenderer>() };
            b.mr.shadowCastingMode = ShadowCastingMode.On;
            b.mr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            b.mr.enabled = false;
            return b;
        }

        // ------------------------------------------------------------------------------------------------ pieces in the air

        private struct Flight
        {
            public Heap heap;
            public LR2BrickWork.Piece p;
            public float start;
            public Body body;
            public byte touched;       // 1 its section broke, 2 it met the ground
            public Vector3 was;
            public Combatant by;
        }

        private readonly List<Flight> _air = new List<Flight>(512);
        private readonly List<Heap> _heaps = new List<Heap>();

        /// <summary>Everything that came out of one wall.</summary>
        private sealed class Heap
        {
            public CellWall wall;
            public LR2BrickWork work;
            public Look look;
            public Material brick, coat;
            public Material[] both, brickOnly, coatOnly;
            public float freshAt;
            public readonly List<LR2BrickWork.Piece> down = new List<LR2BrickWork.Piece>();        // at rest, not yet in a mesh
            public readonly List<Body> held = new List<Body>();                                     // their objects
            public readonly List<Batch> full = new List<Batch>();
            public Batch open;
            public Bake bake;
            public float nextBake;
        }

        private sealed class Batch { public GameObject go; public MeshFilter mf; public MeshRenderer mr; public Mesh mesh; public readonly List<LR2BrickWork.Piece> pieces = new List<LR2BrickWork.Piece>(PerMesh); }

        private Heap Of(CellWall wall, LR2BrickWork work, Look look)
        {
            foreach (var h in _heaps) if (h.wall == wall) return h;
            var heap = new Heap { wall = wall, work = work, look = look, freshAt = Time.time };
            heap.brick = Own(look.brickOf);
            heap.coat = Own(look.coatOf);
            heap.both = new[] { heap.brick, heap.coat };
            heap.brickOnly = new[] { heap.brick };
            heap.coatOnly = new[] { heap.coat };
            _heaps.Add(heap);
            return heap;
        }

        /// <summary>The objects of the pieces of one row, made ready while the wall's new shape is on its way.</summary>
        internal sealed class Hands { internal readonly List<object> of = new List<object>(256); internal int at; }
        private const int HandsPerFrame = 80;

        /// <summary>Gets some more objects ready, unseen; true when all are.</summary>
        internal static bool Prepare(ref Hands hands, CellWall wall, LR2BrickWork work, LR2BrickWork.Piece[] pieces, in Look look)
        {
            if (pieces == null || pieces.Length == 0) return true;
            long from = LR2HitchLog.Begin;
            Warm();
            hands ??= new Hands();
            var heap = s_one.Of(wall, work, look);
            for (int n = 0; n < HandsPerFrame && hands.at < pieces.Length; hands.at++)
            {
                ref var p = ref pieces[hands.at];
                Body body = null;
                if (!p.late && (body = s_one.Take()) != null) { s_one.Dress(body, heap, p); body.tf.SetPositionAndRotation(p.from, p.fromQ); n++; }
                hands.of.Add(body);
            }
            LR2HitchLog.Took("bricks hands", from);
            return hands.at >= pieces.Length;
        }

        /// <summary>The row does not happen after all.</summary>
        internal static void PutAway(Hands hands)
        {
            if (hands == null || s_one == null) return;
            foreach (var h in hands.of) s_one.Back((Body)h);
            hands.of.Clear();
        }

        private void Dress(Body b, Heap heap, in LR2BrickWork.Piece p)
        {
            b.mf.sharedMesh = ShapeOf(p).mesh;
            if (p.skin != 0) b.mr.sharedMaterials = heap.both;
            else b.mr.sharedMaterials = p.coat ? heap.coatOnly : heap.brickOnly;
            b.mr.renderingLayerMask = heap.look.layers;
            b.tf.localScale = new Vector3(1f, 1f, p.deep);
        }

        /// <summary>These pieces leave the wall; <paramref name="start"/> lies in the past when a replay jumps in.</summary>
        internal static void Let(CellWall wall, LR2BrickWork work, LR2BrickWork.Piece[] pieces, float start, Combatant by, Look look, Hands hands = null)
        {
            if (pieces == null || pieces.Length == 0) return;
            long from = LR2HitchLog.Begin;
            Warm();
            var heap = s_one.Of(wall, work, look);
            float age = Time.time - start;
            for (int i = 0; i < pieces.Length; i++)
            {
                ref var p = ref pieces[i];
                var body = hands != null && i < hands.of.Count ? (Body)hands.of[i] : null;
                if (age >= p.t0 + p.tg + p.t3)
                {
                    s_one.Back(body);
                    if (!p.ends) heap.down.Add(p);
                    continue;
                }
                var f = new Flight { heap = heap, p = p, start = start, was = p.from, by = by, body = body };
                if (age > p.t0 + p.tg) f.touched = 1;
                if (age > p.t0 + p.tg + p.t1) f.touched = 2;
                if (f.body == null && (!p.late || age >= p.t0) && (f.body = s_one.Take()) != null) s_one.Dress(f.body, heap, p);
                if (f.body != null)
                {
                    work.Pose(p, age, out var at, out var q);
                    f.body.tf.SetPositionAndRotation(at, q);
                    f.body.mr.enabled = true;
                    f.was = at;
                }
                s_one._air.Add(f);
            }
            heap.nextBake = Time.time + 0.3f;
            s_one.enabled = true;
            LR2HitchLog.Took("bricks let go", from);
        }

        /// <summary>Replay: what came out of this wall is taken away.</summary>
        internal static void Clear(CellWall wall)
        {
            if (s_one == null) return;
            for (int i = s_one._air.Count - 1; i >= 0; i--)
            {
                if (s_one._air[i].heap.wall != wall) continue;
                s_one.Back(s_one._air[i].body);
                s_one._air.RemoveAt(i);
            }
            for (int i = s_one._heaps.Count - 1; i >= 0; i--)
                if (s_one._heaps[i].wall == wall) { s_one.Drop(s_one._heaps[i]); s_one._heaps.RemoveAt(i); }
        }

        /// <summary>Replay: what lies there is drawn at once.</summary>
        internal static void Settle(CellWall wall)
        {
            if (s_one == null) return;
            foreach (var h in s_one._heaps)
                if (h.wall == wall && h.down.Count > 0) { StartBake(h, true); while (h.bake != null) s_one.Take(h); }
        }

        private void Drop(Heap h)
        {
            foreach (var b in h.held) Back(b);
            if (h.bake != null) foreach (var b in h.bake.held) Back(b);
            // a worker may still be at it: its arrays are not used again
            h.bake = null;
            foreach (var b in h.full) Drop(b);
            if (h.open != null && !h.full.Contains(h.open)) Drop(h.open);
        }

        private static void Drop(Batch b)
        {
            if (b == null) return;
            Lying -= b.pieces.Count;
            if (b.mesh != null) Destroy(b.mesh);
            if (b.go != null) Destroy(b.go);
        }

        private void Back(Body b)
        {
            if (b == null || b.mr == null) return;
            b.mr.enabled = false;
            _pool.Push(b);
        }

        private void OnDestroy()
        {
            foreach (var h in _heaps)
            {
                foreach (var b in h.full) if (b.mesh != null) Destroy(b.mesh);
                if (h.open?.mesh != null) Destroy(h.open.mesh);
            }
            if (s_one == this) { s_one = null; Lying = 0; }
        }

        private void LateUpdate()
        {
            long from = LR2HitchLog.Begin;
            if (_air.Count > 0) Fly();
            LR2HitchLog.Took("bricks fly", from);
            from = LR2HitchLog.Begin;
            bool busy = _air.Count > 0;
            for (int i = _heaps.Count - 1; i >= 0; i--)
            {
                var h = _heaps[i];
                if (h.wall == null) { Drop(h); _heaps.RemoveAt(i); continue; }
                // the rain changes the wall's material: the copy for loose pieces follows it now and then
                if (Time.time - h.freshAt > 5f)
                {
                    h.freshAt = Time.time;
                    Own(h.look.brickOf);
                    if (h.look.coatOf != h.look.brickOf) Own(h.look.coatOf);
                }
                if (h.bake != null) { busy = true; if (h.bake.Done) Take(h); }
                else if (h.down.Count > 0) { busy = true; if (Time.time >= h.nextBake || h.down.Count > 60) StartBake(h, false); }
            }
            LR2HitchLog.Took("bricks lie", from);
            // nothing moves: only the materials are looked at, twice a second
            if (!busy) { enabled = false; Invoke(nameof(Wake), 0.5f); }
        }

        private void Wake() => enabled = _heaps.Count > 0;

        private float _nextKnock, _nextDust;

        private void Fly()
        {
            float now = Time.time, dt = Mathf.Max(1e-4f, Time.deltaTime);
            bool hurts = DebrisHurts && FindNear();
            for (int i = _air.Count - 1; i >= 0; i--)
            {
                var f = _air[i];
                float t = now - f.start;
                // a brick of a clump that has not met the ground yet
                if (f.p.late && t < f.p.t0) continue;
                bool moves = f.heap.work.Pose(f.p, t, out Vector3 at, out Quaternion q);
                if (f.body == null && f.p.late && moves && f.touched == 0 && (f.body = Take()) != null) { Dress(f.body, f.heap, f.p); f.body.mr.enabled = true; f.was = at; }
                if (f.body != null) f.body.tf.SetPositionAndRotation(at, q);
                float own = t - f.p.t0;
                if (hurts && f.body != null && own > 0f && own < f.p.tg + f.p.t2) Hit(f, at, (at - f.was) / dt, own < f.p.tg);
                if (f.touched == 0 && f.p.tg > 0f && own >= f.p.tg) { f.touched = 1; Broke(f, at); }
                if (f.touched < 2 && own >= f.p.tg + f.p.t1) { f.touched = 2; Knock(f, at); }
                f.was = at;
                _air[i] = f;
                if (moves) continue;
                if (f.p.ends) Back(f.body);
                else
                {
                    f.heap.down.Add(f.p);
                    if (f.body != null) f.heap.held.Add(f.body);
                }
                int last = _air.Count - 1;
                _air[i] = _air[last];
                _air.RemoveAt(last);
            }
        }

        /// <summary>A section of a falling wall meets the ground: the low cloud of a collapse.</summary>
        private void Broke(in Flight f, Vector3 at)
        {
            if (Time.time < _nextDust) return;
            _nextDust = Time.time + 0.05f;
            LR2WallDust.Landed(f.heap.look.dust, new Bounds(at, new Vector3(0.8f, 0.5f, 0.8f)), 0.55f, 4f);
        }

        /// <summary>A piece meets the ground: small hits, not more than some fifteen a second, and a little dust of the heavy ones.</summary>
        private void Knock(in Flight f, Vector3 at)
        {
            if (Time.time < _nextKnock || f.p.mass < 1f) return;
            float speed = f.p.v1.magnitude;
            _nextKnock = Time.time + Mathf.Lerp(0.05f, 0.09f, Mathf.Repeat(at.x * 7.3f + at.z * 3.1f, 1f));
            LR2BreakSounds.BrickDown(at, f.heap.look.surface, f.p.mass, speed);
            if (f.p.mass > 6f && Time.time >= _nextDust)
            {
                _nextDust = Time.time + 0.08f;
                LR2WallDust.Landed(f.heap.look.dust, new Bounds(at, Vector3.one * 0.3f), 0.08f, speed);
            }
        }

        // ------------------------------------------------------------------------------------------------ heaps

        /// <summary>Works out the meshes of what came to rest; the objects stay in the picture until those are there.</summary>
        private sealed class Bake
        {
            public readonly List<Part> parts = new List<Part>();
            public readonly List<Body> held = new List<Body>();
            private int _busy;
            public int taken;
            public bool Done => Volatile.Read(ref _busy) == 0;
            public void Start() { _busy = 1; ThreadPool.UnsafeQueueUserWorkItem(o => ((Bake)o).Run(), this); }
            public void Run()
            {
                try { foreach (var p in parts) p.Build(); }
                catch (System.Exception e) { fault = e.ToString(); }
                Volatile.Write(ref _busy, 0);
            }
            public string fault;
        }

        /// <summary>Arrays a heap's mesh is worked out in, used again and again.</summary>
        private sealed class Room
        {
            public Vector3[] v = new Vector3[12000], n = new Vector3[12000];
            public Vector4[] tan = new Vector4[12000];
            public Vector2[] uv = new Vector2[12000];
            public int[] t = new int[18000], coat = new int[6000];
            public static void Fit<T>(ref T[] a, int n) { if (a.Length < n) a = new T[n + n / 4]; }
        }
        private static readonly Stack<Room> s_room = new Stack<Room>();

        private sealed class Part
        {
            public Batch batch;
            public Room room;
            public int nv, nt, nc;
            public Bounds bounds;

            public void Build()
            {
                nv = nt = nc = 0;
                foreach (var p in batch.pieces) { var s = ShapeOf(p); nv += s.v.Length; nt += s.t.Length; nc += s.coat.Length; }
                Room.Fit(ref room.v, nv); Room.Fit(ref room.n, nv); Room.Fit(ref room.tan, nv); Room.Fit(ref room.uv, nv); Room.Fit(ref room.t, nt); Room.Fit(ref room.coat, nc);
                Vector3[] v = room.v, n = room.n;
                var tan = room.tan;
                var uv = room.uv;
                int[] t = room.t, coat = room.coat;
                int a = 0, b = 0, c = 0;
                Vector3 lo = Vector3.one * 1e9f, hi = -lo;
                foreach (var p in batch.pieces)
                {
                    var s = ShapeOf(p);
                    for (int i = 0; i < s.v.Length; i++)
                    {
                        Vector3 x = s.v[i], y = s.n[i];
                        x.z *= p.deep;
                        y.z /= p.deep;
                        x = p.to + p.toQ * x;
                        v[a + i] = x;
                        n[a + i] = (p.toQ * y).normalized;
                        Vector3 g = p.toQ * new Vector3(s.tan[i].x, s.tan[i].y, s.tan[i].z);
                        tan[a + i] = new Vector4(g.x, g.y, g.z, s.tan[i].w);
                        uv[a + i] = s.uv[i];
                        lo = Vector3.Min(lo, x);
                        hi = Vector3.Max(hi, x);
                    }
                    for (int i = 0; i < s.t.Length; i++) t[b + i] = s.t[i] + a;
                    for (int i = 0; i < s.coat.Length; i++) coat[c + i] = s.coat[i] + a;
                    a += s.v.Length;
                    b += s.t.Length;
                    c += s.coat.Length;
                }
                bounds = new Bounds((lo + hi) * 0.5f, hi - lo);
            }
        }

        private static void StartBake(Heap h, bool now)
        {
            var bake = new Bake();
            bool more = false;
            foreach (var p in h.down)
            {
                if (h.open != null && h.open.pieces.Count >= PerMesh)
                {
                    if (more) bake.parts.Add(new Part { batch = h.open, room = s_room.Count > 0 ? s_room.Pop() : new Room() });
                    h.full.Add(h.open);
                    h.open = null;
                }
                h.open ??= new Batch();
                h.open.pieces.Add(p);
                more = true;
                Lying++;
            }
            if (more) bake.parts.Add(new Part { batch = h.open, room = s_room.Count > 0 ? s_room.Pop() : new Room() });
            h.down.Clear();
            bake.held.AddRange(h.held);
            h.held.Clear();
            h.bake = bake;
            if (now) bake.Run(); else bake.Start();
        }

        /// <summary>One finished mesh a frame goes to the graphics card; with the last one the objects go back.</summary>
        private void Take(Heap h)
        {
            var bake = h.bake;
            if (bake.fault != null) { Debug.LogWarning("[LR2] heap of bricks: " + bake.fault); bake.fault = null; }
            if (bake.taken < bake.parts.Count)
            {
                long from = LR2HitchLog.Begin;
                Show(h, bake.parts[bake.taken++]);
                LR2HitchLog.Took("bricks heap mesh", from);
            }
            if (bake.taken < bake.parts.Count) return;
            foreach (var b in bake.held) Back(b);
            h.bake = null;
            h.nextBake = Time.time + 0.6f;
        }

        private void Show(Heap h, Part p)
        {
            var room = p.room;
            if (p.nv > 0)
            {
                var m = new Mesh { name = "LR2 heap of bricks" };
                if (p.nv > 65000) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(room.v, 0, p.nv);
                m.SetNormals(room.n, 0, p.nv);
                m.SetTangents(room.tan, 0, p.nv);
                m.SetUVs(0, room.uv, 0, p.nv);
                bool both = p.nt > 0 && p.nc > 0;
                m.subMeshCount = both ? 2 : 1;
                m.SetTriangles(p.nt > 0 ? room.t : room.coat, 0, p.nt > 0 ? p.nt : p.nc, 0, false);
                if (both) m.SetTriangles(room.coat, 0, p.nc, 1, false);
                m.bounds = p.bounds;
                var b = p.batch;
                if (b.go == null)
                {
                    b.go = new GameObject("LR2 heap of bricks") { layer = LR2Layers.Debris };
                    b.go.transform.SetParent(transform, false);
                    b.mf = b.go.AddComponent<MeshFilter>();
                    b.mr = b.go.AddComponent<MeshRenderer>();
                    b.mr.renderingLayerMask = h.look.layers;
                    b.mr.shadowCastingMode = ShadowCastingMode.On;
                    b.mr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                }
                if (b.mesh != null) Destroy(b.mesh);
                b.mesh = m;
                b.mf.sharedMesh = m;
                b.mr.sharedMaterials = both ? h.both : p.nt > 0 ? h.brickOnly : h.coatOnly;
                LR2RainImpacts.Invalidate(p.bounds);
            }
            p.room = null;
            if (s_room.Count < 4) s_room.Push(room);
        }

        // ------------------------------------------------------------------------------------------------ who is hit

        private static int s_hurt = -1;
        /// <summary>Falling and thrown masonry hurts. In a network match only on the server, where walls break by its word.</summary>
        public static bool DebrisHurts
        {
            get
            {
                if (s_hurt < 0) s_hurt = LR2RunFlags.HasFlag("-lr2NoDebrisDamage") ? 0 : !LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople || LR2RunFlags.HasFlag("-lr2DebrisDamage") ? 1 : 2;
                if (TelemetryMatchReplayer.IsPlaying) return false;
                if (LR2.Net.NetGame.Instance != null) return s_hurt == 1 && NetWorld.Decides;
                return s_hurt == 1;
            }
        }

        private const float Near = 6f, Again = 0.3f;
        private static readonly List<Combatant> s_near = new List<Combatant>(16);
        private static readonly Dictionary<Combatant, float> s_hitAt = new Dictionary<Combatant, float>();

        /// <summary>The living soldiers a piece could meet now.</summary>
        private bool FindNear()
        {
            s_near.Clear();
            foreach (var c in Combatant.All)
            {
                if (c == null || c.Health == null || !c.IsAlive || c.Health.IsInvulnerable) continue;
                foreach (var h in _heaps)
                {
                    if (h.wall == null) continue;
                    Vector3 d = c.transform.position - h.work.foot;
                    float u = Vector3.Dot(d, h.work.axL), w = Vector3.Dot(d, h.work.axT);
                    if (u < -Near || u > h.work.len + Near || Mathf.Abs(w) > Near) continue;
                    s_near.Add(c);
                    break;
                }
            }
            return s_near.Count > 0;
        }

        private static void Hit(in Flight f, Vector3 at, Vector3 speed, bool inSection)
        {
            float mass = inSection ? Mathf.Max(f.p.mass, f.p.groupMass) : f.p.mass;
            if (mass < 1.5f || speed.sqrMagnitude < 9f) return;
            float wide = inSection ? 0.2f : f.p.mass > 6f ? 0.15f : 0.07f;
            foreach (var c in s_near)
            {
                if (!Meets(c, f.was, at, wide, out Vector3 point)) continue;
                Hurt(c, mass, speed, point, f.by);
                return;
            }
        }

        /// <summary>A falling part of any wall, given by its bounds: all of it comes down on whoever stands under it.</summary>
        internal static void Crush(Bounds b, Vector3 speed, float mass, Combatant by)
        {
            foreach (var c in Combatant.All)
            {
                if (c == null || c.Health == null || !c.IsAlive || c.Health.IsInvulnerable) continue;
                Vector3 mid = (c.transform.position + c.HeadPosition) * 0.5f, on = b.ClosestPoint(mid);
                if (Meets(c, on, on, 0.05f, out Vector3 point)) Hurt(c, mass, speed, point, by);
            }
        }

        /// <summary>The way of a piece in this frame against the soldier's upright shape.</summary>
        private static bool Meets(Combatant c, Vector3 from, Vector3 to, float wide, out Vector3 point)
        {
            Vector3 foot = c.transform.position;
            float top = Mathf.Max(foot.y + 0.4f, c.HeadPosition.y + 0.1f), reach = 0.27f + wide;
            int steps = Mathf.Clamp(Mathf.CeilToInt((to - from).magnitude / 0.15f), 1, 6);
            point = to;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, i / (float)steps);
                if (p.y < foot.y + 0.1f || p.y > top + wide) continue;
                float x = p.x - foot.x, z = p.z - foot.z;
                if (x * x + z * z > reach * reach) continue;
                point = p;
                return true;
            }
            return false;
        }

        /// <summary>What a piece of this mass at this speed does: from about 8 kg its momentum counts and can kill, one brick bruises.</summary>
        internal static float DamageOf(float mass, float speed)
        {
            if (mass >= 8f) return speed < 3f ? 0f : Mathf.Min(250f, mass * speed * 1.1f);
            return speed < 6f || mass < 1.5f ? 0f : Mathf.Clamp(10f + (speed - 6f) * 3.2f, 10f, 35f);
        }

        private static void Hurt(Combatant c, float mass, Vector3 velocity, Vector3 point, Combatant by)
        {
            float speed = velocity.magnitude, much = DamageOf(mass, speed);
            if (much <= 0f || s_hitAt.TryGetValue(c, out float at) && Time.time >= at && Time.time - at < Again) return;
            s_hitAt[c] = Time.time;
            var info = new DamageInfo
            {
                amount = much, type = DamageType.Contact, zone = HitZone.Generic, attacker = by, source = null, weaponName = "DEBRIS",
                point = point, normal = -velocity / Mathf.Max(0.01f, speed), direction = velocity / Mathf.Max(0.01f, speed), distance = 0f, force = Mathf.Min(120f, mass * speed * 0.5f)
            };
            c.Health.ApplyDamage(ref info);
        }
    }
}
