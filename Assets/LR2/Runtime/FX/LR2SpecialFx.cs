using System.Runtime.InteropServices;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// B429: the beams of the special weapons (laser, rail slug, arc) in one mesh, drawn with the tracers' own shader
    /// (a hot hairline with a narrow glow, never thinner than a pixel), and 8 pooled lights. No allocation per frame.
    /// The laser is a short pulse (white-hot thread inside a wider coloured glow, light at muzzle and hit, a glowing burn that
    /// cools), the rail slug leaves a straight trail that breaks up and fades, the arc forks, crawls on what it hits and flickers.
    /// </summary>
    [DefaultExecutionOrder(910)]
    public sealed class LR2SpecialFx : MonoBehaviour
    {
        private const int MaxBeams = 96;
        private const int MaxSegsPerBeam = 28;
        private const int MaxVerts = MaxBeams * MaxSegsPerBeam * 4;
        private const int MaxLights = 8;

        private enum BeamKind : byte { Laser = 0, Rail = 1, Arc = 2, Trail = 3, Burn = 4, Smoke = 5 }

        private struct Beam
        {
            public BeamKind kind;
            public Vector3 from, to;
            public float age, life, halfWidth, heat;
            public Color color;
            public int seed;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Vert
        {
            public Vector3 pos;     // middle of the ribbon, world
            public Vector3 along;
            public Vector4 tint;    // colour of the glow, light
            public Vector4 shape;   // metres along, side (-1, 1), half width of the hot part (m), cap
            public Vector4 burn;    // heat, seed, torn (-1 = whole), kind 0
        }

        private struct FlashLight
        {
            public Light light;
            public float age;
            public float life;
            public float peakIntensity;
            public bool flicker;
        }

        private static LR2SpecialFx s_instance;

        private readonly Beam[] _beams = new Beam[MaxBeams];
        private int _beamCount;
        private readonly Vert[] _verts = new Vert[MaxVerts];
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Material _material;
        private FlashLight[] _lights;
        private int _nextLight;
        private int _seedCounter = 1;
        // the looks only: its own generator, so no shot or bot sees a different dice roll
        private readonly System.Random _rng = new System.Random(4290);
        private float Range(float a, float b) => a + (b - a) * (float)_rng.NextDouble();
        private Vector3 Any() => new Vector3(Range(-1f, 1f), Range(-1f, 1f), Range(-1f, 1f));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_instance = null;

        private static LR2SpecialFx Ensure()
        {
            if (s_instance != null) return s_instance;
            var go = new GameObject("[LR2 SpecialFX]");
            s_instance = go.AddComponent<LR2SpecialFx>();
            return s_instance;
        }

        /// <summary>A short pulse: a white-hot thread in a coloured glow, light at both ends and a burn that glows on.</summary>
        public static void SpawnLaserBeam(Vector3 from, Vector3 to, bool friendly)
        {
            var fx = Ensure();
            if (fx._material == null) return;
            Color col = friendly ? new Color(0.16f, 0.68f, 1.0f) : new Color(1.0f, 0.12f, 0.05f);
            Vector3 way = (to - from).normalized;
            // a hairline with a hot core for some three frames, and a thin sheath of its colour a little longer
            fx.AddBeam(BeamKind.Laser, from, to, 0.085f, 0.0030f, 1.0f, col);
            fx.AddBeam(BeamKind.Laser, from, to, 0.060f, 0.0024f, 1.0f, col);
            fx.AddBeam(BeamKind.Laser, from, to, 0.13f, 0.0085f, 0.40f, col);
            fx.AddBeam(BeamKind.Laser, from, from + way * 0.07f, 0.08f, 0.007f, 0.75f, col);      // the bloom at the lens
            fx.Flash(from + way * 0.06f, col, 1100f, 4.0f, 0.11f);
            fx.Flash(Vector3.MoveTowards(to, from, 0.12f), col, 1800f, 3.6f, 0.14f);
            // the point where it strikes: small and white-hot, a few sparks off it and a thin wisp of smoke, on a man as on a wall
            Vector3 at = Vector3.MoveTowards(to, from, 0.035f), side = Vector3.Cross(way, Vector3.up).normalized * 0.004f;
            bool solid = Physics.CheckSphere(to, 0.04f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            fx.AddBeam(BeamKind.Burn, at - side, at + side, solid ? 0.9f : 0.14f, 0.0042f, 1.0f, new Color(1.0f, 0.62f, 0.25f));
            LR2TracerFx.MuzzleSparks(at, -way);
            fx.AddBeam(BeamKind.Smoke, at, at + new Vector3(fx.Range(-0.05f, 0.05f), fx.Range(0.22f, 0.34f), fx.Range(-0.05f, 0.05f)), 0.9f, 0.014f, 0f, new Color(0.9f, 0.9f, 0.9f));
        }

        /// <summary>The rail slug's line: a white thread for a moment, then the straight ionised trail that breaks up and fades.</summary>
        public static void SpawnRailBeam(Vector3 from, Vector3 to)
        {
            var fx = Ensure();
            if (fx._material == null) return;
            Color col = new Color(1.0f, 0.55f, 0.16f);
            fx.AddBeam(BeamKind.Rail, from, to, 0.11f, 0.0044f, 1.0f, new Color(0.72f, 0.82f, 1.0f));
            fx.AddBeam(BeamKind.Trail, from, to, 0.85f, 0.0065f, 0.56f, new Color(0.40f, 0.58f, 1.0f));
            fx.Flash(from, col, 2200f, 5.5f, 0.14f);
            fx.Flash(Vector3.MoveTowards(to, from, 0.15f), new Color(0.7f, 0.8f, 1f), 1800f, 3.6f, 0.16f);
        }

        /// <summary>A crackling arc: a thread that jumps to where it ends, forks off it, sparks that crawl there, a flickering light.</summary>
        public static void SpawnArcBolt(Vector3 from, Vector3 to, bool isChain)
        {
            var fx = Ensure();
            if (fx._material == null) return;
            Color col = new Color(0.26f, 0.48f, 1.0f);
            // thin and not white all through: brighter, it bloomed into one white blot with a streak across the view
            // a thin blue-white thread inside a faint wide glow of its own shape (the same seed), and a second, finer thread
            int own = fx._seedCounter++;
            fx.AddBeam(BeamKind.Arc, from, to, isChain ? 0.14f : 0.17f, isChain ? 0.0017f : 0.0023f, 0.78f, col, own);
            fx.AddBeam(BeamKind.Arc, from, to, isChain ? 0.14f : 0.17f, isChain ? 0.008f : 0.011f, 0.34f, col, own);
            fx.AddBeam(BeamKind.Arc, from, to, 0.11f, 0.0009f, 0.6f, col);
            Vector3 whole = to - from;
            float len = whole.magnitude;
            if (len < 0.05f) return;
            Vector3 way = whole / len;
            int forks = isChain ? 2 : 6;
            for (int i = 0; i < forks; i++)
            {
                Vector3 root = from + whole * fx.Range(0.2f, 0.92f);
                Vector3 off = (Vector3.ProjectOnPlane(fx.Any(), way).normalized + way * fx.Range(0.2f, 1.1f)).normalized;
                fx.AddBeam(BeamKind.Arc, root, root + off * (fx.Range(0.2f, 0.7f) * Mathf.Clamp01(0.3f + len / 5f)), fx.Range(0.07f, 0.14f), 0.0012f, 0.52f, col);
            }
            for (int i = 0; i < 3; i++)
                fx.AddBeam(BeamKind.Arc, to + fx.Any() * 0.05f, to + fx.Any() * 0.34f, fx.Range(0.09f, 0.2f), 0.0011f, 0.5f, col);
            fx.Flash(from + way * 0.08f, col, isChain ? 250f : 420f, 3.6f, 0.13f, true);
            fx.Flash(Vector3.MoveTowards(to, from, 0.12f), col, isChain ? 600f : 1300f, 4.2f, 0.18f, true);
            if (!isChain) fx.Flash(from + whole * 0.5f, col, 500f, 3.5f, 0.12f, true);
        }

        /// <summary>1 January: a spark of a hand's breadth at the gun itself (a cell pulled out, the prongs charged again).</summary>
        public static void SpawnSpark(Vector3 from, Vector3 to)
        {
            var fx = Ensure();
            if (fx._material == null) return;
            Color col = new Color(0.30f, 0.55f, 1.0f);
            int own = fx._seedCounter++;
            fx.AddBeam(BeamKind.Arc, from, to, 0.09f, 0.0011f, 0.75f, col, own);
            fx.AddBeam(BeamKind.Arc, from, to, 0.09f, 0.0045f, 0.30f, col, own);
            fx.AddBeam(BeamKind.Arc, from, to + fx.Any() * 0.015f, 0.06f, 0.0007f, 0.5f, col);
            fx.Flash((from + to) * 0.5f, col, 55f, 1.1f, 0.09f, true);
        }

        private void Awake()
        {
            var lib = LR2FxLibrary.Instance;
            if (lib != null && lib.tracer != null)
            {
                _material = new Material(lib.tracer) { name = "LR2 Beams (runtime)", hideFlags = HideFlags.HideAndDontSave };
                _material.SetVector("_NearFade", new Vector4(0.2f, 0.8f, 0f, 0f));
                _material.SetFloat("_Core", 46f);
                _material.SetFloat("_Halo", 3.2f);
                _material.SetFloat("_HaloSize", 6f);
                _material.SetFloat("_MinPixels", 0.6f);
                _material.SetFloat("_Boost", 1f);
            }

            _mesh = new Mesh { name = "LR2 Beams", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(MaxVerts,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4));
            var tris = new ushort[MaxVerts / 4 * 6];
            for (int q = 0, t = 0; q < MaxVerts; q += 4)
            {
                tris[t++] = (ushort)q; tris[t++] = (ushort)(q + 1); tris[t++] = (ushort)(q + 2);
                tris[t++] = (ushort)q; tris[t++] = (ushort)(q + 2); tris[t++] = (ushort)(q + 3);
            }
            _mesh.SetIndexBufferParams(tris.Length, IndexFormat.UInt16);
            _mesh.SetIndexBufferData(tris, 0, 0, tris.Length);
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

            _lights = new FlashLight[MaxLights];
            for (int i = 0; i < MaxLights; i++)
            {
                var lgo = new GameObject($"[LR2 SpecialFX Light {i}]");
                lgo.transform.SetParent(transform, false);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.lightUnit = LightUnit.Lumen;
                l.intensity = 0f;
                l.enabled = false;
                lgo.AddComponent<HDAdditionalLightData>();
                _lights[i].light = l;
            }
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
            if (s_instance == this) s_instance = null;
        }

        private void AddBeam(BeamKind kind, Vector3 from, Vector3 to, float life, float halfWidth, float heat, Color col, int seed = -1)
        {
            if (_beamCount >= MaxBeams) _beams[0] = _beams[--_beamCount];
            _beams[_beamCount++] = new Beam { kind = kind, from = from, to = to, life = life, halfWidth = halfWidth, heat = heat, color = col, seed = seed >= 0 ? seed : _seedCounter++ };
        }

        private void Flash(Vector3 pos, Color col, float lumens, float range, float life, bool flicker = false)
        {
            if (_lights == null) return;
            ref var slot = ref _lights[_nextLight];
            _nextLight = (_nextLight + 1) % MaxLights;
            slot.light.transform.position = pos;
            slot.light.color = col;
            slot.light.range = range;
            slot.light.intensity = lumens;
            slot.light.enabled = true;
            slot.age = 0f;
            slot.life = life;
            slot.peakIntensity = lumens;
            slot.flicker = flicker;
        }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            UpdateLights(dt);

            if (_beamCount == 0)
            {
                if (_renderer.enabled) _renderer.enabled = false;
                return;
            }

            int n = 0;
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            for (int i = _beamCount - 1; i >= 0; i--)
            {
                ref var b = ref _beams[i];
                // a new beam is drawn once before it ages, whatever the frame time
                if (b.age >= b.life) { _beams[i] = _beams[--_beamCount]; continue; }
                float k = 1f - b.age / b.life;
                b.age += dt;

                Vector3 delta = b.to - b.from;
                float len = delta.magnitude;
                if (len < 0.05f) continue;
                Vector3 dir = delta / len;
                Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 up = Vector3.Cross(dir, side);
                float gone = 1f - k;
                bool arc = b.kind == BeamKind.Arc, trail = b.kind == BeamKind.Trail, smoke = b.kind == BeamKind.Smoke;
                int segs = arc ? Mathf.Clamp((int)(len / 0.17f) + 7, 9, MaxSegsPerBeam) : smoke ? 5 : trail ? Mathf.Clamp((int)(len / 0.5f), 4, MaxSegsPerBeam) : 1;
                // the laser holds its light and goes; the others die away more gently at the end
                float light = b.kind == BeamKind.Laser ? k : trail ? k : k * k;
                Color c = b.color;
                float heat = b.heat;
                var burn = new Vector4(heat, b.seed * 0.37f % 1f, -1f, 0f);
                if (trail) { burn.z = Mathf.Lerp(-0.35f, 0.92f, gone); burn.w = 1f; }      // it comes apart in pieces
                if (b.kind == BeamKind.Burn)
                {
                    // the spot cools from orange to a dull red
                    light = Mathf.Sqrt(k);
                    c = Color.Lerp(new Color(0.55f, 0.04f, 0.01f), b.color, k * k);
                    burn.x = heat * Mathf.Lerp(0.3f, 1f, k * k);
                    burn.w = 1f;
                }
                if (smoke)
                {
                    // the tracers' shader draws it as smoke (w = 2): lit by the place, its age in x
                    light = 0.5f * k * Mathf.Clamp01(gone * 6f);
                    burn = new Vector4(gone * b.life, b.seed * 0.37f % 1f, -1f, 2f);
                }
                // the arc takes a new shape every frame, and flickers
                int shape = b.seed * 31 + Time.frameCount;
                if (arc) light *= 0.55f + 0.45f * Jag(shape, 99);
                var tint = new Vector4(c.r, c.g, c.b, light);

                Vector3 prev = b.from;
                float metres = 0f;
                for (int s = 1; s <= segs && n + 4 <= MaxVerts; s++)
                {
                    float u = s / (float)segs;
                    // short kinks by the muzzle, where the eye is close enough to see them
                    if (arc) u = Mathf.Lerp(u, u * u, 0.6f);
                    Vector3 cur = b.from + delta * u;
                    if (s <= segs && smoke)
                        cur += (side * (Jag(b.seed, s) - 0.5f) + up * (Jag(b.seed + 57, s) - 0.5f)) * (0.07f * u * (0.4f + gone)) + Vector3.up * (0.12f * gone * u);
                    else if (s < segs && trail)
                    {
                        // still straight, but the hot air curls a little more as it ages
                        float curl = 0.004f + 0.075f * gone * Mathf.Clamp01(u * len / 3f);
                        cur += (side * (Jag(b.seed, s) - 0.5f) + up * (Jag(b.seed + 57, s) - 0.5f)) * (2f * curl) + Vector3.up * (0.05f * gone * gone);
                    }
                    else if (s < segs)
                    {
                        // short forks are as crooked for their length as the long thread
                        float reach = Mathf.Min(0.085f, len * Mathf.Min(u, 1f - u) * (len < 1f ? 0.45f : 0.18f));
                        cur += (side * (Jag(shape, s) - 0.5f) + up * (Jag(shape + 57, s) - 0.5f)) * (2f * reach);
                    }
                    Vector3 along = (cur - prev).normalized;
                    float next = metres + Vector3.Distance(prev, cur);
                    var v = new Vert { pos = prev, along = along, tint = tint, burn = burn };
                    v.shape = new Vector4(metres, -1f, b.halfWidth, -0.4f); _verts[n++] = v;
                    v.shape = new Vector4(metres, 1f, b.halfWidth, -0.4f); _verts[n++] = v;
                    v.pos = cur;
                    v.shape = new Vector4(next, 1f, b.halfWidth, 0.4f); _verts[n++] = v;
                    v.shape = new Vector4(next, -1f, b.halfWidth, 0.4f); _verts[n++] = v;
                    lo = Vector3.Min(lo, Vector3.Min(prev, cur));
                    hi = Vector3.Max(hi, Vector3.Max(prev, cur));
                    prev = cur;
                    metres = next;
                }
            }

            if (n == 0) { _renderer.enabled = false; return; }

            const MeshUpdateFlags keep = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            _mesh.SetVertexBufferData(_verts, 0, 0, n, 0, keep);
            _mesh.subMeshCount = 1;
            _mesh.SetSubMesh(0, new SubMeshDescriptor(0, n / 4 * 6), keep);
            var bounds = new Bounds((lo + hi) * 0.5f, hi - lo + Vector3.one);
            _mesh.bounds = bounds;
            _renderer.enabled = true;
        }

        private static float Jag(int a, int b) => Mathf.Repeat(Mathf.Sin(a * 12.9898f + b * 78.233f) * 43758.5453f, 1f);

        private void UpdateLights(float dt)
        {
            if (_lights == null) return;
            for (int i = 0; i < _lights.Length; i++)
            {
                if (!_lights[i].light.enabled) continue;
                _lights[i].age += dt;
                float k = 1f - Mathf.Clamp01(_lights[i].age / Mathf.Max(0.01f, _lights[i].life));
                if (k <= 0.001f) _lights[i].light.enabled = false;
                else _lights[i].light.intensity = _lights[i].peakIntensity * k * k * (_lights[i].flicker ? Range(0.3f, 1.25f) : 1f);
            }
        }
    }
}
