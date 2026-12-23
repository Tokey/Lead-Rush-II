using LR2.Core;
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
    /// The gun does not notice any of it. The base of the spine is put back exactly where Kinemation left it, so chest, head, eye,
    /// arms, gun and the line of the shot are the same as without this. Only pelvis and legs move. Like the body springs it takes
    /// its pose out of the skeleton again before Kinemation reads it (<see cref="PutBack"/>).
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

        private sealed class Foot
        {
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

        private readonly Joint[] _held = new Joint[10];
        private int _heldCount;

        /// <summary>0 = the legs of the clip, 1 = these legs.</summary>
        public float Weight => _weight;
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
            (_movement.State != SoldierMoveState.InAir || _movement.StepsDown) && _movement.State != SoldierMoveState.Sliding && _movement.State != SoldierMoveState.Mantling;

        private void LateUpdate()
        {
            PelvisMoved = false;
            if (!_ready) return;
            if (_soldier.IsDead) { _heldCount = 0; _weight = 0f; _fresh = true; return; }
            var data = LR2LegData.Get();
            if (data == null) return;
            if (_bot != null && _bot.IsDistantOffscreenThrottled) { _weight = 0f; _fresh = true; return; }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            bool wants = Wants;
            if (_movement.Stance == SoldierStance.Prone) { _lying = true; _risingFor = 0f; }
            else if (_lying)
            {
                // getting up: the clip rolls him onto his knees first; legs that already stand would turn over under a lying body
                _risingFor += dt;
                if (_head == null || (_head.position - _hips.position).normalized.y > 0.8f || _risingFor > 1.2f) _lying = false;
                else wants = false;
            }
            _weight = Mathf.MoveTowards(_weight, wants ? 1f : 0f, dt / (wants ? 0.14f : 0.09f));
            if (_weight <= 0f) { _fresh = true; return; }

            Vector3 at = transform.position;
            if ((at - _lastAt).sqrMagnitude > 1f) _fresh = true;                   // a new life or a big correction
            Vector3 gone = _fresh || dt < 1e-4f ? Vector3.zero : (at - _lastAt) / dt;
            _lastAt = at;
            if (_fresh) Begin(at);
            float soon = 1f - Mathf.Exp(-dt / 0.12f);
            _rise += (gone.y - _rise) * soon;
            _run += (new Vector2(gone.x, gone.z).magnitude - _run) * soon;

            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            Steer(data, dt);
            if (_moving) Walk(data, at, dt);
            else StandStill(data, at, dt);
            Draw(at, dt);
            s_ticks += System.Diagnostics.Stopwatch.GetTimestamp() - began;
            s_frames++;
        }

        private void Begin(Vector3 at)
        {
            _fresh = false;
            _legYaw = _soldier.Yaw;
            _legYawSpeed = 0f;
            _speed = Vector3.ProjectOnPlane(_movement.Velocity, Vector3.up);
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
            }
        }

        // ------------------------------------------------------------------ where the legs look

        private void Steer(LR2LegData data, float dt)
        {
            Vector3 v = Vector3.ProjectOnPlane(_movement.Velocity, Vector3.up);
            _speed += (v - _speed) * (1f - Mathf.Exp(-dt / 0.035f));
            float pace = _speed.magnitude, look = _soldier.Yaw;
            int group = _movement.Stance == SoldierStance.Crouching || _soldier.IsCrouching ? 1 : 0;
            if (group != _group) { _group = group; _sinceSearch = 1f; }

            bool was = _moving;
            _moving = pace > (_moving ? 0.28f : 0.45f);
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
                if (_mode == 0 && size > 74f || _mode == 2 && size < 106f || (_mode == 1 || _mode == -1) && (size < 62f || size > 118f) || !was)
                    _mode = size < 68f ? 0 : size > 112f ? 2 : way > 0f ? 1 : -1;
                if (_mode == 1 && way < 0f || _mode == -1 && way > 0f) _mode = -_mode;
                float turn = _mode == 0 ? way : _mode == 2 ? Mathf.DeltaAngle(180f, way) : way - 90f * _mode;
                target = look + Mathf.Clamp(turn, -48f, 48f);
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
                if (!f.nailed) BeginStep(f);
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
            float beat = Beat(ratio);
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
                Goal(s, ahead, turned, out Vector3 ball, out float yaw, out float pitch, out float knee, out bool stands);
                Vector3 want = at + legs * ball;
                float ground = Ground(f, want, at, dt);
                want.y = ground + f.ballHeight + Mathf.Max(0f, ball.y);
                float wantYaw = _legYaw + yaw;

                Fade(f, dt);
                if (f.step >= 0f)
                {
                    // he starts in the middle of a step on the spot: the rest of it flows into the walk
                    f.step = -1f;
                    Leave(f, want, wantYaw, pitch, knee);
                }
                if (f.nailed)
                {
                    Vector3 gap = want - f.nail; gap.y = 0f;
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
                    Spring(ref f.clear, ref f.clearSpeed, stands ? 0f : Clearance * Mathf.Clamp01((fast - 0.6f) / 1.8f), 0.022f, dt);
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
                    if (stands && !f.catching && f.ball.y < ground + f.ballHeight + 0.035f)
                    {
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
                _stride = Mathf.Clamp(ratio / Beat(ratio), 0.55f, 1.6f);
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
            for (int s = 0; s < 2; s++)
            {
                var f = _feet[s];
                Stance(s, out Vector3 spot, out float yaw, out float knee);
                Vector3 want = at + legs * spot;
                float ground = Ground(f, want, at, dt), wantYaw = _legYaw + yaw;
                want.y = ground + f.ballHeight;
                Fade(f, dt);
                f.clear = f.clearSpeed = f.lift = f.liftSpeed = 0f;
                if (f.step >= 0f)
                {
                    f.step = Mathf.Min(1f, f.step + dt / StepSeconds);
                    float t = f.step, e = t * t * (3f - 2f * t), arc = Mathf.Sin(Mathf.PI * t);
                    f.ball = Vector3.Lerp(f.stepFrom, want, e) + Vector3.up * (arc * f.stepLift);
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
                    float bad = Mathf.Max(gap.magnitude / loose, Mathf.Abs(Mathf.DeltaAngle(f.yaw, wantYaw)) / looseYaw);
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
            f.step = 0f;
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
            _spine.GetPositionAndRotation(out Vector3 spineAt, out Quaternion spineTurn);
            ClipHips = hipsAt;
            ClipHipsTurn = hipsTurn;
            _heldCount = 0;
            Hold(_hips); Hold(_spine);
            foreach (var f in _feet) { Hold(f.thigh); Hold(f.shin); Hold(f.foot); Hold(f.toes); }

            // the pelvis: turned with the legs, but never further from the chest than a waist goes
            float clipYaw = YawOf(hipsTurn * Quaternion.Inverse(_hipsRest));
            float yaw = _soldier.Yaw + Mathf.Clamp(Mathf.DeltaAngle(_soldier.Yaw, _legYaw) + _hipYaw, -MaxHipTurn, MaxHipTurn);
            Quaternion legs = Quaternion.Euler(0f, _legYaw, 0f);
            Quaternion newTurn = Quaternion.AngleAxis(Mathf.DeltaAngle(clipYaw, yaw), Vector3.up) * hipsTurn;
            newTurn = Quaternion.AngleAxis(_hipRoll, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward) * newTurn;
            newTurn = Quaternion.Slerp(hipsTurn, newTurn, _weight);
            Vector3 shift = legs * Vector3.ClampMagnitude(_hipMove, HipReach) * _weight;
            _hips.SetPositionAndRotation(hipsAt + shift, newTurn);

            // where the ankles have to be, and how far the pelvis must come down for the legs to reach them
            float need = 0f;
            for (int s = 0; s < 2; s++)
            {
                var f = _feet[s];
                FootTurn(f, out Quaternion foot, out _);
                Vector3 ankle = f.ball - foot * f.ankleToBall, hip = f.thigh.position;
                float reach = (f.thighLength + f.shinLength) * 0.968f;
                float flat = new Vector2(ankle.x - hip.x, ankle.z - hip.z).magnitude;
                need = Mathf.Max(need, hip.y - ankle.y - Mathf.Sqrt(Mathf.Max(0f, reach * reach - flat * flat)));
            }
            float down = Mathf.Clamp(need, 0f, 0.075f);
            Spring(ref _drop, ref _dropSpeed, down, down > _drop ? 0.025f : 0.09f, dt);
            if (_drop > 1e-4f) _hips.position += Vector3.down * (_drop * _weight);

            foreach (var f in _feet) Leg(f, legs);
            _spine.SetPositionAndRotation(spineAt, spineTurn);                      // from here up nothing has moved
            PelvisMoved = true;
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
            // up and down a stair the next step under a long stride is higher or lower by what he climbs on the way there
            float ahead = _run > 0.5f ? Vector3.Dot(under - at, _speed.normalized) * Mathf.Clamp(_rise / _run, -0.8f, 0.8f) : 0f;
            float up = Mathf.Max(0f, ahead), down = Mathf.Max(0f, -ahead);
            // only the step on the line he climbs, not the top of a crate behind the kerb
            float most = Mathf.Max(0.42f, ahead + 0.34f), least = Mathf.Min(-0.32f, ahead - 0.32f);
            if (Physics.Raycast(new Vector3(under.x, root + 0.55f + up, under.z), Vector3.down, out var hit, 1.0f + up + down, LR2Layers.GroundMask, QueryTriggerInteraction.Ignore)
                && hit.normal.y > 0.6f && hit.point.y > root + least && hit.point.y < root + most) g = hit.point.y;
            if (!f.haveGround) { f.haveGround = true; f.ground = g; f.groundSpeed = 0f; }
            Spring(ref f.ground, ref f.groundSpeed, g, 0.035f, dt);
            return f.ground;
        }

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
