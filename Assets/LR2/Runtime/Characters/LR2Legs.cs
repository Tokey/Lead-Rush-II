using LR2.Core;
using LR2.World;
using UnityEngine;
using D = LR2.Characters.LR2LegData;

namespace LR2.Characters
{
    /// <summary>
    /// B354 (user 12-22: "complex animation system with multiple different really well blended flowy animation ... Keep the gunplay
    /// just as tactile"): the legs and hips of every soldier walk with the motion of a real person.
    ///
    /// Eight times a second, and at once when the soldier changes his mind, it looks through the captured motions
    /// (<see cref="LR2LegData"/>) for the moment that fits the feet he has and the way he goes, and flows over to it. A foot that
    /// stands is nailed to the ground until it lifts, length and beat of the stride follow the real speed, the hips turn toward the
    /// way he runs while the chest stays on the target, and a soldier who stops or turns on the spot takes real steps to get his
    /// feet under him again.
    ///
    /// The gun does not notice any of it. The upper chest is put back exactly where Kinemation left it, so head, eye, arms, gun and
    /// the line of the shot are the same as without this. Pelvis and legs move, and the two spine joints below the upper chest take
    /// the twist between them. Like the body springs it takes its pose out of the skeleton again before Kinemation reads it
    /// (<see cref="PutBack"/>).
    ///
    /// B354 follow-on (12-24, "people don't move like that"; <c>-lr2NoMoveFlow</c> is the way of before): the hips follow the way of
    /// travel without modes, the beat of the steps fits the speed, the feet lag behind a push (lean), a cut or a reversal is taken
    /// on a planted foot, a stop ends in a step to where the body comes to rest. On stairs (<c>-lr2NoStairs</c>) the feet go to the
    /// treads.
    /// </summary>
    [DefaultExecutionOrder(125)]    // LateUpdate: after Kinemation and the camera rigs, before the body springs (130) and the visible mesh (550)
    [DisallowMultipleComponent]
    public sealed class LR2Legs : MonoBehaviour
    {
        private const float SearchEvery = 0.13f;
        private const float FlowHalf = 0.075f;              // seconds in which half of the difference to a new motion is gone
        private const float LegFrameHalf = 0.065f;          // the same for the turn of the legs
        private const float LetGo = 0.30f;                  // metres a nailed foot may be away from where the motion wants it
        private const float HipReach = 0.055f, MaxHipTurn = 62f;
        private const float StepSeconds = 0.27f;
        private const float LiftHalf = 0.03f;               // seconds: how softly a foot pulled off its place comes up
        private const float Clearance = 0.028f;             // metres a foot that swings past keeps from the ground

        // B354 follow-on: the hips (degrees; seconds to half)
        private const float HipLead = 35f, HipLeadAimed = 20f, HipLeadRun = 45f, HipLeadHalf = 0.14f, HipLeadRate = 240f, MovingHipTurn = 50f;
        // lean: metres the feet are set back for every m/s2 (0.9 m of body height over 17 m/s2 of gravity and grip, a share of 0.4)
        private const float LeanPerAccel = 0.9f / 17f * 0.4f, LeanCap = 0.18f, LeanAccelCap = 20f, LeanSmooth = 0.08f, LeanReach = 0.10f;
        private const float PelvisCap = 0.12f;              // the whole way of the pelvis from where the clip has it
        // the planted foot of a cut or a reversal
        private const float CutChange = 2.0f, CutSpeed = 1.5f, CutAngle = 100f, CutGap = 0.2f, CutStep = 0.065f, CutHold = 0.16f, CutAhead = 0.25f, CutReach = 0.48f;
        private const float StopGap = 0.10f, StopSpeed = 1.5f, StopAhead = 0.12f, StopStep = 0.20f, StopReach = 0.6f;
        private const float LongestStride = 1.3f, LongestSlowStride = 1.18f;
        private const float RunDrop = 0.095f;                // over 4.5 m/s the pelvis may come down a little further
        // the gait of a flight (StairWalk); metres along the flight
        private const float UpLead = 0.45f, UpBehind = 0.08f;       // a foot lands so far ahead of the body, and may stay so far behind it
        private const float DownLead = 0.12f, DownBehind = 0.20f;   // going down it lands under the body: a leg cannot reach down ahead (0.34 behind still laid the shin flat, 76 degrees)
        private const float WalkStepAlong = 0.58f, RunStepAlong = 0.85f, MostRisePerStep = 0.56f, RunOnStairs = 4.2f;
        private const float SlantReach = 0.55f;              // a foot passed by and this far off (level) is lifted
        // B421: a foot that swings on a flight is never faster than this against the body (metres a second): at the foot of a flight a
        // sprinter's leg went 85 cm in four frames to catch the first tread. Its height goes softly (seconds to half): the line over
        // the edges is steep, and a foot that rode on it jumped a whole riser in one frame, the knee jerking with it
        private const float SwingMost = 12f, SwingSoft = 0.022f, SwingLook = 0.12f, SwingGraze = 0.07f;
        // The planner is what the hit boxes are on (leg boxes up to 36 cm from before), so by itself it swings as it did and only the drawn
        // foot is kept from whipping (GenericBoneMirror). -lr2StairSwingBoxes puts the cap here, legs that are hit included.
        private static readonly bool SwingFree = !LR2RunFlags.HasFlag("-lr2StairSwingBoxes") || LR2RunFlags.HasFlag("-lr2NoStairSwing");
        private const float StairSoft = 0.015f;              // seconds to half: a foot goes from tread to tread
        private const float StairHighUp = 0.45f, StairHighDown = 0.28f;     // metres above the capsule a swinging foot may be
        private const float DeepDrop = 0.14f;               // how far the pelvis may come down on a plant or a stair

        private sealed class Foot
        {
            public Vector3 clipAnkle; public Quaternion clipFoot;
            public Transform thigh, shin, foot, toes;
            public float thighLength, shinLength;
            // resting pose, seen from a soldier who looks along +z
            public Quaternion thighRest, shinRest, footRest, toesRest, thighAim, shinAim;
            public Vector3 ankleToBall;                     // in the resting foot
            public float ballHeight;

            // what is drawn: the ball of the foot in the world, and angles in degrees
            public Vector3 ball;
            public float yaw, pitch, knee;
            // what is left of the difference to the motion that plays now
            public Vector3 off, offSpeed;
            public float offYaw, offYawSpeed, offPitch, offPitchSpeed, offKnee, offKneeSpeed;
            public bool nailed, catching;
            public Vector3 nail;
            public float nailYaw;
            public float ground, groundSpeed;
            public float clear, clearSpeed, lift, liftSpeed;
            public bool haveGround;
            // a step on the spot
            public float step = -1f, stepLift;
            public Vector3 stepFrom;
            public float stepYaw, stepPitch, stepKnee;
            // toward the middle of the tread on a stair
            public Vector3 tread, treadSpeed;
            public bool settled;                            // the step of a stop: stays where it is unless it is far off
            public bool leave;                              // no longer planted: what is left of the difference fades from where it is
            // on a flight: where it swings from and to (along, across, height), and the body's way while it does
            public float fromS, fromAcross, fromY, fromYaw, fromPitch, toS, fromR, toR, swung, land;
            public float onS;                               // the tread a step on the spot goes to, chosen when it starts
            public float airY, airSpeed;                    // B421: height over the body of a swinging foot on a flight
        }

        private struct Joint { public Transform t; public Vector3 p; public Quaternion r; }

        private SoldierController _soldier;
        private SoldierMovement _movement;
        private LR2.AI.BotController _bot;
        private Transform _hips, _spine, _head;
        private bool _lying;
        private float _risingFor;
        private readonly Foot[] _feet = { new Foot(), new Foot() };
        private Quaternion _hipsRest;
        private bool _ready, _fresh = true;

        private float _weight;
        private const float HipsUpTau = 0.08f;
        private LR2SlidePose _slidePose;
        /// <summary>The upper body of a slide; it says so itself when it is ready.</summary>
        public LR2SlidePose SlidePose { set => _slidePose = value; }
        private LR2Glide _hipsSide, _hipsUp, _hipsAhead;    // from the feet, in the frame of the view's yaw
        private Vector3 _hipsClip, _hipsLate;
        private float _comesUp = -1f, _hipsHold;            // seconds since he began to come up
        private bool _hipsKnown;
        // a kerb, a crate, the foot of a block: the capsule is up in one frame, the body steps up after it
        private const float EdgeRise = 0.06f, EdgeMost = 0.45f, EdgeTau = 0.085f, EdgeGoesOn = 0.15f, JumpMost = 5f;
        private static readonly bool EdgeSnaps = LR2RunFlags.HasFlag("-lr2EdgeSnap");       // checks of before
        private LR2Glide _edge;
        private float _sinceEdge = 1f;
        private bool _stoodBefore, _edgeKnown;
        private Vector3 _edgeAt;
        private float _roseBy;                              // m/s, in the frame before
        private Vector3 _lastAt;
        private Vector3 _speed;                             // planar, world, a little smoothed
        private float _rise, _run;                          // metres a second up and over the ground, a little smoothed
        private float _legYaw, _legYawSpeed;                // degrees, world
        private int _mode;                                  // 0 ahead, 1 to the right, -1 to the left, 2 back
        private bool _moving;
        private float _stillFor;
        private int _group;
        private float _frame = -1f, _idleFrame, _idleWay = 1f, _sinceSearch;
        private Vector2 _searchedFor;
        private float _stride = 1f, _strideSpeed, _bend, _bendSpeed;
        private float _hipYaw, _hipRoll, _hipYawOff, _hipYawOffSpeed;
        private Vector3 _hipMove, _hipMoveOff, _hipMoveOffSpeed;
        private float _drop, _dropSpeed;
        private int _seed;
        private readonly float[] _wanted = new float[D.Size], _scratch = new float[D.Size];
        private readonly float[] _row = new float[D.Columns];

        private readonly Joint[] _held = new Joint[12];
        private int _heldCount;

        // B354 follow-on
        private readonly Transform[] _chain = new Transform[3];     // spine, chest, upper chest: as many as the rig has
        private readonly Vector3[] _chainAt = new Vector3[3];
        private readonly Quaternion[] _chainTurn = new Quaternion[3];
        private int _chainCount;
        private bool _flow, _stairs;
        private float _hipLead, _hipLeadSpeed, _turnLimit;
        private float _beat = 1f, _beatSpeed;
        private Vector3 _speedBefore, _accel, _lean, _slow;
        private Foot _planted;                                  // the foot of a cut, a reversal or a stop
        private Vector3 _plantFrom, _plantTo;
        private float _plantFromYaw, _plantYaw, _plantT, _plantSeconds, _plantHeld, _sinceCut;
        private bool _stopping;                                 // the planted foot belongs to a stop
        private float _keysUp;                                  // seconds without a move key, -1 when the stop has been taken care of
        private Vector3 _leftSpeed, _leftAt;                    // speed and place when the keys were let go
        private bool _onStair;
        private Vector3 _stairLean, _stairLeanSpeed;
        private float _riser;
        // the flight he walks: its foot, the way up it and to its right
        private bool _gait;
        private Vector3 _flightAt, _flightDir, _flightSide;
        private Vector3 _gaitFlight;                            // foot of the flight the steps under way belong to
        private float _flightRise, _flightRun, _travel;         // travel: +1 up, -1 down
        private int _flightSteps;

        /// <summary>0 = the legs of the clip, 1 = these legs.</summary>
        public float Weight => _weight;
        /// <summary>Checks: how far the drawn body is still under a step the capsule has already taken (metres).</summary>
        public float Edge => _edge.x;
        /// <summary>The feet go tread by tread, faster than on the flat: not every one of them is a footstep to be heard.</summary>
        public bool OnFlight => _gait;
        /// <summary>Coming up from a slide: how far hips and all that hangs on them are behind the clip this frame (<see cref="StepHipsLate"/>).</summary>
        public Vector3 HipsLate { get; private set; }

