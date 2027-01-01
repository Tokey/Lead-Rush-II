using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// User 12-19: "maybe have tactical glow lights of different kinds and stuff falling around where there are no lights in the
    /// scene". Left-behind light on the floor of the dark parts of a map: chemlights (green, amber, a few blue), red road flares that
    /// burn and flicker, and now and then a dropped torch whose beam lies along the floor. Each one is a thing you can see (a stick,
    /// a flare, a torch) with its light beside it, so no light floats with nothing under it (user 12-19: "make sure if u put a light,
    /// it makes sense").
    /// <para>Where: on the walkable floor (the navigation mesh), at least 9 m from any light of the map, 8 m from each other and 5 m
    /// from a flag; the same places every time on a map (a fixed seed per map). A chemlight or flare needs open floor all round
    /// within its light's reach (rays at knee and chest height and up), so its light never reaches through a wall or a ceiling to
    /// the other side; the torch casts shadows instead. All lie on the debris layer with a light body: a blast or a kick moves them
    /// and their light goes with them.</para>
    /// <para>Live play and <c>-lr2Look</c> or <c>-lr2Glows</c> picture runs; <c>-lr2NoGlows</c> turns them off, <c>-lr2GlowCount N</c>
    /// asks for another number.</para>
    /// </summary>
    public sealed class LR2TacticalGlows : MonoBehaviour
    {
        public static int LastCount { get; private set; }

        private static bool Enabled => !LR2RunFlags.HasFlag("-lr2NoGlows")
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2Glows"));

        private enum Kind { ChemGreen, ChemAmber, ChemBlue, Flare, Torch }

        private struct Spec
        {
            public Color light, glow;
            public float lumen, range, nits;
        }

        private static readonly Spec[] Specs =
        {
            new Spec { light = new Color(0.35f, 1f, 0.30f), glow = new Color(0.45f, 1f, 0.35f), lumen = 70f, range = 3.2f, nits = 260f },    // green chemlight
            new Spec { light = new Color(1f, 0.62f, 0.12f), glow = new Color(1f, 0.70f, 0.20f), lumen = 70f, range = 3.2f, nits = 260f },    // amber chemlight
            new Spec { light = new Color(0.30f, 0.62f, 1f), glow = new Color(0.40f, 0.70f, 1f), lumen = 60f, range = 3.0f, nits = 240f },    // blue chemlight
            new Spec { light = new Color(1f, 0.22f, 0.10f), glow = new Color(1f, 0.32f, 0.16f), lumen = 520f, range = 5.5f, nits = 900f },   // road flare
            new Spec { light = new Color(1f, 0.93f, 0.82f), glow = new Color(1f, 0.95f, 0.88f), lumen = 380f, range = 10f, nits = 700f },    // torch
        };

        private static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        private readonly List<Glow> _glows = new List<Glow>();
        private static Material[] s_glowMats;
        private static Material s_casing;

        private sealed class Glow
        {
            public Kind kind;
            public Light light;
            public Renderer hot;
            public Rigidbody body;
            public float baseLumen, seed;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            LastCount = 0;
            s_glowMats = null;
            s_casing = null;
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || !Enabled) return;
            string n = City.LR2City.Key(scene);       // B426
            if (n != "LR2_Foundry" && n != "LR2_Deadsector" && n != "LR2_Saltworks" && n != "LR2_TestRange" && n != "LR2_Manhattan" && n != "LR2_Mars" && n != "LR2_Moon" && n != "LR2_Jungle" && n != "LR2_Desert") return;
            var go = new GameObject("[LR2 Tactical Glows]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LR2TacticalGlows>();
        }

        private IEnumerator Start()
        {
            // the lamps first: LR2LampSet retires the ones nothing holds one frame after the load
            yield return null;
            yield return null;
            Physics.SyncTransforms();
            Place();
        }

        // ------------------------------------------------------------------ where

        private void Place()
        {
            var tri = NavMesh.CalculateTriangulation();
            if (tri.indices == null || tri.indices.Length < 3) { Debug.Log("[LR2] Tactical glows: no navigation mesh, none placed"); return; }
            int triCount = tri.indices.Length / 3;
            var cum = new float[triCount];
            float total = 0f;
            for (int i = 0; i < triCount; i++)
            {
                Vector3 a = tri.vertices[tri.indices[i * 3]], b = tri.vertices[tri.indices[i * 3 + 1]], c = tri.vertices[tri.indices[i * 3 + 2]];
                total += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                cum[i] = total;
            }
            if (total < 50f) return;

            // every light already there, and the flags
            var lit = new List<Vector3>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var l in root.GetComponentsInChildren<Light>(false))
                    // review q133: no test on intensity, a flickering lamp may be in its dark beat right now
                    if ((l.type == LightType.Point || l.type == LightType.Spot) && l.enabled) lit.Add(l.transform.position);
            var flags = new List<Vector3>();
            foreach (var f in FindObjectsByType<LR2.Game.FlagZoneController>()) flags.Add(f.transform.position);

            int want = Mathf.RoundToInt(LR2RunFlags.Number("-lr2GlowCount", Mathf.Clamp(total / 300f, 6f, 14f)));
            var rng = new System.Random(Hash(gameObject.scene.name) ^ 0x6c72);
            var placed = new List<Vector3>();
            int torches = 0, flares = 0;
            var counts = new int[Specs.Length];
            for (int attempt = 0; attempt < want * 80 && placed.Count < want; attempt++)
            {
                float pick = (float)rng.NextDouble() * total;
                int t = System.Array.BinarySearch(cum, pick);
                if (t < 0) t = ~t;
                t = Mathf.Clamp(t, 0, triCount - 1);
                Vector3 a = tri.vertices[tri.indices[t * 3]], b = tri.vertices[tri.indices[t * 3 + 1]], c = tri.vertices[tri.indices[t * 3 + 2]];
                float u = (float)rng.NextDouble(), v = (float)rng.NextDouble();
                if (u + v > 1f) { u = 1f - u; v = 1f - v; }
                Vector3 p = a + (b - a) * u + (c - a) * v;

                if (Near(lit, p, 9f) || Near(placed, p, 8f) || Near(flags, p, 5f)) continue;
                if (!Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out var floor, 2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                if (floor.normal.y < 0.88f) continue;

                double roll = rng.NextDouble();
                Kind kind = roll < 0.34 ? Kind.ChemGreen : roll < 0.58 ? Kind.ChemAmber : roll < 0.70 ? Kind.ChemBlue : roll < 0.90 ? Kind.Flare : Kind.Torch;
                if (kind == Kind.Flare && flares >= 3) kind = Kind.ChemAmber;
                // the desert is seen in daylight: a flare on the sand reads as a red smear on the lens
                if (kind == Kind.Flare && Desert.DesertSandstorm.Active) kind = Kind.ChemAmber;
                if (kind == Kind.Torch && torches >= 2) kind = Kind.ChemGreen;
                float yaw = (float)rng.NextDouble() * 360f;
                if (kind != Kind.Torch && !Open(floor.point, Specs[(int)kind].range)) continue;
                // a torch's beam needs 3 m of floor in front of it; past that it may meet a wall (it casts shadows, nothing leaks)
                if (kind == Kind.Torch && Physics.Raycast(floor.point + Vector3.up * 0.1f, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, 3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;

                Spawn(kind, floor.point, floor.normal, yaw, (float)rng.NextDouble());
                placed.Add(floor.point);
                lit.Add(floor.point);
                counts[(int)kind]++;
                if (kind == Kind.Flare) flares++;
                if (kind == Kind.Torch) torches++;
            }
            LastCount = placed.Count;
            Debug.Log($"[LR2] Tactical glows: {placed.Count} of {want} on {gameObject.scene.name} (chemlights green {counts[0]}, amber {counts[1]}, blue {counts[2]}; flares {counts[3]}; torches {counts[4]}; walkable floor {total:0} m2)");
        }

        private static bool Near(List<Vector3> list, Vector3 p, float d)
        {
            float d2 = d * d;
            for (int i = 0; i < list.Count; i++) if ((list[i] - p).sqrMagnitude < d2) return true;
            return false;
        }

        /// <summary>Nothing within the light's reach round it (eight ways at knee and chest height) and over it.</summary>
        private static bool Open(Vector3 p, float reach)
        {
            for (int h = 0; h < 2; h++)
            {
                Vector3 from = p + Vector3.up * (h == 0 ? 0.35f : 1.3f);
                for (int i = 0; i < 8; i++)
                {
                    Vector3 dir = Quaternion.Euler(0f, i * 45f + 22.5f * h, 0f) * Vector3.forward;
                    if (Physics.Raycast(from, dir, reach, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return false;
                }
            }
            return !Physics.Raycast(p + Vector3.up * 0.2f, Vector3.up, reach, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
        }

        private static int Hash(string s)
        {
            unchecked
            {
                int h = (int)2166136261;
                for (int i = 0; i < s.Length; i++) h = (h ^ s[i]) * 16777619;
                return h & 0x7fffffff;
            }
        }

        // ------------------------------------------------------------------ what

        private void Spawn(Kind kind, Vector3 at, Vector3 normal, float yaw, float seed)
        {
            var spec = Specs[(int)kind];
            Quaternion lie = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, yaw, 0f);
            var root = new GameObject($"Glow_{kind}");
            root.transform.SetParent(transform, false);
            root.layer = LR2Layers.Debris;
            Renderer hot;
            float lift;
            Vector3 lightAt;
            Quaternion lightTurn = Quaternion.identity;
            if (kind <= Kind.ChemBlue)
            {
                // a 15 cm stick, lying down
                lift = 0.013f;
                hot = Part(PrimitiveType.Capsule, "Stick", root.transform, Vector3.zero, new Vector3(0.026f, 0.075f, 0.026f), Quaternion.Euler(90f, 0f, 0f), GlowMat(kind));
                lightAt = new Vector3(0f, 0.05f, 0f);
            }
            else if (kind == Kind.Flare)
            {
                // a 22 cm red casing, the burning end bare
                lift = 0.018f;
                Part(PrimitiveType.Cylinder, "Casing", root.transform, new Vector3(0f, 0f, -0.02f), new Vector3(0.034f, 0.09f, 0.034f), Quaternion.Euler(90f, 0f, 0f), Casing());
                hot = Part(PrimitiveType.Sphere, "Burn", root.transform, new Vector3(0f, 0.004f, 0.085f), new Vector3(0.04f, 0.04f, 0.05f), Quaternion.identity, GlowMat(kind));
                lightAt = new Vector3(0f, 0.12f, 0.1f);
            }
            else
            {
                // a torch on its side, the lens towards yaw
                lift = 0.019f;
                Part(PrimitiveType.Cylinder, "Body", root.transform, Vector3.zero, new Vector3(0.036f, 0.075f, 0.036f), Quaternion.Euler(90f, 0f, 0f), Casing());
                hot = Part(PrimitiveType.Cylinder, "Lens", root.transform, new Vector3(0f, 0f, 0.076f), new Vector3(0.042f, 0.004f, 0.042f), Quaternion.Euler(90f, 0f, 0f), GlowMat(kind));
                lightAt = new Vector3(0f, 0.01f, 0.09f);
                lightTurn = Quaternion.Euler(-3f, 0f, 0f);
            }
            root.transform.SetPositionAndRotation(at + normal * lift, lie);

            var col = root.AddComponent<CapsuleCollider>();
            col.direction = 2;
            col.radius = kind <= Kind.ChemBlue ? 0.013f : 0.018f;
            col.height = kind <= Kind.ChemBlue ? 0.15f : kind == Kind.Flare ? 0.22f : 0.16f;
            var body = root.AddComponent<Rigidbody>();
            body.mass = kind <= Kind.ChemBlue ? 0.04f : 0.25f;
            body.linearDamping = 0.4f;
            body.angularDamping = 0.6f;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.Sleep();

            var lg = new GameObject("Light");
            lg.transform.SetParent(root.transform, false);
            lg.transform.SetLocalPositionAndRotation(lightAt, lightTurn);
            var l = lg.AddComponent<Light>();
            l.type = kind == Kind.Torch ? LightType.Spot : LightType.Point;
            l.useColorTemperature = false;
            l.color = spec.light;
            l.lightUnit = LightUnit.Lumen;
            l.intensity = spec.lumen;
            l.range = spec.range;
            if (kind == Kind.Torch) { l.spotAngle = 40f; l.innerSpotAngle = 14f; }
            l.shadows = kind == Kind.Torch ? LightShadows.Soft : LightShadows.None;
            if (!lg.TryGetComponent(out HDAdditionalLightData hd)) hd = lg.AddComponent<HDAdditionalLightData>();
            hd.fadeDistance = 40f;
            hd.volumetricDimmer = kind == Kind.Torch ? 0.8f : 0.5f;
            if (kind == Kind.Torch) { hd.shadowFadeDistance = 22f; hd.SetShadowResolutionOverride(true); hd.SetShadowResolution(256); }
            // a torch beam has its reflector's rings (LR2LampCookies); it stays as bright on average
            float lumen = spec.lumen;
            if (kind == Kind.Torch) { lumen *= LR2LampCookies.Apply(l, LR2LampCookies.Kind.Torch, (uint)(Mathf.Abs(seed) * 7919f) << 7); l.intensity = lumen; }

            _glows.Add(new Glow { kind = kind, light = l, hot = hot, body = body, baseLumen = lumen, seed = seed * 100f });
        }

        private static Renderer Part(PrimitiveType shape, string name, Transform parent, Vector3 at, Vector3 size, Quaternion turn, Material mat)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.layer = LR2Layers.Debris;
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(at, turn);
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        private static Material GlowMat(Kind kind)
        {
            s_glowMats ??= new Material[Specs.Length];
            ref Material m = ref s_glowMats[(int)kind];
            if (m != null) return m;
            var spec = Specs[(int)kind];
            m = new Material(Shader.Find("HDRP/Lit")) { name = $"LR2 Glow {kind}", hideFlags = HideFlags.DontSave };
            m.SetColor("_BaseColor", Color.Lerp(spec.glow, Color.white, 0.3f));
            m.SetFloat("_Smoothness", 0.55f);
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, spec.glow);
            HDMaterial.SetEmissiveIntensity(m, spec.nits, EmissiveIntensityUnit.Nits);
            m.SetFloat("_EmissiveExposureWeight", 0.95f);   // as the lamps (0.983): mostly holds its brightness on the screen
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        private static Material Casing()
        {
            if (s_casing != null) return s_casing;
            s_casing = new Material(Shader.Find("HDRP/Lit")) { name = "LR2 Glow Casing", hideFlags = HideFlags.DontSave };
            s_casing.SetColor("_BaseColor", new Color(0.22f, 0.05f, 0.04f));
            s_casing.SetFloat("_Smoothness", 0.35f);
            HDMaterial.ValidateMaterial(s_casing);
            return s_casing;
        }

        // ------------------------------------------------------------------ alive

        private MaterialPropertyBlock _block;

        private void Update()
        {
            float now = Time.time;
            for (int i = 0; i < _glows.Count; i++)
            {
                var g = _glows[i];
                if (g.light == null) continue;
                if (g.kind == Kind.Flare)
                {
                    // a flare burns unevenly: a fast flutter on a slow breath, and now and then it spits
                    float f = 0.72f + 0.18f * Mathf.PerlinNoise(now * 1.3f, g.seed) + 0.16f * Mathf.PerlinNoise(now * 17f, g.seed + 3.1f);
                    if (Mathf.PerlinNoise(now * 5f, g.seed + 9.7f) > 0.78f) f += 0.25f;
                    g.light.intensity = g.baseLumen * f;
                    _block ??= new MaterialPropertyBlock();
                    if (g.hot != null)
                    {
                        g.hot.GetPropertyBlock(_block);
                        _block.SetColor(EmissiveId, Specs[(int)Kind.Flare].glow.linear * (Specs[(int)Kind.Flare].nits * f));
                        g.hot.SetPropertyBlock(_block);
                    }
                }
            }
        }
    }
}
