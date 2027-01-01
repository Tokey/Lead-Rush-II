using LR2.Combat;
using LR2.Core;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B306 (user 12-18 16:05: "The rain droplets need to react like this with the ground. So needs more work.", with a photo of
    /// heavy rain on paving, and 16:08: "Or find better than these, or make ones better than these"): splashes where the rain meets
    /// the ground, drawn by <c>Hidden/LR2/RainImpacts</c>. The old way threw a few soft particles at random spots (60 to 340 a
    /// second); this one keeps about one splash per few thousand pixels of wet ground in view at every distance.
    ///
    /// The CPU part is a cache of rays straight down: three tiers of 64 x 64 cells (10 cm, 30 cm and 90 cm) around the camera,
    /// each cell with the height, the slope and the kind of ground the rain reaches there (none under a roof, none on steep
    /// faces, soft on dirt, water on water). The windows move with the camera; only the cells that come in are cast again, in
    /// batches on the worker threads (<see cref="RaycastCommand"/>), nearest first. A broken prop asks for its cells again
    /// (<see cref="Invalidate"/>), and 96 cells a frame are cast again in turn, so nothing stays in the air for long.
    ///
    /// Live play: on with the new look. Automated runs: only with <c>-lr2RainImpacts</c>; <c>-lr2NoRainImpacts</c> turns it off.
    /// hud65: rings on the film of water (flat quads on the ground, own count and cycle of about 0.45 s) in the near and middle
    /// tiers; with them the wet ground looks busy as in the photo, where the splashes alone read as scattered marks.
    /// Tuning: <c>-lr2ImpactPx</c> (screen pixels per splash, 1600), <c>-lr2ImpactSize</c> (1), <c>-lr2ImpactGain</c> (1),
    /// <c>-lr2RingPx</c> (screen pixels per ring, 700; 0 turns the rings off), <c>-lr2RingGain</c> (1).
    /// </summary>
    public sealed class LR2RainImpacts : MonoBehaviour
    {
        public const string OffFlag = "-lr2NoRainImpacts";
        private const int N = 64, Tiers = 3, Texels = N * N * Tiers;
        private static readonly float[] CellSize = { 0.10f, 0.30f, 0.90f };
        private static readonly float[] Inner = { 0f, 3.0f, 9.4f };
        private static readonly float[] Outer = { 3.0f, 9.4f, 28f };
        private static readonly float[] FadeFrom = { 2.999f, 9.399f, 23f };
        private static readonly int[] Quads = { 9000, 12000, 4000 };
        private static readonly int[] RingQuads = { 7000, 9000, 0 };
        private const float CycleMean = 0.14f, LifeShare = 0.72f, RingCycle = 0.45f, RingShare = 0.9f;

        private static bool? s_enabled;
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag(OffFlag) && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
            && (!LR2RunFlags.IsAutomatedRun || (LR2RunFlags.HasFlag("-lr2RainImpacts") && LR2RunFlags.HasFlag("-lr2Look")));

        /// <summary>True while the splashes are drawn: the weather then leaves out its own few splash particles.</summary>
        public static bool Active => _instance != null && _instance._renderer != null;
        /// <summary>A map built at load: its pictures are merged into meshes of their own, so the colliders under this hold no renderer.
        /// They count as drawn, and its open water, which lies on the water layer, takes rings like a puddle.</summary>
        public static Transform MergedMap;
        /// <summary>Picture runs: the cache follows this point instead of the view (a camera moved for one frame only).</summary>
        public static Vector3? FocusOverride;
        /// <summary>Picture runs: false hides the splashes for a comparison picture.</summary>
        public static bool Show = true;

        private static LR2RainImpacts _instance;
        // side by side the right eye has a cache and a renderer of its own, each shown to its own camera only (LR2.Game.SideBySideView)
        private static LR2RainImpacts _right;
        private MaterialPropertyBlock _own;      // the right one's numbers; the first writes them for every shader, as before
        private bool _meshBorrowed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Show = true; FocusOverride = null; MergedMap = null; _instance = _right = null; }

        /// <summary>Called before each of the two cameras of the side by side view is culled.</summary>
        internal static void ShowTo(bool rightEye)
        {
            if (_right == null || _instance == null) return;
            _instance._renderer.forceRenderingOff = rightEye;
            _right._renderer.forceRenderingOff = !rightEye;
        }

        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Material _material;
        private Texture2D _cache;
        private readonly Color[] _px = new Color[Texels];
        private readonly int[] _heldX = new int[N * Tiers], _heldZ = new int[N * Tiers];
        private readonly Vector2Int[] _win = new Vector2Int[Tiers];
        private readonly byte[] _queued = new byte[Texels];
        private readonly int[] _queue = new int[Texels];
        private int _qHead, _qCount, _roll;
        private bool _dirty;
        private NativeArray<RaycastCommand> _cmds;
        private NativeArray<RaycastHit> _hits;
        private readonly int[] _cmdTexel = new int[MaxRays];
        private JobHandle _job;
        private int _jobCount;
        private const int MaxRays = 2048;
        private float _density, _rays, _valid;

        private static readonly int IdTier = Shader.PropertyToID("_LR2RI_Tier"), IdRange = Shader.PropertyToID("_LR2RI_Range"),
            IdWin = Shader.PropertyToID("_LR2RI_Win"), IdA = Shader.PropertyToID("_LR2RI_A"), IdCol = Shader.PropertyToID("_LR2RI_Col"),
            IdCache = Shader.PropertyToID("_LR2RI_Cache"), IdRing = Shader.PropertyToID("_LR2RI_Ring"),
            IdRingCap = Shader.PropertyToID("_LR2RI_RingCap");
        private Vector4 _ringCap;
        private float _ringDensity;
        private readonly Vector4[] _tierV = new Vector4[Tiers], _rangeV = new Vector4[Tiers], _winV = new Vector4[Tiers];

        /// <summary>Called by the weather in every frame. <paramref name="lit"/> is the weather's brightness of the rain (storm dimmer and flash).</summary>
        public static void Tick(Camera cam, float rain, float wetness, float lit)
        {
            if (!Enabled) return;
            var other = LR2.Game.SideBySideView.RightCamera;
            if (_instance == null)
            {
                // side by side they are made behind the loading curtain, whether it rains then or not: 40 ms of work
                if ((rain < 0.05f && other == null) || cam == null) return;
                var shader = Resources.Load<Shader>("LR2/LR2_RainImpacts");
                if (shader == null || !shader.isSupported) { Debug.LogWarning("[LR2] B306 rain splashes: shader Hidden/LR2/RainImpacts missing or not supported"); s_enabled = false; return; }
                var go = new GameObject("[LR2 Rain Impacts]");
                _instance = go.AddComponent<LR2RainImpacts>();
                _instance.Build(shader);
            }
            _instance.Step(cam, rain, wetness, lit);
            if (other == null) return;
            if (_right == null)
            {
                _right = new GameObject("[LR2 Rain Impacts, right half]").AddComponent<LR2RainImpacts>();
                _right._own = new MaterialPropertyBlock();
                _right.Build(_instance._material.shader);
            }
            _right.Step(other, rain, wetness, lit);
        }

        /// <summary>A prop broke or a crater formed: the cells under these bounds are cast again.</summary>
        public static void Invalidate(Bounds b)
        {
            LR2RunOff.Invalidate(b);   // what dripped or ran there goes with it
            if (_instance == null) return;
            _instance.QueueBounds(b);
            if (_right != null) _right.QueueBounds(b);
        }

        public static string Describe()
        {
            if (!Enabled) return "rain splashes off";
            if (_instance == null) return "rain splashes not made yet";
            var i = _instance;
            return System.FormattableString.Invariant($"rain splashes drawn {i._renderer.enabled}, density factor {i._density:0}, rings {i._ringDensity:0}, valid cells {i._valid:P0}, rays last frame {i._rays:0}, waiting {i._qCount}");
        }

        // the run's options, read once: reading the command line in every frame makes garbage
        private float _optPx, _optRingPx, _optRingGain, _optSize, _optGain;

        private void Build(Shader shader)
        {
            _optPx = Mathf.Max(500f, LR2RunFlags.Number("-lr2ImpactPx", 1600f));
            _optRingPx = LR2RunFlags.Number("-lr2RingPx", 700f);
            _optRingGain = Mathf.Clamp(LR2RunFlags.Number("-lr2RingGain", 1f), 0f, 8f);
            _optSize = Mathf.Clamp(LR2RunFlags.Number("-lr2ImpactSize", 1f), 0.3f, 3f);
            _optGain = Mathf.Clamp(LR2RunFlags.Number("-lr2ImpactGain", 1f), 0f, 8f);
            _material = new Material(shader) { name = "LR2 Rain Impacts (runtime)", hideFlags = HideFlags.HideAndDontSave };
            _cache = new Texture2D(N, N * Tiers, TextureFormat.RGBAFloat, false, true)
            { name = "LR2 Rain Impact Cache", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            _cache.SetPixels(_px);
            _cache.Apply(false);
            _cmds = new NativeArray<RaycastCommand>(MaxRays, Allocator.Persistent);
            _hits = new NativeArray<RaycastHit>(MaxRays, Allocator.Persistent);
            for (int i = 0; i < _heldX.Length; i++) { _heldX[i] = int.MinValue; _heldZ[i] = int.MinValue; }

            int splashes = Quads[0] + Quads[1] + Quads[2];
            int total = splashes + RingQuads[0] + RingQuads[1] + RingQuads[2];
            _meshBorrowed = _instance != null && _instance != this && _instance._mesh != null;
            if (_meshBorrowed) _mesh = _instance._mesh;
            else _mesh = MakeMesh(total);

            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            _renderer.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            _renderer.enabled = false;

            for (int t = 0; t < Tiers; t++)
            {
                float tile = CellSize[t] * N;
                _tierV[t] = new Vector4(tile, CellSize[t], Quads[t] * LifeShare / (tile * tile), CycleMean);
                _rangeV[t] = new Vector4(Inner[t], Outer[t], FadeFrom[t], 0f);
                _ringCap[t] = Mathf.Max(1e-3f, RingQuads[t] * RingShare / (tile * tile));
            }
            Debug.Log(System.FormattableString.Invariant($"[LR2] B306 rain splashes made: {splashes} splash quads and {total - splashes} ring quads, cache {N}x{N * Tiers}, cells {CellSize[0]}/{CellSize[1]}/{CellSize[2]} m"));
        }

        private static Mesh MakeMesh(int total)
        {
            var verts = new Vector3[total * 4];
            var uv0 = new Vector4[total * 4];
            var uv1 = new Vector4[total * 4];
            var idx = new int[total * 6];
            var rng = new System.Random(3060421);
            int q = 0;
            for (int ring = 0; ring < 2; ring++)
            for (int t = 0; t < Tiers; t++)
                for (int n = 0; n < (ring == 0 ? Quads[t] : RingQuads[t]); n++, q++)
                {
                    float phase = (float)rng.NextDouble(), per = (float)rng.NextDouble();
                    for (int c = 0; c < 4; c++)
                    {
                        uv0[q * 4 + c] = new Vector4(c == 0 || c == 3 ? -1f : 1f, c >= 2 ? 1f : 0f, phase, per);
                        uv1[q * 4 + c] = new Vector4(t, q, ring, 0f);
                    }
                    idx[q * 6 + 0] = q * 4; idx[q * 6 + 1] = q * 4 + 1; idx[q * 6 + 2] = q * 4 + 2;
                    idx[q * 6 + 3] = q * 4; idx[q * 6 + 4] = q * 4 + 2; idx[q * 6 + 5] = q * 4 + 3;
                }
            var mesh = new Mesh { name = "LR2 Rain Impacts", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = verts;
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetTriangles(idx, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200f);   // the object follows the camera; the shader places every quad
            return mesh;
        }

        private void Step(Camera cam, float rain, float wetness, float lit)
        {
            FinishRays();
            bool on = Show && cam != null && rain > 0.04f;
            if (!on) { _renderer.enabled = false; return; }
            Vector3 at = FocusOverride ?? cam.transform.position;
            transform.position = at;

            for (int t = 0; t < Tiers; t++) MoveWindow(t, at);
            // rolling re-cast: what changed without telling (a door, a body of a vehicle) is right again within a few seconds
            for (int i = 0; i < 96; i++) { Enqueue(_roll); _roll = (_roll + 1) % Texels; }
            StartRays(at);

            if (_dirty)
            {
                _cache.SetPixels(_px);
                _cache.Apply(false);
                _dirty = false;
            }

            // how many splashes: rain, a floor of 0.4 on dry ground (splashes are there from the first drop, crisp once a film forms)
            float rainK = Mathf.Pow(Mathf.Clamp01((rain - 0.08f) / 0.9f), 1.2f);
            float wetK = Mathf.Lerp(0.4f, 1f, Mathf.SmoothStep(0f, 1f, wetness / 0.5f));
            float f = cam.pixelHeight / (2f * Mathf.Tan(0.5f * cam.fieldOfView * Mathf.Deg2Rad));
            float pxPer = _optPx;
            _density = f * f / pxPer * rainK * wetK;
            // rings need a film of water: none on dry ground, all once the ground is soaked
            float ringPx = _optRingPx;
            _ringDensity = ringPx > 0f ? f * f / Mathf.Max(150f, ringPx) * rainK * Mathf.SmoothStep(0f, 1f, (wetness - 0.15f) / 0.45f) : 0f;
            float ringGain = _optRingGain;
            float size = _optSize;
            // rings of a raindrop are a few centimetres across and hardly there
            float ringSize = size, ringLight = 0.26f;
            if (LR2.FX.LR2RealFx.Rings) { ringSize *= 0.55f; ringLight = 0.11f; HideRipples(); }
            float fog = 1f / Mathf.Lerp(90f, 38f, rain);
            float gain = _optGain;
            float k = 1.25f * lit * gain;

            for (int t = 0; t < Tiers; t++) _winV[t] = new Vector4(_win[t].x, _win[t].y, 0f, 0f);
            if (_own != null)
            {
                _own.SetVectorArray(IdTier, _tierV);
                _own.SetVectorArray(IdRange, _rangeV);
                _own.SetVectorArray(IdWin, _winV);
                _own.SetVector(IdA, new Vector4(Time.time, _density, size, fog));
                _own.SetVector(IdCol, new Vector4(0.886f * k, 0.94f * k, 1.0f * k, 0.6f));
                _own.SetTexture(IdCache, _cache);
                _own.SetVector(IdRing, new Vector4(_ringDensity, RingCycle, ringSize, ringLight * ringGain));
                _own.SetVector(IdRingCap, _ringCap);
                _renderer.SetPropertyBlock(_own);
                _renderer.enabled = rainK > 0f;
                return;
            }
            Shader.SetGlobalVectorArray(IdTier, _tierV);
            Shader.SetGlobalVectorArray(IdRange, _rangeV);
            Shader.SetGlobalVectorArray(IdWin, _winV);
            Shader.SetGlobalVector(IdA, new Vector4(Time.time, _density, size, fog));
            Shader.SetGlobalVector(IdCol, new Vector4(0.886f * k, 0.94f * k, 1.0f * k, 0.6f));
            Shader.SetGlobalTexture(IdCache, _cache);
            Shader.SetGlobalVector(IdRing, new Vector4(_ringDensity, RingCycle, ringSize, ringLight * ringGain));
            Shader.SetGlobalVector(IdRingCap, _ringCap);
            _renderer.enabled = rainK > 0f;
        }

        private bool _ripplesLooked;

        // the weather's own ripple pictures are half a metre across and lie on every surface; these rings take their place
        private void HideRipples()
        {
            if (_ripplesLooked) return;
            var go = GameObject.Find("RainPuddleRipples_Runtime");
            if (go == null) return;
            _ripplesLooked = true;
            if (go.TryGetComponent(out ParticleSystemRenderer r)) r.enabled = false;
        }

        private void MoveWindow(int t, Vector3 at)
        {
            float cell = CellSize[t];
            var min = new Vector2Int(Mathf.FloorToInt(at.x / cell) - N / 2, Mathf.FloorToInt(at.z / cell) - N / 2);
            if (min == _win[t] && _heldX[t * N] != int.MinValue) return;
            _win[t] = min;
            for (int i = 0; i < N; i++)
            {
                int wantX = min.x + ((i - min.x) & (N - 1));
                if (_heldX[t * N + i] != wantX)
                {
                    _heldX[t * N + i] = wantX;
                    for (int j = 0; j < N; j++) Forget(t, i, j);
                }
                int wantZ = min.y + ((i - min.y) & (N - 1));
                if (_heldZ[t * N + i] != wantZ)
                {
                    _heldZ[t * N + i] = wantZ;
                    for (int j = 0; j < N; j++) Forget(t, j, i);
                }
            }
        }

        private void Forget(int t, int tx, int tz)
        {
            int texel = (t * N + tz) * N + tx;
            if (_px[texel].a != 0f) { _px[texel] = default; _dirty = true; }
            Enqueue(texel);
        }

        private void Enqueue(int texel)
        {
            if (_queued[texel] != 0 || _qCount >= Texels) return;
            _queued[texel] = 1;
            _queue[(_qHead + _qCount) % Texels] = texel;
            _qCount++;
        }

        private void QueueBounds(Bounds b)
        {
            for (int t = 0; t < Tiers; t++)
            {
                float cell = CellSize[t];
                int x0 = Mathf.FloorToInt((b.min.x - cell) / cell), x1 = Mathf.FloorToInt((b.max.x + cell) / cell);
                int z0 = Mathf.FloorToInt((b.min.z - cell) / cell), z1 = Mathf.FloorToInt((b.max.z + cell) / cell);
                for (int x = Mathf.Max(x0, _win[t].x); x <= Mathf.Min(x1, _win[t].x + N - 1); x++)
                    for (int z = Mathf.Max(z0, _win[t].y); z <= Mathf.Min(z1, _win[t].y + N - 1); z++)
                        Enqueue((t * N + (z & (N - 1))) * N + (x & (N - 1)));
            }
        }

        private void StartRays(Vector3 at)
        {
            // the near tier first: what comes in at the edges of the far tiers can wait a frame or two
            int budget = MaxRays, n = 0;
            float top = at.y + 40f;
            var query = new QueryParameters(MergedMap != null ? LR2Layers.GroundMask : LR2Layers.EnvironmentMask, false, QueryTriggerInteraction.Ignore, false);
            while (_qCount > 0 && n < budget)
            {
                int texel = _queue[_qHead];
                _qHead = (_qHead + 1) % Texels;
                _qCount--;
                _queued[texel] = 0;
                int t = texel / (N * N), tz = (texel / N) % N, tx = texel % N;
                float cell = CellSize[t];
                float x = (_heldX[t * N + tx] + 0.5f) * cell, z = (_heldZ[t * N + tz] + 0.5f) * cell;
                _cmds[n] = new RaycastCommand(new Vector3(x, top, z), Vector3.down, query, 120f);
                _cmdTexel[n] = texel;
                n++;
            }
            _jobCount = n;
            _rays = n;
            if (n > 0) _job = RaycastCommand.ScheduleBatch(_cmds.GetSubArray(0, n), _hits.GetSubArray(0, n), 64, 1);
        }

        private void FinishRays()
        {
            if (_jobCount == 0) return;
            _job.Complete();
            int valid = 0;
            for (int i = 0; i < _jobCount; i++)
            {
                var h = _hits[i];
                int texel = _cmdTexel[i];
                Color c = default;
                var col = h.collider;
                if (col != null && h.normal.y >= 0.65f)
                {
                    float kind = 1f;
                    if (col != null)
                    {
                        var s = SurfaceDetector.Detect(col);
                        kind = s == SurfaceType.Water ? 3f : s == SurfaceType.Dirt || s == SurfaceType.Fabric ? 2f : 1f;
                    }
                    if (LR2.FX.LR2RealFx.Rings)
                    {
                        // nothing where nothing is seen: some colliders in the sky have no picture, and rings hung on them
                        if (!Seen(col)) kind = 0f;
                        // standing water: the puddles that are laid, else level hard floor where the low-spot noise says so
                        else if (kind == 1f && h.normal.y > 0.97f && Puddle(h.point)) kind = 1.25f;
                        else if (kind == 3f && MergedMap != null) kind = 1.25f;
                    }
                    // the old look rings every level hard floor; the shader takes its rings from this class
                    else if (kind == 1f && h.normal.y > 0.97f) kind = 1.25f;
                    if (kind > 0f)
                    {
                        c = new Color(h.point.y, h.normal.x, h.normal.z, kind);
                        valid++;
                    }
                }
                if (_px[texel] != c) { _px[texel] = c; _dirty = true; }
            }
            _valid = Mathf.Lerp(_valid, (float)valid / _jobCount, 0.2f);
            _jobCount = 0;
        }

        private LR2Puddles _puddlesFrom;
        private DecalProjector[] _puddles = System.Array.Empty<DecalProjector>();

        private bool Puddle(Vector3 p)
        {
            var laid = LR2Puddles.Instance;
            if (laid != null)
            {
                if (laid != _puddlesFrom) { _puddlesFrom = laid; _puddles = laid.GetComponentsInChildren<DecalProjector>(true); }
                foreach (var d in _puddles)
                {
                    if (d == null) continue;
                    Vector3 to = p - d.transform.position;
                    if (Mathf.Abs(to.y) > 0.3f) continue;
                    // inside the water of the decal: its middle 70 %, the rim of the picture is thin
                    float u = Vector3.Dot(to, d.transform.right) / (0.35f * d.size.x), v = Vector3.Dot(to, d.transform.up) / (0.35f * d.size.y);
                    if (u * u + v * v < 1f) return true;
                }
                return false;
            }
            return Mathf.PerlinNoise(p.x * 0.55f + 41.3f, p.z * 0.55f + 17.9f) + 0.25f * Mathf.PerlinNoise(p.x * 1.9f, p.z * 1.9f) > 0.76f;
        }

        // whether a collider belongs to something that is drawn, asked once per collider
        private readonly System.Collections.Generic.Dictionary<Collider, bool> _seen = new System.Collections.Generic.Dictionary<Collider, bool>(512);

        private static readonly System.Collections.Generic.List<Renderer> s_parts = new System.Collections.Generic.List<Renderer>(16);

        private bool Seen(Collider c)
        {
            if (_seen.TryGetValue(c, out bool yes)) return yes;
            if (_seen.Count > 4000) _seen.Clear();      // colliders of maps long left
            yes = c is TerrainCollider || MergedMap != null && c.transform.IsChildOf(MergedMap) || Drawn(c.GetComponentInParent<Renderer>());
            if (!yes)
            {
                // every child: the drawing of a piece may be a child of an original that is switched off
                c.GetComponentsInChildren(false, s_parts);
                for (int i = 0; i < s_parts.Count && !yes; i++) yes = Drawn(s_parts[i]);
                s_parts.Clear();
            }
            _seen[c] = yes;
            return yes;
        }

        private static bool Drawn(Renderer r) => r != null && r.enabled && !(r is ParticleSystemRenderer);

        private void OnDestroy()
        {
            if (_jobCount > 0) _job.Complete();
            if (_cmds.IsCreated) _cmds.Dispose();
            if (_hits.IsCreated) _hits.Dispose();
            if (_mesh != null && !_meshBorrowed) Destroy(_mesh);
            if (_material != null) Destroy(_material);
            if (_cache != null) Destroy(_cache);
            if (_instance == this) _instance = null;
            if (_right == this) _right = null;
        }
    }
}