        /// <summary>The pelvis was moved in this frame; <see cref="ClipHips"/> and <see cref="ClipHipsTurn"/> are where the clip had it.</summary>
        public bool PelvisMoved { get; private set; }
        public Vector3 ClipHips { get; private set; }
        public Quaternion ClipHipsTurn { get; private set; }
        /// <summary>Counts the feet that came down while the soldier was going somewhere (sounds, camera).</summary>
        public int Plants { get; private set; }

        // checks
        public float SlideMetres { get; private set; }
        public float PlayingFrame => _frame;
        public int Jumps { get; private set; }
        public bool Standing => !_moving;
        /// <summary>The spine joints below the upper chest share the twist of this frame; the visible mesh places them alike
        /// (<see cref="GenericBoneMirror"/>): how far joint 0 (spine) and 1 (chest) moved and turned from where the clip had them.</summary>
        public bool SpineShared { get; private set; }
        public Vector3 SpineShift0 { get; private set; }
        public Vector3 SpineShift1 { get; private set; }
        public Quaternion SpineDelta0 { get; private set; } = Quaternion.identity;
        public Quaternion SpineDelta1 { get; private set; } = Quaternion.identity;
        /// <summary>Feet planted to cut, turn round or stop, since the start.</summary>
        public int PlantSteps { get; private set; }
        public Vector3 Ball(int side) => _feet[side].ball;
        public bool Nailed(int side) => _feet[side].nailed;
        private static long s_ticks, s_frames;
        /// <summary>What one soldier costs in a frame, all soldiers and frames so far.</summary>
        public static float MeanMicroseconds => s_frames == 0 ? 0f : (float)(s_ticks * 1e6 / System.Diagnostics.Stopwatch.Frequency / s_frames);

        // ------------------------------------------------------------------ setup

        public void Configure(SoldierController soldier)
        {
            _soldier = soldier;
            _movement = soldier.Movement;
            _bot = GetComponent<LR2.AI.BotController>();
            _seed = (GetHashCode() * 7919) & 0x7fffffff;
            _ready = _movement != null && FindBones() && ReadRest();
            if (!_ready) { enabled = false; return; }
            if (!TryGetComponent(out LR2BodyRest rest)) rest = gameObject.AddComponent<LR2BodyRest>();
            rest.Legs = this;
            LR2LegData.Get();
            if (LR2BodyProbe.On && !TryGetComponent(out LR2BodyProbe _)) gameObject.AddComponent<LR2BodyProbe>();
        }

        private bool FindBones()
        {
            var a = _soldier.Animator;
            _hips = LR2Bones.Get(a, HumanBodyBones.Hips);
            _spine = LR2Bones.Get(a, HumanBodyBones.Spine);
            _head = LR2Bones.Get(a, HumanBodyBones.Head);
            Foot l = _feet[0], r = _feet[1];
            l.thigh = LR2Bones.Get(a, HumanBodyBones.LeftUpperLeg); r.thigh = LR2Bones.Get(a, HumanBodyBones.RightUpperLeg);
            l.shin = LR2Bones.Get(a, HumanBodyBones.LeftLowerLeg); r.shin = LR2Bones.Get(a, HumanBodyBones.RightLowerLeg);
            l.foot = LR2Bones.Get(a, HumanBodyBones.LeftFoot); r.foot = LR2Bones.Get(a, HumanBodyBones.RightFoot);
            l.toes = LR2Bones.Get(a, HumanBodyBones.LeftToes); r.toes = LR2Bones.Get(a, HumanBodyBones.RightToes);
            if (_hips == null || _spine == null || _spine.parent != _hips) return false;
            _chainCount = 1;
            _chain[0] = _spine;
            foreach (var bone in new[] { HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            {
                var t = LR2Bones.Get(a, bone);
                if (t != null && t != _chain[_chainCount - 1] && t.IsChildOf(_chain[_chainCount - 1])) _chain[_chainCount++] = t;
            }
            foreach (var f in _feet)
            {
                if (f.thigh == null || f.shin == null || f.foot == null || f.toes == null) return false;
                f.thighLength = Vector3.Distance(f.thigh.position, f.shin.position);
                f.shinLength = Vector3.Distance(f.shin.position, f.foot.position);
            }
            return true;
        }

        /// <summary>The resting pose comes from the skinned mesh, so it does not matter which clip plays right now.</summary>
        private bool ReadRest()
        {
            foreach (var skin in _soldier.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.sharedMesh == null) continue;
                var bones = skin.bones;
                var binds = skin.sharedMesh.bindposes;
                if (binds.Length < bones.Length) continue;
                bool Rest(Transform t, out Vector3 p, out Quaternion q)
                {
                    int i = System.Array.IndexOf(bones, t);
                    p = default; q = Quaternion.identity;
                    if (i < 0) return false;
                    Matrix4x4 m = binds[i].inverse;
                    p = m.GetColumn(3);
                    q = m.rotation;
                    return true;
                }
                var at = new Vector3[2, 4]; var turned = new Quaternion[2, 4];
                bool all = Rest(_hips, out _, out Quaternion hips);
                for (int s = 0; s < 2 && all; s++)
                {
                    all &= Rest(_feet[s].thigh, out at[s, 0], out turned[s, 0]);
                    all &= Rest(_feet[s].shin, out at[s, 1], out turned[s, 1]);
                    all &= Rest(_feet[s].foot, out at[s, 2], out turned[s, 2]);
                    all &= Rest(_feet[s].toes, out at[s, 3], out turned[s, 3]);
                }
                if (!all) continue;
                Vector3 up = (at[0, 0] + at[1, 0] - at[0, 2] - at[1, 2]).normalized;
                Vector3 right = Vector3.ProjectOnPlane(at[1, 0] - at[0, 0], up).normalized;
                Vector3 ahead = Vector3.Cross(right, up);
                Quaternion undo = Quaternion.Inverse(Quaternion.LookRotation(ahead, up));
                _hipsRest = undo * hips;
                for (int s = 0; s < 2; s++)
                {
                    var f = _feet[s];
                    float size = f.thighLength / Mathf.Max(1e-5f, Vector3.Distance(at[s, 0], at[s, 1]));    // the mesh may be in centimetres
                    Vector3 thigh = undo * (at[s, 1] - at[s, 0]).normalized, shin = undo * (at[s, 2] - at[s, 1]).normalized;
                    f.thighRest = undo * turned[s, 0];
                    f.shinRest = undo * turned[s, 1];
                    f.thighAim = Quaternion.Inverse(Quaternion.LookRotation(thigh, Vector3.forward)) * f.thighRest;
                    f.shinAim = Quaternion.Inverse(Quaternion.LookRotation(shin, Vector3.forward)) * f.shinRest;
                    Vector3 sole = undo * (at[s, 3] - at[s, 2]) * size;
                    Quaternion straight = Quaternion.AngleAxis(-Mathf.Atan2(sole.x, sole.z) * Mathf.Rad2Deg, Vector3.up);
                    f.footRest = straight * undo * turned[s, 2];
                    f.toesRest = straight * undo * turned[s, 3];
                    f.ankleToBall = straight * sole;
                    // the ball of the foot stands this high; the soles of the boots are 2.5 cm under it
                    f.ballHeight = Mathf.Clamp(LowestUnder(skin, at[s, 3], up) * size, 0.015f, 0.06f);
                }
                return true;
            }
            Debug.LogWarning("[LR2] B354: no resting pose of the legs found on " + name);
            return false;
        }

        private static float LowestUnder(SkinnedMeshRenderer skin, Vector3 toe, Vector3 up)
        {
            // reading the vertices of a mesh that is not readable is an error, the boots of the robot are 2.6 cm
            return skin.sharedMesh.isReadable ? Vector3.Dot(toe, up) - LowestVertex(skin.sharedMesh, up) : 0.026f / Mathf.Max(1e-5f, 1f);
        }

        private static float LowestVertex(Mesh mesh, Vector3 up)
        {
            float low = float.MaxValue;
            foreach (var v in mesh.vertices) low = Mathf.Min(low, Vector3.Dot(v, up));
            return low;
        }

        private void OnDisable()
        {
            PutBack();
            _weight = 0f;
            _fresh = true;
        }

        // ------------------------------------------------------------------ one frame

        private bool Wants =>
            _movement.Stance != SoldierStance.Prone && !_soldier.IsProning &&
            (_movement.State != SoldierMoveState.InAir || _movement.StepsDown) && (_movement.State != SoldierMoveState.Sliding || _movement.SlideRising) && _movement.State != SoldierMoveState.Mantling &&
            _movement.State != SoldierMoveState.Rolling &&
            // a heavy landing has the legs until it is well on the way up (LR2Falls)
            !(_movement.HeavyLanding && _movement.LandAge < 0.6f * LR2FallCurves.Length(_movement.LandGrade, _movement.LandHeight));

        private void LateUpdate()
        {
            PelvisMoved = false;
            SpineShared = false;
            HipsLate = Vector3.zero;
            if (!_ready) return;
            if (_soldier.IsDead) { _heldCount = 0; _weight = 0f; _fresh = true; _edgeKnown = false; _edge = default; return; }
            var data = LR2LegData.Get();
            if (data == null) return;
            if (_bot != null && _bot.IsDistantOffscreenThrottled) { _weight = 0f; _fresh = true; _edgeKnown = false; _edge = default; _hipsLate = Vector3.zero; return; }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            bool wants = Wants;
            StepHipsLate(wants, dt);
            if (_movement.Stance == SoldierStance.Prone) { _lying = true; _risingFor = 0f; }
            else if (_lying)
            {
                // getting up: the clip rolls him onto his knees first; legs that already stand would turn over under a lying body
                _risingFor += dt;
                if (_head == null || (_head.position - _hips.position).normalized.y > 0.8f || _risingFor > 1.2f) _lying = false;
                else wants = false;
            }
            bool fromSlide = SlideFoot && _movement.SlideRising;
            _weight = Mathf.MoveTowards(_weight, wants ? 1f : 0f, dt / (wants ? fromSlide || _slideFoot ? 0.06f : 0.14f : 0.09f));
            Vector3 at = transform.position;
            StepEdge(at, dt);
            if (_weight <= 0f) { _fresh = true; HoldEdge(); return; }

            if ((at - _lastAt).sqrMagnitude > 1f) _fresh = true;                   // a new life or a big correction
            Vector3 gone = _fresh || dt < 1e-4f ? Vector3.zero : (at - _lastAt) / dt;
            _lastAt = at;
            if (_fresh)
            {
                Begin(at);
                if (fromSlide) PlantSlideFoot(at);
            }
            float soon = 1f - Mathf.Exp(-dt / 0.12f);
            _rise += (gone.y - _rise) * soon;
            _run += (new Vector2(gone.x, gone.z).magnitude - _run) * soon;

            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            _onStair = false;
            if (_stairs && LR2Stairs.TryTread(at, out float under, out _, out _, out float riser, out _) && Mathf.Abs(under - at.y) < 0.5f)
            {
                _onStair = true;
                _riser = riser;
            }
            Steer(data, dt);
            bool climbs = Climbs(at);
            if (_gait && !climbs) LeaveStairs();
            if (climbs) StairWalk(at, dt);
            else if (_moving) Walk(data, at, dt);
            else StandStill(data, at, dt);
            Draw(at, dt);
            s_ticks += System.Diagnostics.Stopwatch.GetTimestamp() - began;
            s_frames++;
        }

        /// <summary>
        /// The controller lifts a soldier onto an edge of up to 42 cm in one frame, and everybody who looked at him saw the whole body
        /// snap up (film of 12-24). His hips stay where they were and follow; the foot behind stays on the lower ground. The player's own
        /// view has the same in <see cref="BodycamRig"/> and is left as it is. Stairs are ramps, a slope is not an edge.
        /// The same when he comes over the edge out of a hop, or the ground is gone again in the very next frame (film of 12-31: 28 cm at
        /// once from kerb to kerb); what a jump lifts him by itself is no edge.
        /// </summary>
        private void StepEdge(Vector3 at, float dt)
        {
            bool climbs = _movement.State == SoldierMoveState.Mantling;
            bool stands = _movement.IsGrounded && !climbs, stood = _stoodBefore;
            Vector3 moved = at - _edgeAt;
            _stoodBefore = stands;
            _edgeAt = at;
            _edge.Step(0f, EdgeTau, dt, 0.001f);
            _sinceEdge += dt;
            if (climbs || !_edgeKnown || EdgeSnaps || _soldier.IsLocalPlayer || moved.sqrMagnitude > 1f) { _edge = default; _edgeKnown = true; _roseBy = 0f; return; }
            bool goesOn = _sinceEdge < EdgeGoesOn, flies = !stands || !stood;
            // what he was rising with already; the controller's own speed has the lift of the edge in it
            float jump = flies ? Mathf.Clamp(_roseBy, 0f, JumpMost) * dt : 0f;
            _roseBy = dt > 1e-4f ? moved.y / dt : 0f;
            if (moved.y <= (flies ? EdgeRise + JumpMost * dt : goesOn ? 0.004f : EdgeRise) || LR2Stairs.On(at, out _)) return;
            float slope = 0f;
            if (Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out var hit, 0.7f, LR2Layers.GroundMask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore) && hit.normal.y > 0.3f)
                slope = Mathf.Max(0f, -(hit.normal.x * moved.x + hit.normal.z * moved.z) / hit.normal.y);
            float edge = moved.y - slope - jump;
            if (edge > EdgeRise) _sinceEdge = 0f;
            else if (!goesOn || edge <= 0.004f) return;
            _edge.x = Mathf.Min(EdgeMost, _edge.x + edge);
        }

