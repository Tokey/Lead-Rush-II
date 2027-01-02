// Based on KINEMATION FPS Animation Framework demo Weapon (2025). Serialized field names of the demo are kept so the
// LR2 builder can swap the component on demo prefabs without losing animation/recoil setup. LR2 adds the actual
// gunplay: ammo, hitscan ballistics, spread/bloom, layered audio, muzzle flash, casings, tracers and AI noise.
using System;
using System.Collections.Generic;
using System.Reflection;
using Demo.Scripts.Runtime.AttachmentSystem;
using KINEMATION.FPSAnimationFramework.Runtime.Camera;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.AdditiveLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.AdsLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.ViewLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Playables;
using KINEMATION.FPSAnimationFramework.Runtime.Recoil;
using KINEMATION.ProceduralRecoilAnimationSystem.Runtime;
using KINEMATION.Shared.KAnimationCore.Runtime.Core;
using KINEMATION.Shared.KAnimationCore.Runtime.Input;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Weapons
{
    public class LR2Firearm : LR2Item
    {
        [Header("General")]
        [SerializeField] [Range(0f, 120f)] private float fieldOfView = 90f;
        [SerializeField] private FPSAnimationAsset reloadClip;
        [SerializeField] private LR2.Characters.ReloadMotionBridge.Rest reloadRestPose;
        [Tooltip("Reload animation play rate (1 = authored speed). Below 1 = slower, more deliberate reloads.")]
        [SerializeField, Range(0.5f, 1.5f)] private float reloadPlayRate = 0.85f;
        [Tooltip("Multiplies reloadPlayRate. 1.5 = the user's 'reload 1.5x faster' (2026-11-17).")]
        [SerializeField, Range(0.5f, 3f)] private float reloadSpeedMultiplier = 1.5f;
        [Tooltip("Tactical reload: with a round still chambered, the empty-reload clip is cut shortly after the new magazine seats (no charging handle).")]
        [SerializeField] private bool tacticalReload = true;
        [Tooltip("How long after the mag-in cue (fraction of the full clip) a tactical reload ends and blends back to ready.")]
        [SerializeField, Range(0f, 0.3f)] private float tacticalEndAfterMagIn = 0.025f;
        [Tooltip("A tactical reload keeps the chambered round, so the gun holds magazine + 1 (30+1).")]
        [SerializeField] private bool chamberedRoundBonus = true;
        private FPSAnimationAsset _reloadRuntime, _tacticalRuntime;
        // Cut tactical reload shortly after mag-in so the empty-reload twist toward bolt catch/charging handle never plays.
        // B217 (user 12-13 16:57: tactical reload janky): the arms' layer (Kinemation, linear), the gun and hands of
        // ReloadMotionBridge (its own fade, smoothstep), the gun's own animator and the camera's reload motion all settle over the
        // same TacticalBlendOut. Before, the arms were back in 0.16 s, the gun and hands took 0.35 s from a frozen sample, the gun's
        // animator snapped to its rest pose and the bolt let go on the frame of the cut, and the camera went on with the bolt pull.
        private const float TacticalSpeedUp = 1.22f, TacticalBlendOut = 0.24f, EmptyBlendOut = 0.18f, InterruptBlendOut = 0.3f;
        /// <summary>B217: seconds the gun and hands take to settle after this reload stopped (read by ReloadMotionBridge).</summary>
        public float ReloadSettleSeconds { get; private set; } = 0.35f;
        private float _pendingEmptyAt = -1f;            // B217: when the frozen gun animator goes back to its rest pose
        private FPSCameraAnimation _cameraSettle;      // B217: a still camera motion the reload's camera motion blends into
        // B217: -lr2LinearReloadEnd keeps Kinemation's linear fade at the end of a tactical or interrupted reload (for A/B checks)
        private static readonly bool s_linearReloadEnd = LR2.Core.LR2RunFlags.HasFlag("-lr2LinearReloadEnd");
        // 12-22 (user: "can the tac-reload anim be improved? Still looks janky"): a tactical reload follows a time curve (LR2ReloadTiming),
        // its clip goes out in one frame once the magazine sits, and a layer of the gun's profile carries gun and hands on from there to
        // the ready pose (LR2ReloadReturn). The other ends of a reload (empty, interrupted, gun put away) go the same way.
        private LR2ReloadReturn _return;                    // null = reloads end as before 12-22 (-lr2NoReloadReturn, scripted runs)
        private LR2ReloadReturnSettings _returnSettings;
        private LR2.Weapons.Reload.LR2ReloadPlaySettings _playSettings;
        private LR2.Characters.LR2PlayablesController _driver;
        private LR2ReloadTiming _timing;                    // of this gun's clip
        private bool _timingKnown, _timed, _clipOut;        // looked up; this reload follows the curve; its clip is out of the arms
        private bool _clipComing;                           // the clip was started and has no weight yet
        /// <summary>A roster gun whose own reload is animated by its model (revolver, machine gun): its owner, seeing it from his own
        /// eyes, gets no donor reload clip. Timing, sounds and rounds are the same.</summary>
        internal bool ScriptedReload;
        // 1 January: reloads written down as keys (Reload/LR2ReloadScript), laid over the clip or in its place
        private LR2.Weapons.Reload.LR2ReloadPlay _play;     // of this gun; null = none is written
        private LR2.Weapons.Reload.LR2ReloadScript _playOf;
        private LR2.Weapons.Reload.LR2ReloadPlayLink _playLink;
        private bool _staged;                               // this reload is the script's alone: no clip of the arms
        private bool _ruleTimed;                            // the rounds count after a break-off from the moment they always did
        private float _ruleMagIn;
        private int _reloadCount;                           // in this life: everybody who sees the soldier has the same number
        /// <summary>A written reload without a clip is running: its turn of the gun is shown to others as it is.</summary>
        internal bool ReloadStaged => _staged && IsReloading;
        /// <summary>A written reload moves the parts of this gun now.</summary>
        internal bool ReloadWritten => _play != null && (_play.Running || _play.Homing);
        /// <summary>Checks: which variation runs (-1 none).</summary>
        internal int ReloadVariation => _play != null && _play.Running ? _play.Variation : -1;
        /// <summary>Share of a written reload that is over (-1: none runs) and the shares of its sounds.</summary>
        internal float ReloadShare(out Vector3 cues)
        {
            bool runs = _play != null && _play.Running;
            cues = runs ? _play.Cues : default;
            return runs ? _play.Share : -1f;
        }
        private float _clipSeconds, _magOutTime, _magInTime;    // place of the clip in this frame; the cues on the clock of ReloadProgress
        private Transform _magPart;
        private Pose _magRest, _magFrom;                    // the magazine in its place and where a reload was broken off (parent's space)
        private LR2.FX.LR2MagDrop _magDrop;                 // 12-30: the used magazine falls to the floor
        private float _magHomeAt = -1f, _magHomeSeconds = 0.2f;
        private FPSCameraAnimation _cameraReload;           // own copy: its speed and size follow the hands
        private float _cameraLetGoAt = -1f, _cameraLetGo = 0.25f;     // since when and for how long that motion fades out
        private float _supportOn;
        private bool HandsReturn => _return != null && _driver != null;
        /// <summary>The magazine is on its way back into the gun (LR2GunParts leaves it alone).</summary>
        public bool MagazineMoving => _magHomeAt >= 0f;
        private float _activeReloadRate = 1f;
        [SerializeField] private FPSCameraAnimation cameraReloadAnimation;
        [SerializeField] private FPSAnimationAsset grenadeClip;
        [SerializeField] private FPSCameraAnimation cameraGrenadeAnimation;
        [Tooltip("B136: grenade-throw play rate (snappy rapid throw cadence).")]
        [SerializeField, Range(0.5f, 3.5f)] private float grenadeThrowRate = 2.05f;
        private FPSAnimationAsset _grenadeRuntime;

        [Header("Recoil")]
        [SerializeField] private FPSAnimationAsset fireClip;
        [SerializeField] private RecoilAnimData recoilData;
        [Tooltip("Player only: scale of Kinemation's per-shot backward push (demo rifles push 5 cm). In ADS the camera sits on the " +
                 "sight, so the full push moved the optic 2-5 cm behind the eye while firing (11-26).")]
        [SerializeField, Range(0f, 1f)] private float playerPushScale = 0.15f;
        [Tooltip("Player only: scale of Kinemation's backward kick while aiming down sights (its aimLoc.z).")]
        [SerializeField, Range(0f, 1f)] private float playerAdsKickbackScale = 0.3f;
        [SerializeField] private RecoilPatternSettings recoilPatternSettings;
        [SerializeField] private FPSCameraShake cameraShake;
        [Min(0f)] [SerializeField] private float fireRate = 600f;
        [SerializeField] private bool supportsAuto = true;
        [SerializeField] private bool supportsBurst;
        [SerializeField] private int burstLength = 3;

        [Header("Attachments")]
        [SerializeField] private AttachmentGroup<BaseAttachment> barrelAttachments = new AttachmentGroup<BaseAttachment>();
        [SerializeField] private AttachmentGroup<BaseAttachment> gripAttachments = new AttachmentGroup<BaseAttachment>();
        [SerializeField] private List<AttachmentGroup<ScopeAttachment>> scopeGroups = new List<AttachmentGroup<ScopeAttachment>>();
        [Tooltip("B136: Kinemation's own attachment behaviour (the active attachment of each group shows and links its grip/sight " +
                 "layers, cycling works). Off = the old humanoid-driver setup, which hid every attachment and stripped its layers.")]
        [SerializeField] private bool kinemationAttachments;
        [Tooltip("B125 wall-tuck gate: at full ADS only 12 % of Kinemation's collision tuck is left. Kinemation itself tucks fully.")]
        [SerializeField] private bool gateWallTuckInAds = true;
        [Tooltip("B180: share of Kinemation's walk-cycle weapon bob (Additive layer adsScalar) kept while aiming. AAA ADS locks walk bob almost flat so sights stay centered on screen.")]
        [SerializeField, Range(0f, 1f)] private float adsWalkBobScale = 0.08f;
        [Tooltip("Share of Kinemation SwayLayer move/aim sway preserved at full ADS (0.05 = rock-steady AAA ADS; 1.0 = full hip sway).")]
        [SerializeField, Range(0f, 0.5f)] private float adsSwayScale = 0.05f;

        [Header("Sight pivot (B233)")]
        [Tooltip("While aiming, every motion Kinemation adds after its ADS layer (sway, IK motions, recoil, walk bob) turns the gun " +
                 "about the centre of the active sight instead of the grip, so the sight stays where the player looks and the rest of " +
                 "the gun moves around it. Off = the gun as it was before B233.")]
        [SerializeField] private bool sightPivot = true;
        [SerializeField, Range(0f, 1f)] private float sightPivotStrength = 1f;
        [Tooltip("Metres from the iron-sight eye point to the rear sight. With iron sights and the canted aim the gun turns about this " +
                 "point, as a shouldered rifle turns about the cheek, so the rear sight stays in front of the eye.")]
        [SerializeField, Min(0.02f)] private float ironSightPivotDistance = 0.07f;
        [Tooltip("Share of the gun's pitch and yaw swing kept at full ADS, per kind of sight (the roll about the sight line is always " +
                 "kept). Iron sights: the rear sight is a few cm from the eye, so 1 degree of swing throws the two sights far apart on " +
                 "screen. Reflex sights: the dot sits on the pivot, so the gun can swing about it. Scopes: the picture in the lens is " +
                 "drawn along the gun, so any swing moves it (and the bullet) off the aim.")]
        [SerializeField, Range(0f, 1f)] private float ironSwingKeep = 0.04f;
        [SerializeField, Range(0f, 1f)] private float reflexSwingKeep = 0.6f;
        [SerializeField, Range(0f, 1f)] private float scopeSwingKeep = 0f;
        [Tooltip("Player only, with the sight pivot on: share of Kinemation's move and turn sway kept at full ADS. The pivot keeps the " +
                 "sight centred, so the gun body can lag and roll behind a turn again (0.05 was needed without the pivot).")]
        [SerializeField, Range(0f, 1f)] private float adsPivotSwayScale = 0.30f;
        [Tooltip("Player only, with the sight pivot on: share of the walk-cycle weapon bob kept at full ADS (cap of the Additive layer's adsScalar).")]
        [SerializeField, Range(0f, 1f)] private float adsPivotWalkBobScalar = 0.10f;
        [Tooltip("Scale of the pitch and yaw of Kinemation's per-shot camera shake while aiming. That shake turns the camera only, so at " +
                 "full size it threw the sight 2 to 4 degrees off the centre of the screen on every shot; the view recoil itself is not changed.")]
        [SerializeField, Range(0f, 1f)] private float adsCameraShakeScale = 0.03f;
        [Tooltip("Scale of the roll of that shake while aiming. A roll about the view axis leaves the sight on the centre, so it can stay.")]
        [SerializeField, Range(0f, 1.5f)] private float adsCameraShakeRollScale = 1f;

        [Header("LR2 Unified Scopes & Iron Sights")]
        [SerializeField] private SkinnedMeshRenderer primaryBodyRenderer;
        [SerializeField] private Mesh ironSightsMesh;
        [SerializeField] private Mesh scopedNoIronsMesh;
        [SerializeField] internal Material[] ironSightsMaterials;
        [SerializeField] internal Material[] scopedNoIronsMaterials;
        [SerializeField] private Transform ironAimPoint;
        [SerializeField] private Transform pointAimPoint;
        [SerializeField] private List<GameObject> ironSightOnlyObjects = new List<GameObject>();

        [Header("LR2 Gunplay")]
        [SerializeField] private WeaponDefinition definition;
        [SerializeField] private Transform muzzle;
        [SerializeField] private MuzzleFlash muzzleFlash;
        [SerializeField] private ShellEjector shellEjector;
        // user 12-20: "All bullets should be tracers": no longer read (every round draws one); kept so saved prefabs still load
#pragma warning disable 0414
        [Tooltip("Not used since 12-20: every round of everyone is a tracer.")]
        [SerializeField] private int botTracerEvery = 1;
#pragma warning restore 0414
        [Tooltip("B136 (user 11-22: a laser device on every gun without one): where the beam leaves the gun. Null = the muzzle.")]
        [SerializeField] private Transform laserEmitter;

        [Header("LR2 Weapon FX (B242)")]
        [Tooltip("B242: heat waves, a glowing barrel and a hanging charm that follow the gun's heat (see LR2GunFx). Off in "
                 + "legacy-lighting and scripted runs whatever this says.")]
        [SerializeField] private bool weaponFxV2 = true;
        [Tooltip("B242: consecutive shots of held fire after which the barrel may glow (see LR2GunFx.glowAfterShots). "
                 + "The old effect used 20 and still does when weaponFxV2 is off.")]
        [SerializeField, Range(10, 25)] private int heatUnlockShots = 16;

        public event Action Fired;
        public event Action AmmoChanged;
        public event Action ReloadStarted;
        public event Action ReloadFinished;
        public event Action DryFired;

        public WeaponDefinition Definition => definition;
        /// <summary>The gun's ADS time (s): how long ADS in or out takes from a normal hip or crouched pose.</summary>
        public float EffectiveAdsTime => definition != null ? Mathf.Max(0.05f, definition.adsTime) : 0.15f;
        /// <summary>
        /// Duration of the ADS move in progress (s), shared by Kinemation's ADS layer, the camera zoom, LR2's AimBlend and the
        /// aiming motion. It is the gun's ADS time unless the gun has a big swing to make (see AdsTransitionTimeFor).
        /// </summary>
        public float AdsTransitionTime { get; private set; } = 0.15f;
        /// <summary>How far the gun had to turn (deg) for the last ADS press; read by QA tests.</summary>
        public float LastAdsSwingDeg { get; private set; }
        public int AmmoInMagazine { get; private set; }
        public int ReserveAmmo { get; private set; }
        public int MagazineSize => definition != null ? definition.magazineSize : 30;
        public bool IsReloading { get; private set; }
        /// <summary>Kinemation reload animation (null = timer-only reload). Read by RetargetProxy's reload bridge.</summary>
        public FPSAnimationAsset ReloadClip => reloadClip;
        /// <summary>Baked t=0 helper-bone rest pose from reloadClip curves (avoids identity fallback in SampleAnimation).</summary>
        public LR2.Characters.ReloadMotionBridge.Rest ReloadRestPose => reloadRestPose;
        public bool IsEmpty => AmmoInMagazine <= 0;
        public FireMode FireMode => _fireMode;
        /// <summary>True when the gun has an automatic mode (its selector has more than one place to go).</summary>
        public bool CanFireAuto => definition != null ? definition.allowAuto : supportsAuto;
        /// <summary>B249: the moving parts of the gun, null when they are off.</summary>
        public LR2GunParts GunParts => _gunParts;
        /// <summary>B242: the heat effects and the charm, null when they are off.</summary>
        public LR2GunFx GunFx => _gunFx;
        public Transform Muzzle => muzzle != null ? muzzle : transform;
        /// <summary>hud22 check: where the flash is and whether it can show.</summary>
        public string DescribeMuzzleFlash()
        {
            var cam = Camera.main;
            if (muzzleFlash == null) return "no muzzle flash";
            return System.FormattableString.Invariant($"flash {muzzleFlash.name} active {muzzleFlash.gameObject.activeInHierarchy}, {(cam != null ? Vector3.Distance(cam.transform.position, muzzleFlash.transform.position) : -1f):0.00} m from the eye, muzzle {(muzzle != null ? muzzle.name + " active " + muzzle.gameObject.activeInHierarchy : "none")} {(cam != null ? Vector3.Distance(cam.transform.position, Muzzle.position) : -1f):0.00} m from the eye, layer {muzzleFlash.gameObject.layer} in view {(cam != null && (cam.cullingMask & (1 << muzzleFlash.gameObject.layer)) != 0)}");
        }
        /// <summary>B136: the laser device's emitter when one is fitted and showing, else the muzzle.</summary>
        public Transform LaserOrigin => laserEmitter != null && laserEmitter.gameObject.activeInHierarchy ? laserEmitter : Muzzle;
        public bool HasLaserDevice => laserEmitter != null;
        public float ReloadProgress => IsReloading ? Mathf.Clamp01((Time.time - _reloadStart) / Mathf.Max(0.01f, _reloadDuration)) : 0f;
        /// <summary>0..1 over the part of the clip this reload actually plays (tactical reloads end early), for HUD bars.</summary>
        public float ReloadDisplayProgress => IsReloading ? Mathf.Clamp01(ReloadProgress / Mathf.Max(0.05f, _reloadEndAt)) : 0f;
        /// <summary>B271: where the magazine comes out, goes in and the bolt runs, as fractions of <see cref="ReloadProgress"/> (the HUD numbers follow the hands). The bolt is past the end for a tactical reload.</summary>
        public float ReloadMagOutAt => _cueTimed && IsReloading ? _magOutTime : definition != null && definition.audio != null ? definition.audio.magOutAt : 0.12f;
        public float ReloadMagInAt => _cueTimed && IsReloading ? _magInTime : definition != null && definition.audio != null ? definition.audio.magInAt : 0.45f;
        public float ReloadBoltAt => _reloadEmpty && definition != null && definition.audio != null ? definition.audio.boltAt : 2f;
        /// <summary>B271: rounds left in the gun once the magazine is out (the one in the chamber), and in the magazine after this reload.</summary>
        public int RoundsInChamber => HasChamber && AmmoInMagazine > 0 ? 1 : 0;
        public int RoundsAfterReload => AmmoInMagazine + Mathf.Max(0, Mathf.Min(ReloadCapacity - AmmoInMagazine, ReserveAmmo));
        /// <summary>B271: how hard the last round kicked (the gun's punch times that round's strength, B265) and which way its spray leaned (-1 left to 1 right). Valid inside <see cref="Fired"/>.</summary>
        public float ShotPunch => definition != null ? definition.recoilKick.punch * _feel.strength : 0.3f;
        public float ShotLean => Mathf.Clamp(_sprayWeaveNow / 0.6f, -1f, 1f);
        public override bool IsBusy => IsReloading || Time.time < _equipReadyAt;
        public override string DisplayName => definition != null ? definition.displayName : base.DisplayName;
        /// <summary>B136: the definition says so, or a suppressor is the active barrel attachment.</summary>
        public bool IsSuppressed => (definition != null && definition.suppressed) || _suppressorFitted;
        /// <summary>The pistol (12-22): it has a start muzzle of its own; the muzzle chosen in the lobby is the primary gun's.</summary>
        public bool IsSidearm => definition != null && definition.weaponClass == WeaponClass.Pistol;
        /// <summary>Like <see cref="IsSuppressed"/>, but also right for a gun that is still in its holster: a gun gets its start
        /// muzzle only when it is drawn for the first time.</summary>
        public bool SuppressedWhenDrawn => _bareStartDone ? IsSuppressed : (definition != null && definition.suppressed) || (StartMuzzle ?? PackStartsSuppressed);
        public override bool HasEditableAttachments => kinemationAttachments &&
            (scopeGroups.Count > 0 || barrelAttachments.attachments.Count > 1 || gripAttachments.attachments.Count > 1 || muzzle != null);
        public override float GrenadeThrowDuration => FPSAnimationAsset.IsValid(grenadeClip) && grenadeClip.clip != null
            ? grenadeClip.clip.length * 0.62f / Mathf.Max(0.1f, grenadeThrowRate) : 0f;
        public override float GrenadeReleaseDelay(float releaseFraction) => FPSAnimationAsset.IsValid(grenadeClip) && grenadeClip.clip != null
            ? grenadeClip.clip.length * Mathf.Clamp(releaseFraction, 0.1f, 0.7f) / Mathf.Max(0.1f, grenadeThrowRate)
            : base.GrenadeReleaseDelay(releaseFraction);
        /// <summary>The sight the gun is aimed through (null = iron sights / default aim point).</summary>
        public ScopeAttachment ActiveScope => !_usingIronSights && scopeGroups.Count > 0 ? scopeGroups[_scopeIndex].GetActiveAttachment() : null;
        public bool UsesKinemationAttachments => kinemationAttachments;
        /// <summary>The sight Kinemation's ADS layer is aligning to the camera right now (iron sight or the fitted optic).</summary>
        public Transform ActiveAimPointTransform => _entity != null ? _entity.defaultAimPoint : null;
        /// <summary>The recoil animation's current kick, applied by Kinemation in the weapon bone's own space (identity at rest).</summary>
        public Quaternion RecoilKickRotation => _recoilAnimation != null ? _recoilAnimation.OutRot : Quaternion.identity;
        /// <summary>Where Kinemation's recoil has the gun right now, metres from its place (checks, B308).</summary>
        public Vector3 RecoilKickPlace => _recoilAnimation != null ? _recoilAnimation.OutLoc : Vector3.zero;
        /// <summary>B274: the recoil of Kinemation that is in the pose of this frame, in the weapon bone's own space.</summary>
        public Quaternion RecoilNow => _sightPivotLink != null && _sightPivotLink.recoil != null ? _sightPivotLink.recoilRot : Quaternion.identity;
        /// <summary>B421: the other half of <see cref="RecoilNow"/>: metres the kick has moved the gun, in the space the bone has without it.</summary>
        public Vector3 RecoilPlaceNow => _sightPivotLink != null && _sightPivotLink.recoil != null ? _sightPivotLink.recoilPos : Vector3.zero;
        /// <summary>B251: turns a world direction of the kicked gun back to where the gun points without the kick.</summary>
        public Quaternion KickUndo => _sightPivotLink != null ? Quaternion.Inverse(_sightPivotLink.kickTurnWorld) : Quaternion.identity;
        public bool HasUnifiedScopes => scopeGroups != null && scopeGroups.Count > 0 && scopeGroups[0].attachments != null && scopeGroups[0].attachments.Count >= 2 && (ironAimPoint != null || scopedNoIronsMesh != null);
        public int CurrentScopeChoice => _currentScopeChoice;
        public bool IsUsingIronSights => _usingIronSights;
        public bool IsPointAiming => _isPointAiming;
        public Mesh IronSightsMesh => ironSightsMesh;
        public Mesh ScopedNoIronsMesh => scopedNoIronsMesh;
        public Transform IronAimPoint => ironAimPoint;
        private bool _suppressorFitted;

        private LR2.Weapons.Special.LR2SpecialWeaponController _special;
        private float _emptyFor;
        /// <summary>B429: attached special-weapon state machine, or null on standard firearms.</summary>
        public LR2.Weapons.Special.LR2SpecialWeaponController Special => _special;
        public override bool SupportsAds => _special == null || _special.SupportsAds;
        public bool AllowsSprint => _special == null || _special.AllowsSprint;
        public float MoveSpeedMultiplier => definition != null && definition.moveSpeedMultiplier > 0.1f ? definition.moveSpeedMultiplier : 1f;

        /// <summary>B429: binds a runtime-built special weapon definition and controller to this donor firearm.</summary>
        public void SetSpecialDefinition(WeaponDefinition def, LR2.Weapons.Special.LR2SpecialWeaponController ctrl)
        {
            definition = def;
            _special = ctrl;
            _ammoInitialized = false;
            EnsureAmmo();
            _fireMode = (def != null && def.allowAuto) ? FireMode.Auto : FireMode.Semi;
        }

        public bool CanFire => Owner != null && !IsReloading && AmmoInMagazine > 0 && Time.time >= _equipReadyAt && Owner.CanShootNow && (_special == null || _special.CanFireSpecial);

        public float Rpm => definition != null ? definition.rpm : Mathf.Max(60f, fireRate);

        /// <summary>Current cone half-angle in degrees (drives bullet spread and the dynamic crosshair).</summary>
        public float CurrentSpread
        {
            get
            {
                if (definition == null || Owner == null) return 1f;
                var move = Owner.Movement;
                float hip = definition.hipSpread + _bloom;
                if (move != null)
                {
                    hip += definition.moveSpreadAdd * Mathf.Clamp01(move.Speed / 5f);
                    if (!move.IsGrounded) hip += definition.airSpreadAdd;
                    if (move.Stance == SoldierStance.Crouching) hip *= definition.crouchSpreadMultiplier;
                }
                float ads = definition.adsSpread + _bloom * 0.08f + (move != null ? definition.moveSpreadAdd * 0.025f * Mathf.Clamp01(move.Speed / 5f) : 0f);
                if (_isPointAiming) ads = Mathf.Max(ads, hip * 0.22f);
                return Mathf.Lerp(hip, ads, Owner.AimBlend);
            }
        }

        // Kinemation references
        private Animator _controllerAnimator;
        private UserInputController _userInput;
        private IPlayablesController _playables;
        private FPSCameraController _cameraController;
        private FPSAnimator _fpsAnimator;
        private FPSBoneController _boneController;
        private FPSAnimatorEntity _entity;
        private RecoilAnimation _recoilAnimation;
        private RecoilPattern _recoilPattern;
        private Animator _weaponAnimator;
        private int _scopeIndex;
        private int _configuredScopeChoice = -1;
        private int _currentScopeChoice = -1;
        private bool _usingIronSights;
        private bool _isPointAiming;
        private Transform _baseDefaultAimPoint;
        private bool _baseAimPointCached;
        private static readonly FieldInfo ScopeActiveIndexField = typeof(AttachmentGroup<ScopeAttachment>).GetField(
            "_activeIndex", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        // Gunplay state
        private FireMode _fireMode = FireMode.Auto;
        private bool _triggerHeld;
        private bool _shotThisPress;
        private int _burstRemaining;
        private float _nextShotTime;
        private float _lastShotTime = -10f;
        /// <summary>B60e: for the trigger finger. When this gun last showed a round (its own, a replayed or a networked one).</summary>
        public float TriggerShotAt { get; private set; } = -10f;
        public bool TriggerHeld => _triggerHeld;
        private float _bloom;
        private bool _recoilActive;
        private int _shotCounter;
        private float _equipReadyAt;
        private bool _ammoInitialized;
        private bool _dryFiredThisPress;
        private bool _indoors;
        private float _barrelHeat;
        private float _lastHeatShotTime = -10f;
        private int _consecutiveHeatShots;
        private bool _heatFxUnlocked;
        private ParticleSystem _barrelSmoke;
        private ParticleSystem.EmissionModule _barrelSmokeEmission;
        private Material _barrelSmokeMaterial;
        private Renderer _barrelGlowRenderer;
        private Material _barrelGlowMat;
        private bool _heatFxBuilt;
        private LR2GunFx _gunFx;
        private LR2GunParts _gunParts; // B249: bolt, magazine and selector in motion; null in scripted runs
        public float BarrelHeat => _barrelHeat;
        /// <summary>B242: shots fired by this gun so far (LR2GunFx counts the difference per frame).</summary>
        public int ShotCounter => _shotCounter;
        /// <summary>B242: true once held fire reached heatUnlockShots, until the barrel has cooled.</summary>
        public bool HeatFxUnlocked => _heatFxUnlocked;
        /// <summary>B242: rounds fired in a row without a pause (0 again after a pause of 0.18 s or 2.1 shot intervals).</summary>
        public int SustainedShots => _consecutiveHeatShots;
        /// <summary>B265: seconds between two rounds that still count as held fire.</summary>
        private float HeatPause => definition == null ? 0.21f
            : definition.heatPause > 0f ? definition.heatPause : Mathf.Max(0.18f, definition.SecondsBetweenShots * 2.1f);
        private static readonly FieldInfo CameraFovSpeedField = typeof(FPSCameraController).GetField(
            "fovSpeed", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo CameraFovEaseModeField = typeof(FPSCameraController).GetField(
            "fovEaseMode", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        // The camera zoom eases with 1 - (1 - t)^2 from wherever it is, every time the target changes, so it starts fast in
        // both directions. FPSCameraController evaluates it on the main thread, so one shared curve is safe here.
        private static readonly EaseMode AdsFovEaseMode = new EaseMode { easeFunc = EEaseFunc.Custom, curve = AdsEaseOutCurve() };

        /// <summary>
        /// 1 - (1 - t)^2: starts at full speed and slows into the end (11-27, "ADS time cannot be sluggish"). Kinemation's
        /// default sine curve starts slowly: the gun covered 15 % of the way in the first quarter of the ADS time, which
        /// felt like input lag; this curve covers 44 %. Returns a new curve on every call.
        /// </summary>
        public static AnimationCurve AdsEaseOutCurve() =>
            new AnimationCurve(new Keyframe(0f, 0f, 0f, 2f), new Keyframe(1f, 1f, 0f, 0f));

        private FPSAnimatorProfile _runtimeProfile;
        private AdsLayerSettings _runtimeAdsSettings;
        private AdditiveLayerSettings _runtimeAdditiveSettings;
        private KINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer.SwayLayerSettings _runtimeSwaySettings;
        private ViewLayerSettings _runtimeViewSettings;
        private ScriptableObject _runtimeCollisionSettings;
        private SightPivotLink _sightPivotLink;
        private SightPivotCacheSettings _sightPivotCacheSettings;
        private SightPivotApplySettings _sightPivotApplySettings;
        private LR2WallLink _wallLink;                // the gun at a wall (LR2GunAtWall), null with Kinemation's own layer
        private LR2WallSettings _wallSettings;
        private FPSCameraShake _adsCameraShakeRuntime;
        private bool _pivotFeel;
        private LR2RecoilKickMotion _kickMotion;
        // B265: what is special about this round, and the hands between the shots
        private LR2ShotVariety _variety;
        private ShotFeel _feel = ShotFeel.Plain;
        private LR2HandNoise _hands;
        private SoldierMovement _stepsFrom;
        private float _lastViewYaw, _lastViewPitch;
        private int _lastViewFrame = -10;
        private Transform _markQuad;                  // the window of the reflex sight the player looks through, and its place in the sight
        private Vector3 _markRest;
        private float _kickSwing = 1f;         // eased share of the kick's pitch and yaw the active sight allows
        private float _swingKeepNow = -1f;     // eased share of swing kept; below 0 = take the next target at once
        private int _adsEasedHoldFrame = -1;   // AdsEased reads 0 up to this frame (the shared aiming weight is the last gun's)

        /// <summary>B233: the sight pivot of this gun (null when it is switched off). The aim audit reads its diagnostics.</summary>
        public SightPivotLink SightPivot => _sightPivotLink;
        /// <summary>What a wall does to this gun right now (null with the old layer). For checks.</summary>
        public LR2WallLink AtWall => _wallLink;
        /// <summary>The trigger works or has just worked: the ready pose brings the gun back on the line.</summary>
        internal bool FiringNow => (_triggerHeld && AmmoInMagazine > 0) || Time.time - Mathf.Max(_shownShotAt, Mathf.Max(_lastShotAt, _lastShotTime)) < 0.15f;
        private float _shownShotAt = -10f;            // a shot that is only shown: another PC's soldier, a replay
        // The curve Kinemation's ADS layer applies to its linear aiming weight (see SetAdsCurve): which way it was built
        // and the point (weight, eased value) it starts from.
        private bool _adsCurveIn = true;
        private float _adsCurveFromW, _adsCurveFromE;
        private const float AdsCurveEpsilon = 0.001f;
        // 11-27: the fastest the gun may turn while coming up into the sight or dropping out of it, applied only while prone.
        // Out of a prone crawl the gun is carried 100-115 deg (with its roll) off the sight, and at the plain ADS time it whipped
        // in at up to 15 deg per frame. Standing, crouched and out of a sprint (30-65 deg) the gun keeps its ADS time.
        private const float MaxAdsSwingDegPerSecond = 600f;
        // Swing assumed when ADS is released while the arms follow a body animation (prone crawl carry).
        private const float CarryPoseSwingDegrees = 110f;
        private float _hipSwingDeg;
        // B173: frame after which Kinemation's ADS speed goes back to normal once SnapAdsToHip has zeroed its weight.
        private int _adsSnapRestoreFrame;
        private const float AdsSnapSpeed = 10000f;
        // Sight swap while aiming: the ADS layer slides the eye from the old sight to the new one over this time.
        private const float AimPointSwapSeconds = 0.2f;

        // Reload
        private float _reloadStart;
        private float _reloadDuration;
        private bool _reloadEmpty;
        private Transform _tacticalBolt;
        private Vector3 _tacticalBoltClosedPos;
        private float _reloadEndAt = 1f; // fraction of the full clip at which this reload completes (tactical < 1)
        private float ReloadRate => Mathf.Max(0.1f, reloadPlayRate * reloadSpeedMultiplier);
        /// <summary>True while a tactical reload (round chambered, no charging handle) is playing.</summary>
        public bool IsTacticalReload => IsReloading && !_reloadEmpty && _reloadEndAt < 1f;
        /// <summary>Rounds the gun holds after a reload from this state: magazine + 1 when a round stays chambered.</summary>
        private int ReloadCapacity => MagazineSize + RoundsInChamber;
        private bool HasChamber => chamberedRoundBonus && (definition == null || !definition.noChamber);
        private bool _magOutPlayed, _magInPlayed, _boltPlayed;

        public void Configure(WeaponDefinition def, Transform muzzlePoint, MuzzleFlash flash, ShellEjector ejector)
        {
            definition = def;
            muzzle = muzzlePoint;
            muzzleFlash = flash;
            shellEjector = ejector;
        }

        /// <summary>One of the six guns of the bigger roster (own model on a donor gun).</summary>
        public bool IsRosterGun { get; private set; }

        /// <summary>
        /// A roster gun built on this donor: its own definition, muzzle and iron sights. With <paramref name="keepOptics"/> the donor's
        /// sights to choose from stay on the new model's rail (their eye points come with them).
        /// </summary>
        internal void AdoptRosterModel(WeaponDefinition def, Transform muzzlePoint, Transform sight, GameObject irons, ShellEjector ejector, bool keepOptics)
        {
            IsRosterGun = true;
            definition = def;
            _ammoInitialized = false;
            EnsureAmmo();
            _fireMode = def.allowAuto ? FireMode.Auto : FireMode.Semi;
            if (muzzleFlash != null)
            {
                Quaternion turn = muzzle != null ? Quaternion.Inverse(muzzle.rotation) * muzzleFlash.transform.rotation : muzzleFlash.transform.localRotation;
                muzzleFlash.transform.SetParent(muzzlePoint, false);
                muzzleFlash.transform.localPosition = Vector3.zero;
                muzzleFlash.transform.localRotation = turn;
            }
            muzzle = muzzlePoint;
            _muzzleBaseCached = false;
            shellEjector = ejector;
            ironAimPoint = sight;
            ironSightOnlyObjects = new List<GameObject>();
            if (irons != null) ironSightOnlyObjects.Add(irons);
            ironSightsMesh = scopedNoIronsMesh = null;
            ironSightsMaterials = scopedNoIronsMaterials = null;
            primaryBodyRenderer = null;
            barrelAttachments = new AttachmentGroup<BaseAttachment>();
            gripAttachments = new AttachmentGroup<BaseAttachment>();
            if (!keepOptics) scopeGroups = new List<AttachmentGroup<ScopeAttachment>>();
        }

        /// <summary>When this gun last went off here, fired by its holder or shown from elsewhere (for moving parts).</summary>
        internal float ShotSeenAt => Mathf.Max(_shownShotAt, TriggerShotAt);

        /// <summary>A roster gun's own reload pace (the donor's clips run this much faster or slower).</summary>
        internal void SetReloadPace(float pace) => reloadSpeedMultiplier = Mathf.Clamp(pace, 0.4f, 3f);
        internal float ReloadPace => reloadSpeedMultiplier;

        /// <summary>B429: a special weapon built on this donor: its own muzzle and sight, no sights to change to.</summary>
        internal void AdoptSpecialModel(Transform muzzlePoint, Transform sight, bool keepFlash, ShellEjector ejector)
        {
            if (muzzleFlash != null)
            {
                if (keepFlash)
                {
                    // turned to the new muzzle as it was to the donor's
                    Quaternion turn = muzzle != null ? Quaternion.Inverse(muzzle.rotation) * muzzleFlash.transform.rotation : muzzleFlash.transform.localRotation;
                    muzzleFlash.transform.SetParent(muzzlePoint, false);
                    muzzleFlash.transform.localPosition = Vector3.zero;
                    muzzleFlash.transform.localRotation = turn;
                }
                else muzzleFlash = null;
            }
            muzzle = muzzlePoint;
            shellEjector = ejector;
            ironAimPoint = sight;
            scopeGroups = new List<AttachmentGroup<ScopeAttachment>>();
            ironSightsMaterials = null;
            scopedNoIronsMaterials = null;
        }

        private void Awake()
        {
            LR2GunNumbers.Read(definition, definition != null ? definition.name : null);
            EnsureAmmo();
            FlattenRails();
            RaiseRedDot();
            // B125: a held gun must not be a physics or ray obstacle. The Mk18 import carried four MeshColliders (scope Reticle
            // and Plane) on the Default layer, which is in EnvironmentMask: the owner's and nearby bots' Kinemation wall-tuck
            // rays, sight lines and bullets all hit guns. Dropped guns get their own BoxCollider when they fall.
            foreach (var col in GetComponentsInChildren<Collider>(true))
                if (col != null && !col.isTrigger) Destroy(col);
            // B136: picture-in-picture scope cameras (ACOG, 1P29, long-range scope) start off; see UpdateScopeCameras
            var views = new List<LR2ScopeView>();
            foreach (var cam in GetComponentsInChildren<Camera>(true))
                if (cam != null && cam.targetTexture != null) { cam.enabled = false; views.Add(new LR2ScopeView(cam)); }
            _scopeViews = views.ToArray();
            // B242: the heat effects and the charm; null when the switch is off (legacy lighting, scripted runs)
            if (weaponFxV2 && LR2WeaponFxSettings.Enabled)
                _gunFx = LR2GunFx.Attach(this, Muzzle, shellEjector != null ? shellEjector.transform : null);
        }

        /// <summary>
        /// User 12-18 06:35: "the rds is unusable almost on svd and mk, because the finger is shown". On those two the thumb of the
        /// hand on the handguard stood in the lower half of the red dot's window (pictures hud31s_svd, hud31s_mk18; the AK-12,
        /// AK-74N and FAL were clear). The sight goes up on a riser, 16 mm on the SVD and 12 mm on the MK18; its eye point is a
        /// child of the sight and goes up with it. The riser is the machined block in the prefab (LR2RailRebuild, switched off
        /// there), or the same made here for a prefab without one. Done once per gun (a copy of a raised gun is not raised
        /// again); <c>-lr2NoRiser</c> leaves the sight where the builder put it.
        /// </summary>
        private void RaiseRedDot()
        {
            if (definition == null || LR2RunFlags.HasFlag("-lr2NoRiser")) return;
            if (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2Riser")) return;   // benches keep the old sight height; picture runs use -lr2Riser
            float riser = LR2RailGeo.RiserHeight(definition.displayName);
            if (riser <= 0f) return;
            bool flat = LR2RunFlags.HasFlag("-lr2NoRailMesh");
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t == null || t.name != "LR2_Scope_RedDot") continue;
                Transform block = t.Find("LR2_RedDotRiser");
                if (block != null && block.gameObject.activeSelf) return;
                Vector3 baseLocal = transform.InverseTransformPoint(t.position);
                t.position = transform.TransformPoint(baseLocal + Vector3.up * riser);
                // the rail under the sight is its child in the prefab and stays on the cover
                Transform rail = t.Find("LR2_ScopeRailBridge");
                if (rail != null && !flat) rail.position -= transform.TransformVector(Vector3.up * riser);
                if (block == null)
                {
                    Material body = null;
                    foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        string n = r.gameObject.name;
                        if (n.Contains("Glass") || n.Contains("Lens") || n.Contains("Reticle") || n.Contains("Mirror") || n.Contains("Window") || n == "LR2_ScopeRailBridge") continue;
                        body = r.sharedMaterial;
                        break;
                    }
                    var made = new GameObject("LR2_RedDotRiser", typeof(MeshFilter), typeof(MeshRenderer));
                    block = made.transform;
                    made.layer = t.gameObject.layer;
                    block.SetParent(t, false);
                    float top = baseLocal.y + LR2RailGeo.RedDotSink;   // the gun's rail under the sight
                    block.SetPositionAndRotation(transform.TransformPoint(new Vector3(baseLocal.x, top, baseLocal.z)), transform.rotation);
                    Vector3 ls = t.lossyScale;
                    block.localScale = new Vector3(1f / Mathf.Max(1e-5f, ls.x), 1f / Mathf.Max(1e-5f, ls.y), 1f / Mathf.Max(1e-5f, ls.z));
                    var mr = made.GetComponent<MeshRenderer>();
                    if (body != null) mr.sharedMaterial = body;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    made.GetComponent<MeshFilter>().sharedMesh = RiserMesh(riser, flat);
                }
                else if (flat)
                {
                    block.GetComponent<MeshFilter>().sharedMesh = RiserMesh(riser, true);
                }
                block.gameObject.SetActive(true);
                return;
            }
        }

        // built once for all guns of a kind, so that taking one up costs nothing
        private static readonly Dictionary<int, Mesh> s_riserMeshes = new Dictionary<int, Mesh>();
        private static readonly Dictionary<Mesh, Mesh> s_flatRails = new Dictionary<Mesh, Mesh>();

        private static Mesh RiserMesh(float height, bool flat)
        {
            int key = Mathf.RoundToInt(height * 1000f) * (flat ? -1 : 1);
            if (s_riserMeshes.TryGetValue(key, out var mesh) && mesh != null) return mesh;
            var shape = flat ? LR2RailGeo.BuildBox(new Vector3(-0.012f, -0.002f, -0.025f), new Vector3(0.012f, height, 0.025f)) : LR2RailGeo.BuildRiser(height);
            return s_riserMeshes[key] = LR2RailGeo.ToMesh(shape, "LR2_RedDotRiser");
        }

        /// <summary>-lr2NoRailMesh: the sight rails are plain blocks again, to compare (the cover stays levelled under them).</summary>
        private void FlattenRails()
        {
            if (!LR2RunFlags.HasFlag("-lr2NoRailMesh")) return;
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.name != "LR2_ScopeRailBridge" || mf.sharedMesh == null) continue;
                Mesh rail = mf.sharedMesh;
                if (!s_flatRails.TryGetValue(rail, out var box) || box == null)
                {
                    Bounds b = rail.bounds;
                    s_flatRails[rail] = box = LR2RailGeo.ToMesh(LR2RailGeo.BuildBox(new Vector3(-0.0105f, -LR2RailGeo.Height, b.min.z), new Vector3(0.0105f, 0f, b.max.z)), "LR2_FlatRail");
                }
                mf.sharedMesh = box;
                // one piece now: a second material (the numbers' paint) would be drawn over the whole box
                if (mf.TryGetComponent<MeshRenderer>(out var mr) && mr.sharedMaterials.Length > 1) mr.sharedMaterials = new[] { mr.sharedMaterials[0] };
            }
        }

        private LR2ScopeView[] _scopeViews = Array.Empty<LR2ScopeView>();
        private ScopeAttachment _cachedScopeRef;
        private Renderer _cachedOpticWindow;
        private Camera _cachedScopeCam;
        private bool _opticRefCached;
        private bool _hasOpticSubmeshLocal;
        private Vector3 _cachedOpticSubmeshLocal;

        /// <summary>Caches the active optic's reticle window (or exact reticle submesh center) and PiP camera so bullets hit dead-on the visible dot.</summary>
        private void RefreshActiveOpticRefs()
        {
            var scope = ActiveScope;
            _cachedScopeRef = scope;
            _cachedOpticWindow = null;
            _cachedScopeCam = null;
            _hasOpticSubmeshLocal = false;
            _cachedOpticSubmeshLocal = Vector3.zero;
            _opticRefCached = true;
            if (scope == null) return;

            foreach (var cam in scope.GetComponentsInChildren<Camera>(true))
                if (cam != null && cam.targetTexture != null) { _cachedScopeCam = cam; break; }

            var renderers = scope.GetComponentsInChildren<Renderer>(true);
            if (_cachedScopeCam != null)
            {
                foreach (var r in renderers)
                {
                    if (r == null) continue;
                    if (r.name == "Reticle") { _cachedOpticWindow = r; break; }
                    var mats = r.sharedMaterials;
                    if (mats == null) continue;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] != null && mats[i].shader != null && mats[i].shader.name.IndexOf("PipScope", StringComparison.OrdinalIgnoreCase) >= 0)
                        { _cachedOpticWindow = r; break; }
                    if (_cachedOpticWindow != null) break;
                }
                return;
            }

            // Pass 1: prefer dedicated single-material reticle quads (e.g. HoloSight/RedDot child "Plane")
            // over multi-material parent housings that may list a sight material slot earlier in hierarchy order.
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                if (mats == null || mats.Length > 1) continue;
                if (r.name == "Plane") { _cachedOpticWindow = r; break; }
                if (mats.Length == 1 && mats[0] != null)
                {
                    string mn = mats[0].name.ToLowerInvariant();
                    if (mn.Contains("sight") || mn.Contains("holo") || mn.Contains("reddot") || mn.Contains("reticle"))
                    { _cachedOpticWindow = r; break; }
                }
            }
            if (_cachedOpticWindow != null) return;

            // Pass 2: multi-material housing submesh bounds center fallback
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                if (mats == null) continue;
                int retSubIdx = -1;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string mn = mats[i].name.ToLowerInvariant();
                    if (mn.Contains("sight") || mn.Contains("holo") || mn.Contains("reddot") || mn.Contains("reticle"))
                    { retSubIdx = i; break; }
                }
                if (retSubIdx >= 0 && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null && retSubIdx < mf.sharedMesh.subMeshCount)
                {
                    _cachedOpticWindow = r;
                    _hasOpticSubmeshLocal = true;
                    _cachedOpticSubmeshLocal = mf.sharedMesh.GetSubMesh(retSubIdx).bounds.center;
                    break;
                }
            }
        }

        /// <summary>
        /// Returns the exact optical sight ray passing through the active optic dot/chevron (PiP camera center for magnified optics,
        /// eye->reticle-submesh center for HoloSight/RedDot). Returns false for iron sights and canted point-aim.
        /// </summary>
        public bool TryGetActiveSightRay(Camera viewCam, out Vector3 sightOrigin, out Vector3 sightDir)
        {
            sightOrigin = default;
            sightDir = default;
            if (viewCam == null || _isPointAiming) return false;
            var scope = ActiveScope;
            if (scope == null) return false;
            if (!_opticRefCached || _cachedScopeRef != scope) RefreshActiveOpticRefs();

            if (_cachedScopeCam != null && LooksThrough(_cachedScopeCam, scope))
            {
                sightOrigin = _cachedScopeCam.transform.position;
                sightDir = _cachedScopeCam.transform.forward;
                return true;
            }
            if (_cachedOpticWindow != null)
            {
                Vector3 origin = viewCam.transform.position;
                Vector3 dotWorld = _hasOpticSubmeshLocal
                    ? _cachedOpticWindow.transform.TransformPoint(_cachedOpticSubmeshLocal)
                    : _cachedOpticWindow.bounds.center;
                Vector3 toDot = dotWorld - origin;
                if (toDot.sqrMagnitude > 0.0004f)
                {
                    Vector3 dir = toDot.normalized;
                    float ang = Vector3.Angle(viewCam.transform.forward, dir);
                    if (ang > 4.5f) dir = Vector3.Slerp(viewCam.transform.forward, dir, 4.5f / ang);
                    sightOrigin = origin;
                    sightDir = dir;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// B274: the line of the active sight as it stands in the pose that was drawn: the mark of a reflex sight, the tip of the
        /// iron front sight or the cross of a scope is seen along it, and the next round goes there. False at the hip sights.
        /// </summary>
        public bool TryGetDrawnSightLine(out Vector3 origin, out Vector3 direction, out bool lens)
        {
            origin = direction = default;
            lens = false;
            if (_isPointAiming) return false;
            var scope = ActiveScope;
            if (scope != null)
            {
                if (!_opticRefCached || _cachedScopeRef != scope) RefreshActiveOpticRefs();
                if (_cachedScopeCam != null && LooksThrough(_cachedScopeCam, scope))
                {
                    origin = _cachedScopeCam.transform.position;
                    direction = _cachedScopeCam.transform.forward;
                    lens = true;
                    return true;
                }
            }
            var ap = ActiveAimPointTransform;
            if (ap == null) return false;
            origin = ap.position;
            direction = ap.forward;
            return true;
        }

        /// <summary>
        /// B136: a scope camera renders only for the local player and only for the sight being looked through (a dozen bots each
        /// rendering an HDRP camera per scope would cost more than the whole map). B258: it also rests while the gun is at the hip,
        /// see <see cref="LR2ScopeView"/>.
        /// </summary>
        private void UpdateScopeCameras()
        {
            if (_scopeViews.Length == 0) return;
            var scope = ActiveScope;
            bool aiming = Owner != null && Owner.IsAiming;
            float raised = AdsEased;
            foreach (var view in _scopeViews) view.Tick(LooksThrough(view.Camera, scope), aiming, raised);
        }

        /// <summary>The camera belongs to the sight of the gun the player holds (whether or not the player aims at the moment).</summary>
        private bool LooksThrough(Camera cam, ScopeAttachment scope) =>
            cam != null && scope != null && !_isPointAiming && Owner != null && Owner.IsViewedFirstPerson && !Owner.IsDead &&
            cam.gameObject.activeInHierarchy && cam.transform.IsChildOf(scope.transform);

        private void EnsureAmmo()
        {
            if (_ammoInitialized) return;
            _ammoInitialized = true;
            AmmoInMagazine = MagazineSize;
            ReserveAmmo = definition != null ? definition.startingReserve : 90;
            _fireMode = (definition != null ? definition.allowAuto : supportsAuto) ? FireMode.Auto : FireMode.Semi;
        }

        private Animator ResolveWeaponAnimator()
        {
            var all = GetComponentsInChildren<Animator>(true);
            Animator chosen = null;
            foreach (var cand in all)
            {
                if (cand == null) continue;
                if (cand.transform.Find("AK12Rig") != null || cand.transform.Find("FAL") != null ||
                    cand.transform.Find("Mk18") != null || cand.transform.Find("Mk23Mod0Rig") != null ||
                    cand.transform.Find("Dragunov_SVD") != null)
                {
                    chosen = cand;
                    break;
                }
            }
            if (chosen == null && all.Length > 0) chosen = all[all.Length - 1];
            foreach (var extra in all)
            {
                if (chosen != null && extra != null && extra != chosen && extra.gameObject == gameObject)
                    extra.enabled = false;
            }
            if (chosen != null)
            {
                chosen.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                LR2.Core.LR2HitchLog.Mark("weapon animator bound (equip)");
                chosen.Rebind();
                chosen.Play("Empty", 0, 0f);
                chosen.Update(0f);
            }
            return chosen;
        }

        // ------------------------------------------------------------------ equip / FOV
        /// <summary>The finish has been put on this gun.</summary>
        internal bool Dressed { get; private set; }
        private bool _dressStale;      // an attachment changed since the last dressing

        /// <summary>Round shapes and worn finish before the first time in the hands: made then, they stopped that frame for up to 90 ms.</summary>
        internal void DressAhead()
        {
            Dressed = true;
            LR2GunShape.Apply(transform);
            LR2GunFinish.Apply(transform);
        }

        public override void OnEquip(SoldierController owner)
        {
            if (owner == null) return;
            base.OnEquip(owner);
            EnsureAmmo();

            _fpsAnimator = owner.FPSAnimator;
            _boneController = owner.GetComponent<FPSBoneController>();
            _entity = GetComponent<FPSAnimatorEntity>();
            if (_entity != null && !_baseAimPointCached)
            {
                _baseDefaultAimPoint = _entity.defaultAimPoint;
                _baseAimPointCached = true;
            }
            _weaponAnimator = ResolveWeaponAnimator();
            if (_pendingEmptyAt > 0f) ResetWeaponAnimatorToRest("weapon animator bound (put away in a reload)");
            _play?.Snap();
            _gunParts = LR2GunParts.Attach(this); // the Animator stands in the base pose here
            _controllerAnimator = owner.Animator;
            _userInput = owner.UserInput;
            _adsEasedHoldFrame = Time.frameCount; // the new ADS layer writes the aiming weight on its first update
            _swingKeepNow = -1f;
            _playables = owner.Playables;
            _cameraController = owner.CameraController;
            _recoilAnimation = owner.RecoilAnimation;
            _recoilPattern = owner.RecoilPattern;

            SwapController(owner, _playables);

            _isPointAiming = false;
            EnsurePointAimTransform();
            InitializeAttachments();
            EnsureRuntimeAdsProfile();
            if (_fpsAnimator != null)
            {
                LR2.Core.LR2HitchLog.Mark("animation layers linked");
                _fpsAnimator.LinkAnimatorProfile(gameObject);
                barrelAttachments.Initialize(_fpsAnimator);
                gripAttachments.Initialize(_fpsAnimator);
                // B291: once for each gun; the player's later choice on the attachment key stays
                if (!_bareStartDone) { _bareStartDone = true; ApplyStartMuzzle(); }
                LR2SightMirror.Attach(transform);   // B297: the windows of see-through sights mirror the place
                // a gun that is dressed is not walked through again at every swap; a changed attachment asks for it
                if (!Dressed || _dressStale || !LR2.Core.LR2Tweaks.On("DressOnce"))
                {
                    LR2GunShape.Apply(transform);       // round screws and a round scope body (for the eye)
                    LR2GunFinish.Apply(transform);      // grain, worn edges, the holo back, round sight marks (for the eye)
                    LR2.Core.LR2Tweaks.Log("DressOnce", "dressed " + name);
                }
                Dressed = true;
                _dressStale = false;
                LR2RtNear.Carried(transform, Owner != null && Owner.IsLocalPlayer);
            }

            if (_recoilAnimation != null) _recoilAnimation.Init(RecoilDataFor(Owner), Rpm, _fireMode);
            if (_recoilPattern != null) _recoilPattern.Init(RuntimePattern());
            // B125: the owner's own copy of the motion (its curves are evaluated on animation worker threads)
            if (_fpsAnimator != null) _fpsAnimator.LinkAnimatorLayer(Owner != null ? Owner.VaryMotion(Owner.OwnMotion(equipMotion, true)) : equipMotion);

            _equipReadyAt = Time.time + (definition != null ? definition.equipTime : 0.5f);
            _weight?.Raise();
            _triggerHeld = false;
            OnAimReleased();
            // B429: the heavy gun slows the walk while it is in the hands
            if (owner.Movement != null) owner.Movement.SpeedMultiplier = MoveSpeedMultiplier;
            if (_special != null) _special.OnEquipReset();
            if (definition != null && definition.audio != null)
            {
                PlayHandling(definition.audio.equip);
                LR2ClipClick.Prepare(definition.audio.magOut);
                LR2ClipClick.Prepare(definition.audio.magIn);
                LR2ClipClick.Prepare(definition.audio.boltCharge);
            }
            if (LR2.FX.LR2MagDrop.Enabled) (_magDrop ??= new LR2.FX.LR2MagDrop(transform)).Prepare(FindActiveWeaponPart(transform, "Mag"));
        }

        public override void OnUnEquip()
        {
            CancelActions();
            if (Owner != null && Owner.Movement != null) Owner.Movement.SpeedMultiplier = 1f;
            if (_special != null) _special.OnUnequipReset();
            if (Owner == null || !Owner.IsQuickMelee) ClearBarrelHeat();    // F: the gun is back in half a second, still hot
            FollowSteps(null);
            HoldMark(Vector2.zero);
            if (_fpsAnimator != null) _fpsAnimator.LinkAnimatorLayer(Owner != null ? Owner.LowerMotion(unEquipMotion) : unEquipMotion);
        }

        public void SetConfiguredScopeChoice(int choice)
        {
            _configuredScopeChoice = Mathf.Clamp(choice, 0, LR2.Game.LR2Session.ScopeNames.Length - 1);
            if (_entity != null) ApplyScopeChoice(_configuredScopeChoice);
        }

        public void ApplyScopeChoice(int choice)
        {
            if (scopeGroups == null || (scopeGroups.Count == 0 && ironAimPoint == null)) return;
            choice = Mathf.Clamp(choice, 0, LR2.Game.LR2Session.ScopeNames.Length - 1);
            _configuredScopeChoice = _currentScopeChoice = choice;
            bool iron = choice == 0;
            _usingIronSights = iron;

            if (primaryBodyRenderer != null)
            {
                Mesh targetMesh = iron ? ironSightsMesh : scopedNoIronsMesh;
                if (targetMesh != null && primaryBodyRenderer.sharedMesh != targetMesh)
                    primaryBodyRenderer.sharedMesh = targetMesh;
                Material[] targetMats = iron ? ironSightsMaterials : scopedNoIronsMaterials;
                if (targetMats != null && targetMats.Length > 0 && targetMesh != null && targetMats.Length == targetMesh.subMeshCount)
                    primaryBodyRenderer.sharedMaterials = targetMats;
            }
            if (ironSightOnlyObjects != null)
            {
                for (int i = 0; i < ironSightOnlyObjects.Count; i++)
                    if (ironSightOnlyObjects[i] != null) ironSightOnlyObjects[i].SetActive(iron);
            }

            Transform chosenAim = iron ? (ironAimPoint != null ? ironAimPoint : _baseDefaultAimPoint) : _baseDefaultAimPoint;
            ScopeAttachment activeScope = null;

            if (scopeGroups.Count > 0)
            {
                _scopeIndex = 0;
                int optIdx = Mathf.Max(0, choice - 1);
                var primaryGroup = scopeGroups[0];
                int groupOpt = primaryGroup.attachments != null && primaryGroup.attachments.Count > 0
                    ? Mathf.Clamp(optIdx, 0, primaryGroup.attachments.Count - 1)
                    : 0;
                if (ScopeActiveIndexField != null) ScopeActiveIndexField.SetValue(primaryGroup, groupOpt);

                for (int g = 0; g < scopeGroups.Count; g++)
                {
                    var grp = scopeGroups[g];
                    if (grp?.attachments == null) continue;
                    for (int a = 0; a < grp.attachments.Count; a++)
                    {
                        var att = grp.attachments[a];
                        if (att == null) continue;
                        bool enable = !iron && g == 0 && a == groupOpt;
                        att.gameObject.SetActive(enable);
                        if (enable) activeScope = att;
                    }
                }
            }

            if (!iron && activeScope != null)
            {
                if (activeScope.transform.parent != null && !activeScope.transform.parent.gameObject.activeSelf)
                    activeScope.transform.parent.gameObject.SetActive(true);
                if (activeScope.aimPoint != null) chosenAim = activeScope.aimPoint;
                if (_fpsAnimator != null && activeScope.attachmentLayerSettings != null)
                    foreach (var s in activeScope.attachmentLayerSettings)
                        if (s != null) _fpsAnimator.LinkAnimatorLayer(s);
            }

            if (_entity != null && chosenAim != null)
                _entity.defaultAimPoint = chosenAim;
            // UpdateEntity jumps Kinemation's ADS layer to the new sight in one frame: a 5.8 cm camera snap when the sight
            // changed while aiming (11-27). While aiming the layer slides there itself (aimPointSpeed); at the hip the jump
            // cannot be seen and sets the new sight at once.
            bool aiming = Owner != null && (Owner.IsAiming || Owner.AimBlend > 0.01f);
            if (_boneController != null && _entity != null && !aiming)
                _boneController.UpdateEntity(_entity);

            UpdateScopeCameras();
            RefreshActiveOpticRefs();
            UpdateFieldOfView(Owner != null && Owner.IsAiming);
        }

        private void InitializeAttachments()
        {
            if (kinemationAttachments)
            {
                if (_configuredScopeChoice >= 0 && (scopeGroups.Count > 0 || ironAimPoint != null))
                {
                    ShowOnlyActive(barrelAttachments);
                    ShowOnlyActive(gripAttachments);
                    ApplyScopeChoice(_configuredScopeChoice);
                    RefreshSuppressor();
                    return;
                }
                // Default behaviour when no explicit scope override was configured: sync iron-sight mesh & active scope.
                ShowOnlyActive(barrelAttachments);
                ShowOnlyActive(gripAttachments);
                foreach (var group in scopeGroups) ShowOnlyActive(group);
                if (_fpsAnimator != null)
                    foreach (var group in scopeGroups) group.Initialize(_fpsAnimator);
                _scopeIndex = 0;
                if (_entity != null && _baseAimPointCached) _entity.defaultAimPoint = _baseDefaultAimPoint;
                UpdateAimPoint();
                SyncIronSightMeshState();
                RefreshSuppressor();
                return;
            }

            DisableAttachments();

            // B49/B55: Strip any Generic-rig AttachHandLayerSettings from Kinemation attachments (e.g. Mk18 GripEmpty/GripMount)
            // so Humanoid left-hand IK stays locked to the handguard instead of snapping to the waist.
            foreach (var att in GetComponentsInChildren<BaseAttachment>(true))
            {
                if (att != null && att.attachmentLayerSettings != null && att.attachmentLayerSettings.Count > 0)
                    att.attachmentLayerSettings.Clear();
            }

            if (_fpsAnimator != null)
                foreach (var group in scopeGroups) group.Initialize(_fpsAnimator);
            _scopeIndex = 0;
            if (scopeGroups.Count == 0) return;
            UpdateAimPoint();
            SyncIronSightMeshState();
        }

        private void SyncIronSightMeshState()
        {
            var sc = ActiveScope;
            bool iron = sc == null;
            _usingIronSights = iron && ironAimPoint != null;
            if (primaryBodyRenderer != null)
            {
                Mesh target = iron ? ironSightsMesh : scopedNoIronsMesh;
                if (target != null && primaryBodyRenderer.sharedMesh != target)
                    primaryBodyRenderer.sharedMesh = target;
                Material[] targetMats = iron ? ironSightsMaterials : scopedNoIronsMaterials;
                if (targetMats != null && targetMats.Length > 0 && target != null && targetMats.Length == target.subMeshCount)
                    primaryBodyRenderer.sharedMaterials = targetMats;
            }
            if (ironSightOnlyObjects != null)
                for (int i = 0; i < ironSightOnlyObjects.Count; i++)
                    if (ironSightOnlyObjects[i] != null) ironSightOnlyObjects[i].SetActive(iron);
            if (_usingIronSights && _entity != null && ironAimPoint != null)
                _entity.defaultAimPoint = ironAimPoint;
        }

        /// <summary>
        /// Disables every scope, grip and barrel attachment on this firearm.
        /// LR2 currently treats the equipped weapon as a clean weapon rig unless a live attachment system enables a part.
        /// </summary>
        public void DisableAttachments()
        {
            foreach (var att in GetComponentsInChildren<BaseAttachment>(true))
            {
                if (att == null) continue;
                if (att.attachmentLayerSettings != null)
                    att.attachmentLayerSettings.Clear();
                att.gameObject.SetActive(false);
            }
            _scopeIndex = 0;
            if (_entity != null && _baseAimPointCached)
                _entity.defaultAimPoint = _baseDefaultAimPoint;
        }

        private void EnsurePointAimTransform()
        {
            if (pointAimPoint != null || (definition != null && definition.weaponClass == WeaponClass.Pistol)) return;
            var existing = transform.Find("LR2_PointAim");
            if (existing == null)
            {
                existing = new GameObject("LR2_PointAim").transform;
                existing.SetParent(transform, false);
                existing.localPosition = new Vector3(0.052f, 0.048f, -0.228f);
                existing.localRotation = Quaternion.Euler(0f, 0f, 45f);
            }
            pointAimPoint = existing;
        }

        private void UpdateAimPoint()
        {
            if (_entity == null) return;
            if (_isPointAiming && pointAimPoint != null)
            {
                _entity.defaultAimPoint = pointAimPoint;
                return;
            }
            if (_usingIronSights && ironAimPoint != null)
            {
                _entity.defaultAimPoint = ironAimPoint;
                return;
            }
            if (scopeGroups.Count == 0) return;
            var scope = scopeGroups[_scopeIndex].GetActiveAttachment();
            if (scope != null && scope.aimPoint != null) _entity.defaultAimPoint = scope.aimPoint;
        }

        private static void ShowOnlyActive<T>(AttachmentGroup<T> group) where T : BaseAttachment
        {
            if (group == null || group.attachments == null) return;
            var active = group.GetActiveAttachment();
            foreach (var att in group.attachments)
                if (att != null) att.gameObject.SetActive(att == active);
        }

        // B136: muzzle point follows a fitted suppressor (tracers and the flash start at its tip)
        private Vector3 _muzzleBaseLocal;
        private bool _muzzleBaseCached;

        /// <summary>World position of the muzzle without a suppressor (<see cref="Muzzle"/> moves to the tip of a fitted one).</summary>
        public Vector3 BareMuzzlePosition => _muzzleBaseCached && muzzle != null && muzzle.parent != null
            ? muzzle.parent.TransformPoint(_muzzleBaseLocal)
            : Muzzle.position;

        /// <summary>B242: radius of the fitted suppressor in metres, 0 when none is fitted. The heat glow wraps it.</summary>
        public float SuppressorRadius { get; private set; }
        /// <summary>B242: how far the fitted suppressor reaches past the bare muzzle, metres, 0 when none is fitted.</summary>
        public float SuppressorLength { get; private set; }
        /// <summary>B242: how far the fitted suppressor reaches back over the barrel from the bare muzzle, metres (0 or more).
        /// Its whole length is <see cref="SuppressorLength"/> plus this.</summary>
        public float SuppressorBack { get; private set; }
        /// <summary>B242: the renderers of the fitted suppressor (empty when none is fitted). In held fire they glow themselves.</summary>
        public Renderer[] SuppressorRenderers { get; private set; } = System.Array.Empty<Renderer>();

        // ------------------------------------------------------------------ B298: the suppressor as an add-on of every gun
        private GameObject _ownSuppressor;                  // built for a gun whose pack has none (LR2SuppressorPart)
        private LR2SuppressorPart.Size _ownSuppressorSize;

        // Kinemation's own names: AKHexagonSuppressor, Supperssor_Mk18 (sic), Pistol_Silencer; the Empty* entries are the "nothing fitted" slot
        private static bool IsSuppressorName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            return !n.StartsWith("empty") && (n.Contains("suppress") || n.Contains("supperss") || n.Contains("silenc"));
        }

        /// <summary>True when one of the barrel choices of the pack is a suppressor (AK-12, Mk18, Mk23).</summary>
        public bool HasPackSuppressor
        {
            get
            {
                if (barrelAttachments == null) return false;
                foreach (var a in barrelAttachments.attachments) if (a != null && IsSuppressorName(a.name)) return true;
                return false;
            }
        }

        /// <summary>True while a suppressor is on the muzzle (the pack's or the built one).</summary>
        public bool SuppressorFitted => _suppressorFitted;

        /// <summary>
        /// B298: fits the suppressor or takes it off. A gun with a suppressor in its pack steps through its barrel choices; the
        /// others get the built one. The shot sound, the flash, the tracer's start, the bullet's speed and how far bots hear the
        /// shot all follow <see cref="IsSuppressed"/>. False when the gun could not do it.
        /// </summary>
        public bool SetSuppressor(bool on)
        {
            if (muzzle == null) return false;
            if (on && definition != null && definition.noSuppressor) return false;
            if (kinemationAttachments && _fpsAnimator != null && HasPackSuppressor)
            {
                int n = barrelAttachments.attachments.Count;
                for (int i = 0; i < n && _suppressorFitted != on; i++) { barrelAttachments.CycleAttachments(_fpsAnimator); RefreshSuppressor(); }
                return _suppressorFitted == on;
            }
            if (on && _ownSuppressor == null)
            {
                if (!_muzzleBaseCached) { _muzzleBaseLocal = muzzle.localPosition; _muzzleBaseCached = true; }
                _ownSuppressorSize = LR2SuppressorPart.For(definition);
                Renderer like = null;
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                    if (r is MeshRenderer || r is SkinnedMeshRenderer) { like = r; break; }
                _ownSuppressor = LR2SuppressorPart.Build(muzzle, BareMuzzlePosition, _ownSuppressorSize, like);
                _dressStale = true;
                if (_ownSuppressor == null) return false;
            }
            if (_ownSuppressor != null) _ownSuppressor.SetActive(on);
            RefreshSuppressor();
            return _suppressorFitted == on;
        }

        /// <summary>
        /// B298 / B291: the muzzle a gun starts with. The player's primary gun takes the choice of the lobby ("YOUR MUZZLE"); the
        /// bots' primary guns start bare (their shots are loud, the flash shows). The pistol has its suppressor on from the start,
        /// whoever carries it (<see cref="SidearmStartsSuppressed"/>). Automated runs keep the pack's start (the suppressor is the
        /// first barrel choice of the pack) unless they ask: <c>-lr2BareMuzzle</c> the start of live play, <c>-lr2Suppressor</c>
        /// suppressed on every gun, the built one included. <c>-lr2StartSuppressed</c> gives the pack's start everywhere.
        /// </summary>
        private void ApplyStartMuzzle()
        {
            bool? suppressor = StartMuzzle;
            if (suppressor == null) return;
            if (suppressor == false) TryFitBareMuzzle();
            else if (!SetSuppressor(true)) Debug.LogWarning($"[LR2] {name}: the suppressor could not be fitted");
        }

        /// <summary>True: this gun starts with a suppressor, false: bare, null: as the pack has it.</summary>
        private bool? StartMuzzle
        {
            get
            {
                if (definition != null && definition.noSuppressor) return false;
                if (LR2RunFlags.HasFlag("-lr2Suppressor")) return true;
                if (!StartBare) return null;
                if (IsSidearm && SidearmStartsSuppressed) return true;
                return !LR2RunFlags.IsAutomatedRun && Owner != null && Owner.IsLocalPlayer && LR2.Game.LR2Session.SelectedMuzzle == 1;
            }
        }

        private bool PackStartsSuppressed
        {
            get
            {
                var first = barrelAttachments != null && barrelAttachments.attachments.Count > 0 ? barrelAttachments.attachments[0] : null;
                return first != null && IsSuppressorName(first.name);
            }
        }

        private void RefreshSuppressor()
        {
            var att = barrelAttachments != null ? barrelAttachments.GetActiveAttachment() : null;
            bool own = _ownSuppressor != null && _ownSuppressor.activeSelf;
            _suppressorFitted = own || (att != null && att.gameObject.activeInHierarchy && IsSuppressorName(att.name));
            if (muzzle == null) return;
            if (!_muzzleBaseCached)
            {
                _muzzleBaseLocal = muzzle.localPosition;
                _muzzleBaseCached = true;
            }
            muzzle.localPosition = _muzzleBaseLocal;
            SuppressorRadius = 0f;
            SuppressorLength = 0f;
            SuppressorBack = 0f;
            if (own)
            {
                // the built can: its numbers are known, and its renderer has no bounds yet while the gun is holstered
                SuppressorRenderers = _ownSuppressor.GetComponentsInChildren<Renderer>(true);
                muzzle.position += muzzle.forward * _ownSuppressorSize.ahead;
                SuppressorRadius = Mathf.Clamp(_ownSuppressorSize.radius, 0.012f, 0.03f);
                SuppressorLength = _ownSuppressorSize.ahead;
                SuppressorBack = _ownSuppressorSize.back;
                return;
            }
            SuppressorRenderers = _suppressorFitted ? att.GetComponentsInChildren<Renderer>() : System.Array.Empty<Renderer>();
            if (!_suppressorFitted) return;
            // the suppressor's furthest point along the barrel, measured from the bare muzzle
            float reach = 0f;
            Vector3 origin = muzzle.position, axis = muzzle.forward;
            foreach (var r in att.GetComponentsInChildren<Renderer>())
            {
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    reach = Mathf.Max(reach, Vector3.Dot(corner - origin, axis));
                }
            }
            if (reach > 0.005f && reach < 0.6f)
            {
                muzzle.position = origin + axis * reach;
                // The box around a tube that lies along the barrel has its corners at radius * sqrt(2) from the barrel line.
                float perp = 0f, back = 0f;
                foreach (var r in att.GetComponentsInChildren<Renderer>())
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    Bounds lb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 corner = r.transform.TransformPoint(lb.center + Vector3.Scale(lb.extents,
                            new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                        Vector3 rel = corner - origin;
                        float along = Vector3.Dot(rel, axis);
                        perp = Mathf.Max(perp, (rel - axis * along).magnitude);
                        back = Mathf.Max(back, -along);
                    }
                }
                SuppressorRadius = Mathf.Clamp(perp / 1.41421f, 0.012f, 0.03f);
                SuppressorLength = reach;
                // A suppressor mounts over the muzzle device, so most of it can lie behind the bare muzzle point (AK-12).
                SuppressorBack = Mathf.Clamp(back, 0f, 0.3f);
            }
        }

        /// <summary>Picture runs (B280): steps through the barrel attachments until no suppressor is fitted. False when every
        /// choice of this gun is suppressed.</summary>
        public bool TryFitBareMuzzle()
        {
            if (!IsSuppressed) return true;
            if (!kinemationAttachments || _fpsAnimator == null || barrelAttachments == null) return false;
            int n = barrelAttachments.attachments.Count;
            for (int i = 0; i < n && IsSuppressed; i++) { barrelAttachments.CycleAttachments(_fpsAnimator); RefreshSuppressor(); }
            return !IsSuppressed;
        }

        /// <summary>B136: Kinemation attachment editing (1 barrel, 2 grip, else the active sight group).</summary>
        public override void OnAttachmentChanged(int attachmentTypeIndex)
        {
            if (!kinemationAttachments || _fpsAnimator == null) return;
            _dressStale = true;
            if (attachmentTypeIndex == 1)
            {
                // B298: a gun without a suppressor in its pack fits the built one on the same key
                if (HasPackSuppressor || barrelAttachments.attachments.Count > 1) { barrelAttachments.CycleAttachments(_fpsAnimator); RefreshSuppressor(); }
                else SetSuppressor(!_suppressorFitted);
                // the lobby's choice is the primary gun's: the key on the pistol leaves it alone (12-22)
                if (Owner != null && Owner.IsLocalPlayer && !IsSidearm && !LR2RunFlags.IsAutomatedRun) LR2.Game.LR2Session.SelectedMuzzle = _suppressorFitted ? 1 : 0;
                if (Owner != null) GameEvents.RaiseAttachmentChanged(new AttachmentChangedEvent { actor = Owner.Combatant, kind = "SUPPRESSOR_TOGGLE", value = _suppressorFitted ? "1" : "0" });
            }
            else if (attachmentTypeIndex == 2) gripAttachments.CycleAttachments(_fpsAnimator);
            else
            {
                if (HasUnifiedScopes)
                {
                    int next = (_currentScopeChoice + 1) % LR2.Game.LR2Session.ScopeNames.Length;
                    ApplyScopeChoice(next);
                }
                else
                {
                    if (scopeGroups.Count == 0) return;
                    scopeGroups[_scopeIndex].CycleAttachments(_fpsAnimator);
                    UpdateAimPoint();
                    UpdateFieldOfView(Owner != null && Owner.IsAiming);
                }
                LogSight(null);
            }
            PlayAttachSound(attachmentTypeIndex == 1 ? 1 : attachmentTypeIndex == 2 ? 2 : 3, 0.7f);
        }

        /// <summary>31: each kind of attachment change has its own click: canted sight, muzzle, grip, sight.</summary>
        private void PlayAttachSound(int kind, float volume)
        {
            if (definition == null || definition.audio == null) return;
            if (!LR2.Core.LR2Tweaks.On("AttachSounds")) { PlayHandling(definition.audio.fireModeSwitch, volume); return; }
            float pitch = kind == 0 ? 1.34f : kind == 1 ? 0.74f : kind == 2 ? 0.9f : 1.18f;
            PlayHandling(definition.audio.fireModeSwitch, volume, pitch);
            var fl = LR2.Characters.FoleyLibrary.Instance;
            if (kind == 1 && fl != null) LR2QolAudio.PlaySet(fl.weaponRattle, Muzzle.position, 0.45f, 0.06f);
            LR2.Core.LR2Tweaks.Log("AttachSounds", "kind=" + kind + " pitch=" + pitch);
        }

        /// <summary>B136: Kinemation's grenade throw (the rifles carry C_GrenadeThrow). The soldier spawns the grenade.</summary>
        public override bool OnGrenadeThrow()
        {
            if (!FPSAnimationAsset.IsValid(grenadeClip) || _playables == null || IsReloading) return false;
            OnFireReleased();
            if (_grenadeRuntime == null)
            {
                _grenadeRuntime = Instantiate(grenadeClip);
                _grenadeRuntime.hideFlags = HideFlags.HideAndDontSave;
            }
            var bt = _grenadeRuntime.blendTime;
            bt.rateScale = Mathf.Max(grenadeThrowRate, 2.05f);
            // 12-22: the fade counts the time of the clip, which runs twice as fast: the hand was torn off the handguard within 39 ms
            if (LR2Anim.StateFlow) bt.blendInTime = grenadeClip.blendTime.blendInTime * bt.rateScale;
            _grenadeRuntime.blendTime = bt;
            _playables.PlayAnimation(_grenadeRuntime, 0f);
            BeginThrowSnap(bt.rateScale);
            if (_cameraController != null && cameraGrenadeAnimation != null) _cameraController.PlayCameraAnimation(cameraGrenadeAnimation);
            return true;
        }

        // -lr2NoThrowSnapEase: the clip of the throw runs at one rate, and the wrist snaps over in three frames (76 to 95 degrees in one)
        private static readonly bool EasesSnap = !LR2RunFlags.HasFlag("-lr2NoThrowSnapEase");
        private const float SnapFrom = 0.57f, SnapTo = 0.73f;       // seconds of the clip
        private AnimationCurve _throwTimes;                        // clip seconds by game seconds since the throw began
        private float _throwBegan;

        /// <summary>
        /// The snap of the wrist at the release is played over eight frames in place of four: the wind-up before it runs faster, so the clip
        /// is where it was at the end of the snap. The release, the length of the throw and the grenade go by their own timers.
        /// </summary>
        private void BeginThrowSnap(float rate)
        {
            _throwTimes = null;
            if (!EasesSnap || !(_playables is LR2.Characters.LR2PlayablesController driver) || !driver.BeginDrive()) return;
            float from = SnapFrom / rate - 0.058f, to = SnapTo / rate + 0.004f, start = SnapFrom / from;
            _throwTimes = new AnimationCurve(new Keyframe(0f, 0f, start, start), new Keyframe(from, SnapFrom, 1.6f, 1.6f), new Keyframe(to, SnapTo, rate, rate));
            _throwBegan = Time.time;
        }

        private void UpdateThrowSnap()
        {
            var driver = _playables as LR2.Characters.LR2PlayablesController;
            float t = Time.time - _throwBegan;
            // from the end of the snap the clip runs on by itself
            if (driver == null || IsReloading) _throwTimes = null;
            else if (t < _throwTimes[_throwTimes.length - 1].time) driver.DriveAnimation(_throwTimes.Evaluate(t));
            else
            {
                driver.DriveAnimation(SnapTo);
                driver.EndDriveAnimation();
                _throwTimes = null;
            }
        }

        /// <summary>Kinemation per-shot camera shake asset (the killcam replays it on the recorded shots).</summary>
        public FPSCameraShake CameraShakeAsset => cameraShake;

        /// <summary>
        /// Clones the weapon's animatorProfile and AdsLayerSettings at runtime (HideAndDontSave) so each weapon
        /// drives Kinemation's 3D ADS-in and ADS-out blend at 1 / EffectiveAdsTime without mutating shared disk assets.
        /// </summary>
        private void EnsureRuntimeAdsProfile()
        {
            if (_entity == null || _entity.animatorProfile == null) return;
            float targetSpeed = 1f / EffectiveAdsTime;
            if (_runtimeProfile == null)
            {
                _runtimeProfile = Instantiate(_entity.animatorProfile);
                _runtimeProfile.name = $"{_entity.animatorProfile.name}_{name}_Runtime";
                _runtimeProfile.hideFlags = HideFlags.HideAndDontSave;
                // B233: only the local player's gun gets the livelier ADS motion; a bot's gun pose stays as it was, so nothing
                // that is measured on bots changes.
                // B274: with the body on, every soldier handles the gun as the player does.
                _pivotFeel = sightPivot && Owner != null && (Owner.IsLocalPlayer || LR2BodyMotion.Enabled);
                if (_runtimeProfile.settings != null)
                {
                    for (int i = 0; i < _runtimeProfile.settings.Count; i++)
                    {
                        if (_runtimeAdsSettings == null && _runtimeProfile.settings[i] is AdsLayerSettings origAds)
                        {
                            _runtimeAdsSettings = Instantiate(origAds);
                            _runtimeAdsSettings.name = $"{origAds.name}_{name}_Runtime";
                            _runtimeAdsSettings.hideFlags = HideFlags.HideAndDontSave;
                            // Eliminate static hip-snapshot _additivePose blend bias and bind directly to Camera.
                            _runtimeAdsSettings.positionBlend = default;
                            _runtimeAdsSettings.rotationBlend = default;
                            _runtimeAdsSettings.cameraBlend = 0f;
                            _runtimeAdsSettings.aimTargetBone = new KINEMATION.Shared.KAnimationCore.Runtime.Rig.KRigElement(-1, "Camera");
                            _adsCurveIn = true;
                            _adsCurveFromW = _adsCurveFromE = 0f;
                            _runtimeAdsSettings.aimingEaseMode = new EaseMode { easeFunc = EEaseFunc.Custom, curve = BuildAdsCurve(true, 0f, 0f) };
                            // The demo profiles slide the eye to a new sight over 0.33 s (AK) to 1 s (FAL, pistol), some linearly.
                            _runtimeAdsSettings.aimPointSpeed = 1f / AimPointSwapSeconds;
                            _runtimeAdsSettings.aimPointEaseMode = new EaseMode { easeFunc = EEaseFunc.Sine };
                            _runtimeProfile.settings[i] = _runtimeAdsSettings;
                        }
                        else if (gateWallTuckInAds && _runtimeProfile.settings[i] is KINEMATION.FPSAnimationFramework.Runtime.Layers.CollisionLayer.CollisionLayerSettings origCol)
                        {
                            // Gate wall collision out completely at full ADS so obstacles/cover parapets never deflect sights off target.
                            var col = Instantiate(origCol);
                            col.name = $"{origCol.name}_{name}_Runtime";
                            col.hideFlags = HideFlags.HideAndDontSave;
                            col.layerMask = LR2Layers.EnvironmentMask;
                            // Tighten barrel probe length (0.90 -> 0.58 m) so bots peeking low cover/barriers do not
                            // snap their rifle 60-90 deg into wall-tuck while still blocking muzzle-in-wall clipping.
                            if (col.barrelLength > 0.58f) col.barrelLength = 0.58f;
                            var blends = new List<CurveBlend>();
                            if (col.curveBlending != null)
                                foreach (var b in col.curveBlending)
                                    if (b.name != FPSANames.AimingWeight) blends.Add(b);
                            blends.Add(new CurveBlend { name = FPSANames.AimingWeight, mode = ECurveBlendMode.Mask, clampMin = 0f, source = ECurveSource.Input });
                            col.curveBlending = blends;
                            _runtimeProfile.settings[i] = col;
                            _runtimeCollisionSettings = col;
                        }
                        else if (_runtimeViewSettings == null && definition != null && definition.holdOffset != Vector3.zero &&
                                 _runtimeProfile.settings[i] is ViewLayerSettings origView)
                        {
                            // B250: the hip hold of this gun, moved by the weapon definition (the ADS layer reads the moved
                            // pose when it is linked, so the sights still land on the target)
                            var view = Instantiate(origView);
                            view.name = $"{origView.name}_{name}_Runtime";
                            view.hideFlags = HideFlags.HideAndDontSave;
                            view.ikHandGun.pose.position += definition.holdOffset;
                            _runtimeProfile.settings[i] = view;
                            _runtimeViewSettings = view;
                        }
                        else if (_runtimeAdditiveSettings == null && _runtimeProfile.settings[i] is AdditiveLayerSettings origAdd)
                        {
                            // B180 / AAA ADS: suppress walk-cycle weapon bob nearly completely during ADS so Holo/RedDot reticles
                            // stay rock-steady during strafing without changing hipfire feel.
                            var add = Instantiate(origAdd);
                            add.name = $"{origAdd.name}_{name}_Runtime";
                            add.hideFlags = HideFlags.HideAndDontSave;
                            add.adsScalar = _pivotFeel
                                ? Mathf.Min(origAdd.adsScalar, adsPivotWalkBobScalar)
                                : Mathf.Min(origAdd.adsScalar * adsWalkBobScale, 0.03f);
                            _runtimeProfile.settings[i] = add;
                            _runtimeAdditiveSettings = add;
                        }
                        else if (_runtimeSwaySettings == null && _runtimeProfile.settings[i] is KINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer.SwayLayerSettings origSway)
                        {
                            // AAA ADS Stabilization: clone SwayLayerSettings at runtime (never touching disk Kinemation assets).
                            // Mask MoveSway + AimSway down to adsSwayScale (5%) via AimingWeight so strafing never swings the Holo sight
                            // off center or fights aim-follow, while keeping full hipfire weapon inertia.
                            var sway = Instantiate(origSway);
                            sway.name = $"{origSway.name}_{name}_Runtime";
                            sway.hideFlags = HideFlags.HideAndDontSave;
                            var blends = new List<CurveBlend>();
                            if (sway.curveBlending != null)
                                foreach (var b in sway.curveBlending)
                                    if (b.name != FPSANames.AimingWeight) blends.Add(b);
                            blends.Add(new CurveBlend { name = FPSANames.AimingWeight, mode = ECurveBlendMode.Mask, clampMin = _pivotFeel ? adsPivotSwayScale : adsSwayScale, source = ECurveSource.Input });
                            sway.curveBlending = blends;

                            var mp = sway.moveSwayPositionSpring;
                            mp.damping = Vector3.Max(mp.damping, new Vector3(0.55f, 0.55f, 0.55f));
                            mp.scale.x *= 0.60f;
                            mp.scale.y = -0.10f;
                            sway.moveSwayPositionSpring = mp;

                            var mr = sway.moveSwayRotationSpring;
                            mr.damping = Vector3.Max(mr.damping, new Vector3(0.60f, 0.60f, 0.55f));
                            mr.scale.y *= 0.45f;
                            sway.moveSwayRotationSpring = mr;

                            var ap = sway.aimSwayPositionSpring;
                            ap.scale.y = -0.10f;
                            sway.aimSwayPositionSpring = ap;

                            _runtimeProfile.settings[i] = sway;
                            _runtimeSwaySettings = sway;
                        }
                    }
                    InsertSightPivotLayers();
                    InsertWallLayer();
                    InsertReloadReturnLayer();
                }
                _entity.animatorProfile = _runtimeProfile;
            }
            AdsTransitionTime = EffectiveAdsTime;
            _adsSnapRestoreFrame = 0;
            if (_runtimeAdsSettings != null) _runtimeAdsSettings.aimingSpeed = targetSpeed;
        }

        /// <summary>
        /// B233: adds the two halves of the sight pivot to the runtime profile: the cache right after the ADS layer, the
        /// correction as the last layer that touches the weapon bone (before the IK layer solves the arms).
        /// </summary>
        private void InsertSightPivotLayers()
        {
            if (!sightPivot || _runtimeAdsSettings == null || _sightPivotLink != null) return;
            var list = _runtimeProfile.settings;
            int adsIndex = list.IndexOf(_runtimeAdsSettings);
            if (adsIndex < 0) return;

            _sightPivotLink = new SightPivotLink { ads = _runtimeAdsSettings, strength = 0f };
            if (LR2BodyMotion.Enabled) { _sightPivotLink.recoil = _recoilAnimation; _sightPivotLink.additive = _runtimeAdditiveSettings; }

            _sightPivotCacheSettings = ScriptableObject.CreateInstance<SightPivotCacheSettings>();
            _sightPivotCacheSettings.name = $"SightPivotCache_{name}_Runtime";
            _sightPivotCacheSettings.hideFlags = HideFlags.HideAndDontSave;
            _sightPivotCacheSettings.rigAsset = _runtimeAdsSettings.rigAsset;
            _sightPivotCacheSettings.weaponIkBone = _runtimeAdsSettings.weaponIkBone;
            _sightPivotCacheSettings.aimTargetBone = _runtimeAdsSettings.aimTargetBone;
            _sightPivotCacheSettings.link = _sightPivotLink;

            _sightPivotApplySettings = ScriptableObject.CreateInstance<SightPivotApplySettings>();
            _sightPivotApplySettings.name = $"SightPivotApply_{name}_Runtime";
            _sightPivotApplySettings.hideFlags = HideFlags.HideAndDontSave;
            _sightPivotApplySettings.rigAsset = _runtimeAdsSettings.rigAsset;
            _sightPivotApplySettings.weaponIkBone = _runtimeAdsSettings.weaponIkBone;
            _sightPivotApplySettings.aimTargetBone = _runtimeAdsSettings.aimTargetBone;
            _sightPivotApplySettings.link = _sightPivotLink;

            list.Insert(adsIndex + 1, _sightPivotCacheSettings);
            int ikIndex = -1;
            for (int i = list.Count - 1; i > adsIndex + 1; i--)
                if (list[i] is KINEMATION.FPSAnimationFramework.Runtime.Layers.IkLayer.IkLayerSettings) { ikIndex = i; break; }
            if (ikIndex < 0) list.Add(_sightPivotApplySettings);
            else list.Insert(ikIndex, _sightPivotApplySettings);
        }

        /// <summary>12-22: the layer that brings gun and hands back after a reload, right behind the layer that puts the support hand on the gun.</summary>
        private void InsertReloadReturnLayer()
        {
            if (!LR2Anim.ReloadReturn || _return != null) return;
            var list = _runtimeProfile.settings;
            int at = -1;
            KINEMATION.FPSAnimationFramework.Runtime.Layers.IkLayer.IkLayerSettings arms = null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is KINEMATION.FPSAnimationFramework.Runtime.Layers.AttachHandLayer.AttachHandLayerSettings ||
                    (at < 0 && list[i] is KINEMATION.FPSAnimationFramework.Runtime.Layers.PoseSamplerLayer.PoseSamplerLayerSettings)) at = i;
                else if (list[i] is KINEMATION.FPSAnimationFramework.Runtime.Layers.IkLayer.IkLayerSettings ik) arms = ik;
            }
            if (at < 0 || arms == null) return;
            _return = new LR2ReloadReturn();
            _returnSettings = ScriptableObject.CreateInstance<LR2ReloadReturnSettings>();
            _returnSettings.name = $"ReloadReturn_{name}_Runtime";
            _returnSettings.hideFlags = HideFlags.HideAndDontSave;
            _returnSettings.rigAsset = arms.rigAsset;
            _returnSettings.arms = arms;
            _returnSettings.link = _return;
            list.Insert(at + 1, _returnSettings);
            _playLink = new LR2.Weapons.Reload.LR2ReloadPlayLink();
            _playSettings = ScriptableObject.CreateInstance<LR2.Weapons.Reload.LR2ReloadPlaySettings>();
            _playSettings.name = $"ReloadPlay_{name}_Runtime";
            _playSettings.hideFlags = HideFlags.HideAndDontSave;
            _playSettings.rigAsset = arms.rigAsset;
            _playSettings.arms = arms;
            _playSettings.link = _playLink;
            list.Insert(at + 1, _playSettings);     // before the one that remembers what was drawn
        }

        /// <summary>
        /// User 12-22, "it takes the weapon back way too much": the wall layer takes the place of the collision layer of the pack, with its
        /// weights (nothing at full aim, nothing in a sprint), but as the last one before the arms are solved.
        /// </summary>
        private void InsertWallLayer()
        {
            if (!LR2GunAtWall.Enabled || _wallSettings != null) return;
            if (!(_runtimeCollisionSettings is KINEMATION.FPSAnimationFramework.Runtime.Layers.CollisionLayer.CollisionLayerSettings old)) return;
            var list = _runtimeProfile.settings;
            if (!list.Remove(old)) return;

            _wallLink = new LR2WallLink { gun = this, sight = _sightPivotLink };
            _wallSettings = ScriptableObject.CreateInstance<LR2WallSettings>();
            _wallSettings.name = $"Wall_{name}_Runtime";
            _wallSettings.hideFlags = HideFlags.HideAndDontSave;
            _wallSettings.rigAsset = old.rigAsset;
            _wallSettings.weaponIkBone = old.weaponIkBone;
            _wallSettings.alpha = old.alpha;
            // the ready pose takes none of the masks: LR2WallLink knows when the gun has to be on the line
            if (!LR2Anim.ReadyPose) _wallSettings.curveBlending = old.curveBlending;
            _wallSettings.link = _wallLink;
            int ik = list.FindLastIndex(s => s is KINEMATION.FPSAnimationFramework.Runtime.Layers.IkLayer.IkLayerSettings);
            list.Insert(ik < 0 ? list.Count : ik, _wallSettings);
        }

        /// <summary>
        /// B233: tells the sight pivot which sight is active and how far its centre is from the eye point. Runs in Update
        /// before the animation graph. Only a soldier somebody looks through gets the correction.
        /// </summary>
        private void UpdateSightPivot()
        {
            var link = _sightPivotLink;
            if (link == null) return;
            var owner = Owner;
            bool viewed = owner != null && (owner.IsViewedFirstPerson || Embodied) && !owner.IsDead;
            var ap = ActiveAimPointTransform;
            link.aimPoint = ap;
            link.strength = viewed && ap != null ? sightPivotStrength : 0f;
            // B321: the support hand slides along the handguard of a gun whose thumb stood in its iron sight; off while reloading
            link.supportShift = SupportShift;
            float handOn = viewed && link.supportShift != Vector2.zero && (!IsReloading || _clipOut || _staged && ReloadDisplayProgress > 0.88f) ? 1f : 0f;
            if (_return == null) link.supportWeight = Mathf.MoveTowards(link.supportWeight, handOn, Time.deltaTime / 0.18f);
            else
            {
                // 12-22: the hand slides ahead on its way back from the magazine, not after it
                _supportOn = Mathf.MoveTowards(_supportOn, handOn, Time.deltaTime / 0.25f);
                link.supportWeight = Mathf.SmoothStep(0f, 1f, _supportOn);
            }
            if (link.strength <= 0f) { _swingKeepNow = -1f; return; }
            link.pivotDistance = SightPivotDistance(ap);
            // A change of sight while aiming (scope cycle, canted aim) slides the kept swing over the same time the eye point
            // takes to slide to the new sight; a step here turned the gun by up to 2 degrees in one frame during a burst.
            float keep = SightSwingKeep();
            _swingKeepNow = _swingKeepNow < 0f
                ? keep
                : Mathf.MoveTowards(_swingKeepNow, keep, Time.deltaTime / Mathf.Max(0.02f, AimPointSwapSeconds));
            link.swingKeep = _swingKeepNow;
        }

        /// <summary>
        /// B321: metres forward along the bore and up for the support hand (see SightPivotApplyJob.SupportHand). The SVD's hand
        /// held the handguard right in front of the receiver, and its thumb stood in the lower left of the rear ring.
        /// <c>-lr2NoHandShift</c> leaves every hand where the animation puts it; scripted runs need <c>-lr2HandShift</c>.
        /// </summary>
        private Vector2 SupportShift
        {
            get
            {
                if (definition == null) return Vector2.zero;
                if (s_handShift == null)
                    s_handShift = !LR2RunFlags.HasFlag("-lr2NoHandShift") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2HandShift"));
                if (!s_handShift.Value) return Vector2.zero;
                return definition.displayName == "SVD" ? new Vector2(0.09f, -0.008f) : Vector2.zero;   // hud45: 70 and 4 mm left a bit of the thumb in the ring
            }
        }
        private static bool? s_handShift;

        /// <summary>B274: the gun is in the hands of a living soldier with a body, whether or not somebody looks through these eyes.</summary>
        private bool Embodied => LR2BodyMotion.Enabled && Owner != null && Owner.Body != null && Owner.Body.Live;

        /// <summary>B251: one round has gone off. Only a gun somebody looks along gets the kick of the model.</summary>
        private void StartKick()
        {
            if (!LR2RecoilKickMotion.Enabled || LR2RecoilKickMotion.Muted || definition == null || _sightPivotLink == null) return;
            if (Owner == null || !Owner.IsViewedFirstPerson) return;
            bool alive = LR2ShotVariety.Enabled;
            _kickMotion ??= new LR2RecoilKickMotion(Mathf.RoundToInt(SpraySeed * 1000f) + (alive ? LR2Noise.Dice(0, 1) : 7));
            float side = Mathf.Clamp(_sprayWeaveNow / 0.6f, -1f, 1f);
            if (alive) _kickMotion.Shot(definition.recoilKick, _feel, side);
            else _kickMotion.Shot(definition.recoilKick, 1f, side);
        }

        /// <summary>B265: draws what is special about the next round. The first round of a spray starts a new one.</summary>
        private void DrawFeel(bool first)
        {
            if (!LR2ShotVariety.Enabled) { _feel = ShotFeel.Plain; return; }
            _variety ??= new LR2ShotVariety(LR2Noise.Dice(GetHashCode(), 1));
            _feel = _variety.Next(first);
        }

        private void OnFootstep(float speed) => _hands?.Footstep(speed);

        private LR2GunWeight _weight;
        private SoldierMovement _weightFrom;
        private void OnBodyJump() => _weight?.Jump();
        private void OnBodyLand(float speed) => _weight?.Land(speed);

        /// <summary>B354: the jumps and landings of the owner reach the gun while it is drawn with its weight.</summary>
        private void FollowBody(SoldierMovement movement)
        {
            if (_weightFrom == movement) return;
            if (_weightFrom != null) { _weightFrom.Jumped -= OnBodyJump; _weightFrom.Landed -= OnBodyLand; }
            _weightFrom = movement;
            if (_weightFrom != null) { _weightFrom.Jumped += OnBodyJump; _weightFrom.Landed += OnBodyLand; }
        }

        /// <summary>B354: moves the weight of the gun on by one frame. False when this gun is drawn without it.</summary>
        private bool UpdateWeight(float dt)
        {
            var owner = Owner;
            var link = _sightPivotLink;
            // without the body springs the round takes another way to its line, which does not know the weight
            bool on = LR2Anim.GunWeight && LR2BodyMotion.Enabled && !LR2RecoilKickMotion.Muted && definition != null && owner != null && !owner.IsDead &&
                      owner.Movement != null && (owner.IsViewedFirstPerson || Embodied);
            if (!on)
            {
                FollowBody(null);
                _weight?.Clear();
                link.weightMove = link.weightTurn = Vector3.zero;
                link.weightCarry = 0f;
                return false;
            }
            if (_weight == null) { _weight = new LR2GunWeight(LR2Noise.Dice(GetHashCode(), 17)); _weight.Raise(); }
            FollowBody(owner.Movement);
            if (owner.Stress != null) { _weight.Stress = owner.Stress.Level; _weight.Duck = owner.Stress.Duck; }
            _weight.Step(dt, AdsEased, owner.Movement.Velocity, owner.Yaw, owner.Movement.IsGrounded, owner.Movement.BodySprint,
                _triggerHeld || owner.IsAiming, IsReloading ? ReloadProgress / Mathf.Max(0.05f, _reloadEndAt) : -1f, owner.IsViewedFirstPerson,
                LR2Anim.StateFlow ? owner.SprintShare : -1f);
            link.weightMove = _weight.Move;
            link.weightTurn = _weight.Turn;
            link.weightCarry = _weight.Carry;
            link.weightLook = Quaternion.Euler(owner.Pitch, owner.Yaw, 0f);
            return true;
        }

        /// <summary>B354: takes the weight of the gun, and what a wall did to it, out of a point and a direction of the gun as it was drawn.</summary>
        public void WithoutWeight(ref Vector3 origin, ref Vector3 direction)
        {
            var link = _sightPivotLink;
            var bone = transform.parent;
            if (bone == null || s_keepWeightInShot) return;
            Vector3 at = bone.position;
            Quaternion turned = bone.rotation, back = Quaternion.Inverse(turned);
            Vector3 local = back * (origin - at), line = back * direction;
            // in the order opposite to the layers: the wall went on last
            if (_wallLink != null) { turned *= Quaternion.Inverse(_wallLink.rotLocal); at -= turned * _wallLink.posLocal; }
            if (link != null) { turned *= Quaternion.Inverse(link.weightRotLocal); at -= turned * link.weightPosLocal; }
            origin = at + turned * local;
            direction = turned * line;
        }

        /// <summary>B354, checks: degrees and metres between the sight line without the weight and the wall, as the round takes it, and the line
        /// the gun had before they were put on; and the degrees they turned it by. False while there is neither.</summary>
        public bool CheckWeight(out float degrees, out float metres, out float weighed)
        {
            degrees = metres = weighed = 0f;
            var link = _sightPivotLink;
            var bone = transform.parent;
            if (link == null || bone == null) return false;
            bool weight = link.weightRotLocal != Quaternion.identity || link.weightPosLocal != Vector3.zero;
            bool wall = _wallLink != null && (_wallLink.rotLocal != Quaternion.identity || _wallLink.posLocal != Vector3.zero);
            if (!weight && !wall) return false;
            if (!TryGetDrawnSightLine(out Vector3 from, out Vector3 line, out _)) return false;
            // what moved the bone after the layer (the body springs), then the pose before the weight
            Quaternion later = bone.rotation * Quaternion.Inverse(link.heavyPose.rotation);
            Quaternion own = Quaternion.Inverse(bone.rotation);
            Vector3 trueLine = later * (link.calmPose.rotation * (own * line));
            Vector3 trueFrom = bone.position + later * (link.calmPose.position + link.calmPose.rotation * (own * (from - bone.position)) - link.heavyPose.position);
            weighed = Mathf.Atan2(Vector3.Cross(trueLine, line).magnitude, Vector3.Dot(trueLine, line)) * Mathf.Rad2Deg;
            WithoutWeight(ref from, ref line);
            degrees = Mathf.Atan2(Vector3.Cross(trueLine, line).magnitude, Vector3.Dot(trueLine, line)) * Mathf.Rad2Deg;
            metres = (from - trueFrom).magnitude;
            return true;
        }

        // for the check of the check: with this flag the rounds must go elsewhere, or the comparison sees nothing
        private static readonly bool s_keepWeightInShot = LR2RunFlags.HasFlag("-lr2WeightInShot");

        /// <summary>The steps of the owner reach the hands only while somebody looks through these eyes.</summary>
        private void FollowSteps(SoldierMovement movement)
        {
            if (_stepsFrom == movement) return;
            if (_stepsFrom != null) _stepsFrom.Footstep -= OnFootstep;
            _stepsFrom = movement;
            if (_stepsFrom != null) _stepsFrom.Footstep += OnFootstep;
        }

        /// <summary>B265: moves the hands on by one frame. False when this gun is not seen through its owner's eyes.</summary>
        private bool UpdateHands(float dt)
        {
            var owner = Owner;
            bool on = LR2ShotVariety.Enabled && !LR2RecoilKickMotion.Muted && definition != null && owner != null && (owner.IsViewedFirstPerson || Embodied) && !owner.IsDead;
            if (!on)
            {
                FollowSteps(null);
                _hands?.Clear();
                HoldMark(Vector2.zero);
                return false;
            }
            _hands ??= new LR2HandNoise(LR2Noise.Dice(GetHashCode(), 31));
            FollowSteps(owner.Movement);
            float yaw = owner.Yaw, pitch = owner.Pitch, yawRate = 0f, pitchRate = 0f;
            if (_lastViewFrame == Time.frameCount - 1 && dt > 1e-4f)
            {
                yawRate = Mathf.DeltaAngle(_lastViewYaw, yaw) / dt;
                pitchRate = (pitch - _lastViewPitch) / dt;
            }
            _lastViewYaw = yaw; _lastViewPitch = pitch; _lastViewFrame = Time.frameCount;
            float speed = owner.Movement != null && (owner.Movement.IsGrounded || owner.Movement.StepsDown) ? owner.Movement.Speed : 0f;
            var stress = owner.Stress;
            if (stress != null) _hands.Feel(stress.Level, stress.Winded, stress.Breath, Mathf.Max(AdsEased, owner.AimBlend));
            _hands.Step(dt, AdsEased, speed, owner.IsSprinting, yawRate, pitchRate, owner.Health != null ? owner.Health.Normalized : 1f);
            VarySway();
            return true;
        }

        /// <summary>
        /// B265: the gun moves by <paramref name="degrees"/> on the screen around its mark. The mark of a reflex sight stands on
        /// the target while the eye moves behind the window, so the window's quad, which carries the mark (and the line of the
        /// bullet, see <see cref="TryGetActiveSightRay"/>), is moved the other way inside the sight.
        /// </summary>
        private void HoldMark(Vector2 degrees)
        {
            var quad = _cachedOpticWindow != null && _cachedScopeCam == null && !_hasOpticSubmeshLocal && ActiveScope != null && !_isPointAiming
                ? _cachedOpticWindow.transform : null;
            if (quad != _markQuad)
            {
                if (_markQuad != null) _markQuad.localPosition = _markRest;
                _markQuad = quad;
                if (quad != null) _markRest = quad.localPosition;
            }
            if (quad == null) return;
            var cam = Owner != null ? Owner.ViewCamera : null;
            if (cam == null || degrees == Vector2.zero) { quad.localPosition = _markRest; return; }
            Transform view = cam.transform, sight = quad.parent;
            float reach = Mathf.Max(0.06f, Vector3.Dot(sight.TransformPoint(_markRest) - view.position, view.forward));
            Vector3 moved = view.right * (Mathf.Tan(degrees.x * Mathf.Deg2Rad) * reach) + view.up * (Mathf.Tan(degrees.y * Mathf.Deg2Rad) * reach);
            quad.localPosition = _markRest - sight.InverseTransformVector(moved);
        }

        /// <summary>What the recoil and the hands ask of the gun in this frame: degrees on the screen, degrees of turn, metres back (checks).</summary>
        public void ReadMotion(out Vector2 angles, out Vector3 turn, out float back)
        {
            var link = _sightPivotLink;
            bool on = link != null && link.kickOn;
            angles = on ? link.kickAngles : Vector2.zero;
            turn = on ? link.kickTurn : Vector3.zero;
            back = on ? link.kickBack : 0f;
        }

        /// <summary>B265: degrees the housing of the active sight stands off its mark in this frame (checks).</summary>
        public Vector2 SightDrift { get; private set; }

        private KINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer.VectorSpring _moveSwayPos, _moveSwayRot, _aimSwayPos, _aimSwayRot;
        private bool _swayRead;
        private int _swaySeed;

        /// <summary>B265: Kinemation's sway answers the same flick with the same swing. Its springs get a little stronger and weaker,
        /// each axis on its own noise.</summary>
        private void VarySway()
        {
            var s = _runtimeSwaySettings;
            if (s == null) return;
            if (!_swayRead)
            {
                _swayRead = true;
                _swaySeed = LR2Noise.Dice(GetHashCode(), 1);
                _moveSwayPos = s.moveSwayPositionSpring; _moveSwayRot = s.moveSwayRotationSpring;
                _aimSwayPos = s.aimSwayPositionSpring; _aimSwayRot = s.aimSwayRotationSpring;
            }
            float t = Time.time;
            KINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer.VectorSpring Vary(KINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer.VectorSpring own, int channel)
            {
                own.scale = Vector3.Scale(own.scale, new Vector3(
                    1f + 0.30f * LR2Noise.Value(_swaySeed + channel, t * 0.83f),
                    1f + 0.30f * LR2Noise.Value(_swaySeed + channel + 1, t * 0.71f),
                    1f + 0.36f * LR2Noise.Value(_swaySeed + channel + 2, t * 0.94f)));
                return own;
            }
            s.moveSwayPositionSpring = Vary(_moveSwayPos, 0); s.moveSwayRotationSpring = Vary(_moveSwayRot, 10);
            s.aimSwayPositionSpring = Vary(_aimSwayPos, 20); s.aimSwayRotationSpring = Vary(_aimSwayRot, 30);
        }

        /// <summary>
        /// B251: moves the kick on by one frame and hands it to the last layer of the weapon bone. Runs after the trigger, so
        /// the frame that shows the muzzle flash shows the kick too. What a sight can take differs: the dot of a reflex sight
        /// sits on the turning point; with iron sights a swing pulls front and rear sight apart, so they get a third; the
        /// picture of a scope is drawn along the gun, so a scope only jumps.
        /// </summary>
        private void UpdateKick(float dt)
        {
            var link = _sightPivotLink;
            if (link == null) return;
            var owner = Owner;
            bool on = _kickMotion != null && _kickMotion.Moving && definition != null && !LR2RecoilKickMotion.Muted &&
                      owner != null && owner.IsViewedFirstPerson && !owner.IsDead;
            if (on) _kickMotion.Step(dt);
            else _kickMotion?.Clear();
            bool hands = UpdateHands(dt), weight = UpdateWeight(dt);
            link.kickOn = on || hands || weight;
            link.kickFrame = Time.frameCount;
            float keep = SightSwingKeep();
            bool scope = !_isPointAiming && !_usingIronSights && _cachedScopeCam != null && ActiveScope != null;
            bool reflex = !scope && keep > ironSwingKeep + 0.01f;
            float swing = scope ? (definition != null && LR2ShotVariety.Enabled ? definition.recoilKick.scopeSwing : 0f) : reflex ? 1f : definition != null && definition.weaponClass == WeaponClass.Pistol ? 0.6f : 0.3f;
            _kickSwing = on || hands ? Mathf.MoveTowards(_kickSwing, swing, dt / Mathf.Max(0.02f, AimPointSwapSeconds)) : swing;
            link.kickBack = 0f;
            link.kickAngles = Vector2.zero;
            link.kickTurn = Vector3.zero;
            SightDrift = Vector2.zero;
            if (hands)
            {
                // While aiming: a reflex sight and a scope drift around their mark; the rear of an iron sight drifts around the
                // front post, which needs a tenth of the swing because it stands a few centimetres from the eye.
                float into = AdsEased;
                Vector2 body = _hands.Body;
                bool markStays = scope || (_cachedOpticWindow != null && !_hasOpticSubmeshLocal && reflex);
                float gunSwing = Mathf.Lerp(1f, scope ? 0.08f : reflex ? 1f : 0.10f, into);
                if (!markStays) body = Vector2.zero;
                link.kickBack = _hands.Back;
                link.kickAngles = _hands.Angles + body;
                link.kickTurn = new Vector3(_hands.Turn.x * gunSwing, _hands.Turn.y * gunSwing, _hands.Turn.z * Mathf.Lerp(1f, scope ? 0.6f : 1f, into));
                if (LR2BodyMotion.Enabled)
                {
                    // B274: the mark now stands on the line of the gun and the round goes there, so the line may only wander as far
                    // as the mark did before (a pixel or two, Angles) plus a small share of what the gun turns around it
                    float share = scope ? 0.06f : reflex ? 0.18f : 0.10f;
                    link.kickTurn.x = Mathf.Lerp(_hands.Turn.x, _hands.Angles.y + share * _hands.Turn.x, into);
                    link.kickTurn.y = Mathf.Lerp(_hands.Turn.y, _hands.Angles.x + share * _hands.Turn.y, into);
                }
                else HoldMark(scope ? Vector2.zero : body);
                SightDrift = body;
            }
            if (owner != null && owner.IsViewedFirstPerson && !owner.IsDead)
            {
                var window = ActiveScope != null && !_isPointAiming ? _cachedOpticWindow : null;
                LR2SightMarks.Show(window);
                if (LR2BodyMotion.Enabled && window != null && _cachedScopeCam == null && !_hasOpticSubmeshLocal && owner.ViewCamera != null)
                    LR2CollimatedMark.Track(window, ActiveAimPointTransform, owner.ViewCamera.transform);
            }
            if (!on) return;

            var k = definition.recoilKick;
            float ads = AdsEased;
            Vector3 move = _kickMotion.Move, turn = _kickMotion.Turn;
            link.kickBack += move.z * 0.001f * Mathf.Lerp(k.hipBack, k.back * (scope ? 0.6f : 1f), ads);
            link.kickAngles += new Vector2(move.x * k.side, move.y * k.rise) * Mathf.Lerp(1f, scope ? 0.8f : 1f, ads);
            link.kickTurn += new Vector3(
                turn.x * Mathf.Lerp(k.hipPitch, k.pitch * _kickSwing, ads),
                turn.y * Mathf.Lerp(k.yaw * 1.2f, k.yaw * _kickSwing, ads),
                turn.z * Mathf.Lerp(k.hipRoll, k.roll * (scope ? 0.5f : 1f), ads));
        }

        /// <summary>Share of the swing kept while aiming with the active sight (see the tooltip of ironSwingKeep).</summary>
        private float SightSwingKeep()
        {
            if (_isPointAiming || _usingIronSights) return ironSwingKeep;
            var scope = ActiveScope;
            if (scope == null) return ironSwingKeep;
            if (!_opticRefCached || _cachedScopeRef != scope) RefreshActiveOpticRefs();
            if (_cachedScopeCam != null) return scopeSwingKeep;
            // No lens picture and no reticle window: the sight is a notch and a post (the pistol), so it is an iron sight.
            return _cachedOpticWindow != null ? reflexSwingKeep : ironSwingKeep;
        }

        /// <summary>Metres from the eye point of the active sight to the point the gun turns about, along the aim axis.</summary>
        private float SightPivotDistance(Transform ap)
        {
            float iron = ironSightPivotDistance;
            if (_isPointAiming || _usingIronSights) return iron;
            var scope = ActiveScope;
            if (scope == null) return iron;
            if (!_opticRefCached || _cachedScopeRef != scope) RefreshActiveOpticRefs();
            if (_cachedOpticWindow == null) return iron;
            Vector3 centre = _hasOpticSubmeshLocal
                ? _cachedOpticWindow.transform.TransformPoint(_cachedOpticSubmeshLocal)
                : _cachedOpticWindow.bounds.center;
            return Mathf.Clamp(Vector3.Dot(centre - ap.position, ap.forward), 0.03f, 0.6f);
        }

        /// <summary>B233: the active sight's centre in world space (the point the gun turns about while aiming).</summary>
        public bool TryGetSightPivotWorld(out Vector3 pivot)
        {
            pivot = default;
            var ap = ActiveAimPointTransform;
            if (ap == null) return false;
            pivot = ap.position + ap.forward * SightPivotDistance(ap);
            return true;
        }

        /// <summary>
        /// B233: the per-shot camera shake to play; for the player a scaled copy once the sight is at least half in (the shake
        /// turns the camera, not the gun). Bots always get the unchanged asset.
        /// </summary>
        private FPSCameraShake ShotCameraShake(bool aiming, bool replayFirstPerson = false) => LR2BodyMotion.Enabled
            ? VaryShake(cameraShake, true, Mathf.Lerp(BodyShakeHip, BodyShakeAim, AdsEased))
            : VaryShake(OwnCameraShake(aiming, replayFirstPerson), replayFirstPerson);

        // B274: most of the jump of the view now comes from the body and from the cheek on the stock; this much of Kinemation's own
        // shake stays on top, for every soldier (the old killcam showed 0.15 of it, the player's view all of it at the hip)
        private const float BodyShakeHip = 0.22f, BodyShakeAim = 0.15f;

        private FPSCameraShake _shakeNow;

        /// <summary>
        /// B265: the shake of the view ran on one fixed curve with a size drawn for each shot. Now its speed and its softness are
        /// drawn too, and a heavy round shakes more. Only for somebody who looks through these eyes: a live bot's aim reacts to
        /// the shake, so its shots keep the asset.
        /// </summary>
        private FPSCameraShake VaryShake(FPSCameraShake own, bool replayFirstPerson, float share = 1f)
        {
            if (own == null || definition == null || (!LR2ShotVariety.Enabled && !LR2BodyMotion.Enabled)) return own;
            if (!replayFirstPerson && (Owner == null || !Owner.IsLocalPlayer)) return own;
            if (_shakeNow == null)
            {
                _shakeNow = Instantiate(own);
                _shakeNow.name = own.name + " (LR2 shot)";
                _shakeNow.hideFlags = HideFlags.HideAndDontSave;
            }
            float size = share * definition.recoilKick.ShakeSize * Mathf.Lerp(1f, _feel.strength, 0.8f), slow = Mathf.Sqrt(definition.recoilKick.ShakeSize);
            _shakeNow.shakeCurve = own.shakeCurve;
            _shakeNow.pitch = own.pitch * size;
            _shakeNow.yaw = own.yaw * size;
            _shakeNow.roll = own.roll * size;
            _shakeNow.playRate = own.playRate * UnityEngine.Random.Range(0.80f, 1.22f) / slow;
            _shakeNow.smoothSpeed = own.smoothSpeed * UnityEngine.Random.Range(0.85f, 1.35f);
            return _shakeNow;
        }

        private FPSCameraShake OwnCameraShake(bool aiming, bool replayFirstPerson)
        {
            if (!aiming || cameraShake == null || !sightPivot || adsCameraShakeScale >= 0.999f) return cameraShake;
            var owner = Owner;
            // A replayed shot seen through the shooter's eyes (killcam, eye-cam of a replay) gets the scaled copy too, or the
            // viewer sees the sight shake that the player never saw (Gemini's review of 929d9d3, finding 4). A live bot's
            // own shots keep the unchanged asset in every view: its aim reacts to that shake.
            if (owner == null || AdsEased < 0.5f) return cameraShake;
            if (!owner.IsLocalPlayer && !replayFirstPerson) return cameraShake;
            if (_adsCameraShakeRuntime == null)
            {
                _adsCameraShakeRuntime = Instantiate(cameraShake);
                _adsCameraShakeRuntime.name = cameraShake.name + " (LR2 ADS)";
                _adsCameraShakeRuntime.hideFlags = HideFlags.HideAndDontSave;
                _adsCameraShakeRuntime.pitch *= adsCameraShakeScale;
                _adsCameraShakeRuntime.yaw *= adsCameraShakeScale;
                _adsCameraShakeRuntime.roll *= adsCameraShakeRollScale;
            }
            return _adsCameraShakeRuntime;
        }

        public override void UpdateFieldOfView(bool aiming)
        {
            // Settings and fieldOfView are HORIZONTAL degrees (CoD/BF convention); Unity cameras take the vertical angle.
            float hipFovH = Owner != null ? LR2Settings.FieldOfView : fieldOfView;
            var viewCam = Owner != null ? Owner.ViewCamera : null;
            float aspect = Camera.main != null && Camera.main.aspect > 0.1f ? Camera.main.aspect : (viewCam != null && viewCam.aspect > 0.1f ? viewCam.aspect : 16f / 9f);
            float hipFovV = LR2Settings.VerticalFov(hipFovH, aspect);
            float adsFovV = hipFovV * (definition != null ? definition.adsFovMultiplier : 0.8f);
            float sens = 1f;
            if (aiming && _isPointAiming)
            {
                adsFovV = hipFovV * 0.88f;
                sens = 0.92f;
            }
            else
            {
                var scope = ActiveScope;
                if (scope != null)
                {
                    adsFovV *= scope.aimFovZoom > 0.01f ? Mathf.Min(1f, scope.aimFovZoom) : 1f;
                    if (aiming) sens = scope.sensitivityMultiplier;
                }
            }
            float fov = aiming ? adsFovV : hipFovV;
            if (_userInput != null) _userInput.SetValue("SensitivityMultiplier", sens);
            if (_cameraController != null)
            {
                // FPSCameraController advances its FOV curve by deltaTime * fovSpeed, restarting from the current FOV.
                // Match both zoom-in and zoom-out (including mid-ADS reversals) to the weapon's 3D ADS rate and curve.
                float adsDuration = AdsTransitionTime;
                float fullDelta = Mathf.Abs(hipFovV - adsFovV);
                float remFrac = 1f;
                if (viewCam != null && fullDelta > 0.5f)
                    remFrac = Mathf.Clamp(Mathf.Abs(fov - viewCam.fieldOfView) / fullDelta, 0.1f, 1f);
                if (CameraFovSpeedField != null) CameraFovSpeedField.SetValue(_cameraController, 1f / (adsDuration * remFrac));
                if (CameraFovEaseModeField != null) CameraFovEaseModeField.SetValue(_cameraController, AdsFovEaseMode);
                _cameraController.UpdateTargetFOV(fov);
            }
        }

        public override bool OnAimPressed()
        {
            if (_special != null && !_special.SupportsAds)
            {
                _special.SetAltHeld(true);
                return false;
            }
            if (_userInput != null) _userInput.SetValue(FPSANames.IsAiming, true);
            SetAdsCurve(true);
            UpdateFieldOfView(true);
            if (_recoilAnimation != null) _recoilAnimation.isAiming = true;
            return true;
        }

        public override bool OnAimReleased()
        {
            if (_special != null) _special.SetAltHeld(false);
            if (_userInput != null) _userInput.SetValue(FPSANames.IsAiming, false);
            SetAdsCurve(false);
            UpdateFieldOfView(false);
            if (_recoilAnimation != null) _recoilAnimation.isAiming = false;
            return true;
        }

        /// <summary>
        /// Gives Kinemation's ADS layer a curve that starts fast in the direction just chosen, from where the gun is now:
        /// into the sight on a press, back to the hip on a release. The layer moves its aiming weight linearly and applies one
        /// curve to it both ways, so a fixed ease-out curve left the sight slowly and hit the hip at full speed, while the zoom
        /// (which restarts its curve on every change) was already 90 % out. The new curve passes through the current point,
        /// so a press or release halfway through does not jump. Built on the main thread in Update, never changed afterwards:
        /// the animation job reads it on a worker thread (B125).
        /// </summary>
        private void SetAdsCurve(bool aiming)
        {
            if (_runtimeAdsSettings == null) return;
            float w = _userInput != null ? Mathf.Clamp01(_userInput.GetValue<float>(FPSANames.AimingWeight)) : (aiming ? 0f : 1f);
            float e = AdsEasedAt(w);
            _adsCurveIn = aiming;
            _adsCurveFromW = w;
            _adsCurveFromE = e;
            _runtimeAdsSettings.aimingEaseMode = new EaseMode { easeFunc = EEaseFunc.Custom, curve = BuildAdsCurve(aiming, w, e) };
            AdsTransitionTime = AdsTransitionTimeFor(aiming, w, e);
            _runtimeAdsSettings.aimingSpeed = 1f / AdsTransitionTime;
            _adsSnapRestoreFrame = 0;
        }

        /// <summary>
        /// The ADS time, stretched while prone when the gun would otherwise turn faster than MaxAdsSwingDegPerSecond. The curve
        /// starts at twice its average speed, so the peak is 2 * swing / (remaining part of the move * time). The swing into
        /// the sight is measured (the sight's rotation against the camera's, which is zero in ADS); the swing back out is the
        /// one measured at the press, scaled by how far in the gun is, or the crawl carry when the arms follow the body.
        /// </summary>
        private float AdsTransitionTimeFor(bool aiming, float w, float e)
        {
            float baseTime = EffectiveAdsTime;
            var cam = Owner != null ? Owner.ViewCamera : null;
            var ap = ActiveAimPointTransform;
            if (aiming)
            {
                LastAdsSwingDeg = cam != null && ap != null ? Quaternion.Angle(ap.rotation, cam.transform.rotation) : 0f;
                _hipSwingDeg = LastAdsSwingDeg / Mathf.Max(0.05f, 1f - e);
            }
            if (Owner == null || !Owner.IsProning) return baseTime;
            float swing = aiming ? LastAdsSwingDeg : Mathf.Max(_hipSwingDeg * e, Owner.FullBodyWeightEffective * CarryPoseSwingDegrees);
            float remaining = aiming ? 1f - w : w;
            if (remaining < 0.05f) return baseTime;
            return Mathf.Max(baseTime, 2f * swing / (MaxAdsSwingDegPerSecond * remaining));
        }

        /// <summary>
        /// B173: called on respawn. Kinemation's ADS layer moves its weight toward IsAiming at aimingSpeed per second; for a
        /// soldier who died aiming the weight was frozen near 1. One frame at a huge speed takes it to 0 (the hip); Tick puts
        /// the normal speed back on the next frame, and a press does so at once.
        /// </summary>
        public void SnapAdsToHip()
        {
            if (_runtimeAdsSettings == null) return;
            _adsCurveIn = false;
            _adsCurveFromW = _adsCurveFromE = 0f;
            _runtimeAdsSettings.aimingEaseMode = new EaseMode { easeFunc = EEaseFunc.Custom, curve = BuildAdsCurve(false, 0f, 0f) };
            _runtimeAdsSettings.aimingSpeed = AdsSnapSpeed;
            AdsTransitionTime = EffectiveAdsTime;
            _adsSnapRestoreFrame = Time.frameCount + 1;
        }

        /// <summary>
        /// B233: how far the gun is into the sight right now, 0 (hip) to 1 (sight on the eye), on the same curve Kinemation's
        /// ADS layer uses. Camera-only motion (bodycam offsets, shake jolts) fades with this value so it leaves when the sight
        /// arrives; the linear AimBlend was behind the gun for the first half of the move.
        /// </summary>
        public float AdsEased => Time.frameCount <= _adsEasedHoldFrame ? 0f
            : _userInput != null && _runtimeAdsSettings != null
                ? AdsEasedAt(Mathf.Clamp01(_userInput.GetValue<float>(FPSANames.AimingWeight)))
                : (Owner != null ? Owner.AimBlend : 0f);

        /// <summary>The eased ADS value the current curve gives for aiming weight <paramref name="w"/> (same shape as BuildAdsCurve).</summary>
        private float AdsEasedAt(float w)
        {
            float w0 = _adsCurveFromW, e0 = _adsCurveFromE;
            if (_adsCurveIn)
            {
                if (w0 <= AdsCurveEpsilon || w0 >= 1f - AdsCurveEpsilon) return 1f - (1f - w) * (1f - w);
                if (w <= w0) return e0 * w / w0;
                float u = (w - w0) / (1f - w0);
                return e0 + (1f - e0) * (1f - (1f - u) * (1f - u));
            }
            if (w0 <= AdsCurveEpsilon || w0 >= 1f - AdsCurveEpsilon) return w * w;
            if (w >= w0) return e0 + (1f - e0) * (w - w0) / (1f - w0);
            float r = w / w0;
            return e0 * r * r;
        }

        /// <summary>
        /// In: from (w0, e0) the eased value rises as 1 - (1 - u)^2 to 1 (fast start, soft arrival in the sight).
        /// Out: from (w0, e0) it falls as (w / w0)^2 to 0 while the weight drops (fast start, soft arrival at the hip).
        /// The unused side of w0 is a straight line, so the curve stays monotonic and passes through 0 and 1.
        /// </summary>
        private static AnimationCurve BuildAdsCurve(bool aiming, float w0, float e0)
        {
            if (aiming)
            {
                if (w0 <= AdsCurveEpsilon || w0 >= 1f - AdsCurveEpsilon) return AdsEaseOutCurve();
                float lin = e0 / w0, start = 2f * (1f - e0) / (1f - w0);
                return new AnimationCurve(new Keyframe(0f, 0f, 0f, lin), new Keyframe(w0, e0, lin, start), new Keyframe(1f, 1f, 0f, 0f));
            }
            if (w0 <= AdsCurveEpsilon || w0 >= 1f - AdsCurveEpsilon)
                return new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(1f, 1f, 2f, 0f));
            float fall = 2f * e0 / w0, rest = (1f - e0) / (1f - w0);
            return new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(w0, e0, fall, rest), new Keyframe(1f, 1f, rest, 0f));
        }

        public override void OnCycleScope()
        {
            if (pointAimPoint != null)
            {
                _isPointAiming = !_isPointAiming;
                UpdateAimPoint();
                UpdateScopeCameras();
                UpdateFieldOfView(Owner != null && Owner.IsAiming);
                PlayAttachSound(0, 0.55f);
                LogSight(_isPointAiming ? "PointAim" : null);
                return;
            }
            if (_usingIronSights || scopeGroups.Count <= 1) return;
            _scopeIndex = (_scopeIndex + 1) % scopeGroups.Count;
            UpdateAimPoint();
            UpdateFieldOfView(Owner != null && Owner.IsAiming);
            LogSight(null);
        }

        private void LogSight(string name)
        {
            if (Owner != null)
                GameEvents.RaiseAttachmentChanged(new AttachmentChangedEvent { actor = Owner.Combatant, kind = "OPTIC_SWITCH", value = name ?? (ActiveScope != null ? ActiveScope.name : "Iron") });
        }

        public override void OnChangeFireMode()
        {
            FireMode prev = _fireMode;
            bool canAuto = definition != null ? definition.allowAuto : supportsAuto;
            bool canBurst = definition != null ? definition.allowBurst : supportsBurst;
            if (_fireMode == FireMode.Semi && canBurst) _fireMode = FireMode.Burst;
            else if (_fireMode != FireMode.Auto && canAuto) _fireMode = FireMode.Auto;
            else _fireMode = FireMode.Semi;
            if (ReloadAudioFixEnabled && _fireMode == prev) return;
            if (_recoilAnimation != null) _recoilAnimation.fireMode = _fireMode;
            if (Owner != null) GameEvents.RaiseAttachmentChanged(new AttachmentChangedEvent { actor = Owner.Combatant, kind = "FIRE_MODE_SWITCH", value = _fireMode.ToString() });
            float fmPitch = ReloadAudioFixEnabled ? (_fireMode == FireMode.Auto ? 1.08f : _fireMode == FireMode.Burst ? 1.00f : 0.88f) : 1f;
            if (definition != null && definition.audio != null) PlayHandling(definition.audio.fireModeSwitch, 1f, fmPitch);
            if (_gunParts != null && CanFireAuto && Owner != null && !IsReloading) Owner.PlaySelectorMotion();
        }

        // ------------------------------------------------------------------ trigger
        public override bool OnFirePressed()
        {
            _triggerHeld = true;
            _shotThisPress = false;
            _dryFiredThisPress = false;
            _burstRemaining = definition != null ? definition.burstCount : Mathf.Max(1, burstLength);
            return true;
        }

        public override bool OnFireReleased()
        {
            _triggerHeld = false;
            StopRecoil();
            return true;
        }

        private RecoilPatternSettings _patternRuntime;
        private Vector2 _patternBaseV, _patternBaseH;
        // B47 (specs/B47.md fairness rules): a learnable spray. Kinemation drew every shot at random inside the pattern ranges
        // and the view kick picked a random side, so no two sprays matched. Shot i of a spray now climbs the range midpoint
        // (easing to 78 % from shot 5 on) and weaves sideways along one fixed S curve, with at most 10 % seeded drift from shot
        // 4 on; the climb holds 0.10 s after the last shot before recovering. Average climb per gun is unchanged.
        private static readonly float[] SprayWeave =
            { 0f, 0.15f, 0.25f, 0.1f, -0.2f, -0.45f, -0.5f, -0.3f, 0.1f, 0.45f, 0.6f, 0.4f, 0f, -0.4f, -0.55f, -0.35f, 0.05f, 0.4f, 0.55f, 0.3f };
        private const float SprayResetSeconds = 0.3f, RecoveryHoldSeconds = 0.10f;
        private const float HipClimbV2 = 1.25f;   // B251
        private int _sprayIndex;
        private float _lastShotAt = -10f, _patternBaseDamping, _sprayWeaveNow;

        private float SpraySeed
        {
            get
            {
                string id = definition != null ? definition.displayName : name;
                int h = 17;
                foreach (char ch in id ?? "") h = h * 31 + ch;
                return (h & 0x3FF) * 0.137f;
            }
        }

        private RecoilAnimData _playerRecoilData;

        /// <summary>
        /// The recoil animation data for this owner. Both live player and bots share the tuned pushScale / adsKickbackScale
        /// so Spectator Eye View and Killcam replays never push an optic behind the camera eye while firing (B186).
        /// </summary>
        private RecoilAnimData RecoilDataFor(SoldierController owner)
        {
            if (recoilData == null || owner == null) return recoilData;
            if (_playerRecoilData == null)
            {
                _playerRecoilData = Instantiate(recoilData);
                _playerRecoilData.name = recoilData.name + " (LR2 player)";
                _playerRecoilData.pushAmount *= playerPushScale;
                var adsLoc = _playerRecoilData.aimLoc;
                adsLoc.z *= playerAdsKickbackScale;
                if (definition != null && definition.weaponClass == WeaponClass.Pistol)
                {
                    adsLoc = Vector3.Min(adsLoc, new Vector3(0.35f, 0.30f, 0.35f));
                    _playerRecoilData.aimRot = Vector3.Min(_playerRecoilData.aimRot, new Vector3(0.32f, 0.25f, 0.35f));
                }
                _playerRecoilData.aimLoc = adsLoc;
                if (!LR2RunFlags.HasFlag("-lr2NoRecoilFit")) FitAutoCurves(_playerRecoilData, 60f / Mathf.Max(60f, Rpm));   // B308
                if (LR2BodyMotion.Enabled && definition != null)
                {
                    var k = definition.recoilKick;
                    _playerRecoilData.smoothRoll = false;                    // the side of each roll is drawn in PlayRecoil
                    _playerRecoilData.aimRot = new Vector3(k.AimPitch, 0.30f, 0.90f);
                    _playerRecoilData.aimLoc = new Vector3(0.20f, 0.25f, k.AimBack);
                }
            }
            return _playerRecoilData;
        }

        /// <summary>
        /// B308 (user 12-18: "The recoil of FAL and ak 74m is totally messed up. goes up gun breaks while held."). In automatic
        /// fire Kinemation carries the gun's resting place from round to round: at each round it moves the place toward the
        /// target of the kick by the value its curve has one round later (RecoilAnimation.CorrectAlpha). The curves of the pack
        /// are home (zero) after 0.100 s, the time between two rounds at 600 a minute, and below zero after that. A gun that
        /// fires more slowly reads a value below zero, so its resting place moves away from the target, and further with each
        /// round: about 9 % a round on the AK-74N (550 a minute), about 20 % on the FAL (500), without an end while the trigger
        /// is held. The AK-12 (600) reads zero and the MK18 (700) a value above zero, which settles. Here this gun's own copy
        /// of the curves is stretched in time so that each is home when the next round comes; faster guns are left as they are.
        /// </summary>
        private static void FitAutoCurves(RecoilAnimData data, float between)
        {
            var curves = data.recoilCurves;
            curves.autoRotCurve = Fit(curves.autoRotCurve, between);
            curves.autoLocCurve = Fit(curves.autoLocCurve, between);
            data.recoilCurves = curves;

            static VectorCurve Fit(VectorCurve c, float between)
            {
                c.x = FitOne(c.x, between); c.y = FitOne(c.y, between); c.z = FitOne(c.z, between);
                return c;
            }

            static AnimationCurve FitOne(AnimationCurve c, float between)
            {
                if (c == null || c.length < 3) return c;
                var keys = c.keys;
                int peak = -1; float home = 0f;
                for (int i = 1; i < keys.Length && home <= 0f; i++)
                {
                    if (peak < 0) { if (Mathf.Abs(keys[i].value) > 0.5f) peak = i; continue; }
                    if (Mathf.Abs(keys[i].value) < 0.02f) home = keys[i].time;
                    else if (keys[i].value * keys[peak].value < 0f)   // through zero between two keys
                        home = Mathf.Lerp(keys[i - 1].time, keys[i].time, Mathf.InverseLerp(keys[i - 1].value, keys[i].value, 0f));
                }
                if (home <= 0f || between <= home * 1.005f) return c;
                float stretch = between / home;
                for (int i = 0; i < keys.Length; i++)
                {
                    keys[i].time *= stretch; keys[i].inTangent /= stretch; keys[i].outTangent /= stretch;
                }
                return new AnimationCurve(keys) { preWrapMode = c.preWrapMode, postWrapMode = c.postWrapMode };
            }
        }

        private System.Random _recoilRng;
        private float _recoilRoll = 1f;

        /// <summary>
        /// B274 (user 12-16: "the enemy hip recoil, and ads recoil looks way better on killcam .. the players one feel plasticky and
        /// fake", "maybe create a hybrid that feels even more organic"). Kinemation's recoil curves move the gun, for the player and
        /// for the bots alike. Before each round their targets are written anew: the size of this gun, the strength and the lean of
        /// this round (<see cref="ShotFeel"/>), the side the spray goes to, and a roll that mostly, not always, changes sides. In
        /// automatic fire Kinemation runs its curve in a loop of its own; stopping and starting it ties every swing to its round.
        /// </summary>
        private void PlayRecoil(bool aiming)
        {
            if (_recoilAnimation == null || recoilData == null) return;
            var data = _playerRecoilData;
            if (data != null && definition != null)
            {
                _recoilRng ??= new System.Random(LR2Noise.Dice(GetHashCode(), 769));
                float Range(float a, float b) => Mathf.Lerp(a, b, (float)_recoilRng.NextDouble());
                float Middle(Vector2 r) => (r.x + r.y) * 0.5f;
                float Width(Vector4 r) => (Mathf.Abs(r.x) + Mathf.Abs(r.y) + Mathf.Abs(r.z) + Mathf.Abs(r.w)) * 0.25f;
                var k = definition.recoilKick;
                bool first = _sprayIndex <= 1;
                float size = k.GunSize * _feel.strength * (first ? 1.08f : 1f) * GunPull, half = Mathf.Lerp(1f, k.GunSize, 0.5f) * _feel.strength * GunPull;
                float way = Mathf.Clamp(_sprayWeaveNow / 0.6f + Range(-0.7f, 0.7f), -1.2f, 1.2f);
                // up and to the side, turned by the lean of this round; minus is up
                float up = -Middle(recoilData.pitch) * size * Range(0.92f, 1.08f), side = Width(recoilData.yaw) * 1.3f * way * size;
                float a = _feel.lean * 0.6f * Mathf.Deg2Rad;
                float pitch = -(up * Mathf.Cos(a) - side * Mathf.Sin(a)), yaw = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                if (_recoilRng.NextDouble() < 0.75) _recoilRoll = -_recoilRoll;
                float roll = Width(recoilData.roll) * half * _recoilRoll * Range(0.45f, 1.2f);
                float back = Middle(recoilData.kickback) * size * Range(0.9f, 1.1f), rise = Middle(recoilData.kickUp) * size * Range(0.8f, 1.2f);
                float across = Middle(recoilData.kickRight) * size + 0.0016f * way * size;
                data.pitch = new Vector2(pitch, pitch);
                data.yaw = new Vector4(yaw, yaw, yaw, yaw);
                data.roll = new Vector4(roll, roll, roll, roll);
                data.kickback = new Vector2(back, back);
                data.kickUp = new Vector2(rise, rise);
                data.kickRight = new Vector2(across, across);
                data.pushAmount = recoilData.pushAmount * (aiming ? playerPushScale : HipPush) * (first ? 1f : 0.5f) * Mathf.Min(1.6f, Mathf.Sqrt(k.GunSize)) * GunPull;
                if (!first && _fireMode == FireMode.Auto) _recoilAnimation.Stop();
            }
            _recoilAnimation.Play();
        }

        private const float HipPush = 0.6f;       // share of Kinemation's slow push back (5 cm) at the hip

        /// <summary>
        /// B291 (user 12-18: "i dont see any muzzle flash, nor smoke disperse"): every rifle of the pack has its suppressor as the
        /// first barrel choice, and a suppressor hides the flash and the side jets. Live play now starts every gun with the bare
        /// muzzle (since 12-22 every gun but the pistol); the suppressor is still one press away (attachment editing, key 1).
        /// Automated runs keep the old start (<c>-lr2BareMuzzle</c> turns the start of live play on there,
        /// <c>-lr2StartSuppressed</c> gives the old start everywhere).
        /// </summary>
        public static bool StartBare => s_startBare ??= !LR2RunFlags.HasFlag("-lr2StartSuppressed") &&
                                                        (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2BareMuzzle"));
        private static bool? s_startBare;

        /// <summary>
        /// 12-22 (user: "by default make it equip surpressior and the current sound is great"): the pistol starts with its
        /// suppressor on, for everybody who carries it. <c>-lr2PistolBare</c> lets it start like the primary guns, as until 12-22.
        /// </summary>
        public static bool SidearmStartsSuppressed => s_sidearmSuppressed ??= !LR2RunFlags.HasFlag("-lr2PistolBare");
        private static bool? s_sidearmSuppressed;
        private bool _bareStartDone;

        /// <summary>
        /// B290 (user 12-18: "even the current recoil gun pull is too much.... take it down a bit for all guns"): the size of what
        /// the gun does in the hands at a shot (jump back, up, to a side, its turns and the slow push), for every gun. 1 = as it
        /// was until 12-18. It is what is seen only: the climb and the drift of the aim, the spread and where the bullets go do
        /// not read it. <c>-lr2GunPull 1</c> shows the old size.
        /// </summary>
        public static float GunPull => s_gunPull >= 0f ? s_gunPull : s_gunPull = Mathf.Clamp(LR2RunFlags.Number("-lr2GunPull", 0.8f), 0f, 2f);
        private static float s_gunPull = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetGunPull() { s_gunPull = -1f; s_startBare = null; s_sidearmSuppressed = null; }

        /// <summary>Per-gun copy of the Kinemation recoil pattern, so per-weapon and ADS scaling never touch the shared demo asset.</summary>
        private RecoilPatternSettings RuntimePattern()
        {
            if (recoilPatternSettings == null) return null;
            if (_patternRuntime == null)
            {
                _patternRuntime = Instantiate(recoilPatternSettings);
                _patternRuntime.name = recoilPatternSettings.name + " (LR2 runtime)";
                _patternBaseV = recoilPatternSettings.verticalRecoil;
                _patternBaseH = recoilPatternSettings.horizontalRecoil;
                _patternBaseDamping = recoilPatternSettings.damping;
                if (LR2RecoilKickMotion.Enabled)
                {
                    // B251: at 17 per second five rounds ran together into one smooth climb; now each round is a step
                    _patternRuntime.verticalSmoothing = 42f;
                    _patternRuntime.horizontalSmoothing = 34f;
                }
            }
            ScalePatternForShot(false);
            return _patternRuntime;
        }

        /// <summary>Per-shot climb = demo pattern x weapon scale x (ADS multiplier while aiming). Read by RecoilPattern.OnFireStart.</summary>
        private void ScalePatternForShot(bool aiming, bool shot = false, float extraScale = 1f)
        {
            if (_patternRuntime == null) return;
            float v = (definition != null ? definition.recoilPatternScale : 1f) * extraScale;
            float h = (definition != null ? definition.recoilPatternHorizontalScale : 1f) * extraScale;
            float ads = aiming && definition != null ? definition.adsRecoilMultiplier : 1f;
            bool strong = LR2RecoilKickMotion.Enabled && definition != null;   // B251
            if (!shot)
            {
                _patternRuntime.verticalRecoil = _patternBaseV * (v * ads * (strong ? HipClimbV2 : 1f));
                _patternRuntime.horizontalRecoil = _patternBaseH * (h * ads);
                return;
            }
            if (Time.time - _lastShotAt > SprayResetSeconds) _sprayIndex = 0;
            int i = _sprayIndex++;
            _lastShotAt = Time.time;
            DrawFeel(i == 0);
            float ramp = i < 4 ? 1f : Mathf.Lerp(1f, 0.78f, Mathf.Clamp01((i - 4) / 11f));
            float vv = (_patternBaseV.x + _patternBaseV.y) * 0.5f * ramp * v * ads;
            float hMid = (_patternBaseH.x + _patternBaseH.y) * 0.5f;
            float hHalf = Mathf.Abs(_patternBaseH.y - _patternBaseH.x) * 0.5f;
            float jitter = i >= 3 ? (Mathf.PerlinNoise(SpraySeed, i * 0.37f) - 0.5f) * 0.2f : 0f; // at most +-10 % of the range
            _sprayWeaveNow = _variety != null && strong ? _variety.Weave(SprayWeave, i) : SprayWeave[i % SprayWeave.Length] + jitter;
            float hv = (hMid + hHalf * _sprayWeaveNow) * h * ads;
            if (strong)
            {
                // B251: degrees per shot come from the gun's own numbers while aiming; from the hip the old climb, steeper.
                // The first round of a spray jumps most, as the shooter has not leaned into the gun yet.
                var k = definition.recoilKick;
                float shape = i == 0 ? k.first : i < 4 ? 1f : Mathf.Lerp(1f, 0.82f, Mathf.Clamp01((i - 4) / 11f));
                if (aiming)
                {
                    vv = -k.climb * shape * extraScale;
                    hv = hMid * h * ads + k.drift * _sprayWeaveNow / 0.6f * extraScale;
                }
                else
                {
                    vv = k.hipClimb > 0f
                        ? -k.hipClimb * shape * extraScale
                        : (_patternBaseV.x + _patternBaseV.y) * 0.5f * v * HipClimbV2 * (i == 0 ? Mathf.Lerp(1f, k.first, 0.5f) : shape);
                    hv *= 1.25f;   // hud28: was 1.5 ("way too much horizontal recoil"); the hip climb's extra is 1.25 too
                }
                if (_variety != null) vv *= _variety.Climb(i);      // B265
            }
            _patternRuntime.verticalRecoil = new Vector2(vv, vv);   // equal ends: Kinemation's Random.Range returns that value
            _patternRuntime.horizontalRecoil = new Vector2(hv, hv);
        }

        /// <summary>The side curve and the feel of the next round for guns without a Kinemation pattern and for replayed shots.</summary>
        private void WeaveWithoutPattern()
        {
            if (Time.time - _lastShotAt > SprayResetSeconds) _sprayIndex = 0;
            int i = _sprayIndex++;
            DrawFeel(i == 0);
            _sprayWeaveNow = _variety != null && LR2RecoilKickMotion.Enabled ? _variety.Weave(SprayWeave, i) : SprayWeave[i % SprayWeave.Length];
            _lastShotAt = Time.time;
        }

        /// <summary>Index of the next shot in the current spray (QA).</summary>
        public int SprayIndex => _sprayIndex;

        /// <summary>Current per-shot vertical climb range in degrees (QA).</summary>
        public Vector2 PatternVerticalPerShot => _patternRuntime != null ? _patternRuntime.verticalRecoil : Vector2.zero;
        public Vector2 PatternHorizontalPerShot => _patternRuntime != null ? _patternRuntime.horizontalRecoil : Vector2.zero;
        /// <summary>What was special about the last round (B265), for the match log.</summary>
        public ShotFeel LastShotFeel => _feel;

        private void StopRecoil()
        {
            if (!_recoilActive) return;
            _recoilActive = false;
            if (_recoilAnimation != null) _recoilAnimation.Stop();
            if (_recoilPattern != null) _recoilPattern.OnFireEnd();
        }

        // ------------------------------------------------------------------ B320: network modes
        /// <summary>
        /// Who decides this gun's shots. Local: this PC (single player, the host's own gun, server bots, and a remote
        /// player's gun on the server when weapon prediction is off). Predicted: the owner's client fires at once and reports
        /// each shot to the server. Suppressed: the owner's client with weapon prediction off; the trigger does not fire
        /// here, the server's answer does. Puppet: a copy of someone else's gun; it only shows what it is told.
        /// </summary>
        public enum NetGunMode { Local, Predicted, Suppressed, Puppet }
        public NetGunMode NetMode;
        /// <summary>Suppressed mode: play flash, sound and kick at once while the server decides (latency concealment).</summary>
        public static bool NetConcealEffects;
        /// <summary>Predicted mode: raised for every round (gun, pellet index, pellet count, origin, direction, local result).</summary>
        public static Action<LR2Firearm, int, int, Vector3, Vector3, ShotResult> NetShotFired;
        /// <summary>Server, weapon prediction off: the aim the owner's client sent with its command replaces the server's own.</summary>
        public bool NetAimOverride;
        public Vector3 NetAimOrigin, NetAimDirection;

        /// <summary>
        /// A shot that was decided elsewhere, or by the server for a client's report. It traces (damage is applied only
        /// where this PC has the authority), plays the effects and raises the game events, without touching ammunition.
        /// </summary>
        public ShotResult NetShot(Vector3 origin, Vector3 direction, bool suppressed, bool aiming, bool effects, bool tracer, bool raise)
        {
            var owner = Owner;
            var combatant = owner != null ? owner.Combatant : null;
            // 12-22: the other PCs do not get the attachment key, so the shot tells their copy of the gun what is on its muzzle
            if (NetMode == NetGunMode.Puppet && suppressed != IsSuppressed) SetSuppressor(suppressed);
            ShotResult shot;
            if (_special != null && _special.FiresOwnShot)
            {
                // B429: no bullet. The host fires the arc or the shell; a client only shows the arc (the shell comes by its own message)
                shot = new ShotResult { endPoint = origin + direction * (definition != null ? Mathf.Min(definition.maxRange, 30f) : 14f) };
                if (!Health.NetClient && _special.ExecuteCustomShot(origin, direction, out Vector3 ownEnd)) shot.endPoint = ownEnd;
                else if (Health.NetClient) { if (Physics.Raycast(origin, direction, out var far, definition.maxRange, LR2.Core.LR2Layers.BulletMask, QueryTriggerInteraction.Ignore)) shot.endPoint = far.point; }
            }
            else shot = Ballistics.Fire(combatant, definition, origin, direction, Muzzle.position, tracer, gameObject, Muzzle, suppressed);
            if (_special != null && !(_special.FiresOwnShot && !Health.NetClient))
            {
                _special.NotifyShot(origin, shot.endPoint, FriendlyBeam(combatant));
            }
            if (effects)
            {
                bool firstPerson = owner != null && owner.IsViewedFirstPerson;
                PlayReplayShotEffects(shot.endPoint, true, suppressed, aiming, firstPerson, false);
            }
            if (!raise) return shot;
            _lastShotTime = Time.time;
            if (combatant != null)
            {
                combatant.stats.shotsFired++;
                if (!suppressed) combatant.LastLoudShotTime = Time.time;
            }
            if (owner != null && owner.Health != null) owner.Health.CancelSpawnProtection();
            float radius = (definition != null ? definition.audibleRadius : 60f) * (suppressed ? 0.35f : 1f);
            GameEvents.RaiseShotFired(new ShotEvent
            {
                shooter = combatant, origin = origin, direction = direction, endPoint = shot.endPoint, hasEndPoint = true,
                audibleRadius = radius, suppressed = suppressed, aiming = aiming, indoors = _indoors,
                weaponName = definition != null ? definition.shortName : DisplayName,
                audioProfile = definition != null ? definition.audio : null,
                // the cone was drawn by the PC that fired, so it is not known here (NaN); this round is the direction given
                roundDirection = direction, spreadDeg = float.NaN, pellets = definition != null ? Mathf.Max(1, definition.pellets) : 1
            });
            GameEvents.RaiseNoise(combatant, Muzzle.position, radius, NoiseType.Gunshot);
            Fired?.Invoke();
            return shot;
        }

        /// <summary>The laser's colour goes by the same rule as the tracers: the side of the player or of the man watched.</summary>
        private bool FriendlyBeam(Combatant shooter)
        {
            if (shooter == null || shooter.IsLocalPlayer || (Owner != null && Owner.IsViewedFirstPerson)) return true;
            Combatant side = Combatant.FindLocalPlayer();
            if (side == null) side = LR2.Game.SpectatorCamera.Target;
            return side != null ? !LR2.Combat.TeamUtil.AreHostile(side, shooter) : shooter.Team == TeamId.Alpha;
        }

        /// <summary>Puppet: starts the reload animation whatever the local count says (the owner's PC decided it).</summary>
        public void NetReload()
        {
            if (IsReloading || Owner == null) return;
            if (AmmoInMagazine >= ReloadCapacity) AmmoInMagazine = Mathf.Max(0, ReloadCapacity - 1);
            if (ReserveAmmo <= 0) ReserveAmmo = MagazineSize;
            Owner.RequestReload();
        }

        /// <summary>Sets both counts from the PC that owns them.</summary>
        public void NetSetAmmo(int magazine, int reserve)
        {
            if (AmmoInMagazine == magazine && ReserveAmmo == reserve) return;
            AmmoInMagazine = Mathf.Clamp(magazine, 0, Mathf.Max(MagazineSize, ReloadCapacity));
            ReserveAmmo = Mathf.Max(0, reserve);
            AmmoChanged?.Invoke();
        }

        public override void Tick(float deltaTime)
        {
            if (_adsSnapRestoreFrame > 0 && Time.frameCount >= _adsSnapRestoreFrame && _runtimeAdsSettings != null)
            {
                _adsSnapRestoreFrame = 0;
                _runtimeAdsSettings.aimingSpeed = 1f / AdsTransitionTime;
            }
            UpdateScopeCameras();
            UpdateSightPivot();
            if (_return != null)
            {
                _return.frame = Time.frameCount;
                // the trigger is held: the hands are on their way back from the moment the clip is out, not only after the reload
                _return.hurry = _triggerHeld && (!IsReloading || HurriesHome && _clipOut);
                _return.HurryRate = HurriesHome ? 2.8f : 1.6f;
                // A trigger pulled in the last moments of a reload finds no time to bring the hands home (13 to 20 degrees and 6 to 10 cm
                // off at the first round). So they are home by the end of every reload, trigger or not.
                _return.pace = HurriesHome && IsReloading && _clipOut
                    ? Mathf.Clamp(_return.SecondsLeft / Mathf.Max(0.03f, (_reloadEndAt - ReloadProgress) * _reloadDuration), 1f, 2.8f) : 1f;
                if (_cameraLetGoAt >= 0f && _cameraReload != null && _cameraReload.scale > 0f) FadeCameraReload();
            }
            if (definition != null) _bloom = Mathf.Max(0f, _bloom - definition.bloomRecovery * deltaTime);
            // B47: hold the climb for 0.10 s after the last shot, then recover at the pattern's own rate (damping 5: 80 % in ~0.32 s)
            if (_patternRuntime != null) _patternRuntime.damping = Time.time - _lastShotAt < RecoveryHoldSeconds ? 0f : _patternBaseDamping;
            if (IsReloading) UpdateReload();
            if (_throwTimes != null) UpdateThrowSnap();

            if (_special != null)
            {
                bool specCanShoot = Owner != null && !IsReloading && Time.time >= _equipReadyAt && Owner.CanShootNow;
                _special.TickSpecial(deltaTime, _triggerHeld && NetMode != NetGunMode.Puppet, specCanShoot);
                // one round in the chamber: the next goes in by itself after the shot, not by a second pull two seconds later
                if (_special.Kind == LR2.Weapons.Special.SpecialWeaponKind.RailRifle && AmmoInMagazine <= 0 && ReserveAmmo > 0
                    && NetMode != NetGunMode.Puppet && specCanShoot && Time.time - _lastShotTime > 0.45f)
                    Owner.RequestReload();
                // an empty weapon from a case is thrown away, after the last shot has been seen
                if (_special.IsLimitedPickup && AmmoInMagazine <= 0 && ReserveAmmo <= 0 && Owner != null)
                {
                    _emptyFor += deltaTime;
                    if (_emptyFor > 0.45f) { _emptyFor = 0f; Owner.ClearPickupWeapon(true); return; }
                }
                else _emptyFor = 0f;
            }
            bool railFireReady = _special != null && _special.Kind == LR2.Weapons.Special.SpecialWeaponKind.RailRifle && _special.CanFireSpecial;
            bool wantsShot = railFireReady || (_triggerHeld && (_fireMode == FireMode.Auto || (_fireMode == FireMode.Semi && !_shotThisPress) ||
                                              (_fireMode == FireMode.Burst && _burstRemaining > 0)));
            if (NetMode == NetGunMode.Puppet) wantsShot = false; // B320: a copy never fires by itself
            if (wantsShot && Time.time >= _nextShotTime)
            {
                if (CanFire && NetMode == NetGunMode.Suppressed)
                {
                    // B320: the server fires this round from the command; here only the effects, if concealment is on
                    if (NetConcealEffects)
                    {
                        AmmoInMagazine--;
                        bool fp = Owner != null && Owner.IsViewedFirstPerson;
                        PlayReplayShotEffects(Vector3.zero, false, IsSuppressed, Owner != null && Owner.IsAiming, fp, false);
                        _recoilActive = true;   // letting go of the trigger stops it, as after a shot fired here
                        AmmoChanged?.Invoke();
                    }
                    _shotThisPress = true;
                    if (_fireMode == FireMode.Burst) _burstRemaining--;
                    _nextShotTime = Time.time + (definition != null ? definition.SecondsBetweenShots : 0.1f);
                }
                else if (CanFire)
                {
                    Shoot();
                    _shotThisPress = true;
                    if (_fireMode == FireMode.Burst) _burstRemaining--;
                    _nextShotTime = Time.time + (definition != null ? definition.SecondsBetweenShots : 0.1f);
                }
                else if (AmmoInMagazine <= 0 && !IsReloading && !_dryFiredThisPress && Owner != null && Owner.CanShootNow)
                {
                    _dryFiredThisPress = true;
                    if (definition != null && definition.audio != null) PlayHandling(definition.audio.dryFire);
                    DryFired?.Invoke();
                    _weight?.DryFire();
                    StopRecoil();
                    if (ReserveAmmo > 0) Owner.RequestReload(); // CoD auto-reload on empty
                }
            }

            // Semi/burst: release recoil after one cycle like the Kinemation demo.
            if (_recoilActive && (!_triggerHeld || _fireMode != FireMode.Auto) && Time.time >= _nextShotTime) StopRecoil();

            // a marksman rifle goes on counting after a change of magazine (its ten rounds are few)
            if (definition != null && definition.heatPause > 0f && IsReloading) _lastHeatShotTime += deltaTime;
            if (_consecutiveHeatShots > 0 && Time.time - _lastHeatShotTime > HeatPause)
                _consecutiveHeatShots = 0;

            if (_barrelHeat > 0f && Time.time - _lastShotTime > 0.30f)
            {
                _barrelHeat = Mathf.MoveTowards(_barrelHeat, 0f, deltaTime * 0.13f);
            }
            if (_barrelHeat <= 0.001f)
            {
                _barrelHeat = 0f;
                _heatFxUnlocked = false;
                _consecutiveHeatShots = 0;
            }
            UpdateBarrelHeatFX();
            UpdateKick(deltaTime);
        }

        private void Shoot()
        {
            long stage = LR2.Core.LR2HitchLog.Begin;
            if (_pendingEmptyAt > 0f) ResetWeaponAnimatorToRest("weapon animator bound (shot while settling)");
            EnsureHeatFX();
            if (Time.time - _lastHeatShotTime > HeatPause)
                _consecutiveHeatShots = 0;
            _lastHeatShotTime = Time.time;
            _consecutiveHeatShots++;
            int redAfter = definition != null ? definition.glowAfterShots : 0;
            if (_consecutiveHeatShots >= (_gunFx == null ? 20 : redAfter > 0 ? Mathf.Min(redAfter, heatUnlockShots) : heatUnlockShots)) _heatFxUnlocked = true;
            _barrelHeat = Mathf.Clamp01(_barrelHeat + (definition != null && definition.heatPerShot > 0f ? definition.heatPerShot : 0.042f));
            // B265: a gun with a number of its own glows with that round whatever the pace, as a rifle does after its twentieth
            if (redAfter > 0 && _consecutiveHeatShots >= redAfter) _barrelHeat = Mathf.Max(_barrelHeat, 0.84f);
            if (_heatFxUnlocked && _gunFx == null && _barrelSmoke != null &&
                (_consecutiveHeatShots == 20 || _consecutiveHeatShots % 3 == 0))
                _barrelSmoke.Emit(1);
            UpdateBarrelHeatFX();
            AmmoInMagazine--;
            _shotCounter++;
            var owner = Owner;
            var combatant = owner.Combatant;
            Vector3 origin = owner.AimOrigin;
            Vector3 aimDir = owner.AimDirection;
            if (NetAimOverride) { origin = NetAimOrigin; aimDir = NetAimDirection; } // B320
            float spread = CurrentSpread;
            int pellets = definition != null ? Mathf.Max(1, definition.pellets) : 1;
            // user 12-20: "All bullets should be tracers": every round of the player, the bots and the other players, and every
            // pellet of a gun that fires several (the network host already drew one per pellet); WeaponDefinition.tracerEvery
            // and botTracerEvery are no longer read
            const bool tracer = true;

            LR2.Core.LR2HitchLog.Took("shot heat", stage);
            stage = LR2.Core.LR2HitchLog.Begin;
            Vector3 firstEnd = Vector3.zero;
            Vector3 firstDir = aimDir;
            bool haveEnd = false;
            if (_special != null && _special.ExecuteCustomShot(origin, aimDir, out Vector3 customEnd))
            {
                firstEnd = customEnd;
                haveEnd = true;
                // the host fires the shell or the arc of a client's gun from this report
                if (NetMode == NetGunMode.Predicted) NetShotFired?.Invoke(this, 0, 1, origin, aimDir, new ShotResult { endPoint = customEnd });
            }
            else
            {
                for (int i = 0; i < pellets; i++)
                {
                    Vector3 dir = LR2Math.RandomInCone(aimDir, spread);
                    var shot = Ballistics.Fire(combatant, definition, origin, dir, Muzzle.position, tracer, gameObject, Muzzle, IsSuppressed);
                    if (i == 0) { firstEnd = shot.endPoint; haveEnd = true; firstDir = dir; }
                    if (NetMode == NetGunMode.Predicted) NetShotFired?.Invoke(this, i, pellets, origin, dir, shot);
                }
                if (_special != null && haveEnd)
                {
                    _special.NotifyShot(origin, firstEnd, FriendlyBeam(combatant));
                }
            }

            if (definition != null) _bloom = Mathf.Min(definition.maxBloom, _bloom + definition.bloomPerShot);

            LR2.Core.LR2HitchLog.Took("shot bullet", stage);
            stage = LR2.Core.LR2HitchLog.Begin;
            // Visuals / Kinemation
            if (muzzleFlash != null)
            {
                float flashAds = owner.IsLocalPlayer || (LR2.Core.LR2Tweaks.On("EyeViewSounds") && owner.IsViewedFirstPerson) ? AdsEased : 0f; // B242: smaller flash and light in the sight
                PlaceFlash();
                if (!_suppressorFitted) muzzleFlash.Play(flashAds); // B136: a fitted suppressor hides the flash
                else muzzleFlash.PlaySuppressed(flashAds);          // B242: v2 shows a small dim pop; the old look shows nothing
                // 12-19 (user: BF6's muzzle flash lights the player orange): the shooter's own gun and hands, seen from their eyes
                if (owner.IsViewedFirstPerson) LR2ShooterGlow.Shot(owner, Muzzle, transform, muzzleFlash.LastShare, AdsEased);
            }
            LR2WallDust.Muzzle(LR2Anim.ReadyPose ? SoundAt() : Muzzle.position, Muzzle.forward, _suppressorFitted);     // B290
            if (_gunParts != null) _gunParts.OnShot();
            TriggerShotAt = Time.time;
            if (shellEjector != null && definition != null && definition.audio != null)
                shellEjector.Eject(owner.Movement != null ? owner.Movement.Velocity : Vector3.zero, definition.audio.shellCasings);
            if (_weaponAnimator != null)
            {
                _weaponAnimator.speed = 1f;
                _weaponAnimator.Play("Fire", 0, 0f);
            }
            // Bots take the same recoil as the player (fair fights, and the human-likeness study compares like with like).
            // BotController pulls a climbing burst back down; errors above ~4 deg get its full correction.
            bool body = LR2BodyMotion.Enabled;
            if (body)
            {
                // B274: first what is special about this round, then everything that moves with it
                if (_recoilPattern != null) { ScalePatternForShot(owner.IsAiming, true); _recoilPattern.OnFireStart(); }
                else WeaveWithoutPattern();
            }
            if (_cameraController != null) _cameraController.PlayCameraShake(ShotCameraShake(owner.IsAiming));
            if (fireClip != null && _playables != null) _playables.PlayAnimation(fireClip);
            if (body) PlayRecoil(owner.IsAiming);
            else if (_recoilAnimation != null && recoilData != null) _recoilAnimation.Play();
            if (body) { }
            else if (_recoilPattern != null)
            {
                ScalePatternForShot(owner.IsAiming, true);
                _recoilPattern.OnFireStart();
            }
            else
            {
                // guns without a Kinemation pattern (MK23) still follow the spray weave for the view kick below
                WeaveWithoutPattern();
            }
            _recoilActive = true;

            if (definition != null)
            {
                Vector2 kick = definition.cameraKick * (owner.IsAiming ? definition.adsKickMultiplier : 1f);
                if (LR2RecoilKickMotion.Enabled)
                    kick = new Vector2(1f, 0.45f) * (definition.recoilKick.punch * (owner.IsAiming ? 1f : 1.3f) * _feel.strength);   // B251, B265
                owner.AddViewKick(new Vector2(kick.y * Mathf.Clamp(_sprayWeaveNow * 2f, -1f, 1f), -kick.x)); // B47: side follows the weave
            }

            if (!body) StartKick();
            else if (definition != null && owner.Body != null) owner.Body.Shot(definition.recoilKick, _feel, Mathf.Clamp(_sprayWeaveNow / 0.6f, -1f, 1f), owner.IsAiming);

            LR2.Core.LR2HitchLog.Took("shot look", stage);
            stage = LR2.Core.LR2HitchLog.Begin;
            PlayShotAudio();
            LR2.Core.LR2HitchLog.Took("shot sound", stage);
            stage = LR2.Core.LR2HitchLog.Begin;
            _lastShotTime = Time.time;

            // Gameplay events
            bool suppressed = IsSuppressed;
            if (combatant != null)
            {
                combatant.stats.shotsFired++;
                if (!suppressed) combatant.LastLoudShotTime = Time.time;
            }
            if (owner.Health != null) owner.Health.CancelSpawnProtection();
            float radius = (definition != null ? definition.audibleRadius : 60f) * (_suppressorFitted ? 0.35f : 1f);
            GameEvents.RaiseShotFired(new ShotEvent
            {
                shooter = combatant,
                origin = origin,
                direction = aimDir,
                endPoint = firstEnd,
                hasEndPoint = haveEnd,
                audibleRadius = radius,
                suppressed = suppressed,
                aiming = owner.IsAiming,
                indoors = _indoors,
                weaponName = definition != null ? definition.shortName : DisplayName,
                audioProfile = definition != null ? definition.audio : null,
                // for the match log: the cone this round was drawn from (read before this shot's bloom was added)
                roundDirection = firstDir,
                spreadDeg = spread,
                pellets = pellets
            });
            GameEvents.RaiseNoise(combatant, Muzzle.position, radius, NoiseType.Gunshot);
            Fired?.Invoke();
            AmmoChanged?.Invoke();
            LR2.Core.LR2HitchLog.Took("shot told", stage);
        }

        public void SetReplayAmmo(int mag)
        {
            AmmoInMagazine = Mathf.Clamp(mag, 0, MagazineSize);
            AmmoChanged?.Invoke();
        }

        public void PlayReplayShotEffects(Vector3 endPoint, bool hasEndPoint, bool suppressed, bool aiming, bool firstPerson, bool tracer = true)
        {
            _shownShotAt = Time.time;
            Vector3 mPos = Muzzle.position;
            Vector3 targetEnd = hasEndPoint ? endPoint : mPos + (Owner != null ? Owner.AimDirection : transform.forward) * 45f;
            if (tracer) TracerSystem.Spawn(mPos, targetEnd, Owner != null && Owner.Combatant != null ? Owner.Combatant.Team == TeamId.Alpha : (bool?)null, Muzzle,
                BulletPath.For(definition, suppressed), firstPerson);
            if (muzzleFlash != null)
            {
                PlaceFlash();
                if (!suppressed) muzzleFlash.Play(aiming && firstPerson ? 1f : 0f);
                else muzzleFlash.PlaySuppressed(aiming && firstPerson ? 1f : 0f);
                if (firstPerson && Owner != null) LR2ShooterGlow.Shot(Owner, Muzzle, transform, muzzleFlash.LastShare, aiming ? 1f : 0f);
            }
            LR2WallDust.Muzzle(LR2Anim.ReadyPose ? SoundAt() : mPos, Muzzle.forward, suppressed);
            if (_gunParts != null) _gunParts.OnShot();
            TriggerShotAt = Time.time;
            if (shellEjector != null && definition != null && definition.audio != null)
                shellEjector.Eject(Owner != null && Owner.Movement != null ? Owner.Movement.Velocity : Vector3.zero, definition.audio.shellCasings);
            if (_weaponAnimator != null) { _weaponAnimator.speed = 1f; _weaponAnimator.Play("Fire", 0, 0f); }
            bool body = LR2BodyMotion.Enabled;
            if (body) WeaveWithoutPattern();
            if ((firstPerson || body) && _cameraController != null && cameraShake != null) _cameraController.PlayCameraShake(ShotCameraShake(aiming, true));
            if (fireClip != null && _playables != null) _playables.PlayAnimation(fireClip);
            if (body)
            {
                PlayRecoil(aiming);
                if (definition != null && Owner != null && Owner.Body != null) Owner.Body.Shot(definition.recoilKick, _feel, Mathf.Clamp(_sprayWeaveNow / 0.6f, -1f, 1f), aiming);
            }
            else if (_recoilAnimation != null && recoilData != null) _recoilAnimation.Play();
            if (firstPerson && !body)
            {
                // B251: the recorded view already has the climb; the kick of the gun is played again
                WeaveWithoutPattern();
                StartKick();
            }
            if (definition != null && definition.audio != null)
            {
                Vector3 from = SoundAt();
                PlayWeaponShotAudio(definition.audio, from, firstPerson && (Owner == null || Owner.IsHeardFirstPerson), suppressed, aiming, LR2Audio.IsIndoors(from), true, 0f, _shotCounter++, false);
            }
        }

        /// <summary>Where a shot sounds from: the muzzle, or the near side of the wall it is in. A gun held level against a wall
        /// (LR2GunAtWall) would take the sound of the room behind it.</summary>
        private Vector3 SoundAt()
        {
            Vector3 pos = Muzzle.position, ahead = transform.forward;
            if (LR2GunAtWall.Enabled && Physics.Linecast(transform.position - ahead * LR2WallTuck.Behind, pos, out var wall, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                pos = wall.point - ahead * 0.05f;
            return pos;
        }

        private Vector3 _flashLocal;
        private bool _flashKept;

        /// <summary>A muzzle that is in a wall flashes on the near side of it, where the sound comes from.</summary>
        private void PlaceFlash()
        {
            if (!LR2Anim.ReadyPose) return;
            var flash = muzzleFlash.transform;
            if (!_flashKept) { _flashLocal = flash.localPosition; _flashKept = true; }
            flash.localPosition = _flashLocal;
            Vector3 from = SoundAt();
            if (from != Muzzle.position) flash.position = from;
        }

        private void PlayShotAudio()
        {
            if (definition == null || definition.audio == null) return;
            var a = definition.audio;
            Vector3 pos = SoundAt();
            var combatant = Owner != null ? Owner.Combatant : null;
            _indoors = LR2GunAudio.GetShooterIndoors(GetHashCode(), pos);
            float overheat = Mathf.Clamp01((_barrelHeat - 0.30f) / 0.70f);
            bool firstPerson = Owner != null ? Owner.IsHeardFirstPerson : (combatant != null && combatant.IsLocalPlayer);
            bool aiming = Owner != null && Owner.IsAiming;
            bool firstShot = Time.time - _lastShotTime > 0.35f;
            LR2GunAudio.PlayWeaponShotAudio(a, pos, firstPerson, _suppressorFitted, aiming, _indoors, firstShot, overheat, _shotCounter, _triggerHeld, AmmoInMagazine, MagazineSize);
        }

        /// <summary>
        /// B143 / B241: Shared weapon audio routing delegated to LR2GunAudio so 1P, 3P, and Killcam replay
        /// share per-shot layering, space-aware tails, and HDR loudness control.
        /// </summary>
        public static void PlayWeaponShotAudio(
            WeaponAudioProfile a, Vector3 pos, bool firstPerson, bool suppressed, bool aiming,
            bool indoors, bool firstShot, float overheat, int shotCounter, bool triggerHeld)
        {
            LR2GunAudio.PlayWeaponShotAudio(a, pos, firstPerson, suppressed, aiming, indoors, firstShot, overheat, shotCounter, triggerHeld);
        }

        private void EnsureHeatFX()
        {
            if (_gunFx == null && _barrelSmoke == null) BuildOldBarrelSmoke();
            if ((_gunFx == null || !_gunFx.HasGlow) && _barrelGlowRenderer == null) BuildOldMuzzleGlow();
            _heatFxBuilt = true;
        }

        /// <summary>The smoke from before B242, only when the new effects are off (scripted runs). With them a gun makes no smoke.</summary>
        private void BuildOldBarrelSmoke()
        {
            Transform m = Muzzle;

            // Sparse, soft masked wisps replace the opaque quads that read as blocks.
            var smokeGo = new GameObject("BarrelHeatSmoke");
            smokeGo.transform.SetParent(m, false);
            _barrelSmoke = smokeGo.AddComponent<ParticleSystem>();
            var main = _barrelSmoke.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.40f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.045f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.022f, 0.045f);
            main.startColor = new Color(0.76f, 0.78f, 0.82f, 0.20f);
            main.gravityModifier = -0.025f * LR2World.BuoyancyScale;
            main.maxParticles = 8;
            var shape = _barrelSmoke.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 5f;
            shape.radius = 0.004f;
            var sol = _barrelSmoke.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.35f, 1f, 1.6f));
            var colorLife = _barrelSmoke.colorOverLifetime;
            colorLife.enabled = true;
            var alpha = new Gradient();
            alpha.SetKeys(
                new[] { new GradientColorKey(new Color(0.82f, 0.84f, 0.88f), 0f), new GradientColorKey(new Color(0.75f, 0.77f, 0.81f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.26f, 0.18f), new GradientAlphaKey(0f, 1f) });
            colorLife.color = new ParticleSystem.MinMaxGradient(alpha);
            var noise = _barrelSmoke.noise;
            noise.enabled = true;
            noise.strength = 0.035f;
            noise.frequency = 0.8f;
            noise.scrollSpeed = 0.15f;
            var pr = smokeGo.GetComponent<ParticleSystemRenderer>();
            var fxLib = LR2.FX.LR2FxLibrary.Instance;
            if (pr != null && fxLib != null && fxLib.barrelSmoke != null)
            {
                // D60: library material (built into the player): the runtime HDRP/Unlit smoke was an opaque box in builds
                pr.sharedMaterial = fxLib.barrelSmoke;
                LR2.FX.LR2FxLibrary.ApplyFlipbook(_barrelSmoke, fxLib.barrelSmokeTiles);
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
                pr.renderMode = ParticleSystemRenderMode.Billboard;
                pr.alignment = ParticleSystemRenderSpace.View;
            }
            else if (pr != null)
            {
                Shader sh = Shader.Find("HDRP/Unlit");
                if (sh != null)
                {
                    var smat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, name = "LR2 Soft Thermal Smoke" };
                    if (smat.HasProperty("_UnlitColorMap")) smat.SetTexture("_UnlitColorMap", CreateSoftSmokeTexture());
                    if (smat.HasProperty("_UnlitColor")) smat.SetColor("_UnlitColor", Color.white);
                    if (smat.HasProperty("_SurfaceType")) smat.SetFloat("_SurfaceType", 1f);
                    if (smat.HasProperty("_BlendMode")) smat.SetFloat("_BlendMode", 0f);
                    HDMaterial.ValidateMaterial(smat);
                    _barrelSmokeMaterial = smat;
                    pr.sharedMaterial = smat;
                }
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
                pr.renderMode = ParticleSystemRenderMode.Billboard;
                pr.alignment = ParticleSystemRenderSpace.View;
            }
            _barrelSmokeEmission = _barrelSmoke.emission;
            _barrelSmokeEmission.rateOverTime = 0f;
            _barrelSmoke.Play();
        }

        /// <summary>The red billboard from before B242, only when the new heat glow is off.</summary>
        private void BuildOldMuzzleGlow()
        {
            var fxLib = LR2.FX.LR2FxLibrary.Instance;
            // Diffuse red billboard at the muzzle; no sleeve mesh covers the gun.
            var glowGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glowGo.name = "MuzzleHeatGlow";
            var col = glowGo.GetComponent<Collider>();
            if (col != null) Destroy(col);
            glowGo.transform.SetParent(Muzzle, false);
            glowGo.transform.localPosition = Vector3.back * 0.018f;
            glowGo.transform.localScale = new Vector3(0.075f, 0.075f, 1f);
            _barrelGlowRenderer = glowGo.GetComponent<Renderer>();
            if (_barrelGlowRenderer != null && fxLib != null && fxLib.muzzleHeat != null)
            {
                // D60: per-gun copy of the library material (its colour follows the barrel heat)
                _barrelGlowMat = new Material(fxLib.muzzleHeat) { hideFlags = HideFlags.HideAndDontSave, name = "LR2 Diffuse Muzzle Heat" };
                _barrelGlowRenderer.sharedMaterial = _barrelGlowMat;
                _barrelGlowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _barrelGlowRenderer.receiveShadows = false;
                _barrelGlowRenderer.enabled = false;
            }
            else if (_barrelGlowRenderer != null)
            {
                Shader sh = Shader.Find("HDRP/Unlit");
                if (sh != null)
                {
                    _barrelGlowMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave, name = "LR2 Diffuse Muzzle Heat" };
                    if (_barrelGlowMat.HasProperty("_UnlitColorMap")) _barrelGlowMat.SetTexture("_UnlitColorMap", CreateGlowTexture());
                    if (_barrelGlowMat.HasProperty("_SurfaceType")) _barrelGlowMat.SetFloat("_SurfaceType", 1f);
                    if (_barrelGlowMat.HasProperty("_BlendMode")) _barrelGlowMat.SetFloat("_BlendMode", 0f);
                    HDMaterial.ValidateMaterial(_barrelGlowMat);
                    _barrelGlowRenderer.sharedMaterial = _barrelGlowMat;
                }
                _barrelGlowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _barrelGlowRenderer.receiveShadows = false;
                _barrelGlowRenderer.enabled = false;
            }
        }

        private void UpdateBarrelHeatFX()
        {
            if (!_heatFxBuilt) return;
            float glowT = _heatFxUnlocked ? Mathf.Clamp01(_barrelHeat) : 0f;
            bool glowActive = glowT > 0.025f;
            if (_barrelGlowRenderer != null)
            {
                bool oldGlow = glowActive && (_gunFx == null || !_gunFx.HasGlow);
                _barrelGlowRenderer.enabled = oldGlow;
                Camera view = oldGlow ? Camera.main : null;
                if (view != null)
                    _barrelGlowRenderer.transform.rotation = Quaternion.LookRotation(
                        view.transform.position - _barrelGlowRenderer.transform.position, view.transform.up);
                if (oldGlow && _barrelGlowMat != null)
                {
                    float intensity = Mathf.Lerp(0.04f, 0.22f, glowT);
                    LR2.FX.LR2FxLibrary.SetTint(_barrelGlowMat, new Color(1f, 0.12f, 0.015f, intensity));
                    if (_barrelGlowMat.HasProperty("_EmissiveColor"))
                        _barrelGlowMat.SetColor("_EmissiveColor", new Color(0.8f, 0.07f, 0.008f, 1f) * (glowT * 0.35f));
                }
            }
        }

        public void ClearBarrelHeat()
        {
            _barrelHeat = 0f;
            _consecutiveHeatShots = 0;
            _lastHeatShotTime = -10f;
            _heatFxUnlocked = false;
            if (_barrelSmoke != null) _barrelSmoke.Clear(true);
            if (_gunFx != null) _gunFx.ResetFx();
            UpdateBarrelHeatFX();
        }

        private static Texture2D _softSmokeTexture;
        private static Texture2D CreateSoftSmokeTexture()
        {
            if (_softSmokeTexture != null) return _softSmokeTexture;
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "LR2 Soft Thermal Smoke Mask", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = ((x + 0.5f) / size) * 2f - 1f;
                float v = ((y + 0.5f) / size) * 2f - 1f;
                float edge = Mathf.Clamp01((1f - Mathf.Sqrt(u * u + v * v)) * 1.8f);
                float n1 = Mathf.PerlinNoise(x * 0.105f + 0.3f, y * 0.105f + 0.8f);
                float n2 = Mathf.PerlinNoise(x * 0.26f + 5.1f, y * 0.26f + 1.7f);
                float noise = Mathf.Lerp(0.38f, 1f, n1 * 0.72f + n2 * 0.28f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, edge * edge * noise);
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            _softSmokeTexture = texture;
            return texture;
        }

        private static Texture2D _glowTexture;
        private static Texture2D CreateGlowTexture()
        {
            if (_glowTexture != null) return _glowTexture;
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "LR2 Diffuse Muzzle Glow Mask", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = ((x + 0.5f) / size) * 2f - 1f;
                float v = ((y + 0.5f) / size) * 2f - 1f;
                float alpha = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 2.4f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            _glowTexture = texture;
            return texture;
        }

        private void OnDestroy()
        {
            foreach (var view in _scopeViews) view.Release();
            if (_barrelSmokeMaterial != null) Destroy(_barrelSmokeMaterial);
            if (_barrelGlowMat != null) Destroy(_barrelGlowMat);
            if (_runtimeAdsSettings != null) Destroy(_runtimeAdsSettings);
            if (_runtimeAdditiveSettings != null) Destroy(_runtimeAdditiveSettings);
            if (_runtimeCollisionSettings != null) Destroy(_runtimeCollisionSettings);
            if (_runtimeSwaySettings != null) Destroy(_runtimeSwaySettings);
            if (_runtimeViewSettings != null) Destroy(_runtimeViewSettings);
            if (_sightPivotCacheSettings != null) Destroy(_sightPivotCacheSettings);
            if (_sightPivotApplySettings != null) Destroy(_sightPivotApplySettings);
            if (_wallSettings != null) Destroy(_wallSettings);
            if (_wallLink != null) { _wallLink.gun = null; _wallLink.sight = null; }   // JobRef keeps the link, it must not keep the gun
            if (_returnSettings != null) Destroy(_returnSettings);
            if (_playSettings != null) Destroy(_playSettings);
            if (_cameraReload != null) Destroy(_cameraReload);
            if (_adsCameraShakeRuntime != null) Destroy(_adsCameraShakeRuntime);
            if (_shakeNow != null) Destroy(_shakeNow);
            if (_runtimeProfile != null) Destroy(_runtimeProfile);
            if (_grenadeRuntime != null) Destroy(_grenadeRuntime);
            if (_cameraSettle != null) Destroy(_cameraSettle);
            if (_playerRecoilData != null) Destroy(_playerRecoilData);
            if (_patternRuntime != null) Destroy(_patternRuntime);
            if (_reloadRuntime != null) Destroy(_reloadRuntime);
            if (_tacticalRuntime != null) Destroy(_tacticalRuntime);
        }

        /// <summary>Early reflections delegated to LR2GunAudio (private audio PRNG, listener range cap).</summary>
        private void PlayEchoes(Vector3 origin, SoundSet tail)
        {
            LR2GunAudio.PlayEchoes(origin, tail, _indoors, _shotCounter);
        }

        // ------------------------------------------------------------------ reload
        public override bool CanReload => !IsReloading && AmmoInMagazine < ReloadCapacity && ReserveAmmo > 0 && Time.time >= _equipReadyAt;

        public override bool OnReload()
        {
            if (!CanReload)
            {
                if (EmptyCueEnabled && !IsReloading && AmmoInMagazine < ReloadCapacity && ReserveAmmo <= 0 &&
                    Time.time >= _equipReadyAt && Owner != null && Owner.IsLocalPlayer &&
                    Time.unscaledTime >= _lastEmptyReloadClickAt + 0.25f)
                {
                    _lastEmptyReloadClickAt = Time.unscaledTime;
                    if (definition != null && definition.audio != null) PlayHandling(definition.audio.dryFire, 0.65f, 0.90f);
                    DryFired?.Invoke();
                    _weight?.DryFire();
                }
                return false;
            }

            // B242: with the new effects a hot barrel keeps its glow and heat waves through the reload and cools by itself
            // (0.13 per second). The old effects are cleared at once, as before.
            if (_gunFx == null) ClearBarrelHeat();
            _reloadEmpty = AmmoInMagazine == 0;
            bool hasClip = FPSAnimationAsset.IsValid(reloadClip);
            // Only empty-reload clips exist, so a tactical reload plays the same clip and ends right after the mag seats.
            var cues = definition != null ? definition.audio : null;
            bool tacticalNow = tacticalReload && !_reloadEmpty && hasClip && cues != null;
            float tacTarget = cues != null ? cues.magInAt + Mathf.Max(tacticalEndAfterMagIn, 0.02f) : 0.56f;
            float tacMax = cues != null && cues.boltAt > cues.magInAt + 0.03f ? cues.boltAt - 0.035f : 0.90f;
            float tacEnd = cues != null ? Mathf.Clamp(tacTarget, cues.magInAt + 0.02f, Mathf.Min(tacMax, 0.90f)) : tacTarget;
            // B248: a tactical reload takes as long as it always did; the clip runs at the speed that puts its end there
            float tacRate = ReloadRate * TacticalSpeedUp;
            if (cues != null && cues.tacticalTimeShare > 0.1f) tacRate *= tacEnd / cues.tacticalTimeShare;
            _activeReloadRate = tacticalNow ? tacRate : ReloadRate;
            if (hasClip && _reloadRuntime == null)
            {
                _reloadRuntime = Instantiate(reloadClip);
                var bt = _reloadRuntime.blendTime;
                bt.rateScale = ReloadRate;
                _reloadRuntime.blendTime = bt;
            }
            if (hasClip && _tacticalRuntime == null)
            {
                _tacticalRuntime = Instantiate(reloadClip);
                var bt = _tacticalRuntime.blendTime;
                bt.rateScale = tacRate;
                bt.blendOutTime = TacticalBlendOut;
                _tacticalRuntime.blendTime = bt;
            }
            _reloadDuration = hasClip
                ? reloadClip.clip.length / _activeReloadRate
                : (definition != null ? (_reloadEmpty ? definition.emptyReloadTime : definition.reloadTime) / reloadSpeedMultiplier : 2.4f);
            float emptyEnd = (hasClip && cues != null) ? Mathf.Clamp(cues.emptyReloadEndAt, 0.60f, 0.96f) : (hasClip ? 0.84f : 1f);
            _reloadEndAt = tacticalNow ? tacEnd : emptyEnd;
            _reloadStart = Time.time;
            IsReloading = true;
            ReloadSettleSeconds = ReloadMotionBridge.FadeOutSeconds;
            _pendingEmptyAt = _magHomeAt = -1f;
            PlanReload(tacticalNow, hasClip && cues != null ? cues : null);
            bool ownScript = ScriptedReload && Owner != null && Owner.IsViewedFirstPerson;
            _ruleTimed = _timed && !ownScript;
            _ruleMagIn = _ruleTimed ? _magInTime : cues != null ? cues.magInAt : 0.45f;
            _reloadCount++;
            bool written = BeginWritten(cues, hasClip);
            _staged = written && !_play.OverClip;
            bool scripted = ownScript && !written || _staged;
            _cueTimed = _ruleTimed && !(ScriptedReload && _staged);          // (the two guns with a script of their own: the sounds of their owner's view for all)
            if (scripted) _timed = false;
            if (written) _play.Start(ReloadMagOutAt / _reloadEndAt, ReloadMagInAt / _reloadEndAt, _reloadEmpty && cues != null ? cues.boltAt / _reloadEndAt : 2f);
            _magOutPlayed = _magInPlayed = _boltPlayed = false;
            PrepareReloadCue(0, cues != null ? cues.magOut : null, cues != null ? ReloadMagOutAt : 1f, false);
            PrepareReloadCue(1, cues != null ? cues.magIn : null, cues != null ? ReloadMagInAt : 1f, true);
            PrepareReloadCue(2, cues != null && _reloadEmpty ? cues.boltCharge : null, cues != null ? cues.boltAt : 1f, true);
            OnFireReleased();
            if (_gunParts != null) _gunParts.Release(); // the reload clip moves the bolt now, from its closed or locked place

            _tacticalBolt = null;
            if (tacticalReload && !_reloadEmpty)
            {
                _tacticalBolt = FindActiveWeaponPart(transform, "Charge")
                    ?? FindActiveWeaponPart(transform, "ChargingHandle")
                    ?? FindActiveWeaponPart(transform, "Bolt")
                    ?? FindActiveWeaponPart(transform, "Slider");
                if (_tacticalBolt != null) _tacticalBoltClosedPos = _tacticalBolt.localPosition;
            }

            var clipNow = tacticalNow ? _tacticalRuntime : _reloadRuntime;
            _clipComing = HandsReturn && hasClip && !scripted;
            if (scripted && !_staged) _clipOut = true;                       // there is no clip to take out
            if (_clipComing) clipNow.blendTime.blendInTime = 0.001f;        // no fade: LR2ReloadReturn takes the pose of now along
            if (hasClip && _playables != null && !scripted) _playables.PlayAnimation(clipNow, 0f);
            if (_timed) _driver.BeginDrive();
            if (HandsReturn) _return.live = hasClip && !scripted || _staged;
            if (_staged) _return.starts++;                                   // from where the hands are, also on their way back from the last one
            if (_weaponAnimator != null && !scripted)
            {
                _weaponAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                LR2.Core.LR2HitchLog.Mark("weapon animator bound (reload start)");
                _weaponAnimator.Rebind();
                _weaponAnimator.speed = _timed ? 0f : _activeReloadRate;
                _weaponAnimator.Play("Reload", 0, 0f);
                _weaponAnimator.Update(0f);
                if (_return != null)
                {
                    if (_magPart == null || !_magPart.gameObject.activeInHierarchy) _magPart = FindActiveWeaponPart(transform, "Mag");
                    if (_magPart != null) _magRest = new Pose(_magPart.localPosition, _magPart.localRotation);
                }
                if (written) _magDrop?.Begin(null); else _magDrop?.Begin(FindActiveWeaponPart(transform, "Mag"));
                // B248: the gun's clip runs at the speed of the arms' clip. The two are authored on one time line; the gun's clip
                // is only shorter because nothing on the gun moves at the end. Stretched to the length of the arms' clip (as
                // before) the Mk18's magazine came 15 cm and the FAL's 8 cm behind the hand (user 12-15: "the mags come late
                // than the hands").
                if (tacticalReload && !_reloadEmpty && _tacticalBolt != null)
                    _tacticalBolt.localPosition = _tacticalBoltClosedPos;
            }
            if (_cameraController != null && !_staged) _cameraController.PlayCameraAnimation(HandsReturn ? CameraOfReload() : cameraReloadAnimation);

            ReloadStarted?.Invoke();
            GameEvents.RaiseNoise(Owner != null ? Owner.Combatant : null, transform.position, 9f, NoiseType.Reload);
            return true;
        }

        private bool _cueTimed;

        /// <summary>1 January: looks up whether a reload is written for this gun and sets it going. False: it is reloaded as before.</summary>
        private bool BeginWritten(WeaponAudioProfile cues, bool hasClip)
        {
            _staged = false;
            if (!HandsReturn || cues == null || !hasClip || _playLink == null || Owner == null || !gameObject.activeInHierarchy) return false;
            var script = LR2.Weapons.Reload.LR2ReloadScript.For(DisplayName);
            if (!ReferenceEquals(script, _playOf))
            {
                _play?.Snap();
                _playOf = script;
                _play = script != null ? new LR2.Weapons.Reload.LR2ReloadPlay(this, script) : null;
            }
            _playLink.play = _play;
            if (_play == null) return false;
            if (TryGetComponent(out LR2.Weapons.Roster.LR2RosterMotion moving)) moving.PartsHome();
            var who = Owner.Combatant;
            return _play.Begin(Owner.Animator, _reloadEmpty, _reloadEndAt * _reloadDuration, _reloadCount * 7919 + (who != null ? who.NetId : 0) * 104729 + (_reloadEmpty ? 1 : 0));
        }

        /// <summary>12-22: whether this reload follows a time curve and when its cues come then. Null cues = a gun without a reload clip.</summary>
        private void PlanReload(bool tactical, WeaponAudioProfile cues)
        {
            _timed = _clipOut = false;
            _clipSeconds = 0f;
            _cameraLetGoAt = -1f;
            _driver = _playables as LR2.Characters.LR2PlayablesController;
            if (!HandsReturn || cues == null) return;
            if (!_timingKnown) { _timingKnown = true; _timing = LR2ReloadTiming.Of(reloadClip.clip.name); }
            if (!tactical || _timing == null) return;
            _timed = true;
            _magOutTime = _timing.When(cues.magOutAt) * _reloadEndAt;
            _magInTime = _timing.When(cues.magInAt) * _reloadEndAt;
        }

        /// <summary>12-22: the share of the clip that the hands show now; <see cref="ReloadProgress"/> goes by the clock.</summary>
        private float ReloadShown => _timed ? _timing.At(ReloadProgress / _reloadEndAt) : ReloadProgress;

        /// <summary>12-22: puts the arms, the parts of the gun and the camera's reload motion at one place of the clip.</summary>
        private void DriveReload(float share)
        {
            float seconds = share * reloadClip.clip.length, dt = Time.deltaTime;
            _driver.DriveAnimation(seconds);
            float speed = dt > 1e-5f ? Mathf.Max(0f, seconds - _clipSeconds) / dt : 0f;
            _clipSeconds = seconds;
            if (_weaponAnimator != null) _weaponAnimator.speed = speed;     // it runs later in this frame, by the same time step
            SetCameraSpeed(speed);
        }

        /// <summary>
        /// 12-22: the clip goes out of the arms in this frame, and <see cref="LR2ReloadReturn"/> carries gun and hands on from the pose and
        /// the speed they have. The parts of the gun stay as the clip left them; a magazine that is not in its place goes there with the hand.
        /// </summary>
        private void TakeClipOut()
        {
            _clipOut = true;
            _clipComing = false;
            float home = 0f;
            _magHomeAt = -1f;
            bool written = _play != null && _play.Running;
            Pose holds = default;
            if (written) home = _play.End(out holds);
            else if (_magPart != null && _weaponAnimator != null)
            {
                _magFrom = new Pose(_magPart.localPosition, _magPart.localRotation);
                float metres = _magPart.parent.TransformVector(_magFrom.position - _magRest.position).magnitude;
                float turned = Quaternion.Angle(_magFrom.rotation, _magRest.rotation);
                if (metres > 0.0005f || turned > 0.5f)
                {
                    _magHomeSeconds = Mathf.Clamp(0.10f + 0.28f * metres, 0.10f, 0.24f);
                    _magHomeAt = Time.time;
                    if (_timing != null && (metres > 0.03f || turned > 25f)) home = _magHomeSeconds;
                }
            }
            _return.homeSeconds = home;
            if (written && home > 0f) _return.hold = holds;
            else if (_timing != null) _return.hold = _timing.hold;
            _return.live = false;
            _return.cuts++;
            if (_staged) return;                    // no clip in the arms, none in the gun, none in the camera
            _driver.CutAnimation();
            if (_weaponAnimator != null)
            {
                _weaponAnimator.speed = 0f;
                _pendingEmptyAt = Time.time + Mathf.Max(TacticalBlendOut, home + 0.05f);
            }
            SetCameraSpeed(ReloadRate);
        }

        /// <summary>
        /// 12-22: a copy of the camera's reload motion that runs with the hands. The motion was authored on the time line of the arms' clip
        /// and always ran at one second a second, so the nod for the new magazine came half a second late, or never.
        /// </summary>
        private FPSCameraAnimation CameraOfReload()
        {
            if (cameraReloadAnimation == null) return null;
            if (_cameraReload == null)
            {
                _cameraReload = Instantiate(cameraReloadAnimation);
                _cameraReload.name = $"{cameraReloadAnimation.name}_{name}_Runtime";
                _cameraReload.hideFlags = HideFlags.HideAndDontSave;
            }
            _cameraReload.scale = cameraReloadAnimation.scale;
            SetCameraSpeed(_timed ? 0f : _activeReloadRate);
            return _cameraReload;
        }

        private void SetCameraSpeed(float speed)
        {
            if (_cameraReload == null) return;
            var bt = _cameraReload.blendTime;
            bt.rateScale = speed;
            _cameraReload.blendTime = bt;
        }

        /// <summary>12-22: the camera's reload motion plays on and grows smaller; after this time nothing is left of it. Once for each reload.</summary>
        private void LetGoOfCamera(float seconds)
        {
            if (_cameraLetGoAt >= 0f) return;
            _cameraLetGoAt = Time.time;
            _cameraLetGo = Mathf.Max(0.05f, seconds);
        }

        private void FadeCameraReload()
        {
            _cameraReload.scale = cameraReloadAnimation.scale * (1f - Mathf.SmoothStep(0f, 1f, (Time.time - _cameraLetGoAt) / _cameraLetGo));
        }

        private void LateUpdate()
        {
            if (ReloadWritten) _play.Apply();
            else if (_magDrop != null)
            {
                var cues = definition != null ? definition.audio : null;
                _magDrop.Tick(IsReloading && !_clipOut && cues != null, ReloadShown, cues != null ? cues.magOutAt : 0f, cues != null ? cues.magInAt : 1f,
                    Owner != null && Owner.Movement != null ? Owner.Movement.Velocity : Vector3.zero);
            }
            if (_magHomeAt >= 0f && _magPart != null)
            {
                float u = LR2ReloadReturn.Reach((Time.time - _magHomeAt) / _magHomeSeconds);
                _magPart.localPosition = Vector3.LerpUnclamped(_magFrom.position, _magRest.position, u);
                _magPart.localRotation = Quaternion.Slerp(_magFrom.rotation, _magRest.rotation, u);
            }
            bool settling = _pendingEmptyAt > 0f;
            if ((IsReloading || settling) && !_staged && tacticalReload && !_reloadEmpty && _tacticalBolt != null)
                _tacticalBolt.localPosition = _tacticalBoltClosedPos;
            if (settling && Time.time >= _pendingEmptyAt) ResetWeaponAnimatorToRest("weapon animator bound (tactical settle end)");
        }

        /// <summary>B217: the reload clip of the arms fades with a smoothstep over <paramref name="seconds"/> of game time, the clip held.</summary>
        private void StopReloadClip(float seconds)
        {
            if (_playables == null) return;
            if (!s_linearReloadEnd && _playables is LR2.Characters.LR2PlayablesController eased) eased.StopAnimationEased(seconds);
            else _playables.StopAnimation(seconds);
        }

        /// <summary>
        /// A reload cut by the quick knife: the gun is switched off (0.13 s) before the magazine is home, and the next equip took the
        /// hanging magazine for its place. It goes home now, the gun still active and out of view.
        /// </summary>
        public override void PuttingAway()
        {
            _play?.Snap();
            if (gameObject.activeInHierarchy && (_pendingEmptyAt > 0f || _magHomeAt >= 0f)) ResetWeaponAnimatorToRest("weapon animator bound (put away)");
        }

        private void ResetWeaponAnimatorToRest(string why)
        {
            if (_play != null && (!_staged || !_play.Homing)) _play.Snap();
            _magDrop?.Show();
            _pendingEmptyAt = -1f;
            if (_magHomeAt >= 0f && _magPart != null) { _magPart.localPosition = _magRest.position; _magPart.localRotation = _magRest.rotation; }
            _magHomeAt = -1f;
            if (_weaponAnimator == null) return;
            LR2.Core.LR2HitchLog.Mark(why);
            _weaponAnimator.speed = 1f;
            _weaponAnimator.Rebind();
            _weaponAnimator.Play("Empty", 0, 0f);
            _weaponAnimator.Update(0f);
        }

        /// <summary>B217: the camera's reload motion blends to still over <paramref name="seconds"/> instead of playing on.</summary>
        private void SettleCameraReload(float seconds)
        {
            if (_cameraController == null || cameraReloadAnimation == null) return;
            if (_cameraSettle == null)
            {
                _cameraSettle = ScriptableObject.CreateInstance<FPSCameraAnimation>();
                _cameraSettle.hideFlags = HideFlags.DontSave;
                _cameraSettle.name = "B217 camera settle";
                _cameraSettle.scale = 0f;
            }
            var bt = _cameraSettle.blendTime;
            bt.blendInTime = Mathf.Max(0.05f, seconds);
            bt.rateScale = 1f;
            _cameraSettle.blendTime = bt;
            _cameraController.PlayCameraAnimation(_cameraSettle);
        }

        private static Transform FindActiveWeaponPart(Transform root, string targetName)
        {
            if (root == null || !root.gameObject.activeSelf) return null;
            if (string.Equals(root.name, targetName, StringComparison.Ordinal)) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindActiveWeaponPart(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }

        private struct ReloadCue
        {
            public SoundSet set;
            public AudioClip clip;
            public float pitch;
            public float startAt; // seconds after the reload began
        }

        private readonly ReloadCue[] _reloadCues = new ReloadCue[3];
        private readonly AudioSource[] _reloadVoices = new AudioSource[3];
        private readonly AudioClip[] _reloadClips = new AudioClip[3];
        private float _lastEmptyReloadClickAt = -10f;

        private static bool? s_reloadAudioFix;
        public static bool ReloadAudioFixEnabled => s_reloadAudioFix ??= !LR2RunFlags.HasFlag("-lr2NoReloadAudioFix");
        private static bool? s_emptyCue;
        private static bool EmptyCueEnabled => s_emptyCue ??= !LR2RunFlags.HasFlag("-lr2NoEmptyCue");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQolStatics()
        {
            s_reloadAudioFix = null;
            s_emptyCue = null;
        }

        private void PlayHandling(SoundSet set, float volScale = 1f, float pitchMult = 1f)
        {
            if (set == null || !set.IsValid) return;
            if (ReloadAudioFixEnabled && Owner != null && Owner.IsHeardFirstPerson)
                LR2QolAudio.PlaySet(set, Owner.AimOrigin, volScale, 0f, true, pitchMult, 0.18f, 48);
            else
                LR2Audio.PlayAt(set, transform.position, volScale, 0f, false, pitchMult);
        }

        private void StopReloadAudio(bool keepSeated)
        {
            if (!ReloadAudioFixEnabled) return;
            for (int i = 0; i < _reloadVoices.Length; i++)
            {
                if (keepSeated && i == 1) continue;
                _reloadCues[i] = default;
                var src = _reloadVoices[i];
                if (src != null && src.isPlaying && src.clip == _reloadClips[i]) src.Stop();
                _reloadVoices[i] = null;
                _reloadClips[i] = null;
            }
        }

        /// <summary>B248: picks the recording for a reload sound and starts it so early that its click falls on the moment
        /// <paramref name="at"/> (share of the clip) at which the part clicks on the gun.</summary>
        private void PrepareReloadCue(int i, SoundSet set, float at, bool lastClick)
        {
            var cue = default(ReloadCue);
            if (set != null && set.IsValid)
            {
                cue.set = set;
                cue.clip = set.Pick();
                cue.pitch = set.PickPitch();
                cue.startAt = Mathf.Max(0f, at * _reloadDuration - LR2ClipClick.Seconds(cue.clip, lastClick) / Mathf.Max(0.1f, cue.pitch));
            }
            _reloadCues[i] = cue;
        }

        private const float OtherReloadFade = 4f, OtherReloadEnd = 6f;
        private static bool? s_reloadCueCap;
        private static bool ReloadCueCap => s_reloadCueCap ??= !LR2RunFlags.HasFlag("-lr2NoReloadCap") &&
                                                               (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ReloadCap"));

        private void PlayReloadCues()
        {
            float elapsed = Time.time - _reloadStart;
            // R37: another soldier's reload is heard up to 6 m and fades out over the last 2 m; closer than that, and the own
            // reload, are as loud as before. What bots hear is the noise event of the reload, not these clips.
            bool fp = Owner != null && Owner.IsHeardFirstPerson;
            bool other = ReloadCueCap && Owner != null && !Owner.IsLocalPlayer && !fp;
            for (int i = 0; i < _reloadCues.Length; i++)
            {
                var cue = _reloadCues[i];
                if (cue.clip == null || elapsed < cue.startAt) continue;
                _reloadCues[i] = default;
                float volume = cue.set.volume;
                if (other)
                {
                    float metres = Vector3.Distance(LR2Audio.ListenerPosition, transform.position);
                    if (metres >= OtherReloadEnd) continue;
                    volume *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(OtherReloadFade, OtherReloadEnd, metres));
                }
                if (ReloadAudioFixEnabled && fp)
                {
                    _reloadVoices[i] = LR2Audio.PlayClip(cue.clip, Owner.AimOrigin, volume, cue.pitch, cue.set.minDistance, cue.set.maxDistance,
                        0.18f, cue.set.category, 48, 0f, null, true);
                    _reloadClips[i] = cue.clip;
                }
                else
                {
                    AudioSource src = LR2Audio.PlayClip(cue.clip, transform.position, volume, cue.pitch, cue.set.minDistance, cue.set.maxDistance,
                        cue.set.spatialBlend, cue.set.category, cue.set.priority);
                    if (ReloadAudioFixEnabled)
                    {
                        _reloadVoices[i] = src;
                        _reloadClips[i] = cue.clip;
                    }
                }
            }
        }

        /// <summary>For checks: where the arms' clip and the gun's clip are, in seconds of their common time line.</summary>
        public bool TryGetReloadTimes(out float arms, out float gun)
        {
            arms = gun = 0f;
            if (!IsReloading || _clipOut || _weaponAnimator == null || !FPSAnimationAsset.IsValid(reloadClip) ||
                _weaponAnimator.GetCurrentAnimatorClipInfoCount(0) == 0) return false;
            var clip = _weaponAnimator.GetCurrentAnimatorClipInfo(0)[0].clip;
            if (clip == null) return false;
            arms = ReloadShown * reloadClip.clip.length;
            gun = _weaponAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime * clip.length;
            return true;
        }

        /// <summary>Aggressive reload feel: camera jolts when viewed in live first-person (B27/B29/B186).</summary>
        private void LocalReloadJolt(int cue)
        {
            if (LR2BodyMotion.Enabled)
            {
                if (!Embodied) return;
                Owner.Body.Click(cue);
                _hands?.Click(cue);
                _weight?.Click(cue);
                if (Owner.ViewCamera != null && Owner.ViewCamera.TryGetComponent(out BodycamRig rig)) rig.Knock(cue);
                return;
            }
            if (Owner == null || !Owner.IsViewedFirstPerson) return;
            CameraShake.ReloadCue(cue);
            _hands?.Click(cue);
        }

        /// <summary><c>-lr2NoReloadHurry</c>: a round fired at the end of a reload leaves a gun the hands are not back on, as before.</summary>
        private static readonly bool HurriesHome = !LR2RunFlags.HasFlag("-lr2NoReloadHurry");
        private const float ShotHomeSeconds = 0.22f, HomeSeconds = 0.20f;

        private void AdvanceWritten(float share)
        {
            bool own = Owner != null && Owner.IsViewedFirstPerson;
            float jolt = _play.Advance(share, _magDrop, Owner != null && Owner.Movement != null ? Owner.Movement.Velocity : Vector3.zero, own);
            if (jolt > 0f && own && Owner.ViewCamera != null && Owner.ViewCamera.TryGetComponent(out BodycamRig rig)) rig.KnockBy(jolt);
        }

        private void UpdateReload()
        {
            float t = ReloadProgress, shown = ReloadShown;
            if (_play != null && _play.Running) AdvanceWritten(t / _reloadEndAt);
            if (_timed && !_clipOut) DriveReload(shown);
            if (_clipComing && _driver.OpenAnimation()) { _clipComing = false; _return.starts++; }
            var a = definition != null ? definition.audio : null;
            if (a != null)
            {
                PlayReloadCues();
                if (!_magOutPlayed && (_staged ? t >= ReloadMagOutAt : shown >= a.magOutAt)) { _magOutPlayed = true; LocalReloadJolt(0); }
                if (!_magInPlayed && (_staged ? t >= ReloadMagInAt : shown >= a.magInAt)) { _magInPlayed = true; LocalReloadJolt(1); }
                if (!_boltPlayed && _reloadEmpty && shown >= a.boltAt) { _boltPlayed = true; LocalReloadJolt(2); }
            }
            // the view is still again when the gun can fire: the camera's motion fades toward that moment
            float left = (_reloadEndAt - t) * _reloadDuration;
            if (HandsReturn && left <= (_reloadEmpty ? 0.25f : 0.15f)) LetGoOfCamera(left);
            // with the trigger held the first round leaves at the end: the clip goes out early enough for the hand to be back by then
            if (_timed && !_clipOut && (t >= _timing.TimeOut * _reloadEndAt || HurriesHome && _magInPlayed && left <= (_triggerHeld ? ShotHomeSeconds : HomeSeconds))) TakeClipOut();
            if (t < _reloadEndAt) return;

            bool earlyExit = _reloadEndAt < 0.99f;
            bool tactical = _reloadEmpty == false && earlyExit;
            int need = ReloadCapacity - AmmoInMagazine;
            int take = Mathf.Min(need, ReserveAmmo);
            AmmoInMagazine += take;
            ReserveAmmo -= take;
            IsReloading = false;
            if (earlyExit && HandsReturn)
            {
                // 12-22: a tactical reload let go of its clip when the magazine sat, an empty one does so here
                if (!_clipOut) TakeClipOut();
                if (!tactical && !_staged) ResetWeaponAnimatorToRest("weapon animator bound (reload end)");
            }
            else if (earlyExit)
            {
                // Cut before the robot's recovery gun rotation at the tail of the clip and smoothly blend back to ready (B136k).
                if (tactical) StopReloadClip(TacticalBlendOut);
                else if (LR2Anim.Enabled) StopReloadClip(EmptyBlendOut);
                else if (_playables != null) _playables.StopAnimation(EmptyBlendOut);
                if (tactical)
                {
                    // B217: the gun's parts hold where the clip put them (magazine seated, bolt pinned closed) while arms, gun and
                    // camera settle together; then the animator goes back to its rest pose, which looks the same.
                    ReloadSettleSeconds = TacticalBlendOut;
                    if (_weaponAnimator != null) { _weaponAnimator.speed = 0f; _pendingEmptyAt = Time.time + TacticalBlendOut; }
                    SettleCameraReload(TacticalBlendOut);
                }
                else
                {
                    if (LR2Anim.Enabled)
                    {
                        // B354: the camera went on playing the cut reload; now it settles with the arms
                        ReloadSettleSeconds = EmptyBlendOut;
                        SettleCameraReload(EmptyBlendOut);
                    }
                    ResetWeaponAnimatorToRest("weapon animator bound (reload end)");
                }
            }
            else if (_weaponAnimator != null) _weaponAnimator.speed = 1f;
            AmmoChanged?.Invoke();
            ReloadFinished?.Invoke();
        }

        /// <summary>
        /// Sprinting interrupts a reload like Call of Duty (B16/D40): once the new magazine has seated (mag-in cue) the
        /// rounds count, otherwise the magazine is unchanged; the arms ease back to ready instead of reloading off-screen.
        /// </summary>
        public void InterruptReload()
        {
            if (!IsReloading) return;
            var a = definition != null ? definition.audio : null;
            bool seated = a != null && ReloadProgress >= _ruleMagIn;        // the click the player saw and heard
            if (seated)
            {
                int had = AmmoInMagazine, take = Mathf.Min(ReloadCapacity - had, ReserveAmmo);
                AmmoInMagazine += take;
                ReserveAmmo -= take;
                // 12-22: the click comes up to 0.17 s earlier than it did. The rounds that were left can be fired at once, as before, and the
                // first of the new ones not before the old click.
                if (_ruleTimed) _nextShotTime = Mathf.Max(_nextShotTime, _reloadStart + a.magInAt * _reloadDuration - had * definition.SecondsBetweenShots);
            }
            StopReloadAudio(seated);
            IsReloading = false;
            if (HandsReturn)
            {
                // 12-22: from wherever the hands are; a magazine that is out goes home with the left hand
                if (!_clipOut) TakeClipOut();
                LetGoOfCamera(0.25f);
            }
            else
            {
                StopReloadClip(InterruptBlendOut);
                ReloadSettleSeconds = InterruptBlendOut;
                SettleCameraReload(InterruptBlendOut);
                // B354: with the magazine in its place the parts of the gun stay where they are until the arms are back; before that a
                // magazine would hang in the air, so they go to rest at once
                if (seated && LR2Anim.Enabled && _weaponAnimator != null) { _weaponAnimator.speed = 0f; _pendingEmptyAt = Time.time + InterruptBlendOut; }
                else ResetWeaponAnimatorToRest("weapon animator bound (reload interrupted)");
            }
            if (seated)
            {
                AmmoChanged?.Invoke();
                ReloadFinished?.Invoke();
            }
        }

        /// <summary>Forces a synchronous profile unlink on respawn so FPSBoneController rebuilds every procedural layer cleanly.</summary>
        public void UnlinkForRespawn()
        {
            if (_fpsAnimator == null) return;
            float savedOut = 0f;
            if (_runtimeProfile != null)
            {
                savedOut = _runtimeProfile.blendOutTime;
                _runtimeProfile.blendOutTime = 0f;
            }
            LR2.Core.LR2HitchLog.Mark("animation layers unlinked");
            _fpsAnimator.UnlinkAnimatorProfile();
            if (_runtimeProfile != null) _runtimeProfile.blendOutTime = savedOut;
        }

        public override void CancelActions()
        {
            if (_gunParts != null) _gunParts.Release();
            _triggerHeld = false;
            _throwTimes = null;       // a throw cut off by death or a swap must not go on when the gun comes up again
            StopRecoil();
            _kickMotion?.Clear();
            FollowBody(null);
            if (_sightPivotLink != null) { _sightPivotLink.kickOn = false; _sightPivotLink.kickTurnWorld = Quaternion.identity; }
            // B354: a gun that is put away stays in the hands for 0.3 s, there the weight fades by itself; it is cleared when the gun comes up again
            if (Owner == null || Owner.IsDead)
            {
                _weight?.Clear();
                _wallLink?.Clear();
                if (_sightPivotLink != null)
                {
                    _sightPivotLink.weightRotLocal = Quaternion.identity;
                    _sightPivotLink.weightCarry = 0f;
                    _sightPivotLink.weightMove = _sightPivotLink.weightTurn = _sightPivotLink.weightPosLocal = Vector3.zero;
                }
            }
            // B59a: Always release ADS on cancel/death/unequip so rebuilt playables never stay locked in ADS.
            OnAimReleased();
            // 12-22: a gun that is put away in the middle of a reload lets go of the clip like an interrupted one; on a dead soldier it just stops
            bool alive = Owner != null && !Owner.IsDead;
            bool seated = _ruleTimed && alive && IsReloading && ReloadProgress >= _magInTime;
            if (HandsReturn && alive && IsReloading)
            {
                if (!_clipOut) TakeClipOut();
                SettleCameraReload(0.25f);
            }
            _magDrop?.Show();
            if (IsReloading) StopReloadAudio(false);
            if (_return != null) { if (alive) _return.live = false; else _return.Clear(); }
            if (!alive) { _play?.Snap(); _reloadCount = 0; }
            bool wasReloading = IsReloading || _pendingEmptyAt > 0f;
            IsReloading = false;
            if (seated)
            {
                // the click was heard up to 0.2 s before the rounds count: they are in the gun when it comes up again
                int take = Mathf.Min(ReloadCapacity - AmmoInMagazine, ReserveAmmo);
                AmmoInMagazine += take;
                ReserveAmmo -= take;
                AmmoChanged?.Invoke();
                ReloadFinished?.Invoke();
            }
            if (HandsReturn && alive && _pendingEmptyAt > 0f) wasReloading = false;     // the parts go home in LateUpdate
            else
            {
                // a death with the magazine on its way home: it is there before the pose is bound again
                if (_magHomeAt >= 0f && _magPart != null) { _magPart.localPosition = _magRest.position; _magPart.localRotation = _magRest.rotation; }
                _pendingEmptyAt = _magHomeAt = -1f;
            }
            if (wasReloading && _weaponAnimator != null)
            {
                _weaponAnimator.speed = 1f;
                _weaponAnimator.Rebind();
                _weaponAnimator.Play("Empty", 0, 0f);
                _weaponAnimator.Update(0f);
            }
            // Always stop active slot animations (reloads AND grenade throws/inspects) so a death mid-throw never replays on respawn.
            if (_playables != null) _playables.StopAnimation(0.10f);
        }

        public override void RefillAmmo()
        {
            _ammoInitialized = true;
            AmmoInMagazine = MagazineSize;
            ReserveAmmo = definition != null ? definition.startingReserve : 90;
            if (HandsReturn && IsReloading)
            {
                if (!_clipOut) TakeClipOut();
                LetGoOfCamera(0.25f);
            }
            IsReloading = false;
            _bloom = 0f;
            AmmoChanged?.Invoke();
        }

        public override int AddReserveAmmo(int rounds)
        {
            if (_special != null && _special.IsLimitedPickup) return 0;   // a case's weapon takes no more rounds
            int max = definition != null ? definition.maxReserve : 210;
            int accepted = Mathf.Clamp(max - ReserveAmmo, 0, rounds);
            ReserveAmmo += accepted;
            if (accepted > 0) AmmoChanged?.Invoke();
            return accepted;
        }
    }
}
