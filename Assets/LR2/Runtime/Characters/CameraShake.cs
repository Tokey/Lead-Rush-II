// Lead Rush II - camera shake for the local player's view (B29, user request 2026-11-17).
//
// Two layers, both tunable in the Inspector of the auto-created "LR2_CameraShake" object:
//  1. Trauma: a 0..1 value that sources add to and that decays over time. The shake amount is trauma^2, driven by smooth Perlin noise
//     on pitch / yaw / roll plus a little position (the "trauma" model from Squirrel Eiserloh's GDC 2016 talk on camera juice).
//  2. Jolts: short directional kicks on a damped spring (reload mag slap, bolt release, flinch away from a hit, landing).
//
// The offset is applied only while HDRP renders the view camera and is removed right after, so aim, bullets, AI line of sight and the
// audio listener never shake. Sources: your own shots, hits you take, near misses, reload cues, landings.
//
// B274 (12-16): live play no longer uses it. It shook one picture, the player's, with noise; now the body of every soldier is pushed
// (LR2BodyMotion) and the eye goes with it. Scripted runs keep it, because their reference pictures and scores were made with it.

using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Characters
{
    [DefaultExecutionOrder(10000)]
    public sealed class CameraShake : MonoBehaviour
    {
        public static CameraShake Instance { get; private set; }
        /// <summary>Current trauma 0..1 (QA reads this; no reflection needed).</summary>
        public float Trauma => _trauma;
        /// <summary>B186: Soldier and camera currently driven by CameraShake (local player or active Spectator Eye target).</summary>
        public SoldierController ActiveViewerSoldier { get; private set; }
        public Camera ActiveViewerCamera { get; private set; }

        [Header("Trauma shake")]
        [Tooltip("Trauma lost per second.")] public float decayPerSecond = 1.8f;
        [Tooltip("Max pitch/yaw shake in degrees at full trauma.")] public float maxAngle = 1.8f;
        [Tooltip("Max roll shake in degrees at full trauma.")] public float maxRoll = 2.6f;
        [Tooltip("Max position shake in metres at full trauma.")] public float maxOffset = 0.01f;
        [Tooltip("Noise speed (higher = more jittery).")] public float frequency = 20f;

        [Header("Sources (trauma added)")]
        public float rifleShot = 0.075f;
        public float pistolShot = 0.05f;
        [Tooltip("Multiplier on shot shake while aiming down sights.")] public float adsShotMultiplier = 0.55f;
        [Tooltip("B233: share of the pitch, yaw and offset of the trauma shake left at full ADS. They turn the camera and not the gun, so " +
                 "the sight leaves the centre of the screen by the same angle. The roll is kept: a roll about the view axis leaves the sight where it is.")]
        [Range(0f, 1f)] public float adsTraumaScale = 0.1f;
        [Tooltip("B233: share of the pitch and yaw of the landing and reload jolts left at full ADS, for the same reason (roll kept).")]
        [Range(0f, 1f)] public float adsJoltScale = 0.1f;
        [Tooltip("B233: share of the pitch and yaw of the flinch from a hit taken left at full ADS. 1 = a hit throws the aim off as before.")]
        [Range(0f, 1f)] public float adsFlinchScale = 1f;
        public float hitTakenBase = 0.22f;
        [Tooltip("Extra trauma per point of damage taken.")] public float hitTakenPerDamage = 0.006f;
        public float headshotTakenExtra = 0.15f;
        public float nearMiss = 0.1f;

        [Header("Rumble (B289: thunder; roll only, so the aim stays)")]
        [Tooltip("Roll in degrees at full rumble. A roll about the view axis leaves the centre of the screen, the sight and the aim where they are.")]
        public float rumbleRoll = 2.4f;
        [Tooltip("Up and down in metres at full rumble, from the hip only: while aiming it would move the sight against the view.")]
        public float rumbleLift = 0.014f;
        [Tooltip("Rumble lost per second.")] public float rumbleDecay = 0.55f;

        [Header("Jolts (spring kicks, degrees per second)")]
        public float magOutJolt = 60f;
        public float magInJolt = 140f;
        public float boltJolt = 120f;
        public float hitFlinchJolt = 170f;
        public float landingJoltPerMs = 6f;
        [Tooltip("Spring stiffness of the jolt layer.")] public float joltStiffness = 260f;
        [Tooltip("Spring damping of the jolt layer.")] public float joltDamping = 20f;

        private float _trauma;
        private Vector3 _jolt, _joltVel; // degrees (pitch, yaw, roll)
        private float _rumble, _thud, _thudAt = -99f;
        /// <summary>B289: the roll the rumble gave the last rendered view, in degrees (picture runs log it).</summary>
        public float RumbleRoll { get; private set; }
        private SoldierController _local;
        private Combatant _localCombatant;
        private Combatant _specTarget;
        private SoldierController _specSoldier;
        private float _nextFind;
        private float _prevY, _prevVy;
        private bool _havePrevY;

        private Camera _applied;
        private Quaternion _savedRot;
        private Vector3 _savedPos;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("LR2_CameraShake");
            DontDestroyOnLoad(go);
            go.AddComponent<CameraShake>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnEnable()
        {
            GameEvents.ShotFired += OnShot;
            GameEvents.Hit += OnHit;
            GameEvents.NearMiss += OnNearMiss;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            RenderPipelineManager.endCameraRendering += OnEndCamera;
        }

        private void OnDisable()
        {
            GameEvents.ShotFired -= OnShot;
            GameEvents.Hit -= OnHit;
            GameEvents.NearMiss -= OnNearMiss;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            RenderPipelineManager.endCameraRendering -= OnEndCamera;
            Restore();
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------ public API
        /// <summary>Adds 0..1 trauma to the local view (scaled by the Camera Shake setting).</summary>
        public static void AddTrauma(float amount)
        {
            if (Instance == null || amount <= 0f || LR2BodyMotion.Enabled) return;   // B274: shots, hits, blasts and landings push the body
            Instance._trauma = Mathf.Clamp01(Instance._trauma + amount * LR2Settings.CameraShake);
        }

        /// <summary>
        /// B289: a shake of the picture that never moves the aim: a roll about the view axis (the centre of the screen stays where it
        /// is) with a short thud, and from the hip a little up and down. Unlike trauma it works with body motion on (live play).
        /// </summary>
        public static void AddRumble(float amount)
        {
            if (Instance == null || amount <= 0f) return;
            float a = amount * LR2Settings.CameraShake;
            if (a <= 0f) return;
            Instance._rumble = Mathf.Clamp01(Instance._rumble + a);
            Instance._thud = Mathf.Clamp01(a);
            Instance._thudAt = Time.time;
        }

        private static bool? s_blastFeel;
        /// <summary>A blast is also felt by the drawn bodies and the view (-lr2NoBlastFeel; live play only, like the body motion).</summary>
        public static bool BlastFelt => (s_blastFeel ??= !LR2RunFlags.HasFlag("-lr2NoBlastFeel")) && LR2BodyMotion.Enabled;

        /// <summary>A short low rumble that falls off with the distance from <paramref name="at"/> to the eyes being watched.</summary>
        public static void BlastRumble(Vector3 at, float reach)
        {
            if (!BlastFelt || Instance == null || Instance.ActiveViewerCamera == null) return;
            float near = 1f - Vector3.Distance(Instance.ActiveViewerCamera.transform.position, at) / reach;
            if (near > 0f) AddRumble(0.9f * near * near);
        }

        /// <summary>Kicks the view: x = pitch (positive looks down), y = yaw, z = roll, in degrees per second.</summary>
        public static void AddJolt(Vector3 degreesPerSecond)
        {
            if (Instance == null || LR2BodyMotion.Enabled) return;
            Instance._joltVel += degreesPerSecond * LR2Settings.CameraShake;
        }

        /// <summary>
        /// B233: a jolt whose pitch and yaw are scaled by how far the viewer is into the sight when it starts (a jolt turns the
        /// camera and not the gun). The roll is not scaled.
        /// </summary>
        private void AddViewJolt(Vector3 degreesPerSecond, float adsScale)
        {
            float ads = ActiveViewerSoldier != null ? Mathf.Clamp01(ActiveViewerSoldier.AimEased) : 0f;
            float k = Mathf.Lerp(1f, adsScale, ads);
            degreesPerSecond.x *= k;
            degreesPerSecond.y *= k;
            AddJolt(degreesPerSecond);
        }

        /// <summary>Reload cue from the local player's gun: 0 = mag out, 1 = mag in, 2 = bolt / charging handle.</summary>
        public static void ReloadCue(int cue)
        {
            var s = Instance;
            if (s == null) return;
            float side = (Time.frameCount & 1) == 0 ? 1f : -1f;
            switch (cue)
            {
                case 0: s.AddViewJolt(new Vector3(-0.3f, 0.2f * side, 0.6f) * s.magOutJolt, s.adsJoltScale); AddTrauma(0.03f); break;
                case 1: s.AddViewJolt(new Vector3(1f, 0.15f * side, -0.45f) * s.magInJolt, s.adsJoltScale); AddTrauma(0.06f); break;
                default: s.AddViewJolt(new Vector3(0.55f, -0.25f, 0.8f) * s.boltJolt, s.adsJoltScale); AddTrauma(0.05f); break;
            }
        }

        // ------------------------------------------------------------------ sources
        private bool ResolveActiveViewer(out SoldierController soldier, out Camera cam)
        {
            var spec = LR2.Game.SpectatorCamera.Instance;
            var specTarget = spec != null && spec.CurrentView == LR2.Game.SpectatorCamera.ViewMode.Eye && !LR2.World.KillcamDirector.IsPlaying
                ? LR2.Game.SpectatorCamera.Target : null;
            if (specTarget != null)
            {
                if (specTarget != _specTarget)
                {
                    _specTarget = specTarget;
                    _specSoldier = specTarget.GetComponent<SoldierController>();
                }
                soldier = _specSoldier;
                cam = spec.Cam;
            }
            else
            {
                soldier = FindLocal();
                cam = soldier != null ? soldier.ViewCamera : null;
            }
            if (soldier != ActiveViewerSoldier)
            {
                ActiveViewerSoldier = soldier;
                _trauma = 0f;
                _jolt = _joltVel = Vector3.zero;
                _havePrevY = false;
            }
            ActiveViewerCamera = cam;
            return soldier != null && cam != null;
        }

        private void OnShot(ShotEvent e)
        {
            if (LR2.World.KillcamDirector.IsPlaying) return;
            if (!ResolveActiveViewer(out var soldier, out _) || e.shooter == null || soldier.Combatant != e.shooter) return;
            var gun = soldier.ActiveFirearm;
            AddTrauma(ShotTrauma(gun != null ? gun.Definition : null, soldier.IsAiming, e.suppressed));
        }

        /// <summary>Per-shot trauma the live player gets; the killcam calls it for replayed shots so both feel the same.</summary>
        private float ShotTrauma(LR2.Weapons.WeaponDefinition def, bool aiming, bool suppressed)
        {
            bool pistol = def != null && def.weaponClass == LR2.Weapons.WeaponClass.Pistol;
            float t = pistol ? pistolShot : rifleShot;
            if (def != null) t *= Mathf.Clamp(def.cameraKick.magnitude / 0.14f, 0.6f, 1.8f); // heavier kick = more shake
            if (aiming) t *= adsShotMultiplier;
            if (suppressed) t *= 0.85f;
            return t;
        }

        /// <summary>Killcam: the same shot shake as the live player for a replayed shot of <paramref name="def"/>.</summary>
        public static void ReplayShot(LR2.Weapons.WeaponDefinition def, bool aiming, bool suppressed = false)
        {
            if (Instance == null) return;
            AddTrauma(Instance.ShotTrauma(def, aiming, suppressed || (def != null && def.suppressed)));
        }

        /// <summary>Killcam: replayed damage trauma and flinch jolt matching live play (B186).</summary>
        public static void ReplayHitTaken(float damage, bool headshot, Vector3 attackerPos, Transform camTf)
        {
            if (Instance == null || damage <= 0f) return;
            Instance.ApplyHitFlinchTrauma(damage, headshot, attackerPos, camTf);
        }

        private void ApplyHitFlinchTrauma(float damage, bool headshot, Vector3 attackerPos, Transform camTf)
        {
            float t = hitTakenBase + damage * hitTakenPerDamage + (headshot ? headshotTakenExtra : 0f);
            // user 12-18 06:57 ("make it screenshake mostly"): the hit moved the aim less from hud33 on, so the camera shakes more
            // (a third more trauma, half again the roll); the camera turns, the gun does not, so the round still goes to the sight
            // Trauma and jolts are off while body motion runs (live play), so there the hit shakes the picture with the rumble: a
            // roll about the view axis and a short thud, which leaves the centre of the screen (the aim) where it is
            if (LR2BodyMotion.Enabled) AddRumble(Mathf.Clamp01(t * 1.35f * 0.8f));
            AddTrauma(t);

            float side = 0f;
            if (camTf != null)
            {
                Vector3 local = camTf.InverseTransformDirection(attackerPos - camTf.position);
                side = local.x >= 0f ? -1f : 1f;
            }
            float k = Mathf.Clamp01(0.45f + damage / 60f);
            float roll = LR2BodyMotion.Enabled ? 1.35f : 0.9f;
            AddViewJolt(new Vector3(-0.8f, 0.6f * side, roll * side) * hitFlinchJolt * k, adsFlinchScale);
        }

        private void OnHit(HitEvent e)
        {
            if (LR2.World.KillcamDirector.IsPlaying || e.damage <= 0f) return;
            if (!ResolveActiveViewer(out var soldier, out var cam) || soldier.Combatant != e.victim) return;
            Vector3 srcPos = e.attacker != null ? e.attacker.transform.position : (cam != null ? cam.transform.position - e.direction : Vector3.zero);
            ApplyHitFlinchTrauma(e.damage, e.zone == HitZone.Head, srcPos, cam != null ? cam.transform : null);
        }

        private void OnNearMiss(NearMissEvent e)
        {
            if (LR2.World.KillcamDirector.IsPlaying) return;
            if (!ResolveActiveViewer(out var soldier, out _) || soldier.Combatant != e.listener) return;
            AddTrauma(nearMiss * Mathf.Clamp01(1.5f - e.distance));
        }

        private SoldierController FindLocal()
        {
            if (_local != null && _local.isActiveAndEnabled && _local.IsLocalPlayer) return _local;
            _local = null;
            if (Time.unscaledTime < _nextFind) return null;
            _nextFind = Time.unscaledTime + 0.5f;
            var lc = Combatant.FindLocalPlayer();
            if (lc != null)
            {
                if (lc != _localCombatant || _local == null)
                {
                    _localCombatant = lc;
                    _local = lc.GetComponent<SoldierController>();
                }
                if (_local != null) _havePrevY = false;
            }
            return _local;
        }

        // ------------------------------------------------------------------ simulation
        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _trauma = Mathf.Max(0f, _trauma - decayPerSecond * dt);
            _rumble = Mathf.Max(0f, _rumble - rumbleDecay * dt);

            // damped spring back to rest (sub-stepped for stability at low frame rates)
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.004f), 1, 8);
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                _joltVel += (-_jolt * joltStiffness - _joltVel * joltDamping) * h;
                _jolt += _joltVel * h;
            }

            // landing: the view camera's fall speed drops to ~0 within a frame (ignores teleports, respawns, and killcam scrubs)
            if (LR2.World.KillcamDirector.IsPlaying)
            {
                _havePrevY = false;
                _prevVy = 0f;
            }
            else if (ResolveActiveViewer(out _, out var cam) && cam != null)
            {
                float y = cam.transform.position.y;
                if (_havePrevY)
                {
                    float dy = y - _prevY;
                    float vy = Mathf.Abs(dy) < 2f ? dy / dt : 0f;
                    // B233 (12-15): the fastest fall is remembered until the camera has stopped. Comparing only with the frame
                    // before missed most landings: the frame of the touch-down holds a part of the fall, so the speed before
                    // the stop read 2 or 3 m/s and the jolt fired by chance (measured: 1 jump in 3).
                    if (vy < _prevVy) _prevVy = vy;
                    if (vy > -1f)
                    {
                        if (_prevVy < -4.5f) AddViewJolt(new Vector3(Mathf.Min(-_prevVy, 14f) * landingJoltPerMs, 0f, 0f), adsJoltScale);
                        _prevVy = 0f;
                    }
                }
                _prevY = y;
                _havePrevY = true;
            }
        }

        private void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            ResolveActiveViewer(out var viewer, out var activeCam);
            if (_applied != null || activeCam == null || cam != activeCam) return;
            float ads = viewer != null ? Mathf.Clamp01(viewer.AimEased) : 0f;
            Vector3 playAt = cam.transform.position;
            Quaternion playTurn = cam.transform.rotation;
            Shake(cam, ads);
            if (s_viewLog != null && viewer != null) LogView(viewer, cam, playAt, playTurn);
            // B290: the rolling shutter reads the turn of the picture that is drawn now, shake included
            float thud = Time.time - _thudAt < 1.2f ? _thud * Mathf.Exp(-(Time.time - _thudAt) * 4.5f) : 0f;
            float quake = viewer != null && viewer.Body != null ? viewer.Body.Quake : 0f;
            LR2.FX.LR2ShutterSkew.Measure(cam, ads, Mathf.Max(Mathf.Max(_rumble, thud), Mathf.Max(_trauma * _trauma, quake)));
        }

        private SoldierController _rigOf;
        private BodycamRig _rig;

        private void Shake(Camera cam, float ads)
        {
            // the walk of the drawn view (BodycamRig): on the picture only, like all of this
            var viewer = ActiveViewerSoldier;
            if (viewer != _rigOf || (_rig == null && viewer != null))
            {
                _rigOf = viewer;
                _rig = viewer != null && viewer.ViewCamera != null ? viewer.ViewCamera.GetComponent<BodycamRig>() : null;
            }
            Vector3 gaitMove = Vector3.zero, gaitTurn = Vector3.zero;
            if (_rig != null && _rig.enabled && !viewer.IsDead && !LR2.World.KillcamDirector.IsPlaying) { gaitMove = _rig.DrawnMove; gaitTurn = _rig.DrawnTurn; }
            bool walks = gaitMove.sqrMagnitude > 1e-10f || gaitTurn.sqrMagnitude > 1e-8f;
            float shake = _trauma * _trauma;
            float thudAge = Time.time - _thudAt;
            bool rumbling = _rumble > 1e-3f || thudAge < 1.2f;
            if (shake < 1e-4f && _jolt.sqrMagnitude < 1e-4f && !rumbling && !walks) { RumbleRoll = 0f; return; }
            // B233: pitch, yaw and offset turn or move the camera and not the gun, so while aiming the sight would leave the
            // centre of the screen. The roll is about the view axis and leaves the sight where it is, so it stays. Jolts are
            // scaled when they start (AddViewJolt).
            float traumaK = Mathf.Lerp(1f, adsTraumaScale, ads);
            float t = Time.time * frequency;
            Vector3 e = new Vector3(
                maxAngle * shake * traumaK * Noise(11.3f, t),
                maxAngle * shake * traumaK * Noise(47.9f, t),
                maxRoll * shake * Noise(83.1f, t)) + _jolt;
            Vector3 p = maxOffset * shake * traumaK * new Vector3(Noise(5.1f, t), Noise(19.7f, t), 0f);
            if (rumbling)
            {
                // B289: roll only (and lift from the hip): the aim point is the centre of the screen and a roll keeps it there
                float rr = _rumble * Mathf.Sqrt(_rumble);
                float thud = thudAge < 1.2f ? _thud * Mathf.Exp(-thudAge * 4.5f) * Mathf.Sin(thudAge * 40.8f) : 0f;   // 6.5 Hz
                float roll = rumbleRoll * (rr * Noise(71.3f, t * 0.55f) + 0.8f * thud);
                RumbleRoll = roll;
                e.z += roll;
                p.y += rumbleLift * (1f - ads) * (rr * Noise(29.1f, t * 0.4f) + thud);
            }
            else RumbleRoll = 0f;

            var tr = cam.transform;
            _savedRot = tr.localRotation;
            _savedPos = tr.localPosition;
            tr.localRotation = _savedRot * Quaternion.Euler(e + gaitTurn);
            tr.localPosition = _savedPos + p;
            tr.position += gaitMove;
            _applied = cam;
        }

        // ---- -lr2ViewLog <file>: one line a frame, the camera that play reads and the camera that is drawn (checks)
        private static readonly string s_viewLog = LR2RunFlags.Text("-lr2ViewLog", null);
        private System.IO.StreamWriter _log;
        private int _logFrame;

        private void LogView(SoldierController who, Camera cam, Vector3 playAt, Quaternion playTurn)
        {
            if (_logFrame == Time.frameCount) return;
            _logFrame = Time.frameCount;
            if (_log == null)
            {
                _log = new System.IO.StreamWriter(s_viewLog) { AutoFlush = true };
                _log.WriteLine("frame\ttime\twho\tads\tplayX\tplayY\tplayZ\tplayPitch\tplayYaw\tplayRoll\tdrawX\tdrawY\tdrawZ\tdrawPitch\tdrawYaw\tdrawRoll\taimX\taimY\taimZ\tdirX\tdirY\tdirZ\tspeed\tstrikes\tfootX\tfootZ");
            }
            var t = cam.transform;
            Vector3 a = playTurn.eulerAngles, b = t.eulerAngles, o = who.AimOrigin, d = who.AimDirection, feet = who.transform.position;
            var rig = _rig;
            _log.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0}\t{1:F4}\t{2}\t{3:F3}\t{4:F4}\t{5:F4}\t{6:F4}\t{7:F3}\t{8:F3}\t{9:F3}\t{10:F4}\t{11:F4}\t{12:F4}\t{13:F3}\t{14:F3}\t{15:F3}\t{16:F4}\t{17:F4}\t{18:F4}\t{19:F5}\t{20:F5}\t{21:F5}\t{22:F2}\t{23}\t{24:F3}\t{25:F3}",
                Time.frameCount, Time.time, who.name, who.AimEased, playAt.x, playAt.y, playAt.z, a.x, a.y, a.z,
                t.position.x, t.position.y, t.position.z, b.x, b.y, b.z, o.x, o.y, o.z, d.x, d.y, d.z,
                who.Movement != null ? who.Movement.Speed : 0f, rig != null ? rig.Strikes : 0, feet.x, feet.z));
        }

        private void OnEndCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == _applied) Restore();
        }

        private void Restore()
        {
            if (_applied == null) return;
            var tr = _applied.transform;
            tr.localRotation = _savedRot;
            tr.localPosition = _savedPos;
            _applied = null;
        }

        private static float Noise(float seed, float t) => Mathf.PerlinNoise(seed, t) * 2f - 1f;
    }
}