        /// <summary>Over an edge while the clips have the legs (out of the air): the whole body follows as it is, the eye has its own way.</summary>
        private void HoldEdge()
        {
            if (_edge.x <= 0f || _movement.Stance == SoldierStance.Prone) return;
            Transform eye = _soldier.ViewCamera != null ? _soldier.ViewCamera.transform : null;
            Vector3 eyeAt = eye != null ? eye.position : Vector3.zero;
            _heldCount = 0;
            Hold(_hips);
            _hips.position += Vector3.down * _edge.x;
            if (eye != null) eye.position = eyeAt;
        }

        /// <summary>
        /// Out of a smooth slide the clips throw the hips 40 cm forward and 40 up in 0.18 s, 10 cm a frame, and the trunk was left lying behind
        /// them (12-24: the chest turned over by 120 degrees). The hips get a curve of their own up to the run; <see cref="LR2SlidePose"/>
        /// brings the trunk along on it.
        /// </summary>
        private void StepHipsLate(bool wants, float dt)
        {
            _hipsLate = Vector3.zero;
            if (_slidePose == null || !_slidePose.Active || dt < 1e-4f) { _comesUp = -1f; _hipsKnown = false; return; }
            Quaternion frame = Quaternion.Euler(0f, _soldier.Yaw, 0f);
            Vector3 clip = Quaternion.Inverse(frame) * (_hips.position - transform.position);
            if (_movement.SmoothSliding && !_movement.SlideRising || !_hipsKnown)
            {
                Vector3 way = _hipsKnown ? Vector3.ClampMagnitude((clip - _hipsClip) / dt, 3f) : Vector3.zero;
                _hipsSide = new LR2Glide(clip.x) { v = way.x };
                _hipsUp = new LR2Glide(clip.y) { v = way.y };
                _hipsAhead = new LR2Glide(clip.z) { v = way.z };
                _hipsClip = clip;
                _hipsKnown = true;
                _comesUp = -1f;
                _hipsHold = 1f;
                return;
            }
            _hipsClip = clip;
            _comesUp = _comesUp < 0f ? 0f : _comesUp + dt;
            _hipsSide.Step(clip.x, HipsUpTau, dt);
            _hipsUp.Step(clip.y, HipsUpTau, dt);
            _hipsAhead.Step(clip.z, HipsUpTau, dt);
            _hipsHold = Mathf.MoveTowards(_hipsHold, wants ? 1f : 0f, dt / 0.09f);
            float own = _hipsHold * (1f - Mathf.SmoothStep(0f, 1f, (_comesUp - 0.28f) / 0.22f));
            if (own > 0f) _hipsLate = frame * (new Vector3(_hipsSide.x, _hipsUp.x, _hipsAhead.x) - clip) * own;
        }

        private void Begin(Vector3 at)
        {
            _fresh = false;
            _flow = LR2Anim.MoveFlow;
            _stairs = LR2Anim.Stairs;
            _hipLead = _hipLeadSpeed = 0f;
            _turnLimit = MaxHipTurn;
            _beat = 1f; _beatSpeed = 0f;
            _accel = _lean = Vector3.zero;
            _planted = null;
            _stopping = _slideFoot = false;
            _sinceCut = 10f;
            _keysUp = -1f;
            _onStair = false;
            _gait = false;
            _stairLean = _stairLeanSpeed = Vector3.zero;
            _legYaw = _soldier.Yaw;
            _legYawSpeed = 0f;
            _speed = Vector3.ProjectOnPlane(_movement.Velocity, Vector3.up);
            _speedBefore = _slow = _speed;
            _moving = _speed.magnitude > 0.45f;
            _stillFor = 0f;
            _rise = _run = 0f;
            _frame = -1f;
            _stride = 1f; _strideSpeed = _bend = _bendSpeed = _drop = _dropSpeed = 0f;
            _hipYawOff = _hipYawOffSpeed = 0f;
            _hipMoveOff = _hipMoveOffSpeed = Vector3.zero;
            foreach (var f in _feet)
            {
                // the feet start where the clip has them
                f.ball = f.toes.position;
                Vector3 sole = f.toes.position - f.foot.position;
                f.yaw = Mathf.Atan2(sole.x, sole.z) * Mathf.Rad2Deg;
                f.pitch = 0f;
                f.knee = 0f;
                f.off = f.offSpeed = Vector3.zero;
                f.offYaw = f.offYawSpeed = f.offPitch = f.offPitchSpeed = f.offKnee = f.offKneeSpeed = 0f;
                f.nailed = false;
                f.haveGround = false;
                f.clear = f.clearSpeed = f.lift = f.liftSpeed = 0f;
                f.step = -1f;
                f.tread = f.treadSpeed = Vector3.zero;
                f.settled = false;
                f.leave = false;
            }
        }

        // ------------------------------------------------------------------ where the legs look

        private void Steer(LR2LegData data, float dt)
        {
            Vector3 v = Vector3.ProjectOnPlane(_movement.Velocity, Vector3.up);
            _speed += (v - _speed) * (1f - Mathf.Exp(-dt / 0.035f));
            if (_flow)
            {
                Push(dt);
                Cuts(v, dt);
                Stops(v, dt);
            }
            float pace = _speed.magnitude, look = _soldier.Yaw;
            // the end of a slide: still crouched for the capsule, but the body is already on its way up
            bool comesUp = _movement.SlideRising && _movement.SlideStandsUp;
            int group = !comesUp && (_movement.Stance == SoldierStance.Crouching || _soldier.IsCrouching) ? 1 : 0;
            if (group != _group) { _group = group; _sinceSearch = 1f; }

            bool was = _moving;
            _moving = pace > (_moving ? 0.28f : 0.45f);
            // a reversal goes through a standstill that is none
            if (_planted != null && !_stopping) _moving = true;
            _stillFor = _moving ? 0f : _stillFor + dt;
            if (_moving != was)
            {
                if (_moving) { _frame = -1f; _sinceSearch = 1f; }
                else Halt();
            }

            float target;
            if (_moving)
            {
                // Seen from the chest: ahead, aside or back. The hips turn toward the way as far as a waist allows and the legs do
                // what is left. The borders are wide apart in both directions, so a direction between two of them does not flicker.
                float way = Mathf.DeltaAngle(look, Mathf.Atan2(_speed.x, _speed.z) * Mathf.Rad2Deg), size = Mathf.Abs(way);
                if (_flow)
                {
                    // no modes: the hips lead a little on a slant, not at all aside or straight back; running ahead they go where he runs
                    float lead = (_movement.IsAimingSlowdown ? HipLeadAimed : HipLead) * Mathf.Sin(2f * way * Mathf.Deg2Rad);
                    float run = Smooth01((pace - 4f) / 1.5f) * Smooth01((70f - size) / 20f);
                    lead = Mathf.Lerp(lead, Mathf.Clamp(way * 0.9f, -HipLeadRun, HipLeadRun), run);
                    // only the lead is slow: the legs follow a turn of the mouse as fast as before
                    if (!was) { _hipLead = Mathf.Clamp(Mathf.DeltaAngle(look, _legYaw), -MaxHipTurn, MaxHipTurn); _hipLeadSpeed = 0f; }
                    float before = _hipLead;
                    Spring(ref _hipLead, ref _hipLeadSpeed, lead, HipLeadHalf, dt);
                    _hipLead = before + Mathf.Clamp(_hipLead - before, -HipLeadRate * dt, HipLeadRate * dt);
                    _hipLeadSpeed = Mathf.Clamp(_hipLeadSpeed, -HipLeadRate, HipLeadRate);
                    target = look + _hipLead;
                }
                else
                {
                if (_mode == 0 && size > 74f || _mode == 2 && size < 106f || (_mode == 1 || _mode == -1) && (size < 62f || size > 118f) || !was)
                    _mode = size < 68f ? 0 : size > 112f ? 2 : way > 0f ? 1 : -1;
                if (_mode == 1 && way < 0f || _mode == -1 && way > 0f) _mode = -_mode;
                float turn = _mode == 0 ? way : _mode == 2 ? Mathf.DeltaAngle(180f, way) : way - 90f * _mode;
                target = look + Mathf.Clamp(turn, -48f, 48f);
                }
            }
            else
            {
                // on the spot the legs stay until the waist is turned too far, then they come after the look
                float waist = Mathf.DeltaAngle(_legYaw, look);
                bool turning = Mathf.Abs(_legYawSpeed) > 20f;
                target = Mathf.Abs(waist) > (turning ? 4f : 42f) ? look : _legYaw;
            }
            float half = _moving ? LegFrameHalf : 0.10f;
            Spring(ref _legYaw, ref _legYawSpeed, _legYaw + Mathf.DeltaAngle(_legYaw, target), half, dt);
            float over = Mathf.DeltaAngle(look, _legYaw);
            if (Mathf.Abs(over) > MaxHipTurn) _legYaw = look + Mathf.Sign(over) * MaxHipTurn;     // a flick of the mouse
        }

        /// <summary>The soldier stops: a foot in the air comes down in a step, a nailed one stays until its turn.</summary>
        private void Halt()
        {
            foreach (var f in _feet)
                if (!f.nailed && f != _planted) BeginStep(f);
        }

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        // ------------------------------------------------------------------ pushing off, cutting, stopping (B354 follow-on)

        /// <summary>The chest cannot lean (the gun is on it), so what is under it gives way: feet behind a push, pelvis half as far.</summary>
        private void Push(float dt)
        {
            if (dt < 1e-4f) return;
            Vector3 a = (_speed - _speedBefore) / dt;
            _speedBefore = _speed;
            _accel += (Vector3.ClampMagnitude(a, LeanAccelCap) - _accel) * (1f - Mathf.Exp(-dt / LeanSmooth));
            _lean = Vector3.ClampMagnitude(_accel * -LeanPerAccel, LeanCap);
        }

