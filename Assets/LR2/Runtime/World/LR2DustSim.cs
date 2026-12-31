using System.Collections;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// 12-23 (user: "Fill it with heavy and realistic dust/smoke simulation"): the dust of walls, blasts and fallen towers as a simulation of the
    /// air on the graphics card. Where something large breaks one of three pooled clouds (<see cref="LR2DustCloud"/>, 19 m wide for a wall, 38 m
    /// for a tower) is set up: the dust rolls out over the ground, round corners, through the new hole and out of windows, hides what is
    /// behind it for some seconds and thins out within a minute.
    /// <list type="bullet">
    /// <item>LR2DustSim.Level: which places are solid (a bit map of the map in steps of 0.2 m, made while a match starts, put right after a break).</item>
    /// <item>LR2DustSim.Events: what breaks, falls, shoots and walks. It is kept for a minute, so the killcam and a jump in a replay can set
    /// the clouds up as they were.</item>
    /// <item>This part: which cloud goes on in which frame, its lamps, the picture (LR2_Dust.shader) and <see cref="Through"/>, what can be seen
    /// through it (bots look through the same dust; the thin tunnels of rounds and the short clearing of a grenade are cut in the shader
    /// only, so bots do not see through those).</item>
    /// </list>
    /// All numbers one may want to change: <see cref="LR2DustPlan"/> (how much comes out of what), <see cref="LR2DustCloud.Tune"/> (how it behaves).
    /// Off with <c>-lr2NoDustSim</c>; scripted runs and bot benches need <c>-lr2DustSim</c>. Nothing in the match log changes.
    /// </summary>
    public sealed partial class LR2DustSim : MonoBehaviour
    {
        public static LR2DustSim Instance { get; private set; }
        public static bool Enabled => !LR2.Game.ExperimentSessionRunner.PlainWorld
            && LR2.Core.LR2World.AirDensity >= 0.05f     // B430: without air no cloud hangs; dust falls with the particles
            && (s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoDustSim") && LR2WeaponFxSettings.Enabled && !Application.isMobilePlatform
            && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && SystemInfo.supportsComputeShaders && SystemInfo.supports3DRenderTextures
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2DustSim")));
        private static bool? s_enabled;

        /// <summary>For a comparison of what it costs (LR2CompareRun): no steps, no picture, the old puffs at full strength.</summary>
        internal static bool Hidden;
        /// <summary>A film take draws nine pictures for each film frame and a preview one: with a step for each picture the dust of the take spread
        /// much further than that of the preview the shot was judged by. Film stage: all steps this long (game seconds). 0 = play, as the frames come.</summary>
        internal static float FixedStep;
        /// <summary>The match in the replay was played without this dust (or a recording of the running Turing test was): then nobody sees it here either.</summary>
        private bool _notThen;
        private static bool Away => Hidden || Instance != null && Instance._notThen;
        internal static bool IsReady => Instance != null && Instance._ready;
        /// <summary>There is dust of the simulation in the air.</summary>
        internal static bool Busy => Instance != null && Instance._alive > 0 && !Away;

        private const int Clouds = 3;
        private readonly List<LR2DustCloud> _clouds = new List<LR2DustCloud>(Clouds);
        private LR2DustCloud.Tools _tools;
        private LR2DustCloud[] _shown = new LR2DustCloud[Clouds + 1];        // and the one of the city (City.cs)
        private MaterialPropertyBlock[] _look;
        private Texture3D _noise;
        private Material _mat, _overMat;
        private Mesh _box, _over;
        private RenderTexture _half, _halfDepth;        // kept until the camera draws its transparent things
        private CommandBuffer _cmd;
        private CustomPassVolume _volume;
        private int _alive, _steps = 56, _coarser;
        private bool _ready, _fine = true;
        private double _spent, _mostSpent;
        private long _stepsDone;
        private Vector4 _sunWas;

        // the last answers of the graphics card, for Through
        private sealed class Seen { public bool on; public Vector3 corner; public float block, at; public uint[] mean, got; public readonly Queue<int> asked = new Queue<int>(8); public System.Action<AsyncGPUReadbackRequest> answer; }
        private readonly Seen[] _seen = new Seen[Clouds];

        private static int Id(string name) => Shader.PropertyToID("_LR2Dust" + name);
        private static readonly int IdFine = Id("Fine"), IdCoarse = Id("Coarse"), IdSun = Id("Sun"), IdLamp = Id("Lamp"), IdTint = Id("Tint"), IdShiftA = Id("ShiftA"), IdShiftB = Id("ShiftB"), IdNoise = Id("Noise"),
            IdBox = Id("Box"), IdN = Id("N"), IdFrom = Id("From"), IdTo = Id("To"), IdLook = Id("Look"), IdSunColor = Id("SunColor"), IdSunWay = Id("SunWay"), IdAmbient = Id("Ambient"),
            IdHalfDepth = Id("HalfDepth"), IdHalf = Id("Half"), IdHalfWay = Id("HalfWay"), IdHalfSize = Id("HalfSize"), IdOver = Id("Over"),
            IdFrontBox = Id("FrontBox"), IdFrontFrom = Id("FrontFrom"), IdFrontTo = Id("FrontTo"), IdFrontInfo = Id("FrontInfo"),
            IdRoundA = Id("RoundA"), IdRoundB = Id("RoundB"), IdRounds = Id("Rounds"),
            IdBlastPos = Id("Blast"), IdBlastInfo = Id("BlastInfo"), IdBlasts = Id("Blasts"),
            IdWorldSunDir = Shader.PropertyToID("_LR2SunDir"), IdWorldSun = Shader.PropertyToID("_LR2SunColor"), IdWorldSky = Shader.PropertyToID("_LR2Ambient"),
            IdFlashPos = Shader.PropertyToID("_LR2FlashPos"), IdFlashColor = Shader.PropertyToID("_LR2FlashColor");
        private static readonly int[] IdDense = { Id("Dense0"), Id("Dense1"), Id("Dense2") };
        private const int PassDepth = 1, PassMarch = 2, PassShade = 3, PassMotion = 4;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Instance = null; Hidden = false; FixedStep = 0f; s_empty = null; s_front = null; s_cityOn = false; s_cityEarly = -1f; LR2DustPlan.Much = 1f; }

        private static Texture3D s_empty;

        /// <summary>The shaders of smoke, flames and tracers ask for the dust in front of them, also where there never is any.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void NoFront()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (s_empty == null)
            {
                s_empty = new Texture3D(1, 1, 1, TextureFormat.RHalf, false) { name = "LR2 no dust", hideFlags = HideFlags.DontSave };
                s_empty.SetPixelData(new ushort[1], 0);
                s_empty.Apply(false, true);
            }
            foreach (int id in IdDense) Shader.SetGlobalTexture(id, s_empty);
            Shader.SetGlobalVector(IdFrontInfo, Vector4.zero);
        }

        private static Texture3D s_front;
        private static readonly Vector4[] s_cityBox = new Vector4[3], s_cityFrom = new Vector4[3], s_cityTo = new Vector4[3];
        private static bool s_cityOn;

        /// <summary>B426: the dust front of the city is fog, which is in the picture before smoke, flames, tracers and particles are drawn: without
        /// this they stand clear in front of house fronts that are lost in it. Two even boxes of <paramref name="k"/> per metre go to their shaders in the
        /// places no cloud of the simulation holds. Each frame after this class has painted; k = 0 ends it.</summary>
        internal static void CityFront(float k, Vector3 lowA, Vector3 highA, Vector3 lowB, Vector3 highB)
        {
            bool on = k > 0.003f;
            if (!on && !s_cityOn || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            s_cityOn = on;
            var it = Instance;
            int used = it != null ? it._shownCount : 0;
            for (int i = 0; i < 3; i++) s_cityBox[i] = Vector4.zero;
            used = 0;
            if (it != null) for (int i = 0; i < 3; i++) if (it._frontBox[i].w > 0f) { used++; s_cityBox[i] = it._frontBox[i]; s_cityFrom[i] = it._frontFrom[i]; s_cityTo[i] = it._frontTo[i]; }
            if (on)
            {
                if (s_front == null)
                {
                    s_front = new Texture3D(1, 1, 1, TextureFormat.RHalf, false) { name = "LR2 city dust front", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
                    s_frontIs = -1f;
                }
                if (Mathf.Abs(s_frontIs - k) > 0.0005f)
                {
                    s_frontIs = k;
                    s_frontData[0] = Mathf.FloatToHalf(k);
                    s_front.SetPixelData(s_frontData, 0);
                    s_front.Apply(false, false);
                }
                int put = 0;
                for (int i = 0; i < 3 && put < 2; i++)
                {
                    if (s_cityBox[i].w > 0f) continue;
                    Vector3 lo = put == 0 ? lowA : lowB, hi = put == 0 ? highA : highB;
                    s_cityBox[i] = new Vector4(lo.x, lo.y, lo.z, 0.01f);
                    s_cityFrom[i] = lo; s_cityTo[i] = hi;
                    Shader.SetGlobalTexture(IdDense[i], s_front);
                    put++;
                }
                used += put;
            }
            Shader.SetGlobalVectorArray(IdFrontBox, s_cityBox);
            Shader.SetGlobalVectorArray(IdFrontFrom, s_cityFrom);
            Shader.SetGlobalVectorArray(IdFrontTo, s_cityTo);
            Shader.SetGlobalVector(IdFrontInfo, new Vector4(used, 0f, 0f, 0f));
        }

        private static float s_frontIs = -1f;
        private static readonly ushort[] s_frontData = new ushort[1];

        /// <summary>Called when a match starts, next to the ground fog.</summary>
        public static void Ensure()
        {
            if (Instance != null || !Enabled) return;
            var shader = Resources.Load<Shader>("LR2/LR2_Dust");
            var over = Resources.Load<Shader>("LR2/LR2_DustOver");
            var compute = Resources.Load<ComputeShader>("LR2/LR2_DustSim");
            if (shader == null || !shader.isSupported || over == null || !over.isSupported || compute == null) { Debug.Log("[LR2] dust simulation: no shader, off"); s_enabled = false; return; }
            var sim = new GameObject("[LR2 Dust Sim]").AddComponent<LR2DustSim>();
            sim._mat = new Material(shader) { name = "LR2 Dust", hideFlags = HideFlags.DontSave };
            sim._overMat = new Material(over) { name = "LR2 Dust over", hideFlags = HideFlags.DontSave };
            sim._compute = compute;
        }

        private ComputeShader _compute;

        public static string Describe() => Instance == null ? "dust simulation off" : Instance.Text();

        private string Text()
        {
            float all = 0f, thick = 0f, age = 0f;
            int cells = 0;
            foreach (var c in _clouds) if (c.Alive) { all += c.All; thick = Mathf.Max(thick, c.Thickest); age = Mathf.Max(age, c.Age); cells += c.Worked; }
            return System.FormattableString.Invariant($"dust simulation: {_alive} of {_clouds.Count} clouds, oldest {age:0.0} s, {cells / 1000} thousand cells, dust {all:0} m2, thickest {thick:0.00} 1/m, {_stepsDone} steps, {_log.Count} events kept, main thread {_spent:0.000} ms, at most {_mostSpent:0.00} ms, {_memory / 1048576.0:0.0} MB, level {_levelN.x} x {_levelN.y} x {_levelN.z}, {_solid} solid");
        }

        private long _memory;

        private void Awake()
        {
            Instance = this;
            _notThen = RecordingWithout();
            gameObject.AddComponent<LR2DustGlass>();
        }

        private const string InMeta = "\"LR2DustSim.Enabled\"\\s*:\\s*true";

        /// <summary>In a Turing test live rounds must not be told from recordings by the dust: one recording without it, and no trial has it.</summary>
        private static bool RecordingWithout()
        {
            if (!TuringTestRunner.IsSessionActive) return false;
            foreach (var trial in TuringTestRunner.Queue)
                if (TuringTestRunner.IsReplayTrial(trial) && !LR2SiteGate.MetaHas(trial.metaJsonPath, trial.eventsCsvPath, InMeta)) return true;
            return false;
        }

        /// <summary>A replay reads its log. A match from before this dust, or one played without it, is shown with the old puffs: that is what was seen then.</summary>
        internal static void ReplayBegin(string metaJsonPath, string eventsCsvPath)
        {
            if (Instance != null) Instance._notThen = RecordingWithout() || !LR2SiteGate.MetaHas(metaJsonPath, eventsCsvPath, InMeta);
        }

        private IEnumerator Start()
        {
            var made = System.Threading.Tasks.Task.Run(LR2GroundHaze.MakeNoise);
            yield return null;
            yield return null;
            LR2DustPlan.Much = Mathf.Clamp(LR2RunFlags.Number("-lr2DustGain", 1f), 0f, 5f);
            // the highest quality level comes first. Below it: cells twice as large, a third as many of them, fewer steps along the line of sight
            _fine = QualitySettings.GetQualityLevel() == 0;
            _steps = _fine ? 56 : 36;
            _coarser = _fine ? 0 : 1;
            _cmd = new CommandBuffer { name = "LR2 dust simulation" };
            _box = Cube();
            _over = new Mesh { name = "LR2 dust over", hideFlags = HideFlags.DontSave, vertices = new[] { new Vector3(-1f, -1f), new Vector3(3f, -1f), new Vector3(-1f, 3f) }, triangles = new[] { 0, 1, 2 } };
            while (!made.IsCompleted) yield return null;
            if (made.IsFaulted) { Debug.LogWarning("[LR2] dust simulation off: " + made.Exception); yield break; }
            int s = LR2GroundHaze.NoiseCells;
            _noise = new Texture3D(s, s, s, TextureFormat.RG16, false) { name = "LR2 dust noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            _noise.SetPixelData(made.Result, 0);
            _noise.Apply(false, true);

            yield return SurveyAll();
            var n = _fine ? new Vector3Int(96, 48, 96) : new Vector3Int(64, 32, 64);
            _tools = new LR2DustCloud.Tools(_compute, n) { level = _level, levelN = _levelN, levelCorner = _levelCorner, levelCell = LevelCell, noise = _noise };
            yield return null;
            _look = new MaterialPropertyBlock[Clouds + 1];
            _look[Clouds] = new MaterialPropertyBlock();
            for (int i = 0; i < Clouds; i++)
            {
                _clouds.Add(new LR2DustCloud(_tools));
                _look[i] = new MaterialPropertyBlock();
                _seen[i] = new Seen { mean = new uint[_clouds[i].sums.count], got = new uint[_clouds[i].sums.count] };
                yield return null;
            }
            _memory = Memory(n) + _level.count * 4L;
            _volume = gameObject.AddComponent<CustomPassVolume>();
            _volume.isGlobal = true;
            // before all transparent things and before the picture that refracting glass shows is taken; after the ground fog (a higher number is drawn first)
            _volume.injectionPoint = CustomPassInjectionPoint.BeforePreRefraction;
            _volume.priority = -1f;
            _volume.customPasses.Add(new Pass { name = "LR2 dust", targetColorBuffer = CustomPass.TargetBuffer.None, targetDepthBuffer = CustomPass.TargetBuffer.None, clearFlags = ClearFlag.None });
            yield return WarmUp();
            GameEvents.ShotFired += OnShot;
            CellWall.Redrawn += OnRedrawn;      // quiet changes too (rebuilds, replays): Level.cs
            LR2DustLights.Find();
            _ready = true;
            Debug.Log("[LR2] " + Text());
        }

        // textures of three clouds and the shared ones
        private static long Memory(Vector3Int n)
        {
            long c = (long)n.x * n.y * n.z, h = c / 8, f = c * 8;
            return Clouds * (c * (1 + 2 + 8 + 4 + 2 + 4) + h * (4 + 8 + 8 + 8) + f * 2) + c * (8 + 8 + 2) + h * (4 + 8) + f * 4;
        }

        /// <summary>Every kernel and every pass runs once now, on a cloud of nothing, and not for the first time at the first wall.</summary>
        private IEnumerator WarmUp()
        {
            var c = _clouds[0];
            Vector3 at = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : Vector3.up * 1.6f;
            Vector4 sun = Shader.GetGlobalVector(IdWorldSunDir);
            sun.w = LevelCell;
            _cmd.Clear();
            c.Begin(_cmd, at, at.y - 1.6f, 1 + _coarser, Time.time - 1f, sun, Color.grey);
            Graphics.ExecuteCommandBuffer(_cmd);
            yield return null;
            // so little that nobody sees it
            float much = LR2DustPlan.Much;
            LR2DustPlan.Much = 1e-4f;
            c.Give(new LR2DustPlan.Event { at = Time.time - 1f, what = LR2DustPlan.What.Muzzle, a = at, b = at, way = Vector3.forward, power = 0.001f, colour = Color.grey });
            c.Give(new LR2DustPlan.Event { at = Time.time - 1f, what = LR2DustPlan.What.Torn, a = at, b = at, way = Vector3.forward, power = 0.001f, size = 0f, colour = Color.grey });
            _lampPos[0] = new Vector4(at.x, at.y, at.z, 1f);
            _lampColor[0] = Vector4.zero;
            _cmd.Clear();
            c.Step(_cmd, 1f / 60f, Vector3.zero, sun, 1, _lampPos, _lampColor, true, true);
            LR2DustPlan.Much = much;
            Graphics.ExecuteCommandBuffer(_cmd);
            _warm = true;
            Paint();
            for (int i = 0; i < 3; i++) yield return null;
            _warm = false;
            c.End();
        }

        private bool _warm;

        private static Mesh Cube()
        {
            var m = new Mesh { name = "LR2 dust box", hideFlags = HideFlags.DontSave };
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

        private void OnDestroy()
        {
            GameEvents.ShotFired -= OnShot;
            CellWall.Redrawn -= OnRedrawn;
            if (Instance == this) Instance = null;
            NoFront();
            // answers still on their way write into textures and buffers that are about to go
            AsyncGPUReadback.WaitAllRequests();
            foreach (var c in _clouds) c.Release();
            _clouds.Clear();
            _tools?.Release();
            CityRelease();
            _level?.Release();
            _cmd?.Release();
            if (_mat != null) Destroy(_mat);
            if (_overMat != null) Destroy(_overMat);
            if (_box != null) Destroy(_box);
            if (_over != null) Destroy(_over);
            Drop(ref _half);
            Drop(ref _halfDepth);
            if (_noise != null) Destroy(_noise);
            DropSurvey();
        }

        // ------------------------------------------------------------------------------------------------ every frame

        private int _frame;

        private void LateUpdate()
        {
            if (!_ready) return;
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            Changed();
            Clock();
            bool city = CityTick();
            if (Away || _alive == 0 && _begin.Count == 0 && !_lookAgain)
            {
                if (_shownCount != 0 || city) Paint();
                _spent = Spent(from);
                return;
            }
            _frame++;
            _cmd.Clear();
            Vector4 sun = Shader.GetGlobalVector(IdWorldSunDir);
            sun.w = LevelCell;
            bool did = Beginnings(sun);
            // a wall is open now, or the sun has gone on: what is solid and what lies in the light, one cloud a frame
            if (_lookAgain || Vector3.Dot(sun, _sunWas) < 0.9985f) { _sunWas = sun; _lookAgain = false; foreach (var c in _clouds) if (c.Alive && !_look2.Contains(c)) _look2.Add(c); }
            if (_look2.Count > 0) { var c = _look2[0]; _look2.RemoveAt(0); if (c.Alive) { c.Look(_cmd, sun); did = true; } }

            if (!Killcam) Walkers();
            Vector3 wind = AirSpeed();
            int lamps = Lamps(out bool flash);
            float now = Now;
            bool caught = false;
            _alive = 0;
            for (int i = 0; i < _clouds.Count; i++)
            {
                var c = _clouds[i];
                if (!c.Alive) continue;
                if (c.Over && !c.Behind) { c.End(); if (!Killcam) _seen[i].on = false; continue; }
                _alive++;
                if (c.Behind)
                {
                    // after a jump: one cloud after the other, some milliseconds of the graphics card in each frame
                    if (caught) continue;
                    caught = did = true;
                    c.CatchUp(_cmd, now, 12, wind, sun, lamps, _lampPos, _lampColor);
                    if (!c.Behind) _asks.Add(i);
                    continue;
                }
                float lag = now - c.Clock, age = c.Age;
                // it stands behind after a jump or a hitch: long steps for a moment, more than two seconds are left out
                if (lag > 2f) { c.Skip(now - 1f); lag = 1f; }
                int every = age < 2f ? 1 : age < 7f ? 2 : age < 16f ? 3 : 5;
                bool turn = (_frame + i) % every == 0 && lag > 0.0005f, film = FixedStep > 0f;
                if (film) turn = lag > every * FixedStep * 0.98f;
                if (turn || lag > 0.12f)
                {
                    int steps = film ? Mathf.Max(1, (int)(lag / (every * FixedStep) + 0.02f)) : lag > 0.25f ? 2 : 1;
                    float dt = film ? every * FixedStep : Mathf.Min(lag / steps, 0.15f);
                    for (int k = 0; k < steps; k++)
                    {
                        bool last = k == steps - 1, ask = last && (c.Steps % 3 == 0 || c.Steps < 6);
                        c.Step(_cmd, dt, wind, sun, lamps, _lampPos, _lampColor, last, ask);
                        _stepsDone++;
                        if (ask) _asks.Add(i);
                    }
                    did = true;
                }
                else if (flash || c.Lit && lamps == 0) { c.Flash(_cmd, lamps, _lampPos, _lampColor); did = true; }
            }
            if (did) Graphics.ExecuteCommandBuffer(_cmd);
            foreach (int i in _asks) Ask(i);
            if (FixedStep > 0f && _asks.Count > 0) AsyncGPUReadback.WaitAllRequests();      // the same answer after the same step in every take
            _asks.Clear();
            Paint();
            _spent = Spent(from);
            _mostSpent = System.Math.Max(_mostSpent, _spent);
        }

        private readonly List<LR2DustCloud> _look2 = new List<LR2DustCloud>(Clouds);
        private readonly List<int> _asks = new List<int>(Clouds * 2);

        private static double Spent(long from) => (System.Diagnostics.Stopwatch.GetTimestamp() - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        private void Ask(int i)
        {
            var s = _seen[i];
            // the answers come in the order of the questions
            s.asked.Enqueue(_clouds[i].Turn);
            s.answer ??= r => Answered(i, r);
            AsyncGPUReadback.Request(_clouds[i].sums, s.answer);
        }

        private void Answered(int i, AsyncGPUReadbackRequest r)
        {
            if (Instance != this || i >= _clouds.Count) return;
            var c = _clouds[i];
            var s = _seen[i];
            int turn = s.asked.Count > 0 ? s.asked.Dequeue() : -1;
            if (r.hasError || !c.Alive || c.Turn != turn) return;
            r.GetData<uint>().CopyTo(s.got);
            c.Answer(s.got);
            // what bots look through is the dust of now, not that of the moment the killcam shows
            if (Killcam) return;
            (s.mean, s.got) = (s.got, s.mean);
            s.on = true;
            s.corner = c.Corner;
            s.block = c.Cell * 4f;
            s.at = Time.time;
        }

        // meanders with the ambient wind instead of pushing every cloud strictly along +X
        private static Vector3 AirSpeed()
        {
            float w = WeatherSystem.Wind * 0.55f + WeatherSystem.Gust * 0.85f;
            // by the clock of the match, so that a cloud goes the same way on every PC of it
            var mm = LR2.Game.MatchManager.Instance;
            float t = mm != null && mm.Settings != null && mm.Settings.timeLimitSeconds > 0f ? mm.Settings.timeLimitSeconds - mm.TimeRemaining : Time.time;
            float ang = (Mathf.PerlinNoise(t * 0.04f, 4.3f) - 0.5f) * 3.4f
                + (Mathf.PerlinNoise(t * 0.16f, 9.1f) - 0.5f) * 1.4f;
            return new Vector3(Mathf.Cos(ang) * w, 0f, Mathf.Sin(ang) * w);
        }

        // ------------------------------------------------------------------------------------------------ light

        private readonly Vector4[] _lampPos = new Vector4[LR2DustCloud.Lamps], _lampColor = new Vector4[LR2DustCloud.Lamps];
        private struct Flash { public Vector3 at; public float born; }
        private readonly Flash[] _flashes = new Flash[3];
        private int _nextFlash;
        private bool _flashed;

        /// <summary>Lamps, fires and the lightning near the thickest cloud, the light of a blast, muzzle flashes. <paramref name="flash"/>: something short is among them (or was a frame ago).</summary>
        private int Lamps(out bool flash)
        {
            int n = 0;
            flash = false;
            Vector4 sky = Shader.GetGlobalVector(IdWorldSky);
            Vector4 blast = Shader.GetGlobalVector(IdFlashPos);
            if (blast.w > 0f)
            {
                _lampPos[n] = blast;
                _lampColor[n++] = Shader.GetGlobalVector(IdFlashColor);
                flash = true;
            }
            foreach (var f in _flashes)
            {
                float age = Time.time - f.born;
                if (f.born <= 0f || age < 0f || age > 0.05f || n >= 4) continue;
                _lampPos[n] = new Vector4(f.at.x, f.at.y, f.at.z, 9f);
                _lampColor[n++] = new Vector4(1f, 0.72f, 0.42f) * (1500f * (1f - age / 0.05f));
                flash = true;
            }
            // by day no lamp shows in dust
            if (sky.y < 900f)
            {
                Vector3 middle = Vector3.zero;
                float most = -1f;
                foreach (var c in _clouds) if (c.Alive && c.All > most) { most = c.All; middle = (c.Low + c.High) * 0.5f; middle.y = c.Low.y + 0.6f; }
                if (most >= 0f) { if (!LR2Fallout.Lit) LR2DustLights.Tick(middle); n = LR2DustLights.Copy(_lampPos, _lampColor, n); }
            }
            bool was = _flashed;
            _flashed = flash;
            flash |= was;
            return n;
        }

        // ------------------------------------------------------------------------------------------------ what can be seen

        /// <summary>
        /// The share of the light that gets from a to b through the dust: 1 = clear, below 0.1 nobody makes out a soldier. From the grid of the
        /// simulation in blocks of 0.8 m (a tower: 1.6 m), some frames old. Nothing to work out while there is no dust.
        /// </summary>
        public static float Through(Vector3 a, Vector3 b)
        {
            float front = City.LR2CityDust.Through(a, b) * Jungle.JungleFoliageCover.Through(a, b) * Desert.DesertSandstorm.Through(a, b);
            // not a question of clouds in the air: a killcam may show a moment without any, and the bots play on in the present
            if (Instance == null || Away) return front;
            float deep = 0f;
            var its = Instance;
            for (int i = 0; i < its._clouds.Count; i++)
            {
                var s = its._seen[i];
                // during a killcam the last look at the present holds, and thins out
                if (s != null && s.on && Time.time - s.at < 12f) deep += Along(s, its._clouds[i].Cells, a, b) * Mathf.Exp(-(Time.time - s.at) * 0.08f);
            }
            deep += its.CityDeep(a, b);
            return front * Mathf.Exp(-deep);
        }

        private static float Along(Seen s, Vector3Int cells, Vector3 a, Vector3 b)
        {
            int nx = cells.x / 4, ny = cells.y / 4, nz = cells.z / 4;
            Vector3 p = (a - s.corner) / s.block, d = (b - a) / s.block;
            float t0 = 0f, t1 = 1f;
            if (!Clip(p.x, d.x, nx, ref t0, ref t1) || !Clip(p.y, d.y, ny, ref t0, ref t1) || !Clip(p.z, d.z, nz, ref t0, ref t1)) return 0f;
            float length = d.magnitude * (t1 - t0);
            int n = Mathf.Clamp(Mathf.CeilToInt(length * 2f), 1, 48);
            uint sum = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 q = p + d * Mathf.Lerp(t0, t1, (i + 0.5f) / n);
                int x = Mathf.Clamp((int)q.x, 0, nx - 1), y = Mathf.Clamp((int)q.y, 0, ny - 1), z = Mathf.Clamp((int)q.z, 0, nz - 1);
                sum += s.mean[x + nx * (y + ny * z)];
            }
            return sum * 0.001f / n * length * s.block;
        }

        private static bool Clip(float p, float d, float n, ref float t0, ref float t1)
        {
            if (Mathf.Abs(d) < 1e-6f) return p >= 0f && p <= n;
            float a = -p / d, b = (n - p) / d;
            t0 = Mathf.Max(t0, Mathf.Min(a, b));
            t1 = Mathf.Min(t1, Mathf.Max(a, b));
            return t1 > t0;
        }

        /// <summary>For the present puffs: how much of them is left where the simulation has the dust. 1 = there is none.</summary>
        internal static float Edge(Vector3 at, float left = 0.3f)
        {
            if (Instance == null || !Instance._ready || Away || Instance._alive == 0 && Instance._begin.Count == 0) return 1f;
            foreach (var c in Instance._clouds) if (c.Alive && c.Covers(at, 1.5f)) return left;
            foreach (var b in Instance._begin) if ((b.middle - at).sqrMagnitude < 64f) return left;
            return 1f;
        }

        // ------------------------------------------------------------------------------------------------ the picture

        private int _shownCount;
        private readonly Vector4[] _frontBox = new Vector4[Clouds], _frontFrom = new Vector4[Clouds], _frontTo = new Vector4[Clouds];

        /// <summary>What the shaders need of the clouds as they are now.</summary>
        private void Paint()
        {
            _shownCount = 0;
            Vector4 sun = Shader.GetGlobalVector(IdWorldSunDir), light = Shader.GetGlobalVector(IdWorldSun), sky = Shader.GetGlobalVector(IdWorldSky);
            light *= Mathf.Clamp01(sun.y * 4f + 0.5f);
            sun.w = 0f;
            for (int i = 0; i < Clouds; i++) _frontBox[i] = Vector4.zero;
            if (!Away)
                for (int i = 0; i < _clouds.Count; i++)
                {
                    var c = _clouds[i];
                    if (!c.Alive || c.Behind || c.Steps == 0 && !_warm || c.Worked == 0) continue;
                    PaintOne(c, i, i, light, sun, sky);
                }
            CityPaint(light, sun, sky);
            Shader.SetGlobalVectorArray(IdFrontBox, _frontBox);
            Shader.SetGlobalVectorArray(IdFrontFrom, _frontFrom);
            Shader.SetGlobalVectorArray(IdFrontTo, _frontTo);
            Shader.SetGlobalVector(IdFrontInfo, new Vector4(_warm ? 0f : _shownCount, 0f, 0f, 0f));
            PaintOver();
        }

        /// <summary>One cloud for the shaders; <paramref name="slot"/>: its place among the three that smoke and flames look through, below 0: none.</summary>
        private void PaintOne(LR2DustCloud c, int i, int slot, Vector4 light, Vector4 sun, Vector4 sky)
        {
            var m = _look[i];
            var n = c.Cells;
            m.SetTexture(IdFine, c.fine); m.SetTexture(IdCoarse, c.dense); m.SetTexture(IdSun, c.sun); m.SetTexture(IdLamp, c.lamp); m.SetTexture(IdTint, c.tint);
            m.SetTexture(IdShiftA, c.shiftA); m.SetTexture(IdShiftB, c.shiftB); m.SetTexture(IdNoise, _noise);
            m.SetVector(IdBox, new Vector4(c.Corner.x, c.Corner.y, c.Corner.z, c.Cell));
            m.SetVector(IdN, new Vector4(n.x, n.y, n.z, c.Age > 20f ? _steps * 0.7f : _steps));
            m.SetVector(IdFrom, c.Low); m.SetVector(IdTo, c.High);
            // the angle of a pixel is put in for each camera (Picture); a fifteenth of a degree is that of the screen
            m.SetVector(IdLook, new Vector4(c.Lit ? 1f : 0f, c.SecondShare, c.Skin, 0.0012f));
            m.SetVector(IdSunColor, light); m.SetVector(IdSunWay, sun); m.SetVector(IdAmbient, sky);
            BindCarves(m, c);
            _shown[_shownCount] = c;
            _order[_shownCount++] = i;
            if (slot < 0) return;
            _frontBox[slot] = new Vector4(c.Corner.x, c.Corner.y, c.Corner.z, 1f / c.Size.x);
            _frontFrom[slot] = c.Low;
            _frontTo[slot] = c.High;
            Shader.SetGlobalTexture(IdDense[slot], c.dense);
        }

        private void PaintOver()
        {
            if (_shownCount == 0) return;

            // the last step, for every camera; the shader keeps to the one that has a small picture
            Graphics.RenderMesh(new RenderParams(_overMat)
            {
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off, motionVectorMode = MotionVectorGenerationMode.Camera,
                worldBounds = new Bounds(LR2ParticleLightSync.ViewPosition, Vector3.one * 4000f)
            }, _over, 0, Matrix4x4.identity);

            // the camera of a scope runs no custom passes: it gets the dust as a thing in the scene (as LR2GroundHaze does)
            if (!LR2.Weapons.LR2ScopeView.Enabled) return;
            foreach (var scope in LR2.Weapons.LR2ScopeView.Live)
            {
                if (scope == null || !scope.isActiveAndEnabled) continue;
                for (int k = 0; k < _shownCount; k++)
                {
                    var c = _shown[k];
                    var bounds = new Bounds();
                    bounds.SetMinMax(c.Low, c.High);
                    var rp = new RenderParams(_mat)
                    {
                        camera = scope, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off, motionVectorMode = MotionVectorGenerationMode.Camera,
                        worldBounds = bounds, matProps = _look[_order[k]]
                    };
                    Graphics.RenderMesh(rp, _box, 0, Matrix4x4.identity);
                }
            }
        }

        private readonly int[] _order = new int[Clouds + 1];
        private readonly RenderTargetIdentifier[] _two = new RenderTargetIdentifier[2];
        private static readonly Plane[] s_planes = new Plane[6];

        private sealed class Pass : CustomPass
        {
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.Picture(ctx); }
        }

        private void Picture(CustomPassContext ctx)
        {
            if (_mat == null) return;
            var cmd = ctx.cmd;
            cmd.SetGlobalVector(IdOver, Vector4.zero);
            if (_shownCount == 0 || Away) return;
            var cam = ctx.hdCamera.camera;
            if (cam == null || cam.cameraType != CameraType.Game) return;
            if (KillcamDirector.IsPlaying && cam != Camera.main) return;
            // the far one first
            Vector3 eye = cam.transform.position;
            for (int i = 1; i < _shownCount; i++)
                for (int k = i; k > 0 && Far(_shown[k], eye) > Far(_shown[k - 1], eye); k--)
                {
                    (_shown[k], _shown[k - 1]) = (_shown[k - 1], _shown[k]);
                    (_order[k], _order[k - 1]) = (_order[k - 1], _order[k]);
                }
            GeometryUtility.CalculateFrustumPlanes(cam, s_planes);
            int seen = 0;
            for (int i = 0; i < _shownCount; i++) if (InView(_shown[i])) seen++;
            if (seen == 0) return;

            // the size the scene is drawn at now (one half of the screen side by side, less than the screen with DLSS): _ScreenSize in the shader
            int w = Mathf.Max(4, (ctx.hdCamera.actualWidth + 1) / 2), h = Mathf.Max(4, (ctx.hdCamera.actualHeight + 1) / 2);
            // made for the full size of the view and drawn into a corner: the adaptive resolution would ask for a new texture at every step
            int fullW = Mathf.Max(w, (cam.pixelWidth + 1) / 2), fullH = Mathf.Max(h, (cam.pixelHeight + 1) / 2);
            var part = new Rect(0f, 0f, w, h);
            Keep(ref _halfDepth, fullW, fullH, UnityEngine.Experimental.Rendering.GraphicsFormat.R32_SFloat, "LR2 dust depth");
            Keep(ref _half, fullW, fullH, UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat, "LR2 dust picture");
            cmd.GetTemporaryRT(IdHalfWay, fullW, fullH, 0, FilterMode.Point, UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16_SFloat);
            cmd.SetGlobalVector(IdHalfSize, new Vector4(w, h, 1f / w, 1f / h));
            cmd.SetRenderTarget(_halfDepth);
            cmd.SetViewport(part);
            cmd.DrawProcedural(Matrix4x4.identity, _mat, PassDepth, MeshTopology.Triangles, 3);
            cmd.SetGlobalTexture(IdHalfDepth, _halfDepth);

            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer, ClearFlag.None);
            for (int i = 0; i < _shownCount; i++)
                if (InView(_shown[i])) cmd.DrawProcedural(Matrix4x4.identity, _mat, PassShade, MeshTopology.Triangles, 3, 1, _look[_order[i]]);

            _two[0] = _half;
            _two[1] = IdHalfWay;
            cmd.SetRenderTarget(_two, _half);
            cmd.SetViewport(part);
            cmd.ClearRenderTarget(false, true, Color.clear);
            for (int i = 0; i < _shownCount; i++)
                if (InView(_shown[i])) cmd.DrawProcedural(Matrix4x4.identity, _mat, PassMarch, MeshTopology.Triangles, 3, 1, _look[_order[i]]);
            cmd.SetGlobalTexture(IdHalf, _half);
            cmd.SetGlobalTexture(IdHalfWay, IdHalfWay);
            // over the picture it goes after HDRP's clouds (LR2_DustOver.shader), with the eye and zoom of this camera as the sign that it is its own
            var view = ctx.hdCamera.mainViewConstants;
            cmd.SetGlobalVector(IdOver, new Vector4(view.worldSpaceCameraPos.x, view.worldSpaceCameraPos.y, view.worldSpaceCameraPos.z, Mathf.Abs(view.projMatrix.m11)));
            if (ctx.cameraMotionVectorsBuffer != null && ctx.hdCamera.frameSettings.IsEnabled(FrameSettingsField.MotionVectors))
            {
                CoreUtils.SetRenderTarget(cmd, ctx.cameraMotionVectorsBuffer, ClearFlag.None);
                cmd.DrawProcedural(Matrix4x4.identity, _mat, PassMotion, MeshTopology.Triangles, 3);
            }
            cmd.ReleaseTemporaryRT(IdHalfWay);
        }

        /// <summary>Only ever grows, so views of two sizes in one frame do not make it anew in turn.</summary>
        private static void Keep(ref RenderTexture t, int w, int h, UnityEngine.Experimental.Rendering.GraphicsFormat format, string name)
        {
            if (t != null && t.IsCreated() && t.width >= w && t.height >= h) return;
            if (t != null) { w = Mathf.Max(w, t.width); h = Mathf.Max(h, t.height); }
            Drop(ref t);
            t = new RenderTexture(w, h, 0, format) { name = name, filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
            t.Create();
        }

        private static void Drop(ref RenderTexture t)
        {
            if (t == null) return;
            t.Release();
            Destroy(t);
            t = null;
        }

        private static float Far(LR2DustCloud c, Vector3 eye) => ((c.Low + c.High) * 0.5f - eye).sqrMagnitude;

        private static bool InView(LR2DustCloud c)
        {
            var b = new Bounds();
            b.SetMinMax(c.Low, c.High);
            return GeometryUtility.TestPlanesAABB(s_planes, b);
        }
    }
}
