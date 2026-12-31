using System;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B439: Lightweight, pooled visual and physics FX helpers for modular small prop breakage (<see cref="LR2PropParts"/>):
    /// liquid leak streams for holed steel barrels, pre-blast burning flame for fuel barrels, bent rebar stubs for chipped
    /// concrete barriers, glass crack overlays, jet propulsion for gas bottles, and capped bounce audio for debris pieces.
    /// Zero per-frame allocations; all FX geometry stays on <see cref="LR2Layers.Debris"/> with ray tracing disabled.
    /// </summary>
    public sealed class LR2PropFx : MonoBehaviour
    {
        private const int MaxLeaks = 6;
        private const int MaxPuddles = 6;
        private const int Drops = 80;
        private const float LeakDuration = 2.4f;

        private sealed class Puddle
        {
            public GameObject go;
            public MeshRenderer patch;
            public ParticleSystem flames;
            public Vector3 pos;
            public float born;
            public float duration;
            public float radius;
            public bool active;
        }

        private sealed class LeakStream
        {
            public GameObject go;
            public Mesh mesh;
            public MeshRenderer view;
            public readonly Vector3[] verts = new Vector3[Drops * 4];
            public readonly Vector3[] normals = new Vector3[Drops * 4];
            public Vector3 way;
            public float started;
            public float lasts;
            public float fall;
            public float groundY;
            public bool active;
            public Transform prop;
        }

        private static LR2PropFx s_instance;
        private static Material s_oilMat;
        private static Material s_rebarMat;
        private static Mesh s_cylinderMesh;
        private static Mesh s_quadMesh;

        private readonly LeakStream[] _leaks = new LeakStream[MaxLeaks];
        private readonly Puddle[] _puddles = new Puddle[MaxPuddles];
        private int _nextLeak;
        private int _nextPuddle;
        private float _burnAccum;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetStatics()
        {
            s_instance = null;
            s_oilMat = null;
            s_rebarMat = null;
            s_cylinderMesh = null;
            s_quadMesh = null;
        }

        public static void ClearAll()
        {
            if (s_instance == null) return;
            for (int i = 0; i < MaxLeaks; i++)
            {
                var l = s_instance._leaks[i];
                if (l != null && l.active)
                {
                    l.active = false;
                    if (l.view != null) l.view.enabled = false;
                }
            }
            for (int i = 0; i < MaxPuddles; i++)
            {
                var p = s_instance._puddles[i];
                if (p != null && p.active)
                {
                    p.active = false;
                    if (p.go != null) p.go.SetActive(false);
                }
            }
        }

        public static void StopForProp(Transform prop)
        {
            if (s_instance == null || prop == null) return;
            for (int i = 0; i < MaxLeaks; i++)
            {
                var l = s_instance._leaks[i];
                if (l != null && l.active && l.prop == prop)
                {
                    l.active = false;
                    if (l.view != null) l.view.enabled = false;
                }
            }
        }

        private static LR2PropFx Ensure()
        {
            if (s_instance != null) return s_instance;
            var go = new GameObject("[LR2 Prop FX]");
            s_instance = go.AddComponent<LR2PropFx>();
            return s_instance;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < MaxLeaks; i++)
                if (_leaks[i] != null && _leaks[i].mesh != null) Destroy(_leaks[i].mesh);
            if (s_instance == this) s_instance = null;
        }

        // ------------------------------------------------------------------------------------------------ barrel liquid leak

        public static void SpawnBarrelLeak(Transform prop, Vector3 worldPoint, Vector3 worldNormal)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || prop == null) return;
            if (Mathf.Abs(worldNormal.y) > 0.7f) return;
            var inst = Ensure();
            Vector3 flat = new Vector3(worldNormal.x, 0f, worldNormal.z);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            Vector3 mouth = worldPoint + flat * 0.015f;

            float g = Mathf.Max(0.5f, Mathf.Abs(Physics.gravity.y));
            float groundOffset = -0.8f;
            if (Physics.Raycast(mouth + flat * 0.05f, Vector3.down, out var hit, 4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                groundOffset = Mathf.Min(-0.08f, hit.point.y - mouth.y);
            float fall = Mathf.Sqrt(Mathf.Max(0.04f, -groundOffset) / (0.5f * g));

            var s = inst._leaks[inst._nextLeak];
            if (s == null) s = inst._leaks[inst._nextLeak] = inst.NewLeak();
            inst._nextLeak = (inst._nextLeak + 1) % MaxLeaks;

            s.prop = prop;
            s.way = flat * 0.45f;
            s.started = Time.time;
            s.lasts = LeakDuration;
            s.fall = fall;
            s.groundY = groundOffset;
            s.active = true;
            s.go.transform.position = mouth;
            s.view.sharedMaterial = OilMaterial();
            s.mesh.bounds = new Bounds(new Vector3(0f, groundOffset * 0.5f, 0f), new Vector3(1.5f, -groundOffset + 0.5f, 1.5f));
            s.view.enabled = true;

            Vector3 side = new Vector3(-flat.z, 0f, flat.x);
            for (int i = 0; i < Drops; i++)
            {
                s.normals[i * 4] = (flat + Vector3.up).normalized;
                s.normals[i * 4 + 1] = (flat + side * 0.6f).normalized;
                s.normals[i * 4 + 2] = (flat - side * 0.6f).normalized;
                s.normals[i * 4 + 3] = flat;
            }
            s.mesh.normals = s.normals;
        }

        private LeakStream NewLeak()
        {
            var s = new LeakStream
            {
                go = new GameObject("LR2PropFx_Leak") { layer = LR2Layers.Debris },
                mesh = new Mesh { name = "LR2 prop leak", hideFlags = HideFlags.HideAndDontSave }
            };
            s.go.transform.SetParent(transform, false);
            var tri = new int[Drops * 12];
            int[] face = { 0, 2, 1, 0, 3, 2, 0, 1, 3, 1, 2, 3 };
            for (int i = 0; i < Drops; i++)
                for (int k = 0; k < 12; k++) tri[i * 12 + k] = i * 4 + face[k];

            s.mesh.MarkDynamic();
            s.mesh.vertices = s.verts;
            s.mesh.normals = s.normals;
            var uv = new Vector2[Drops * 4];
            for (int i = 0; i < uv.Length; i++)
                uv[i] = (i & 3) == 0 ? Vector2.zero : (i & 3) == 1 ? new Vector2(1f, 0f) : (i & 3) == 2 ? new Vector2(0f, 1f) : Vector2.one;
            s.mesh.uv = uv;
            s.mesh.triangles = tri;
            s.go.AddComponent<MeshFilter>().sharedMesh = s.mesh;
            s.view = s.go.AddComponent<MeshRenderer>();
            s.view.shadowCastingMode = ShadowCastingMode.Off;
            s.view.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            s.view.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            s.view.enabled = false;
            return s;
        }

        private void Update()
        {
            float now = Time.time;
            float g = Mathf.Max(0.5f, Mathf.Abs(Physics.gravity.y));
            for (int i = 0; i < MaxLeaks; i++)
            {
                var s = _leaks[i];
                if (s == null || !s.active) continue;
                float age = now - s.started;
                if (age > s.lasts + s.fall)
                {
                    s.active = false;
                    s.view.enabled = false;
                    continue;
                }
                Pour(s, age, g);
            }

            // B440: update pooled burning fuel puddles & apply light heat damage on authority.
            bool tickBurn = !NetWorld.Shows && !TelemetryMatchReplayer.IsPlaying;
            _burnAccum += Time.deltaTime;
            bool doBurn = tickBurn && _burnAccum >= 0.25f;
            float burnDt = _burnAccum;
            if (doBurn) _burnAccum = 0f;
            var allCombatants = doBurn ? Combatant.All : null;

            for (int i = 0; i < MaxPuddles; i++)
            {
                var p = _puddles[i];
                if (p == null || !p.active) continue;
                float age = now - p.born;
                if (age >= p.duration)
                {
                    p.active = false;
                    if (p.go != null) p.go.SetActive(false);
                    continue;
                }
                float grow = Mathf.Clamp01(age / 0.8f);
                float fade = Mathf.Clamp01((p.duration - age) / 1.2f);
                float r = p.radius * Mathf.Lerp(0.35f, 1.0f, grow);
                p.patch.transform.localScale = new Vector3(r * 2f, r * 2f, 1f);
                if (p.flames != null)
                {
                    var em = p.flames.emission;
                    em.rateOverTime = 14f * fade;
                }
                if (doBurn && allCombatants != null)
                {
                    float rSq = (r + 0.35f) * (r + 0.35f);
                    for (int c = 0; c < allCombatants.Count; c++)
                    {
                        var comb = allCombatants[c];
                        if (comb == null || comb.Health == null || !comb.Health.IsAlive) continue;
                        Vector3 cp = comb.transform.position;
                        if (Mathf.Abs(cp.y - p.pos.y) > 1.5f) continue;
                        float dx = cp.x - p.pos.x;
                        float dz = cp.z - p.pos.z;
                        if (dx * dx + dz * dz <= rSq)
                            comb.Health.Burn(8f * burnDt, 1f);
                    }
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ B440 burning fuel puddle

        /// <summary>B440: Spawns a pooled burning puddle of leaked fuel beneath a punctured fuel barrel.</summary>
        public static void SpawnFuelPuddle(Transform prop, Vector3 hitPoint, Vector3 hitNormal, float duration, uint seed)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || prop == null || !LR2GreatBlastGate.Enabled) return;
            EnsurePrimitives();
            if (s_quadMesh == null) return;

            Vector3 flat = new Vector3(hitNormal.x, 0f, hitNormal.z);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            Vector3 probe = hitPoint + flat * 0.45f + Vector3.up * 0.5f;
            if (!Physics.Raycast(probe, Vector3.down, out var hit, 3.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.65f)
            {
                if (!Physics.Raycast(prop.position + Vector3.up * 0.8f, Vector3.down, out hit, 3.0f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.65f)
                    return;
            }

            var inst = Ensure();
            var p = inst._puddles[inst._nextPuddle];
            if (p == null) p = inst._puddles[inst._nextPuddle] = inst.NewPuddle();
            inst._nextPuddle = (inst._nextPuddle + 1) % MaxPuddles;

            p.pos = hit.point + hit.normal * 0.025f;
            p.born = Time.time;
            p.duration = Mathf.Clamp(duration, 2.0f, 10.0f);
            p.radius = Mathf.Lerp(0.75f, 1.15f, Hash01(seed, 83u));
            p.active = true;
            p.go.transform.position = p.pos;
            p.patch.transform.rotation = Quaternion.LookRotation(hit.normal, Vector3.forward) * Quaternion.Euler(0f, 0f, Hash01(seed, 89u) * 360f);
            p.patch.transform.localScale = new Vector3(0.7f, 0.7f, 1f);
            p.go.SetActive(true);
            if (p.flames != null)
            {
                p.flames.Clear();
                p.flames.Play();
            }
        }

        /// <summary>Burning fuel over a round patch, in the flames all other fires of the game have. False: they are not to be had here.</summary>
        internal static bool FireCards(Transform parent, float radius, float high, int count, int seed)
        {
            if (!LR2FireKit.Enabled || !LR2FireKit.Ready()) return false;       // without its clock and rain the picture came out black
            var cards = new LR2FireKit.Cards();
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.39996f, r = radius * Mathf.Sqrt((i + 0.3f) / count), mid = 1f - 0.45f * r / radius;     // tallest in the middle
                float h = high * mid * (0.75f + 0.5f * LR2FireKit.Rnd(seed, i, 611));
                cards.Flame(new Vector3(Mathf.Cos(a) * r, -0.02f, Mathf.Sin(a) * r), LR2FireKit.Rnd(seed, i, 612), LR2RunFlags.HasFlag("-lr2FuelKind1") ? 1 : 2, h * 0.62f, h, 17f * i, 1f, Vector2.right, stays: true);
            }
            var b = new Bounds(Vector3.up * high * 0.7f, new Vector3(radius * 2f + high * 2f, high * 3f, radius * 2f + high * 2f));
            LR2FireKit.Show(parent, "LR2PropFx_Fire", cards.Mesh("LR2 fuel fire", b), LR2FireKit.Flames).gameObject.layer = LR2Layers.Debris;
            return true;
        }

        private Puddle NewPuddle()
        {
            var go = new GameObject("LR2PropFx_FuelPuddle") { layer = LR2Layers.Debris };
            go.transform.SetParent(transform, false);

            var patchGo = new GameObject("OilPatch") { layer = LR2Layers.Debris };
            patchGo.transform.SetParent(go.transform, false);
            patchGo.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
            var mr = patchGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = OilMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;

            ParticleSystem flames = null;
            var lib = LR2FxLibrary.Instance;
            if (!FireCards(go.transform, 0.62f, 0.62f, 9, _nextPuddle * 31 + 7) && lib != null && lib.fire != null)
            {
                var fg = new GameObject("PuddleFlames") { layer = LR2Layers.Debris };
                fg.transform.SetParent(go.transform, false);
                fg.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                flames = fg.AddComponent<ParticleSystem>();
                var main = flames.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.35f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.56f);
                main.maxParticles = 14;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var em = flames.emission;
                em.rateOverTime = 14f;
                var sh = flames.shape;
                sh.shapeType = ParticleSystemShapeType.Circle;
                sh.radius = 0.55f;
                LR2FxLibrary.ApplyFlipbook(flames, lib.fireTiles, 1f);
                var pr = fg.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = lib.fire;
                pr.shadowCastingMode = ShadowCastingMode.Off;
                pr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            }

            go.SetActive(false);
            return new Puddle { go = go, patch = mr, flames = flames };
        }

        private static void Pour(LeakStream s, float age, float g)
        {
            var v = s.verts;
            Vector3 side = new Vector3(-s.way.z, 0f, s.way.x).normalized;
            float invFall = 1f / Mathf.Max(0.05f, s.fall);
            for (int i = 0; i < Drops; i++)
            {
                float h1 = Frac(i * 0.754877f);
                float h2 = Frac(i * 0.569840f);
                float h3 = Frac(i * 0.414214f);
                float t = Frac(age * invFall + h1) * s.fall;
                float born = age - t;
                Vector3 p = Vector3.zero, along = Vector3.zero, a = Vector3.zero, b = Vector3.zero;
                if (born >= 0f && born <= s.lasts && h3 >= Mathf.InverseLerp(s.lasts * 0.55f, s.lasts, born))
                {
                    float spread = 0.004f + 0.028f * t;
                    p = s.way * t + side * ((h2 - 0.5f) * spread) + new Vector3(0f, -0.5f * g * t * t + (h3 - 0.5f) * 0.006f, 0f);
                    Vector3 spd = s.way + new Vector3(0f, -g * t, 0f);
                    float fast = Mathf.Max(0.05f, spd.magnitude);
                    Vector3 dir = spd / fast;
                    along = dir * Mathf.Max(0.010f, fast * 0.014f);
                    float w = 0.0045f + 0.0035f * h2;
                    a = side * w;
                    b = Vector3.Cross(side, dir) * w;
                }
                int o = i * 4;
                v[o] = p + along;
                v[o + 1] = p + a;
                v[o + 2] = p - a * 0.5f + b;
                v[o + 3] = p - a * 0.5f - b;
            }
            s.mesh.SetVertices(v);
        }

        private static float Frac(float x) => x - Mathf.Floor(x);

        private static Material OilMaterial()
        {
            if (s_oilMat != null) return s_oilMat;
            var sh = Shader.Find("HDRP/Lit");
            s_oilMat = new Material(sh) { name = "M_LR2_BarrelOil", hideFlags = HideFlags.HideAndDontSave };
            s_oilMat.SetColor("_BaseColor", new Color(0.08f, 0.09f, 0.07f, 1f));
            if (s_oilMat.HasProperty("_Smoothness")) s_oilMat.SetFloat("_Smoothness", 0.85f);
            if (s_oilMat.HasProperty("_Metallic")) s_oilMat.SetFloat("_Metallic", 0.1f);
            return s_oilMat;
        }

        // ------------------------------------------------------------------------------------------------ fuel barrel pre-blast burn

        public static GameObject AttachBurn(Transform prop, Vector3 worldAt)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || prop == null) return null;
            var go = new GameObject("LR2PropFx_Burn") { layer = LR2Layers.Debris };
            go.transform.SetParent(prop, true);
            go.transform.position = worldAt + Vector3.up * 0.08f;

            var lib = LR2FxLibrary.Instance;
            if (lib != null && lib.fire != null)
            {
                var flameGo = new GameObject("Flame") { layer = LR2Layers.Debris };
                flameGo.transform.SetParent(go.transform, false);
                var ps = flameGo.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
                main.maxParticles = 24;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = ps.emission;
                emission.rateOverTime = 24f;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 18f;
                shape.radius = 0.16f;
                flameGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                LR2FxLibrary.ApplyFlipbook(ps, lib.fireTiles, 1f);
                var pr = flameGo.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = lib.fire;
                pr.shadowCastingMode = ShadowCastingMode.Off;
                pr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                ps.Play();
            }
            if (lib != null && lib.smokeLit != null)
            {
                var smokeGo = new GameObject("Smoke") { layer = LR2Layers.Debris };
                smokeGo.transform.SetParent(go.transform, false);
                smokeGo.transform.localPosition = Vector3.up * 0.25f;
                var ps = smokeGo.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.0f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                main.startColor = new Color(0.14f, 0.14f, 0.14f, 0.65f);
                main.maxParticles = 18;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = ps.emission;
                emission.rateOverTime = 12f;
                smokeGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                LR2FxLibrary.ApplyFlipbook(ps, lib.smokeLitTiles, 1f);
                var pr = smokeGo.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = lib.smokeLit;
                pr.shadowCastingMode = ShadowCastingMode.Off;
                pr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                ps.Play();
            }
            else if (lib != null && lib.packSparks != null)
            {
                PackFx.Spawn(lib.packSparks, worldAt, Quaternion.LookRotation(Vector3.up), 0.75f, 1.6f);
            }

            if (!KillcamDirector.IsPlaying)
            {
                ExplosionFlash.Spawn(worldAt + Vector3.up * 0.25f, new Color(1f, 0.58f, 0.20f), 18000f, 6.5f, 1.2f);
                LR2BreakSounds.ChunkOff(worldAt, SurfaceType.Metal);
            }
            return go;
        }

        public static void StopBurn(ref GameObject burnGo)
        {
            if (burnGo == null) return;
            Destroy(burnGo);
            burnGo = null;
        }

        // ------------------------------------------------------------------------------------------------ concrete rebar stubs

        public static void SpawnRebarStubs(Transform parent, Vector3 localAt, Vector3 localOut, uint seed)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || parent == null) return;
            EnsurePrimitives();
            if (s_cylinderMesh == null || s_rebarMat == null) return;

            int count = 2 + (int)(seed & 1u);
            Vector3 outDir = localOut.sqrMagnitude > 1e-4f ? localOut.normalized : Vector3.up;
            Vector3 side = Vector3.Cross(outDir, Mathf.Abs(outDir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 up = Vector3.Cross(side, outDir).normalized;

            for (int i = 0; i < count; i++)
            {
                float len = Mathf.Lerp(0.14f, 0.28f, Hash01(seed, (uint)(i * 3 + 1)));
                float offS = (Hash01(seed, (uint)(i * 3 + 2)) - 0.5f) * 0.18f;
                float offU = (Hash01(seed, (uint)(i * 3 + 3)) - 0.5f) * 0.10f;
                Vector3 bend = (outDir + side * (Hash01(seed, (uint)(i + 17)) - 0.5f) * 0.6f + up * (Hash01(seed, (uint)(i + 29)) - 0.5f) * 0.6f).normalized;

                var go = new GameObject("LR2PropFx_Rebar") { layer = LR2Layers.Debris };
                go.transform.SetParent(parent, false);
                go.transform.localPosition = localAt + side * offS + up * offU + bend * (len * 0.35f);
                go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, bend);
                go.transform.localScale = new Vector3(0.014f, len * 0.5f, 0.014f);
                go.AddComponent<MeshFilter>().sharedMesh = s_cylinderMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = s_rebarMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            }
        }

        // ------------------------------------------------------------------------------------------------ glass crack overlay

        public static void SpawnGlassCrack(Transform parent, Vector3 localAt, Vector3 localNormal, float size, uint seed)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || parent == null) return;
            var lib = SurfaceLibrary.Instance;
            if (lib == null || lib.glassCrackMaterial == null) return;
            EnsurePrimitives();
            if (s_quadMesh == null) return;

            Vector3 n = localNormal.sqrMagnitude > 1e-4f ? localNormal.normalized : Vector3.forward;
            var go = new GameObject("LR2PropFx_GlassCrack") { layer = LR2Layers.Debris };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localAt + n * 0.008f;
            go.transform.localRotation = Quaternion.LookRotation(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right)
                                         * Quaternion.Euler(0f, 0f, Hash01(seed, 53u) * 360f);
            go.transform.localScale = new Vector3(size, size, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = s_quadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = lib.glassCrackMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
        }

        private static void EnsurePrimitives()
        {
            if (s_cylinderMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tmp.SetActive(false);
                s_cylinderMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
            if (s_quadMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
                tmp.SetActive(false);
                s_quadMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
            if (s_rebarMat == null)
            {
                var sh = Shader.Find("HDRP/Lit");
                if (sh == null) return;
                s_rebarMat = new Material(sh) { name = "M_LR2_PropRebar", hideFlags = HideFlags.HideAndDontSave };
                s_rebarMat.SetColor("_BaseColor", new Color(0.34f, 0.18f, 0.10f, 1f));
                if (s_rebarMat.HasProperty("_Metallic")) s_rebarMat.SetFloat("_Metallic", 0.3f);
                if (s_rebarMat.HasProperty("_Smoothness")) s_rebarMat.SetFloat("_Smoothness", 0.22f);
            }
        }

        internal static float Hash01(uint seed, uint salt)
        {
            unchecked
            {
                uint h = seed ^ (salt * 0x9E3779B9u);
                h ^= h >> 16;
                h *= 0x85EBCA6Bu;
                h ^= h >> 13;
                h *= 0xC2B2AE35u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777216f;
            }
        }
    }

    /// <summary>
    /// B439: Gas bottle / fire extinguisher jet propulsion. Accelerates along the nozzle axis with deterministic wobble,
    /// vents pressurized gas, and triggers the delayed explosion callback when the jet ends or impacts hard.
    /// </summary>
    public sealed class LR2PropJet : MonoBehaviour
    {
        private Rigidbody _rb;
        private float _elapsed;
        private float _duration;
        private float _nextPuff;
        private uint _seed;
        private bool _done;
        private bool _explosive;
        private bool _authority;
        private Action<Vector3> _onDetonate;
        private int _dangerId;
        private AudioSource _hissSrc;

        public void Init(Rigidbody rb, float duration, uint seed, bool explosive, bool authority, Action<Vector3> onDetonate)
        {
            _rb = rb;
            _duration = Mathf.Max(0.2f, duration);
            _seed = seed;
            _explosive = explosive;
            _authority = authority;
            _onDetonate = onDetonate;
            _elapsed = 0f;
            _nextPuff = 0f;
            _done = false;
            if (LR2GreatBlastGate.Enabled)
            {
                _dangerId = LR2BlastDanger.Register(transform.position, 6.5f, Time.time + _duration + 0.5f);
                if (!KillcamDirector.IsPlaying && LR2GreatBlastAudio.GasHiss != null)
                    _hissSrc = LR2GreatBlastAudio.AttachLoop(transform, LR2GreatBlastAudio.GasHiss, 0.72f, 3f, 34f, 88);
            }
        }

        private void OnDestroy()
        {
            if (_dangerId > 0) { LR2BlastDanger.Remove(_dangerId); _dangerId = 0; }
            if (_hissSrc != null) { _hissSrc.Stop(); _hissSrc = null; }
        }

        private void FixedUpdate()
        {
            if (_done || _rb == null) return;
            float dt = Time.fixedDeltaTime;
            _elapsed += dt;
            if (_dangerId > 0) LR2BlastDanger.UpdatePos(_dangerId, transform.position, Time.time + (_duration - _elapsed) + 0.5f);
            if (_elapsed < _duration)
            {
                Vector3 thrust = -transform.up * 15f;
                _rb.AddForce(thrust, ForceMode.Acceleration);
                if (_rb.linearVelocity.sqrMagnitude > 14f * 14f)
                    _rb.linearVelocity = _rb.linearVelocity.normalized * 14f;
                Vector3 wobble = new Vector3(
                    LR2PropFx.Hash01(_seed, 1u) - 0.5f,
                    LR2PropFx.Hash01(_seed, 2u) - 0.5f,
                    LR2PropFx.Hash01(_seed, 3u) - 0.5f) * 9f;
                _rb.AddTorque(wobble, ForceMode.Acceleration);

                if (Time.time >= _nextPuff)
                {
                    _nextPuff = Time.time + 0.12f;
                    var lib = LR2FxLibrary.Instance;
                    if (lib != null && lib.packSteam != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && !KillcamDirector.IsPlaying)
                        PackFx.Spawn(lib.packSteam, transform.position + transform.up * 0.28f, Quaternion.LookRotation(transform.up), 0.35f, 0.7f);
                }
                return;
            }
            Finish();
        }

        private void OnCollisionEnter(Collision c)
        {
            if (_done || _elapsed < 0.35f) return;
            if (c.relativeVelocity.magnitude > 4.5f) Finish();
        }

        private void Finish()
        {
            if (_done) return;
            _done = true;
            if (_dangerId > 0) { LR2BlastDanger.Remove(_dangerId); _dangerId = 0; }
            if (_hissSrc != null) { _hissSrc.Stop(); _hissSrc = null; }
            Vector3 at = transform.position;
            if (_explosive && LR2GreatBlastGate.Enabled && !KillcamDirector.IsPlaying)
            {
                ExplosionFlash.Spawn(at + Vector3.up * 0.3f, new Color(0.86f, 0.94f, 1f), 110000f, 18f, 0.25f);
                LR2GreatBlastAudio.PlayGasPop(at);
            }
            if (_explosive && _authority && _onDetonate != null)
            {
                var cb = _onDetonate;
                _onDetonate = null;
                cb(at);
                Destroy(gameObject);
            }
        }
    }

    /// <summary>B439: Plays at most two quiet material impact sounds when a loose modular part bounces.</summary>
    public sealed class LR2PropDebrisAudio : MonoBehaviour
    {
        private SurfaceType _surface;
        private int _hits;
        private float _lastHit = -1f;
        private uint _seed;

        public void Init(SurfaceType surface, uint seed)
        {
            _surface = surface;
            _seed = seed;
            _hits = 0;
            _lastHit = -1f;
        }

        private void OnCollisionEnter(Collision c)
        {
            if (_hits >= 2 || KillcamDirector.IsPlaying) return;
            float speed = c.relativeVelocity.magnitude;
            if (speed < 0.9f || Time.time - _lastHit < 0.09f) return;
            _lastHit = Time.time;
            var lib = SurfaceLibrary.Instance;
            var fx = lib != null ? lib.Get(_surface) : null;
            if (fx == null || fx.impactSound == null || !fx.impactSound.IsValid) return;
            Vector3 pt = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            float vol = Mathf.Clamp(speed / 5f, 0.18f, 0.75f) * (_hits == 0 ? 1f : 0.45f);
            float pitch = Mathf.Lerp(0.92f, 1.08f, LR2PropFx.Hash01(_seed, (uint)(_hits + 11)));
            LR2Audio.PlayAt(fx.impactSound, pt, vol, 0f, false, pitch);
            _hits++;
        }
    }
}
