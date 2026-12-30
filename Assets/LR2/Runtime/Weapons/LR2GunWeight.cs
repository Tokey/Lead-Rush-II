using LR2.Characters;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// B354: what the weight of the gun does at the hip when the body under it changes its way. It stays behind when the soldier
    /// starts, swings past when he stops or turns round, sinks when he lands, is caught after a sprint and when it comes up into
    /// the hands, and lies in the hands a little differently in every reload. All of it fades with the sight coming up, and
    /// the part that turns the gun is taken out of the line of the next round again (<see cref="LR2Firearm.WithoutWeight"/>), so no
    /// round goes anywhere else because of it. Nothing here waits: aiming, firing and sprinting take the time they took.
    /// </summary>
    public sealed class LR2GunWeight
    {
        private const float ShiftHz = 3f, ShiftDamping = 0.55f, StartHz = 3.5f, StopHz = 4f, LandHz = 3f, ClickHz = 8f;
        private const float AccelerationSeconds = 0.06f;   // the way the speed is read: a change of speed counts for about this long

        /// <summary>
        /// The sprint clip carries the gun 25 cm under the eye, where its owner never sees it. In his own view it is carried across the
        /// chest at this place (metres from the eye: right, up, ahead), muzzle a little higher than in the clip; the swing of the arms
        /// stays that of the clip, smaller, or the elbow would come up in front of the eye.
        /// </summary>
        public static readonly Vector3 CarryPlace = new Vector3(
            LR2RunFlags.Number("-lr2CarryX", 0.01f), LR2RunFlags.Number("-lr2CarryY", -0.19f), LR2RunFlags.Number("-lr2CarryZ", 0.31f));
        /// <summary>While the gun is carried the joint of the left arm stays at least this far under the eye and no further ahead of it.</summary>
        public static readonly Vector3 ShoulderLimit = new Vector3(0f, LR2RunFlags.Number("-lr2ShoulderY", -0.24f), LR2RunFlags.Number("-lr2ShoulderZ", -0.02f));
        /// <summary>Degrees the collar bone may turn for it.</summary>
        public const float ShoulderTurn = 45f;
        /// <summary>The middle of the swing in the clip, measured.</summary>
        public static readonly Vector3 ClipPlace = new Vector3(-0.105f, -0.23f, 0.098f);
        public static readonly float CarrySwing = LR2RunFlags.Number("-lr2CarrySwing", 0.45f);
        private static readonly Vector3 CarryTurn = new Vector3(LR2RunFlags.Number("-lr2CarryUp", 16f), 0f, LR2RunFlags.Number("-lr2CarryRoll", 0f));
        private float _carry, _carryV, _own = -1f;
        /// <summary>0..1: how far the gun is carried in the sprint's place.</summary>
        public float Carry { get; private set; }

        private LR2Spring3 _shift, _land, _landTurn, _sprint, _sprintTurn, _click, _raise;
        private LR2Spring _roll;
        // B422: under stress (LR2Stress.Enabled, -lr2NoStress is the old way): parts of a reload hit, a stop jars the gun, a swap slams in
        private LR2Spring3 _part, _partTurn, _stop, _stopTurn, _raiseStop;
        private float _fast;
        /// <summary>0..1: LR2Stress.Level of the owner.</summary>
        public float Stress;
        /// <summary>0..1: LR2Stress.Duck of the owner, a round just past his head.</summary>
        public float Duck;
        private bool _ducked;
        private LR2Spring3 _flinch, _flinchTurn;
        // -lr2NoFightAct: a stop jars it half as much and a near round does not move it
        private static bool? s_act;
        private static bool Acts => s_act ??= LR2Stress.Enabled && !LR2RunFlags.HasFlag("-lr2NoFightAct");
        private static bool? s_emptyCue;
        private static bool EmptyCueEnabled => s_emptyCue ??= !LR2RunFlags.HasFlag("-lr2NoEmptyCue");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQolStatics()
        {
            s_emptyCue = null;
        }
        private const float PartHz = 7f, PartDamping = 0.38f;
        private Vector3 _slowSpeed;
        private bool _fresh = true, _wasSprinting;
        private float _t, _raiseIn = -1f, _hold;
        private int _seed, _event;

        // ---- the sprint carry has the swing of running arms (-lr2NoCarrySwing). The beat comes from the walk of the view (BodycamRig).
        private static float s_steps, s_dip, s_run;
        private static int s_strideFrame = -10;
        private static bool? s_swing;
        private static bool Swinging => s_swing ??= !LR2RunFlags.HasFlag("-lr2NoCarrySwing") && !LR2RunFlags.HasFlag("-lr2NoGait");

        /// <summary>From the view of the player: steps walked (whole at a footfall), the sink of the last footfall in metres, how much it is a run.</summary>
        public static void Stride(float steps, float dip, float run)
        {
            s_steps = steps; s_dip = dip; s_run = run; s_strideFrame = Time.frameCount;
        }

        private LR2Spring _sag, _trail;
        private float _yawWas;

        /// <summary>Metres in the view: to the right, up, ahead.</summary>
        public Vector3 Move { get; private set; }
        /// <summary>Degrees: x muzzle up, y to the right, z roll (the same way round as the kick).</summary>
        public Vector3 Turn { get; private set; }

        public LR2GunWeight(int seed) => _seed = seed;

        /// <summary>No event is the same size twice.</summary>
        private float Vary(float share = 0.15f) => 1f + share * LR2Noise.Value(_seed + 40, ++_event * 0.77f);
        private float Side() => LR2Noise.Value(_seed + 41, ++_event * 0.77f);

        public void Jump()
        {
            float k = Vary();
            _land.Push(new Vector3(0f, -0.010f * k, 0f), LandHz, 0.5f);
            _landTurn.Push(new Vector3(-1.2f * k, 0f, 0.5f * Side()), LandHz, 0.5f);
        }

        /// <param name="speed">Metres a second downward at the touch; 0 when it is not known.</param>
        public void Land(float speed)
        {
            speed = Mathf.Abs(speed) < 0.1f ? 4f : Mathf.Abs(speed);
            if (speed < 2f) return;
            float k = Vary();
            _land.Push(new Vector3(0.002f * Side(), -Mathf.Clamp(0.0035f * speed, 0.007f, 0.030f) * k, 0f), LandHz, 0.5f);
            _landTurn.Push(new Vector3(-Mathf.Clamp(0.45f * speed, 1f, 4f) * k, 0.5f * Side(), 1.4f * Side()), LandHz, 0.5f);
        }

        /// <summary>B422: a part of a reload strikes home: 0 = the magazine is torn out, 1 = slapped in, 2 = the bolt runs forward.</summary>
        public void Click(int part)
        {
            if (!LR2Stress.Enabled) return;
            // the hands' own click (LR2HandNoise) shakes the gun on the same beat: this one is the rest, most of it from stress
            float k = (0.3f + 0.6f * Stress) * Vary();
            Vector3 move, turn;
            if (part == 0) { move = new Vector3(0f, -0.006f, 0f); turn = new Vector3(0f, 0f, 2f); }
            else if (part == 1) { move = new Vector3(0f, 0.010f, -0.004f); turn = new Vector3(1.8f, 0f, 0.6f * Side()); }
            else { move = new Vector3(0f, 0f, -0.012f); turn = new Vector3(0f, 0.4f * Side(), -3f); }
            _part.Push(move * k, PartHz, PartDamping);
            _partTurn.Push(turn * k, PartHz, PartDamping);
        }

        /// <summary>The gun has just been taken into the hands.</summary>
        public void Raise()
        {
            Clear();
            _raiseIn = 0.20f;
        }

        /// <summary>The hammer falls on nothing: a small dead click.</summary>
        public void DryFire()
        {
            float k = Vary();
            _click.Push(new Vector3(0.4f * k, 0f, 0.6f * k), ClickHz, 0.4f);
        }

        /// <param name="ads">0 = at the hip, 1 = in the sight.</param>
        /// <param name="wanted">The trigger is held or the sight is on its way up: what the sprint left in the hands goes at once.</param>
        /// <param name="reload">0..1 while the magazine is changed, below 0 otherwise.</param>
        /// <param name="share">0..1: how much of the sprint is in the body (SoldierController.SprintShare), below 0: found here.</param>
        public void Step(float dt, float ads, Vector3 velocity, float yaw, bool grounded, bool sprinting, bool wanted, float reload, bool ownView, float share = -1f)
        {
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, 0.05f);
            _t += dt;
            float up = velocity.y; velocity.y = 0f;
            if (_fresh || (velocity - _slowSpeed).sqrMagnitude > 400f) { _slowSpeed = velocity; _fresh = false; _wasSprinting = sprinting; }
            Vector3 acceleration = (velocity - _slowSpeed) / AccelerationSeconds;
            _slowSpeed += (velocity - _slowSpeed) * (1f - Mathf.Exp(-dt / AccelerationSeconds));
            Vector3 a = Quaternion.Euler(0f, -yaw, 0f) * acceleration;

            Vector3 stay = new Vector3(Mathf.Clamp(-0.0012f * a.x, -0.015f, 0.015f), grounded ? 0f : Mathf.Clamp(-0.0012f * up, -0.004f, 0.006f), Mathf.Clamp(-0.0008f * a.z, -0.010f, 0.010f));
            float stress = LR2Stress.Enabled ? Stress : 0f;
            _shift.Step(stay * (1f + 0.5f * stress), ShiftHz, ShiftDamping, dt);
            // B422: out of a run into a stand the gun goes on for a moment: muzzle down and forward
            float pace = velocity.magnitude;
            _fast = pace > 3f ? 0.3f : _fast - dt;
            if (LR2Stress.Enabled && pace < 1f && _fast > 0f && grounded)
            {
                float k = Vary();
                float jar = Acts ? 1.4f + 0.8f * stress : 1f;       // seen: a man who stops dead with a rifle fights its weight
                _stop.Push(new Vector3(0f, -0.002f, 0.008f) * (k * jar), StopHz, 0.5f);
                _stopTurn.Push(new Vector3(-1.5f, 0.4f * Side(), 0.6f * Side()) * (k * jar), StopHz, 0.5f);
                _fast = 0f;
            }
            _stop.Step(Vector3.zero, StopHz, 0.5f, dt); _stopTurn.Step(Vector3.zero, StopHz, 0.5f, dt);
            // a near round: the hands jerk the gun down and in, once for a burst
            if (Acts && !_ducked && Duck > 0.25f)
            {
                _ducked = true;
                float k = Vary(0.25f) * (0.6f + 0.6f * Duck);
                _flinch.Push(new Vector3(0.004f * Side(), -0.013f, -0.012f) * k, 4.5f, 0.55f);
                _flinchTurn.Push(new Vector3(-2.6f, 0.9f * Side(), 1.8f * Side()) * k, 4.5f, 0.55f);
            }
            else if (Duck < 0.1f) _ducked = false;
            _flinch.Step(Vector3.zero, 4.5f, 0.55f, dt); _flinchTurn.Step(Vector3.zero, 4.5f, 0.55f, dt);
            _part.Step(Vector3.zero, PartHz, PartDamping, dt); _partTurn.Step(Vector3.zero, PartHz, PartDamping, dt);
            _roll.Step(Mathf.Clamp(0.12f * a.x, -2.5f, 2.5f), ShiftHz, ShiftDamping, dt);

            if (sprinting != _wasSprinting)
            {
                float k = Mathf.Clamp(Mathf.Max(velocity.magnitude, _slowSpeed.magnitude) / 6.1f, 0.4f, 1.1f) * Vary();
                if (sprinting)
                {
                    _sprint.Push(new Vector3(0f, -0.004f, -0.015f) * k, StartHz, ShiftDamping);
                    _sprintTurn.Push(new Vector3(-2f, 0.6f * Side(), 3f) * k, StartHz, ShiftDamping);
                }
                else if (!wanted)
                {
                    _sprint.Push(new Vector3(0f, 0.002f, 0.012f) * k, StopHz, 0.5f);
                    _sprintTurn.Push(new Vector3(2f, 1f + 0.5f * Side(), -1.2f) * k, StopHz, 0.5f);
                }
                _wasSprinting = sprinting;
            }
            float hz = sprinting ? StartHz : StopHz;
            _sprint.Step(Vector3.zero, hz, ShiftDamping, dt); _sprintTurn.Step(Vector3.zero, hz, ShiftDamping, dt);
            if (wanted)
            {
                float left = Mathf.Exp(-dt / 0.03f);
                _sprint.x *= left; _sprint.v *= left; _sprintTurn.x *= left; _sprintTurn.v *= left;
            }

            // up with the arms, and gone sooner than the shortest wait between a sprint and a round
            if (share >= 0f)
            {
                // 12-22: on the one curve of the sprint, like the arms, the spine and the look, so the gun goes one way and not three after each other
                _own = _own < 0f ? ownView ? 1f : 0f : Mathf.MoveTowards(_own, ownView ? 1f : 0f, dt / 0.2f);
                _carry = share * Mathf.SmoothStep(0f, 1f, _own);
                _carryV = 0f;
            }
            else _carry = Mathf.SmoothDamp(_carry, sprinting && ownView ? 1f : 0f, ref _carryV, sprinting ? 0.12f : wanted ? 0.045f : 0.09f, Mathf.Infinity, dt);

            if (_raiseIn > 0f && (_raiseIn -= dt) <= 0f)
            {
                _raise.Push(new Vector3(-1.5f, 0.4f * Side(), 0.9f * Side()) * Vary() * (1f + 0.8f * stress), 4f, 0.5f);
                if (LR2Stress.Enabled) _raiseStop.Push(new Vector3(0f, 0.0042f, -0.0042f) * Vary(), 5f, 0.45f);
            }
            _raise.Step(Vector3.zero, 4f, 0.5f, dt);
            _raiseStop.Step(Vector3.zero, 5f, 0.45f, dt);
            _land.Step(Vector3.zero, LandHz, 0.5f, dt); _landTurn.Step(Vector3.zero, LandHz, 0.5f, dt);
            _click.Step(Vector3.zero, ClickHz, 0.4f, dt);

            // the hands never do a reload the same way twice; the last tenth is as the clip has it
            _hold = Mathf.MoveTowards(_hold, reload >= 0f && reload < 0.86f ? 1f : 0f, dt / 0.15f);
            float hold = Mathf.SmoothStep(0f, 1f, _hold);
            Vector3 lie = hold * new Vector3(1.5f * N(1), 1.0f * N(2), 2f * N(3));

            float w = 1f - Mathf.Clamp01(ads);
            Carry = _carry < 0.001f ? 0f : w * _carry;
            Move = w * (_shift.x + _land.x + _sprint.x + _part.x + _stop.x + _flinch.x + _raiseStop.x + new Vector3(0f, 0.006f * hold * N(4), 0f));
            if (EmptyCueEnabled)
            {
                float clickW = Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(ads));
                Turn = w * (_landTurn.x + _sprintTurn.x + _raise.x + _partTurn.x + _stopTurn.x + _flinchTurn.x + lie + _carry * CarryTurn + new Vector3(0f, 0f, _roll.x)) + clickW * _click.x;
            }
            else
            {
                Turn = w * (_landTurn.x + _sprintTurn.x + _raise.x + _click.x + _partTurn.x + _stopTurn.x + _flinchTurn.x + lie + _carry * CarryTurn + new Vector3(0f, 0f, _roll.x));
            }

            float yawRate = Mathf.Clamp(Mathf.DeltaAngle(_yawWas, yaw) / Mathf.Max(dt, 0.002f), -600f, 600f);
            _yawWas = yaw;
            if (!Swinging || !ownView || Time.frameCount - s_strideFrame > 2) return;
            // the gun sinks a little after the body has come down, and trails a turn
            _sag.Step(s_dip, 3f, 0.4f, dt);
            _trail.Step(Mathf.Clamp(-yawRate * 0.035f, -9f, 9f), 2.6f, 0.6f, dt);
            float c = Carry * s_run;
            if (c <= 0f) return;
            float pump = 1f + 0.2f * stress;      // B422: the arms pump harder
            float swing = Mathf.Sin(s_steps * Mathf.PI) * pump, b = Mathf.Cos(s_steps * Mathf.PI) * pump, two = Mathf.Cos(s_steps * 2f * Mathf.PI);
            float uneven = 1f + 0.25f * LR2Noise.Value(_seed + 42, s_steps * 0.6f);
            Move += c * new Vector3(0.026f * swing * uneven + 0.0012f * _trail.x, 0.010f * two + 1.3f * _sag.x, 0.020f * b * uneven);
            // muzzle up and across the chest (a roll, because the gun lies sideways), not level like a shelf
            Turn += c * new Vector3(_sag.x * 260f - 1.2f * two, 4.5f * swing * uneven + _trail.x, -14f + 4f * b * uneven - 0.3f * _trail.x);
        }

        private float N(int channel) => LR2Noise.Value(_seed + channel, _t * 0.8f);

        public void Clear()
        {
            _shift = _land = _landTurn = _sprint = _sprintTurn = _click = _raise = default;
            _roll = default;
            _fresh = true; _wasSprinting = false; _raiseIn = -1f; _hold = 0f; _carry = _carryV = Carry = 0f; _own = -1f;
            _sag = _trail = default;
            _part = _partTurn = _stop = _stopTurn = _raiseStop = _flinch = _flinchTurn = default;
            _ducked = false;
            _fast = 0f;
            Move = default; Turn = default;
        }
    }
}
