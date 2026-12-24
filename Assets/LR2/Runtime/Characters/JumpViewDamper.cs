using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B233 (12-15, user: "jump anim too much"). The body's jump animation moves the head, and the eye camera sits on the head.
    /// Measured on one plain jump (aim audit, mode pivot): 10 cm down at take-off, 24 cm up in the air and 17 cm down after
    /// touch-down, all on top of the jump itself. This component lets only a share of that travel through. It moves the
    /// driver's hips, so the head, the camera, the arms and the gun move together and the gun stays where it is in the view.
    /// The visible legs keep their animated feet (GenericBoneMirror takes the move back out of the foot targets), so the knees
    /// bend a little more or less and the feet do not float.
    /// Local player only: the camera position is a bot's bullet origin, and nothing measured on bots may change.
    /// </summary>
    [DefaultExecutionOrder(-40)] // LateUpdate, before the camera rigs (BodycamRig 120), the laser and the bone mirror (550)
    public sealed class JumpViewDamper : MonoBehaviour
    {
        [Tooltip("Share of the jump animation's head travel that reaches the view (1 = as animated).")]
        [Range(0f, 1f)] public float keep = 0.25f;
        [Tooltip("Seconds after touch-down during which the landing crouch of the animation is still damped (it lasts about 0.75 s).")]
        public float landingSeconds = 0.8f;
        [Tooltip("Seconds over which the damping lets go afterwards.")]
        public float releaseSeconds = 0.25f;

        /// <summary>World-space move applied to the driver's hips this frame (zero when idle).</summary>
        public Vector3 Shift { get; private set; }

        private SoldierController _soldier;
        private Transform _hips, _head;
        private float _ref, _weight, _activeUntil;
        private bool _haveRef, _wasAir, _skipThisAir, _moved;
        private Vector3 _movedLocal, _lastShift;

        public void Configure(SoldierController soldier, Transform driverHips)
        {
            _soldier = soldier;
            _hips = driverHips;
        }

        private void LateUpdate()
        {
            Shift = Vector3.zero;
            if (_soldier == null || _hips == null) return;
            // The animator writes the hips every frame, so a move never stacks. If it did not run this frame (disabled, culled),
            // the hips still hold the last move: take it back first.
            if (_moved && _hips.localPosition == _movedLocal) _hips.position -= _lastShift;
            _moved = false;
            if (_head == null)
            {
                // the eye camera's parent is the driver's head; it is unparented while the death camera plays
                var cam = _soldier.ViewCamera;
                var parent = cam != null ? cam.transform.parent : null;
                if (parent == null || !parent.IsChildOf(_hips)) return;
                _head = parent;
            }
            float dt = Time.deltaTime;
            var move = _soldier.Movement;
            if (dt <= 0f || move == null || _soldier.IsDead || LR2.World.KillcamDirector.IsPlaying)
            {
                _weight = 0f;
                _activeUntil = 0f;
                _haveRef = false;
                _wasAir = false;
                return;
            }

            Vector3 up = transform.up;
            float h = Vector3.Dot(_head.position - transform.position, up); // animated head height against the soldier
            if (!_haveRef)
            {
                _ref = h;
                _haveRef = true;
            }

            var state = move.State;
            bool air = state == SoldierMoveState.InAir && !move.StepsDown;     // 12-22: a step down has no jump animation to damp
            bool low = _soldier.IsCrouching || _soldier.IsProning;
            // a soldier who leaves the ground crouched (off a ledge) changes pose for real: leave that fall alone
            if (air && !_wasAir) _skipThisAir = low;
            _wasAir = air;
            if (air && !_skipThisAir) _activeUntil = Time.time + landingSeconds;
            // a change of stance, a slide or a mantle right after the landing is meant to move the view: let go
            // and so is a graded landing or a roll (LR2Falls)
            else if (low || state is SoldierMoveState.Sliding or SoldierMoveState.Mantling or SoldierMoveState.Rolling || move.LandGrade != LandGrade.None) _activeUntil = 0f;
            bool active = Time.time < _activeUntil;

            _weight = Mathf.MoveTowards(_weight, active ? 1f : 0f, dt / (active ? 0.05f : Mathf.Max(0.02f, releaseSeconds)));
            if (_weight <= 0f)
            {
                // idle: the reference follows the animated head height (standing, walking, crouched)
                _ref = Mathf.Lerp(_ref, h, 1f - Mathf.Exp(-dt / 0.12f));
                return;
            }

            float dy = -_weight * (1f - Mathf.Clamp01(keep)) * (h - _ref);
            if (!float.IsFinite(dy) || Mathf.Abs(dy) < 1e-5f) return;
            Shift = up * Mathf.Clamp(dy, -0.5f, 0.5f);
            _hips.position += Shift;
            _moved = true;
            _movedLocal = _hips.localPosition;
            _lastShift = Shift;
        }
    }
}
