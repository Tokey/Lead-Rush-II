using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// Bodycam-style camera motion layered on top of the Kinemation camera: a chest-mounted camera that bounces with
    /// every stride, rolls into strafes and turns, tilts with acceleration, breathes, shakes when hit and dips on
    /// landings. Runs after Kinemation's camera update (which resets the camera every frame), so it never accumulates.
    /// It only moves the rendered view, and it fades out while aiming down sights: Kinemation puts the camera on the
    /// sight in ADS, and any bodycam offset there would move the picture off the line the bullets fly along.
    /// </summary>
    [DefaultExecutionOrder(120)]
    public class BodycamRig : MonoBehaviour
    {
        [Header("Global")]
        [Tooltip("Overall strength (0 = disabled, uses crisp Kinemation FPSCameraController directly). Also scaled by the BODYCAM MOTION setting. Fades out completely while aiming down sights.")]
        [SerializeField, Range(0f, 2f)] private float intensity = 1f;

        // Past this aim blend the sight must sit exactly on the camera axis, so the bodycam adds nothing.
        private const float FullAdsBlend = 0.985f;
        private const float MinStrength = 0.0005f;

        [Header("Stride bob")]
        [SerializeField] private float strideLength = 1.55f;
        [SerializeField] private float bobVertical = 0.06f;
        [SerializeField] private float bobLateral = 0.035f;
        [SerializeField] private float bobRoll = 2.1f;
        [SerializeField] private float bobPitch = 1.35f;
        [SerializeField] private float bobYaw = 0.8f;
        [SerializeField] private float walkBobScale = 0.34f;
        [SerializeField] private float sprintMultiplier = 1.7f;
        [Tooltip("Small downward kick on every footfall (the camera is strapped to a body, not floating).")]
        [SerializeField] private float footfallKick = 0.9f;

        [Header("Body inertia (kept short so aiming stays responsive)")]
        [SerializeField] private float turnLag = 0.3f;
        [SerializeField] private float maxLag = 1.8f;
        [SerializeField] private float swayStiffness = 140f;
        [SerializeField] private float swayDamping = 17f;
        [SerializeField] private float turnRoll = 2.2f;
        [SerializeField] private float strafeRoll = 3.4f;
        [SerializeField] private float accelPitch = 2.2f;

        [Header("Handheld")]
        [SerializeField] private float handheldAmplitude = 0.4f;
        [SerializeField] private float handheldFrequency = 0.6f;
        [SerializeField] private float breathingAmplitude = 0.55f;
        [SerializeField] private float breathingRate = 0.26f;

        [Header("Impacts")]
        [SerializeField] private float landingKick = 0.09f;
        [Tooltip("The same for the player. 0.09 dropped the camera about 10 cm on the landing of a plain jump, which also threw the " +
                 "gun up in the view by that much. Bots keep landingKick: this rig moves their camera, and that is their bullet origin.")]
        [SerializeField] private float playerLandingKick = 0.013f;
        [SerializeField] private float damageShake = 3.2f;

        // B354 follow-on: the slide, the stairs and the kerbs (all under LR2MoveRules, so scripted runs keep the camera of before)
        private const float SlideRoll = 3f;          // degrees toward the leading leg (the left one of the slide clip; above 0 leans left)
        private const float SlideRollIn = 0.035f, SlideRollOut = 0.055f;    // LR2Glide: 95 % in 0.17 and 0.26 s
        private const float StairBob = 1.6f, StairKickImpulse = 13.8f;      // the impulse gives the spring of the kick a peak of 0.4 deg
        private const float KerbRise = 0.06f, KerbMax = 0.42f, KerbTau = 0.07f;
        // the capsule rounds over an edge in several frames, the later ones under KerbRise: they belong to the same kerb
        private const float KerbGoesOn = 0.15f, KerbLeast = 0.004f;
        private float _sinceKerb = 1f;
        private LR2Glide _slideRoll, _kerb;
        private float _stairs, _stairKick, _stairKickVel;
        private Vector3 _feetWere;
        private bool _wasGrounded;

        private SoldierController _soldier;
        private Health _health;
        private float _phase;
        private float _lastYaw, _lastPitch;
        private Vector2 _sway, _swayVel;
        private float _roll, _turnRoll, _accelTilt;
        private Vector3 _lastVel;
        private float _impact, _impactVel;
        private float _kick, _kickVel;
        private float _shake;
        private float _seed;
        private int _lastStep;
        private bool _ready;
        // B354: the beat of the camera follows the feet, and its size grows and fades instead of jumping
        private float _bobSize, _bobSizeVel, _beatError;
        private bool _stepped;

        // ---- the drawn gait (-lr2NoGait). All of it is put on the picture only while it is rendered (CameraShake) and taken off again:
        // the camera that the shot, the bots and the killcam read stays exactly as above.
        private static bool? s_gait;
        private static bool Gait => s_gait ??= LR2Anim.CameraBeat && !LR2RunFlags.HasFlag("-lr2NoGait");
        /// <summary>Metres in the world and degrees (pitch, yaw, roll) to add to the camera while it is drawn.</summary>
        public Vector3 DrawnMove { get; private set; }
        public Vector3 DrawnTurn { get; private set; }
        /// <summary>Checks (-lr2ViewLog): steps walked, footfalls heard, breath from running.</summary>
        public float Steps => _u;
        public int Strikes { get; private set; }
        public float Exertion => _exertion;

        private readonly System.Random _dice = new System.Random(7331);
        private float _u, _uErr, _stride = 1.3f, _sinceStep = 9f, _weight01, _weightV, _run, _runV, _exertion, _breathAt;
        private float _side = 1f, _sizeNow = 1f, _sizeNext = 1f;
        private bool _strike;
        private Vector3 _eyeSlow, _eyeOff;     // the eye the body carries, from the feet, in the facing frame: as it is now and on average
        private LR2Spring _dip;                 // the sharp part of a footfall, metres
        private LR2Spring3 _lag, _hit;          // _lag: head left behind by a change of speed (x right, y forward); _hit: x right, y forward, z roll

        // B422, on the picture only and none of it in the sight (LR2Stress.Enabled; -lr2NoStress is the old way): a round that passes
        // close pulls the head down, a magazine slapped home and the bolt knock it, the knife is thrown with the body, a throw
        // turns it, a landing under stress goes deeper
        private const float StabContact = 0.154f, StabBack = 19f;
        private LR2Spring _knock, _landDip, _throwTurn;
        private float _missSide = 1f, _stabClock = 10f, _stabWas = -1f;
        private int _grenades;
        private System.Action<NearMissEvent> _onNearMiss;

        /// <summary>B422: a part of the reload strikes home (0 magazine out, 1 in, 2 bolt).</summary>
        public void Knock(int part)
        {
            if (LR2Stress.Enabled && part > 0) _knock.Push(0.35f, 7f, 0.45f);
        }

        /// <summary>A blow of the hand on the gun in a written reload, in degrees: small.</summary>
        public void KnockBy(float degrees)
        {
            if (LR2Stress.Enabled) _knock.Push(Mathf.Clamp(degrees, 0f, 0.6f), 7f, 0.45f);
        }

        private void OnNearMiss(NearMissEvent e)
        {
            if (e.listener == null || _soldier == null || e.listener != _soldier.Combatant) return;
            _missSide = _soldier.transform.InverseTransformPoint(e.closestPoint).x >= 0f ? 1f : -1f;
        }

        private void StepBlows(float dt)
        {
            float since = _soldier.ActiveItem is LR2.Weapons.LR2Melee knife ? knife.SinceStab : -1f;
            if (since >= 0f && (_stabWas < 0f || since < _stabWas)) _stabClock = since;
            else _stabClock += dt;         // on its own clock: the quick knife is put away before the head is back
            _stabWas = since;
            int left = _soldier.GrenadesLeft;
            if (left < _grenades) _throwTurn.Push(-1.5f, 3.5f, 0.6f);
            _grenades = left;
            _knock.Step(0f, 7f, 0.45f, dt);
            _landDip.Step(0f, 3f, 0.6f, dt);
            _throwTurn.Step(0f, 3.5f, 0.6f, dt);
        }

        /// <summary>0..1: how far the head has gone with the stab: all the way at the contact, back by 0.4 s.</summary>
        private float Lunge()
        {
            if (_stabClock < StabContact) { float u = _stabClock / StabContact; return u * u * (3f - 2f * u); }
            float t = (_stabClock - StabContact) * StabBack;
            return t < 12f ? (1f + t) * Mathf.Exp(-t) : 0f;
        }

        private float Dice(float spread) => 1f + spread * ((float)_dice.NextDouble() * 2f - 1f);

        /// <summary>A head carried by two legs. <paramref name="local"/>: speed in the body's own frame.</summary>
        private void StepGait(float dt, float speed, bool sprinting, Vector3 local, Vector3 localAcc, out Vector3 move, out Vector3 turn)
        {
            _sinceStep += dt;
            // 28: a crawl is slower than the walking threshold and left the head all but still
            bool crawls = _soldier.Movement.Stance == SoldierStance.Prone && LR2Tweaks.On("ProneSway");
            bool walking = speed > (crawls ? 0.2f : 0.55f);
            _weight01 = Mathf.SmoothDamp(_weight01, walking ? Mathf.Max(crawls ? 0.45f : 0f, Mathf.Clamp01(speed / 3.2f)) : 0f, ref _weightV, walking ? 0.16f : 0.2f, Mathf.Infinity, dt);
            _run = Mathf.SmoothDamp(_run, sprinting && walking ? 1f : 0f, ref _runV, 0.18f, Mathf.Infinity, dt);

            // the beat is that of the drawn feet and their sound: the stride is learned from them, and each one pulls the phase in
            bool struck = _strike && walking;
            _strike = false;
            if (struck)
            {
                if (_sinceStep > 0.18f && _sinceStep < 0.8f) _stride = Mathf.Lerp(_stride, Mathf.Clamp(speed * _sinceStep, 0.8f, 2.2f), 0.5f);
                _sinceStep = 0f;
                _uErr = Mathf.Round(_u) - _u;
                _side = -_side;
                _sizeNow = _sizeNext;
                _sizeNext = Dice(Mathf.Lerp(0.1f, 0.2f, _run)) * (_side > 0f ? 1.07f : 0.93f);      // no two steps alike, and one leg is the stronger
                Strikes++;
            }
            if (walking) _u += speed / _stride * dt;
            float fix = _uErr * (1f - Mathf.Exp(-dt / 0.07f));
            _uErr -= fix;
            _u += fix;
            float f = _u - Mathf.Floor(_u);                             // 0 at a footfall, 0.5 over the standing leg
            float side = (Mathf.FloorToInt(_u) & 1) == 0 ? 1f : -1f;

            float back = Mathf.Clamp01(-local.z / 2f), across = Mathf.Clamp01((Mathf.Abs(local.x) - Mathf.Abs(local.z) * 0.5f) / 2f);
            float soft = (1f - 0.45f * back) * (1f - 0.25f * across);       // toe first backwards, shorter steps sideways
            float a = _weight01 * Mathf.Lerp(_sizeNow, _sizeNext, f);

            if (struck) _dip.Push(-Mathf.Lerp(0.007f, 0.015f, _run) * a * soft, 4.5f, 0.45f);
            _dip.Step(0f, 4.5f, 0.45f, dt);

            float bounce = -Mathf.Cos(f * 2f * Mathf.PI) * Mathf.Lerp(0.009f, 0.019f, _run) * a * soft;
            float weight = side * Mathf.Sin(f * Mathf.PI) * a;           // over the standing leg, at half the rate of the steps
            float sway = weight * Mathf.Lerp(0.011f, 0.018f, _run) * (1f + 0.5f * across - 0.2f * back);
            move = new Vector3(sway, bounce + _dip.x, 0f);
            turn = new Vector3(
                -_dip.x * Mathf.Lerp(40f, 60f, _run),                                   // nose down with the footfall
                -weight * Mathf.Lerp(0.15f, 0.55f, _run),
                -weight * Mathf.Lerp(0.40f, 1.0f, _run) * (1f + 0.4f * across));

            // the head comes after the body when it starts, and goes on when it stops
            _lag.Step(new Vector3(Mathf.Clamp(-localAcc.x * 0.0012f, -0.018f, 0.018f), Mathf.Clamp(-localAcc.z * 0.0012f, -0.02f, 0.02f), 0f), 2.4f, 0.55f, dt);
            move.x += _lag.x.x;
            move.y -= Mathf.Abs(_lag.x.y) * 0.4f;
            turn.x += -_lag.x.y * 30f;

            // the skeleton the eye sits on swings it 7 to 13 cm up and down and more to the side: a head steadies part of that
            if ((_eyeOff - _eyeSlow).sqrMagnitude > 0.06f) _eyeSlow = _eyeOff;      // first frame, a teleport
            _eyeSlow = Vector3.Lerp(_eyeSlow, _eyeOff, 1f - Mathf.Exp(-dt / 0.25f));
            Vector3 swung = Vector3.ClampMagnitude(_eyeOff - _eyeSlow, 0.09f) * (Mathf.Lerp(0.35f, 0.5f, _run) * _weight01);
            move.x -= swung.x;
            move.y -= swung.y;

            // out of breath after a sprint, and slowly back
            _exertion = Mathf.MoveTowards(_exertion, _run > 0.5f ? 1f : 0f, dt / (_run > 0.5f ? 5f : 9f));
            _breathAt = Mathf.Repeat(_breathAt + dt * Mathf.Lerp(breathingRate, 0.62f, _exertion) * 2f * Mathf.PI, 2f * Mathf.PI);
            move.y += Mathf.Sin(BreathPhase + 0.6f) * Mathf.Lerp(0.0015f, Blown != null ? 0.010f : 0.007f, BreathDepth);
        }

        // B422: one breath for the view, the hands and the body the others see
        private LR2Stress Blown => LR2Stress.Enabled && _soldier.Stress != null ? _soldier.Stress : null;
        private float BreathPhase => Blown != null ? Blown.Breath : _breathAt;
        private float BreathDepth => Blown != null ? Blown.Winded : _exertion;

        private float BreathNow(float hurt) => Mathf.Sin(BreathPhase) * Mathf.Lerp(0.42f, 0.75f, BreathDepth) * hurt;

        private void Start()
        {
            _soldier = GetComponentInParent<SoldierController>();
            _health = _soldier != null ? _soldier.Health : null;
            if (_soldier == null) { enabled = false; return; }
            _soldier.Movement.Landed += OnLanded;
            _soldier.Movement.Footstep += OnFootstep;
            _soldier.Movement.MantleStarted += OnMantleStarted;
            _soldier.Movement.Mantled += OnMantled;
            if (_health != null) _health.Damaged += OnDamaged;
            _seed = Random.value * 50f;
            _lastYaw = _soldier.Yaw;
            _lastPitch = _soldier.Pitch;
            _grenades = _soldier.GrenadesLeft;
            if (LR2Stress.Enabled) GameEvents.NearMiss += _onNearMiss ??= OnNearMiss;
            _ready = true;
        }

        private void OnDestroy()
        {
            if (_soldier != null && _soldier.Movement != null)
            {
                _soldier.Movement.Landed -= OnLanded;
                _soldier.Movement.Footstep -= OnFootstep;
                _soldier.Movement.MantleStarted -= OnMantleStarted;
                _soldier.Movement.Mantled -= OnMantled;
            }
            if (_health != null) _health.Damaged -= OnDamaged;
            if (_onNearMiss != null) GameEvents.NearMiss -= _onNearMiss;
        }

        private void OnLanded(float speed)
        {
            _impactVel -= Mathf.Clamp(speed, 0f, 14f) * (_soldier != null && (_soldier.IsLocalPlayer || _soldier.Body != null) ? playerLandingKick : landingKick) * 6f;
            if (LR2Stress.Enabled && _soldier != null && _soldier.Stress != null && Mathf.Abs(speed) > 2f)
                _landDip.Push(-0.006f * _soldier.Stress.Level, 3f, 0.6f);
        }

        /// <summary>The view of a player (his own, or a soldier seen through the killcam).</summary>
        private bool OnTheBeat => LR2Anim.CameraBeat && (_soldier.IsLocalPlayer || _soldier.Body != null);

        /// <summary>
        /// B354: the camera came down every 1.55 m while the feet came down every 1.12 to 1.48 m, so the picture, the sound and
        /// the legs each had a beat of their own. The lowest point of the bob is at PI/2 + n*PI; the distance to the nearest one
        /// is worked off after every footfall.
        /// </summary>
        private void OnFootstep(float speed)
        {
            if (!OnTheBeat) return;
            _strike = true;
            float past = Mathf.Repeat(_phase - Mathf.PI * 0.5f, Mathf.PI);
            _beatError = past < Mathf.PI * 0.5f ? -past : Mathf.PI - past;
            _stepped = true;
        }

        // 25: in the drawn picture only, the head sinks as the arms take the weight and settles when the boots are on top
        private void OnMantleStarted() { if (LR2Stress.Enabled && LR2Tweaks.On("MantleSettle")) _landDip.Push(-0.018f, 1.8f, 0.7f); }
        private void OnMantled() { if (LR2Stress.Enabled && LR2Tweaks.On("MantleSettle")) _landDip.Push(-0.026f, 3f, 0.55f); }

        private void OnDamaged(DamageInfo info)
        {
            // 27: the camera shake setting also covers the knock of a hit
            float shaken = LR2Tweaks.On("HitShakeSetting") ? LR2Settings.CameraShake : 1f;
            if (LR2Tweaks.Logging && _soldier.IsLocalPlayer) LR2Tweaks.Log("HitShakeSetting", "shake setting " + shaken.ToString("F2"));
            if (Gait && OnTheBeat && info.direction.sqrMagnitude > 0.01f)
            {
                // knocked the way the round travels: a short shove and a roll, which leave the centre of the picture on the aim
                Vector3 way = _soldier.transform.InverseTransformDirection(info.direction.normalized);
                float s = Mathf.Clamp(info.amount / 35f, 0.4f, 1f);
                float lean = Mathf.Abs(way.x) > 0.15f ? Mathf.Sign(way.x) : _side;
                _hit.Push(new Vector3(way.x * 0.016f, way.z * 0.012f, -lean * 1.5f) * s * shaken, 4f, 0.5f);
            }
            if (_soldier.Body != null) return;      // B275: a hit moves the body (LR2BodyMotion), and the body moves the eye
            _shake = Mathf.Min(1.6f, _shake + info.amount / 26f * shaken);
        }

        public void ResetState()
        {
            _u = _uErr = _weight01 = _weightV = _run = _runV = _exertion = 0f;
            _sinceStep = 9f;
            _strike = false;
            _dip = default;
            _lag = _hit = default;
            _knock = _landDip = _throwTurn = default;
            _stabClock = 10f; _stabWas = -1f;
            _grenades = _soldier != null ? _soldier.GrenadesLeft : 0;
            DrawnMove = DrawnTurn = Vector3.zero;
            _sway = _swayVel = Vector2.zero;
            _roll = _turnRoll = _accelTilt = 0f;
            _lastVel = Vector3.zero;
            _impact = _impactVel = _kick = _kickVel = _shake = 0f;
            _bobSize = _bobSizeVel = _beatError = 0f;
            _stepped = false;
            _slideRoll = default;
            _stairs = _stairKick = _stairKickVel = 0f;
            _kerb = default;
            _sinceKerb = 1f;
            _wasGrounded = false;
            if (_soldier != null)
            {
                _lastYaw = _soldier.Yaw;
                _lastPitch = _soldier.Pitch;
            }
        }

        /// <summary>12-22: nothing of this is seen through a sight. Left as it was, the first frame after aiming took everything the soldier had
        /// turned since the sight came up for one flick, and the springs went on from where they had stopped.</summary>
        private void RestInTheSight()
        {
            _lastYaw = _soldier.Yaw;
            _lastPitch = _soldier.Pitch;
            _lastVel = _soldier.Movement.Velocity;
            _sway = _swayVel = Vector2.zero;
            _kick = _kickVel = _impact = _impactVel = _turnRoll = _accelTilt = _bobSize = _bobSizeVel = _beatError = 0f;
            _slideRoll = default;
            _stairKick = _stairKickVel = 0f;
            _weight01 = _weightV = _run = _runV = 0f;
            _strike = false;
            _dip = default;
            _lag = default;
            // 12-28: hits taken in the sight waited in this spring and rolled the view when the sight came down
            _hit = default;
            _knock = _landDip = _throwTurn = default;
            _stabClock = 10f;
            _grenades = _soldier.GrenadesLeft;
        }

        /// <summary>A kerb or a crate under the feet lifts the soldier in one frame: the eye stays down and follows. What a slope
        /// explains is not a kerb.</summary>
        private void StepKerb(float dt)
        {
            Vector3 feet = _soldier.transform.position, moved = feet - _feetWere;
            // a climb is not a kerb: the capsule is off then, and still says it stands
            bool grounded = _soldier.Movement.IsGrounded && _soldier.Movement.State != SoldierMoveState.Mantling;
            _feetWere = feet;
            bool was = _wasGrounded;
            _wasGrounded = grounded;
            // from rest: an exponential let the eye go at full speed, 5 cm in the first frame after a high kerb
            _kerb.Step(0f, KerbTau, dt, 0.001f);
            if (moved.sqrMagnitude > 1f) { _kerb = default; return; }           // a teleport
            _sinceKerb += dt;
            bool goesOn = _sinceKerb < KerbGoesOn;
            if (!was || !grounded || moved.y <= (goesOn ? KerbLeast : KerbRise) || !OnTheBeat || !LR2MoveRules.StairHold) return;
            if (LR2.World.LR2Stairs.On(feet, out _)) return;
            float slope = 0f;
            if (Physics.Raycast(feet + Vector3.up * 0.3f, Vector3.down, out var hit, 0.7f, LR2Layers.GroundMask | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore)
                && hit.normal.y > 0.3f)
                slope = Mathf.Max(0f, -(hit.normal.x * moved.x + hit.normal.z * moved.z) / hit.normal.y);
            float kerb = moved.y - slope;
            if (kerb > KerbRise) _sinceKerb = 0f;
            else if (!goesOn || kerb <= KerbLeast) return;
            _kerb.x = Mathf.Min(KerbMax, _kerb.x + kerb);
        }

        private void LateUpdate()
        {
            if (!_ready || _soldier.IsDead) return;
            float rawDt = Time.deltaTime;
            if (rawDt <= 0f) return;
            DrawnMove = DrawnTurn = Vector3.zero;
            // Clamp + sub-step stiff springs so low-FPS 8-bot Spectate frames / hitches never blow up ViewCamera pitch/roll or produce NaN.
            float dt = Mathf.Min(rawDt, 0.05f);
            // B233, player only: fade with the eased ADS value (the sight's own curve). The linear AimBlend through a
            // SmoothStep left 78 % of the camera offsets alive when the sight was already half in, so the sight swam while it
            // arrived. Bots keep the old fade: this rig moves their camera too, and that position is their bullet origin.
            float adsT;
            float k;
            if (_soldier.IsLocalPlayer || _soldier.Body != null)   // B274: the killcam of a bot must look like the player's view
            {
                adsT = Mathf.Clamp01(_soldier.AimEased);
                k = intensity * LR2Settings.BodycamMotion * (1f - adsT); // reaches 0 with the sight; MinStrength cuts the tail
            }
            else
            {
                adsT = Mathf.SmoothStep(0f, 1f, _soldier.AimBlend);
                k = intensity * LR2Settings.BodycamMotion * (1f - adsT);
                if (_soldier.AimBlend >= FullAdsBlend) k = 0f;
            }
            if (Gait) _eyeOff = Quaternion.Inverse(Quaternion.Euler(0f, _soldier.Yaw, 0f)) * (transform.position - _soldier.transform.position);
            // at the hip only: an eye lowered without the gun would break the sight picture and move the shot while he aims
            StepKerb(dt);
            if (_kerb.x > 1e-4f) transform.position += Vector3.down * (_kerb.x * (1f - adsT));
            if (k <= MinStrength)
            {
                if (LR2Anim.StateFlow) RestInTheSight();
                return;
            }

            var move = _soldier.Movement;
            bool stands = move.IsGrounded || move.StepsDown;       // 12-22: a step down does not interrupt the stride
            bool beat = OnTheBeat;
            // a slide is not a walk: the bob dies away
            bool slides = beat && LR2MoveRules.SmoothSlide && move.State == SoldierMoveState.Sliding;
            float speed = stands && !slides && move.State != SoldierMoveState.Rolling ? move.Speed : 0f;
            bool sprinting = move.BodySprint;
            bool onStairs = beat && stands && LR2MoveRules.StairHold && LR2.World.LR2Stairs.On(_soldier.transform.position, out _);
            _stairs = Mathf.MoveTowards(_stairs, onStairs ? 1f : 0f, dt / 0.15f);

            // ---- stride bob: B50 cuts walk bob to ~1/3 for BF6/CoD tactility while keeping sprint energetic & ADS steady
            _phase += speed / Mathf.Max(0.5f, strideLength) * Mathf.PI * dt;
            float speed01 = Mathf.Clamp01(speed / 4f) * (sprinting ? sprintMultiplier : walkBobScale);
            if (beat)
            {
                // the size went from 0.30 to 1.49 in the one frame a sprint began, and to nothing in the frame of a jump: 4 to 6 cm
                float ease = !stands ? 0.08f : slides || speed01 > _bobSize ? 0.12f : 0.18f;
                if (_soldier.Movement.HeavyLanding || move.State == SoldierMoveState.Rolling) speed01 = 0f;        // no beat of steps in a heavy landing or a roll
                _bobSize = Mathf.SmoothDamp(_bobSize, speed01, ref _bobSizeVel, ease, Mathf.Infinity, dt);
                speed01 = _bobSize;
                float fix = _beatError * (1f - Mathf.Exp(-dt / 0.10f));
                _beatError -= fix;
                _phase += fix;
            }
            float s = Mathf.Sin(_phase);
            float c = Mathf.Cos(_phase * 2f);
            float down = (1f - c) * 0.5f;                         // 0 at mid-stride, 1 at each footfall
            float stairBob = Mathf.Lerp(1f, StairBob, _stairs);
            Vector3 bobPos = new Vector3(s * bobLateral, -down * bobVertical * stairBob, 0f) * speed01;
            float bobR = s * bobRoll * speed01;
            float bobP = down * bobPitch * speed01;
            float bobY = s * bobYaw * speed01;

            int step = Mathf.FloorToInt(_phase / Mathf.PI);       // footfall
            if ((beat ? _stepped : step != _lastStep) && speed > 1f) _kickVel -= footfallKick * (sprinting ? 1.5f : 0.35f) * 10f;
            if (_stepped && onStairs && speed > 1f) _stairKickVel += StairKickImpulse;    // nose down
            _lastStep = step;
            _stepped = false;

            // ---- short rotational inertia (springs back fast)
            float yawVel = Mathf.DeltaAngle(_lastYaw, _soldier.Yaw) / Mathf.Max(dt, 0.002f);
            float pitchVel = (_soldier.Pitch - _lastPitch) / Mathf.Max(dt, 0.002f);
            _lastYaw = _soldier.Yaw;
            _lastPitch = _soldier.Pitch;
            Vector2 lagTarget = new Vector2(
                Mathf.Clamp(-yawVel / 100f * turnLag, -maxLag, maxLag),
                Mathf.Clamp(-pitchVel / 100f * turnLag, -maxLag, maxLag));

            // Sub-step all 3 stiff damped springs at <= 6 ms so they stay unconditionally stable even during frame hitches.
            int subSteps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.006f), 1, 10);
            float h = dt / subSteps;
            for (int i = 0; i < subSteps; i++)
            {
                _stairKickVel += (-_stairKick * 260f - _stairKickVel * 22f) * h;
                _stairKick += _stairKickVel * h;

                float kickAccel = -_kick * 260f - _kickVel * 22f;
                _kickVel += kickAccel * h;
                _kick += _kickVel * h;

                Vector2 accel = (lagTarget - _sway) * swayStiffness - _swayVel * swayDamping;
                _swayVel += accel * h;
                _sway += _swayVel * h;

                float impAccel = -_impact * 180f - _impactVel * 16f;
                _impactVel += impAccel * h;
                _impact += _impactVel * h;
            }
            if (!float.IsFinite(_kick) || !float.IsFinite(_kickVel)) { _kick = _kickVel = 0f; }
            if (!float.IsFinite(_stairKick) || !float.IsFinite(_stairKickVel)) { _stairKick = _stairKickVel = 0f; }
            if (!float.IsFinite(_impact) || !float.IsFinite(_impactVel)) { _impact = _impactVel = 0f; }
            if (!float.IsFinite(_sway.x) || !float.IsFinite(_sway.y) || !float.IsFinite(_swayVel.x) || !float.IsFinite(_swayVel.y))
            {
                _sway = _swayVel = Vector2.zero;
            }
            _kick = Mathf.Clamp(_kick, -6f, 6f);
            _impact = Mathf.Clamp(_impact, -0.12f, 0.12f);
            _sway.x = Mathf.Clamp(_sway.x, -maxLag * 2f, maxLag * 2f);
            _sway.y = Mathf.Clamp(_sway.y, -maxLag * 2f, maxLag * 2f);
            _turnRoll = Mathf.Lerp(_turnRoll, Mathf.Clamp(-yawVel / 180f, -1f, 1f) * turnRoll, LR2Math.Damp(8f, dt));

            // ---- strafe roll + acceleration tilt (camera strapped to the chest leans with the body)
            Vector3 vel = move.Velocity;
            Vector3 localVel = _soldier.transform.InverseTransformDirection(vel);
            _roll = Mathf.Lerp(_roll, -localVel.x / 4f * strafeRoll, LR2Math.Damp(7f, dt));
            Vector3 localAcc = _soldier.transform.InverseTransformDirection((vel - _lastVel) / Mathf.Max(dt, 0.002f));
            Vector3 gaitMove = Vector3.zero, gaitTurn = Vector3.zero;
            if (Gait && beat)
            {
                StepGait(dt, speed, sprinting, localVel, localAcc, out gaitMove, out gaitTurn);
                _hit.Step(Vector3.zero, 4f, 0.5f, dt);
                if (_soldier.IsViewedFirstPerson) LR2.Weapons.LR2GunWeight.Stride(_u, _dip.x, _run);
            }
            _lastVel = vel;
            _accelTilt = Mathf.Lerp(_accelTilt, Mathf.Clamp(localAcc.z / 20f, -1f, 1f) * accelPitch, LR2Math.Damp(6f, dt));

            // ---- breathing + handheld micro shake (stronger when hurt / out of breath)
            float hurt = _health != null ? 1f + (1f - _health.Normalized) * 1.5f : 1f;
            float t = Time.time;
            float breath = Mathf.Sin(t * breathingRate * Mathf.PI * 2f) * breathingAmplitude * hurt * (sprinting ? 1.6f : 1f);
            float hx = (Mathf.PerlinNoise(t * handheldFrequency, _seed) - 0.5f) * 2f * handheldAmplitude;
            float hy = (Mathf.PerlinNoise(_seed, t * handheldFrequency * 1.21f) - 0.5f) * 2f * handheldAmplitude;

            // ---- damage shake
            _shake = Mathf.MoveTowards(_shake, 0f, dt * 2.2f);
            float shx = (Mathf.PerlinNoise(t * 22f, _seed + 3f) - 0.5f) * damageShake * _shake;
            float shy = (Mathf.PerlinNoise(_seed + 7f, t * 24f) - 0.5f) * damageShake * _shake;

            _slideRoll.Step(slides ? SlideRoll : 0f, slides ? SlideRollIn : SlideRollOut, dt, 0.002f);

            var cam = transform;
            Vector3 posOffset = (bobPos + new Vector3(0f, _impact + _kick * 0.01f, 0f)) * k;
            posOffset.z = Mathf.Max(0f, posOffset.z);
            posOffset.y = Mathf.Clamp(posOffset.y, -0.06f * stairBob, 0.06f * stairBob);
            Vector3 euler = new Vector3(
                Mathf.Clamp((bobP + _sway.y + breath + hy + shy + _kick + _stairKick + _accelTilt) * k, -10f, 10f),
                Mathf.Clamp((bobY + _sway.x + hx + shx) * k, -10f, 10f),
                Mathf.Clamp((bobR + _roll + _turnRoll + _sway.x * 0.35f + _slideRoll.x) * k, -12f, 12f));
            Vector3 execEye = Vector3.zero;
            if (LR2Execution.GetAttackerCameraOffset(_soldier, out Vector3 exMove, out Vector3 exTurn))
            {
                // where he faces, not in the camera's parent (a head bone, turned its own way), and kept out of posOffset:
                // the drawn walk below takes posOffset back out of the picture
                execEye = Quaternion.Euler(0f, _soldier.Yaw, 0f) * exMove;
                if (cam.parent != null) execEye = cam.parent.InverseTransformVector(execEye);
                euler.x = Mathf.Clamp(euler.x + exTurn.x, -30f, 62f);
                euler.y = Mathf.Clamp(euler.y + exTurn.y, -42f, 42f);
                euler.z = Mathf.Clamp(euler.z + exTurn.z, -16f, 16f);
            }
            cam.localPosition += posOffset + execEye;
            cam.localRotation *= Quaternion.Euler(euler);

            if (!Gait || !beat) return;
            // what is drawn: the new walk in place of the bob and the footfall kick above (those stay in the camera that play reads)
            Vector3 without = new Vector3(0f, Mathf.Clamp(_impact * k, -0.06f * stairBob, 0.06f * stairBob), 0f);
            Vector3 old = posOffset - without;
            if (cam.parent != null) old = cam.parent.TransformVector(old);
            Quaternion facing = Quaternion.Euler(0f, _soldier.Yaw, 0f);
            float stairs = Mathf.Lerp(1f, 1.3f, _stairs);
            Vector3 shove = new Vector3(_hit.x.x, 0f, _hit.x.y);
            DrawnMove = facing * (new Vector3(gaitMove.x, gaitMove.y * stairs, 0f) * k + shove * (1f - adsT)) - old;
            float aimed = 1f - 0.7f * adsT;
            DrawnTurn = new Vector3(
                (gaitTurn.x + BreathNow(hurt) - bobP - _kick - breath) * k,
                (gaitTurn.y - bobY) * k,
                (gaitTurn.z - bobR) * k + _hit.x.z * aimed * Mathf.Min(1f, LR2Settings.BodycamMotion));
            if (!LR2Stress.Enabled) return;
            StepBlows(dt);
            float duck = _soldier.Stress != null ? _soldier.Stress.Duck : 0f, lunge = Lunge();
            // forward only a little: the knife goes out 15 cm by itself, and an eye that goes after it takes that back
            DrawnMove += facing * new Vector3(0f, -0.012f * duck - 0.010f * lunge + _landDip.x, 0.018f * lunge) * k;
            if (LR2.Weapons.LR2KnifeWay.Rage && _stabClock < 1f)
            {
                // 12-30: the head goes with the arm: back and to the right with the wind-up, thrown in behind the blade, shaken by the blow
                float w = Mathf.Clamp01(_stabClock / 0.065f), wind = w * w * (3f - 2f * w) * (1f - Mathf.SmoothStep(0f, 1f, (_stabClock - 0.075f) / 0.06f));
                float after = _stabClock - StabContact, jar = after > 0f ? Mathf.Exp(-after * 13f) * Mathf.Sin(after * 62f) : 0f;
                float tear = Mathf.Exp(-Mathf.Pow((_stabClock - 0.29f) / 0.055f, 2f));
                DrawnMove += facing * new Vector3(0.012f * wind - 0.012f * lunge, 0.006f * wind - 0.012f * lunge, -0.022f * wind + 0.032f * lunge - 0.012f * tear) * k;
                DrawnTurn += new Vector3(-1.6f * wind + 2.2f * lunge + 1.5f * jar - 1.2f * tear, 2.6f * wind - 2.8f * lunge + 1.8f * tear, -1.8f * wind + 3.2f * lunge - 1.1f * jar - 1.6f * tear) * k;
            }
            DrawnTurn += new Vector3(0.6f * duck + 2f * lunge + _knock.x, -1.5f * lunge + _throwTurn.x, 0.5f * _missSide * duck) * k;
        }
    }
}
