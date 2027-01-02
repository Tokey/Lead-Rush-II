using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// 12-24 (user: "water beads on the guns, need to move and fall off"): the beads of rain and of fresh blood walk on the gun's
    /// real triangles (DropSim), leave wet threads, gather at the lower edges and fall off. All of them are drawn as one mesh on the
    /// gun (in its space) and one in the world for those that fell. -lr2NoGunRunoff: the beads of before, on the top of the gun.
    /// </summary>
    public partial class GunBloodFX
    {
        private static int s_runoff = -1;
        private static bool RunoffOn => (s_runoff < 0 ? s_runoff = LR2RunFlags.HasFlag("-lr2NoGunRunoff") ? 0 : 1 : s_runoff) == 1;

        /// <summary>One gun, read once: its triangles and what carries them.</summary>
        private sealed class RunoffGun
        {
            public readonly List<Renderer> renderers = new List<Renderer>(32);
            public readonly List<Mesh> meshes = new List<Mesh>(32);
            public readonly List<Transform> owners = new List<Transform>(32);
            public readonly List<Matrix4x4> restInverse = new List<Matrix4x4>(32);    // rest root space -> owner space
            public readonly List<Material> materials = new List<Material>(16);
            public readonly List<Vector3> v = new List<Vector3>(), vn = new List<Vector3>();
            public readonly List<int> owner = new List<int>(), mat = new List<int>();
            public int[] bucket;                         // per material: which water material draws it, -1 not asked yet
            public int read;
            public Task build;
            public DropSurface surface, building;
            public RunoffGun next;                       // being read, to take this one's place
            public float checkAt, ms;
        }

        private readonly Dictionary<Transform, RunoffGun> _guns = new Dictionary<Transform, RunoffGun>(8);
        private readonly DropSim _sim = new DropSim();
        private Transform _runRoot;
        private RunoffGun _runGun;
        private static readonly List<Renderer> s_scan = new List<Renderer>(64);
        private static readonly List<Vector3> s_mv = new List<Vector3>(), s_mn = new List<Vector3>();
        private static readonly List<int> s_mt = new List<int>();
        private static readonly List<Matrix4x4> s_binds = new List<Matrix4x4>();

        /// <summary>The name of the mesh of drops on the gun: what copies or measures the gun's parts leaves it out.</summary>
        public const string RunoffName = "[LR2_WaterRunoff]";

        // per renderer and per mesh: not metal of the gun by its name (asked once: a name is a new string every time)
        private readonly Dictionary<Object, bool> _notGun = new Dictionary<Object, bool>(128);

        private bool RunoffSkip(Renderer r, out Mesh mesh)
        {
            mesh = null;
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return true;
            if (_notGun.Count > 512) _notGun.Clear();
            if (!_notGun.TryGetValue(r, out bool skip))
            {
                // the barrel's heat glow is a copy of the parts, switched on while hot; glass, sight marks and flashes are see-through
                var mat = r.sharedMaterial;
                _notGun[r] = skip = GunSurface.Skip(r) || r.name == "Barrel Heat Glow" || (mat != null && mat.renderQueue > 2500);
            }
            if (skip) return true;
            if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
            else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf)) mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable) return true;
            // the built-in plane and quad are flashes and glows, not metal
            if (!_notGun.TryGetValue(mesh, out skip)) _notGun[mesh] = skip = mesh.name == "Plane" || mesh.name == "Quad";
            return skip;
        }

        /// <summary>The surface of the gun in hand: read a mesh a frame, the grid built on another thread; null until the first is
        /// ready. Looked over twice a second for parts put on, taken off or swapped: the new one is read beside the old, which is
        /// drawn until then.</summary>
        private DropSurface SurfaceFor(Transform root, out RunoffGun gun)
        {
            if (!_guns.TryGetValue(root, out gun))
            {
                if (_guns.Count >= 8) _guns.Clear();
                _guns[root] = gun = new RunoffGun();
            }
            var next = gun.next;
            if (next != null)
            {
                if (next.build != null)
                {
                    if (!next.build.IsCompleted) return gun.surface;
                    if (next.build.IsFaulted) Debug.LogWarning($"[LR2] GunBloodFX: the gun's surface failed: {next.build.Exception?.InnerException?.Message}");
                    else next.surface = next.building;
                    next.build = null;
                    next.building = null;
                    _guns[root] = gun = next;
                    return gun.surface;
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                if (next.read < next.renderers.Count)
                {
                    ReadPart(root, next, next.renderers[next.read], next.meshes[next.read]);
                    next.read++;
                }
                else
                {
                    var s = new DropSurface(next.v.ToArray(), next.vn.ToArray(), next.owner.ToArray(), next.mat.ToArray());
                    next.v.Clear(); next.vn.Clear(); next.owner.Clear(); next.mat.Clear();
                    next.bucket = new int[next.materials.Count];
                    for (int i = 0; i < next.bucket.Length; i++) next.bucket[i] = -1;
                    next.building = s;
                    next.build = Task.Run(s.Build);
                }
                next.ms += (float)sw.Elapsed.TotalMilliseconds;
                return gun.surface;
            }
            if (Time.time < gun.checkAt) return gun.surface;
            gun.checkAt = Time.time + 0.5f;
            root.GetComponentsInChildren(false, s_scan);
            int n = 0;
            bool same = true;
            foreach (var r in s_scan)
            {
                if (RunoffSkip(r, out var mesh)) continue;
                if (n >= gun.renderers.Count || gun.renderers[n] != r || gun.meshes[n] != mesh) { same = false; break; }
                n++;
            }
            if (same && n == gun.renderers.Count) return gun.surface;
            next = gun.next = new RunoffGun();
            foreach (var r in s_scan)
            {
                if (RunoffSkip(r, out var mesh)) continue;
                next.renderers.Add(r);
                next.meshes.Add(mesh);
            }
            return gun.surface;
        }

        /// <summary>The gun was read again, perhaps in another pose (a magazine out, the bolt back): each drop keeps its place on the
        /// part that carries it. One whose part is gone goes with it.</summary>
        private void CarryOver(RunoffGun from, RunoffGun to)
        {
            for (int i = 0; i < _sim.Drops.Length; i++)
            {
                ref var d = ref _sim.Drops[i];
                if (d.state == DropSim.State.None || d.state == DropSim.State.Falling) continue;
                var part = d.owner < from.owners.Count ? from.owners[d.owner] : null;
                int j = part != null ? to.owners.IndexOf(part) : -1;
                if (j < 0) { d.state = DropSim.State.None; continue; }
                Matrix4x4 m = to.restInverse[j].inverse * from.restInverse[d.owner];
                d.p = m.MultiplyPoint3x4(d.p);
                d.n = m.MultiplyVector(d.n).normalized;
                d.trail = d.p;
                d.owner = j;
            }
        }

        private static int OwnerOf(RunoffGun gun, Transform root, Transform t)
        {
            int i = gun.owners.IndexOf(t);
            if (i >= 0) return i;
            gun.owners.Add(t);
            gun.restInverse.Add(t.worldToLocalMatrix * root.localToWorldMatrix);
            return gun.owners.Count - 1;
        }

        /// <summary>A part's triangles into the gun's space. A skinned mesh is read from its bind pose, each vertex by its strongest
        /// bone, so that the slide, bolt, magazine and charging handle carry their drops.</summary>
        private void ReadPart(Transform root, RunoffGun gun, Renderer r, Mesh mesh)
        {
            if (r == null || mesh == null) return;
            mesh.GetVertices(s_mv);
            mesh.GetNormals(s_mn);
            if (s_mn.Count != s_mv.Count) return;
            int n = s_mv.Count;
            var p = new Vector3[n];
            var nr = new Vector3[n];
            var own = new int[n];
            var smr = r as SkinnedMeshRenderer;
            Transform[] bones = smr != null ? smr.bones : null;
            BoneWeight[] weights = smr != null ? mesh.boneWeights : null;
            if (bones != null && bones.Length > 0 && weights != null && weights.Length == n)
            {
                mesh.GetBindposes(s_binds);
                var m = new Matrix4x4[bones.Length];
                var o = new int[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                {
                    Transform t = bones[b] != null ? bones[b] : r.transform;
                    o[b] = OwnerOf(gun, root, t);
                    // by the pose noted when the bone was first met: an earlier part may have met it frames ago
                    m[b] = gun.restInverse[o[b]].inverse * (b < s_binds.Count ? s_binds[b] : Matrix4x4.identity);
                }
                for (int i = 0; i < n; i++)
                {
                    var w = weights[i];
                    int b = w.boneIndex0;
                    float best = w.weight0;
                    if (w.weight1 > best) { b = w.boneIndex1; best = w.weight1; }
                    if (w.weight2 > best) { b = w.boneIndex2; best = w.weight2; }
                    if (w.weight3 > best) b = w.boneIndex3;
                    if (b < 0 || b >= bones.Length) b = 0;
                    p[i] = m[b].MultiplyPoint3x4(s_mv[i]);
                    nr[i] = m[b].MultiplyVector(s_mn[i]).normalized;
                    own[i] = o[b];
                }
            }
            else
            {
                int o = OwnerOf(gun, root, r.transform);
                Matrix4x4 m = gun.restInverse[o].inverse;
                for (int i = 0; i < n; i++)
                {
                    p[i] = m.MultiplyPoint3x4(s_mv[i]);
                    nr[i] = m.MultiplyVector(s_mn[i]).normalized;
                    own[i] = o;
                }
            }
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                Material material = MaterialOf(r, sub);
                int mi = gun.materials.IndexOf(material);
                if (mi < 0) { mi = gun.materials.Count; gun.materials.Add(material); }
                mesh.GetTriangles(s_mt, sub);
                for (int t = 0; t + 2 < s_mt.Count; t += 3)
                {
                    for (int k = 0; k < 3; k++) { gun.v.Add(p[s_mt[t + k]]); gun.vn.Add(nr[s_mt[t + k]]); }
                    gun.owner.Add(own[s_mt[t]]);
                    gun.mat.Add(mi);
                }
            }
        }

        // ------------------------------------------------------------------ the frame

        private System.Func<Vector3, Vector3, bool> _wanted;
        private System.Func<Vector3, float> _ground;
        private Camera _wantCam;

        private bool Wanted(Vector3 rootPoint, Vector3 rootNormal)
        {
            if (_wantCam == null || _runRoot == null) return true;
            Vector3 w = _runRoot.TransformPoint(rootPoint);
            Vector3 vp = _wantCam.WorldToViewportPoint(w);
            if (vp.z < NearLimit(_wantCam) || vp.x < 0.02f || vp.x > 0.98f || vp.y < 0.02f || vp.y > 0.98f) return false;
            // on a face the eye can see
            return Vector3.Dot(_runRoot.TransformDirection(rootNormal), (_wantCam.transform.position - w).normalized) > -0.1f;
        }

        private static float GroundUnder(Vector3 p) =>
            Physics.Raycast(p, Vector3.down, out var hit, 4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.point.y : p.y - 1.6f;

        private DropSim.Input _runIn;

        private void LateUpdate()
        {
            if (!RunoffOn) return;
            var item = _soldier != null ? _soldier.ActiveItem : null;
            Transform root = item != null ? item.transform : null;
            if (!GunDropsEnabled || root == null || !root.gameObject.activeInHierarchy || _player == null || !_player.IsAlive
                || LR2.World.KillcamDirector.IsPlaying)
            {
                HideRunoff();
                return;
            }
            var surface = SurfaceFor(root, out var gun);
            if (surface == null) { HideRunoff(); return; }
            if (root != _runRoot || _sim.Surface != surface)
            {
                if (root != _runRoot) _sim.Clear();
                else if (_runGun != null && _runGun != gun) CarryOver(_runGun, gun);
                _runRoot = root;
                _runGun = gun;
                _sim.Use(surface, gun.owners.Count);
            }

            var cam = _soldier.ViewCamera;
            _wantCam = cam;
            _wanted ??= Wanted;
            _ground ??= GroundUnder;
            _sim.GroundAt = _ground;

            Matrix4x4 toRoot = root.worldToLocalMatrix;
            for (int i = 0; i < gun.owners.Count && i < _sim.Move.Length; i++)
                _sim.Move[i] = gun.owners[i] != null ? toRoot * gun.owners[i].localToWorldMatrix * gun.restInverse[i] : Matrix4x4.identity;

            var ws = LR2.World.WeatherSystem.Instance;
            bool open = ws != null && !ws.CameraIndoors && ws.EffectiveRain > 0.1f;
            ref var u = ref _runIn;
            u.dt = Time.deltaTime;
            u.rain = open ? Mathf.Clamp01(ws.EffectiveRain) : 0f;
            u.worldFromRoot = root.localToWorldMatrix;
            u.rootFromWorld = toRoot;
            u.gravityWorld = Physics.gravity;
            u.gravity = root.InverseTransformDirection(Physics.gravity);
            u.gunAccel = root.InverseTransformDirection(_gunAccel);
            u.gunVelocity = _haveVel ? _gunVelS : Vector3.zero;
            // a shot drives the gun back under the drops: for them a pull towards the muzzle
            u.kick = Time.time < _shakeUntil ? new Vector3(0f, 0.25f, 1.1f) : Vector3.zero;
            u.hasEye = cam != null;
            if (cam != null)
            {
                u.eye = root.InverseTransformPoint(cam.transform.position);
                if (_cRoot != root)
                {
                    // the landmarks SplashGunDroplets keeps; _cUntil 0: it measures the rest again
                    _cRoot = root;
                    _cAim = FindDeepChild(root, "AimPoint") ?? FindDeepChild(root, "DefaultAimPoint");
                    _cMuzzle = FindDeepChild(root, "Muzzle");
                    _cEject = FindDeepChild(root, "EjectionPort");
                    _cUntil = 0f;
                    _cLayer = -1;
                    _cZMin = float.NaN;
                }
                u.aim = _cAim != null ? root.InverseTransformPoint(_cAim.position) : new Vector3(0f, 0.055f, -0.25f);
                Vector3 f = _cMuzzle != null && _cEject != null ? root.InverseTransformPoint(_cMuzzle.position) - root.InverseTransformPoint(_cEject.position) : Vector3.forward;
                f.y = 0f;
                u.fwd = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
            }
            if (u.dt > 0f)
            {
                _sim.Rain(u, Mathf.Max(surface.Min.z, (u.hasEye ? u.eye.z : -0.2f) - 0.02f), surface.Max.z, _wanted);
                _sim.Step(u);
            }
            DrawRunoff(root, gun, cam);
        }

        /// <summary>Fresh blood onto the gun's real surface; false while it is not read yet.</summary>
        private bool RunoffBlood(Transform root, Vector3 localPos, Vector3 localNormal, float size)
        {
            if (!RunoffOn || root != _runRoot || _sim.Surface == null) return false;
            return _sim.Land(localPos, -localNormal, size, true, _runIn);
        }

        private void ClearRunoff()
        {
            _sim.Clear();
            HideRunoff();
        }

        private void HideRunoff()
        {
            if (_gunBatch != null && _gunBatch.mr != null) _gunBatch.mr.enabled = false;
            if (_fallBatch != null && _fallBatch.mr != null) _fallBatch.mr.enabled = false;
        }

        private void DestroyRunoff()
        {
            _gunBatch?.Destroy();
            _fallBatch?.Destroy();
            foreach (var m in _wetMats) if (m != null) Destroy(m);
            if (_dryMat != null) Destroy(_dryMat);
        }

        // ------------------------------------------------------------------ drawing

        private const int WetBuckets = 6, BloodBucket = WetBuckets, DryBucket = WetBuckets + 1, Buckets = WetBuckets + 2;
        private readonly List<Material> _wetMats = new List<Material>(WetBuckets);
        private readonly List<Color> _wetColours = new List<Color>(WetBuckets);
        private Material _dryMat;

        private Material[] BucketMaterials()
        {
            var m = new Material[Buckets];
            for (int i = 0; i < WetBuckets; i++) m[i] = i < _wetMats.Count ? _wetMats[i] : _gunWaterMat;
            m[BloodBucket] = _gunBeadMat;
            if (_dryMat == null)
            {
                _dryMat = new Material(_gunBeadMat) { hideFlags = HideFlags.HideAndDontSave };
                _dryMat.SetColor(ClothColorId, GunDryBlood);
                _dryMat.SetFloat(ClothSmoothId, 0.45f);
            }
            m[DryBucket] = _dryMat;
            return m;
        }

        /// <summary>The water material nearest to the wet colour of a surface of the gun; a new one for a colour not met yet.</summary>
        private int WetBucket(RunoffGun gun, int material)
        {
            if (gun.bucket == null || material < 0 || material >= gun.bucket.Length) return 0;
            if (gun.bucket[material] >= 0) return gun.bucket[material];
            Color c = WetColourOf(gun.materials[material], 0.82f);
            int best = -1;
            float bd = float.MaxValue;
            for (int i = 0; i < _wetColours.Count; i++)
            {
                Color o = _wetColours[i];
                float d = Mathf.Abs(o.r - c.r) + Mathf.Abs(o.g - c.g) + Mathf.Abs(o.b - c.b);
                if (d < bd) { bd = d; best = i; }
            }
            if ((best < 0 || bd > 0.05f) && _wetColours.Count < WetBuckets)
            {
                var m = new Material(_gunWaterMat) { hideFlags = HideFlags.HideAndDontSave };
                m.SetColor(ClothColorId, c);
                best = _wetColours.Count;
                _wetColours.Add(c);
                _wetMats.Add(m);
                if (_gunBatch != null) _gunBatch.mr.sharedMaterials = BucketMaterials();
                if (_fallBatch != null) _fallBatch.mr.sharedMaterials = BucketMaterials();
            }
            return gun.bucket[material] = Mathf.Max(0, best);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DropVertex { public Vector3 p, n; public Vector4 t; }

        /// <summary>One small dynamic mesh with a part for each material; no garbage once made.</summary>
        private sealed class Batch
        {
            public GameObject go;
            public MeshRenderer mr;
            private Mesh _mesh;
            public Bounds bounds = new Bounds(Vector3.zero, Vector3.one * 12f);
            public readonly DropVertex[] v;
            private readonly ushort[] _i;
            public int nv, ni;
            private readonly int[] _from = new int[Buckets + 1];
            private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
                | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

            public Batch(string name, int verts, int indices, Material[] materials)
            {
                v = new DropVertex[verts];
                _i = new ushort[indices];
                _mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
                _mesh.MarkDynamic();
                _mesh.SetVertexBufferParams(verts, new VertexAttributeDescriptor(VertexAttribute.Position),
                    new VertexAttributeDescriptor(VertexAttribute.Normal), new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4));
                _mesh.SetIndexBufferParams(indices, IndexFormat.UInt16);
                _mesh.subMeshCount = Buckets;
                _mesh.bounds = bounds;
                go = new GameObject(name);
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = materials;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                mr.enabled = false;
            }

            private readonly SubMeshDescriptor[] _parts = new SubMeshDescriptor[Buckets];
            public void Begin() { nv = ni = 0; }
            public void Bucket(int k) => _from[k] = ni;
            public void Index(int i) => _i[ni++] = (ushort)i;
            public bool Room(int verts, int indices) => nv + verts <= v.Length && ni + indices <= _i.Length;

            /// <summary>The shader makes the normal unit length; the tangent is only there for the material's sake.</summary>
            public void Vertex(Vector3 p, Vector3 n, in Vector4 t)
            {
                ref var x = ref v[nv++];
                // a number that is none, or a normal of no length, makes one bad pixel, and the effects after it spread it into
                // a large black patch
                float len = n.sqrMagnitude, sum = p.x + p.y + p.z;
                x.p = float.IsNaN(sum) || float.IsInfinity(sum) ? Vector3.zero : p;
                x.n = len > 1e-12f && len < 1e12f ? n : Vector3.up;
                x.t = t;
            }

            public void End()
            {
                _from[Buckets] = ni;
                mr.enabled = ni > 0;
                if (ni == 0) return;
                _mesh.SetVertexBufferData(v, 0, 0, nv, 0, Quiet);
                _mesh.SetIndexBufferData(_i, 0, 0, ni, Quiet);
                // all at once: set one by one, a part lay for a moment over the old range of the next one, and Unity wrote a warning for each
                for (int k = 0; k < Buckets; k++)
                    _parts[k] = new SubMeshDescriptor(_from[k], _from[k + 1] - _from[k]) { vertexCount = nv, bounds = bounds };
                _mesh.SetSubMeshes(_parts, Quiet);
                _mesh.bounds = bounds;
            }

            public void Destroy()
            {
                if (go != null) Object.Destroy(go);
                if (_mesh != null) Object.Destroy(_mesh);
            }
        }

        private Batch _gunBatch, _fallBatch;

        // a drop: a ball of 26 points and 48 triangles, z out of the surface; flattened, stretched or drawn out as it is used
        private const int BallVerts = 26, BallIndices = 144;
        private static Vector3[] s_ball;
        private static int[] s_ballTri;

        private static void MakeBall()
        {
            s_ball = new Vector3[BallVerts];
            s_ball[0] = new Vector3(0f, 0f, 1f);
            for (int ring = 0; ring < 3; ring++)
            {
                float lat = (1 - ring) * Mathf.PI * 0.25f;
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI * 0.25f;
                    s_ball[1 + ring * 8 + i] = new Vector3(Mathf.Cos(a) * Mathf.Cos(lat), Mathf.Sin(a) * Mathf.Cos(lat), Mathf.Sin(lat));
                }
            }
            s_ball[25] = new Vector3(0f, 0f, -1f);
            var t = new List<int>(BallIndices);
            // clockwise seen from outside (Unity's front face)
            void Tri(int a, int b, int c)
            {
                Vector3 n = Vector3.Cross(s_ball[b] - s_ball[a], s_ball[c] - s_ball[a]);
                if (Vector3.Dot(n, s_ball[a] + s_ball[b] + s_ball[c]) < 0f) { int x = b; b = c; c = x; }
                t.Add(a); t.Add(b); t.Add(c);
            }
            for (int i = 0; i < 8; i++)
            {
                int j = (i + 1) % 8;
                Tri(0, 1 + i, 1 + j);
                for (int ring = 0; ring < 2; ring++)
                {
                    int a = 1 + ring * 8, b = a + 8;
                    Tri(a + i, b + i, b + j);
                    Tri(a + i, b + j, a + j);
                }
                Tri(25, 17 + j, 17 + i);
            }
            s_ballTri = t.ToArray();
        }

        /// <summary>A bead lying on the metal: a low dome, its back drawn out into a tail while it runs.</summary>
        private static void Dome(Batch b, Vector3 p, Vector3 n, Vector3 along, float size, float height, float tail)
        {
            if (!(size > 1e-6f) || !b.Room(BallVerts, BallIndices)) return;
            Vector3 u = along - n * Vector3.Dot(along, n);
            if (u.sqrMagnitude < 1e-8f) u = Vector3.Cross(n, Mathf.Abs(n.x) < 0.9f ? Vector3.right : Vector3.up);
            u.Normalize();
            Vector3 w = Vector3.Cross(n, u);
            float r = size * 0.5f, h = size * height;
            int first = b.nv;
            var tangent = new Vector4(u.x, u.y, u.z, 1f);
            float drawn = tail < 1f ? tail : 1f, flat = h / r;
            // written out in floats: 5000 vertices a frame on Mono
            for (int i = 0; i < BallVerts; i++)
            {
                Vector3 s = s_ball[i];
                float back = s.x < 0f ? -s.x : 0f;
                float x = s.x * r * (s.x < 0f ? 1f + tail : 1f), y = s.y * r * (1f - 0.55f * back * drawn);
                float z = (s.z > 0f ? s.z * h * (1f - 0.5f * back * drawn) : s.z * 0.0003f) + 0.00012f;
                float nx = s.x * flat, ny = s.y * flat, nz = s.z > 0f ? s.z : 0f;
                if (s.z < -0.9f) nz = 1f;
                b.Vertex(new Vector3(p.x + u.x * x + w.x * y + n.x * z, p.y + u.y * x + w.y * y + n.y * z, p.z + u.z * x + w.z * y + n.z * z),
                    new Vector3(u.x * nx + w.x * ny + n.x * nz, u.y * nx + w.y * ny + n.y * nz, u.z * nx + w.z * ny + n.z * nz), tangent);
            }
            for (int i = 0; i < BallIndices; i++) b.Index(first + s_ballTri[i]);
        }

        /// <summary>A drop free of the metal or nearly: a ball drawn out along down, thin where it still holds on (neck).</summary>
        private static void Pear(Batch b, Vector3 centre, Vector3 down, float size, float stretch, float neck)
        {
            if (!b.Room(BallVerts, BallIndices)) return;
            Vector3 up = -down;
            Vector3 u = Vector3.Cross(up, Mathf.Abs(up.x) < 0.9f ? Vector3.right : Vector3.forward).normalized;
            Vector3 w = Vector3.Cross(up, u);
            float r = size * 0.5f;
            int first = b.nv;
            var tangent = new Vector4(u.x, u.y, u.z, 1f);
            for (int i = 0; i < BallVerts; i++)
            {
                Vector3 s = s_ball[i];
                float k = s.z > 0f ? 1f - neck * s.z : 1f;
                float x = s.x * r * k, y = s.y * r * k, z = s.z * r * stretch, nz = s.z / stretch;
                b.Vertex(new Vector3(centre.x + u.x * x + w.x * y + up.x * z, centre.y + u.y * x + w.y * y + up.y * z, centre.z + u.z * x + w.z * y + up.z * z),
                    new Vector3(u.x * s.x + w.x * s.y + up.x * nz, u.y * s.x + w.y * s.y + up.y * nz, u.z * s.x + w.z * s.y + up.z * nz), tangent);
            }
            // u, w, up is the same hand as the ball's x, y, z
            for (int i = 0; i < BallIndices; i++) b.Index(first + s_ballTri[i]);
        }

        private readonly int[] _dropBucket = new int[DropSim.MaxDrops], _threadBucket = new int[DropSim.MaxThreads], _ringBucket = new int[DropSim.MaxRings];

        private void DrawRunoff(Transform root, RunoffGun gun, Camera cam)
        {
            if (s_ball == null) MakeBall();
            if (_gunBatch == null || _gunBatch.go == null)
            {
                _gunBatch?.Destroy();
                _gunBatch = new Batch(RunoffName, DropSim.MaxDrops * BallVerts + DropSim.MaxThreads * 4,
                    DropSim.MaxDrops * BallIndices + DropSim.MaxThreads * 6, BucketMaterials());
            }
            if (_fallBatch == null || _fallBatch.go == null)
            {
                _fallBatch?.Destroy();
                _fallBatch = new Batch("[LR2_WaterFall]", DropSim.MaxFalling * BallVerts + DropSim.MaxRings * 24,
                    DropSim.MaxFalling * BallIndices + DropSim.MaxRings * 72, BucketMaterials());
                // it is moved to the eye every frame while its drops stay put in the world: no motion of its own for the smoothing
                _fallBatch.mr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            }
            var gt = _gunBatch.go.transform;
            if (gt.parent != root)
            {
                gt.SetParent(root, false);
                gt.localPosition = Vector3.zero;
                gt.localRotation = Quaternion.identity;
                gt.localScale = Vector3.one;        // the points are in the gun's own units
                foreach (var r in gun.renderers)
                    if (r != null && r.enabled)
                    {
                        _gunBatch.go.layer = _fallBatch.go.layer = r.gameObject.layer;
                        _gunBatch.mr.renderingLayerMask = _fallBatch.mr.renderingLayerMask = r.renderingLayerMask;
                        break;
                    }
            }
            // bounds of the gun, not metres: what measures the gun by its renderers must not see a huge one
            var surf = _sim.Surface;
            _gunBatch.bounds.SetMinMax(surf.Min - Vector3.one * 0.03f, surf.Max + Vector3.one * 0.03f);
            Vector3 origin = cam != null ? cam.transform.position : root.position;
            _fallBatch.go.transform.SetPositionAndRotation(origin, Quaternion.identity);

            // which material draws what
            var drops = _sim.Drops;
            int tris = _sim.Surface.Triangles;
            for (int i = 0; i < drops.Length; i++)
            {
                if (drops[i].state == DropSim.State.None) { _dropBucket[i] = -1; continue; }
                _dropBucket[i] = drops[i].blood ? (drops[i].age > 14f ? DryBucket : BloodBucket)
                    : WetBucket(gun, drops[i].tri < tris ? _sim.Surface.Mat[drops[i].tri] : 0);
            }
            for (int i = 0; i < _sim.Threads.Length; i++)
                _threadBucket[i] = _sim.Threads[i].life <= 0f ? -1 : _sim.Threads[i].blood ? (_sim.Threads[i].age > 5f ? DryBucket : BloodBucket) : WetBucket(gun, _sim.Threads[i].colour);
            for (int i = 0; i < _sim.Rings.Length; i++)
                _ringBucket[i] = !_sim.Rings[i].live ? -1 : _sim.Rings[i].blood ? BloodBucket : WetBucket(gun, _sim.Rings[i].colour);

            Vector3 eye = _runIn.eye;
            Vector3 down = (_runIn.gravity - _runIn.gunAccel).normalized;
            _gunBatch.Begin();
            _fallBatch.Begin();
            for (int k = 0; k < Buckets; k++)
            {
                _gunBatch.Bucket(k);
                _fallBatch.Bucket(k);
                for (int i = 0; i < drops.Length; i++)
                {
                    if (_dropBucket[i] != k) continue;
                    ref var d = ref drops[i];
                    if (d.state == DropSim.State.Falling)
                    {
                        if (cam != null && (d.p - origin).sqrMagnitude < 0.15f * 0.15f) continue;
                        float speed = d.dir.magnitude;
                        // drawn out by its own speed, as a camera sees a falling drop
                        Pear(_fallBatch, d.p - origin, speed > 0.01f ? d.dir / speed : Vector3.down, d.d * 0.78f, 1.15f + Mathf.Min(1.6f, speed * 0.45f), 0.25f);
                        continue;
                    }
                    if (d.owner >= _sim.Move.Length || d.owner >= gun.owners.Count) continue;
                    var owner = gun.owners[d.owner];
                    if (owner == null || !owner.gameObject.activeInHierarchy) continue;
                    var m = _sim.Move[d.owner];
                    Vector3 p = m.MultiplyPoint3x4(d.p);
                    if (cam != null && (p - eye).sqrMagnitude < 0.085f * 0.085f) continue;
                    if (cam != null && InSightWindow(p, _runIn.aim, _runIn.fwd)) continue;
                    Vector3 n = m.MultiplyVector(_sim.Surface.SmoothNormal(d.tri, d.p)).normalized;
                    if (n.sqrMagnitude < 0.5f) continue;        // a part hidden by scaling it to nothing
                    float fresh = Mathf.Clamp01(d.age / 0.07f) * 0.4f + 0.6f;
                    if (d.state == DropSim.State.Hanging)
                    {
                        float r = d.d * 0.5f, st = Mathf.Max(1f, d.stretch);
                        Pear(_gunBatch, p + n * (r * 0.3f) + down * (r * (0.3f + 0.75f * (st - 1f) + 0.3f * Mathf.Clamp01(d.d / 0.0048f))), down, d.d * 0.92f, st, 0.45f);
                    }
                    else
                    {
                        bool running = d.state == DropSim.State.Running;
                        Vector3 along = running ? m.MultiplyVector(d.dir) : down;
                        Dome(_gunBatch, p, n, along, d.d * fresh, d.blood ? 0.2f : 0.27f, running ? Mathf.Clamp(d.v * 14f, 0.15f, 1.3f) : 0f);
                    }
                }
                for (int i = 0; i < _sim.Threads.Length; i++)
                {
                    if (_threadBucket[i] != k || !_gunBatch.Room(4, 6)) continue;
                    ref var t = ref _sim.Threads[i];
                    if (t.owner >= _sim.Move.Length) continue;
                    var m = _sim.Move[t.owner];
                    float left = 1f - t.age / t.life;
                    Vector3 a = m.MultiplyPoint3x4(t.a), b = m.MultiplyPoint3x4(t.b), n = m.MultiplyVector(t.n).normalized;
                    if (cam != null && ((a - eye).sqrMagnitude < 0.085f * 0.085f || InSightWindow(a, _runIn.aim, _runIn.fwd))) continue;
                    // drying, the thread breaks up into short pieces
                    if (left < 0.55f) b = Vector3.Lerp(a, b, 0.25f + left);
                    Vector3 side = Vector3.Cross(n, b - a);
                    if (side.sqrMagnitude < 1e-12f) continue;
                    side.Normalize();
                    Vector3 half = side * (t.width * 0.5f * Mathf.Sqrt(Mathf.Max(0f, left)));
                    Vector3 lift = n * 0.00014f, over = (b - a) * 0.08f;
                    var tangent = new Vector4(side.x, side.y, side.z, 1f);
                    int first = _gunBatch.nv;
                    // the edges lean outward, so the strip catches the light as a thread of water does
                    _gunBatch.Vertex(a - over - half + lift, n - side * 0.7f, tangent);
                    _gunBatch.Vertex(a - over + half + lift, n + side * 0.7f, tangent);
                    _gunBatch.Vertex(b + over - half + lift, n - side * 0.7f, tangent);
                    _gunBatch.Vertex(b + over + half + lift, n + side * 0.7f, tangent);
                    // clockwise seen from the normal's side
                    _gunBatch.Index(first); _gunBatch.Index(first + 2); _gunBatch.Index(first + 1);
                    _gunBatch.Index(first + 1); _gunBatch.Index(first + 2); _gunBatch.Index(first + 3);
                }
                for (int i = 0; i < _sim.Rings.Length; i++)
                {
                    if (_ringBucket[i] != k || !_fallBatch.Room(24, 72)) continue;
                    ref var ring = ref _sim.Rings[i];
                    float t = ring.age / 0.28f;
                    float r = ring.d * (0.8f + 4.5f * t), wide = ring.d * 0.45f * (1f - t);
                    Vector3 c = ring.p - origin;
                    int first = _fallBatch.nv;
                    for (int s = 0; s < 12; s++)
                    {
                        float a = s * Mathf.PI / 6f;
                        var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        var tangent = new Vector4(dir.x, 0f, dir.z, 1f);
                        _fallBatch.Vertex(c + dir * r, Vector3.up - dir * 0.6f, tangent);
                        _fallBatch.Vertex(c + dir * (r + wide), Vector3.up + dir * 0.6f, tangent);
                    }
                    for (int s = 0; s < 12; s++)
                    {
                        int a = first + s * 2, b = first + ((s + 1) % 12) * 2;
                        // clockwise seen from above
                        _fallBatch.Index(a); _fallBatch.Index(b + 1); _fallBatch.Index(a + 1);
                        _fallBatch.Index(a); _fallBatch.Index(b); _fallBatch.Index(b + 1);
                    }
                }
            }
            _gunBatch.End();
            _fallBatch.End();
        }

        // ------------------------------------------------------------------ for the checks

        private int RunoffCount()
        {
            _sim.Count(out int s, out int r, out int h, out int f, out _);
            return s + r + h + f;
        }

        private string RunoffDiag()
        {
            if (!RunoffOn) return "runoff off";
            _sim.Count(out int s, out int r, out int h, out int f, out int blood);
            return System.FormattableString.Invariant(
                $"runoff: sitting {s}, running {r}, hanging {h}, falling {f} (blood {blood}), shed {_sim.Shed}, landed {_sim.Landed}, joined {_sim.Joined}, splashes {_sim.Splashes}, wet {_sim.Wet:0.00}; surface {(_sim.Surface != null ? _sim.Surface.Triangles : 0)} triangles of {(_runGun != null ? _runGun.renderers.Count : 0)} parts, read in {(_runGun != null ? _runGun.ms : 0f):0.0} ms; materials {_wetColours.Count}");
        }

        /// <summary>Checks: the drops the player can have in view.</summary>
        private int RunoffVisible(Camera cam)
        {
            int n = 0;
            if (_runRoot == null || _sim.Surface == null) return 0;
            foreach (var d in _sim.Drops)
            {
                if (d.state == DropSim.State.None || d.state == DropSim.State.Falling || d.owner >= _sim.Move.Length) continue;
                Vector3 v = cam.WorldToViewportPoint(_runRoot.TransformPoint(_sim.Move[d.owner].MultiplyPoint3x4(d.p)));
                if (v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f) n++;
            }
            return n;
        }

        /// <summary>Checks: the blood beads on the gun's surface, and those of them too near the eye.</summary>
        public int RunoffBloodBeads(Camera cam, out int nearLens)
        {
            int n = 0;
            nearLens = 0;
            if (_runRoot == null) return 0;
            foreach (var d in _sim.Drops)
            {
                if (d.state == DropSim.State.None || d.state == DropSim.State.Falling || !d.blood || d.owner >= _sim.Move.Length) continue;
                n++;
                if (cam != null && cam.transform.InverseTransformPoint(_runRoot.TransformPoint(_sim.Move[d.owner].MultiplyPoint3x4(d.p))).z < NearLimit(cam) - 0.01f) nearLens++;
            }
            return n;
        }
    }
}