        /// <summary>
        /// A cut or a turn round: the speed changes against the way he was going. The outer foot, the one that is further toward the
        /// old way, is set down and pushes.
        /// </summary>
        private void Cuts(Vector3 v, float dt)
        {
            _sinceCut += dt;
            Vector3 change = v - _slow;
            bool cut = _sinceCut >= CutGap && _weight > 0.5f && change.sqrMagnitude > CutChange * CutChange &&
                       _slow.sqrMagnitude > CutSpeed * CutSpeed && Vector3.Dot(change, _slow) < Mathf.Cos(CutAngle * Mathf.Deg2Rad) * change.magnitude * _slow.magnitude;
            _slow += (v - _slow) * (1f - Mathf.Exp(-dt / 0.10f));
            // on a flight the feet have their treads: a step set down where a flat floor would take it is out of reach there
            if (!cut || FlightAt(transform.position)) return;
            _sinceCut = 0f;
            Vector3 old = -change.normalized;
            Vector3 at = transform.position;
            Foot foot = Vector3.Dot(_feet[0].ball - at, old) > Vector3.Dot(_feet[1].ball - at, old) ? _feet[0] : _feet[1];
            Plant(foot, at + old * CutAhead + Beside(foot, old), CutStep);
            _stopping = false;
        }

        /// <summary>The move keys are let go at speed: the leading foot goes to where the body will come to rest.</summary>
        private void Stops(Vector3 v, float dt)
        {
            if (_movement.IsMoving)
            {
                _keysUp = 0f;
                if (_stopping) Release(true);
                return;
            }
            if (_keysUp < 0f) return;
            // the short gap between two keys is no stop (SoldierMovement.MovesOn)
            if (_keysUp <= 0f) { _leftSpeed = _speed; _leftAt = transform.position; }
            _keysUp += dt;
            if (_keysUp < StopGap) return;
            _keysUp = -1f;
            if (_leftSpeed.sqrMagnitude < StopSpeed * StopSpeed || _weight < 0.5f || FlightAt(transform.position)) return;
            // standing still he slows down at 6.5 a second (SoldierMovement)
            Vector3 dir = _leftSpeed.normalized, at = transform.position;
            Vector3 rest = _leftAt + _leftSpeed / 6.5f;
            rest.y = at.y;
            Foot foot = Vector3.Dot(_feet[0].ball - at, dir) > Vector3.Dot(_feet[1].ball - at, dir) ? _feet[0] : _feet[1];
            Vector3 spot = rest + dir * StopAhead + Beside(foot, dir);
            spot = at + Vector3.ClampMagnitude(spot - at, StopReach);
            Plant(foot, spot, StopStep);
            _stopping = true;
        }

        /// <summary>The place of a foot beside the middle, across the way <paramref name="along"/>.</summary>
        private Vector3 Beside(Foot f, Vector3 along)
        {
            Vector3 side = Quaternion.Euler(0f, _legYaw, 0f) * new Vector3(f == _feet[0] ? -0.115f : 0.135f, 0f, 0f);
            return side - along * Vector3.Dot(side, along);
        }

        private void Plant(Foot f, Vector3 spot, float seconds)
        {
            if (_planted != null && _planted != f) Release(true);
            foreach (var each in _feet) each.settled = false;
            _slideFoot = false;
            _planted = f;
            _plantFrom = f.ball;
            _plantTo = spot;
            _plantFromYaw = f.yaw;
            _plantYaw = _legYaw + Mathf.Clamp(Mathf.DeltaAngle(_legYaw, f.yaw), -30f, 40f);
            _plantT = 0f;
            _plantSeconds = seconds;
            _plantHeld = 0f;
            f.nailed = false;
            f.catching = false;
            f.step = -1f;
        }

        // Owner 12-30: "Slide has weird knee anim". Coming up out of a slide the clip pulled the stretched leg back under him, the walk threw it
        // out again and pulled it in once more, and in his own view a knee jumped up for three frames. Now the heel comes down where the
        // foot is, the foot stays there, and he comes up over it. -lr2NoSlideFoot: as that was
        private static readonly bool SlideFoot = !LR2RunFlags.HasFlag("-lr2NoSlideFoot");
        private const float SlideFootSlap = 0.07f, SlideFootHold = 0.45f, SlideFootPast = 0.04f;
        private bool _slideFoot;

        private void PlantSlideFoot(Vector3 at)
        {
            Vector3 ahead = Quaternion.Euler(0f, _soldier.Yaw, 0f) * Vector3.forward;
            if (_speed.sqrMagnitude > 0.25f) ahead = _speed.normalized;
            var f = Vector3.Dot(_feet[0].foot.position - _feet[1].foot.position, ahead) > 0f ? _feet[0] : _feet[1];
            Vector3 heel = f.foot.position, sole = f.toes.position - heel;
            float reach = Vector3.Dot(heel - at, ahead);
            if (reach < 0.2f) return;                                           // not stretched out: nothing to stand on
            Vector3 flat = Quaternion.Euler(0f, f.yaw, 0f) * new Vector3(0f, 0f, new Vector2(f.ankleToBall.x, f.ankleToBall.z).magnitude);
            Plant(f, heel + flat, SlideFootSlap);
            f.pitch = Mathf.Clamp(-Mathf.Atan2(sole.y, new Vector2(sole.x, sole.z).magnitude) * Mathf.Rad2Deg - 25f, -35f, 0f);
            _slideFoot = true;
        }

        /// <summary>He is over it, or he has stopped short of it.</summary>
        private bool PastSlideFoot(Vector3 at)
        {
            Vector3 way = _speed.sqrMagnitude > 0.25f ? _speed.normalized : Quaternion.Euler(0f, _soldier.Yaw, 0f) * Vector3.forward;
            return _plantHeld > SlideFootHold || Vector3.Dot(_planted.ball - at, way) < SlideFootPast;
        }

        /// <summary>The planted foot goes back to the motion, from where it is.</summary>
        private void Release(bool catching)
        {
            var f = _planted;
            _planted = null;
            _stopping = _slideFoot = false;
            if (f == null) return;
            f.nailed = false;
            f.catching = catching;
            f.leave = true;
        }

        /// <summary>One frame of the planted foot: the quick step to its spot, then it stands there.</summary>
        private void Planted(float ground, float dt)
        {
            var f = _planted;
            if (_plantT < 1f)
            {
                _plantT = Mathf.Min(1f, _plantT + dt / _plantSeconds);
                float e = _plantT * _plantT * (3f - 2f * _plantT);
                f.ball = Vector3.Lerp(_plantFrom, _plantTo, e);
                f.ball.y = Mathf.Lerp(_plantFrom.y, ground + f.ballHeight, e) + Mathf.Sin(Mathf.PI * _plantT) * (_stopping ? 0.05f : 0.045f);
                f.yaw = _plantFromYaw + Mathf.DeltaAngle(_plantFromYaw, _plantYaw) * e;
                if (_plantT < 1f) return;
                Nail(f, new Vector3(f.ball.x, ground + f.ballHeight, f.ball.z), f.yaw);
                f.ball = f.nail;
                Plants++;
                PlantSteps++;
                return;
            }
            _plantHeld += dt;
            f.ball = new Vector3(f.nail.x, Mathf.Lerp(f.ball.y, ground + f.ballHeight, 1f - Mathf.Exp(-dt / 0.03f)), f.nail.z);
            f.yaw = f.nailYaw;
        }

        /// <summary>Is the planted foot done: held long enough, or left behind.</summary>
        private bool LeftBehind(Vector3 at, float held, float reach)
        {
            var f = _planted;
            if (_plantT < 1f) return false;
            Vector3 gap = f.ball - at;
            gap.y = 0f;
            return _plantHeld >= held || gap.sqrMagnitude > reach * reach;
        }

        // ------------------------------------------------------------------ walking

        private void Walk(LR2LegData data, Vector3 at, float dt)
        {
            Quaternion legs = Quaternion.Euler(0f, _legYaw, 0f), undo = Quaternion.Inverse(legs);
            Vector3 v3 = undo * _speed;
            Vector2 v = new Vector2(v3.x, v3.z);
            float pace = v.magnitude;

            _sinceSearch += dt;
            int last = _frame >= 0f ? data.LastOf((int)_frame) : 0;
            if (_frame < 0f || _sinceSearch > SearchEvery || (v - _searchedFor).sqrMagnitude > 0.8f && _sinceSearch > 0.05f || _frame >= last - 2)
            {
                Search(data, at, undo, v, last);
                last = data.LastOf((int)_frame);
            }

            int i = (int)_frame;
            Vector2 way = new Vector2(data.WayX[i], data.WayZ[i]);
            float own = Mathf.Max(0.35f, way.magnitude), ratio = pace / own;
            float beat = BeatOf(data, i, ratio, pace);
            if (_flow)
            {
                Spring(ref _beat, ref _beatSpeed, beat, 0.05f, dt);
                beat = _beat;
            }
            Spring(ref _stride, ref _strideSpeed, Mathf.Clamp(ratio / beat, 0.55f, 1.6f), 0.07f, dt);
            float bend = way.magnitude > 0.3f ? Mathf.DeltaAngle(Mathf.Atan2(way.x, way.y) * Mathf.Rad2Deg, Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg) : 0f;
            Spring(ref _bend, ref _bendSpeed, Mathf.Clamp(bend, -40f, 40f), 0.07f, dt);

            _frame = Mathf.Min(_frame + beat * data.Rate * dt, last - 0.01f);
            Row(data, _frame);
            Vector3 ahead = pace > 0.05f ? new Vector3(v.x, 0f, v.y) / pace : Vector3.forward;
            Quaternion turned = Quaternion.AngleAxis(_bend, Vector3.up);
            Hips(data, dt);

            for (int s = 0; s < 2; s++)
            {
                var f = _feet[s];
                f.settled = false;                              // he goes: the foot of a stop is a foot like the other one again
                Goal(s, ahead, turned, out Vector3 ball, out float yaw, out float pitch, out float knee, out bool stands);
                Vector3 want = at + legs * ball;
                float ground = Ground(f, OnStair(f, want, at, dt), at, dt);
                want.y = ground + f.ballHeight + Mathf.Max(0f, ball.y);
                Vector3 bare = want + f.tread;
                want = bare + _lean;                                            // a foot that is free lags behind a push
                float wantYaw = _legYaw + yaw;

                Fade(f, dt);
                if (f == _planted)
                {
                    Vector3 was = f.ball;
                    Planted(ground, dt);
                    f.pitch = Mathf.Lerp(f.pitch, 0f, 1f - Mathf.Exp(-dt / 0.04f));
                    f.knee += Mathf.DeltaAngle(f.knee, knee) * (1f - Mathf.Exp(-dt / 0.06f));
                    f.clear = f.clearSpeed = f.lift = f.liftSpeed = 0f;
                    f.step = -1f;
                    if (_plantT >= 1f) SlideMetres += new Vector2(f.ball.x - was.x, f.ball.z - was.z).magnitude;
                    if (_slideFoot && _plantT >= 1f ? PastSlideFoot(at) : LeftBehind(at, _stopping ? float.MaxValue : CutHold, _stopping ? StopReach + 0.15f : CutReach))
                    {
                        Release(true);
                    }
                    continue;
                }
                if (f.leave)
                {
                    f.leave = false;
                    Leave(f, want, wantYaw, pitch, knee);
                }
                if (f.step >= 0f)
                {
                    // he starts in the middle of a step on the spot: the rest of it flows into the walk
                    f.step = -1f;
                    Leave(f, want, wantYaw, pitch, knee);
                }
                if (f.nailed)
                {
                    Vector3 gap = bare - f.nail; gap.y = 0f;
                    bool pulled = gap.sqrMagnitude > LetGo * LetGo || Mathf.Abs(Mathf.DeltaAngle(wantYaw, f.nailYaw)) > 40f;
                    if (!stands || pulled)
                    {
                        f.nailed = false;
                        f.catching = stands;
                        f.off = new Vector3(f.nail.x - want.x, f.ball.y - want.y, f.nail.z - want.z);
                        f.offSpeed = Vector3.zero;
                        f.offYaw = Mathf.DeltaAngle(wantYaw, f.nailYaw);
                        f.offYawSpeed = 0f;
                    }
                }
                Vector3 before = f.ball;
                if (!f.nailed)
                {
                    f.ball = want + f.off;
                    f.ball.y = Mathf.Max(f.ball.y, ground + f.ballHeight);
                    f.yaw = wantYaw + f.offYaw;
                    // the captured people walked on a smooth floor in soft shoes and let a foot brush over it: in a crouch it went
                    // along the ground at 7 m/s. A foot that swings fast stays a little above it, one that comes down slowly does not.
                    float fast = dt > 0f ? new Vector2(f.ball.x - before.x, f.ball.z - before.z).magnitude / dt : 0f;
                    Spring(ref f.clear, ref f.clearSpeed, stands ? 0f : (_onStair ? _riser + 0.04f : Clearance) * Mathf.Clamp01((fast - 0.6f) / 1.8f), 0.022f, dt);
                    if (f.clear > 1e-4f)
                    {
                        float over = f.ball.y - ground - f.ballHeight, gap = over - f.clear, soft = 0.35f * f.clear;
                        f.ball.y = ground + f.ballHeight + 0.5f * (over + f.clear + Mathf.Sqrt(gap * gap + soft * soft));
                    }
                    float lift = 0f;
                    if (f.catching)
                    {
                        // pulled off its place while the motion says it stands: a quick step to where it belongs, not nailed again on the spot
                        float away = new Vector2(f.off.x, f.off.z).magnitude;
                        lift = Mathf.Min(0.07f, 0.3f * away);
                        if (!stands || (away < 0.05f && Mathf.Abs(f.offYaw) < 8f)) f.catching = false;
                    }
                    Spring(ref f.lift, ref f.liftSpeed, lift, LiftHalf, dt);
                    f.ball.y += f.lift;
                    // a foot left a step or two up does not swing at the height of the hip
                    if (_onStair) f.ball.y = Mathf.Max(ground + f.ballHeight, Mathf.Min(f.ball.y, at.y + (_rise < -0.2f ? StairHighDown : StairHighUp)));
                    // on a stair it is the tread under the foot that counts, not the ground that is still on its way there
                    float floor = _onStair ? TreadUnder(f.ball, at.y, ground) : ground;
                    if (stands && !f.catching && f.ball.y < floor + f.ballHeight + 0.035f && f.ball.y > floor - 0.1f)
                    {
                        if (_onStair) { f.ball.y = floor + f.ballHeight; f.ground = floor; f.groundSpeed = 0f; }
                        f.nailed = true;
                        f.nail = f.ball;
                        f.nailYaw = f.yaw;
                        Plants++;
                    }
                }
                else
                {
                    f.ball = new Vector3(f.nail.x, Mathf.Lerp(f.ball.y, ground + f.ballHeight, 1f - Mathf.Exp(-dt / 0.03f)), f.nail.z);
                    f.yaw = f.nailYaw;
                    f.clear = f.clearSpeed = f.lift = f.liftSpeed = 0f;
                }
                f.pitch = pitch + f.offPitch;
                f.knee = knee + f.offKnee;
                if (stands) SlideMetres += new Vector2(f.ball.x - before.x, f.ball.z - before.z).magnitude;
            }
        }

