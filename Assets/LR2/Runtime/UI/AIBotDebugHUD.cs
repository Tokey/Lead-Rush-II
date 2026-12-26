using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.World;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// B181/B185: Toggleable AI vs AI debug HUD ("see what the bot sees, thinks, presses, and exchanges with Groq").
    /// Cycles Off -> Followed Bot -> All Bots via F3 (or Settings -> AI DEBUG HUD) when spectating
    /// or when <c>-lr2BotDebugHud</c> is passed. Strictly read-only on bot logic, zero per-frame GC,
    /// and hides automatically during killcams, pauses, and end screens.
    /// </summary>
    [DefaultExecutionOrder(650)]
    public class AIBotDebugHUD : MonoBehaviour
    {
        public static AIBotDebugHUD Instance { get; private set; }
        public static readonly bool DevFlagRequested = HasCliFlag("-lr2BotDebugHud");

        private const int ConeSegments = 20;
        private const int MaxBadgePool = 20;
        private const int MaxPathCorners = 64;
        private const int GoalTimelineMax = 8;
        private const int KeycapCount = 15;
        private const float PanelRefreshInterval = 1f / 15f; // 15 Hz panel text refresh; world lines update every frame
        private const float MaxOtherBadgeDist = 75f;

        private static readonly string[] KeycapLabels =
        {
            "W", "A", "S", "D", "Q", "E", "SHF", "CTR", "X", "SPC", "SLD", "R", "G", "RMB", "LMB"
        };
        private static readonly float[] KeycapWidths =
        {
            34f, 34f, 34f, 34f, 34f, 34f, 44f, 44f, 32f, 44f, 44f, 32f, 32f, 46f, 46f
        };
        private static readonly Color KeyBgIdle = new Color(0.10f, 0.13f, 0.18f, 0.92f);
        private static readonly Color KeyBgMoveActive = new Color(0.95f, 0.48f, 0.14f, 0.98f);
        private static readonly Color KeyBgCombatActive = new Color(0.92f, 0.25f, 0.26f, 0.98f);
        private static readonly Color KeyTxtIdle = new Color(0.60f, 0.67f, 0.76f, 0.92f);
        private static readonly Color KeyTxtActive = new Color(0.04f, 0.06f, 0.09f, 1.0f);

        // Public read-only metrics for LR2BotHudAudit verification
        public float LastFrameCostMs { get; private set; }
        public long LastOffAllocBytes { get; private set; }
        public int ActiveLineCount { get; private set; }
        public int ActiveBadgeCount { get; private set; }
        public bool IsOverlayVisible { get; private set; }
        public bool IsCanvasEnabled => _canvas != null && _canvas.enabled;
        public bool IsInputsPanelVisible => _inputsPanelGo != null && _inputsPanelGo.activeSelf && IsCanvasEnabled;
        public bool IsWirePanelVisible => _wirePanelGo != null && _wirePanelGo.activeSelf && IsCanvasEnabled;
        public int ActiveKeycapMask { get; private set; }
        public string LastInputsText => _inputsReadoutText != null ? _inputsReadoutText.text : "";
        public string LastWireText => _wireBodyText != null ? _wireBodyText.text : "";
        public int ActiveLinePoolEnabledCount { get { int n = 0; for (int i = 0; i < _linePool.Count; i++) if (_linePool[i] != null && _linePool[i].gameObject.activeSelf) n++; return n; } }
        public int ActiveBadgePoolEnabledCount { get { int n = 0; for (int i = 0; i < _badgePool.Count; i++) if (_badgePool[i].root != null && _badgePool[i].root.activeSelf) n++; return n; } }
        public BotController LastFollowedBot { get; private set; }
        public Color LastFollowedTargetLosColor { get; private set; }
        public bool LastFollowedTargetVisible { get; private set; }
        public bool LastFollowedTargetIsBbTarget { get; private set; }
        public bool LastFollowedHasTargetThreat { get; private set; }
        public int LastPathCornerCount { get; private set; }
        public Vector3 LastPathEnd { get; private set; }
        public string LastLeftText => _leftText != null ? _leftText.text : "";
        public string LastRightText => _rightText != null ? _rightText.text : "";

        private Canvas _canvas;
        private Canvas _badgeCanvas;
        private CanvasGroup _canvasGroup;
        private RectTransform _panelRt;
        private Image _accentStripe;
        private TMP_Text _headerText;
        private TMP_Text _leftText;
        private TMP_Text _rightText;
        private GameObject _inputsPanelGo;
        private RectTransform _inputsPanelRt;
        private float _inputsPanelWidth = 720f;
        private float _inputsWidthAllKeys = 720f;   // panel width with all 15 keycaps showing
        private float _inputsWidthNoMouseKeys = 720f; // panel width when RMB / LMB hide (the mouse widget shows them)
        private bool _inputsMouseLayout;
        private RectTransform _mouseRt;
        private const float MouseWidgetWidth = 190f;
        /// <summary>12-22 (user: "make sure all ui texts are perfectly readable"): the panels are laid out small and drawn this
        /// much larger, so their 12.4 to 13.2 point texts come out at 16 to 17 of the 1080 high canvas.</summary>
        private const float TextScale = 1.3f;
        private const float WireWidth = 540f;
        private const float MouseWidgetGap = 10f;
        private TMP_Text _inputsReadoutText;
        private readonly Image[] _keyBg = new Image[KeycapCount];
        private readonly TMP_Text[] _keyTxt = new TMP_Text[KeycapCount];
        private int _appliedKeyMask = -1;
        // ---- mouse widget (spectate): LMB / RMB lights + look-delta pad with a fading dot trail and a deg/s readout
        private const int MouseTrailMax = 16;
        [Header("Mouse widget (spectated soldier's fire / ADS / look)")]
        [Tooltip("Show the mouse widget (LMB fire, RMB ADS, look-delta pad with trail, yaw/pitch deg/s) beside the key strip while spectating.")]
        [SerializeField] private bool showMouseWidget = true;
        [Tooltip("Look speed (deg/s) that pushes the pad dot to the edge of the pad.")]
        [SerializeField, Min(30f)] private float mousePadMaxDegPerSec = 720f;
        [Tooltip("Smoothing time (s) of the look speed shown by the dot and readout; 0 = raw per-frame delta.")]
        [SerializeField, Range(0f, 0.3f)] private float mouseSmoothSeconds = 0.04f;
        [Tooltip("Dots in the fading trail behind the pad dot (0 = no trail).")]
        [SerializeField, Range(0, MouseTrailMax)] private int mouseTrailLength = 12;
        private GameObject _mouseGo;
        private Image _mouseLmb, _mouseRmb, _mouseDot;
        private TMP_Text _mouseLmbTxt, _mouseRmbTxt, _mouseReadout;
        private readonly Image[] _mouseTrail = new Image[MouseTrailMax];
        private readonly Vector2[] _mouseTrailPos = new Vector2[MouseTrailMax];
        private int _mouseTrailHead;
        private Vector2 _mouseRate; // smoothed yaw, pitch in deg/s
        private SoldierController _mouseSoldier;
        private float _nextMouseText;
        public bool MouseLmbLit { get; private set; }
        public bool MouseRmbLit { get; private set; }
        public Vector2 MouseLookRateDegPerSec => _mouseRate;
        public bool IsMouseWidgetVisible => _mouseGo != null && _mouseGo.activeSelf;
        private const float MousePadHalf = 24f;

        private GameObject _wirePanelGo;
        private RectTransform _wirePanelRt;
        private Image _wireStripe;
        private TMP_Text _wireHeaderText;
        private TMP_Text _wireBodyText;
        private int _wireCompactState = -1;
        private UITheme _theme;
        private GameMenuController _menu;
        private float _nextMenuLookupAt;
        private bool _lastMinimapBottom = true;

        private Material _lineMaterial;
        private Material _lineThroughWallMaterial;
        private Material _coneMaterial;
        private Mesh _coneMesh;
        private GameObject _coneObject;
        private MeshRenderer _coneRenderer;
        private readonly Vector3[] _coneVerts = new Vector3[ConeSegments + 2];
        private readonly Color32[] _coneColors = new Color32[ConeSegments + 2];
        private readonly int[] _coneTris = new int[ConeSegments * 3];

        private sealed class BadgeSlot
        {
            public GameObject root;
            public RectTransform rt;
            public TMP_Text txt;
            public BotController lastBot;
        }

        private sealed class CachedPathEntry
        {
            public readonly NavMeshPath path = new NavMeshPath();
            public readonly Vector3[] corners = new Vector3[MaxPathCorners];
            public int count;
            public Vector3 lastDest;
            public float nextRefreshAt;
        }

        private readonly List<LineRenderer> _linePool = new List<LineRenderer>(64);
        private readonly List<BadgeSlot> _badgePool = new List<BadgeSlot>(MaxBadgePool);
        private static readonly string[] AdaptiveTierShort = { "REC", "REG", "HRD", "VET", "GOD" };
        private readonly Dictionary<EntityId, CachedPathEntry> _cachedPaths = new Dictionary<EntityId, CachedPathEntry>(24);
        private readonly Dictionary<EntityId, BotController> _botCompCache = new Dictionary<EntityId, BotController>(24);
        private readonly Dictionary<EntityId, string> _name14Cache = new Dictionary<EntityId, string>(32);
        private readonly Dictionary<EntityId, string> _name18Cache = new Dictionary<EntityId, string>(32);
        private readonly Dictionary<EntityId, string> _name22Cache = new Dictionary<EntityId, string>(32);
        private readonly Dictionary<EntityId, string> _diffTagCache = new Dictionary<EntityId, string>(8);
        private int _usedLines;
        private int _prevUsedLines;
        private int _usedBadges;
        private int _prevUsedBadges;
        private int _pathRefreshStagger;
        private int _pathCalcsThisFrame;

        private readonly Vector3[] _ringVerts = new Vector3[17];
        private readonly Vector3[] _workPts = new Vector3[MaxPathCorners];
        private readonly List<ThreatRecord> _threatScratch = new List<ThreatRecord>(16);
        private readonly List<BotController> _botsScratch = new List<BotController>(24);
        private readonly StringBuilder _sbHeader = new StringBuilder(160);
        private readonly StringBuilder _sbLeft = new StringBuilder(2048);
        private readonly StringBuilder _sbRight = new StringBuilder(2048);
        private readonly StringBuilder _sbBadge = new StringBuilder(96);
        private readonly StringBuilder _sbInputs = new StringBuilder(256);
        private readonly StringBuilder _sbMouse = new StringBuilder(96);
        private readonly StringBuilder _sbWire = new StringBuilder(1536);
        private readonly Stopwatch _sw = new Stopwatch();
        private float _nextPanelRefresh;
        private float _nextBadgeRefresh;
        private bool _refreshBadgesThisFrame;
        private SpectatorCamera.ViewMode _lastSpecView = (SpectatorCamera.ViewMode)(-1);
        private BotController _lastPanelBot;
        private float _matchStartTime = -1f;
        private bool _hiddenState = true;
        private static bool _cliInitApplied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            _cliInitApplied = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryCreate();
        }

        private static void OnSceneLoaded(Scene s, LoadSceneMode m) => TryCreate();

        private static void TryCreate()
        {
            if (SceneManager.GetActiveScene().name == LR2Session.MenuScene) return;
            if (FindAnyObjectByType<AIBotDebugHUD>() != null) return;
            var go = new GameObject("[LR2 AIBotDebugHUD]");
            go.AddComponent<AIBotDebugHUD>();
        }

        private static bool HasCliFlag(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        private static int ParseCliMode()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "-lr2BotDebugHud", StringComparison.OrdinalIgnoreCase)) continue;
                if (i + 1 < args.Length && int.TryParse(args[i + 1], out int parsed))
                    return Mathf.Clamp(parsed, 0, 2);
                return 1;
            }
            return -1;
        }

        public static void SetModeForAudit(int mode) => LR2Settings.BotDebugHudCliOverride = mode < 0 ? -1 : Mathf.Clamp(mode, 0, 2);

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            if (!_cliInitApplied)
            {
                _cliInitApplied = true;
                int cliMode = ParseCliMode();
                if (cliMode >= 0) LR2Settings.BotDebugHudCliOverride = cliMode;
            }
            SceneManager.sceneLoaded -= OnInstanceSceneLoaded;
            SceneManager.sceneLoaded += OnInstanceSceneLoaded;
            _theme = Resources.Load<UITheme>("LR2/UITheme");
            BuildPanel();
            BuildMaterialsAndCone();
            HideAll(force: true);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnInstanceSceneLoaded;
            if (Instance == this) Instance = null;
            if (_coneMesh != null) Destroy(_coneMesh);
            if (_lineMaterial != null) Destroy(_lineMaterial);
            if (_lineThroughWallMaterial != null) Destroy(_lineThroughWallMaterial);
            if (_coneMaterial != null) Destroy(_coneMaterial);
        }

        private void OnInstanceSceneLoaded(Scene s, LoadSceneMode m)
        {
            _menu = null;
            _nextMenuLookupAt = 0f;
            _cachedPaths.Clear();
            _botCompCache.Clear();
            _name14Cache.Clear();
            _name18Cache.Clear();
            _name22Cache.Clear();
            _diffTagCache.Clear();
            _matchStartTime = -1f;
        }

        public static bool IsCurrentlyHidden => Instance == null || !Instance.isActiveAndEnabled || Instance._hiddenState;

        private bool IsAllowedInScene()
        {
            if (MatchManager.Instance == null) return false;
            if (TuringTestRunner.IsSessionActive) return false;
            if (ReplayStudio.Mode == ReplayStudioMode.SideBySide) return false;     // it would name the bot of the pair
            return DevFlagRequested || SpectatorCamera.Instance != null || (SkirmishSetup.Active && SkirmishSetup.PlayerSpectates);
        }

        private void LateUpdate()
        {
            long allocStart = GC.GetAllocatedBytesForCurrentThread();
            bool f3Pressed = Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame;
            int mode = LR2Settings.BotDebugHudMode;

            if (mode <= 0 && !f3Pressed)
            {
                if (!_hiddenState) HideAll(force: false);
                LastFrameCostMs = 0f;
                LastOffAllocBytes = GC.GetAllocatedBytesForCurrentThread() - allocStart;
                return;
            }

            bool allowed = IsAllowedInScene();
            if (!allowed)
            {
                if (!_hiddenState) HideAll(force: false);
                LastFrameCostMs = 0f;
                LastOffAllocBytes = GC.GetAllocatedBytesForCurrentThread() - allocStart;
                return;
            }

            if (_menu == null && Time.unscaledTime >= _nextMenuLookupAt)
            {
                _nextMenuLookupAt = Time.unscaledTime + 1.0f;
                _menu = FindAnyObjectByType<GameMenuController>();
            }
            bool paused = _menu != null && _menu.IsPaused;
            var mm = MatchManager.Instance;
            bool ended = mm != null && mm.State == MatchState.Ended;

            if (!paused && !ended && f3Pressed)
            {
                LR2Settings.BotDebugHudMode = (mode + 1) % 3;
                mode = LR2Settings.BotDebugHudMode;
            }

            if (mode <= 0 || paused || ended || KillcamDirector.IsPlaying || SpectatorCamera.CoveredByMap)
            {
                HideAll(force: false);
                LastFrameCostMs = 0f;
                LastOffAllocBytes = GC.GetAllocatedBytesForCurrentThread() - allocStart;
                return;
            }

            _sw.Restart();
            _usedLines = 0;
            _usedBadges = 0;
            IsOverlayVisible = true;
            _hiddenState = false;
            if (_rowY != RowY) LayoutInputsRow(_inputsMouseLayout);
            if (_canvas != null && !_canvas.enabled) _canvas.enabled = true;
            if (_badgeCanvas != null)
            {
                bool needBadgeCanvas = mode >= 2;
                if (_badgeCanvas.enabled != needBadgeCanvas) _badgeCanvas.enabled = needBadgeCanvas;
            }
            if (_canvasGroup != null) _canvasGroup.alpha = 1f;

            if (_matchStartTime < 0f && mm != null && mm.State == MatchState.Playing)
            {
                float elapsed = mm.Settings != null ? Mathf.Max(0f, mm.Settings.timeLimitSeconds - mm.TimeRemaining) : 0f;
                _matchStartTime = Time.time - elapsed;
            }

            ApplyDockPosition();
            CollectBots(_botsScratch);
            BotController followed = ResolveFollowedBot(_botsScratch);
            LastFollowedBot = followed;
            LastFollowedHasTargetThreat = false;
            LastFollowedTargetIsBbTarget = false;
            LastFollowedTargetVisible = false;
            LastFollowedTargetLosColor = Color.clear;
            LastPathCornerCount = 0;

            float unscaledNow = Time.unscaledTime;
            _refreshBadgesThisFrame = mode >= 2 && unscaledNow >= _nextBadgeRefresh;
            if (_refreshBadgesThisFrame) _nextBadgeRefresh = unscaledNow + PanelRefreshInterval;
            _pathCalcsThisFrame = 0;

            Camera cam = ResolveCamera();
            var curSpecView = SpectatorCamera.Instance != null ? SpectatorCamera.Instance.CurrentView : SpectatorCamera.ViewMode.Chase;
            bool viewOrTargetChanged = curSpecView != _lastSpecView || followed != _lastPanelBot;
            bool panelTick = viewOrTargetChanged || unscaledNow >= _nextPanelRefresh;
            if (panelTick)
            {
                _nextPanelRefresh = unscaledNow + PanelRefreshInterval;
                _lastSpecView = curSpecView;
                _lastPanelBot = followed;
            }

            if (followed != null)
            {
                DrawFollowedBotWorld(followed);
                if (mode >= 2)
                    DrawOtherBots(_botsScratch, followed, cam);
                if (_inputsPanelGo != null && !_inputsPanelGo.activeSelf) _inputsPanelGo.SetActive(true);
                if (_wirePanelGo != null && !_wirePanelGo.activeSelf) _wirePanelGo.SetActive(true);
                UpdateInputKeycaps(followed, panelTick);
                var fs = followed.Soldier;
                UpdateMouseWidget(fs, followed.LastInputFire || (fs != null && fs.LastFireInput), followed.LastInputAim || (fs != null && fs.IsAiming));
                if (panelTick)
                {
                    RefreshPanelText(followed, mode);
                    RefreshWirePanel(followed);
                }
            }
            else
            {
                if (_coneObject != null && _coneObject.activeSelf) _coneObject.SetActive(false);
                if (mode >= 2)
                    DrawOtherBots(_botsScratch, null, cam);
                if (_inputsPanelGo != null && _inputsPanelGo.activeSelf) _inputsPanelGo.SetActive(false);
                if (_wirePanelGo != null && _wirePanelGo.activeSelf) _wirePanelGo.SetActive(false);
                ClearInputKeycaps();
                var specTgt = SpectatorCamera.Target;
                var specSoldier = specTgt != null ? specTgt.GetComponent<SoldierController>() : null; // a spectated human has no BotController
                UpdateMouseWidget(specSoldier, specSoldier != null && specSoldier.LastFireInput, specSoldier != null && specSoldier.IsAiming);
                if (panelTick)
                    RefreshNoBotPanel(mode, _botsScratch.Count);
            }

            HideUnusedPooledVisuals();
            ActiveLineCount = _usedLines;
            ActiveBadgeCount = _usedBadges;
            _sw.Stop();
            LastFrameCostMs = (float)_sw.Elapsed.TotalMilliseconds;
            LastOffAllocBytes = 0;
        }

        private void HideAll(bool force)
        {
            if (_hiddenState && !force) return;
            _hiddenState = true;
            IsOverlayVisible = false;
            ActiveLineCount = 0;
            ActiveBadgeCount = 0;
            if (_inputsPanelGo != null && _inputsPanelGo.activeSelf) _inputsPanelGo.SetActive(false);
            if (_wirePanelGo != null && _wirePanelGo.activeSelf) _wirePanelGo.SetActive(false);
            ClearInputKeycaps();
            if (_mouseGo != null && _mouseGo.activeSelf) _mouseGo.SetActive(false);
            MouseLmbLit = MouseRmbLit = false;
            if (_canvas != null) _canvas.enabled = false;
            if (_badgeCanvas != null) _badgeCanvas.enabled = false;
            if (_canvasGroup != null) _canvasGroup.alpha = 0f;
            if (_coneObject != null) _coneObject.SetActive(false);
            for (int i = 0; i < _linePool.Count; i++)
                if (_linePool[i] != null && _linePool[i].gameObject.activeSelf) _linePool[i].gameObject.SetActive(false);
            for (int i = 0; i < _badgePool.Count; i++)
                if (_badgePool[i].root != null && _badgePool[i].root.activeSelf) _badgePool[i].root.SetActive(false);
            _prevUsedLines = 0;
            _prevUsedBadges = 0;
        }

        private void HideUnusedPooledVisuals()
        {
            for (int i = _usedLines; i < _prevUsedLines && i < _linePool.Count; i++)
                if (_linePool[i] != null) _linePool[i].gameObject.SetActive(false);
            _prevUsedLines = _usedLines;

            for (int i = _usedBadges; i < _prevUsedBadges && i < _badgePool.Count; i++)
            {
                if (_badgePool[i].root != null) _badgePool[i].root.SetActive(false);
                _badgePool[i].lastBot = null;
            }
            _prevUsedBadges = _usedBadges;
        }

        private static Camera ResolveCamera()
        {
            if (SpectatorCamera.Instance != null && SpectatorCamera.Instance.Cam != null)
                return SpectatorCamera.Instance.Cam;
            return Camera.main;
        }

        private void CollectBots(List<BotController> dst)
        {
            dst.Clear();
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || !c.isActiveAndEnabled || !c.IsBot) continue;
                EntityId cid = c.GetEntityId();
                if (!_botCompCache.TryGetValue(cid, out var bot))
                {
                    bot = c.GetComponent<BotController>();
                    _botCompCache[cid] = bot;
                }
                if (bot != null) dst.Add(bot);
            }
        }

        private BotController ResolveFollowedBot(List<BotController> bots)
        {
            var specTarget = SpectatorCamera.Target;
            if (specTarget != null)
            {
                var bc = specTarget.GetComponent<BotController>();
                if (bc != null) return bc;
            }
            if (LastFollowedBot != null && LastFollowedBot.isActiveAndEnabled && LastFollowedBot.Soldier != null && !LastFollowedBot.Soldier.IsDead)
                return LastFollowedBot;
            for (int i = 0; i < bots.Count; i++)
                if (bots[i].Soldier != null && !bots[i].Soldier.IsDead) return bots[i];
            return bots.Count > 0 ? bots[0] : null;
        }

        // ------------------------------------------------------------------ world overlays
        private void DrawFollowedBotWorld(BotController bot)
        {
            _threatScratch.Clear();
            var soldier = bot.Soldier;
            if (soldier == null || soldier.IsDead)
            {
                if (_coneObject != null && _coneObject.activeSelf) _coneObject.SetActive(false);
                return;
            }

            var bb = bot.Blackboard;
            var intent = bot.Intent;
            Vector3 eye = soldier.EyeTransform != null ? soldier.EyeTransform.position : bot.transform.position + Vector3.up * 1.62f;
            bool inEyeView = SpectatorCamera.Instance != null && SpectatorCamera.Instance.CurrentView == SpectatorCamera.ViewMode.Eye;

            // 1. NavMesh Path + destination marker (zero-alloc cached path refreshed at 5 Hz, live corner 0)
            if (TryGetBotPathCorners(bot, isFollowed: true, out var pathPts, out int count))
            {
                LastPathCornerCount = count;
                LastPathEnd = pathPts[count - 1];
                for (int i = 0; i < count; i++)
                    _workPts[i] = pathPts[i] + Vector3.up * 0.08f;
                DrawPolyline(_workPts, count, new Color(0.18f, 0.90f, 1.0f, 0.90f), 0.042f);
                DrawGroundRing(LastPathEnd + Vector3.up * 0.08f, 0.42f, new Color(0.18f, 0.90f, 1.0f, 0.95f), 0.032f);
            }
            if (intent.hasDestination)
            {
                Vector3 dest = intent.destination + Vector3.up * 0.07f;
                DrawGroundRing(dest, 0.28f, new Color(0.32f, 1.0f, 0.48f, 0.92f), 0.028f);
                DrawSegment(dest, dest + Vector3.up * 0.95f, new Color(0.32f, 1.0f, 0.48f, 0.72f), 0.025f);
            }

            // 2. View cone on the ground
            DrawViewCone(bot, bb);

            // 3. Lines of sight to all known threats (green=visible, red=engaging, amber=remembered; skip self-eye lines in Eye view to avoid near-clip quads)
            if (bot.Perception != null)
            {
                bot.Perception.CopyThreatsNonAlloc(_threatScratch);
                for (int i = 0; i < _threatScratch.Count; i++)
                {
                    var tr = _threatScratch[i];
                    if (tr == null || tr.combatant == null || !tr.combatant.IsAlive) continue;
                    bool engagingThis = tr.visible && tr.combatant == bb.target && intent.allowFire;
                    Color losCol = engagingThis ? new Color(1.0f, 0.22f, 0.20f, 0.96f)
                                 : tr.visible     ? new Color(0.20f, 0.98f, 0.42f, 0.92f)
                                                  : new Color(1.0f, 0.70f, 0.14f, 0.85f);
                    Vector3 dstPt = tr.visible ? tr.combatant.ChestPosition : tr.lastKnownPosition + Vector3.up * 1.25f;
                    if (!inEyeView)
                        DrawSegment(eye, dstPt, losCol, engagingThis ? 0.036f : 0.026f, throughWall: true);
                    if (!tr.visible || inEyeView)
                        DrawDiamond(tr.visible ? dstPt : tr.lastKnownPosition + Vector3.up * 1.15f, 0.30f, losCol, 0.024f, throughWall: true);
                    if (tr.combatant == bb.target)
                    {
                        LastFollowedHasTargetThreat = true;
                        LastFollowedTargetIsBbTarget = true;
                        LastFollowedTargetVisible = tr.visible;
                        LastFollowedTargetLosColor = losCol;
                    }
                    else if (!LastFollowedHasTargetThreat)
                    {
                        LastFollowedHasTargetThreat = true;
                        LastFollowedTargetIsBbTarget = false;
                        LastFollowedTargetVisible = tr.visible;
                        LastFollowedTargetLosColor = losCol;
                    }
                }
            }

            // 4. Muzzle aim ray, current aim point vs true target position (uncapped range), error segment, and look point
            var gun = soldier.ActiveFirearm;
            Vector3 muzzleStart = gun != null && gun.Muzzle != null ? gun.Muzzle.position : soldier.AimOrigin;
            bool hasLiveTarget = bb.target != null && bb.targetVisible && bb.target.IsAlive;
            Vector3 truePt = hasLiveTarget ? (bot.DebugAimingAtHead ? bb.target.HeadPosition : bb.target.ChestPosition) : Vector3.zero;
            float rayLen = hasLiveTarget
                ? Mathf.Max(2f, Vector3.Distance(soldier.AimOrigin, truePt))
                : (bb.target != null && bb.targetDistance > 1f ? Mathf.Max(2f, bb.targetDistance) : 18f);
            Vector3 aimDir = soldier.AimDirection.sqrMagnitude > 0.01f ? soldier.AimDirection.normalized : bot.transform.forward;
            Vector3 aimPointAtDist = soldier.AimOrigin + aimDir * rayLen;
            if (!inEyeView)
            {
                Color rayCol = bot.LastInputFire ? new Color(1.0f, 0.42f, 0.25f, 0.92f) : new Color(0.95f, 0.97f, 1.0f, 0.75f);
                DrawSegment(muzzleStart, aimPointAtDist, rayCol, 0.018f);
            }
            if (hasLiveTarget)
            {
                DrawCross3D(aimPointAtDist, 0.18f, new Color(0.35f, 0.95f, 1.0f, 0.96f), 0.022f, throughWall: true);
                DrawDiamond(truePt, 0.20f, new Color(1.0f, 0.24f, 0.28f, 0.96f), 0.024f, throughWall: true);
                DrawSegment(aimPointAtDist, truePt, new Color(1.0f, 0.85f, 0.30f, 0.85f), 0.016f, throughWall: true);
            }
            if (bot.DebugHasLookPoint)
            {
                Color lookCol = new Color(0.55f, 0.78f, 1.0f, 0.78f);
                DrawDiamond(bot.DebugLookPoint, 0.18f, lookCol, 0.018f);
                if (!inEyeView) DrawSegment(eye, bot.DebugLookPoint, new Color(0.55f, 0.78f, 1.0f, 0.35f), 0.012f);
            }

            // 5. Fading noise marker + under-fire damage direction
            if (bb.hasNoise)
            {
                float age = Time.time - bb.noiseTime;
                float fade = Mathf.Clamp01(1f - age / 8f);
                if (fade > 0.02f)
                {
                    Color nCol = new Color(1.0f, 0.58f, 0.15f, fade * 0.90f);
                    float r = Mathf.Lerp(0.55f, 1.45f, 1f - fade);
                    DrawGroundRing(bb.noisePosition + Vector3.up * 0.08f, r, nCol, 0.028f);
                    DrawSegment(bb.noisePosition + Vector3.up * 0.08f, bb.noisePosition + Vector3.up * 0.85f, nCol, 0.022f);
                }
            }
            if (!inEyeView && (bb.recentlyDamaged || bb.underFire) && bb.lastDamageDirection.sqrMagnitude > 0.001f)
            {
                Vector3 chest = bot.transform.position + Vector3.up * 1.32f;
                Vector3 d = bb.lastDamageDirection.normalized;
                DrawSegment(chest, chest - d * 1.4f, new Color(1.0f, 0.14f, 0.18f, 0.95f), 0.036f, throughWall: true);
            }
        }

        private void DrawViewCone(BotController bot, BotBlackboard bb)
        {
            if (_coneObject == null || _coneMesh == null) return;
            _coneObject.SetActive(true);
            float fov = bb.difficulty != null ? bb.difficulty.fieldOfView : 110f;
            float halfRad = fov * 0.5f * Mathf.Deg2Rad;
            float range = Mathf.Min(bb.difficulty != null ? bb.difficulty.visionRange : 70f, 22f);
            Vector3 basePos = bot.transform.position + Vector3.up * 0.06f;
            Vector3 fwd = bot.Combatant != null && bot.Combatant.ViewDirection.sqrMagnitude > 0.01f
                ? bot.Combatant.ViewDirection : bot.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            float baseYaw = Mathf.Atan2(fwd.x, fwd.z);

            _coneVerts[0] = basePos;
            for (int i = 0; i <= ConeSegments; i++)
            {
                float t = (float)i / ConeSegments;
                float a = baseYaw + Mathf.Lerp(-halfRad, halfRad, t);
                Vector3 edge = basePos + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * range;
                _coneVerts[i + 1] = edge;
                _workPts[i] = edge;
            }
            _coneMesh.vertices = _coneVerts;
            _coneMesh.RecalculateBounds();

            Color edgeCol = new Color(1.0f, 0.88f, 0.35f, 0.62f);
            DrawSegment(basePos, _coneVerts[1], edgeCol, 0.022f);
            DrawSegment(basePos, _coneVerts[ConeSegments + 1], edgeCol, 0.022f);
            DrawPolyline(_workPts, ConeSegments + 1, new Color(1.0f, 0.88f, 0.35f, 0.42f), 0.020f);
        }

        private bool TryGetBotPathCorners(BotController bot, bool isFollowed, out Vector3[] corners, out int count)
        {
            corners = null;
            count = 0;
            var agent = bot != null ? bot.Agent : null;
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh || !agent.hasPath)
                return false;

            EntityId id = bot.GetEntityId();
            if (!_cachedPaths.TryGetValue(id, out var entry))
            {
                entry = new CachedPathEntry();
                _cachedPaths[id] = entry;
            }

            Vector3 dest = agent.pathEndPosition;
            float now = Time.unscaledTime;
            bool destChanged = (dest - entry.lastDest).sqrMagnitude > (isFollowed ? 0.25f : 0.50f);
            bool needRecalc = entry.count < 2 || destChanged || (now >= entry.nextRefreshAt && !agent.pathPending);
            bool budgetOk = (isFollowed && (entry.count < 2 || destChanged)) || _pathCalcsThisFrame == 0;
            if (budgetOk && needRecalc && !(agent.pathPending && !isFollowed && entry.count >= 2))
            {
                _pathCalcsThisFrame++;
                entry.lastDest = dest;
                entry.nextRefreshAt = now + (isFollowed ? 0.40f : 0.70f) + ((_pathRefreshStagger++) % 5) * 0.03f;
                if (agent.CalculatePath(dest, entry.path) && entry.path.status != NavMeshPathStatus.PathInvalid)
                    entry.count = entry.path.GetCornersNonAlloc(entry.corners);
                else
                    entry.count = 0;
            }

            if (entry.count < 2) return false;
            entry.corners[0] = agent.nextPosition;
            while (entry.count > 2 && (entry.corners[1] - entry.corners[0]).sqrMagnitude < 0.64f)
            {
                for (int i = 1; i < entry.count - 1; i++) entry.corners[i] = entry.corners[i + 1];
                entry.count--;
            }
            corners = entry.corners;
            count = entry.count;
            return true;
        }

        private void DrawOtherBots(List<BotController> bots, BotController followed, Camera cam)
        {
            for (int i = 0; i < bots.Count; i++)
            {
                var b = bots[i];
                if (b == null || b == followed || b.Soldier == null || b.Soldier.IsDead) continue;

                Color teamCol = b.Combatant != null ? TeamUtil.TeamColor(b.Combatant.Team) : Color.white;
                if (TryGetBotPathCorners(b, isFollowed: false, out var pathPts, out int n))
                {
                    for (int k = 0; k < n; k++) _workPts[k] = pathPts[k] + Vector3.up * 0.06f;
                    DrawPolyline(_workPts, n, new Color(teamCol.r, teamCol.g, teamCol.b, 0.42f), 0.022f);
                }

                var bb = b.Blackboard;
                if (bb.target != null && bb.target.IsAlive)
                {
                    Vector3 eye = b.Soldier.EyeTransform != null ? b.Soldier.EyeTransform.position : b.transform.position + Vector3.up * 1.6f;
                    bool engaging = bb.targetVisible && b.Intent.allowFire;
                    Color lc = engaging ? new Color(1f, 0.25f, 0.22f, 0.65f)
                             : bb.targetVisible ? new Color(0.24f, 0.95f, 0.44f, 0.60f)
                             : new Color(1f, 0.72f, 0.20f, 0.45f);
                    Vector3 dst = bb.targetVisible ? bb.target.ChestPosition : bb.targetLastKnown + Vector3.up * 1.25f;
                    DrawSegment(eye, dst, lc, 0.018f, throughWall: true);
                }

                if (cam != null && _usedBadges < MaxBadgePool)
                    DrawBotBadge(b, cam, teamCol);
            }
        }

        private void DrawBotBadge(BotController bot, Camera cam, Color teamCol)
        {
            Vector3 world = bot.transform.position + Vector3.up * 2.15f;
            Vector3 vp = cam.WorldToViewportPoint(world);
            if (vp.z <= 0.5f || vp.z > MaxOtherBadgeDist || vp.x < 0.02f || vp.x > 0.98f || vp.y < 0.02f || vp.y > 0.98f)
                return;

            var slot = AcquireBadge();
            slot.rt.anchorMin = slot.rt.anchorMax = new Vector2(vp.x, vp.y);
            slot.rt.anchoredPosition = Vector2.zero;
            if (!_refreshBadgesThisFrame && slot.lastBot == bot) return;
            slot.lastBot = bot;

            var txt = slot.txt;
            var bb = bot.Blackboard;
            _sbBadge.Clear();
            string dName = CachedBotName(bot, 18);
            _sbBadge.Append(dName).Append(" · ").Append(GoalTag(bot.Intent.goal))
                .Append("\nHP ").Append(Mathf.CeilToInt(bb.health01 * 100f));
            if (bb.targetVisible) _sbBadge.Append(bot.Intent.allowFire ? " · ENG" : " · VIS");
            else if (bb.target != null && bb.TimeSinceSeen < 10f) _sbBadge.Append(" · MEM");
            if (bot.IsAdaptiveMode)
            {
                var snap = AdaptiveDifficultyTracker.GetSnapshot(bot);
                _sbBadge.Append(" · ADP ");
                AppendF1(_sbBadge, snap.currentTier);
                if (snap.lastDelta > 0.01f) _sbBadge.Append('^');
                else if (snap.lastDelta < -0.01f) _sbBadge.Append('v');
            }

            txt.color = new Color(Mathf.Lerp(teamCol.r, 1f, 0.35f), Mathf.Lerp(teamCol.g, 1f, 0.35f), Mathf.Lerp(teamCol.b, 1f, 0.35f), 0.95f);
            txt.SetText(_sbBadge);
        }

        // ------------------------------------------------------------------ screen panel text
        private void RefreshPanelText(BotController bot, int mode)
        {
            var c = bot.Combatant;
            var s = bot.Soldier;
            var bb = bot.Blackboard;
            var intent = bot.Intent;
            var gun = s != null ? s.ActiveFirearm : null;
            float hp = s != null && s.Health != null ? Mathf.CeilToInt(s.Health.Current) : 100;
            float arm = s != null && s.Health != null ? Mathf.CeilToInt(s.Health.Armor) : 0;
            int mag = gun != null ? gun.AmmoInMagazine : 0;
            int res = gun != null ? gun.ReserveAmmo : 0;
            Color teamCol = c != null ? TeamUtil.TeamColor(c.Team) : Color.white;
            if (_accentStripe != null) _accentStripe.color = teamCol;

            string viewStr = SpectatorCamera.Instance != null ? ViewModeTag(SpectatorCamera.Instance.CurrentView) : "DEV";
            string archTag = bot.Archetype == BotArchetype.DumbRobotic ? "DUMB"
                           : bot.Archetype == BotArchetype.LlmEnhanced ? "LLM"
                           : bot.Archetype == BotArchetype.HumanFitted ? (bot.HumanSubtype == HumanBotSubtype.ProAggressive ? "PRO" : "FIT")
                           : "RES";
            string diffTag = CachedDiffTag(bot.ActiveDifficulty);
            bool isAdp = bot.IsAdaptiveMode;
            _sbHeader.Clear();
            _sbHeader.Append(mode == 1 ? "[F3: FOLLOW] " : "[F3: ALL] ");
            _sbHeader.Append(CachedBotName(bot, 22));
            _sbHeader.Append(" · ").Append(c != null && c.Team != TeamId.None ? TeamTag(c.Team) : "FFA");
            _sbHeader.Append(' ').Append(archTag).Append('/');
            if (isAdp)
            {
                var snap = AdaptiveDifficultyTracker.GetSnapshot(bot);
                int tIdx = Mathf.Clamp(Mathf.RoundToInt(snap.currentTier), 0, AdaptiveTierShort.Length - 1);
                _sbHeader.Append("ADP(");
                AppendF1(_sbHeader, snap.currentTier);
                _sbHeader.Append('·').Append(AdaptiveTierShort[tIdx]);
                if (snap.lastDelta > 0.01f) _sbHeader.Append('+');
                else if (snap.lastDelta < -0.01f) _sbHeader.Append('-');
                _sbHeader.Append(')');
            }
            else
            {
                _sbHeader.Append(diffTag);
            }
            _sbHeader.Append(" · ").Append(viewStr);
            _sbHeader.Append("  HP ").Append((int)hp).Append(" ARM ").Append((int)arm).Append(" AMMO ").Append(mag).Append('/').Append(res);
            if (_headerText != null) _headerText.SetText(_sbHeader);

            _sbLeft.Clear();
            _sbLeft.Append("<color=#FFD166><b>GOAL:</b> ").Append(GoalTag(intent.goal)).Append("</color>  —  ").Append(bot.CurrentReason).Append('\n');
            if (isAdp)
            {
                var snap = AdaptiveDifficultyTracker.GetSnapshot(bot);
                int filled = Mathf.Clamp(Mathf.RoundToInt(snap.currentTier / AdaptiveDifficultyTracker.MaxTier * 10f), 0, 10);
                int tIdx = Mathf.Clamp(Mathf.RoundToInt(snap.currentTier), 0, AdaptiveTierShort.Length - 1);
                _sbLeft.Append("<color=#6CE5FF><b>SPECTRUM:</b> [</color>");
                for (int gi = 0; gi < 10; gi++) _sbLeft.Append(gi < filled ? '#' : '-');
                _sbLeft.Append("<color=#6CE5FF>]</color> ");
                AppendF2(_sbLeft, snap.currentTier);
                _sbLeft.Append("/4 (").Append(AdaptiveTierShort[tIdx]).Append(") ");
                AppendSignedF2(_sbLeft, snap.lastDelta);
                _sbLeft.Append(" · ").AppendTruncated(snap.counterTag, 12).Append(" · ").AppendTruncated(snap.reason, 22).Append('\n');
            }
            if (bb.hasDirective)
            {
                _sbLeft.Append("<b>ORDER:</b> ").Append(OrderTag(bb.directive.order)).Append(" (");
                AppendF1(_sbLeft, bot.DirectiveTimeLeft);
                _sbLeft.Append("s)");
                if (!string.IsNullOrEmpty(bb.directive.rationale))
                    _sbLeft.Append(" · ").AppendTruncated(bb.directive.rationale, 36);
                _sbLeft.Append('\n');
            }
            var llm = FindLlmFor(bot);
            if (llm != null)
            {
                _sbLeft.Append("<color=#80E5FF><b>LLM:</b> ").Append(LlmModeTag(llm.Mode)).Append(" · ").AppendTruncated(llm.Model, 18)
                       .Append(" · poll ");
                AppendF1(_sbLeft, llm.NextCallTimeLeft);
                _sbLeft.Append("s</color>\n");
                if (bot.Mind is BotMind mind) AppendMind(_sbLeft, mind);
            }
            if (bot.ActiveMicroAction != BotMicroActionKind.None)
            {
                _sbLeft.Append("<b>MICRO:</b> ").Append(MicroTag(bot.ActiveMicroAction)).Append(" (");
                AppendF1(_sbLeft, bot.MicroStepTimeLeft);
                _sbLeft.Append("s)\n");
            }
            _sbLeft.Append("<b>INTENT:</b> ")
                .Append(intent.allowFire ? (bot.LastInputFire ? "<color=#FF5C5C>FIRE*</color>" : "FIRE") : "<color=#888>HOLD</color>")
                .Append("  ADS:").Append((intent.forceAds || bot.LastInputAim) ? "Y" : "n")
                .Append("  SPR:").Append(bot.LastInputSprint ? "Y" : (intent.allowSprint ? "ok" : "n"))
                .Append("  ST:").Append(s != null && s.IsProning ? "PRN" : (s != null && s.IsCrouching ? "CRC" : "STD"))
                .Append("  ").Append(PeekTag(intent.peekStyle)).Append('/').Append(BurstTag(intent.burstStyle)).Append('\n');

            _sbLeft.Append("<b>AIM:</b> err ");
            AppendF1(_sbLeft, bot.DebugAimErrorDeg);
            _sbLeft.Append("° -> ").Append(bot.DebugAimingAtHead ? "HEAD" : "CHEST")
                .Append(" · ").Append(bot.IsFlickActive ? (bot.IsFlickOvershoot ? "FLK(OVR)" : (bot.IsFlickPreFire ? "FLK(PRE)" : "FLICK")) : "TRACK")
                .Append(" · sprd ");
            AppendF1(_sbLeft, bot.CurrentAimSpreadError);
            _sbLeft.Append("°  heat ");
            AppendF2(_sbLeft, bot.SprayHeat);
            _sbLeft.Append('\n');

            _sbLeft.Append("<b>SENSES:</b> ");
            if (bb.hasNoise)
            {
                _sbLeft.Append("Noise ");
                AppendF1(_sbLeft, Vector3.Distance(bot.transform.position, bb.noisePosition));
                _sbLeft.Append("m (");
                AppendF1(_sbLeft, Time.time - bb.noiseTime);
                _sbLeft.Append("s)");
            }
            else _sbLeft.Append("Noise none");
            _sbLeft.Append(bb.underFire ? " · <color=#FF6B6B>UNDER FIRE</color>" : " · calm");
            if (bb.recentlyDamaged && bb.lastDamageDirection.sqrMagnitude > 0.01f)
            {
                _sbLeft.Append(" hit(");
                AppendF1(_sbLeft, -bb.lastDamageDirection.x);
                _sbLeft.Append(',');
                AppendF1(_sbLeft, -bb.lastDamageDirection.z);
                _sbLeft.Append(')');
            }
            _sbLeft.Append('\n');

            int aliveThreats = 0;
            for (int i = 0; i < _threatScratch.Count; i++)
            {
                var tr = _threatScratch[i];
                if (tr != null && tr.combatant != null && tr.combatant.IsAlive) aliveThreats++;
            }
            _sbLeft.Append("<b>THREATS (").Append(aliveThreats).Append("):</b>\n");
            int shownThreats = 0;
            for (int i = 0; i < _threatScratch.Count && shownThreats < 4; i++)
            {
                var tr = _threatScratch[i];
                if (tr == null || tr.combatant == null || !tr.combatant.IsAlive) continue;
                shownThreats++;
                bool eng = tr.visible && tr.combatant == bb.target && intent.allowFire;
                _sbLeft.Append(eng ? " <color=#FF5C5C>[ENG]</color> " : (tr.visible ? " <color=#4CE870>[VIS]</color> " : " <color=#FFB833>[MEM]</color> "));
                _sbLeft.Append(CachedCombatantName(tr.combatant, 14)).Append(' ');
                float dist = Vector3.Distance(bot.transform.position, tr.visible ? tr.combatant.Position : tr.lastKnownPosition);
                _sbLeft.Append((int)dist).Append("m  ");
                _sbLeft.Append(Mathf.RoundToInt(Mathf.Clamp01(tr.detection) * 100f)).Append("%  ");
                if (tr.visible) _sbLeft.Append("now");
                else { AppendF1(_sbLeft, Time.time - tr.LastInfoTime); _sbLeft.Append("s"); }
                if (tr.attackedMe) _sbLeft.Append(" HIT");
                _sbLeft.Append('\n');
            }
            if (shownThreats == 0) _sbLeft.Append(" <color=#889>none known</color>\n");
            if (_leftText != null) _leftText.SetText(_sbLeft);

            // Right column: Timers + Goal Timeline (last 8 transitions)
            _sbRight.Clear();
            _sbRight.Append("<b>TIMERS</b>\n");
            AppendTimerPair(_sbRight, "React", bot.ReactionTimeLeft, "Vision", bot.VisionTimeLeft);
            AppendTimerPair(_sbRight, "BurstP", bot.BurstPauseLeft, "Think", bot.ThinkTimeLeft);
            AppendTimerPair(_sbRight, "Reload", bot.ReloadTimeLeft, "Dir", bot.DirectiveTimeLeft);
            float seenAgo = bb.target != null ? Mathf.Min(99.9f, Mathf.Max(0f, bb.TimeSinceSeen)) : -1f;
            AppendTimerPair(_sbRight, "Seen", seenAgo, "Recoil", bot.RecoilReactLeft);
            AppendTimerPair(_sbRight, "Invest", bot.InvestigateTimeLeft, "Flank", bot.FlankTimeLeft);
            AppendTimerPair(_sbRight, "Retreat", bot.RetreatTimeLeft, "Repath", bot.RepathLeft);
            AppendTimerPair(_sbRight, "Flick", bot.NextFlickAllowedLeft, "Strafe", bot.StrafeSwitchLeft);

            _sbRight.Append("<b>GOAL TIMELINE (").Append(bot.GoalHistoryCount).Append("/8)</b>\n");
            for (int i = 0; i < bot.GoalHistoryCount && i < GoalTimelineMax; i++)
            {
                var h = bot.GetGoalHistory(i);
                _sbRight.Append(' ');
                AppendRelClock(_sbRight, h.time);
                _sbRight.Append("  ").Append(GoalTag(h.goal)).Append(" · ").AppendTruncated(h.reason, 22).Append('\n');
            }
            _sbRight.Append("<color=#889>Overlay: ").Append(_usedLines).Append(" lines · ");
            AppendF2(_sbRight, LastFrameCostMs);
            _sbRight.Append(" ms</color>");
            if (_rightText != null) _rightText.SetText(_sbRight);
            FitPanel();
        }

        private void RefreshNoBotPanel(int mode, int totalBots)
        {
            _sbHeader.Clear();
            _sbHeader.Append(mode == 1 ? "[F3: FOLLOWED]  " : "[F3: ALL BOTS]  ").Append("NO ACTIVE BOT TARGET");
            if (_headerText != null) _headerText.SetText(_sbHeader);
            _sbLeft.Clear();
            _sbLeft.Append("Spectator camera is in Free Cam or waiting for bot spawn.\nActive bots: ").Append(totalBots);
            if (_leftText != null) _leftText.SetText(_sbLeft);
            _sbRight.Clear();
            _sbRight.Append("Press F3 to cycle Off / Followed / All Bots.\nPress LMB/RMB or V to follow a soldier.");
            if (_rightText != null) _rightText.SetText(_sbRight);
            FitPanel();
        }

        /// <summary>Who an LLM bot is, the plan he plays by and where it came from.</summary>
        private static void AppendMind(StringBuilder sb, BotMind mind)
        {
            var core = mind.core;
            if (core == null) return;
            if (mind != _mindShown || core.Plan != _planShown)
            {
                _mindShown = mind;
                _planShown = core.Plan;
                _mindText = "<color=#80E5FF><b>WHO:</b> " + mind.key + ", " + mind.person.character + "\n<b>PLAN" + (core.Plan.fromModel ? " (LLM):</b> " : " (OWN):</b> ") +
                            core.Plan.Short(MindMatch.Map) + "</color>\n";
            }
            sb.Append(_mindText);
        }

        private static BotMind _mindShown;
        private static LlmPlan _planShown;
        private static string _mindText = "";

        private static LLMCommander FindLlmFor(BotController bot)
        {
            var list = LLMCommander.All;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].Controls(bot)) return list[i];
            return null;
        }

        // ------------------------------------------------------------------ UI & pool builders
        private void BuildPanel()
        {
            var cGo = new GameObject("AIBotDebugCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            cGo.transform.SetParent(transform, false);
            _canvas = cGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 18;
            var scaler = cGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;   // B224: 1920 x 1080 units always fit, also on an ultrawide screen
            _canvasGroup = cGo.AddComponent<CanvasGroup>();
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;

            var bcGo = new GameObject("BotBadgesCanvas", typeof(RectTransform), typeof(Canvas));
            bcGo.transform.SetParent(cGo.transform, false);
            var bcRt = (RectTransform)bcGo.transform;
            bcRt.anchorMin = Vector2.zero;
            bcRt.anchorMax = Vector2.one;
            bcRt.offsetMin = Vector2.zero;
            bcRt.offsetMax = Vector2.zero;
            _badgeCanvas = bcGo.GetComponent<Canvas>();
            _badgeCanvas.enabled = false;

            var pGo = new GameObject("ThinkingPanel", typeof(RectTransform), typeof(Image));
            pGo.transform.SetParent(cGo.transform, false);
            _panelRt = (RectTransform)pGo.transform;
            _panelRt.anchorMin = _panelRt.anchorMax = new Vector2(0f, 1f);
            _panelRt.pivot = new Vector2(0f, 1f);
            _panelRt.anchoredPosition = new Vector2(22f, -200f);
            _panelRt.sizeDelta = new Vector2(612f, 322f);
            _panelRt.localScale = Vector3.one * TextScale;
            var bg = pGo.GetComponent<Image>();
            bg.color = new Color(0.02f, 0.028f, 0.04f, 0.95f);
            bg.raycastTarget = false;

            var sGo = new GameObject("TeamStripe", typeof(RectTransform), typeof(Image));
            sGo.transform.SetParent(_panelRt, false);
            var sRt = (RectTransform)sGo.transform;
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(0f, 1f);
            sRt.pivot = new Vector2(0f, 0.5f);
            sRt.anchoredPosition = Vector2.zero;
            sRt.sizeDelta = new Vector2(4f, 0f);
            _accentStripe = sGo.GetComponent<Image>();
            _accentStripe.raycastTarget = false;

            _headerText = MakeTmp("Header", _panelRt, new Vector2(14f, -8f), new Vector2(588f, 24f), 13.2f, false);
            _headerText.enableAutoSizing = true;
            _headerText.fontSizeMin = 12.4f;
            _headerText.fontSizeMax = 13.2f;
            _headerText.textWrappingMode = TextWrappingModes.NoWrap;
            _leftText = MakeTmp("Thinking", _panelRt, new Vector2(14f, -36f), new Vector2(316f, 278f), 12.6f, false);
            _rightText = MakeTmp("TimersAndTimeline", _panelRt, new Vector2(336f, -36f), new Vector2(266f, 278f), 12.4f, false);

            BuildInputsPanel(cGo.transform);
            BuildWirePanel(cGo.transform);
            BuildMouseWidget(cGo.transform);
        }

        private void BuildInputsPanel(Transform canvasParent)
        {
            var go = new GameObject("InputsPanel", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvasParent, false);
            _inputsPanelGo = go;
            _inputsPanelRt = (RectTransform)go.transform;
            _inputsPanelRt.anchorMin = _inputsPanelRt.anchorMax = new Vector2(0.5f, 0f);
            _inputsPanelRt.pivot = new Vector2(0.5f, 0f);
            _inputsPanelRt.anchoredPosition = new Vector2(0f, 48f);
            _inputsPanelRt.sizeDelta = new Vector2(720f, 66f);
            _inputsPanelRt.localScale = Vector3.one * TextScale;
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.02f, 0.028f, 0.04f, 0.95f);
            bg.raycastTarget = false;

            _inputsReadoutText = MakeTmp("InputsReadout", _inputsPanelRt, new Vector2(14f, -6f), new Vector2(692f, 20f), 12.6f, false);
            _inputsReadoutText.enableAutoSizing = true;
            _inputsReadoutText.fontSizeMin = 12.4f;
            _inputsReadoutText.fontSizeMax = 12.6f;

            float x = 14f; // same left margin as the readout line
            float rowRight = x;
            for (int i = 0; i < KeycapCount; i++)
            {
                float w = KeycapWidths[i];
                var kGo = new GameObject("Key_" + KeycapLabels[i], typeof(RectTransform), typeof(Image));
                kGo.transform.SetParent(_inputsPanelRt, false);
                var kRt = (RectTransform)kGo.transform;
                kRt.anchorMin = kRt.anchorMax = new Vector2(0f, 1f);
                kRt.pivot = new Vector2(0f, 1f);
                kRt.anchoredPosition = new Vector2(x, -30f);
                kRt.sizeDelta = new Vector2(w, 28f);
                var kBg = kGo.GetComponent<Image>();
                kBg.color = KeyBgIdle;
                kBg.raycastTarget = false;
                _keyBg[i] = kBg;

                var lGo = new GameObject("Txt", typeof(RectTransform), typeof(TextMeshProUGUI));
                lGo.transform.SetParent(kRt, false);
                var lRt = (RectTransform)lGo.transform;
                lRt.anchorMin = Vector2.zero;
                lRt.anchorMax = Vector2.one;
                lRt.offsetMin = new Vector2(2f, 1f);
                lRt.offsetMax = new Vector2(-2f, -1f);
                var lTxt = lGo.GetComponent<TextMeshProUGUI>();
                if (_theme != null && _theme.bodyFont != null) lTxt.font = _theme.bodyFont;
                lTxt.fontSize = 12.4f;
                lTxt.fontStyle = FontStyles.Bold;
                lTxt.alignment = TextAlignmentOptions.Center;
                lTxt.richText = false;
                lTxt.textWrappingMode = TextWrappingModes.NoWrap;
                lTxt.raycastTarget = false;
                lTxt.color = KeyTxtIdle;
                lTxt.text = KeycapLabels[i];
                _keyTxt[i] = lTxt;

                rowRight = x + w;
                if (i == 12) _inputsWidthNoMouseKeys = rowRight + 14f; // G, the last key left when RMB / LMB hide
                x += w + 5f;
                if (i == 3 || i == 5 || i == 10 || i == 12) x += 6f;
            }
            // The panel ends 14 px after the last keycap that shows (it was a fixed 720 px, which left a dead strip on the right), and
            // the key strip plus the mouse widget stay centred as one group.
            _inputsWidthAllKeys = rowRight + 14f;
            LayoutInputsRow(showMouseWidget);
            _appliedKeyMask = 0;
        }

        /// <summary>
        /// 12-17 (user: "the kb strip still has whitespaces.... on right"): while the mouse widget shows LMB / RMB, the strip hides
        /// its own RMB / LMB keys, so the panel must end after G; the panel was still sized for all 15 keys, which left
        /// about 108 px of empty panel on the right. Called at build and whenever the mouse widget shows or hides.
        /// </summary>
        private void LayoutInputsRow(bool mouseShown)
        {
            _inputsMouseLayout = mouseShown;
            if (_inputsPanelRt == null) return;
            _inputsPanelWidth = mouseShown ? _inputsWidthNoMouseKeys : _inputsWidthAllKeys;
            _inputsPanelRt.sizeDelta = new Vector2(_inputsPanelWidth, 66f);
            _inputsPanelRt.anchoredPosition = new Vector2(mouseShown ? -(MouseWidgetGap + MouseWidgetWidth) * 0.5f * TextScale : 0f, _rowY = RowY);
            if (_inputsReadoutText != null) _inputsReadoutText.rectTransform.sizeDelta = new Vector2(_inputsPanelWidth - 28f, 20f);
            // right of the key strip: strip centre is at -(gap + width) / 2, so its right edge is at (strip - gap - width) / 2
            if (_mouseRt != null)
                _mouseRt.anchoredPosition = new Vector2(((_inputsPanelWidth - MouseWidgetGap - MouseWidgetWidth) * 0.5f + MouseWidgetGap) * TextScale, _rowY);
        }

        private float _rowY;
        /// <summary>Above the line of keys, or above the higher bar of the replay viewer.</summary>
        private static float RowY => LR2.Game.ReplayViewerHUD.Shown ? 98f : 48f;

        // ------------------------------------------------------------------ mouse widget
        private Image MakeMouseImage(string objName, RectTransform parent, Vector2 pos, Vector2 size, Color col)
        {
            var go = new GameObject(objName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = col;
            img.raycastTarget = false;
            return img;
        }

        private void BuildMouseWidget(Transform canvasParent)
        {
            var go = new GameObject("MouseWidget", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvasParent, false);
            _mouseGo = go;
            var rt = (RectTransform)go.transform;
            _mouseRt = rt;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.sizeDelta = new Vector2(MouseWidgetWidth, 66f);
            rt.localScale = Vector3.one * TextScale;
            LayoutInputsRow(_inputsMouseLayout); // places the widget right of the strip
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.02f, 0.028f, 0.04f, 0.95f);
            bg.raycastTarget = false;

            // look-delta pad (centre = still hands)
            var pad = MakeMouseImage("Pad", rt, new Vector2(33f, 33f), new Vector2(54f, 54f), new Color(0.10f, 0.13f, 0.18f, 0.92f));
            var padRt = (RectTransform)pad.transform;
            MakeMouseImage("CrossH", padRt, new Vector2(27f, 27f), new Vector2(50f, 1f), new Color(0.35f, 0.42f, 0.52f, 0.7f));
            MakeMouseImage("CrossV", padRt, new Vector2(27f, 27f), new Vector2(1f, 50f), new Color(0.35f, 0.42f, 0.52f, 0.7f));
            for (int i = 0; i < MouseTrailMax; i++)
            {
                _mouseTrail[i] = MakeMouseImage("Trail" + i, padRt, new Vector2(27f, 27f), new Vector2(4f, 4f), new Color(1f, 0.88f, 0.51f, 0f));
                _mouseTrail[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            _mouseDot = MakeMouseImage("Dot", padRt, new Vector2(27f, 27f), new Vector2(7f, 7f), new Color(1f, 0.88f, 0.51f, 1f));
            _mouseDot.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            // buttons: LMB (fire) and RMB (ADS)
            _mouseLmb = MakeMouseImage("LMB", rt, new Vector2(94f, 51f), new Vector2(50f, 22f), KeyBgIdle);
            _mouseRmb = MakeMouseImage("RMB", rt, new Vector2(150f, 51f), new Vector2(50f, 22f), KeyBgIdle);
            _mouseLmbTxt = MakeMouseLabel(_mouseLmb.rectTransform, "LMB");
            _mouseRmbTxt = MakeMouseLabel(_mouseRmb.rectTransform, "RMB");
            _mouseReadout = MakeTmp("MouseReadout", rt, new Vector2(66f, -29f), new Vector2(122f, 36f), 12.4f, false);
            _mouseReadout.textWrappingMode = TextWrappingModes.Normal;
            go.SetActive(false);
        }

        private TMP_Text MakeMouseLabel(RectTransform parent, string text)
        {
            var lGo = new GameObject("Txt", typeof(RectTransform), typeof(TextMeshProUGUI));
            lGo.transform.SetParent(parent, false);
            var lRt = (RectTransform)lGo.transform;
            lRt.anchorMin = Vector2.zero;
            lRt.anchorMax = Vector2.one;
            lRt.offsetMin = lRt.offsetMax = Vector2.zero;
            var t = lGo.GetComponent<TextMeshProUGUI>();
            if (_theme != null && _theme.bodyFont != null) t.font = _theme.bodyFont;
            t.fontSize = 12.4f;
            t.fontStyle = FontStyles.Bold;
            t.alignment = TextAlignmentOptions.Center;
            t.richText = false;
            t.raycastTarget = false;
            t.color = KeyTxtIdle;
            t.text = text;
            return t;
        }

        /// <summary>Per-frame: lights LMB/RMB from the soldier's fire/ADS state, moves the dot by its raw look delta (deg/s).</summary>
        private void UpdateMouseWidget(SoldierController s, bool fire, bool aim)
        {
            if (_mouseGo == null) return;
            bool show = showMouseWidget && s != null;
            if (_mouseGo.activeSelf != show) _mouseGo.SetActive(show);
            // 12-11 (user: "lmb rmb is shown twice"): the strip's RMB / LMB keys hide while the mouse widget shows them
            for (int mk = 13; mk < KeycapCount; mk++)
                if (_keyBg[mk] != null && _keyBg[mk].gameObject.activeSelf == show) _keyBg[mk].gameObject.SetActive(!show);
            if (show != _inputsMouseLayout) LayoutInputsRow(show); // panel ends after the last key that shows
            if (!show)
            {
                MouseLmbLit = MouseRmbLit = false;
                _mouseRate = Vector2.zero;
                return;
            }
            if (s != _mouseSoldier) { _mouseSoldier = s; _mouseRate = Vector2.zero; }
            bool dead = s.IsDead;
            fire = fire && !dead;
            aim = aim && !dead;
            MouseLmbLit = fire;
            MouseRmbLit = aim;
            _mouseLmb.color = fire ? KeyBgCombatActive : KeyBgIdle;
            _mouseLmbTxt.color = fire ? KeyTxtActive : KeyTxtIdle;
            _mouseRmb.color = aim ? KeyBgCombatActive : KeyBgIdle;
            _mouseRmbTxt.color = aim ? KeyTxtActive : KeyTxtIdle;

            float dt = Time.deltaTime;
            Vector2 raw = dead || dt <= 1e-5f ? Vector2.zero : s.LastRawLookDelta / dt; // yaw, pitch deg/s (same data as telemetry raw_look_dx/dy)
            float a = mouseSmoothSeconds <= 1e-4f || dt <= 1e-5f ? 1f : 1f - Mathf.Exp(-dt / mouseSmoothSeconds);
            _mouseRate = Vector2.Lerp(_mouseRate, raw, a);

            float k = MousePadHalf / Mathf.Max(30f, mousePadMaxDegPerSec);
            Vector2 p = new Vector2(Mathf.Clamp(_mouseRate.x * k, -MousePadHalf, MousePadHalf), Mathf.Clamp(-_mouseRate.y * k, -MousePadHalf, MousePadHalf));
            Vector2 centre = new Vector2(27f, 27f);
            _mouseDot.rectTransform.anchoredPosition = centre + p;
            _mouseTrailPos[_mouseTrailHead] = p;
            _mouseTrailHead = (_mouseTrailHead + 1) % MouseTrailMax;
            int n = Mathf.Clamp(mouseTrailLength, 0, MouseTrailMax);
            for (int i = 0; i < MouseTrailMax; i++)
            {
                var img = _mouseTrail[i];
                if (img == null) continue;
                int age = i < n ? i + 1 : -1; // age 1 = previous frame
                if (age < 0) { if (img.color.a > 0f) { var c0 = img.color; c0.a = 0f; img.color = c0; } continue; }
                Vector2 tp = _mouseTrailPos[(_mouseTrailHead - 1 - age + MouseTrailMax * 2) % MouseTrailMax];
                img.rectTransform.anchoredPosition = centre + tp;
                var c = img.color;
                c.a = 0.55f * (1f - (float)age / (n + 1));
                img.color = c;
            }

            if (Time.unscaledTime >= _nextMouseText)
            {
                _nextMouseText = Time.unscaledTime + PanelRefreshInterval;
                _sbMouse.Clear();
                _sbMouse.Append("<color=#FFE082>YAW ");
                AppendSignedF1(_sbMouse, Mathf.Round(_mouseRate.x));
                _sbMouse.Append("</color>\n<color=#88B8D8>PIT ");
                AppendSignedF1(_sbMouse, Mathf.Round(-_mouseRate.y)); // up = positive on the readout
                _sbMouse.Append("</color> <color=#7C8794>deg/s</color>");
                _mouseReadout.SetText(_sbMouse);
            }
        }

        private void BuildWirePanel(Transform canvasParent)
        {
            var go = new GameObject("LlmWirePanel", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvasParent, false);
            _wirePanelGo = go;
            _wirePanelRt = (RectTransform)go.transform;
            _wirePanelRt.anchorMin = _wirePanelRt.anchorMax = new Vector2(1f, 1f);
            _wirePanelRt.pivot = new Vector2(1f, 1f);
            _wirePanelRt.anchoredPosition = new Vector2(-20f, -500f);
            _wirePanelRt.localScale = Vector3.one * TextScale;
            _wirePanelRt.sizeDelta = new Vector2(WireWidth, 344f);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.02f, 0.028f, 0.04f, 0.95f);
            bg.raycastTarget = false;

            var sGo = new GameObject("WireStripe", typeof(RectTransform), typeof(Image));
            sGo.transform.SetParent(_wirePanelRt, false);
            var sRt = (RectTransform)sGo.transform;
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(0f, 1f);
            sRt.pivot = new Vector2(0f, 0.5f);
            sRt.anchoredPosition = Vector2.zero;
            sRt.sizeDelta = new Vector2(4f, 0f);
            _wireStripe = sGo.GetComponent<Image>();
            _wireStripe.raycastTarget = false;

            _wireHeaderText = MakeTmp("WireHeader", _wirePanelRt, new Vector2(12f, -7f), new Vector2(WireWidth - 22f, 22f), 12.6f, false);
            _wireHeaderText.enableAutoSizing = true;
            _wireHeaderText.fontSizeMin = 12.4f;
            _wireHeaderText.fontSizeMax = 12.6f;

            _wireBodyText = MakeTmp("WireBody", _wirePanelRt, new Vector2(12f, -32f), new Vector2(WireWidth - 22f, 304f), 12.4f, false);
            _wireBodyText.textWrappingMode = TextWrappingModes.Normal;
        }

        private void UpdateInputKeycaps(BotController bot, bool refreshText)
        {
            if (bot == null) { ClearInputKeycaps(); return; }
            var s = bot.Soldier;
            Vector2 move = s != null ? s.LastMoveInput : Vector2.zero;
            float lean = s != null ? s.LastLeanInput : 0f;
            Vector2 look = s != null ? s.LastRawLookDelta : Vector2.zero;
            bool inAir = s != null && s.Movement != null && s.Movement.State == SoldierMoveState.InAir;
            bool sliding = s != null && s.Movement != null && s.Movement.State == SoldierMoveState.Sliding;

            int mask = 0;
            if (move.y > 0.25f) mask |= 1 << 0;
            if (move.x < -0.25f) mask |= 1 << 1;
            if (move.y < -0.25f) mask |= 1 << 2;
            if (move.x > 0.25f) mask |= 1 << 3;
            if (lean < -0.15f) mask |= 1 << 4;
            if (lean > 0.15f) mask |= 1 << 5;
            if (bot.LastInputSprint || (s != null && s.IsSprinting)) mask |= 1 << 6;
            if (s != null && s.IsCrouching) mask |= 1 << 7;
            if (s != null && s.IsProning) mask |= 1 << 8;
            if (inAir) mask |= 1 << 9;
            if (sliding) mask |= 1 << 10;
            if (s != null && s.IsReloading) mask |= 1 << 11;
            if (s != null && s.IsThrowingGrenade) mask |= 1 << 12;
            if (bot.LastInputAim || (s != null && s.IsAiming)) mask |= 1 << 13;
            if (bot.LastInputFire || (s != null && s.LastFireInput)) mask |= 1 << 14;

            bool maskChanged = mask != _appliedKeyMask;
            ApplyKeyMaskVisuals(mask);
            if (!refreshText && !maskChanged)
                return;

            _sbInputs.Clear();
            _sbInputs.Append("<b>INPUTS:</b> ");
            if (mask == 0) _sbInputs.Append("<color=#7C8794>none</color>");
            else
            {
                bool any = false;
                for (int i = 0; i < KeycapCount; i++)
                {
                    if ((mask & (1 << i)) == 0) continue;
                    if (any) _sbInputs.Append('+');
                    any = true;
                    _sbInputs.Append(i >= 12 ? "<color=#FF7878>" : "<color=#FFB366>").Append(KeycapLabels[i]).Append("</color>");
                }
            }
            _sbInputs.Append("  ·  ");
            if (look.sqrMagnitude < 0.0001f)
                _sbInputs.Append("<color=#88B8D8>STILL HANDS</color>");
            else
            {
                _sbInputs.Append("<color=#FFE082>LOOK dY:");
                AppendSignedF1(_sbInputs, look.x);
                _sbInputs.Append(" dP:");
                AppendSignedF1(_sbInputs, look.y);
                _sbInputs.Append("</color>");
            }
            _sbInputs.Append("  ·  ").Append(GoalTag(bot.Intent.goal));
            if (bot.ActiveMicroAction != BotMicroActionKind.None)
                _sbInputs.Append(" [").Append(MicroTag(bot.ActiveMicroAction)).Append(']');
            if (_inputsReadoutText != null) _inputsReadoutText.SetText(_sbInputs);
        }

        private void ClearInputKeycaps()
        {
            ActiveKeycapMask = 0;
            ApplyKeyMaskVisuals(0);
        }

        private void ApplyKeyMaskVisuals(int mask)
        {
            ActiveKeycapMask = mask;
            if (_appliedKeyMask == mask) return;
            int changed = _appliedKeyMask < 0 ? ~0 : (_appliedKeyMask ^ mask);
            _appliedKeyMask = mask;
            for (int i = 0; i < KeycapCount; i++)
            {
                if (((changed >> i) & 1) == 0) continue;
                bool on = ((mask >> i) & 1) != 0;
                if (_keyBg[i] != null)
                    _keyBg[i].color = on ? (i >= 12 ? KeyBgCombatActive : KeyBgMoveActive) : KeyBgIdle;
                if (_keyTxt[i] != null)
                    _keyTxt[i].color = on ? KeyTxtActive : KeyTxtIdle;
            }
        }

        private void RefreshWirePanel(BotController followed)
        {
            if (_wirePanelRt == null) return;
            LLMCommander llm = FindLlmFor(followed);
            if (llm == null)
            {
                if (_wireCompactState != 1)
                {
                    _wireCompactState = 1;
                    _wirePanelRt.sizeDelta = new Vector2(WireWidth, 98f);
                }
                if (_wireStripe != null) _wireStripe.color = new Color(0.35f, 0.65f, 0.95f, 0.95f);
                _sbWire.Clear();
                _sbWire.Append("NON-LLM RULE AI · LlmMode = Off (0 ms Local)");
                if (_wireHeaderText != null) _wireHeaderText.SetText(_sbWire);

                _sbWire.Clear();
                _sbWire.Append("No cloud calls — pure 4 Hz C# rules + 60 Hz motor.\n");
                _sbWire.Append("Active: <b>").Append(GoalTag(followed.Intent.goal)).Append("</b> — ");
                AppendSanitizedJson(_sbWire, followed.CurrentReason, 44);
                _sbWire.Append('\n');
                if (LLMCommander.All.Count > 0)
                    _sbWire.Append("<color=#80E5FF>Tip: Spectate an LLM bot to inspect live Groq JSON wire.</color>");
                else
                    _sbWire.Append("<color=#9AA6B2>Diff vs LLM: no squad-sight flank, no prompt crouch/frag chunks.</color>");
                if (_wireBodyText != null) _wireBodyText.SetText(_sbWire);
                return;
            }

            if (_wireCompactState != 0)
            {
                _wireCompactState = 0;
                _wirePanelRt.sizeDelta = new Vector2(WireWidth, 344f);
            }
            if (_wireStripe != null)
                _wireStripe.color = llm.RequestInFlight ? new Color(1f, 0.72f, 0.22f, 1f)
                                  : (llm.LastCallOk ? new Color(0.50f, 0.90f, 1f, 1f) : new Color(0.95f, 0.36f, 0.36f, 1f));

            _sbWire.Clear();
            _sbWire.Append("LLM WIRE · ").Append(LlmModeTag(llm.Mode)).Append(" · ").AppendTruncated(llm.Model, 20);
            if (llm.RequestInFlight)
            {
                _sbWire.Append(" · <color=#FFD166>IN-FLIGHT ");
                AppendF1(_sbWire, Mathf.Max(0f, Time.time - llm.RequestStartedAt));
                _sbWire.Append("s</color>");
            }
            if (_wireHeaderText != null) _wireHeaderText.SetText(_sbWire);

            _sbWire.Clear();
            _sbWire.Append("<b>POLL:</b> ");
            AppendF1(_sbWire, llm.NextCallTimeLeft);
            _sbWire.Append("s  ·  Calls ").Append(llm.Decisions - llm.Failures).Append('/').Append(llm.Decisions)
                   .Append(" OK (429: ").Append(llm.RateLimitCount).Append(" · IRQ: ").Append(llm.InterruptsTriggered).Append(")\n");
            if (llm.Asker != null) _sbWire.Append("<color=#9AA6B2>").Append(llm.Asker.StateLine(false)).Append("</color>\n");

            if (!GroqClient.HasKey)
            {
                _sbWire.Append("<color=#FF7878>No Groq API key found — bots running local Rule AI fallback.</color>\n");
                if (_wireBodyText != null) _wireBodyText.SetText(_sbWire);
                return;
            }

            if (llm.LastSentTime < 0f)
            {
                _sbWire.Append("<color=#889>Waiting for first Groq request (starts in ");
                AppendF1(_sbWire, llm.NextCallTimeLeft);
                _sbWire.Append("s)...</color>\n");
                if (_wireBodyText != null) _wireBodyText.SetText(_sbWire);
                return;
            }

            _sbWire.Append("<b><color=#7CD4FF>↑ SENT @ ");
            AppendRelClock(_sbWire, llm.LastSentTime);
            _sbWire.Append("</color></b> (").Append(llm.LastTriggerReason).Append(")\n");
            AppendSentPreview(_sbWire, llm.LastSentJson);
            _sbWire.Append('\n');

            if (llm.RequestInFlight && llm.LastReceivedTime < llm.LastSentTime)
            {
                _sbWire.Append("<b><color=#FFD166>↓ WAIT RECV...</color></b> (elapsed ");
                AppendF1(_sbWire, Mathf.Max(0f, Time.time - llm.RequestStartedAt));
                _sbWire.Append("s)\n");
            }
            else if (llm.LastReceivedTime >= 0f)
            {
                _sbWire.Append(llm.LastCallOk ? "<b><color=#C996FF>↓ RECV @ " : "<b><color=#FF7878>↓ ERR @ ");
                AppendRelClock(_sbWire, llm.LastReceivedTime);
                _sbWire.Append("</color></b> (HTTP ").Append(llm.LastStatusCode).Append(" · ");
                AppendF2(_sbWire, llm.LastRttSeconds);
                _sbWire.Append("s · +").Append(llm.LastIssuedCount).Append('/').Append(llm.LastRejectedCount).Append(" rej)\n");
                AppendSanitizedJson(_sbWire, llm.LastReplyJson, 180);
                _sbWire.Append('\n');
            }

            if (llm.ExchangeHistoryCount > 0)
            {
                _sbWire.Append("<b>RECENT (").Append(llm.ExchangeHistoryCount).Append("/").Append(LLMCommander.ExchangeHistoryCapacity).Append("):</b>\n");
                int maxRows = Mathf.Min(3, llm.ExchangeHistoryCount);
                for (int i = 0; i < maxRows; i++)
                {
                    var ex = llm.GetExchangeHistory(i);
                    _sbWire.Append(' ');
                    AppendRelClock(_sbWire, ex.sentAt);
                    _sbWire.Append(ex.ok ? " <color=#4CE870>OK</color> " : " <color=#FF7878>ERR</color>");
                    _sbWire.Append(ex.statusCode).Append(' ');
                    AppendF2(_sbWire, ex.rttSeconds);
                    _sbWire.Append("s ");
                    if (ex.ok)
                    {
                        _sbWire.Append("iss:").Append(ex.issued).Append(" · ");
                        AppendSanitizedJson(_sbWire, string.IsNullOrEmpty(ex.plan) ? ex.replyJson : ex.plan, 28);
                    }
                    else
                        AppendSanitizedJson(_sbWire, ex.error, 34);
                    if (i < maxRows - 1) _sbWire.Append('\n');
                }
            }
            if (_wireBodyText != null) _wireBodyText.SetText(_sbWire);
        }

        private TMP_Text MakeTmp(string objName, Transform parent, Vector2 topLeftPos, Vector2 size, float fontSize, bool heading)
        {
            var go = new GameObject(objName, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = topLeftPos;
            rt.sizeDelta = size;
            var t = go.GetComponent<TextMeshProUGUI>();
            if (_theme != null) t.font = heading && _theme.headingFont != null ? _theme.headingFont : _theme.bodyFont;
            t.fontSize = fontSize;
            t.color = new Color(0.92f, 0.94f, 0.96f, 0.96f);
            t.alignment = TextAlignmentOptions.TopLeft;
            t.richText = true;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Truncate;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>The panel ends below its text; at its full height it stood on the chat.</summary>
        private void FitPanel()
        {
            if (_panelRt == null || _leftText == null || _rightText == null) return;
            float h = Mathf.Clamp(Mathf.Ceil(Mathf.Max(_leftText.preferredHeight, _rightText.preferredHeight)) + 48f, 120f, 322f);
            if (Mathf.Abs(_panelRt.sizeDelta.y - h) > 1f) _panelRt.sizeDelta = new Vector2(_panelRt.sizeDelta.x, h);
        }

        private void ApplyDockPosition()
        {
            bool bottom = LR2Settings.MinimapBottom;
            if (_panelRt == null || bottom == _lastMinimapBottom) return;
            _lastMinimapBottom = bottom;
            _panelRt.anchoredPosition = bottom ? new Vector2(22f, -200f) : new Vector2(352f, -200f);
            _panelRt.sizeDelta = bottom ? new Vector2(612f, 322f) : new Vector2(536f, 322f);
        }

        private void BuildMaterialsAndCone()
        {
            Shader shader = null;
            var fx = LR2FxLibrary.Instance;
            if (fx != null && fx.embers != null) shader = fx.embers.shader;
            else if (fx != null && fx.fire != null) shader = fx.fire.shader;
            if (shader == null) shader = Shader.Find("LR2/ParticleUnlit") ?? Shader.Find("HDRP/Unlit") ?? Shader.Find("Sprites/Default");

            _lineMaterial = MakeOverlayMat(shader, 1.15f, UnityEngine.Rendering.CompareFunction.LessEqual);
            _lineThroughWallMaterial = MakeOverlayMat(shader, 1.15f, UnityEngine.Rendering.CompareFunction.Always);
            _coneMaterial = MakeOverlayMat(shader, 0.85f, UnityEngine.Rendering.CompareFunction.LessEqual);

            _coneMesh = new Mesh { name = "AIBotViewConeMesh" };
            _coneMesh.MarkDynamic();
            _coneColors[0] = new Color32(255, 225, 110, 56);
            for (int i = 0; i <= ConeSegments; i++)
                _coneColors[i + 1] = new Color32(255, 225, 110, 12);
            for (int i = 0; i < ConeSegments; i++)
            {
                _coneTris[i * 3 + 0] = 0;
                _coneTris[i * 3 + 1] = i + 1;
                _coneTris[i * 3 + 2] = i + 2;
            }
            _coneMesh.vertices = _coneVerts;
            _coneMesh.colors32 = _coneColors;
            _coneMesh.triangles = _coneTris;

            _coneObject = new GameObject("ViewConeFill", typeof(MeshFilter), typeof(MeshRenderer));
            _coneObject.transform.SetParent(transform, false);
            _coneObject.GetComponent<MeshFilter>().sharedMesh = _coneMesh;
            _coneRenderer = _coneObject.GetComponent<MeshRenderer>();
            _coneRenderer.sharedMaterial = _coneMaterial;
            _coneRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _coneRenderer.receiveShadows = false;
            _coneObject.SetActive(false);

            // Prewarm line/badge pools in Awake so Mode 2 switches never spike LateUpdate frame budget.
            for (int i = 0; i < 48; i++) AcquireLine();
            for (int i = 0; i < 8; i++) AcquireBadge();
            _usedLines = 0;
            _usedBadges = 0;
        }

        private static Material MakeOverlayMat(Shader s, float intensity, UnityEngine.Rendering.CompareFunction zTest)
        {
            var m = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", Texture2D.whiteTexture);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (m.HasProperty("_Intensity")) m.SetFloat("_Intensity", intensity);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZTest")) m.SetFloat("_ZTest", (float)zTest);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            if (m.HasProperty("_SoftFade")) m.SetFloat("_SoftFade", 0f);
            if (m.HasProperty("_LuminanceToAlpha")) m.SetFloat("_LuminanceToAlpha", 0f);
            if (m.HasProperty("_PremultiplyAlpha")) m.SetFloat("_PremultiplyAlpha", 0f);
            m.renderQueue = 3100;
            return m;
        }

        private LineRenderer AcquireLine(bool throughWall = false)
        {
            Material mat = throughWall ? _lineThroughWallMaterial : _lineMaterial;
            if (_usedLines < _linePool.Count)
            {
                var lr = _linePool[_usedLines++];
                if (lr.sharedMaterial != mat) lr.sharedMaterial = mat;
                if (!lr.gameObject.activeSelf) lr.gameObject.SetActive(true);
                return lr;
            }
            var go = new GameObject("HudLine_" + _linePool.Count, typeof(LineRenderer));
            go.transform.SetParent(transform, false);
            var n = go.GetComponent<LineRenderer>();
            n.useWorldSpace = true;
            n.sharedMaterial = mat;
            n.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            n.receiveShadows = false;
            n.numCapVertices = 0;
            n.numCornerVertices = 0;
            _linePool.Add(n);
            _usedLines++;
            return n;
        }

        private BadgeSlot AcquireBadge()
        {
            if (_usedBadges < _badgePool.Count)
            {
                var b = _badgePool[_usedBadges++];
                if (b.root != null && !b.root.activeSelf) b.root.SetActive(true);
                return b;
            }
            var parent = _badgeCanvas != null ? _badgeCanvas.transform : _canvas.transform;
            var go = new GameObject("BotBadge_" + _badgePool.Count, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(204f, 36f);
            rt.localScale = Vector3.one * TextScale;
            rt.pivot = new Vector2(0.5f, 0f);
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.02f, 0.028f, 0.04f, 0.95f);
            bg.raycastTarget = false;

            var tGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            tGo.transform.SetParent(rt, false);
            var trt = (RectTransform)tGo.transform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f, 2f);
            trt.offsetMax = new Vector2(-6f, -2f);
            var txt = tGo.GetComponent<TextMeshProUGUI>();
            if (_theme != null && _theme.bodyFont != null) txt.font = _theme.bodyFont;
            txt.fontSize = 12.4f;
            txt.fontStyle = FontStyles.Bold;
            txt.alignment = TextAlignmentOptions.Center;
            txt.richText = false;
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            txt.overflowMode = TextOverflowModes.Truncate;
            txt.raycastTarget = false;

            var slot = new BadgeSlot { root = go, rt = rt, txt = txt };
            _badgePool.Add(slot);
            _usedBadges++;
            return slot;
        }

        private void DrawSegment(Vector3 a, Vector3 b, Color col, float width, bool throughWall = false)
        {
            var lr = AcquireLine(throughWall);
            lr.loop = false;
            lr.positionCount = 2;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = col;
            lr.endColor = col;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
        }

        private void DrawPolyline(Vector3[] pts, int count, Color col, float width)
        {
            if (count < 2) return;
            var lr = AcquireLine(throughWall: false);
            lr.loop = false;
            lr.positionCount = count;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = col;
            lr.endColor = col;
            lr.SetPositions(pts);
        }

        private void DrawGroundRing(Vector3 center, float radius, Color col, float width)
        {
            const int segs = 16;
            for (int i = 0; i <= segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                _ringVerts[i] = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            }
            DrawPolyline(_ringVerts, segs + 1, col, width);
        }

        private void DrawDiamond(Vector3 c, float r, Color col, float width, bool throughWall = false)
        {
            DrawSegment(c + Vector3.left * r, c + Vector3.up * r, col, width, throughWall);
            DrawSegment(c + Vector3.up * r, c + Vector3.right * r, col, width, throughWall);
            DrawSegment(c + Vector3.right * r, c + Vector3.down * r, col, width, throughWall);
            DrawSegment(c + Vector3.down * r, c + Vector3.left * r, col, width, throughWall);
        }

        private void DrawCross3D(Vector3 c, float r, Color col, float width, bool throughWall = false)
        {
            DrawSegment(c - Vector3.right * r, c + Vector3.right * r, col, width, throughWall);
            DrawSegment(c - Vector3.up * r, c + Vector3.up * r, col, width, throughWall);
            DrawSegment(c - Vector3.forward * r, c + Vector3.forward * r, col, width, throughWall);
        }

        // ------------------------------------------------------------------ zero-alloc formatting & cached string helpers
        private string CachedBotName(BotController bot, int maxLen)
        {
            if (bot == null) return "-";
            if (bot.Combatant != null) return CachedCombatantName(bot.Combatant, maxLen);
            EntityId id = bot.GetEntityId();
            var cache = maxLen <= 14 ? _name14Cache : (maxLen <= 18 ? _name18Cache : _name22Cache);
            if (!cache.TryGetValue(id, out string s))
            {
                s = TruncateString(bot.name, maxLen);
                cache[id] = s;
            }
            return s;
        }

        private string CachedCombatantName(Combatant c, int maxLen)
        {
            if (c == null) return "-";
            EntityId id = c.GetEntityId();
            var cache = maxLen <= 14 ? _name14Cache : (maxLen <= 18 ? _name18Cache : _name22Cache);
            if (!cache.TryGetValue(id, out string s))
            {
                s = TruncateString(c.DisplayName, maxLen);
                cache[id] = s;
            }
            return s;
        }

        private string CachedDiffTag(BotDifficulty diff)
        {
            if (diff == null) return "REG";
            EntityId id = diff.GetEntityId();
            if (!_diffTagCache.TryGetValue(id, out string tag))
            {
                string full = string.IsNullOrEmpty(diff.displayName) ? "REG" : diff.displayName;
                tag = (full.Length > 3 ? full.Substring(0, 3) : full).ToUpperInvariant();
                _diffTagCache[id] = tag;
            }
            return tag;
        }

        private static string TruncateString(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "-";
            return s.Length > maxLen ? s.Substring(0, maxLen) + "\u2026" : s;
        }

        private static string ViewModeTag(SpectatorCamera.ViewMode m) => m switch
        {
            SpectatorCamera.ViewMode.Chase => "CHASE",
            SpectatorCamera.ViewMode.Eye => "EYE",
            SpectatorCamera.ViewMode.Free => "FREE",
            _ => "DEV",
        };

        private static string TeamTag(TeamId t) => t switch
        {
            TeamId.None => "FFA",
            TeamId.Alpha => "ALPHA",
            TeamId.Bravo => "BRAVO",
            TeamId.Hostile => "HOSTILE",
            TeamId.Charlie => "CHARLIE",
            TeamId.Delta => "DELTA",
            _ => "TEAM",
        };

        private static string GoalTag(BotGoal g) => g switch
        {
            BotGoal.Idle => "Idle",
            BotGoal.Patrol => "Patrol",
            BotGoal.Investigate => "Investigate",
            BotGoal.Hunt => "Hunt",
            BotGoal.Engage => "Engage",
            BotGoal.TakeCover => "TakeCover",
            BotGoal.Retreat => "Retreat",
            BotGoal.Flank => "Flank",
            BotGoal.FollowLeader => "FollowLeader",
            BotGoal.HoldPosition => "HoldPosition",
            BotGoal.MoveTo => "MoveTo",
            BotGoal.Resupply => "Resupply",
            _ => "Idle",
        };

        private static string OrderTag(BotOrder o) => o switch
        {
            BotOrder.None => "None",
            BotOrder.FreeRoam => "FreeRoam",
            BotOrder.HoldPosition => "HoldPosition",
            BotOrder.MoveTo => "MoveTo",
            BotOrder.Attack => "Attack",
            BotOrder.FollowLeader => "FollowLeader",
            BotOrder.Flank => "Flank",
            BotOrder.Retreat => "Retreat",
            _ => "None",
        };

        private static string LlmModeTag(LlmIntegrationMode m) => m switch
        {
            LlmIntegrationMode.Off => "Off",
            LlmIntegrationMode.Commander => "Commander",
            LlmIntegrationMode.TacticalMicro => "TacticalMicro",
            LlmIntegrationMode.AvatarPilot => "AvatarPilot",
            LlmIntegrationMode.Person => "Person",
            _ => "Off",
        };

        private static string MicroTag(BotMicroActionKind k) => k switch
        {
            BotMicroActionKind.None => "None",
            BotMicroActionKind.SprintTo => "SprintTo",
            BotMicroActionKind.StrafeFire => "StrafeFire",
            BotMicroActionKind.CrouchPeek => "CrouchPeek",
            BotMicroActionKind.HoldAngle => "HoldAngle",
            BotMicroActionKind.ThrowFrag => "ThrowFrag",
            BotMicroActionKind.FallBackReload => "FallBackReload",
            BotMicroActionKind.ProneAmbush => "ProneAmbush",
            _ => "None",
        };

        private static string PeekTag(BotPeekStyle p) => p switch
        {
            BotPeekStyle.Auto => "Auto",
            BotPeekStyle.HoldAngle => "HoldAngle",
            BotPeekStyle.Jiggle => "Jiggle",
            BotPeekStyle.WideSwing => "WideSwing",
            _ => "Auto",
        };

        private static string BurstTag(BotBurstStyle b) => b switch
        {
            BotBurstStyle.Auto => "Auto",
            BotBurstStyle.Tap => "Tap",
            BotBurstStyle.Burst => "Burst",
            BotBurstStyle.FullAuto => "FullAuto",
            _ => "Auto",
        };
        private static void AppendTimerPair(StringBuilder sb, string labelA, float secA, string labelB, float secB)
        {
            sb.Append(labelA).Append(": ");
            AppendSec(sb, secA);
            sb.Append("<pos=136>").Append(labelB).Append(": ");
            AppendSec(sb, secB);
            sb.Append('\n');
        }

        private static void AppendSec(StringBuilder sb, float sec)
        {
            if (sec < -0.5f) { sb.Append('-'); return; }
            if (sec <= 0.01f) { sb.Append("<color=#7C8794>0.0s</color>"); return; }
            sb.Append("<color=#FFE082>");
            AppendF1(sb, sec);
            sb.Append("s</color>");
        }

        private void AppendRelClock(StringBuilder sb, float absTime)
        {
            float relTime = _matchStartTime >= 0f ? Mathf.Max(0f, absTime - _matchStartTime) : Mathf.Max(0f, absTime);
            int secTotal = Mathf.FloorToInt(relTime);
            int mm = secTotal / 60;
            int ss = secTotal % 60;
            int tenth = Mathf.FloorToInt((relTime - secTotal) * 10f) % 10;
            if (mm < 10) sb.Append('0');
            sb.Append(mm).Append(':');
            if (ss < 10) sb.Append('0');
            sb.Append(ss).Append('.').Append(tenth);
        }

        private static void AppendSignedF1(StringBuilder sb, float v)
        {
            if (v >= 0f) sb.Append('+');
            AppendF1(sb, v);
        }

        private static void AppendSignedF2(StringBuilder sb, float v)
        {
            if (v >= 0f) sb.Append('+');
            AppendF2(sb, v);
        }

        private static void AppendSanitizedJson(StringBuilder sb, string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) { sb.Append("{}"); return; }
            AppendRangeSanitized(sb, s, 0, maxLen);
        }

        private static void AppendSentPreview(StringBuilder sb, string sentJson)
        {
            if (string.IsNullOrEmpty(sentJson)) { sb.Append("{}"); return; }
            int sqIdx = sentJson.IndexOf("\"squad\":[", StringComparison.Ordinal);
            if (sqIdx < 0)
            {
                AppendSanitizedJson(sb, sentJson, 175);
                return;
            }
            int enIdx = sentJson.IndexOf("\"enemies\":[", StringComparison.Ordinal);
            // Keep compact header before bounds + squad + enemies so Bounds coordinates never eat the whole preview.
            int hdrEnd = Mathf.Min(sqIdx, 48);
            AppendSanitizedJson(sb, sentJson, hdrEnd);
            if (hdrEnd < sqIdx) sb.Append(".. ");
            int sqLen = Mathf.Min(82, (enIdx > sqIdx ? enIdx : sentJson.Length) - sqIdx);
            AppendRangeSanitized(sb, sentJson, sqIdx, sqLen);
            if (enIdx >= 0)
            {
                sb.Append(' ');
                AppendRangeSanitized(sb, sentJson, enIdx, Mathf.Min(78, sentJson.Length - enIdx));
            }
        }

        private static void AppendRangeSanitized(StringBuilder sb, string s, int start, int len)
        {
            if (string.IsNullOrEmpty(s) || start < 0 || start >= s.Length || len <= 0) return;
            int end = Mathf.Min(s.Length, start + len);
            for (int i = start; i < end; i++)
            {
                char ch = s[i];
                if (ch == '<') sb.Append('(');
                else if (ch == '>') sb.Append(')');
                else if (ch == '\r' || ch == '\n') sb.Append(' ');
                else sb.Append(ch);
            }
            if (end < s.Length) sb.Append('\u2026');
        }

        private static void AppendF1(StringBuilder sb, float v)
        {
            if (v < 0f) { sb.Append('-'); v = -v; }
            int t = Mathf.RoundToInt(v * 10f);
            sb.Append(t / 10).Append('.').Append(t % 10);
        }

        private static void AppendF2(StringBuilder sb, float v)
        {
            if (v < 0f) { sb.Append('-'); v = -v; }
            int t = Mathf.RoundToInt(v * 100f);
            int frac = t % 100;
            sb.Append(t / 100).Append('.');
            if (frac < 10) sb.Append('0');
            sb.Append(frac);
        }
    }

    internal static class StringBuilderB181Ext
    {
        public static StringBuilder AppendTruncated(this StringBuilder sb, string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return sb;
            int n = Mathf.Min(s.Length, maxLen);
            for (int i = 0; i < n; i++) sb.Append(s[i]);
            if (s.Length > maxLen) sb.Append('\u2026');
            return sb;
        }
    }
}
