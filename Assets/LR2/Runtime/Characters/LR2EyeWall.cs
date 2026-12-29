using LR2.AI;
using LR2.Core;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// The eye never goes into a wall (12-24, found in the film of a sprint into one; <c>-lr2NoEyeWall</c>). In a sprint the head is 43 cm in
    /// front of the middle of the capsule, whose radius is 35 cm: until the run had left the body the camera stood in the wall and showed
    /// what is behind it. Here the eye stops short of the wall and the visible body gives way with it (<see cref="GenericBoneMirror"/> reads
    /// <see cref="Shift"/>), so nobody sees a head in a wall either. Gun and hands stay where they are: the pose at a wall has them.
    /// </summary>
    [DefaultExecutionOrder(131)]    // LateUpdate: after everything that moves the eye (up to LR2BodyMotion, 130), before the visible mesh (550)
    [DisallowMultipleComponent]
    public sealed class LR2EyeWall : MonoBehaviour
    {
        private const float Room = 0.15f;           // metres between eye and wall
        private const float Within = 0.18f;         // so near to the capsule's axis nothing can be in the way
        private const float LeaveTau = 0.07f;

        private SoldierController _soldier;
        private BotController _bot;
        private LR2Glide _back;
        private Vector3 _away;          // the way of the last offset, out of the wall
        private float _lowAt = -10f;    // when he last lay, climbed or rolled
        private const float RiseTau = 0.05f, RiseFor = 0.35f;
        /// <summary><c>-lr2NoRiseGlide</c>: getting up at a wall the whole offset comes in one frame, as before.</summary>
        private static readonly bool Glides = !LR2RunFlags.HasFlag("-lr2NoRiseGlide");

        /// <summary>The part of the way out of the wall the camera has not made yet (getting up from lying at one). Shots count it.</summary>
        public Vector3 Owed { get; private set; }

        /// <summary>Metres in the world the eye and the visible body were moved this frame.</summary>
        public Vector3 Shift { get; private set; }

        public void Configure(SoldierController soldier)
        {
            _soldier = soldier;
            _bot = GetComponent<BotController>();
        }

        private void LateUpdate()
        {
            Shift = Owed = Vector3.zero;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f || _soldier == null) return;
            var cam = _soldier.ViewCamera;
            if (cam == null || _soldier.IsDead || _soldier.ReplayPoseBypass || _soldier.Movement == null ||
                _bot != null && _bot.IsDistantOffscreenThrottled) { _back = default; return; }
            if (_soldier.IsProning || _soldier.Movement.State == SoldierMoveState.Mantling || _soldier.Movement.State == SoldierMoveState.Rolling)
            {
                // 12-28: the offset was gone in the one frame he went down, climbed or rolled, up to 30 cm. The player's own view lets
                // it go softly, the way it had; a bot's eye stays as it was, watched or not (its shot leaves from it)
                if (!_soldier.IsLocalPlayer) { _back = default; return; }
                _lowAt = Time.time;
                _back.Step(0f, LeaveTau, dt, 0.001f);
                if (_back.x <= 0f) return;
                Shift = _away * _back.x;
                cam.transform.position += Shift;
                return;
            }

            Vector3 eye = cam.transform.position, root = transform.position;
            Vector3 way = new Vector3(eye.x - root.x, 0f, eye.z - root.z);
            float far = way.magnitude, need = 0f;
            if (far > Within)
            {
                way /= far;
                // from the axis of the capsule, where he stands himself
                // through a sight the eye stays behind it as long as it can: moved aside, the sight is off its line
                float room = Mathf.Lerp(Room, 0.03f, _soldier.AimBlend);
                if (Physics.SphereCast(new Vector3(root.x, eye.y, root.z), room, way, out var wall, far, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    need = Mathf.Max(0f, far - Mathf.Max(wall.distance, 0.05f));
            }
            // at once back, softly forward again (a door post passed by, the run that leaves the body). Just up from lying, the eye is still far
            // ahead of him and the whole offset came in one frame (32 cm): there the camera goes back softly too, the shot does not wait for it
            bool rises = Glides && Time.time - _lowAt < RiseFor && _soldier.IsLocalPlayer;
            if (need >= _back.x && !rises) _back = new LR2Glide(need);
            else _back.Step(need, need > _back.x ? RiseTau : LeaveTau, dt, 0.001f);
            if (far < 0.01f) return;
            if (rises && need > _back.x) Owed = way * -Mathf.Min(need - Mathf.Max(_back.x, 0f), far);
            if (_back.x <= 0f) return;
            _away = -way;
            Shift = way * -Mathf.Min(_back.x, far);
            cam.transform.position = eye + Shift;
        }
    }
}