        /// <summary>More of a higher speed is a quicker beat, the rest a longer stride.</summary>
        private static float Beat(float ratio) => Mathf.Clamp(Mathf.Pow(ratio, 0.62f), 0.72f, 1.5f);

        /// <summary>At a walk and faster a person takes so many steps a second whatever the captured one did (2.4 at 2 m/s, 3.2 at 6).</summary>
        private float BeatOf(LR2LegData data, int frame, float ratio, float pace)
        {
            if (!_flow || pace <= 1.5f) return Beat(ratio);
            float own = data.Cadence[frame];
            if (own <= 0f) return Beat(ratio);
            float beat = Mathf.Clamp(Mathf.Clamp(1.8f + 0.3f * pace, 1.6f, 3.2f) / own, 0.7f, 1.4f);
            // fewer steps are longer ones, and a slow captured step stretched that far is out of the reach of a leg
            return Mathf.Max(beat, Mathf.Min(ratio / (pace < 3f ? LongestSlowStride : LongestStride), Beat(ratio)));
        }

        /// <summary>What the motion wants of one foot, with the stride made as long as the speed needs it.</summary>
        private void Goal(int side, Vector3 ahead, Quaternion turned, out Vector3 ball, out float yaw, out float pitch, out float knee, out bool stands)
        {
            int c = D.FootAt + side * D.FootSize;
            ball = turned * new Vector3(_row[c + D.BallX], _row[c + D.BallY], _row[c + D.BallZ]);
            float along = Vector3.Dot(ball, ahead);
            ball += ahead * (along * (_stride - 1f));
            ball.y *= Mathf.Clamp(1f + (_stride - 1f) * 1.2f, 1f, 1.5f);           // a longer stride is a higher one
            yaw = _row[c + D.FootYaw] * Mathf.Rad2Deg + _bend * 0.5f;
            pitch = _row[c + D.FootPitch] * Mathf.Rad2Deg;
            knee = _row[c + D.Knee] * Mathf.Rad2Deg + _bend * 0.5f;
            stands = _row[c + D.Stands] > 0.5f;
        }

        private void Search(LR2LegData data, Vector3 at, Quaternion undo, Vector2 v, int last)
        {
            _sinceSearch = 0f;
            _searchedFor = v;
            float pace = v.magnitude;
            float top = Mathf.Abs(v.x) > Mathf.Abs(v.y) ? data.TopAside[_group] : v.y > 0f ? data.TopAhead[_group] : data.TopBack[_group];
            Vector2 go = pace > top ? v * (top / pace) : v;

            var q = _wanted;
            int now = (int)_frame;
            if (now > 0 && now < last)
            {
                // the feet as the motion has them (not as drawn: those are still on their way there)
                for (int s = 0; s < 2; s++)
                {
                    int c = D.FootAt + s * D.FootSize;
                    Vector3 fast = data.BallSpeed(now, s);
                    q[s * 3] = data.Frames[now * D.Columns + c]; q[s * 3 + 1] = data.Frames[now * D.Columns + c + 1]; q[s * 3 + 2] = data.Frames[now * D.Columns + c + 2];
                    q[6 + s * 3] = fast.x; q[7 + s * 3] = fast.y; q[8 + s * 3] = fast.z;
                }
            }
            else
            {
                for (int s = 0; s < 2; s++)
                {
                    var f = _feet[s];
                    Vector3 p = undo * (f.ball - at);
                    q[s * 3] = p.x; q[s * 3 + 1] = Mathf.Max(0f, p.y - f.ballHeight); q[s * 3 + 2] = p.z;
                    q[6 + s * 3] = q[7 + s * 3] = q[8 + s * 3] = 0f;
                }
            }
            q[12] = go.x; q[13] = go.y;
            float turn = Mathf.Clamp(_legYawSpeed * Mathf.Deg2Rad, -4f, 4f), yaw = 0f, x = 0f, z = 0f;
            const int steps = 12;
            const float h = 0.6f / steps;
            for (int k = 1; k <= steps; k++)
            {
                x += (go.x * Mathf.Cos(yaw) + go.y * Mathf.Sin(yaw)) * h;
                z += (go.y * Mathf.Cos(yaw) - go.x * Mathf.Sin(yaw)) * h;
                yaw += turn * Mathf.Exp(-5f * k * h) * h;
                if (k % (steps / 3) != 0) continue;
                int o = (k / (steps / 3) - 1) * 2;
                q[14 + o] = x; q[15 + o] = z;
                q[20 + o] = Mathf.Sin(yaw); q[21 + o] = Mathf.Cos(yaw);
            }
            data.Scale(q);

            bool goesOn = now > 0 && now < last - 6;
            // the motion that plays is worth staying in: change only for something clearly better
            float best = goesOn ? data.Distance(q, now, _scratch) * 0.82f : float.MaxValue;
            int found = data.Find(_group, q, ref best);
            if (found < 0 || goesOn && Mathf.Abs(found - now) < 7)
            {
                if (goesOn) return;
                if (found < 0) found = Mathf.Max(0, now - 10);
            }
            Flow(data, at, found, v);
        }

        /// <summary>Goes over to another moment. What is drawn does not jump: the difference is kept and fades.</summary>
        private void Flow(LR2LegData data, Vector3 at, int frame, Vector2 v)
        {
            Jumps++;
            float hipYaw = _hipYaw; Vector3 hipMove = _hipMove;
            bool first = _frame < 0f;
            _frame = frame;
            Row(data, _frame);
            Vector2 way = new Vector2(data.WayX[frame], data.WayZ[frame]);
            float pace = v.magnitude, own = Mathf.Max(0.35f, way.magnitude), ratio = pace / own;
            if (first)
            {
                _beat = BeatOf(data, frame, ratio, pace);
                _beatSpeed = 0f;
                _stride = Mathf.Clamp(ratio / _beat, 0.55f, 1.6f);
                _bend = _strideSpeed = _bendSpeed = 0f;
            }
            Vector3 ahead = pace > 0.05f ? new Vector3(v.x, 0f, v.y) / pace : Vector3.forward;
            Quaternion legs = Quaternion.Euler(0f, _legYaw, 0f), turned = Quaternion.AngleAxis(_bend, Vector3.up);
            for (int s = 0; s < 2; s++)
            {
                var f = _feet[s];
                Goal(s, ahead, turned, out Vector3 ball, out float yaw, out float pitch, out float knee, out _);
                Vector3 want = at + legs * ball;
                want.y = (f.haveGround ? f.ground : at.y) + f.ballHeight + Mathf.Max(0f, ball.y);
                want += f.tread + _lean;
                Leave(f, want, _legYaw + yaw, pitch, knee);
            }
            HipsOf(data, out Vector3 move, out float turn, out _);
            _hipYawOff = Mathf.DeltaAngle(turn, hipYaw);
            _hipMoveOff = hipMove - move;
            _hipYawOffSpeed = 0f;
            _hipMoveOffSpeed = Vector3.zero;
        }

        private static void Leave(Foot f, Vector3 want, float yaw, float pitch, float knee)
        {
            f.off = f.ball - want; f.offSpeed = Vector3.zero;
            f.off.y -= f.lift;      // the lift is put on again in the same frame
            f.offYaw = Mathf.DeltaAngle(yaw, f.yaw); f.offYawSpeed = 0f;
            f.offPitch = Mathf.DeltaAngle(pitch, f.pitch); f.offPitchSpeed = 0f;
            f.offKnee = Mathf.DeltaAngle(knee, f.knee); f.offKneeSpeed = 0f;
        }

        private static void Fade(Foot f, float dt)
        {
            Spring(ref f.off.x, ref f.offSpeed.x, 0f, FlowHalf, dt);
            Spring(ref f.off.y, ref f.offSpeed.y, 0f, FlowHalf * 0.7f, dt);
            Spring(ref f.off.z, ref f.offSpeed.z, 0f, FlowHalf, dt);
            Spring(ref f.offYaw, ref f.offYawSpeed, 0f, FlowHalf, dt);
            Spring(ref f.offPitch, ref f.offPitchSpeed, 0f, FlowHalf, dt);
            Spring(ref f.offKnee, ref f.offKneeSpeed, 0f, FlowHalf, dt);
        }

        // ------------------------------------------------------------------ on a flight

        /// <summary>The flight under him, if any.</summary>
        private bool FlightAt(Vector3 at)
        {
            if (!_stairs || !LR2Stairs.TryFlight(at, out Vector3 bottom, out Vector3 dir, out float rise, out float run, out int steps)) return false;
            _flightAt = bottom; _flightDir = dir; _flightSide = new Vector3(dir.z, 0f, -dir.x);
            _flightRise = rise; _flightRun = run; _flightSteps = steps;
            return true;
        }

