using System.Runtime.InteropServices;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B273 (user 12-16, with a photograph of red tracer rounds at night: "Make the tracers look more organic too"): tracers that
    /// burn. The first version was a straight bar with two ends, the same for every round.
    /// <list type="bullet">
    /// <item>The compound in the base of a round does not burn evenly, so the streak has lumps of light that stay where they were
    /// burnt, a white hot head, and a tail that cools to the colour of its side and tears apart.</item>
    /// <item>The round lights a little way out of the muzzle with a short flare and follows the bent path of the bullet; what it
    /// leaves behind drifts in the air. Every round burns its own way: brighter or dimmer, longer or shorter.</item>
    /// <item>Crumbs fly off where it lights and where it hits. Some rounds glance off stone and steel: they tumble, flicker, fall,
    /// and now and then curl away in a bow, as in the photograph. They are light only and hurt nobody.</item>
    /// </list>
    /// Everything is drawn as one mesh of ribbons that always face the eye (LR2/Tracer), in one draw call per camera. Own rounds
    /// stay amber and the enemy's red (user 11-18). Scripted runs keep the old streak (<see cref="Tracer"/>) unless
    /// <c>-lr2Organic</c> or <c>-lr2TracerV2</c> is set.
    /// <para>B350 (user 12-20: "How can the tracers be more like bf6? And be more realistic?"; the pictures showed thin red dashes
    /// that broke apart in daylight and nearly vanished in a storm). A round in flight is now one even streak, a third wider, with a
    /// white hot head; it tears apart only near the end of its tail. It glows more when the light around the player is low
    /// (<c>_Boost</c>, up to 2.2 times at night), as a burning round does against the dark. A burning round leaves thin smoke that
    /// spreads, drifts with the wind and is gone in one to two seconds (lit by the sun and the sky; fainter behind the own sight).
    /// A hit on stone or steel flashes for a few hundredths of a second (<see cref="HitFlash"/>, called by <see cref="LR2HitFx"/>).</para>
    /// </summary>
    [DefaultExecutionOrder(905)]    // after the gun is in its final pose, like the old tracer
    public sealed class LR2TracerFx : MonoBehaviour
    {
        // user 12-20: "All bullets should be tracers": room for every round of a 12-player fight in the air at once
        private const int MaxFlights = 128, MaxSparks = 128, MaxSmokes = 48;
        private const int FlightPoints = 14, TrailPoints = 14, SmokePoints = 18;
        private const int MaxVerts = (MaxFlights * (FlightPoints + 2) + MaxSparks * (TrailPoints + 3) + MaxSmokes * (SmokePoints + 2)) * 2;
        // B350: the three kinds of ribbon (burn.w in the shader)
        private const float KindFlight = 0f, KindSpark = 1f, KindSmoke = 2f;
        private const float MaxStep = 0.009f;               // s, longest step of a flying crumb
        private const float FullDistance = 95f;             // m from the eye: no crumbs farther away

        // the colour of the glow; the hot part turns white by itself
        private static readonly Vector3 FriendlyTint = new Vector3(1.00f, 0.47f, 0.10f);
        private static readonly Vector3 EnemyTint = new Vector3(1.00f, 0.105f, 0.035f);
        private static readonly Vector3 NeutralTint = new Vector3(1.00f, 0.56f, 0.22f);

        [StructLayout(LayoutKind.Sequential)]
        private struct Vert
        {
            public Vector3 pos;     // middle of the ribbon, world
            public Vector3 along;   // direction of flight, world
            public Vector4 tint;    // colour of the glow, light
            public Vector4 shape;   // metres along the path, side (-1, 1), half width of the hot part (m), cap (1 in front, -1 behind)
            public Vector4 burn;    // heat 0..1 (smoke: age in s), seed, how torn 0..1, kind
        }

        /// <summary>B350: the smoke of one round, laid along its path as the round passes; drawn until the last of it is gone.</summary>
        private struct Smoke
        {
            public Vector3 from, dir, u, v;
            public BulletPath path;
            public float total, start, head0, speed, age, life, density, seed;
            /// <summary>Seconds until the last of it is gone.</summary>
            public float Left => (total - head0) / speed + life - age;
        }

        private struct Flight
        {
            public Vector3 from, to, normal, tint;
            public Transform muzzle;
            public BulletPath path;
            public float total, head, speed, length, ignite, light, width, seed, age;
            public bool own, hard, soft, arrived;
            public bool sighted;    // fired down the sight of the eye that looks: its line is seen nearly end-on
            public float reached;   // the age at which a sighted round came to its target, 0 = still in the air
            public bool unseen;     // by day: a plain round between two tracers
        }

        /// <summary>
        /// hud22 (user 12-18: "the bullet trails are missing from the latest build"; in the same hour the player's upscaler went from
        /// native to DLSS). DLSS builds every frame from several earlier ones. A round crosses 12 m of a room in a fiftieth of a
        /// second: one or two frames, no motion vectors, a streak thinner than a pixel of the half size picture. The upscaler took it
        /// for noise and kept a fraction of its light. Now every round is shown for at least this long: its last stretch stays lit
        /// where it ended and fades out. With an upscaler on it also burns brighter and a little wider (in pixels of the rendered
        /// picture, which are twice the size). The flight itself, its speed and where it goes, are unchanged.
        /// </summary>
        private const float MinShow = 0.075f;
        private static bool Upscaled => UpscalerBackend.ActiveKind != LR2UpscalerKind.Native;

        private struct Spark
        {
            public Vector3 pos, vel, axis, tint;
            public float curl, drag, age, life, light, width, seed, flicker, persist, travelled;
            public int first, count;    // ring of trail points
            public int bounces;
            public bool solid;
        }

        private static LR2TracerFx _instance;
        private static int _on = -1;

        private readonly Flight[] _flights = new Flight[MaxFlights];
        private readonly Spark[] _sparks = new Spark[MaxSparks];
        private readonly Vector3[] _trailPos = new Vector3[MaxSparks * TrailPoints];
        private readonly Vector4[] _trailInfo = new Vector4[MaxSparks * TrailPoints];   // time, light, metres, -
        private readonly Smoke[] _smokes = new Smoke[MaxSmokes];
        private int _flightCount, _sparkCount, _smokeCount;
        private float _boost = -1f;

        // one ribbon while it is being put together, head first
        private readonly Vector3[] _p = new Vector3[FlightPoints + TrailPoints + SmokePoints];
        private readonly Vector4[] _q = new Vector4[FlightPoints + TrailPoints + SmokePoints];        // light, heat, metres, torn
        private readonly float[] _w = new float[FlightPoints + TrailPoints + SmokePoints];

        private NativeArray<Vert> _verts;
        private NativeArray<ushort> _indices;
        private int _vertCount, _indexCount;
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private int _upscaledLook = -1;
        private float _minPixels = -1f, _farLight = -1f;
        private float _nextGlance;
        private float _clock;
        /// <summary>Test pictures (-lr2MoonTrailShot): the trails in vacuum as they were before, for the comparison.</summary>
        internal static bool QaVacuumSmoke;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _instance = null; _on = -1; }

        public static bool Enabled
        {
            get
            {
                if (_on < 0)
                    _on = (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Organic") || LR2RunFlags.HasFlag("-lr2TracerV2"))
                          && !LR2RunFlags.HasFlag("-lr2OldTracers")
                          && LR2FxLibrary.Instance != null && LR2FxLibrary.Instance.tracer != null ? 1 : 0;
                return _on == 1;
            }
        }

        /// <summary>hud22 check (user 12-18: "the bullet trails are missing from the latest build"): what the tracers draw.</summary>
        public static string Describe()
        {
            if (!Enabled) return "new tracers off";
            if (_instance == null) return "no round fired yet";
            var r = _instance._renderer;
            var cam = Camera.main;
            var m = r != null ? r.sharedMaterial : null;
            return System.FormattableString.Invariant($"rounds {_instance._flightCount}, burning {_instance._sparkCount}, smoke {_instance._smokeCount}, glow x{_instance._boost:0.00}, drawn {(r != null && r.enabled)}, seen {(r != null && r.isVisible)}, layer {_instance.gameObject.layer} in view {(cam != null && (cam.cullingMask & (1 << _instance.gameObject.layer)) != 0)}, bounds {(r != null ? r.bounds.center.ToString("F1") + " size " + r.bounds.size.ToString("F1") : "-")}, material {(m != null ? m.name + " / " + (m.shader != null ? m.shader.name : "no shader") + " queue " + m.renderQueue : "none")}, mesh {(_instance._mesh != null ? _instance._mesh.vertexCount + " vertices, " + _instance._mesh.GetIndexCount(0) + " indices" : "none")}");
        }

        /// <summary>Rounds in the air and burning pieces, for the checks.</summary>
        public static int Flying => _instance != null ? _instance._flightCount : 0;
        public static int Burning => _instance != null ? _instance._sparkCount : 0;

        /// <summary>Shows one round. False when the new tracers are off: then the caller shows the old streak.</summary>
        public static bool Launch(Vector3 from, Vector3 to, bool? friendly, Transform muzzle, in BulletPath path, bool own)
        {
            if (!Enabled) return false;
            if (_instance == null)
            {
                var go = new GameObject("[LR2 Tracers]");
                _instance = go.AddComponent<LR2TracerFx>();
            }
            _instance.Add(from, to, friendly, muzzle, path, own);
            return true;
        }

        /// <summary>
        /// B350: the flash where a round strikes stone or steel, a few hundredths of a second long. <paramref name="heat"/> 1 for
        /// steel (hot and yellow white), about 0.5 for stone; <paramref name="size"/> grows with the distance so a far hit still reads.
        /// </summary>
        public static void HitFlash(Vector3 at, float heat, float size)
        {
            if (!Enabled) return;
            if (_instance == null)
            {
                var go = new GameObject("[LR2 Tracers]");
                _instance = go.AddComponent<LR2TracerFx>();
            }
            _instance.AddSpark(new Spark
            {
                pos = at, vel = Vector3.zero, tint = Vector3.Lerp(new Vector3(1f, 0.46f, 0.16f), new Vector3(1f, 0.74f, 0.44f), heat),
                drag = 400f, life = Random.Range(0.05f, 0.085f), light = Mathf.Lerp(1.0f, 2.1f, heat),
                // the seed picks the lumps of the shader and sets sin(seed) = 1 (no flicker: full light); review: one fixed seed gave
                // every flash the same shape
                width = 0.009f * size * Mathf.Lerp(0.7f, 1f, heat), seed = 1.5708f + 6.2832f * Random.Range(0, 9), flicker = 0f, persist = 0.03f, solid = false
            });
        }

        /// <summary>B420: the sparks a round knocks out of steel or stone, so that a hit reads far off and in the dark.</summary>
        public static void HitSparks(Vector3 at, Vector3 normal, Vector3 direction, bool steel)
        {
            if (!Enabled || _instance == null || !Near(at, FullDistance)) return;
            Vector3 back = Vector3.Reflect(direction, normal);
            for (int i = steel ? Own.Next(7, 12) : Own.Next(2, 6); i > 0; i--)
                _instance.Grain(at + normal * 0.03f, (normal * OwnRange(1f, 5f) + back * OwnRange(1f, 6f) + OwnSphere() * 5f) * (steel ? 1.2f : 0.8f),
                    steel ? new Vector3(1f, 0.66f, 0.28f) : new Vector3(1f, 0.45f, 0.12f), OwnRange(0.14f, steel ? 0.6f : 0.35f), OwnRange(0.4f, 0.95f), true, 2.4f);
        }

        /// <summary>B420: a few burning grains thrown forward out of the muzzle with the shot. Light only.</summary>
        public static void MuzzleSparks(Vector3 at, Vector3 forward)
        {
            if (!Enabled || !Near(at, 45f)) return;
            if (_instance == null)
            {
                var go = new GameObject("[LR2 Tracers]");
                _instance = go.AddComponent<LR2TracerFx>();
            }
            for (int i = Own.Next(2, 5); i > 0; i--)
                _instance.Grain(at + forward * 0.08f, forward * OwnRange(3f, 11f) + OwnSphere() * 6f,
                    new Vector3(1f, 0.5f, 0.14f), OwnRange(0.05f, 0.18f), OwnRange(0.25f, 0.55f), false, 8f);
        }

        // the added sparks draw from their own numbers: the game's sequence is play's too
        private static readonly System.Random Own = new System.Random(7717);
        private static float OwnRange(float a, float b) => a + (b - a) * (float)Own.NextDouble();
        private static Vector3 OwnSphere() => new Vector3(OwnRange(-1f, 1f), OwnRange(-1f, 1f), OwnRange(-1f, 1f)) * 0.7f;

        /// <summary>How much of its way a spark draws: a few centimetres, or it looks like a round.</summary>
        private static float Trail => LR2RealFx.ShortSparks ? 0.24f : 1f;

        private void Grain(Vector3 at, Vector3 vel, Vector3 tint, float life, float light, bool solid, float drag)
        {
            AddSpark(new Spark
            {
                pos = at, vel = vel, tint = tint, drag = drag, life = life, light = light,
                width = OwnRange(0.0016f, 0.0032f), seed = OwnRange(0f, 60f), flicker = OwnRange(18f, 40f), persist = 0.028f * Trail, solid = solid
            });
        }

        // B420: in the dark a round lights what it passes. Two lights for all rounds, no shadows: the two nearest the eye.
        private const float LampCandela = 3200f, LampRange = 9f, LampLux = 5000f;
        private Light[] _lamps;

        private void LightRounds()
        {
            if (!LR2RealFx.Big) return;
            float lux = LR2ParticleLightSync.SceneLux;
            var cam = LR2Math.CachedMainCamera();
            int first = -1, second = -1;
            if (lux < LampLux && cam != null)
            {
                Vector3 eye = cam.transform.position;
                float a = 45f * 45f, b = a;
                for (int i = 0; i < _flightCount; i++)
                {
                    ref Flight f = ref _flights[i];
                    // the flash of the muzzle lights the first metres
                    if (f.head < 2.5f || f.head - f.length > f.total) continue;
                    float d = (Vector3.Lerp(f.from, f.to, f.head / f.total) - eye).sqrMagnitude;
                    if (d < a) { second = first; b = a; first = i; a = d; }
                    else if (d < b) { second = i; b = d; }
                }
            }
            float dark = Mathf.Clamp01((LampLux - lux) / (LampLux * 0.8f));
            Lamp(0, first, dark);
            Lamp(1, second, dark);
        }

        private void Lamp(int slot, int flight, float dark)
        {
            if (_lamps == null)
            {
                if (flight < 0) return;
                _lamps = new Light[2];
                for (int i = 0; i < 2; i++)
                {
                    var go = new GameObject("[LR2 Tracer Light]");
                    go.transform.SetParent(transform, false);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.range = LampRange;
                    l.shadows = LightShadows.None;
                    l.lightUnit = LightUnit.Candela;
                    l.intensity = 0f;
                    var hd = go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                    hd.volumetricDimmer = 0.7f;      // a glow in rain and dust
                    l.enabled = false;
                    _lamps[i] = l;
                }
            }
            var lamp = _lamps[slot];
            if (flight < 0) { if (lamp.enabled) lamp.enabled = false; return; }
            ref Flight f = ref _flights[flight];
            float most = Mathf.Max(0.5f, f.total - 0.35f);          // short of the wall it hits, also on a short shot
            float s = Mathf.Clamp(f.head - f.length * 0.25f, Mathf.Min(2f, most), most);
            Vector3 dir = (f.to - f.from) / f.total;
            lamp.transform.position = f.from + dir * s + Vector3.up * f.path.Bow(s, f.total);
            lamp.color = new Color(f.tint.x, Mathf.Max(0.16f, f.tint.y), f.tint.z);
            lamp.intensity = LampCandela * dark * Mathf.Min(1.3f, f.light);
            lamp.enabled = true;
        }

        private void Awake()
        {
            _verts = new NativeArray<Vert>(MaxVerts, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _indices = new NativeArray<ushort>(MaxVerts * 3, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _mesh = new Mesh { name = "LR2 Tracers", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(MaxVerts,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4));
            _mesh.SetIndexBufferParams(MaxVerts * 3, IndexFormat.UInt16);
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            // an own copy: the upscaler's numbers below must not be written into the library's material
            _renderer.sharedMaterial = new Material(LR2FxLibrary.Instance.tracer) { name = "LR2 Tracers (runtime)" };
            // hud24: lit from 0.35 m in front of the eye and full at 1.5 m (was 0.55 and 2.6): seen from behind the sight, the
            // near stretch of an own round is the only part of its line that stands off the aiming mark
            _renderer.sharedMaterial.SetVector("_NearFade", new Vector4(0.35f, 1.5f, 0f, 0f));
            // B350: a stronger glow around the hot part, so the round reads as light and not as a red line
            _renderer.sharedMaterial.SetFloat("_Halo", 3.4f);
            // B387 (user 12-23: "the bullet to make it a bit thinner. so aiming feels sharp"): a finer line with a tighter glow
            _renderer.sharedMaterial.SetFloat("_HaloSize", 5.5f);
            _renderer.sharedMaterial.SetFloat("_MinPixels", 0.62f);
            if (LR2RealFx.Big)
            {
                // B420: thick, a hot core and a wide warm glow round it
                _renderer.sharedMaterial.SetFloat("_Core", 34f);
                _renderer.sharedMaterial.SetFloat("_Halo", 11f);
                _renderer.sharedMaterial.SetFloat("_HaloSize", 8.5f);
                _renderer.sharedMaterial.SetFloat("_MinPixels", 0.8f);
            }
            if (LR2RealFx.Big && Thin)
            {
                // 12-30: the light sits in the line itself, with only a narrow glow
                _renderer.sharedMaterial.SetFloat("_Core", 34f);
                _renderer.sharedMaterial.SetFloat("_Halo", 4.5f);
                _renderer.sharedMaterial.SetFloat("_HaloSize", 6f);
                _renderer.sharedMaterial.SetFloat("_MinPixels", 0.6f);
            }
            LR2ParticleLightSync.Ensure();      // the smoke is lit by the sun and the sky it sets
            _upscaledLook = -1;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            _renderer.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            _renderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (_verts.IsCreated) _verts.Dispose();
            if (_indices.IsCreated) _indices.Dispose();
            if (_mesh != null) Destroy(_mesh);
            if (_renderer != null && _renderer.sharedMaterial != null) Destroy(_renderer.sharedMaterial);
            if (_instance == this) _instance = null;
        }

        // ------------------------------------------------------------------ a round

        private void Add(Vector3 from, Vector3 to, bool? friendly, Transform muzzle, in BulletPath path, bool own)
        {
            float total = Vector3.Distance(from, to);
            if (total < 1.5f) return;
            if (_flightCount >= MaxFlights)
            {
                // still full: the round nearest its target goes, not one that has just left a muzzle
                int done = 0;
                float most = -1f;
                for (int k = 0; k < _flightCount; k++)
                {
                    float share = _flights[k].head / Mathf.Max(0.5f, _flights[k].total);
                    if (share > most) { most = share; done = k; }
                }
                RemoveFlight(done);
            }
            Vector3 dir = (to - from) / total;

            // No two rounds burn the same. One in four is a strong one, the others are a little weaker; nobody's fire gets so dim
            // that it cannot be read.
            bool strong = Random.value < 0.27f;
            var f = new Flight
            {
                from = from, to = to, muzzle = muzzle, path = path, own = own, total = total,
                tint = friendly.HasValue ? (friendly.Value ? FriendlyTint : EnemyTint) : NeutralTint,
                speed = Mathf.Clamp(path.Straight ? 640f : path.Speed * 1.16f, 420f, 780f) * Random.Range(0.96f, 1.04f),
                length = (strong ? Random.Range(15f, 22f) : Random.Range(10f, 16f)) * (total < 25f ? 0.8f : 1f),
                light = strong ? Random.Range(1.05f, 1.4f) : Random.Range(0.62f, 0.98f),
                width = (strong ? Random.Range(0.0075f, 0.0098f) : Random.Range(0.0055f, 0.0078f)) * 0.85f,
                ignite = Mathf.Min(own ? Random.Range(0.25f, 0.7f) : Random.Range(0.5f, 3.2f), total * 0.3f),
                seed = Random.value * 60f
            };
            if (own)
            {
                // hud24 (user 12-18: "the tracers are visible when shot at the sky ... but not visible in short dis specially while
                // ads", "figure out a way too make the tracers be more visible"): at 640 m/s a round is at a wall 10 m away within
                // one frame, and from behind the sight its line is seen nearly end-on. Close shots of the player now take about
                // 70 to 85 ms to the target, with a streak as much shorter, so the eye sees the round leave and arrive (far
                // shots fly as before). Own rounds are also half as wide again and a third brighter.
                float fast = f.speed;
                f.speed = Mathf.Min(fast, Mathf.Max(150f, total / 0.085f));
                f.length = Mathf.Lerp(Mathf.Min(f.length, 3.2f), f.length, Mathf.InverseLerp(0.25f, 1f, f.speed / fast));
                f.width *= 1.15f;        // B387: was 1.5
                f.light *= 1.3f;
                // Owner 12-27: "make sure tracers are visible from ADS". Down the sight the line of the round runs from under the glass up
                // to the mark, and only its first metres stand off the mark. They stay lit for SightShow and die away before the next
                // round of a burst (before, the streak was 3 m long and past them within a frame).
                if (DownTheSight(from, dir))
                {
                    f.sighted = true;
                    f.length = Mathf.Max(f.length, f.speed * SightGlow);
                    f.light *= 1.25f;
                    f.ignite = Mathf.Min(f.ignite, 0.35f);
                }
            }
            // B420: thicker and brighter. Down the own sight hardly wider than before, so the mark stays clear (B387)
            if (LR2RealFx.Big)
            {
                f.width *= f.sighted ? (Thin ? 0.6f : 0.8f) : Thin ? (own ? 1f : 1.1f) : own ? 1.35f : 2f;
                f.light *= f.sighted ? 1f : 1.2f;
            }
            // Show it at once: a part of the first frame's way, so that a burst is not a row of rounds at the same places.
            f.head = f.ignite + f.speed * Mathf.Min(Time.deltaTime, 0.02f) * Random.Range(0.35f, 1f);
            // Every round is a tracer (the owner's order). By day it is a short bright dash; in the dark the streak is long. Only
            // what is drawn changes: the same numbers are drawn from the sequence as before.
            bool day = LR2RealFx.Tracers && LR2ParticleLightSync.SceneLux > DayLux;
            if (day)
            {
                if (LR2RealFx.SparseTracers)
                {
                    int who = muzzle != null ? muzzle.GetHashCode() : 0;
                    _shotsOf.TryGetValue(who, out int n);
                    if (_shotsOf.Count > 256) _shotsOf.Clear();
                    _shotsOf[who] = n + 1;
                    f.unseen = n % TracerEvery != 0;
                }
                f.length *= 0.2f;
                f.light *= f.unseen ? 0.15f : 1.25f;
            }

            // In the dark too no streak is longer than some metres: the long one stood as a ruler line across half the picture.
            else if (LR2RealFx.Tracers) f.length = Mathf.Clamp(f.length * 0.3f, 1.2f, 5f);

            if (Physics.Raycast(to - dir * 0.3f, dir, out var hit, 0.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                f.normal = hit.normal;
                var s = SurfaceDetector.Detect(hit.collider);
                f.hard = s == SurfaceType.Concrete || s == SurfaceType.Metal || s == SurfaceType.Default;
                f.soft = !f.hard && s != SurfaceType.Water;
            }
            _flights[_flightCount++] = f;
            // no smoke hangs where there is no air: on the moon the trails stood as grey beams in the black sky. Indoors it does
            if (total > 6f && LR2WeaponFxSettings.Enabled
                && (!LR2World.IsVacuum || QaVacuumSmoke || LR2.World.LR2AirVolume.BreathableAt(f.from) && LR2.World.LR2AirVolume.BreathableAt(to)))
            {
                AddSmoke(f, dir, own);
                // no line hangs in the air behind a round: in dark weather it stood as ruled lines across half the picture
                if (LR2RealFx.Tracers && _smokeCount > 0) { _smokes[_smokeCount - 1].density = 0f; _smokes[_smokeCount - 1].life = 0.01f; }
            }

            // crumbs where it lights; not in front of the own sight
            if (!own && Near(from, 45f))
                for (int i = Random.Range(0, 3); i > 0; i--)
                    Crumb(from + dir * (f.ignite + Random.Range(0f, 0.9f)), dir * Random.Range(14f, 48f) + Random.insideUnitSphere * 4f,
                        f.tint, Random.Range(0.10f, 0.24f), Random.Range(0.2f, 0.5f) * f.light, false, 6.5f);
        }

        private void AddSmoke(in Flight f, Vector3 dir, bool own)
        {
            LR2ParticleLightSync.Ensure();      // the smoke is lit by the sun and sky it sets (review wf_871237e0-8f6)
            if (_smokeCount >= MaxSmokes)
            {
                // full in a big fight: the smoke nearest its end goes, not one still in the middle of its life
                int soonest = 0;
                for (int k = 1; k < _smokeCount; k++) if (_smokes[k].Left < _smokes[soonest].Left) soonest = k;
                RemoveSmoke(soonest);
            }
            Vector3 u = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            _smokes[_smokeCount++] = new Smoke
            {
                from = f.from, dir = dir, u = u, v = Vector3.Cross(dir, u), path = f.path, total = f.total,
                // behind the own sight the smoke starts further out and is fainter: it must not hide what the player aims at
                start = Mathf.Min(f.ignite + (own ? 3f : 0.6f), f.total), head0 = f.head, speed = Mathf.Max(f.speed, 1f), age = 0f,
                life = Random.Range(0.9f, 1.7f), density = (own ? 0.08f : 0.2f) * Random.Range(0.7f, 1.25f), seed = f.seed
            };
        }

        private const float SightGlow = 0.06f;      // seconds of flight that are one streak
        private const float SightShow = 0.12f;      // seconds the near stretch is seen, whatever the distance to the target
        private const float TipShow = 0.05f;        // seconds the last stretch glows on after the round has come to its target
        private static readonly bool SightTracers = !LR2.Core.LR2RunFlags.HasFlag("-lr2NoSightTracers");

        /// <summary>The muzzle lies close under the line of sight and the round goes where the eye looks.</summary>
        private static bool DownTheSight(Vector3 from, Vector3 dir)
        {
            var cam = SightTracers ? LR2Math.CachedMainCamera() : null;
            if (cam == null) return false;
            Vector3 look = cam.transform.forward, off = from - cam.transform.position;
            return Vector3.Dot(look, dir) > 0.995f && Vector3.ProjectOnPlane(off, look).sqrMagnitude < 0.13f * 0.13f;
        }

        private const float DayLux = 2500f;
        private const int TracerEvery = 4;
        private readonly System.Collections.Generic.Dictionary<int, int> _shotsOf = new System.Collections.Generic.Dictionary<int, int>(64);

        private void RemoveSmoke(int i) => _smokes[i] = _smokes[--_smokeCount];

        private static bool Near(Vector3 p, float distance)
        {
            return LR2Math.NearView(p, distance);
        }

        private void Arrive(ref Flight f)
        {
            f.arrived = true;
            if (!f.hard && !f.soft || !Near(f.to, FullDistance)) return;
            Vector3 dir = (f.to - f.from).normalized;
            Vector3 at = f.to + f.normal * 0.02f;
            float into = Mathf.Clamp01(-Vector3.Dot(dir, f.normal));    // 0 = along the wall, 1 = straight into it

            int crumbs = f.hard ? Random.Range(1, 5) : Random.Range(0, 3);
            if (LR2RealFx.Big && f.hard)
                for (int i = Own.Next(2, 5); i > 0; i--)
                    Grain(at, Vector3.ProjectOnPlane(OwnSphere() * 9f, f.normal) + f.normal * OwnRange(1f, 4f), f.tint, OwnRange(0.2f, 0.6f), OwnRange(0.3f, 0.7f) * f.light, true, 2.2f);
            for (int i = 0; i < crumbs; i++)
            {
                // thrown every way off the surface, each at its own speed: flung mostly back along the mirrored line they stood
                // in two even rows beside the streak, like the barbs of an arrow head
                float fast = Random.Range(2f, 15f), off0 = Random.Range(0.5f, 4f);
                Vector3 v = LR2RealFx.Tracers
                    // mostly along the face of the wall: thrown back near the line of the round they read as barbs
                    ? Vector3.ProjectOnPlane(Random.insideUnitSphere * (3f + fast * 0.9f) + Vector3.Reflect(dir, f.normal) * (fast * 0.3f), f.normal) + f.normal * (off0 * 0.5f)
                    : Vector3.Reflect(dir, f.normal) * fast + f.normal * off0 + Random.insideUnitSphere * 3.5f;
                Crumb(at, v, f.tint, Random.Range(0.18f, 0.62f), Random.Range(0.18f, 0.55f) * f.light, true, 2.2f);
            }

            // a flat hit on stone or steel: the round glances off
            float chance = f.hard ? Mathf.Lerp(0.42f, 0.07f, Mathf.InverseLerp(0.12f, 0.7f, into)) : 0.05f;
            if (Time.time < _nextGlance || Random.value > chance) return;
            _nextGlance = Time.time + Random.Range(0.05f, 0.22f);
            Vector3 off = Vector3.Reflect(dir, f.normal);
            off = (off + Random.insideUnitSphere * Mathf.Lerp(0.12f, 0.5f, into) + Vector3.up * Random.Range(0f, 0.22f)).normalized;
            if (Vector3.Dot(off, f.normal) < 0.04f) off = (off + f.normal * 0.15f).normalized;
            bool curls = Random.value < 0.36f;
            float speed = Mathf.Lerp(150f, 42f, into) * Random.Range(0.6f, 1.2f);
            var s = new Spark
            {
                pos = at, vel = off * speed, tint = Vector3.Lerp(f.tint, new Vector3(1f, 0.2f, 0.05f), 0.4f),
                axis = Vector3.Cross(off, Random.onUnitSphere).normalized,
                curl = curls ? Random.Range(4.5f, 12f) : Random.Range(0f, 1.6f),
                drag = Random.Range(1.1f, 2.1f), life = Random.Range(0.45f, curls ? 1.5f : 1.1f),
                light = f.light * Random.Range(0.6f, 0.95f), width = f.width * 0.8f, seed = Random.value * 60f,
                flicker = Random.Range(11f, 27f), persist = Random.Range(0.045f, 0.075f) * Trail, solid = true
            };
            AddSpark(s);
        }

        private void Crumb(Vector3 at, Vector3 vel, Vector3 tint, float life, float light, bool solid, float drag)
        {
            AddSpark(new Spark
            {
                pos = at, vel = vel, tint = Vector3.Lerp(tint, new Vector3(1f, 0.34f, 0.08f), 0.35f), drag = drag, life = life, light = light,
                width = Random.Range(0.0012f, 0.0024f), seed = Random.value * 60f, flicker = Random.Range(18f, 40f), persist = 0.026f * Trail, solid = solid
            });
        }

        private void AddSpark(in Spark s)
        {
            if (_sparkCount >= MaxSparks) RemoveSpark(0);
            int at = _sparkCount++;
            _sparks[at] = s;
            _sparks[at].first = 0;
            _sparks[at].count = 0;
            Push(at);
        }

        private void RemoveFlight(int i) => _flights[i] = _flights[--_flightCount];

        private void RemoveSpark(int i)
        {
            int last = --_sparkCount;
            if (i == last) return;
            _sparks[i] = _sparks[last];
            System.Array.Copy(_trailPos, last * TrailPoints, _trailPos, i * TrailPoints, TrailPoints);
            System.Array.Copy(_trailInfo, last * TrailPoints, _trailInfo, i * TrailPoints, TrailPoints);
        }

        private void Push(int i)
        {
            ref Spark s = ref _sparks[i];
            s.first = (s.first + TrailPoints - 1) % TrailPoints;
            s.count = Mathf.Min(s.count + 1, TrailPoints);
            float fade = 1f - s.age / s.life;
            // a round that tumbles shows its burning base and hides it again
            float turn = Mathf.Sin(s.age * s.flicker * 6.2832f + s.seed);
            int at = i * TrailPoints + s.first;
            _trailPos[at] = s.pos;
            _trailInfo[at] = new Vector4(_clock, s.light * (0.45f + 0.55f * turn * turn) * Mathf.Sqrt(Mathf.Max(0f, fade)), s.travelled, 0f);
        }

        // ------------------------------------------------------------------ every frame

        private void LateUpdate()
        {
            _vertCount = _indexCount = 0;
            if (_flightCount == 0 && _sparkCount == 0 && _smokeCount == 0)
            {
                if (_lamps != null) _lamps[0].enabled = _lamps[1].enabled = false;
                if (_renderer.enabled) _renderer.enabled = false;
                return;
            }
            var eyeCam = LR2Math.CachedMainCamera();
            s_hasEye = eyeCam != null;
            s_eye = s_hasEye ? eyeCam.transform.position : Vector3.zero;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            // smoke first: it is blended over the scene, and the light of the rounds is added over it
            for (int i = _smokeCount - 1; i >= 0; i--)
                if (!DrawSmoke(i, dt)) RemoveSmoke(i);
            for (int i = _flightCount - 1; i >= 0; i--)
                if (!Fly(ref _flights[i], dt)) RemoveFlight(i);
            LightRounds();
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / MaxStep));
            for (int k = 0; k < steps; k++)
            {
                _clock += dt / steps;
                for (int i = _sparkCount - 1; i >= 0; i--)
                    if (!Burn(i, dt / steps)) RemoveSpark(i);
            }
            for (int i = 0; i < _sparkCount; i++) DrawSpark(i);

            bool any = _indexCount > 0;
            if (any)
            {
                const MeshUpdateFlags quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontResetBoneBounds | MeshUpdateFlags.DontNotifyMeshUsers;
                _mesh.SetVertexBufferData(_verts, 0, 0, _vertCount, 0, quiet);
                _mesh.SetIndexBufferData(_indices, 0, 0, _indexCount, quiet);
                var cam = LR2Math.CachedMainCamera();
                var bounds = new Bounds(cam != null ? cam.transform.position : Vector3.zero, Vector3.one * 1200f);
                _mesh.SetSubMesh(0, new SubMeshDescriptor(0, _indexCount) { vertexCount = _vertCount, bounds = bounds }, quiet);
                _mesh.bounds = bounds;
            }
            _renderer.enabled = any;
            if (any)
            {
                // B350: the same round glows more against the dark (storm, night, indoors), up to 2.2 times
                float boost = Mathf.Clamp(Mathf.Pow(12000f / Mathf.Max(LR2ParticleLightSync.SceneLux, 1f), 0.16f), 1f, 2.2f);
                if (Mathf.Abs(boost - _boost) > 0.02f)
                {
                    _boost = boost;
                    _renderer.sharedMaterial.SetFloat("_Boost", boost);
                }
            }
            int up = Upscaled ? 1 : 0;
            if (any && up != _upscaledLook)
            {
                // the thinnest half width is counted in pixels of the rendered picture; with the upscaler at half size those are
                // twice as big on the screen already, so the line keeps more of its light instead of growing much wider
                var m = _renderer.sharedMaterial;
                if (_minPixels < 0f) { _minPixels = m.GetFloat("_MinPixels"); _farLight = m.GetFloat("_FarLight"); }
                m.SetFloat("_MinPixels", up == 1 ? _minPixels * 1.25f : _minPixels);
                m.SetFloat("_FarLight", up == 1 ? _farLight * 0.55f : _farLight);
                _upscaledLook = up;
            }
        }

        private bool Fly(ref Flight f, float dt)
        {
            if (f.muzzle != null)
            {
                if (f.muzzle.gameObject.activeInHierarchy)
                {
                    f.from = f.muzzle.position;     // the streak stays with a shooter who moves (11-26)
                    f.total = Mathf.Max(0.5f, Vector3.Distance(f.from, f.to));
                }
                else f.muzzle = null;
            }
            f.age += dt;
            f.head += f.speed * dt;
            if (!f.arrived && f.head >= f.total) Arrive(ref f);
            float end = f.head - f.length;
            float linger = 1f, lookHead = f.head;
            float hold = 0f, tip = 1f;
            if (f.sighted)
            {
                // by time and not by distance: a target 5 m away is reached within a frame, and the line was gone with it
                hold = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, f.age / SightShow));
                if (f.reached <= 0f && f.head >= f.total) f.reached = f.age;
                if (f.reached > 0f)
                {
                    tip = Mathf.Max(hold, 1f - Mathf.SmoothStep(0f, 1f, (f.age - f.reached) / TipShow));
                    if (tip <= 0.01f) return false;
                    lookHead = f.total;
                    end = f.total - f.length;
                }
            }
            bool sight = f.sighted && (f.age < SightShow || f.reached > 0f);
            if (!sight && end >= f.total - 0.05f)
            {
                // the round is through; its last stretch stays lit until it has been seen for MinShow, then fades
                float show = LR2RealFx.Big ? MinShow * 1.3f : MinShow;
                if (f.age >= show) return false;
                float tail = Mathf.Min(f.length * 0.45f, Mathf.Max(0.5f, f.total - f.ignite));
                // 12-30: it runs into what it hit; a line that stood there and faded looked like a laser
                if (Thin) tail *= Mathf.Lerp(0.15f, 1f, Mathf.Clamp01((show - f.age) / show));
                end = f.total - tail;
                lookHead = f.total + tail * 0.35f;
                linger = Mathf.Clamp01((show - f.age) / (show * 0.6f));
            }
            float lo = sight && hold > 0f ? f.ignite : Mathf.Max(f.ignite, end), hi = Mathf.Min(f.head, f.total);
            float length = sight ? Mathf.Lerp(f.length, Mathf.Max(f.length, (lookHead - lo) * 1.2f), hold) : f.length;
            if (hi - lo < 0.05f || f.unseen) return true;
            float boost = Upscaled ? 1.7f : 1f;

            Vector3 dir = (f.to - f.from) / f.total;
            Vector3 u = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(dir, u);
            for (int i = 0; i < FlightPoints; i++)
            {
                float t = i / (FlightPoints - 1f);
                float s = Mathf.Lerp(hi, lo, hold > 0f ? t * (2f - t) : t);     // down the sight: most points in the near metres
                float behind = lookHead - s;
                float old = behind / length;              // 0 at the head, 1 where the light is gone
                if (sight)
                {
                    // the metres in front of the muzzle do not cool while they are held; on the mark no white hot head stands still
                    old = Mathf.Min(old, Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(5f, 15f, s)));
                    if (f.reached > 0f) old = Mathf.Max(old, 0.3f);
                }
                float lit = Mathf.Clamp01((s - f.ignite) / 0.5f);
                float flare = 1f + 0.75f * Mathf.Exp(-(s - f.ignite) / 1.7f);
                // what burns stays in the air and drifts; a round that has just passed is still on its line
                float drift = (0.004f + 0.85f * behind / f.speed) * Mathf.Clamp01((s - f.ignite) / 7f) * Mathf.Clamp01((f.total - s) / 2f);
                float a = Mathf.PerlinNoise(f.seed, s * 0.31f) * 2f - 1f, b = Mathf.PerlinNoise(f.seed + 23.7f, s * 0.36f) * 2f - 1f;
                _p[i] = f.from + dir * s + Vector3.up * f.path.Bow(s, f.total) + (u * a + v * b) * (drift * 1.7f);
                float heat = Mathf.Exp(-(Thin ? 3.1f : 2.1f) * old) * (1f - old * old);
                // B350: one even streak; only the end of the tail tears apart
                // the tail runs out to nothing, in width and in light
                float left = LR2RealFx.Tracers ? 1f - Mathf.Clamp01(old) : 1f;
                float kept = sight ? Mathf.Lerp(hold, tip, Mathf.Clamp01((s - end) / 2f + 1f)) : 1f;     // behind the streak itself
                _q[i] = new Vector4(f.light * flare * lit * linger * kept * boost * (LR2RealFx.Tracers ? left * (2f - left) : 1f), heat, s, Mathf.Clamp01(old * 1.7f - 1.05f));
                _w[i] = f.width * (0.72f + 0.28f * flare) * Mathf.Lerp(0.6f, 1f, heat) * (0.25f + 0.75f * left);
                if (Thin)
                {
                    // 12-30: only the head is white hot. Behind it the streak cools to its colour, thins out to a hair and burns
                    // unevenly, in lumps that stay where they were burnt
                    float burnt = Mathf.PerlinNoise(f.seed + 51.3f, s * 0.9f) * 0.65f + Mathf.PerlinNoise(f.seed + 7.9f, s * 3.1f) * 0.35f;
                    _q[i].x *= Mathf.Lerp(1f, Mathf.Clamp(burnt * 2.3f - 0.35f, 0.25f, 1.4f), Mathf.Clamp01(old * 5f)) * Mathf.Lerp(0.55f, 1f, left);
                    _w[i] = Slim(_w[i] * Mathf.Lerp(0.3f, 1f, left * left), _p[i]);
                }
            }
            Write(FlightPoints, f.tint, f.seed, KindFlight);
            return true;
        }

        /// <summary>B350: the smoke of one round as it is now; false when the last of it is gone.</summary>
        private bool DrawSmoke(int i, float dt)
        {
            ref Smoke s = ref _smokes[i];
            // its own clock, on the same clamped steps as the round, so after a long frame it is not laid ahead of the round
            s.age += dt;
            float t = s.age;
            float hi = Mathf.Min(s.head0 + s.speed * t, s.total);
            float lo = Mathf.Max(s.start, s.head0 + s.speed * (t - s.life));   // smoke older than its life is gone
            if (lo >= s.total - 0.05f) return false;
            if (hi - lo < 0.3f) return true;
            float wind = LR2.World.WeatherSystem.Wind * 0.9f;
            for (int k = 0; k < SmokePoints; k++)
            {
                float m = Mathf.Lerp(hi, lo, k / (SmokePoints - 1f));
                float age = Mathf.Max(0f, t - (m - s.head0) / s.speed);
                float a = Mathf.PerlinNoise(s.seed + age * 0.45f, m * 0.18f) * 2f - 1f, b = Mathf.PerlinNoise(s.seed + 41.3f - age * 0.4f, m * 0.21f) * 2f - 1f;
                _p[k] = s.from + s.dir * m + Vector3.up * (s.path.Bow(m, s.total) + 0.05f * age + 0.03f * age * age)
                        + new Vector3(wind * age, 0f, 0f) + (s.u * a + s.v * b) * (0.012f + 0.07f * age);
                float k01 = age / s.life;
                float alpha = s.density * Mathf.Clamp01(age / 0.04f) * Mathf.Pow(Mathf.Max(0f, 1f - k01), 1.4f) * Mathf.Lerp(1f, 0.45f, k01)
                              * Mathf.Clamp01((s.total - m) / 0.6f);
                _q[k] = new Vector4(alpha, age, m, 0f);
                _w[k] = 0.0035f + 0.03f * Mathf.Sqrt(age);
            }
            Write(SmokePoints, Vector3.one, s.seed, KindSmoke);
            return true;
        }

        private bool Burn(int i, float dt)
        {
            ref Spark s = ref _sparks[i];
            s.age += dt;
            if (s.age >= s.life) return false;
            float speed = s.vel.magnitude;
            if (speed > 0.4f)
            {
                float air = LR2World.AirDensity;
                if (s.curl > 0f && air > 0.005f) s.vel = Quaternion.AngleAxis(s.curl * air * Mathf.Rad2Deg * dt * (0.5f + s.age * 1.6f), s.axis) * s.vel;
                if (air > 0.005f) s.vel *= Mathf.Exp(-(s.drag + 0.006f * speed) * air * dt);
            }
            s.vel += Vector3.down * (LR2World.Gravity * dt);
            Vector3 step = s.vel * dt;
            float length = step.magnitude;
            if (s.solid && length > 1e-4f &&
                Physics.Raycast(s.pos, step / length, out var hit, length + 0.01f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                s.travelled += hit.distance;
                s.pos = hit.point + hit.normal * 0.012f;
                s.bounces++;
                s.vel = Vector3.Reflect(s.vel, hit.normal) * Random.Range(0.22f, 0.48f) + Random.insideUnitSphere * Mathf.Min(1.5f, speed * 0.08f);
                s.light *= 0.72f;
                s.curl *= 0.3f;
                if (s.bounces > 3 || s.vel.sqrMagnitude < 0.5f) { s.vel = Vector3.zero; s.solid = false; s.drag = 400f; }
            }
            else if (s.drag < 399f)
            {
                s.pos += step;
                s.travelled += length;
            }
            else s.vel = Vector3.zero;  // it lies on the ground and burns out
            Push(i);
            return true;
        }

        private void DrawSpark(int i)
        {
            ref Spark s = ref _sparks[i];
            int n = 0;
            float since = _clock - s.persist;
            for (int k = 0; k < s.count; k++)
            {
                int at = i * TrailPoints + (s.first + k) % TrailPoints;
                Vector4 info = _trailInfo[at];
                Vector3 p = _trailPos[at];
                bool last = false;
                if (info.x < since && n > 0)
                {
                    // cut the trail exactly where the eye has forgotten it
                    float span = _trailTime(i, s, k - 1) - info.x;
                    float cut = span > 1e-5f ? Mathf.Clamp01((since - info.x) / span) : 0f;
                    p = Vector3.Lerp(p, _p[n - 1], cut);
                    last = true;
                }
                float old = Mathf.Clamp01((_clock - info.x) / s.persist);
                _p[n] = p;
                float life = 1f - s.age / s.life;
                _q[n] = new Vector4(info.y, (0.35f + 0.5f * life) * (1f - 0.8f * old), info.z, old * 0.5f);
                _w[n] = s.width * (1f - 0.5f * old);
                n++;
                if (last || n >= _p.Length) break;
            }
            if (n == 1)
            {
                // born in this frame or at rest: a point
                _p[1] = _p[0] - Vector3.up * 0.002f;
                _q[1] = _q[0];
                _w[1] = _w[0];
                n = 2;
            }
            Write(n, s.tint, s.seed, KindSpark);
        }

        private float _trailTime(int i, in Spark s, int k) => _trailInfo[i * TrailPoints + (s.first + Mathf.Max(0, k)) % TrailPoints].x;

        /// <summary>Puts the first n points of the scratch arrays (head first) into the mesh, with a round cap at both ends.</summary>
        // Owner 12-30: "Tracers are horribly fat. Make them much thinner, but clearly visible." A round that passes an arm's length from
        // the eye was a beam as wide as an arm: its true width there is hundreds of pixels long and dozens wide. The hot part now never
        // covers more than SlimAngle of the view (about 1.5 pixels of 1440 lines), however near it is; what the eye reads is its light.
        private const float SlimAngle = 0.0006f;
        private static int s_thin = -1;
        /// <summary>Thin lines (<c>-lr2FatTracers</c> brings the wide ones of V92 back).</summary>
        private static bool Thin
        {
            get { if (s_thin < 0) s_thin = LR2RunFlags.HasFlag("-lr2FatTracers") ? 0 : 1; return s_thin == 1; }
        }
        private static Vector3 s_eye;
        private static bool s_hasEye;
        private static float Slim(float half, Vector3 at)
        {
            if (!s_hasEye) return half;
            float most = Mathf.Max(Vector3.Distance(s_eye, at), 0.05f) * SlimAngle;
            return half / (1f + half / most);
        }

        private void Write(int n, Vector3 tint, float seed, float kind)
        {
            int needed = (n + 2) * 2;
            if (n < 2 || _vertCount + needed > MaxVerts) return;
            int first = _vertCount;
            Vector3 lastAlong = Vector3.forward;
            for (int i = -1; i <= n; i++)
            {
                int k = Mathf.Clamp(i, 0, n - 1);
                Vector3 along = _p[Mathf.Max(0, k - 1)] - _p[Mathf.Min(n - 1, k + 1)];
                float m = along.magnitude;
                along = m > 1e-6f ? along / m : lastAlong;
                lastAlong = along;
                var v = new Vert
                {
                    pos = _p[k], along = along, tint = new Vector4(tint.x, tint.y, tint.z, _q[k].x),
                    shape = new Vector4(_q[k].z, -1f, _w[k], i < 0 ? 1f : i == n ? -1f : 0f),
                    burn = new Vector4(_q[k].y, seed, _q[k].w, kind)
                };
                _verts[_vertCount++] = v;
                v.shape.y = 1f;
                _verts[_vertCount++] = v;
            }
            for (int j = 0; j <= n; j++)
            {
                int a = first + j * 2;
                _indices[_indexCount++] = (ushort)a;
                _indices[_indexCount++] = (ushort)(a + 1);
                _indices[_indexCount++] = (ushort)(a + 2);
                _indices[_indexCount++] = (ushort)(a + 2);
                _indices[_indexCount++] = (ushort)(a + 1);
                _indices[_indexCount++] = (ushort)(a + 3);
            }
        }
    }
}
