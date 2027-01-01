using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Game
{
    /// <summary>
    /// AI vs AI spectator (user 11-19: "a AI vs AI mode where i can test various difficulties of AI"). Chase cam behind a
    /// soldier, their eye view, or a free camera; an auto director cuts to whoever just got a kill. The right-hand panel is
    /// the test bench: kills, deaths and K/D per difficulty and the team scores.
    /// Controls: LMB / RMB next / previous soldier, V cycles chase / eye / free, SPACE auto director, scroll zoom,
    /// free cam WASD + Q/E, SHIFT fast.
    /// </summary>
    [DefaultExecutionOrder(580)]
    public class SpectatorCamera : MonoBehaviour
    {
        public enum ViewMode { Chase, Eye, Free }

        public static SpectatorCamera Instance { get; private set; }

        private static bool? s_specFix;
        private static bool SpectatorFixEnabled => s_specFix ??= !LR2RunFlags.HasFlag("-lr2NoSpectatorFix");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; s_specFix = null; }
        /// <summary>The followed soldier (null in free cam): the HUD binds to it.</summary>
        public static Combatant Target => Instance != null && Instance._mode != ViewMode.Free ? Instance._target : null;
        public static bool HideCrosshair => Instance != null && Instance._mode != ViewMode.Eye;
        public ViewMode CurrentView => _mode;
        public Camera Cam => _cam;
        /// <summary>Auto director (cut to the killer). The replay viewer sets it from ReplayStudio.Config.viewerFollowHuman.</summary>
        public bool AutoDirector { get => _auto; set => _auto = value; }

        private Camera _cam;
        private Combatant _target;
        private SoldierController _targetSoldier;
        private LR2.AI.BotController _targetBot;
        private static readonly string[] BenchRankOrder = { "REC", "REG", "HRD", "VET", "GOD", "ADP", "BOT" };
        private static readonly string[] BenchHeaders = { "", "BOTS", "K", "D", "K/D", "ACC" };
        private readonly Dictionary<string, int[]> _benchDiff = new Dictionary<string, int[]>(8);
        private readonly List<int[]> _benchRowPool = new List<int[]>(8);
        private readonly List<string> _benchOrder = new List<string>(8);
        private readonly List<TeamId> _benchTeams = new List<TeamId>(4);
        private readonly Dictionary<Combatant, LR2.AI.BotController> _botLookup = new Dictionary<Combatant, LR2.AI.BotController>(24);
        private ViewMode _mode = ViewMode.Chase;
        private float _yaw, _pitch = 10f, _dist = 3.4f;
        private Vector3 _pos, _vel;
        private bool _auto = true;
        private float _nextAutoCut, _targetDiedAt = -1f;
        private SoldierController _eyeHiddenSoldier;
        private LR2.UI.GameMenuController _menu;
        private GUIStyle _box, _head, _row, _hint;
        // Review G-F9 (Dec 10): these were new GUIStyle(...) copies built inside OnGUI, several per call (OnGUI runs
        // more than once a frame), which made steady garbage while spectating. Built once with the others now.
        private GUIStyle _rowTitle, _rowTiny, _row12, _row11, _num, _dim, _dimNum;
        private static readonly float[] BenchColumnRight = { 0f, 150f, 192f, 234f, 286f, 326f };
        private Texture2D _bg, _whiteTex;

        /// <summary>0 chase, 1 eye, 2 free (media capture and UI).</summary>
        public void SetView(int mode)
        {
            SetView(mode, true);
        }

        public void SetViewTransient(int mode) => SetView(mode, false);

        public void SetFreePose(Vector3 position, Vector3 lookAt)
        {
            SetView(2, false);
            SyncEyeHeadHidden(null);
            _pos = position;
            Vector3 dir = lookAt - position;
            Vector3 euler = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir.normalized).eulerAngles : transform.eulerAngles;
            _pitch = euler.x > 180f ? euler.x - 360f : euler.x;
            _yaw = euler.y;
            if (_pitch > 80f) _pitch = 80f;
            if (_pitch < -70f) _pitch = -70f;
            transform.SetPositionAndRotation(_pos, Quaternion.Euler(_pitch, _yaw, 0f));
        }

        private void SetView(int mode, bool persist)
        {
            _mode = (ViewMode)Mathf.Clamp(mode, 0, 2);
            if (persist) LR2Settings.SpectatorViewMode = (int)_mode;
            if (SpectatorFixEnabled && _mode == ViewMode.Chase && _target != null)
            {
                _pos = ComputeChaseWant(_target);
                _vel = Vector3.zero;
            }
            SyncCurrentEyeHeadHidden();
        }

        public static void Ensure()
        {
            if (Instance != null) return;
            var go = new GameObject("[LR2 Spectator]") { tag = "MainCamera" };
            go.AddComponent<SpectatorCamera>();
        }

        private void Awake()
        {
            Instance = this;
            _cam = gameObject.AddComponent<Camera>();
            _cam.fieldOfView = 68f;
            _cam.nearClipPlane = 0.015f;
            _cam.farClipPlane = 1500f;
            var hd = gameObject.AddComponent<HDAdditionalCameraData>();
            hd.allowDynamicResolution = true;
            hd.allowDeepLearningSuperSampling = true;
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            hd.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High;
            hd.taaSharpenStrength = 0.3f;
            hd.stopNaNs = true;
            hd.dithering = true;
            gameObject.AddComponent<AudioListener>();
            if (SpectatorFixEnabled) LR2Audio.ListenerChanged();
            GameEvents.Killed += OnKilled;
        }

        private void OnDestroy()
        {
            SyncEyeHeadHidden(null);
            GameEvents.Killed -= OnKilled;
            if (Instance == this) Instance = null;
            if (_bg != null) Destroy(_bg);
            if (_whiteTex != null) Destroy(_whiteTex);
        }

        private void SyncEyeHeadHidden(SoldierController next)
        {
            if (_eyeHiddenSoldier == next) return;
            if (_eyeHiddenSoldier != null && !_eyeHiddenSoldier.IsLocalPlayer)
                _eyeHiddenSoldier.SetHeadHidden(false);
            _eyeHiddenSoldier = next;
            if (_eyeHiddenSoldier != null && !_eyeHiddenSoldier.IsLocalPlayer)
                _eyeHiddenSoldier.SetHeadHidden(true);
        }

        private SoldierController TargetSoldier => _target != null ? (_targetSoldier != null ? _targetSoldier : (_targetSoldier = _target.GetComponent<SoldierController>())) : null;
        private LR2.AI.BotController TargetBot => _target != null ? (_targetBot != null ? _targetBot : (_targetBot = _target.GetComponent<LR2.AI.BotController>())) : null;

        private LR2.AI.BotController CachedBot(Combatant c)
        {
            if (c == null) return null;
            if (!_botLookup.TryGetValue(c, out var b) || b == null)
            {
                b = c.GetComponent<LR2.AI.BotController>();
                _botLookup[c] = b;
            }
            return b;
        }

        private void SyncCurrentEyeHeadHidden()
        {
            if (_mode == ViewMode.Eye && _target != null)
            {
                var sc = TargetSoldier;
                SyncEyeHeadHidden(sc != null && !sc.IsDead ? sc : null);
            }
            else
            {
                SyncEyeHeadHidden(null);
            }
        }

        private void Start()
        {
            _menu = FindAnyObjectByType<LR2.UI.GameMenuController>();
            if (TuringTestRunner.IsSessionActive)
            {
                _auto = false;
                var camLock = TuringTestRunner.ActiveConfig != null ? TuringTestRunner.ActiveConfig.cameraLock : TuringCameraLockMode.FirstPersonEye;
                _mode = camLock == TuringCameraLockMode.ChaseThirdPerson ? ViewMode.Chase : ViewMode.Eye;
                if (TuringTestRunner.FocalSubject != null) SetTarget(TuringTestRunner.FocalSubject);
                else Cycle(1);
            }
            else
            {
                _mode = (ViewMode)LR2Settings.SpectatorViewMode;
                Cycle(1);
            }
            SyncCurrentEyeHeadHidden();
            if (_target != null) { _yaw = _target.transform.eulerAngles.y; _pos = Pivot(_target) - Quaternion.Euler(_pitch, _yaw, 0f) * Vector3.forward * _dist; }
            transform.position = _pos;
        }

        private bool Paused => _menu != null && _menu.IsPaused;
        private static bool MatchEnded => MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Ended;

        private void OnKilled(KillEvent e)
        {
            if (e.victim != null && e.victim == _target)
            {
                _targetDiedAt = Time.time;
                SyncCurrentEyeHeadHidden();
            }
            // auto director: cut to the killer, at most every 5 s unless our soldier just died
            if (!_auto || e.killer == null || e.killer == e.victim || !e.killer.IsAlive) return;
            if (e.victim == _target || Time.time >= _nextAutoCut) { SetTarget(e.killer); _nextAutoCut = Time.time + 5f; }
        }

        public void SetTarget(Combatant c)
        {
            if (c == null || c == _target) return;
            _target = c;
            _targetSoldier = c.GetComponent<SoldierController>();
            _targetBot = c.GetComponent<LR2.AI.BotController>();
            _targetDiedAt = -1f;
            _yaw = c.transform.eulerAngles.y;
            if (SpectatorFixEnabled)
            {
                _pos = ComputeChaseWant(c);
                _vel = Vector3.zero;
                LR2Audio.ListenerChanged();
            }
            SyncCurrentEyeHeadHidden();
        }

        private Vector3 ComputeChaseWant(Combatant c)
        {
            Vector3 pivot = Pivot(c);
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 want = pivot + rot * new Vector3(0.45f, 0.22f, -_dist);
            Vector3 toWant = want - pivot;
            float wantDist = toWant.magnitude;
            if (wantDist > 0.01f && Physics.SphereCast(pivot, 0.22f, toWant / wantDist, out var hit, wantDist, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                float safeDist = Mathf.Max(0.75f, hit.distance - 0.12f);
                float closeLift = Mathf.Clamp01(1f - safeDist / 1.8f) * 0.32f;
                want = pivot + (toWant / wantDist) * safeDist + Vector3.up * closeLift;
            }
            return want;
        }

        private void Cycle(int dir)
        {
            var all = new List<Combatant>();
            foreach (var c in Combatant.All) if (c != null && c.isActiveAndEnabled && c.GetComponent<SoldierController>() != null) all.Add(c);
            if (all.Count == 0) return;
            all.Sort((a, b) => string.CompareOrdinal(a.Team + a.DisplayName, b.Team + b.DisplayName));
            int i = Mathf.Max(0, all.IndexOf(_target));
            for (int n = 0; n < all.Count; n++)
            {
                i = (i + dir + all.Count) % all.Count;
                if (all[i].IsAlive || n == all.Count - 1) { SetTarget(all[i]); return; }
            }
        }

        private Vector3 Pivot(Combatant c)
        {
            var sc = c == _target ? TargetSoldier : c.GetComponent<SoldierController>();
            Vector3 eye = sc != null && sc.EyeTransform != null ? sc.EyeTransform.position : c.transform.position + Vector3.up * 1.6f;
            return Vector3.Lerp(c.transform.position + Vector3.up * 1.45f, eye, 0.5f);
        }

        private bool _hadMouseLookThisFrame;
        private float _flySpeed = 1f;

        // Run input, target/view switching, and head-hiding in Update (BEFORE HitReactions(500) and GenericBoneMirror(550)
        // LateUpdate) so IsViewedFirstPerson, firstPersonBodyBack, and head hiding are never 1 frame stale on view switches.
        private void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool input = !Paused && !MatchEnded;
            _hadMouseLookThisFrame = false;
            bool turingActive = TuringTestRunner.IsSessionActive;
            TuringCameraLockMode camLock = turingActive && TuringTestRunner.ActiveConfig != null
                ? TuringTestRunner.ActiveConfig.cameraLock
                : TuringCameraLockMode.AllowSwitch;

            if (turingActive)
            {
                _auto = false;
                if (TuringTestRunner.FocalSubject != null && _target != TuringTestRunner.FocalSubject)
                    SetTarget(TuringTestRunner.FocalSubject);
                if (camLock == TuringCameraLockMode.FirstPersonEye && _mode != ViewMode.Eye) SetView((int)ViewMode.Eye, false);
                else if (camLock == TuringCameraLockMode.ChaseThirdPerson && _mode != ViewMode.Chase) SetView((int)ViewMode.Chase, false);
            }

            if (input)
            {
                if ((turingActive && camLock == TuringCameraLockMode.FirstPersonEye) || ReplayViewerHUD.CursorFree
                    || LR2.UI.TuringTestHUD.CursorFree)
                {
                    if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
                }
                else
                {
                    if (Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
                    if (mouse != null)
                    {
                        if (!turingActive)
                        {
                            if (mouse.leftButton.wasPressedThisFrame) { _auto = false; Cycle(1); }
                            if (mouse.rightButton.wasPressedThisFrame) { _auto = false; Cycle(-1); }
                        }
                        Vector2 d = mouse.delta.ReadValue() * 0.12f;
                        if (d.sqrMagnitude > 1e-4f) _hadMouseLookThisFrame = true;
                        _yaw += d.x;
                        _pitch = Mathf.Clamp(_pitch - d.y, -70f, 80f);
                        float scroll = mouse.scroll.ReadValue().y;
                        if (Mathf.Abs(scroll) > 0.01f)
                        {
                            // 32: in free flight the wheel sets the flying speed, not the distance of the chase view
                            if (_mode == ViewMode.Free && LR2Tweaks.On("FreeCamSpeed"))
                            {
                                _flySpeed = Mathf.Clamp(_flySpeed * (scroll > 0f ? 1.25f : 0.8f), 0.25f, 5f);
                                LR2Tweaks.Log("FreeCamSpeed", "x" + _flySpeed.ToString("F2"));
                            }
                            else _dist = Mathf.Clamp(_dist - Mathf.Sign(scroll) * 0.4f, 1.4f, 9f);
                        }
                    }
                    if (kb != null && !LR2.UI.TacticalChatSystem.IsTyping)     // letters of a chat line are no commands
                    {
                        if (!turingActive || camLock == TuringCameraLockMode.AllowSwitch)
                            if (kb.vKey.wasPressedThisFrame) SetView(turingActive ? (_mode == ViewMode.Eye ? (int)ViewMode.Chase : (int)ViewMode.Eye) : ((int)_mode + 1) % 3, !turingActive);
                        if (!turingActive)
                        {
                            if (kb.fKey.wasPressedThisFrame) SetView(_mode == ViewMode.Free ? (int)ViewMode.Chase : (int)ViewMode.Free);
                            if (kb.spaceKey.wasPressedThisFrame) _auto = !_auto;
                            if (kb.rightArrowKey.wasPressedThisFrame) { _auto = false; Cycle(1); }
                            if (kb.leftArrowKey.wasPressedThisFrame) { _auto = false; Cycle(-1); }
                            if (kb.leftBracketKey.wasPressedThisFrame || kb.rightBracketKey.wasPressedThisFrame)
                            {
                                var bc = _target != null ? _target.GetComponent<LR2.AI.BotController>() : null;
                                if (bc != null && bc.IsAdaptiveMode)
                                    LR2.AI.AdaptiveDifficultyTracker.ManualNudge(bc, kb.rightBracketKey.wasPressedThisFrame ? 0.5f : -0.5f);
                            }
                        }
                    }
                }
            }

            if (!turingActive && (_target == null || (!_target.IsAlive && _targetDiedAt > 0f && Time.time - _targetDiedAt > 2.2f))) Cycle(1);
            SyncCurrentEyeHeadHidden();
        }

        /// <summary>B212: the replay pose pass (order 10050) rewrote the watched soldier's eye camera after this camera's
        /// LateUpdate (580): copy it again so the eye view shows the recorded eye of this frame.</summary>
        public void ResyncEyeAfterPose()
        {
            if (_mode != ViewMode.Eye || _target == null) return;
            var sc = TargetSoldier;
            if (sc == null || sc.IsDead || sc.ViewCamera == null) return;
            Transform camTf = sc.ViewCamera.transform;
            transform.SetPositionAndRotation(camTf.position, camTf.rotation);
            _pos = camTf.position;
            if (sc.ViewCamera.fieldOfView > 1f) _cam.fieldOfView = sc.ViewCamera.fieldOfView;
        }

        private void LateUpdate()
        {
            var kb = Keyboard.current;
            bool input = !Paused && !MatchEnded && !LR2.UI.TacticalChatSystem.IsTyping;
            float dt = Time.unscaledDeltaTime;

            if (_mode == ViewMode.Free || _target == null)
            {
                SyncEyeHeadHidden(null);
                _cam.nearClipPlane = 0.05f;
                Vector3 move = Vector3.zero;
                if (input && kb != null)
                {
                    if (kb.wKey.isPressed) move += Vector3.forward;
                    if (kb.sKey.isPressed) move += Vector3.back;
                    if (kb.dKey.isPressed) move += Vector3.right;
                    if (kb.aKey.isPressed) move += Vector3.left;
                    if (kb.eKey.isPressed) move += Vector3.up;
                    if (kb.qKey.isPressed) move += Vector3.down;
                }
                float speed = (input && kb != null && kb.leftShiftKey.isPressed ? 24f : 8f) * _flySpeed;
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
                transform.position += transform.rotation * move * speed * dt;
                _pos = transform.position;
                _cam.fieldOfView = 68f;
                return;
            }

            if (_mode == ViewMode.Eye)
            {
                var sc = TargetSoldier;
                if (sc != null && !sc.IsDead && sc.ViewCamera != null)
                {
                    SyncEyeHeadHidden(sc);
                    Transform camTf = sc.ViewCamera.transform;
                    transform.SetPositionAndRotation(camTf.position, camTf.rotation);
                    _pos = camTf.position;
                    _yaw = sc.Yaw;
                    if (SpectatorFixEnabled) _pitch = Mathf.Clamp(sc.Pitch, -70f, 80f);
                    _cam.fieldOfView = sc.ViewCamera.fieldOfView > 1f
                        ? sc.ViewCamera.fieldOfView
                        : LR2Settings.VerticalFov(LR2Settings.FieldOfView, _cam.aspect);
                    _cam.nearClipPlane = 0.015f;
                    return;
                }
                SyncEyeHeadHidden(null);
                _cam.nearClipPlane = 0.05f;
                Vector3 deathFocus = _target.transform.position + Vector3.up * 0.6f;
                Vector3 deathCamPos;
                if (SpectatorFixEnabled)
                {
                    Vector3 awayDir = -(Quaternion.Euler(22f, _yaw, 0f) * Vector3.forward);
                    float safeDist = 2.8f;
                    if (Physics.SphereCast(deathFocus, 0.22f, awayDir, out var deathHit, 2.8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        safeDist = Mathf.Max(0.55f, deathHit.distance - 0.12f);
                    deathCamPos = deathFocus + awayDir * safeDist;
                }
                else
                {
                    deathCamPos = deathFocus - Quaternion.Euler(22f, _yaw, 0f) * Vector3.forward * 2.8f;
                }
                transform.SetPositionAndRotation(deathCamPos, Quaternion.LookRotation((deathFocus - deathCamPos).normalized));
                _pos = deathCamPos;
                _cam.fieldOfView = 68f;
                return;
            }

            // chase: orbit behind the soldier's shoulder, pushed in by walls (with gentle yaw follow when mouse is idle)
            SyncEyeHeadHidden(null);
            _cam.nearClipPlane = 0.05f;
            if (!_hadMouseLookThisFrame && _target.IsAlive)
                _yaw = Mathf.LerpAngle(_yaw, _target.transform.eulerAngles.y, 1f - Mathf.Exp(-dt * 2.4f));
            Vector3 pivot = Pivot(_target);
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 want = ComputeChaseWant(_target);
            _pos = Vector3.SmoothDamp(_pos, want, ref _vel, 0.07f, Mathf.Infinity, dt);
            transform.SetPositionAndRotation(_pos, Quaternion.LookRotation((pivot + rot * Vector3.forward * 6f) - _pos));
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, 62f, 1f - Mathf.Exp(-dt * 6f));
        }

        // ------------------------------------------------------------------ overlay
        private void Styles()
        {
            if (_box != null) return;
            _bg = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _bg.SetPixel(0, 0, new Color(0.02f, 0.025f, 0.032f, 0.86f));
            _bg.Apply();
            _whiteTex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
            // the theme's fonts, and text colours turned to gamma (IMGUI shows them as given: the team colours came out nearly black)
            var theme = Resources.Load<LR2.UI.UITheme>("LR2/UITheme");
            Font font = theme != null && theme.bodyFont != null ? theme.bodyFont.sourceFontFile : null;
            Font heading = theme != null && theme.headingFont != null ? theme.headingFont.sourceFontFile : null;
            if (heading == null) heading = font;
            _box = new GUIStyle { normal = { background = _bg }, padding = new RectOffset(14, 14, 10, 10) };
            _head = new GUIStyle { font = heading, fontSize = 18, normal = { textColor = LR2.UI.LR2UIPolish.Amber.gamma } };
            _row = new GUIStyle { font = font, fontSize = 18, richText = true, normal = { textColor = new Color(1f, 1f, 1f, 0.94f) } };
            _hint = new GUIStyle(_row) { fontSize = 18, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 1f, 1f, 0.8f) } };
            _rowTitle = new GUIStyle(_row) { fontSize = 24, alignment = TextAnchor.MiddleCenter };
            _rowTiny = new GUIStyle(_row) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
            _row12 = new GUIStyle(_row) { fontSize = 18 };
            _row11 = new GUIStyle(_row) { fontSize = 16 };
            _num = new GUIStyle(_row) { alignment = TextAnchor.MiddleRight };
            _dim = new GUIStyle(_row) { normal = { textColor = new Color(1f, 1f, 1f, 0.76f) } };
            _dimNum = new GUIStyle(_num) { normal = { textColor = new Color(1f, 1f, 1f, 0.76f) } };
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c.gamma);

        // the full map covers the screen: the name card, the bench table and the key bar stood on top of it
        // (-lr2SpectatorOverMap leaves them there, as before)
        private LR2.UI.HUDController _hud;
        private float _hudLookAt;
        private static readonly bool OverMap = LR2RunFlags.HasFlag("-lr2SpectatorOverMap");

        /// <summary>The full map is open over a spectated match: nothing else is drawn on it.</summary>
        public static bool CoveredByMap => Instance != null && !OverMap && Instance.FullMapShown;

        private bool FullMapShown
        {
            get
            {
                if (_hud == null && Time.unscaledTime >= _hudLookAt)
                {
                    _hud = FindAnyObjectByType<LR2.UI.HUDController>();
                    _hudLookAt = Time.unscaledTime + 1f;
                }
                return _hud != null && _hud.IsFullMapOpen;
            }
        }

        private void OnGUI()
        {
            if (LR2.World.LR2TrailerRig.NoOverlay || CoveredByMap || LR2.UI.LR2LoadingIntro.IsOpaque) return;     // nothing stands on the loading curtain
            if (Paused || LR2.World.KillcamDirector.IsPlaying || TuringTestRunner.IsSessionActive) return;
            var mm = MatchManager.Instance;
            if (mm == null || mm.State == MatchState.Ended) return;
            Styles();
            float s = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            float w = Screen.width / s;

            // who we watch
            if (_target != null && _mode != ViewMode.Free)
            {
                string hp = _target.Health != null ? $"{Mathf.CeilToInt(_target.Health.Current)} HP" : "";
                string team = _target.Team == TeamId.None ? "FREE FOR ALL" : TeamUtil.ShortName(_target.Team);
                var bc = TargetBot;
                bool isAdp = bc != null && bc.IsAdaptiveMode;
                float cardH = isAdp ? 120f : 72f;
                var cardRect = new Rect(w * 0.5f - 240f, 104f, 480f, cardH);
                GUI.Box(cardRect, GUIContent.none, _box);
                GUILayout.BeginArea(new Rect(cardRect.x + 10f, cardRect.y + 6f, cardRect.width - 20f, cardRect.height - 12f));
                GUILayout.Label($"<color=#{Hex(TeamUtil.ColorFor(null, _target))}>{team}</color>   {_target.DisplayName}   <color=#CDD1D4>{(_target.IsAlive ? hp : "KIA")}</color>", _rowTitle);
                GUILayout.Label($"{(_mode == ViewMode.Chase ? "CHASE CAMERA" : "EYE VIEW")}   {(_auto ? "CHANGES BY ITSELF" : "YOU CHOOSE")}", _hint);
                GUILayout.EndArea();

                if (isAdp)
                {
                    var snap = LR2.AI.AdaptiveDifficultyTracker.GetSnapshot(bc);
                    float bx = cardRect.x + 18f, by = cardRect.y + 72f, bw = cardRect.width - 36f, bh = 8f;
                    GUI.color = new Color(0.14f, 0.17f, 0.22f, 0.95f);
                    GUI.DrawTexture(new Rect(bx, by, bw, bh), _whiteTex);

                    float curNorm = Mathf.Clamp01(snap.currentTier / LR2.AI.AdaptiveDifficultyTracker.MaxTier);
                    Color barCol = Color.Lerp(new Color(0.45f, 0.85f, 0.55f), new Color(1f, 0.78f, 0.18f), curNorm);
                    GUI.color = new Color(barCol.r, barCol.g, barCol.b, 0.82f);
                    GUI.DrawTexture(new Rect(bx, by, bw * curNorm, bh), _whiteTex);

                    // 5 tier ticks (REC / REG / HRD / VET / GOD)
                    for (int t = 0; t <= 4; t++)
                    {
                        float tx = bx + bw * (t / 4f);
                        GUI.color = new Color(0.8f, 0.85f, 0.92f, 0.45f);
                        GUI.DrawTexture(new Rect(tx - 0.5f, by - 2f, 1.5f, bh + 4f), _whiteTex);
                    }

                    // Previous marker + live marker
                    float prevNorm = Mathf.Clamp01(snap.previousTier / LR2.AI.AdaptiveDifficultyTracker.MaxTier);
                    GUI.color = new Color(1f, 1f, 1f, 0.45f);
                    GUI.DrawTexture(new Rect(bx + bw * prevNorm - 2f, by - 3f, 4f, bh + 6f), _whiteTex);
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(bx + bw * curNorm - 3f, by - 4f, 6f, bh + 8f), _whiteTex);

                    string arrow = snap.lastDelta > 0.01f ? $"<color=#5CE88A>+{snap.lastDelta:0.00}</color>"
                                 : snap.lastDelta < -0.01f ? $"<color=#FFB84D>{snap.lastDelta:0.00}</color>"
                                 : "<color=#CDD1D4>0.00</color>";
                    GUI.Label(new Rect(bx, by + 13f, bw, 22f),
                        $"<color=#6CE5FF>ADP SPECTRUM</color>  <b>{snap.currentTier:0.00}</b>/4.00 ({LR2.AI.AdaptiveDifficultyTracker.FormatTierLabel(snap.currentTier)})  {arrow}  <color=#AAB4C2>{snap.reason} · {snap.counterTag}</color>",
                        _rowTiny);
                }
            }

            // test bench (user 11-19 "this table needs work fix alighment"): a real table with fixed columns and right-aligned
            // numbers (IMGUI's font is proportional, so padding with spaces never lined up), sized to its rows
            var diff = _benchDiff;
            diff.Clear();
            int poolIdx = 0;
            var participants = mm.Participants;
            for (int i = 0; i < participants.Count; i++)
            {
                var c = participants[i];
                if (c == null) continue;
                string name = c.DisplayName ?? "";
                int a = name.LastIndexOf('['), b = name.LastIndexOf(']');
                string key = a >= 0 && b > a ? name.Substring(a + 1, b - a - 1) : "BOT";
                if (!diff.TryGetValue(key, out var v))
                {
                    if (poolIdx < _benchRowPool.Count) v = _benchRowPool[poolIdx];
                    else { v = new int[5]; _benchRowPool.Add(v); }
                    poolIdx++;
                    v[0] = v[1] = v[2] = v[3] = v[4] = 0;
                    diff[key] = v;
                }
                v[0]++; v[1] += c.stats.kills; v[2] += c.stats.deaths; v[3] += c.stats.shotsFired; v[4] += c.stats.shotsHit;
            }
            var order = _benchOrder;
            order.Clear();
            foreach (var k in diff.Keys) order.Add(k);
            order.Sort((x, y) => System.Array.IndexOf(BenchRankOrder, x).CompareTo(System.Array.IndexOf(BenchRankOrder, y)));
            var teams = _benchTeams;
            teams.Clear();
            if (mm.IsTeamMode) foreach (var t in mm.TeamsInPlay) teams.Add(t);

            LR2.AI.BotController firstAdp = null;
            var watchedBc = TargetBot;
            if (watchedBc != null && watchedBc.IsAdaptiveMode) firstAdp = watchedBc;
            else
            {
                for (int i = 0; i < participants.Count; i++)
                {
                    var c = participants[i];
                    if (c == null || !c.IsBot) continue;
                    var bc = CachedBot(c);
                    if (bc != null && bc.IsAdaptiveMode) { firstAdp = bc; break; }
                }
            }

            const float rowH = 26f, pad = 14f, tw = 340f;
            float adpExtraH = firstAdp != null ? 44f : 0f;
            float th = pad + 26f + rowH + order.Count * rowH + (teams.Count > 0 ? 10f + teams.Count * rowH : 0f) + adpExtraH + pad;
            var area = new Rect(w - tw - 20f, 196f, tw, th);
            GUI.Box(area, GUIContent.none, _box);
            float x0 = area.x + pad, y = area.y + pad;
            GUI.Label(new Rect(x0, y, tw, 24f), "AI TEST BENCH", _head);
            y += 26f;
            // columns: name | bots | K | D | K/D | ACC (right edges)
            float[] right = BenchColumnRight;
            var num = _num;
            var dim = _dim;
            var dimNum = _dimNum;
            Rect Cell(int col, float yy) => col == 0 ? new Rect(x0, yy, 110f, rowH) : new Rect(area.x + right[col] - 60f, yy, 60f, rowH);
            GUI.Label(Cell(0, y), "DIFFICULTY", dim);
            for (int col = 1; col < BenchHeaders.Length; col++) GUI.Label(Cell(col, y), BenchHeaders[col], dimNum);
            y += rowH;
            foreach (var key in order)
            {
                var v = diff[key];
                float kd = v[2] > 0 ? v[1] / (float)v[2] : v[1];
                GUI.Label(Cell(0, y), key, _row);
                GUI.Label(Cell(1, y), v[0].ToString(), num);
                GUI.Label(Cell(2, y), v[1].ToString(), num);
                GUI.Label(Cell(3, y), v[2].ToString(), num);
                GUI.Label(Cell(4, y), kd.ToString("0.00"), num);
                GUI.Label(Cell(5, y), v[3] > 0 ? $"{100f * v[4] / v[3]:0}%" : "-", num);
                y += rowH;
            }
            if (teams.Count > 0)
            {
                y += 10f;
                foreach (var t in teams)
                {
                    GUI.Label(new Rect(x0, y, 200f, rowH), $"<color=#{Hex(TeamUtil.TeamColor(t))}>{TeamUtil.ShortName(t)}</color>", _row);
                    GUI.Label(new Rect(area.x + right[5] - 120f, y, 120f, rowH), $"{mm.GetTeamScore(t)} / {mm.ScoreLimit}", num);
                    y += rowH;
                }
            }

            if (firstAdp != null)
            {
                y += 8f;
                var snap = LR2.AI.AdaptiveDifficultyTracker.GetSnapshot(firstAdp);
                string deltaStr = snap.lastDelta > 0.01f ? $"+{snap.lastDelta:0.00}" : snap.lastDelta.ToString("0.00");
                GUI.Label(new Rect(x0, y, tw - pad * 2f, 18f),
                    $"<color=#6CE5FF>ADP SPECTRUM:</color> <b>{snap.currentTier:0.00}/4</b> ({LR2.AI.AdaptiveDifficultyTracker.FormatTierLabel(snap.currentTier)}) {deltaStr}",
                    _row12);
                y += 18f;
                GUI.Label(new Rect(x0, y, tw - pad * 2f, 18f),
                    $"<color=#CDD1D4>{snap.reason} ({snap.counterTag})</color>",
                    _row11);
            }

            if (ReplayViewerHUD.Shown) return;     // its bar stands here and names the keys
            GUI.Box(new Rect(w * 0.5f - 470f, 1080f - 52f, 940f, 36f), GUIContent.none, _box);
            GUI.Label(new Rect(0f, 1080f - 52f, w, 36f),
                "LMB, RMB  next soldier       V  camera       SPACE  change by itself       SCROLL  zoom       F3  bot details       [ ]  bot skill", _hint);
        }
    }
}