        /// <summary>Is he going up or down a flight (not across it, not standing).</summary>
        private bool Climbs(Vector3 at)
        {
            if (!_moving || _planted != null || !FlightAt(at)) return false;
            float along = Vector3.Dot(_speed, _flightDir), size = Mathf.Abs(along);
            // once on the stair step, a turn back slows him to nothing without taking him off it
            if (_gait ? size < 0.5f * _speed.magnitude : size < 0.45f || size < 0.55f * _speed.magnitude) return false;
            float travel = _gait && size < 0.4f ? _travel : Mathf.Sign(along);
            // past the far end there is nothing left to climb
            float s = AlongOf(at);
            if (travel > 0f ? s > _flightRun + 0.25f : s < -0.25f) return false;
            // StairWalk starts over, from the foot that stands: the other way, or the next flight (its metres are not these)
            if (_gait && (travel != _travel || (_flightAt - _gaitFlight).sqrMagnitude > 0.01f)) _gait = false;
            _gaitFlight = _flightAt;
            _travel = travel;
            _onStair = true;
            _riser = _flightRise / _flightSteps;
            return true;
        }

        /// <summary>Back to the captured motion, from where the feet are.</summary>
        private void LeaveStairs()
        {
            _gait = false;
            _frame = -1f;
            _sinceSearch = 1f;
            foreach (var f in _feet)
            {
                f.catching = false;
                f.off = f.offSpeed = f.tread = f.treadSpeed = Vector3.zero;
                if (!_moving && f.nailed)
                {
                    // he stands: a foot on its tread stays there
                    f.haveGround = true;
                    f.ground = f.nail.y - f.ballHeight;
                    f.groundSpeed = 0f;
                    continue;
                }
                f.leave = true;
                f.nailed = f.haveGround = false;
            }
        }

        /// <summary>Height of the drawn steps over the foot of the flight, at <paramref name="s"/> metres up it.</summary>
        private float StepHeight(float s)
        {
            if (s < 0f) return 0f;
            if (s >= _flightRun) return _flightRise;
            return (Mathf.Min(_flightSteps - 1, (int)(s / (_flightRun / _flightSteps))) + 1) * (_flightRise / _flightSteps);
        }

        /// <summary>What a swinging boot has to stay over: every step's edge with room for toe and heel, sloping away so that the
        /// foot rises before it gets there.</summary>
        private float OverEdges(float s)
        {
            float tread = _flightRun / _flightSteps, riser = _flightRise / _flightSteps, most = StepHeight(s);
            int here = Mathf.FloorToInt(s / tread);
            for (int k = here - 2; k <= here + 2; k++)
            {
                if (k < 0 || k >= _flightSteps) continue;
                float away = Mathf.Max(0f, Mathf.Max(k * tread - 0.07f - s, s - (k + 1) * tread - 0.05f));
                most = Mathf.Max(most, (k + 1) * riser - away * 2.5f);
            }
            return most;
        }

        /// <summary>The place for the ball of a foot near <paramref name="s"/>: on a tread, so that toe and heel are on it.</summary>
        private float OnATread(float s, float facing)
        {
            float tread = _flightRun / _flightSteps, part = facing > 0.3f ? 0.6f : facing < -0.3f ? 0.4f : 0.5f;
            int k = Mathf.RoundToInt(s / tread - part);
            if (k < 0) return Mathf.Min(s, -0.1f);
            if (k >= _flightSteps) return Mathf.Max(s, _flightRun + 0.1f);
            return (k + part) * tread;
        }

        private float AlongOf(Vector3 p) => (p.x - _flightAt.x) * _flightDir.x + (p.z - _flightAt.z) * _flightDir.z;
        private float AcrossOf(Vector3 p) => (p.x - _flightAt.x) * _flightSide.x + (p.z - _flightAt.z) * _flightSide.z;

        /// <summary>How far up one step goes: one, two or three treads, two at a time when he sprints and the step is low.</summary>
        private float StepAlong()
        {
            float tread = _flightRun / _flightSteps, riser = _flightRise / _flightSteps;
            float want = Mathf.Abs(Vector3.Dot(_speed, _flightDir)) > RunOnStairs ? RunStepAlong : WalkStepAlong;
            int treads = Mathf.Clamp(Mathf.RoundToInt(want / tread), 1, 3);
            if (treads > 1 && treads * riser > MostRisePerStep) treads--;
            return treads * tread;
        }

        private void Lift(int side, float r)
        {
            var f = _feet[side];
            var other = _feet[1 - side];
            float step = StepAlong(), lead = _travel > 0f ? UpLead : DownLead;
            float facing = Vector3.Dot(Quaternion.Euler(0f, _legYaw, 0f) * Vector3.forward, _flightDir);
            // one step past the other foot; never behind the body, never out of its reach
            float ahead = (other.nailed ? AlongOf(other.nail) : other.toS) * _travel;
            float u = Mathf.Clamp(ahead + step, r + lead + 0.1f, r + lead + step + 0.15f);
            float to = OnATread(u * _travel, facing);
            if (to * _travel < ahead + 0.1f) to = OnATread(to + _travel * _flightRun / _flightSteps, facing);
            f.fromS = AlongOf(f.ball);
            f.fromAcross = AcrossOf(f.ball);
            f.fromY = f.ball.y;
            f.fromYaw = f.yaw;
            f.fromPitch = f.pitch;
            f.toS = to;
            f.fromR = r;
            f.toR = Mathf.Max(to * _travel - lead, r + 0.3f * step);
            f.swung = 0f;
            f.airY = float.NaN;
            f.nailed = false;
        }

        /// <summary>
        /// The captured motions were walked on a flat floor, so a flight has its own steps. They go by the way the body has come,
        /// not by time: a foot swings from its tread over the edges to one further on while the body passes the other, and stands
        /// there, nailed, until the body is so far past that the leg would not reach.
        /// </summary>
        private void StairWalk(Vector3 at, float dt)
        {
            float r = AlongOf(at) * _travel, along = Mathf.Abs(Vector3.Dot(_speed, _flightDir));
            float behind = _travel > 0f ? UpBehind : DownBehind;
            if (!_gait)
            {
                _gait = true;
                // the foot that stands (or is nearest to its step) stays, the other one starts
                float Over(Foot f) => f.ball.y - _flightAt.y - StepHeight(AlongOf(f.ball)) - f.ballHeight;
                int stays = AlongOf(_feet[0].ball) * _travel > AlongOf(_feet[1].ball) * _travel ? 0 : 1;
                if (Mathf.Abs(Over(_feet[stays])) > 0.06f && Mathf.Abs(Over(_feet[1 - stays])) < Mathf.Abs(Over(_feet[stays]))) stays = 1 - stays;
                var first = _feet[stays];
                foreach (var f in _feet)
                {
                    f.step = -1f;
                    f.leave = false;
                    f.clear = f.clearSpeed = f.lift = f.liftSpeed = 0f;
                    f.off = f.offSpeed = f.tread = f.treadSpeed = Vector3.zero;
                    f.land = 0f;
                    f.toS = AlongOf(f.ball);
                    f.nailed = false;
                }
                Nail(first, new Vector3(first.ball.x, _flightAt.y + StepHeight(AlongOf(first.ball)) + first.ballHeight, first.ball.z), first.yaw);
                Lift(1 - stays, r);
            }

            _hipYaw = Mathf.Lerp(_hipYaw, 0f, 1f - Mathf.Exp(-dt / 0.12f));
            float weightOn = _feet[0].nailed == _feet[1].nailed ? 0f : _feet[0].nailed ? -0.025f : 0.025f;
            _hipMove = Vector3.Lerp(_hipMove, new Vector3(weightOn, 0f, 0f), 1f - Mathf.Exp(-dt / 0.10f));
            _hipRoll = Mathf.Lerp(_hipRoll, 0f, 1f - Mathf.Exp(-dt / 0.10f));

            for (int side = 0; side < 2; side++)
            {
                var f = _feet[side];
                var other = _feet[1 - side];
                float yaw = _legYaw + (side == 0 ? -4f : 10f);
                if (f.nailed)
                {
                    float past = r - AlongOf(f.nail) * _travel;
                    // going up on a slant the foot is left behind sideways too
                    bool far = past > 0f && new Vector2(f.nail.x - at.x, f.nail.z - at.z).sqrMagnitude > SlantReach * SlantReach;
                    if ((past > behind || far) && (other.nailed || other.swung > 0.4f)) Lift(side, r);
                    else
                    {
                        f.ball = new Vector3(f.nail.x, Mathf.Lerp(f.ball.y, f.nail.y, 1f - Mathf.Exp(-dt / 0.02f)), f.nail.z);
                        f.yaw = f.nailYaw;
                        // the ball of the foot comes down first going down; the heel comes up before the foot leaves
                        f.land *= Mathf.Exp(-dt / 0.035f);
                        float heel = 38f * Smooth01((past - behind + 0.3f) / 0.3f);
                        f.pitch = Mathf.Lerp(f.pitch, Mathf.Max(heel, f.land), 1f - Mathf.Exp(-dt / 0.03f));
                        f.knee += Mathf.DeltaAngle(f.knee, side == 0 ? -3f : 9f) * (1f - Mathf.Exp(-dt / 0.08f));
                        continue;
                    }
                }
                // swinging: by the way of the body, and never hanging in the air when he slows down
                float t = Mathf.Max((r - f.fromR) / Mathf.Max(0.05f, f.toR - f.fromR), f.swung + 1.5f * dt);
                // the ease of the swing is 1.5 times as fast as t at its middle
                if (!SwingFree) t = Mathf.Min(t, f.swung + dt * (SwingMost + along) / (1.5f * Mathf.Max(0.3f, Mathf.Abs(f.toS - f.fromS))));
                f.swung = t = Mathf.Min(1f, t);
                float e = t * t * (3f - 2f * t), arc = Mathf.Sin(Mathf.PI * t);
                float s = Mathf.Lerp(f.fromS, f.toS, e);
                Vector3 right = Quaternion.Euler(0f, _legYaw, 0f) * Vector3.right;
                float left = Mathf.Max(0f, f.toR - r) / Mathf.Max(1f, along);
                float across = AcrossOf(at) + Vector3.Dot(_speed, _flightSide) * left + Vector3.Dot(right, _flightSide) * (side == 0 ? -0.1f : 0.115f);
                // on a slant it lands to the side he goes to, so that he is over it half way through its time there
                float slant = Vector3.Dot(_speed, _flightSide) / Mathf.Max(1f, along);
                across += Mathf.Clamp(slant * 0.5f * (f.toS * _travel - f.toR + behind), -0.3f, 0.3f);
                across = Mathf.Lerp(f.fromAcross, across, e);
                float y = Mathf.Lerp(f.fromY, _flightAt.y + StepHeight(f.toS) + f.ballHeight, e) + arc * (_travel > 0f ? 0.06f : 0.04f);
                float floor = StepHeight(s);
                floor += (OverEdges(s) - floor) * Mathf.Min(1f, 3f * arc);
                y = Mathf.Max(y, _flightAt.y + floor + f.ballHeight);
                if (!SwingFree)
                {
                    // over the body, which goes up and down the ramp evenly; never into the tread under it
                    if (float.IsNaN(f.airY)) { f.airY = f.ball.y - at.y; f.airSpeed = 0f; }
                    // soft comes late: it starts for the next edge ahead of the foot, and may graze a nose by a few centimetres
                    float next = OverEdges(s + Mathf.Sign(f.toS - f.fromS) * SwingLook) * Mathf.Min(1f, 3f * arc);
                    Spring(ref f.airY, ref f.airSpeed, Mathf.Max(y, _flightAt.y + next + f.ballHeight) - at.y, SwingSoft, dt);
                    y = Mathf.Max(at.y + f.airY, _flightAt.y + StepHeight(s) + f.ballHeight - SwingGraze);
                }
                Vector3 p = _flightAt + _flightDir * s + _flightSide * across;
                f.ball = new Vector3(p.x, y, p.z);
                f.yaw = f.fromYaw + Mathf.DeltaAngle(f.fromYaw, yaw) * e;
                f.land = _travel > 0f ? 0f : 18f;
                f.pitch = Mathf.Lerp(f.fromPitch, f.land, e) + arc * (_travel > 0f ? 14f : 6f);
                f.knee += Mathf.DeltaAngle(f.knee, side == 0 ? -3f : 9f) * (1f - Mathf.Exp(-dt / 0.08f));
                if (t < 1f) continue;
                Nail(f, new Vector3(f.ball.x, SwingFree ? f.ball.y : _flightAt.y + StepHeight(f.toS) + f.ballHeight, f.ball.z), f.yaw);
                Plants++;
                if (other.nailed && AlongOf(other.nail) * _travel < f.toS * _travel) Lift(1 - side, r);
            }
        }

