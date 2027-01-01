using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// The in-game HUD. Auto-binds to the local player and MatchManager (works without one, too). All element
    /// references are assigned by the LR2 UI builder and remain editable in the Inspector.
    /// </summary>
    public partial class HUDController : MonoBehaviour
    {
        [Header("Root")]
        public CanvasGroup hudGroup;

        [Header("Crosshair")]
        public RectTransform[] crosshairLines = new RectTransform[4]; // up, down, left, right
        public Image crosshairDot;
        public float crosshairMinGap = 7f;
        public CanvasGroup crosshairGroup;

        [Header("Hitmarker")]
        public Image hitmarker;
        public float hitmarkerDuration = 0.28f;

        [Header("Ammo")]
        public TMP_Text weaponName;
        public TMP_Text magText;
        public TMP_Text reserveText;
        public TMP_Text fireModeText;
        public TMP_Text reloadPrompt;
        public RectTransform reloadBarRoot;
        public Image reloadBarFill;

        [Header("Health")]
        public Image healthFill;
        public TMP_Text healthText;
        public Image damageVignette;
        public Image lowHealthOverlay;

        [Header("Armour (B74; built at runtime above the health bar when left empty)")]
        public Image armorFill;
        public TMP_Text armorText;
        public Color armorColor = new Color(0.62f, 0.84f, 1f, 0.95f);

        [Header("Damage direction")]
        public RectTransform damageIndicatorRoot;
        public Image damageIndicatorTemplate;

        [Header("Kill feed")]
        public RectTransform killFeedRoot;
        public TMP_Text killFeedTemplate;
        public int killFeedMax = 5;
        public float killFeedLifetime = 5.5f;

        [Header("Score popups / medals")]
        public RectTransform popupRoot;
        public TMP_Text popupTemplate;
        public TMP_Text medalText;
        public CanvasGroup medalGroup;

        [Header("Match status")]
        public TMP_Text modeText;
        public TMP_Text timerText;
        public TMP_Text myScoreText;
        public TMP_Text enemyScoreText;
        public Image myScoreBar;
        public Image enemyScoreBar;
        public TMP_Text limitText;

        [Header("Center notifications")]
        public TMP_Text centerText;
        public TMP_Text subText;

        [Header("Minimap")]
        public RectTransform minimapRotator;
        public RawImage minimapImage;
        public RectTransform minimapIconRoot;
        public Image minimapIconTemplate;
        public float minimapRadius = 110f;
        // B331 stage 3: the range is a setting now (LR2Settings.MinimapRangeMeters, 40 m by default), not a saved field.

        [Header("Compass")]
        public RectTransform compassRoot;
        public TMP_Text compassTemplate;
        public float compassWidth = 640f;
        public float compassFov = 160f;

        [Header("Misc")]
        public TMP_Text fpsText;
        public TMP_Text bodycamOverlay;
        public string unitId = "";

        private UITheme _theme;
        private SoldierController _soldier;
        private Combatant _player;
        private float _hitmarkerTime = -10f;
        private Color _hitmarkerColor = Color.white;
        private float _hitmarkerScale = 1f;
        private float _damageFlash;
        private float _nextHeartbeat;
        private float _playingStartTime = -10f;
        private float _fpsTimer;
        private int _fpsFrames;

        private readonly List<(TMP_Text text, CanvasGroup group, float time)> _feed = new List<(TMP_Text, CanvasGroup, float)>();
        private readonly List<(TMP_Text text, float time)> _popups = new List<(TMP_Text, float)>();
        private readonly Queue<string> _medalQueue = new Queue<string>();
        private float _medalShownAt = -10f;
        private readonly List<(Image img, Vector3 source, float time, bool armorOnly)> _damageIndicators = new List<(Image, Vector3, float, bool)>();
        private string _reloadPromptKey = "RELOAD [R]";
        private int _lastReserveBand = -1;
        private static bool? s_hudScoreFix;
        public static bool HudScoreFixEnabled => s_hudScoreFix ??= !LR2RunFlags.HasFlag("-lr2NoHudScoreFix");
        private readonly List<Image> _iconPool = new List<Image>();
        private readonly List<(TMP_Text label, float angle)> _compassLabels = new List<(TMP_Text, float)>();

        // BF6-style Flag Zone capture HUD + compass/minimap beacon
        private CanvasGroup _flagHudGroup;
        private TMP_Text _flagTitleText;
        private TMP_Text _flagSubText;
        private Image _flagFillFriendly;
        private Image _flagFillHostile;
        private TMP_Text _flagCompassMarker;
        private TMP_Text _grenadeCompassMarker;          // B331: the grenade station on the compass strip
        private TMP_Text _pickupPromptText;
        private int _lastPickupPromptKind = -1;
        private bool _meterTinted;
        private Color _reloadFillColor;
        private string _lastMeterLabel;
        private static readonly Color GrenadeStationColor = new Color(1f, 0.62f, 0.15f, 1f);
        private static readonly Color StationCoolingColor = new Color(0.8f, 0.82f, 0.84f, 1f);
        private Image _flagMinimapIcon;

        // ------------------------------------------------------------------ B88 score labels + B96 minimap placement
        // User 11-19 00:13: the score panel showed two bare numbers that read as "1st and 2nd" in CTF, TDM and FFA, and the
        // minimap should sit at the bottom above the health bar like BF6 (top-left kept as an option).
        private TMP_Text _myScoreLabel, _enemyScoreLabel;
        private float _nextScoreLabelAt;
        private RectTransform _minimapRoot, _statusRoot, _chatRoot;
        private bool _layoutApplied, _layoutBottom, _layoutAimLab;
        public bool IsMinimapVisible => _minimapRoot != null && _minimapRoot.gameObject.activeInHierarchy;

        private void BuildScoreLabels()
        {
            if (modeText == null || myScoreText == null || enemyScoreText == null || _myScoreLabel != null) return;
            TMP_Text Label(string name, TMP_Text row, Color color)
            {
                var t = Instantiate(modeText, row.transform.parent);
                t.name = name;
                t.text = "";
                t.fontSize = 18f;
                t.enableAutoSizing = false;
                t.alignment = TextAlignmentOptions.MidlineLeft;
                t.color = new Color(color.r, color.g, color.b, 0.95f);
                t.overflowMode = TextOverflowModes.Ellipsis;
                var rt = t.rectTransform;
                var rowRt = row.rectTransform;
                rt.anchorMin = rt.anchorMax = rowRt.anchorMin;
                rt.pivot = new Vector2(0f, 0f);
                rt.anchoredPosition = new Vector2(62f, rowRt.anchoredPosition.y - 13f);
                rt.sizeDelta = new Vector2(248f, 26f);
                return t;
            }
            LayScoreBlock();
            _myScoreLabel = Label("MyScoreLabel", myScoreText, myScoreText.color);
            _enemyScoreLabel = Label("EnemyScoreLabel", enemyScoreText, enemyScoreText.color);
            if (limitText != null)
            {
                limitText.rectTransform.pivot = new Vector2(0f, 0.5f);
                limitText.rectTransform.anchoredPosition = new Vector2(0f, -132f);
                limitText.rectTransform.sizeDelta = new Vector2(300f, 24f);
                limitText.alignment = TextAlignmentOptions.MidlineLeft;
                limitText.fontSize = 18f;
                limitText.color = new Color(1f, 1f, 1f, 0.9f);
            }
        }

        /// <summary>
        /// The score block of the prefab had its names on top of the bars and nothing behind it, so a bright sky swallowed it. Now each
        /// side is one line, number and name, with its bar under it, on a thin dark plate. The block keeps its place and its width.
        /// </summary>
        private void LayScoreBlock()
        {
            var root = (RectTransform)myScoreText.transform.parent;
            var plate = LR2UIPolish.Picture(root, "Plate", new Color(0.012f, 0.016f, 0.022f, 0.86f));
            plate.transform.SetAsFirstSibling();
            plate.rectTransform.anchorMin = plate.rectTransform.anchorMax = plate.rectTransform.pivot = new Vector2(0f, 1f);
            plate.rectTransform.anchoredPosition = new Vector2(-14f, 10f);
            plate.rectTransform.sizeDelta = new Vector2(328f, 162f);
            if (modeText != null) modeText.color = new Color(1f, 1f, 1f, 0.94f);
            int bar = 0;
            float[] rows = { -56f, -96f };
            foreach (Transform c in root)
                if (c.name == "BarBack" && bar < 2) PlaceBar((RectTransform)c, rows[bar++]);
            if (myScoreBar != null) PlaceBar(myScoreBar.rectTransform, rows[0]);
            if (enemyScoreBar != null) PlaceBar(enemyScoreBar.rectTransform, rows[1]);
            myScoreText.rectTransform.anchoredPosition = new Vector2(30f, rows[0]);
            enemyScoreText.rectTransform.anchoredPosition = new Vector2(30f, rows[1]);

            void PlaceBar(RectTransform rt, float row)
            {
                rt.anchoredPosition = new Vector2(150f, row - 19f);
                rt.sizeDelta = new Vector2(300f, 4f);
            }
        }

        private static string Ordinal(int n)
        {
            int t = n % 100;
            if (t is >= 11 and <= 13) return n + "TH";
            return n + (n % 10 == 1 ? "ST" : n % 10 == 2 ? "ND" : n % 10 == 3 ? "RD" : "TH");
        }

        private static string Short(string s) => string.IsNullOrEmpty(s) ? "-" : (s.Length > 20 ? s.Substring(0, 19) + "\u2026" : s);

        /// <summary>B116: score numbers and their labels wear the team colours they stand for.</summary>
        private void SetScoreColors(Color mine, Color theirs)
        {
            if (myScoreText != null) myScoreText.color = mine;
            if (enemyScoreText != null) enemyScoreText.color = theirs;
            if (_myScoreLabel != null) _myScoreLabel.color = new Color(1f, 1f, 1f, 0.9f);
            if (_enemyScoreLabel != null) _enemyScoreLabel.color = new Color(1f, 1f, 1f, 0.9f);
            if (myScoreBar != null) myScoreBar.color = mine;       // the bar was amber beside a blue number
            if (enemyScoreBar != null) enemyScoreBar.color = theirs;
        }

        private void UpdateScoreLabels(MatchManager mm)
        {
            if (_myScoreLabel == null || mm == null || mm.Settings == null || Time.unscaledTime < _nextScoreLabelAt) return;
            _nextScoreLabelAt = Time.unscaledTime + 0.25f;
            if (mm.IsTeamMode && _player != null && _player.Team != TeamId.None)
            {
                var other = mm.BestOpponentTeam(_player.Team);
                bool watching = LR2.Game.SkirmishSetup.Active && LR2.Game.SkirmishSetup.PlayerSpectates;
                // a person is always in team Alpha, so a blind trial does not name the teams
                bool blind = LR2.Game.TuringTestRunner.IsBlindActive;
                _myScoreLabel.text = blind ? "WATCHING" : $"{(watching ? "WATCHING" : "YOUR TEAM")} \u00b7 {_player.Team.ToString().ToUpperInvariant()}";
                SetScoreColors(blind ? Friendly : TeamUtil.TeamColor(_player.Team), blind ? Enemy : TeamUtil.TeamColor(other));
                _enemyScoreLabel.text = blind ? "OTHER TEAM" : $"ENEMY \u00b7 {other.ToString().ToUpperInvariant()}";
                return;
            }
            // Duel and free-for-all: you vs the best other player, with your place
            SetScoreColors(Friendly, Enemy);
            int mine = mm.GetDisplayScore(_player);
            int place = 1, players = 0;
            Combatant best = null;
            int bestScore = int.MinValue;
            foreach (var c in Combatant.All)
            {
                if (c == null || !c.isActiveAndEnabled || c.Team == TeamId.Hostile) continue;
                players++;
                if (c == _player) continue;
                int sc = mm.GetDisplayScore(c);
                if (sc > mine) place++;
                if (sc > bestScore) { bestScore = sc; best = c; }
            }
            bool duel = mm.Settings.mode == GameModeType.Duel || mm.Settings.mode == GameModeType.AimLab;
            _myScoreLabel.text = mm.Settings.mode == GameModeType.AimLab ? "YOU · DRONES" : (duel ? "YOU" : $"YOU \u00b7 {Ordinal(place)} OF {Mathf.Max(players, 1)}");
            string who = best != null ? Short(best.DisplayName) : "-";
            _enemyScoreLabel.text = duel ? $"RIVAL \u00b7 {who}" : (place == 1 ? $"2ND \u00b7 {who}" : $"LEADER \u00b7 {who}");
        }

        private void ApplyHudLayout()
        {
            if (_minimapRoot == null && minimapRotator != null && minimapRotator.parent != null) _minimapRoot = minimapRotator.parent.parent as RectTransform;
            if (_statusRoot == null && myScoreText != null) _statusRoot = myScoreText.transform.parent as RectTransform;
            if (_chatRoot == null)
            {
                var root = hudGroup != null ? hudGroup.transform : transform;
                foreach (var rt in root.GetComponentsInChildren<RectTransform>(true))
                    if (rt.name.IndexOf("Chat", System.StringComparison.OrdinalIgnoreCase) >= 0 && rt.parent == root) { _chatRoot = rt; break; }
            }
            bool bottom = LR2Settings.MinimapBottom;
            bool aimLab = MatchManager.IsAimLabActive;
            if (_layoutApplied && bottom == _layoutBottom && aimLab == _layoutAimLab) return;
            _layoutApplied = true;
            _layoutBottom = bottom;
            _layoutAimLab = aimLab;
            if (_minimapRoot != null)
            {
                _minimapRoot.gameObject.SetActive(!aimLab);
                _minimapRoot.pivot = new Vector2(0.5f, 0.5f);
                if (bottom)
                {
                    // BF6: bottom-left, sitting just above the health and armour bars
                    _minimapRoot.anchorMin = _minimapRoot.anchorMax = new Vector2(0f, 0f);
                    _minimapRoot.anchoredPosition = new Vector2(186f, 276f);
                }
                else
                {
                    _minimapRoot.anchorMin = _minimapRoot.anchorMax = new Vector2(0f, 1f);
                    _minimapRoot.anchoredPosition = new Vector2(150f, -150f);
                }
            }
            if (_statusRoot != null)
            {
                _statusRoot.anchorMin = _statusRoot.anchorMax = new Vector2(0f, 1f);
                _statusRoot.pivot = new Vector2(0f, 1f);
                _statusRoot.anchoredPosition = (bottom || aimLab) ? new Vector2(40f, -36f) : new Vector2(40f, -290f);
            }
            if (_chatRoot != null)
            {
                // keep the chat clear of a bottom minimap (it sits at 30 % of the screen height by default)
                _chatRoot.anchorMin = _chatRoot.anchorMax = new Vector2(0f, bottom ? 0.40f : 0.30f);
            }
        }

        private void OnDestroy()
        {
            LR2Settings.Changed -= ApplyHudLayout;
        }

        private void Awake()
        {
            _theme = Resources.Load<UITheme>("LR2/UITheme");
            _menus = GetComponent<GameMenuController>();
            if (killFeedTemplate != null) killFeedTemplate.gameObject.SetActive(false);
            if (popupTemplate != null) popupTemplate.gameObject.SetActive(false);
            if (damageIndicatorTemplate != null) damageIndicatorTemplate.gameObject.SetActive(false);
            if (minimapIconTemplate != null) minimapIconTemplate.gameObject.SetActive(false);
            if (hitmarker != null) hitmarker.color = new Color(1f, 1f, 1f, 0f);
            if (medalGroup != null)
            {
                medalGroup.alpha = 0f;
                if (LR2.Game.TuringTestRunner.IsSessionActive) ((RectTransform)medalGroup.transform).anchoredPosition -= new Vector2(0f, 90f); // the bar of the study stands there
            }
            // B136j: Keep weapon name + grenade badge well above the large magazine readout even on un-rebuilt scenes.
            if (weaponName != null && magText != null)
            {
                var wrt = weaponName.rectTransform;
                var ap = wrt.anchoredPosition;
                if (ap.y < 118f) wrt.anchoredPosition = new Vector2(ap.x, 118f);
                var sd = wrt.sizeDelta;
                if (sd.x < 480f) wrt.sizeDelta = new Vector2(480f, Mathf.Max(30f, sd.y));
            }
            BuildCompass();
            BuildFlagHud();
            TacticalChatSystem.Mount(hudGroup != null ? hudGroup.transform : transform);
            OrderWheel.Mount(hudGroup != null ? hudGroup.transform : transform); // B322
            BuildScoreLabels();
            ApplyHudLayout();
            LR2Settings.Changed -= ApplyHudLayout;
            LR2Settings.Changed += ApplyHudLayout;
            // Sleek hit feedback (razor blades, shatter shield, tactical skull, layered hit/kill sounds)
            _hitFeedback = GetComponentInChildren<HitFeedbackHUD>(true);
            if (_hitFeedback == null)
            {
                Transform parent = hitmarker != null ? hitmarker.rectTransform.parent : transform;
                _hitFeedback = HitFeedbackHUD.Create(parent);
                if (hitmarker != null) _hitFeedback.transform.SetSiblingIndex(hitmarker.transform.GetSiblingIndex() + 1);
            }
            if (hitmarker != null) hitmarker.enabled = false;
            BuildGrenadeIndicators();
            EnsureWeaponIcons();
            // soft shade under the numbers of the fight: white digits on a noon sky or a white wall
            if (magText != null) LR2UIPolish.SoftPlate(magText.transform.parent, new Vector2(90f, -14f), new Vector2(480f, 260f), 0.5f);
            if (healthText != null) LR2UIPolish.SoftPlate(healthText.transform.parent, new Vector2(0f, 8f), new Vector2(480f, 130f), 0.5f);
            if (reserveText != null) reserveText.color = new Color(1f, 1f, 1f, 0.86f);
            LR2UIPolish.AllOnScene(hudGroup != null ? hudGroup.transform : transform); // before the feed copies its template
            _barRoots = new[] { myScoreText != null ? myScoreText.transform.parent : null, compassRoot, killFeedRoot,
                                magText != null ? magText.transform.parent : null, healthText != null ? healthText.transform.parent : null };
            _life = HudLife.Attach(this); // B243: reaction motion; everything it needs is above
        }

        private HitFeedbackHUD _hitFeedback;
        private HudLife _life;
        private readonly LR2SuitHud _suitHud = new LR2SuitHud();
        private bool _hudPaused;
        private GameMenuController _menus;

        /// <summary>B243: the soldier and combatant this HUD shows (the spectated bot while watching), for HudLife.</summary>
        internal SoldierController LifeSoldier => _soldier;
        internal Combatant LifePlayer => _player;

        /// <summary>Draws killcam/replay hitmarker &amp; kill skull and plays the rugged hit confirm sound even if HUD is hidden.</summary>
        public static void ShowReplayHit(bool headshot, bool kill, Vector3 worldPoint = default, bool armorHit = false, bool armorBroke = false) =>
            HitFeedbackHUD.ShowReplayHit(headshot, kill, worldPoint, armorHit, armorBroke);

        private static HUDController _instance;
        private static Sprite _shieldSprite;
        private static Sprite _grenadeIconSprite, _grenadeRingSprite, _grenadeDiscSprite, _grenadeChevronSprite;
        private Image _armorBack, _armorIcon;
        private float _armorFlash, _lastArmor = -1f;

        private sealed class GrenadeIndicatorSlot
        {
            public RectTransform root, chevronRT;
            public Image disc, ring, icon, chevron;
            public TMP_Text distLabel;
            public int lastDist = -1;
        }
        private RectTransform _grenadeRoot;
        private readonly GrenadeIndicatorSlot[] _grenadeSlots = new GrenadeIndicatorSlot[4];
        public int ActiveGrenadeIndicatorCount { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetArmorStatics()
        {
            _instance = null;
            s_hudScoreFix = null;
            _shieldSprite = null;
            _grenadeIconSprite = null;
            _grenadeRingSprite = null;
            _grenadeDiscSprite = null;
            _grenadeChevronSprite = null;
        }

        /// <summary>Shows a short popup line for the local player (ammo-station resupply etc.). No-op without a HUD.</summary>
        public static void Notify(string text)
        {
            if (_instance != null) _instance.AddPopup(text);
        }

        public int ActiveDamageIndicatorCount => _damageIndicators.Count;

        private void OnEnable()
        {
            _instance = this;
            ResetAmmoCache();
            GameEvents.Hit += OnHit;
            GameEvents.Killed += OnKilled;
            GameEvents.ScoreAwarded += OnScore;
            GameEvents.MedalAwarded += OnMedal;
            GameEvents.MatchStateChanged += OnMatchState;
            SubscribeDetectionMarks();
            GameEvents.CombatantSpawned += OnCombatantSpawned;
            LR2Bindings.Changed += BindFullMapKey;
            LR2Bindings.Changed += RefreshReloadPromptKey;
            BindFullMapKey();
            RefreshReloadPromptKey();
        }

        private void OnDisable()
        {
            if (_instance == this) _instance = null;
            GameEvents.Hit -= OnHit;
            GameEvents.Killed -= OnKilled;
            GameEvents.ScoreAwarded -= OnScore;
            GameEvents.MedalAwarded -= OnMedal;
            GameEvents.MatchStateChanged -= OnMatchState;
            GameEvents.CombatantSpawned -= OnCombatantSpawned;
            UnsubscribeDetectionMarks();
            LR2Bindings.Changed -= BindFullMapKey;
            LR2Bindings.Changed -= RefreshReloadPromptKey;
            _mapKey?.Disable();
            _mapKey?.Dispose();
            _mapKey = null;
        }

        private void RefreshReloadPromptKey()
        {
            string k = LR2Bindings.GetDisplayString("Reload", 0);
            _reloadPromptKey = "RELOAD [" + (string.IsNullOrEmpty(k) ? "R" : k.ToUpperInvariant()) + "]";
            _lastReloadState = -1;
        }

        private void OnCombatantSpawned(Combatant c)
        {
            if (!PainVoice.HitCueFixEnabled || c == null || c != _player) return;
            _damageFlash = 0f;
            for (int i = 0; i < _damageIndicators.Count; i++)
                if (_damageIndicators[i].img != null) _damageIndicators[i].img.color = Color.clear;
            _damageIndicators.Clear();
        }

        private Color Friendly => _theme != null ? _theme.friendly : TeamUtil.FriendlyColor;
        private Color Enemy => _theme != null ? _theme.enemy : TeamUtil.EnemyColor;
        private Color Accent => _theme != null ? _theme.accent : new Color(1f, 0.71f, 0.28f);

        private void Bind()
        {
            if (LR2.Game.SkirmishSetup.Active && LR2.Game.SkirmishSetup.PlayerSpectates)
            {
                // AI vs AI: the HUD shows the soldier the spectator camera follows (health, ammo, hits), like a CS spectator
                var t = LR2.Game.SpectatorCamera.Target;
                if (t != _player) { _player = t; _soldier = t != null ? t.GetComponent<SoldierController>() : null; OnHudViewpointChanged(); }
                return;
            }
            if (_player != null && _soldier != null) return;
            _player = Combatant.FindLocalPlayer();
            _soldier = _player != null ? _player.GetComponent<SoldierController>() : null;
        }

        private void Update()
        {
            Bind();
            float dt = Time.unscaledDeltaTime;
            UpdateCrosshair();
            if (LR2.Game.SpectatorCamera.HideCrosshair && crosshairGroup != null) crosshairGroup.alpha = 0f;
            UpdateHitmarker();
            UpdateAmmo();
            if (LR2.Game.SkirmishSetup.Active && LR2.Game.SkirmishSetup.PlayerSpectates && reloadPrompt != null) reloadPrompt.text = ""; // no "press R" for a bot you watch
            UpdateHealth(dt);
            _suitHud.Tick(this, _soldier, dt);
            UpdateDamageIndicators();
            UpdateGrenadeIndicators();
            UpdateFeed();
            UpdatePopups();
            UpdateMatchStatus(dt);
            UpdateCenter();
            UpdateFlagZoneHud(dt);
            TickDetectionMarks();
            UpdateMinimap();
            UpdateFullMap();      // B331 stage 4: hold [M] / Back
            UpdateCompass();
            UpdatePickupPrompt();
            UpdateMisc(dt);
        }

        private void UpdatePickupPrompt()
        {
            var pickup = _soldier != null && !_soldier.IsDead ? LR2WeaponPickup.FindPromptFor(_soldier) : null;
            if (pickup == null)
            {
                if (_pickupPromptText != null && _pickupPromptText.enabled) _pickupPromptText.enabled = false;
                _lastPickupPromptKind = -1;
                return;
            }
            if (_pickupPromptText == null)
            {
                Transform parent = hudGroup != null ? hudGroup.transform : transform;
                var go = new GameObject("PickupPrompt", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                var t = go.AddComponent<TextMeshProUGUI>();
                if (_theme != null && _theme.headingFont != null) t.font = _theme.headingFont;
                LR2UIPolish.OnScene(t);
                t.fontSize = 24f;
                t.color = Accent;
                t.alignment = TextAlignmentOptions.Center;
                t.raycastTarget = false;
                var rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(0f, -155f);
                rt.sizeDelta = new Vector2(460f, 34f);
                _pickupPromptText = t;
            }
            int k = (int)pickup.WeaponKind * 1000 + pickup.PickupAmmo;
            if (k != _lastPickupPromptKind)
            {
                _lastPickupPromptKind = k;
                _pickupPromptText.text = $"[F] PICK UP  {LR2.Weapons.Special.LR2SpecialWeapons.DisplayName(pickup.WeaponKind)}  ({pickup.PickupAmmo})";
            }
            if (!_pickupPromptText.enabled) _pickupPromptText.enabled = true;
        }

        // ------------------------------------------------------------------ crosshair / hitmarker
        private void UpdateCrosshair()
        {
            if (crosshairGroup == null) return;
            var gun = _soldier != null ? _soldier.ActiveFirearm : null;
            if (_soldier == null || gun == null || _soldier.IsDead)
            {
                crosshairGroup.alpha = 0f;
                return;
            }
            float fov = _soldier.ViewCamera != null ? _soldier.ViewCamera.fieldOfView : LR2Settings.VerticalFov(LR2Settings.FieldOfView, 16f / 9f);
            float canvasHalfHeight = 540f;
            float spreadPx = Mathf.Tan(gun.CurrentSpread * Mathf.Deg2Rad) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * canvasHalfHeight;
            float baseGap = gun.IsPointAiming ? crosshairMinGap * 0.55f : crosshairMinGap;
            float gap = baseGap + spreadPx;
            Vector2[] dirs = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            for (int i = 0; i < crosshairLines.Length && i < 4; i++)
                if (crosshairLines[i] != null) crosshairLines[i].anchoredPosition = dirs[i] * (gap + 6f);

            float target = gun.IsPointAiming
                ? Mathf.Lerp(1f - _soldier.AimBlend, 0.90f, _soldier.AimBlend)
                : (1f - _soldier.AimBlend);
            if (_soldier.IsSprinting || _soldier.IsReloading) target *= 0.25f;
            crosshairGroup.alpha = Mathf.MoveTowards(crosshairGroup.alpha, target, Time.unscaledDeltaTime * 10f);
        }

        private void UpdateHitmarker()
        {
            if (hitmarker == null || _hitFeedback != null) return;
            float t = (Time.unscaledTime - _hitmarkerTime) / hitmarkerDuration;
            float a = t < 1f ? 1f - t * t : 0f;
            var c = _hitmarkerColor;
            c.a = a;
            hitmarker.color = c;
            hitmarker.rectTransform.localScale = Vector3.one * Mathf.Lerp(_hitmarkerScale * 1.15f, _hitmarkerScale, Mathf.Clamp01(t * 3f));
        }

        private void OnHit(HitEvent e)
        {
            if (_player == null) return;
            if (_hitFeedback == null && e.attacker == _player && e.victim != _player && e.damage > 0f)
            {
                _hitmarkerTime = Time.unscaledTime;
                bool head = e.zone == HitZone.Head;
                _hitmarkerColor = e.killed ? Enemy : head ? new Color(1f, 0.85f, 0.4f) : Color.white;
                _hitmarkerScale = e.killed ? 1.35f : head ? 1.15f : 1f;
                var s = LR2CommonSounds.Instance;
                if (LR2Settings.HitmarkerSound)
                {
                    if (s != null)
                    {
                        var mainSet = e.killed && s.killConfirm.IsValid ? s.killConfirm
                            : (head && s.hitmarkerHeadshot.IsValid ? s.hitmarkerHeadshot : s.hitmarker);
                        LR2Audio.Play2D(mainSet, e.killed ? 1.4f : 1.25f);
                        if (e.killed && s.hitmarker.IsValid) LR2Audio.Play2D(s.hitmarker, 1.15f);
                    }
                    PlayPunchHitLayer(head, e.killed);
                }
            }
            if (e.victim == _player && e.damage > 0f)
            {
                _damageFlash = Mathf.Min(1f, _damageFlash + e.damage / 45f);
                bool skipArc = PainVoice.HitCueFixEnabled && (e.type == DamageType.Fall || (e.type == DamageType.Environment && e.attacker == null));
                if (!skipArc)
                {
                    bool armorOnly = PainVoice.HitCueFixEnabled && e.armorDamage > 0f && (e.damage - e.armorDamage) <= 0.01f && !e.armorBroken;
                    if (e.attacker != null && e.attacker != _player) SpawnDamageIndicator(e.attacker.Position, armorOnly);
                    else if (e.direction.sqrMagnitude > 0.01f) SpawnDamageIndicator(_player.Position - e.direction * 10f, armorOnly);
                }
            }
        }

        private static AudioClip _punchClip, _headPunchClip;

        private static void PlayPunchHitLayer(bool headshot, bool killed)
        {
            if (_punchClip == null) _punchClip = CreateHitPunchClip(false);
            if (_headPunchClip == null) _headPunchClip = CreateHitPunchClip(true);
            float vol = killed ? 1.0f : headshot ? 0.95f : 0.85f;
            float pitch = killed ? 0.95f : headshot ? 1.08f : Random.Range(0.96f, 1.05f);
            LR2Audio.PlayClip(headshot ? _headPunchClip : _punchClip, Vector3.zero, vol, pitch, 1f, 500f, 0f, AudioCategory.UI, 0);
        }

        private static AudioClip CreateHitPunchClip(bool headshot)
        {
            const int sr = 44100;
            int samples = Mathf.RoundToInt(sr * (headshot ? 0.095f : 0.065f));
            var data = new float[samples];
            float phaseLow = 0f, phaseHi = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sr;
                float envLow = Mathf.Exp(-t * 48f);
                float envHi = Mathf.Exp(-t * 140f);
                float freqLow = Mathf.Lerp(headshot ? 210f : 155f, 52f, Mathf.Clamp01(t * 28f));
                float freqHi = headshot ? 3600f : 2650f;
                phaseLow += 2f * Mathf.PI * freqLow / sr;
                phaseHi += 2f * Mathf.PI * freqHi / sr;
                float transient = i < 90 ? (1f - i / 90f) * 0.45f : 0f;
                float sample = Mathf.Sin(phaseLow) * envLow * 0.72f + Mathf.Sin(phaseHi) * envHi * (headshot ? 0.52f : 0.36f) + transient;
                data[i] = Mathf.Clamp(sample, -0.95f, 0.95f);
            }
            var clip = AudioClip.Create(headshot ? "LR2_HeadHitPunch" : "LR2_HitPunch", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ------------------------------------------------------------------ ammo / health
        private static readonly string[] NumberStrings = new string[1000];
        private static readonly string[] MultiplierStrings = { "x0", "x1", "x2", "x3", "x4", "x5", "x6", "x7", "x8", "x9" };
        private static readonly Color KillFeedIconColor = new Color(200f / 255f, 200f / 255f, 200f / 255f, 1f);

        private Image _weaponIconImg;
        private readonly Image[] _grenadeIcons = new Image[3];
        private TMP_Text _grenadeCountText;
        private bool _weaponIconsBuilt;
        private string _lastWeaponKey;
        private bool _lastWeaponSuppressed;
        private bool _lastWeaponVisible;
        private bool _lastWeaponHasIcon;
        private float _lastWeaponWidth;
        private float _lastWeaponHeight = 40f;
        private int _lastGrenadeCount = -1;
        private bool _lastAimLab;
        private int _lastMag = -1;
        private int _lastReserve = -1;

        /// <summary>B271: the next frame writes the ammo numbers and their colour again (HudLife overrode them during a reload).</summary>
        public void RedrawAmmo()
        {
            _lastMag = -1;
            _lastReserve = -1;
        }
        private int _lastFireMode = -1;
        private int _lastReloadState = -1;
        private bool _lastMagEmpty;
        private bool _lastMagLow;
        private bool _lastReloadBarActive;
        private float _lastReloadFill = -1f;

        private void ResetAmmoCache()
        {
            _lastWeaponKey = null;
            _lastWeaponSuppressed = false;
            _lastWeaponVisible = false;
            _lastWeaponHasIcon = false;
            _lastWeaponWidth = 0f;
            _lastWeaponHeight = 40f;
            _lastGrenadeCount = -1;
            _lastAimLab = false;
            _lastMag = -1;
            _lastReserve = -1;
            _lastFireMode = -1;
            _lastReloadState = -1;
            _lastMagEmpty = false;
            _lastMagLow = false;
            _lastReloadBarActive = false;
            _lastReloadFill = -1f;
        }

        /// <summary>A text of the HUD that changes far less often than the frames that show it: it is put together only when the number
        /// behind it changed (B290). The label is still written every frame, so another writer cannot leave an old text behind.</summary>
        private struct Kept
        {
            private string _text, _about;
            private long _key;
            public bool Fits(long key, string about = null)
            {
                if (_text != null && _key == key && ReferenceEquals(_about, about)) return true;
                _key = key;
                _about = about;
                return false;
            }
            public string Text { get => _text; set => _text = value; }
        }
        private Kept _keptMode, _keptTimer, _keptLimit, _keptFlagMark, _keptFragMark, _keptFlagTitle, _keptFlagNote, _keptFlagSub, _keptRespawn, _keptKiller;

        private static string CachedNumber(int n)
        {
            if (n >= 0 && n < NumberStrings.Length) return NumberStrings[n] ??= n.ToString();
            return n.ToString();
        }

        private static string CachedMultiplier(int n)
        {
            if (n >= 0 && n < MultiplierStrings.Length) return MultiplierStrings[n];
            return "x" + n.ToString();
        }

        private static string FireModeLabel(FireMode mode)
        {
            switch (mode)
            {
                case FireMode.Auto: return "AUTO";
                case FireMode.Burst: return "BURST";
                case FireMode.Semi: return "SEMI";
                default: return mode.ToString().ToUpperInvariant();
            }
        }

        private void EnsureWeaponIcons()
        {
            if (_weaponIconsBuilt || weaponName == null) return;
            _weaponIconsBuilt = true;

            Color dimCol = weaponName.color;
            var srcShadow = weaponName.GetComponent<Shadow>();
            Color shadowCol = srcShadow != null ? srcShadow.effectColor : new Color(0f, 0f, 0f, 0.82f);
            Vector2 shadowDist = srcShadow != null ? srcShadow.effectDistance : new Vector2(1.5f, -1.5f);
            bool shadowUseAlpha = srcShadow == null || srcShadow.useGraphicAlpha;

            void CopyShadow(Graphic g)
            {
                var sh = g.gameObject.AddComponent<Shadow>();
                sh.effectColor = shadowCol;
                sh.effectDistance = shadowDist;
                sh.useGraphicAlpha = shadowUseAlpha;
            }

            var parent = weaponName.rectTransform;
            _weaponIconImg = MakeHudImage("WeaponIcon", parent, null, dimCol, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(140f, 40f));
            _weaponIconImg.preserveAspect = true;
            CopyShadow(_weaponIconImg);
            _weaponIconImg.gameObject.SetActive(false);

            for (int i = 0; i < _grenadeIcons.Length; i++)
            {
                var gImg = MakeHudImage("GrenadeIcon_" + i, parent, null, dimCol, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(20f, 26f));
                gImg.preserveAspect = true;
                CopyShadow(gImg);
                gImg.gameObject.SetActive(false);
                _grenadeIcons[i] = gImg;
            }

            var cntGo = new GameObject("GrenadeCount", typeof(RectTransform));
            cntGo.transform.SetParent(parent, false);
            var cntTxt = cntGo.AddComponent<TextMeshProUGUI>();
            if (weaponName.font != null) cntTxt.font = weaponName.font;
            if (weaponName.fontSharedMaterial != null) cntTxt.fontSharedMaterial = weaponName.fontSharedMaterial;
            cntTxt.fontSize = 20f;
            cntTxt.fontStyle = weaponName.fontStyle;
            cntTxt.color = dimCol;
            cntTxt.alignment = TextAlignmentOptions.BottomRight;
            cntTxt.textWrappingMode = TextWrappingModes.NoWrap;
            cntTxt.overflowMode = TextOverflowModes.Overflow;
            cntTxt.raycastTarget = false;
            cntTxt.text = "";
            var crt = cntTxt.rectTransform;
            crt.anchorMin = crt.anchorMax = new Vector2(1f, 0f);
            crt.pivot = new Vector2(1f, 0f);
            crt.anchoredPosition = Vector2.zero;
            crt.sizeDelta = new Vector2(40f, 26f);
            CopyShadow(cntTxt);
            cntGo.SetActive(false);
            _grenadeCountText = cntTxt;
        }

        private void UpdateAmmo()
        {
            var gun = _soldier != null ? _soldier.ActiveFirearm : null;
            bool alive = _soldier != null && !_soldier.IsDead;
            bool showGun = gun != null && alive;
            // B136: the knife and the torch have no ammo, but their icon (and the frag count) still show
            var item = alive ? _soldier.ActiveItem : null;
            bool showWeaponBlock = showGun || item != null;

            if (magText != null && magText.enabled != showGun) magText.enabled = showGun;
            if (reserveText != null && reserveText.enabled != showGun) reserveText.enabled = showGun;
            if (weaponName != null && weaponName.enabled != showWeaponBlock) weaponName.enabled = showWeaponBlock;
            if (fireModeText != null && fireModeText.enabled != showGun) fireModeText.enabled = showGun;

            string keySource = showGun
                ? (gun.Definition != null && !string.IsNullOrEmpty(gun.Definition.displayName) ? gun.Definition.displayName : gun.DisplayName)
                : (item != null ? item.DisplayName : null);
            bool suppressed = showGun && gun.IsSuppressed;
            bool aimLab = MatchManager.IsAimLabActive;
            int grenades = !aimLab && alive ? _soldier.GrenadesLeft : 0;

            bool weaponChanged = showWeaponBlock != _lastWeaponVisible || suppressed != _lastWeaponSuppressed || !string.Equals(keySource, _lastWeaponKey, System.StringComparison.Ordinal);
            bool grenadeChanged = grenades != _lastGrenadeCount || aimLab != _lastAimLab || weaponChanged;

            if (weaponChanged || grenadeChanged)
            {
                _lastWeaponVisible = showWeaponBlock;
                _lastWeaponSuppressed = suppressed;
                _lastWeaponKey = keySource;
                _lastGrenadeCount = grenades;
                _lastAimLab = aimLab;

                if (!showWeaponBlock || weaponName == null)
                {
                    _lastWeaponHasIcon = false;
                    _lastWeaponWidth = 0f;
                    _lastWeaponHeight = 40f;
                    if (_weaponIconImg != null && _weaponIconImg.gameObject.activeSelf) _weaponIconImg.gameObject.SetActive(false);
                    if (weaponName != null && !string.IsNullOrEmpty(weaponName.text)) weaponName.text = "";
                }
                else
                {
                    EnsureWeaponIcons();
                    Sprite wSprite = HudIcons.WeaponSprite(keySource, suppressed);
                    _lastWeaponHasIcon = wSprite != null;
                    if (wSprite != null)
                    {
                        if (!string.IsNullOrEmpty(weaponName.text)) weaponName.text = "";
                        bool isPistol = gun != null && gun.Definition != null && gun.Definition.weaponClass == WeaponClass.Pistol;
                        bool isRifle = gun != null && !isPistol;
                        float targetH = isRifle ? 40f : isPistol ? 34f : 36f;
                        float maxW = isRifle ? 190f : isPistol ? 110f : 120f;
                        float aspect = wSprite.rect.width / Mathf.Max(1f, wSprite.rect.height);
                        float w = targetH * aspect;
                        float h = targetH;
                        if (w > maxW) { w = maxW; h = w / Mathf.Max(0.01f, aspect); }
                        _weaponIconImg.sprite = wSprite;
                        _weaponIconImg.rectTransform.sizeDelta = new Vector2(w, h);
                        if (!_weaponIconImg.gameObject.activeSelf) _weaponIconImg.gameObject.SetActive(true);
                        _lastWeaponWidth = w;
                        _lastWeaponHeight = h;
                    }
                    else
                    {
                        if (_weaponIconImg != null && _weaponIconImg.gameObject.activeSelf) _weaponIconImg.gameObject.SetActive(false);
                        _lastWeaponWidth = 0f;
                        _lastWeaponHeight = 40f;
                        string frags = grenades > 0 ? $"   FRAG x{grenades}" : "";
                        weaponName.text = showGun
                            ? gun.DisplayName.ToUpperInvariant() + (suppressed ? " (S)" : "") + frags
                            : item.DisplayName.ToUpperInvariant() + frags;
                    }
                }

                if (_weaponIconsBuilt)
                {
                    Sprite gSprite = showWeaponBlock && _lastWeaponHasIcon && grenades > 0 ? HudIcons.GrenadeSprite(_grenadeIconSprite) : null;
                    if (gSprite == null)
                    {
                        for (int i = 0; i < _grenadeIcons.Length; i++)
                            if (_grenadeIcons[i] != null && _grenadeIcons[i].gameObject.activeSelf) _grenadeIcons[i].gameObject.SetActive(false);
                        if (_grenadeCountText != null && _grenadeCountText.gameObject.activeSelf) _grenadeCountText.gameObject.SetActive(false);
                    }
                    else
                    {
                        const float gH = 26f;
                        float gAspect = gSprite.rect.width / Mathf.Max(1f, gSprite.rect.height);
                        float gW = Mathf.Clamp(gH * gAspect, 14f, 30f);
                        float gY = Mathf.Max(0f, (_lastWeaponHeight - gH) * 0.5f);
                        float rightEdge = -(_lastWeaponWidth + 18f);

                        if (grenades <= 3)
                        {
                            if (_grenadeCountText != null && _grenadeCountText.gameObject.activeSelf) _grenadeCountText.gameObject.SetActive(false);
                            for (int i = 0; i < _grenadeIcons.Length; i++)
                            {
                                if (i < grenades)
                                {
                                    _grenadeIcons[i].sprite = gSprite;
                                    _grenadeIcons[i].rectTransform.anchoredPosition = new Vector2(rightEdge - i * (gW + 4f), gY);
                                    _grenadeIcons[i].rectTransform.sizeDelta = new Vector2(gW, gH);
                                    if (!_grenadeIcons[i].gameObject.activeSelf) _grenadeIcons[i].gameObject.SetActive(true);
                                }
                                else if (_grenadeIcons[i].gameObject.activeSelf)
                                {
                                    _grenadeIcons[i].gameObject.SetActive(false);
                                }
                            }
                        }
                        else
                        {
                            string cntStr = CachedMultiplier(grenades);
                            _grenadeCountText.text = cntStr;
                            float txtW = Mathf.Ceil(_grenadeCountText.GetPreferredValues(cntStr).x) + 2f;
                            _grenadeCountText.rectTransform.anchoredPosition = new Vector2(rightEdge, gY);
                            _grenadeCountText.rectTransform.sizeDelta = new Vector2(txtW, gH);
                            if (!_grenadeCountText.gameObject.activeSelf) _grenadeCountText.gameObject.SetActive(true);

                            _grenadeIcons[0].sprite = gSprite;
                            _grenadeIcons[0].rectTransform.anchoredPosition = new Vector2(rightEdge - txtW - 3f, gY);
                            _grenadeIcons[0].rectTransform.sizeDelta = new Vector2(gW, gH);
                            if (!_grenadeIcons[0].gameObject.activeSelf) _grenadeIcons[0].gameObject.SetActive(true);
                            if (_grenadeIcons[1].gameObject.activeSelf) _grenadeIcons[1].gameObject.SetActive(false);
                            if (_grenadeIcons[2].gameObject.activeSelf) _grenadeIcons[2].gameObject.SetActive(false);
                        }
                    }
                }
            }

            if (!showGun)
            {
                if (reloadPrompt != null && _lastReloadState != 0)
                {
                    _lastReloadState = 0;
                    reloadPrompt.text = "";
                }
                if (reloadBarRoot != null && _lastReloadBarActive)
                {
                    _lastReloadBarActive = false;
                    reloadBarRoot.gameObject.SetActive(false);
                }
                _lastMag = -1;
                _lastReserve = -1;
                _lastReserveBand = -1;
                _lastFireMode = -1;
                _lastReloadFill = -1f;
                return;
            }

            int mag = gun.AmmoInMagazine;
            int magCap = Mathf.Max(1, gun.MagazineSize);
            float ratio = (float)mag / magCap;
            bool isEmpty = mag == 0;
            bool isLow = ratio <= 0.3f;
            if (magText != null)
            {
                string magStr = CachedNumber(mag);
                if (!ReferenceEquals(magText.text, magStr)) magText.text = magStr;
                if (_lastMag < 0 || isEmpty != _lastMagEmpty || isLow != _lastMagLow)
                {
                    magText.color = isEmpty ? Enemy : isLow ? Accent : Color.white;
                    _lastMagEmpty = isEmpty;
                    _lastMagLow = isLow;
                }
            }
            _lastMag = mag;

            int reserve = gun.ReserveAmmo;
            if (reserveText != null && reserve != _lastReserve)
            {
                reserveText.text = CachedNumber(reserve);
                if (HudScoreFixEnabled)
                {
                    int band = reserve == 0 ? 2 : reserve < magCap ? 1 : 0;
                    if (band != _lastReserveBand)
                    {
                        _lastReserveBand = band;
                        reserveText.color = band == 2 ? Enemy : band == 1 ? Accent : new Color(1f, 1f, 1f, 0.86f);
                    }
                }
                _lastReserve = reserve;
            }

            int fm = (int)gun.FireMode;
            if (fireModeText != null && fm != _lastFireMode)
            {
                fireModeText.text = FireModeLabel(gun.FireMode);
                _lastFireMode = fm;
            }

            bool reloading = gun.IsReloading;
            // B429: the reload bar also shows the heat, the spin or the charge of a special weapon
            var spec = gun.Special;
            bool meter = spec != null && spec.HudMeterVisible && !reloading && spec.HudMeterValue01 > 0.02f;
            bool showBar = reloading || meter;
            if (reloadBarRoot != null && showBar != _lastReloadBarActive)
            {
                _lastReloadBarActive = showBar;
                reloadBarRoot.gameObject.SetActive(showBar);
            }
            if (reloadBarFill != null && showBar)
            {
                float prog = reloading ? gun.ReloadDisplayProgress : spec.HudMeterValue01;
                if (Mathf.Abs(prog - _lastReloadFill) > 0.0001f)
                {
                    _lastReloadFill = prog;
                    reloadBarFill.fillAmount = prog;
                }
                if (meter || _meterTinted)
                {
                    if (!_meterTinted) { _meterTinted = true; _reloadFillColor = reloadBarFill.color; }
                    reloadBarFill.color = !meter ? _reloadFillColor : spec.HudMeterDanger ? Enemy : Accent;
                    _meterTinted = meter;
                }
            }
            else
            {
                _lastReloadFill = -1f;
            }

            if (reloadPrompt != null)
            {
                if (meter)
                {
                    // the labels are fixed strings, so this allocates nothing
                    string label = spec.HudMeterLabel;
                    if (_lastReloadState != -2 || !ReferenceEquals(label, _lastMeterLabel))
                    {
                        _lastReloadState = -2;
                        _lastMeterLabel = label;
                        reloadPrompt.text = label;
                    }
                    reloadPrompt.color = spec.HudMeterDanger ? Enemy : Accent;
                }
                else
                {
                    int promptState = reloading ? 1 : (mag == 0 && reserve == 0) ? 2 : (isLow && reserve > 0) ? 3 : 0;
                    if (promptState != _lastReloadState)
                    {
                        _lastReloadState = promptState;
                        reloadPrompt.text = promptState == 1 ? "RELOADING" : promptState == 2 ? "NO AMMO" : promptState == 3 ? (HudScoreFixEnabled ? _reloadPromptKey : "RELOAD [R]") : "";
                        reloadPrompt.color = promptState == 2 ? Enemy : Accent;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ armour (B74)
        private void UpdateArmor(Health health, bool alive, float dt)
        {
            bool show = health != null && health.HasArmor;
            if (show) EnsureArmorWidgets();
            if (armorFill == null) return;

            float vis = show && alive ? 1f : 0f;
            float armor = show ? health.Armor : 0f;
            if (show && alive && _lastArmor > 0.001f && armor <= 0.001f) _armorFlash = 1f; // plate just broke
            _lastArmor = show && alive ? armor : -1f;
            _armorFlash = Mathf.MoveTowards(_armorFlash, 0f, dt * 2.2f);

            float n = show ? health.ArmorNormalized : 0f;
            armorFill.fillAmount = Mathf.MoveTowards(armorFill.fillAmount, n, dt * 3f);
            var c = Color.Lerp(armorColor, Color.white, _armorFlash * 0.6f);
            c.a = armorColor.a * vis;
            armorFill.color = c;
            if (_armorBack != null)
                _armorBack.color = Color.Lerp(new Color(0f, 0f, 0f, 0.45f * vis), new Color(0.85f, 0.12f, 0.08f, 0.75f * vis), _armorFlash);

            var tc = n > 0.001f ? new Color(armorColor.r, armorColor.g, armorColor.b, vis) : new Color(1f, 1f, 1f, 0.72f * vis);
            tc = Color.Lerp(tc, new Color(1f, 0.25f, 0.18f, vis), _armorFlash);
            if (armorText != null)
            {
                armorText.text = CachedNumber(Mathf.CeilToInt(armor));
                armorText.color = tc;
                float shake = _armorFlash * _armorFlash * 4f;
                armorText.rectTransform.anchoredPosition = new Vector2(82f + Mathf.Sin(Time.unscaledTime * 90f) * shake, 0f);
            }
            if (_armorIcon != null) _armorIcon.color = tc;
        }

        private void EnsureArmorWidgets()
        {
            if (armorFill != null || healthFill == null) return;
            var hr = healthFill.rectTransform;
            var white = healthFill.sprite;

            // Bar sits 3.5 px above the health bar and stretches with it; a divider marks the two 25-point plates.
            _armorBack = MakeHudImage("ArmorBack", hr, white, new Color(0f, 0f, 0f, 0.45f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 3.5f), new Vector2(0f, 5f));
            armorFill = MakeHudImage("ArmorFill", hr, white, armorColor, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 3.5f), new Vector2(0f, 5f));
            armorFill.type = Image.Type.Filled;
            armorFill.fillMethod = Image.FillMethod.Horizontal;
            armorFill.fillAmount = 1f;
            MakeHudImage("ArmorPlateDivider", hr, white, new Color(0f, 0f, 0f, 0.85f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 3.5f), new Vector2(3f, 5f));

            if (healthText != null)
            {
                var ht = healthText.rectTransform;
                ht.anchoredPosition += new Vector2(0f, 8f); // make room for the armour bar
                armorText = Instantiate(healthText, ht); // clone first so the copy carries the same font/shadow and no icon
                armorText.name = "ArmorText";
                _armorIcon = MakeHudImage("ArmorIcon", ht, ShieldSprite(), armorColor, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(64f, 3f), new Vector2(14f, 17f));
                var at = armorText.rectTransform;
                at.anchorMin = at.anchorMax = Vector2.zero;
                at.pivot = Vector2.zero;
                at.sizeDelta = new Vector2(80f, 28f);
                at.anchoredPosition = new Vector2(82f, 0f);
                armorText.fontSize = healthText.fontSize * 0.74f;
                armorText.alignment = TextAlignmentOptions.BottomLeft;
                armorText.text = "50";
            }
        }

        private static Image MakeHudImage(string name, Transform parent, Sprite sprite, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Procedural plate/shield glyph (flat crown, tapered point, lighter core) so no font glyph is needed.</summary>
        private static Sprite ShieldSprite()
        {
            if (_shieldSprite != null) return _shieldSprite;
            const int W = 32, H = 38;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_ArmorShield" };
            var px = new Color32[W * H];
            float aa = 2f / W;
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W * 2f - 1f;
                float v = (y + 0.5f) / H * 2f - 1f;
                float half = v > 0.05f ? 0.86f : 0.86f * Mathf.Sqrt(Mathf.Clamp01((v + 1f) / 1.05f));
                float top = 0.9f - 0.08f * u * u;
                float d = Mathf.Max(Mathf.Abs(u) - half, v - top);
                float a = Mathf.Clamp01(0.5f - d / aa);
                float core = Mathf.Clamp01(0.5f - (d + 0.18f) / aa);
                byte g = (byte)Mathf.RoundToInt(Mathf.Lerp(165f, 255f, core));
                px[y * W + x] = new Color32(g, g, g, (byte)Mathf.RoundToInt(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _shieldSprite = Sprite.Create(tex, new Rect(0f, 0f, W, H), new Vector2(0.5f, 0.5f), 100f);
            return _shieldSprite;
        }

        private Image _burning;

        /// <summary>12-23: a small flame to the right of the health bar while the own clothes burn or smoulder. It breathes with the fire.</summary>
        private void UpdateBurning(bool alive)
        {
            float heat = alive ? LR2.FX.LR2BurnFx.Own : 0f;
            if (_burning == null)
            {
                if (heat <= 0.02f || healthFill == null) return;
                _burning = MakeHudImage("Burning", healthFill.rectTransform, HudIcons.FireSprite(), LR2UIKit.Accent, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), new Vector2(9f, 3f), new Vector2(20f, 20f));
                _burning.preserveAspect = true;
            }
            bool on = heat > 0.02f;
            if (_burning.enabled != on) _burning.enabled = on;
            if (!on) return;
            var c = LR2UIKit.Accent;
            c.a = Mathf.Clamp01(heat * 2.2f) * (0.80f + 0.20f * Mathf.Sin(Time.unscaledTime * 5.2f));
            _burning.color = c;
        }

        // 17: the frag icons jump when frags come in
        private int _fragsShown = -1;
        private float _fragPopAt = -10f;
        private SoldierController _fragOwner;
        private Combatant _fragPlayer;

        private void UpdateFragPop(float dt)
        {
            if (!LR2Tweaks.On("CrateCues")) return;
            if (_player != _fragPlayer) { _fragPlayer = _player; _fragOwner = _player != null ? _player.GetComponent<SoldierController>() : null; _fragsShown = -1; _fragPopAt = -10f; }
            int now = _fragOwner != null && !_fragOwner.IsDead ? _fragOwner.GrenadesLeft : -1;
            if (_fragsShown >= 0 && now > _fragsShown) { _fragPopAt = Time.unscaledTime; LR2Tweaks.Log("CrateCues", "frag icons " + _fragsShown + ">" + now); }
            _fragsShown = now;
            float t = (Time.unscaledTime - _fragPopAt) / 0.45f;
            float scale = t >= 0f && t < 1f ? 1f + 0.7f * (1f - t) * (1f - t) : 1f;
            for (int i = 0; i < _grenadeIcons.Length; i++)
                if (_grenadeIcons[i] != null && _grenadeIcons[i].rectTransform.localScale.x != scale) _grenadeIcons[i].rectTransform.localScale = Vector3.one * scale;
        }

        private void UpdateHealth(float dt)
        {
            UpdateFragPop(dt);
            var health = _player != null ? _player.Health : null;
            float n = health != null ? health.Normalized : 1f;
            bool alive = health != null && health.IsAlive;
            if (healthFill != null)
            {
                healthFill.fillAmount = Mathf.MoveTowards(healthFill.fillAmount, n, dt * 2.5f);
                var fill = n < 0.35f ? Enemy : Color.Lerp(Accent, Color.white, n);
                if (alive && health != null)
                {
                    var steel = new Color(0.62f, 0.72f, 0.80f, fill.a);
                    // 19: the bar glimmers while health comes back
                    if (health.IsRegenerating && LR2Tweaks.On("RegenShimmer")) fill = Color.Lerp(fill, Color.white, 0.30f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f)));
                    // 15: pale steel while spawn protection holds, and a flash when it stops a round
                    if (LR2Tweaks.On("ShieldCue"))
                    {
                        if (health.IsInvulnerable) fill = Color.Lerp(fill, steel, 0.55f + 0.2f * Mathf.Sin(Time.unscaledTime * 5f));
                        fill = Color.Lerp(fill, steel * 0.6f, Mathf.Clamp01(1f - (Time.unscaledTime - LR2Tweaks.ShieldHitAt) / 0.3f));
                    }
                }
                healthFill.color = fill;
            }
            if (healthText != null)
            {
                healthText.text = CachedNumber(Mathf.CeilToInt(n * 100f));
                healthText.color = alive && n < 0.35f
                    ? Color.Lerp(Enemy, Color.white, 0.25f + 0.25f * Mathf.Sin(Time.unscaledTime * 7f))
                    : Color.white;
            }

            UpdateArmor(health, alive, dt);
            UpdateBurning(alive);

            _damageFlash = Mathf.MoveTowards(_damageFlash, 0f, dt * 1.6f);
            float low = alive ? Mathf.Clamp01((0.55f - n) / 0.55f) : 0f;
            // B272: the red of the last hit leaves with the colours of the picture
            float dead = CombatPostFX.DeathVision;
            if (damageVignette != null)
                damageVignette.color = new Color(0.55f * (1f - dead), 0f, 0f, Mathf.Clamp01(_damageFlash * 0.75f * (1f - 0.6f * dead) + low * 0.55f));
            if (lowHealthOverlay != null)
            {
                float pulse = low > 0.4f ? (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.5f)) * low : 0f;
                lowHealthOverlay.color = new Color(0.4f, 0f, 0f, pulse * 0.35f);
            }
            if (alive && low > 0.45f && !(PainVoice.HitCueFixEnabled && health != null && health.IsRegenerating) && Time.unscaledTime >= _nextHeartbeat && !AudioListener.pause)
            {
                _nextHeartbeat = Time.unscaledTime + Mathf.Lerp(1.15f, 0.68f, low);
                PlayLowHealthHeartbeat(Mathf.Lerp(0.35f, 0.72f, low));
            }
        }

        private static AudioClip _heartbeatClip;

        private static void PlayLowHealthHeartbeat(float volume)
        {
            if (_heartbeatClip == null) _heartbeatClip = CreateHeartbeatClip();
            if (_heartbeatClip != null)
                LR2Audio.PlayClip(_heartbeatClip, Vector3.zero, volume, 1f, 1f, 500f, 0f, AudioCategory.Sfx, 40, 0f, null, true);
        }

        private static AudioClip CreateHeartbeatClip()
        {
            const int sr = 44100;
            const float dur = 0.46f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float lub = Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t * 22f) * Mathf.Sin(2f * Mathf.PI * 52f * t) * 0.78f;
                float t2 = t - 0.16f;
                float dub = t2 > 0f ? Mathf.Clamp01(t2 / 0.012f) * Mathf.Exp(-t2 * 26f) * Mathf.Sin(2f * Mathf.PI * 42f * t2) * 0.62f : 0f;
                lp += 0.14f * ((lub + dub) - lp);
                data[i] = Mathf.Clamp(lp * 0.90f, -0.88f, 0.88f);
            }
            var c = AudioClip.Create("LR2_LowHealthHeartbeat", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        // ------------------------------------------------------------------ grenade threat indicators
        private void BuildGrenadeIndicators()
        {
            EnsureGrenadeSprites();
            Transform parent = hudGroup != null ? hudGroup.transform : transform;
            var rootGo = new GameObject("[GrenadeIndicators]", typeof(RectTransform));
            rootGo.transform.SetParent(parent, false);
            _grenadeRoot = (RectTransform)rootGo.transform;
            _grenadeRoot.anchorMin = Vector2.zero;
            _grenadeRoot.anchorMax = Vector2.one;
            _grenadeRoot.offsetMin = Vector2.zero;
            _grenadeRoot.offsetMax = Vector2.zero;

            for (int i = 0; i < _grenadeSlots.Length; i++)
            {
                var slotGo = new GameObject("GrenadeSlot_" + i, typeof(RectTransform));
                slotGo.transform.SetParent(_grenadeRoot, false);
                var rt = (RectTransform)slotGo.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(56f, 56f);

                var disc = new GameObject("Disc", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                disc.transform.SetParent(rt, false);
                disc.rectTransform.anchorMin = disc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                disc.rectTransform.sizeDelta = new Vector2(44f, 44f);
                disc.sprite = _grenadeDiscSprite;
                disc.color = new Color(0.05f, 0.07f, 0.10f, 0.78f);
                disc.raycastTarget = false;

                var ring = new GameObject("FuseRing", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                ring.transform.SetParent(rt, false);
                ring.rectTransform.anchorMin = ring.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                ring.rectTransform.sizeDelta = new Vector2(46f, 46f);
                ring.sprite = _grenadeRingSprite;
                ring.type = Image.Type.Filled;
                ring.fillMethod = Image.FillMethod.Radial360;
                ring.fillOrigin = (int)Image.Origin360.Top;
                ring.fillClockwise = true;
                ring.raycastTarget = false;

                var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.transform.SetParent(rt, false);
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                icon.rectTransform.sizeDelta = new Vector2(24f, 24f);
                icon.sprite = _grenadeIconSprite;
                icon.raycastTarget = false;
                var iconOutline = icon.gameObject.AddComponent<Outline>();
                iconOutline.effectColor = new Color(0f, 0f, 0f, 0.78f);
                iconOutline.effectDistance = new Vector2(1.0f, -1.0f);

                var chev = new GameObject("Chevron", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                chev.transform.SetParent(rt, false);
                chev.rectTransform.anchorMin = chev.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                chev.rectTransform.sizeDelta = new Vector2(14f, 14f);
                chev.sprite = _grenadeChevronSprite;
                chev.raycastTarget = false;

                var lblGo = new GameObject("Dist", typeof(RectTransform));
                lblGo.transform.SetParent(rt, false);
                var lbl = lblGo.AddComponent<TextMeshProUGUI>();
                var lrt = (RectTransform)lblGo.transform;
                lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
                lrt.anchoredPosition = new Vector2(0f, -36f);
                lrt.sizeDelta = new Vector2(84f, 28f);
                if (_theme != null && _theme.bodyFont != null) lbl.font = _theme.bodyFont;
                lbl.fontSize = 22f;
                lbl.fontStyle = FontStyles.Bold;
                lbl.alignment = TextAlignmentOptions.Center;
                lbl.raycastTarget = false;
                lbl.text = "";
                var lo = lblGo.AddComponent<Outline>();
                lo.effectColor = new Color(0f, 0f, 0f, 0.85f);
                lo.effectDistance = new Vector2(1.0f, -1.0f);

                slotGo.SetActive(false);
                _grenadeSlots[i] = new GrenadeIndicatorSlot
                {
                    root = rt,
                    chevronRT = chev.rectTransform,
                    disc = disc,
                    ring = ring,
                    icon = icon,
                    chevron = chev,
                    distLabel = lbl
                };
            }
        }

        private void UpdateGrenadeIndicators()
        {
            if (_grenadeRoot == null) return;
            var active = LR2Grenade.Active;
            var mm = MatchManager.Instance;
            bool hide = !LR2Settings.GrenadeIndicator || MatchManager.IsAimLabActive || _soldier == null || _soldier.IsDead || (mm != null && mm.State == MatchState.Ended)
                        || LR2.World.KillcamDirector.IsPlaying || Time.timeScale < 0.01f || (hudGroup != null && hudGroup.alpha < 0.1f);
            if (hide || active == null || active.Count == 0)
            {
                ActiveGrenadeIndicatorCount = 0;
                for (int i = 0; i < _grenadeSlots.Length; i++)
                    if (_grenadeSlots[i]?.root != null && _grenadeSlots[i].root.gameObject.activeSelf)
                        _grenadeSlots[i].root.gameObject.SetActive(false);
                return;
            }

            Camera cam = _soldier.IsViewedFirstPerson && _soldier.ViewCamera != null
                ? _soldier.ViewCamera
                : Camera.main;
            if (cam == null)
            {
                ActiveGrenadeIndicatorCount = 0;
                for (int i = 0; i < _grenadeSlots.Length; i++)
                    if (_grenadeSlots[i]?.root != null && _grenadeSlots[i].root.gameObject.activeSelf)
                        _grenadeSlots[i].root.gameObject.SetActive(false);
                return;
            }

            var canvasRT = _grenadeRoot.parent as RectTransform;
            Vector2 canvasSize = canvasRT != null && canvasRT.rect.width > 10f
                ? canvasRT.rect.size
                : new Vector2(1920f, 1080f);
            Vector3 viewerPos = _player != null ? _player.ChestPosition : (_soldier.transform.position + Vector3.up * 1.32f);
            Vector3 camPos = cam.transform.position;

            int shown = 0;
            for (int i = 0; i < active.Count && shown < _grenadeSlots.Length; i++)
            {
                var g = active[i];
                if (g == null || g.IsExploded) continue;
                float dist = Vector3.Distance(viewerPos, g.transform.position);
                float maxRange = g.MaxBlastRadius + 3.5f;
                if (dist > maxRange) continue;

                var slot = _grenadeSlots[shown++];
                if (!slot.root.gameObject.activeSelf) slot.root.gameObject.SetActive(true);

                Vector3 vp = cam.WorldToViewportPoint(g.transform.position + Vector3.up * 0.14f);
                bool onScreen = vp.z > 0.12f && vp.x >= 0.08f && vp.x <= 0.92f && vp.y >= 0.10f && vp.y <= 0.90f;

                if (onScreen)
                {
                    slot.root.anchoredPosition = new Vector2((vp.x - 0.5f) * canvasSize.x, (vp.y - 0.5f) * canvasSize.y);
                    slot.chevron.enabled = false;
                }
                else
                {
                    Vector3 rel = cam.transform.InverseTransformDirection(g.transform.position - camPos);
                    Vector2 dir = new Vector2(rel.x, rel.y);
                    if (rel.z < 0f && dir.sqrMagnitude < 0.08f) dir = new Vector2(rel.x, -1f);
                    if (dir.sqrMagnitude < 1e-5f) dir = Vector2.down;
                    dir.Normalize();

                    float rx = Mathf.Min(235f, canvasSize.x * 0.19f);
                    float ry = Mathf.Min(185f, canvasSize.y * 0.23f);
                    slot.root.anchoredPosition = new Vector2(dir.x * rx, dir.y * ry);
                    slot.chevron.enabled = true;
                    slot.chevronRT.anchoredPosition = dir * 30f;
                    float angDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
                    slot.chevronRT.localRotation = Quaternion.Euler(0f, 0f, angDeg);
                }

                bool lethal = dist <= g.LethalRadius;
                float pulseHz = lethal ? Mathf.Lerp(14f, 7f, g.FuseFraction) : 4f;
                float pulse = 1f + (lethal ? 0.10f : 0.04f) * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseHz * Mathf.PI));
                slot.root.localScale = Vector3.one * (lethal ? 1.12f : 0.94f) * pulse;

                Color c = lethal ? new Color(1f, 0.16f, 0.16f, 1f) : new Color(1f, 0.70f, 0.14f, 0.96f);
                slot.icon.color = Color.Lerp(Color.white, c, lethal ? 0.72f : 0.45f);
                slot.ring.color = c;
                slot.ring.fillAmount = g.FuseFraction;
                slot.chevron.color = c;
                slot.disc.color = new Color(0.05f, 0.06f, 0.09f, lethal ? 0.86f : 0.74f);

                int dInt = Mathf.Max(1, Mathf.RoundToInt(dist));
                if (dInt != slot.lastDist)
                {
                    slot.lastDist = dInt;
                    slot.distLabel.text = $"{dInt}m";
                }
                slot.distLabel.color = lethal ? new Color(1f, 0.78f, 0.78f, 1f) : new Color(1f, 0.92f, 0.75f, 0.95f);
            }

            ActiveGrenadeIndicatorCount = shown;
            for (int i = shown; i < _grenadeSlots.Length; i++)
                if (_grenadeSlots[i]?.root != null && _grenadeSlots[i].root.gameObject.activeSelf)
                    _grenadeSlots[i].root.gameObject.SetActive(false);
        }

        private static void EnsureGrenadeSprites()
        {
            if (_grenadeIconSprite != null) return;
            const int S = 128;

            // Disc + outer dark rim
            var dTex = new Texture2D(S, S, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_GrenDisc" };
            var dPx = new Color32[S * S];
            // Thin circular fuse ring
            var rTex = new Texture2D(S, S, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_GrenRing" };
            var rPx = new Color32[S * S];
            // Minimalist crisp M67 frag grenade + spoon + ring silhouette
            var iTex = new Texture2D(S, S, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_GrenIcon" };
            var iPx = new Color32[S * S];
            // Sharp directional triangle chevron pointing +Y
            var cTex = new Texture2D(S, S, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_GrenChev" };
            var cPx = new Color32[S * S];

            float aa = 2.4f / S;
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S * 2f - 1f;
                float v = (y + 0.5f) / S * 2f - 1f;
                float dist = Mathf.Sqrt(u * u + v * v);

                float da = Mathf.Clamp01(0.5f - (dist - 0.92f) / aa);
                dPx[y * S + x] = new Color32(255, 255, 255, (byte)(da * 255f));

                float ra = Mathf.Clamp01(0.5f - (Mathf.Abs(dist - 0.86f) - 0.048f) / aa);
                rPx[y * S + x] = new Color32(255, 255, 255, (byte)(ra * 255f));

                // M67 silhouette: rounded egg body + neck cap + curved side spoon + top pin ring
                float body = Mathf.Sqrt((u / 0.44f) * (u / 0.44f) + ((v + 0.14f) / 0.52f) * ((v + 0.14f) / 0.52f)) - 1f;
                body *= 0.44f;
                float neck = Mathf.Max(Mathf.Abs(u) - 0.17f, Mathf.Abs(v - 0.42f) - 0.13f);
                float leverTop = Mathf.Max(Mathf.Abs(u - 0.14f) - 0.24f, Mathf.Abs(v - 0.56f) - 0.055f);
                float leverSide = Mathf.Max(Mathf.Abs(u - 0.44f + Mathf.Max(0f, (0.50f - v) * 0.12f)) - 0.055f, Mathf.Abs(v - 0.18f) - 0.38f);
                float ringOuter = Mathf.Abs(Mathf.Sqrt((u + 0.28f) * (u + 0.28f) + (v - 0.52f) * (v - 0.52f)) - 0.16f) - 0.036f;
                float bandCut = Mathf.Abs(v + 0.14f) - 0.025f;
                float grenSdf = Mathf.Min(Mathf.Min(body, neck), Mathf.Min(Mathf.Min(leverTop, leverSide), ringOuter));
                grenSdf = Mathf.Max(grenSdf, -bandCut);
                float ia = Mathf.Clamp01(0.5f - grenSdf / (aa * 0.9f));
                iPx[y * S + x] = new Color32(255, 255, 255, (byte)(ia * 255f));

                // Sharp pointing upward chevron (+Y)
                float chevY = (0.72f - v) * 0.55f;
                float chevBody = Mathf.Max(Mathf.Abs(u) - Mathf.Max(0f, chevY), Mathf.Max(-0.35f - v, v - 0.72f));
                float chevNotch = Mathf.Max(Mathf.Abs(u) - Mathf.Max(0f, (0.05f - v) * 0.85f), -0.45f - v);
                float ca = Mathf.Clamp01(0.5f - Mathf.Max(chevBody, -chevNotch) / aa);
                cPx[y * S + x] = new Color32(255, 255, 255, (byte)(ca * 255f));
            }

            dTex.SetPixels32(dPx); dTex.Apply(false, true);
            rTex.SetPixels32(rPx); rTex.Apply(false, true);
            iTex.SetPixels32(iPx); iTex.Apply(false, true);
            cTex.SetPixels32(cPx); cTex.Apply(false, true);

            _grenadeDiscSprite = Sprite.Create(dTex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _grenadeRingSprite = Sprite.Create(rTex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _grenadeIconSprite = Sprite.Create(iTex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _grenadeChevronSprite = Sprite.Create(cTex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
        }

        // ------------------------------------------------------------------ damage direction
        private void SpawnDamageIndicator(Vector3 source, bool armorOnly = false)
        {
            if (damageIndicatorTemplate == null || damageIndicatorRoot == null) return;
            Image img = null;
            foreach (var d in _damageIndicators)
                if (Time.unscaledTime - d.time > 2f) { img = d.img; break; }
            if (img == null)
            {
                img = Instantiate(damageIndicatorTemplate, damageIndicatorRoot);
                img.gameObject.SetActive(true);
            }
            _damageIndicators.RemoveAll(d => d.img == img);
            _damageIndicators.Add((img, source, Time.unscaledTime, armorOnly));
        }

        private void UpdateDamageIndicators()
        {
            if (_damageIndicators.Count == 0 || _soldier == null) return;
            if (PainVoice.HitCueFixEnabled && (LR2.World.KillcamDirector.IsPlaying || _soldier.IsDead))
            {
                foreach (var d in _damageIndicators)
                    if (d.img != null) d.img.color = Color.clear;
                return;
            }
            Vector3 fwd = _soldier.AimDirection;
            fwd.y = 0f;
            foreach (var d in _damageIndicators)
            {
                float age = Time.unscaledTime - d.time;
                Vector3 to = d.source - _soldier.transform.position;
                to.y = 0f;
                float angle = Vector3.SignedAngle(fwd, to, Vector3.up);
                d.img.rectTransform.localEulerAngles = new Vector3(0f, 0f, -angle);
                Color baseCol = d.armorOnly ? armorColor : new Color(0.9f, 0.08f, 0.05f, 1f);
                baseCol.a = Mathf.Clamp01(1f - age / 2f) * 0.85f;
                d.img.color = baseCol;
            }
        }

        // ------------------------------------------------------------------ kill feed / popups / medals
        private string ColoredName(Combatant c)
        {
            if (c == null) return "";
            Color col = c == _player ? Accent : TeamUtil.ColorFor(_player, c);
            return $"<color=#{ColorUtility.ToHtmlStringRGB(NameColor(col))}>{c.DisplayName}</color>";
        }

        /// <summary>
        /// The colour of a side for thin letters on a dark plate. The red and the blue of the marks give 3 to 1 there; mixed with a
        /// little white they keep their hue and reach 4.5 to 1.
        /// </summary>
        private static Color NameColor(Color col)
        {
            Color lin = col.linear;
            float light = 0.2126f * lin.r + 0.7152f * lin.g + 0.0722f * lin.b;
            const float Enough = 0.37f;
            return light >= Enough ? col : Color.Lerp(lin, Color.white, (Enough - light) / (1f - light)).gamma;
        }

        private void OnKilled(KillEvent e)
        {
            if (killFeedTemplate == null || killFeedRoot == null || e.victim == null) return;
            EnsureGrenadeSprites();
            Sprite causeIcon = HudIcons.KillCauseSprite(e.weaponName, e.type, _grenadeIconSprite);
            var t = Instantiate(killFeedTemplate, killFeedRoot);
            t.gameObject.SetActive(true);
            CanvasGroup cg = (t.gameObject.TryGetComponent<CanvasGroup>(out var hasCanvasGroup11) ? hasCanvasGroup11 : t.gameObject.AddComponent<CanvasGroup>());
            cg.interactable = false;
            cg.blocksRaycasts = false;
            if (causeIcon != null)
            {
                BuildKillFeedEntryWithIcon(t, e, causeIcon);
            }
            else
            {
                string weapon = string.IsNullOrEmpty(e.weaponName) ? "" : e.weaponName.ToUpperInvariant();
                string line = e.killer != null && e.killer != e.victim
                    ? $"{ColoredName(e.killer)}  <color=#C8C8C8><size=80%>[{weapon}]</size></color>{(e.headshot ? " <color=#FFD27A><size=75%>HEADSHOT</size></color>" : "")}  {ColoredName(e.victim)}"
                    : $"{ColoredName(e.victim)}  <color=#C8C8C8><size=80%>[{weapon}]</size></color>";
                BuildKillFeedEntryWithIcon(t, e, null, line);
            }
            t.transform.SetAsFirstSibling();
            _feed.Insert(0, (t, cg, Time.unscaledTime));
            if (_life != null) _life.OnFeedEntry(t.rectTransform, _player != null && e.killer == _player && e.victim != _player);
            // B256: a line too many fades out while it moves down; only a burst of kills cuts lines off at once
            bool fade = _life != null && _life.PlacesFeed;
            if (fade)
                for (int i = killFeedMax; i < _feed.Count; i++)
                {
                    var f = _feed[i];
                    float fadeFrom = Time.unscaledTime - (killFeedLifetime - 0.6f);
                    if (f.time > fadeFrom) _feed[i] = (f.text, f.group, fadeFrom);
                }
            while (_feed.Count > killFeedMax + (fade ? 3 : 0))
            {
                Destroy(_feed[_feed.Count - 1].text.gameObject);
                _feed.RemoveAt(_feed.Count - 1);
            }
        }

        private void BuildKillFeedEntryWithIcon(TMP_Text entry, KillEvent e, Sprite icon, string wordsOnly = null)
        {
            entry.text = "";
            float cursorX = 0f;
            var srcShadow = killFeedTemplate.GetComponent<Shadow>();

            // two very long names would reach into the compass: such a line gets smaller names (never under 18) instead of a cut
            float nameSize = killFeedTemplate.fontSize;
            if (wordsOnly == null && e.killer != null && e.killer != e.victim && compassRoot != null)
            {
                float names = killFeedTemplate.GetPreferredValues(e.killer.DisplayName).x + killFeedTemplate.GetPreferredValues(e.victim.DisplayName).x;
                float room = ((RectTransform)compassRoot.GetComponentInParent<Canvas>(true).transform).rect.width * 0.5f - compassWidth * 0.5f - 42f - 40f - (e.headshot ? 220f : 130f);
                if (names > room) nameSize = Mathf.Max(18f, Mathf.Floor(nameSize * room / names));
            }

            void AddSegment(string segName, string content, float size = 0f)
            {
                var seg = Instantiate(killFeedTemplate, entry.transform);
                seg.name = segName;
                seg.gameObject.SetActive(true);
                if (size > 0f) seg.fontSize = size;
                seg.text = content;
                seg.alignment = TextAlignmentOptions.Right;
                seg.textWrappingMode = TextWrappingModes.NoWrap;
                float w = Mathf.Ceil(seg.GetPreferredValues(content).x) + 4f;
                var rt = seg.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
                rt.pivot = new Vector2(1f, 0.5f);
                rt.anchoredPosition = new Vector2(cursorX, 0f);
                rt.sizeDelta = new Vector2(w, 30f);
                cursorX -= w;
            }

            void AddIconSegment()
            {
                const float targetH = 20f;
                const float maxW = 92f;
                float aspect = icon.rect.width / Mathf.Max(1f, icon.rect.height);
                float w = targetH * aspect;
                float h = targetH;
                if (w > maxW)
                {
                    w = maxW;
                    h = w / Mathf.Max(0.01f, aspect);
                }
                var img = MakeHudImage("WeaponIcon", entry.transform, icon, KillFeedIconColor,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(cursorX, 0f), new Vector2(w, h));
                if (srcShadow != null)
                {
                    var sh = img.gameObject.AddComponent<Shadow>();
                    sh.effectColor = srcShadow.effectColor;
                    sh.effectDistance = srcShadow.effectDistance;
                    sh.useGraphicAlpha = srcShadow.useGraphicAlpha;
                }
                cursorX -= w;
            }

            if (wordsOnly != null) AddSegment("Words", wordsOnly);
            else if (e.killer != null && e.killer != e.victim)
            {
                AddSegment("Victim", ColoredName(e.victim), nameSize);
                cursorX -= 10f;
                if (e.headshot)
                {
                    AddSegment("Headshot", "<color=#FFD27A><size=75%>HEADSHOT</size></color>");
                    cursorX -= 8f;
                }
                AddIconSegment();
                cursorX -= 10f;
                AddSegment("Killer", ColoredName(e.killer), nameSize);
            }
            else
            {
                AddIconSegment();
                cursorX -= 10f;
                AddSegment("Victim", ColoredName(e.victim));
            }
            // the line has to be read against a noon sky as well
            var plate = LR2UIPolish.Picture(entry.transform, "Plate", new Color(0.012f, 0.016f, 0.022f, 0.94f));
            plate.transform.SetAsFirstSibling();
            plate.rectTransform.anchorMin = plate.rectTransform.anchorMax = plate.rectTransform.pivot = new Vector2(1f, 0.5f);
            plate.rectTransform.anchoredPosition = new Vector2(8f, 0f);
            plate.rectTransform.sizeDelta = new Vector2(16f - cursorX, 31f);
        }

        private void UpdateFeed()
        {
            for (int i = _feed.Count - 1; i >= 0; i--)
            {
                float age = Time.unscaledTime - _feed[i].time;
                if (age > killFeedLifetime)
                {
                    Destroy(_feed[i].text.gameObject);
                    _feed.RemoveAt(i);
                    continue;
                }
                float alpha = Mathf.Clamp01((killFeedLifetime - age) / 0.6f);
                if (_feed[i].group != null) _feed[i].group.alpha = alpha;
                else _feed[i].text.alpha = alpha;
            }
        }

        private void OnScore(ScoreEvent e)
        {
            if (e.combatant != _player || _player == null || popupTemplate == null) return;
            AddPopup($"<color=#{ColorUtility.ToHtmlStringRGB(Accent)}>+{e.points}</color>  {e.reason}");
        }

        private void OnMedal(MedalEvent e)
        {
            if (e.combatant != _player || _player == null) return;
            _medalQueue.Enqueue(e.title);
            if (e.points > 0) AddPopup($"<color=#{ColorUtility.ToHtmlStringRGB(Accent)}>+{e.points}</color>  {e.title}");
        }

        private void AddPopup(string text)
        {
            if (popupTemplate == null || popupRoot == null) return;
            var t = Instantiate(popupTemplate, popupRoot);
            t.gameObject.SetActive(true);
            t.text = text;
            _popups.Add((t, Time.unscaledTime));
            if (_life != null) _life.OnPopup(t.rectTransform);
        }

        private void UpdatePopups()
        {
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                float age = Time.unscaledTime - _popups[i].time;
                if (age > 2.2f)
                {
                    Destroy(_popups[i].text.gameObject);
                    _popups.RemoveAt(i);
                    continue;
                }
                var t = _popups[i].text;
                t.alpha = age < 0.12f ? age / 0.12f : Mathf.Clamp01((2.2f - age) / 0.5f);
                int stackIndex = _popups.Count - 1 - i;
                t.rectTransform.anchoredPosition = new Vector2(0f, stackIndex * -30f + age * 6f);
            }

            if (medalText == null || medalGroup == null) return;
            if (GameMenuController.ScoreboardShown || GameMenuController.EndShown || IsFullMapOpen || LR2.World.KillcamDirector.IsPlaying) { medalGroup.alpha = 0f; return; } // the banner stood on the title of the score list
            float since = Time.unscaledTime - _medalShownAt;
            if (since > 1.9f && _medalQueue.Count > 0)
            {
                medalText.text = _medalQueue.Dequeue();
                _medalShownAt = Time.unscaledTime;
                since = 0f;
            }
            medalGroup.alpha = since < 0.15f ? since / 0.15f : Mathf.Clamp01((1.8f - since) / 0.4f);
            medalGroup.transform.localScale = Vector3.one * (since < 0.2f ? Mathf.Lerp(1.35f, 1f, since / 0.2f) : 1f);
        }

        // ------------------------------------------------------------------ match status / center text
        private void OnMatchState(MatchStateEvent e)
        {
            if (e.current == MatchState.Playing) _playingStartTime = Time.unscaledTime;
            ClearDetectionMarks(); // B331: marks never carry over a countdown, a restart or the end of a match
        }

        private void UpdateMatchStatus(float dt)
        {
            var mm = MatchManager.Instance;
            bool has = mm != null && mm.Settings != null;
            if (modeText != null)
            {
                string mode = has ? mm.Settings.displayName : null;
                if (mode != null && !_keptMode.Fits(0, mode)) _keptMode.Text = mode.ToUpperInvariant();
                modeText.text = !has ? "TRAINING" : mm.IsSuddenDeath ? "SUDDEN DEATH" : mode != null ? _keptMode.Text : "";
            }
            if (!has) return;
            float tr = Mathf.Max(0f, mm.State == MatchState.Countdown ? mm.Settings.timeLimitSeconds : mm.TimeRemaining);
            if (timerText != null)
            {
                int left = Mathf.FloorToInt(tr);
                if (!_keptTimer.Fits(left)) _keptTimer.Text = $"{left / 60}:{left % 60:00}";
                timerText.text = _keptTimer.Text;
                timerText.color = tr < 30f && mm.State == MatchState.Playing ? Enemy : Color.white;
            }
            int mine = mm.GetDisplayScore(_player);
            int theirs = mm.GetBestOpponentScore(_player);
            int limit = Mathf.Max(1, mm.ScoreLimit);
            if (myScoreText != null) myScoreText.text = CachedNumber(mine);
            if (enemyScoreText != null) enemyScoreText.text = CachedNumber(theirs);
            if (myScoreBar != null) myScoreBar.fillAmount = Mathf.MoveTowards(myScoreBar.fillAmount, (float)mine / limit, dt * 3.5f);
            if (enemyScoreBar != null) enemyScoreBar.fillAmount = Mathf.MoveTowards(enemyScoreBar.fillAmount, (float)theirs / limit, dt * 3.5f);
            // B88: set once per frame here only (a second, throttled writer made "15" and "FIRST TO 15" flicker, user 11-19)
            if (limitText != null)
            {
                if (mm.IsAimLabMode)
                {
                    bool hasScoreLimit = mm.Settings.scoreLimit > 0;
                    bool hasTimeLimit = mm.Settings.timeLimitSeconds > 0f;
                    if (!_keptLimit.Fits(limit * 4L + (hasScoreLimit ? 2 : 0) + (hasTimeLimit ? 1 : 0), "drones"))
                        _keptLimit.Text = hasScoreLimit && hasTimeLimit ? $"FIRST TO {limit} DRONES OR 0:00"
                            : hasScoreLimit ? $"FIRST TO {limit} DRONES" : "ENDS AT 0:00";
                }
                else
                {
                    if (!_keptLimit.Fits(limit)) _keptLimit.Text = $"FIRST TO {limit}";
                }
                limitText.text = _keptLimit.Text;
            }
            UpdateScoreLabels(mm);
        }

        private void UpdateCenter()
        {
            if (centerText == null) return;
            var mm = MatchManager.Instance;
            string main = "", sub = "";
            float size = 72f;
            if (mm != null && mm.State == MatchState.Countdown)
            {
                main = CachedNumber(Mathf.CeilToInt(mm.CountdownRemaining));
                sub = "MATCH STARTS IN";
            }
            else if (mm != null && mm.State == MatchState.Playing && Time.unscaledTime - _playingStartTime < 1.4f)
            {
                main = "FIGHT";
            }
            else if (_player != null && !_player.IsAlive && (mm == null || mm.State == MatchState.Playing))
            {
                var killer = _player.Health != null ? _player.Health.LastDamage.attacker : null;
                if (killer != null && killer != _player)
                {
                    if (!_keptKiller.Fits(0, killer.DisplayName)) _keptKiller.Text = $"KILLED BY {ColoredName(killer)}";
                    main = _keptKiller.Text;
                }
                else main = "YOU DIED";
                size = 46f;
                float r = mm != null ? mm.GetRespawnRemaining(_player) : 0f;
                int seconds = Mathf.CeilToInt(r);
                if (r > 0f && !_keptRespawn.Fits(seconds)) _keptRespawn.Text = $"RESPAWNING IN {seconds}";
                sub = r > 0f ? _keptRespawn.Text : "";
            }
            centerText.text = main;
            ShadeCenter(main, size);
            if (subText != null) subText.color = new Color(1f, 1f, 1f, 0.95f);
            if (centerText.fontSize != size) centerText.fontSize = size; // the name of a killer went across half of the view
            if (subText != null) subText.text = sub;
        }

        private Image _centerShade;
        private string _centerShaded = "";

        /// <summary>A soft dark strip behind KILLED BY and the countdown, as wide as the words. It is laid out only when they change.</summary>
        private void ShadeCenter(string main, float size)
        {
            if (ReferenceEquals(main, _centerShaded)) return;
            _centerShaded = main;
            bool on = main.Length > 0;
            if (_centerShade == null)
            {
                if (!on) return;
                _centerShade = LR2UIPolish.SoftPlate(centerText.transform.parent, Vector2.zero, Vector2.zero, 0.72f, keepEdge: true);
                _centerShade.name = "CenterShade";
                _centerShade.rectTransform.anchorMin = centerText.rectTransform.anchorMin;
                _centerShade.rectTransform.anchorMax = centerText.rectTransform.anchorMax;
                _centerShade.rectTransform.pivot = centerText.rectTransform.pivot;
            }
            _centerShade.enabled = on;
            if (!on) return;
            centerText.fontSize = size;
            _centerShade.rectTransform.anchoredPosition = centerText.rectTransform.anchoredPosition;
            _centerShade.rectTransform.sizeDelta = new Vector2(centerText.GetPreferredValues(main).x + 90f, size * 1.5f);
        }

        // ------------------------------------------------------------------ minimap / compass
        private Image GetIcon(int index)
        {
            while (_iconPool.Count <= index)
            {
                var img = Instantiate(minimapIconTemplate, minimapIconRoot);
                _iconPool.Add(img);
            }
            return _iconPool[index];
        }

        /// <summary>The nearest crate of ammo, or of grenades: a ready one before one that still fills up.</summary>
        private AmmoCrate NearestSupply(bool grenades)
        {
            AmmoCrate best = null;
            float bestAt = float.MaxValue;
            Vector3 me = _soldier.transform.position;
            for (int i = 0; i < AmmoCrate.All.Count; i++)
            {
                var c = AmmoCrate.All[i];
                if (c == null || c.IsGrenadeStation != grenades || !c.gameObject.activeInHierarchy) continue;
                Vector3 d = c.transform.position - me;
                float at = d.x * d.x + d.z * d.z + (c.IsReady ? 0f : 1e6f);
                if (at < bestAt) { bestAt = at; best = c; }
            }
            return best;
        }

        private void UpdateMinimap()
        {
            if (MatchManager.IsAimLabActive != _layoutAimLab) ApplyHudLayout();
            if (MatchManager.IsAimLabActive) return;
            var data = MinimapData.Current;
            // nobody to follow (the free camera): without a map in it the picture would be a white disc
            if (minimapImage != null) minimapImage.enabled = minimapImage.texture != null || _soldier != null && data != null && data.mapTexture != null;
            if (minimapRotator == null || _soldier == null) return;
            float yaw = _soldier.Yaw;
            Quaternion inv = ApplyMinimapTurn(yaw);   // B331 stage 3: heading up, or north up from the settings
            float scale = minimapRadius / Mathf.Max(5f, MinimapRangeMeters);

            if (data != null && minimapImage != null && data.mapTexture != null)
            {
                minimapImage.texture = data.mapTexture;
                Vector2 size = data.WorldSize * scale;
                minimapImage.rectTransform.sizeDelta = size;
                Vector2 uv = data.WorldToUV(_soldier.transform.position);
                minimapImage.rectTransform.anchoredPosition = new Vector2((0.5f - uv.x) * size.x, (0.5f - uv.y) * size.y);
            }

            if (minimapIconTemplate == null || minimapIconRoot == null) return;
            int used = 0;
            foreach (var c in Combatant.All)
            {
                if (c == null || c == _player || !c.IsAlive) continue;
                bool friendly = _player != null && !TeamUtil.AreHostile(_player, c);
                bool drone = c.Team == TeamId.Hostile;
                Vector3 offset = c.Position - _soldier.transform.position;
                float dist = new Vector2(offset.x, offset.z).magnitude;
                // B331 stage 2: an enemy no longer shows as a dot that follows it after a loud shot; its fire leaves
                // a mark where it was fired (DrawMinimapDetectionMarks). LastLoudShotTime stays for the bots' senses.
                bool visible = friendly || (drone && dist < 15f);
                if (!visible) continue;
                Vector3 local = inv * offset;
                float px = drone ? 9f : 13f;
                Vector2 p = PinToRim(new Vector2(local.x, local.z) * scale, px, out _);
                var icon = GetIcon(used++);
                icon.gameObject.SetActive(true);
                icon.rectTransform.anchoredPosition = p;
                // B331 stage 3: a team mate is an arrow turned to where they face; a drone stays a dot
                if (drone) SetGlyph(icon, MinimapGlyphs.Glyph.Dot, px, 0f, TeamUtil.DroneColor);
                else SetGlyph(icon, MinimapGlyphs.Glyph.MateArrow, px, MapFacing(c.transform.eulerAngles.y), TeamUtil.ColorFor(_player, c));
            }
            used = DrawMinimapDetectionMarks(used, scale, inv);
            // ammo and grenades on a dark plate; the nearest ammo that is ready is always on the map, as the grenade station is
            AmmoCrate nearAmmo = NearestSupply(grenades: false);
            for (int ac = 0; ac < AmmoCrate.All.Count; ac++)
            {
                var crate = AmmoCrate.All[ac];
                if (crate == null || !crate.gameObject.activeInHierarchy) continue;
                Vector3 aOff = crate.transform.position - _soldier.transform.position;
                Vector3 aLoc = inv * aOff;
                bool grenadeStation = crate.IsGrenadeStation;
                const float apx = 21f;
                Vector2 ap = PinToRim(new Vector2(aLoc.x, aLoc.z) * scale, apx, out bool apPinned);
                // B331: the one grenade station is always on the map, pinned to the rim when out of range.
                if (apPinned && !grenadeStation && crate != nearAmmo) continue;
                var plate = GetIcon(used++);
                plate.gameObject.SetActive(true);
                plate.rectTransform.anchoredPosition = ap;
                SetGlyph(plate, MinimapGlyphs.Glyph.Plate, apx, 0f, SupplyPlate);
                var icon = GetIcon(used++);
                icon.gameObject.SetActive(true);
                icon.rectTransform.anchoredPosition = ap;
                SetGlyph(icon, grenadeStation ? MinimapGlyphs.Glyph.Grenade : MinimapGlyphs.Glyph.Crate, 16f, 0f, SupplyColor(crate));
            }
            for (int wp = 0; wp < LR2WeaponPickup.All.Count; wp++)
            {
                var pk = LR2WeaponPickup.All[wp];
                if (pk == null || !pk.gameObject.activeInHierarchy) continue;
                Vector3 pLoc = inv * (pk.transform.position - _soldier.transform.position);
                const float ppx = 19f;
                Vector2 pp = PinToRim(new Vector2(pLoc.x, pLoc.z) * scale, ppx, out _);
                var plate = GetIcon(used++);
                plate.gameObject.SetActive(true);
                plate.rectTransform.anchoredPosition = pp;
                SetGlyph(plate, MinimapGlyphs.Glyph.Plate, ppx, 0f, SupplyPlate);
                var icon = GetIcon(used++);
                icon.gameObject.SetActive(true);
                icon.rectTransform.anchoredPosition = pp;
                SetGlyph(icon, MinimapGlyphs.Glyph.Crate, 14f, 0f, pk.IsReady ? Accent : StationCoolingColor);
            }
            for (int i = used; i < _iconPool.Count; i++) _iconPool[i].gameObject.SetActive(false);

            var flag = FlagZoneController.Instance;
            if (_flagMinimapIcon != null)
            {
                if (flag != null)
                {
                    Vector3 fOff = flag.ActiveFlagPosition - _soldier.transform.position;
                    Vector3 fLoc = inv * fOff;
                    Vector2 fp = PinToRim(new Vector2(fLoc.x, fLoc.z) * scale, 18f * 1.18f, out _);
                    _flagMinimapIcon.gameObject.SetActive(true);
                    _flagMinimapIcon.rectTransform.anchoredPosition = fp;
                    float pulse = 1f + 0.18f * Mathf.Sin(Time.unscaledTime * 5f);
                    _flagMinimapIcon.rectTransform.localScale = Vector3.one * pulse;
                    _flagMinimapIcon.color = flag.State == FlagZoneController.ZoneState.Contested
                        ? Accent
                        : (flag.Progress >= 0f ? Friendly : Enemy);
                }
                else
                {
                    _flagMinimapIcon.gameObject.SetActive(false);
                }
            }
        }

        private Transform[] _barRoots;
        private bool _barRootsHidden;

        /// <summary>The black bars of the killcam cut the score, the compass, the feed, the health and the ammo in two: these rest while it plays.</summary>
        private void HideBehindKillcamBars()
        {
            bool hide = LR2.World.KillcamDirector.IsPlaying;
            if (_barRoots == null || hide == _barRootsHidden) return;
            _barRootsHidden = hide;
            foreach (var r in _barRoots) if (r != null) r.localScale = hide ? Vector3.zero : Vector3.one;
        }

        private void BuildCompass()
        {
            if (compassTemplate == null || compassRoot == null) return;
            compassTemplate.gameObject.SetActive(false);
            // one dark strip as wide as the numbers, down to the marks of the grenades and the flag under them
            LR2UIPolish.SoftPlate(compassRoot, new Vector2(0f, -13f), new Vector2(compassWidth + 84f, 88f), 0.86f, keepEdge: true);
            string[] cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            for (int i = 0; i < 24; i++)
            {
                float angle = i * 15f;
                var t = Instantiate(compassTemplate, compassRoot);
                t.gameObject.SetActive(true);
                bool cardinal = i % 3 == 0;
                t.text = cardinal ? cardinals[i / 3] : angle.ToString("0");
                t.fontSize = cardinal ? compassTemplate.fontSize * 1.25f : Mathf.Max(18f, compassTemplate.fontSize * 0.8f);
                t.alpha = 1f;
                _compassLabels.Add((t, angle));
            }
        }

        private void UpdateCompass()
        {
            if (_compassLabels.Count == 0) return;
            float yaw = _soldier != null ? _soldier.Yaw : 0f;
            float half = compassFov * 0.5f;
            float lag = _life != null ? _life.CompassLagPx : 0f; // B243: strip trails a fast turn, at most a few degrees
            foreach (var (label, angle) in _compassLabels)
            {
                float rel = Mathf.DeltaAngle(yaw, angle);
                bool vis = Mathf.Abs(rel) < half;
                label.enabled = vis;
                if (!vis) continue;
                label.rectTransform.anchoredPosition = new Vector2(rel / half * compassWidth * 0.5f + lag, 0f);
                // B236: the fade goes to the canvas renderer. label.alpha builds the text again, for about ten labels in every frame of a turn.
                // Whole until close to the end of the strip: with the old slow fade a third of the numbers was too faint to read.
                label.canvasRenderer.SetAlpha(Mathf.Clamp01((1f - Mathf.Abs(rel) / half) * 16f));
            }

            UpdateCompassMarkTicks(yaw, half, lag);
            UpdateGrenadeStationCompassMark(yaw, half, lag);

            if (_flagCompassMarker != null)
            {
                var flag = FlagZoneController.Instance;
                if (flag != null && _soldier != null)
                {
                    Vector3 dir = flag.ActiveFlagPosition - _soldier.transform.position;
                    dir.y = 0f;
                    float flagYaw = LR2Math.DirectionToYawPitch(dir.sqrMagnitude > 0.01f ? dir : Vector3.forward).x;
                    float rel = Mathf.DeltaAngle(yaw, flagYaw);
                    bool vis = Mathf.Abs(rel) < half;
                    _flagCompassMarker.enabled = vis;
                    if (vis)
                    {
                        _flagCompassMarker.rectTransform.anchoredPosition = new Vector2(rel / half * compassWidth * 0.5f + lag, -18f);
                        int metres = Mathf.RoundToInt(dir.magnitude);
                        if (!_keptFlagMark.Fits(metres)) _keptFlagMark.Text = $"+ {metres}m";
                        _flagCompassMarker.text = _keptFlagMark.Text;
                        _flagCompassMarker.color = flag.State == FlagZoneController.ZoneState.Contested ? Accent : new Color(0.28f, 0.85f, 1f, 1f);
                    }
                }
                else
                {
                    _flagCompassMarker.enabled = false;
                }
            }
        }

        /// <summary>B331: "FRAG 23m" under the compass toward the grenade station; grey with the seconds left while it recharges.</summary>
        private void UpdateGrenadeStationCompassMark(float yaw, float half, float lag)
        {
            AmmoCrate station = null;
            for (int i = 0; i < AmmoCrate.All.Count; i++)
            {
                var c = AmmoCrate.All[i];
                if (c != null && c.IsGrenadeStation && c.gameObject.activeInHierarchy) { station = c; break; }
            }
            if (station == null || _soldier == null || compassRoot == null)
            {
                if (_grenadeCompassMarker != null) _grenadeCompassMarker.enabled = false;
                return;
            }
            if (_grenadeCompassMarker == null)
            {
                var t = new GameObject("GrenadeStationCompassMarker").AddComponent<TextMeshProUGUI>();
                t.transform.SetParent(compassRoot, false);
                if (_compassLabels.Count > 0 && _compassLabels[0].Item1 != null) t.font = _compassLabels[0].Item1.font;
                if (_theme != null && _theme.bodyFont != null) t.font = _theme.bodyFont;
                LR2UIPolish.OnScene(t);
                t.fontSize = 18f;
                t.alignment = TextAlignmentOptions.Center;
                t.rectTransform.sizeDelta = new Vector2(150f, 26f);
                t.raycastTarget = false;
                _grenadeCompassMarker = t;
            }
            Vector3 dir = station.transform.position - _soldier.transform.position;
            dir.y = 0f;
            float sYaw = LR2Math.DirectionToYawPitch(dir.sqrMagnitude > 0.01f ? dir : Vector3.forward).x;
            float rel = Mathf.DeltaAngle(yaw, sYaw);
            bool vis = Mathf.Abs(rel) < half;
            _grenadeCompassMarker.enabled = vis;
            if (!vis) return;
            _grenadeCompassMarker.rectTransform.anchoredPosition = new Vector2(rel / half * compassWidth * 0.5f + lag, -34f);
            if (station.IsReady)
            {
                int metres = Mathf.RoundToInt(dir.magnitude);
                if (!_keptFragMark.Fits(metres, "m")) _keptFragMark.Text = $"FRAG {metres}m";
                _grenadeCompassMarker.text = _keptFragMark.Text;
                _grenadeCompassMarker.color = GrenadeStationColor;
            }
            else
            {
                int seconds = Mathf.CeilToInt(station.CooldownLeft01 * station.Cooldown);
                if (!_keptFragMark.Fits(seconds, "s")) _keptFragMark.Text = $"FRAG {seconds}s";
                _grenadeCompassMarker.text = _keptFragMark.Text;
                _grenadeCompassMarker.color = StationCoolingColor;
            }
        }

        // ------------------------------------------------------------------ BF6 Flag Zone Capture HUD
        private void BuildFlagHud()
        {
            Transform parent = hudGroup != null ? hudGroup.transform : transform;
            var root = new GameObject("BF6FlagCaptureHUD");
            root.transform.SetParent(parent, false);
            var rt = root.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -124f);
            rt.sizeDelta = new Vector2(480f, 74f);
            _flagHudGroup = root.AddComponent<CanvasGroup>();
            _flagHudGroup.alpha = 0f;
            _flagHudGroup.interactable = false;
            _flagHudGroup.blocksRaycasts = false;

            var bg = root.AddComponent<Image>();
            bg.color = new Color(0.03f, 0.035f, 0.045f, 0.86f);

            var titleGo = new GameObject("Title").AddComponent<TextMeshProUGUI>();
            titleGo.transform.SetParent(root.transform, false);
            if (_theme != null && _theme.headingFont != null) titleGo.font = _theme.headingFont;
            titleGo.fontSize = 22f;
            titleGo.alignment = TextAlignmentOptions.Center;
            titleGo.color = Color.white;
            var tRt = titleGo.rectTransform;
            tRt.anchorMin = new Vector2(0f, 0.52f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.offsetMin = tRt.offsetMax = Vector2.zero;
            _flagTitleText = titleGo;

            var barBg = new GameObject("BarBg").AddComponent<Image>();
            barBg.transform.SetParent(root.transform, false);
            barBg.color = new Color(0.14f, 0.16f, 0.2f, 0.9f);
            var bRt = barBg.rectTransform;
            bRt.anchorMin = new Vector2(0.08f, 0.34f);
            bRt.anchorMax = new Vector2(0.92f, 0.48f);
            bRt.offsetMin = bRt.offsetMax = Vector2.zero;

            var fImg = new GameObject("FillFriendly").AddComponent<Image>();
            fImg.transform.SetParent(barBg.transform, false);
            fImg.color = new Color(0.18f, 0.78f, 1f, 0.96f);
            fImg.type = Image.Type.Filled;
            fImg.fillMethod = Image.FillMethod.Horizontal;
            fImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            var fRt = fImg.rectTransform;
            fRt.anchorMin = new Vector2(0.5f, 0f);
            fRt.anchorMax = new Vector2(1f, 1f);
            fRt.offsetMin = fRt.offsetMax = Vector2.zero;
            _flagFillFriendly = fImg;

            var hImg = new GameObject("FillHostile").AddComponent<Image>();
            hImg.transform.SetParent(barBg.transform, false);
            hImg.color = new Color(0.96f, 0.34f, 0.2f, 0.96f);
            hImg.type = Image.Type.Filled;
            hImg.fillMethod = Image.FillMethod.Horizontal;
            hImg.fillOrigin = (int)Image.OriginHorizontal.Right;
            var hRt = hImg.rectTransform;
            hRt.anchorMin = new Vector2(0f, 0f);
            hRt.anchorMax = new Vector2(0.5f, 1f);
            hRt.offsetMin = hRt.offsetMax = Vector2.zero;
            _flagFillHostile = hImg;

            var subGo = new GameObject("Sub").AddComponent<TextMeshProUGUI>();
            subGo.transform.SetParent(root.transform, false);
            if (_theme != null && _theme.bodyFont != null) subGo.font = _theme.bodyFont;
            subGo.fontSize = 18f;
            subGo.alignment = TextAlignmentOptions.Center;
            subGo.color = new Color(1f, 1f, 1f, 0.9f);
            var sRt = subGo.rectTransform;
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(1f, 0.34f);
            sRt.offsetMin = sRt.offsetMax = Vector2.zero;
            _flagSubText = subGo;

            if (compassRoot != null)
            {
                var cGo = new GameObject("FlagCompassMarker").AddComponent<TextMeshProUGUI>();
                cGo.transform.SetParent(compassRoot, false);
                if (_theme != null && _theme.headingFont != null) cGo.font = _theme.headingFont;
                cGo.fontSize = 18f;
                cGo.alignment = TextAlignmentOptions.Center;
                cGo.enabled = false;
                cGo.rectTransform.sizeDelta = new Vector2(100f, 24f);
                _flagCompassMarker = cGo;
            }

            if (minimapIconRoot != null && minimapIconTemplate != null)
            {
                _flagMinimapIcon = Instantiate(minimapIconTemplate, minimapIconRoot);
                _flagMinimapIcon.name = "MinimapFlagIcon";
                SetGlyph(_flagMinimapIcon, MinimapGlyphs.Glyph.Flag, 18f, 0f, Accent); // B331 stage 3: a flag, not a diamond (diamonds are enemy news)
                _flagMinimapIcon.gameObject.SetActive(false);
            }
        }

        private void UpdateFlagZoneHud(float dt)
        {
            if (_flagHudGroup == null) return;
            var flag = FlagZoneController.Instance;
            var mm = MatchManager.Instance;
            bool show = flag != null && mm != null && mm.State != MatchState.Ended;
            _flagHudGroup.alpha = Mathf.MoveTowards(_flagHudGroup.alpha, show ? 1f : 0f, dt * 6f);
            if (!show) return;

            float prog = flag.Progress;
            if (_flagFillFriendly != null) _flagFillFriendly.fillAmount = Mathf.Clamp01(prog);
            if (_flagFillHostile != null) _flagFillHostile.fillAmount = Mathf.Clamp01(-prog);

            bool inside = flag.LocalPlayerInside, core = flag.LocalPlayerDistance <= flag.CoreRadius;
            int amount = Mathf.FloorToInt((inside ? flag.LocalPlayerSpeedMult * 10f : flag.LocalPlayerDistance) + 0.5f);
            if (!_keptFlagNote.Fits(amount, inside ? core ? "core" : "perimeter" : "away"))
                _keptFlagNote.Text = !inside ? $"{amount}m AWAY"
                    : core ? $"CORE {amount * 0.1f:0.0}x FAST" : $"PERIMETER {amount * 0.1f:0.0}x";
            string multNote = _keptFlagNote.Text;

            string stateStr = flag.State switch
            {
                FlagZoneController.ZoneState.Contested => "CONTESTED — GET CLOSER!",
                FlagZoneController.ZoneState.Capturing => multNote,     // set in brackets below, only when it changed
                FlagZoneController.ZoneState.Losing => "ENEMY CAPTURING",
                _ => multNote
            };

            if (_flagTitleText != null)
            {
                string sector = flag.ActiveSectorName;
                if (!_keptFlagTitle.Fits(0, sector)) _keptFlagTitle.Text = $"TOWER // {sector.ToUpperInvariant()}";
                _flagTitleText.text = _keptFlagTitle.Text;
                _flagTitleText.color = flag.State == FlagZoneController.ZoneState.Contested ? Accent : Color.white;
            }
            if (_flagSubText != null)
            {
                int next = Mathf.CeilToInt(flag.RotationRemaining);
                bool capturing = flag.State == FlagZoneController.ZoneState.Capturing;
                if (!_keptFlagSub.Fits(next * 2L + (capturing ? 1 : 0), stateStr))
                    _keptFlagSub.Text = $"{(capturing ? $"CAPTURING  ({stateStr})" : stateStr)}   |   NEXT ROTATION {next}s";
                _flagSubText.text = _keptFlagSub.Text;
            }
        }

        // ------------------------------------------------------------------ misc
        private void UpdateMisc(float dt)
        {
            if (fpsText != null)
            {
                fpsText.enabled = LR2Settings.ShowFps;
                _fpsFrames++;
                _fpsTimer += dt;
                if (_fpsTimer >= 0.5f)
                {
                    int fps = Mathf.RoundToInt(_fpsFrames / _fpsTimer);
                    fpsText.text = LR2FramePresenter.IsShowing && LR2FramePresenter.Stats.shownFps > 1
                        ? $"{LR2FramePresenter.Stats.shownFps:0} FPS ({fps} RENDERED)" : $"{fps} FPS";
                    fpsText.color = fps >= 58 ? new Color(0.85f, 0.9f, 0.85f, 0.72f) : fps >= 30 ? Accent : Enemy;
                    _fpsFrames = 0;
                    _fpsTimer = 0f;
                }
            }
            if (bodycamOverlay != null)
            {
                bodycamOverlay.enabled = false; // REC overlay removed (user request)
            }
            HideBehindKillcamBars();
            if (hudGroup != null)
            {
                var mm = MatchManager.Instance;
                // 12-11: the side-by-side Turing view draws its own two panes; the player HUD stays hidden
                bool panes = LR2.Game.SideBySideView.Instance != null;
                float target = (mm != null && mm.State == MatchState.Ended) || panes ? 0f : 1f;
                // the pause menu stood on top of the score, the chat and the crosshair
                bool paused = _menus != null && _menus.IsPaused;
                hudGroup.alpha = panes || paused ? 0f : _hudPaused ? target : Mathf.MoveTowards(hudGroup.alpha, target, dt * 3f);
                _hudPaused = paused;
            }
        }
    }
}
