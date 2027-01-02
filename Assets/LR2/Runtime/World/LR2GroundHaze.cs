using System.Collections;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B353, rebuilt 12-22 (user: "try to make it look like real fog, bf6 comes close, try to be better and make them displaced like IRL,
    /// when walking or shooting through"; before: "always on some parts of the map, not too thick, only on bottom, faint but reactive",
    /// "especially visible under light"): thin dust, and steam near the leaking pipes, that lies on the floor.
    /// <list type="bullet">
    /// <item>Where: banks in about twenty places of a map (always the same ones): first under the lamps, then under the steam leaks, then
    /// scattered. How far a bank reaches is measured as one walks, so it goes round walls and crates and through doors
    /// (LR2GroundHaze.Ground). Knee high; whatever is seen above the knee stays clear.</item>
    /// <item>Motion: a small simulation of the air over the whole map (0.2 m cells, one map for every camera). Soldiers tear a lane with
    /// a rolling edge on both sides, rounds pull a thin tunnel that curls shut, a muzzle near the floor blows the fog ahead, grenades and
    /// falling walls push a ring. The air runs round walls. A gap closes slowly from the sides.</item>
    /// <item>Light: the sun through HDRP's shadow maps, the sky, all lamps near the viewer with the shadows of walls and crates, muzzle
    /// flashes, explosions. Brightest when one looks toward the light. A lamp that is shot out leaves its bank dark.</item>
    /// <item><see cref="AddSmoke"/>: smoke of destruction; the same air carries it.</item>
    /// </list>
    /// Look only: bots do not see it and nothing is logged. Off with <c>-lr2NoGroundHaze</c>; scripted runs need <c>-lr2Look</c> or
    /// <c>-lr2GroundHaze</c>. <c>-lr2HazeGain X</c> makes it thicker or thinner (1.35 since 12-23, before 1), <c>-lr2HazeSteps N</c> sets the steps along the line
    /// of sight (12, 8 below the highest quality).
    /// </summary>
    public sealed partial class LR2GroundHaze : MonoBehaviour
    {
        private const int Cells = 320, LightCells = 160, MaxLines = 48, MaxLamps = 36, MaxSmokes = 24, MaxRounds = 24, KeptRounds = 96, MaxBlasts = 4, PressSteps = 12;
        private const float FadeFrom = 34f, FadeTo = 52f, Height = 0.62f, SmokeHeight = 2.4f, ShiftTime = 4.5f;

        public static LR2GroundHaze Instance { get; private set; }
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoGroundHaze") && LR2WeaponFxSettings.Enabled && !Application.isMobilePlatform
            && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2GroundHaze"));
        /// <summary>For a comparison of what the haze costs (LR2CompareRun).</summary>
        internal static bool Hidden;
        /// <summary>The map is surveyed and the fog is drawn (some sixty frames after a match started).</summary>
        internal static bool Ready => Instance != null && Instance._ready;
        private static bool? s_enabled;

        // what pushes the air this frame
        private readonly Vector4[] _line = new Vector4[MaxLines], _push = new Vector4[MaxLines], _give = new Vector4[MaxLines];
        private int _lines;
        private readonly Vector4[] _smokeAt = new Vector4[MaxSmokes], _smokeColor = new Vector4[MaxSmokes];
        private int _smokes;
        private readonly Vector4[] _lampPos = new Vector4[MaxLamps], _lampColor = new Vector4[MaxLamps], _lampDir = new Vector4[MaxLamps];
        private readonly Vector4[] _roundA = new Vector4[MaxRounds], _roundB = new Vector4[MaxRounds];
        private readonly Vector4[] _blastPos = new Vector4[MaxBlasts], _blastInfo = new Vector4[MaxBlasts];

        private struct Step { public Vector3 at; public float walked; }
        private readonly Dictionary<Combatant, Step> _was = new Dictionary<Combatant, Step>();
        private struct Round { public Vector3 a, b; public float born; }
        private readonly Round[] _rounds = new Round[KeptRounds];
        private int _nextRound;
        private struct BlastHole { public Vector3 at; public float radius, strength, born; }
        private readonly BlastHole[] _blasts = new BlastHole[MaxBlasts];
        private int _nextBlast;
        private struct Flash { public Vector3 at; public float born; }
        private readonly Flash[] _flashes = new Flash[3];
        private int _nextFlash;
        private struct Source { public Vector3 at; public float radius, amount, born, seconds; public Color color; }
        private readonly List<Source> _sources = new List<Source>(16);
        private readonly List<Vector3> _leaks = new List<Vector3>();
        private float _smokeUntil = -1f;

        private Material _mat;
        private Mesh _box;
        private Texture2D _ground, _crest;
        private Texture3D _noise;
        private RenderTexture _air, _airNext, _press, _pressNext, _source, _fill, _fillNext, _shift, _shiftNext, _smoke, _smokeNext, _light, _lightFrom;
        private CommandBuffer _cmd;
        private CustomPassVolume _volume;
        private Vector2 _drift;
        private float _gain = 1f, _wetness, _phase, _change;
        private int _steps = 12;
        private bool _ready, _cleared;

        private static int Id(string name) => Shader.PropertyToID("_LR2Fog" + name);
        private static readonly int IdGround = Id("Ground"), IdCrest = Id("Crest"), IdNoise = Id("Noise"), IdFill = Id("Fill"), IdShift = Id("Shift"), IdSmoke = Id("Smoke"), IdLight = Id("Light"), IdLightFrom = Id("LightFrom"),
            IdMap = Id("Map"), IdSlab = Id("Slab"), IdLook = Id("Look"), IdColor = Id("Color"), IdDrift = Id("Drift"), IdFade = Id("Fade"),
            IdRoundA = Id("RoundA"), IdRoundB = Id("RoundB"), IdRounds = Id("Rounds"),
            IdBlast = Id("Blast"), IdBlastInfo = Id("BlastInfo"), IdBlasts = Id("Blasts"),
            IdStep = Id("Step"), IdWind = Id("Wind"), IdLine = Id("Line"), IdPush = Id("Push"), IdGive = Id("Give"),
            IdAirOld = Id("AirOld"), IdSource = Id("Source"), IdPressOld = Id("PressOld"), IdFillOld = Id("FillOld"), IdShiftOld = Id("ShiftOld"), IdSmokeOld = Id("SmokeOld"),
            IdSmokeAt = Id("SmokeAt"), IdSmokeColor = Id("SmokeColor"), IdSmokes = Id("Smokes"),
            IdLampPos = Id("LampPos"), IdLampColor = Id("LampColor"), IdLampDir = Id("LampDir"), IdLampGrid = Id("LampGrid"), IdLampPart = Id("LampPart"),
            IdHalfDepth = Id("HalfDepth"), IdHalf = Id("Half"), IdHalfSize = Id("HalfSize"),
            IdFlashPos = Shader.PropertyToID("_LR2FlashPos"), IdFlashColor = Shader.PropertyToID("_LR2FlashColor");
        // the passes of the shader, in order
        private const int PassDepth = 1, PassMarch = 2, PassCompose = 3, PassAir = 4, PassSource = 5, PassPress = 6, PassFree = 7, PassCarry = 8, PassShift = 9, PassSmoke = 10, PassLamps = 11;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Instance = null; Hidden = false; }

        /// <summary>Called when a match starts, next to the other small effects of a map.</summary>
        public static void Ensure()
        {
            if (Instance != null || !Enabled || LR2World.IsVacuum && !LR2RunFlags.HasFlag("-lr2VacuumShafts")) return;      // no mist lies where there is no air
            var shader = Resources.Load<Shader>("LR2/LR2_GroundHaze");
            if (shader == null || !shader.isSupported) { Debug.Log("[LR2] B353 ground haze: no shader, off"); s_enabled = false; return; }
            var haze = new GameObject("[LR2 Ground Haze]").AddComponent<LR2GroundHaze>();
            haze._mat = new Material(shader) { name = "LR2 Ground Haze", hideFlags = HideFlags.DontSave };
        }

        public static string Describe() => Instance == null ? "ground haze off" : Instance.Text();

        private string Text()
        {
            int lamp = 0, steam = 0;
            foreach (var p in _places) { if (p.lamp) lamp++; if (p.steam) steam++; }
            return System.FormattableString.Invariant($"ground haze: {_places.Count} banks ({lamp} under lamps, {steam} steam) on {_side:0.0} m, cells of {_cell:0.000} m, {_foggy * 100f / (Cells * Cells):0.0} % of the map, {_solid} solid cells, {_lamps.Count} lamps, floor {_low:0.00} to {_high:0.00}, {_steps} steps");
        }

        /// <summary>For the picture runs: the places, brightest kind first.</summary>
        public static IEnumerable<(Vector3 place, float radius, string kind)> Places()
        {
            if (Instance == null) yield break;
            foreach (var p in Instance._places) yield return (p.place, p.radius, p.lamp ? "lamp" : p.steam ? "steam" : p.sun > 0.5f ? "sun" : "shade");
        }

        private void Awake() => Instance = this;

        private IEnumerator Start()
        {
            var noise = System.Threading.Tasks.Task.Run(MakeNoise);
            // the lamps and the pipes of the map set themselves up in the first frames
            yield return null;
            yield return null;
            _gain = Mathf.Clamp(LR2RunFlags.Number("-lr2HazeGain", 1.35f), 0f, 4f);
            _steps = Mathf.Clamp((int)LR2RunFlags.Number("-lr2HazeSteps", (QualitySettings.GetQualityLevel() == 0 ? 12f : 8f) * (LR2LightLook.Haze ? 2f : 1f)), 4, 32);
            _cmd = new CommandBuffer { name = "LR2 ground fog air" };
            _box = Box();
            MakeMaps();
            FindPlaces();
            yield return Survey();
            while (!noise.IsCompleted) yield return null;
            if (noise.IsFaulted) { Debug.LogWarning("[LR2] B353 ground haze off: " + noise.Exception); yield break; }
            _noise = new Texture3D(NoiseCells, NoiseCells, NoiseCells, TextureFormat.RG16, true)
            { name = "LR2 fog noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            _noise.SetPixelData(noise.Result, 0);
            _noise.Apply(true, true);
            _mat.SetTexture(IdNoise, _noise);
            _mat.SetTexture(IdGround, _ground);
            _mat.SetTexture(IdCrest, _crest);
            _mat.SetVector(IdMap, new Vector4(_corner.x, _corner.y, 1f / _side, _cell));

            _volume = gameObject.AddComponent<CustomPassVolume>();
            _volume.isGlobal = true;
            // before all transparent things: the glass and the dot of a sight stay in front of it. Before the picture that refracting glass
            // shows is taken, too, or the fog behind a window would be missing in the pane.
            _volume.injectionPoint = CustomPassInjectionPoint.BeforePreRefraction;
            _volume.customPasses.Add(new Pass { name = "LR2 ground fog", targetColorBuffer = CustomPass.TargetBuffer.None, targetDepthBuffer = CustomPass.TargetBuffer.None, clearFlags = ClearFlag.None });
            _smokeUntil = Time.time;            // the smoke pass runs once now, not for the first time with the first grenade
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
            if (_ground != null) Destroy(_ground);
            if (_crest != null) Destroy(_crest);
            foreach (var t in new[] { _air, _airNext, _press, _pressNext, _source, _fill, _fillNext, _shift, _shiftNext, _smoke, _smokeNext, _light, _lightFrom })
                if (t != null) { t.Release(); Destroy(t); }
            _cmd?.Release();
            DropSurvey();
        }

        // ------------------------------------------------------------------------------------------------ what stirs it

        /// <summary>
        /// Something pushes the air on the way from a to b. along / side = speed it gives the air (m/s), share = how much of the air it takes
        /// along; outward = a blast, speed at <paramref name="radius"/>; torn = share of the fog it tears away, piled = what it heaps up
        /// beside itself, whirl = how whirled up the fog is then (higher, looser).
        /// </summary>
        private void Stir(Vector3 a, Vector3 b, float radius, float along, float side, float outward, float share, float torn, float piled, float whirl)
        {
            if (_lines >= MaxLines) return;
            _line[_lines] = new Vector4(a.x, a.z, b.x, b.z);
            _push[_lines] = new Vector4(Mathf.Max(radius, _cell * 1.1f), along, side, outward);
            _give[_lines++] = new Vector4(share, Mathf.Clamp01(torn), piled, Mathf.Clamp01(whirl));
        }

        private void Puff(Vector3 at, float radius, float amount, Color linear)
        {
            if (_smokes >= MaxSmokes || amount <= 0f) return;
            _smokeAt[_smokes] = new Vector4(at.x, at.z, Mathf.Max(radius, _cell * 1.1f), amount);
            _smokeColor[_smokes++] = new Vector4(linear.r, linear.g, linear.b, 0f);
            _smokeUntil = Time.time + 20f;
        }

        // rain binds the dust; what lies there then is vapour
        private static readonly Color s_dust = new Color(0.66f, 0.58f, 0.47f), s_vapour = new Color(0.80f, 0.82f, 0.84f);

        private void OnShot(ShotEvent e)
        {
            Vector3 dir = (e.roundDirection.sqrMagnitude > 0.5f ? e.roundDirection : e.direction).normalized;
            Fired(e.origin, dir, e.hasEndPoint ? Vector3.Distance(e.origin, e.endPoint) : 60f, e.suppressed);
        }

        /// <summary>A shot of a recorded match (side by side view, replays): there the guns raise no events.</summary>
        internal static void ReplayShot(Vector3 from, Vector3 end, bool suppressed)
        {
            if (Instance != null) Instance.Fired(from, (end - from).normalized, Vector3.Distance(from, end), suppressed);
        }

        private void Fired(Vector3 from, Vector3 dir, float length, bool suppressed)
        {
            if (!_ready || Hidden) return;
            if (!suppressed && Near(from, 2.2f)) { _flashes[_nextFlash] = new Flash { at = from + dir * 0.6f, born = Time.time }; _nextFlash = (_nextFlash + 1) % _flashes.Length; }
            // the blast of the muzzle, when the gun is near the ground
            if (InHaze(from, 1.25f))
            {
                float low = Mathf.InverseLerp(1.25f, 0.3f, from.y - Floor(from));
                Stir(from + dir * 0.3f, from + dir * 1.8f, 0.42f, 6.5f * (0.4f + 0.6f * low), 0f, 1.6f * low, 0.8f, 0.35f + 0.45f * low, 0f, 0.7f);
                Puff(from + dir * 0.7f, 0.55f, 0.05f * low * low * (1f - 0.8f * _wetness), Color.Lerp(s_dust, s_vapour, _wetness));
            }
            Tunnel(from, dir, Mathf.Min(length, 90f));
        }

        private void Tunnel(Vector3 from, Vector3 dir, float length)
        {
            // the hole in the picture has a height: through the fog, and through smoke that stands to the chest
            bool tall = Time.time < _smokeUntil;
            Along(from, dir, length, tall ? SmokeHeight + 0.25f : 1.05f, tall, true);
            // the air is a map of the floor without height: only the part of the way that lies low in the fog may tear it
            Along(from, dir, length, 0.9f, false, false);
        }

        /// <summary>The parts of a round's way that lie in the fog (<paramref name="tall"/>: or anywhere in reach of standing smoke), at most
        /// three: each gets a hole in the picture, or stirs the air.</summary>
        private void Along(Vector3 from, Vector3 dir, float length, float ceiling, bool tall, bool hole)
        {
            const float Look = 0.6f;
            float t0 = -1f, t1 = 0f;
            int left = 3;
            for (float t = 0.45f; ; t += Look)
            {
                bool last = t >= length;
                bool inside = !last && InHazeOrSmoke(from + dir * t, ceiling, tall);
                if (inside) { if (t0 < 0f) t0 = t; t1 = Mathf.Min(length, t + Look); }
                else if (t0 >= 0f)
                {
                    Vector3 a = from + dir * t0, b = from + dir * t1;
                    if (hole)
                    {
                        _rounds[_nextRound] = new Round { a = a, b = b, born = Time.time };
                        _nextRound = (_nextRound + 1) % KeptRounds;
                    }
                    else
                    {
                        float low = Mathf.InverseLerp(0.95f, 0.25f, Mathf.Min(a.y - Floor(a), b.y - Floor(b)));
                        // the air behind a round follows it, is thrown a little outward and rolls to one side
                        Stir(a, b, 0.38f, 7.5f, (_nextRound & 1) == 0 ? 2.8f : -2.8f, 2.2f, 0.82f, 0.62f + 0.36f * low, 0.75f * low, 0.82f);
                    }
                    t0 = -1f;
                    if (--left == 0) return;
                }
                if (last) return;
            }
        }

        private void OnNoise(NoiseEvent e)
        {
            if (!_ready || Hidden) return;
            if (e.type == NoiseType.Explosion) Blast(e.position, 5.5f, 1f);
            else if (e.type == NoiseType.Impact && InHaze(e.position, 0.8f))
            {
                Stir(e.position, e.position, 0.3f, 0f, 0f, 1.4f, 0f, 0.3f, 0f, 0.6f);
                Puff(e.position, 0.35f, 0.10f, Color.Lerp(s_dust, s_vapour, _wetness));
            }
        }

        /// <summary>A blast, or tons of brick that land: the fog is driven out in a ring and dust goes up in it.</summary>
        public static void Blast(Vector3 at, float reach, float power)
        {
            var h = Instance;
            if (h == null || !h._ready || Hidden) return;
            h.LookAgain(at, reach);
            float y = at.y - h.Floor(at);
            if (y < -1f || y > 3f || !h.Inside(at)) return;
            float near = Mathf.InverseLerp(3f, 1f, y);
            h.Stir(at, at, reach * 0.35f, 0f, 0f, 9f * power * near, 0f, 0.6f * power * near, 0f, 0.9f * near);
            // the clearing in the picture is as strong as the push: a piece of wall that lands only thins what is there
            float strength = Mathf.Clamp01(power * near);
            if (strength > 0.05f)
            {
                h._blasts[h._nextBlast] = new BlastHole { at = at + Vector3.up * 0.45f, radius = Mathf.Clamp(reach * 0.58f, 2.0f, 3.8f), strength = strength, born = Time.time };
                h._nextBlast = (h._nextBlast + 1) % MaxBlasts;
            }
            Color dust = Color.Lerp(s_dust, s_vapour, h._wetness * 0.7f);
            for (int k = 0; k < 5; k++)
                h.Puff(at + Quaternion.Euler(0f, 31f + k * 72f, 0f) * Vector3.forward * (reach * (k % 2 == 0 ? 0.16f : 0.30f)), reach * 0.2f, 0.34f * power * near, dust);
        }

        /// <summary>
        /// Smoke or dust that comes out of a place and is carried by the air of the map: round walls, through doors, torn by whoever runs
        /// through. For destruction (walls, drums, wrecks).
        /// </summary>
        /// <param name="at">Where it comes out, no more than about 3.5 m over the ground floor (the upper storeys have no air map: nothing happens there).</param>
        /// <param name="radius">Of the place it comes out of (m).</param>
        /// <param name="amount">How much in all: 0.2 a thin veil, 1 a thick cloud about 2 m high. It spreads, and thins out by a third in some 1.5 s.</param>
        /// <param name="colour">As seen in white light (an ordinary colour; the light is added here).</param>
        /// <param name="seconds">How long it keeps coming, most of it at the start; 0 = at once.</param>
        public static void AddSmoke(Vector3 at, float radius, float amount, Color colour, float seconds)
        {
            var h = Instance;
            if (h == null || !h._ready || Hidden || amount <= 0f || !h.Inside(at)) return;
            float y = at.y - h.Floor(at);
            if (y < -1f || y > 3.5f) return;
            if (h._sources.Count >= 16) h._sources.RemoveAt(0);
            h._sources.Add(new Source { at = at, radius = Mathf.Clamp(radius, 0.2f, 6f), amount = Mathf.Min(amount, 3f), color = colour.linear, born = Time.time, seconds = Mathf.Max(0.05f, seconds) });
        }

        private void Smoulder(float dt)
        {
            for (int i = _sources.Count - 1; i >= 0; i--)
            {
                var s = _sources[i];
                float age = Time.time - s.born, x0 = Mathf.Clamp01((age - dt) / s.seconds), x1 = Mathf.Clamp01(age / s.seconds);
                // falls off evenly to nothing: the share that came until x is x (2 - x)
                float share = x1 * (2f - x1) - x0 * (2f - x0);
                Puff(s.at, s.radius, s.amount * share, s.color);
                float push = Mathf.Min(1f, s.amount) * (1f - x1);
                if (push > 0.03f) Stir(s.at, s.at, s.radius, 0f, 0f, 1.4f * push * Mathf.Min(1f, dt * 8f), 0f, 0f, 0f, 0.5f * push);
                if (age > s.seconds) _sources.RemoveAt(i);
            }
            // the leaking pipes feed their banks
            foreach (var at in _leaks) Puff(at, 0.7f, 0.11f * dt, s_vapour);
        }

        /// <summary>For the picture runs: somebody runs from a to b.</summary>
        internal static void TestRun(Vector3 a, Vector3 b, float dt)
        {
            if (Instance == null || !Instance._ready) return;
            float walked = Instance._testWalked += Vector3.Distance(a, b);
            Instance.Runner(a, b, Vector3.Distance(a, b) / Mathf.Max(1e-4f, dt), walked, dt);
        }
        private float _testWalked;

        /// <summary>For the picture runs: a round from a to b.</summary>
        internal static void TestRound(Vector3 a, Vector3 b)
        {
            LR2ParticleLightSync.RecordSmokeShot(a, b);
            if (Instance != null && Instance._ready) Instance.Tunnel(a, (b - a).normalized, Vector3.Distance(a, b));
        }

        private void Runner(Vector3 a, Vector3 b, float speed, float walked, float dt)
        {
            float k = Mathf.Clamp01(speed / 5.5f);
            // the body takes the air along and the legs throw it left and right in turn: the edges of the lane roll up behind
            float swing = Mathf.Sin(walked * (Mathf.PI * 2f / 2.6f));
            Vector3 step = b - a, across = Vector3.Cross(Vector3.up, step).normalized * (0.10f * swing);
            Stir(a - step + across, b + across, 0.32f + 0.10f * k, speed * 0.85f, swing * (0.5f + 1.6f * k), 0f, 0.6f, 0.35f + 0.55f * k, 0.38f * k, 0.25f + 0.55f * k);
            if (k > 0.5f) Puff(b, 0.4f, 0.5f * k * k * dt * (1f - 0.8f * _wetness), Color.Lerp(s_dust, s_vapour, _wetness));
        }

        private void Soldiers(float dt)
        {
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null) continue;
                Vector3 p = c.transform.position;
                if (!_was.TryGetValue(c, out var old)) { _was[c] = new Step { at = p }; continue; }
                Vector3 step = p - old.at;
                float way = new Vector2(step.x, step.z).magnitude, speed = way / dt;
                _was[c] = new Step { at = p, walked = Mathf.Repeat(old.walked + Mathf.Min(way, 1f), 260f) };
                if (speed < 0.4f || speed > 14f || !c.IsAlive || !InHaze(p, 1f)) continue;
                Runner(old.at, p, speed, old.walked, dt);
            }
            if (_was.Count > 96) _was.Clear();
        }

        // ------------------------------------------------------------------------------------------------ every frame

        private void LateUpdate()
        {
            if (!_ready) return;
            if (_volume.enabled == Hidden) _volume.enabled = !Hidden;
            if (Hidden) { _lines = _smokes = 0; return; }
            float dt = Time.deltaTime;
            Vector3 eye = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : Vector3.zero;
            var weather = WeatherSystem.Instance;
            _wetness = weather != null ? weather.Wetness : 0f;
            CheckAgain();
            if (dt > 0f)
            {
                Soldiers(dt);
                Smoulder(dt);
                Lamps(eye);
                MoveAir(Mathf.Min(dt, 0.05f));
            }

            Color c = Color.Lerp(s_dust, s_vapour, _wetness);
            bool smoke = Time.time < _smokeUntil;
            _mat.SetVector(IdColor, new Vector4(c.r, c.g, c.b, smoke ? 1f : 0f));
            _mat.SetVector(IdSlab, new Vector4(_low, _high, Height, smoke ? SmokeHeight : Height * 1.25f * 1.55f * 1.15f));
            // rain takes the dust out of the air, and in the dark a thinner sheet reads as light rather than as a solid
            float thin = LR2LightLook.Lamps ? Mathf.Lerp(1f, 0.25f, _wetness) * Mathf.Lerp(1f, 0.75f, WeatherSystem.Night) : 1f;
            // 12-26: in sunshine it bleached the boxes behind it, so it is thinner there and hides less anywhere
            float most = 0.30f;
            if (LR2LightLook.Haze) { thin *= Mathf.Lerp(0.55f, 0.85f, WeatherSystem.Night); most = 0.22f; }
            _mat.SetVector(IdLook, new Vector4(0.52f * _gain * thin, Mathf.Min(most * Mathf.Max(1f, _gain), 0.6f), 0.06f, _steps));
            _mat.SetVector(IdFade, new Vector4(FadeTo, 1f / (FadeTo - FadeFrom), 0f, 0f));
            Rounds();

            // the camera of a scope runs no custom passes: it gets the fog as a thing in the scene (where the scope view is off, in scripted
            // runs, it runs them as every camera does). Side by side both halves may look through one.
            if (!LR2.Weapons.LR2ScopeView.Enabled || !_cleared) return;
            var scopes = LR2.Weapons.LR2ScopeView.Live;
            for (int i = scopes.Count - 1; i >= 0; i--)
            {
                var scope = scopes[i];
                if (scope == null) { scopes.RemoveAt(i); continue; }
                if (!scope.isActiveAndEnabled) continue;
                var rp = new RenderParams(_mat)
                {
                    camera = scope, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off, motionVectorMode = MotionVectorGenerationMode.Camera,
                    worldBounds = new Bounds(new Vector3(_corner.x + _side * 0.5f, (_low + _high) * 0.5f, _corner.y + _side * 0.5f), new Vector3(_side, _high - _low + SmokeHeight * 2f, _side)),
                };
                Graphics.RenderMesh(rp, _box, 0, Matrix4x4.identity);
            }
        }

        /// <summary>A jump, a new scene (LR2DustSim.Clear): the holes of the picture go.</summary>
        internal static void ClearHoles()
        {
            var h = Instance;
            if (h == null) return;
            System.Array.Clear(h._rounds, 0, h._rounds.Length);
            System.Array.Clear(h._blasts, 0, h._blasts.Length);
        }

        /// <summary>The tunnels of the last rounds and the clearings of blasts: open at once, shut from the rim inward within some 3 s.</summary>
        private void Rounds()
        {
            const float RoundLife = 2.8f;
            int n = 0;
            // the newest first: a line of sight takes the first few it meets, and these are the widest open
            for (int k = 1; k <= KeptRounds && n < MaxRounds; k++)
            {
                var r = _rounds[(_nextRound - k + KeptRounds) % KeptRounds];
                float age = LR2DustSim.Now - r.born;          // the moment that is shown: in the killcam an earlier one
                if (r.born <= 0f || age > RoundLife || age < 0f) continue;
                float x = age / RoundLife;
                float rad = 0.24f + 0.38f * Mathf.SmoothStep(0f, 1f, age / 0.12f) - 0.44f * Mathf.SmoothStep(0.24f, 1f, x);
                float open = 0.99f * LR2ParticleLightSync.StillOpen(x, 1.20f);
                _roundA[n] = new Vector4(r.a.x, r.a.y, r.a.z, rad);
                _roundB[n++] = new Vector4(r.b.x, r.b.y, r.b.z, open);
            }
            WatchTest(n);
            if (LR2ParticleLightSync.HolesOff) n = 0;
            _mat.SetInt(IdRounds, n);
            if (n > 0)
            {
                _mat.SetVectorArray(IdRoundA, _roundA);
                _mat.SetVectorArray(IdRoundB, _roundB);
            }

            const float BlastLife = 2.0f;
            int bn = 0;
            for (int i = 0; i < MaxBlasts; i++)
            {
                var bl = _blasts[i];
                float age = LR2DustSim.Now - bl.born;
                if (bl.born <= 0f || age > BlastLife || age < 0f) continue;
                float x = age / BlastLife;
                float rad = bl.radius * (0.45f + 0.55f * Mathf.SmoothStep(0f, 1f, age / 0.14f) - 0.38f * Mathf.SmoothStep(0.32f, 1f, x));
                float open = 0.97f * bl.strength * LR2ParticleLightSync.StillOpen(x, 1.35f);
                _blastPos[bn] = new Vector4(bl.at.x, bl.at.y, bl.at.z, rad);
                _blastInfo[bn++] = new Vector4(open, 0.90f * open, 0f, 0f);
            }
            if (LR2ParticleLightSync.HolesOff) bn = 0;
            _mat.SetInt(IdBlasts, bn);
            if (bn > 0)
            {
                _mat.SetVectorArray(IdBlast, _blastPos);
                _mat.SetVectorArray(IdBlastInfo, _blastInfo);
            }
            WatchLook(n, bn);
        }

        /// <summary>Lamps light the fog this much more than they would: it has to show most where light falls through it.</summary>
        private static float LampGain => LR2LightLook.Lamps ? 1f : 4.2f;   // thin light in the air, not a painted sheet
        private float _nextRank;
        private Vector3 _rankEye;
        private int _lampCount;

        private void Lamps(Vector3 eye)
        {
            // the lamps nearest to the viewer (and to the other half of a side by side view)
            if (_lamps.Count > MaxLamps - 4 && Time.time >= _nextRank)
            {
                _nextRank = Time.time + 0.7f;
                _rankEye = eye;
                _lamps.Sort(_byDistance ??= (a, b) => Away(a).CompareTo(Away(b)));
            }
            int n = 0;
            for (int i = 0; i < _lamps.Count && n < MaxLamps - 4; i++)
            {
                var l = _lamps[i];
                if (l == null || !l.isActiveAndEnabled || l.intensity <= 0f) continue;
                Color k = l.color.linear;
                if (l.useColorTemperature) k *= Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature);
                Vector3 at = l.transform.position, dir = l.transform.forward;
                // lit dust shows less colour than the lamp itself
                if (LR2LightLook.Lamps) k = Color.Lerp(k, new Color(k.grayscale, k.grayscale, k.grayscale), 0.45f);
                float power = l.intensity * LampGain;
                bool spot = l.type == LightType.Spot;
                float outer = spot ? Mathf.Cos(l.spotAngle * 0.5f * Mathf.Deg2Rad) : -2f, inner = spot ? Mathf.Cos(Mathf.Min(l.innerSpotAngle, l.spotAngle * 0.9f) * 0.5f * Mathf.Deg2Rad) : 0f;
                _lampPos[n] = new Vector4(at.x, at.y, at.z, l.range);
                _lampColor[n] = new Vector4(k.r * power, k.g * power, k.b * power, outer);
                _lampDir[n++] = new Vector4(dir.x, dir.y, dir.z, spot ? 1f / Mathf.Max(0.01f, inner - outer) : 0f);
            }
            // muzzle flashes: against the light that is there already, so seen at night and indoors, faint in the sun
            float cd = Mathf.Clamp(LR2ParticleLightSync.SceneLux * 0.5f, 60f, 2500f);
            foreach (var f in _flashes)
            {
                float lit = 1f - (Time.time - f.born) / 0.07f;
                if (f.born <= 0f || lit <= 0f || lit > 1f) continue;
                _lampPos[n] = new Vector4(f.at.x, f.at.y, f.at.z, 5f);
                _lampColor[n] = new Vector4(cd * lit, cd * lit * 0.55f, cd * lit * 0.22f, -2f);
                _lampDir[n++] = Vector4.zero;
            }
            // the brightest explosion (ExplosionFlash)
            Vector4 boom = Shader.GetGlobalVector(IdFlashPos);
            if (boom.w > 0f && n < MaxLamps)
            {
                Vector4 k = Shader.GetGlobalVector(IdFlashColor);
                _lampPos[n] = boom;
                _lampColor[n] = new Vector4(k.x, k.y, k.z, -2f);
                _lampDir[n++] = Vector4.zero;
            }
            _lampCount = n;
        }

        private System.Comparison<Light> _byDistance;
        private float Away(Light l)
        {
            if (l == null) return float.MaxValue;
            Vector3 p = l.transform.position;
            float d = (p - _rankEye).sqrMagnitude;
            return LR2.Game.SideBySideView.TryRightEye(out Vector3 other) ? Mathf.Min(d, (p - other).sqrMagnitude) : d;
        }

        private void MoveAir(float dt)
        {
            float speed = 0.05f + Mathf.Abs(WeatherSystem.Wind) * 0.10f;
            float ang = (Mathf.PerlinNoise(Time.time * 0.04f, 2.7f) - 0.5f) * 3.2f;
            Vector2 wind = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * speed;
            _drift += wind * dt;
            _change += dt * (0.55f + Mathf.Abs(WeatherSystem.Wind) * 0.6f);
            // the wisps are carried twice, each for some seconds: one starts anew while only the other is seen
            float before = _phase;
            _phase = Mathf.Repeat(_phase + dt / ShiftTime, 1f);
            float keepA = _phase < before ? 0f : 1f, keepB = before < 0.5f && _phase >= 0.5f ? 0f : 1f;
            float first = 1f - Mathf.Abs(2f * _phase - 1f);
            _mat.SetVector(IdDrift, new Vector4(_drift.x, _drift.y, _change, 1f - first));
            _mat.SetVector(IdStep, new Vector4(dt, keepA, keepB, _lines));
            _mat.SetVector(IdWind, new Vector4(wind.x, wind.y, 0f, 0f));
            _mat.SetVectorArray(IdLine, _line);
            _mat.SetVectorArray(IdPush, _push);
            _mat.SetVectorArray(IdGive, _give);

            _cmd.Clear();
            if (!_cleared)
            {
                // a map that lost its content (or is new) starts empty: always as much fog as always, no wind of its own
                _cleared = true;
                foreach (var t in new[] { _air, _airNext, _press, _pressNext, _source, _fill, _fillNext, _shift, _shiftNext, _smoke, _smokeNext, _light, _lightFrom })
                {
                    _cmd.SetRenderTarget(t);
                    _cmd.ClearRenderTarget(false, true, Color.clear);
                }
            }
            Draw(PassAir, IdAirOld, _air, _airNext);
            (_air, _airNext) = (_airNext, _air);
            Draw(PassSource, IdAirOld, _air, _source);
            _cmd.SetGlobalTexture(IdSource, _source);
            for (int i = 0; i < PressSteps; i++)
            {
                Draw(PassPress, IdPressOld, _press, _pressNext);
                (_press, _pressNext) = (_pressNext, _press);
            }
            _cmd.SetGlobalTexture(IdPressOld, _press);
            Draw(PassFree, IdAirOld, _air, _airNext);
            (_air, _airNext) = (_airNext, _air);
            _cmd.SetGlobalTexture(IdAirOld, _air);
            Draw(PassCarry, IdFillOld, _fill, _fillNext);
            (_fill, _fillNext) = (_fillNext, _fill);
            Draw(PassShift, IdShiftOld, _shift, _shiftNext);
            (_shift, _shiftNext) = (_shiftNext, _shift);
            if (Time.time < _smokeUntil + 0.5f)
            {
                _mat.SetInt(IdSmokes, _smokes);
                _mat.SetVectorArray(IdSmokeAt, _smokeAt);
                _mat.SetVectorArray(IdSmokeColor, _smokeColor);
                Draw(PassSmoke, IdSmokeOld, _smoke, _smokeNext);
                (_smoke, _smokeNext) = (_smokeNext, _smoke);
            }
            _mat.SetVector(IdLampGrid, new Vector4(LightCells, _lampCount, 0f, 0f));
            _mat.SetVectorArray(IdLampPos, _lampPos);
            _mat.SetVectorArray(IdLampColor, _lampColor);
            _mat.SetVectorArray(IdLampDir, _lampDir);
            _cmd.SetGlobalFloat(IdLampPart, 0f);
            _cmd.SetRenderTarget(_light);
            _cmd.DrawProcedural(Matrix4x4.identity, _mat, PassLamps, MeshTopology.Triangles, 3);
            _cmd.SetGlobalFloat(IdLampPart, 1f);
            _cmd.SetRenderTarget(_lightFrom);
            _cmd.DrawProcedural(Matrix4x4.identity, _mat, PassLamps, MeshTopology.Triangles, 3);
            Graphics.ExecuteCommandBuffer(_cmd);

            _mat.SetTexture(IdFill, _fill);
            _mat.SetTexture(IdShift, _shift);
            _mat.SetTexture(IdSmoke, _smoke);
            _mat.SetTexture(IdLight, _light);
            _mat.SetTexture(IdLightFrom, _lightFrom);
            Watch();
            _lines = _smokes = 0;
        }

        private void Draw(int pass, int oldId, RenderTexture old, RenderTexture target)
        {
            _cmd.SetGlobalTexture(oldId, old);
            _cmd.SetRenderTarget(target);
            _cmd.DrawProcedural(Matrix4x4.identity, _mat, pass, MeshTopology.Triangles, 3);
        }

        private sealed class Pass : CustomPass
        {
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.Picture(ctx); }
        }

        private void Picture(CustomPassContext ctx)
        {
            if (!_ready || Hidden || !_cleared || _mat == null) return;
            var cam = ctx.hdCamera.camera;
            if (cam == null || cam.cameraType != CameraType.Game) return;
            if (KillcamDirector.IsPlaying && cam != Camera.main) return;
            // the size the scene is drawn at now (one half of the screen side by side, less than the screen with DLSS): _ScreenSize in the shader
            int w = Mathf.Max(4, (ctx.hdCamera.actualWidth + 1) / 2), h = Mathf.Max(4, (ctx.hdCamera.actualHeight + 1) / 2);
            var cmd = ctx.cmd;
            // made for the full size of the view and drawn into a corner: the adaptive resolution would ask for a new texture at every step
            int fullW = Mathf.Max(w, (cam.pixelWidth + 1) / 2), fullH = Mathf.Max(h, (cam.pixelHeight + 1) / 2);
            var part = new Rect(0f, 0f, w, h);
            cmd.GetTemporaryRT(IdHalfDepth, fullW, fullH, 0, FilterMode.Point, UnityEngine.Experimental.Rendering.GraphicsFormat.R32_SFloat);
            cmd.GetTemporaryRT(IdHalf, fullW, fullH, 0, FilterMode.Point, UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat);
            cmd.SetGlobalVector(IdHalfSize, new Vector4(w, h, 1f / w, 1f / h));
            cmd.SetRenderTarget(IdHalfDepth);
            cmd.SetViewport(part);
            cmd.DrawProcedural(Matrix4x4.identity, _mat, PassDepth, MeshTopology.Triangles, 3);
            cmd.SetGlobalTexture(IdHalfDepth, IdHalfDepth);
            cmd.SetRenderTarget(IdHalf);
            cmd.SetViewport(part);
            cmd.DrawProcedural(Matrix4x4.identity, _mat, PassMarch, MeshTopology.Triangles, 3);
            cmd.SetGlobalTexture(IdHalf, IdHalf);
            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer, ClearFlag.None);
            cmd.DrawProcedural(Matrix4x4.identity, _mat, PassCompose, MeshTopology.Triangles, 3);
            cmd.ReleaseTemporaryRT(IdHalfDepth);
            cmd.ReleaseTemporaryRT(IdHalf);
        }
    }
}
