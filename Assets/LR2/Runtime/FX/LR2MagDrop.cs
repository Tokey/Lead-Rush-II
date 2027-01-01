using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// Owner 12-30: "Make the used mag fall to the ground, current anim looks odd." The reload clip pulls the magazine out, carries it
    /// off and brings the same one back. Now the old one leaves the gun by itself when the hand strips it: a body of its own, cut from
    /// the gun's mesh, falls, bounces with the sound of the floor and lies there. The hand is empty until it has reached the pouch, and
    /// comes back with a new one. Only what is drawn: rounds, times and the clip are as they were. Off with <c>-lr2NoMagDrop</c>.
    /// </summary>
    public sealed class LR2MagDrop
    {
        private const float LeavesAt = 0.012f;                  // metres out of its place: the catch has let go
        private const float SlowOut = 0.7f, FastOut = 1.9f;     // m/s out of the well: seen to fall, not shot out
        private const float Hidden = 0.0005f;                   // share of its size while it is gone (zero breaks the normals)
        private const float Lies = 45f, Seen = 60f;             // seconds on the floor; no body further from the camera than this (m)
        private const int Most = 16;

        private static bool? s_enabled;
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoMagDrop") && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
        /// <summary>Magazines dropped in this run, for the checks.</summary>
        public static int Dropped { get; private set; }

        private sealed class Piece { public Mesh mesh; public int[] subs; public Matrix4x4 at; }
        private static readonly Dictionary<Mesh, Piece> s_cut = new Dictionary<Mesh, Piece>();
        private static readonly List<SkinnedMeshRenderer> s_skins = new List<SkinnedMeshRenderer>(16);
        private static readonly List<MeshRenderer> s_parts = new List<MeshRenderer>(16);
        private static readonly Queue<GameObject> s_floor = new Queue<GameObject>();
        private static readonly MaterialPropertyBlock s_block = new MaterialPropertyBlock();
        private static PhysicsMaterial s_touch;
        private static uint s_seed = 77;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_enabled = null; s_touch = null; Dropped = 0;
            s_cut.Clear(); s_floor.Clear();
        }

        private readonly Transform _gun;
        private Transform _mag;
        private SoldierController _owner;
        private Vector3 _rest, _last, _size;
        private float _far, _lastAt;
        private bool _gone, _done;

        public LR2MagDrop(Transform gun) { _gun = gun; }

        /// <summary>The old magazine is out and the new one is not in the hand yet.</summary>
        public bool Gone => _gone;

        /// <summary>The first cut takes some milliseconds: at the moment the gun comes up, not in the first reload.</summary>
        public void Prepare(Transform mag)
        {
            if (!Enabled || mag == null) return;
            _gun.GetComponentsInChildren(false, s_skins);       // lists kept: no garbage at each equip and reload
            foreach (var r in s_skins) if (r.enabled && !r.forceRenderingOff) Cut(r, mag);      // (the hidden gun under a new model gave its magazine away)
        }

        public void Begin(Transform mag)
        {
            Show();
            _mag = Enabled ? mag : null;
            _done = _mag == null;
            if (_done) return;
            _rest = _last = _mag.localPosition;
            _lastAt = Time.time;
            _far = 0f;
        }

        /// <summary>After the clip has moved the parts. The cues are the shares of the clip where the old one comes loose and the new one sits.</summary>
        public void Tick(bool clipRuns, float shown, float outAt, float inAt, Vector3 carried)
        {
            if (_mag == null || _done && !_gone) return;
            if (!clipRuns) { Show(); _done = true; return; }
            Vector3 now = _mag.localPosition;
            float metres = _mag.parent.TransformVector(now - _rest).magnitude;
            if (!_done)
            {
                if (metres >= LeavesAt && shown >= outAt - 0.03f && shown < inAt)
                {
                    float dt = Mathf.Max(Time.time - _lastAt, 0.004f);
                    Vector3 pull = _mag.parent.TransformVector(now - _last) / dt;
                    _done = true;
                    var cam = Camera.main;
                    if (cam != null && (cam.transform.position - _mag.position).sqrMagnitude > Seen * Seen) return;
                    if (!Fall(pull, carried, out var fallen)) return;
                    _size = _mag.localScale;
                    // others see the gun where the drawn body holds it, which is known only later in the frame: there it leaves the gun in
                    // the next one (it fell from the place of his own view before, a hand's breadth over the gun)
                    if (_owner == null) _owner = _gun.GetComponentInParent<SoldierController>();
                    if (_owner != null && !_owner.IsViewedFirstPerson) fallen.Await(_mag, pull.normalized * Mathf.Clamp(pull.magnitude, SlowOut, FastOut), carried);
                    else _mag.localScale = _size * Hidden;
                    _gone = true;
                    _far = metres;
                }
                _last = now;
                _lastAt = Time.time;
                return;
            }
            // some guns' clips write the size of their parts in every frame: the old magazine stood there again and fell a second time (his own view: as it was)
            if (_owner != null && !_owner.IsViewedFirstPerson) _mag.localScale = _size * Hidden;
            // the hand is on its way to the pouch: the new one is there when it turns back, at the latest well before it is needed
            _far = Mathf.Max(_far, metres);
            float share = Mathf.InverseLerp(outAt, inAt, shown);
            if (share > 0.35f && metres < _far - 0.008f || share > 0.75f) Show();
        }

        /// <summary>The magazine of the gun is drawn again (also when a reload is broken off, or the gun goes away).</summary>
        public void Show()
        {
            if (!_gone) return;
            _gone = false;
            if (_mag != null) _mag.localScale = _size;
        }

        /// <summary>A written reload (LR2ReloadPlay) lets a part go: it falls from <paramref name="place"/> (in the gun's axes) with this speed in the
        /// gun's axes. The part on the gun is not touched.</summary>
        public void Let(Transform part, Transform gun, Pose place, Vector3 speed, Vector3 carried, bool ownView)
        {
            if (!Enabled || part == null) return;
            var cam = Camera.main;
            if (cam != null && (cam.transform.position - part.position).sqrMagnitude > Seen * Seen) return;
            var mag = _mag;
            _mag = part;
            part.SetPositionAndRotation(gun.position + gun.rotation * place.position, gun.rotation * place.rotation);
            if (Fall(Vector3.zero, carried, out var fallen))
            {
                if (ownView) fallen.GetComponent<Rigidbody>().linearVelocity = carried + gun.rotation * speed;
                else fallen.Await(gun, place, gun.rotation * speed, carried);       // from where the others see the gun, which is known later in the frame
            }
            _mag = mag;
        }

        private static float Next()     // its own dice: the game's random numbers stay as they were
        {
            s_seed = s_seed * 1664525u + 1013904223u;
            return (s_seed >> 8) / 16777216f;
        }

        private bool Fall(Vector3 pull, Vector3 carried, out LR2FallenMag fallen)
        {
            fallen = null;
            GameObject go = null;
            Bounds box = default;
            Vector3 size = _mag.lossyScale;
            _gun.GetComponentsInChildren(false, s_skins);
            foreach (var r in s_skins)
            {
                if (!r.enabled || r.forceRenderingOff) continue;
                var piece = Cut(r, _mag);
                if (piece != null) Add(piece.mesh, r, piece.subs, piece.at);
            }
            _mag.GetComponentsInChildren(false, s_parts);
            foreach (var r in s_parts)
                if (r.enabled && !r.forceRenderingOff && r.TryGetComponent(out MeshFilter f) && f.sharedMesh != null) Add(f.sharedMesh, r, null, _mag.worldToLocalMatrix * r.localToWorldMatrix);
            if (go == null) return false;

            var body = go.AddComponent<BoxCollider>();
            body.center = Vector3.Scale(box.center, size);
            Vector3 s = Vector3.Scale(box.size, size);
            body.size = new Vector3(Mathf.Max(Mathf.Abs(s.x), 0.012f), Mathf.Max(Mathf.Abs(s.y), 0.012f), Mathf.Max(Mathf.Abs(s.z), 0.012f));
            if (s_touch == null) s_touch = new PhysicsMaterial("[LR2 magazine]") { bounciness = 0.22f, dynamicFriction = 0.55f, staticFriction = 0.6f, frictionCombine = PhysicsMaterialCombine.Average };
            body.sharedMaterial = s_touch;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.3f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.maxAngularVelocity = 25f;
            rb.linearVelocity = carried + pull.normalized * Mathf.Clamp(pull.magnitude, SlowOut, FastOut);
            // the lower end goes first, then it turns over: never twice alike
            rb.angularVelocity = _gun.right * Mathf.Lerp(-5f, 5f, Next()) + new Vector3(Next() - 0.5f, Next() - 0.5f, Next() - 0.5f) * 5f;
            fallen = go.AddComponent<LR2FallenMag>();

            while (s_floor.Count > 0 && (s_floor.Count >= Most || s_floor.Peek() == null))
            {
                var old = s_floor.Dequeue();
                if (old != null) Object.Destroy(old);
            }
            s_floor.Enqueue(go);
            Object.Destroy(go, Lies);
            Dropped++;
            if (LR2RunFlags.IsAutomatedRun) Debug.Log(System.FormattableString.Invariant($"[LR2] MAG DROP {_gun.name}: size {body.size.x * 100f:0.0} x {body.size.y * 100f:0.0} x {body.size.z * 100f:0.0} cm, {rb.linearVelocity.magnitude:0.0} m/s"));
            return true;

            void Add(Mesh mesh, Renderer like, int[] subs, Matrix4x4 at)
            {
                if (go == null)
                {
                    go = new GameObject("[LR2 dropped magazine]") { layer = LR2Layers.Debris };
                    go.transform.SetPositionAndRotation(_mag.position, _mag.rotation);
                }
                var part = new GameObject("part") { layer = LR2Layers.Debris };
                part.transform.SetParent(go.transform, false);
                Vector3 p = at.GetColumn(3);
                part.transform.localPosition = Vector3.Scale(p, size);
                part.transform.localRotation = at.rotation;
                part.transform.localScale = Vector3.Scale(at.lossyScale, size);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var look = part.AddComponent<MeshRenderer>();
                var all = like.sharedMaterials;
                if (subs == null) look.sharedMaterials = all;
                else
                {
                    var mine = new Material[subs.Length];
                    for (int i = 0; i < subs.Length; i++) mine[i] = all[Mathf.Min(subs[i], all.Length - 1)];
                    look.sharedMaterials = mine;
                }
                if (like.HasPropertyBlock()) { like.GetPropertyBlock(s_block); look.SetPropertyBlock(s_block); }
                look.renderingLayerMask = like.renderingLayerMask;
                look.shadowCastingMode = ShadowCastingMode.On;
                look.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;     // small and moving: kept out of the ray traced passes
                look.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
                var b = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = at.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                    if (box.size == Vector3.zero && box.center == Vector3.zero) box = new Bounds(c, Vector3.zero); else box.Encapsulate(c);
                }
            }
        }

        /// <summary>The triangles of a gun's mesh that hang on the magazine, in the magazine's own space. Null = none, or the mesh cannot be read.</summary>
        private static Piece Cut(SkinnedMeshRenderer r, Transform mag)
        {
            var mesh = r.sharedMesh;
            if (mesh == null) return null;
            if (s_cut.TryGetValue(mesh, out var known)) return known;
            var bones = r.bones;
            var mine = new bool[bones.Length];
            bool any = false;
            for (int i = 0; i < bones.Length; i++) any |= mine[i] = bones[i] != null && bones[i].IsChildOf(mag);
            if (!any) return null;                              // not kept: another gun may use the mesh with other bones
            s_cut[mesh] = null;
            if (!mesh.isReadable) { Debug.LogWarning($"[LR2] MAG DROP: {mesh.name} cannot be read"); return null; }

            var weights = mesh.boneWeights;
            var v = mesh.vertices; var n = mesh.normals; var t = mesh.tangents; var uv = mesh.uv; var uv2 = mesh.uv2; var col = mesh.colors32;
            var bind = mesh.bindposes;
            var to = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) if (mine[i]) to[i] = bones[i] == mag ? bind[i] : mag.worldToLocalMatrix * bones[i].localToWorldMatrix * bind[i];
            var place = new Dictionary<int, int>();
            var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nt = new List<Vector4>(); var nu = new List<Vector2>(); var nu2 = new List<Vector2>(); var nc = new List<Color32>();
            var subs = new List<int>(); var tris = new List<List<int>>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                var tri = mesh.GetTriangles(s);
                List<int> to3 = null;
                for (int i = 0; i + 2 < tri.Length; i += 3)
                {
                    if (!mine[weights[tri[i]].boneIndex0] || !mine[weights[tri[i + 1]].boneIndex0] || !mine[weights[tri[i + 2]].boneIndex0]) continue;
                    to3 ??= new List<int>();
                    for (int k = 0; k < 3; k++)
                    {
                        int a = tri[i + k];
                        if (!place.TryGetValue(a, out int b))
                        {
                            place[a] = b = nv.Count;
                            var m = to[weights[a].boneIndex0];
                            nv.Add(m.MultiplyPoint3x4(v[a]));
                            if (n.Length == v.Length) nn.Add(m.MultiplyVector(n[a]).normalized);
                            if (t.Length == v.Length) { Vector3 d = m.MultiplyVector(t[a]).normalized; nt.Add(new Vector4(d.x, d.y, d.z, t[a].w)); }
                            if (uv.Length == v.Length) nu.Add(uv[a]);
                            if (uv2.Length == v.Length) nu2.Add(uv2[a]);
                            if (col.Length == v.Length) nc.Add(col[a]);
                        }
                        to3.Add(b);
                    }
                }
                if (to3 != null) { subs.Add(s); tris.Add(to3); }
            }
            if (subs.Count == 0) return null;
            var cut = new Mesh { name = mesh.name + " magazine", hideFlags = HideFlags.HideAndDontSave };
            if (nv.Count > 65000) cut.indexFormat = IndexFormat.UInt32;
            cut.SetVertices(nv);
            if (nn.Count > 0) cut.SetNormals(nn);
            if (nt.Count > 0) cut.SetTangents(nt);
            if (nu.Count > 0) cut.SetUVs(0, nu);
            if (nu2.Count > 0) cut.SetUVs(1, nu2);
            if (nc.Count > 0) cut.SetColors(nc);
            cut.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) cut.SetTriangles(tris[i], i);
            cut.RecalculateBounds();
            return s_cut[mesh] = new Piece { mesh = cut, subs = subs.ToArray(), at = Matrix4x4.identity };
        }
    }

    /// <summary>A magazine on its way down and on the floor: it sounds when it strikes, and goes when the look it borrowed is gone.</summary>
    [DefaultExecutionOrder(600)]        // after the drawn body (550)
    public sealed class LR2FallenMag : MonoBehaviour
    {
        private int _hits;
        private float _lastHit = -1f, _look;
        private Renderer[] _drawn;

        private Transform _from;                // the magazine of the gun whose drawn place it takes in the next frame
        private Vector3 _out, _carried, _spin;  // _out in the magazine's own space
        private Pose _place = Pose.identity;    // in the space of _from
        private int _since;

        private void Start() => _drawn ??= GetComponentsInChildren<Renderer>();

        /// <summary>Not seen and not falling until the next drawn pose of the gun is there; then it leaves the gun from that.</summary>
        public void Await(Transform mag, Vector3 away, Vector3 carried)
        {
            _from = mag;
            _since = Time.frameCount;
            _out = Quaternion.Inverse(mag.rotation) * away;
            _carried = carried;
            _drawn = GetComponentsInChildren<Renderer>();
            foreach (var r in _drawn) r.enabled = false;
            var rb = GetComponent<Rigidbody>();
            _spin = rb.angularVelocity;
            rb.isKinematic = true;
        }

        public void Await(Transform gun, Pose place, Vector3 away, Vector3 carried)
        {
            Await(gun, away, carried);
            _place = place;
            _out = Quaternion.Inverse(place.rotation) * _out;
        }

        private void LateUpdate()
        {
            if (_since == 0 || Time.frameCount == _since) return;
            _since = 0;
            var rb = GetComponent<Rigidbody>();
            if (_from != null)
            {
                transform.SetPositionAndRotation(_from.position + _from.rotation * _place.position, _from.rotation * _place.rotation);
                rb.position = transform.position; rb.rotation = transform.rotation;
            }
            foreach (var r in _drawn) if (r != null) r.enabled = true;
            rb.isKinematic = false;
            rb.linearVelocity = _carried + transform.rotation * _out;
            rb.angularVelocity = _spin;
        }

        private void Update()
        {
            if (Time.time < _look) return;
            _look = Time.time + 0.5f;
            foreach (var r in _drawn) if (r == null || r.sharedMaterial == null) { Destroy(gameObject); return; }     // never a pink one
        }

        private void OnCollisionEnter(Collision c)
        {
            float hard = c.relativeVelocity.magnitude;
            if (_hits >= 3 || hard < 0.7f || Time.time - _lastHit < 0.07f) return;
            _lastHit = Time.time;
            var lib = FoleyLibrary.Instance;
            if (lib != null) LR2Audio.PlayAt(lib.magDrop, transform.position, Mathf.Clamp(hard / 4.5f, 0.15f, 1f) * (_hits == 0 ? 1f : 0.45f), 0f, false, _hits == 0 ? 1f : 1.08f);
            _hits++;
        }
    }
}
