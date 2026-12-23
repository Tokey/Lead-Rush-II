using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// 12-22: an old brick chimney, 14.5 m high: a square foot of four breakable walls (<see cref="CellWall"/>, the holes and falling
    /// pieces are the ones of every building's wall), a slab of concrete and a round shaft of four sections.
    /// <para>What holds it: the columns of the four walls that are solid from the ground to the top. The weight pushes on them as on the
    /// section of a pillar: with the side towards the wound gone, the rest carries more, and the nearest of it most of all
    /// (1/n + e x / I). At 2.45 times the pressure of the whole foot it goes, but never from the first wound alone: it creaks, sheds
    /// dust and stands until a second blow takes more of the foot. (One grenade against the north or south side gives about 2.1, but one
    /// at a corner or against the east or west side reaches the ends of the walls beside it too and gives 2.5 to 7.) With less than 45 %
    /// of the foot left it goes at once.</para>
    /// This part: how it is built and watched. The fall is in LR2OldStack.Fall.cs.
    /// Cost: standing, 13 draw calls (about 14,000 triangles) and one look at four numbers every quarter of a second.
    /// </summary>
    internal sealed partial class LR2OldStack : MonoBehaviour
    {
        private const float FootSide = 2.4f, FootHeight = 3.2f, FootThick = 0.36f, CapHeight = 0.25f, ShaftY = FootHeight + CapHeight;
        private const float BreaksAt = 2.45f, CreaksAt = 1.7f, LeastLeft = 0.45f, LookEvery = 0.25f;
        private const int Wound = 6, More = 4;                  // columns of 5 cm: a wound that counts, and what a second blow must take

        private enum Phase { Stands, Falls, Down }

        private LR2Levolution.Site _site;
        private Vector3 _foot;
        private Phase _phase = Phase.Stands;
        private readonly Transform[] _walls = new Transform[4];
        private readonly CellWall[] _cells = new CellWall[4];
        private Transform _cap;
        private Pose _capHome;
        private readonly Transform[] _section = new Transform[LR2StackShape.Sections];
        private readonly MeshFilter[] _filter = new MeshFilter[LR2StackShape.Sections];
        private readonly MeshRenderer[] _drawn = new MeshRenderer[LR2StackShape.Sections];
        private readonly MeshCollider[] _solid = new MeshCollider[LR2StackShape.Sections];
        private readonly Mesh[] _whole = new Mesh[LR2StackShape.Sections];
        private Mesh[,] _lies;                                  // [way, 0 or 1]: sections 0 and 2 as they lie, the hole in their flank upwards
        private readonly List<Loose>[] _pieces = { null, new List<Loose>(), null, new List<Loose>() };
        private Broken _roof;                                   // of the one way that goes through a building

        /// <summary>A piece that waits, switched off, for its section to break up.</summary>
        private struct Loose { public GameObject go; public Rigidbody body; public MeshRenderer drawn; public Mesh mesh; public Vector3 at; public Quaternion turn; }

        private sealed class Broken
        {
            public int way;
            public GameObject rest;
            public Mesh mesh;
            public MeshRenderer wasDrawn, drawn;
            public Collider wasSolid;
            public float top;
            public readonly List<Loose> pieces = new List<Loose>();
        }

        private float _nextLook, _whole0, _woundAt = -1f;
        private int _goneSeen, _carryAll, _afterWound;
        private bool _creaked, _standsLogged;
        private readonly List<Vector3> _carry = new List<Vector3>(200);

        public Vector3 Foot => _foot;
        public int Ways => _site.ways.Length;
        public bool Stands => _phase == Phase.Stands;
        public bool IsDown => _phase == Phase.Down;
        /// <summary>How hard what is left of the foot is pressed, 1 as built (checks).</summary>
        public float Pressure { get; private set; } = 1f;
        public float AzimuthOf(int way) => _site.ways[way].azimuth;
        private static Vector3 Flat(float azimuth) => new Vector3(Mathf.Sin(azimuth * Mathf.Deg2Rad), 0f, Mathf.Cos(azimuth * Mathf.Deg2Rad));

        // ------------------------------------------------------------------------------------------------ built

        public static LR2OldStack Build(LR2Levolution.Site site, Scene scene)
        {
            Transform parent = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                parent = root.transform.Find(site.parent);
                if (parent != null) break;
            }
            if (parent == null) return null;
            var bricks = Drawn(parent, site.bricks);
            var top = Drawn(parent, site.cap);
            if (bricks == null || top == null) return null;
            var lib = LR2FxLibrary.Instance;
            Material brick = bricks.sharedMaterial, slab = top.sharedMaterial, core = lib != null && lib.wallCoreRed != null ? lib.wallCoreRed : brick;

            var go = new GameObject("OldStack");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(site.foot, Quaternion.identity);
            go.layer = bricks.gameObject.layer;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Concrete;
            var stack = go.AddComponent<LR2OldStack>();
            stack._site = site;
            stack._foot = site.foot;
            stack.MakeFoot(brick, slab);
            stack.MakeShaft(CellWall.MovingVersionOf(brick), CellWall.MovingVersionOf(core));
            for (int w = 0; w < site.ways.Length; w++)
                if (site.ways[w].roof != null) stack.MakeRoof(w, Drawn(parent, site.ways[w].roof), core == brick ? null : lib.wallCoreGrey);
            stack.KeepOut();
            stack.Measure(first: true);
            return stack;
        }

        private static MeshRenderer Drawn(Transform parent, string path)
        {
            var t = path != null ? parent.Find(path) : null;
            return t != null ? t.GetComponent<MeshRenderer>() : null;
        }

        private GameObject Box(string name, Vector3 at, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        private void MakeFoot(Material brick, Material slab)
        {
            float off = (FootSide - FootThick) * 0.5f, y = FootHeight * 0.5f;
            _walls[0] = Box("StackFootN", new Vector3(0f, y, off), new Vector3(FootSide, FootHeight, FootThick), brick).transform;
            _walls[1] = Box("StackFootS", new Vector3(0f, y, -off), new Vector3(FootSide, FootHeight, FootThick), brick).transform;
            _walls[2] = Box("StackFootE", new Vector3(off, y, 0f), new Vector3(FootThick, FootHeight, FootSide - 2f * FootThick), brick).transform;
            _walls[3] = Box("StackFootW", new Vector3(-off, y, 0f), new Vector3(FootThick, FootHeight, FootSide - 2f * FootThick), brick).transform;
            _cap = Box("StackCap", new Vector3(0f, FootHeight + CapHeight * 0.5f, 0f), new Vector3(FootSide + 0.3f, CapHeight, FootSide + 0.3f), slab).transform;
            _capHome = new Pose(_cap.position, _cap.rotation);
        }

        private void MakeShaft(Material brick, Material core)
        {
            var mats = new[] { brick, core };
            for (int k = 0; k < LR2StackShape.Sections; k++)
            {
                var go = new GameObject("StackShaft" + k) { layer = gameObject.layer };
                go.transform.SetParent(transform, false);
                go.transform.localPosition = Vector3.up * (ShaftY + (k + 0.5f) * LR2StackShape.SectionHeight);
                _section[k] = go.transform;
                _whole[k] = LR2StackShape.Section(k, false).ToMesh("LR2 old stack " + k);
                _filter[k] = go.AddComponent<MeshFilter>();
                _filter[k].sharedMesh = _whole[k];
                _drawn[k] = go.AddComponent<MeshRenderer>();
                _drawn[k].sharedMaterials = mats;
                _solid[k] = go.AddComponent<MeshCollider>();
                _solid[k].sharedMesh = _whole[k];
            }
            // sections 0 and 2 stay in one piece and are cover afterwards; the hole in their flank must look up, whichever way they fell
            _lies = new Mesh[_site.ways.Length, 2];
            for (int w = 0; w < _site.ways.Length; w++)
            {
                Vector3 back = -Flat(_site.ways[w].azimuth);
                float hole = Mathf.Atan2(back.z, back.x) + 0.55f;
                for (int q = 0; q < 2; q++)
                {
                    var m = LR2StackShape.Section(q * 2, true, hole).ToMesh("LR2 old stack " + q * 2 + " lies");
                    Physics.BakeMesh(m.GetEntityId(), false);      // cooked now, not in the frame of the crash
                    _lies[w, q] = m;
                }
            }
            foreach (int k in new[] { 1, 3 })
            {
                var of = LR2StackShape.PiecesOf(k);
                for (int p = 0; p < LR2StackShape.PieceCount; p++)
                {
                    var shape = LR2StackShape.Piece(k, of, p, out Vector3 at, out Vector3 outward);
                    if (shape != null) _pieces[k].Add(Piece("Stack piece", shape, mats, at, Quaternion.LookRotation(outward, Vector3.up), 1700f));
                }
            }
        }

        private Loose Piece(string name, LR2ShellMesh shape, Material[] mats, Vector3 at, Quaternion turn, float density)
        {
            var go = new GameObject(name) { layer = LR2Layers.Debris };
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var mesh = shape.ToMesh("LR2 " + name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            var box = go.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = Vector3.Scale(mesh.bounds.size, new Vector3(0.72f, 0.72f, 0.8f));
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Clamp(box.size.x * box.size.y * box.size.z * density, 15f, 600f);
            rb.maxDepenetrationVelocity = 2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            return new Loose { go = go, body = rb, drawn = mr, mesh = mesh, at = at, turn = turn };
        }

        private void MakeRoof(int way, MeshRenderer roof, Material core)
        {
            if (roof == null || !roof.TryGetComponent(out Collider solid)) return;
            var w = _site.ways[way];
            var shape = new LR2StackShape.Roof(roof.bounds, w.roofHole, Flat(w.azimuth), w.holeLong, w.holeWide, 8);
            var b = new Broken { way = way, wasDrawn = roof, wasSolid = solid, top = roof.bounds.max.y };
            b.rest = new GameObject(roof.name + "Broken") { layer = roof.gameObject.layer };
            b.rest.SetActive(false);
            b.rest.transform.SetParent(roof.transform.parent, false);
            b.rest.transform.SetPositionAndRotation(roof.bounds.center, Quaternion.identity);
            var mesh = shape.Rest().ToMesh("LR2 roof with a hole");
            Physics.BakeMesh(mesh.GetEntityId(), false);
            b.mesh = mesh;
            b.rest.AddComponent<MeshFilter>().sharedMesh = mesh;
            b.drawn = b.rest.AddComponent<MeshRenderer>();
            b.drawn.sharedMaterials = new[] { roof.sharedMaterial, core != null ? core : roof.sharedMaterial };
            b.drawn.renderingLayerMask = roof.renderingLayerMask;
            b.rest.AddComponent<MeshCollider>().sharedMesh = mesh;
            b.rest.AddComponent<SurfaceIdentifier>().surface = SurfaceDetector.Detect(solid);
            Material moves = CellWall.MovingVersionOf(roof.sharedMaterial);
            for (int k = 0; k < shape.Pieces; k++)
            {
                var piece = shape.Piece(k, out Vector3 at);
                if (piece != null) b.pieces.Add(Piece("Stack roof piece", piece, new[] { moves, b.drawn.sharedMaterials[1] }, at, Quaternion.identity, 900f));
            }
            _roof = b;
        }

        /// <summary>Nobody walks into the hollow foot; the bots' floor ends at it.</summary>
        private void KeepOut()
        {
            var clip = new GameObject("StackClip") { layer = LR2Layers.PlayerClip };
            clip.transform.SetParent(transform, false);
            var box = clip.AddComponent<BoxCollider>();
            box.center = Vector3.up * (FootHeight * 0.5f);
            box.size = new Vector3(FootSide - FootThick, FootHeight, FootSide - FootThick);
            var ob = clip.AddComponent<NavMeshObstacle>();
            ob.shape = NavMeshObstacleShape.Box;
            ob.center = Vector3.up;
            ob.size = new Vector3(FootSide, 2.4f, FootSide);
            ob.carving = true;
            ob.carveOnlyStationary = true;
        }

        private void OnDestroy()
        {
            LR2Levolution.Stacks.Remove(this);
            foreach (var m in _whole) if (m != null) Destroy(m);
            if (_lies != null) foreach (var m in _lies) if (m != null) Destroy(m);
            void Drop(List<Loose> l)
            {
                if (l == null) return;
                foreach (var p in l)
                {
                    if (p.mesh != null) Destroy(p.mesh);
                    if (p.go != null) Destroy(p.go);
                }
            }
            foreach (var l in _pieces) Drop(l);
            if (_roof == null) return;
            Drop(_roof.pieces);
            if (_roof.mesh != null) Destroy(_roof.mesh);
        }

        // ------------------------------------------------------------------------------------------------ watched

        private void Update()
        {
            if (_phase == Phase.Falls) { Run(Time.time - _began); return; }
            if (_phase == Phase.Down) { AfterDown(); return; }
            if (Time.time < _nextLook) return;
            _nextLook = Time.time + LookEvery;
            Look();
        }

        private void Look()
        {
            var match = MatchManager.Instance;
            bool playing = match == null || match.State == MatchState.Playing;
            if (!playing) return;
            // only once its clock runs: before that the log drops the row, and a replay would take the chimney away
            if (!_standsLogged && GameEvents.WorldLogWanted && ExperimentTelemetryRecorder.Instance != null && ExperimentTelemetryRecorder.Instance.MatchNow >= 0)
            {
                _standsLogged = true;
                GameEvents.RaiseWorldLog(new WorldLogEvent
                {
                    type = "BIG_STANDS", position = _foot, size = ShaftY + LR2StackShape.Height, item = WallBreach.PathOf(transform, true),
                    extra = "ways=" + _site.ways.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
                });
            }
            int gone = 0;
            for (int i = 0; i < _walls.Length; i++)
            {
                if (_cells[i] == null && !_walls[i].TryGetComponent(out _cells[i])) continue;
                gone += _cells[i].CellsGone;
            }
            if (gone == _goneSeen || !CellWall.CollapseOn) return;       // the flags last: they are read from the command line
            _goneSeen = gone;
            Vector3 middle = Measure(first: false);
            float left = _carry.Count / (float)_carryAll;
            if (_woundAt < 0f && _carry.Count <= _carryAll - Wound) _woundAt = Time.time;
            if (_woundAt >= 0f && Time.time - _woundAt < 0.4f) _afterWound = _carry.Count;
            bool again = _woundAt >= 0f && _carry.Count <= _afterWound - More;
            if ((Pressure < BreaksAt || !again) && left > LeastLeft)
            {
                if (Pressure < CreaksAt || _creaked) return;
                _creaked = true;
                LR2StackSounds.Creak(_foot + Vector3.up * 2f);
                Shed(ShaftY, 0.5f);
                return;
            }
            Combatant by = null;
            foreach (var c in _cells) if (c != null && c.BlastBy != null) by = c.BlastBy;
            int seed = (gone * 7919 ^ Mathf.RoundToInt(middle.x * 1000f) * 31 ^ Mathf.RoundToInt(middle.z * 1000f)) & 0xFFFF;
            Begin(WayFor(_foot - middle, seed), seed, by, replay: false);
        }

        /// <summary>The pressure on the worst loaded column, 1 as built. Returns the middle of what carries.</summary>
        private Vector3 Measure(bool first)
        {
            _carry.Clear();
            _carryAll = 0;
            for (int i = 0; i < _walls.Length; i++)
                _carryAll += _cells[i] != null ? _cells[i].AddCarrying(_carry) : CellWall.AddCarrying(_walls[i], _carry);
            int n = _carry.Count;
            if (n < 6) { Pressure = 99f; return _foot; }
            double mx = 0, mz = 0;
            foreach (var p in _carry) { mx += p.x - _foot.x; mz += p.z - _foot.z; }
            mx /= n; mz /= n;
            double xx = 0, zz = 0, xz = 0;
            foreach (var p in _carry)
            {
                double x = p.x - _foot.x - mx, z = p.z - _foot.z - mz;
                xx += x * x; zz += z * z; xz += x * z;
            }
            double det = xx * zz - xz * xz, kx = 0, kz = 0;
            if (det > 1e-6) { kx = (-mx * zz + mz * xz) / det; kz = (-mz * xx + mx * xz) / det; }
            double worst = 0;
            foreach (var p in _carry)
                worst = System.Math.Max(worst, 1.0 / n + (p.x - _foot.x - mx) * kx + (p.z - _foot.z - mz) * kz);
            if (first) _whole0 = (float)worst;
            Pressure = (float)worst / Mathf.Max(1e-6f, _whole0);
            return _foot + new Vector3((float)mx, 0f, (float)mz);
        }

        /// <summary>Of the ways it may fall, the one nearest to the wound.</summary>
        private int WayFor(Vector3 wound, int seed)
        {
            wound.y = 0f;
            if (wound.magnitude < 0.05f) return seed % _site.ways.Length;      // the same on all sides
            int best = 0;
            float most = float.MinValue;
            for (int i = 0; i < _site.ways.Length; i++)
            {
                float d = Vector3.Dot(wound.normalized, Flat(_site.ways[i].azimuth));
                if (d > most) { most = d; best = i; }
            }
            return best;
        }

        /// <summary>Dust and grit out of a joint of the shaft, all round; <paramref name="y"/> above the ground, <paramref name="much"/> 0..1.</summary>
        private void Shed(float y, float much)
        {
            if (!LR2WallDust.Enabled) return;
            float r = LR2StackShape.RadiusAt(y - ShaftY);
            LR2WallDust.Places.Clear();
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                LR2WallDust.Places.Add(_foot + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
            }
            LR2WallDust.Seam(LR2WallDust.Kind.Brick, Flat((y * 1000f) % 360f), 0.2f, 2.5f * much);
        }
    }
}
