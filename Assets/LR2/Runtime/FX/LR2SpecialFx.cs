using System.Runtime.InteropServices;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// B429: the beams of the special weapons (laser, rail slug, arc) in one mesh, drawn with the tracers' own shader
    /// (a hot hairline with a narrow glow, never thinner than a pixel), and 4 pooled lights. No allocation per frame.
    /// </summary>
    [DefaultExecutionOrder(910)]
    public sealed class LR2SpecialFx : MonoBehaviour
    {
        private const int MaxBeams = 48;
        private const int MaxSegsPerBeam = 28;
        private const int MaxVerts = MaxBeams * MaxSegsPerBeam * 4;
        private const int MaxLights = 4;

        private enum BeamKind : byte { Laser = 0, Rail = 1, Arc = 2 }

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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_instance = null;

        private static LR2SpecialFx Ensure()
        {
            if (s_instance != null) return s_instance;
            var go = new GameObject("[LR2 SpecialFX]");
            s_instance = go.AddComponent<LR2SpecialFx>();
            return s_instance;
        }

        /// <summary>A short hot hairline, gone in a tenth of a second.</summary>
        public static void SpawnLaserBeam(Vector3 from, Vector3 to, bool friendly)
        {
            var fx = Ensure();
            if (fx._material == null) return;
            Color col = friendly ? new Color(0.20f, 0.75f, 1.0f) : new Color(1.0f, 0.16f, 0.07f);
            fx.AddBeam(BeamKind.Laser, from, to, 0.10f, 0.0052f, 0.70f, col);
            fx.Flash(Vector3.MoveTowards(to, from, 0.08f), col, 260f, 2.6f, 0.09f);
        }

        /// <summary>The rail slug's line: a white thread inside an amber one, a quarter of a second.</summary>
        public static void SpawnRailBeam(Vector3 from, Vector3 to)
        {
            var fx = Ensure();
            if (fx._material == null) return;
            Color col = new Color(1.0f, 0.55f, 0.16f);
            fx.AddBeam(BeamKind.Rail, from, to, 0.30f, 0.0045f, 0.45f, col);
            fx.AddBeam(BeamKind.Rail, from, to, 0.09f, 0.0050f, 1.0f, col);
            fx.Flash(from, col, 1400f, 5.0f, 0.14f);
            fx.Flash(Vector3.MoveTowards(to, from, 0.1f), col, 700f, 3.2f, 0.14f);
        }

        /// <summary>A crackling arc: one thread and two finer strays.</summary>
        public static void SpawnArcBolt(Vector3 from, Vector3 to, bool isChain)
        {
            var fx = Ensure();
            if (fx._material == null) return;
            Color col = new Color(0.30f, 0.55f, 1.0f);
            fx.AddBeam(BeamKind.Arc, from, to, isChain ? 0.10f : 0.12f, isChain ? 0.0032f : 0.0048f, 0.8f, col);
            fx.AddBeam(BeamKind.Arc, from, to, 0.07f, 0.0012f, 0.6f, col);
            if (!isChain) fx.AddBeam(BeamKind.Arc, from, Vector3.Lerp(from, to, 0.7f), 0.05f, 0.0010f, 0.55f, col);
            fx.Flash(Vector3.MoveTowards(to, from, 0.1f), col, isChain ? 300f : 600f, 3.6f, 0.09f);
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

        private void AddBeam(BeamKind kind, Vector3 from, Vector3 to, float life, float halfWidth, float heat, Color col)
        {
            if (_beamCount >= MaxBeams) _beams[0] = _beams[--_beamCount];
            _beams[_beamCount++] = new Beam { kind = kind, from = from, to = to, life = life, halfWidth = halfWidth, heat = heat, color = col, seed = _seedCounter++ };
        }

        private void Flash(Vector3 pos, Color col, float lumens, float range, float life)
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
                int segs = b.kind == BeamKind.Arc ? Mathf.Clamp((int)(len / 0.3f) + 6, 8, MaxSegsPerBeam) : 1;
                // the laser holds its light and goes; the others die away more gently at the end
                var tint = new Vector4(b.color.r, b.color.g, b.color.b, b.kind == BeamKind.Laser ? k : k * k);
                var burn = new Vector4(b.heat, b.seed * 0.37f % 1f, -1f, 0f);
                // the arc takes a new shape some thirty times a second
                int shape = b.seed * 31 + (int)(b.age * 32f);

                Vector3 prev = b.from;
                float metres = 0f;
                for (int s = 1; s <= segs && n + 4 <= MaxVerts; s++)
                {
                    float u = s / (float)segs;
                    // short kinks by the muzzle, where the eye is close enough to see them
                    if (b.kind == BeamKind.Arc) u = Mathf.Lerp(u, u * u, 0.6f);
                    Vector3 cur = b.from + delta * u;
                    if (s < segs)
                    {
                        float reach = Mathf.Min(0.13f, len * Mathf.Min(u, 1f - u) * 0.22f);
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
                else _lights[i].light.intensity = _lights[i].peakIntensity * k * k;
            }
        }
    }
}
