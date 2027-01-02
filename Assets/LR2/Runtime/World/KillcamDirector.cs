using System.Collections.Generic;
using KINEMATION.FPSAnimationFramework.Runtime.Camera;
using KINEMATION.Shared.KAnimationCore.Runtime.Core;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.UI;
using LR2.Weapons;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace LR2.World
{
    /// <summary>
    /// CoD-style killcam: records every soldier's full visual pose, gun pose, driver eye socket and aim at 60 Hz (and the
    /// victim's ragdoll for 1.6 s after death). When the local player is killed it cuts back 2.0 s before the fatal shot
    /// and replays the killer through its own eyes exactly as the live first-person player sees itself (B14.1): lens on the
    /// driver eye socket, first-person head hidden, body aligned to the lens with the hands re-solved onto the gun, the real
    /// recorded recoil plus the live camera shake, the live ADS FOV, then the victim's real ragdoll death and hitmarkers.
    /// </summary>
    [DefaultExecutionOrder(600)]
    public partial class KillcamDirector : MonoBehaviour
    {
        public static KillcamDirector Instance { get; private set; }
        /// <summary>B320: the lobby of a network match switched the killcam off for everyone.</summary>
        public static bool NetDisabled;
        public static bool IsPlaying => Instance != null && Instance._playing;
        public bool UsesThemeFonts => _title != null && _info != null && _title.font != null && _info.font != null &&
            (_title.font.name.Contains("LR2") || _title.font.name.Contains("Barlow") || _title.font.name.Contains("Bebas"));

        [SerializeField] private bool killcamEnabled = true;
        [Tooltip("Seconds of death cam before cutting to the killcam replay.")]
        [SerializeField, Min(0f)] private float startDelay = 1.0f;
        [SerializeField, Min(0.5f)] private float duration = 3.2f;
        [SerializeField, Min(0.5f)] private float preKillWindow = 2.0f;
        [SerializeField, Min(0f)] private float postKillWindow = 0.95f;
        [SerializeField] private float fieldOfView = 72f;

        [Header("Replay fidelity (true past view)")]
        [Tooltip("Replay every other soldier too (third parties) from their recorded poses, hiding their live bodies, so the replay is the real past and not just killer + victim.")]
        [SerializeField] private bool replayOtherSoldiers = true;
        [Tooltip("Most third-party soldiers puppeted in one replay (closest to the killer first); each costs one body copy when the replay starts.")]
        [SerializeField, Min(0)] private int maxReplayExtraSoldiers = 7;
        [Tooltip("Third-party soldiers farther than this (metres) from the killer's recorded eye during the whole window are not puppeted.")]
        [SerializeField, Min(5f)] private float extraSoldierRange = 120f;
        [Tooltip("Replay every recorded shot of the window from its own shooter's muzzle (the victim's, third parties'), not only the killer's. Off = killer only.")]
        [SerializeField] private bool replayAllShooters = true;
        [Tooltip("Other shooters' replayed shots are heard only within this distance (metres) of the lens, so a firefight does not drown the killer.")]
        [SerializeField, Min(0f)] private float otherShotAudioRange = 70f;
        [Tooltip("OFF (recommended): the recorded camera already holds the real Kinemation/bodycam shake, so the live CameraShake (shot trauma and the killer's hit-taken jolts) is NOT stacked on the replay lens. ON restores the old stacked shake (the gun then seems to flinch against the view).")]
        [SerializeField] private bool stackLiveCameraShakeOnReplay = false;
        [Tooltip("Undo the bot-only 3rd-person hit flinch (visible chest bend) recorded in the killer's body, so arms and gun are not yanked when the killer was being hit.")]
        [SerializeField] private bool undoKillerHitFlinch = true;
        [Tooltip("How much of the camera-vs-gun jitter (bot aim tremor sway, damage shake, snap-turn lag) is removed from the replayed killer view: the lens keeps the gun's low-passed place in the view like the live player's sight-aligned gun. 0 = raw recording.")]
        [SerializeField, Range(0f, 1f)] private float lensGunStabilize = 0.85f;
        [Tooltip("Smoothing time (s) of the gun-in-view offset for the stabiliser; larger = steadier gun, but real recoil is damped more.")]
        [SerializeField, Min(0.01f)] private float lensStabilizeTime = 0.09f;

        public float PreKillWindow => preKillWindow;
        public float PostKillWindow => postKillWindow;
        public float Duration => duration;

        // ---- read-only surface for the pose-check harness (B14.1 evidence: frames + numbers per replay moment)
        public float DebugSampleTime { get; private set; }
        public float DebugKillTime => _killTime;
        public bool DebugPuppets => _puppets;
        public int DebugReplayShots => _replayShots.Count;
        public int DebugReplayHits => _replayHits.Count;
        public int DebugExtraPuppets => _extras.Count;
        public int DebugReplayShotCount => _replayShots.Count;
        public GameObject DebugKillerPuppet => _killerPuppet;
        public GameObject DebugKillerGunPuppet => _killerGunPuppet;
        public GameObject DebugVictimPuppet => _victimPuppet;
        public float DebugKillerHandError { get; private set; }

        private struct Snapshot
        {
            public float time;
            public Vector3 bodyPos;
            public Quaternion bodyRot;
            public Vector3 eyePos;
            public Quaternion eyeRot;
            public float fov;
            public float pitch;
            public float yaw;
            public float aimBlend;
            public float aimEased;      // B321: the eased aim of the gun (the pose of the sight, LR2Firearm.AdsEased)
            public bool localPlayer;
            public bool hasDrivenCam;
            public Vector3 visEyePos; // the SWAT model's own eye estimate (for the first-person body alignment)
        }

        private struct RecordedShot
        {
            public float time;
            public Combatant shooter; // B132: the replay draws only the killer's rounds
            public Vector3 origin;
            public Vector3 direction;
            public Vector3 endPoint;
            public bool hasEnd;
            public bool suppressed;
            public bool aiming;
            public bool indoors;
            public LR2.Weapons.WeaponAudioProfile audioProfile;
            public bool played;
            public bool firstOfBurst; // set when the replay window is built (previous shot of the SAME shooter > 0.35 s earlier)
        }

        private struct RecordedHit
        {
            public float time;
            public Combatant attacker;
            public Combatant victim;
            public Vector3 point;
            public Vector3 direction;
            public Vector3 attackerPos;
            public float damage;
            public bool headshot;
            public bool killed;
            public bool armorHit;
            public bool armorBroken;
            public bool played;
        }

        private const int MaxSamplesPerSoldier = 330;
        private const float RecordAfterDeath = 2.2f; // keep recording the ragdoll, dropped gun and execution scene this long

        // ---- full-body replay: every visual bone of every soldier, 60 Hz ring buffer (no per-frame allocations)
        private class PoseSample
        {
            public float time;
            public Vector3 rootPos;
            public Quaternion rootRot;
            public Vector3[] localPos;
            public Quaternion[] localRot;
            public bool hasWeapon;
            public float aim;           // B321: the eased aim of the gun, for the glass of the copied sight
            public Vector3 weaponPos;
            public Quaternion weaponRot;
            public bool hasKnife;       // the knife in place of the gun
            public Vector3 knifePos;
            public Quaternion knifeRot;
            public bool hasHandLocks;
            public Vector3 lHandRelPos, rHandRelPos;
            public Quaternion lHandRelRot, rHandRelRot;
            public bool hasFlinch;
            public Quaternion flinchRot = Quaternion.identity; // the visible chest's 3rd-person hit flinch at this sample
            public float glow;          // B274: how far the barrel glowed, for the killcam's copy of the gun
        }

        /// <summary>A third-party soldier replayed from its recorded poses (built once per replay, destroyed in End).</summary>
        private class ReplayActor
        {
            public SoldierController sc;
            public GameObject body, gun;
            public Transform[] bones;
            public Transform muzzle;
            public MuzzleFlash[] flashes;
            public LR2SightMirror[] mirrors;
            public LR2.Weapons.WeaponDefinition def;
            public float score;
            public readonly List<PoseSample> poses = new List<PoseSample>(96);
        }

        private class PoseTrack
        {
            public Transform root;
            public Transform[] bones;
            /// <summary>B136: bone paths relative to the root (robot only; the SWAT visual keeps index order).</summary>
            public string[] paths;
            /// <summary>B136: paths of the live gun objects inside the robot's body, removed from its puppet copy.</summary>
            public string[] itemPaths;
            public PoseSample[] ring;
            public int head, count;
        }

        private readonly Dictionary<SoldierController, PoseTrack> _poses = new Dictionary<SoldierController, PoseTrack>();
        private readonly List<PoseSample> _killerPoseReplay = new List<PoseSample>(96);
        private readonly List<PoseSample> _victimPoseReplay = new List<PoseSample>(96);
        private GameObject _killerPuppet, _victimPuppet, _killerGunPuppet, _victimGunPuppet;
        private Transform[] _killerPuppetBones, _victimPuppetBones;
        private Transform _puppetMuzzle;
        private MuzzleFlash[] _puppetMuzzleFlashes;
        private readonly List<Renderer> _hiddenLive = new List<Renderer>();
        private readonly List<WeaponLaser> _pausedLasers = new List<WeaponLaser>(); // B132: live lasers re-enable their beams
        private bool _puppets;
        private const float SampleInterval = 1f / 60f;
        private static Quaternion _poseFlinch = Quaternion.identity; // chest hit flinch of the sample set last applied by ApplyPose
        private static float _poseGlow;                              // and its barrel glow
        private LR2.FX.LR2GunFx.CopyGlow _killerGlow;                // the glow of the killer's barrel on the copy (-lr2NoKillGlow)

        private readonly Dictionary<SoldierController, List<Snapshot>> _histories = new Dictionary<SoldierController, List<Snapshot>>();
        private readonly List<RecordedShot> _shotLog = new List<RecordedShot>(128);
        private float _nextSampleAt;

        private readonly List<Snapshot> _killerReplay = new List<Snapshot>(128);
        private readonly List<Snapshot> _victimReplay = new List<Snapshot>(128);
        private readonly List<RecordedShot> _replayShots = new List<RecordedShot>(32);
        private readonly List<RecordedHit> _hitLog = new List<RecordedHit>(128);
        private readonly List<RecordedHit> _replayHits = new List<RecordedHit>(32);
        private readonly List<RecordedHit> _replayKillerDamaged = new List<RecordedHit>(16);
        private Vector3 _victimDeathDir = Vector3.forward;

        private SoldierController _killer;
        private SoldierController _victim;
        private KillEvent _event;
        private bool _pending, _playing;
        private float _startAt, _endAt, _killTime, _replayStartTime, _replayEndTime, _replayDuration, _savedFov, _savedNearClip;
        private Vector3 _killerSavedPos;
        private Quaternion _killerSavedRot;
        private bool _killerPoseSaved, _killerAgentWasEnabled;
        private NavMeshAgent _killerAgent;
        private Canvas _canvas;
        private LR2.UI.GameMenuController _menus;
        private TMP_Text _title, _info, _adaptiveLabel;
        private GameObject _adaptiveRoot;
        private RectTransform _adaptivePrevDot, _adaptiveNowDot;
        private float _kcPrevNorm, _kcNowNorm, _kcStartReal;
        public bool DebugShowingAdaptiveBanner => _adaptiveRoot != null && _adaptiveRoot.activeSelf;
        public string DebugAdaptiveText => _adaptiveLabel != null ? _adaptiveLabel.text : "";

        // B14.1 live-player camera feel: Kinemation per-shot camera shake replayed on the recorded shots (the synthetic
        // gun/camera kick of B14 is gone: the recording already holds the real recoil animation and view kick)
        private FPSCameraShake _shakeAsset;
        private Vector3 _shake, _shakeTarget;
        private float _shakePlayback;
        private LR2.Weapons.WeaponDefinition _killerGunDef;
        private float _killerBodyBack;
        private Transform[] _kArm; // puppet L upper/lower/hand, R upper/lower/hand
        private Transform _killerPuppetVisualHips; // GenericBoneMirror puppet visual hips (shifted back 1:1 with GenericBoneMirror.cs)
        private readonly List<ReplayActor> _extras = new List<ReplayActor>(8);
        private Transform _victimMuzzle;
        private MuzzleFlash[] _victimMuzzleFlashes;
        private LR2.Weapons.WeaponDefinition _victimGunDef;
        // B321: the glass of see-through sights and the scope picture of the copied guns follow the replayed aim
        private LR2SightMirror[] _killerMirrors, _victimMirrors;
        private LR2ScopeView[] _killerScopes;
        private Transform _killerPuppetChest;   // puppet copy of the killer's visible chest (hit flinch undone here)
        private Quaternion _killerFlinch = Quaternion.identity;
        private Quaternion _lensRelSmooth = Quaternion.identity; // low-passed (lens -> gun) rotation for the stabiliser
        private float _lensRelLastTime = -1f;
        private bool _lensRelValid;
        private bool _replayHasHandLocks;
        private Vector3 _replayLHandPos, _replayRHandPos;
        private Quaternion _replayLHandRot, _replayRHandRot;

        // B274: eyes, guns, hands and gun parts up to 166 times a second (LR2ViewTrack); the bodies stay at 60 per second
        private readonly Dictionary<SoldierController, LR2ViewTrack> _tracks = new Dictionary<SoldierController, LR2ViewTrack>();
        private readonly List<SoldierController> _tracksGone = new List<SoldierController>(4);
        private float _tracksSweptAt;
        private LR2ViewTrack _killerTrack;
        private LR2.Weapons.LR2Firearm _killerTrackGun;
        private Transform[] _killerGunParts;
        private static bool? s_viewTrack;
        /// <summary>B274: the killcam takes the killer's eye and gun from the fast track (<c>-lr2NoViewTrack</c>: the old 60 per second pictures).</summary>
        public static bool ViewTrackOn => s_viewTrack ??= !LR2RunFlags.HasFlag("-lr2NoViewTrack");
        /// <summary>Frames of the killer's fast track inside the replay window, and whether the last replayed frame came from it (checks).</summary>
        public int DebugTrackFrames { get; private set; }
        public bool DebugTrackUsed { get; private set; }

        // B111 headshot bullet cam, v2 (user 11-19: "the slomo pan can have more dynamism ... make it slomo a bit more ... take it
        // from the respawn time if needed ... cinematic like in the sniper movies"). Four beats, 2.5 s, letterboxed:
        // launch (side view of the muzzle as the round leaves, time all but frozen), chase (the camera whips in behind the
        // glowing round and rides it down the line with a slight rifling roll and a wide lens), swing (1.2 m out it swings
        // round to a side-on view), impact (push-in, shake, blood, the head snaps at ~0.3x). The respawn waits for it.
        private const float HsCamReal = 2.5f;     // real seconds of bullet cam
        private const float HsLead = 0.04f;       // recorded seconds before the impact (the shot leaves the muzzle)
        private const float HsTail = 0.32f;       // recorded seconds after it
        // metres of glow behind the round and how far back the camera rides: the bright streak of before (owner 12-27), or the short
        // shimmer of 12-26 with -lr2ShortTracers
        private static float WakeLong => LR2.FX.LR2RealFx.Tracers ? 0.13f : 0.42f;
        private const int WakePoints = 24;
        private static float RideBack => LR2.FX.LR2RealFx.Tracers ? 0.21f : 0.34f;
        private const float HsLaunch = 0.14f, HsChase = 0.60f, HsImpact = 0.78f; // beat boundaries (share of the bullet cam)
        private bool _hsPending, _hsActive, _hsBloodDone, _hsHaveMuzzle;
        private int _kcGreatBlastMask;
        private int _kcDismemberMask;
        private float _hsStartReal, _hsHitTime, _hsSideSign = 1f, _hsBars;
        private Vector3 _hsPoint, _hsDir = Vector3.forward, _hsMuzzle, _hsShake;
        private Transform _hsHead;
        private LineRenderer _hsBullet;
        private Transform _hsSlug;
        private static Texture2D _hsBlack;

        /// <summary>Extra replay time a headshot kill adds (the bullet cam minus the replay time it stands in for).</summary>
        private float HeadshotExtra => HsCamReal - (HsLead + HsTail) * duration / Mathf.Max(0.1f, preKillWindow + postKillWindow);

        /// <summary>Extra respawn time so the killcam can play out before the player is put back in.</summary>
        public static float ExtraRespawnDelay(in KillEvent e, float baseDelay)
        {
            if (Instance == null || !Instance.killcamEnabled || NetDisabled) return 0f;
            // B320: the server also waits for a remote person's replay
            bool remotePerson = LR2.Game.MatchManager.NetRole == LR2.Game.MatchManager.NetMatchRole.Server && e.victim != null && e.victim.IsRemoteHuman;
            if (e.victim == null || !(e.victim.IsLocalPlayer || remotePerson)) return 0f;
            if (e.killer == null || e.killer == e.victim) return 0f;
            if (e.killer.GetComponent<SoldierController>() == null) return 0f;
            float hs = e.headshot ? Instance.HeadshotExtra : 0f;
            if (Instance.GrenadeKill(e, out var gTrack)) hs = Instance.GrenadeExtra(gTrack);
            float startWait = Instance.EffectiveStartDelay;
            float dur = Instance.duration;
            if (LR2.Characters.LR2Execution.TryGetDurationForVictim(e.victim.GetComponent<SoldierController>(), out float execDur))
            {
                startWait = Mathf.Max(startWait, execDur + 0.40f);
                dur += Mathf.Max(0f, execDur + 0.35f - Instance.postKillWindow);
            }
            return Mathf.Max(0f, (startWait + dur + hs) - baseDelay);
        }

        /// <summary>The replay starts only after the post-kill window has been recorded (the victim's real death).</summary>
        private float EffectiveStartDelay => Mathf.Max(Mathf.Max(startDelay, postKillWindow + 0.05f) + DyingTime, VoiceHold);
        /// <summary>B288: the replay waits until the death voice has died out, and a quarter of a second of the dark view after it.
        /// Not in automated runs.</summary>
        private static float VoiceHold => LR2RunFlags.IsAutomatedRun ? 0f : LR2.Characters.PainVoice.DeathVoiceSeconds + 0.25f;
        private static float? s_dyingTime;
        /// <summary>B272 (user 12-17 20:25): time for the own soldier to go down before the replay cuts in. Not in automated runs.
        /// <c>-lr2DyingTime 0</c> gives the old cut after one second.</summary>
        private static float DyingTime => s_dyingTime ??= LR2RunFlags.IsAutomatedRun ? 0f : Mathf.Clamp(LR2RunFlags.Number("-lr2DyingTime", 0.7f), 0f, 3f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null || FindAnyObjectByType<MatchManager>() == null) return;
            new GameObject("[LR2 Killcam]").AddComponent<KillcamDirector>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            BuildOverlay();
        }

        private void OnEnable()
        {
            GameEvents.Killed += OnKilled;
            GameEvents.Hit += OnHitRecorded;
            GameEvents.ShotFired += OnShotFired;
            GameEvents.CombatantSpawned += OnSpawned;
        }

        private void OnDisable()
        {
            GameEvents.Killed -= OnKilled;
            GameEvents.Hit -= OnHitRecorded;
            GameEvents.ShotFired -= OnShotFired;
            GameEvents.CombatantSpawned -= OnSpawned;
            DropReady();
            End();
            if (Instance == this) Instance = null;
        }

        private void OnHitRecorded(HitEvent e)
        {
            if (_playing || e.attacker == null || e.victim == null || e.damage <= 0f) return;
            _hitLog.Add(new RecordedHit
            {
                time = Time.time,
                attacker = e.attacker,
                victim = e.victim,
                point = e.point,
                direction = e.direction,
                attackerPos = e.attacker != null ? e.attacker.transform.position : e.point - e.direction,
                damage = e.damage,
                headshot = e.zone == HitZone.Head,
                killed = e.killed,
                armorHit = e.armorDamage > 0f,
                armorBroken = e.armorBroken,
                played = false
            });
            float cutoff = Time.time - 6f;
            while (_hitLog.Count > 0 && _hitLog[0].time < cutoff) _hitLog.RemoveAt(0);
        }

        private void OnShotFired(ShotEvent e)
        {
            if (_playing || e.shooter == null) return;
            _shotLog.Add(new RecordedShot
            {
                time = Time.time,
                shooter = e.shooter,
                origin = e.origin,
                direction = e.direction,
                endPoint = e.endPoint,
                hasEnd = e.hasEndPoint,
                suppressed = e.suppressed,
                aiming = e.aiming,
                indoors = e.indoors,
                audioProfile = e.audioProfile,
                played = false
            });
            float cutoff = Time.time - 6f;
            while (_shotLog.Count > 0 && _shotLog[0].time < cutoff) _shotLog.RemoveAt(0);
        }

        private void RecordSnapshots()
        {
            if (Time.time < _nextSampleAt) return;
            _nextSampleAt = Time.time + SampleInterval;
            var all = Combatant.All;
            float cutoff = Time.time - 5.5f;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null) continue;
                if (!c.IsAlive && Time.time - c.LastDeathTime > RecordAfterDeath) continue; // ragdoll recorded briefly
                var sc = c.GetComponent<SoldierController>();
                if (sc == null) continue;
                if (!_histories.TryGetValue(sc, out var list))
                {
                    list = new List<Snapshot>(MaxSamplesPerSoldier);
                    _histories[sc] = list;
                }
                var proxy = sc.GetComponent<RetargetProxy>();
                var gMirror = sc.GetComponent<GenericBoneMirror>();
                bool hasDrivenCam = sc.ViewCamera != null && sc.ViewCamera.gameObject.activeInHierarchy && sc.CameraController != null;
                // The camera transform is a child of the driver's Head bone for every soldier (driven by FPSCameraController +
                // BodycamRig on both bots and players in B186): exact eye socket & Kinemation sight-aligned view.
                Vector3 visEye = proxy != null ? proxy.VisualEyePosition : (gMirror != null ? gMirror.VisualEyePosition : (sc.ViewTransform != null ? sc.ViewTransform.position : c.HeadPosition));
                Vector3 eye = sc.ViewCamera != null ? sc.ViewCamera.transform.position : visEye;
                Quaternion eyeRot = hasDrivenCam
                    ? sc.ViewCamera.transform.rotation
                    : Quaternion.Euler(sc.Pitch, sc.Yaw, 0f);
                float aspect = Camera.main != null && Camera.main.aspect > 0.1f ? Camera.main.aspect : 16f / 9f;
                float baseFov = LR2Settings.VerticalFov(LR2Settings.FieldOfView, aspect);
                float fov = hasDrivenCam && sc.ViewCamera.fieldOfView > 1f
                    ? sc.ViewCamera.fieldOfView
                    : Mathf.Lerp(baseFov, baseFov * 0.78f, sc.AimBlend);
                list.Add(new Snapshot
                {
                    time = Time.time,
                    bodyPos = sc.transform.position,
                    bodyRot = sc.transform.rotation,
                    eyePos = eye,
                    eyeRot = eyeRot,
                    fov = fov,
                    pitch = sc.Pitch,
                    yaw = sc.Yaw,
                    aimBlend = sc.AimBlend,
                    aimEased = sc.AimEased,
                    localPlayer = sc.IsLocalPlayer,
                    hasDrivenCam = hasDrivenCam,
                    visEyePos = visEye
                });
                while (list.Count > MaxSamplesPerSoldier || (list.Count > 0 && list[0].time < cutoff))
                    list.RemoveAt(0);
                RecordPose(sc);
            }
        }

        /// <summary>B274: every soldier's eye, gun, hands and gun parts, each frame (at most 166 per second; LR2ViewTrack).</summary>
        private void RecordTracks()
        {
            if (!ViewTrackOn) return;
            float now = Time.time;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || !c.IsAlive || !c.TryGetComponent(out SoldierController sc)) continue;
                if (!_tracks.TryGetValue(sc, out var track)) _tracks[sc] = track = new LR2ViewTrack(sc);
                track.Record(now);
            }
            if (now - _tracksSweptAt < 5f) return;
            _tracksSweptAt = now;
            _tracksGone.Clear();
            foreach (var kv in _tracks) if (kv.Key == null) _tracksGone.Add(kv.Key);
            // a soldier taken out of the match for good: the recorded poses alone are a megabyte or two
            foreach (var key in _tracksGone) { _tracks.Remove(key); _poses.Remove(key); _histories.Remove(key); }
        }

        /// <summary>B274 check: how far the old 60 per second pictures of a soldier stray from what was on the screen (LR2ViewTrack.Compare60).</summary>
        public string DebugTrackReport(SoldierController sc, float from, float to) =>
            sc != null && _tracks.TryGetValue(sc, out var track) ? track.Compare60(from, to) : "no track";

        /// <summary>B274: the killer's fast track for this replay and the copies of its gun's moving parts.</summary>
        private void SetUpKillerTrack()
        {
            _killerTrack = null;
            _killerTrackGun = null;
            _killerGunParts = null;
            DebugTrackUsed = false;
            DebugTrackFrames = 0;
            if (!_puppets || _killer == null || !_tracks.TryGetValue(_killer, out var track) || track.Count == 0) return;
            _killerTrack = track;
            _killerTrackGun = _killer.ActiveFirearm;
            DebugTrackFrames = track.FramesBetween(_replayStartTime, _replayEndTime);
            int found = 0;
            if (_killerTrackGun != null && _killerGunPuppet != null)
            {
                var parts = LR2ViewTrack.PartsOf(_killerTrackGun);
                _killerGunParts = new Transform[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    string path = parts[i] != null ? RelativePath(_killerTrackGun.transform, parts[i]) : null;
                    _killerGunParts[i] = path == null ? null : path.Length == 0 ? _killerGunPuppet.transform : _killerGunPuppet.transform.Find(path);
                    if (_killerGunParts[i] != null) found++;
                }
            }
            float span = Mathf.Max(0.1f, _replayEndTime - _replayStartTime);
            Debug.Log(System.FormattableString.Invariant($"[LR2] Killcam view track: {DebugTrackFrames} frames for {span:0.00} s ({DebugTrackFrames / span:0} per second), gun parts {found} of {(_killerGunParts != null ? _killerGunParts.Length : 0)}"));
        }

        /// <summary>
        /// B274: the killer's gun, its parts and the hands on it as they were in the frame closest to this moment of the replay. The body
        /// was posed from the 60 per second pictures; the arms are led to these hands afterwards (LockKillerHandsToWeapon).
        /// </summary>
        private bool ApplyKillerTrack(float sampleTime, out LR2ViewTrack.Frame f)
        {
            f = default;
            DebugTrackUsed = false;
            if (_killerTrack == null || sampleTime < _killerTrack.First - 0.1f || sampleTime > _killerTrack.Last + 0.1f) return false;
            if (!_killerTrack.Find(sampleTime, out int a, out int b, out float t)) return false;
            f = _killerTrack.Mix(a, b, t);
            if (_killerGunPuppet != null && f.gun != null && ReferenceEquals(f.gun, _killerTrackGun))
            {
                var gunTf = _killerGunPuppet.transform;
                gunTf.GetPositionAndRotation(out var oldAt, out var oldTurn);
                gunTf.SetPositionAndRotation(f.gunAt, f.gunTurn);
                _killerTrack.Pose(a, b, t, _killerGunParts);
                if (f.hands)
                {
                    _replayHasHandLocks = true;
                    _replayLHandPos = f.gunAt + f.gunTurn * f.leftAt;
                    _replayLHandRot = f.gunTurn * f.leftTurn;
                    _replayRHandPos = f.gunAt + f.gunTurn * f.rightAt;
                    _replayRHandRot = f.gunTurn * f.rightTurn;
                }
                else if (_replayHasHandLocks)
                {
                    // hands from the 60 per second pictures: they go with the gun
                    Quaternion d = f.gunTurn * Quaternion.Inverse(oldTurn);
                    _replayLHandPos = f.gunAt + d * (_replayLHandPos - oldAt);
                    _replayLHandRot = d * _replayLHandRot;
                    _replayRHandPos = f.gunAt + d * (_replayRHandPos - oldAt);
                    _replayRHandRot = d * _replayRHandRot;
                }
            }
            DebugTrackUsed = true;
            return true;
        }

        private static Transform VisualRoot(SoldierController sc)
        {
            var proxy = sc.GetComponent<RetargetProxy>();
            if (proxy != null && proxy.Visual != null) return proxy.Visual.transform;
            // B136: Kinemation's robot is its own visible body (no hidden driver)
            return sc.GetComponent<LR2BoneMap>() != null ? sc.transform : null;
        }

        /// <summary>B136: the robot's body transforms (root first, then depth first), without its guns and camera.</summary>
        private static void CollectBody(Transform root, List<Transform> into, List<Transform> items)
        {
            into.Add(root);
            for (int i = 0; i < root.childCount; i++) Walk(root.GetChild(i));
            void Walk(Transform t)
            {
                if (t.GetComponent<LR2.Weapons.LR2Item>() != null) { items.Add(t); return; }
                if (t.GetComponent<Camera>() != null) return;
                into.Add(t);
                for (int i = 0; i < t.childCount; i++) Walk(t.GetChild(i));
            }
        }

        private static Transform[] MapByPaths(Transform puppetRoot, string[] paths)
        {
            var map = new Transform[paths.Length];
            for (int i = 0; i < paths.Length; i++)
                map[i] = paths[i].Length == 0 ? puppetRoot : puppetRoot.Find(paths[i]);
            return map;
        }

        private void RecordPose(SoldierController sc)
        {
            if (!_poses.TryGetValue(sc, out var track) || track.root == null)
            {
                var root = VisualRoot(sc);
                if (root == null) return;
                track = new PoseTrack { root = root, ring = new PoseSample[MaxSamplesPerSoldier] };
                if (root == sc.transform)
                {
                    var body = new List<Transform>(128);
                    var items = new List<Transform>(8);
                    CollectBody(root, body, items);
                    track.bones = body.ToArray();
                    track.paths = new string[track.bones.Length];
                    for (int i = 0; i < track.bones.Length; i++) track.paths[i] = RelativePath(root, track.bones[i]) ?? string.Empty;
                    track.itemPaths = new string[items.Count];
                    for (int i = 0; i < items.Count; i++) track.itemPaths[i] = RelativePath(root, items[i]) ?? string.Empty;
                }
                else track.bones = root.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < track.ring.Length; i++)
                    track.ring[i] = new PoseSample { localPos = new Vector3[track.bones.Length], localRot = new Quaternion[track.bones.Length] };
                _poses[sc] = track;
            }
            var smp = track.ring[track.head];
            track.head = (track.head + 1) % track.ring.Length;
            track.count = Mathf.Min(track.count + 1, track.ring.Length);
            smp.time = Time.time;
            smp.rootPos = track.root.position;
            smp.rootRot = track.root.rotation;
            for (int b = 0; b < track.bones.Length; b++)
            {
                var t = track.bones[b];
                if (t == null) continue;
                smp.localPos[b] = t.localPosition;
                smp.localRot[b] = t.localRotation;
            }
            var gun = sc.ActiveFirearm;
            smp.glow = gun != null && !sc.IsDead && gun.GunFx != null ? gun.GunFx.GlowNow : 0f;
            Transform gunTf = sc.IsDead ? (sc.DroppedWeapon != null ? sc.DroppedWeapon.transform : null) : (gun != null ? gun.transform : null);
            // after a quick stab the watcher already sees the rifle back in the hands: the replay shows the same
            if (gunTf == null && !sc.IsDead) gunTf = sc.GetComponent<GenericBoneMirror>()?.Life?.RifleShown;
            smp.hasWeapon = gunTf != null;
            smp.hasKnife = !sc.IsDead && gunTf == null && sc.ActiveItem is LR2Melee;
            if (smp.hasKnife) { smp.knifePos = sc.ActiveItem.transform.position; smp.knifeRot = sc.ActiveItem.transform.rotation; }
            smp.aim = sc.IsDead ? 0f : sc.AimEased;
            smp.hasHandLocks = false;
            smp.hasFlinch = false;
            smp.flinchRot = Quaternion.identity;
            var hitReact = sc.GetComponent<HitReactions>();
            if (hitReact != null && hitReact.isActiveAndEnabled && !sc.IsDead && !sc.IsViewedFirstPerson)
            {
                smp.hasFlinch = true; // the visible chest is bent by this in 3rd person (GenericBoneMirror/RetargetProxy)
                smp.flinchRot = hitReact.SpineFlinch;
            }
            if (gunTf != null)
            {
                smp.weaponPos = gunTf.position;
                smp.weaponRot = gunTf.rotation;
                var gm = sc.GetComponent<GenericBoneMirror>();
                if (!sc.IsDead && gm != null && gm.VisualLeftHand != null && gm.VisualRightHand != null)
                {
                    Quaternion invG = Quaternion.Inverse(gunTf.rotation);
                    smp.hasHandLocks = true;
                    smp.lHandRelPos = gunTf.InverseTransformPoint(gm.VisualLeftHand.position);
                    smp.lHandRelRot = invG * gm.VisualLeftHand.rotation;
                    smp.rHandRelPos = gunTf.InverseTransformPoint(gm.VisualRightHand.position);
                    smp.rHandRelRot = invG * gm.VisualRightHand.rotation;
                }
            }
        }

        private void CopyPoseWindow(SoldierController sc, float tMin, float tMax, List<PoseSample> dst)
        {
            dst.Clear();
            if (sc == null || !_poses.TryGetValue(sc, out var track)) return;
            int n = track.count, len = track.ring.Length;
            for (int k = 0; k < n; k++)
            {
                var smp = track.ring[(track.head - n + k + len) % len];
                if (smp.time >= tMin - 0.1f && smp.time <= tMax + 0.1f) dst.Add(smp);
            }
        }

        private void OnKilled(KillEvent e)
        {
            if (!killcamEnabled || NetDisabled || e.victim == null || !(e.victim.IsLocalPlayer || Filmed(e.victim)) || e.killer == null || e.killer == e.victim) return;
            var killer = e.killer.GetComponent<SoldierController>();
            var victim = e.victim.GetComponent<SoldierController>();
            if (killer == null || victim == null) return;

            DropReady();
            End();
            _killer = killer;
            _victim = victim;
            _event = e;
            _killTime = Time.time;
            _replayStartTime = _killTime - preKillWindow;
            _replayEndTime = _killTime + postKillWindow;
            // Body/aim windows are copied in Begin(), after the post-kill window (the victim's ragdoll) has been recorded.

            _replayShots.Clear(); // filled in Begin(): the fatal round is logged only after this kill event

            _replayHits.Clear();
            bool hasKillHit = false;
            Vector3 deathPush = (victim.transform.position - killer.transform.position);
            for (int i = 0; i < _hitLog.Count; i++)
            {
                var h = _hitLog[i];
                if (h.attacker == e.killer && h.victim == e.victim && h.time >= _replayStartTime && h.time <= _replayEndTime)
                {
                    _replayHits.Add(h);
                    if (h.killed) hasKillHit = true;
                    if (h.direction.sqrMagnitude > 0.01f) deathPush = h.direction;
                }
            }
            if (!hasKillHit)
            {
                _replayHits.Add(new RecordedHit
                {
                    time = _killTime,
                    attacker = e.killer,
                    victim = e.victim,
                    point = victim.transform.position + Vector3.up * 1.4f,
                    direction = deathPush,
                    headshot = e.headshot,
                    killed = true,
                    armorHit = false,
                    armorBroken = false,
                    played = false
                });
            }
            deathPush.y = 0f;
            _victimDeathDir = deathPush.sqrMagnitude > 0.01f ? deathPush.normalized : killer.transform.forward;

            // B111: the killing headshot is where the bullet cam looks
            _hsPending = _hsActive = false;
            if (e.headshot)
            {
                for (int i = _replayHits.Count - 1; i >= 0; i--)
                {
                    if (!_replayHits[i].killed) continue;
                    _hsHitTime = _replayHits[i].time;
                    _hsPoint = _replayHits[i].point;
                    _hsDir = _replayHits[i].direction;
                    _hsPending = _hsHitTime - HsLead >= _replayStartTime && _hsHitTime + HsTail <= _replayEndTime + 0.05f;
                    break;
                }
                Vector3 shotLine = victim.transform.position - killer.transform.position;
                if (_hsDir.sqrMagnitude < 0.01f) _hsDir = shotLine;
                _hsDir = _hsDir.sqrMagnitude > 0.0001f ? _hsDir.normalized : Vector3.forward;
            }

            SetUpGrenadeCam(e);
            _kcGreatBlastMask = 0;

            _pending = true;
            float execWait = 0f;
            ArmExecution(victim);
            _replayDuration = duration;
            if (LR2.Characters.LR2Execution.TryGetDurationForVictim(victim, out float execDur))
            {
                float post = Mathf.Max(postKillWindow, execDur + 0.35f);
                _replayEndTime = _killTime + post;
                _replayDuration = duration + (post - postKillWindow);
                execWait = execDur + 0.40f;
            }
            _startAt = Time.time + (Filmed(e.victim) ? s_filmWait : Mathf.Max(EffectiveStartDelay, execWait));
        }

        private void CopyWindow(SoldierController sc, float tMin, float tMax, List<Snapshot> dst)
        {
            dst.Clear();
            if (sc != null && _histories.TryGetValue(sc, out var src))
            {
                for (int i = 0; i < src.Count; i++)
                {
                    if (src[i].time >= tMin - 0.1f && src[i].time <= tMax + 0.1f)
                        dst.Add(src[i]);
                }
            }
            if (dst.Count == 0 && sc != null)
            {
                Vector3 eye = sc.ViewTransform != null ? sc.ViewTransform.position : sc.transform.position + Vector3.up * 1.5f;
                dst.Add(new Snapshot
                {
                    time = _killTime,
                    bodyPos = sc.transform.position,
                    bodyRot = sc.transform.rotation,
                    eyePos = eye,
                    eyeRot = Quaternion.Euler(sc.Pitch, sc.Yaw, 0f),
                    fov = LR2Settings.VerticalFov(LR2Settings.FieldOfView, 16f / 9f),
                    pitch = sc.Pitch,
                    yaw = sc.Yaw,
                    aimBlend = sc.AimBlend,
                    aimEased = sc.AimEased,
                    localPlayer = sc.IsLocalPlayer,
                    hasDrivenCam = sc.ViewCamera != null && sc.ViewCamera.gameObject.activeInHierarchy && sc.CameraController != null
                });
            }
        }

        private void OnSpawned(Combatant c)
        {
            if (c != null && c.IsLocalPlayer) { _pending = false; DropReady(); End(); }
        }

        private void LateUpdate()
        {
            _hsBars = Mathf.MoveTowards(_hsBars, _playing && (_hsActive || _gcActive) ? 1f : 0f, Time.unscaledDeltaTime * 3.5f);
            if (!_playing) { RecordTracks(); RecordSnapshots(); }

            if (_pending && Time.time < _startAt) GetReady();
            if (_pending && Time.time >= _startAt)
            {
                _pending = false;
                float began = Time.realtimeSinceStartup;
                Begin();
                _kcBeginMs = (Time.realtimeSinceStartup - began) * 1000f;
                _kcFrames = 0; _kcSumMs = 0f; _kcWorstMs = 0f; _kcSlow = 0;
            }
            if (!_playing) return;
            if (_menus == null) _menus = FindAnyObjectByType<LR2.UI.GameMenuController>();
            if (_canvas != null) _canvas.enabled = s_filmLens == null && (_menus == null || !_menus.IsPaused);     // the bars lie over every menu
            KillcamFrameTime();
            if (_victim == null || Lens == null || Time.time >= _endAt)
            {
                End();
                return;
            }

            float activeDur = _replayDuration > 0.1f ? _replayDuration : duration;
            float norm = 1f - Mathf.Clamp01((_endAt - Time.time) / activeDur);
            if (SkipAsked()) { End(); return; }
            ShowProgress();
            float sampleTime = Mathf.Lerp(_replayStartTime, _replayEndTime, norm);
            bool hsCam = UpdateHeadshotClock(ref sampleTime);
            bool gcCam = UpdateGrenadeClock(ref sampleTime);
            DebugSampleTime = sampleTime;
            LR2SheetWalls.ShowUntil(sampleTime);      // B424: the tin and boards as they were then
            if (_adaptiveRoot != null && _adaptiveRoot.activeSelf && _adaptiveNowDot != null)
            {
                float glide = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.unscaledTime - _kcStartReal) / 1.15f));
                float xNorm = Mathf.Lerp(_kcPrevNorm, _kcNowNorm, glide);
                _adaptiveNowDot.anchorMin = _adaptiveNowDot.anchorMax = new Vector2(Mathf.Clamp01(xNorm), 0.5f);
            }
            Snapshot kSnap = Evaluate(_killerReplay, sampleTime);

            Quaternion aimRot = Quaternion.Euler(kSnap.pitch, kSnap.yaw, 0f);
            Quaternion recordedYawRot = Quaternion.Euler(0f, kSnap.yaw, 0f);
            if (_puppets)
            {
                ApplyPose(_killerPuppet, _killerPuppetBones, _killerGunPuppet, _killerPoseReplay, sampleTime,
                    out _replayHasHandLocks, out _replayLHandPos, out _replayLHandRot, out _replayRHandPos, out _replayRHandRot);
                _killerFlinch = _poseFlinch;
                _killerGlow?.Show(_poseGlow);
                ReplayKnife(sampleTime);
                bool tracked = ApplyKillerTrack(sampleTime, out var trackFrame);
                ApplyPose(_victimPuppet, _victimPuppetBones, _victimGunPuppet, _victimPoseReplay, sampleTime,
                    out _, out _, out _, out _, out _);
                ApplyExtras(sampleTime);
                // The victim's real ragdoll death is in the recording; the procedural collapse is only a fallback.
                bool victimDeathRecorded = _victimPoseReplay.Count > 0 && _victimPoseReplay[_victimPoseReplay.Count - 1].time > _killTime + 0.15f;
                if (sampleTime >= _killTime && !victimDeathRecorded)
                    ApplyVictimCollapse(_victimPuppet, _victimGunPuppet, Mathf.Clamp01((sampleTime - _killTime) / Mathf.Max(0.25f, postKillWindow * 0.72f)), _victimDeathDir);
                if (!kSnap.localPlayer) AlignKillerToLens(kSnap);
                // The live first-person view never shows the 3rd-person chest flinch (HitReactions.IsViewedFirstPerson): undo it
                // on the killer puppet, then the hands are re-solved onto the gun below (no yanked arms / wandering gun).
                if (undoKillerHitFlinch && _killerPuppetChest != null && _killerFlinch != Quaternion.identity)
                    _killerPuppetChest.rotation = Quaternion.Inverse(_killerFlinch) * _killerPuppetChest.rotation;
                LockKillerHandsToWeapon();
                // B321: the killer's sight glass and scope picture as the killer saw them, the victim's glass as it was
                float kAim = Mathf.Clamp01(kSnap.aimEased);
                LR2SightMirror.ReplayAim(_killerMirrors, kAim);
                LR2SightMirror.ReplayAim(_victimMirrors, PoseAim(_victimPoseReplay, sampleTime));
                if (_killerScopes != null)
                    foreach (var v in _killerScopes)
                        v.Tick(v.Camera != null && v.Camera.gameObject.activeInHierarchy, kSnap.aimBlend > 0.5f, kAim);

                // Lens: if the killer's own driven ViewCamera (FPSCameraController + BodycamRig + Kinemation shake) was recorded,
                // replay it directly; only fall back to procedural UpdateReplayShake for legacy undriven snapshots.
                Quaternion camRot;
                if (kSnap.hasDrivenCam)
                {
                    camRot = tracked ? trackFrame.look : kSnap.eyeRot;
                    if (lensGunStabilize > 0f && _execWay < 0 && _killerGunPuppet != null && _killerPoseReplay.Count > 0 && _killerPoseReplay[0].hasWeapon)
                        camRot = StabilizeLens(camRot, _killerGunPuppet.transform.rotation, sampleTime);
                }
                else
                {
                    UpdateReplayShake(Time.deltaTime);
                    camRot = Quaternion.Euler(kSnap.pitch, kSnap.yaw, 0f) * Quaternion.Euler(_shake);
                }
                var fpCam = Lens;
                bool trackedLens = tracked && kSnap.hasDrivenCam;
                Vector3 lensAt = trackedLens ? trackFrame.eye : kSnap.eyePos;
                fpCam.transform.SetPositionAndRotation(lensAt + ExecutionBack(kSnap, lensAt), camRot);
                fpCam.fieldOfView = trackedLens && trackFrame.fov > 10f ? trackFrame.fov
                    : kSnap.hasDrivenCam && kSnap.fov > 10f ? kSnap.fov : ReplayFov(fpCam.aspect, kSnap.aimBlend);
                fpCam.nearClipPlane = 0.015f;
                ReplayShots(sampleTime, camRot, kSnap.aimBlend, !kSnap.hasDrivenCam);
                ReplayHits(sampleTime);
                ReplayExecution(sampleTime, kSnap);
                LR2.FX.LR2GreatBlast.TryReplayKillcam(sampleTime, _replayStartTime, ref _kcGreatBlastMask);
                LR2.FX.LR2Dismember.TryReplayKillcam(sampleTime, _replayStartTime, ref _kcDismemberMask, ResolveDismemberPuppet);
                if (stackLiveCameraShakeOnReplay) ReplayKillerDamagedHits(sampleTime, fpCam.transform);
                if (hsCam) ApplyBulletCam(fpCam);
                if (gcCam) ApplyGrenadeCam(fpCam, sampleTime);
                if (_info != null) _info.alpha = Mathf.Clamp01(norm * 6f);
                return;
            }
            if (_killer != null && !_killer.IsDead)
            {
                _killer.transform.SetPositionAndRotation(kSnap.bodyPos, recordedYawRot);
            }

            // Position camera just over the killer's right shoulder so the killer's Ghost mask, rifle and fatal tracers are clearly framed.
            Vector3 desiredCamPos = kSnap.eyePos + aimRot * new Vector3(0.26f, 0.08f, -0.95f);
            if (Physics.Linecast(kSnap.eyePos, desiredCamPos, out var camBlock, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                desiredCamPos = camBlock.point + camBlock.normal * 0.22f;
            Vector3 camPos = desiredCamPos;
            if (_victimReplay.Count > 0)
            {
                Snapshot vSnap = Evaluate(_victimReplay, sampleTime);
                Vector3 toVictim = vSnap.eyePos - camPos;
                if (toVictim.sqrMagnitude > 0.25f)
                {
                    Quaternion trackRot = Quaternion.LookRotation(toVictim.normalized);
                    aimRot = Quaternion.Slerp(aimRot, trackRot, 0.55f);
                }
            }

            var cam = Lens;
            cam.transform.SetPositionAndRotation(camPos, aimRot);
            cam.fieldOfView = fieldOfView;

            ReplayShots(sampleTime, aimRot);
            ReplayHits(sampleTime);
            LR2.FX.LR2GreatBlast.TryReplayKillcam(sampleTime, _replayStartTime, ref _kcGreatBlastMask);
            LR2.FX.LR2Dismember.TryReplayKillcam(sampleTime, _replayStartTime, ref _kcDismemberMask, ResolveDismemberPuppet);
            if (hsCam) ApplyBulletCam(cam);
            if (gcCam) ApplyGrenadeCam(cam, sampleTime);
            if (_info != null) _info.alpha = Mathf.Clamp01(norm * 6f);
        }

        // ------------------------------------------------------------------ B111 headshot bullet cam
        /// <summary>Takes over the replay clock for the bullet cam; true while it runs.</summary>
        private bool UpdateHeadshotClock(ref float sampleTime)
        {
            if (_hsPending && sampleTime >= _hsHitTime - HsLead)
            {
                _hsPending = false;
                _hsActive = true;
                _hsBloodDone = false;
                _hsHaveMuzzle = false;
                _hsShake = Vector3.zero;
                _hsStartReal = Time.time;
                _endAt += HsCamReal; // re-timed on exit
                _hsHead = FindHead(_puppets && _victimPuppet != null ? _victimPuppet.transform : _victim != null ? _victim.transform : null);
                _hsSideSign = PickBulletCamSide();
                var sounds = LR2CommonSounds.Instance; // the round cracks past the lens
                if (sounds != null) LR2Audio.PlayAt(sounds.bulletWhizz, _hsPoint - _hsDir * 0.8f, 1f);
            }
            if (!_hsActive) return false;
            float u = Mathf.Clamp01((Time.time - _hsStartReal) / HsCamReal);
            sampleTime = u < HsImpact
                ? Mathf.Lerp(_hsHitTime - HsLead, _hsHitTime, u / HsImpact)                      // all but frozen: the round flies
                : Mathf.Lerp(_hsHitTime, _hsHitTime + HsTail, (u - HsImpact) / (1f - HsImpact)); // ~0.3x: the impact
            if (u < 1f) return true;
            _hsActive = false;
            if (_hsBullet != null) _hsBullet.enabled = false;
            if (_hsSlug != null) _hsSlug.gameObject.SetActive(false);
            // carry on with the normal replay from where the slow motion stopped
            float activeDur = _replayDuration > 0.1f ? _replayDuration : duration;
            float exitNorm = Mathf.InverseLerp(_replayStartTime, _replayEndTime, sampleTime);
            _endAt = Time.time + (1f - exitNorm) * activeDur;
            return false;
        }

        private Vector3 BulletCamOffset(float e, float sign)
        {
            float ang = Mathf.Lerp(35f, 100f, e) * sign;
            float r = Mathf.Lerp(1.4f, 0.95f, e);
            return Quaternion.AngleAxis(ang, Vector3.up) * (-_hsDir) * r + Vector3.up * Mathf.Lerp(0.14f, 0.05f, e);
        }

        /// <summary>The orbit side with no wall between the camera and the head (right first).</summary>
        private float PickBulletCamSide()
        {
            foreach (float sign in new[] { 1f, -1f })
            {
                bool clear = true;
                foreach (float e in new[] { 0f, 0.5f, 1f })
                    if (Physics.Linecast(_hsPoint, _hsPoint + BulletCamOffset(e, sign), LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) clear = false;
                if (clear) return sign;
            }
            return 1f;
        }

        private static Transform FindHead(Transform root)
        {
            if (root == null) return null;
            var anim = root.GetComponentInChildren<Animator>();
            if (anim != null)
            {
                var h = LR2Bones.Get(anim, HumanBodyBones.Head); // B136: generic robot too
                if (h != null) return h;
            }
            // B136: skip renderer objects (the robot's first-person "Head" mesh sits at the root, at the feet)
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name.EndsWith("Head", System.StringComparison.OrdinalIgnoreCase) && t.GetComponent<Renderer>() == null) return t;
            return null;
        }

        private static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        private struct CamPose { public Vector3 pos, look; public float fov, roll; }

        private static CamPose Blend(CamPose a, CamPose b, float t)
        {
            t = Smooth01(t);
            return new CamPose { pos = Vector3.Lerp(a.pos, b.pos, t), look = Vector3.Lerp(a.look, b.look, t), fov = Mathf.Lerp(a.fov, b.fov, t), roll = Mathf.Lerp(a.roll, b.roll, t) };
        }

        private void ApplyBulletCam(Camera cam)
        {
            if (cam == null) return;
            float u = Mathf.Clamp01((Time.time - _hsStartReal) / HsCamReal);
            if (!_hsHaveMuzzle)
            {
                // the muzzle as the replay froze it; else the recorded origin of the killing shot
                _hsHaveMuzzle = true;
                _hsMuzzle = _hsPoint - _hsDir * 12f;
                for (int i = _replayShots.Count - 1; i >= 0; i--)
                    if (_replayShots[i].time <= _hsHitTime + 0.02f) { _hsMuzzle = _replayShots[i].origin; break; }
                if (_puppetMuzzle != null) _hsMuzzle = _puppetMuzzle.position;
                Vector3 line = _hsPoint - _hsMuzzle;
                if (line.sqrMagnitude > 0.04f) _hsDir = line.normalized;
            }
            Vector3 M = _hsMuzzle, H = _hsPoint, D = _hsDir;
            float L = Mathf.Max(0.5f, Vector3.Distance(M, H));
            Vector3 side = Vector3.Cross(Vector3.up, D);
            side = (side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.right) * _hsSideSign;
            Vector3 up = Vector3.Cross(D, side).normalized * _hsSideSign;
            if (Vector3.Dot(up, Vector3.up) < 0f) up = -up;
            Vector3 head = _hsHead != null ? _hsHead.position : H;

            // where the round is: leaves the muzzle, rides the line, covers the last 1.2 m slowly, gone at the impact
            float near = Mathf.Min(1.2f, L * 0.5f);
            float bEnd = 1f - near / L;
            float frac = u < HsLaunch ? Mathf.Lerp(0f, Mathf.Min(0.03f, bEnd), u / HsLaunch)
                       : u < HsChase ? Mathf.Lerp(Mathf.Min(0.03f, bEnd), bEnd, Smooth01((u - HsLaunch) / (HsChase - HsLaunch)))
                       : u < HsImpact ? Mathf.Lerp(bEnd, 1f, (u - HsChase) / (HsImpact - HsChase))
                       : 1f;
            Vector3 bullet = Vector3.Lerp(M, H, frac);

            // the four beats, cross-faded where they meet
            float kL = Mathf.Clamp01(u / HsLaunch);
            var launch = new CamPose { pos = M + side * 0.62f + up * 0.12f + D * Mathf.Lerp(-0.18f, 0.12f, kL), look = M + D * 0.45f, fov = 38f, roll = 0f };
            float kC = Mathf.Clamp01((u - HsLaunch) / (HsChase - HsLaunch));
            var chase = new CamPose { pos = bullet - D * RideBack + up * (RideBack * 0.2f) + side * (RideBack * 0.262f), look = bullet + D * 6f, fov = Mathf.Lerp(50f, 60f, kC), roll = 14f * Smooth01(kC) };
            // Hold the impact framing for a beat, then follow the head as the victim's body starts to collapse.
            float postImpactTime = Mathf.Max(0f, u - HsImpact) / (1f - HsImpact) * HsTail;
            float fallPan = Smooth01(Mathf.InverseLerp(0.12f, 0.28f, postImpactTime));
            Vector3 fallLook = Vector3.Lerp(H, head, fallPan);
            float kO = Mathf.Clamp01((u - HsChase) / (HsImpact - HsChase));
            float r0 = near + RideBack;
            var orbit = new CamPose
            {
                pos = H + Quaternion.AngleAxis(95f * Smooth01(kO) * _hsSideSign, up) * (-D * Mathf.Lerp(r0, 0.95f, kO)) + up * Mathf.Lerp(RideBack * 0.2f, 0.05f, kO),
                look = Vector3.Lerp(bullet + D * 2f, fallLook, Smooth01(kO)),
                fov = Mathf.Lerp(60f, 40f, kO),
                roll = Mathf.Lerp(14f, 0f, Smooth01(kO))
            };
            float kI = Mathf.Clamp01((u - HsImpact) / (1f - HsImpact));
            var impact = new CamPose
            {
                pos = H + Quaternion.AngleAxis(Mathf.Lerp(95f, 112f, kI) * _hsSideSign, up) * (-D * Mathf.Lerp(0.95f, 0.78f, Smooth01(kI))) + up * 0.05f,
                look = fallLook,
                fov = Mathf.Lerp(40f, 31f, Smooth01(kI)),
                roll = 0f
            };
            const float X = 0.05f; // cross-fade half-width
            CamPose pose;
            if (u < HsLaunch - X) pose = launch;
            else if (u < HsLaunch + X) pose = Blend(launch, chase, (u - (HsLaunch - X)) / (2f * X)); // the whip in behind the round
            else if (u < HsChase) pose = chase;
            else if (u < HsImpact) pose = orbit;
            else pose = impact;

            // impact shake (decays over ~0.4 s)
            if (u >= HsImpact)
            {
                float since = (u - HsImpact) * HsCamReal;
                float amp = 0.028f * Mathf.Exp(-since * 7f);
                _hsShake = new Vector3(Mathf.PerlinNoise(Time.time * 40f, 1.7f) - 0.5f, Mathf.PerlinNoise(3.1f, Time.time * 40f) - 0.5f, 0f) * 2f * amp;
            }
            Vector3 camPos = pose.pos + side * _hsShake.x + up * _hsShake.y;
            Vector3 fwd = pose.look - camPos;
            if (fwd.sqrMagnitude < 1e-6f) fwd = D;
            cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(fwd, up) * Quaternion.Euler(0f, 0f, pose.roll));
            cam.fieldOfView = pose.fov;

            // the round: a spinning copper bullet, its base still burning, with a faint wake
            EnsureBullet();
            bool inFlight = u < HsImpact;
            if (_hsSlug != null)
            {
                _hsSlug.gameObject.SetActive(inFlight);
                if (inFlight) _hsSlug.SetPositionAndRotation(bullet, Quaternion.LookRotation(D) * Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, Time.time * 1900f % 360f, 0f));
            }
            if (_hsBullet != null)
            {
                _hsBullet.enabled = inFlight && frac > 0.005f;
                if (_hsBullet.enabled)
                {
                    Vector3 far = Vector3.Lerp(M, bullet, Mathf.Max(0f, 1f - WakeLong / Mathf.Max(0.01f, Vector3.Distance(M, bullet)))), near0 = bullet - D * 0.02f;
                    for (int i = 0; i < WakePoints; i++) _hsBullet.SetPosition(i, Vector3.Lerp(far, near0, i / (WakePoints - 1f)));
                }
            }
            if (!_hsBloodDone && u >= HsImpact)
            {
                _hsBloodDone = true;
                ImpactSystem.SpawnBloodClose(H - D * 0.06f, -D, 0.2f);   // under a metre from the lens: not the normal burst, which is a flat red disc there (12-25)
                ImpactSystem.SpawnBloodClose(H + D * 0.12f, D, 1f);        // the exit spray
                var flesh = SurfaceLibrary.Instance;
                if (flesh != null) LR2Audio.PlayAt(flesh.headshotImpact.IsValid ? flesh.headshotImpact : flesh.fleshImpact, H, 1.35f);
                var sounds = LR2CommonSounds.Instance;
                if (sounds != null) LR2Audio.PlayAt(sounds.bulletCrack, H, 1f);
            }
        }

        /// <summary>A rifle bullet turned about +Y, tip up, 1.4 times its real size: boat tail, bearing surface with the marks of six grooves and
        /// a crimp ring, pointed nose. 12-26: it was a white capsule with a solid tail and looked like a match.</summary>
        private static Mesh BulletMesh()
        {
            const int Round = 48, Nose = 14;
            var ring = new List<Vector2> { new Vector2(0f, -0.0150f), new Vector2(0.0031f, -0.0150f), new Vector2(0.0040f, -0.0108f), new Vector2(0.0040f, -0.0040f),
                                           new Vector2(0.00365f, -0.0036f), new Vector2(0.00365f, -0.0026f), new Vector2(0.0040f, -0.0022f), new Vector2(0.0040f, 0.0004f) };
            for (int i = 1; i <= Nose; i++)
            {
                float k = i / (float)Nose;
                ring.Add(new Vector2(0.0040f * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(k, 1.75f))) * (1f - 0.12f * k) + 0.00025f * (1f - k), 0.0004f + 0.0186f * k));
            }
            var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
            for (int i = 0; i < ring.Count; i++)
                for (int j = 0; j <= Round; j++)
                {
                    float a = j * Mathf.PI * 2f / Round, y = ring[i].y, rad = ring[i].x;
                    if (y > -0.0115f && y < 0.0008f && Mathf.Repeat(j + (y + 0.0115f) * 260f, 8f) < 2f) rad *= 0.965f;      // the rifling's marks, twisted
                    v.Add(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad)); uv.Add(new Vector2(j / (float)Round, i / (float)(ring.Count - 1)));
                }
            for (int i = 0; i + 1 < ring.Count; i++)
                for (int j = 0; j < Round; j++)
                {
                    int a = i * (Round + 1) + j, b = a + Round + 1;
                    t.Add(a); t.Add(b); t.Add(a + 1); t.Add(a + 1); t.Add(b); t.Add(b + 1);
                }
            var m = new Mesh { name = "Killcam bullet" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Across the killcam's streak: a white-hot core with a soft orange halo, uneven along its length. A bare line with
        /// one colour looked like a match (12-27).</summary>
        private static Texture2D StreakPicture()
        {
            if (s_streak != null) return s_streak;
            const int Long = 128, Wide = 64;
            var px = new Color[Long * Wide];
            for (int x = 0; x < Long; x++)
            {
                float along = x / (Long - 1f), uneven = 0.78f + 0.44f * Mathf.PerlinNoise(along * 17f, 3.7f);
                for (int y = 0; y < Wide; y++)
                {
                    float d = Mathf.Abs((y + 0.5f) / Wide * 2f - 1f);
                    float core = Mathf.Exp(-d * d / 0.012f), halo = Mathf.Exp(-d * d / 0.085f) * 0.16f * Mathf.Clamp01((1f - d) * 5f);
                    px[y * Long + x] = new Color((core + halo) * uneven, (core * 0.86f + halo * 0.42f) * uneven, (core * 0.62f + halo * 0.12f) * uneven, 1f);
                }
            }
            s_streak = new Texture2D(Long, Wide, TextureFormat.RGBAHalf, false, true) { name = "Killcam streak", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            s_streak.SetPixels(px); s_streak.Apply(false, true);
            return s_streak;
        }
        private static Texture2D s_streak;

        /// <summary>The round: a copper bullet in the scene's light, the glow of the tracer in its base and a thin wake.</summary>
        private void EnsureBullet()
        {
            if (_hsBullet != null && _hsSlug != null) return;
            var shader = Shader.Find("LR2/ParticleUnlit");
            Material Glow(Color c, float intensity)
            {
                if (shader == null) return null;
                var m = new Material(shader);   // no hide flags: it goes with this map, the next one makes its own
                m.SetColor("_Color", c);
                m.SetFloat("_Intensity", intensity);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.renderQueue = 3100;
                return m;
            }
            if (_hsBullet == null)
            {
                var go = new GameObject("[Killcam Bullet Wake]");
                go.transform.SetParent(transform, false);
                _hsBullet = go.AddComponent<LineRenderer>();
                _hsBullet.useWorldSpace = true;
                _hsBullet.positionCount = WakePoints;
                _hsBullet.numCapVertices = 4;
                // most of the width is the soft halo of the picture; it closes in on the base of the round, which stays in sight
                _hsBullet.widthMultiplier = LR2.FX.LR2RealFx.Tracers ? 0.0042f : 0.026f;
                _hsBullet.widthCurve = LR2.FX.LR2RealFx.Tracers ? AnimationCurve.Linear(0f, 0f, 1f, 1f)
                    : new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.7f, 1f), new Keyframe(0.88f, 0.8f), new Keyframe(1f, 0.25f));
                _hsBullet.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _hsBullet.receiveShadows = false;
                var g = new Gradient();
                bool small = LR2.FX.LR2RealFx.Tracers;
                g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.5f, 0.2f), 0f), new GradientColorKey(small ? new Color(1f, 0.62f, 0.3f) : new Color(1f, 0.9f, 0.75f), 1f) },
                          small ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.05f, 0.5f), new GradientAlphaKey(0.18f, 0.85f), new GradientAlphaKey(0.6f, 1f) }
                                : new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.12f, 0.3f), new GradientAlphaKey(0.45f, 0.7f), new GradientAlphaKey(0.9f, 1f) });
                _hsBullet.colorGradient = g;
                var wm = small ? Glow(new Color(1f, 0.66f, 0.42f, 1f), 0.28f) : Glow(new Color(1f, 0.92f, 0.8f, 1f), 9f);
                if (!small && wm != null) wm.SetTexture("_MainTex", StreakPicture());
                if (wm != null) _hsBullet.sharedMaterial = wm;
                _hsBullet.enabled = false;
            }
            if (_hsSlug == null)
            {
                var slug = new GameObject("[Killcam Bullet]");
                slug.transform.SetParent(transform, false); slug.transform.localScale = Vector3.one * 1.2f;
                slug.AddComponent<MeshFilter>().sharedMesh = BulletMesh();
                var r = slug.AddComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var lit = Shader.Find("HDRP/Lit");
                if (lit != null)
                {
                    var copper = new Material(lit);
                    copper.SetColor("_BaseColor", new Color(0.80f, 0.47f, 0.28f));
                    copper.SetFloat("_Metallic", 1f);
                    copper.SetFloat("_Smoothness", 0.70f);
                    r.sharedMaterial = copper;
                }
                var ember = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ember.name = "tracer";
                var col = ember.GetComponent<Collider>();
                if (col != null) Destroy(col);
                ember.transform.SetParent(slug.transform, false);
                ember.transform.localPosition = new Vector3(0f, -0.0152f, 0f);
                ember.transform.localScale = new Vector3(0.0040f, 0.0024f, 0.0040f);
                var er = ember.GetComponent<Renderer>();
                er.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                er.receiveShadows = false;
                var sm = Glow(new Color(1f, 0.42f, 0.12f, 1f), 1.8f);
                if (sm != null) er.sharedMaterial = sm;
                _hsSlug = slug.transform;
                slug.SetActive(false);
            }
        }

        /// <summary>Letterbox bars slide in for the bullet cam.</summary>
        private void OnGUI()
        {
            if (_hsBars <= 0.01f || s_filmLens != null || Event.current.type != EventType.Repaint) return;
            if (_hsBlack == null) { _hsBlack = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; _hsBlack.SetPixel(0, 0, Color.black); _hsBlack.Apply(); }
            float h = Screen.height * 0.115f * _hsBars;
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, h), _hsBlack);
            GUI.DrawTexture(new Rect(0f, Screen.height - h, Screen.width, h), _hsBlack);
        }

        /// <summary>
        /// Replays every recorded round of the window from its OWN shooter's muzzle (killer, victim, third parties) with the tracer
        /// colour the live game gives that shooter (friendly = the local player's team), muzzle flash and spatial shot audio.
        /// </summary>
        private void ReplayShots(float sampleTime, Quaternion aimRot, float aimBlend = 0f, bool playLegacyKinemationShake = true)
        {
            Combatant killerCombatant = _killer != null ? _killer.Combatant : null;
            Combatant victimCombatant = _victim != null ? _victim.Combatant : null;
            for (int i = 0; i < _replayShots.Count; i++)
            {
                var s = _replayShots[i];
                if (s.played || sampleTime < s.time) continue;
                s.played = true;
                _replayShots[i] = s;

                bool isKiller = s.shooter == killerCombatant;
                Transform muzzleTf;
                MuzzleFlash[] flashes;
                LR2.Weapons.WeaponDefinition def;
                if (isKiller)
                {
                    muzzleTf = _puppetMuzzle;
                    flashes = _puppetMuzzleFlashes;
                    def = _killerGunDef;
                }
                else
                {
                    if (!replayAllShooters || !_puppets) continue;
                    if (s.shooter == victimCombatant)
                    {
                        muzzleTf = _victimMuzzle;
                        flashes = _victimMuzzleFlashes;
                        def = _victimGunDef;
                    }
                    else
                    {
                        var actor = FindExtra(s.shooter);
                        bool shown = actor != null && actor.body != null && actor.body.activeSelf;
                        muzzleTf = shown ? actor.muzzle : null;
                        flashes = shown ? actor.flashes : null;
                        def = actor != null ? actor.def : null;
                    }
                }

                if (isKiller)
                {
                    // Driven snapshots already hold Kinemation weapon/camera shake; only add legacy shake when undriven.
                    if (playLegacyKinemationShake) PlayReplayShake();
                    // The live CameraShake would stack on a camera whose recorded shake is already real: off by default.
                    if (stackLiveCameraShakeOnReplay) CameraShake.ReplayShot(_killerGunDef, aimBlend > 0.5f, s.suppressed);
                }

                Vector3 muzzle = muzzleTf != null
                    ? muzzleTf.position
                    : (isKiller ? s.origin + aimRot * new Vector3(0.15f, -0.10f, 0.55f) : s.origin);
                Combatant local = Combatant.FindLocalPlayer();
                bool friendly = s.shooter != null && (s.shooter.IsLocalPlayer || (local != null && !TeamUtil.AreHostile(local, s.shooter)));
                Vector3 end = s.hasEnd ? s.endPoint : s.origin + s.direction * 40f; // B132: where the round really went
                var special = def != null ? (LR2.Weapons.Special.SpecialWeaponKind)def.specialKind : LR2.Weapons.Special.SpecialWeaponKind.None;
                // B429: beams are drawn as beams again; the drum's shell is no tracer
                if (special == LR2.Weapons.Special.SpecialWeaponKind.LaserRifle) LR2SpecialFx.SpawnLaserBeam(muzzle, end, friendly);
                else if (special == LR2.Weapons.Special.SpecialWeaponKind.RailRifle) LR2SpecialFx.SpawnRailBeam(muzzle, end);
                else if (special == LR2.Weapons.Special.SpecialWeaponKind.ArcGun) LR2SpecialFx.SpawnArcBolt(muzzle, end, false);
                else if (!_hsActive && special != LR2.Weapons.Special.SpecialWeaponKind.GrenadeLauncher)
                    TracerSystem.Spawn(muzzle, end, friendly, null, LR2.Weapons.BulletPath.For(def, s.suppressed), isKiller); // the bullet cam draws its own round
                if (flashes != null)
                {
                    for (int m = 0; m < flashes.Length; m++)
                        if (flashes[m] != null)
                        {
                            if (s.suppressed) flashes[m].PlaySuppressed(); // 12-22: the pistol starts with its suppressor
                            else flashes[m].Play();
                        }
                }
                var gun = isKiller && _killer != null ? _killer.ActiveFirearm : null;
                var profile = s.audioProfile != null ? s.audioProfile
                    : (gun != null && gun.Definition != null ? gun.Definition.audio : (def != null ? def.audio : null));
                if (profile == null) continue;
                if (!isKiller)
                {
                    var lens = Lens != null ? Lens.transform.position : muzzle;
                    if ((muzzle - lens).sqrMagnitude > otherShotAudioRange * otherShotAudioRange) continue;
                }
                LR2.Weapons.LR2Firearm.PlayWeaponShotAudio(
                    profile, muzzle, firstPerson: isKiller, suppressed: s.suppressed, aiming: s.aiming || (isKiller && aimBlend > 0.5f),
                    indoors: s.indoors, firstShot: s.firstOfBurst, overheat: 0f, shotCounter: i, triggerHeld: false);
            }
        }

        private ReplayActor FindExtra(Combatant c)
        {
            if (c == null) return null;
            for (int i = 0; i < _extras.Count; i++)
                if (_extras[i].sc != null && _extras[i].sc.Combatant == c) return _extras[i];
            return null;
        }

        /// <summary>True when time falls inside a recording gap (a soldier dead and respawned inside the window): hide, never glide.</summary>
        private static bool InRecordingGap(List<PoseSample> list, float time)
        {
            for (int i = 0; i < list.Count - 1; i++)
                if (list[i + 1].time - list[i].time > 0.3f && time > list[i].time && time < list[i + 1].time) return true;
            return false;
        }

        private void ApplyExtras(float sampleTime)
        {
            for (int i = 0; i < _extras.Count; i++)
            {
                var a = _extras[i];
                if (a.body == null) continue;
                var list = a.poses;
                bool present = list.Count > 0 && sampleTime >= list[0].time - 0.12f && !InRecordingGap(list, sampleTime);
                if (a.body.activeSelf != present) a.body.SetActive(present);
                if (a.gun != null && a.gun.activeSelf != present) a.gun.SetActive(present);
                if (!present) continue;
                ApplyPose(a.body, a.bones, a.gun, list, sampleTime, out _, out _, out _, out _, out _);
                LR2SightMirror.ReplayAim(a.mirrors, PoseAim(list, sampleTime));
            }
        }

        /// <summary>B321: the recorded aim of a soldier at this moment of the replay (the last sample at or before it).</summary>
        private static float PoseAim(List<PoseSample> list, float time)
        {
            if (list == null || list.Count == 0) return 0f;
            int i = list.Count - 1;
            while (i > 0 && list[i].time > time) i--;
            return list[i].aim;
        }

        /// <summary>
        /// Keeps the gun's low-passed place in the lens: the recorded camera carries bot aim tremor sway, bodycam turn lag and damage
        /// shake that the gun does not, which read as the gun wandering/flinching. Recoil and real motion pass (time constant is tunable).
        /// </summary>
        private Quaternion StabilizeLens(Quaternion camRot, Quaternion gunRot, float sampleTime)
        {
            Quaternion rel = Quaternion.Inverse(camRot) * gunRot;
            float dtS = sampleTime - _lensRelLastTime;
            if (!_lensRelValid || dtS <= 0f || dtS > 0.1f)
            {
                _lensRelSmooth = rel;
                _lensRelValid = true;
            }
            else
            {
                float alpha = 1f - Mathf.Exp(-dtS / Mathf.Max(0.01f, lensStabilizeTime));
                _lensRelSmooth = Quaternion.Slerp(_lensRelSmooth, rel, alpha);
            }
            _lensRelLastTime = sampleTime;
            Quaternion stable = gunRot * Quaternion.Inverse(_lensRelSmooth);
            return Quaternion.Slerp(camRot, stable, lensGunStabilize);
        }

        private void ReplayHits(float sampleTime)
        {
            for (int i = 0; i < _replayHits.Count; i++)
            {
                var h = _replayHits[i];
                if (h.played || sampleTime < h.time) continue;
                h.played = true;
                _replayHits[i] = h;
                HUDController.ShowReplayHit(h.headshot, h.killed, h.point, h.armorHit, h.armorBroken);
            }
        }

        private void ReplayKillerDamagedHits(float sampleTime, Transform camTf)
        {
            for (int i = 0; i < _replayKillerDamaged.Count; i++)
            {
                var h = _replayKillerDamaged[i];
                if (h.played || sampleTime < h.time) continue;
                h.played = true;
                _replayKillerDamaged[i] = h;
                CameraShake.ReplayHitTaken(h.damage, h.headshot, h.attackerPos, camTf);
            }
        }

        /// <summary>Kinemation FPSCameraController.PlayCameraShake, mirrored for the replay camera.</summary>
        private void PlayReplayShake()
        {
            if (_shakeAsset == null) return;
            _shakePlayback = 0f;
            _shakeTarget = new Vector3(FPSCameraShake.GetTarget(_shakeAsset.pitch), FPSCameraShake.GetTarget(_shakeAsset.yaw), FPSCameraShake.GetTarget(_shakeAsset.roll));
        }

        /// <summary>Kinemation FPSCameraController.UpdateCameraShake, mirrored (same curve, targets and smoothing).</summary>
        private void UpdateReplayShake(float dt)
        {
            if (_shakeAsset == null) { _shake = Vector3.zero; return; }
            float length = _shakeAsset.shakeCurve.GetCurveLength();
            _shakePlayback = Mathf.Clamp(_shakePlayback + dt * _shakeAsset.playRate, 0f, length);
            float alpha = KMath.ExpDecayAlpha(_shakeAsset.smoothSpeed, dt);
            if (!KAnimationMath.IsWeightRelevant(alpha)) alpha = 1f;
            Vector3 target = _shakeAsset.shakeCurve.GetValue(_shakePlayback);
            target.x *= _shakeTarget.x;
            target.y *= _shakeTarget.y;
            target.z *= _shakeTarget.z;
            _shake = Vector3.Lerp(_shake, target, alpha);
        }

        /// <summary>The live player's FOV: settings hip FOV (Hor+) x the weapon's ADS multiplier, eased by the aim blend.</summary>
        private float ReplayFov(float aspect, float aimBlend)
        {
            float hip = LR2Settings.VerticalFov(LR2Settings.FieldOfView, aspect);
            float mult = _killerGunDef != null ? _killerGunDef.adsFovMultiplier : 0.8f;
            float e = Mathf.Clamp01(aimBlend);
            e = e * e * (3f - 2f * e);
            return Mathf.Lerp(hip, hip * mult, e);
        }

        /// <summary>
        /// RetargetProxy.AlignBody's first-person eye lock for the killer puppet: the model's eye onto the lens, the body
        /// pulled back by the same amount, then both arms re-solved onto the recorded holds so the hands stay on the gun.
        /// </summary>
        private void AlignKillerToLens(Snapshot k)
        {
            _execOn = 0f;
            if (_killerPuppet == null || _kArm == null) return;
            Vector3 fwd = Quaternion.Euler(0f, k.yaw, 0f) * Vector3.forward;
            if (_killerPuppetVisualHips != null)
            {
                // GenericBoneMirror live 1P parity: pull ONLY the visual military hips back behind the lens (never shift the
                // whole root by eyePos - visEyePos, which pushed shoulders/sleeves into the camera on military puppets).
                if (_execWay >= 0 && !_replayHasHandLocks)
                {   // with the knife out no holds are recorded: the hands keep their recorded place while the chest goes back
                    _replayLHandPos = _kArm[2].position; _replayLHandRot = _kArm[2].rotation;
                    _replayRHandPos = _kArm[5].position; _replayRHandRot = _kArm[5].rotation;
                    _replayHasHandLocks = true;
                }
                if (_killerBodyBack > 0f)
                    _killerPuppetVisualHips.position -= fwd * _killerBodyBack;
                Vector3 clear = ExecutionClear(k, fwd);
                if (clear.sqrMagnitude > 1e-8f) _killerPuppetVisualHips.position += clear;     // the chest goes out of the lens
                return;
            }
            Vector3 shift = k.eyePos - k.visEyePos - fwd * _killerBodyBack;
            if (shift.sqrMagnitude < 1e-8f || shift.sqrMagnitude > 0.25f * 0.25f) return; // nothing to do / teleport guard
            _killerPuppet.transform.position += shift;
        }

        private void LockKillerHandsToWeapon()
        {
            if (_killerPuppet == null || _kArm == null) return;
            Vector3 lp = _replayHasHandLocks ? _replayLHandPos : _kArm[2].position;
            Quaternion lr = _replayHasHandLocks ? _replayLHandRot : _kArm[2].rotation;
            Vector3 rp = _replayHasHandLocks ? _replayRHandPos : _kArm[5].position;
            Quaternion rr = _replayHasHandLocks ? _replayRHandRot : _kArm[5].rotation;
            if (_execWay >= 0 && ExecutionArms(lp, lr, rp, rr)) return;
            RetargetProxy.Solve(_kArm[0], _kArm[1], _kArm[2], lp, lr, 1f);
            RetargetProxy.Solve(_kArm[3], _kArm[4], _kArm[5], rp, rr, 1f);
            DebugKillerHandError = Mathf.Max(Vector3.Distance(_kArm[2].position, lp), Vector3.Distance(_kArm[5].position, rp));
        }

        private static Transform[] MapMirrorArmBones(GenericBoneMirror gm, Transform liveRoot, Transform puppetRoot)
        {
            if (gm == null || liveRoot == null || puppetRoot == null) return null;
            var bones = new[] { gm.VisualLeftUpperArm, gm.VisualLeftLowerArm, gm.VisualLeftHand,
                                gm.VisualRightUpperArm, gm.VisualRightLowerArm, gm.VisualRightHand };
            var map = new Transform[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) return null;
                string path = RelativePath(liveRoot, bones[i]);
                map[i] = path == null ? null : (path.Length == 0 ? puppetRoot : puppetRoot.Find(path));
                if (map[i] == null) return null;
            }
            return map;
        }

        private static Transform[] MapArmBones(Animator liveVisual, Transform liveRoot, Transform puppetRoot)
        {
            if (liveVisual == null || liveRoot == null || puppetRoot == null || !liveVisual.isHuman) return null;
            var ids = new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                              HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand };
            var map = new Transform[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                var live = liveVisual.GetBoneTransform(ids[i]);
                if (live == null) return null;
                string path = RelativePath(liveRoot, live);
                map[i] = path == null ? null : (path.Length == 0 ? puppetRoot : puppetRoot.Find(path));
                if (map[i] == null) return null;
            }
            return map;
        }

        private static string RelativePath(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (var c = t; c != null; c = c.parent)
            {
                if (c == root) { parts.Reverse(); return string.Join("/", parts); }
                parts.Add(c.name);
            }
            return null;
        }

        private static void ApplyVictimCollapse(GameObject victimPuppet, GameObject gunPuppet, float progress, Vector3 deathDir)
        {
            if (victimPuppet == null || progress <= 0f) return;
            float smooth = progress * progress * (3f - 2f * progress);
            Vector3 fallAxis = Vector3.Cross(Vector3.up, deathDir);
            if (fallAxis.sqrMagnitude < 0.01f) fallAxis = Vector3.right;
            else fallAxis.Normalize();

            // Knock body back & collapse down to prone level cleanly on the floor
            Vector3 drift = deathDir * (0.34f * smooth) + Vector3.down * (0.82f * smooth);
            victimPuppet.transform.position += drift;
            Quaternion dropRot = Quaternion.AngleAxis(82f * smooth, fallAxis) * Quaternion.Euler(0f, 0f, 16f * smooth);
            victimPuppet.transform.rotation = dropRot * victimPuppet.transform.rotation;

            if (gunPuppet != null)
            {
                // B59b: Drop weapon outward beside the collapsing puppet and down to the floor rather than backwards through chest.
                gunPuppet.transform.position += fallAxis * (0.34f * smooth) + Vector3.down * (0.92f * smooth);
                gunPuppet.transform.rotation = Quaternion.Euler(65f * smooth, 35f * smooth, -55f * smooth) * gunPuppet.transform.rotation;
            }
        }

        private static void ApplyPose(
            GameObject puppet, Transform[] bones, GameObject gunPuppet, List<PoseSample> list, float time,
            out bool hasHands, out Vector3 lPos, out Quaternion lRot, out Vector3 rPos, out Quaternion rRot)
        {
            hasHands = false;
            _poseFlinch = Quaternion.identity;
            _poseGlow = 0f;
            lPos = rPos = Vector3.zero;
            lRot = rRot = Quaternion.identity;
            if (puppet == null || bones == null || list.Count == 0) return;
            PoseSample a = list[0], b = list[0];
            float t = 0f;
            if (time >= list[list.Count - 1].time) a = b = list[list.Count - 1];
            else if (time > list[0].time)
                for (int i = 0; i < list.Count - 1; i++)
                    if (time <= list[i + 1].time)
                    {
                        a = list[i];
                        b = list[i + 1];
                        t = Mathf.InverseLerp(a.time, b.time, time);
                        break;
                    }
            puppet.transform.SetPositionAndRotation(Vector3.Lerp(a.rootPos, b.rootPos, t), Quaternion.Slerp(a.rootRot, b.rootRot, t));
            _poseGlow = Mathf.Lerp(a.glow, b.glow, t);
            _poseFlinch = a.hasFlinch && b.hasFlinch ? Quaternion.Slerp(a.flinchRot, b.flinchRot, t) : (a.hasFlinch ? a.flinchRot : Quaternion.identity);
            int n = Mathf.Min(bones.Length, a.localRot.Length);
            for (int i = 1; i < n; i++) // 0 = root (set above)
            {
                var bone = bones[i];
                if (bone == null) continue;
                bone.localPosition = Vector3.Lerp(a.localPos[i], b.localPos[i], t);
                bone.localRotation = Quaternion.Slerp(a.localRot[i], b.localRot[i], t);
            }
            // no gun in the hands (the knife is out): the copy does not hang where it was last seen
            if (gunPuppet != null && gunPuppet.activeSelf != a.hasWeapon) gunPuppet.SetActive(a.hasWeapon);
            if (gunPuppet != null && a.hasWeapon)
            {
                if (b.hasWeapon)
                    gunPuppet.transform.SetPositionAndRotation(Vector3.Lerp(a.weaponPos, b.weaponPos, t), Quaternion.Slerp(a.weaponRot, b.weaponRot, t));
                else
                    gunPuppet.transform.SetPositionAndRotation(a.weaponPos, a.weaponRot);
                if (a.hasHandLocks && b.hasHandLocks)
                {
                    hasHands = true;
                    Vector3 lRel = Vector3.Lerp(a.lHandRelPos, b.lHandRelPos, t);
                    Quaternion lQ = Quaternion.Slerp(a.lHandRelRot, b.lHandRelRot, t);
                    Vector3 rRel = Vector3.Lerp(a.rHandRelPos, b.rHandRelPos, t);
                    Quaternion rQ = Quaternion.Slerp(a.rHandRelRot, b.rHandRelRot, t);
                    lPos = gunPuppet.transform.TransformPoint(lRel);
                    lRot = gunPuppet.transform.rotation * lQ;
                    rPos = gunPuppet.transform.TransformPoint(rRel);
                    rRot = gunPuppet.transform.rotation * rQ;
                }
            }
        }

        /// <summary>Render-only copy (no colliders, physics, scripts, animators) of a soldier's SWAT body or weapon; preserves MuzzleFlash if requested.</summary>
        private static GameObject MakePuppet(GameObject source, string name, bool keepShadowsOnly, bool keepMuzzleFlash = false, bool isPlayerTeamLaser = false, bool keepScope = false, bool body = false)
        {
            if (source == null) return null;
            var kind = (body ? Copy.Body : Copy.None) | (keepShadowsOnly ? Copy.ShadowsOnly : Copy.None) | (keepMuzzleFlash ? Copy.Flash : Copy.None) | (keepScope ? Copy.Scope : Copy.None);
            if (!TakeReady(source, kind, out var p, out var holder)) p = Prepare(source, kind, out holder);
            p.name = name;
            bool hasWeaponLaser = !body && source.GetComponentInChildren<WeaponLaser>(true) != null;
            // B274: the live gun's laser leaves its LaserOrigin and is zeroed to its sight; find both on the copy by path
            // (the first "LaserEmitter" found could be one on an attachment that is not mounted, and an unzeroed beam ran off to the side)
            var srcGun = hasWeaponLaser ? source.GetComponentInChildren<LR2Firearm>(true) : null;
            string laserPath = srcGun != null ? RelativePath(source.transform, srcGun.LaserOrigin) : null;
            string sightPath = srcGun != null ? RelativePath(source.transform, srcGun.ActiveAimPointTransform) : null;
            if (holder != null)       // none: it was warmed, and stands awake far below the map
            {
                p.transform.SetParent(null, true);
                Destroy(holder);
                p.SetActive(true);
            }
            if (hasWeaponLaser)
            {
                Transform muzzle = laserPath != null ? (laserPath.Length == 0 ? p.transform : p.transform.Find(laserPath)) : null;
                Transform sight = sightPath != null ? (sightPath.Length == 0 ? p.transform : p.transform.Find(sightPath)) : null;
                if (muzzle == null)
                foreach (var t in p.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "LaserEmitter") { muzzle = t; break; } // B136: the laser device
                    if (t.name == "Muzzle" && muzzle == null) muzzle = t;
                }
                if (muzzle != null)
                {
                    var wl = p.AddComponent<WeaponLaser>();
                    wl.SetExternalMuzzle(muzzle, p.transform, isPlayerTeamLaser, sight);
                }
            }
            return p;
        }

        /// <summary>The copy without scripts, physics and sound, under a holder that is switched off.</summary>
        private static GameObject Prepare(GameObject source, Copy kind, out GameObject holder)
        {
            bool keepShadowsOnly = (kind & Copy.ShadowsOnly) != 0, keepMuzzleFlash = (kind & Copy.Flash) != 0, keepScope = (kind & Copy.Scope) != 0;
            float began = Time.realtimeSinceStartup;
            // Copy under an inactive holder so no copied gameplay script runs Awake/OnEnable before it is stripped.
            holder = new GameObject("KillcamPuppetHolder");
            holder.SetActive(false);
            var p = Instantiate(source, holder.transform);
            float copied = Time.realtimeSinceStartup;
            s_copyMs += (copied - began) * 1000f;
            if ((kind & Copy.Body) != 0) DropCarried(p);
            // B136: the robot puppet copies the whole soldier, whose scripts require each other (BotController -> SoldierController
            // -> SoldierMovement -> CharacterController): strip in passes, never a component another one still requires
            for (int pass = 0; pass < 6; pass++)
            {
                bool removed = false;
                foreach (var mb in p.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null || (keepMuzzleFlash && (mb is MuzzleFlash || mb is LR2SightMirror)) || IsRequiredByOther(mb)) continue;
                    if (keepScope && mb is UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData) continue;   // B321: the scope picture
                    DestroyImmediate(mb);
                    removed = true;
                }
                if (!removed) break;
            }
            foreach (var j in p.GetComponentsInChildren<Joint>(true)) DestroyImmediate(j);
            foreach (var rb in p.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
            foreach (var c in p.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var an in p.GetComponentsInChildren<Animator>(true)) DestroyImmediate(an);
            // a sound filter requires its source: the filters go first, or the source stays on the copy and Unity logs an error
            foreach (var f in p.GetComponentsInChildren<Behaviour>(true))
                if (f is AudioLowPassFilter || f is AudioHighPassFilter || f is AudioReverbFilter || f is AudioEchoFilter || f is AudioDistortionFilter || f is AudioChorusFilter) DestroyImmediate(f);
            foreach (var au in p.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(au);
            // B136: the robot puppet is a copy of the whole soldier: no second listener, no navmesh agent on a render copy
            foreach (var al in p.GetComponentsInChildren<AudioListener>(true)) DestroyImmediate(al);
            foreach (var ag in p.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) DestroyImmediate(ag);
            // scope cameras on the copied gun (MK18 has four) must not render a second picture-in-picture
            // (B321: the killer's copy keeps the picture target; LR2ScopeView.ForCopy runs those cameras while the replay aims)
            foreach (var cam in p.GetComponentsInChildren<Camera>(true)) { cam.enabled = false; if (!keepScope) cam.targetTexture = null; }
            if (!keepMuzzleFlash)
            {
                foreach (var l in p.GetComponentsInChildren<Light>(true)) l.enabled = false;
                foreach (var ps in p.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
            }
            else
            {
                foreach (var ps in p.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = ps.main;
                    main.playOnAwake = false;
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            foreach (var r in p.GetComponentsInChildren<Renderer>(true))
            {
                // B14.1: Keep disabled attachments, sights, and laser helper renderers off instead of illuminating inactive parts.
                if (!r.enabled) continue;
                // B14.1: the killer keeps the live first-person head hiding (shadow only, like the player's own view);
                // everything else, and the whole victim, renders normally.
                // B321: what casts no shadow live (sight glass and its mirror, scope lens, barrel glow, markers) casts none here either
                if (!keepShadowsOnly && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            // The copied laser beam and dot keep their last world positions (frozen second beam, floating dot): remove them.
            foreach (var lr in p.GetComponentsInChildren<LineRenderer>(true)) DestroyImmediate(lr);
            foreach (var t in p.GetComponentsInChildren<Transform>(true))
                if (t != null && t != p.transform && t.name == "LaserDot") DestroyImmediate(t.gameObject);
            s_stripMs += (Time.realtimeSinceStartup - copied) * 1000f;
            return p;
        }

        private void BuildPuppets()
        {
            _puppets = false;
            var kRoot = VisualRoot(_killer);
            var vRoot = VisualRoot(_victim);
            if (kRoot == null || vRoot == null || _killerPoseReplay.Count == 0 || _victimPoseReplay.Count == 0) return;
            // copy the killer with its first-person renderers in their live first-person state (shadow only)
            _killer.SetHeadHidden(true);
            LR2.FX.LR2Dismember.BeginIntactCopy(_killer);
            _killerPuppet = MakePuppet(kRoot.gameObject, "KillcamPuppet_Killer", true, body: true);
            LR2.FX.LR2Dismember.EndIntactCopy(_killer);
            _killer.SetHeadHidden(false);
            LR2.FX.LR2Dismember.BeginIntactCopy(_victim);
            _victimPuppet = MakePuppet(vRoot.gameObject, "KillcamPuppet_Victim", false, body: true);
            LR2.FX.LR2Dismember.EndIntactCopy(_victim);
            var kProxy = _killer.GetComponent<RetargetProxy>();
            var kMirror = _killer.GetComponent<GenericBoneMirror>();
            _kArm = kProxy != null
                ? MapArmBones(kProxy.Visual, kRoot, _killerPuppet.transform)
                : (kMirror != null ? MapMirrorArmBones(kMirror, kRoot, _killerPuppet.transform) : null);
            _killerPuppetVisualHips = null;
            if (kProxy == null && kMirror != null && kMirror.VisualHips != null)
            {
                string hipsPath = RelativePath(kRoot, kMirror.VisualHips);
                if (hipsPath != null)
                    _killerPuppetVisualHips = hipsPath.Length == 0 ? _killerPuppet.transform : _killerPuppet.transform.Find(hipsPath);
            }
            _killerBodyBack = kProxy != null ? kProxy.FirstPersonBodyBack : (kMirror != null ? kMirror.FirstPersonBodyBack : 0.045f);
            _killerPuppetBones = PuppetBones(_killer, _killerPuppet);
            _victimPuppetBones = PuppetBones(_victim, _victimPuppet);
            var kGun = _killer.ActiveFirearm;
            var vGun = _victim.ActiveFirearm;
            _killerGunDef = kGun != null ? kGun.Definition : null;
            _shakeAsset = kGun != null ? kGun.CameraShakeAsset : null;
            var local = Combat.Combatant.FindLocalPlayer();
            bool IsGreen(SoldierController sc)
            {
                if (sc == null || sc.Combatant == null) return false;
                if (sc.Combatant.IsLocalPlayer) return true;
                return local != null ? !sc.Combatant.IsHostileTo(local) : !sc.Combatant.IsBot;
            }
            bool killerGreenLaser = IsGreen(_killer);
            bool victimGreenLaser = IsGreen(_victim);
            _killerGunPuppet = kGun != null ? MakePuppet(kGun.gameObject, "KillcamPuppet_KillerGun", false, keepMuzzleFlash: true, isPlayerTeamLaser: killerGreenLaser, keepScope: true) : null;
            _victimGunPuppet = vGun != null ? MakePuppet(vGun.gameObject, "KillcamPuppet_VictimGun", false, keepMuzzleFlash: true, isPlayerTeamLaser: victimGreenLaser) : null;
            MakeKnife();
            _killerMirrors = LR2SightMirror.TakeOver(_killerGunPuppet);
            _victimMirrors = LR2SightMirror.TakeOver(_victimGunPuppet);
            _killerScopes = LR2ScopeView.ForCopy(_killerGunPuppet);
            _killerGlow = LR2.Core.LR2RunFlags.HasFlag("-lr2NoKillGlow") || kGun == null || kGun.GunFx == null ? null : kGun.GunFx.GlowOnCopy(_killerGunPuppet);
            if (_killerGlow != null) Debug.Log("[LR2] killcam barrel glow: " + _killerGlow.Count + " parts, now " + kGun.GunFx.GlowNow.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            // 12-22: in the dark the replay shows the others as the live view does; the arms and the gun it looks over stay as they are
            LR2SoldierRim.OwnCopy(_killerPuppet, _killerGunPuppet);
            LR2SoldierRim.Copy(_victimPuppet, _victimGunPuppet);
            _puppetMuzzle = null;
            _puppetMuzzleFlashes = _killerGunPuppet != null ? _killerGunPuppet.GetComponentsInChildren<MuzzleFlash>(true) : null;
            if (_killerGunPuppet != null)
                foreach (var t in _killerGunPuppet.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Muzzle") { _puppetMuzzle = t; break; }
            _victimMuzzle = null;
            _victimGunDef = vGun != null ? vGun.Definition : null;
            _victimMuzzleFlashes = _victimGunPuppet != null ? _victimGunPuppet.GetComponentsInChildren<MuzzleFlash>(true) : null;
            if (_victimGunPuppet != null)
                foreach (var t in _victimGunPuppet.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Muzzle") { _victimMuzzle = t; break; }
            _killerPuppetChest = null;
            Transform liveChest = kMirror != null ? kMirror.VisualChest : (kProxy != null ? kProxy.VisualChest : null);
            if (liveChest != null)
            {
                string chestPath = RelativePath(kRoot, liveChest);
                if (chestPath != null) _killerPuppetChest = chestPath.Length == 0 ? _killerPuppet.transform : _killerPuppet.transform.Find(chestPath);
            }
            _killerFlinch = Quaternion.identity;
            // hide the live bodies (killer keeps playing unseen, victim is a ragdoll) until the replay ends
            _hiddenLive.Clear();
            foreach (var sc in new[] { _killer, _victim })
                foreach (var r in sc.GetComponentsInChildren<Renderer>(true))
                    if (r.enabled) { r.enabled = false; _hiddenLive.Add(r); }
            if (_victim.DroppedWeapon != null)
                foreach (var r in _victim.DroppedWeapon.GetComponentsInChildren<Renderer>(true))
                    if (r.enabled) { r.enabled = false; _hiddenLive.Add(r); }
            // the live lasers turn their beams back on every frame; pause them so only the puppet's laser shows
            _pausedLasers.Clear();
            foreach (var sc in new[] { _killer, _victim })
                foreach (var wl in sc.GetComponentsInChildren<WeaponLaser>(true))
                    if (wl.enabled) { wl.enabled = false; _pausedLasers.Add(wl); }
            BuildExtras(kRoot);
            LR2.FX.LR2Dismember.SetLiveVisible(false);
            _puppets = true;
        }

        private static readonly System.Comparison<ReplayActor> ByScore = (x, y) => x.score.CompareTo(y.score);
        private readonly List<ReplayActor> _extraCandidates = new List<ReplayActor>(16);

        /// <summary>
        /// Third-party soldiers (everyone but killer and victim) replayed from their own recorded poses and guns, closest to the
        /// killer first (capped), so the replay shows where they REALLY were; their live bodies are hidden until End().
        /// </summary>
        private void BuildExtras(Transform killerRoot)
        {
            _extras.Clear();
            if (!replayOtherSoldiers || maxReplayExtraSoldiers <= 0) return;
            Vector3 refPos = _killerReplay.Count > 0 ? _killerReplay[_killerReplay.Count - 1].eyePos : _killer.transform.position;
            float r2 = extraSoldierRange * extraSoldierRange;
            _extraCandidates.Clear();
            foreach (var kv in _poses)
            {
                var sc = kv.Key;
                if (sc == null || sc == _killer || sc == _victim || !sc.isActiveAndEnabled) continue;
                var actor = new ReplayActor { sc = sc };
                CopyPoseWindow(sc, _replayStartTime, _replayEndTime, actor.poses);
                if (actor.poses.Count == 0) continue;
                float best = float.MaxValue;
                for (int i = 0; i < actor.poses.Count; i++)
                    best = Mathf.Min(best, (actor.poses[i].rootPos - refPos).sqrMagnitude);
                if (best > r2) continue;
                actor.score = best;
                _extraCandidates.Add(actor);
            }
            _extraCandidates.Sort(ByScore);
            var local = Combat.Combatant.FindLocalPlayer();
            for (int c = 0; c < _extraCandidates.Count && _extras.Count < maxReplayExtraSoldiers; c++)
            {
                var a = _extraCandidates[c];
                var root = VisualRoot(a.sc);
                if (root == null) continue;
                LR2.FX.LR2Dismember.BeginIntactCopy(a.sc);
                a.body = MakePuppet(root.gameObject, "KillcamPuppet_Extra_" + a.sc.name, false, body: true);
                LR2.FX.LR2Dismember.EndIntactCopy(a.sc);
                if (a.body == null) continue;
                a.bones = PuppetBones(a.sc, a.body);
                var gun = a.sc.ActiveFirearm;
                GameObject gunSrc = gun != null ? gun.gameObject : a.sc.DroppedWeapon;
                a.def = gun != null ? gun.Definition : null;
                bool green = a.sc.Combatant != null && (a.sc.Combatant.IsLocalPlayer ||
                    (local != null ? !a.sc.Combatant.IsHostileTo(local) : !a.sc.Combatant.IsBot));
                a.gun = gunSrc != null ? MakePuppet(gunSrc, "KillcamPuppet_ExtraGun_" + a.sc.name, false, keepMuzzleFlash: true, isPlayerTeamLaser: green) : null;
                a.flashes = a.gun != null ? a.gun.GetComponentsInChildren<MuzzleFlash>(true) : null;
                a.mirrors = LR2SightMirror.TakeOver(a.gun);
                LR2SoldierRim.Copy(a.body, a.gun);
                if (a.gun != null)
                    foreach (var t in a.gun.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Muzzle") { a.muzzle = t; break; }
                // hide the live body, its dropped gun and its laser for the whole replay (they stand in the present, not the past)
                foreach (var r in a.sc.GetComponentsInChildren<Renderer>(true))
                    if (r.enabled) { r.enabled = false; _hiddenLive.Add(r); }
                if (a.sc.DroppedWeapon != null)
                    foreach (var r in a.sc.DroppedWeapon.GetComponentsInChildren<Renderer>(true))
                        if (r.enabled) { r.enabled = false; _hiddenLive.Add(r); }
                foreach (var wl in a.sc.GetComponentsInChildren<WeaponLaser>(true))
                    if (wl.enabled) { wl.enabled = false; _pausedLasers.Add(wl); }
                _extras.Add(a);
            }
            _extraCandidates.Clear();
        }

        /// <summary>B136: robot puppets map bones by path (their copied guns are removed first); SWAT puppets keep index order.</summary>
        private Transform[] PuppetBones(SoldierController sc, GameObject puppet)
        {
            if (puppet == null) return null;
            if (sc != null && _poses.TryGetValue(sc, out var track) && track.paths != null)
            {
                if (track.itemPaths != null)
                    foreach (var ip in track.itemPaths)
                    {
                        var copy = ip.Length > 0 ? puppet.transform.Find(ip) : null;
                        if (copy != null) DestroyImmediate(copy.gameObject);
                    }
                foreach (var cam in puppet.GetComponentsInChildren<Camera>(true)) DestroyImmediate(cam.gameObject);
                return MapByPaths(puppet.transform, track.paths);
            }
            return puppet.GetComponentsInChildren<Transform>(true);
        }

        private GameObject ResolveDismemberPuppet(SoldierController sc)
        {
            if (sc == null) return null;
            if (sc == _victim) return _victimPuppet;
            if (sc == _killer) return _killerPuppet;
            for (int i = 0; i < _extras.Count; i++)
                if (_extras[i].sc == sc) return _extras[i].body;
            return null;
        }

        private void DestroyPuppets()
        {
            LR2.FX.LR2Dismember.ClearKillcam();
            LR2.FX.LR2Dismember.SetLiveVisible(true);
            foreach (var wl in _pausedLasers) if (wl != null) wl.enabled = true;
            _pausedLasers.Clear();
            foreach (var r in _hiddenLive) if (r != null) r.enabled = true;
            _hiddenLive.Clear();
            for (int i = 0; i < _extras.Count; i++)
            {
                if (_extras[i].body != null) Destroy(_extras[i].body);
                if (_extras[i].gun != null) Destroy(_extras[i].gun);
            }
            _extras.Clear();
            _victimMuzzle = null;
            _victimMuzzleFlashes = null;
            _victimGunDef = null;
            _killerPuppetChest = null;
            _killerMirrors = _victimMirrors = null;
            _killerScopes = null;
            _killerGlow = null;
            _lensRelValid = false;
            foreach (var p in new[] { _killerPuppet, _victimPuppet, _killerGunPuppet, _victimGunPuppet, _killerKnife })
                if (p != null) Destroy(p);
            _killerPuppet = _victimPuppet = _killerGunPuppet = _victimGunPuppet = _killerKnife = null;
            _killerPuppetBones = _victimPuppetBones = null;
            _puppetMuzzle = null;
            _puppetMuzzleFlashes = null;
            _kArm = null;
            _killerPuppetVisualHips = null;
            _shakeAsset = null;
            _killerGunDef = null;
            _puppets = false;
        }

        private static Snapshot Evaluate(List<Snapshot> list, float time)
        {
            if (list.Count == 1 || time <= list[0].time) return list[0];
            int last = list.Count - 1;
            if (time >= list[last].time) return list[last];
            for (int i = 0; i < last; i++)
            {
                if (time <= list[i + 1].time)
                {
                    Snapshot a = list[i], b = list[i + 1];
                    float t = Mathf.InverseLerp(a.time, b.time, time);
                    return new Snapshot
                    {
                        time = time,
                        bodyPos = Vector3.Lerp(a.bodyPos, b.bodyPos, t),
                        bodyRot = Quaternion.Slerp(a.bodyRot, b.bodyRot, t),
                        eyePos = Vector3.Lerp(a.eyePos, b.eyePos, t),
                        eyeRot = Quaternion.Slerp(a.eyeRot, b.eyeRot, t),
                        fov = Mathf.Lerp(a.fov, b.fov, t),
                        pitch = Mathf.LerpAngle(a.pitch, b.pitch, t),
                        yaw = Mathf.LerpAngle(a.yaw, b.yaw, t),
                        aimBlend = Mathf.Lerp(a.aimBlend, b.aimBlend, t),
                        aimEased = Mathf.Lerp(a.aimEased, b.aimEased, t),
                        localPlayer = a.localPlayer,
                        hasDrivenCam = a.hasDrivenCam && b.hasDrivenCam,
                        visEyePos = Vector3.Lerp(a.visEyePos, b.visEyePos, t)
                    };
                }
            }
            return list[last];
        }

        private void Begin()
        {
            if (_killer == null || _victim == null || Lens == null) return;
            if (s_filmLens != null) SpectatorCamera.Instance?.SetViewTransient((int)SpectatorCamera.ViewMode.Free);     // gives back the head it hides
            _playing = true;
            _kcDismemberMask = 0;
            LR2Audio.ClearExplosionMuffle();
            _endAt = Time.time + (_replayDuration > 0.1f ? _replayDuration : duration);
            _barFrom = Time.time;
            _barShown = 0f;
            TestSkip = false;
            _savedFov = Lens.fieldOfView;
            _savedNearClip = s_filmLens != null ? Lens.nearClipPlane : 0.015f;      // the eye of a dead man has it farther out, and he may live again when the replay ends
            _shake = _shakeTarget = Vector3.zero;
            _shakePlayback = 0f;

            CopyWindow(_killer, _replayStartTime, _replayEndTime, _killerReplay);
            CopyWindow(_victim, _replayStartTime, _replayEndTime, _victimReplay);
            CopyPoseWindow(_killer, _replayStartTime, _replayEndTime, _killerPoseReplay);
            CopyPoseWindow(_victim, _replayStartTime, _replayEndTime, _victimPoseReplay);

            _replayKillerDamaged.Clear();
            for (int i = 0; i < _hitLog.Count; i++)
            {
                var h = _hitLog[i];
                if (h.victim == _event.killer && h.time >= _replayStartTime && h.time <= _replayEndTime)
                {
                    h.played = false;
                    _replayKillerDamaged.Add(h);
                }
            }
            // B132 had cut the replay to the killer's rounds because every shot was drawn from the killer's muzzle. Now each round
            // is drawn from ITS OWN shooter's puppet muzzle (ReplayShots), so the whole window is replayed: the victim's, the
            // killer's and third parties' shots, each with its own tracer colour. Selected here, not in OnKilled: the fatal
            // round's ShotFired comes after the Killed event. Killer only when replayAllShooters is off.
            _replayShots.Clear();
            for (int i = 0; i < _shotLog.Count; i++)
            {
                var rs = _shotLog[i];
                if (rs.time < _replayStartTime || rs.time > _replayEndTime) continue;
                if (!replayAllShooters && rs.shooter != _event.killer) continue;
                rs.played = false;
                rs.firstOfBurst = true;
                for (int j = _replayShots.Count - 1; j >= 0; j--) // previous round of the SAME shooter decides the burst start
                {
                    if (_replayShots[j].shooter != rs.shooter) continue;
                    rs.firstOfBurst = rs.time - _replayShots[j].time > 0.35f;
                    break;
                }
                _replayShots.Add(rs);
            }
            _lensRelValid = false;

            long built = LR2.Core.LR2HitchLog.Begin;
            BuildPuppets();
            LR2.Core.LR2HitchLog.Took("killcam copies set out", built);
            DropReady();
            SetUpKillerTrack();
            if (!_puppets)
            {
                _killerSavedPos = _killer.transform.position;
                _killerSavedRot = _killer.transform.rotation;
                _killerPoseSaved = true;
                _killerAgent = _killer.GetComponent<NavMeshAgent>();
                if (_killerAgent != null)
                {
                    _killerAgentWasEnabled = _killerAgent.enabled;
                    if (_killerAgent.enabled) _killerAgent.enabled = false;
                }
            }
            if (_canvas != null) _canvas.enabled = s_filmLens == null;
            if (_info != null)
                _info.text = $"{_event.killer.DisplayName}   <color=#9AA0A6>{_event.weaponName}  -  {_event.distance:0} m{(_event.headshot ? "  -  HEADSHOT" : "")}  -  REPLAY</color>";
            var kBot = _killer != null ? _killer.GetComponent<LR2.AI.BotController>() : null;
            if (_adaptiveRoot != null)
            {
                // B385: under the new rule the level shows how the match is kept close, and a player who reads that feels it; it is in the match log
                if (kBot != null && kBot.IsAdaptiveMode && !LR2.AI.CloseMatch.On)
                {
                    var snap = LR2.AI.AdaptiveDifficultyTracker.GetSnapshot(kBot);
                    _kcStartReal = Time.unscaledTime;
                    _kcPrevNorm = Mathf.Clamp01(snap.previousTier / LR2.AI.AdaptiveDifficultyTracker.MaxTier);
                    _kcNowNorm = Mathf.Clamp01(snap.currentTier / LR2.AI.AdaptiveDifficultyTracker.MaxTier);
                    _adaptiveRoot.SetActive(true);
                    if (_adaptivePrevDot != null)
                        _adaptivePrevDot.anchorMin = _adaptivePrevDot.anchorMax = new Vector2(_kcPrevNorm, 0.5f);
                    if (_adaptiveNowDot != null)
                        _adaptiveNowDot.anchorMin = _adaptiveNowDot.anchorMax = new Vector2(_kcPrevNorm, 0.5f);
                    if (_adaptiveLabel != null)
                    {
                        string sign = snap.lastDelta >= 0f ? "+" : "";
                        _adaptiveLabel.text =
                            $"<color=#6CE5FF>ADAPTIVE SPECTRUM</color>  <b>{snap.previousTier:0.00}→{snap.currentTier:0.00}</b> " +
                            $"({LR2.AI.AdaptiveDifficultyTracker.FormatTierLabel(snap.currentTier)})  {sign}{snap.lastDelta:0.00}" +
                            $"  ·  <color=#C6CFD8>{snap.reason.ToUpperInvariant()} · {snap.counterTag}</color>";
                    }
                }
                else
                {
                    _adaptiveRoot.SetActive(false);
                }
            }
        }

        private void End()
        {
            if (!_playing) return;
            _playing = false;
            LR2SheetWalls.ShowUntil(float.PositiveInfinity);
            LR2Audio.ClearExplosionMuffle();
            _hsActive = _hsPending = false;
            LogKillcamFrames();
            EndGrenadeCam();
            if (_adaptiveRoot != null) _adaptiveRoot.SetActive(false);
            if (_hsBullet != null) _hsBullet.enabled = false;
            if (_hsSlug != null) _hsSlug.gameObject.SetActive(false);
            DestroyPuppets();
            _killerTrack = null;
            _killerTrackGun = null;
            _killerGunParts = null;
            if (_killer != null)
            {
                _killer.SetHeadHidden(false);
                if (_killerPoseSaved && !_killer.IsDead)
                    _killer.transform.SetPositionAndRotation(_killerSavedPos, _killerSavedRot);
                if (_killerAgent != null && _killerAgentWasEnabled && !_killer.IsDead)
                {
                    _killerAgent.enabled = true;
                    _killerAgent.Warp(_killerSavedPos);
                }
            }
            _killerPoseSaved = false;
            _killerAgent = null;
            if (Lens != null)
            {
                Lens.fieldOfView = _savedFov;
                if (_savedNearClip > 0f) Lens.nearClipPlane = _savedNearClip;
            }
            if (_canvas != null) _canvas.enabled = false;
        }

        // ---- 16: how far the replay is, and the jump key leaves it (matches on this PC only)
        private RectTransform _barRoot, _barFill;
        private float _barFrom, _barShown;
        /// <summary>For checks: presses the skip once.</summary>
        internal static bool TestSkip;

        private void ShowProgress()
        {
            if (_barRoot == null) return;
            bool on = LR2Tweaks.On("KillcamBar") && s_filmLens == null;
            if (_barRoot.gameObject.activeSelf != on) _barRoot.gameObject.SetActive(on);
            if (!on) return;
            // the slow motion of a headshot or a grenade moves the end back: the bar only goes forward
            float share = Mathf.Clamp01((Time.time - _barFrom) / Mathf.Max(0.1f, _endAt - _barFrom));
            _barShown = Mathf.Max(_barShown, share);
            _barFill.anchorMax = new Vector2(_barShown, 1f);
        }

        private bool SkipAsked()
        {
            if (!LR2Tweaks.On("KillcamSkip") || s_filmLens != null || LR2.Net.NetGame.Instance != null) return false;
            if ((_menus != null && _menus.IsPaused) || Time.timeScale <= 0f || LR2.UI.TacticalChatSystem.IsTyping) return false;
            if (Time.time - _barFrom < 0.3f) return false;          // a jump pressed in the last moment of the fight is no skip
            var input = _victim != null ? _victim.GetComponent<PlayerInputSource>() : null;
            bool asked = TestSkip || (input != null && input.JumpPressed);
            if (!asked) return false;
            TestSkip = false;
            LR2Tweaks.Log("KillcamSkip", "after " + (Time.time - _barFrom).ToString("F2") + " s of " + (_endAt - _barFrom).ToString("F2"));
            return true;
        }

        private void BuildOverlay()
        {
            var go = new GameObject("KillcamOverlay");
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 400;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;   // B224: 1920 x 1080 units always fit, also on an ultrawide screen
            void Bar(float yMin, float yMax)
            {
                var b = new GameObject("Bar", typeof(RectTransform), typeof(Image));
                b.transform.SetParent(go.transform, false);
                var rt = (RectTransform)b.transform;
                rt.anchorMin = new Vector2(0f, yMin);
                rt.anchorMax = new Vector2(1f, yMax);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                b.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.95f);
            }
            Bar(0f, 0.09f);
            Bar(0.91f, 1f);
            var theme = Resources.Load<UITheme>("LR2/UITheme");
            TMP_FontAsset titleFont = theme != null ? (theme.headingFont ?? theme.bodyFont) : null;
            TMP_FontAsset infoFont = theme != null ? (theme.bodyFont ?? theme.headingFont) : null;

            TMP_Text Label(string n, float y, float size, Color c, TMP_FontAsset font, float spacing)
            {
                var t = new GameObject(n, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
                t.transform.SetParent(go.transform, false);
                var rt = (RectTransform)t.transform;
                rt.anchorMin = new Vector2(0f, y);
                rt.anchorMax = new Vector2(1f, y);
                rt.sizeDelta = new Vector2(0f, size * 1.6f);
                t.alignment = TextAlignmentOptions.Center;
                if (font != null) t.font = font;
                t.fontStyle = FontStyles.Normal;
                t.fontSize = size;
                t.color = c;
                t.characterSpacing = spacing;
                t.raycastTarget = false;
                return t;
            }
            _title = Label("Title", 0.955f, 36f, new Color(1f, 0.44f, 0.38f, 1f), titleFont, 5f);
            _title.text = "KILLCAM";
            _info = Label("Info", 0.045f, 22f, new Color(0.94f, 0.95f, 0.96f, 0.92f), infoFont, 1.5f);

            RectTransform Strip(string n, Transform parent, Color c)
            {
                var s = new GameObject(n, typeof(RectTransform), typeof(Image));
                s.transform.SetParent(parent, false);
                var img = s.GetComponent<Image>();
                img.color = c;
                img.raycastTarget = false;
                return (RectTransform)s.transform;
            }
            _barRoot = Strip("Progress", go.transform, new Color(1f, 1f, 1f, 0.14f));
            _barRoot.anchorMin = _barRoot.anchorMax = new Vector2(0.5f, 0.016f);
            _barRoot.sizeDelta = new Vector2(360f, 3f);
            _barFill = Strip("Fill", _barRoot, new Color(0.94f, 0.95f, 0.96f, 0.85f));
            _barFill.anchorMin = Vector2.zero;
            _barFill.anchorMax = new Vector2(0f, 1f);
            _barFill.offsetMin = _barFill.offsetMax = Vector2.zero;

            // Adaptive Spectrum indicator pill (only shown when killed by an Adaptive bot)
            _adaptiveRoot = new GameObject("AdaptivePill", typeof(RectTransform), typeof(Image));
            _adaptiveRoot.transform.SetParent(go.transform, false);
            var aRt = (RectTransform)_adaptiveRoot.transform;
            aRt.anchorMin = new Vector2(0.5f, 0.095f);
            aRt.anchorMax = new Vector2(0.5f, 0.095f);
            aRt.pivot = new Vector2(0.5f, 0f);
            aRt.anchoredPosition = Vector2.zero;
            aRt.sizeDelta = new Vector2(900f, 42f);
            _adaptiveRoot.GetComponent<Image>().color = new Color(0.03f, 0.045f, 0.065f, 0.88f);

            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(aRt, false);
            var tRt = (RectTransform)trackGo.transform;
            tRt.anchorMin = new Vector2(0.03f, 0.14f);
            tRt.anchorMax = new Vector2(0.97f, 0.28f);
            tRt.offsetMin = tRt.offsetMax = Vector2.zero;
            trackGo.GetComponent<Image>().color = new Color(0.18f, 0.24f, 0.32f, 0.95f);

            var prevGo = new GameObject("PrevDot", typeof(RectTransform), typeof(Image));
            prevGo.transform.SetParent(tRt, false);
            _adaptivePrevDot = (RectTransform)prevGo.transform;
            _adaptivePrevDot.anchorMin = _adaptivePrevDot.anchorMax = new Vector2(0.5f, 0.5f);
            _adaptivePrevDot.sizeDelta = new Vector2(6f, 10f);
            prevGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.45f);

            var nowGo = new GameObject("NowDot", typeof(RectTransform), typeof(Image));
            nowGo.transform.SetParent(tRt, false);
            _adaptiveNowDot = (RectTransform)nowGo.transform;
            _adaptiveNowDot.anchorMin = _adaptiveNowDot.anchorMax = new Vector2(0.5f, 0.5f);
            _adaptiveNowDot.sizeDelta = new Vector2(8f, 12f);
            nowGo.GetComponent<Image>().color = new Color(0.42f, 0.90f, 1f, 1f);

            var aLblGo = new GameObject("AdaptiveText", typeof(RectTransform), typeof(TextMeshProUGUI));
            aLblGo.transform.SetParent(aRt, false);
            var lRt = (RectTransform)aLblGo.transform;
            lRt.anchorMin = new Vector2(0.02f, 0.30f);
            lRt.anchorMax = new Vector2(0.98f, 0.96f);
            lRt.offsetMin = lRt.offsetMax = Vector2.zero;
            _adaptiveLabel = aLblGo.GetComponent<TextMeshProUGUI>();
            if (infoFont != null) _adaptiveLabel.font = infoFont;
            _adaptiveLabel.fontSize = 18f;
            _adaptiveLabel.alignment = TextAlignmentOptions.Center;
            _adaptiveLabel.color = new Color(0.94f, 0.96f, 0.98f, 0.96f);
            _adaptiveLabel.raycastTarget = false;
            _adaptiveRoot.SetActive(false);

            _canvas.enabled = false;
        }
    }
}
