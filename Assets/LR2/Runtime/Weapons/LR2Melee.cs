// B136: Kinemation demo MeleeWeapon (2025) with LR2 damage. Serialized names match the demo component so the builder's
// field copy carries the knife's animations (attack, equip, unequip) over.
using System.Collections.Generic;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.BlendingLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.IkLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.PoseSamplerLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Playables;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.Weapons
{
    public class LR2Melee : LR2Item
    {
        [SerializeField] private FPSAnimationAsset meleeAttackAnimation;
        [SerializeField, Min(0f)] private float meleeAttackDelay = 0f;
        [SerializeField] protected FPSAnimationAsset equipClip;
        [SerializeField] protected FPSAnimationAsset unEquipClip;

        [Header("LR2 melee")]
        [Tooltip("150 = one stab kills through armour (100 HP + 50 armour), like a CoD knife.")]
        [SerializeField] private float damage = 150f;
        [SerializeField] private float range = 1.9f;
        [SerializeField] private float radius = 0.32f;
        [Tooltip("Seconds from the button press to the blade's contact frame (at attackRate 1).")]
        [SerializeField] private float hitDelay = 0.2f;
        [SerializeField] private float cooldown = 0.6f;
        [Tooltip("Attack play rate (LR2 keeps Kinemation's actions short).")]
        [SerializeField, Range(0.5f, 2f)] private float attackRate = 1.3f;

        public override bool SupportsAds => false;
        public override bool IsBusy => Time.time < _busyUntil || _hitAt > 0f || (Owner != null && LR2Execution.IsAttacker(Owner));     // a long frame must not put it away before the strike or execution
        public override string DisplayName => "Knife";

        private IPlayablesController _playables;
        private FPSAnimationAsset _attackRuntime;
        private float _nextAttack, _hitAt = -1f, _busyUntil, _clipUntil;
        private const float QuickRecover = 0.20f;   // seconds after the contact until the quick knife goes away again
        private static readonly int FullBody = Animator.StringToHash(LR2PlayablesController.FullBodyCurve);
        // the way of the knife through the view (LR2KnifeWay)
        private LR2KnifeLink _way;
        private FPSAnimatorProfile _wayProfile;
        private LR2KnifeSettings _waySettings;
        private LR2KnifeHoldSettings _holdSettings;
        private readonly List<BlendingLayerSettings> _lean = new List<BlendingLayerSettings>();        // the gun's body poses, on their way out
        private readonly List<float> _leanAlpha = new List<float>();
        private readonly List<bool> _leanStays = new List<bool>();
        private float _leanAt;
        private bool _leanGoes;
        // the knife's own pose layer, and the masks it works under: its own, and lying the gun's
        private PoseSamplerLayerSettings _sampler;
        private List<CurveBlend> _samplerOwn, _samplerLying, _holdOwn;
        private readonly Dictionary<BlendingLayerSettings, BlendingLayerSettings> _leanOf = new Dictionary<BlendingLayerSettings, BlendingLayerSettings>();
        private float _stabAt = -1f, _awayAt = -1f, _awaySeconds, _wayBlend;
        private bool _drawnToStab, _lyingToStab;
        /// <summary>For checks: what the layer did in the last frame.</summary>
        public LR2KnifeLink Way => _way;
        /// <summary>For the eye only: seconds since the blade set off, -1 when no stab is under way.</summary>
        internal float SinceStab => _stabAt < 0f ? -1f : Time.time - _stabAt;

        public override void OnEquip(SoldierController owner)
        {
            if (owner == null) return;
            base.OnEquip(owner);
            EnsureEntityAimPoint();
            AddKnifeWay();
            // F: no blending from the gun's pose. It is out of the picture by then, and blended bone by bone the knife flew ahead of the hand.
            if (_wayProfile != null) _wayProfile.blendInTime = owner.IsQuickMelee ? 0f : _wayBlend;
            // the spine stays the gun's for another 0.15 s: its pelvis goes with it, or the eye jumps. Only for whoever is seen through his own eyes
            bool ownEyes = _holdSettings != null && owner.IsQuickMelee && owner.IsViewedFirstPerson;
            if (_holdSettings != null) _holdSettings.from = ownEyes ? HoldClip(owner.MeleeReturnItem) : null;
            LeanFrom(ownEyes ? owner.MeleeReturnItem : null, LR2Item.KeepProne ? GunOf(owner) : null);
            _playables = owner.Playables;
            _stabAt = _awayAt = -1f;
            GuideKnife();
            SwapController(owner, _playables);
            if (owner.FPSAnimator != null) owner.FPSAnimator.LinkAnimatorProfile(gameObject);
            _hitAt = -1f;
            if (equipClip != null && _playables != null) _playables.PlayAnimation(equipClip);
            else if (owner.FPSAnimator != null) owner.FPSAnimator.LinkAnimatorLayer(owner.IsQuickMelee ? owner.QuickMotion(equipMotion, true) : owner.VaryMotion(owner.OwnMotion(equipMotion, true)));
            _nextAttack = Time.time + Mathf.Max(meleeAttackDelay, 0.25f);
            DrawSound(owner);
        }

        /// <summary>20: the knife came out of its sheath without a sound.</summary>
        private void DrawSound(SoldierController owner)
        {
            var fl = FoleyLibrary.Instance;
            if (fl == null || !LR2.Core.LR2Tweaks.On("KnifeDrawSound")) return;
            bool own = owner.IsHeardFirstPerson;
            Vector3 at = own ? owner.AimOrigin : owner.transform.position + Vector3.up * 1.1f;
            LR2.Audio.LR2QolAudio.PlaySet(fl.selector, at, 0.55f, 0.02f, own, 1.75f, own ? 0.2f : 1f, own ? 48 : 140);
            LR2.Audio.LR2QolAudio.PlaySet(fl.clothWalk, at, 0.9f, 0f, own, 1.3f, own ? 0.2f : 1f, own ? 56 : 150);
            LR2.Core.LR2Tweaks.Log("KnifeDrawSound", owner.name);
        }

        public override void OnUnEquip()
        {
            _hitAt = -1f;
            // the stab clip is 1.1 s long: without this the arms went on stabbing with the next gun in the hands
            if (_playables != null && _way == null && Time.time < _clipUntil) _playables.StopAnimation(0.10f);
            _clipUntil = 0f;
            _awayAt = Time.time;
            _awaySeconds = Owner != null && Owner.IsQuickMelee ? SoldierController.MeleeSwapSeconds : 0.3f;
            if (unEquipClip != null && _playables != null) _playables.PlayAnimation(unEquipClip);
            else if (Owner != null && Owner.FPSAnimator != null) Owner.FPSAnimator.LinkAnimatorLayer(Owner.LowerMotion(unEquipMotion));
        }

        public override bool OnFirePressed()
        {
            return Time.time >= _nextAttack && Attack();
        }

        /// <summary>The stab of the quick knife (F): at once, without the wait after drawing, and over as soon as the blade is back.</summary>
        public bool QuickStab()
        {
            if (!Attack()) return false;
            _drawnToStab = true;
            _lyingToStab = Owner.IsProning || Owner.DriverInProne;
            GuideKnife();
            _busyUntil = _nextAttack = _hitAt + QuickRecover;
            return true;
        }

        /// <summary>A replay: the stab as it is seen and heard, without a strike.</summary>
        internal void ReplayStab()
        {
            if (Time.time < _nextAttack) QuickStab(); else Attack();     // drawn only just now: the quick knife
            _hitAt = -1f;
        }

        private bool Attack()
        {
            if (Owner == null || !FPSAnimationAsset.IsValid(meleeAttackAnimation)) return false;
            if (_attackRuntime == null)
            {
                _attackRuntime = Instantiate(meleeAttackAnimation);
                _attackRuntime.hideFlags = HideFlags.HideAndDontSave;
                var bt = _attackRuntime.blendTime;
                bt.rateScale = attackRate;
                _attackRuntime.blendTime = bt;
            }
            // on its own way through the view the knife needs no clip: the one of the pack pulls the hand off the handle
            if (_playables != null && _way == null) _playables.PlayAnimation(_attackRuntime, 0f);
            float rate = Mathf.Max(0.1f, attackRate);
            _hitAt = Time.time + hitDelay / rate;
            _stabAt = Time.time;
            _drawnToStab = false;
            _nextAttack = Time.time + Mathf.Max(cooldown / rate, meleeAttackDelay);
            _busyUntil = _nextAttack;
            _clipUntil = Time.time + (_way != null ? LR2KnifeWay.Seconds : meleeAttackAnimation.clip != null ? meleeAttackAnimation.clip.length / rate : 1f);
            var s = LR2CommonSounds.Instance;
            if (s != null) LR2Audio.PlayAt(s.weaponSwap, transform.position, 0.8f, 0f, false, 1.35f); // blade swish
            // for the match log: a swing that misses leaves no other trace (a swing with no strike after it was cancelled)
            if (GameEvents.WorldLogWanted)
                GameEvents.RaiseWorldLog(new WorldLogEvent { type = "MELEE_SWING", actor = Owner.Combatant, position = Owner.AimOrigin, item = DisplayName });
            return true;
        }

        public override void Tick(float deltaTime)
        {
            GuideKnife();
            if (_hitAt > 0f && Time.time >= _hitAt)
            {
                _hitAt = -1f;
                Strike();
            }
        }

        public override void CancelActions() { _hitAt = -1f; }

        /// <summary>The knife's own copy of its animator profile, with <see cref="LR2KnifeJob"/> as the last layer before the arms are solved.</summary>
        private void AddKnifeWay()
        {
            var entity = GetComponent<FPSAnimatorEntity>();
            if (!LR2KnifeWay.Enabled || _way != null || entity == null || entity.animatorProfile == null || entity.animatorProfile.settings == null) return;
            int arms = entity.animatorProfile.settings.FindLastIndex(l => l is IkLayerSettings);
            if (arms < 0) return;
            _way = new LR2KnifeLink();
            _wayProfile = Instantiate(entity.animatorProfile);
            _wayProfile.name = entity.animatorProfile.name + "_Runtime";
            _wayBlend = _wayProfile.blendInTime;
            _wayProfile.hideFlags = HideFlags.HideAndDontSave;
            _waySettings = ScriptableObject.CreateInstance<LR2KnifeSettings>();
            _waySettings.name = "KnifeWay_Runtime";
            _waySettings.hideFlags = HideFlags.HideAndDontSave;
            _waySettings.rigAsset = _wayProfile.settings[arms].rigAsset;
            _waySettings.link = _way;
            _wayProfile.settings.Insert(arms, _waySettings);
            int pose = LR2KnifeHoldSettings.Enabled ? _wayProfile.settings.FindIndex(l => l is PoseSamplerLayerSettings) : -1;
            if (pose >= 0)
            {
                var sampler = (PoseSamplerLayerSettings) _wayProfile.settings[pose];
                _holdSettings = ScriptableObject.CreateInstance<LR2KnifeHoldSettings>();
                _holdSettings.name = "KnifeHold_Runtime";
                _holdSettings.hideFlags = HideFlags.HideAndDontSave;
                _holdSettings.rigAsset = sampler.rigAsset;
                _holdSettings.pelvis = sampler.pelvis;
                _holdSettings.spine = sampler.spineRoot;
                _wayProfile.settings.Insert(pose + 1, _holdSettings);
                _holdOwn = _holdSettings.curveBlending;
            }
            int own = LR2Item.KeepProne ? _wayProfile.settings.FindIndex(l => l is PoseSamplerLayerSettings) : -1;
            if (own >= 0)
            {
                _sampler = (PoseSamplerLayerSettings) Instantiate(_wayProfile.settings[own]);
                _sampler.name = _wayProfile.settings[own].name + "_KnifeRuntime";
                _sampler.hideFlags = HideFlags.HideAndDontSave;
                _samplerOwn = _sampler.curveBlending;
                _wayProfile.settings[own] = _sampler;
            }
            entity.animatorProfile = _wayProfile;
        }

        /// <summary>The gun the knife came out over, or the one he fights with.</summary>
        private static LR2Item GunOf(SoldierController owner)
        {
            if (owner.IsQuickMelee && owner.MeleeReturnItem is LR2Firearm back) return back;
            foreach (var item in owner.Items)
                if (item is LR2Firearm gun) return gun;
            return null;
        }

        /// <summary>A layer that lays the body down with the gun: it works only while the Animator says prone.</summary>
        private static bool Lays(BlendingLayerSettings pose)
        {
            foreach (var blend in pose.curveBlending)
                if (blend.name == LR2PlayablesController.ProneCurve && blend.mode == ECurveBlendMode.Direct) return true;
            return false;
        }

        /// <summary>
        /// The AK-12, the AK-74N and the pistol lean the body with a pose layer of their own. The knife has none, and with the change of the
        /// profile it was gone in one frame: the eye jumped 12 cm. The knife takes the layer over and GuideKnife fades it out.
        /// Lying, every gun lays the spine down with such a layer, after its hold pose has set it up straight. The knife has none either: prone,
        /// he sat up 37 cm to stab, others saw and hit him there. It takes <paramref name="lies"/>'s and keeps it.
        /// </summary>
        private void LeanFrom(LR2Item item, LR2Item lies)
        {
            if (_wayProfile == null) return;
            foreach (var old in _lean) _wayProfile.settings.Remove(old);
            _lean.Clear();
            _leanAlpha.Clear();
            _leanStays.Clear();
            _leanAt = Time.time;
            _leanGoes = false;
            _samplerLying = SamplerMask(lies);
            var entity = (item != null ? item : lies) != null ? (item != null ? item : lies).GetComponent<FPSAnimatorEntity>() : null;
            if (entity == null || entity.animatorProfile == null || entity.animatorProfile.settings == null) return;
            int at = _holdSettings != null ? _wayProfile.settings.IndexOf(_holdSettings) + 1 : _wayProfile.settings.FindIndex(l => l is PoseSamplerLayerSettings) + 1;
            foreach (var layer in entity.animatorProfile.settings)
            {
                if (!(layer is BlendingLayerSettings pose) || pose.desiredPose == null) continue;
                bool stays = lies != null && Lays(pose);
                if (!stays && item == null) continue;
                if (!_leanOf.TryGetValue(pose, out var copy) || copy == null)
                {
                    copy = Instantiate(pose);
                    copy.name = pose.name + "_KnifeLean";
                    copy.hideFlags = HideFlags.HideAndDontSave;
                    _leanOf[pose] = copy;
                }
                copy.alpha = pose.alpha;
                _wayProfile.settings.Insert(at++, copy);
                _lean.Add(copy);
                _leanAlpha.Add(pose.alpha);
                _leanStays.Add(stays);
            }
        }

        /// <summary>
        /// Crawling, the gun's profile switches its upright spine off (FullBodyWeight). The knife's knows no such mask: a stab out of a crawl
        /// set the torso up, the eye from 0.15 to 0.8 m.
        /// </summary>
        private static List<CurveBlend> SamplerMask(LR2Item gun)
        {
            var entity = gun != null ? gun.GetComponent<FPSAnimatorEntity>() : null;
            if (entity == null || entity.animatorProfile == null || entity.animatorProfile.settings == null) return null;
            var sampler = entity.animatorProfile.settings.Find(l => l is PoseSamplerLayerSettings);
            return sampler != null && sampler.curveBlending.Count > 0 ? sampler.curveBlending : null;
        }

        /// <summary>The clip of the pose in which this item is held, or null.</summary>
        private static AnimationClip HoldClip(LR2Item item)
        {
            var entity = item != null ? item.GetComponent<FPSAnimatorEntity>() : null;
            if (entity == null || entity.animatorProfile == null || entity.animatorProfile.settings == null) return null;
            var sampler = entity.animatorProfile.settings.Find(l => l is PoseSamplerLayerSettings) as PoseSamplerLayerSettings;
            return sampler != null && sampler.poseToSample != null ? sampler.poseToSample.clip : null;
        }

        /// <summary><c>-lr2NoKnifeLook</c>: the way is laid into the driver's eye bone, as before.</summary>
        private static readonly bool TrueLook = !LR2RunFlags.HasFlag("-lr2NoKnifeLook");

        /// <summary>Where the knife has to be now. Runs before the animation graph.</summary>
        private void GuideKnife()
        {
            if (_way == null) return;
            if (_sampler != null)
            {
                bool lying = _samplerLying != null && Owner != null && (Owner.IsProning || Owner.DriverInProne);
                _sampler.curveBlending = lying ? _samplerLying : _samplerOwn;
                if (_holdSettings != null) _holdSettings.curveBlending = lying ? _samplerLying : _holdOwn;
            }
            _way.toView = 0f;
            _way.looks = TrueLook && Owner != null && !Owner.IsProning && !Owner.DriverInProne;      // lying, see toView
            if (Owner != null) _way.look = Quaternion.Euler(Owner.Pitch, Owner.Yaw, 0f);
            if (LR2Item.KeepProne && Owner != null && Owner.IsViewedFirstPerson && Owner.ViewCamera != null && Owner.Animator != null &&
                (Owner.IsProning || Owner.DriverInProne))
            {
                _way.toView = Mathf.Clamp01(Owner.Animator.GetFloat(FullBody));
                _way.view = Owner.ViewCamera.transform.rotation;
            }
            if (_lean.Count > 0)
            {
                // full weight means the gun's pose still, until the knife's has begun to come in
                float now = _playables is LR2PlayablesController poses ? Mathf.Clamp01(poses.HoldPoseWeight) : 1f;
                if (now < 1f || Time.time - _leanAt > 0.1f) _leanGoes = true;
                float old = _leanGoes ? 1f - now : 1f;
                for (int i = 0; i < _lean.Count; i++) _lean[i].alpha = _leanAlpha[i] * (_leanStays[i] ? 1f : old);
            }
            const float Lets = 0.05f, Takes = 0.25f;        // seconds until a stab has the knife to itself, and until the pack's motion is back
            float keep = 1f;
            LR2KnifeWay.Held(out _way.place, out _way.blade, out _way.roll);
            _way.elbow = LR2KnifeWay.Elbow;
            if (_stabAt >= 0f)
            {
                float t = Time.time - _stabAt;
                LR2KnifeWay.At(t, _drawnToStab, _lyingToStab, out _way.place, out _way.blade, out _way.roll);
                _way.elbow = LR2KnifeWay.RollElbow(t, _drawnToStab);
                keep = Time.time > _clipUntil ? Mathf.SmoothStep(0f, 1f, (Time.time - _clipUntil) / Takes) : _drawnToStab ? 0f : 1f - Mathf.SmoothStep(0f, 1f, t / Lets);
                if (_awayAt >= 0f) keep = 0f;
                else if (keep >= 1f && t > Lets) _stabAt = -1f;
            }
            _way.keep = keep;
            // put away out of a stab: the motion of the pack for it starts from the stab's clip, so the knife goes down on its own
            if (_awayAt >= 0f) _way.place += LR2KnifeWay.Away * ((1f - keep) * Mathf.SmoothStep(0f, 1f, (Time.time - _awayAt) / _awaySeconds));
        }

        // ------------------------------------------------------------------ B320: network hooks
        /// <summary>Server: before a strike is tested (time warp poses the hit boxes of the past here).</summary>
        public static System.Action<Combatant, Vector3, Vector3, float> NetBeforeStrike;
        /// <summary>Server: after the strike.</summary>
        public static System.Action NetAfterStrike;
        /// <summary>Server: the layers a rewound strike is tested against; 0 = the usual ones.</summary>
        public static int NetStrikeMask;

        private void Strike()
        {
            var owner = Owner;
            if (owner == null || owner.IsDead) return;
            if (owner.InputSource is LR2.Net.NetReplicaInput) return;    // somebody else's soldier on a client: the swing is for show, the server decides
            Vector3 origin = owner.AimOrigin, dir = owner.AimDirection;
            NetBeforeStrike?.Invoke(owner.Combatant, origin, dir, range + radius);
            try { StrikeNow(owner, origin, dir); }
            finally { NetAfterStrike?.Invoke(); }
        }

        private void StrikeNow(SoldierController owner, Vector3 origin, Vector3 dir)
        {
            int mask = NetStrikeMask != 0 ? NetStrikeMask : LR2Layers.ToMask(LR2Layers.Hitbox) | LR2Layers.EnvironmentMask;
            var hits = Physics.SphereCastAll(origin, radius, dir, range, mask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                var hb = hit.collider.GetComponent<Hitbox>();
                if (hb != null)
                {
                    if (hb.Combatant == owner.Combatant) continue; // own body
                    Vector3 point = hit.point == Vector3.zero ? hit.collider.bounds.center : hit.point;
                    var info = new DamageInfo
                    {
                        amount = damage,
                        type = DamageType.Melee,
                        attacker = owner.Combatant,
                        source = gameObject,
                        weaponName = "Knife",
                        point = point,
                        normal = -dir,
                        direction = dir,
                        distance = hit.distance,
                        force = 40f
                    };
                    // logged before the damage, so the row stands before the hit and the kill it causes
                    LogStrike(owner, hb.Combatant, point, hit.distance, "hit=soldier");
                    var victimSc = hb.Combatant != null ? hb.Combatant.GetComponent<SoldierController>() : null;
                    bool triedExec = victimSc != null && LR2Execution.EvaluateStrike(owner, victimSc, point);
                    hb.ApplyDamage(ref info);
                    if (triedExec && (hb.Owner == null || hb.Owner.IsAlive)) LR2Execution.DiscardPending(victimSc);
                    if (!LR2.World.KillcamDirector.IsPlaying && (Ballistics.NetHoldBlood == null || !Ballistics.NetHoldBlood(owner.Combatant)))
                        ImpactSystem.SpawnBlood(point, -dir, dir, false);
                    GameEvents.RaiseNoise(owner.Combatant, point, 8f, NoiseType.Impact);
                    return;
                }
                // a wall or prop first: the blade stops there
                LogStrike(owner, null, hit.distance > 0f ? hit.point : origin, hit.distance, "hit=world");
                ImpactSystem.SpawnBulletImpact(hit.point, hit.normal, dir, SurfaceDetector.Detect(hit.collider), false);
                GameEvents.RaiseNoise(owner.Combatant, hit.point, 6f, NoiseType.Impact);
                return;
            }
            LogStrike(owner, null, origin + dir * range, range, "hit=none");
        }

        private void LogStrike(SoldierController owner, Combatant target, Vector3 at, float distance, string result)
        {
            if (!GameEvents.WorldLogWanted) return;
            GameEvents.RaiseWorldLog(new WorldLogEvent
            {
                type = "MELEE_STRIKE", actor = owner.Combatant, target = target, position = at, size = distance,
                item = DisplayName, extra = result
            });
        }

        private void OnDestroy()
        {
            if (_attackRuntime != null) Destroy(_attackRuntime);
            if (_waySettings != null) Destroy(_waySettings);
            if (_holdSettings != null) Destroy(_holdSettings);
            if (_sampler != null) Destroy(_sampler);
            foreach (var copy in _leanOf.Values)
                if (copy != null) Destroy(copy);
            if (_wayProfile != null) Destroy(_wayProfile);
        }
    }
}