        // ------------------------------------------------------------------ on the spot

        /// <summary>
        /// The feet stand where they are. When the body has drifted or turned away from them, the one that is further off steps,
        /// then the other one. The weight of the body wanders with the captured person who stands and waits.
        /// </summary>
        private void StandStill(LR2LegData data, Vector3 at, float dt)
        {
            var idle = data.Idle(_group);
            if (_idleFrame < idle.start || _idleFrame >= idle.End - 2) { _idleFrame = idle.start + 1 + _seed % Mathf.Max(1, idle.count - 4); _idleWay = 1f; }
            _idleFrame += _idleWay * 0.8f * data.Rate * dt;
            if (_idleFrame > idle.End - 4) _idleWay = -1f; else if (_idleFrame < idle.start + 2) _idleWay = 1f;
            Row(data, _idleFrame);
            Hips(data, dt);

            Quaternion legs = Quaternion.Euler(0f, _legYaw, 0f);
            bool settling = _stillFor < 0.9f || Mathf.Abs(_legYawSpeed) > 20f;
            float loose = settling ? 0.075f : 0.13f, looseYaw = settling ? 16f : 30f;
            Foot worst = null;
            float most = 1f;
            bool flight = FlightAt(at) && AlongOf(at) > -0.25f && AlongOf(at) < _flightRun;
            for (int s = 0; s < 2; s++)
            {
                var f = _feet[s];
                Stance(s, out Vector3 spot, out float yaw, out float knee);
                Vector3 want = at + legs * spot;
                float ground = Ground(f, OnStair(f, want, at, dt), at, dt), wantYaw = _legYaw + yaw;
                want.y = ground + f.ballHeight;
                want += f.tread;
                if (flight)
                {
                    // the body stands higher than the steps under it: the feet go level with it or one up, where the legs reach
                    float r = AlongOf(at), facing = Vector3.Dot(legs * Vector3.forward, _flightDir);
                    float on = OnATread(Mathf.Clamp(AlongOf(want), r + 0.06f, r + 0.34f), facing);
                    if (on < r - 0.02f && on >= 0f && on < _flightRun) on += _flightRun / _flightSteps;
                    // a step under way keeps its tread: a turning man would have it jump by one in mid air
                    if (f.step >= 0f) { if (float.IsNaN(f.onS)) f.onS = on; else on = f.onS; }
                    Vector3 p = _flightAt + _flightDir * on + _flightSide * AcrossOf(want);
                    want = new Vector3(p.x, _flightAt.y + StepHeight(on) + f.ballHeight, p.z);
                }
                Fade(f, dt);
                f.clear = f.clearSpeed = f.lift = f.liftSpeed = 0f;
                f.leave = false;
                if (f == _planted)
                {
                    Planted(ground, dt);
                    f.pitch = Mathf.Lerp(f.pitch, 0f, 1f - Mathf.Exp(-dt / 0.06f));
                    f.knee += Mathf.DeltaAngle(f.knee, knee) * (1f - Mathf.Exp(-dt / 0.08f));
                    // standing now: it is a foot like the other one, only it is left in peace
                    if (_plantT >= 1f) { _planted = null; _stopping = false; f.settled = true; }
                }
                else if (f.step >= 0f)
                {
                    f.step = Mathf.Min(1f, f.step + dt / StepSeconds);
                    float t = f.step, e = t * t * (3f - 2f * t), arc = Mathf.Sin(Mathf.PI * t);
                    f.ball = Vector3.Lerp(f.stepFrom, want, e) + Vector3.up * (arc * f.stepLift);
                    if (flight) f.ball.y = Mathf.Max(f.ball.y, _flightAt.y + OverEdges(AlongOf(f.ball)) * Mathf.Min(1f, 3f * arc) + StepHeight(AlongOf(f.ball)) * (1f - Mathf.Min(1f, 3f * arc)) + f.ballHeight);
                    f.yaw = f.stepYaw + Mathf.DeltaAngle(f.stepYaw, wantYaw) * e;
                    f.pitch = Mathf.Lerp(f.stepPitch, 0f, e) + Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.4f)) * f.stepLift * 260f;
                    f.knee = f.stepKnee + Mathf.DeltaAngle(f.stepKnee, knee) * e;
                    if (t >= 1f) { f.step = -1f; Nail(f, want, f.yaw); }
                }
                else
                {
                    if (!f.nailed) Nail(f, f.ball, f.yaw);
                    f.ball = new Vector3(f.nail.x, Mathf.Lerp(f.ball.y, ground + f.ballHeight, 1f - Mathf.Exp(-dt / 0.04f)), f.nail.z);
                    f.yaw = f.nailYaw;
                    float ease = 1f - Mathf.Exp(-dt / 0.08f);
                    f.pitch = Mathf.Lerp(f.pitch, 0f, ease);
                    f.knee += Mathf.DeltaAngle(f.knee, knee) * ease;
                    Vector3 gap = want - f.nail; gap.y = 0f;
                    float bad = Mathf.Max(gap.magnitude / (f.settled ? Mathf.Max(loose, 0.24f) : loose), Mathf.Abs(Mathf.DeltaAngle(f.yaw, wantYaw)) / (f.settled ? Mathf.Max(looseYaw, 40f) : looseYaw));
                    if (bad > most) { most = bad; worst = f; }
                }
            }
            // one foot at a time carries him; the second may leave when the first is nearly down
            if (worst == null) return;
            foreach (var f in _feet) if (f.step >= 0f && f.step < 0.72f) return;
            BeginStep(worst);
        }

        private static void Nail(Foot f, Vector3 at, float yaw)
        {
            f.nailed = true;
            f.nail = at;
            f.nailYaw = yaw;
            f.off = f.offSpeed = Vector3.zero;
            f.offYaw = f.offYawSpeed = 0f;
        }

        private void BeginStep(Foot f)
        {
            Stance(f == _feet[0] ? 0 : 1, out Vector3 spot, out float yaw, out _);
            float far = Vector3.Distance(Flat(_lastAt + Quaternion.Euler(0f, _legYaw, 0f) * spot), Flat(f.ball));
            far += Mathf.Abs(Mathf.DeltaAngle(f.yaw, _legYaw + yaw)) * 0.002f;
            f.nailed = false;
            f.settled = false;
            f.step = 0f;
            f.onS = float.NaN;
            f.stepFrom = f.ball;
            f.stepYaw = f.yaw;
            f.stepPitch = f.pitch;
            f.stepKnee = f.knee;
            f.stepLift = Mathf.Clamp(0.02f + 0.16f * far, 0.02f, 0.10f);
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The stance of a man with a rifle at his right shoulder: left foot ahead, right foot back and turned out.</summary>
        private void Stance(int side, out Vector3 ball, out float yaw, out float knee)
        {
            bool left = side == 0;
            float low = _group == 1 ? 1.35f : 1f;
            ball = left ? new Vector3(-0.115f, 0f, 0.20f * low) : new Vector3(0.135f, 0f, -0.06f * low);
            yaw = left ? -4f : 30f;
            knee = left ? -4f : 24f;
        }

        // ------------------------------------------------------------------ hips

        private void HipsOf(LR2LegData data, out Vector3 move, out float turn, out float roll)
        {
            move = new Vector3(_row[D.HipX] * 0.7f, _row[D.HipY] * 0.7f, _row[D.HipZ] * 0.5f);
            turn = _row[D.HipYaw] * Mathf.Rad2Deg * 0.85f;
            roll = _row[D.HipRoll] * Mathf.Rad2Deg * 0.8f;
        }

        private void Hips(LR2LegData data, float dt)
        {
            HipsOf(data, out Vector3 move, out float turn, out float roll);
            Spring(ref _hipYawOff, ref _hipYawOffSpeed, 0f, FlowHalf, dt);
            Spring(ref _hipMoveOff.x, ref _hipMoveOffSpeed.x, 0f, FlowHalf, dt);
            Spring(ref _hipMoveOff.y, ref _hipMoveOffSpeed.y, 0f, FlowHalf, dt);
            Spring(ref _hipMoveOff.z, ref _hipMoveOffSpeed.z, 0f, FlowHalf, dt);
            if (_moving)
            {
                _hipYaw = turn + _hipYawOff;
                _hipMove = move + _hipMoveOff;
                _hipRoll = Mathf.Lerp(_hipRoll, roll, 1f - Mathf.Exp(-dt / 0.05f));
                return;
            }
            // standing: the weight is a little over the back leg, the hips are turned with the feet
            float e = 1f - Mathf.Exp(-dt / 0.12f);
            _hipYaw = Mathf.Lerp(_hipYaw, 14f, e);
            _hipMove = Vector3.Lerp(_hipMove, new Vector3(move.x * 0.6f, 0f, move.z * 0.6f), e);
            _hipRoll = Mathf.Lerp(_hipRoll, roll * 0.5f, e);
        }

        // ------------------------------------------------------------------ onto the skeleton

        private void Draw(Vector3 at, float dt)
        {
            _hips.GetPositionAndRotation(out Vector3 hipsAt, out Quaternion hipsTurn);
            _heldCount = 0;
            Hold(_hips); Hold(_spine);
            Vector3 behind = _hipsLate + Vector3.down * _edge.x;
            bool late = behind != Vector3.zero;
            // the eye has its own way over an edge (BodycamRig), and for a bot it is where the bullets come from
            Transform eye = _edge.x > 0f && _soldier.ViewCamera != null ? _soldier.ViewCamera.transform : null;
            Vector3 eyeAt = eye != null ? eye.position : Vector3.zero;
            if (late)
            {
                // the whole body with them; the feet stay for the part of the legs that is still the clip's
                foreach (var f in _feet) f.foot.GetPositionAndRotation(out f.clipAnkle, out f.clipFoot);
                hipsAt += behind;
                _hips.position = hipsAt;
                HipsLate = _hipsLate;
                if (eye != null) eye.position = eyeAt + _hipsLate;
            }
            _spine.GetPositionAndRotation(out Vector3 spineAt, out Quaternion spineTurn);
            ClipHips = hipsAt;
            ClipHipsTurn = hipsTurn;
            int top = _flow ? _chainCount - 1 : 0;
            for (int i = 1; i <= top; i++) Hold(_chain[i]);
            for (int i = 0; i <= top; i++) _chain[i].GetPositionAndRotation(out _chainAt[i], out _chainTurn[i]);
            foreach (var f in _feet) { Hold(f.thigh); Hold(f.shin); Hold(f.foot); Hold(f.toes); }

            // the pelvis: turned with the legs, but never further from the chest than a waist goes
            float clipYaw = YawOf(hipsTurn * Quaternion.Inverse(_hipsRest));
            // moving, less of a twist than standing: there the feet wait until the waist is far round
            _turnLimit = Mathf.MoveTowards(_turnLimit, _flow && _moving ? MovingHipTurn : MaxHipTurn, 90f * dt);
            float yaw = _soldier.Yaw + Mathf.Clamp(Mathf.DeltaAngle(_soldier.Yaw, _legYaw) + _hipYaw, -_turnLimit, _turnLimit);
            Quaternion legs = Quaternion.Euler(0f, _legYaw, 0f);
            Quaternion newTurn = Quaternion.AngleAxis(Mathf.DeltaAngle(clipYaw, yaw), Vector3.up) * hipsTurn;
            newTurn = Quaternion.AngleAxis(_hipRoll, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward) * newTurn;
            newTurn = Quaternion.Slerp(hipsTurn, newTurn, _weight);
            Vector3 shift = legs * Vector3.ClampMagnitude(_hipMove, _lean.sqrMagnitude > 1e-4f ? LeanReach : HipReach);
            if (_flow) shift += Vector3.ClampMagnitude(_lean * 0.5f, LeanCap * 0.5f);
            Spring(ref _stairLean.x, ref _stairLeanSpeed.x, StairLean().x, 0.14f, dt);
            Spring(ref _stairLean.z, ref _stairLeanSpeed.z, StairLean().z, 0.14f, dt);
            shift = (shift + _stairLean) * _weight;
            if (_flow) shift = Vector3.ClampMagnitude(shift, PelvisCap);
            _hips.SetPositionAndRotation(hipsAt + shift, newTurn);

            // where the ankles have to be, and how far the pelvis must come down for the legs to reach them
            float need = 0f;
            for (int s = 0; s < 2; s++)
            {
                var f = _feet[s];
                // on a flight a foot on its way does not pull the pelvis down until it is nearly there
                if (_gait && !f.nailed && f.swung < 0.75f) continue;
                FootTurn(f, out Quaternion foot, out _);
                Vector3 ankle = f.ball - foot * f.ankleToBall, hip = f.thigh.position;
                float reach = (f.thighLength + f.shinLength) * 0.968f;
                float flat = new Vector2(ankle.x - hip.x, ankle.z - hip.z).magnitude;
                need = Mathf.Max(need, hip.y - ankle.y - Mathf.Sqrt(Mathf.Max(0f, reach * reach - flat * flat)));
            }
            float down = Mathf.Clamp(need, 0f, _onStair || _planted != null ? DeepDrop : _flow && _speed.sqrMagnitude > 20f ? RunDrop : 0.075f);
            Spring(ref _drop, ref _dropSpeed, down, down > _drop ? (_gait ? 0.04f : 0.025f) : (_gait ? 0.14f : 0.09f), dt);
            Vector3 whole = shift + Vector3.down * (_drop * _weight);
            if (_flow)
            {
                // the whole way stays within a hand's breadth: the legs have to reach, so the way aside gives in first
                whole.y = Mathf.Max(whole.y, -PelvisCap);
                float aside = Mathf.Sqrt(Mathf.Max(0f, PelvisCap * PelvisCap - whole.y * whole.y));
                Vector3 flat = Vector3.ClampMagnitude(new Vector3(whole.x, 0f, whole.z), aside);
                whole = new Vector3(flat.x, whole.y, flat.z);
            }
            _hips.position = hipsAt + whole;

            foreach (var f in _feet)
            {
                if (late && _weight < 1f) RetargetProxy.Solve(f.thigh, f.shin, f.foot, f.clipAnkle, f.clipFoot, 1f);
                Leg(f, legs);
            }
            if (top == 0) _spine.SetPositionAndRotation(spineAt, spineTurn);       // from here up nothing has moved
            else Share(top, newTurn * Quaternion.Inverse(hipsTurn), whole);
            PelvisMoved = true;
        }

        /// <summary>
        /// The twist and the way of the pelvis are taken back over the joints of the spine, each a like part, and the upper chest is
        /// put back where it was: head, eye, arms and gun hang on it.
        /// </summary>
        private void Share(int top, Quaternion twist, Vector3 way)
        {
            for (int i = 0; i < top; i++)
            {
                float share = (top - i) / (float)(top + 1);
                Quaternion turn = Quaternion.Slerp(Quaternion.identity, twist, share);
                _chain[i].SetPositionAndRotation(_chainAt[i] + way * share, turn * _chainTurn[i]);
                if (i == 0) { SpineShift0 = way * share; SpineDelta0 = turn; }
                else { SpineShift1 = way * share; SpineDelta1 = turn; }
            }
            if (top == 1) { SpineShift1 = Vector3.zero; SpineDelta1 = Quaternion.identity; }
            _chain[top].SetPositionAndRotation(_chainAt[top], _chainTurn[top]);
            SpineShared = true;
        }

        private static void FootTurn(Foot f, out Quaternion foot, out Quaternion flat)
        {
            flat = Quaternion.Euler(0f, f.yaw, 0f);
            foot = flat * Quaternion.AngleAxis(Mathf.Clamp(f.pitch, -35f, 95f), Vector3.right);
        }

        private void Leg(Foot f, Quaternion legs)
        {
            FootTurn(f, out Quaternion foot, out Quaternion flat);
            Vector3 hip = f.thigh.position, ankle = f.ball - foot * f.ankleToBall;
            Vector3 line = ankle - hip;
            // the knee of a leg that runs out of length snaps straight in one frame: the last part comes softly
            float most = (f.thighLength + f.shinLength) * 0.998f, soft = most * 0.05f, length = line.magnitude;
            if (length > most - soft)
            {
                float shorter = most - soft * Mathf.Exp(-(length - most + soft) / soft);
                line *= shorter / length;
                length = shorter;
            }
            float least = Mathf.Abs(f.thighLength - f.shinLength) + 0.12f;
            if (length < least) { line = (length > 1e-4f ? line / length : Vector3.down) * least; length = least; }
            Vector3 along = line / length;
            Vector3 pole = Vector3.ProjectOnPlane(legs * Quaternion.Euler(0f, f.knee, 0f) * Vector3.forward, along).normalized;
            float cos = (f.thighLength * f.thighLength + length * length - f.shinLength * f.shinLength) / (2f * f.thighLength * length);
            cos = Mathf.Clamp(cos, -1f, 1f);
            Vector3 knee = hip + (along * cos + pole * Mathf.Sqrt(1f - cos * cos)) * f.thighLength;
            Vector3 end = hip + line;

            Quaternion thigh = Quaternion.LookRotation(knee - hip, pole) * f.thighAim;
            Quaternion shin = Quaternion.LookRotation(end - knee, pole) * f.shinAim;
            // the toes stay on the ground while the heel comes up
            float roll = f.pitch > 0f ? f.pitch * 0.85f : 0f;
            Quaternion toes = foot * Quaternion.AngleAxis(-Mathf.Min(roll, 50f), Vector3.right) * f.toesRest;
            Quaternion footTurn = foot * f.footRest;
            if (_weight >= 1f)
            {
                f.thigh.rotation = thigh; f.shin.rotation = shin; f.foot.rotation = footTurn; f.toes.rotation = toes;
                return;
            }
            Quaternion a = f.thigh.rotation, b = f.shin.rotation, c = f.foot.rotation, d = f.toes.rotation;
            f.thigh.rotation = Quaternion.Slerp(a, thigh, _weight);
            f.shin.rotation = Quaternion.Slerp(b, shin, _weight);
            f.foot.rotation = Quaternion.Slerp(c, footTurn, _weight);
            f.toes.rotation = Quaternion.Slerp(d, toes, _weight);
        }

        /// <summary>Height of the ground under a foot: stairs, rubble and slopes, as far as a leg can follow.</summary>
        private float Ground(Foot f, Vector3 under, Vector3 at, float dt)
        {
            float root = at.y, g = root;
            float soft = 0.035f;
            // up and down a stair the next step under a long stride is higher or lower by what he climbs on the way there
            float ahead = _run > 0.5f ? Vector3.Dot(under - at, _speed.normalized) * Mathf.Clamp(_rise / _run, -0.8f, 0.8f) : 0f;
            float up = Mathf.Max(0f, ahead), down = Mathf.Max(0f, -ahead);
            // only the step on the line he climbs, not the top of a crate behind the kerb
            float most = Mathf.Max(0.42f, ahead + 0.34f), least = Mathf.Min(-0.32f, ahead - 0.32f) - _edge.x;
            if (Physics.Raycast(new Vector3(under.x, root + 0.55f + up, under.z), Vector3.down, out var hit, 1.0f + up + down + _edge.x, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore)
                && hit.normal.y > 0.6f && hit.point.y > root + least && hit.point.y < root + most) g = hit.point.y;
            // a stair is drawn without colliders (soldiers walk on a ramp over it): its treads are known to LR2Stairs
            if (_stairs && LR2Stairs.TryTread(new Vector3(under.x, root, under.z), out float tread, out _, out _, out _, out _) && Mathf.Abs(tread - root) < 0.45f)
            {
                g = tread;
                soft = StairSoft;
            }
            if (!f.haveGround) { f.haveGround = true; f.ground = g; f.groundSpeed = 0f; }
            Spring(ref f.ground, ref f.groundSpeed, g, soft, dt);
            return f.ground;
        }

        /// <summary>
        /// Where the ground under a foot is asked for. On a stair a swinging foot is drawn toward the middle of the tread it goes to
        /// (softly, and before it is set down), and a foot that stands asks where it stands. A foot in the air asks where it is, which
        /// is not where the motion wants it while a change of motion fades.
        /// </summary>
        private Vector3 OnStair(Foot f, Vector3 want, Vector3 at, float dt)
        {
            if (!_stairs) return want;
            if (f.nailed) return f.nail;
            Vector3 toward = Vector3.zero;
            if (_onStair && LR2Stairs.TryTread(new Vector3(want.x, at.y, want.z), out float top, out float off, out Vector3 dir, out _, out _) &&
                Mathf.Abs(top - at.y) < 0.45f)
                toward = dir * off;
            Spring(ref f.tread.x, ref f.treadSpeed.x, toward.x, 0.03f, dt);
            Spring(ref f.tread.z, ref f.treadSpeed.z, toward.z, 0.03f, dt);
            return _onStair ? want + f.tread + new Vector3(f.off.x, 0f, f.off.z) : want + f.tread;
        }

        /// <summary>Going up the pelvis stays a little back under the chest, which reads as a lean; going down it goes ahead.</summary>
        private Vector3 StairLean()
        {
            if (!_onStair || !_moving || Mathf.Abs(_rise) < 0.2f || _speed.sqrMagnitude < 0.1f) return Vector3.zero;
            return _speed.normalized * (_rise > 0f ? -0.04f : 0.02f);
        }

        private static float TreadUnder(Vector3 p, float root, float ground) =>
            LR2Stairs.TryTread(new Vector3(p.x, root, p.z), out float top, out _, out _, out _, out _) && Mathf.Abs(top - root) < 0.45f ? top : ground;

        private void Hold(Transform t)
        {
            t.GetLocalPositionAndRotation(out Vector3 p, out Quaternion r);
            _held[_heldCount++] = new Joint { t = t, p = p, r = r };
        }

        /// <summary>Gives pelvis, spine and legs back the pose of the clip, before Kinemation reads the skeleton (LR2BodyRest).</summary>
        public void PutBack()
        {
            if (_heldCount == 0) return;
            if (_soldier != null && !_soldier.IsDead)                              // a dead body belongs to the ragdoll
                for (int i = 0; i < _heldCount; i++)
                    if (_held[i].t != null) _held[i].t.SetLocalPositionAndRotation(_held[i].p, _held[i].r);
            _heldCount = 0;
        }

        // ------------------------------------------------------------------ small mathematics

        private void Row(LR2LegData data, float frame)
        {
            int i = Mathf.Clamp((int)frame, 0, data.Count - 2);
            float t = Mathf.Clamp01(frame - i);
            int a = i * D.Columns, b = a + D.Columns;
            for (int c = 0; c < D.Columns; c++)
            {
                float x = data.Frames[a + c], y = data.Frames[b + c];
                if (c == D.HipYaw || c == D.FootAt + D.FootYaw || c == D.FootAt + D.Knee || c == D.FootAt + D.FootSize + D.FootYaw || c == D.FootAt + D.FootSize + D.Knee)
                    y = x + Mathf.DeltaAngle(x * Mathf.Rad2Deg, y * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                _row[c] = x + (y - x) * t;
            }
        }

        private static float YawOf(Quaternion q)
        {
            Vector3 f = q * Vector3.forward;
            return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        }

        /// <summary>A critically damped spring, exact at every frame rate: half of the way is done after <paramref name="half"/> seconds.</summary>
        private static void Spring(ref float x, ref float v, float goal, float half, float dt)
        {
            float y = 1.3862944f / half, a = x - goal, b = v + a * y, e = Mathf.Exp(-y * dt);
            x = e * (a + b * dt) + goal;
            v = e * (v - b * y * dt);
        }
    }
}
