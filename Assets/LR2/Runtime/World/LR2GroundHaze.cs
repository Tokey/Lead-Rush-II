using System.Collections;
using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B353 (user 12-22: "constant slight dust steam fog like bf6, always on some parts of the map, not too thick, only on bottom, faint
    /// but reactive", "needs to be especially visible under light"): thin dust, and steam near the leaking pipes, that lies on the
    /// floor in some places of every map.
    /// <list type="bullet">
    /// <item>Where: about twenty flat patches of 4 to 8 m, found once per map (always the same ones): first under the lamps, then under
    /// the steam leaks, then scattered. Only on level floor. Knee high, and never thicker than a set share of the picture.</item>
    /// <item>Light: the sun, the sky, up to four lamps a patch, explosions and muzzle flashes light it from inside. A lamp that is
    /// shot out leaves its patch dark.</item>
    /// <item>What stirs it: soldiers who walk or run through it, rounds that pass low over the floor, the blast of a muzzle near the
    /// ground, impacts, grenades, walls that come down. A small map round the viewer keeps the air speed, how far the haze is blown
    /// away and the dust thrown up; it closes again in a few seconds.</item>
    /// </list>
    /// Look only: bots do not see it and nothing is logged. Off with <c>-lr2NoGroundHaze</c>; scripted runs need <c>-lr2Look</c> or
    /// <c>-lr2GroundHaze</c>. <c>-lr2HazeGain X</c> makes it thicker or thinner (1).
    /// </summary>
    public sealed class LR2GroundHaze : MonoBehaviour
    {
        private const int MaxPatches = 22, Cells = 256, MaxLines = 24, MaxLamps = 4;
        private const float MapSize = 51.2f, FadeFrom = 34f, FadeTo = 52f;

        private sealed class Patch
        {
            public Vector3 place;
            public float radius, height, density, sun, sunNow;
            public bool steam, lamp;
            public MeshRenderer view;
            public readonly List<Light> lights = new List<Light>(MaxLamps);
        }

        public static LR2GroundHaze Instance { get; private set; }
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoGroundHaze") && LR2WeaponFxSettings.Enabled && !Application.isMobilePlatform
            && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2GroundHaze"));
        /// <summary>For a comparison of what the haze costs (LR2CompareRun).</summary>
        internal static bool Hidden;
        private static bool? s_enabled;

        private readonly List<Patch> _patches = new List<Patch>(MaxPatches);
        private readonly Vector4[] _line = new Vector4[MaxLines], _push = new Vector4[MaxLines], _give = new Vector4[MaxLines];
        private int _lines;
        private readonly Vector4[] _lampPos = new Vector4[MaxLamps], _lampColor = new Vector4[MaxLamps], _lampDir = new Vector4[MaxLamps];
        private readonly Dictionary<Combatant, Vector3> _was = new Dictionary<Combatant, Vector3>();
        private Material _mat;
        private Mesh _box;
        private Texture2D _noise;
        private RenderTexture _now, _next;
        private CommandBuffer _cmd;
        private MaterialPropertyBlock _block;
        private Vector2 _corner;
        private Vector4 _wind;
        private float _gain = 1f, _muzzleAt = -9f, _wetness;
        private Vector3 _muzzle;
        private int _turn;
        private bool _ready;

        private static readonly int IdPlace = Shader.PropertyToID("_HazePlace"), IdLook = Shader.PropertyToID("_HazeLook"), IdColor = Shader.PropertyToID("_HazeColor"),
            IdLampPos = Shader.PropertyToID("_HazeLampPos"), IdLampColor = Shader.PropertyToID("_HazeLampColor"), IdLampDir = Shader.PropertyToID("_HazeLampDir"),
            IdStir = Shader.PropertyToID("_HazeStir"), IdStirAt = Shader.PropertyToID("_HazeStirAt"), IdWind = Shader.PropertyToID("_HazeWind"),
            IdMuzzlePos = Shader.PropertyToID("_HazeMuzzlePos"), IdMuzzleColor = Shader.PropertyToID("_HazeMuzzleColor"),
            IdOld = Shader.PropertyToID("_HazeOld"), IdStep = Shader.PropertyToID("_HazeStep"), IdCorner = Shader.PropertyToID("_HazeCorner"), IdCount = Shader.PropertyToID("_HazeCount"),
            IdLine = Shader.PropertyToID("_HazeLine"), IdPush = Shader.PropertyToID("_HazePush"), IdGive = Shader.PropertyToID("_HazeGive");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Instance = null; Hidden = false; }

        /// <summary>Called when a match starts, next to the other small effects of a map.</summary>
        public static void Ensure()
        {
            if (Instance != null || !Enabled) return;
            var shader = Resources.Load<Shader>("LR2/LR2_GroundHaze");
            if (shader == null || !shader.isSupported) { Debug.Log("[LR2] B353 ground haze: no shader, off"); s_enabled = false; return; }
            var haze = new GameObject("[LR2 Ground Haze]").AddComponent<LR2GroundHaze>();
            haze._mat = new Material(shader) { name = "LR2 Ground Haze", hideFlags = HideFlags.DontSave };
        }

        public static string Describe() => Instance == null ? "ground haze off" : Instance.Text();

        private string Text()
        {
            int lamp = 0, steam = 0, seen = 0;
            foreach (var p in _patches) { if (p.lamp) lamp++; if (p.steam) steam++; if (p.view != null && p.view.enabled) seen++; }
            return $"ground haze: {_patches.Count} patches ({lamp} under lamps, {steam} steam), {seen} near";
        }

        /// <summary>For the picture runs: the places, brightest kind first.</summary>
        public static IEnumerable<(Vector3 place, float radius, string kind)> Places()
        {
            if (Instance == null) yield break;
            foreach (var p in Instance._patches) yield return (p.place, p.radius, p.lamp ? "lamp" : p.steam ? "steam" : p.sun > 0.5f ? "sun" : "shade");
        }

        private void Awake() => Instance = this;

        private IEnumerator Start()
        {
            // the lamps and the pipes of the map set themselves up in the first frames
            yield return null;
            yield return null;
            _gain = Mathf.Clamp(LR2RunFlags.Number("-lr2HazeGain", 1f), 0f, 4f);
            _block = new MaterialPropertyBlock();
            _cmd = new CommandBuffer { name = "LR2 ground haze" };
            _box = Box();
            _noise = Noise();
            _mat.SetTexture("_HazeNoise", _noise);
            _now = Map("LR2 haze stir a");
            _next = Map("LR2 haze stir b");
            FindPlaces();
            GameEvents.ShotFired += OnShot;
            GameEvents.Noise += OnNoise;
            _ready = true;
            Debug.Log("[LR2] B353 " + Text());
        }

        private void OnDestroy()
        {
            GameEvents.ShotFired -= OnShot;
            GameEvents.Noise -= OnNoise;
            if (Instance == this) Instance = null;
            if (_mat != null) Destroy(_mat);
            if (_box != null) Destroy(_box);
            if (_noise != null) Destroy(_noise);
            if (_now != null) { _now.Release(); Destroy(_now); }
            if (_next != null) { _next.Release(); Destroy(_next); }
            _cmd?.Release();
        }

        // ------------------------------------------------------------------------------------------------ where it lies

        private void FindPlaces()
        {
            var rng = new System.Random(WallBreach.StableHash(gameObject.scene.name) & 0x7FFFFFFF);
            var lamps = new List<Light>();
            foreach (var l in FindObjectsByType<Light>())
            {
                if (!l.enabled || l.intensity <= 0f || (l.type != LightType.Point && l.type != LightType.Spot)) continue;
                // lights with no lamp to be seen are kept out of the fog as well (LR2FillLights)
                if (l.TryGetComponent(out HDAdditionalLightData hd) && !hd.affectsVolumetric) continue;
                if (l.GetComponentInParent<Combatant>() != null) continue;
                lamps.Add(l);
            }
            // a fixed order: the search returns them in any
            lamps.Sort((a, b) => Order(a.transform.position, b.transform.position));
            Shuffle(lamps, rng);
            foreach (var l in lamps)
            {
                if (_patches.Count >= 10) break;
                Vector3 p = l.transform.position;
                Vector3 aim = l.type == LightType.Spot && l.transform.forward.y < -0.2f ? l.transform.forward : Vector3.down;
                if (Physics.Raycast(p + aim * 0.35f, aim, out var hit, 9f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && Add(hit.point, Mathf.Lerp(3.8f, 6f, (float)rng.NextDouble()), false, true, rng)) continue;
            }
            var spots = MapAmbientFx.Instance != null ? MapAmbientFx.Instance.SteamSpots : new List<(Vector3 point, Vector3 normal)>();
            foreach (var (point, normal) in spots)
                if (Physics.Raycast(point + normal * 0.6f, Vector3.down, out var hit, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    Add(hit.point, 4.5f, true, false, rng);

            var tri = NavMesh.CalculateTriangulation();
            int count = tri.indices.Length / 3;
            for (int tries = 0; tries < 260 && count > 0 && _patches.Count < MaxPatches; tries++)
            {
                int t = rng.Next(count) * 3;
                float a = (float)rng.NextDouble(), b = (float)rng.NextDouble();
                if (a + b > 1f) { a = 1f - a; b = 1f - b; }
                Vector3 v0 = tri.vertices[tri.indices[t]], v1 = tri.vertices[tri.indices[t + 1]], v2 = tri.vertices[tri.indices[t + 2]];
                Vector3 p = v0 + (v1 - v0) * a + (v2 - v0) * b;
                if (Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out var hit, 2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    Add(hit.point, Mathf.Lerp(4.5f, 8f, (float)rng.NextDouble()), false, false, rng);
            }
            foreach (var p in _patches) Lamps(p, lamps);
        }

        private static int Order(Vector3 a, Vector3 b)
        {
            int c = a.x.CompareTo(b.x);
            if (c == 0) c = a.z.CompareTo(b.z);
            return c != 0 ? c : a.y.CompareTo(b.y);
        }

        private static void Shuffle(List<Light> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private static readonly List<float> s_floor = new List<float>(16);

        /// <summary>A patch here, if the floor is level enough and no other lies there already.</summary>
        private bool Add(Vector3 at, float radius, bool steam, bool lamp, System.Random rng)
        {
            foreach (var p in _patches)
                if (Mathf.Abs(p.place.y - at.y) < 2f && new Vector2(p.place.x - at.x, p.place.z - at.z).magnitude < (p.radius + radius) * 0.72f) return false;
            s_floor.Clear();
            s_floor.Add(at.y);
            int asked = 0;
            for (int ring = 0; ring < 2; ring++)
                for (int k = 0; k < 8; k++)
                {
                    float ang = (k + ring * 0.5f) * Mathf.PI / 4f, r = radius * (ring == 0 ? 0.4f : 0.75f);
                    Vector3 from = at + new Vector3(Mathf.Cos(ang) * r, 0.7f, Mathf.Sin(ang) * r);
                    asked++;
                    if (Physics.Raycast(from, Vector3.down, out var hit, 1.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) s_floor.Add(hit.point.y);
                }
            s_floor.Sort();
            float floor = s_floor[s_floor.Count / 2];
            int level = 0;
            foreach (float y in s_floor) if (Mathf.Abs(y - floor) < 0.18f) level++;
            if (level < (asked + 1) * 0.6f) return false;

            var patch = new Patch
            {
                place = new Vector3(at.x, floor, at.z), radius = radius, steam = steam, lamp = lamp,
                height = (steam ? 0.95f : 0.62f) + 0.2f * (float)rng.NextDouble(),
                density = (steam ? 1.0f : 0.70f) * (0.8f + 0.5f * (float)rng.NextDouble()),
            };
            patch.sun = patch.sunNow = Sun(patch);
            var go = new GameObject("Haze " + _patches.Count);
            go.transform.SetParent(transform, false);
            go.transform.position = patch.place + Vector3.up * (patch.height * 0.75f - 0.03f);
            go.transform.localScale = new Vector3(radius * 2f, patch.height * 1.5f + 0.06f, radius * 2f);
            go.AddComponent<MeshFilter>().sharedMesh = _box;
            var r2 = go.AddComponent<MeshRenderer>();
            r2.sharedMaterial = _mat;
            r2.shadowCastingMode = ShadowCastingMode.Off;
            r2.receiveShadows = false;
            r2.lightProbeUsage = LightProbeUsage.Off;
            r2.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r2.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r2.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            r2.enabled = false;
            patch.view = r2;
            _patches.Add(patch);
            return true;
        }

        /// <summary>The share of a patch the sun reaches (five lines toward it; under a roof none).</summary>
        private static float Sun(Patch p)
        {
            var weather = WeatherSystem.Instance;
            var sun = weather != null && weather.SunLight != null ? weather.SunLight : RenderSettings.sun;
            if (sun == null) return LR2Audio.IsIndoors(p.place + Vector3.up) ? 0f : 1f;
            Vector3 to = -sun.transform.forward;
            if (to.y <= 0.02f) return 0f;
            int free = 0;
            for (int k = 0; k < 5; k++)
            {
                float ang = k * Mathf.PI / 2f, r = k == 4 ? 0f : p.radius * 0.5f;
                Vector3 from = p.place + new Vector3(Mathf.Cos(ang) * r, 0.35f, Mathf.Sin(ang) * r);
                if (!Physics.Raycast(from, to, 120f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) free++;
            }
            return free / 5f;
        }

        private static void Lamps(Patch p, List<Light> lamps)
        {
            Vector3 mid = p.place + Vector3.up * 0.4f;
            var near = new List<(float power, Light light)>();
            foreach (var l in lamps)
            {
                Vector3 to = l.transform.position - mid;
                float d = to.magnitude;
                if (d > l.range + p.radius * 0.6f || d < 0.05f) continue;
                if (Physics.Raycast(mid, to / d, d - 0.45f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                near.Add((l.intensity / Mathf.Max(1f, d * d), l));
            }
            near.Sort((a, b) => b.power.CompareTo(a.power));
            for (int i = 0; i < near.Count && i < MaxLamps; i++) p.lights.Add(near[i].light);
        }

        // ------------------------------------------------------------------------------------------------ what stirs it

        private void Stir(Vector3 a, Vector3 b, float radius, float along, float outward, float share, float away, float up)
        {
            if (_lines >= MaxLines) return;
            _line[_lines] = new Vector4(a.x, a.z, b.x, b.z);
            _push[_lines] = new Vector4(radius, along, outward, share);
            _give[_lines++] = new Vector4(away, up, 0f, 0f);
        }

        /// <summary>The nearest patch whose layer this point is in or just above.</summary>
        private bool InHaze(Vector3 at, float above, float beside = 0f)
        {
            foreach (var p in _patches)
            {
                float y = at.y - p.place.y;
                if (y < -0.6f || y > above) continue;
                float dx = at.x - p.place.x, dz = at.z - p.place.z, r = p.radius + beside;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        private void OnShot(ShotEvent e)
        {
            if (!_ready) return;
            Vector3 from = e.origin, dir = (e.roundDirection.sqrMagnitude > 0.5f ? e.roundDirection : e.direction).normalized;
            if (InHaze(from, 2.2f, 2f) && !e.suppressed) { _muzzle = from + dir * 0.6f; _muzzleAt = Time.time; }
            // the blast of the muzzle, when the gun is near the ground
            if (InHaze(from, 1.25f)) Stir(from + dir * 0.4f, from + dir * 2.4f, 0.55f, 3.2f, 0.6f, 0.7f, 0.55f, 0.05f);
            // a round that passes low draws a furrow
            Vector3 end = e.hasEndPoint ? e.endPoint : from + dir * 60f;
            float len = Vector3.Distance(from, end);
            foreach (var p in _patches)
            {
                Vector3 flat = p.place - from; flat.y = 0f;
                Vector2 d2 = new Vector2(dir.x, dir.z);
                float h = d2.magnitude;
                if (h < 0.05f) continue;
                float mid = Mathf.Clamp((flat.x * dir.x + flat.z * dir.z) / (h * h), 0f, len);
                Vector3 close = from + dir * mid;
                float ox = close.x - p.place.x, oz = close.z - p.place.z, off2 = ox * ox + oz * oz;
                if (off2 > p.radius * p.radius) continue;
                float half = Mathf.Sqrt(p.radius * p.radius - off2) / h;
                float t0 = Mathf.Max(0.5f, mid - half), t1 = Mathf.Min(len, mid + half);
                if (t1 <= t0) continue;
                // only where the round is no higher than the layer
                float y0 = from.y + dir.y * t0 - p.place.y, y1 = from.y + dir.y * t1 - p.place.y, top = p.height + 0.25f;
                if (y0 > top && y1 > top) continue;
                if (y0 > top) t0 = Mathf.Lerp(t0, t1, (y0 - top) / (y0 - y1));
                else if (y1 > top) t1 = Mathf.Lerp(t0, t1, (top - y0) / (y1 - y0));
                Stir(from + dir * t0, from + dir * t1, 0.28f, 2.2f, 0.5f, 0.6f, 0.6f, 0f);
            }
        }

        private void OnNoise(NoiseEvent e)
        {
            if (!_ready) return;
            if (e.type == NoiseType.Explosion) Blast(e.position, 5.5f, 1f);
            else if (e.type == NoiseType.Impact && InHaze(e.position, 0.8f)) Stir(e.position, e.position, 0.5f, 0f, 1.6f, 0.5f, 0.2f, 0.22f);
        }

        /// <summary>A blast, or tons of brick that land: the haze is driven out and dust goes up in a ring round it.</summary>
        public static void Blast(Vector3 at, float reach, float power)
        {
            var h = Instance;
            if (h == null || !h._ready || !h.InHaze(at, 3f, reach)) return;
            h.Stir(at, at, reach, 0f, 9f * power, 0.95f, 0.9f * power, 0f);
            for (int k = 0; k < 4; k++)
            {
                Vector3 p = at + Quaternion.Euler(0f, 45f + k * 90f, 0f) * Vector3.forward * (reach * 0.45f);
                h.Stir(p, p, reach * 0.4f, 0f, 0f, 0f, 0f, 0.7f * power);
            }
        }

        /// <summary>For the picture runs: somebody runs from a to b.</summary>
        internal static void TestRun(Vector3 a, Vector3 b, float dt)
        {
            if (Instance != null && Instance._ready) Instance.Stir(a, b, 0.75f, 4.4f, 1.8f, 0.6f, 0.85f, 3.2f * dt);
        }

        private void Soldiers()
        {
            var all = Combatant.All;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null) continue;
                Vector3 p = c.transform.position;
                if (!_was.TryGetValue(c, out var old)) { _was[c] = p; continue; }
                _was[c] = p;
                Vector3 step = p - old;
                float speed = new Vector2(step.x, step.z).magnitude / dt;
                if (speed < 0.4f || speed > 14f || !c.IsAlive || !InHaze(p, 1f)) continue;
                float k = Mathf.Clamp01(speed / 5.5f);
                // the legs push the haze ahead and aside; running opens a lane and kicks up a little dust
                Stir(old - step * 2f, p, 0.50f + 0.25f * k, speed * 0.8f, 0.6f + 1.2f * k, 0.6f, 0.30f + 0.55f * k, 3.2f * k * k * dt);
            }
            if (_was.Count > 96) _was.Clear();
        }

        // ------------------------------------------------------------------------------------------------ every frame

        private void LateUpdate()
        {
            if (!_ready || _patches.Count == 0) return;
            float dt = Time.deltaTime;
            Vector3 eye = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : Vector3.zero;
            var weather = WeatherSystem.Instance;
            _wetness = weather != null ? weather.Wetness : 0f;
            if (dt > 0f)
            {
                Soldiers();
                // one stir map cannot cover both panes of a side-by-side trial: neither is stirred, so they look alike
                if (LR2.Game.SideBySideView.Instance != null) _lines = 0;
                MoveAir(eye, Mathf.Min(dt, 0.05f));
                float wind = 0.05f + Mathf.Abs(WeatherSystem.Wind) * 0.10f;
                _wind += new Vector4(wind * 0.090f, 0.012f * 0.090f, wind * 0.31f * 0.6f, -0.05f * 0.31f) * dt;
                _wind = new Vector4(Mathf.Repeat(_wind.x, 1f), Mathf.Repeat(_wind.y, 1f), Mathf.Repeat(_wind.z, 1f), Mathf.Repeat(_wind.w, 1f));
                _mat.SetVector(IdWind, _wind);
            }
            float flash = 1f - (Time.time - _muzzleAt) / 0.07f;
            _mat.SetVector(IdMuzzlePos, new Vector4(_muzzle.x, _muzzle.y, _muzzle.z, flash > 0f ? 5f : 0f));
            if (flash > 0f)
            {
                // against the light that is there already: seen at night and indoors, faint in the sun
                float cd = Mathf.Clamp(LR2ParticleLightSync.SceneLux * 0.5f, 60f, 2500f) * flash;
                _mat.SetVector(IdMuzzleColor, new Vector4(cd, cd * 0.55f, cd * 0.22f, 0f));
            }

            // one patch a frame asks for the sun again
            _turn = (_turn + 1) % _patches.Count;
            _patches[_turn].sun = Sun(_patches[_turn]);
            foreach (var p in _patches) Show(p, eye, dt);
        }

        private void Show(Patch p, Vector3 eye, float dt)
        {
            float dx = eye.x - p.place.x, dz = eye.z - p.place.z, near2 = dx * dx + dz * dz;
            if (LR2.Game.SideBySideView.TryRightEye(out var other))
            {
                float ox = other.x - p.place.x, oz = other.z - p.place.z;
                near2 = Mathf.Min(near2, ox * ox + oz * oz);
            }
            float far = Mathf.Max(0f, Mathf.Sqrt(near2) - p.radius);
            float fade = Mathf.Clamp01((FadeTo - far) / (FadeTo - FadeFrom)) * _gain;
            bool on = fade > 0.01f && !Hidden;
            if (p.view.enabled != on) p.view.enabled = on;
            if (!on) return;
            p.sunNow = Mathf.MoveTowards(p.sunNow, p.sun, dt * 0.5f);
            Color dust = new Color(0.66f, 0.58f, 0.47f), steam = new Color(0.80f, 0.82f, 0.84f);
            // rain binds the dust; what lies there then is vapour
            Color c = p.steam ? steam : Color.Lerp(dust, steam, _wetness);
            int n = 0;
            for (int i = 0; i < p.lights.Count; i++)
            {
                var l = p.lights[i];
                if (l == null || !l.isActiveAndEnabled || l.intensity <= 0f) continue;
                Color k = l.color.linear;
                if (l.useColorTemperature) k *= Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature);
                Vector3 at = l.transform.position, dir = l.transform.forward;
                float power = l.intensity * LampGain;
                bool spot = l.type == LightType.Spot;
                float outer = spot ? Mathf.Cos(l.spotAngle * 0.5f * Mathf.Deg2Rad) : -2f, inner = spot ? Mathf.Cos(Mathf.Min(l.innerSpotAngle, l.spotAngle * 0.9f) * 0.5f * Mathf.Deg2Rad) : 0f;
                _lampPos[n] = new Vector4(at.x, at.y, at.z, l.range);
                _lampColor[n] = new Vector4(k.r * power, k.g * power, k.b * power, outer);
                _lampDir[n] = new Vector4(dir.x, dir.y, dir.z, spot ? 1f / Mathf.Max(0.01f, inner - outer) : 0f);
                n++;
            }
            _block.Clear();
            _block.SetVector(IdPlace, new Vector4(p.place.x, p.place.y, p.place.z, p.radius));
            _block.SetVector(IdLook, new Vector4(p.height, p.density * fade, p.sunNow, p.steam ? 0.34f : 0.26f));
            _block.SetVector(IdColor, new Vector4(c.r, c.g, c.b, n));
            _block.SetVectorArray(IdLampPos, _lampPos);
            _block.SetVectorArray(IdLampColor, _lampColor);
            _block.SetVectorArray(IdLampDir, _lampDir);
            p.view.SetPropertyBlock(_block);
        }

        /// <summary>Lamps light the haze this much more than they would: it has to show most where light falls through it.</summary>
        private const float LampGain = 3f;

        private void MoveAir(Vector3 eye, float dt)
        {
            float cell = MapSize / Cells;
            var corner = new Vector2(Mathf.Floor((eye.x - MapSize * 0.5f) / cell) * cell, Mathf.Floor((eye.z - MapSize * 0.5f) / cell) * cell);
            Vector2 moved = (corner - _corner) / MapSize;
            _corner = corner;
            _mat.SetTexture(IdOld, _now);
            _mat.SetVector(IdStep, new Vector4(moved.x, moved.y, dt, MapSize));
            _mat.SetVector(IdCorner, new Vector4(corner.x, corner.y, 0f, 0f));
            _mat.SetInt(IdCount, _lines);
            _mat.SetVectorArray(IdLine, _line);
            _mat.SetVectorArray(IdPush, _push);
            _mat.SetVectorArray(IdGive, _give);
            _cmd.Clear();
            _cmd.SetRenderTarget(_next);
            _cmd.DrawProcedural(Matrix4x4.identity, _mat, 1, MeshTopology.Triangles, 3);
            Graphics.ExecuteCommandBuffer(_cmd);
            (_now, _next) = (_next, _now);
            _mat.SetTexture(IdStir, _now);
            _mat.SetVector(IdStirAt, new Vector4(corner.x, corner.y, 1f / MapSize, 1f));
            _lines = 0;
        }

        // ------------------------------------------------------------------------------------------------ made once

        private static RenderTexture Map(string name)
        {
            var t = new RenderTexture(Cells, Cells, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = false, hideFlags = HideFlags.DontSave };
            t.Create();
            var old = RenderTexture.active;
            RenderTexture.active = t;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = old;
            return t;
        }

        private static Mesh Box()
        {
            var m = new Mesh { name = "LR2 haze box", hideFlags = HideFlags.DontSave };
            const float h = 0.5f;
            m.vertices = new[]
            {
                new Vector3(-h, -h, -h), new Vector3(h, -h, -h), new Vector3(h, h, -h), new Vector3(-h, h, -h),
                new Vector3(-h, -h, h), new Vector3(h, -h, h), new Vector3(h, h, h), new Vector3(-h, h, h),
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 1, 2, 6, 1, 6, 5, 0, 4, 7, 0, 7, 3 };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Two soft noises that repeat without a seam (red large, green finer), 128 x 128.</summary>
        private static Texture2D Noise()
        {
            const int S = 128;
            var px = new Color32[S * S];
            var a = Layered(S, 4, 4, 11);
            var b = Layered(S, 8, 4, 57);
            for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)(a[i] * 255f), (byte)(b[i] * 255f), 0, 255);
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false, true) { name = "LR2 haze noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        private static float[] Layered(int size, int period, int octaves, int seed)
        {
            var v = new float[size * size];
            float lo = float.MaxValue, hi = float.MinValue;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float sum = 0f, amp = 1f;
                    int p = period;
                    for (int o = 0; o < octaves; o++, p *= 2, amp *= 0.5f)
                    {
                        float fx = (float)x / size * p, fy = (float)y / size * p;
                        int ix = (int)fx, iy = (int)fy;
                        float tx = fx - ix, ty = fy - iy;
                        tx = tx * tx * (3f - 2f * tx);
                        ty = ty * ty * (3f - 2f * ty);
                        float n = Mathf.Lerp(Mathf.Lerp(At(ix, iy, p, seed + o), At(ix + 1, iy, p, seed + o), tx),
                            Mathf.Lerp(At(ix, iy + 1, p, seed + o), At(ix + 1, iy + 1, p, seed + o), tx), ty);
                        sum += n * amp;
                    }
                    v[y * size + x] = sum;
                    lo = Mathf.Min(lo, sum);
                    hi = Mathf.Max(hi, sum);
                }
            for (int i = 0; i < v.Length; i++) v[i] = (v[i] - lo) / (hi - lo);
            return v;
        }

        private static float At(int x, int y, int period, int seed)
        {
            unchecked
            {
                uint h = (uint)((x % period) * 374761393 + (y % period) * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
    }
}
