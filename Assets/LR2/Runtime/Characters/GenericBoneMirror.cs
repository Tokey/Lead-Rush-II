using System.Collections.Generic;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// Shows the military soldier mesh in place of Kinemation's robot (FPSGenericPlayer). The robot stays the real,
    /// invisible character: Kinemation animates it and its IK puts the robot's hands on the gun. Every LateUpdate after
    /// that, each mapped bone of the visual skeleton takes its robot bone's world rotation through an offset measured in a
    /// shared T-pose (LR2MilitaryVisualBuilder), and the visual arms and legs are solved so wrists and ankles land on the
    /// robot's.
    ///
    /// Hands and fingers get one more step. The two skeletons do not rest their hands the same way (the Mixamo thumb sits at
    /// an angle in its bind pose), so a copied rotation can point a finger somewhere else: the left thumb stood straight up
    /// over the handguard and into the iron sight, 36-38 mm from the robot's thumb. After the copy, each visual hand and
    /// finger bone is swung to point the same way as its robot twin (joint to next joint). The robot's fingers are
    /// Kinemation's grip, so the visible fingers close on the gun the same way.
    /// </summary>
    [DefaultExecutionOrder(550)]
    public class GenericBoneMirror : MonoBehaviour
    {
        [SerializeField] private GameObject visualRoot;
        [SerializeField] private Transform driverHips;
        [SerializeField] private Transform visualHips;
        [SerializeField] private Transform[] driverBones = System.Array.Empty<Transform>();
        [SerializeField] private Transform[] visualBones = System.Array.Empty<Transform>();
        [SerializeField] private HumanBodyBones[] boneIds = System.Array.Empty<HumanBodyBones>();
        [SerializeField] private Quaternion[] bindOffsets = System.Array.Empty<Quaternion>();
        [SerializeField] private int[] fingerBoneIndices = System.Array.Empty<int>();

        [Header("Hand & Foot IK")]
        [SerializeField] private Transform dLHand;
        [SerializeField] private Transform dRHand;
        [SerializeField] private Transform vLUpper, vLLower, vLHand;
        [SerializeField] private Transform vRUpper, vRLower, vRHand;
        [SerializeField] private Quaternion lHandBindOffset = Quaternion.identity;
        [SerializeField] private Quaternion rHandBindOffset = Quaternion.identity;

        [SerializeField] private Transform dLFoot, dRFoot;
        [SerializeField] private Transform vLThigh, vLShin, vLFoot;
        [SerializeField] private Transform vRThigh, vRShin, vRFoot;
        [SerializeField] private Quaternion lFootBindOffset = Quaternion.identity;
        [SerializeField] private Quaternion rFootBindOffset = Quaternion.identity;

        [Header("First-Person Clearance")]
        [SerializeField, Range(0f, 0.20f)] private float firstPersonBodyBack = 0.045f;
        [Tooltip("Size the visible hands to the robot's hands (wrist to middle knuckle). The military hands are bigger: with the " +
                 "same finger directions their thumb still rose beside the rear sight in ADS, where Kinemation's own hand stays below it.")]
        [SerializeField] private bool matchRobotHandSize = true;

        /// <summary>A visual finger bone: copied from its robot twin, then turned to point the same way (joint to next joint).</summary>
        private struct AimedBone
        {
            public Transform driver, driverNext, visual, visualNext;
            public Quaternion offset;
        }

        /// <summary>The bones that define a palm: wrist, and the index, middle and little finger knuckles.</summary>
        private struct Palm
        {
            public Transform dHand, dIndex, dMiddle, dLittle, vHand, vIndex, vMiddle, vLittle;
        }

        private static readonly string[] FingerWords = { "thumb", "index", "middle", "ring", "little", "pinky" };

        private SoldierController _soldier;
        private SoldierRagdoll _ragdoll;
        private HitReactions _hitReactions;
        private LR2.AI.BotController _bot;
        private int _throttleSlot;
        private Transform _vChest;
        private AimedBone[] _aimedBones;
        private Palm _leftPalm, _rightPalm;
        private JumpViewDamper _jumpDamper;
        private LR2TriggerFinger _triggerFinger;
        private LR2BodyLife _life;              // realism: what only the eye gets, on top of the mirrored pose
        private Transform _vNeck, _vHead, _vSpine;
        private Vector3 _vSpineAt;              // the spine's own place in the visible hips
        private Transform _vSpine1, _vSpine2;   // chest and upper chest above it, when the legs share their twist over them
        private Vector3 _vSpine1At, _vSpine2At;
        private int _hipsIndex = -1;
        private bool _headSought;

        public GameObject VisualRoot => visualRoot;
        /// <summary>The drawn-only life on top of this mirror (null before the first frame).</summary>
        public LR2BodyLife Life => _life;
        public Transform VisualHips => visualHips;
        /// <summary>The visible chest bone the 3rd-person hit flinch bends (killcam undoes it for the replayed killer).</summary>
        public Transform VisualChest => _vChest;
        public float FirstPersonBodyBack => firstPersonBodyBack;
        public Transform VisualLeftUpperArm => vLUpper;
        public Transform VisualLeftLowerArm => vLLower;
        public Transform VisualLeftHand => vLHand;
        public Transform VisualRightUpperArm => vRUpper;
        public Transform VisualRightLowerArm => vRLower;
        public Transform VisualRightHand => vRHand;
        public Vector3 VisualEyePosition
        {
            get
            {
                var head = GetVisualBone(HumanBodyBones.Head);
                return head != null ? head.position + head.up * 0.08f : transform.position + Vector3.up * 1.55f;
            }
        }
        public int MappedBoneCount => driverBones != null ? driverBones.Length : 0;
        public int MappedFingerCount => fingerBoneIndices != null ? fingerBoneIndices.Length : 0;
        public float HandErrorLeft { get; private set; }
        public float HandErrorRight { get; private set; }

        public Transform GetVisualBone(HumanBodyBones bone)
        {
            int i = IndexOf(bone);
            return i >= 0 ? visualBones[i] : null;
        }

        private int IndexOf(HumanBodyBones bone)
        {
            if (boneIds == null || visualBones == null || driverBones == null) return -1;
            int n = Mathf.Min(boneIds.Length, Mathf.Min(visualBones.Length, driverBones.Length));
            for (int i = 0; i < n; i++)
                if (boneIds[i] == bone) return i;
            return -1;
        }

        public void Configure(
            GameObject visualRootObj,
            Transform drvHips, Transform visHips,
            Transform[] drvBones, Transform[] visBones, HumanBodyBones[] ids, Quaternion[] offsets, int[] fingerIdx,
            Transform dlh, Transform drh, Transform vlu, Transform vll, Transform vlh, Transform vru, Transform vrl, Transform vrh,
            Quaternion lHandOff, Quaternion rHandOff,
            Transform dlf, Transform drf, Transform vlt, Transform vls, Transform vlf, Transform vrt, Transform vrs, Transform vrf,
            Quaternion lFootOff, Quaternion rFootOff)
        {
            visualRoot = visualRootObj;
            driverHips = drvHips;
            visualHips = visHips;
            driverBones = drvBones ?? System.Array.Empty<Transform>();
            visualBones = visBones ?? System.Array.Empty<Transform>();
            boneIds = ids ?? System.Array.Empty<HumanBodyBones>();
            bindOffsets = offsets ?? System.Array.Empty<Quaternion>();
            fingerBoneIndices = fingerIdx ?? System.Array.Empty<int>();
            dLHand = dlh; dRHand = drh;
            vLUpper = vlu; vLLower = vll; vLHand = vlh;
            vRUpper = vru; vRLower = vrl; vRHand = vrh;
            lHandBindOffset = lHandOff; rHandBindOffset = rHandOff;
            dLFoot = dlf; dRFoot = drf;
            vLThigh = vlt; vLShin = vls; vLFoot = vlf;
            vRThigh = vrt; vRShin = vrs; vRFoot = vrf;
            lFootBindOffset = lFootOff; rFootBindOffset = rFootOff;
            _aimedBones = null;
        }

        private void Awake()
        {
            _soldier = GetComponent<SoldierController>();
            _ragdoll = GetComponent<SoldierRagdoll>();
            _hitReactions = GetComponent<HitReactions>();
            _bot = GetComponent<LR2.AI.BotController>();
            _throttleSlot = Mathf.Abs(GetHashCode()) % 3;
            _vChest = GetVisualBone(HumanBodyBones.UpperChest) ?? GetVisualBone(HumanBodyBones.Chest);
        }

        private void LateUpdate()
        {
            // (a roll moves the hit boxes far: every frame)
            if (_bot != null && _bot.IsDistantOffscreenThrottled && (Time.frameCount + _throttleSlot) % 3 != 0 &&
                (_soldier == null || _soldier.Movement == null || _soldier.Movement.State != SoldierMoveState.Rolling) &&
                !LR2Execution.IsParticipant(_soldier))
            {
                _life?.Hold();
                return;
            }
            if (visualRoot == null || driverHips == null || visualHips == null) return;
            ShouldersBack();
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;
            if (_life == null && _soldier != null && _soldier.Body != null) _life = new LR2BodyLife(_soldier, this);

            // B233: the local player's jump damper (it runs earlier in LateUpdate and moves the driver's hips)
            // B274: with the body on every soldier has one, so that the killcam shows the jump the player would see
            if (_jumpDamper == null && _soldier != null && (_soldier.IsLocalPlayer || _soldier.Body != null))
            {
                _jumpDamper = gameObject.AddComponent<JumpViewDamper>();
                _jumpDamper.Configure(_soldier, driverHips);
            }

            Vector3 fromWall = _soldier != null && _soldier.EyeWall != null ? _soldier.EyeWall.Shift : Vector3.zero;      // the eye stopped at a wall: the body with it
            visualHips.position = driverHips.position + fromWall;
            int count = Mathf.Min(driverBones.Length, Mathf.Min(visualBones.Length, bindOffsets.Length));
            for (int i = 0; i < count; i++)
            {
                var db = driverBones[i];
                var vb = visualBones[i];
                if (db == null || vb == null) continue;
                vb.rotation = db.rotation * bindOffsets[i];
            }

            // B354: the captured legs turn and shift the pelvis alone. The visible spine starts where it would without that, so chest,
            // eye and hands stay together.
            var legs = _soldier != null ? _soldier.Legs : null;
            if (_vSpine1 != null) _vSpine1.localPosition = _vSpine1At;
            if (_vSpine2 != null) _vSpine2.localPosition = _vSpine2At;
            // (in a roll the legs may still be fading out: their clip hips stand upright, the roll's do not)
            if (legs != null && legs.PelvisMoved && !_soldier.IsDead && (_soldier.Falls == null || !_soldier.Falls.Rolls))
            {
                if (_vSpine == null)
                {
                    _vSpine = GetVisualBone(HumanBodyBones.Spine);
                    _vSpineAt = _vSpine != null ? _vSpine.localPosition : Vector3.zero;
                    _hipsIndex = IndexOf(HumanBodyBones.Hips);
                    var chest = GetVisualBone(HumanBodyBones.Chest);
                    var upper = GetVisualBone(HumanBodyBones.UpperChest);
                    if (chest != null && chest.parent == _vSpine) { _vSpine1 = chest; _vSpine1At = chest.localPosition; }
                    if (_vSpine1 != null && upper != null && upper.parent == _vSpine1) { _vSpine2 = upper; _vSpine2At = upper.localPosition; }
                }
                if (_vSpine != null && _vSpine.parent == visualHips && _hipsIndex >= 0 && _hipsIndex < bindOffsets.Length)
                {
                    Vector3 shift = _soldier.Body != null ? _soldier.Body.HipsShift : Vector3.zero;
                    if (_soldier.Falls != null) shift += _soldier.Falls.PelvisShift;     // a landing brings the whole body down
                    Vector3 local = Vector3.Scale(_vSpineAt, visualHips.lossyScale);
                    Vector3 spine = legs.ClipHips + shift + legs.ClipHipsTurn * bindOffsets[_hipsIndex] * local + fromWall;
                    if (!legs.SpineShared || _vSpine1 == null) _vSpine.position = spine;
                    else
                    {
                        // the joints below the upper chest share twist and way of the pelvis (LR2Legs.Share): each keeps its share of
                        // the way and gives the rest up, and the topmost is where it would be without the legs
                        Vector3 first = _vSpine1.position - _vSpine.position;
                        Vector3 second = _vSpine2 != null ? _vSpine2.position - _vSpine1.position : Vector3.zero;
                        Vector3 chest = spine + Quaternion.Inverse(legs.SpineDelta0) * first;
                        _vSpine.position = spine + legs.SpineShift0;
                        if (_vSpine2 == null) _vSpine1.position = chest;
                        else
                        {
                            _vSpine1.position = chest + legs.SpineShift1;
                            _vSpine2.position = chest + Quaternion.Inverse(legs.SpineDelta1) * second;
                        }
                    }
                }
            }
            else if (_vSpine != null) _vSpine.localPosition = _vSpineAt;

            // A ragdolled body only mirrors the live ragdoll bones; there is no gun to hold.
            bool dead = (_ragdoll != null && _ragdoll.IsActive) || (_soldier != null && _soldier.IsDead);
            if (dead) { _life?.PoseDead(); return; }

            // B274: the head keeps its eyes on the target while the torso gives way, and the neck whips on its own; half of it
            // is done by the neck
            var body = _soldier != null ? _soldier.Body : null;
            if (body != null && body.HeadTurn != Quaternion.identity)
            {
                if (!_headSought) { _headSought = true; _vNeck = GetVisualBone(HumanBodyBones.Neck); _vHead = GetVisualBone(HumanBodyBones.Head); }
                if (_vHead != null)
                {
                    Quaternion own = _vHead.rotation;
                    if (_vNeck != null) _vNeck.rotation = Quaternion.Slerp(Quaternion.identity, body.HeadTurn, 0.5f) * _vNeck.rotation;
                    _vHead.rotation = body.HeadTurn * own;
                }
            }

            bool firstPerson = _soldier != null && _soldier.IsViewedFirstPerson;
            if (firstPerson && firstPersonBodyBack > 0f)
                visualHips.position -= transform.forward * firstPersonBodyBack;
            else if (!firstPerson && _hitReactions != null && _hitReactions.isActiveAndEnabled && _vChest != null)
                _vChest.rotation = _hitReactions.SpineFlinch * _vChest.rotation;

            SlideReach(firstPerson);                    // (its shoulders were put back at the top)
            if (dRHand != null && vRUpper != null && vRLower != null && vRHand != null)
            {
                RetargetProxy.Solve(vRUpper, vRLower, vRHand, dRHand.position, dRHand.rotation * rHandBindOffset, 1f);
                HandErrorRight = Vector3.Distance(vRHand.position, dRHand.position);
            }
            if (dLHand != null && vLUpper != null && vLLower != null && vLHand != null)
            {
                RetargetProxy.Solve(vLUpper, vLLower, vLHand, dLHand.position, dLHand.rotation * lHandBindOffset, 1f);
                HandErrorLeft = Vector3.Distance(vLHand.position, dLHand.position);
            }

            // The arm solve set the wrists from the T-pose offset, which leaves the palm rolled (thumb on top of the
            // handguard). Turn each palm to match the robot's, then set the fingers again, parents first.
            if (_aimedBones == null)
            {
                _aimedBones = BuildAimedBones(count);
                _leftPalm = MakePalm(dLHand, vLHand, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftLittleProximal);
                _rightPalm = MakePalm(dRHand, vRHand, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightLittleProximal);
                if (matchRobotHandSize)
                {
                    MatchHandSize(_leftPalm);
                    MatchHandSize(_rightPalm);
                }
                if (LR2TriggerFinger.Enabled)
                {
                    var tip = GetVisualBone(HumanBodyBones.RightIndexDistal);
                    _triggerFinger = new LR2TriggerFinger(GetVisualBone(HumanBodyBones.RightIndexProximal),
                        GetVisualBone(HumanBodyBones.RightIndexIntermediate), tip, tip != null ? NextJoint(tip) : null);
                }
            }
            AlignPalm(_leftPalm);
            AlignPalm(_rightPalm);
            foreach (var b in _aimedBones)
            {
                if (b.visual == null || b.driver == null) continue;
                b.visual.rotation = b.driver.rotation * b.offset;
                if (b.driverNext == null || b.visualNext == null) continue;
                Vector3 want = b.driverNext.position - b.driver.position;
                Vector3 have = b.visualNext.position - b.visual.position;
                if (want.sqrMagnitude < 1e-10f || have.sqrMagnitude < 1e-10f) continue;
                b.visual.rotation = Quaternion.FromToRotation(have, want) * b.visual.rotation;
            }
            _triggerFinger?.Apply(_soldier);   // B60e

            // Feet go onto the robot's feet in world space (no foot sliding from the different leg lengths). The jump damper
            // moved the whole robot; the feet stay where the animation put them, so the legs take up the difference.
            Vector3 feetBack = _jumpDamper != null ? _jumpDamper.Shift : Vector3.zero;
            if (legs != null) feetBack *= 1f - legs.Weight;          // these legs are placed in the world, after the damper
            if (_soldier != null && _soldier.Falls != null) feetBack *= 1f - _soldier.Falls.LegWeight;
            if (body != null) feetBack += body.HipsShift;
            if (dLFoot != null && vLThigh != null && vLShin != null && vLFoot != null)
                RetargetProxy.Solve(vLThigh, vLShin, vLFoot, StairFoot(0, legs, dLFoot.position - feetBack), dLFoot.rotation * lFootBindOffset, 1f);
            if (dRFoot != null && vRThigh != null && vRShin != null && vRFoot != null)
                RetargetProxy.Solve(vRThigh, vRShin, vRFoot, StairFoot(1, legs, dRFoot.position - feetBack), dRFoot.rotation * rFootBindOffset, 1f);
            _life?.Pose();
            if (!firstPerson) Crawl();
        }

        // -lr2NoCrawlHold: the rifle goes through the ground in a crawl, as before
        private static readonly bool CrawlHolds = !LR2.Core.LR2RunFlags.HasFlag("-lr2NoCrawlHold");
        private const float CrawlOver = 0.022f, CrawlRoll = 72f, CrawlRise = 3f, CrawlMost = 0.4f;     // metres over the ground, degrees, degrees, metres
        private float _crawl;
        private LR2.Core.LR2Glide _crawlGround;
        private int _crawlFrame = -10;
        private Transform _crawlGun;
        private Vector3 _crawlGunAt;
        private Quaternion _crawlGunTurn;
        private bool _crawlListens;

        /// <summary>
        /// The crawl clip was made without a gun: the arms went along the ground and the rifle hung nose down 15 to 25 cm inside it, for
        /// others he crawled with empty hands. In the crawl the rifle now lies flat in the right hand, its magazine to the outside, and
        /// whatever he does lying down no part of the gun goes into the ground. Only what others see; gun and hands go back before play
        /// reads them, and his own view and the hit boxes are as they were.
        /// </summary>
        private void Crawl()
        {
            if (!CrawlHolds || _soldier == null || _soldier.Movement == null || vRHand == null || vLHand == null) return;
            bool lies = _soldier.Movement.Stance == SoldierStance.Prone || _soldier.ProneWeightEffective > 0.05f;
            var gun = lies && !LR2Execution.IsParticipant(_soldier) ? _soldier.ActiveFirearm : null;
            if (gun == null || gun.Muzzle == null) { _crawl = 0f; return; }
            Transform t = gun.transform;
            t.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
            t.GetLocalPositionAndRotation(out Vector3 ownAt, out Quaternion ownTurn);
            if (!Physics.Raycast(new Vector3(at.x, _soldier.transform.position.y + 0.9f, at.z), Vector3.down, out var hit, 1.8f, LR2.Core.LR2Layers.GroundMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.5f) return;
            float dt = Time.frameCount - _crawlFrame > 3 ? 0f : Mathf.Min(Time.deltaTime, 0.05f);
            if (Time.frameCount - _crawlFrame > 3) { _crawlGround = new LR2.Core.LR2Glide(hit.point.y); _crawl = 0f; }
            else _crawlGround.Step(hit.point.y, 0.05f, dt, 0.001f);
            _crawlFrame = Time.frameCount;
            bool moves = _soldier.ProneWeightEffective > 0.5f && !_soldier.IsReloading && !_soldier.IsSwitchingWeapon && !gun.FiringNow;
            float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_soldier.FullBodyWeightEffective));
            _crawl = Mathf.MoveTowards(_crawl, moves ? w : 0f, dt / 0.15f);

            vRHand.GetPositionAndRotation(out Vector3 rAt, out Quaternion rTurn);
            vLHand.GetPositionAndRotation(out Vector3 lAt, out Quaternion lTurn);
            Vector3 up = hit.normal;
            Quaternion by = Quaternion.identity;
            if (_crawl > 0.001f)
            {
                Vector3 barrel = gun.Muzzle.forward, way = Vector3.ProjectOnPlane(barrel, up), ahead = Vector3.ProjectOnPlane(_soldier.transform.forward, up);
                // nearly straight down it has no heading: then the way he lies
                way = Vector3.Slerp(ahead.normalized, way.normalized, Mathf.Clamp01(way.magnitude * 2f - 0.4f));
                Quaternion flat = Quaternion.LookRotation(way, up) * Quaternion.Euler(-CrawlRise, 0f, CrawlRoll);
                Quaternion now = Quaternion.LookRotation(barrel, gun.Muzzle.up);
                by = Quaternion.Slerp(Quaternion.identity, flat * Quaternion.Inverse(now), _crawl);
            }
            Vector3 to = rAt + by * (at - rAt);
            t.SetPositionAndRotation(to, by * turn);
            float rise = 0f;
            if (LR2GunShape.Lowest(t, !gun.IsReloading, out Vector3 low))
            {
                float floor = _crawlGround.x - ((low.x - hit.point.x) * up.x + (low.z - hit.point.z) * up.z) / up.y;
                rise = Mathf.Clamp(floor + CrawlOver - low.y, 0f, CrawlMost);
            }
            if (rise <= 0f && _crawl <= 0.001f) { t.SetLocalPositionAndRotation(ownAt, ownTurn); return; }
            Keep(t, ownAt, ownTurn);
            Vector3 lift = Vector3.up * rise;
            t.position = to + lift;
            RetargetProxy.Solve(vRUpper, vRLower, vRHand, rAt + lift, by * rTurn, 1f);
            // the left hand goes with the gun while it holds it; in the crawl it has its own way over the ground
            float holds = 1f - _crawl;
            Vector3 left = Vector3.Lerp(lAt, rAt + lift + by * (lAt - rAt), holds);
            RetargetProxy.Solve(vLUpper, vLLower, vLHand, left, Quaternion.Slerp(Quaternion.identity, by, holds) * lTurn, 1f);
        }

        private void Keep(Transform gun, Vector3 at, Quaternion turn)
        {
            _crawlGun = gun;
            _crawlGunAt = at;
            _crawlGunTurn = turn;
            if (_crawlListens || _soldier.Combatant == null) return;
            _crawlListens = true;
            // first in the line: the life on top of this pose puts its own share back after it
            _soldier.Combatant.FrameStart = (System.Action)GunBack + _soldier.Combatant.FrameStart;
        }

        private void GunBack()
        {
            if (_crawlGun != null) _crawlGun.SetLocalPositionAndRotation(_crawlGunAt, _crawlGunTurn);
            _crawlGun = null;
        }

        // -lr2NoStairSwing: the drawn feet are the robot's, whips and all
        private static readonly bool StairSwings = !LR2.Core.LR2RunFlags.HasFlag("-lr2NoStairSwing");
        private const float SwingMost = 12f, SwingSoft = 0.022f, SwingGraze = 0.07f, SwingBack = 0.03f;
        private struct DrawnFoot { public Vector3 off, at; public int frame; }
        private DrawnFoot _leftFoot, _rightFoot;

        /// <summary>
        /// On a flight a swinging foot of the robot can go 85 cm in four frames to catch the first tread, or jump a whole riser. The drawn
        /// foot follows it at no more than <see cref="SwingMost"/> metres a second against the body and takes its height softly; a
        /// planted one gives up what is left at once. Only what is seen: the hit boxes stay with the robot.
        /// </summary>
        private Vector3 StairFoot(int side, LR2Legs legs, Vector3 to)
        {
            if (!StairSwings || legs == null) return to;
            ref DrawnFoot f = ref side == 0 ? ref _leftFoot : ref _rightFoot;
            Vector3 want = transform.InverseTransformPoint(to);
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (Time.frameCount - f.frame > 3 || (want - f.at).sqrMagnitude > 2.25f) f.off = Vector3.zero;
            else if (legs.OnFlight && !legs.Nailed(side))
            {
                Vector3 at = Vector3.MoveTowards(new Vector3(f.at.x, 0f, f.at.z), new Vector3(want.x, 0f, want.z), SwingMost * dt);
                at.y = Mathf.Max(Mathf.Lerp(f.at.y, want.y, 1f - Mathf.Exp(-dt / SwingSoft)), want.y - SwingGraze);
                f.off = at - want;
            }
            else f.off *= Mathf.Exp(-dt / SwingBack);
            f.frame = Time.frameCount;
            f.at = want + f.off;
            return transform.TransformPoint(f.at);
        }

        // -lr2NoSlideReach: the hand leaves the gun for a quarter second at the start of a slide, as before
        private static readonly bool SlideReaches = !LR2.Core.LR2RunFlags.HasFlag("-lr2NoSlideReach");
        private LR2SlidePose _slidePose;
        private bool _slidePoseSought, _reached;
        private Vector3 _leftShoulderAt, _rightShoulderAt;

        /// <summary>
        /// Into a slide the eye comes down later than the hips, and the gun stays with the eye: it was up to 20 cm farther than the
        /// arm reaches, and hung there without a hand on it. In his own view the shoulder (behind the camera) goes along.
        /// </summary>
        private void SlideReach(bool firstPerson)
        {
            if (vLUpper == null || vRUpper == null || vLLower == null || vRLower == null || vLHand == null || vRHand == null || dLHand == null || dRHand == null) return;
            if (!_slidePoseSought) { _slidePoseSought = true; _slidePose = GetComponent<LR2SlidePose>(); }
            if (!SlideReaches || !firstPerson || _slidePose == null || !_slidePose.Active) return;
            _leftShoulderAt = vLUpper.localPosition;
            _rightShoulderAt = vRUpper.localPosition;
            _reached = true;
            Bring(vLUpper, vLLower, vLHand, dLHand.position);
            Bring(vRUpper, vRLower, vRHand, dRHand.position);
        }

        private void ShouldersBack()
        {
            if (!_reached) return;
            vLUpper.localPosition = _leftShoulderAt;
            vRUpper.localPosition = _rightShoulderAt;
            _reached = false;
        }

        private static void Bring(Transform upper, Transform lower, Transform hand, Vector3 target)
        {
            float most = 0.985f * (Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position));
            Vector3 way = target - upper.position;
            float far = way.magnitude;
            if (far > most) upper.position += way * (1f - most / far);
        }

        /// <summary>Every finger bone, ordered so parents come first.</summary>
        private AimedBone[] BuildAimedBones(int count)
        {
            var fingers = new List<KeyValuePair<int, AimedBone>>(30);
            if (fingerBoneIndices != null)
            {
                foreach (int idx in fingerBoneIndices)
                {
                    if (idx < 0 || idx >= count) continue;
                    var db = driverBones[idx];
                    var vb = visualBones[idx];
                    if (db == null || vb == null) continue;
                    fingers.Add(new KeyValuePair<int, AimedBone>(Depth(vb), new AimedBone
                    {
                        driver = db, driverNext = NextJoint(db), visual = vb, visualNext = NextJoint(vb), offset = bindOffsets[idx],
                    }));
                }
            }
            fingers.Sort((a, b) => a.Key.CompareTo(b.Key));
            var list = new AimedBone[fingers.Count];
            for (int i = 0; i < list.Length; i++) list[i] = fingers[i].Value;
            return list;
        }

        private Palm MakePalm(Transform driverHand, Transform visualHand, HumanBodyBones index, HumanBodyBones middle, HumanBodyBones little)
        {
            int i = IndexOf(index), m = IndexOf(middle), l = IndexOf(little);
            if (i < 0 || m < 0 || l < 0) return default;
            return new Palm
            {
                dHand = driverHand, dIndex = driverBones[i], dMiddle = driverBones[m], dLittle = driverBones[l],
                vHand = visualHand, vIndex = visualBones[i], vMiddle = visualBones[m], vLittle = visualBones[l],
            };
        }

        /// <summary>Scales the visual hand (and so its fingers) once, so wrist to middle knuckle is as long as the robot's.</summary>
        private static void MatchHandSize(in Palm p)
        {
            if (p.dHand == null || p.dMiddle == null || p.vHand == null || p.vMiddle == null) return;
            float robot = Vector3.Distance(p.dHand.position, p.dMiddle.position);
            float visual = Vector3.Distance(p.vHand.position, p.vMiddle.position);
            if (robot < 1e-4f || visual < 1e-4f) return;
            p.vHand.localScale *= Mathf.Clamp(robot / visual, 0.6f, 1.4f);
        }

        /// <summary>Turns the visual hand about its wrist so its palm frame (wrist to middle knuckle, knuckle line) matches the robot's.</summary>
        private static void AlignPalm(in Palm p)
        {
            if (p.dHand == null || p.dIndex == null || p.dMiddle == null || p.dLittle == null ||
                p.vHand == null || p.vIndex == null || p.vMiddle == null || p.vLittle == null) return;
            if (!PalmFrame(p.dHand.position, p.dMiddle.position, p.dIndex.position, p.dLittle.position, out var robot)) return;
            if (!PalmFrame(p.vHand.position, p.vMiddle.position, p.vIndex.position, p.vLittle.position, out var visual)) return;
            p.vHand.rotation = robot * Quaternion.Inverse(visual) * p.vHand.rotation;
        }

        private static bool PalmFrame(Vector3 wrist, Vector3 middle, Vector3 index, Vector3 little, out Quaternion frame)
        {
            Vector3 forward = middle - wrist;
            Vector3 normal = Vector3.Cross(forward, little - index);
            frame = Quaternion.identity;
            if (forward.sqrMagnitude < 1e-10f || normal.sqrMagnitude < 1e-10f) return false;
            frame = Quaternion.LookRotation(forward, normal);
            return true;
        }

        /// <summary>The next joint of a finger: the child that continues the same finger (or its tip end bone).</summary>
        private static Transform NextJoint(Transform bone)
        {
            if (bone.childCount == 0) return null;
            string name = bone.name.ToLowerInvariant();
            foreach (var word in FingerWords)
            {
                if (!name.Contains(word)) continue;
                for (int i = 0; i < bone.childCount; i++)
                    if (bone.GetChild(i).name.ToLowerInvariant().Contains(word)) return bone.GetChild(i);
            }
            return bone.GetChild(0);
        }

        private static int Depth(Transform t)
        {
            int depth = 0;
            for (var p = t.parent; p != null; p = p.parent) depth++;
            return depth;
        }
    }
}
