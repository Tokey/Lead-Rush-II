using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using LR2.Characters;
using LR2.Combat;
using LR2.Game;
using LR2.World;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Core
{
    /// <summary>
    /// B260 and B262: frame generation up to 4x and frame warp, on any Direct3D 12 card (NVIDIA's own multi frame generation needs an
    /// RTX 50). Each rendered picture goes to the native presenter (Tools/NativePresent) as three parts: the picture without the HUD,
    /// the HUD, and the motion of everything in it. The presenter shows one picture for each refresh of the display: the newest rendered
    /// one, carried on along that motion and turned to the newest mouse movement. It never waits for a later picture, so the generated
    /// ones add no delay.
    /// Only the Windows player has it. Menus, experiments, Turing tests, split screen and scripted runs show the game's own pictures.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class LR2FramePresenter : MonoBehaviour
    {
        public static LR2FramePresenter Instance { get; private set; }
        /// <summary>True while the presenter's pictures are on the display.</summary>
        public static bool IsShowing => Instance != null && Instance._stats.state == 2;
        public static LR2PresentNative.Stats Stats => Instance != null ? Instance._stats : default;
        /// <summary>The last numbers from a running match, for the settings screen.</summary>
        public static LR2PresentNative.Stats Last { get; private set; }

        private const int Slots = 4, Ring = 8;
        private static readonly int IdPrev0 = Shader.PropertyToID("_LR2PrevToCur0"), IdPrev1 = Shader.PropertyToID("_LR2PrevToCur1"),
            IdPrev2 = Shader.PropertyToID("_LR2PrevToCur2"), IdSize = Shader.PropertyToID("_LR2Size"), IdLens = Shader.PropertyToID("_LR2Lens"),
            IdAuxSize = Shader.PropertyToID("_LR2AuxSize"), IdHdr = Shader.PropertyToID("_LR2Hdr"), IdSource = Shader.PropertyToID("_LR2Source"),
            IdAux = Shader.PropertyToID("_LR2Aux");

        private sealed class MotionPass : CustomPass
        {
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.CaptureMotion(ctx); }
        }

        private sealed class PicturePass : CustomPass
        {
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.CapturePicture(ctx); }
        }

        private MotionPass _motionPass;
        private PicturePass _picturePass;
        private Material _material;
        private readonly RenderTexture[] _color = new RenderTexture[Slots], _hud = new RenderTexture[Slots], _aux = new RenderTexture[Slots];
        private RenderTexture _hudDepth;
        private IntPtr _frames, _event;
        private int _ring, _eventBase;

        private bool _running, _failed;
        private CustomPassVolume _beforePost, _afterPost;
        private int _width, _height, _slot = -1, _calmFrames, _factor, _warpOn, _debug;
        private bool _hdr;
        private LR2PresentNative.Stats _stats;
        private double _clockOffset;
        private float _nextClock, _nextStats, _nextLog;

        private Camera _view;
        private Camera[] _cameras = new Camera[16];
        private SoldierController _own;          // the soldier through whose eyes the view looks, or null
        private PlayerInputSource _input;
        private bool _mouseTurns;                // the mouse may turn this view
        private GameMenuInfo _menu;

        private Quaternion _lastRotation = Quaternion.identity;
        private Vector3 _lastPosition;
        private int _lastFrame = -10;
        private Camera _lastView;
        private SoldierController _lastOwn;
        private float _lastZoom;

        private readonly List<Renderer> _renderers = new List<Renderer>(64);
        private readonly List<Material> _materials = new List<Material>(8);

        // the sums of the mouse reader and of the game are brought together whenever the mouse rests
        private double _offsetX, _offsetY, _readerX, _readerY, _restX, _restY, _gameRestX, _gameRestY;
        private int _restFrames, _mismatches;
        private bool _calibrated, _mouseBroken;

        private struct GameMenuInfo { public LR2.UI.GameMenuController menu; public float next; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null || !LR2PresentNative.Ready) return;
            var go = new GameObject("[LR2 Frame Presenter]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LR2FramePresenter>();
        }

        // ------------------------------------------------------------------ settings
        /// <summary>Most pictures for each rendered one, 1 to 4 (1 = no generated pictures).</summary>
        public static int WantedFactor => LR2GraphicsCli.FrameGen > 0 ? LR2GraphicsCli.FrameGen : Scripted || LR2GSync.Active ? 1 : LR2Settings.FrameGeneration;
        public static bool WantedWarp => LR2GraphicsCli.FrameWarp >= 0 ? LR2GraphicsCli.FrameWarp == 1 : !Scripted && !LR2GSync.Active && LR2Settings.FrameWarp;
        private static bool Scripted => LR2RunFlags.IsAutomatedRun;

        private void OnEnable()
        {
            Instance = this;
            _event = LR2PresentNative.LR2P_RenderEvent();
            _eventBase = LR2PresentNative.LR2P_EventBase();
            _frames = Marshal.AllocHGlobal(Marshal.SizeOf<LR2PresentNative.Frame>() * Ring);
            LR2Latency.InputRead += ReadMouse;
            LR2Settings.Changed += SettingsChanged;
            Application.quitting += StopNative;
        }

        private void OnDisable()
        {
            LR2Latency.InputRead -= ReadMouse;
            LR2Settings.Changed -= SettingsChanged;
            Application.quitting -= StopNative;
            StopNative();
            if (_frames != IntPtr.Zero) { Marshal.FreeHGlobal(_frames); _frames = IntPtr.Zero; }
            if (Instance == this) Instance = null;
        }

        private void SettingsChanged() => _failed = false;   // a player who switches it on again gets a new try

        // ------------------------------------------------------------------ every frame
        private void LateUpdate()
        {
            FindView();
            int factor = WantedFactor;
            bool warp = WantedWarp, wanted = !_failed && (factor > 1 || warp) && MayShow();
            if (!wanted) _calmFrames = 0; else _calmFrames++;

            if (_running && (_width != Screen.width || _height != Screen.height || _hdr != LR2HdrOutput.Active || (factor <= 1 && !warp))) StopNative();
            if (_running && LR2Session.MenuScene == UnityEngine.SceneManagement.SceneManager.GetActiveScene().name) StopNative();   // gives its memory back
            if (!_running && wanted && _calmFrames > 10) StartNative(factor, warp);
            if (!_running) return;

            if (factor != _factor || (warp ? 1 : 0) != _warpOn)
            {
                _factor = factor; _warpOn = warp ? 1 : 0;
                LR2PresentNative.LR2P_Options(_factor, _warpOn, _debug);
            }
            LR2PresentNative.LR2P_Show(wanted ? 1 : 0);
            _motionPass.enabled = _picturePass.enabled = wanted;
            if (_view != null && _afterPost.targetCamera != _view) _beforePost.targetCamera = _afterPost.targetCamera = _view;

            float now = Time.unscaledTime;
            if (now >= _nextClock)
            {
                _nextClock = now + 2f;
                _clockOffset = LR2PresentNative.LR2P_Time() - Time.realtimeSinceStartupAsDouble;
            }
            if (now >= _nextStats)
            {
                _nextStats = now + 0.25f;
                LR2PresentNative.LR2P_Stats(out _stats);
                if (_stats.state < 0) { _failed = true; StopNative(); return; }
                if (_stats.state == 2 && _stats.shownFps > 1) Last = _stats;
            }
            if (LR2GraphicsCli.PresentLog && now >= _nextLog)
            {
                _nextLog = now + 1f;
                Debug.Log(Line());
            }
        }

        /// <summary>The numbers of this moment in one line, for the log of a test run.</summary>
        public static string Line()
        {
            var i = Instance;
            string memory = "", reflex = "";
            if (LR2PresentNative.LR2P_VideoMemory(out double budget, out double used, out double elsewhere) != 0)
                memory = FormattableString.Invariant($", graphics memory {used:0} of {budget:0} MB, {elsewhere:0} MB outside");
            if (LR2Latency.ActiveMode > 0 && LR2PresentNative.LR2P_ReflexLatency(out double latency, out double card, out int sleep) > 0)
                reflex = FormattableString.Invariant($", Reflex: input to finished picture {latency:0.0} ms, card {card:0.0} ms, state {sleep}");
            if (i == null || !i._running) return "[LR2] Presenter: off" + reflex + memory;
            var _stats = i._stats;
            bool _calibrated = i._calibrated, _mouseBroken = i._mouseBroken;
            {
                return (FormattableString.Invariant($"[LR2] Presenter: {_stats.renderedFps:0.0} rendered, {_stats.shownFps:0.0} shown per second, late {_stats.late} of {_stats.shown}, input to display {_stats.inputToDisplayMs:0.0} ms, mouse to display {_stats.mouseToDisplayMs:0.0} ms, card {_stats.gpuMs:0.00} ms, margin {_stats.marginMs:0.0} of {_stats.periodMs:0.00} ms, desktop adds {_stats.composed}, mouse reader {_stats.mouseReader}{(_calibrated ? " in step" : "")}{(_mouseBroken ? " DISAGREES" : "")}, carry {_stats.carry:0.00}, turn {_stats.yaw:0.00}/{_stats.pitch:0.00}") + reflex + memory);
            }
        }

        private bool MayShow()
        {
            if (_view == null || Time.timeScale <= 0f || (!Application.isFocused && LR2GraphicsCli.FrameGen < 0)) return false;
            if (MatchManager.Instance == null || SideBySideView.Instance != null) return false;
            if (Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen) return false;
            if (!Scripted && LR2PerformanceGovernor.StudySessionActive) return false;
            if (_menu.menu == null && Time.unscaledTime >= _menu.next)
            {
                _menu.next = Time.unscaledTime + 1f;
                _menu.menu = FindAnyObjectByType<LR2.UI.GameMenuController>();
            }
            return _menu.menu == null || !_menu.menu.IsPaused;
        }

        /// <summary>The one camera that fills the display, and the soldier whose eyes it uses.</summary>
        private void FindView()
        {
            int count = Camera.allCamerasCount;
            if (count > _cameras.Length) _cameras = new Camera[count + 8];
            count = Camera.GetAllCameras(_cameras);
            Camera best = null;
            bool split = false;
            for (int i = 0; i < count; i++)
            {
                var c = _cameras[i];
                _cameras[i] = null;
                if (c == null || c.cameraType != CameraType.Game || c.targetTexture != null || c.targetDisplay != 0) continue;
                var r = c.rect;
                if (r.x > 0.001f || r.y > 0.001f || r.width < 0.999f || r.height < 0.999f) { split = true; continue; }
                if (best == null || c.depth > best.depth) best = c;
            }
            _view = split ? null : best;
            _own = null;
            _mouseTurns = false;
            if (_view == null || KillcamDirector.IsPlaying) return;
            var local = Combatant.FindLocalPlayer();
            var soldier = local != null ? local.GetComponent<SoldierController>() : null;
            if (soldier != null && soldier.ViewCamera == _view && !soldier.IsDead)
            {
                _own = soldier;
                _input = soldier.InputSource as PlayerInputSource;
                _mouseTurns = _input != null && soldier.ControlsEnabled && (Cursor.lockState == CursorLockMode.Locked || LR2PresenterProbe.Driving);
            }
            else if (SpectatorCamera.Instance != null && SpectatorCamera.Instance.Cam == _view && SpectatorCamera.Instance.CurrentView == SpectatorCamera.ViewMode.Eye
                     && SpectatorCamera.Target != null)
                _own = SpectatorCamera.Target.GetComponent<SoldierController>();
        }

        // ------------------------------------------------------------------ start and stop
        private static RenderTexture Picture(int w, int h, GraphicsFormat format, string name)
        {
            var t = new RenderTexture(new RenderTextureDescriptor(w, h, format, GraphicsFormat.None, 1) { msaaSamples = 1, useMipMap = false })
            { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.Create();
            return t;
        }

        private void StartNative(int factor, bool warp)
        {
            var shader = Shader.Find("Hidden/LR2/Present");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("[LR2] Presenter: its shader is not in this build");
                _failed = true;
                return;
            }
            if (_material == null) _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _width = Screen.width; _height = Screen.height; _hdr = LR2HdrOutput.Active;
            _factor = factor; _warpOn = warp ? 1 : 0; _debug = LR2GraphicsCli.PresentDebug ? 1 : 0;
            int w2 = (_width + 1) / 2, h2 = (_height + 1) / 2;
            var pointers = new IntPtr[Slots * 3];
            for (int i = 0; i < Slots; i++)
            {
                _color[i] = Picture(_width, _height, GraphicsFormat.A2B10G10R10_UNormPack32, "LR2 picture " + i);
                _hud[i] = Picture(_width, _height, GraphicsFormat.R8G8B8A8_SRGB, "LR2 hud " + i);
                _aux[i] = Picture(w2, h2, GraphicsFormat.R16G16B16A16_SFloat, "LR2 motion " + i);
                pointers[i * 3] = _color[i].GetNativeTexturePtr();
                pointers[i * 3 + 1] = _hud[i].GetNativeTexturePtr();
                pointers[i * 3 + 2] = _aux[i].GetNativeTexturePtr();
            }
            _hudDepth = new RenderTexture(new RenderTextureDescriptor(_width, _height, GraphicsFormat.None, GraphicsFormat.D24_UNorm_S8_UInt, 1) { msaaSamples = 1 })
            { name = "LR2 hud masks", hideFlags = HideFlags.HideAndDontSave };
            _hudDepth.Create();

            var config = new LR2PresentNative.Config
            {
                width = _width, height = _height, factor = _factor, warp = _warpOn, hdr = _hdr ? 1 : 0, debug = _debug, slots = Slots,
                mouse = Testing ? 0 : 1,
                mouseReader = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, "LR2MouseReader.exe")),
            };
            if (LR2PresentNative.LR2P_Start(ref config, pointers) == 0)
            {
                _failed = true;
                _running = true;   // so that StopNative frees the pictures
                StopNative();
                return;
            }
            _running = true;
            _calibrated = _mouseBroken = false;
            _mismatches = _restFrames = 0;
            if (Testing) LR2PresentNative.LR2P_TestMouse(_testSpeed != 0f ? _testSpeed : LR2GraphicsCli.TestMouse);
            _motionPass = new MotionPass { name = "LR2 motion for the presenter", targetColorBuffer = CustomPass.TargetBuffer.None, targetDepthBuffer = CustomPass.TargetBuffer.None, clearFlags = ClearFlag.None };
            _picturePass = new PicturePass { name = "LR2 picture for the presenter", targetColorBuffer = CustomPass.TargetBuffer.None, targetDepthBuffer = CustomPass.TargetBuffer.None, clearFlags = ClearFlag.None };
            // A volume and not a global pass: for a global pass behind the post processing HDRP would already have written into the window's own
            // buffer, which cannot be read (HDUtils.PostProcessIsFinalPass asks the volumes only).
            _beforePost = AddPass(CustomPassInjectionPoint.BeforePostProcess, _motionPass);
            _afterPost = AddPass(CustomPassInjectionPoint.AfterPostProcess, _picturePass);
            Debug.Log($"[LR2] Presenter: started at {_width}x{_height}, up to {_factor} pictures per rendered one, frame warp {(warp ? "on" : "off")}, {(_hdr ? "HDR" : "SDR")}");
        }

        private void StopNative()
        {
            if (!_running) return;
            _running = false;
            if (_beforePost != null) Destroy(_beforePost);
            if (_afterPost != null) Destroy(_afterPost);
            _beforePost = _afterPost = null;
            LR2PresentNative.LR2P_Stop();
            for (int i = 0; i < Slots; i++) { Free(ref _color[i]); Free(ref _hud[i]); Free(ref _aux[i]); }
            Free(ref _hudDepth);
            _stats = default;
            _slot = -1;
        }

        private CustomPassVolume AddPass(CustomPassInjectionPoint at, CustomPass pass)
        {
            var v = gameObject.AddComponent<CustomPassVolume>();
            v.isGlobal = true;
            v.injectionPoint = at;
            v.targetCamera = _view;
            v.customPasses.Add(pass);
            return v;
        }

        private static void Free(ref RenderTexture t)
        {
            if (t == null) return;
            t.Release();
            Destroy(t);
            t = null;
        }

        // ------------------------------------------------------------------ mouse
        private void ReadMouse()
        {
            if (!_running || LR2PresentNative.LR2P_Mouse(out double x, out double y) == 0) return;
            if (Testing) { _readerX = x; _readerY = y; _calibrated = true; return; }
            double gx = LR2Latency.MouseX, gy = LR2Latency.MouseY;
            bool rest = x == _readerX && y == _readerY && gx == _gameRestX && gy == _gameRestY;
            _readerX = x; _readerY = y; _gameRestX = gx; _gameRestY = gy;
            _restFrames = rest ? _restFrames + 1 : 0;
            if (_restFrames != 4) return;
            // both have stood still for four frames: whatever lies between the two sums is the offset
            double ox = x - gx, oy = y - gy;
            if (_calibrated)
            {
                double way = Math.Abs(x - _restX) + Math.Abs(y - _restY), off = Math.Abs(ox - _offsetX) + Math.Abs(oy - _offsetY);
                if (way > 200)
                {
                    _mismatches = off > way * 0.05 + 4 ? _mismatches + 1 : 0;
                    if (LR2GraphicsCli.PresentLog) Debug.Log(FormattableString.Invariant($"[LR2] Presenter: mouse went {way:0} counts, reader and game differ by {off:0}"));
                    if (_mismatches >= 3 && !_mouseBroken)
                    {
                        _mouseBroken = true;
                        Debug.LogWarning("[LR2] Presenter: the mouse reader and the game count differently, the view is not turned late");
                    }
                }
            }
            _offsetX = ox; _offsetY = oy; _restX = x; _restY = y;
            _calibrated = true;
        }

        // ------------------------------------------------------------------ a made-up mouse (test runs)
        private static float _testSpeed;
        private double _testX;
        private static bool Testing => LR2GraphicsCli.TestMouse != 0f || LR2PresenterProbe.MadeUpMouse;

        /// <summary>Test runs: from now on the made-up mouse goes this many counts a second to the right.</summary>
        public static void SetTestMouse(float countsPerSecond)
        {
            _testSpeed = countsPerSecond;
            if (Instance != null && Instance._running) LR2PresentNative.LR2P_TestMouse(countsPerSecond);
        }

        /// <summary>Test runs: the counts of this frame, in place of the real mouse.</summary>
        public static bool TestLook(out Vector2 counts)
        {
            counts = default;
            if (!Testing) return false;
            if (Instance == null || !Instance._running) { counts.x = (_testSpeed != 0f ? _testSpeed : LR2GraphicsCli.TestMouse) * Time.unscaledDeltaTime; return true; }
            counts.x = (float)(Instance._readerX - Instance._testX);
            Instance._testX = Instance._readerX;
            if (Mathf.Abs(counts.x) > 4000f) counts.x = 0f;
            return true;
        }

        // ------------------------------------------------------------------ the two passes
        private static Matrix4x4 Homography(Quaternion last, Quaternion now, float tx, float ty)
        {
            var toRay = Matrix4x4.identity;
            toRay.m00 = 2f * tx; toRay.m02 = -tx; toRay.m11 = 2f * ty; toRay.m12 = -ty;
            var toUv = Matrix4x4.identity;
            toUv.m00 = 0.5f / tx; toUv.m02 = 0.5f; toUv.m11 = 0.5f / ty; toUv.m12 = 0.5f;
            return toUv * Matrix4x4.Rotate(Quaternion.Inverse(now) * last) * toRay;
        }

        private Vector2 _tan;
        private Vector4 _lens;
        private bool _cut;
        private Vector3 _sway, _lastSwayRate;     // degrees in this frame and degrees a second, around the camera's own axes
        private float _lastOwnYaw, _lastOwnPitch;

        /// <summary>
        /// What turned the camera besides the player's look: steps, breathing, the sway of a bodycam, or everything when the view follows
        /// another soldier. It goes on in the generated pictures only as far as the last two frames agree, so a sudden kick is not doubled.
        /// </summary>
        private void ReadSway(Quaternion last, Quaternion now)
        {
            Quaternion expected = last;
            if (_mouseTurns && _own != null)
            {
                float yaw = _own.Yaw, pitch = _own.Pitch;
                expected = Quaternion.AngleAxis(Mathf.DeltaAngle(_lastOwnYaw, yaw), Vector3.up) * last * Quaternion.AngleAxis(pitch - _lastOwnPitch, Vector3.right);
                _lastOwnYaw = yaw; _lastOwnPitch = pitch;
            }
            float dt = Mathf.Max(0.001f, Time.unscaledDeltaTime);
            Vector3 rate = Vector3.zero;
            if (!_cut)
            {
                (Quaternion.Inverse(expected) * now).ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f) angle -= 360f;
                if (!float.IsInfinity(axis.x) && Mathf.Abs(angle) > 0.0005f) rate = axis * (angle / dt);
            }
            for (int i = 0; i < 3; i++)
                _sway[i] = rate[i] * _lastSwayRate[i] <= 0f ? 0f : Mathf.Sign(rate[i]) * Mathf.Min(Mathf.Abs(rate[i]), Mathf.Abs(_lastSwayRate[i])) * dt;
            _lastSwayRate = rate;
        }

        internal void CaptureMotion(CustomPassContext ctx)
        {
            _slot = -1;
            if (!_running || _view == null || ctx.hdCamera.camera != _view) return;
            var t = _view.transform;
            Quaternion now = t.rotation;
            Vector3 position = t.position;
            bool next = _lastFrame == Time.frameCount - 1 && _lastView == _view;
            Quaternion last = next ? _lastRotation : now;
            // nobody runs, slides or falls at more than 22 m/s: that is a camera flying to another place, whose motion must not be carried on
            float fastest = Mathf.Max(0.3f, 22f * Time.unscaledDeltaTime);
            float zoom = _view.projectionMatrix.m11, zoomed = _lastZoom > 0f ? zoom / _lastZoom : 1f;
            _cut = !next || _own != _lastOwn || (position - _lastPosition).sqrMagnitude > fastest * fastest || Quaternion.Angle(last, now) > 60f
                || zoomed > 1.18f || zoomed < 0.85f;      // another sight; looking down a sight changes it by 5 % in a frame
            _lastOwn = _own; _lastZoom = zoom;
            ReadSway(last, now);
            _lastRotation = now; _lastPosition = position; _lastFrame = Time.frameCount; _lastView = _view;

            var proj = _view.nonJitteredProjectionMatrix;
            _tan = new Vector2(1f / Mathf.Max(0.05f, proj.m00), 1f / Mathf.Max(0.05f, proj.m11));
            _lens = LensValues(ctx.hdCamera.volumeStack);
            _slot = LR2PresentNative.LR2P_Reserve();
            if (_slot < 0) return;

            var cmd = ctx.cmd;
            var aux = _aux[_slot];
            var m = Homography(last, now, _tan.x, _tan.y);
            cmd.SetGlobalVector(IdPrev0, m.GetRow(0)); cmd.SetGlobalVector(IdPrev1, m.GetRow(1)); cmd.SetGlobalVector(IdPrev2, m.GetRow(2));
            cmd.SetGlobalVector(IdSize, new Vector4(aux.width, aux.height, 1f / aux.width, 1f / aux.height));
            cmd.SetGlobalVector(IdLens, _lens);
            cmd.SetRenderTarget(aux);
            cmd.SetViewport(new Rect(0, 0, aux.width, aux.height));
            cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3);
            DrawOwn(cmd, 1);
        }

        internal void CapturePicture(CustomPassContext ctx)
        {
            if (_slot < 0 || !_running || ctx.hdCamera.camera != _view) return;
            int s = _slot;
            _slot = -1;
            var cmd = ctx.cmd;
            var color = _color[s];
            var full = new Rect(0, 0, _width, _height);
            cmd.SetGlobalVector(IdSize, new Vector4(_width, _height, 1f / _width, 1f / _height));
            cmd.SetGlobalVector(IdAuxSize, new Vector4(_aux[s].width, _aux[s].height, 0f, 0f));
            cmd.SetGlobalFloat(IdHdr, _hdr ? 1f : 0f);
            cmd.SetGlobalTexture(IdSource, ctx.cameraColorBuffer);
            cmd.SetGlobalTexture(IdAux, _aux[s]);
            cmd.SetRenderTarget(color);
            cmd.SetViewport(full);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 2, MeshTopology.Triangles, 3);
            DrawOwn(cmd, 3);

            cmd.SetRenderTarget(_hud[s], _hudDepth);
            cmd.SetViewport(full);
            cmd.ClearRenderTarget(RTClearFlags.All, Color.clear, 1f, 0);
            cmd.DrawRendererList(ctx.renderContext.CreateUIOverlayRendererList(_view, UISubset.All));

            var r = Matrix4x4.Rotate(_lastRotation);
            var f = new LR2PresentNative.Frame
            {
                slot = s, flags = (_cut ? 2 : 0), id = (long)LR2Latency.Frame,
                simTime = Time.unscaledTimeAsDouble + _clockOffset, dt = Math.Max(0.001, Time.unscaledDeltaTime),
                r00 = r.m00, r01 = r.m01, r02 = r.m02, r10 = r.m10, r11 = r.m11, r12 = r.m12, r20 = r.m20, r21 = r.m21, r22 = r.m22,
                tanX = _tan.x, tanY = _tan.y, lens0 = _lens.x, lens1 = _lens.y, lens2 = _lens.z, lens3 = _lens.w,
                paperWhite = LR2HdrOutput.PaperWhite, gunShare = 0.5f, swayX = _sway.x, swayY = _sway.y, swayZ = _sway.z,
            };
            if (_mouseTurns && _calibrated && !_mouseBroken)
            {
                Vector2 per = _input.DegreesPerCount(_own);
                f.flags |= 1;
                f.mouseX = Testing ? _readerX : LR2Latency.MouseX + _offsetX;
                f.mouseY = Testing ? _readerY : LR2Latency.MouseY + _offsetY;
                f.degX = per.x; f.degY = per.y;
                f.pitch = _own.Pitch; f.pitchMin = _own.PitchLimits.x; f.pitchMax = _own.PitchLimits.y;
                Vector2 stick = _input.LastStickLook;
                f.extraYaw = stick.x; f.extraPitch = stick.y;
            }
            IntPtr at = _frames + _ring * Marshal.SizeOf<LR2PresentNative.Frame>();
            _ring = (_ring + 1) % Ring;
            Marshal.StructureToPtr(f, at, false);
            cmd.IssuePluginEventAndData(_event, _eventBase, at);

            if (_checkAt > 0f && Time.unscaledTime > _checkAt) RunChecks();
        }

        private static Vector4 LensValues(VolumeStack stack)
        {
            var lens = stack != null ? stack.GetComponent<LensDistortion>() : null;
            if (lens == null || !lens.IsActive()) return Vector4.zero;
            float amount = 1.6f * Mathf.Max(Mathf.Abs(lens.intensity.value * 100f), 1f);
            float theta = Mathf.Deg2Rad * Mathf.Min(160f, amount);
            return new Vector4(lens.intensity.value >= 0f ? theta : 1f / theta, 2f * Mathf.Tan(theta * 0.5f), 1f / lens.scale.value,
                lens.intensity.value >= 0f ? 1f : -1f);
        }

        /// <summary>
        /// Draws the own gun, arms and body with a pass of the present shader. Glass stays part of the world. The mark of a sight, the laser and
        /// the muzzle flash have a pass of their own, DotMask.
        /// </summary>
        private void DrawOwn(CommandBuffer cmd, int pass)
        {
            if (_own == null) return;
            _own.GetComponentsInChildren(false, _renderers);
            for (int i = 0; i < _renderers.Count; i++)
            {
                var r = _renderers[i];
                bool line = r is LineRenderer;
                if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || !(line || r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                r.GetSharedMaterials(_materials);
                for (int k = 0; k < _materials.Count; k++)
                {
                    var mat = _materials[k];
                    if (mat == null) continue;
                    if (mat.renderQueue < 2900 && !line) cmd.DrawRenderer(r, _material, k, pass);
                    else if (pass == 3)
                    {
                        int dot = mat.FindPass("DotMask");
                        if (dot >= 0) cmd.DrawRenderer(r, mat, k, dot);
                    }
                }
            }
            _renderers.Clear();
            _materials.Clear();
        }

        // ------------------------------------------------------------------ checks (test runs)
        private float _checkAt = -1f;

        private void Start()
        {
            if ((LR2GraphicsCli.PresentCheck > 0 || LR2GraphicsCli.PresentDump > 0) && !LR2RunFlags.HasFlag("-lr2PresentDrive")) _checkAt = Time.unscaledTime + LR2GraphicsCli.PresentCheckAt;
        }

        private void RunChecks()
        {
            _checkAt = -1f;
            string folder = LR2GraphicsCli.PresentFolder ?? Application.persistentDataPath;
            Directory.CreateDirectory(folder);
            if (LR2GraphicsCli.PresentCheck > 0) LR2PresentNative.LR2P_Check(LR2GraphicsCli.PresentCheck, Path.GetFullPath(folder));
            if (LR2GraphicsCli.PresentDump > 0) LR2PresentNative.LR2P_Dump(LR2GraphicsCli.PresentDump, Path.GetFullPath(folder));
        }
    }
}
