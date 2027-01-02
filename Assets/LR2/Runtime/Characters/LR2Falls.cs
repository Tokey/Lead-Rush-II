using System.Diagnostics;
using LR2.AI;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// Falls and landings (user 12-24: "When jumping from high places, need a proper anim for that"; <c>-lr2NoFalls</c> is the way
    /// of before). In the air the legs come up, the trunk leans and the gun lags, a long fall flails a little, and just before the
    /// ground the legs reach for it. A landing is graded by the height (<see cref="LR2FallCurves"/>): a soft one takes it in the
    /// knees, a heavy one goes down on the left hand with the gun against the ribs. The clip has one frame for the whole air.
    ///
    /// Eye and gun are put exactly where they were, moved only by what this adds to the view (drop, nod, the dip of the gun, the
    /// last three fading in the sight), so the lean of the trunk never changes the line of the shot. Like the body springs it takes
    /// its pose out of the skeleton again before Kinemation reads it (<see cref="PutBack"/>).
    /// </summary>
    [DefaultExecutionOrder(127)]    // LateUpdate: after the legs (125), before the contact (129), the body springs (130) and the visible mesh (550)
    [DisallowMultipleComponent]
    public sealed class LR2Falls : MonoBehaviour
    {
        private const float Tau = 0.06f;                    // every weight goes over so softly (LR2Glide)
        private const float GroundSee = 8f;                 // metres below the feet that the ground is looked for
        private const float WristHeight = 0.04f;            // the wrist of a hand that lies flat on the ground
        private const float MostLean = 72f;

        private static readonly HumanBodyBones[] LeftFingers =
        {
            HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate,
            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate
        };

        private struct Joint { public Transform t; public Vector3 p; public Quaternion r; }

        private const float RollIn = 0.12f, RollOutFrom = 0.55f, RollCut = 0.12f;
        private const float LeastOverGround = 0.12f;       // hips, chest and head of a roll, over the ground
        // the eye of a roll (SPEC_FALLS 6.5) by the setting "Roll view": degrees down, degrees of bank to the left, metres down
        private static readonly float[] RollPitch = { 35f, 12f, 0f }, RollBank = { 12f, 0f, 0f }, RollDrop = { 0.95f, 0.70f, 0.35f };

        private sealed class Limb
        {
            public Transform top, mid, end, toes;
            public float topLength, midLength;
        }

        private SoldierController _soldier;
        private SoldierMovement _movement;
        private BotController _bot;
        private GenericBoneMirror _mirror;
        private Transform _hips, _neck, _gun;
        private readonly Transform[] _spine = new Transform[3];
        private int _spineCount;
        private readonly Limb[] _legs = { new Limb(), new Limb() }, _arms = { new Limb(), new Limb() };
        private Transform _indexAt, _middleAt, _littleAt;
        private readonly Transform[] _fingers = new Transform[8], _fingerEnds = new Transform[8];
        private bool _ready;

        private readonly Joint[] _held = new Joint[64];
        private int _heldCount;

        // in the air
        private LR2Glide _air, _long, _reach;
        private bool _wasAir;
        private int _lead;                                  // 0 the left leg was in front at take-off, 1 the right
        private float _noiseAt;
        private int _noise;
        // where things weigh little a jump lasts seconds: the body goes with the flight instead of holding one pose (Earth: as it was)
        private bool _light;
        private float _slow = 1f;                           // how many times longer the same way down takes here
        private float _wentUp;                              // the upward speed he left the ground with
        private LR2Glide _flight;                           // 1 on the way up, 0 at the top, -1 on the way down
        private float _swim;                                // radians of the slow motion of legs and trunk

        // the landing
        private int _landing, _touched = -1;                // _touched: the landing the feet and the hand spot belong to
        private readonly Vector3[] _plant = new Vector3[2]; // in the soldier's frame at touch-down, from his feet
        private float _plantYaw, _handGround;
        private Vector3 _handSpot;
        private bool _hasHandSpot;
        private LR2Glide _moving, _extraLean, _extraDrop;

        // channels: set from the curves while a landing runs, die away by themselves when it is cut off
        private float _depth, _lean, _eyeDrop, _nod, _bank, _gunDown, _gunDip, _hand, _away, _plantWeight;

        // the foot at rest, for a level foot in the air and the height of an ankle
        private readonly Quaternion[] _level = new Quaternion[2];
        private float _ankle = 0.1f;
        private bool _haveLevel;

        // the roll
        private readonly Transform[] _rollBones = new Transform[LR2FallData.BoneCount];
        private readonly LR2FallPose _roll = new LR2FallPose();
        private bool _rolled;                               // the pose has a roll running or dying away
        private float _rollClock, _rollCut, _floor;
        // the last pose before a roll, in the yaw frame (bones and hips) and in the eye's (gun): the roll starts from it
        private readonly Quaternion[] _from = new Quaternion[LR2FallData.BoneCount], _now = new Quaternion[LR2FallData.BoneCount];
        private Quaternion _fromHipsTurn, _fromGunTurn;
        private Vector3 _fromHips, _fromGun;
        private bool _haveFrom;
        private float _carryDrop, _carryPitch, _carryBank, _shownDrop, _shownBank;

        private static long s_ticks, s_frames;
        /// <summary>Checks: the mean cost of one soldier's frame with a pose.</summary>
        public static float MeanMicroseconds => s_frames == 0 ? 0f : (float)(s_ticks * 1e6 / Stopwatch.Frequency / s_frames);

        /// <summary>How much of the legs is this component's (the visible mesh then leaves the jump damper's move out of the feet).</summary>
        public float LegWeight { get; private set; }
        /// <summary>The roll has the pelvis in this frame: the visible spine follows the hips, not where the legs' clip had them.</summary>
        public bool Rolls { get; private set; }
        /// <summary>World-space move of the pelvis in this frame (GenericBoneMirror places the visible spine with it).</summary>
        public Vector3 PelvisShift { get; private set; }
        /// <summary>Checks: the air pose, the long fall and the reach (0..1).</summary>
        public float Air => _air.x;
        public float Long => _long.x;
        public float Reach => _reach.x;
        /// <summary>Checks: what the view gets (metres down, degrees of pitch down and of bank).</summary>
        public float EyeDrop => _eyeDrop;
        public float ViewPitch { get; private set; }
        public float ViewBank => _shownBank;
        /// <summary>Checks: the left hand's way to the ground (0 on the gun) and whether there is a ground for it.</summary>
        public float HandDown => _hand;
        public bool HandHasGround => _hasHandSpot;
        public Vector3 HandSpot => _handSpot;

        public void Configure(SoldierController soldier, Transform weaponBone)
        {
            _soldier = soldier;
            _movement = soldier.Movement;
            _gun = weaponBone;
            _bot = GetComponent<BotController>();
            _noise = (GetHashCode() * 7919) & 0x7fffffff;
            var a = soldier.Animator;
            _hips = LR2Bones.Get(a, HumanBodyBones.Hips);
            _neck = LR2Bones.Get(a, HumanBodyBones.Neck);
            _spineCount = 0;
            foreach (var bone in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            {
                var t = LR2Bones.Get(a, bone);
                if (t != null && (_spineCount == 0 || t != _spine[_spineCount - 1])) _spine[_spineCount++] = t;
            }
            bool all = _movement != null && _hips != null && _spineCount > 0 && _gun != null && soldier.ViewCamera != null &&
                       _gun.IsChildOf(_spine[0]) && _spine[0].IsChildOf(_hips);
            all &= Find(a, _legs[0], HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            all &= Find(a, _legs[1], HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            all &= Find(a, _arms[0], HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            all &= Find(a, _arms[1], HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            _ready = all;
            if (!_ready) { enabled = false; return; }
            for (int i = 0; i < _rollBones.Length; i++) _rollBones[i] = LR2Bones.Get(a, LR2FallData.Bones[i]);
            _legs[0].toes = LR2Bones.Get(a, HumanBodyBones.LeftToes);
            _legs[1].toes = LR2Bones.Get(a, HumanBodyBones.RightToes);
            _indexAt = LR2Bones.Get(a, HumanBodyBones.LeftIndexProximal);
            _middleAt = LR2Bones.Get(a, HumanBodyBones.LeftMiddleProximal);
            _littleAt = LR2Bones.Get(a, HumanBodyBones.LeftLittleProximal);
            for (int i = 0; i < _fingers.Length; i++)
            {
                _fingers[i] = LR2Bones.Get(a, LeftFingers[i]);
                _fingerEnds[i] = _fingers[i] != null && _fingers[i].childCount > 0 ? _fingers[i].GetChild(0) : null;
            }
            _landing = _movement.LandCount;
            if (!TryGetComponent(out LR2BodyRest rest)) rest = gameObject.AddComponent<LR2BodyRest>();
            rest.Falls = this;
        }

        private static bool Find(Animator a, Limb limb, HumanBodyBones top, HumanBodyBones mid, HumanBodyBones end)
        {
            limb.top = LR2Bones.Get(a, top);
            limb.mid = LR2Bones.Get(a, mid);
            limb.end = LR2Bones.Get(a, end);
            if (limb.top == null || limb.mid == null || limb.end == null) return false;
            limb.topLength = Vector3.Distance(limb.top.position, limb.mid.position);
            limb.midLength = Vector3.Distance(limb.mid.position, limb.end.position);
            return true;
        }

        private void OnDisable()
        {
            PutBack();
            Calm();
        }

        private void Calm()
        {
            ClearChannels();
            _rolled = _haveFrom = Rolls = false;
            _shownDrop = _shownBank = ViewPitch = 0f;
        }

        private LR2Glide _low = new LR2Glide(1f);           // how far down a landing goes: half when he crouches

        private void ClearChannels()
        {
            _air = _long = _reach = _moving = _extraLean = _extraDrop = default;
            _depth = _lean = _eyeDrop = _nod = _bank = _gunDown = _gunDip = _hand = _away = _plantWeight = 0f;
            _wasAir = false;
            if (_movement != null) _landing = _movement.LandCount;
            LegWeight = 0f;
            PelvisShift = Vector3.zero;
        }

        private void LateUpdate()
        {
            LegWeight = 0f;
            PelvisShift = Vector3.zero;
            Rolls = false;
            float shownPitch = ViewPitch;
            ViewPitch = 0f;
            if (!_ready) return;
            if (_soldier.IsDead) { _heldCount = 0; Calm(); return; }            // a dead body belongs to the ragdoll
            var state = _movement.State;
            bool rolling = state == SoldierMoveState.Rolling;
            // a far bot is left alone, but not in a roll: it moves his hit boxes far
            // (going prone in a landing: what is left of it dies away in Advance, the eye would jump 40 cm)
            if (!LR2MoveRules.Falls || _soldier.ReplayPoseBypass || _soldier.ViewCamera == null ||
                !rolling && _bot != null && _bot.IsDistantOffscreenThrottled) { Calm(); return; }
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            long began = Stopwatch.GetTimestamp();
            if (rolling)
            {
                if (!_rolled || _rollCut < 1f)
                {
                    // what the view had a frame ago dies away under the roll's own, or the eye would jump
                    _rolled = true;
                    _carryDrop = _shownDrop; _carryPitch = shownPitch; _carryBank = _shownBank;
                    _floor = -0.04f;
                }
                _rollClock = _movement.RollAge;
                _rollCut = 1f;
                ClearChannels();
                _heldCount = 0;
                RollPose(dt);
            }
            else
            {
                Advance(state, dt);
                bool own = _air.x >= 0.001f || _depth >= 0.001f || _plantWeight >= 0.001f || _hand >= 0.001f || _away >= 0.001f || _eyeDrop >= 0.001f ||
                           Mathf.Abs(_nod) >= 0.01f;
                if (own) Pose(dt);
                else
                {
                    _heldCount = 0;
                    _shownDrop = _shownBank = 0f;
                    if (!_rolled) _haveFrom = false;
                }
                if (_rolled)
                {
                    // the roll is over, or was cut off (an edge, a jump): what is left of it goes
                    _rollClock += dt;
                    _rollCut -= dt / RollCut;
                    if (_rollCut > 0f && _rollClock < LR2FallCurves.RollSeconds + 0.001f) RollPose(dt);
                    else _rolled = false;
                }
                else if (!own)
                {
                    LearnFeet();
                    return;
                }
            }
            s_ticks += Stopwatch.GetTimestamp() - began;
            s_frames++;
        }

        // ------------------------------------------------------------------ the roll (SPEC_FALLS 6)

        /// <summary>The captured roll over the pose of this frame, the gun at the chest and the eye, which goes down and leans but
        /// never turns over: it does not follow the head.</summary>
        private void RollPose(float dt)
        {
            if (!LR2FallData.Ready) return;
            float t = Mathf.Clamp(_rollClock, 0f, LR2FallCurves.RollSeconds), cut = Mathf.Clamp01(_rollCut);
            float into = _haveFrom ? LR2FallCurves.Smooth(0f, RollIn, t) : 1f;
            float weight = (1f - LR2FallCurves.Smooth(RollOutFrom, LR2FallCurves.RollSeconds, t)) * cut;

            var cam = _soldier.ViewCamera;
            Transform eye = cam.transform, left = _arms[0].end, right = _arms[1].end, chest = _spine[_spineCount - 1];
            float yawDegrees = _soldier.Yaw;
            Quaternion frame = Quaternion.Euler(0f, yawDegrees, 0f), undo = Quaternion.Inverse(frame);
            eye.GetPositionAndRotation(out Vector3 eyeAt, out Quaternion look);
            _gun.GetPositionAndRotation(out Vector3 gunAt, out Quaternion gunTurn);
            left.GetPositionAndRotation(out Vector3 leftAt, out Quaternion leftTurn);
            right.GetPositionAndRotation(out Vector3 rightAt, out Quaternion rightTurn);
            _hips.GetPositionAndRotation(out Vector3 hipsAt, out Quaternion hipsTurn);

            Hold(_hips);
            for (int i = 0; i < _rollBones.Length; i++)
            {
                if (_rollBones[i] == null) continue;
                Hold(_rollBones[i]);
                _now[i] = _rollBones[i].rotation;
            }
            Hold(_gun); Hold(left); Hold(right);

            // the ground under him, and on a slope the whole body turned with it
            Vector3 root = transform.position, normal = Vector3.up;
            float ground = -0.04f;
            if (Physics.Raycast(root + Vector3.up * 0.6f, Vector3.down, out var hit, 1f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                ground = hit.point.y - root.y;
                if (Vector3.Angle(Vector3.up, hit.normal) <= 35f) normal = hit.normal;
            }
            _floor = Mathf.Lerp(_floor, ground, 1f - Mathf.Exp(-dt / Tau));
            Vector3 floor = root + Vector3.up * _floor;
            Quaternion slope = Quaternion.FromToRotation(Vector3.up, normal) * frame;

            LR2FallData.Sample(t, 1f, _roll);
            Vector3 hipsTo = floor + slope * _roll.pelvis;
            Quaternion hipsToTurn = slope * _roll.pelvisTurn;
            if (into < 1f)
            {
                hipsTo = Vector3.Lerp(root + frame * _fromHips, hipsTo, into);
                hipsToTurn = Quaternion.Slerp(frame * _fromHipsTurn, hipsToTurn, into);
            }
            _hips.SetPositionAndRotation(Vector3.Lerp(hipsAt, hipsTo, weight), Quaternion.Slerp(hipsTurn, hipsToTurn, weight));
            for (int i = 0; i < _rollBones.Length; i++)
            {
                if (_rollBones[i] == null) continue;
                Quaternion to = slope * _roll.bones[i];
                if (into < 1f) to = Quaternion.Slerp(frame * _from[i], to, into);
                _rollBones[i].rotation = Quaternion.Slerp(_now[i], to, weight);
            }
            // nothing of the trunk through the ground
            float low = Mathf.Min(Vector3.Dot(_hips.position - floor, normal), Vector3.Dot(chest.position - floor, normal));
            if (_neck != null) low = Mathf.Min(low, Vector3.Dot(_neck.position - floor, normal));
            if (low < LeastOverGround) _hips.position += normal * ((LeastOverGround - low) * weight);

            // ------------------------------------------------ the eye
            int view = Mathf.Clamp(LR2Settings.RollView, 0, 2);
            float u = t / LR2FallCurves.RollSeconds;
            float turn = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.76f)), drop = Mathf.Sin(Mathf.PI * u);
            turn *= turn * cut;
            drop *= drop * cut;                      // a little slower than the turn: under 3 cm a frame at 144 fps
            float fade = Mathf.Exp(-t / 0.08f) * cut;
            float pitch = Mathf.Min(RollPitch[view] * turn + _carryPitch * fade, Mathf.Max(0f, 80f - _soldier.Pitch));
            float bank = RollBank[view] * turn + _carryBank * fade;
            float down = RollDrop[view] * drop + _carryDrop * fade;
            Vector3 eyeNow = eyeAt + Vector3.down * down;
            eyeNow.y = Mathf.Max(eyeNow.y, Mathf.Min(eyeAt.y, floor.y + 0.55f));
            Vector3 axis = new Vector3(root.x, Mathf.Clamp(eyeNow.y, root.y + 0.45f, root.y + 1.5f), root.z), out_ = eyeNow - axis;
            float far = out_.magnitude;
            if (far > 0.01f && Physics.SphereCast(axis, 0.15f, out_ / far, out var wall, far, GroundMask, QueryTriggerInteraction.Ignore))
                eyeNow = axis + out_ / far * wall.distance;
            Quaternion lookNow = look * Quaternion.Euler(pitch, 0f, bank), turned = lookNow * Quaternion.Inverse(look);
            eye.SetPositionAndRotation(eyeNow, lookNow);
            ViewPitch = pitch; _shownBank = bank; _shownDrop = down;

            // ------------------------------------------------ the gun: from where it was to the chest, and back to the view
            Vector3 gunNow = eyeNow + turned * (gunAt - eyeAt);
            Quaternion gunNowTurn = turned * gunTurn;
            if (into < 1f)
            {
                gunNow = Vector3.Lerp(eyeNow + lookNow * _fromGun, gunNow, into);
                gunNowTurn = Quaternion.Slerp(lookNow * _fromGunTurn, gunNowTurn, into);
            }
            float held = LR2FallCurves.Smooth(0f, 0.12f, t) * weight;
            if (_soldier.ActiveFirearm == null || _soldier.IsQuickMelee || _soldier.IsStabbing || _soldier.IsThrowingGrenade) held = 0f;
            if (held > 0.001f && _neck != null)
            {
                // in chest space: right of the breast bone, the muzzle up and to the left
                Vector3 upward = (_neck.position - chest.position).normalized;
                Vector3 across = _arms[1].top.position - _arms[0].top.position;
                Quaternion body = Quaternion.LookRotation(Vector3.Cross(across, upward), upward);
                Quaternion aim = body * Quaternion.Euler(-45f, -30f, 0f) * Quaternion.Inverse(look);
                gunNow = Vector3.Lerp(gunNow, chest.position + body * new Vector3(0.10f, 0f, 0.24f), held);
                gunNowTurn = Quaternion.Slerp(gunNowTurn, aim * gunTurn, held);
            }
            Quaternion carried = gunNowTurn * Quaternion.Inverse(gunTurn);
            Vector3 leftNow = gunNow + carried * (leftAt - gunAt), rightNow = gunNow + carried * (rightAt - gunAt);
            _gun.SetPositionAndRotation(gunNow, gunNowTurn);
            left.SetPositionAndRotation(leftNow, carried * leftTurn);
            right.SetPositionAndRotation(rightNow, carried * rightTurn);
            LegWeight = weight;
            Rolls = weight > 0.01f;
        }

        /// <summary>The pose as it is shown before a roll may start (in the air or in a landing).</summary>
        private void KeepFrom(Vector3 eyeAt, Quaternion look, Quaternion undo)
        {
            for (int i = 0; i < _rollBones.Length; i++)
                if (_rollBones[i] != null) _from[i] = undo * _rollBones[i].rotation;
            _fromHips = undo * (_hips.position - transform.position);
            _fromHipsTurn = undo * _hips.rotation;
            Quaternion back = Quaternion.Inverse(look);
            _fromGun = back * (_gun.position - eyeAt);
            _fromGunTurn = back * _gun.rotation;
            _haveFrom = true;
        }

        // ------------------------------------------------------------------ the numbers of this frame

        private void Advance(SoldierMoveState state, float dt)
        {
            bool air = state == SoldierMoveState.InAir && !_movement.StepsDown && _movement.Stance != SoldierStance.Prone;
            float air01 = 0f, long01 = 0f, reach01 = 0f;
            if (air)
            {
                if (!_wasAir)
                {
                    Vector3 ahead = Quaternion.Euler(0f, _soldier.Yaw, 0f) * Vector3.forward;
                    _lead = Vector3.Dot(_legs[1].end.position - _legs[0].end.position, ahead) > 0f ? 1 : 0;
                    _noiseAt = 0f;
                    float share = Mathf.Clamp(-Physics.gravity.y / 9.81f, 0.05f, 1f);
                    _light = share < 0.9f;
                    _slow = _light ? 1f / Mathf.Sqrt(share) : 1f;
                    _wentUp = Mathf.Max(1.2f, _movement.Velocity.y);
                    _flight = new LR2Glide(Mathf.Clamp(_movement.Velocity.y / _wentUp, -1f, 1f));
                    _swim = _noise % 628 * 0.01f;
                }
                float tf = _movement.AirSeconds, vy = _movement.Velocity.y;
                air01 = LR2FallCurves.Smooth(0.10f, 0.35f, tf);
                long01 = LR2FallCurves.Smooth(0.45f, 0.80f, tf);
                if (_light)
                {
                    _flight.Step(Mathf.Clamp(vy / _wentUp, -1f, 1f), 0.12f, dt);
                    _swim += dt * (Mathf.PI * 2f / 1.7f);
                    // the legs look for the ground as much earlier as he comes down slower
                    if (vy <= 0f) reach01 = 1f - LR2FallCurves.Smooth(0.05f * _slow, 0.22f * _slow, TimeToGroundLight(vy));
                }
                else if (vy <= 0f) reach01 = 1f - LR2FallCurves.Smooth(0.05f, 0.22f, TimeToGround(vy));
                _noiseAt += dt * 1.7f;
            }
            _wasAir = air;
            _air.Step(air01, Tau, dt, 0.002f);
            _long.Step(long01, Tau, dt, 0.002f);
            _reach.Step(reach01, Tau, dt, 0.002f);

            LandGrade grade = _movement.LandGrade;
            float t = _movement.LandAge, drop = _movement.LandHeight;
            if (_movement.LandCount != _landing)
            {
                _landing = _movement.LandCount;
                if (grade != LandGrade.None && t < 0.1f) Touch(grade);
            }
            bool landing = grade != LandGrade.None && t < LR2FallCurves.Length(grade, drop) && state != SoldierMoveState.InAir &&
                           state != SoldierMoveState.Mantling && _movement.Stance != SoldierStance.Prone;
            float lowTo = _soldier.IsCrouching ? 0.5f : 1f;
            if (!landing || t < 0.02f) _low = new LR2Glide(lowTo);
            else _low.Step(lowTo, 0.09f, dt);
            if (!landing)
            {
                float fade = Mathf.Exp(-dt / Tau);
                _depth *= fade; _lean *= fade; _eyeDrop *= fade; _nod *= fade; _bank *= fade;
                _gunDown *= fade; _gunDip *= fade; _hand *= fade; _away *= fade; _plantWeight *= fade;
                _extraLean.Step(0f, Tau, dt, 0.01f);
                _extraDrop.Step(0f, Tau, dt, 0.001f);
                return;
            }

            if (_touched != _movement.LandCount) _hasHandSpot = false;      // a landing he was not posed for from its start
            // crouched he is half way down already; one who crouches in the landing goes over to that softly (19 cm in a frame before)
            float low = _low.x;
            float depth = LR2FallCurves.Depth(grade, drop) * low, dip = LR2FallCurves.Dip(grade, drop, t, LR2FallCurves.BottomAt(grade));
            bool heavy = grade == LandGrade.Heavy;
            _depth = depth * dip;
            _lean = (heavy ? 35f * low : 8f * depth / 0.2f) * dip;
            _eyeDrop = LR2FallCurves.EyeDrop(grade, drop, t) * low;
            _nod = LR2FallCurves.Nod(grade, drop, t);
            _bank = heavy ? 3f * LR2FallCurves.HeavyNod(drop, t) : 0f;
            _gunDown = heavy ? 0f : depth * 0.25f * dip;
            _gunDip = heavy ? 0f : 3f * dip;
            bool hands = heavy && _soldier.ActiveFirearm != null && !_soldier.IsQuickMelee && !_soldier.IsStabbing && !_soldier.IsThrowingGrenade;
            _away = hands ? LR2FallCurves.GunAway(drop, t) : _away * Mathf.Exp(-dt / Tau);
            _hand = hands && _hasHandSpot ? LR2FallCurves.Hand(drop, t) : _hand * Mathf.Exp(-dt / Tau);

            // the feet: planted until the legs of the walk take over; walking on in a soft landing the dip rides on their stride
            float length = LR2FallCurves.Length(grade, drop);
            _moving.Step(!heavy && t >= 0.08f && _movement.Speed > 1f ? 1f : 0f, Tau, dt, 0.002f);
            _plantWeight = LR2FallCurves.Smooth(0f, 0.06f, t) * (1f - LR2FallCurves.Smooth(0.6f * length, length, t)) * (1f - Mathf.Clamp01(_moving.x));
            if (_touched != _movement.LandCount) _plantWeight = 0f;
        }

        private float TimeToGround(float vy)
        {
            Vector3 v = _movement.Velocity;
            if (v.sqrMagnitude < 1f) v = Vector3.down;
            Vector3 feet = transform.position;
            float below = GroundSee;
            if (Physics.SphereCast(feet + Vector3.up * 0.45f, 0.2f, v.normalized, out var hit, GroundSee + 0.45f, GroundMask, QueryTriggerInteraction.Ignore))
                below = Mathf.Max(0f, feet.y - hit.point.y);
            float g = LR2World.ScaleSoldierGravity(_movement.Settings != null ? _movement.Settings.gravity : 17f), down = Mathf.Abs(vy);
            return (-down + Mathf.Sqrt(down * down + 2f * g * below)) / g;
        }

        /// <summary>A man who skims along a slope never meets it on his own line: what lies straight under him counts too.</summary>
        private float TimeToGroundLight(float vy)
        {
            float seconds = TimeToGround(vy);
            Vector3 feet = transform.position;
            if (!Physics.SphereCast(feet + Vector3.up * 0.45f, 0.2f, Vector3.down, out var hit, GroundSee + 0.45f, GroundMask, QueryTriggerInteraction.Ignore)) return seconds;
            float below = Mathf.Max(0f, feet.y - hit.point.y);
            if (below < 0.35f) return 0f;
            float g = (_movement.Settings != null ? _movement.Settings.gravity : 17f) / (_slow * _slow), down = Mathf.Abs(vy);
            return Mathf.Min(seconds, (-down + Mathf.Sqrt(down * down + 2f * g * below)) / g);
        }

        private static int GroundMask => LR2Layers.EnvironmentMask | (1 << LR2Layers.PlayerClip);

        /// <summary>Touch-down: where the feet are set down and where the left hand can go.</summary>
        private void Touch(LandGrade grade)
        {
            bool heavy = grade == LandGrade.Heavy;
            _touched = _movement.LandCount;
            _plantYaw = _soldier.Yaw;
            _moving = default;
            Quaternion frame = Quaternion.Euler(0f, _plantYaw, 0f);
            Vector3 root = transform.position;
            for (int s = 0; s < 2; s++)
            {
                bool lead = s == _lead;
                Vector3 local = new Vector3(s == 0 ? -0.13f : 0.14f, 0f, lead ? (heavy ? 0.20f : 0.10f) : heavy ? -0.34f : -0.06f);
                Vector3 at = root + frame * local;
                float ground = GroundUnder(at, root.y, 0.35f, out float y) ? y : root.y;
                // the trail foot of a heavy landing stands on its toes, its knee near the ground
                local.y = ground - root.y + _ankle + (heavy && !lead ? 0.08f : 0f);
                _plant[s] = local;
            }
            Vector3 spot = root + frame * new Vector3(-0.20f, 0f, 0.38f);
            _hasHandSpot = heavy && GroundUnder(spot, root.y, 0.35f, out _handGround);
            if (_hasHandSpot) _handSpot = new Vector3(spot.x, _handGround + WristHeight, spot.z);
        }

        private static bool GroundUnder(Vector3 at, float root, float most, out float height)
        {
            height = root;
            if (!Physics.Raycast(new Vector3(at.x, root + 0.6f, at.z), Vector3.down, out var hit, 0.6f + most, GroundMask, QueryTriggerInteraction.Ignore) ||
                Mathf.Abs(hit.point.y - root) > most) return false;
            height = hit.point.y;
            return true;
        }

        /// <summary>Standing still on the ground: how a level foot is turned and how high its ankle is.</summary>
        private void LearnFeet()
        {
            if (_haveLevel || _movement.State != SoldierMoveState.Idle || _movement.Stance != SoldierStance.Standing || !_movement.IsGrounded) return;
            Quaternion undo = Quaternion.Inverse(Quaternion.Euler(0f, _soldier.Yaw, 0f));
            for (int s = 0; s < 2; s++) _level[s] = undo * _legs[s].end.rotation;
            float height = Mathf.Min(_legs[0].end.position.y, _legs[1].end.position.y) - transform.position.y;
            if (height <= 0.02f || height >= 0.25f) return;
            _ankle = height;
            _haveLevel = true;
        }

        // ------------------------------------------------------------------ the pose

        private void Pose(float dt)
        {
            var cam = _soldier.ViewCamera;
            Transform eye = cam.transform, left = _arms[0].end, right = _arms[1].end;
            float yawDegrees = _soldier.Yaw;
            Quaternion frame = Quaternion.Euler(0f, yawDegrees, 0f), undo = Quaternion.Inverse(frame);
            Vector3 ahead = frame * Vector3.forward, aside = frame * Vector3.right;

            eye.GetPositionAndRotation(out Vector3 eyeAt, out Quaternion look);
            _gun.GetPositionAndRotation(out Vector3 gunAt, out Quaternion gunTurn);
            left.GetPositionAndRotation(out Vector3 leftAt, out Quaternion leftTurn);
            right.GetPositionAndRotation(out Vector3 rightAt, out Quaternion rightTurn);
            Vector3 fingersWay = _middleAt != null ? (_middleAt.position - leftAt).normalized : Vector3.zero;
            Vector3 palmWay = _indexAt != null && _littleAt != null ? Vector3.Cross(_indexAt.position - leftAt, _littleAt.position - leftAt).normalized : Vector3.zero;

            _heldCount = 0;
            Hold(_hips);
            for (int i = 0; i < _spineCount; i++) Hold(_spine[i]);
            if (_neck != null) Hold(_neck);
            foreach (var leg in _legs) { Hold(leg.top); Hold(leg.mid); Hold(leg.end); if (leg.toes != null) Hold(leg.toes); }
            foreach (var arm in _arms) Hold(arm.top);
            Hold(_gun); Hold(left); Hold(right);
            foreach (var f in _fingers) if (f != null) Hold(f);

            float a = Mathf.Clamp01(_air.x), f01 = Mathf.Clamp01(_long.x), r = Mathf.Clamp01(_reach.x);
            if (a > 0.001f || r > 0.001f) AirLegs(a, f01, r, aside, frame);

            // where the feet are before the pelvis comes down
            Vector3 foot0 = _legs[0].end.position, foot1 = _legs[1].end.position;
            Quaternion footTurn0 = _legs[0].end.rotation, footTurn1 = _legs[1].end.rotation;

            float lean = 6f * a + 6f * f01 + _lean;
            if (lean > 0.01f) Lean(lean, aside);
            if (_light && a > 0.001f)
            {
                // the trunk keeps the balance over the legs: slowly, a few degrees
                Lean(3.5f * a * Mathf.Sin(_swim * 0.83f + 1.1f), aside);
                Lean(3f * a * Mathf.Sin(_swim * 0.61f), ahead);
            }
            Vector3 hipsAt = _hips.position;
            _hips.position += Vector3.down * _depth;

            // the hand on the ground: the shoulder has to come within an arm of it, or the visible arm hangs in the air
            float wantLean = 0f, wantDrop = 0f;
            if (_hasHandSpot && _hand > 0.001f) Shortfall(aside, out wantLean, out wantDrop);
            _extraLean.Step(wantLean, 0.03f, dt, 0.01f);
            _extraDrop.Step(wantDrop, 0.03f, dt, 0.001f);
            float more = _extraLean.x * _hand, deeper = _extraDrop.x * _hand;
            // all of it at the lowest joint, as Shortfall counts it
            if (more > 0.01f) { _spine[0].rotation = Quaternion.AngleAxis(more, aside) * _spine[0].rotation; lean += more; }
            _hips.position += Vector3.down * deeper;
            PelvisShift = _hips.position - hipsAt;
            // the head keeps looking ahead
            if (_neck != null && lean > 0.01f) _neck.rotation = Quaternion.AngleAxis(-0.6f * lean, aside) * _neck.rotation;

            float plant = Mathf.Clamp01(_plantWeight);
            if (PelvisShift.sqrMagnitude > 1e-7f || plant > 0.001f)
            {
                Quaternion planted = Quaternion.Euler(0f, _plantYaw, 0f);
                Vector3 root = transform.position;
                for (int s = 0; s < 2; s++)
                {
                    Vector3 to = s == 0 ? foot0 : foot1;
                    Quaternion turn = s == 0 ? footTurn0 : footTurn1;
                    if (plant > 0.001f)
                    {
                        to = Vector3.Lerp(to, root + planted * _plant[s], plant);
                        if (_haveLevel)
                        {
                            float heel = _movement.LandGrade == LandGrade.Heavy && s != _lead ? 45f : 0f;
                            turn = Quaternion.Slerp(turn, Quaternion.AngleAxis(heel, aside) * frame * _level[s], plant);
                        }
                    }
                    Solve(_legs[s], to, ahead + aside * (s == 0 ? -0.18f : 0.18f) + Vector3.down * 0.1f);
                    _legs[s].end.rotation = turn;
                }
            }
            LegWeight = Mathf.Max(a, Mathf.Max(plant, Mathf.Clamp01(_depth * 20f)));

            // ------------------------------------------------ eye, gun and hands: where they were, moved only by what is meant
            float hip = 1f - Mathf.Clamp01(_soldier.AimEased);
            float vy = _movement.Velocity.y;
            float airPitch = 4f * f01 * hip;
            ViewPitch = _nod * hip + airPitch;
            Vector3 eyeNow = eyeAt + Vector3.down * _eyeDrop + ahead * (_eyeDrop * 0.15f);
            Quaternion lookNow = look * Quaternion.Euler(ViewPitch, 0f, _bank * hip);
            Quaternion view = lookNow * Quaternion.Inverse(look);
            eye.SetPositionAndRotation(eyeNow, lookNow);

            // the gun goes with the view, then lags and dips on its own (hip only: in the sight the picture stays as it is)
            // (first film: 5 cm up and 12 degrees round the grip put the stock in front of the right eye, half the view was receiver)
            float lag = Mathf.Clamp(-vy * 0.003f, -0.02f, 0.018f) * a * hip;
            float dipped = (_gunDip + 2f * a + 2f * f01) * hip;
            Vector3 gunNow = eyeNow + view * (gunAt - eyeAt) + Vector3.up * (lag - _gunDown * hip);
            Quaternion gunNowTurn = Quaternion.AngleAxis(dipped, lookNow * Vector3.right) * view * gunTurn;
            float away = Mathf.Clamp01(_away);
            if (away > 0.001f)
            {
                // against the right ribs, muzzle 35 degrees down and 20 to the left
                Vector3 ribs = _soldier.IsViewedFirstPerson
                    ? eyeNow + frame * new Vector3(0.17f, -0.30f, 0.30f)
                    : _spine[_spineCount - 1].position + frame * new Vector3(0.17f, -0.02f, 0.20f);
                Quaternion down = frame * Quaternion.Euler(35f, -20f, 0f) * Quaternion.Inverse(Quaternion.Euler(_soldier.Pitch, yawDegrees, 0f));
                gunNow = Vector3.Lerp(gunNow, ribs, away);
                gunNowTurn = Quaternion.Slerp(gunNowTurn, down * gunTurn, away);
            }
            Quaternion carried = gunNowTurn * Quaternion.Inverse(gunTurn);
            Vector3 leftNow = gunNow + carried * (leftAt - gunAt), rightNow = gunNow + carried * (rightAt - gunAt);
            Quaternion leftNowTurn = carried * leftTurn;
            float hand = Mathf.Clamp01(_hand);
            if (hand > 0.001f && _hasHandSpot)
            {
                // an arc: up and out on the way, then flat on the ground
                leftNow = Vector3.Lerp(leftNow, _handSpot, hand) + Vector3.up * (0.08f * Mathf.Sin(Mathf.PI * hand));
                if (fingersWay != Vector3.zero && palmWay != Vector3.zero)
                {
                    Quaternion flat = Quaternion.LookRotation(frame * new Vector3(0.25f, 0f, 1f).normalized, Vector3.down) *
                                      Quaternion.Inverse(Quaternion.LookRotation(carried * fingersWay, carried * palmWay));
                    leftNowTurn = Quaternion.Slerp(leftNowTurn, flat * leftNowTurn, hand);
                }
            }

            // the elbows go out in a long fall, the flail moves them against each other
            float elbows = 8f * f01 * (1f - r) + (f01 > 0.001f ? 6f * f01 * (1f - r) * LR2Noise.Value(_noise + 2, _noiseAt) : 0f);
            if (_light && a > 0.001f) elbows += 5f * a * (1f + Mathf.Sin(_swim * 0.83f));
            if (Mathf.Abs(elbows) > 0.05f)
            {
                _arms[0].top.rotation = Quaternion.AngleAxis(-elbows, leftNow - _arms[0].top.position) * _arms[0].top.rotation;
                _arms[1].top.rotation = Quaternion.AngleAxis(elbows, rightNow - _arms[1].top.position) * _arms[1].top.rotation;
            }

            _gun.SetPositionAndRotation(gunNow, gunNowTurn);
            left.SetPositionAndRotation(leftNow, leftNowTurn);
            right.SetPositionAndRotation(rightNow, carried * rightTurn);
            if (hand > 0.001f) OpenHand(hand, frame * new Vector3(0.25f, 0f, 1f).normalized);
            _shownDrop = _eyeDrop;
            _shownBank = _bank * hip;
            KeepFrom(eyeNow, lookNow, undo);
        }

        /// <summary>Knees up and then legs out for the ground (SPEC_FALLS 4), on top of the pose of the clip.</summary>
        private void AirLegs(float a, float f, float r, Vector3 aside, Quaternion frame)
        {
            for (int s = 0; s < 2; s++)
            {
                var leg = _legs[s];
                bool lead = s == _lead;
                float flail = f > 0.001f ? 6f * f * LR2Noise.Value(_noise, _noiseAt) * (s == 0 ? 1f : -1f) : 0f;
                float hip = (lead ? 35f : 12f) * a + flail * 0.5f, knee = (lead ? 55f : 70f) * a + flail;
                if (_light) LightLeg(lead, a, out hip, out knee);
                // forward is a turn about "right" the negative way, a bent knee the positive way
                leg.top.rotation = Quaternion.AngleAxis(-hip, aside) * leg.top.rotation;
                leg.mid.rotation = Quaternion.AngleAxis(knee, aside) * leg.mid.rotation;
                if (r <= 0.001f) continue;
                // where a landing comes slowly one foot goes first, or he stands in the air like a chair
                Vector3 thigh = Quaternion.AngleAxis(_light ? lead ? -27f : -9f : -20f, aside) * Vector3.down, shin = Quaternion.AngleAxis(5f, aside) * Vector3.down;
                thigh = (thigh + aside * (s == 0 ? -0.05f : 0.05f)).normalized;
                Aim(leg.top, leg.mid, thigh, r);
                Aim(leg.mid, leg.end, shin, r);
                if (_haveLevel) leg.end.rotation = Quaternion.Slerp(leg.end.rotation, Quaternion.AngleAxis(10f, aside) * frame * _level[s], r);
            }
        }

        /// <summary>The legs of a long flight: they trail after the push, come up softly at the top and open on the way down, one a little
        /// against the other all the time.</summary>
        private void LightLeg(bool lead, float a, out float hip, out float knee)
        {
            float up = LR2FallCurves.Smooth(0.1f, 0.9f, _flight.x), down = LR2FallCurves.Smooth(0.1f, 0.9f, -_flight.x), top = 1f - up - down;
            float against = Mathf.Sin(_swim) * (lead ? 1f : -1f), later = Mathf.Sin(_swim - 0.9f) * (lead ? 1f : -1f);
            // on top of the clip, which draws both knees up as for a jump of a second
            hip = lead ? -10f * up + 6f * top - 4f * down : -18f * up - 11f * top - 15f * down;
            knee = lead ? 4f * top - 14f * down : 14f * up + 12f * top - 4f * down;
            hip = (hip + 12f * against) * a;
            knee = (knee + 15f * later) * a;
        }

        private static void Aim(Transform bone, Transform next, Vector3 way, float weight)
        {
            Vector3 now = next.position - bone.position;
            if (now.sqrMagnitude < 1e-8f) return;
            bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(now, way), weight) * bone.rotation;
        }

        /// <summary>The trunk forward by so many degrees, over the joints of the spine, the lower ones first.</summary>
        private void Lean(float degrees, Vector3 aside)
        {
            Quaternion each = Quaternion.AngleAxis(degrees / _spineCount, aside);
            for (int i = 0; i < _spineCount; i++) _spine[i].rotation = each * _spine[i].rotation;
        }

        /// <summary>How much more trunk (degrees) and pelvis (metres) the left shoulder needs to reach the spot on the ground.</summary>
        private void Shortfall(Vector3 aside, out float lean, out float drop)
        {
            var arm = _arms[0];
            float length = (arm.topLength + arm.midLength) * 0.93f;          // the visible arm is solved to this wrist: some to spare
            Vector3 shoulder = arm.top.position, pivot = _spine[0].position;
            lean = 0f;
            float best = (shoulder - _handSpot).magnitude;
            for (float more = 5f; best > length && more <= MostLean - _lean; more += 5f)
            {
                float d = (pivot + Quaternion.AngleAxis(more, aside) * (shoulder - pivot) - _handSpot).magnitude;
                if (d >= best) break;
                lean = d <= length ? more - 5f * Mathf.Clamp01((length - d) / Mathf.Max(1e-4f, best - d)) : more;
                best = d;
            }
            Vector3 after = pivot + Quaternion.AngleAxis(lean, aside) * (shoulder - pivot) - _handSpot;
            float flat = after.x * after.x + after.z * after.z;
            float height = flat < length * length ? Mathf.Sqrt(length * length - flat) : 0.2f;
            drop = Mathf.Clamp(after.y - height, 0f, 0.22f);
        }

        /// <summary>Two bones to a place, the joint between them toward <paramref name="pole"/>.</summary>
        private static void Solve(Limb limb, Vector3 target, Vector3 pole)
        {
            Vector3 top = limb.top.position, line = target - top;
            float length = line.magnitude;
            if (length < 1e-4f) return;
            float most = (limb.topLength + limb.midLength) * 0.998f, least = Mathf.Abs(limb.topLength - limb.midLength) + 0.12f;
            Vector3 along = line / length;
            length = Mathf.Clamp(length, least, most);
            Vector3 side = Vector3.ProjectOnPlane(pole, along).normalized;
            float cos = Mathf.Clamp((limb.topLength * limb.topLength + length * length - limb.midLength * limb.midLength) / (2f * limb.topLength * length), -1f, 1f);
            Vector3 joint = top + (along * cos + side * Mathf.Sqrt(1f - cos * cos)) * limb.topLength;
            limb.top.rotation = Quaternion.FromToRotation(limb.mid.position - top, joint - top) * limb.top.rotation;
            limb.mid.rotation = Quaternion.FromToRotation(limb.end.position - limb.mid.position, top + along * length - limb.mid.position) * limb.mid.rotation;
        }

        /// <summary>The fingers let go of the grip and lie along the ground.</summary>
        private void OpenHand(float weight, Vector3 way)
        {
            // not four sticks side by side: a little apart, bent each at its own, the little finger most
            for (int i = 0; i < _fingers.Length; i++)
            {
                if (_fingers[i] == null || _fingerEnds[i] == null) continue;
                int f = i / 2;
                Vector3 aside = Vector3.Cross(Vector3.up, way).normalized;
                if (_littleAt != null && _indexAt != null && Vector3.Dot(aside, _littleAt.position - _indexAt.position) < 0f) aside = -aside;
                float bend = (i & 1) == 0 ? 5f + 7f * f : 16f + 10f * f;
                Vector3 dir = (way + aside * (0.06f * (f - 1f))).normalized;
                dir = Vector3.RotateTowards(dir, Vector3.down, bend * Mathf.Deg2Rad, 0f);
                Aim(_fingers[i], _fingerEnds[i], dir, weight);
            }
        }

        private void Hold(Transform t)
        {
            t.GetLocalPositionAndRotation(out Vector3 p, out Quaternion r);
            _held[_heldCount++] = new Joint { t = t, p = p, r = r };
        }

        /// <summary>Gives the joints back the pose they had, before Kinemation reads the skeleton (LR2BodyRest).</summary>
        public void PutBack()
        {
            if (_heldCount == 0) return;
            if (_soldier != null && !_soldier.IsDead)                              // a dead body belongs to the ragdoll
                for (int i = _heldCount - 1; i >= 0; i--)
                    if (_held[i].t != null) _held[i].t.SetLocalPositionAndRotation(_held[i].p, _held[i].r);
            _heldCount = 0;
        }
    }
}
