using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// Tactile Battlefield/MW-inspired hit feedback for the local player and killcam replays:
    /// - thick outlined X hitmarker (white = body, orange = headshot, red = kill);
    /// - kill skull badge (gold rim on headshot kills);
    /// - rugged layered acoustics mixing real MW2019 hit/flesh/headshot/kill SFX over deep procedural punch;
    /// - <see cref="ShowReplayHit"/> keeps working cleanly during killcam replays even when the HUD is hidden.
    /// </summary>
    public class HitFeedbackHUD : MonoBehaviour
    {
        public static HitFeedbackHUD Instance { get; private set; }
        private static HitFeedbackHUD _replayOverlay;

        [Header("Hitmarker")]
        public float armLength = 19f;
        public float armThickness = 5.2f;
        public float armGap = 10f;
        public float holdTime = 0.14f;
        public float fadeTime = 0.24f;
        public Color bodyColor = new Color(1f, 1f, 1f, 1f);
        public Color headColor = new Color(1f, 0.70f, 0.10f, 1f);
        public Color killColor = new Color(1f, 0.14f, 0.10f, 1f);

        [Header("Kill marker")]
        public float skullSize = 56f;
        public float skullHold = 0.68f;
        public float skullFade = 0.34f;
        [Tooltip("Tint of the elimination skull for a body kill (user 12-11: reddish orange, so it reads apart from the headshot skull).")]
        public Color skullKillColor = new Color(1f, 0.36f, 0.10f, 1f);     // #FF5C1A
        [Tooltip("Tint of the elimination skull for a headshot kill (user 12-11: blood red).")]
        public Color skullHeadColor = new Color(0.72f, 0.02f, 0.04f, 1f);  // ~#B8050A
        public enum HeadshotBadgeStyle { CrackedSkull, TargetSkull, Wings }
        [Tooltip("Art of the headshot-kill badge: CrackedSkull (skull split by jagged cracks with a missing shard), TargetSkull (reticle ring and crosshair ticks over the skull) or Wings (the old gold chevron wings). All keep the gold rim.")]
        public HeadshotBadgeStyle headshotBadgeStyle = HeadshotBadgeStyle.CrackedSkull;

        [Header("Audio")]
        [Range(0f, 1.5f)] public float volume = 1.08f;

        private RectTransform _root, _centerRoot, _xRoot, _skullRT, _hitPipRT, _zoneRT, _ringRT, _flareRT;
        private RectTransform _diamondRT, _thinRing1RT, _thinRing2RT, _shieldLRT, _shieldRRT, _wingLRT, _wingRRT;
        private readonly Image[] _arms = new Image[4];
        private readonly Image[] _outerArms = new Image[4];
        private Image _skull, _skullRim, _skullGlow, _hitPip, _shockRing, _impactFlare, _edgeFlash;
        private Image _diamond, _thinRing1, _thinRing2, _shieldL, _shieldR, _wingL, _wingR;
        private Image _skullTarget;
        private TMP_Text _zoneLabel;
        [Tooltip("Micro hit recoil amplitude (Classic Bold scales larger; Sleek Vector stays ultra-tight).")]
        [SerializeField, Range(0f, 14f)] private float vibrationPixels = 7.2f;
        private float _hitTime = -10f, _killTime = -10f, _armorBreakTime = -10f, _pipTime = -10f, _edgeTime = -10f;
        private float _edgeDuration = 0.18f, _edgePeakAlpha = 0f;
        private Color _color, _outerColor, _edgeColor, _armorBreakColor;
        private float _scale = 1f, _thick = 1f;
        private int _streak;
        private bool _headKill, _lastHead, _lastKilled, _lastArmorHit, _lastArmorBroke;
        private Combatant _player;
        private bool _isReplayOverlay;
        private Vector3 _lastHitWorld;
        private bool _hasWorldPoint;
        private string _lastZoneText = "";
        private bool _settled;

        private struct DamagePopup
        {
            public RectTransform rt;
            public TextMeshProUGUI tmp;
            public Vector3 worldPos;
            public Vector2 velPx;
            public Color color;
            public float startTime;
            public float duration;
            public float baseScale;
        }

        private const int DamagePopupPoolSize = 16;
        private readonly DamagePopup[] _dmgPopups = new DamagePopup[DamagePopupPoolSize];
        private int _dmgPopupCursor;

        public static bool HasZoneIndicator => true;
        public string LastZoneText => _lastZoneText;
        public int ActiveDamagePopupCount { get; private set; }
        public bool IsShowingWorldImpactPip => _hasWorldPoint && (Time.unscaledTime - _pipTime) < 0.36f;

        private static SurfaceLibrary _surfaceLib;
        private static AudioClip _bodyPunch, _headCrack, _killSlam, _killStamp, _targetArmorBreak, _selfArmorBreak;
        private static AudioClip _headTone, _killSub, _killTail, _killTailLong;   // B293 A3, A4
        public static bool HasDistinctArmorBreakClips
        {
            get
            {
                EnsureClips();
                return _targetArmorBreak != null && _selfArmorBreak != null && _targetArmorBreak != _selfArmorBreak;
            }
        }
        public static int SelfArmorBreakCount { get; private set; }
        public static int TargetArmorBreakCount { get; private set; }
        /// <summary>Armour-hit tint for the hitmarker arms (cool steel blue, Warzone-style).</summary>
        public Color armorColor = new Color(0.56f, 0.84f, 1f, 1f);
        private static Sprite _skullSprite, _skullRimSprite, _pipSprite, _ringSprite, _flareSprite, _edgeSprite;
        private static Sprite _dartSprite, _diamondSprite, _thinRingSprite, _shieldLeftSprite, _shieldRightSprite, _wingSprite;
        private static Sprite _skullCrackedSprite, _skullTargetSprite;

        public static HitFeedbackHUD Create(Transform parent)
        {
            var go = new GameObject("HitFeedback", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.AddComponent<HitFeedbackHUD>();
        }

        /// <summary>
        /// Triggers hitmarker visuals and rugged impact/kill sounds from killcam replays even when main HUD is hidden.
        /// </summary>
        public static void ShowReplayHit(bool headshot, bool kill, Vector3 worldPoint = default, bool armorHit = false, bool armorBroke = false, float damage = 0f)
        {
            HitFeedbackHUD target = Instance;
            if (target == null || !IsVisibleForReplay(target.transform))
                target = EnsureReplayOverlay();
            if (target == null) return;
            target.TriggerFeedback(headshot, kill, worldPoint, HitZone.Generic, armorHit, armorBroke, damage);
        }

        private static bool IsVisibleForReplay(Transform t)
        {
            if (t == null || !t.gameObject.activeInHierarchy) return false;
            for (Transform p = t; p != null; p = p.parent)
            {
                var cg = p.GetComponent<CanvasGroup>();
                if (cg != null && cg.alpha < 0.85f) return false;
                var cv = p.GetComponent<Canvas>();
                if (cv != null && !cv.enabled) return false;
            }
            return true;
        }

        private static HitFeedbackHUD EnsureReplayOverlay()
        {
            if (_replayOverlay != null && _replayOverlay.gameObject.activeInHierarchy) return _replayOverlay;
            var rootGo = new GameObject("[LR2 ReplayHitFeedback]", typeof(RectTransform));
            var canvas = rootGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 25;
            var scaler = rootGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;   // B224: 1920 x 1080 units always fit, also on an ultrawide screen

            var hf = Create(rootGo.transform);
            hf._isReplayOverlay = true;
            _replayOverlay = hf;
            return _replayOverlay;
        }

        private void Awake()
        {
            _root = (RectTransform)transform;
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.pivot = new Vector2(0.5f, 0.5f);
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;

            if (_skullSprite == null) BuildSkullSprites();

            // Full-screen peripheral edge confirm flash (center 72% stays completely clear so aim is never obscured).
            var edgeGo = new GameObject("EdgeFlash", typeof(RectTransform), typeof(Image));
            edgeGo.transform.SetParent(_root, false);
            var edgeRT = (RectTransform)edgeGo.transform;
            edgeRT.anchorMin = Vector2.zero;
            edgeRT.anchorMax = Vector2.one;
            edgeRT.offsetMin = Vector2.zero;
            edgeRT.offsetMax = Vector2.zero;
            _edgeFlash = edgeGo.GetComponent<Image>();
            _edgeFlash.sprite = _edgeSprite;
            _edgeFlash.raycastTarget = false;
            _edgeFlash.color = new Color(1f, 0.2f, 0.12f, 0f);

            _centerRoot = NewRect("Center", _root, Vector2.zero);
            _centerRoot.sizeDelta = new Vector2(260f, 260f);

            _flareRT = NewRect("ImpactFlare", _centerRoot, Vector2.zero);
            _flareRT.sizeDelta = new Vector2(54f, 54f);
            _impactFlare = _flareRT.gameObject.AddComponent<Image>();
            _impactFlare.sprite = _flareSprite;
            _impactFlare.raycastTarget = false;
            _impactFlare.color = new Color(1f, 1f, 1f, 0f);

            _ringRT = NewRect("ShockRing", _centerRoot, Vector2.zero);
            _ringRT.sizeDelta = new Vector2(80f, 80f);
            _shockRing = _ringRT.gameObject.AddComponent<Image>();
            _shockRing.sprite = _ringSprite;
            _shockRing.raycastTarget = false;
            _shockRing.color = new Color(1f, 1f, 1f, 0f);

            _thinRing1RT = NewRect("ThinRing1", _centerRoot, Vector2.zero);
            _thinRing1RT.sizeDelta = new Vector2(64f, 64f);
            _thinRing1 = _thinRing1RT.gameObject.AddComponent<Image>();
            _thinRing1.sprite = _thinRingSprite;
            _thinRing1.raycastTarget = false;
            _thinRing1.color = new Color(1f, 1f, 1f, 0f);
            AddCrispOutline(_thinRing1.gameObject, 0.88f, 1.5f);

            _thinRing2RT = NewRect("ThinRing2", _centerRoot, Vector2.zero);
            _thinRing2RT.sizeDelta = new Vector2(88f, 88f);
            _thinRing2 = _thinRing2RT.gameObject.AddComponent<Image>();
            _thinRing2.sprite = _thinRingSprite;
            _thinRing2.raycastTarget = false;
            _thinRing2.color = new Color(1f, 1f, 1f, 0f);
            AddCrispOutline(_thinRing2.gameObject, 0.88f, 1.5f);

            _diamondRT = NewRect("HeadDiamond", _centerRoot, Vector2.zero);
            _diamondRT.sizeDelta = new Vector2(44f, 44f);
            _diamond = _diamondRT.gameObject.AddComponent<Image>();
            _diamond.sprite = _diamondSprite;
            _diamond.raycastTarget = false;
            _diamond.color = new Color(1f, 1f, 1f, 0f);
            AddCrispOutline(_diamond.gameObject, 0.88f, 1.5f);

            _shieldLRT = NewRect("ShieldLeft", _centerRoot, Vector2.zero);
            _shieldLRT.sizeDelta = new Vector2(34f, 42f);
            _shieldL = _shieldLRT.gameObject.AddComponent<Image>();
            _shieldL.sprite = _shieldLeftSprite;
            _shieldL.raycastTarget = false;
            _shieldL.color = new Color(1f, 1f, 1f, 0f);
            AddCrispOutline(_shieldL.gameObject, 0.88f, 1.5f);

            _shieldRRT = NewRect("ShieldRight", _centerRoot, Vector2.zero);
            _shieldRRT.sizeDelta = new Vector2(34f, 42f);
            _shieldR = _shieldRRT.gameObject.AddComponent<Image>();
            _shieldR.sprite = _shieldRightSprite;
            _shieldR.raycastTarget = false;
            _shieldR.color = new Color(1f, 1f, 1f, 0f);
            AddCrispOutline(_shieldR.gameObject, 0.88f, 1.5f);

            _xRoot = NewRect("X", _centerRoot, Vector2.zero);
            for (int i = 0; i < 4; i++)
            {
                var outer = NewRect("OuterArm" + i, _xRoot, Vector2.zero);
                var oImg = outer.gameObject.AddComponent<Image>();
                oImg.raycastTarget = false;
                AddCrispOutline(outer.gameObject, 0.92f, 1.6f);
                _outerArms[i] = oImg;
            }
            for (int i = 0; i < 4; i++)
            {
                var arm = NewRect("Arm" + i, _xRoot, Vector2.zero);
                var img = arm.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                AddCrispOutline(arm.gameObject, 0.92f, 1.6f);
                _arms[i] = img;
            }

            _skullRT = NewRect("KillMarker", _centerRoot, Vector2.zero);
            _skullRT.sizeDelta = new Vector2(skullSize, skullSize);
            _skullGlow = NewRect("Glow", _skullRT, Vector2.zero).gameObject.AddComponent<Image>();
            _skullGlow.rectTransform.sizeDelta = new Vector2(skullSize, skullSize) * 1.9f;
            _skullGlow.sprite = _flareSprite;
            _skullGlow.raycastTarget = false;
            _skullRim = NewRect("Rim", _skullRT, Vector2.zero).gameObject.AddComponent<Image>();
            _skullRim.rectTransform.sizeDelta = new Vector2(skullSize, skullSize) * 1.32f;
            _skullRim.sprite = _skullRimSprite;
            _skullRim.raycastTarget = false;
            _wingLRT = NewRect("WingLeft", _skullRT, new Vector2(-34f, 1f));
            _wingLRT.sizeDelta = new Vector2(34f, 24f);
            _wingLRT.localScale = new Vector3(-1f, 1f, 1f);
            _wingL = _wingLRT.gameObject.AddComponent<Image>();
            _wingL.sprite = _wingSprite;
            _wingL.raycastTarget = false;
            _wingL.color = new Color(1f, 0.8f, 0.2f, 0f);
            AddCrispOutline(_wingL.gameObject, 0.88f, 1.5f);
            _wingRRT = NewRect("WingRight", _skullRT, new Vector2(34f, 1f));
            _wingRRT.sizeDelta = new Vector2(34f, 24f);
            _wingR = _wingRRT.gameObject.AddComponent<Image>();
            _wingR.sprite = _wingSprite;
            _wingR.raycastTarget = false;
            _wingR.color = new Color(1f, 0.8f, 0.2f, 0f);
            AddCrispOutline(_wingR.gameObject, 0.88f, 1.5f);
            _skull = NewRect("Skull", _skullRT, Vector2.zero).gameObject.AddComponent<Image>();
            _skull.rectTransform.sizeDelta = new Vector2(skullSize, skullSize);
            _skull.sprite = _skullSprite;
            _skull.raycastTarget = false;
            AddCrispOutline(_skull.gameObject, 0.90f, 1.6f);
            _skullTarget = NewRect("HeadshotTarget", _skullRT, Vector2.zero).gameObject.AddComponent<Image>();
            _skullTarget.rectTransform.sizeDelta = new Vector2(skullSize, skullSize) * 1.16f;
            _skullTarget.sprite = _skullTargetSprite;
            _skullTarget.raycastTarget = false;
            _skullTarget.color = new Color(1f, 0.78f, 0.18f, 0f);
            AddCrispOutline(_skullTarget.gameObject, 0.80f, 1.2f);

            SetAlpha(0f, 0f);
            _hitPipRT = NewRect("WorldHitPip", _centerRoot, Vector2.zero);
            _hitPipRT.sizeDelta = new Vector2(22f, 22f);
            _hitPip = _hitPipRT.gameObject.AddComponent<Image>();
            _hitPip.sprite = _pipSprite;
            _hitPip.raycastTarget = false;
            _hitPip.color = new Color(1f, 1f, 1f, 0f);

            _zoneRT = NewRect("HitZoneTag", _centerRoot, new Vector2(0f, -44f));
            _zoneRT.sizeDelta = new Vector2(260f, 32f);
            _zoneLabel = _zoneRT.gameObject.AddComponent<TextMeshProUGUI>();
            var theme = Resources.Load<UITheme>("LR2/UITheme"); // these were the only texts of the HUD in the engine's default font
            if (theme != null && theme.headingFont != null) _zoneLabel.font = theme.headingFont;
            LR2UIPolish.OnScene(_zoneLabel);
            _zoneLabel.fontSize = 22f;
            _zoneLabel.characterSpacing = 4f;
            _zoneLabel.alignment = TextAlignmentOptions.Center;
            _zoneLabel.raycastTarget = false;
            _zoneLabel.color = new Color(1f, 1f, 1f, 0f);
            var zo = _zoneRT.gameObject.AddComponent<Outline>();
            zo.effectColor = new Color(0f, 0f, 0f, 0.92f);
            zo.effectDistance = new Vector2(1.8f, -1.8f);
            for (int i = 0; i < DamagePopupPoolSize; i++)
            {
                var prt = NewRect("DamagePopup" + i, _root, Vector2.zero);
                prt.sizeDelta = new Vector2(88f, 30f);
                var ptmp = prt.gameObject.AddComponent<TextMeshProUGUI>();
                if (theme != null && theme.bodyFont != null) ptmp.font = theme.bodyFont;
                LR2UIPolish.OnScene(ptmp);
                ptmp.fontSize = 22f;
                ptmp.alignment = TextAlignmentOptions.Center;
                ptmp.raycastTarget = false;
                ptmp.color = new Color(1f, 1f, 1f, 0f);
                AddCrispOutline(prt.gameObject, 0.92f, 1.2f);
                _dmgPopups[i] = new DamagePopup { rt = prt, tmp = ptmp, startTime = -10f };
            }
            if (!_isReplayOverlay && Instance == null) Instance = this;
            _settled = false;
        }

        private void OnEnable()
        {
            _settled = false;
            if (!_isReplayOverlay)
            {
                Instance = this;
                GameEvents.Hit += OnHit;
            }
        }

        private void OnDisable()
        {
            if (!_isReplayOverlay) GameEvents.Hit -= OnHit;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_replayOverlay == this) _replayOverlay = null;
        }

        private static void AddCrispOutline(GameObject go, float alpha, float dist)
        {
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, alpha);
            o.effectDistance = new Vector2(dist, -dist);
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            return rt;
        }

        private void OnHit(HitEvent e)
        {
            if (_player == null) _player = Combatant.FindLocalPlayer();
            if (_player == null) return;
            // B74 / 11-22: distinct armor-break SFX for self (heavy close vest rupture + warning pulse) vs target.
            if (e.victim == _player && e.armorBroken)
            {
                EnsureClips();
                PlayRaw(_selfArmorBreak, 1.05f * volume, Random.Range(0.97f, 1.03f), 0f);
                SelfArmorBreakCount++;
                if (!e.killed) return;
            }
            if (e.attacker != _player || e.victim == _player) return;
            if (e.blockedBySpawnShield)
            {
                TriggerFeedback(false, false, e.point, e.zone, true, false, 0f, true);
                return;
            }
            if (e.damage <= 0f) return;
            TriggerFeedback(e.zone == HitZone.Head, e.killed, e.point, e.zone, e.armorDamage > 0f, e.armorBroken, e.damage, false);
        }

        private void TriggerFeedback(bool head, bool killed, Vector3 worldPoint, HitZone zone = HitZone.Generic, bool armorHit = false, bool armorBroke = false, float damage = 0f, bool spawnShieldBlocked = false)
        {
            _settled = false;
            float now = Time.unscaledTime;
            _streak = now - _hitTime < 0.28f ? Mathf.Min(_streak + 1, 7) : 0;
            _hitTime = now;
            _lastHead = head;
            _lastKilled = killed;
            _lastArmorHit = armorHit;
            _lastArmorBroke = armorBroke;

            int style = LR2Settings.HitmarkerStyle;
            bool cb = LR2Settings.ColorBlindMode > 0;
            Color bCol = cb ? HitmarkerPalette.Body : bodyColor;
            Color hCol = cb ? HitmarkerPalette.Head : headColor;
            Color kCol = cb ? HitmarkerPalette.Kill : killColor;
            Color aCol = cb ? new Color(0.35f, 0.85f, 1f, 1f) : new Color(0.36f, 0.86f, 1f, 1f);
            _color = spawnShieldBlocked ? new Color(0.28f, 0.90f, 1f, 1f) : killed ? kCol : head ? hCol : (armorBroke || armorHit) ? aCol : bCol;
            _outerColor = spawnShieldBlocked ? new Color(0.68f, 0.97f, 1f, 1f) : killed && head ? hCol : killed ? new Color(1f, 0.34f, 0.20f, 1f) : head ? new Color(1f, 0.90f, 0.42f, 1f) : armorBroke ? aCol : _color;
            _armorBreakColor = aCol;

            if (style == 2) // Classic Bold
            {
                _scale = killed ? (head ? 1.85f : 1.72f) : head ? 1.44f : armorBroke ? 1.48f : 1.06f + _streak * 0.055f;
                _thick = killed ? (head ? 1.78f : 1.65f) : head ? 1.38f : armorBroke ? 1.32f : 1.04f + _streak * 0.05f;
            }
            else if (style == 1) // Minimal Tactical
            {
                _scale = killed ? (head ? 1.38f : 1.24f) : head ? 1.16f : armorBroke ? 1.10f : 0.88f + _streak * 0.03f;
                _thick = killed ? (head ? 0.76f : 0.68f) : head ? 0.64f : armorBroke ? 0.60f : 0.56f;
            }
            else // 0 = Sleek Vector (default): commanding sharp vector darts + 5-tier tactile intensity
            {
                _scale = killed ? (head ? 1.84f : 1.58f) : head ? 1.48f : armorBroke ? 1.34f : armorHit ? 1.08f : 1.00f + _streak * 0.045f;
                _thick = killed ? (head ? 1.10f : 0.96f) : head ? 0.90f : armorBroke ? 0.86f : armorHit ? 0.76f : 0.72f;
            }

            _lastHitWorld = worldPoint;
            _hasWorldPoint = worldPoint != Vector3.zero;
            if (_hasWorldPoint) _pipTime = now;
            if (armorBroke) _armorBreakTime = now;
            if (spawnShieldBlocked && worldPoint != Vector3.zero)
                SpawnDamagePopup(worldPoint, 0f, false, false, true, false, bCol, new Color(0.28f, 0.90f, 1f, 1f), hCol, kCol, "SHIELD");
            else if (damage > 0.5f && worldPoint != Vector3.zero)
                SpawnDamagePopup(worldPoint, damage, head, killed, armorHit, armorBroke, bCol, aCol, hCol, kCol);

            _lastZoneText = spawnShieldBlocked ? "SPAWN SHIELD"
                : armorBroke && !killed ? (head ? "HEADSHOT · BREAK" : "ARMOR BROKEN")
                : FormatZoneLabel(zone, head, killed);
            if (_zoneLabel != null)
            {
                _zoneLabel.text = _lastZoneText;
                if (style == 2)
                    _zoneLabel.fontSize = killed ? 24f : 22f;
                else
                    _zoneLabel.fontSize = killed ? 23f : 22f;
            }

            if (killed)
            {
                _killTime = now;
                _headKill = head;
                if (style == 2)
                {
                    _edgeTime = now;
                    _edgeDuration = head ? 0.26f : 0.20f;
                    _edgePeakAlpha = head ? 0.28f : 0.22f;
                    _edgeColor = head ? Color.Lerp(kCol, hCol, 0.42f) : kCol;
                }
                else
                {
                    _edgePeakAlpha = 0f;
                }
                if (_skullRim != null)
                    _skullRim.color = head ? new Color(1f, 0.78f, 0.18f, 1f) : new Color(skullKillColor.r, skullKillColor.g, skullKillColor.b, 0.65f);
            }
            else if (head || armorBroke)
            {
                if (style == 2)
                {
                    _edgeTime = now;
                    _edgeDuration = head ? 0.15f : 0.14f;
                    _edgePeakAlpha = head ? 0.16f : 0.13f;
                    _edgeColor = head ? hCol : aCol;
                }
                else
                {
                    _edgePeakAlpha = 0f;
                }
            }

            if (LR2Settings.HitmarkerSound)
            {
                if (spawnShieldBlocked) PlaySpawnShieldDeflectSound();
                else PlaySounds(head, killed, armorHit, armorBroke);
            }
        }

        private void PlaySpawnShieldDeflectSound()
        {
            var cs = LR2CommonSounds.Instance;
            if (cs != null && cs.hitmarkerArmor.IsValid)
                PlaySet(cs.hitmarkerArmor, 0.62f * volume, 1.42f, 0f);
        }

        private void SpawnDamagePopup(Vector3 worldPoint, float damage, bool head, bool killed, bool armorHit, bool armorBroke, Color bodyC, Color armorC, Color headC, Color killC, string overrideText = null)
        {
            var slot = _dmgPopups[_dmgPopupCursor];
            int idx = _dmgPopupCursor;
            _dmgPopupCursor = (_dmgPopupCursor + 1) % DamagePopupPoolSize;
            if (slot.tmp == null || slot.rt == null) return;

            if (!string.IsNullOrEmpty(overrideText))
                slot.tmp.text = overrideText;
            else
                slot.tmp.SetText("{0}", Mathf.Max(1, Mathf.RoundToInt(damage)));
            slot.tmp.fontSize = (head && killed) ? 26f : killed || head ? 24f : 22f;
            slot.color = (head && killed) ? Color.Lerp(killC, headC, 0.45f)
                       : killed ? killC
                       : head ? headC
                       : (armorBroke || armorHit) ? armorC
                       : bodyC;
            slot.worldPos = worldPoint;
            float side = (idx % 2 == 0 ? 1f : -1f) * Random.Range(16f, 34f);
            slot.velPx = new Vector2(side, Random.Range(48f, 68f));
            slot.startTime = Time.unscaledTime;
            slot.duration = (head || killed) ? 0.85f : 0.68f;
            slot.baseScale = (head && killed) ? 1.08f : 1.0f;
            _dmgPopups[idx] = slot;
        }

        private static string FormatZoneLabel(HitZone z, bool head, bool killed)
        {
            if (z == HitZone.Head || head) return killed ? "HEADSHOT KILL" : "HEADSHOT";
            switch (z)
            {
                case HitZone.Neck: return killed ? "ELIMINATED" : "NECK";
                case HitZone.UpperTorso: return killed ? "ELIMINATED" : "UPPER CHEST";
                case HitZone.LowerTorso: return killed ? "ELIMINATED" : "TORSO";
                case HitZone.Arm: return killed ? "ELIMINATED" : "ARM HIT";
                case HitZone.Leg: return killed ? "ELIMINATED" : "LEG HIT";
                default: return killed ? "ELIMINATED" : "TORSO";
            }
        }

        private void Update()
        {
            bool end = GameMenuController.EndShown; // the marker of the last round stood on the score list
            if (_root != null && end != _root.localScale.x < 0.5f) _root.localScale = end ? Vector3.zero : Vector3.one;
            if (_settled) return;
            if (_arms == null || _arms.Length < 4 || _arms[0] == null || _skullRT == null || _skull == null || _skullRim == null)
                return;

            float now = Time.unscaledTime;
            int style = LR2Settings.HitmarkerStyle;
            bool isClassic = style == 2;
            bool isMinimal = style == 1;

            float t = now - _hitTime;
            float baseHold = isClassic ? holdTime : (isMinimal ? 0.11f : 0.13f);
            float baseFade = isClassic ? fadeTime : (isMinimal ? 0.16f : 0.20f);
            float hold = _lastKilled ? baseHold * (_lastHead ? 1.65f : 1.45f) : _lastHead ? baseHold * 1.30f : _lastArmorBroke ? baseHold * 1.24f : baseHold;
            float fade = _lastKilled ? baseFade * 1.35f : _lastHead ? baseFade * 1.20f : baseFade;
            float a = t >= 0f ? (t < hold ? 1f : 1f - Mathf.Clamp01((t - hold) / fade)) : 0f;

            // Sharp crisp snap on Sleek/Minimal with escalating tactile feedback; punchy legacy shake in Classic Bold.
            float punch = isClassic
                ? 1f + (_lastKilled ? 0.95f : _lastHead ? 0.80f : 0.65f) * Mathf.Exp(-t * 24f)
                : 1f + (_lastKilled ? (_lastHead ? 0.80f : 0.62f) : _lastHead ? 0.50f : _lastArmorBroke ? 0.36f : 0.24f) * Mathf.Exp(-t * 28f);
            float vibAmp = isClassic
                ? vibrationPixels * _scale * (_lastKilled ? (_lastHead ? 1.25f : 1.12f) : _lastHead ? 1.05f : 0.65f)
                : (isMinimal
                    ? (_lastKilled ? (_lastHead ? 4.4f : 3.5f) : _lastHead ? 2.8f : _lastArmorBroke ? 2.1f : 1.2f)
                    : (_lastKilled ? (_lastHead ? 8.5f : 6.8f) : _lastHead ? 5.6f : _lastArmorBroke ? 4.2f : 2.6f));
            float vib = vibAmp * Mathf.Exp(-t * (isClassic ? 23f : 28f));
            if (_xRoot != null) _xRoot.anchoredPosition = vib > 0.04f ? new Vector2(Mathf.Sin(t * 240f) * vib, Mathf.Cos(t * 205f) * vib * 0.85f) : Vector2.zero;

            float baseGap = isClassic ? armGap : (isMinimal ? 8.5f : 10.0f);
            float baseLen = isClassic ? armLength : (isMinimal ? 19.0f : 22.0f);
            float gap = baseGap * Mathf.Lerp(1f, _scale, isClassic ? 1f : 0.62f) * (1f + (isClassic ? 0.55f : 0.34f) * Mathf.Exp(-t * 24f));
            float len = baseLen * _scale * punch;
            float thick = armThickness * _thick * (1f + (isClassic ? 0.25f : 0.14f) * Mathf.Exp(-t * 28f));

            Sprite armSprite = isClassic ? null : _dartSprite;
            for (int i = 0; i < 4; i++)
            {
                if (_arms[i].sprite != armSprite) _arms[i].sprite = armSprite;
                float ang = 45f + 90f * i;
                Vector2 dir = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
                var rt = _arms[i].rectTransform;
                rt.sizeDelta = new Vector2(len, thick);
                rt.anchoredPosition = dir * (gap + len * 0.5f);
                rt.localRotation = Quaternion.Euler(0f, 0f, ang);
                var c = _color;
                c.a = a;
                _arms[i].color = c;
            }

            // Secondary outer darts: Kill, Headshot, Headshot Kill, and Armor Break (hidden in Minimal except Headshot Kill)
            bool showOuter = !isMinimal ? (_lastKilled || _lastHead || _lastArmorBroke) : (_lastKilled && _lastHead);
            float outerAlpha = showOuter ? Mathf.Clamp01(a * 1.05f) * Mathf.Exp(-Mathf.Max(0f, t - hold * 0.60f) * 6.0f) : 0f;
            float outerExpand = Mathf.Clamp01(t / 0.15f);
            float outerAngleOff = (_lastHead && !_lastKilled) ? 0f : 45f; // orthogonal N/S/E/W glint on Headshot, coaxial double-X on Kill/Break/HeadKill
            float outerGap = gap + len + (isClassic ? 4f : 3.5f) + outerExpand * (_lastKilled ? (_lastHead ? 24f : 18f) : _lastHead ? 12f : 9f);
            float outerLen = (isClassic ? armLength : 18.0f) * (_lastKilled ? (_lastHead ? 1.55f : 1.30f) : _lastHead ? 1.05f : 0.85f) * (1f - 0.16f * outerExpand);
            float outerThick = armThickness * (_thick * (isClassic ? 0.55f : (_lastKilled ? 0.92f : 0.82f)));
            for (int i = 0; i < 4; i++)
            {
                if (_outerArms[i] == null) continue;
                if (_outerArms[i].sprite != armSprite) _outerArms[i].sprite = armSprite;
                float ang = outerAngleOff + 90f * i;
                Vector2 dir = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
                var rt = _outerArms[i].rectTransform;
                rt.sizeDelta = new Vector2(outerLen, outerThick);
                rt.anchoredPosition = dir * (outerGap + outerLen * 0.5f);
                rt.localRotation = Quaternion.Euler(0f, 0f, ang);
                var oc = _outerColor;
                oc.a = outerAlpha;
                _outerArms[i].color = oc;
            }

            // Precision diamond bracket (Headshot & Headshot Kill in Sleek/Minimal)
            if (_diamond != null && _diamondRT != null)
            {
                bool showDiamond = !isClassic && _lastHead && t >= 0f;
                float dd = _lastKilled ? 0.38f : 0.28f;
                float du = Mathf.Clamp01(t / dd);
                float dEase = 1f - (1f - du) * (1f - du);
                float dStart = _lastKilled ? 32f : 28f;
                float dEnd = _lastKilled ? 98f : 78f;
                float ds = Mathf.Lerp(dStart, dEnd, dEase);
                _diamondRT.sizeDelta = new Vector2(ds, ds);
                _diamondRT.localRotation = Quaternion.Euler(0f, 0f, 0f);
                var dc = _lastKilled ? new Color(1f, 0.80f, 0.18f, 1f) : _color;
                dc.a = showDiamond && t < dd ? (t < dd * 0.45f ? 0.98f : (1f - (du - 0.45f) / 0.55f) * 0.98f) : 0f;
                _diamond.color = dc;
            }

            // Cracked ballistic shield split animation on Armor Break (Sleek & Minimal)
            if (_shieldL != null && _shieldR != null && _shieldLRT != null && _shieldRRT != null)
            {
                float bt = now - _armorBreakTime;
                float bd = 0.48f;
                bool showShield = !isClassic && bt >= 0f && bt < bd;
                float bu = Mathf.Clamp01(bt / bd);
                float bEase = 1f - Mathf.Pow(1f - bu, 2.2f);
                float bAlpha = showShield ? (bu < 0.38f ? 1f : 1f - (bu - 0.38f) / 0.62f) : 0f;
                float scaleS = isMinimal ? 0.82f : 1.0f;
                float sep = Mathf.Lerp(10f, 36f, bEase) * scaleS;
                float dropY = Mathf.Lerp(4f, -10f, bEase) * scaleS;
                float tilt = Mathf.Lerp(3f, 18f, bEase);
                _shieldLRT.sizeDelta = _shieldRRT.sizeDelta = new Vector2(34f, 42f) * scaleS;
                _shieldLRT.anchoredPosition = new Vector2(-sep, dropY);
                _shieldLRT.localRotation = Quaternion.Euler(0f, 0f, tilt);
                _shieldRRT.anchoredPosition = new Vector2(sep, dropY);
                _shieldRRT.localRotation = Quaternion.Euler(0f, 0f, -tilt);
                var scShield = _armorBreakColor;
                scShield.a = bAlpha * 0.96f;
                _shieldL.color = scShield;
                _shieldR.color = scShield;
            }

            // Crisp hairline shock rings (Sleek Vector only: Armor Break cyan, Headshot gold, Kill crimson + outer ring, Headshot Kill dual gold+crimson)
            if (_thinRing1 != null && _thinRing1RT != null && _thinRing2 != null && _thinRing2RT != null)
            {
                float r1Dur = (_lastKilled && _lastHead) ? 0.30f : _lastKilled ? 0.26f : 0.22f;
                bool r1On = style == 0 && t >= 0f && t < r1Dur && (_lastKilled || _lastHead || _lastArmorBroke);
                if (r1On)
                {
                    float u1 = Mathf.Clamp01(t / r1Dur);
                    float e1 = 1f - (1f - u1) * (1f - u1);
                    float szStart1 = (_lastArmorBroke && !_lastKilled && !_lastHead) ? 30f : 28f;
                    float szEnd1 = (_lastKilled && _lastHead) ? 168f : _lastKilled ? 152f : _lastHead ? 128f : 124f;
                    float sz1 = Mathf.Lerp(szStart1, szEnd1, e1);
                    _thinRing1RT.sizeDelta = new Vector2(sz1, sz1);
                    Color c1 = _lastHead ? new Color(1f, 0.78f, 0.20f, 1f) : _lastKilled ? _color : _armorBreakColor;
                    c1.a = (1f - u1) * 0.96f;
                    _thinRing1.color = c1;
                }
                else _thinRing1.color = new Color(1f, 1f, 1f, 0f);

                float t2 = t - 0.032f;
                float r2Dur = _lastHead ? 0.34f : 0.28f;
                bool r2On = style == 0 && _lastKilled && t2 >= 0f && t2 < r2Dur;
                if (r2On)
                {
                    float u2 = Mathf.Clamp01(t2 / r2Dur);
                    float e2 = 1f - (1f - u2) * (1f - u2);
                    float sz2 = Mathf.Lerp(24f, _lastHead ? 224f : 186f, e2);
                    _thinRing2RT.sizeDelta = new Vector2(sz2, sz2);
                    Color c2 = _color;
                    c2.a = (1f - u2) * (_lastHead ? 0.94f : 0.65f);
                    _thinRing2.color = c2;
                }
                else _thinRing2.color = new Color(1f, 1f, 1f, 0f);
            }

            // Legacy Classic Bold blurry flare, thick shock ring, and screen-edge red oval (strictly ZERO outside Classic Bold!)
            if (_impactFlare != null && _flareRT != null)
            {
                if (!isClassic) _impactFlare.color = new Color(1f, 1f, 1f, 0f);
                else
                {
                    float fd = _lastKilled ? 0.14f : _lastHead ? 0.11f : 0.075f;
                    float fu = Mathf.Clamp01(t / fd);
                    float fa = (1f - fu) * (1f - fu) * (_lastKilled ? 0.90f : _lastHead ? 0.72f : 0.36f + _streak * 0.04f);
                    float fs = Mathf.Lerp(_lastKilled ? 42f : 26f, _lastKilled ? 115f : _lastHead ? 84f : 52f, fu);
                    _flareRT.sizeDelta = new Vector2(fs, fs);
                    var fc = Color.Lerp(_color, Color.white, 0.55f);
                    fc.a = t >= 0f && t < fd ? fa : 0f;
                    _impactFlare.color = fc;
                }
            }
            if (_shockRing != null && _ringRT != null)
            {
                if (!isClassic) _shockRing.color = new Color(1f, 1f, 1f, 0f);
                else
                {
                    float rd = _lastKilled ? 0.28f : 0.20f;
                    float ru = Mathf.Clamp01(t / rd);
                    bool ringOn = (_lastKilled || _lastHead || _lastArmorBroke) && t >= 0f && t < rd;
                    float easeOut = 1f - (1f - ru) * (1f - ru);
                    float rSize = Mathf.Lerp(26f, _lastKilled ? (_lastHead ? 164f : 142f) : 96f, easeOut);
                    _ringRT.sizeDelta = new Vector2(rSize, rSize);
                    var rcRing = _lastKilled && _lastHead ? Color.Lerp(_color, _outerColor, easeOut) : _outerColor;
                    rcRing.a = ringOn ? (1f - ru) * (1f - ru) * (_lastKilled ? 0.88f : 0.68f) : 0f;
                    _shockRing.color = rcRing;
                }
            }
            if (_edgeFlash != null)
            {
                if (!isClassic) _edgeFlash.color = new Color(1f, 1f, 1f, 0f);
                else
                {
                    float et = now - _edgeTime;
                    float eu = _edgeDuration > 0.001f ? Mathf.Clamp01(et / _edgeDuration) : 1f;
                    float ea = (et >= 0f && et < _edgeDuration) ? _edgePeakAlpha * (1f - eu) * (1f - eu) : 0f;
                    var ec = _edgeColor;
                    ec.a = ea;
                    _edgeFlash.color = ec;
                }
            }

            float k = now - _killTime;
            float kHold = isClassic ? skullHold : (isMinimal ? 0.50f : 0.64f);
            float kFade = isClassic ? skullFade : 0.28f;
            float ka = k >= 0f ? (k < kHold ? 1f : 1f - Mathf.Clamp01((k - kHold) / kFade)) : 0f;
            float pop = k < 0.08f ? Mathf.Lerp(isClassic ? 2.45f : 1.85f, 0.96f, Mathf.Max(0f, k) / 0.08f)
                      : k < 0.16f ? Mathf.Lerp(0.96f, 1.04f, (k - 0.08f) / 0.08f)
                      : 1f;
            if (k > kHold) pop *= Mathf.Lerp(1f, 0.78f, Mathf.Clamp01((k - kHold) / kFade));
            float skullScaleFactor = isClassic ? 1.0f : (isMinimal ? (_headKill ? 0.88f : 0.78f) : (_headKill ? 1.24f : 1.06f));
            _skullRT.localScale = Vector3.one * (pop * skullScaleFactor);
            float skullKick = k < 0.14f ? Mathf.Sin(k * 175f) * (isClassic ? 3.5f : 3.2f) * Mathf.Exp(-k * (isClassic ? 18f : 26f)) : 0f;
            _skullRT.anchoredPosition = new Vector2(skullKick, (isClassic ? 64f : 66f) + 8f * Mathf.Clamp01(k / (kHold + kFade)));
            // 12-11: body kill = reddish-orange skull, headshot kill = blood-red skull (every style); colour-blind mode separates them by luminance
            var sc = LR2Settings.ColorBlindMode > 0 ? (_headKill ? HitmarkerPalette.KillHead : HitmarkerPalette.Kill) : (_headKill ? skullHeadColor : skullKillColor);
            sc.a = ka;
            _skull.color = sc;
            // B3: headshot kills swap in the cracked-skull art or lay the reticle over the skull (Wings keeps the old crown)
            bool crackedBadge = _headKill && headshotBadgeStyle == HeadshotBadgeStyle.CrackedSkull;
            bool targetBadge = _headKill && headshotBadgeStyle == HeadshotBadgeStyle.TargetSkull;
            _skull.sprite = crackedBadge && _skullCrackedSprite != null ? _skullCrackedSprite : _skullSprite;
            if (_skullTarget != null)
            {
                _skullTarget.color = new Color(1f, 0.78f, 0.18f, targetBadge ? ka : 0f);
                _skullTarget.rectTransform.localRotation = Quaternion.Euler(0f, 0f, targetBadge ? Mathf.Lerp(45f, 0f, Mathf.Clamp01(k / 0.14f)) : 0f); // locks onto the skull
            }

            if (isClassic)
            {
                var rc = _skullRim.color;
                rc.a = _headKill ? ka : ka * 0.55f;
                _skullRim.color = rc;
                _skullRim.rectTransform.localRotation = Quaternion.Euler(0f, 0f, _headKill ? k * 95f : 0f);
                if (_skullGlow != null)
                    _skullGlow.color = _headKill ? new Color(skullHeadColor.r, skullHeadColor.g, skullHeadColor.b, ka * 0.52f) : new Color(skullKillColor.r, skullKillColor.g, skullKillColor.b, ka * 0.38f);
                if (_wingL != null) _wingL.color = new Color(1f, 0.8f, 0.2f, 0f);
                if (_wingR != null) _wingR.color = new Color(1f, 0.8f, 0.2f, 0f);
            }
            else
            {
                bool goldRim = _headKill && headshotBadgeStyle != HeadshotBadgeStyle.Wings && !isMinimal;
                _skullRim.color = goldRim ? new Color(1f, 0.78f, 0.18f, ka * 0.9f) : new Color(1f, 1f, 1f, 0f);
                if (goldRim) _skullRim.rectTransform.localRotation = Quaternion.Euler(0f, 0f, k * 95f);
                if (_skullGlow != null) _skullGlow.color = new Color(1f, 1f, 1f, 0f);
                bool wingsOn = !isMinimal && _headKill && headshotBadgeStyle == HeadshotBadgeStyle.Wings && ka > 0.01f;
                float wingSpread = Mathf.Lerp(34f, 46f, Mathf.Clamp01(k / 0.18f));
                Color wc = new Color(1f, 0.78f, 0.18f, wingsOn ? ka * 0.98f : 0f);
                if (_wingL != null && _wingLRT != null) { _wingLRT.sizeDelta = new Vector2(34f, 24f); _wingLRT.anchoredPosition = new Vector2(-wingSpread, 1f); _wingL.color = wc; }
                if (_wingR != null && _wingRRT != null) { _wingRRT.sizeDelta = new Vector2(34f, 24f); _wingRRT.anchoredPosition = new Vector2(wingSpread, 1f); _wingR.color = wc; }
            }

            if (_zoneLabel != null && _zoneRT != null)
            {
                float zt = now - _hitTime;
                float zHold = _lastKilled ? 0.55f : _lastHead ? 0.42f : 0.28f;
                float zFade = _lastKilled ? 0.30f : 0.22f;
                float za = zt < zHold ? 1f : 1f - Mathf.Clamp01((zt - zHold) / zFade);
                float zPunch = isClassic
                    ? (_lastKilled ? (1f + 0.72f * Mathf.Exp(-zt * 20f)) : _lastHead ? (1f + 0.55f * Mathf.Exp(-zt * 22f)) : (1f + 0.22f * Mathf.Exp(-zt * 26f)))
                    : (1f + (_lastKilled ? (_lastHead ? 0.48f : 0.36f) : _lastHead ? 0.28f : 0.16f) * Mathf.Exp(-zt * 26f));
                _zoneRT.localScale = Vector3.one * zPunch;
                _zoneRT.anchoredPosition = new Vector2(0f, isClassic ? (_lastKilled ? -52f : -44f) : (_lastKilled ? (_lastHead ? -64f : -58f) : (_lastHead ? -52f : -46f)));
                var zc = _lastKilled && _lastHead ? Color.Lerp(_color, _outerColor, 0.45f) : _color;
                zc.a = za * (isMinimal ? 0.85f : 0.96f);
                _zoneLabel.color = zc;
            }
            Camera sharedCam = null;
            bool pipActive = false;
            if (_hitPip != null && _hitPipRT != null)
            {
                float pt = now - _pipTime;
                float pa = _hasWorldPoint ? Mathf.Clamp01(1f - pt / 0.36f) : 0f;
                pipActive = pa > 0.01f;
                if (pipActive) sharedCam = LR2Math.CachedMainCamera();
                if (pipActive && sharedCam != null)
                {
                    Vector3 vp = sharedCam.WorldToViewportPoint(_lastHitWorld);
                    if (vp.z > 0.2f && vp.x >= 0.02f && vp.x <= 0.98f && vp.y >= 0.02f && vp.y <= 0.98f)
                    {
                        var canvasRT = _root.parent as RectTransform;
                        Vector2 canvasSize = canvasRT != null ? canvasRT.rect.size : new Vector2(1920f, 1080f);
                        _hitPipRT.anchoredPosition = new Vector2((vp.x - 0.5f) * canvasSize.x, (vp.y - 0.5f) * canvasSize.y);
                        float ps = Mathf.Lerp(_lastKilled ? 1.75f : 1.45f, 0.72f, Mathf.Clamp01(pt / 0.36f));
                        _hitPipRT.localScale = Vector3.one * ps;
                        var pc = _color;
                        pc.a = pa * 0.95f;
                        _hitPip.color = pc;
                    }
                    else if (_hitPip.color.a > 0f) _hitPip.color = new Color(_color.r, _color.g, _color.b, 0f);
                }
                else if (_hitPip.color.a > 0f) _hitPip.color = new Color(_color.r, _color.g, _color.b, 0f);
            }

            int activePopups = 0;
            bool anyPopupTimedActive = false;
            var dmgCanvasRT = _root.parent as RectTransform;
            Vector2 dmgCanvasSize = dmgCanvasRT != null ? dmgCanvasRT.rect.size : (_root.rect.size.sqrMagnitude > 1f ? _root.rect.size : new Vector2(1920f, 1080f));
            for (int i = 0; i < DamagePopupPoolSize; i++)
            {
                var popItem = _dmgPopups[i];
                if (popItem.tmp == null || popItem.rt == null) continue;
                float pt = now - popItem.startTime;
                if (pt < 0f || pt >= popItem.duration)
                {
                    if (popItem.tmp.color.a > 0f) popItem.tmp.color = new Color(popItem.color.r, popItem.color.g, popItem.color.b, 0f);
                    continue;
                }
                anyPopupTimedActive = true;
                if (sharedCam == null) sharedCam = LR2Math.CachedMainCamera();
                if (sharedCam == null)
                {
                    if (popItem.tmp.color.a > 0f) popItem.tmp.color = new Color(popItem.color.r, popItem.color.g, popItem.color.b, 0f);
                    continue;
                }
                Vector3 vp = sharedCam.WorldToViewportPoint(popItem.worldPos);
                if (vp.z <= 0.15f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f)
                {
                    if (popItem.tmp.color.a > 0f) popItem.tmp.color = new Color(popItem.color.r, popItem.color.g, popItem.color.b, 0f);
                    continue;
                }
                activePopups++;
                float dx = popItem.velPx.x * pt;
                float dy = popItem.velPx.y * pt - 28f * pt * pt;
                var at = new Vector2((vp.x - 0.5f) * dmgCanvasSize.x + dx, (vp.y - 0.5f) * dmgCanvasSize.y + dy);
                // the number steps aside where it would stand on the word under the marker (HEADSHOT KILL is 190 wide)
                if (_zoneRT != null && _zoneLabel != null && _zoneLabel.color.a > 0.05f && Mathf.Abs(at.y - _zoneRT.anchoredPosition.y) < 27f && Mathf.Abs(at.x) < 122f)
                    at.x = popItem.velPx.x >= 0f ? 122f : -122f;
                popItem.rt.anchoredPosition = at;
                float peak = popItem.baseScale > 1.02f ? 1.52f : 1.38f;
                float rest = popItem.baseScale > 1.02f ? 1.04f : 1.00f;
                float scl = pt < 0.08f ? Mathf.Lerp(peak, rest, pt / 0.08f) : rest;
                popItem.rt.localScale = Vector3.one * scl;
                float u = pt / popItem.duration;
                float alpha = u < 0.56f ? 1f : 1f - Mathf.Pow((u - 0.56f) / 0.44f, 1.4f);
                Color pc = popItem.color;
                pc.a = alpha;
                popItem.tmp.color = pc;
            }
            ActiveDamagePopupCount = activePopups;

            float zDoneT = (_lastKilled ? 0.85f : _lastHead ? 0.64f : 0.50f);
            bool hitDone = t < 0f || t >= hold + fade;
            bool killDone = k < 0f || k >= kHold + kFade;
            bool shieldDone = (now - _armorBreakTime) < 0f || (now - _armorBreakTime) >= 0.48f;
            bool edgeDone = !isClassic || (now - _edgeTime) < 0f || (now - _edgeTime) >= _edgeDuration;
            bool diamondDone = isClassic || !_lastHead || t < 0f || t >= (_lastKilled ? 0.38f : 0.28f);
            bool ringsDone = style != 0 || t < 0f || t >= 0.372f;
            bool zoneDone = t < 0f || t >= zDoneT;
            if (hitDone && outerAlpha <= 0f && killDone && shieldDone && edgeDone && diamondDone && ringsDone && zoneDone && !pipActive && !anyPopupTimedActive)
                _settled = true;
        }

        private void SetAlpha(float x, float skull)
        {
            _settled = false;
            for (int i = 0; i < 4; i++) if (_arms[i] != null) _arms[i].color = new Color(1f, 1f, 1f, x);
            for (int i = 0; i < 4; i++) if (_outerArms[i] != null) _outerArms[i].color = new Color(1f, 1f, 1f, 0f);
            for (int i = 0; i < DamagePopupPoolSize; i++) if (_dmgPopups[i].tmp != null) _dmgPopups[i].tmp.color = new Color(1f, 1f, 1f, 0f);
            ActiveDamagePopupCount = 0;
            if (_skull != null) _skull.color = new Color(1f, 1f, 1f, skull);
            if (_skullRim != null) _skullRim.color = new Color(1f, 1f, 1f, 0f);
            if (_skullGlow != null) _skullGlow.color = new Color(1f, 1f, 1f, 0f);
            if (_diamond != null) _diamond.color = new Color(1f, 1f, 1f, 0f);
            if (_thinRing1 != null) _thinRing1.color = new Color(1f, 1f, 1f, 0f);
            if (_thinRing2 != null) _thinRing2.color = new Color(1f, 1f, 1f, 0f);
            if (_shieldL != null) _shieldL.color = new Color(1f, 1f, 1f, 0f);
            if (_shieldR != null) _shieldR.color = new Color(1f, 1f, 1f, 0f);
            if (_wingL != null) _wingL.color = new Color(1f, 1f, 1f, 0f);
            if (_wingR != null) _wingR.color = new Color(1f, 1f, 1f, 0f);
            if (_skullTarget != null) _skullTarget.color = new Color(1f, 0.78f, 0.18f, 0f);
            if (_skull != null && _skullSprite != null) _skull.sprite = _skullSprite;
            if (_shockRing != null) _shockRing.color = new Color(1f, 1f, 1f, 0f);
            if (_impactFlare != null) _impactFlare.color = new Color(1f, 1f, 1f, 0f);
            if (_edgeFlash != null) _edgeFlash.color = new Color(1f, 1f, 1f, 0f);
        }

        // ------------------------------------------------------------------ rugged layered combat SFX
        private void PlaySounds(bool head, bool killed, bool armorHit = false, bool armorBroke = false)
        {
            EnsureClips();
            // B74 armour layer on top of the normal confirm: a plate "tink" while armour soaks, a ceramic shatter when it breaks.
            if (armorBroke)
            {
                PlayRaw(_targetArmorBreak, 1.05f * volume, Random.Range(0.98f, 1.04f), 0f);
                TargetArmorBreakCount++;
            }
            else if (armorHit && !killed && !head)
            {
                var cs = LR2CommonSounds.Instance;
                if (cs != null && cs.hitmarkerArmor.IsValid) PlaySet(cs.hitmarkerArmor, 0.6f * volume, Random.Range(1.02f, 1.08f), 0f);
            }
            var common = LR2CommonSounds.Instance;
            if (_surfaceLib == null) _surfaceLib = Resources.Load<SurfaceLibrary>("LR2/SurfaceLibrary");

            // hud30 (user 12-18 06:14: "the headshot, kill sfx are way too muted ... they should be as loud as bullets"): the layers
            // of a headshot and a kill 1.8 times as loud (about +5 dB; LR2Audio.PlayConfirm doubles a voice above volume 1)
            const float HeadKillBoost = 1.8f;
            float v = (killed || head) ? volume * HeadKillBoost : volume;
            float streakPitch = Random.Range(0.96f, 1.03f) + _streak * 0.012f;

            if (killed)
            {
                if (common != null)
                {
                    if (common.killConfirm.IsValid) PlaySet(common.killConfirm, 1.15f * v, Random.Range(0.97f, 1.03f), 0f);
                    var hitSet = head && common.hitmarkerHeadshot.IsValid ? common.hitmarkerHeadshot : common.hitmarker;
                    if (hitSet.IsValid) PlaySet(hitSet, 1.05f * v, head ? 1.04f : 0.95f, 0f);
                }
                if (_surfaceLib != null)
                {
                    var flesh = head && _surfaceLib.headshotImpact.IsValid ? _surfaceLib.headshotImpact : _surfaceLib.fleshImpact;
                    if (flesh.IsValid) PlaySet(flesh, 0.92f * v, Random.Range(0.95f, 1.04f), 0f);
                }
                // B293 A4: the kill in three beats inside a tenth of a second. 0 ms: the high part (confirm, marker, the crack and
                // the tone of a headshot). 20 ms: the slam, with a layer at 55 Hz that is felt more than heard. 90 ms: a tail that
                // rings out with a little room, longer after a headshot. A1: the fight drops 3.5 dB for 0.18 s around it.
                PlayRaw(_killSlam, 1.15f * v, Random.Range(0.96f, 1.02f), 0.02f);
                PlayRaw(_killSub, 0.9f * v, 1f, 0.02f);
                PlayRaw(_killStamp, 0.78f * v, 1f, 0.042f);
                PlayRaw(head ? _killTailLong : _killTail, 0.62f * v, 1f, 0.09f);
                if (head)
                {
                    PlayRaw(_headCrack, 0.98f * v, Random.Range(0.98f, 1.04f), 0f);
                    PlayRaw(_headTone, 0.8f * v, 1f, 0f);
                }
                LR2Audio.OpenHole(3.5f, 0.18f, 0.35f);
            }
            else if (head)
            {
                if (common != null)
                {
                    if (common.hitmarkerHeadshot.IsValid) PlaySet(common.hitmarkerHeadshot, 1.12f * v, Random.Range(0.99f, 1.05f), 0f);
                    if (common.hitmarkerArmor.IsValid) PlaySet(common.hitmarkerArmor, 0.68f * v, 1.06f, 0f);
                }
                if (_surfaceLib != null && _surfaceLib.headshotImpact.IsValid)
                    PlaySet(_surfaceLib.headshotImpact, 0.85f * v, Random.Range(0.96f, 1.04f), 0f);
                PlayRaw(_headCrack, 0.96f * v, Random.Range(0.98f, 1.04f), 0f);
                PlayRaw(_bodyPunch, 0.56f * v, 1.10f, 0f);
                // B293 A3: one tone that is the headshot, the same note every time (the layers above carry the variety)
                PlayRaw(_headTone, 0.72f * v, 1f, 0f);
                LR2Audio.OpenHole(2f, 0.1f, 0.2f);
            }
            else
            {
                if (common != null && common.hitmarker.IsValid)
                    PlaySet(common.hitmarker, 0.98f * v, streakPitch, 0f);
                if (_surfaceLib != null && _surfaceLib.fleshImpact.IsValid)
                    PlaySet(_surfaceLib.fleshImpact, 0.72f * v, Random.Range(0.95f, 1.05f), 0f);
                PlayRaw(_bodyPunch, 0.80f * v, streakPitch, 0f);
            }
        }

        private static void PlaySet(SoundSet set, float vol, float pitch, float delay)
        {
            if (set == null || !set.IsValid) return;
            // Use Weapons category with priority 0 and spatialBlend 0 so player gunfire ducking never silences hit confirms
            LR2Audio.PlayConfirm(set.Pick(), vol, pitch, delay);
        }

        private static void PlayRaw(AudioClip clip, float vol, float pitch, float delay)
        {
            LR2Audio.PlayConfirm(clip, vol, pitch, delay);
        }

        private static bool HaveClips =>
            _bodyPunch != null && _headCrack != null && _killSlam != null && _killStamp != null && _targetArmorBreak != null && _selfArmorBreak != null && _headTone != null && _killSub != null && _killTail != null && _killTailLong != null;

        internal static void EnsureClips()
        {
            if (HaveClips) return;
            // a hit may come while the warm-up is half way: finish that run, a second one would make (and leak) the clips again
            s_making ??= MakeClips();
            while (s_making.MoveNext()) { }
            s_making = null;
        }

        /// <summary>The same, stopping after each clip so that a warm-up can spread them over frames.</summary>
        internal static System.Collections.IEnumerator WarmClips()
        {
            while (!HaveClips)
            {
                s_making ??= MakeClips();
                if (!s_making.MoveNext()) { s_making = null; break; }
                yield return null;
            }
        }

        private static System.Collections.IEnumerator s_making;

        private static System.Collections.IEnumerator MakeClips()
        {
            const int sr = 44100;
            var rng = new System.Random(1337);

            // Heavy chest/flesh impact punch: low-end sweep + saturated meaty snap (no high toy blip)
            _bodyPunch = Synth("LR2_HF_BodyPunch", 0.085f, sr, t =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float f = Mathf.Lerp(165f, 44f, Mathf.Clamp01(t * 22f));
                float thump = (float)System.Math.Tanh(Mathf.Sin(2f * Mathf.PI * f * t) * 1.9f) * Mathf.Exp(-t * 42f);
                float snap = n * Mathf.Exp(-t * 210f) * 0.65f;
                float meat = Mathf.Sin(2f * Mathf.PI * 520f * t) * Mathf.Exp(-t * 95f) * 0.25f;
                return thump * 0.78f + snap + meat;
            });
            yield return null;

            // Rugged helmet crack + metallic shear + skull snap
            _headCrack = Synth("LR2_HF_HeadCrack", 0.14f, sr, t =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float crack = n * Mathf.Exp(-t * 170f) * 0.72f;
                float metal = (Mathf.Sin(2f * Mathf.PI * 1980f * t) * 0.42f
                             + Mathf.Sin(2f * Mathf.PI * 3140f * t) * 0.34f
                             + Mathf.Sin(2f * Mathf.PI * 4620f * t) * 0.20f) * Mathf.Exp(-t * 36f);
                float jaw = (float)System.Math.Tanh(Mathf.Sin(2f * Mathf.PI * 220f * t) * 1.8f) * Mathf.Exp(-t * 50f) * 0.55f;
                return crack + metal + jaw;
            });
            yield return null;

            // Deep visceral kill confirm thud
            _killSlam = Synth("LR2_HF_KillSlam", 0.24f, sr, t =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float f = Mathf.Lerp(175f, 36f, Mathf.Clamp01(t * 11f));
                float sub = (float)System.Math.Tanh(Mathf.Sin(2f * Mathf.PI * f * t) * 2.1f) * Mathf.Exp(-t * 14f);
                float crunch = n * Mathf.Exp(-t * 140f) * 0.55f;
                return sub * 0.92f + crunch;
            });
            yield return null;

            // Authoritative low-mid steel lock-in stab (replaces bright bell chime)
            _killStamp = Synth("LR2_HF_KillStamp", 0.16f, sr, t =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float low = Mathf.Sin(2f * Mathf.PI * 185f * t) * Mathf.Exp(-t * 24f) * 0.55f;
                float mid = (Mathf.Sin(2f * Mathf.PI * 620f * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * 930f * t)) * Mathf.Exp(-t * 28f) * 0.42f;
                float bite = n * Mathf.Exp(-t * 260f) * 0.35f;
                return (float)System.Math.Tanh((low + mid + bite) * 1.35f);
            });
            yield return null;

            _targetArmorBreak = SynthTargetArmorBreak(sr);
            yield return null;
            _selfArmorBreak = SynthSelfArmorBreak(sr);
            yield return null;

            // B293 A3: the headshot tone. 2960 Hz (the F sharp three octaves over middle C) with two partials that are not in
            // tune with it, as a struck plate has them; 2 ms in, gone in 90 ms. Bright enough to be heard through a burst.
            _headTone = Synth("LR2_HF_HeadTone", 0.09f, sr, t =>
            {
                float a = Mathf.Clamp01(t / 0.002f) * Mathf.Exp(-t * 38f);
                return (Mathf.Sin(2f * Mathf.PI * 2960f * t) * 0.6f
                      + Mathf.Sin(2f * Mathf.PI * 4410f * t) * 0.22f * Mathf.Exp(-t * 30f)
                      + Mathf.Sin(2f * Mathf.PI * 6190f * t) * 0.12f * Mathf.Exp(-t * 60f)) * a;
            });
            yield return null;

            // B293 A4: the low layer of the kill: 62 falling to 50 Hz, 0.3 s. Small speakers do not play it; headphones and a
            // subwoofer do.
            _killSub = Synth("LR2_HF_KillSub", 0.3f, sr, t =>
            {
                float f = Mathf.Lerp(62f, 50f, Mathf.Clamp01(t * 6f));
                return Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Clamp01(t / 0.006f) * Mathf.Exp(-t * 9f) * 0.9f;
            });
            yield return null;

            _killTail = SynthKillTail("LR2_HF_KillTail", 0.3f, sr, 13f);
            yield return null;
            _killTailLong = SynthKillTail("LR2_HF_KillTailLong", 0.5f, sr, 7.5f);
            yield return null;
        }

        /// <summary>B293 A4: what rings out after a kill: two low tones a fifth apart and dull noise, heard again three times as
        /// from near walls (23, 41 and 67 ms later), fading at <paramref name="fade"/> per second.</summary>
        private static AudioClip SynthKillTail(string name, float seconds, int sr, float fade)
        {
            int n = Mathf.RoundToInt(seconds * sr);
            var dry = new float[n];
            var rng = new System.Random(2931);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                lp += ((float)(rng.NextDouble() * 2.0 - 1.0) - lp) * 0.11f;            // noise under about 800 Hz
                float tone = Mathf.Sin(2f * Mathf.PI * 185f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 277.5f * t) * 0.32f;
                dry[i] = (tone * Mathf.Exp(-t * fade * 1.4f) + lp * 1.6f * Mathf.Exp(-t * fade * 2.2f)) * Mathf.Clamp01(t / 0.004f);
            }
            var data = new float[n];
            int[] taps = { 0, (int)(0.023f * sr), (int)(0.041f * sr), (int)(0.067f * sr) };
            float[] gains = { 1f, 0.5f, 0.36f, 0.26f };
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                for (int k = 0; k < taps.Length; k++)
                    if (i >= taps[k]) sum += dry[i - taps[k]] * gains[k];
                float fadeOut = Mathf.Clamp01((n - i) / (sr * 0.03f));
                data[i] = Mathf.Clamp(sum * 0.55f * Mathf.Exp(-(i / (float)sr) * fade * 0.5f) * fadeOut, -0.98f, 0.98f);
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // Target armor break: bright, crisp ceramic/glass shatter + high confirm harmonic snap so breaking an enemy's plates pops cleanly.
        private static AudioClip SynthTargetArmorBreak(int sr)
        {
            var rng = new System.Random(4242);
            float prevNoise = 0f, crackle = 0f;
            return Synth("LR2_HF_TargetArmorBreak", 0.40f, sr, t =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = n - prevNoise;
                prevNoise = n;
                float crack = hp * Mathf.Exp(-t * 105f) * 0.90f;
                float split = t > 0.040f ? hp * Mathf.Exp(-(t - 0.040f) * 130f) * 0.65f : 0f;
                float chime = (Mathf.Sin(2f * Mathf.PI * 1480f * t) * 0.28f
                             + Mathf.Sin(2f * Mathf.PI * 2220f * t) * 0.24f
                             + Mathf.Sin(2f * Mathf.PI * 3520f * t) * 0.16f
                             + Mathf.Sin(2f * Mathf.PI * 5680f * t) * 0.10f) * Mathf.Exp(-t * 19f);
                if (rng.NextDouble() < 0.004 * Mathf.Exp(-t * 6.5f)) crackle = 0.50f + (float)rng.NextDouble() * 0.50f;
                crackle *= 0.92f;
                float shards = hp * crackle * 0.62f;
                float punch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(210f, 80f, Mathf.Clamp01(t * 18f)) * t) * Mathf.Exp(-t * 36f) * 0.38f;
                return (float)System.Math.Tanh((crack + split + chime + shards + punch) * 1.32f);
            });
        }

        // Self armor break: heavy close-chest vest rupture + muffled hollow ceramic crunch + two-tone armor-depleted warning drop.
        private static AudioClip SynthSelfArmorBreak(int sr)
        {
            var rng = new System.Random(8484);
            float lp = 0f, ripLp = 0f;
            return Synth("LR2_HF_SelfArmorBreak", 0.52f, sr, t =>
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Heavy chest impact & vest rip
                float chestF = Mathf.Lerp(190f, 44f, Mathf.Clamp01(t * 11f));
                float chest = (float)System.Math.Tanh(Mathf.Sin(2f * Mathf.PI * chestF * t) * 2.1f) * Mathf.Exp(-t * 16f) * 0.85f;
                ripLp += 0.14f * (n - ripLp);
                float hollow = (Mathf.Sin(2f * Mathf.PI * 410f * t) * 0.30f + Mathf.Sin(2f * Mathf.PI * 665f * t) * 0.22f) * Mathf.Exp(-t * 24f);
                float rip = ripLp * Mathf.Exp(-t * 14f) * 0.72f;
                // Distinct descending two-tone self warning pulse (520 Hz -> 310 Hz at t=0.14s)
                float toneF = t < 0.14f ? 520f : 310f;
                float toneLocal = t < 0.14f ? t : (t - 0.14f);
                float toneEnv = Mathf.Clamp01(toneLocal / 0.008f) * Mathf.Exp(-toneLocal * 9.5f);
                float alert = (Mathf.Sin(2f * Mathf.PI * toneF * toneLocal) * 0.36f + Mathf.Sin(2f * Mathf.PI * toneF * 0.5f * toneLocal) * 0.20f) * toneEnv;
                float combined = chest + hollow + rip + alert;
                lp += 0.28f * (combined - lp);
                return (float)System.Math.Tanh(lp * 1.35f);
            });
        }

        private static AudioClip Synth(string name, float seconds, int sr, System.Func<float, float> fn)
        {
            int n = Mathf.RoundToInt(seconds * sr);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float fadeOut = Mathf.Clamp01((n - i) / (sr * 0.01f));
                data[i] = Mathf.Clamp(fn(t) * fadeOut, -0.98f, 0.98f);
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ------------------------------------------------------------------ skull sprite
        private static void BuildSkullSprites()
        {
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_KillSkull" };
            var rim = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_KillSkullRim" };
            var px = new Color32[S * S];
            var rpx = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S * 2f - 1f;
                float v = (y + 0.5f) / S * 2f - 1f;
                float d = SkullSdf(u, v);
                float aa = 2f / S;
                byte a = (byte)(Mathf.Clamp01(0.5f - d / aa) * 255f);
                px[y * S + x] = new Color32(255, 255, 255, a);
                float ring = Mathf.Abs(Mathf.Sqrt(u * u + v * v) - 0.93f) - 0.045f;
                byte ra = (byte)(Mathf.Clamp01(0.5f - ring / aa) * 255f);
                rpx[y * S + x] = new Color32(255, 255, 255, ra);
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            rim.SetPixels32(rpx);
            rim.Apply(false, true);
            _skullSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _skullRimSprite = Sprite.Create(rim, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);

            const int P = 32;
            var ptex = new Texture2D(P, P, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_HitPip" };
            var ppx = new Color32[P * P];
            for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                float u = (x + 0.5f) / P * 2f - 1f;
                float v = (y + 0.5f) / P * 2f - 1f;
                float diamond = Mathf.Abs(Mathf.Abs(u) + Mathf.Abs(v) - 0.72f);
                float core = Mathf.Sqrt(u * u + v * v);
                float d = Mathf.Min(diamond - 0.08f, core - 0.16f);
                byte pa = (byte)(Mathf.Clamp01(0.5f - d / (2.5f / P)) * 255f);
                ppx[y * P + x] = new Color32(255, 255, 255, pa);
            }
            ptex.SetPixels32(ppx);
            ptex.Apply(false, true);
            _pipSprite = Sprite.Create(ptex, new Rect(0, 0, P, P), new Vector2(0.5f, 0.5f), 100f);

            // Crisp expanding shockwave ring sprite
            const int R = 128;
            var rtex = new Texture2D(R, R, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_ShockRing" };
            var rrpx = new Color32[R * R];
            for (int y = 0; y < R; y++)
            for (int x = 0; x < R; x++)
            {
                float u = (x + 0.5f) / R * 2f - 1f;
                float v = (y + 0.5f) / R * 2f - 1f;
                float dist = Mathf.Sqrt(u * u + v * v);
                float band = Mathf.Abs(dist - 0.88f) - 0.045f;
                float a = Mathf.Clamp01(0.5f - band / (3f / R));
                // subtle 8-notch tactical accent around the ring
                float ang = Mathf.Atan2(v, u);
                float notch = 0.82f + 0.18f * Mathf.Cos(ang * 8f);
                rrpx[y * R + x] = new Color32(255, 255, 255, (byte)(a * notch * 255f));
            }
            rtex.SetPixels32(rrpx);
            rtex.Apply(false, true);
            _ringSprite = Sprite.Create(rtex, new Rect(0, 0, R, R), new Vector2(0.5f, 0.5f), 100f);

            // Soft center impact flare / skull halo glow
            const int F = 64;
            var ftex = new Texture2D(F, F, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_ImpactFlare" };
            var fpx = new Color32[F * F];
            for (int y = 0; y < F; y++)
            for (int x = 0; x < F; x++)
            {
                float u = (x + 0.5f) / F * 2f - 1f;
                float v = (y + 0.5f) / F * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v);
                float falloff = Mathf.Clamp01(1f - d);
                float a = falloff * falloff * falloff;
                fpx[y * F + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            ftex.SetPixels32(fpx);
            ftex.Apply(false, true);
            _flareSprite = Sprite.Create(ftex, new Rect(0, 0, F, F), new Vector2(0.5f, 0.5f), 100f);

            // Peripheral-only screen-edge flash vignette (center 84% is 100% transparent so sightline & reticle stay untouched)
            const int E = 256;
            var etex = new Texture2D(E, E, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_EdgeFlash" };
            var epx = new Color32[E * E];
            for (int y = 0; y < E; y++)
            for (int x = 0; x < E; x++)
            {
                float u = (x + 0.5f) / E * 2f - 1f;
                float v = (y + 0.5f) / E * 2f - 1f;
                float r = Mathf.Sqrt(u * u * 0.78f + v * v * 0.92f);
                float edge = Mathf.SmoothStep(0.84f, 1.36f, r);
                float a = edge * edge * edge;
                epx[y * E + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            etex.SetPixels32(epx);
            etex.Apply(false, true);
            _edgeSprite = Sprite.Create(etex, new Rect(0, 0, E, E), new Vector2(0.5f, 0.5f), 100f);

            // Sleek tapered razor dart blade: sharp pointy inner needle at u=-1, crisp chamfered body, feathered tail at u=+1
            const int DW = 128, DH = 32;
            var dtex = new Texture2D(DW, DH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_SleekDart" };
            var dpx = new Color32[DW * DH];
            for (int y = 0; y < DH; y++)
            for (int x = 0; x < DW; x++)
            {
                float u = (x + 0.5f) / DW * 2f - 1f;
                float v = (y + 0.5f) / DH * 2f - 1f;
                float t01 = (u + 1f) * 0.5f;
                float halfH = t01 < 0.22f ? Mathf.Lerp(0.08f, 0.86f, t01 / 0.22f) : Mathf.Lerp(0.86f, 0.26f, (t01 - 0.22f) / 0.78f);
                float endCap = Mathf.Max(u - 0.94f, -0.96f - u);
                float dy = Mathf.Abs(v) - halfH;
                float sdf = Mathf.Max(dy, endCap * 2.5f);
                byte da = (byte)(Mathf.Clamp01(0.5f - sdf / 0.14f) * 255f);
                dpx[y * DW + x] = new Color32(255, 255, 255, da);
            }
            dtex.SetPixels32(dpx);
            dtex.Apply(false, true);
            _dartSprite = Sprite.Create(dtex, new Rect(0, 0, DW, DH), new Vector2(0.5f, 0.5f), 100f);

            // Razor 45-degree precision diamond bracket for Headshots
            const int DM = 128;
            var dmtex = new Texture2D(DM, DM, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_HeadDiamond" };
            var dmpx = new Color32[DM * DM];
            for (int y = 0; y < DM; y++)
            for (int x = 0; x < DM; x++)
            {
                float u = (x + 0.5f) / DM * 2f - 1f;
                float v = (y + 0.5f) / DM * 2f - 1f;
                float manh = Mathf.Abs(u) + Mathf.Abs(v);
                float frame = Mathf.Abs(manh - 0.80f) - 0.044f;
                byte dma = (byte)(Mathf.Clamp01(0.5f - frame / (3.0f / DM)) * 255f);
                dmpx[y * DM + x] = new Color32(255, 255, 255, dma);
            }
            dmtex.SetPixels32(dmpx);
            dmtex.Apply(false, true);
            _diamondSprite = Sprite.Create(dmtex, new Rect(0, 0, DM, DM), new Vector2(0.5f, 0.5f), 100f);

            // Crisp hairline shockwave ring (zero fuzzy glow)
            const int TR = 128;
            var trtex = new Texture2D(TR, TR, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_ThinRing" };
            var trpx = new Color32[TR * TR];
            for (int y = 0; y < TR; y++)
            for (int x = 0; x < TR; x++)
            {
                float u = (x + 0.5f) / TR * 2f - 1f;
                float v = (y + 0.5f) / TR * 2f - 1f;
                float dist = Mathf.Sqrt(u * u + v * v);
                float band = Mathf.Abs(dist - 0.90f) - 0.028f;
                byte tra = (byte)(Mathf.Clamp01(0.5f - band / (2.5f / TR)) * 255f);
                trpx[y * TR + x] = new Color32(255, 255, 255, tra);
            }
            trtex.SetPixels32(trpx);
            trtex.Apply(false, true);
            _thinRingSprite = Sprite.Create(trtex, new Rect(0, 0, TR, TR), new Vector2(0.5f, 0.5f), 100f);

            // Split tactical shield halves (jagged diagonal crack along center) for Armor Break
            const int SW = 64, SH = 80;
            var sltex = new Texture2D(SW, SH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_ShieldLeft" };
            var srtex = new Texture2D(SW, SH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_ShieldRight" };
            var slpx = new Color32[SW * SH];
            var srpx = new Color32[SW * SH];
            for (int y = 0; y < SH; y++)
            for (int x = 0; x < SW; x++)
            {
                float u = (x + 0.5f) / SW * 2f - 1f;
                float v = (y + 0.5f) / SH * 2f - 1f;
                float halfW = v > 0.35f ? 0.72f : Mathf.Lerp(0.08f, 0.72f, (v + 0.85f) / 1.20f);
                float outer = Mathf.Max(Mathf.Abs(u) - halfW, Mathf.Max(v - 0.78f, -0.82f - v));
                float innerHole = Mathf.Max(Mathf.Abs(u) - halfW * 0.72f, Mathf.Max(v - 0.60f, -0.60f - v));
                float hollowShield = Mathf.Max(outer, -innerHole);
                float crack = Mathf.Sin(v * 9.5f) * 0.08f + (v > 0f ? 0.05f : -0.05f);
                float gapHalf = 0.075f;
                float dLeft = Mathf.Max(hollowShield, u - (crack - gapHalf));
                float dRight = Mathf.Max(hollowShield, (crack + gapHalf) - u);
                slpx[y * SW + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - dLeft / 0.05f) * 255f));
                srpx[y * SW + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - dRight / 0.05f) * 255f));
            }
            sltex.SetPixels32(slpx); sltex.Apply(false, true);
            srtex.SetPixels32(srpx); srtex.Apply(false, true);
            _shieldLeftSprite = Sprite.Create(sltex, new Rect(0, 0, SW, SH), new Vector2(0.5f, 0.5f), 100f);
            _shieldRightSprite = Sprite.Create(srtex, new Rect(0, 0, SW, SH), new Vector2(0.5f, 0.5f), 100f);

            // Geometric triple-vane tactical chevron wing for Headshot Kill crown
            const int WW = 64, WH = 48;
            var wtex = new Texture2D(WW, WH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_KillWing" };
            var wpx = new Color32[WW * WH];
            for (int y = 0; y < WH; y++)
            for (int x = 0; x < WW; x++)
            {
                float u = (x + 0.5f) / WW * 2f - 1f;
                float v = (y + 0.5f) / WH * 2f - 1f;
                float b1 = Mathf.Max(Mathf.Abs(v - (0.38f + u * 0.25f)) - 0.13f, Mathf.Abs(u - 0.05f) - 0.85f);
                float b2 = Mathf.Max(Mathf.Abs(v - (0.00f + u * 0.18f)) - 0.12f, Mathf.Abs(u - 0.00f) - 0.72f);
                float b3 = Mathf.Max(Mathf.Abs(v - (-0.36f + u * 0.12f)) - 0.11f, Mathf.Abs(u + 0.10f) - 0.52f);
                float d = Mathf.Min(b1, Mathf.Min(b2, b3));
                wpx[y * WW + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - d / 0.07f) * 255f));
            }
            wtex.SetPixels32(wpx); wtex.Apply(false, true);
            _wingSprite = Sprite.Create(wtex, new Rect(0, 0, WW, WH), new Vector2(0.5f, 0.5f), 100f);

            // B3: headshot-kill badge art. Cracked skull = the skull silhouette with jagged crack gaps and a missing shard carved out;
            // target = a reticle (ring with cardinal gaps + crosshair ticks) drawn over the plain skull.
            var ctex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_KillSkullCracked" };
            var ttex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LR2_KillSkullTarget" };
            var cpx = new Color32[S * S];
            var tpx = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S * 2f - 1f;
                float v = (y + 0.5f) / S * 2f - 1f;
                float aa = 2f / S;
                float d = CrackedSkullSdf(u, v);
                cpx[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - d / aa) * 255f));
                float r = Mathf.Sqrt(u * u + v * v);
                float ang = Mathf.Atan2(v, u);
                // ring broken at the four cardinal directions (gap half-angle 0.17 rad)
                float cardinal = Mathf.Abs(Mathf.Repeat(ang + Mathf.PI * 0.25f, Mathf.PI * 0.5f) - Mathf.PI * 0.25f); // 0 at a cardinal axis
                float ringD = Mathf.Abs(r - 0.90f) - 0.04f;
                if (cardinal < 0.17f) ringD = Mathf.Max(ringD, 0.2f);
                // crosshair ticks from the ring inward at the cardinals
                float tickD = Mathf.Min(
                    Box(u, v - 0.78f, 0.032f, 0.20f, 0f), Mathf.Min(Box(u, v + 0.78f, 0.032f, 0.20f, 0f),
                    Mathf.Min(Box(u - 0.78f, v, 0.20f, 0.032f, 0f), Box(u + 0.78f, v, 0.20f, 0.032f, 0f))));
                float td = Mathf.Min(ringD, tickD);
                tpx[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - td / aa) * 255f));
            }
            ctex.SetPixels32(cpx); ctex.Apply(false, true);
            ttex.SetPixels32(tpx); ttex.Apply(false, true);
            _skullCrackedSprite = Sprite.Create(ctex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _skullTargetSprite = Sprite.Create(ttex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float SkullSdf(float u, float v)
        {
            float cranium = Ellipse(u, v - 0.18f, 0.62f, 0.56f);
            float jaw = Box(u, v + 0.42f, 0.34f, 0.2f, 0.12f);
            float cheeks = Box(u, v + 0.12f, 0.48f, 0.2f, 0.18f);
            float shape = Mathf.Min(cranium, Mathf.Min(jaw, cheeks));

            float eyeL = Ellipse(u + 0.24f, v - 0.08f, 0.17f, 0.15f);
            float eyeR = Ellipse(u - 0.24f, v - 0.08f, 0.17f, 0.15f);
            float nose = Triangle(u, v + 0.17f, 0.075f, 0.1f);
            float holes = Mathf.Min(Mathf.Min(eyeL, eyeR), nose);

            float teeth = 1f;
            for (int i = -2; i <= 2; i++)
                teeth = Mathf.Min(teeth, Box(u - i * 0.13f, v + 0.45f, 0.018f, 0.13f, 0f));
            float bite = Box(u, v + 0.4f, 0.3f, 0.016f, 0f);
            holes = Mathf.Min(holes, Mathf.Min(teeth, bite));

            return Mathf.Max(shape, -holes);
        }

        private static readonly Vector2[] CrackPts =
        {
            new Vector2(0.14f, 0.80f), new Vector2(0.03f, 0.55f), new Vector2(0.15f, 0.40f), new Vector2(0.05f, 0.22f), new Vector2(0.10f, 0.05f), // main fissure down to the eye
            new Vector2(0.03f, 0.55f), new Vector2(-0.19f, 0.47f), new Vector2(-0.32f, 0.33f),                                                     // left branch
            new Vector2(0.15f, 0.40f), new Vector2(0.36f, 0.31f), new Vector2(0.42f, 0.15f),                                                       // right branch
        };

        /// <summary>The skull with jagged crack gaps (tapering) and a missing shard at the upper right.</summary>
        private static float CrackedSkullSdf(float u, float v)
        {
            float d = SkullSdf(u, v);
            var p = new Vector2(u, v);
            float crack = 1f;
            // segments: main (0-4), left (5-7), right (8-10)
            for (int i = 0; i < 4; i++) crack = Mathf.Min(crack, SegDist(p, CrackPts[i], CrackPts[i + 1]) - Mathf.Lerp(0.034f, 0.016f, i / 3f));
            for (int i = 5; i < 7; i++) crack = Mathf.Min(crack, SegDist(p, CrackPts[i], CrackPts[i + 1]) - Mathf.Lerp(0.026f, 0.014f, (i - 5) / 1f));
            for (int i = 8; i < 10; i++) crack = Mathf.Min(crack, SegDist(p, CrackPts[i], CrackPts[i + 1]) - Mathf.Lerp(0.026f, 0.014f, (i - 8) / 1f));
            // the missing shard: a jagged wedge knocked out of the right of the cranium, bounded by the main fissure
            float shard = Mathf.Min(
                TriDist(p, new Vector2(0.20f, 0.84f), new Vector2(0.70f, 0.62f), new Vector2(0.38f, 0.46f)),
                TriDist(p, new Vector2(0.38f, 0.46f), new Vector2(0.70f, 0.62f), new Vector2(0.62f, 0.34f)));
            return Mathf.Max(d, -Mathf.Min(crack, shard));
        }

        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude;
        }

        /// <summary>Signed distance to a triangle (negative inside).</summary>
        private static float TriDist(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float s = Mathf.Sign((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
            float d = Mathf.Min(SegDist(p, a, b), Mathf.Min(SegDist(p, b, c), SegDist(p, c, a)));
            float e1 = s * ((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x));
            float e2 = s * ((c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x));
            float e3 = s * ((a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x));
            bool inside = e1 >= 0f && e2 >= 0f && e3 >= 0f;
            return inside ? -d : d;
        }

        private static float Ellipse(float x, float y, float rx, float ry)
        {
            float k = Mathf.Sqrt((x * x) / (rx * rx) + (y * y) / (ry * ry));
            return (k - 1f) * Mathf.Min(rx, ry);
        }

        private static float Box(float x, float y, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(x) - hx + r, qy = Mathf.Abs(y) - hy + r;
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float Triangle(float x, float y, float w, float h)
        {
            float k = (h - y) / (2f * h);
            float edge = Mathf.Abs(x) - w * Mathf.Clamp01(k);
            return Mathf.Max(edge, Mathf.Max(-h - y, y - h));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            _replayOverlay = null;
            _surfaceLib = null;
            _bodyPunch = _headCrack = _killSlam = _killStamp = _targetArmorBreak = _selfArmorBreak = null;
            _headTone = _killSub = _killTail = _killTailLong = null;
            s_making = null;
            SelfArmorBreakCount = 0;
            TargetArmorBreakCount = 0;
            _skullSprite = _skullRimSprite = _pipSprite = _ringSprite = _flareSprite = _edgeSprite = null;
            _dartSprite = _diamondSprite = _thinRingSprite = _shieldLeftSprite = _shieldRightSprite = _wingSprite = null;
            _skullCrackedSprite = _skullTargetSprite = null;
        }
    }
}
