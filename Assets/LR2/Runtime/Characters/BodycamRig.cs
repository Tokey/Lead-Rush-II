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

        private void Start()
        {
            _soldier = GetComponentInParent<SoldierController>();
            _health = _soldier != null ? _soldier.Health : null;
            if (_soldier == null) { enabled = false; return; }
            _soldier.Movement.Landed += OnLanded;
            _soldier.Movement.Footstep += OnFootstep;
            if (_health != null) _health.Damaged += OnDamaged;
            _seed = Random.value * 50f;
            _lastYaw = _soldier.Yaw;
            _lastPitch = _soldier.Pitch;
            _ready = true;
        }

        private void OnDestroy()
        {
            if (_soldier != null && _soldier.Movement != null)
            {
                _soldier.Movement.Landed -= OnLanded;
                _soldier.Movement.Footstep -= OnFootstep;
            }
            if (_health != null) _health.Damaged -= OnDamaged;
        }

        private void OnLanded(float speed) =>
            _impactVel -= Mathf.Clamp(speed, 0f, 14f) * (_soldier != null && (_soldier.IsLocalPlayer || _soldier.Body != null) ? playerLandingKick : landingKick) * 6f;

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
            float past = Mathf.Repeat(_phase - Mathf.PI * 0.5f, Mathf.PI);
            _beatError = past < Mathf.PI * 0.5f ? -past : Mathf.PI - past;
            _stepped = true;
        }

        private void OnDamaged(DamageInfo info)
        {
            if (_soldier.Body != null) return;      // B275: a hit moves the body (LR2BodyMotion), and the body moves the eye
            _shake = Mathf.Min(1.6f, _shake + info.amount / 26f);
        }

        public void ResetState()
        {
            _sway = _swayVel = Vector2.zero;
            _roll = _turnRoll = _accelTilt = 0f;
            _lastVel = Vector3.zero;
            _impact = _impactVel = _kick = _kickVel = _shake = 0f;
            _bobSize = _bobSizeVel = _beatError = 0f;
            _stepped = false;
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
        }

        private void LateUpdate()
        {
            if (!_ready || _soldier.IsDead) return;
            float rawDt = Time.deltaTime;
            if (rawDt <= 0f) return;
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
            if (k <= MinStrength)
            {
                if (LR2Anim.StateFlow) RestInTheSight();
                return;
            }

            var move = _soldier.Movement;
            bool stands = move.IsGrounded || move.StepsDown;       // 12-22: a step down does not interrupt the stride
            float speed = stands ? move.Speed : 0f;
            bool sprinting = move.BodySprint;

            // ---- stride bob: B50 cuts walk bob to ~1/3 for BF6/CoD tactility while keeping sprint energetic & ADS steady
            _phase += speed / Mathf.Max(0.5f, strideLength) * Mathf.PI * dt;
            float speed01 = Mathf.Clamp01(speed / 4f) * (sprinting ? sprintMultiplier : walkBobScale);
            bool beat = OnTheBeat;
            if (beat)
            {
                // the size went from 0.30 to 1.49 in the one frame a sprint began, and to nothing in the frame of a jump: 4 to 6 cm
                float ease = !stands ? 0.08f : speed01 > _bobSize ? 0.12f : 0.18f;
                _bobSize = Mathf.SmoothDamp(_bobSize, speed01, ref _bobSizeVel, ease, Mathf.Infinity, dt);
                speed01 = _bobSize;
                float fix = _beatError * (1f - Mathf.Exp(-dt / 0.10f));
                _beatError -= fix;
                _phase += fix;
            }
            float s = Mathf.Sin(_phase);
            float c = Mathf.Cos(_phase * 2f);
            float down = (1f - c) * 0.5f;                         // 0 at mid-stride, 1 at each footfall
            Vector3 bobPos = new Vector3(s * bobLateral, -down * bobVertical, 0f) * speed01;
            float bobR = s * bobRoll * speed01;
            float bobP = down * bobPitch * speed01;
            float bobY = s * bobYaw * speed01;

            int step = Mathf.FloorToInt(_phase / Mathf.PI);       // footfall
            if ((beat ? _stepped : step != _lastStep) && speed > 1f) _kickVel -= footfallKick * (sprinting ? 1.5f : 0.35f) * 10f;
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

            var cam = transform;
            Vector3 posOffset = (bobPos + new Vector3(0f, _impact + _kick * 0.01f, 0f)) * k;
            posOffset.z = Mathf.Max(0f, posOffset.z);
            posOffset.y = Mathf.Clamp(posOffset.y, -0.06f, 0.06f);
            cam.localPosition += posOffset;
            Vector3 euler = new Vector3(
                Mathf.Clamp((bobP + _sway.y + breath + hy + shy + _kick + _accelTilt) * k, -10f, 10f),
                Mathf.Clamp((bobY + _sway.x + hx + shx) * k, -10f, 10f),
                Mathf.Clamp((bobR + _roll + _turnRoll + _sway.x * 0.35f) * k, -12f, 12f));
            cam.localRotation *= Quaternion.Euler(euler);
        }
    }
}
