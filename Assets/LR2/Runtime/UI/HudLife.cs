using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// B243: gives the in-match HUD small reactions to what the player does or what happens to the player. Every motion
    /// starts from an event or from a change of a game value (a shot, a reload, a hit taken, a kill, a landing, a weapon
    /// switch, entering a zone). When nothing happens, nothing moves: there is no idle loop, no noise and no timer-driven
    /// wobble in this file.
    /// <para>
    /// Why a separate component: <see cref="HUDController"/> already rewrites most values every frame (text, colours, fills).
    /// This component runs in LateUpdate, after those writes, and only touches what the HUD does not own: local scale, and
    /// the position of elements the HUD places once. A position offset is applied as a difference to the position it finds
    /// (see <c>Element.Apply</c>), so a layout group or <c>ApplyHudLayout</c> that moves the element in between does not
    /// leave a permanent shift behind.
    /// </para>
    /// <para>
    /// Time: unscaled, like the rest of the HUD. The springs are solved exactly (B256), so they move the same at 25 and at 165
    /// frames per second; the old step by step version grew instead of settling below about 31 frames per second, and the kill
    /// feed shook. Strength: <see cref="LR2Settings.HudMotion"/> (0 = off, 1 = full). Off in scripted runs (benchmarks,
    /// captures) unless <see cref="runInAutomatedRuns"/> or <c>-lr2HudMotion</c> is set. Bots and the world are never touched.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HudLife : MonoBehaviour
    {
        [Header("Switches (each group can be turned off on its own)")]
        public bool ammoMotion = true;
        public bool barMotion = true;
        public bool feedAndScoreMotion = true;
        public bool crosshairMotion = true;
        public bool turnLagMotion = true;
        public bool objectiveMotion = true;
        [Tooltip("Scripted runs (benchmark, media capture, QA) keep the HUD exactly as before when this is off.")]
        public bool runInAutomatedRuns = false;

        [Header("Ammo")]
        [Tooltip("Scale added to the magazine digits on each shot (0.12 = 12 %).")]
        public float shotKick = 0.12f;
        public float shotKickLow = 0.22f;
        [Tooltip("Magazine fraction at or below which the low-ammo warning pops (the HUD uses 0.3 for its colour change).")]
        public float lowMagFraction = 0.3f;
        [Tooltip("B271: pixels per second the magazine number is thrown up by a round of a gun with the punch of a carbine (0.3); heavier guns throw it further.")]
        public float shotLiftPxPerSec = 220f;
        [Tooltip("B271: pixels per second the number is thrown sideways, towards where the spray leans.")]
        public float shotLeanPxPerSec = 110f;
        [Tooltip("B271: brightness of what is left in the gun while the magazine is out.")]
        public float magOutAlpha = 0.35f;
        [Tooltip("B271: seconds the old number takes to drop away when the magazine comes out.")]
        public float magOutFade = 0.09f;
        public float weaponNameSlidePx = 48f;
        public float dryShakePxPerSec = 200f;

        [Header("Bars")]
        [Tooltip("Seconds the ghost segment waits after a hit before it drains.")]
        public float ghostHoldSeconds = 0.45f;
        [Tooltip("Bar fraction per second that the ghost segment drains after the wait.")]
        public float ghostDrainPerSecond = 0.55f;
        public float hitFlashSeconds = 0.22f;
        public Color healthGhostColor = new Color(1f, 0.86f, 0.78f, 0.9f);
        public Color armorGhostColor = new Color(0.85f, 0.95f, 1f, 0.9f);

        [Header("Kill feed and score")]
        public float feedSlidePx = 90f;
        public float ownKillKick = 0.15f;
        public float scoreKick = 0.2f;
        public float ownKillScoreKick = 0.3f;
        public float popupKick = 0.4f;

        [Header("Crosshair")]
        public float jumpOpen = 0.07f;
        public float slideOpen = 0.06f;
        public float landOpenMin = 0.05f;
        public float landOpenMax = 0.2f;
        public float killPinch = 0.14f;

        [Header("Turn lag (compass labels and minimap panel)")]
        [Tooltip("Pixels of compass lag per degree per second of turn rate.")]
        public float compassLagPxPerDegSec = 0.045f;
        public float compassLagMaxPx = 16f;
        public float minimapSwayPxPerDegSec = 0.02f;
        public float minimapSwayMaxPx = 5f;

        // ------------------------------------------------------------------ springs
        private const float PunchK = 900f, PunchC = 33f;   // about 30 rad/s, damping ratio 0.55: one small overshoot, rest in ~280 ms
        private const float SlideK = 700f, SlideC = 50f;   // damping ratio 0.95: no visible overshoot, rest in ~220 ms

        private struct Spring
        {
            public float x, v;
            public bool AtRest => x == 0f && v == 0f;

            /// <summary>Moves by dt seconds. This is the closed solution of x'' = k (target - x) - c x', so no step is too long for it.</summary>
            public void Step(float dt, float k, float c, float target, float eps)
            {
                if (dt > 0f && (x != target || v != 0f))
                {
                    float y = x - target, a = 0.5f * c, d = k - a * a, e = Mathf.Exp(-a * dt), ny, nv;
                    if (d > 1e-3f)
                    {
                        float w = Mathf.Sqrt(d), cs = Mathf.Cos(w * dt), sn = Mathf.Sin(w * dt) / w;
                        ny = e * (y * cs + (v + a * y) * sn);
                        nv = e * (v * cs - (a * v + k * y) * sn);
                    }
                    else if (d < -1e-3f)
                    {
                        // e^(-a t) cosh and sinh are taken together: each alone overflows for a long step
                        float w = Mathf.Sqrt(-d), p = Mathf.Exp((w - a) * dt), q = Mathf.Exp((-w - a) * dt);
                        float ch = 0.5f * (p + q), sh = 0.5f * (p - q) / w;
                        ny = y * ch + (v + a * y) * sh;
                        nv = v * ch - (a * v + k * y) * sh;
                    }
                    else
                    {
                        float m = v + a * y;
                        ny = e * (y + m * dt);
                        nv = e * (v - a * m * dt);
                    }
                    x = target + ny;
                    v = nv;
                }
                if (Mathf.Abs(x - target) < eps && Mathf.Abs(v) < eps * 20f) { x = target; v = 0f; }
            }
        }

        /// <summary>One animated UI rectangle: a scale punch, a vertical flip, and an x/y offset. Pooled, no allocation after Init.</summary>
        private sealed class Element
        {
            public RectTransform rt;
            public bool usePos;
            public Spring scale, flip, offX, offY;
            public float offK = SlideK, offC = SlideC;
            private Vector3 _baseScale = Vector3.one;
            private Vector2 _expected, _applied;
            private bool _hasExpected, _dirty;

            public bool Live => rt != null;
            public bool AtRest => scale.AtRest && flip.AtRest && offX.AtRest && offY.AtRest;

            public void Bind(RectTransform r, bool position)
            {
                rt = r;
                usePos = position;
                scale = default; flip = default; offX = default; offY = default;
                _baseScale = r != null ? r.localScale : Vector3.one;
                _expected = _applied = Vector2.zero;
                _hasExpected = _dirty = false;
            }

            /// <summary>Starts a scale punch (positive = grows then settles, negative = shrinks then settles).</summary>
            public void Pop(float amount)
            {
                scale.x = amount >= 0f ? Mathf.Max(scale.x, amount) : Mathf.Min(scale.x, amount);
                scale.v = 0f;
            }

            public void Step(float dt, float targetX)
            {
                if (rt == null) return;
                scale.Step(dt, PunchK, PunchC, 0f, 0.002f);
                flip.Step(dt, PunchK, PunchC, 0f, 0.002f);
                offX.Step(dt, offK, offC, targetX, 0.05f);
                offY.Step(dt, offK, offC, 0f, 0.05f);
            }

            public void Release()
            {
                scale = default; flip = default; offX = default; offY = default;
                Apply();
            }

            public void Apply()
            {
                if (rt == null) return;
                bool rest = AtRest;
                if (rest && !_dirty) return;
                float s = Mathf.Max(0.05f, 1f + scale.x);
                float f = Mathf.Max(0.05f, 1f + flip.x);
                rt.localScale = new Vector3(_baseScale.x * s, _baseScale.y * s * f, _baseScale.z);
                if (usePos)
                {
                    Vector2 cur = rt.anchoredPosition;
                    if (_hasExpected && (cur - _expected).sqrMagnitude > 0.0001f) _applied = Vector2.zero; // someone else moved it
                    Vector2 basePos = cur - _applied;
                    Vector2 off = new Vector2(offX.x, offY.x);
                    Vector2 np = basePos + off;
                    rt.anchoredPosition = np;
                    _expected = np;
                    _applied = off;
                    _hasExpected = true;
                }
                _dirty = !rest;
            }
        }

        /// <summary>Ghost segment (behind) and hit flash (above) for one filled bar.</summary>
        private sealed class BarFx
        {
            public Image src, ghost, flash;
            public Color ghostColor = Color.white;
            public float ghostValue = 1f, lastN = -1f, holdUntil, flashT;

            public bool Ready => src != null && ghost != null;

            public void Create(Image source, Color color)
            {
                src = source;
                ghostColor = color;
                ghost = Clone(source, source.name + "_Ghost", color, false);
                flash = Clone(source, source.name + "_Flash", Color.white, true);
                ghost.enabled = flash.enabled = false;
            }

            private static Image Clone(Image s, string name, Color color, bool above)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                var rt = (RectTransform)go.transform;
                var srt = s.rectTransform;
                rt.SetParent(srt.parent, false);
                rt.anchorMin = srt.anchorMin;
                rt.anchorMax = srt.anchorMax;
                rt.pivot = srt.pivot;
                rt.anchoredPosition = srt.anchoredPosition;
                rt.sizeDelta = srt.sizeDelta;
                rt.localScale = srt.localScale;
                rt.localRotation = srt.localRotation;
                var img = go.GetComponent<Image>();
                img.sprite = s.sprite;
                img.type = s.type;
                img.fillMethod = s.fillMethod;
                img.fillOrigin = s.fillOrigin;
                img.fillClockwise = s.fillClockwise;
                img.fillAmount = s.fillAmount;
                img.color = color;
                img.raycastTarget = false;
                int idx = s.transform.GetSiblingIndex();
                rt.SetSiblingIndex(above ? idx + 1 : idx); // ghost takes the bar's slot (so the bar is drawn over it), flash sits right above the bar
                return img;
            }

            /// <summary>Returns the change of the bar value since the last call (negative = damage, positive = gain).</summary>
            public float Tick(float n, float dt, float now, bool show, float hold, float drain, float flashSeconds)
            {
                if (!Ready) return 0f;
                bool on = show && src.isActiveAndEnabled;
                if (!on || lastN < 0f)
                {
                    ghost.enabled = false;
                    flash.enabled = false;
                    ghostValue = n;
                    lastN = on ? n : -1f;
                    flashT = 0f;
                    return 0f;
                }
                float d = n - lastN;
                lastN = n;
                if (d < -0.0005f)
                {
                    holdUntil = now + hold;
                    flashT = Mathf.Clamp01(0.5f - d * 4f);
                }
                else if (d > 0.04f)
                {
                    flashT = Mathf.Max(flashT, 0.45f);
                }
                if (n >= ghostValue) ghostValue = Mathf.Min(n, Mathf.Max(ghostValue, src.fillAmount));
                else if (now >= holdUntil) ghostValue = Mathf.Max(n, ghostValue - drain * dt);
                flashT = Mathf.Max(0f, flashT - dt / Mathf.Max(0.05f, flashSeconds));

                float a = src.color.a;
                ghost.enabled = ghostValue > src.fillAmount + 0.002f;
                ghost.fillAmount = ghostValue;
                ghost.color = new Color(ghostColor.r, ghostColor.g, ghostColor.b, ghostColor.a * a);
                flash.enabled = flashT > 0.002f;
                flash.fillAmount = src.fillAmount;
                flash.color = new Color(1f, 1f, 1f, flashT * 0.5f * a);
                return d;
            }

            public void Hide()
            {
                if (ghost != null) ghost.enabled = false;
                if (flash != null) flash.enabled = false;
                lastN = -1f;
                flashT = 0f;
            }
        }

        /// <summary>
        /// One line of the kill feed. This component places the lines itself while it runs (B256). Before, the feed's layout group
        /// placed them and this component added an offset on top; the group wrote its own positions again whenever a line was
        /// removed, after the offset of that frame, so the lines jumped to their end position for one frame and back.
        /// </summary>
        private sealed class FeedRow
        {
            public RectTransform rt;
            public Spring x, y, pop;
            public float height;
        }

        // ------------------------------------------------------------------ state
        private HUDController _hud;
        private float _amp = 1f;
        private bool _released;

        private SoldierController _soldier;
        private SoldierMovement _move;
        private LR2Firearm _gun;

        private readonly Element _mag = new Element(), _reserve = new Element(), _fireMode = new Element(), _weaponName = new Element();
        private readonly Element _reloadBar = new Element(), _prompt = new Element();
        private readonly Element _healthText = new Element(), _armorText = new Element();
        private readonly Element _cross = new Element(), _score = new Element(), _enemyScore = new Element();
        private readonly Element _flag = new Element(), _center = new Element(), _map = new Element();
        private readonly Element[] _fixed = new Element[14];
        private readonly System.Collections.Generic.List<FeedRow> _rows = new System.Collections.Generic.List<FeedRow>(12);
        private VerticalLayoutGroup _feedLayout;
        private readonly Element[] _popups = new Element[8];
        private readonly BarFx _healthBar = new BarFx(), _armorBar = new BarFx();
        private float _feedSpacing = 4f;

        private int _lastMag = -1, _lastReserve = -1, _lastMode = -1;
        private float _lastShotAt = -10f, _lastDryAt = -10f;
        // B271: the reload as the numbers show it
        private enum Stage { None, Started, Out, In }
        private Stage _stage;
        private float _outAt;
        private int _chamber, _after, _reserveAfter;
        private bool _bolted, _seated, _faded;

        private bool _hasYaw;
        private float _lastYaw, _turnRate, _mapTarget;
        private Spring _compassLag;

        private int _lastInside = -1, _lastZoneState = -1, _lastCount = -1;
        private bool _lastAlive = true;
        private bool _flagSearched;

        private static string[] _digits;

        /// <summary>Pixels the HUD adds to every compass label so the strip trails a fast turn and settles. 0 when off.</summary>
        public float CompassLagPx => isActiveAndEnabled && turnLagMotion && _amp > 0.001f ? _compassLag.x : 0f;

        // ------------------------------------------------------------------ setup
        /// <summary>Adds the component next to the HUD controller and binds the HUD's elements. Called once from HUDController.Awake.</summary>
        public static HudLife Attach(HUDController hud)
        {
            if (hud == null) return null;
            var life = hud.GetComponent<HudLife>();
            if (life == null) life = hud.gameObject.AddComponent<HudLife>();
            life.Init(hud);
            return life;
        }

        private void Awake()
        {
            if (!Allowed) enabled = false;
        }

        private bool Allowed => !LR2RunFlags.IsAutomatedRun || runInAutomatedRuns || LR2RunFlags.HasFlag("-lr2HudMotion");

        /// <summary>True while this component places the kill feed lines (the HUD then lets a surplus line fade instead of cutting it).</summary>
        public bool PlacesFeed => isActiveAndEnabled && _feedLayout != null && !_feedLayout.enabled;

        private void Init(HUDController hud)
        {
            _hud = hud;
            for (int i = 0; i < _popups.Length; i++) _popups[i] = new Element();

            _mag.Bind(Rt(hud.magText), true);
            _mag.offK = PunchK; _mag.offC = 26f; // the dry-fire shake should ring a little
            _reserve.Bind(Rt(hud.reserveText), false);
            _fireMode.Bind(Rt(hud.fireModeText), false);
            _weaponName.Bind(Rt(hud.weaponName), true);
            _reloadBar.Bind(hud.reloadBarRoot, false);
            _prompt.Bind(Rt(hud.reloadPrompt), false);
            _healthText.Bind(Rt(hud.healthText), false);
            _cross.Bind(hud.crosshairGroup != null ? hud.crosshairGroup.transform as RectTransform : null, false);
            _score.Bind(Rt(hud.myScoreText), false);
            _enemyScore.Bind(Rt(hud.enemyScoreText), false);
            _center.Bind(Rt(hud.centerText), false);
            _map.Bind(MinimapRoot(hud), true);
            _map.offK = 220f; _map.offC = 30f;

            _fixed[0] = _mag; _fixed[1] = _reserve; _fixed[2] = _fireMode; _fixed[3] = _weaponName; _fixed[4] = _reloadBar;
            _fixed[5] = _prompt; _fixed[6] = _healthText; _fixed[7] = _armorText; _fixed[8] = _cross; _fixed[9] = _score;
            _fixed[10] = _enemyScore; _fixed[11] = _flag; _fixed[12] = _center; _fixed[13] = _map;

            if (hud.healthFill != null) _healthBar.Create(hud.healthFill, healthGhostColor);

            if (hud.killFeedRoot != null)
            {
                _feedLayout = hud.killFeedRoot.GetComponent<VerticalLayoutGroup>();
                if (_feedLayout != null) _feedSpacing = _feedLayout.spacing;
                if (_feedLayout != null && isActiveAndEnabled) _feedLayout.enabled = false;
            }
            RefreshSettings();
        }

        private static RectTransform Rt(Graphic g) => g != null ? g.rectTransform : null;

        /// <summary>The minimap widget the HUD moves in ApplyHudLayout (rotator's parent's parent), same lookup as the HUD.</summary>
        private static RectTransform MinimapRoot(HUDController hud) =>
            hud.minimapRotator != null && hud.minimapRotator.parent != null ? hud.minimapRotator.parent.parent as RectTransform : null;

        private void OnEnable()
        {
            if (!Allowed) { enabled = false; return; }
            if (_feedLayout != null) _feedLayout.enabled = false;
            LR2Settings.Changed += RefreshSettings;
            GameEvents.Killed += OnKilled;
            GameEvents.ScoreAwarded += OnScore;
            GameEvents.MatchStateChanged += OnMatchState;
            RefreshSettings();
        }

        private void OnDisable()
        {
            LR2Settings.Changed -= RefreshSettings;
            GameEvents.Killed -= OnKilled;
            GameEvents.ScoreAwarded -= OnScore;
            GameEvents.MatchStateChanged -= OnMatchState;
            UnhookSoldier();
            UnhookGun();
            _soldier = null;
            _gun = null;
            _rows.Clear();
            if (_feedLayout != null) _feedLayout.enabled = true; // the feed lines go back to the layout group
        }

        private void RefreshSettings()
        {
            _amp = Mathf.Clamp01(LR2Settings.HudMotion);
        }

        // ------------------------------------------------------------------ event hooks (each one only starts a motion)
        private void RebindSoldier(SoldierController s)
        {
            UnhookSoldier();
            _soldier = s;
            _hasYaw = false;
            if (s != null) s.ItemEquipped += OnItemEquipped;
            HookMovement();
        }

        private void UnhookSoldier()
        {
            if (_soldier != null) _soldier.ItemEquipped -= OnItemEquipped;
            UnhookMovement();
        }

        private void UnhookMovement()
        {
            if (_move != null)
            {
                _move.Jumped -= OnJumped;
                _move.Landed -= OnLanded;
                _move.SlideStarted -= OnSlide;
            }
            _move = null;
        }

        private void HookMovement()
        {
            UnhookMovement();
            _move = _soldier != null ? _soldier.Movement : null;
            if (_move != null)
            {
                _move.Jumped += OnJumped;
                _move.Landed += OnLanded;
                _move.SlideStarted += OnSlide;
            }
        }

        private void RebindGun(LR2Firearm g)
        {
            UnhookGun();
            _gun = g;
            _lastMag = _lastReserve = _lastMode = -1;
            EndReloadShow(false);
            if (g != null)
            {
                g.Fired += OnFired;
                g.DryFired += OnDryFired;
                g.ReloadStarted += OnReloadStarted;
            }
        }

        private void UnhookGun()
        {
            if (_gun == null) return;
            _gun.Fired -= OnFired;
            _gun.DryFired -= OnDryFired;
            _gun.ReloadStarted -= OnReloadStarted;
        }

        private void OnItemEquipped(LR2Item item)
        {
            if (!ammoMotion || _amp <= 0f) return;
            _weaponName.offX.x = -weaponNameSlidePx * _amp;
            _mag.flip.x = -0.6f * _amp;
            _reserve.flip.x = -0.6f * _amp;
            _fireMode.Pop(0.25f * _amp);
        }

        private void OnFired()
        {
            if (!ammoMotion || _amp <= 0f) return;
            float now = Time.unscaledTime;
            bool low = _gun != null && _gun.AmmoInMagazine <= Mathf.Max(1, Mathf.CeilToInt(_gun.MagazineSize * lowMagFraction));
            float kick = low ? shotKickLow : shotKick;
            float fast = now - _lastShotAt < 0.06f ? 0.6f : 1f; // fast full-auto: smaller kicks, so the digits stay readable
            _lastShotAt = now;
            // B271: the round throws the number the way it throws the gun: by its own punch (a carbine about 0.3, the SVD 1.55,
            // each round a little different, B265) and towards the side the spray leans
            float punch = _gun != null ? Mathf.Sqrt(Mathf.Clamp(_gun.ShotPunch / 0.3f, 0.5f, 4f)) : 1f;
            _mag.Pop(kick * fast * Mathf.Lerp(1f, punch, 0.6f) * _amp);
            _mag.offY.v += shotLiftPxPerSec * punch * fast * _amp;
            if (_gun != null) _mag.offX.v += shotLeanPxPerSec * _gun.ShotLean * fast * _amp;
        }

        private void OnDryFired()
        {
            if (!ammoMotion || _amp <= 0f) return;
            float now = Time.unscaledTime;
            if (now - _lastDryAt < 0.2f) return;
            _lastDryAt = now;
            _mag.offX.v += dryShakePxPerSec * _amp;
            _prompt.Pop(0.2f * _amp);
        }

        private void OnReloadStarted()
        {
            if (!ammoMotion || _amp <= 0f) return;
            _reloadBar.Pop(-0.3f * _amp);
            _prompt.Pop(0.15f * _amp);
            // B271: the number dips as the gun tips for the reload
            EndReloadShow(false);
            _stage = Stage.Started;
            _mag.offY.v -= 260f * _amp;
        }

        /// <summary>
        /// B271 (user 12-16: "after reload dont make the bullet number count up ... make it look like an reload anim in the numbers too"):
        /// the number follows the hands on the reload cues the sounds use. Magazine out: the old count drops away and what is left in the gun
        /// (the round in the chamber) stays, dim. Magazine in: the new count comes up from below and seats. Bolt: a short punch.
        /// The HUD wrote the real numbers earlier in this frame; this overwrites them while the reload runs.
        /// </summary>
        private void ShowReload(float now)
        {
            var g = _gun;
            if (g == null || _hud.magText == null) return;
            if (!g.IsReloading)
            {
                if (_stage != Stage.None) EndReloadShow(true);
                return;
            }
            if (_stage == Stage.None) { _stage = Stage.Started; _mag.offY.v -= 260f * _amp; }
            float t = g.ReloadProgress;
            if (_stage == Stage.Started && t >= g.ReloadMagOutAt)
            {
                _stage = Stage.Out;
                _outAt = now;
                _faded = false;
                _chamber = g.RoundsInChamber;
                _mag.offY.v -= 520f * _amp;      // drops with the magazine
                _mag.Pop(-0.14f * _amp);
            }
            if (_stage == Stage.Out && t >= g.ReloadMagInAt)
            {
                _stage = Stage.In;
                _after = g.RoundsAfterReload;
                _reserveAfter = Mathf.Max(0, g.ReserveAmmo - (_after - g.AmmoInMagazine));
                _seated = true;
                _mag.offY.x = -14f * _amp;       // comes up from below ...
                _mag.offY.v = 0f;
                _mag.Pop(0.2f * _amp);           // ... and seats with one small overshoot
                _reserve.Pop(-0.16f * _amp);     // the rounds leave the reserve
                // a full magazine is no longer low: white now (the HUD sets its colour again when the real count changes)
                if (_after > Mathf.CeilToInt(g.MagazineSize * lowMagFraction)) _hud.magText.color = Color.white;
            }
            if (!_bolted && _stage == Stage.In && t >= g.ReloadBoltAt)
            {
                _bolted = true;
                _mag.Pop(0.12f * _amp);
                _mag.flip.x = -0.22f * _amp;
            }

            var cr = _hud.magText.canvasRenderer;
            if (_stage == Stage.Out)
            {
                float k = Mathf.Clamp01((now - _outAt) / Mathf.Max(0.02f, magOutFade));
                if (k < 1f) cr.SetAlpha(1f - k);                       // the old number, falling away
                else
                {
                    if (!_faded) { _faded = true; _mag.offY.x = -6f * _amp; _mag.offY.v = 0f; }
                    _hud.magText.text = Digits(_chamber);              // what is left in the gun
                    cr.SetAlpha(magOutAlpha);
                }
            }
            else if (_stage == Stage.In)
            {
                cr.SetAlpha(1f);
                _hud.magText.text = Digits(_after);
                if (_hud.reserveText != null) _hud.reserveText.text = Digits(_reserveAfter);
            }
        }

        /// <summary>Ends the reload display. <paramref name="settle"/>: the reload ended (finished or cut short) and the real numbers come back with a motion.</summary>
        private void EndReloadShow(bool settle)
        {
            var was = _stage;
            _stage = Stage.None;
            _bolted = _faded = _seated = false;
            if (_hud == null) return;
            if (_hud.magText != null) _hud.magText.canvasRenderer.SetAlpha(1f);
            if (was == Stage.In || was == Stage.Out)
            {
                // the HUD writes the reserve and the colour only when they change: put back the real numbers and their colour, in
                // case the reload was cut short after the new count was shown (weapon switch, death)
                if (_hud.reserveText != null && _gun != null) _hud.reserveText.text = Digits(_gun.ReserveAmmo);
                if (_gun != null && _hud.magText != null) _hud.magText.text = Digits(_gun.AmmoInMagazine);
                _hud.RedrawAmmo();
            }
            if (settle && was == Stage.Out && _amp > 0f)
            {
                // cut short before the magazine was in: the old number rises back
                _mag.offY.x = -8f * _amp;
                _mag.offY.v = 0f;
                _mag.Pop(0.08f * _amp);
            }
        }

        private void OnJumped()
        {
            if (crosshairMotion && _amp > 0f) _cross.Pop(jumpOpen * _amp);
        }

        private void OnLanded(float impact)
        {
            if (!crosshairMotion || _amp <= 0f || impact < 4f) return;
            _cross.Pop(Mathf.Lerp(landOpenMin, landOpenMax, Mathf.Clamp01((impact - 4f) / 10f)) * _amp);
        }

        private void OnSlide()
        {
            if (crosshairMotion && _amp > 0f) _cross.Pop(slideOpen * _amp);
        }

        private void OnKilled(KillEvent e)
        {
            var player = _hud != null ? _hud.LifePlayer : null;
            if (player == null || e.killer == null || _amp <= 0f) return;
            if (e.killer == player && e.victim != player)
            {
                if (feedAndScoreMotion) _score.Pop(ownKillScoreKick * _amp);
                if (crosshairMotion) _cross.Pop(-killPinch * _amp);
            }
            else if (feedAndScoreMotion && e.killer != player)
            {
                if (TeamUtil.AreHostile(player, e.killer)) _enemyScore.Pop(0.16f * _amp);
                else _score.Pop(0.12f * _amp);
            }
        }

        private void OnScore(ScoreEvent e)
        {
            if (!feedAndScoreMotion || _amp <= 0f || _hud == null || e.combatant == null || e.combatant != _hud.LifePlayer) return;
            _score.Pop(scoreKick * _amp);
        }

        private void OnMatchState(MatchStateEvent e)
        {
            if (objectiveMotion && _amp > 0f && e.current == MatchState.Playing) _center.Pop(0.3f * _amp);
        }

        /// <summary>Called by HUDController.OnKilled for the entry it just made: it slides in, older entries slide down into place.</summary>
        public void OnFeedEntry(RectTransform entry, bool ownKill)
        {
            if (!PlacesFeed || entry == null) return;
            float h = Mathf.Max(1f, entry.rect.height), w = entry.rect.width;
            // hung from the top right corner, and grows from its right edge: the text keeps its distance to the edge of the screen
            entry.anchorMin = entry.anchorMax = Vector2.one;
            entry.pivot = new Vector2(1f, 0.5f);
            entry.sizeDelta = new Vector2(w, h);
            var row = new FeedRow { rt = entry, height = h };
            row.y.x = -0.5f * h;
            if (feedAndScoreMotion && _amp > 0.001f)
            {
                row.x.x = feedSlidePx * _amp;
                if (ownKill) row.pop.x = ownKillKick * _amp;
            }
            _rows.Insert(0, row); // the newest line is on top
            PlaceRow(row);
        }

        private static void PlaceRow(FeedRow r)
        {
            r.rt.anchoredPosition = new Vector2(r.x.x, r.y.x);
            float s = Mathf.Max(0.05f, 1f + r.pop.x);
            r.rt.localScale = new Vector3(s, s, 1f);
        }

        private void StepFeed(float dt)
        {
            bool move = feedAndScoreMotion && _amp > 0.001f;
            float top = 0f;
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                if (r.rt == null) { _rows.RemoveAt(i--); continue; } // the HUD removed the line; the ones below move up
                float target = -(top + 0.5f * r.height);
                top += r.height + _feedSpacing;
                if (!move) { r.x = default; r.pop = default; r.y = default; r.y.x = target; }
                else
                {
                    r.x.Step(dt, SlideK, SlideC, 0f, 0.05f);
                    r.y.Step(dt, SlideK, SlideC, target, 0.05f);
                    r.pop.Step(dt, PunchK, PunchC, 0f, 0.002f);
                }
                PlaceRow(r);
            }
        }

        /// <summary>Called by HUDController.AddPopup: the score line pops in. The HUD still sets its position and alpha.</summary>
        public void OnPopup(RectTransform popup)
        {
            if (!isActiveAndEnabled || !feedAndScoreMotion || _amp <= 0f || popup == null) return;
            var slot = FreeSlot(_popups);
            slot.Bind(popup, false);
            slot.Pop(popupKick * _amp);
        }

        private static Element FreeSlot(Element[] pool)
        {
            for (int i = 0; i < pool.Length; i++)
                if (!pool[i].Live) return pool[i];
            for (int i = 0; i < pool.Length; i++)
                if (pool[i].AtRest) return pool[i];
            if (pool[0].Live) pool[0].Release();   // give the entry it moved its own place and size back
            return pool[0];
        }

        // ------------------------------------------------------------------ per frame
        private void LateUpdate()
        {
            if (_hud == null) return;
            // after a long hitch a motion still plays instead of being over before it was seen
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.06f);
            if (PlacesFeed) StepFeed(dt);
            if (_amp <= 0.001f)
            {
                if (!_released) ReleaseAll();
                return;
            }
            _released = false;
            float now = Time.unscaledTime;

            var soldier = _hud.LifeSoldier;
            if (soldier != _soldier) RebindSoldier(soldier);
            else if (_soldier != null && _soldier.Movement != _move) HookMovement();
            var gun = _soldier != null ? _soldier.ActiveFirearm : null;
            if (gun != _gun) RebindGun(gun);

            if (_armorText.rt == null && _hud.armorText != null)
            {
                // the armour text is cloned from the health text and may have copied its scale in the middle of a punch
                _hud.armorText.rectTransform.localScale = Vector3.one;
                _armorText.Bind(_hud.armorText.rectTransform, false);
            }
            if (_flag.rt == null && !_flagSearched) FindFlagHud();

            if (ammoMotion) SampleAmmo(now);
            if (ammoMotion) ShowReload(now);
            if (barMotion) SampleBars(dt, now);
            SampleObjective();
            SampleTurn(dt);
            StepAndApply(dt);
        }

        private void SampleAmmo(float now)
        {
            if (_gun == null || _soldier == null || _soldier.IsDead)
            {
                _lastMag = _lastReserve = _lastMode = -1;
                if (_stage != Stage.None) EndReloadShow(false);
                return;
            }
            int mag = _gun.AmmoInMagazine, reserve = _gun.ReserveAmmo, mode = (int)_gun.FireMode;
            if (_lastMag >= 0 && mag != _lastMag)
            {
                if (mag > _lastMag)
                {
                    // B271: no counting up. A reload has already seated its number; anything else (a shell, a pickup) gets a small punch.
                    if (_seated) _seated = false;
                    else _mag.Pop(shotKick * _amp);
                }
                else
                {
                    float size = Mathf.Max(1f, _gun.MagazineSize);
                    bool wasLow = _lastMag / size <= lowMagFraction;
                    bool isLow = mag / size <= lowMagFraction;
                    if (mag == 0) { _mag.Pop(0.35f * _amp); _prompt.Pop(0.3f * _amp); }
                    else if (isLow && !wasLow) { _mag.Pop(0.3f * _amp); _prompt.Pop(0.25f * _amp); }
                }
            }
            if (_lastReserve >= 0 && reserve > _lastReserve) _reserve.Pop(0.18f * _amp); // pickup or resupply
            if (_lastMode >= 0 && mode != _lastMode) _fireMode.Pop(0.35f * _amp);
            _lastMag = mag;
            _lastReserve = reserve;
            _lastMode = mode;
        }

        private Combatant _barOwner;

        private void SampleBars(float dt, float now)
        {
            var player = _hud.LifePlayer;
            if (player != _barOwner)
            {
                // another soldier on the HUD (spectator switch, new life): the bars take its values with no flash or ghost
                _barOwner = player;
                _healthBar.Hide();
                _armorBar.Hide();
            }
            var health = player != null ? player.Health : null;
            // also while dead: the bars come back full at the respawn, and that is no heal to flash for
            if (health == null || !player.IsAlive)
            {
                _healthBar.Hide();
                _armorBar.Hide();
                return;
            }

            float d = _healthBar.Tick(health.Normalized, dt, now, true, ghostHoldSeconds, ghostDrainPerSecond, hitFlashSeconds);
            if (d < -0.0005f) _healthText.Pop(Mathf.Clamp(0.1f - d * 0.9f, 0.1f, 0.35f) * _amp);
            else if (d > 0.04f) _healthText.Pop(0.1f * _amp);

            if (!_armorBar.Ready && _hud.armorFill != null) _armorBar.Create(_hud.armorFill, armorGhostColor);
            float da = _armorBar.Tick(health.HasArmor ? health.ArmorNormalized : 0f, dt, now, health.HasArmor, ghostHoldSeconds, ghostDrainPerSecond, hitFlashSeconds);
            if (da < -0.0005f) _armorText.Pop(Mathf.Clamp(0.15f - da * 0.9f, 0.15f, 0.4f) * _amp);
            else if (da > 0.04f && LR2.Core.LR2Tweaks.On("RegenShimmer")) _armorText.Pop(0.2f * _amp);      // 19
        }

        private void FindFlagHud()
        {
            _flagSearched = true; // built in HUDController.Awake; if it is missing it stays missing
            Transform parent = _hud.hudGroup != null ? _hud.hudGroup.transform : _hud.transform;
            var t = parent.Find("BF6FlagCaptureHUD");
            if (t != null) _flag.Bind(t as RectTransform, false);
        }

        private void SampleObjective()
        {
            if (!objectiveMotion) return;
            var mm = MatchManager.Instance;
            if (mm != null && mm.State == MatchState.Countdown)
            {
                int count = Mathf.CeilToInt(mm.CountdownRemaining);
                if (count != _lastCount) { _lastCount = count; _center.Pop(0.3f * _amp); }
            }
            else
            {
                _lastCount = -1;
            }
            var player = _hud.LifePlayer;
            bool alive = player == null || player.IsAlive;
            if (_lastAlive && !alive) _center.Pop(0.2f * _amp); // "YOU DIED" lands
            _lastAlive = alive;

            var flag = FlagZoneController.Instance;
            if (flag == null)
            {
                _lastInside = -1;
                _lastZoneState = -1;
                return;
            }
            int inside = flag.LocalPlayerInside ? 1 : 0;
            int state = (int)flag.State;
            if (_lastInside >= 0)
            {
                if (inside != _lastInside) _flag.Pop((inside == 1 ? 0.1f : -0.06f) * _amp);
                else if (state != _lastZoneState) _flag.Pop(0.05f * _amp);
            }
            _lastInside = inside;
            _lastZoneState = state;
        }

        private void SampleTurn(float dt)
        {
            // only the player's own turns: a spectated bot turns all the time and the HUD would move with no player action
            if (turnLagMotion && _soldier != null && _soldier.IsLocalPlayer && !_soldier.IsDead && dt > 0.0001f)
            {
                float yaw = _soldier.Yaw;
                if (_hasYaw)
                {
                    float rate = Mathf.DeltaAngle(_lastYaw, yaw) / dt;
                    if (Mathf.Abs(rate) > 2500f) rate = 0f; // a respawn or teleport turn is not a player turn
                    _turnRate = Mathf.Lerp(_turnRate, rate, 1f - Mathf.Exp(-dt * 25f));
                }
                _hasYaw = true;
                _lastYaw = yaw;
            }
            else
            {
                _hasYaw = false;
                _turnRate = 0f;
            }
            // the compass strip trails the turn (labels shift the way they would have moved a moment ago); the minimap panel sways the other way
            float target = Mathf.Clamp(_turnRate * compassLagPxPerDegSec, -compassLagMaxPx, compassLagMaxPx) * _amp;
            _compassLag.Step(dt, 220f, 30f, target, 0.05f);
            _mapTarget = Mathf.Clamp(-_turnRate * minimapSwayPxPerDegSec, -minimapSwayMaxPx, minimapSwayMaxPx) * _amp;
        }

        private void StepAndApply(float dt)
        {
            for (int i = 0; i < _fixed.Length; i++)
            {
                var e = _fixed[i];
                if (!e.Live) continue;
                e.Step(dt, e == _map && turnLagMotion ? _mapTarget : 0f);
                e.Apply();
            }
            for (int i = 0; i < _popups.Length; i++)
            {
                var e = _popups[i];
                if (!e.Live) continue;
                e.Step(dt, 0f);
                e.Apply();
            }
        }

        /// <summary>Strength set to 0 (reduce motion): put everything back exactly where the HUD wants it, once.</summary>
        private void ReleaseAll()
        {
            _released = true;
            EndReloadShow(false);
            _compassLag = default;
            _mapTarget = 0f;
            for (int i = 0; i < _fixed.Length; i++) if (_fixed[i] != null) _fixed[i].Release();
            for (int i = 0; i < _popups.Length; i++) if (_popups[i] != null) _popups[i].Release();
            _healthBar.Hide();
            _armorBar.Hide();
        }

        private static string Digits(int n)
        {
            if (n < 0 || n > 999) return n.ToString();
            if (_digits == null) _digits = new string[1000];
            return _digits[n] ??= n.ToString();
        }
    }
}
